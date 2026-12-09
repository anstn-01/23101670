// 트럭 대시보드 내비게이션 화면. (DeliveryManager 가 실행 중에 자동으로 차에 붙임)
// - 운전대 오른쪽(가운데 대시보드)에 화면이 붙고, 위에서 내려다본 지도가 나옵니다.
// - 지도: 차가 항상 가운데에서 위쪽을 보고(진행 방향이 위), 하늘색 길 / 목표 지점 / 내 차 화살표 표시
// - 화면 위쪽: 목표와 남은 거리, 아래쪽: 지금 할 일
// - 지도용 표시들은 전용 레이어(mapLayer)에 있어서 플레이어 눈에는 안 보이고 내비 화면에만 나옵니다.
using UnityEngine;
using UnityEngine.Rendering.Universal;

public class CarNavDisplay : MonoBehaviour
{
    [Header("연결 (자동)")]
    public DeliveryManager manager;
    public DeliveryNavigator navigator;
    public CarDrive car;

    [Header("화면 위치 (운전대 기준, m)")]
    public float right = 0.34f;
    public float up = 0.20f;
    public float forward = -0.04f;
    public Vector2 screenSize = new Vector2(0.34f, 0.22f);
    [Tooltip("차 아래의 CarNavAnchor 가 있으면 그 위치/방향/크기를 사용 (Tools > 택배 배달 > 7 로 만듦)")]
    public CarNavAnchor anchor;

    [Header("지도")]
    [Tooltip("지도에 보이는 세로 범위의 절반 (m). 클수록 넓게 보임")]
    public float mapRange = 70f;
    [Tooltip("지도 표시 전용 레이어 (플레이어 카메라에는 안 보이게 함)")]
    public int mapLayer = 30;
    public Vector2Int resolution = new Vector2Int(512, 336);

    Camera mapCam;
    RenderTexture rt;
    Transform screenRoot, carIcon, targetIcon;
    LineRenderer mapLine;
    Material targetMat;
    TextMesh titleText, infoText;
    float overlayY, startTime, nextMapRender, nextText;
    DeliveryZone lastTarget;
    [Tooltip("지도를 초당 몇 번 그릴지")]
    public float mapFps = 12f;

    void Start()
    {
        if (car == null) car = GetComponent<CarDrive>();
        startTime = Time.time;
        BuildScreen();
        BuildMap();
        var main = Camera.main;
        if (main != null) main.cullingMask &= ~(1 << mapLayer); // 플레이어 눈에는 지도 표시 숨김
    }

    void OnDestroy()
    {
        if (rt != null) rt.Release();
        if (mapCam != null) Destroy(mapCam.gameObject);
        if (mapLine != null) Destroy(mapLine.gameObject);
        if (carIcon != null) Destroy(carIcon.gameObject);
        if (targetIcon != null) Destroy(targetIcon.gameObject);
    }

    // ---------- 화면 ----------
    void BuildScreen()
    {
        // 차 앞 방향/운전대/눈 위치로 화면 자리 잡기
        Vector3 fwd = car != null ? car.WorldForward : transform.forward;
        Vector3 rightDir = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 wheel = transform.position + fwd * 1f + Vector3.up * 1.2f;
        if (car != null && car.steeringWheel != null)
        {
            var r = car.steeringWheel.GetComponentInChildren<Renderer>();
            wheel = r != null ? r.bounds.center : car.steeringWheel.transform.position;
        }
        Vector3 eye = wheel - fwd * 0.5f + Vector3.up * 0.25f;
        if (car != null && car.seat != null && car.seat.eyePoint != null) eye = car.seat.eyePoint.position;

        Vector3 pos = wheel + rightDir * right + Vector3.up * up + fwd * forward;
        screenRoot = new GameObject("CarNavScreen").transform;
        if (anchor == null) anchor = GetComponentInChildren<CarNavAnchor>(true);
        if (anchor != null)
        {
            // 에디터에서 정해둔 자리 사용
            screenSize = anchor.screenSize;
            screenRoot.SetParent(anchor.transform, false);
            screenRoot.localPosition = Vector3.zero;
            screenRoot.localRotation = Quaternion.identity;
        }
        else
        {
            screenRoot.SetParent(transform, true);
            screenRoot.position = pos;
            screenRoot.rotation = Quaternion.LookRotation(pos - eye, Vector3.up); // 운전자 쪽을 보게
        }

        // 테두리(베젤)
        var bezel = Quad("Bezel", new Vector3(0f, 0f, 0.004f), screenSize + new Vector2(0.02f, 0.02f), Unlit(new Color(0.02f, 0.02f, 0.025f)));
        bezel.SetParent(screenRoot, false);

        // 지도 화면
        rt = new RenderTexture(resolution.x, resolution.y, 16) { name = "NavMapRT" };
        rt.Create();
        var mapMat = Unlit(Color.white);
        if (mapMat.HasProperty("_BaseMap")) mapMat.SetTexture("_BaseMap", rt);
        mapMat.mainTexture = rt;
        Quad("Map", Vector3.zero, screenSize, mapMat).SetParent(screenRoot, false);

        // 위/아래 글자 띠
        float h = screenSize.y, w = screenSize.x;
        float kb = w / 0.26f;
        Quad("TopBar", new Vector3(0f, h * 0.5f - 0.016f * kb, -0.001f), new Vector2(w, 0.032f * kb), Unlit(new Color(0f, 0f, 0f, 0.75f), true)).SetParent(screenRoot, false);
        Quad("BottomBar", new Vector3(0f, -h * 0.5f + 0.014f * kb, -0.001f), new Vector2(w, 0.028f * kb), Unlit(new Color(0f, 0f, 0f, 0.75f), true)).SetParent(screenRoot, false);

        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        float k = w / 0.26f; // 화면 크기에 맞춰 글자도 키움
        titleText = Text("Title", font, new Vector3(-w * 0.5f + 0.008f * k, h * 0.5f - 0.016f * k, -0.002f), 0.0019f * k, new Color(0.55f, 0.92f, 1f));
        infoText = Text("Info", font, new Vector3(-w * 0.5f + 0.008f * k, -h * 0.5f + 0.014f * k, -0.002f), 0.0017f * k, Color.white);

        BuildHousing(w, h);
    }

    // ---------- 내비 본체 + 거치대 (차 대시보드에 붙어 있는 느낌) ----------
    void BuildHousing(float w, float h)
    {
        var shell = Lit(new Color(0.07f, 0.075f, 0.085f), 0.55f, 0.2f);
        var metal = Lit(new Color(0.55f, 0.57f, 0.6f), 0.8f, 0.9f);
        var rubber = Lit(new Color(0.03f, 0.03f, 0.035f), 0.2f, 0f);
        var ledOn = Lit(new Color(0.2f, 0.9f, 0.4f), 0.5f, 0f);
        ledOn.EnableKeyword("_EMISSION"); ledOn.SetColor("_EmissionColor", new Color(0.2f, 1f, 0.4f) * 1.5f);

        // 본체 (화면 뒤 케이스) — 화면보다 조금 크고 두께가 있음, 뒤쪽은 좁아지는 모양
        Box("Housing", new Vector3(0f, 0f, 0.016f), new Vector3(w + 0.028f, h + 0.03f, 0.024f), shell);
        Box("HousingBack", new Vector3(0f, -0.004f, 0.034f), new Vector3(w * 0.78f, h * 0.72f, 0.016f), shell);
        Box("HousingBackCap", new Vector3(0f, -0.006f, 0.045f), new Vector3(w * 0.42f, h * 0.4f, 0.01f), shell);
        // 테두리 윗면 얇은 금속 라인
        Box("TopTrim", new Vector3(0f, h * 0.5f + 0.0145f, 0.006f), new Vector3(w + 0.02f, 0.002f, 0.008f), metal);
        // 아래 테두리 버튼 3개 + 전원 표시등
        for (int i = -1; i <= 1; i++)
            Box("Button", new Vector3(i * 0.03f, -h * 0.5f - 0.0085f, -0.002f), new Vector3(0.018f, 0.006f, 0.004f), rubber);
        Box("PowerLed", new Vector3(w * 0.5f - 0.004f, -h * 0.5f - 0.0085f, -0.001f), new Vector3(0.004f, 0.004f, 0.002f), ledOn);
        // 옆면 통풍구 느낌의 홈
        foreach (float s in new[] { -1f, 1f })
            for (int i = 0; i < 4; i++)
                Box("Vent", new Vector3(s * (w * 0.5f + 0.0142f), -0.03f + i * 0.02f, 0.018f), new Vector3(0.001f, 0.004f, 0.016f), rubber);

        // 거치대: 본체 뒤 볼 조인트 → 기둥 → 대시보드 바닥판
        Vector3 joint = screenRoot.TransformPoint(new Vector3(0f, -h * 0.15f, 0.052f));
        Vector3 floor = FindDashboard(joint, out Vector3 floorNormal);
        var ball = Sphere("MountBall", joint, 0.028f, metal);
        ball.SetParent(screenRoot, true);
        Rod("MountArm", joint, floor, 0.011f, shell);
        // 바닥판 (대시보드 면에 붙음)
        var plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
        plate.name = "MountBase";
        Destroy(plate.GetComponent<Collider>());
        plate.GetComponent<MeshRenderer>().sharedMaterial = rubber;
        plate.SetParent(screenRoot, true);
        plate.position = floor + floorNormal * 0.004f;
        plate.rotation = Quaternion.FromToRotation(Vector3.up, floorNormal);
        plate.localScale = new Vector3(0.07f, 0.004f, 0.07f);
        var plateRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
        plateRing.name = "MountBaseRing";
        Destroy(plateRing.GetComponent<Collider>());
        plateRing.GetComponent<MeshRenderer>().sharedMaterial = metal;
        plateRing.SetParent(screenRoot, true);
        plateRing.position = floor + floorNormal * 0.009f;
        plateRing.rotation = plate.rotation;
        plateRing.localScale = new Vector3(0.03f, 0.004f, 0.03f);
    }

    // 본체 뒤에서 아래/앞쪽으로 차의 대시보드 면 찾기 (못 찾으면 15cm 아래)
    Vector3 FindDashboard(Vector3 from, out Vector3 normal)
    {
        Vector3[] dirs = { Vector3.down, -screenRoot.up, (screenRoot.forward - Vector3.up).normalized, screenRoot.forward };
        float best = float.MaxValue; Vector3 point = from + Vector3.down * 0.15f; normal = Vector3.up;
        foreach (var d in dirs)
        {
            foreach (var hit in Physics.RaycastAll(from, d, 0.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(transform)) continue;   // 차 자신의 면만
                if (hit.distance < 0.02f || hit.distance >= best) continue;
                best = hit.distance; point = hit.point; normal = hit.normal;
            }
        }
        return point;
    }

    Transform Box(string name, Vector3 localPos, Vector3 size, Material m)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        b.name = name;
        Destroy(b.GetComponent<Collider>());
        b.GetComponent<MeshRenderer>().sharedMaterial = m;
        b.SetParent(screenRoot, false);
        b.localPosition = localPos;
        b.localScale = size;
        return b;
    }

    Transform Sphere(string name, Vector3 worldPos, float d, Material m)
    {
        var s = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
        s.name = name;
        Destroy(s.GetComponent<Collider>());
        s.GetComponent<MeshRenderer>().sharedMaterial = m;
        s.position = worldPos;
        s.localScale = Vector3.one * d;
        return s;
    }

    void Rod(string name, Vector3 a, Vector3 b, float radius, Material m)
    {
        var r = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
        r.name = name;
        Destroy(r.GetComponent<Collider>());
        r.GetComponent<MeshRenderer>().sharedMaterial = m;
        r.SetParent(screenRoot, true);
        Vector3 d = b - a;
        r.position = (a + b) * 0.5f;
        r.rotation = Quaternion.FromToRotation(Vector3.up, d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.down);
        r.localScale = Vector3.one; // 부모 스케일 영향 제거 후 다시 설정
        Vector3 ls = r.lossyScale;
        r.localScale = new Vector3(radius * 2f / ls.x, d.magnitude * 0.5f / ls.y, radius * 2f / ls.z);
    }

    static Material Lit(Color c, float smooth, float metallic)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        return m;
    }

    Transform Quad(string name, Vector3 localPos, Vector2 size, Material m)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        q.transform.SetParent(screenRoot, false);
        q.transform.localPosition = localPos;
        q.transform.localScale = new Vector3(size.x, size.y, 1f);
        return q.transform;
    }

    // 글자가 내비 본체/차체 뒤로 비쳐 보이지 않도록 깊이 검사하는 글자 재질
    static Material textMat;
    public static Material TextMaterial(Font font)
    {
        if (textMat != null) return textMat;
        var sh = Shader.Find("Delivery/TextDepth");
        if (sh == null) return font.material;
        textMat = new Material(sh) { mainTexture = font.material.mainTexture };
        Font.textureRebuilt += f => { if (f == font && textMat != null) textMat.mainTexture = f.material.mainTexture; };
        return textMat;
    }

    TextMesh Text(string name, Font font, Vector3 localPos, float size, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(screenRoot, false);
        go.transform.localPosition = localPos;
        var tm = go.AddComponent<TextMesh>();
        tm.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = TextMaterial(font);
        tm.fontSize = 64;
        tm.characterSize = size;
        tm.anchor = TextAnchor.MiddleLeft;
        tm.alignment = TextAlignment.Left;
        tm.color = color;
        return tm;
    }

    static Material Unlit(Color c, bool transparent = false)
    {
        Shader sh = transparent ? Shader.Find("Sprites/Default") : Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Texture");
        var m = new Material(sh);
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        return m;
    }

    // ---------- 지도 ----------
    void BuildMap()
    {
        var go = new GameObject("NavMapCamera");
        mapCam = go.AddComponent<Camera>();
        mapCam.orthographic = true;
        mapCam.orthographicSize = mapRange;
        mapCam.targetTexture = rt;
        // targetTexture 가 있는 카메라는 URP에서 VR 눈에 그려지지 않음 (stereoTargetEye 는 내장 렌더러 전용이라 쓰지 않음)
        mapCam.clearFlags = CameraClearFlags.SolidColor;
        mapCam.backgroundColor = new Color(0.05f, 0.07f, 0.1f);
        mapCam.cullingMask = ~((1 << 2) | (1 << 5));           // 플레이어(Ignore Raycast), UI 제외
        mapCam.nearClipPlane = 1f;
        mapCam.farClipPlane = 200f;
        mapCam.useOcclusionCulling = false;
        mapCam.depth = -10;
        var data = mapCam.GetUniversalAdditionalCameraData();
        if (data != null) { data.renderShadows = false; data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None; }

        // 지도용 길 (넓은 하늘색 띠)
        var lg = new GameObject("NavMapRoute");
        lg.layer = mapLayer;
        lg.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        mapLine = lg.AddComponent<LineRenderer>();
        mapLine.useWorldSpace = true;
        mapLine.alignment = LineAlignment.TransformZ;
        mapLine.widthMultiplier = 4.5f;
        mapLine.numCornerVertices = 4;
        mapLine.numCapVertices = 4;
        mapLine.material = new Material(Shader.Find("Sprites/Default"));
        mapLine.startColor = mapLine.endColor = new Color(0.25f, 0.85f, 1f, 1f);
        mapLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // 내 차 화살표
        carIcon = new GameObject("NavMapCar").transform;
        carIcon.gameObject.layer = mapLayer;
        carIcon.gameObject.AddComponent<MeshFilter>().sharedMesh = ArrowMesh();
        var cr = carIcon.gameObject.AddComponent<MeshRenderer>();
        cr.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(1f, 0.85f, 0.2f) };
        carIcon.localScale = Vector3.one * 7f;

        // 목표 지점 (동그란 표시)
        targetIcon = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
        targetIcon.name = "NavMapTarget";
        Destroy(targetIcon.GetComponent<Collider>());
        targetIcon.gameObject.layer = mapLayer;
        targetMat = new Material(Shader.Find("Sprites/Default"));
        targetIcon.GetComponent<MeshRenderer>().sharedMaterial = targetMat;
        targetIcon.localScale = new Vector3(10f, 0.1f, 10f);
    }

    static Mesh ArrowMesh()
    {
        var m = new Mesh { name = "NavArrow" };
        m.vertices = new[] { new Vector3(0f, 0f, 0.7f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0f, 0f, -0.2f), new Vector3(-0.5f, 0f, -0.5f) };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    void LateUpdate()
    {
        if (car == null || mapCam == null) return;
        Vector3 p = car.transform.position;
        Vector3 fwd = car.WorldForward;
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        overlayY = p.y + 60f;  // 지도 표시는 건물보다 높이 띄움 (위에서만 보니까 높이는 상관없음)

        // 위에서 내려다보는 카메라, 진행 방향이 화면 위쪽
        mapCam.transform.position = new Vector3(p.x, p.y + 150f, p.z) + fwd * (mapRange * 0.35f);
        mapCam.transform.rotation = Quaternion.LookRotation(Vector3.down, fwd);
        mapCam.orthographicSize = mapRange;

        bool seated = car.seat == null || car.seat.IsSeated;
        // 지도는 초당 약 12번만 그림 (매 프레임 도시 전체를 한 번 더 그리면 VR 에서 끊김)
        bool wantMap = seated || Time.time < startTime + 1f;
        mapCam.enabled = wantMap && Time.unscaledTime >= nextMapRender;
        if (mapCam.enabled) nextMapRender = Time.unscaledTime + 1f / mapFps;

        carIcon.position = new Vector3(p.x, overlayY + 2f, p.z);
        carIcon.rotation = Quaternion.LookRotation(fwd, Vector3.up);

        // 길 / 목표 (글자는 0.25초마다만 갱신 → 매 프레임 문자열 생성 줄임)
        DeliveryZone target = lastTarget;
        if (Time.unscaledTime >= nextText)
        {
            nextText = Time.unscaledTime + 0.25f;
            string title = "", info = "";
            if (manager != null) manager.GetNavText(out title, out info, out target);
            if (titleText.text != title) titleText.text = title;
            if (infoText.text != info) infoText.text = info;
            lastTarget = target;
        }

        var corners = navigator != null && navigator.target != null ? navigator.Corners : null;
        if (corners != null && corners.Length >= 2)
        {
            mapLine.enabled = true;
            mapLine.positionCount = corners.Length;
            for (int i = 0; i < corners.Length; i++) mapLine.SetPosition(i, new Vector3(corners[i].x, overlayY, corners[i].z));
        }
        else mapLine.enabled = false;

        if (target != null)
        {
            targetIcon.gameObject.SetActive(true);
            Vector3 t = target.transform.position;
            targetIcon.position = new Vector3(t.x, overlayY + 1f, t.z);
            bool factory = target.kind == DeliveryZone.Kind.Factory;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 5f);
            targetMat.color = (factory ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.35f)) * pulse;
            targetIcon.localScale = new Vector3(10f, 0.1f, 10f) * (0.9f + 0.1f * pulse);
        }
        else targetIcon.gameObject.SetActive(false);
    }
}
