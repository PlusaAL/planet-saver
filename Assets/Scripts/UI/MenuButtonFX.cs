using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Hover / select / press animation for menu buttons: a soft glow fades in behind the label, the accent line grows,
/// the label warms up and slides slightly, and the button dips when pressed. Optionally fades in with a delay
/// when the menu opens (staggered entrance). Works with mouse, keyboard and gamepad; uses unscaled time.
/// </summary>
[RequireComponent(typeof(UnityEngine.UI.Selectable))]
public class MenuButtonFX : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] UnityEngine.UI.Image background;   // soft glow behind the label
    [SerializeField] RectTransform accentBar;
    [SerializeField] RectTransform content;            // label container that slides on hover
    [SerializeField] TMP_Text label;

    [Header("Renkler")]
    [SerializeField] Color backgroundIdle = new Color(0.88f, 0.48f, 0.29f, 0f);
    [SerializeField] Color backgroundHover = new Color(0.88f, 0.48f, 0.29f, 0.22f);
    [SerializeField] Color labelIdle = new Color(0.93f, 0.88f, 0.82f, 1f);
    [SerializeField] Color labelHover = new Color(1f, 0.82f, 0.62f, 1f);
    [SerializeField] Color labelDisabled = new Color(0.93f, 0.88f, 0.82f, 0.3f);

    [Header("Hareket")]
    [SerializeField] float accentIdleWidth = 0f;
    [SerializeField] float accentHoverWidth = 28f;
    [SerializeField] float hoverSlide = 12f;
    [SerializeField] float pressScale = 0.97f;
    [SerializeField] float speed = 12f;

    [Header("Açılış")]
    [Tooltip("Menü açılırken bu kadar sn sonra belirir. Negatif = açılış animasyonu yok.")]
    [SerializeField] float introDelay = -1f;
    [SerializeField] float introDuration = 0.5f;
    [SerializeField] float introSlide = -28f;

    UnityEngine.UI.Selectable selectable;
    CanvasGroup group;
    bool hovered, selected, pressed;
    float highlight;
    float scale = 1f;
    float introStart;
    Vector2 contentBase;

    void Awake()
    {
        selectable = GetComponent<UnityEngine.UI.Selectable>();
        group = GetComponent<CanvasGroup>();
        if (content != null) contentBase = content.anchoredPosition;
    }

    void OnEnable()
    {
        introStart = Time.unscaledTime;
    }

    void OnDisable()
    {
        hovered = selected = pressed = false;
        highlight = 0f;
        scale = 1f;
        Apply(1f);
    }

    void Update()
    {
        bool active = selectable.IsInteractable() && (hovered || selected);
        float dt = Time.unscaledDeltaTime;
        highlight = Mathf.Lerp(highlight, active ? 1f : 0f, 1f - Mathf.Exp(-speed * dt));
        float targetScale = pressed && selectable.IsInteractable() ? pressScale : 1f;
        scale = Mathf.Lerp(scale, targetScale, 1f - Mathf.Exp(-speed * 1.6f * dt));

        float intro = 1f;
        if (introDelay >= 0f) intro = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - introStart - introDelay) / introDuration));
        Apply(intro);
    }

    void Apply(float intro)
    {
        bool interactable = selectable == null || selectable.IsInteractable();
        if (background != null) background.color = Color.Lerp(backgroundIdle, backgroundHover, highlight);
        if (accentBar != null)
        {
            var size = accentBar.sizeDelta;
            size.x = Mathf.Lerp(accentIdleWidth, accentHoverWidth, highlight);
            accentBar.sizeDelta = size;
            var g = accentBar.GetComponent<UnityEngine.UI.Graphic>();
            if (g != null) { var c = g.color; c.a = interactable ? Mathf.Lerp(0.0f, 1f, highlight) : 0f; g.color = c; }
        }
        if (content != null) content.anchoredPosition = contentBase + new Vector2(hoverSlide * highlight + introSlide * (1f - intro), 0f);
        if (label != null) label.color = interactable ? Color.Lerp(labelIdle, labelHover, highlight) : labelDisabled;
        if (group != null && introDelay >= 0f) group.alpha = intro;
        transform.localScale = Vector3.one * scale;
    }

    public void OnPointerEnter(PointerEventData e)
    {
        hovered = true;
        // Hovering with the mouse also moves keyboard/gamepad focus, so only one button is highlighted.
        if (selectable.IsInteractable() && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
    }

    public void OnPointerExit(PointerEventData e) { hovered = false; pressed = false; }
    public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) pressed = true; }
    public void OnPointerUp(PointerEventData e) => pressed = false;
    public void OnSelect(BaseEventData e) => selected = true;
    public void OnDeselect(BaseEventData e) => selected = false;
}
