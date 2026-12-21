using UnityEngine;

/// <summary>
/// Crafting from the guide (B): a <see cref="Recipe"/> turns its ingredients from the player's inventory into its
/// output item; a <see cref="CraftingStation"/>'s ingredients are its build cost and building it makes its recipes
/// craftable. Stations are not objects in the world yet: building one just marks it as available
/// (<see cref="GuideProgress.MarkBuilt"/>), and the basic workbench comes with the shuttle.
/// A <see cref="TerraformingTech"/> with a machine item is first researched (needs a satellite station, see
/// <see cref="MachineInfo.UplinkOnline"/>), then crafted like a recipe into its machine.
/// Spoiled items never count as ingredients.
/// </summary>
public static class Crafting
{
    public enum Result { Ok, Locked, StationMissing, MissingMaterials, NoSpace, NoOutput, AlreadyBuilt, NotCraftable, NeedsResearch, NoUplink }

    static GuideProgress Progress => GuideProgress.Instance;
    static bool Unlocked(GuideEntry e) => Progress == null ? e.startsUnlocked : Progress.IsUnlocked(e);
    static bool Built(CraftingStation s) => s == null || (Progress == null ? s.startsBuilt : Progress.IsBuilt(s));
    static bool Free => AdminMode.Creative; // /god: no locks, stations or materials needed, nothing is taken

    /// <summary>Whether the entry can be crafted / built right now, and if not, why.</summary>
    public static Result Check(GuideEntry e, Inventory inv)
    {
        if (e == null || inv == null) return Result.NotCraftable;
        if (e is Recipe r)
        {
            if (r.outputItem == null) return Result.NoOutput;
            if (Free) return Simulate(r, r.outputItem, r.outputAmount, inv, apply: false) ? Result.Ok : Result.NoSpace;
            if (!Unlocked(r)) return Result.Locked;
            if (!Built(r.station)) return Result.StationMissing;
            if (!GuideLibrary.HasMaterials(r, inv)) return Result.MissingMaterials;
            return Simulate(r, r.outputItem, r.outputAmount, inv, apply: false) ? Result.Ok : Result.NoSpace;
        }
        if (e is TerraformingTech t)
        {
            if (t.machineItem == null) return Result.NotCraftable;
            if (Free) return Simulate(t, t.machineItem, 1, inv, apply: false) ? Result.Ok : Result.NoSpace;
            var status = Progress != null ? Progress.Status(t)
                : !t.startsUnlocked ? GuideProgress.TechStatus.Locked
                : t.startsResearched ? GuideProgress.TechStatus.Craftable : GuideProgress.TechStatus.Researchable;
            if (status == GuideProgress.TechStatus.Locked) return Result.Locked;
            if (status == GuideProgress.TechStatus.Researchable) return MachineInfo.UplinkOnline ? Result.NeedsResearch : Result.NoUplink;
            if (!Built(t.station)) return Result.StationMissing;
            if (!GuideLibrary.HasMaterials(t, inv)) return Result.MissingMaterials;
            return Simulate(t, t.machineItem, 1, inv, apply: false) ? Result.Ok : Result.NoSpace;
        }
        if (e is CraftingStation st)
        {
            if (Built(st)) return Result.AlreadyBuilt;
            if (Free) return Result.Ok;
            if (!Unlocked(st)) return Result.Locked;
            if (!GuideLibrary.HasMaterials(st, inv)) return Result.MissingMaterials;
            return Result.Ok;
        }
        return Result.NotCraftable;
    }

    /// <summary>Crafts the recipe (or builds the station) if <see cref="Check"/> allows it.</summary>
    public static Result Craft(GuideEntry e, Inventory inv)
    {
        var result = Check(e, inv);
        if (result != Result.Ok) return result;
        if (e is Recipe r) Simulate(r, r.outputItem, r.outputAmount, inv, apply: true);
        else if (e is TerraformingTech t) Simulate(t, t.machineItem, 1, inv, apply: true);
        else if (e is CraftingStation st)
        {
            var slots = Snapshot(inv);
            if (!Free) TakeIngredients(st, slots);
            WriteBack(inv, slots);
            Progress?.MarkBuilt(st);
        }
        GameStats.Add(GameStats.ItemsCrafted, 1);
        return Result.Ok;
    }

    /// <summary>Researches a terraforming technology (needs a satellite station), after which it can be crafted.</summary>
    public static Result Research(TerraformingTech t, Inventory inv)
    {
        var result = Check(t, inv);
        if (result != Result.NeedsResearch) return result;
        Progress?.MarkResearched(t);
        return Result.Ok;
    }

    // Takes the ingredients and adds the output on a copy of the inventory; writes it back only if everything fits.
    static bool Simulate(GuideEntry r, ItemDefinition outputItem, int amount, Inventory inv, bool apply)
    {
        var slots = Snapshot(inv);
        if (!Free && !TakeIngredients(r, slots)) return false;
        var output = ItemStack.New(outputItem, Mathf.Max(1, amount));
        int left = output.count, max = Mathf.Max(1, output.item.maxStack);
        for (int i = 0; i < slots.Length && left > 0; i++)
        {
            if (!slots[i].CanMergeWith(output) || slots[i].count >= max) continue;
            int add = Mathf.Min(left, max - slots[i].count);
            slots[i].count += add; left -= add;
        }
        for (int i = 0; i < slots.Length && left > 0; i++)
        {
            if (!slots[i].IsEmpty) continue;
            int add = Mathf.Min(left, max);
            slots[i] = new ItemStack(output.item, add, output.spoilAt); left -= add;
        }
        if (left > 0) return false;
        if (apply) WriteBack(inv, slots);
        return true;
    }

    /// <summary>Takes every ingredient from the inventory, or nothing if something is missing (spoiled items don't count).</summary>
    public static bool TryTake(Ingredient[] ingredients, Inventory inv)
    {
        if (inv == null) return false;
        var slots = Snapshot(inv);
        if (!TakeIngredients(ingredients, slots)) return false;
        WriteBack(inv, slots);
        return true;
    }

    /// <summary>Whether the inventory holds every ingredient (fresh items only).</summary>
    public static bool HasAll(Ingredient[] ingredients, Inventory inv)
    {
        if (inv == null) return false;
        return TakeIngredients(ingredients, Snapshot(inv));
    }

    static bool TakeIngredients(GuideEntry e, ItemStack[] slots) => TakeIngredients(e.ingredients, slots);

    static bool TakeIngredients(Ingredient[] ingredients, ItemStack[] slots)
    {
        if (ingredients == null) return true;
        foreach (var ing in ingredients)
        {
            if (ing.item == null) continue;
            int need = Mathf.Max(1, ing.amount);
            for (int i = slots.Length - 1; i >= 0 && need > 0; i--)
            {
                if (slots[i].item != ing.item || slots[i].IsSpoiled) continue;
                int take = Mathf.Min(need, slots[i].count);
                slots[i].count -= take; need -= take;
                if (slots[i].count <= 0) slots[i] = ItemStack.Empty;
            }
            if (need > 0) return false;
        }
        return true;
    }

    static ItemStack[] Snapshot(Inventory inv)
    {
        var s = new ItemStack[inv.SlotCount];
        for (int i = 0; i < s.Length; i++) s[i] = inv.Get(i);
        return s;
    }

    static void WriteBack(Inventory inv, ItemStack[] slots)
    {
        for (int i = 0; i < slots.Length; i++) inv.Set(i, slots[i]);
    }
}
