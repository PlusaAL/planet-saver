using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

/// <summary>
/// The settings panel's "Controls" and "Keys" tabs, added at runtime by <see cref="SettingsPanel"/> (so the main menu
/// and the pause menu get them without rebuilding either scene). They are made by cloning the panel's own tab button,
/// page, slider row and selector row, so they look exactly like the other tabs.
/// - Controls: mouse sensitivity, invert Y, quest panel on/off, light pillars on/off (all in <see cref="GameSettings"/>),
///   key tutorial in the next new game on/off (<see cref="KeyTutorial"/>).
/// - Keys: every gameplay key with its current binding; click a key, press the new one (Esc cancels). Overrides are
///   saved by <see cref="GameSettings.SaveBindings"/>; "Reset" restores the defaults. Mouse look and Esc are fixed.
/// </summary>
public class SettingsControls : MonoBehaviour
{
    // (action, composite part or null, label key, Turkish fallback)
    static readonly (string action, string part, string key, string tr)[] KeyList =
    {
        ("Move", "up", "keys.move_up", "İleri"),
        ("Move", "down", "keys.move_down", "Geri"),
        ("Move", "left", "keys.move_left", "Sol"),
        ("Move", "right", "keys.move_right", "Sağ"),
        ("Sprint", null, "keys.sprint", "Koş"),
        ("Jump", null, "keys.jump", "Zıpla"),
        ("Interact", null, "keys.interact", "Etkileşim (topla, aç)"),
        ("Inventory", null, "keys.inventory", "Envanter"),
        ("Guide", null, "keys.guide", "Teknoloji rehberi"),
        ("Research", null, "keys.research", "Araştırma ağacı"),
        ("Map", null, "keys.map", "Bölge haritası"),
        ("Quest", null, "keys.quest", "Görev paneli"),
        ("Journal", null, "keys.journal", "Görevler ve başarımlar"),
        ("Chat", null, "keys.chat", "Sohbet"),
        ("ToggleView", null, "keys.view", "Kamera (1. / 3. şahıs)"),
    };

    class KeyRow
    {
        public string labelKey, fallback;
        public InputAction action;
        public int binding;
        public TMP_Text label, key;
        public Image bg;
    }

    SettingsPanel panel;
    Slider sensitivity;
    TMP_Text sensitivityValue;
    OptionSelector invertY, questPanel, beacons, fps, tutorial;
    readonly List<KeyRow> keyRows = new List<KeyRow>();
    TMP_Text keysNote, resetLabel;
    InputActionRebindingExtensions.RebindingOperation rebind;
    KeyRow rebinding;
    bool refreshing;

    /// <summary>Adds the two tabs to <paramref name="settings"/>. Returns the new tab buttons, labels and pages to append.</summary>
    public static void Attach(SettingsPanel settings, Button lastTab, GameObject audioPage, Slider templateSlider, OptionSelector templateSelector,
        List<Button> tabs, List<TMP_Text> labels, List<GameObject> pages)
    {
        var c = settings.gameObject.AddComponent<SettingsControls>();
        c.panel = settings;
        // rows built here use the panel's rounded sprite
        var rowImage = templateSlider.transform.parent.GetComponent<Image>();
        if (rowImage != null) MenuKit.SetSprite(rowImage.sprite);

        // narrower tabs so six fit in the bar
        foreach (var le in lastTab.transform.parent.GetComponentsInChildren<LayoutElement>(true))
            if (le.GetComponent<Button>() != null) { le.preferredWidth = le.minWidth = 146f; }

        var controlsTab = CloneTab(lastTab, "tab.controls", out var controlsLabel);
        var keysTab = CloneTab(controlsTab, "tab.keys", out var keysLabel);
        tabs.Add(controlsTab); labels.Add(controlsLabel);
        tabs.Add(keysTab); labels.Add(keysLabel);

        var controlsPage = EmptyPage(audioPage, "ControlsPage");
        c.BuildControls(controlsPage.transform, templateSlider, templateSelector);
        var keysPage = EmptyPage(audioPage, "KeysPage");
        c.BuildKeys(keysPage.transform);
        pages.Add(controlsPage); pages.Add(keysPage);
        controlsPage.SetActive(false); keysPage.SetActive(false);
    }

    static Button CloneTab(Button source, string key, out TMP_Text label)
    {
        var go = Instantiate(source.gameObject, source.transform.parent);
        go.name = "Tab_" + key;
        go.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
        var b = go.GetComponent<Button>();
        b.onClick = new Button.ButtonClickedEvent();
        label = go.GetComponentInChildren<TMP_Text>(true);
        var loc = label.GetComponent<LocalizeStringEvent>();
        if (loc != null) { loc.StringReference = new LocalizedString(L10n.Table, key); loc.RefreshString(); }
        return b;
    }

    static GameObject EmptyPage(GameObject template, string name)
    {
        var page = Instantiate(template, template.transform.parent);
        page.name = name;
        for (int i = page.transform.childCount - 1; i >= 0; i--) DestroyImmediate(page.transform.GetChild(i).gameObject);
        return page;
    }

    static void SetLabel(GameObject row, string key)
    {
        var label = row.transform.Find("Label");
        if (label == null) return;
        var loc = label.GetComponent<LocalizeStringEvent>();
        if (loc != null) { loc.StringReference = new LocalizedString(L10n.Table, key); loc.RefreshString(); }
    }

    // ---- Controls tab ----------------------------------------------------------------------------------------

    void BuildControls(Transform page, Slider templateSlider, OptionSelector templateSelector)
    {
        var sRow = Instantiate(templateSlider.transform.parent.gameObject, page);
        sRow.name = "Row_controls.sensitivity";
        SetLabel(sRow, "controls.sensitivity");
        sensitivity = sRow.GetComponentInChildren<Slider>(true);
        sensitivity.onValueChanged = new Slider.SliderEvent();
        sensitivity.minValue = GameSettings.MinSensitivity; sensitivity.maxValue = GameSettings.MaxSensitivity;
        var value = sRow.transform.Find("Value");
        sensitivityValue = value != null ? value.GetComponent<TMP_Text>() : null;
        sensitivity.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetMouseSensitivity(v); UpdateSensitivityLabel(); });

        invertY = SelectorRow(page, templateSelector, "controls.invert_y", i => GameSettings.SetInvertY(i == 1));
        questPanel = SelectorRow(page, templateSelector, "controls.quest_panel", i => GameSettings.SetShowQuestPanel(i == 1));
        beacons = SelectorRow(page, templateSelector, "controls.beacons", i => GameSettings.SetShowRegionBeacons(i == 1));
        fps = SelectorRow(page, templateSelector, "controls.show_fps", i => GameSettings.SetShowFps(i == 1));
        // On = the key tutorial shows again in the next new game
        tutorial = SelectorRow(page, templateSelector, "controls.tutorial", i =>
        {
            if (i == 1) KeyTutorial.ResetSeen(); else { PlayerPrefs.SetInt("tutorial.done", 1); PlayerPrefs.Save(); }
        });
    }

    OptionSelector SelectorRow(Transform page, OptionSelector template, string key, System.Action<int> changed)
    {
        var row = Instantiate(template.transform.parent.gameObject, page);
        row.name = "Row_" + key;
        SetLabel(row, key);
        var sel = row.GetComponentInChildren<OptionSelector>(true);
        sel.interactable = true;
        sel.ValueChanged += i => { if (!refreshing) changed(i); };
        return sel;
    }

    void UpdateSensitivityLabel()
    {
        if (sensitivityValue != null) sensitivityValue.text = sensitivity.value.ToString("0.00") + "×";
    }

    // ---- Keys tab --------------------------------------------------------------------------------------------

    void BuildKeys(Transform page)
    {
        var actions = InputSystem.actions;

        // scrolling list of keys
        var area = MenuKit.Rect("KeyList", page);
        var areaLe = area.gameObject.AddComponent<LayoutElement>();
        areaLe.flexibleHeight = 1f; areaLe.minHeight = 300f;
        var scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30f;
        var viewport = MenuKit.Rect("Viewport", area); MenuKit.Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        var hit = viewport.gameObject.AddComponent<Image>(); hit.color = new Color(0f, 0f, 0f, 0.001f); // lets the wheel scroll between rows
        var content = MenuKit.Rect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 6f; vl.childControlWidth = true; vl.childControlHeight = true; vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(0, 14, 0, 0);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport; scroll.content = content;

        foreach (var (actionName, part, key, tr) in KeyList)
        {
            var action = actions != null ? actions.FindAction("Player/" + actionName, false) : null;
            if (action == null) continue;
            int index = KeyboardBinding(action, part);
            if (index < 0) continue;
            var row = MenuKit.Rect("Key_" + actionName + (part ?? ""), content);
            var le = row.gameObject.AddComponent<LayoutElement>(); le.preferredHeight = le.minHeight = 48f;
            var bg = MenuKit.Panel(row, MenuKit.RowBg);
            var labelRt = MenuKit.Rect("Label", row);
            labelRt.anchorMin = Vector2.zero; labelRt.anchorMax = new Vector2(0.62f, 1f); labelRt.offsetMin = new Vector2(22f, 0f); labelRt.offsetMax = Vector2.zero;
            var label = MenuKit.Text(labelRt, tr, 20f, MenuKit.TextMain, TextAlignmentOptions.MidlineLeft);
            var btnRt = MenuKit.Rect("Key", row);
            btnRt.anchorMin = btnRt.anchorMax = btnRt.pivot = new Vector2(1f, 0.5f);
            btnRt.sizeDelta = new Vector2(230f, 38f); btnRt.anchoredPosition = new Vector2(-8f, 0f);
            var r = new KeyRow { labelKey = key, fallback = tr, action = action, binding = index, label = label, bg = bg };
            MenuKit.Button(btnRt, "-", false, () => StartRebind(r), 19f);
            r.key = btnRt.GetComponentInChildren<TMP_Text>();
            keyRows.Add(r);
        }

        // footer: what can't be changed + reset
        var footer = MenuKit.Rect("Footer", page);
        var fle = footer.gameObject.AddComponent<LayoutElement>(); fle.preferredHeight = fle.minHeight = 46f;
        var noteRt = MenuKit.Rect("Note", footer);
        noteRt.anchorMin = Vector2.zero; noteRt.anchorMax = new Vector2(0.66f, 1f); noteRt.offsetMin = new Vector2(4f, 0f); noteRt.offsetMax = Vector2.zero;
        keysNote = MenuKit.Text(noteRt, "", 16f, MenuKit.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Italic);
        keysNote.textWrappingMode = TextWrappingModes.Normal;
        var resetRt = MenuKit.Rect("Reset", footer);
        resetRt.anchorMin = resetRt.anchorMax = resetRt.pivot = new Vector2(1f, 0.5f);
        resetRt.sizeDelta = new Vector2(250f, 42f); resetRt.anchoredPosition = new Vector2(-8f, 0f);
        MenuKit.Button(resetRt, "", true, ResetKeys, 18f);
        resetLabel = resetRt.GetComponentInChildren<TMP_Text>();
    }

    // The first keyboard binding of the action (or of the composite part, e.g. Move/up = W).
    static int KeyboardBinding(InputAction action, string part)
    {
        var b = action.bindings;
        for (int i = 0; i < b.Count; i++)
        {
            if (b[i].isComposite) continue;
            if (part != null && (!b[i].isPartOfComposite || !string.Equals(b[i].name, part, System.StringComparison.OrdinalIgnoreCase))) continue;
            if (part == null && b[i].isPartOfComposite) continue;
            if (b[i].effectivePath.StartsWith("<Keyboard>")) return i;
        }
        return -1;
    }

    void StartRebind(KeyRow row)
    {
        if (rebind != null) CancelRebind();
        rebinding = row;
        row.key.text = T("keys.press", "Bir tuşa bas… (Esc: vazgeç)");
        bool wasEnabled = row.action.enabled;
        row.action.Disable();
        rebind = row.action.PerformInteractiveRebinding(row.binding)
            .WithControlsHavingToMatchPath("<Keyboard>")
            .WithCancelingThrough("<Keyboard>/escape")
            .OnMatchWaitForAnother(0.08f)
            .OnCancel(op => { MenuKit.UseCancel(); FinishRebind(wasEnabled, false); })
            .OnComplete(op => FinishRebind(wasEnabled, true))
            .Start();
    }

    void FinishRebind(bool reenable, bool changed)
    {
        var row = rebinding;
        rebind?.Dispose();
        rebind = null; rebinding = null;
        if (row != null && reenable) row.action.Enable();
        if (changed) GameSettings.SaveBindings();
        RefreshKeys();
    }

    void CancelRebind() { if (rebind != null) rebind.Cancel(); }

    void ResetKeys()
    {
        CancelRebind();
        InputSystem.actions?.RemoveAllBindingOverrides();
        GameSettings.SaveBindings();
        RefreshKeys();
    }

    void Update()
    {
        // Esc ends the key prompt, not the settings page
        if (rebind != null) MenuKit.UseCancel();
    }

    void OnDisable() => CancelRebind();

    // ---- refresh ----------------------------------------------------------------------------------------------

    /// <summary>Pulls the current values and texts in (called by the panel with its own refresh).</summary>
    public void Refresh()
    {
        if (sensitivity == null) return;
        refreshing = true;
        string off = L10n.Get("common.off"), on = L10n.Get("common.on");
        sensitivity.SetValueWithoutNotify(GameSettings.MouseSensitivity);
        UpdateSensitivityLabel();
        invertY.SetOptions(new[] { off, on }, GameSettings.InvertY ? 1 : 0);
        questPanel.SetOptions(new[] { off, on }, GameSettings.ShowQuestPanel ? 1 : 0);
        beacons.SetOptions(new[] { off, on }, GameSettings.ShowRegionBeacons ? 1 : 0);
        fps.SetOptions(new[] { off, on }, GameSettings.ShowFps ? 1 : 0);
        tutorial.SetOptions(new[] { off, on }, PlayerPrefs.GetInt("tutorial.done", 0) == 1 ? 0 : 1);
        refreshing = false;
        RefreshKeys();
    }

    void RefreshKeys()
    {
        // keys used twice are shown in red
        var used = new Dictionary<string, int>();
        foreach (var r in keyRows)
        {
            string path = r.action.bindings[r.binding].effectivePath;
            used[path] = used.TryGetValue(path, out int n) ? n + 1 : 1;
        }
        foreach (var r in keyRows)
        {
            r.label.text = T(r.labelKey, r.fallback);
            if (r == rebinding) continue;
            string shown = r.action.GetBindingDisplayString(r.binding);
            bool clash = used[r.action.bindings[r.binding].effectivePath] > 1;
            r.key.text = string.IsNullOrEmpty(shown) ? "-" : shown.ToUpperInvariant();
            r.key.color = clash ? MenuKit.Danger : MenuKit.TextMain;
        }
        if (keysNote != null) keysNote.text = T("keys.fixed_note", "Fare: etrafa bakma · Esc: menü (değiştirilemez). Kırmızı tuşlar iki işe atanmış.");
        if (resetLabel != null) resetLabel.text = T("keys.reset", "Varsayılana Döndür");
    }

    static string T(string key, string fallback) => MachineText.Get(key, fallback);
}
