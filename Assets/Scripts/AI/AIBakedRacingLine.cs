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
        [SerializeField] private Vector3[] worldPoints = Array.Empty<Vector3>();

        public int Count => worldPoints?.Length ?? 0;

        public Vector3 Point(int index) => worldPoints[index];

        public void Configure(Vector3[] points)
        {
            if (points == null || points.Length < 2)
                throw new ArgumentException("A racing-line segment needs at least two points.", nameof(points));
            worldPoints = (Vector3[])points.Clone();
        }

        /// <summary>Largest horizontal bend within the same bounded preview used for steering.</summary>
        public float UpcomingTurnDegrees(Vector3 position, float speedKph)
        {
            if (Count < 3) return 0f;
            FindNearestSegment(position, out int nearestSegment, out float nearestT);
            Vector3 incoming = FlatDirection(worldPoints[nearestSegment + 1] - worldPoints[nearestSegment]);
            float remaining = PreviewDistance(speedKph);
            float distanceToCorner = Vector3.Distance(Vector3.Lerp(worldPoints[nearestSegment],
                worldPoints[nearestSegment + 1], nearestT), worldPoints[nearestSegment + 1]);
            float largest = 0f;
            for (int i = nearestSegment + 1; i < Count - 1; i++)
            {
                if (distanceToCorner > remaining) break;
                Vector3 outgoing = FlatDirection(worldPoints[i + 1] - worldPoints[i]);
                if (incoming.sqrMagnitude > .5f && outgoing.sqrMagnitude > .5f)
                    largest = Mathf.Max(largest, Vector3.Angle(incoming, outgoing));
                if (outgoing.sqrMagnitude > .5f) incoming = outgoing;
                remaining -= distanceToCorner;
                distanceToCorner = Vector3.Distance(worldPoints[i], worldPoints[i + 1]);
            }
            return largest;
        }

        /// <summary>Looks ahead by road distance from the nearest point, bounded to this gate.</summary>
        public Vector3 LookAhead(Vector3 position, float speedKph)
        {
            if (Count < 2) return transform.position;
            FindNearestSegment(position, out int nearestSegment, out float nearestT);

            // One or two samples gave the car less than a second to leave the center lane
            // for a nearby obstacle. Distance-based preview is stable when piece lengths vary.
            float remaining = PreviewDistance(speedKph);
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

        private void FindNearestSegment(Vector3 position, out int nearestSegment, out float nearestT)
        {
            nearestSegment = 0;
            nearestT = 0f;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < worldPoints.Length - 1; i++)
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

        private static float PreviewDistance(float speedKph) =>
            Mathf.Clamp(3.5f + Mathf.Max(0f, speedKph) * .1f, 3.5f, 8f);

        private static Vector3 FlatDirection(Vector3 edge) =>
            Vector3.ProjectOnPlane(edge, Vector3.up).normalized;
    }
}
