using UnityEngine;
using UnityEngine.Rendering;

// 픽업트럭 짐칸에 상자 싣기 (Tutorial 씬 / demo_city_night 씬의 픽업차량 Variant 공통)
// - 포장(테이프 봉인)된 상자를 짐칸 근처에서 놓으면, 짐칸 바닥 안쪽의 가장 가까운 빈자리에 실림
//   (짐칸 가장자리 밖으로 조금 벗어나거나 조금 높이/낮게 놓아도 안쪽으로 당겨서 실음.
//    이미 상자가 있는 자리면 옆 빈자리, 안 들어가면 90도 돌려서 넣어 봄)
// - 포장된 상자를 들고 트럭 가까이 오면 안내 표시:
//     노란 반투명 = 짐칸 적재 구역,  초록 반투명 상자 = 지금 놓으면 실리는 자리
// Placement bounds come from the inside edges of the pickup's bed.
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshCollider))]
public sealed class PickupCargoBed : MonoBehaviour
{
    [SerializeField] Vector2 floorMin = new Vector2(-0.98f, -2.98f);
    [SerializeField] Vector2 floorMax = new Vector2(0.98f, -0.40f);

    const float DropHeight = 1.8f;       // 짐칸 바닥 위 이 높이(m)까지 들고 놓아도 실림
    const float BelowAllowance = 0.5f;   // 짐칸 바닥보다 이만큼(m) 낮게 들고 있어도 실림
    const float EdgeAllowance = 0.7f;    // 짐칸 가장자리 밖 이 거리(m)까지 놓아도 안쪽으로 당겨 실음
    const float Clearance = 0.015f;
    const float SearchStep = 0.05f;      // 빈자리 찾기 간격(m)
    const float ShowDistance = 3.5f;     // 포장된 상자를 들고 이 거리(m) 안에 오면 안내 표시

    MeshCollider truckBody;
    bool floorKnown; float floorLocalY;
    Transform guide, ghost;
    Material zoneMat, edgeMat, ghostMat;

    void Awake() => truckBody = GetComponent<MeshCollider>();

    float Scale => Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.x));
    float L(float meters) => meters / Scale;   // 월드 m → 트럭 로컬 단위

    internal bool TryPlace(BoxSlot box, out Vector3 localPosition, out Quaternion localRotation)
    {
        localPosition = default;
        localRotation = Quaternion.identity;
        if (!FloorY(out float bottom)) return false;

        Transform cargo = box.transform;
        Vector3 releasedAt = transform.InverseTransformPoint(cargo.position);
        if (releasedAt.x < floorMin.x - L(EdgeAllowance) || releasedAt.x > floorMax.x + L(EdgeAllowance) ||
            releasedAt.z < floorMin.y - L(EdgeAllowance) || releasedAt.z > floorMax.y + L(EdgeAllowance))
            return false;

        Vector3 size = LocalSize(box);
        float releasedBottom = releasedAt.y - size.y * 0.5f;
        if (releasedBottom < bottom - L(BelowAllowance) || releasedBottom > bottom + L(DropHeight))
            return false;

        Vector3 forward = transform.InverseTransformDirection(cargo.forward);
        float quarterTurns = Mathf.Round(Mathf.Atan2(forward.x, forward.z) / (Mathf.PI * 0.5f));
        var want = new Vector2(releasedAt.x, releasedAt.z);

        // 놓은 방향 그대로 → 안 되면 90도 돌려서
        for (int turn = 0; turn < 2; turn++)
        {
            var rot = Quaternion.Euler(0f, (quarterTurns + turn) * 90f, 0f);
            Vector3 aligned = rot * size;
            var half = new Vector2(Mathf.Abs(aligned.x), Mathf.Abs(aligned.z)) * 0.5f;
            if (!FindSpot(want, half, cargo, out Vector2 spot)) continue;
            localRotation = rot;
            localPosition = new Vector3(spot.x, bottom + size.y * 0.5f + 0.005f, spot.y);
            return true;
        }
        return false;
    }

    // 원하는 자리에서 가장 가까운 빈자리 (짐칸 바닥 안쪽)
    bool FindSpot(Vector2 want, Vector2 half, Transform cargo, out Vector2 spot)
    {
        spot = default;
        Vector2 min = floorMin + half, max = floorMax - half;
        if (min.x > max.x || min.y > max.y) return false;
        var c = new Vector2(Mathf.Clamp(want.x, min.x, max.x), Mathf.Clamp(want.y, min.y, max.y));
        if (Free(c, half, cargo)) { spot = c; return true; }

        float step = L(SearchStep), best = float.MaxValue;
        bool found = false;
        for (float x = min.x; x <= max.x + 1e-4f; x += step)
            for (float z = min.y; z <= max.y + 1e-4f; z += step)
            {
                var p = new Vector2(x, z);
                float d = (p - c).sqrMagnitude;
                if (d >= best || !Free(p, half, cargo)) continue;
                best = d; spot = p; found = true;
            }
        return found;
    }

    bool Free(Vector2 p, Vector2 half, Transform cargo)
    {
        foreach (Transform child in transform)
        {
            if (child == cargo || !child.TryGetComponent(out BoxSlot loaded)) continue;
            Vector3 occupied = child.localRotation * LocalSize(loaded);
            Vector3 center = child.localPosition;
            if (Mathf.Abs(p.x - center.x) < half.x + Mathf.Abs(occupied.x) * 0.5f + Clearance &&
                Mathf.Abs(p.y - center.z) < half.y + Mathf.Abs(occupied.z) * 0.5f + Clearance)
                return false;
        }
        return true;
    }

    // 짐칸 바닥 높이 (트럭 로컬). 한 번 재고 기억
    bool FloorY(out float y)
    {
        if (!floorKnown)
        {
            var mid = (floorMin + floorMax) * 0.5f;
            var ray = new Ray(transform.TransformPoint(new Vector3(mid.x, 3f, mid.y)), -transform.up);
            if (truckBody == null || !truckBody.Raycast(ray, out RaycastHit hit, 4f * Mathf.Abs(transform.lossyScale.y))) { y = 0f; return false; }
            floorLocalY = transform.InverseTransformPoint(hit.point).y;
            floorKnown = true;
        }
        y = floorLocalY;
        return true;
    }

    Vector3 LocalSize(BoxSlot box)
    {
        Vector3 world = Vector3.Scale(box.boxSize, box.transform.lossyScale);
        Vector3 scale = transform.lossyScale;
        return new Vector3(Mathf.Abs(world.x / scale.x), Mathf.Abs(world.y / scale.y), Mathf.Abs(world.z / scale.z));
    }

    // ---------- 안내 표시 ----------
    void Update()
    {
        BoxSlot carried = null;
        float bestD = ShowDistance;
        foreach (var b in BoxSlot.All)
        {
            if (b == null || b.IsScanner || !b.IsCarriedSealed) continue;
            float d = DistanceToBed(b.transform.position);
            if (d < bestD) { bestD = d; carried = b; }
        }
        if (carried == null) { if (guide != null && guide.gameObject.activeSelf) guide.gameObject.SetActive(false); return; }

        BuildGuide();
        if (guide == null) return;
        guide.gameObject.SetActive(true);
        bool ok = TryPlace(carried, out Vector3 p, out Quaternion r);
        ghost.gameObject.SetActive(ok);
        if (ok)
        {
            ghost.localPosition = p;
            ghost.localRotation = r;
            ghost.localScale = LocalSize(carried);
        }
    }

    float DistanceToBed(Vector3 world)
    {
        Vector3 l = transform.InverseTransformPoint(world);
        float dx = Mathf.Max(floorMin.x - l.x, 0f, l.x - floorMax.x);
        float dz = Mathf.Max(floorMin.y - l.z, 0f, l.z - floorMax.y);
        return new Vector2(dx, dz).magnitude * Scale;
    }

    void BuildGuide()
    {
        if (guide != null || !FloorY(out float bottom)) return;
        zoneMat = SeeThrough(new Color(1f, 0.85f, 0.15f, 0.22f));
        edgeMat = SeeThrough(new Color(1f, 0.85f, 0.15f, 0.75f));
        ghostMat = SeeThrough(new Color(0.2f, 1f, 0.45f, 0.38f));

        guide = new GameObject("CargoGuide").transform;
        guide.SetParent(transform, false);
        var c = (floorMin + floorMax) * 0.5f;
        var s = floorMax - floorMin;
        float y = bottom + L(0.012f), edge = L(0.04f), th = L(0.004f);
        Piece(guide, "Zone", new Vector3(c.x, y, c.y), new Vector3(s.x, th, s.y), zoneMat);
        Piece(guide, "Edge", new Vector3(floorMin.x, y, c.y), new Vector3(edge, th * 2f, s.y), edgeMat);
        Piece(guide, "Edge", new Vector3(floorMax.x, y, c.y), new Vector3(edge, th * 2f, s.y), edgeMat);
        Piece(guide, "Edge", new Vector3(c.x, y, floorMin.y), new Vector3(s.x, th * 2f, edge), edgeMat);
        Piece(guide, "Edge", new Vector3(c.x, y, floorMax.y), new Vector3(s.x, th * 2f, edge), edgeMat);
        ghost = Piece(guide, "Ghost", Vector3.zero, Vector3.one, ghostMat);
        guide.gameObject.SetActive(false);
    }

    static Transform Piece(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        Destroy(g.GetComponent<Collider>());
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = localScale;
        return g.transform;
    }

    // 반투명 재질 (URP Unlit 투명, 없으면 Sprites/Default)
    static Material SeeThrough(Color c)
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        Material m;
        if (sh != null)
        {
            m = new Material(sh);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", c);
        }
        else
        {
            m = new Material(Shader.Find("Sprites/Default")) { color = c };
        }
        return m;
    }

    void OnDestroy()
    {
        if (zoneMat) Destroy(zoneMat);
        if (edgeMat) Destroy(edgeMat);
        if (ghostMat) Destroy(ghostMat);
    }
}
