using UnityEngine;

namespace NpcSystem
{
    [DisallowMultipleComponent]
    public sealed class NPCVehicleCollision : MonoBehaviour
    {
        [SerializeField] private bool detectCollisions = true;
        [SerializeField] private Collider standingCollider;
        private NPCController controller;

        private void Awake()
        {
            controller = GetComponent<NPCController>();
            if (!standingCollider)
                standingCollider = GetComponent<CapsuleCollider>();
            if (standingCollider)
                standingCollider.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other) => HandleContact(other);
        private void OnTriggerStay(Collider other) => HandleContact(other);

        private void HandleContact(Collider other)
        {
            if (!enabled || !detectCollisions || !controller || !standingCollider ||
                !standingCollider.enabled ||
                !NPCPlayerVehicle.TryFind(other, out var playerVehicle) || !playerVehicle.IsExterior(other))
                return;

            Vector3 point = other.ClosestPoint(standingCollider.bounds.center);
            var vehicle = other.attachedRigidbody;
            Vector3 velocity = vehicle.GetPointVelocity(point);
            if (Vector3.ProjectOnPlane(velocity, Vector3.up).sqrMagnitude < 0.04f)
            {
                Vector3 outward = transform.position - vehicle.worldCenterOfMass;
                outward.y = 0f;
                velocity = outward.sqrMagnitude > 0.0001f ? outward.normalized : transform.forward;
            }
            controller.VehicleImpact(point, velocity);
        }

        internal void StopListening()
        {
            enabled = false;
            if (standingCollider)
                standingCollider.enabled = false;
        }
    }
}
