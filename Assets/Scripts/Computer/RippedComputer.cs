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
    public const float GlassCenterFront = 0.0671f;
    public const float GlassRadius = 8f;

    private const float DesignWidth = 1.6f;
    private const float DesignHeight = 0.87f;
    private const float TouchFront = 0.05f;
    private const float TouchBehind = 0.04f;
    private const string VolumeKey = "ripped.volume";
    private const string SpeedKey = "ripped.armspeed";
    private const string GraphicsKey = "ripped.graphics";

    private static readonly Color Background = new Color(0.055f, 0.07f, 0.12f);
    private static readonly Color Gold = new Color(1f, 0.69f, 0.18f);
    private static readonly Color TextColor = new Color(0.94f, 0.96f, 1f);
    private static readonly Color DimColor = new Color(0.58f, 0.65f, 0.8f);
    private static readonly Color DarkText = new Color(0.08f, 0.1f, 0.18f);
    private static readonly Color CardColor = new Color(1f, 1f, 1f, 0.07f);
    private static readonly Color ChipColor = new Color(1f, 1f, 1f, 0.14f);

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
        get { return new Vector3(0f, DeskHeight + 1.25f * ModelScale, -GlassCenterFront * ModelScale - 0.004f); }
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
        public Material material;
        public Color baseColor;
        public Action onPress;
        public Vector2 center;
        public Vector2 size;
        public Vector3 restScale;
        public bool inside;
        public float nextPress;
        public float pushed;
    }

    private readonly List<Btn> buttons = new List<Btn>();
    private readonly List<Material> staticMaterials = new List<Material>();
    private readonly List<Material> pageMaterials = new List<Material>();
    private readonly List<Mesh> staticMeshes = new List<Mesh>();
    private readonly List<Mesh> pageMeshes = new List<Mesh>();
    private readonly string session = Guid.NewGuid().ToString("N");

    private List<Material> materialSink;
    private List<Mesh> meshSink;
    private Transform screen;
    private Transform content;
    private TextMesh coinsText;
    private Transform ripple;
    private Material rippleMaterial;
    private GrabHand[] hands = new GrabHand[0];
    private ArmLocomotion player;
    private Wallet wallet;
    private float screenScale = 1f;
    private float curveRadius = 6f;
    private float rippleTimer;
    private int best;
    private int pageVersion;

    private void Awake()
    {
        AudioListener.volume = PlayerPrefs.GetFloat(VolumeKey, 1f);

        screenScale = (GlassWidth * ModelScale * 0.96f) / DesignWidth;
        curveRadius = GlassRadius * ModelScale / screenScale;

        GameObject screenObject = new GameObject("Screen");
        screenObject.transform.SetParent(transform, false);
        screenObject.transform.localPosition = ScreenCenter;
        screenObject.transform.localRotation = Quaternion.identity;
        screenObject.transform.localScale = Vector3.one * screenScale;
        screen = screenObject.transform;

        materialSink = staticMaterials;
        meshSink = staticMeshes;

        Quad("Background", screen, Vector3.zero, new Vector2(DesignWidth, DesignHeight), Background, -5, RippedUi.RoundedRect(DesignWidth, DesignHeight, 0.04f));
        Text(screen, "TERMINAL", new Vector3(-0.74f, 0.385f, -0.012f), 0.032f, DimColor, TextAnchor.MiddleLeft);
        Quad("Coin Icon", screen, new Vector3(0.6f, 0.385f, -0.006f), new Vector2(0.04f, 0.04f), Gold, 0, RippedUi.Icon(RippedIcon.Coin));
        coinsText = Text(screen, "--", new Vector3(0.74f, 0.385f, -0.012f), 0.034f, TextColor, TextAnchor.MiddleRight);

        GameObject rippleObject = Quad("Ripple", screen, Vector3.zero, new Vector2(0.1f, 0.1f), new Color(1f, 1f, 1f, 0f), 9, RippedUi.Ring(0.12f));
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
        DestroyAssets(staticMaterials, staticMeshes);
        DestroyAssets(pageMaterials, pageMeshes);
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

    private static void DestroyAssets(List<Material> materials, List<Mesh> meshes)
    {
        for (int i = 0; i < materials.Count; i++)
        {
            if (materials[i] != null)
            {
                Destroy(materials[i]);
            }
        }

        for (int i = 0; i < meshes.Count; i++)
        {
            if (meshes[i] != null)
            {
                Destroy(meshes[i]);
            }
        }

        materials.Clear();
        meshes.Clear();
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

    private float Sag(float x)
    {
        float r = curveRadius;
        return r - Mathf.Sqrt(Mathf.Max(r * r - x * x, 0.0001f));
    }

    private float Yaw(float x)
    {
        return Mathf.Asin(Mathf.Clamp(x / curveRadius, -1f, 1f)) * Mathf.Rad2Deg;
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
        DestroyAssets(pageMaterials, pageMeshes);
        materialSink = pageMaterials;
        meshSink = pageMeshes;

        GameObject contentObject = new GameObject("Content");
        contentObject.transform.SetParent(screen, false);
        content = contentObject.transform;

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
        AppTile(0, "LEADERBOARD", RippedIcon.Trophy, new Color(1f, 0.69f, 0.18f), Page.Leaderboard);
        AppTile(1, "COLOR", RippedIcon.Palette, new Color(0.65f, 0.42f, 1f), Page.Palette);
        AppTile(2, "HANDS", RippedIcon.Hand, new Color(0.18f, 0.82f, 0.75f), Page.Hands);
        AppTile(3, "CALIBRATE", RippedIcon.Sliders, new Color(1f, 0.45f, 0.5f), Page.Calibrate);
        AppTile(4, "SETTINGS", RippedIcon.Gear, new Color(0.42f, 0.55f, 1f), Page.Settings);
    }

    private void AppTile(int index, string label, RippedIcon icon, Color color, Page target)
    {
        float x = (index - 2f) * 0.3f;
        float y = 0.03f;
        Vector2 size = new Vector2(0.24f, 0.24f);

        MakeButton(new Vector3(x, y, -0.004f), size, RippedUi.RoundedRect(size.x, size.y, 0.06f), color, -2, () => ShowPage(target));
        Quad("Tile Icon", content, new Vector3(x, y, -0.008f), new Vector2(0.13f, 0.13f), Color.white, 0, RippedUi.Icon(icon));
        Text(content, label, new Vector3(x, y - 0.17f, -0.012f), 0.03f, TextColor, TextAnchor.MiddleCenter);
    }

    private void AppHeader(string title)
    {
        CircleButton(new Vector3(-0.72f, 0.29f, -0.004f), 0.085f, RippedIcon.Back, () => ShowPage(Page.Home));
        Text(content, title, new Vector3(-0.64f, 0.29f, -0.012f), 0.05f, TextColor, TextAnchor.MiddleLeft);
    }

    private void BuildLeaderboard()
    {
        AppHeader("LEADERBOARD");
        List<RippedLeaderboard.Entry> top = RippedLeaderboard.Top(5);

        if (top.Count == 0)
        {
            Text(content, "NO RUNS YET", new Vector3(0f, -0.02f, -0.012f), 0.05f, TextColor, TextAnchor.MiddleCenter);
            Text(content, "SELL CRYSTALS TO CLIMB THE BOARD", new Vector3(0f, -0.1f, -0.012f), 0.03f, DimColor, TextAnchor.MiddleCenter);
            return;
        }

        for (int i = 0; i < top.Count; i++)
        {
            float y = 0.14f - i * 0.1f;
            bool mine = top[i].session == session;
            Quad("Row", content, new Vector3(0f, y, -0.002f), new Vector2(1.4f, 0.085f), CardColor, -2, RippedUi.RoundedRect(1.4f, 0.085f, 0.03f));
            Text(content, (i + 1).ToString(), new Vector3(-0.64f, y, -0.012f), 0.04f, DimColor, TextAnchor.MiddleCenter);
            Text(content, top[i].name, new Vector3(-0.55f, y, -0.012f), 0.042f, mine ? Gold : TextColor, TextAnchor.MiddleLeft);
            Quad("Coin", content, new Vector3(0.64f, y, -0.006f), new Vector2(0.04f, 0.04f), Gold, 0, RippedUi.Icon(RippedIcon.Coin));
            Text(content, top[i].score.ToString(), new Vector3(0.58f, y, -0.012f), 0.042f, TextColor, TextAnchor.MiddleRight);
        }
    }

    private void BuildPalette()
    {
        AppHeader("COLOR");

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

        GameObject ringObject = Quad("Selected Ring", content, Vector3.zero, new Vector2(0.18f, 0.18f), Color.white, 1, RippedUi.Ring(0.07f));

        Vector3 SwatchPosition(int index)
        {
            return new Vector3(((index % 4) - 1.5f) * 0.28f, 0.06f - (index / 4) * 0.24f, 0f);
        }

        Action<int> pick = index =>
        {
            Vector3 p = SwatchPosition(index);
            PlaceElement(ringObject.transform, new Vector3(p.x, p.y, -0.012f));
            MonkeProfile.CurrentColor = Swatches[index];
        };

        for (int i = 0; i < Swatches.Length; i++)
        {
            int index = i;
            Vector3 p = SwatchPosition(i);
            MakeButton(new Vector3(p.x, p.y, -0.006f), new Vector2(0.14f, 0.14f), RippedUi.Circle(), Swatches[i], 0, () => pick(index));
        }

        Vector3 start = SwatchPosition(selected);
        PlaceElement(ringObject.transform, new Vector3(start.x, start.y, -0.012f));
        Text(content, "TAP A COLOR TO TINT YOUR MONKE", new Vector3(0f, -0.36f, -0.012f), 0.03f, DimColor, TextAnchor.MiddleCenter);
    }

    private void BuildHands()
    {
        AppHeader("HANDS");

        float speed = player != null ? player.SpeedMultiplier : 1f;
        Row(0.14f, "ARM SPEED", 0.12f);
        Stepper(0.14f, speed.ToString("0.0") + "X", ChangeSpeed, RippedIcon.Minus, RippedIcon.Plus, 1f);

        Row(-0.02f, "LEFT FINGERS", 0.12f);
        Pill(-0.02f, RollLabel(XRNode.LeftHand), () => TurnCurl(XRNode.LeftHand));

        Row(-0.18f, "RIGHT FINGERS", 0.12f);
        Pill(-0.18f, RollLabel(XRNode.RightHand), () => TurnCurl(XRNode.RightHand));

        Text(content, "FINGERS CURLING THE WRONG WAY? TAP TURN UNTIL THEY CLOSE INTO THE PALM", new Vector3(0f, -0.34f, -0.012f), 0.026f, DimColor, TextAnchor.MiddleCenter);
    }

    private void BuildCalibrate()
    {
        AppHeader("CALIBRATE");
        float scale = 0.8f;

        Row(0.16f, "ARM SPREAD", 0.1f);
        Stepper(0.16f, Percent(HandCalibration.ArmSpread), direction =>
        {
            HandCalibration.ArmSpread = Mathf.Round((HandCalibration.ArmSpread + direction * 0.1f) * 10f) / 10f;
            return Percent(HandCalibration.ArmSpread);
        }, RippedIcon.Minus, RippedIcon.Plus, scale);

        Row(0.04f, "HAND SIZE", 0.1f);
        Stepper(0.04f, Percent(HandCalibration.HandSize), direction =>
        {
            HandCalibration.HandSize = Mathf.Round((HandCalibration.HandSize + direction * 0.1f) * 10f) / 10f;
            return Percent(HandCalibration.HandSize);
        }, RippedIcon.Minus, RippedIcon.Plus, scale);

        Row(-0.08f, "TILT", 0.1f);
        Stepper(-0.08f, Degrees(HandCalibration.Tilt), direction =>
        {
            HandCalibration.Tilt += direction * 15f;
            return Degrees(HandCalibration.Tilt);
        }, RippedIcon.Minus, RippedIcon.Plus, scale);

        Row(-0.2f, "ROLL", 0.1f);
        Stepper(-0.2f, Degrees(HandCalibration.Roll), direction =>
        {
            HandCalibration.Roll += direction * 15f;
            return Degrees(HandCalibration.Roll);
        }, RippedIcon.Minus, RippedIcon.Plus, scale);

        Row(-0.32f, "TURN", 0.1f);
        Stepper(-0.32f, Degrees(HandCalibration.Turn), direction =>
        {
            HandCalibration.Turn += direction * 15f;
            return Degrees(HandCalibration.Turn);
        }, RippedIcon.Minus, RippedIcon.Plus, scale);
    }

    private void BuildSettings()
    {
        AppHeader("SETTINGS");

        Row(0.15f, "VOLUME", 0.11f);
        Stepper(0.15f, Percent(AudioListener.volume), ChangeVolume, RippedIcon.Minus, RippedIcon.Plus, 0.9f);

        Row(0.01f, "BRIGHTNESS", 0.11f);
        Stepper(0.01f, Percent(HandCalibration.Brightness), direction =>
        {
            HandCalibration.Brightness = Mathf.Round((HandCalibration.Brightness + direction * 0.2f) * 10f) / 10f;
            return Percent(HandCalibration.Brightness);
        }, RippedIcon.Minus, RippedIcon.Plus, 0.9f);

        Row(-0.13f, "GRAPHICS", 0.11f);
        Pill(-0.13f, GraphicsLabel(), ToggleGraphics);

        Row(-0.27f, "NAME", 0.11f);
        Stepper(-0.27f, MonkeProfile.CurrentName, CycleName, RippedIcon.Back, RippedIcon.Next, 0.9f);
    }

    private void Row(float y, string label, float height)
    {
        Quad("Row", content, new Vector3(0f, y, -0.002f), new Vector2(1.4f, height), CardColor, -2, RippedUi.RoundedRect(1.4f, height, height * 0.3f));
        Text(content, label, new Vector3(-0.64f, y, -0.012f), 0.042f, TextColor, TextAnchor.MiddleLeft);
    }

    private void Stepper(float y, string initial, Func<int, string> step, RippedIcon left, RippedIcon right, float scale)
    {
        TextMesh value = Text(content, initial, new Vector3(0.43f, y, -0.012f), 0.04f, Gold, TextAnchor.MiddleCenter);
        CircleButton(new Vector3(0.2f, y, -0.004f), 0.085f * scale, left, () => value.text = step(-1));
        CircleButton(new Vector3(0.66f, y, -0.004f), 0.085f * scale, right, () => value.text = step(1));
    }

    private void Pill(float y, string label, Func<string> action)
    {
        Vector2 size = new Vector2(0.44f, 0.08f);
        Btn button = MakeButton(new Vector3(0.43f, y, -0.004f), size, RippedUi.RoundedRect(size.x, size.y, 0.04f), Gold, -1, null);
        TextMesh text = Text(content, label, new Vector3(0.43f, y, -0.012f), 0.036f, DarkText, TextAnchor.MiddleCenter);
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

    private static string Degrees(float value)
    {
        return Mathf.RoundToInt(value) + " DEG";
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

        UpdateRipple();

        Camera viewer = Camera.main;
        if (viewer == null || (viewer.transform.position - screen.position).sqrMagnitude > 25f)
        {
            return;
        }

        UpdateButtons();
    }

    private void StartRipple(float x, float y)
    {
        rippleTimer = 0.3f;
        ripple.gameObject.SetActive(true);
        PlaceElement(ripple, new Vector3(x, y, -0.03f));
    }

    private void UpdateRipple()
    {
        if (rippleTimer <= 0f)
        {
            return;
        }

        rippleTimer -= Time.deltaTime;
        float t = 1f - Mathf.Clamp01(rippleTimer / 0.3f);
        float size = Mathf.Lerp(0.04f, 0.16f, t);
        ripple.localScale = new Vector3(size, size, 1f);
        rippleMaterial.color = new Color(1f, 1f, 1f, (1f - t) * 0.5f);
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
            if (button.visual == null)
            {
                continue;
            }

            GrabHand touching = null;
            Vector3 touchPoint = Vector3.zero;
            for (int h = 0; h < hands.Length; h++)
            {
                GrabHand hand = hands[h];
                if (hand == null || hand.HandTransform == null)
                {
                    continue;
                }

                Vector3 local = screen.InverseTransformPoint(hand.HandTransform.position);
                if (Mathf.Abs(local.x - button.center.x) > button.size.x * 0.5f || Mathf.Abs(local.y - button.center.y) > button.size.y * 0.5f)
                {
                    continue;
                }

                float front = (-Sag(local.x) - local.z) * screenScale;
                if (front < TouchFront && front > -TouchBehind)
                {
                    touching = hand;
                    touchPoint = local;
                    break;
                }
            }

            bool inside = touching != null;

            button.pushed = Mathf.MoveTowards(button.pushed, 0f, Time.deltaTime * 5f);
            button.visual.localScale = button.restScale * (1f - 0.08f * button.pushed);
            Color shown = Color.Lerp(button.baseColor, Color.white, 0.35f * button.pushed);
            shown.a = button.baseColor.a;
            button.material.color = shown;

            if (inside && !button.inside && Time.time >= button.nextPress)
            {
                button.nextPress = Time.time + 0.35f;
                button.pushed = 1f;
                touching.Pulse(0.6f, 0.08f);
                StartRipple(touchPoint.x, touchPoint.y);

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

    private void PlaceElement(Transform element, Vector3 designPosition)
    {
        element.localPosition = new Vector3(designPosition.x, designPosition.y, designPosition.z - Sag(designPosition.x));
    }

    private TextMesh Text(Transform parent, string text, Vector3 position, float height, Color color, TextAnchor anchor)
    {
        TextMesh mesh = TextFactory.Create(parent, "Text", text, position, Size(height), color, anchor);
        mesh.GetComponent<MeshRenderer>().sortingOrder = 5;
        mesh.transform.localPosition = new Vector3(position.x, position.y, position.z - Sag(position.x));
        mesh.transform.localRotation = Quaternion.Euler(0f, Yaw(position.x), 0f);
        return mesh;
    }

    private Mesh CurvedQuad(float centerX, float width)
    {
        int segments = Mathf.Clamp(Mathf.CeilToInt(width / 0.08f), 1, 40);
        Vector3[] vertices = new Vector3[(segments + 1) * 2];
        Vector2[] uv = new Vector2[vertices.Length];
        int[] triangles = new int[segments * 6];
        float baseSag = Sag(centerX);

        for (int i = 0; i <= segments; i++)
        {
            float u = i / (float)segments;
            float local = u - 0.5f;
            float z = -(Sag(centerX + local * width) - baseSag);
            vertices[i * 2] = new Vector3(local, -0.5f, z);
            vertices[i * 2 + 1] = new Vector3(local, 0.5f, z);
            uv[i * 2] = new Vector2(u, 0f);
            uv[i * 2 + 1] = new Vector2(u, 1f);
        }

        for (int i = 0; i < segments; i++)
        {
            int a = i * 2;
            int t = i * 6;
            triangles[t] = a;
            triangles[t + 1] = a + 1;
            triangles[t + 2] = a + 3;
            triangles[t + 3] = a;
            triangles[t + 4] = a + 3;
            triangles[t + 5] = a + 2;
        }

        Mesh mesh = new Mesh();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        meshSink.Add(mesh);
        return mesh;
    }

    private GameObject Quad(string objectName, Transform parent, Vector3 position, Vector2 size, Color color, int order, Texture2D texture)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = objectName;
        Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(parent, false);
        quad.transform.localPosition = new Vector3(position.x, position.y, position.z - Sag(position.x));
        quad.transform.localScale = new Vector3(size.x, size.y, 1f);
        quad.GetComponent<MeshFilter>().sharedMesh = CurvedQuad(position.x, size.x);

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

        materialSink.Add(material);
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
        Btn button = new Btn
        {
            visual = quad.transform,
            material = quad.GetComponent<Renderer>().sharedMaterial,
            baseColor = color,
            onPress = onPress,
            center = new Vector2(position.x, position.y),
            size = size,
            restScale = quad.transform.localScale
        };
        buttons.Add(button);
        return button;
    }
}
