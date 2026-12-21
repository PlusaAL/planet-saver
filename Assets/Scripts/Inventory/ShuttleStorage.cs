using UnityEngine;

/// <summary>
/// The shuttle's 4×4 storage. Walk up to the shuttle and press E: the inventory screen opens with the
/// player's items on one side and the storage on the other. Starts with <see cref="startingItems"/>
/// (two oxygen tanks, 8 food rations, 8 water pouches and both seed packs).
/// Sits on a small trigger at the ship's cargo hatch (marked by a pulsing ground ring): it only opens there.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class ShuttleStorage : MonoBehaviour, IInteractable
{
    [Tooltip("Etkileşim yazısında görünen ad (UI tablosundaki anahtar).")]
    public string nameKey = "storage.shuttle";
    [Tooltip("Oyun başında depoda olan eşyalar.")]
    public ItemStack[] startingItems;

    public Inventory Inventory { get; private set; }

    void Awake() => Inventory = GetComponent<Inventory>();

    void Start()
    {
        if (startingItems == null || Inventory.UsedSlots > 0) return;
        for (int i = 0; i < startingItems.Length && i < Inventory.SlotCount; i++)
            if (!startingItems[i].IsEmpty) Inventory.Set(i, startingItems[i]);
    }

    public bool CanInteract => true;
    public string VerbKey => "interact.open";
    public int Priority => 0; // the ship is big: anything smaller next to you comes first
    public string DisplayName
    {
        get
        {
            try { var s = L10n.Get(nameKey); if (!string.IsNullOrEmpty(s) && !s.StartsWith("No translation found")) return s; }
            catch (System.Exception) { }
            return "Shuttle";
        }
    }

    public void Interact(PlayerInteractor player)
    {
        var ui = FindAnyObjectByType<InventoryUI>();
        if (ui != null) { ui.OpenContainer(Inventory); Sfx.Play(Sfx.Open, transform.position, 0.8f); }
    }
}
