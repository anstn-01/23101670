// 시작 메뉴 (MainMenu 씬). 버튼 2개:
//   시작하기 → 도시 맵(demo_city_night)에서 바로 배달 시작
//   연습하기 → 튜토리얼(Tutorial) 맵에서 운전/포장 연습 (끝나면 도시로 이동)
// 고르는 방법
//   VR: 컨트롤러 끝(Poke Point)으로 버튼을 툭 건드리기, 또는 멀리서 가리키고 트리거/그립
//   에디터: 마우스로 버튼 클릭, 또는 키보드 1(시작하기) / 2(연습하기)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class MainMenu : MonoBehaviour
{
    public string startScene = "demo_city_night";
    public string practiceScene = "Tutorial";
    public Transform startButton, practiceButton;
    public TextMesh status;

    static readonly Color Normal = new Color(0.12f, 0.45f, 0.85f), Hover = new Color(1f, 0.75f, 0.15f);

    InputAction trigger;
    Transform hovered;
    bool loading;
    readonly List<Transform> pokePoints = new List<Transform>();   // XR Rig 의 손가락 끝(컨트롤러 끝)
    Transform touchHover;

    void Start()
    {
        Hook(startButton, startScene);
        Hook(practiceButton, practiceScene);
        trigger = new InputAction("Menu Trigger", InputActionType.Button);
        trigger.AddBinding("<XRController>{RightHand}/{TriggerButton}");
        trigger.AddBinding("<XRController>{LeftHand}/{TriggerButton}");
        trigger.Enable();
        foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t.name == "Poke Point") pokePoints.Add(t);
    }

    void OnDestroy() => trigger?.Dispose();

    void Hook(Transform button, string scene)
    {
        if (button == null) return;
        SetColor(button, Normal);
        var si = button.GetComponent<XRSimpleInteractable>();
        if (si == null) return;
        si.selectEntered.AddListener(_ => Go(button, scene));
        si.hoverEntered.AddListener(_ => { hovered = button; SetColor(button, Hover); });
        si.hoverExited.AddListener(_ => { if (hovered == button) hovered = null; SetColor(button, Normal); });
    }

    void Update()
    {
        if (loading) return;

        // VR: 가리킨 상태에서 트리거
        if (hovered != null && trigger.WasPressedThisFrame())
            Go(hovered, hovered == startButton ? startScene : practiceScene);

        // 컨트롤러 끝으로 버튼 건드리기 (가까이 대면 노란색, 닿으면 누름)
        Transform near = null;
        foreach (var b in new[] { startButton, practiceButton })
        {
            if (b == null) continue;
            var col = b.GetComponent<Collider>(); if (col == null) continue;
            var touch = col.bounds; touch.Expand(0.02f);
            var close = col.bounds; close.Expand(0.12f);
            foreach (var p in pokePoints)
            {
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                if (touch.Contains(p.position)) { Go(b, b == startButton ? startScene : practiceScene); return; }
                if (close.Contains(p.position)) near = b;
            }
        }
        if (near != touchHover)
        {
            if (touchHover != null && touchHover != hovered) SetColor(touchHover, Normal);
            touchHover = near;
            if (touchHover != null) SetColor(touchHover, Hover);
        }

        // 키보드
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) Go(startButton, startScene);
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) Go(practiceButton, practiceScene);
        }

        // 마우스 (에디터 Game 뷰)
        var mouse = Mouse.current;
        var cam = Camera.main;
        if (mouse != null && cam != null && mouse.leftButton.wasPressedThisFrame)
        {
            var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (Physics.Raycast(ray, out var hit, 20f))
            {
                if (startButton != null && hit.transform.IsChildOf(startButton)) Go(startButton, startScene);
                else if (practiceButton != null && hit.transform.IsChildOf(practiceButton)) Go(practiceButton, practiceScene);
            }
        }
    }

    void Go(Transform button, string scene)
    {
        if (loading || string.IsNullOrEmpty(scene)) return;
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            if (status != null) status.text = scene + " 씬이 빌드 목록에 없어요";
            return;
        }
        loading = true;
        if (button != null) SetColor(button, Hover);
        if (status != null) status.text = "불러오는 중...";
        GameSfx.PlayButton(button != null ? button.position : transform.position);
        SceneManager.LoadSceneAsync(scene);
    }

    static void SetColor(Transform button, Color c)
    {
        var r = button.GetComponent<Renderer>();
        if (r == null) return;
        var m = r.material;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); else m.color = c;
    }
}
