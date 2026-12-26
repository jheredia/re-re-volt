using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    /// <summary>Ordered road geometry used by the race authority between required checkpoints.</summary>
    [DisallowMultipleComponent]
    public sealed class TrackProgressGuide : MonoBehaviour
    {
        // Car pivots sit above the road. The band is narrower than the minimum deck separation.
        private const float MaximumHeightAboveRoad = 1.65f;
        private const float MaximumHeightBelowRoad = .45f;
        private const float JunctionDistance = 7f;
        private const float BoundarySlop = .9f;
        private const float SwitchMargin = .15f;

        [Serializable]
        public sealed class Road
        {
            [SerializeField] private Vector3[] points;
            [SerializeField] private float entryWidth;
            [SerializeField] private float exitWidth;
            [SerializeField] private int[] nextPieces;
            [SerializeField, Min(0f)] private float flightHeight;
            [SerializeField] private float bankDegrees;
            [SerializeField] private bool vertical;
            [SerializeField] private float middleWidth;

            public Road(Vector3[] points, float entryWidth, float exitWidth, int[] nextPieces, float bankDegrees = 0f,
                bool vertical = false, float middleWidth = 0f)
            {
                this.points = points;
                this.entryWidth = entryWidth;
                this.exitWidth = exitWidth;
                this.nextPieces = nextPieces;
                this.bankDegrees = bankDegrees;
                this.vertical = vertical;
                this.middleWidth = middleWidth;
            }

#if UNITY_EDITOR
            internal void SetGeometry(Vector3[] roadPoints, float entry, float exit, float airClearance)
            {
                points = roadPoints;
                entryWidth = entry;
                exitWidth = exit;
                flightHeight = airClearance;
            }
#endif

            internal Vector3[] Points => points;
            internal float HeightAllowance(bool connected) =>
                connected ? Mathf.Max(MaximumHeightAboveRoad, flightHeight) : MaximumHeightAboveRoad;
            internal int[] NextPieces => nextPieces;
            internal bool Vertical => vertical;
            internal float WidthAt(float fraction) => TrackJunctionShape.BlendWidth(entryWidth, exitWidth, middleWidth, fraction);
            internal float CrossSlopeAt(float fraction) => InGameTrackRuntimeBuilder.BankSlope(bankDegrees, fraction);
        }

        [Serializable]
        public struct Gate
        {
            [SerializeField] private int pieceId;
            [SerializeField] private float fraction;

            public Gate(int pieceId, float fraction)
            {
                this.pieceId = pieceId;
                this.fraction = fraction;
            }

            internal int PieceId => pieceId;
            internal float Fraction => fraction;
        }

        public readonly struct Cursor
        {
            internal Cursor(int pieceId, float distance)
            {
                PieceId = pieceId;
                Distance = distance;
            }

            public int PieceId { get; }
            internal float Distance { get; }
        }

        private sealed class Segment
        {
            internal float[] Distances;
            internal int[] Previous;
            internal float Start;
            internal float End;
            internal float Length => Distances[^1];
            internal float Station(float distance) => Mathf.Lerp(Start, End, distance / Length);
        }

        [SerializeField] private Road[] roads = Array.Empty<Road>();
        [SerializeField] private Gate[] gates = Array.Empty<Gate>();
        private Segment[] segments;
        private float[] gateStations;
        private bool prepared;
        private bool reversed;

        internal void SetReversed() => reversed = true;

        public void Configure(Road[] routeRoads, Gate[] orderedGates)
        {
            roads = routeRoads;
            gates = orderedGates;
            InvalidateGeometry();
        }

#if UNITY_EDITOR
        public void SetRoadGeometry(int pieceId, Vector3[] rootLocalPoints, float entryWidth,
            float exitWidth, float flightHeight = 0f)
        {
            roads[pieceId - 1].SetGeometry(rootLocalPoints, entryWidth, exitWidth, flightHeight);
            InvalidateGeometry();
        }
#endif

        private void OnValidate() => InvalidateGeometry();

        private void InvalidateGeometry()
        {
            prepared = false;
            segments = null;
        }

        public bool TryPrepare(int checkpointCount)
        {
            if (gates == null || gates.Length == 0 || gates.Length != checkpointCount) return false;
            if (prepared) return segments != null;
            prepared = true;
            if (!TryBuild(out Segment[] geometry, out float[] stations)) return false;
            segments = geometry;
            gateStations = stations;
            return true;
        }

        internal Cursor AtAcceptedGate(int checkpointIndex)
        {
            if (reversed) checkpointIndex = ReverseCircuit.ForwardGate(checkpointIndex, gates.Length);
            else if (checkpointIndex == gates.Length - 1) return new Cursor(1, 0f);
            Gate gate = gates[checkpointIndex];
            return new Cursor(gate.PieceId, DistanceAt(gate, segments[gate.PieceId - 1]));
        }

        public bool TrySample(Vector3 worldPosition, int nextCheckpoint, ref Cursor cursor, out float progress)
        {
            progress = 0f;
            if (segments == null || (uint)nextCheckpoint >= gateStations.Length) return false;
            if (reversed) nextCheckpoint = ReverseCircuit.ForwardSegment(nextCheckpoint, gateStations.Length);
            float beginning = nextCheckpoint == 0 ? 0f : gateStations[nextCheckpoint - 1];
            float end = gateStations[nextCheckpoint];
            Vector3 position = transform.InverseTransformPoint(worldPosition);
            bool connected = cursor.PieceId != 0;
            Cursor best = default;
            float bestScore = float.PositiveInfinity;

            if (cursor.PieceId == 0)
            {
                for (int i = 0; i < roads.Length; i++) Consider(i + 1);
            }
            else
            {
                int current = cursor.PieceId;
                Segment segment = segments[current - 1];
                Consider(current);
                if (best.PieceId != 0) bestScore -= SwitchMargin;
                if (cursor.Distance <= JunctionDistance)
                    foreach (int previous in segment.Previous)
                    {
                        Consider(previous);
                        // Cars can commit to either arm while still within the fork mouth.
                        foreach (int sibling in roads[previous - 1].NextPieces)
                            if (sibling != current) Consider(sibling, JunctionDistance);
                    }
                if (segment.Length - cursor.Distance <= JunctionDistance)
                    foreach (int next in roads[current - 1].NextPieces) Consider(next);
            }

            if (best.PieceId == 0) return false;
            cursor = best;
            float station = segments[best.PieceId - 1].Station(best.Distance);
            float fraction = Mathf.InverseLerp(beginning, end, station);
            progress = Mathf.Round((reversed ? 1f - fraction : fraction) * 10000f) / 10000f;
            return true;

            void Consider(int id, float maximumDistance = float.PositiveInfinity)
            {
                Segment segment = segments[id - 1];
                if (segment.End < beginning - .001f || segment.Start > end + .001f) return;
                if (!TryProject(roads[id - 1], segment, position, connected, out float distance, out float score) ||
                    distance > maximumDistance || score >= bestScore) return;
                bestScore = score;
                best = new Cursor(id, distance);
            }
        }

        private static bool TryProject(Road road, Segment segment, Vector3 position, bool connected, out float distance, out float score)
        {
            distance = 0f;
            score = float.PositiveInfinity;
            Vector3[] points = road.Points;
            bool beyondRoadEnd = false;
            float heightAllowance = road.HeightAllowance(connected);
            Vector3 loopRight = road.Vertical ? Vector3.Cross(Vector3.up, points[1] - points[0]).normalized : default;
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 delta = points[i] - points[i - 1];
                Vector3 offset = position - points[i - 1];
                float lengthSquared = road.Vertical ? delta.sqrMagnitude : delta.x * delta.x + delta.z * delta.z;
                if (lengthSquared < .0001f) continue;
                float projection = road.Vertical ? Vector3.Dot(offset, delta) : offset.x * delta.x + offset.z * delta.z;
                float t = projection / lengthSquared;
                // A deck's width does not extend it several meters past the end of a piece.
                float slop = BoundarySlop / Mathf.Sqrt(lengthSquared);
                bool beyond = (i == 1 && t < -slop) || (i == points.Length - 1 && t > 1f + slop);
                t = Mathf.Clamp01(t);
                Vector3 residual = offset - delta * t;
                if (road.Vertical)
                {
                    Vector3 normal = Vector3.Cross(delta, loopRight).normalized;
                    float above = Vector3.Dot(residual, normal);
                    Vector3 lateral = residual - above * normal;
                    residual = new Vector3(lateral.magnitude, above, 0f);
                }
                float fraction = (i - 1 + t) / (points.Length - 1);
                float bank = road.CrossSlopeAt(fraction);
                float width = road.WidthAt(fraction);
                if (bank != 0f)
                {
                    float lateral = (residual.x * delta.z - residual.z * delta.x) / Mathf.Sqrt(lengthSquared);
                    residual.y -= InGameTrackRuntimeBuilder.BankHeight(bank, width, lateral) -
                        InGameTrackRuntimeBuilder.BankHeight(bank, width, 0f);
                }
                if (residual.y < -MaximumHeightBelowRoad || residual.y > heightAllowance) continue;
                float lateralSquared = residual.x * residual.x + residual.z * residual.z;
                float tolerance = width * .5f + .3f;
                if (lateralSquared > tolerance * tolerance) continue;
                float height = residual.y - .6f;
                float candidateScore = lateralSquared + 4f * height * height;
                if (candidateScore >= score) continue;
                score = candidateScore;
                beyondRoadEnd = beyond;
                distance = Mathf.Lerp(segment.Distances[i - 1], segment.Distances[i], t);
            }
            return !beyondRoadEnd && !float.IsPositiveInfinity(score);
        }

        private bool TryBuild(out Segment[] result, out float[] stations)
        {
            result = null;
            stations = null;
            if (roads == null || roads.Length == 0) return false;

            int count = roads.Length;
            var geometry = new Segment[count];
            var incomingRoads = new List<int>[count];
            var vertices = new int[count * 2];
            for (int i = 0; i < count; i++) incomingRoads[i] = new List<int>(3);
            for (int i = 0; i < vertices.Length; i++) vertices[i] = i;

            for (int i = 0; i < count; i++)
            {
                Road road = roads[i];
                if (road?.Points == null || road.Points.Length < 2 || road.NextPieces == null ||
                    !(road.WidthAt(0f) > 0f) || !(road.WidthAt(1f) > 0f)) return false;
                float[] lengths = new float[road.Points.Length];
                for (int point = 1; point < lengths.Length; point++)
                    lengths[point] = lengths[point - 1] + Vector3.Distance(road.Points[point - 1], road.Points[point]);
                if (!(lengths[^1] > .001f) || float.IsInfinity(lengths[^1])) return false;
                geometry[i] = new Segment { Distances = lengths };
                foreach (int next in road.NextPieces)
                {
                    if (next < 1 || next > count || next == i + 1 || incomingRoads[next - 1].Contains(i + 1))
                        return false;
                    incomingRoads[next - 1].Add(i + 1);
                    vertices[Root(vertices, next * 2 - 2)] = Root(vertices, i * 2 + 1);
                }
            }

            var outgoing = new List<int>[vertices.Length];
            var indegree = new int[vertices.Length];
            for (int i = 0; i < count; i++)
            {
                geometry[i].Previous = incomingRoads[i].ToArray();
                int start = Root(vertices, 2 * i);
                (outgoing[start] ??= new List<int>(3)).Add(i);
                indegree[Root(vertices, 2 * i + 1)]++;
            }

            int origin = Root(vertices, 0);
            if (indegree[origin] != 0) return false;
            var pending = new Queue<int>();
            pending.Enqueue(origin);
            var anchorDistances = new float[vertices.Length];
            var visitCounts = (int[])indegree.Clone();
            int visitedRoads = 0;
            while (pending.Count > 0)
            {
                int at = pending.Dequeue();
                if (outgoing[at] == null) continue;
                foreach (int road in outgoing[at])
                {
                    int end = Root(vertices, road * 2 + 1);
                    anchorDistances[end] = Mathf.Max(anchorDistances[end], anchorDistances[at] + geometry[road].Length);
                    if (--visitCounts[end] == 0) pending.Enqueue(end);
                    visitedRoads++;
                }
            }
            if (visitedRoads != count) return false;

            // Split and merge vertices have one shared station. Between those vertices each
            // alternative uses its own arc length as a fraction of the same station interval.
            var chain = new List<int>();
            for (int node = 0; node < outgoing.Length; node++)
            {
                if (outgoing[node] == null || (indegree[node] == 1 && outgoing[node].Count == 1)) continue;
                foreach (int first in outgoing[node])
                {
                    chain.Clear();
                    int road = first;
                    float length = 0f;
                    int end;
                    do
                    {
                        chain.Add(road);
                        length += geometry[road].Length;
                        end = Root(vertices, road * 2 + 1);
                        road = indegree[end] == 1 && outgoing[end]?.Count == 1 ? outgoing[end][0] : -1;
                    } while (road >= 0);
                    float scale = (anchorDistances[end] - anchorDistances[node]) / length;
                    float station = anchorDistances[node];
                    foreach (int index in chain)
                    {
                        Segment segment = geometry[index];
                        segment.Start = station;
                        station += segment.Length * scale;
                        segment.End = index == chain[^1] ? anchorDistances[end] : station;
                    }
                }
            }

            var checkpoints = new float[gates.Length];
            float prior = 0f;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                Gate gate = gates[i];
                if (gate.PieceId < 1 || gate.PieceId > count || !(gate.Fraction > 0f && gate.Fraction <= 1f))
                    return false;
                Segment segment = geometry[gate.PieceId - 1];
                float station = segment.Station(DistanceAt(gate, segment));
                if (!(station > prior) || float.IsInfinity(station)) return false;
                checkpoints[i] = prior = station;
            }
            result = geometry;
            stations = checkpoints;
            return true;
        }

        private static float DistanceAt(Gate gate, Segment segment)
        {
            int last = segment.Distances.Length - 1;
            float sample = gate.Fraction * last;
            int lower = Mathf.Min(last - 1, Mathf.FloorToInt(sample));
            return Mathf.Lerp(segment.Distances[lower], segment.Distances[lower + 1], sample - lower);
        }

        private static int Root(int[] vertices, int vertex)
        {
            while (vertices[vertex] != vertex)
            {
                vertices[vertex] = vertices[vertices[vertex]];
                vertex = vertices[vertex];
            }
            return vertex;
        }
    }
}
