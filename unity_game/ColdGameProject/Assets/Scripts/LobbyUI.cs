using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Экран лобби (LobbyScene): QR-код, ссылка, карточки гномов, запуск игр.</summary>
public class LobbyUI : MonoBehaviour
{
    [Header("Подключение")]
    public int serverPort = 3000;
    public RawImage qrImage;
    public TMP_Text urlText;
    public TMP_Text hintText;             // «Отсканируйте QR-код телефоном»

    [Header("Игроки")]
    public RectTransform playersContainer;
    public TMP_Text playersCountText;
    public Sprite hatSprite;              // необязательно: иконка колпака (белая), красится в цвет игрока
    public TMP_FontAsset font;            // шрифт с кириллицей (необязательно)
    public float cardFontSize = 42f;

    [Header("Кнопки")]
    public Button startGameButton;        // «Начать игру»
    public Button watchPrologueButton;    // «Пролог»
    public Button game1Button;
    public Button game2Button;
    public Button game3Button;
    public Button addTestGnomeButton;     // необязательно: тестовый гном без телефона
    public TMP_Text statusText;

    [Header("Правила")]
    public int minPlayersToStart = 2;     // минимум два участника по требованиям хакатона

    private readonly List<GameObject> cards = new List<GameObject>();
    private int testGnomeCounter;

    private void Awake()
    {
        GameManager.EnsureExists();
        NetworkManager.EnsureExists();

        Bind(startGameButton, OnStartGame);
        Bind(watchPrologueButton, () => GameManager.Instance.LoadIntroCutscene());
        Bind(game1Button, () => QuickStart(1));
        Bind(game2Button, () => QuickStart(2));
        Bind(game3Button, () => QuickStart(3));
        Bind(addTestGnomeButton, AddTestGnome);
    }

    private void OnEnable()
    {
        GameManager.Instance.OnPlayersChanged += RefreshPlayers;
    }

    private void OnDisable()
    {
        if (GameManager.HasInstance) GameManager.Instance.OnPlayersChanged -= RefreshPlayers;
    }

    private void Start()
    {
        Time.timeScale = 1f;
        BuildQr();
        RefreshPlayers();
        NetworkManager.Instance.SendModeToPhones("lobby");
    }

    // ------------------------------------------------------------------
    // QR-код и адрес
    // ------------------------------------------------------------------

    private void BuildQr()
    {
        string url = "http://" + GetLocalIPv4() + ":" + serverPort;
        if (urlText != null) urlText.text = url;
        if (hintText != null && string.IsNullOrEmpty(hintText.text))
            hintText.text = "Отсканируйте QR-код телефоном или откройте ссылку в браузере";

        if (qrImage == null) return;
        try
        {
            Texture2D tex = QrCodeGenerator.CreateTexture(url, 512, 4);
            qrImage.texture = tex;
            qrImage.color = Color.white;
        }
        catch (Exception e)
        {
            Debug.LogError("Не удалось создать QR-код: " + e.Message);
        }
    }

    /// <summary>Локальный IPv4 ПК. Предпочитает активный физический адаптер со шлюзом (Wi-Fi/Ethernet).</summary>
    public static string GetLocalIPv4()
    {
        string best = null;
        int bestScore = -1;
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                string n = (ni.Name + " " + ni.Description).ToLowerInvariant();
                bool isVirtual = n.Contains("virtual") || n.Contains("vmware") || n.Contains("vbox") ||
                                 n.Contains("hyper-v") || n.Contains("vethernet") || n.Contains("docker") ||
                                 n.Contains("wsl") || n.Contains("vpn") || n.Contains("loopback");

                IPInterfaceProperties props = ni.GetIPProperties();
                bool hasGateway = false;
                foreach (GatewayIPAddressInformation g in props.GatewayAddresses)
                {
                    if (g.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !g.Address.Equals(IPAddress.Any)) { hasGateway = true; break; }
                }

                foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ip = ua.Address.ToString();
                    if (ip.StartsWith("127.") || ip.StartsWith("169.254.")) continue;

                    int score = 1;
                    if (hasGateway) score += 10;
                    if (!isVirtual) score += 5;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 3;
                    if (ip.StartsWith("192.168.")) score += 2;
                    else if (ip.StartsWith("10.")) score += 1;

                    if (score > bestScore) { bestScore = score; best = ip; }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Определение IP через NetworkInterface не удалось: " + e.Message);
        }

        if (best != null) return best;

        try
        {
            foreach (IPAddress a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
            {
                if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                    return a.ToString();
            }
        }
        catch { }
        return "127.0.0.1";
    }

    // ------------------------------------------------------------------
    // Карточки игроков
    // ------------------------------------------------------------------

    private void RefreshPlayers()
    {
        foreach (GameObject c in cards) if (c != null) Destroy(c);
        cards.Clear();

        IReadOnlyList<PlayerData> players = GameManager.Instance.Players;
        if (playersCountText != null) playersCountText.text = $"Гномов в лобби: {players.Count}/{GameManager.MaxPlayers}";
        if (addTestGnomeButton != null) addTestGnomeButton.interactable = players.Count < GameManager.MaxPlayers;
        if (statusText != null)
        {
            int missing = minPlayersToStart - players.Count;
            statusText.text = missing > 0
                ? $"До начала игры осталось подключить гномов: {missing}"
                : "Можно начинать игру";
        }
        if (playersContainer == null) return;

        if (playersContainer.GetComponent<LayoutGroup>() == null)
        {
            GridLayoutGroup grid = playersContainer.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(430f, 120f);
            grid.spacing = new Vector2(20f, 20f);
            grid.childAlignment = TextAnchor.UpperLeft;
        }

        foreach (PlayerData p in players) cards.Add(BuildCard(p));
    }

    private GameObject BuildCard(PlayerData p)
    {
        GameObject card = new GameObject("Card_" + p.playerId, typeof(RectTransform));
        card.transform.SetParent(playersContainer, false);

        Image bg = card.AddComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0.9f);

        HorizontalLayoutGroup h = card.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(16, 16, 10, 10);
        h.spacing = 16f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;

        GameObject icon = new GameObject("Hat", typeof(RectTransform));
        icon.transform.SetParent(card.transform, false);
        Image iconImg = icon.AddComponent<Image>();
        iconImg.sprite = hatSprite;
        iconImg.preserveAspect = true;
        iconImg.color = p.GetColor();
        LayoutElement iconLe = icon.AddComponent<LayoutElement>();
        iconLe.preferredWidth = 90f;
        iconLe.preferredHeight = 90f;

        GameObject label = new GameObject("Name", typeof(RectTransform));
        label.transform.SetParent(card.transform, false);
        TextMeshProUGUI t = label.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = p.name;
        t.fontSize = cardFontSize;
        t.fontSizeMin = Mathf.Min(18f, cardFontSize);
        t.fontSizeMax = cardFontSize;
        t.enableAutoSizing = true;
        t.richText = false;
        t.fontStyle = FontStyles.Bold;
        t.color = new Color(0.1f, 0.1f, 0.2f, 1f);
        t.alignment = TextAlignmentOptions.MidlineLeft;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Truncate;
        LayoutElement le = label.AddComponent<LayoutElement>();
        le.flexibleWidth = 1f;

        return card;
    }

    // ------------------------------------------------------------------
    // Кнопки
    // ------------------------------------------------------------------

    private void OnStartGame()
    {
        int count = GameManager.Instance.Players.Count;
        if (count < minPlayersToStart)
        {
            if (statusText != null)
                statusText.text = "Нужно подключить хотя бы " + minPlayersToStart + " гн. (сейчас " + count + ")";
            return;
        }
        GameManager.Instance.StartNewGame();
    }

    private void QuickStart(int game)
    {
        GameManager.Instance.LoadMiniGame(game);
    }

    private void AddTestGnome()
    {
        GameManager gm = GameManager.Instance;
        if (gm.IsLobbyFull) return;

        string id;
        do { id = "test_" + ++testGnomeCounter; }
        while (gm.GetPlayer(id) != null);
        gm.RegisterPlayer(id, "Тест-гном " + testGnomeCounter, null);
    }

    private static void Bind(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null) return;
        button.onClick.AddListener(action);
    }
}

/// <summary>Генератор QR-кода без внешних библиотек (байтовый режим, коррекция M, версии 1–10).</summary>
public static class QrCodeGenerator
{
    private static readonly int[] EccPerBlockM = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
    private static readonly int[] BlocksM = { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };
    private const int MaxVersion = 10;
    private const int FormatBitsM = 0; // уровень M

    /// <summary>Создаёт текстуру QR. Чёрные модули на белом фоне, с «тихой зоной».</summary>
    public static Texture2D CreateTexture(string text, int targetPixels, int quietZone)
    {
        bool[,] m = Encode(text);
        int n = m.GetLength(0);
        int total = n + quietZone * 2;
        int scale = Mathf.Max(1, targetPixels / total);
        int px = total * scale;

        Color32 white = new Color32(255, 255, 255, 255);
        Color32 black = new Color32(0, 0, 0, 255);
        Color32[] pixels = new Color32[px * px];

        for (int ty = 0; ty < px; ty++)
        {
            int my = (px - 1 - ty) / scale - quietZone; // в текстуре строка 0 — снизу
            for (int tx = 0; tx < px; tx++)
            {
                int mx = tx / scale - quietZone;
                bool dark = mx >= 0 && mx < n && my >= 0 && my < n && m[my, mx];
                pixels[ty * px + tx] = dark ? black : white;
            }
        }

        Texture2D tex = new Texture2D(px, px, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    /// <summary>Возвращает матрицу модулей [y, x]; true — тёмный модуль.</summary>
    public static bool[,] Encode(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);

        int version = -1;
        int capacityBits = 0;
        for (int v = 1; v <= MaxVersion; v++)
        {
            int cap = NumDataCodewords(v) * 8;
            int ccBits = v <= 9 ? 8 : 16;
            if (4 + ccBits + data.Length * 8 <= cap) { version = v; capacityBits = cap; break; }
        }
        if (version < 0) throw new ArgumentException("Текст слишком длинный для QR (поддерживается до версии 10).");

        // --- Битовый поток ---
        List<bool> bits = new List<bool>();
        AppendBits(bits, 0x4, 4);                         // режим: байты
        AppendBits(bits, data.Length, version <= 9 ? 8 : 16);
        foreach (byte b in data) AppendBits(bits, b, 8);
        AppendBits(bits, 0, Math.Min(4, capacityBits - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(false);
        for (int pad = 0xEC; bits.Count < capacityBits; pad ^= 0xEC ^ 0x11) AppendBits(bits, pad, 8);

        byte[] dataCodewords = new byte[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++)
            if (bits[i]) dataCodewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));

        byte[] allCodewords = AddEccAndInterleave(dataCodewords, version);

        QrBuilder qr = new QrBuilder(version);
        qr.DrawFunctionPatterns();
        qr.DrawCodewords(allCodewords);

        int bestMask = 0;
        int minPenalty = int.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            qr.ApplyMask(mask);
            qr.DrawFormatBits(mask);
            int penalty = qr.Penalty();
            if (penalty < minPenalty) { minPenalty = penalty; bestMask = mask; }
            qr.ApplyMask(mask); // отмена (XOR)
        }
        qr.ApplyMask(bestMask);
        qr.DrawFormatBits(bestMask);
        return qr.Modules;
    }

    private static void AppendBits(List<bool> bits, int value, int count)
    {
        for (int i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
    }

    private static int NumRawDataModules(int ver)
    {
        int result = (16 * ver + 128) * ver + 64;
        if (ver >= 2)
        {
            int numAlign = ver / 7 + 2;
            result -= (25 * numAlign - 10) * numAlign - 55;
            if (ver >= 7) result -= 36;
        }
        return result;
    }

    private static int NumDataCodewords(int ver)
    {
        return NumRawDataModules(ver) / 8 - EccPerBlockM[ver] * BlocksM[ver];
    }

    private static byte[] AddEccAndInterleave(byte[] data, int ver)
    {
        int numBlocks = BlocksM[ver];
        int blockEccLen = EccPerBlockM[ver];
        int rawCodewords = NumRawDataModules(ver) / 8;
        int numShortBlocks = numBlocks - rawCodewords % numBlocks;
        int shortBlockLen = rawCodewords / numBlocks;

        byte[][] blocks = new byte[numBlocks][];
        byte[] divisor = ReedSolomonDivisor(blockEccLen);
        for (int i = 0, k = 0; i < numBlocks; i++)
        {
            int datLen = shortBlockLen - blockEccLen + (i < numShortBlocks ? 0 : 1);
            byte[] dat = new byte[datLen];
            Array.Copy(data, k, dat, 0, datLen);
            k += datLen;
            byte[] ecc = ReedSolomonRemainder(dat, divisor);
            byte[] block = new byte[shortBlockLen + 1];
            Array.Copy(dat, 0, block, 0, datLen);
            Array.Copy(ecc, 0, block, block.Length - blockEccLen, blockEccLen);
            blocks[i] = block;
        }

        byte[] result = new byte[rawCodewords];
        int r = 0;
        for (int i = 0; i < blocks[0].Length; i++)
        {
            for (int j = 0; j < blocks.Length; j++)
            {
                if (i != shortBlockLen - blockEccLen || j >= numShortBlocks)
                    result[r++] = blocks[j][i];
            }
        }
        return result;
    }

    private static byte[] ReedSolomonDivisor(int degree)
    {
        byte[] result = new byte[degree];
        result[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = (byte)GfMultiply(result[j], root);
                if (j + 1 < degree) result[j] ^= result[j + 1];
            }
            root = GfMultiply(root, 0x02);
        }
        return result;
    }

    private static byte[] ReedSolomonRemainder(byte[] data, byte[] divisor)
    {
        byte[] result = new byte[divisor.Length];
        foreach (byte b in data)
        {
            int factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[result.Length - 1] = 0;
            for (int i = 0; i < result.Length; i++)
                result[i] ^= (byte)GfMultiply(divisor[i], factor);
        }
        return result;
    }

    private static int GfMultiply(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return z;
    }

    private sealed class QrBuilder
    {
        private readonly int version;
        private readonly int size;
        public readonly bool[,] Modules;
        private readonly bool[,] isFunction;

        public QrBuilder(int version)
        {
            this.version = version;
            size = version * 4 + 17;
            Modules = new bool[size, size];
            isFunction = new bool[size, size];
        }

        private void SetFunction(int x, int y, bool dark)
        {
            Modules[y, x] = dark;
            isFunction[y, x] = true;
        }

        private static bool GetBit(int x, int i) { return ((x >> i) & 1) != 0; }

        public void DrawFunctionPatterns()
        {
            for (int i = 0; i < size; i++)
            {
                SetFunction(6, i, i % 2 == 0);
                SetFunction(i, 6, i % 2 == 0);
            }
            DrawFinder(3, 3);
            DrawFinder(size - 4, 3);
            DrawFinder(3, size - 4);

            int[] pos = AlignmentPositions();
            int num = pos.Length;
            for (int i = 0; i < num; i++)
            {
                for (int j = 0; j < num; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == num - 1) || (i == num - 1 && j == 0)) continue;
                    DrawAlignment(pos[i], pos[j]);
                }
            }
            DrawFormatBits(0);
            DrawVersion();
        }

        private int[] AlignmentPositions()
        {
            if (version == 1) return new int[0];
            int numAlign = version / 7 + 2;
            int step = (version * 4 + numAlign * 2 + 1) / (numAlign * 2 - 2) * 2;
            int[] result = new int[numAlign];
            result[0] = 6;
            for (int i = numAlign - 1, pos = size - 7; i >= 1; i--, pos -= step) result[i] = pos;
            return result;
        }

        private void DrawFinder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    int xx = cx + dx, yy = cy + dy;
                    if (xx >= 0 && xx < size && yy >= 0 && yy < size)
                        SetFunction(xx, yy, dist != 2 && dist != 4);
                }
            }
        }

        private void DrawAlignment(int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    SetFunction(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }

        public void DrawFormatBits(int mask)
        {
            int data = FormatBitsM << 3 | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) SetFunction(8, i, GetBit(bits, i));
            SetFunction(8, 7, GetBit(bits, 6));
            SetFunction(8, 8, GetBit(bits, 7));
            SetFunction(7, 8, GetBit(bits, 8));
            for (int i = 9; i < 15; i++) SetFunction(14 - i, 8, GetBit(bits, i));

            for (int i = 0; i < 8; i++) SetFunction(size - 1 - i, 8, GetBit(bits, i));
            for (int i = 8; i < 15; i++) SetFunction(8, size - 15 + i, GetBit(bits, i));
            SetFunction(8, size - 8, true);
        }

        private void DrawVersion()
        {
            if (version < 7) return;
            int rem = version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = version << 12 | rem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = GetBit(bits, i);
                int a = size - 11 + i % 3;
                int b = i / 3;
                SetFunction(a, b, bit);
                SetFunction(b, a, bit);
            }
        }

        public void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? size - 1 - vert : vert;
                        if (!isFunction[y, x] && i < data.Length * 8)
                        {
                            Modules[y, x] = GetBit(data[i >> 3], 7 - (i & 7));
                            i++;
                        }
                    }
                }
            }
        }

        public void ApplyMask(int mask)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert && !isFunction[y, x]) Modules[y, x] = !Modules[y, x];
                }
            }
        }

        private static readonly int[] PatA = { 1, 0, 1, 1, 1, 0, 1, 0, 0, 0, 0 };
        private static readonly int[] PatB = { 0, 0, 0, 0, 1, 0, 1, 1, 1, 0, 1 };

        public int Penalty()
        {
            int result = 0;

            // Правило 1: длинные серии одного цвета
            for (int a = 0; a < size; a++)
            {
                for (int dir = 0; dir < 2; dir++)
                {
                    bool prev = dir == 0 ? Modules[a, 0] : Modules[0, a];
                    int run = 1;
                    for (int b = 1; b < size; b++)
                    {
                        bool cur = dir == 0 ? Modules[a, b] : Modules[b, a];
                        if (cur == prev) run++;
                        else { if (run >= 5) result += run - 2; prev = cur; run = 1; }
                    }
                    if (run >= 5) result += run - 2;
                }
            }

            // Правило 2: блоки 2x2
            for (int y = 0; y < size - 1; y++)
                for (int x = 0; x < size - 1; x++)
                {
                    bool c = Modules[y, x];
                    if (c == Modules[y, x + 1] && c == Modules[y + 1, x] && c == Modules[y + 1, x + 1]) result += 3;
                }

            // Правило 3: узор, похожий на «глаз»
            for (int a = 0; a < size; a++)
                for (int b = 0; b <= size - 11; b++)
                    for (int dir = 0; dir < 2; dir++)
                    {
                        bool okA = true, okB = true;
                        for (int k = 0; k < 11 && (okA || okB); k++)
                        {
                            int v = (dir == 0 ? Modules[a, b + k] : Modules[b + k, a]) ? 1 : 0;
                            if (v != PatA[k]) okA = false;
                            if (v != PatB[k]) okB = false;
                        }
                        if (okA) result += 40;
                        if (okB) result += 40;
                    }

            // Правило 4: баланс тёмных и светлых
            int dark = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (Modules[y, x]) dark++;
            int total = size * size;
            // N4: целое число полных шагов по 5 процентных пунктов от 50%.
            int k4 = Math.Abs(dark * 20 - total * 10) / total;
            result += k4 * 10;

            return result;
        }
    }
}
