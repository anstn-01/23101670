// 픽업차량 앞 헤드라이트 2개(스포트라이트 + 빛나는 렌즈).
// - 차 프리팹(픽업차량 Variant)에 Headlight_L / Headlight_R 자식으로 들어 있음 → 씬에서 위치를 옮기고
//   Light 컴포넌트에서 밝기/색/거리/각도를 직접 편집할 수 있음 (Tools > 택배 배달 > 헤드라이트 프리팹에 넣기 로 생성)
// - 차에 헤드라이트 자식이 없으면, 실행할 때 앞바퀴 위치와 차체 크기로 계산해서 자동으로 만들어 붙임
using UnityEngine;
using UnityEngine.SceneManagement;

public class CarHeadlights : MonoBehaviour
{
    [Tooltip("헤드라이트 켜기")]
    public bool lightsOn = true;
    public Color color = new Color(1f, 0.95f, 0.82f);
    [Header("자동 생성용 기본값 (이미 만들어진 Headlight_L/R 은 각자 Light 컴포넌트 값 사용)")]
    [Tooltip("밝기")]
    public float intensity = 8f;
    [Tooltip("빛이 닿는 거리 (m)")]
    public float range = 45f;
    [Tooltip("빛이 퍼지는 각도")]
    public float spotAngle = 60f;
    [Tooltip("살짝 아래로 비추는 각도")]
    public float tiltDown = 5f;
    [Tooltip("그림자 (VR 성능을 위해 기본은 끔)")]
    public bool castShadows = false;
    [Tooltip("바퀴 중심에서 헤드라이트까지 높이 (바퀴 반지름 배수)")]
    public float heightFromWheel = 1.3f;
    [Tooltip("앞바퀴 간격 대비 좌우 간격")]
    public float widthFromWheels = 0.8f;

    Light[] lights = new Light[0];
    Renderer[] lenses = new Renderer[0];
    Material[] lensOn = new Material[0];
    Material lensOff;
    bool lastOn;
    public const string LeftName = "Headlight_L", RightName = "Headlight_R";

    static bool booted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!booted)
        {
            booted = true;
            SceneManager.sceneLoaded += (s, m) => AttachAll();
        }
        AttachAll();
    }

    static void AttachAll()
    {
        foreach (var seat in Object.FindObjectsByType<CarSeat>(FindObjectsInactive.Exclude))
        {
            Transform car = seat.door != null ? seat.door.transform.parent : seat.transform.parent;
            if (car != null && car.GetComponent<CarHeadlights>() == null)
                car.gameObject.AddComponent<CarHeadlights>();
        }
    }

    void Start()
    {
        if (!FindExisting()) Build(null);
        CacheLenses();
        Apply();
    }

    // 프리팹/씬에 이미 들어 있는 헤드라이트 사용
    bool FindExisting()
    {
        var list = new System.Collections.Generic.List<Light>();
        foreach (var l in GetComponentsInChildren<Light>(true))
            if (l.name == LeftName || l.name == RightName) list.Add(l);
        lights = list.ToArray();
        return lights.Length > 0;
    }

    void CacheLenses()
    {
        var rs = new System.Collections.Generic.List<Renderer>();
        foreach (var l in lights)
            if (l != null) foreach (var r in l.GetComponentsInChildren<Renderer>(true)) rs.Add(r);
        lenses = rs.ToArray();
        lensOn = new Material[lenses.Length];
        for (int i = 0; i < lenses.Length; i++) lensOn[i] = lenses[i].sharedMaterial;
        lensOff = Unlit(new Color(0.35f, 0.35f, 0.33f));
    }

    void Update()
    {
        if (lightsOn != lastOn) Apply();
    }

    /// 헤드라이트 2개를 만들어 차 자식으로 붙임. lensMaterial 이 없으면 실행 중 임시 재질 사용 (에디터 생성 시엔 재질 에셋 전달)
    public bool Build(Material lensMaterial)
    {
        Transform fl = FindChild("FL Tire"), fr = FindChild("FR Tire"), bl = FindChild("BL Tire");
        if (fl == null || fr == null || bl == null)
        {
            Debug.LogWarning("[헤드라이트] " + name + " 에서 바퀴(FL/FR/BL Tire)를 못 찾아서 헤드라이트를 달지 않았어요.");
            return false;
        }

        Vector3 cFL = Center(fl), cFR = Center(fr), cBL = Center(bl);
        Vector3 fwd = Vector3.ProjectOnPlane(cFL - cBL, Vector3.up).normalized;      // 차 앞 방향 (월드)
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 axle = (cFL + cFR) * 0.5f;
        float halfWidth = Mathf.Abs(Vector3.Dot(cFR - cFL, right)) * 0.5f * widthFromWheels;
        var tr = Rend(fl);
        float wheelR = tr != null ? tr.bounds.extents.y : 0.35f;

        // 차체에서 가장 앞쪽 (바퀴 제외)
        float front = Mathf.Max(wheelR, 0.8f);
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.name.Contains("Tire")) continue;
            Bounds b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                front = Mathf.Max(front, Vector3.Dot(mf.transform.TransformPoint(c) - axle, fwd));
            }
        }

        Material lensMat = lensMaterial != null ? lensMaterial : Unlit(color * 1.6f);
        Quaternion aim = Quaternion.AngleAxis(tiltDown, right) * Quaternion.LookRotation(fwd, Vector3.up);
        Vector3 basePos = axle + fwd * front + Vector3.up * wheelR * (heightFromWheel - 1f);

        lights = new Light[2];
        lenses = new Renderer[2];
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            Vector3 p = basePos + right * side * halfWidth;

            var go = new GameObject(i == 0 ? LeftName : RightName);
            go.transform.SetParent(transform, true);
            go.transform.SetPositionAndRotation(p + fwd * 0.05f, aim);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = spotAngle;
            l.innerSpotAngle = spotAngle * 0.5f;
            l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            lights[i] = l;

            // 빛나는 렌즈 (납작한 원판)
            var lens = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lens.name = "Lens";
            DestroyImmediate(lens.GetComponent<Collider>());
            lens.transform.SetParent(go.transform, false);
            lens.transform.SetPositionAndRotation(p + fwd * 0.01f, Quaternion.LookRotation(fwd, Vector3.up));
            SetWorldScale(lens.transform, new Vector3(0.22f, 0.12f, 0.03f));
            var r = lens.GetComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sharedMaterial = lensMat;
            lenses[i] = r;
        }
        return true;
    }

    void Apply()
    {
        lastOn = lightsOn;
        foreach (var l in lights) if (l != null) l.enabled = lightsOn;
        for (int i = 0; i < lenses.Length; i++) if (lenses[i] != null) lenses[i].sharedMaterial = lightsOn ? lensOn[i] : lensOff;
    }

    static void SetWorldScale(Transform t, Vector3 world)
    {
        Vector3 p = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(world.x / Mathf.Max(1e-4f, p.x), world.y / Mathf.Max(1e-4f, p.y), world.z / Mathf.Max(1e-4f, p.z));
    }

    public static Material Unlit(Color c)
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        var m = new Material(sh) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        return m;
    }

    static Renderer Rend(Transform t)
    {
        var r = t.GetComponent<Renderer>();
        if (r == null) r = t.GetComponentInChildren<Renderer>();
        return r;
    }

    static Vector3 Center(Transform t)
    {
        var r = Rend(t);
        return r != null ? r.bounds.center : t.position;
    }

    Transform FindChild(string contains)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name.Contains(contains)) return t;
        return null;
    }
}
