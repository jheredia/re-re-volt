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

    /// <summary>Road data carries the future grip choice independently of visual theme.</summary>
    public enum TrackRoadSurface { Standard, Slick, HighGrip }
    public enum TrackRaceFormat { Circuit, PointToPoint }
    public enum TrackWidthAlignment { Centerline, LeftEdge, RightEdge }

    public sealed class TrackPieceSpec
    {
        internal TrackPieceSpec(string id, int forwardCells, int exitCells, int lateralCells,
            int turnSteps, int levelChange, bool raisedOnly, bool diagonalOnly, bool cardinalOnly)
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
        }

        public string Id { get; }
        public int ForwardCells { get; }
        public int ExitCells { get; }
        public int LateralCells { get; }
        public int TurnSteps { get; }
        public int LevelChange { get; }
        public bool RaisedOnly { get; }
        public bool DiagonalOnly { get; }
        public bool CardinalOnly { get; }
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

        internal static bool IsFork(string id) => id == "fork-left" || id == "fork-right";
        internal static bool IsMerge(string id) => id == "merge-left" || id == "merge-right";

        private static readonly TrackPieceSpec[] Pieces =
        {
            new(StartId, 8, 0, 0, 0, 0, false, false, false),
            new("straight-short", 4, 0, 0, 0, 0, false, false, true),
            new("straight-long", 8, 0, 0, 0, 0, false, false, true),
            new("diagonal-short", 4, 0, 0, 0, 0, false, true, false),
            new("diagonal-long", 8, 0, 0, 0, 0, false, true, false),
            new("transition-left-45", 3, 2, 0, 1, 0, false, false, false),
            new("transition-right-45", 3, 2, 0, -1, 0, false, false, false),
            new("corner-left-tight", 2, 2, 0, 2, 0, false, false, false),
            new("corner-right-tight", 2, 2, 0, -2, 0, false, false, false),
            new("corner-left-wide", 4, 4, 0, 2, 0, false, false, false),
            new("corner-right-wide", 4, 4, 0, -2, 0, false, false, false),
            new("s-bend-left", 6, 0, 2, 0, 0, false, false, false),
            new("s-bend-right", 6, 0, -2, 0, 0, false, false, false),
            new("ramp-up", 8, 0, 0, 0, 1, false, false, false),
            new("ramp-down", 8, 0, 0, 0, -1, false, false, false),
            new("bridge-straight", 4, 0, 0, 0, 0, true, false, false),
            new("bridge-corner-left", 4, 4, 0, 2, 0, true, false, false),
            new("bridge-corner-right", 4, 4, 0, -2, 0, true, false, false),
            new(TaperId, 8, 0, 0, 0, 0, false, false, false),
            new("fork-left", 10, 0, 6, 0, 0, false, false, false),
            new("fork-right", 10, 0, -6, 0, 0, false, false, false),
            new("merge-left", 10, 0, 6, 0, 0, false, false, false),
            new("merge-right", 10, 0, -6, 0, 0, false, false, false),
            // The last connector derives its reach from the current open socket.
            new(CloseId, 0, 0, 0, 0, 0, false, false, false)
        };

        private static readonly Dictionary<string, TrackPieceSpec> ById = BuildIndex();
        private static readonly IReadOnlyList<TrackPieceSpec> ReadOnlyPieces = Array.AsReadOnly(Pieces);

        public static IReadOnlyList<TrackPieceSpec> All => ReadOnlyPieces;

        public static bool TryGet(string id, out TrackPieceSpec spec) =>
            ById.TryGetValue(id ?? string.Empty, out spec);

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

    public readonly struct TrackPiecePlacement
    {
        internal TrackPiecePlacement(TrackPieceSpec spec, TrackSocket entry, TrackSocket exit,
            TrackRoadSurface surface, int pieceId, string branchId, float entryWidth = 0, float exitWidth = 0,
            TrackWidthAlignment alignment = TrackWidthAlignment.Centerline, bool checkpoint = false)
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

        public float EffectiveEntryWidth(float fallback) => EntryWidth == 0 ? fallback : EntryWidth;
        public float EffectiveExitWidth(float fallback) => ExitWidth == 0 ? fallback : ExitWidth;
        public float WidthAt(float u, float fallback)
        {
            float entry = EffectiveEntryWidth(fallback);
            return entry + (EffectiveExitWidth(fallback) - entry) * Math.Max(0, Math.Min(1, u));
        }

        public bool TouchesLevel(int level) =>
            level >= Math.Min(Entry.Level, Exit.Level) &&
            level <= Math.Max(Entry.Level, Exit.Level);

        public bool SampleOnLevel(float u, int level) =>
            (int)Math.Floor(Entry.Level + (Exit.Level - Entry.Level) *
                Math.Max(0f, Math.Min(1f, u)) + .5f) == level;

        internal TrackPiecePlacement With(TrackRoadSurface surface, bool checkpoint) =>
            new(Spec, Entry, Exit, surface, PieceId, BranchId, EntryWidth, ExitWidth, Alignment, checkpoint);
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
        public int SplitPieceId { get; }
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

        internal float DefaultRoadWidth { get; set; }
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
                                MainRoute[^1].Exit == MainRoute[0].Entry;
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
                start.Surface, start.PieceId, start.BranchId, checkpoint: start.IsCheckpoint));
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
                if (active != main || RaceFormat != TrackRaceFormat.Circuit ||
                    MainRoute.Count + 1 < MinimumCircuitPieces ||
                    !CanConnect(entry, start.Entry, 12, 2))
                {
                    error = "Auto-close needs a circuit approach at the start height, mostly forward, within 2–12 cells and 45° of its heading.";
                    return false;
                }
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
            if ((spec.DiagonalOnly && entry.Heading % 2 == 0) ||
                (spec.CardinalOnly && entry.Heading % 2 != 0))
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
            return true;
        }

        public bool TryPreviewFork(int splitPieceId, bool left, float width, TrackRoadSurface surface,
            out TrackPiecePlacement placement, out string error)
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
            if (!InBounds(entry, exit, out error)) return false;
            placement = new TrackPiecePlacement(spec, entry, exit, surface, route.Count + 1,
                "branch-" + (route.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), width, width);
            return true;
        }

        public bool TryFork(int splitPieceId, bool left, float width, TrackRoadSurface surface, out string error)
        {
            if (!TryPreviewFork(splitPieceId, left, width, surface, out TrackPiecePlacement piece, out error))
                return false;
            active = new TrackBranch(piece.BranchId, splitPieceId);
            branches.Add(active);
            UseManualCheckpoints();
            Add(piece);
            return true;
        }

        public bool TryPreviewMerge(int targetPieceId, out TrackPiecePlacement placement, out string error)
        {
            placement = default;
            if (active == main || active.MergePieceId != 0 || route.Count >= limits.MaximumPieces ||
                targetPieceId <= 1 || !TryGetPiece(targetPieceId, out TrackPiecePlacement target) ||
                target.BranchId == active.Id || InGameTrackKit.IsFork(target.Spec.Id) ||
                Reaches(BuildLinks(), targetPieceId, active.SplitPieceId))
            { error = "Choose a downstream piece on another road as the merge target."; return false; }
            TrackPiecePlacement previous = active.Pieces[^1];
            if (!CanConnect(previous.Exit, target.Entry, 16, 8))
            { error = "Approach the merge at the target height, mostly forward and within 16 cells and 45°."; return false; }
            float dx = target.Entry.GridX - previous.Exit.GridX;
            float dz = target.Entry.GridZ - previous.Exit.GridZ;
            float side = dz * InGameTrackKit.ForwardX(previous.Exit.Heading) -
                         dx * InGameTrackKit.ForwardZ(previous.Exit.Heading);
            InGameTrackKit.TryGet(side >= 0 ? "merge-left" : "merge-right", out TrackPieceSpec spec);
            placement = new TrackPiecePlacement(spec, previous.Exit, target.Entry, previous.Surface,
                route.Count + 1, active.Id,
                previous.ExitWidth, target.EntryWidth);
            error = null;
            return true;
        }

        public bool TryMerge(int targetPieceId, out string error)
        {
            if (!TryPreviewMerge(targetPieceId, out TrackPiecePlacement piece, out error)) return false;
            active.MergePieceId = targetPieceId;
            Add(piece);
            return true;
        }

        public bool TryRemoveLast()
        {
            if (route.Count <= 1) return false;
            TrackPiecePlacement piece = route[^1];
            TrackBranch branch = branches.Find(value => value.Id == piece.BranchId);
            if (branches.Any(value => value.MergePieceId == piece.PieceId)) return false;
            route.RemoveAt(route.Count - 1);
            branch.Pieces.RemoveAt(branch.Pieces.Count - 1);
            if (FinishPieceId == piece.PieceId) FinishPieceId = 0;
            if (InGameTrackKit.IsMerge(piece.Spec.Id)) branch.MergePieceId = 0;
            if (branch.Pieces.Count == 0)
            {
                branches.Remove(branch);
                if (active == branch) active = main;
            }
            minimumLevel = route.Min(value => Math.Min(value.Entry.Level, value.Exit.Level));
            maximumLevel = route.Max(value => Math.Max(value.Entry.Level, value.Exit.Level));
            checkpointPieces = null;
            return true;
        }

        public bool TrySetSurface(int index, TrackRoadSurface surface)
        {
            if (index <= 0 || index >= route.Count || !Enum.IsDefined(typeof(TrackRoadSurface), surface))
                return false;
            TrackPiecePlacement piece = route[index];
            Replace(piece.With(surface, piece.IsCheckpoint));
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
                    : "Mark the last main-road piece as the finish.");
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
            MainRoute[0].Entry.Level == 0 && !route.Any(piece => piece.EntryWidth != 0 || piece.ExitWidth != 0);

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
        }

        private void Replace(TrackPiecePlacement piece)
        {
            route[piece.PieceId - 1] = piece;
            TrackBranch branch = branches.Find(value => value.Id == piece.BranchId);
            int index = branch.Pieces.FindIndex(value => value.PieceId == piece.PieceId);
            branch.Pieces[index] = piece;
            checkpointPieces = null;
        }

        private static bool ValidWidth(float width) => width == 0 || width >= 3 && width <= 12;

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

        private static bool CanConnect(TrackSocket from, TrackSocket to, int maxReach, int maxLateral)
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
            return from.Level == to.Level && reachSquared >= 4 && reachSquared <= maxReach * maxReach &&
                   forward > 0 && lateral <= maxLateral && forward >= lateral * .6f &&
                   (heading <= 1 || heading == 7);
        }
    }
}
