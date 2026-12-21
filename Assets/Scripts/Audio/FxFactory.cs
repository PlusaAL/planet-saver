using UnityEngine;

/// <summary>
/// Small particle effects built in code (steam, gas, bubbles, dust, sprinkler mist, sparks) with the soft round
/// particle material <c>Resources/FX/SoftParticle</c> (made by Tools &gt; Audio &gt; Build Sounds and Effects).
/// Sizes and speeds are in metres.
/// </summary>
public static class FxFactory
{
    static Material soft, glow;
    static bool loaded, glowLoaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { soft = null; loaded = false; glow = null; glowLoaded = false; }

    /// <summary>Additive version for things that shine (embers, spores, sparks).</summary>
    public static Material Glow
    {
        get
        {
            if (!glowLoaded) { glowLoaded = true; glow = Resources.Load<Material>("FX/SoftParticleAdd"); }
            return glow != null ? glow : Soft;
        }
    }

    public static Material Soft
    {
        get
        {
            if (!loaded) { loaded = true; soft = Resources.Load<Material>("FX/SoftParticle"); }
            return soft;
        }
    }

    public struct Spec
    {
        public Color color;
        public float rate, lifetime, speed, startSize, endSize, spreadAngle, radius, gravity;
        public Vector3 direction;
        public bool burst;   // one burst of `rate` particles instead of a stream
        public bool additive; // glowing (embers, sparks) instead of soft smoke
    }

    /// <summary>A particle emitter under <paramref name="parent"/> at a world position (stream, or a one-time burst).</summary>
    public static ParticleSystem Make(string name, Transform parent, Vector3 worldPos, Spec s)
    {
        if (Soft == null) return null;
        float m = Sfx.UnitsPerMeter;
        var go = new GameObject(name);
        go.transform.SetParent(parent, true);
        go.transform.position = worldPos;
        go.transform.rotation = Quaternion.LookRotation(s.direction.sqrMagnitude > 0f ? s.direction : Vector3.up);
        go.transform.localScale = Vector3.one; // sizes below are world units, not scaled by the machine
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = !s.burst; main.playOnAwake = false;
        main.duration = s.burst ? 0.2f : 2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(s.lifetime * 0.7f, s.lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(s.speed * 0.6f * m, s.speed * m);
        main.startSize = new ParticleSystem.MinMaxCurve(s.startSize * 0.7f * m, s.startSize * m);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = s.color;
        main.gravityModifier = s.gravity * m;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate; // started off-screen it would stay paused
        main.maxParticles = s.burst ? Mathf.CeilToInt(s.rate) : Mathf.CeilToInt(s.rate * s.lifetime * 1.3f) + 4;

        var em = ps.emission;
        if (s.burst) { em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)s.rate) }); }
        else em.rateOverTime = s.rate;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = s.spreadAngle;
        shape.radius = Mathf.Max(0.001f, s.radius * m);

        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var size = ps.sizeOverLifetime; size.enabled = true;
        float ratio = s.startSize > 0f ? s.endSize / s.startSize : 1f;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, ratio));

        var rot = ps.rotationOverLifetime; rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = s.additive ? Glow : Soft;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = 10f;
        if (s.burst) ps.Play();
        return ps;
    }

    /// <summary>A puff of dust on the ground (placing furniture, breaking a rock).</summary>
    public static void DustBurst(Vector3 pos, float radiusMeters, int count = 14)
    {
        var ps = Make("Dust", null, pos, new Spec
        {
            color = new Color(0.78f, 0.55f, 0.38f, 0.55f), rate = count, lifetime = 1.3f, speed = 1.4f,
            startSize = 0.35f * Mathf.Max(0.5f, radiusMeters), endSize = 1.1f * Mathf.Max(0.5f, radiusMeters),
            spreadAngle = 80f, radius = radiusMeters * 0.5f, gravity = -0.02f, direction = Vector3.up, burst = true
        });
        if (ps != null) Object.Destroy(ps.gameObject, 2.5f);
    }
}
