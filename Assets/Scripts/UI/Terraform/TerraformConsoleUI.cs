using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// The terraforming control centre, opened with E on the shuttle's holo table / life support console
/// (<see cref="TerraformConsole"/>). A holographic, cyan-violet screen built in code. Raw numbers are avoided:
/// - the planet hologram turns from red desert to blue and green, and the overall progress is a percentage with
///   seven stage pips (Red Desert … Living World);
/// - each of the six planet values is a named level ("Thin air → Breathable → Earth-like") with a segmented gauge
///   (one segment per level, the current one filling up) and a trend arrow (steady / rising / rising fast);
/// - milestones have their own progress bars;
/// - a line chart shows, for the last six minutes, how close every value is to its Earth-like level (0–100 %),
///   each in its own colour with a legend and time axis.
/// Values update live (the game keeps running; movement and look are blocked). E or Esc closes it.
/// </summary>
public class TerraformConsoleUI : MonoBehaviour
{
    public static TerraformConsoleUI Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.open;

    // palette: deep space blue, holographic cyan, violet, mint
    static readonly Color Bg = new Color(0.015f, 0.04f, 0.075f, 0.95f);
    static readonly Color CardBg = new Color(0.04f, 0.1f, 0.16f, 0.85f);
    static readonly Color Cyan = new Color(0.3f, 0.92f, 1f);
    static readonly Color Violet = new Color(0.72f, 0.5f, 1f);
    static readonly Color Mint = new Color(0.45f, 1f, 0.7f);
    static readonly Color TextMain = new Color(0.88f, 0.96f, 1f);
    static readonly Color TextDim = new Color(0.55f, 0.72f, 0.82f);
    static readonly Color Off = new Color(1f, 1f, 1f, 0.08f);

    struct Stage { public float at; public string tr, en; }
    static readonly Stage[] Stages =
    {
        new Stage { at = 0f, tr = "Kızıl Çöl", en = "Red Desert" },
        new Stage { at = 50f, tr = "İlk Nefes", en = "First Breath" },
        new Stage { at = 200f, tr = "Isınan Gezegen", en = "Warming World" },
        new Stage { at = 500f, tr = "Nemli Atmosfer", en = "Humid Skies" },
        new Stage { at = 1000f, tr = "Yeşeren Vadiler", en = "Greening Valleys" },
        new Stage { at = 2000f, tr = "Mavi Gökyüzü", en = "Blue Skies" },
        new Stage { at = 4000f, tr = "Yaşanabilir Gezegen", en = "Habitable Planet" },
    };

    struct Milestone { public string tr, en; public PlanetStat a; public float av; public PlanetStat b; public float bv; }
    static readonly Milestone[] Milestones =
    {
        new Milestone { tr = "Çim filizlenir", en = "Grass sprouts", a = PlanetStat.Plants, av = VegetationSystem.GrassStart, bv = 0f },
        new Milestone { tr = "Tarlalarda çiçek", en = "Flowers in the fields", a = PlanetStat.Plants, av = VegetationSystem.FlowersNearField, bv = 0f },
        new Milestone { tr = "Arılar çalışır", en = "Bees get to work", a = PlanetStat.Plants, av = 40f, bv = 0f },
        new Milestone { tr = "Kelebekler uçar", en = "Butterflies fly", a = PlanetStat.Plants, av = 60f, b = PlanetStat.Oxygen, bv = 30f },
        new Milestone { tr = "Yağmur başlar", en = "First rain", a = PlanetStat.Water, av = WeatherSystem.WaterStart, b = PlanetStat.Pressure, bv = WeatherSystem.PressureStart },
        new Milestone { tr = "Her yerde çiçek", en = "Flowers everywhere", a = PlanetStat.Plants, av = VegetationSystem.FlowersEverywhere, bv = 0f },
        new Milestone { tr = "Yabani ağaçlar", en = "Wild trees", a = PlanetStat.Plants, av = VegetationSystem.TreesPlants, b = PlanetStat.Oxygen, bv = VegetationSystem.TreesOxygen },
        new Milestone { tr = "Fidanlar büyür", en = "Saplings grow", a = PlanetStat.Heat, av = 10f, b = PlanetStat.Water, bv = 10f },
    };

    // the six values as named levels: level i starts at at[i]; the last one is "Earth-like"
    struct Tier { public float at; public string tr, en; }
    static Tier L(float at, string tr, string en) => new Tier { at = at, tr = tr, en = en };
    static readonly PlanetStat[] CardStats = { PlanetStat.Oxygen, PlanetStat.Heat, PlanetStat.Pressure, PlanetStat.Biomass, PlanetStat.Water, PlanetStat.Plants };
    static readonly Tier[][] Tiers =
    {
        new[] { L(0f, "Oksijen yok", "No oxygen"), L(30f, "İz miktarda", "Traces"), L(60f, "Çok ince", "Very thin"), L(150f, "Solunabilir", "Breathable"), L(400f, "Dünya gibi", "Earth-like") },
        new[] { L(0f, "Donmuş", "Frozen"), L(10f, "Buz gibi", "Icy"), L(50f, "Serin", "Cool"), L(150f, "Ilık", "Mild"), L(400f, "Dünya gibi", "Earth-like") },
        new[] { L(0f, "Neredeyse boşluk", "Near vacuum"), L(25f, "Çok ince", "Very thin"), L(100f, "İnce", "Thin"), L(250f, "Yoğun", "Dense"), L(600f, "Dünya gibi", "Earth-like") },
        new[] { L(0f, "Cansız", "Lifeless"), L(20f, "Mikroplar", "Microbes"), L(100f, "Canlanan toprak", "Living soil"), L(300f, "Zengin", "Rich"), L(800f, "Bereketli", "Thriving") },
        new[] { L(0f, "Kupkuru", "Bone dry"), L(10f, "Buz", "Ice"), L(40f, "Nemli", "Damp"), L(150f, "Göller", "Lakes"), L(400f, "Denizler", "Seas") },
        new[] { L(0f, "Çıplak", "Barren"), L(5f, "Filizler", "Sprouts"), L(40f, "Çimenlik", "Meadows"), L(150f, "Çiçekli", "Blooming"), L(200f, "Ağaçlık", "Wooded"), L(500f, "Yemyeşil", "Lush") },
    };
    static readonly Color[] CardColors =
    {
        new Color(0.35f, 0.9f, 1f), new Color(1f, 0.45f, 0.5f), new Color(0.72f, 0.55f, 1f),
        new Color(0.7f, 1f, 0.35f), new Color(0.35f, 0.6f, 1f), new Color(0.35f, 1f, 0.55f),
    };

    class StatCard { public TMP_Text level, trend; public Image[] segments; public Image[] arrows; public Image glow; }

    // history of every value as "% of Earth-like", one sample every 5 s (kept across openings)
    static readonly List<float>[] history = { new List<float>(), new List<float>(), new List<float>(), new List<float>(), new List<float>(), new List<float>() };
    static float nextSample;
    const int HistoryLength = 72;
    const int ChartW = 600, ChartH = 150;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { Instance = null; foreach (var h in history) h.Clear(); nextSample = 0f; }

    bool open;
    float fade, refreshAt;
    Canvas canvas;
    CanvasGroup group;
    TMP_FontAsset font;
    Sprite rounded, circle, ring, diamond, triangle;
    RawImage planet;
    Texture2D planetTex, chartTex;
    float[] heights; const int HW = 192, HH = 96, PS = 220;
    float planetSpin;
    RectTransform ringA, ringB;
    Image indexRing;
    TMP_Text indexValue, stageName, stageNext, subtitle, statusText;
    readonly List<Image> stagePips = new List<Image>();
    readonly StatCard[] cards = new StatCard[6];
    readonly List<(Image check, TMP_Text label, Image fill, TMP_Text pct)> milestoneRows = new List<(Image, TMP_Text, Image, TMP_Text)>();
    InputAction cancelAction, interactAction;

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");
    static string T(string tr, string en) => Tr ? tr : en;

    /// <summary>Opens the console (creates it on first use).</summary>
    public static void Open()
    {
        if (Instance == null) new GameObject("Terraform Console UI").AddComponent<TerraformConsoleUI>();
        Instance.SetOpen(true);
    }

    void Awake()
    {
        Instance = this;
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        interactAction = InputSystem.actions.FindAction("Player/Interact", false);
        Build();
    }

    void OnDestroy()
    {
        if (open) GameplayInput.Unblock(this);
        if (Instance == this) Instance = null;
    }

    // ---- levels ------------------------------------------------------------------------------------------------

    /// <summary>Which level a value is on (0 = lowest) and how far it is towards the next one (0..1).</summary>
    static int LevelOf(int stat, float v, out float within)
    {
        var tiers = Tiers[stat];
        int i = 0;
        while (i < tiers.Length - 1 && v >= tiers[i + 1].at) i++;
        within = i < tiers.Length - 1 ? Mathf.Clamp01((v - tiers[i].at) / (tiers[i + 1].at - tiers[i].at)) : 1f;
        return i;
    }

    /// <summary>How close a value is to its Earth-like (top) level, 0..1, counted in levels so every step weighs the same.</summary>
    static float EarthLike(int stat, float v)
    {
        int lv = LevelOf(stat, v, out float within);
        int steps = Tiers[stat].Length - 1;
        return Mathf.Clamp01((lv + (lv < steps ? within : 0f)) / steps);
    }

    /// <summary>Overall progress through the seven stages, 0..1.</summary>
    static float StageProgress(float index, out int stage, out float within)
    {
        stage = 0;
        for (int i = 0; i < Stages.Length; i++) if (index >= Stages[i].at) stage = i;
        within = stage < Stages.Length - 1 ? Mathf.Clamp01((index - Stages[stage].at) / (Stages[stage + 1].at - Stages[stage].at)) : 1f;
        return Mathf.Clamp01((stage + (stage < Stages.Length - 1 ? within : 0f)) / (Stages.Length - 1));
    }

    /// <summary>Samples the values for the chart even while the console is closed (called by PlanetSystem).</summary>
    public static void Sample()
    {
        var ps = PlanetSystem.Instance;
        if (Time.time < nextSample || ps == null) return;
        nextSample = Time.time + 5f;
        for (int i = 0; i < 6; i++)
        {
            history[i].Add(EarthLike(i, ps.Get(CardStats[i])));
            if (history[i].Count > HistoryLength) history[i].RemoveAt(0);
        }
    }

    public void SetOpen(bool value)
    {
        if (open == value) return;
        if (value && GameplayInput.Blocked) return; // another screen is open
        open = value;
        if (value)
        {
            canvas.gameObject.SetActive(true);
            GameplayInput.Block(this);
            refreshAt = 0f;
            Refresh();
        }
        else
        {
            GameplayInput.Unblock(this);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
        group.blocksRaycasts = group.interactable = value;
    }

    void Update()
    {
        Sample();
        if (open)
        {
            bool cancel = cancelAction != null && cancelAction.WasPressedThisFrame() && MenuKit.CancelFree;
            bool interact = interactAction != null && interactAction.WasPressedThisFrame() && fade >= 1f;
            if (cancel) MenuKit.UseCancel();
            if (cancel || interact) { SetOpen(false); return; }
        }
        float target = open ? 1f : 0f;
        if (!Mathf.Approximately(fade, target))
        {
            fade = Mathf.MoveTowards(fade, target, Time.unscaledDeltaTime / 0.25f);
            group.alpha = 1f - (1f - fade) * (1f - fade);
            canvas.transform.GetChild(0).localScale = Vector3.one * Mathf.Lerp(0.97f, 1f, fade);
            if (!open && fade <= 0f) canvas.gameObject.SetActive(false);
        }
        if (!open) return;

        float dt = Time.unscaledDeltaTime, t = Time.unscaledTime;
        ringA.localRotation = Quaternion.Euler(0f, 0f, t * 12f);
        ringB.localRotation = Quaternion.Euler(0f, 0f, -t * 7f);
        planetSpin += dt * 0.05f;
        DrawPlanet();
        AnimateCards(t);
        if (t >= refreshAt) { refreshAt = t + 0.25f; Refresh(); }
    }

    // ---- build ---------------------------------------------------------------------------------------------

    void Build()
    {
        canvas = MenuKit.NewCanvas("TerraformConsole", 32);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        foreach (var tt in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)) if (tt.font != null) { font = tt.font; break; }
        if (font == null) font = TMP_Settings.defaultFontAsset;
        rounded = ScreenNotice.RoundedSprite(64, 18);
        circle = CircleSprite(256, false);
        ring = CircleSprite(256, true);
        diamond = ShapeSprite(32, true);
        triangle = ShapeSprite(32, false);

        var dim = Rect("Dim", canvas.transform); Stretch(dim);
        Img(dim, new Color(0f, 0.01f, 0.03f, 0.7f), null).raycastTarget = true;

        var win = Rect("Window", canvas.transform);
        win.anchorMin = win.anchorMax = win.pivot = new Vector2(0.5f, 0.5f);
        win.sizeDelta = new Vector2(1560f, 880f);
        Img(win, Bg, rounded);
        Border(win, Cyan, 0.35f);
        Bracket(win, new Vector2(0f, 1f)); Bracket(win, new Vector2(1f, 1f)); Bracket(win, new Vector2(0f, 0f)); Bracket(win, new Vector2(1f, 0f));

        var title = Text(win, T("DÜNYALAŞTIRMA KONTROL MERKEZİ", "TERRAFORMING CONTROL CENTRE"), 34f, Cyan, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(48f, -30f), new Vector2(1000f, 48f));
        title.characterSpacing = 6f;
        subtitle = Text(win, "", 20f, TextDim, TextAlignmentOptions.TopLeft);
        Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(50f, -78f), new Vector2(1100f, 30f));
        var hint = Text(win, T("[E] / [Esc]  Kapat", "[E] / [Esc]  Close"), 18f, TextDim, TextAlignmentOptions.TopRight);
        Place(hint.rectTransform, new Vector2(1f, 1f), new Vector2(-48f, -36f), new Vector2(400f, 30f), new Vector2(1f, 1f));
        var line = Rect("TitleLine", win);
        line.anchorMin = new Vector2(0f, 1f); line.anchorMax = new Vector2(1f, 1f); line.pivot = new Vector2(0.5f, 1f);
        line.offsetMin = new Vector2(40f, -118f); line.offsetMax = new Vector2(-40f, -116f);
        Img(line, new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f), null);

        BuildPlanet(win);
        BuildCards(win);
        BuildRight(win);
        BuildChart(win);
        canvas.gameObject.SetActive(false);
    }

    void BuildPlanet(RectTransform win)
    {
        var col = Rect("Planet", win);
        Place(col, new Vector2(0f, 1f), new Vector2(40f, -140f), new Vector2(420f, 700f));
        Img(col, CardBg, rounded);
        Border(col, Cyan, 0.18f);

        var holder = Rect("Holo", col);
        Place(holder, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(330f, 330f), new Vector2(0.5f, 1f));
        var glow = Rect("Glow", holder); Stretch(glow, -40f);
        Img(glow, new Color(Cyan.r, Cyan.g, Cyan.b, 0.12f), circle);
        var track = Img(Rect("RingTrack", holder), new Color(1f, 1f, 1f, 0.08f), ring); Stretch(track.rectTransform, 4f);
        indexRing = Img(Rect("IndexRing", holder), Mint, ring);
        Stretch(indexRing.rectTransform, 4f);
        indexRing.type = Image.Type.Filled; indexRing.fillMethod = Image.FillMethod.Radial360; indexRing.fillOrigin = 2; indexRing.fillClockwise = true;
        ringA = Rect("RingA", holder); Stretch(ringA, 18f);
        var ra = Img(ringA, new Color(Violet.r, Violet.g, Violet.b, 0.45f), ring); ra.type = Image.Type.Filled; ra.fillMethod = Image.FillMethod.Radial360; ra.fillAmount = 0.62f;
        ringB = Rect("RingB", holder); Stretch(ringB, 30f);
        var rb = Img(ringB, new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f), ring); rb.type = Image.Type.Filled; rb.fillMethod = Image.FillMethod.Radial360; rb.fillAmount = 0.35f;
        var p = Rect("Globe", holder); Stretch(p, 48f);
        planet = p.gameObject.AddComponent<RawImage>();
        planet.raycastTarget = false;
        planetTex = new Texture2D(PS, PS, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        planet.texture = planetTex;
        heights = new float[HW * HH];
        for (int y = 0; y < HH; y++)
        for (int x = 0; x < HW; x++)
        {
            float u = x / (float)HW * Mathf.PI * 2f, v = y / (float)HH;
            float nx = Mathf.Cos(u) * 2f + 10f, nz = Mathf.Sin(u) * 2f + 10f;
            heights[y * HW + x] = Mathf.PerlinNoise(nx + v * 3f, nz) * 0.6f + Mathf.PerlinNoise(nx * 3f, nz * 3f + v * 9f) * 0.3f + Mathf.PerlinNoise(nx * 7f + v * 20f, nz * 7f) * 0.1f;
        }

        // overall progress as a percentage, the stage name and seven stage pips
        indexValue = Text(col, "%0", 66f, TextMain, TextAlignmentOptions.Center, FontStyles.Bold);
        Place(indexValue.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -378f), new Vector2(380f, 76f), new Vector2(0.5f, 1f));
        var lbl = Text(col, T("YAŞANABİLİRLİK", "HABITABILITY"), 17f, TextDim, TextAlignmentOptions.Center);
        lbl.characterSpacing = 6f;
        Place(lbl.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -454f), new Vector2(380f, 26f), new Vector2(0.5f, 1f));
        stageName = Text(col, "", 30f, Mint, TextAlignmentOptions.Center, FontStyles.Bold);
        Place(stageName.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -494f), new Vector2(380f, 40f), new Vector2(0.5f, 1f));
        var pips = Rect("StagePips", col);
        Place(pips, new Vector2(0.5f, 1f), new Vector2(0f, -548f), new Vector2(340f, 22f), new Vector2(0.5f, 1f));
        for (int i = 0; i < Stages.Length; i++)
        {
            float x = (i / (float)(Stages.Length - 1) - 0.5f) * 320f;
            if (i > 0)
            {
                var link = Img(Rect("Link", pips), Off, null);
                var lr = link.rectTransform;
                lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
                lr.sizeDelta = new Vector2(320f / (Stages.Length - 1) - 18f, 3f);
                lr.anchoredPosition = new Vector2(x - 320f / (Stages.Length - 1) * 0.5f, 0f);
                stagePips.Add(link);
            }
            var pip = Img(Rect("Pip", pips), Off, diamond);
            var pr = pip.rectTransform;
            pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.5f);
            pr.sizeDelta = new Vector2(18f, 18f); pr.anchoredPosition = new Vector2(x, 0f);
            stagePips.Add(pip);
        }
        stageNext = Text(col, "", 18f, TextDim, TextAlignmentOptions.Center);
        Place(stageNext.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -586f), new Vector2(380f, 80f), new Vector2(0.5f, 1f));
        stageNext.textWrappingMode = TextWrappingModes.Normal;
    }

    void BuildCards(RectTransform win)
    {
        for (int i = 0; i < 6; i++)
        {
            int cx = i % 2, cy = i / 2;
            var card = Rect("Card" + i, win);
            Place(card, new Vector2(0f, 1f), new Vector2(480f + cx * 330f, -140f - cy * 160f), new Vector2(310f, 145f));
            Img(card, CardBg, rounded);
            Border(card, CardColors[i], 0.25f);
            var c = new StatCard();
            c.glow = Img(Rect("Dot", card), CardColors[i], circle);
            Place(c.glow.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -22f), new Vector2(14f, 14f));
            string n = MachineText.Get("guide.stat." + CardStats[i].ToString().ToLowerInvariant(), CardStats[i].ToString());
            var name = Text(card, n.ToUpper(Tr ? new System.Globalization.CultureInfo("tr-TR") : System.Globalization.CultureInfo.InvariantCulture), 17f, TextDim, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            name.characterSpacing = 3f;
            Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(44f, -16f), new Vector2(180f, 26f));
            // trend: up to three chevrons and a word
            c.arrows = new Image[3];
            for (int k = 0; k < 3; k++)
            {
                c.arrows[k] = Img(Rect("Arrow", card), CardColors[i], triangle);
                Place(c.arrows[k].rectTransform, new Vector2(1f, 1f), new Vector2(-20f - k * 13f, -18f), new Vector2(12f, 12f), new Vector2(1f, 1f));
            }
            c.trend = Text(card, "", 15f, TextDim, TextAlignmentOptions.TopRight);
            Place(c.trend.rectTransform, new Vector2(1f, 1f), new Vector2(-62f, -14f), new Vector2(120f, 22f), new Vector2(1f, 1f));
            // the level in words
            c.level = Text(card, "", 30f, CardColors[i], TextAlignmentOptions.TopLeft, FontStyles.Bold);
            Place(c.level.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -50f), new Vector2(280f, 40f));
            // segmented gauge: one segment per level, the current one fills up
            int segs = Tiers[i].Length - 1;
            c.segments = new Image[segs];
            float gw = 270f, gap = 6f, sw = (gw - gap * (segs - 1)) / segs;
            for (int k = 0; k < segs; k++)
            {
                var bg = Img(Rect("Seg", card), Off, rounded);
                Place(bg.rectTransform, new Vector2(0f, 0f), new Vector2(20f + k * (sw + gap), 44f), new Vector2(sw, 12f), new Vector2(0f, 0f));
                var f = Img(Rect("Fill", bg.rectTransform), CardColors[i], rounded);
                Stretch(f.rectTransform);
                f.type = Image.Type.Filled; f.fillMethod = Image.FillMethod.Horizontal;
                c.segments[k] = f;
            }
            var low = Text(card, T(Tiers[i][0].tr, Tiers[i][0].en), 14f, TextDim, TextAlignmentOptions.BottomLeft);
            Place(low.rectTransform, new Vector2(0f, 0f), new Vector2(20f, 16f), new Vector2(140f, 22f), new Vector2(0f, 0f));
            var high = Text(card, T(Tiers[i][Tiers[i].Length - 1].tr, Tiers[i][Tiers[i].Length - 1].en), 14f, TextDim, TextAlignmentOptions.BottomRight);
            Place(high.rectTransform, new Vector2(1f, 0f), new Vector2(-20f, 16f), new Vector2(140f, 22f), new Vector2(1f, 0f));
            cards[i] = c;
        }
    }

    void BuildRight(RectTransform win)
    {
        var col = Rect("Right", win);
        Place(col, new Vector2(1f, 1f), new Vector2(-40f, -140f), new Vector2(420f, 470f), new Vector2(1f, 1f));
        Img(col, CardBg, rounded);
        Border(col, Violet, 0.22f);
        var head = Text(col, T("KİLOMETRE TAŞLARI", "MILESTONES"), 20f, Violet, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        head.characterSpacing = 4f;
        Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -18f), new Vector2(370f, 30f));
        for (int i = 0; i < Milestones.Length; i++)
        {
            float y = -60f - i * 50f;
            var check = Img(Rect("Check" + i, col), Mint, diamond);
            Place(check.rectTransform, new Vector2(0f, 1f), new Vector2(24f, y - 4f), new Vector2(16f, 16f));
            var label = Text(col, T(Milestones[i].tr, Milestones[i].en), 19f, TextMain, TextAlignmentOptions.TopLeft);
            Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(52f, y), new Vector2(260f, 24f));
            var pct = Text(col, "", 16f, TextDim, TextAlignmentOptions.TopRight);
            Place(pct.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, y + 1f), new Vector2(100f, 22f), new Vector2(1f, 1f));
            var bg = Img(Rect("Bar", col), Off, rounded);
            Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(52f, y - 28f), new Vector2(344f, 6f));
            var fill = Img(Rect("Fill", bg.rectTransform), Violet, rounded);
            Stretch(fill.rectTransform);
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal;
            milestoneRows.Add((check, label, fill, pct));
        }

        var stat = Rect("Status", win);
        Place(stat, new Vector2(1f, 1f), new Vector2(-40f, -630f), new Vector2(420f, 210f), new Vector2(1f, 1f));
        Img(stat, CardBg, rounded);
        Border(stat, Cyan, 0.18f);
        var sh = Text(stat, T("ŞU AN", "RIGHT NOW"), 20f, Cyan, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        sh.characterSpacing = 4f;
        Place(sh.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -16f), new Vector2(370f, 30f));
        statusText = Text(stat, "", 18f, TextMain, TextAlignmentOptions.TopLeft);
        statusText.lineSpacing = 2f;
        Place(statusText.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -52f), new Vector2(380f, 150f));
    }

    void BuildChart(RectTransform win)
    {
        var box = Rect("Chart", win);
        Place(box, new Vector2(0f, 1f), new Vector2(480f, -630f), new Vector2(640f, 210f));
        Img(box, CardBg, rounded);
        Border(box, Mint, 0.18f);
        var head = Text(box, T("DÜNYA SEVİYESİNE YAKINLIK · SON 6 DAKİKA", "HOW CLOSE TO EARTH · LAST 6 MINUTES"), 17f, Mint, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        head.characterSpacing = 3f;
        Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -10f), new Vector2(600f, 24f));
        // legend: a coloured chip and the value name for each line
        // legend in one row under the title
        for (int i = 0; i < 6; i++)
        {
            float x = 20f + i * 100f, y = -40f;
            var chip = Img(Rect("Chip", box), CardColors[i], rounded);
            Place(chip.rectTransform, new Vector2(0f, 1f), new Vector2(x, y - 6f), new Vector2(16f, 5f));
            var n = Text(box, MachineText.Get("guide.stat." + CardStats[i].ToString().ToLowerInvariant(), CardStats[i].ToString()), 14f, TextDim, TextAlignmentOptions.TopLeft);
            Place(n.rectTransform, new Vector2(0f, 1f), new Vector2(x + 20f, y + 2f), new Vector2(80f, 18f));
        }
        var area = Rect("Plot", box);
        Place(area, new Vector2(0f, 0f), new Vector2(60f, 26f), new Vector2(560f, 118f), new Vector2(0f, 0f));
        var raw = area.gameObject.AddComponent<RawImage>();
        raw.raycastTarget = false;
        chartTex = new Texture2D(ChartW, ChartH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        raw.texture = chartTex;
        // axes: 0 / 50 / 100 % on the left, time underneath
        string[] ys = { "%0", "%50", T("Dünya", "Earth") };
        for (int k = 0; k < 3; k++)
        {
            var t = Text(box, ys[k], 13f, TextDim, TextAlignmentOptions.MidlineRight);
            Place(t.rectTransform, new Vector2(0f, 0f), new Vector2(54f, 26f + k * 59f), new Vector2(48f, 18f), new Vector2(1f, 0.5f));
        }
        string[] xs = { T("6 dk önce", "6 min ago"), T("3 dk önce", "3 min ago"), T("şimdi", "now") };
        for (int k = 0; k < 3; k++)
        {
            var t = Text(box, xs[k], 13f, TextDim, k == 0 ? TextAlignmentOptions.BottomLeft : k == 1 ? TextAlignmentOptions.Bottom : TextAlignmentOptions.BottomRight);
            Place(t.rectTransform, new Vector2(0f, 0f), new Vector2(60f + k * 280f, 4f), new Vector2(120f, 20f), new Vector2(k * 0.5f, 0f));
        }
    }

    // ---- live values ---------------------------------------------------------------------------------------

    void Refresh()
    {
        var ps = PlanetSystem.Instance;
        if (ps == null) return;
        float index = ps.Get(PlanetStat.TerraformIndex);

        float progress = StageProgress(index, out int s, out float within);
        indexValue.text = "%" + Mathf.FloorToInt(progress * 100f);
        indexRing.fillAmount = progress;
        stageName.text = T(Stages[s].tr, Stages[s].en);
        int pip = 0;
        for (int i = 0; i < Stages.Length; i++)
        {
            if (i > 0) { stagePips[pip].color = i <= s ? Mint : i == s + 1 ? Color.Lerp(Off, Mint, within * 0.6f) : Off; pip++; }
            var c = i < s ? Mint : i == s ? Color.Lerp(Mint, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)) : Off;
            stagePips[pip].color = c;
            stagePips[pip].rectTransform.sizeDelta = Vector2.one * (i == s ? 24f : 18f);
            pip++;
        }
        if (s < Stages.Length - 1)
        {
            float rate = PlanetSystem.RatePerSecond(PlanetStat.TerraformIndex);
            string eta = rate > 0.0001f ? "\n" + T("tahmini süre: ", "estimated: ") + Duration((Stages[s + 1].at - index) / rate) : "\n" + T("ilerlemek için makine kur", "build machines to progress");
            stageNext.text = string.Format(T("Sonraki aşama: <color=#9CFFD0>{0}</color>{1}", "Next stage: <color=#9CFFD0>{0}</color>{1}"), T(Stages[s + 1].tr, Stages[s + 1].en), eta);
        }
        else stageNext.text = T("Mars artık yaşanabilir bir gezegen!", "Mars is a habitable planet now!");

        for (int i = 0; i < 6; i++)
        {
            float v = ps.Get(CardStats[i]), r = PlanetSystem.RatePerSecond(CardStats[i]);
            var c = cards[i];
            int lv = LevelOf(i, v, out float w);
            c.level.text = T(Tiers[i][lv].tr, Tiers[i][lv].en);
            for (int k = 0; k < c.segments.Length; k++) c.segments[k].fillAmount = k < lv ? 1f : k == lv ? w : 0f;
            // trend in words and chevrons: how many minutes to the next level
            int arrows = 0; string trend;
            if (r <= 0.0001f) trend = T("sabit", "steady");
            else
            {
                float toNext = lv < Tiers[i].Length - 1 ? (Tiers[i][lv + 1].at - v) / r : 0f;
                arrows = toNext < 120f ? 3 : toNext < 600f ? 2 : 1;
                trend = arrows == 3 ? T("hızlı artıyor", "rising fast") : arrows == 2 ? T("artıyor", "rising") : T("yavaş artıyor", "rising slowly");
            }
            c.trend.text = trend;
            for (int k = 0; k < 3; k++) c.arrows[k].enabled = k < arrows;
        }

        for (int i = 0; i < Milestones.Length; i++)
        {
            var m = Milestones[i];
            float pa = Mathf.Clamp01(ps.Get(m.a) / m.av), pb = m.bv > 0f ? Mathf.Clamp01(ps.Get(m.b) / m.bv) : 1f;
            float p = Mathf.Min(pa, pb);
            bool done = p >= 1f;
            var row = milestoneRows[i];
            row.check.color = done ? Mint : new Color(1f, 1f, 1f, 0.15f);
            row.label.color = done ? TextMain : TextDim;
            row.fill.fillAmount = p;
            row.fill.color = done ? Mint : Violet;
            row.pct.text = done ? T("tamam", "done") : "%" + Mathf.FloorToInt(p * 100f);
            row.pct.color = done ? Mint : TextDim;
        }

        int machines = 0, working = 0;
        foreach (var m in TerraformMachine.All) if (m != null) { machines++; if (m.Working) working++; }
        int colonies = 0; foreach (var c in InsectColony.All) if (c != null && c.Working) colonies++;
        var veg = VegetationSystem.Instance;
        var w2 = WeatherSystem.Instance;
        var dn = DayNightCycle.Instance;
        string weather = w2 == null ? "-" : w2.Rain > 0.05f ? T("yağmurlu", "raining") : w2.Cloud > 0.4f ? T("bulutlu", "cloudy") : T("açık", "clear");
        string rainChance = w2 == null || w2.Wetness <= 0f ? T("yağmur yok", "no rain yet") : w2.Wetness < 0.35f ? T("ara sıra yağmur", "occasional rain") : w2.Wetness < 0.7f ? T("sık yağmur", "frequent rain") : T("bol yağmur", "lots of rain");
        string cover = veg == null ? "" : veg.TreeCount > 0 ? T("ağaçlı çayırlar", "meadows with trees") : veg.FlowerCount > 0 ? T("çiçekli çayırlar", "flowering meadows") : veg.GrassCount > 0 ? T("çimenler yayılıyor", "grass is spreading") : T("henüz yok", "none yet");
        statusText.text =
            string.Format(T("Makineler: <color=#7FF5FF>{0} çalışıyor</color> ({1} kurulu)", "Machines: <color=#7FF5FF>{0} working</color> ({1} built)"), working, machines) + "\n" +
            string.Format(T("Böcek kolonileri: <color=#7FF5FF>{0}</color>", "Insect colonies: <color=#7FF5FF>{0}</color>"), colonies) + "\n" +
            string.Format(T("Bitki örtüsü: <color=#9CFFD0>{0}</color>", "Plant cover: <color=#9CFFD0>{0}</color>"), cover) + "\n" +
            (RegionSystem.Instance != null && RegionSystem.Instance.Ready
                ? string.Format(T("Yeşil bölgeler: <color=#9CFFD0>{0} / {1}</color> (harita: M)", "Green regions: <color=#9CFFD0>{0} / {1}</color> (map: M)"), RegionSystem.Instance.DoneCount, RegionSystem.Instance.Regions.Count) + "\n"
                : "") +
            string.Format(T("Hava: {0} · {1}", "Weather: {0} · {1}"), weather, rainChance);

        subtitle.text = string.Format(T("Mars yörünge verisi  ·  saat {0:00}:{1:00}  ·  {2}", "Mars orbital data  ·  time {0:00}:{1:00}  ·  {2}"),
            dn != null ? dn.Hour : 12, dn != null ? dn.Minute : 0, T(Stages[s].tr, Stages[s].en));

        DrawChart(ps);
    }

    // the six "% of Earth-like" lines over the last six minutes, with a grid; the newest point glows
    void DrawChart(PlanetSystem ps)
    {
        var px = new Color32[ChartW * ChartH];
        var grid = new Color32(120, 200, 230, 28);
        for (int y = 0; y < ChartH; y++)
        for (int x = 0; x < ChartW; x++)
        {
            bool line = y == 0 || y == ChartH / 2 || y == ChartH - 1 || x % (ChartW / 6) == 0;
            px[y * ChartW + x] = line ? grid : new Color32(0, 0, 0, 0);
        }
        for (int i = 0; i < 6; i++)
        {
            var h = history[i];
            // samples spread over the full width; the current value is the last point
            var pts = new List<float>(h);
            pts.Add(EarthLike(i, ps.Get(CardStats[i])));
            Color32 col = CardColors[i];
            int count = HistoryLength + 1, first = count - pts.Count;
            float prevY = -1f;
            for (int x = 0; x < ChartW; x++)
            {
                float f = x / (float)(ChartW - 1) * (count - 1) - first;
                if (f < 0f) continue;
                int a = Mathf.Clamp(Mathf.FloorToInt(f), 0, pts.Count - 1), b = Mathf.Min(a + 1, pts.Count - 1);
                float v = Mathf.Lerp(pts[a], pts[b], f - a);
                float yv = 2f + v * (ChartH - 5) + i * 0.6f; // tiny offset so equal lines stay visible
                float y0 = prevY < 0f ? yv : prevY, lo = Mathf.Min(y0, yv) - 1.2f, hi = Mathf.Max(y0, yv) + 1.2f;
                for (int y = Mathf.Max(0, Mathf.FloorToInt(lo)); y <= Mathf.Min(ChartH - 1, Mathf.CeilToInt(hi)); y++)
                {
                    float d = Mathf.Max(0f, Mathf.Max(lo - y, y - hi) + 1f);
                    byte alpha = (byte)(255f * Mathf.Clamp01(1.4f - d));
                    int idx = y * ChartW + x;
                    if (alpha > px[idx].a || px[idx].a < 60) px[idx] = new Color32(col.r, col.g, col.b, alpha);
                }
                prevY = yv;
            }
            // glowing dot at "now"
            int cy = Mathf.RoundToInt(2f + pts[pts.Count - 1] * (ChartH - 5) + i * 0.6f);
            for (int dy = -4; dy <= 4; dy++)
            for (int dx = -4; dx <= 0; dx++)
            {
                int x = ChartW - 1 + dx, y = cy + dy;
                if (y < 0 || y >= ChartH) continue;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 4f) continue;
                px[y * ChartW + x] = new Color32(col.r, col.g, col.b, (byte)(255f * Mathf.Clamp01(4.2f - d)));
            }
        }
        chartTex.SetPixels32(px);
        chartTex.Apply(false);
    }

    void AnimateCards(float t)
    {
        for (int i = 0; i < 6; i++)
        {
            var c = cards[i];
            if (c == null) continue;
            int on = 0; foreach (var a in c.arrows) if (a.enabled) on++;
            float pulse = on > 0 ? 0.7f + 0.3f * Mathf.Sin(t * 4f + i) : 0.35f;
            var gc = c.glow.color; gc.a = pulse; c.glow.color = gc;
            // chevrons light up one after another while the value is rising
            for (int k = 0; k < 3; k++)
            {
                var col = c.arrows[k].color;
                col.a = 0.35f + 0.65f * Mathf.Clamp01(Mathf.Sin(t * 5f - k * 0.9f) * 0.5f + 0.5f);
                c.arrows[k].color = col;
            }
        }
    }

    static string Duration(float seconds)
    {
        if (seconds < 90f) return T("1 dakikadan az", "under a minute");
        if (seconds < 5400f) return Mathf.CeilToInt(seconds / 60f) + T(" dakika", " minutes");
        return (seconds / 3600f).ToString("0.0") + T(" saat", " hours");
    }

    // a filled diamond (stage pips, milestone marks) or an upward triangle (trend chevrons)
    static Sprite ShapeSprite(int size, bool diamondShape)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float c = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float fx = x + 0.5f - c, fy = y + 0.5f - c, a;
            if (diamondShape) a = Mathf.Clamp01(c - 1f - (Mathf.Abs(fx) + Mathf.Abs(fy)));
            else { float half = (size - 2f - y) / size * c; a = y >= 2 ? Mathf.Clamp01(half - Mathf.Abs(fx)) : 0f; } // wide at the bottom, point at the top
            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    // The hologram globe: a lit sphere drawn into a small texture; the red desert gains seas, green land and
    // fewer ice caps as the planet changes, with a cyan atmosphere rim.
    void DrawPlanet()
    {
        var ps = PlanetSystem.Instance;
        float water = ps != null ? Mathf.Clamp01(ps.Get(PlanetStat.Water) / 400f) : 0f;
        float green = ps != null ? Mathf.Clamp01(ps.Get(PlanetStat.Plants) / 400f) : 0f;
        float air = ps != null ? Mathf.Clamp01((ps.Get(PlanetStat.Oxygen) + ps.Get(PlanetStat.Pressure)) / 600f) : 0f;
        var px = new Color32[PS * PS];
        float r = PS * 0.5f - 6f, c = PS * 0.5f;
        Vector3 light = new Vector3(-0.5f, 0.4f, 0.75f).normalized;
        Color rim = Color.Lerp(new Color(1f, 0.6f, 0.4f), Cyan, 0.3f + 0.7f * air);
        for (int y = 0; y < PS; y++)
        for (int x = 0; x < PS; x++)
        {
            float dx = (x - c) / r, dy = (y - c) / r;
            float d2 = dx * dx + dy * dy;
            if (d2 > 1.18f) { px[y * PS + x] = new Color32(0, 0, 0, 0); continue; }
            if (d2 > 1f)
            {
                float a = (1.18f - d2) / 0.18f; // atmosphere halo
                px[y * PS + x] = (Color32)new Color(rim.r, rim.g, rim.b, a * a * (0.25f + 0.45f * air));
                continue;
            }
            float dz = Mathf.Sqrt(1f - d2);
            var n = new Vector3(dx, dy, dz);
            float lat = Mathf.Asin(dy), lon = Mathf.Atan2(dx, dz) + planetSpin * Mathf.PI * 2f;
            int hx = (int)(Mathf.Repeat(lon / (Mathf.PI * 2f), 1f) * HW) % HW;
            int hy = Mathf.Clamp((int)((lat / Mathf.PI + 0.5f) * HH), 0, HH - 1);
            float h = heights[hy * HW + hx];
            Color col = Color.Lerp(new Color(0.55f, 0.24f, 0.12f), new Color(0.85f, 0.5f, 0.3f), h);
            float sea = Mathf.Lerp(0.2f, 0.55f, water);
            if (water > 0.02f && h < sea) col = Color.Lerp(new Color(0.05f, 0.25f, 0.55f), new Color(0.15f, 0.5f, 0.8f), h / sea);
            else if (green > 0.02f && h < sea + 0.25f * green + 0.05f) col = Color.Lerp(col, new Color(0.25f, 0.6f, 0.25f), Mathf.Clamp01(green * 1.6f));
            float cap = Mathf.Lerp(0.82f, 0.93f, water); // ice caps shrink as it warms
            if (Mathf.Abs(dy) > cap) col = Color.Lerp(col, new Color(0.95f, 0.97f, 1f), 0.85f);
            float lit = Mathf.Clamp01(Vector3.Dot(n, light) * 0.85f + 0.25f);
            col *= lit;
            float fres = Mathf.Pow(1f - dz, 3f);
            col = Color.Lerp(col, rim, fres * (0.4f + 0.4f * air));
            // faint scanlines for the hologram look
            if ((y & 3) == 0) col *= 0.9f;
            col.a = 1f;
            px[y * PS + x] = col;
        }
        planetTex.SetPixels32(px);
        planetTex.Apply(false);
    }

    // ---- small UI helpers -----------------------------------------------------------------------------------

    static RectTransform Rect(string name, Transform parent) => MenuKit.Rect(name, parent);

    static void Stretch(RectTransform rt, float inset = 0f)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot ?? new Vector2(0f, 1f);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
    }

    static Image Img(RectTransform rt, Color color, Sprite sprite)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite; img.color = color; img.raycastTarget = false;
        if (sprite != null && sprite.border != Vector4.zero) img.type = Image.Type.Sliced;
        return img;
    }

    TMP_Text Text(RectTransform parent, string text, float size, Color color, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
    {
        var rt = Rect("Text", parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font; t.fontSize = size; t.color = color; t.alignment = align; t.fontStyle = style;
        t.text = text; t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.NoWrap; t.richText = true;
        return t;
    }

    void Border(RectTransform rt, Color color, float alpha)
    {
        // a thin glowing line along the top edge of a panel
        var top = Rect("Edge", rt);
        top.anchorMin = new Vector2(0f, 1f); top.anchorMax = new Vector2(1f, 1f); top.pivot = new Vector2(0.5f, 1f);
        top.offsetMin = new Vector2(16f, -2f); top.offsetMax = new Vector2(-16f, 0f);
        Img(top, new Color(color.r, color.g, color.b, alpha * 2.5f), null);
    }

    void Bracket(RectTransform win, Vector2 corner)
    {
        float sx = corner.x < 0.5f ? 1f : -1f, sy = corner.y < 0.5f ? 1f : -1f;
        for (int k = 0; k < 2; k++)
        {
            var b = Rect("Bracket", win);
            b.anchorMin = b.anchorMax = corner;
            b.pivot = new Vector2(corner.x, corner.y);
            b.anchoredPosition = new Vector2(sx * 10f, sy * 10f);
            b.sizeDelta = k == 0 ? new Vector2(46f, 3f) : new Vector2(3f, 46f);
            Img(b, Cyan, null);
        }
    }

    static Sprite CircleSprite(int size, bool ringOnly)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float c = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c));
            float a = ringOnly ? Mathf.Clamp01(1f - Mathf.Abs(d - (c - 6f)) / 3f) : Mathf.Clamp01(c - d);
            if (!ringOnly) a = Mathf.Clamp01((c - d) / c); a = ringOnly ? a : a * a; // soft disc
            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
