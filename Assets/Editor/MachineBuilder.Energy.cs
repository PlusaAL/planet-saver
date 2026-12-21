using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Placeable energy machines (2026-12-19; before that the coal generator and the solar panel were only recipe parts
/// with box models). Both power the machines around them (<see cref="EnergySource"/>):
/// - coal generator: an engine block with a coal hopper, exhaust stack (smoke), fuel gauge and warning stripes; burns
///   coal put into its 5-slot storage (E opens it);
/// - solar panel: a pedestal with a tilting frame of 2×4 photovoltaic cells that follows the sun ("Track"); works by day.
/// Menu: Tools > World > Build Energy Machines (also run by Build Machines and Lab). Sizes are in metres.
/// </summary>
public static partial class MachineBuilder
{
    static Material SolarCell => Mat("PVCell", new Color(0.07f, 0.13f, 0.3f), 0.6f, 0.92f, new Color(0.01f, 0.02f, 0.05f));
    static Material CoalLump => Mat("CoalLump", new Color(0.06f, 0.06f, 0.065f), 0.15f, 0.4f);
    static Material WarningPaint => MetalPaint("Warning", new Color(0.95f, 0.72f, 0.12f), 0.35f, 0.5f);
    static Material EngineRed => MetalPaint("EngineRed", new Color(0.62f, 0.16f, 0.1f), 0.45f, 0.55f);
    static Material Ember => Mat("CoalEmber", new Color(1f, 0.45f, 0.15f), 0f, 0.6f, new Color(1.8f, 0.55f, 0.12f));

    [MenuItem("Tools/World/Build Energy Machines")]
    public static void BuildEnergyMachines()
    {
        var player = Object.FindAnyObjectByType<AstronautController>();
        if (player == null) { Debug.LogError("[Energy] Open SampleScene first."); return; }
        var cc = player.GetComponent<CharacterController>();
        float m = cc.height * player.transform.lossyScale.y / player.characterHeightMeters;
        BuildEnergy(m);
        AssetDatabase.SaveAssets();
        ItemDatabaseBuilder.Build();
        EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        Debug.Log("[Energy] Coal generator and solar panel built (placeable).");
    }

    static void BuildEnergy(float m)
    {
        var coal = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/Ore_Coal.asset");
        PrimitiveMachine("coal_generator", 1.25f * MachineScale, m, null, CoalGenerator, go =>
        {
            var inv = go.AddComponent<Inventory>(); inv.size = 5;
            var locker = go.AddComponent<StorageLocker>(); locker.nameKey = "item.coal_generator";
            var e = go.AddComponent<EnergySource>();
            e.kind = EnergySource.Kind.Coal; e.bonus = 0.3f; e.radiusMeters = 16f; e.burnSeconds = 240f; e.fuel = coal;
        });
        PrimitiveMachine("solar_panel", 1.5f * MachineScale, m, null, SolarPanel, go =>
        {
            var e = go.AddComponent<EnergySource>();
            e.kind = EnergySource.Kind.Solar; e.bonus = 0.2f; e.radiusMeters = 14f;
        });
        // the ingredients keep stacking like before (recipes need several solar panels)
        var solar = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Items/Item_solar_panel.asset");
        if (solar != null) { solar.maxStack = 5; EditorUtility.SetDirty(solar); }
    }

    static void CoalGenerator(Transform m)
    {
        // skid frame
        Box(m, "GenSkid", new Vector3(1.5f, 0.1f, 0.8f), 0.02f, new Vector3(0f, 0.05f, 0f), DarkMetal);
        for (int i = 0; i < 2; i++)
            Box(m, "GenSkidRail", new Vector3(1.6f, 0.06f, 0.08f), 0.02f, new Vector3(0f, 0.03f, i == 0 ? -0.36f : 0.36f), WarningPaint);
        // engine block with cooling fins and a red housing
        Box(m, "GenBody", new Vector3(0.95f, 0.62f, 0.66f), 0.07f, new Vector3(-0.18f, 0.43f, 0f), EngineRed);
        Box(m, "GenBodyTop", new Vector3(0.9f, 0.06f, 0.6f), 0.03f, new Vector3(-0.18f, 0.76f, 0f), DarkMetal);
        for (int i = 0; i < 7; i++)
            Box(m, "GenFin", new Vector3(0.02f, 0.44f, 0.7f), 0.008f, new Vector3(-0.58f + i * 0.08f, 0.43f, 0f), SteelTex);
        // round alternator on the side
        Part(m, "GenAlternator", () => ShapeFactory.Lathe("GenAlternator", new[] { new Vector2(0f, 0f), new Vector2(0.2f, 0f), new Vector2(0.22f, 0.04f), new Vector2(0.22f, 0.36f), new Vector2(0.2f, 0.4f), new Vector2(0f, 0.4f) }, 32, 1, 4),
             new Vector3(0.32f, 0.36f, 0f), SteelTex, new Vector3(0f, 0f, 90f));
        Part(m, "GenAlternatorRing", () => ShapeFactory.Ring("GenAlternatorRing", 0.22f, 0.02f, 32, 8), new Vector3(0.5f, 0.36f, 0f), DarkMetal, new Vector3(0f, 0f, 90f));
        // coal hopper on top, full of coal lumps
        Part(m, "GenHopper", () => ShapeFactory.Lathe("GenHopper", new[] { new Vector2(0.08f, 0f), new Vector2(0.12f, 0f), new Vector2(0.3f, 0.28f), new Vector2(0.27f, 0.3f), new Vector2(0.08f, 0.04f) }, 4, 1, 2, 3),
             new Vector3(-0.3f, 0.79f, 0f), DarkMetal, new Vector3(0f, 45f, 0f));
        var rng = new System.Random(5);
        for (int i = 0; i < 10; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = (float)rng.NextDouble() * 0.17f;
            Part(m, "CoalLump" + (i % 3), () => ShapeFactory.Ellipsoid("CoalLump" + (i % 3), new Vector3(0.05f, 0.035f, 0.045f), 10, 7, 0.35f, 30 + i % 3),
                 new Vector3(-0.3f + Mathf.Cos(a) * r, 1.04f + (float)rng.NextDouble() * 0.03f, Mathf.Sin(a) * r), CoalLump, new Vector3(0f, i * 53f, 0f), 1f, null, false);
        }
        // exhaust stack with a rain cap (MachineFx puts smoke at the top)
        Part(m, "GenExhaust", () => ShapeFactory.Pipe("GenExhaust", new[] { new Vector3(0.05f, 0.78f, -0.2f), new Vector3(0.05f, 1.15f, -0.2f), new Vector3(0.05f, 1.55f, -0.24f) }, 0.055f, 14), Vector3.zero, SteelTex);
        Part(m, "GenExhaustCap", () => ShapeFactory.Lathe("GenExhaustCap", new[] { new Vector2(0f, 0.05f), new Vector2(0.12f, 0f), new Vector2(0.11f, 0.03f), new Vector2(0f, 0.08f) }, 20), new Vector3(0.05f, 1.6f, -0.24f), DarkMetal);
        // control panel: fuel gauge screen, ember window and a status light
        Box(m, "GenPanel", new Vector3(0.36f, 0.3f, 0.06f), 0.02f, new Vector3(-0.18f, 0.46f, 0.36f), MetalPaint("GenPanel", new Color(0.85f, 0.86f, 0.84f), 0.35f, 0.5f));
        Box(m, "GenScreen", new Vector3(0.18f, 0.1f, 0.01f), 0.005f, new Vector3(-0.24f, 0.5f, 0.395f), Screen);
        Box(m, "GenEmberWindow", new Vector3(0.1f, 0.08f, 0.01f), 0.006f, new Vector3(-0.07f, 0.5f, 0.395f), Ember);
        Box(m, "GenLed", new Vector3(0.03f, 0.03f, 0.01f), 0.008f, new Vector3(-0.18f, 0.38f, 0.395f), GreenLight);
        // cable reel
        Part(m, "GenCable", () => ShapeFactory.Ring("GenCable", 0.13f, 0.03f, 28, 8), new Vector3(0.58f, 0.16f, 0.25f), Rubber, new Vector3(0f, 0f, 0f));
    }

    static void SolarPanel(Transform m)
    {
        // pedestal, column and an inverter box with a green light
        Part(m, "SolarBase", () => ShapeFactory.Lathe("SolarBase", new[] { new Vector2(0f, 0f), new Vector2(0.42f, 0f), new Vector2(0.42f, 0.08f), new Vector2(0.3f, 0.12f), new Vector2(0.16f, 0.16f), new Vector2(0f, 0.16f) }, 32, 1, 2),
             Vector3.zero, DarkMetal);
        Part(m, "SolarColumn", () => ShapeFactory.Lathe("SolarColumn", new[] { new Vector2(0.08f, 0f), new Vector2(0.065f, 0.1f), new Vector2(0.06f, 1.05f), new Vector2(0.09f, 1.1f), new Vector2(0f, 1.12f) }, 20, 2),
             new Vector3(0f, 0.16f, 0f), SteelTex);
        Box(m, "SolarInverter", new Vector3(0.26f, 0.32f, 0.12f), 0.02f, new Vector3(0f, 0.5f, 0.12f), MetalPaint("Inverter", new Color(0.88f, 0.89f, 0.87f), 0.35f, 0.5f));
        Box(m, "SolarInverterLed", new Vector3(0.03f, 0.03f, 0.01f), 0.008f, new Vector3(0.07f, 0.6f, 0.185f), GreenLight);
        Box(m, "SolarInverterScreen", new Vector3(0.12f, 0.06f, 0.01f), 0.004f, new Vector3(-0.04f, 0.6f, 0.185f), Screen);
        // the array turns slowly ("Track") and tilts towards the sky
        var track = Pivot(m, "Track", new Vector3(0f, 1.28f, 0f));
        Box(track, "SolarYoke", new Vector3(0.12f, 0.12f, 0.3f), 0.02f, Vector3.zero, DarkMetal);
        var tilt = Pivot(track, "Tilt", new Vector3(0f, 0.05f, 0f));
        tilt.localRotation = Quaternion.Euler(-32f, 0f, 0f);
        const int cols = 4, rows = 2;
        const float cw = 0.42f, ch = 0.56f, gap = 0.025f;
        float w = cols * cw + (cols - 1) * gap, h = rows * ch + (rows - 1) * gap;
        Box(tilt, "SolarFrame", new Vector3(w + 0.06f, 0.035f, h + 0.06f), 0.012f, new Vector3(0f, 0f, 0f), SteelTex);
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                Box(tilt, "SolarCell", new Vector3(cw, 0.02f, ch), 0.006f,
                    new Vector3(-w * 0.5f + cw * 0.5f + c * (cw + gap), 0.022f, -h * 0.5f + ch * 0.5f + r * (ch + gap)), SolarCell);
        // thin bus bars across the cells
        for (int r = 0; r < rows; r++)
            for (int k = 0; k < 3; k++)
                Box(tilt, "SolarBusBar", new Vector3(w, 0.004f, 0.008f), 0.002f, new Vector3(0f, 0.034f, -h * 0.5f + r * (ch + gap) + ch * (k + 1) / 4f), SteelTex);
        Box(tilt, "SolarBackBrace", new Vector3(0.06f, 0.05f, h), 0.015f, new Vector3(0f, -0.04f, 0f), DarkMetal);
    }
}
