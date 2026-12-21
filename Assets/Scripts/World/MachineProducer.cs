using UnityEngine;

/// <summary>
/// Puts an item into the machine's own <see cref="Inventory"/> every <see cref="interval"/> seconds of play
/// (ice melter → water, microbe unit → food, planetary drill → a random ore). Stops while the storage is full.
/// The player empties it with E (<see cref="StorageLocker"/> on the same object).
/// </summary>
[RequireComponent(typeof(Inventory))]
public class MachineProducer : MonoBehaviour
{
    [Tooltip("Üretilebilecek eşyalar (birden fazlaysa ağırlığa göre rastgele).")]
    public ItemDefinition[] outputs;
    [Tooltip("Her eşyanın seçilme ağırlığı (boşsa hepsi eşit).")]
    public float[] weights;
    [Tooltip("Kaç saniyede bir üretir (oyun süresi).")]
    [Min(1f)] public float interval = 180f;

    Inventory inventory;
    IMachineGate gate;
    float timer;

    void Awake()
    {
        inventory = GetComponent<Inventory>();
        gate = GetComponent<IMachineGate>(); // e.g. a bee hive makes honey only while there are flowers
        MachineFx.Ensure(gameObject);
    }

    void Update()
    {
        if (outputs == null || outputs.Length == 0 || (gate != null && !gate.Working)) return;
        if (NetSession.IsGuest) return; // co-op: the host's machines produce, the storage contents come from there
        // research upgrades and nearby power (coal generator, solar panel) make it faster
        timer += Time.deltaTime * ResearchManager.More(ResearchEffect.MachineSpeed) * (1f + EnergySource.BonusAt(transform.position));
        if (timer < interval) return;
        timer = 0f;
        var item = Pick();
        if (item != null && inventory.TryAdd(item, 1) == 0) Sfx.Play(Sfx.Produce, transform.position, 0.8f, 0.08f, 20f);
    }

    ItemDefinition Pick()
    {
        float total = 0f;
        for (int i = 0; i < outputs.Length; i++) total += Weight(i);
        float r = Random.value * total;
        for (int i = 0; i < outputs.Length; i++)
        {
            r -= Weight(i);
            if (r <= 0f) return outputs[i];
        }
        return outputs[outputs.Length - 1];
    }

    float Weight(int i) => weights != null && i < weights.Length ? Mathf.Max(0f, weights[i]) : 1f;
}
