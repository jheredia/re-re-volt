using UnityEngine;
using Vehicle;

namespace Presentation
{
    /// <summary>Recover a racer who falls into a gap underneath an authored driving surface.</summary>
    [RequireComponent(typeof(BoxCollider))]
    [DisallowMultipleComponent]
    public sealed class TrackRecoveryVolume : MonoBehaviour
    {
        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (body != null && body.TryGetComponent(out VehicleRecovery recovery))
                recovery.TryRecover();
        }
    }
}
