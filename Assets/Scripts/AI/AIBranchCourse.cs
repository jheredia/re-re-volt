using System;
using System.Collections.Generic;
using UnityEngine;

namespace AI
{
    public enum AIBranchTemperament { Balanced, Cautious, Confident }

    /// <summary>Alternate racing-line samples and their directed connections, baked with the track.</summary>
    [DisallowMultipleComponent]
    public sealed class AIBranchCourse : MonoBehaviour
    {
        [Serializable]
        internal sealed class Road
        {
            [SerializeField] private string branchId;
            [SerializeField] private Vector3[] points;
            [SerializeField] private int preferredExit;
            [SerializeField] private int[] exits;
            [SerializeField, Range(0f, 1f)] private float risk;
            [SerializeField, Min(0f)] private float comfortableEntryKph;
            [SerializeField] private bool verticalLoop;

            internal Road(string branchId, Vector3[] points, int preferredExit, int[] exits,
                float risk, float comfortableEntryKph, bool verticalLoop = false)
            {
                this.branchId = branchId;
                this.points = points;
                this.preferredExit = preferredExit;
                this.exits = exits;
                this.risk = risk;
                this.comfortableEntryKph = comfortableEntryKph;
                this.verticalLoop = verticalLoop;
            }

            internal Vector3[] Points => points;
#if UNITY_EDITOR
            internal void SetPoints(Vector3[] replacement) => points = replacement;
#endif
            internal int PreferredExit => preferredExit;
            internal int[] Exits => exits;
            internal float Risk => risk;
            internal float ComfortableEntryKph => comfortableEntryKph;
            internal bool VerticalLoop => verticalLoop;
        }

        [Serializable]
        internal struct Gate
        {
            [SerializeField] private int pieceId;
            [SerializeField] private float fraction;

            internal Gate(int pieceId, float fraction)
            {
                this.pieceId = pieceId;
                this.fraction = fraction;
            }

            internal int PieceId => pieceId;
            internal int Sample(int count) => Mathf.RoundToInt(fraction * (count - 1));
        }

        [Serializable]
        public sealed class Jump
        {
            [SerializeField, Min(0)] private int entryPieceId;
            [SerializeField, Min(1)] private int gapPieceId;
            [SerializeField] private Transform takeoff;
            [SerializeField] private Transform landing;
            [SerializeField, Min(1f)] private float minimumApproachKph;
            [SerializeField, Min(1f)] private float launchKph;
            [SerializeField] private bool linkedRamps;
            [SerializeField] private Collider[] receivingRoads;

            public Jump(int entryPieceId, int gapPieceId, Transform takeoff, Transform landing,
                float minimumApproachKph, float launchKph, bool linkedRamps = false, Collider[] receivingRoads = null)
            {
                this.entryPieceId = entryPieceId;
                this.gapPieceId = gapPieceId;
                this.takeoff = takeoff;
                this.landing = landing;
                this.minimumApproachKph = minimumApproachKph;
                this.launchKph = launchKph;
                this.linkedRamps = linkedRamps;
                this.receivingRoads = receivingRoads;
            }

            public int EntryPieceId => entryPieceId;
            public int GapPieceId => gapPieceId;
            public Transform Takeoff => takeoff;
            public Transform Landing => landing;
            public float MinimumApproachKph => minimumApproachKph;
            public float LaunchKph => launchKph;
            internal bool LinkedRamps => linkedRamps;
            internal bool HasLanded(Vehicle.VehicleController car) => Presentation.TrackJumpRecovery.HasLanded(car, receivingRoads);
            internal Vector3 Direction => Vector3.ProjectOnPlane(landing.position - takeoff.position, Vector3.up).normalized;
            internal bool IsUsable => takeoff != null && landing != null &&
                minimumApproachKph > 0f && launchKph >= minimumApproachKph && !float.IsInfinity(launchKph) &&
                Vector3.Dot(landing.position - takeoff.position, Direction) > 2f &&
                Vector3.Dot(takeoff.forward, Direction) > .8f && Vector3.Dot(landing.forward, Direction) > .8f;
        }

        internal readonly struct JumpSpan
        {
            internal readonly Jump Jump;
            internal readonly float Start;
            internal readonly float End;
            internal readonly int TakeoffPoint;

            internal JumpSpan(Jump jump, AIBakedRacingLine line, int start, int end)
            {
                Jump = jump;
                Start = line.DistanceAt(start);
                End = line.DistanceAt(end);
                TakeoffPoint = start;
            }
        }

        internal readonly struct Fork
        {
            internal readonly int PieceId;
            internal readonly float Distance;
            internal readonly Vector3 Direction;

            internal Fork(int pieceId, float distance, Vector3 direction)
            {
                PieceId = pieceId;
                Distance = distance;
                Direction = direction;
            }
        }

        internal sealed class Section
        {
            internal readonly AIBakedRacingLine Line;
            internal readonly List<Fork> Forks = new();
            internal readonly List<JumpSpan> Jumps = new();
            private readonly Dictionary<int, (int first, int last)> segments = new();

            internal Section(AIBakedRacingLine line) => Line = line;

            internal void AddRoad(int pieceId, int first, int last) => segments.Add(pieceId, (first, last));

            internal (int first, int last) SegmentsAt(int pieceId)
            {
                if (!segments.TryGetValue(pieceId, out var range)) return (0, Line.Count - 2);
                // Include a seam on each side, so the cursor and steering may cross it on different ticks.
                return (Mathf.Clamp(range.first - 1, 0, Line.Count - 2),
                    Mathf.Clamp(range.last + 1, 0, Line.Count - 2));
            }
        }

        [SerializeField] private Road[] roads;
        [SerializeField] private Gate[] gates;
        [SerializeField] private Jump[] jumps = Array.Empty<Jump>();
        public IReadOnlyList<Jump> Jumps => jumps;

        public void ConfigureJumps(Jump[] authoredJumps) => jumps = authoredJumps;

#if UNITY_EDITOR
        public void SetRoadLine(int pieceId, Vector3[] rootLocalPoints)
        {
            Road road = GetRoad(pieceId) ?? throw new ArgumentOutOfRangeException(nameof(pieceId));
            road.SetPoints(rootLocalPoints);
        }

        public bool RebuildMainLine(int checkpointIndex, AIBakedRacingLine line) =>
            BuildSection(checkpointIndex, line, new Dictionary<int, int>()) != null;
#endif

        internal bool HasValidJumps()
        {
            if (jumps.Length == 0) return true;
            if (roads == null) return false;
            var entryPieces = new HashSet<int>();
            var gapPieces = new HashSet<int>();
            foreach (Jump jump in jumps)
            {
                if (jump == null || !jump.IsUsable || !jump.Takeoff.IsChildOf(transform) ||
                    !jump.Landing.IsChildOf(transform) || !gapPieces.Add(jump.GapPieceId) || GetRoad(jump.GapPieceId) == null)
                    return false;
                if (jump.EntryPieceId == 0 && jump.LinkedRamps) continue;
                if (!entryPieces.Add(jump.EntryPieceId) ||
                    Array.FindIndex(roads, road => road != null && road.PreferredExit != jump.EntryPieceId &&
                        Array.IndexOf(road.Exits, jump.EntryPieceId) >= 0) < 0)
                    return false;
                int piece = jump.EntryPieceId;
                int steps = 0;
                while (piece != jump.GapPieceId && steps++ < roads.Length && GetRoad(piece) is { } road)
                    piece = road.PreferredExit;
                if (piece != jump.GapPieceId || GetRoad(piece) == null) return false;
            }
            return true;
        }

        internal int PreferredExit(int pieceId) => GetRoad(pieceId)?.PreferredExit ?? 0;

        internal void Configure(Road[] bakedRoads, Gate[] orderedGates)
        {
            roads = bakedRoads;
            gates = orderedGates;
        }

        internal Section BuildSection(int nextGate, AIBakedRacingLine line, Dictionary<int, int> decisions)
        {
            if (roads == null || gates == null || nextGate < 0 || nextGate >= gates.Length) return null;
            Gate end = gates[nextGate];
            int pieceId = nextGate == 0 ? 1 : gates[nextGate - 1].PieceId;
            var section = new Section(line);
            var points = new List<Vector3>();
            var loopEdges = new List<bool>();
            var forks = new List<(int pieceId, int point)>();
            var spans = new List<(Jump jump, int first, int last)>();
            for (int visited = 0; visited < roads.Length; visited++)
            {
                Road road = GetRoad(pieceId);
                if (road?.Points == null || road.Points.Length < 2) return null;
                int first = visited == 0 && nextGate > 0 ? gates[nextGate - 1].Sample(road.Points.Length) : 0;
                bool atGate = pieceId == end.PieceId;
                int last = atGate ? end.Sample(road.Points.Length) : road.Points.Length - 1;
                int exit = !atGate && decisions.TryGetValue(pieceId, out int chosen) ? chosen : road.PreferredExit;
                Road exitRoad = GetRoad(exit);

                int startPoint = Mathf.Max(0, points.Count - 1);
                Jump jump = Array.Find(jumps, value => value?.GapPieceId == pieceId);
                if (jump != null && !jump.IsUsable) return null;
                int lipSample = (road.Points.Length - 1) / 3;
                int landingSample = lipSample * 2;
                int lipPoint = -1, landingPoint = -1;
                for (int sample = first; sample <= last; sample++)
                {
                    // The preceding line ends at the correct socket for this approach to a merge.
                    if (sample == 0 && visited > 0) continue;
                    // Use the selected entrance's lane at the diverging seam.
                    Vector3 point = !atGate && sample == last && exit != road.PreferredExit && exitRoad?.Points != null
                        ? exitRoad.Points[0] : road.Points[sample];
                    point = jump == null || jump.LinkedRamps ? transform.TransformPoint(point) :
                        Vector3.Lerp(jump.Takeoff.position, jump.Landing.position, sample / (float)last);
                    if (points.Count == 0 || (points[^1] - point).sqrMagnitude > .0001f)
                    {
                        if (points.Count > 0) loopEdges.Add(road.VerticalLoop);
                        points.Add(point);
                    }
                    if (sample == lipSample) lipPoint = points.Count - 1;
                    if (sample == landingSample) landingPoint = points.Count - 1;
                }
                if (jump != null)
                {
                    if (!jump.LinkedRamps) spans.Add((jump, startPoint, points.Count - 1));
                    else if (lipPoint >= 0 && landingPoint > lipPoint) spans.Add((jump, lipPoint, landingPoint));
                }
                section.AddRoad(pieceId, startPoint, points.Count - 2);
                if (!atGate && road.Exits.Length > 1 && points.Count > 1)
                    forks.Add((pieceId, points.Count - 1));
                if (!atGate)
                {
                    pieceId = exit;
                    continue;
                }

                if (points.Count < 2) return null;
                line.Configure(points.ToArray(), loopEdges.Contains(true) ? loopEdges.ToArray() : null);
                foreach (var span in spans)
                    section.Jumps.Add(new JumpSpan(span.jump, line, span.first, span.last));
                foreach (var fork in forks)
                    section.Forks.Add(new Fork(fork.pieceId, line.DistanceAt(fork.point),
                        (points[fork.point] - points[fork.point - 1]).normalized));
                return section;
            }
            return null;
        }

        internal bool WaitForJumpApproach(int pieceId, AIBranchTemperament temperament, float approachKph,
            float distanceToFork)
        {
            if (temperament != AIBranchTemperament.Confident || distanceToFork <= 7.5f) return false;
            Road fork = GetRoad(pieceId);
            if (fork == null) return false;
            foreach (Jump jump in jumps)
                if (jump != null && jump.IsUsable && Array.IndexOf(fork.Exits, jump.EntryPieceId) >= 0 &&
                    approachKph < jump.MinimumApproachKph)
                    return true;
            return false;
        }

        internal int ChooseExit(int pieceId, AIBranchTemperament temperament, float approachKph, float draw)
        {
            Road road = GetRoad(pieceId);
            if (road == null) return 0;
            float total = 1f;
            foreach (int exit in road.Exits)
                if (exit != road.PreferredExit)
                    total += AlternateWeight(exit, temperament, approachKph);
            float pick = draw * total - 1f;
            if (pick < 0f) return road.PreferredExit;
            foreach (int exit in road.Exits)
            {
                if (exit == road.PreferredExit) continue;
                pick -= AlternateWeight(exit, temperament, approachKph);
                if (pick < 0f) return exit;
            }
            return road.PreferredExit;
        }

        private Road GetRoad(int id) => roads != null && id > 0 && id <= roads.Length ? roads[id - 1] : null;

        private float AlternateWeight(int exit, AIBranchTemperament temperament, float approachKph)
        {
            Road road = GetRoad(exit);
            if (road?.Points == null || road.Points.Length < 2) return 0f;
            Jump jump = Array.Find(jumps, value => value?.EntryPieceId == exit);
            if (jump != null)
                return jump.IsUsable && temperament == AIBranchTemperament.Confident &&
                    approachKph >= jump.MinimumApproachKph ? 3f : 0f;
            float appetite = temperament switch
            {
                AIBranchTemperament.Cautious => .18f,
                AIBranchTemperament.Confident => 2.7f,
                _ => .85f
            };
            float pace = 1f - Mathf.InverseLerp(road.ComfortableEntryKph, road.ComfortableEntryKph * 1.65f, approachKph);
            return appetite * Mathf.Lerp(1f, .35f, road.Risk) * pace;
        }

        internal static float SeededDraw(ulong seed, string racerId, int pieceId, int lap)
        {
            // Specify the hash instead of relying on runtime string hashes or global RNG state.
            unchecked
            {
                ulong value = seed ^ 14695981039346656037UL;
                foreach (char character in racerId) value = (value ^ character) * 1099511628211UL;
                value = (value ^ (uint)pieceId) * 1099511628211UL;
                value = (value ^ (uint)lap) * 1099511628211UL;
                value ^= value >> 33;
                value *= 0xff51afd7ed558ccdUL;
                value ^= value >> 33;
                value *= 0xc4ceb9fe1a85ec53UL;
                value ^= value >> 33;
                return (value >> 40) * (1f / 16777216f);
            }
        }
    }
}
