using UnityEngine;

/// <summary>
/// A terraforming technology / machine shown in the guide's TERRAFORMING section: what it does to the planet,
/// what it costs, where it is built and when it unlocks. Its status (Locked / Researchable / Craftable / Active)
/// comes from <see cref="GuideProgress"/>. Once researched it can be crafted into its <see cref="machineItem"/>; a placed machine raises
/// <see cref="effectStat"/> by <see cref="effectPerSecond"/> (see PlanetSystem, TerraformMachine).
/// Create with Assets > Create > Guide > Terraforming Tech.
/// </summary>
[CreateAssetMenu(menuName = "Guide/Terraforming Tech", fileName = "Tech_New")]
public class TerraformingTech : GuideEntry
{
    public enum Category { Oxygen, Heat, Pressure, Biology, Water, Vegetation, Advanced }

    [Header("Dünyalaştırma")]
    public Category category = Category.Oxygen;
    [Tooltip("Gezegen üzerindeki etkisinin açıklaması.")]
    [TextArea(2, 4)] public string planetEffect;
    [Tooltip("İsteğe bağlı çeviri anahtarı.")]
    public string planetEffectKey;
    [Tooltip("Etkilediği gezegen değeri (ileride gerçek sisteme bağlanacak).")]
    public PlanetStat effectStat = PlanetStat.Oxygen;
    [Tooltip("Yerleştirilen her makine saniyede ne kadar artırır.")]
    public float effectPerSecond;
    [Tooltip("Oyun başında araştırılmış sayılsın mı (kilidi açıksa 'Üretilebilir' görünür, değilse 'Araştırılabilir').")]
    public bool startsResearched;
    [Tooltip("Üretilince envantere gelen, yerleştirilebilen makine eşyası (yoksa üretilemez).")]
    public ItemDefinition machineItem;

    public string PlanetEffect => Localized(planetEffectKey, planetEffect);

    public override GuideTab Tab => GuideTab.Terraforming;
    public override int SubCategory => (int)category;
}
