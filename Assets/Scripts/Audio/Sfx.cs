using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays the game's sound effects (<see cref="SoundLibrary"/>): one-shots in the world (3D, pooled sources),
/// flat UI sounds (2D) and looping sources for machines and ambience. Volumes follow the Sound Effects setting.
/// Distances are in metres and converted with the player's scale (1 unit ≈ 4.7 m).
/// </summary>
public static class Sfx
{
    // ids (clip names in the library)
    public const string StepSand = "step_sand", StepMetal = "step_metal", Land = "land",
        Place = "place", Pickup = "pickup", Drop = "drop", Harvest = "harvest", HarvestBreak = "harvest_break",
        Craft = "craft", Error = "error", ResearchDone = "research_done", Achievement = "achievement", UiClick = "ui_click", UiOpen = "ui_open",
        UiClose = "ui_close", Teleport = "teleport", Produce = "produce", Grown = "grown", Open = "open",
        Consume = "consume", Wind = "wind_loop", Hum = "hum_loop", SoftHum = "softhum_loop", Buzz = "buzz_loop",
        Drill = "drill_loop", Steam = "steam_loop", Bubbles = "bubble_loop", Rain = "rain_loop", Fire = "fire_loop";

    static SoundLibrary library;
    static bool loaded;
    static GameObject host;
    static AudioSource flat;
    static readonly List<AudioSource> pool = new List<AudioSource>();
    static int next;
    static float unitsPerMeter = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { library = null; loaded = false; host = null; flat = null; pool.Clear(); next = 0; unitsPerMeter = -1f; }

    static SoundLibrary Library
    {
        get
        {
            if (!loaded) { loaded = true; library = Resources.Load<SoundLibrary>("Audio/SoundLibrary"); }
            return library;
        }
    }

    /// <summary>World units per real metre (from the player's capsule; ~0.211).</summary>
    public static float UnitsPerMeter
    {
        get
        {
            if (unitsPerMeter > 0f) return unitsPerMeter;
            var mover = Object.FindAnyObjectByType<AstronautController>();
            var cc = mover != null ? mover.GetComponent<CharacterController>() : null;
            unitsPerMeter = cc != null ? cc.height * mover.transform.lossyScale.y / mover.characterHeightMeters : 0.211f;
            return unitsPerMeter;
        }
    }

    public static AudioClip Clip(string id, out float volume)
    {
        volume = 1f;
        var e = Library != null ? Library.Find(id) : null;
        if (e == null || e.clips == null || e.clips.Length == 0) return null;
        volume = e.volume;
        return e.clips[Random.Range(0, e.clips.Length)];
    }

    static void EnsureHost()
    {
        if (host != null) return;
        host = new GameObject("Sfx");
        Object.DontDestroyOnLoad(host);
        flat = host.AddComponent<AudioSource>();
        flat.playOnAwake = false; flat.spatialBlend = 0f; flat.ignoreListenerPause = true;
        pool.Clear();
        for (int i = 0; i < 16; i++)
        {
            var go = new GameObject("Sfx3D_" + i);
            go.transform.SetParent(host.transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            Spatial(s, 1.5f, 35f);
            pool.Add(s);
        }
    }

    /// <summary>Sets up a 3D source: full volume within <paramref name="nearMeters"/>, silent past <paramref name="farMeters"/>.</summary>
    public static void Spatial(AudioSource s, float nearMeters, float farMeters)
    {
        float m = UnitsPerMeter;
        s.spatialBlend = 1f; s.dopplerLevel = 0f; s.spread = 40f;
        s.rolloffMode = AudioRolloffMode.Custom;
        s.minDistance = nearMeters * m; s.maxDistance = farMeters * m;
        // gentle fall-off: half volume at about a third of the way out, nothing at the far end
        s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.08f, 1f), new Keyframe(0.35f, 0.45f), new Keyframe(0.7f, 0.12f), new Keyframe(1f, 0f)));
    }

    /// <summary>A sound at a place in the world.</summary>
    public static void Play(string id, Vector3 position, float volume = 1f, float pitchJitter = 0.06f, float farMeters = 35f)
    {
        var clip = Clip(id, out float baseVolume);
        if (clip == null) return;
        EnsureHost();
        var s = pool[next]; next = (next + 1) % pool.Count;
        s.transform.position = position;
        s.maxDistance = farMeters * UnitsPerMeter;
        s.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        s.volume = baseVolume * volume * GameSettings.SfxVolume;
        s.clip = clip;
        s.Play();
    }

    /// <summary>A flat (UI / player) sound, heard the same everywhere; plays while the game is paused too.</summary>
    public static void Play2D(string id, float volume = 1f)
    {
        var clip = Clip(id, out float baseVolume);
        if (clip == null) return;
        EnsureHost();
        flat.PlayOneShot(clip, baseVolume * volume * GameSettings.SfxVolume);
    }

    /// <summary>Adds a looping 3D source to <paramref name="go"/> (machines). Starts silent; set its volume to play.</summary>
    public static AudioSource Loop(GameObject go, string id, float nearMeters, float farMeters, out float baseVolume)
    {
        var clip = Clip(id, out baseVolume);
        if (clip == null) return null;
        var s = go.AddComponent<AudioSource>();
        s.clip = clip; s.loop = true; s.playOnAwake = false; s.volume = 0f;
        Spatial(s, nearMeters, farMeters);
        s.Play();
        s.time = Random.Range(0f, clip.length * 0.9f); // machines side by side don't hum in step
        return s;
    }
}
