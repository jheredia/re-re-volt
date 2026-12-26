using UnityEngine;

namespace Core
{
    /// <summary>
    /// Ordered trigger bridge. Index zero is first after the grid; the final
    /// configured index completes a lap.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class RaceCheckpoint : MonoBehaviour
    {
        [SerializeField] private RaceManager raceManager;
        [Min(0)]
        [SerializeField] private int checkpointIndex;
        [Tooltip("Optional safe recovery anchor on the road, facing along the circuit.")]
        [SerializeField] private Transform recoveryAnchor;
        private bool reversed;

        public int CheckpointIndex => checkpointIndex;
        public Pose RecoveryPose
        {
            get
            {
                Transform anchor = recoveryAnchor != null ? recoveryAnchor : transform;
                return new Pose(anchor.position, anchor.rotation);
            }
        }

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void Awake()
        {
            if (raceManager == null)
            {
                raceManager = FindAnyObjectByType<RaceManager>();
            }
        }

        public void Configure(RaceManager manager, int index, Transform safeRecoveryAnchor = null,
            bool reverseDirection = false)
        {
            raceManager = manager;
            checkpointIndex = Mathf.Max(0, index);
            recoveryAnchor = safeRecoveryAnchor;
            reversed = reverseDirection;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (raceManager != null)
            {
                if (reversed && (other.attachedRigidbody == null ||
                    Vector3.Dot(other.attachedRigidbody.linearVelocity, transform.forward) >= 0f))
                    return;
                if (raceManager.ReportCheckpoint(other.gameObject, checkpointIndex))
                {
                    Vehicle.VehicleRecovery recovery = other.GetComponentInParent<Vehicle.VehicleRecovery>();
                    if (recovery != null) recovery.RecordCheckpoint(RecoveryPose);
                }
            }
        }
    }
}
