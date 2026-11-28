using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

public static class RippedLeaderboard
{
    public struct Entry
    {
        public string session;
        public string name;
        public int score;
    }

    private const string Key = "ripped.leaderboard";

    public static List<Entry> Load()
    {
        List<Entry> list = new List<Entry>();
        string raw = PlayerPrefs.GetString(Key, string.Empty);
        if (string.IsNullOrEmpty(raw))
        {
            return list;
        }

        string[] rows = raw.Split(';');
        for (int i = 0; i < rows.Length; i++)
        {
            string[] parts = rows[i].Split('|');
            if (parts.Length == 3 && int.TryParse(parts[2], out int score))
            {
                list.Add(new Entry { session = parts[0], name = parts[1], score = score });
            }
        }

        return list;
    }

    public static void Submit(string name, int score, string session)
    {
        if (score <= 0)
        {
            return;
        }

        List<Entry> list = Load();
        list.RemoveAll(e => e.session == session);
        list.Add(new Entry { session = session, name = Clean(name), score = score });
        list = list.OrderByDescending(e => e.score).Take(10).ToList();
        PlayerPrefs.SetString(Key, string.Join(";", list.Select(e => e.session + "|" + e.name + "|" + e.score)));
        PlayerPrefs.Save();
    }

    public static List<Entry> Top(int count)
    {
        return Load().OrderByDescending(e => e.score).Take(count).ToList();
    }

    private static string Clean(string value)
    {
        return (value ?? "MONKE").Replace(";", string.Empty).Replace("|", string.Empty);
    }
}

public sealed class RippedComputer : MonoBehaviour
{
    public const float ModelScale = 0.62f;
    public const float DeskHeight = 0.75f;
    public const float GlassWidth = 2.28f;
    public const float GlassFront = 0.142f;

    private const float DesignWidth = 1.6f;
    private const float DesignHeight = 0.87f;
    private const string VolumeKey = "ripped.volume";
    private const string SpeedKey = "ripped.armspeed";
    private const string GraphicsKey = "ripped.graphics";

    private static readonly Color Gold = new Color(1f, 0.69f, 0.18f);
    private static readonly Color TextColor = new Color(0.94f, 0.96f, 1f);
    private static readonly Color DimColor = new Color(0.6f, 0.67f, 0.82f);
    private static readonly Color DarkText = new Color(0.08f, 0.1f, 0.18f);
    private static readonly Color CardColor = new Color(1f, 1f, 1f, 0.08f);
    private static readonly Color ChipColor = new Color(1f, 1f, 1f, 0.16f);
    private static readonly Color PillColor = new Color(0f, 0f, 0f, 0.3f);

    private static readonly Color[] Swatches =
    {
        Color.white,
        new Color(0.2f, 0.2f, 0.23f),
        new Color(0.95f, 0.3f, 0.26f),
        new Color(0.98f, 0.62f, 0.15f),
        new Color(0.95f, 0.85f, 0.25f),
        new Color(0.3f, 0.8f, 0.4f),
        new Color(0.25f, 0.6f, 0.98f),
        new Color(0.72f, 0.4f, 0.92f)
    };

    private static readonly string[] Names =
    {
        "MONKE", "GORILLA", "CHIMP", "BONOBO", "ORANGUTAN", "LEMUR", "BABOON", "MACAQUE"
    };

    public static Vector3 ScreenCenter
    {
        get { return new Vector3(0f, DeskHeight + 1.25f * ModelScale, -GlassFront * ModelScale - 0.006f); }
    }

    private enum Page
    {
        Home,
        Leaderboard,
        Palette,
        Hands,
        Calibrate,
        Settings
    }

    private sealed class Btn
    {
        public Transform visual;
        public Renderer renderer;
        public Material material;
        public Color baseColor;
        public Action onPress;
        public Vector3 restScale;
        public bool inside;
        public float nextPress;
        public float pushed;
    }

    private readonly List<Btn> buttons = new List<Btn>();
    private readonly List<Material> staticMaterials = new List<Material>();
    private readonly List<Material> pageMaterials = new List<Material>();
    private readonly string session = Guid.NewGuid().ToString("N");

    private List<Material> sink;
    private Transform screen;
    private Transform content;
    private TextMesh coinsText;
    private TextMesh clockText;
    private Transform cursor;
    private Material cursorMaterial;
    private Transform ripple;
    private Material rippleMaterial;
    private GrabHand[] hands = new GrabHand[0];
    private ArmLocomotion player;
    private Wallet wallet;
    private float screenScale = 1f;
    private float openTimer = 1f;
    private float rippleTimer;
    private float nextClock;
    private int best;
    private int pageVersion;
    private float rowScale = 1f;

    private void Awake()
    {
        AudioListener.volume = PlayerPrefs.GetFloat(VolumeKey, 1f);

        GameObject screenObject = new GameObject("Screen");
        screenObject.transform.SetParent(transform, false);
        screenObject.transform.localPosition = ScreenCenter;
        screenObject.transform.localRotation = Quaternion.identity;
        screenScale = (GlassWidth * ModelScale * 0.96f) / DesignWidth;
        screenObject.transform.localScale = Vector3.one * screenScale;
        screen = screenObject.transform;

        sink = staticMaterials;
        Quad("Wallpaper", screen, Vector3.zero, new Vector2(DesignWidth, DesignHeight), Color.white, -5, RippedUi.Wallpaper(DesignWidth, DesignHeight, 0.05f));
        Quad("Status Pill", screen, new Vector3(0f, 0.385f, -0.001f), new Vector2(1.52f, 0.07f), PillColor, -4, RippedUi.RoundedRect(1.52f, 0.07f, 0.035f));
        Text(screen, "TERMINAL", new Vector3(-0.68f, 0.385f, -0.012f), 0.038f, Gold, TextAnchor.MiddleLeft);
        clockText = Text(screen, DateTime.Now.ToString("HH:mm"), new Vector3(0f, 0.385f, -0.012f), 0.038f, TextColor, TextAnchor.MiddleCenter);
        Quad("Coin Chip", screen, new Vector3(0.58f, 0.385f, -0.002f), new Vector2(0.3f, 0.052f), ChipColor, -3, RippedUi.RoundedRect(0.3f, 0.052f, 0.026f));
        Quad("Coin Icon", screen, new Vector3(0.47f, 0.385f, -0.006f), new Vector2(0.04f, 0.04f), Gold, 0, RippedUi.Icon(RippedIcon.Coin));
        coinsText = Text(screen, "--", new Vector3(0.71f, 0.385f, -0.012f), 0.038f, TextColor, TextAnchor.MiddleRight);

        GameObject cursorObject = Quad("Cursor", screen, new Vector3(0f, 0f, -0.03f), new Vector2(0.08f, 0.08f), new Color(1f, 1f, 1f, 0.5f), 10, RippedUi.Circle());
        cursor = cursorObject.transform;
        cursorMaterial = cursorObject.GetComponent<Renderer>().sharedMaterial;
        cursorObject.SetActive(false);

        GameObject rippleObject = Quad("Ripple", screen, new Vector3(0f, 0f, -0.028f), new Vector2(0.1f, 0.1f), new Color(1f, 1f, 1f, 0f), 9, RippedUi.Ring(0.12f));
        ripple = rippleObject.transform;
        rippleMaterial = rippleObject.GetComponent<Renderer>().sharedMaterial;
        rippleObject.SetActive(false);

        ShowPage(Page.Home);
    }

    private void Start()
    {
        hands = FindObjectsByType<GrabHand>(FindObjectsSortMode.None);
        player = FindFirstObjectByType<ArmLocomotion>();
        if (player != null)
        {
            player.SpeedMultiplier = PlayerPrefs.GetFloat(SpeedKey, 1f);
        }

        wallet = Wallet.Instance;
        if (wallet != null)
        {
            wallet.Changed += OnCoinsChanged;
            OnCoinsChanged();
        }

        ApplyGraphics(PlayerPrefs.GetInt(GraphicsKey, 1) == 1);
    }

    private void OnDestroy()
    {
        if (wallet != null)
        {
            wallet.Changed -= OnCoinsChanged;
        }

        SubmitBest();
        DestroyMaterials(staticMaterials);
        DestroyMaterials(pageMaterials);
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            SubmitBest();
        }
    }

    private void OnApplicationQuit()
    {
        SubmitBest();
    }

    private static void DestroyMaterials(List<Material> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] != null)
            {
                Destroy(list[i]);
            }
        }

        list.Clear();
    }

    private void OnCoinsChanged()
    {
        if (wallet == null)
        {
            return;
        }

        coinsText.text = wallet.Coins.ToString();
        if (wallet.Coins > best)
        {
            best = wallet.Coins;
        }
    }

    private void SubmitBest()
    {
        if (best > 0)
        {
            RippedLeaderboard.Submit(MonkeProfile.CurrentName, best, session);
        }
    }

    private void ShowPage(Page page)
    {
        SubmitBest();
        pageVersion++;

        if (content != null)
        {
            Destroy(content.gameObject);
        }

        buttons.Clear();
        DestroyMaterials(pageMaterials);
        sink = pageMaterials;

        GameObject contentObject = new GameObject("Content");
        contentObject.transform.SetParent(screen, false);
        content = contentObject.transform;
        openTimer = 0f;

        switch (page)
        {
            case Page.Leaderboard:
                BuildLeaderboard();
                break;
            case Page.Palette:
                BuildPalette();
                break;
            case Page.Hands:
                BuildHands();
                break;
            case Page.Calibrate:
                BuildCalibrate();
                break;
            case Page.Settings:
                BuildSettings();
                break;
            default:
                BuildHome();
                break;
        }
    }

    private void BuildHome()
    {
        Text(content, "HI, " + MonkeProfile.CurrentName, new Vector3(0f, 0.2f, -0.012f), 0.05f, TextColor, TextAnchor.MiddleCenter);

        AppTile(0, "LEADERBOARD", RippedIcon.Trophy, new Color(1f, 0.69f, 0.18f), Page.Leaderboard);
        AppTile(1, "COLOR", RippedIcon.Palette, new Color(0.65f, 0.42f, 1f), Page.Palette);
        AppTile(2, "HANDS", RippedIcon.Hand, new Color(0.18f, 0.82f, 0.75f), Page.Hands);
        AppTile(3, "CALIBRATE", RippedIcon.Sliders, new Color(1f, 0.45f, 0.5f), Page.Calibrate);
        AppTile(4, "SETTINGS", RippedIcon.Gear, new Color(0.42f, 0.55f, 1f), Page.Settings);
    }

    private void AppTile(int index, string label, RippedIcon icon, Color color, Page target)
    {
        float x = (index - 2f) * 0.31f;
        float y = 0f;
        Texture2D tile = RippedUi.RoundedRect(0.26f, 0.26f, 0.065f);

        Quad("Tile Shadow", content, new Vector3(x + 0.007f, y - 0.012f, -0.002f), new Vector2(0.26f, 0.26f), new Color(0f, 0f, 0f, 0.3f), -3, tile);
        MakeButton(new Vector3(x, y, -0.004f), new Vector2(0.26f, 0.26f), tile, color, -2, () => ShowPage(target));
        Quad("Tile Icon", content, new Vector3(x, y + 0.004f, -0.008f), new Vector2(0.15f, 0.15f), Color.white, 0, RippedUi.Icon(icon));
        Text(content, label, new Vector3(x, y - 0.185f, -0.012f), 0.032f, TextColor, TextAnchor.MiddleCenter);
    }

    private void AppHeader(string title, RippedIcon icon)
    {
        CircleButton(new Vector3(-0.72f, 0.26f, -0.004f), 0.09f, RippedIcon.Back, () => ShowPage(Page.Home));
        Quad("Header Icon", content, new Vector3(-0.6f, 0.26f, -0.008f), new Vector2(0.06f, 0.06f), Gold, 0, RippedUi.Icon(icon));
        Text(content, title, new Vector3(-0.55f, 0.26f, -0.012f), 0.055f, TextColor, TextAnchor.MiddleLeft);
    }

    private void BuildLeaderboard()
    {
        AppHeader("LEADERBOARD", RippedIcon.Trophy);
        List<RippedLeaderboard.Entry> top = RippedLeaderboard.Top(5);

        if (top.Count == 0)
        {
            Quad("Empty Icon", content, new Vector3(0f, 0.04f, -0.006f), new Vector2(0.2f, 0.2f), new Color(1f, 1f, 1f, 0.25f), 0, RippedUi.Icon(RippedIcon.Trophy));
            Text(content, "NO RUNS YET", new Vector3(0f, -0.12f, -0.012f), 0.05f, TextColor, TextAnchor.MiddleCenter);
            Text(content, "SELL CRYSTALS TO CLIMB THE BOARD", new Vector3(0f, -0.2f, -0.012f), 0.032f, DimColor, TextAnchor.MiddleCenter);
            return;
        }

        Color[] medals =
        {
            new Color(1f, 0.78f, 0.22f),
            new Color(0.78f, 0.82f, 0.9f),
            new Color(0.86f, 0.55f, 0.3f),
            new Color(0.4f, 0.47f, 0.62f),
            new Color(0.4f, 0.47f, 0.62f)
        };

        for (int i = 0; i < top.Count; i++)
        {
            float y = 0.12f - i * 0.105f;
            bool mine = top[i].session == session;
            Quad("Row", content, new Vector3(0f, y, -0.002f), new Vector2(1.4f, 0.09f), mine ? new Color(1f, 0.69f, 0.18f, 0.2f) : CardColor, -2, RippedUi.RoundedRect(1.4f, 0.09f, 0.03f));
            Quad("Badge", content, new Vector3(-0.62f, y, -0.006f), new Vector2(0.068f, 0.068f), medals[i], -1, RippedUi.Circle());
            Text(content, (i + 1).ToString(), new Vector3(-0.62f, y, -0.012f), 0.04f, DarkText, TextAnchor.MiddleCenter);
            Text(content, top[i].name, new Vector3(-0.54f, y, -0.012f), 0.045f, mine ? Gold : TextColor, TextAnchor.MiddleLeft);
            Quad("Coin", content, new Vector3(0.64f, y, -0.006f), new Vector2(0.045f, 0.045f), Gold, 0, RippedUi.Icon(RippedIcon.Coin));
            Text(content, top[i].score.ToString(), new Vector3(0.58f, y, -0.012f), 0.045f, TextColor, TextAnchor.MiddleRight);
        }
    }

    private void BuildPalette()
    {
        AppHeader("COLOR", RippedIcon.Palette);

        int selected = 0;
        float bestMatch = float.MaxValue;
        Color current = MonkeProfile.CurrentColor;
        for (int i = 0; i < Swatches.Length; i++)
        {
            Color c = Swatches[i];
            float distance = Mathf.Abs(c.r - current.r) + Mathf.Abs(c.g - current.g) + Mathf.Abs(c.b - current.b);
            if (distance < bestMatch)
            {
                bestMatch = distance;
                selected = i;
            }
        }

        GameObject ringObject = Quad("Selected Ring", content, Vector3.zero, new Vector2(0.2f, 0.2f), Color.white, 1, RippedUi.Ring(0.08f));
        GameObject checkObject = Quad("Selected Check", content, Vector3.zero, new Vector2(0.06f, 0.06f), DarkText, 2, RippedUi.Icon(RippedIcon.Check));
        Vector3 SwatchPosition(int index)
        {
            return new Vector3(((index % 4) - 1.5f) * 0.3f, 0.06f - (index / 4) * 0.26f, 0f);
        }

        Action<int> pick = index =>
        {
            Vector3 p = SwatchPosition(index);
            ringObject.transform.localPosition = new Vector3(p.x, p.y, -0.012f);
            checkObject.transform.localPosition = new Vector3(p.x, p.y, -0.016f);
            MonkeProfile.CurrentColor = Swatches[index];
        };

        for (int i = 0; i < Swatches.Length; i++)
        {
            int index = i;
            Vector3 p = SwatchPosition(i);
            MakeButton(new Vector3(p.x, p.y, -0.006f), new Vector2(0.15f, 0.15f), RippedUi.Circle(), Swatches[i], 0, () => pick(index));
        }

        Vector3 start = SwatchPosition(selected);
        ringObject.transform.localPosition = new Vector3(start.x, start.y, -0.012f);
        checkObject.transform.localPosition = new Vector3(start.x, start.y, -0.016f);

        Text(content, "TAP A COLOR TO TINT YOUR MONKE", new Vector3(0f, -0.38f, -0.012f), 0.032f, DimColor, TextAnchor.MiddleCenter);
    }

    private void BuildHands()
    {
        AppHeader("HANDS", RippedIcon.Hand);

        float speed = player != null ? player.SpeedMultiplier : 1f;
        Row(0.12f, RippedIcon.Bolt, "ARM SPEED");
        Stepper(0.12f, speed.ToString("0.0") + "X", ChangeSpeed, RippedIcon.Minus, RippedIcon.Plus);

        Row(-0.05f, RippedIcon.Hand, "LEFT FINGERS");
        Pill(-0.05f, RollLabel(XRNode.LeftHand), () => TurnCurl(XRNode.LeftHand));

        Row(-0.22f, RippedIcon.Hand, "RIGHT FINGERS");
        Pill(-0.22f, RollLabel(XRNode.RightHand), () => TurnCurl(XRNode.RightHand));

        Text(content, "FINGERS CURLING THE WRONG WAY? TAP TURN UNTIL THEY CLOSE INTO THE PALM", new Vector3(0f, -0.37f, -0.012f), 0.028f, DimColor, TextAnchor.MiddleCenter);
    }

    private void BuildCalibrate()
    {
        AppHeader("CALIBRATE", RippedIcon.Sliders);
        rowScale = 0.78f;

        Row(0.14f, RippedIcon.Person, "ARM SPREAD");
        Stepper(0.14f, Percent(HandCalibration.ArmSpread), direction =>
        {
            HandCalibration.ArmSpread = Mathf.Round((HandCalibration.ArmSpread + direction * 0.1f) * 10f) / 10f;
            return Percent(HandCalibration.ArmSpread);
        }, RippedIcon.Minus, RippedIcon.Plus);

        Row(0.02f, RippedIcon.Hand, "HAND SIZE");
        Stepper(0.02f, Percent(HandCalibration.HandSize), direction =>
        {
            HandCalibration.HandSize = Mathf.Round((HandCalibration.HandSize + direction * 0.1f) * 10f) / 10f;
            return Percent(HandCalibration.HandSize);
        }, RippedIcon.Minus, RippedIcon.Plus);

        Row(-0.1f, RippedIcon.Hand, "TILT");
        Stepper(-0.1f, Degrees(HandCalibration.Tilt), direction =>
        {
            HandCalibration.Tilt += direction * 15f;
            return Degrees(HandCalibration.Tilt);
        }, RippedIcon.Minus, RippedIcon.Plus);

        Row(-0.22f, RippedIcon.Hand, "ROLL");
        Stepper(-0.22f, Degrees(HandCalibration.Roll), direction =>
        {
            HandCalibration.Roll += direction * 15f;
            return Degrees(HandCalibration.Roll);
        }, RippedIcon.Minus, RippedIcon.Plus);

        Row(-0.34f, RippedIcon.Hand, "TURN");
        Stepper(-0.34f, Degrees(HandCalibration.Turn), direction =>
        {
            HandCalibration.Turn += direction * 15f;
            return Degrees(HandCalibration.Turn);
        }, RippedIcon.Minus, RippedIcon.Plus);

        rowScale = 1f;
    }

    private static string Degrees(float value)
    {
        return Mathf.RoundToInt(value) + " DEG";
    }

    private void BuildSettings()
    {
        AppHeader("SETTINGS", RippedIcon.Gear);

        Row(0.12f, RippedIcon.Speaker, "VOLUME");
        Stepper(0.12f, Percent(AudioListener.volume), ChangeVolume, RippedIcon.Minus, RippedIcon.Plus);

        Row(-0.05f, RippedIcon.Monitor, "GRAPHICS");
        Pill(-0.05f, GraphicsLabel(), ToggleGraphics);

        Row(-0.22f, RippedIcon.Person, "NAME");
        Stepper(-0.22f, MonkeProfile.CurrentName, CycleName, RippedIcon.Back, RippedIcon.Next);

        Text(content, "SETTINGS SAVE AUTOMATICALLY", new Vector3(0f, -0.37f, -0.012f), 0.03f, DimColor, TextAnchor.MiddleCenter);
    }

    private void Row(float y, RippedIcon icon, string label)
    {
        float height = 0.14f * rowScale;
        Quad("Row", content, new Vector3(0f, y, -0.002f), new Vector2(1.4f, height), CardColor, -2, RippedUi.RoundedRect(1.4f, height, height * 0.29f));
        Quad("Row Icon", content, new Vector3(-0.62f, y, -0.006f), new Vector2(0.075f * rowScale, 0.075f * rowScale), Gold, 0, RippedUi.Icon(icon));
        Text(content, label, new Vector3(-0.54f, y, -0.012f), 0.05f * rowScale, TextColor, TextAnchor.MiddleLeft);
    }

    private void Stepper(float y, string initial, Func<int, string> step, RippedIcon left, RippedIcon right)
    {
        TextMesh value = Text(content, initial, new Vector3(0.43f, y, -0.012f), 0.045f * rowScale, Gold, TextAnchor.MiddleCenter);
        CircleButton(new Vector3(0.2f, y, -0.004f), 0.095f * rowScale, left, () => value.text = step(-1));
        CircleButton(new Vector3(0.66f, y, -0.004f), 0.095f * rowScale, right, () => value.text = step(1));
    }

    private void Pill(float y, string label, Func<string> action)
    {
        Btn button = MakeButton(new Vector3(0.43f, y, -0.004f), new Vector2(0.44f, 0.09f), RippedUi.RoundedRect(0.44f, 0.09f, 0.045f), Gold, -1, null);
        TextMesh text = Text(content, label, new Vector3(0.43f, y, -0.012f), 0.04f, DarkText, TextAnchor.MiddleCenter);
        button.onPress = () => text.text = action();
    }

    private void CircleButton(Vector3 position, float diameter, RippedIcon icon, Action onPress)
    {
        MakeButton(position, new Vector2(diameter, diameter), RippedUi.Circle(), ChipColor, -1, onPress);
        Quad("Button Icon", content, new Vector3(position.x, position.y, position.z - 0.004f), new Vector2(diameter * 0.52f, diameter * 0.52f), Color.white, 0, RippedUi.Icon(icon));
    }

    private string ChangeVolume(int direction)
    {
        float value = Mathf.Clamp01(Mathf.Round((AudioListener.volume + direction * 0.1f) * 10f) / 10f);
        AudioListener.volume = value;
        PlayerPrefs.SetFloat(VolumeKey, value);
        return Percent(value);
    }

    private string ChangeSpeed(int direction)
    {
        if (player == null)
        {
            return "1.0X";
        }

        float value = Mathf.Clamp(Mathf.Round((player.SpeedMultiplier + direction * 0.1f) * 10f) / 10f, 0.5f, 2f);
        player.SpeedMultiplier = value;
        PlayerPrefs.SetFloat(SpeedKey, value);
        return value.ToString("0.0") + "X";
    }

    private string CycleName(int direction)
    {
        int index = Array.IndexOf(Names, MonkeProfile.CurrentName);
        index = (index + direction + Names.Length) % Names.Length;
        MonkeProfile.CurrentName = Names[index];
        return Names[index];
    }

    private static string Percent(float value)
    {
        return Mathf.RoundToInt(value * 100f) + "%";
    }

    private static string GraphicsLabel()
    {
        return PlayerPrefs.GetInt(GraphicsKey, 1) == 1 ? "HIGH" : "LOW";
    }

    private string ToggleGraphics()
    {
        bool high = PlayerPrefs.GetInt(GraphicsKey, 1) != 1;
        PlayerPrefs.SetInt(GraphicsKey, high ? 1 : 0);
        ApplyGraphics(high);
        return GraphicsLabel();
    }

    private static void ApplyGraphics(bool high)
    {
        Volume[] volumes = FindObjectsByType<Volume>(FindObjectsSortMode.None);
        for (int i = 0; i < volumes.Length; i++)
        {
            if (volumes[i].name == "RIPPED_PostFX")
            {
                volumes[i].enabled = high;
            }
        }

        if (RenderSettings.sun != null)
        {
            RenderSettings.sun.shadows = high ? LightShadows.Soft : LightShadows.None;
        }
    }

    private static string RollLabel(XRNode node)
    {
        return "TURN  " + Mathf.RoundToInt(HandFingerCurl.SavedRoll(node)) + " DEG";
    }

    private static string TurnCurl(XRNode node)
    {
        float next = (HandFingerCurl.SavedRoll(node) + 90f) % 360f;
        HandFingerCurl.SetRoll(node, next);
        return RollLabel(node);
    }

    private void Update()
    {
        if (screen == null)
        {
            return;
        }

        if (Time.unscaledTime >= nextClock)
        {
            nextClock = Time.unscaledTime + 1f;
            clockText.text = DateTime.Now.ToString("HH:mm");
        }

        if (openTimer < 1f)
        {
            openTimer = Mathf.Min(1f, openTimer + Time.deltaTime * 6f);
            float eased = 1f - (1f - openTimer) * (1f - openTimer);
            content.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, eased);
        }

        UpdateRipple();

        Camera viewer = Camera.main;
        if (viewer == null || (viewer.transform.position - screen.position).sqrMagnitude > 36f)
        {
            cursor.gameObject.SetActive(false);
            return;
        }

        UpdateCursor();
        UpdateButtons();
    }

    private void UpdateCursor()
    {
        bool found = false;
        float bestDepth = float.MaxValue;
        Vector3 bestLocal = Vector3.zero;

        for (int i = 0; i < hands.Length; i++)
        {
            GrabHand hand = hands[i];
            if (hand == null || hand.HandTransform == null)
            {
                continue;
            }

            Vector3 local = screen.InverseTransformPoint(hand.HandTransform.position);
            float depth = -local.z * screenScale;
            if (Mathf.Abs(local.x) <= DesignWidth * 0.5f && Mathf.Abs(local.y) <= DesignHeight * 0.5f && depth > -0.05f && depth < 0.18f && depth < bestDepth)
            {
                found = true;
                bestDepth = depth;
                bestLocal = local;
            }
        }

        cursor.gameObject.SetActive(found);
        if (!found)
        {
            return;
        }

        float closeness = Mathf.InverseLerp(0.18f, 0.03f, bestDepth);
        cursor.localPosition = new Vector3(bestLocal.x, bestLocal.y, -0.03f);
        float size = Mathf.Lerp(0.1f, 0.045f, closeness);
        cursor.localScale = new Vector3(size, size, 1f);
        cursorMaterial.color = new Color(1f, 1f, 1f, 0.15f + closeness * 0.5f);
    }

    private void StartRipple(Vector3 local)
    {
        rippleTimer = 0.35f;
        ripple.gameObject.SetActive(true);
        ripple.localPosition = new Vector3(local.x, local.y, -0.028f);
    }

    private void UpdateRipple()
    {
        if (rippleTimer <= 0f)
        {
            return;
        }

        rippleTimer -= Time.deltaTime;
        float t = 1f - Mathf.Clamp01(rippleTimer / 0.35f);
        float size = Mathf.Lerp(0.05f, 0.22f, t);
        ripple.localScale = new Vector3(size, size, 1f);
        rippleMaterial.color = new Color(1f, 1f, 1f, (1f - t) * 0.6f);
        if (rippleTimer <= 0f)
        {
            ripple.gameObject.SetActive(false);
        }
    }

    private void UpdateButtons()
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            Btn button = buttons[i];
            if (button.visual == null || button.renderer == null)
            {
                continue;
            }

            GrabHand touching = null;
            for (int h = 0; h < hands.Length; h++)
            {
                GrabHand hand = hands[h];
                if (hand == null || hand.HandTransform == null)
                {
                    continue;
                }

                Vector3 local = button.visual.InverseTransformPoint(hand.HandTransform.position);
                float depth = local.z * screenScale;
                if (Mathf.Abs(local.x) < 0.5f && Mathf.Abs(local.y) < 0.5f && depth < 0.03f && depth > -0.12f)
                {
                    touching = hand;
                    break;
                }
            }

            bool inside = touching != null;
            Color target = inside ? Color.Lerp(button.baseColor, Color.white, 0.3f) : button.baseColor;
            target.a = button.baseColor.a;
            button.material.color = target;

            button.pushed = Mathf.MoveTowards(button.pushed, 0f, Time.deltaTime * 6f);
            button.visual.localScale = button.restScale * (1f - 0.07f * button.pushed);

            if (inside && !button.inside && Time.time >= button.nextPress)
            {
                button.nextPress = Time.time + 0.35f;
                button.pushed = 1f;
                touching.Pulse(0.6f, 0.08f);
                StartRipple(screen.InverseTransformPoint(touching.HandTransform.position));
                int version = pageVersion;
                if (button.onPress != null)
                {
                    button.onPress();
                }

                if (version != pageVersion)
                {
                    return;
                }
            }

            button.inside = inside;
        }
    }

    private static float Size(float height)
    {
        return height / 8f;
    }

    private TextMesh Text(Transform parent, string text, Vector3 position, float height, Color color, TextAnchor anchor)
    {
        TextMesh mesh = TextFactory.Create(parent, "Text", text, position, Size(height), color, anchor);
        mesh.GetComponent<MeshRenderer>().sortingOrder = 5;
        return mesh;
    }

    private GameObject Quad(string objectName, Transform parent, Vector3 localPosition, Vector2 size, Color color, int order, Texture2D texture)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = objectName;
        Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(parent, false);
        quad.transform.localPosition = localPosition;
        quad.transform.localScale = new Vector3(size.x, size.y, 1f);

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            shader = Shader.Find("UI/Default");
        }

        Material material = new Material(shader);
        material.color = color;
        if (texture != null)
        {
            material.mainTexture = texture;
        }

        sink.Add(material);
        MeshRenderer meshRenderer = quad.GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.sortingOrder = order;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        return quad;
    }

    private Btn MakeButton(Vector3 position, Vector2 size, Texture2D texture, Color color, int order, Action onPress)
    {
        GameObject quad = Quad("Button", content, position, size, color, order, texture);
        Renderer buttonRenderer = quad.GetComponent<Renderer>();
        Btn button = new Btn
        {
            visual = quad.transform,
            renderer = buttonRenderer,
            material = buttonRenderer.sharedMaterial,
            baseColor = color,
            onPress = onPress,
            restScale = quad.transform.localScale
        };
        buttons.Add(button);
        return button;
    }
}
