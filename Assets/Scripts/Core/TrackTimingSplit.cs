using UnityEngine;

namespace Core
{
    /// <summary>Records a shared split without advancing required checkpoints.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TrackTimingSplit : MonoBehaviour
    {
        [SerializeField, Min(0)] private int nextCheckpointIndex;
        private RaceManager race;
        private bool reversed;

        public int NextCheckpointIndex => nextCheckpointIndex;

        internal void Configure(RaceManager manager, int nextCheckpoint)
        {
            nextCheckpointIndex = nextCheckpoint;
            Bind(manager);
        }

        public void Bind(RaceManager manager)
        {
            race = manager;
            GetComponent<BoxCollider>().enabled = manager != null;
        }

        internal void Reverse(int checkpointCount)
        {
            nextCheckpointIndex = checkpointCount - 1 - nextCheckpointIndex;
            reversed = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            Vector3 forward = reversed ? -transform.forward : transform.forward;
            if (race != null && body != null && Vector3.Dot(body.linearVelocity, forward) > 0f)
                race.ReportTimingSplit(body.gameObject, nextCheckpointIndex);
        }
    }
}
