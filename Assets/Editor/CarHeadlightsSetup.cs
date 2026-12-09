// 픽업차량 프리팹(픽업차량 Variant)에 헤드라이트 Headlight_L / Headlight_R 를 실제 오브젝트로 넣어 줍니다.
// → 도시/튜토리얼 씬 어디서든 트럭 자식으로 보이고, 위치를 옮기거나 Light 값을 바로 편집할 수 있음
// 메뉴: Tools > 택배 배달 > 헤드라이트 프리팹에 넣기  (이미 있으면 다시 만들지 않음)
using UnityEditor;
using UnityEngine;

public static class CarHeadlightsSetup
{
    const string PrefabPath = "Assets/메쉬/차량/픽업차량 Variant.prefab";
    const string LensMatPath = "Assets/메쉬/차량/Headlight_Lens.mat";

    [MenuItem("Tools/택배 배달/헤드라이트 프리팹에 넣기")]
    public static void AddToPrefab()
    {
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (root == null) { Debug.LogError("[헤드라이트] 프리팹을 못 찾았어요: " + PrefabPath); return; }
        try
        {
            foreach (var l in root.GetComponentsInChildren<Light>(true))
                if (l.name == CarHeadlights.LeftName || l.name == CarHeadlights.RightName)
                {
                    Debug.Log("[헤드라이트] 이미 프리팹에 헤드라이트가 있어요. 씬에서 Headlight_L / Headlight_R 를 선택해서 편집하세요.");
                    return;
                }

            var h = root.GetComponent<CarHeadlights>();
            if (h == null) h = root.AddComponent<CarHeadlights>();
            if (!h.Build(LensMaterial(h.color)))
            {
                Debug.LogError("[헤드라이트] 바퀴를 못 찾아서 만들지 못했어요.");
                return;
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log("[헤드라이트] 픽업차량 Variant 프리팹에 Headlight_L / Headlight_R 를 넣었어요.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static Material LensMaterial(Color c)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(LensMatPath);
        if (m != null) return m;
        m = CarHeadlights.Unlit(c * 1.6f);
        m.name = "Headlight_Lens";
        AssetDatabase.CreateAsset(m, LensMatPath);
        AssetDatabase.SaveAssets();
        return m;
    }
}
