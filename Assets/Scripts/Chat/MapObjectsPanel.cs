using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The /items panel: lists the objects on the map by category (ores, chests, …) with how many there are.
/// Clicking a row highlights those objects on the screen; clicking again turns it off. Clicking a category
/// header toggles all of its rows. New kinds and resource types appear on their own.
/// While the panel is open the mouse is free (the player can still walk); Esc, × or /items closes it.
/// Highlights stay on after closing.
/// </summary>
public class MapObjectsPanel : MonoBehaviour
{
    public CanvasGroup group;
    public RectTransform list;
    public Button closeButton;
    public WorldHighlighter highlighter;

    [Header("Görünüm")]
    public Sprite rowSprite;
    public Sprite markerSprite;
    public float rowHeight = 32f;
    public float headerHeight = 28f;
    public Color rowColor = new Color(0.07f, 0.075f, 0.09f, 0.85f);
    public Color headerColor = new Color(0.98f, 0.55f, 0.3f, 1f);
    public Color textColor = new Color(0.97f, 0.93f, 0.88f, 1f);
    public Color mutedColor = new Color(0.97f, 0.93f, 0.88f, 0.6f);

    public bool IsOpen { get; private set; }

    class Row
    {
        public RectTransform rt;
        public Image back, dot;
        public TMP_Text label, count;
        public string id;          // resource id (null for a category header)
        public ResourceNode.Kind kind;
    }

    readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
    InputAction cancelAction;
    bool dirty = true;
    float nextRefresh;

    void Awake()
    {
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        group.alpha = 0f; group.blocksRaycasts = group.interactable = false;
        ResourceNode.Changed += MarkDirty;
        if (highlighter != null) highlighter.Changed += MarkDirty;
    }

    void OnDestroy()
    {
        ResourceNode.Changed -= MarkDirty;
        if (highlighter != null) highlighter.Changed -= MarkDirty;
        if (IsOpen) GameplayInput.UnblockLook(this);
    }

    void OnEnable() => cancelAction?.Enable();

    void MarkDirty() => dirty = true;

    public void Toggle() { if (IsOpen) Close(); else Open(); }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        GameplayInput.BlockLook(this);
        group.blocksRaycasts = group.interactable = true;
        dirty = true;
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        GameplayInput.UnblockLook(this);
        group.blocksRaycasts = group.interactable = false;
    }

    void Update()
    {
        group.alpha = Mathf.MoveTowards(group.alpha, IsOpen ? 1f : 0f, Time.unscaledDeltaTime * 7f);
        if (IsOpen && cancelAction != null && cancelAction.WasPressedThisFrame() && !GameplayInput.Typing && !InventoryUI.IsOpen && !GuideUI.IsOpen) Close();
        // Respawns change hundreds of objects at once: refresh at most a few times a second.
        if (IsOpen && dirty && Time.unscaledTime >= nextRefresh) Refresh();
    }

    void Refresh()
    {
        dirty = false;
        nextRefresh = Time.unscaledTime + 0.25f;

        var groups = ResourceNode.All.Where(n => n != null)
            .GroupBy(n => n.kind).OrderBy(g => (int)g.Key);
        var seen = new HashSet<string>();
        int index = 0;
        foreach (var kindGroup in groups)
        {
            string headerKey = "#" + kindGroup.Key;
            var header = GetRow(headerKey, null, kindGroup.Key);
            header.label.text = ResourceCatalog.CategoryName(kindGroup.Key).ToUpper(Culture());
            header.count.text = kindGroup.Count().ToString();
            bool anyOn = false;
            header.rt.SetSiblingIndex(index++);
            seen.Add(headerKey);

            foreach (var idGroup in kindGroup.GroupBy(n => n.resourceId).OrderBy(g => ResourceCatalog.ResourceName(g.Key)))
            {
                var row = GetRow("id:" + idGroup.Key, idGroup.Key, kindGroup.Key);
                row.label.text = ResourceCatalog.ResourceName(idGroup.Key);
                row.count.text = idGroup.Count().ToString();
                bool on = highlighter != null && highlighter.IsActive(idGroup.Key);
                anyOn |= on;
                Style(row, on);
                row.rt.SetSiblingIndex(index++);
                seen.Add("id:" + idGroup.Key);
            }
            header.dot.color = anyOn ? headerColor : new Color(headerColor.r, headerColor.g, headerColor.b, 0.35f);
        }
        foreach (var key in rows.Keys.ToList())
            if (!seen.Contains(key)) { Destroy(rows[key].rt.gameObject); rows.Remove(key); }
    }

    // Upper case in the current language (Turkish "ı/i" → "I/İ").
    static System.Globalization.CultureInfo Culture()
    {
        try { var loc = L10n.Current; if (loc != null) return loc.Identifier.CultureInfo ?? System.Globalization.CultureInfo.InvariantCulture; }
        catch (System.Exception) { }
        return System.Globalization.CultureInfo.InvariantCulture;
    }

    void Style(Row row, bool on)
    {
        Color c = ResourceCatalog.ColorFor(row.id);
        row.back.color = on ? Color.Lerp(rowColor, c, 0.32f) : rowColor;
        row.dot.color = on ? c : new Color(c.r, c.g, c.b, 0.45f);
        row.dot.rectTransform.localScale = Vector3.one * (on ? 1.25f : 1f);
        row.label.color = on ? Color.white : textColor;
        row.label.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
        row.count.color = on ? Color.white : mutedColor;
    }

    Row GetRow(string key, string id, ResourceNode.Kind kind)
    {
        if (rows.TryGetValue(key, out var existing)) return existing;
        bool header = id == null;

        var go = new GameObject(header ? "Category_" + kind : "Row_" + id, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(list, false);
        var le = go.AddComponent<LayoutElement>();
        le.preferredHeight = le.minHeight = header ? headerHeight : rowHeight;

        var back = go.AddComponent<Image>();
        back.sprite = rowSprite; back.type = Image.Type.Sliced; back.pixelsPerUnitMultiplier = 2f;
        back.color = header ? new Color(0f, 0f, 0f, 0f) : rowColor;
        var button = go.AddComponent<Button>();
        button.targetGraphic = back;
        var colors = button.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(1.25f, 1.2f, 1.15f, 1f);
        colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f); colors.selectedColor = Color.white;
        colors.colorMultiplier = 1.5f; colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        var dot = NewImage("Dot", rt, markerSprite);
        dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        dot.rectTransform.sizeDelta = new Vector2(header ? 9f : 12f, header ? 9f : 12f);
        dot.rectTransform.anchoredPosition = new Vector2(header ? 12f : 20f, 0f);

        var label = NewText("Label", rt, header ? 14f : 16f, header ? headerColor : textColor, TextAlignmentOptions.MidlineLeft);
        label.rectTransform.anchorMin = new Vector2(0f, 0f); label.rectTransform.anchorMax = new Vector2(1f, 1f);
        label.rectTransform.offsetMin = new Vector2(header ? 26f : 38f, 0f); label.rectTransform.offsetMax = new Vector2(-60f, 0f);
        if (header) { label.fontStyle = FontStyles.Bold; label.characterSpacing = 4f; }

        var count = NewText("Count", rt, header ? 14f : 16f, header ? headerColor : mutedColor, TextAlignmentOptions.MidlineRight);
        count.rectTransform.anchorMin = new Vector2(1f, 0f); count.rectTransform.anchorMax = new Vector2(1f, 1f); count.rectTransform.pivot = new Vector2(1f, 0.5f);
        count.rectTransform.sizeDelta = new Vector2(60f, 0f); count.rectTransform.anchoredPosition = new Vector2(-12f, 0f);
        count.fontStyle = FontStyles.Bold;

        var row = new Row { rt = rt, back = back, dot = dot, label = label, count = count, id = id, kind = kind };
        rows[key] = row;
        if (header) button.onClick.AddListener(() => ToggleCategory(kind));
        else button.onClick.AddListener(() => { if (highlighter != null) highlighter.Toggle(id); });
        return row;
    }

    void ToggleCategory(ResourceNode.Kind kind)
    {
        if (highlighter == null) return;
        var ids = ResourceNode.All.Where(n => n != null && n.kind == kind).Select(n => n.resourceId).Distinct().ToList();
        bool allOn = ids.All(highlighter.IsActive);
        foreach (var id in ids) highlighter.SetActive(id, !allOn);
    }

    static Image NewImage(string name, Transform parent, Sprite sprite)
    {
        var img = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        img.rectTransform.SetParent(parent, false);
        img.sprite = sprite; img.raycastTarget = false;
        return img;
    }

    static TMP_Text NewText(string name, Transform parent, float size, Color color, TextAlignmentOptions align)
    {
        var t = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        t.rectTransform.SetParent(parent, false);
        t.fontSize = size; t.color = color; t.alignment = align; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate; // LiberationSans has no "…" glyph
        return t;
    }
}
