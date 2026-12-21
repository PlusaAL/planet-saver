using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Small menu that opens where an item is right-clicked: "Use" (food, water, oxygen tank; greyed out when spoiled),
/// an amount entry for stacks of more than one ("Take…" from a container, "Put…" into an open container, "Split…"
/// otherwise; added at runtime by cloning the Drop button, it opens <see cref="QuantityPopup"/>) and "Drop".
/// Clicking anywhere else closes it.
/// </summary>
public class ItemContextMenu : MonoBehaviour
{
    public RectTransform panel;
    public CanvasGroup group;
    [Tooltip("Menünün arkasındaki tam ekran görünmez alan: dışarı tıklayınca menüyü kapatır.")]
    public Image blocker;
    public Button useButton;
    public TMP_Text useLabel;
    public Button dropButton;

    public bool IsOpen { get; private set; }
    public InventorySlotUI Target { get; private set; }

    Action onUse, onDrop, onAmount;
    RectTransform area;
    Button amountButton;
    TMP_Text amountLabel;

    /// <summary>Closes the menu when the empty area around it is clicked (any mouse button).</summary>
    class Catcher : MonoBehaviour, IPointerClickHandler
    {
        public ItemContextMenu menu;
        public void OnPointerClick(PointerEventData e) => menu.Close();
    }

    void Awake()
    {
        area = (RectTransform)panel.parent;
        blocker.gameObject.AddComponent<Catcher>().menu = this;
        useButton.onClick.AddListener(() => { var a = onUse; Close(); a?.Invoke(); });
        dropButton.onClick.AddListener(() => { var a = onDrop; Close(); a?.Invoke(); });
        // the amount entry: a copy of the Drop button, placed above it
        var copy = Instantiate(dropButton.gameObject, dropButton.transform.parent);
        copy.name = "AmountButton";
        copy.transform.SetSiblingIndex(dropButton.transform.GetSiblingIndex());
        amountButton = copy.GetComponent<Button>();
        amountButton.onClick = new Button.ButtonClickedEvent();
        amountButton.onClick.AddListener(() => { var a = onAmount; Close(); a?.Invoke(); });
        amountLabel = copy.GetComponentInChildren<TMP_Text>(true);
        var loc = amountLabel != null ? amountLabel.GetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>() : null;
        if (loc != null) Destroy(loc); // filled in by code
        copy.SetActive(false);
        SetVisible(false);
    }

    /// <param name="useKey">Label of the first button (UI table key): "menu.use", or "menu.place" for furniture.</param>
    public void Open(InventorySlotUI slot, Vector2 screenPos, bool showUse, bool canUse, Action use, Action drop, string useKey = "menu.use",
                     string amountText = null, Action amount = null)
    {
        onAmount = amount;
        if (amountButton != null)
        {
            amountButton.gameObject.SetActive(amount != null);
            if (amountLabel != null && amountText != null) amountLabel.text = amountText;
        }
        Target = slot;
        if (useLabel != null)
        {
            var loc = useLabel.GetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>();
            if (loc != null) { loc.StringReference.TableEntryReference = useKey; loc.RefreshString(); }
            else useLabel.text = L10n.Get(useKey);
        }
        onUse = use; onDrop = drop;
        useButton.gameObject.SetActive(showUse);
        useButton.interactable = canUse;
        if (useLabel != null) useLabel.alpha = canUse ? 1f : 0.4f;
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screenPos, null, out var local))
        {
            Vector2 size = panel.rect.size;
            Rect r = area.rect;
            Vector2 pos = local + new Vector2(6f, -6f);
            if (pos.x + size.x > r.xMax - 8f) pos.x = local.x - 6f - size.x;
            if (pos.y - size.y < r.yMin + 8f) pos.y = local.y + 6f + size.y;
            panel.anchoredPosition = pos;
        }
        SetVisible(true);
    }

    public void Close()
    {
        Target = null;
        onUse = onDrop = onAmount = null;
        SetVisible(false);
    }

    void SetVisible(bool on)
    {
        IsOpen = on;
        group.alpha = on ? 1f : 0f;
        group.blocksRaycasts = group.interactable = on;
        blocker.raycastTarget = on;
    }
}
