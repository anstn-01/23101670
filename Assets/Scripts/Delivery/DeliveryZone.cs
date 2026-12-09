// 택배 배달 구역 (하늘색 바닥 구역).
// - 공장(Factory) 구역 1개 + 배송지(Destination) 구역 1~5번에 붙입니다.
// - 차가 구역 안에 들어와 멈추면 "도착", 구역 안 바닥에 택배 상자(BoxSlot)를 내려놓으면 "배달 완료".
// - 하늘색 바닥 / 빛 기둥 / 번호 표시는 실행할 때와 에디터에서 자동으로 그려집니다(씬에 저장되지 않음).
// - 실행 중에는 지금 목표인 구역만 보입니다.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[ExecuteAlways]
public class DeliveryZone : MonoBehaviour
{
    public enum Kind { Factory, Destination }

    [Header("구역")]
    public Kind kind = Kind.Destination;
    [Tooltip("배송지 번호 (1~5)")]
    public int number = 1;
    [Tooltip("바닥 구역 크기 (가로 X, 세로 Z, 미터)")]
    public Vector2 size = new Vector2(7f, 10f);
    [Tooltip("택배/차를 검사하는 높이 (미터)")]
    public float height = 4f;

    [Header("표시")]
    public Color areaColor = new Color(0.35f, 0.85f, 1f, 0.45f);
    public Color beaconColor = new Color(0.35f, 0.85f, 1f, 0.25f);
    public float beaconHeight = 40f;

    public bool IsTarget { get; private set; }

    // 공장 구역은 노란색, 배송지는 하늘색
    Color BaseArea => kind == Kind.Factory ? new Color(1f, 0.85f, 0.3f, areaColor.a) : areaColor;

    Transform visualRoot, area, beacon, label;
    Material areaMat, beaconMat;
    static Font font;

    public string DisplayName => kind == Kind.Factory ? "공장" : number + "번 배송지";

    void OnEnable() { BuildVisual(); ApplyVisual(); }
    void OnDisable() { DestroyVisual(); }

    void OnValidate()
    {
        size = Vector2.Max(size, Vector2.one);
        needsApply = true; // OnValidate 안에서는 오브젝트를 켜고 끄지 않고, 다음 업데이트에서 적용
    }

    bool needsApply;

    void LateUpdate()
    {
        if (visualRoot == null) return;
        if (needsApply) { needsApply = false; ApplyVisual(); }
        // 번호 글자는 항상 카메라를 바라보게
        var cam = Camera.main;
        if (label != null && cam != null)
        {
            Vector3 d = label.position - cam.transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) label.rotation = Quaternion.LookRotation(d);
        }
        // 목표 구역은 살짝 깜빡임
        if (areaMat != null && Application.isPlaying)
        {
            Color c = BaseArea;
            if (IsTarget) c.a = Mathf.Lerp(c.a * 0.6f, Mathf.Min(1f, c.a * 1.6f), 0.5f + 0.5f * Mathf.Sin(Time.time * 4f));
            else c.a = c.a * 0.35f;
            areaMat.color = c;
        }
    }

    // 목표 구역으로 지정/해제 (빛 기둥 표시)
    public void SetTarget(bool on)
    {
        IsTarget = on;
        ApplyVisual();
    }

    // 위치 p 가 구역 안(위에서 봤을 때)에 있는지
    public bool ContainsXZ(Vector3 p, float extra = 0f)
    {
        Vector3 l = transform.InverseTransformPoint(p);
        Vector3 s = transform.lossyScale;
        float hx = size.x * 0.5f / Mathf.Max(0.0001f, Mathf.Abs(s.x)) + extra;
        float hz = size.y * 0.5f / Mathf.Max(0.0001f, Mathf.Abs(s.z)) + extra;
        return Mathf.Abs(l.x) <= hx && Mathf.Abs(l.z) <= hz && l.y > -2f && l.y < height + 2f;
    }

    // 구역 안 바닥에 내려놓인(손에 들려있지 않고, 트럭 짐칸에 실려있지 않은) 택배 상자 찾기
    static readonly Collider[] overlaps = new Collider[128];
    public BoxSlot FindPlacedBox(HashSet<BoxSlot> ignore)
    {
        Vector3 center = transform.position + transform.up * (height * 0.5f);
        Vector3 half = new Vector3(size.x * 0.5f, height * 0.5f, size.y * 0.5f);
        int n = Physics.OverlapBoxNonAlloc(center, half, overlaps, transform.rotation, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var box = overlaps[i].GetComponentInParent<BoxSlot>();
            if (box == null || (ignore != null && ignore.Contains(box))) continue;
            if (box.IsLoadedOnPickup) continue;                       // 아직 트럭 짐칸에 있음
            var grab = box.GetComponent<XRGrabInteractable>();
            if (grab != null && grab.isSelected) continue;            // 아직 손에 들고 있음
            if (!ContainsXZ(box.transform.position)) continue;
            return box;
        }
        return null;
    }

    // 바로 아래 바닥(도로) 높이에 맞추기
    [ContextMenu("바닥에 붙이기")]
    public void SnapToGround()
    {
        Vector3 from = transform.position + Vector3.up * 50f;
        var hits = Physics.RaycastAll(from, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; Vector3 point = transform.position;
        foreach (var h in hits)
        {
            if (h.collider.GetComponentInParent<CarDrive>() != null) continue;
            if (h.collider.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() != null) continue;
            // 맨 위(지붕 등)가 아니라 현재 위치에서 가장 가까운 바닥
            float d = Mathf.Abs(h.point.y - transform.position.y);
            if (d < best) { best = d; point = h.point; }
        }
        if (best < float.MaxValue) transform.position = new Vector3(transform.position.x, point.y, transform.position.z);
    }

    // ---------- 표시 ----------
    void BuildVisual()
    {
        if (visualRoot != null) return;
        var shader = Shader.Find("Sprites/Default");

        visualRoot = new GameObject("ZoneVisual").transform;
        visualRoot.gameObject.hideFlags = HideFlags.HideAndDontSave;
        visualRoot.SetParent(transform, false);

        areaMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        beaconMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

        area = MakePrimitive(PrimitiveType.Quad, "Area", areaMat);
        area.localRotation = Quaternion.Euler(90f, 0f, 0f);

        beacon = MakePrimitive(PrimitiveType.Cylinder, "Beacon", beaconMat);

        var lg = new GameObject("Label");
        lg.hideFlags = HideFlags.HideAndDontSave;
        label = lg.transform;
        label.SetParent(visualRoot, false);
        var tm = lg.AddComponent<TextMesh>();
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = font;
        tm.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        tm.anchor = TextAnchor.LowerCenter;
        tm.alignment = TextAlignment.Center;
        tm.fontSize = 100;
        tm.characterSize = 0.08f;
        tm.color = Color.white;
    }

    Transform MakePrimitive(PrimitiveType type, string name, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.hideFlags = HideFlags.HideAndDontSave;
        var col = go.GetComponent<Collider>();
        if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.transform.SetParent(visualRoot, false);
        return go.transform;
    }

    void ApplyVisual()
    {
        if (visualRoot == null) return;
        Vector3 s = transform.lossyScale;
        Vector3 inv = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(s.x)), 1f / Mathf.Max(0.0001f, Mathf.Abs(s.y)), 1f / Mathf.Max(0.0001f, Mathf.Abs(s.z)));

        area.localPosition = new Vector3(0f, 0.06f * inv.y, 0f);
        area.localScale = new Vector3(size.x * inv.x, size.y * inv.z, 1f);
        areaMat.color = BaseArea;

        beacon.localPosition = new Vector3(0f, beaconHeight * 0.5f * inv.y, 0f);
        beacon.localScale = new Vector3(1.2f * inv.x, beaconHeight * 0.5f * inv.y, 1.2f * inv.z);
        beaconMat.color = kind == Kind.Factory ? new Color(1f, 0.85f, 0.3f, beaconColor.a) : beaconColor;
        beacon.gameObject.SetActive(IsTarget || !Application.isPlaying);

        label.localPosition = new Vector3(0f, 4f * inv.y, 0f);
        label.localScale = inv;
        var tm = label.GetComponent<TextMesh>();
        tm.text = kind == Kind.Factory ? "공장" : number.ToString();

        // 실행 중에는 지금 목표인 구역만 보이게 (바닥/빛기둥/번호 모두)
        if (Application.isPlaying) visualRoot.gameObject.SetActive(IsTarget);
    }

    void DestroyVisual()
    {
        if (visualRoot != null)
        {
            if (Application.isPlaying) Destroy(visualRoot.gameObject); else DestroyImmediate(visualRoot.gameObject);
        }
        if (areaMat != null) { if (Application.isPlaying) Destroy(areaMat); else DestroyImmediate(areaMat); }
        if (beaconMat != null) { if (Application.isPlaying) Destroy(beaconMat); else DestroyImmediate(beaconMat); }
        visualRoot = null; area = beacon = label = null;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = kind == Kind.Factory ? new Color(1f, 0.85f, 0.3f, 0.9f) : new Color(0.35f, 0.85f, 1f, 0.9f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(new Vector3(0f, height * 0.5f, 0f), new Vector3(size.x, height, size.y));
    }
}
