using UnityEngine;

/// <summary>
/// Admin chat commands:
///   /noclip  fly mode on/off (Q up, E down, Shift faster); turning it off mid-air drops you to the ground
///   /items   opens/closes the panel listing the objects on the map (click a row to highlight them)
///   /rev     fills every HUD bar (hunger, thirst, stamina, oxygen) and clears exhaustion
///   /oreres  removes the ores and places new ones at new spots
///   /chestpointres  removes the chests and places new ones at new spots
///   /chestres refills the items inside every chest
///   /techlevel N  sets the technology level used by the guide's unlock conditions
///   /unlockall    unlocks every guide entry (recipes, stations, technologies)
///   /god          creative mode on/off: everything unlocked, researched and built, planet values maxed,
///                 crafting / research free and instant, vitals never drain (see AdminMode)
///   /speed N      game speed ×N (0.1–50); /speed alone resets to 1 (Turkish alias /hız)
/// </summary>
[RequireComponent(typeof(ChatSystem))]
public class AdminCommands : MonoBehaviour
{
    public AstronautController player;
    public MapObjectsPanel itemsPanel;

    const float MinSpeed = 0.1f, MaxSpeed = 50f;

    void Awake()
    {
        var chat = GetComponent<ChatSystem>();
        if (player == null) player = FindAnyObjectByType<AstronautController>();
        if (itemsPanel == null) itemsPanel = FindAnyObjectByType<MapObjectsPanel>(FindObjectsInactive.Include);

        chat.Register("noclip", "cmd.noclip", true, _ =>
        {
            if (player == null) return;
            player.SetNoclip(!player.Noclip);
            chat.PostSystem(L10n.Get(player.Noclip ? "chat.noclip_on" : "chat.noclip_off"));
        });

        chat.Register("items", "cmd.items", true, _ =>
        {
            if (itemsPanel != null) itemsPanel.Toggle();
        });

        chat.Register("rev", "cmd.rev", true, _ =>
        {
            if (player == null) return;
            var vitals = player.GetComponent<PlayerVitals>();
            if (vitals != null) vitals.Revive();
            chat.PostSystem(L10n.Get("chat.rev"));
        });

        chat.Register("oreres", "cmd.oreres", true, _ =>
        {
            var spawner = FindAnyObjectByType<ResourceSpawner>();
            if (spawner == null) return;
            spawner.RespawnOres();
            chat.PostSystem(L10n.Get("chat.oreres"));
        });

        chat.Register("chestpointres", "cmd.chestpointres", true, _ =>
        {
            var spawner = FindAnyObjectByType<ResourceSpawner>();
            if (spawner == null) return;
            spawner.RespawnChests();
            chat.PostSystem(L10n.Get("chat.chestpointres"));
        });

        chat.Register("techlevel", "cmd.techlevel", true, args =>
        {
            var p = GuideProgress.Instance;
            if (p == null) return;
            if (args.Length > 0 && int.TryParse(args[0], out int lvl)) p.SetTechLevel(lvl);
            chat.PostSystem(string.Format(L10n.Get("chat.techlevel"), p.TechLevel));
        });

        chat.Register("unlockall", "cmd.unlockall", true, _ =>
        {
            if (GuideProgress.Instance == null) return;
            GuideProgress.Instance.UnlockAll();
            chat.PostSystem(L10n.Get("chat.unlockall"));
        });

        // /planet <stat> <value>: e.g. /planet plants 300 (stat names in English or Turkish)
        chat.Register("planet", "cmd.planet", true, args =>
        {
            var ps = PlanetSystem.Instance;
            if (ps == null) return;
            if (args.Length >= 2 && TryStat(args[0], out var stat) && float.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
                ps.Set(stat, v);
            var sb = new System.Text.StringBuilder();
            foreach (PlanetStat s in System.Enum.GetValues(typeof(PlanetStat)))
                sb.Append(s).Append('=').Append(ps.Get(s).ToString("0.#")).Append("  ");
            chat.PostSystem(sb.ToString());
        });

        chat.Register("god", "cmd.god", true, _ =>
        {
            AdminMode.SetCreative(!AdminMode.Creative);
            chat.PostSystem(AdminMode.Creative
                ? MachineText.Get("chat.god_on", "Yaratıcı mod açık: her şey açıldı ve maksimumda; üretim ve araştırma malzemesiz ve anında.")
                : MachineText.Get("chat.god_off", "Yaratıcı mod kapalı: üretim yine malzeme ve süre istiyor (açılanlar açık kalır)."));
        });

        System.Action<string[]> speed = args =>
        {
            if (NetSession.IsGuest) { chat.PostError(L10n.Get("mp.guest_no_speed")); return; }
            float v = 1f;
            if (args.Length > 0 && !float.TryParse(args[0].Replace(',', '.').TrimStart('x', 'X'), System.Globalization.NumberStyles.Float,
                                                   System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                chat.PostSystem(MachineText.Get("chat.speed_usage", "Kullanım: /speed 5 (0.1 ile 50 arası, /speed tek başına normale döndürür)"));
                return;
            }
            v = Mathf.Clamp(v, MinSpeed, MaxSpeed);
            Time.timeScale = v;
            Time.maximumDeltaTime = Mathf.Max(0.3333333f, 0.1f * v); // big speeds still advance time on slow frames
            chat.PostSystem(string.Format(MachineText.Get("chat.speed", "Oyun hızı: ×{0}"), v.ToString("0.##")));
        };
        chat.Register("speed", "cmd.speed", true, speed);
        chat.Register("hız", "cmd.speed", true, speed);
        chat.Register("hiz", "cmd.speed", true, speed);

        // /time 18 (hour, 0-24) or /time alone to show the time; /daylength 10 (minutes per full day)
        chat.Register("time", "cmd.time", true, args =>
        {
            var dn = DayNightCycle.Instance;
            if (dn == null) return;
            if (args.Length > 0 && float.TryParse(args[0].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float h))
                dn.TimeOfDay = Mathf.Repeat(h, 24f) / 24f;
            chat.PostSystem(string.Format(MachineText.Get("chat.time", "Saat {0:00}:{1:00} (bir gün {2} dakika)"), dn.Hour, dn.Minute, dn.dayMinutes.ToString("0.#")));
        });
        chat.Register("daylength", "cmd.daylength", true, args =>
        {
            var dn = DayNightCycle.Instance;
            if (dn == null) return;
            if (args.Length > 0 && float.TryParse(args[0].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float min))
                dn.dayMinutes = Mathf.Clamp(min, 1f, 240f);
            chat.PostSystem(string.Format(MachineText.Get("chat.time", "Saat {0:00}:{1:00} (bir gün {2} dakika)"), dn.Hour, dn.Minute, dn.dayMinutes.ToString("0.#")));
        });
        // /weather rain | clear | auto
        chat.Register("weather", "cmd.weather", true, args =>
        {
            var w = WeatherSystem.Instance;
            if (w == null) return;
            string a = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (a == "rain" || a == "yagmur" || a == "yağmur") w.mode = WeatherSystem.Mode.ForceRain;
            else if (a == "clear" || a == "acik" || a == "açık") w.mode = WeatherSystem.Mode.ForceClear;
            else if (a == "auto" || a == "oto") w.mode = WeatherSystem.Mode.Auto;
            chat.PostSystem(string.Format(MachineText.Get("chat.weather", "Hava: {0}  (yağmur %{1}, bulut %{2}, yağış olasılığı %{3})"),
                w.mode, Mathf.RoundToInt(w.Rain * 100f), Mathf.RoundToInt(w.Cloud * 100f), Mathf.RoundToInt(w.Wetness * 100f)));
        });

        System.Action<string[]> region = args =>
        {
            var rs = RegionSystem.Instance;
            if (rs == null || !rs.Ready) return;
            // /region all 100   ·   /region 3 50   ·   /region (lists them)
            if (args.Length >= 1)
            {
                int idx = -1;
                bool all = args[0] == "all" || args[0] == "hepsi" || args[0] == "tum" || args[0] == "tüm";
                if (all || int.TryParse(args[0], out idx))
                {
                    float pct = 100f;
                    if (args.Length >= 2) float.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pct);
                    rs.SetProgress(all ? -1 : idx - 1, pct / 100f);
                }
            }
            var sb = new System.Text.StringBuilder();
            foreach (var r in rs.Regions)
                sb.Append("\n  ").Append(r.index + 1).Append(". ").Append(r.Name).Append("  %").Append(Mathf.FloorToInt(r.progress * 100f))
                  .Append(r.machines > 0 ? "  (" + r.machines + " makine)" : "");
            chat.PostSystem(MachineText.Get("chat.region", "Bölgeler:") + sb);
        };
        chat.Register("region", "cmd.region", true, region);
        chat.Register("bolge", "cmd.region", true, region);
        chat.Register("bölge", "cmd.region", true, region);

        chat.Register("chestres", "cmd.chestres", true, _ =>
        {
            int n = 0;
            foreach (var c in new System.Collections.Generic.List<ChestContainer>(ChestContainer.All)) { c.Refill(); n++; }
            chat.PostSystem(string.Format(L10n.Get("chat.chestres"), n));
        });
    }

    static bool TryStat(string name, out PlanetStat stat)
    {
        switch (name.ToLowerInvariant())
        {
            case "oksijen": stat = PlanetStat.Oxygen; return true;
            case "isi": case "ısı": case "sicaklik": case "sıcaklık": stat = PlanetStat.Heat; return true;
            case "basinc": case "basınç": stat = PlanetStat.Pressure; return true;
            case "biyokutle": case "biyokütle": stat = PlanetStat.Biomass; return true;
            case "su": stat = PlanetStat.Water; return true;
            case "bitki": stat = PlanetStat.Plants; return true;
        }
        return System.Enum.TryParse(name, true, out stat) && stat != PlanetStat.TerraformIndex;
    }
}
