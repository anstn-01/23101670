// 공장 주문 화면: 빨간 버튼 옆 벽에 붙는 큰 화면. 이번 배송지에 택배를 몇 개 만들어야 하는지와 진행 상황을 보여줍니다.
// - Tools > 택배 배달 > 8. 빨간 버튼 옆에 주문 화면 놓기 로 만들어지고, 위치는 에디터에서 옮길 수 있습니다.
// - 화면 내용은 실행 중에 DeliveryManager 정보를 읽어서 자동으로 바뀝니다. (에디터에선 하늘색 사각형으로 자리만 보임)
// - 맨 아래 줄: 다음 목표(그다음 배송지)에 필요한 택배 개수. 함께 실어 가면 공장에 들르지 않고 이어서 배달할 수 있음
using UnityEngine;

public class FactoryOrderScreen : MonoBehaviour
{
    [Tooltip("화면 크기 (가로, 세로 m)")]
    public Vector2 screenSize = new Vector2(0.9f, 0.56f);
    public DeliveryManager manager;

    TextMesh header, dest, bigCount, list, status, nextGoal;
    bool glowPulse;
    Material frameMat, glowMat;
    static readonly Color Cyan = new Color(0.45f, 0.9f, 1f), Green = new Color(0.4f, 1f, 0.55f), Dim = new Color(0.55f, 0.6f, 0.65f);

    void Start()
    {
        if (manager == null) manager = FindAnyObjectByType<DeliveryManager>();
        Build();
    }

    void Build()
    {
        float w = screenSize.x, h = screenSize.y;
        var shell = Lit(new Color(0.06f, 0.065f, 0.075f), 0.5f, 0.2f);
        glowMat = Unlit(Cyan);
        frameMat = Unlit(new Color(0.02f, 0.05f, 0.08f));

        // 본체(벽걸이 케이스) + 화면 + 빛나는 테두리
        Box("Case", new Vector3(0f, 0f, 0.025f), new Vector3(w + 0.06f, h + 0.06f, 0.04f), shell);
        Box("Screen", new Vector3(0f, 0f, 0.003f), new Vector3(w, h, 0.002f), frameMat);
        Box("GlowTop", new Vector3(0f, h * 0.5f + 0.012f, 0f), new Vector3(w + 0.02f, 0.006f, 0.004f), glowMat);
        Box("GlowBottom", new Vector3(0f, -h * 0.5f - 0.012f, 0f), new Vector3(w + 0.02f, 0.006f, 0.004f), glowMat);
        // 벽 고정 브래킷
        foreach (float s in new[] { -1f, 1f })
            Box("Bracket", new Vector3(s * (w * 0.5f - 0.05f), 0f, 0.05f), new Vector3(0.04f, h * 0.6f, 0.02f), shell);
        // 제목 띠
        Box("HeaderBar", new Vector3(0f, h * 0.5f - 0.045f, 0.001f), new Vector3(w, 0.09f, 0.002f), Unlit(new Color(0.05f, 0.18f, 0.26f)));

        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        float k = w / 0.9f;
        header = Text("Header", font, new Vector3(-w * 0.5f + 0.03f, h * 0.5f - 0.045f, -0.001f), 0.0055f * k, Cyan, TextAnchor.MiddleLeft);
        dest = Text("Dest", font, new Vector3(-w * 0.5f + 0.03f, h * 0.5f - 0.14f, -0.001f), 0.0055f * k, Color.white, TextAnchor.MiddleLeft);
        bigCount = Text("Count", font, new Vector3(-w * 0.5f + 0.03f, -0.04f, -0.001f), 0.0145f * k, Color.white, TextAnchor.MiddleLeft);
        list = Text("List", font, new Vector3(w * 0.02f, 0.07f, -0.001f), 0.0046f * k, Color.white, TextAnchor.UpperLeft);
        status = Text("Status", font, new Vector3(-w * 0.5f + 0.03f, -h * 0.5f + 0.11f, -0.001f), 0.0046f * k, Dim, TextAnchor.MiddleLeft);
        // 맨 아래: 다음 목표 택배 개수 (구분선 + 한 줄)
        Box("NextDivider", new Vector3(0f, -h * 0.5f + 0.078f, 0.001f), new Vector3(w - 0.04f, 0.003f, 0.002f), Unlit(new Color(0.15f, 0.3f, 0.38f)));
        nextGoal = Text("NextGoal", font, new Vector3(-w * 0.5f + 0.03f, -h * 0.5f + 0.042f, -0.001f), 0.0048f * k, Cyan, TextAnchor.MiddleLeft);
        header.text = "택배 주문 현황";
    }

    float nextUpdate;
    void Update()
    {
        if (manager == null || header == null) return;
        // 글자는 0.2초마다만 갱신 (테두리 깜빡임은 매 프레임)
        if (Time.time < nextUpdate) { if (glowPulse) SetGlow(Cyan * (0.7f + 0.3f * Mathf.Sin(Time.time * 3f))); return; }
        nextUpdate = Time.time + 0.2f;
        glowPulse = false;
        var o = manager.GetOrderInfo();
        nextGoal.text = o.phase == DeliveryManager.Phase.Done ? ""
            : o.nextNumber > 0 ? "다음 목표 ▶ " + o.nextNumber + "번 배송지  택배 " + o.nextNeed + "개"
            : "다음 목표 ▶ 없음 (마지막 배송지)";

        if (o.phase == DeliveryManager.Phase.Done)
        {
            dest.text = "오늘 배달 끝!";
            bigCount.text = "완료";
            bigCount.color = Green;
            list.text = "";
            status.text = "모든 배송지에 배달했어요";
            SetGlow(Green);
            return;
        }

        if (o.destNumber == 0)
        {
            // 마지막 배송지까지 끝내고 공장으로 돌아오는 중
            dest.text = "마지막 배송지 배달 완료";
            bigCount.text = "복귀 중";
            bigCount.color = Dim;
            list.text = "";
            status.text = "공장 노란 구역에 차를 세우면 끝!";
            status.color = Dim;
            SetGlow(Dim);
            return;
        }

        dest.text = o.destNumber + "번 배송지   (" + o.step + "/" + o.total + "번째 배달)";
        bigCount.text = "택배 " + o.need + "개";

        if (o.phase == DeliveryManager.Phase.Prepare)
        {
            list.text = Line(o.made, o.need, "상자 꺼내기 (빨간 버튼)") + "\n"
                      + Line(o.sealedCount, o.need, "물건 넣고 포장") + "\n"
                      + Line(o.loaded, o.need, "트럭 짐칸에 싣기");
            bool ready = o.loaded >= o.need;
            bigCount.color = ready ? Green : Color.white;
            status.text = ready ? (o.seated ? "출발!" : "준비 완료! 운전석에 타서 출발하세요") : "필요한 개수만큼 만들어서 트럭에 실어 주세요";
            status.color = ready ? Green : Dim;
            glowPulse = !ready;
            SetGlow(ready ? Green : Cyan * (0.7f + 0.3f * Mathf.Sin(Time.time * 3f)));
        }
        else
        {
            bigCount.color = Dim;
            list.text = o.phase == DeliveryManager.Phase.PlaceParcel ? "배송지에 내려놓는 중\n" + o.placed + " / " + o.need + "개" : "";
            status.text = o.phase == DeliveryManager.Phase.ToFactory ? "배달 완료 · 공장으로 돌아오는 중" : "배달 중...";
            status.color = Dim;
            SetGlow(Dim);
        }
    }

    static string Line(int have, int need, string label)
    {
        int n = Mathf.Min(have, need);
        return (n >= need ? "■ " : "□ ") + label + "  " + n + "/" + need;
    }

    void SetGlow(Color c)
    {
        glowMat.color = c;
        if (glowMat.HasProperty("_BaseColor")) glowMat.SetColor("_BaseColor", c);
    }

    // ---------- 만들기 도우미 ----------
    Transform Box(string name, Vector3 localPos, Vector3 size, Material m)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        b.name = name;
        Destroy(b.GetComponent<Collider>());
        b.GetComponent<MeshRenderer>().sharedMaterial = m;
        b.SetParent(transform, false);
        b.localPosition = localPos;
        b.localScale = size;
        return b;
    }

    TextMesh Text(string name, Font font, Vector3 localPos, float size, Color color, TextAnchor anchor)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        var tm = go.AddComponent<TextMesh>();
        tm.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = CarNavDisplay.TextMaterial(font);
        tm.fontSize = 64;
        tm.characterSize = size;
        tm.anchor = anchor;
        tm.alignment = TextAlignment.Left;
        tm.lineSpacing = 1.15f;
        tm.color = color;
        return tm;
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

    static Material Unlit(Color c)
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        var m = new Material(sh) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        return m;
    }

    void OnDrawGizmos()
    {
        if (Application.isPlaying) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.3f);
        Gizmos.DrawCube(Vector3.zero, new Vector3(screenSize.x, screenSize.y, 0.01f));
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 1f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(screenSize.x, screenSize.y, 0.01f));
    }
}
