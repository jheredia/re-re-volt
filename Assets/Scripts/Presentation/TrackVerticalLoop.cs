using System;
using System.Collections.Generic;
using Core;
using UnityEngine;
using Vehicle;

namespace Presentation
{
    internal static class TrackLoopGeometry
    {
        internal const string Id = "vertical-loop";
        internal const int Sections = 96;
        internal const int ForwardCells = 6;
        internal const int LateralCells = 7;
        internal const float EntryMargin = 1.045f;
        private const float Radius = 3.5f;
        private const float TransitionLength = 11f;
        private static readonly Vector3[] Profile = BuildProfile();
        private static readonly float EntryEnergyFactor = EntryEnergy(Profile, 1f);

        internal static bool IsLoop(TrackPieceSpec spec) => spec.Id == Id;
        internal static float Height => Profile[Sections / 2].y;
        internal static float MinimumKph => 3.6f * Mathf.Sqrt(EntryEnergyFactor * -Physics.gravity.y) * EntryMargin;

        internal static Vector3 Sample(TrackPiecePlacement piece, float u)
        {
            float station = Mathf.Clamp01(u) * Sections;
            int index = Mathf.Min((int)station, Sections - 1);
            Vector3 point = Vector3.Lerp(Profile[index], Profile[index + 1], station - index);
            Vector3 forward = InGameTrackRuntimeBuilder.Direction(piece.Entry.Heading);
            return InGameTrackRuntimeBuilder.World(piece.Entry) + forward * point.z + Vector3.up * point.y +
                   Vector3.Cross(Vector3.up, forward) * point.x;
        }

        internal static Vector3 Right(TrackPiecePlacement piece, Vector3 tangent) => Vector3.ProjectOnPlane(
            Vector3.Cross(Vector3.up, InGameTrackRuntimeBuilder.Direction(piece.Entry.Heading)), tangent).normalized;

        internal static float EntryEnergy(Vector3[] points, float gravity)
        {
            float energy = 0f;
            for (int i = 1; i < points.Length - 1; i++)
                energy = Mathf.Max(energy, 2f * gravity * (points[i].y - points[0].y) + GripSpeedSquared(points, i, gravity));
            return energy;
        }

        internal static float GripSpeedSquared(Vector3[] points, int i, float gravity)
        {
            Vector3 before = points[i] - points[i - 1];
            Vector3 after = points[i + 1] - points[i];
            Vector3 bend = after.normalized - before.normalized;
            return bend.y < -.001f ? -gravity * bend.y * (before.magnitude + after.magnitude) * .5f / bend.sqrMagnitude : 0f;
        }

        private static Vector3[] BuildProfile()
        {
            // Integrate a loop with raised-cosine curvature transitions and an eased lateral offset.
            // The lateral offset gives the crossing separate entrance and exit lanes.
            float length = 2f * Mathf.PI * Radius + TransitionLength;
            float step = length / Sections;
            var points = new Vector3[Sections + 1];
            for (int i = 1; i <= Sections; i++)
            {
                float position = (i - .5f) * step;
                float endDistance = Mathf.Min(position, length - position);
                float turn = endDistance < TransitionLength
                    ? (endDistance - TransitionLength / Mathf.PI * Mathf.Sin(Mathf.PI * endDistance / TransitionLength)) / (2f * Radius)
                    : (endDistance - TransitionLength * .5f) / Radius;
                if (position > length * .5f) turn = 2f * Mathf.PI - turn;
                float u = i / (float)Sections;
                float lateral = -LateralCells * InGameTrackRuntimeBuilder.CellSize * u * u * u * (10f + u * (-15f + 6f * u));
                points[i] = new Vector3(lateral, points[i - 1].y + Mathf.Sin(turn) * step,
                    points[i - 1].z + Mathf.Cos(turn) * step);
            }
            float forwardScale = ForwardCells * InGameTrackRuntimeBuilder.CellSize / points[^1].z;
            for (int i = 1; i < points.Length; i++) points[i].z *= forwardScale;
            points[^1].y = 0f;
            return points;
        }
    }

    /// <summary>Applies momentum-based traversal to committed cars on the race authority.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TrackVerticalLoop : MonoBehaviour
    {
        private const float BodyMargin = .7f;

        [SerializeField] private Vector3[] localPath;
        [SerializeField] private float roadWidth;
        private readonly Dictionary<VehicleController, Ride> rides = new();
        private readonly List<VehicleController> done = new();
        private float[] stations;
        private float[] minimumSpeedsSquared;
        private float entrySpeed;
        private RaceManager race;

        private sealed class Ride
        {
            internal Rigidbody Body;
            internal bool Human;
            internal float Distance, Lateral, Height, Speed;
        }

        internal void Configure(Vector3[] path, float width)
        {
            localPath = path;
            roadWidth = width;
            BoxCollider gate = GetComponent<BoxCollider>();
            gate.isTrigger = true;
            gate.enabled = false;
            gate.center = new Vector3(0f, .85f, .45f);
            gate.size = new Vector3(width, 1.7f, 1.6f);
        }

        public void Bind(RaceManager authority)
        {
            ReleaseAll();
            race = authority;
            bool usable = race != null && localPath is { Length: >= 3 };
            GetComponent<BoxCollider>().enabled = usable;
            if (!usable) return;

            stations = new float[localPath.Length];
            minimumSpeedsSquared = new float[localPath.Length];
            float gravity = -Physics.gravity.y;
            for (int i = 1; i < localPath.Length; i++)
            {
                stations[i] = stations[i - 1] + Vector3.Distance(localPath[i - 1], localPath[i]);
                if (i < localPath.Length - 1)
                    minimumSpeedsSquared[i] = TrackLoopGeometry.GripSpeedSquared(localPath, i, gravity);
            }
            entrySpeed = Mathf.Sqrt(TrackLoopGeometry.EntryEnergy(localPath, gravity)) * TrackLoopGeometry.EntryMargin;
        }

        private void OnTriggerStay(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (race == null || !race.RaceRunning || body == null || body.isKinematic ||
                !body.TryGetComponent(out VehicleController car) || car.IsTraversingLoop || car.GroundedWheelCount < 2 ||
                !race.TryGetRacer(car.gameObject, out RacerState racer) || racer.IsFinished) return;
            Vector3 local = transform.InverseTransformPoint(body.position);
            float speed = Vector3.Dot(body.linearVelocity, transform.forward);
            if (local.z < 0f || local.z > 1.35f || local.y < .25f || local.y > 1.25f ||
                Mathf.Abs(local.x) > roadWidth * .5f - BodyMargin || speed < entrySpeed ||
                Vector3.Dot(body.transform.forward, transform.forward) < .75f) return;
            rides.Add(car, new Ride { Body = body, Human = racer.IsHuman, Distance = local.z,
                Lateral = local.x, Height = local.y, Speed = speed });
            car.LoopTraversalSpeed = speed;
            car.BeginLoopTraversal();
        }

        private void FixedUpdate()
        {
            if (rides.Count == 0) return;
            if (race == null || !race.RaceRunning) { ReleaseAll(); return; }
            done.Clear();
            foreach (var (car, ride) in rides)
            {
                if (car == null || !car.IsTraversingLoop)
                {
                    done.Add(car);
                    continue;
                }
                float delta = Time.fixedDeltaTime;
                float next = Mathf.Min(stations[^1], ride.Distance + ride.Speed * delta);
                Vector3 from = At(ride.Distance, out _);
                Vector3 point = At(next, out int segment);
                Vector3 tangent = (localPath[Mathf.Min(segment + 1, localPath.Length - 1)] -
                    localPath[Mathf.Max(0, segment - 2)]).normalized;
                Vector3 right = Vector3.ProjectOnPlane(Vector3.right, tangent).normalized;
                Vector3 up = Vector3.Cross(tangent, right);
                float brake = ride.Human ? Mathf.Max(car.BrakeInput, -car.ThrottleInput) : 0f;
                float speed = Mathf.Max(0f, ride.Speed - 6f * Mathf.Clamp01(brake) * delta);
                speed = Mathf.Sqrt(Mathf.Max(0f, speed * speed + 2f * Physics.gravity.y * (point.y - from.y)));
                float steer = ride.Human ? car.SteerInput : 0f;
                float edge = roadWidth * .5f - BodyMargin;
                ride.Lateral = Mathf.Clamp(ride.Lateral + steer * 2.5f * delta, -edge, edge);
                ride.Distance = next;
                ride.Speed = speed;
                car.LoopTraversalSpeed = speed;
                Vector3 position = transform.TransformPoint(point + right * ride.Lateral + up * ride.Height);
                Quaternion rotation = transform.rotation * Quaternion.LookRotation(tangent, up);
                if (next >= stations[^1] || speed < .5f || speed * speed < minimumSpeedsSquared[segment])
                {
                    ride.Body.position = position;
                    ride.Body.rotation = rotation;
                    car.EndLoopTraversal(transform.TransformDirection(tangent) * speed);
                    done.Add(car);
                }
                else
                {
                    ride.Body.MovePosition(position);
                    ride.Body.MoveRotation(rotation);
                }
            }
            foreach (VehicleController car in done) rides.Remove(car);
        }

        private Vector3 At(float distance, out int segment)
        {
            int found = Array.BinarySearch(stations, distance);
            segment = Mathf.Clamp(found < 0 ? ~found : found, 1, stations.Length - 1);
            return Vector3.Lerp(localPath[segment - 1], localPath[segment],
                Mathf.InverseLerp(stations[segment - 1], stations[segment], distance));
        }

        private void OnDisable() => ReleaseAll();

        private void ReleaseAll()
        {
            foreach (var (car, ride) in rides)
                if (car != null && car.IsTraversingLoop) car.EndLoopTraversal(car.transform.forward * ride.Speed);
            rides.Clear();
        }
    }
}
