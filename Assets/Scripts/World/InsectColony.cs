using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An insect machine (larva incubator, bee hive, butterfly garden, silkworm farm). It works only while the planet
/// meets its needs (<see cref="needPlants"/> / <see cref="needOxygen"/> / <see cref="needHeat"/>): bees need
/// flowers, silkworms need leaves and warmth. While it works the <see cref="TerraformMachine"/> and
/// <see cref="MachineProducer"/> on the same object run (<see cref="IMachineGate"/>), it adds Biomass, and
/// pollinators make every working vegetation machine <see cref="pollination"/> stronger. Its insects fly around
/// it (<see cref="InsectSystem"/>, drawn with GPU instancing). A chat line tells the player when it stops or starts.
/// </summary>
public class InsectColony : MonoBehaviour, IMachineGate, IPlanetContributor
{
    public enum Kind { Larva, Bee, Butterfly, Silkworm }

    public Kind kind = Kind.Bee;
    [Tooltip("Çalışması için gereken gezegen değerleri.")]
    public float needPlants, needOxygen, needHeat;
    [Tooltip("Çalışırken saniyede eklediği biyokütle.")]
    public float biomassPerSecond = 0.05f;
    [Tooltip("Tozlaşma: çalışan her bitki makinesinin bitki katkısına bu oranda ek (0.15 = %15).")]
    public float pollination;
    [Tooltip("Etrafında uçan böcek sayısı (0 = görünür böcek yok).")]
    public int swarm = 12;
    [Tooltip("Uçuş alanının yarıçapı (metre).")]
    public float radiusMeters = 6f;

    public static readonly List<InsectColony> All = new List<InsectColony>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => All.Clear();

    bool working, known, breathing = true;
    float nextCheck;

    /// <summary>Insects need air: the machine must stand inside an oxygen area (an oxygen generator's or the shuttle's).</summary>
    public bool InOxygen => OxygenZone.Covers(transform.position);

    public bool Working => known ? working : Check();

    void OnEnable() { All.Add(this); PlanetSystem.Contributors.Add(this); }
    void OnDisable() { All.Remove(this); PlanetSystem.Contributors.Remove(this); }

    void Update()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 1f;
        bool before = working, first = !known;
        Check();
        // tell the player when it changes; on the first check only if it can't work (just placed)
        if ((first && !working && PlayerNear()) || (!first && before != working)) MachineText.Say(StatusText(), working ? ScreenNotice.Kind.Success : ScreenNotice.Kind.Warning);
    }

    bool Check()
    {
        var ps = PlanetSystem.Instance;
        breathing = InOxygen;
        working = breathing && ps != null && ps.Get(PlanetStat.Plants) >= needPlants && ps.Get(PlanetStat.Oxygen) >= needOxygen && ps.Get(PlanetStat.Heat) >= needHeat;
        known = true;
        return working;
    }

    bool PlayerNear()
    {
        var p = FindAnyObjectByType<AstronautController>();
        return p != null && (p.transform.position - transform.position).sqrMagnitude < 2500f; // within ~50 units
    }

    public void AddRates(float[] perSecond)
    {
        if (!Working) return;
        perSecond[(int)PlanetStat.Biomass] += biomassPerSecond;
        if (pollination <= 0f) return;
        float plants = 0f;
        foreach (var m in TerraformMachine.All)
            if (m != null && m.tech != null && m.tech.category == TerraformingTech.Category.Vegetation && m.tech.effectStat == PlanetStat.Plants && m.Working)
                plants += m.tech.effectPerSecond;
        perSecond[(int)PlanetStat.Plants] += plants * pollination;
    }

    /// <summary>"Bee hive: working (pollinating +15%)" or what it is waiting for.</summary>
    public string StatusText()
    {
        string name = MachineText.Get(NameKey, kind.ToString());
        if (Working)
            return pollination > 0f
                ? string.Format(MachineText.Get("insect.status.pollinating", "{0} çalışıyor: saniyede +{1} biyokütle, bitki makineleri %{2} daha güçlü (tozlaşma)."), name, biomassPerSecond.ToString("0.##"), Mathf.RoundToInt(pollination * 100f))
                : string.Format(MachineText.Get("insect.status.working", "{0} çalışıyor: saniyede +{1} biyokütle."), name, biomassPerSecond.ToString("0.##"));
        if (!breathing)
            return string.Format(MachineText.Get("insect.status.no_air", "{0} bekliyor: böcekler nefes alamıyor. Onu bir oksijen jeneratörünün mavi alanına taşı."), name);
        var ps = PlanetSystem.Instance;
        var sb = new System.Text.StringBuilder();
        void Need(PlanetStat s, float need)
        {
            if (need <= 0f) return;
            float now = ps != null ? ps.Get(s) : 0f;
            if (now >= need) return;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(MachineText.Get("guide.stat." + s.ToString().ToLowerInvariant(), s.ToString())).Append(' ').Append(now.ToString("0")).Append('/').Append(need.ToString("0"));
        }
        Need(PlanetStat.Plants, needPlants); Need(PlanetStat.Oxygen, needOxygen); Need(PlanetStat.Heat, needHeat);
        return string.Format(MachineText.Get("insect.status.waiting", "{0} bekliyor, böcekler yaşayamıyor: {1}."), name, sb.ToString());
    }

    string NameKey => kind switch
    {
        Kind.Larva => "item.larva_incubator",
        Kind.Bee => "item.bee_hive",
        Kind.Butterfly => "item.butterfly_garden",
        _ => "item.silkworm_farm",
    };
}
