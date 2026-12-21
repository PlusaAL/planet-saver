using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>
/// Quests and achievements, so there is always a next goal:
/// - a chain of story quests done one after another (mine, craft, research, place machines, oxygen, heat, plants,
///   a green region, insects, a grown tree, rain, all of Mars green); the current one is on the quest card
///   (<see cref="RegionQuestUI"/>), all of them in the journal (K, <see cref="QuestJournalUI"/>);
/// - achievements that unlock on their own when a counter reaches its goal (e.g. 10 machines placed).
/// Both give item rewards (into the inventory; what doesn't fit is dropped at the player's feet), an on-screen
/// card and the achievement sound. Progress comes from <see cref="GameStats"/> and from the world itself (placed
/// machines, green regions, grown trees), so older saves count what is already built.
/// Added to the PlanetSystem's object at runtime; saved as <see cref="SaveData.quests"/>.
/// </summary>
public class QuestSystem : MonoBehaviour
{
    public struct Reward { public string item; public int count; public Reward(string i, int c) { item = i; count = c; } }

    public class Quest
    {
        public string id, titleTr, titleEn, goalTr, goalEn;
        public int target;
        public Func<long> progress;
        public Reward[] rewards;
        public bool regionQuest;   // the card shows the region pips and the next target
        public string Title => Tr ? titleTr : titleEn;
        public string Goal => Tr ? goalTr : goalEn;
    }

    public class Achievement
    {
        public string id, titleTr, titleEn, descTr, descEn;
        public int target;
        public Func<long> progress;
        public Reward[] rewards;
        public string Title => Tr ? titleTr : titleEn;
        public string Description => Tr ? descTr : descEn;
    }

    public static QuestSystem Instance { get; private set; }
    public readonly List<Quest> Quests = new List<Quest>();
    public readonly List<Achievement> Achievements = new List<Achievement>();
    readonly HashSet<string> unlocked = new HashSet<string>();
    int index;
    float nextCheck;
    Vector3 lastPos; bool hasLastPos;
    Transform player;

    /// <summary>Raised when a quest or achievement is completed (and after loading).</summary>
    public event Action Changed;

    public int Index => index;
    public Quest Current => index < Quests.Count ? Quests[index] : null;
    public bool AllQuestsDone => index >= Quests.Count;
    public bool IsUnlocked(Achievement a) => unlocked.Contains(a.id);
    public int UnlockedCount => unlocked.Count;

    static bool Tr => LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code.StartsWith("tr");

    void Awake()
    {
        Instance = this;
        if (GetComponent<QuestJournalUI>() == null) gameObject.AddComponent<QuestJournalUI>(); // K: the journal
        if (GameSession.StartMode == GameStartMode.NewGame) GameStats.Clear(); // a loaded save brings its own counters
        Define();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // ---- what there is to do -------------------------------------------------------------------------------------

    static long Placed(params string[] ids)
    {
        long n = 0;
        foreach (var p in PlacedObject.All) if (p != null) foreach (var id in ids) if (p.itemId == id) { n++; break; }
        long ever = 0; foreach (var id in ids) ever += GameStats.Get("placed." + id);
        return Math.Max(n, ever);
    }

    static long PlantMachines()
    {
        long n = 0;
        foreach (var e in VegetationEmitter.All) if (e != null && e.GetComponentInParent<PlacedObject>() != null && e.GetComponent<TreeGrowth>() == null) n++;
        return n;
    }

    static long WorkingColonies() { long n = 0; foreach (var c in InsectColony.All) if (c != null && c.Working) n++; return n; }
    static long GrownTrees() { long n = 0; foreach (var t in FindObjectsByType<TreeGrowth>(FindObjectsInactive.Exclude)) if (t.Grown) n++; return Math.Max(n, GameStats.Get(GameStats.TreesGrown)); }
    static long GreenRegions() => RegionSystem.Instance != null && RegionSystem.Instance.Ready ? RegionSystem.Instance.DoneCount : 0;
    static long MachinesPlaced() { long n = 0; foreach (var p in PlacedObject.All) if (p != null && IsMachine(p.itemId)) n++; return Math.Max(n, GameStats.Get(GameStats.MachinesPlaced)); }
    static bool IsMachine(string id) { var it = ItemDatabase.Find(id); return it != null && it.category == ItemDefinition.Category.Machine; }

    void Q(string id, string tTr, string tEn, string gTr, string gEn, int target, Func<long> progress, params Reward[] rewards)
        => Quests.Add(new Quest { id = id, titleTr = tTr, titleEn = tEn, goalTr = gTr, goalEn = gEn, target = target, progress = progress, rewards = rewards });

    void A(string id, string tTr, string tEn, string dTr, string dEn, int target, Func<long> progress, params Reward[] rewards)
        => Achievements.Add(new Achievement { id = id, titleTr = tTr, titleEn = tEn, descTr = dTr, descEn = dEn, target = target, progress = progress, rewards = rewards });

    static Func<long> Stat(string id) => () => GameStats.Get(id);

    void Define()
    {
        // ---- story chain ----
        Q("q_mine", "İlk Kazı", "First Dig", "Kızıl topraktan 10 maden topla (taşlara yaklaşıp E)", "Mine 10 ores from the red ground (walk up to rocks, press E)",
          10, Stat(GameStats.OresHarvested), new Reward("food", 2), new Reward("water", 2));
        Q("q_craft", "İlk Üretim", "First Craft", "Teknoloji rehberinde (B) bir eşya üret", "Craft an item in the technology guide (B)",
          1, Stat(GameStats.ItemsCrafted), new Reward("stone", 4), new Reward("copper", 3));
        Q("q_research", "Bilim İnsanı", "Scientist", "Araştırma ağacında (R) bir araştırma tamamla", "Finish a research in the research tree (R)",
          1, Stat(GameStats.ResearchDone), new Reward("circuit_board", 1), new Reward("food", 2));
        Q("q_machine", "Üs Kurucusu", "Base Builder", "Bir makine üretip yerleştir (envanterde sağ tık > Yerleştir)", "Craft and place a machine (right-click it in the inventory > Place)",
          1, MachinesPlaced, new Reward("coal", 4), new Reward("water", 2));
        Q("q_oxygen", "Nefes Alanı", "Room to Breathe", "Bir oksijen jeneratörü yerleştir", "Place an oxygen generator",
          1, () => Placed("oxygen_generator"), new Reward("oxygen_tank", 2));
        Q("q_heat", "Isınan Gezegen", "Warming Up", "Bir ısıtıcı yerleştir", "Place a heater",
          1, () => Placed("heater"), new Reward("meteorite", 2), new Reward("food", 2));
        Q("q_plants", "İlk Filizler", "First Sprouts", "Bir bitki makinesi yerleştir (tohum saksısı, tohum ekici ya da çiçek tarlası)", "Place a plant machine (seed pot, seed spreader or flower field)",
          1, PlantMachines, new Reward("seed_grass", 2), new Reward("seed_flower", 1));
        Quests.Add(new Quest { id = "q_region", titleTr = "Yeşil Bölge", titleEn = "Green Region", goalTr = "Bir bölgeyi tamamen yeşillendir", goalEn = "Turn one region fully green",
            target = 1, progress = GreenRegions, regionQuest = true, rewards = new[] { new Reward("circuit_board", 3), new Reward("turquoise", 3) } });
        Q("q_insects", "Vızıltı", "Buzzing", "Bir arı kovanı ya da kelebek bahçesini oksijen alanında çalıştır", "Get a bee hive or butterfly garden working inside an oxygen area",
          1, WorkingColonies, new Reward("honey", 3));
        Q("q_tree", "Orman Bekçisi", "Forest Keeper", "Bir ağaç fidanını olgun bir ağaca büyüt", "Grow a tree sapling into a full tree",
          1, GrownTrees, new Reward("meteorite", 3), new Reward("seed_flower", 2));
        Q("q_rain", "İlk Yağmur", "First Rain", "Mars'a ilk yağmuru yağdır (su ve basıncı yükselt)", "Bring the first rain to Mars (raise water and pressure)",
          1, Stat(GameStats.RainSeen), new Reward("circuit_board", 2), new Reward("olivine", 3));
        Quests.Add(new Quest { id = "q_green_mars", titleTr = "Yaşanabilir Mars", titleEn = "Habitable Mars", goalTr = "Mars'ın 9 bölgesinin hepsini yeşillendir", goalEn = "Turn all 9 regions of Mars green",
            target = 9, progress = GreenRegions, regionQuest = true, rewards = new Reward[0] });

        // ---- achievements ----
        A("a_ore_25", "Kazmaya Başla", "Breaking Ground", "25 maden topla", "Mine 25 ores", 25, Stat(GameStats.OresHarvested), new Reward("food", 2));
        A("a_ore_250", "Usta Madenci", "Master Miner", "250 maden topla", "Mine 250 ores", 250, Stat(GameStats.OresHarvested), new Reward("meteorite", 3), new Reward("gold", 3));
        A("a_ore_1000", "Maden Kralı", "Ore King", "1000 maden topla", "Mine 1000 ores", 1000, Stat(GameStats.OresHarvested), new Reward("meteorite", 8), new Reward("circuit_board", 4));
        A("a_machine_10", "Mühendis", "Engineer", "10 makine yerleştir", "Place 10 machines", 10, MachinesPlaced, new Reward("circuit_board", 2), new Reward("meteorite", 2));
        A("a_machine_25", "Sanayici", "Industrialist", "25 makine yerleştir", "Place 25 machines", 25, MachinesPlaced, new Reward("circuit_board", 4), new Reward("turquoise", 5));
        A("a_craft_20", "Zanaatkâr", "Craftsman", "20 eşya üret", "Craft 20 items", 20, Stat(GameStats.ItemsCrafted), new Reward("copper", 5), new Reward("stone", 5));
        A("a_research_5", "Araştırmacı", "Researcher", "5 araştırma tamamla", "Finish 5 research projects", 5, Stat(GameStats.ResearchDone), new Reward("circuit_board", 2));
        A("a_research_20", "Profesör", "Professor", "20 araştırma tamamla", "Finish 20 research projects", 20, Stat(GameStats.ResearchDone), new Reward("circuit_board", 4), new Reward("crystal", 4));
        A("a_chest_10", "Hazine Avcısı", "Treasure Hunter", "10 sandık aç", "Open 10 chests", 10, Stat(GameStats.ChestsOpened), new Reward("oxygen_tank", 2), new Reward("food", 2));
        A("a_walk_2k", "Kâşif", "Explorer", "2 km yürü", "Walk 2 km", 2000, Stat(GameStats.MetresWalked), new Reward("water", 3));
        A("a_walk_10k", "Gezgin", "Wanderer", "10 km yürü", "Walk 10 km", 10000, Stat(GameStats.MetresWalked), new Reward("oxygen_tank", 3), new Reward("meteorite", 2));
        A("a_region_3", "Yeşil Parmak", "Green Thumb", "3 bölgeyi yeşillendir", "Turn 3 regions green", 3, GreenRegions, new Reward("seed_grass", 3), new Reward("circuit_board", 2));
        A("a_eat_15", "Doymak Bilmez", "Hearty Appetite", "15 yiyecek ya da içecek tüket", "Eat or drink 15 times", 15, Stat(GameStats.ItemsConsumed), new Reward("honey", 2));
        A("a_colonies_3", "Arıcı", "Beekeeper", "Aynı anda 3 böcek kolonisi çalıştır", "Keep 3 insect colonies working at once", 3, WorkingColonies, new Reward("honey", 4), new Reward("silk", 2));
        A("a_trees_3", "Ormancı", "Forester", "3 ağaç fidanını büyüt", "Grow 3 tree saplings", 3, GrownTrees, new Reward("meteorite", 3));
        A("a_energy", "Enerji Ustası", "Power Engineer", "Bir kömür jeneratörü ya da güneş paneli yerleştir", "Place a coal generator or solar panel", 1, () => Placed("coal_generator", "solar_panel"), new Reward("coal", 6));
        A("a_death", "Tekrar Dene", "Try Again", "İlk kez bayıl (olur böyle şeyler)", "Pass out for the first time (it happens)", 1, Stat(GameStats.Deaths), new Reward("food", 1), new Reward("water", 1));
    }

    // ---- checking ------------------------------------------------------------------------------------------------

    void Update()
    {
        TrackWalking();
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.5f;
        if (RegionSystem.Instance == null || !RegionSystem.Instance.Ready) return; // region quests read the regions

        bool changed = false;
        // story: one at a time (a quest already met when it becomes current completes right away, one per check)
        var q = Current;
        if (q != null && q.progress() >= q.target)
        {
            index++;
            Give(q.rewards);
            ScreenNotice.Show(Title(true, q.Title) + RewardLine(q.rewards), ScreenNotice.Kind.Success);
            Sfx.Play2D(Sfx.Achievement, 0.9f);
            if (AllQuestsDone)
                ScreenNotice.Show(Tr ? "Bütün görevler tamamlandı. Mars artık yaşanabilir bir gezegen!" : "Every quest is done. Mars is a habitable planet now!", ScreenNotice.Kind.Success);
            changed = true;
        }
        foreach (var a in Achievements)
        {
            if (unlocked.Contains(a.id) || a.progress() < a.target) continue;
            unlocked.Add(a.id);
            Give(a.rewards);
            ScreenNotice.Show(Title(false, a.Title) + RewardLine(a.rewards), ScreenNotice.Kind.Success);
            Sfx.Play2D(Sfx.Achievement, 0.9f);
            changed = true;
            break; // one card per check, so several at once don't pile up
        }
        if (changed) Changed?.Invoke();
    }

    static string Title(bool quest, string name) => quest
        ? (Tr ? "Görev tamamlandı: <b>" : "Quest complete: <b>") + name + "</b>"
        : (Tr ? "Başarım kazanıldı: <b>" : "Achievement unlocked: <b>") + name + "</b>";

    public static string RewardLine(Reward[] rewards)
    {
        if (rewards == null || rewards.Length == 0) return "";
        return (Tr ? "\nÖdül: " : "\nReward: ") + RewardText(rewards);
    }

    public static string RewardText(Reward[] rewards)
    {
        if (rewards == null || rewards.Length == 0) return Tr ? "yok" : "none";
        var sb = new System.Text.StringBuilder();
        foreach (var r in rewards)
        {
            var it = ItemDatabase.Find(r.item);
            if (it == null) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(r.count).Append("× ").Append(it.DisplayName);
        }
        return sb.ToString();
    }

    // Rewards go into the inventory; what doesn't fit lands at the player's feet.
    void Give(Reward[] rewards)
    {
        if (rewards == null) return;
        var interactor = FindAnyObjectByType<PlayerInteractor>();
        if (interactor == null) return;
        foreach (var r in rewards)
        {
            var it = ItemDatabase.Find(r.item);
            if (it == null) continue;
            int left = interactor.Inventory.TryAdd(it, r.count);
            if (left > 0) WorldItem.Spawn(ItemStack.New(it, left), interactor.transform, 0.3f);
        }
    }

    // metres walked (not flying, not teleporting)
    void TrackWalking()
    {
        if (player == null) { var m = FindAnyObjectByType<AstronautController>(); if (m == null) return; player = m.transform; }
        var mover = player.GetComponent<AstronautController>();
        var p = player.position;
        if (hasLastPos && mover != null && !mover.Noclip)
        {
            var d = p - lastPos; d.y = 0f;
            float metres = d.magnitude / Mathf.Max(0.001f, Sfx.UnitsPerMeter);
            if (metres > 0.05f && metres < 20f) { walkAccum += metres; }
            if (walkAccum >= 10f) { GameStats.Add(GameStats.MetresWalked, (long)walkAccum); walkAccum -= (long)walkAccum; }
        }
        lastPos = p; hasLastPos = true;
    }
    float walkAccum;

    // ---- save ----------------------------------------------------------------------------------------------------

    [Serializable]
    public class State
    {
        public int index;
        public List<string> unlocked = new List<string>();
        public List<string> statKeys = new List<string>();
        public List<long> statValues = new List<long>();
    }

    public State Export()
    {
        var s = new State { index = index, unlocked = new List<string>(unlocked) };
        GameStats.Export(s.statKeys, s.statValues);
        return s;
    }

    public void Import(State s)
    {
        if (s == null) s = new State(); // a save from before quests: start the chain (what is built already counts)
        index = Mathf.Clamp(s.index, 0, Quests.Count);
        unlocked.Clear();
        if (s.unlocked != null) foreach (var id in s.unlocked) unlocked.Add(id);
        GameStats.Import(s.statKeys, s.statValues);
        Changed?.Invoke();
    }
}
