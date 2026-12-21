using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// The page of a <see cref="LabDevice"/> (code-built, sort 34; Esc or "Kapat" closes; the game keeps running):
/// workbench = guide / research tree buttons and the lab's research speed; BioCore server = the running research,
/// time left and where the research speed comes from; DSU-1 detector = a scan of 250 m around it (ores and
/// chests by kind, how many, the nearest one and its direction) with a button per kind that marks them on the
/// screen (<see cref="WorldHighlighter"/>).
/// </summary>
public class LabDeviceUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    static LabDeviceUI instance;

    const float ScanMeters = 250f, ScanSeconds = 1.6f;
    const int MaxRows = 12;
    static readonly Color Cyan = new Color(0.35f, 0.9f, 1f), Ink = new Color(0.88f, 0.95f, 1f), Dim = new Color(0.6f, 0.72f, 0.8f);
    static readonly Color Panel = new Color(0.03f, 0.07f, 0.11f, 0.96f), Card = new Color(0.05f, 0.11f, 0.16f, 0.95f);

    LabDevice device;
    Canvas canvas;
    TMP_FontAsset font;
    Sprite rounded, dot;
    Image icon, scanFill;
    RectTransform scanBar;
    TMP_Text title, subtitle, description, status;
    readonly List<(GameObject go, Image dot, TMP_Text name, TMP_Text info, Button button, TMP_Text label)> rows = new List<(GameObject, Image, TMP_Text, TMP_Text, Button, TMP_Text)>();
    readonly List<(Button b, TMP_Text t)> actions = new List<(Button, TMP_Text)>();
    InputAction cancel;
    float nextRefresh, scanStart = -100f;
    readonly List<(string id, string name, Color color, int count, float nearest, Vector3 dir)> found = new List<(string, string, Color, int, float, Vector3)>();

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");
    static string T(string tr, string en) => Tr ? tr : en;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { instance = null; IsOpen = false; }

    public static void Open(LabDevice d)
    {
        if (d == null || IsOpen) return;
        if (instance == null) { instance = new GameObject("Lab Device UI").AddComponent<LabDeviceUI>(); instance.Build(); }
        instance.Show(d);
    }

    void OnDestroy()
    {
        if (IsOpen) GameplayInput.Unblock(this);
        IsOpen = false;
        if (instance == this) instance = null;
    }

    // ---- open / close ------------------------------------------------------------------------------------------

    void Show(LabDevice d)
    {
        device = d;
        IsOpen = true;
        canvas.gameObject.SetActive(true);
        GameplayInput.Block(this);
        var item = d.Item;
        icon.sprite = item != null ? item.icon : null;
        icon.enabled = icon.sprite != null;
        title.text = d.DisplayName.ToUpperInvariant();
        subtitle.text = T("LABORATUVAR CİHAZI", "LAB DEVICE");
        foreach (var r in rows) r.go.SetActive(false);
        scanBar.gameObject.SetActive(false);
        status.gameObject.SetActive(true);
        switch (d.kind)
        {
            case LabDevice.Kind.Workbench:
                description.text = T("Laboratuvarın çalışma tezgâhı. Teknoloji rehberindeki tarifleri buradan üretir, araştırma ağacını buradan yönetirsin. Yerleştirilen her laboratuvar cihazı araştırmayı %15 hızlandırır.",
                    "The lab's workbench. Craft the guide's recipes and manage the research tree from here. Every placed lab device speeds research up by 15%.");
                SetActions((T("Teknoloji Rehberi", "Technology Guide"), OpenGuide), (T("Araştırma Ağacı", "Research Tree"), OpenResearch));
                break;
            case LabDevice.Kind.Server:
                description.text = T("BioCore sunucusu araştırma verilerini işler: her sunucu araştırmayı ayrıca %35 hızlandırır (en çok 2 sunucu). Çalışan araştırmayı buradan izleyebilirsin.",
                    "The BioCore server processes research data: each server speeds research up by another 35% (up to 2). Follow the running research here.");
                SetActions((T("Araştırma Ağacı", "Research Tree"), OpenResearch));
                break;
            default:
                description.text = T("DSU-1 dedektörü çevresindeki 250 metreyi tarar: hangi madenden kaç tane olduğunu, en yakınının uzaklığını ve yönünü gösterir. \"İşaretle\" ile o türü ekranda görünür yaparsın.",
                    "The DSU-1 detector scans 250 m around it: how many of each ore there are, the nearest one's distance and direction. \"Mark\" shows that kind on the screen.");
                SetActions((T("Yeniden Tara", "Scan Again"), StartScan));
                StartScan();
                break;
        }
        nextRefresh = 0f;
    }

    void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        canvas.gameObject.SetActive(false);
        GameplayInput.Unblock(this);
    }

    void OpenGuide()
    {
        Close();
        var guide = FindAnyObjectByType<GuideUI>();
        if (guide == null) return;
        guide.SetOpen(true);
        guide.ShowTab(GuideTab.Crafting);
    }

    void OpenResearch()
    {
        Close();
        var r = FindAnyObjectByType<ResearchUI>();
        if (r != null) r.SetOpen(true);
    }

    void Update()
    {
        if (!IsOpen) return;
        if (device == null) { Close(); return; }
        if (cancel != null && cancel.WasPressedThisFrame() && MenuKit.CancelFree) { MenuKit.UseCancel(); Close(); return; }
        if (device.kind == LabDevice.Kind.Detector) UpdateScan();
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.5f;
        if (device.kind != LabDevice.Kind.Detector) status.text = ResearchStatus(device.kind == LabDevice.Kind.Server);
    }

    // ---- research status ---------------------------------------------------------------------------------------

    static string ResearchStatus(bool detailed)
    {
        var rm = ResearchManager.Instance;
        ResearchManager.LabBonuses(out float devices, out float servers, out float panels);
        float total = ResearchManager.SpeedMultiplier;
        string s = string.Format(T("<color=#7FF5FF>Araştırma hızı: ×{0:0.00}</color>", "<color=#7FF5FF>Research speed: ×{0:0.00}</color>"), total) + "\n";
        if (rm != null && rm.Current != null)
        {
            int left = Mathf.CeilToInt(rm.SecondsLeft);
            s += string.Format(T("Çalışan araştırma: <b>{0}</b>  %{1} · kalan {2}:{3:00}", "Running research: <b>{0}</b>  {1}% · {2}:{3:00} left"),
                rm.Current.Name, Mathf.FloorToInt(rm.Progress01 * 100f), left / 60, left % 60) + "\n";
        }
        else s += T("Şu an çalışan bir araştırma yok.", "No research is running right now.") + "\n";
        if (detailed)
        {
            s += "\n" + T("<color=#9fb4c4>Hızın kaynakları</color>", "<color=#9fb4c4>Where the speed comes from</color>") + "\n";
            s += string.Format(T("  Laboratuvar cihazları: +%{0}", "  Lab devices: +{0}%"), Mathf.RoundToInt(devices * 100f)) + "\n";
            s += string.Format(T("  BioCore sunucuları: +%{0}", "  BioCore servers: +{0}%"), Mathf.RoundToInt(servers * 100f)) + "\n";
            s += string.Format(T("  Laboratuvar panelleri: +%{0}", "  Lab panels: +{0}%"), Mathf.RoundToInt(panels * 100f)) + "\n";
            s += string.Format(T("  Araştırma geliştirmeleri: +%{0}", "  Research upgrades: +{0}%"), Mathf.RoundToInt(ResearchManager.Bonus(ResearchEffect.ResearchSpeed) * 100f));
        }
        return s;
    }

    // ---- detector ----------------------------------------------------------------------------------------------

    void StartScan()
    {
        scanStart = Time.unscaledTime;
        found.Clear();
        foreach (var r in rows) r.go.SetActive(false);
        scanBar.gameObject.SetActive(true);
        Sfx.Play2D(Sfx.UiOpen, 0.5f);
    }

    void UpdateScan()
    {
        float t = (Time.unscaledTime - scanStart) / ScanSeconds;
        if (t < 1f)
        {
            scanFill.fillAmount = t;
            status.text = string.Format(T("Taranıyor… %{0}", "Scanning… {0}%"), Mathf.FloorToInt(t * 100f));
            return;
        }
        if (scanBar.gameObject.activeSelf) { scanBar.gameObject.SetActive(false); Scan(); Sfx.Play2D(Sfx.Produce, 0.5f); }
        RefreshRows();
    }

    void Scan()
    {
        float m = Sfx.UnitsPerMeter;
        float radius = ScanMeters * m;
        Vector3 at = device.transform.position;
        var groups = new Dictionary<string, (string name, Color color, int count, float nearest, Vector3 dir)>();
        foreach (var n in ResourceNode.All)
        {
            if (n == null) continue;
            Vector3 d = n.transform.position - at; d.y = 0f;
            float dist = d.magnitude;
            if (dist > radius) continue;
            string id = n.resourceId;
            string name = n.kind == ResourceNode.Kind.Chest ? ResourceCatalog.CategoryName(ResourceNode.Kind.Chest) : ResourceCatalog.ResourceName(id);
            if (!groups.TryGetValue(id, out var g)) g = (name, ResourceCatalog.ColorFor(id), 0, float.MaxValue, Vector3.zero);
            g.count++;
            if (dist < g.nearest) { g.nearest = dist; g.dir = d; }
            groups[id] = g;
        }
        found.Clear();
        foreach (var kv in groups) found.Add((kv.Key, kv.Value.name, kv.Value.color, kv.Value.count, kv.Value.nearest / m, kv.Value.dir));
        found.Sort((a, b) => a.nearest.CompareTo(b.nearest));
        status.text = found.Count == 0 ? T("Çevrede maden bulunamadı.", "No ores found around here.")
            : string.Format(T("{0} tür bulundu · 250 m içinde toplam {1} kaynak", "{0} kinds found · {1} resources within 250 m"), found.Count, Total());
    }

    int Total() { int n = 0; foreach (var f in found) n += f.count; return n; }

    void RefreshRows()
    {
        var hl = FindAnyObjectByType<WorldHighlighter>();
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            bool show = i < found.Count;
            if (r.go.activeSelf != show) r.go.SetActive(show);
            if (!show) continue;
            var f = found[i];
            r.dot.color = f.color;
            r.name.text = f.name;
            r.info.text = string.Format(T("{0} adet · en yakını {1} m {2}", "{0} found · nearest {1} m {2}"), f.count, Mathf.RoundToInt(f.nearest / 5f) * 5, Direction(f.dir));
            bool on = hl != null && hl.IsActive(f.id);
            r.label.text = hl == null ? "-" : on ? T("İşareti Kaldır", "Unmark") : T("İşaretle", "Mark");
            r.button.interactable = hl != null;
            r.button.GetComponent<Image>().color = on ? new Color(0.25f, 0.75f, 0.45f, 0.95f) : new Color(0.12f, 0.35f, 0.45f, 0.95f);
        }
    }

    void ToggleMark(int i)
    {
        if (i >= found.Count) return;
        var hl = FindAnyObjectByType<WorldHighlighter>();
        if (hl == null) return;
        hl.Toggle(found[i].id);
        Sfx.Play2D(Sfx.UiClick);
    }

    static string Direction(Vector3 d)
    {
        float a = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + 22.5f, 360f);
        int i = Mathf.FloorToInt(a / 45f) % 8;
        string[] tr = { "kuzeyde", "kuzeydoğuda", "doğuda", "güneydoğuda", "güneyde", "güneybatıda", "batıda", "kuzeybatıda" };
        string[] en = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
        return Tr ? tr[i] : en[i];
    }

    // ---- building ----------------------------------------------------------------------------------------------

    void SetActions(params (string label, System.Action run)[] list)
    {
        for (int i = 0; i < actions.Count; i++)
        {
            bool show = i < list.Length;
            actions[i].b.gameObject.SetActive(show);
            if (!show) continue;
            actions[i].t.text = list[i].label;
            var run = list[i].run;
            actions[i].b.onClick.RemoveAllListeners();
            actions[i].b.onClick.AddListener(() => run());
        }
    }

    void Build()
    {
        cancel = InputSystem.actions.FindAction("UI/Cancel", false);
        cancel?.Enable();
        foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)) if (t.font != null) { font = t.font; break; }
        if (font == null) font = TMP_Settings.defaultFontAsset;
        rounded = ScreenNotice.RoundedSprite(64, 14);
        dot = ScreenNotice.RoundedSprite(32, 16);

        var go = new GameObject("Canvas");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 34;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();

        var dim = Img(go.transform, "Dim", null, new Color(0f, 0.02f, 0.04f, 0.6f));
        Stretch(dim.rectTransform); dim.raycastTarget = true;
        var glow = Img(go.transform, "Border", rounded, new Color(Cyan.r, Cyan.g, Cyan.b, 0.45f)).rectTransform;
        glow.anchorMin = glow.anchorMax = glow.pivot = new Vector2(0.5f, 0.5f);
        glow.sizeDelta = new Vector2(864f, 724f);
        var win = Img(go.transform, "Window", rounded, Panel).rectTransform;
        win.anchorMin = win.anchorMax = win.pivot = new Vector2(0.5f, 0.5f);
        win.sizeDelta = new Vector2(860f, 720f);

        var iconBg = Img(win, "IconBg", rounded, Card);
        Place(iconBg.rectTransform, 28f, -26f, 96f, 96f);
        icon = Img(iconBg.rectTransform, "Icon", null, Color.white);
        icon.preserveAspect = true;
        Place(icon.rectTransform, 8f, -8f, 80f, 80f);
        title = Text(win, "Title", 30f, Cyan, FontStyles.Bold);
        title.characterSpacing = 3f;
        Place(title.rectTransform, 144f, -34f, 680f, 40f);
        subtitle = Text(win, "Subtitle", 15f, Dim);
        subtitle.characterSpacing = 6f;
        Place(subtitle.rectTransform, 146f, -78f, 680f, 22f);
        description = Text(win, "Description", 18f, Ink);
        description.textWrappingMode = TextWrappingModes.Normal;
        Place(description.rectTransform, 30f, -140f, 800f, 86f);

        var body = Img(win, "Body", rounded, Card).rectTransform;
        Place(body, 28f, -236f, 804f, 396f);
        status = Text(body, "Status", 18f, Ink);
        status.textWrappingMode = TextWrappingModes.Normal;
        status.lineSpacing = 6f;
        Place(status.rectTransform, 20f, -14f, 764f, 370f);

        scanBar = Img(body, "ScanBar", rounded, new Color(1f, 1f, 1f, 0.08f)).rectTransform;
        Place(scanBar, 20f, -52f, 764f, 12f);
        scanFill = Img(scanBar, "Fill", rounded, Cyan);
        scanFill.type = Image.Type.Filled; scanFill.fillMethod = Image.FillMethod.Horizontal;
        Stretch(scanFill.rectTransform);

        for (int i = 0; i < MaxRows; i++)
        {
            var row = new GameObject("Row" + i, typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(body, false);
            Place(row, 16f, -44f - i * 29f, 772f, 27f);
            var d = Img(row, "Dot", dot, Color.white);
            Place(d.rectTransform, 4f, -8f, 12f, 12f);
            var n = Text(row, "Name", 17f, Ink, FontStyles.Bold);
            Place(n.rectTransform, 24f, -2f, 190f, 26f);
            var info = Text(row, "Info", 16f, Dim);
            Place(info.rectTransform, 216f, -3f, 400f, 26f);
            int index = i;
            var (button, label) = MakeButton(row, "Mark", 620f, -1f, 150f, 26f, 14f, () => ToggleMark(index));
            rows.Add((row.gameObject, d, n, info, button, label));
            row.gameObject.SetActive(false);
        }

        for (int i = 0; i < 2; i++) actions.Add(MakeButton(win, "Action" + i, 28f + i * 236f, -650f, 220f, 44f, 18f, null));
        var close = MakeButton(win, "Close", 692f, -650f, 140f, 44f, 18f, Close);
        close.t.text = T("Kapat", "Close");
        close.b.GetComponent<Image>().color = new Color(0.22f, 0.24f, 0.28f, 0.95f);
        canvas.gameObject.SetActive(false);
    }

    (Button b, TMP_Text t) MakeButton(Transform parent, string name, float x, float y, float w, float h, float size, System.Action onClick)
    {
        var img = Img(parent, name, rounded, new Color(0.12f, 0.35f, 0.45f, 0.95f));
        img.raycastTarget = true;
        Place(img.rectTransform, x, y, w, h);
        var b = img.gameObject.AddComponent<Button>();
        var colors = b.colors; colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f); colors.pressedColor = new Color(0.8f, 0.8f, 0.8f); b.colors = colors;
        if (onClick != null) b.onClick.AddListener(() => onClick());
        var t = Text(img.rectTransform, "Label", size, Ink, FontStyles.Bold);
        t.alignment = TextAlignmentOptions.Center;
        Stretch(t.rectTransform);
        return (b, t);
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

    TMP_Text Text(Transform parent, string name, float size, Color color, FontStyles style = FontStyles.Normal)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.font = font; t.fontSize = size; t.color = color; t.fontStyle = style;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.raycastTarget = false;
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
}
