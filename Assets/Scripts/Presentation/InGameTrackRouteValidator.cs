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
        private const float DeckEdgeTolerance = .02f;

        public readonly struct RoadOverlap
        {
            // Zero-based route indices; the editor presents these as piece numbers + 1.
            public readonly int First;
            public readonly int Second;

            public RoadOverlap(int first, int second) { First = first; Second = second; }
        }

        public static IReadOnlyList<RoadOverlap> FindRoadOverlaps(InGameTrackLayout layout,
            float roadWidth = InGameTrackDraft.LegacyRoadWidth)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            IReadOnlyList<TrackPiecePlacement> route = layout.Route;
            var overlaps = new List<RoadOverlap>();
            bool legacy = layout.UsesLegacyGeometry;
            List<int>[] links = legacy ? null : layout.BuildLinks();
            var decks = legacy ? null : route.Select(piece => SampleDeck(piece, roadWidth)).ToArray();
            var customPairs = CustomJunctionPairs(layout);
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
                    else if (TooClose(a, decks[first], b, decks[second], links, layout.IsClosed,
                                 layout.MainRoute[^1].PieceId, customPairs.TryGetValue((a.PieceId, b.PieceId), out var join)
                                     ? join : null))
                        overlaps.Add(new RoadOverlap(first, second));
                    if (overlaps.Count >= 8) return overlaps;
                }
            return overlaps;
        }

        internal static bool BridgeSupportFits(IReadOnlyList<TrackPiecePlacement> route, int bridge,
            Vector3 support, float roadWidth)
        {
            if (route == null) return true;
            for (int road = 0; road < route.Count; road++)
                if (road != bridge && SupportBlocksRoad(support, route[road], roadWidth)) return false;
            return true;
        }

        private static Dictionary<(int, int), (Vector3 socket, float reach)> CustomJunctionPairs(InGameTrackLayout layout)
        {
            var pairs = new Dictionary<(int, int), (Vector3, float)>();
            foreach (TrackBranch branch in layout.Branches)
            {
                if (branch.SplitPieceId == 0) continue;
                TrackPiecePlacement fork = branch.Road[0];
                if (fork.Junction.IsCustom) AddArm(fork, branch.SplitPieceId, isFork: true);
                TrackPiecePlacement merge = branch.Road[^1];
                if (branch.MergePieceId != 0 && merge.Junction.IsCustom) AddArm(merge, branch.MergePieceId, isFork: false);
            }
            return pairs;

            void AddArm(TrackPiecePlacement junction, int connectedId, bool isFork)
            {
                TrackPiecePlacement connected = layout.Route[connectedId - 1];
                IReadOnlyList<TrackPiecePlacement> road = layout.Branches.First(branch => branch.Id == connected.BranchId).Road;
                Vector3 socket = InGameTrackRuntimeBuilder.World(isFork ? junction.Entry : junction.Exit);
                // Shared pavement is limited to the junction and a short, connected run on the receiving road.
                float reach = Mathf.Min(28f, InGameTrackRuntimeBuilder.PlanLength(junction) * .70f + 3f);
                int index = 0;
                while (road[index].PieceId != connectedId) index++;
                Register(connectedId);
                for (index += isFork ? 1 : -1; index >= 0 && index < road.Count; index += isFork ? 1 : -1)
                {
                    TrackSocket near = isFork ? road[index].Entry : road[index].Exit;
                    if (!Near(InGameTrackRuntimeBuilder.World(near), socket, reach)) break;
                    Register(road[index].PieceId);
                }

                void Register(int id) => pairs[(Math.Min(id, junction.PieceId), Math.Max(id, junction.PieceId))] = (socket, reach);
            }
        }

        internal static Func<int, Vector3, bool> FindWallOpenings(InGameTrackDraft draft, int onlyJunction = 0)
        {
            InGameTrackLayout layout = draft.Layout;
            if (layout.Branches.Count < 2 || !layout.Route.Any(piece => piece.Walls != TrackRoadWalls.None))
                return null;

            List<int>[] successors = layout.BuildLinks();
            var predecessors = new List<int>[successors.Length];
            var crossings = new HashSet<int>[successors.Length];
            for (int id = 1; id < successors.Length; id++)
            {
                predecessors[id] = new List<int>();
                crossings[id] = new HashSet<int>();
            }
            for (int id = 1; id < successors.Length; id++)
                foreach (int next in successors[id]) predecessors[next].Add(id);
            for (int id = 1; id < successors.Length; id++)
            {
                AddJunction(id, successors[id]);
                AddJunction(id, predecessors[id]);
            }
            foreach (TrackBranch branch in layout.Branches)
            {
                if (branch.MergePieceId == 0) continue;
                int merge = branch.Road[^1].PieceId;
                foreach (int parent in predecessors[branch.MergePieceId])
                {
                    if (parent == merge) continue;
                    foreach (int earlier in predecessors[parent])
                    {
                        crossings[earlier].Add(merge);
                        crossings[merge].Add(earlier);
                    }
                }
            }

            var customPairs = CustomJunctionPairs(layout);
            foreach (var pair in customPairs.Keys)
            {
                crossings[pair.Item1].Add(pair.Item2);
                crossings[pair.Item2].Add(pair.Item1);
            }
            var decks = layout.Route.Select(piece => SampleDeck(piece, draft.RoadWidth)).ToArray();
            return (id, edge) =>
            {
                if (id <= 0 || id >= crossings.Length) return false;
                foreach (int other in crossings[id])
                {
                    if (onlyJunction != 0 && id != onlyJunction && other != onlyJunction) continue;
                    if (customPairs.TryGetValue((Math.Min(id, other), Math.Max(id, other)), out var join) &&
                        !Near(edge, join.socket, join.reach)) continue;
                    var deck = decks[other - 1];
                    if (!InBounds(deck.min, deck.max, edge)) continue;
                    foreach (DeckSlice slice in deck.slices)
                        if (InBounds(slice.Min, slice.Max, edge) &&
                            (Touches(slice.StartLeft, slice.EndLeft, slice.StartRight, edge) ||
                             Touches(slice.StartRight, slice.EndLeft, slice.EndRight, edge) ||
                             NearEdge(slice.StartLeft, slice.EndLeft, edge) ||
                             NearEdge(slice.StartRight, slice.EndRight, edge))) return true;
                }
                return false;
            };

            void AddJunction(int common, List<int> arms)
            {
                if (arms.Count < 2) return;
                crossings[common].UnionWith(arms);
                foreach (int arm in arms)
                {
                    crossings[arm].Add(common);
                    crossings[arm].UnionWith(arms);
                    crossings[arm].Remove(arm);
                }
            }

            static bool InBounds(Vector3 min, Vector3 max, Vector3 point) =>
                point.x >= min.x - .36f && point.x <= max.x + .36f && point.z >= min.z - .36f && point.z <= max.z + .36f &&
                point.y >= min.y - .6f && point.y <= max.y + .6f;

            static bool Touches(Vector3 a, Vector3 b, Vector3 c, Vector3 point) =>
                !Separates(a, b, c, point, point, point) && !Separates(b, c, a, point, point, point) &&
                !Separates(c, a, b, point, point, point);

            static bool NearEdge(Vector3 a, Vector3 b, Vector3 point)
            {
                Vector2 relative = new(point.x - a.x, point.z - a.z);
                Vector2 span = new(b.x - a.x, b.z - a.z);
                float ratio = Mathf.Clamp01(Vector2.Dot(relative, span) / Mathf.Max(.0001f, span.sqrMagnitude));
                return (relative - span * ratio).sqrMagnitude < .36f * .36f;
            }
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
            foreach (TrackPiecePlacement jump in layout.Route)
                if (TrackGapJump.IsJump(jump.Spec) &&
                    TryFindJumpObstruction(layout.Route, roadWidth, jump, out int obstruction))
                    errors.Add($"Road piece {obstruction} crosses the flight on jump {jump.PieceId}.");
            return errors;
        }

        private static bool TryFindJumpObstruction(IReadOnlyList<TrackPiecePlacement> route, float roadWidth,
            TrackPiecePlacement jump, out int obstruction)
        {
            var flight = TrackGapJump.Describe(jump);
            var samples = new Vector3[11];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = flight.BallisticPoint(flight.Gap * (i + 1f) / (samples.Length + 1f), flight.TargetKph);
            foreach (TrackPiecePlacement road in route)
            {
                if (road.PieceId == jump.PieceId) continue;
                var deck = SampleDeck(road, roadWidth);
                foreach (Vector3 point in samples)
                {
                    if (!FlightNear(point, deck.min, deck.max)) continue;
                    foreach (DeckSlice slice in deck.slices)
                    {
                        if (!FlightNear(point, slice.Min, slice.Max)) continue;
                        if (!Inside(slice.StartLeft, slice.EndLeft, slice.StartRight, point) &&
                            !Inside(slice.StartRight, slice.EndLeft, slice.EndRight, point)) continue;
                        obstruction = road.PieceId;
                        return true;
                    }
                }
            }
            obstruction = 0;
            return false;

            static bool FlightNear(Vector3 p, Vector3 min, Vector3 max) =>
                p.x >= min.x && p.x <= max.x && p.z >= min.z && p.z <= max.z &&
                p.y >= min.y - 1.1f && p.y <= max.y + .35f;

            static bool Inside(Vector3 a, Vector3 b, Vector3 c, Vector3 p) =>
                !Separates(a, b, c, p, p, p) && !Separates(b, c, a, p, p, p) && !Separates(c, a, b, p, p, p);
        }

        public static IReadOnlyList<string> Validate(InGameTrackDraft draft)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            var errors = new List<string>(Validate(draft.Layout, draft.RoadWidth));
            if (errors.Count != 0) return errors;
            string timingIssue = GetTimingSplitIssue(draft);
            if (timingIssue != null) errors.Add(timingIssue);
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

        public static string GetTimingSplitIssue(InGameTrackDraft draft)
        {
            int id = draft.TimingSplitPieceId;
            if (id == 0) return null;
            if (id <= 1 || id > draft.Layout.Route.Count ||
                draft.Layout.Route[id - 1].BranchId != InGameTrackLayout.MainBranchId)
                return "The timing split needs a piece on the shared main road.";
            if (TrackGapJump.IsAir(draft.Layout.Route[id - 1], InGameTrackRuntimeBuilder.TimingSplitU))
                return "Place the timing split on a grounded piece clear of the jump.";
            return draft.Layout.HasFinish && draft.Layout.CanBypassPiece(id)
                ? $"A route can bypass the timing split on piece {id}. Move it past the merge."
                : null;
        }

        public static string GetPropIssue(InGameTrackDraft draft, int index)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            if (index < 0 || index >= draft.Props.Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            InGameTrackProp prop = draft.Props[index];
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            if (prop.IsGroundMounted) return null;
            if (prop.RoutePiece < 0 || prop.RoutePiece >= route.Count)
                return "Anchored to a removed road piece.";
            if (TrackGapJump.IsAir(route[prop.RoutePiece], prop.U))
                return "Place props on the takeoff or landing ramp, clear of the air gap.";
            if (prop.Spec.IsPickupSpawn) return PickupSpawnIssue(draft, index, prop);
            if (prop.Spec.IsTeeterBridge) return TeeterBridgeIssue(draft, index, route[prop.RoutePiece], prop);
            if (!prop.Spec.Collides) return null;
            float halfWidth = route[prop.RoutePiece].WidthAt(prop.U, draft.RoadWidth) * .5f;
            float edge = Mathf.Abs(prop.V) * halfWidth + prop.Spec.Radius;
            if (edge > halfWidth)
                return "Extends beyond its road surface.";
            if (prop.RoutePiece == 0 || prop.U < .11f || prop.U > .89f)
                return "Keep the start grid and checkpoint approaches clear of obstacles.";
            foreach (var (pad, u, v, propIndex) in PickupSites(draft))
            {
                if (propIndex < 0)
                {
                    if (prop.RoutePiece == pad.PieceId - 1 && Mathf.Abs(prop.U - u) < .15f &&
                        Mathf.Abs(prop.V) < .45f)
                        return "Move the obstacle clear of a pickup pad and its approach.";
                    continue;
                }
                Vector3 position = PropPosition(route[prop.RoutePiece], prop, draft.RoadWidth);
                Vector3 pickup = PickupPosition(pad, u, v, draft.RoadWidth);
                if (PickupDistanceTooSmall(position, pickup, prop.Spec.Radius + 1.15f))
                    return "Move the obstacle clear of a placed pickup spawn.";
            }
            if (!draft.Layout.IsLegacyCheckpoints)
            {
                Vector3 obstacle = PropPosition(route[prop.RoutePiece], prop, draft.RoadWidth);
                IEnumerable<TrackPiecePlacement> recoveryPieces = draft.Layout.CheckpointPieces;
                if (draft.Layout.HasFinish) recoveryPieces = recoveryPieces.Append(draft.Layout.MainRoute[^1]);
                foreach (TrackPiecePlacement gate in recoveryPieces)
                {
                    Vector3 delta = obstacle - InGameTrackRuntimeBuilder.Sample(gate, InGameTrackRuntimeBuilder.RecoveryStation(gate));
                    float radius = prop.Spec.Radius + 1.55f;
                    if (Mathf.Abs(delta.y) < prop.Spec.Height + .9f &&
                        delta.x * delta.x + delta.z * delta.z < radius * radius)
                        return $"Keep the recovery pose on piece {gate.PieceId} clear of obstacles.";
                }
            }
            return null;
        }

        internal static bool TrySnapTeeterBridge(TrackPiecePlacement piece, float u, out float snapped)
        {
            snapped = u;
            if (piece.Spec.Id is not ("straight-short" or "straight-long" or "diagonal-short" or "diagonal-long" or "bridge-straight"))
                return false;
            float margin = (TrackTeeterBridge.HalfFootprint + .1f) / TeeterRoadLength(piece);
            if (margin > .5f) return false;
            snapped = Mathf.Clamp(u, margin, 1f - margin);
            return true;
        }

        private static float TeeterRoadLength(TrackPiecePlacement piece) =>
            Vector3.Distance(InGameTrackRuntimeBuilder.Sample(piece, 0f), InGameTrackRuntimeBuilder.Sample(piece, 1f));

        private static string TeeterBridgeIssue(InGameTrackDraft draft, int index,
            TrackPiecePlacement piece, InGameTrackProp bridge)
        {
            if (!TrySnapTeeterBridge(piece, bridge.U, out float snapped) || Mathf.Abs(snapped - bridge.U) > .001f ||
                Mathf.Abs(bridge.V) > .001f || Mathf.Abs(Mathf.DeltaAngle(0f, bridge.Yaw)) > .1f)
                return "Center the teeter bridge on a level straight with room for both ramps.";
            float length = TeeterRoadLength(piece);
            const float approach = TrackTeeterBridge.HalfFootprint + 1.05f;
            foreach (var (pad, u, _, _) in PickupSites(draft))
                if (pad.PieceId == piece.PieceId && Mathf.Abs(u - bridge.U) * length < approach)
                    return "Move the teeter bridge clear of the pickup pad.";
            if (draft.TimingSplitPieceId == piece.PieceId &&
                Mathf.Abs(bridge.U - InGameTrackRuntimeBuilder.TimingSplitU) * length < approach)
                return "Move the teeter bridge clear of the timing split.";
            bool finish = draft.Layout.HasFinish && draft.Layout.MainRoute[^1].PieceId == piece.PieceId;
            bool checkpoint = draft.Layout.CheckpointPieces.Any(gate => gate.PieceId == piece.PieceId);
            float gateU = InGameTrackRuntimeBuilder.GateStation(piece, finish || draft.Layout.IsLegacyCheckpoints);
            if ((finish || checkpoint) && (Mathf.Abs(bridge.U - gateU) * length < approach ||
                Mathf.Abs(bridge.U - InGameTrackRuntimeBuilder.RecoveryU) * length < approach))
                return "Keep the teeter bridge clear of race gates and recovery poses.";
            for (int i = 0; i < draft.Props.Count; i++)
            {
                InGameTrackProp other = draft.Props[i];
                if (i == index || other.RoutePiece != bridge.RoutePiece) continue;
                float reach = other.Spec.IsTeeterBridge ? TrackTeeterBridge.HalfFootprint :
                    other.Spec.IsConveyor ? 2.5f : other.Spec.IsSweeper ? 2f : other.Spec.Radius;
                if (Mathf.Abs(bridge.U - other.U) * length < TrackTeeterBridge.HalfFootprint + reach)
                    return "Keep the deck and both approach ramps clear of other props.";
            }
            return null;
        }

        internal static IEnumerable<(TrackPiecePlacement piece, float u, float v, int propIndex)> PickupSites(InGameTrackDraft draft)
        {
            if (draft.UseAutomaticPickups)
                for (int i = 0; i < 4; i++)
                {
                    var (piece, u) = PickupAnchor(draft.Layout.MainRoute, i);
                    yield return (piece, u, 0f, -1);
                }
            for (int i = 0; i < draft.Props.Count; i++)
            {
                InGameTrackProp prop = draft.Props[i];
                if (prop.Spec.IsPickupSpawn) yield return (draft.Layout.Route[prop.RoutePiece], prop.U, prop.V, i);
            }
        }

        internal const float PickupEdgeClearance = .85f;

        internal static Vector3 PickupPosition(TrackPiecePlacement piece, float u, float v, float width) =>
            InGameTrackRuntimeBuilder.DeckPoint(piece, u, width, v * piece.WidthAt(u, width) * .5f);

        private static string PickupSpawnIssue(InGameTrackDraft draft, int index, InGameTrackProp prop)
        {
            var piece = draft.Layout.Route[prop.RoutePiece];
            float halfWidth = piece.WidthAt(prop.U, draft.RoadWidth) * .5f;
            if ((1f - Mathf.Abs(prop.V)) * halfWidth < PickupEdgeClearance - .001f)
                return "Keep the pickup pad inside the road edges.";
            if (prop.RoutePiece == 0)
                return "Keep pickup spawns clear of the starting grid.";
            Vector3 position = PickupPosition(piece, prop.U, prop.V, draft.RoadWidth);
            foreach (var (other, u, v, otherIndex) in PickupSites(draft))
                if (otherIndex != index && PickupDistanceTooSmall(position, PickupPosition(other, u, v, draft.RoadWidth), 1.8f))
                    return "Leave at least 1.8 m between pickup spawns.";
            return null;
        }

        private static bool PickupDistanceTooSmall(Vector3 a, Vector3 b, float distance)
        {
            Vector3 offset = a - b;
            return Mathf.Abs(offset.y) < 1.25f && offset.x * offset.x + offset.z * offset.z < distance * distance;
        }

        internal static (TrackPiecePlacement piece, float u) PickupAnchor(
            IReadOnlyList<TrackPiecePlacement> route, int pickup)
        {
            if (route.Count >= 4)
            {
                TrackPiecePlacement piece = route[(pickup * route.Count + route.Count / 2) / 4];
                return (piece, Station(piece, .5f));
            }
            float position = (pickup + .5f) * route.Count / 4f;
            int index = Mathf.FloorToInt(position);
            return (route[index], Station(route[index], position - index));

            static float Station(TrackPiecePlacement piece, float fallback) => TrackLoopGeometry.IsLoop(piece.Spec) ? .03f :
                TrackGapJump.IsJump(piece.Spec) ? .22f : fallback;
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

        internal static bool TryBakeBranchLine(InGameTrackDraft draft, TrackBranch branch,
            out Vector3[][] segments, out int blockedPiece)
        {
            TrackPiecePlacement split = draft.Layout.Route[branch.SplitPieceId - 1];
            TrackPiecePlacement merge = draft.Layout.Route[branch.MergePieceId - 1];
            return TrySamplePassage(draft, branch.Road, false, out segments, out blockedPiece, split, merge);
        }

        private static bool TrySamplePassage(InGameTrackDraft draft, IReadOnlyList<TrackPiecePlacement> route,
            bool closed, out Vector3[][] segments, out int blockedPiece,
            TrackPiecePlacement? split = null, TrackPiecePlacement? merge = null)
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
                    Vector3 pieceCenter = InGameTrackRuntimeBuilder.Sample(piece, u);
                    Vector3 center = pieceCenter;
                    Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(piece, u).normalized;
                    Vector3 right = legacy ? new Vector3(tangent.z, 0f, -tangent.x) :
                        InGameTrackRuntimeBuilder.Right(piece, u);
                    float width = piece.WidthAt(u, draft.RoadWidth);
                    if (!legacy && sample == 0 && (closed || pieceIndex > 0))
                        (center, width) = Seam(route[(pieceIndex + route.Count - 1) % route.Count], piece,
                            draft.RoadWidth);
                    if (!legacy && sample == SamplesPerPiece && (closed || pieceIndex + 1 < route.Count))
                        (center, width) = Seam(piece, route[(pieceIndex + 1) % route.Count], draft.RoadWidth);
                    if (sample == 0 && pieceIndex == 0 && split.HasValue)
                        (center, width) = Seam(split.Value, piece, draft.RoadWidth);
                    if (sample == SamplesPerPiece && pieceIndex == route.Count - 1 && merge.HasValue)
                        (center, width) = Seam(piece, merge.Value, draft.RoadWidth);
                    int free = 0;
                    for (int lane = 0; lane < 3; lane++)
                    {
                        float offset = legacy ? width * .3f : Mathf.Min(width * .3f, width * .5f - CarHalfWidth);
                        float lateral = (lane - 1) * offset;
                        Vector3 point = center + right * lateral;
                        float deckOffset = Vector3.Dot(point - pieceCenter, right);
                        point.y += InGameTrackRuntimeBuilder.BankHeight(piece, u, draft.RoadWidth, deckOffset);
                        lanes[index, lane] = point;
                        bool blocked = TrackGapJump.IsJump(piece.Spec) && lane != 1;
                        foreach (InGameTrackProp prop in draft.Props)
                        {
                            if (!prop.Spec.Collides || prop.Spec.IsRamp || prop.RoutePiece != piece.PieceId - 1) continue;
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
            float lateral = prop.V * piece.WidthAt(prop.U, roadWidth) * .5f;
            if (piece.Spec.BankDegrees != 0f) return InGameTrackRuntimeBuilder.DeckPoint(piece, prop.U, roadWidth, lateral);
            return InGameTrackRuntimeBuilder.Sample(piece, prop.U) + PropSide(piece, prop.U) * lateral;
        }

        internal static Vector3 PropPosition(InGameTrackDraft draft, InGameTrackProp prop) => prop.IsGroundMounted
            ? new Vector3(prop.U, draft.GroundHeight, prop.V)
            : PropPosition(draft.Layout.Route[prop.RoutePiece], prop, draft.RoadWidth);

        internal static Vector3 PropSide(TrackPiecePlacement piece, float u)
        {
            if (piece.Spec.BankDegrees != 0f) return InGameTrackRuntimeBuilder.Right(piece, u);
            Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(piece, u).normalized;
            return new Vector3(tangent.z, 0f, -tangent.x);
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

        private readonly struct DeckSlice
        {
            public readonly Vector3 StartLeft, StartRight, EndLeft, EndRight;
            public readonly Vector3 Min, Max;

            public DeckSlice(Vector3 startLeft, Vector3 startRight, Vector3 endLeft, Vector3 endRight)
            {
                StartLeft = startLeft;
                StartRight = startRight;
                EndLeft = endLeft;
                EndRight = endRight;
                Min = Vector3.Min(Vector3.Min(startLeft, startRight), Vector3.Min(endLeft, endRight));
                Max = Vector3.Max(Vector3.Max(startLeft, startRight), Vector3.Max(endLeft, endRight));
            }

            public Vector3 Center => (StartLeft + StartRight + EndLeft + EndRight) * .25f;
            public float HalfWidth => (Vector3.Distance(StartLeft, StartRight) +
                                       Vector3.Distance(EndLeft, EndRight)) * .25f;
        }

        private static (Vector3 min, Vector3 max, DeckSlice[] slices) SampleDeck(
            TrackPiecePlacement piece, float roadWidth)
        {
            int sections = TrackLoopGeometry.IsLoop(piece.Spec) ? TrackLoopGeometry.Sections : InGameTrackRuntimeBuilder.DeckSections;
            var slices = new List<DeckSlice>(sections);
            Vector3 start = InGameTrackRuntimeBuilder.Sample(piece, 0f);
            Vector3 side = InGameTrackRuntimeBuilder.Right(piece, 0f) *
                           (piece.EffectiveEntryWidth(roadWidth) * .5f);
            Vector3 left = start - side;
            Vector3 right = start + side;
            Vector3 min = Vector3.Min(left, right);
            Vector3 max = Vector3.Max(left, right);
            for (int i = 0; i < sections; i++)
            {
                float u = (i + 1f) / sections;
                float halfWidth = piece.WidthAt(u, roadWidth) * .5f;
                var slice = new DeckSlice(left, right,
                    InGameTrackRuntimeBuilder.DeckPoint(piece, u, roadWidth, -halfWidth),
                    InGameTrackRuntimeBuilder.DeckPoint(piece, u, roadWidth, halfWidth));
                if (!TrackGapJump.IsAir(piece, (i + .5f) / sections))
                {
                    slices.Add(slice);
                    min = Vector3.Min(min, slice.Min);
                    max = Vector3.Max(max, slice.Max);
                }
                left = slice.EndLeft;
                right = slice.EndRight;
            }
            return (min, max, slices.ToArray());
        }

        private static bool TooClose(TrackPiecePlacement a, (Vector3 min, Vector3 max, DeckSlice[] slices) deckA,
            TrackPiecePlacement b, (Vector3 min, Vector3 max, DeckSlice[] slices) deckB,
            List<int>[] links, bool closed, int lastMain, (Vector3 socket, float reach)? customJunction)
        {
            if (AreSeparated(deckA.min, deckA.max, deckB.min, deckB.max)) return false;
            int first = a.PieceId;
            int second = b.PieceId;
            bool aThenB = links[first].Contains(second) || closed && first == lastMain && second == 1;
            bool bThenA = links[second].Contains(first) || closed && second == lastMain && first == 1;
            bool sameEntrance = links.Any(next => next != null && next.Contains(first) && next.Contains(second));
            bool sameExit = links[first].Any(next => links[second].Contains(next));
            Vector3 aStart = InGameTrackRuntimeBuilder.World(a.Entry);
            Vector3 bStart = InGameTrackRuntimeBuilder.World(b.Entry);
            Vector3 aEnd = InGameTrackRuntimeBuilder.World(a.Exit);
            Vector3 bEnd = InGameTrackRuntimeBuilder.World(b.Exit);
            foreach (DeckSlice sliceA in deckA.slices)
                foreach (DeckSlice sliceB in deckB.slices)
                {
                    if (AreSeparated(sliceA.Min, sliceA.Max, sliceB.Min, sliceB.Max)) continue;
                    Vector3 p = sliceA.Center;
                    Vector3 q = sliceB.Center;
                    float width = sliceA.HalfWidth + sliceB.HalfWidth;
                    // Allow the shared pavement near a connected socket.
                    float junctionReach = width * 2.15f;
                    if (aThenB && Near(p, aEnd, width) && Near(q, bStart, width) ||
                        bThenA && Near(q, bEnd, width) && Near(p, aStart, width) ||
                        sameEntrance && Near(p, aStart, junctionReach) && Near(q, bStart, junctionReach) ||
                        sameExit && Near(p, aEnd, junctionReach) && Near(q, bEnd, junctionReach) ||
                        customJunction is { } join && Near(p, join.socket, join.reach) && Near(q, join.socket, join.reach))
                        continue;

                    if (Touches(sliceA.StartLeft, sliceA.EndLeft, sliceA.StartRight, sliceB) ||
                        Touches(sliceA.StartRight, sliceA.EndLeft, sliceA.EndRight, sliceB))
                        return true;
                }
            return false;
        }

        private static bool AreSeparated(Vector3 minA, Vector3 maxA, Vector3 minB, Vector3 maxB) =>
            maxA.x - minB.x <= DeckEdgeTolerance || maxB.x - minA.x <= DeckEdgeTolerance ||
            maxA.z - minB.z <= DeckEdgeTolerance || maxB.z - minA.z <= DeckEdgeTolerance ||
            minB.y - maxA.y >= BranchDeckClearance || minA.y - maxB.y >= BranchDeckClearance;

        private static bool Touches(Vector3 a, Vector3 b, Vector3 c, DeckSlice slice) =>
            TrianglesOverlap(a, b, c, slice.StartLeft, slice.EndLeft, slice.StartRight) ||
            TrianglesOverlap(a, b, c, slice.StartRight, slice.EndLeft, slice.EndRight);

        private static bool TrianglesOverlap(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e, Vector3 f) =>
            !Separates(a, b, c, d, e, f) && !Separates(b, c, a, d, e, f) &&
            !Separates(c, a, b, d, e, f) && !Separates(d, e, f, a, b, c) &&
            !Separates(e, f, d, a, b, c) && !Separates(f, d, e, a, b, c);

        private static bool Separates(Vector3 from, Vector3 to, Vector3 inside, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 edge = to - from;
            Vector3 normal = new Vector3(-edge.z, 0f, edge.x).normalized;
            if (Vector3.Dot(normal, inside - from) < 0f) normal = -normal;
            return Vector3.Dot(normal, a - from) <= DeckEdgeTolerance &&
                   Vector3.Dot(normal, b - from) <= DeckEdgeTolerance &&
                   Vector3.Dot(normal, c - from) <= DeckEdgeTolerance;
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
            Vector3 previous = InGameTrackRuntimeBuilder.Sample(road, 0f);
            for (int i = 1; i <= InGameTrackRuntimeBuilder.DeckSections; i++)
            {
                float section = (float)i / InGameTrackRuntimeBuilder.DeckSections;
                Vector3 next = InGameTrackRuntimeBuilder.Sample(road, section);
                Vector3 span = next - previous;
                Vector3 offset = support - previous;
                float lengthSquared = span.x * span.x + span.z * span.z;
                float fraction = lengthSquared > 0f
                    ? Mathf.Clamp01((span.x * offset.x + span.z * offset.z) / lengthSquared) : 0f;
                Vector3 point = Vector3.Lerp(previous, next, fraction);
                previous = next;
                float u = (i - 1 + fraction) / InGameTrackRuntimeBuilder.DeckSections;
                if (TrackGapJump.IsAir(road, (i - .5f) / InGameTrackRuntimeBuilder.DeckSections)) continue;
                float halfWidth = road.WidthAt(u, roadWidth) * .5f;
                if (road.Spec.BankDegrees != 0f)
                {
                    float lateral = Vector3.Dot(support - point, InGameTrackRuntimeBuilder.Right(road, u));
                    point.y += InGameTrackRuntimeBuilder.BankHeight(road, u, roadWidth, lateral);
                }
                if (point.y >= -.2f && point.y <= support.y && Near(point, support, halfWidth + .7f))
                    return true;
            }
            return false;
        }
    }
}
