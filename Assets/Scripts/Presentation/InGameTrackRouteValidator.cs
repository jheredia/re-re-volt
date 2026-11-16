using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    /// <summary>Conservative geometry gate before a draft can become a race track.</summary>
    public static class InGameTrackRouteValidator
    {
        private const int SamplesPerPiece = 10;
        public const float MinimumDeckClearance = 3f;

        public readonly struct RoadOverlap
        {
            // Zero-based route indices; the editor presents these as piece numbers + 1.
            public readonly int First;
            public readonly int Second;

            public RoadOverlap(int first, int second) { First = first; Second = second; }
        }

        public readonly struct SupportOverlap
        {
            public readonly int Bridge;
            public readonly int Road;

            public SupportOverlap(int bridge, int road) { Bridge = bridge; Road = road; }
        }

        public static IReadOnlyList<RoadOverlap> FindRoadOverlaps(InGameTrackLayout layout,
            float roadWidth = InGameTrackDraft.LegacyRoadWidth)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            IReadOnlyList<TrackPiecePlacement> route = layout.Route;
            var overlaps = new List<RoadOverlap>();
            for (int first = 0; first < route.Count; first++)
                for (int second = first + 2; second < route.Count; second++)
                {
                    if (layout.IsClosed && first == 0 && second == route.Count - 1) continue;
                    if (TooClose(route[first], route[second], roadWidth))
                        overlaps.Add(new RoadOverlap(first, second));
                    if (overlaps.Count >= 8) return overlaps;
                }
            return overlaps;
        }

        public static IReadOnlyList<SupportOverlap> FindSupportOverlaps(InGameTrackLayout layout,
            float roadWidth = InGameTrackDraft.LegacyRoadWidth)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            IReadOnlyList<TrackPiecePlacement> route = layout.Route;
            var overlaps = new List<SupportOverlap>();
            for (int bridge = 0; bridge < route.Count; bridge++)
            {
                TrackPiecePlacement piece = route[bridge];
                if (!piece.Spec.Id.StartsWith("bridge-", StringComparison.Ordinal)) continue;
                Vector3 middle = InGameTrackRuntimeBuilder.Sample(piece, .5f);
                Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(piece, .5f).normalized;
                Vector3 right = new(tangent.z, 0f, -tangent.x);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 support = middle + right * (roadWidth * .5f + .35f) * sign;
                    for (int road = 0; road < route.Count; road++)
                    {
                        if (road == bridge || road == (bridge + 1) % route.Count ||
                            road == (bridge - 1 + route.Count) % route.Count) continue;
                        if (!SupportBlocksRoad(support, route[road], roadWidth)) continue;
                        overlaps.Add(new SupportOverlap(bridge, road));
                        if (overlaps.Count >= 8) return overlaps;
                    }
                }
            }
            return overlaps;
        }

        public static IReadOnlyList<string> Validate(InGameTrackLayout layout) =>
            Validate(layout, InGameTrackDraft.LegacyRoadWidth);

        private static IReadOnlyList<string> Validate(InGameTrackLayout layout, float roadWidth)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            var errors = new List<string>(layout.ValidateTopology());
            if (errors.Count != 0) return errors;
            // Road slabs overlap at joined sockets by design. Every other pair must be
            // separated in plan or by enough vertical space for the toy car and camera.
            foreach (RoadOverlap overlap in FindRoadOverlaps(layout, roadWidth))
            {
                errors.Add($"Road pieces {overlap.First + 1} and {overlap.Second + 1} overlap without safe height clearance (at least {MinimumDeckClearance:0.0} m).");
                if (errors.Count >= 8) return errors;
            }
            foreach (SupportOverlap overlap in FindSupportOverlaps(layout, roadWidth))
            {
                errors.Add($"Bridge piece {overlap.Bridge + 1} has a support in road piece {overlap.Road + 1}.");
                return errors;
            }
            return errors;
        }

        public static IReadOnlyList<string> Validate(InGameTrackDraft draft)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            var errors = new List<string>(Validate(draft.Layout, draft.RoadWidth));
            if (errors.Count != 0) return errors;
            for (int index = 0; index < draft.Props.Count; index++)
            {
                string issue = GetPropIssue(draft, index);
                if (issue == null) continue;
                errors.Add($"Prop {index + 1}: {issue}");
                return errors;
            }
            if (!TryBakePassableLine(draft, out _, out int blockedPiece))
                errors.Add(blockedPiece >= 0
                    ? $"Road piece {blockedPiece + 1} has no car-width path around its obstacles."
                    : "Obstacles block every continuous car-width lane around the loop.");
            return errors;
        }

        public static string GetPropIssue(InGameTrackDraft draft, int index)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            if (index < 0 || index >= draft.Props.Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            InGameTrackProp prop = draft.Props[index];
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            if (prop.RoutePiece < 0 || prop.RoutePiece >= route.Count)
                return "Anchored to a removed road piece.";
            if (!prop.Spec.Collides) return null;
            float edge = Mathf.Abs(prop.V) * draft.RoadWidth * .5f + prop.Spec.Radius;
            if (edge > draft.RoadWidth * .5f)
                return "Extends beyond its road surface.";
            if (prop.RoutePiece == 0 || prop.U < .11f || prop.U > .89f)
                return "Keep the start grid and checkpoint approaches clear of obstacles.";
            for (int pickup = 0; pickup < 4; pickup++)
            {
                int padPiece = Mathf.Min(route.Count - 1,
                    (pickup * route.Count + route.Count / 2) / 4);
                if (prop.RoutePiece == padPiece && Mathf.Abs(prop.U - .5f) < .15f &&
                    Mathf.Abs(prop.V) < .45f)
                    return "Move the obstacle clear of a pickup pad and its approach.";
            }
            return null;
        }

        /// <summary>
        /// Selects one continuous, obstacle-clear sampled lane around the closed route.
        /// The result guides AI only and never creates or advances a checkpoint.
        /// </summary>
        public static bool TryBakePassableLine(InGameTrackDraft draft, out Vector3[][] segments)
            => TryBakePassableLine(draft, out segments, out _);

        public static bool TryBakePassableLine(InGameTrackDraft draft, out Vector3[][] segments,
            out int blockedPiece)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            segments = null;
            blockedPiece = -1;
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            if (route.Count == 0 || !draft.Layout.IsClosed) return false;
            int samplesPerSegment = SamplesPerPiece + 1;
            int sampleCount = route.Count * samplesPerSegment;
            var masks = new int[sampleCount];
            var centers = new Vector3[sampleCount];
            var rights = new Vector3[sampleCount];
            for (int pieceIndex = 0; pieceIndex < route.Count; pieceIndex++)
            {
                TrackPiecePlacement piece = route[pieceIndex];
                for (int sample = 0; sample <= SamplesPerPiece; sample++)
                {
                    int index = pieceIndex * samplesPerSegment + sample;
                    float u = sample / (float)SamplesPerPiece;
                    Vector3 center = InGameTrackRuntimeBuilder.Sample(piece, u);
                    Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(piece, u).normalized;
                    Vector3 right = new(tangent.z, 0f, -tangent.x);
                    centers[index] = center;
                    rights[index] = right;
                    int free = 0;
                    for (int lane = 0; lane < 3; lane++)
                    {
                        Vector3 point = center + right * ((lane - 1) * draft.RoadWidth * .3f);
                        bool blocked = false;
                        foreach (InGameTrackProp prop in draft.Props)
                        {
                            if (!prop.Spec.Collides || prop.RoutePiece != pieceIndex) continue;
                            Vector3 obstacle = PropPosition(piece, prop, draft.RoadWidth);
                            Vector3 delta = point - obstacle;
                            float reach = prop.Spec.Radius + 1.05f;
                            if (delta.x * delta.x + delta.z * delta.z < reach * reach &&
                                Mathf.Abs(delta.y) < prop.Spec.Height + 1f)
                            { blocked = true; break; }
                        }
                        if (!blocked) free |= 1 << lane;
                    }
                    masks[index] = free;
                    if (free == 0)
                    { blockedPiece = pieceIndex; return false; }
                }
            }

            float bestCost = float.PositiveInfinity;
            int[] bestPath = null;
            for (int startLane = 0; startLane < 3; startLane++)
            {
                if ((masks[0] & (1 << startLane)) == 0) continue;
                var cost = new float[sampleCount, 3];
                var previous = new int[sampleCount, 3];
                for (int index = 0; index < sampleCount; index++)
                    for (int lane = 0; lane < 3; lane++)
                    { cost[index, lane] = float.PositiveInfinity; previous[index, lane] = -1; }
                cost[0, startLane] = Mathf.Abs(startLane - 1) * .05f;
                for (int index = 1; index < sampleCount; index++)
                {
                    bool joinedSocket = index % samplesPerSegment == 0;
                    for (int lane = 0; lane < 3; lane++)
                    {
                        if ((masks[index] & (1 << lane)) == 0) continue;
                        for (int prior = 0; prior < 3; prior++)
                        {
                            if (Mathf.Abs(lane - prior) > 1 || joinedSocket && lane != prior) continue;
                            float candidate = cost[index - 1, prior] +
                                (lane == prior ? 0f : 1.5f) + Mathf.Abs(lane - 1) * .05f;
                            if (candidate >= cost[index, lane]) continue;
                            cost[index, lane] = candidate;
                            previous[index, lane] = prior;
                        }
                    }
                }
                if (cost[sampleCount - 1, startLane] >= bestCost) continue;
                bestCost = cost[sampleCount - 1, startLane];
                bestPath = new int[sampleCount];
                int cursor = startLane;
                for (int index = sampleCount - 1; index >= 0; index--)
                {
                    bestPath[index] = cursor;
                    cursor = previous[index, cursor];
                }
            }
            if (bestPath == null) return false;
            segments = new Vector3[route.Count][];
            for (int pieceIndex = 0; pieceIndex < route.Count; pieceIndex++)
            {
                var points = new Vector3[samplesPerSegment];
                for (int sample = 0; sample < samplesPerSegment; sample++)
                {
                    int index = pieceIndex * samplesPerSegment + sample;
                    points[sample] = centers[index] + rights[index] *
                        ((bestPath[index] - 1) * draft.RoadWidth * .3f);
                }
                segments[pieceIndex] = points;
            }
            return true;
        }

        internal static Vector3 PropPosition(TrackPiecePlacement piece, InGameTrackProp prop,
            float roadWidth)
        {
            Vector3 center = InGameTrackRuntimeBuilder.Sample(piece, prop.U);
            Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(piece, prop.U).normalized;
            Vector3 right = new(tangent.z, 0f, -tangent.x);
            return center + right * (prop.V * roadWidth * .5f);
        }

        private static bool TooClose(TrackPiecePlacement a, TrackPiecePlacement b, float roadWidth)
        {
            float minimumPlanar = roadWidth * .85f;
            float limitSquared = minimumPlanar * minimumPlanar;
            for (int i = 0; i <= SamplesPerPiece; i++)
            {
                Vector3 p = InGameTrackRuntimeBuilder.Sample(a, i / (float)SamplesPerPiece);
                for (int j = 0; j <= SamplesPerPiece; j++)
                {
                    Vector3 q = InGameTrackRuntimeBuilder.Sample(b, j / (float)SamplesPerPiece);
                    Vector3 delta = p - q;
                    if (delta.x * delta.x + delta.z * delta.z < limitSquared &&
                        Mathf.Abs(delta.y) < MinimumDeckClearance)
                        return true;
                }
            }
            return false;
        }

        private static bool SupportBlocksRoad(Vector3 support, TrackPiecePlacement road, float roadWidth)
        {
            float halfWidth = roadWidth * .5f + .7f;
            for (int i = 0; i <= SamplesPerPiece; i++)
            {
                Vector3 point = InGameTrackRuntimeBuilder.Sample(road, i / (float)SamplesPerPiece);
                if (point.y >= support.y - .3f) continue;
                Vector3 delta = point - support;
                if (delta.x * delta.x + delta.z * delta.z < halfWidth * halfWidth)
                    return true;
            }
            return false;
        }
    }
}
