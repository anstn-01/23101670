using System;
using UnityEngine;

namespace NpcSystem
{
    [DisallowMultipleComponent]
    public sealed class NPCRagdoll : MonoBehaviour
    {
        [SerializeField] private bool enableRagdoll = true;
        [SerializeField, Min(0f)] private float impactStrength = 0.35f;
        [SerializeField, Min(0f)] private float maximumImpact = 3.5f;
        [SerializeField] private Rigidbody hips;
        [SerializeField] private Rigidbody[] bodies = Array.Empty<Rigidbody>();
        [SerializeField] private Collider[] boneColliders = Array.Empty<Collider>();

        public bool Active { get; private set; }
        internal bool CanFall => isActiveAndEnabled && enableRagdoll && hips && bodies.Length > 0;

        private void Awake()
        {
            foreach (var collider in boneColliders)
                if (collider)
                    collider.enabled = false;
            foreach (var body in bodies)
                if (body)
                {
                    body.isKinematic = true;
                    body.detectCollisions = false;
                    body.interpolation = RigidbodyInterpolation.None;
                }
        }

        internal void Activate(Vector3 point, Vector3 vehicleVelocity, NPCVehicleDetector detector)
        {
            if (Active || !CanFall)
                return;
            Active = true;

            foreach (var body in bodies)
            {
                if (!body)
                    continue;
                body.isKinematic = false;
                body.detectCollisions = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }

            for (int i = 0; i < boneColliders.Length; i++)
            {
                var collider = boneColliders[i];
                if (!collider)
                    continue;
                collider.enabled = true;
                detector.IgnoreVehicleContacts(collider);
                for (int j = 0; j < i; j++)
                    if (boneColliders[j])
                        Physics.IgnoreCollision(collider, boneColliders[j]);
            }

            Vector3 velocity = Vector3.ProjectOnPlane(vehicleVelocity, Vector3.up);
            Vector3 push = Vector3.ClampMagnitude(velocity * impactStrength, maximumImpact);
            if (maximumImpact > 0f && impactStrength > 0f && push.sqrMagnitude < 0.09f)
                push = velocity.normalized * Mathf.Min(0.3f, maximumImpact);

            hips.AddForce(push, ForceMode.VelocityChange);
            // Apply a small torque so side impacts topple the torso without a large upward kick.
            Vector3 lever = Vector3.ClampMagnitude(point - hips.worldCenterOfMass, 0.35f);
            hips.AddTorque(Vector3.Cross(lever + Vector3.up * 0.15f, push), ForceMode.VelocityChange);
        }
    }
}
