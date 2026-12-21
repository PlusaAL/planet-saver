using UnityEngine;

/// <summary>
/// One kind of item (ore, food, water, oxygen tank, …). Create with Assets > Create > Game > Item.
/// Food, water and oxygen tanks can be used (right-click > Use) to fill their HUD bar; perishable items
/// (<see cref="shelfLifeMinutes"/> &gt; 0) spoil after that much game time and can no longer be used.
/// </summary>
[CreateAssetMenu(menuName = "Game/Item", fileName = "NewItem")]
public class ItemDefinition : ScriptableObject
{
    public enum Category { Resource, Food, Water, Equipment, Misc, Seed, Furniture, Tool, Part, Machine }

    /// <summary>What using the item does.</summary>
    public enum UseEffect { None, RestoreHunger, RestoreThirst, RestoreOxygen, ToggleLight }

    [Tooltip("Kalıcı kimlik (kayıt sistemi bunu kullanacak). Değiştirmeyin.")]
    public string id;
    [Tooltip("Yerelleştirme tablosundaki ad anahtarı (UI tablosu). Boşsa id gösterilir.")]
    public string nameKey;
    [Tooltip("Ne işe yaradığını anlatan metnin anahtarı (UI tablosu).")]
    public string descriptionKey;
    public Sprite icon;
    public Category category = Category.Misc;
    [Tooltip("Bir slotta en fazla kaç tane üst üste durabilir.")]
    [Min(1)] public int maxStack = 20;
    [Tooltip("Kullanınca ne yapar (Kullan seçeneği sadece bunlarda çıkar).")]
    public UseEffect useEffect = UseEffect.None;
    [Tooltip("Bozulma süresi (oyun dakikası). 0 = hiç bozulmaz.")]
    [Min(0f)] public float shelfLifeMinutes = 0f;
    [Tooltip("Yere atıldığında görünen model (WorldItem bileşenli prefab).")]
    public WorldItem worldPrefab;
    [Tooltip("Mobilya: Yerleştir ile oyuncunun önüne kurulan prefab (ör. depolama dolabı). Boşsa yerleştirilemez.")]
    public GameObject placePrefab;

    public bool Perishable => shelfLifeMinutes > 0f;
    public float ShelfLifeSeconds => shelfLifeMinutes * 60f;
    public bool Usable => useEffect != UseEffect.None || Placeable;
    public bool Placeable => placePrefab != null;

    /// <summary>Name in the current language (falls back to the id).</summary>
    public string DisplayName => Localized(nameKey, string.IsNullOrEmpty(id) ? name : id);

    /// <summary>What the item is for, in the current language (empty if none).</summary>
    public string Description => Localized(descriptionKey, "");

    /// <summary>Category name in the current language.</summary>
    public string CategoryName => Localized("itemcat." + category.ToString().ToLowerInvariant(), category.ToString());

    static string Localized(string key, string fallback)
    {
        if (string.IsNullOrEmpty(key)) return fallback;
        try
        {
            string s = L10n.Get(key);
            if (!string.IsNullOrEmpty(s) && !s.StartsWith("No translation found")) return s;
        }
        catch (System.Exception) { }
        return fallback;
    }
}
