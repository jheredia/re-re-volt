using Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Presentation
{
    /// <summary>A load-sensitive pivot with hinged approaches that follow both ends of the deck.</summary>
    [DisallowMultipleComponent]
    public sealed class TrackTeeterBridge : MonoBehaviour
    {
        internal const float HalfDeck = 2.1f;
        internal const float HalfFootprint = 3.75f;
        internal const float PivotHeight = .32f;
        [SerializeField] private Rigidbody deck, entryRamp, exitRamp;
        [SerializeField, Range(1f, 7f)] private float maximumTilt = 6f;
        [SerializeField, Min(.05f)] private float loadedResponse = .26f;
        [SerializeField, Min(.05f)] private float returnTime = .55f;

        private readonly Collider[] contacts = new Collider[16];
        private readonly Rigidbody[] weighedVehicles = new Rigidbody[16];
        private RaceManager authority;
        private Vector3 pivot;
        private float halfWidth, tilt, tiltVelocity, remoteTilt;
        private int chassisMask;
        private bool receiving;

        public float Tilt => tilt;

        internal void Configure(Rigidbody plank, Rigidbody entry, Rigidbody exit)
        {
            deck = plank;
            entryRamp = entry;
            exitRamp = exit;
            Bind(null);
        }

        public void Bind(RaceManager race)
        {
            if (deck == null || entryRamp == null || exitRamp == null) return;
            authority = race;
            chassisMask = LayerMask.GetMask("VehicleChassis");
            receiving = false;
            pivot = deck.transform.localPosition;
            halfWidth = deck.GetComponent<BoxCollider>().size.x * .5f;
            tilt = tiltVelocity = remoteTilt = 0f;
            deck.GetComponent<BoxCollider>().enabled = race != null;
            entryRamp.GetComponent<BoxCollider>().enabled = race != null;
            exitRamp.GetComponent<BoxCollider>().enabled = race != null;
            SetPose(false);
        }

        public void PresentTilt(float angle)
        {
            if (authority != null || deck == null || entryRamp == null || exitRamp == null) return;
            remoteTilt = Mathf.Clamp(angle, -maximumTilt, maximumTilt);
            receiving = true;
        }

        private void FixedUpdate()
        {
            if (authority == null) return;
            float limit = Mathf.Min(maximumTilt, Mathf.Atan2(Mathf.Max(0f, pivot.y - .04f), HalfDeck) * Mathf.Rad2Deg);
            float load = authority.RaceRunning ? ReadLoad() : 0f;
            float target = Mathf.Clamp(load * 1.9f, -1f, 1f) * limit;
            float next = Mathf.SmoothDamp(tilt, target, ref tiltVelocity,
                load == 0f ? returnTime : loadedResponse, 38f, Time.fixedDeltaTime);
            if (Mathf.Abs(next - target) < .001f && Mathf.Abs(tiltVelocity) < .02f)
            {
                next = target;
                tiltVelocity = 0f;
            }
            if (next == tilt) return;
            tilt = next;
            SetPose(true);
        }

        private void LateUpdate()
        {
            if (!receiving) return;
            float next = Mathf.Abs(tilt - remoteTilt) < .001f ? remoteTilt :
                Mathf.Lerp(tilt, remoteTilt, 1f - Mathf.Exp(-23f * Time.unscaledDeltaTime));
            if (next == tilt) return;
            tilt = next;
            SetPose(false);
        }

        private float ReadLoad()
        {
            int count = gameObject.scene.GetPhysicsScene().OverlapBox(
                transform.TransformPoint(pivot + Vector3.up * .6f), new Vector3(halfWidth, .95f, HalfDeck + .3f),
                contacts, transform.rotation, chassisMask, QueryTriggerInteraction.Ignore);
            int weighed = 0;
            float load = 0f;
            for (int i = 0; i < count; i++)
            {
                Rigidbody car = contacts[i].attachedRigidbody;
                if (car == null || !authority.TryGetRacer(car.gameObject, out RacerState racer) || racer.IsFinished ||
                    System.Array.IndexOf(weighedVehicles, car, 0, weighed) >= 0) continue;
                Vector3 relative = transform.InverseTransformPoint(car.worldCenterOfMass) - pivot;
                float surfaceY = -relative.z * Mathf.Tan(tilt * Mathf.Deg2Rad);
                if (Mathf.Abs(relative.x) > halfWidth || Mathf.Abs(relative.z) > HalfDeck ||
                    relative.y < surfaceY - .12f || relative.y > surfaceY + 1.2f) continue;
                weighedVehicles[weighed++] = car;
                load += relative.z / HalfDeck;
            }
            return load;
        }

        private void SetPose(bool simulate)
        {
            Quaternion pitch = Quaternion.Euler(tilt, 0f, 0f);
            Apply(deck, pivot, pitch);
            Vector3 span = pitch * (Vector3.forward * HalfDeck);
            SetRamp(entryRamp, Vector3.back * HalfFootprint, pivot - span);
            SetRamp(exitRamp, pivot + span, Vector3.forward * HalfFootprint);

            void SetRamp(Rigidbody ramp, Vector3 a, Vector3 b)
            {
                Vector3 span = b - a;
                ramp.transform.localScale = new Vector3(1f, 1f, span.magnitude + .04f);
                Apply(ramp, (a + b) * .5f, Quaternion.LookRotation(span));
            }

            void Apply(Rigidbody body, Vector3 at, Quaternion rotation)
            {
                if (simulate)
                {
                    body.MovePosition(transform.TransformPoint(at));
                    body.MoveRotation(transform.rotation * rotation);
                }
                else body.transform.SetLocalPositionAndRotation(at, rotation);
            }
        }
    }
}
