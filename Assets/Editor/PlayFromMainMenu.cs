using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Makes the Editor's Play button start from the main menu (the first scene in Build Settings), whichever scene is
/// open — the same way the built game starts. Your open scene comes back when Play mode ends.
/// Toggle: Tools > Main Menu > Start Play From Main Menu (turn it off to play the open scene directly, e.g. to test gameplay).
/// </summary>
[InitializeOnLoad]
static class PlayFromMainMenu
{
    const string MenuPath = "Tools/Main Menu/Start Play From Main Menu";
    const string PrefKey = "PlayFromMainMenu.enabled";

    static bool Enabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static PlayFromMainMenu()
    {
        // Wait one tick: Build Settings and the asset database are ready by then.
        EditorApplication.delayCall += Apply;
    }

    static void Apply()
    {
        SceneAsset start = null;
        if (Enabled && EditorBuildSettings.scenes.Length > 0)
            start = AssetDatabase.LoadAssetAtPath<SceneAsset>(EditorBuildSettings.scenes[0].path);
        EditorSceneManager.playModeStartScene = start;
    }

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        Enabled = !Enabled;
        Apply();
    }

    [MenuItem(MenuPath, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }
}
