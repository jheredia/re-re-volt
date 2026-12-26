using System.Collections.Generic;
using Core;
using UnityEngine;

namespace Presentation
{
    public enum TrackSweepDirection { Clockwise, Counterclockwise }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public sealed class TrackSweeper : MonoBehaviour
    {
        [SerializeField, Range(InGameTrackPropKit.MinimumSweeperRpm, InGameTrackPropKit.MaximumSweeperRpm)]
        private float speedRpm = InGameTrackPropKit.DefaultSweeperRpm;
        [SerializeField] private TrackSweepDirection spinDirection;
        [SerializeField, Min(0f)] private float maximumPushSpeed = 2.8f;

        private readonly Dictionary<Rigidbody, float> nextHit = new();
        private RaceManager authority;
        private Rigidbody pivot;
        private Quaternion startRotation;

        public float SignedRpm => spinDirection == TrackSweepDirection.Clockwise ? speedRpm : -speedRpm;

        internal void Configure(float rpm)
        {
            speedRpm = Mathf.Abs(rpm);
            spinDirection = rpm < 0f ? TrackSweepDirection.Counterclockwise : TrackSweepDirection.Clockwise;
            Bind(null);
        }

        private void Awake()
        {
            pivot = GetComponent<Rigidbody>();
            pivot.isKinematic = true;
            pivot.useGravity = false;
            startRotation = transform.localRotation;
        }

        public void Bind(RaceManager race)
        {
            authority = race;
            nextHit.Clear();
            BoxCollider arm = GetComponent<BoxCollider>();
            arm.enabled = race != null && arm.isTrigger;
        }

        private Quaternion RotationAt(float elapsed) =>
            startRotation * Quaternion.Euler(0f, Mathf.Repeat(elapsed * SignedRpm * 6f, 360f), 0f);

        public void PresentAt(float elapsed)
        {
            if (authority == null) transform.localRotation = RotationAt(elapsed);
        }

        private void FixedUpdate()
        {
            if (authority == null) return;
            if (!authority.RaceRunning) nextHit.Clear();
            Quaternion localRotation = RotationAt(authority.ElapsedTime);
            pivot.MoveRotation(transform.parent == null ? localRotation : transform.parent.rotation * localRotation);
        }

        private void OnTriggerStay(Collider other)
        {
            Rigidbody car = other.attachedRigidbody;
            if (authority == null || !authority.RaceRunning || car == null || car.isKinematic ||
                !authority.TryGetRacer(car.gameObject, out RacerState racer) || racer.IsFinished) return;

            float elapsed = authority.ElapsedTime;
            if (nextHit.TryGetValue(car, out float available) && elapsed < available) return;
            Vector3 radius = Vector3.ProjectOnPlane(car.worldCenterOfMass - pivot.position, Vector3.up);
            Vector3 tangent = Vector3.Cross(Vector3.up, radius).normalized * Mathf.Sign(SignedRpm);
            float armSpeed = radius.magnitude * speedRpm * 6f * Mathf.Deg2Rad;
            float push = Mathf.Clamp(armSpeed - Vector3.Dot(car.linearVelocity, tangent), 0f, maximumPushSpeed);
            if (push <= 0f || tangent.sqrMagnitude == 0f) return;

            nextHit[car] = elapsed + .45f;
            car.linearVelocity += tangent * push;
        }
    }
}
