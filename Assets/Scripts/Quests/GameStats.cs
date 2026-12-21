using System;
using System.Collections.Generic;

/// <summary>
/// Counters of what the player has done (ores mined, machines placed, items crafted…), read by quests and
/// achievements (<see cref="QuestSystem"/>). Game systems call <see cref="Add"/>; saved with the game.
/// Ids are the constants below, plus "placed.&lt;itemId&gt;" for every placed item.
/// </summary>
public static class GameStats
{
    public const string OresHarvested = "ores_harvested", ItemsCrafted = "items_crafted", ResearchDone = "research_done",
        MachinesPlaced = "machines_placed", ChestsOpened = "chests_opened", ItemsConsumed = "items_consumed",
        RegionsGreened = "regions_greened", MetresWalked = "metres_walked", Deaths = "deaths", RainSeen = "rain_seen",
        TreesGrown = "trees_grown";

    static readonly Dictionary<string, long> values = new Dictionary<string, long>();

    /// <summary>Raised after a counter changes (id).</summary>
    public static event Action<string> Changed;

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { values.Clear(); Changed = null; }

    public static long Get(string id) => values.TryGetValue(id, out long v) ? v : 0;

    public static void Add(string id, long amount)
    {
        if (amount == 0 || string.IsNullOrEmpty(id)) return;
        values[id] = Get(id) + amount;
        Changed?.Invoke(id);
    }

    /// <summary>A new game starts from zero (the class is static and survives scene loads).</summary>
    public static void Clear() => values.Clear();

    public static void Export(List<string> keys, List<long> nums)
    {
        foreach (var kv in values) { keys.Add(kv.Key); nums.Add(kv.Value); }
    }

    public static void Import(List<string> keys, List<long> nums)
    {
        values.Clear();
        if (keys == null || nums == null) return;
        for (int i = 0; i < keys.Count && i < nums.Count; i++) values[keys[i]] = nums[i];
    }
}
