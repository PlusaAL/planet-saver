using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Living plant cover that follows the terraforming: around every <see cref="VegetationEmitter"/> (seed pot,
/// seed spreader, flower field, grown tree) grass tufts appear once the planet's Plants value passes
/// <see cref="GrassStart"/> and spread outwards as it rises; flowers bloom among them (near flower fields from
/// Plants 40, everywhere from 150) and young wild trees take root when Plants ≥ 200 and Oxygen ≥ 60.
/// Nothing is a GameObject: positions are generated (deterministic per emitter, so a loaded game looks the same)
/// and drawn with GPU instancing, a few hundred ground raycasts per frame at most. Added to the PlanetSystem's
/// object at runtime. Not drawn while the player is inside the shuttle.
/// Growth is gradual: a newly placed emitter spreads its patch outwards over <see cref="SpreadSeconds"/>, and every
/// new tuft, flower or tree rises out of the ground over a few seconds instead of popping in.
/// </summary>
public class VegetationSystem : MonoBehaviour, TreeTrunkColliders.ISource
{
    /// <summary>Game seconds a new emitter needs to spread its patch to the full size the planet allows.</summary>
    public const float SpreadSeconds = 600f;
    const float GrowInSeconds = 6f, TreeGrowInSeconds = 150f;
    /// <summary>Tufts the spreading edge has passed come up at random within this many seconds, so a spot
    /// thickens gradually instead of the whole patch appearing at once.</summary>
    const float SproutDelaySeconds = 180f;
    public const float GrassStart = 5f, FlowersNearField = 40f, FlowersEverywhere = 150f, TreesPlants = 200f, TreesOxygen = 60f;
    const int GrassPerStrength = 9000;      // most tufts one emitter of strength 1 can have (thick meadows)
    const float TuftsPerPlant = 60f;         // tufts per emitter for each Plants point above GrassStart
    const float MaxRadiusMeters = 80f;       // reach of an emitter of strength 1 at full growth
    const int TreesPerStrength = 30;
    const int MaxGrassTotal = 60000;
    const int RaycastsPerFrame = 600;

    class Source
    {
        public VegetationEmitter emitter;
        public Vector3 position;
        public int seed, grassMade, treesMade, grassTried, treesTried;
        public bool regrow; // rebuilt after a removal: put back what was there without the rising animation
    }

    readonly List<Source> sources = new List<Source>();
    // grass and flowers are kept in 10-unit chunks so only the chunks the camera sees are drawn
    const float ChunkSize = 10f;
    class Chunk
    {
        public readonly List<Matrix4x4> grass = new List<Matrix4x4>();
        public readonly List<Matrix4x4>[] flowers = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
        public Bounds box;
    }
    readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
    readonly List<Matrix4x4> drawGrass = new List<Matrix4x4>(), drawGrassFar = new List<Matrix4x4>();
    // distance bands (world units): full 22-blade tufts near, a 10-blade tuft further out, nothing beyond
    const float GrassNear = 28f, GrassFar = 60f, FlowersFar = 45f;
    readonly List<Matrix4x4>[] drawFlowers = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
    readonly List<Vector3> flowerSpots = new List<Vector3>(); // where the flowers stand (wild butterflies visit them)
    readonly Plane[] planes = new Plane[6];
    int grassTotal, flowerTotal;
    // wild trees: realistic species (NatureAssets) drawn by distance with LODs
    struct TreeRec { public Vector3 pos; public Quaternion rot; public float scale, born, seconds; public int variant; }
    readonly List<TreeRec> treeRecs = new List<TreeRec>();
    SpacingGrid treeGrid;
    PlantBatch treeBatch;

    // plants still rising out of the ground: their matrix is rewritten every frame until fully grown
    struct Growing { public List<Matrix4x4> list; public int index; public Vector3 pos; public Quaternion rot; public float scale, born, seconds; }
    readonly List<Growing> growing = new List<Growing>();
    Bounds bounds;
    bool dirty = true;
    float m = 0.211f; // world units per metre
    Collider ground;
    float nextTargets;
    int grassTarget, treeTarget; float plants, oxygen;

    Mesh grassMesh, grassFarMesh;
    Mesh[] flowerMeshes; // realistic flowers (NatureAssets): aster, daisy, poppy
    Material grassMat, stemMat, centreMat;
    Material[] bloomMats;

    // shared with RegionGreenery (greened regions use the same plants)
    internal Mesh GrassMesh => grassMesh;
    internal Mesh GrassFarMesh => grassFarMesh;
    internal Mesh[] FlowerMeshes => flowerMeshes;
    internal Material GrassMat => grassMat;
    internal Material StemMat => stemMat;
    internal Material CentreMat => centreMat;
    internal Material[] BloomMats => bloomMats;

    /// <summary>How many grass tufts / flowers / wild trees are drawn now (for the weather report and tests).</summary>
    public int GrassCount => grassTotal;
    public int FlowerCount => flowerTotal;
    public int TreeCount => treeRecs.Count;
    public static VegetationSystem Instance { get; private set; }

    /// <summary>Position of the flower with this index (0 … FlowerCount-1); wild butterflies visit them.</summary>
    public bool TryGetFlower(int index, out Vector3 position)
    {
        bool ok = index >= 0 && index < flowerSpots.Count;
        position = ok ? flowerSpots[index] : default;
        return ok;
    }

    void Awake()
    {
        Instance = this;
        BuildMeshes();
        BuildMaterials();
        VegetationEmitter.Changed += MarkDirty;
        TreeTrunkColliders.Register(this);
    }

    /// <summary>Wild trees near a point: (ground position, scale) for <see cref="TreeTrunkColliders"/>.</summary>
    public void TreesNear(Vector3 c, float radius, List<Vector4> into)
    {
        float r2 = radius * radius;
        var regions = RegionSystem.Instance;
        bool regionsReady = regions != null && regions.Ready;
        foreach (var t in treeRecs)
        {
            if (regionsReady && regions.CoverAt(t.pos) > 0.97f) continue; // hidden: the region's woods stand there
            float dx = t.pos.x - c.x, dz = t.pos.z - c.z;
            if (dx * dx + dz * dz < r2) into.Add(new Vector4(t.pos.x, t.pos.y, t.pos.z, t.scale));
        }
    }

    void OnDestroy()
    {
        VegetationEmitter.Changed -= MarkDirty;
        TreeTrunkColliders.Unregister(this);
        if (Instance == this) Instance = null;
    }

    void MarkDirty() => dirty = true;

    // Only a removed / switched-off emitter needs a full rebuild; a new one is just added (the rest keep growing).
    bool OnlyAdded()
    {
        foreach (var s in sources) if (s.emitter == null || !s.emitter.active || !VegetationEmitter.All.Contains(s.emitter)) return false;
        return true;
    }

    void Start()
    {
        var spawner = FindAnyObjectByType<ResourceSpawner>();
        if (spawner != null) ground = spawner.ground;
        var mover = FindAnyObjectByType<AstronautController>();
        var cc = mover != null ? mover.GetComponent<CharacterController>() : null;
        if (cc != null) m = cc.height * mover.transform.lossyScale.y / mover.characterHeightMeters;
    }

    void Update()
    {
        if (ground == null || PlanetSystem.Instance == null) return;
        if (Time.unscaledTime >= nextTargets)
        {
            nextTargets = Time.unscaledTime + 0.5f;
            float p = PlanetSystem.Instance.Get(PlanetStat.Plants), o = PlanetSystem.Instance.Get(PlanetStat.Oxygen);
            if (p < plants - 0.01f) dirty = true; // values went down (a save was loaded): start over
            plants = p; oxygen = o;
            grassTarget = plants > GrassStart ? Mathf.FloorToInt((plants - GrassStart) * TuftsPerPlant) : 0;
            treeTarget = plants >= TreesPlants && oxygen >= TreesOxygen ? Mathf.FloorToInt((plants - TreesPlants) / 12f) + 1 : 0;
        }
        if (dirty) Rebuild();
        Grow();
        Animate();
        UpdateTreeLists();
        if (!InteriorEnvironment.Inside) Draw();
    }

    // ---- placement -----------------------------------------------------------------------------------------------

    void Rebuild()
    {
        dirty = false;
        bool first = true, regrow = false;
        if (OnlyAdded()) first = sources.Count == 0;
        else
        {
            regrow = true;
            sources.Clear(); growing.Clear();
            chunks.Clear(); flowerSpots.Clear(); grassTotal = flowerTotal = 0;
            treeRecs.Clear();
            treeGrid = null;
            bounds = new Bounds();
        }
        foreach (var e in VegetationEmitter.All)
        {
            if (e == null || !e.active || sources.Exists(x => x.emitter == e)) continue;
            var pos = e.transform.position;
            // stable per place: the same spot always grows the same grass
            int seed = Mathf.RoundToInt(pos.x * 73.1f) * 92821 ^ Mathf.RoundToInt(pos.z * 51.7f) * 68917;
            sources.Add(new Source { emitter = e, position = pos, seed = seed, regrow = regrow });
            var b = new Bounds(pos, Vector3.one * MaxRadiusMeters * 2.2f * m * Mathf.Sqrt(e.strength));
            if (first) { bounds = b; first = false; } else bounds.Encapsulate(b);
        }
        bounds.Expand(new Vector3(0f, 40f * m, 0f));
    }

    void Grow()
    {
        int budget = RaycastsPerFrame;
        foreach (var s in sources)
        {
            if (s.emitter == null) { dirty = true; return; }
            float strength = s.emitter.strength;
            int maxGrass = Mathf.RoundToInt(GrassPerStrength * strength);
            float spread = Mathf.Clamp01(s.emitter.Age / SpreadSeconds);   // a new emitter's patch widens slowly
            bool animate = !s.regrow && Time.timeSinceLevelLoad > 5f; // loading a game shows the grown cover at once
            int want = Mathf.Min(maxGrass, Mathf.RoundToInt(grassTarget * strength));
            want = Mathf.Min(want, Mathf.CeilToInt(maxGrass * spread * spread * 0.85f + maxGrass * 0.15f * spread));
            float maxR = MaxRadiusMeters * Mathf.Sqrt(strength) * m;
            while (s.grassTried < want && budget > 0 && grassTotal + flowerTotal < MaxGrassTotal)
            {
                budget--;
                int i = s.grassTried++;
                var rng = new System.Random(s.seed ^ (i * 7919 + 17));
                float u = (float)rng.NextDouble(), a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = maxR * Mathf.Sqrt((i + u) / maxGrass);   // inner tufts first: the patch spreads outwards
                if (!Ground(s.position + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), out var hit)) continue;
                float scale = (0.85f + 0.4f * (float)rng.NextDouble()) * m;
                var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, hit.normal, 0.6f)) * Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                bool flowerHere = (plants >= FlowersEverywhere || (s.emitter.flowers && plants >= FlowersNearField)) && rng.Next(6) == 0;
                var chunk = ChunkAt(hit.point);
                var list = flowerHere ? chunk.flowers[rng.Next(3)] : chunk.grass;
                if (flowerHere) { scale *= 1.15f; flowerSpots.Add(hit.point); flowerTotal++; } else grassTotal++;
                if (animate)
                {
                    float seconds = GrowInSeconds * (0.7f + 0.6f * (float)rng.NextDouble());
                    StartGrowing(list, hit.point, rot, scale, seconds, Time.time + (float)rng.NextDouble() * SproutDelaySeconds);
                }
                else list.Add(Matrix4x4.TRS(hit.point, rot, Vector3.one * scale));
                s.grassMade++;
            }
            if (s.grassTried >= want) s.regrow = false;
            int maxTrees = Mathf.RoundToInt(TreesPerStrength * strength);
            float treeSpread = Mathf.Clamp01((spread - 0.4f) / 0.6f); // trees take root only once the grass is well spread
            int wantTrees = Mathf.Min(maxTrees, Mathf.FloorToInt(treeTarget * strength * treeSpread * treeSpread));
            float grassR = maxR * Mathf.Sqrt(Mathf.Clamp01(s.grassTried / (float)Mathf.Max(1, maxGrass)));
            while (s.treesTried < wantTrees && budget > 0)
            {
                budget--;
                int j = s.treesTried++;
                var rng = new System.Random(s.seed ^ (j * 104729 + 3));
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = Mathf.Max(6f * m, grassR * (0.3f + 0.6f * (float)rng.NextDouble())); // among the grass, not on the machine
                if (!Ground(s.position + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), out var hit)) continue;
                float scale = (0.8f + 0.35f * (float)rng.NextDouble()) * m;
                if (treeGrid == null) treeGrid = new SpacingGrid(7f * m);
                if (!treeGrid.TryAdd(new Vector2(hit.point.x, hit.point.z), 7f * m)) continue; // ≥ 7 m apart, never inside each other
                var tp = hit.point - Vector3.up * 0.05f * m; var tr = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                treeRecs.Add(new TreeRec { pos = tp, rot = tr, scale = scale, variant = rng.Next(NatureAssets.TreeVariants), born = animate ? Time.time : -1000f, seconds = TreeGrowInSeconds });
                s.treesMade++;
            }
            if (budget <= 0) return;
        }
    }

    Chunk ChunkAt(Vector3 p)
    {
        var key = new Vector2Int(Mathf.FloorToInt(p.x / ChunkSize), Mathf.FloorToInt(p.z / ChunkSize));
        if (!chunks.TryGetValue(key, out var c))
        {
            c = new Chunk { box = new Bounds(p, Vector3.zero) };
            chunks[key] = c;
        }
        c.box.Encapsulate(p);
        return c;
    }

    void StartGrowing(List<Matrix4x4> list, Vector3 pos, Quaternion rot, float scale, float seconds, float born)
    {
        list.Add(Matrix4x4.TRS(pos, rot, Vector3.one * 1e-4f)); // nothing to see until it sprouts (not 0: the matrix must stay invertible)
        growing.Add(new Growing { list = list, index = list.Count - 1, pos = pos, rot = rot, scale = scale, born = born, seconds = seconds });
    }

    // Rising plants: scale eases from a speck to full size (a little overshoot for a lively "pop" at the end).
    void Animate()
    {
        float now = Time.time;
        for (int i = growing.Count - 1; i >= 0; i--)
        {
            var g = growing[i];
            if (now < g.born) continue; // not sprouted yet
            float t = Mathf.Clamp01((now - g.born) / g.seconds);
            float k = t < 1f ? 1f - Mathf.Pow(1f - t, 3f) + Mathf.Sin(t * Mathf.PI) * 0.06f : 1f;
            if (g.index < g.list.Count) g.list[g.index] = Matrix4x4.TRS(g.pos, g.rot, Vector3.one * g.scale * Mathf.Max(0.02f, k));
            if (t >= 1f) growing.RemoveAt(i);
        }
    }

    // Wild trees: the trees in view (shadow casters with a margin) by distance (LOD and shadows), every frame.
    void UpdateTreeLists()
    {
        treeBatch.Clear();
        var cam = Camera.main;
        if (cam == null || treeRecs.Count == 0) return;
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        Vector3 cp = cam.transform.position;
        float now = Time.time;
        var regions = RegionSystem.Instance;
        bool regionsReady = regions != null && regions.Ready;
        for (int i = 0; i < treeRecs.Count; i++)
        {
            var t = treeRecs[i];
            if (regionsReady && regions.CoverAt(t.pos) > 0.97f) continue; // a green region's own woods stand there
            float age = (now - t.born) / t.seconds;
            float k = age < 1f ? Mathf.Max(0.02f, 1f - Mathf.Pow(1f - Mathf.Clamp01(age), 3f)) : 1f;
            float h = 20f * t.scale * k; // trees are up to ~20 m tall
            Vector3 c = t.pos + Vector3.up * h * 0.5f;
            float d = new Vector2(t.pos.x - cp.x, t.pos.z - cp.z).magnitude;
            int bucket = PlantBatch.TreeBucket(d);
            float r = h * 0.6f + (bucket <= 1 ? 8f : 0f);
            bool inView = true;
            for (int p = 0; p < 6 && inView; p++) if (planes[p].GetDistanceToPoint(c) < -r) inView = false;
            if (!inView) continue;
            treeBatch.Add(t.variant, bucket, Matrix4x4.TRS(t.pos, t.rot, Vector3.one * t.scale * k));
        }
    }

    // A spot on the map that is not too steep and not covered by something else (shuttle, machines).
    bool Ground(Vector3 at, out RaycastHit hit)
    {
        var ray = new Ray(at + Vector3.up * 30f * m, Vector3.down);
        if (!ground.Raycast(ray, out hit, 200f * m) || hit.normal.y < 0.75f) return false;
        if (Physics.Raycast(ray, out var first, 200f * m, ~0, QueryTriggerInteraction.Ignore) && first.collider != ground && first.point.y > hit.point.y + 0.05f * m) return false;
        return true;
    }

    // ---- drawing ------------------------------------------------------------------------------------------------

    void Draw()
    {
        var cam = Camera.main;
        if (cam == null) return;
        // only the chunks in view (a plant is at most ~1.5 units tall and wide around its root)
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        Vector3 cp = cam.transform.position;
        var regions = RegionSystem.Instance;
        drawGrass.Clear(); drawGrassFar.Clear(); foreach (var f in drawFlowers) f.Clear();
        foreach (var c in chunks.Values)
        {
            var box = c.box; box.Expand(new Vector3(1.5f, 3f, 1.5f));
            float d = Mathf.Sqrt(box.SqrDistance(cp));
            if (d > GrassFar || !GeometryUtility.TestPlanesAABB(planes, box)) continue;
            // a fully green quest region already has its own meadow (RegionGreenery): drawing both doubled the
            // grass around machines and cost ~20 ms of GPU per frame
            if (regions != null && regions.Ready && regions.CoverAt(box.center) > 0.97f) continue;
            (d < GrassNear ? drawGrass : drawGrassFar).AddRange(c.grass);
            if (d < FlowersFar) for (int i = 0; i < 3; i++) drawFlowers[i].AddRange(c.flowers[i]);
        }
        DrawList(grassMesh, 0, grassMat, drawGrass, false);
        DrawList(grassFarMesh, 0, grassMat, drawGrassFar, false);
        for (int c = 0; c < 3; c++)
        {
            DrawList(flowerMeshes[c], 0, stemMat, drawFlowers[c], false);
            DrawList(flowerMeshes[c], 1, bloomMats[c], drawFlowers[c], false);
            DrawList(flowerMeshes[c], 2, centreMat, drawFlowers[c], false);
        }
        if (treeBatch.Count > 0) treeBatch.Draw(NatureAssets.Trees, NatureAssets.TreeBark, NatureAssets.TreeLeaves, bounds);
    }

    void DrawList(Mesh mesh, int sub, Material mat, List<Matrix4x4> list, bool shadows)
    {
        if (list.Count == 0) return;
        var rp = new RenderParams(mat)
        {
            worldBounds = bounds,
            shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
            receiveShadows = true,
        };
        for (int start = 0; start < list.Count; start += 1023)
            Graphics.RenderMeshInstanced(rp, mesh, sub, list, Mathf.Min(1023, list.Count - start), start);
    }

    // ---- meshes and materials (built in code, in metres) --------------------------------------------------------

    void BuildMeshes()
    {
        // grass tuft: 22 curved, folded blades 0.45-0.95 m on a ~0.5 m patch (dark at the root, light at the tips)
        // (2026-12-19: the old tufts were 0.45-0.95 m × scale up to 1.6, thin spiky fountains the user found ugly)
        grassMesh = PlantMeshFactory.Meadow(12345, 44, 0.38f, 0.14f, 0.46f, 3);
        grassFarMesh = PlantMeshFactory.Meadow(12345, 18, 0.38f, 0.16f, 0.44f, 2); // fewer blades for the middle distance
        // realistic flowers and trees (textured, alpha-cutout leaves), shared with RegionGreenery
        NatureAssets.Ensure();
        flowerMeshes = NatureAssets.Flowers;
        treeBatch = PlantBatch.ForTrees();
    }

    void BuildMaterials()
    {
        // Custom/WindPlant: lit, two-sided, bends in the wind on the GPU (no CPU cost for thousands of tufts);
        // _Lite = cheap foliage lighting (wrapped sun + ambient) for the many overlapping blades
        grassMat = new Material(Shader.Find("Custom/WindPlant")) { enableInstancing = true };
        grassMat.SetColor("_BaseColor", new Color(0.47f, 0.7f, 0.27f));
        grassMat.SetFloat("_Smoothness", 0.1f);
        grassMat.SetFloat("_BendHeight", 0.5f); grassMat.SetFloat("_WindStrength", 0.2f); grassMat.SetFloat("_Translucency", 0.2f);
        grassMat.SetFloat("_BackfaceNormal", 0f);
        grassMat.SetFloat("_UpNormal", 0.75f);  // blades are lit almost like the ground under them, so they blend in
        grassMat.SetFloat("_FieldTint", 1f);    // the same light / dark / dry patches as the GroundCover meadow
        grassMat.SetFloat("_Lite", 1f);
        // the flowers' colours come from their head texture
        stemMat = NatureAssets.FlowerStem;
        centreMat = NatureAssets.FlowerCentre;
        bloomMats = new[] { NatureAssets.FlowerHead, NatureAssets.FlowerHead, NatureAssets.FlowerHead };
    }
}
