using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A placed power source that makes the machines around it work faster: producers fill up sooner
/// (<see cref="MachineProducer"/>) and terraforming machines push their planet value harder (<see cref="PlanetSystem"/>).
/// - Coal: burns one <see cref="fuel"/> (coal) from its own storage every <see cref="burnSeconds"/>; without coal it stops.
///   E opens the storage (<see cref="StorageLocker"/>).
/// - Solar: works while the sun is up (<see cref="DayNightCycle.Daylight"/>); E tells its state.
/// Bonuses of several sources add up, at most +50% (<see cref="BonusAt"/>). Built by MachineBuilder.Energy.cs.
/// </summary>
public class EnergySource : MonoBehaviour, IMachineGate, IInteractable
{
    public enum Kind { Coal, Solar }

    public Kind kind;
    [Tooltip("Çevredeki makinelere hız katkısı (0,3 = %30 daha hızlı).")]
    public float bonus = 0.3f;
    [Tooltip("Etki yarıçapı (metre).")]
    public float radiusMeters = 16f;
    [Tooltip("Kömür: bir parça kömür kaç saniye yanar.")]
    public float burnSeconds = 240f;
    public ItemDefinition fuel;

    public const float MaxBonus = 0.5f;
    static readonly List<EnergySource> all = new List<EnergySource>();
    public static IReadOnlyList<EnergySource> All => all;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => all.Clear();

    Inventory storage;
    float burnLeft;
    bool warned;

    /// <summary>Burning coal / the sun is up.</summary>
    public bool Working => kind == Kind.Coal ? burnLeft > 0f : (DayNightCycle.Instance == null || DayNightCycle.Instance.Daylight > 0.25f) && !InteriorEnvironment.Inside;

    void Awake()
    {
        storage = GetComponent<Inventory>();
        MachineFx.Ensure(gameObject);
    }

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    void Update()
    {
        if (kind != Kind.Coal || GetComponent<PlacedObject>() == null) return;
        if (NetSession.IsGuest) return; // co-op: coal burns on the host
        if (burnLeft > 0f) burnLeft -= Time.deltaTime;
        if (burnLeft > 0f) return;
        if (storage != null && fuel != null && storage.Remove(fuel, 1)) { burnLeft = burnSeconds; warned = false; return; }
        // out of coal: say so once if the player is near
        if (!warned && Camera.main != null && (Camera.main.transform.position - transform.position).sqrMagnitude < Sq(40f * Sfx.UnitsPerMeter))
        {
            warned = true;
            MachineText.Say(MachineText.Get("energy.no_coal", "Kömür jeneratörünün kömürü bitti: E ile aç ve içine kömür koy."), ScreenNotice.Kind.Warning);
        }
    }

    static float Sq(float v) => v * v;

    /// <summary>Speed-up for a machine at <paramref name="position"/> from all working sources in range (0 … +50%).</summary>
    public static float BonusAt(Vector3 position)
    {
        if (all.Count == 0) return 0f;
        float sum = 0f;
        foreach (var s in all)
        {
            if (s == null || !s.Working || s.GetComponent<PlacedObject>() == null) continue;
            float r = s.radiusMeters * Sfx.UnitsPerMeter;
            if ((s.transform.position - position).sqrMagnitude <= r * r) sum += s.bonus;
        }
        return Mathf.Min(MaxBonus, sum);
    }

    // ---- E (solar; the coal generator opens its storage instead) ------------------------------------------------

    public bool CanInteract => kind == Kind.Solar;
    public string VerbKey => "interact.inspect";
    public int Priority => 1;
    public string DisplayName => MachineText.Get("item.solar_panel", "Güneş Paneli");

    public void Interact(PlayerInteractor player) => MachineText.Say(Status());

    public string Status()
    {
        string pct = Mathf.RoundToInt(bonus * 100f).ToString();
        if (kind == Kind.Solar)
            return Working
                ? string.Format(MachineText.Get("energy.solar_on", "Güneş paneli enerji üretiyor: {0} m içindeki makineler %{1} daha hızlı."), radiusMeters.ToString("0"), pct)
                : MachineText.Get("energy.solar_off", "Güneş paneli şu an çalışmıyor: güneş batmış.");
        return Working
            ? string.Format(MachineText.Get("energy.coal_on", "Kömür jeneratörü çalışıyor: {0} m içindeki makineler %{1} daha hızlı."), radiusMeters.ToString("0"), pct)
            : MachineText.Get("energy.no_coal", "Kömür jeneratörünün kömürü bitti: E ile aç ve içine kömür koy.");
    }
}
