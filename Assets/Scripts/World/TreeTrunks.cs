using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps points at least a given distance apart (2D, x/z): a hash grid with one cell per minimum distance, so a
/// check looks at the 3×3 cells around a point. Used to stop trees growing inside each other.
/// </summary>
public class SpacingGrid
{
    readonly float cell;
    readonly Dictionary<Vector2Int, List<Vector2>> map = new Dictionary<Vector2Int, List<Vector2>>();

    public SpacingGrid(float cellSize) { cell = Mathf.Max(0.01f, cellSize); }

    public void Clear() => map.Clear();

    Vector2Int Key(Vector2 p) => new Vector2Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell));

    /// <summary>Whether a stored point lies closer than <paramref name="distance"/> (≤ the cell size) to <paramref name="p"/>.</summary>
    public bool Near(Vector2 p, float distance)
    {
        var k = Key(p);
        float d2 = distance * distance;
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                if (map.TryGetValue(new Vector2Int(k.x + x, k.y + y), out var list))
                    foreach (var q in list) if ((q - p).sqrMagnitude < d2) return true;
        return false;
    }

    public void Add(Vector2 p)
    {
        var k = Key(p);
        if (!map.TryGetValue(k, out var list)) map[k] = list = new List<Vector2>(2);
        list.Add(p);
    }

    /// <summary>Adds <paramref name="p"/> if nothing stored is closer than <paramref name="distance"/>.</summary>
    public bool TryAdd(Vector2 p, float distance)
    {
        if (Near(p, distance)) return false;
        Add(p);
        return true;
    }
}

/// <summary>
/// Solid tree trunks. The woods are drawn with GPU instancing and have no GameObjects, so the player used to walk
/// through trees. This keeps a small pool of capsule colliders and moves them onto the trunks of the trees nearest
/// to the player a few times a second (trees register through <see cref="ISource"/>: RegionGreenery, VegetationSystem).
/// Created on demand by the first source.
/// </summary>
public class TreeTrunkColliders : MonoBehaviour
{
    /// <summary>Something that draws trees: adds (position at the ground, scale) of its trees near a point.</summary>
    public interface ISource { void TreesNear(Vector3 centre, float radius, List<Vector4> into); }

    const int PoolSize = 48;
    const float SearchRadius = 9f;       // world units around the player (~40 m)
    const float TrunkRadius = 0.55f;     // metres in the tree meshes (trunks are 0.3–0.7 m with the root flare), × tree scale
    const float TrunkHeight = 6f;        // metres, × tree scale

    static readonly List<ISource> sources = new List<ISource>();
    static TreeTrunkColliders instance;

    readonly CapsuleCollider[] pool = new CapsuleCollider[PoolSize];
    readonly List<Vector4> found = new List<Vector4>(256);
    Transform player;
    float next;

    public static void Register(ISource s)
    {
        if (!sources.Contains(s)) sources.Add(s);
        if (instance == null) instance = new GameObject("[TreeTrunkColliders]").AddComponent<TreeTrunkColliders>();
    }

    public static void Unregister(ISource s) => sources.Remove(s);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { sources.Clear(); instance = null; }

    void Awake()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            var go = new GameObject("Trunk" + i);
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 1;
            go.SetActive(false);
            pool[i] = c;
        }
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Update()
    {
        if (Time.time < next) return;
        next = Time.time + 0.25f;
        if (player == null)
        {
            var mover = FindAnyObjectByType<AstronautController>();
            if (mover == null) return;
            player = mover.transform;
        }
        found.Clear();
        centre = player.position;
        foreach (var s in sources) s?.TreesNear(centre, SearchRadius, found);
        found.Sort(byDistance); // nearest first (cached comparison: no garbage)
        int n = Mathf.Min(found.Count, PoolSize);
        for (int i = 0; i < PoolSize; i++)
        {
            var col = pool[i];
            if (i >= n) { if (col.gameObject.activeSelf) col.gameObject.SetActive(false); continue; }
            var t = found[i];
            float h = TrunkHeight * t.w, r = TrunkRadius * t.w;
            col.transform.position = new Vector3(t.x, t.y + h * 0.5f, t.z);
            col.radius = r;
            col.height = h;
            if (!col.gameObject.activeSelf) col.gameObject.SetActive(true);
        }
    }

    static Vector3 centre;
    static readonly System.Comparison<Vector4> byDistance = (a, b) => Flat(a).CompareTo(Flat(b));
    static float Flat(Vector4 t) { float dx = t.x - centre.x, dz = t.z - centre.z; return dx * dx + dz * dz; }
}
