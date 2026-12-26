using System.Collections.Generic;
using AI;
using Core;
using Presentation;
using UnityEngine;

namespace Vehicle
{
    /// <summary>Read-only samples of the route for framing the bend beyond the car.</summary>
    public sealed class CameraCourseGuide
    {
        private readonly Vector3[][] segments;
        private readonly bool circuit;
        private readonly CameraFeedbackTuning tuning;
        internal IReadOnlyList<Vector3[]> PathSegments => segments;

        private CameraCourseGuide(Vector3[][] segments, bool circuit)
        {
            this.segments = segments;
            this.circuit = circuit;
            tuning = CameraFeedbackTuning.Shared;
        }

        public static CameraCourseGuide Capture(ITrackRuntime track, TrackRaceFormat format)
        {
            RaceCheckpoint[] gates = track?.Checkpoints;
            if (gates == null || gates.Length == 0) return null;
            bool circuit = format == TrackRaceFormat.Circuit;
            Vector3[][] route = new Vector3[gates.Length][];
            for (int i = 0; i < route.Length; i++)
            {
                if (gates[i] == null) continue;
                if (gates[i].TryGetComponent(out AIBakedRacingLine line) && line.Count >= 2)
                {
                    route[i] = new Vector3[line.Count];
                    for (int point = 0; point < line.Count; point++) route[i][point] = line.Point(point);
                    continue;
                }

                Transform previous = i > 0 && gates[i - 1] != null ? gates[i - 1].transform :
                    i == 0 && circuit && gates.Length > 1 && gates[^1] != null ? gates[^1].transform : null;
                if (previous == null && track.Grid is { Length: > 0 }) previous = track.Grid[0];
                if (previous != null) route[i] = new[] { previous.position, gates[i].transform.position };
            }
            return new CameraCourseGuide(route, circuit);
        }

        public bool TrySampleDirection(int nextCheckpoint, Vector3 position, float distance, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (distance <= 0f || !TryFindEdge(nextCheckpoint, position, out int edge, out Vector3 nearest)) return false;
            Vector3[] segment = segments[nextCheckpoint];

            Vector3 point = nearest;
            int index = nextCheckpoint;
            for (int traversed = 0; traversed < segments.Length && distance > 0f; traversed++)
            {
                for (int i = edge; i < segment.Length && distance > 0f; i++)
                {
                    float length = Vector3.Distance(point, segment[i]);
                    point = length > distance ? Vector3.LerpUnclamped(point, segment[i], distance / length) : segment[i];
                    distance -= length;
                }
                index++;
                if (index == segments.Length)
                {
                    if (!circuit) break;
                    index = 0;
                }
                if (segments[index] is not { Length: >= 2 } next || (next[0] - point).sqrMagnitude > 16f) break;
                segment = next;
                edge = 0;
            }
            Vector3 planar = Vector3.ProjectOnPlane(point - nearest, Vector3.up);
            if (planar.sqrMagnitude < .04f) return false;
            direction = planar.normalized;
            return true;
        }

        internal bool TryGetTangent(int nextCheckpoint, Vector3 position, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (!TryFindEdge(nextCheckpoint, position, out int edge, out _)) return false;
            Vector3[] segment = segments[nextCheckpoint];
            Vector3 tangent = Vector3.ProjectOnPlane(segment[edge] - segment[edge - 1], Vector3.up);
            if (tangent.sqrMagnitude < .0001f) return false;
            direction = tangent.normalized;
            return true;
        }

        private bool TryFindEdge(int index, Vector3 position, out int edge, out Vector3 nearest)
        {
            edge = 0;
            nearest = default;
            if (index < 0 || index >= segments.Length || segments[index] is not { Length: >= 2 } segment) return false;
            float nearestSquared = float.PositiveInfinity;
            for (int i = 1; i < segment.Length; i++)
            {
                Vector3 start = segment[i - 1];
                Vector3 path = segment[i] - start;
                float along = path.sqrMagnitude > .0001f ? Vector3.Dot(position - start, path) / path.sqrMagnitude : 0f;
                Vector3 candidate = start + path * Mathf.Clamp01(along);
                float error = (candidate - position).sqrMagnitude;
                if (error >= nearestSquared) continue;
                nearestSquared = error;
                nearest = candidate;
                edge = i;
            }
            float maximumDeviation = tuning.cornering.maximumRouteDeviation;
            return edge > 0 && nearestSquared <= maximumDeviation * maximumDeviation;
        }
    }
}
