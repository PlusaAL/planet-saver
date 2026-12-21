using UnityEngine;

/// <summary>
/// Rain that comes with terraforming. Once the planet holds enough water and air (Water ≥ <see cref="WaterStart"/>,
/// Pressure ≥ <see cref="PressureStart"/>) clouds gather now and then and showers fall; the wetter and denser the
/// atmosphere, the more often and the harder it rains. Rain streaks fall around the camera, the sky and light dim
/// (<see cref="DayNightCycle"/> reads <see cref="Cloud"/>), the wind picks up (plants sway more, global
/// <c>_WindBoost</c>) and a soft rain sound plays. Rain waters the planet a little (Water and Plants, as an
/// <see cref="IPlanetContributor"/>). Nothing falls inside the shuttle. Admin: /weather rain | clear | auto.
/// Added to the PlanetSystem's object at runtime.
/// </summary>
public class WeatherSystem : MonoBehaviour, IPlanetContributor
{
    public const float WaterStart = 250f, PressureStart = 150f;
    /// <summary>No rain for this many seconds after the game starts or a save loads, whatever the planet values.</summary>
    public const float DryStartSeconds = 600f;
    public static WeatherSystem Instance { get; private set; }

    public enum Mode { Auto, ForceRain, ForceClear }
    public Mode mode = Mode.Auto;

    /// <summary>0 dry … 1 heavy rain (smoothly ramped).</summary>
    public float Rain { get; private set; }
    /// <summary>How hard it is about to rain (0 = dry); the host sends it to co-op guests.</summary>
    public float Target => target;
    float remoteTarget;
    /// <summary>Co-op guest: the host's rain target.</summary>
    public void SetRemoteTarget(float t) => remoteTarget = Mathf.Clamp01(t);
    /// <summary>0 clear … 1 overcast.</summary>
    public float Cloud { get; private set; }
    /// <summary>How likely and how hard rain can be with today's planet values (0 = never).</summary>
    public float Wetness { get; private set; }

    float target, until, nextRoll = -1f, lastNow = -1f;
    bool announced;
    ParticleSystem rain;
    Transform follow;
    AudioSource sound;
    float soundBase;
    static readonly int WindBoostId = Shader.PropertyToID("_WindBoost");

    void Awake() => Instance = this;

    void OnEnable() => PlanetSystem.Contributors.Add(this);
    void OnDisable() => PlanetSystem.Contributors.Remove(this);

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Shader.SetGlobalFloat(WindBoostId, 0f);
    }

    void Start()
    {
        float m = Sfx.UnitsPerMeter;
        follow = new GameObject("Rain").transform;
        rain = FxFactory.Make("RainStreaks", follow, Vector3.zero, new FxFactory.Spec
        {
            color = new Color(0.8f, 0.86f, 0.96f, 0.6f), rate = 0f, lifetime = 1.1f, speed = 9f,
            startSize = 0.035f, endSize = 0.035f, spreadAngle = 0f, radius = 1f, gravity = 0.15f, direction = Vector3.down,
        });
        if (rain != null)
        {
            var main = rain.main;
            main.maxParticles = 5000;
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f * m, 10f * m);
            rain.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // local z (emission direction) points down
            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(20f * m, 20f * m, 0.1f);
            var col = rain.colorOverLifetime;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.9f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = rain.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f; r.lengthScale = 1f;
            rain.Play();
        }
        var clip = Sfx.Clip(Sfx.Rain, out soundBase);
        if (clip != null)
        {
            sound = gameObject.AddComponent<AudioSource>();
            sound.clip = clip; sound.loop = true; sound.spatialBlend = 0f; sound.volume = 0f; sound.playOnAwake = false;
            sound.Play();
        }
    }

    void Update()
    {
        var ps = PlanetSystem.Instance;
        float water = ps != null ? ps.Get(PlanetStat.Water) : 0f, pressure = ps != null ? ps.Get(PlanetStat.Pressure) : 0f;
        Wetness = Mathf.Clamp01((water - WaterStart) / 400f) * Mathf.Clamp01((pressure - PressureStart) / 300f);
        if (Wetness > 0f) Wetness = Mathf.Max(Wetness, 0.15f); // the first showers are light but real

        float now = GameClock.Now;
        // A loaded save sets the clock one frame after the scene starts, so the clock can jump far ahead:
        // move the planned times along with it instead of rolling for rain at once.
        if (lastNow >= 0f && Mathf.Abs(now - lastNow) > 5f) { nextRoll += now - lastNow; until += now - lastNow; }
        lastNow = now;
        if (nextRoll < 0f) nextRoll = now + DryStartSeconds;
        // and whatever the clock says, the first minutes of a session (new game or loaded save) stay dry
        bool dryStart = Time.timeSinceLevelLoad < DryStartSeconds;
        if (NetSession.IsGuest) target = remoteTarget; // co-op: the host rolls the weather
        else switch (mode)
        {
            case Mode.ForceRain: target = Mathf.Max(0.6f, Wetness); break;
            case Mode.ForceClear: target = 0f; break;
            default:
                // dry spells of 8–15 min after a shower, a roll every 3–6 min; showers last 1.5–3 min (longer when wetter)
                if (target > 0f && now >= until) { target = 0f; nextRoll = now + Random.Range(480f, 900f); }
                else if (target <= 0f && now >= nextRoll && !dryStart)
                {
                    nextRoll = now + Random.Range(180f, 360f);
                    if (Wetness > 0f && Random.value < 0.15f + 0.35f * Wetness)
                    {
                        target = Mathf.Lerp(0.25f, 1f, Wetness) * Random.Range(0.6f, 1f);
                        until = now + Random.Range(90f, 180f) * (0.7f + Wetness);
                    }
                }
                break;
        }

        // clouds gather before the rain and clear after it
        float cloudTarget = Mathf.Max(target > 0f ? 0.55f + 0.45f * target : 0f, Wetness * 0.2f);
        Cloud = Mathf.MoveTowards(Cloud, cloudTarget, Time.deltaTime / 25f);
        float rainTarget = Cloud > 0.5f ? target : 0f;
        Rain = Mathf.MoveTowards(Rain, rainTarget, Time.deltaTime / 18f);

        if (Rain > 0.05f && !announced)
        {
            announced = true;
            GameStats.Add(GameStats.RainSeen, 1);
            MachineText.Say(MachineText.Get("weather.first_rain", "Mars'ta yağmur yağıyor! Dünyalaştırma işe yarıyor."), ScreenNotice.Kind.Success);
        }

        Shader.SetGlobalFloat(WindBoostId, Cloud * 1.2f + Rain * 1.5f);

        bool inside = InteriorEnvironment.Inside;
        var cam = Camera.main;
        if (rain != null && cam != null)
        {
            float m = Sfx.UnitsPerMeter;
            follow.position = cam.transform.position + Vector3.up * 9f * m + cam.transform.forward * 5f * m;
            var em = rain.emission;
            em.rateOverTime = inside ? 0f : 4200f * Rain;
        }
        if (sound != null)
            sound.volume = soundBase * GameSettings.SfxVolume * Rain * (inside ? 0.25f : 1f);
    }

    public void AddRates(float[] perSecond)
    {
        perSecond[(int)PlanetStat.Water] += 0.08f * Rain;
        perSecond[(int)PlanetStat.Plants] += 0.03f * Rain;
    }
}
