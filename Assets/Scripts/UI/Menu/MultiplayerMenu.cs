using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Main menu > Multiplayer: the player's name, join a friend's world with an invite code, or open a new / saved
/// world to friends (up to 4 players). The menu button is a runtime clone of the Settings button (so the scene
/// needs no rebuild); the panel is built in code. After a failed join the game comes back here and shows why.
/// </summary>
public class MultiplayerMenu : MonoBehaviour
{
    CanvasGroup mainPanel;
    Canvas canvas;
    TMP_InputField nameInput, codeInput;
    TextMeshProUGUI status;
    Button loadButton;
    SaveSlotsPanel slots;
    InputAction cancelAction;
    bool leaving;

    public static bool IsOpen { get; private set; }

    /// <summary>Adds the Multiplayer button under Continue (cloned from <paramref name="template"/>).</summary>
    public static MultiplayerMenu Attach(Button template, CanvasGroup mainPanel)
    {
        if (template == null) return null;
        var go = Instantiate(template.gameObject, template.transform.parent, false);
        go.name = "MultiplayerButton";
        go.transform.SetSiblingIndex(template.transform.GetSiblingIndex());
        foreach (var le in go.GetComponentsInChildren<UnityEngine.Localization.Components.LocalizeStringEvent>(true)) Destroy(le);
        var label = go.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = L10n.Get("menu.multiplayer");
        var button = go.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();

        var menu = new GameObject("[MultiplayerMenu]").AddComponent<MultiplayerMenu>();
        menu.mainPanel = mainPanel;
        button.onClick.AddListener(menu.Open);
        if (!string.IsNullOrEmpty(NetSession.LastError))
        {
            menu.Open();
            menu.SetStatus(NetSession.LastError, true);
            NetSession.LastError = null;
        }
        return menu;
    }

    void Awake()
    {
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        IsOpen = false;
    }

    void OnEnable() => cancelAction?.Enable();
    void OnDestroy() { IsOpen = false; if (slots != null) Destroy(slots.gameObject); }

    void Update()
    {
        if (!IsOpen || leaving) return;
        if (slots != null && slots.IsOpen) return;
        if (cancelAction != null && cancelAction.WasPressedThisFrame() && MenuKit.CancelFree)
        {
            MenuKit.UseCancel();
            Close();
        }
    }

    public void Open()
    {
        if (leaving) return;
        if (canvas == null) Build();
        canvas.gameObject.SetActive(true);
        IsOpen = true;
        SetMain(false);
        nameInput.text = PlayerProfile.SavedName;
        loadButton.interactable = GameSession.HasSavedGame;
        SetStatus("", false);
        MenuKit.Select((nameInput.text.Length == 0 ? nameInput : codeInput).gameObject);
    }

    void Close()
    {
        if (canvas != null) canvas.gameObject.SetActive(false);
        IsOpen = false;
        SetMain(true);
    }

    void SetMain(bool on)
    {
        if (mainPanel == null) return;
        mainPanel.interactable = on;
        mainPanel.blocksRaycasts = on;
    }

    void SetStatus(string text, bool error)
    {
        if (status == null) return;
        status.text = text;
        status.color = error ? MenuKit.Danger : MenuKit.Sand;
    }

    bool TakeName()
    {
        string n = PlayerProfile.Clean(nameInput.text);
        if (!PlayerProfile.IsValid(n))
        {
            SetStatus(L10n.Get("mp.bad_name"), true);
            nameInput.ActivateInputField();
            return false;
        }
        PlayerProfile.Name = n;
        return true;
    }

    void OnJoin()
    {
        if (leaving || !TakeName()) return;
        string code = (codeInput.text ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) { SetStatus(L10n.Get("mp.need_code"), true); codeInput.ActivateInputField(); return; }
        leaving = true;
        SetStatus(L10n.Get("mp.connecting"), false);
        GameSession.JoinGame(code);
    }

    void OnHostNew()
    {
        if (leaving || !TakeName()) return;
        leaving = true;
        GameSession.HostNewGame();
    }

    void OnHostSaved()
    {
        if (leaving || !TakeName() || !GameSession.HasSavedGame) return;
        if (slots == null) slots = SaveSlotsPanel.Create(70);
        canvas.gameObject.SetActive(false);
        slots.Open(SaveSlotsPanel.Mode.Load, slot =>
        {
            leaving = true;
            slots.gameObject.SetActive(false);
            GameSession.HostSavedGame(slot);
        }, () =>
        {
            if (leaving) return;
            canvas.gameObject.SetActive(true);
            loadButton.interactable = GameSession.HasSavedGame;
        });
    }

    // ---- layout -------------------------------------------------------------------------------------------------

    void Build()
    {
        canvas = MenuKit.NewCanvas("Multiplayer", 60);
        canvas.transform.SetParent(transform, false);
        var root = (RectTransform)canvas.transform;

        var dim = MenuKit.Rect("Dim", root); MenuKit.Stretch(dim);
        MenuKit.Fill(dim, new Color(0.03f, 0.015f, 0.01f, 0.6f), true);

        var card = MenuKit.Rect("Card", root);
        MenuKit.Center(card, 700f, 720f);
        MenuKit.Panel(card, MenuKit.Card, true);

        var title = MenuKit.Text(Place(card, 0f, 28f, 620f, 56f), L10n.Get("mp.title"), 38f, MenuKit.TextMain, TextAlignmentOptions.Center);
        title.characterSpacing = 3f;
        MenuKit.Fill(Place(card, 0f, 92f, 220f, 3f), new Color(MenuKit.Ember.r, MenuKit.Ember.g, MenuKit.Ember.b, 0.7f));

        Label(card, 120f, L10n.Get("mp.name"));
        nameInput = MenuKit.Input(Place(card, 0f, 154f, 600f, 58f), PlayerProfile.DefaultName, PlayerProfile.MaxLength);

        Label(card, 236f, L10n.Get("mp.join_header"));
        codeInput = MenuKit.Input(Place(card, -100f, 270f, 400f, 62f), L10n.Get("mp.code_placeholder"), 12, 30f);
        codeInput.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
        codeInput.onValidateInput = (text, index, c) => char.ToUpperInvariant(c);
        codeInput.onSubmit.AddListener(_ => OnJoin());
        MenuKit.Button(Place(card, 205f, 270f, 190f, 62f), L10n.Get("mp.join"), true, OnJoin, 25f);

        Label(card, 356f, L10n.Get("mp.host_header"));
        MenuKit.Button(Place(card, -152f, 390f, 296f, 62f), L10n.Get("mp.host_new"), false, OnHostNew, 22f);
        loadButton = MenuKit.Button(Place(card, 152f, 390f, 296f, 62f), L10n.Get("mp.host_load"), false, OnHostSaved, 22f);

        var hint = MenuKit.Text(Place(card, 0f, 470f, 600f, 70f), L10n.Get("mp.hint"), 19f, MenuKit.TextMuted, TextAlignmentOptions.TopLeft);
        hint.textWrappingMode = TextWrappingModes.Normal;

        status = MenuKit.Text(Place(card, 0f, 548f, 600f, 64f), "", 20f, MenuKit.Sand, TextAlignmentOptions.TopLeft);
        status.textWrappingMode = TextWrappingModes.Normal;

        MenuKit.Button(Place(card, 0f, 634f, 240f, 58f), L10n.Get("common.back"), false, Close, 23f);
        canvas.gameObject.SetActive(false);
    }

    static void Label(RectTransform card, float top, string text)
    {
        MenuKit.Text(Place(card, 0f, top, 600f, 30f), text, 20f, MenuKit.Sand, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
    }

    // A child anchored to the card's top centre: x offset from the centre, top = distance from the card's top edge.
    static RectTransform Place(RectTransform parent, float x, float top, float w, float h)
    {
        var rt = MenuKit.Rect("Item", parent);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x, -top);
        return rt;
    }
}
