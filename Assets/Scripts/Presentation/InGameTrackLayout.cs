using System;
using System.Collections.Generic;
using System.Linq;

namespace Presentation
{
    /// <summary>Integer road coordinates; heading is clockwise in 45-degree steps from east.</summary>
    public readonly struct TrackSocket : IEquatable<TrackSocket>
    {
        public TrackSocket(int x, int z, int level, int heading, float offsetX = 0, float offsetZ = 0)
        {
            if (heading < 0 || heading > 7) throw new ArgumentOutOfRangeException(nameof(heading));
            X = x;
            Z = z;
            Level = level;
            Heading = heading;
            OffsetX = offsetX;
            OffsetZ = offsetZ;
        }

        public int X { get; }
        public int Z { get; }
        public int Level { get; }
        public float OffsetX { get; }
        public float OffsetZ { get; }
        public float GridX => X + OffsetX;
        public float GridZ => Z + OffsetZ;
        // The direction of travel through the socket, rather than the outward face of a mesh.
        public int Heading { get; }

        public bool Equals(TrackSocket other) => X == other.X && Z == other.Z &&
                                                  Level == other.Level && Heading == other.Heading &&
                                                  OffsetX == other.OffsetX && OffsetZ == other.OffsetZ;
        public override bool Equals(object obj) => obj is TrackSocket other && Equals(other);
        public override int GetHashCode()
        {
            return HashCode.Combine(X, Z, Level, Heading, OffsetX, OffsetZ);
        }
        public static bool operator ==(TrackSocket left, TrackSocket right) => left.Equals(right);
        public static bool operator !=(TrackSocket left, TrackSocket right) => !left.Equals(right);
    }

    /// <summary>The road's driving surface, independent of its visual theme.</summary>
    public enum TrackRoadSurface { Standard, Slick, HighGrip, Conveyor }
    public enum TrackRaceFormat { Circuit, PointToPoint }
    public enum TrackMergeStyle { Road, Drop, Jump }
    public enum TrackWidthAlignment { Centerline, LeftEdge, RightEdge }
    // Low bits describe occupied sides for the junction preview and join solver.
    [Flags]
    public enum TrackRoadWalls
    {
        None = 0, Left = 1, Right = 2, Both = Left | Right,
        Garden = Both | 4, Terrace = Both | 8, Timber = Both | 16
    }

    /// <summary>Optional junction geometry. Angle is in degrees, and the two dimensions are in metres.</summary>
    [Serializable]
    public struct TrackJunctionShape : IEquatable<TrackJunctionShape>
    {
        [UnityEngine.SerializeField] private float angle;
        [UnityEngine.SerializeField] private float width;
        [UnityEngine.SerializeField] private float length;

        public TrackJunctionShape(float angle, float width, float length)
        {
            this.angle = angle;
            this.width = width;
            this.length = length;
        }

        public float Angle => angle;
        public float Width => width;
        public float Length => length;
        public bool IsCustom => !Equals(default);

        internal bool IsValid(bool fork) => angle >= (fork ? 5f : -30f) && angle <= (fork ? 40f : 30f) &&
            width >= 3f && width <= 12f && length >= (fork ? 10f : 4f) && length <= (fork ? 36f : 44f);

        internal static float BlendWidth(float entry, float exit, float middleWidth, float u)
        {
            u = Math.Max(0f, Math.Min(1f, u));
            float blended = entry + (exit - entry) * u;
            if (middleWidth <= 0f) return blended;
            float middle = 4f * u * (1f - u);
            return blended + (middleWidth - blended) * middle * middle;
        }

        public bool Equals(TrackJunctionShape other) => angle.Equals(other.angle) &&
            width.Equals(other.width) && length.Equals(other.length);
        public override bool Equals(object obj) => obj is TrackJunctionShape other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(angle, width, length);
    }

    public sealed class TrackPieceSpec
    {
        internal TrackPieceSpec(string id, int forwardCells, int exitCells, int lateralCells,
            int turnSteps, int levelChange, bool raisedOnly, bool diagonalOnly, bool cardinalOnly,
            float bankDegrees = 0f, float crestHeight = 0f)
        {
            Id = id;
            ForwardCells = forwardCells;
            ExitCells = exitCells;
            LateralCells = lateralCells;
            TurnSteps = turnSteps;
            LevelChange = levelChange;
            RaisedOnly = raisedOnly;
            DiagonalOnly = diagonalOnly;
            CardinalOnly = cardinalOnly;
            BankDegrees = bankDegrees;
            CrestHeight = crestHeight;
        }

        public string Id { get; }
        public int ForwardCells { get; }
        public int ExitCells { get; }
        public int LateralCells { get; }
        public int TurnSteps { get; }
        public int LevelChange { get; }
        internal bool IsCurvedRamp => LevelChange != 0 && Math.Abs(TurnSteps) == 2;
        public bool RaisedOnly { get; }
        public bool DiagonalOnly { get; }
        public bool CardinalOnly { get; }
        // A positive cross slope raises the right edge in the direction of travel.
        public float BankDegrees { get; }
        public float CrestHeight { get; }

        internal bool AcceptsHeading(int heading) =>
            heading % 2 == 0 ? !DiagonalOnly : !CardinalOnly;
    }

    /// <summary>Allowlisted first road kit. Exact geometry and vehicle clearance remain a later compiler gate.</summary>
    public static class InGameTrackKit
    {
        public const string Version = "kit-3";
        public const string LegacyVersion = "kit-2";
        public const string PreviousVersion = "kit-1";
        public const string StartId = "start-straight";
        public const string CloseId = "close-to-start";
        public const string TaperId = "taper";
        public const string TimberCrestId = "timber-crest";

        internal static bool IsFork(string id) => id == "fork-left" || id == "fork-right";
        internal static bool IsMerge(string id) => id is "merge-left" or "merge-right" or "merge-drop" or "merge-jump";

        private static readonly TrackPieceSpec[] Pieces =
        {
            new(StartId, 8, 0, 0, 0, 0, false, false, false),
            new("straight-short", 4, 0, 0, 0, 0, false, false, true),
            new("straight-long", 8, 0, 0, 0, 0, false, false, true),
            new("straight-24m", 12, 0, 0, 0, 0, false, false, true),
            new(TimberCrestId, 12, 0, 0, 0, 0, false, false, false, crestHeight: .55f),
            new("conveyor-straight", 8, 0, 0, 0, 0, false, false, true),
            new("diagonal-short", 4, 0, 0, 0, 0, false, true, false),
            new("diagonal-long", 8, 0, 0, 0, 0, false, true, false),
            new("transition-left-45", 3, 2, 0, 1, 0, false, false, false),
            new("transition-right-45", 3, 2, 0, -1, 0, false, false, false),
            new("corner-left-tight", 2, 2, 0, 2, 0, false, false, false),
            new("corner-right-tight", 2, 2, 0, -2, 0, false, false, false),
            new("corner-left-tight-9m", 3, 3, 0, 2, 0, false, false, false),
            new("corner-right-tight-9m", 3, 3, 0, -2, 0, false, false, false),
            new("corner-left-tight-12m", 4, 4, 0, 2, 0, false, false, false),
            new("corner-right-tight-12m", 4, 4, 0, -2, 0, false, false, false),
            new("corner-left-wide", 4, 4, 0, 2, 0, false, false, false),
            new("corner-right-wide", 4, 4, 0, -2, 0, false, false, false),
            new("straight-banked-left", 8, 0, 0, 0, 0, false, false, false, 12f),
            new("straight-banked-right", 8, 0, 0, 0, 0, false, false, false, -12f),
            new("corner-left-banked", 4, 4, 0, 2, 0, false, false, false, -12f),
            new("corner-right-banked", 4, 4, 0, -2, 0, false, false, false, 12f),
            new("s-bend-left", 6, 0, 2, 0, 0, false, false, false),
            new("s-bend-right", 6, 0, -2, 0, 0, false, false, false),
            new("ramp-up", 8, 0, 0, 0, 1, false, false, false),
            new("ramp-down", 8, 0, 0, 0, -1, false, false, false),
            new("ramp-up-left", 4, 4, 0, -2, 1, false, false, false),
            new("ramp-up-right", 4, 4, 0, 2, 1, false, false, false),
            new("ramp-down-left", 4, 4, 0, -2, -1, false, false, false),
            new("ramp-down-right", 4, 4, 0, 2, -1, false, false, false),
            new("ramp-up-left-wide", 8, 8, 0, -2, 1, false, false, false),
            new("ramp-up-right-wide", 8, 8, 0, 2, 1, false, false, false),
            new("ramp-down-left-wide", 8, 8, 0, -2, -1, false, false, false),
            new("ramp-down-right-wide", 8, 8, 0, 2, -1, false, false, false),
            new(TrackLoopGeometry.Id, TrackLoopGeometry.ForwardCells, 0, TrackLoopGeometry.LateralCells, 0, 0, false, false, true),
            new("gap-jump-skim", 11, 0, 0, 0, 0, false, false, true),
            new("gap-jump-low", 11, 0, 0, 0, 0, false, false, true),
            new("gap-jump-short", 11, 0, 0, 0, 0, false, false, true),
            new("gap-jump-medium", 13, 0, 0, 0, 0, false, false, true),
            new("gap-jump-long", 15, 0, 0, 0, 0, false, false, true),
            new("gap-jump-cross-left", 24, 0, 12, 0, 0, false, false, true),
            new("gap-jump-cross-right", 24, 0, -12, 0, 0, false, false, true),
            new("bridge-straight", 4, 0, 0, 0, 0, true, false, false),
            new("bridge-corner-left", 4, 4, 0, 2, 0, true, false, false),
            new("bridge-corner-right", 4, 4, 0, -2, 0, true, false, false),
            new(TaperId, 8, 0, 0, 0, 0, false, false, false),
            new("fork-left", 10, 0, 6, 0, 0, false, false, false),
            new("fork-right", 10, 0, -6, 0, 0, false, false, false),
            new("merge-left", 10, 0, 6, 0, 0, false, false, false),
            new("merge-right", 10, 0, -6, 0, 0, false, false, false),
            new("merge-drop", 10, 0, 0, 0, 0, false, false, false),
            new("merge-jump", 10, 0, 0, 0, 0, false, false, false),
            new("straight-12m", 6, 0, 0, 0, 0, false, false, true),
            new("straight-28m", 14, 0, 0, 0, 0, false, false, true),
            new("straight-32m", 16, 0, 0, 0, 0, false, false, true),
            new("straight-36m", 18, 0, 0, 0, 0, false, false, true),
            new("corner-left-boulevard", 6, 6, 0, 2, 0, false, false, false),
            new("corner-right-boulevard", 6, 6, 0, -2, 0, false, false, false),
            new("ramp-down-right-boulevard", 12, 12, 0, 2, -1, false, false, false),
            new("ramp-up-24m", 12, 0, 0, 0, 1, false, false, false),
            new("ramp-down-24m", 12, 0, 0, 0, -1, false, false, false),
            new("s-bend-left-long", 9, 0, 3, 0, 0, false, false, false),
            new("s-bend-right-long", 9, 0, -3, 0, 0, false, false, false),
            new("table-passage", 12, 0, 0, 0, 0, false, false, false),
            new("timber-hump", 18, 0, 0, 0, 0, false, false, false, crestHeight: 1.45f),
            new("gap-jump-canal", 17, 0, 0, 0, 0, false, false, true),
            new("gap-jump-lock", 17, 0, 0, 0, 0, false, false, true),
            new("straight-6m", 3, 0, 0, 0, 0, false, false, true),
            new("straight-18m", 9, 0, 0, 0, 0, false, false, true),
            new("straight-40m", 20, 0, 0, 0, 0, false, false, true),
            new("straight-42m", 21, 0, 0, 0, 0, false, false, true),
            new("straight-48m", 24, 0, 0, 0, 0, false, false, true),
            new("straight-54m", 27, 0, 0, 0, 0, false, false, true),
            new("straight-56m", 28, 0, 0, 0, 0, false, false, true),
            new("straight-72m", 36, 0, 0, 0, 0, false, false, true),
            new("straight-90m", 45, 0, 0, 0, 0, false, false, true),
            new("corner-left-court", 9, 9, 0, 2, 0, false, false, false),
            new("corner-right-court", 9, 9, 0, -2, 0, false, false, false),
            new("corner-right-square", 12, 12, 0, -2, 0, false, false, false),
            new("ramp-down-right-court", 18, 18, 0, 2, -1, false, false, false),
            new("ramp-up-30m", 15, 0, 0, 0, 1, false, false, false),
            new("ramp-up-36m", 18, 0, 0, 0, 1, false, false, false),
            new("ramp-down-36m", 18, 0, 0, 0, -1, false, false, false),
            new("s-bend-left-court", 18, 0, 6, 0, 0, false, false, false),
            new("s-bend-right-court", 18, 0, -6, 0, 0, false, false, false),
            new("restaurant", 21, 0, 0, 0, 0, false, false, true),
            new("root-bed", 21, 0, 0, 0, 0, false, false, true, crestHeight: .23f),
            new("plank-kicker", 18, 0, 0, 0, 0, false, false, true, crestHeight: .96f),
            new("drain-descent", 24, 0, 0, 0, -2, false, false, true),
            new("drain-crossing", 36, 0, 24, 0, 0, false, false, true),
            // The last connector derives its reach from the current open socket.
            new(CloseId, 0, 0, 0, 0, 0, false, false, false)
        };

        private static readonly Dictionary<string, TrackPieceSpec> ById = BuildIndex();
        private static readonly IReadOnlyList<TrackPieceSpec> ReadOnlyPieces = Array.AsReadOnly(Pieces);

        public static IReadOnlyList<TrackPieceSpec> All => ReadOnlyPieces;

        public static bool TryGet(string id, out TrackPieceSpec spec) =>
            ById.TryGetValue(id ?? string.Empty, out spec);

        public static bool IsWideDeckTightTurn(string id) =>
            id is "corner-left-tight-9m" or "corner-right-tight-9m" or
                "corner-left-tight-12m" or "corner-right-tight-12m";

        public static string FitTightTurn(string id, float width) => width > 8f ? id switch
        {
            "corner-left-tight" => width > 9f ? "corner-left-tight-12m" : "corner-left-tight-9m",
            "corner-right-tight" => width > 9f ? "corner-right-tight-12m" : "corner-right-tight-9m",
            _ => id
        } : id;

        private static Dictionary<string, TrackPieceSpec> BuildIndex()
        {
            var result = new Dictionary<string, TrackPieceSpec>(Pieces.Length, StringComparer.Ordinal);
            foreach (TrackPieceSpec spec in Pieces) result.Add(spec.Id, spec);
            return result;
        }

        internal static TrackSocket Exit(TrackSocket entry, TrackPieceSpec spec)
        {
            int exitHeading = (entry.Heading + spec.TurnSteps + 8) % 8;
            (int dx, int dz) = Direction(entry.Heading);
            (int ex, int ez) = Direction(exitHeading);
            (int sx, int sz) = Direction((entry.Heading + 2) % 8);
            return new TrackSocket(entry.X + dx * spec.ForwardCells + ex * spec.ExitCells - sx * spec.LateralCells,
                entry.Z + dz * spec.ForwardCells + ez * spec.ExitCells - sz * spec.LateralCells,
                entry.Level + spec.LevelChange, exitHeading, entry.OffsetX, entry.OffsetZ);
        }

        private static (int x, int z) Direction(int heading)
        {
            // Clockwise compass ordering in the XZ plane: E, SE, S, SW, W, NW, N, NE.
            return heading switch
            {
                0 => (1, 0), 1 => (1, -1), 2 => (0, -1), 3 => (-1, -1),
                4 => (-1, 0), 5 => (-1, 1), 6 => (0, 1), _ => (1, 1)
            };
        }

        internal static int ForwardX(int heading) => Direction(heading).x;
        internal static int ForwardZ(int heading) => Direction(heading).z;
    }

    public sealed class InGameTrackLimits
    {
        public InGameTrackLimits(int maximumLevel = 100, int maximumPieces = 128, int minimumLoopPieces = 12,
            int maximumCoordinate = 512)
        {
            if (maximumLevel < 1 || maximumLevel > 4096) throw new ArgumentOutOfRangeException(nameof(maximumLevel));
            if (maximumPieces < 4 || maximumPieces > 1024) throw new ArgumentOutOfRangeException(nameof(maximumPieces));
            if (minimumLoopPieces < 4 || minimumLoopPieces > maximumPieces)
                throw new ArgumentOutOfRangeException(nameof(minimumLoopPieces));
            if (maximumCoordinate < 32 || maximumCoordinate > 8192)
                throw new ArgumentOutOfRangeException(nameof(maximumCoordinate));
            MaximumLevel = maximumLevel;
            MaximumPieces = maximumPieces;
            MinimumLoopPieces = minimumLoopPieces;
            MaximumCoordinate = maximumCoordinate;
        }

        public int MaximumLevel { get; }
        public int MaximumPieces { get; }
        public int MinimumLoopPieces { get; }
        public int MaximumCoordinate { get; }
    }

    internal readonly struct TrackBankProfile
    {
        internal TrackBankProfile(float leftHeight, float rightHeight, bool linear = false)
        {
            LeftHeight = leftHeight;
            RightHeight = rightHeight;
            IsLinear = linear;
        }

        internal float LeftHeight { get; }
        internal float RightHeight { get; }
        internal bool IsLinear { get; }

        internal float Height(float across)
        {
            float left = 1f - across;
            return IsLinear ? LeftHeight * left + RightHeight * across :
                LeftHeight * left * left + RightHeight * across * across;
        }

        internal static TrackBankProfile AtJoin(float beforeSlope, float beforeWidth, float afterSlope,
            float afterWidth, float afterCenter, bool atEntry, bool flush)
        {
            if (flush)
                return new TrackBankProfile((Math.Max(0f, -beforeSlope) + Math.Max(0f, -afterSlope)) * beforeWidth * .5f,
                    (Math.Max(0f, beforeSlope) + Math.Max(0f, afterSlope)) * beforeWidth * .5f);

            // Use one slanted plane at a width change so both meshes agree at every point in the overlap.
            float slope = (beforeSlope + afterSlope) * .5f;
            float lowEdge = slope >= 0f ? Math.Min(-beforeWidth * .5f, afterCenter - afterWidth * .5f) :
                Math.Max(beforeWidth * .5f, afterCenter + afterWidth * .5f);
            float center = atEntry ? afterCenter : 0f;
            float halfWidth = (atEntry ? afterWidth : beforeWidth) * .5f;
            return new TrackBankProfile((center - halfWidth - lowEdge) * slope,
                (center + halfWidth - lowEdge) * slope, linear: true);
        }
    }

    public readonly struct TrackPiecePlacement
    {
        internal TrackPiecePlacement(TrackPieceSpec spec, TrackSocket entry, TrackSocket exit,
            TrackRoadSurface surface, int pieceId, string branchId, float entryWidth = 0, float exitWidth = 0,
            TrackWidthAlignment alignment = TrackWidthAlignment.Centerline, bool checkpoint = false,
            TrackRoadWalls walls = TrackRoadWalls.None, TrackBankProfile entryBank = default,
            TrackBankProfile exitBank = default, float entryGrade = 0f, float exitGrade = 0f,
            bool joinedEntry = false, bool joinedExit = false, TrackJunctionShape junction = default)
        {
            Spec = spec;
            Entry = entry;
            Exit = exit;
            Surface = surface;
            PieceId = pieceId;
            BranchId = branchId;
            EntryWidth = entryWidth;
            ExitWidth = exitWidth;
            Alignment = alignment;
            IsCheckpoint = checkpoint;
            Walls = walls;
            EntryBank = entryBank;
            ExitBank = exitBank;
            EntryGrade = entryGrade;
            ExitGrade = exitGrade;
            JoinedEntry = joinedEntry;
            JoinedExit = joinedExit;
            Junction = junction;
        }

        public TrackPieceSpec Spec { get; }
        public TrackSocket Entry { get; }
        public TrackSocket Exit { get; }
        public TrackRoadSurface Surface { get; }
        public int PieceId { get; }
        public string BranchId { get; }
        public float EntryWidth { get; }
        public float ExitWidth { get; }
        public TrackWidthAlignment Alignment { get; }
        public bool IsCheckpoint { get; }
        public TrackRoadWalls Walls { get; }
        public TrackJunctionShape Junction { get; }
        internal TrackBankProfile EntryBank { get; }
        internal TrackBankProfile ExitBank { get; }
        internal float EntryGrade { get; }
        internal float ExitGrade { get; }
        internal bool JoinedEntry { get; }
        internal bool JoinedExit { get; }

        public float EffectiveEntryWidth(float fallback) => EntryWidth == 0 ? fallback : EntryWidth;
        public float EffectiveExitWidth(float fallback) => ExitWidth == 0 ? fallback : ExitWidth;
        public float WidthAt(float u, float fallback)
        {
            float middle = Junction.IsCustom && InGameTrackKit.IsMerge(Spec.Id) ? Junction.Width : 0f;
            return TrackJunctionShape.BlendWidth(EffectiveEntryWidth(fallback), EffectiveExitWidth(fallback), middle, u);
        }

        public bool TouchesLevel(int level) =>
            level >= Math.Min(Entry.Level, Exit.Level) &&
            level <= Math.Max(Entry.Level, Exit.Level);

        public bool SampleOnLevel(float u, int level) =>
            (int)Math.Floor(Entry.Level + (Exit.Level - Entry.Level) *
                Math.Max(0f, Math.Min(1f, u)) + .5f) == level;

        internal TrackPiecePlacement With(TrackRoadSurface surface, bool checkpoint, TrackRoadWalls? walls = null) =>
            new(Spec, Entry, Exit, surface, PieceId, BranchId, EntryWidth, ExitWidth, Alignment, checkpoint,
                walls ?? Walls, EntryBank, ExitBank, EntryGrade, ExitGrade, JoinedEntry, JoinedExit, Junction);

        internal TrackPiecePlacement WithRoadSeams(TrackBankProfile entry, TrackBankProfile exit,
            float entryGrade, float exitGrade, bool joinedEntry, bool joinedExit) =>
            new(Spec, Entry, Exit, Surface, PieceId, BranchId, EntryWidth, ExitWidth, Alignment, IsCheckpoint,
                Walls, entry, exit, entryGrade, exitGrade, joinedEntry, joinedExit, Junction);
    }

    public sealed class TrackBranch
    {
        internal readonly List<TrackPiecePlacement> Pieces = new();

        internal TrackBranch(string id, int splitPieceId = 0)
        {
            Id = id;
            SplitPieceId = splitPieceId;
            Road = Pieces.AsReadOnly();
        }

        public string Id { get; }
        public int SplitPieceId { get; internal set; }
        public int MergePieceId { get; internal set; }
        public IReadOnlyList<TrackPiecePlacement> Road { get; }
    }

    /// <summary>Directed road layout. Each branch has an explicit departure and rejoin.</summary>
    public sealed class InGameTrackLayout
    {
        public const string MainBranchId = "main";
        internal const float CellSize = 2f;
        private readonly List<TrackPiecePlacement> route = new();
        private readonly List<TrackBranch> branches = new();
        private readonly InGameTrackLimits limits;
        private readonly TrackBranch main = new(MainBranchId);
        private TrackBranch active;
        private int minimumLevel;
        private int maximumLevel;
        private IReadOnlyList<TrackPiecePlacement> checkpointPieces;

        public InGameTrackLayout(InGameTrackLimits limits = null, int startHeading = 0, bool advanced = false,
            float defaultRoadWidth = 9f)
        {
            this.limits = limits ?? new InGameTrackLimits();
            IsLegacyCheckpoints = !advanced;
            DefaultRoadWidth = defaultRoadWidth;
            Route = route.AsReadOnly();
            Branches = branches.AsReadOnly();
            branches.Add(main);
            active = main;
            TrackPieceSpec start = InGameTrackKit.All[0];
            var entry = new TrackSocket(0, 0, 0, startHeading);
            Add(new TrackPiecePlacement(start, entry, InGameTrackKit.Exit(entry, start),
                TrackRoadSurface.Standard, 1, main.Id));
        }

        private float defaultRoadWidth;
        internal float DefaultRoadWidth
        {
            get => defaultRoadWidth;
            set { defaultRoadWidth = value; RefreshRoadSeams(); }
        }
        public IReadOnlyList<TrackPiecePlacement> Route { get; }
        public IReadOnlyList<TrackPiecePlacement> MainRoute => main.Road;
        public IReadOnlyList<TrackBranch> Branches { get; }
        public string ActiveBranchId => active.Id;
        public TrackRaceFormat RaceFormat { get; private set; }
        public bool IsLegacyCheckpoints { get; private set; }
        public int LapCount => RaceFormat == TrackRaceFormat.PointToPoint ? 1 : 3;
        public int FinishPieceId { get; private set; }
        public int MaximumLevel => limits.MaximumLevel;
        public int ElevationSpanLimit => limits.MaximumLevel;
        public TrackSocket OpenEnd => active.Pieces[^1].Exit;
        public bool IsClosed => RaceFormat == TrackRaceFormat.Circuit && MainRoute.Count > 1 &&
                                SameConnection(MainRoute[^1].Exit, MainRoute[0].Entry);
        public bool HasFinish => RaceFormat == TrackRaceFormat.Circuit ? IsClosed : FinishPieceId != 0;
        public IReadOnlyList<TrackPiecePlacement> CheckpointPieces => IsLegacyCheckpoints ? MainRoute :
            checkpointPieces ??= Order(BuildLinks()).Select(id => route[id - 1])
                .Where(piece => piece.IsCheckpoint).ToArray();
        public int CheckpointCount => IsLegacyCheckpoints ? MainRoute.Count : CheckpointPieces.Count + 1;

        public bool TrySetStartLevel(int level, out string error)
        {
            if (route.Count != 1)
            { error = "Set the start elevation before adding road."; return false; }
            if (level < -4096 || level > 4096)
            { error = "Choose a start elevation between −4096 and +4096 steps."; return false; }
            var start = route[0];
            var entry = new TrackSocket(0, 0, level, start.Entry.Heading);
            Replace(new TrackPiecePlacement(start.Spec, entry, InGameTrackKit.Exit(entry, start.Spec),
                start.Surface, start.PieceId, start.BranchId, checkpoint: start.IsCheckpoint, walls: start.Walls));
            minimumLevel = maximumLevel = level;
            error = null;
            return true;
        }

        public bool TrySetRaceFormat(TrackRaceFormat format, out string error)
        {
            if (!Enum.IsDefined(typeof(TrackRaceFormat), format) || (IsClosed && format != RaceFormat))
            { error = "Undo the circuit closure before switching race format."; return false; }
            if (format != RaceFormat)
            {
                UseManualCheckpoints();
                FinishPieceId = 0;
                RaceFormat = format;
            }
            error = null;
            return true;
        }

        public bool TrySetFinish(int pieceId, out string error)
        {
            if (RaceFormat != TrackRaceFormat.PointToPoint || MainRoute.Count < 2 ||
                pieceId != MainRoute[^1].PieceId)
            { error = "Choose the last piece on the main route as the separate finish."; return false; }
            FinishPieceId = FinishPieceId == pieceId ? 0 : pieceId;
            error = null;
            return true;
        }

        public bool TrySnapToFinish(out string error)
        {
            if (RaceFormat != TrackRaceFormat.PointToPoint || MainRoute.Count < 2)
            { error = "Add road and choose Point-to-Point to snap a finish to the main road."; return false; }
            FinishPieceId = MainRoute[^1].PieceId;
            error = null;
            return true;
        }

        public bool TrySetCheckpoint(int pieceId, bool marked, out string error)
        {
            if (!TryGetPiece(pieceId, out TrackPiecePlacement piece))
            { error = "Select a road piece to edit its checkpoint."; return false; }
            UseManualCheckpoints();
            Replace(piece.With(piece.Surface, marked));
            error = null;
            return true;
        }

        public bool TrySelectBranch(string id)
        {
            TrackBranch branch = branches.Find(value => value.Id == id);
            if (branch == null) return false;
            active = branch;
            return true;
        }

        public bool TryGetOpenEnd(string id, out TrackSocket socket)
        {
            TrackBranch branch = branches.Find(value => value.Id == id);
            if (branch == null || IsSealed(branch))
            { socket = default; return false; }
            socket = branch.Pieces[^1].Exit;
            return true;
        }

        private bool IsSealed(TrackBranch branch) => branch == main ? HasFinish : branch.MergePieceId != 0;

        public bool TryAppend(string pieceId, TrackRoadSurface surface, out string error) =>
            TryAppend(pieceId, surface, 0, 0, TrackWidthAlignment.Centerline, false, out error);

        public bool TryAppend(string pieceId, TrackRoadSurface surface, float entryWidth, float exitWidth,
            TrackWidthAlignment alignment, bool checkpoint, out string error)
        {
            if (!TryPreview(pieceId, surface, entryWidth, exitWidth, alignment, checkpoint,
                out TrackPiecePlacement placement, out error)) return false;
            if (checkpoint) UseManualCheckpoints();
            Add(placement);
            return true;
        }

        public bool TryPreview(string pieceId, TrackRoadSurface surface, out TrackPiecePlacement placement,
            out string error) =>
            TryPreview(pieceId, surface, 0, 0, TrackWidthAlignment.Centerline, false, out placement, out error);

        public bool TryPreview(string pieceId, TrackRoadSurface surface, float entryWidth, float exitWidth,
            TrackWidthAlignment alignment, bool checkpoint, out TrackPiecePlacement placement, out string error)
        {
            if (!IsLegacyCheckpoints || entryWidth != 0f || exitWidth != 0f || DefaultRoadWidth > 9f)
                pieceId = InGameTrackKit.FitTightTurn(pieceId, entryWidth == 0f ? DefaultRoadWidth : entryWidth);
            if (entryWidth == 0f && exitWidth == 0f && DefaultRoadWidth > 9f &&
                InGameTrackKit.TryGet(pieceId, out TrackPieceSpec spec) && Math.Abs(spec.TurnSteps) == 2)
                entryWidth = exitWidth = DefaultRoadWidth;
            return TryPreviewExact(pieceId, surface, entryWidth, exitWidth, alignment, checkpoint,
                out placement, out error);
        }

        internal bool TryAppendSavedPiece(string pieceId, TrackRoadSurface surface, float entryWidth, float exitWidth,
            TrackWidthAlignment alignment, out string error)
        {
            if (!TryPreviewExact(pieceId, surface, entryWidth, exitWidth, alignment, false,
                    out TrackPiecePlacement placement, out error)) return false;
            Add(placement);
            return true;
        }

        private bool TryPreviewExact(string pieceId, TrackRoadSurface surface, float entryWidth, float exitWidth,
            TrackWidthAlignment alignment, bool checkpoint, out TrackPiecePlacement placement, out string error)
        {
            placement = default;
            if (IsSealed(active)) { error = "This road end is already connected or marked as the finish."; return false; }
            if (route.Count >= limits.MaximumPieces) { error = "Road piece limit reached."; return false; }
            if (!InGameTrackKit.TryGet(pieceId, out TrackPieceSpec spec) || spec.Id == InGameTrackKit.StartId ||
                InGameTrackKit.IsFork(pieceId) || InGameTrackKit.IsMerge(pieceId))
            { error = "Choose a road piece from the palette."; return false; }
            if (!Enum.IsDefined(typeof(TrackRoadSurface), surface) ||
                !Enum.IsDefined(typeof(TrackWidthAlignment), alignment) ||
                !ValidWidth(entryWidth) || !ValidWidth(exitWidth))
            { error = "Choose supported road widths, alignment, and surface."; return false; }

            TrackPiecePlacement previous = active.Pieces[^1];
            TrackSocket entry = previous.Exit;
            if (spec.Id == InGameTrackKit.CloseId)
            {
                TrackPiecePlacement start = MainRoute[0];
                error = CloseConnectionIssue(entry, start.Entry);
                if (error != null) return false;
                placement = new TrackPiecePlacement(spec, entry, start.Entry, surface, route.Count + 1, active.Id,
                    previous.ExitWidth, start.EntryWidth, checkpoint: checkpoint);
                error = null;
                return true;
            }

            if (spec.Id != InGameTrackKit.TaperId && entryWidth != exitWidth ||
                spec.Id == InGameTrackKit.TaperId && entryWidth == exitWidth)
            { error = "Set two different widths for a taper, or one width for a regular piece."; return false; }
            if (spec.RaisedOnly && entry.Level == 0)
            { error = "Bridge pieces require a raised or lowered road level."; return false; }
            if (!spec.AcceptsHeading(entry.Heading))
            { error = "This road piece does not fit the open end's heading."; return false; }

            float width = entryWidth == 0 ? DefaultRoadWidth : entryWidth;
            float priorWidth = previous.EffectiveExitWidth(DefaultRoadWidth);
            entry = Align(entry, priorWidth, width, alignment);
            TrackSocket exit = InGameTrackKit.Exit(entry, spec);
            if (spec.Id == InGameTrackKit.TaperId)
                exit = Align(exit, width, exitWidth == 0 ? DefaultRoadWidth : exitWidth, alignment);
            if (!InBounds(entry, exit, out error)) return false;

            placement = new TrackPiecePlacement(spec, entry, exit, surface, route.Count + 1, active.Id,
                entryWidth, exitWidth, alignment, checkpoint);
            placement = placement.WithRoadSeams(BankSeam(previous, placement, atEntry: true), default,
                SharedGrade(previous, placement), 0f, IsFlushSeam(previous, placement), false);
            return true;
        }

        public bool TryPreviewFork(int splitPieceId, bool left, float width, TrackRoadSurface surface,
            out TrackPiecePlacement placement, out string error) =>
            TryPreviewFork(splitPieceId, left, width, surface, default, out placement, out error);

        public bool TryPreviewFork(int splitPieceId, bool left, float width, TrackRoadSurface surface,
            TrackJunctionShape shape, out TrackPiecePlacement placement, out string error)
        {
            placement = default;
            string id = left ? "fork-left" : "fork-right";
            if (route.Count >= limits.MaximumPieces || !TryGetPiece(splitPieceId, out TrackPiecePlacement source) ||
                FinishPieceId == splitPieceId || source.Spec.Id == InGameTrackKit.CloseId ||
                InGameTrackKit.IsMerge(source.Spec.Id))
            { error = "Choose a road piece with a usable exit for the fork."; return false; }
            if (!ValidWidth(width) || !Enum.IsDefined(typeof(TrackRoadSurface), surface))
            { error = "Choose a supported road width and surface."; return false; }
            if (branches.Any(branch => branch.SplitPieceId == splitPieceId && branch.Pieces[0].Spec.Id == id))
            { error = "A fork already leaves this road on that side."; return false; }
            InGameTrackKit.TryGet(id, out TrackPieceSpec spec);
            TrackSocket entry = source.Exit;
            TrackSocket exit = InGameTrackKit.Exit(entry, spec);
            if (shape.IsCustom)
            {
                if (!shape.IsValid(fork: true))
                { error = "Choose a fork angle, width, and length within the displayed ranges."; return false; }
                var forward = InGameTrackRuntimeBuilder.Direction(entry.Heading);
                var leftward = new UnityEngine.Vector3(-forward.z, 0f, forward.x);
                float sideways = shape.Length * (float)Math.Tan(shape.Angle * Math.PI / 180) * (left ? 1f : -1f);
                var delta = (forward * shape.Length + leftward * sideways) / CellSize;
                int x = (int)Math.Round(delta.x), z = (int)Math.Round(delta.z);
                exit = new TrackSocket(entry.X + x, entry.Z + z, entry.Level, entry.Heading,
                    entry.OffsetX + delta.x - x, entry.OffsetZ + delta.z - z);
                width = shape.Width;
            }
            if (!InBounds(entry, exit, out error)) return false;
            int suffix = route.Count + 1;
            string idForBranch;
            do idForBranch = "branch-" + (suffix++).ToString(System.Globalization.CultureInfo.InvariantCulture);
            while (branches.Any(branch => branch.Id == idForBranch));
            placement = new TrackPiecePlacement(spec, entry, exit, surface, route.Count + 1, idForBranch, width, width, junction: shape);
            return true;
        }

        public bool TryFork(int splitPieceId, bool left, float width, TrackRoadSurface surface, out string error) =>
            TryFork(splitPieceId, left, width, surface, default, null, out error);

        public bool TryFork(int splitPieceId, bool left, float width, TrackRoadSurface surface,
            TrackJunctionShape shape, out string error) => TryFork(splitPieceId, left, width, surface, shape, null, out error);

        internal bool TryFork(int splitPieceId, bool left, float width, TrackRoadSurface surface,
            TrackJunctionShape shape, string savedBranch, out string error)
        {
            if (!TryPreviewFork(splitPieceId, left, width, surface, shape, out TrackPiecePlacement piece, out error))
                return false;
            if (savedBranch != null)
            {
                if (!savedBranch.StartsWith("branch-", StringComparison.Ordinal) ||
                    !int.TryParse(savedBranch.Substring(7), out int suffix) || suffix < 1 ||
                    branches.Any(branch => branch.Id == savedBranch))
                { error = "Track draft has an invalid fork ID."; return false; }
                piece = new TrackPiecePlacement(piece.Spec, piece.Entry, piece.Exit, piece.Surface, piece.PieceId,
                    savedBranch, piece.EntryWidth, piece.ExitWidth, junction: shape);
            }
            active = new TrackBranch(piece.BranchId, splitPieceId);
            branches.Add(active);
            UseManualCheckpoints();
            Add(piece);
            return true;
        }

        public bool TryPreviewMerge(int targetPieceId, out TrackPiecePlacement placement, out string error) =>
            TryPreviewMerge(targetPieceId, TrackMergeStyle.Road, out placement, out error);

        public bool TryPreviewMerge(int targetPieceId, TrackMergeStyle style, out TrackPiecePlacement placement, out string error) =>
            TryPreviewMerge(targetPieceId, style, default, out placement, out error);

        public bool TryPreviewMerge(int targetPieceId, TrackMergeStyle style, TrackJunctionShape shape,
            out TrackPiecePlacement placement, out string error)
        {
            placement = default;
            if (shape.IsCustom && style != TrackMergeStyle.Road)
            { error = "Custom junction controls apply to road merges."; return false; }
            if (shape.IsCustom && !shape.IsValid(fork: false))
            { error = "Choose a merge sweep, width, and blend length within the displayed ranges."; return false; }
            if (active == main || active.MergePieceId != 0 || route.Count >= limits.MaximumPieces ||
                targetPieceId <= 1 || !TryGetPiece(targetPieceId, out TrackPiecePlacement target) ||
                target.BranchId == active.Id || InGameTrackKit.IsFork(target.Spec.Id) ||
                Reaches(BuildLinks(), targetPieceId, active.SplitPieceId))
            { error = "Choose a downstream piece on another road as the merge target."; return false; }
            TrackPiecePlacement previous = active.Pieces[^1];
            if (!CanConnect(previous.Exit, target.Entry, shape.IsCustom ? 22 : 16, shape.IsCustom ? 13 : 8, sameLevel: false))
            { error = "Approach the merge mostly forward and within 45° of the target socket."; return false; }
            float dx = target.Entry.GridX - previous.Exit.GridX;
            float dz = target.Entry.GridZ - previous.Exit.GridZ;
            float distance = CellSize * (float)Math.Sqrt(dx * dx + dz * dz);
            if (shape.IsCustom && shape.Length > distance + .01f)
            { error = $"Blend length must fit the {distance:0.#} m gap between sockets."; return false; }
            float height = (target.Entry.Level - previous.Exit.Level) * InGameTrackRuntimeBuilder.LevelHeight;
            if (style == TrackMergeStyle.Road && Math.Abs(height) > distance * .32f)
            { error = "Allow more room for a graded road merge or use a drop or jump."; return false; }
            if (style != TrackMergeStyle.Road && (distance < 8f || distance > 28f ||
                style == TrackMergeStyle.Drop && height >= 0f || height > 0f || height < -7f))
            { error = "An air merge needs 8–28 m of forward reach and a receiving road at the same height or up to two steps below. A drop needs a lower road."; return false; }
            if (style != TrackMergeStyle.Road)
            {
                var direction = new UnityEngine.Vector3(dx, 0f, dz).normalized;
                if (UnityEngine.Vector3.Dot(direction, InGameTrackRuntimeBuilder.Direction(previous.Exit.Heading)) < .70f ||
                    UnityEngine.Vector3.Dot(direction, InGameTrackRuntimeBuilder.Direction(target.Entry.Heading)) < .70f)
                { error = "Aim both sockets along the flight path for an air merge."; return false; }
            }
            float side = dz * InGameTrackKit.ForwardX(previous.Exit.Heading) -
                         dx * InGameTrackKit.ForwardZ(previous.Exit.Heading);
            string kit = style == TrackMergeStyle.Drop ? "merge-drop" : style == TrackMergeStyle.Jump ? "merge-jump" :
                side >= 0 ? "merge-left" : "merge-right";
            InGameTrackKit.TryGet(kit, out TrackPieceSpec spec);
            placement = new TrackPiecePlacement(spec, previous.Exit, target.Entry, previous.Surface,
                route.Count + 1, active.Id,
                previous.ExitWidth, target.EntryWidth, junction: shape);
            error = null;
            return true;
        }

        public bool TryMerge(int targetPieceId, out string error) => TryMerge(targetPieceId, TrackMergeStyle.Road, out error);

        public bool TryMerge(int targetPieceId, TrackMergeStyle style, out string error) =>
            TryMerge(targetPieceId, style, default, out error);

        public bool TryMerge(int targetPieceId, TrackMergeStyle style, TrackJunctionShape shape, out string error)
        {
            if (!TryPreviewMerge(targetPieceId, style, shape, out TrackPiecePlacement piece, out error)) return false;
            active.MergePieceId = targetPieceId;
            Add(piece);
            return true;
        }

        public bool TryRemoveLast() => TryRemoveBranchEnd(route[^1].BranchId, out _);

        internal bool TryRemoveBranchEnd(string branchId, out int removedId)
        {
            removedId = 0;
            TrackBranch branch = branches.Find(value => value.Id == branchId);
            if (branch == null || branch == main && branch.Pieces.Count == 1) return false;
            TrackPiecePlacement piece = branch.Pieces[^1];
            int id = piece.PieceId;
            if (branches.Any(value => value.MergePieceId == id || value.SplitPieceId == id)) return false;
            removedId = id;
            route.RemoveAt(id - 1);
            branch.Pieces.RemoveAt(branch.Pieces.Count - 1);
            FinishPieceId = FinishPieceId == id ? 0 : AfterRemoval(FinishPieceId);
            if (InGameTrackKit.IsMerge(piece.Spec.Id)) branch.MergePieceId = 0;
            if (branch.Pieces.Count == 0)
            {
                branches.Remove(branch);
                if (active == branch) active = main;
            }
            foreach (TrackBranch retained in branches)
            {
                retained.SplitPieceId = AfterRemoval(retained.SplitPieceId);
                retained.MergePieceId = AfterRemoval(retained.MergePieceId);
                for (int index = 0; index < retained.Pieces.Count; index++)
                {
                    TrackPiecePlacement old = retained.Pieces[index];
                    if (old.PieceId < id) continue;
                    var moved = new TrackPiecePlacement(old.Spec, old.Entry, old.Exit, old.Surface,
                        old.PieceId - 1, old.BranchId, old.EntryWidth, old.ExitWidth, old.Alignment, old.IsCheckpoint, old.Walls);
                    retained.Pieces[index] = moved;
                    route[moved.PieceId - 1] = moved;
                }
            }
            minimumLevel = route.Min(value => Math.Min(value.Entry.Level, value.Exit.Level));
            maximumLevel = route.Max(value => Math.Max(value.Entry.Level, value.Exit.Level));
            checkpointPieces = null;
            RefreshRoadSeams();
            return true;

            int AfterRemoval(int reference) => reference > id ? reference - 1 : reference;
        }

        public bool TrySetSurface(int index, TrackRoadSurface surface)
        {
            if (index <= 0 || index >= route.Count || !Enum.IsDefined(typeof(TrackRoadSurface), surface))
                return false;
            TrackPiecePlacement piece = route[index];
            Replace(piece.With(surface, piece.IsCheckpoint));
            return true;
        }

        public bool TrySetWalls(int pieceId, TrackRoadWalls walls)
        {
            if (!Enum.IsDefined(typeof(TrackRoadWalls), walls) || !TryGetPiece(pieceId, out TrackPiecePlacement piece))
                return false;
            Replace(piece.With(piece.Surface, piece.IsCheckpoint, walls));
            return true;
        }

        private int MinimumCircuitPieces => IsLegacyCheckpoints ? limits.MinimumLoopPieces : 4;

        public IReadOnlyList<string> ValidateTopology()
        {
            var errors = new List<string>();
            if (RaceFormat == TrackRaceFormat.Circuit && MainRoute.Count < MinimumCircuitPieces)
                errors.Add($"Add at least {MinimumCircuitPieces} road pieces for a raceable circuit.");
            if (!HasFinish)
                errors.Add(RaceFormat == TrackRaceFormat.Circuit
                    ? "Connect the main road back to the start at the same height and heading."
                    : "Choose Snap to Finish in the Route tab.");
            if (IsLegacyCheckpoints)
            {
                var visited = new HashSet<TrackSocket> { MainRoute[0].Entry };
                for (int i = 0; i < MainRoute.Count; i++)
                    if (!visited.Add(MainRoute[i].Exit) && !(i == MainRoute.Count - 1 && IsClosed))
                        errors.Add($"Piece {i + 1} revisits an existing socket.");
                return errors;
            }

            List<int>[] links = BuildLinks();
            foreach (TrackBranch branch in branches)
                if (branch != main && branch.MergePieceId == 0)
                    errors.Add($"Branch {branch.Id} ends at piece {branch.Pieces[^1].PieceId} without a merge.");
            if (Order(links).Count != route.Count)
            {
                errors.Add("A branch loops back before the finish.");
                return errors;
            }
            if (HasFinish)
            {
                int finish = MainRoute[^1].PieceId;
                foreach (TrackPiecePlacement checkpoint in CheckpointPieces)
                    if (Reaches(links, 1, finish, checkpoint.PieceId))
                        errors.Add($"A route can bypass the required checkpoint on piece {checkpoint.PieceId}.");
            }
            return errors;
        }

        internal bool UsesLegacyGeometry => IsLegacyCheckpoints && minimumLevel >= 0 &&
            MainRoute[0].Entry.Level == 0 && !route.Any(piece => piece.EntryWidth != 0 || piece.ExitWidth != 0 ||
                piece.Entry.Level != piece.Exit.Level || piece.Spec.BankDegrees != 0f ||
                piece.Spec.CrestHeight > 0f || TrackGapJump.IsJump(piece.Spec) || TrackLoopGeometry.IsLoop(piece.Spec));

        internal int GroundLevel => Math.Min(0, minimumLevel);
        internal float MaximumWorldCoordinate => limits.MaximumCoordinate * CellSize;

        private void UseManualCheckpoints()
        {
            if (!IsLegacyCheckpoints) return;
            IsLegacyCheckpoints = false;
            int count = main.Pieces.Count - (IsClosed ? 1 : 0);
            for (int index = 0; index < count; index++)
            {
                TrackPiecePlacement piece = main.Pieces[index];
                Replace(piece.With(piece.Surface, true));
            }
        }

        internal List<int>[] BuildLinks()
        {
            var links = new List<int>[route.Count + 1];
            for (int id = 1; id < links.Length; id++) links[id] = new List<int>(3);
            foreach (TrackBranch branch in branches)
            {
                IReadOnlyList<TrackPiecePlacement> pieces = branch.Road;
                if (branch.SplitPieceId != 0) links[branch.SplitPieceId].Add(pieces[0].PieceId);
                for (int i = 1; i < pieces.Count; i++)
                    links[pieces[i - 1].PieceId].Add(pieces[i].PieceId);
                if (branch.MergePieceId != 0) links[pieces[^1].PieceId].Add(branch.MergePieceId);
            }
            return links;
        }

        internal bool CanBypassPiece(int pieceId) =>
            Reaches(BuildLinks(), MainRoute[0].PieceId, MainRoute[^1].PieceId, pieceId);

        private static bool Reaches(List<int>[] links, int from, int to, int excluded = 0)
        {
            var pending = new Stack<int>();
            var seen = new bool[links.Length];
            pending.Push(from);
            while (pending.Count > 0)
            {
                int id = pending.Pop();
                if (id == excluded || seen[id]) continue;
                if (id == to) return true;
                seen[id] = true;
                foreach (int next in links[id]) pending.Push(next);
            }
            return false;
        }

        private static List<int> Order(List<int>[] links)
        {
            var indegree = new int[links.Length];
            for (int id = 1; id < links.Length; id++)
                foreach (int next in links[id]) indegree[next]++;
            var available = new SortedSet<int>();
            for (int id = 1; id < links.Length; id++)
                if (indegree[id] == 0) available.Add(id);
            var order = new List<int>(links.Length - 1);
            while (available.Count > 0)
            {
                int id = available.Min;
                available.Remove(id);
                order.Add(id);
                foreach (int next in links[id])
                    if (--indegree[next] == 0) available.Add(next);
            }
            return order;
        }

        private bool TryGetPiece(int id, out TrackPiecePlacement piece)
        {
            if (id <= 0 || id > route.Count) { piece = default; return false; }
            piece = route[id - 1];
            return true;
        }

        private void Add(TrackPiecePlacement piece)
        {
            route.Add(piece);
            active.Pieces.Add(piece);
            minimumLevel = Math.Min(minimumLevel, Math.Min(piece.Entry.Level, piece.Exit.Level));
            maximumLevel = Math.Max(maximumLevel, Math.Max(piece.Entry.Level, piece.Exit.Level));
            checkpointPieces = null;
            RefreshRoadSeams();
        }

        private void RefreshRoadSeams()
        {
            foreach (TrackBranch branch in branches)
            {
                bool wraps = branch == main && IsClosed;
                for (int i = 0; i < branch.Pieces.Count; i++)
                {
                    TrackPiecePlacement old = branch.Pieces[i];
                    bool hasBefore = i > 0 || wraps;
                    bool hasAfter = i + 1 < branch.Pieces.Count || wraps;
                    TrackPiecePlacement before = hasBefore ? branch.Pieces[(i + branch.Pieces.Count - 1) % branch.Pieces.Count] : default;
                    TrackPiecePlacement after = hasAfter ? branch.Pieces[(i + 1) % branch.Pieces.Count] : default;
                    var piece = old.WithRoadSeams(hasBefore ? BankSeam(before, old, atEntry: true) : default,
                        hasAfter ? BankSeam(old, after, atEntry: false) : default,
                        hasBefore ? SharedGrade(before, old) : 0f, hasAfter ? SharedGrade(old, after) : 0f,
                        hasBefore && IsFlushSeam(before, old), hasAfter && IsFlushSeam(old, after));
                    branch.Pieces[i] = piece;
                    route[piece.PieceId - 1] = piece;
                }
            }
        }

        private float SharedGrade(TrackPiecePlacement before, TrackPiecePlacement after)
        {
            int beforeRise = before.Exit.Level - before.Entry.Level;
            int afterRise = after.Exit.Level - after.Entry.Level;
            if (beforeRise * afterRise <= 0 || TrackGapJump.IsJump(before.Spec) || TrackGapJump.IsJump(after.Spec)) return 0f;
            if (branches.Count > 1 && branches.Any(branch => branch.SplitPieceId == before.PieceId || branch.MergePieceId == after.PieceId))
                return 0f;
            float a = beforeRise * InGameTrackRuntimeBuilder.LevelHeight / InGameTrackRuntimeBuilder.PlanLength(before);
            float b = afterRise * InGameTrackRuntimeBuilder.LevelHeight / InGameTrackRuntimeBuilder.PlanLength(after);
            return 2f * a * b / (a + b);
        }

        private bool IsFlushSeam(TrackPiecePlacement before, TrackPiecePlacement after) =>
            before.Exit.Equals(after.Entry) && before.EffectiveExitWidth(DefaultRoadWidth) == after.EffectiveEntryWidth(DefaultRoadWidth) &&
            !TrackGapJump.IsJump(before.Spec) && !TrackGapJump.IsJump(after.Spec) &&
            !TrackLoopGeometry.IsLoop(before.Spec) && !TrackLoopGeometry.IsLoop(after.Spec);

        private TrackBankProfile BankSeam(TrackPiecePlacement before, TrackPiecePlacement after, bool atEntry)
        {
            float a = before.Spec.BankDegrees, b = after.Spec.BankDegrees;
            if (a == 0f || b == 0f) return default;
            float beforeWidth = before.EffectiveExitWidth(DefaultRoadWidth);
            float afterWidth = after.EffectiveEntryWidth(DefaultRoadWidth);
            float beforeSlope = UnityEngine.Mathf.Tan(a * UnityEngine.Mathf.Deg2Rad);
            float afterSlope = UnityEngine.Mathf.Tan(b * UnityEngine.Mathf.Deg2Rad);
            var right = UnityEngine.Vector3.Cross(UnityEngine.Vector3.up,
                InGameTrackRuntimeBuilder.Direction(before.Exit.Heading));
            float afterCenter = UnityEngine.Vector3.Dot(
                InGameTrackRuntimeBuilder.World(after.Entry) - InGameTrackRuntimeBuilder.World(before.Exit), right);
            bool flush = beforeWidth == afterWidth && before.Exit == after.Entry;
            return TrackBankProfile.AtJoin(beforeSlope, beforeWidth, afterSlope, afterWidth, afterCenter, atEntry, flush);
        }

        private void Replace(TrackPiecePlacement piece)
        {
            route[piece.PieceId - 1] = piece;
            TrackBranch branch = branches.Find(value => value.Id == piece.BranchId);
            int index = branch.Pieces.FindIndex(value => value.PieceId == piece.PieceId);
            branch.Pieces[index] = piece;
            checkpointPieces = null;
        }

        private static bool ValidWidth(float width) => width == 0 || width >= 3 && width <= InGameTrackDraft.PlazaWidth;

        private bool InBounds(TrackSocket entry, TrackSocket exit, out string error)
        {
            int low = Math.Min(minimumLevel, Math.Min(entry.Level, exit.Level));
            int high = Math.Max(maximumLevel, Math.Max(entry.Level, exit.Level));
            if (high - low > ElevationSpanLimit)
            { error = $"Road elevations may span at most {ElevationSpanLimit} steps."; return false; }
            if (Math.Abs(entry.GridX) > limits.MaximumCoordinate || Math.Abs(entry.GridZ) > limits.MaximumCoordinate ||
                Math.Abs(exit.GridX) > limits.MaximumCoordinate || Math.Abs(exit.GridZ) > limits.MaximumCoordinate)
            { error = "This piece leaves the editor footprint."; return false; }
            error = null;
            return true;
        }

        private static TrackSocket Align(TrackSocket socket, float previousWidth, float nextWidth,
            TrackWidthAlignment alignment)
        {
            if (alignment == TrackWidthAlignment.Centerline || previousWidth == nextWidth) return socket;
            float sign = alignment == TrackWidthAlignment.LeftEdge ? -1 : 1;
            int forwardX = InGameTrackKit.ForwardX(socket.Heading);
            int forwardZ = InGameTrackKit.ForwardZ(socket.Heading);
            float length = (float)Math.Sqrt(forwardX * forwardX + forwardZ * forwardZ);
            float shift = sign * (previousWidth - nextWidth) * .5f / (length * CellSize);
            return new TrackSocket(socket.X, socket.Z, socket.Level, socket.Heading,
                socket.OffsetX + shift * forwardZ, socket.OffsetZ - shift * forwardX);
        }

        private static bool CanConnect(TrackSocket from, TrackSocket to, int maxReach, int maxLateral, bool sameLevel = true)
        {
            float dx = to.GridX - from.GridX;
            float dz = to.GridZ - from.GridZ;
            int fx = InGameTrackKit.ForwardX(from.Heading);
            int fz = InGameTrackKit.ForwardZ(from.Heading);
            float length = (float)Math.Sqrt(fx * fx + fz * fz);
            float forward = (dx * fx + dz * fz) / length;
            float lateral = Math.Abs(dx * fz - dz * fx) / length;
            float reachSquared = dx * dx + dz * dz;
            int heading = Math.Abs(from.Heading - to.Heading);
            return (!sameLevel || from.Level == to.Level) && reachSquared >= 4 && reachSquared <= maxReach * maxReach &&
                   forward > 0 && lateral <= maxLateral && forward >= lateral * .6f &&
                   (heading <= 1 || heading == 7);
        }

        private string CloseConnectionIssue(TrackSocket from, TrackSocket start)
        {
            if (active != main || RaceFormat != TrackRaceFormat.Circuit)
                return "Select Circuit and close the main road.";
            if (MainRoute.Count + 1 < MinimumCircuitPieces)
                return $"Build at least {MinimumCircuitPieces - 1} road pieces before closing the circuit.";
            if (from.Level != start.Level) return "Bring the last piece to the start elevation.";
            if (CanConnect(from, start, 12, 2)) return null;

            float dx = start.GridX - from.GridX;
            float dz = start.GridZ - from.GridZ;
            float fx = InGameTrackKit.ForwardX(from.Heading);
            float fz = InGameTrackKit.ForwardZ(from.Heading);
            float length = (float)Math.Sqrt(fx * fx + fz * fz);
            float forward = (dx * fx + dz * fz) / length;
            float lateral = Math.Abs(dx * fz - dz * fx) / length;
            if (from.Heading == start.Heading && lateral < .001f && forward >= .25f && forward < 2f)
                return null;
            return "Bring the open end within 24 m of the start and point it toward the start heading. Center short gaps.";
        }

        private static bool SameConnection(TrackSocket a, TrackSocket b) =>
            a.Level == b.Level && a.Heading == b.Heading && Math.Abs(a.GridX - b.GridX) < .0001f &&
            Math.Abs(a.GridZ - b.GridZ) < .0001f;
    }
}
