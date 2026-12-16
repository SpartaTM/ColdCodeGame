// Лёгкий мост: Unity (host) <-> телефоны игроков.
// Запуск: dotnet run
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

var port = int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var envPort) ? envPort : 3000;

var httpsPort = int.TryParse(Environment.GetEnvironmentVariable("HTTPS_PORT"), out var envHttps) ? envHttps : 3443;

var builder = WebApplication.CreateBuilder(args);
var cert = Hub.LoadOrCreateCert();
builder.WebHost.ConfigureKestrel(o =>
{
    o.ListenAnyIP(port);                                   // http  — для Unity (ws://localhost:3000)
    o.ListenAnyIP(httpsPort, l => l.UseHttps(cert));       // https — для телефонов (нужен для гироскопа)
});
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
    return Results.Json(new
    {
        urls = Hub.LanUrls("https", httpsPort),      // для QR-кода (гироскоп работает только тут)
        httpUrls = Hub.LanUrls("http", port),
        port,
        httpsPort,
        players = Hub.Players.Count,
        hostConnected = Hub.HostConnected,
        mode = Hub.Mode
    });
});

Console.WriteLine("\n🎄 Gnome controller запущен");
Console.WriteLine($"   Unity (host):  ws://localhost:{port}?role=host");
Console.WriteLine("   Игроки (QR):   " + string.Join("  |  ", Hub.LanUrls("https", httpsPort).DefaultIfEmpty($"https://<IP>:{httpsPort}")));
Console.WriteLine("   Без гироскопа: " + string.Join("  |  ", Hub.LanUrls("http", port).DefaultIfEmpty($"http://<IP>:{port}")) + "\n");
app.Run();

// ---------------------------------------------------------------------------

sealed class Player
{
    public Conn? Conn;
    public string? Join;   // последнее сообщение join (JSON) — для повтора, если Unity перезапустили
    public bool Accepted;
    public bool Toy;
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
    static readonly object StateLock = new();
    static readonly string SessionId = Guid.NewGuid().ToString("N");

    public static volatile string Mode = "lobby";
    public static readonly ConcurrentDictionary<string, Player> Players = new();
    static volatile Conn? _host;

    public static bool HostConnected => _host != null;

    static string HostStatus(bool connected) =>
        new JsonObject { ["type"] = "hostStatus", ["connected"] = connected }.ToJsonString();

    // ---------- Unity ----------
    public static async Task RunHost(Conn c)
    {
        if (await c.ReceiveAsync() is not { } hello || !TryParse(hello, out var start) ||
            Str(start["type"]) != "startSession" || !Guid.TryParseExact(Str(start["unitySession"]), "N", out _))
            return;

        Conn? old;
        Task sync;
        lock (StateLock)
        {
            old = _host;
            _host = c;

            var ready = new JsonObject { ["type"] = "sessionReady", ["sessionId"] = SessionId }.ToJsonString();
            var sends = new List<Task> { c.SendAsync(ready) };
            var status = HostStatus(true);
            foreach (var p in Players.Values)
            {
                p.Accepted = false;
                if (p.Conn is not { } phone) continue;
                sends.Add(phone.SendAsync(status));
                if (p.Join is { } join) sends.Add(c.SendAsync(join));
            }
            sync = Task.WhenAll(sends);
        }
        if (old != null) await old.CloseAsync("replaced by new host");
        Console.WriteLine("[host] Unity подключена");
        await sync;

        while (await c.ReceiveAsync() is { } text)
        {
            if (!TryParse(text, out var m)) continue;

            Task update;
            lock (StateLock)
            {
                if (_host != c) break;
                switch (Str(m["type"]))
                {
                    case "setMode" when Str(m["mode"]) is { } mode && Modes.Contains(mode):
                        Mode = mode;
                        var msg = new JsonObject { ["type"] = "setMode", ["mode"] = mode }.ToJsonString();
                        var sends = new List<Task>();
                        foreach (var p in Players.Values)
                        {
                            p.Toy = false;
                            if (p.Conn is { } phone) sends.Add(phone.SendAsync(msg));
                        }
                        update = Task.WhenAll(sends);
                        Console.WriteLine($"[mode] {mode}");
                        break;

                    case "playerJoinResult" when Str(m["playerId"]) is { } playerId && Players.TryGetValue(playerId, out var player):
                        if (player.Join == null || m["accepted"] is not JsonValue av || !av.TryGetValue<bool>(out var accepted)) continue;
                        player.Accepted = accepted;
                        if (!accepted) player.Join = null;
                        var result = new JsonObject { ["type"] = "playerJoinResult", ["playerId"] = playerId, ["accepted"] = accepted };
                        update = player.Conn?.SendAsync(result.ToJsonString()) ?? Task.CompletedTask;
                        break;

                    case "setPlayerMode" when Str(m["playerId"]) is { } id && Players.TryGetValue(id, out var pl):
                        var pm = Str(m["mode"]) ?? "";
                        pl.Toy = pm == "toy";
                        var o = new JsonObject { ["type"] = "setPlayerMode", ["playerId"] = id, ["mode"] = pm };
                        update = pl.Conn?.SendAsync(o.ToJsonString()) ?? Task.CompletedTask;
                        break;

                    case "answerResult" when Str(m["playerId"]) is { } rid && Players.TryGetValue(rid, out var rp):
                        var ro = new JsonObject
                        {
                            ["type"] = "answerResult",
                            ["playerId"] = rid,
                            ["correct"] = m["correct"] is JsonValue cv && cv.TryGetValue<bool>(out var cb) && cb
                        };
                        if (Num(m["correctIndex"], out var ci) && ci >= 0 && ci <= 3 && ci == Math.Floor(ci)) ro["correctIndex"] = (int)ci;
                        update = rp.Conn?.SendAsync(ro.ToJsonString()) ?? Task.CompletedTask;
                        break;

                    default:
                        continue;
                }
            }
            await update;
        }

        Task disconnected = Task.CompletedTask;
        lock (StateLock)
        {
            if (_host == c)
            {
                _host = null;
                var status = HostStatus(false);
                var sends = new List<Task>();
                foreach (var p in Players.Values)
                {
                    p.Accepted = false;
                    if (p.Conn is { } phone) sends.Add(phone.SendAsync(status));
                }
                disconnected = Task.WhenAll(sends);
            }
        }
        await disconnected;
        Console.WriteLine("[host] отключена");
    }

    // ---------- Телефон ----------
    public static async Task RunPlayer(Conn c, string? id)
    {
        if (id is null || !IdRx.IsMatch(id)) id = "p_" + Guid.NewGuid().ToString("N")[..8];

        Player p;
        Conn? old;
        Task sync;
        lock (StateLock)
        {
            p = Players.GetOrAdd(id, _ => new Player());
            old = p.Conn;
            p.Conn = c;
            p.Accepted = false;

            sync = Task.WhenAll(c.SendAsync(HostStatus(_host != null)),
                c.SendAsync(new JsonObject { ["type"] = "setMode", ["mode"] = Mode }.ToJsonString()));
            if (p.Toy)
                sync = Task.WhenAll(sync, c.SendAsync(new JsonObject { ["type"] = "setPlayerMode", ["playerId"] = id, ["mode"] = "toy" }.ToJsonString()));
        }
        if (old != null) await old.CloseAsync("duplicate");
        await sync;

        while (await c.ReceiveAsync() is { } text)
        {
            if (!TryParse(text, out var m)) continue;

            var type = Str(m["type"]);
            var o = new JsonObject { ["type"] = type, ["playerId"] = id }; // playerId берём от соединения, а не от клиента

            switch (type)
            {
                case "join":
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

            var payload = o.ToJsonString();
            Task forward;
            lock (StateLock)
            {
                if (p.Conn != c) break;
                if (type == "join")
                {
                    p.Join = payload;
                    p.Accepted = false;
                }
                else if (!p.Accepted) continue;
                forward = _host?.SendAsync(payload) ?? Task.CompletedTask;
            }
            await forward;
        }

        Task leave = Task.CompletedTask;
        lock (StateLock)
        {
            if (p.Conn == c)
            {
                p.Conn = null;
                if (_host is { } h)
                    leave = h.SendAsync(new JsonObject { ["type"] = "leave", ["playerId"] = id }.ToJsonString());
            }
        }
        await leave;
    }

    // ---------- утилиты ----------
    public static List<string> LanIps() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address.ToString())
            .ToList();

    public static IEnumerable<string> LanUrls(string scheme, int port) =>
        LanIps().Select(ip => $"{scheme}://{ip}:{port}");

    /// <summary>Самоподписанный сертификат на все IP компьютера. Хранится в cert-xxxx.pfx рядом с программой.</summary>
    public static X509Certificate2 LoadOrCreateCert()
    {
        var ips = LanIps();
        ips.Sort(StringComparer.Ordinal);
        var tag = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", ips))))[..8];
        var file = Path.Combine(AppContext.BaseDirectory, $"cert-{tag}.pfx");

        byte[] pfx;
        if (File.Exists(file)) pfx = File.ReadAllBytes(file);
        else
        {
            pfx = MakeCertPfx(ips);
            try { File.WriteAllBytes(file, pfx); } catch { /* не страшно: сделаем новый при следующем запуске */ }
        }
        return X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.Exportable);
    }

    static byte[] MakeCertPfx(IEnumerable<string> ips)
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=gnome-controller", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        foreach (var ip in ips) san.AddIpAddress(IPAddress.Parse(ip));
        req.CertificateExtensions.Add(san.Build());
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(700));
        return cert.Export(X509ContentType.Pfx);
    }

    static bool TryParse(string text, out JsonObject obj)
    {
        try { obj = JsonNode.Parse(text) as JsonObject ?? new JsonObject(); return obj.Count > 0; }
        catch { obj = new JsonObject(); return false; }
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static bool Num(JsonNode? n, out double d)
    {
        d = 0;
        return n is JsonValue v && v.TryGetValue<double>(out d) && !double.IsNaN(d);
    }
}
