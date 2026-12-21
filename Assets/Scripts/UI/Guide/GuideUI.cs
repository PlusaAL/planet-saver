using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Crafting &amp; technology guide (B). A holographic tablet with three sections — CRAFTING, PRODUCTION STATIONS and
/// TERRAFORMING — each with sub-categories on the left, entry cards in the middle and the selected entry's page on
/// the right (picture, description, materials with what you own, station, unlock conditions, status).
/// While it is open the game is paused (Time.timeScale = 0) and the player can't move or look around.
/// Everything is built from the data assets (see <see cref="GuideLibrary"/>); nothing is hard-coded per recipe.
/// </summary>
public class GuideUI : MonoBehaviour
{
    [Header("Parçalar")]
    public CanvasGroup root;
    public CanvasGroup overlay;
    public RectTransform window;
    public Button[] tabButtons;
    public TMP_Text[] tabLabels;
    public Graphic[] tabUnderlines;
    public RectTransform subList;
    public RectTransform entryList;
    public ScrollRect entryScroll;
    public TMP_Text emptyText;
    public RectTransform detailContent;
    public ScrollRect detailScroll;
    public TMP_Text techLevelText;

    [Header("Görseller")]
    public Sprite panelSprite;
    public Sprite frameSprite;
    public Sprite lockIcon;
    public Sprite diamondIcon;
    public Sprite[] craftingIcons;
    public Sprite[] stationIcons;
    public Sprite[] terraformIcons;

    [Header("Davranış")]
    public float openDuration = 0.25f;

    /// <summary>True while the guide is open.</summary>
    public static bool IsOpen { get; private set; }

    static readonly Color Ember = new Color(0.98f, 0.55f, 0.3f);
    static readonly Color Sand = new Color(0.98f, 0.84f, 0.66f);
    static readonly Color TextMain = new Color(0.95f, 0.93f, 0.9f);
    static readonly Color Muted = new Color(0.78f, 0.74f, 0.7f, 0.85f);
    static readonly Color CardBack = new Color(0.06f, 0.065f, 0.085f, 0.92f);
    static readonly Color CardHover = new Color(0.12f, 0.1f, 0.1f, 0.95f);
    static readonly Color CardSelected = new Color(0.24f, 0.13f, 0.08f, 0.96f);
    static readonly Color Good = new Color(0.5f, 0.95f, 0.45f);
    static readonly Color Bad = new Color(1f, 0.42f, 0.35f);
    static readonly Color LockedColor = new Color(0.62f, 0.62f, 0.68f);
    static readonly Color Researchable = new Color(1f, 0.78f, 0.3f);
    static readonly Color Active = new Color(0.4f, 0.85f, 1f);

    InputAction toggleAction, cancelAction;
    bool open;
    float t;
    float savedTimeScale = 1f;
    GuideTab tab;
    int sub;
    GuideEntry selected;
    Inventory playerInventory;
    string craftMessage;   // "Crafted X" under the button, until another entry is selected

    void Awake()
    {
        toggleAction = InputSystem.actions.FindAction("Player/Guide", false);
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        for (int i = 0; i < tabButtons.Length; i++)
        {
            int idx = i;
            tabButtons[i].onClick.AddListener(() => ShowTab((GuideTab)idx));
        }
        IsOpen = false;
        root.alpha = 0f; root.blocksRaycasts = root.interactable = false;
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

    void OnDestroy()
    {
        if (open) { Time.timeScale = savedTimeScale; GameplayInput.Unblock(this); }
        if (GuideProgress.Instance != null) GuideProgress.Instance.Changed -= Refresh;
    }

    void OnLanguageChanged() { if (open) Refresh(); }

    void Update()
    {
        bool toggle = toggleAction != null && toggleAction.WasPressedThisFrame() && !GameplayInput.Typing;
        if (toggle && (open || !GameplayInput.Blocked)) SetOpen(!open); // don't open over the inventory or the chat
        else if (open && cancelAction != null && cancelAction.WasPressedThisFrame()) SetOpen(false);

        float target = open ? 1f : 0f;
        if (!Mathf.Approximately(t, target))
        {
            t = Mathf.MoveTowards(t, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, openDuration));
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            root.alpha = t;
            if (overlay != null) overlay.alpha = e;
            if (window != null) window.localScale = Vector3.one * Mathf.Lerp(0.96f, 1f, e);
        }
    }

    public void Toggle() => SetOpen(!open);

    public void SetOpen(bool value)
    {
        if (open == value) return;
        open = value;
        IsOpen = value;
        root.blocksRaycasts = root.interactable = value;
        if (value)
        {
            // Pause the game and take the controls while the guide is open.
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            if (NetSession.CanPause) Time.timeScale = 0f; // online the world keeps running
            GameplayInput.Block(this);
            if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInteractor>()?.Inventory;
            if (GuideProgress.Instance != null) { GuideProgress.Instance.Changed -= Refresh; GuideProgress.Instance.Changed += Refresh; }
            GuideLibrary.Reload();
            ShowTab(tab, keepSelection: selected != null);
        }
        else
        {
            Time.timeScale = savedTimeScale;
            GameplayInput.Unblock(this);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
    }

    // ---- navigation ----------------------------------------------------------------------------------------

    public void ShowTab(GuideTab newTab) => ShowTab(newTab, false);

    void SetTabVisual()
    {
        for (int i = 0; i < tabLabels.Length; i++)
        {
            bool on = i == (int)tab;
            tabLabels[i].color = on ? Sand : Muted;
            if (tabUnderlines != null && i < tabUnderlines.Length) tabUnderlines[i].enabled = on;
        }
    }

    void ShowTab(GuideTab newTab, bool keepSelection)
    {
        bool changed = newTab != tab;
        tab = newTab;
        SetTabVisual();
        if (changed || !keepSelection)
        {
            sub = FirstNonEmptySub(tab);
            selected = null;
        }
        Refresh();
    }

    void ShowSub(int newSub)
    {
        sub = newSub;
        selected = null;
        Refresh();
        if (entryScroll != null) entryScroll.verticalNormalizedPosition = 1f;
    }

    /// <summary>Opens the page of an entry, switching tab / sub-category if needed (used by station links).</summary>
    public void Select(GuideEntry e)
    {
        if (e == null) return;
        if (e is CraftingStation && tab == GuideTab.Crafting) sub = GuideLibrary.CraftingStationsSub; // stay in Crafting > Stations
        else { tab = e.Tab; sub = e.SubCategory; }
        SetTabVisual();
        if (selected != e) craftMessage = null;
        selected = e;
        Refresh();
    }

    int FirstNonEmptySub(GuideTab tb)
    {
        int n = GuideLibrary.SubCategoryKeys[(int)tb].Length;
        for (int i = 0; i < n; i++) if (GuideLibrary.Count(tb, i) > 0) return i;
        return 0;
    }

    void Refresh()
    {
        if (!open) return;
        var progress = GuideProgress.Instance;
        if (techLevelText != null) techLevelText.text = string.Format(L10n.Get("guide.tech_level"), progress != null ? progress.TechLevel : 0);
        BuildSubList();
        var entries = GuideLibrary.Entries(tab, sub);
        if (selected == null || !entries.Contains(selected)) selected = entries.Count > 0 ? entries[0] : null;
        BuildEntryList(entries);
        BuildDetail();
    }

    // ---- left: sub-categories ------------------------------------------------------------------------------

    void BuildSubList()
    {
        Clear(subList);
        var keys = GuideLibrary.SubCategoryKeys[(int)tab];
        for (int i = 0; i < keys.Length; i++)
        {
            int idx = i;
            int count = GuideLibrary.Count(tab, i);
            bool on = i == sub;
            var row = Row(subList, 52f, on ? CardSelected : CardBack, () => ShowSub(idx));
            var icon = Icon(row, CategoryIcon(tab, i), 26f, on ? Ember : Muted);
            Place(icon.rectTransform, 14f, 0f, 26f, 26f, left: true);
            var label = Label(row, L10n.Get(keys[i]), 16f, on ? Sand : TextMain, on ? FontStyles.Bold : FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            Stretch(label.rectTransform, 50f, 0f, 44f, 0f);
            var c = Label(row, count.ToString(), 14f, on ? Ember : Muted, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            Stretch(c.rectTransform, 0f, 0f, 14f, 0f, rightOnly: 40f);
            if (on) Frame(row, new Color(Ember.r, Ember.g, Ember.b, 0.8f));
        }
    }

    // ---- middle: entry cards -------------------------------------------------------------------------------

    void BuildEntryList(List<GuideEntry> entries)
    {
        Clear(entryList);
        if (emptyText != null) emptyText.gameObject.SetActive(entries.Count == 0);
        foreach (var e in entries)
        {
            var entry = e;
            bool unlocked = IsUnlocked(e);
            bool on = e == selected;
            var card = Row(entryList, 84f, on ? CardSelected : CardBack, () => { selected = entry; Refresh(); });
            if (on) Frame(card, new Color(Ember.r, Ember.g, Ember.b, 0.9f));

            var box = NewRect("IconBox", card);
            Place(box, 10f, 0f, 64f, 64f, left: true);
            Sliced(box, panelSprite, new Color(0.02f, 0.02f, 0.03f, 0.9f), 2f);
            var icon = Icon(box, IconOf(e), 52f, unlocked ? Color.white : new Color(0.5f, 0.5f, 0.55f, 0.45f));
            Center(icon.rectTransform, 52f);
            if (!unlocked) { var l = Icon(box, lockIcon, 26f, LockedColor); Center(l.rectTransform, 26f); }

            var title = Label(card, DisplayName(e, unlocked), 18f, unlocked ? TextMain : LockedColor, FontStyles.Bold, TextAlignmentOptions.BottomLeft);
            Stretch(title.rectTransform, 88f, 12f, 150f, 42f);
            var subtitle = Label(card, Subtitle(e), 13.5f, Muted, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            Stretch(subtitle.rectTransform, 88f, 46f, 150f, 8f);

            var (text, color) = StatusOf(e);
            var chip = Chip(card, text, color);
            var crt = chip.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 0.5f);
            crt.anchoredPosition = new Vector2(-12f, 0f);
        }
    }

    // ---- right: entry page ---------------------------------------------------------------------------------

    void BuildDetail()
    {
        Clear(detailContent);
        if (selected == null)
        {
            Paragraph(L10n.Get("guide.no_entries"), Muted);
            return;
        }
        var e = selected;
        bool unlocked = IsUnlocked(e);
        bool hidden = !unlocked && e.hideNameWhenLocked;

        // header: picture + name, category, status
        var header = NewRect("Header", detailContent);
        Layout(header, 150f);
        var box = NewRect("Picture", header);
        Place(box, 0f, 0f, 150f, 150f, left: true);
        Sliced(box, panelSprite, new Color(0.02f, 0.02f, 0.03f, 0.95f), 1.2f);
        Frame(box, new Color(Ember.r, Ember.g, Ember.b, 0.55f));
        var pic = Icon(box, IconOf(e), 124f, unlocked ? Color.white : new Color(0.45f, 0.45f, 0.5f, 0.35f));
        Center(pic.rectTransform, 124f);
        if (!unlocked) { var l = Icon(box, lockIcon, 56f, LockedColor); Center(l.rectTransform, 56f); }

        var name = Label(header, DisplayName(e, unlocked), 30f, unlocked ? Sand : LockedColor, FontStyles.Bold, TextAlignmentOptions.TopLeft);
        name.textWrappingMode = TextWrappingModes.Normal;
        Stretch(name.rectTransform, 172f, 4f, 0f, 70f);
        var cat = Label(header, CategoryName(e).ToUpper(L10nCulture()), 14f, Ember, FontStyles.Bold, TextAlignmentOptions.TopLeft);
        cat.characterSpacing = 3f;
        Stretch(cat.rectTransform, 172f, 86f, 0f, 44f);
        var (stText, stColor) = StatusOf(e);
        var chip = Chip(header, stText, stColor);
        var crt = chip.rectTransform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0f, 0f);
        crt.anchoredPosition = new Vector2(172f, 8f);

        if (!hidden && !string.IsNullOrEmpty(e.Description)) Paragraph(e.Description, TextMain);

        if (e is TerraformingTech tech && !hidden)
        {
            Section(L10n.Get("guide.effect"));
            if (!string.IsNullOrEmpty(tech.PlanetEffect)) Paragraph(tech.PlanetEffect, TextMain);
            var now = GuideProgress.PlanetValue(tech.effectStat);
            string statName = L10n.Get("guide.stat." + tech.effectStat.ToString().ToLowerInvariant());
            string line = string.Format(L10n.Get("guide.effect_line"), statName, tech.effectPerSecond.ToString("0.##"));
            line += "   <color=#B8AFA6>" + (now.HasValue ? string.Format(L10n.Get("guide.current_value"), now.Value.ToString("0.##")) : L10n.Get("guide.not_measured")) + "</color>";
            Paragraph(line, new Color(0.6f, 0.9f, 1f));
        }

        if (!hidden)
        {
            Section(L10n.Get(e is CraftingStation ? "guide.build_cost" : "guide.ingredients"));
            if (e.ingredients == null || e.ingredients.Length == 0) Paragraph(L10n.Get("guide.no_ingredients"), Muted);
            else foreach (var ing in e.ingredients) IngredientRow(ing);
            if (e.ingredients != null && e.ingredients.Length > 0 && playerInventory != null)
            {
                bool have = GuideLibrary.HasMaterials(e, playerInventory);
                Paragraph(L10n.Get(have ? "guide.have_all" : "guide.missing"), have ? Good : Muted);
            }
        }

        if (e is Recipe r && r.outputItem != null && !hidden)
        {
            Section(L10n.Get("guide.output"));
            LinkRow(r.outputItem.icon, $"{r.outputItem.DisplayName}  <color=#F9A050>x{r.outputAmount}</color>", null, null);
        }
        if (e is TerraformingTech mt && mt.machineItem != null && !hidden)
        {
            Section(L10n.Get("guide.output"));
            LinkRow(mt.machineItem.icon, $"{mt.machineItem.DisplayName}  <color=#F9A050>x1</color>", null, null);
        }
        if (!hidden) CraftButton(e);

        if (!(e is CraftingStation))
        {
            Section(L10n.Get("guide.station"));
            if (e.station == null) Paragraph(L10n.Get("guide.no_station"), Muted);
            else
            {
                bool stUnlocked = IsUnlocked(e.station);
                var st = e.station;
                LinkRow(IconOf(st), DisplayName(st, stUnlocked) + (stUnlocked ? "" : "  <color=#9E9EA8>(" + L10n.Get("guide.status.locked") + ")</color>"),
                        stUnlocked ? null : lockIcon, () => Select(st));
            }
        }
        else
        {
            Section(L10n.Get("guide.unlocks"));
            var made = GuideLibrary.MadeAt((CraftingStation)e);
            if (made.Count == 0) Paragraph(L10n.Get("guide.unlocks_none"), Muted);
            foreach (var m in made)
            {
                var target = m;
                bool u = IsUnlocked(m);
                LinkRow(IconOf(m), DisplayName(m, u), u ? null : lockIcon, () => Select(target));
            }
        }

        Section(L10n.Get("guide.unlock_conditions"));
        var researchNode = ResearchManager.NodeFor(e);
        if (researchNode != null)
            RequirementRow(string.Format(L10n.Get("guide.req.research"), researchNode.Name), ResearchManager.Instance != null && ResearchManager.Instance.IsDone(researchNode));
        if (e.startsUnlocked) { if (researchNode == null) RequirementRow(L10n.Get("guide.starts_unlocked"), true); }
        else
        {
            if (e.requirements != null)
                foreach (var req in e.requirements) RequirementRow(RequirementText(req), GuideProgress.Instance != null && GuideProgress.Instance.IsMet(req));
            if (e.requirements == null || e.requirements.Length == 0) RequirementRow(L10n.Get("guide.req.progress"), unlocked);
            if (!string.IsNullOrEmpty(e.lockedHint) && !unlocked) Paragraph("<i>" + e.lockedHint + "</i>", Researchable);
        }
        if (detailScroll != null) { Canvas.ForceUpdateCanvases(); detailScroll.verticalNormalizedPosition = 1f; }
    }

    // ---- crafting ------------------------------------------------------------------------------------------

    // "Craft" for recipes, "Build" for stations; greyed out with the reason when it isn't possible.
    void CraftButton(GuideEntry e)
    {
        if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInteractor>()?.Inventory;
        if (playerInventory == null) return;
        var node = ResearchManager.NodeFor(e);
        if (node != null && ResearchManager.Instance != null && !ResearchManager.Instance.IsDone(node))
        {
            // locked behind the research tree: a button that opens the tree on that node
            var sp = NewRect("Space", detailContent); Layout(sp, 6f);
            var rrow = Row(detailContent, 58f, new Color(0.08f, 0.2f, 0.26f, 0.97f), () =>
            {
                var research = FindAnyObjectByType<ResearchUI>();
                if (research == null) return;
                SetOpen(false);
                research.Open(node);
            });
            var rf = NewRect("Frame", rrow); Stretch(rf, 0f, 0f, 0f, 0f);
            Sliced(rf, frameSprite, Active, 1.6f);
            var rl = Label(rrow, L10n.Get("guide.open_research").ToUpper(L10nCulture()), 19f, Active, FontStyles.Bold, TextAlignmentOptions.Center);
            rl.characterSpacing = 3f;
            Stretch(rl.rectTransform, 0f, 0f, 0f, 0f);
            Paragraph(string.Format(L10n.Get("guide.needs_research"), node.Name), Researchable);
            return;
        }
        var res = Crafting.Check(e, playerInventory);
        if (res == Crafting.Result.NotCraftable || res == Crafting.Result.NoOutput) return;
        if (!string.IsNullOrEmpty(craftMessage)) Paragraph(craftMessage, Good);
        if (res == Crafting.Result.AlreadyBuilt) { RequirementRow(L10n.Get("guide.built"), true); return; }

        bool research = res == Crafting.Result.NeedsResearch || res == Crafting.Result.NoUplink;
        bool ok = res == Crafting.Result.Ok || res == Crafting.Result.NeedsResearch;
        var spacer = NewRect("Space", detailContent); Layout(spacer, 6f);
        System.Action click = !ok ? (System.Action)null : research ? () => DoResearch((TerraformingTech)e) : () => DoCraft(e);
        var row = Row(detailContent, 58f, ok ? new Color(0.55f, 0.27f, 0.12f, 0.97f) : CardBack, click);
        var f = NewRect("Frame", row); Stretch(f, 0f, 0f, 0f, 0f);
        Sliced(f, frameSprite, ok ? Ember : new Color(LockedColor.r, LockedColor.g, LockedColor.b, 0.4f), 1.6f);
        var label = Label(row, L10n.Get(research ? "guide.research" : e is CraftingStation ? "guide.build" : "guide.craft").ToUpper(L10nCulture()), 21f,
                          ok ? Sand : LockedColor, FontStyles.Bold, TextAlignmentOptions.Center);
        label.characterSpacing = 4f;
        Stretch(label.rectTransform, 0f, 0f, 0f, 0f);
        if (!ok) Paragraph(CantCraftText(res, e), Bad);
    }

    void DoResearch(TerraformingTech t)
    {
        bool ok = Crafting.Research(t, playerInventory) == Crafting.Result.Ok;
        Sfx.Play2D(ok ? Sfx.Craft : Sfx.Error);
        if (ok)
            craftMessage = string.Format(L10n.Get("guide.researched"), t.Name);
        Refresh();
    }

    void DoCraft(GuideEntry e)
    {
        var res = Crafting.Craft(e, playerInventory);
        Sfx.Play2D(res == Crafting.Result.Ok ? Sfx.Craft : Sfx.Error);
        if (res == Crafting.Result.Ok)
            craftMessage = e is Recipe r
                ? string.Format(L10n.Get("guide.crafted"), r.outputItem.DisplayName + (r.outputAmount > 1 ? " x" + r.outputAmount : ""))
                : e is TerraformingTech t ? string.Format(L10n.Get("guide.machine_crafted"), t.machineItem.DisplayName)
                : string.Format(L10n.Get("guide.station_built"), e.Name);
        Refresh(); // amounts, lock states and the button change
    }

    string CantCraftText(Crafting.Result res, GuideEntry e)
    {
        switch (res)
        {
            case Crafting.Result.Locked: return L10n.Get("guide.cant.locked");
            case Crafting.Result.StationMissing: return string.Format(L10n.Get("guide.cant.station"), e.station != null ? e.station.Name : "?");
            case Crafting.Result.MissingMaterials: return L10n.Get("guide.cant.materials");
            case Crafting.Result.NoSpace: return L10n.Get("guide.cant.space");
            case Crafting.Result.NoUplink: return L10n.Get("guide.cant.uplink");
            default: return "";
        }
    }

    // ---- texts ---------------------------------------------------------------------------------------------

    bool IsUnlocked(GuideEntry e) => GuideProgress.Instance == null ? e.startsUnlocked : GuideProgress.Instance.IsUnlocked(e);

    string DisplayName(GuideEntry e, bool unlocked) => !unlocked && e.hideNameWhenLocked ? L10n.Get("guide.hidden_name") : e.Name;

    string Subtitle(GuideEntry e)
    {
        if (e is CraftingStation st) return L10n.Get("guide.unlocks") + ": " + GuideLibrary.MadeAt(st).Count;
        if (e.station != null) return L10n.Get("guide.station_short") + ": " + DisplayName(e.station, IsUnlocked(e.station));
        return L10n.Get("guide.no_station_short");
    }

    string CategoryName(GuideEntry e)
    {
        int tb = (int)e.Tab, sc = e.SubCategory;
        return L10n.Get(GuideLibrary.SubCategoryKeys[tb][Mathf.Clamp(sc, 0, GuideLibrary.SubCategoryKeys[tb].Length - 1)]);
    }

    (string, Color) StatusOf(GuideEntry e)
    {
        if (e is TerraformingTech tech)
        {
            var s = GuideProgress.Instance != null ? GuideProgress.Instance.Status(tech) : (tech.startsUnlocked ? GuideProgress.TechStatus.Researchable : GuideProgress.TechStatus.Locked);
            switch (s)
            {
                case GuideProgress.TechStatus.Active: return (L10n.Get("guide.status.active"), Active);
                case GuideProgress.TechStatus.Craftable: return (L10n.Get("guide.status.craftable"), Good);
                case GuideProgress.TechStatus.Researchable: return (L10n.Get("guide.status.researchable"), Researchable);
                default: return (L10n.Get("guide.status.locked"), LockedColor);
            }
        }
        return IsUnlocked(e) ? (L10n.Get("guide.status.unlocked"), Good) : (L10n.Get("guide.status.locked"), LockedColor);
    }

    string RequirementText(UnlockRequirement r)
    {
        switch (r.kind)
        {
            case UnlockRequirement.Kind.TechLevel:
                return string.Format(L10n.Get("guide.req.tech_level"), r.techLevel, GuideProgress.Instance != null ? GuideProgress.Instance.TechLevel : 0);
            case UnlockRequirement.Kind.EntryUnlocked:
                return string.Format(L10n.Get("guide.req.entry"), r.entry != null ? DisplayName(r.entry, IsUnlocked(r.entry)) : "?");
            case UnlockRequirement.Kind.StationBuilt:
                return string.Format(L10n.Get("guide.req.built"), r.entry != null ? DisplayName(r.entry, IsUnlocked(r.entry)) : "?");
            default:
                string stat = L10n.Get("guide.stat." + r.stat.ToString().ToLowerInvariant());
                var now = GuideProgress.PlanetValue(r.stat);
                return string.Format(L10n.Get("guide.req.planet"), stat, r.minValue.ToString("0.##")) + "  <color=#B8AFA6>(" +
                       (now.HasValue ? string.Format(L10n.Get("guide.current_value"), now.Value.ToString("0.##")) : L10n.Get("guide.not_measured")) + ")</color>";
        }
    }

    static System.Globalization.CultureInfo L10nCulture()
    {
        try { var l = L10n.Current; if (l != null && l.Identifier.CultureInfo != null) return l.Identifier.CultureInfo; } catch (System.Exception) { }
        return System.Globalization.CultureInfo.InvariantCulture;
    }

    Sprite IconOf(GuideEntry e) => e.DisplayIcon != null ? e.DisplayIcon : CategoryIcon(e is CraftingStation ? GuideTab.Stations : e.Tab, e.SubCategory);

    Sprite CategoryIcon(GuideTab tb, int i)
    {
        var arr = tb == GuideTab.Crafting ? craftingIcons : tb == GuideTab.Stations ? stationIcons : terraformIcons;
        return arr != null && i >= 0 && i < arr.Length && arr[i] != null ? arr[i] : diamondIcon;
    }

    // ---- page pieces ---------------------------------------------------------------------------------------

    void Section(string title)
    {
        var rt = NewRect("Section", detailContent);
        Layout(rt, 40f);
        var t = Label(rt, title.ToUpper(L10nCulture()), 14f, Ember, FontStyles.Bold, TextAlignmentOptions.BottomLeft);
        t.characterSpacing = 3f;
        Stretch(t.rectTransform, 0f, 0f, 0f, 8f);
        var line = NewRect("Line", rt);
        line.anchorMin = new Vector2(0f, 0f); line.anchorMax = new Vector2(1f, 0f); line.pivot = new Vector2(0.5f, 0f);
        line.sizeDelta = new Vector2(0f, 1.5f); line.anchoredPosition = new Vector2(0f, 2f);
        NewImage(line, null, new Color(Ember.r, Ember.g, Ember.b, 0.35f));
    }

    void Paragraph(string text, Color color)
    {
        var t = Label(detailContent, text, 16f, color, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        t.textWrappingMode = TextWrappingModes.Normal;
        var le = t.gameObject.AddComponent<LayoutElement>();
        le.flexibleWidth = 1f;
    }

    void IngredientRow(Ingredient ing)
    {
        var row = Row(detailContent, 50f, CardBack, null);
        var icon = Icon(row, ing.item != null ? ing.item.icon : diamondIcon, 38f, Color.white);
        Place(icon.rectTransform, 10f, 0f, 38f, 38f, left: true);
        string name = ing.item != null ? ing.item.DisplayName : "?";
        var n = Label(row, $"{name}  <color=#F9A050><b>x{Mathf.Max(1, ing.amount)}</b></color>", 16.5f, TextMain, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(n.rectTransform, 60f, 0f, 160f, 0f);
        int have = GuideLibrary.Owned(playerInventory, ing.item);
        bool ok = have >= Mathf.Max(1, ing.amount);
        var h = Label(row, string.Format(L10n.Get("guide.you_have"), have, Mathf.Max(1, ing.amount)), 14f, ok ? Good : Bad, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        Stretch(h.rectTransform, 0f, 0f, 14f, 0f, rightOnly: 150f);
    }

    void LinkRow(Sprite iconSprite, string text, Sprite badge, System.Action onClick)
    {
        var row = Row(detailContent, 50f, CardBack, onClick);
        var icon = Icon(row, iconSprite != null ? iconSprite : diamondIcon, 38f, Color.white);
        Place(icon.rectTransform, 10f, 0f, 38f, 38f, left: true);
        if (badge != null) { var b = Icon(row, badge, 18f, LockedColor); Place(b.rectTransform, 40f, -12f, 18f, 18f, left: true); }
        var n = Label(row, text, 16.5f, TextMain, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        Stretch(n.rectTransform, 60f, 0f, 40f, 0f);
        if (onClick != null)
        {
            var arrow = Label(row, ">", 18f, Ember, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            Stretch(arrow.rectTransform, 0f, 0f, 14f, 0f, rightOnly: 24f);
        }
    }

    // A condition line with a green (met) or red (not met) marker; wraps to several lines if needed.
    void RequirementRow(string text, bool met)
    {
        var row = NewRect("Requirement", detailContent);
        var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 10f; h.childAlignment = TextAnchor.UpperLeft; h.padding = new RectOffset(4, 0, 4, 2);
        h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = false;
        var dotHolder = NewRect("Marker", row);
        var dle = dotHolder.gameObject.AddComponent<LayoutElement>();
        dle.minWidth = dle.preferredWidth = 12f; dle.minHeight = dle.preferredHeight = 18f;
        var dot = Icon(dotHolder, diamondIcon, 12f, met ? Good : Bad);
        dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        dot.rectTransform.anchoredPosition = Vector2.zero;
        var t = Label(row, text, 15.5f, met ? Good : TextMain, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        t.textWrappingMode = TextWrappingModes.Normal;
        t.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
    }

    // ---- small UI helpers ----------------------------------------------------------------------------------

    static void Clear(RectTransform rt)
    {
        if (rt == null) return;
        for (int i = rt.childCount - 1; i >= 0; i--) Destroy(rt.GetChild(i).gameObject);
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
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

    Image Sliced(RectTransform rt, Sprite sprite, Color color, float ppu)
    {
        var img = NewImage(rt, sprite, color);
        img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = ppu;
        return img;
    }

    void Frame(RectTransform parent, Color color)
    {
        var f = NewRect("Frame", parent);
        Stretch(f, 0f, 0f, 0f, 0f);
        Sliced(f, frameSprite, color, 1.6f);
    }

    Image Icon(RectTransform parent, Sprite sprite, float size, Color color)
    {
        var rt = NewRect("Icon", parent);
        rt.sizeDelta = new Vector2(size, size);
        var img = NewImage(rt, sprite, color);
        img.preserveAspect = true;
        return img;
    }

    static TextMeshProUGUI Label(RectTransform parent, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style; t.alignment = align;
        t.raycastTarget = false; t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate;
        return t;
    }

    // A card / row with a sliced background; clickable when onClick is given.
    RectTransform Row(RectTransform parent, float height, Color back, System.Action onClick)
    {
        var rt = NewRect("Row", parent);
        Layout(rt, height);
        var bg = Sliced(rt, panelSprite, back, 1.6f);
        if (onClick != null)
        {
            bg.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            var c = b.colors;
            c.normalColor = Color.white; c.highlightedColor = new Color(1.6f, 1.35f, 1.2f, 1f); c.pressedColor = new Color(1.9f, 1.5f, 1.2f, 1f);
            c.selectedColor = Color.white; c.colorMultiplier = 2f; c.fadeDuration = 0.06f;
            b.colors = c;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => onClick());
        }
        return rt;
    }

    static void Layout(RectTransform rt, float height)
    {
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = height;
        le.flexibleWidth = 1f;
    }

    Graphic Chip(RectTransform parent, string text, Color color)
    {
        var rt = NewRect("Status", parent);
        var bg = Sliced(rt, panelSprite, new Color(color.r * 0.25f, color.g * 0.25f, color.b * 0.25f, 0.95f), 3f);
        var f = NewRect("Frame", rt); Stretch(f, 0f, 0f, 0f, 0f);
        Sliced(f, frameSprite, color, 3f);
        var t = Label(rt, text.ToUpper(L10nCulture()), 12.5f, color, FontStyles.Bold, TextAlignmentOptions.Center);
        t.characterSpacing = 2f;
        Stretch(t.rectTransform, 0f, 0f, 0f, 0f);
        float w = t.GetPreferredValues(t.text).x + 24f;
        rt.sizeDelta = new Vector2(Mathf.Max(70f, w), 26f);
        return bg;
    }

    static void Stretch(RectTransform rt, float left, float top, float right, float bottom, float rightOnly = -1f)
    {
        if (rightOnly > 0f)
        {
            rt.anchorMin = new Vector2(1f, 0f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(rightOnly, -(top + bottom)); rt.anchoredPosition = new Vector2(-right, (bottom - top) * 0.5f);
            return;
        }
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
    }

    static void Place(RectTransform rt, float x, float y, float w, float h, bool left)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f); rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(w, h); rt.anchoredPosition = new Vector2(x, y);
    }

    static void Center(RectTransform rt, float size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size); rt.anchoredPosition = Vector2.zero;
    }
}

