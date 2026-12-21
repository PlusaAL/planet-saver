using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

/// <summary>Everything stored in one save slot (JSON in Application.persistentDataPath/Saves/slot_N.json).</summary>
[Serializable]
public class SaveData
{
    public int version = 1;
    public string name;
    public string savedAt;        // local time, ISO 8601 ("o")
    public float gameTime;        // GameClock.Now when saved = play time in seconds
    public string playerName;
    public PlayerSave player = new PlayerSave();
    public List<InventorySave> inventories = new List<InventorySave>();
    public List<PlacedSave> placed = new List<PlacedSave>();
    public List<DroppedSave> dropped = new List<DroppedSave>();
    public GuideProgress.State guide;
    public List<float> planet;    // PlanetSystem values, by PlanetStat
    public float timeOfDay = -1f; // DayNightCycle (0 midnight, 0.5 noon); -1 in older saves
    public ResearchManager.State research;
    public List<RegionSave> regions; // RegionSystem: greening of each quest region
    public QuestSystem.State quests; // story quest reached, achievements unlocked and the GameStats counters
    public float mapScale;           // the map's scale when saved (0 = before 2026-12-19: 40000); positions are converted on load
    public string explored;          // MapExploration: which parts of the M map the player has seen (packed bits, base64)
    public List<GuestSave> guests;   // online co-op: the friends who played in this world, by name (restored when they join again)

    public DateTime SavedAt =>
        DateTime.TryParse(savedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.MinValue;
}

/// <summary>Saved state of the player: where they stand, which way they face, inside the shuttle or not, and their bars.</summary>
[Serializable]
public class PlayerSave
{
    public Vector3 position;
    public float yaw;
    public bool inside;           // inside the shuttle (sun off)
    public float hunger, thirst, stamina, oxygen;
}

/// <summary>A co-op guest's own things in the host's save: where they were, their bars, inventory, quests and explored map.</summary>
[Serializable]
public class GuestSave
{
    public string name;
    public PlayerSave player = new PlayerSave();
    public List<StackSave> inventory = new List<StackSave>();
    public QuestSystem.State quests;
    public string explored;
}

/// <summary>One saved inventory slot (item id, count and absolute spoil time).</summary>
[Serializable]
public class StackSave
{
    public string item;           // ItemDefinition.id
    public int count;
    public float spoilAt;         // game time, see GameClock
}

/// <summary>A saved inventory: the player's or a scene container's, found again by its key.</summary>
[Serializable]
public class InventorySave
{
    public string key;            // "player" or the scene path of a container (shuttle storage, interior lockers)
    public List<StackSave> slots = new List<StackSave>();
}

/// <summary>A saved placed object (furniture, machine, panel): item id, transform, progress and contents.</summary>
[Serializable]
public class PlacedSave
{
    public string item;
    public int id;                // online co-op id (not needed in save files)
    public float progress = -1f;  // ISavedProgress (tree growth), -1 = none
    public Vector3 position;
    public Quaternion rotation;
    public List<StackSave> slots = new List<StackSave>();
}

/// <summary>A saved stack lying on the ground.</summary>
[Serializable]
public class DroppedSave
{
    public StackSave stack;
    public Vector3 position;
    public int id;                // online co-op id (not needed in save files)
}

/// <summary>
/// Save slots on disk, plus taking a snapshot of the running game scene and putting one back.
/// Saved: the player (position, facing, inside/outside, vitals), the player's inventory, the shuttle storage and
/// interior lockers, furniture the player placed (with contents), items lying on the ground, guide progress
/// (tech level, unlocks, built stations), the game clock and the player name.
/// Not saved on purpose: ores and chests on the map, which are re-rolled every start (and every 5 minutes).
/// Items are stored by <see cref="ItemDefinition.id"/>, looked up in <see cref="ItemDatabase"/>.
/// </summary>
public static class SaveSystem
{
    public const int SlotCount = 6;
    public const int MaxNameLength = 32;
    const string PlayerKey = "player";

    public static string Folder => Path.Combine(Application.persistentDataPath, "Saves");
    static string PathOf(int slot) => Path.Combine(Folder, $"slot_{slot + 1}.json");

    /// <summary>Set by <see cref="GameSession.ContinueSavedGame"/>; the game scene applies it once loaded.</summary>
    public static SaveData PendingLoad { get; set; }

    // ---- slots ---------------------------------------------------------------------------------------------

    public static bool Exists(int slot) => File.Exists(PathOf(slot));

    public static bool AnySave
    {
        get { for (int i = 0; i < SlotCount; i++) if (Exists(i)) return true; return false; }
    }

    /// <summary>The save in this slot, or null if the slot is empty or the file can't be read.</summary>
    public static SaveData Read(int slot)
    {
        try
        {
            string path = PathOf(slot);
            if (!File.Exists(path)) return null;
            var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
            return data != null && data.player != null ? data : null;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[SaveSystem] Can't read slot {slot + 1}: {e.Message}");
            return null;
        }
    }

    /// <summary>Writes the save (through a temporary file, so a crash can't leave half a file).</summary>
    public static bool Write(int slot, SaveData data)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = PathOf(slot), tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[SaveSystem] Can't write slot {slot + 1}: {e.Message}");
            return false;
        }
    }

    public static void Delete(int slot)
    {
        try { if (Exists(slot)) File.Delete(PathOf(slot)); }
        catch (Exception e) { Debug.LogWarning($"[SaveSystem] Can't delete slot {slot + 1}: {e.Message}"); }
    }

    // ---- snapshot of the running game ---------------------------------------------------------------------

    /// <summary>Takes a snapshot of the game scene. Returns null if there is no player (not in the game scene).</summary>
    public static SaveData Capture(string saveName)
    {
        var mover = UnityEngine.Object.FindAnyObjectByType<AstronautController>();
        if (mover == null) return null;
        var data = new SaveData
        {
            name = saveName,
            savedAt = DateTime.Now.ToString("o", CultureInfo.InvariantCulture),
            gameTime = GameClock.Now,
            playerName = PlayerProfile.Name,
        };

        var p = mover.transform;
        data.player.position = p.position;
        data.player.yaw = p.eulerAngles.y;
        data.player.inside = InteriorEnvironment.Inside;
        var vitals = mover.GetComponent<PlayerVitals>();
        if (vitals != null)
        {
            data.player.hunger = vitals.Get(VitalType.Hunger);
            data.player.thirst = vitals.Get(VitalType.Thirst);
            data.player.stamina = vitals.Get(VitalType.Stamina);
            data.player.oxygen = vitals.Get(VitalType.Oxygen);
        }

        var playerInv = mover.GetComponent<Inventory>();
        foreach (var inv in UnityEngine.Object.FindObjectsByType<Inventory>())
        {
            if (inv == playerInv) { data.inventories.Add(new InventorySave { key = PlayerKey, slots = Stacks(inv) }); continue; }
            if (!IsSceneContainer(inv)) continue;
            data.inventories.Add(new InventorySave { key = ScenePath(inv.transform), slots = Stacks(inv) });
        }

        foreach (var po in PlacedObject.All)
        {
            if (po == null || string.IsNullOrEmpty(po.itemId)) continue;
            var inv = po.GetComponent<Inventory>();
            data.placed.Add(new PlacedSave
            {
                item = po.itemId, id = po.netId, position = po.transform.position, rotation = po.transform.rotation,
                slots = inv != null ? Stacks(inv) : new List<StackSave>(),
                progress = po.TryGetComponent<ISavedProgress>(out var sp) ? sp.Progress : -1f,
            });
        }

        foreach (var wi in UnityEngine.Object.FindObjectsByType<WorldItem>())
            if (!wi.stack.IsEmpty) data.dropped.Add(new DroppedSave { stack = Stack(wi.stack), position = wi.transform.position, id = wi.netId });

        if (GuideProgress.Instance != null) data.guide = GuideProgress.Instance.Export();
        if (PlanetSystem.Instance != null) data.planet = PlanetSystem.Instance.Export();
        if (DayNightCycle.Instance != null) data.timeOfDay = DayNightCycle.Instance.TimeOfDay;
        if (ResearchManager.Instance != null) data.research = ResearchManager.Instance.Export();
        if (RegionSystem.Instance != null && RegionSystem.Instance.Ready) data.regions = RegionSystem.Instance.Export();
        if (MapFrame(out _, out float scale, out _)) data.mapScale = scale;
        if (MapExploration.Instance != null) data.explored = MapExploration.Instance.Export();
        if (QuestSystem.Instance != null) data.quests = QuestSystem.Instance.Export();
        data.guests = NetWorld.GuestSaves();
        return data;
    }

    // ---- map scale conversion (the map was scaled ×2.5 on 2026-12-19, MapScaler) ----

    const float OldMapScale = 40000f;
    static readonly Vector3 OldInterior = new Vector3(745.92f, -47.97f, 407.66f); // ShuttleInterior before the map grew

    /// <summary>The map's pivot, scale and collider (the ResourceSpawner's ground).</summary>
    public static bool MapFrame(out Vector3 pivot, out float scale, out Collider ground)
    {
        pivot = Vector3.zero; scale = 0f; ground = null;
        var spawner = UnityEngine.Object.FindAnyObjectByType<ResourceSpawner>();
        if (spawner == null || spawner.ground == null) return false;
        ground = spawner.ground;
        var t = ground.transform;
        while (t.parent != null) t = t.parent;
        pivot = t.position; scale = t.localScale.x;
        return true;
    }

    // Saves made on a smaller map: everything on the map keeps its terrain spot (x,z scaled around the pivot) and its
    // height above the ground (the ground's heights scaled the same way); things in the shuttle interior move with it.
    static void ConvertToCurrentMap(SaveData data)
    {
        if (!MapFrame(out var pivot, out float scale, out var ground)) return;
        float saved = data.mapScale > 0f ? data.mapScale : OldMapScale;
        float k = scale / saved;
        if (Mathf.Abs(k - 1f) < 0.0001f) return;
        var interiorGo = GameObject.Find("ShuttleInterior");
        Vector3 interiorDelta = interiorGo != null && data.mapScale <= 0f ? interiorGo.transform.position - OldInterior : Vector3.zero;

        Vector3 Convert(Vector3 p, bool inside)
        {
            if (inside) return p + interiorDelta;
            var q = new Vector3(pivot.x + (p.x - pivot.x) * k, p.y, pivot.z + (p.z - pivot.z) * k);
            if (ground.Raycast(new Ray(new Vector3(q.x, 5000f, q.z), Vector3.down), out var hit, 10000f))
            {
                float oldGround = pivot.y + (hit.point.y - pivot.y) / k; // the same spot's height on the old map
                q.y = hit.point.y + (p.y - oldGround);
            }
            return q;
        }
        bool NearInterior(Vector3 p) => interiorDelta != Vector3.zero && (p - OldInterior).sqrMagnitude < 60f * 60f;

        data.player.position = Convert(data.player.position, data.player.inside);
        foreach (var ps in data.placed) ps.position = Convert(ps.position, NearInterior(ps.position));
        foreach (var d in data.dropped) d.position = Convert(d.position, NearInterior(d.position));
        if (data.regions != null)
            foreach (var r in data.regions)
            {
                Vector2 S(Vector2 v) => new Vector2(pivot.x + (v.x - pivot.x) * k, pivot.z + (v.y - pivot.z) * k);
                r.anchor = S(r.anchor);
                if (r.seeds != null) foreach (var sd in r.seeds) { sd.pos = S(sd.pos); sd.reach *= k; }
            }
        data.explored = null; // the explored map doesn't fit the new size: start with the landing area again
        Debug.Log($"[SaveSystem] Save from a map of scale {saved} converted to {scale} (×{k:0.##}).");
    }

    /// <summary>Puts a snapshot back into the freshly loaded game scene.</summary>
    public static void Apply(SaveData data)
    {
        if (data == null) return;
        var mover = UnityEngine.Object.FindAnyObjectByType<AstronautController>();
        if (mover == null) { Debug.LogWarning("[SaveSystem] No player in this scene; save not applied."); return; }

        GameClock.SetNow(data.gameTime);
        if (!string.IsNullOrEmpty(data.playerName)) PlayerProfile.Name = data.playerName;
        ConvertToCurrentMap(data);

        mover.TeleportTo(data.player.position, Quaternion.Euler(0f, data.player.yaw, 0f));
        InteriorEnvironment.SetInside(data.player.inside);
        var vitals = mover.GetComponent<PlayerVitals>();
        if (vitals != null)
        {
            vitals.Set(VitalType.Hunger, data.player.hunger);
            vitals.Set(VitalType.Thirst, data.player.thirst);
            vitals.Set(VitalType.Stamina, data.player.stamina);
            vitals.Set(VitalType.Oxygen, data.player.oxygen);
        }
        var cam = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCameraFollow>();
        if (cam != null) cam.Snap();

        var byKey = new Dictionary<string, InventorySave>();
        foreach (var s in data.inventories) if (s != null && s.key != null) byKey[s.key] = s;
        var playerInv = mover.GetComponent<Inventory>();
        foreach (var inv in UnityEngine.Object.FindObjectsByType<Inventory>())
        {
            string key = inv == playerInv ? PlayerKey : IsSceneContainer(inv) ? ScenePath(inv.transform) : null;
            if (key != null && byKey.TryGetValue(key, out var saved)) Fill(inv, saved.slots);
        }

        // Furniture the player placed earlier: nothing of it exists in a fresh scene.
        foreach (var po in new List<PlacedObject>(PlacedObject.All)) if (po != null) UnityEngine.Object.Destroy(po.gameObject);
        foreach (var ps in data.placed)
        {
            var item = ItemDatabase.Find(ps.item);
            if (item == null || item.placePrefab == null) { Debug.LogWarning($"[SaveSystem] Unknown placed item '{ps.item}'"); continue; }
            var go = Placement.Spawn(item.placePrefab, item.id, ps.position, ps.rotation);
            var inv = go.GetComponent<Inventory>();
            if (inv != null) Fill(inv, ps.slots);
            if (ps.progress >= 0f && go.TryGetComponent<ISavedProgress>(out var sp)) sp.Progress = ps.progress;
        }

        foreach (var wi in UnityEngine.Object.FindObjectsByType<WorldItem>()) UnityEngine.Object.Destroy(wi.gameObject);
        foreach (var d in data.dropped)
        {
            var stack = FromSave(d.stack);
            if (stack.IsEmpty) continue;
            SpawnDropped(stack, d.position);
        }

        if (GuideProgress.Instance != null && data.guide != null) GuideProgress.Instance.Import(data.guide);
        if (PlanetSystem.Instance != null) PlanetSystem.Instance.Import(data.planet);
        if (DayNightCycle.Instance != null && data.timeOfDay >= 0f) DayNightCycle.Instance.TimeOfDay = data.timeOfDay;
        if (ResearchManager.Instance != null && data.research != null) ResearchManager.Instance.Import(data.research);
        if (RegionSystem.Instance != null && data.regions != null) RegionSystem.Instance.Import(data.regions);
        if (QuestSystem.Instance != null) QuestSystem.Instance.Import(data.quests);
        MapExploration.Load(data.explored);
        NetWorld.LoadGuests(data.guests);
        Physics.SyncTransforms();
    }

    /// <summary>
    /// Online co-op, on a guest: puts the host's world (from the host's <see cref="Capture"/>) into this game:
    /// shuttle storage and lockers, placed objects with contents, items on the ground, game clock, guide, research,
    /// planet, time of day and regions. The guest's own character, inventory, quests and explored map stay theirs.
    /// </summary>
    public static void ApplyWorld(SaveData data)
    {
        if (data == null) return;
        GameClock.SetNow(data.gameTime);
        var byKey = new Dictionary<string, InventorySave>();
        foreach (var s in data.inventories) if (s != null && s.key != null && s.key != PlayerKey) byKey[s.key] = s;
        foreach (var inv in UnityEngine.Object.FindObjectsByType<Inventory>())
            if (IsSceneContainer(inv) && byKey.TryGetValue(ScenePath(inv.transform), out var saved)) Fill(inv, saved.slots);

        foreach (var po in new List<PlacedObject>(PlacedObject.All)) if (po != null) UnityEngine.Object.Destroy(po.gameObject);
        foreach (var ps in data.placed) SpawnPlaced(ps, false);

        foreach (var wi in UnityEngine.Object.FindObjectsByType<WorldItem>()) UnityEngine.Object.Destroy(wi.gameObject);
        foreach (var d in data.dropped) SpawnDropped(d);

        if (GuideProgress.Instance != null && data.guide != null) GuideProgress.Instance.Import(data.guide);
        if (PlanetSystem.Instance != null) PlanetSystem.Instance.Import(data.planet);
        if (DayNightCycle.Instance != null && data.timeOfDay >= 0f) DayNightCycle.Instance.TimeOfDay = data.timeOfDay;
        if (ResearchManager.Instance != null && data.research != null) ResearchManager.Instance.Import(data.research);
        if (RegionSystem.Instance != null && data.regions != null) RegionSystem.Instance.Import(data.regions);
        Physics.SyncTransforms();
    }

    /// <summary>Co-op guest: this player's own things, sent to the host so its save keeps them.</summary>
    public static GuestSave CaptureGuest()
    {
        var mover = UnityEngine.Object.FindAnyObjectByType<AstronautController>();
        if (mover == null) return null;
        var g = new GuestSave { name = PlayerProfile.Name };
        var p = mover.transform;
        g.player.position = p.position; g.player.yaw = p.eulerAngles.y; g.player.inside = InteriorEnvironment.Inside;
        var vitals = mover.GetComponent<PlayerVitals>();
        if (vitals != null)
        {
            g.player.hunger = vitals.Get(VitalType.Hunger); g.player.thirst = vitals.Get(VitalType.Thirst);
            g.player.stamina = vitals.Get(VitalType.Stamina); g.player.oxygen = vitals.Get(VitalType.Oxygen);
        }
        var inv = mover.GetComponent<Inventory>();
        if (inv != null) g.inventory = Stacks(inv);
        if (QuestSystem.Instance != null) g.quests = QuestSystem.Instance.Export();
        if (MapExploration.Instance != null) g.explored = MapExploration.Instance.Export();
        return g;
    }

    /// <summary>Co-op guest: puts back what the host's save kept of this player (joining a world played before).</summary>
    public static void ApplyGuest(GuestSave g)
    {
        var mover = UnityEngine.Object.FindAnyObjectByType<AstronautController>();
        if (g == null || mover == null) return;
        mover.TeleportTo(g.player.position, Quaternion.Euler(0f, g.player.yaw, 0f));
        InteriorEnvironment.SetInside(g.player.inside);
        var vitals = mover.GetComponent<PlayerVitals>();
        if (vitals != null)
        {
            vitals.Set(VitalType.Hunger, g.player.hunger); vitals.Set(VitalType.Thirst, g.player.thirst);
            vitals.Set(VitalType.Stamina, g.player.stamina); vitals.Set(VitalType.Oxygen, g.player.oxygen);
        }
        var cam = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCameraFollow>();
        if (cam != null) cam.Snap();
        var inv = mover.GetComponent<Inventory>();
        if (inv != null) Fill(inv, g.inventory);
        if (QuestSystem.Instance != null && g.quests != null) QuestSystem.Instance.Import(g.quests);
        if (!string.IsNullOrEmpty(g.explored)) MapExploration.Load(g.explored);
        Physics.SyncTransforms();
    }

    /// <summary>Creates a placed object from its record (co-op). <paramref name="pop"/> plays the grow-in effect.</summary>
    public static GameObject SpawnPlaced(PlacedSave ps, bool pop)
    {
        var item = ItemDatabase.Find(ps.item);
        if (item == null || item.placePrefab == null) { Debug.LogWarning($"[SaveSystem] Unknown placed item '{ps.item}'"); return null; }
        var go = Placement.Spawn(item.placePrefab, item.id, ps.position, ps.rotation);
        go.GetComponent<PlacedObject>().netId = ps.id;
        var inv = go.GetComponent<Inventory>();
        if (inv != null) Fill(inv, ps.slots);
        if (ps.progress >= 0f && go.TryGetComponent<ISavedProgress>(out var sp)) sp.Progress = ps.progress;
        if (pop) SpawnPop.Play(go);
        return go;
    }

    /// <summary>Creates an item on the ground from its record (co-op).</summary>
    public static WorldItem SpawnDropped(DroppedSave d)
    {
        var stack = FromSave(d.stack);
        if (stack.IsEmpty) return null;
        var wi = SpawnDropped(stack, d.position);
        wi.netId = d.id;
        return wi;
    }

    public static PlacedSave ToSave(PlacedObject po)
    {
        var inv = po.GetComponent<Inventory>();
        return new PlacedSave
        {
            item = po.itemId, id = po.netId, position = po.transform.position, rotation = po.transform.rotation,
            slots = inv != null ? Stacks(inv) : new List<StackSave>(),
            progress = po.TryGetComponent<ISavedProgress>(out var sp) ? sp.Progress : -1f,
        };
    }

    public static DroppedSave ToSave(WorldItem wi) => new DroppedSave { stack = Stack(wi.stack), position = wi.transform.position, id = wi.netId };

    /// <summary>The contents of an inventory as save records (co-op sends them).</summary>
    public static List<StackSave> StacksOf(Inventory inv) => Stacks(inv);
    /// <summary>Replaces an inventory's contents from save records (co-op).</summary>
    public static void FillFrom(Inventory inv, List<StackSave> slots) => Fill(inv, slots);
    /// <summary>Key of a scene container (shuttle storage, interior lockers), or null for other inventories.</summary>
    public static string SceneKey(Inventory inv) => IsSceneContainer(inv) ? ScenePath(inv.transform) : null;

    // ---- helpers -------------------------------------------------------------------------------------------

    // Containers that belong to the scene itself: the shuttle storage and the interior lockers.
    // Chests (re-rolled each start), placed furniture (saved separately) and the player are handled elsewhere.
    static bool IsSceneContainer(Inventory inv) =>
        inv.GetComponent<ChestContainer>() == null
        && inv.GetComponentInParent<PlacedObject>() == null
        && inv.GetComponent<AstronautController>() == null;

    static string ScenePath(Transform t)
    {
        string path = t.name;
        for (var p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    static List<StackSave> Stacks(Inventory inv)
    {
        var list = new List<StackSave>(inv.SlotCount);
        for (int i = 0; i < inv.SlotCount; i++) list.Add(Stack(inv.Get(i)));
        return list;
    }

    static StackSave Stack(ItemStack s) =>
        s.IsEmpty ? new StackSave() : new StackSave { item = s.item.id, count = s.count, spoilAt = s.spoilAt };

    static ItemStack FromSave(StackSave s)
    {
        if (s == null || string.IsNullOrEmpty(s.item) || s.count <= 0) return ItemStack.Empty;
        var item = ItemDatabase.Find(s.item);
        if (item == null) { Debug.LogWarning($"[SaveSystem] Unknown item '{s.item}' in save"); return ItemStack.Empty; }
        return new ItemStack(item, Mathf.Min(s.count, Mathf.Max(1, item.maxStack)), s.spoilAt);
    }

    static void Fill(Inventory inv, List<StackSave> slots)
    {
        inv.Clear();
        if (slots == null) return;
        for (int i = 0; i < slots.Count && i < inv.SlotCount; i++)
        {
            var st = FromSave(slots[i]);
            if (!st.IsEmpty) inv.Set(i, st);
        }
    }

    /// <summary>Puts a stack on the ground as a pick-up (also used by research refunds).</summary>
    public static WorldItem SpawnDropped(ItemStack stack, Vector3 position)
    {
        WorldItem wi;
        if (stack.item.worldPrefab != null) wi = UnityEngine.Object.Instantiate(stack.item.worldPrefab, position, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
        else
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = position;
            go.transform.localScale = Vector3.one * 0.08f;
            go.GetComponent<Collider>().isTrigger = true;
            wi = go.AddComponent<WorldItem>();
        }
        wi.name = "Dropped " + stack.item.DisplayName;
        wi.stack = stack;
        NetWorld.Dropped(wi);
        return wi;
    }

    /// <summary>"1 h 23 min" style play time.</summary>
    public static string FormatPlayTime(float seconds)
    {
        int minutes = Mathf.Max(0, Mathf.FloorToInt(seconds / 60f));
        return minutes >= 60
            ? string.Format(L10n.Get("save.hours"), minutes / 60, minutes % 60)
            : string.Format(L10n.Get("save.minutes"), minutes);
    }
}
