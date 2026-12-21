using UnityEngine;

/// <summary>
/// Gently pulsing glow ring on the ground (and a small light) that marks where something can be used,
/// e.g. the shuttle's cargo hatch.
/// </summary>
public class HatchMarker : MonoBehaviour
{
    public Renderer ring;
    public Light glow;
    public Color color = new Color(0.45f, 0.85f, 1f, 0.9f);
    [Tooltip("Nabız hızı (1/sn).")]
    public float speed = 2.2f;
    [Range(0f, 1f)] public float minAlpha = 0.35f;
    public float lightIntensity = 0.6f;

    MaterialPropertyBlock block;
    Vector3 baseScale;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    void Awake() => Init();

    // Also re-run after a script reload during Play, which clears these non-serialized fields.
    void Init()
    {
        block = new MaterialPropertyBlock();
        if (ring != null) baseScale = ring.transform.localScale;
    }

    void Update()
    {
        if (block == null) Init();
        float p = 0.5f + 0.5f * Mathf.Sin(Time.time * speed * Mathf.PI);
        if (ring != null)
        {
            var c = color; c.a = color.a * Mathf.Lerp(minAlpha, 1f, p);
            block.SetColor(BaseColor, c);
            ring.SetPropertyBlock(block);
            ring.transform.localScale = baseScale * Mathf.Lerp(0.92f, 1.06f, p);
        }
        if (glow != null) glow.intensity = lightIntensity * Mathf.Lerp(0.5f, 1f, p);
    }
}
