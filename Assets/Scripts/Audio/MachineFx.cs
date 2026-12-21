using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Life for placed machines, added at runtime by <see cref="TerraformMachine"/> / <see cref="MachineProducer"/> /
/// <see cref="TreeGrowth"/>: plants on them sway in the wind, indicator lamps pulse, rotors spin (children named
/// "Spin"), the orbital mirror's dish tracks the sun ("Track"), and each kind gets its own effect and sound while it
/// works (steam, gas, bubbles, drill dust, sprinkler mist, bee buzz, machine hum). Lamps dim and effects stop when
/// the machine can't work (<see cref="IMachineGate"/>). Far away (beyond ~70 m) nothing is updated.
/// </summary>
public class MachineFx : MonoBehaviour
{
    const float ActiveMeters = 70f;

    struct Crawler { public Transform t; public Vector3 rest, dir, restScale; public Quaternion restRot; public float phase; }
    readonly List<Crawler> crawlers = new List<Crawler>(), wrigglers = new List<Crawler>();
    readonly List<Transform> nozzles = new List<Transform>();
    readonly List<ParticleSystem> pulsed = new List<ParticleSystem>(); // sprinklers spray in bursts
    Transform drip; Vector3 dripRest, dripScale;
    readonly List<Renderer> lamps = new List<Renderer>();
    readonly List<Color> lampColors = new List<Color>();
    readonly List<ParticleSystem> effects = new List<ParticleSystem>();
    Transform spin, track;
    Quaternion trackRest;
    Light glow; float glowBase;
    Transform shake; Vector3 shakeRest;
    AudioSource hum; float humVolume;
    TerraformMachine machine; IMachineGate gate;
    MaterialPropertyBlock block;
    bool effectsOn;
    float seed;
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    public static void Ensure(GameObject go)
    {
        if (Application.isPlaying && go.GetComponent<MachineFx>() == null) go.AddComponent<MachineFx>();
    }

    void Start()
    {
        machine = GetComponent<TerraformMachine>();
        gate = GetComponent<IMachineGate>();
        block = new MaterialPropertyBlock();
        seed = (transform.position.x * 1.7f + transform.position.z * 3.1f) % 100f;
        Collect();
        Dress(Id());
    }

    string Id()
    {
        var placed = GetComponent<PlacedObject>();
        if (placed != null && !string.IsNullOrEmpty(placed.itemId)) return placed.itemId;
        if (machine != null && machine.tech != null && machine.tech.machineItem != null) return machine.tech.machineItem.id;
        return name.ToLowerInvariant();
    }

    // Finds the animated parts from how MachineBuilder names meshes, materials and pivots.
    void Collect()
    {
        // plants sway on the GPU (Custom/WindPlant); here only the creatures and drops
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Worm") crawlers.Add(new Crawler { t = t, rest = t.localPosition, dir = t.localRotation * Vector3.right, phase = t.position.x * 7.1f + t.position.z * 3.3f });
            else if (t.name == "Larva") wrigglers.Add(new Crawler { t = t, rest = t.localPosition, restRot = t.localRotation, restScale = t.localScale, phase = t.position.x * 11.3f + t.position.z * 5.1f });
            else if (t.name == "Drip") { drip = t; dripRest = t.localPosition; dripScale = t.localScale; }
            else if (t.name == "Nozzle") nozzles.Add(t);
        }
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            var mat = r.sharedMaterial;
            if (mat == null || r is ParticleSystemRenderer || !mat.IsKeywordEnabled("_EMISSION")) continue;
            string n = mat.name;
            if (n.Contains("Light") || n.Contains("Lamp") || n.Contains("Honey") || n.Contains("Gold"))
            {
                lamps.Add(r); lampColors.Add(mat.GetColor(EmissionId));
            }
        }
        spin = FindDeep(transform, "Spin");
        track = FindDeep(transform, "Track");
        if (track != null) trackRest = track.localRotation;
    }

    static Transform FindDeep(Transform t, string n)
    {
        if (t.name == n) return t;
        foreach (Transform c in t) { var f = FindDeep(c, n); if (f != null) return f; }
        return null;
    }

    Bounds WorldBounds()
    {
        bool any = false; var b = new Bounds(transform.position, Vector3.zero);
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // Effects and sounds per machine.
    void Dress(string id)
    {
        var b = WorldBounds();
        Vector3 top = new Vector3(b.center.x, b.max.y, b.center.z);
        float widthM = Mathf.Max(b.size.x, b.size.z) / Sfx.UnitsPerMeter;
        switch (id)
        {
            case "oxygen_generator":
                Stream("OxygenMist", top, new Color(0.82f, 0.93f, 1f, 0.35f), 5f, 3.2f, 0.7f, 0.5f, 1.8f, 18f, widthM * 0.12f);
                Hum(Sfx.Hum, 0.55f); break;
            case "heater":
                // glowing heat: a strong flickering orange light, rising shimmer, embers and a warm roar
                Stream("HeatShimmer", top, new Color(1f, 0.5f, 0.2f, 0.28f), 10f, 2f, 1.4f, 0.4f, 1.6f, 14f, widthM * 0.2f);
                Stream("Embers", top, new Color(1f, 0.55f, 0.15f, 1f), 14f, 1.8f, 1.8f, 0.05f, 0.02f, 25f, widthM * 0.2f, -0.03f, true);
                Stream("HeatHaze", new Vector3(b.center.x, b.min.y + 0.2f * Sfx.UnitsPerMeter, b.center.z), new Color(1f, 0.6f, 0.3f, 0.12f), 5f, 2.5f, 0.4f, widthM * 0.4f, widthM * 0.8f, 80f, widthM * 0.4f, -0.005f, true);
                Glow(b.center + Vector3.up * b.extents.y * 0.3f, new Color(1f, 0.45f, 0.15f), widthM * 3.5f, 5f);
                Hum(Sfx.Fire, 0.7f); break;
            case "gas_releaser":
                Stream("GasPlume", top, new Color(0.86f, 0.8f, 0.62f, 0.4f), 6f, 5f, 1.6f, 0.8f, 3.6f, 14f, widthM * 0.1f);
                Hum(Sfx.Steam, 0.55f); break;
            case "ice_melter":
                Stream("Steam", top, new Color(0.95f, 0.96f, 1f, 0.42f), 5f, 2.6f, 0.9f, 0.4f, 1.6f, 16f, widthM * 0.12f);
                Hum(Sfx.Steam, 0.35f); break;
            case "microbe_unit":
                // lots of green bubbles and a cloud of spores drifting away from the vents, with a green glow
                Stream("Bubbles", top, new Color(0.55f, 1f, 0.6f, 0.85f), 32f, 1.6f, 0.8f, 0.1f, 0.18f, 30f, widthM * 0.25f, -0.01f, true);
                Stream("Spores", top, new Color(0.5f, 0.95f, 0.55f, 0.3f), 7f, 5f, 0.7f, 0.6f, 2.6f, 60f, widthM * 0.2f, -0.002f);
                Stream("SporeSparkle", top, new Color(0.7f, 1f, 0.6f, 1f), 12f, 3f, 0.9f, 0.04f, 0.02f, 70f, widthM * 0.3f, -0.004f, true);
                Glow(top, new Color(0.35f, 1f, 0.45f), widthM * 1.5f, 2.1f);
                Hum(Sfx.Bubbles, 0.6f); break;
            case "planetary_drill":
                Stream("DrillDust", new Vector3(b.center.x, b.min.y + 0.1f * Sfx.UnitsPerMeter, b.center.z), new Color(0.75f, 0.5f, 0.35f, 0.45f),
                       10f, 1.8f, 1.6f, 0.4f, 1.4f, 75f, widthM * 0.35f);
                shake = transform.childCount > 0 ? transform.GetChild(0) : null;
                if (shake != null) shakeRest = shake.localPosition;
                Hum(Sfx.Drill, 0.6f); break;
            case "weather_station":
            case "satcom_station":
                Glow(top, new Color(1f, 0.15f, 0.1f), 3f, 1.6f); // blinking beacon
                Hum(Sfx.SoftHum, 0.25f); break;
            case "seed_spreader":
                if (spin != null) Stream("Seeds", spin.position, new Color(0.9f, 0.85f, 0.6f, 0.8f), 6f, 2.2f, 1.2f, 0.06f, 0.05f, 70f, 0.3f, -0.05f);
                Hum(Sfx.SoftHum, 0.35f); break;
            case "flower_field":
                foreach (var t in nozzles)
                {
                    Stream("Mist", t.position + Vector3.up * 0.04f * Sfx.UnitsPerMeter, new Color(0.85f, 0.93f, 1f, 0.35f), 10f, 1.1f, 1.3f, 0.06f, 0.3f, 28f, 0.01f, 0.25f);
                    pulsed.Add(effects[effects.Count - 1]);
                }
                Hum(Sfx.Steam, 0.12f); break;
            case "coal_generator":
                // dark smoke from the exhaust stack, a warm glow from the ember window and an engine hum (only while burning)
                var stack = FindDeep(transform, "GenExhaustCap");
                Stream("CoalSmoke", stack != null ? stack.position : top, new Color(0.22f, 0.2f, 0.19f, 0.5f), 7f, 4f, 1.2f, 0.3f, 2.4f, 16f, widthM * 0.04f);
                Glow(b.center + Vector3.up * b.extents.y * 0.1f, new Color(1f, 0.5f, 0.2f), widthM * 2f, 1.6f);
                Hum(Sfx.Drill, 0.25f); break;
            case "solar_panel":
                Hum(Sfx.SoftHum, 0.12f); break;
            case "bee_hive":
                Hum(Sfx.Buzz, 0.5f); break;
            case "larva_incubator":
            case "orbital_mirror":
            case "silkworm_farm":
                Hum(Sfx.SoftHum, 0.25f); break;
        }
    }

    void Stream(string n, Vector3 at, Color c, float rate, float life, float speed, float size0, float size1, float angle, float radius, float gravity = -0.01f, bool additive = false)
    {
        var ps = FxFactory.Make(n, transform, at, new FxFactory.Spec
        {
            color = c, rate = rate, lifetime = life, speed = speed, startSize = size0, endSize = size1,
            spreadAngle = angle, radius = radius, gravity = gravity, direction = Vector3.up, additive = additive,
        });
        if (ps != null) effects.Add(ps);
    }

    void Glow(Vector3 at, Color c, float rangeMeters, float intensity)
    {
        var go = new GameObject("Glow");
        go.transform.SetParent(transform, true);
        go.transform.position = at;
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point; glow.color = c; glow.shadows = LightShadows.None;
        glow.range = rangeMeters * Sfx.UnitsPerMeter; glow.intensity = 0f; glowBase = intensity;
    }

    void Hum(string id, float volume)
    {
        hum = Sfx.Loop(gameObject, id, 2f, 28f, out float baseVolume);
        humVolume = baseVolume * volume;
    }

    bool Working => (machine == null || machine.Working) && (gate == null || gate.Working);

    void Update()
    {
        var cam = Camera.main;
        bool near = cam != null && !InteriorEnvironment.Inside &&
                    (cam.transform.position - transform.position).sqrMagnitude < Sq(ActiveMeters * Sfx.UnitsPerMeter);
        bool working = Working;

        bool wantEffects = near && working;
        if (wantEffects != effectsOn)
        {
            effectsOn = wantEffects;
            foreach (var ps in effects) if (ps != null) { if (effectsOn) ps.Play(); else ps.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        }
        else if (effectsOn && Time.frameCount % 60 == 0)
            foreach (var ps in effects) if (ps != null && !ps.isPlaying) ps.Play();
        if (hum != null)
            hum.volume = Mathf.MoveTowards(hum.volume, near && working ? humVolume * GameSettings.SfxVolume : 0f, Time.deltaTime * 0.5f);
        if (!near) return;

        float t = Time.time + seed;
        // silkworms inch back and forth over the leaves, each segment rising in turn
        foreach (var c in crawlers)
        {
            if (c.t == null) continue;
            float k = Mathf.Sin(t * 0.25f + c.phase);
            c.t.localPosition = c.rest + c.dir * k * 0.06f;
            int i = 0;
            foreach (Transform seg in c.t)
            {
                var p = seg.localPosition;
                p.y = Mathf.Max(0f, Mathf.Sin(t * 4f - i * 0.9f + c.phase)) * 0.006f;
                seg.localPosition = p; i++;
            }
        }
        // larvae wriggle and breathe
        foreach (var c in wrigglers)
        {
            if (c.t == null) continue;
            c.t.localRotation = c.restRot * Quaternion.Euler(0f, Mathf.Sin(t * 2.3f + c.phase) * 18f, Mathf.Sin(t * 3.1f + c.phase) * 6f);
            c.t.localScale = Vector3.Scale(c.restScale, new Vector3(1f + 0.08f * Mathf.Sin(t * 2.7f + c.phase), 1f, 1f));
        }
        // a honey drop swells, slides down and falls, then starts again
        if (drip != null)
        {
            float cycle = Mathf.Repeat(t / 5f, 1f);
            float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(cycle / 0.6f));
            float fall = Mathf.Clamp01((cycle - 0.75f) / 0.25f);
            drip.localPosition = dripRest + Vector3.down * (grow * 0.03f + fall * fall * 0.35f) * (drip.parent != null ? 1f : 1f);
            drip.localScale = dripScale * (fall > 0.9f ? 0f : Mathf.Lerp(0.3f, 1f, grow));
        }
        // sprinklers spray for two seconds out of every seven
        if (pulsed.Count > 0)
        {
            bool spray = working && Mathf.Repeat(t, 7f) < 2.2f;
            foreach (var ps in pulsed) { var em = ps.emission; em.enabled = spray; }
        }
        // lamps breathe while working and stay dim while waiting
        float pulse = working ? 0.75f + 0.25f * Mathf.Sin(t * 2.4f) : 0.12f + 0.1f * Mathf.Max(0f, Mathf.Sin(t * 6f));
        for (int i = 0; i < lamps.Count; i++)
        {
            if (lamps[i] == null) continue;
            lamps[i].GetPropertyBlock(block);
            block.SetColor(EmissionId, lampColors[i] * pulse);
            lamps[i].SetPropertyBlock(block);
        }
        if (glow != null)
        {
            float k = glowBase < 2f ? (Mathf.Repeat(t, 1.6f) < 0.18f ? 1f : 0f) // beacon flash
                                    : 0.8f + 0.2f * Mathf.Sin(t * 3.1f) * Mathf.Sin(t * 1.7f); // heater flicker
            glow.intensity = Mathf.MoveTowards(glow.intensity, working ? glowBase * k : 0f, Time.deltaTime * 8f);
        }
        if (working && spin != null) spin.Rotate(0f, 90f * Time.deltaTime, 0f, Space.Self);
        if (track != null) track.localRotation = trackRest * Quaternion.Euler(0f, Mathf.Sin(t * 0.05f) * 35f, 0f);
        if (shake != null)
            shake.localPosition = shakeRest + (working ? new Vector3(Mathf.Sin(t * 53f), Mathf.Sin(t * 61f) * 0.5f, Mathf.Sin(t * 47f)) * 0.0025f : Vector3.zero);
    }

    static float Sq(float x) => x * x;
}
