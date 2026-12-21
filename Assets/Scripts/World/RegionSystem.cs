using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>Saved greening of one quest region: its progress, done flag and the green patches (seeds) spreading in it.</summary>
[System.Serializable]
public class RegionSave
{
    public float progress;
    public bool done;
    public List<SeedSave> seeds;
    public float rate, strength;  // online co-op: the host's pace (for the guests' time estimate)
    // saves before 2026-12-19 (one anchor per region): converted on import
    public bool hasAnchor;
    public Vector2 anchor;
}

/// <summary>A green patch spreading from a vegetation machine: where it started and how far its front has come (world units).</summary>
[System.Serializable]
public class SeedSave
{
    public Vector2 pos;
    public float reach;
}

/// <summary>
/// The "green Mars" quest: the crater floor is split into named regions (one around the landing site and a ring
/// of eight around it, nearest-centre cells, so together they cover the whole floor). Placing a vegetation
/// machine (anything with an active <see cref="VegetationEmitter"/>: seed pot, seed spreader, flower field, grown
/// tree…) inside a region makes it a seed: green spreads out from every such machine at a slow, even pace
/// (<see cref="BaseSpeedMeters"/> m/s × <see cref="Speed"/> of its strength × terraforming research), within the
/// machine's region, so one machine greens a region slowly and several machines finish it much sooner (the user chose
/// this on 2026-12-19: the single-anchor front felt too fast, and the region time had to stay sensible on the 2.5×
/// map). Behind each front the ground greens over ~8 minutes (ramp), with a noisy, irregular edge. A region is done
/// when its cover reaches <see cref="DoneCover"/>. Seeds stay when their machine is removed (green never goes back),
/// they just stop spreading. Needs the planet's Plants value above
/// <see cref="VegetationSystem.GrassStart"/>. A greened region
/// adds Plants and Oxygen to the planet; when every region is green the quest is complete.
/// The cover is kept in a small mask texture over the map: <see cref="RegionGreenery"/> paints the ground green
/// with it and grows grass, flowers and trees in it; <see cref="RegionQuestUI"/> shows the quest and the map.
/// Added to the PlanetSystem's object at runtime; saved as <see cref="SaveData.regions"/>.
/// </summary>
public class RegionSystem : MonoBehaviour, IPlanetContributor
{
    public const int MaskSize = 512;
    /// <summary>Front speed of one machine's green patch at strength 1 without research (metres per second).</summary>
    public const float BaseSpeedMeters = 0.2f;
    /// <summary>How much a machine's strength changes its spreading speed: seed pot 0.6 → 0.85×, flower field 1 → 1×, seed spreader 1.5 → 1.2×, capped at 1.25×.</summary>
    public static float Speed(float strength) => Mathf.Clamp(0.6f + 0.4f * strength, 0.85f, 1.25f);
    const float RampSeconds = 480f;     // a spot goes from bare to full green in about this long (at base speed)
    const float NoiseMeters = 110f;     // the front's edge is irregular by up to this much
    const float DoneCover = 0.985f;     // average cover at which a region counts as green (the last specks fill in)
    const float PlantsPerRegion = 0.05f, OxygenPerRegion = 0.025f; // per second, for a fully green region

    public class Region
    {
        public int index;
        public string nameTr, nameEn;
        public Vector2 site;
        public Vector3 beacon;          // ground point at the site
        public float progress;
        public bool done;
        public readonly List<Seed> seeds = new List<Seed>(); // green patches spreading in this region
        public float strength;          // vegetation machines inside now (sum of strengths)
        public int machines;
        public float rate;              // progress per second lately (for the time estimate)
        public bool maskDirty = true;   // its part of the cover mask must be redrawn
        public readonly List<int> texels = new List<int>();
        public bool Done => done;
        public string Name => Tr ? nameTr : nameEn;
        /// <summary>Minutes left at the current pace (-1 when nothing greens it).</summary>
        public float MinutesLeft => strength > 0f && !Done && rate > 1e-6f ? (DoneCover - progress) / rate / 60f : -1f;
    }

    public class Seed
    {
        public Vector2 pos;
        public float reach;             // world units the front has come
        public float speed;             // units per second now (0: its machine is gone or off)
    }

    static readonly string[,] Names =
    {
        { "İniş Ovası", "Landing Plain" },
        { "Kuzey Kumulları", "Northern Dunes" },
        { "Bakır Tepeler", "Copper Hills" },
        { "Gündoğumu Vadisi", "Sunrise Valley" },
        { "Kızıl Kanyon", "Red Canyon" },
        { "Güney Havzası", "Southern Basin" },
        { "Toz Düzlüğü", "Dust Flats" },
        { "Günbatımı Ovası", "Sunset Plain" },
        { "Buzul Yamaçları", "Frost Slopes" },
    };

    public static RegionSystem Instance { get; private set; }
    public readonly List<Region> Regions = new List<Region>();
    public bool Ready { get; private set; }
    /// <summary>Increases whenever the cover mask changes.</summary>
    public int Version { get; private set; }
    /// <summary>True when the last change should appear at once (save loaded, admin command), not grow in.</summary>
    public bool LastChangeInstant { get; private set; }
    /// <summary>Raised when a region starts, finishes or its machines change (for the UI).</summary>
    public event System.Action Changed;

    public Rect WorldRect { get; private set; }   // x,z of the mask
    public Texture2D Mask { get; private set; }
    public Collider Ground { get; private set; }
    public Vector2 Centre { get; private set; }
    public float FloorRadius { get; private set; }
    public float UnitsPerMeter { get; private set; } = 0.211f;

    public int DoneCount { get { int n = 0; foreach (var r in Regions) if (r.Done) n++; return n; } }
    public bool AllDone => Ready && Regions.Count > 0 && DoneCount == Regions.Count;
    /// <summary>Greened share of the whole floor, 0..1.</summary>
    public float Overall { get { if (Regions.Count == 0) return 0f; float s = 0f; foreach (var r in Regions) s += r.progress; return s / Regions.Count; } }

    byte[] owner;     // region per texel (255 = not ground)
    float[] walk;     // how much a texel can be green (0 on steep walls / high rims)
    float[] edgeNoise; // 0 … 1 per texel: delays the front a little here and there, so its edge is irregular
    Vector2[] centres; // world x,z of every texel
    float[] heights;
    float[] cover;
    byte[] maskBytes;
    List<RegionSave> pendingImport;
    float nextTick, lastTick;
    readonly List<Region> anchored = new List<Region>(); // regions that got their first machine this tick
    bool plantsWarned, allAnnounced;
    int playerRegion = -1;
    readonly HashSet<int> visitedHint = new HashSet<int>();
    Transform player;

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");
    static string T(string tr, string en) => Tr ? tr : en;

    void Awake() { Instance = this; }

    void OnEnable() { if (!PlanetSystem.Contributors.Contains(this)) PlanetSystem.Contributors.Add(this); }
    void OnDisable() { PlanetSystem.Contributors.Remove(this); }
    void OnDestroy() { if (Instance == this) Instance = null; }

    IEnumerator Start()
    {
        var spawner = FindAnyObjectByType<ResourceSpawner>();
        if (spawner == null || spawner.ground == null) { enabled = false; yield break; }
        Ground = spawner.ground;
        var mover = FindAnyObjectByType<AstronautController>();
        if (mover != null)
        {
            player = mover.transform;
            var cc = mover.GetComponent<CharacterController>();
            if (cc != null) UnitsPerMeter = cc.height * mover.transform.lossyScale.y / mover.characterHeightMeters;
        }

        // ---- sample the map once (spread over a few frames) ----
        Bounds b = Ground.bounds;
        float size = Mathf.Max(b.size.x, b.size.z);
        WorldRect = new Rect(b.center.x - size * 0.5f, b.center.z - size * 0.5f, size, size);
        float top = b.max.y + 10f, len = b.size.y + 20f;
        float maxY = Mathf.Lerp(b.min.y, b.max.y, spawner.maxHeight01);
        float fadeY = b.size.y * 0.06f;
        int n = MaskSize * MaskSize;
        owner = new byte[n]; walk = new float[n]; heights = new float[n]; cover = new float[n]; maskBytes = new byte[n];
        edgeNoise = new float[n]; centres = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            int x = i % MaskSize, y = i / MaskSize;
            edgeNoise[i] = Mathf.Clamp01((Mathf.PerlinNoise(x * 0.03f + 3.1f, y * 0.03f + 7.7f) + 0.5f * Mathf.PerlinNoise(x * 0.09f + 11.3f, y * 0.09f + 5.2f)) / 1.5f);
        }
        float sx = 0f, sz = 0f; int count = 0;
        for (int i = 0; i < n; i++)
        {
            var p = TexelCentre(i);
            centres[i] = p;
            owner[i] = 255;
            if (Ground.Raycast(new Ray(new Vector3(p.x, top, p.y), Vector3.down), out var hit, len))
            {
                heights[i] = hit.point.y;
                float slope = Mathf.InverseLerp(0.68f, 0.82f, hit.normal.y);
                float high = 1f - Mathf.Clamp01((hit.point.y - maxY) / fadeY);
                walk[i] = slope * high;
                if (walk[i] > 0.5f) { sx += p.x; sz += p.y; count++; }
            }
            else heights[i] = b.min.y;
            if ((i & 4095) == 4095) yield return null;
        }
        if (count == 0) { enabled = false; yield break; }
        float texel = size / MaskSize;
        Centre = new Vector2(sx / count, sz / count);
        FloorRadius = Mathf.Sqrt(count * texel * texel / Mathf.PI);

        // ---- regions: the landing plain in the middle, eight around it ----
        int regionCount = Names.GetLength(0);
        for (int k = 0; k < regionCount; k++)
        {
            Vector2 site = Centre;
            if (k > 0)
            {
                float a = (k - 1) * 45f * Mathf.Deg2Rad; // 0 = north (+z), clockwise
                site = Centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * FloorRadius * 0.62f;
                // pull the site in until it stands on walkable ground
                for (int s = 0; s < 20 && WalkAt(site) < 0.6f; s++) site = Vector2.Lerp(site, Centre, 0.08f);
            }
            var r = new Region { index = k, nameTr = Names[k, 0], nameEn = Names[k, 1], site = site };
            r.beacon = new Vector3(site.x, HeightAt(site), site.y);
            Regions.Add(r);
        }
        for (int i = 0; i < n; i++)
        {
            if (walk[i] <= 0.01f) continue;
            int k = Nearest(TexelCentre(i));
            owner[i] = (byte)k;
            Regions[k].texels.Add(i);
        }

        Mask = new Texture2D(MaskSize, MaskSize, TextureFormat.R8, false, true)
        { name = "RegionCoverMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        Ready = true;
        if (pendingImport != null) { var p = pendingImport; pendingImport = null; Import(p); }
        else RebuildMask(true);

        if (GetComponent<RegionGreenery>() == null) gameObject.AddComponent<RegionGreenery>();
        if (GetComponent<MapExploration>() == null) gameObject.AddComponent<MapExploration>(); // fog of war on the M map
        if (FindAnyObjectByType<RegionQuestUI>() == null) new GameObject("Region Quest UI").AddComponent<RegionQuestUI>();
        Changed?.Invoke();
    }

    // ---- queries ------------------------------------------------------------------------------------------------

    public Vector2 TexelCentre(int i)
    {
        int x = i % MaskSize, y = i / MaskSize;
        return new Vector2(WorldRect.xMin + (x + 0.5f) / MaskSize * WorldRect.width, WorldRect.yMin + (y + 0.5f) / MaskSize * WorldRect.height);
    }

    int TexelAt(Vector2 p)
    {
        int x = Mathf.Clamp(Mathf.FloorToInt((p.x - WorldRect.xMin) / WorldRect.width * MaskSize), 0, MaskSize - 1);
        int y = Mathf.Clamp(Mathf.FloorToInt((p.y - WorldRect.yMin) / WorldRect.height * MaskSize), 0, MaskSize - 1);
        return y * MaskSize + x;
    }

    public float WalkAt(Vector2 p) => walk[TexelAt(p)];
    float HeightAt(Vector2 p) => heights[TexelAt(p)];

    int Nearest(Vector2 p)
    {
        int best = 0; float bd = float.MaxValue;
        for (int k = 0; k < Regions.Count; k++)
        {
            float d = (Regions[k].site - p).sqrMagnitude;
            if (d < bd) { bd = d; best = k; }
        }
        return best;
    }

    /// <summary>The region a world position belongs to (-1 before the map is measured or off the map).</summary>
    public Region RegionAt(Vector3 world)
    {
        if (!Ready || Regions.Count == 0) return null;
        var p = new Vector2(world.x, world.z);
        if (!WorldRect.Contains(p)) return null;
        return Regions[Nearest(p)];
    }

    /// <summary>Region index of a texel (255 = no ground there).</summary>
    public byte OwnerOfTexel(int i) => owner[i];

    /// <summary>How green the ground is at a world position (0..1, bilinear like the shader).</summary>
    public float CoverAt(Vector3 world)
    {
        if (!Ready) return 0f;
        float fx = (world.x - WorldRect.xMin) / WorldRect.width * MaskSize - 0.5f;
        float fy = (world.z - WorldRect.yMin) / WorldRect.height * MaskSize - 0.5f;
        int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, MaskSize - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, MaskSize - 1);
        int x1 = Mathf.Min(x0 + 1, MaskSize - 1), y1 = Mathf.Min(y0 + 1, MaskSize - 1);
        float tx = Mathf.Clamp01(fx - x0), ty = Mathf.Clamp01(fy - y0);
        float a = Mathf.Lerp(cover[y0 * MaskSize + x0], cover[y0 * MaskSize + x1], tx);
        float c = Mathf.Lerp(cover[y1 * MaskSize + x0], cover[y1 * MaskSize + x1], tx);
        return Mathf.Lerp(a, c, ty);
    }

    /// <summary>Nearest region that is not green yet (null when all are), measured from a world position.</summary>
    public Region NextTarget(Vector3 from, Region except = null)
    {
        Region best = null; float bd = float.MaxValue;
        var p = new Vector2(from.x, from.z);
        foreach (var r in Regions)
        {
            if (r.Done || r == except) continue;
            float d = (r.site - p).sqrMagnitude;
            if (r.strength > 0f) d *= 4f; // already greening: suggest an untouched one first
            if (d < bd) { bd = d; best = r; }
        }
        return best;
    }

    // ---- simulation --------------------------------------------------------------------------------------------

    float UnitsPerSecond(float strength, float power) => BaseSpeedMeters * UnitsPerMeter * Speed(strength) * power;
    float RampUnits => BaseSpeedMeters * UnitsPerMeter * RampSeconds;
    float NoiseUnits => NoiseMeters * UnitsPerMeter;

    /// <summary>Co-op guest: the host's regions (seeds, reach, done, pace). Only changed regions are redrawn.</summary>
    public void ApplyRemote(List<RegionSave> saved)
    {
        if (saved == null || !Ready) return;
        bool any = false;
        for (int k = 0; k < Regions.Count && k < saved.Count; k++)
        {
            var r = Regions[k];
            var s = saved[k];
            if (s == null) continue;
            r.rate = s.rate; r.strength = s.strength;
            bool done = s.done || s.progress >= 0.999f;
            if (done != r.done)
            {
                r.done = done; r.maskDirty = true; any = true;
                if (done)
                {
                    r.progress = 1f;
                    MachineText.Say(string.Format(T("{0} artık yemyeşil! ({1}/{2} bölge)", "{0} is lush and green now! ({1}/{2} regions)"), r.Name, DoneCount, Regions.Count), ScreenNotice.Kind.Success);
                    Sfx.Play2D(Sfx.Achievement, 0.9f);
                }
            }
            if (r.done) continue;
            int n = s.seeds != null ? s.seeds.Count : 0;
            if (r.seeds.Count != n) { r.seeds.Clear(); for (int i = 0; i < n; i++) r.seeds.Add(new Seed { pos = s.seeds[i].pos }); r.maskDirty = true; }
            for (int i = 0; i < n; i++)
            {
                var sd = r.seeds[i];
                if (sd.pos != s.seeds[i].pos || Mathf.Abs(sd.reach - s.seeds[i].reach) > 1e-4f) { sd.pos = s.seeds[i].pos; sd.reach = s.seeds[i].reach; r.maskDirty = true; }
            }
            if (r.maskDirty) any = true;
        }
        if (!any) return;
        RebuildMask(false);
        allAnnounced = AllDone;
        Changed?.Invoke();
    }

    void Update()
    {
        if (!Ready || Time.time < nextTick) return;
        if (NetSession.IsGuest) return; // co-op: the host's regions arrive every 2 s (ApplyRemote)
        // game time passed since the last tick (faster with /speed, nothing while paused)
        float now = Time.time;
        float dt = lastTick > 0f ? Mathf.Min(now - lastTick, 30f) : 0f;
        lastTick = now;
        nextTick = now + 0.5f;

        float power = ResearchManager.More(ResearchEffect.TerraformPower);
        anchored.Clear();
        foreach (var r in Regions)
        {
            r.strength = 0f; r.machines = 0;
            foreach (var sd in r.seeds) sd.speed = 0f;
        }
        // every placed vegetation machine is (or becomes) a seed of its region
        foreach (var e in VegetationEmitter.All)
        {
            if (e == null || !e.active || e.GetComponentInParent<PlacedObject>() == null) continue;
            var pos = new Vector2(e.transform.position.x, e.transform.position.z);
            var r = RegionAt(e.transform.position);
            if (r == null) continue;
            r.strength += e.strength; r.machines++;
            if (r.Done) continue;
            Seed seed = null;
            foreach (var sd in r.seeds) if ((sd.pos - pos).sqrMagnitude < 2.25f) { seed = sd; break; }
            if (seed == null)
            {
                if (r.seeds.Count == 0 && r.progress <= 0f) anchored.Add(r);
                seed = new Seed { pos = pos };
                r.seeds.Add(seed);
                r.maskDirty = true;
            }
            seed.speed = Mathf.Max(seed.speed, UnitsPerSecond(e.strength, power));
        }

        bool plantsOk = PlanetSystem.Instance == null || PlanetSystem.Instance.Get(PlanetStat.Plants) > VegetationSystem.GrassStart;
        bool changed = anchored.Count > 0, stateChanged = anchored.Count > 0;
        foreach (var r in Regions)
        {
            if (r.Done || r.strength <= 0f) { r.rate = 0f; continue; }
            if (!plantsOk)
            {
                if (!plantsWarned)
                {
                    plantsWarned = true;
                    MachineText.Say(T("Bölge yeşillenemiyor: gezegenin bitki değeri çok düşük. Önce tohum saksısı gibi makinelerle bitki değerini yükselt.",
                        "The region can't turn green: the planet's plant level is too low. Raise it first with machines like the seed pot."), ScreenNotice.Kind.Warning);
                }
                r.rate = 0f;
                continue;
            }
            foreach (var sd in r.seeds) if (sd.speed > 0f) { sd.reach += sd.speed * dt; r.maskDirty = true; changed = true; }
        }

        if (changed)
        {
            var before = progressBefore;
            for (int k = 0; k < Regions.Count; k++) before[k] = Regions[k].progress;
            RebuildMask(false);
            for (int k = 0; k < Regions.Count; k++)
            {
                var r = Regions[k];
                if (dt > 0f && !r.Done) r.rate = Mathf.Lerp(r.rate, Mathf.Max(0f, r.progress - before[k]) / dt, 0.15f);
                if (!r.Done && r.progress >= DoneCover)
                {
                    r.done = true; r.progress = 1f; r.maskDirty = true; stateChanged = true;
                    MachineText.Say(string.Format(T("{0} artık yemyeşil! ({1}/{2} bölge)", "{0} is lush and green now! ({1}/{2} regions)"), r.Name, DoneCount, Regions.Count), ScreenNotice.Kind.Success);
                    Sfx.Play2D(Sfx.Achievement, 0.9f);
                    GameStats.Add(GameStats.RegionsGreened, 1);
                }
            }
            if (stateChanged) RebuildMask(false); // fill in the finished region's last specks
        }
        foreach (var r in anchored)
            MachineText.Say(string.Format(T("{0} yeşillenmeye başladı. Her bitki makinesi kendi çevresinden yeşillendirir: ne kadar çok makine, o kadar hızlı.", "{0} has started to turn green. Every plant machine greens its own surroundings: more machines, faster."), r.Name), ScreenNotice.Kind.Info);

        if (stateChanged) Changed?.Invoke();

        if (AllDone && !allAnnounced)
        {
            allAnnounced = true;
            MachineText.Say(T("Tebrikler! Mars'ın bütün bölgeleri yeşillendi: Mars artık yaşanabilir bir gezegen!",
                "Congratulations! Every region of Mars is green: Mars is a habitable planet now!"), ScreenNotice.Kind.Success);
            Sfx.Play2D(Sfx.Achievement, 1f);
        }

        // a hint the first time the player walks into a bare region
        if (player != null && !InteriorEnvironment.Inside)
        {
            var here = RegionAt(player.position);
            int idx = here != null ? here.index : -1;
            if (idx != playerRegion)
            {
                playerRegion = idx;
                if (here != null && !here.Done && here.machines == 0 && visitedHint.Add(idx) && Time.timeSinceLevelLoad > 8f)
                    MachineText.Say(string.Format(T("{0} bölgesine girdin. Burayı yeşillendirmek için bir bitki makinesi yerleştir.",
                        "You entered {0}. Place a plant machine here to turn it green."), here.Name), ScreenNotice.Kind.Info);
            }
        }
    }

    readonly float[] progressBefore = new float[16];

    // Cover of one texel from a region's seeds (0..1, before the walkability factor).
    float CoverOf(Region r, int i, float ramp, float noise)
    {
        float best = 0f;
        Vector2 c = centres[i];
        float delay = edgeNoise[i] * noise;
        foreach (var sd in r.seeds)
        {
            if (sd.reach <= 0f) continue;
            float lead = sd.reach - delay;
            if (lead <= 0f) continue;
            float dx = c.x - sd.pos.x, dy = c.y - sd.pos.y;
            float d2 = dx * dx + dy * dy;
            if (d2 >= lead * lead) continue;
            float v = (lead - Mathf.Sqrt(d2)) / ramp;
            if (v >= 1f) return 1f;
            if (v > best) best = v;
        }
        return best;
    }

    // Redraws the cover of the regions that changed (all of them when instant: load, admin, start), updates their
    // progress (average cover) and uploads the mask.
    void RebuildMask(bool instant)
    {
        float ramp = RampUnits, noise = NoiseUnits;
        foreach (var r in Regions)
        {
            if (!instant && !r.maskDirty) continue;
            r.maskDirty = false;
            float sum = 0f;
            foreach (int i in r.texels)
            {
                float c = r.Done ? 1f : r.seeds.Count == 0 ? 0f : CoverOf(r, i, ramp, noise);
                sum += c;
                c *= walk[i];
                cover[i] = c;
                maskBytes[i] = (byte)Mathf.RoundToInt(c * 255f);
            }
            if (!r.Done) r.progress = r.texels.Count > 0 ? sum / r.texels.Count : 0f;
        }
        Mask.SetPixelData(maskBytes, 0);
        Mask.Apply(false);
        LastChangeInstant = instant;
        Version++;
    }

    public void AddRates(float[] perSecond)
    {
        foreach (var r in Regions)
        {
            perSecond[(int)PlanetStat.Plants] += PlantsPerRegion * r.progress;
            perSecond[(int)PlanetStat.Oxygen] += OxygenPerRegion * r.progress;
        }
    }

    // ---- admin and saves ---------------------------------------------------------------------------------------

    // A front distance for one seed at the region's site that gives about this progress (admin command, old saves).
    float ReachFor(Region r, Vector2 at, float progress)
    {
        var tmp = new Seed { pos = at };
        r.seeds.Clear(); r.seeds.Add(tmp);
        float lo = 0f, hi = 0f;
        foreach (int i in r.texels) hi = Mathf.Max(hi, (centres[i] - at).magnitude);
        hi += NoiseUnits + RampUnits;
        float ramp = RampUnits, noise = NoiseUnits;
        for (int it = 0; it < 14; it++)
        {
            tmp.reach = (lo + hi) * 0.5f;
            float sum = 0f;
            foreach (int i in r.texels) sum += CoverOf(r, i, ramp, noise);
            float p = r.texels.Count > 0 ? sum / r.texels.Count : 0f;
            if (p < progress) lo = tmp.reach; else hi = tmp.reach;
        }
        return (lo + hi) * 0.5f;
    }

    /// <summary>Sets a region's greening (0..1) at once (admin command). index -1 = every region.</summary>
    public void SetProgress(int index, float progress)
    {
        if (!Ready) return;
        progress = Mathf.Clamp01(progress);
        foreach (var r in Regions)
        {
            if (index >= 0 && r.index != index) continue;
            r.seeds.Clear(); r.rate = 0f;
            r.done = progress >= DoneCover;
            if (r.done) r.progress = 1f;
            else if (progress > 0f) { float reach = ReachFor(r, r.site, progress); r.seeds[0].reach = reach; } // ReachFor leaves one seed at the site
            else r.progress = 0f;
        }
        allAnnounced = AllDone;
        RebuildMask(true);
        Changed?.Invoke();
    }

    public List<RegionSave> Export()
    {
        var list = new List<RegionSave>();
        foreach (var r in Regions)
        {
            var save = new RegionSave { progress = r.progress, done = r.done, rate = r.rate, strength = r.strength, seeds = new List<SeedSave>() };
            foreach (var sd in r.seeds) save.seeds.Add(new SeedSave { pos = sd.pos, reach = sd.reach });
            list.Add(save);
        }
        return list;
    }

    public void Import(List<RegionSave> saved)
    {
        if (saved == null) return;
        if (!Ready) { pendingImport = saved; return; }
        for (int k = 0; k < Regions.Count; k++)
        {
            var r = Regions[k];
            var s = k < saved.Count ? saved[k] : null;
            r.seeds.Clear(); r.rate = 0f;
            r.done = s != null && (s.done || s.progress >= 0.999f);
            r.progress = r.done ? 1f : s != null ? Mathf.Clamp01(s.progress) : 0f;
            if (s == null || r.done) continue;
            bool legacy = (s.seeds == null || s.seeds.Count == 0) && s.hasAnchor; // JsonUtility gives old saves an empty list
            if (!legacy && s.seeds != null) foreach (var sd in s.seeds) r.seeds.Add(new Seed { pos = sd.pos, reach = Mathf.Max(0f, sd.reach) });
            else if (legacy && s.progress > 0f) { float reach = ReachFor(r, s.anchor, s.progress); r.seeds[0].reach = reach; } // old save: one anchor
        }
        allAnnounced = AllDone;
        RebuildMask(true);
        Changed?.Invoke();
    }
}
