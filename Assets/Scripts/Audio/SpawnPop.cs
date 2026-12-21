using UnityEngine;

/// <summary>Placing something: it grows out of a puff of dust with a small bounce and a thud.</summary>
public class SpawnPop : MonoBehaviour
{
    const float Seconds = 0.55f;
    Vector3 full;
    float t;

    public static void Play(GameObject go)
    {
        if (go == null) return;
        go.AddComponent<SpawnPop>();
        var b = new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
        float widthM = Mathf.Max(b.size.x, b.size.z) / Sfx.UnitsPerMeter;
        FxFactory.DustBurst(go.transform.position, Mathf.Clamp(widthM * 0.5f, 0.3f, 3f), 18);
        Sfx.Play(Sfx.Place, go.transform.position, 1f, 0.08f);
    }

    void Awake()
    {
        full = transform.localScale;
        transform.localScale = full * 0.05f;
    }

    void Update()
    {
        t += Time.deltaTime / Seconds;
        if (t >= 1f) { transform.localScale = full; Destroy(this); return; }
        // ease out with a little overshoot (back easing)
        float s = 1f + 2.2f * Mathf.Pow(t - 1f, 3f) + 1.2f * Mathf.Pow(t - 1f, 2f);
        transform.localScale = full * Mathf.Max(0.05f, s);
    }
}
