// Лёгкий мост: Unity (host) <-> телефоны игроков.
// Запуск: dotnet run
using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

var port = int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var envPort) ? envPort : 3000;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();

app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

// WebSocket на любом пути: ws://host:3000?role=host (Unity) или ?role=player&playerId=... (телефон)
app.Use(async (ctx, next) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { await next(); return; }
    var conn = new Conn(await ctx.WebSockets.AcceptWebSocketAsync());
    try
    {
        if (ctx.Request.Query["role"] == "host") await Hub.RunHost(conn);
        else await Hub.RunPlayer(conn, ctx.Request.Query["playerId"]);
    }
    finally { await conn.CloseAsync("bye"); }
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache"
});

// Удобно для Unity: узнать IP для QR-кода
app.MapGet("/info", (HttpContext c) =>
{
    c.Response.Headers["Access-Control-Allow-Origin"] = "*";
    return Results.Json(new { urls = Hub.LanUrls(port), port, players = Hub.ConnectedPlayers, mode = Hub.Mode });
});

Console.WriteLine("\n🎄 Gnome controller запущен");
Console.WriteLine($"   Unity (host):  ws://localhost:{port}?role=host");
Console.WriteLine("   Игроки:        " + string.Join("  |  ", Hub.LanUrls(port).DefaultIfEmpty($"http://<IP>:{port}")) + "\n");
app.Run();

// ---------------------------------------------------------------------------

sealed class Player
{
    public volatile Conn? Conn;
    public volatile string? Join;
    public volatile bool Toy;
}

/// <summary>Обёртка над WebSocket: безопасная отправка из нескольких потоков и приём целого сообщения.</summary>
sealed class Conn(WebSocket ws)
{
    readonly SemaphoreSlim _sendLock = new(1, 1);
    readonly byte[] _buf = new byte[4096];

    public async Task SendAsync(string text)
    {
        if (ws.State != WebSocketState.Open) return;
        var bytes = Encoding.UTF8.GetBytes(text);
        await _sendLock.WaitAsync();
        try { await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None); }
        catch { /* клиент пропал — закроется в цикле приёма */ }
        finally { _sendLock.Release(); }
    }

    /// <returns>Текст сообщения или null, если соединение закрыто.</returns>
    public async Task<string?> ReceiveAsync()
    {
        using var ms = new MemoryStream();
        try
        {
            WebSocketReceiveResult r;
            do
            {
                r = await ws.ReceiveAsync(_buf, CancellationToken.None);
                if (r.MessageType == WebSocketMessageType.Close) return null;
                ms.Write(_buf, 0, r.Count);
                if (ms.Length > 65536) return null;
            } while (!r.EndOfMessage);
        }
        catch { return null; }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public async Task CloseAsync(string reason)
    {
        try
        {
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, reason, CancellationToken.None);
        }
        catch { }
    }
}

static class Hub
{
    static readonly string[] Modes = ["waiting", "lobby", "game1", "game2", "game3"];
    static readonly Regex IdRx = new(@"^[\w-]{1,40}$");
    static readonly Regex ColorRx = new("^#[0-9a-fA-F]{6}$");

    public static volatile string Mode = "lobby";
    static readonly ConcurrentDictionary<string, Player> Players = new();
    static readonly object SessionLock = new();
    static string _sessionId = Guid.NewGuid().ToString("N");
    static string? _unitySession;
    static volatile Conn? _host;
    static volatile Conn? _readyHost;

    public static int ConnectedPlayers => Players.Values.Count(p => p.Join != null && p.Conn != null);

    // ---------- Unity ----------
    public static async Task RunHost(Conn c)
    {
        Conn? old;
        lock (SessionLock)
        {
            old = _host;
            _host = c;
            _readyHost = null;
        }
        if (old != null) await old.CloseAsync("replaced by new host");
        Console.WriteLine("[host] Unity подключена");

        bool firstMode = true;
        while (await c.ReceiveAsync() is { } text && _host == c)
        {
            if (!TryParse(text, out var m)) continue;

            if (Str(m["type"]) == "startSession" &&
                Guid.TryParseExact(Str(m["unitySession"]), "N", out var unitySession))
            {
                if (!await StartSession(c, unitySession.ToString("N"))) break;
                firstMode = true;
                continue;
            }

            if (_readyHost != c) continue;

            switch (Str(m["type"]))
            {
                case "setMode" when Str(m["mode"]) is { } mode && Modes.Contains(mode):
                    // Unity повторно отправляет последний режим после переподключения.
                    bool restoringMode = firstMode && Mode == mode;
                    firstMode = false;
                    if (restoringMode) break;

                    Task broadcast;
                    lock (SessionLock)
                    {
                        if (_readyHost != c) break;
                        Mode = mode;
                        var msg = new JsonObject { ["type"] = "setMode", ["mode"] = mode }.ToJsonString();
                        broadcast = Task.WhenAll(Players.Values.Select(p =>
                        {
                            p.Toy = false;
                            return p.Conn?.SendAsync(msg) ?? Task.CompletedTask;
                        }));
                    }
                    await broadcast;
                    Console.WriteLine($"[mode] {mode}");
                    break;

                case "setPlayerMode" when Str(m["playerId"]) is { } id:
                    var pm = Str(m["mode"]) ?? "";
                    var o = new JsonObject { ["type"] = "setPlayerMode", ["playerId"] = id, ["mode"] = pm };
                    Task update;
                    lock (SessionLock)
                    {
                        if (_readyHost != c || !Players.TryGetValue(id, out var pl)) break;
                        pl.Toy = Mode == "game2" && pm == "toy";
                        update = pl.Conn?.SendAsync(o.ToJsonString()) ?? Task.CompletedTask;
                    }
                    await update;
                    break;
            }
        }

        lock (SessionLock)
        {
            if (_host == c) _host = null;
            if (_readyHost == c) _readyHost = null;
        }
        Console.WriteLine("[host] отключена");
    }

    static async Task<bool> StartSession(Conn host, string unitySession)
    {
        Conn[] previousPhones = [];
        Task[] ready;
        string session;
        lock (SessionLock)
        {
            if (_host != host) return false;
            if (_unitySession != unitySession)
            {
                _unitySession = unitySession;
                _sessionId = Guid.NewGuid().ToString("N");
                Mode = "lobby";
                previousPhones = Players.Values.Select(p => p.Conn).OfType<Conn>().ToArray();
                Players.Clear();
                Console.WriteLine("[session] Список игроков очищен");
            }

            session = _sessionId;
            var acknowledgement = new JsonObject { ["type"] = "sessionReady", ["sessionId"] = session };
            ready = new[] {host.SendAsync(acknowledgement.ToJsonString())}
                .Concat(Players.Values.Where(p => p.Conn != null && p.Join != null).Select(p => host.SendAsync(p.Join!)))
                .ToArray();
            _readyHost = host;
        }

        await Task.WhenAll(ready);
        string reset = new JsonObject { ["type"] = "sessionReset", ["sessionId"] = session }.ToJsonString();
        await Task.WhenAll(previousPhones.Select(async phone =>
        {
            await phone.SendAsync(reset);
            await phone.CloseAsync("session reset");
        }));
        return true;
    }

    // ---------- Телефон ----------
    public static async Task RunPlayer(Conn c, string? id)
    {
        if (id is null || !IdRx.IsMatch(id)) id = "p_" + Guid.NewGuid().ToString("N")[..8];

        Player p;
        string session;
        Conn? old;
        Task sync;
        lock (SessionLock)
        {
            session = _sessionId;
            p = Players.GetOrAdd(id, _ => new Player());
            old = p.Conn;
            p.Conn = c;
            sync = c.SendAsync(new JsonObject
            {
                ["type"] = "setMode",
                ["mode"] = Mode,
                ["sessionId"] = session,
                ["playerId"] = id,
                ["playerMode"] = p.Toy ? "toy" : ""
            }.ToJsonString());
        }
        if (old != null) await old.CloseAsync("duplicate");
        await sync;

        while (await c.ReceiveAsync() is { } text && p.Conn == c)
        {
            if (!TryParse(text, out var m)) continue;

            var type = Str(m["type"]);
            if (type != "join" && (p.Join is null || !IsGameCommand(Mode, type))) continue;
            var o = new JsonObject { ["type"] = type, ["playerId"] = id }; // playerId берём от соединения, а не от клиента

            switch (type)
            {
                case "join":
                    if (Str(m["sessionId"]) != session) continue;
                    var name = (Str(m["name"]) ?? "Гном").Trim();
                    if (name.Length > 16) name = name[..16];
                    var color = Str(m["color"]);
                    o["name"] = name.Length == 0 ? "Гном" : name;
                    o["color"] = color != null && ColorRx.IsMatch(color) ? color.ToUpperInvariant() : "#FF3B30";
                    break;

                case "answer":
                    if (!Num(m["answerIndex"], out var a) || a != Math.Floor(a) || a < 0 || a > 3) continue;
                    o["answerIndex"] = (int)a;
                    break;

                case "tilt":
                case "fly":
                    if (!Num(m["value"], out var v)) continue;
                    o["value"] = Math.Clamp(v, -1.0, 1.0);
                    break;

                case "climb":
                case "sabotage":
                    break;

                default:
                    continue;
            }

            Task send;
            lock (SessionLock)
            {
                if (session != _sessionId || p.Conn != c) break;
                string payload = o.ToJsonString();
                if (type == "join") p.Join = payload;
                send = _readyHost?.SendAsync(payload) ?? Task.CompletedTask;
            }
            await send;
        }

        Task leave = Task.CompletedTask;
        lock (SessionLock)
        {
            if (p.Conn == c)
            {
                p.Conn = null;
                if (session == _sessionId && p.Join != null && _readyHost is { } h)
                    leave = ResetAndNotify(h, id, Mode);
            }
        }
        await leave;
    }

    static async Task ResetAndNotify(Conn host, string playerId, string mode)
    {
        string? axis = mode switch { "game1" => "tilt", "game3" => "fly", _ => null };
        if (axis != null)
            await host.SendAsync(new JsonObject { ["type"] = axis, ["playerId"] = playerId, ["value"] = 0 }.ToJsonString());

        await host.SendAsync(new JsonObject { ["type"] = "leave", ["playerId"] = playerId }.ToJsonString());
    }

    static bool IsGameCommand(string mode, string? type) => mode switch
    {
        "game1" => type is "answer" or "tilt",
        "game2" => type is "climb" or "sabotage",
        "game3" => type == "fly",
        _ => false
    };

    // ---------- утилиты ----------
    public static IEnumerable<string> LanUrls(int port) =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => $"http://{a.Address}:{port}");

    static bool TryParse(string text, out JsonObject obj)
    {
        try { obj = JsonNode.Parse(text) as JsonObject ?? new JsonObject(); return obj.Count > 0; }
        catch { obj = new JsonObject(); return false; }
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static bool Num(JsonNode? n, out double d)
    {
        d = 0;
        return n is JsonValue v && v.TryGetValue<double>(out d) && double.IsFinite(d);
    }
}
