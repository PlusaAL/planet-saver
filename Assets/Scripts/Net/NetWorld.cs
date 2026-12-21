using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Online co-op, stage 2: one shared world. The host's game is the authority; every guest change goes to the host,
/// which applies it and passes it on to the other guests. Host-only simulation (machine production, planet values,
/// region greening, weather rolls, resource respawns) is switched off on guests and their results arrive here.
/// <list type="bullet">
/// <item>On join the host sends its world (<see cref="SaveSystem.Capture"/>: storages, placed objects, items on the
/// ground, clock, guide, research, planet, regions) and its resource set (<see cref="ResourceSpawner.EncodeNodes"/>);
/// the resource set again after every respawn.</item>
/// <item>Events: ore gone, container contents (chests are fetched from the host when opened), placed object,
/// dropped / picked-up item.</item>
/// <item>The host sends planet values, clock, time of day and weather every second, regions every 2 s and growth
/// (saplings) every 5 s.</item>
/// </list>
/// Messages are named NGO messages ("pw"), split into ≤4 KB pieces and sent at a capped rate per frame.
/// Lives on the "[Net]" object next to <see cref="NetSession"/>.
/// </summary>
public class NetWorld : MonoBehaviour
{
    public static NetWorld Instance { get; private set; }
    /// <summary>A change from the network is being applied: don't send it back.</summary>
    public static bool Applying { get; private set; }

    const string MessageName = "pw";
    const int ChunkSize = 4000;
    const int BytesPerFrame = 48 * 1024;

    enum Ev : byte { World = 1, Nodes, NodeGone, Inv, InvRequest, Place, Drop, Pickup, Tick, Regions, Progress,
        Research, ResearchStart, ResearchCancel, Guide, GuestHello, GuestState, GuestRestore, GuestNone }

    static int nextHostId = 1, nextLocalId = 1;
    bool registered;
    uint nextMessageId = 1;
    float nextTick, nextRegions, nextProgress, nextFlush;

    // ---- setup ---------------------------------------------------------------------------------------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null; Applying = false; nextHostId = 1; nextLocalId = 1;
        guestSaves.Clear(); GuestResolved = false; Restored = false;
    }

    // ---- stage 3: guests in the host's save, shared research and guide ----------------------------------------

    static readonly Dictionary<string, GuestSave> guestSaves = new Dictionary<string, GuestSave>();
    /// <summary>Guest: the host has answered whether its save knows this player (see <see cref="Restored"/>).</summary>
    public static bool GuestResolved { get; private set; }
    /// <summary>Guest: this player's position, bars, inventory and quests came back from the host's save.</summary>
    public static bool Restored { get; private set; }

    /// <summary>Host: the guests' records for the save (the ones who played here, also after they left).</summary>
    public static List<GuestSave> GuestSaves() => guestSaves.Count > 0 ? new List<GuestSave>(guestSaves.Values) : null;

    /// <summary>A save was loaded: these guests get their things back when they join.</summary>
    public static void LoadGuests(List<GuestSave> list)
    {
        guestSaves.Clear();
        if (list != null) foreach (var g in list) if (g != null && !string.IsNullOrEmpty(g.name)) guestSaves[g.name] = g;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void HookScenes()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // a fresh game scene: a new world has no guests yet (a loaded save brings its own, SaveSystem.Apply)
    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (mode != UnityEngine.SceneManagement.LoadSceneMode.Single || scene.name != SceneNames.Game) return;
        guestSaves.Clear(); GuestResolved = false; Restored = false;
    }

    /// <summary>Guest: started a research here (cost paid here); the host runs it.</summary>
    public static void ResearchStarted(ResearchNode n)
    {
        if (!Online || IsHost || Applying || n == null) return;
        Instance.Send(Ev.ResearchStart, Encoding.UTF8.GetBytes(n.Id), NetworkManager.ServerClientId);
    }

    /// <summary>Guest: cancelled the running research here (refunded here).</summary>
    public static void ResearchCancelled()
    {
        if (!Online || IsHost || Applying) return;
        Instance.Send(Ev.ResearchCancel, new byte[0], NetworkManager.ServerClientId);
    }

    /// <summary>Guest leaving: sends its things to the host right away (best effort) so the host's save is current.</summary>
    public static void BeforeLeave()
    {
        if (!Online || IsHost || !GuestResolved) return;
        var g = SaveSystem.CaptureGuest();
        if (g == null) return;
        Instance.Send(Ev.GuestState, Json(g), NetworkManager.ServerClientId);
        Instance.Pump(int.MaxValue);
    }

    bool researchDirty, guideDirty;
    int researchDoneSent;
    float nextResearch, nextGuestState;
    ResearchManager watchedResearch;
    GuideProgress watchedGuide;

    void Watch()
    {
        if (watchedResearch != ResearchManager.Instance)
        {
            if (watchedResearch != null) watchedResearch.Changed -= OnResearchChanged;
            watchedResearch = ResearchManager.Instance;
            if (watchedResearch != null) { watchedResearch.Changed += OnResearchChanged; researchDoneSent = watchedResearch.DoneCount; }
        }
        if (watchedGuide != GuideProgress.Instance)
        {
            if (watchedGuide != null) watchedGuide.Changed -= OnGuideChanged;
            watchedGuide = GuideProgress.Instance;
            if (watchedGuide != null) watchedGuide.Changed += OnGuideChanged;
        }
    }

    void OnResearchChanged() { if (Online && !Applying) researchDirty = true; }
    void OnGuideChanged() { if (Online && !Applying) guideDirty = true; }

    void FlushProgressStates(float now)
    {
        Watch();
        var rm = watchedResearch;
        if (rm != null && (researchDirty || (IsHost && now >= nextResearch)))
        {
            if (IsHost)
            {
                nextResearch = now + 2f;
                if (NetworkManager.Singleton.ConnectedClientsIds.Count > 1) Send(Ev.Research, Json(rm.Export()), All);
            }
            else if (rm.DoneCount > researchDoneSent) // a guest only reports research it finished itself (/god, /unlockall)
                Send(Ev.Research, Json(rm.Export()), NetworkManager.ServerClientId);
            researchDoneSent = rm.DoneCount;
            researchDirty = false;
        }
        if (guideDirty && watchedGuide != null)
        {
            guideDirty = false;
            SendEvent(Ev.Guide, Json(watchedGuide.Export()));
        }
        if (!IsHost && now >= nextGuestState && GuestResolved)
        {
            nextGuestState = now + 10f;
            var g = SaveSystem.CaptureGuest();
            if (g != null) Send(Ev.GuestState, Json(g), NetworkManager.ServerClientId);
        }
    }

    void Awake()
    {
        Instance = this;
        var nm = GetComponent<NetworkManager>();
        if (nm == null) return;
        nm.OnServerStarted += Register;
        nm.OnClientStarted += Register;
        nm.OnServerStopped += _ => Unregister();
        nm.OnClientStopped += _ => Unregister();
        nm.OnClientConnectedCallback += OnClientConnected;
        Inventory.AnyChanged += OnInventoryChanged;
    }

    void OnDestroy()
    {
        Inventory.AnyChanged -= OnInventoryChanged;
        if (Instance == this) Instance = null;
    }

    void Register()
    {
        var nm = NetworkManager.Singleton;
        if (registered || nm == null || nm.CustomMessagingManager == null) return;
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, OnMessage);
        registered = true;
        outgoing.Clear(); incoming.Clear(); dirty.Clear();
        var spawner = ResourceSpawner.Instance;
        if (spawner != null) { spawner.Respawned -= OnRespawned; spawner.Respawned += OnRespawned; }
    }

    void Unregister()
    {
        var nm = NetworkManager.Singleton;
        if (registered && nm != null && nm.CustomMessagingManager != null) nm.CustomMessagingManager.UnregisterNamedMessageHandler(MessageName);
        registered = false;
        outgoing.Clear(); incoming.Clear(); dirty.Clear();
    }

    static bool IsHost => NetSession.IsHost;
    static bool Online => NetSession.Online && Instance != null && Instance.registered;

    /// <summary>A new id for something this game creates (host: 1, 2, 3 …; guests: their client id in the top byte).</summary>
    public static int NewId()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening && !nm.IsServer) return (int)((nm.LocalClientId & 0x7f) << 24) | (nextLocalId++ & 0xffffff);
        return nextHostId++;
    }

    // ---- host: a guest arrived -------------------------------------------------------------------------------

    void OnClientConnected(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || clientId == NetworkManager.ServerClientId) return;
        Register();
        // everything gets an id before the first snapshot (things placed while playing alone have none yet)
        foreach (var po in PlacedObject.All) if (po != null && po.netId == 0) po.netId = NewId();
        foreach (var wi in FindObjectsByType<WorldItem>()) if (wi.netId == 0) wi.netId = NewId();
        var data = SaveSystem.Capture("net");
        if (data == null) return;
        data.inventories.RemoveAll(i => i.key == "player");
        data.guests = null; data.quests = null; data.explored = null;
        Send(Ev.World, Gzip(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data))), clientId);
        var spawner = ResourceSpawner.Instance;
        if (spawner != null) Send(Ev.Nodes, spawner.EncodeNodes(), clientId);
    }

    void OnRespawned()
    {
        if (!Online || !IsHost) return;
        var spawner = ResourceSpawner.Instance;
        if (spawner != null) Send(Ev.Nodes, spawner.EncodeNodes(), All);
    }

    // ---- events from this game -----------------------------------------------------------------------------

    /// <summary>A resource was used up (dug out or cleared by a placed machine).</summary>
    public static void NodeGone(ResourceNode node)
    {
        if (!Online || Applying || node == null || node.netId == 0) return;
        Instance.SendEvent(Ev.NodeGone, BitConverter.GetBytes(node.netId));
    }

    /// <summary>This game placed an object.</summary>
    public static void Placed(GameObject go)
    {
        if (!Online || Applying || go == null) return;
        var po = go.GetComponent<PlacedObject>();
        if (po == null) return;
        if (po.netId == 0) po.netId = NewId();
        Instance.SendEvent(Ev.Place, Json(SaveSystem.ToSave(po)));
    }

    /// <summary>An item was put on the ground here.</summary>
    public static void Dropped(WorldItem wi)
    {
        if (!Online || Applying || wi == null) return;
        if (wi.netId == 0) wi.netId = NewId();
        Instance.SendEvent(Ev.Drop, Json(SaveSystem.ToSave(wi)));
    }

    /// <summary>Someone here took (some of) an item on the ground; <paramref name="left"/> stays there.</summary>
    public static void PickedUp(WorldItem wi, int left)
    {
        if (!Online || Applying || wi == null || wi.netId == 0) return;
        var b = new byte[8];
        BitConverter.GetBytes(wi.netId).CopyTo(b, 0);
        BitConverter.GetBytes(left).CopyTo(b, 4);
        Instance.SendEvent(Ev.Pickup, b);
    }

    /// <summary>Guest: asks the host for a container's contents (chests are not sent until opened).</summary>
    public static void RequestContents(Inventory inv)
    {
        if (!Online || IsHost || inv == null) return;
        string key = KeyOf(inv);
        if (key != null) Instance.Send(Ev.InvRequest, Encoding.UTF8.GetBytes(key), NetworkManager.ServerClientId);
    }

    // A shared container changed here: sent (coalesced) a moment later.
    readonly HashSet<Inventory> dirty = new HashSet<Inventory>();
    void OnInventoryChanged(Inventory inv)
    {
        if (!Online || Applying || inv == null) return;
        if (KeyOf(inv) != null) dirty.Add(inv);
    }

    // Guests send to the host; the host sends to everybody.
    void SendEvent(Ev ev, byte[] body)
    {
        if (IsHost) Send(ev, body, All);
        else Send(ev, body, NetworkManager.ServerClientId);
    }

    [Serializable] class InvMsg { public string key; public List<StackSave> slots; }
    [Serializable] class TickMsg { public float clock, timeOfDay, rainTarget; public List<float> planet; }
    [Serializable] class RegionsMsg { public List<RegionSave> regions; }
    [Serializable] class ProgressMsg { public List<int> ids = new List<int>(); public List<float> values = new List<float>(); }

    static byte[] Json(object o) => Encoding.UTF8.GetBytes(JsonUtility.ToJson(o));
    static T FromJson<T>(byte[] b) => JsonUtility.FromJson<T>(Encoding.UTF8.GetString(b));

    // ---- keys of shared containers -------------------------------------------------------------------------

    /// <summary>"n:id" chest, "p:id" placed object, "s:path" shuttle storage / interior locker; null = not shared (players).</summary>
    static string KeyOf(Inventory inv)
    {
        if (inv.GetComponent<AstronautController>() != null) return null;
        var chest = inv.GetComponent<ChestContainer>();
        if (chest != null)
        {
            var node = inv.GetComponent<ResourceNode>();
            return node != null && node.netId != 0 ? "n:" + node.netId : null;
        }
        var po = inv.GetComponentInParent<PlacedObject>();
        if (po != null) return po.netId != 0 ? "p:" + po.netId : null;
        string scene = SaveSystem.SceneKey(inv);
        return scene != null ? "s:" + scene : null;
    }

    readonly Dictionary<string, Inventory> sceneInventories = new Dictionary<string, Inventory>();

    Inventory FindInventory(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length < 3) return null;
        string rest = key.Substring(2);
        switch (key[0])
        {
            case 'n':
                return int.TryParse(rest, out int nid) && ResourceSpawner.Instance != null && ResourceSpawner.Instance.FindNode(nid) is ResourceNode n
                    ? n.GetComponent<Inventory>() : null;
            case 'p':
                var po = FindPlaced(int.TryParse(rest, out int pid) ? pid : 0);
                return po != null ? po.GetComponent<Inventory>() : null;
            case 's':
                if (!sceneInventories.TryGetValue(rest, out var inv) || inv == null)
                {
                    sceneInventories.Clear();
                    foreach (var i in FindObjectsByType<Inventory>()) { var k = SaveSystem.SceneKey(i); if (k != null) sceneInventories[k] = i; }
                    sceneInventories.TryGetValue(rest, out inv);
                }
                return inv;
        }
        return null;
    }

    static PlacedObject FindPlaced(int id)
    {
        if (id == 0) return null;
        foreach (var po in PlacedObject.All) if (po != null && po.netId == id) return po;
        return null;
    }

    static WorldItem FindDropped(int id)
    {
        if (id == 0) return null;
        foreach (var wi in FindObjectsByType<WorldItem>()) if (wi.netId == id) return wi;
        return null;
    }

    // ---- periodic host updates and sending -------------------------------------------------------------------

    void LateUpdate()
    {
        if (!Online) return;
        float now = Time.unscaledTime;
        if (now >= nextFlush && dirty.Count > 0)
        {
            nextFlush = now + 0.2f;
            foreach (var inv in dirty)
            {
                if (inv == null) continue;
                string key = KeyOf(inv);
                if (key != null) SendEvent(Ev.Inv, Json(new InvMsg { key = key, slots = SaveSystem.StacksOf(inv) }));
            }
            dirty.Clear();
        }
        if (IsHost && NetworkManager.Singleton.ConnectedClientsIds.Count > 1)
        {
            if (now >= nextTick)
            {
                nextTick = now + 1f;
                var t = new TickMsg
                {
                    clock = GameClock.Now,
                    timeOfDay = DayNightCycle.Instance != null ? DayNightCycle.Instance.TimeOfDay : -1f,
                    rainTarget = WeatherSystem.Instance != null ? WeatherSystem.Instance.Target : 0f,
                    planet = PlanetSystem.Instance != null ? PlanetSystem.Instance.Export() : null,
                };
                Send(Ev.Tick, Json(t), All);
            }
            if (now >= nextRegions && RegionSystem.Instance != null && RegionSystem.Instance.Ready)
            {
                nextRegions = now + 2f;
                Send(Ev.Regions, Json(new RegionsMsg { regions = RegionSystem.Instance.Export() }), All);
            }
            if (now >= nextProgress)
            {
                nextProgress = now + 5f;
                var pm = new ProgressMsg();
                foreach (var po in PlacedObject.All)
                    if (po != null && po.netId != 0 && po.TryGetComponent<ISavedProgress>(out var sp)) { pm.ids.Add(po.netId); pm.values.Add(sp.Progress); }
                if (pm.ids.Count > 0) Send(Ev.Progress, Json(pm), All);
            }
        }
        FlushProgressStates(now);
        Pump();
    }

    // ---- receiving -----------------------------------------------------------------------------------------

    void Handle(ulong sender, Ev ev, byte[] body)
    {
        bool host = IsHost;
        // the host passes guests' events on to the other guests
        if (host && sender != NetworkManager.ServerClientId && (ev == Ev.NodeGone || ev == Ev.Inv || ev == Ev.Place || ev == Ev.Drop || ev == Ev.Pickup))
            Send(ev, body, Others(sender));

        Applying = true;
        try
        {
            switch (ev)
            {
                case Ev.World:
                    var data = JsonUtility.FromJson<SaveData>(Encoding.UTF8.GetString(Gunzip(body)));
                    SaveSystem.ApplyWorld(data);
                    sceneInventories.Clear();
                    Watch();
                    if (watchedResearch != null) researchDoneSent = watchedResearch.DoneCount;
                    // does the host's save know this player? (their things come back)
                    if (!host) Send(Ev.GuestHello, Encoding.UTF8.GetBytes(PlayerProfile.Name), NetworkManager.ServerClientId);
                    break;
                case Ev.Research:
                {
                    var rm = ResearchManager.Instance;
                    if (rm == null) break;
                    rm.ApplyRemote(FromJson<ResearchManager.State>(body), !host);
                    if (host) researchDirty = true; // everybody gets the merged list
                    researchDoneSent = rm.DoneCount;
                    break;
                }
                case Ev.ResearchStart:
                    if (host && ResearchManager.Instance != null) { ResearchManager.Instance.StartRemote(Encoding.UTF8.GetString(body)); researchDirty = true; }
                    break;
                case Ev.ResearchCancel:
                    if (host && ResearchManager.Instance != null) { ResearchManager.Instance.CancelRemote(); researchDirty = true; }
                    break;
                case Ev.Guide:
                {
                    var gp = GuideProgress.Instance;
                    if (gp == null) break;
                    bool changed = gp.Merge(FromJson<GuideProgress.State>(body));
                    if (host && changed) guideDirty = true; // pass the merged state on to everybody
                    break;
                }
                case Ev.GuestHello:
                {
                    if (!host) break;
                    string name = Encoding.UTF8.GetString(body);
                    if (guestSaves.TryGetValue(name, out var g)) Send(Ev.GuestRestore, Json(g), sender);
                    else Send(Ev.GuestNone, new byte[0], sender);
                    break;
                }
                case Ev.GuestState:
                {
                    if (!host) break;
                    var g = FromJson<GuestSave>(body);
                    if (g != null && !string.IsNullOrEmpty(g.name)) guestSaves[g.name] = g;
                    break;
                }
                case Ev.GuestRestore:
                    if (host) break;
                    SaveSystem.ApplyGuest(FromJson<GuestSave>(body));
                    Restored = true; GuestResolved = true;
                    nextGuestState = Time.unscaledTime + 10f;
                    break;
                case Ev.GuestNone:
                    GuestResolved = true;
                    break;
                case Ev.Nodes:
                    if (!host && ResourceSpawner.Instance != null) ResourceSpawner.Instance.ApplyRemote(body);
                    break;
                case Ev.NodeGone:
                {
                    var node = ResourceSpawner.Instance != null ? ResourceSpawner.Instance.FindNode(BitConverter.ToInt32(body, 0)) : null;
                    if (node != null) Destroy(node.gameObject);
                    break;
                }
                case Ev.Inv:
                {
                    var m = FromJson<InvMsg>(body);
                    var inv = FindInventory(m.key);
                    if (inv != null) SaveSystem.FillFrom(inv, m.slots);
                    break;
                }
                case Ev.InvRequest:
                {
                    if (!host) break;
                    string key = Encoding.UTF8.GetString(body);
                    var inv = FindInventory(key);
                    if (inv != null) Send(Ev.Inv, Json(new InvMsg { key = key, slots = SaveSystem.StacksOf(inv) }), sender);
                    break;
                }
                case Ev.Place:
                {
                    var ps = FromJson<PlacedSave>(body);
                    if (FindPlaced(ps.id) == null) SaveSystem.SpawnPlaced(ps, true);
                    break;
                }
                case Ev.Drop:
                {
                    var d = FromJson<DroppedSave>(body);
                    if (FindDropped(d.id) == null) SaveSystem.SpawnDropped(d);
                    break;
                }
                case Ev.Pickup:
                {
                    var wi = FindDropped(BitConverter.ToInt32(body, 0));
                    int left = BitConverter.ToInt32(body, 4);
                    if (wi != null) { if (left <= 0) Destroy(wi.gameObject); else wi.stack.count = left; }
                    break;
                }
                case Ev.Tick:
                {
                    if (host) break;
                    var t = FromJson<TickMsg>(body);
                    if (Mathf.Abs(GameClock.Now - t.clock) > 0.5f) GameClock.SetNow(t.clock);
                    var dn = DayNightCycle.Instance;
                    if (dn != null && t.timeOfDay >= 0f && Mathf.Abs(Mathf.DeltaAngle(dn.TimeOfDay * 360f, t.timeOfDay * 360f)) > 0.5f) dn.TimeOfDay = t.timeOfDay;
                    if (WeatherSystem.Instance != null) WeatherSystem.Instance.SetRemoteTarget(t.rainTarget);
                    if (PlanetSystem.Instance != null && t.planet != null) PlanetSystem.Instance.Import(t.planet);
                    break;
                }
                case Ev.Regions:
                    if (!host && RegionSystem.Instance != null) RegionSystem.Instance.ApplyRemote(FromJson<RegionsMsg>(body).regions);
                    break;
                case Ev.Progress:
                {
                    if (host) break;
                    var pm = FromJson<ProgressMsg>(body);
                    for (int i = 0; i < pm.ids.Count && i < pm.values.Count; i++)
                    {
                        var po = FindPlaced(pm.ids[i]);
                        if (po != null && po.TryGetComponent<ISavedProgress>(out var sp) && Mathf.Abs(sp.Progress - pm.values[i]) > 0.002f) sp.Progress = pm.values[i];
                    }
                    break;
                }
            }
        }
        catch (Exception e) { Debug.LogWarning("[NetWorld] " + ev + ": " + e); }
        finally { Applying = false; }
    }

    // ---- transport: chunks over a named message, a few KB per frame -------------------------------------------

    static readonly List<ulong> All = new List<ulong>(); // marker: every guest (host only)

    static List<ulong> Others(ulong except)
    {
        var list = new List<ulong>();
        foreach (var id in NetworkManager.Singleton.ConnectedClientsIds)
            if (id != NetworkManager.ServerClientId && id != except) list.Add(id);
        return list;
    }

    struct Packet { public ulong target; public byte[] bytes; }
    readonly Queue<Packet> outgoing = new Queue<Packet>();

    void Send(Ev ev, byte[] body, ulong target) => Enqueue(ev, body, new List<ulong> { target });

    void Send(Ev ev, byte[] body, List<ulong> targets)
    {
        if (ReferenceEquals(targets, All)) targets = Others(NetworkManager.ServerClientId);
        Enqueue(ev, body, targets);
    }

    void Enqueue(Ev ev, byte[] body, List<ulong> targets)
    {
        if (targets.Count == 0) return;
        var payload = new byte[body.Length + 1];
        payload[0] = (byte)ev;
        Buffer.BlockCopy(body, 0, payload, 1, body.Length);
        int count = Mathf.Max(1, (payload.Length + ChunkSize - 1) / ChunkSize);
        uint id = nextMessageId++;
        for (int i = 0; i < count; i++)
        {
            int start = i * ChunkSize, len = Mathf.Min(ChunkSize, payload.Length - start);
            var chunk = new byte[len + 8];
            BitConverter.GetBytes(id).CopyTo(chunk, 0);
            BitConverter.GetBytes((ushort)i).CopyTo(chunk, 4);
            BitConverter.GetBytes((ushort)count).CopyTo(chunk, 6);
            Buffer.BlockCopy(payload, start, chunk, 8, len);
            foreach (var t in targets) outgoing.Enqueue(new Packet { target = t, bytes = chunk });
        }
    }

    void Pump(int budget = BytesPerFrame)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || nm.CustomMessagingManager == null) { outgoing.Clear(); return; }
        int sent = 0;
        while (outgoing.Count > 0 && sent < budget)
        {
            var p = outgoing.Dequeue();
            if (nm.IsServer && p.target != NetworkManager.ServerClientId && !Connected(nm, p.target)) continue;
            using (var w = new FastBufferWriter(p.bytes.Length + 16, Allocator.Temp))
            {
                w.WriteValueSafe(p.bytes);
                nm.CustomMessagingManager.SendNamedMessage(MessageName, p.target, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
            sent += p.bytes.Length;
        }
    }

    static bool Connected(NetworkManager nm, ulong id)
    {
        foreach (var c in nm.ConnectedClientsIds) if (c == id) return true;
        return false;
    }

    class Partial { public byte[][] parts; public int got; }
    readonly Dictionary<(ulong, uint), Partial> incoming = new Dictionary<(ulong, uint), Partial>();

    void OnMessage(ulong sender, FastBufferReader reader)
    {
        reader.ReadValueSafe(out byte[] chunk);
        if (chunk == null || chunk.Length < 8) return;
        uint id = BitConverter.ToUInt32(chunk, 0);
        int index = BitConverter.ToUInt16(chunk, 4), count = BitConverter.ToUInt16(chunk, 6);
        byte[] payload;
        if (count <= 1)
        {
            payload = new byte[chunk.Length - 8];
            Buffer.BlockCopy(chunk, 8, payload, 0, payload.Length);
        }
        else
        {
            var key = (sender, id);
            if (!incoming.TryGetValue(key, out var part)) incoming[key] = part = new Partial { parts = new byte[count][] };
            if (index >= count || part.parts[index] != null) return;
            var piece = new byte[chunk.Length - 8];
            Buffer.BlockCopy(chunk, 8, piece, 0, piece.Length);
            part.parts[index] = piece;
            if (++part.got < count) return;
            incoming.Remove(key);
            int total = 0;
            foreach (var pc in part.parts) total += pc.Length;
            payload = new byte[total];
            int at = 0;
            foreach (var pc in part.parts) { Buffer.BlockCopy(pc, 0, payload, at, pc.Length); at += pc.Length; }
        }
        if (payload.Length == 0) return;
        var body = new byte[payload.Length - 1];
        Buffer.BlockCopy(payload, 1, body, 0, body.Length);
        Handle(sender, (Ev)payload[0], body);
    }

    static byte[] Gzip(byte[] raw)
    {
        using (var ms = new MemoryStream())
        {
            using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, true)) gz.Write(raw, 0, raw.Length);
            return ms.ToArray();
        }
    }

    static byte[] Gunzip(byte[] data)
    {
        using (var ms = new MemoryStream(data))
        using (var gz = new GZipStream(ms, CompressionMode.Decompress))
        using (var outMs = new MemoryStream())
        {
            gz.CopyTo(outMs);
            return outMs.ToArray();
        }
    }
}
