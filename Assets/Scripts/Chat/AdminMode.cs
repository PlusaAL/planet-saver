using UnityEngine;

/// <summary>
/// Testing switches set by admin chat commands.
/// <see cref="Creative"/> (/god): crafting, building and research need no materials, stations, research or time;
/// vitals don't drain. Machines, saplings and grass keep their normal pace (use /speed to hurry time).
/// Time speed (/speed) is plain <see cref="Time.timeScale"/>: the menus that pause keep and restore it.
/// </summary>
public static class AdminMode
{
    public static bool Creative { get; private set; }

    /// <summary>Planet values /god raises every stat to (everything in the game opens below this).</summary>
    public const float MaxPlanetValue = 500f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => Creative = false;

    public static void SetCreative(bool on)
    {
        Creative = on;
        if (!on) return;

        var gp = GuideProgress.Instance;
        if (gp != null)
        {
            gp.UnlockAll(); // also finishes every research node, which raises the tech level
            foreach (var e in GuideLibrary.All) if (e is CraftingStation st) gp.MarkBuilt(st);
            gp.NotifyChanged();
        }
        var ps = PlanetSystem.Instance;
        if (ps != null)
            foreach (PlanetStat s in System.Enum.GetValues(typeof(PlanetStat)))
                if (s != PlanetStat.TerraformIndex && ps.Get(s) < MaxPlanetValue) ps.Set(s, MaxPlanetValue);
        foreach (var v in Object.FindObjectsByType<PlayerVitals>(FindObjectsInactive.Exclude)) v.Revive();
    }
}
