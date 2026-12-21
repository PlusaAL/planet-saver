using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Research screen (R): the research tree on the left (branches as rows, columns from basic to advanced, lines
/// from each node to the ones it opens) and the selected node's page on the right (description, prerequisites,
/// cost with what you own, time, what it unlocks, start / cancel). The current research is shown in a bar on top
/// (with the time left under the running node). The game screen itself shows nothing (testers wanted it where the
/// research is done): the lab workbench and BioCore server pages show the running research too.
/// Pauses the game and takes the controls while open, like the guide. Built in code; the scene object
/// (Tools > Research > Create Research Tree) only holds the sprites.
/// </summary>
public class ResearchUI : MonoBehaviour
{
    [Header("Görseller (rehberle aynı)")]
    public Sprite panelSprite;
    public Sprite frameSprite;
    public Sprite diamondIcon;
    public Sprite lockIcon;
    [Tooltip("İstasyonların simgesi (açtıkları listesinde).")]
    public Sprite stationIcon;
    [Tooltip("Dal simgeleri: İnşa, Enerji, Madencilik, Dünyalaştırma, Biyoloji.")]
    public Sprite[] branchIcons;

    public static bool IsOpen { get; private set; }

    static readonly Color Ember = new Color(0.98f, 0.55f, 0.3f);
    static readonly Color Sand = new Color(0.98f, 0.84f, 0.66f);
    static readonly Color TextMain = new Color(0.95f, 0.93f, 0.9f);
    static readonly Color Muted = new Color(0.78f, 0.74f, 0.7f, 0.85f);
    static readonly Color WindowBack = new Color(0.035f, 0.04f, 0.055f, 0.97f);
    static readonly Color CardBack = new Color(0.06f, 0.065f, 0.085f, 0.95f);
    static readonly Color Good = new Color(0.5f, 0.95f, 0.45f);
    static readonly Color Bad = new Color(1f, 0.42f, 0.35f);
    static readonly Color LockedColor = new Color(0.55f, 0.56f, 0.62f);
    static readonly Color AvailableColor = new Color(1f, 0.78f, 0.3f);
    static readonly Color RunningColor = new Color(0.4f, 0.85f, 1f);

    const float WindowW = 1800f, WindowH = 980f, DetailW = 470f, Pad = 24f;
    const float LabelW = 118f, Tile = 60f, HeaderH = 34f;

    InputAction toggleAction, cancelAction;
    Canvas canvas;
    CanvasGroup root;
    RectTransform tree, lines, nodesLayer, detailContent, actionArea;
    ScrollRect detailScroll;
    TMP_Text currentText, speedText, timeText;
    Image currentFill;
    ResearchNode selected;
    Inventory playerInventory;
    string message;
    Color messageColor;
    bool open;
    float t, savedTimeScale = 1f;
    int columns, rows;
    float colW, rowH;
    readonly Dictionary<ResearchNode, Vector2> centers = new Dictionary<ResearchNode, Vector2>();

    ResearchManager Manager => ResearchManager.Instance;

    void Awake()
    {
        toggleAction = InputSystem.actions.FindAction("Player/Research", false);
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        IsOpen = false;
    }

    void OnEnable()
    {
        toggleAction?.Enable();
        cancelAction?.Enable();
        L10n.LanguageChanged += OnLanguageChanged;
    }

    void OnDisable()
    {
        L10n.LanguageChanged -= OnLanguageChanged;
        if (open) SetOpen(false);
    }

    void Start()
    {
        Build();
        if (Manager != null) Manager.Changed += OnResearchChanged;
        root.alpha = 0f; root.blocksRaycasts = root.interactable = false;
        canvas.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (open) { Time.timeScale = savedTimeScale; GameplayInput.Unblock(this); }
        IsOpen = false;
        if (Manager != null) Manager.Changed -= OnResearchChanged;
    }

    void OnLanguageChanged() { if (canvas != null) { Rebuild(); } }

    void OnResearchChanged() { if (open) Refresh(); }

    void Update()
    {
        bool toggle = toggleAction != null && toggleAction.WasPressedThisFrame() && !GameplayInput.Typing;
        if (toggle && (open || !GameplayInput.Blocked)) SetOpen(!open);
        else if (open && cancelAction != null && cancelAction.WasPressedThisFrame() && MenuKit.CancelFree) { MenuKit.UseCancel(); SetOpen(false); }

        float target = open ? 1f : 0f;
        if (root != null && !Mathf.Approximately(t, target))
        {
            t = Mathf.MoveTowards(t, target, Time.unscaledDeltaTime / 0.22f);
            root.alpha = 1f - (1f - t) * (1f - t);
            if (!open && t <= 0f) canvas.gameObject.SetActive(false);
        }
    }

    // ---- open / close ------------------------------------------------------------------------------------------

    public void SetOpen(bool value)
    {
        if (open == value || canvas == null) return;
        open = value;
        IsOpen = value;
        if (value)
        {
            canvas.gameObject.SetActive(true);
            root.blocksRaycasts = root.interactable = true;
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            if (NetSession.CanPause) Time.timeScale = 0f; // online the world keeps running
            GameplayInput.Block(this);
            if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInteractor>()?.Inventory;
            if (selected == null) selected = DefaultSelection();
            message = null;
            Refresh();
        }
        else
        {
            root.blocksRaycasts = root.interactable = false;
            Time.timeScale = savedTimeScale;
            GameplayInput.Unblock(this);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
    }

    /// <summary>Opens the screen on a node (used by the guide's "open in research tree" button).</summary>
    public void Open(ResearchNode node)
    {
        if (node != null) selected = node;
        message = null;
        if (!open) SetOpen(true); else Refresh();
    }

    ResearchNode DefaultSelection()
    {
        if (Manager != null && Manager.Current != null) return Manager.Current;
        foreach (var n in ResearchManager.Nodes)
            if (Manager != null && Manager.StatusOf(n) == ResearchManager.Status.Available) return n;
        return ResearchManager.Nodes.Count > 0 ? ResearchManager.Nodes[0] : null;
    }

    // ---- build -------------------------------------------------------------------------------------------------

    void Rebuild()
    {
        bool wasOpen = open;
        if (canvas != null) Destroy(canvas.gameObject);
        Build();
        root.alpha = wasOpen ? 1f : 0f;
        root.blocksRaycasts = root.interactable = wasOpen;
        canvas.gameObject.SetActive(wasOpen);
        if (wasOpen) Refresh();
    }

    void Build()
    {
        canvas = MenuKit.NewCanvas("[ResearchScreen]", 31);
        canvas.transform.SetParent(transform, false);
        var rootRt = (RectTransform)canvas.transform;
        root = canvas.gameObject.AddComponent<CanvasGroup>();

        var dim = NewRect("Dim", rootRt); Stretch(dim, 0, 0, 0, 0);
        NewImage(dim, null, new Color(0.01f, 0.012f, 0.02f, 0.78f)).raycastTarget = true;

        var window = NewRect("Window", rootRt);
        window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
        window.sizeDelta = new Vector2(WindowW, WindowH);
        Sliced(window, panelSprite, WindowBack, 1f).raycastTarget = true;
        var frame = NewRect("Frame", window); Stretch(frame, 0, 0, 0, 0);
        Sliced(frame, frameSprite, new Color(Ember.r, Ember.g, Ember.b, 0.55f), 1f);

        // header
        var diamond = NewRect("Diamond", window); Place(diamond, Pad + 4f, -34f, 18f, 18f, top: true);
        NewImage(diamond, diamondIcon, Ember);
        var title = Label(window, L10n.Get("research.title").ToUpper(Culture()), 30f, Sand, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        title.characterSpacing = 5f;
        Place(title.rectTransform, Pad + 34f, -22f, 700f, 44f, top: true);
        var close = NewRect("Close", window);
        close.anchorMin = close.anchorMax = close.pivot = new Vector2(1f, 1f);
        close.sizeDelta = new Vector2(160f, 44f); close.anchoredPosition = new Vector2(-Pad, -20f);
        Button(close, L10n.Get("research.close") + "  [R]", new Color(0.12f, 0.1f, 0.1f, 0.95f), Muted, () => SetOpen(false), 17f);
        speedText = Label(window, "", 16f, Muted, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
        speedText.rectTransform.anchorMin = speedText.rectTransform.anchorMax = speedText.rectTransform.pivot = new Vector2(1f, 1f);
        speedText.rectTransform.sizeDelta = new Vector2(520f, 44f); speedText.rectTransform.anchoredPosition = new Vector2(-Pad - 180f, -20f);
        BuildLegend(window);

        float treeW = WindowW - DetailW - Pad * 3f;

        // current research bar
        var bar = NewRect("Current", window);
        bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0f, 1f);
        bar.sizeDelta = new Vector2(treeW, 62f); bar.anchoredPosition = new Vector2(Pad, -84f);
        Sliced(bar, panelSprite, CardBack, 1.6f);
        var fillBack = NewRect("FillBack", bar); fillBack.anchorMin = new Vector2(0f, 0f); fillBack.anchorMax = new Vector2(1f, 0f);
        fillBack.pivot = new Vector2(0.5f, 0f); fillBack.sizeDelta = new Vector2(-28f, 6f); fillBack.anchoredPosition = new Vector2(0f, 9f);
        NewImage(fillBack, null, new Color(1f, 1f, 1f, 0.08f));
        var fill = NewRect("Fill", fillBack); fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0f, 1f); fill.pivot = new Vector2(0f, 0.5f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        currentFill = NewImage(fill, null, RunningColor);
        currentText = Label(bar, "", 18f, TextMain, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(currentText.rectTransform, 18f, 6f, 260f, 18f);
        timeText = Label(bar, "", 17f, RunningColor, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        Stretch(timeText.rectTransform, 0f, 6f, 18f, 18f); timeText.rectTransform.offsetMin = new Vector2(treeW - 260f, 18f);

        // tree
        tree = NewRect("Tree", window);
        tree.anchorMin = tree.anchorMax = tree.pivot = new Vector2(0f, 1f);
        float treeTop = 84f + 62f + 16f;
        tree.sizeDelta = new Vector2(treeW, WindowH - treeTop - Pad); tree.anchoredPosition = new Vector2(Pad, -treeTop);
        Sliced(tree, panelSprite, new Color(0.045f, 0.05f, 0.065f, 0.9f), 1.6f);
        BuildTreeLayout();

        // detail
        var detail = NewRect("Detail", window);
        detail.anchorMin = detail.anchorMax = detail.pivot = new Vector2(1f, 1f);
        detail.sizeDelta = new Vector2(DetailW, WindowH - 84f - Pad); detail.anchoredPosition = new Vector2(-Pad, -84f);
        Sliced(detail, panelSprite, CardBack, 1.6f);
        var viewport = NewRect("Viewport", detail); Stretch(viewport, 20f, 18f, 14f, 150f);
        viewport.gameObject.AddComponent<RectMask2D>();
        NewImage(viewport, null, new Color(0, 0, 0, 0)).raycastTarget = true;
        detailContent = NewRect("Content", viewport);
        detailContent.anchorMin = new Vector2(0f, 1f); detailContent.anchorMax = new Vector2(1f, 1f); detailContent.pivot = new Vector2(0.5f, 1f);
        detailContent.offsetMin = detailContent.offsetMax = Vector2.zero;
        var v = detailContent.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 8f; v.padding = new RectOffset(0, 8, 0, 12);
        v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        detailContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        detailScroll = detail.gameObject.AddComponent<ScrollRect>();
        detailScroll.viewport = viewport; detailScroll.content = detailContent;
        detailScroll.horizontal = false; detailScroll.movementType = ScrollRect.MovementType.Clamped; detailScroll.scrollSensitivity = 30f;
        actionArea = NewRect("Action", detail);
        actionArea.anchorMin = new Vector2(0f, 0f); actionArea.anchorMax = new Vector2(1f, 0f); actionArea.pivot = new Vector2(0.5f, 0f);
        actionArea.sizeDelta = new Vector2(-40f, 136f); actionArea.anchoredPosition = new Vector2(0f, 16f);

    }

    // Branch rows (label on the left, faint band), stage numbers on top, lines under the node tiles.
    void BuildTreeLayout()
    {
        columns = 1; rows = System.Enum.GetValues(typeof(ResearchBranch)).Length;
        foreach (var n in ResearchManager.Nodes) columns = Mathf.Max(columns, n.tier + 1);
        float w = tree.sizeDelta.x, h = tree.sizeDelta.y;
        colW = (w - LabelW - 16f) / columns; rowH = (h - HeaderH - 14f) / rows;

        for (int c = 0; c < columns; c++)
        {
            var col = NewRect("Stage" + c, tree);
            col.anchorMin = col.anchorMax = col.pivot = new Vector2(0f, 1f);
            col.sizeDelta = new Vector2(colW - 6f, h - 12f); col.anchoredPosition = new Vector2(LabelW + colW * c + 3f, -6f);
            NewImage(col, null, new Color(1f, 1f, 1f, c % 2 == 0 ? 0.012f : 0f));
            var num = Label(col, string.Format(L10n.Get("research.stage"), Roman(c + 1)).ToUpper(Culture()), 11.5f, new Color(Muted.r, Muted.g, Muted.b, 0.6f), FontStyles.Bold, TextAlignmentOptions.Center);
            num.characterSpacing = 3f;
            num.rectTransform.anchorMin = new Vector2(0f, 1f); num.rectTransform.anchorMax = new Vector2(1f, 1f); num.rectTransform.pivot = new Vector2(0.5f, 1f);
            num.rectTransform.sizeDelta = new Vector2(0f, HeaderH - 6f); num.rectTransform.anchoredPosition = new Vector2(0f, -4f);
        }
        for (int r = 0; r < rows; r++)
        {
            float y = -HeaderH - 6f - rowH * r;
            var sep = NewRect("Separator" + r, tree);
            sep.anchorMin = sep.anchorMax = sep.pivot = new Vector2(0f, 1f);
            sep.sizeDelta = new Vector2(w - 20f, 1f); sep.anchoredPosition = new Vector2(10f, y);
            NewImage(sep, null, new Color(1f, 1f, 1f, r == 0 ? 0f : 0.05f));
            var icon = NewRect("Icon", tree); Place(icon, LabelW * 0.5f - 15f, y - rowH * 0.5f + 26f, 30f, 30f, top: true);
            NewImage(icon, branchIcons != null && r < branchIcons.Length ? branchIcons[r] : diamondIcon, new Color(Ember.r, Ember.g, Ember.b, 0.9f));
            var label = Label(tree, L10n.Get("research.branch." + ((ResearchBranch)r).ToString().ToLowerInvariant()).ToUpper(Culture()), 12.5f, Muted, FontStyles.Bold, TextAlignmentOptions.Top);
            label.characterSpacing = 1f; label.textWrappingMode = TextWrappingModes.Normal;
            label.enableAutoSizing = true; label.fontSizeMin = 9.5f; label.fontSizeMax = 12.5f;
            Place(label.rectTransform, 6f, y - rowH * 0.5f - 8f, LabelW - 12f, 36f, top: true);
        }

        lines = NewRect("Lines", tree); Stretch(lines, 0, 0, 0, 0);
        nodesLayer = NewRect("Nodes", tree); Stretch(nodesLayer, 0, 0, 0, 0);
        centers.Clear();
        foreach (var n in ResearchManager.Nodes) // the tile's centre; the name sits under it
            centers[n] = new Vector2(LabelW + colW * (n.tier + 0.5f), -HeaderH - 6f - rowH * ((int)n.branch + 0.5f) + 12f);
    }

    // Colour key in the header.
    void BuildLegend(RectTransform window)
    {
        var legend = NewRect("Legend", window);
        legend.anchorMin = legend.anchorMax = legend.pivot = new Vector2(0.5f, 1f);
        legend.sizeDelta = new Vector2(720f, 30f); legend.anchoredPosition = new Vector2(-60f, -28f);
        var hl = legend.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 18f; hl.childAlignment = TextAnchor.MiddleCenter; hl.childControlWidth = hl.childControlHeight = true;
        hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        void Key(Color c, string key, bool diamond)
        {
            var item = NewRect("Key", legend);
            var h = item.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6f; h.childAlignment = TextAnchor.MiddleLeft; h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var dot = NewRect("Dot", item);
            var le = dot.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = le.minWidth = 11f; le.preferredHeight = le.minHeight = 11f;
            if (diamond) NewImage(dot, diamondIcon, c);
            else { NewImage(dot, null, c); dot.localScale = Vector3.one * 0.85f; }
            var l = Label(item, L10n.Get(key), 13f, Muted, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            l.overflowMode = TextOverflowModes.Overflow;
        }
        Key(Good, "research.status.done", false);
        Key(RunningColor, "research.status.running", false);
        Key(AvailableColor, "research.status.available", false);
        Key(LockedColor, "research.status.locked", false);
        Key(Sand, "research.upgrade", true);
    }

    static string Roman(int n)
    {
        string[] r = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII" };
        return n >= 1 && n <= r.Length ? r[n - 1] : n.ToString();
    }

    // ---- refresh -----------------------------------------------------------------------------------------------

    void Refresh()
    {
        if (canvas == null || Manager == null) return;
        if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInteractor>()?.Inventory;
        float speed = ResearchManager.SpeedMultiplier;
        speedText.text = string.Format(L10n.Get("research.speed"), Mathf.RoundToInt(speed * 100f));

        var cur = Manager.Current;
        currentText.text = cur != null ? string.Format(L10n.Get("research.current"), "<b>" + cur.Name + "</b>") : L10n.Get("research.none");
        currentText.color = cur != null ? TextMain : Muted;
        timeText.text = cur != null ? string.Format(L10n.Get("research.time_left"), FormatTime(Manager.SecondsLeft)) + "   " + Mathf.RoundToInt(Manager.Progress01 * 100f) + "%" : "";
        currentFill.rectTransform.anchorMax = new Vector2(cur != null ? Manager.Progress01 : 0f, 1f);

        BuildLinesAndNodes();
        BuildDetail();
    }

    void BuildLinesAndNodes()
    {
        Clear(lines); Clear(nodesLayer);
        var path = SelectedPath();
        foreach (var n in ResearchManager.Nodes)
        {
            if (n.prerequisites == null) continue;
            foreach (var p in n.prerequisites)
            {
                if (p == null || !centers.ContainsKey(p) || !centers.ContainsKey(n)) continue;
                bool onPath = path.Contains(n) && path.Contains(p);
                bool lit = Manager.IsDone(p);
                Color c = onPath ? Sand : lit ? new Color(Ember.r, Ember.g, Ember.b, 0.8f) : new Color(LockedColor.r, LockedColor.g, LockedColor.b, 0.28f);
                float thick = onPath ? 4f : 2.5f;
                float half = Tile * 0.5f + 4f;
                Vector2 a = centers[p] + new Vector2(half, 0f), b = centers[n] - new Vector2(half, 0f);
                float midX = (a.x + b.x) * 0.5f;
                if (Mathf.Abs(a.y - b.y) < 0.5f) Segment(a, b, c, thick);
                else
                {
                    Segment(a, new Vector2(midX, a.y), c, thick);
                    Segment(new Vector2(midX, a.y), new Vector2(midX, b.y), c, thick);
                    Segment(new Vector2(midX, b.y), b, c, thick);
                }
            }
        }
        foreach (var n in ResearchManager.Nodes) NodeTile(n, path.Contains(n));
    }

    // The selected node and everything it needs, back to the start.
    HashSet<ResearchNode> SelectedPath()
    {
        var set = new HashSet<ResearchNode>();
        var stack = new Stack<ResearchNode>();
        if (selected != null) stack.Push(selected);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n == null || !set.Add(n) || n.prerequisites == null) continue;
            foreach (var p in n.prerequisites) stack.Push(p);
        }
        return set;
    }

    void Segment(Vector2 from, Vector2 to, Color color, float thick)
    {
        var rt = NewRect("Line", lines);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = (from + to) * 0.5f;
        rt.sizeDelta = Mathf.Abs(from.y - to.y) < 0.5f ? new Vector2(Mathf.Abs(to.x - from.x) + thick, thick) : new Vector2(thick, Mathf.Abs(to.y - from.y) + thick);
        NewImage(rt, null, color);
    }

    // A square tile (recipes / stations) or a diamond (upgrades) with the icon, the name under it and a status mark.
    void NodeTile(ResearchNode n, bool onPath)
    {
        var st = Manager.StatusOf(n);
        Color accent = st == ResearchManager.Status.Done ? Good : st == ResearchManager.Status.Running ? RunningColor
                     : st == ResearchManager.Status.Available ? AvailableColor : LockedColor;
        bool isSel = n == selected;
        bool locked = st == ResearchManager.Status.Locked;

        var cell = NewRect(n.Id, nodesLayer);
        cell.anchorMin = cell.anchorMax = new Vector2(0f, 1f); cell.pivot = new Vector2(0.5f, 0.5f);
        cell.sizeDelta = new Vector2(colW - 8f, Tile + 50f); cell.anchoredPosition = centers[n] + new Vector2(0f, -20f);
        var hit = NewImage(cell, null, new Color(0, 0, 0, 0)); hit.raycastTarget = true;
        var b = cell.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        var node = n;
        b.onClick.AddListener(() => { selected = node; message = null; Refresh(); });

        // the tile itself (rotated 45° for upgrades)
        var holder = NewRect("Tile", cell);
        holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 1f);
        holder.pivot = new Vector2(0.5f, 0.5f); // rotate around the middle, not the top edge
        float size = n.IsUpgrade ? Tile * 0.78f : Tile;
        holder.sizeDelta = new Vector2(size, size);
        holder.anchoredPosition = new Vector2(0f, -Tile * 0.5f);
        if (n.IsUpgrade) holder.localRotation = Quaternion.Euler(0f, 0f, 45f);

        if (isSel || st == ResearchManager.Status.Available || st == ResearchManager.Status.Running)
        {
            var glow = NewRect("Glow", holder); Stretch(glow, -7f, -7f, -7f, -7f);
            Sliced(glow, frameSprite, new Color(isSel ? Sand.r : accent.r, isSel ? Sand.g : accent.g, isSel ? Sand.b : accent.b, isSel ? 0.75f : 0.3f), 1.2f);
        }
        Sliced(holder, panelSprite, isSel ? new Color(0.24f, 0.13f, 0.08f, 1f) : st == ResearchManager.Status.Done ? new Color(0.06f, 0.11f, 0.07f, 1f) : new Color(0.06f, 0.065f, 0.085f, 1f), 1.4f);
        var fr = NewRect("Frame", holder); Stretch(fr, 0, 0, 0, 0);
        Sliced(fr, frameSprite, new Color(accent.r, accent.g, accent.b, locked ? 0.4f : 0.95f), 1.6f);

        var icon = NewRect("Icon", cell);
        icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 1f); icon.pivot = new Vector2(0.5f, 0.5f);
        float iconSize = Tile * (n.IsUpgrade ? 0.5f : 0.62f); // must fit inside the diamond
        icon.sizeDelta = new Vector2(iconSize, iconSize); icon.anchoredPosition = new Vector2(0f, -Tile * 0.5f);
        var ii = NewImage(icon, n.DisplayIcon != null ? n.DisplayIcon : diamondIcon, new Color(1f, 1f, 1f, locked ? 0.4f : 1f));
        ii.preserveAspect = true;

        // status mark at the tile's lower right
        if (st == ResearchManager.Status.Locked && lockIcon != null) Badge(cell, lockIcon, LockedColor, n.IsUpgrade);
        else if (st == ResearchManager.Status.Done) Badge(cell, diamondIcon, Good, n.IsUpgrade);

        if (st == ResearchManager.Status.Running)
        {
            var pb = NewRect("Progress", cell); pb.anchorMin = pb.anchorMax = pb.pivot = new Vector2(0.5f, 1f);
            pb.sizeDelta = new Vector2(Tile, 4f); pb.anchoredPosition = new Vector2(0f, n.IsUpgrade ? -Tile * 1.1f - 3f : -Tile - 5f);
            NewImage(pb, null, new Color(1f, 1f, 1f, 0.12f));
            var pf = NewRect("Fill", pb); pf.anchorMin = Vector2.zero; pf.anchorMax = new Vector2(Manager.Progress01, 1f); pf.offsetMin = pf.offsetMax = Vector2.zero;
            NewImage(pf, null, RunningColor);
            var left = Label(pb, FormatTime(Manager.SecondsLeft), 12f, RunningColor, FontStyles.Bold, TextAlignmentOptions.Top);
            left.rectTransform.anchorMin = new Vector2(0f, 0f); left.rectTransform.anchorMax = new Vector2(1f, 0f); left.rectTransform.pivot = new Vector2(0.5f, 1f);
            // inside the bottom of the icon, just above the bar (below it is the node's name)
            left.rectTransform.pivot = new Vector2(0.5f, 0f);
            left.rectTransform.sizeDelta = new Vector2(0f, 16f); left.rectTransform.anchoredPosition = new Vector2(0f, 5f);
            left.outlineWidth = 0.3f; left.outlineColor = new Color32(0, 0, 0, 220);
        }

        var name = Label(cell, n.Name, 12.5f, isSel ? Sand : new Color(TextMain.r, TextMain.g, TextMain.b, locked ? 0.55f : 1f),
                         isSel || onPath ? FontStyles.Bold : FontStyles.Normal, TextAlignmentOptions.Top);
        name.textWrappingMode = TextWrappingModes.Normal;
        name.enableAutoSizing = true; name.fontSizeMin = 10f; name.fontSizeMax = 12.5f;
        name.rectTransform.anchorMin = new Vector2(0f, 0f); name.rectTransform.anchorMax = new Vector2(1f, 0f); name.rectTransform.pivot = new Vector2(0.5f, 0f);
        name.rectTransform.sizeDelta = new Vector2(0f, 38f); name.rectTransform.anchoredPosition = new Vector2(0f, 0f);
    }

    // Lower right corner of a square tile, bottom tip of a diamond.
    void Badge(RectTransform cell, Sprite sprite, Color color, bool diamond)
    {
        var d = NewRect("Badge", cell); d.anchorMin = d.anchorMax = new Vector2(0.5f, 1f); d.pivot = new Vector2(0.5f, 0.5f);
        d.sizeDelta = new Vector2(15f, 15f);
        d.anchoredPosition = diamond ? new Vector2(0f, -Tile * 0.5f - Tile * 0.78f * 0.7071f + 2f) : new Vector2(Tile * 0.5f - 4f, -Tile + 4f);
        var back = NewRect("Back", d); Stretch(back, -3f, -3f, -3f, -3f); NewImage(back, diamondIcon, new Color(0.03f, 0.03f, 0.04f, 1f));
        NewImage(d, sprite, color);
    }

    // ---- detail page -------------------------------------------------------------------------------------------

    void BuildDetail()
    {
        Clear(detailContent); Clear(actionArea);
        var n = selected;
        if (n == null) return;
        var st = Manager.StatusOf(n);

        var header = NewRect("Header", detailContent); Layout(header, 96f);
        var iconBack = NewRect("IconBack", header); Place(iconBack, 0f, -4f, 88f, 88f, top: true);
        Sliced(iconBack, panelSprite, new Color(0.02f, 0.02f, 0.03f, 0.9f), 1.6f);
        var fr = NewRect("Frame", iconBack); Stretch(fr, 0, 0, 0, 0); Sliced(fr, frameSprite, new Color(Ember.r, Ember.g, Ember.b, 0.7f), 1.8f);
        var icon = NewRect("Icon", iconBack); Stretch(icon, 10, 10, 10, 10);
        NewImage(icon, n.DisplayIcon != null ? n.DisplayIcon : diamondIcon, Color.white).preserveAspect = true;
        var name = Label(header, n.Name, 25f, Sand, FontStyles.Bold, TextAlignmentOptions.TopLeft);
        name.textWrappingMode = TextWrappingModes.Normal;
        Stretch(name.rectTransform, 104f, 2f, 0f, 38f);
        string branchText = L10n.Get("research.branch." + n.branch.ToString().ToLowerInvariant()) + (n.IsUpgrade ? "  ·  " + L10n.Get("research.upgrade") : "");
        var branch = Label(header, branchText.ToUpper(Culture()), 12.5f, Ember, FontStyles.Bold, TextAlignmentOptions.BottomLeft);
        branch.characterSpacing = 2.5f;
        Stretch(branch.rectTransform, 104f, 50f, 0f, 22f);
        var (stText, stColor) = StatusText(st);
        var chip = Label(header, stText.ToUpper(Culture()), 12f, stColor, FontStyles.Bold, TextAlignmentOptions.BottomLeft);
        chip.characterSpacing = 2f;
        Stretch(chip.rectTransform, 104f, 74f, 0f, 2f);

        if (!string.IsNullOrEmpty(n.Description)) Paragraph(n.Description, TextMain, 16f);

        Section(L10n.Get("research.prereqs"));
        if (n.prerequisites == null || n.prerequisites.Length == 0) Paragraph(L10n.Get("research.prereqs_none"), Muted, 15f);
        else foreach (var p in n.prerequisites) if (p != null)
                {
                    var target = p;
                    LinkRow(p.DisplayIcon, p.Name, Manager.IsDone(p) ? Good : Bad, () => { selected = target; message = null; Refresh(); });
                }
        if (n.needsUplink) RequirementRow(L10n.Get("research.uplink"), MachineInfo.UplinkOnline);

        Section(L10n.Get("research.cost"));
        if (n.cost == null || n.cost.Length == 0) Paragraph(L10n.Get("research.cost_none"), Muted, 15f);
        else foreach (var ing in n.cost) IngredientRow(ing, st == ResearchManager.Status.Done || st == ResearchManager.Status.Running);

        Section(L10n.Get("research.time"));
        float speed = ResearchManager.SpeedMultiplier;
        string dur = FormatTime(n.seconds);
        Paragraph(speed > 1.001f ? string.Format(L10n.Get("research.duration_fast"), dur, FormatTime(n.seconds / speed)) : dur, RunningColor, 16f);
        Paragraph("<i>" + L10n.Get("research.lab_bonus") + "</i>", Muted, 13.5f);

        if (n.IsUpgrade)
        {
            Section(L10n.Get("research.effect"));
            Paragraph(EffectText(n.effect, n.effectValue), Good, 17f);
            Paragraph(string.Format(L10n.Get("research.effect_total"), EffectText(n.effect, ResearchManager.Bonus(n.effect))), Muted, 14f);
        }
        if (n.unlocks != null && n.unlocks.Length > 0) Section(L10n.Get("research.unlocks"));
        if (n.unlocks != null)
            foreach (var u in n.unlocks)
            {
                if (u == null) continue;
                var entry = u;
                LinkRow(EntryIcon(u), u.Name + "  <color=#B8AFA6><size=80%>" + KindName(u) + "</size></color>", st == ResearchManager.Status.Done ? Good : (Color?)null, () => OpenGuide(entry));
            }

        ActionButton(n, st);
        Canvas.ForceUpdateCanvases();
        detailScroll.verticalNormalizedPosition = 1f;
    }

    void ActionButton(ResearchNode n, ResearchManager.Status st)
    {
        var area = actionArea;
        string label; Color back, text; System.Action click = null; string reason = null;
        if (st == ResearchManager.Status.Done)
        {
            label = L10n.Get("research.done"); back = new Color(0.08f, 0.16f, 0.08f, 0.95f); text = Good;
        }
        else if (st == ResearchManager.Status.Running)
        {
            label = L10n.Get("research.cancel"); back = new Color(0.2f, 0.07f, 0.06f, 0.97f); text = Bad;
            click = () => { Manager.CancelResearch(playerInventory); message = L10n.Get("research.cancelled"); messageColor = Muted; };
        }
        else
        {
            var r = Manager.CanStart(n, playerInventory);
            bool ok = r == ResearchManager.StartResult.Ok;
            label = L10n.Get("research.start"); back = ok ? new Color(0.55f, 0.27f, 0.12f, 0.97f) : new Color(0.08f, 0.085f, 0.1f, 0.95f);
            text = ok ? Sand : LockedColor;
            if (ok) click = () =>
            {
                if (Manager.StartResearch(n, playerInventory) == ResearchManager.StartResult.Ok)
                { message = string.Format(L10n.Get("research.started"), n.Name); messageColor = Good; }
            };
            else reason = L10n.Get(r == ResearchManager.StartResult.Busy ? "research.cant.busy" : r == ResearchManager.StartResult.Locked ? "research.cant.locked"
                                 : r == ResearchManager.StartResult.NoUplink ? "research.cant.uplink" : "research.cant.materials");
        }

        var btn = NewRect("Button", area);
        btn.anchorMin = new Vector2(0f, 1f); btn.anchorMax = new Vector2(1f, 1f); btn.pivot = new Vector2(0.5f, 1f);
        btn.sizeDelta = new Vector2(0f, 60f); btn.anchoredPosition = Vector2.zero;
        Button(btn, label.ToUpper(Culture()), back, text, click, 20f);
        string line = message ?? reason;
        if (!string.IsNullOrEmpty(line))
        {
            var m = Label(area, line, 15f, message != null ? messageColor : Bad, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            m.textWrappingMode = TextWrappingModes.Normal;
            Stretch(m.rectTransform, 2f, 70f, 2f, 0f);
        }
    }

    void OpenGuide(GuideEntry e)
    {
        var guide = FindAnyObjectByType<GuideUI>();
        if (guide == null) return;
        SetOpen(false);
        guide.SetOpen(true);
        guide.Select(e);
    }

    (string, Color) StatusText(ResearchManager.Status st)
    {
        switch (st)
        {
            case ResearchManager.Status.Done: return (L10n.Get("research.status.done"), Good);
            case ResearchManager.Status.Running: return (L10n.Get("research.status.running"), RunningColor);
            case ResearchManager.Status.Available: return (L10n.Get("research.status.available"), AvailableColor);
            default: return (L10n.Get("research.status.locked"), LockedColor);
        }
    }

    // "+1 item per ore", "machines 25% faster", ...
    static string EffectText(ResearchEffect e, float value)
    {
        string amount = e == ResearchEffect.HarvestYield ? Mathf.RoundToInt(value).ToString() : Mathf.RoundToInt(value * 100f).ToString();
        return string.Format(L10n.Get("research.effect." + e.ToString().ToLowerInvariant()), amount);
    }

    Sprite EntryIcon(GuideEntry e)
    {
        if (e is TerraformingTech t && t.machineItem != null && t.machineItem.icon != null) return t.machineItem.icon;
        if (e is CraftingStation) return stationIcon != null ? stationIcon : e.DisplayIcon;
        return e.DisplayIcon;
    }

    static string KindName(GuideEntry e) =>
        L10n.Get(e is CraftingStation ? "research.kind.station" : e is TerraformingTech ? "research.kind.tech" : "research.kind.recipe");

    // ---- detail rows -------------------------------------------------------------------------------------------

    void Section(string title)
    {
        var rt = NewRect("Section", detailContent); Layout(rt, 34f);
        var l = Label(rt, title.ToUpper(Culture()), 13.5f, Ember, FontStyles.Bold, TextAlignmentOptions.BottomLeft);
        l.characterSpacing = 2.5f; Stretch(l.rectTransform, 0f, 0f, 0f, 6f);
        var line = NewRect("Line", rt); line.anchorMin = new Vector2(0f, 0f); line.anchorMax = new Vector2(1f, 0f); line.pivot = new Vector2(0.5f, 0f);
        line.sizeDelta = new Vector2(0f, 1.5f); line.anchoredPosition = Vector2.zero;
        NewImage(line, null, new Color(Ember.r, Ember.g, Ember.b, 0.35f));
    }

    void Paragraph(string text, Color color, float size)
    {
        var l = Label(detailContent, text, size, color, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        l.textWrappingMode = TextWrappingModes.Normal;
        l.gameObject.AddComponent<LayoutElement>();
    }

    void IngredientRow(Ingredient ing, bool paid)
    {
        var row = NewRect("Ingredient", detailContent); Layout(row, 46f);
        Sliced(row, panelSprite, new Color(0.03f, 0.035f, 0.045f, 0.9f), 1.6f);
        var icon = NewRect("Icon", row); Place(icon, 8f, -5f, 36f, 36f, top: true);
        NewImage(icon, ing.item != null ? ing.item.icon : diamondIcon, Color.white).preserveAspect = true;
        int need = Mathf.Max(1, ing.amount);
        var n = Label(row, (ing.item != null ? ing.item.DisplayName : "?") + $"  <color=#F9A050><b>x{need}</b></color>", 15.5f, TextMain, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(n.rectTransform, 54f, 0f, 120f, 0f);
        if (paid) return;
        int have = GuideLibrary.Owned(playerInventory, ing.item);
        var h = Label(row, string.Format(L10n.Get("guide.you_have"), have, need), 13.5f, have >= need ? Good : Bad, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        h.rectTransform.anchorMin = new Vector2(1f, 0f); h.rectTransform.anchorMax = new Vector2(1f, 1f); h.rectTransform.pivot = new Vector2(1f, 0.5f);
        h.rectTransform.sizeDelta = new Vector2(120f, 0f); h.rectTransform.anchoredPosition = new Vector2(-12f, 0f);
    }

    void LinkRow(Sprite iconSprite, string text, Color? mark, System.Action onClick)
    {
        var row = NewRect("Link", detailContent); Layout(row, 46f);
        var bg = Sliced(row, panelSprite, new Color(0.03f, 0.035f, 0.045f, 0.9f), 1.6f);
        if (onClick != null)
        {
            bg.raycastTarget = true;
            var b = row.gameObject.AddComponent<Button>(); b.targetGraphic = bg;
            var c = b.colors; c.highlightedColor = new Color(1.6f, 1.35f, 1.2f, 1f); c.colorMultiplier = 2f; c.fadeDuration = 0.06f; b.colors = c;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => onClick());
        }
        var icon = NewRect("Icon", row); Place(icon, 8f, -5f, 36f, 36f, top: true);
        NewImage(icon, iconSprite != null ? iconSprite : diamondIcon, Color.white).preserveAspect = true;
        var l = Label(row, text, 15.5f, TextMain, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(l.rectTransform, 54f, 0f, 40f, 0f);
        if (mark.HasValue)
        {
            var d = NewRect("Mark", row); d.anchorMin = d.anchorMax = d.pivot = new Vector2(1f, 0.5f);
            d.sizeDelta = new Vector2(12f, 12f); d.anchoredPosition = new Vector2(-16f, 0f);
            NewImage(d, diamondIcon, mark.Value);
        }
        else if (onClick != null)
        {
            var arrow = Label(row, ">", 17f, Ember, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            Stretch(arrow.rectTransform, 0f, 0f, 14f, 0f); arrow.rectTransform.offsetMin = new Vector2(-30f, 0f);
            arrow.rectTransform.anchorMin = new Vector2(1f, 0f);
        }
    }

    void RequirementRow(string text, bool met)
    {
        var row = NewRect("Requirement", detailContent); Layout(row, 30f);
        var d = NewRect("Dot", row); Place(d, 4f, -9f, 12f, 12f, top: true);
        NewImage(d, diamondIcon, met ? Good : Bad);
        var l = Label(row, text, 15f, met ? Good : TextMain, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(l.rectTransform, 24f, 0f, 0f, 0f);
    }

    // ---- small helpers -----------------------------------------------------------------------------------------

    static string FormatTime(float seconds)
    {
        int s = Mathf.CeilToInt(Mathf.Max(0f, seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    static System.Globalization.CultureInfo Culture()
    {
        var loc = L10n.Current;
        try { return loc != null ? loc.Identifier.CultureInfo ?? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.InvariantCulture; }
        catch (System.Exception) { return System.Globalization.CultureInfo.InvariantCulture; }
    }

    void Button(RectTransform rt, string label, Color back, Color textColor, System.Action onClick, float size)
    {
        var bg = Sliced(rt, panelSprite, back, 1.6f);
        bg.raycastTarget = true;
        var fr = NewRect("Frame", rt); Stretch(fr, 0, 0, 0, 0);
        Sliced(fr, frameSprite, new Color(textColor.r, textColor.g, textColor.b, onClick != null ? 0.8f : 0.3f), 1.6f);
        var l = Label(rt, label, size, textColor, FontStyles.Bold, TextAlignmentOptions.Center);
        l.characterSpacing = 3f; Stretch(l.rectTransform, 6f, 0f, 6f, 0f);
        if (onClick == null) return;
        var b = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic = bg;
        var c = b.colors; c.highlightedColor = new Color(1.5f, 1.3f, 1.2f, 1f); c.pressedColor = new Color(1.8f, 1.5f, 1.2f, 1f); c.colorMultiplier = 2f; c.fadeDuration = 0.06f;
        b.colors = c;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener(() => onClick());
    }

    static void Clear(RectTransform rt)
    {
        if (rt == null) return;
        for (int i = rt.childCount - 1; i >= 0; i--) Destroy(rt.GetChild(i).gameObject);
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    static Image NewImage(RectTransform rt, Sprite sprite, Color color)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite; img.color = color; img.raycastTarget = false;
        return img;
    }

    static Image Sliced(RectTransform rt, Sprite sprite, Color color, float ppu)
    {
        var img = NewImage(rt, sprite, color);
        if (sprite != null) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = ppu; }
        return img;
    }

    static TextMeshProUGUI Label(Transform parent, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style; t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.raycastTarget = false; t.richText = true;
        t.overflowMode = TextOverflowModes.Truncate;
        return t;
    }

    static void Stretch(RectTransform rt, float left, float top, float right, float bottom)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
    }

    static void Place(RectTransform rt, float x, float y, float w, float h, bool top)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, top ? 1f : 0f);
        rt.sizeDelta = new Vector2(w, h); rt.anchoredPosition = new Vector2(x, y);
    }

    static void Layout(RectTransform rt, float height)
    {
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = height;
    }
}
