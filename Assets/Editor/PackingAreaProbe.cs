// 확인용: Recordings/probe_on.txt 가 있으면 컴파일 후 한 번 실행 (씬은 읽기만 하고 저장하지 않음)
// 도시 씬의 Parking Factory 구조와 공장 내부 소품, Tutorial 씬 Plane 주변 펜스를 Recordings/packing_probe2.txt 로 저장
#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
static class PackingAreaProbe
{
    static string Rec => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings"));
    const string CityScene = "Assets/메쉬/도시/Demo City By Versatile Studio/Scenes/demo_city_night.unity";

    static PackingAreaProbe()
    {
        if (!File.Exists(Path.Combine(Rec, "probe_on.txt"))) return;
        EditorApplication.delayCall += Run;
    }

    static string B(Bounds b) => $"c=({b.center.x:F2},{b.center.y:F2},{b.center.z:F2}) s=({b.size.x:F2},{b.size.y:F2},{b.size.z:F2})";
    static bool Bnd(GameObject go, out Bounds b)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        b = default; if (rs.Length == 0) return false;
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return true;
    }
    static bool CBnd(GameObject go, out Bounds b)
    {
        var cs = go.GetComponentsInChildren<Collider>(true);
        b = default; if (cs.Length == 0) return false;
        b = cs[0].bounds; foreach (var c in cs) b.Encapsulate(c.bounds); return true;
    }

    static void Dump(StringBuilder sb, Transform t, int depth, int maxDepth)
    {
        string comps = string.Join(",", t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name));
        Bnd(t.gameObject, out var b);
        sb.AppendLine($"{new string(' ', depth * 2)}{t.name} lpos={t.localPosition} lrotY={t.localEulerAngles.y:F0} {B(b)} [{comps}] act={t.gameObject.activeSelf} kids={t.childCount}");
        if (depth < maxDepth) foreach (Transform c in t) Dump(sb, c, depth + 1, maxDepth);
    }

    static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        string flag = Path.Combine(Rec, "probe_on.txt");
        if (!File.Exists(flag)) return;
        File.Delete(flag);
        var sb = new StringBuilder();

        // Tutorial: Plane, ParcelSet, 펜스/충돌벽 중 Plane 근처
        var plane = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).FirstOrDefault(m => m.name == "Plane");
        if (plane != null)
        {
            Bnd(plane.gameObject, out var pb);
            sb.AppendLine("PLANE " + B(pb));
            var near = new Bounds(pb.center, pb.size + new Vector3(4f, 10f, 4f));
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t == plane.transform || t.GetComponent<Renderer>() == null && t.GetComponent<Collider>() == null) continue;
                bool has = Bnd(t.gameObject, out var b) || CBnd(t.gameObject, out b);
                if (!has || t.childCount > 3) continue;
                if (near.Intersects(b) && !t.IsChildOf(GameObject.Find("ParcelSet")?.transform ?? plane.transform))
                    sb.AppendLine($"NEAR {t.name} parent={t.parent?.name} {B(b)} col={(t.GetComponent<Collider>() != null)} ren={(t.GetComponent<Renderer>() != null)}");
            }
        }
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t.name.StartsWith("Collision Wall") && CBnd(t.gameObject, out var cb)) sb.AppendLine($"CWALL {t.name} {B(cb)}");

        // 도시 씬
        var city = EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Additive);
        try
        {
            foreach (var root in city.GetRootGameObjects())
            {
                if (root.name == "Parking Factory") Dump(sb, root.transform, 0, 3);
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.Contains("공구함") || t.name.Contains("작업대") || t.name.Contains("선반랙") || t.name.Contains("팔레트") || t.name.Contains("드럼통") || t.name.Contains("라바콘") || t.name.Contains("사물함") || t.name.Contains("철골") || t.name.Contains("소화기") || t.name.Contains("종이상자") || t.name.Contains("안전펜스") || t.name.Contains("나무상자"))
                    { Bnd(t.gameObject, out var b); sb.AppendLine($"PROP {t.name} parent={t.parent?.name} {B(b)} rotY={t.eulerAngles.y:F0} prefab={PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)}"); }
            }
        }
        finally { EditorSceneManager.CloseScene(city, true); }

        foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/메쉬/공장", "Assets/메쉬/공장 내부" }))
            sb.AppendLine("PREFAB " + AssetDatabase.GUIDToAssetPath(g));

        File.WriteAllText(Path.Combine(Rec, "packing_probe2.txt"), sb.ToString());
        Debug.Log("[PackingAreaProbe] 완료: Recordings/packing_probe2.txt");
    }
}
#endif
