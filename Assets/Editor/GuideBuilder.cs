using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using static GameHudBuilder;

/// <summary>
/// Builds the crafting &amp; technology guide (B) in the open game scene: the "GuideScreen" canvas with
/// <see cref="GuideUI"/> and <see cref="GuideProgress"/>, its category icons (Assets/UI/Guide), and — the first
/// time — example entries in Assets/Resources/Guide that only use items already in the game.
/// Menus: Tools > Guide > Rebuild Guide Screen, Tools > Guide > Create Example Entries.
/// </summary>
public static class GuideBuilder
{
    const string ScreenName = "GuideScreen";
    const string IconFolder = "Assets/UI/Guide";
    const string DataRoot = "Assets/Resources/Guide";

    static readonly Color Sand = new Color(0.98f, 0.84f, 0.66f);
    static readonly Color Muted = new Color(0.78f, 0.74f, 0.7f, 0.85f);

    [MenuItem("Tools/Guide/Rebuild Guide Screen")]
    public static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (Object.FindAnyObjectByType<AstronautController>() == null)
        {
            EditorUtility.DisplayDialog("Guide", "Önce oyun sahnesini açın.", "Tamam");
            return;
        }
        LocalizationSetup.Run();
        MakeSprites(); // HUD sprites (chamfer, frames, corners, diamond, icons)
        var icons = MakeIcons();
        if (!AssetDatabase.IsValidFolder(DataRoot)) CreateExampleEntries();

        var old = GameObject.Find(ScreenName);
        if (old != null) Object.DestroyImmediate(old);

        var go = new GameObject(ScreenName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        go.layer = LayerMask.NameToLayer("UI");
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)go.transform;
        var rootGroup = go.GetComponent<CanvasGroup>();
        rootGroup.alpha = 0f; rootGroup.blocksRaycasts = false; rootGroup.interactable = false;

        // dimmed, vignetted background (also blocks clicks into the world)
        var overlay = Rect("Overlay", root); Stretch(overlay, 0f, 0f);
        var overlayGroup = overlay.gameObject.AddComponent<CanvasGroup>();
        Img(overlay, new Color(0.01f, 0.012f, 0.02f, 0.86f), null, true);
        var vig = Rect("Vignette", overlay); Stretch(vig, 0f, 0f);
        Img(vig, new Color(0f, 0f, 0f, 0.7f), AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/MainMenu/Vignette.png"), false);

        // the tablet: scales with the screen (anchored to a fraction of it)
        var window = Rect("Window", root);
        window.anchorMin = new Vector2(0.05f, 0.06f); window.anchorMax = new Vector2(0.95f, 0.94f);
        window.offsetMin = window.offsetMax = Vector2.zero;
        var back = Rect("Back", window); Stretch(back, 0f, 0f);
        Sliced(back, chamfer, new Color(0.022f, 0.027f, 0.04f, 0.97f), 0.7f).raycastTarget = true;
        var frame = Rect("Frame", window); Stretch(frame, 0f, 0f);
        Sliced(frame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.8f), 0.7f);
        for (int i = 0; i < 4; i++) Bracket(window, i);

        // header: title, tabs, tech level, close hint
        var bullet = Rect("Bullet", window);
        bullet.anchorMin = bullet.anchorMax = new Vector2(0f, 1f); bullet.pivot = new Vector2(0.5f, 0.5f);
        bullet.sizeDelta = new Vector2(11f, 11f); bullet.anchoredPosition = new Vector2(44f, -44f); bullet.localEulerAngles = new Vector3(0f, 0f, 45f);
        Img(bullet, Ember, null, false);
        var title = LocalizedText(Rect("Title", window), "guide.title", 26f, Sand, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        title.characterSpacing = 6f;
        var tRt = title.rectTransform;
        tRt.anchorMin = tRt.anchorMax = tRt.pivot = new Vector2(0f, 1f);
        tRt.sizeDelta = new Vector2(420f, 44f); tRt.anchoredPosition = new Vector2(62f, -22f);

        string[] tabKeys = { "guide.tab.crafting", "guide.tab.stations", "guide.tab.terraforming" };
        var tabButtons = new Button[3]; var tabLabels = new TMP_Text[3]; var underlines = new Graphic[3];
        for (int i = 0; i < 3; i++)
        {
            var tab = Rect("Tab_" + i, window);
            tab.anchorMin = tab.anchorMax = tab.pivot = new Vector2(0f, 1f);
            tab.sizeDelta = new Vector2(250f, 50f); tab.anchoredPosition = new Vector2(500f + i * 262f, -20f);
            var hit = Img(tab, new Color(1f, 1f, 1f, 0f), null, true);
            var b = tab.gameObject.AddComponent<Button>();
            b.targetGraphic = hit; b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var label = LocalizedText(Rect("Label", tab), tabKeys[i], 18f, Muted, FontStyles.Bold, TextAlignmentOptions.Center);
            label.characterSpacing = 3f;
            Stretch(label.rectTransform, 0f, 0f);
            var line = Rect("Underline", tab);
            line.anchorMin = new Vector2(0.08f, 0f); line.anchorMax = new Vector2(0.92f, 0f); line.pivot = new Vector2(0.5f, 0f);
            line.sizeDelta = new Vector2(0f, 3f); line.anchoredPosition = Vector2.zero;
            underlines[i] = Img(line, Ember, null, false);
            tabButtons[i] = b; tabLabels[i] = label;
        }

        var level = Text(Rect("TechLevel", window), "", 16f, Muted, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        var lRt = level.rectTransform;
        lRt.anchorMin = lRt.anchorMax = lRt.pivot = new Vector2(1f, 1f);
        lRt.sizeDelta = new Vector2(320f, 40f); lRt.anchoredPosition = new Vector2(-190f, -24f);
        var close = Rect("CloseHint", window);
        close.anchorMin = close.anchorMax = close.pivot = new Vector2(1f, 1f);
        close.sizeDelta = new Vector2(150f, 32f); close.anchoredPosition = new Vector2(-30f, -28f);
        var closeLabel = LocalizedText(Rect("Label", close), "guide.close_hint", 16f, Muted, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
        var clRt = closeLabel.rectTransform; clRt.anchorMin = Vector2.zero; clRt.anchorMax = Vector2.one; clRt.offsetMin = Vector2.zero; clRt.offsetMax = new Vector2(-40f, 0f);
        var cap = Rect("Key", close);
        cap.anchorMin = cap.anchorMax = cap.pivot = new Vector2(1f, 0.5f); cap.sizeDelta = new Vector2(30f, 30f);
        Sliced(cap, chamferFrameThin, new Color(Sand.r, Sand.g, Sand.b, 0.7f), 2f);
        var capText = Text(Rect("Text", cap), "B", 16f, Sand, FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(capText.rectTransform, 0f, 0f);

        var headerLine = Rect("HeaderLine", window);
        headerLine.anchorMin = new Vector2(0f, 1f); headerLine.anchorMax = new Vector2(1f, 1f); headerLine.pivot = new Vector2(0.5f, 1f);
        headerLine.offsetMin = new Vector2(28f, -82f); headerLine.offsetMax = new Vector2(-28f, -80f);
        Img(headerLine, new Color(Ember.r, Ember.g, Ember.b, 0.6f), fadeLine, false);

        // three columns: sub-categories | entries | page
        var subPanel = Column(window, "Categories", 0f, 0.19f);
        var subList = Rect("List", subPanel); Stretch(subList, 10f, 10f);
        var subLayout = subList.gameObject.AddComponent<VerticalLayoutGroup>();
        subLayout.spacing = 6f; subLayout.childControlWidth = true; subLayout.childControlHeight = true;
        subLayout.childForceExpandWidth = true; subLayout.childForceExpandHeight = false;

        var entryPanel = Column(window, "Entries", 0.195f, 0.49f);
        var (entryScroll, entryContent) = ScrollView(entryPanel, 10, 8f);
        var empty = LocalizedText(Rect("Empty", entryPanel), "guide.no_entries", 16f, Muted, FontStyles.Italic, TextAlignmentOptions.Center);
        Stretch(empty.rectTransform, 20f, 20f);
        empty.gameObject.SetActive(false);

        var detailPanel = Column(window, "Page", 0.495f, 1f);
        var (detailScroll, detailContent) = ScrollView(detailPanel, 26, 10f);

        var ui = go.AddComponent<GuideUI>();
        ui.root = rootGroup; ui.overlay = overlayGroup; ui.window = window;
        ui.tabButtons = tabButtons; ui.tabLabels = tabLabels; ui.tabUnderlines = underlines;
        ui.subList = subList; ui.entryList = entryContent; ui.entryScroll = entryScroll; ui.emptyText = empty;
        ui.detailContent = detailContent; ui.detailScroll = detailScroll; ui.techLevelText = level;
        ui.panelSprite = chamfer; ui.frameSprite = chamferFrameThin; ui.lockIcon = icons["Lock"]; ui.diamondIcon = diamond;
        ui.craftingIcons = new[] { icons["Cube"], icons["Wrench"], icons["Gear"], icons["Bricks"], iconStamina, icons["Atom"] };
        ui.stationIcons = new[] { icons["Gear"], icons["Gear"], icons["Leaf"], icons["Atom"], diamond };
        ui.terraformIcons = new[] { icons["Bubbles"], icons["Flame"], icons["Gauge"], icons["Cells"], iconThirst, icons["Leaf"], icons["Atom"] };

        go.AddComponent<GuideProgress>();

        Undo.RegisterCreatedObjectUndo(go, "Rebuild Guide Screen");
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[GuideBuilder] Guide screen built in " + scene.path);
    }

    static RectTransform Column(RectTransform window, string name, float x0, float x1)
    {
        var col = Rect(name, window);
        col.anchorMin = new Vector2(x0, 0f); col.anchorMax = new Vector2(x1, 1f);
        col.offsetMin = new Vector2(x0 == 0f ? 26f : 6f, 26f); col.offsetMax = new Vector2(x1 == 1f ? -26f : -6f, -100f);
        var back = Rect("Back", col); Stretch(back, 0f, 0f);
        Sliced(back, chamfer, new Color(0.035f, 0.04f, 0.055f, 0.9f), 1.2f).raycastTarget = true;
        var frame = Rect("Frame", col); Stretch(frame, 0f, 0f);
        Sliced(frame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.3f), 1.2f);
        return col;
    }

    static (ScrollRect, RectTransform) ScrollView(RectTransform parent, int padding, float spacing)
    {
        var view = Rect("Viewport", parent); Stretch(view, 4f, 4f);
        Img(view, new Color(0f, 0f, 0f, 0f), null, true);
        view.gameObject.AddComponent<RectMask2D>();
        var content = Rect("Content", view);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(padding, padding, padding, padding); layout.spacing = spacing;
        layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = parent.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view; scroll.content = content; scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30f;
        return (scroll, content);
    }

    static void Bracket(RectTransform window, int i)
    {
        bool isLeft = i % 2 == 0, isTop = i < 2;
        var cr = Rect("Corner" + i, window);
        cr.anchorMin = cr.anchorMax = new Vector2(isLeft ? 0f : 1f, isTop ? 1f : 0f); cr.pivot = new Vector2(0.5f, 0.5f);
        cr.sizeDelta = new Vector2(30f, 30f);
        cr.anchoredPosition = new Vector2(isLeft ? -6f : 6f, isTop ? 6f : -6f);
        cr.localEulerAngles = new Vector3(0f, 0f, isTop ? (isLeft ? 0f : -90f) : (isLeft ? 90f : 180f));
        Img(cr, new Color(Ember.r, Ember.g, Ember.b, 0.9f), corner, false);
    }

    // ================= icons =================

    static Dictionary<string, Sprite> MakeIcons()
    {
        if (!AssetDatabase.IsValidFolder(IconFolder)) AssetDatabase.CreateFolder("Assets/UI", "Guide");
        var d = new Dictionary<string, Sprite>();
        Sprite I(string n, System.Func<float, float, float> f) => d[n] = SpriteAt(IconFolder + "/Icon" + n + ".png", f);

        I("Lock", (x, y) =>
        {
            bool body = x >= 0.22f && x <= 0.78f && y >= 0.08f && y <= 0.55f;
            float r = Dist(x, y, 0.5f, 0.55f);
            bool shackle = y >= 0.55f && r <= 0.23f && r >= 0.14f;
            bool hole = Dist(x, y, 0.5f, 0.36f) < 0.065f || (Mathf.Abs(x - 0.5f) < 0.03f && y > 0.18f && y < 0.36f);
            return (body && !hole) || shackle ? 1f : 0f;
        });
        I("Gear", (x, y) =>
        {
            float r = Dist(x, y, 0.5f, 0.5f), a = Mathf.Atan2(y - 0.5f, x - 0.5f);
            float outer = 0.31f + (Mathf.Cos(a * 8f) > 0.25f ? 0.11f : 0f);
            return r <= outer && r >= 0.12f ? 1f : 0f;
        });
        I("Cube", (x, y) =>
        {
            var p = new Vector2(x, y);
            if (In(p, new Vector2(0.5f, 0.93f), new Vector2(0.88f, 0.71f), new Vector2(0.5f, 0.5f), new Vector2(0.12f, 0.71f))) return 1f;
            if (In(p, new Vector2(0.12f, 0.71f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.07f), new Vector2(0.12f, 0.29f))) return 0.72f;
            if (In(p, new Vector2(0.5f, 0.5f), new Vector2(0.88f, 0.71f), new Vector2(0.88f, 0.29f), new Vector2(0.5f, 0.07f))) return 0.48f;
            return 0f;
        });
        I("Wrench", (x, y) =>
        {
            float u = (x - 0.5f) * 0.7071f + (y - 0.5f) * 0.7071f, v = -(x - 0.5f) * 0.7071f + (y - 0.5f) * 0.7071f;
            bool handle = Mathf.Abs(v) < 0.075f && u > -0.42f && u < 0.16f;
            bool head = Dist(u, v, 0.24f, 0f) < 0.19f && !(Mathf.Abs(v) < 0.07f && u > 0.2f);
            return handle || head ? 1f : 0f;
        });
        I("Bricks", (x, y) =>
        {
            for (int row = 0; row < 3; row++)
            {
                float y0 = 0.12f + row * 0.26f;
                if (y < y0 || y > y0 + 0.22f) continue;
                float off = row % 2 == 0 ? 0f : 0.2f;
                float fx = Mathf.Repeat(x + off, 0.4f);
                return fx > 0.04f && x > 0.08f && x < 0.92f ? 1f : 0f;
            }
            return 0f;
        });
        I("Atom", (x, y) =>
        {
            if (Dist(x, y, 0.5f, 0.5f) < 0.08f) return 1f;
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI / 3f, c = Mathf.Cos(a), s = Mathf.Sin(a);
                float u = (x - 0.5f) * c + (y - 0.5f) * s, v = -(x - 0.5f) * s + (y - 0.5f) * c;
                float e = Mathf.Sqrt(u * u / (0.42f * 0.42f) + v * v / (0.15f * 0.15f));
                if (Mathf.Abs(e - 1f) < 0.16f) return 1f;
            }
            return 0f;
        });
        I("Leaf", (x, y) =>
        {
            bool lens = Dist(x, y, 0.32f, 0.68f) < 0.46f && Dist(x, y, 0.68f, 0.32f) < 0.46f && x + y > 0.35f;
            bool stem = SegDist(x, y, 0.14f, 0.14f, 0.36f, 0.36f) < 0.035f;
            bool vein = SegDist(x, y, 0.36f, 0.36f, 0.72f, 0.72f) < 0.018f;
            return (lens && !vein) || stem ? 1f : 0f;
        });
        I("Flame", (x, y) =>
        {
            float sway = 0.07f * Mathf.Sin((y - 0.3f) * 7f);
            float cx = 0.5f + (y > 0.3f ? sway : 0f);
            if (Dist(x, y, 0.5f, 0.3f) < 0.25f) return Dist(x, y, 0.5f, 0.26f) < 0.1f ? 0f : 1f;
            if (y >= 0.3f && y <= 0.95f) { float k = (0.95f - y) / 0.65f; return Mathf.Abs(x - cx) <= 0.25f * Mathf.Pow(k, 0.8f) ? 1f : 0f; }
            return 0f;
        });
        I("Gauge", (x, y) =>
        {
            float r = Dist(x, y, 0.5f, 0.45f), a = Mathf.Atan2(y - 0.45f, x - 0.5f) * Mathf.Rad2Deg;
            bool ring = r < 0.42f && r > 0.33f && (a > -35f || a < -145f);
            bool needle = SegDist(x, y, 0.5f, 0.45f, 0.72f, 0.67f) < 0.04f;
            return ring || needle || r < 0.07f ? 1f : 0f;
        });
        I("Bubbles", (x, y) =>
        {
            float a = Dist(x, y, 0.36f, 0.38f), b = Dist(x, y, 0.68f, 0.68f);
            return (a < 0.24f && a > 0.17f) || (b < 0.16f && b > 0.1f) || Dist(x, y, 0.74f, 0.3f) < 0.08f ? 1f : 0f;
        });
        I("Cells", (x, y) =>
            Dist(x, y, 0.38f, 0.4f) < 0.21f || Dist(x, y, 0.68f, 0.58f) < 0.16f || Dist(x, y, 0.46f, 0.78f) < 0.1f ? 1f : 0f);
        return d;
    }

    static float Dist(float x, float y, float cx, float cy) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));

    static float SegDist(float x, float y, float ax, float ay, float bx, float by)
    {
        var p = new Vector2(x, y); var a = new Vector2(ax, ay); var b = new Vector2(bx, by);
        var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (p - (a + ab * t)).magnitude;
    }

    static bool In(Vector2 p, params Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        return inside;
    }

    static Sprite SpriteAt(string path, System.Func<float, float, float> alpha)
    {
        const int size = 64, ss = 4;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int px = 0; px < size; px++)
            for (int py = 0; py < size; py++)
            {
                float sum = 0f;
                for (int sx = 0; sx < ss; sx++)
                    for (int sy = 0; sy < ss; sy++)
                        sum += Mathf.Clamp01(alpha((px + (sx + 0.5f) / ss) / size, (py + (sy + 0.5f) / ss) / size));
                tex.SetPixel(px, py, new Color(1f, 1f, 1f, sum / (ss * ss)));
            }
        tex.Apply();
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true; imp.mipmapEnabled = false; imp.wrapMode = TextureWrapMode.Clamp;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // ================= example data =================

    /// <summary>
    /// Example stations, recipes and terraforming technologies. They only use items that already exist
    /// (ores, food, water, oxygen tank, circuit board) and are data for the guide — nothing is crafted yet.
    /// Edit or delete them freely; anything in Assets/Resources/Guide shows up in the guide.
    /// </summary>
    [MenuItem("Tools/Guide/Create Example Entries")]
    public static void CreateExampleEntries()
    {
        written.Clear();
        Folder("Assets", "Resources"); Folder("Assets/Resources", "Guide");
        Folder(DataRoot, "Stations"); Folder(DataRoot, "Recipes"); Folder(DataRoot, "Terraforming");
        ItemDefinition I(string file) => AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/" + file + ".asset");
        // Ore item assets keep their first ids; the names shown in game are real materials (see LocalizationSetup):
        var iron = I("Ore_Stone"); var ice = I("Ore_Ice"); var copper = I("Ore_Copper"); var silicon = I("Ore_Crystal");
        var coal = I("Ore_Coal"); var lithium = I("Ore_Geode"); var aluminium = I("Ore_Turquoise"); var sulfur = I("Ore_Gold");
        var nickel = I("Ore_Olivine"); var titanium = I("Ore_Meteorite");
        var food = I("Item_food"); var water = I("Item_water"); var tank = I("Item_oxygen_tank"); var circuit = I("Item_circuit_board");
        var grassSeed = I("Item_seed_grass"); var flowerSeed = I("Item_seed_flower");
        var locker = I("Item_storage_locker");       // Tools > World > Furnish Shuttle Interior
        var flashlight = I("Item_flashlight"); var drill = I("Item_advanced_drill"); var floorPanel = I("Item_floor_panel"); // Tools > Items > Build Crafted Items
        var wallPanel = I("Item_wall_panel"); var generator = I("Item_coal_generator"); var solar = I("Item_solar_panel"); var battery = I("Item_battery_pack");

        Ingredient G(ItemDefinition item, int n) => new Ingredient { item = item, amount = n };
        UnlockRequirement Lvl(int l) => new UnlockRequirement { kind = UnlockRequirement.Kind.TechLevel, techLevel = l };
        UnlockRequirement After(GuideEntry e) => new UnlockRequirement { kind = UnlockRequirement.Kind.EntryUnlocked, entry = e };
        UnlockRequirement Built(CraftingStation st) => new UnlockRequirement { kind = UnlockRequirement.Kind.StationBuilt, entry = st };
        UnlockRequirement Planet(PlanetStat s, float v) => new UnlockRequirement { kind = UnlockRequirement.Kind.PlanetStat, stat = s, minValue = v };
        var none = new UnlockRequirement[0];

        // Old entries that were renamed.
        foreach (var old in new[] { "Recipes/Recipe_QuantumCore", "Stations/Station_CrystalRefinery", "Recipes/Recipe_CeilingPanel" })
            if (AssetDatabase.LoadAssetAtPath<GuideEntry>(DataRoot + "/" + old + ".asset") != null) AssetDatabase.DeleteAsset(DataRoot + "/" + old + ".asset");

        // ---- stations ----
        // Progression: the basic workbench comes with the shuttle; building the advanced workbench opens its recipes
        // and the technology lab, which in turn opens the chemical refinery.
        CraftingStation S(string file, string id, string name, string desc, int order, CraftingStation.Category cat, bool open, bool builtAtStart, Ingredient[] cost, UnlockRequirement[] req)
        {
            var st = Entry<CraftingStation>("Stations/" + file, id, name, desc, order, open, false, cost, null, req);
            st.category = cat; st.startsBuilt = builtAtStart;
            return st;
        }
        var basic = S("Station_BasicWorkbench", "basic_workbench", "Temel Üretim Masası",
            "Mekikle gelen katlanabilir çalışma masası. Su, oksijen tüpü, basit alet ve yapı parçaları üretir.", 0, CraftingStation.Category.Basic, true, true,
            new[] { G(iron, 4), G(copper, 2) }, none);
        var advanced = S("Station_AdvancedWorkbench", "advanced_workbench", "Gelişmiş Üretim Masası",
            "Hassas elektronik, gelişmiş alet ve enerji parçaları üretebilen masa.", 1, CraftingStation.Category.Advanced, true, false,
            new[] { G(titanium, 3), G(iron, 4), G(copper, 2) }, none);
        var bio = S("Station_BiologyLab", "biology_lab", "Biyoloji Laboratuvarı",
            "Mikroorganizma ve tohum çalışmaları için kapalı, basınçlı laboratuvar.", 2, CraftingStation.Category.BiologyLab, false, false,
            new[] { G(aluminium, 3), G(circuit, 2), G(ice, 3) }, new[] { Planet(PlanetStat.Oxygen, 50f) });
        bio.lockedHint = "Bu laboratuvarı açmak için gezegenin oksijen seviyesini yükselt.";
        var techLab = S("Station_TechLab", "technology_lab", "Teknoloji Laboratuvarı",
            "Batarya ve ileri teknoloji parçalarının üretildiği laboratuvar.", 3, CraftingStation.Category.TechnologyLab, false, false,
            new[] { G(titanium, 3), G(silicon, 3), G(circuit, 2) }, new[] { Built(advanced) });
        var refinery = S("Station_ChemicalRefinery", "chemical_refinery", "Kimya Rafinerisi",
            "Sülfürü işleyerek sera gazı ve kimyasal üreten tesis.", 4, CraftingStation.Category.Special, false, false,
            new[] { G(sulfur, 4), G(iron, 3), G(copper, 2) }, new[] { Built(techLab) });

        // ---- recipes ----  (all open from the start; the station they need is what gates them)
        void R(string file, string id, string name, string desc, Recipe.Category cat, int order, Ingredient[] ing, CraftingStation st, ItemDefinition output)
        {
            var r = Entry<Recipe>("Recipes/" + file, id, name, desc, order, true, false, ing, st, none);
            r.category = cat; r.outputItem = output; r.outputAmount = 1;
        }
        R("Recipe_WaterPouch", "water_pouch", "Su Kesesi", "Buzu eriterek bir kese içme suyu hazırlar.", Recipe.Category.BasicCrafting, 0,
          new[] { G(ice, 2) }, basic, water);
        R("Recipe_OxygenTank", "oxygen_tank", "Oksijen Tüpü", "Buzdan ayrıştırılan oksijeni alüminyum bir tüpe doldurur.", Recipe.Category.BasicCrafting, 1,
          new[] { G(ice, 2), G(aluminium, 1) }, basic, tank);
        R("Recipe_CircuitBoard", "circuit_board", "Devre Kartı", "Silikon çipler ve bakır yollarla basit bir devre kartı.", Recipe.Category.BasicCrafting, 2,
          new[] { G(silicon, 2), G(copper, 2) }, advanced, circuit);
        R("Recipe_Flashlight", "flashlight", "El Feneri", "Lityum pille çalışan, silikon LED'li alüminyum fener.", Recipe.Category.ToolsAndEquipment, 0,
          new[] { G(aluminium, 1), G(lithium, 1), G(silicon, 1) }, basic, flashlight);
        R("Recipe_AdvancedDrill", "advanced_drill", "Gelişmiş Matkap", "Titanyum uçlu, sert kayaları hızlı kazan elektrikli matkap.", Recipe.Category.ToolsAndEquipment, 1,
          new[] { G(titanium, 2), G(iron, 2), G(circuit, 1) }, advanced, drill);
        R("Recipe_FloorPanel", "floor_panel", "Zemin Paneli", "Üs inşası için 3 m'lik demir zemin plakası. Yerleştir: önündeki kareye düz oturur, yan yana koyduklarında düz bir platform olur.", Recipe.Category.Structures, 0,
          new[] { G(iron, 3) }, basic, floorPanel);
        R("Recipe_WallPanel", "wall_panel", "Duvar Paneli", "Alüminyum çerçeveli demir duvar. Yerleştir: bulunduğun karenin baktığın kenarına dikilir; zemin panelleriyle oda kurarsın.", Recipe.Category.Structures, 1,
          new[] { G(iron, 2), G(aluminium, 1) }, basic, wallPanel);
        if (locker != null)
            R("Recipe_StorageLocker", "storage_locker", "Depolama Dolabı", "9 bölmeli metal dolap. Envanterde sağ tık > Yerleştir ile önüne kurulur, E ile açılır.", Recipe.Category.Structures, 2,
              new[] { G(iron, 4), G(aluminium, 2) }, basic, locker);
        var labWall = I("Item_lab_wall_panel"); var labFloor = I("Item_lab_floor_panel"); var labCeiling = I("Item_lab_ceiling_panel");
        var planetDrill = I("Item_planetary_drill");   // Tools > World > Build Machines and Lab
        var weatherStation = I("Item_weather_station"); var satcom = I("Item_satcom_station");
        void Lab(string file, string id, string name, string desc, int order, Ingredient[] ing, CraftingStation st)
        {
            var item = I("Item_" + id);
            if (item != null) R(file, id, name, desc, Recipe.Category.Structures, order, ing, st, item);
        }
        Lab("Recipe_LabWallPanel", "lab_wall_panel", "Laboratuvar Duvar Paneli", "Işık şeritli, pencereli beyaz laboratuvar duvarı. Kenara dikilir; her laboratuvar paneli araştırmayı %2 hızlandırır (en çok %30).", 10,
            new[] { G(iron, 2), G(aluminium, 1) }, basic);
        Lab("Recipe_LabFloorPanel", "lab_floor_panel", "Laboratuvar Zemin Paneli", "Beyaz, derzli laboratuvar zemini. Izgaraya düz oturur; her laboratuvar paneli araştırmayı %2 hızlandırır.", 11,
            new[] { G(iron, 2), G(aluminium, 1) }, basic);
        Lab("Recipe_LabCeilingPanel", "lab_ceiling_panel", "Laboratuvar Tavan Paneli", "Lambalı tavan plakası: duvarların üstüne oturur ve altını aydınlatır. Araştırmayı %2 hızlandırır.", 12,
            new[] { G(aluminium, 2) }, basic);
        Lab("Recipe_LabWorkbench", "lab_workbench", "Laboratuvar Tezgâhı", "Laboratuvar tezgâhı. Yerleştir; E ile teknoloji rehberini ve araştırma ağacını açar, araştırmayı %15 hızlandırır.", 13,
            new[] { G(iron, 4), G(aluminium, 2), G(silicon, 1), G(labFloor, 1) }, basic);
        Lab("Recipe_LabServer", "lab_server", "BioCore Sunucusu", "Araştırma verilerini işler: araştırmayı %15 + %35 hızlandırır (en çok 2 sunucu). E ile çalışan araştırmayı izle.", 14,
            new[] { G(aluminium, 3), G(silicon, 3), G(copper, 2), G(circuit, 2), G(labWall, 1) }, advanced);
        Lab("Recipe_LabDetector", "lab_detector", "DSU-1 Dedektör Modülü", "Çevresindeki 250 metreyi tarar: hangi madenden kaç tane var, en yakını nerede. E ile tara ve istediğin türü ekranda işaretle.", 15,
            new[] { G(aluminium, 2), G(silicon, 2), G(nickel, 1), G(circuit, 1), G(labCeiling, 1) }, advanced);
        Lab("Recipe_LabSterilizer", "lab_sterilizer", "Sterilizasyon Kabini", "İçine konan yiyecek, su ve oksijen tüplerini 30 saniyede tazeler; bozulmuş olanları bile kurtarır (5 bölme).", 16,
            new[] { G(iron, 4), G(aluminium, 3), G(circuit, 1), G(labWall, 2) }, advanced);
        Lab("Recipe_LabCryoTank", "lab_cryo_tank", "Sıvı Azot Tankı", "-196 °C'de saklar: içine konan hiçbir şey bozulmaz (9 bölme).", 17,
            new[] { G(aluminium, 3), G(nickel, 2), G(ice, 3), G(labFloor, 1) }, advanced);
        if (weatherStation != null)
            R("Recipe_WeatherStation", "weather_station", "Hava İstasyonu", "Gezegenin oksijen, ısı, basınç ve su değerlerini ölçen kule. Yerleştir, E ile ölçümleri oku.", Recipe.Category.Structures, 4,
              new[] { G(iron, 3), G(copper, 2), G(silicon, 1), G(wallPanel, 1) }, basic, weatherStation);
        if (satcom != null)
            R("Recipe_SatcomStation", "satcom_station", "Uydu İstasyonu", "Yörüngedeki uydularla veri bağlantısı kurar. Yerleştirildiği sürece dünyalaştırma teknolojileri araştırılabilir.", Recipe.Category.Structures, 5,
              new[] { G(aluminium, 3), G(copper, 3), G(silicon, 2), G(wallPanel, 1) }, basic, satcom);
        if (planetDrill != null)
            R("Recipe_PlanetaryDrill", "planetary_drill", "Gezegen Sondajı", "Yere kurulan otomatik sondaj. Birkaç dakikada bir rastgele maden çıkarıp deposuna koyar (E ile aç).", Recipe.Category.ToolsAndEquipment, 2,
              new[] { G(titanium, 2), G(iron, 4), G(circuit, 2), G(generator, 1) }, advanced, planetDrill);
        R("Recipe_CoalGenerator", "coal_generator", "Kömür Jeneratörü", "Kömür yakarak üsse elektrik sağlayan küçük jeneratör.", Recipe.Category.Energy, 0,
          new[] { G(coal, 3), G(iron, 3), G(copper, 2) }, basic, generator);
        R("Recipe_SolarPanel", "solar_panel", "Güneş Paneli", "Silikon hücrelerle güneş ışığından temiz enerji üretir.", Recipe.Category.Energy, 1,
          new[] { G(silicon, 3), G(aluminium, 2), G(circuit, 1) }, advanced, solar);
        R("Recipe_BatteryPack", "battery_pack", "Lityum Batarya", "Lityum-nikel hücrelerden yapılmış yüksek kapasiteli enerji deposu.", Recipe.Category.AdvancedTech, 0,
          new[] { G(lithium, 3), G(nickel, 2), G(copper, 1) }, techLab, battery);

        // ---- terraforming ----  (research needs a satellite station; crafting gives the machine item, placing it raises the planet stat)
        TerraformingTech T(string file, string id, string name, string desc, string effect, TerraformingTech.Category cat, PlanetStat stat, float perSec,
                           bool open, bool researched, bool hide, Ingredient[] ing, CraftingStation st, UnlockRequirement[] req, int order = 0)
        {
            var t = Entry<TerraformingTech>("Terraforming/" + file, id, name, desc, order, open, hide, ing, st, req);
            t.category = cat; t.planetEffect = effect; t.effectStat = stat; t.effectPerSecond = perSec; t.startsResearched = researched;
            t.machineItem = I("Item_" + id); // placeable machine from Tools > World > Build Machines and Lab (null = guide content only)
            return t;
        }
        T("Tech_OxygenGenerator", "oxygen_generator", "Atmosferik Oksijen Jeneratörü", "Buzdaki oksijeni ayrıştırıp atmosfere salan makine. Çevresinde yaklaşık 16 metrelik solunabilir bir alan oluşturur.",
          "Gezegenin atmosferindeki oksijen miktarını artırarak yaşanabilir bir ortam oluşturulmasına katkı sağlar.",
          TerraformingTech.Category.Oxygen, PlanetStat.Oxygen, 0.5f, true, true, false, new[] { G(copper, 2), G(silicon, 1), G(circuit, 1) }, basic, none);
        T("Tech_Heater", "heater", "Isıtıcı", "Kömür yakarak çevresini ısıtan basit ısıtıcı.", "Yüzey sıcaklığını yavaş yavaş yükseltir.",
          TerraformingTech.Category.Heat, PlanetStat.Heat, 0.3f, true, false, false, new[] { G(coal, 3), G(iron, 2) }, basic, none);
        T("Tech_GasReleaser", "gas_releaser", "Gaz Salıcı", "Sülfürden üretilen sera gazlarını salarak atmosferi kalınlaştırır.", "Atmosferik basıncı artırır ve ısının hapsolmasını sağlar.",
          TerraformingTech.Category.Pressure, PlanetStat.Pressure, 0.2f, false, false, false, new[] { G(sulfur, 3), G(coal, 2), G(circuit, 1) }, refinery, new[] { Built(refinery) });
        var microbes = T("Tech_MicrobeUnit", "microbe_unit", "Mikrop Yetiştirme Ünitesi", "Dayanıklı mikroorganizmaları toprağa yayar. Yan ürün olarak birkaç dakikada bir besin paketi üretir (E ile al).", "Biyokütleyi artırır ve bitkiler için toprağı hazırlar.",
          TerraformingTech.Category.Biology, PlanetStat.Biomass, 0.1f, false, false, false, new[] { G(sulfur, 1), G(ice, 3), G(food, 1) }, bio, new[] { After(bio) });
        microbes.lockedHint = "Bu teknolojiyi açmak için gezegenin oksijen seviyesini belirli bir değere yükselt.";
        T("Tech_IceMelter", "ice_melter", "Buz Eritici", "Buzu eriterek yüzeyde su birikintileri oluşturur. Birkaç dakikada bir bir su kesesi doldurur (E ile al).", "Gezegendeki su miktarını artırır.",
          TerraformingTech.Category.Water, PlanetStat.Water, 0.4f, false, false, false, new[] { G(ice, 4), G(coal, 2), G(iron, 2) }, advanced, new[] { Built(advanced), Planet(PlanetStat.Heat, 10f) });
        // Vegetation, step by step: a pot near the shuttle first, then spreading grass, then flowers.
        var pot = T("Tech_SeedPot", "seed_pot", "Tohum Saksısı", "Mars toprağı ve suyla doldurulmuş kapalı bir ekim kabı. Çevresine çim yayar ve birkaç dakikada bir çim tohumu üretir (E ile al).",
          "Küçük ölçekte bitki yetiştirerek bitki örtüsüne ilk katkıyı sağlar.",
          TerraformingTech.Category.Vegetation, PlanetStat.Plants, 0.05f, true, false, false, new[] { G(iron, 2), G(ice, 2), G(grassSeed, 1) }, basic, none, 0);
        var spreader = T("Tech_SeedSpreader", "seed_spreader", "Tohum Ekici", "Çim tohumlarını rüzgârla geniş bir alana dağıtır; çevresinde en geniş çim örtüsünü oluşturur.", "Bitki örtüsünün yayılmasını başlatır.",
          TerraformingTech.Category.Vegetation, PlanetStat.Plants, 0.2f, false, false, false, new[] { G(grassSeed, 3), G(water, 2), G(aluminium, 2) }, bio, new[] { After(microbes), After(pot) }, 1);
        var flowers = T("Tech_FlowerField", "flower_field", "Çiçek Tarlası", "Çiçek tohumlarını sulanmış toprağa eken tarla. Çevresine çim ve çiçek yayar, çiçek tohumu üretir (E ile al).", "Bitki örtüsünü çeşitlendirir ve oksijen üretimine katkı sağlar.",
          TerraformingTech.Category.Vegetation, PlanetStat.Plants, 0.4f, false, false, false, new[] { G(flowerSeed, 3), G(water, 3), G(nickel, 1), G(floorPanel, 2) }, bio,
          new[] { After(spreader), Planet(PlanetStat.Plants, 50f) }, 2);
        flowers.lockedHint = "Önce çim ile ilk bitki örtüsünü oluştur.";
        T("Tech_TreeSapling", "tree_sapling", "Ağaç Fidanı", "Mars toprağına uyarlanmış genç ağaç. Sağ tık > Yerleştir ile dikilir; gezegen yeterince sıcak ve sulu olunca (ısı 10, su 10) büyür.",
          "Olgunlaşınca saniyede bitki örtüsü ve oksijen üretir, çevresine çim yayar.",
          TerraformingTech.Category.Vegetation, PlanetStat.Plants, 0.15f, true, true, false, new[] { G(grassSeed, 2), G(water, 2), G(food, 1) }, bio, none, 3);
        // Insects (research tree, Fauna row): larvae from the incubator start the other colonies; each works only while
        // the planet meets its needs (InsectColony) and adds biomass, pollinators also strengthen vegetation machines.
        var larva = I("Item_insect_larva");
        T("Tech_LarvaIncubator", "larva_incubator", "Larva Kuluçkası", "Isıtmalı cam kasada böcek yumurtalarını larvaya çeviren kuluçka. Birkaç dakikada bir larva üretir (E ile al). Larvalar diğer böcek makinelerinin malzemesidir.",
          "Biyokütleyi artırır ve Mars'a ilk hayvan yaşamını getirir.",
          TerraformingTech.Category.Biology, PlanetStat.Biomass, 0.1f, true, true, false, new[] { G(food, 2), G(water, 2), G(aluminium, 2), G(circuit, 1) }, bio, none, 4);
        T("Tech_BeeHive", "bee_hive", "Arı Kovanı", "Mars'a uyarlanmış arı kolonisi. Çiçek ister (bitki 40); çalışırken bal üretir (E ile al) ve tozlaşmayla tüm bitki makinelerini %15 güçlendirir.",
          "Tozlaşmayla bitki örtüsünün büyümesini hızlandırır, biyokütle ekler.",
          TerraformingTech.Category.Vegetation, PlanetStat.Plants, 0.2f, true, true, false, new[] { G(larva, 2), G(iron, 3), G(flowerSeed, 1) }, bio, none, 5);
        T("Tech_ButterflyGarden", "butterfly_garden", "Kelebek Bahçesi", "Fileli çiçek bahçesinde kelebek yetiştirir. Bitki 60 ve oksijen 30 ister; çevresine çiçek yayar, kelebekler yumurtlar (larva üretir). Kelebekler bitki 150'den sonra yabani çiçeklere de uçar.",
          "Tozlaşmayla bitki makinelerini %10 güçlendirir, oksijen ve biyokütle ekler.",
          TerraformingTech.Category.Oxygen, PlanetStat.Oxygen, 0.25f, true, true, false, new[] { G(larva, 3), G(flowerSeed, 2), G(water, 2), G(aluminium, 2) }, bio, none, 6);
        T("Tech_SilkwormFarm", "silkworm_farm", "İpek Böceği Çiftliği", "Dut yapraklı raflarda ipek böceği besleyen çiftlik. Bitki 100 ve ısı 10 ister; birkaç dakikada bir ipek üretir (E ile al).",
          "Biyokütleyi en çok artıran böcek tesisi; ipek ileri araştırmaların malzemesidir.",
          TerraformingTech.Category.Biology, PlanetStat.Biomass, 0.3f, true, true, false, new[] { G(larva, 3), G(grassSeed, 2), G(iron, 3), G(circuit, 1) }, bio, none, 7);
        T("Tech_OrbitalMirror", "orbital_mirror", "Yörünge Aynası", "Güneş ışığını gezegene yansıtan dev ayna dizisi.", "Tüm gezegenin sıcaklığını hızla artırır.",
          TerraformingTech.Category.Advanced, PlanetStat.Heat, 2f, false, false, true, new[] { G(aluminium, 6), G(titanium, 3), G(circuit, 4), G(solar, 2), G(battery, 1) }, techLab,
          new[] { Lvl(5), Planet(PlanetStat.TerraformIndex, 1000f) });

        ScaleMachineOres();

        AssetDatabase.SaveAssets();
        GuideLibrary.Reload();
        Debug.Log("[GuideBuilder] Example guide entries created in " + DataRoot);
    }

    /// <summary>Raw ores needed by machines (terraforming machines and placeable buildings), × the amounts listed above.
    /// 2026-12-19: the user found the machine costs too low once the map (×2.5) and its ores (×3) grew.</summary>
    public const int MachineOreFactor = 3;

    // Only entries (re)written from the code values in this run (Entry), so nothing is ever multiplied twice.
    static readonly List<GuideEntry> written = new List<GuideEntry>();
    static void ScaleMachineOres()
    {
        foreach (var e in written)
        {
            if (e == null) continue;
            bool machine = e is TerraformingTech t ? t.machineItem != null
                         : e is Recipe r && r.outputItem != null && r.outputItem.category == ItemDefinition.Category.Machine;
            if (!machine || e.ingredients == null) continue;
            for (int i = 0; i < e.ingredients.Length; i++)
                if (e.ingredients[i].item != null && e.ingredients[i].item.category == ItemDefinition.Category.Resource)
                    e.ingredients[i].amount *= MachineOreFactor;
            EditorUtility.SetDirty(e);
        }
    }

    static T Entry<T>(string file, string id, string name, string desc, int order, bool open, bool hide,
                      Ingredient[] ingredients, CraftingStation station, UnlockRequirement[] requirements) where T : GuideEntry
    {
        string path = DataRoot + "/" + file + ".asset";
        var e = AssetDatabase.LoadAssetAtPath<T>(path);
        if (e == null) { e = ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(e, path); }
        e.id = id; e.displayName = name; e.description = desc; e.order = order;
        e.startsUnlocked = open; e.hideNameWhenLocked = hide;
        e.ingredients = ingredients.Where(i => i.item != null).ToArray();
        e.station = station; e.requirements = requirements;
        EditorUtility.SetDirty(e);
        written.Add(e);
        return e;
    }

    static void Folder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }
}
