using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Simple horizontal compass at the top of the screen. Shows the direction the camera is looking:
/// cardinal letters, small ticks every 15°, and the heading in degrees under the pointer.
/// North is the world's +Z axis. Markers fade out towards the ends of the bar.
/// </summary>
public class CompassBar : MonoBehaviour
{
    [System.Serializable]
    public class Marker
    {
        public RectTransform rect;
        public Graphic graphic;
        [Tooltip("Yön (derece, 0 = kuzey, 90 = doğu).")]
        public float angle;
        [Range(0f, 1f)] public float alpha = 1f;
    }

    [Tooltip("Yönü belirleyen nesne (boşsa ana kamera).")]
    public Transform viewSource;
    [Tooltip("Bir derecenin ekrandaki genişliği (piksel). Küçük = daha geniş açı görünür.")]
    public float pixelsPerDegree = 2.9f;
    [Tooltip("Uçlarda solmanın başladığı oran (0–1).")]
    [Range(0.01f, 1f)] public float edgeFade = 0.3f;

    public RectTransform strip;
    public Marker[] markers;
    public TMP_Text headingText;

    /// <summary>Current heading in degrees (0 = north, clockwise).</summary>
    public float Heading { get; private set; }

    int lastHeading = -1;

    void LateUpdate()
    {
        Transform src = viewSource;
        if (src == null && Camera.main != null) src = Camera.main.transform;
        if (src == null || strip == null) return;

        Vector3 f = src.forward;
        if (new Vector2(f.x, f.z).sqrMagnitude > 1e-6f) Heading = Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f);

        float half = strip.rect.width * 0.5f;
        float fadeWidth = Mathf.Max(1f, half * edgeFade);
        foreach (var m in markers)
        {
            if (m == null || m.rect == null) continue;
            float x = Mathf.DeltaAngle(Heading, m.angle) * pixelsPerDegree;
            float a = Mathf.Clamp01((half - Mathf.Abs(x)) / fadeWidth);
            bool visible = a > 0f;
            if (m.rect.gameObject.activeSelf != visible) m.rect.gameObject.SetActive(visible);
            if (!visible) continue;
            m.rect.anchoredPosition = new Vector2(x, m.rect.anchoredPosition.y);
            if (m.graphic != null) { var c = m.graphic.color; c.a = m.alpha * a; m.graphic.color = c; }
        }

        int h = Mathf.RoundToInt(Heading) % 360;
        if (headingText != null && h != lastHeading)
        {
            lastHeading = h;
            headingText.SetText("{0}°", h);
        }
    }
}
