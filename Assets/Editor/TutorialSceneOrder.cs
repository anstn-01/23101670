// 메뉴: Tools > Tutorial > Set Scene Order (메뉴 → 튜토리얼 → 도시)
// 빌드 씬 목록을 0번 MainMenu(게임 시작, 있으면), Tutorial, demo_city_night 순서로 맞춥니다. 다른 씬은 뒤에 그대로 둡니다.
// (Recordings/scene_order_on.txt 가 있으면 컴파일 후 한 번 자동 실행)
#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
static class TutorialSceneOrder
{
    const string Tutorial = "Assets/메쉬/도시/Demo City By Versatile Studio/Scenes/Tutorial.unity";
    const string City = "Assets/메쉬/도시/Demo City By Versatile Studio/Scenes/demo_city_night.unity";
    const string Menu = "Assets/Scenes/MainMenu.unity";
    static string Flag => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "scene_order_on.txt"));

    static TutorialSceneOrder()
    {
        if (!File.Exists(Flag)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Flag)) return;
            File.Delete(Flag);
            Apply();
        };
    }

    [MenuItem("Tools/Tutorial/Set Scene Order (메뉴 → 튜토리얼 → 도시)")]
    static void Apply()
    {
        var paths = (File.Exists(Menu) ? new[] { Menu } : new string[0]).Concat(new[] { Tutorial, City }).ToArray();
        var first = paths.Select(p => new EditorBuildSettingsScene(p, true));
        var rest = EditorBuildSettings.scenes.Where(s => !paths.Contains(s.path));
        EditorBuildSettings.scenes = first.Concat(rest).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("[씬 순서] " + string.Join(" → ", paths.Select(Path.GetFileNameWithoutExtension)));
    }
}
#endif
