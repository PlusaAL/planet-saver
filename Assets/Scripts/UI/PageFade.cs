using UnityEngine;

/// <summary>Soft fade-and-rise when a settings page (tab) is shown.</summary>
[RequireComponent(typeof(CanvasGroup))]
public class PageFade : MonoBehaviour
{
    [SerializeField] float duration = 0.25f;
    [SerializeField] float rise = 12f;

    CanvasGroup group;
    RectTransform rect;
    Vector2 basePos;
    float t = 1f;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        rect = (RectTransform)transform;
        basePos = rect.anchoredPosition;
    }

    public void Play()
    {
        if (group == null) Awake();
        t = 0f;
        Apply();
    }

    void Update()
    {
        if (t >= 1f) return;
        t = Mathf.Min(1f, t + Time.unscaledDeltaTime / duration);
        Apply();
    }

    void Apply()
    {
        float k = Mathf.SmoothStep(0f, 1f, t);
        group.alpha = k;
        rect.anchoredPosition = basePos + new Vector2(0f, -rise * (1f - k));
    }
}
