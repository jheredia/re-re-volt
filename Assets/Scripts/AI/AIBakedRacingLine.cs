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

        /// <summary>Returns a deterministic point ahead of the nearest sample, bounded to the gate.</summary>
        public Vector3 LookAhead(Vector3 position, float speedKph)
        {
            if (Count < 2) return transform.position;
            int nearest = 0;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < worldPoints.Length; i++)
            {
                float candidate = (worldPoints[i] - position).sqrMagnitude;
                if (candidate >= distance) continue;
                nearest = i;
                distance = candidate;
            }
            int forwardSamples = speedKph > 32f ? 2 : 1;
            return worldPoints[Mathf.Min(nearest + forwardSamples, worldPoints.Length - 1)];
        }
    }
}
