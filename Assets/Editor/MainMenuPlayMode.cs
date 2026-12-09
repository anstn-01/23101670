using UnityEditor;
using UnityEditor.SceneManagement;

[InitializeOnLoad]
internal static class MainMenuPlayMode
{
    // Track the scene by GUID so moving it within Assets keeps Play Mode working.
    private const string MainMenuGuid = "ed8a8fbe599c3ab47bb630113a489f92";

    static MainMenuPlayMode()
    {
        EditorApplication.delayCall += SetStartScene;
    }

    private static void SetStartScene()
    {
        var path = AssetDatabase.GUIDToAssetPath(MainMenuGuid);
        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        if (scene != null)
            EditorSceneManager.playModeStartScene = scene;
    }
}
