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

        /// <summary>Looks ahead by road distance from the nearest point, bounded to this gate.</summary>
        public Vector3 LookAhead(Vector3 position, float speedKph)
        {
            if (Count < 2) return transform.position;
            int nearestSegment = 0;
            float nearestT = 0f;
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

            // One or two samples gave the car less than a second to leave the center lane
            // for a nearby obstacle. Distance-based preview is stable when piece lengths vary.
            float remaining = Mathf.Clamp(3.5f + Mathf.Max(0f, speedKph) * .1f, 3.5f, 8f);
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
    }
}
