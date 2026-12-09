using UnityEngine;

namespace NpcSystem
{
    [DefaultExecutionOrder(1200)]
    [RequireComponent(typeof(NPCPlayerVehicle))]
    public sealed class NPCDemoCityVehicle : MonoBehaviour
    {
        [SerializeField] private CarSeat seat;
        private NPCPlayerVehicle marker;
        private bool wasSeated;

        private void Awake() => marker = GetComponent<NPCPlayerVehicle>();

        private void FixedUpdate()
        {
            bool isSeated = seat && seat.IsSeated;
            if (isSeated == wasSeated)
                return;
            wasSeated = isSeated;
            marker.SetPlayerControlled(isSeated);
        }

        private void OnDisable()
        {
            if (marker)
                marker.SetPlayerControlled(false);
            wasSeated = false;
        }
    }
}
