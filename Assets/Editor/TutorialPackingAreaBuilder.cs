// 메뉴: Tools > Tutorial > Build Parcel Practice (택배 포장 연습장)
// 지금 열린 Tutorial 씬의 Plane 위에, 운전 연습장 전용 "택배 포장 연습장" 건물을 새로 짓습니다. (공장 건물 아님)
//   - 밝은 벽/지붕, 트랙 쪽으로 7m 열린 입구 (차가 그대로 들어감), 천장 조명
//   - 바닥: 트럭 주차칸(노란 선)
//   - 포장 테이블 2개: 1번 위 = 택배 상자 3종 (컨베이어 상자와 같음: 날개 4장, 물건 넣기, 다 닫으면 테이프 자동 봉인, 짐칸 싣기)
//                     2번 위 = 물건 10종 (슈트 물건과 같음, 손으로 잡기)
//   - 간판: 입구 위 "택배 포장 연습장", 테이블 위 "포장 구역", 주차칸 앞 "적재 구역"
//   - 입구 앞 트랙 펜스 블록 3개를 꺼서(비활성화) 길을 냄. 충돌벽 57 은 입구 양옆만 남게 나눔
// 다시 실행하면 이전에 만든 것(ParcelPractice / ParcelHouse / ParcelSet / PackingArea)을 지우고 새로 만듭니다.
// (Recordings/build_house_on.txt 가 있으면 컴파일 후 한 번 자동 실행)
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

[InitializeOnLoad]
static class TutorialParcelHouseBuilder
{
    const string CityScene = "Assets/메쉬/도시/Demo City By Versatile Studio/Scenes/demo_city_night.unity";
    const string PropDir = "Assets/메쉬/공장 내부";
    const string HouseName = "ParcelPractice", SetName = "ParcelSet";
    const string MatDir = "Assets/메쉬/택배연습장";

    // 입구 앞에서 끌 펜스 블록(트랙 아래쪽 직선 북쪽, z≈-70.17)의 x 위치와 충돌벽
    static readonly float[] GateFenceX = { 87.88f, 90.26f, 92.65f };
    const float FenceZ = -70.17f;
    const string GateWall = "Collision Wall 57";

    static string Rec => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings"));

    static TutorialParcelHouseBuilder()
    {
        if (!File.Exists(Path.Combine(Rec, "build_house_on.txt"))) return;
        EditorApplication.delayCall += () =>
        {
            string flag = Path.Combine(Rec, "build_house_on.txt");
            if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(flag)) return;
            File.Delete(flag);
            Build();
        };
    }

    [MenuItem("Tools/Tutorial/Build Parcel Practice (택배 포장 연습장)")]
    static void Build()
    {
        var scene = SceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        var plane = roots.SelectMany(r => r.GetComponentsInChildren<MeshFilter>(true))
                         .FirstOrDefault(m => m.name == "Plane" && m.sharedMesh != null && m.sharedMesh.name == "Plane");
        if (plane == null) { Debug.LogError("[택배 작업장] 씬에서 Plane 을 못 찾았어요."); return; }
        Bounds pb = plane.GetComponent<Renderer>().bounds;
        float floor = pb.max.y;

        Material boxMat = null, tapeMat = null;
        var oldConv = roots.SelectMany(r => r.GetComponentsInChildren<BoxConveyor>(true)).FirstOrDefault();
        if (oldConv != null) { boxMat = oldConv.boxMaterial; tapeMat = oldConv.tapeMaterial; }
        foreach (var r in roots)
            if (r.name == HouseName || r.name == SetName || r.name == "PackingArea" || r.name == "ParcelHouse") Object.DestroyImmediate(r);

        // 상자 재질이 없으면 도시 씬 컨베이어에서 가져옴 (읽기만)
        if (boxMat == null)
        {
            var city = EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Additive);
            try
            {
                var conv = city.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BoxConveyor>(true)).FirstOrDefault();
                if (conv != null) { boxMat = conv.boxMaterial; tapeMat = conv.tapeMaterial; }
            }
            finally { EditorSceneManager.CloseScene(city, true); }
        }

        // ---------- 새 건물 ----------
        float gx = GateFenceX.Average();          // 입구 가운데 x
        float front = FenceZ + 0.75f;             // 앞벽 (트랙 쪽)
        const float W = 14f, D = 14f, H = 4.5f, Gate = 6.8f, T = 0.25f;
        float x0 = gx - W * 0.5f + 0.8f, x1 = x0 + W;   // 입구를 조금 오른쪽에 둬서 왼쪽(서쪽)에 테이블 자리
        float z0 = front, z1 = front + D;

        var house = new GameObject(HouseName);
        SceneManager.MoveGameObjectToScene(house, scene);
        var root = house.transform;
        var mWall = Mat("벽", new Color(0.86f, 0.9f, 0.95f));
        var mTrim = Mat("포인트", new Color(0.12f, 0.45f, 0.85f));
        var mRoof = Mat("지붕", new Color(0.35f, 0.38f, 0.42f));
        var mFloor = Mat("바닥", new Color(0.62f, 0.64f, 0.66f));
        var mLine = Mat("주차선", new Color(1f, 0.82f, 0.1f));
        var mTable = Mat("테이블 상판", new Color(0.78f, 0.62f, 0.42f));
        var mLeg = Mat("테이블 다리", new Color(0.25f, 0.27f, 0.3f));
        var mSign = Mat("간판", new Color(0.1f, 0.35f, 0.75f));

        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
        Cube(root, "Floor", new Vector3(cx, floor + 0.006f, cz), new Vector3(W, 0.01f, D), mFloor, false);
        Cube(root, "Wall Back", new Vector3(cx, floor + H * 0.5f, z1 - T * 0.5f), new Vector3(W, H, T), mWall, true);
        Cube(root, "Wall West", new Vector3(x0 + T * 0.5f, floor + H * 0.5f, cz), new Vector3(T, H, D), mWall, true);
        Cube(root, "Wall East", new Vector3(x1 - T * 0.5f, floor + H * 0.5f, cz), new Vector3(T, H, D), mWall, true);
        float gl = gx - Gate * 0.5f, gr = gx + Gate * 0.5f;
        Cube(root, "Wall Front L", new Vector3((x0 + gl) * 0.5f, floor + H * 0.5f, z0 + T * 0.5f), new Vector3(gl - x0, H, T), mWall, true);
        Cube(root, "Wall Front R", new Vector3((gr + x1) * 0.5f, floor + H * 0.5f, z0 + T * 0.5f), new Vector3(x1 - gr, H, T), mWall, true);
        Cube(root, "Wall Front Lintel", new Vector3(gx, floor + H - 0.5f, z0 + T * 0.5f), new Vector3(Gate, 1.0f, T), mWall, true);
        Cube(root, "Roof", new Vector3(cx, floor + H + 0.1f, cz), new Vector3(W + 0.4f, 0.2f, D + 0.4f), mRoof, true);
        Cube(root, "Stripe", new Vector3(cx, floor + 1.0f, z0 - 0.01f), new Vector3(W, 0.25f, 0.02f), mTrim, false);
        Cube(root, "Gate Frame L", new Vector3(gl, floor + (H - 0.5f) * 0.5f, z0 - 0.02f), new Vector3(0.2f, H - 0.5f, 0.06f), mTrim, false);
        Cube(root, "Gate Frame R", new Vector3(gr, floor + (H - 0.5f) * 0.5f, z0 - 0.02f), new Vector3(0.2f, H - 0.5f, 0.06f), mTrim, false);

        // 간판
        Cube(root, "Sign Board", new Vector3(gx, floor + H - 0.5f, z0 - 0.05f), new Vector3(Gate - 0.4f, 0.8f, 0.05f), mSign, false);
        Label(root, "Sign Text", "택배 포장 연습장", new Vector3(gx, floor + H - 0.5f, z0 - 0.09f), 0.075f, Color.white, 0f);

        // 천장 조명
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 2; j++)
            {
                var lg = new GameObject("Ceiling Light");
                lg.transform.SetParent(root, false);
                lg.transform.position = new Vector3(Mathf.Lerp(x0, x1, 0.3f + 0.4f * i), floor + H - 0.3f, Mathf.Lerp(z0, z1, 0.3f + 0.4f * j));
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 10f; l.intensity = 3f; l.color = new Color(1f, 0.97f, 0.9f);
                Cube(root, "Lamp", lg.transform.position + Vector3.up * 0.2f, new Vector3(1.2f, 0.06f, 0.3f), Mat("조명", Color.white, true), false);
            }

        // 트럭 주차칸 (입구 정면)
        float pw = 3.4f, pl = 7.2f, pzc = z0 + 1.0f + pl * 0.5f;
        foreach (var (pos, size) in new[] {
            (new Vector3(gx - pw * 0.5f, 0, pzc), new Vector3(0.12f, 0.004f, pl)),
            (new Vector3(gx + pw * 0.5f, 0, pzc), new Vector3(0.12f, 0.004f, pl)),
            (new Vector3(gx, 0, pzc + pl * 0.5f), new Vector3(pw + 0.12f, 0.004f, 0.12f)) })
            Cube(root, "Parking Line", pos + Vector3.up * (floor + 0.014f), size, mLine, false);
        Label(root, "Bay Text", "적재 구역", new Vector3(gx, floor + 0.02f, pzc + pl * 0.5f - 0.8f), 0.06f, new Color(1f, 0.82f, 0.1f), 0f, true);

        // 포장 테이블 2개 (서쪽 벽, 긴 쪽이 남북)
        var tables = new List<Transform>();
        for (int i = 0; i < 2; i++)
        {
            float tz = z0 + 3.2f + i * 3.0f;
            var t = new GameObject(i == 0 ? "PackTable_Boxes" : "PackTable_Items").transform;
            t.SetParent(root, false);
            t.position = new Vector3(x0 + T + 0.65f, floor, tz);
            Cube(t, "Top", t.position + Vector3.up * 0.82f, new Vector3(1.0f, 0.06f, 2.4f), mTable, true);
            foreach (float dx in new[] { -0.42f, 0.42f })
                foreach (float dz in new[] { -1.1f, 1.1f })
                    Cube(t, "Leg", t.position + new Vector3(dx, 0.4f, dz), new Vector3(0.06f, 0.8f, 0.06f), mLeg, false);
            tables.Add(t);
        }
        Cube(root, "Pack Sign Board", new Vector3(x0 + T + 0.02f, floor + 2.3f, z0 + 4.7f), new Vector3(0.04f, 0.6f, 2.6f), mSign, false);
        Label(root, "Pack Sign Text", "포장 구역", new Vector3(x0 + T + 0.05f, floor + 2.3f, z0 + 4.7f), 0.06f, Color.white, -90f);

        // ---------- 입구 길 내기 ----------
        OpenGate();

        // ---------- 택배 상자/물건 ----------
        var set = new GameObject(SetName).transform;
        set.SetParent(root, false);
        var t0 = BoundsOf(tables[0].gameObject, null);
        set.position = new Vector3(t0.center.x, t0.max.y, t0.center.z);
        PlaceParcels(set, tables, boxMat, tapeMat);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = house;
        Debug.Log($"[택배 포장 연습장] 만들었어요. 입구 x={gx:F2}, 건물 x {x0:F1}~{x1:F1}, z {z0:F1}~{z1:F1}");
    }

    // ---------- 입구 ----------
    static void OpenGate()
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.name.StartsWith("Track_Fence_line_type_01_")) continue;
            var r = t.GetComponent<Renderer>(); if (r == null) continue;
            var c = r.bounds.center;
            if (Mathf.Abs(c.z - FenceZ) < 0.3f && GateFenceX.Any(x => Mathf.Abs(c.x - x) < 0.3f))
                t.gameObject.SetActive(false);
        }
        var wall = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == GateWall);
        if (wall == null || !wall.gameObject.activeSelf) return;
        var col = wall.GetComponent<BoxCollider>(); if (col == null) return;
        var wb = col.bounds;
        float gapMin = GateFenceX.Min() - 1.19f, gapMax = GateFenceX.Max() + 1.19f;
        foreach (var (a, b, n) in new[] { (wb.min.x, gapMin, " L"), (gapMax, wb.max.x, " R") })
        {
            if (b - a < 0.1f) continue;
            var g = new GameObject(GateWall + n);
            g.transform.SetParent(wall.parent, false);
            g.transform.position = new Vector3((a + b) * 0.5f, wb.center.y, wb.center.z);
            g.AddComponent<BoxCollider>().size = new Vector3(b - a, wb.size.y, wb.size.z);
        }
        wall.gameObject.SetActive(false);
    }

    // ---------- 상자/물건 ----------
    static void PlaceParcels(Transform set, List<Transform> tables, Material boxMat, Material tapeMat)
    {
        var tmp = new GameObject("~ParcelBuilder");
        var conv = tmp.AddComponent<BoxConveyor>();
        var dropper = tmp.AddComponent<ChuteDropper>();
        conv.boxMaterial = boxMat; conv.tapeMaterial = tapeMat;
        try
        {
            var build = typeof(BoxConveyor).GetMethod("BuildBox", BindingFlags.Instance | BindingFlags.NonPublic);
            var tb = BoundsOf(tables[0].gameObject, null);
            // 상자 깊이(0.34)가 테이블 길이 방향. 열린 날개가 서로 닿지 않게 0.5m 띄움
            float z = tb.min.z + 0.3f;
            for (int i = 0; i < conv.boxTypes.Length; i++)
            {
                Vector3 s = conv.boxTypes[i];
                var box = (Transform)build.Invoke(conv, new object[] { s, null });
                box.name = "CardboardBox";
                box.SetParent(set, true);
                box.rotation = Quaternion.identity;
                z += s.z * 0.5f;
                box.position = new Vector3(tb.center.x, tb.max.y + s.y * 0.5f + 0.005f, z);
                z += s.z * 0.5f + 0.5f;
                var rb = box.GetComponent<Rigidbody>(); rb.isKinematic = false; rb.useGravity = true;
                var grab = box.GetComponent<XRGrabInteractable>();
                if (grab != null) { grab.colliders.Clear(); grab.colliders.AddRange(box.GetComponents<BoxCollider>()); }
            }

            var addGrab = typeof(ChuteDropper).GetMethod("AddGrab", BindingFlags.Static | BindingFlags.NonPublic);
            var ib = BoundsOf(tables[1].gameObject, null);
            for (int i = 0; i < 10; i++)
            {
                var item = dropper.MakeItem(i);
                item.transform.SetParent(set, true);
                item.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                float ix = ib.center.x + (i < 5 ? 0.2f : -0.2f);
                float iz = ib.min.z + 0.3f + (i % 5) * ((ib.size.z - 0.6f) / 4f);
                item.transform.position = new Vector3(ix, ib.max.y + 0.3f, iz);
                var b = BoundsOf(item, null);
                item.transform.position += Vector3.up * (ib.max.y + 0.005f - b.min.y);
                addGrab?.Invoke(null, new object[] { item });
            }
        }
        finally { Object.DestroyImmediate(tmp); }
    }

    // ---------- 도형/재질/글자 ----------
    static Transform Cube(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool collider)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.position = pos;
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g.transform;
    }

    static Material Mat(string name, Color c, bool emissive = false)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/메쉬", "택배연습장");
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, path);
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); else m.color = c;
        if (emissive) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 1.5f); }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Label(Transform parent, string name, string text, Vector3 pos, float size, Color color, float yaw, bool flat = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = flat ? Quaternion.Euler(90f, yaw, 0f) : Quaternion.Euler(0f, yaw, 0f);
        var tm = go.AddComponent<TextMesh>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = font; tm.text = text; tm.fontSize = 64; tm.characterSize = size;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color;
        go.GetComponent<MeshRenderer>().sharedMaterial = CarNavDisplay.TextMaterial(font);
    }

    // ---------- 크기 ----------
    // Renderer.bounds 는 방금 옮긴/돌린 물체에서 바로 갱신되지 않아서, 메쉬 크기를 직접 월드로 변환해 계산
    static Bounds BoundsOf(GameObject go, string skipChild)
    {
        var skip = skipChild != null ? go.transform.Find(skipChild) : null;
        bool any = false; Bounds b = default;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<Renderer>() == null) continue;
            if (skip != null && mf.transform.IsChildOf(skip)) continue;
            var wb = WorldBounds(mf);
            if (!any) { b = wb; any = true; } else b.Encapsulate(wb);
        }
        return any ? b : new Bounds(go.transform.position, Vector3.zero);
    }

    static Bounds WorldBounds(MeshFilter mf)
    {
        var lb = mf.sharedMesh.bounds; var m = mf.transform.localToWorldMatrix;
        var b = new Bounds(m.MultiplyPoint3x4(lb.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            b.Encapsulate(m.MultiplyPoint3x4(c));
        }
        return b;
    }

}
#endif
