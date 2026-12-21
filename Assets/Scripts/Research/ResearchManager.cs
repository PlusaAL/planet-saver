using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The research tree's state: which <see cref="ResearchNode"/>s are done, which one is running and how far.
/// One research runs at a time; it advances with play time (not while the game is paused) and goes faster with
/// lab furniture placed in the world (+15% each for workbench, server, detector, sterilizer, cryo tank, max 5;
/// BioCore servers +35% more each, max 2; lab panels +2% each, max 15; see <see cref="LabBonuses"/>).
/// It also sets the guide's technology level (furthest finished stage + 1).
/// Guide entries listed in a node's unlocks stay locked until the node is done (<see cref="GuideProgress.ResearchGate"/>);
/// finishing a node also marks its terraforming technologies researched. Saved through <see cref="Export"/> / <see cref="Import"/>.
/// Lives on the GuideProgress object.
/// </summary>
public class ResearchManager : MonoBehaviour
{
    public enum Status { Done, Running, Available, Locked }
    public enum StartResult { Ok, AlreadyDone, Busy, Locked, NoUplink, MissingMaterials }

    public static ResearchManager Instance { get; private set; }

    /// <summary>Raised when anything changes (start, finish, cancel, load).</summary>
    public event Action Changed;
    /// <summary>Raised when a research finishes.</summary>
    public event Action<ResearchNode> Completed;

    static readonly string[] LabItems = { "lab_workbench", "lab_server", "lab_detector", "lab_sterilizer", "lab_cryo_tank" };
    const float LabBonus = 0.15f;
    const int LabBonusMax = 5;

    static readonly string[] LabPanels = { "lab_floor_panel", "lab_wall_panel", "lab_ceiling_panel" };
    /// <summary>Each BioCore server processes research data: an extra share on top of the lab bonus.</summary>
    public const float ServerBonus = 0.35f, PanelBonus = 0.02f;
    const int ServerBonusMax = 2, PanelBonusMax = 15;

    /// <summary>Research speed from placed lab furniture (+15% each, max 5), BioCore servers (+35% each, max 2)
    /// and lab panels (+2% each, max 15).</summary>
    public static void LabBonuses(out float devices, out float servers, out float panels)
    {
        int labs = 0, srv = 0, pan = 0;
        foreach (var po in PlacedObject.All)
        {
            if (po == null) continue;
            if (Array.IndexOf(LabItems, po.itemId) >= 0) { labs++; if (po.itemId == "lab_server") srv++; }
            else if (Array.IndexOf(LabPanels, po.itemId) >= 0) pan++;
        }
        devices = LabBonus * Mathf.Min(labs, LabBonusMax);
        servers = ServerBonus * Mathf.Min(srv, ServerBonusMax);
        panels = PanelBonus * Mathf.Min(pan, PanelBonusMax);
    }

    static List<ResearchNode> nodes;
    static readonly float[] bonuses = new float[Enum.GetValues(typeof(ResearchEffect)).Length];

    /// <summary>Sum of the effect values of every finished upgrade node with this effect (0 when none).</summary>
    public static float Bonus(ResearchEffect e) => bonuses[(int)e];

    /// <summary>Multiplier for something an upgrade raises (1 + bonus).</summary>
    public static float More(ResearchEffect e) => 1f + bonuses[(int)e];

    /// <summary>Multiplier for something an upgrade lowers (1 − bonus, at least 0.1).</summary>
    public static float Less(ResearchEffect e) => Mathf.Max(0.1f, 1f - bonuses[(int)e]);

    void RecomputeBonuses()
    {
        Array.Clear(bonuses, 0, bonuses.Length);
        int stage = 0;
        foreach (var n in Nodes)
        {
            if (!done.Contains(n.Id)) continue;
            if (n.IsUpgrade) bonuses[(int)n.effect] += n.effectValue;
            stage = Mathf.Max(stage, n.tier);
        }
        // The guide's technology level follows the research: the furthest finished stage + 1
        // (entries that need "tech level N", like the orbital mirror, open with it).
        var gp = GuideProgress.Instance;
        if (gp != null)
        {
            int level = Mathf.Max(gp.startTechLevel, stage + 1);
            if (gp.TechLevel != level) gp.SetTechLevel(level);
        }
    }
    readonly HashSet<string> done = new HashSet<string>();
    ResearchNode current;
    float progress; // seconds of research done on the current node

    /// <summary>Every node in any Resources/Research folder, by column then row.</summary>
    public static IReadOnlyList<ResearchNode> Nodes
    {
        get
        {
            if (nodes == null)
            {
                nodes = new List<ResearchNode>(Resources.LoadAll<ResearchNode>("Research"));
                nodes.Sort((a, b) => a.tier != b.tier ? a.tier.CompareTo(b.tier) : a.branch.CompareTo(b.branch));
            }
            return nodes;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { nodes = null; Array.Clear(bonuses, 0, bonuses.Length); }

    void Awake()
    {
        Instance = this;
        nodes = null;
        foreach (var n in Nodes) if (n.startsResearched) done.Add(n.Id);
        RecomputeBonuses();
        GuideProgress.ResearchGate = IsEntryAllowed;
    }

    void Start()
    {
        foreach (var n in Nodes) if (done.Contains(n.Id)) ApplyUnlocks(n);
        RecomputeBonuses(); // GuideProgress exists by now
    }

    void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        GuideProgress.ResearchGate = null;
    }

    void Update()
    {
        if (current == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        progress += dt * SpeedMultiplier;
        // co-op guest: the host's research finishes it (its state arrives every 2 s); the clock only runs on for the UI
        if (NetSession.IsGuest) { progress = Mathf.Min(progress, current.seconds * 0.999f); return; }
        if (progress >= current.seconds) Finish(current);
    }

    // ---- questions ---------------------------------------------------------------------------------------------

    public ResearchNode Current => current;
    public float Progress01 => current != null ? Mathf.Clamp01(progress / current.seconds) : 0f;
    /// <summary>Real seconds left at the current speed.</summary>
    public float SecondsLeft => current != null ? Mathf.Max(0f, current.seconds - progress) / SpeedMultiplier : 0f;

    public bool IsDone(ResearchNode n) => n != null && done.Contains(n.Id);

    public Status StatusOf(ResearchNode n)
    {
        if (n == null) return Status.Locked;
        if (done.Contains(n.Id)) return Status.Done;
        if (current == n) return Status.Running;
        return PrerequisitesDone(n) ? Status.Available : Status.Locked;
    }

    public bool PrerequisitesDone(ResearchNode n)
    {
        if (n.prerequisites != null) foreach (var p in n.prerequisites) if (p != null && !done.Contains(p.Id)) return false;
        return true;
    }

    /// <summary>Lab furniture placed in the world speeds research up.</summary>
    public static float SpeedMultiplier
    {
        get
        {
            LabBonuses(out float devices, out float servers, out float panels);
            return 1f + devices + servers + panels + Bonus(ResearchEffect.ResearchSpeed);
        }
    }

    public StartResult CanStart(ResearchNode n, Inventory inv)
    {
        if (n == null) return StartResult.Locked;
        if (done.Contains(n.Id)) return StartResult.AlreadyDone;
        if (current != null) return StartResult.Busy;
        if (AdminMode.Creative) return StartResult.Ok; // /god: no prerequisites, uplink or cost
        if (!PrerequisitesDone(n)) return StartResult.Locked;
        if (n.needsUplink && !MachineInfo.UplinkOnline) return StartResult.NoUplink;
        if (!Crafting.HasAll(n.cost, inv)) return StartResult.MissingMaterials;
        return StartResult.Ok;
    }

    /// <summary>The node that has to be researched before this guide entry opens, if any.</summary>
    public static ResearchNode NodeFor(GuideEntry e)
    {
        if (e == null) return null;
        foreach (var n in Nodes)
            if (n.unlocks != null && Array.IndexOf(n.unlocks, e) >= 0) return n;
        return null;
    }

    bool IsEntryAllowed(GuideEntry e)
    {
        var n = NodeFor(e);
        return n == null || done.Contains(n.Id);
    }

    // ---- changes -----------------------------------------------------------------------------------------------

    /// <summary>Takes the cost from the inventory and starts the research.</summary>
    public StartResult StartResearch(ResearchNode n, Inventory inv)
    {
        var r = CanStart(n, inv);
        if (r != StartResult.Ok) return r;
        if (AdminMode.Creative) { Finish(n); return StartResult.Ok; } // /god: done at once, nothing taken
        if (!Crafting.TryTake(n.cost, inv)) return StartResult.MissingMaterials;
        current = n;
        progress = 0f;
        NetWorld.ResearchStarted(n); // co-op guest: the host runs it (the cost was paid here)
        Changed?.Invoke();
        return StartResult.Ok;
    }

    /// <summary>Stops the running research and gives its materials back (what doesn't fit is dropped at the player's feet).</summary>
    public void CancelResearch(Inventory inv)
    {
        if (current == null) return;
        var n = current;
        current = null;
        progress = 0f;
        if (inv != null) NetWorld.ResearchCancelled(); // co-op guest: stop it on the host (refund comes back here)
        if (n.cost != null && inv != null)
            foreach (var ing in n.cost)
            {
                if (ing.item == null) continue;
                int left = inv.TryAdd(ing.item, Mathf.Max(1, ing.amount));
                if (left > 0) SaveSystem.SpawnDropped(ItemStack.New(ing.item, left), inv.transform.position + inv.transform.forward * 0.1f);
            }
        Changed?.Invoke();
    }

    void Finish(ResearchNode n)
    {
        done.Add(n.Id);
        if (current == n) { current = null; progress = 0f; }
        GameStats.Add(GameStats.ResearchDone, 1);
        RecomputeBonuses();
        ApplyUnlocks(n);
        Sfx.Play2D(Sfx.ResearchDone);
        MachineText.Say(string.Format(MachineText.Get("research.completed", "Araştırma tamamlandı: {0}"), n.Name), ScreenNotice.Kind.Success);
        Completed?.Invoke(n);
        Changed?.Invoke();
    }

    // Terraforming technologies in the node count as researched (craftable at their station from now on).
    static void ApplyUnlocks(ResearchNode n)
    {
        var gp = GuideProgress.Instance;
        if (gp == null || n.unlocks == null) return;
        foreach (var u in n.unlocks) if (u is TerraformingTech t) gp.MarkResearched(t);
        gp.NotifyChanged();
    }

    /// <summary>Finishes every node at once (admin /unlockall).</summary>
    public void CompleteAll()
    {
        current = null; progress = 0f;
        foreach (var n in Nodes) { done.Add(n.Id); ApplyUnlocks(n); }
        RecomputeBonuses();
        Changed?.Invoke();
    }

    // ---- save / load -------------------------------------------------------------------------------------------

    [Serializable]
    public class State
    {
        public List<string> done = new List<string>();
        public string current;
        public float progress;
    }

    static ResearchNode Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var n in Nodes) if (n.Id == id) return n;
        return null;
    }

    /// <summary>Co-op: finishes every node in <paramref name="s"/> not done here yet (with the usual message and
    /// unlocks); with <paramref name="takeCurrent"/> (guests, from the host) also takes the running research.</summary>
    public void ApplyRemote(State s, bool takeCurrent)
    {
        if (s == null) return;
        if (s.done != null)
            foreach (var id in s.done)
                if (!done.Contains(id)) { var n = Find(id); if (n != null) Finish(n); }
        if (takeCurrent)
        {
            var cur = Find(s.current);
            if (cur != null && done.Contains(cur.Id)) cur = null;
            current = cur;
            progress = cur != null ? s.progress : 0f;
        }
        Changed?.Invoke();
    }

    /// <summary>Co-op host: a guest started this research (and paid for it).</summary>
    public void StartRemote(string id)
    {
        var n = Find(id);
        if (n == null || current != null || done.Contains(n.Id)) return;
        current = n; progress = 0f;
        Changed?.Invoke();
    }

    /// <summary>Co-op host: a guest cancelled the running research (the guest refunds itself).</summary>
    public void CancelRemote() { if (current == null) return; current = null; progress = 0f; Changed?.Invoke(); }

    public int DoneCount => done.Count;

    public State Export() => new State { done = new List<string>(done), current = current != null ? current.Id : null, progress = progress };

    public void Import(State s)
    {
        if (s == null) return;
        done.Clear();
        foreach (var n in Nodes) if (n.startsResearched) done.Add(n.Id);
        if (s.done != null) foreach (var id in s.done) done.Add(id);
        current = null; progress = 0f;
        foreach (var n in Nodes) if (n.Id == s.current) { current = n; progress = s.progress; }
        foreach (var n in Nodes) if (done.Contains(n.Id)) ApplyUnlocks(n);
        RecomputeBonuses();
        Changed?.Invoke();
    }
}
