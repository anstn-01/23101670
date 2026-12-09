// 택배 배달 내비게이션.
// - NavMesh(길 찾기 데이터)로 차 위치 → 목표 구역까지 길을 찾아 도로 위에 하늘색 선으로 그려줍니다.
// - 차 앞 공중에 화살표가 떠서 다음에 꺾을 방향을 가리킵니다.
// - 길 데이터는 에디터 메뉴 Tools > 택배 배달 > 2. 내비게이션 길 굽기 로 굽습니다.
//   (인도 턱을 못 올라가게 구워서 차도 위주로 길이 잡힘)
using UnityEngine;
using UnityEngine.AI;

public class DeliveryNavigator : MonoBehaviour
{
    [Header("연결")]
    [Tooltip("출발 위치 (보통 픽업차량)")]
    public Transform from;
    [Tooltip("목표 위치 (DeliveryManager 가 자동으로 바꿔줌)")]
    public Transform target;
    [Tooltip("구운 길 데이터 (Tools > 택배 배달 > 2. 내비게이션 길 굽기 로 만들어짐)")]
    public NavMeshData navData;

    [Header("길 표시")]
    public Color lineColor = new Color(0.3f, 0.85f, 1f, 0.9f);
    [Tooltip("길 선 두께 (m)")]
    public float lineWidth = 1.2f;
    [Tooltip("길 선을 바닥에서 띄우는 높이 (m)")]
    public float lineHeight = 0.35f;
    [Tooltip("길을 다시 찾는 간격 (초)")]
    public float repathInterval = 0.4f;
    [Tooltip("화살표 높이 (차 기준, m)")]
    public float arrowHeight = 2.0f;
    [Tooltip("화살표를 차 앞쪽으로 띄우는 거리 (m)")]
    public float arrowAhead = 6f;

    public float RemainingDistance { get; private set; }
    public bool HasPath { get; private set; }
    // 지금 찾은 길의 꺾이는 점들 (차량 내비 화면용)
    public Vector3[] Corners => corners;

    LineRenderer line;
    Transform arrow;
    NavMeshPath path;
    float nextRepath;
    Vector3[] corners = new Vector3[0];
    Transform lastTarget;
    Vector3 lastFrom;

    NavMeshDataInstance dataInstance;

    void OnEnable()
    {
        if (navData != null && !dataInstance.valid) dataInstance = NavMesh.AddNavMeshData(navData);
    }

    void OnDisable()
    {
        if (dataInstance.valid) dataInstance.Remove();
    }

    void Start()
    {
        if (navData == null) Debug.LogWarning("[DeliveryNavigator] 길 데이터가 없어요. Tools > 택배 배달 > 2. 내비게이션 길 굽기 를 실행하세요. (그 전까지는 직선으로 안내)");
        path = new NavMeshPath();
        BuildLine();
        BuildArrow();
    }

    void Update()
    {
        bool show = from != null && target != null;
        line.enabled = show;
        arrow.gameObject.SetActive(show);
        if (!show) { HasPath = false; return; }

        if (Time.time >= nextRepath)
        {
            nextRepath = Time.time + repathInterval;
            // 차가 거의 안 움직였고 목표도 그대로면 길을 다시 찾지 않음
            if (target != lastTarget || (from.position - lastFrom).sqrMagnitude > 0.5f * 0.5f || corners.Length == 0)
            {
                lastTarget = target; lastFrom = from.position;
                Repath();
            }
        }
        UpdateArrow();
    }

    void Repath()
    {
        Vector3 a = from.position, b = target.position;
        HasPath = false;
        if (NavMesh.SamplePosition(a, out NavMeshHit ha, 15f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(b, out NavMeshHit hb, 15f, NavMesh.AllAreas) &&
            NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, path) &&
            path.status != NavMeshPathStatus.PathInvalid && path.corners.Length >= 2)
        {
            corners = path.corners;
            HasPath = true;
        }
        else
        {
            corners = new[] { a, b }; // 길을 못 찾으면 직선으로
        }

        RemainingDistance = 0f;
        for (int i = 1; i < corners.Length; i++) RemainingDistance += Vector3.Distance(corners[i - 1], corners[i]);

        line.positionCount = corners.Length;
        for (int i = 0; i < corners.Length; i++) line.SetPosition(i, corners[i] + Vector3.up * lineHeight);
    }

    void UpdateArrow()
    {
        Vector3 p = from.position;
        // 차에서 4m 이상 떨어진 다음 꺾이는 지점을 가리킴
        Vector3 aim = target.position;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 d = corners[i] - p; d.y = 0f;
            if (d.magnitude > 4f) { aim = corners[i]; break; }
        }
        Vector3 dir = aim - p; dir.y = 0f;
        // 운전석에서 앞유리로 보이도록, 가야 할 방향으로 몇 m 앞 공중에 띄움
        Vector3 ahead = dir.sqrMagnitude > 0.01f ? dir.normalized * Mathf.Min(arrowAhead, dir.magnitude) : Vector3.zero;
        arrow.position = p + ahead + Vector3.up * arrowHeight;
        if (dir.sqrMagnitude > 0.01f)
            arrow.rotation = Quaternion.Slerp(arrow.rotation, Quaternion.LookRotation(dir.normalized), 1f - Mathf.Exp(-10f * Time.deltaTime));
        float s = 1f + 0.08f * Mathf.Sin(Time.time * 5f);
        arrow.localScale = new Vector3(s, s, s);
    }

    void BuildLine()
    {
        var go = new GameObject("NavigationLine");
        go.transform.SetParent(transform, false);
        line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.alignment = LineAlignment.TransformZ;   // 바닥에 눕힌 띠 모양
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        line.widthMultiplier = lineWidth;
        line.numCornerVertices = 4;
        line.numCapVertices = 4;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.material = new Material(Shader.Find("Sprites/Default"));
        line.startColor = line.endColor = lineColor;
        line.positionCount = 0;
    }

    // 평평한 화살표 메쉬 (위에서 보이는 모양 + 아래에서도 보이게 양면)
    void BuildArrow()
    {
        var go = new GameObject("NavigationArrow");
        go.transform.SetParent(transform, false);
        arrow = go.transform;

        var m = new Mesh { name = "Arrow" };
        float w = 0.35f, hw = 0.9f, len = 1.4f, head = 1.0f;
        var v = new[]
        {
            new Vector3(-w, 0, -len * 0.5f), new Vector3(w, 0, -len * 0.5f),
            new Vector3(w, 0, len * 0.5f - head * 0.2f), new Vector3(-w, 0, len * 0.5f - head * 0.2f),
            new Vector3(-hw, 0, len * 0.5f - head * 0.2f), new Vector3(hw, 0, len * 0.5f - head * 0.2f),
            new Vector3(0, 0, len * 0.5f + head * 0.8f),
        };
        var t = new[] { 0, 3, 2, 0, 2, 1, 4, 6, 5 };
        var t2 = new int[t.Length * 2];
        for (int i = 0; i < t.Length; i += 3)
        {
            t2[i] = t[i]; t2[i + 1] = t[i + 1]; t2[i + 2] = t[i + 2];
            t2[t.Length + i] = t[i]; t2[t.Length + i + 1] = t[i + 2]; t2[t.Length + i + 2] = t[i + 1];
        }
        m.vertices = v; m.triangles = t2; m.RecalculateNormals(); m.RecalculateBounds();

        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>();
        var mat = new Material(Shader.Find("Sprites/Default")) { color = new Color(lineColor.r, lineColor.g, lineColor.b, 1f) };
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
