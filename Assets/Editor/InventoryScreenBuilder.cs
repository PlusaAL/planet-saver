using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static GameHudBuilder;

/// <summary>
/// Builds the inventory screen in the open game scene: the player's 3×3 grid on the left, the character on the right,
/// a glowing divider between them. Also adds <see cref="Inventory"/> to the player, the "CharacterPreview"
/// layer and an EventSystem (for mouse hover).
/// Menu: Tools > HUD > Rebuild Inventory Screen (replaces the "InventoryScreen" object).
/// </summary>
public static class InventoryScreenBuilder
{
    const string ScreenName = "InventoryScreen";
    const string PreviewLayer = "CharacterPreview";

    static readonly Color PanelBack = new Color(0.03f, 0.035f, 0.05f, 0.94f);
    static readonly Color Sand = new Color(0.98f, 0.84f, 0.66f, 1f);

    const float SlotSize = 74f, SlotGap = 8f;      // default (chest row uses its own size)
    const float PlayerSlotSize = 88f, PlayerSlotGap = 10f;  // the player's 5×5 grid
    const float LeftWidth = 560f, RightWidth = 540f, PanelHeight = 640f, Gap = 60f;

    [MenuItem("Tools/HUD/Rebuild Inventory Screen")]
    public static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var mover = Object.FindAnyObjectByType<AstronautController>();
        if (mover == null)
        {
            EditorUtility.DisplayDialog("Inventory", "Bu sahnede oyuncu (AstronautController) bulunamadı. Önce oyun sahnesini açın.", "Tamam");
            return;
        }
        var inventory = mover.GetComponent<Inventory>();
        if (inventory == null) inventory = Undo.AddComponent<Inventory>(mover.gameObject);
        // The player's slot count follows the grid size (Inventory.Columns × Inventory.Rows).
        Undo.RecordObject(inventory, "Inventory size");
        inventory.size = Inventory.Size;
        var invSo = new SerializedObject(inventory);
        invSo.FindProperty("slots").arraySize = Inventory.Size;
        invSo.ApplyModifiedProperties();

        EnsureLayer(PreviewLayer);
        LocalizationSetup.Run();
        MakeSprites();
        EnsureEventSystem();
        var vignette = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/MainMenu/Vignette.png");
        var softGlow = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/MainMenu/SoftGlow.png");
        var fadeLineV = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/MainMenu/FadeLineV.png");

        var old = GameObject.Find(ScreenName);
        if (old != null) Object.DestroyImmediate(old);

        var canvasGo = new GameObject(ScreenName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        canvasGo.layer = LayerMask.NameToLayer("UI");
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var rootGroup = canvasGo.GetComponent<CanvasGroup>();
        rootGroup.alpha = 0f; rootGroup.blocksRaycasts = false; rootGroup.interactable = false;
        var root = (RectTransform)canvasGo.transform;

        // ---- dim background ----
        var overlay = Rect("Overlay", root); Stretch(overlay, 0f, 0f);
        var overlayGroup = overlay.gameObject.AddComponent<CanvasGroup>();
        overlayGroup.blocksRaycasts = true;
        Img(overlay, new Color(0.012f, 0.012f, 0.02f, 0.8f), null, true); // also blocks clicks into the world
        var vig = Rect("Vignette", overlay); Stretch(vig, 0f, 0f);
        Img(vig, new Color(0f, 0f, 0f, 0.7f), vignette, false);

        var window = Rect("Window", root);
        window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
        window.sizeDelta = new Vector2(LeftWidth + Gap + RightWidth, PanelHeight);

        // ---- left: inventory grid ----
        var left = Panel(window, "InventoryPanel", -(Gap + RightWidth) * 0.5f, LeftWidth, out var leftGroup);
        Header(left, "inventory.title", out var leftTitle);
        var capacity = Text(Rect("Capacity", left), "0 / " + Inventory.Size, 18f, TextMuted, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        var capRt = capacity.rectTransform;
        capRt.anchorMin = capRt.anchorMax = capRt.pivot = new Vector2(1f, 1f);
        capRt.sizeDelta = new Vector2(120f, 30f); capRt.anchoredPosition = new Vector2(-36f, -30f);

        float gridSize = Inventory.Columns * PlayerSlotSize + (Inventory.Columns - 1) * PlayerSlotGap;
        var grid = Rect("Grid", left);
        grid.anchorMin = grid.anchorMax = grid.pivot = new Vector2(0.5f, 1f);
        grid.sizeDelta = new Vector2(gridSize, gridSize);
        grid.anchoredPosition = new Vector2(0f, -80f - (PanelHeight - 80f - 60f - gridSize) * 0.5f); // centred between header and footer
        var slots = new InventorySlotUI[Inventory.Size];
        for (int r = 0; r < Inventory.Rows; r++)
            for (int c = 0; c < Inventory.Columns; c++)
                slots[r * Inventory.Columns + c] = Slot(grid, r, c, softGlow, PlayerSlotSize, PlayerSlotGap);

        KeyHint(left, "I", "inventory.close");
        var depositAll = ActionButton(left, "DepositAll", "chest.deposit_all", new Vector2(0f, 0f), new Vector2(36f, 14f), new Vector2(230f, 44f));

        // ---- divider ----
        var divider = Rect("Divider", window);
        divider.anchorMin = divider.anchorMax = divider.pivot = new Vector2(0.5f, 0.5f);
        divider.anchoredPosition = new Vector2((LeftWidth - RightWidth) * 0.5f, 0f);
        divider.sizeDelta = new Vector2(2f, PanelHeight - 40f);
        Img(divider, new Color(Ember.r, Ember.g, Ember.b, 0.85f), fadeLineV, false);
        var dGlow = Rect("Glow", divider);
        dGlow.anchorMin = dGlow.anchorMax = dGlow.pivot = new Vector2(0.5f, 0.5f);
        dGlow.sizeDelta = new Vector2(46f, 46f);
        Img(dGlow, new Color(Ember.r, Ember.g, Ember.b, 0.5f), softGlow, false);
        var diamond = Rect("Diamond", divider);
        diamond.anchorMin = diamond.anchorMax = diamond.pivot = new Vector2(0.5f, 0.5f);
        diamond.sizeDelta = new Vector2(11f, 11f); diamond.localEulerAngles = new Vector3(0f, 0f, 45f);
        Img(diamond, Ember, null, false);

        // ---- right: character ----
        var right = Panel(window, "CharacterPanel", (Gap + LeftWidth) * 0.5f, RightWidth, out var rightGroup);
        Header(right, "inventory.character", out _);

        var stage = Rect("Stage", right);
        stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(0.5f, 0.5f);
        stage.sizeDelta = new Vector2(400f, 480f);
        stage.anchoredPosition = new Vector2(0f, -22f);
        var backGlow = Rect("BackGlow", stage);
        backGlow.anchorMin = backGlow.anchorMax = backGlow.pivot = new Vector2(0.5f, 0.55f);
        backGlow.sizeDelta = new Vector2(520f, 560f);
        Img(backGlow, new Color(Ember.r, Ember.g, Ember.b, 0.16f), softGlow, false);
        var ring = Rect("FloorRing", stage);
        ring.anchorMin = ring.anchorMax = ring.pivot = new Vector2(0.5f, 0f);
        ring.sizeDelta = new Vector2(250f, 58f); ring.anchoredPosition = new Vector2(0f, 18f);
        Img(ring, new Color(Ember.r, Ember.g, Ember.b, 0.55f), floorRing, false);
        for (int i = 0; i < 4; i++) StageCorner(stage, i);

        var previewRt = Rect("Preview", stage); Stretch(previewRt, 0f, 0f);
        var raw = previewRt.gameObject.AddComponent<RawImage>();
        raw.raycastTarget = true; // drag to rotate
        raw.color = Color.white;
        var preview = previewRt.gameObject.AddComponent<CharacterPreview>();
        preview.target = mover.transform;
        preview.layerName = PreviewLayer;

        var hint = LocalizedText(Rect("RotateHint", right), "inventory.rotate_hint", 15f, TextMuted, FontStyles.Normal, TextAlignmentOptions.Center);
        var hRt = hint.rectTransform;
        hRt.anchorMin = hRt.anchorMax = hRt.pivot = new Vector2(0.5f, 0f);
        hRt.sizeDelta = new Vector2(400f, 26f); hRt.anchoredPosition = new Vector2(0f, 22f);

        // ---- right (container mode): chest (5 slots in a row) and shuttle storage (3×3) ----
        var chestView = ContainerPanel(window, "ChestPanel", "chest.title", "Assets/UI/Items/chest.png", 5, 1, 86f, 10f, softGlow);
        var storageView = ContainerPanel(window, "StoragePanel", "storage.title", null, 4, 4, 78f, 10f, softGlow);

        // ---- drag ghost (follows the mouse while an item is dragged) ----
        var ghost = Rect("DragGhost", root);
        ghost.anchorMin = ghost.anchorMax = new Vector2(0.5f, 0.5f); ghost.pivot = new Vector2(0.5f, 0.5f);
        ghost.sizeDelta = new Vector2(64f, 64f);
        var ghostGroup = ghost.gameObject.AddComponent<CanvasGroup>();
        ghostGroup.blocksRaycasts = false; ghostGroup.interactable = false;
        var ghostIcon = Img(ghost, Color.white, null, false);
        ghostIcon.preserveAspect = true;
        var ghostCount = Text(Rect("Count", ghost), "", 17f, TextMain, FontStyles.Bold, TextAlignmentOptions.BottomRight);
        Stretch(ghostCount.rectTransform, -6f, -4f);

        var tooltip = BuildTooltip(root);
        var menu = BuildItemMenu(root);
        var toast = Rect("Toast", root);
        toast.anchorMin = toast.anchorMax = toast.pivot = new Vector2(0.5f, 0.5f);
        toast.sizeDelta = new Vector2(700f, 50f); toast.anchoredPosition = new Vector2(0f, 360f);
        var toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
        toastGroup.alpha = 0f; toastGroup.blocksRaycasts = false; toastGroup.interactable = false;
        var toastBack = Rect("Back", toast);
        toastBack.anchorMin = toastBack.anchorMax = toastBack.pivot = new Vector2(0.5f, 0.5f);
        toastBack.sizeDelta = new Vector2(460f, 44f);
        Sliced(toastBack, chamfer, new Color(0.03f, 0.03f, 0.05f, 0.92f), 1.6f);
        var toastText = Text(Rect("Text", toast), "", 21f, TextMain, FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(toastText.rectTransform, 0f, 0f);

        // ---- controller ----
        var ui = canvasGo.AddComponent<InventoryUI>();
        ui.inventory = inventory;
        ui.root = rootGroup;
        ui.overlay = overlayGroup;
        ui.leftPanel = left; ui.rightPanel = right;
        ui.leftGroup = leftGroup; ui.rightGroup = rightGroup;
        ui.divider = divider;
        ui.slots = slots;
        ui.preview = preview;
        ui.capacityText = capacity;
        ui.itemNameText = null; // item info is in the hover bubble now
        ui.leftTitle = leftTitle;
        ui.depositAllButton = depositAll;
        ui.containerViews = new[] { chestView, storageView };
        ui.dragGhost = ghost; ui.dragIcon = ghostIcon; ui.dragCount = ghostCount;
        ui.tooltip = tooltip; ui.itemMenu = menu; ui.toastGroup = toastGroup; ui.toastText = toastText;
        ui.vitals = mover.GetComponent<PlayerVitals>();

        Undo.RegisterCreatedObjectUndo(canvasGo, "Rebuild Inventory Screen");
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[InventoryScreenBuilder] Inventory screen built in " + scene.path);
    }

    // A right-hand panel for a container: title, a grid of slots, a faint picture of the container and "Take All".
    static InventoryUI.ContainerView ContainerPanel(RectTransform window, string name, string titleKey, string artPath,
        int columns, int rows, float slotSize, float gap, Sprite softGlow)
    {
        var panel = Panel(window, name, (Gap + LeftWidth) * 0.5f, RightWidth, out var group);
        Header(panel, titleKey, out _);

        float gridW = columns * slotSize + (columns - 1) * gap, gridH = rows * slotSize + (rows - 1) * gap;
        var glow = Rect("Glow", panel);
        glow.anchorMin = glow.anchorMax = glow.pivot = new Vector2(0.5f, 0.5f);
        glow.sizeDelta = new Vector2(520f, 420f); glow.anchoredPosition = new Vector2(0f, rows > 1 ? -10f : -60f);
        Img(glow, new Color(Ember.r, Ember.g, Ember.b, 0.12f), softGlow, false);
        var artSprite = artPath != null ? AssetDatabase.LoadAssetAtPath<Sprite>(artPath) : null;
        if (artSprite != null)
        {
            var art = Rect("Art", panel);
            art.anchorMin = art.anchorMax = art.pivot = new Vector2(0.5f, 0.5f);
            art.sizeDelta = new Vector2(300f, 300f); art.anchoredPosition = new Vector2(0f, -70f);
            Img(art, new Color(1f, 1f, 1f, 0.16f), artSprite, false).preserveAspect = true;
        }

        var grid = Rect("Slots", panel);
        grid.anchorMin = grid.anchorMax = grid.pivot = new Vector2(0.5f, 1f);
        grid.sizeDelta = new Vector2(gridW, gridH);
        grid.anchoredPosition = new Vector2(0f, rows > 1 ? -120f : -100f);
        var slots = new InventorySlotUI[columns * rows];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
                slots[r * columns + c] = Slot(grid, r, c, softGlow, slotSize, gap);

        var takeAll = Rect("TakeAll", panel);
        takeAll.anchorMin = takeAll.anchorMax = takeAll.pivot = new Vector2(0.5f, 0f);
        takeAll.sizeDelta = new Vector2(240f, 50f); takeAll.anchoredPosition = new Vector2(0f, 30f);
        var takeBg = Sliced(takeAll, chamfer, new Color(Ember.r, Ember.g, Ember.b, 0.85f), 1.6f);
        takeBg.raycastTarget = true;
        var takeBtn = takeAll.gameObject.AddComponent<Button>();
        takeBtn.targetGraphic = takeBg;
        var colors = takeBtn.colors;
        colors.highlightedColor = new Color(1.2f, 1.15f, 1.1f, 1f); colors.colorMultiplier = 1.4f;
        takeBtn.colors = colors;
        var label = LocalizedText(Rect("Label", takeAll), "chest.take_all", 20f, new Color(0.1f, 0.05f, 0.03f), FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(label.rectTransform, 0f, 0f);

        group.alpha = 0f; group.blocksRaycasts = false;
        return new InventoryUI.ContainerView { panel = panel, group = group, slots = slots, takeAllButton = takeBtn };
    }

    // A small ember button like "Take All" (used for "Drop All" under the player's grid).
    static Button ActionButton(RectTransform panel, string name, string labelKey, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = Rect(name, panel);
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.sizeDelta = size; rt.anchoredPosition = pos;
        var bg = Sliced(rt, chamfer, new Color(Ember.r, Ember.g, Ember.b, 0.85f), 1.6f);
        bg.raycastTarget = true;
        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        var colors = btn.colors;
        colors.highlightedColor = new Color(1.2f, 1.15f, 1.1f, 1f); colors.colorMultiplier = 1.4f;
        btn.colors = colors;
        var label = LocalizedText(Rect("Label", rt), labelKey, 18f, new Color(0.1f, 0.05f, 0.03f), FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(label.rectTransform, 0f, 0f);
        return btn;
    }

    // Info bubble: name, category, description, expiry (text + bar), spoiled warning, right-click hint.
    static ItemTooltip BuildTooltip(RectTransform root)
    {
        var area = Rect("TooltipLayer", root); Stretch(area, 0f, 0f);
        var panel = Rect("Tooltip", area);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = new Vector2(310f, 100f);
        var group = panel.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false; group.interactable = false; group.alpha = 0f;
        var back = Rect("Back", panel); Stretch(back, 0f, 0f);
        back.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Sliced(back, chamfer, new Color(0.03f, 0.035f, 0.05f, 0.96f), 1.2f);
        var frame = Rect("Frame", panel); Stretch(frame, 0f, 0f);
        frame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Sliced(frame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.85f), 1.2f);

        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 14, 14); layout.spacing = 6f;
        layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TextMeshProUGUI Line(string name, float size, Color color, FontStyles style)
        {
            var t = Text(Rect(name, panel), "", size, color, style, TextAlignmentOptions.TopLeft);
            t.textWrappingMode = TextWrappingModes.Normal;
            t.richText = true;
            return t;
        }
        var title = Line("Title", 20f, Sand, FontStyles.Bold);
        var category = Line("Category", 13f, new Color(Ember.r, Ember.g, Ember.b, 0.95f), FontStyles.Bold | FontStyles.UpperCase);
        category.characterSpacing = 3f;
        var desc = Line("Description", 15f, TextMain, FontStyles.Normal);

        var row = Rect("Expiry", panel);
        var rowLayout = row.gameObject.AddComponent<VerticalLayoutGroup>();
        rowLayout.spacing = 4f; rowLayout.childControlWidth = true; rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = true; rowLayout.childForceExpandHeight = false;
        var expiry = Text(Rect("Text", row), "", 14f, new Color(0.98f, 0.9f, 0.6f), FontStyles.Bold, TextAlignmentOptions.TopLeft);
        var bar = Rect("Bar", row);
        bar.gameObject.AddComponent<LayoutElement>().preferredHeight = 8f;
        Img(bar, new Color(0f, 0f, 0f, 0.6f), null, false);
        var fill = Rect("Fill", bar);
        fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one; fill.offsetMin = new Vector2(1f, 1f); fill.offsetMax = new Vector2(-1f, -1f);
        var fillImg = Img(fill, new Color(0.45f, 0.95f, 0.4f), null, false);

        var spoiled = Line("Spoiled", 15f, new Color(1f, 0.38f, 0.3f), FontStyles.Bold);
        var hint = Line("Hint", 12.5f, TextMuted, FontStyles.Italic);

        var tt = area.gameObject.AddComponent<ItemTooltip>();
        tt.panel = panel; tt.group = group; tt.title = title; tt.category = category; tt.description = desc;
        tt.expiryRow = row; tt.expiryText = expiry; tt.barFill = fill; tt.barFillGraphic = fillImg;
        tt.spoiledText = spoiled; tt.hintText = hint;
        return tt;
    }

    // Right-click menu with "Use" and "Drop", over a full-screen invisible blocker that closes it.
    static ItemContextMenu BuildItemMenu(RectTransform root)
    {
        var area = Rect("ItemMenuLayer", root); Stretch(area, 0f, 0f);
        var blocker = Img(area, new Color(0f, 0f, 0f, 0f), null, false);
        var panel = Rect("Menu", area);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = new Vector2(180f, 100f);
        var group = panel.gameObject.AddComponent<CanvasGroup>();
        var back = Rect("Back", panel); Stretch(back, 0f, 0f);
        back.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Sliced(back, chamfer, new Color(0.03f, 0.035f, 0.05f, 0.97f), 1.6f).raycastTarget = true;
        var frame = Rect("Frame", panel); Stretch(frame, 0f, 0f);
        frame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Sliced(frame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.9f), 1.6f);
        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(6, 6, 6, 6); layout.spacing = 4f;
        layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Button Entry(string name, string key, out TextMeshProUGUI label)
        {
            var rt = Rect(name, panel);
            rt.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
            var bg = Sliced(rt, chamfer, new Color(0.12f, 0.1f, 0.1f, 0.9f), 2f);
            bg.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            var c = b.colors;
            c.normalColor = Color.white; c.highlightedColor = new Color(2.2f, 1.4f, 0.9f, 1f); c.pressedColor = new Color(1.6f, 1f, 0.7f, 1f);
            c.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f); c.colorMultiplier = 1.6f; c.fadeDuration = 0.06f;
            b.colors = c;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            label = LocalizedText(Rect("Label", rt), key, 17f, TextMain, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            Stretch(label.rectTransform, 16f, 0f);
            return b;
        }
        var use = Entry("Use", "menu.use", out var useLabel);
        var drop = Entry("Drop", "menu.drop", out _);

        var menu = area.gameObject.AddComponent<ItemContextMenu>();
        menu.panel = panel; menu.group = group; menu.blocker = blocker;
        menu.useButton = use; menu.useLabel = useLabel; menu.dropButton = drop;
        return menu;
    }

    static RectTransform Panel(RectTransform window, string name, float x, float width, out CanvasGroup group)
    {
        var p = Rect(name, window);
        p.anchorMin = p.anchorMax = p.pivot = new Vector2(0.5f, 0.5f);
        p.sizeDelta = new Vector2(width, PanelHeight);
        p.anchoredPosition = new Vector2(x, 0f);
        group = p.gameObject.AddComponent<CanvasGroup>();
        var back = Rect("Back", p); Stretch(back, 0f, 0f);
        Sliced(back, chamfer, PanelBack, 0.9f).raycastTarget = true; // inside the window: a drag ending here is not a drop
        var frame = Rect("Frame", p); Stretch(frame, 0f, 0f);
        Sliced(frame, chamferFrameThin, new Color(Ember.r, Ember.g, Ember.b, 0.75f), 0.9f);
        return p;
    }

    static void Header(RectTransform panel, string key, out TextMeshProUGUI title)
    {
        var bullet = Rect("Bullet", panel);
        bullet.anchorMin = bullet.anchorMax = new Vector2(0f, 1f); bullet.pivot = new Vector2(0.5f, 0.5f);
        bullet.sizeDelta = new Vector2(9f, 9f); bullet.anchoredPosition = new Vector2(42f, -45f);
        bullet.localEulerAngles = new Vector3(0f, 0f, 45f);
        Img(bullet, Ember, null, false);

        title = LocalizedText(Rect("Title", panel), key, 26f, Sand, FontStyles.Bold | FontStyles.UpperCase, TextAlignmentOptions.MidlineLeft);
        title.characterSpacing = 8f;
        var tRt = title.rectTransform;
        tRt.anchorMin = tRt.anchorMax = tRt.pivot = new Vector2(0f, 1f);
        tRt.sizeDelta = new Vector2(360f, 40f); tRt.anchoredPosition = new Vector2(58f, -25f);

        var line = Rect("HeaderLine", panel);
        line.anchorMin = new Vector2(0f, 1f); line.anchorMax = new Vector2(1f, 1f); line.pivot = new Vector2(0.5f, 1f);
        line.offsetMin = new Vector2(30f, -74f); line.offsetMax = new Vector2(-30f, -72f);
        Img(line, new Color(Ember.r, Ember.g, Ember.b, 0.6f), fadeLine, false);
    }

    static InventorySlotUI Slot(RectTransform grid, int row, int col, Sprite softGlow, float SlotSize = SlotSize, float SlotGap = SlotGap)
    {
        var slot = Rect($"Slot_{row}_{col}", grid);
        slot.anchorMin = slot.anchorMax = new Vector2(0f, 1f); slot.pivot = new Vector2(0.5f, 0.5f);
        slot.sizeDelta = new Vector2(SlotSize, SlotSize);
        slot.anchoredPosition = new Vector2(col * (SlotSize + SlotGap) + SlotSize * 0.5f, -(row * (SlotSize + SlotGap) + SlotSize * 0.5f));
        slot.gameObject.AddComponent<CanvasGroup>();

        var content = Rect("Content", slot); Stretch(content, 0f, 0f);
        var glowRt = Rect("Glow", content); Stretch(glowRt, -16f, -16f);
        var glowImg = Img(glowRt, new Color(1f, 0.55f, 0.3f, 0f), softGlow, false);
        var back = Rect("Back", content); Stretch(back, 0f, 0f);
        var backImg = Sliced(back, chamfer, new Color(0.09f, 0.08f, 0.09f, 0.85f), 1.6f);
        backImg.raycastTarget = true; // receives the mouse
        var frame = Rect("Frame", content); Stretch(frame, 0f, 0f);
        var frameImg = Sliced(frame, chamferFrame, new Color(0.95f, 0.62f, 0.4f, 0.35f), 1.6f);

        var icon = Rect("Icon", content);
        icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(0.5f, 0.5f);
        icon.sizeDelta = new Vector2(SlotSize - 22f, SlotSize - 22f);
        var iconImg = Img(icon, Color.white, null, false);
        iconImg.preserveAspect = true; iconImg.enabled = false;

        var count = Text(Rect("Count", content), "", 16f, TextMain, FontStyles.Bold, TextAlignmentOptions.BottomRight);
        var cRt = count.rectTransform; Stretch(cRt, 7f, 5f);
        cRt.offsetMin = new Vector2(7f, 11f); // above the freshness bar
        count.enabled = false;

        // freshness bar along the bottom (only for items that spoil)
        var bar = Rect("Freshness", content);
        bar.anchorMin = new Vector2(0f, 0f); bar.anchorMax = new Vector2(1f, 0f); bar.pivot = new Vector2(0.5f, 0f);
        bar.offsetMin = new Vector2(9f, 5f); bar.offsetMax = new Vector2(-9f, 10f);
        Img(bar, new Color(0f, 0f, 0f, 0.6f), null, false);
        var fill = Rect("Fill", bar);
        fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one; fill.offsetMin = new Vector2(1f, 1f); fill.offsetMax = new Vector2(-1f, -1f);
        var fillImg = Img(fill, new Color(0.45f, 0.95f, 0.4f), null, false);
        bar.gameObject.SetActive(false);

        var corners = new RectTransform[4];
        for (int i = 0; i < 4; i++)
        {
            bool isLeft = i % 2 == 0, isTop = i < 2;
            var cr = Rect("Corner" + i, content);
            var a = new Vector2(isLeft ? 0f : 1f, isTop ? 1f : 0f);
            cr.anchorMin = cr.anchorMax = a; cr.pivot = new Vector2(0.5f, 0.5f);
            cr.sizeDelta = new Vector2(12f, 12f);
            cr.anchoredPosition = new Vector2(isLeft ? 4f : -4f, isTop ? -4f : 4f);
            cr.localEulerAngles = new Vector3(0f, 0f, isTop ? (isLeft ? 0f : -90f) : (isLeft ? 90f : 180f));
            Img(cr, new Color(1f, 0.66f, 0.38f, 0.45f), corner, false);
            corners[i] = cr;
        }

        var ui = slot.gameObject.AddComponent<InventorySlotUI>();
        ui.content = content; ui.background = backImg; ui.frame = frameImg; ui.glow = glowImg;
        ui.corners = corners; ui.icon = iconImg; ui.countText = count;
        ui.freshnessBar = bar; ui.freshnessFill = fill; ui.freshnessFillGraphic = fillImg;
        return ui;
    }

    static void StageCorner(RectTransform stage, int i)
    {
        bool isLeft = i % 2 == 0, isTop = i < 2;
        var cr = Rect("Corner" + i, stage);
        cr.anchorMin = cr.anchorMax = new Vector2(isLeft ? 0f : 1f, isTop ? 1f : 0f); cr.pivot = new Vector2(0.5f, 0.5f);
        cr.sizeDelta = new Vector2(26f, 26f);
        cr.anchoredPosition = new Vector2(isLeft ? 13f : -13f, isTop ? -13f : 13f);
        cr.localEulerAngles = new Vector3(0f, 0f, isTop ? (isLeft ? 0f : -90f) : (isLeft ? 90f : 180f));
        Img(cr, new Color(Ember.r, Ember.g, Ember.b, 0.7f), corner, false);
    }

    static void KeyHint(RectTransform panel, string key, string labelKey)
    {
        var holder = Rect("CloseHint", panel);
        holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(1f, 0f);
        holder.sizeDelta = new Vector2(160f, 30f); holder.anchoredPosition = new Vector2(-36f, 20f);

        var label = LocalizedText(Rect("Label", holder), labelKey, 16f, TextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
        var lRt = label.rectTransform;
        lRt.anchorMin = new Vector2(0f, 0f); lRt.anchorMax = new Vector2(1f, 1f); lRt.offsetMin = Vector2.zero; lRt.offsetMax = new Vector2(-36f, 0f);

        var cap = Rect("Key", holder);
        cap.anchorMin = cap.anchorMax = cap.pivot = new Vector2(1f, 0.5f);
        cap.sizeDelta = new Vector2(26f, 26f);
        Sliced(cap, chamferFrameThin, new Color(Sand.r, Sand.g, Sand.b, 0.7f), 2f);
        var k = Text(Rect("Text", cap), key, 15f, Sand, FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(k.rectTransform, 0f, 0f);
    }

    static void EnsureLayer(string name)
    {
        if (LayerMask.NameToLayer(name) >= 0) return;
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            var p = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(p.stringValue))
            {
                p.stringValue = name;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"[InventoryScreenBuilder] Added layer '{name}' at index {i}.");
                return;
            }
        }
        Debug.LogError("[InventoryScreenBuilder] No free layer slot for " + name);
    }

    static void EnsureEventSystem()
    {
        var es = Object.FindAnyObjectByType<EventSystem>();
        if (es == null) es = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
        var module = es.GetComponent<InputSystemUIInputModule>();
        if (module == null) module = es.gameObject.AddComponent<InputSystemUIInputModule>();
        var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        if (asset != null)
        {
            module.actionsAsset = asset;
            module.point = InputActionReference.Create(asset.FindAction("UI/Point"));
            module.leftClick = InputActionReference.Create(asset.FindAction("UI/Click"));
            module.rightClick = InputActionReference.Create(asset.FindAction("UI/RightClick"));
            module.middleClick = InputActionReference.Create(asset.FindAction("UI/MiddleClick"));
            module.scrollWheel = InputActionReference.Create(asset.FindAction("UI/ScrollWheel"));
            module.move = InputActionReference.Create(asset.FindAction("UI/Navigate"));
            module.submit = InputActionReference.Create(asset.FindAction("UI/Submit"));
            module.cancel = InputActionReference.Create(asset.FindAction("UI/Cancel"));
            module.trackedDevicePosition = InputActionReference.Create(asset.FindAction("UI/TrackedDevicePosition"));
            module.trackedDeviceOrientation = InputActionReference.Create(asset.FindAction("UI/TrackedDeviceOrientation"));
        }
        EditorUtility.SetDirty(module);
    }
}
