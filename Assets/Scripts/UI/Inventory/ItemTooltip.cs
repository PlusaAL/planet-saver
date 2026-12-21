using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Info bubble beside the item the mouse is over: name, category, what it is for, and for
/// perishable items how long until it spoils (with a bar). Spoiled items say they can no longer be used.
/// </summary>
public class ItemTooltip : MonoBehaviour
{
    public RectTransform panel;
    public CanvasGroup group;
    public TMP_Text title;
    public TMP_Text category;
    public TMP_Text description;
    public RectTransform expiryRow;
    public TMP_Text expiryText;
    public RectTransform barFill;
    public Graphic barFillGraphic;
    public TMP_Text spoiledText;
    public TMP_Text hintText;
    [Tooltip("Slot ile baloncuk arasındaki boşluk (piksel).")]
    public float gap = 10f;

    InventorySlotUI target;
    RectTransform area;

    void Awake()
    {
        area = (RectTransform)panel.parent;
        group.alpha = 0f;
        group.blocksRaycasts = false;
    }

    public void Show(InventorySlotUI slot) { target = slot; shownItem = null; Refresh(); Place(); }
    public void Hide() => target = null;

    // what the bubble shows now: the full rebuild (texts + layout) only runs when one of these changes
    ItemDefinition shownItem;
    int shownCount, shownSecond = -1;
    bool shownSpoiled;

    void LateUpdate()
    {
        bool visible = target != null && !target.Stack.IsEmpty;
        if (visible) { Refresh(); Place(); }
        group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * 12f);
    }

    void Refresh()
    {
        var s = target.Stack;
        if (s.IsEmpty) return;
        var item = s.item;
        bool spoiledNow = s.IsSpoiled;
        if (item == shownItem && s.count == shownCount && spoiledNow == shownSpoiled)
        {
            UpdateExpiry(s); // only the countdown moves
            return;
        }
        shownItem = item; shownCount = s.count; shownSpoiled = spoiledNow; shownSecond = -1;
        title.text = s.count > 1 ? $"{item.DisplayName}  <size=80%><color=#C9BBAE>x{s.count}</color></size>" : item.DisplayName;
        category.text = item.CategoryName;
        description.text = item.Description;
        description.gameObject.SetActive(!string.IsNullOrEmpty(item.Description));

        bool spoiled = s.IsSpoiled;
        expiryRow.gameObject.SetActive(s.Perishable && !spoiled);
        spoiledText.gameObject.SetActive(spoiled);
        UpdateExpiry(s);
        if (spoiled) spoiledText.text = L10n.Get("tooltip.spoiled");
        hintText.text = L10n.Get(item.Usable && !spoiled ? "tooltip.hint_use" : "tooltip.hint_drop");
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
    }

    // "Spoils in mm:ss" and the freshness bar; the text only changes once a second
    void UpdateExpiry(ItemStack s)
    {
        if (!s.Perishable || s.IsSpoiled) return;
        float rem = s.RemainingSeconds;
        int whole = Mathf.FloorToInt(rem);
        if (whole != shownSecond)
        {
            shownSecond = whole;
            expiryText.text = string.Format(L10n.Get("tooltip.expires"), $"{whole / 60:00}:{whole % 60:00}");
        }
        float f = s.Freshness01;
        barFill.anchorMax = new Vector2(f, 1f);
        barFillGraphic.color = f > 0.5f ? Color.Lerp(new Color(1f, 0.85f, 0.25f), new Color(0.45f, 0.95f, 0.4f), (f - 0.5f) * 2f)
                                        : Color.Lerp(new Color(1f, 0.3f, 0.22f), new Color(1f, 0.85f, 0.25f), f * 2f);
    }

    // Beside the hovered slot (right side, or left near the screen edge), top-aligned with it.
    void Place()
    {
        if (target == null || area == null) return;
        var corners = new Vector3[4];
        ((RectTransform)target.transform).GetWorldCorners(corners); // bl, tl, tr, br
        Vector2 tl = area.InverseTransformPoint(corners[1]);
        Vector2 tr = area.InverseTransformPoint(corners[2]);
        Vector2 size = panel.rect.size;
        Rect r = area.rect;
        Vector2 pos = new Vector2(tr.x + gap, tr.y);
        if (pos.x + size.x > r.xMax - 8f) pos.x = tl.x - gap - size.x;
        if (pos.y - size.y < r.yMin + 8f) pos.y = r.yMin + 8f + size.y;
        if (pos.y > r.yMax - 8f) pos.y = r.yMax - 8f;
        panel.anchoredPosition = pos;
    }
}
