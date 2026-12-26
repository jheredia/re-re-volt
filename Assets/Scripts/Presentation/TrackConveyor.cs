using System.Collections.Generic;
using Core;
using UnityEngine;
using Vehicle;

namespace Presentation
{
    /// <summary>A scene-authored belt. Local forward drives both the arrows and vehicle assistance.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TrackConveyor : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float acceleration = 8f;
        [SerializeField, Min(0f)] private float beltSpeed = 2.4f;
        [SerializeField, Min(.01f)] private float arrowTravel = 1.6f;
        [SerializeField] private Transform directionArrows;
        [SerializeField] private Vector3[] localPath;
        [SerializeField] private Collider[] roadSurfaces;

        private readonly HashSet<Rigidbody> affectedThisStep = new();
        private RaceManager authority;
        private BoxCollider zone;
        private Vector3 arrowStart;
        private float arrowOffset;

        public Vector3 Direction => Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        public float BeltSpeed => beltSpeed;

        public void Configure(Transform arrows, float speed = 2.4f, float travel = 1.6f)
        {
            directionArrows = arrows;
            arrowStart = arrows != null ? arrows.localPosition : Vector3.zero;
            beltSpeed = speed;
            arrowTravel = travel;
            BoxCollider trigger = GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.enabled = false;
        }

        private void Awake()
        {
            zone = GetComponent<BoxCollider>();
            if (directionArrows != null) arrowStart = directionArrows.localPosition;
        }

        public void Bind(RaceManager race)
        {
            authority = race;
            BoxCollider trigger = GetComponent<BoxCollider>();
            trigger.enabled = race != null && trigger.isTrigger;
        }

        internal void ConfigureSurface(Vector3[] path, Collider[] surfaces)
        {
            localPath = path;
            roadSurfaces = surfaces;
            Configure(null, InGameTrackPropKit.DefaultConveyorSpeed);
        }

        private void FixedUpdate() => affectedThisStep.Clear();

        private void Update()
        {
            if (directionArrows == null) return;
            arrowOffset = Mathf.Repeat(arrowOffset + beltSpeed * Time.deltaTime, arrowTravel);
            directionArrows.localPosition = arrowStart + Vector3.forward * arrowOffset;
        }

        private void OnTriggerStay(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (authority == null || !authority.RaceRunning || beltSpeed <= 0f || body == null || body.isKinematic ||
                affectedThisStep.Contains(body) || !body.TryGetComponent(out VehicleController vehicle) ||
                vehicle.GroundedWheelCount < 2 || !authority.TryGetRacer(body.gameObject, out RacerState racer) ||
                racer.IsFinished) return;

            Vector3 position = transform.InverseTransformPoint(body.worldCenterOfMass) - zone.center;
            if (Mathf.Abs(position.x) > zone.size.x * .5f || Mathf.Abs(position.z) > zone.size.z * .5f ||
                Mathf.Abs(position.y) > zone.size.y * .5f) return;
            if (roadSurfaces is { Length: > 0 } && !TouchesRoad(vehicle)) return;

            affectedThisStep.Add(body);
            // Keep the direction aligned to curved and sloping decks.
            Vector3 direction = localPath is { Length: > 1 } ? DirectionAt(position + zone.center) : Direction;
            Vector3 velocity = body.linearVelocity;
            float along = Vector3.Dot(velocity, direction);
            float speedChange = acceleration * Time.fixedDeltaTime;
            // A rolling wheel can absorb the push at low speed. Carry slow cars with the belt,
            // preserving their vertical and sideways velocity and letting faster cars drive through.
            if (Mathf.Abs(along) < beltSpeed)
                speedChange = Mathf.Min(beltSpeed - along, beltSpeed);
            body.linearVelocity = velocity + direction * speedChange;
        }

        private bool TouchesRoad(VehicleController vehicle)
        {
            foreach (Collider road in roadSurfaces)
                if (vehicle.HasWheelContact(road)) return true;
            return false;
        }

        private Vector3 DirectionAt(Vector3 position)
        {
            float nearest = float.PositiveInfinity;
            Vector3 tangent = Vector3.forward;
            for (int i = 1; i < localPath.Length; i++)
            {
                Vector3 edge = localPath[i] - localPath[i - 1];
                Vector3 from = position - localPath[i - 1];
                float u = Mathf.Clamp01(Vector3.Dot(from, edge) / Mathf.Max(.0001f, edge.sqrMagnitude));
                float squared = (from - edge * u).sqrMagnitude;
                if (squared >= nearest) continue;
                nearest = squared;
                tangent = edge;
            }
            return transform.TransformDirection(tangent.normalized);
        }
    }
}
