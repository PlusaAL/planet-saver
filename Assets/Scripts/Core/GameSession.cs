using UnityEngine;

/// <summary>How the game scene was entered.</summary>
public enum GameStartMode
{
    NewGame,
    ContinueSavedGame,
}

/// <summary>
/// Entry points for starting, continuing and leaving a game. The menus only talk to this class.
/// Continue reads a save slot into <see cref="SaveSystem.PendingLoad"/> and loads the game scene, where
/// <see cref="PauseMenu"/> applies it once the scene has started.
/// </summary>
public static class GameSession
{
    /// <summary>Set before the game scene loads. Defaults to NewGame, so playing SampleScene directly in the Editor still works.</summary>
    public static GameStartMode StartMode { get; private set; } = GameStartMode.NewGame;

    /// <summary>Whether there is a saved game to continue (the main menu's Continue button reads it).</summary>
    public static bool HasSavedGame => SaveSystem.AnySave;

    public static void StartNewGame()
    {
        if (SceneLoader.IsLoading) return;
        NetSession.Leave();
        StartMode = GameStartMode.NewGame;
        SaveSystem.PendingLoad = null;
        SceneLoader.Load(SceneNames.Game);
    }

    /// <summary>Loads the game scene and continues from the save in this slot.</summary>
    public static void ContinueSavedGame(int slot)
    {
        if (SceneLoader.IsLoading) return;
        var data = SaveSystem.Read(slot);
        if (data == null)
        {
            Debug.LogWarning($"[GameSession] Continue requested, but slot {slot + 1} has no readable save.");
            return;
        }
        NetSession.Leave();
        SaveSystem.PendingLoad = data;
        StartMode = GameStartMode.ContinueSavedGame;
        Time.timeScale = 1f;
        SceneLoader.Load(SceneNames.Game);
    }

    public static void ReturnToMainMenu()
    {
        if (SceneLoader.IsLoading) return;
        NetSession.Leave();
        Time.timeScale = 1f;
        SceneLoader.Load(SceneNames.MainMenu);
    }

    /// <summary>Starts a new world and opens it to friends right away (main menu > Multiplayer > New World).</summary>
    public static void HostNewGame()
    {
        if (SceneLoader.IsLoading) return;
        StartNewGame();
        NetSession.PendingHost = true;
    }

    /// <summary>Loads a save and opens it to friends right away (main menu > Multiplayer > Open Saved World).</summary>
    public static void HostSavedGame(int slot)
    {
        if (SceneLoader.IsLoading) return;
        ContinueSavedGame(slot);
        if (SceneLoader.IsLoading) NetSession.PendingHost = true;
    }

    /// <summary>Joins a friend's world: loads the game scene as a guest, then joins with the invite code.</summary>
    public static void JoinGame(string code)
    {
        if (SceneLoader.IsLoading) return;
        StartNewGame();
        NetSession.PendingJoinCode = code;
    }

    /// <summary>Closes the game. In the Editor it stops Play mode instead.</summary>
    public static void QuitGame()
    {
        NetSession.Leave();
        GameSettings.SaveToDisk();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
