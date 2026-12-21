using UnityEngine;

/// <summary>Slow, subtle "breathing" of the warm sun glow behind the main menu.</summary>
public class MenuAmbientFX : MonoBehaviour
{
    [SerializeField] UnityEngine.UI.Graphic sunGlow;
    [SerializeField] float period = 9f;
    [SerializeField] float alphaVariation = 0.35f;   // relative to the glow's own alpha
    [SerializeField] float scaleVariation = 0.04f;

    float baseAlpha;
    Vector3 baseScale;

    void Awake()
    {
        if (sunGlow == null) return;
        baseAlpha = sunGlow.color.a;
        baseScale = sunGlow.rectTransform.localScale;
    }

    void Update()
    {
        if (sunGlow == null) return;
        float s = Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / period) * 0.5f + 0.5f;
        var c = sunGlow.color;
        c.a = baseAlpha * (1f - alphaVariation + alphaVariation * 2f * s);
        sunGlow.color = c;
        sunGlow.rectTransform.localScale = baseScale * (1f + scaleVariation * s);
    }
}
