using UnityEngine;

/// <summary>
/// Marks a spawned world resource (an ore deposit or a chest). Lives on the root of each resource prefab.
/// The footprint radius is used by <see cref="ResourceSpawner"/> so no two resources overlap.
/// Later systems (mining, looting) can find resources through this component.
/// </summary>
public class ResourceNode : MonoBehaviour
{
    public enum Kind { Ore, Chest }

    [Tooltip("Maden mi sandık mı.")]
    public Kind kind = Kind.Ore;

    [Tooltip("Kaynak türünün kimliği (örn. copper, crystal). Kazma/toplama sistemi için.")]
    public string resourceId = "ore";

    [Tooltip("Toplanınca envantere gelen eşya (madenler için).")]
    public ItemDefinition item;
    [Tooltip("Toplanınca kaç tane verdiği (en az, en çok).")]
    public Vector2Int yield = new Vector2Int(1, 3);

    [Tooltip("Ölçek 1 iken yerde kapladığı yarıçap (sahne birimi). Prefab oluşturulurken modelden hesaplanır.")]
    public float footprintRadius = 0.2f;

    /// <summary>Online co-op: id given by the spawner (the same on every player's game) and the spawn values the
    /// host sends so the others can place the same resource (entry index | 0x80 for chests, yaw and scale bytes).</summary>
    [System.NonSerialized] public int netId;
    [System.NonSerialized] public byte netEntry, netYaw, netScale;

    /// <summary>Every resource currently in the scene (for the /items panel and map highlights).</summary>
    public static readonly System.Collections.Generic.HashSet<ResourceNode> All = new System.Collections.Generic.HashSet<ResourceNode>();

    /// <summary>Raised when resources appear or disappear (many times during a respawn; listeners should batch).</summary>
    public static event System.Action Changed;

    void OnEnable() { All.Add(this); Changed?.Invoke(); }
    void OnDisable() { All.Remove(this); Changed?.Invoke(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { All.Clear(); Changed = null; }

    /// <summary>Footprint radius after this object's scale is applied.</summary>
    public float ScaledRadius => footprintRadius * Mathf.Max(transform.localScale.x, transform.localScale.z);
}
