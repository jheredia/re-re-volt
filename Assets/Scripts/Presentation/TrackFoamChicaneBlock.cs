using Core;
using UnityEngine;

namespace Presentation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public sealed class TrackFoamChicaneBlock : MonoBehaviour
    {
        private RaceManager authority;
        private Rigidbody body;
        private Pose start, remote;
        private RaceManager.RaceState raceState;
        private bool receiving;

        public Vector3 Displacement => body.position - start.position;
        public Quaternion Rotation => body.rotation;

        private void Awake() => CaptureStart();

        private void CaptureStart()
        {
            if (body != null) return;
            body = GetComponent<Rigidbody>();
            start = new Pose(transform.position, transform.rotation);
        }

        public void Bind(RaceManager race)
        {
            CaptureStart();
            authority = race;
            receiving = false;
            SetDynamic(false);
            if (Application.isPlaying) ResetPose();
            GetComponent<BoxCollider>().enabled = race != null;
            raceState = race != null ? race.CurrentState : RaceManager.RaceState.Idle;
            SetDynamic(race != null && race.RaceRunning);
        }

        private void FixedUpdate()
        {
            if (authority == null || raceState == authority.CurrentState) return;
            raceState = authority.CurrentState;
            SetDynamic(raceState == RaceManager.RaceState.Racing);
            if (raceState is RaceManager.RaceState.Idle or RaceManager.RaceState.Countdown) ResetPose();
        }

        private void SetDynamic(bool simulate)
        {
            if (!simulate && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = !simulate;
        }

        private void ResetPose()
        {
            body.position = start.position;
            body.rotation = start.rotation;
        }

        public void PresentPose(Vector3 displacement, Quaternion rotation)
        {
            if (authority != null) return;
            if (!receiving) body.interpolation = RigidbodyInterpolation.None;
            remote = new Pose(start.position + displacement, rotation);
            receiving = true;
        }

        private void LateUpdate()
        {
            if (!receiving) return;
            float blend = 1f - Mathf.Exp(-24f * Time.unscaledDeltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, remote.position, blend),
                Quaternion.Slerp(transform.rotation, remote.rotation, blend));
        }
    }
}
