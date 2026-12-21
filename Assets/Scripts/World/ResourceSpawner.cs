using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Scatters ore deposits and (much rarer) chests at random spots on the map.
///
/// - The number of ores follows the size of the walkable ground (one ore per <see cref="areaPerOre"/> square units),
///   so a bigger map gets more ores; chests are one per <see cref="oresPerChest"/> ores.
/// - Every game start uses a new random seed, so positions differ each time.
/// - Every <see cref="refreshInterval"/> seconds (5 minutes by default) all spawned resources are removed
///   and a new set is placed at new positions.
/// - No two resources overlap: each keeps a minimum distance from all others (footprints plus spacing),
///   and spots that are too steep, too high on the crater rim, blocked by other colliders or right next to
///   the player are skipped.
/// </summary>
public class ResourceSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public ResourceNode prefab;
        [Tooltip("Seçilme ağırlığı: büyük olan daha sık çıkar.")]
        [Min(0f)] public float weight = 1f;
        [Tooltip("Rastgele boyut aralığı (prefab boyutuna çarpan).")]
        public Vector2 scaleRange = new Vector2(0.85f, 1.2f);
    }

    [Header("Zemin")]
    [Tooltip("Kaynakların yerleştirileceği zemin (haritanın collider'ı).")]
    public Collider ground;
    [Tooltip("Bundan dik yamaçlara kaynak konmaz (derece).")]
    [Range(0f, 60f)] public float maxSlope = 28f;
    [Tooltip("Zeminin yükseklik aralığında (0 = en alçak, 1 = en yüksek) bunun üstüne kaynak konmaz; krater kenarındaki ulaşılamayan tepeleri dışarıda bırakır.")]
    [Range(0f, 1f)] public float maxHeight01 = 0.42f;

    [Header("Kaynaklar")]
    public Entry[] ores;
    public Entry[] chests;

    [Header("Miktar")]
    [Tooltip("Kullanılabilir zeminde kaç birim² alana bir maden düşer (küçük = daha çok maden).")]
    [Min(1f)] public float areaPerOre = 400f;
    [Tooltip("Kaç madene bir sandık düşer (sandıkların nadirliği).")]
    [Min(1f)] public float oresPerChest = 25f;
    [Tooltip("Güvenlik sınırı: en fazla maden sayısı.")]
    public int maxOres = 2000;

    [Header("Aralık")]
    [Tooltip("İki maden arasındaki en kısa mesafe (sahne birimi).")]
    public float oreSpacing = 4f;
    [Tooltip("Bir sandıkla başka herhangi bir kaynak arasındaki en kısa mesafe.")]
    public float chestSpacing = 12f;
    [Tooltip("Kapladıkları alanlar arasında bırakılacak ek boşluk.")]
    public float footprintGap = 0.3f;
    [Tooltip("Oyuncunun etrafında kaynak çıkmayacak yarıçap (oyuncu sıkışmasın).")]
    public float playerClearRadius = 3f;
    [Tooltip("Haritanın kenarından bırakılacak pay.")]
    public float edgeMargin = 2f;

    [Header("Yenileme")]
    [Tooltip("Kaynakların silinip yeni konumlarda yeniden çıkma süresi (saniye). 300 = 5 dakika.")]
    [Min(5f)] public float refreshInterval = 300f;
    [Tooltip("Takılma olmasın diye bir karede oluşturulacak en fazla nesne.")]
    [Min(1)] public int spawnsPerFrame = 100;

    [Header("Görünüm")]
    [Tooltip("Zeminin eğimine ne kadar uyum sağlansın (0 = dik durur, 1 = zemine yatar).")]
    [Range(0f, 1f)] public float alignToGround = 0.6f;
    [Tooltip("Yamaçta havada kalmasın diye zemine gömülme miktarı (yarıçapa oran).")]
    [Range(0f, 0.5f)] public float sinkFraction = 0.15f;

    [Tooltip("Oyuncu (boşsa sahnedeki AstronautController bulunur).")]
    public Transform player;

    /// <summary>Raised after each new set of resources has been placed.</summary>
    public event System.Action Respawned;

    public int Seed { get; private set; }
    public float UsableArea { get; private set; }
    public float TimeUntilRefresh => Mathf.Max(0f, nextRefreshTime - Time.time);
    public IReadOnlyList<ResourceNode> Spawned => spawned;

    readonly List<ResourceNode> spawned = new List<ResourceNode>();
    Transform container;
    float nextRefreshTime;
    bool areaMeasured;

    struct Placement
    {
        public Entry entry;
        public Vector3 position;
        public Quaternion rotation;
        public float scale;
        public float radius;
        public bool chest;
        public bool kept; // an existing object that stays (partial respawn): only used for spacing
        public int entryIndex;
        public float yaw;
    }

    // ---- online co-op: the host's resources are sent to the guests (positions depend on the player, so a shared
    // seed would not give the same set) -----------------------------------------------------------------------

    public static ResourceSpawner Instance { get; private set; }
    static int nextNodeId = 1;
    readonly Dictionary<int, ResourceNode> byId = new Dictionary<int, ResourceNode>();
    /// <summary>A guest: resources come from the host, nothing is rolled here.</summary>
    public bool Remote { get; private set; }

    public ResourceNode FindNode(int id) => byId.TryGetValue(id, out var n) && n != null ? n : null;

    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Register(ResourceNode node, int id, int entryIndex, bool chest, float yaw, float scale, Entry entry)
    {
        node.netId = id;
        node.netEntry = (byte)((entryIndex & 0x7f) | (chest ? 0x80 : 0));
        node.netYaw = (byte)Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) / 360f * 255f);
        float lo = Mathf.Min(entry.scaleRange.x, entry.scaleRange.y), hi = Mathf.Max(entry.scaleRange.x, entry.scaleRange.y);
        node.netScale = (byte)Mathf.RoundToInt(hi > lo ? Mathf.Clamp01((scale - lo) / (hi - lo)) * 255f : 0f);
        byId[id] = node;
    }

    /// <summary>Every resource on the map, packed (id, entry, x, z, yaw, scale), gzip-compressed.</summary>
    public byte[] EncodeNodes()
    {
        using (var ms = new System.IO.MemoryStream())
        {
            using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, true))
            using (var w = new System.IO.BinaryWriter(gz))
            {
                spawned.RemoveAll(n => n == null);
                w.Write(spawned.Count);
                foreach (var n in spawned)
                {
                    w.Write(n.netId); w.Write(n.netEntry);
                    w.Write(n.transform.position.x); w.Write(n.transform.position.z);
                    w.Write(n.netYaw); w.Write(n.netScale);
                }
            }
            return ms.ToArray();
        }
    }

    /// <summary>Guest: replaces every resource with the host's set.</summary>
    public void ApplyRemote(byte[] data)
    {
        Remote = true;
        StopAllCoroutines();
        busy = false;
        if (container == null) { container = new GameObject("Spawned Resources").transform; container.SetParent(transform, false); }
        StartCoroutine(SpawnRemote(data));
    }

    IEnumerator SpawnRemote(byte[] data)
    {
        Clear(true, true);
        byId.Clear();
        Bounds b = ground.bounds;
        float top = b.max.y + 10f, rayLength = b.size.y + 20f;
        using (var ms = new System.IO.MemoryStream(data))
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress))
        using (var r = new System.IO.BinaryReader(gz))
        {
            int count = r.ReadInt32(), made = 0;
            for (int i = 0; i < count; i++)
            {
                int id = r.ReadInt32(); byte e = r.ReadByte();
                float x = r.ReadSingle(), z = r.ReadSingle();
                byte yawB = r.ReadByte(), scaleB = r.ReadByte();
                bool chest = (e & 0x80) != 0;
                var entries = chest ? chests : ores;
                int idx = e & 0x7f;
                if (entries == null || idx >= entries.Length || entries[idx] == null || entries[idx].prefab == null) continue;
                var entry = entries[idx];
                if (!ground.Raycast(new Ray(new Vector3(x, top, z), Vector3.down), out var hit, rayLength)) continue;
                float lo = Mathf.Min(entry.scaleRange.x, entry.scaleRange.y), hi = Mathf.Max(entry.scaleRange.x, entry.scaleRange.y);
                float scale = Mathf.Lerp(lo, hi, scaleB / 255f), yaw = yawB / 255f * 360f;
                float radius = entry.prefab.footprintRadius * Mathf.Max(entry.prefab.transform.localScale.x, entry.prefab.transform.localScale.z) * scale;
                Vector3 up = Vector3.Slerp(Vector3.up, hit.normal, alignToGround);
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f) * entry.prefab.transform.rotation;
                var node = Instantiate(entry.prefab, hit.point - up * (radius * sinkFraction), rot, container);
                node.transform.localScale = entry.prefab.transform.localScale * scale;
                Register(node, id, idx, chest, yaw, scale, entry);
                spawned.Add(node);
                if (++made % spawnsPerFrame == 0) yield return null;
            }
        }
        Respawned?.Invoke();
    }

    void Start()
    {
        if (ground == null) { Debug.LogError("[ResourceSpawner] Zemin (ground) atanmamış.", this); enabled = false; return; }
        if (player == null)
        {
            var astronaut = FindAnyObjectByType<AstronautController>();
            if (astronaut != null) player = astronaut.transform;
        }
        container = new GameObject("Spawned Resources").transform;
        container.SetParent(transform, false);
        if (NetSession.JoiningOrGuest) { Remote = true; return; } // a guest gets the host's resources
        StartCoroutine(RefreshLoop());
    }

    IEnumerator RefreshLoop()
    {
        while (true)
        {
            yield return Respawn(true, true);
            nextRefreshTime = Time.time + refreshInterval;
            yield return new WaitForSeconds(refreshInterval);
        }
    }

    /// <summary>Removes every spawned resource and places a fresh set with a new seed right away.</summary>
    [ContextMenu("Respawn Now")]
    public void RespawnNow()
    {
        if (!Application.isPlaying || container == null) return;
        StopAllCoroutines();
        busy = false;
        StartCoroutine(RefreshLoop());
    }

    /// <summary>Removes only the ores and places new ones (chests stay). Used by /oreres.</summary>
    public void RespawnOres() { if (Application.isPlaying && container != null) StartCoroutine(Respawn(true, false)); }

    /// <summary>Removes only the chests and places new ones (ores stay). Used by /chestpointres.</summary>
    public void RespawnChests() { if (Application.isPlaying && container != null) StartCoroutine(Respawn(false, true)); }

    bool busy;

    IEnumerator Respawn(bool doOres, bool doChests)
    {
        if (Remote) yield break; // only the host rolls resources
        while (busy) yield return null;
        busy = true;
        // A new seed on every start and every refresh, so positions never repeat.
        Seed = System.Environment.TickCount ^ System.Guid.NewGuid().GetHashCode();
        var rng = new System.Random(Seed);

        if (!areaMeasured) { UsableArea = MeasureUsableArea(); areaMeasured = true; }
        int oreCount = Mathf.Clamp(Mathf.RoundToInt(UsableArea / areaPerOre), 0, maxOres);
        int chestCount = chests != null && chests.Length > 0 && oreCount > 0 ? Mathf.Max(1, Mathf.RoundToInt(oreCount / oresPerChest)) : 0;

        // Plan every spot first (cheap), then swap the old set for the new one.
        var plan = new List<Placement>(oreCount + chestCount);
        System.Array.Clear(rejected, 0, rejected.Length);
        grid.Clear();
        cellSize = Mathf.Max(1f, chestSpacing, oreSpacing, 2f * MaxRadius() + footprintGap);
        spawned.RemoveAll(n => n == null); // collected ores
        // Objects of the kind that stays keep their place; new ones must keep their distance from them.
        foreach (var n in spawned)
        {
            bool isChest = n.kind == ResourceNode.Kind.Chest;
            if (isChest ? doChests : doOres) continue;
            AddToPlan(plan, new Placement { position = n.transform.position, radius = n.ScaledRadius, chest = isChest, kept = true });
        }
        int placedChests = doChests ? PlanGroup(rng, chests, chestCount, true, plan) : 0;
        int placedOres = doOres ? PlanGroup(rng, ores, oreCount, false, plan) : 0;

        Clear(doOres, doChests);
        int made = 0;
        for (int i = 0; i < plan.Count; i++)
        {
            var p = plan[i];
            if (p.kept) continue;
            var node = Instantiate(p.entry.prefab, p.position, p.rotation, container);
            node.transform.localScale = p.entry.prefab.transform.localScale * p.scale;
            Register(node, nextNodeId++, p.entryIndex, p.chest, p.yaw, p.scale, p.entry);
            spawned.Add(node);
            if (++made % spawnsPerFrame == 0) yield return null;
        }
        busy = false;

        Debug.Log($"[ResourceSpawner] Seed {Seed}: {(doOres ? placedOres + "/" + oreCount : "-")} maden, {(doChests ? placedChests + "/" + chestCount : "-")} sandık yerleştirildi " +
                  $"(kullanılabilir alan {UsableArea:0} birim²). Sonraki yenileme {refreshInterval:0} sn sonra. " +
                  $"Elenen noktalar: eğim/yükseklik {rejected[0]}, oyuncu {rejected[1]}, engebe {rejected[2]}, yakınlık {rejected[3]}, engel {rejected[4]}.", this);
        Respawned?.Invoke();
    }

    void Clear(bool doOres, bool doChests)
    {
        for (int i = spawned.Count - 1; i >= 0; i--)
        {
            var node = spawned[i];
            if (node == null) { spawned.RemoveAt(i); continue; }
            bool isChest = node.kind == ResourceNode.Kind.Chest;
            if (isChest ? !doChests : !doOres) continue;
            doomed.Add(node.gameObject); // destroyed over the next frames (deactivating 20 000 at once was a hitch too)
            spawned.RemoveAt(i);
        }
        if (doomed.Count > 0 && !destroying) StartCoroutine(DestroyDoomed());
    }

    // Destroying ~20 000 objects in one frame was a visible hitch every refresh: a few hundred per frame instead.
    readonly List<GameObject> doomed = new List<GameObject>();
    bool destroying;
    IEnumerator DestroyDoomed()
    {
        destroying = true;
        while (doomed.Count > 0)
        {
            int n = Mathf.Min(400, doomed.Count);
            for (int i = 0; i < n; i++) { var go = doomed[doomed.Count - 1]; doomed.RemoveAt(doomed.Count - 1); if (go != null) Destroy(go); }
            yield return null;
        }
        destroying = false;
    }

    void AddToPlan(List<Placement> plan, Placement p)
    {
        plan.Add(p);
        var cell = Cell(p.position);
        if (!grid.TryGetValue(cell, out var list)) grid[cell] = list = new List<int>();
        list.Add(plan.Count - 1);
    }

    // ---- Placement -------------------------------------------------------------------------------------------

    // Spatial hash of planned spots: cell -> indices into the plan list.
    readonly Dictionary<Vector2Int, List<int>> grid = new Dictionary<Vector2Int, List<int>>();
    float cellSize;
    // Rejected candidate spots of the last respawn: [steep/high/off-map, near player, uneven, too close, blocked].
    readonly int[] rejected = new int[5];

    int PlanGroup(System.Random rng, Entry[] entries, int count, bool chest, List<Placement> plan)
    {
        if (count <= 0 || entries == null || entries.Length == 0) return 0;

        Bounds b = ground.bounds;
        float top = b.max.y + 10f, rayLength = b.size.y + 20f;
        float maxY = Mathf.Lerp(b.min.y, b.max.y, maxHeight01);
        float minNormalY = Mathf.Cos(maxSlope * Mathf.Deg2Rad);
        Vector3 playerPos = player != null ? player.position : new Vector3(float.NaN, 0f, 0f);

        int placed = 0, attempts = 0, maxAttempts = count * 40;
        while (placed < count && attempts++ < maxAttempts)
        {
            var entry = Pick(rng, entries);
            if (entry == null || entry.prefab == null) continue;

            float x = Range(rng, b.min.x + edgeMargin, b.max.x - edgeMargin);
            float z = Range(rng, b.min.z + edgeMargin, b.max.z - edgeMargin);
            if (!ground.Raycast(new Ray(new Vector3(x, top, z), Vector3.down), out var hit, rayLength)) { rejected[0]++; continue; }
            if (hit.normal.y < minNormalY || hit.point.y > maxY) { rejected[0]++; continue; }

            float scale = Range(rng, Mathf.Min(entry.scaleRange.x, entry.scaleRange.y), Mathf.Max(entry.scaleRange.x, entry.scaleRange.y));
            float radius = entry.prefab.footprintRadius * Mathf.Max(entry.prefab.transform.localScale.x, entry.prefab.transform.localScale.z) * scale;

            if (!float.IsNaN(playerPos.x))
            {
                Vector2 d = new Vector2(hit.point.x - playerPos.x, hit.point.z - playerPos.z);
                if (d.magnitude < playerClearRadius + radius) { rejected[1]++; continue; }
            }
            if (OxygenZone.Covers(hit.point, radius + edgeMargin)) { rejected[1]++; continue; } // keep the shuttle area clear
            if (!GroundIsEven(hit.point, radius, top, rayLength)) { rejected[2]++; continue; }
            if (Crowded(hit.point, radius, chest, plan)) { rejected[3]++; continue; }
            if (BlockedByOtherColliders(hit.point, radius)) { rejected[4]++; continue; }

            Vector3 up = Vector3.Slerp(Vector3.up, hit.normal, alignToGround);
            float yaw = Range(rng, 0f, 360f);
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f);
            var p = new Placement
            {
                entry = entry,
                position = hit.point - up * (radius * sinkFraction),
                rotation = rot * entry.prefab.transform.rotation,
                scale = scale,
                radius = radius,
                chest = chest,
                entryIndex = System.Array.IndexOf(entries, entry),
                yaw = yaw,
            };
            AddToPlan(plan, p);
            placed++;
        }
        return placed;
    }

    // True when another planned resource is closer than the allowed distance.
    bool Crowded(Vector3 pos, float radius, bool chest, List<Placement> plan)
    {
        var c = Cell(pos);
        int reach = Mathf.CeilToInt(Mathf.Max(chestSpacing, oreSpacing, 2f * MaxRadius() + footprintGap) / cellSize);
        for (int dx = -reach; dx <= reach; dx++)
        for (int dz = -reach; dz <= reach; dz++)
        {
            if (!grid.TryGetValue(new Vector2Int(c.x + dx, c.y + dz), out var list)) continue;
            foreach (int i in list)
            {
                var o = plan[i];
                float spacing = chest || o.chest ? chestSpacing : oreSpacing;
                float need = Mathf.Max(spacing, radius + o.radius + footprintGap);
                float dxz = new Vector2(pos.x - o.position.x, pos.z - o.position.z).magnitude;
                if (dxz < need) return true;
            }
        }
        return false;
    }

    // Avoid ledges and spots half over a drop: the ground under the footprint must be roughly level.
    bool GroundIsEven(Vector3 center, float radius, float top, float rayLength)
    {
        float tolerance = Mathf.Max(0.05f, radius * 0.8f);
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f + 0.4f;
            var probe = new Vector3(center.x + Mathf.Cos(a) * radius, top, center.z + Mathf.Sin(a) * radius);
            if (!ground.Raycast(new Ray(probe, Vector3.down), out var h, rayLength)) return false;
            if (Mathf.Abs(h.point.y - center.y) > tolerance) return false;
        }
        return true;
    }

    // Anything else with a collider there (other props, buildings, the player) blocks the spot.
    readonly Collider[] overlapBuffer = new Collider[16];
    bool BlockedByOtherColliders(Vector3 pos, float radius)
    {
        int n = Physics.OverlapSphereNonAlloc(pos + Vector3.up * (radius + 0.02f), radius, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var col = overlapBuffer[i];
            if (col == ground) continue;
            if (container != null && col.transform.IsChildOf(container)) continue; // old set, removed before the new one appears
            return true;
        }
        return false;
    }

    // Walkable ground area: share of sample points that pass the slope/height rules, times the map's footprint.
    float MeasureUsableArea()
    {
        Bounds b = ground.bounds;
        float top = b.max.y + 10f, rayLength = b.size.y + 20f;
        float maxY = Mathf.Lerp(b.min.y, b.max.y, maxHeight01);
        float minNormalY = Mathf.Cos(maxSlope * Mathf.Deg2Rad);
        const int N = 96;
        int good = 0;
        for (int ix = 0; ix < N; ix++)
        for (int iz = 0; iz < N; iz++)
        {
            float x = Mathf.Lerp(b.min.x, b.max.x, (ix + 0.5f) / N);
            float z = Mathf.Lerp(b.min.z, b.max.z, (iz + 0.5f) / N);
            if (ground.Raycast(new Ray(new Vector3(x, top, z), Vector3.down), out var h, rayLength) && h.normal.y >= minNormalY && h.point.y <= maxY)
                good++;
        }
        return b.size.x * b.size.z * good / (N * N);
    }

    float MaxRadius()
    {
        float r = 0f;
        foreach (var group in new[] { ores, chests })
            if (group != null)
                foreach (var e in group)
                    if (e != null && e.prefab != null)
                        r = Mathf.Max(r, e.prefab.footprintRadius * Mathf.Max(e.prefab.transform.localScale.x, e.prefab.transform.localScale.z) * Mathf.Max(e.scaleRange.x, e.scaleRange.y));
        return r;
    }

    Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));

    static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    static Entry Pick(System.Random rng, Entry[] entries)
    {
        float total = 0f;
        foreach (var e in entries) if (e != null && e.prefab != null) total += e.weight;
        if (total <= 0f) return null;
        float r = (float)rng.NextDouble() * total;
        foreach (var e in entries)
        {
            if (e == null || e.prefab == null) continue;
            r -= e.weight;
            if (r <= 0f) return e;
        }
        return entries[entries.Length - 1];
    }
}
