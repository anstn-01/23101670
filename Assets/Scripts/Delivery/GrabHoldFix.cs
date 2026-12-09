// 택배 상자(BoxSlot) 잡기 보정. (실행하면 자동으로 켜짐, 씬에 배치할 필요 없음)
// - 상자는 원래처럼 레이로 멀리서도 잡을 수 있고, 잡으면 컨트롤러 앞으로 끌려옴
//   (컨트롤러에 딱 붙지 않고 holdDistance 만큼 앞에 떨어진 채로 들림)
// - 상자를 가리키거나 잡고 있는 손은 "조이스틱으로 물건 밀고 당기기"를 잠시 꺼서, 상자를 든 채로 이동/회전 가능
//   (XRI 기본은 레이로 잡은 동안 그 손의 이동/회전을 꺼버림). 상자에서 손을 떼면 원래대로 돌아감
// - 다른 물건/안경 등은 원래 설정 그대로
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class GrabHoldFix : MonoBehaviour
{
    static GrabHoldFix instance;
    [Tooltip("상자를 잡았을 때 컨트롤러와 상자 사이 거리 (m)")]
    public static float holdDistance = 0.2f;
    readonly HashSet<XRGrabInteractable> boxes = new HashSet<XRGrabInteractable>();
    readonly Dictionary<object, bool> engaged = new Dictionary<object, bool>(); // 인터랙터 → 원래 조작 설정
    readonly List<object> tmp = new List<object>();
    float next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("GrabHoldFix");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GrabHoldFix>();
    }

    void Update()
    {
        if (Time.time >= next)
        {
            next = Time.time + 0.3f;   // 컨베이어에서 새로 나온 상자 등록
            foreach (var box in BoxSlot.All)
            {
                if (box == null || box.IsScanner) continue;
                var g = box.GetComponent<XRGrabInteractable>();
                if (g == null || boxes.Contains(g)) continue;
                boxes.Add(g);
                SetEnum(g, "farAttachMode", "Near");          // 레이로 잡아도 손 가까이로
                g.hoverEntered.AddListener(a => Engage(a.interactorObject));
                g.selectEntered.AddListener(a => Engage(a.interactorObject));
                g.selectEntered.AddListener(a => KeepDistance(g, a.interactorObject));
            }
            boxes.RemoveWhere(x => x == null);
        }

        // 더 이상 상자를 가리키거나 잡고 있지 않은 손은 원래 설정으로 복구
        if (engaged.Count == 0) return;
        tmp.Clear();
        foreach (var kv in engaged) if (!StillOnBox(kv.Key)) tmp.Add(kv.Key);
        foreach (var it in tmp)
        {
            SetManipulation(it, engaged[it]);
            engaged.Remove(it);
        }
    }

    void Engage(object interactor)
    {
        if (interactor == null || engaged.ContainsKey(interactor)) return;
        bool? original = GetManipulation(interactor);
        if (original == null) return;
        engaged[interactor] = original.Value;
        SetManipulation(interactor, false);
    }

    // 잡은 지점(상자 쪽 잡기 기준점)을 손 쪽으로 holdDistance 만큼 옮김
    // → 그 기준점이 컨트롤러에 맞춰지므로 상자는 컨트롤러 앞쪽으로 그만큼 떨어져서 들림
    static void KeepDistance(XRGrabInteractable g, IXRSelectInteractor interactor)
    {
        if (g == null || interactor == null || holdDistance <= 0f) return;
        var objAttach = g.GetAttachTransform(interactor);
        var handAttach = interactor.GetAttachTransform(g);
        if (objAttach == null || handAttach == null || objAttach == g.transform) return;
        objAttach.position -= handAttach.forward * holdDistance;
    }

    bool StillOnBox(object interactor)
    {
        if (interactor is Object uo && uo == null) return false;
        if (interactor is IXRSelectInteractor si)
            foreach (var s in si.interactablesSelected) if (s is XRGrabInteractable g && boxes.Contains(g)) return true;
        if (interactor is IXRHoverInteractor hi)
            foreach (var h in hi.interactablesHovered) if (h is XRGrabInteractable g && boxes.Contains(g)) return true;
        return false;
    }

    // ---- 인터랙터의 "조이스틱으로 잡은 물건 조작" 설정 (XRI 버전 차이 때문에 리플렉션) ----
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static object AttachController(object interactor)
    {
        var p = interactor.GetType().GetProperty("interactionAttachController", F);
        return p != null ? p.GetValue(interactor) : null;
    }

    static bool? GetManipulation(object interactor)
    {
        var ac = AttachController(interactor);
        if (ac != null)
        {
            var p = ac.GetType().GetProperty("useManipulationInput", F);
            if (p != null && p.PropertyType == typeof(bool)) return (bool)p.GetValue(ac);
        }
        var rp = interactor.GetType().GetProperty("manipulateAttachTransform", F);   // XRRayInteractor
        if (rp != null && rp.PropertyType == typeof(bool)) return (bool)rp.GetValue(interactor);
        return null;
    }

    static void SetManipulation(object interactor, bool value)
    {
        if (interactor is Object uo && uo == null) return;
        var ac = AttachController(interactor);
        if (ac != null)
        {
            var p = ac.GetType().GetProperty("useManipulationInput", F);
            if (p != null && p.CanWrite) { p.SetValue(ac, value); return; }
        }
        var rp = interactor.GetType().GetProperty("manipulateAttachTransform", F);
        if (rp != null && rp.CanWrite) rp.SetValue(interactor, value);
    }

    static void SetEnum(object o, string name, string valueName)
    {
        for (var t = o.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
        {
            var p = t.GetProperty(name, F);
            if (p != null && p.PropertyType.IsEnum && p.CanWrite && System.Enum.IsDefined(p.PropertyType, valueName))
            { p.SetValue(o, System.Enum.Parse(p.PropertyType, valueName)); return; }
        }
    }
}
