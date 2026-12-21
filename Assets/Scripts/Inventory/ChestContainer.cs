using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A chest on the map with its own 5-slot inventory. It is filled with random loot when it appears
/// (for now random amounts of ores) and opens with E next to it: the inventory screen then shows the
/// player's items on one side and the chest's on the other.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class ChestContainer : MonoBehaviour, IInteractable
{
    [System.Serializable]
    public class Loot
    {
        public ItemDefinition item;
        [Min(0f)] public float weight = 1f;
        public Vector2Int amount = new Vector2Int(1, 5);
    }

    [Tooltip("Sandıktan çıkabilecek eşyalar (ağırlık = ne kadar sık).")]
    public Loot[] loot;
    [Tooltip("Kaç slot dolu çıkacak (en az, en çok).")]
    public Vector2Int filledSlots = new Vector2Int(2, 5);

    /// <summary>Every chest currently on the map.</summary>
    public static readonly HashSet<ChestContainer> All = new HashSet<ChestContainer>();

    public Inventory Inventory { get; private set; }

    public bool CanInteract => true;
    public string VerbKey => "interact.open";
    public int Priority => 1;
    public string DisplayName => ResourceCatalog.ResourceName("chest");

    void Awake() => Inventory = GetComponent<Inventory>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);
    void Start() { if (!NetSession.JoiningOrGuest) Refill(); } // a guest gets the contents from the host when opening it

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => All.Clear();

    /// <summary>Throws away the contents and rolls new random loot (/chestres).</summary>
    public void Refill()
    {
        Inventory.Clear();
        if (loot == null || loot.Length == 0) return;
        int slotsCount = Inventory.SlotCount;
        int fill = Mathf.Clamp(Random.Range(filledSlots.x, filledSlots.y + 1), 0, slotsCount);
        var free = new List<int>();
        for (int i = 0; i < slotsCount; i++) free.Add(i);
        for (int n = 0; n < fill; n++)
        {
            var l = Pick();
            if (l == null || l.item == null) continue;
            int slotIndex = free[Random.Range(0, free.Count)];
            free.Remove(slotIndex);
            int amount = Mathf.Clamp(Random.Range(l.amount.x, l.amount.y + 1), 1, Mathf.Max(1, l.item.maxStack));
            Inventory.Set(slotIndex, new ItemStack(l.item, amount));
        }
    }

    Loot Pick()
    {
        float total = 0f;
        foreach (var l in loot) if (l != null && l.item != null) total += l.weight;
        if (total <= 0f) return null;
        float r = Random.value * total;
        foreach (var l in loot)
        {
            if (l == null || l.item == null) continue;
            r -= l.weight;
            if (r <= 0f) return l;
        }
        return loot[loot.Length - 1];
    }

    bool counted; // each chest counts once for the "open chests" achievement

    public void Interact(PlayerInteractor player)
    {
        if (!counted) { counted = true; GameStats.Add(GameStats.ChestsOpened, 1); }
        NetWorld.RequestContents(Inventory); // co-op guest: the host's contents arrive a moment later
        var ui = FindAnyObjectByType<InventoryUI>();
        if (ui != null) { ui.OpenContainer(Inventory); Sfx.Play(Sfx.Open, transform.position, 0.8f); }
    }
}
