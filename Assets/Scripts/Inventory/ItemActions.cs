/// <summary>
/// Using items. Everything that consumes an item goes through here, so spoiled items can never be used.
/// </summary>
public static class ItemActions
{
    public enum UseResult { Used, NotUsable, Spoiled, NotNeeded, Empty, Placed, NoRoom, LightOn, LightOff, NeedsOxygen, TreeNeedsOxygen }

    /// <summary>
    /// Uses one item from the slot: food fills hunger, water fills thirst, an oxygen tank fills oxygen (to full),
    /// and one item is removed; a flashlight turns its light on / off; furniture and machines are placed. Nothing happens if the item is spoiled, can't be used, or the bar is already full.
    /// </summary>
    public static UseResult TryUse(Inventory inventory, int index, PlayerVitals vitals)
    {
        if (inventory == null || vitals == null) return UseResult.Empty;
        var stack = inventory.Get(index);
        if (stack.IsEmpty) return UseResult.Empty;
        if (!stack.item.Usable) return UseResult.NotUsable;
        if (stack.IsSpoiled) return UseResult.Spoiled;

        if (stack.item.Placeable)
        {
            if (!Placement.TryPlace(stack.item.placePrefab, vitals.transform, stack.item.id))
                return Placement.LastFailure == Placement.Failure.NeedsOxygen ? UseResult.NeedsOxygen
                     : Placement.LastFailure == Placement.Failure.TreeNeedsOxygen ? UseResult.TreeNeedsOxygen : UseResult.NoRoom;
            inventory.RemoveAt(index, 1);
            GameStats.Add("placed." + stack.item.id, 1);
            if (stack.item.category == ItemDefinition.Category.Machine) GameStats.Add(GameStats.MachinesPlaced, 1);
            return UseResult.Placed; // SpawnPop plays the sound
        }

        if (stack.item.useEffect == ItemDefinition.UseEffect.ToggleLight) // the flashlight is not used up
        {
            Sfx.Play2D(Sfx.UiClick);
            return PlayerFlashlight.Toggle(vitals.gameObject) ? UseResult.LightOn : UseResult.LightOff;
        }

        VitalType type;
        switch (stack.item.useEffect)
        {
            case ItemDefinition.UseEffect.RestoreHunger: type = VitalType.Hunger; break;
            case ItemDefinition.UseEffect.RestoreThirst: type = VitalType.Thirst; break;
            case ItemDefinition.UseEffect.RestoreOxygen: type = VitalType.Oxygen; break;
            default: return UseResult.NotUsable;
        }
        if (vitals.Get(type) >= vitals.GetMax(type) - 0.5f) return UseResult.NotNeeded;

        vitals.Set(type, vitals.GetMax(type));
        inventory.RemoveAt(index, 1);
        GameStats.Add(GameStats.ItemsConsumed, 1);
        Sfx.Play2D(Sfx.Consume);
        return UseResult.Used;
    }
}
