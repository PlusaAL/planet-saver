using UnityEngine;

/// <summary>
/// A storage locker (shuttle interior, or crafted and placed by the player): its own 4×4 inventory that opens
/// with E next to it, like the shuttle storage.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class StorageLocker : MonoBehaviour, IInteractable
{
    [Tooltip("Etkileşim yazısında görünen ad (UI tablosundaki anahtar).")]
    public string nameKey = "storage.locker";

    public Inventory Inventory { get; private set; }

    void Awake() => Inventory = GetComponent<Inventory>();

    public bool CanInteract => true;
    public string VerbKey => "interact.open";
    public int Priority => 1;
    public string DisplayName
    {
        get
        {
            try { var s = L10n.Get(nameKey); if (!string.IsNullOrEmpty(s) && !s.StartsWith("No translation found")) return s; }
            catch (System.Exception) { }
            return "Locker";
        }
    }

    public void Interact(PlayerInteractor player)
    {
        var ui = FindAnyObjectByType<InventoryUI>();
        if (ui == null) return;
        // the panel shows this machine / locker (its name and its item picture), not the chest
        var placed = GetComponent<PlacedObject>();
        var item = ItemDatabase.Find(placed != null && !string.IsNullOrEmpty(placed.itemId) ? placed.itemId : "storage_locker");
        ui.OpenContainer(Inventory, DisplayName, item != null ? item.icon : null);
        Sfx.Play(Sfx.Open, transform.position, 0.8f);
    }
}
