using UnityEngine;

/// <summary>
/// A production station (crafting table, laboratory, …) shown in the guide's PRODUCTION STATIONS section and
/// under CRAFTING > Production Stations. Its ingredients are the build cost; the recipes and technologies that
/// name it as their station are listed on its page as "unlocks". Create with Assets > Create > Guide > Crafting Station.
/// </summary>
[CreateAssetMenu(menuName = "Guide/Crafting Station", fileName = "Station_New")]
public class CraftingStation : GuideEntry
{
    public enum Category { Basic, Advanced, BiologyLab, TechnologyLab, Special }

    [Header("İstasyon")]
    public Category category = Category.Basic;
    [Tooltip("Oyun başında kurulu mu? (Temel üretim masası mekikle gelir.) Değilse rehberden İnşa Et ile kurulur.")]
    public bool startsBuilt;

    public override GuideTab Tab => GuideTab.Stations;
    public override int SubCategory => (int)category;
}
