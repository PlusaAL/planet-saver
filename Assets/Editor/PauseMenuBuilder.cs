using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Adds the Esc pause menu (save / load) to the open game scene and hands the main menu its rounded sprite.
/// The menus build their UI in code, so this only creates the "PauseMenu" object. It also copies the main menu's
/// settings panel into Assets/Prefabs/UI/SettingsPanel.prefab, which the pause menu shows under "Settings"
/// (run again after changing the main menu's settings panel).
/// Menu: Tools > HUD > Add Pause Menu (with SampleScene or MainMenu open).
/// </summary>
public static class PauseMenuBuilder
{
    const string RoundedSprite = "Assets/UI/MainMenu/RoundedRect.png";
    const string MainMenuScene = "Assets/Scenes/MainMenu.unity";
    const string SettingsPrefab = "Assets/Prefabs/UI/SettingsPanel.prefab";

    [MenuItem("Tools/HUD/Add Pause Menu")]
    public static void Build()
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedSprite);
        bool done = false;

        if (Object.FindAnyObjectByType<AstronautController>() != null)
        {
            var pm = Object.FindAnyObjectByType<PauseMenu>();
            if (pm == null)
            {
                var go = new GameObject("PauseMenu");
                Undo.RegisterCreatedObjectUndo(go, "Add pause menu");
                pm = go.AddComponent<PauseMenu>();
            }
            pm.roundedSprite = sprite;
            pm.settingsPrefab = MakeSettingsPrefab();
            EditorUtility.SetDirty(pm);
            EditorSceneManager.MarkSceneDirty(pm.gameObject.scene);
            done = true;
        }

        var menu = Object.FindAnyObjectByType<MainMenuController>();
        if (menu != null)
        {
            var so = new SerializedObject(menu);
            so.FindProperty("roundedSprite").objectReferenceValue = sprite;
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
            done = true;
        }

        if (!done) Debug.LogWarning("[PauseMenu] Open SampleScene (or MainMenu) first.");
    }

    /// <summary>Copies the main menu's "SettingsPanel" (with its SettingsPanel component and all controls) into a prefab.</summary>
    public static GameObject MakeSettingsPrefab()
    {
        var open = EditorSceneManager.GetSceneByPath(MainMenuScene);
        bool wasOpen = open.IsValid() && open.isLoaded;
        var scene = wasOpen ? open : EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Additive);
        GameObject result = null;
        try
        {
            SettingsPanel source = null;
            foreach (var r in scene.GetRootGameObjects())
            {
                source = r.GetComponentInChildren<SettingsPanel>(true);
                if (source != null) break;
            }
            if (source == null) { Debug.LogError("[PauseMenu] No SettingsPanel in " + MainMenuScene); return null; }
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs/UI")) AssetDatabase.CreateFolder("Assets/Prefabs", "UI");
            var copy = Object.Instantiate(source.gameObject);
            copy.name = "SettingsPanel";
            var group = copy.GetComponent<CanvasGroup>();
            if (group != null) { group.alpha = 1f; group.interactable = true; group.blocksRaycasts = true; }
            copy.transform.localScale = Vector3.one;
            ((RectTransform)copy.transform).anchoredPosition = Vector2.zero; // the main menu slides it in from the side
            result = PrefabUtility.SaveAsPrefabAsset(copy, SettingsPrefab);
            Object.DestroyImmediate(copy);
        }
        finally
        {
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        }
        return result;
    }
}
