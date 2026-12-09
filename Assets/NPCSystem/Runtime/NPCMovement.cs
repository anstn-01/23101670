using System;
using UnityEngine;
using UnityEngine.AI;

namespace NpcSystem
{
    [DisallowMultipleComponent]
    public sealed class NPCMovement : MonoBehaviour
    {
        [SerializeField] private NavMeshAgent agent;
        [SerializeField, Min(0f)] private float moveSpeed = 1.5f;
        [SerializeField, Min(0f)] private float rotationSpeed = 540f;
        [SerializeField] private Transform[] waypoints = Array.Empty<Transform>();
        [SerializeField] private bool loop = true;
        [SerializeField] private bool showGizmos = true;

        private int waypointIndex;
        private bool hasDestination;
        private bool finished;
        private float retryAt;
        private float groundOffset;
        private Rigidbody body;
        private readonly RaycastHit[] vehiclePathHits = new RaycastHit[16];

        internal void SetWalkingEnabled(bool walking)
        {
            body = GetComponent<Rigidbody>();
            if (!agent)
                agent = GetComponent<NavMeshAgent>();
            if (!agent)
                return;
            if (!walking)
            {
                agent.enabled = false;
                return;
            }
            agent.speed = moveSpeed;
            agent.updateRotation = false;
        }

        internal bool Tick(bool paused)
        {
            if (!enabled || !agent || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                return false;

            if (agent.isStopped != paused)
                agent.isStopped = paused;
            if (paused || finished || waypoints.Length == 0)
                return false;

            if (hasDestination && !agent.pathPending)
            {
                if (agent.pathStatus != NavMeshPathStatus.PathComplete)
                {
                    agent.ResetPath();
                    hasDestination = false;
                    retryAt = Time.time + 0.5f;
                }
                else if (agent.remainingDistance <= agent.stoppingDistance + 0.07f)
                {
                    agent.ResetPath();
                    hasDestination = false;
                    Advance();
                }
            }

            if (!hasDestination && !finished && Time.time >= retryAt)
            {
                for (int i = 0; i < waypoints.Length && !finished; i++)
                {
                    var target = waypoints[waypointIndex];
                    if (target && NavMesh.SamplePosition(target.position, out var hit, 1f,
                        new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask }))
                    {
                        hasDestination = agent.SetDestination(hit.position);
                        retryAt = Time.time + 0.5f;
                        break;
                    }
                    Advance();
                }
            }

            Vector3 velocity = agent.velocity;
            velocity.y = 0;
            if (velocity.sqrMagnitude < 0.01f)
                return false;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(velocity), rotationSpeed * Time.fixedDeltaTime);
            return true;
        }

        internal bool FollowVehicleFront(NPCPlayerVehicle vehicle)
        {
            const float clearance = 1.2f;
            const float stopTolerance = 0.2f;
            if (!isActiveAndEnabled || !body || !vehicle.TryGetFrontPoint(clearance, out var target))
                return false;

            // 회전은 바꾸지 않고, NPC가 바라보는 방향(앞)으로만 이동.
            // 차 앞 지점까지의 거리를 NPC 앞 방향으로 잰 만큼만 걸어감 (차 앞 지점이 뒤쪽이면 움직이지 않음)
            Vector3 position = body.position;
            Vector3 forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                return false;
            forward.Normalize();
            float along = Vector3.Dot(target - position, forward);
            float step = Mathf.Min(moveSpeed * Time.fixedDeltaTime, along);
            if (along <= stopTolerance || step <= 0f)
                return false;

            return TryStep(position, forward, step, false);
        }

        // 기준점이 바닥에서 얼마나 떠 있는지 잼 (위로 0.3m 보다 높은 물체와 자기 몸은 무시)
        internal void MeasureGroundOffset()
        {
            const float above = 0.3f;
            const float below = 3f;
            Vector3 position = body ? body.position : transform.position;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * above, Vector3.down, vehiclePathHits,
                above + below, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = vehiclePathHits[i];
                if (hit.normal.y < 0.65f || hit.collider.transform.IsChildOf(transform) ||
                    (hit.rigidbody && !hit.rigidbody.isKinematic))
                    continue;
                bestY = Mathf.Max(bestY, hit.point.y);
            }
            groundOffset = float.IsNegativeInfinity(bestY) ? 0f : Mathf.Clamp(position.y - bestY, 0f, 1.5f);
        }

        private bool TryStep(Vector3 position, Vector3 direction, float distance, bool rotate = true)
        {
            const float maxStepUp = 0.3f;
            const float maxStepDown = 0.45f;
            const float radius = 0.25f;
            Vector3 feet = position - Vector3.up * groundOffset;
            Vector3 next = feet + direction * distance;
            if (!Physics.Raycast(next + Vector3.up * maxStepUp, Vector3.down, out var ground,
                    maxStepUp + maxStepDown, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                ground.normal.y < 0.65f || (ground.rigidbody && !ground.rigidbody.isKinematic))
                return false;

            // Leave room below the sweep for sidewalks and curbs.
            Vector3 bottom = feet + Vector3.up * (maxStepUp + radius);
            int count = Physics.CapsuleCastNonAlloc(bottom, feet + Vector3.up * 1.45f, radius,
                direction, vehiclePathHits, distance + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider hit = vehiclePathHits[i].collider;
                if (hit.attachedRigidbody == body)
                    continue;
                if (!hit.isTrigger || (NPCPlayerVehicle.TryFind(hit, out var blocker) && blocker.IsExterior(hit)))
                    return false;
            }

            body.MovePosition(ground.point + Vector3.up * groundOffset);
            if (rotate)
                body.MoveRotation(Quaternion.RotateTowards(body.rotation,
                    Quaternion.LookRotation(direction), rotationSpeed * Time.fixedDeltaTime));
            return true;
        }

        private void Advance()
        {
            if (waypointIndex + 1 < waypoints.Length)
                waypointIndex++;
            else if (loop)
                waypointIndex = 0;
            else
                finished = true;
        }

        internal void Shutdown()
        {
            if (agent)
                agent.enabled = false;
            enabled = false;
        }

        private void OnDrawGizmosSelected()
        {
            if (!showGizmos || waypoints == null)
                return;
            Gizmos.color = Color.cyan;
            Transform first = null;
            Transform previous = null;
            foreach (var waypoint in waypoints)
            {
                if (!waypoint)
                    continue;
                Gizmos.DrawSphere(waypoint.position, 0.12f);
                if (previous)
                    Gizmos.DrawLine(previous.position, waypoint.position);
                if (!first)
                    first = waypoint;
                previous = waypoint;
            }
            if (loop && previous && first && previous != first)
                Gizmos.DrawLine(previous.position, first.position);
        }
    }
}
