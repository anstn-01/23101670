// 에디터 메뉴: Tools > 택배 배달
//  1. 배달 시스템 만들기       : DeliverySystem(매니저+내비) + 공장 구역 + 배송지 1~5 구역 생성
//  2. 내비게이션 길 굽기        : 맵 전체 NavMesh 를 구워서 에셋으로 저장 (맵을 바꾸면 다시 굽기)
//  3. 구역 전부 바닥에 붙이기   : 구역들을 바로 아래 도로 높이에 맞춤
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.AI.Navigation;
using UnityEngine.AI;

public static class DeliverySetupEditor
{
    const string Menu = "Tools/택배 배달/";

    [MenuItem(Menu + "1. 배달 시스템 만들기")]
    static void Create()
    {
        var existing = Object.FindFirstObjectByType<DeliveryManager>();
        if (existing != null)
        {
            Selection.activeObject = existing.gameObject;
            EditorUtility.DisplayDialog("택배 배달", "이미 DeliverySystem 이 씬에 있어요.", "확인");
            return;
        }

        var car = Object.FindFirstObjectByType<CarDrive>();
        Vector3 basePos = car != null ? car.transform.position : Vector3.zero;

        var root = new GameObject("DeliverySystem");
        Undo.RegisterCreatedObjectUndo(root, "Create Delivery System");

        var nav = root.AddComponent<DeliveryNavigator>();
        nav.from = car != null ? car.transform : null;

        var mgr = root.AddComponent<DeliveryManager>();
        mgr.car = car;
        mgr.navigator = nav;

        var factory = MakeZone(root.transform, "Zone_Factory", DeliveryZone.Kind.Factory, 0, basePos);
        mgr.factory = factory;

        mgr.destinations = new DeliveryZone[5];
        for (int i = 0; i < 5; i++)
            mgr.destinations[i] = MakeZone(root.transform, "Zone_" + (i + 1), DeliveryZone.Kind.Destination, i + 1,
                basePos + new Vector3(15f * (i + 1), 0f, 0f));

        Selection.activeObject = root;
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("[택배 배달] DeliverySystem 생성 완료. 구역(Zone_1~5)을 건물 앞 도로로 옮긴 뒤 '2. 내비게이션 길 굽기' 를 실행하세요.");
    }

    static DeliveryZone MakeZone(Transform parent, string name, DeliveryZone.Kind kind, int number, Vector3 pos)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create Zone");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var z = go.AddComponent<DeliveryZone>();
        z.kind = kind;
        z.number = number;
        if (kind == DeliveryZone.Kind.Factory) z.size = new Vector2(8f, 12f);
        z.SnapToGround();
        return z;
    }

    // 길 굽기 설정: 턱(인도 경계석)을 못 올라가게 낮게 → 차도 위주로 길이 잡힘
    const float AgentRadius = 1.2f;   // 벽/경계에서 떨어지는 거리
    const float AgentClimb = 0.08f;   // 올라갈 수 있는 턱 높이 (인도 턱보다 낮게)
    const float AgentSlope = 20f;
    const float VoxelSize = 0.3f;

    [MenuItem(Menu + "2. 내비게이션 길 굽기")]
    static void Bake()
    {
        var nav = Object.FindFirstObjectByType<DeliveryNavigator>();
        if (nav == null) { EditorUtility.DisplayDialog("택배 배달", "먼저 '1. 배달 시스템 만들기' 를 실행하세요.", "확인"); return; }

        // 예전 방식(NavMeshSurface)이 붙어 있으면 제거
        var oldSurf = nav.GetComponent<NavMeshSurface>();
        if (oldSurf != null) { oldSurf.RemoveData(); Undo.DestroyObjectImmediate(oldSurf); }

        EditorUtility.DisplayProgressBar("택배 배달", "내비게이션 길 굽는 중... 맵이 크면 조금 걸려요", 0.3f);
        try
        {
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = AgentRadius;
            settings.agentClimb = AgentClimb;
            settings.agentSlope = AgentSlope;
            settings.agentHeight = 2f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = VoxelSize;
            settings.overrideTileSize = true;
            settings.tileSize = 256;

            // 플레이어, 차, 배달 시스템 자체는 제외
            var markups = new List<NavMeshBuildMarkup>();
            void Ignore(Transform t) { if (t != null) markups.Add(new NavMeshBuildMarkup { root = t, ignoreFromBuild = true }); }
            Ignore(nav.transform);
            foreach (var o in Object.FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsSortMode.None)) Ignore(o.transform);
            foreach (var c in Object.FindObjectsByType<CarDrive>(FindObjectsSortMode.None)) Ignore(c.transform);
            var carGo = GameObject.Find("픽업차량"); if (carGo != null) Ignore(carGo.transform);

            var sources = new List<NavMeshBuildSource>();
            int layers = ~((1 << 2) | (1 << 5)); // Ignore Raycast, UI 제외
            UnityEngine.AI.NavMeshBuilder.CollectSources(null, layers, NavMeshCollectGeometry.RenderMeshes, 0, markups, sources);

            // 전체 범위
            Bounds b = new Bounds(Vector3.zero, Vector3.zero); bool has = false;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            b.Expand(10f);

            EditorUtility.DisplayProgressBar("택배 배달", "내비게이션 길 굽는 중... (" + sources.Count + "개 물체)", 0.6f);
            var data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, b, Vector3.zero, Quaternion.identity);
            if (data == null) { Debug.LogError("[택배 배달] 길 굽기 실패"); return; }
            data.name = "DeliveryNavMesh";

            var scene = nav.gameObject.scene;
            string dir = "Assets/Delivery";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets", "Delivery");
            string path = dir + "/NavMesh_" + (string.IsNullOrEmpty(scene.name) ? "Scene" : scene.name) + ".asset";
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(data, path);
            AssetDatabase.SaveAssets();

            Undo.RecordObject(nav, "Bake Delivery NavMesh");
            nav.navData = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            nav.enabled = false; nav.enabled = true; // 에디터에서도 바로 보이게 다시 등록
            EditorUtility.SetDirty(nav);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[택배 배달] 길 굽기 완료 → " + path + " (물체 " + sources.Count + "개)");
        }
        finally { EditorUtility.ClearProgressBar(); }
    }

    // 사용자가 지도에 표시한 위치(건물 앞 도로) — 위에서 본 월드 좌표 (x, z, y축 회전)
    static readonly Vector3[] MapSpots =
    {
        new Vector3(191f, -83.5f, 90f),   // 1번: 오른쪽 위 블록 아래 가운데 도로
        new Vector3(22f, -83.5f, 90f),    // 2번: 가운데 블록 위 도로
        new Vector3(-200f, -177f, 90f),   // 3번: 왼쪽 아래 블록 아래 도로
        new Vector3(-5.5f, 19.8f, 90f),   // 4번: 맨 위 큰 도로
        new Vector3(244f, -125f, 0f),     // 5번: 오른쪽 세로 도로
    };

    [MenuItem(Menu + "4. 구역을 지도 표시 위치로 옮기기")]
    static void PlaceOnMap()
    {
        var mgr = Object.FindFirstObjectByType<DeliveryManager>();
        if (mgr == null) return;
        for (int i = 0; i < mgr.destinations.Length && i < MapSpots.Length; i++)
        {
            var z = mgr.destinations[i]; if (z == null) continue;
            Undo.RecordObject(z.transform, "Place Zone");
            z.transform.rotation = Quaternion.Euler(0f, MapSpots[i].z, 0f);
            z.transform.position = new Vector3(MapSpots[i].x, 6f, MapSpots[i].y);
            z.SnapToGround();
        }
        // 공장 구역: 픽업차량이 서 있는 곳
        var carGo = GameObject.Find("픽업차량");
        if (mgr.factory != null && carGo != null)
        {
            Undo.RecordObject(mgr.factory.transform, "Place Zone");
            mgr.factory.transform.position = carGo.transform.position;
            mgr.factory.transform.rotation = Quaternion.Euler(0f, carGo.transform.eulerAngles.y, 0f);
            mgr.factory.SnapToGround();
        }
        EditorSceneManager.MarkSceneDirty(mgr.gameObject.scene);
    }

    [MenuItem(Menu + "5. 시작 방에 AI 안경 놓기")]
    static void PlaceGlasses()
    {
        var old = Object.FindFirstObjectByType<AIGlasses>();
        if (old != null) { Selection.activeObject = old.gameObject; EditorUtility.DisplayDialog("택배 배달", "AI 안경이 이미 씬에 있어요.", "확인"); return; }

        var origin = Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        Vector3 basePos = origin != null ? origin.transform.position : Vector3.zero;
        Vector3 fwd = origin != null ? Vector3.ProjectOnPlane(origin.transform.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;

        // 받침대 (플레이어 앞 0.8m, 높이 0.9m)
        var stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stand.name = "AI_Glasses_Stand";
        Undo.RegisterCreatedObjectUndo(stand, "AI Glasses");
        stand.transform.position = basePos + fwd * 0.8f + Vector3.up * 0.45f;
        stand.transform.rotation = Quaternion.LookRotation(fwd);
        stand.transform.localScale = new Vector3(0.4f, 0.9f, 0.3f);

        // 안경
        var go = new GameObject("AI_Glasses");
        Undo.RegisterCreatedObjectUndo(go, "AI Glasses");
        go.transform.position = basePos + fwd * 0.8f + Vector3.up * 0.93f;
        go.transform.rotation = Quaternion.LookRotation(-fwd); // 플레이어 쪽을 보게 (잡으면 바로 쓰기 좋게)
        var box = go.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.005f, -0.05f);
        box.size = new Vector3(0.15f, 0.05f, 0.16f);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.1f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var grab = go.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        grab.movementType = UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable.MovementType.VelocityTracking;
        grab.throwOnDetach = false;
        go.AddComponent<AIGlasses>();

        Selection.activeObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("[택배 배달] 시작 방에 AI 안경을 놓았어요. 위치가 마음에 안 들면 AI_Glasses / AI_Glasses_Stand 를 옮기세요.");
    }

    // 시작 방 책상(Desk Lamp Light 아래) 윗면을 찾아 AI 안경을 올려놓음
    [MenuItem(Menu + "6. AI 안경을 책상 위로 옮기기")]
    static void GlassesToDesk()
    {
        var glasses = Object.FindFirstObjectByType<AIGlasses>();
        if (glasses == null) { EditorUtility.DisplayDialog("택배 배달", "먼저 '5. 시작 방에 AI 안경 놓기' 를 실행하세요.", "확인"); return; }
        var lamp = GameObject.Find("Desk Lamp Light");
        var room = GameObject.Find("Room");
        if (lamp == null) { EditorUtility.DisplayDialog("택배 배달", "'Desk Lamp Light' 를 찾지 못했어요.", "확인"); return; }

        // 방 안 메쉬들 (책상이 들어있는 Furniture 등)
        var meshes = new List<MeshFilter>();
        Transform searchRoot = room != null ? room.transform : lamp.transform.parent;
        foreach (var mf in searchRoot.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) meshes.Add(mf);

        Vector3 lp = lamp.transform.position;
        Vector3 roomCenter = room != null ? BoundsOf(room.transform).center : lp;
        Vector3 toCenter = Vector3.ProjectOnPlane(roomCenter - lp, Vector3.up).normalized;
        if (toCenter.sqrMagnitude < 0.01f) toCenter = Vector3.forward;

        // 램프 주변을 아래로 쏴서 램프보다 조금 낮은 평평한 면(책상 윗면) 찾기. 방 가운데 쪽을 우선
        bool found = false; Vector3 best = Vector3.zero; float bestScore = float.MinValue;
        for (int ring = 1; ring <= 4; ring++)
        {
            for (int a = 0; a < 16; a++)
            {
                Vector3 dir = Quaternion.Euler(0f, a * 22.5f, 0f) * toCenter;
                Vector3 from = lp + dir * (0.12f * ring) + Vector3.up * 0.3f;
                if (!RayMeshes(meshes, from, out Vector3 hit, out Vector3 nrm)) continue;
                float drop = lp.y - hit.y;
                if (nrm.y < 0.9f || drop < 0.05f || drop > 0.9f) continue;
                float score = Vector3.Dot(dir, toCenter) * 0.5f - ring * 0.1f - Mathf.Abs(drop - 0.35f);
                if (score > bestScore) { bestScore = score; best = hit; found = true; }
            }
        }
        if (!found) { EditorUtility.DisplayDialog("택배 배달", "책상 윗면을 찾지 못했어요. AI_Glasses 를 직접 옮겨 주세요.", "확인"); return; }

        // 받침대 제거
        var stand = GameObject.Find("AI_Glasses_Stand");
        if (stand != null) Undo.DestroyObjectImmediate(stand);

        // 책상 윗면에 보이지 않는 받침 콜라이더 (책상 메쉬에 콜라이더가 없어도 안경이 떨어지지 않게)
        var old = GameObject.Find("AI_Glasses_DeskTop");
        if (old != null) Undo.DestroyObjectImmediate(old);
        var top = new GameObject("AI_Glasses_DeskTop");
        Undo.RegisterCreatedObjectUndo(top, "Glasses Desk");
        top.transform.position = best - Vector3.up * 0.01f;
        top.transform.rotation = Quaternion.LookRotation(toCenter);
        var bc = top.AddComponent<BoxCollider>();
        bc.size = new Vector3(0.5f, 0.02f, 0.4f);

        Undo.RecordObject(glasses.transform, "Glasses Desk");
        glasses.transform.position = best + Vector3.up * 0.026f;
        glasses.transform.rotation = Quaternion.LookRotation(toCenter); // 앞면이 방 쪽을 보게
        Selection.activeObject = glasses.gameObject;
        EditorSceneManager.MarkSceneDirty(glasses.gameObject.scene);
        Debug.Log("[택배 배달] AI 안경을 책상 위로 옮겼어요: " + best);
    }

    static Bounds BoundsOf(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    // 아래 방향 광선과 메쉬 삼각형 교차 (콜라이더 없이)
    static bool RayMeshes(List<MeshFilter> meshes, Vector3 from, out Vector3 hit, out Vector3 normal)
    {
        hit = normal = Vector3.zero; float bestT = float.MaxValue;
        Vector3 dir = Vector3.down;
        foreach (var mf in meshes)
        {
            var r = mf.GetComponent<Renderer>();
            if (r == null || !r.enabled) continue;
            Bounds b = r.bounds;
            if (from.x < b.min.x || from.x > b.max.x || from.z < b.min.z || from.z > b.max.z || from.y < b.min.y) continue;
            var m = mf.sharedMesh; var v = m.vertices; var tri = m.triangles; var w = mf.transform.localToWorldMatrix;
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 a = w.MultiplyPoint3x4(v[tri[i]]), b1 = w.MultiplyPoint3x4(v[tri[i + 1]]), c = w.MultiplyPoint3x4(v[tri[i + 2]]);
                Vector3 e1 = b1 - a, e2 = c - a, p = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det; Vector3 s = from - a;
                float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float vv = Vector3.Dot(dir, q) * inv; if (vv < 0f || u + vv > 1f) continue;
                float t = Vector3.Dot(e2, q) * inv;
                if (t > 0f && t < bestT)
                {
                    bestT = t; hit = from + dir * t;
                    normal = Vector3.Cross(e1, e2).normalized; if (normal.y < 0f) normal = -normal;
                }
            }
        }
        return bestT < float.MaxValue;
    }

    // 지금 Scene 뷰로 보고 있는 시점 앞에 차량 내비 화면 자리를 둠 (차에 붙어서 같이 움직임)
    [MenuItem(Menu + "7. 내비 화면을 지금 씬 뷰 앞에 두기")]
    static void NavToSceneView()
    {
        var sv = SceneView.lastActiveSceneView;
        var car = GameObject.Find("픽업차량");
        if (sv == null || car == null) { EditorUtility.DisplayDialog("택배 배달", "Scene 뷰나 픽업차량을 찾지 못했어요.", "확인"); return; }
        Transform cam = sv.camera.transform;

        var anchor = car.GetComponentInChildren<CarNavAnchor>(true);
        if (anchor == null)
        {
            var go = new GameObject("CarNavAnchor");
            Undo.RegisterCreatedObjectUndo(go, "Nav Anchor");
            go.transform.SetParent(car.transform, false);
            anchor = go.AddComponent<CarNavAnchor>();
        }
        Undo.RecordObject(anchor.transform, "Nav Anchor");
        // 화면 가운데에서 조금 오른쪽, 눈에서 0.65m 앞. 앞면이 지금 시점을 향하게
        Vector3 pos = cam.position + cam.forward * 0.65f + cam.right * 0.12f;
        anchor.transform.position = pos;
        anchor.transform.rotation = Quaternion.LookRotation(pos - cam.position, cam.up);
        Selection.activeObject = anchor.gameObject;
        EditorSceneManager.MarkSceneDirty(car.scene);
        Debug.Log("[택배 배달] 내비 화면 자리(CarNavAnchor)를 지금 씬 뷰 앞에 두었어요. 옮겨서 조절할 수 있어요.");
    }

    // 빨간 버튼(RedWallButton) 옆 벽에 택배 주문 화면 놓기
    [MenuItem(Menu + "8. 빨간 버튼 옆에 주문 화면 놓기")]
    static void PlaceOrderScreen()
    {
        var btn = Object.FindFirstObjectByType<RedPushButton>();
        if (btn == null) { EditorUtility.DisplayDialog("택배 배달", "빨간 버튼(RedPushButton)을 찾지 못했어요.", "확인"); return; }
        var screen = Object.FindFirstObjectByType<FactoryOrderScreen>();
        if (screen == null)
        {
            var go = new GameObject("OrderScreen");
            Undo.RegisterCreatedObjectUndo(go, "Order Screen");
            screen = go.AddComponent<FactoryOrderScreen>();
        }
        Transform b = btn.transform;
        // 버튼은 벽에서 +forward 쪽(방 안쪽)을 봄. 화면 앞면도 그쪽을 보게 (화면 +Z = 벽 안쪽)
        Vector3 outDir = b.forward;
        Vector3 side = Vector3.Cross(Vector3.up, outDir).normalized;    // 벽을 따라 옆 방향
        Vector3 pos = b.position + side * (screen.screenSize.x * 0.5f + 0.25f) + Vector3.up * 0.12f + outDir * 0.01f;
        // 벽 면에 붙이기 (안쪽에서 벽 쪽으로 쏴서 벽 찾기)
        if (Physics.Raycast(pos + outDir * 0.5f, -outDir, out RaycastHit hit, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            pos = hit.point + outDir * 0.065f;
        Undo.RecordObject(screen.transform, "Order Screen");
        screen.transform.position = pos;
        screen.transform.rotation = Quaternion.LookRotation(-outDir, Vector3.up);
        screen.manager = Object.FindFirstObjectByType<DeliveryManager>();
        Selection.activeObject = screen.gameObject;
        EditorSceneManager.MarkSceneDirty(screen.gameObject.scene);
        Debug.Log("[택배 배달] 빨간 버튼 옆에 주문 화면을 놓았어요. 위치는 OrderScreen 을 옮겨서 조절할 수 있어요.");
    }

    [MenuItem(Menu + "3. 구역 전부 바닥에 붙이기")]
    static void SnapAll()
    {
        foreach (var z in Object.FindObjectsByType<DeliveryZone>(FindObjectsSortMode.None))
        {
            Undo.RecordObject(z.transform, "Snap Zone");
            z.SnapToGround();
        }
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    }
}
