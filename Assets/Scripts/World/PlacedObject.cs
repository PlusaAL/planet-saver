using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks furniture the player placed from an item (e.g. a crafted storage locker), so the save system can store
/// it (item id, position, rotation and its inventory, if any) and put it back on load.
/// </summary>
public class PlacedObject : MonoBehaviour
{
    [Tooltip("Hangi eşyadan yerleştirildi (ItemDefinition.id).")]
    public string itemId;
    /// <summary>Online co-op id (the same on every player's game); 0 until the object is shared.</summary>
    [System.NonSerialized] public int netId;

    public static readonly HashSet<PlacedObject> All = new HashSet<PlacedObject>();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => All.Clear();
}

/// <summary>A placed object with a progress value the save keeps (e.g. how far a tree has grown).</summary>
public interface ISavedProgress
{
    float Progress { get; set; }
}
