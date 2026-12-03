using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Mengatur agar tombol Play (▶) di Unity Editor selalu langsung mulai dari Assets/Scenes/MainMenu.unity
/// (meskipun sedang mengedit Map1_Showcase / Map2_Showcase), lalu kembali ke scene yang diedit saat Stop.
/// Bisa dimatikan/nyalakan kapan saja lewat menu: Tools -> Last Forest -> Selalu Mulai Play dari MainMenu.
/// </summary>
[InitializeOnLoad]
public static class PlayFromMainMenuToggle
{
    private const string MenuPath = "Tools/Last Forest/Selalu Mulai Play dari MainMenu";
    private const string PrefKey = "LF_PlayFromMainMenu_Enabled";
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";

    static PlayFromMainMenuToggle()
    {
        EditorApplication.delayCall += ApplyPlayModeStartScene;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            ApplyPlayModeStartScene();
        }
    }

    private static bool IsEnabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    [MenuItem(MenuPath)]
    private static void TogglePlayFromMainMenu()
    {
        IsEnabled = !IsEnabled;
        ApplyPlayModeStartScene();
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateToggle()
    {
        Menu.SetChecked(MenuPath, IsEnabled);
        return true;
    }

    public static void ApplyPlayModeStartScene()
    {
        if (IsEnabled)
        {
            SceneAsset mainMenuAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuScenePath);
            if (mainMenuAsset != null)
            {
                EditorSceneManager.playModeStartScene = mainMenuAsset;
            }
        }
        else
        {
            EditorSceneManager.playModeStartScene = null;
        }
    }
}
