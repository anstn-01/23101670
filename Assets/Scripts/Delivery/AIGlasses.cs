// AI 스마트 안경.
// - 시작 방에 놓여 있고, 손으로 잡아서 얼굴(눈 앞)에 가져다 대면 착용됩니다.
// - 착용하면 눈앞에 AI 안내 UI 가 켜져서 지금 무엇을 해야 하는지 알려줍니다. (DeliveryManager 가 내용을 채움)
// - 안경 모양은 코드로 만든 메쉬입니다 (둥근 테, 반투명 렌즈, 브릿지, 코받침, 경첩, 휘어진 다리, AI 카메라/표시등/디스플레이).
//   이 오브젝트에는 Rigidbody, BoxCollider, XRGrabInteractable 이 필요합니다.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[ExecuteAlways]
public class AIGlasses : MonoBehaviour
{
    [Tooltip("눈(카메라)과 이 거리(m) 안으로 가져오면 착용")]
    public float wearDistance = 0.2f;
    [Tooltip("착용 소리")]
    public bool playSound = true;

    public static bool AnyWorn { get; private set; }
    public static AIGlasses Instance { get; private set; }
    public static event Action OnWorn;

    public bool Worn { get; private set; }

    Transform visual;
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    Material frameMat, metalMat, lensMat, displayMat, ledMat, camGlassMat, padMat;
    XRGrabInteractable grab;
    float glow;

    void OnEnable()
    {
        Instance = this;
        if (Application.isPlaying) AnyWorn = false;
        BuildVisual();
        grab = GetComponent<XRGrabInteractable>();
    }

    void OnDisable() { DestroyVisual(); if (Instance == this) Instance = null; }

    void Update()
    {
        if (!Application.isPlaying || Worn) return;

        // AI 표시등 / 디스플레이가 은은하게 깜빡여서 눈에 띄게
        glow += Time.deltaTime;
        float k = 0.5f + 0.5f * Mathf.Sin(glow * 3f);
        if (ledMat != null) ledMat.SetColor("_EmissionColor", new Color(0.1f, 0.7f, 1f) * (1f + 3f * k));
        if (displayMat != null) displayMat.SetColor("_EmissionColor", new Color(0.1f, 0.55f, 1f) * (0.25f + 0.5f * k));

        var cam = Camera.main;
        if (cam == null) return;
        bool held = grab == null || grab.isSelected;
        if (held && Vector3.Distance(transform.position, cam.transform.position) < wearDistance)
            Wear(cam.transform);
    }

    [ContextMenu("착용 (테스트)")]
    public void WearNow() { if (Camera.main != null) Wear(Camera.main.transform); }

    void Wear(Transform head)
    {
        if (Worn) return;
        Worn = true;
        AnyWorn = true;

        // 손에서 놓고, 안경 오브젝트(메쉬/재질/콜라이더 전부)를 완전히 없앰
        if (grab != null) grab.enabled = false;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (visual != null) visual.gameObject.SetActive(false);

        if (playSound) GameSfx.PlayButton(head.position);
        OnWorn?.Invoke();
        Destroy(gameObject); // OnDisable 에서 만든 메쉬/재질도 정리됨 (착용 상태는 AnyWorn 으로 유지)
    }

    // ================= 모양 =================
    // 좌표: x = 오른쪽, y = 위, z = 앞(렌즈 바깥쪽). 다리는 -z 로 뻗음. 단위 m.
    const float LensHalfW = 0.0265f, LensHalfH = 0.0205f, LensCenterX = 0.0345f, RimWidth = 0.0032f, RimDepth = 0.0055f;
    const int CornerSeg = 10;

    void BuildVisual()
    {
        if (visual != null) return;
        visual = new GameObject("GlassesVisual").transform;
        visual.gameObject.hideFlags = HideFlags.HideAndDontSave;
        visual.SetParent(transform, false);

        frameMat = Lit(new Color(0.06f, 0.065f, 0.075f), 0.75f, 0.15f);
        metalMat = Lit(new Color(0.72f, 0.74f, 0.78f), 0.85f, 1f);
        padMat = Lit(new Color(0.85f, 0.9f, 0.92f), 0.9f, 0f);
        camGlassMat = Lit(new Color(0.01f, 0.01f, 0.015f), 0.98f, 0.2f);
        lensMat = Lit(new Color(0.55f, 0.75f, 0.95f, 0.28f), 0.97f, 0f);
        MakeTransparent(lensMat);
        displayMat = Lit(new Color(0.2f, 0.6f, 1f, 0.35f), 0.95f, 0f);
        MakeTransparent(displayMat);
        displayMat.EnableKeyword("_EMISSION");
        displayMat.SetColor("_EmissionColor", new Color(0.1f, 0.55f, 1f) * 0.5f);
        ledMat = Lit(new Color(0.2f, 0.8f, 1f), 0.9f, 0f);
        ledMat.EnableKeyword("_EMISSION");
        ledMat.SetColor("_EmissionColor", new Color(0.1f, 0.7f, 1f) * 2f);

        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 c = new Vector3(LensCenterX * side, 0f, 0f);

            // 테(림): 위쪽이 두꺼운 브로우 라인
            var outer = LensShape(side, LensHalfW + RimWidth, LensHalfH + RimWidth, 0.0135f, 0.0015f);
            var inner = LensShape(side, LensHalfW, LensHalfH, 0.011f, 0f);
            Add("Rim", RingMesh(outer, inner, c, RimDepth, 0.0012f), frameMat);

            // 렌즈: 살짝 볼록한 반투명 유리
            var lensLoop = LensShape(side, LensHalfW + 0.0006f, LensHalfH + 0.0006f, 0.0115f, 0f);
            Add("Lens", LensMesh(lensLoop, c, 0.0018f, 0.0035f), lensMat);

            // 끝 부분(엔드피스) + 경첩
            float ex = (LensCenterX + LensHalfW + RimWidth) * side;
            Add("EndPiece", TubeMesh(new[]
            {
                new Vector3(ex - 0.002f * side, 0.012f, 0.0f),
                new Vector3(ex + 0.0025f * side, 0.0125f, -0.0015f),
                new Vector3(ex + 0.0045f * side, 0.0125f, -0.0065f),
            }, p => new Vector2(0.0028f, 0.0045f), 12, true), frameMat);
            var hinge = Prim(PrimitiveType.Cylinder, "Hinge", metalMat);
            hinge.localPosition = new Vector3(ex + 0.0045f * side, 0.0125f, -0.0075f);
            hinge.localScale = new Vector3(0.0032f, 0.0045f, 0.0032f);

            // 다리: 앞은 얇고 넓다가 귀 쪽에서 아래로 휘어짐
            float tx = ex + 0.0048f * side;
            var armPts = new List<Vector3>();
            for (int i = 0; i <= 24; i++)
            {
                float t = i / 24f;
                float z = -0.009f - t * 0.128f;
                float y = 0.0125f + 0.002f * Mathf.Sin(t * Mathf.PI);
                float x = tx + side * 0.004f * t; // 바깥으로 살짝 벌어짐
                armPts.Add(new Vector3(x, y, z));
            }
            // 귀걸이 부분 (아래로 휘어짐)
            for (int i = 1; i <= 12; i++)
            {
                float a = i / 12f * 1.25f;
                armPts.Add(new Vector3(tx + side * 0.0042f, 0.0125f - 0.022f * (1f - Mathf.Cos(a)) * 1.1f, -0.137f - 0.024f * Mathf.Sin(a)));
            }
            int armCount = armPts.Count;
            Add("Temple", TubeMesh(armPts.ToArray(), t =>
            {
                // t: 0~1 (앞→끝). 앞은 높이가 크고(배터리/칩 들어가는 부분) 점점 가늘어짐
                float h = Mathf.Lerp(0.0062f, 0.0032f, Mathf.Clamp01(t * 1.6f));
                float w = Mathf.Lerp(0.0026f, 0.0021f, t);
                if (t > 0.85f) { h = Mathf.Lerp(h, 0.0040f, (t - 0.85f) / 0.15f); w = Mathf.Lerp(w, 0.0030f, (t - 0.85f) / 0.15f); }
                return new Vector2(w, h);
            }, 12, true), frameMat);
            // 다리 앞쪽 금속 장식 라인
            var trim = Prim(PrimitiveType.Cube, "TempleTrim", metalMat);
            trim.localPosition = new Vector3(tx + side * 0.0029f, 0.0128f, -0.035f);
            trim.localScale = new Vector3(0.0004f, 0.0012f, 0.03f);

            // 코받침 (투명 실리콘 패드 + 금속 다리)
            Vector3 padArmStart = new Vector3(0.0125f * side, -0.003f, -0.001f);
            Vector3 pad = new Vector3(0.0095f * side, -0.010f, -0.0085f);
            Add("PadArm", TubeMesh(new[] { padArmStart, padArmStart + new Vector3(-0.001f * side, -0.002f, -0.004f), pad + new Vector3(0.001f * side, 0.001f, 0.0015f) },
                p => new Vector2(0.0006f, 0.0006f), 8, true), metalMat);
            var padT = Prim(PrimitiveType.Sphere, "NosePad", padMat);
            padT.localPosition = pad;
            padT.localRotation = Quaternion.Euler(10f, 25f * side, 15f * side);
            padT.localScale = new Vector3(0.0055f, 0.0095f, 0.0025f);
        }

        // 브릿지 (두 렌즈를 잇는 아치)
        var bridgePts = new List<Vector3>();
        float bx = LensCenterX - LensHalfW - RimWidth * 0.5f;
        for (int i = 0; i <= 16; i++)
        {
            float t = i / 16f;
            float x = Mathf.Lerp(-bx, bx, t);
            float y = 0.0105f + 0.0035f * Mathf.Sin(t * Mathf.PI);
            float z = 0.0005f + 0.0015f * Mathf.Sin(t * Mathf.PI);
            bridgePts.Add(new Vector3(x, y, z));
        }
        Add("Bridge", TubeMesh(bridgePts.ToArray(), t => new Vector2(0.0022f, 0.0028f), 12, true), frameMat);
        // 브릿지 위 얇은 보강 바
        var topBar = new List<Vector3>();
        for (int i = 0; i <= 16; i++)
        {
            float t = i / 16f;
            topBar.Add(new Vector3(Mathf.Lerp(-bx, bx, t), 0.0205f + 0.0008f * Mathf.Sin(t * Mathf.PI), 0.001f));
        }
        Add("TopBar", TubeMesh(topBar.ToArray(), t => new Vector2(0.0009f, 0.0009f), 8, true), metalMat);

        // 오른쪽: AI 카메라 모듈 (엔드피스 앞)
        float rx = LensCenterX + LensHalfW + RimWidth;
        Add("CameraHousing", TubeMesh(new[] { new Vector3(rx - 0.0005f, 0.0125f, 0.0005f), new Vector3(rx - 0.0005f, 0.0125f, 0.0055f) },
            t => new Vector2(0.0042f, 0.0042f), 16, true), frameMat);
        var camRing = Prim(PrimitiveType.Cylinder, "CameraRing", metalMat);
        camRing.localPosition = new Vector3(rx - 0.0005f, 0.0125f, 0.0058f);
        camRing.localRotation = Quaternion.Euler(90f, 0f, 0f);
        camRing.localScale = new Vector3(0.0062f, 0.0004f, 0.0062f);
        var camLens = Prim(PrimitiveType.Sphere, "CameraLens", camGlassMat);
        camLens.localPosition = new Vector3(rx - 0.0005f, 0.0125f, 0.0059f);
        camLens.localScale = new Vector3(0.0044f, 0.0044f, 0.0018f);

        // 왼쪽: AI 표시등
        float lx = -(LensCenterX + LensHalfW + RimWidth);
        var led = Prim(PrimitiveType.Sphere, "AILed", ledMat);
        led.localPosition = new Vector3(lx + 0.0005f, 0.0135f, 0.0032f);
        led.localScale = new Vector3(0.0028f, 0.0028f, 0.0016f);

        // 오른쪽 렌즈 위쪽: AI 디스플레이(도광판)
        var disp = Prim(PrimitiveType.Cube, "AIDisplay", displayMat);
        disp.localPosition = new Vector3(LensCenterX + 0.004f, 0.0085f, -0.0004f);
        disp.localScale = new Vector3(0.020f, 0.0085f, 0.0006f);

        // 다리 안쪽 스피커 그릴 (작은 점 3개 정도 느낌의 금속 바)
        foreach (float side in new[] { -1f, 1f })
        {
            float tx = (LensCenterX + LensHalfW + RimWidth + 0.0048f) * side;
            var grill = Prim(PrimitiveType.Cube, "SpeakerGrill", metalMat);
            grill.localPosition = new Vector3(tx - side * 0.0017f, 0.0115f, -0.095f);
            grill.localScale = new Vector3(0.0003f, 0.0022f, 0.012f);
        }
    }

    // 렌즈 모양: 둥근 사각형 + 위쪽이 조금 넓고 바깥 아래가 처지는 웨이페어러 느낌
    // side = -1(왼쪽) / 1(오른쪽), lift = 위쪽 테를 더 두껍게 할 높이
    static List<Vector2> LensShape(float side, float hw, float hh, float r, float lift)
    {
        var pts = new List<Vector2>();
        r = Mathf.Min(r, Mathf.Min(hw, hh) - 0.0005f);
        // 모서리 4개: 오른쪽위, 왼쪽위, 왼쪽아래, 오른쪽아래 (반시계)
        Vector2[] centers = { new Vector2(hw - r, hh - r), new Vector2(-hw + r, hh - r), new Vector2(-hw + r, -hh + r), new Vector2(hw - r, -hh + r) };
        for (int c = 0; c < 4; c++)
        {
            for (int i = 0; i <= CornerSeg; i++)
            {
                float a = (c * 90f + 90f * i / CornerSeg) * Mathf.Deg2Rad;
                Vector2 p = centers[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                // 모양 다듬기
                float u = p.y / hh;                         // -1(아래) ~ 1(위)
                p.x *= 1f + 0.06f * u;                       // 위가 조금 넓게
                float outward = p.x * side;                  // 바깥쪽(+) / 코 쪽(-)
                if (p.y < 0f) p.y -= 0.0022f * Mathf.Clamp01(outward / hw) * (-u); // 바깥 아래 처짐
                if (p.y < 0f && outward < 0f) p.y += 0.0015f * Mathf.Clamp01(-outward / hw) * (-u); // 코 쪽 아래 올림
                if (p.y > 0f) p.y += lift * u;
                pts.Add(new Vector2(p.x * side, p.y));       // 왼쪽 렌즈는 좌우 반전
            }
        }
        return pts;
    }

    // ---------- 메쉬 도우미 ----------
    class MeshB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<int> t = new List<int>();

        // 같은 개수의 두 고리(a, b)를 잇는 띠. expected(i): i 번째 점에서 바깥쪽이어야 할 방향
        public void Strip(IList<Vector3> a, IList<Vector3> b, Func<int, Vector3> expected, bool closed)
        {
            int n = a.Count, start = v.Count;
            for (int i = 0; i < n; i++) v.Add(a[i]);
            for (int i = 0; i < n; i++) v.Add(b[i]);
            // 방향 확인 (첫 사각형)
            Vector3 nrm = Vector3.Cross(b[0] - a[0], a[1 % n] - a[0]);
            bool flip = Vector3.Dot(nrm, expected(0)) < 0f;
            int last = closed ? n : n - 1;
            for (int i = 0; i < last; i++)
            {
                int i0 = start + i, i1 = start + (i + 1) % n, j0 = start + n + i, j1 = start + n + (i + 1) % n;
                if (!flip) { t.Add(i0); t.Add(j0); t.Add(i1); t.Add(i1); t.Add(j0); t.Add(j1); }
                else { t.Add(i0); t.Add(i1); t.Add(j0); t.Add(i1); t.Add(j1); t.Add(j0); }
            }
        }

        // 중심점 + 고리로 부채꼴 면
        public void Fan(Vector3 center, IList<Vector3> loop, Vector3 expected)
        {
            int n = loop.Count, start = v.Count;
            v.Add(center);
            for (int i = 0; i < n; i++) v.Add(loop[i]);
            Vector3 nrm = Vector3.Cross(loop[0] - center, loop[1] - center);
            bool flip = Vector3.Dot(nrm, expected) < 0f;
            for (int i = 0; i < n; i++)
            {
                int a = start + 1 + i, b = start + 1 + (i + 1) % n;
                if (!flip) { t.Add(start); t.Add(a); t.Add(b); } else { t.Add(start); t.Add(b); t.Add(a); }
            }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    // 테: 바깥/안쪽 모양 사이를 두께만큼 채운 고리. bevel = 앞뒤 모서리를 둥글게 깎는 정도
    static Mesh RingMesh(List<Vector2> outer, List<Vector2> inner, Vector3 c, float depth, float bevel)
    {
        var mb = new MeshB();
        int n = outer.Count;
        Vector3 center2 = c;
        Func<List<Vector2>, float, float, List<Vector3>> loop = (shape, z, shrink) =>
        {
            var l = new List<Vector3>(n);
            Vector2 mid = Vector2.zero; foreach (var p in shape) mid += p; mid /= shape.Count;
            foreach (var p in shape)
            {
                Vector2 d = (p - mid).normalized;
                Vector2 q = p + d * shrink;
                l.Add(c + new Vector3(q.x, q.y, z));
            }
            return l;
        };
        float hz = depth * 0.5f;
        // 바깥쪽 면 (앞 모서리 → 옆 → 뒤 모서리, 둥글게)
        var oF = loop(outer, hz, -bevel);
        var oF2 = loop(outer, hz - bevel * 0.4f, -bevel * 0.25f);
        var oM = loop(outer, 0f, 0f);
        var oB2 = loop(outer, -hz + bevel * 0.4f, -bevel * 0.25f);
        var oB = loop(outer, -hz, -bevel);
        var iF = loop(inner, hz, bevel);
        var iF2 = loop(inner, hz - bevel * 0.4f, bevel * 0.25f);
        var iM = loop(inner, 0f, 0f);
        var iB2 = loop(inner, -hz + bevel * 0.4f, bevel * 0.25f);
        var iB = loop(inner, -hz, bevel);

        Func<List<Vector3>, Func<int, Vector3>> outward = l => i => { Vector3 d = l[i] - center2; d.z = 0f; return d; };
        Func<List<Vector3>, Func<int, Vector3>> inward = l => i => { Vector3 d = center2 - l[i]; d.z = 0f; return d; };

        mb.Strip(oF, oF2, i => outward(oF)(i) + Vector3.forward * 0.02f, true);
        mb.Strip(oF2, oM, outward(oM), true);
        mb.Strip(oM, oB2, outward(oM), true);
        mb.Strip(oB2, oB, i => outward(oB)(i) + Vector3.back * 0.02f, true);
        mb.Strip(iF, iF2, i => inward(iF)(i) + Vector3.forward * 0.02f, true);
        mb.Strip(iF2, iM, inward(iM), true);
        mb.Strip(iM, iB2, inward(iM), true);
        mb.Strip(iB2, iB, i => inward(iB)(i) + Vector3.back * 0.02f, true);
        mb.Strip(oF, iF, i => Vector3.forward, true);   // 앞면
        mb.Strip(oB, iB, i => Vector3.back, true);      // 뒷면
        return mb.Build("Rim");
    }

    // 렌즈: 살짝 볼록한 판 (앞/뒤 양면)
    static Mesh LensMesh(List<Vector2> shape, Vector3 c, float thickness, float bulge)
    {
        var mb = new MeshB();
        int rings = 6;
        Vector2 mid = Vector2.zero; foreach (var p in shape) mid += p; mid /= shape.Count;
        foreach (float face in new[] { 1f, -1f })
        {
            var prev = new List<Vector3>();
            for (int r = 1; r <= rings; r++)
            {
                float s = (float)r / rings;
                var cur = new List<Vector3>();
                foreach (var p in shape)
                {
                    Vector2 q = Vector2.Lerp(mid, p, s);
                    float z = face * (thickness * 0.5f + bulge * (1f - s * s) * (face > 0 ? 1f : 0.6f));
                    cur.Add(c + new Vector3(q.x, q.y, z));
                }
                if (r == 1) mb.Fan(c + new Vector3(mid.x, mid.y, face * (thickness * 0.5f + bulge * (face > 0 ? 1f : 0.6f))), cur, Vector3.forward * face);
                else mb.Strip(prev, cur, i => Vector3.forward * face, true);
                prev = cur;
            }
        }
        return mb.Build("Lens");
    }

    // 관(튜브): 경로를 따라 타원 단면. size(t) = (가로 반지름, 세로 반지름), t = 0~1
    static Mesh TubeMesh(Vector3[] path, Func<float, Vector2> size, int seg, bool caps)
    {
        var mb = new MeshB();
        int n = path.Length;
        var loops = new List<List<Vector3>>();
        Vector3 prevSide = Vector3.right;
        for (int i = 0; i < n; i++)
        {
            Vector3 tan = (path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 up = Vector3.up;
            if (Mathf.Abs(Vector3.Dot(tan, up)) > 0.95f) up = Vector3.forward;
            Vector3 side = Vector3.Cross(up, tan).normalized;
            if (Vector3.Dot(side, prevSide) < 0f) side = -side;
            prevSide = side;
            Vector3 nUp = Vector3.Cross(tan, side).normalized;
            if (Vector3.Dot(nUp, Vector3.up) < 0f && Mathf.Abs(tan.y) < 0.95f) nUp = -nUp;
            Vector2 sz = size(n > 1 ? (float)i / (n - 1) : 0f);
            var l = new List<Vector3>(seg);
            for (int k = 0; k < seg; k++)
            {
                float a = k * Mathf.PI * 2f / seg;
                l.Add(path[i] + side * Mathf.Cos(a) * sz.x + nUp * Mathf.Sin(a) * sz.y);
            }
            loops.Add(l);
        }
        for (int i = 0; i < n - 1; i++)
        {
            int ii = i;
            mb.Strip(loops[i], loops[i + 1], k => loops[ii][k] - path[ii], true);
        }
        if (caps)
        {
            mb.Fan(path[0], loops[0], path[0] - path[1]);
            mb.Fan(path[n - 1], loops[n - 1], path[n - 1] - path[n - 2]);
        }
        return mb.Build("Tube");
    }

    // ---------- 오브젝트/재질 ----------
    void Add(string name, Mesh mesh, Material m)
    {
        owned.Add(mesh);
        var go = new GameObject(name);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.transform.SetParent(visual, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = m == lensMat || m == displayMat ? ShadowCastingMode.Off : ShadowCastingMode.On;
    }

    Transform Prim(PrimitiveType type, string name, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.hideFlags = HideFlags.HideAndDontSave;
        var col = go.GetComponent<Collider>();
        if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        go.transform.SetParent(visual, false);
        return go.transform;
    }

    Material Lit(Color color, float smooth, float metallic)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, color = color };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        owned.Add(m);
        return m;
    }

    // URP Lit 을 반투명으로
    static void MakeTransparent(Material m)
    {
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // 양면
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
    }

    void DestroyVisual()
    {
        if (visual != null) { if (Application.isPlaying) Destroy(visual.gameObject); else DestroyImmediate(visual.gameObject); }
        foreach (var o in owned) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        owned.Clear();
        visual = null;
        frameMat = metalMat = lensMat = displayMat = ledMat = camGlassMat = padMat = null;
    }
}
