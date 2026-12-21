using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Gives the game scene the same butterscotch Mars sky as the main menu (Assets/UI/MainMenu/MarsSky.mat) instead of
/// Unity's default blue procedural sky; the distance haze (GameSettings.hazeColor) uses its horizon colour, so far
/// terrain melts into the sky. Menu: Tools > World > Apply Mars Sky (in SampleScene).
/// </summary>
public static class WorldLookBuilder
{
    const string SkyPath = "Assets/UI/MainMenu/MarsSky.mat";

    [MenuItem("Tools/World/Apply Mars Sky")]
    public static void ApplySky()
    {
        var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
        if (sky == null) { Debug.LogError("[WorldLook] " + SkyPath + " is missing: rebuild the main menu (Tools > Main Menu) first."); return; }
        RenderSettings.skybox = sky;
        DynamicGI.UpdateEnvironment();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[WorldLook] Mars sky set in " + scene.name);
    }
}
