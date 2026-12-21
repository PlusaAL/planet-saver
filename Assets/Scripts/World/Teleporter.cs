using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Teleport pad: stand on it and press E to move to <see cref="destination"/> (position and facing).
/// The screen fades to black and back, and the game controls are held during the jump.
/// <see cref="entersInterior"/> tells whether the destination is inside the shuttle: the sun is switched off
/// inside (the interior is lit by its own lights) and back on when leaving.
/// </summary>
public class Teleporter : MonoBehaviour, IInteractable
{
    [Tooltip("Varış noktası (konum ve bakış yönü).")]
    public Transform destination;
    [Tooltip("Hedef mekiğin içi mi? (içeride güneş kapanır)")]
    public bool entersInterior;
    [Tooltip("Etkileşim yazısındaki eylem (UI tablosundaki anahtar).")]
    public string verbKey = "interact.teleport";
    [Tooltip("Etkileşim yazısındaki ad (UI tablosundaki anahtar).")]
    public string nameKey = "teleport.inside";
    [Tooltip("Kararma ve açılma süresi (sn).")]
    public float fadeSeconds = 0.3f;

    static bool busy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { busy = false; InteriorEnvironment.Reset(); }

    public bool CanInteract => destination != null && !busy;
    public string VerbKey => verbKey;
    public int Priority => 1; // above the shuttle storage, below dropped items
    public string DisplayName => Localized(nameKey, "");

    public void Interact(PlayerInteractor player)
    {
        if (!CanInteract) return;
        var mover = player.GetComponent<AstronautController>();
        if (mover == null) return;
        Sfx.Play2D(Sfx.Teleport);
        StartCoroutine(Travel(mover));
    }

    IEnumerator Travel(AstronautController mover)
    {
        busy = true;
        GameplayInput.Block(this);
        var fader = ScreenFader.Get();
        yield return fader.Fade(1f, fadeSeconds);

        mover.TeleportTo(destination.position, Quaternion.Euler(0f, destination.eulerAngles.y, 0f));
        InteriorEnvironment.SetInside(entersInterior);
        var cam = FindAnyObjectByType<ThirdPersonCameraFollow>();
        if (cam != null) cam.Snap();

        // a few frames for the camera (and the renderer's history after the big jump) to settle
        for (int f = 0; f < 3; f++) yield return null;
        GameplayInput.Unblock(this);
        yield return fader.Fade(0f, fadeSeconds);
        busy = false;
    }

    void OnDisable()
    {
        if (busy) { busy = false; GameplayInput.Unblock(this); }
    }

    static string Localized(string key, string fallback)
    {
        if (string.IsNullOrEmpty(key)) return fallback;
        try { var s = L10n.Get(key); if (!string.IsNullOrEmpty(s) && !s.StartsWith("No translation found")) return s; }
        catch (System.Exception) { }
        return fallback;
    }
}

/// <summary>Switches the outdoor lighting off while the player is inside the shuttle, and back on outside.</summary>
public static class InteriorEnvironment
{
    public static bool Inside { get; private set; }
    static readonly List<Light> disabledSuns = new List<Light>();

    public static void SetInside(bool inside)
    {
        if (inside == Inside) return;
        Inside = inside;
        if (inside)
        {
            disabledSuns.Clear();
            foreach (var l in Object.FindObjectsByType<Light>())
                if (l.type == LightType.Directional && l.enabled) { l.enabled = false; disabledSuns.Add(l); }
        }
        else
        {
            foreach (var l in disabledSuns) if (l != null) l.enabled = true;
            disabledSuns.Clear();
        }
    }

    internal static void Reset() { Inside = false; disabledSuns.Clear(); }
}
