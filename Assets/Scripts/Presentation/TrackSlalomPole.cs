using System.Collections.Generic;
using Core;
using UnityEngine;

namespace Presentation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TrackSlalomPole : MonoBehaviour
    {
        [SerializeField] private Transform[] joints;
        [SerializeField, Range(5f, 60f)] private float maximumBend = 55f;
        [SerializeField, Min(1f)] private float springStrength = 130f;
        [SerializeField, Min(0f)] private float damping = 13f;
        [SerializeField, Range(0f, 1f)] private float maximumSpeedLoss = .45f;

        private readonly Dictionary<Rigidbody, float> nextHit = new();
        private RaceManager authority;
        private Quaternion[] restRotations;
        private Vector2 bend, springVelocity, remoteBend;
        private bool receiving;

        internal void Configure(Transform[] segments)
        {
            joints = segments;
            CacheRestRotations();
            Bind(null);
        }

        private void Awake() => CacheRestRotations();

        private void CacheRestRotations()
        {
            if (joints == null) return;
            restRotations = new Quaternion[joints.Length];
            for (int i = 0; i < joints.Length; i++)
                if (joints[i] != null) restRotations[i] = joints[i].localRotation;
        }

        public void Bind(RaceManager race)
        {
            authority = race;
            nextHit.Clear();
            bend = springVelocity = remoteBend = Vector2.zero;
            receiving = false;
            BoxCollider trigger = GetComponent<BoxCollider>();
            trigger.enabled = race != null && trigger.isTrigger;
            Pose();
        }

        // Two signed half-degree angles in one integer. Zero represents the resting pole.
        public int PackedBend => PackAxis(bend.x) | (PackAxis(bend.y) << 8);

        private static int PackAxis(float angle) => Mathf.Clamp(Mathf.RoundToInt(angle * 2f), -120, 120) & 255;

        public void PresentBend(int packed)
        {
            if (authority != null) return;
            remoteBend = new Vector2(unchecked((sbyte)(packed & 255)), unchecked((sbyte)(packed >> 8))) * .5f;
            receiving = true;
        }

        private void FixedUpdate()
        {
            if (authority == null) return;
            if (!authority.RaceRunning) nextHit.Clear();
            float step = Time.fixedDeltaTime;
            springVelocity = (springVelocity - bend * (springStrength * step)) * Mathf.Exp(-damping * step);
            bend = Vector2.ClampMagnitude(bend + springVelocity * step, maximumBend);
        }

        private void LateUpdate()
        {
            if (receiving) bend = Vector2.Lerp(bend, remoteBend, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
            if (authority != null || receiving) Pose();
        }

        private void Pose()
        {
            if (restRotations == null || restRotations.Length == 0) return;
            Vector3 axis = new(bend.y, 0f, -bend.x);
            Quaternion rotation = bend.sqrMagnitude > .0001f
                ? Quaternion.AngleAxis(bend.magnitude / joints.Length, axis.normalized) : Quaternion.identity;
            for (int i = 0; i < joints.Length; i++)
                if (joints[i] != null) joints[i].localRotation = restRotations[i] * rotation;
        }

        private void OnTriggerEnter(Collider other)
        {
            Rigidbody car = other.attachedRigidbody;
            if (authority == null || !authority.RaceRunning || car == null || car.isKinematic ||
                !authority.TryGetRacer(car.gameObject, out RacerState racer) || racer.IsFinished) return;
            Vector3 travel = Vector3.ProjectOnPlane(car.linearVelocity, Vector3.up);
            float speed = travel.magnitude;
            if (speed < .7f || nextHit.TryGetValue(car, out float next) && authority.ElapsedTime < next) return;

            nextHit[car] = authority.ElapsedTime + .35f;
            Vector3 local = transform.InverseTransformDirection(travel / speed);
            float hitAngle = Mathf.Min(maximumBend, Mathf.Max(10f, speed * 5f));
            bend = new Vector2(local.x, local.z).normalized * hitAngle;
            springVelocity = Vector2.zero;
            car.linearVelocity -= travel * Mathf.Min(maximumSpeedLoss / speed, .10f);
        }
    }
}
