using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Chat window on the right side of the screen.
/// T opens it (Enter sends, Esc closes). While it is open the player stands still and the keyboard goes to the text field.
/// Up / Down arrows walk through what was sent before (messages and commands, newest first; kept for the whole session).
/// When closed, new messages still show for a few seconds and then fade out.
/// </summary>
public class ChatUI : MonoBehaviour
{
    public ChatSystem chat;

    [Header("Parçalar")]
    [Tooltip("Arka plan ve yazı alanı (sadece açıkken görünür).")]
    public CanvasGroup panel;
    public ScrollRect scroll;
    public RectTransform content;
    public TMP_InputField input;
    [Tooltip("Mesaj satırı şablonu (kapalı durur, kopyalanır).")]
    public TMP_Text lineTemplate;

    [Header("Davranış")]
    [Tooltip("Kapalıyken yeni mesajın görünür kaldığı süre (sn).")]
    public float visibleSeconds = 10f;
    [Tooltip("Kaybolma süresi (sn).")]
    public float fadeSeconds = 1.5f;
    public int maxLines = 80;

    [Header("Renkler")]
    public Color ownNameColor = new Color(1f, 0.62f, 0.36f);
    public Color otherNameColor = new Color(0.55f, 0.85f, 1f);
    public Color systemColor = new Color(0.98f, 0.82f, 0.5f);
    public Color errorColor = new Color(1f, 0.45f, 0.38f);

    public static bool IsOpen { get; private set; }

    class Line { public TMP_Text text; public float time; }

    // sent lines, oldest first; static so the history survives going back to the menu and loading a save
    static readonly List<string> history = new List<string>();
    const int MaxHistory = 50;
    int historyIndex = -1;   // -1 = not browsing (the field holds what the player is typing now)
    string draft = "";       // the unsent text, restored after walking back down past the newest entry
    readonly List<Line> lines = new List<Line>();
    InputAction openAction, cancelAction;
    bool open;
    float panelAlpha;

    void Awake()
    {
        if (chat == null) chat = FindAnyObjectByType<ChatSystem>();
        openAction = InputSystem.actions.FindAction("Player/Chat", false);
        cancelAction = InputSystem.actions.FindAction("UI/Cancel", false);
        lineTemplate.gameObject.SetActive(false);
        input.onSubmit.AddListener(OnSubmit);
        input.characterLimit = chat != null ? chat.maxLength : 120;
        IsOpen = false;
        panel.alpha = 0f; panel.blocksRaycasts = panel.interactable = false;
        scroll.enabled = false;
    }

    void OnEnable()
    {
        openAction?.Enable();
        cancelAction?.Enable();
        if (chat != null)
        {
            chat.MessageAdded += Add;
            foreach (var m in chat.Messages) Add(m);
        }
    }

    void OnDisable()
    {
        if (chat != null) chat.MessageAdded -= Add;
        if (open) Close();
    }

    void Update()
    {
        if (!open && openAction != null && openAction.WasPressedThisFrame() && !GameplayInput.Typing && !GameplayInput.Blocked) Open(); // not over the inventory or the guide
        else if (open && cancelAction != null && cancelAction.WasPressedThisFrame()) Close();
        else if (open) BrowseHistory();

        float dt = Time.unscaledDeltaTime;
        panelAlpha = Mathf.MoveTowards(panelAlpha, open ? 1f : 0f, dt * 8f);
        panel.alpha = panelAlpha;

        float now = Time.unscaledTime;
        foreach (var l in lines)
        {
            float a = open ? 1f : Mathf.Clamp01(1f - (now - l.time - visibleSeconds) / fadeSeconds);
            if (!Mathf.Approximately(l.text.alpha, a)) l.text.alpha = a;
        }
    }

    public void Open()
    {
        if (open) return;
        open = true;
        IsOpen = true;
        GameplayInput.Block(this);
        GameplayInput.Typing = true;
        panel.blocksRaycasts = panel.interactable = true;
        scroll.enabled = true;
        input.text = "";
        historyIndex = -1;
        draft = "";
        StopAllCoroutines();
        StartCoroutine(FocusInput());
        ScrollToBottom();
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        IsOpen = false;
        GameplayInput.Unblock(this);
        GameplayInput.Typing = false;
        panel.blocksRaycasts = panel.interactable = false;
        input.DeactivateInputField();
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == input.gameObject)
            EventSystem.current.SetSelectedGameObject(null);
        scroll.enabled = false;
        ScrollToBottom();
    }

    // Focus a frame later, so the T that opened the chat isn't typed into it.
    IEnumerator FocusInput()
    {
        yield return null;
        input.text = "";
        input.ActivateInputField();
        input.Select();
        yield return null;
        if (input.text.Length == 1 && char.ToLowerInvariant(input.text[0]) == 't') input.text = "";
    }

    void OnSubmit(string text)
    {
        if (!open) return;
        Remember(text);
        if (chat != null) chat.Submit(text);
        Close();
    }

    static void Remember(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) return;
        if (history.Count > 0 && history[history.Count - 1] == text) return; // the same line twice in a row is kept once
        history.Add(text);
        if (history.Count > MaxHistory) history.RemoveAt(0);
    }

    // Up = older line, Down = newer line; past the newest entry the text being typed comes back.
    void BrowseHistory()
    {
        var kb = Keyboard.current;
        if (kb == null || history.Count == 0) return;
        int step = kb.upArrowKey.wasPressedThisFrame ? 1 : kb.downArrowKey.wasPressedThisFrame ? -1 : 0;
        if (step == 0) return;
        if (historyIndex < 0) { if (step < 0) return; draft = input.text; }
        historyIndex = Mathf.Clamp(historyIndex + step, -1, history.Count - 1);
        string text = historyIndex < 0 ? draft : history[history.Count - 1 - historyIndex];
        input.text = text;
        input.MoveTextEnd(false); // caret after the text, nothing selected
    }

    void Add(ChatSystem.Message m)
    {
        var t = Instantiate(lineTemplate, content);
        t.gameObject.SetActive(true);
        t.text = Format(m);
        lines.Add(new Line { text = t, time = m.time });
        while (lines.Count > maxLines)
        {
            Destroy(lines[0].text.gameObject);
            lines.RemoveAt(0);
        }
        ScrollToBottom();
    }

    string Format(ChatSystem.Message m)
    {
        switch (m.kind)
        {
            case ChatSystem.Kind.System:
                return $"<color=#{ColorUtility.ToHtmlStringRGB(systemColor)}>{m.text}</color>";
            case ChatSystem.Kind.Error:
                return $"<color=#{ColorUtility.ToHtmlStringRGB(errorColor)}>{m.text}</color>";
            default:
                bool own = m.sender == PlayerProfile.Name;
                string c = ColorUtility.ToHtmlStringRGB(own ? ownNameColor : otherNameColor);
                return $"<b><color=#{c}>{Plain(m.sender)}</color></b>: {Plain(m.text)}";
        }
    }

    // Player text is shown as typed: rich-text tags in it are not interpreted.
    static string Plain(string s)
    {
        s = (s ?? "").Replace("</noparse>", "</ noparse>").Replace("</NOPARSE>", "</ NOPARSE>");
        return "<noparse>" + s + "</noparse>";
    }

    void ScrollToBottom()
    {
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = 0f;
    }
}
