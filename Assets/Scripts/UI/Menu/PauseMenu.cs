using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// In-game menu on Esc (game scene): Resume, Save Game (save slots, name the save), Load Game, Settings (the main
/// menu's settings panel, copied into a prefab), Main Menu, Quit.
/// Pauses the game (timeScale 0) and takes the controls while open. Esc only opens it when no other screen
/// (inventory, guide, chat, /items) is open or was closed with that same press.
/// Also applies a save chosen in the main menu's Continue screen once the scene has started.
/// The UI is built in code; the scene object only needs this component (Tools > HUD > Add Pause Menu).
/// </summary>
public class PauseMenu : MonoBehaviour
{
    [Tooltip("Ana menünün yuvarlak köşe görseli (Assets/UI/MainMenu/RoundedRect.png).")]
    public Sprite roundedSprite;
    [Tooltip("Ana menünün ayarlar paneli (Tools > HUD > Add Pause Menu kopyalar).")]
    public GameObject settingsPrefab;

    public static bool IsOpen { get; private set; }

    InputAction cancelAction;
    Canvas canvas;
    CanvasGroup mainGroup;
    RectTransform confirm;
    SaveSlotsPanel slots;
    GameObject settingsGo;
    SettingsPanel settingsPanel;
    bool SettingsOpen => settingsGo != null && settingsGo.activeSelf;
    bool wasBlockedLastFrame;
    float savedTimeScale = 1f;

    void Awake()
    {
        MenuKit.SetSprite(roundedSprite);
        InteriorEnvironment.Reset(); // a fresh scene starts outside (static state survives scene loads)
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        // A new game starts the game clock at zero; a loaded save sets it in Apply.
        if (GameSession.StartMode == GameStartMode.NewGame || SaveSystem.PendingLoad == null) GameClock.SetNow(0f);
    }

    void OnEnable() => cancelAction?.Enable();

    IEnumerator Start()
    {
        Build();
        SetOpen(false);
        if (GameSession.StartMode == GameStartMode.ContinueSavedGame && SaveSystem.PendingLoad != null)
        {
            var data = SaveSystem.PendingLoad;
            SaveSystem.PendingLoad = null;
            yield return null; // after every Start() (spawner, shuttle storage starting items, ...)
            SaveSystem.Apply(data);
            ScreenNotice.Show(string.Format(L10n.Get("save.loaded"), data.name), ScreenNotice.Kind.Success);
        }
    }

    void Update()
    {
        bool pressed = cancelAction != null && cancelAction.WasPressedThisFrame() && MenuKit.CancelFree;
        if (pressed)
        {
            if (slots != null && slots.IsOpen) { /* the slot screen handles its own Esc */ }
            else if (SettingsOpen) { MenuKit.UseCancel(); CloseSettings(); }
            else if (confirm != null) { MenuKit.UseCancel(); CloseConfirm(); }
            else if (IsOpen) { MenuKit.UseCancel(); SetOpen(false); }
            else if (!wasBlockedLastFrame && !GameplayInput.LookBlocked && !GameplayInput.Typing && !SceneLoader.IsLoading)
            {
                MenuKit.UseCancel();
                SetOpen(true);
            }
        }
    }

    // Another screen closing on this same Esc press must not open the pause menu.
    void LateUpdate() => wasBlockedLastFrame = GameplayInput.LookBlocked && !IsOpen;

    void OnDestroy()
    {
        if (IsOpen) { Time.timeScale = savedTimeScale; GameplayInput.Unblock(this); }
        IsOpen = false;
        if (slots != null) Destroy(slots.gameObject);
    }

    public void SetOpen(bool open)
    {
        if (canvas == null) return;
        if (open == IsOpen && canvas.gameObject.activeSelf == open) return;
        IsOpen = open;
        canvas.gameObject.SetActive(open);
        if (open)
        {
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            if (NetSession.CanPause) Time.timeScale = 0f; // online the world keeps running
            GameplayInput.Block(this);
            mainGroup.interactable = true;
            RefreshNet();
        }
        else
        {
            CloseConfirm();
            if (SettingsOpen) CloseSettings();
            if (slots != null && slots.IsOpen) slots.Close();
            Time.timeScale = savedTimeScale;
            GameplayInput.Unblock(this);
        }
    }

    // ---- actions -------------------------------------------------------------------------------------------

    Button inviteButton;
    TextMeshProUGUI inviteLabel, title;

    // Offline: opens this world to friends. Host: copies the invite code. Guests don't see the button.
    async void OnInvite()
    {
        if (NetSession.IsHost)
        {
            GUIUtility.systemCopyBuffer = NetSession.Code;
            ScreenNotice.Show(string.Format(L10n.Get("mp.copied"), NetSession.Code), ScreenNotice.Kind.Success);
            return;
        }
        if (NetSession.Busy || NetSession.Online) return;
        inviteButton.interactable = false;
        inviteLabel.text = L10n.Get("mp.hosting_short");
        bool ok = await NetSession.HostAsync();
        if (this == null) return;
        if (ok)
        {
            // online the world keeps running even with this menu open
            if (IsOpen) { Time.timeScale = savedTimeScale; }
            GUIUtility.systemCopyBuffer = NetSession.Code;
            ScreenNotice.Show(string.Format(L10n.Get("mp.host_ok"), NetSession.Code), ScreenNotice.Kind.Success);
        }
        else ScreenNotice.Show(NetSession.LastError, ScreenNotice.Kind.Error);
        RefreshNet();
    }

    void RefreshNet()
    {
        if (inviteButton == null) return;
        inviteButton.gameObject.SetActive(!NetSession.IsGuest);
        inviteButton.interactable = !NetSession.Busy;
        inviteLabel.text = NetSession.IsHost ? string.Format(L10n.Get("mp.invite_code"), NetSession.Code) : L10n.Get("mp.invite");
        // online nothing pauses, so don't say "Paused"
        if (title != null) title.text = L10n.Get(NetSession.Online ? "mp.menu_title" : "pause.title");
    }

    void OpenSlots(SaveSlotsPanel.Mode mode)
    {
        if (slots == null) slots = SaveSlotsPanel.Create(910);
        mainGroup.interactable = false;
        canvas.gameObject.SetActive(false);
        slots.Open(mode, slot =>
        {
            var data = SaveSystem.Read(slot);
            if (data == null) return;
            slots.gameObject.SetActive(false);
            Time.timeScale = 1f;
            GameSession.ContinueSavedGame(slot);
        }, () =>
        {
            if (!IsOpen) return;
            canvas.gameObject.SetActive(true);
            mainGroup.interactable = true;
        });
    }

    void OpenSettings()
    {
        if (settingsPrefab == null) return;
        if (settingsGo == null)
        {
            settingsGo = Instantiate(settingsPrefab, canvas.transform, false);
            settingsGo.name = "Settings";
            settingsPanel = settingsGo.GetComponent<SettingsPanel>();
            var back = settingsGo.transform.Find("BackButton");
            if (back != null && back.TryGetComponent<Button>(out var b)) b.onClick.AddListener(CloseSettings);
        }
        var group = settingsGo.GetComponent<CanvasGroup>();
        if (group != null) { group.alpha = 1f; group.interactable = true; group.blocksRaycasts = true; }
        mainGroup.gameObject.SetActive(false);
        settingsGo.SetActive(true);
        if (settingsPanel != null)
        {
            settingsPanel.RefreshFromSettings();
            settingsPanel.ShowTab(0);
            if (settingsPanel.FirstSelectable != null) MenuKit.Select(settingsPanel.FirstSelectable);
        }
    }

    void CloseSettings()
    {
        if (settingsGo == null) return;
        GameSettings.SaveToDisk();
        settingsGo.SetActive(false);
        mainGroup.gameObject.SetActive(true);
    }

    void AskLeave(bool quit)
    {
        mainGroup.interactable = false;
        confirm = MenuKit.Rect("Confirm", canvas.transform);
        MenuKit.Stretch(confirm);
        MenuKit.Fill(confirm, new Color(0.03f, 0.015f, 0.01f, 0.6f), true);
        var card = MenuKit.Rect("Card", confirm);
        MenuKit.Center(card, 640f, 230f);
        MenuKit.Panel(card, new Color(0.13f, 0.085f, 0.065f, 0.99f), true);
        var msg = MenuKit.Rect("Message", card);
        MenuKit.Stretch(msg, 36f, 30f, 36f, 100f);
        var t = MenuKit.Text(msg, L10n.Get("pause.leave_warning"), 23f, MenuKit.TextMain, TextAlignmentOptions.TopLeft);
        t.textWrappingMode = TextWrappingModes.Normal;
        var yes = MenuKit.Rect("Yes", card);
        yes.anchorMin = yes.anchorMax = yes.pivot = new Vector2(1f, 0f);
        yes.sizeDelta = new Vector2(180f, 56f); yes.anchoredPosition = new Vector2(-32f, 28f);
        MenuKit.Button(yes, L10n.Get("common.yes"), true, () =>
        {
            Time.timeScale = 1f;
            if (quit) GameSession.QuitGame();
            else GameSession.ReturnToMainMenu();
        });
        var no = MenuKit.Rect("No", card);
        no.anchorMin = no.anchorMax = no.pivot = new Vector2(1f, 0f);
        no.sizeDelta = new Vector2(180f, 56f); no.anchoredPosition = new Vector2(-226f, 28f);
        MenuKit.Button(no, L10n.Get("common.no"), false, CloseConfirm);
    }

    void CloseConfirm()
    {
        if (confirm != null) Destroy(confirm.gameObject);
        confirm = null;
        if (mainGroup != null) mainGroup.interactable = true;
    }

    // ---- layout --------------------------------------------------------------------------------------------

    void Build()
    {
        canvas = MenuKit.NewCanvas("[PauseMenu]", 900);
        canvas.transform.SetParent(transform, false);
        var root = (RectTransform)canvas.transform;

        var dim = MenuKit.Rect("Dim", root); MenuKit.Stretch(dim);
        MenuKit.Fill(dim, new Color(0.03f, 0.015f, 0.01f, 0.7f), true);

        var card = MenuKit.Rect("Card", root);
        MenuKit.Center(card, 520f, 748f);
        MenuKit.Panel(card, MenuKit.Card, true);
        mainGroup = card.gameObject.AddComponent<CanvasGroup>();

        var titleRt = MenuKit.Rect("Title", card);
        titleRt.anchorMin = new Vector2(0f, 1f); titleRt.anchorMax = new Vector2(1f, 1f); titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.sizeDelta = new Vector2(-60f, 60f); titleRt.anchoredPosition = new Vector2(0f, -30f);
        title = MenuKit.Text(titleRt, L10n.Get("pause.title"), 40f, MenuKit.TextMain, TextAlignmentOptions.Center);
        title.characterSpacing = 3f;
        var accent = MenuKit.Rect("Accent", card);
        accent.anchorMin = accent.anchorMax = accent.pivot = new Vector2(0.5f, 1f);
        accent.sizeDelta = new Vector2(220f, 3f); accent.anchoredPosition = new Vector2(0f, -100f);
        MenuKit.Fill(accent, new Color(MenuKit.Ember.r, MenuKit.Ember.g, MenuKit.Ember.b, 0.7f));

        var buttons = MenuKit.Rect("Buttons", card);
        MenuKit.Stretch(buttons, 60f, 130f, 60f, 40f);
        var v = buttons.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 14f; v.childControlHeight = true; v.childControlWidth = true; v.childForceExpandHeight = false; v.childForceExpandWidth = true;

        Button Add(string key, bool primary, System.Action onClick)
        {
            var rt = MenuKit.Rect(key, buttons);
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 70f;
            return MenuKit.Button(rt, L10n.Get(key), primary, onClick, 25f);
        }
        Add("pause.resume", true, () => SetOpen(false));
        Add("pause.save", false, () =>
        {
            if (NetSession.IsGuest) { ScreenNotice.Show(L10n.Get("mp.guest_no_save"), ScreenNotice.Kind.Warning); return; }
            OpenSlots(SaveSlotsPanel.Mode.Save);
        });
        Add("pause.load", false, () => OpenSlots(SaveSlotsPanel.Mode.Load));
        inviteButton = Add("mp.invite", false, OnInvite);
        inviteLabel = inviteButton.GetComponentInChildren<TextMeshProUGUI>();
        inviteLabel.enableAutoSizing = true; inviteLabel.fontSizeMin = 16f; inviteLabel.fontSizeMax = 25f;
        Add("menu.settings", false, OpenSettings);
        Add("pause.main_menu", false, () => AskLeave(false));
        Add("pause.quit", false, () => AskLeave(true));
    }
}
