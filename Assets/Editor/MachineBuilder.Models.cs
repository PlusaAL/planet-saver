using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The hand-built machine models (v3, 2026-12-14): smooth lathe / rounded-box / pipe meshes from
/// <see cref="ShapeFactory"/>, tiling textures with normal maps from <see cref="MachineTextures"/> (wood, painted
/// wood, soil, terracotta, metal, stone, mulch) and plants from <see cref="PlantMeshFactory"/> on the
/// <c>Custom/WindPlant</c> shader (they sway in the wind on the GPU). Parts that <see cref="MachineFx"/> animates are
/// named: "Spin" (rotor), "Track" (mirror dish), "Nozzle" (mist), "Worm" / "Larva" (crawl and wriggle),
/// "Drip" (falling drops). Sizes are in metres; PrimitiveMachine scales the whole model to its height.
/// </summary>
public static partial class MachineBuilder
{
    // ---- materials ---------------------------------------------------------------------------------------------

    static Material TexMat(string name, string texture, Color color, float tiling, float metallic, float smooth, float bump = 1f)
    {
        var mat = Mat(name, color, metallic, smooth);
        mat.SetTexture("_BaseMap", MachineTextures.Albedo(texture));
        mat.SetTextureScale("_BaseMap", Vector2.one * tiling);
        mat.SetTexture("_BumpMap", MachineTextures.Normal(texture));
        mat.SetFloat("_BumpScale", bump);
        mat.EnableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Terracotta => TexMat("TerracottaTex", "Terracotta", Color.white, 1.2f, 0f, 0.3f, 0.5f);
    static Material TerracottaDark => TexMat("TerracottaDark", "Terracotta", new Color(0.72f, 0.62f, 0.58f), 1.2f, 0f, 0.25f, 0.5f);
    static Material SoilTex => TexMat("SoilTex", "Soil", Color.white, 2.5f, 0f, 0.08f, 1.3f);
    static Material Mulch => TexMat("MulchTex", "Mulch", Color.white, 3f, 0f, 0.1f, 1.2f);
    static Material Wood => TexMat("WoodTex", "Wood", Color.white, 1.6f, 0f, 0.25f);
    static Material WoodDark => TexMat("WoodDarkTex", "Wood", new Color(0.55f, 0.46f, 0.42f), 1.6f, 0f, 0.2f);
    static Material Paint(string name, Color c) => TexMat("Paint" + name, "PaintedWood", c, 1.6f, 0f, 0.35f, 0.6f);
    static Material MetalPaint(string name, Color c, float metallic = 0.45f, float smooth = 0.55f) => TexMat("Metal" + name, "Metal", c, 2f, metallic, smooth, 0.5f);
    static Material SteelTex => MetalPaint("Steel", new Color(0.66f, 0.68f, 0.7f), 0.85f, 0.6f);
    static Material DarkMetal => MetalPaint("Dark", new Color(0.18f, 0.19f, 0.21f), 0.7f, 0.45f);
    static Material Stone => TexMat("StoneTex", "Stone", Color.white, 3f, 0f, 0.2f, 1.2f);
    static Material Rubber => Mat("Rubber", new Color(0.07f, 0.07f, 0.08f), 0f, 0.35f);
    static Material GreenLight => Mat("GreenLight", new Color(0.3f, 0.9f, 0.4f), 0f, 0.6f, new Color(0.2f, 1.2f, 0.4f));
    static Material BlueLight => Mat("BlueLight", new Color(0.4f, 0.8f, 1f), 0f, 0.7f, new Color(0.4f, 1.1f, 1.6f));
    static Material Screen => Mat("ScreenLight", new Color(0.1f, 0.3f, 0.3f), 0f, 0.9f, new Color(0.15f, 0.8f, 0.75f));
    static Material HeatLamp => Mat("HeatLamp", new Color(1f, 0.55f, 0.2f), 0f, 0.6f, new Color(1.6f, 0.6f, 0.15f));
    static Material Honey => Mat("Honey", new Color(1f, 0.7f, 0.12f), 0f, 0.92f, new Color(0.45f, 0.26f, 0.02f));
    static Material Silk => Mat("Silk", new Color(0.97f, 0.95f, 0.9f), 0f, 0.55f);
    static Material Cream => Mat("Larva", new Color(0.96f, 0.9f, 0.76f), 0f, 0.55f);
    static Material Mirror => Mat("Mirror", new Color(0.9f, 0.92f, 0.95f), 1f, 0.97f);
    static Material Gold => Mat("Gold", new Color(1f, 0.75f, 0.3f), 1f, 0.75f, new Color(0.5f, 0.32f, 0.08f));

    static Material Glass
    {
        get
        {
            var mat = Mat("GlassClear", new Color(0.75f, 0.9f, 0.95f, 0.22f), 0f, 0.96f);
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }

    // Plant materials use the wind shader; parts of one plant (stem, petals, centre / bark, leaves) share the same
    // bend height and strength so they move together.
    static Material PlantMat(string name, Color color, float smooth, float bendHeight, float strength, float translucency = 0.3f)
    {
        var mat = Mat(name, color, 0f, smooth);
        var shader = Shader.Find("Custom/WindPlant");
        if (shader != null) mat.shader = shader;
        mat.SetColor("_BaseColor", color); mat.SetFloat("_Smoothness", smooth);
        mat.SetFloat("_BendHeight", bendHeight); mat.SetFloat("_WindStrength", strength); mat.SetFloat("_Translucency", translucency);
        mat.SetFloat("_BackfaceNormal", 1f); mat.SetFloat("_Cull", 0f);
        mat.enableInstancing = true; mat.doubleSidedGI = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material LeafMat => PlantMat("PlantLeaf", new Color(0.3f, 0.58f, 0.22f), 0.3f, 0.3f, 0.12f);
    static Material BushLeafMat => PlantMat("PlantBushLeaf", new Color(0.27f, 0.52f, 0.2f), 0.3f, 0.9f, 0.07f);
    static Material MulberryMat => PlantMat("PlantMulberry", new Color(0.26f, 0.55f, 0.18f), 0.35f, 0.25f, 0.03f);
    static Material VineMat => PlantMat("PlantVine", new Color(0.3f, 0.55f, 0.22f), 0.3f, 1.6f, 0.025f);
    static Material TreeLeafMat => PlantMat("TreeLeafCards", new Color(0.3f, 0.56f, 0.24f), 0.25f, 5f, 0.05f, 0.35f);
    static Material BarkMat => PlantMat("Bark", new Color(0.45f, 0.32f, 0.22f), 0.1f, 5f, 0.05f, 0f);
    static Material GrassMat => PlantMat("PlantGrass", new Color(0.48f, 0.74f, 0.28f), 0.15f, 0.3f, 0.15f, 0.35f);
    static Material StemMat => PlantMat("PlantStem", new Color(0.32f, 0.58f, 0.22f), 0.2f, 0.45f, 0.13f);
    static Material CentreMat => PlantMat("FlowerCentre", new Color(0.98f, 0.72f, 0.16f), 0.3f, 0.45f, 0.13f, 0.1f);
    static Material[] Blooms => new[]
    {
        PlantMat("PetalPurple", new Color(0.7f, 0.42f, 0.96f), 0.4f, 0.45f, 0.13f, 0.45f),
        PlantMat("PetalYellow", new Color(1f, 0.84f, 0.3f), 0.4f, 0.45f, 0.13f, 0.45f),
        PlantMat("PetalPink", new Color(1f, 0.52f, 0.72f), 0.4f, 0.45f, 0.13f, 0.45f),
        PlantMat("PetalWhite", new Color(0.98f, 0.97f, 0.94f), 0.4f, 0.45f, 0.13f, 0.45f),
        PlantMat("PetalOrange", new Color(1f, 0.56f, 0.2f), 0.4f, 0.45f, 0.13f, 0.45f),
        PlantMat("PetalRed", new Color(0.92f, 0.2f, 0.24f), 0.45f, 0.45f, 0.13f, 0.45f),
    };

    // ---- parts -------------------------------------------------------------------------------------------------

    static Transform Part(Transform parent, string mesh, System.Func<Mesh> make, Vector3 pos, Material mat, Vector3 euler = default, float scale = 1f, string name = null, bool shadows = true)
    {
        var go = new GameObject(name ?? mesh);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(euler); go.transform.localScale = Vector3.one * scale;
        go.AddComponent<MeshFilter>().sharedMesh = PlantMesh("M_" + mesh, make);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go.transform;
    }

    static Transform Box(Transform parent, string mesh, Vector3 size, float radius, Vector3 pos, Material mat, Vector3 euler = default, string name = null)
        => Part(parent, mesh, () => ShapeFactory.RoundedBox(mesh, size, radius), pos, mat, euler, 1f, name);

    static Mesh Flower(int variant)
    {
        var kinds = new[] { PlantMeshFactory.FlowerKind.Star, PlantMeshFactory.FlowerKind.Daisy, PlantMeshFactory.FlowerKind.Tulip, PlantMeshFactory.FlowerKind.Bell };
        var kind = kinds[variant % 4];
        float h = 0.34f + 0.05f * (variant % 3), petal = kind == PlantMeshFactory.FlowerKind.Daisy ? 0.06f : kind == PlantMeshFactory.FlowerKind.Tulip ? 0.05f : 0.065f;
        return PlantMesh("Flower3_" + kind + "_" + variant, () => PlantMeshFactory.Flower(200 + variant, kind, h, petal));
    }

    static Material BloomFor(int variant, int i)
    {
        var b = Blooms;
        switch (variant % 4)
        {
            case 1: return b[i % 2 == 0 ? 3 : 1];   // daisies: white / yellow
            case 2: return b[i % 2 == 0 ? 5 : 2];   // tulips: red / pink
            case 3: return b[i % 2 == 0 ? 0 : 3];   // bells: purple / white
            default: return b[new[] { 0, 1, 2, 4 }[i % 4]];
        }
    }

    static void FlowerAt(Transform m, Vector3 pos, int variant, int i, float scale, float yaw)
        => Plant(m, Flower(variant), pos, scale, yaw, StemMat, BloomFor(variant, i), CentreMat);

    // ---- machines ----------------------------------------------------------------------------------------------

    static void SeedPot(Transform m)
    {
        // a thrown terracotta pot with a rolled lip on a saucer, rich soil, sprouts, a rosette and a soil sensor
        Part(m, "PotSaucer", () => ShapeFactory.Lathe("PotSaucer", new[] {
            new Vector2(0f, 0f), new Vector2(0.44f, 0f), new Vector2(0.5f, 0.02f), new Vector2(0.52f, 0.055f), new Vector2(0.49f, 0.06f), new Vector2(0.45f, 0.03f), new Vector2(0f, 0.03f) }, 48, 1, 3, 5),
            Vector3.zero, TerracottaDark);
        Part(m, "PotBody", () => ShapeFactory.Lathe("PotBody", new[] {
            new Vector2(0f, 0.03f), new Vector2(0.3f, 0.03f), new Vector2(0.32f, 0.06f), new Vector2(0.37f, 0.25f), new Vector2(0.41f, 0.48f),
            new Vector2(0.43f, 0.6f), new Vector2(0.48f, 0.62f), new Vector2(0.5f, 0.66f), new Vector2(0.49f, 0.71f), new Vector2(0.45f, 0.73f),
            new Vector2(0.42f, 0.71f), new Vector2(0.41f, 0.64f) }, 48, 1, 5, 9), Vector3.zero, Terracotta);
        Part(m, "PotSoil", () => ShapeFactory.SoilBed("PotSoil", 0.84f, 0.84f, 0, 0.05f, 3, true), new Vector3(0f, 0.645f, 0f), SoilTex, default, 1f, null, false);
        // a few pebbles on the soil
        var rng = new System.Random(7);
        for (int i = 0; i < 6; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 0.15f + 0.22f * (float)rng.NextDouble();
            Part(m, "Pebble" + (i % 3), () => ShapeFactory.Ellipsoid("Pebble", new Vector3(0.022f, 0.012f, 0.017f), 10, 6, 0.4f, i % 3),
                 new Vector3(Mathf.Cos(a) * r, 0.665f, Mathf.Sin(a) * r), Stone, new Vector3(0f, a * 57f, 0f), 1f + (float)rng.NextDouble());
        }
        Plant(m, PlantMesh("Rosette_Pot", () => PlantMeshFactory.Rosette(41, 0.22f, 10)), new Vector3(0.03f, 0.66f, -0.02f), 1f, 20f, LeafMat);
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.3f, r = 0.2f + 0.14f * (float)rng.NextDouble();
            Plant(m, PlantMesh("Seedling3_" + (i % 3), () => PlantMeshFactory.Seedling(50 + i % 3, 0.11f)), new Vector3(Mathf.Cos(a) * r, 0.665f, Mathf.Sin(a) * r),
                  1f + 0.5f * (float)rng.NextDouble(), (float)rng.NextDouble() * 360f, LeafMat);
        }
        for (int i = 0; i < 4; i++)
        {
            float a = i * 1.6f + 0.4f, r = 0.3f;
            Plant(m, PlantMesh("Grass3_Pot" + (i % 2), () => PlantMeshFactory.Grass(30 + i % 2, 14, 0.05f, 0.12f, 0.22f)), new Vector3(Mathf.Cos(a) * r, 0.665f, Mathf.Sin(a) * r), 1f, i * 70f, GrassMat);
        }
        // soil sensor: a thin stake with a small head and a green LED
        Part(m, "SensorStake", () => ShapeFactory.Pipe("SensorStake", new[] { new Vector3(0f, -0.08f, 0f), new Vector3(0f, 0.16f, 0f) }, 0.008f, 8), new Vector3(-0.28f, 0.66f, 0.12f), SteelTex);
        Box(m, "SensorHead", new Vector3(0.06f, 0.035f, 0.03f), 0.01f, new Vector3(-0.28f, 0.84f, 0.12f), MetalPaint("White", new Color(0.92f, 0.93f, 0.92f)));
        Box(m, "SensorLed", new Vector3(0.012f, 0.012f, 0.006f), 0.004f, new Vector3(-0.28f, 0.845f, 0.137f), GreenLight);
    }

    static void SeedSpreader(Transform m)
    {
        var tank = MetalPaint("SpreaderGreen", new Color(0.42f, 0.6f, 0.36f));
        // feet and a rounded tank
        for (int i = 0; i < 4; i++)
        {
            float a = (i * 90f + 45f) * Mathf.Deg2Rad;
            Part(m, "SpreaderFoot", () => ShapeFactory.Lathe("SpreaderFoot", new[] { new Vector2(0f, 0f), new Vector2(0.07f, 0f), new Vector2(0.07f, 0.02f), new Vector2(0.03f, 0.05f), new Vector2(0.03f, 0.12f), new Vector2(0f, 0.12f) }, 16, 2),
                 new Vector3(Mathf.Cos(a) * 0.34f, 0f, Mathf.Sin(a) * 0.34f), Rubber);
        }
        Box(m, "SpreaderTank", new Vector3(0.8f, 0.55f, 0.8f), 0.09f, new Vector3(0f, 0.4f, 0f), tank);
        Box(m, "SpreaderBand", new Vector3(0.82f, 0.05f, 0.82f), 0.02f, new Vector3(0f, 0.52f, 0f), DarkMetal);
        // hopper funnel with a rim, filled with seeds
        Part(m, "SpreaderHopper", () => ShapeFactory.Lathe("SpreaderHopper", new[] {
            new Vector2(0.12f, 0f), new Vector2(0.14f, 0.02f), new Vector2(0.36f, 0.32f), new Vector2(0.39f, 0.34f), new Vector2(0.39f, 0.37f), new Vector2(0.35f, 0.37f), new Vector2(0.33f, 0.34f), new Vector2(0.13f, 0.05f) }, 40, 3, 4, 5),
            new Vector3(0f, 0.67f, 0f), SteelTex);
        Part(m, "HopperSeeds", () => ShapeFactory.SoilBed("HopperSeeds", 0.66f, 0.66f, 0, 0.04f, 9, true), new Vector3(0f, 0.95f, 0f), TexMat("SeedsTex", "Mulch", new Color(1f, 0.92f, 0.7f), 8f, 0f, 0.3f), default, 1f, null, false);
        // mast with a bearing, feed pipe and the spinning spreader dish on top
        Part(m, "SpreaderMast", () => ShapeFactory.Pipe("SpreaderMast", new[] { new Vector3(0.3f, 0.6f, 0f), new Vector3(0.3f, 2.2f, 0f) }, 0.045f, 14), Vector3.zero, SteelTex);
        Part(m, "SpreaderFeed", () => ShapeFactory.Pipe("SpreaderFeed", ShapeFactory.Arch(new Vector3(0.1f, 0.95f, 0f), new Vector3(0.3f, 1.5f, 0f), 0.15f, 10), 0.03f, 10), Vector3.zero, Rubber);
        for (int i = 0; i < 3; i++)
            Part(m, "MastCollar", () => ShapeFactory.Ring("MastCollar", 0.05f, 0.015f, 24, 8), new Vector3(0.3f, 1.0f + i * 0.5f, 0f), DarkMetal);
        var spin = Pivot(m, "Spin", new Vector3(0.3f, 2.2f, 0f)); // MachineFx turns it while working
        Part(spin, "SpreaderDish", () => ShapeFactory.Lathe("SpreaderDish", new[] {
            new Vector2(0f, -0.05f), new Vector2(0.05f, -0.05f), new Vector2(0.35f, 0.05f), new Vector2(0.38f, 0.08f), new Vector2(0.36f, 0.09f), new Vector2(0.05f, 0f), new Vector2(0f, 0f) }, 40, 3, 4),
            Vector3.zero, MetalPaint("Orange", new Color(0.95f, 0.5f, 0.15f), 0.3f, 0.5f));
        for (int i = 0; i < 6; i++)
            Box(spin, "SpreaderVane", new Vector3(0.3f, 0.05f, 0.012f), 0.005f, Quaternion.Euler(0f, i * 60f, 0f) * new Vector3(0.2f, 0.04f, 0f), DarkMetal, new Vector3(0f, i * 60f, 0f));
        Part(spin, "SpreaderCap", () => ShapeFactory.Lathe("SpreaderCap", new[] { new Vector2(0.07f, 0f), new Vector2(0.06f, 0.04f), new Vector2(0.03f, 0.07f), new Vector2(0f, 0.08f) }, 20), new Vector3(0f, 0.02f, 0f), SteelTex);
        // status panel on the tank
        Box(m, "SpreaderPanel", new Vector3(0.22f, 0.14f, 0.02f), 0.01f, new Vector3(0f, 0.42f, 0.405f), DarkMetal);
        Box(m, "SpreaderScreen", new Vector3(0.16f, 0.08f, 0.006f), 0.004f, new Vector3(-0.015f, 0.43f, 0.416f), Screen);
        Box(m, "SpreaderLed", new Vector3(0.018f, 0.018f, 0.006f), 0.005f, new Vector3(0.085f, 0.43f, 0.416f), GreenLight);
    }

    static void FlowerField(Transform m)
    {
        // a raised bed of stacked planks on corner posts, furrowed soil, four kinds of flowers, a drip line with
        // nozzles and a small irrigation controller
        float w = 2.4f, d = 1.3f;
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0 ? -1 : 1) * (w * 0.5f - 0.04f), z = (i < 2 ? -1 : 1) * (d * 0.5f - 0.04f);
            Box(m, "BedPost", new Vector3(0.09f, 0.46f, 0.09f), 0.015f, new Vector3(x, 0.23f, z), WoodDark);
            Part(m, "BedPostCap", () => ShapeFactory.Lathe("BedPostCap", new[] { new Vector2(0.055f, 0f), new Vector2(0.055f, 0.015f), new Vector2(0.03f, 0.04f), new Vector2(0f, 0.045f) }, 4), new Vector3(x, 0.46f, z), SteelTex, new Vector3(0f, 45f, 0f));
        }
        for (int level = 0; level < 2; level++)
        {
            float y = 0.12f + level * 0.2f;
            Box(m, "BedPlankLong", new Vector3(w - 0.12f, 0.18f, 0.045f), 0.012f, new Vector3(0f, y, d * 0.5f - 0.04f), Wood);
            Box(m, "BedPlankLong", new Vector3(w - 0.12f, 0.18f, 0.045f), 0.012f, new Vector3(0f, y, -d * 0.5f + 0.04f), Wood);
            Box(m, "BedPlankShort", new Vector3(0.045f, 0.18f, d - 0.12f), 0.012f, new Vector3(w * 0.5f - 0.04f, y, 0f), Wood);
            Box(m, "BedPlankShort", new Vector3(0.045f, 0.18f, d - 0.12f), 0.012f, new Vector3(-w * 0.5f + 0.04f, y, 0f), Wood);
        }
        Part(m, "BedSoil", () => ShapeFactory.SoilBed("BedSoil", w - 0.1f, d - 0.1f, 3, 0.06f, 5), new Vector3(0f, 0.38f, 0f), SoilTex, default, 1f, null, false);
        // flowers in three rows, mixed kinds, with leafy rosettes between
        var rng = new System.Random(3);
        int k = 0;
        for (int row = 0; row < 3; row++)
        for (int x = 0; x < 9; x++, k++)
        {
            float px = -1.0f + x * 0.25f + ((float)rng.NextDouble() - 0.5f) * 0.06f, pz = -0.36f + row * 0.36f + ((float)rng.NextDouble() - 0.5f) * 0.05f;
            int variant = (x + row) % 4 + (row == 1 ? 4 : 0);
            FlowerAt(m, new Vector3(px, 0.41f, pz), variant, k, 1.35f + 0.35f * (float)rng.NextDouble(), (float)rng.NextDouble() * 360f);
        }
        for (int i = 0; i < 8; i++)
            Plant(m, PlantMesh("Rosette_Bed" + (i % 2), () => PlantMeshFactory.Rosette(60 + i % 2, 0.13f, 8)),
                  new Vector3(-1f + i * 0.28f + 0.12f, 0.4f, ((i % 2) - 0.5f) * 0.36f), 1.3f, i * 47f, LeafMat);
        // drip line along the back with five nozzles (mist comes out of "Nozzle")
        Part(m, "DripLine", () => ShapeFactory.Pipe("DripLine", new[] { new Vector3(1.25f, 0.1f, -0.6f), new Vector3(1.25f, 0.5f, -0.6f), new Vector3(1.15f, 0.56f, -0.6f), new Vector3(-1.1f, 0.56f, -0.6f) }, 0.018f, 10), Vector3.zero, Rubber);
        for (int i = 0; i < 5; i++)
        {
            var nz = Part(m, "Nozzle", () => ShapeFactory.Lathe("Nozzle", new[] { new Vector2(0f, 0f), new Vector2(0.02f, 0f), new Vector2(0.024f, 0.02f), new Vector2(0.012f, 0.05f), new Vector2(0f, 0.05f) }, 12),
                          new Vector3(-0.9f + i * 0.45f, 0.575f, -0.6f), SteelTex, default, 1f, "Nozzle");
            nz.name = "Nozzle";
        }
        // controller box with a screen, a green status light and a tiny solar panel
        Box(m, "Controller", new Vector3(0.16f, 0.26f, 0.12f), 0.02f, new Vector3(w * 0.5f + 0.1f, 0.3f, 0.1f), MetalPaint("White", new Color(0.92f, 0.93f, 0.92f)));
        Box(m, "ControllerScreen", new Vector3(0.008f, 0.08f, 0.08f), 0.004f, new Vector3(w * 0.5f + 0.18f, 0.34f, 0.1f), Screen);
        Box(m, "ControllerLed", new Vector3(0.008f, 0.02f, 0.02f), 0.006f, new Vector3(w * 0.5f + 0.18f, 0.25f, 0.13f), GreenLight);
        Box(m, "ControllerSolar", new Vector3(0.2f, 0.015f, 0.16f), 0.005f, new Vector3(w * 0.5f + 0.1f, 0.45f, 0.1f), MetalPaint("Solar", new Color(0.1f, 0.18f, 0.35f), 0.6f, 0.85f), new Vector3(0f, 0f, 20f));
    }

    static void TreeShape(Transform m)
    {
        Plant(m, PlantMesh("Tree3_Sapling", () => PlantMeshFactory.Tree(11, 5f)), Vector3.zero, 1f, 0f, BarkMat, TreeLeafMat);
        // a ring of mulch around the trunk and a support stake tied to it
        Part(m, "MulchRing", () => ShapeFactory.Lathe("MulchRing", new[] { new Vector2(0f, 0.09f), new Vector2(0.3f, 0.08f), new Vector2(0.7f, 0.04f), new Vector2(0.85f, 0f) }, 40), Vector3.zero, Mulch, default, 1f, null, false);
        Part(m, "TreeStake", () => ShapeFactory.Pipe("TreeStake", new[] { new Vector3(0.32f, 0f, 0f), new Vector3(0.26f, 1.7f, 0f) }, 0.035f, 8), Vector3.zero, Wood);
        Part(m, "TreeTie", () => ShapeFactory.Ring("TreeTie", 0.2f, 0.012f, 24, 6), new Vector3(0.13f, 1.4f, 0f), Rubber);
    }

    static void LarvaIncubator(Transform m)
    {
        var body = MetalPaint("Incubator", new Color(0.86f, 0.9f, 0.88f), 0.3f, 0.6f);
        for (int i = 0; i < 4; i++)
            Part(m, "IncubatorLeg", () => ShapeFactory.Pipe("IncubatorLeg", new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0.18f, 0f) }, 0.025f, 10),
                 new Vector3(i % 2 == 0 ? -0.42f : 0.42f, 0f, i < 2 ? -0.26f : 0.26f), DarkMetal);
        Box(m, "IncubatorBody", new Vector3(1.0f, 0.4f, 0.68f), 0.06f, new Vector3(0f, 0.38f, 0f), body);
        Box(m, "IncubatorTrim", new Vector3(1.02f, 0.04f, 0.7f), 0.015f, new Vector3(0f, 0.58f, 0f), DarkMetal);
        // two soil trays with larvae under a clear hood
        for (int tray = 0; tray < 2; tray++)
        {
            float y = 0.62f + tray * 0.2f;
            Box(m, "IncubatorTray", new Vector3(0.88f, 0.035f, 0.56f), 0.012f, new Vector3(0f, y, 0f), SteelTex);
            Part(m, "TraySoil", () => ShapeFactory.SoilBed("TraySoil", 0.84f, 0.52f, 0, 0.012f, 21), new Vector3(0f, y + 0.017f, 0f), SoilTex, default, 1f, null, false);
            for (int i = 0; i < 7; i++)
            {
                var larva = Part(m, "Larva", () => ShapeFactory.Ellipsoid("Larva", new Vector3(0.035f, 0.016f, 0.016f), 12, 8), new Vector3(-0.33f + i * 0.11f, y + 0.035f, (i % 2 == 0 ? -0.1f : 0.12f) + tray * 0.03f),
                                 Cream, new Vector3(0f, i * 40f + tray * 20f, 0f), 1f, "Larva");
                larva.name = "Larva";
            }
        }
        Part(m, "IncubatorHood", () => ShapeFactory.RoundedBox("IncubatorHood", new Vector3(0.96f, 0.46f, 0.64f), 0.08f), new Vector3(0f, 0.83f, 0f), Glass, default, 1f, null, false);
        Box(m, "HoodFrame", new Vector3(0.98f, 0.03f, 0.66f), 0.012f, new Vector3(0f, 1.065f, 0f), DarkMetal);
        // heat lamp over the trays
        Part(m, "LampArm", () => ShapeFactory.Pipe("LampArm", new[] { new Vector3(0.45f, 1.06f, 0f), new Vector3(0.45f, 1.18f, 0f), new Vector3(0.3f, 1.24f, 0f), new Vector3(0.05f, 1.24f, 0f) }, 0.015f, 8), Vector3.zero, SteelTex);
        Part(m, "LampShade", () => ShapeFactory.Lathe("LampShade", new[] { new Vector2(0.03f, 0.08f), new Vector2(0.05f, 0.075f), new Vector2(0.12f, 0.02f), new Vector2(0.13f, 0f), new Vector2(0.12f, 0.005f), new Vector2(0.045f, 0.065f) }, 28, 3),
             new Vector3(0f, 1.15f, 0f), MetalPaint("Copper", new Color(0.85f, 0.5f, 0.3f), 0.8f, 0.6f));
        Part(m, "LampBulb", () => ShapeFactory.Ellipsoid("LampBulb", new Vector3(0.045f, 0.035f, 0.045f), 14, 8), new Vector3(0f, 1.17f, 0f), HeatLamp, default, 1f, null, false);
        // control panel with a screen, two knobs and a light
        Box(m, "IncubatorPanel", new Vector3(0.36f, 0.2f, 0.02f), 0.012f, new Vector3(0.2f, 0.38f, 0.345f), DarkMetal);
        Box(m, "IncubatorScreen", new Vector3(0.16f, 0.1f, 0.006f), 0.005f, new Vector3(0.14f, 0.4f, 0.357f), Screen);
        for (int i = 0; i < 2; i++)
            Part(m, "Knob", () => ShapeFactory.Lathe("Knob", new[] { new Vector2(0f, 0f), new Vector2(0.022f, 0f), new Vector2(0.02f, 0.02f), new Vector2(0f, 0.022f) }, 16), new Vector3(0.29f + i * 0.0f, 0.43f - i * 0.07f, 0.356f), SteelTex, new Vector3(90f, 0f, 0f));
        Box(m, "IncubatorLed", new Vector3(0.02f, 0.02f, 0.006f), 0.006f, new Vector3(0.33f, 0.43f, 0.357f), GreenLight);
    }

    static void BeeHive(Transform m)
    {
        // a painted hive of three boxes on a stand, with a gabled metal roof, a landing board and a few flowers
        for (int i = 0; i < 4; i++)
            Box(m, "HiveLeg", new Vector3(0.06f, 0.26f, 0.06f), 0.012f, new Vector3(i % 2 == 0 ? -0.3f : 0.3f, 0.13f, i < 2 ? -0.22f : 0.22f), WoodDark);
        Box(m, "HiveStand", new Vector3(0.74f, 0.05f, 0.58f), 0.012f, new Vector3(0f, 0.27f, 0f), WoodDark);
        Box(m, "HiveFloor", new Vector3(0.7f, 0.05f, 0.62f), 0.01f, new Vector3(0f, 0.32f, 0.03f), Wood);
        var paints = new[] { Paint("HiveWhite", new Color(0.96f, 0.95f, 0.9f)), Paint("HiveYellow", new Color(1f, 0.82f, 0.38f)), Paint("HiveBlue", new Color(0.62f, 0.78f, 0.9f)) };
        float[] heights = { 0.26f, 0.26f, 0.16f };
        float yb = 0.345f;
        for (int b = 0; b < 3; b++)
        {
            Box(m, "HiveBox" + b, new Vector3(0.66f, heights[b], 0.52f), 0.018f, new Vector3(0f, yb + heights[b] * 0.5f, 0f), paints[b]);
            // hand-holds on both sides
            Box(m, "HiveGrip", new Vector3(0.012f, 0.035f, 0.14f), 0.008f, new Vector3(0.333f, yb + heights[b] * 0.62f, 0f), WoodDark);
            Box(m, "HiveGrip", new Vector3(0.012f, 0.035f, 0.14f), 0.008f, new Vector3(-0.333f, yb + heights[b] * 0.62f, 0f), WoodDark);
            yb += heights[b] + 0.006f;
        }
        Box(m, "HiveLid", new Vector3(0.7f, 0.04f, 0.56f), 0.012f, new Vector3(0f, yb + 0.02f, 0f), Wood);
        Part(m, "HiveRoof", () => ShapeFactory.GableRoof("HiveRoof", new Vector3(0.84f, 0.16f, 0.68f), 0.02f), new Vector3(0f, yb + 0.04f, 0f), SteelTex);
        // entrance slot, reducer and a sloping landing board
        Box(m, "HiveEntrance", new Vector3(0.3f, 0.022f, 0.02f), 0.006f, new Vector3(0f, 0.36f, 0.262f), Rubber);
        Box(m, "HiveLanding", new Vector3(0.5f, 0.018f, 0.12f), 0.006f, new Vector3(0f, 0.335f, 0.33f), Wood, new Vector3(12f, 0f, 0f));
        // a honey drip on the side
        var drip = Part(m, "HoneyDrop", () => ShapeFactory.Ellipsoid("HoneyDrop", new Vector3(0.018f, 0.03f, 0.018f), 12, 8), new Vector3(0.335f, 0.55f, 0.12f), Honey, default, 1f, "Drip", false);
        drip.name = "Drip";
        // flowers at the foot of the stand
        for (int i = 0; i < 6; i++)
        {
            float a = (i * 50f - 60f) * Mathf.Deg2Rad;
            FlowerAt(m, new Vector3(Mathf.Sin(a) * 0.5f, 0f, 0.42f + Mathf.Cos(a) * 0.08f), i % 4, i, 1.1f, i * 60f);
        }
    }

    static void ButterflyGarden(Transform m)
    {
        // a round bed edged with stones, flowers, a bush and a nectar feeder, under four vine-covered arches
        var rng = new System.Random(21);
        for (int i = 0; i < 26; i++)
        {
            float a = i / 26f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.05f;
            var sz = new Vector3(0.12f + 0.05f * (float)rng.NextDouble(), 0.09f + 0.04f * (float)rng.NextDouble(), 0.12f + 0.04f * (float)rng.NextDouble());
            Part(m, "EdgeStone" + (i % 4), () => ShapeFactory.Ellipsoid("EdgeStone", new Vector3(0.08f, 0.06f, 0.07f), 12, 8, 0.5f, i % 4),
                 new Vector3(Mathf.Cos(a) * 0.98f, 0.03f, Mathf.Sin(a) * 0.98f), Stone, new Vector3(0f, -a * Mathf.Rad2Deg, 0f), 1f + 0.3f * (float)rng.NextDouble());
        }
        Part(m, "GardenSoil", () => ShapeFactory.SoilBed("GardenSoil", 1.9f, 1.9f, 0, 0.08f, 13, true), new Vector3(0f, 0.04f, 0f), SoilTex, default, 1f, null, false);
        for (int i = 0; i < 32; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 0.28f + 0.58f * Mathf.Sqrt((float)rng.NextDouble());
            FlowerAt(m, new Vector3(Mathf.Cos(a) * r, 0.06f, Mathf.Sin(a) * r), i % 8, i, 1.3f + 0.4f * (float)rng.NextDouble(), (float)rng.NextDouble() * 360f);
        }
        for (int i = 0; i < 7; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 0.3f + 0.5f * (float)rng.NextDouble();
            Plant(m, PlantMesh("Rosette_Garden" + (i % 2), () => PlantMeshFactory.Rosette(70 + i % 2, 0.16f, 9)), new Vector3(Mathf.Cos(a) * r, 0.06f, Mathf.Sin(a) * r), 1f, a * 57f, LeafMat);
        }
        Plant(m, PlantMesh("Bush3_Garden", () => PlantMeshFactory.Bush(70, new Vector3(0.5f, 0.45f, 0.5f), 110, 0.09f)), new Vector3(-0.25f, 0.05f, -0.2f), 1f, 0f, BushLeafMat);
        // nectar feeder: a shallow dish of orange nectar on a stem
        Part(m, "FeederStem", () => ShapeFactory.Pipe("FeederStem", new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0.55f, 0f) }, 0.015f, 10), new Vector3(0.2f, 0.05f, 0.15f), SteelTex);
        Part(m, "FeederDish", () => ShapeFactory.Lathe("FeederDish", new[] { new Vector2(0f, 0f), new Vector2(0.03f, 0f), new Vector2(0.12f, 0.04f), new Vector2(0.13f, 0.05f), new Vector2(0.11f, 0.045f), new Vector2(0f, 0.02f) }, 28, 3),
             new Vector3(0.2f, 0.6f, 0.15f), Terracotta);
        Part(m, "FeederNectar", () => ShapeFactory.Lathe("FeederNectar", new[] { new Vector2(0f, 0f), new Vector2(0.11f, 0f), new Vector2(0f, 0.002f) }, 28), new Vector3(0.2f, 0.63f, 0.15f), Honey, default, 1f, null, false);
        // four arches meeting over the middle, each with a vine climbing it
        var archMat = MetalPaint("ArchGreen", new Color(0.18f, 0.3f, 0.22f), 0.6f, 0.5f);
        for (int i = 0; i < 2; i++)
        {
            float a = (i * 90f + 45f) * Mathf.Deg2Rad;
            Vector3 p0 = new Vector3(Mathf.Cos(a) * 0.95f, 0f, Mathf.Sin(a) * 0.95f), p1 = -p0;
            var path = new Vector3[25];
            for (int k = 0; k <= 24; k++)
            {
                float t = k / 24f, ang = t * Mathf.PI;               // a round arch: straight-ish legs and a full curve
                float sn = Mathf.Max(0f, Mathf.Sin(ang)); // sin(π) is a hair below 0: Pow of it would be NaN
                path[k] = Vector3.Lerp(p0, p1, 0.5f - 0.5f * Mathf.Cos(ang)) + Vector3.up * (sn * 0.75f + 0.55f * Mathf.Pow(sn, 0.25f));
            }
            Part(m, "Arch" + i, () => ShapeFactory.Pipe("Arch" + i, path, 0.022f, 10), Vector3.zero, archMat);
            var vine = new Vector3[13];
            for (int k = 0; k <= 12; k++) vine[k] = path[k] + new Vector3(0f, 0f, 0f) + (k > 0 ? Vector3.Cross((path[k] - path[k - 1]).normalized, Vector3.up).normalized * 0.025f * Mathf.Sin(k * 1.3f) : Vector3.zero);
            Plant(m, PlantMesh("Vine_Arch" + i, () => PlantMeshFactory.Vine(90 + i, vine, 0.075f, 0.035f)), Vector3.zero, 1f, 0f, VineMat);
        }
        Part(m, "ArchTop", () => ShapeFactory.Lathe("ArchTop", new[] { new Vector2(0f, 0f), new Vector2(0.05f, 0.01f), new Vector2(0.05f, 0.05f), new Vector2(0.03f, 0.1f), new Vector2(0f, 0.16f) }, 16), new Vector3(0f, 1.29f, 0f), archMat);
    }

    static void SilkwormFarm(Transform m)
    {
        // a wooden rack of three trays with mulberry leaves, cocoons and crawling silkworms, a slatted shade roof
        // and a mulberry bush in a pot beside it
        for (int i = 0; i < 4; i++)
            Box(m, "RackPost", new Vector3(0.05f, 1.3f, 0.05f), 0.01f, new Vector3(i % 2 == 0 ? -0.56f : 0.56f, 0.65f, i < 2 ? -0.26f : 0.26f), WoodDark);
        var rng = new System.Random(5);
        for (int s = 0; s < 3; s++)
        {
            float y = 0.22f + s * 0.38f;
            Box(m, "RackTray", new Vector3(1.12f, 0.03f, 0.54f), 0.008f, new Vector3(0f, y, 0f), Wood);
            Box(m, "TrayRim", new Vector3(1.12f, 0.05f, 0.02f), 0.006f, new Vector3(0f, y + 0.035f, 0.26f), Wood);
            Box(m, "TrayRim", new Vector3(1.12f, 0.05f, 0.02f), 0.006f, new Vector3(0f, y + 0.035f, -0.26f), Wood);
            Plant(m, PlantMesh("LeafLayer3_" + s, () => PlantMeshFactory.LeafLayer(80 + s, 1.0f, 0.46f, 55, 0.1f)), new Vector3(0f, y + 0.016f, 0f), 1f, 0f, MulberryMat);
            for (int c = 0; c < 6; c++)
                Part(m, "Cocoon" + (c % 2), () => ShapeFactory.Ellipsoid("Cocoon", new Vector3(0.022f, 0.022f, 0.038f), 12, 8, 0.15f, c % 2),
                     new Vector3(-0.42f + c * 0.17f + ((float)rng.NextDouble() - 0.5f) * 0.05f, y + 0.05f, ((float)rng.NextDouble() - 0.5f) * 0.3f), Silk, new Vector3(0f, (float)rng.NextDouble() * 180f, 0f));
            for (int w = 0; w < 3; w++)
            {
                var worm = Pivot(m, "Worm", new Vector3(-0.3f + w * 0.3f, y + 0.045f, ((float)rng.NextDouble() - 0.5f) * 0.25f));
                worm.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                for (int seg = 0; seg < 6; seg++)
                    Part(worm, "WormSeg", () => ShapeFactory.Ellipsoid("WormSeg", new Vector3(0.011f, 0.009f, 0.009f), 10, 6), new Vector3(seg * 0.013f - 0.03f, 0f, 0f), Cream, default, seg == 0 ? 1.1f : 1f - seg * 0.06f, "WormSeg", false);
            }
        }
        for (int i = 0; i < 7; i++)
            Box(m, "RoofSlat", new Vector3(0.14f, 0.02f, 0.66f), 0.006f, new Vector3(-0.51f + i * 0.17f, 1.31f, 0f), Wood, new Vector3(0f, 0f, i % 2 == 0 ? 4f : -4f));
        // mulberry bush in a terracotta pot
        Part(m, "MulberryPot", () => ShapeFactory.Lathe("MulberryPot", new[] { new Vector2(0f, 0f), new Vector2(0.16f, 0f), new Vector2(0.2f, 0.24f), new Vector2(0.23f, 0.26f), new Vector2(0.22f, 0.28f), new Vector2(0.19f, 0.26f) }, 32, 1, 3),
             new Vector3(0.95f, 0f, 0f), Terracotta);
        Part(m, "MulberrySoil", () => ShapeFactory.SoilBed("MulberrySoil", 0.38f, 0.38f, 0, 0.02f, 31, true), new Vector3(0.95f, 0.24f, 0f), SoilTex, default, 1f, null, false);
        Plant(m, PlantMesh("Tree3_Mulberry", () => PlantMeshFactory.Tree(71, 1.1f)), new Vector3(0.95f, 0.24f, 0f), 1f, 30f, BarkMat, TreeLeafMat);
    }

    static void OrbitalMirror(Transform m)
    {
        // a stepped pedestal with a control cabinet, a ringed column and a parabolic mirror on a yoke that tracks
        // the sun ("Track"), with a receiver arm and a blue beacon
        Part(m, "MirrorBase", () => ShapeFactory.Lathe("MirrorBase", new[] {
            new Vector2(0f, 0f), new Vector2(0.66f, 0f), new Vector2(0.66f, 0.12f), new Vector2(0.55f, 0.14f), new Vector2(0.52f, 0.3f), new Vector2(0.38f, 0.33f), new Vector2(0.3f, 0.45f), new Vector2(0f, 0.45f) }, 40, 1, 2, 3, 5),
            Vector3.zero, DarkMetal);
        Box(m, "MirrorCabinet", new Vector3(0.42f, 0.32f, 0.2f), 0.03f, new Vector3(0f, 0.25f, 0.5f), MetalPaint("Cabinet", new Color(0.86f, 0.86f, 0.84f), 0.4f, 0.5f));
        Box(m, "MirrorGoldPanel", new Vector3(0.3f, 0.16f, 0.01f), 0.006f, new Vector3(0f, 0.27f, 0.605f), Gold);
        Part(m, "MirrorColumn", () => ShapeFactory.Lathe("MirrorColumn", new[] { new Vector2(0.14f, 0f), new Vector2(0.12f, 0.1f), new Vector2(0.1f, 1.7f), new Vector2(0.13f, 1.75f), new Vector2(0.13f, 1.85f), new Vector2(0f, 1.86f) }, 28, 2, 4),
             new Vector3(0f, 0.45f, 0f), SteelTex);
        for (int i = 0; i < 3; i++)
            Part(m, "ColumnRing", () => ShapeFactory.Ring("ColumnRing", 0.115f, 0.018f, 28, 8), new Vector3(0f, 0.8f + i * 0.45f, 0f), DarkMetal);
        var track = Pivot(m, "Track", new Vector3(0f, 2.31f, 0f)); // MachineFx turns it after the sun
        Box(track, "MirrorYoke", new Vector3(0.9f, 0.08f, 0.12f), 0.03f, new Vector3(0f, 0.05f, 0f), DarkMetal);
        Box(track, "YokeArm", new Vector3(0.06f, 0.5f, 0.1f), 0.02f, new Vector3(0.42f, 0.3f, 0f), DarkMetal);
        Box(track, "YokeArm", new Vector3(0.06f, 0.5f, 0.1f), 0.02f, new Vector3(-0.42f, 0.3f, 0f), DarkMetal);
        var tilt = Pivot(track, "Tilt", new Vector3(0f, 0.5f, 0f));
        tilt.localRotation = Quaternion.Euler(-58f, 0f, 0f); // faces up towards the sky
        Part(tilt, "MirrorDish", () => ShapeFactory.Lathe("MirrorDish", BuildDish(1.15f, 0.22f, 0.04f), 48, 10), Vector3.zero, Mirror, new Vector3(90f, 0f, 0f));
        Part(tilt, "DishRim", () => ShapeFactory.Ring("DishRim", 1.15f, 0.03f, 64, 8), new Vector3(0f, 0f, 0.22f), DarkMetal, new Vector3(90f, 0f, 0f));
        for (int i = 0; i < 3; i++)
        {
            float a = i * 120f * Mathf.Deg2Rad;
            Part(tilt, "ReceiverStrut" + i, () => ShapeFactory.Pipe("ReceiverStrut" + i, new[] { new Vector3(Mathf.Cos(a) * 1.05f, Mathf.Sin(a) * 1.05f, 0.21f), new Vector3(0f, 0f, 0.95f) }, 0.015f, 6), Vector3.zero, SteelTex);
        }
        Part(tilt, "Receiver", () => ShapeFactory.Lathe("Receiver", new[] { new Vector2(0f, 0f), new Vector2(0.08f, 0f), new Vector2(0.09f, 0.1f), new Vector2(0.05f, 0.16f), new Vector2(0f, 0.17f) }, 20), new Vector3(0f, 0f, 0.92f), DarkMetal, new Vector3(90f, 0f, 0f));
        Part(tilt, "Beacon", () => ShapeFactory.Ellipsoid("Beacon", new Vector3(0.04f, 0.04f, 0.04f), 12, 8), new Vector3(0f, 0f, 1.1f), BlueLight, default, 1f, null, false);
    }

    // profile of a shallow parabolic dish (front and back faces) for the lathe
    static Vector2[] BuildDish(float radius, float depth, float thickness)
    {
        const int n = 12;
        var p = new Vector2[n * 2 + 2];
        for (int i = 0; i <= n; i++) { float r = radius * i / n; p[i] = new Vector2(r, depth * (r / radius) * (r / radius)); }                    // mirror face
        for (int i = 0; i <= n; i++) { float r = radius * (n - i) / n; p[n + 1 + i] = new Vector2(r, depth * (r / radius) * (r / radius) - thickness); } // back
        // the lathe expects bottom to top: reverse so the back comes first
        System.Array.Reverse(p);
        return p;
    }
}
