// 메뉴: Tools > Tutorial > Build Main Menu (시작 메뉴 씬)
// Assets/Scenes/MainMenu.unity 를 만들고, 빌드 씬 목록을 0번 MainMenu → Tutorial → demo_city_night 로 맞춥니다.
//   - 플레이어: Tutorial 씬의 XR Origin (XR Rig) 을 그대로 복사
//   - 바닥, 조명, 손이 닿는 정면 0.6m 에 메뉴판 (제목 + "시작하기" / "연습하기" 버튼)
//     버튼: 컨트롤러 끝으로 건드리면 눌림(Poke), 멀리서 가리키고 트리거/그립도 됨
// 지금 열려 있는 씬은 건드리지 않습니다. 다시 실행하면 MainMenu 씬을 새로 만듭니다.
// (Recordings/main_menu_on.txt 가 있으면 컴파일 후 한 번 자동 실행)
#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[InitializeOnLoad]
static class MainMenuBuilder
{
    const string MenuPath = "Assets/Scenes/MainMenu.unity";
    const string TutorialPath = "Assets/메쉬/도시/Demo City By Versatile Studio/Scenes/Tutorial.unity";
    const string CityPath = "Assets/메쉬/도시/Demo City By Versatile Studio/Scenes/demo_city_night.unity";
    const string MatDir = "Assets/메쉬/택배연습장";
    static string Flag => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "main_menu_on.txt"));

    static MainMenuBuilder()
    {
        if (!File.Exists(Flag)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Flag)) return;
            File.Delete(Flag);
            Build();
        };
    }

    [MenuItem("Tools/Tutorial/Build Main Menu (시작 메뉴 씬)")]
    static void Build()
    {
        if (SceneManager.GetActiveScene().path == MenuPath) EditorSceneManager.OpenScene(TutorialPath, OpenSceneMode.Single);   // 열린 메뉴 씬을 새로 만들기 위해 잠시 닫음
        var active = SceneManager.GetActiveScene();
        // XR Origin 원본: 열려 있는 Tutorial 씬, 아니면 잠깐 열어서
        Scene tut = SceneManager.GetSceneByPath(TutorialPath);
        bool openedTut = false;
        if (!tut.isLoaded) { tut = EditorSceneManager.OpenScene(TutorialPath, OpenSceneMode.Additive); openedTut = true; }
        var rigSrc = tut.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("XR Origin"));
        if (rigSrc == null) { Debug.LogError("[메뉴] Tutorial 씬에서 XR Origin 을 못 찾았어요."); if (openedTut) EditorSceneManager.CloseScene(tut, true); return; }

        var menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            var rig = Object.Instantiate(rigSrc);
            rig.name = rigSrc.name;
            SceneManager.MoveGameObjectToScene(rig, menu);
            rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var sun = new GameObject("Directional Light");
            SceneManager.MoveGameObjectToScene(sun, menu);
            var l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.2f;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            SceneManager.MoveGameObjectToScene(floor, menu);
            floor.transform.localScale = new Vector3(3f, 1f, 3f);
            floor.GetComponent<Renderer>().sharedMaterial = Mat("메뉴 바닥", new Color(0.55f, 0.58f, 0.62f));

            // 메뉴판 (플레이어 정면 0.6m, 손이 닿는 높이. 원래 크기의 절반)
            var root = new GameObject("Menu");
            SceneManager.MoveGameObjectToScene(root, menu);
            root.transform.position = new Vector3(0f, 0.55f, 0.6f);
            root.transform.localScale = Vector3.one * 0.5f;
            var t = root.transform;
            Box(t, "Board", new Vector3(0f, 1.5f, 0.06f), new Vector3(1.6f, 1.35f, 0.04f), Mat("메뉴판", new Color(0.06f, 0.1f, 0.16f)), false);
            Text(t, "Title", "택배 배달 VR", new Vector3(0f, 2.0f, 0f), 0.02f, Color.white);
            Text(t, "SubTitle", "무엇을 할까요?", new Vector3(0f, 1.83f, 0f), 0.009f, new Color(0.75f, 0.85f, 0.95f));

            var btnMat = Mat("메뉴 버튼", new Color(0.12f, 0.45f, 0.85f));
            var start = Button(t, "StartButton", "시작하기", "도시에서 바로 택배 배달", new Vector3(0f, 1.55f, 0f), btnMat);
            var practice = Button(t, "PracticeButton", "연습하기", "운전·포장 연습 (튜토리얼)", new Vector3(0f, 1.2f, 0f), btnMat);
            var status = Text(t, "Help", "컨트롤러 끝으로 버튼을 건드리세요\n(멀리서 가리키고 트리거도 OK, 키보드 1: 시작하기 / 2: 연습하기)", new Vector3(0f, 0.95f, 0f), 0.0055f, new Color(1f, 0.85f, 0.2f));

            var mm = root.AddComponent<MainMenu>();
            mm.startButton = start; mm.practiceButton = practice; mm.status = status;

            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            EditorSceneManager.SaveScene(menu, MenuPath);
        }
        finally
        {
            EditorSceneManager.CloseScene(menu, true);
            if (openedTut) EditorSceneManager.CloseScene(tut, true);
            if (active.IsValid()) SceneManager.SetActiveScene(active);
        }

        var first = new[] {
            new EditorBuildSettingsScene(MenuPath, true),
            new EditorBuildSettingsScene(TutorialPath, true),
            new EditorBuildSettingsScene(CityPath, true) };
        var keep = first.Select(s => s.path).ToArray();
        EditorBuildSettings.scenes = first.Concat(EditorBuildSettings.scenes.Where(s => !keep.Contains(s.path))).ToArray();
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(MenuPath, OpenSceneMode.Single);
        Debug.Log("[메뉴] MainMenu 씬을 만들었어요. 빌드 순서: 0 MainMenu → 1 Tutorial → 2 demo_city_night");
    }

    static Transform Button(Transform parent, string name, string label, string sub, Vector3 pos, Material m)
    {
        var b = Box(parent, name, pos, new Vector3(1.1f, 0.27f, 0.06f), m, true);
        b.gameObject.AddComponent<XRSimpleInteractable>();
        // 손가락(Poke Interactor)으로 누르기. 어느 방향에서 건드려도 눌리게 각도 제한 끔
        var poke = b.gameObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.Filtering.XRPokeFilter>();
        var so = new SerializedObject(poke);
        var angle = so.FindProperty("m_PokeConfiguration.m_ConstantValue.m_EnablePokeAngleThreshold");
        if (angle != null) { angle.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
        Text(b, "Label", label, new Vector3(0f, 0.035f, -0.5f), 0.015f, Color.white, true);
        Text(b, "Sub", sub, new Vector3(0f, -0.06f, -0.5f), 0.007f, new Color(0.85f, 0.92f, 1f), true);
        return b;
    }

    static Transform Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material m, bool collider)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g.transform;
    }

    // 글자. onScaled = 크기가 늘어난 버튼(Cube) 안에 붙일 때: 부모 크기를 상쇄
    static TextMesh Text(Transform parent, string name, string text, Vector3 localPos, float size, Color color, bool onScaled = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos + new Vector3(0f, 0f, onScaled ? -0.02f : -0.005f);
        if (onScaled)
        {
            var s = parent.localScale;
            go.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            go.transform.localPosition = new Vector3(localPos.x, localPos.y / s.y, -0.5f - 0.02f / s.z);
        }
        var tm = go.AddComponent<TextMesh>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = font; tm.text = text; tm.fontSize = 64; tm.characterSize = size;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color;
        go.GetComponent<MeshRenderer>().sharedMaterial = CarNavDisplay.TextMaterial(font);
        return tm;
    }

    static Material Mat(string name, Color c)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/메쉬", "택배연습장");
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); AssetDatabase.CreateAsset(m, path); }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); else m.color = c;
        EditorUtility.SetDirty(m);
        return m;
    }
}
#endif
