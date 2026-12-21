using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Breathable area around the shuttle: a faint light-blue circle on the ground (with a soft glowing edge).
/// Inside it the player's oxygen refills; outside it oxygen drains (see <see cref="PlayerVitals"/>).
/// The circle mesh follows the terrain and is built when the game starts. Resources don't spawn inside it.
/// </summary>
public class OxygenZone : MonoBehaviour
{
    [Tooltip("Alanın yarıçapı (sahne birimi).")]
    public float radius = 4.5f;
    [Tooltip("Zemin (çember zemine oturtulur).")]
    public Collider ground;
    [Tooltip("Çember malzemesi (saydam, köşe renkli).")]
    public Material material;
    public Color color = new Color(0.5f, 0.82f, 1f, 1f);
    [Range(0f, 1f)] public float fillAlpha = 0.11f;
    [Range(0f, 1f)] public float edgeAlpha = 0.55f;
    [Tooltip("Kenardaki ışık perdesinin yüksekliği (sahne birimi).")]
    public float wallHeight = 0.18f;

    /// <summary>Every oxygen zone in the scene.</summary>
    public static readonly List<OxygenZone> All = new List<OxygenZone>();

    PlayerVitals player;
    MeshRenderer visual;
    MaterialPropertyBlock block;
    float shownLight = -1f;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // The circle is unlit: dim it at night so it doesn't glow like a lamp in the dark.
    void LateUpdate()
    {
        if (visual == null || DayNightCycle.Instance == null) return;
        float k = Mathf.Lerp(0.28f, 1f, DayNightCycle.Instance.Daylight);
        if (Mathf.Abs(k - shownLight) < 0.01f) return;
        shownLight = k;
        block ??= new MaterialPropertyBlock();
        visual.GetPropertyBlock(block);
        block.SetColor(BaseColorId, new Color(k, k, k, 1f));
        visual.SetPropertyBlock(block);
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => All.Clear();

    /// <summary>True if the point is inside the circle (height is ignored).</summary>
    public bool Contains(Vector3 p, float margin = 0f)
    {
        Vector3 c = transform.position;
        float dx = p.x - c.x, dz = p.z - c.z;
        float r = radius + margin;
        return dx * dx + dz * dz <= r * r;
    }

    /// <summary>True if the point is inside any oxygen zone.</summary>
    public static bool Covers(Vector3 p, float margin = 0f)
    {
        foreach (var z in All) if (z != null && z.isActiveAndEnabled && z.Contains(p, margin)) return true;
        return false;
    }

    void Start()
    {
        player = FindAnyObjectByType<PlayerVitals>();
        if (ground == null) // zones on placed machines: use the map
        {
            var spawner = FindAnyObjectByType<ResourceSpawner>();
            if (spawner != null) ground = spawner.ground;
        }
        BuildVisual();
    }

    void Update()
    {
        // one zone does the check for all of them (it covers every zone), the others skip it
        if (player != null && All.Count > 0 && All[0] == this) player.InOxygenZone = Covers(player.transform.position);
    }

    // ---- visual: terrain-following disc + soft vertical edge -------------------------------------------------

    void BuildVisual()
    {
        if (material == null) return;
        const int rings = 24, segments = 120;
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        Vector3 c = transform.position;
        float lift = radius * 0.004f + 0.01f;

        float GroundY(float x, float z)
        {
            var ray = new Ray(new Vector3(x, c.y + 50f, z), Vector3.down);
            if (ground != null && ground.Raycast(ray, out var h, 200f)) return h.point.y;
            return c.y;
        }
        Color Col(float a) { var k = color; k.a = a; return k; }

        // disc: almost clear inside (a filled tint washed out the ground, grass and machines in it), a soft glow only
        // in the outer quarter and a bright band right at the edge
        verts.Add(new Vector3(c.x, GroundY(c.x, c.z) + lift, c.z) - c);
        cols.Add(Col(fillAlpha * 0.1f));
        for (int r = 1; r <= rings; r++)
        {
            float t = r / (float)rings;
            float rr = radius * t;
            float a = Mathf.Lerp(fillAlpha * 0.1f, fillAlpha * 1.4f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, t)));
            if (r == rings) a = edgeAlpha;
            else if (r == rings - 1) a = Mathf.Lerp(a, edgeAlpha, 0.35f);
            for (int s = 0; s < segments; s++)
            {
                float ang = s * Mathf.PI * 2f / segments;
                float x = c.x + Mathf.Cos(ang) * rr, z = c.z + Mathf.Sin(ang) * rr;
                verts.Add(new Vector3(x, GroundY(x, z) + lift, z) - c);
                cols.Add(Col(a));
            }
        }
        for (int s = 0; s < segments; s++)
        {
            int a = 1 + s, b = 1 + (s + 1) % segments;
            tris.Add(0); tris.Add(b); tris.Add(a);
        }
        for (int r = 1; r < rings; r++)
        {
            int i0 = 1 + (r - 1) * segments, i1 = 1 + r * segments;
            for (int s = 0; s < segments; s++)
            {
                int s1 = (s + 1) % segments;
                tris.Add(i0 + s); tris.Add(i0 + s1); tris.Add(i1 + s);
                tris.Add(i0 + s1); tris.Add(i1 + s1); tris.Add(i1 + s);
            }
        }
        // edge wall: fades out upwards
        int wallStart = verts.Count;
        int edge = 1 + (rings - 1) * segments;
        for (int s = 0; s < segments; s++)
        {
            Vector3 v = verts[edge + s];
            verts.Add(v); cols.Add(Col(edgeAlpha * 0.4f));
            verts.Add(v + Vector3.up * wallHeight); cols.Add(Col(0f));
        }
        for (int s = 0; s < segments; s++)
        {
            int s1 = (s + 1) % segments;
            int b0 = wallStart + s * 2, t0 = b0 + 1, b1 = wallStart + s1 * 2, t1 = b1 + 1;
            tris.Add(b0); tris.Add(t0); tris.Add(b1);
            tris.Add(b1); tris.Add(t0); tris.Add(t1);
        }

        var mesh = new Mesh { name = "OxygenZoneMesh", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();

        var go = new GameObject("Zone Visual");
        go.transform.SetParent(transform, false);
        go.transform.position = c; go.transform.rotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        visual = mr;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.5f, 0.82f, 1f, 0.8f);
        const int n = 64;
        Vector3 prev = transform.position + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, p); prev = p;
        }
    }
}
