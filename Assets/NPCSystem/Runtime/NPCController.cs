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
