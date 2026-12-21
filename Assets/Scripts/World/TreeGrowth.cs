using UnityEngine;

/// <summary>
/// A planted tree sapling. It grows only while the planet is warm and wet enough (Heat ≥ <see cref="needHeat"/>,
/// Water ≥ <see cref="needWater"/>); grown, it adds Plants and Oxygen every second (<see cref="IPlanetContributor"/>)
/// and spreads grass around itself (<see cref="VegetationEmitter"/>).
/// The tree grows through three looks (2026-12-19, the user: it should start as a sapling and change as it matures,
/// not be a small grown tree that only gets bigger): a thin sapling with a few twigs (0–35 %), a young tree with a
/// sparse crown (35–70 %), then the woods' realistic grown tree (<see cref="NatureAssets"/>; oak, pine or birch,
/// picked by position) filling out to full size. At each change the old look shrinks away while the new one grows in
/// over a couple of seconds. The young looks come from <see cref="NatureMeshes.Young"/>. Outside an oxygen area it
/// only grows once the planet's oxygen is high enough (<see cref="TreeClimate"/>). The prefab's old cartoon tree is
/// hidden; the support stake and its tie are removed once it is grown, and the sapling settles onto the ground on start.
/// E shows its state. Growth is kept in saves (<see cref="ISavedProgress"/>).
/// </summary>
[RequireComponent(typeof(VegetationEmitter))]
public class TreeGrowth : MonoBehaviour, IInteractable, IPlanetContributor, ISavedProgress
{
    [Tooltip("Büyüyen model (ölçeği büyümeyle artar).")]
    public Transform model;
    [Tooltip("Uygun koşullarda fidandan ağaca kaç saniye (oyun süresi).")]
    [Min(1f)] public float growSeconds = 900f;
    public float needHeat = 10f, needWater = 10f;
    [Tooltip("Olgun ağacın saniyedeki katkısı.")]
    public float plantsPerSecond = 0.15f, oxygenPerSecond = 0.1f;

    float growth;            // 0 = just planted, 1 = grown
    VegetationEmitter emitter;
    readonly Transform[] looks = new Transform[3]; // sapling, young tree, grown tree (children of this object)
    GameObject[] supports;   // stake and tie: gone once the tree stands on its own
    int shown = -1, previous = -1;
    float switchedAt = -100f;
    const float SaplingEnd = 0.35f, YoungEnd = 0.7f, SwitchSeconds = 2.5f;
    // scale of each look over its part of the growth (× its mesh in metres; the grown mesh is 14–23 m tall)
    static readonly Vector2[] LookScale = { new Vector2(0.65f, 1f), new Vector2(0.7f, 1f), new Vector2(0.4f, 0.85f) };

    public bool Grown => growth >= 1f;
    public float Progress { get => growth; set { growth = Mathf.Clamp01(value); Apply(); } }

    void Awake()
    {
        emitter = GetComponent<VegetationEmitter>();
        MachineFx.Ensure(gameObject);
    }

    void Start()
    {
        SettleOnGround();
        var list = new System.Collections.Generic.List<GameObject>();
        if (model != null)
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
                if (mesh.Contains("Sapling")) r.enabled = false;                         // the old cartoon tree
                if (r.name.Contains("TreeStake") || r.name.Contains("TreeTie") || mesh.Contains("TreeStake") || mesh.Contains("TreeTie")) list.Add(r.gameObject);
            }
        supports = list.ToArray();
        BuildTree();
        Apply();
    }

    // The prefab's stake reached below the ground, so placement lifted the whole sapling a little.
    void SettleOnGround()
    {
        var origin = transform.position + Vector3.up * 2f;
        float best = float.NegativeInfinity;
        foreach (var h in Physics.RaycastAll(origin, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && h.point.y > best) best = h.point.y;
        if (float.IsNegativeInfinity(best)) return;
        float gap = transform.position.y - best;
        if (gap > 0.005f && gap < 1f) transform.position -= Vector3.up * gap;
    }

    // young looks are shared by every sapling of the same variant
    static readonly System.Collections.Generic.Dictionary<int, Mesh> youngMeshes = new System.Collections.Generic.Dictionary<int, Mesh>();

    void BuildTree()
    {
        NatureAssets.Ensure();
        if (NatureAssets.Trees == null) return;
        var p = transform.position;
        int hash = Mathf.Abs(Mathf.RoundToInt(p.x * 73.1f) * 31 + Mathf.RoundToInt(p.z * 91.7f));
        int v = hash % NatureAssets.TreeVariants;
        var yaw = Quaternion.Euler(0f, hash % 360, 0f);
        for (int stage = 0; stage < 3; stage++)
        {
            Mesh mesh;
            if (stage == 2) mesh = NatureAssets.Trees[v][0];
            else
            {
                int key = v * 2 + stage;
                if (!youngMeshes.TryGetValue(key, out mesh) || mesh == null)
                    youngMeshes[key] = mesh = NatureMeshes.Young(NatureAssets.SpeciesOf(v), v, stage);
            }
            var go = new GameObject(stage == 0 ? "Sapling" : stage == 1 ? "YoungTree" : "Tree");
            go.transform.SetParent(transform, false);
            go.transform.localRotation = yaw;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { NatureAssets.TreeBark[v], NatureAssets.TreeLeaves[v] };
            if (stage == 0) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            looks[stage] = go.transform;
        }
    }

    static int StageOf(float g) => g < SaplingEnd ? 0 : g < YoungEnd ? 1 : 2;

    float SizeOf(int stage, float g)
    {
        float a = stage == 0 ? 0f : stage == 1 ? SaplingEnd : YoungEnd, b = stage == 0 ? SaplingEnd : stage == 1 ? YoungEnd : 1f;
        float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, g));
        return Mathf.Lerp(LookScale[stage].x, LookScale[stage].y, t) * Sfx.UnitsPerMeter;
    }

    void OnEnable() => PlanetSystem.Contributors.Add(this);
    void OnDisable() => PlanetSystem.Contributors.Remove(this);

    void Update()
    {
        if (previous >= 0) Apply(); // a look is changing: keep the cross-over moving
        if (Grown || !ConditionsMet(out _, out _)) return;
        growth = Mathf.Min(1f, growth + Time.deltaTime / growSeconds * ResearchManager.More(ResearchEffect.TerraformPower));
        Apply();
        if (Grown) { Sfx.Play(Sfx.Grown, transform.position, 1f, 0.03f, 30f); MachineText.Say(StatusText(), ScreenNotice.Kind.Success); GameStats.Add(GameStats.TreesGrown, 1); }
    }

    bool ConditionsMet(out float heat, out float water)
    {
        var ps = PlanetSystem.Instance;
        heat = ps != null ? ps.Get(PlanetStat.Heat) : 0f;
        water = ps != null ? ps.Get(PlanetStat.Water) : 0f;
        return heat >= needHeat && water >= needWater && TreeClimate.CanGrowAt(transform.position);
    }

    void Apply()
    {
        if (looks[0] != null)
        {
            int stage = StageOf(growth);
            if (stage != shown)
            {
                // a loaded save or the first frame shows the right look at once; growing into a new look cross-fades
                if (shown >= 0 && Application.isPlaying && Time.timeSinceLevelLoad > 3f) { previous = shown; switchedAt = Time.time; }
                shown = stage;
            }
            float k = previous >= 0 ? Mathf.Clamp01((Time.time - switchedAt) / SwitchSeconds) : 1f;
            float e = k * k * (3f - 2f * k);
            for (int i = 0; i < 3; i++)
            {
                var look = looks[i];
                bool on = i == shown || (i == previous && k < 1f);
                if (look.gameObject.activeSelf != on) look.gameObject.SetActive(on);
                if (!on) continue;
                // the root's own scale is 1 (it is animated while placing: never divide by it)
                float size = SizeOf(i, growth);
                if (i == shown && previous >= 0) size *= Mathf.Lerp(0.55f, 1f, e);     // the new look grows in
                else if (i == previous) size *= Mathf.Lerp(1f, 0.02f, e);             // the old one shrinks away
                look.localScale = Vector3.one * size;
            }
            if (k >= 1f) previous = -1;
        }
        if (supports != null) foreach (var s in supports) if (s != null && s.activeSelf == Grown) s.SetActive(!Grown);
        if (emitter != null) emitter.SetActive(Grown);
    }

    public void AddRates(float[] perSecond)
    {
        if (!Grown) return;
        perSecond[(int)PlanetStat.Plants] += plantsPerSecond;
        perSecond[(int)PlanetStat.Oxygen] += oxygenPerSecond;
    }

    // ---- E: what is it doing? ----------------------------------------------------------------------------------

    public bool CanInteract => true;
    public string VerbKey => "interact.inspect";
    public int Priority => 1;
    public string DisplayName => MachineText.Get("item.tree_sapling", "Ağaç Fidanı");

    public void Interact(PlayerInteractor player) => MachineText.Say(StatusText());

    public string StatusText()
    {
        if (Grown)
            return string.Format(MachineText.Get("tree.status.grown", "Olgun ağaç: saniyede +{0} bitki, +{1} oksijen. Çevresine çim yayıyor."),
                                 plantsPerSecond.ToString("0.##"), oxygenPerSecond.ToString("0.##"));
        if (ConditionsMet(out float heat, out float water))
            return string.Format(MachineText.Get("tree.status.growing", "Fidan büyüyor: %{0}"), Mathf.FloorToInt(growth * 100f));
        if (heat >= needHeat && water >= needWater) // only the oxygen is missing
            return string.Format(MachineText.Get("tree.status.no_oxygen", "Fidan büyüyemiyor (%{0}): burası oksijen alanının dışında ve gezegenin oksijeni {1}/{2}. Oksijeni yükselt ya da fidanı bir oksijen jeneratörünün alanına dik."),
                                 Mathf.FloorToInt(growth * 100f), (PlanetSystem.Instance != null ? PlanetSystem.Instance.Get(PlanetStat.Oxygen) : 0f).ToString("0"), TreeClimate.OutsideOxygen.ToString("0"));
        return string.Format(MachineText.Get("tree.status.waiting", "Fidan büyüyemiyor (%{0}): sıcaklık {1}/{2}, su {3}/{4}. Isıtıcı ve buz eritici kur."),
                             Mathf.FloorToInt(growth * 100f), heat.ToString("0"), needHeat.ToString("0"), water.ToString("0"), needWater.ToString("0"));
    }
}
