using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Creates the research tree (Assets/Resources/Research/Research_*.asset, one <see cref="ResearchNode"/> per node,
/// linked to the guide's recipes / stations / terraforming technologies) and puts <see cref="ResearchManager"/> on
/// the GuideProgress object and a "ResearchScreen" object with <see cref="ResearchUI"/> (sprites taken from the
/// guide) into the open game scene. Menu: Tools > Research > Create Research Tree. Safe to run again (nodes are
/// updated in place; renamed ones are deleted).
///
/// Tree (column = stage, row = branch; every link goes to the next column, so lines never pass under a node):
///   Construction:  Base building → Lab equipment → [Lab efficiency] → [Rapid prototyping]
///   Energy:        Electronics → Energy → Batteries → Chemistry
///   Survival:      Survival basics (start) → [Oxygen recycling] → [Water recovery] → [Nutrition] → [Exoskeleton] → [Advanced suit]
///   Mining:        [Efficient mining] → Mining → Automation → [Diamond bits] → [Automation II]
///   Terraforming:  Communications → Atmosphere → Hydrology → Greenhouse gases → Orbital engineering → [Planetary engineering]
///   Biology:       [Food preservation] → [Vacuum packing] … Biology → Botany → [Ecosystem]
/// [ ] = upgrade node (lasting bonus, <see cref="ResearchEffect"/>), drawn as a diamond.
/// Terraforming nodes need a placed satellite station to start.
/// </summary>
public static class ResearchBuilder
{
    const string Root = "Assets/Resources/Research";
    const string Guide = "Assets/Resources/Guide/";
    /// <summary>Multiplies every node's time below (2 = doubled on 2026-12-11 at the user's request).</summary>
    const float DurationScale = 2f;

    [MenuItem("Tools/Research/Create Research Tree")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/Resources", "Research");

        ItemDefinition I(string file) => AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/" + file + ".asset");
        GuideEntry R(string file) => AssetDatabase.LoadAssetAtPath<GuideEntry>(Guide + "Recipes/" + file + ".asset");
        GuideEntry S(string file) => AssetDatabase.LoadAssetAtPath<GuideEntry>(Guide + "Stations/" + file + ".asset");
        GuideEntry T(string file) => AssetDatabase.LoadAssetAtPath<GuideEntry>(Guide + "Terraforming/" + file + ".asset");
        Ingredient G(ItemDefinition item, int n) => new Ingredient { item = item, amount = n };

        var iron = I("Ore_Stone"); var ice = I("Ore_Ice"); var copper = I("Ore_Copper"); var silicon = I("Ore_Crystal");
        var coal = I("Ore_Coal"); var lithium = I("Ore_Geode"); var aluminium = I("Ore_Turquoise"); var sulfur = I("Ore_Gold");
        var nickel = I("Ore_Olivine"); var titanium = I("Ore_Meteorite");
        var food = I("Item_food"); var water = I("Item_water"); var circuit = I("Item_circuit_board");
        var grassSeed = I("Item_seed_grass"); var flowerSeed = I("Item_seed_flower");

        var keep = new HashSet<string>();
        ResearchNode N(string file, string id, string name, string desc, ResearchBranch branch, int tier, float seconds, bool uplink,
                       ResearchNode[] pre, Ingredient[] cost, params GuideEntry[] unlocks)
        {
            string path = Root + "/" + file + ".asset";
            keep.Add(path);
            var n = AssetDatabase.LoadAssetAtPath<ResearchNode>(path);
            if (n == null) { n = ScriptableObject.CreateInstance<ResearchNode>(); AssetDatabase.CreateAsset(n, path); }
            n.id = id; n.displayName = name; n.description = desc; n.branch = branch; n.tier = tier; n.seconds = seconds * DurationScale;
            n.needsUplink = uplink; n.startsResearched = pre == null; n.prerequisites = pre ?? new ResearchNode[0];
            n.cost = cost ?? new Ingredient[0];
            var list = new List<GuideEntry>();
            foreach (var u in unlocks) if (u != null) list.Add(u);
            n.unlocks = list.ToArray();
            n.effect = ResearchEffect.None; n.effectValue = 0f; n.icon = null;
            EditorUtility.SetDirty(n);
            return n;
        }
        // upgrade node: no new recipes, a lasting bonus instead
        ResearchNode U(string file, string id, string name, string desc, ResearchBranch branch, int tier, float seconds, bool uplink,
                       ResearchNode[] pre, Ingredient[] cost, ResearchEffect effect, float value, Sprite icon)
        {
            var n = N(file, id, name, desc, branch, tier, seconds, uplink, pre, cost);
            n.effect = effect; n.effectValue = value; n.icon = icon;
            return n;
        }
        Sprite Glyph(string n) => AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/Guide/Icon" + n + ".png");
        Sprite ItemIcon(ItemDefinition i) => i != null ? i.icon : null;
        ResearchNode[] After(params ResearchNode[] p) => p;

        var survival = N("Research_Survival", "survival_basics", "Temel Hayatta Kalma",
            "Mekikle gelen bilgi: su ve oksijen üretimi, basit aletler, depolama ve temel yapı parçaları.",
            ResearchBranch.Survival, 0, 1f, false, null, null,
            S("Station_BasicWorkbench"), R("Recipe_WaterPouch"), R("Recipe_OxygenTank"), R("Recipe_Flashlight"),
            R("Recipe_FloorPanel"), R("Recipe_WallPanel"), R("Recipe_StorageLocker"));

        // construction
        var building = N("Research_BaseBuilding", "base_building", "Üs İnşası",
            "Laboratuvar sınıfı duvar, zemin ve tavan panelleri ile çalışma tezgâhı.",
            ResearchBranch.Construction, 1, 45f, false, After(survival), new[] { G(iron, 3), G(aluminium, 1) },
            R("Recipe_LabWallPanel"), R("Recipe_LabFloorPanel"), R("Recipe_LabCeilingPanel"), R("Recipe_LabWorkbench"));
        var labEquipment = N("Research_LabEquipment", "lab_equipment", "Laboratuvar Donanımı",
            "Sunucu, dedektör, sterilizasyon kabini ve kriyojenik tank. Yerleştirilen her laboratuvar eşyası araştırmayı hızlandırır.",
            ResearchBranch.Construction, 2, 90f, false, After(building), new[] { G(aluminium, 2), G(silicon, 2) },
            R("Recipe_LabServer"), R("Recipe_LabDetector"), R("Recipe_LabSterilizer"), R("Recipe_LabCryoTank"));

        // electronics and energy
        var electronics = N("Research_Electronics", "electronics", "Elektronik",
            "Silikon ve bakırla devre kartı üretimi; hassas işler için Gelişmiş Üretim Masası.",
            ResearchBranch.Energy, 1, 60f, false, After(survival), new[] { G(copper, 3), G(silicon, 2) },
            S("Station_AdvancedWorkbench"), R("Recipe_CircuitBoard"));
        var energy = N("Research_Energy", "energy", "Enerji Sistemleri",
            "Kömür jeneratörü ve güneş paneliyle üsse elektrik.",
            ResearchBranch.Energy, 2, 90f, false, After(electronics), new[] { G(coal, 2), G(copper, 2), G(silicon, 1) },
            R("Recipe_CoalGenerator"), R("Recipe_SolarPanel"));
        var batteries = N("Research_Batteries", "batteries", "Enerji Depolama",
            "Lityum-nikel hücreler ve ileri parçalar için Teknoloji Laboratuvarı.",
            ResearchBranch.Energy, 3, 150f, false, After(energy), new[] { G(lithium, 2), G(nickel, 1), G(copper, 2) },
            S("Station_TechLab"), R("Recipe_BatteryPack"));
        var chemistry = N("Research_Chemistry", "chemistry", "Kimya",
            "Sülfürü işleyen Kimya Rafinerisi; sera gazlarının ön koşulu.",
            ResearchBranch.Energy, 4, 210f, false, After(batteries), new[] { G(sulfur, 3), G(ice, 2) },
            S("Station_ChemicalRefinery"));
        chemistry.icon = sulfur != null ? sulfur.icon : null; // a station alone has no picture

        // mining
        var efficientMining = U("Research_EfficientMining", "efficient_mining", "Verimli Kazı",
            "Damarları okumayı öğrenirsin: her maden toplayışında +1 adet fazla çıkar.",
            ResearchBranch.Mining, 1, 45f, false, After(survival), new[] { G(iron, 4), G(copper, 1) },
            ResearchEffect.HarvestYield, 1f, ItemIcon(iron));
        var mining = N("Research_Mining", "mining", "Gelişmiş Madencilik",
            "Titanyum uçlu elektrikli matkap.",
            ResearchBranch.Mining, 2, 90f, false, After(electronics, efficientMining), new[] { G(iron, 3), G(titanium, 1) },
            R("Recipe_AdvancedDrill"));
        var automation = N("Research_Automation", "automation", "Otomatik Sondaj",
            "Kendi kendine maden çıkaran gezegen sondajı.",
            ResearchBranch.Mining, 3, 150f, false, After(mining, energy), new[] { G(titanium, 2), G(iron, 3), G(circuit, 1) },
            R("Recipe_PlanetaryDrill"));

        // terraforming
        var comms = N("Research_Communications", "communications", "Uydu İletişimi",
            "Uydu ve hava istasyonu. Dünyalaştırma araştırmaları için uydu bağlantısı gerekir.",
            ResearchBranch.Terraforming, 2, 90f, false, After(electronics), new[] { G(copper, 2), G(aluminium, 2), G(silicon, 1) },
            R("Recipe_SatcomStation"), R("Recipe_WeatherStation"));
        var atmosphere = N("Research_Atmosphere", "atmosphere", "Atmosfer İşleme",
            "İlk dünyalaştırma makineleri: oksijen jeneratörü ve ısıtıcı.",
            ResearchBranch.Terraforming, 3, 150f, true, After(comms), new[] { G(ice, 3), G(copper, 2), G(circuit, 1) },
            T("Tech_OxygenGenerator"), T("Tech_Heater"));
        var hydrology = N("Research_Hydrology", "hydrology", "Hidroloji",
            "Buzu eritip yüzeyde su biriktiren buz eritici.",
            ResearchBranch.Terraforming, 4, 210f, true, After(atmosphere), new[] { G(ice, 4), G(coal, 2) },
            T("Tech_IceMelter"));
        var greenhouse = N("Research_Greenhouse", "greenhouse_gases", "Sera Gazları",
            "Atmosferi kalınlaştıran gaz salıcı.",
            ResearchBranch.Terraforming, 5, 270f, true, After(chemistry, hydrology), new[] { G(sulfur, 3), G(coal, 2), G(circuit, 1) },
            T("Tech_GasReleaser"));
        var orbital = N("Research_Orbital", "orbital_engineering", "Yörünge Mühendisliği",
            "Güneş ışığını gezegene yansıtan dev ayna dizisi.",
            ResearchBranch.Terraforming, 6, 330f, true, After(greenhouse), new[] { G(aluminium, 6), G(titanium, 3), G(circuit, 3) },
            T("Tech_OrbitalMirror"));
        orbital.icon = ItemIcon(I("Item_solar_panel")); // the mirror has no model yet

        // biology
        var biology = N("Research_Biology", "biology", "Biyoloji",
            "Biyoloji Laboratuvarı, mikrop yetiştirme ünitesi ve ilk tohum saksısı.",
            ResearchBranch.Biology, 4, 210f, true, After(atmosphere), new[] { G(grassSeed, 1), G(food, 1), G(ice, 2) },
            S("Station_BiologyLab"), T("Tech_MicrobeUnit"), T("Tech_SeedPot"));
        var botany = N("Research_Botany", "botany", "Botanik",
            "Çimi geniş alana yayan tohum ekici ve çiçek tarlası.",
            ResearchBranch.Biology, 5, 270f, true, After(biology), new[] { G(flowerSeed, 1), G(water, 2) },
            T("Tech_SeedSpreader"), T("Tech_FlowerField"));
        botany.icon = flowerSeed != null ? flowerSeed.icon : null; // its techs have no machine models yet

        // ---- upgrades (lasting bonuses) ----
        var labEfficiency = U("Research_LabEfficiency", "lab_efficiency", "Laboratuvar Verimliliği",
            "Deney protokolleri ve otomatik kayıt: araştırmalar %20 daha hızlı ilerler.",
            ResearchBranch.Construction, 3, 120f, false, After(labEquipment), new[] { G(silicon, 3), G(circuit, 1) },
            ResearchEffect.ResearchSpeed, 0.2f, Glyph("Atom"));
        U("Research_RapidPrototyping", "rapid_prototyping", "Hızlı Prototipleme",
            "Sunucu destekli simülasyonlar: araştırmalar %30 daha hızlı ilerler.",
            ResearchBranch.Construction, 4, 180f, false, After(labEfficiency), new[] { G(circuit, 2), G(lithium, 1), G(aluminium, 2) },
            ResearchEffect.ResearchSpeed, 0.3f, Glyph("Gauge"));

        var oxygenRecycling = U("Research_OxygenRecycling", "oxygen_recycling", "Oksijen Geri Dönüşümü",
            "Kıyafet nefesteki oksijeni geri kazanır: dışarıda %25 daha az oksijen harcarsın.",
            ResearchBranch.Survival, 1, 45f, false, After(survival), new[] { G(ice, 2), G(aluminium, 1) },
            ResearchEffect.OxygenDrain, 0.25f, ItemIcon(I("Item_oxygen_tank")));
        var waterRecovery = U("Research_WaterRecovery", "water_recovery", "Su Geri Kazanımı",
            "Terden ve nemden su toplayan iç katman: susuzluk %20 daha yavaş artar.",
            ResearchBranch.Survival, 2, 90f, false, After(oxygenRecycling), new[] { G(ice, 3), G(copper, 1) },
            ResearchEffect.ThirstRate, 0.2f, ItemIcon(water));
        var nutrition = U("Research_Nutrition", "nutrition", "Beslenme Planı",
            "Kalori ihtiyacını düşüren düzenli öğün programı: açlık %20 daha yavaş artar.",
            ResearchBranch.Survival, 3, 120f, false, After(waterRecovery), new[] { G(food, 1), G(water, 1) },
            ResearchEffect.HungerRate, 0.2f, ItemIcon(food));
        var exoskeleton = U("Research_Exoskeleton", "exoskeleton", "Dış İskelet Servoları",
            "Bacaklara servo destek: koşmak ve zıplamak %30 daha az enerji harcar.",
            ResearchBranch.Survival, 4, 180f, false, After(nutrition), new[] { G(titanium, 1), G(copper, 2), G(I("Item_battery_pack"), 1) },
            ResearchEffect.StaminaCost, 0.3f, Glyph("Cells"));
        var advancedSuit = U("Research_AdvancedSuit", "advanced_suit", "Gelişmiş Uzay Giysisi",
            "Çift katmanlı, sızdırmaz giysi: dışarıda %25 daha az oksijen harcarsın (önceki geliştirmeyle toplanır).",
            ResearchBranch.Survival, 5, 240f, false, After(exoskeleton), new[] { G(titanium, 2), G(nickel, 2), G(aluminium, 2), G(I("Item_battery_pack"), 1) },
            ResearchEffect.OxygenDrain, 0.25f, Glyph("Cube"));

        var drillBits = U("Research_DrillBits", "drill_bits", "Elmas Uçlar",
            "Sondaj ve üretim makineleri %25 daha hızlı çalışır.",
            ResearchBranch.Mining, 4, 180f, false, After(automation), new[] { G(titanium, 2), G(silicon, 2) },
            ResearchEffect.MachineSpeed, 0.25f, ItemIcon(I("Item_advanced_drill")));
        U("Research_Automation2", "automation_2", "Otomasyon II",
            "Akıllı denetleyiciler: makineler %25 daha hızlı çalışır (öncekiyle toplanır).",
            ResearchBranch.Mining, 5, 240f, false, After(drillBits), new[] { G(circuit, 2), G(lithium, 2), G(copper, 2) },
            ResearchEffect.MachineSpeed, 0.25f, Glyph("Gear"));

        U("Research_PlanetaryEngineering", "planetary_engineering", "Gezegen Mühendisliği",
            "Makineler birbirini besleyen bir ağa bağlanır: dünyalaştırma makineleri %50 daha güçlü.",
            ResearchBranch.Terraforming, 7, 360f, true, After(orbital), new[] { G(titanium, 4), G(circuit, 4), G(I("Item_solar_panel"), 2) },
            ResearchEffect.TerraformPower, 0.5f, Glyph("Atom"));

        var foodPreservation = U("Research_FoodPreservation", "food_preservation", "Gıda Koruma",
            "Steril paketleme: yeni yiyecek, su ve tüpler %50 daha geç bozulur.",
            ResearchBranch.Biology, 1, 45f, false, After(survival), new[] { G(aluminium, 1), G(ice, 1) },
            ResearchEffect.ShelfLife, 0.5f, Glyph("Bubbles"));
        U("Research_VacuumPacking", "vacuum_packing", "Vakumlu Paketleme",
            "Vakumlu ve soğuk zincirli saklama: bozulma süresi %50 daha uzar (öncekiyle toplanır).",
            ResearchBranch.Biology, 2, 90f, false, After(foodPreservation, electronics), new[] { G(aluminium, 2), G(circuit, 1) },
            ResearchEffect.ShelfLife, 0.5f, Glyph("Flame"));
        var afforestation = N("Research_Afforestation", "afforestation", "Ağaçlandırma",
            "Mars toprağına uyarlanmış ağaç fidanları. Dikilen fidanlar ısı ve su yeterliyse büyür; olgun ağaçlar oksijen ve bitki üretir, çevresine çim yayar.",
            ResearchBranch.Biology, 6, 300f, true, After(botany), new[] { G(grassSeed, 3), G(water, 3), G(iron, 2) },
            T("Tech_TreeSapling"));
        afforestation.icon = ItemIcon(I("Item_tree_sapling"));
        var ecosystem = U("Research_Ecosystem", "ecosystem", "Ekosistem Mühendisliği",
            "Bitkiler ve mikroplar birlikte çalışır: dünyalaştırma makineleri %25 daha güçlü.",
            ResearchBranch.Biology, 7, 300f, true, After(afforestation), new[] { G(flowerSeed, 2), G(grassSeed, 2), G(water, 2) },
            ResearchEffect.TerraformPower, 0.25f, Glyph("Leaf"));

        // fauna: insects, from the larva incubator to silk; each colony works only while the planet meets its needs
        var larva = I("Item_insect_larva"); var honey = I("Item_honey"); var silk = I("Item_silk");
        var entomology = N("Research_Entomology", "entomology", "Entomoloji",
            "Mars koşullarına dayanıklı böcek türleri. Larva kuluçkası açılır: larvalar diğer böcek makinelerinin malzemesidir.",
            ResearchBranch.Fauna, 5, 240f, true, After(biology), new[] { G(food, 2), G(ice, 2), G(grassSeed, 1) },
            T("Tech_LarvaIncubator"));
        entomology.icon = ItemIcon(larva);
        var pollinationNode = N("Research_Pollination", "pollination", "Tozlaşma",
            "Çiçeklerden beslenen arı kolonileri. Arı kovanı bal üretir ve tozlaşmayla bitki makinelerini güçlendirir.",
            ResearchBranch.Fauna, 6, 270f, true, After(entomology, botany), new[] { G(larva, 2), G(flowerSeed, 2) },
            T("Tech_BeeHive"));
        pollinationNode.icon = ItemIcon(I("Item_bee_hive"));
        var metamorphosis = N("Research_Metamorphosis", "metamorphosis", "Metamorfoz",
            "Larvadan kelebeğe. Kelebek bahçesi çiçek yayar, oksijen ekler ve yeni larvalar verir; kelebekler çayırlara da uçar.",
            ResearchBranch.Fauna, 7, 300f, true, After(pollinationNode, afforestation), new[] { G(larva, 3), G(honey, 1), G(water, 2) },
            T("Tech_ButterflyGarden"));
        metamorphosis.icon = ItemIcon(I("Item_butterfly_garden"));
        var sericulture = N("Research_Sericulture", "sericulture", "İpekçilik",
            "Dut yaprağıyla beslenen ipek böcekleri. İpek böceği çiftliği biyokütleyi artırır ve ipek üretir.",
            ResearchBranch.Fauna, 8, 330f, true, After(metamorphosis, ecosystem), new[] { G(larva, 3), G(honey, 2), G(grassSeed, 2) },
            T("Tech_SilkwormFarm"));
        sericulture.icon = ItemIcon(silk);
        U("Research_Biodiversity", "biodiversity", "Biyoçeşitlilik",
            "Böcekler, bitkiler ve mikroplar kendi kendini sürdüren bir ağ kurar: dünyalaştırma makineleri %25 daha güçlü.",
            ResearchBranch.Fauna, 9, 360f, true, After(sericulture), new[] { G(silk, 3), G(honey, 2), G(larva, 2) },
            ResearchEffect.TerraformPower, 0.25f, ButterflyGlyph());
        U("Research_SilkSuit", "silk_suit", "İpek Astarlı Giysi",
            "Hafif ve esnek ipek astar: koşmak ve zıplamak %20 daha az enerji harcar (öncekiyle toplanır).",
            ResearchBranch.Survival, 6, 240f, false, After(advancedSuit), new[] { G(silk, 4), G(titanium, 1) },
            ResearchEffect.StaminaCost, 0.2f, ItemIcon(silk));

        foreach (var guid in AssetDatabase.FindAssets("t:ResearchNode", new[] { Root }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (!keep.Contains(p)) AssetDatabase.DeleteAsset(p);
        }
        AssetDatabase.SaveAssets();

        SetupScene();
        Debug.Log($"[ResearchBuilder] {keep.Count} research nodes in {Root}");
    }

    /// <summary>White butterfly glyph like the guide's other icons (Assets/UI/Guide/IconButterfly.png, made once).</summary>
    static Sprite ButterflyGlyph()
    {
        const string path = "Assets/UI/Guide/IconButterfly.png";
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite != null) return sprite;
        if (AssetImporter.GetAtPath(path) is TextureImporter old) // made earlier with the wrong sprite mode
        {
            old.spriteImportMode = SpriteImportMode.Single; old.SaveAndReimport();
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite != null) return sprite;
        }
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var px = new Color32[S * S];
        // four wing ellipses (big upper, small lower) and a thin body, with soft 1-px edges
        float Ellipse(float x, float y, float cx, float cy, float rx, float ry, float rot)
        {
            float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
            float dx = x - cx, dy = y - cy;
            float u = (dx * c + dy * s) / rx, v = (-dx * s + dy * c) / ry;
            float d = Mathf.Sqrt(u * u + v * v);
            return Mathf.Clamp01((1f - d) * Mathf.Min(rx, ry));
        }
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float a = 0f;
            for (int side = -1; side <= 1; side += 2)
            {
                a = Mathf.Max(a, Ellipse(x, y, 64 + side * 27, 78, 25, 19, side * 0.45f));
                a = Mathf.Max(a, Ellipse(x, y, 64 + side * 21, 42, 17, 14, -side * 0.5f));
            }
            a = Mathf.Max(a, Ellipse(x, y, 64, 62, 4.5f, 34, 0f));
            // antennae
            for (int side = -1; side <= 1; side += 2)
            {
                float t = Mathf.Clamp01((y - 94f) / 24f);
                float ax = 64 + side * (4 + 14 * t);
                if (y >= 94 && y <= 118) a = Mathf.Max(a, Mathf.Clamp01(2f - Mathf.Abs(x - ax)));
            }
            px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
        }
        tex.SetPixels32(px); tex.Apply();
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.alphaIsTransparency = true; imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static void SetupScene()
    {
        var progress = Object.FindAnyObjectByType<GuideProgress>();
        var guide = Object.FindAnyObjectByType<GuideUI>(FindObjectsInactive.Include);
        if (progress == null || guide == null) { Debug.LogWarning("[ResearchBuilder] Open SampleScene (with the guide) to add the research screen."); return; }
        if (progress.GetComponent<ResearchManager>() == null) Undo.AddComponent<ResearchManager>(progress.gameObject);

        var ui = Object.FindAnyObjectByType<ResearchUI>(FindObjectsInactive.Include);
        if (ui == null)
        {
            var go = new GameObject("ResearchScreen");
            Undo.RegisterCreatedObjectUndo(go, "Research screen");
            ui = go.AddComponent<ResearchUI>();
        }
        ui.panelSprite = guide.panelSprite; ui.frameSprite = guide.frameSprite;
        ui.diamondIcon = guide.diamondIcon; ui.lockIcon = guide.lockIcon;
        Sprite Icon(string n) => AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/Guide/Icon" + n + ".png");
        ui.stationIcon = Icon("Gear");
        ui.branchIcons = new[] { Icon("Bricks"), Icon("Cells"), Icon("Cube"), Icon("Wrench"), Icon("Bubbles"), Icon("Leaf"), ButterflyGlyph() };
        EditorUtility.SetDirty(ui);
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
    }
}
