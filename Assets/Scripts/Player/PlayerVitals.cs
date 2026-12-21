using UnityEngine;

/// <summary>The four survival bars of the player.</summary>
public enum VitalType { Hunger, Thirst, Stamina, Oxygen }

/// <summary>
/// The astronaut's survival values: hunger, thirst, stamina and oxygen (0 … max, full = good).
///
/// - Hunger and thirst go down slowly over time; food and water items will refill them later
///   through <see cref="Eat"/> and <see cref="Drink"/>.
/// - Stamina goes down while running and slowly refills while walking (faster when standing still).
///   When it runs out the astronaut is exhausted and can't run until it has refilled to
///   <see cref="exhaustedRecoverAt"/>.
/// - Oxygen drains outside an <see cref="OxygenZone"/> (a full tank lasts about 2.8 minutes) and refills inside one.
/// </summary>
[DisallowMultipleComponent]
public class PlayerVitals : MonoBehaviour
{
    [Header("En yüksek değerler")]
    public float maxHunger = 100f;
    public float maxThirst = 100f;
    public float maxStamina = 100f;
    public float maxOxygen = 100f;

    [Header("Açlık / Susuzluk")]
    [Tooltip("Açlığın tamamen dolu iken sıfıra inme süresi (dakika).")]
    [Min(0.1f)] public float hungerEmptyMinutes = 40f;
    [Tooltip("Susuzluğun tamamen dolu iken sıfıra inme süresi (dakika).")]
    [Min(0.1f)] public float thirstEmptyMinutes = 25f;

    [Header("Stamina")]
    [Tooltip("Koşarken saniyede azalan stamina. 3,6 = dolu staminayla yaklaşık 28 sn koşu.")]
    public float staminaRunCostPerSecond = 3.6f;
    [Tooltip("Bir zıplamanın maliyeti, 'kaç saniyelik koşuya denk' olarak. Koşu maliyetiyle birlikte ölçeklenir (1,1 sn ≈ çubuğun bir çizgisi).")]
    public float jumpCostInRunSeconds = 1.1f;
    [Tooltip("Yürürken saniyede dolan stamina.")]
    public float staminaRegenWalking = 6f;
    [Tooltip("Dururken saniyede dolan stamina.")]
    public float staminaRegenIdle = 12f;
    [Tooltip("Koşmayı bıraktıktan sonra dolmaya başlamadan önce beklenen süre (sn).")]
    public float staminaRegenDelay = 0.8f;
    [Tooltip("Stamina biterse tekrar koşabilmek için dolması gereken miktar.")]
    public float exhaustedRecoverAt = 25f;

    [Header("Oksijen")]
    [Tooltip("Açıkken oksijen alanının (mekiğin çevresi) dışında oksijen azalır.")]
    public bool drainOxygen = true;
    [Tooltip("Alan dışında saniyede azalan oksijen. 0,6 = dolu tüp yaklaşık 2,8 dakika (testçiler 0,25'i çok yavaş buldu).")]
    public float oxygenDrainPerSecond = 0.6f;
    [Tooltip("Oksijen alanında saniyede dolan oksijen.")]
    public float oxygenRefillPerSecond = 20f;

    float hunger, thirst, stamina, oxygen;
    float lastRunTime = float.NegativeInfinity;
    AstronautController mover;

    public float Hunger => hunger;
    public float Thirst => thirst;
    public float Stamina => stamina;
    public float Oxygen => oxygen;

    /// <summary>Set by <see cref="OxygenZone"/>: inside a breathable area oxygen refills instead of draining.</summary>
    public bool InOxygenZone { get; set; }

    /// <summary>True after stamina ran out, until it has refilled to <see cref="exhaustedRecoverAt"/>.</summary>
    public bool IsExhausted { get; private set; }

    /// <summary>Whether the astronaut may run right now.</summary>
    public bool CanRun => !IsExhausted && stamina > 0f;

    /// <summary>Stamina one jump costs (scaled to the running cost).</summary>
    public float JumpCost => staminaRunCostPerSecond * jumpCostInRunSeconds * ResearchManager.Less(ResearchEffect.StaminaCost);

    /// <summary>Whether there is stamina for a jump (not exhausted and at least half a jump's cost left).</summary>
    public bool CanJump => !IsExhausted && stamina >= JumpCost * 0.5f;

    /// <summary>Takes the stamina for one jump; refilling waits like after running.</summary>
    public void SpendJump()
    {
        stamina = Mathf.Max(0f, stamina - JumpCost);
        lastRunTime = Time.time;
        if (stamina <= 0f) IsExhausted = true;
    }

    void Awake()
    {
        hunger = maxHunger; thirst = maxThirst; stamina = maxStamina; oxygen = maxOxygen;
        mover = GetComponent<AstronautController>();
        // screen effects when running low, death and respawn when hunger, thirst or oxygen runs out
        if (Application.isPlaying && GetComponent<PlayerSurvival>() == null) gameObject.AddComponent<PlayerSurvival>();
    }

    void Update()
    {
        if (AdminMode.Creative) { if (hunger < maxHunger || oxygen < maxOxygen || stamina < maxStamina || thirst < maxThirst) Revive(); return; } // /god
        float dt = Time.deltaTime;

        // survival research makes the suit use less (ResearchManager upgrades)
        hunger = Mathf.Max(0f, hunger - maxHunger / (hungerEmptyMinutes * 60f) * ResearchManager.Less(ResearchEffect.HungerRate) * dt);
        thirst = Mathf.Max(0f, thirst - maxThirst / (thirstEmptyMinutes * 60f) * ResearchManager.Less(ResearchEffect.ThirstRate) * dt);

        if (mover != null && mover.IsRunning)
        {
            stamina = Mathf.Max(0f, stamina - staminaRunCostPerSecond * ResearchManager.Less(ResearchEffect.StaminaCost) * dt);
            lastRunTime = Time.time;
            if (stamina <= 0f) IsExhausted = true;
        }
        else if (Time.time - lastRunTime >= staminaRegenDelay)
        {
            bool moving = mover != null && mover.IsMoving;
            stamina = Mathf.Min(maxStamina, stamina + (moving ? staminaRegenWalking : staminaRegenIdle) * dt);
        }
        if (IsExhausted && stamina >= exhaustedRecoverAt) IsExhausted = false;

        if (InOxygenZone) oxygen = Mathf.Min(maxOxygen, oxygen + oxygenRefillPerSecond * dt);
        else if (drainOxygen) oxygen = Mathf.Max(0f, oxygen - oxygenDrainPerSecond * ResearchManager.Less(ResearchEffect.OxygenDrain) * dt);
    }

    /// <summary>Fills every value and clears exhaustion (/rev).</summary>
    public void Revive()
    {
        hunger = maxHunger; thirst = maxThirst; stamina = maxStamina; oxygen = maxOxygen;
        IsExhausted = false;
        lastRunTime = float.NegativeInfinity;
    }

    // ---- for items and later systems -------------------------------------------------------------------------

    /// <summary>Food item: adds to hunger (clamped to max).</summary>
    public void Eat(float amount) => Change(VitalType.Hunger, amount);

    /// <summary>Water item: adds to thirst (clamped to max).</summary>
    public void Drink(float amount) => Change(VitalType.Thirst, amount);

    /// <summary>Adds (positive) or removes (negative) an amount from one value.</summary>
    public void Change(VitalType type, float delta) => Set(type, Get(type) + delta);

    public void Set(VitalType type, float value)
    {
        value = Mathf.Clamp(value, 0f, GetMax(type));
        switch (type)
        {
            case VitalType.Hunger: hunger = value; break;
            case VitalType.Thirst: thirst = value; break;
            case VitalType.Stamina:
                stamina = value;
                if (stamina <= 0f) IsExhausted = true;
                else if (stamina >= exhaustedRecoverAt) IsExhausted = false;
                break;
            case VitalType.Oxygen: oxygen = value; break;
        }
    }

    public float Get(VitalType type)
    {
        switch (type)
        {
            case VitalType.Hunger: return hunger;
            case VitalType.Thirst: return thirst;
            case VitalType.Stamina: return stamina;
            default: return oxygen;
        }
    }

    public float GetMax(VitalType type)
    {
        switch (type)
        {
            case VitalType.Hunger: return maxHunger;
            case VitalType.Thirst: return maxThirst;
            case VitalType.Stamina: return maxStamina;
            default: return maxOxygen;
        }
    }

    /// <summary>Value between 0 and 1.</summary>
    public float Normalized(VitalType type)
    {
        float max = GetMax(type);
        return max > 0f ? Get(type) / max : 0f;
    }
}
