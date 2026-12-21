using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Main menu flow: main buttons, settings panel, name prompt (New Game) and quit confirmation, with fade/slide transitions.
/// Game logic lives in <see cref="GameSession"/>; this class only drives the UI.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Paneller")]
    [SerializeField] CanvasGroup mainPanel;
    [SerializeField] CanvasGroup settingsPanel;
    [SerializeField] CanvasGroup quitDialog;
    [SerializeField] CanvasGroup nameDialog;
    [SerializeField] CanvasGroup screenFader;

    [Header("Butonlar")]
    [SerializeField] UnityEngine.UI.Button newGameButton;
    [SerializeField] UnityEngine.UI.Button continueButton;
    [SerializeField] UnityEngine.UI.Button settingsButton;
    [SerializeField] UnityEngine.UI.Button quitButton;
    [SerializeField] UnityEngine.UI.Button settingsBackButton;
    [SerializeField] UnityEngine.UI.Button quitYesButton;
    [SerializeField] UnityEngine.UI.Button quitNoButton;
    [SerializeField] UnityEngine.UI.Button nameStartButton;
    [SerializeField] UnityEngine.UI.Button nameBackButton;
    [SerializeField] TMPro.TMP_InputField nameInput;
    [SerializeField] CanvasGroup nameError;

    [Header("Diğer")]
    [SerializeField] SettingsPanel settings;
    [SerializeField] HoverTooltip continueTooltip;
    [SerializeField] TMPro.TMP_Text versionLabel;
    [Tooltip("Kayıt slotu ekranındaki yuvarlak köşe görseli (Assets/UI/MainMenu/RoundedRect.png).")]
    [SerializeField] Sprite roundedSprite;

    [Header("Geçişler")]
    [SerializeField] float panelFadeTime = 0.28f;
    [SerializeField] float panelSlide = 40f;
    [SerializeField] float introFadeTime = 1.2f;

    enum MenuScreen { Main, Settings, QuitDialog, NameDialog }
    MenuScreen current = MenuScreen.Main;
    InputAction cancelAction;
    bool leaving;
    SaveSlotsPanel loadPanel;

    void Awake()
    {
        newGameButton.onClick.AddListener(OnNewGame);
        continueButton.onClick.AddListener(OnContinue);
        settingsButton.onClick.AddListener(() => Show(MenuScreen.Settings));
        quitButton.onClick.AddListener(() => Show(MenuScreen.QuitDialog));
        settingsBackButton.onClick.AddListener(() => Show(MenuScreen.Main));
        quitYesButton.onClick.AddListener(GameSession.QuitGame);
        quitNoButton.onClick.AddListener(() => Show(MenuScreen.Main));
        if (nameStartButton != null) nameStartButton.onClick.AddListener(OnNameConfirm);
        if (nameBackButton != null) nameBackButton.onClick.AddListener(() => Show(MenuScreen.Main));
        if (nameInput != null)
        {
            nameInput.characterLimit = PlayerProfile.MaxLength;
            nameInput.onSubmit.AddListener(_ => OnNameConfirm());
            nameInput.onValueChanged.AddListener(_ => SetError(false));
        }

        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        MenuKit.SetSprite(roundedSprite);
    }

    void Start()
    {
        // The game camera locks the cursor; make sure it is usable here (also after returning from the game).
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 1f;

        bool hasSave = GameSession.HasSavedGame;
        continueButton.interactable = hasSave;
        if (continueTooltip != null) continueTooltip.enabled = !hasSave;
        if (versionLabel != null) versionLabel.text = "v" + Application.version;

        SetVisible(mainPanel, true);
        SetVisible(settingsPanel, false);
        SetVisible(quitDialog, false);
        SetVisible(nameDialog, false);
        SetError(false);
        Select(newGameButton);
        MultiplayerMenu.Attach(settingsButton, mainPanel);
        if (screenFader != null) StartCoroutine(FadeOutScreen());
    }

    void OnEnable() => cancelAction?.Enable();

    void Update()
    {
        if (leaving || cancelAction == null || !cancelAction.WasPressedThisFrame() || !MenuKit.CancelFree) return;
        if (loadPanel != null && loadPanel.IsOpen) return; // the slot screen closes itself
        // Esc / gamepad B: back out of the open panel.
        if (current != MenuScreen.Main) Show(MenuScreen.Main);
    }

    // New Game first asks for the player's name (shown in chat).
    void OnNewGame()
    {
        if (leaving) return;
        if (nameDialog == null) { StartGame(); return; }
        Show(MenuScreen.NameDialog);
    }

    void OnNameConfirm()
    {
        if (leaving || current != MenuScreen.NameDialog) return;
        string name = PlayerProfile.Clean(nameInput != null ? nameInput.text : "");
        if (!PlayerProfile.IsValid(name))
        {
            SetError(true);
            if (nameInput != null) nameInput.ActivateInputField();
            return;
        }
        PlayerProfile.Name = name;
        SetInteractable(nameDialog, false);
        StartGame();
    }

    void StartGame()
    {
        leaving = true;
        SetInteractable(mainPanel, false);
        GameSession.StartNewGame();
    }

    void SetError(bool on)
    {
        if (nameError == null) return;
        nameError.alpha = on ? 1f : 0f;
    }

    // Continue: pick which save to continue from.
    void OnContinue()
    {
        if (leaving || !GameSession.HasSavedGame) return;
        if (loadPanel == null) loadPanel = SaveSlotsPanel.Create(60);
        SetInteractable(mainPanel, false);
        loadPanel.Open(SaveSlotsPanel.Mode.Load, slot =>
        {
            leaving = true;
            loadPanel.gameObject.SetActive(false);
            GameSession.ContinueSavedGame(slot);
        }, () =>
        {
            if (leaving) return;
            bool hasSave = GameSession.HasSavedGame; // saves may have been deleted in the slot screen
            continueButton.interactable = hasSave;
            if (continueTooltip != null) continueTooltip.enabled = !hasSave;
            SetInteractable(mainPanel, true);
            Select(hasSave ? continueButton : newGameButton);
        });
    }

    void Show(MenuScreen next)
    {
        if (leaving || next == current) return;
        if (current == MenuScreen.Settings) GameSettings.SaveToDisk();
        StopAllCoroutines();
        if (screenFader != null) SetVisible(screenFader, false);

        MenuScreen previous = current;
        current = next;
        switch (next)
        {
            case MenuScreen.Main:
                StartCoroutine(Transition(previous == MenuScreen.Settings ? settingsPanel : previous == MenuScreen.NameDialog ? nameDialog : quitDialog, mainPanel));
                Select(previous == MenuScreen.Settings ? settingsButton : previous == MenuScreen.NameDialog ? newGameButton : quitButton);
                break;
            case MenuScreen.Settings:
                settings.RefreshFromSettings();
                settings.ShowTab(0);
                StartCoroutine(Transition(mainPanel, settingsPanel));
                if (settings.FirstSelectable != null && EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(settings.FirstSelectable);
                break;
            case MenuScreen.QuitDialog:
                // The dialog opens on top of the main panel, which stays visible but inactive.
                SetInteractable(mainPanel, false);
                StartCoroutine(Transition(null, quitDialog));
                Select(quitNoButton);
                break;
            case MenuScreen.NameDialog:
                SetInteractable(mainPanel, false);
                SetError(false);
                if (nameInput != null) nameInput.text = PlayerProfile.SavedName;
                StartCoroutine(Transition(null, nameDialog));
                if (nameInput != null)
                {
                    Select(nameInput);
                    nameInput.ActivateInputField();
                }
                break;
        }
    }

    // Fades "from" out and "to" in. The settings panel also slides in from / out to the right.
    IEnumerator Transition(CanvasGroup from, CanvasGroup to)
    {
        if (from != null) SetInteractable(from, false);
        SetInteractable(to, false);

        float fromAlpha = from != null ? from.alpha : 0f;
        float toAlpha = to.alpha;
        bool slideFrom = from == settingsPanel;
        bool slideTo = to == settingsPanel;

        for (float t = 0f; t < panelFadeTime; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / panelFadeTime);
            if (from != null)
            {
                from.alpha = Mathf.Lerp(fromAlpha, 0f, k);
                if (slideFrom) SetSlide(from, panelSlide * k);
            }
            to.alpha = Mathf.Lerp(toAlpha, 1f, k);
            if (slideTo) SetSlide(to, panelSlide * (1f - k));
            yield return null;
        }

        if (from != null)
        {
            SetVisible(from, false);
            if (slideFrom) SetSlide(from, 0f);
        }
        if (slideTo) SetSlide(to, 0f);
        SetVisible(to, true);
    }

    static void SetSlide(CanvasGroup g, float x)
    {
        var rt = (RectTransform)g.transform;
        rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
    }

    IEnumerator FadeOutScreen()
    {
        SetVisible(screenFader, true);
        screenFader.blocksRaycasts = false;
        for (float t = 0f; t < introFadeTime; t += Time.unscaledDeltaTime)
        {
            screenFader.alpha = 1f - Mathf.SmoothStep(0f, 1f, t / introFadeTime);
            yield return null;
        }
        SetVisible(screenFader, false);
    }

    static void SetVisible(CanvasGroup g, bool visible)
    {
        if (g == null) return;
        g.alpha = visible ? 1f : 0f;
        SetInteractable(g, visible);
    }

    static void SetInteractable(CanvasGroup g, bool on)
    {
        if (g == null) return;
        g.interactable = on;
        g.blocksRaycasts = on;
    }

    static void Select(UnityEngine.UI.Selectable s)
    {
        if (s != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(s.gameObject);
    }
}
