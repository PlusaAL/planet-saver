using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The planet's terraforming values (oxygen, heat, pressure, biomass, water, plants). Every placed
/// <see cref="TerraformMachine"/> adds its technology's <see cref="TerraformingTech.effectPerSecond"/> to its stat
/// while the game runs (not while paused). TerraformIndex is the sum of all of them. Registers itself as
/// <see cref="GuideProgress.PlanetStats"/>, so the guide's planet requirements (e.g. "oxygen 50") use these values.
/// Saved by <see cref="SaveSystem"/> (<see cref="Export"/> / <see cref="Import"/>). Lives on the GuideProgress object.
/// </summary>
public class PlanetSystem : MonoBehaviour, IPlanetStatsProvider
{
    /// <summary>Other things that change the planet (grown trees): they add their per-second rates every frame.</summary>
    public static readonly List<IPlanetContributor> Contributors = new List<IPlanetContributor>();
    static readonly float[] extra = new float[System.Enum.GetValues(typeof(PlanetStat)).Length];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => Contributors.Clear();

    public static PlanetSystem Instance { get; private set; }

    static readonly int Count = System.Enum.GetValues(typeof(PlanetStat)).Length;
    readonly float[] values = new float[Count];

    void Awake()
    {
        Instance = this;
        GuideProgress.PlanetStats = this;
        if (GetComponent<VegetationSystem>() == null) gameObject.AddComponent<VegetationSystem>(); // grass, flowers and wild trees follow the values
        if (GetComponent<InsectSystem>() == null) gameObject.AddComponent<InsectSystem>();         // bees and butterflies around insect machines
        if (GetComponent<WeatherSystem>() == null) gameObject.AddComponent<WeatherSystem>();       // rain once the air holds enough water
        if (GetComponent<DayNightCycle>() == null) gameObject.AddComponent<DayNightCycle>();       // sun, night sky and stars
        if (GetComponent<RegionSystem>() == null) gameObject.AddComponent<RegionSystem>();         // "green Mars" quest regions
        if (GetComponent<QuestSystem>() == null) gameObject.AddComponent<QuestSystem>();           // story quests, achievements, rewards
    }

    void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        if (ReferenceEquals(GuideProgress.PlanetStats, this)) GuideProgress.PlanetStats = null;
    }

    void Update()
    {
        TerraformConsoleUI.Sample(); // history graph of the terraforming index
        float dt = Time.deltaTime;
        if (dt <= 0f || NetSession.IsGuest) return; // co-op: the host's values arrive every second
        float power = ResearchManager.More(ResearchEffect.TerraformPower);
        foreach (var m in TerraformMachine.All)
            if (m != null && m.tech != null && m.Working) values[(int)m.tech.effectStat] += m.tech.effectPerSecond * power * (1f + EnergySource.BonusAt(m.transform.position)) * dt;
        ContributorRates();
        for (int i = 0; i < Count; i++) values[i] += extra[i] * power * dt;
    }

    static void ContributorRates()
    {
        System.Array.Clear(extra, 0, extra.Length);
        foreach (var c in Contributors) c?.AddRates(extra);
    }

    public float Get(PlanetStat stat)
    {
        if (stat != PlanetStat.TerraformIndex) return values[(int)stat];
        float sum = values[(int)PlanetStat.TerraformIndex];
        for (int i = 0; i < Count; i++) if (i != (int)PlanetStat.TerraformIndex) sum += values[i];
        return sum;
    }

    /// <summary>How much a stat grows per second with the machines that stand now.</summary>
    public static float RatePerSecond(PlanetStat stat)
    {
        float r = 0f;
        foreach (var m in TerraformMachine.All)
            if (m != null && m.tech != null && m.Working && (m.tech.effectStat == stat || stat == PlanetStat.TerraformIndex)) r += m.tech.effectPerSecond * (1f + EnergySource.BonusAt(m.transform.position));
        ContributorRates();
        for (int i = 0; i < Count; i++) if (i == (int)stat || stat == PlanetStat.TerraformIndex) r += extra[i];
        return r * ResearchManager.More(ResearchEffect.TerraformPower);
    }

    /// <summary>Sets one value directly (admin /planet).</summary>
    public void Set(PlanetStat stat, float value) { if (stat != PlanetStat.TerraformIndex) values[(int)stat] = Mathf.Max(0f, value); }

    public List<float> Export() => new List<float>(values);

    public void Import(List<float> saved)
    {
        for (int i = 0; i < Count; i++) values[i] = saved != null && i < saved.Count ? saved[i] : 0f;
    }
}

/// <summary>Something that changes planet values every second while it exists (see <see cref="PlanetSystem.Contributors"/>).</summary>
public interface IPlanetContributor
{
    /// <summary>Adds this object's per-second rates to <paramref name="perSecond"/> (indexed by PlanetStat).</summary>
    void AddRates(float[] perSecond);
}
