using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the insects of every working <see cref="InsectColony"/>: bees buzzing in figure-eights around their hive,
/// butterflies fluttering around the butterfly garden, white silk moths over the silkworm farm. Once a butterfly
/// garden works and the planet's Plants value reaches <see cref="WildButterfliesPlants"/>, wild butterflies also
/// visit the flowers of the <see cref="VegetationSystem"/>. Flight paths are formulas of time (no per-insect state),
/// drawn with GPU instancing; colonies far from the camera are skipped. Added to the PlanetSystem's object at runtime;
/// nothing is drawn while the player is inside the shuttle.
/// </summary>
public class InsectSystem : MonoBehaviour
{
    public const float WildButterfliesPlants = 150f;
    const int MaxWild = 60;
    const float DrawDistanceMeters = 140f;

    readonly List<Matrix4x4> beeBody = new List<Matrix4x4>(), beeTail = new List<Matrix4x4>(), beeWing = new List<Matrix4x4>();
    readonly List<Matrix4x4> bugBody = new List<Matrix4x4>();
    readonly List<Matrix4x4>[] butterflyWing = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() }; // 3 colours + moth white

    Mesh sphere, wing;
    Material yellow, dark, beeWingMat;
    Material[] wingMats;
    float m = 0.211f; // world units per metre
    Camera cam;

    public static InsectSystem Instance { get; private set; }
    /// <summary>Insects drawn in the last frame (weather report, tests).</summary>
    public int FlyingCount { get; private set; }

    void Awake()
    {
        Instance = this;
        sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        wing = BuildWing();
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        Material Make(Color c, float smooth, bool twoSided)
        {
            var mat = new Material(lit) { enableInstancing = true };
            mat.SetColor("_BaseColor", c); mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", 0f);
            if (twoSided) { mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true; }
            return mat;
        }
        yellow = Make(new Color(1f, 0.74f, 0.12f), 0.35f, false);
        dark = Make(new Color(0.09f, 0.07f, 0.06f), 0.3f, false);
        beeWingMat = Make(new Color(0.86f, 0.9f, 0.95f), 0.8f, true);
        wingMats = new[]
        {
            Make(new Color(1f, 0.5f, 0.1f), 0.3f, true),   // monarch orange
            Make(new Color(0.25f, 0.55f, 1f), 0.5f, true), // morpho blue
            Make(new Color(1f, 0.9f, 0.3f), 0.3f, true),   // lemon yellow
            Make(new Color(0.95f, 0.93f, 0.88f), 0.2f, true), // silk moth white
        };
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        var mover = FindAnyObjectByType<AstronautController>();
        var cc = mover != null ? mover.GetComponent<CharacterController>() : null;
        if (cc != null) m = cc.height * mover.transform.lossyScale.y / mover.characterHeightMeters;
    }

    // A wing: a rounded flat blade lying in the local xz plane, hinged at the body (x = 0), reaching to x = 1.
    static Mesh BuildWing()
    {
        var v = new List<Vector3> { Vector3.zero };
        var n = new List<Vector3> { Vector3.up };
        var t = new List<int>();
        const int Steps = 10;
        for (int i = 0; i <= Steps; i++)
        {
            float a = Mathf.Lerp(-80f, 80f, i / (float)Steps) * Mathf.Deg2Rad;
            float r = 0.75f + 0.25f * Mathf.Cos(a * 2f);
            v.Add(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r * 0.8f));
            n.Add(Vector3.up);
        }
        for (int i = 1; i <= Steps; i++) t.AddRange(new[] { 0, i + 1, i });
        var mesh = new Mesh { name = "InsectWing" };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    void Update()
    {
        beeBody.Clear(); beeTail.Clear(); beeWing.Clear(); bugBody.Clear();
        foreach (var l in butterflyWing) l.Clear();
        FlyingCount = 0;
        if (InteriorEnvironment.Inside) return;
        if (cam == null) cam = Camera.main;
        Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
        float far = DrawDistanceMeters * m;
        float time = Time.time;
        bool wild = false;

        foreach (var c in InsectColony.All)
        {
            if (c == null || c.swarm <= 0 || !c.Working) continue;
            if (c.kind == InsectColony.Kind.Butterfly) wild = true;
            Vector3 home = c.transform.position;
            if ((home - eye).sqrMagnitude > far * far) continue;
            int seed = Mathf.RoundToInt(home.x * 37.3f) * 92821 ^ Mathf.RoundToInt(home.z * 53.9f); // stable per place
            for (int i = 0; i < c.swarm; i++)
            {
                var rng = new System.Random(seed * 31 + i * 7919);
                float ph = (float)rng.NextDouble() * 100f, rr = (0.25f + 0.75f * (float)rng.NextDouble()) * c.radiusMeters * m;
                float h = (0.6f + 1.6f * (float)rng.NextDouble()) * m;
                switch (c.kind)
                {
                    case InsectColony.Kind.Bee: Bee(home, rr, h, ph, (float)rng.NextDouble(), time); break;
                    case InsectColony.Kind.Butterfly: Butterfly(home, rr, h, ph, rng.Next(3), time, 1f); break;
                    default: Butterfly(home, rr * 0.6f, h * 0.7f, ph, 3, time, 0.7f); break; // silk moths: white, smaller, near the farm
                }
            }
        }

        // wild butterflies over the meadows
        var veg = VegetationSystem.Instance;
        if (wild && veg != null && PlanetSystem.Instance != null && PlanetSystem.Instance.Get(PlanetStat.Plants) >= WildButterfliesPlants)
        {
            int flowers = veg.FlowerCount;
            int count = Mathf.Min(MaxWild, flowers / 12);
            for (int i = 0; i < count; i++)
            {
                if (!veg.TryGetFlower((i * 7919) % flowers, out var at) || (at - eye).sqrMagnitude > far * far) continue;
                var rng = new System.Random(i * 104729 + 11);
                Butterfly(at, (1.5f + 2.5f * (float)rng.NextDouble()) * m, (0.5f + 0.8f * (float)rng.NextDouble()) * m, (float)rng.NextDouble() * 100f, rng.Next(3), time, 1f);
            }
        }

        Draw();
    }

    // A bee: figure-eight loops around the hive, quick wing beat.
    void Bee(Vector3 home, float r, float h, float ph, float speedRnd, float time)
    {
        float speed = 0.5f + 0.4f * speedRnd;
        Vector3 Pos(float t)
        {
            float a = t * speed + ph;
            return home + new Vector3(Mathf.Cos(a) * r, h + Mathf.Sin(t * 2.3f + ph) * 0.25f * m, Mathf.Sin(a * 2f) * r * 0.55f);
        }
        Vector3 p = Pos(time), dir = Pos(time + 0.05f) - p;
        var rot = dir.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(dir) : Quaternion.identity;
        float s = 0.065f * m; // a big bee: easier to see from the third-person camera
        beeBody.Add(Matrix4x4.TRS(p, rot, new Vector3(s, s, s * 1.7f)));
        beeTail.Add(Matrix4x4.TRS(p - rot * Vector3.forward * s * 0.75f, rot, new Vector3(s * 0.75f, s * 0.75f, s * 0.8f)));
        float flap = Mathf.Sin(time * 70f + ph) * 35f;
        var wingPos = p + rot * Vector3.up * s * 0.4f;
        float ws = s * 0.9f;
        beeWing.Add(Matrix4x4.TRS(wingPos, rot * Quaternion.Euler(0f, 0f, flap) * Quaternion.Euler(0f, -25f, 0f), new Vector3(ws, ws, ws)));
        beeWing.Add(Matrix4x4.TRS(wingPos, rot * Quaternion.Euler(0f, 0f, -flap) * Quaternion.Euler(0f, 25f, 0f), new Vector3(-ws, ws, ws)));
        FlyingCount++;
    }

    // A butterfly: slow wandering circles with a bobbing flight and big flapping wings.
    void Butterfly(Vector3 home, float r, float h, float ph, int colour, float time, float size)
    {
        Vector3 Pos(float t)
        {
            float a = t * 0.3f + ph;
            return home + new Vector3(Mathf.Cos(a) * r + Mathf.Sin(t * 0.9f + ph) * 0.4f * m,
                                      h + Mathf.Abs(Mathf.Sin(t * 2.6f + ph)) * 0.35f * m,
                                      Mathf.Sin(a * 1.4f) * r);
        }
        Vector3 p = Pos(time), dir = Pos(time + 0.1f) - p;
        dir.y *= 0.3f;
        var rot = dir.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(dir) : Quaternion.identity;
        float s = 0.075f * m * size;
        bugBody.Add(Matrix4x4.TRS(p, rot, new Vector3(s * 0.5f, s * 0.5f, s * 2.2f)));
        float flap = 15f + Mathf.Sin(time * 11f + ph) * 60f;
        float ws = s * 3.2f;
        var list = butterflyWing[colour];
        list.Add(Matrix4x4.TRS(p, rot * Quaternion.Euler(0f, 0f, flap), new Vector3(ws, ws, ws)));
        list.Add(Matrix4x4.TRS(p, rot * Quaternion.Euler(0f, 0f, -flap), new Vector3(-ws, ws, ws)));
        FlyingCount++;
    }

    void Draw()
    {
        if (FlyingCount == 0) return;
        var bounds = new Bounds(cam != null ? cam.transform.position : Vector3.zero, Vector3.one * DrawDistanceMeters * m * 2.5f);
        DrawList(sphere, yellow, beeBody, bounds);
        DrawList(sphere, dark, beeTail, bounds);
        DrawList(wing, beeWingMat, beeWing, bounds);
        DrawList(sphere, dark, bugBody, bounds);
        for (int i = 0; i < butterflyWing.Length; i++) DrawList(wing, wingMats[i], butterflyWing[i], bounds);
    }

    static void DrawList(Mesh mesh, Material mat, List<Matrix4x4> list, Bounds bounds)
    {
        if (list.Count == 0) return;
        var rp = new RenderParams(mat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
        for (int start = 0; start < list.Count; start += 1023)
            Graphics.RenderMeshInstanced(rp, mesh, 0, list, Mathf.Min(1023, list.Count - start), start);
    }
}
