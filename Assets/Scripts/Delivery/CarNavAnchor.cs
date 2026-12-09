// 차량 내비 화면 자리 표시. 픽업차량 아래에 두면 CarNavDisplay 가 이 위치/방향/크기로 화면을 붙입니다.
// - 파란 앞면이 운전자 쪽을 보게 두세요 (Z 축이 운전자 반대쪽).
// - 에디터에서 위치/회전을 직접 옮겨서 조절할 수 있고, Scene 뷰에 화면 크기가 하늘색 사각형으로 보입니다.
using UnityEngine;

public class CarNavAnchor : MonoBehaviour
{
    [Tooltip("화면 크기 (가로, 세로 m)")]
    public Vector2 screenSize = new Vector2(0.34f, 0.22f);

    void OnDrawGizmos()
    {
        if (Application.isPlaying) return; // 실행 중엔 실제 화면이 보이니까 표시 안 함
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.35f);
        Gizmos.DrawCube(Vector3.zero, new Vector3(screenSize.x, screenSize.y, 0.002f));
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 1f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(screenSize.x, screenSize.y, 0.002f));
    }
}
