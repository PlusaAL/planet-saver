using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Supplies the planet's current values. A future terraforming system implements this and registers itself.</summary>
public interface IPlanetStatsProvider
{
    float Get(PlanetStat stat);
}

/// <summary>
/// The player's progress in the guide: technology level, which entries are unlocked, which technologies are
/// researched / active, and (when a planet system exists) the planet's values. Decides what the guide shows
/// as locked. Saved by <see cref="SaveSystem"/> through <see cref="Export"/> / <see cref="Import"/>.
///
/// Hooks for later systems:
///   GuideProgress.Instance.SetTechLevel(n), .Unlock(entry), .MarkResearched(tech), .SetActive(tech, true)
///   GuideProgress.PlanetStats = myTerraformingSystem;   // feeds PlanetStat requirements
/// </summary>
public class GuideProgress : MonoBehaviour
{
    public enum TechStatus { Locked, Researchable, Craftable, Active }

    [Tooltip("Başlangıç teknoloji seviyesi.")]
    [Min(0)] public int startTechLevel = 1;

    public static GuideProgress Instance { get; private set; }

    /// <summary>Planet values for PlanetStat requirements; null until a terraforming system registers.</summary>
    public static IPlanetStatsProvider PlanetStats { get; set; }

    /// <summary>Research tree check (set by ResearchManager): false keeps an entry locked until its research is done.</summary>
    public static Func<GuideEntry, bool> ResearchGate { get; set; }

    public int TechLevel { get; private set; }
    public event Action Changed;

    readonly HashSet<string> unlocked = new HashSet<string>();
    readonly HashSet<string> researched = new HashSet<string>();
    readonly HashSet<string> active = new HashSet<string>();
    readonly HashSet<string> built = new HashSet<string>();   // crafting stations the player has built

    void Awake()
    {
        Instance = this;
        TechLevel = startTechLevel;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { PlanetStats = null; ResearchGate = null; }

    /// <summary>Tells listeners (the guide) that lock states may have changed.</summary>
    public void NotifyChanged() => Changed?.Invoke();

    // ---- changes -------------------------------------------------------------------------------------------

    public void SetTechLevel(int level) { TechLevel = Mathf.Max(0, level); Changed?.Invoke(); }
    public void Unlock(GuideEntry e) { if (e != null && unlocked.Add(e.Id)) Changed?.Invoke(); }
    public void MarkResearched(TerraformingTech t) { if (t != null && researched.Add(t.Id)) Changed?.Invoke(); }
    public void SetActive(TerraformingTech t, bool on)
    {
        if (t == null) return;
        if (on ? active.Add(t.Id) : active.Remove(t.Id)) Changed?.Invoke();
    }

    /// <summary>Marks a crafting station as built (its recipes can be crafted from now on).</summary>
    public void MarkBuilt(CraftingStation s) { if (s != null && built.Add(s.Id)) Changed?.Invoke(); }

    /// <summary>Whether a station is available for crafting (built by the player, or comes with the shuttle).</summary>
    public bool IsBuilt(CraftingStation s) => s != null && (s.startsBuilt || built.Contains(s.Id));

    // ---- save / load -----------------------------------------------------------------------------------

    [Serializable]
    public class State
    {
        public int techLevel;
        public List<string> unlocked = new List<string>();
        public List<string> researched = new List<string>();
        public List<string> active = new List<string>();
        public List<string> built = new List<string>();
    }

    public State Export() => new State
    {
        techLevel = TechLevel,
        unlocked = new List<string>(unlocked), researched = new List<string>(researched),
        active = new List<string>(active), built = new List<string>(built),
    };

    public void Import(State s)
    {
        if (s == null) return;
        TechLevel = s.techLevel;
        Fill(unlocked, s.unlocked); Fill(researched, s.researched); Fill(active, s.active); Fill(built, s.built);
        Changed?.Invoke();
    }

    /// <summary>Co-op: adds everything in <paramref name="s"/> (sets only grow, so every game ends up the same). True if anything changed.</summary>
    public bool Merge(State s)
    {
        if (s == null) return false;
        bool changed = false;
        if (s.techLevel > TechLevel) { TechLevel = s.techLevel; changed = true; }
        changed |= Union(unlocked, s.unlocked);
        changed |= Union(researched, s.researched);
        changed |= Union(active, s.active);
        changed |= Union(built, s.built);
        if (changed) Changed?.Invoke();
        return changed;
    }

    static bool Union(HashSet<string> set, List<string> from)
    {
        bool c = false;
        if (from != null) foreach (var x in from) c |= set.Add(x);
        return c;
    }

    static void Fill(HashSet<string> set, List<string> from) { set.Clear(); if (from != null) foreach (var x in from) set.Add(x); }

    /// <summary>Unlocks and researches everything (admin / testing).</summary>
    public void UnlockAll()
    {
        foreach (var e in GuideLibrary.All)
        {
            unlocked.Add(e.Id);
            if (e is TerraformingTech) researched.Add(e.Id);
        }
        if (ResearchManager.Instance != null) ResearchManager.Instance.CompleteAll();
        Changed?.Invoke();
    }

    // ---- questions -----------------------------------------------------------------------------------------

    public bool IsUnlocked(GuideEntry e) => IsUnlocked(e, 0);

    bool IsUnlocked(GuideEntry e, int depth)
    {
        if (e == null) return false;
        if (ResearchGate != null && !ResearchGate(e)) return false;
        if (e.startsUnlocked || unlocked.Contains(e.Id)) return true;
        if (e.requirements == null || e.requirements.Length == 0 || depth > 8) return false;
        foreach (var r in e.requirements) if (!IsMet(r, depth)) return false;
        return true;
    }

    public bool IsMet(UnlockRequirement r) => IsMet(r, 0);

    bool IsMet(UnlockRequirement r, int depth)
    {
        if (r == null) return true;
        switch (r.kind)
        {
            case UnlockRequirement.Kind.TechLevel: return TechLevel >= r.techLevel;
            case UnlockRequirement.Kind.EntryUnlocked: return r.entry != null && IsUnlocked(r.entry, depth + 1);
            case UnlockRequirement.Kind.PlanetStat: return PlanetStats != null && PlanetStats.Get(r.stat) >= r.minValue;
            case UnlockRequirement.Kind.StationBuilt: return r.entry is CraftingStation st && IsBuilt(st);
        }
        return false;
    }

    public TechStatus Status(TerraformingTech t)
    {
        if (t == null) return TechStatus.Locked;
        if (active.Contains(t.Id)) return TechStatus.Active;
        if (!IsUnlocked(t)) return TechStatus.Locked;
        return t.startsResearched || researched.Contains(t.Id) ? TechStatus.Craftable : TechStatus.Researchable;
    }

    /// <summary>Current value of a planet stat, or null if nothing measures it yet.</summary>
    public static float? PlanetValue(PlanetStat stat) => PlanetStats != null ? PlanetStats.Get(stat) : (float?)null;
}
