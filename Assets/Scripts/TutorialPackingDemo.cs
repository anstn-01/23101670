// 테스트 영상용 자동 시연 (에디터 전용, 빌드에는 들어가지 않음)
// Recordings/demo_on.txt 첫 줄이 "on" 일 때만, Tutorial 씬 플레이 중에 작동합니다.
// 헤드셋 없이 튜토리얼의 포장 단계를 손 대신 진행해서 보여줍니다. (Tools > Record Box Seal Test 와 같은 방식)
//   트럭이 트랙에서 택배 작업장 입구로 들어가 테이블 옆에 섬 → 테이블 위 물건을 상자에 넣기
//   → 날개 4장 닫기(테이프 자동 포장) → 상자를 들어 짐칸에 싣기 → 다시 탑승
// 화면은 시연용 카메라로 보여줍니다. 튜토리얼 안내판은 플레이어 시선 앞에 그대로 떠 있습니다.
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Unity.XR.CoreUtils;
using UnityEngine;

public class TutorialPackingDemo : MonoBehaviour
{
    static string Flag => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "demo_on.txt"));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!File.Exists(Flag)) return;
        var lines = File.ReadAllLines(Flag);
        if (lines.Length == 0 || !lines[0].Trim().Equals("on", StringComparison.OrdinalIgnoreCase)) return;
        if (GameObject.Find("ParcelSet") == null) return;
        new GameObject("TutorialPackingDemo").AddComponent<TutorialPackingDemo>();
    }

    DrivingTutorial tut; CarDrive car; CarSeat seat; XROrigin origin;
    PickupCargoBed bed;
    Transform area, house;
    Camera cam; Vector3 camPos, camLook; GameObject finger;

    IEnumerator Start()
    {
        yield return new WaitForSeconds(1f);
        tut = FindFirstObjectByType<DrivingTutorial>();
        car = FindFirstObjectByType<CarDrive>();
        seat = FindFirstObjectByType<CarSeat>();
        origin = FindFirstObjectByType<XROrigin>();
        area = GameObject.Find("ParcelSet").transform;
        house = area.parent != null ? area.parent : area;
        bed = FindFirstObjectByType<PickupCargoBed>();
        if (!tut || !car || !origin || !bed) { Debug.LogError("[시연] 필요한 오브젝트가 없어요."); yield break; }

        cam = new GameObject("DemoCam").AddComponent<Camera>();
        cam.depth = 100; cam.fieldOfView = 55f; cam.nearClipPlane = 0.03f;
        finger = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(finger.GetComponent<Collider>());
        finger.transform.localScale = Vector3.one * 0.05f;
        var fm = finger.GetComponent<Renderer>().material;
        var skin = new Color(0.93f, 0.76f, 0.64f);
        if (fm.HasProperty("_BaseColor")) fm.SetColor("_BaseColor", skin); else fm.color = skin;
        finger.SetActive(false);

        // 입구(상인방) 가운데와 바닥 높이
        var lintel = house.Find("Wall Front Lintel");
        Vector3 gate = lintel != null ? lintel.GetComponent<Renderer>().bounds.center : house.position;
        float y = area.position.y - 0.9f;
        var hf = house.Find("Floor"); if (hf != null) y = hf.GetComponent<Renderer>().bounds.center.y;

        BoxSlot box = null; GameObject item = null;
        foreach (Transform c in area)
        {
            if (box == null && c.TryGetComponent(out BoxSlot bs)) box = bs;
            if (item == null && c.name.StartsWith("Item_")) item = c.gameObject;
        }

        // ---------- 1) 트랙에서 작업장 입구로 들어가기 ----------
        JumpTo("연습장으로");
        var carT = car.transform; var crb = car.GetComponent<Rigidbody>();
        float cy = carT.position.y;
        Vector3 p0 = new Vector3(gate.x + 12f, cy, gate.z - 6.0f), p1 = new Vector3(gate.x, cy, gate.z - 6.0f), p2 = new Vector3(gate.x, cy, gate.z + 4.5f);
        SetCar(p0, Vector3.left);
        View(new Vector3(gate.x + 7f, y + 4.5f, gate.z - 14f), new Vector3(gate.x, y + 1.5f, gate.z), true);
        yield return Hold(1.5f);
        for (float t = 0; t < 6f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / 6f);
            Vector3 a1 = Vector3.Lerp(p0, p1, k), a2 = Vector3.Lerp(p1, p2, k);
            Vector3 pos = Vector3.Lerp(a1, a2, k), dir = (a2 - a1);
            SetCar(pos, dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward);
            if (t > 3.5f) View(new Vector3(gate.x + 3.5f, y + 3.2f, gate.z - 4.5f), new Vector3(gate.x - 2f, y + 1.0f, gate.z + 5f), false);
            yield return null;
        }
        SetCar(p2, Vector3.forward);
        yield return WaitStep("물건을 상자에", 6f);
        if (box == null || item == null) { End(); yield break; }

        // ---------- 2) 테이블 위 물건을 상자에 넣기 ----------
        var bt = box.transform;
        View(bt.position + new Vector3(2.6f, 1.6f, 1.4f), Vector3.Lerp(bt.position, item.transform.position, 0.5f), false);
        yield return Hold(2.5f);
        {
            var irb = item.GetComponent<Rigidbody>();
            yield return MoveFinger(item.transform.position + Vector3.up * 0.3f, item.transform.position + Vector3.up * 0.06f, 0.5f);
            if (irb) irb.isKinematic = true;
            Vector3 q0 = item.transform.position, q1 = bt.TransformPoint(new Vector3(0, box.boxSize.y * 0.5f + 0.12f, 0));
            Vector3 off = finger.transform.position - q0;
            for (float t = 0; t < 1.6f; t += Time.deltaTime)
            {
                if (item.transform.parent == bt) break;
                float k = Mathf.SmoothStep(0, 1, t / 1.6f);
                Vector3 p = Vector3.Lerp(q0, q1, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.3f;
                item.transform.position = p; if (irb) irb.position = p;
                finger.transform.position = p + off;
                yield return null;
            }
            if (item.transform.parent != bt && irb) irb.isKinematic = false;
            yield return MoveFinger(finger.transform.position, finger.transform.position + Vector3.up * 0.15f, 0.25f);
        }
        yield return WaitStep("날개 닫아", 4f);
        yield return Hold(1.2f);

        // ---------- 3) 날개 4장 닫기 → 테이프 자동 포장 ----------
        View(bt.position + new Vector3(1.1f, 1.0f, 0.6f), bt.position, false);
        yield return Hold(0.8f);
        var flaps = bt.GetComponentsInChildren<BoxFlap>();
        Array.Sort(flaps, (u, v) => u.over.CompareTo(v.over));
        foreach (var f in flaps) yield return CloseFlap(f);
        finger.SetActive(false);
        for (float t = 0; t < 6f && !box.Sealed; t += Time.deltaTime) yield return null;
        yield return Hold(2.5f);
        yield return WaitStep("짐칸에", 4f);
        yield return Hold(1.2f);

        // ---------- 4) 상자를 들어 짐칸에 싣기 ----------
        Vector3 bedPoint = bed.transform.TransformPoint(new Vector3(0f, 0f, -1.7f));
        View(new Vector3(bedPoint.x - 0.6f, y + 3.6f, bedPoint.z - 3.2f), Vector3.Lerp(bt.position, bedPoint, 0.6f), false);
        yield return Hold(1.0f);
        {
            var brb = bt.GetComponent<Rigidbody>();
            Vector3 b0 = bt.position, b1 = bedPoint - bed.transform.right * 1.2f + Vector3.up * 1.3f;   // 짐칸 옆 가장자리 밖에서 놓아도 안쪽으로 실리는지
            yield return MoveFinger(b0 + Vector3.up * 0.4f, b0 + Vector3.up * (box.boxSize.y * 0.5f + 0.03f), 0.4f);
            var carriedField = typeof(BoxSlot).GetField("demoCarried", BindingFlags.Static | BindingFlags.NonPublic);
            carriedField?.SetValue(null, box);   // 짐칸 안내 표시가 보이게 (손에 든 것처럼)
            for (float t = 0; t < 3.4f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, Mathf.Min(1f, t / 2.2f));   // 2.2초 옮기고 1.2초 짐칸 위에서 멈춤
                Vector3 p = Vector3.Lerp(b0, b1, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.5f;
                bt.position = p; if (brb) { brb.isKinematic = true; brb.position = p; }
                finger.transform.position = p + Vector3.up * (box.boxSize.y * 0.5f + 0.03f);
                yield return new WaitForEndOfFrame();
                if (brb) brb.isKinematic = true;
            }
            finger.SetActive(false);
            carriedField?.SetValue(null, null);
            var f = typeof(BoxSlot).GetField("tryCargoDrop", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f != null) f.SetValue(box, true);
            yield return Hold(0.3f);
            View(bedPoint + new Vector3(2.4f, 2.0f, -1.8f), bedPoint, false);
        }
        yield return WaitStep("다시 운전석", 4f);
        yield return Hold(2.5f);

        // ---------- 5) 다시 탑승 ----------
        if (seat != null)
        {
            if (seat.door != null) seat.door.Open();
            yield return Hold(0.8f);
            seat.Enter();
        }
        yield return WaitStep("결승선", 4f);
        View(new Vector3(gate.x + 4f, y + 2.5f, gate.z - 1f), carT.position + Vector3.up * 1.0f, false);
        yield return Hold(3f);
        End();
    }

    void SetCar(Vector3 pos, Vector3 fwd)
    {
        var rot = Quaternion.LookRotation(fwd, Vector3.up);
        car.transform.SetPositionAndRotation(pos, rot);
        var rb = car.GetComponent<Rigidbody>(); if (rb) { rb.position = pos; rb.rotation = rot; }
    }

    // ---------- 튜토리얼 단계 ----------
    void JumpTo(string titlePart)
    {
        var steps = typeof(DrivingTutorial).GetField("steps", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(tut) as IList;
        var begin = typeof(DrivingTutorial).GetMethod("Begin", BindingFlags.Instance | BindingFlags.NonPublic);
        if (steps == null || begin == null) return;
        for (int i = 0; i < steps.Count; i++)
        {
            var title = steps[i].GetType().GetField("title")?.GetValue(steps[i]) as string;
            if (title != null && title.Contains(titlePart)) { begin.Invoke(tut, new object[] { i }); return; }
        }
    }

    string CurrentTitle()
    {
        var tm = typeof(DrivingTutorial).GetField("title", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(tut) as TextMesh;
        return tm != null ? tm.text : "";
    }

    IEnumerator WaitStep(string titlePart, float timeout)
    {
        for (float t = 0; t < timeout && tut != null && !CurrentTitle().Contains(titlePart); t += Time.deltaTime) yield return null;
    }

    // ---------- 화면 ----------
    void View(Vector3 pos, Vector3 look, bool snap)
    {
        camPos = pos; camLook = look;
        if (snap) cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
        // 플레이어(안내판 기준)는 시연 카메라 조금 앞 왼쪽에서 같은 방향을 봄 → 안내판이 화면 왼쪽에 보임
        Vector3 fwd = Vector3.ProjectOnPlane(look - pos, Vector3.up).normalized;
        Vector3 left = Vector3.Cross(fwd, Vector3.up).normalized;
        Vector3 eye = pos + fwd * 0.5f + left * 0.75f;
        eye.y = area.position.y - 0.85f + 1.65f;
        if (seat == null || !seat.IsSeated)
        {
            origin.MatchOriginUpCameraForward(Vector3.up, fwd);
            origin.MoveCameraToWorldLocation(eye);
        }
    }

    void LateUpdate()
    {
        if (cam == null) return;
        var target = Quaternion.LookRotation(camLook - camPos, Vector3.up);
        float k = 1f - Mathf.Exp(-3f * Time.deltaTime);
        cam.transform.position = Vector3.Lerp(cam.transform.position, camPos, k);
        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, target, k);
    }

    // ---------- 손 ----------
    IEnumerator Hold(float sec) { for (float t = 0; t < sec; t += Time.deltaTime) yield return null; }

    IEnumerator MoveFinger(Vector3 from, Vector3 to, float dur)
    {
        finger.SetActive(true);
        for (float t = 0; t < dur; t += Time.deltaTime)
        {
            finger.transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, t / dur));
            yield return null;
        }
        finger.transform.position = to;
    }

    IEnumerator Press(Transform btn, Action press)
    {
        Vector3 outward = btn.forward;
        Vector3 face = btn.position + outward * 0.11f;
        finger.SetActive(true);
        bool pressed = false;
        for (float t = 0; t < 0.8f; t += Time.deltaTime)
        {
            float k = 1f - Mathf.Abs(t / 0.4f - 1f);
            finger.transform.position = face + outward * Mathf.Lerp(0.3f, 0.015f, Mathf.SmoothStep(0, 1, k));
            if (!pressed && t >= 0.4f) { press(); pressed = true; }
            yield return null;
        }
        if (!pressed) press();
        finger.SetActive(false);
    }

    IEnumerator CloseFlap(BoxFlap f)
    {
        float from = f.angle;
        yield return MoveFinger(f.TipWorld(from, 1f) + Vector3.up * 0.15f, f.TipWorld(from, 1f), 0.25f);
        for (float t = 0; t <= 0.6f; t += Time.deltaTime)
        {
            Vector3 p = f.TipWorld(Mathf.Lerp(from, 0f, Mathf.SmoothStep(0, 1, t / 0.6f)), 1f);
            finger.transform.position = p; f.Drive(p);
            yield return null;
        }
        f.Drive(f.TipWorld(0f, 1f));
        yield return null;
        f.Release();
        yield return MoveFinger(finger.transform.position, finger.transform.position + Vector3.up * 0.07f, 0.15f);
    }

    void End()
    {
        Debug.Log("[시연] 포장/적재 시연 끝");
        UnityEditor.EditorApplication.isPlaying = false;
    }
}
#endif
