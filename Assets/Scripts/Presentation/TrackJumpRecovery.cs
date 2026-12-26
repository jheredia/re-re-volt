using System.Collections.Generic;
using Core;
using UnityEngine;
using Vehicle;

namespace Presentation
{
    /// <summary>Recovers cars that crossed the lip and missed the receiving deck.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TrackJumpRecovery : MonoBehaviour
    {
        [SerializeField] private Transform takeoff, landing;
        [SerializeField] private Collider[] receivingRoads;
        private readonly Dictionary<VehicleController, float> attempts = new();
        private readonly List<VehicleController> cleared = new();
        private RaceManager race;

        internal void Configure(Transform lip, Transform receiver, Collider[] runout)
        {
            takeoff = lip;
            landing = receiver;
            receivingRoads = runout;
        }

        internal static bool HasLanded(VehicleController car, Collider[] roads)
        {
            if (roads == null || car.GroundedWheelCount == 0) return false;
            foreach (Collider road in roads)
                if (car.HasWheelContact(road)) return true;
            return false;
        }

        public void Bind(RaceManager authority)
        {
            attempts.Clear();
            race = authority;
            BoxCollider gate = GetComponent<BoxCollider>();
            gate.enabled = race != null && gate.isTrigger && takeoff != null && landing != null;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (race == null || !race.RaceRunning || other.attachedRigidbody == null) return;
            Rigidbody body = other.attachedRigidbody;
            if (Vector3.Dot(body.linearVelocity, takeoff.forward) <= .7f ||
                !body.TryGetComponent(out VehicleController car) ||
                !race.TryGetRacer(car.gameObject, out RacerState racer) || racer.IsFinished) return;
            attempts[car] = race.ElapsedTime;
        }

        private void FixedUpdate()
        {
            if (attempts.Count == 0) return;
            if (race == null || !race.RaceRunning)
            {
                attempts.Clear();
                return;
            }
            Vector3 delta = Vector3.ProjectOnPlane(landing.position - takeoff.position, Vector3.up);
            float gap = delta.magnitude;
            Vector3 direction = delta / Mathf.Max(.01f, gap);
            float floor = landing.position.y;
            if (receivingRoads != null)
                foreach (Collider road in receivingRoads)
                    if (road != null && road.enabled) floor = Mathf.Min(floor, road.bounds.min.y);
            cleared.Clear();
            foreach (var (car, armedAt) in attempts)
            {
                if (car == null || !race.TryGetRacer(car.gameObject, out RacerState racer) || racer.IsFinished)
                {
                    cleared.Add(car);
                    continue;
                }
                Vector3 offset = car.transform.position - takeoff.position;
                float along = Vector3.Dot(offset, direction);
                bool landed = along >= gap - 1.4f && HasLanded(car, receivingRoads);
                if (landed || along < -4f)
                {
                    cleared.Add(car);
                    continue;
                }
                // A slow car can tumble back under the lip. Use the height of the
                // receiver here, since later runout roads may descend to the patio.
                bool belowLip = along < gap - 1.4f &&
                    car.transform.position.y < Mathf.Min(takeoff.position.y, landing.position.y) - 1.5f;
                bool missed = belowLip || along > 1.2f && (car.transform.position.y < floor - .9f ||
                    (car.GroundedWheelCount >= 2 && car.transform.position.y < floor + .65f));
                if (missed && car.TryGetComponent(out VehicleRecovery recovery))
                {
                    if (recovery.TryRecover()) cleared.Add(car);
                }
                else if (race.ElapsedTime - armedAt > 6f) cleared.Add(car);
            }
            foreach (VehicleController car in cleared) attempts.Remove(car);
        }
    }
}
