using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Fades a tooltip in while the pointer is over this element. Also works on disabled (non-interactable)
/// buttons, because pointer events still reach them.
/// </summary>
public class HoverTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] CanvasGroup tooltip;
    [SerializeField] float fadeSpeed = 12f;

    bool visible;

    void Awake()
    {
        if (tooltip != null)
        {
            tooltip.alpha = 0f;
            tooltip.blocksRaycasts = false;
            tooltip.interactable = false;
        }
    }

    void OnDisable()
    {
        visible = false;
        if (tooltip != null) tooltip.alpha = 0f;
    }

    void Update()
    {
        if (tooltip == null) return;
        tooltip.alpha = Mathf.MoveTowards(tooltip.alpha, visible ? 1f : 0f, fadeSpeed * Time.unscaledDeltaTime);
    }

    public void OnPointerEnter(PointerEventData e) => visible = enabled;
    public void OnPointerExit(PointerEventData e) => visible = false;
}
