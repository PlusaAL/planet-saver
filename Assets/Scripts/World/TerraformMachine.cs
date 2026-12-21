using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A terraforming machine standing in the world (crafted from its <see cref="TerraformingTech"/> in the guide and
/// placed from the inventory). While it exists it raises the tech's planet stat (<see cref="PlanetSystem"/>) and the
/// tech shows as "Active" in the guide.
/// </summary>
public class TerraformMachine : MonoBehaviour
{
    [Tooltip("Bu makinenin teknolojisi (rehberdeki Dünyalaştırma girdisi).")]
    public TerraformingTech tech;

    public static readonly List<TerraformMachine> All = new List<TerraformMachine>();

    IMachineGate gate;
    bool gateLooked;

    /// <summary>False while a condition of the machine is not met (e.g. a bee hive without flowers): it then adds nothing.</summary>
    public bool Working
    {
        get
        {
            if (!gateLooked) { gate = GetComponent<IMachineGate>(); gateLooked = true; }
            return gate == null || gate.Working;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => All.Clear();

    void OnEnable()
    {
        All.Add(this);
        MachineFx.Ensure(gameObject); // animation, effects and sound while it works
        if (tech != null && GuideProgress.Instance != null) GuideProgress.Instance.SetActive(tech, true);
    }

    void OnDisable()
    {
        All.Remove(this);
        if (tech == null || GuideProgress.Instance == null) return;
        foreach (var m in All) if (m != null && m.tech == tech) return; // another one still runs
        GuideProgress.Instance.SetActive(tech, false);
    }

    /// <summary>Status line for the interaction message: "+0.5 Oxygen/s · planet: 42".</summary>
    public string StatusText()
    {
        if (tech == null) return "";
        string stat = MachineText.Get("guide.stat." + tech.effectStat.ToString().ToLowerInvariant(), tech.effectStat.ToString());
        if (!Working) return string.Format(MachineText.Get("machine.status_idle", "{0}: şu an çalışmıyor."), tech.Name);
        return string.Format(MachineText.Get("machine.status", "{0} çalışıyor: saniyede +{1} {2}"), tech.Name, (tech.effectPerSecond * ResearchManager.More(ResearchEffect.TerraformPower)).ToString("0.##"), stat);
    }
}

/// <summary>
/// A condition a machine needs to work (insect colonies need flowers, warmth...). <see cref="TerraformMachine"/>
/// and <see cref="MachineProducer"/> on the same object stop while <see cref="Working"/> is false.
/// </summary>
public interface IMachineGate
{
    bool Working { get; }
}

/// <summary>Localized text with a fallback when the key is missing.</summary>
public static class MachineText
{
    public static string Get(string key, string fallback)
    {
        try
        {
            var s = L10n.Get(key);
            if (!string.IsNullOrEmpty(s) && !s.StartsWith("No translation found")) return s;
        }
        catch (System.Exception) { }
        return fallback;
    }

    /// <summary>Shows a message to the player as an on-screen notification (not in the chat).</summary>
    public static void Say(string text, ScreenNotice.Kind kind = ScreenNotice.Kind.Info)
    {
        if (Application.isPlaying) ScreenNotice.Show(text, kind);
        else Debug.Log(text);
    }
}
