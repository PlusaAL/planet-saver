using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The save slot screen, built in code. Save mode (pause menu > Save Game): pick a slot, name the save, save.
/// Load mode (main menu > Continue, pause menu > Load Game): pick a filled slot to continue from it.
/// Every slot shows its name, the date and time it was saved, play time and where the player was.
/// Esc / back closes the open dialog first, then the screen.
/// </summary>
public class SaveSlotsPanel : MonoBehaviour
{
    public enum Mode { Save, Load }

    Mode mode;
    Action onClosed;
    Action<int> onLoad;

    RectTransform list;
    CanvasGroup group;
    RectTransform dialog;              // name / delete dialog (one at a time)
    TMP_InputField nameInput;
    TextMeshProUGUI toast;
    float toastUntil;
    int dialogSlot = -1;
    InputAction cancelAction;

    public bool IsOpen => gameObject.activeSelf;

    /// <summary>Builds the screen on its own canvas (closed). Show it with <see cref="Open"/>.</summary>
    public static SaveSlotsPanel Create(int sortingOrder)
    {
        var canvas = MenuKit.NewCanvas("[SaveSlots]", sortingOrder);
        var panel = canvas.gameObject.AddComponent<SaveSlotsPanel>();
        panel.Build();
        canvas.gameObject.SetActive(false);
        return panel;
    }

    /// <param name="loadSlot">Load mode: called with the chosen slot.</param>
    /// <param name="closed">Called when the screen closes without loading.</param>
    public void Open(Mode m, Action<int> loadSlot, Action closed)
    {
        mode = m; onLoad = loadSlot; onClosed = closed;
        gameObject.SetActive(true);
        CloseDialog();
        Refresh();
        toastUntil = 0f;
    }

    public void Close()
    {
        if (!IsOpen) return;
        CloseDialog();
        gameObject.SetActive(false);
        onClosed?.Invoke();
    }

    void Awake()
    {
        cancelAction = InputSystem.actions != null ? InputSystem.actions.FindAction("UI/Cancel", false) : null;
    }

    void OnEnable() => cancelAction?.Enable();

    void Update()
    {
        if (toast != null) toast.alpha = Mathf.Clamp01((toastUntil - Time.unscaledTime) / 0.4f);
        if (cancelAction == null || !cancelAction.WasPressedThisFrame() || !MenuKit.CancelFree) return;
        MenuKit.UseCancel();
        if (dialog != null) CloseDialog();
        else Close();
    }

    // ---- layout --------------------------------------------------------------------------------------------

    TextMeshProUGUI title;

    void Build()
    {
        var root = (RectTransform)transform;
        var dim = MenuKit.Rect("Dim", root); MenuKit.Stretch(dim);
        MenuKit.Fill(dim, new Color(0.03f, 0.015f, 0.01f, 0.78f), true);

        var card = MenuKit.Rect("Card", root);
        MenuKit.Center(card, 980f, 860f);
        MenuKit.Panel(card, MenuKit.Card, true);
        group = card.gameObject.AddComponent<CanvasGroup>();

        var accent = MenuKit.Rect("Accent", card);
        accent.anchorMin = new Vector2(0f, 1f); accent.anchorMax = new Vector2(1f, 1f); accent.pivot = new Vector2(0.5f, 1f);
        accent.sizeDelta = new Vector2(-80f, 3f); accent.anchoredPosition = new Vector2(0f, -96f);
        MenuKit.Fill(accent, new Color(MenuKit.Ember.r, MenuKit.Ember.g, MenuKit.Ember.b, 0.55f));

        var titleRt = MenuKit.Rect("Title", card);
        titleRt.anchorMin = new Vector2(0f, 1f); titleRt.anchorMax = new Vector2(1f, 1f); titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.sizeDelta = new Vector2(-80f, 60f); titleRt.anchoredPosition = new Vector2(0f, -30f);
        title = MenuKit.Text(titleRt, "", 40f, MenuKit.TextMain);
        title.characterSpacing = 2f;

        list = MenuKit.Rect("Slots", card);
        MenuKit.Stretch(list, 40f, 120f, 40f, 110f);
        var v = list.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 10f; v.childControlHeight = true; v.childControlWidth = true; v.childForceExpandHeight = false; v.childForceExpandWidth = true;

        var back = MenuKit.Rect("Back", card);
        back.anchorMin = back.anchorMax = back.pivot = new Vector2(1f, 0f);
        back.sizeDelta = new Vector2(220f, 60f); back.anchoredPosition = new Vector2(-40f, 30f);
        MenuKit.Button(back, L10n.Get("common.back"), false, Close);

        var toastRt = MenuKit.Rect("Toast", card);
        toastRt.anchorMin = new Vector2(0f, 0f); toastRt.anchorMax = new Vector2(1f, 0f); toastRt.pivot = new Vector2(0f, 0f);
        toastRt.sizeDelta = new Vector2(-340f, 60f); toastRt.anchoredPosition = new Vector2(40f, 30f);
        toast = MenuKit.Text(toastRt, "", 22f, new Color(0.55f, 0.95f, 0.5f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        toast.alpha = 0f;
    }

    void Refresh()
    {
        title.text = L10n.Get(mode == Mode.Save ? "save.title_save" : "save.title_load");
        for (int i = list.childCount - 1; i >= 0; i--) Destroy(list.GetChild(i).gameObject);
        for (int slot = 0; slot < SaveSystem.SlotCount; slot++) SlotRow(slot, SaveSystem.Read(slot));
    }

    void SlotRow(int slot, SaveData data)
    {
        var row = MenuKit.Rect("Slot" + (slot + 1), list);
        var le = row.gameObject.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = 94f;
        bool filled = data != null;
        bool usable = mode == Mode.Save || filled;
        var b = MenuKit.Button(row, "", false, usable ? () => OnSlot(slot, data) : (Action)null);
        Destroy(row.GetComponentInChildren<TextMeshProUGUI>().gameObject); // the empty label
        b.interactable = usable;

        var num = MenuKit.Rect("Number", row);
        num.anchorMin = new Vector2(0f, 0f); num.anchorMax = new Vector2(0f, 1f); num.pivot = new Vector2(0f, 0.5f);
        num.sizeDelta = new Vector2(120f, 0f); num.anchoredPosition = new Vector2(22f, 0f);
        var numText = MenuKit.Text(num, string.Format(L10n.Get("save.slot"), slot + 1).ToUpper(Culture()), 16f, MenuKit.Ember, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        numText.characterSpacing = 3f;

        var nameRt = MenuKit.Rect("Name", row);
        if (!filled && mode == Mode.Load) MenuKit.Stretch(nameRt, 150f, 0f, 24f, 0f); // no details line: centre it
        else MenuKit.Stretch(nameRt, 150f, 14f, filled ? 90f : 24f, 44f);
        var nameText = MenuKit.Text(nameRt, filled ? data.name : L10n.Get("save.empty"), 27f,
            filled ? MenuKit.TextMain : new Color(MenuKit.TextMuted.r, MenuKit.TextMuted.g, MenuKit.TextMuted.b, 0.7f),
            TextAlignmentOptions.MidlineLeft, filled ? FontStyles.Bold : FontStyles.Italic);

        var detRt = MenuKit.Rect("Details", row);
        MenuKit.Stretch(detRt, 150f, 52f, filled ? 90f : 24f, 12f);
        string details = filled
            ? string.Format(L10n.Get("save.details"), data.SavedAt.ToString("dd.MM.yyyy  HH:mm", Culture()),
                SaveSystem.FormatPlayTime(data.gameTime), L10n.Get(data.player.inside ? "save.where_inside" : "save.where_outside"))
            : (mode == Mode.Save ? L10n.Get("save.empty_hint") : "");
        MenuKit.Text(detRt, details, 18f, MenuKit.TextMuted, TextAlignmentOptions.MidlineLeft);

        if (filled)
        {
            var del = MenuKit.Rect("Delete", row);
            del.anchorMin = del.anchorMax = del.pivot = new Vector2(1f, 0.5f);
            del.sizeDelta = new Vector2(56f, 56f); del.anchoredPosition = new Vector2(-20f, 0f);
            var db = MenuKit.Button(del, "×", false, () => AskDelete(slot, data), 24f);
            db.GetComponentInChildren<TextMeshProUGUI>().color = MenuKit.Danger;
        }
    }

    void OnSlot(int slot, SaveData data)
    {
        if (dialog != null) return;
        if (mode == Mode.Load) { if (data != null) onLoad?.Invoke(slot); return; }
        AskName(slot, data);
    }

    // ---- dialogs -------------------------------------------------------------------------------------------

    RectTransform NewDialog(string titleText, string message, float height)
    {
        CloseDialog();
        group.interactable = false;
        dialog = MenuKit.Rect("Dialog", transform);
        MenuKit.Stretch(dialog);
        MenuKit.Fill(dialog, new Color(0.03f, 0.015f, 0.01f, 0.6f), true);
        var card = MenuKit.Rect("Card", dialog);
        MenuKit.Center(card, 700f, height);
        MenuKit.Panel(card, new Color(0.13f, 0.085f, 0.065f, 0.99f), true);
        var t = MenuKit.Rect("Title", card);
        t.anchorMin = new Vector2(0f, 1f); t.anchorMax = new Vector2(1f, 1f); t.pivot = new Vector2(0.5f, 1f);
        t.sizeDelta = new Vector2(-70f, 50f); t.anchoredPosition = new Vector2(0f, -28f);
        MenuKit.Text(t, titleText, 32f, MenuKit.TextMain);
        if (!string.IsNullOrEmpty(message))
        {
            var m = MenuKit.Rect("Message", card);
            m.anchorMin = new Vector2(0f, 1f); m.anchorMax = new Vector2(1f, 1f); m.pivot = new Vector2(0.5f, 1f);
            m.sizeDelta = new Vector2(-70f, 60f); m.anchoredPosition = new Vector2(0f, -84f);
            var mt = MenuKit.Text(m, message, 19f, MenuKit.TextMuted, TextAlignmentOptions.TopLeft);
            mt.textWrappingMode = TextWrappingModes.Normal;
        }
        return card;
    }

    void DialogButtons(RectTransform card, string okText, bool okDanger, Action ok)
    {
        var okRt = MenuKit.Rect("Ok", card);
        okRt.anchorMin = okRt.anchorMax = okRt.pivot = new Vector2(1f, 0f);
        okRt.sizeDelta = new Vector2(210f, 58f); okRt.anchoredPosition = new Vector2(-35f, 30f);
        var okB = MenuKit.Button(okRt, okText, !okDanger, ok);
        if (okDanger) okB.GetComponentInChildren<TextMeshProUGUI>().color = MenuKit.Danger;
        var cancel = MenuKit.Rect("Cancel", card);
        cancel.anchorMin = cancel.anchorMax = cancel.pivot = new Vector2(1f, 0f);
        cancel.sizeDelta = new Vector2(190f, 58f); cancel.anchoredPosition = new Vector2(-260f, 30f);
        MenuKit.Button(cancel, L10n.Get("common.cancel"), false, CloseDialog);
    }

    void AskName(int slot, SaveData existing)
    {
        string warn = existing != null ? string.Format(L10n.Get("save.overwrite"), existing.name) : "";
        var card = NewDialog(L10n.Get("save.name_title"), warn, 300f); // (resets the dialog state)
        dialogSlot = slot;
        var field = MenuKit.Rect("Field", card);
        field.anchorMin = new Vector2(0f, 1f); field.anchorMax = new Vector2(1f, 1f); field.pivot = new Vector2(0.5f, 1f);
        field.sizeDelta = new Vector2(-70f, 62f); field.anchoredPosition = new Vector2(0f, existing != null ? -128f : -100f);
        nameInput = MenuKit.Input(field, L10n.Get("save.name_placeholder"), SaveSystem.MaxNameLength);
        nameInput.text = existing != null ? existing.name : string.Format(L10n.Get("save.default_name"), slot + 1);
        nameInput.onSubmit.AddListener(_ => ConfirmSave());
        DialogButtons(card, L10n.Get("save.confirm"), false, ConfirmSave);
        ((RectTransform)card).sizeDelta = new Vector2(700f, existing != null ? 300f : 270f);
        MenuKit.Select(nameInput.gameObject);
        nameInput.ActivateInputField();
        nameInput.selectionAnchorPosition = 0; nameInput.selectionFocusPosition = nameInput.text.Length;
    }

    void ConfirmSave()
    {
        if (dialogSlot < 0 || nameInput == null) return;
        string name = nameInput.text.Trim();
        if (name.Length == 0) name = string.Format(L10n.Get("save.default_name"), dialogSlot + 1);
        var data = SaveSystem.Capture(name);
        bool ok = data != null && SaveSystem.Write(dialogSlot, data);
        CloseDialog();
        Refresh();
        ShowToast(ok ? string.Format(L10n.Get("save.saved"), name) : L10n.Get("save.failed"), ok);
    }

    void AskDelete(int slot, SaveData data)
    {
        if (dialog != null) return;
        var card = NewDialog(string.Format(L10n.Get("save.delete_confirm"), data.name), "", 200f);
        dialogSlot = slot;
        DialogButtons(card, L10n.Get("common.delete"), true, () =>
        {
            SaveSystem.Delete(slot);
            CloseDialog();
            Refresh();
        });
    }

    void CloseDialog()
    {
        if (dialog != null) Destroy(dialog.gameObject);
        dialog = null;
        nameInput = null;
        dialogSlot = -1;
        if (group != null) group.interactable = true;
    }

    void ShowToast(string text, bool good)
    {
        toast.text = text;
        toast.color = good ? new Color(0.55f, 0.95f, 0.5f) : MenuKit.Danger;
        toastUntil = Time.unscaledTime + 2.5f;
    }

    static CultureInfo Culture()
    {
        try { return L10n.Current != null ? L10n.Current.Identifier.CultureInfo ?? CultureInfo.CurrentCulture : CultureInfo.CurrentCulture; }
        catch { return CultureInfo.CurrentCulture; }
    }
}
