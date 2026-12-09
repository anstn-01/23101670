using System.Collections.Generic;
using UnityEngine;

namespace NpcSystem
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class NPCPlayerVehicle : MonoBehaviour
    {
        [SerializeField] private bool playerControlled = true;
        [Tooltip("Optional. Leave empty to use the solid colliders attached to this Rigidbody.")]
        [SerializeField] private Collider[] exteriorColliders;
        [Tooltip("Allow an explicitly assigned trigger as the chassis contact shape.")]
        [SerializeField] private bool allowExteriorTrigger;

        private static readonly Dictionary<Rigidbody, NPCPlayerVehicle> Vehicles = new();
        private Rigidbody body;
        private CarDrive drive;
        internal bool IsPlayerControlled => isActiveAndEnabled && playerControlled;
        private Collider[] allColliders;
        internal static IEnumerable<NPCPlayerVehicle> Active => Vehicles.Values;
        internal Collider[] Exterior => exteriorColliders != null && exteriorColliders.Length > 0
            ? exteriorColliders : allColliders;
        internal Collider[] AllColliders => allColliders;

        public void SetPlayerControlled(bool value)
        {
            playerControlled = value;
            if (isActiveAndEnabled)
                Register();
        }

        private void OnEnable()
        {
            body = GetComponent<Rigidbody>();
            drive = GetComponent<CarDrive>();
            allColliders = GetComponentsInChildren<Collider>(true);
            Register();
        }

        private void OnDisable() => Vehicles.Remove(body);

        private void Register()
        {
            if (playerControlled)
                Vehicles[body] = this;
            else
                Vehicles.Remove(body);
        }

        internal static bool TryFind(Collider collider, out NPCPlayerVehicle vehicle)
        {
            vehicle = null;
            return collider && collider.attachedRigidbody && Vehicles.TryGetValue(collider.attachedRigidbody, out vehicle);
        }

        internal bool TryGetFrontPoint(float clearance, out Vector3 point)
        {
            Vector3 forward = drive ? drive.WorldForward : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            point = body.worldCenterOfMass;
            if (forward.sqrMagnitude < 0.01f)
                return false;

            float front = float.NegativeInfinity;
            Vector3 absForward = new(Mathf.Abs(forward.x), 0f, Mathf.Abs(forward.z));
            foreach (var collider in Exterior)
            {
                if (!IsExterior(collider))
                    continue;
                Bounds bounds = collider.bounds;
                float edge = Vector3.Dot(bounds.center - point, forward) + Vector3.Dot(bounds.extents, absForward);
                front = Mathf.Max(front, edge);
            }

            if (float.IsNegativeInfinity(front))
                return false;
            point += forward * (front + clearance);
            return true;
        }

        internal bool IsExterior(Collider collider)
        {
            if (!collider || !collider.enabled || !collider.gameObject.activeInHierarchy ||
                collider.attachedRigidbody != body)
                return false;
            if (collider.isTrigger && (!allowExteriorTrigger || exteriorColliders == null ||
                System.Array.IndexOf(exteriorColliders, collider) < 0))
                return false;
            if (collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider)
                return true;
            return collider is MeshCollider mesh && mesh.convex;
        }
    }
}
