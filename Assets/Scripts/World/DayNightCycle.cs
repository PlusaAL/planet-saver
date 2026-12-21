using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Day and night: the sun rises in the east, crosses the sky and sets; dawn and dusk are warm with a bluish sky
/// (as on Mars), nights are dark blue with stars and a faint moonlight (Phobos) so the player can still see.
/// Ambient light, reflections, the sky's exposure and the haze colour follow the sun; clouds and rain
/// (<see cref="WeatherSystem"/>) dim everything. Inside the shuttle only the clock runs.
/// One full day lasts <see cref="dayMinutes"/> real minutes (game time, so /speed hurries it). Saved in SaveData.
/// Added to the PlanetSystem's object at runtime.
/// </summary>
public class DayNightCycle : MonoBehaviour
{
    public static DayNightCycle Instance { get; private set; }

    [Tooltip("Bir tam gün (gece dahil) kaç gerçek dakika sürer.")]
    public float dayMinutes = 24f;
    [Range(0f, 1f)] public float startTime = 0.3f;

    /// <summary>0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset.</summary>
    public float TimeOfDay { get => time; set => time = Mathf.Repeat(value, 1f); }
    /// <summary>1 in full daylight, 0 at night.</summary>
    public float Daylight { get; private set; } = 1f;
    public int Hour => Mathf.FloorToInt(time * 24f);
    public int Minute => Mathf.FloorToInt(time * 1440f) % 60;

    float time;
    Light sun;
    float sunBase = 2f, yawBase = 330f;
    Material sky; Color skyTint; float skyExposure = 1f, skyThickness = 1.25f;
    SphericalHarmonicsL2 dayProbe;
    float dayReflection = 1f;
    float fogStartBase = 180f, fogEndBase = 388f, lastFogEnd = -1f;
    Mesh stars; Material starMat;
    static readonly int VisibilityId = Shader.PropertyToID("_Visibility");

    void Awake()
    {
        Instance = this;
        time = startTime;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (sky != null && original != null) RenderSettings.skybox = original;
        RenderSettings.ambientProbe = dayProbe;
        RenderSettings.reflectionIntensity = dayReflection;
    }

    Material original;

    void Start()
    {
        sun = RenderSettings.sun;
        if (sun == null)
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null) { sunBase = sun.intensity; yawBase = sun.transform.eulerAngles.y; }
        original = RenderSettings.skybox;
        if (original != null)
        {
            sky = new Material(original) { name = original.name + " (day-night)" }; // never change the asset
            RenderSettings.skybox = sky;
            if (sky.HasProperty("_SkyTint")) skyTint = sky.GetColor("_SkyTint");
            if (sky.HasProperty("_Exposure")) skyExposure = sky.GetFloat("_Exposure");
            if (sky.HasProperty("_AtmosphereThickness")) skyThickness = sky.GetFloat("_AtmosphereThickness");
        }
        dayProbe = RenderSettings.ambientProbe;
        dayReflection = RenderSettings.reflectionIntensity;
        BuildStars();
    }

    void Update()
    {
        time = Mathf.Repeat(time + Time.deltaTime / (dayMinutes * 60f), 1f);
        if (sun == null) return;

        float elev = Mathf.Sin((time - 0.25f) * Mathf.PI * 2f);           // -1 midnight … 1 noon
        float cloud = WeatherSystem.Instance != null ? WeatherSystem.Instance.Cloud : 0f;
        // a long golden hour: still half daylight when the sun touches the horizon
        float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.16f, 0.16f, elev));
        float twilight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(elev) / 0.35f); // 1 at the horizon
        Daylight = day;

        // sun by day, Phobos' faint blue light by night (same light, other side of the sky)
        float azimuth = yawBase + (time - 0.5f) * 170f;
        float sunUp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.04f, 0.18f, elev));
        if (elev > -0.06f)
        {
            sun.transform.rotation = Quaternion.Euler(Mathf.Max(elev, 0.02f) * 64f, azimuth, 0f);
            sun.intensity = sunBase * sunUp * (1f - 0.7f * cloud);
            var noon = new Color(1f, 0.95f, 0.88f);
            var low = new Color(1f, 0.6f, 0.4f);
            sun.color = Color.Lerp(low, noon, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.5f, elev)));
        }
        else
        {
            float night = Mathf.InverseLerp(-0.06f, -0.3f, elev);
            sun.transform.rotation = Quaternion.Euler(35f + 15f * night, azimuth + 180f, 0f);
            sun.intensity = 0.28f * Mathf.SmoothStep(0f, 1f, night) * (1f - 0.7f * cloud);
            sun.color = new Color(0.6f, 0.7f, 1f);
        }

        bool inside = InteriorEnvironment.Inside;
        if (!inside)
        {
            // ambient: the day's sky light, dimmed at night towards a dark blue
            float amb = Mathf.Lerp(0.22f, 1f, day) * (1f - 0.4f * cloud);
            var probe = dayProbe * amb;
            probe.AddAmbientLight(new Color(0.03f, 0.04f, 0.08f) * (1f - day));
            RenderSettings.ambientProbe = probe;
            RenderSettings.reflectionIntensity = dayReflection * Mathf.Lerp(0.15f, 1f, day);
        }
        else
        {
            RenderSettings.ambientProbe = dayProbe;
            RenderSettings.reflectionIntensity = dayReflection;
        }

        if (sky != null)
        {
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", skyExposure * Mathf.Lerp(0.08f, 1f, day) * (1f - 0.45f * cloud));
            if (sky.HasProperty("_SkyTint"))
            {
                // butterscotch by day, bluish around sunrise / sunset (as on Mars), deep blue at night, grey in rain
                var tint = Color.Lerp(skyTint, new Color(0.45f, 0.62f, 1f), twilight * 0.65f);
                tint = Color.Lerp(new Color(0.22f, 0.3f, 0.6f), tint, Mathf.Max(day, twilight * 0.6f));
                sky.SetColor("_SkyTint", Color.Lerp(tint, new Color(0.6f, 0.6f, 0.62f), cloud * 0.6f));
            }
            if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", skyThickness * (1f + 0.4f * twilight));
        }

        // haze: day colour, warmer at dusk, dark blue at night, grey in rain
        var haze = GameSettings.hazeColor;
        var dusk = new Color(0.78f, 0.52f, 0.45f);
        var nightHaze = new Color(0.07f, 0.075f, 0.11f);
        var fog = Color.Lerp(nightHaze, Color.Lerp(haze, dusk, twilight * 0.6f), day);
        fog = Color.Lerp(fog, new Color(0.45f, 0.45f, 0.47f) * Mathf.Lerp(0.3f, 1f, day), cloud * 0.55f);
        RenderSettings.fogColor = fog;

        // rain closes the view in: pull the haze nearer (GameSettings owns the clear-weather distances)
        if (!Mathf.Approximately(RenderSettings.fogEndDistance, lastFogEnd)) { fogStartBase = RenderSettings.fogStartDistance; fogEndBase = RenderSettings.fogEndDistance; }
        float rain = WeatherSystem.Instance != null ? WeatherSystem.Instance.Rain : 0f;
        RenderSettings.fogStartDistance = fogStartBase * (1f - 0.75f * rain);
        RenderSettings.fogEndDistance = lastFogEnd = fogEndBase * (1f - 0.45f * rain);

        DrawStars(Mathf.Pow(1f - day, 2f) * (1f - cloud), inside);
    }

    // ---- stars -------------------------------------------------------------------------------------------------

    void BuildStars()
    {
        var shader = Shader.Find("Custom/Stars");
        if (shader == null) return;
        starMat = new Material(shader);
        var rng = new System.Random(77);
        const int count = 1600;
        var v = new Vector3[count * 4]; var uv = new Vector2[count * 4]; var c = new Color[count * 4]; var t = new int[count * 6];
        for (int i = 0; i < count; i++)
        {
            Vector3 d;
            do d = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 1.1f - 0.1f, (float)rng.NextDouble() * 2f - 1f);
            while (d.sqrMagnitude > 1f || d.sqrMagnitude < 0.01f);
            d.Normalize();
            float size = 0.0016f + 0.004f * Mathf.Pow((float)rng.NextDouble(), 4f);
            var right = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized * size;
            var up = Vector3.Cross(right, d).normalized * size;
            float b = 0.35f + 0.65f * Mathf.Pow((float)rng.NextDouble(), 3f);
            float hue = (float)rng.NextDouble();
            var col = hue < 0.15f ? new Color(1f, 0.8f, 0.6f) : hue < 0.3f ? new Color(0.7f, 0.8f, 1f) : Color.white;
            col *= b; col.a = (float)rng.NextDouble();
            int k = i * 4;
            v[k] = d - right - up; v[k + 1] = d + right - up; v[k + 2] = d + right + up; v[k + 3] = d - right + up;
            uv[k] = new Vector2(0, 0); uv[k + 1] = new Vector2(1, 0); uv[k + 2] = new Vector2(1, 1); uv[k + 3] = new Vector2(0, 1);
            c[k] = c[k + 1] = c[k + 2] = c[k + 3] = col;
            int j = i * 6;
            t[j] = k; t[j + 1] = k + 1; t[j + 2] = k + 2; t[j + 3] = k; t[j + 4] = k + 2; t[j + 5] = k + 3;
        }
        stars = new Mesh { name = "Stars", vertices = v, uv = uv, colors = c, triangles = t };
        stars.bounds = new Bounds(Vector3.zero, Vector3.one * 2.5f);
    }

    void DrawStars(float visibility, bool inside)
    {
        if (stars == null || inside || visibility < 0.01f) return;
        var cam = Camera.main;
        if (cam == null) return;
        starMat.SetFloat(VisibilityId, visibility);
        float r = cam.farClipPlane * 0.96f; // behind everything on the map, in front of the far plane
        var rp = new RenderParams(starMat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, camera = cam };
        Graphics.RenderMesh(rp, stars, 0, Matrix4x4.TRS(cam.transform.position, Quaternion.Euler(0f, time * 360f * 0.3f, 0f), Vector3.one * r));
    }
}
