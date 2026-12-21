using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One inventory slot. Shows the item's icon and count, and animates when the mouse is over it:
/// the slot lifts slightly, the frame lights up, a soft glow fades in and the corner brackets slide outwards.
/// Items can be dragged to another slot (also between the player's inventory and a chest) or out of the
/// window to drop them on the ground; <see cref="InventoryUI"/> does the moving. Right-click opens the item menu.
/// Perishable items show a small freshness bar that runs down over time; a spoiled item's slot turns red.
/// </summary>
public class InventorySlotUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler, IPointerClickHandler
{
    public RectTransform content;   // scaled on hover (frame, background, icon)
    public Graphic background;
    public Graphic frame;
    public Graphic glow;
    public RectTransform[] corners; // four bracket pieces, in TL, TR, BL, BR order
    public Image icon;
    public TMP_Text countText;
    [Tooltip("Bozulma çubuğu (sadece bozulabilen eşyalarda görünür).")]
    public RectTransform freshnessBar;
    public RectTransform freshnessFill;
    public Graphic freshnessFillGraphic;

    [Header("Renkler")]
    public Color frameNormal = new Color(0.95f, 0.62f, 0.4f, 0.35f);
    public Color frameHover = new Color(1f, 0.66f, 0.38f, 1f);
    public Color backgroundNormal = new Color(0.09f, 0.08f, 0.09f, 0.85f);
    public Color backgroundHover = new Color(0.2f, 0.12f, 0.08f, 0.92f);
    public Color glowColor = new Color(1f, 0.55f, 0.3f, 0.45f);
    public Color spoiledBackground = new Color(0.42f, 0.05f, 0.04f, 0.92f);
    public Color spoiledFrame = new Color(1f, 0.25f, 0.2f, 0.95f);

    [Tooltip("Üzerine gelince büyüme oranı.")]
    public float hoverScale = 1.07f;
    [Tooltip("Köşe parantezlerinin dışa kayma miktarı (piksel).")]
    public float cornerTravel = 4f;
    [Tooltip("Geçiş hızı (1/sn).")]
    public float speed = 12f;

    public int Index { get; set; }
    /// <summary>The inventory this slot shows (the player's, or the open chest's).</summary>
    public Inventory Owner { get; set; }
    public InventoryUI Screen { get; set; }
    public bool Hovered { get; private set; }
    public System.Action<InventorySlotUI, bool> HoverChanged;

    float hover;
    Vector2[] cornerBase;
    ItemStack shown;
    bool spoiledShown;

    /// <summary>The stack currently shown.</summary>
    public ItemStack Stack => shown;

    void Awake()
    {
        if (corners != null)
        {
            cornerBase = new Vector2[corners.Length];
            for (int i = 0; i < corners.Length; i++) cornerBase[i] = corners[i].anchoredPosition;
        }
        Apply();
    }

    void OnDisable()
    {
        Hovered = false; hover = 0f; Apply();
    }

    public void OnPointerEnter(PointerEventData e) { Hovered = true; HoverChanged?.Invoke(this, true); }
    public void OnPointerExit(PointerEventData e) { Hovered = false; HoverChanged?.Invoke(this, false); }

    public void OnBeginDrag(PointerEventData e) { if (Screen != null) Screen.BeginDrag(this, e); }
    public void OnDrag(PointerEventData e) { if (Screen != null) Screen.Drag(e); }
    public void OnEndDrag(PointerEventData e) { if (Screen != null) Screen.EndDrag(e); }
    public void OnDrop(PointerEventData e) { if (Screen != null) Screen.DropOn(this); }
    public void OnPointerClick(PointerEventData e)
    {
        if (Screen != null && e.button == PointerEventData.InputButton.Right) Screen.OpenItemMenu(this, e.position);
    }

    /// <summary>Dims the icon while its item is being dragged.</summary>
    public void SetDragging(bool on)
    {
        if (icon != null) icon.color = new Color(1f, 1f, 1f, on ? 0.25f : 1f);
        if (countText != null) countText.alpha = on ? 0.25f : 1f;
    }

    public void Show(ItemStack stack)
    {
        shown = stack;
        bool has = !stack.IsEmpty;
        if (freshnessBar != null) freshnessBar.gameObject.SetActive(has && stack.Perishable);
        UpdateFreshness();
        Apply();
        if (icon != null)
        {
            icon.enabled = has && stack.item.icon != null;
            if (icon.enabled) icon.sprite = stack.item.icon;
        }
        if (countText != null)
        {
            countText.enabled = has && stack.count > 1;
            if (countText.enabled) countText.SetText("{0}", stack.count);
        }
    }

    // Freshness bar: green → yellow → red as the item ages; the slot turns red once it has spoiled.
    void UpdateFreshness()
    {
        bool spoiled = !shown.IsEmpty && shown.IsSpoiled;
        if (spoiled != spoiledShown) { spoiledShown = spoiled; Apply(); }
        if (freshnessFill == null || shown.IsEmpty || !shown.Perishable) return;
        float f = shown.Freshness01;
        freshnessFill.anchorMax = new Vector2(f, 1f);
        if (freshnessFillGraphic != null)
            freshnessFillGraphic.color = f > 0.5f ? Color.Lerp(new Color(1f, 0.85f, 0.25f), new Color(0.45f, 0.95f, 0.4f), (f - 0.5f) * 2f)
                                                  : Color.Lerp(new Color(1f, 0.3f, 0.22f), new Color(1f, 0.85f, 0.25f), f * 2f);
    }

    void Update()
    {
        if (!shown.IsEmpty && shown.Perishable) UpdateFreshness();
        float target = Hovered ? 1f : 0f;
        if (Mathf.Approximately(hover, target)) return;
        hover = Mathf.MoveTowards(hover, target, Time.unscaledDeltaTime * speed * (Hovered ? 1f : 0.7f));
        Apply();
    }

    void Apply()
    {
        float e = 1f - (1f - hover) * (1f - hover); // ease out
        if (content != null) content.localScale = Vector3.one * Mathf.LerpUnclamped(1f, hoverScale, e);
        if (frame != null) frame.color = spoiledShown ? spoiledFrame : Color.Lerp(frameNormal, frameHover, e);
        if (background != null) background.color = spoiledShown ? Color.Lerp(spoiledBackground, spoiledBackground * 1.3f, e) : Color.Lerp(backgroundNormal, backgroundHover, e);
        if (glow != null) { var g = glowColor; g.a *= e; glow.color = g; }
        if (corners != null && cornerBase != null)
        {
            for (int i = 0; i < corners.Length; i++)
            {
                var dir = new Vector2(i % 2 == 0 ? -1f : 1f, i < 2 ? 1f : -1f);
                corners[i].anchoredPosition = cornerBase[i] + dir * (cornerTravel * e);
                var cg = corners[i].GetComponent<Graphic>();
                if (cg != null) { var c = frameHover; c.a = Mathf.Lerp(0.45f, 1f, e); cg.color = c; }
            }
        }
    }
}
