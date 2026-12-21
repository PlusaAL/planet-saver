using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Fills Assets/Resources/ItemDatabase.asset with every ItemDefinition in the project (used by saves).</summary>
public static class ItemDatabaseBuilder
{
    const string Path = "Assets/Resources/ItemDatabase.asset";

    [MenuItem("Tools/Items/Rebuild Item Database")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        var db = AssetDatabase.LoadAssetAtPath<ItemDatabase>(Path);
        if (db == null) { db = ScriptableObject.CreateInstance<ItemDatabase>(); AssetDatabase.CreateAsset(db, Path); }
        db.items = AssetDatabase.FindAssets("t:ItemDefinition", new[] { "Assets" })
            .Select(g => AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(i => i != null && !string.IsNullOrEmpty(i.id))
            .OrderBy(i => i.id).ToArray();
        var dupes = db.items.GroupBy(i => i.id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (dupes.Count > 0) Debug.LogError("[ItemDatabase] Duplicate item ids: " + string.Join(", ", dupes));
        EditorUtility.SetDirty(db);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ItemDatabase] {db.items.Length} items");
    }
}
