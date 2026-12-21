using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Sets up the sounds that need no scene edits whenever a scene loads: Mars wind outside the shuttle (fades out
/// inside), footsteps and landings for the player, and a click for every UI button in any scene.
/// </summary>
public static class GameAudio
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Setup();
    }

    static void OnLoaded(Scene s, LoadSceneMode mode) => Setup();

    static void Setup()
    {
        if (Object.FindAnyObjectByType<UiClickSounds>() == null) new GameObject("UI Click Sounds").AddComponent<UiClickSounds>();
        var player = Object.FindAnyObjectByType<AstronautController>();
        if (player == null) return;
        if (player.GetComponent<Footsteps>() == null) player.gameObject.AddComponent<Footsteps>();
        if (Object.FindAnyObjectByType<MarsAmbience>() == null) new GameObject("Mars Ambience").AddComponent<MarsAmbience>();
    }
}

/// <summary>Wind outside; quiet inside the shuttle (its own room sounds take over). Slow gusts change the volume.</summary>
public class MarsAmbience : MonoBehaviour
{
    AudioSource wind;
    float baseVolume, level;

    void Start()
    {
        var clip = Sfx.Clip(Sfx.Wind, out baseVolume);
        if (clip == null) { enabled = false; return; }
        wind = gameObject.AddComponent<AudioSource>();
        wind.clip = clip; wind.loop = true; wind.spatialBlend = 0f; wind.volume = 0f; wind.playOnAwake = false;
        wind.Play();
    }

    void Update()
    {
        float target = InteriorEnvironment.Inside ? 0.06f : 1f;
        level = Mathf.MoveTowards(level, target, Time.unscaledDeltaTime * 0.6f);
        float t = Time.unscaledTime;
        float gust = 0.78f + 0.22f * Mathf.Sin(t * 0.21f) * Mathf.Sin(t * 0.077f + 1.3f);
        wind.volume = baseVolume * level * gust * GameSettings.SfxVolume;
        wind.pitch = 0.94f + 0.08f * gust;
    }
}

/// <summary>Footstep sounds from the distance the player actually walks (sand outside, metal in the shuttle).</summary>
public class Footsteps : MonoBehaviour
{
    CharacterController controller;
    AstronautController mover;
    Vector3 last;
    float travelled, airTime;
    bool wasGrounded = true;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        mover = GetComponent<AstronautController>();
        last = transform.position;
    }

    void Update()
    {
        if (Time.deltaTime <= 0f || controller == null) return;
        float m = Sfx.UnitsPerMeter;
        var p = transform.position;
        var d = p - last; last = p;
        bool grounded = controller.isGrounded || !mover.IsJumping && Physics.Raycast(p + Vector3.up * 0.1f * m, Vector3.down, 0.35f * m, ~0, QueryTriggerInteraction.Ignore);
        if (mover.Noclip) { travelled = 0f; wasGrounded = true; return; }
        if (d.magnitude > 2f * m) { travelled = 0f; return; } // teleported

        if (!grounded) airTime += Time.deltaTime;
        else
        {
            if (!wasGrounded && airTime > 0.25f) Step(Sfx.Land, 0.9f);
            airTime = 0f;
            d.y = 0f;
            travelled += d.magnitude / m;
            float stride = mover.IsRunning ? 1.45f : 1.05f; // metres between footfalls
            if (travelled >= stride) { travelled = 0f; Step(InteriorEnvironment.Inside ? Sfx.StepMetal : Sfx.StepSand, mover.IsRunning ? 0.85f : 0.6f); }
        }
        wasGrounded = grounded;
    }

    void Step(string id, float volume) => Sfx.Play(id, transform.position, volume, 0.1f, 15f);
}

/// <summary>A click when the mouse presses any interactable UI control (buttons, toggles, sliders, tiles).</summary>
public class UiClickSounds : MonoBehaviour
{
    readonly List<RaycastResult> hits = new List<RaycastResult>();
    PointerEventData data;
    EventSystem dataFor;

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame || EventSystem.current == null) return;
        if (data == null || dataFor != EventSystem.current) { dataFor = EventSystem.current; data = new PointerEventData(dataFor); }
        data.position = mouse.position.ReadValue();
        hits.Clear();
        EventSystem.current.RaycastAll(data, hits);
        if (hits.Count == 0) return;
        var go = hits[0].gameObject;
        var sel = go.GetComponentInParent<Selectable>();
        bool clickable = sel != null ? sel.IsInteractable() : ExecuteEvents.GetEventHandler<IPointerClickHandler>(go) != null;
        if (clickable) Sfx.Play2D(Sfx.UiClick, 0.7f);
    }
}
