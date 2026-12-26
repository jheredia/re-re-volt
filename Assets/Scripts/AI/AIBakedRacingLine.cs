using System;
using UnityEngine;

namespace AI
{
    /// <summary>
    /// Optional track-authored guidance for the AI driver. Its points
    /// guide steering only; checkpoint triggers remain the sole race authority.
    /// One segment belongs to the checkpoint at its exit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AIBakedRacingLine : MonoBehaviour
    {
        private const float CorneringAcceleration = 9.5f;
        private const float BrakingAcceleration = 6f;
        private const float MinimumCornerSpeed = 3.6f;

        [SerializeField] private Vector3[] worldPoints = Array.Empty<Vector3>();
        [SerializeField] private bool[] loopEdges = Array.Empty<bool>();
        [SerializeField, Min(0f), Tooltip("Optional AI speed limit in km/h for this segment. Zero uses the cornering limit.")]
        private float maximumSpeedKph;
        private float[] distances;

        public int Count => worldPoints?.Length ?? 0;

        public Vector3 Point(int index) => worldPoints[index];
        internal Vector3 PointAlong(float distance) => SampleAhead(0, 0f, distance);

        internal float Length => distances[^1];
        internal float MaximumSpeedKph
        {
            get => maximumSpeedKph;
            set => maximumSpeedKph = value;
        }
        internal float DistanceAt(int index) => distances[index];

        internal float ProjectDistance(Vector3 position, int firstSegment, int lastSegment)
        {
            FindNearestSegment(position, firstSegment, lastSegment, out int segment, out float t);
            return Mathf.Lerp(distances[segment], distances[segment + 1], t);
        }

        public void Configure(Vector3[] points) => Configure(points, null);

        internal void Configure(Vector3[] points, bool[] verticalEdges)
        {
            if (points == null || points.Length < 2)
                throw new ArgumentException("A racing-line segment needs at least two points.", nameof(points));
            worldPoints = (Vector3[])points.Clone();
            loopEdges = verticalEdges?.Length == points.Length - 1 ? verticalEdges : Array.Empty<bool>();
            CacheDistances();
        }

        private void Awake() => CacheDistances();

        internal (Vector3[] points, bool[] verticalEdges, float speedLimit) ReversedSamples()
        {
            var points = (Vector3[])worldPoints.Clone();
            Array.Reverse(points);
            var edges = (bool[])(loopEdges ?? Array.Empty<bool>()).Clone();
            Array.Reverse(edges);
            return (points, edges, maximumSpeedKph);
        }

        public Vector3 SampleDrivingGuide(Vector3 position, float speedKph, AIBakedRacingLine nextLine,
            float spawnLaneOffset, out float speedLimitKph, out float progress) =>
            SampleDrivingGuide(position, speedKph, nextLine, spawnLaneOffset,
                out speedLimitKph, out progress, 0, Count - 2);

        internal Vector3 SampleDrivingGuide(Vector3 position, float speedKph, AIBakedRacingLine nextLine,
            float spawnLaneOffset, out float speedLimitKph, out float progress, int firstSegment, int lastSegment,
            int brakeThroughPoint = int.MaxValue)
        {
            if (Count < 2)
            {
                speedLimitKph = float.PositiveInfinity;
                progress = 0f;
                return transform.position;
            }
            FindNearestSegment(position, firstSegment, lastSegment, out int segment, out float t);
            float travelled = Mathf.Lerp(distances[segment], distances[segment + 1], t);
            float toGate = distances[^1] - travelled;
            float speed = speedKph / 3.6f;
            float horizon = Mathf.Min(48f, 6f + speed * speed / (2f * BrakingAcceleration));
            speedLimitKph = ResolveSpeedLimit(segment, travelled, horizon, nextLine, brakeThroughPoint) * 3.6f;
            progress = distances[^1] > .001f ? travelled / distances[^1] : 0f;

            float preview = Mathf.Clamp(2.6f + Mathf.Min(speedKph, speedLimitKph) * .065f, 2.6f, 6f);
            if (preview < toGate)
            {
                Vector3 guide = SampleAhead(segment, t, preview);
                Vector3 firstDirection = FlatDirection(worldPoints[1] - worldPoints[0]);
                return guide + Vector3.Cross(Vector3.up, firstDirection) *
                    (spawnLaneOffset * (1f - Mathf.InverseLerp(0f, 4f, travelled)));
            }

            Vector3 end = worldPoints[^1];
            Vector3 exit = FlatDirection(end - worldPoints[^2]);
            Vector3 fromEnd = position - end;
            float pastGate = Vector3.Dot(fromEnd, exit);
            float lateralError = Vector3.Dot(fromEnd, Vector3.Cross(Vector3.up, exit));
            // Keep steering through the gate instead of chasing a point that is almost at the bumper.
            return pastGate >= -2f && pastGate < 1f && Mathf.Abs(lateralError) < 1.25f
                ? end + exit * 1.5f
                : end;
        }

        private float ResolveSpeedLimit(int segment, float travelled, float horizon, AIBakedRacingLine nextLine,
            int brakeThroughPoint)
        {
            Vector3 incoming = worldPoints[segment + 1] - worldPoints[segment];
            float maximumSpeed = maximumSpeedKph / 3.6f;
            float limitSquared = maximumSpeed > 0f ? maximumSpeed * maximumSpeed : float.PositiveInfinity;
            for (int i = segment + 1; i < Count - 1 && i <= brakeThroughPoint && distances[i] - travelled <= horizon; i++)
            {
                Vector3 outgoing = worldPoints[i + 1] - worldPoints[i];
                if (!IsLoopEdge(i - 1) && !IsLoopEdge(i))
                    limitSquared = LimitForCorner(incoming, outgoing, distances[i] - travelled, limitSquared);
                incoming = outgoing;
            }

            float toGate = distances[^1] - travelled;
            if (brakeThroughPoint >= Count - 1 && toGate <= horizon && nextLine != null && nextLine.Count >= 2 &&
                (nextLine.worldPoints[0] - worldPoints[^1]).sqrMagnitude <= .04f)
            {
                float nextMaximum = nextLine.MaximumSpeedKph / 3.6f;
                if (nextMaximum > 0f)
                    limitSquared = Mathf.Min(limitSquared, nextMaximum * nextMaximum + 2f * BrakingAcceleration * toGate);

                incoming = worldPoints[^1] - worldPoints[^2];
                for (int i = 0; i < nextLine.Count - 1; i++)
                {
                    float toCorner = toGate + nextLine.distances[i];
                    if (toCorner > horizon) break;
                    Vector3 outgoing = nextLine.worldPoints[i + 1] - nextLine.worldPoints[i];
                    bool entersFromLoop = i == 0 ? IsLoopEdge(Count - 2) : nextLine.IsLoopEdge(i - 1);
                    if (!entersFromLoop && !nextLine.IsLoopEdge(i))
                        limitSquared = LimitForCorner(incoming, outgoing, toCorner, limitSquared);
                    incoming = outgoing;
                }
            }
            return Mathf.Sqrt(limitSquared);
        }

        private bool IsLoopEdge(int edge) => (uint)edge < (uint)(loopEdges?.Length ?? 0) && loopEdges[edge];

        private static float LimitForCorner(Vector3 incoming, Vector3 outgoing, float distance, float limitSquared)
        {
            incoming.y = 0f;
            outgoing.y = 0f;
            float legs = incoming.magnitude * outgoing.magnitude;
            if (legs < .0001f) return limitSquared;
            float cross = Mathf.Abs(incoming.x * outgoing.z - incoming.z * outgoing.x);
            if (cross <= legs * .015f && Vector3.Dot(incoming, outgoing) > 0f) return limitSquared;
            float radius = cross > .00001f ? legs * (incoming + outgoing).magnitude / (2f * cross) : 0f;
            float cornerSpeedSquared = Mathf.Max(MinimumCornerSpeed * MinimumCornerSpeed,
                CorneringAcceleration * radius);
            return Mathf.Min(limitSquared, cornerSpeedSquared + 2f * BrakingAcceleration * distance);
        }

        private Vector3 SampleAhead(int nearestSegment, float nearestT, float remaining)
        {
            Vector3 from = Vector3.Lerp(worldPoints[nearestSegment],
                worldPoints[nearestSegment + 1], nearestT);
            for (int i = nearestSegment; i < worldPoints.Length - 1; i++)
            {
                Vector3 to = worldPoints[i + 1];
                float length = Vector3.Distance(from, to);
                if (length >= remaining && length > .0001f)
                    return Vector3.Lerp(from, to, remaining / length);
                remaining -= length;
                from = to;
            }
            return worldPoints[worldPoints.Length - 1];
        }

        private void CacheDistances()
        {
            distances = new float[Count];
            for (int i = 1; i < distances.Length; i++)
                distances[i] = distances[i - 1] + Vector3.Distance(worldPoints[i - 1], worldPoints[i]);
        }

        private void FindNearestSegment(Vector3 position, int firstSegment, int lastSegment,
            out int nearestSegment, out float nearestT)
        {
            nearestSegment = firstSegment;
            nearestT = 0f;
            float nearestDistance = float.PositiveInfinity;
            for (int i = firstSegment; i <= lastSegment; i++)
            {
                Vector3 edge = worldPoints[i + 1] - worldPoints[i];
                float lengthSquared = edge.sqrMagnitude;
                float t = lengthSquared > .0001f
                    ? Mathf.Clamp01(Vector3.Dot(position - worldPoints[i], edge) / lengthSquared)
                    : 0f;
                float distance = (Vector3.Lerp(worldPoints[i], worldPoints[i + 1], t) - position)
                    .sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearestSegment = i;
                nearestT = t;
            }
        }

        private static Vector3 FlatDirection(Vector3 edge) =>
            Vector3.ProjectOnPlane(edge, Vector3.up).normalized;
    }
}
