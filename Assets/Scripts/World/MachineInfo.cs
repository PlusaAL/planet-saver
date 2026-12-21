using UnityEngine;

/// <summary>
/// E on a placed machine that has no storage: shows what it does in the chat.
/// - Machine: the terraforming machine's effect and the planet value (<see cref="TerraformMachine"/>);
/// - Weather: the weather station reads out every planet value and how fast it grows;
/// - Uplink: the satellite station. While at least one stands, terraforming technologies can be researched in the guide.
/// </summary>
public class MachineInfo : MonoBehaviour, IInteractable
{
    public enum Kind { Machine, Weather, Uplink }

    public Kind kind = Kind.Machine;
    [Tooltip("Etkileşim yazısında görünen ad (UI tablosundaki anahtar).")]
    public string nameKey;

    static int uplinks;
    /// <summary>True while a satellite station stands somewhere (needed for research).</summary>
    public static bool UplinkOnline => uplinks > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => uplinks = 0;

    void OnEnable() { if (kind == Kind.Uplink) uplinks++; MachineFx.Ensure(gameObject); } // beacon light and hum
    void OnDisable() { if (kind == Kind.Uplink) uplinks = Mathf.Max(0, uplinks - 1); }

    public bool CanInteract => true;
    public string VerbKey => "interact.inspect";
    public int Priority => 1;
    public string DisplayName => MachineText.Get(nameKey, name);

    public void Interact(PlayerInteractor player)
    {
        switch (kind)
        {
            case Kind.Machine:
                var m = GetComponent<TerraformMachine>();
                var colony = GetComponent<InsectColony>();
                MachineText.Say(colony != null ? colony.StatusText() : m != null ? m.StatusText() : DisplayName,
                                m == null || m.Working ? ScreenNotice.Kind.Info : ScreenNotice.Kind.Warning);
                break;
            case Kind.Weather:
                // the full planet readout lives in the shuttle's terraforming control centre
                MachineText.Say(LocalWeather());
                break;
            case Kind.Uplink:
                MachineText.Say(MachineText.Get("machine.uplink", "Uydu bağlantısı aktif: rehberde (B) dünyalaştırma teknolojilerini araştırabilirsin."));
                break;
        }
    }

    static string LocalWeather()
    {
        var w = WeatherSystem.Instance; var dn = DayNightCycle.Instance;
        string sky = w == null ? "" : w.Rain > 0.05f ? MachineText.Get("weather.rain", "yağmurlu") : w.Cloud > 0.4f ? MachineText.Get("weather.cloudy", "bulutlu") : MachineText.Get("weather.clear", "açık");
        return string.Format(MachineText.Get("machine.weather_local", "Hava {0}, saat {1:00}:{2:00}, yağış olasılığı %{3}. Gezegenin tüm değerleri mekikteki Dünyalaştırma Kontrol Merkezi'nde."),
            sky, dn != null ? dn.Hour : 12, dn != null ? dn.Minute : 0, w != null ? Mathf.RoundToInt(w.Wetness * 100f) : 0);
    }
}
