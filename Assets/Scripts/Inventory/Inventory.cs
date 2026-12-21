using System;
using UnityEngine;

/// <summary>Game time used for spoiling (seconds since the game scene started; pauses with Time.timeScale).</summary>
/// <summary>
/// Game time in seconds since the game (not the session) started. Loading a save continues the clock from the
/// saved value, so spoil times stored in items stay correct.
/// </summary>
public static class GameClock
{
    static float offset;
    public static float Now => Time.time + offset;

    /// <summary>Makes <see cref="Now"/> read <paramref name="now"/> at this moment (used when loading a save).</summary>
    public static void SetNow(float now) => offset = now - Time.time;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => offset = 0f;
}

/// <summary>
/// A number of one item in a slot. Empty when <see cref="item"/> is null or <see cref="count"/> is 0.
/// Perishable items (food, water, oxygen tanks, circuit boards) carry the game time they spoil at; a whole stack
/// spoils together. Spoiled items can be moved or dropped but never used.
/// </summary>
[Serializable]
public struct ItemStack
{
    public ItemDefinition item;
    public int count;
    [Tooltip("Bozulacağı oyun zamanı (sn). 0 = henüz atanmadı (eklenince taze başlar).")]
    public float spoilAt;

    public ItemStack(ItemDefinition item, int count) { this.item = item; this.count = count; spoilAt = 0f; }
    public ItemStack(ItemDefinition item, int count, float spoilAt) { this.item = item; this.count = count; this.spoilAt = spoilAt; }

    /// <summary>A fresh stack: perishable items start their shelf life now.</summary>
    public static ItemStack New(ItemDefinition item, int count) =>
        new ItemStack(item, count, item != null && item.Perishable ? GameClock.Now + item.ShelfLifeSeconds * ShelfLifeMultiplier : 0f);

    /// <summary>Food preservation research makes new items last longer.</summary>
    public static float ShelfLifeMultiplier => ResearchManager.More(ResearchEffect.ShelfLife);

    public bool IsEmpty => item == null || count <= 0;
    public bool Perishable => item != null && item.Perishable;
    public bool IsSpoiled => Perishable && spoilAt > 0f && GameClock.Now >= spoilAt;
    public float RemainingSeconds => Perishable ? Mathf.Max(0f, spoilAt - GameClock.Now) : float.PositiveInfinity;
    /// <summary>1 = fresh, 0 = spoiled.</summary>
    public float Freshness01 => Perishable ? Mathf.Clamp01(RemainingSeconds / Mathf.Max(1f, item.ShelfLifeSeconds * ShelfLifeMultiplier)) : 1f;

    /// <summary>Stacks with a missing spoil time (e.g. set up in the Editor) start fresh.</summary>
    public ItemStack Normalized() => Perishable && spoilAt <= 0f ? New(item, count) : this;

    /// <summary>Whether two stacks may become one (same item; a spoiled stack never mixes with a fresh one).</summary>
    public bool CanMergeWith(ItemStack other) => !IsEmpty && !other.IsEmpty && item == other.item && IsSpoiled == other.IsSpoiled;

    public static readonly ItemStack Empty = default;
}

/// <summary>
/// A set of item slots: the player's 5×5 inventory (25 slots), a chest (5) or a storage (shuttle, lockers, machine
/// storages, cryo tank: 4×4 = 16; they were 3×3 before 2026-12-19 and grow on load, see <see cref="StorageSize"/>).
/// Items stack up to their <see cref="ItemDefinition.maxStack"/>. When perishable stacks merge, the older
/// spoil time wins. The UI listens to <see cref="Changed"/>.
/// </summary>
[DisallowMultipleComponent]
public class Inventory : MonoBehaviour
{
    // The player's inventory grid (5×5; testers asked for more room).
    public const int Columns = 5;
    public const int Rows = 5;
    public const int Size = Columns * Rows;
    /// <summary>Storages (shuttle storage, lockers, machine storages, cryo tank) are 4×4. Old 3×3 (9-slot) ones grow to it.</summary>
    public const int StorageSize = 16;
    const int OldStorageSize = 9;

    [Tooltip("Slot sayısı (oyuncu 25, sandık 5, depolar 16).")]
    [Min(1)] public int size = Size;
    [SerializeField] ItemStack[] slots = new ItemStack[Size];

    /// <summary>Raised after any slot changes.</summary>
    public event Action Changed;
    /// <summary>Raised after any slot of any inventory changes (online co-op sends shared containers to the others).</summary>
    public static event Action<Inventory> AnyChanged;

    void Notify() { Changed?.Invoke(); AnyChanged?.Invoke(this); }

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => AnyChanged = null;

    public int SlotCount => slots.Length;

    void Awake()
    {
        if (size == OldStorageSize) size = StorageSize; // prefabs / scene objects made as 3×3 storages
        if (slots == null || slots.Length != size) Array.Resize(ref slots, size);
        for (int i = 0; i < slots.Length; i++) if (!slots[i].IsEmpty) slots[i] = slots[i].Normalized();
    }

    /// <summary>Changes the number of slots, keeping the items that still fit (used to match the player's grid).</summary>
    public void Resize(int newSize)
    {
        newSize = Mathf.Max(1, newSize);
        if (slots != null && slots.Length == newSize && size == newSize) return;
        size = newSize;
        Array.Resize(ref slots, newSize);
        Notify();
    }

    public ItemStack Get(int index) => slots[index];

    public void Set(int index, ItemStack stack)
    {
        slots[index] = stack.IsEmpty ? ItemStack.Empty : stack.Normalized();
        Notify();
    }

    public void Swap(int a, int b)
    {
        if (a == b) return;
        (slots[a], slots[b]) = (slots[b], slots[a]);
        Notify();
    }

    /// <summary>Empties every slot.</summary>
    public void Clear()
    {
        for (int i = 0; i < slots.Length; i++) slots[i] = ItemStack.Empty;
        Notify();
    }

    /// <summary>Takes <paramref name="amount"/> items out of one slot (e.g. one food ration eaten).</summary>
    public void RemoveAt(int index, int amount)
    {
        var s = slots[index];
        s.count -= amount;
        slots[index] = s.count > 0 ? s : ItemStack.Empty;
        Notify();
    }

    /// <summary>
    /// Moves the stack in <paramref name="from"/>[a] onto <paramref name="to"/>[b] (also between inventories):
    /// same item → merges as much as fits; otherwise the two slots swap.
    /// </summary>
    public static void Move(Inventory from, int a, Inventory to, int b)
    {
        if (from == null || to == null || (from == to && a == b)) return;
        var src = from.slots[a];
        var dst = to.slots[b];
        if (src.IsEmpty) return;
        if (dst.CanMergeWith(src) && dst.count < Mathf.Max(1, dst.item.maxStack))
        {
            int moved = Mathf.Min(src.count, dst.item.maxStack - dst.count);
            dst.count += moved;
            if (dst.Perishable) dst.spoilAt = Mathf.Min(dst.spoilAt, src.spoilAt);
            src.count -= moved;
            to.slots[b] = dst;
            from.slots[a] = src.count > 0 ? src : ItemStack.Empty;
        }
        else
        {
            from.slots[a] = dst.IsEmpty ? ItemStack.Empty : dst;
            to.slots[b] = src;
        }
        from.Notify();
        if (to != from) to.Notify();
    }

    public int UsedSlots
    {
        get { int n = 0; foreach (var s in slots) if (!s.IsEmpty) n++; return n; }
    }

    public int Count(ItemDefinition item)
    {
        int n = 0;
        foreach (var s in slots) if (s.item == item) n += s.count;
        return n;
    }

    /// <summary>Adds fresh items: fills existing stacks first, then empty slots. Returns how many did not fit.</summary>
    public int TryAdd(ItemDefinition item, int count) => TryAdd(ItemStack.New(item, count));

    /// <summary>Adds a stack keeping its freshness (picked up, taken from a chest). Returns how many did not fit.</summary>
    public int TryAdd(ItemStack stack)
    {
        if (stack.item == null) return Mathf.Max(0, stack.count);
        if (stack.count <= 0) return 0;
        stack = stack.Normalized();
        int count = stack.count;
        int max = Mathf.Max(1, stack.item.maxStack);
        for (int i = 0; i < slots.Length && count > 0; i++)
        {
            if (!slots[i].CanMergeWith(stack) || slots[i].count >= max) continue;
            int add = Mathf.Min(count, max - slots[i].count);
            slots[i].count += add; count -= add;
            if (stack.Perishable) slots[i].spoilAt = Mathf.Min(slots[i].spoilAt, stack.spoilAt);
        }
        for (int i = 0; i < slots.Length && count > 0; i++)
        {
            if (!slots[i].IsEmpty) continue;
            int add = Mathf.Min(count, max);
            slots[i] = new ItemStack(stack.item, add, stack.spoilAt); count -= add;
        }
        Notify();
        return count;
    }

    /// <summary>Removes items if there are enough; returns false (and changes nothing) otherwise.</summary>
    public bool Remove(ItemDefinition item, int count)
    {
        if (item == null || count <= 0) return true;
        if (Count(item) < count) return false;
        for (int i = slots.Length - 1; i >= 0 && count > 0; i--)
        {
            if (slots[i].item != item) continue;
            int take = Mathf.Min(count, slots[i].count);
            slots[i].count -= take; count -= take;
            if (slots[i].count <= 0) slots[i] = ItemStack.Empty;
        }
        Notify();
        return true;
    }
}
