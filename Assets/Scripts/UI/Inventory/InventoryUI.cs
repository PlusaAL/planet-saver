using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

/// <summary>
/// Inventory screen. Two modes:
/// - I: the player's 5×5 grid on the left and the character on the right (for equipment later).
/// - Opening a container with E (a chest: 5 slots, a storage: 4×4): the player's grid on the left,
///   titled with the player's name, and the container's slots on the right under its own title.
///   "Take all" moves everything from the container to the player, "Drop all" (under the player's grid) the other way.
/// Items can be dragged between slots (also between the player and the chest); dragging an item out of the
/// window drops it on the ground in front of the player. Hovering an item shows an info bubble; right-click
/// opens Use (food, water, oxygen tank) / Drop. I or Esc closes the screen.
/// While it is open the player can't move or look around and the cursor is free.
/// Opening: the background dims, the panels slide in from the sides, the divider grows from the centre
/// and the slots appear in a diagonal wave. Closing plays it back quickly.
/// </summary>
public class InventoryUI : MonoBehaviour
{
    public Inventory inventory;

    [Header("Parçalar")]
    public CanvasGroup root;
    [Tooltip("Arka planı karartan katman (saydamlığı animasyonla açılır).")]
    public CanvasGroup overlay;
    public RectTransform leftPanel;
    [Tooltip("Karakter paneli (I ile açılınca sağda).")]
    public RectTransform rightPanel;
    public CanvasGroup leftGroup;
    public CanvasGroup rightGroup;
    public RectTransform divider;
    public InventorySlotUI[] slots;
    public CharacterPreview preview;
    public TMP_Text capacityText;
    public TMP_Text itemNameText;
    [Tooltip("Sol panel başlığı: normalde \"Envanter\", sandık açıkken oyuncunun adı.")]
    public TMP_Text leftTitle;
    [Tooltip("\"Hepsini Bırak\": oyuncunun her şeyini açık kaba koyar (sadece kap açıkken görünür).")]
    public Button depositAllButton;

    /// <summary>One right-hand panel for a kind of container; picked by slot count (5 = chest, 9 = shuttle storage).</summary>
    [System.Serializable]
    public class ContainerView
    {
        public RectTransform panel;
        public CanvasGroup group;
        public InventorySlotUI[] slots;
        public Button takeAllButton;
        [HideInInspector] public Vector2 basePosition;
    }

    [Header("Kaplar (sandık, mekik deposu)")]
    public ContainerView[] containerViews;

    [Header("Bilgi, menü, mesaj")]
    public ItemTooltip tooltip;
    public ItemContextMenu itemMenu;
    public CanvasGroup toastGroup;
    public TMP_Text toastText;
    public PlayerVitals vitals;

    [Header("Sürükleme")]
    public RectTransform dragGhost;
    public Image dragIcon;
    public TMP_Text dragCount;

    [Header("Animasyon")]
    public float openDuration = 0.4f;
    public float closeDuration = 0.2f;
    [Tooltip("Panellerin yandan kayarak geldiği mesafe (piksel).")]
    public float panelTravel = 80f;
    [Range(0f, 1f)] public float overlayAlpha = 1f;
    [Tooltip("Slot dalgasının yayılma payı (0 = hepsi birden, 1 = çok yavaş dalga).")]
    [Range(0f, 0.6f)] public float slotWave = 0.35f;

    /// <summary>True while the inventory is open (or opening).</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>The container shown on the right (chest, shuttle storage), or null in the normal (I) view.</summary>
    public Inventory OpenContainerInventory => container;

    InputAction toggleAction, cancelAction;
    bool open;
    float t; // 0 = closed, 1 = open
    Vector2 leftBase, rightBase;
    CanvasGroup[] slotGroups;
    Inventory container;
    ContainerView view;
    LocalizeStringEvent leftTitleLocalizer;
    InventorySlotUI dragFrom;
    bool dropped;
    float toastUntil;

    void Awake()
    {
        if (inventory == null) inventory = FindAnyObjectByType<PlayerInteractor>()?.GetComponent<Inventory>();
        toggleAction = InputSystem.actions.FindAction("Player/Inventory", false);
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        leftBase = leftPanel.anchoredPosition;
        rightBase = rightPanel.anchoredPosition;
        if (containerViews != null) foreach (var v in containerViews) if (v.panel != null) v.basePosition = v.panel.anchoredPosition;
        if (leftTitle != null) leftTitleLocalizer = leftTitle.GetComponent<LocalizeStringEvent>();

        // The player's inventory always has as many slots as the grid on screen (Inventory.Columns × Rows).
        if (inventory != null && inventory.SlotCount != slots.Length) inventory.Resize(slots.Length);

        slotGroups = new CanvasGroup[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            Setup(slots[i], inventory, i);
            slotGroups[i] = slots[i].GetComponent<CanvasGroup>();
        }
        if (containerViews != null)
            foreach (var v in containerViews)
            {
                for (int i = 0; i < v.slots.Length; i++) Setup(v.slots[i], null, i);
                if (v.takeAllButton != null) v.takeAllButton.onClick.AddListener(TakeAll);
            }
        if (depositAllButton != null) { depositAllButton.onClick.AddListener(DepositAll); depositAllButton.gameObject.SetActive(false); }
        if (dragGhost != null) dragGhost.gameObject.SetActive(false);
        IsOpen = false;
        Apply();
    }

    void Setup(InventorySlotUI slot, Inventory owner, int index)
    {
        slot.Index = index;
        slot.Owner = owner;
        slot.Screen = this;
        slot.HoverChanged = OnSlotHover;
    }

    void OnEnable()
    {
        toggleAction?.Enable();
        cancelAction?.Enable();
        if (inventory != null) inventory.Changed += Refresh;
    }

    void OnDisable()
    {
        if (inventory != null) inventory.Changed -= Refresh;
        if (open) SetOpen(false, true);
    }

    void Update()
    {
        // the amount window handles Esc / Enter itself; I and Esc must not close the inventory under it
        if (quantity != null && quantity.IsOpen) { if (cancelAction != null && cancelAction.WasPressedThisFrame()) { MenuKit.UseCancel(); quantity.Close(); } }
        else if (open && itemMenu != null && itemMenu.IsOpen && cancelAction != null && cancelAction.WasPressedThisFrame()) itemMenu.Close();
        else if (toggleAction != null && toggleAction.WasPressedThisFrame() && !GameplayInput.Typing && (open || !GameplayInput.Blocked)) SetOpen(!open);
        else if (open && cancelAction != null && cancelAction.WasPressedThisFrame()) SetOpen(false);
        if (toastGroup != null)
            toastGroup.alpha = Mathf.MoveTowards(toastGroup.alpha, Time.unscaledTime < toastUntil ? 1f : 0f, Time.unscaledDeltaTime * (Time.unscaledTime < toastUntil ? 10f : 3f));
        // The container was removed (e.g. chests respawned) while open.
        if (open && chestMode && container == null) SetOpen(false);

        float target = open ? 1f : 0f;
        if (!Mathf.Approximately(t, target))
        {
            t = Mathf.MoveTowards(t, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, open ? openDuration : closeDuration));
            Apply();
            if (!open && t <= 0f) Closed();
        }
    }

    bool chestMode;

    public void Toggle() => SetOpen(!open);

    /// <summary>Opens the screen with a container (chest, shuttle storage) on the right.</summary>
    public void OpenContainer(Inventory inv) => OpenContainer(inv, null, null);

    /// <summary>
    /// Opens a container under its own <paramref name="title"/> and picture (a machine's storage shows the machine,
    /// not the chest); null keeps the panel's built-in title and picture.
    /// </summary>
    public void OpenContainer(Inventory inv, string title, Sprite art)
    {
        if (inv == null) return;
        if (open) SetOpen(false, true);
        SetChest(inv);
        ApplyHeader(title, art);
        SetOpen(true);
    }

    // per panel: its title (with the localizer) and the faint picture, with the built-in sprite to go back to
    readonly System.Collections.Generic.Dictionary<RectTransform, (TMP_Text title, LocalizeStringEvent loc, Image art, Sprite artDefault, Color artColor)> headers =
        new System.Collections.Generic.Dictionary<RectTransform, (TMP_Text, LocalizeStringEvent, Image, Sprite, Color)>();

    void ApplyHeader(string title, Sprite art)
    {
        if (view == null || view.panel == null) return;
        if (!headers.TryGetValue(view.panel, out var h))
        {
            var t = view.panel.Find("Title");
            var a = view.panel.Find("Art");
            var titleText = t != null ? t.GetComponent<TMP_Text>() : null;
            var artImg = a != null ? a.GetComponent<Image>() : null;
            if (artImg == null)
            {
                // panels built without a picture get one now, placed like the chest's
                var go = new GameObject("Art", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(view.panel, false);
                rt.SetSiblingIndex(Mathf.Min(2, view.panel.childCount - 1));
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(300f, 300f); rt.anchoredPosition = new Vector2(0f, -70f);
                artImg = go.GetComponent<Image>();
                artImg.raycastTarget = false; artImg.preserveAspect = true; artImg.color = new Color(1f, 1f, 1f, 0.16f);
                artImg.enabled = false;
            }
            h = (titleText, titleText != null ? titleText.GetComponent<LocalizeStringEvent>() : null, artImg, artImg.sprite, artImg.color);
            headers[view.panel] = h;
        }
        if (h.title != null)
        {
            if (!string.IsNullOrEmpty(title)) { if (h.loc != null) h.loc.enabled = false; h.title.text = title; }
            else if (h.loc != null) { h.loc.enabled = true; h.loc.RefreshString(); }
        }
        if (h.art != null)
        {
            h.art.sprite = art != null ? art : h.artDefault;
            h.art.enabled = h.art.sprite != null;
            h.art.color = art != null ? new Color(1f, 1f, 1f, 0.22f) : h.artColor;
        }
    }

    void SetChest(Inventory inv)
    {
        if (container != null) container.Changed -= Refresh;
        if (view != null) foreach (var s in view.slots) s.Owner = null;
        container = inv;
        chestMode = inv != null;
        view = null;
        if (container != null)
        {
            container.Changed += Refresh;
            view = PickView(container.SlotCount);
            if (view != null)
                for (int i = 0; i < view.slots.Length; i++) view.slots[i].Owner = i < container.SlotCount ? container : null;
        }
        if (containerViews != null)
            foreach (var v in containerViews) if (v.group != null) v.group.blocksRaycasts = v == view && open;
        if (depositAllButton != null) depositAllButton.gameObject.SetActive(chestMode);

        if (leftTitle != null)
        {
            if (chestMode)
            {
                if (leftTitleLocalizer != null) leftTitleLocalizer.enabled = false;
                leftTitle.fontStyle &= ~FontStyles.UpperCase; // the name as the player wrote it
                leftTitle.text = PlayerProfile.Name;
            }
            else if (leftTitleLocalizer != null)
            {
                leftTitle.fontStyle |= FontStyles.UpperCase;
                leftTitleLocalizer.enabled = true;
                leftTitleLocalizer.RefreshString();
            }
        }
    }

    ContainerView PickView(int slotCount)
    {
        if (containerViews == null) return null;
        ContainerView best = null;
        foreach (var v in containerViews)
        {
            if (v.slots.Length == slotCount) return v;
            if (v.slots.Length >= slotCount && (best == null || v.slots.Length < best.slots.Length)) best = v;
        }
        return best ?? (containerViews.Length > 0 ? containerViews[containerViews.Length - 1] : null);
    }

    public void SetOpen(bool value, bool instant = false)
    {
        if (open == value && !instant) return;
        if (value && container == null) SetChest(null); // I key: normal view
        open = value;
        IsOpen = value;
        if (value)
        {
            GameplayInput.Block(this); // also frees the cursor
            Refresh();
            if (itemNameText != null) itemNameText.text = "";
            if (!chestMode && preview != null) preview.Begin();
        }
        else
        {
            CancelDrag();
            if (itemMenu != null) itemMenu.Close();
            if (quantity != null) quantity.Close();
            if (tooltip != null) tooltip.Hide();
            GameplayInput.Unblock(this);
        }
        root.blocksRaycasts = root.interactable = value;
        if (rightGroup != null) rightGroup.blocksRaycasts = value && !chestMode;
        if (containerViews != null)
            foreach (var v in containerViews) if (v.group != null) v.group.blocksRaycasts = value && v == view;
        if (instant)
        {
            t = value ? 1f : 0f;
            Apply();
            if (!value) Closed();
        }
    }

    void Closed()
    {
        if (preview != null) preview.End();
        SetChest(null);
    }

    void Refresh()
    {
        if (inventory == null) return;
        for (int i = 0; i < slots.Length && i < inventory.SlotCount; i++) slots[i].Show(inventory.Get(i));
        if (capacityText != null) capacityText.SetText("{0} / {1}", inventory.UsedSlots, inventory.SlotCount);
        if (view != null)
            for (int i = 0; i < view.slots.Length; i++)
                view.slots[i].Show(container != null && i < container.SlotCount ? container.Get(i) : ItemStack.Empty);
    }

    void TakeAll()
    {
        if (container == null || inventory == null) return;
        var inv = container;
        bool full = false;
        for (int i = 0; i < inv.SlotCount; i++)
        {
            var s = inv.Get(i);
            if (s.IsEmpty) continue;
            int left = inventory.TryAdd(s);
            if (left > 0) full = true;
            inv.Set(i, left > 0 ? new ItemStack(s.item, left, s.spoilAt) : ItemStack.Empty);
        }
        if (full) ScreenNotice.Show(L10n.Get("inventory.full"), ScreenNotice.Kind.Warning);
    }

    // "Drop all": everything the player carries goes into the open container, as far as it fits.
    void DepositAll()
    {
        if (container == null || inventory == null) return;
        bool full = false;
        for (int i = 0; i < inventory.SlotCount; i++)
        {
            var s = inventory.Get(i);
            if (s.IsEmpty) continue;
            int left = container.TryAdd(s);
            if (left > 0) full = true;
            inventory.Set(i, left > 0 ? new ItemStack(s.item, left, s.spoilAt) : ItemStack.Empty);
        }
        if (full) ScreenNotice.Show(MachineText.Get("container.full", "Kap doldu, bazı eşyalar sende kaldı."), ScreenNotice.Kind.Warning);
        Sfx.Play2D(Sfx.Drop, 0.6f);
    }

    void OnSlotHover(InventorySlotUI slot, bool entered)
    {
        if (tooltip == null) return;
        bool busy = dragFrom != null || (itemMenu != null && itemMenu.IsOpen);
        if (entered && !busy && slot.Owner != null && !slot.Stack.IsEmpty) tooltip.Show(slot);
        else if (!entered) tooltip.Hide();
    }

    // ---- right-click menu: Use / Drop ----------------------------------------------------------------------

    public void OpenItemMenu(InventorySlotUI slot, Vector2 screenPos)
    {
        if (!open || itemMenu == null || dragFrom != null || slot.Owner == null) return;
        var stack = slot.Owner.Get(slot.Index);
        if (stack.IsEmpty) return;
        if (tooltip != null) tooltip.Hide();
        // stacks of more than one: take / put / split a chosen number of them
        string amountText = null; System.Action amount = null;
        if (stack.count > 1)
        {
            var owner = slot.Owner; int index = slot.Index;
            if (container != null && owner == container)
            { amountText = MachineText.Get("menu.take_amount", "Al…"); amount = () => AskAmount(owner, index, stack.count, MachineText.Get("qty.take", "Al"), screenPos, n => MoveAmount(owner, index, inventory, n)); }
            else if (container != null && owner == inventory)
            { amountText = MachineText.Get("menu.put_amount", "Koy…"); amount = () => AskAmount(owner, index, stack.count, MachineText.Get("qty.put", "Koy"), screenPos, n => MoveAmount(owner, index, container, n)); }
            else
            { amountText = MachineText.Get("menu.split", "Böl…"); amount = () => AskAmount(owner, index, stack.count - 1, MachineText.Get("qty.split", "Böl"), screenPos, n => SplitStack(owner, index, n)); }
        }
        itemMenu.Open(slot, screenPos, stack.item.Usable, !stack.IsSpoiled,
            () => UseItem(slot), () => DropToGround(slot), stack.item.Placeable ? "menu.place" : "menu.use", amountText, amount);
    }

    // ---- amounts: take / put / split part of a stack -------------------------------------------------------

    QuantityPopup quantity;

    void AskAmount(Inventory owner, int index, int max, string confirm, Vector2 screenPos, System.Action<int> done)
    {
        var stack = owner.Get(index);
        if (stack.IsEmpty || max < 1) return;
        if (quantity == null) quantity = QuantityPopup.Create(root.transform, leftTitle != null ? leftTitle.font : null);
        quantity.Open(stack.item.DisplayName, max, Mathf.Max(1, max / 2), confirm, screenPos, done);
    }

    // Moves n of the stack in from[index] into another inventory (what doesn't fit stays where it was).
    void MoveAmount(Inventory from, int index, Inventory to, int n)
    {
        if (from == null || to == null) return;
        var s = from.Get(index);
        if (s.IsEmpty) return;
        n = Mathf.Clamp(n, 1, s.count);
        int left = to.TryAdd(new ItemStack(s.item, n, s.spoilAt)); // keeps how fresh it is
        int moved = n - left;
        if (moved <= 0) { ScreenNotice.Show(L10n.Get(to == inventory ? "inventory.full" : "container.full"), ScreenNotice.Kind.Warning); return; }
        from.Set(index, s.count - moved > 0 ? new ItemStack(s.item, s.count - moved, s.spoilAt) : ItemStack.Empty);
        Sfx.Play2D(Sfx.Pickup, 0.5f);
    }

    // Splits n off the stack into the first empty slot of the same inventory.
    void SplitStack(Inventory inv, int index, int n)
    {
        var s = inv.Get(index);
        if (s.IsEmpty || s.count < 2) return;
        n = Mathf.Clamp(n, 1, s.count - 1);
        int empty = -1;
        for (int i = 0; i < inv.SlotCount; i++) if (inv.Get(i).IsEmpty) { empty = i; break; }
        if (empty < 0) { Toast(L10n.Get("toast.no_room"), new Color(1f, 0.78f, 0.35f)); return; }
        inv.Set(index, new ItemStack(s.item, s.count - n, s.spoilAt));
        inv.Set(empty, new ItemStack(s.item, n, s.spoilAt));
        Sfx.Play2D(Sfx.UiClick, 0.5f);
    }

    void UseItem(InventorySlotUI slot)
    {
        if (slot.Owner == null) return;
        var stack = slot.Owner.Get(slot.Index);
        if (vitals == null && inventory != null) vitals = inventory.GetComponent<PlayerVitals>();
        switch (ItemActions.TryUse(slot.Owner, slot.Index, vitals))
        {
            case ItemActions.UseResult.Used:
                Toast(string.Format(L10n.Get("toast.used"), stack.item.DisplayName), new Color(0.55f, 0.95f, 0.5f)); break;
            case ItemActions.UseResult.Placed:
                Toast(string.Format(L10n.Get("toast.placed"), stack.item.DisplayName), new Color(0.55f, 0.95f, 0.5f)); break;
            case ItemActions.UseResult.NoRoom:
                Toast(L10n.Get("toast.no_room"), new Color(1f, 0.78f, 0.35f)); break;
            case ItemActions.UseResult.NeedsOxygen:
                // a longer explanation than the toast holds: an on-screen card
                ScreenNotice.Show(MachineText.Get("toast.needs_oxygen", "Canlılar oksijen ister: bunu bir oksijen jeneratörünün mavi alanına yerleştir."), ScreenNotice.Kind.Warning); break;
            case ItemActions.UseResult.TreeNeedsOxygen:
                ScreenNotice.Show(string.Format(MachineText.Get("toast.tree_needs_oxygen", "Ağaçlar oksijen alanının dışında henüz yetişemez: gezegenin oksijeni en az {0} olmalı. Şimdilik fidanı bir oksijen jeneratörünün mavi alanına dik."),
                    TreeClimate.OutsideOxygen.ToString("0")), ScreenNotice.Kind.Warning); break;
            case ItemActions.UseResult.NotNeeded:
                Toast(L10n.Get("toast.cannot_use"), new Color(1f, 0.78f, 0.35f)); break;
            case ItemActions.UseResult.Spoiled:
                Toast(L10n.Get("toast.spoiled"), new Color(1f, 0.4f, 0.32f)); break;
            case ItemActions.UseResult.LightOn:
                Toast(L10n.Get("toast.light_on"), new Color(1f, 0.95f, 0.7f)); break;
            case ItemActions.UseResult.LightOff:
                Toast(L10n.Get("toast.light_off"), new Color(0.8f, 0.8f, 0.85f)); break;
        }
    }

    /// <summary>Short message in the middle of the screen (e.g. "Can't use this right now").</summary>
    public void Toast(string text, Color color)
    {
        if (toastText == null) return;
        toastText.text = text;
        toastText.color = color;
        toastUntil = Time.unscaledTime + 1.8f;
    }

    // ---- drag & drop ----------------------------------------------------------------------------------------

    public void BeginDrag(InventorySlotUI slot, PointerEventData e)
    {
        if (!open || slot.Owner == null || slot.Owner.Get(slot.Index).IsEmpty) return;
        if (e != null && e.button != PointerEventData.InputButton.Left) return;
        if (itemMenu != null) itemMenu.Close();
        if (tooltip != null) tooltip.Hide();
        dragFrom = slot;
        dropped = false;
        var stack = slot.Owner.Get(slot.Index);
        slot.SetDragging(true);
        if (dragGhost != null)
        {
            dragGhost.gameObject.SetActive(true);
            dragGhost.SetAsLastSibling();
            if (dragIcon != null) { dragIcon.sprite = stack.item.icon; dragIcon.enabled = stack.item.icon != null; }
            if (dragCount != null) dragCount.text = stack.count > 1 ? stack.count.ToString() : "";
        }
        Drag(e);
    }

    public void Drag(PointerEventData e)
    {
        if (dragFrom == null || dragGhost == null) return;
        var parent = (RectTransform)dragGhost.parent;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, null, out var local))
            dragGhost.anchoredPosition = local;
    }

    public void DropOn(InventorySlotUI target)
    {
        if (dragFrom == null || target.Owner == null) return;
        Inventory.Move(dragFrom.Owner, dragFrom.Index, target.Owner, target.Index);
        dropped = true;
    }

    public void EndDrag(PointerEventData e)
    {
        if (dragFrom == null) return;
        if (!dropped && IsOutsideWindow(e)) DropToGround(dragFrom);
        CancelDrag();
    }

    // Outside the panels = over the dimmed background (or nothing).
    bool IsOutsideWindow(PointerEventData e)
    {
        var go = e.pointerCurrentRaycast.gameObject;
        return go == null || (overlay != null && go.transform.IsChildOf(overlay.transform));
    }

    void DropToGround(InventorySlotUI slot)
    {
        var stack = slot.Owner.Get(slot.Index);
        if (stack.IsEmpty) return;
        var player = inventory != null ? inventory.transform : null;
        if (player == null) return;
        var cc = player.GetComponent<CharacterController>();
        float h = cc != null ? cc.height * player.lossyScale.y : 0.38f;
        slot.Owner.Set(slot.Index, ItemStack.Empty);
        WorldItem.Spawn(stack, player, h * 1.1f);
    }

    void CancelDrag()
    {
        if (dragFrom != null) dragFrom.SetDragging(false);
        dragFrom = null;
        if (dragGhost != null) dragGhost.gameObject.SetActive(false);
    }

    // ---- animation ------------------------------------------------------------------------------------------

    static float Ease(float x) { x = Mathf.Clamp01(x); return 1f - Mathf.Pow(1f - x, 3f); }

    void Apply()
    {
        root.alpha = t > 0f ? 1f : 0f;
        if (overlay != null) overlay.alpha = overlayAlpha * Ease(t * 1.3f);

        float l = Ease(t);
        float r = Ease((t - 0.1f) / 0.9f);
        leftPanel.anchoredPosition = leftBase + new Vector2(-panelTravel * (1f - l), 0f);
        if (leftGroup != null) leftGroup.alpha = Mathf.Clamp01(l * 1.25f);

        // The right side shows either the character or the chest.
        rightPanel.anchoredPosition = rightBase + new Vector2(panelTravel * (1f - r), 0f);
        if (rightGroup != null) rightGroup.alpha = chestMode ? 0f : Mathf.Clamp01(r * 1.25f);
        if (containerViews != null)
            foreach (var v in containerViews)
            {
                if (v.panel != null) v.panel.anchoredPosition = v.basePosition + new Vector2(panelTravel * (1f - r), 0f);
                if (v.group != null) v.group.alpha = v == view ? Mathf.Clamp01(r * 1.25f) : 0f;
            }
        if (divider != null) divider.localScale = new Vector3(1f, Ease((t - 0.15f) / 0.85f), 1f);

        // Slots appear in a diagonal wave from the top-left corner.
        float maxDiagonal = Inventory.Columns + Inventory.Rows - 2;
        float window = Mathf.Max(0.05f, 0.85f - slotWave);
        for (int i = 0; i < slots.Length; i++)
        {
            int row = i / Inventory.Columns, col = i % Inventory.Columns;
            float delay = (row + col) / maxDiagonal * slotWave;
            float s = Ease((t - 0.15f - delay) / window);
            if (slotGroups[i] != null) slotGroups[i].alpha = s;
            slots[i].transform.localScale = Vector3.one * Mathf.Lerp(0.82f, 1f, s);
        }
        if (view != null)
            for (int i = 0; i < view.slots.Length; i++)
            {
                float s = Ease((t - 0.25f - i * 0.05f) / 0.45f);
                view.slots[i].transform.localScale = Vector3.one * Mathf.Lerp(0.82f, 1f, s);
            }
    }
}
