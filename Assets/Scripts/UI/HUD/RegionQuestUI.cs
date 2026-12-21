using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// The "green Mars" quest on screen (built in code, created by <see cref="RegionSystem"/>):
/// - a small quest card at the top left (J hides / shows it, also in Settings > Controls): regions greened (one pip
///   per region), the next target with an arrow and distance, one short line about the region the player is in;
///   the target also gets a marker on the compass;
/// - the region map (M, Esc closes, pauses the game): a top-down picture of the crater taken when it opens,
///   regions tinted by state with names and progress, the player and the shuttle, and a list of every region.
/// </summary>
public class RegionQuestUI : MonoBehaviour
{
    static readonly Color Cyan = new Color(0.35f, 0.9f, 1f);
    static readonly Color Green = new Color(0.45f, 1f, 0.55f);
    static readonly Color Amber = new Color(1f, 0.8f, 0.35f);
    static readonly Color Ink = new Color(0.86f, 0.95f, 1f);
    static readonly Color Dim = new Color(0.6f, 0.72f, 0.8f);
    static readonly Color PanelCol = new Color(0.03f, 0.07f, 0.11f, 0.82f);

    public static bool IsOpen { get; private set; }

    RegionSystem rs;
    TMP_FontAsset font;
    Sprite rounded, diamond, arrow, dot;
    InputAction toggleAction, cancelAction, questAction, journalAction;

    // tracker
    Canvas hudCanvas;
    CanvasGroup hudGroup;
    TMP_Text hudCount, hudHere, hudNext, hudKey, hudTitle, hudName;
    GameObject[] pipBacks;
    GameObject questBar;
    Image questFill;
    Image[] pipFill;
    RectTransform arrowRt;
    Image compassMarker;
    CompassBar compass;

    // map
    Canvas mapCanvas;
    CanvasGroup mapGroup;
    RectTransform mapRect, labelsRoot;
    RawImage mapImage, overlayImage, fogImage;
    RenderTexture mapRt;
    Texture2D overlayTex;
    RectTransform playerMarker, shuttleMarker;
    TMP_Text mapSubtitle, mapOverall;
    Image overallFill;
    readonly List<(TMP_Text name, TMP_Text state, Image fill, Image dot)> rows = new List<(TMP_Text, TMP_Text, Image, Image)>();
    readonly List<(RectTransform rt, TMP_Text name, TMP_Text state)> labels = new List<(RectTransform, TMP_Text, TMP_Text)>();
    bool open;
    float fade, savedTimeScale = 1f, nextHud;
    Transform player, shuttle;
    const float MapSize = 800f;

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");
    static string T(string tr, string en) => Tr ? tr : en;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => IsOpen = false;

    void Start()
    {
        rs = RegionSystem.Instance;
        toggleAction = InputSystem.actions.FindAction("Player/Map", false);
        questAction = InputSystem.actions.FindAction("Player/Quest", false);
        journalAction = InputSystem.actions.FindAction("Player/Journal", false);
        questAction?.Enable();
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        toggleAction?.Enable(); cancelAction?.Enable();
        foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)) if (t.font != null) { font = t.font; break; }
        if (font == null) font = TMP_Settings.defaultFontAsset;
        rounded = ScreenNotice.RoundedSprite(64, 14);
        dot = ScreenNotice.RoundedSprite(32, 16);
        diamond = Shape(48, 0);
        arrow = Shape(48, 1);
        var mover = FindAnyObjectByType<AstronautController>();
        if (mover != null) player = mover.transform;
        var storage = FindAnyObjectByType<ShuttleStorage>();
        if (storage != null) shuttle = storage.transform.root;
        BuildHud();
        BuildMap();
        if (rs != null) rs.Changed += OnRegionsChanged;
        if (QuestSystem.Instance != null) QuestSystem.Instance.Changed += OnRegionsChanged;
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged += OnLocale;
    }

    void OnDestroy()
    {
        if (open) { Time.timeScale = savedTimeScale; GameplayInput.Unblock(this); }
        IsOpen = false;
        if (rs != null) rs.Changed -= OnRegionsChanged;
        if (QuestSystem.Instance != null) QuestSystem.Instance.Changed -= OnRegionsChanged;
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged -= OnLocale;
        if (mapRt != null) mapRt.Release();
        UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeginMapCamera;
        UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= EndMapCamera;
        if (compassMarker != null) Destroy(compassMarker.gameObject);
    }

    void OnLocale(UnityEngine.Localization.Locale _) { nextHud = 0f; if (open) RefreshMap(); }
    void OnRegionsChanged() { nextHud = 0f; if (open) RefreshMap(); }

    void Update()
    {
        if (rs == null || !rs.Ready) return;
        bool toggle = toggleAction != null && toggleAction.WasPressedThisFrame() && !GameplayInput.Typing;
        if (toggle && (open || !GameplayInput.Blocked)) SetOpen(!open);
        else if (open && cancelAction != null && cancelAction.WasPressedThisFrame() && MenuKit.CancelFree) { MenuKit.UseCancel(); SetOpen(false); }

        float target = open ? 1f : 0f;
        if (!Mathf.Approximately(fade, target))
        {
            fade = Mathf.MoveTowards(fade, target, Time.unscaledDeltaTime / 0.2f);
            mapGroup.alpha = 1f - (1f - fade) * (1f - fade);
            if (!open && fade <= 0f) mapCanvas.gameObject.SetActive(false);
        }
        if (open) AnimateMap();

        // J shows / hides the quest card (saved in the settings); it also hides while a screen is open
        if (questAction != null && questAction.WasPressedThisFrame() && !GameplayInput.Typing && !GameplayInput.Blocked)
        {
            GameSettings.SetShowQuestPanel(!GameSettings.ShowQuestPanel);
            GameSettings.SaveToDisk();
        }
        float hudTarget = GameplayInput.Blocked || !GameSettings.ShowQuestPanel ? 0f : 1f;
        hudGroup.alpha = Mathf.MoveTowards(hudGroup.alpha, hudTarget, Time.unscaledDeltaTime / 0.2f);
        UpdateArrowAndCompass();
        if (Time.unscaledTime >= nextHud) { nextHud = Time.unscaledTime + 0.5f; RefreshHud(); }
    }

    // ---- tracker -----------------------------------------------------------------------------------------------

    void BuildHud()
    {
        hudCanvas = MakeCanvas("Region Quest HUD", 6);
        hudGroup = hudCanvas.gameObject.AddComponent<CanvasGroup>();
        hudGroup.blocksRaycasts = false; hudGroup.interactable = false;
        var panel = Img(hudCanvas.transform, "Panel", rounded, PanelCol);
        var p = panel.rectTransform;
        p.anchorMin = p.anchorMax = p.pivot = new Vector2(0f, 1f);
        p.anchoredPosition = new Vector2(24f, -24f);
        p.sizeDelta = new Vector2(350f, 146f);
        var bar = Img(p, "Accent", rounded, Green);
        Place(bar.rectTransform, 8f, -12f, 4f, 122f);

        // "QUEST 3/12" + progress, then the quest's name
        var icon = Img(p, "Icon", diamond, Green);
        Place(icon.rectTransform, 22f, -13f, 12f, 12f);
        hudTitle = Text(p, "Title", "", 13f, Green, FontStyles.Bold);
        Place(hudTitle.rectTransform, 40f, -9f, 200f, 20f);
        hudTitle.characterSpacing = 4f;
        hudCount = Text(p, "Count", "", 15f, Ink, FontStyles.Bold);
        hudCount.alignment = TextAlignmentOptions.Right;
        Place(hudCount.rectTransform, 236f, -9f, 98f, 20f);
        hudName = Text(p, "Name", "", 18f, Ink, FontStyles.Bold);
        Place(hudName.rectTransform, 22f, -29f, 312f, 24f);

        // region quests: one pip per region; other quests: one progress bar
        int n = rs.Regions.Count;
        pipFill = new Image[n];
        pipBacks = new GameObject[n];
        float w = (312f - (n - 1) * 4f) / n;
        for (int i = 0; i < n; i++)
        {
            var bg = Img(p, "Pip" + i, null, new Color(1f, 1f, 1f, 0.1f));
            Place(bg.rectTransform, 22f + i * (w + 4f), -58f, w, 6f);
            var f = Img(bg.rectTransform, "Fill", null, Green);
            f.type = Image.Type.Filled; f.fillMethod = Image.FillMethod.Horizontal; f.fillAmount = 0f;
            Stretch(f.rectTransform);
            pipFill[i] = f; pipBacks[i] = bg.gameObject;
        }
        var qbg = Img(p, "QuestBar", null, new Color(1f, 1f, 1f, 0.1f));
        Place(qbg.rectTransform, 22f, -58f, 312f, 6f);
        questFill = Img(qbg.rectTransform, "Fill", null, Green);
        questFill.type = Image.Type.Filled; questFill.fillMethod = Image.FillMethod.Horizontal; questFill.fillAmount = 0f;
        Stretch(questFill.rectTransform);
        questBar = qbg.gameObject;

        // the goal (region quests: the next region, with an arrow pointing at it)
        var arrowImg = Img(p, "Arrow", arrow, Cyan);
        arrowRt = arrowImg.rectTransform;
        arrowRt.anchorMin = arrowRt.anchorMax = new Vector2(0f, 1f);
        arrowRt.pivot = new Vector2(0.5f, 0.5f);
        arrowRt.sizeDelta = new Vector2(16f, 16f);
        arrowRt.anchoredPosition = new Vector2(30f, -80f);
        hudNext = Text(p, "Next", "", 15f, Cyan);
        hudNext.enableAutoSizing = true; hudNext.fontSizeMin = 11f; hudNext.fontSizeMax = 15f;
        Place(hudNext.rectTransform, 22f, -69f, 312f, 22f);

        // the reward (region quests: the region the player is in)
        hudHere = Text(p, "Here", "", 14f, Amber);
        hudHere.enableAutoSizing = true; hudHere.fontSizeMin = 11f; hudHere.fontSizeMax = 14f;
        Place(hudHere.rectTransform, 22f, -93f, 312f, 20f);

        hudKey = Text(p, "Key", "", 12f, Dim);
        Place(hudKey.rectTransform, 22f, -120f, 312f, 18f);

        // marker on the compass for the next target
        compass = FindAnyObjectByType<CompassBar>();
        if (compass != null && compass.strip != null)
        {
            compassMarker = Img(compass.strip, "Region Target Marker", diamond, Green);
            var r = compassMarker.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(16f, 16f);
            r.anchoredPosition = new Vector2(0f, -14f);
            var list = new List<CompassBar.Marker>(compass.markers ?? new CompassBar.Marker[0]);
            list.Add(new CompassBar.Marker { rect = r, graphic = compassMarker, angle = 0f, alpha = 0f });
            compass.markers = list.ToArray();
        }
    }

    RegionSystem.Region target;

    void RefreshHud()
    {
        int n = rs.Regions.Count;
        var qs = QuestSystem.Instance;
        var q = qs != null ? qs.Current : null;
        bool regionMode = q != null && q.regionQuest;

        if (q != null)
        {
            hudTitle.text = string.Format(T("GÖREV {0}/{1}", "QUEST {0}/{1}"), qs.Index + 1, qs.Quests.Count);
            hudName.text = q.Title;
            long p = System.Math.Min(q.progress(), q.target);
            hudCount.text = p + " / " + q.target;
            questFill.fillAmount = q.target > 0 ? (float)p / q.target : 0f;
        }
        else
        {
            hudTitle.text = T("BÜTÜN GÖREVLER TAMAM", "ALL QUESTS DONE");
            hudName.text = T("Mars yaşanabilir bir gezegen!", "Mars is a habitable planet!");
            hudCount.text = qs != null ? qs.UnlockedCount + "/" + qs.Achievements.Count : "";
        }
        questBar.SetActive(q != null && !regionMode);
        for (int i = 0; i < n; i++)
        {
            pipBacks[i].SetActive(regionMode);
            var r = rs.Regions[i];
            pipFill[i].fillAmount = r.progress;
            pipFill[i].color = r.Done ? Green : new Color(0.8f, 1f, 0.45f);
        }

        if (!regionMode)
        {
            // an ordinary quest: what to do and what it pays
            target = null;
            RegionGreenery.Highlight = null;
            hudNext.text = q != null ? q.Goal : T("Başarımlar için günlüğe (K) bak.", "See the journal (K) for achievements.");
            hudNext.color = Cyan;
            hudHere.text = q != null ? T("Ödül: ", "Reward: ") + QuestSystem.RewardText(q.rewards) : "";
            hudHere.color = Amber;
            arrowRt.gameObject.SetActive(false);
        }
        else
        {
            // a region quest: the region the player is in and the next region to green
            var here = player != null && !InteriorEnvironment.Inside ? rs.RegionAt(player.position) : null;
            if (InteriorEnvironment.Inside) { hudHere.text = T("Mekiğin içindesin", "Inside the shuttle"); hudHere.color = Dim; }
            else if (here == null) hudHere.text = "";
            else if (here.Done) { hudHere.text = here.Name + T(" · yeşil", " · green"); hudHere.color = Green; }
            else if (here.strength > 0f)
            {
                hudHere.text = string.Format(T("{0} · %{1} · ~{2} dk", "{0} · {1}% · ~{2} min"), here.Name,
                    Mathf.FloorToInt(here.progress * 100f), Mathf.Max(1, Mathf.CeilToInt(here.MinutesLeft)));
                hudHere.color = new Color(0.8f, 1f, 0.45f);
            }
            else { hudHere.text = here.Name + T(" · bitki makinesi koy", " · place a plant machine"); hudHere.color = Amber; }

            target = player != null ? rs.NextTarget(player.position, here != null && !here.Done ? here : null) : null;
            if (target == null && here != null && !here.Done) target = here;
            RegionGreenery.Highlight = target;
            if (target == null) hudNext.text = q.Goal;
            else if (InteriorEnvironment.Inside) { hudNext.text = "      " + target.Name; hudNext.color = Cyan; }
            else
            {
                var d = new Vector2(target.site.x - player.position.x, target.site.y - player.position.z);
                float metres = d.magnitude / Mathf.Max(0.001f, rs.UnitsPerMeter);
                hudNext.text = "      <b>" + target.Name + "</b> · " + Distance(metres); // room for the arrow
                hudNext.color = Cyan;
            }
            arrowRt.gameObject.SetActive(target != null && !InteriorEnvironment.Inside);
        }
        hudKey.text = string.Format(T("[{0}] gizle · [{1}] görevler · [{2}] harita", "[{0}] hide · [{1}] quests · [{2}] map"),
            KeyName(questAction, "J"), KeyName(journalAction, "K"), KeyName(toggleAction, "M"));
    }

    static string KeyName(InputAction a, string fallback)
    {
        if (a == null) return fallback;
        string s = a.GetBindingDisplayString(InputBinding.MaskByGroup("Keyboard&Mouse"));
        s = s.Replace("[", "").Replace("]", "").Trim();
        return string.IsNullOrEmpty(s) ? fallback : s.ToUpperInvariant();
    }

    void UpdateArrowAndCompass()
    {
        var cam = Camera.main;
        bool show = target != null && player != null && !InteriorEnvironment.Inside && cam != null && !rs.AllDone && GameSettings.ShowQuestPanel;
        if (show)
        {
            var d = new Vector2(target.site.x - player.position.x, target.site.y - player.position.z);
            float bearing = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            var f = cam.transform.forward;
            float heading = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            arrowRt.localEulerAngles = new Vector3(0f, 0f, -Mathf.DeltaAngle(heading, bearing));
            if (compassMarker != null) foreach (var m in compass.markers) if (m.rect == compassMarker.rectTransform) { m.angle = Mathf.Repeat(bearing, 360f); m.alpha = 1f; }
        }
        else if (compassMarker != null) foreach (var m in compass.markers) if (m.rect == compassMarker.rectTransform) m.alpha = 0f;
    }

    static string Distance(float metres) => metres >= 1000f ? (metres / 1000f).ToString("0.0") + " km" : Mathf.RoundToInt(metres / 10f) * 10 + " m";


    // ---- map ---------------------------------------------------------------------------------------------------

    void BuildMap()
    {
        mapCanvas = MakeCanvas("Region Map", 33);
        mapGroup = mapCanvas.gameObject.AddComponent<CanvasGroup>();
        var dim = Img(mapCanvas.transform, "Dim", null, new Color(0.01f, 0.03f, 0.05f, 0.88f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        var root = new GameObject("Root", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(mapCanvas.transform, false);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(1500f, 900f);

        // map frame
        var frame = Img(root, "MapFrame", rounded, new Color(0.04f, 0.1f, 0.15f, 0.95f));
        Place(frame.rectTransform, 0f, -40f, MapSize + 24f, MapSize + 24f);
        var frameLine = Img(frame.rectTransform, "Glow", rounded, new Color(Cyan.r, Cyan.g, Cyan.b, 0.25f));
        Stretch(frameLine.rectTransform); frameLine.rectTransform.offsetMin = new Vector2(-2f, -2f); frameLine.rectTransform.offsetMax = new Vector2(2f, 2f);
        frameLine.transform.SetAsFirstSibling();
        mapRect = new GameObject("Map", typeof(RectTransform)).GetComponent<RectTransform>();
        mapRect.SetParent(frame.rectTransform, false);
        Place(mapRect, 12f, -12f, MapSize, MapSize);
        mapImage = new GameObject("Picture", typeof(RectTransform)).AddComponent<RawImage>();
        mapImage.transform.SetParent(mapRect, false); Stretch(mapImage.rectTransform);
        mapImage.raycastTarget = false;
        overlayImage = new GameObject("Regions", typeof(RectTransform)).AddComponent<RawImage>();
        overlayImage.transform.SetParent(mapRect, false); Stretch(overlayImage.rectTransform);
        overlayImage.raycastTarget = false;
        // fog of war: only what the player has seen is shown (MapExploration)
        fogImage = new GameObject("Fog", typeof(RectTransform)).AddComponent<RawImage>();
        fogImage.transform.SetParent(mapRect, false); Stretch(fogImage.rectTransform);
        fogImage.raycastTarget = false;
        labelsRoot = new GameObject("Labels", typeof(RectTransform)).GetComponent<RectTransform>();
        labelsRoot.SetParent(mapRect, false); Stretch(labelsRoot);

        foreach (var r in rs.Regions)
        {
            var rt = new GameObject("Label " + r.nameEn, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(labelsRoot, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(190f, 50f);
            var bg = Img(rt, "Bg", rounded, new Color(0.02f, 0.05f, 0.08f, 0.72f));
            Stretch(bg.rectTransform);
            var name = Text(rt, "Name", "", 16f, Ink, FontStyles.Bold);
            name.alignment = TextAlignmentOptions.Center;
            Place(name.rectTransform, 0f, -4f, 190f, 22f);
            var state = Text(rt, "State", "", 14f, Amber);
            state.alignment = TextAlignmentOptions.Center;
            Place(state.rectTransform, 0f, -25f, 190f, 20f);
            labels.Add((rt, name, state));
        }
        shuttleMarker = Img(labelsRoot, "Shuttle", dot, new Color(0.9f, 0.95f, 1f, 0.95f)).rectTransform;
        shuttleMarker.anchorMin = shuttleMarker.anchorMax = new Vector2(0.5f, 0.5f);
        shuttleMarker.sizeDelta = new Vector2(16f, 16f);
        var shuttleText = Text(shuttleMarker, "Text", "", 13f, Ink, FontStyles.Bold);
        shuttleText.alignment = TextAlignmentOptions.Center;
        Place(shuttleText.rectTransform, -42f, 20f, 100f, 18f);
        shuttleText.name = "ShuttleLabel";
        playerMarker = Img(labelsRoot, "Player", arrow, new Color(1f, 0.92f, 0.3f)).rectTransform;
        playerMarker.anchorMin = playerMarker.anchorMax = new Vector2(0.5f, 0.5f);
        playerMarker.sizeDelta = new Vector2(26f, 26f);

        // right side: title, overall progress, region list, help
        float x = MapSize + 60f, w = 1500f - x;
        var title = Text(root, "Title", "", 34f, Cyan, FontStyles.Bold);
        title.characterSpacing = 8f;
        Place(title.rectTransform, x, -36f, w, 44f);
        title.name = "MapTitle";
        mapSubtitle = Text(root, "Subtitle", "", 18f, Dim);
        Place(mapSubtitle.rectTransform, x, -82f, w, 26f);
        var obg = Img(root, "OverallBg", rounded, new Color(1f, 1f, 1f, 0.08f));
        Place(obg.rectTransform, x, -116f, w - 90f, 14f);
        overallFill = Img(obg.rectTransform, "Fill", rounded, Green);
        overallFill.type = Image.Type.Filled; overallFill.fillMethod = Image.FillMethod.Horizontal;
        Stretch(overallFill.rectTransform);
        mapOverall = Text(root, "Overall", "", 20f, Green, FontStyles.Bold);
        mapOverall.alignment = TextAlignmentOptions.Right;
        Place(mapOverall.rectTransform, x + w - 84f, -110f, 84f, 26f);

        for (int i = 0; i < rs.Regions.Count; i++)
        {
            float y = -150f - i * 58f;
            var row = Img(root, "Row" + i, rounded, new Color(0.04f, 0.1f, 0.15f, 0.85f));
            Place(row.rectTransform, x, y, w, 50f);
            var d = Img(row.rectTransform, "Dot", diamond, Cyan);
            Place(d.rectTransform, 14f, -17f, 16f, 16f);
            var name = Text(row.rectTransform, "Name", "", 18f, Ink, FontStyles.Bold);
            Place(name.rectTransform, 40f, -4f, 260f, 24f);
            var state = Text(row.rectTransform, "State", "", 14f, Dim);
            Place(state.rectTransform, 40f, -26f, w - 60f, 20f);
            var pbg = Img(row.rectTransform, "Bar", rounded, new Color(1f, 1f, 1f, 0.08f));
            Place(pbg.rectTransform, w - 200f, -12f, 180f, 10f);
            var fill = Img(pbg.rectTransform, "Fill", rounded, Green);
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal;
            Stretch(fill.rectTransform);
            rows.Add((name, state, fill, d));
        }
        var help = Text(root, "Help", "", 15f, Dim);
        help.textWrappingMode = TextWrappingModes.Normal;
        Place(help.rectTransform, x, -150f - rs.Regions.Count * 58f - 6f, w, 150f);
        help.name = "MapHelp";

        mapGroup.alpha = 0f;
        mapCanvas.gameObject.SetActive(false);
    }

    public void SetOpen(bool value)
    {
        if (open == value) return;
        open = value;
        IsOpen = value;
        if (value)
        {
            mapCanvas.gameObject.SetActive(true);
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            if (NetSession.CanPause) Time.timeScale = 0f; // online the world keeps running
            GameplayInput.Block(this);
            RenderMapPicture();
            RefreshMap();
        }
        else
        {
            Time.timeScale = savedTimeScale;
            GameplayInput.Unblock(this);
        }
    }

    // A top-down picture of the crater, evenly lit whatever the time of day: a map camera renders one frame
    // into a texture (fog off and flat ambient light only while it draws).
    Camera mapCam;
    bool savedFog;
    UnityEngine.Rendering.SphericalHarmonicsL2 savedProbe;

    void RenderMapPicture()
    {
        var rect = rs.WorldRect;
        if (mapRt == null) { mapRt = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32) { name = "RegionMap" }; mapRt.Create(); }
        if (mapCam == null)
        {
            var go = new GameObject("Region Map Camera");
            go.transform.SetParent(transform, false);
            mapCam = go.AddComponent<Camera>();
            var b = rs.Ground.bounds;
            go.transform.position = new Vector3(rect.center.x, b.max.y + 60f, rect.center.y);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            mapCam.orthographic = true;
            mapCam.orthographicSize = rect.height * 0.5f;
            mapCam.aspect = 1f;
            mapCam.nearClipPlane = 1f;
            mapCam.farClipPlane = b.size.y + 200f;
            mapCam.clearFlags = CameraClearFlags.SolidColor;
            mapCam.backgroundColor = new Color(0.05f, 0.04f, 0.04f);
            mapCam.cullingMask = ~((1 << 5) | (1 << 8));
            mapCam.targetTexture = mapRt;
            mapCam.depth = -50f;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeginMapCamera;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += EndMapCamera;
        }
        // fog and ambient are per frame in URP: set them now, the map camera's end callback restores them
        if (!mapCam.enabled) BeginMapCamera(default, mapCam);
        mapCam.enabled = true;
        mapImage.texture = mapRt;
    }

    bool mapLightSet;

    void BeginMapCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != mapCam || mapLightSet) return;
        mapLightSet = true;
        savedFog = RenderSettings.fog;
        savedProbe = RenderSettings.ambientProbe;
        var flat = new UnityEngine.Rendering.SphericalHarmonicsL2();
        flat.AddAmbientLight(new Color(0.75f, 0.68f, 0.62f));
        RenderSettings.fog = false;
        RenderSettings.ambientProbe = flat;
    }

    void EndMapCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != mapCam || !mapLightSet) return;
        mapLightSet = false;
        RenderSettings.fog = savedFog;
        RenderSettings.ambientProbe = savedProbe;
        mapCam.enabled = false; // one picture per opening
    }

    void RefreshMap()
    {
        var title = mapCanvas.transform.Find("Root/MapTitle")?.GetComponent<TMP_Text>();
        if (title != null) title.text = T("BÖLGE HARİTASI", "REGION MAP");
        int done = rs.DoneCount, n = rs.Regions.Count;
        mapSubtitle.text = rs.AllDone ? T("Görev tamamlandı: Mars'ın her yeri yeşil!", "Quest complete: all of Mars is green!")
            : string.Format(T("Mars'ı yeşillendir · {0} / {1} bölge yeşil", "Green Mars · {0} / {1} regions green"), done, n);
        overallFill.fillAmount = rs.Overall;
        mapOverall.text = Tr ? "%" + Mathf.FloorToInt(rs.Overall * 100f) : Mathf.FloorToInt(rs.Overall * 100f) + "%";

        var ex = MapExploration.Instance;
        for (int i = 0; i < n; i++)
        {
            var r = rs.Regions[i];
            var row = rows[i];
            row.name.text = r.Name;
            row.fill.fillAmount = r.progress;
            string state; Color c;
            if (r.Done) { state = T("Yemyeşil · bitki ve oksijen üretiyor", "Lush · adds plants and oxygen"); c = Green; }
            else if (r.strength > 0f) { state = string.Format(T("Yeşilleniyor %{0} · {1} makine · yaklaşık {2} dk", "Greening {0}% · {1} machine(s) · about {2} min"), Mathf.FloorToInt(r.progress * 100f), r.machines, Mathf.Max(1, Mathf.CeilToInt(r.MinutesLeft))); c = new Color(0.8f, 1f, 0.45f); }
            else if (r.progress > 0f) { state = string.Format(T("%{0} yeşil · durdu: makine yok", "{0}% green · stopped: no machine"), Mathf.FloorToInt(r.progress * 100f)); c = Amber; }
            else { state = T("Çorak · bir bitki makinesi bekliyor", "Barren · waiting for a plant machine"); c = Amber; }
            row.state.text = state; row.state.color = c;
            row.dot.color = r.Done ? Green : r.strength > 0f ? new Color(0.8f, 1f, 0.45f) : Cyan;

            var label = labels[i];
            label.name.text = r.Name;
            label.state.text = r.Done ? T("yeşil", "green") : r.strength > 0f || r.progress > 0f ? (Tr ? "%" + Mathf.FloorToInt(r.progress * 100f) : Mathf.FloorToInt(r.progress * 100f) + "%") : T("çorak", "barren");
            label.state.color = r.Done ? Green : r.strength > 0f ? new Color(0.8f, 1f, 0.45f) : Amber;
            label.rt.anchoredPosition = MapPoint(r.site);
            // a region's name shows on the map once its centre has been seen
            bool known = ex == null || ex.SeenAt(r.site) > 0.5f || r.progress > 0f;
            label.rt.gameObject.SetActive(known);
            if (!known && !r.Done && r.progress <= 0f) { row.state.text = T("Keşfedilmedi · haritada karanlık", "Unexplored · dark on the map"); row.state.color = Dim; }
        }
        if (ex != null) { fogImage.texture = ex.FogTexture(new Color(0.03f, 0.06f, 0.09f, 1f)); fogImage.enabled = true; }
        else fogImage.enabled = false;
        var help = mapCanvas.transform.Find("Root/MapHelp")?.GetComponent<TMP_Text>();
        if (help != null)
            help.text = T("<b>Nasıl yeşillendirilir?</b> Bir bölgenin içine tohum saksısı, tohum ekici, çiçek tarlası ya da büyümüş bir fidan yerleştir. Her makine kendi çevresinden yavaş yavaş yeşillendirir; bölgeye ne kadar çok makine koyarsan o kadar çabuk biter. Gezegenin bitki değeri en az 5 olmalı. Yeşil bölgeler gezegene bitki ve oksijen katar. Haritanın karanlık yerleri henüz görmediğin yerler: gezdikçe açılır.\n<color=#9fb4c4>[M] veya Esc: kapat</color>",
                "<b>How to green a region?</b> Place a seed pot, seed spreader, flower field or grown sapling inside it. Every machine slowly greens its own surroundings; the more machines in a region, the sooner it is done. The planet's plant level must be at least 5. Green regions add plants and oxygen to the planet. Dark parts of the map are places you haven't seen yet: they open up as you explore.\n<color=#9fb4c4>[M] or Esc: close</color>");
        var st = shuttleMarker.Find("ShuttleLabel")?.GetComponent<TMP_Text>();
        if (st != null) st.text = T("Mekik", "Shuttle");
        shuttleMarker.gameObject.SetActive(shuttle != null);
        if (shuttle != null) shuttleMarker.anchoredPosition = MapPoint(new Vector2(shuttle.position.x, shuttle.position.z));
        DrawOverlay();
    }

    void AnimateMap()
    {
        bool showPlayer = player != null && !InteriorEnvironment.Inside;
        playerMarker.gameObject.SetActive(showPlayer);
        if (showPlayer)
        {
            playerMarker.anchoredPosition = MapPoint(new Vector2(player.position.x, player.position.z));
            float yaw = player.eulerAngles.y;
            playerMarker.localEulerAngles = new Vector3(0f, 0f, -yaw);
            float s = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 5f);
            playerMarker.localScale = new Vector3(s, s, 1f);
        }
        for (int i = 0; i < labels.Count; i++)
        {
            bool hl = rs.Regions[i] == target;
            float s = hl ? 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 4f) : 1f;
            labels[i].rt.localScale = new Vector3(s, s, 1f);
        }
    }

    Vector2 MapPoint(Vector2 world)
    {
        var r = rs.WorldRect;
        return new Vector2((world.x - r.center.x) / r.width * MapSize, (world.y - r.center.y) / r.height * MapSize);
    }

    // Region tint by state plus bright borders between regions.
    void DrawOverlay()
    {
        int n = RegionSystem.MaskSize;
        if (overlayTex == null) overlayTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[n * n];
        var tint = new Color32[rs.Regions.Count];
        for (int k = 0; k < rs.Regions.Count; k++)
        {
            var r = rs.Regions[k];
            tint[k] = r.Done ? new Color32(90, 255, 130, 60) : r.strength > 0f || r.progress > 0f ? new Color32(205, 255, 110, 45) : new Color32(255, 120, 80, 38);
            if (r == target && !r.Done) tint[k] = new Color32(90, 230, 255, 70);
        }
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            int i = y * n + x;
            byte o = rs.OwnerOfTexel(i);
            if (o == 255) { px[i] = new Color32(0, 0, 0, 0); continue; }
            bool border = (x > 0 && Diff(o, rs.OwnerOfTexel(i - 1))) || (x < n - 1 && Diff(o, rs.OwnerOfTexel(i + 1)))
                       || (y > 0 && Diff(o, rs.OwnerOfTexel(i - n))) || (y < n - 1 && Diff(o, rs.OwnerOfTexel(i + n)));
            px[i] = border ? new Color32(200, 240, 255, 150) : tint[o];
        }
        overlayTex.SetPixels32(px);
        overlayTex.Apply(false);
        overlayImage.texture = overlayTex;
    }

    static bool Diff(byte a, byte b) => b != 255 && a != b;

    // ---- helpers -----------------------------------------------------------------------------------------------

    Canvas MakeCanvas(string name, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    static Image Img(Transform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        img.color = color; img.raycastTarget = false;
        return img;
    }

    TMP_Text Text(Transform parent, string name, string text, float size, Color color, FontStyles style = FontStyles.Normal)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.font = font; t.fontSize = size; t.color = color; t.fontStyle = style; t.text = text;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow; t.raycastTarget = false;
        t.alignment = TextAlignmentOptions.TopLeft;
        return t;
    }

    static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // 0 = diamond, 1 = arrow pointing up
    static Sprite Shape(int size, int kind)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float c = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float fx = x + 0.5f - c, fy = y + 0.5f - c, a;
            if (kind == 0) a = Mathf.Clamp01(c - 1f - (Mathf.Abs(fx) + Mathf.Abs(fy)));
            else
            {
                // arrow head: wide at the bottom, point at the top, notched base
                float t = (fy + c) / size;               // 0 bottom .. 1 top
                float half = (1f - t) * c * 0.9f;
                float notch = Mathf.Max(0f, 0.35f - t) * c * 2.2f;
                a = Mathf.Clamp01(half - Mathf.Abs(fx)) * Mathf.Clamp01(Mathf.Abs(fx) - notch + 1f);
                if (y < 2 || y > size - 2) a = 0f;
            }
            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
