using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every <see cref="ItemDefinition"/> in the game, so saves can store items by <see cref="ItemDefinition.id"/>
/// and find them again. The asset lives at Resources/ItemDatabase and is refilled by
/// Tools > Items > Rebuild Item Database (the item builders call it too).
/// </summary>
[CreateAssetMenu(menuName = "Game/Item Database", fileName = "ItemDatabase")]
public class ItemDatabase : ScriptableObject
{
    public const string ResourcePath = "ItemDatabase";

    public ItemDefinition[] items = new ItemDefinition[0];

    static ItemDatabase instance;
    static Dictionary<string, ItemDefinition> byId;

    public static ItemDatabase Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<ItemDatabase>(ResourcePath);
            return instance;
        }
    }

    /// <summary>The item with this id, or null.</summary>
    public static ItemDefinition Find(string id)
    {
        if (string.IsNullOrEmpty(id) || Instance == null) return null;
        if (byId == null)
        {
            byId = new Dictionary<string, ItemDefinition>();
            foreach (var it in Instance.items)
                if (it != null && !string.IsNullOrEmpty(it.id)) byId[it.id] = it;
        }
        byId.TryGetValue(id, out var item);
        return item;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { instance = null; byId = null; }
}
