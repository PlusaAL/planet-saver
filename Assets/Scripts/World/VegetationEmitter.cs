using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A source of plant life (seed pot, seed spreader, flower field, grown tree): grass spreads around it once the
/// planet's Plants value rises, wider and denser as it grows (see <see cref="VegetationSystem"/>).
/// </summary>
public class VegetationEmitter : MonoBehaviour
{
    [Tooltip("Ne kadar çim yayar (tohum ekici büyük, saksı küçük).")]
    [Min(0.1f)] public float strength = 1f;
    [Tooltip("Çevresinde çiçek de açar (çiçek tarlası).")]
    public bool flowers;
    [Tooltip("Kapalıyken yaymaz (ör. olgunlaşmamış fidan).")]
    public bool active = true;

    public static readonly List<VegetationEmitter> All = new List<VegetationEmitter>();
    /// <summary>Raised when an emitter appears, disappears or turns on / off.</summary>
    public static event System.Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { All.Clear(); Changed = null; }

    /// <summary>Seconds this emitter has been spreading (game time). Grass reaches its full extent after
    /// <see cref="VegetationSystem.SpreadSeconds"/>, so a newly placed pot greens its surroundings slowly.</summary>
    public float Age { get; private set; }

    void OnEnable()
    {
        // already there when the scene (or a save) loads: fully spread at once, no slow regrowth
        if (Time.timeSinceLevelLoad < 5f) Age = VegetationSystem.SpreadSeconds;
        All.Add(this); Changed?.Invoke();
    }

    void Update()
    {
        if (active && Age < VegetationSystem.SpreadSeconds) Age += Time.deltaTime;
    }
    void OnDisable() { All.Remove(this); Changed?.Invoke(); }

    public void SetActive(bool on)
    {
        if (active == on) return;
        active = on;
        Changed?.Invoke();
    }
}
