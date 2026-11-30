using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Presentation
{
    /// <summary>Conservative geometry gate before a draft can become a race track.</summary>
    public static class InGameTrackRouteValidator
    {
        private const int SamplesPerPiece = 10;
        public const float MinimumDeckClearance = 3f;
        public const float BranchDeckClearance = 3.4f;
        private const float CarHalfWidth = 1.05f;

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
            bool legacy = layout.UsesLegacyGeometry;
            List<int>[] links = layout.BuildLinks();
            for (int first = 0; first < route.Count; first++)
                for (int second = first + 1; second < route.Count; second++)
                {
                    TrackPiecePlacement a = route[first];
                    TrackPiecePlacement b = route[second];
                    if (legacy)
                    {
                        if (second == first + 1 || layout.IsClosed && first == 0 && second == route.Count - 1)
                            continue;
                        if (LegacyTooClose(a, b, roadWidth)) overlaps.Add(new RoadOverlap(first, second));
                    }
                    else if (TooClose(a, b, roadWidth, links, layout.IsClosed, layout.MainRoute[^1].PieceId))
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
            List<int>[] links = layout.BuildLinks();
            for (int bridge = 0; bridge < route.Count; bridge++)
            {
                TrackPiecePlacement piece = route[bridge];
                if (piece.Entry.Level <= 0 || !piece.Spec.Id.StartsWith("bridge-", StringComparison.Ordinal)) continue;
                Vector3 middle = InGameTrackRuntimeBuilder.Sample(piece, .5f);
                Vector3 right = InGameTrackRuntimeBuilder.Right(piece, .5f);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 support = middle + right * (piece.WidthAt(.5f, roadWidth) * .5f + .35f) * sign;
                    for (int road = 0; road < route.Count; road++)
                    {
                        if (road == bridge) continue;
                        if (layout.UsesLegacyGeometry &&
                            (road == (bridge + 1) % route.Count || road == (bridge - 1 + route.Count) % route.Count))
                            continue;
                        if (links[piece.PieceId].Contains(route[road].PieceId) ||
                            links[route[road].PieceId].Contains(piece.PieceId)) continue;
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
                float clearance = layout.UsesLegacyGeometry ? MinimumDeckClearance : BranchDeckClearance;
                errors.Add($"Road pieces {overlap.First + 1} and {overlap.Second + 1} overlap without safe height clearance (at least {clearance:0.0} m).");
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
                    : "Obstacles block every continuous car-width lane on the main route.");
            foreach (TrackBranch branch in draft.Layout.Branches)
            {
                if (branch.Id == InGameTrackLayout.MainBranchId) continue;
                if (!TrySamplePassage(draft, branch.Road, false, out _, out blockedPiece))
                    errors.Add(blockedPiece >= 0
                        ? $"Branch {branch.Id} has no car-width path on road piece {blockedPiece + 1}."
                        : $"Branch {branch.Id} has no continuous car-width path.");
            }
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
            float halfWidth = route[prop.RoutePiece].WidthAt(prop.U, draft.RoadWidth) * .5f;
            float edge = Mathf.Abs(prop.V) * halfWidth + prop.Spec.Radius;
            if (edge > halfWidth)
                return "Extends beyond its road surface.";
            if (prop.RoutePiece == 0 || prop.U < .11f || prop.U > .89f)
                return "Keep the start grid and checkpoint approaches clear of obstacles.";
            for (int pickup = 0; pickup < 4; pickup++)
            {
                var (pad, u) = PickupAnchor(draft.Layout.MainRoute, pickup);
                if (prop.RoutePiece == pad.PieceId - 1 && Mathf.Abs(prop.U - u) < .15f &&
                    Mathf.Abs(prop.V) < .45f)
                    return "Move the obstacle clear of a pickup pad and its approach.";
            }
            if (!draft.Layout.IsLegacyCheckpoints)
            {
                Vector3 obstacle = PropPosition(route[prop.RoutePiece], prop, draft.RoadWidth);
                IEnumerable<TrackPiecePlacement> recoveryPieces = draft.Layout.CheckpointPieces;
                if (draft.Layout.HasFinish) recoveryPieces = recoveryPieces.Append(draft.Layout.MainRoute[^1]);
                foreach (TrackPiecePlacement gate in recoveryPieces)
                {
                    Vector3 delta = obstacle - InGameTrackRuntimeBuilder.Sample(gate, InGameTrackRuntimeBuilder.RecoveryU);
                    float radius = prop.Spec.Radius + 1.55f;
                    if (Mathf.Abs(delta.y) < prop.Spec.Height + .9f &&
                        delta.x * delta.x + delta.z * delta.z < radius * radius)
                        return $"Keep the recovery pose on piece {gate.PieceId} clear of obstacles.";
                }
            }
            return null;
        }

        internal static (TrackPiecePlacement piece, float u) PickupAnchor(
            IReadOnlyList<TrackPiecePlacement> route, int pickup)
        {
            if (route.Count >= 4)
                return (route[(pickup * route.Count + route.Count / 2) / 4], .5f);
            float position = (pickup + .5f) * route.Count / 4f;
            int index = Mathf.FloorToInt(position);
            return (route[index], position - index);
        }

        /// <summary>
        /// Selects one continuous, obstacle-clear sampled lane along the main route.
        /// The result guides AI only and never creates or advances a checkpoint.
        /// </summary>
        public static bool TryBakePassableLine(InGameTrackDraft draft, out Vector3[][] segments)
            => TryBakePassableLine(draft, out segments, out _);

        public static bool TryBakePassableLine(InGameTrackDraft draft, out Vector3[][] segments,
            out int blockedPiece)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            if (draft.Layout.HasFinish)
                return TrySamplePassage(draft, draft.Layout.MainRoute, draft.Layout.IsClosed,
                    out segments, out blockedPiece);
            segments = null;
            blockedPiece = -1;
            return false;
        }

        private static bool TrySamplePassage(InGameTrackDraft draft, IReadOnlyList<TrackPiecePlacement> route,
            bool closed, out Vector3[][] segments, out int blockedPiece)
        {
            segments = null;
            blockedPiece = -1;
            int samplesPerSegment = SamplesPerPiece + 1;
            int sampleCount = route.Count * samplesPerSegment;
            var masks = new int[sampleCount];
            var lanes = new Vector3[sampleCount, 3];
            bool legacy = draft.Layout.UsesLegacyGeometry;
            for (int pieceIndex = 0; pieceIndex < route.Count; pieceIndex++)
            {
                TrackPiecePlacement piece = route[pieceIndex];
                for (int sample = 0; sample <= SamplesPerPiece; sample++)
                {
                    int index = pieceIndex * samplesPerSegment + sample;
                    float u = sample / (float)SamplesPerPiece;
                    Vector3 center = InGameTrackRuntimeBuilder.Sample(piece, u);
                    Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(piece, u).normalized;
                    Vector3 right = legacy ? new Vector3(tangent.z, 0f, -tangent.x) :
                        InGameTrackRuntimeBuilder.Right(piece, u);
                    float width = piece.WidthAt(u, draft.RoadWidth);
                    if (!legacy && sample == 0 && (closed || pieceIndex > 0))
                        (center, width) = Seam(route[(pieceIndex + route.Count - 1) % route.Count], piece,
                            draft.RoadWidth);
                    if (!legacy && sample == SamplesPerPiece && (closed || pieceIndex + 1 < route.Count))
                        (center, width) = Seam(piece, route[(pieceIndex + 1) % route.Count], draft.RoadWidth);
                    int free = 0;
                    for (int lane = 0; lane < 3; lane++)
                    {
                        float offset = legacy ? width * .3f : Mathf.Min(width * .3f, width * .5f - CarHalfWidth);
                        Vector3 point = center + right * ((lane - 1) * offset);
                        lanes[index, lane] = point;
                        bool blocked = false;
                        foreach (InGameTrackProp prop in draft.Props)
                        {
                            if (!prop.Spec.Collides || prop.RoutePiece != piece.PieceId - 1) continue;
                            Vector3 obstacle = PropPosition(piece, prop, draft.RoadWidth);
                            Vector3 delta = point - obstacle;
                            float reach = prop.Spec.Radius + CarHalfWidth;
                            if (delta.x * delta.x + delta.z * delta.z < reach * reach &&
                                Mathf.Abs(delta.y) < prop.Spec.Height + 1f)
                            { blocked = true; break; }
                        }
                        if (!blocked) free |= 1 << lane;
                    }
                    masks[index] = free;
                    if (free == 0)
                    { blockedPiece = piece.PieceId - 1; return false; }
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
                int finishLane = startLane;
                if (!closed)
                    for (int lane = 0; lane < 3; lane++)
                        if (cost[sampleCount - 1, lane] < cost[sampleCount - 1, finishLane])
                            finishLane = lane;
                if (cost[sampleCount - 1, finishLane] >= bestCost) continue;
                bestCost = cost[sampleCount - 1, finishLane];
                bestPath = new int[sampleCount];
                int cursor = finishLane;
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
                    points[sample] = lanes[index, bestPath[index]];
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
            return center + right * (prop.V * piece.WidthAt(prop.U, roadWidth) * .5f);
        }

        private static (Vector3 center, float width) Seam(TrackPiecePlacement before,
            TrackPiecePlacement after, float fallbackWidth)
        {
            Vector3 end = InGameTrackRuntimeBuilder.Sample(before, 1f);
            Vector3 entry = InGameTrackRuntimeBuilder.Sample(after, 0f);
            Vector3 right = InGameTrackRuntimeBuilder.Right(after, 0f);
            float offset = Vector3.Dot(end - entry, right);
            float from = before.EffectiveExitWidth(fallbackWidth) * .5f;
            float to = after.EffectiveEntryWidth(fallbackWidth) * .5f;
            float left = Mathf.Max(-to, offset - from);
            float rightEdge = Mathf.Min(to, offset + from);
            return (entry + right * ((left + rightEdge) * .5f), rightEdge - left);
        }

        private static bool TooClose(TrackPiecePlacement a, TrackPiecePlacement b, float roadWidth,
            List<int>[] links, bool closed, int lastMain)
        {
            int first = a.PieceId;
            int second = b.PieceId;
            bool aThenB = links[first].Contains(second) || closed && first == lastMain && second == 1;
            bool bThenA = links[second].Contains(first) || closed && second == lastMain && first == 1;
            bool sameEntrance = links.Any(next => next != null && next.Contains(first) && next.Contains(second));
            bool sameExit = links[first].Any(next => links[second].Contains(next));
            Vector3 aStart = InGameTrackRuntimeBuilder.Sample(a, 0f);
            Vector3 bStart = InGameTrackRuntimeBuilder.Sample(b, 0f);
            Vector3 aEnd = InGameTrackRuntimeBuilder.Sample(a, 1f);
            Vector3 bEnd = InGameTrackRuntimeBuilder.Sample(b, 1f);
            for (int i = 0; i <= SamplesPerPiece; i++)
            {
                float u = i / (float)SamplesPerPiece;
                Vector3 p = InGameTrackRuntimeBuilder.Sample(a, u);
                float halfA = a.WidthAt(u, roadWidth) * .5f;
                for (int j = 0; j <= SamplesPerPiece; j++)
                {
                    float v = j / (float)SamplesPerPiece;
                    Vector3 q = InGameTrackRuntimeBuilder.Sample(b, v);
                    Vector3 delta = p - q;
                    if (Mathf.Abs(delta.y) >= BranchDeckClearance) continue;
                    float halfB = b.WidthAt(v, roadWidth) * .5f;
                    float width = halfA + halfB;
                    if (delta.x * delta.x + delta.z * delta.z >= width * width) continue;
                    // Connected roads may overlap only around their shared socket.
                    float junctionReach = width * 2.15f;
                    if (aThenB && Near(p, aEnd, width) && Near(q, bStart, width) ||
                        bThenA && Near(q, bEnd, width) && Near(p, aStart, width) ||
                        sameEntrance && Near(p, aStart, junctionReach) && Near(q, bStart, junctionReach) ||
                        sameExit && Near(p, aEnd, junctionReach) && Near(q, bEnd, junctionReach))
                        continue;
                    return true;
                }
            }
            return false;
        }

        private static bool Near(Vector3 p, Vector3 q, float reach)
        {
            Vector3 delta = p - q;
            return delta.x * delta.x + delta.z * delta.z < reach * reach;
        }

        private static bool LegacyTooClose(TrackPiecePlacement a, TrackPiecePlacement b, float roadWidth)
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
            for (int i = 0; i <= SamplesPerPiece; i++)
            {
                float u = i / (float)SamplesPerPiece;
                float halfWidth = road.WidthAt(u, roadWidth) * .5f + .7f;
                Vector3 point = InGameTrackRuntimeBuilder.Sample(road, u);
                if (point.y >= support.y - .3f) continue;
                Vector3 delta = point - support;
                if (delta.x * delta.x + delta.z * delta.z < halfWidth * halfWidth)
                    return true;
            }
            return false;
        }
    }
}
