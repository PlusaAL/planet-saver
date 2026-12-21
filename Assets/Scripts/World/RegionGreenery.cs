using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws what <see cref="RegionSystem"/> greened: a meadow-coloured layer over the ground (the map's own mesh
/// with <c>Custom/GroundCover</c>, reading the region cover mask), grass tufts and flowers streamed in cells
/// around the camera (dense near, thinner further away, nothing kept for the rest of the map), woods of big
/// realistic trees (oak, pine, birch; 260 per region, mostly in groves) and shrubs (850 per region) from
/// <see cref="NatureAssets"/> drawn with LODs by distance, and a light pillar over every region not green yet.
/// Uses <see cref="VegetationSystem"/>'s meshes and materials; GPU instancing, no GameObjects per plant.
/// </summary>
public class RegionGreenery : MonoBehaviour, TreeTrunkColliders.ISource
{
    const float Cell = 8f;                         // world units
    // grass bands around the camera (tufts per 8-unit cell): a dense meadow close by, lighter further out
    const int Candidates = 1300;                   // inner band (< InnerRadius); also the size of each cell's candidate list
    const int NearCount = 620;                     // near band (< NearRadius)
    const int FarCount = 110;                       // tufts per cell further out (a lighter 10-blade tuft)
    const float InnerRadius = 15f, NearRadius = 28f, FarRadius = 56f;
    const float FlowerShare = 0.042f; // of 620 candidates: about as many flowers as before (8% of 300)
    // per region; ×6.25 on 2026-12-19 with the map's area (×2.5 each way), so the woods stay as dense as before
    const int TreesPerRegion = 1600, ShrubsPerRegion = 5300, GrovesPerRegion = 80;
    // world units (1 m ≈ 0.21): trees ≥ ~7 m apart, shrubs ≥ ~1.4 m apart and ≥ ~2.4 m from a trunk
    const float TreeGap = 1.5f, ShrubGap = 0.3f, ShrubTrunkGap = 0.5f;
    const float TreeDrawDistance = 400f;
    const int RaycastBudget = 400;                 // per frame, for new cells
    const float GrowSeconds = 6f, TreeGrowSeconds = 150f, ShrubGrowSeconds = 45f; // trees rise slowly, not in seconds
    const float BeaconHeight = 75f;

    struct Cand { public Vector3 pos; public Quaternion rot; public float scale, threshold; public sbyte flower; }

    class CellData
    {
        public Vector2Int key;
        public Cand[] c;
        public byte[] vis;     // 0 hidden, 1 grass, 2..4 flower kind
        public float[] born;
        public int lod;
        public bool built, seen;
        public readonly List<Bounds> blockers = new List<Bounds>();
        public int blockerSig;
        // drawn instances of this cell (rebuilt when its visibility changes), and its box for camera culling
        public readonly List<Matrix4x4> grassM = new List<Matrix4x4>();
        public readonly List<Matrix4x4>[] flowerM = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
        public Bounds box;
        public bool dirty = true;
        public float coverSig = -1f; // sum of cover samples over the cell: visibility is redone only when it changes
    }

    class Plant { public Vector3 pos; public Quaternion rot; public float scale; public int region, variant; public bool shrub, visible; public float born; public Matrix4x4 mtx; public Vector3 centre; public float radius; }

    /// <summary>The region the quest HUD points at (its pillar shines brighter).</summary>
    public static RegionSystem.Region Highlight;

    RegionSystem rs;
    VegetationSystem veg;
    bool setup;
    Material coverMat, beaconMat;
    readonly List<(RegionSystem.Region region, Transform t, MeshRenderer mr, float alpha)> beacons = new List<(RegionSystem.Region, Transform, MeshRenderer, float)>();
    MaterialPropertyBlock block;

    readonly Dictionary<Vector2Int, CellData> cells = new Dictionary<Vector2Int, CellData>();
    readonly Queue<CellData> pending = new Queue<CellData>();
    readonly List<Vector2Int> removeKeys = new List<Vector2Int>();
    readonly List<Plant> plants = new List<Plant>();

    readonly List<Matrix4x4> grass = new List<Matrix4x4>(), grassFar = new List<Matrix4x4>();
    Mesh grassFarMesh;
    readonly Plane[] planes = new Plane[6];
    readonly List<Matrix4x4>[] flowers = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
    PlantBatch treeBatch, shrubBatch;
    float nextVisibility;
    struct Growing { public CellData cell; public List<Matrix4x4> list; public int index; public Vector3 pos; public Quaternion rot; public float scale, born; }
    readonly List<Growing> growing = new List<Growing>();
    bool listsDirty, treesGrowing, flowersOn;
    int seenVersion = -1;
    float nextScan, nextBlockers, nextTrees;
    int placedCount = -1;
    Vector2Int lastCamCell = new Vector2Int(int.MinValue, 0);
    float m = 0.211f, top, rayLength;

    public int GrassCount => grass.Count + grassFar.Count;
    public int FlowerCount => flowers[0].Count + flowers[1].Count + flowers[2].Count;
    public int TreeCount => treeBatch != null ? treeBatch.Count : 0;
    public int ShrubCount => shrubBatch != null ? shrubBatch.Count : 0;

    void Awake()
    {
        rs = GetComponent<RegionSystem>();
        veg = GetComponent<VegetationSystem>();
        block = new MaterialPropertyBlock();
    }

    void OnDestroy()
    {
        TreeTrunkColliders.Unregister(this);
        foreach (var b in beacons) if (b.t != null) Destroy(b.t.gameObject);
        if (Highlight != null) Highlight = null;
    }

    void Setup()
    {
        setup = true;
        m = rs.UnitsPerMeter;
        var g = rs.Ground;
        top = g.bounds.max.y + 10f; rayLength = g.bounds.size.y + 20f;

        // ---- green layer over the map: the same mesh, drawn on top ----
        coverMat = Resources.Load<Material>("FX/GroundCover");
        coverMat = coverMat != null ? new Material(coverMat) : new Material(Shader.Find("Custom/GroundCover"));
        coverMat.SetTexture("_CoverMask", rs.Mask);
        var r = rs.WorldRect;
        coverMat.SetVector("_CoverRect", new Vector4(r.xMin, r.yMin, 1f / r.width, 1f / r.height));
        // the map's own textures give the meadow the ground's relief and detail
        var groundMat = g.GetComponent<Renderer>() != null ? g.GetComponent<Renderer>().sharedMaterial : null;
        if (groundMat != null)
        {
            foreach (var (from, to) in new[] { ("_BaseMap", "_GroundMap"), ("_BumpMap", "_GroundNormal") })
            {
                if (!groundMat.HasProperty(from) || groundMat.GetTexture(from) == null) continue;
                coverMat.SetTexture(to, groundMat.GetTexture(from));
                coverMat.SetTextureScale(to, groundMat.GetTextureScale(from));
                coverMat.SetTextureOffset(to, groundMat.GetTextureOffset(from));
            }
        }
        var mf = g.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            var go = new GameObject("Region Green Cover");
            go.transform.SetParent(g.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = coverMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        // ---- light pillars ----
        beaconMat = Resources.Load<Material>("FX/Beacon");
        if (beaconMat == null) beaconMat = new Material(Shader.Find("Custom/Beacon"));
        var mesh = BeaconMesh(BeaconHeight, 1.5f, 0.45f);
        foreach (var region in rs.Regions)
        {
            var go = new GameObject("Region Beacon (" + region.nameEn + ")");
            go.transform.position = region.beacon - Vector3.up * 0.5f;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = beaconMat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            beacons.Add((region, go.transform, mr, region.Done ? 0f : 1f));
        }

        // ---- woods: trees in groves (oak, pine or birch) and shrubs, shown once the green reaches them ----
        NatureAssets.Ensure();
        grassFarMesh = veg.GrassFarMesh; // fewer blades for the outer ring
        treeBatch = PlantBatch.ForTrees();
        shrubBatch = PlantBatch.ForShrubs();
        foreach (var region in rs.Regions) Scatter(region, g);
        foreach (var p in plants)
        {
            if (!p.shrub) treeIndex.Add(p);
            var key = WoodKey(p.pos);
            if (!woodCells.TryGetValue(key, out var list)) woodCells[key] = list = new List<Plant>();
            list.Add(p);
        }
        TreeTrunkColliders.Register(this);
    }

    // trees only (no shrubs), for the trunk colliders
    readonly List<Plant> treeIndex = new List<Plant>();
    // all trees and shrubs in 64-unit cells, so each frame only the cells near the camera are looked at
    const float WoodCell = 64f;
    readonly Dictionary<Vector2Int, List<Plant>> woodCells = new Dictionary<Vector2Int, List<Plant>>();
    static Vector2Int WoodKey(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / WoodCell), Mathf.FloorToInt(p.z / WoodCell));

    /// <summary>Visible trees near a point: (ground position, scale) for <see cref="TreeTrunkColliders"/>.</summary>
    public void TreesNear(Vector3 c, float radius, List<Vector4> into)
    {
        float r2 = radius * radius;
        foreach (var t in treeIndex)
        {
            if (!t.visible) continue;
            float dx = t.pos.x - c.x, dz = t.pos.z - c.z;
            if (dx * dx + dz * dz < r2) into.Add(new Vector4(t.pos.x, t.pos.y, t.pos.z, t.scale));
        }
    }

    void Scatter(RegionSystem.Region region, Collider g)
    {
        if (region.texels.Count == 0) return;
        var rng = new System.Random(1000 + region.index * 7919);
        float R() => (float)rng.NextDouble();
        float texel = rs.WorldRect.width / RegionSystem.MaskSize;
        Vector2 RandomSpot()
        {
            var c = rs.TexelCentre(region.texels[rng.Next(region.texels.Count)]);
            return c + new Vector2(R() - 0.5f, R() - 0.5f) * texel;
        }
        var groves = new List<(Vector2 c, int species)>();
        for (int k = 0; k < GrovesPerRegion * 5 && groves.Count < GrovesPerRegion; k++)
        {
            var c = RandomSpot();
            if (rs.WalkAt(c) < 0.95f) continue;
            float r = R();
            groves.Add((c, r < 0.42f ? 0 : r < 0.72f ? 1 : 2));
        }
        if (groves.Count == 0) return;
        // trees at least TreeGap apart (trunks and crowns used to grow inside each other); shrubs keep off the trunks
        var treeGrid = new SpacingGrid(TreeGap);
        var shrubGrid = new SpacingGrid(ShrubGap);
        bool Ground(Vector2 p, float minNormal, out Vector3 at)
        {
            at = default;
            if (rs.WalkAt(p) < 0.9f || rs.RegionAt(new Vector3(p.x, 0f, p.y)) != region) return false;
            if ((p - region.site).magnitude < 6f) return false; // keep the pillar's foot free
            if (!g.Raycast(new Ray(new Vector3(p.x, top, p.y), Vector3.down), out var hit, rayLength) || hit.normal.y < minNormal) return false;
            at = hit.point;
            return true;
        }
        float Gauss() => Mathf.Sqrt(-2f * Mathf.Log(Mathf.Max(1e-4f, R()))) * Mathf.Cos(2f * Mathf.PI * R());

        int trees = 0;
        for (int tries = 0; tries < TreesPerRegion * 8 && trees < TreesPerRegion; tries++)
        {
            Vector2 p; int species;
            if (R() < 0.72f)
            {
                var grove = groves[rng.Next(groves.Count)];
                float a = R() * Mathf.PI * 2f, d = Mathf.Abs(Gauss()) * (5f + 7f * R());
                p = grove.c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                species = R() < 0.88f ? grove.species : rng.Next(3);
            }
            else { p = RandomSpot(); species = rng.Next(3); }
            if (!Ground(p, 0.85f, out var at) || !treeGrid.TryAdd(p, TreeGap)) continue;
            plants.Add(new Plant
            {
                pos = at - Vector3.up * 0.06f * m,
                rot = Quaternion.Euler(0f, R() * 360f, 0f),
                scale = (0.82f + 0.4f * R()) * m,
                region = region.index,
                variant = species * 2 + rng.Next(2),
                born = -1000f,
            });
            trees++;
        }
        int shrubs = 0;
        for (int tries = 0; tries < ShrubsPerRegion * 6 && shrubs < ShrubsPerRegion; tries++)
        {
            Vector2 p; int kind;
            if (R() < 0.55f)
            {
                var grove = groves[rng.Next(groves.Count)];
                float a = R() * Mathf.PI * 2f, d = 5f + 16f * R();
                p = grove.c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                kind = grove.species == 1 && R() < 0.6f ? 2 : (R() < 0.6f ? 0 : 1);
            }
            else { p = RandomSpot(); float r = R(); kind = r < 0.45f ? 0 : r < 0.75f ? 1 : 2; }
            if (!Ground(p, 0.8f, out var at) || treeGrid.Near(p, ShrubTrunkGap) || !shrubGrid.TryAdd(p, ShrubGap)) continue;
            plants.Add(new Plant
            {
                pos = at - Vector3.up * 0.04f * m,
                rot = Quaternion.Euler(0f, R() * 360f, 0f),
                scale = (0.75f + 0.55f * R()) * m,
                region = region.index,
                variant = kind * 2 + rng.Next(2),
                shrub = true,
                born = -1000f,
            });
            shrubs++;
        }
    }

    void Update()
    {
        if (rs == null || !rs.Ready || veg == null || veg.GrassMesh == null) return;
        if (!setup) Setup();
        UpdateBeacons();
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 cp = cam.transform.position;

        bool version = rs.Version != seenVersion;
        bool plantsFlowers = PlanetSystem.Instance != null && PlanetSystem.Instance.Get(PlanetStat.Plants) >= VegetationSystem.FlowersNearField;
        bool flowerSwitch = plantsFlowers != flowersOn;
        flowersOn = plantsFlowers;
        var camCell = new Vector2Int(Mathf.FloorToInt(cp.x / Cell), Mathf.FloorToInt(cp.z / Cell));
        if (version || flowerSwitch || camCell != lastCamCell || Time.unscaledTime >= nextScan)
        {
            bool animate = version && !rs.LastChangeInstant;
            seenVersion = rs.Version;
            lastCamCell = camCell;
            nextScan = Time.unscaledTime + 0.5f;
            Scan(cp, version, flowerSwitch, animate);
        }
        // blockers (machines, furniture, panels) only change when something is placed or removed
        if (Time.unscaledTime >= nextBlockers)
        {
            nextBlockers = Time.unscaledTime + 1f;
            int placedNow = PlacedObject.All.Count;
            if (placedNow != placedCount) { placedCount = placedNow; RefreshBlockers(); }
        }
        BuildPending();
        if (version || Time.unscaledTime >= nextTrees || treesGrowing) { nextTrees = Time.unscaledTime + 1f; UpdateTrees(cp, version && !rs.LastChangeInstant, version || Time.unscaledTime >= nextVisibility); }
        if (listsDirty) RebuildLists();
        Animate();
        if (!InteriorEnvironment.Inside)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            CollectGrass();
            CollectWoods(cp);
            Draw(cp);
        }
    }

    // ---- cells around the camera -------------------------------------------------------------------------------

    // Which cells around the camera have green (and at which density); new cells are queued for building.
    // When the cover mask changed, only cells whose own cover changed (the spreading edge) are redone.
    void Scan(Vector3 cp, bool coverChanged, bool forceAll, bool animate)
    {
        int reach = Mathf.CeilToInt(FarRadius / Cell) + 1;
        var cc = new Vector2Int(Mathf.FloorToInt(cp.x / Cell), Mathf.FloorToInt(cp.z / Cell));
        foreach (var kv in cells) kv.Value.seen = false; // not wanted unless seen again below
        for (int dx = -reach; dx <= reach; dx++)
        for (int dz = -reach; dz <= reach; dz++)
        {
            var key = new Vector2Int(cc.x + dx, cc.y + dz);
            var centre = new Vector3((key.x + 0.5f) * Cell, cp.y, (key.y + 0.5f) * Cell);
            float d = new Vector2(centre.x - cp.x, centre.z - cp.z).magnitude;
            if (d > FarRadius + Cell * 0.7f) continue;
            float sig = CoverSignature(key, out bool any);
            if (!any) continue;
            int lod = d <= InnerRadius ? Candidates : d <= NearRadius ? NearCount : FarCount;
            if (!cells.TryGetValue(key, out var cell))
            {
                cell = new CellData { key = key, lod = lod, seen = true, coverSig = sig };
                cells[key] = cell;
                pending.Enqueue(cell);
                continue;
            }
            cell.seen = true;
            bool lodChanged = cell.lod != lod;
            bool coverMoved = coverChanged && Mathf.Abs(sig - cell.coverSig) > 0.001f;
            cell.lod = lod;
            cell.coverSig = sig;
            if (cell.built && (forceAll || lodChanged || coverMoved)) Visibility(cell, animate);
        }
        removeKeys.Clear();
        foreach (var kv in cells) if (!kv.Value.seen) removeKeys.Add(kv.Key);
        foreach (var k in removeKeys) cells.Remove(k);
        if (removeKeys.Count > 0) listsDirty = true;
    }

    // Sum of the cover at 4×4 points over the cell (finer than a mask texel), and whether any of it is green.
    float CoverSignature(Vector2Int key, out bool any)
    {
        float x0 = key.x * Cell, z0 = key.y * Cell, sum = 0f;
        any = false;
        for (int i = 0; i < 4; i++)
        for (int j = 0; j < 4; j++)
        {
            float c = rs.CoverAt(new Vector3(x0 + i * Cell / 3f, 0f, z0 + j * Cell / 3f));
            sum += c;
            if (c > 0.02f) any = true;
        }
        return sum;
    }

    void BuildPending()
    {
        int budget = RaycastBudget;
        while (pending.Count > 0 && budget > 0)
        {
            var cell = pending.Dequeue();
            if (!cells.TryGetValue(cell.key, out var live) || live != cell) continue; // left the area meanwhile
            budget -= 25;
            Build(cell);
            FindBlockers(cell);
            Visibility(cell, false);
        }
    }

    void Build(CellData cell)
    {
        var g = rs.Ground;
        const int G = 5; // 5×5 height samples, every 2 units
        var h = new float[G * G];
        float x0 = cell.key.x * Cell, z0 = cell.key.y * Cell, step = Cell / (G - 1);
        for (int j = 0; j < G; j++)
        for (int i = 0; i < G; i++)
        {
            var ray = new Ray(new Vector3(x0 + i * step, top, z0 + j * step), Vector3.down);
            h[j * G + i] = g.Raycast(ray, out var hit, rayLength) ? hit.point.y : float.NaN;
        }
        int seed = cell.key.x * 73856093 ^ cell.key.y * 19349663;
        var rng = new System.Random(seed);
        cell.c = new Cand[Candidates];
        cell.vis = new byte[Candidates];
        cell.born = new float[Candidates];
        for (int k = 0; k < Candidates; k++)
        {
            float u = (float)rng.NextDouble() * (G - 1), v = (float)rng.NextDouble() * (G - 1);
            int i = Mathf.Min((int)u, G - 2), j = Mathf.Min((int)v, G - 2);
            float fu = u - i, fv = v - j;
            float a = h[j * G + i], b = h[j * G + i + 1], c = h[(j + 1) * G + i], d = h[(j + 1) * G + i + 1];
            var cand = new Cand { threshold = (float)rng.NextDouble(), flower = -1 };
            float yaw = (float)rng.NextDouble() * 360f;
            cand.scale = (0.85f + 0.4f * (float)rng.NextDouble()) * m;
            if ((float)rng.NextDouble() < FlowerShare) cand.flower = (sbyte)rng.Next(3);
            if (float.IsNaN(a) || float.IsNaN(b) || float.IsNaN(c) || float.IsNaN(d)) { cand.threshold = 2f; cell.c[k] = cand; continue; }
            float y = Mathf.Lerp(Mathf.Lerp(a, b, fu), Mathf.Lerp(c, d, fu), fv);
            float sx = (Mathf.Lerp(b - a, d - c, fv)) / step, sz = (Mathf.Lerp(c - a, d - b, fu)) / step;
            var normal = new Vector3(-sx, 1f, -sz).normalized;
            if (normal.y < 0.75f) cand.threshold = 2f; // too steep
            cand.pos = new Vector3(x0 + u * step, y - 0.02f * m, z0 + v * step);
            cand.rot = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, normal, 0.6f)) * Quaternion.Euler(0f, yaw, 0f);
            cell.c[k] = cand;
        }
        cell.built = true;
    }

    // Big things standing in the cell (shuttle, machines, furniture): no grass inside them. Ores don't count.
    readonly Collider[] overlap = new Collider[32];
    void FindBlockers(CellData cell)
    {
        cell.blockers.Clear();
        var centre = new Vector3((cell.key.x + 0.5f) * Cell, rs.Ground.bounds.center.y, (cell.key.y + 0.5f) * Cell);
        int n = Physics.OverlapBoxNonAlloc(centre, new Vector3(Cell * 0.5f, rs.Ground.bounds.extents.y + 10f, Cell * 0.5f), overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        int sig = 17;
        for (int i = 0; i < n; i++)
        {
            var col = overlap[i];
            if (col == rs.Ground || col is CharacterController) continue;
            if (col.GetComponentInParent<ResourceNode>() != null || col.GetComponentInParent<AstronautController>() != null) continue;
            var b = col.bounds; b.Expand(new Vector3(0.3f * m, 0f, 0.3f * m));
            cell.blockers.Add(b);
            sig = sig * 31 + col.GetHashCode() * 7 + Mathf.RoundToInt(b.center.x * 10f) + Mathf.RoundToInt(b.center.z * 10f);
        }
        cell.blockerSig = sig;
    }

    void RefreshBlockers()
    {
        foreach (var cell in cells.Values)
        {
            if (!cell.built) continue;
            int old = cell.blockerSig;
            FindBlockers(cell);
            if (cell.blockerSig != old) Visibility(cell, false);
        }
    }

    void Visibility(CellData cell, bool animate)
    {
        float now = Time.time;
        int lod = Mathf.Max(0, cell.lod);
        for (int k = 0; k < Candidates; k++)
        {
            byte v = 0;
            var c = cell.c[k];
            if (k < lod && c.threshold <= 1f && rs.CoverAt(c.pos) > c.threshold * 0.85f + 0.1f && !Blocked(cell, c.pos))
                v = c.flower >= 0 && flowersOn && k < NearCount ? (byte)(2 + c.flower) : (byte)1; // same flower density in every band
            if (v != 0 && cell.vis[k] == 0) cell.born[k] = animate ? now - Random.value * 1.5f : -100f;
            cell.vis[k] = v;
        }
        cell.dirty = true;
        listsDirty = true;
    }

    static bool Blocked(CellData cell, Vector3 p)
    {
        foreach (var b in cell.blockers)
            if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z && p.y <= b.max.y && p.y >= b.min.y - 1f) return true;
        return false;
    }

    // Per cell: the instance matrices of its visible tufts and flowers (only cells whose visibility changed).
    void RebuildLists()
    {
        listsDirty = false;
        float now = Time.time;
        foreach (var cell in cells.Values)
        {
            if (!cell.built || !cell.dirty) continue;
            cell.dirty = false;
            growing.RemoveAll(g => g.cell == cell);
            cell.grassM.Clear(); foreach (var f in cell.flowerM) f.Clear();
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int k = 0; k < Candidates; k++)
            {
                byte v = cell.vis[k];
                if (v == 0) continue;
                var c = cell.c[k];
                minY = Mathf.Min(minY, c.pos.y); maxY = Mathf.Max(maxY, c.pos.y);
                var list = v == 1 ? cell.grassM : cell.flowerM[v - 2];
                float s = v == 1 ? (cell.lod == FarCount ? c.scale * 1.15f : c.scale) : c.scale * 1.15f;
                float t = (now - cell.born[k]) / GrowSeconds;
                if (t < 1f)
                {
                    growing.Add(new Growing { cell = cell, list = list, index = list.Count, pos = c.pos, rot = c.rot, scale = s, born = cell.born[k] });
                    list.Add(Matrix4x4.TRS(c.pos, c.rot, Vector3.one * s * Mathf.Max(0.02f, Ease(t))));
                }
                else list.Add(Matrix4x4.TRS(c.pos, c.rot, Vector3.one * s));
            }
            if (minY > maxY) { minY = maxY = 0f; }
            var centre = new Vector3((cell.key.x + 0.5f) * Cell, (minY + maxY) * 0.5f, (cell.key.y + 0.5f) * Cell);
            cell.box = new Bounds(centre, new Vector3(Cell + 1f, maxY - minY + 1.2f, Cell + 1f));
        }
    }

    // Every frame: only the cells the camera can see go into the draw lists.
    void CollectGrass()
    {
        grass.Clear(); grassFar.Clear(); foreach (var f in flowers) f.Clear();
        foreach (var cell in cells.Values)
        {
            if (!cell.built || cell.grassM.Count + cell.flowerM[0].Count + cell.flowerM[1].Count + cell.flowerM[2].Count == 0) continue;
            if (!GeometryUtility.TestPlanesAABB(planes, cell.box)) continue;
            (cell.lod == FarCount ? grassFar : grass).AddRange(cell.grassM);
            for (int i = 0; i < 3; i++) flowers[i].AddRange(cell.flowerM[i]);
        }
    }

    static float Ease(float t) => t <= 0f ? 0.02f : t < 1f ? 1f - Mathf.Pow(1f - t, 3f) + Mathf.Sin(t * Mathf.PI) * 0.06f : 1f;

    void Animate()
    {
        float now = Time.time;
        for (int i = growing.Count - 1; i >= 0; i--)
        {
            var g = growing[i];
            float t = (now - g.born) / GrowSeconds;
            if (g.index < g.list.Count) g.list[g.index] = Matrix4x4.TRS(g.pos, g.rot, Vector3.one * g.scale * Mathf.Max(0.02f, Ease(t)));
            if (t >= 1f) growing.RemoveAt(i);
        }
    }

    // ---- trees -------------------------------------------------------------------------------------------------

    // Which plants the green has reached (every second) and the size of those still rising (while any are).
    void UpdateTrees(Vector3 cp, bool animate, bool checkVisibility)
    {
        float now = Time.time;
        if (checkVisibility) nextVisibility = Time.unscaledTime + 1f;
        treesGrowing = false;
        foreach (var t in plants)
        {
            if (checkVisibility)
            {
                var region = rs.Regions[t.region];
                bool want = region.progress > 0.08f && rs.CoverAt(t.pos) > (t.shrub ? 0.7f : 0.88f)
                            && (t.shrub || TreeClimate.CanGrowAt(t.pos)); // outside the oxygen circles trees wait for the oxygen
                if (want && !t.visible)
                {
                    // something was built here meanwhile: nothing grows through it
                    if (Physics.CheckSphere(t.pos + Vector3.up * 1.2f * m, 0.8f * m, ~0, QueryTriggerInteraction.Ignore) && BlockedByBuilding(t.pos)) continue;
                    t.born = animate ? now - Random.value * (t.shrub ? 4f : 10f) : -1000f;
                    t.mtx = Matrix4x4.zero;
                }
                t.visible = want;
            }
            if (!t.visible) continue;
            float age = (now - t.born) / (t.shrub ? ShrubGrowSeconds : TreeGrowSeconds);
            if (age < 1f || t.mtx.m33 == 0f)
            {
                if (age < 1f) treesGrowing = true;
                float k = Mathf.Max(0.02f, Ease(age));
                t.mtx = Matrix4x4.TRS(t.pos, t.rot, Vector3.one * t.scale * k);
                // bounding sphere in world units (trees ~20 m tall, shrubs ~2 m)
                float h = (t.shrub ? 2.2f : 20f) * t.scale * k;
                t.centre = t.pos + Vector3.up * h * 0.5f;
                t.radius = h * 0.6f;
            }
        }
    }

    // Every frame: visible trees and shrubs into their LOD buckets; those outside the view are skipped
    // (shadow casters keep a margin so shadows from just outside the screen don't pop).
    void CollectWoods(Vector3 cp)
    {
        if (treeBatch == null || shrubBatch == null) return;
        treeBatch.Clear(); shrubBatch.Clear();
        var cam = Camera.main;
        float reach = Mathf.Min(TreeDrawDistance, cam != null ? cam.farClipPlane + 40f : TreeDrawDistance);
        int cr = Mathf.CeilToInt(reach / WoodCell);
        var cc = WoodKey(cp);
        for (int gx = -cr; gx <= cr; gx++)
        for (int gz = -cr; gz <= cr; gz++)
        {
            if (!woodCells.TryGetValue(new Vector2Int(cc.x + gx, cc.y + gz), out var cell)) continue;
            foreach (var t in cell) CollectOne(t, cp);
        }
    }

    void CollectOne(Plant t, Vector3 cp)
    {
        if (!t.visible || t.mtx.m33 == 0f) return;
        float dx = t.pos.x - cp.x, dz = t.pos.z - cp.z;
        float d = Mathf.Sqrt(dx * dx + dz * dz);
        int bucket = t.shrub ? PlantBatch.ShrubBucket(d) : d > TreeDrawDistance ? -1 : PlantBatch.TreeBucket(d);
        if (bucket < 0) return;
        float margin = (!t.shrub && bucket <= 1) || (t.shrub && bucket == 0) ? 8f : 0f;
        if (!InView(t.centre, t.radius + margin)) return;
        if (t.shrub) shrubBatch.Add(t.variant, bucket, t.mtx); else treeBatch.Add(t.variant, bucket, t.mtx);
    }

    bool InView(Vector3 c, float r)
    {
        for (int i = 0; i < 6; i++) if (planes[i].GetDistanceToPoint(c) < -r) return false;
        return true;
    }

    readonly Collider[] treeProbe = new Collider[8];
    bool BlockedByBuilding(Vector3 p)
    {
        int n = Physics.OverlapSphereNonAlloc(p + Vector3.up * 1.2f * m, 0.8f * m, treeProbe, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = treeProbe[i];
            if (c == rs.Ground || c is CharacterController || c.GetComponentInParent<ResourceNode>() != null) continue;
            return true;
        }
        return false;
    }

    // ---- beacons -----------------------------------------------------------------------------------------------

    void UpdateBeacons()
    {
        float dt = Time.unscaledDeltaTime;
        for (int i = 0; i < beacons.Count; i++)
        {
            var b = beacons[i];
            if (b.t == null) continue;
            // Settings > Controls > light pillars can switch them off (they fade out / in)
            float target = b.region.Done || !GameSettings.ShowRegionBeacons ? 0f : 1f;
            b.alpha = Mathf.MoveTowards(b.alpha, target, dt / (GameSettings.ShowRegionBeacons ? 3f : 0.4f));
            bool show = b.alpha > 0.001f && !InteriorEnvironment.Inside;
            if (b.mr.enabled != show) b.mr.enabled = show;
            if (show)
            {
                bool greening = b.region.strength > 0f;
                bool target2 = Highlight == b.region;
                var col = greening ? new Color(0.45f, 1f, 0.55f) : new Color(0.3f, 0.85f, 1f);
                float night = DayNightCycle.Instance != null ? Mathf.Lerp(0.55f, 1f, DayNightCycle.Instance.Daylight) : 1f;
                block.SetColor("_Color", col);
                block.SetFloat("_Intensity", b.alpha * (target2 ? 1.25f : 0.7f) * night);
                block.SetFloat("_Pulse", greening ? 2f : 1f);
                b.mr.SetPropertyBlock(block);
            }
            beacons[i] = b;
        }
    }

    // Open double cylinder: a wide soft glow and a thin bright core. uv.y = height 0..1.
    static Mesh BeaconMesh(float height, float outer, float inner)
    {
        const int Seg = 20;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        foreach (float radius in new[] { outer, inner })
        {
            int start = v.Count;
            for (int s = 0; s <= Seg; s++)
            {
                float a = s / (float)Seg * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(dir * radius); n.Add(dir); uv.Add(new Vector2(s / (float)Seg, 0f));
                v.Add(dir * radius * 0.35f + Vector3.up * height); n.Add(dir); uv.Add(new Vector2(s / (float)Seg, 1f));
            }
            for (int s = 0; s < Seg; s++)
            {
                int a = start + s * 2;
                tri.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
            }
        }
        var mesh = new Mesh { name = "RegionBeacon" };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        mesh.bounds = new Bounds(Vector3.up * height * 0.5f, new Vector3(outer * 2f, height, outer * 2f));
        return mesh;
    }

    // ---- drawing -----------------------------------------------------------------------------------------------

    void Draw(Vector3 cp)
    {
        if (treeBatch == null || grassFarMesh == null) return; // not set up yet
        var near = new Bounds(new Vector3(cp.x, cp.y, cp.z), new Vector3(FarRadius * 2.2f, 400f, FarRadius * 2.2f));
        DrawList(veg.GrassMesh, 0, veg.GrassMat, grass, false, near);
        DrawList(grassFarMesh, 0, veg.GrassMat, grassFar, false, near);
        for (int c = 0; c < 3; c++)
        {
            DrawList(veg.FlowerMeshes[c], 0, veg.StemMat, flowers[c], false, near);
            DrawList(veg.FlowerMeshes[c], 1, veg.BloomMats[c], flowers[c], false, near);
            DrawList(veg.FlowerMeshes[c], 2, veg.CentreMat, flowers[c], false, near);
        }
        var all = rs.Ground.bounds; all.Expand(new Vector3(0f, 60f, 0f));
        treeBatch.Draw(NatureAssets.Trees, NatureAssets.TreeBark, NatureAssets.TreeLeaves, all);
        shrubBatch.Draw(NatureAssets.Shrubs, NatureAssets.ShrubBark, NatureAssets.ShrubLeaves, all);
    }

    static void DrawList(Mesh mesh, int sub, Material mat, List<Matrix4x4> list, bool shadows, Bounds bounds)
    {
        if (list.Count == 0 || mesh == null || mat == null) return;
        var rp = new RenderParams(mat)
        {
            worldBounds = bounds,
            shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
            receiveShadows = true,
        };
        for (int start = 0; start < list.Count; start += 1023)
            Graphics.RenderMeshInstanced(rp, mesh, sub, list, Mathf.Min(1023, list.Count - start), start);
    }
}
