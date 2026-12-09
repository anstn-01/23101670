using UnityEngine;

namespace NpcSystem
{
    [DisallowMultipleComponent]
    public sealed class NPCVehicleDetector : MonoBehaviour
    {
        [SerializeField] private bool detectVehicles = true;
        [SerializeField, Min(0f)] private float detectDistance = 2f;
        [SerializeField, Min(0f)] private float releaseDistance = 2.3f;
        [SerializeField] private Vector3 localProbe = new(0f, 0.55f, 0f);
        [SerializeField] private bool showGizmos = true;

        private bool vehicleNearby;

        internal bool Sample() => FindNearbyVehicle() != null;

        internal NPCPlayerVehicle FindNearbyVehicle()
        {
            if (!isActiveAndEnabled || !detectVehicles)
            {
                vehicleNearby = false;
                return null;
            }

            Vector3 probe = transform.TransformPoint(localProbe);
            float limit = vehicleNearby ? Mathf.Max(releaseDistance, detectDistance) : detectDistance;
            float limitSquared = limit * limit;
            foreach (var vehicle in NPCPlayerVehicle.Active)
            {
                foreach (var collider in vehicle.Exterior)
                {
                    if (!vehicle.IsExterior(collider) || collider.bounds.SqrDistance(probe) > limitSquared)
                        continue;
                    if ((collider.ClosestPoint(probe) - probe).sqrMagnitude <= limitSquared)
                    {
                        vehicleNearby = true;
                        return vehicle;
                    }
                }
            }
            vehicleNearby = false;
            return null;
        }

        internal void IgnoreVehicleContacts(Collider boneCollider)
        {
            foreach (var vehicle in NPCPlayerVehicle.Active)
                foreach (var collider in vehicle.AllColliders)
                    if (collider && collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(boneCollider, collider);
        }

        private void OnDrawGizmosSelected()
        {
            if (!showGizmos || !detectVehicles)
                return;
            var center = transform.TransformPoint(localProbe);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(center, detectDistance);
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(center, Mathf.Max(detectDistance, releaseDistance));
        }
    }
}
