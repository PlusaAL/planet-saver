using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One HUD bar for a <see cref="PlayerVitals"/> value, readable without numbers:
/// - Loss: the bar drops and a red section shows what was lost, then slides down. Continuous drains
///   (stamina while running) keep a short red section trailing the bar. A sudden loss also flashes the
///   frame red and gives the bar a small shake.
/// - Gain: a bright section jumps to the new value and the bar grows into it, with a glow and icon pop.
/// - Low (below <see cref="lowThreshold"/>): bar, frame and icon turn red and pulse.
/// - Stamina while exhausted: greyed out until running is possible again.
/// </summary>
public class VitalBar : MonoBehaviour
{
    public PlayerVitals vitals;
    public VitalType type;

    [Header("Parçalar")]
    public RectTransform fill;
    public RectTransform trail;
    public RectTransform gain;
    public Graphic fillGraphic;
    public Graphic trailGraphic;
    public Graphic iconGraphic;
    public Graphic glowGraphic;
    [Tooltip("Renklenen çerçeveler (çubuk ve ikon çerçevesi).")]
    public Graphic[] frames;
    [Tooltip("Ani kayıpta sarsılan kısım.")]
    public RectTransform shakeTarget;

    [Header("Renkler")]
    public Color color = Color.white;
    public Color lowColor = new Color(1f, 0.3f, 0.24f, 1f);
    public Color lossColor = new Color(1f, 0.36f, 0.28f, 0.95f);
    public Color exhaustedColor = new Color(0.5f, 0.5f, 0.52f, 1f);
    public Color iconColor = new Color(0.97f, 0.95f, 0.92f, 1f);
    [Range(0f, 1f)] public float frameAlpha = 0.9f;

    [Header("Davranış")]
    [Range(0f, 1f)] public float lowThreshold = 0.25f;
    [Tooltip("Bir karede bu orandan fazla değişim 'ani' sayılır.")]
    public float suddenChange = 0.02f;
    [Tooltip("Ani kayıpta kırmızı bölümün bekleme süresi (sn).")]
    public float trailHold = 0.55f;
    [Tooltip("Kırmızı bölümün çubuğu takip etme gecikmesi (sn). Sürekli azalmada da görünür kalır.")]
    public float trailLag = 0.35f;
    [Tooltip("Artışta çubuğun yeni değere ulaşma süresi (sn).")]
    public float gainSmoothTime = 0.3f;
    [Tooltip("Azalışta çubuğun yeni değere ulaşma süresi (sn).")]
    public float lossSmoothTime = 0.05f;
    [Tooltip("Ani kayıptaki sarsıntı (piksel).")]
    public float shakeAmount = 4f;

    float shown, trailValue, lastTarget, velocity, trailVelocity;
    float trailHoldUntil, gainFlash, lossFlash;
    Vector2 shakeBase;

    void Start()
    {
        if (vitals == null) vitals = FindAnyObjectByType<PlayerVitals>();
        float t = vitals != null ? vitals.Normalized(type) : 1f;
        shown = trailValue = lastTarget = t;
        if (shakeTarget != null) shakeBase = shakeTarget.anchoredPosition;
        Apply();
    }

    void Update()
    {
        if (vitals == null) return;
        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;
        float target = vitals.Normalized(type);
        float step = target - lastTarget;
        lastTarget = target;

        if (step < -suddenChange)
        {
            trailValue = Mathf.Max(trailValue, shown);
            trailHoldUntil = now + trailHold;
            trailVelocity = 0f;
            lossFlash = 1f;
        }
        else if (step > suddenChange) gainFlash = 1f;

        shown = Mathf.SmoothDamp(shown, target, ref velocity, target > shown ? gainSmoothTime : lossSmoothTime, Mathf.Infinity, dt);
        if (Mathf.Abs(shown - target) < 0.0005f) { shown = target; velocity = 0f; }

        if (trailValue < shown) { trailValue = shown; trailVelocity = 0f; }
        else if (now >= trailHoldUntil) trailValue = Mathf.SmoothDamp(trailValue, shown, ref trailVelocity, trailLag, Mathf.Infinity, dt);

        gainFlash = Mathf.MoveTowards(gainFlash, 0f, dt * 2.2f);
        lossFlash = Mathf.MoveTowards(lossFlash, 0f, dt * 2.5f);
        Apply();
    }

    void Apply()
    {
        float target = vitals != null ? vitals.Normalized(type) : shown;
        SetWidth(fill, shown);
        SetWidth(trail, trailValue);
        SetWidth(gain, Mathf.Max(target, shown));

        float now = Time.unscaledTime;
        bool low = shown <= lowThreshold;
        bool exhausted = type == VitalType.Stamina && vitals != null && vitals.IsExhausted;
        float pulse = 0.5f + 0.5f * Mathf.Sin(now * (shown <= 0.001f ? 9f : 5.5f));

        Color baseColor = exhausted ? exhaustedColor : low ? Color.Lerp(lowColor, Color.Lerp(lowColor, Color.white, 0.3f), pulse) : color;
        if (fillGraphic != null) fillGraphic.color = baseColor;
        if (trailGraphic != null) trailGraphic.color = lossColor;

        // Frames: own colour, red while low or right after a loss, bright right after a gain.
        Color frame = exhausted ? exhaustedColor : low ? Color.Lerp(lowColor * 0.8f, lowColor, pulse) : color;
        frame = Color.Lerp(frame, lowColor, lossFlash);
        frame = Color.Lerp(frame, Color.white, gainFlash * 0.6f);
        frame.a = frameAlpha;
        if (frames != null) foreach (var f in frames) if (f != null) f.color = frame;

        if (iconGraphic != null)
        {
            Color ic = low && !exhausted ? Color.Lerp(lowColor, iconColor, pulse * 0.4f) : iconColor;
            ic = Color.Lerp(ic, lowColor, lossFlash * 0.8f);
            ic.a = low ? Mathf.Lerp(0.6f, 1f, pulse) : 1f;
            iconGraphic.color = ic;
            iconGraphic.rectTransform.localScale = Vector3.one * (1f + 0.25f * gainFlash * gainFlash);
        }

        if (glowGraphic != null)
        {
            Color g = Color.Lerp(color, lowColor, lossFlash > gainFlash ? 1f : 0f);
            g.a = 0.6f * Mathf.Max(gainFlash, lossFlash);
            glowGraphic.color = g;
        }

        if (shakeTarget != null)
        {
            float s = lossFlash * lossFlash * shakeAmount;
            shakeTarget.anchoredPosition = shakeBase + new Vector2(Mathf.Sin(now * 70f) * s, Mathf.Cos(now * 53f) * s * 0.3f);
        }
    }

    static void SetWidth(RectTransform rt, float value)
    {
        if (rt == null) return;
        value = Mathf.Clamp01(value);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = new Vector2(value, 1f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        bool visible = value > 0.004f;
        if (rt.gameObject.activeSelf != visible) rt.gameObject.SetActive(visible);
    }
}
