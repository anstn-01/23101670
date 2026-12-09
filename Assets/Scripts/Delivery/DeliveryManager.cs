// 택배 배달 순서 진행 + AI 안경 안내 UI.
// 공장 준비(포장 → 트럭에 싣기 → 운전석 탑승) → 1번 배송지 도착 → 택배를 구역 바닥에 내려놓기
//   → 트럭에 다음 배송지 개수만큼 택배가 남아 있으면 공장에 들르지 않고 바로 2번으로
//   → 모자라면 공장 복귀 → 준비 → 2번 → … → 5번 → 공장 → 완료
// - 공장에서 택배를 여러 배송지 몫만큼 한꺼번에 실어 두면 여러 곳을 연달아 배달할 수 있습니다.
// - 차(CarDrive)가 목표 구역 안에서 거의 멈추면 "도착" 으로 봅니다.
// - 지금 목표인 구역만 보이고, 나머지 구역/표시는 숨겨집니다.
// - 안내 UI 는 AI 안경(AIGlasses)을 착용해야 보입니다. (씬에 안경이 없으면 처음부터 보임)
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class DeliveryManager : MonoBehaviour
{
    public enum Phase { Prepare, ToDestination, PlaceParcel, ToFactory, Done }

    [Header("연결")]
    public CarDrive car;
    [Tooltip("공장 구역 (출발/복귀 지점)")]
    public DeliveryZone factory;
    [Tooltip("배송지 구역 (배달 순서대로 1~5번)")]
    public DeliveryZone[] destinations = new DeliveryZone[0];
    public DeliveryNavigator navigator;

    [Header("규칙")]
    [Tooltip("이 속도(m/s) 이하로 구역 안에 있으면 도착으로 인정")]
    public float arriveSpeed = 2.5f;
    [Tooltip("배달한 택배를 그 자리에 고정 (다시 못 집음)")]
    public bool lockDeliveredBox = true;
    [Tooltip("배달 완료된 택배는 잠깐 뒤 사라짐")]
    public bool removeDeliveredBox = true;
    [Tooltip("출발 전에 택배를 트럭에 싣고 운전석에 타야 다음 배송지 안내 시작")]
    public bool requireLoadedParcel = true;

    [Header("AI 안경 UI (시야 오른쪽 위 작은 알림창)")]
    [Tooltip("안경 착용 시 안내 글자창 표시 (꺼두면 알림음만)")]
    public bool showGlassesUI = false;
    [Tooltip("눈에서 떨어진 거리 (m)")]
    public float hudDist = 1.2f;
    [Tooltip("시야 오른쪽으로 (m)")]
    public float hudRight = 0.42f;
    [Tooltip("시야 위쪽으로 (m)")]
    public float hudUp = 0.24f;
    [Tooltip("안내가 바뀔 때 알림음")]
    public bool chimeOnChange = true;

    [Header("차량 내비게이션")]
    [Tooltip("트럭 대시보드에 내비게이션 화면(지도 + 안내) 표시")]
    public bool carNavigation = true;
    CarNavDisplay navDisplay;

    [Header("상태 (읽기용)")]
    public Phase phase = Phase.Prepare;
    [Tooltip("현재 배송지 순서 (0 = 1번)")]
    public int index;

    [Header("이벤트")]
    public UnityEvent<int> onArrived;      // 배송지 번호
    public UnityEvent<int> onDelivered;    // 배송지 번호
    public UnityEvent onAllDelivered;

    readonly HashSet<BoxSlot> delivered = new HashSet<BoxSlot>();
    Transform hud, bg;
    TextMesh title, body;
    MeshRenderer bodyRenderer;
    bool hudPlaced;
    string flash = "";
    float flashUntil;

    // 준비 단계 체크
    bool hasBox, hasSealed, hasLoaded, seated;
    int boxCount, sealedCount, loadedCount;

    [Header("배송지별 택배 개수 (실행할 때 1~5개 랜덤)")]
    public int minParcels = 1;
    public int maxParcels = 5;
    [Tooltip("배송지마다 필요한 택배 개수 (읽기용, 실행 시 랜덤으로 정해짐)")]
    public int[] parcelsNeeded = new int[0];
    [Tooltip("지금 배송지에 내려놓은 개수 (읽기용)")]
    public int placedCount;

    int Need => index >= 0 && index < parcelsNeeded.Length ? parcelsNeeded[index] : 1;

    // 공장 주문 화면용 정보
    public struct OrderInfo
    {
        public int step, total, destNumber, need, made, sealedCount, loaded, placed;
        public int nextNumber, nextNeed;   // 그다음 배송지 번호와 필요한 택배 개수 (없으면 0)
        public bool seated;
        public Phase phase;
    }
    float nextCount, nextCarSearch;
    public OrderInfo GetOrderInfo()
    {
        if (Time.time >= nextCount) { nextCount = Time.time + 0.25f; CheckPrepare(); }
        var cur = Current;
        int ni = index + 1;
        var next = ni < destinations.Length ? destinations[ni] : null;
        return new OrderInfo
        {
            step = Mathf.Min(index + 1, destinations.Length), total = destinations.Length,
            destNumber = cur != null ? cur.number : 0, need = Need,
            nextNumber = next != null ? next.number : 0,
            nextNeed = next != null && ni < parcelsNeeded.Length ? parcelsNeeded[ni] : 0,
            made = boxCount, sealedCount = sealedCount, loaded = loadedCount, placed = placedCount,
            seated = seated, phase = phase,
        };
    }

    DeliveryZone Current => index >= 0 && index < destinations.Length ? destinations[index] : null;

    void Start()
    {
        if (car == null) car = FindAnyObjectByType<CarDrive>();
        if (navigator == null) navigator = GetComponent<DeliveryNavigator>();
        if (navigator != null && navigator.from == null && car != null) navigator.from = car.transform;
        if (showGlassesUI) BuildHud();
        AIGlasses.OnWorn += OnGlassesWorn;

        index = 0;
        // 배송지마다 필요한 택배 개수를 1~5개 중 랜덤으로
        parcelsNeeded = new int[destinations.Length];
        for (int i = 0; i < parcelsNeeded.Length; i++)
            parcelsNeeded[i] = Random.Range(Mathf.Max(1, minParcels), Mathf.Max(minParcels, maxParcels) + 1);
        Debug.Log("[택배 배달] 배송지별 택배 개수: " + string.Join(", ", parcelsNeeded));
        SetPhase(destinations.Length == 0 ? Phase.Done : requireLoadedParcel ? Phase.Prepare : Phase.ToDestination);
    }

    void OnDestroy() { AIGlasses.OnWorn -= OnGlassesWorn; }

    void OnGlassesWorn() { Flash("AI 안경 연결 완료! 안내를 시작할게요"); hudPlaced = false; }

    void Update()
    {
        // 차(CarDrive)가 실행 중에 붙는 경우를 위해 계속 찾아봄
        if (car == null && Time.time >= nextCarSearch)
        {
            nextCarSearch = Time.time + 1f;
            car = FindAnyObjectByType<CarDrive>();
            if (car != null && navigator != null && navigator.from == null) navigator.from = car.transform;
        }

        if (carNavigation && navDisplay == null && car != null)
        {
            navDisplay = car.gameObject.AddComponent<CarNavDisplay>();
            navDisplay.manager = this;
            navDisplay.navigator = navigator;
            navDisplay.car = car;
        }

        switch (phase)
        {
            case Phase.Prepare:
                if (Time.time >= nextCount) { nextCount = Time.time + 0.2f; CheckPrepare(); }
                if (loadedCount >= Need && seated)
                {
                    SetPhase(Phase.ToDestination);
                    Flash("출발! " + Current.DisplayName + "까지 택배 " + Need + "개");
                }
                break;

            case Phase.ToDestination:
                if (CarStoppedIn(Current))
                {
                    onArrived?.Invoke(Current.number);
                    placedCount = 0;
                    SetPhase(Phase.PlaceParcel);
                    Flash(Current.DisplayName + " 도착!");
                }
                break;

            case Phase.PlaceParcel:
                var box = Current.FindPlacedBox(delivered);
                if (box != null)
                {
                    delivered.Add(box);
                    if (lockDeliveredBox) LockBox(box);
                    if (removeDeliveredBox) StartCoroutine(RemoveBox(box));
                    placedCount++;
                    if (placedCount >= Need) CompleteDelivery();
                    else
                    {
                        GameSfx.PlayButton(box.transform.position);
                        Flash("택배 " + placedCount + "/" + Need + "개 배달");
                    }
                }
                break;

            case Phase.ToFactory:
                if (CarStoppedIn(factory))
                {
                    if (index >= destinations.Length)
                    {
                        SetPhase(Phase.Done);
                        Flash("모든 배달 완료! 수고했어요");
                        onAllDelivered?.Invoke();
                    }
                    else
                    {
                        SetPhase(requireLoadedParcel ? Phase.Prepare : Phase.ToDestination);
                        Flash("공장 도착! 다음 택배를 준비해요");
                    }
                }
                break;
        }
        UpdateHud();
    }

    // 지금 배송지 배달 끝 → 다음 배송지로 넘어감.
    // 트럭에 다음 배송지 개수만큼 택배가 실려 있으면 공장에 들르지 않고 바로 출발, 모자라면 공장으로
    void CompleteDelivery()
    {
        var done = Current;
        if (done != null) onDelivered?.Invoke(done.number);
        string doneName = done != null ? done.DisplayName : "배송지";
        index++;
        if (index >= destinations.Length)
        {
            Flash(doneName + " 배달 완료! 공장으로 돌아가세요");
            SetPhase(Phase.ToFactory);
            return;
        }
        CheckPrepare();
        if (!requireLoadedParcel || loadedCount >= Need)
        {
            Flash(doneName + " 완료! 바로 " + Current.DisplayName + "로 (택배 " + Need + "개)");
            SetPhase(Phase.ToDestination);
        }
        else
        {
            Flash(doneName + " 완료! 택배가 부족해요 (" + loadedCount + "/" + Need + ") 공장으로");
            SetPhase(Phase.ToFactory);
        }
    }

    void SetPhase(Phase p)
    {
        phase = p;
        // 지금 목표인 구역만 보이게 (나머지는 모두 숨김)
        foreach (var z in destinations) if (z != null) z.SetTarget(false);
        if (factory != null) factory.SetTarget(false);

        DeliveryZone target = null;
        switch (p)
        {
            case Phase.ToDestination: target = Current; break;
            case Phase.PlaceParcel: target = Current; break;
            case Phase.ToFactory: target = factory; break;
        }
        if (target != null) target.SetTarget(true);
        if (navigator != null) navigator.target = (p == Phase.ToDestination || p == Phase.ToFactory) && target != null ? target.transform : null;
    }

    void CheckPrepare()
    {
        boxCount = sealedCount = loadedCount = 0;
        foreach (var b in BoxSlot.All)
        {
            if (b == null || b.IsScanner || delivered.Contains(b)) continue; // 내부 스캐너/배달 끝난 상자 제외
            boxCount++;
            if (b.Sealed) sealedCount++;
            if (b.IsLoadedOnPickup) loadedCount++;
        }
        int need = Need;
        hasBox = boxCount >= need;
        hasSealed = sealedCount >= need;
        hasLoaded = loadedCount >= need;
        seated = car != null && car.seat != null && car.seat.IsSeated;
    }

    bool CarStoppedIn(DeliveryZone z)
    {
        if (z == null || car == null) return false;
        return z.ContainsXZ(car.transform.position) && Mathf.Abs(car.speed) <= arriveSpeed;
    }

    static void LockBox(BoxSlot box)
    {
        var grab = box.GetComponent<XRGrabInteractable>();
        if (grab != null) grab.enabled = false;
        var rb = box.GetComponent<Rigidbody>();
        if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.isKinematic = true; }
    }

    // 배달된 상자: 작아지면서 사라짐
    System.Collections.IEnumerator RemoveBox(BoxSlot box)
    {
        yield return new WaitForSeconds(0.6f);
        if (box == null) yield break;
        Transform t = box.transform;
        Vector3 s0 = t.localScale;
        for (float a = 0f; a < 0.4f; a += Time.deltaTime)
        {
            if (t == null) yield break;
            t.localScale = Vector3.Lerp(s0, Vector3.zero, Mathf.SmoothStep(0f, 1f, a / 0.4f));
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
    }

    // 실행 중 테스트용: 현재 단계를 건너뜀 (Inspector 의 ⋮ 메뉴)
    [ContextMenu("다음 단계로 건너뛰기 (테스트)")]
    void SkipStep()
    {
        switch (phase)
        {
            case Phase.Prepare: SetPhase(Phase.ToDestination); break;
            case Phase.ToDestination: SetPhase(Phase.PlaceParcel); break;
            case Phase.PlaceParcel: CompleteDelivery(); break;
            case Phase.ToFactory:
                SetPhase(index >= destinations.Length ? Phase.Done : requireLoadedParcel ? Phase.Prepare : Phase.ToDestination);
                break;
        }
    }

    // ---------- AI 안경 안내 UI ----------
    void Flash(string s)
    {
        flash = s; flashUntil = Time.time + 3f;
        if (chimeOnChange && (AIGlasses.Instance == null || AIGlasses.AnyWorn)) GameSfx.PlayChime();
    }

    // 차량 내비 화면에 보여줄 두 줄 (제목 / 안내)
    public void GetNavText(out string title, out string info, out DeliveryZone target)
    {
        int total = destinations.Length;
        string step = "[" + Mathf.Min(index + 1, total) + "/" + total + "] ";
        string dist = navigator != null && navigator.target != null ? Mathf.RoundToInt(navigator.RemainingDistance) + "m" : "";
        target = null;
        switch (phase)
        {
            case Phase.Prepare:
                title = step + Current.DisplayName + " 택배 " + Need + "개 준비";
                info = !hasBox ? "빨간 버튼으로 상자 꺼내기 (" + Mathf.Min(boxCount, Need) + "/" + Need + ")"
                     : !hasSealed ? "물건 넣고 포장 (" + Mathf.Min(sealedCount, Need) + "/" + Need + ")"
                     : !hasLoaded ? "짐칸에 싣기 (" + Mathf.Min(loadedCount, Need) + "/" + Need + ")"
                     : "운전석에 타면 출발!";
                break;
            case Phase.ToDestination:
                target = Current;
                title = step + Current.DisplayName + " (" + Need + "개)  " + dist;
                info = "하늘색 길을 따라가세요";
                break;
            case Phase.PlaceParcel:
                target = Current;
                title = step + Current.DisplayName + " 도착";
                info = "하늘색 구역에 택배 놓기 (" + placedCount + "/" + Need + ")";
                break;
            case Phase.ToFactory:
                target = factory;
                title = "공장으로 복귀  " + dist;
                info = index < total ? "다음: " + Current.DisplayName + " 택배 " + Need + "개 준비" : "노란 구역에 차를 세우세요";
                break;
            default:
                title = "모든 배달 완료!";
                info = "수고했어요";
                break;
        }
        if (Time.time < flashUntil) info = flash;
    }

    static string Check(bool done, string text) => (done ? "■ " : "□ ") + text;

    string BuildMessage()
    {
        int total = destinations.Length;
        var sb = new StringBuilder();
        if (Time.time < flashUntil) sb.AppendLine("▶ " + flash).AppendLine();

        string dist = navigator != null && navigator.target != null ? "남은 거리 " + Mathf.RoundToInt(navigator.RemainingDistance) + "m" : "";
        switch (phase)
        {
            case Phase.Prepare:
                sb.AppendLine("[" + (index + 1) + "/" + total + "] " + Current.DisplayName + " 배달 준비");
                sb.AppendLine(Check(hasBox, "빨간 버튼: 상자 꺼내기 " + Mathf.Min(boxCount, Need) + "/" + Need));
                sb.AppendLine(Check(hasSealed, "파란 버튼: 물건 넣고 포장 " + Mathf.Min(sealedCount, Need) + "/" + Need));
                sb.AppendLine(Check(hasLoaded, "트럭 짐칸에 싣기 " + Mathf.Min(loadedCount, Need) + "/" + Need));
                sb.Append(Check(seated, "문 열고 운전석 잡아 타기"));
                break;
            case Phase.ToDestination:
                sb.AppendLine("[" + (index + 1) + "/" + total + "] " + Current.DisplayName + "까지 운전하세요");
                sb.AppendLine("하늘색 길 따라가기 (스틱 뒤: 후진)");
                sb.Append(dist);
                break;
            case Phase.PlaceParcel:
                sb.AppendLine("[" + (index + 1) + "/" + total + "] " + Current.DisplayName + " 도착");
                sb.Append("택배를 하늘색 구역 바닥에 놓기");
                break;
            case Phase.ToFactory:
                sb.AppendLine("[" + Mathf.Min(index, total) + "/" + total + "] 배달 완료!");
                sb.AppendLine("공장으로 돌아가세요 (노란 구역)");
                sb.Append(dist);
                break;
            case Phase.Done:
                sb.AppendLine("모든 배달 완료! (" + total + "/" + total + ")");
                sb.Append("수고했어요");
                break;
        }
        return sb.ToString();
    }

    void BuildHud()
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        hud = new GameObject("AIGlassesHUD").transform;

        bg = GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
        bg.name = "Panel";
        Destroy(bg.GetComponent<Collider>());
        bg.SetParent(hud, false);
        var bgMat = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.02f, 0.1f, 0.16f, 0.72f) };
        var bgr = bg.GetComponent<MeshRenderer>();
        bgr.sharedMaterial = bgMat;
        bgr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        title = MakeText("Title", font, 0.0036f, new Color(0.45f, 0.9f, 1f));
        title.anchor = TextAnchor.LowerLeft;
        title.text = "AI 안경 · 택배 도우미";
        body = MakeText("Body", font, 0.0042f, Color.white);
        body.anchor = TextAnchor.UpperLeft;
        bodyRenderer = body.GetComponent<MeshRenderer>();
        hud.gameObject.SetActive(false);
    }

    TextMesh MakeText(string name, Font font, float size, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(hud, false);
        var tm = go.AddComponent<TextMesh>();
        tm.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        tm.fontSize = 64;
        tm.characterSize = size;
        tm.alignment = TextAlignment.Left;
        tm.lineSpacing = 1.1f;
        tm.color = color;
        return tm;
    }

    void UpdateHud()
    {
        if (hud == null) return;
        bool visible = AIGlasses.Instance == null || AIGlasses.AnyWorn;
        if (hud.gameObject.activeSelf != visible) hud.gameObject.SetActive(visible);
        if (!visible) return;

        if (phase == Phase.Prepare) CheckPrepare();
        body.text = BuildMessage();

        // 글자 크기에 맞춰 판 크기 조절 (글자 왼쪽 위 = 판 왼쪽 위)
        Bounds lb = bodyRenderer.localBounds;
        float w = Mathf.Max(lb.size.x, 0.26f), h = lb.size.y;
        const float pad = 0.02f, titleH = 0.045f;
        float left = -w * 0.5f, top = h * 0.5f;
        body.transform.localPosition = new Vector3(left, top, 0f);
        title.transform.localPosition = new Vector3(left, top + 0.012f, 0f);
        bg.localPosition = new Vector3(0f, titleH * 0.5f, 0.003f);
        bg.localScale = new Vector3(w + pad * 2f, h + titleH + pad * 2f, 1f);

        var cam = Camera.main;
        if (cam == null) return;
        // 시야 오른쪽 위 구석에 작게 (고개를 돌리면 부드럽게 따라옴)
        Transform ct = cam.transform;
        Vector3 want = ct.position + ct.forward * hudDist + ct.right * hudRight + ct.up * hudUp;
        float k = hudPlaced ? 1f - Mathf.Exp(-8f * Time.deltaTime) : 1f;
        hudPlaced = true;
        hud.position = Vector3.Lerp(hud.position, want, k);
        Vector3 look = hud.position - ct.position;
        if (look.sqrMagnitude > 0.0001f) hud.rotation = Quaternion.Slerp(hud.rotation, Quaternion.LookRotation(look, ct.up), k);
    }
}
