using UnityEngine;

/// <summary>
/// A crafting recipe shown in the guide's CRAFTING section. Create with Assets > Create > Guide > Recipe
/// inside Assets/Resources/Guide (any sub-folder); it appears in the guide without code changes.
/// Production stations themselves are <see cref="CraftingStation"/> assets and are listed under "Production Stations".
/// </summary>
[CreateAssetMenu(menuName = "Guide/Recipe", fileName = "Recipe_New")]
public class Recipe : GuideEntry
{
    /// <summary>Sub-categories of the crafting section ("Production Stations" is filled from CraftingStation assets).</summary>
    public enum Category { BasicCrafting, ToolsAndEquipment, Structures, Energy, AdvancedTech }

    [Header("Tarif")]
    public Category category = Category.BasicCrafting;
    [Tooltip("İsteğe bağlı: üretilince envantere gelecek mevcut eşya (boşsa sadece plan / yapı).")]
    public ItemDefinition outputItem;
    [Min(1)] public int outputAmount = 1;

    public override GuideTab Tab => GuideTab.Crafting;
    public override int SubCategory => GuideLibrary.CraftingSubIndex(category);
    public override Sprite DisplayIcon => icon != null ? icon : outputItem != null ? outputItem.icon : null;
}
