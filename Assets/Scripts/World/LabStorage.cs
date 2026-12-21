using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>
/// Lab devices with a storage (E opens it like a locker, with the device's own name and picture):
/// - <see cref="Mode.Sterilize"/> (sterilization chamber): perishable items inside (food, water, oxygen tanks,
///   circuit boards…) are cleaned and made fresh again, also spoiled ones: full freshness in
///   <see cref="SterilizeSeconds"/>.
/// - <see cref="Mode.Freeze"/> (liquid nitrogen tank): nothing inside spoils; time stands still for it.
/// The first time each kind is opened a notice explains what it does.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class LabStorage : MonoBehaviour, IInteractable
{
    public enum Mode { Sterilize, Freeze }
    public Mode mode;
    public const float SterilizeSeconds = 30f;

    Inventory inventory;
    float last;
    static readonly bool[] hinted = new bool[2];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { hinted[0] = hinted[1] = false; }

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");
    static string T(string tr, string en) => Tr ? tr : en;

    void Awake() { inventory = GetComponent<Inventory>(); last = GameClock.Now; }

    public bool CanInteract => true;
    public string VerbKey => "interact.open";
    public int Priority => 1;
    public string DisplayName { get { var item = Item; return item != null ? item.DisplayName : name; } }

    ItemDefinition Item
    {
        get
        {
            var placed = GetComponent<PlacedObject>();
            return ItemDatabase.Find(placed != null && !string.IsNullOrEmpty(placed.itemId) ? placed.itemId : mode == Mode.Sterilize ? "lab_sterilizer" : "lab_cryo_tank");
        }
    }

    public void Interact(PlayerInteractor player)
    {
        var ui = FindAnyObjectByType<InventoryUI>();
        if (ui == null) return;
        var item = Item;
        ui.OpenContainer(inventory, DisplayName, item != null ? item.icon : null);
        Sfx.Play(Sfx.Open, transform.position, 0.8f);
        if (!hinted[(int)mode])
        {
            hinted[(int)mode] = true;
            MachineText.Say(mode == Mode.Sterilize
                ? T("Sterilizasyon kabini: içine koyduğun yiyecek, su ve oksijen tüpleri 30 saniyede tamamen tazelenir. Bozulmuş olanlar bile temizlenip yeniden kullanılabilir olur.",
                    "Sterilization chamber: food, water and oxygen tanks put inside become fully fresh in 30 seconds, even spoiled ones.")
                : T("Sıvı azot tankı: içine koyduğun hiçbir şey bozulmaz. Yiyecek ve suyu uzun süre saklamak için kullan.",
                    "Liquid nitrogen tank: nothing stored inside spoils. Use it to keep food and water for a long time."), ScreenNotice.Kind.Info);
        }
    }

    void Update()
    {
        if (NetSession.IsGuest) return; // co-op: the host's chamber does it, the contents come from there
        float now = GameClock.Now;
        float dt = now - last;
        if (dt < 1f) return; // once a second is enough
        last = now;
        for (int i = 0; i < inventory.size; i++)
        {
            var s = inventory.Get(i);
            if (s.IsEmpty || !s.Perishable) continue;
            float full = s.item.ShelfLifeSeconds * ItemStack.ShelfLifeMultiplier;
            if (mode == Mode.Freeze)
            {
                if (s.spoilAt > 0f && s.spoilAt > now - dt) s.spoilAt += dt; // the clock stops inside (spoiled stays spoiled)
            }
            else
            {
                float start = Mathf.Max(s.spoilAt, now); // spoiled items start from "just fresh enough"
                s.spoilAt = Mathf.Min(now + full, start + dt * full / SterilizeSeconds);
            }
            inventory.Set(i, s);
        }
    }
}
