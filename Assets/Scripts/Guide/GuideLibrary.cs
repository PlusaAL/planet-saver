using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Finds every guide entry and answers questions about them. Entries are loaded from any "Resources/Guide"
/// folder, so adding a new Recipe / CraftingStation / TerraformingTech asset there is enough to show it.
/// Also compares a recipe's materials with an inventory (for a future crafting system).
/// </summary>
public static class GuideLibrary
{
    public const string ResourcesFolder = "Guide";

    /// <summary>Sub-categories of each tab, in display order (UI table keys).</summary>
    public static readonly string[][] SubCategoryKeys =
    {
        new[] { "guide.sub.basic", "guide.sub.tools", "guide.sub.stations", "guide.sub.structures", "guide.sub.energy", "guide.sub.advanced" },
        new[] { "guide.st.basic", "guide.st.advanced", "guide.st.biolab", "guide.st.techlab", "guide.st.special" },
        new[] { "guide.tf.oxygen", "guide.tf.heat", "guide.tf.pressure", "guide.tf.biology", "guide.tf.water", "guide.tf.vegetation", "guide.tf.advanced" },
    };

    /// <summary>Index of "Production Stations" inside the crafting tab (filled from CraftingStation assets).</summary>
    public const int CraftingStationsSub = 2;

    public static int CraftingSubIndex(Recipe.Category c)
    {
        switch (c)
        {
            case Recipe.Category.BasicCrafting: return 0;
            case Recipe.Category.ToolsAndEquipment: return 1;
            case Recipe.Category.Structures: return 3;
            case Recipe.Category.Energy: return 4;
            default: return 5;
        }
    }

    static List<GuideEntry> all;

    /// <summary>Every entry (loaded once).</summary>
    public static IReadOnlyList<GuideEntry> All
    {
        get
        {
            if (all == null) all = Resources.LoadAll<GuideEntry>(ResourcesFolder).Distinct().ToList();
            return all;
        }
    }

    /// <summary>Forget the cached list (e.g. after creating entries while playing in the Editor).</summary>
    public static void Reload() => all = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => all = null;

    /// <summary>Entries of one tab and sub-category, sorted by order then name.</summary>
    public static List<GuideEntry> Entries(GuideTab tab, int sub)
    {
        IEnumerable<GuideEntry> q;
        if (tab == GuideTab.Crafting && sub == CraftingStationsSub) q = All.OfType<CraftingStation>();
        else q = All.Where(e => e.Tab == tab && e.SubCategory == sub);
        return q.OrderBy(e => e.order).ThenBy(e => e.Name).ToList();
    }

    public static int Count(GuideTab tab, int sub) => Entries(tab, sub).Count;

    /// <summary>Recipes and technologies made at this station.</summary>
    public static List<GuideEntry> MadeAt(CraftingStation station) =>
        All.Where(e => e != station && e.station == station).OrderBy(e => e.Tab).ThenBy(e => e.order).ThenBy(e => e.Name).ToList();

    // ---- materials vs. inventory --------------------------------------------------------------------------

    /// <summary>How many usable (not spoiled) items of this kind the inventory holds.</summary>
    public static int Owned(Inventory inventory, ItemDefinition item)
    {
        if (inventory == null || item == null) return 0;
        int n = 0;
        for (int i = 0; i < inventory.SlotCount; i++)
        {
            var s = inventory.Get(i);
            if (s.item == item && !s.IsSpoiled) n += s.count;
        }
        return n;
    }

    /// <summary>Whether the inventory holds every material of the entry in the needed amounts.</summary>
    public static bool HasMaterials(GuideEntry entry, Inventory inventory)
    {
        if (entry == null || entry.ingredients == null) return false;
        foreach (var ing in entry.ingredients)
            if (ing.item != null && Owned(inventory, ing.item) < Mathf.Max(1, ing.amount)) return false;
        return true;
    }
}
