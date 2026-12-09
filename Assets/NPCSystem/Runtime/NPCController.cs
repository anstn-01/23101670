using UnityEngine;

namespace NpcSystem
{
    public enum NPCType { Static, Walking }
    public enum NPCState { Idle, Walking, VehicleDetected, Fallen }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(NPCMovement), typeof(NPCVehicleDetector), typeof(NPCVehicleCollision))]
    [RequireComponent(typeof(NPCRagdoll))]
    public sealed class NPCController : MonoBehaviour
    {
        [SerializeField] private NPCType npcType;
        [SerializeField] private Animator animator;

        private static readonly int Walking = Animator.StringToHash("Walking");
        private NPCMovement movement;
        private NPCVehicleDetector detector;
        private NPCVehicleCollision vehicleCollision;
        private NPCRagdoll ragdoll;
        private bool hasWalkingParameter;
        private NPCPlayerVehicle trackedVehicle;

        // 애니메이션 클립에 몸통 높이 값이 없어 재생하면 엉덩이가 기준점까지 내려가 하체가 바닥에 박힘
        // → 시작할 때(기본 자세) 발 높이를 기억했다가, 애니메이션이 적용된 뒤 발 높이와 비교해 모델을 그만큼 올림
        private Transform model;
        private Vector3 modelRestLocal;
        private float restFootHeight = float.NaN;
        private int groundFixFrames;

        public NPCState State { get; private set; }
        public NPCType Type => npcType;

        private void Awake()
        {
            movement = GetComponent<NPCMovement>();
            detector = GetComponent<NPCVehicleDetector>();
            vehicleCollision = GetComponent<NPCVehicleCollision>();
            ragdoll = GetComponent<NPCRagdoll>();
            if (!animator)
                animator = GetComponentInChildren<Animator>();
            if (animator && animator.runtimeAnimatorController)
            {
                animator.applyRootMotion = false;
                foreach (var parameter in animator.parameters)
                    if (parameter.nameHash == Walking && parameter.type == AnimatorControllerParameterType.Bool)
                        hasWalkingParameter = true;
            }
            movement.SetWalkingEnabled(npcType == NPCType.Walking);
            RecordRestFeet();
        }

        private void RecordRestFeet()
        {
            if (!animator || !animator.isHuman || animator.transform == transform)
                return;
            model = animator.transform;
            modelRestLocal = model.localPosition;
            restFootHeight = FootHeight();
            groundFixFrames = 0;
        }

        // 두 발 중 낮은 쪽 발목 높이 (NPC 기준점 기준, NPC 위쪽 방향)
        private float FootHeight()
        {
            var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (!left || !right)
                return float.NaN;
            float l = Vector3.Dot(left.position - transform.position, transform.up);
            float r = Vector3.Dot(right.position - transform.position, transform.up);
            return Mathf.Min(l, r);
        }

        private void LateUpdate()
        {
            // 애니메이션이 몇 프레임 적용된 뒤 한 번만 높이를 맞춤 (걷는 동안 발이 들릴 때 따라 움직이지 않게)
            if (float.IsNaN(restFootHeight) || !model || State == NPCState.Fallen || groundFixFrames > 2)
                return;
            if (!animator.isActiveAndEnabled || ++groundFixFrames <= 2)
                return;
            model.localPosition = modelRestLocal;
            float animated = FootHeight();
            if (float.IsNaN(animated))
                return;
            float lift = restFootHeight - animated;
            if (Mathf.Abs(lift) > 0.01f && Mathf.Abs(lift) < 1.5f)
                model.position += transform.up * lift;
        }

        private void Start()
        {
            // 씬에서 바닥보다 떠 있게 배치된 경우(모델이 기준점보다 아래에 그려짐) 그 높이를 기억해 두고 걸을 때 유지함
            if (npcType == NPCType.Static)
                movement.MeasureGroundOffset();
        }

        private void FixedUpdate()
        {
            if (State == NPCState.Fallen)
                return;

            bool vehicleNearby;
            bool moving;
            if (npcType == NPCType.Static)
            {
                // 매 프레임 거리를 다시 확인: 차가 Detect/Release 거리 밖으로 멀어지면 따라가기를 멈춤
                trackedVehicle = detector.FindNearbyVehicle();
                vehicleNearby = trackedVehicle != null;
                moving = vehicleNearby && movement.FollowVehicleFront(trackedVehicle);
            }
            else
            {
                vehicleNearby = detector.Sample();
                moving = movement.Tick(vehicleNearby);
            }

            State = vehicleNearby ? NPCState.VehicleDetected : moving ? NPCState.Walking : NPCState.Idle;
            if (animator && hasWalkingParameter)
                animator.SetBool(Walking, moving);
        }

        internal void VehicleImpact(Vector3 point, Vector3 vehicleVelocity)
        {
            if (!isActiveAndEnabled || State == NPCState.Fallen || !ragdoll.CanFall)
                return;

            State = NPCState.Fallen;
            movement.Shutdown();
            detector.enabled = false;
            vehicleCollision.StopListening();
            if (animator)
                animator.enabled = false;
            ragdoll.Activate(point, vehicleVelocity, detector);
        }
    }
}
