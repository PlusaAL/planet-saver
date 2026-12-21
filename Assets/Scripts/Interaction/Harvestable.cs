using UnityEngine;

/// <summary>
/// An ore on the map that can be collected with E. It gives a random amount (<see cref="ResourceNode.yield"/>)
/// of its item; when everything has been taken it disappears from the map. If the inventory is full,
/// whatever did not fit stays in the ore.
/// </summary>
[RequireComponent(typeof(ResourceNode))]
public class Harvestable : MonoBehaviour, IInteractable
{
    ResourceNode node;
    int remaining = -1;

    void Awake() => node = GetComponent<ResourceNode>();

    static ItemDefinition advancedDrill;
    static ItemDefinition AdvancedDrill => advancedDrill != null ? advancedDrill : advancedDrill = ItemDatabase.Find("advanced_drill");

    int Remaining
    {
        get
        {
            if (remaining < 0) remaining = Random.Range(Mathf.Max(1, node.yield.x), Mathf.Max(node.yield.x, node.yield.y) + 1)
                                         + Mathf.RoundToInt(ResearchManager.Bonus(ResearchEffect.HarvestYield)); // mining upgrades
            return remaining;
        }
    }

    public bool CanInteract => node != null && node.item != null && Remaining > 0;
    public string VerbKey => "interact.collect";
    public int Priority => 1;
    public string DisplayName => node.item != null ? node.item.DisplayName : ResourceCatalog.ResourceName(node.resourceId);

    public void Interact(PlayerInteractor player)
    {
        // carrying an advanced drill digs out one more each time (the extra one is lost if it doesn't fit)
        int bonus = GuideLibrary.Owned(player.Inventory, AdvancedDrill) > 0 ? 1 : 0;
        int amount = Remaining + bonus;
        int left = player.Inventory.TryAdd(node.item, amount);
        int taken = amount - left;
        remaining = Mathf.Max(0, left - bonus);
        if (taken <= 0)
        {
            ScreenNotice.Show(L10n.Get("inventory.full"), ScreenNotice.Kind.Warning);
            return;
        }
        GameStats.Add(GameStats.OresHarvested, taken);
        Sfx.Play(remaining <= 0 ? Sfx.HarvestBreak : Sfx.Harvest, transform.position);
        if (remaining <= 0) { FxFactory.DustBurst(transform.position, 0.6f, 12); NetWorld.NodeGone(node); Destroy(gameObject); }
        else ScreenNotice.Show(L10n.Get("inventory.full"), ScreenNotice.Kind.Warning);
    }
}
