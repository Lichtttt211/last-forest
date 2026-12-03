using LastForest;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Otomatis memasang objek trigger exit penutup ("Map2_EndingTrigger") di ujung jalur akhir Map 2
/// (X = 272.5, Y = 3.2, Z = 2.0) dengan font UI The Wildeast SDF.
/// </summary>
[InitializeOnLoad]
public static class SetupMap2EndingTrigger
{
    private const string DonePrefKey = "LastForest_Map2EndingTrigger_v1";
    private const string Map2ScenePath = "Assets/Map2Environment/Map2_Showcase.unity";
    private const string WildeastFontPath = "Assets/Fonts/The Wildeast SDF.asset";

    static SetupMap2EndingTrigger()
    {
        EditorApplication.delayCall += RunOnceIfNeeded;
    }

    private static void RunOnceIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(DonePrefKey, false)) return;

        InstallEndingTrigger();
        EditorPrefs.SetBool(DonePrefKey, true);
    }

    [MenuItem("Tools/Last Forest/Pasang Trigger Ending Map 2 (The End...)")]
    public static void InstallEndingTrigger()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[SetupMap2EndingTrigger] Hentikan Play Mode terlebih dahulu.");
            return;
        }

        Scene existing = SceneManager.GetSceneByPath(Map2ScenePath);
        bool wasAlreadyOpen = existing.IsValid() && existing.isLoaded;
        Scene map2 = wasAlreadyOpen
            ? existing
            : EditorSceneManager.OpenScene(Map2ScenePath, OpenSceneMode.Additive);

        if (!map2.IsValid() || !map2.isLoaded)
        {
            Debug.LogWarning("[SetupMap2EndingTrigger] Gagal membuka Map2_Showcase.unity");
            return;
        }

        GameObject trigGo = null;
        foreach (GameObject root in map2.GetRootGameObjects())
        {
            if (root.name == "Map2_EndingTrigger")
            {
                trigGo = root;
                break;
            }
        }

        if (trigGo == null)
        {
            trigGo = new GameObject("Map2_EndingTrigger");
            SceneManager.MoveGameObjectToScene(trigGo, map2);
        }

        // Tepat di ujung jalur akhir Map 2 (sesuai screenshot posisi Aru ~269.3, 3.2, 2.1 -> trigger di 272.5)
        trigGo.transform.position = new Vector3(272.5f, 3.2f, 2.0f);
        trigGo.transform.rotation = Quaternion.identity;
        trigGo.transform.localScale = Vector3.one;

        BoxCollider box = trigGo.GetComponent<BoxCollider>();
        if (box == null) box = trigGo.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 3.0f, 0f);
        box.size = new Vector3(4.5f, 8.0f, 22.0f);

        Map2EndingTrigger comp = trigGo.GetComponent<Map2EndingTrigger>();
        if (comp == null) comp = trigGo.AddComponent<Map2EndingTrigger>();
        comp.endingMessage = "The End...";
        comp.uiFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(WildeastFontPath);
        comp.fontSize = 96f;
        comp.fadeToBlackDuration = 2.0f;
        comp.delayBeforeText = 0.55f;
        comp.textFadeInDuration = 1.6f;
        comp.holdDuration = 4.0f;
        comp.textFadeOutDuration = 1.2f;
        comp.returnToMainMenuAfterHold = true;
        comp.mainMenuSceneName = "MainMenu";

        EditorUtility.SetDirty(trigGo);
        EditorSceneManager.MarkSceneDirty(map2);
        EditorSceneManager.SaveScene(map2);

        if (!wasAlreadyOpen)
        {
            EditorSceneManager.CloseScene(map2, true);
        }

        Debug.Log("[SetupMap2EndingTrigger] Map2_EndingTrigger ('The End...') terpasang di (272.5, 3.2, 2.0) dengan font The Wildeast SDF.");
    }
}
