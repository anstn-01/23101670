// 운전 연습 튜토리얼 (Tutorial 씬용).
// - 안내판: 지금 할 일 + 컨트롤러 그림(누를 버튼이 깜빡임, 스틱 방향 화살표). 시선을 따라옵니다.
// - 플레이어가 안내된 버튼을 누르거나 대상(문/시트/핸들)을 건드리면 안내판이 사라지고,
//   대상 위의 노란 화살표만 남아서 동작을 하도록 유도합니다.
// - 동작을 끝내면 "성공!" 후 다음 단계 안내판이 다시 나타납니다. 한참 못하면 안내판이 다시 나와요.
// 단계: 시작(A) → 문 열기 → 탑승 → 핸들 돌리기 → 전진 → 달리며 방향 바꾸기 → 멈추기 → 후진
//       → (택배 포장 연습장 ParcelSet 이 있으면) 연습장으로 들어가기 → 하차 → 물건을 상자에 넣기
//         → 날개 닫아 포장(테이프 자동) → 짐칸에 싣기 → 다시 탑승
//       → 결승선까지 운전 → 하차 → 완료
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class DrivingTutorial : MonoBehaviour
{
    [Header("연결 (비워두면 자동으로 찾음)")]
    public CarSeat seat;
    public CarDrive car;
    [Tooltip("결승선 (비워두면 이름에 'start_finish' 가 들어간 오브젝트)")]
    public Transform finishLine;
    [Tooltip("택배 포장 연습장의 상자/물건 묶음 (비워두면 이름이 'ParcelSet' 인 오브젝트, 없으면 포장 단계 생략)")]
    public Transform packingArea;

    PickupCargoBed cargoBed;

    [Header("완료 후")]
    [Tooltip("튜토리얼을 다 끝내면 넘어갈 씬 (Build Profiles 씬 목록에 있어야 함)")]
    public string nextScene = "demo_city_night";
    public float nextSceneDelay = 6f;

    [Header("안내판")]
    public Vector2 panelSize = new Vector2(0.62f, 0.42f);
    public float followDistance = 1.15f;
    public float followDown = 0.18f;

    // ---------- 컨트롤러 부위 ----------
    [Flags] enum Part { None = 0, Trigger = 1, Grip = 2, Stick = 4, A = 8, B = 16, X = 32, Y = 64 }
    enum Arrow { None, Up, Down, LeftRight }

    class Step
    {
        public string title, desc;
        public Part left, right;
        public Arrow leftArrow, rightArrow;
        public string hint;           // 깜빡이는 부위 이름 (그림 아래 표시)
        public Func<bool> done;
        public Action onStart;
        public Func<Transform> target;   // 노란 화살표로 가리킬 대상 (없으면 화살표 없음)
        public bool hideOnEngage = true; // 버튼을 누르거나 대상을 건드리면 안내판 숨기기
        public UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable[] touch;
    }

    enum Ui { Show, Hidden, Success }
    Ui ui = Ui.Show;
    float lastEngaged;
    float panelK = 0f;  // 안내판 크기 (0=숨김, 1=보임)

    class Hand { public InputAction trigger, grip, stick, primary, secondary; }
    Hand handL, handR;

    readonly List<Step> steps = new List<Step>();
    int index;
    float successUntil = -1f;
    bool finished;

    // 진행 측정
    float traveled, headingTurned;
    Vector3 lastFwd;
    bool movedThisStep;

    InputAction aButton, skipButton;

    // Tutorial 씬이 열리면 자동으로 생성 (씬에 직접 넣어도 됨)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoBoot()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        TryCreate(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    }
    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) { TryCreate(s); }
    static void TryCreate(UnityEngine.SceneManagement.Scene s)
    {
        if (s.name.IndexOf("Tutorial", StringComparison.OrdinalIgnoreCase) < 0) return;
        if (FindFirstObjectByType<DrivingTutorial>() != null) return;
        new GameObject("DrivingTutorial").AddComponent<DrivingTutorial>();
    }

    // ---------- 시작 ----------
    void Start()
    {
        if (seat == null) seat = FindFirstObjectByType<CarSeat>();
        if (car == null) car = FindFirstObjectByType<CarDrive>();
        if (finishLine == null)
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.IndexOf("start_finish", StringComparison.OrdinalIgnoreCase) >= 0) { finishLine = t; break; }
        if (packingArea == null) { var pa = GameObject.Find("ParcelSet"); if (pa != null) packingArea = pa.transform; }
        cargoBed = FindFirstObjectByType<PickupCargoBed>();

        aButton = new InputAction("Tutorial A", InputActionType.Button);
        aButton.AddBinding("<XRController>{RightHand}/primaryButton");
        aButton.AddBinding("<Keyboard>/space");
        aButton.Enable();
        skipButton = new InputAction("Tutorial Skip", InputActionType.Button);
        skipButton.AddBinding("<XRController>{RightHand}/secondaryButton");
        skipButton.AddBinding("<Keyboard>/tab");
        skipButton.Enable();
        handL = MakeHand("LeftHand", false);
        handR = MakeHand("RightHand", true);

        DisableStrayCameras();

        BuildSteps();
        BuildPanel();
        Begin(0);
    }

    void OnDestroy()
    {
        aButton?.Dispose(); skipButton?.Dispose();
        foreach (var h in new[] { handL, handR })
            if (h != null) { h.trigger.Dispose(); h.grip.Dispose(); h.stick.Dispose(); h.primary.Dispose(); h.secondary.Dispose(); }
        if (marker != null) Destroy(marker.gameObject);
        if (panel != null) Destroy(panel.gameObject);
    }

    // ---------- 입력 ----------
    static InputAction Btn(string name, params string[] paths)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (var p in paths) a.AddBinding(p);
        a.Enable();
        return a;
    }

    Hand MakeHand(string hand, bool isRight)
    {
        string c = "<XRController>{" + hand + "}/";
        var h = new Hand
        {
            trigger = isRight ? Btn(hand + "Trigger", c + "{TriggerButton}", "<Keyboard>/w", "<Keyboard>/upArrow") : Btn(hand + "Trigger", c + "{TriggerButton}"),
            grip = Btn(hand + "Grip", c + "{GripButton}", "<Keyboard>/g"),
            primary = Btn(hand + "Primary", c + "{PrimaryButton}"),
            secondary = Btn(hand + "Secondary", c + "{SecondaryButton}"),
            stick = new InputAction(hand + "Stick", InputActionType.Value),
        };
        h.stick.AddBinding(c + "{Primary2DAxis}");
        if (isRight)
            h.stick.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        h.stick.Enable();
        return h;
    }

    static bool Pressed(Part parts, Hand h)
    {
        if (h == null || parts == Part.None) return false;
        if ((parts & Part.Trigger) != 0 && h.trigger.IsPressed()) return true;
        if ((parts & Part.Grip) != 0 && h.grip.IsPressed()) return true;
        if ((parts & Part.Stick) != 0 && h.stick.ReadValue<Vector2>().magnitude > 0.5f) return true;
        if ((parts & (Part.A | Part.X)) != 0 && h.primary.IsPressed()) return true;
        if ((parts & (Part.B | Part.Y)) != 0 && h.secondary.IsPressed()) return true;
        return false;
    }

    // 플레이어가 안내된 버튼을 누르거나 대상을 건드렸는지
    bool Engaged(Step s)
    {
        if (Pressed(s.left, handL) || Pressed(s.right, handR)) return true;
        if (s.touch != null)
            foreach (var it in s.touch)
                if (it != null && (it.isHovered || it.isSelected)) return true;
        return false;
    }

    // 씬에 XR 카메라 말고 따로 있는 Main Camera 가 헤드셋 화면을 덮어 회색/고정 화면이 되는 문제 방지
    void DisableStrayCameras()
    {
        var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        if (origin == null || origin.Camera == null) return;
        foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (cam == origin.Camera || cam.targetTexture != null) continue;
            if (cam.transform.IsChildOf(origin.transform)) continue;
            Debug.Log("[DrivingTutorial] XR 리그 밖의 카메라 끔: " + cam.name);
            cam.gameObject.SetActive(false);
        }
    }

    void BuildSteps()
    {
        var door = seat != null ? seat.door : null;
        float needDoor = seat != null ? seat.requiredDoorAngle : 30f;

        steps.Add(new Step
        {
            title = "운전 연습을 시작해요!",
            desc = "오른손 컨트롤러의 A 버튼을 눌러 보세요.",
            right = Part.A, hint = "오른손 A 버튼",
            done = () => aButton.WasPressedThisFrame(),
        });
        steps.Add(new Step
        {
            title = "1. 운전석 문 열기",
            desc = "트럭 왼쪽 문 손잡이에 손을 대고\n그립(중지 버튼)을 꾹 누른 채 바깥으로 당기세요.",
            left = Part.Grip, right = Part.Grip, hint = "그립 버튼 (손잡이 잡기)",
            target = () => door != null ? door.transform : null,
            done = () => door == null || door.angle >= needDoor || (seat != null && seat.IsSeated),
        });
        steps.Add(new Step
        {
            title = "2. 운전석에 타기",
            desc = "열린 문 안쪽의 운전석 시트에 손을 대고\n그립 버튼을 눌러 보세요.",
            left = Part.Grip, right = Part.Grip, hint = "그립 버튼 (시트 잡기)",
            target = () => seat != null ? seat.transform : null,
            done = () => seat == null || seat.IsSeated,
        });
        steps.Add(new Step
        {
            title = "3. 핸들 돌려보기",
            desc = "핸들 테두리를 그립 버튼으로 잡고\n왼쪽, 오른쪽으로 크게 돌려 보세요.",
            left = Part.Grip, right = Part.Grip, hint = "양손 그립 (핸들 테두리)",
            target = () => car != null && car.steeringWheel != null ? car.steeringWheel.transform : null,
            done = () => car != null && car.steeringWheel != null && Mathf.Abs(car.steeringWheel.angle) > 60f,
        });
        steps.Add(new Step
        {
            title = "4. 앞으로 가기",
            desc = "오른손 트리거(검지)를 당기거나\n조이스틱을 앞으로 밀면 출발해요.",
            right = Part.Trigger | Part.Stick, rightArrow = Arrow.Up, hint = "트리거 당기기 / 스틱 앞으로",
            done = () => car != null && car.speed > 2.5f,
        });
        steps.Add(new Step
        {
            title = "5. 달리면서 방향 바꾸기",
            desc = "앞으로 가면서 핸들을 돌려\n차 방향을 90도 정도 바꿔 보세요.",
            left = Part.Grip, right = Part.Grip | Part.Trigger, hint = "트리거로 달리며 핸들 돌리기",
            onStart = () => headingTurned = 0f,
            done = () => headingTurned > 80f,
        });
        steps.Add(new Step
        {
            title = "6. 멈추기",
            desc = "트리거와 스틱에서 손을 떼면\n차가 천천히 멈춰요. 완전히 멈춰 보세요.",
            hint = "아무것도 누르지 않기", hideOnEngage = false,
            onStart = () => movedThisStep = car != null && Mathf.Abs(car.speed) > 0.5f,
            done = () => car != null && Mathf.Abs(car.speed) < 0.2f && (movedThisStep || Time.time > stepStart + 1f),
        });
        steps.Add(new Step
        {
            title = "7. 뒤로 가기 (후진)",
            desc = "조이스틱을 뒤로 당기면 후진해요.\n(앞으로 가는 중이면 먼저 멈춘 뒤 후진)",
            left = Part.Stick, right = Part.Stick, leftArrow = Arrow.Down, rightArrow = Arrow.Down, hint = "스틱 뒤로 당기기",
            done = () => car != null && car.speed < -1f,
        });
        bool packing = packingArea != null;
        int n = 8;
        if (packing)
        {
            steps.Add(new Step
            {
                title = n++ + ". 택배 포장 연습장으로 들어가기",
                desc = "트랙 옆 노란 화살표 건물(택배 포장 연습장)로 들어가\n노란 주차칸에 차를 세워요.",
                right = Part.Trigger | Part.Stick, rightArrow = Arrow.Up, left = Part.Grip, hint = "연습장 안 주차칸에 멈추기",
                target = () => packingArea.parent != null ? packingArea.parent : packingArea,
                done = () => car != null && FlatDistance(car.transform.position, packingArea.position) < 6.5f && Mathf.Abs(car.speed) < 0.3f,
            });
            steps.Add(new Step
            {
                title = n++ + ". 차에서 내리기",
                desc = "운전석 시트를 다시\n그립 버튼으로 잡으면 내려요.",
                left = Part.Grip, right = Part.Grip, hint = "그립 버튼 (시트 다시 잡기)",
                target = () => seat != null ? seat.transform : null,
                done = () => seat == null || !seat.IsSeated,
            });
            steps.Add(new Step
            {
                title = n++ + ". 물건을 상자에 넣기",
                desc = "테이블 위 물건을 그립 버튼으로 잡고\n열린 상자 위에서 놓으면 안으로 쏙 들어가요.",
                left = Part.Grip, right = Part.Grip, hint = "그립으로 잡고 상자 위에서 놓기",
                target = OpenBox,
                done = () => AnyBox(BoxHasItem),
            });
            steps.Add(new Step
            {
                title = n++ + ". 날개 닫아 포장하기",
                desc = "상자 날개 4장을 그립 버튼으로 잡아 모두 닫으면\n테이프가 자동으로 붙어 포장돼요.",
                left = Part.Grip, right = Part.Grip, hint = "그립으로 날개 4장 닫기",
                target = OpenBox,
                done = () => AnyBox(b => b.Sealed),
            });
            steps.Add(new Step
            {
                title = n++ + ". 트럭 짐칸에 싣기",
                desc = "포장된 상자를 그립 버튼으로 들고\n트럭 뒤쪽 짐칸 위에서 놓으면 실려요.",
                left = Part.Grip, right = Part.Grip, hint = "상자를 들고 짐칸 위에서 놓기",
                target = () => cargoBed != null ? cargoBed.transform : null,
                done = () => AnyBox(b => b.IsLoadedOnPickup),
            });
            steps.Add(new Step
            {
                title = n++ + ". 다시 운전석에 타기",
                desc = "운전석 문을 열고 시트를\n그립 버튼으로 잡아 타요.",
                left = Part.Grip, right = Part.Grip, hint = "그립 버튼 (문 손잡이 → 시트)",
                target = () => seat != null ? seat.transform : null,
                done = () => seat == null || seat.IsSeated,
            });
        }
        steps.Add(new Step
        {
            title = n++ + ". 결승선까지 운전하기",
            desc = finishLine != null ? "트랙을 따라 달려서\n체크무늬 결승선을 지나가 보세요!" : "트랙을 따라 60m 이상 달려 보세요!",
            right = Part.Trigger | Part.Stick, rightArrow = Arrow.Up, left = Part.Grip, hint = "트리거로 달리고 핸들로 방향 잡기",
            onStart = () => traveled = 0f,
            target = () => finishLine,
            done = () => finishLine != null
                ? traveled > 25f && NearFinish()
                : traveled > 60f,
        });
        steps.Add(new Step
        {
            title = n++ + ". 차에서 내리기",
            desc = "차를 멈춘 뒤, 운전석 시트를\n다시 그립 버튼으로 잡으면 내려요.",
            left = Part.Grip, right = Part.Grip, hint = "그립 버튼 (시트 다시 잡기)",
            target = () => seat != null ? seat.transform : null,
            done = () => seat == null || !seat.IsSeated,
        });
    }

    static float FlatDistance(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

    static bool AnyBox(Func<BoxSlot, bool> test)
    {
        foreach (var b in BoxSlot.All)
            if (b != null && !b.IsScanner && test(b)) return true;
        return false;
    }

    // 아직 포장 안 된 택배 구역의 상자 (물건이 든 상자 먼저)
    Transform OpenBox()
    {
        BoxSlot first = null;
        foreach (var b in BoxSlot.All)
        {
            if (b == null || b.IsScanner || b.Sealed || !b.transform.IsChildOf(packingArea)) continue;
            if (BoxHasItem(b)) return b.transform;
            if (first == null) first = b;
        }
        return first != null ? first.transform : null;
    }

    static bool BoxHasItem(BoxSlot b)
    {
        foreach (Transform c in b.transform)
            if (c.name.StartsWith("Item_")) return true;
        return false;
    }

    bool NearFinish()
    {
        if (car == null || finishLine == null) return false;
        Vector3 d = car.transform.position - FinishCenter(); d.y = 0f;
        return d.magnitude < 7f;
    }

    Vector3 finishCenter; bool finishCenterSet;
    Vector3 FinishCenter()
    {
        if (!finishCenterSet)
        {
            finishCenterSet = true;
            var r = finishLine.GetComponentInChildren<Renderer>();
            finishCenter = r != null ? r.bounds.center : finishLine.position;
        }
        return finishCenter;
    }

    // ---------- 진행 ----------
    float stepStart;
    void Begin(int i)
    {
        index = i;
        stepStart = Time.time;
        if (index >= steps.Count) { Finish(); return; }
        var s = steps[index];
        s.onStart?.Invoke();
        if (car != null) lastFwd = car.WorldForward;
        var tg = s.target?.Invoke();
        s.touch = tg != null && tg != finishLine
            ? tg.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>(true)
            : null;
        ui = Ui.Show;
        lastEngaged = Time.time;
        ShowStep(s);
    }

    void Update()
    {
        if (car == null) car = FindFirstObjectByType<CarDrive>();
        if (car != null)
        {
            traveled += Mathf.Abs(car.speed) * Time.deltaTime;
            Vector3 f = car.WorldForward;
            if (lastFwd.sqrMagnitude > 0.5f && Mathf.Abs(car.speed) > 0.3f)
                headingTurned += Mathf.Abs(Vector3.SignedAngle(lastFwd, f, Vector3.up));
            lastFwd = f;
        }

        if (!finished && index < steps.Count)
        {
            var cur = steps[index];
            if (successUntil > 0f)
            {
                if (Time.time >= successUntil) { successUntil = -1f; Begin(index + 1); }
            }
            else if (index > 0 && skipButton.WasPressedThisFrame())
            {
                Begin(index + 1);   // B 버튼: 이 단계 건너뛰기
            }
            else if (Time.time > stepStart + 0.3f && cur.done())
            {
                successUntil = Time.time + 1.1f;
                ui = Ui.Success;
                ShowSuccess();
                GameSfx.PlayChime();
            }
            else
            {
                bool engaged = Engaged(cur);
                if (engaged) lastEngaged = Time.time;
                if (ui == Ui.Show && engaged && cur.hideOnEngage && Time.time > stepStart + 0.5f)
                    ui = Ui.Hidden;                                   // 하기 시작하면 안내판 치우기
                else if (ui == Ui.Hidden && Time.time - lastEngaged > 7f)
                    ui = Ui.Show;                                     // 한참 손을 놓고 있으면 다시 알려주기
            }
        }

        UpdateMarker();

        AnimateDiagram();
        FollowView();
    }

    void Finish()
    {
        finished = true;
        ui = Ui.Show;
        title.text = "운전 연습 완료!";
        title.color = Green;
        stepText.text = "완료";
        bool canGo = !string.IsNullOrEmpty(nextScene) && Application.CanStreamedLevelBeLoaded(nextScene);
        desc.text = canGo ? "잘했어요! 이제 택배 배달을 하러 가요.\n잠시 후 도시로 이동해요." : "잘했어요! 이제 택배 배달을\n하러 갈 준비가 됐어요.";
        if (canGo) StartCoroutine(GoToNextScene());
        else Destroy(gameObject, 8f);   // 넘어갈 씬이 없으면 완료 화면 잠깐 보여주고 정리
        SetHighlights(Part.None, Part.None, Arrow.None, Arrow.None);
        hintText.text = "";
        progress.localScale = new Vector3(barWidth, progress.localScale.y, 1f);
        progress.localPosition = new Vector3(-barWidth * 0.5f + barWidth * 0.5f, progress.localPosition.y, progress.localPosition.z);
    }

    // 완료 화면을 보여주며 남은 시간을 세다가 다음 씬(도시)으로 이동
    IEnumerator GoToNextScene()
    {
        for (float t = nextSceneDelay; t > 0f; t -= 1f)
        {
            if (stepText != null) stepText.text = Mathf.CeilToInt(t) + "초 후 이동";
            yield return new WaitForSeconds(Mathf.Min(1f, t));
        }
        UnityEngine.SceneManagement.SceneManager.LoadScene(nextScene);
    }

    // =================== 안내판 ===================
    static readonly Color Cyan = new Color(0.45f, 0.9f, 1f), Green = new Color(0.4f, 1f, 0.55f), Yellow = new Color(1f, 0.85f, 0.2f);
    static readonly Color Body = new Color(0.22f, 0.24f, 0.28f), PartOff = new Color(0.42f, 0.45f, 0.5f);

    Transform panel;
    TextMesh stepText, title, desc, hintText;
    Transform progress; float barWidth;
    bool placed;

    class Ctl { public Dictionary<Part, Material> mats = new Dictionary<Part, Material>(); public Transform arrowUp, arrowDown, arrowLR; }
    readonly Ctl leftCtl = new Ctl(), rightCtl = new Ctl();
    Part hiLeft, hiRight; Arrow arLeft, arRight;

    void BuildPanel()
    {
        panel = new GameObject("DrivingTutorialPanel").transform;
        float w = panelSize.x, h = panelSize.y;
        Quad(panel, "Bg", new Vector3(0, 0, 0.002f), new Vector2(w, h), Mat(new Color(0.02f, 0.06f, 0.1f)));
        Quad(panel, "Header", new Vector3(0, h * 0.5f - 0.025f, 0.001f), new Vector2(w, 0.05f), Mat(new Color(0.05f, 0.2f, 0.3f)));
        Quad(panel, "Frame", new Vector3(0, 0, 0.003f), new Vector2(w + 0.012f, h + 0.012f), Mat(Cyan));

        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Text(panel, "Header", font, new Vector3(-w * 0.5f + 0.02f, h * 0.5f - 0.025f, 0), 0.0032f, Cyan, TextAnchor.MiddleLeft).text = "AI 운전 연습   (B: 건너뛰기)";
        stepText = Text(panel, "Step", font, new Vector3(w * 0.5f - 0.02f, h * 0.5f - 0.025f, 0), 0.0028f, Cyan, TextAnchor.MiddleRight);
        title = Text(panel, "Title", font, new Vector3(-w * 0.5f + 0.02f, h * 0.5f - 0.08f, 0), 0.0042f, Color.white, TextAnchor.MiddleLeft);
        desc = Text(panel, "Desc", font, new Vector3(-w * 0.5f + 0.02f, h * 0.5f - 0.115f, 0), 0.0027f, new Color(0.85f, 0.9f, 0.95f), TextAnchor.UpperLeft);

        // 진행 막대
        barWidth = w - 0.04f;
        Quad(panel, "BarBg", new Vector3(0, -h * 0.5f + 0.018f, 0.001f), new Vector2(barWidth, 0.008f), Mat(new Color(0.15f, 0.2f, 0.25f)));
        progress = Quad(panel, "Bar", new Vector3(-barWidth * 0.5f, -h * 0.5f + 0.018f, 0f), new Vector2(0.001f, 0.008f), Mat(Cyan));

        // 컨트롤러 그림 (아래쪽)
        float cy = -0.065f;
        BuildController(leftCtl, new Vector3(-0.12f, cy, 0), true, font);
        BuildController(rightCtl, new Vector3(0.12f, cy, 0), false, font);
        hintText = Text(panel, "Hint", font, new Vector3(0, -h * 0.5f + 0.042f, 0), 0.0028f, Yellow, TextAnchor.MiddleCenter);
        hintText.alignment = TextAlignment.Center;
    }

    // 메타 퀘스트 3 (Touch Plus) 컨트롤러를 앞에서 본 모양
    // 실제로 쓰는 입력만 표시: 양손 그립·스틱, 오른손 트리거·A·B
    static readonly Color Q3Shell = new Color(0.88f, 0.89f, 0.91f), Q3Edge = new Color(0.6f, 0.63f, 0.67f),
                          Q3Face = new Color(0.78f, 0.8f, 0.83f), Q3Dark = new Color(0.16f, 0.17f, 0.19f);

    void BuildController(Ctl c, Vector3 center, bool isLeft, Font font)
    {
        var root = new GameObject(isLeft ? "LeftController" : "RightController").transform;
        root.SetParent(panel, false);
        root.localPosition = center;
        float s = isLeft ? -1f : 1f;   // 오른손 기준 좌우 반전

        // 몸통: 테두리 → 껍데기 → 앞면 판
        var edge = Mat(Q3Edge); var shell = Mat(Q3Shell);
        Shape(root, "HeadEdge", new Vector3(0, 0.024f, -0.0006f), SuperEllipse(0.043f, 0.037f, 3f), edge);
        Shape(root, "HandleEdge", new Vector3(0, -0.032f, -0.0006f), RoundedRect(0.046f, 0.066f, 0.021f), edge);
        Shape(root, "Head", new Vector3(0, 0.024f, -0.0008f), SuperEllipse(0.04f, 0.034f, 3f), shell);
        Shape(root, "Handle", new Vector3(0, -0.032f, -0.0008f), RoundedRect(0.04f, 0.06f, 0.018f), shell);
        Shape(root, "Face", new Vector3(0, 0.022f, -0.001f), SuperEllipse(0.031f, 0.026f, 3f), Mat(Q3Face));

        // 트리거 (오른손만: 전진) / 그립 (양손: 문·시트·핸들 잡기)
        if (!isLeft)
        {
            c.mats[Part.Trigger] = Mat(PartOff);
            Shape(root, "Trigger", new Vector3(-s * 0.006f, 0.066f, -0.0015f), RoundedRect(0.032f, 0.011f, 0.0055f), c.mats[Part.Trigger]);
        }
        c.mats[Part.Grip] = Mat(PartOff);
        Shape(root, "Grip", new Vector3(-s * 0.026f, -0.03f, -0.0015f), RoundedRect(0.011f, 0.042f, 0.0055f), c.mats[Part.Grip]);

        // 스틱 (받침 + 머리)
        Vector3 st = new Vector3(-s * 0.012f, 0.03f, 0);
        Disc(root, "StickBase", st + new Vector3(0, 0, -0.0016f), 0.027f, Mat(Q3Dark));
        c.mats[Part.Stick] = Mat(PartOff);
        Disc(root, "Stick", st + new Vector3(0, 0, -0.002f), 0.02f, c.mats[Part.Stick]);

        // 버튼 (오른손만: A = 시작, B = 건너뛰기)
        if (!isLeft)
        {
            Vector3 b1 = new Vector3(s * 0.015f, 0.012f, 0), b2 = new Vector3(s * 0.02f, 0.033f, 0);
            c.mats[Part.A] = Mat(PartOff); c.mats[Part.B] = Mat(PartOff);
            Disc(root, "A", b1 + new Vector3(0, 0, -0.002f), 0.015f, c.mats[Part.A]);
            Disc(root, "B", b2 + new Vector3(0, 0, -0.002f), 0.015f, c.mats[Part.B]);
            Text(root, "L1", font, b1 + new Vector3(0, 0, -0.003f), 0.0016f, Color.white, TextAnchor.MiddleCenter).text = "A";
            Text(root, "L2", font, b2 + new Vector3(0, 0, -0.003f), 0.0016f, Color.white, TextAnchor.MiddleCenter).text = "B";
        }

        // 이름표
        Text(root, "Name", font, new Vector3(0, -0.078f, 0), 0.0024f, Cyan, TextAnchor.MiddleCenter).text = isLeft ? "왼손" : "오른손";
        if (!isLeft) Text(root, "TrigLabel", font, new Vector3(-s * 0.006f, 0.081f, 0), 0.0018f, PartOff, TextAnchor.MiddleCenter).text = "트리거";
        Text(root, "GripLabel", font, new Vector3(-s * 0.05f, -0.03f, 0), 0.0018f, PartOff, TextAnchor.MiddleCenter).text = "그립";

        // 스틱 방향 화살표
        var arrowMat = Mat(Yellow);
        st.z = -0.003f;
        c.arrowUp = ArrowShape(root, st + new Vector3(0, 0.021f, 0), 0f, arrowMat);
        c.arrowDown = ArrowShape(root, st + new Vector3(0, -0.021f, 0), 180f, arrowMat);
        var lr = new GameObject("ArrowLR").transform; lr.SetParent(root, false);
        ArrowShape(lr, st + new Vector3(0.021f, 0, 0), -90f, arrowMat);
        ArrowShape(lr, st + new Vector3(-0.021f, 0, 0), 90f, arrowMat);
        c.arrowLR = lr;
    }

    // 둥근 사각형 모양 외곽선 (가로 반지름 rx, 세로 반지름 ry, n 이 클수록 네모에 가까움)
    static Vector2[] SuperEllipse(float rx, float ry, float n, int seg = 48)
    {
        var pts = new Vector2[seg];
        for (int i = 0; i < seg; i++)
        {
            float t = i * Mathf.PI * 2f / seg, co = Mathf.Cos(t), si = Mathf.Sin(t);
            pts[i] = new Vector2(rx * Mathf.Sign(co) * Mathf.Pow(Mathf.Abs(co), 2f / n), ry * Mathf.Sign(si) * Mathf.Pow(Mathf.Abs(si), 2f / n));
        }
        return pts;
    }

    static Vector2[] RoundedRect(float w, float h, float r, int segPerCorner = 8)
    {
        r = Mathf.Min(r, w * 0.5f, h * 0.5f);
        var pts = new List<Vector2>();
        Vector2[] cs = { new Vector2(w * 0.5f - r, h * 0.5f - r), new Vector2(-w * 0.5f + r, h * 0.5f - r),
                         new Vector2(-w * 0.5f + r, -h * 0.5f + r), new Vector2(w * 0.5f - r, -h * 0.5f + r) };
        for (int c = 0; c < 4; c++)
            for (int i = 0; i <= segPerCorner; i++)
            {
                float t = (c * 90f + i * 90f / segPerCorner) * Mathf.Deg2Rad;
                pts.Add(cs[c] + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r);
            }
        return pts.ToArray();
    }

    // 외곽선으로 납작한 도형 만들기 (앞뒤 양면)
    static Transform Shape(Transform parent, string name, Vector3 pos, Vector2[] outline, Material m)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        int n = outline.Length;
        var v = new Vector3[n + 1];
        v[0] = Vector3.zero;
        for (int i = 0; i < n; i++) v[i + 1] = outline[i];
        var tri = new int[n * 6];
        for (int i = 0; i < n; i++)
        {
            int a = i + 1, b = (i + 1) % n + 1;
            tri[i * 6] = 0; tri[i * 6 + 1] = a; tri[i * 6 + 2] = b;
            tri[i * 6 + 3] = 0; tri[i * 6 + 4] = b; tri[i * 6 + 5] = a;
        }
        var mesh = new Mesh { vertices = v, triangles = tri };
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    void ShowStep(Step s)
    {
        title.text = s.title;
        title.color = Color.white;
        desc.text = s.desc;
        stepText.text = index == 0 ? "시작" : index + " / " + (steps.Count - 1);
        hintText.text = string.IsNullOrEmpty(s.hint) ? "" : "> " + s.hint + " <";
        SetHighlights(s.left, s.right, s.leftArrow, s.rightArrow);
        float k = steps.Count > 1 ? (float)index / (steps.Count) : 0f;
        progress.localScale = new Vector3(Mathf.Max(0.001f, barWidth * k), progress.localScale.y, 1f);
        progress.localPosition = new Vector3(-barWidth * 0.5f + barWidth * k * 0.5f, progress.localPosition.y, progress.localPosition.z);
    }

    void ShowSuccess()
    {
        title.text = "성공!";
        title.color = Green;
        desc.text = index + 1 < steps.Count ? "다음 단계로 넘어가요..." : "";
        SetHighlights(Part.None, Part.None, Arrow.None, Arrow.None);
    }

    void SetHighlights(Part l, Part r, Arrow la, Arrow ra) { hiLeft = l; hiRight = r; arLeft = la; arRight = ra; }

    void AnimateDiagram()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
        Color on = Color.Lerp(Yellow, Color.white, pulse * 0.6f);
        Apply(leftCtl, hiLeft, arLeft, on, pulse);
        Apply(rightCtl, hiRight, arRight, on, pulse);
    }

    static void Apply(Ctl c, Part hi, Arrow ar, Color on, float pulse)
    {
        foreach (var kv in c.mats)
        {
            Color col = (hi & kv.Key) != 0 ? on : PartOff;
            kv.Value.color = col;
            if (kv.Value.HasProperty("_BaseColor")) kv.Value.SetColor("_BaseColor", col);
        }
        float k = 0.85f + 0.3f * pulse;
        c.arrowUp.gameObject.SetActive(ar == Arrow.Up); c.arrowUp.localScale = Vector3.one * k;
        c.arrowDown.gameObject.SetActive(ar == Arrow.Down); c.arrowDown.localScale = Vector3.one * k;
        c.arrowLR.gameObject.SetActive(ar == Arrow.LeftRight);
    }

    // 시선을 따라오는 안내판 (살짝 지연, 운전석에서는 조금 가깝고 작게)
    void FollowView()
    {
        var cam = ViewCam();
        if (cam == null) return;
        bool seated = seat != null && seat.IsSeated;
        Vector3 f = cam.transform.forward;
        float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg, -35f, 25f);
        Vector3 flat = new Vector3(f.x, 0f, f.z);
        if (flat.sqrMagnitude < 1e-4f) flat = panel.forward; flat.y = 0f;
        flat.Normalize();
        Vector3 dir = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, flat).normalized) * flat;
        float dist = seated ? 0.8f : followDistance;
        Vector3 want = cam.transform.position + dir * dist - Vector3.up * (seated ? 0.06f : followDown);
        Quaternion rot = Quaternion.LookRotation(want - cam.transform.position, Vector3.up);

        float t = placed ? 1f - Mathf.Exp(-9f * Time.deltaTime) : 1f;
        placed = true;
        panel.position = Vector3.Lerp(panel.position, want, t);
        panel.rotation = Quaternion.Slerp(panel.rotation, rot, t);

        // 보이기/숨기기 (작아지며 사라짐)
        float goal = ui == Ui.Hidden ? 0f : 1f;
        panelK = Mathf.MoveTowards(panelK, goal, Time.deltaTime * 6f);
        float k = Mathf.SmoothStep(0f, 1f, panelK) * (seated ? 0.65f : 1f) * 1.25f;
        panel.localScale = Vector3.one * Mathf.Max(0.0001f, k);
        bool vis = panelK > 0.001f;
        if (panel.gameObject.activeSelf != vis) panel.gameObject.SetActive(vis);
    }

    // ---------- 대상 위 노란 화살표 ----------
    Transform marker; TextMesh markerText;
    void UpdateMarker()
    {
        var cam = ViewCam();
        Transform tg = (!finished && index < steps.Count && ui != Ui.Success) ? steps[index].target?.Invoke() : null;
        if (tg == null || cam == null) { if (marker != null) marker.gameObject.SetActive(false); return; }
        if (marker == null) BuildMarker();
        marker.gameObject.SetActive(true);

        Bounds b = BoundsOf(tg);
        Vector3 tip = b.center + Vector3.up * (b.extents.y + 0.05f);
        if (tg == finishLine) tip = FinishCenter() + Vector3.up * 1.5f;
        float d = Vector3.Distance(cam.transform.position, tip);
        float size = Mathf.Clamp(d * 0.12f, 0.08f, 3f);
        float bob = Mathf.Abs(Mathf.Sin(Time.time * 4f)) * size * 0.35f;
        marker.position = tip + Vector3.up * bob;
        Vector3 look = marker.position - cam.transform.position; look.y = 0f;
        if (look.sqrMagnitude > 1e-4f) marker.rotation = Quaternion.LookRotation(look, Vector3.up);
        marker.localScale = Vector3.one * size;
        markerText.text = ui == Ui.Hidden ? "" : "여기!";
    }

    static Bounds BoundsOf(Transform t)
    {
        var cols = t.GetComponentsInChildren<Collider>();
        foreach (var c in cols) if (c.enabled && !c.isTrigger) { var b = c.bounds; foreach (var c2 in cols) if (c2.enabled && !c2.isTrigger) b.Encapsulate(c2.bounds); return b; }
        var r = t.GetComponentInChildren<Renderer>();
        return r != null ? r.bounds : new Bounds(t.position, Vector3.one * 0.1f);
    }

    void BuildMarker()
    {
        marker = new GameObject("TutorialTargetArrow").transform;
        var m = Mat(Yellow);
        // 아래를 가리키는 화살표 (높이 1 기준, 끝이 원점)
        var go = new GameObject("Arrow"); go.transform.SetParent(marker, false);
        var mesh = new Mesh();
        mesh.vertices = new[] { new Vector3(0, 0, 0), new Vector3(0.35f, 0.4f, 0), new Vector3(-0.35f, 0.4f, 0),
                                new Vector3(0.13f, 0.4f, 0), new Vector3(-0.13f, 0.4f, 0), new Vector3(0.13f, 1f, 0), new Vector3(-0.13f, 1f, 0) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 1, 3, 4, 5, 4, 6, 5, 3, 5, 4, 4, 5, 6 };
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        markerText = Text(marker, "Label", font, new Vector3(0, 1.25f, 0.004f), 0.03f, Yellow, TextAnchor.MiddleCenter);
        markerText.alignment = TextAlignment.Center;
    }

    Camera viewCam;
    Camera ViewCam()
    {
        if (viewCam != null && viewCam.isActiveAndEnabled) return viewCam;
        var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        viewCam = origin != null && origin.Camera != null ? origin.Camera : Camera.main;
        return viewCam;
    }

    // ---------- 도형 도우미 ----------
    static Material Mat(Color c, bool transparent = false)
    {
        var sh = transparent ? Shader.Find("Sprites/Default") : Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        var m = new Material(sh) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        return m;
    }

    static Transform Quad(Transform parent, string name, Vector3 pos, Vector2 size, Material m)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        q.GetComponent<MeshRenderer>().sharedMaterial = m;
        q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        q.transform.SetParent(parent, false);
        q.transform.localPosition = pos;
        q.transform.localScale = new Vector3(size.x, size.y, 1f);
        return q.transform;
    }

    static Transform Disc(Transform parent, string name, Vector3 pos, float diameter, Material m)
    {
        var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        d.name = name;
        Destroy(d.GetComponent<Collider>());
        d.GetComponent<MeshRenderer>().sharedMaterial = m;
        d.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        d.transform.SetParent(parent, false);
        d.transform.localPosition = pos;
        d.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 원판이 화면을 보게
        d.transform.localScale = new Vector3(diameter, 0.0005f, diameter);
        return d.transform;
    }

    static Transform ArrowShape(Transform parent, Vector3 pos, float angleZ, Material m)
    {
        var go = new GameObject("Arrow");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0, 0, angleZ);
        var mesh = new Mesh();
        mesh.vertices = new[] { new Vector3(0, 0.012f, 0), new Vector3(0.01f, 0, 0), new Vector3(-0.01f, 0, 0),
                                new Vector3(0.004f, 0, 0), new Vector3(-0.004f, 0, 0), new Vector3(0.004f, -0.008f, 0), new Vector3(-0.004f, -0.008f, 0) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 1, 3, 4, 5, 4, 6, 5, 3, 5, 4, 4, 5, 6 };
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        return go.transform;
    }

    static TextMesh Text(Transform parent, string name, Font font, Vector3 pos, float size, Color color, TextAnchor anchor)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos + new Vector3(0, 0, -0.004f);
        var tm = go.AddComponent<TextMesh>();
        tm.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = CarNavDisplay.TextMaterial(font);
        tm.fontSize = 64;
        tm.characterSize = size;
        tm.anchor = anchor;
        tm.alignment = TextAlignment.Left;
        tm.lineSpacing = 1.1f;
        tm.color = color;
        return tm;
    }
}
