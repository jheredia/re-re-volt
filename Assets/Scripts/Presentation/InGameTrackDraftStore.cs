using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Presentation
{
    /// <summary>One local, possibly invalid editor draft. Only the editor may mutate it.</summary>
    public sealed class InGameTrackDraft
    {
        public const float LegacyRoadWidth = 7f;
        public const float WideRoadWidth = 9f;

        internal InGameTrackDraft(string localId, string name, string themeId, InGameTrackLayout layout,
            float roadWidth)
        {
            LocalId = localId; Name = name; ThemeId = themeId; Layout = layout;
            RoadWidth = CheckedRoadWidth(roadWidth);
            Layout.DefaultRoadWidth = RoadWidth;
            propsView = props.AsReadOnly();
        }

        private readonly List<InGameTrackProp> props = new();
        private readonly IReadOnlyList<InGameTrackProp> propsView;

        public string LocalId { get; }
        public string Name { get; private set; }
        public string ThemeId { get; private set; }
        public InGameTrackLayout Layout { get; }
        public float RoadWidth { get; private set; }
        public IReadOnlyList<InGameTrackProp> Props => propsView;

        public bool TryAddProp(string propId, int routePiece, float u, float v, float yaw, out string error)
        {
            if (!InGameTrackPropKit.TryGet(propId, out InGameTrackPropSpec spec))
            { error = "Choose an allowlisted prop."; return false; }
            if (props.Count >= 64 || spec.Collides && CountCollidableProps() >= 24)
            { error = "Prop limit reached."; return false; }
            if (!ValidPropAnchor(routePiece, u, v, yaw))
            { error = "Place the prop on a supported road surface."; return false; }
            props.Add(new InGameTrackProp(spec, routePiece, u, v, yaw));
            error = null;
            return true;
        }

        public bool TryRemoveLastProp()
        {
            if (props.Count == 0) return false;
            props.RemoveAt(props.Count - 1);
            return true;
        }

        public bool TryMoveProp(int index, int routePiece, float u, float v, float yaw,
            out string error)
        {
            if (index < 0 || index >= props.Count)
            { error = "Select a placed prop first."; return false; }
            if (!ValidPropAnchor(routePiece, u, v, yaw))
            { error = "Place the prop on a supported road surface."; return false; }
            props[index] = new InGameTrackProp(props[index].Spec, routePiece, u, v, yaw);
            error = null;
            return true;
        }

        public bool TryRemoveProp(int index)
        {
            if (index < 0 || index >= props.Count) return false;
            props.RemoveAt(index);
            return true;
        }

        private bool ValidPropAnchor(int routePiece, float u, float v, float yaw) =>
            routePiece >= 0 && routePiece < Layout.Route.Count && IsFinite(u) &&
            IsFinite(v) && IsFinite(yaw) && u >= 0f && u <= 1f && v >= -1f &&
            v <= 1f && yaw >= -360f && yaw <= 360f;

        private int CountCollidableProps()
        {
            int count = 0;
            foreach (InGameTrackProp prop in props) if (prop.Spec.Collides) count++;
            return count;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static InGameTrackDraft Create(string name = "My Club Loop", InGameTrackLimits limits = null,
            float roadWidth = WideRoadWidth, bool advanced = false) =>
            new(Guid.NewGuid().ToString("N"), CheckedName(name), "workshop",
                new InGameTrackLayout(limits, advanced: advanced, defaultRoadWidth: roadWidth), roadWidth);

        public void SetRoadWidth(float roadWidth)
        {
            float width = CheckedRoadWidth(roadWidth);
            if (width != RoadWidth && Layout.Route.Any(piece => piece.Alignment != TrackWidthAlignment.Centerline))
                throw new InvalidOperationException("Road width is set per piece on an edge-aligned layout.");
            Layout.DefaultRoadWidth = RoadWidth = width;
        }

        internal static float CheckedRoadWidth(float roadWidth)
        {
            if (roadWidth != LegacyRoadWidth && roadWidth != WideRoadWidth)
                throw new ArgumentOutOfRangeException(nameof(roadWidth));
            return roadWidth;
        }

        public void Rename(string name) => Name = CheckedName(name);

        public void SetTheme(string themeId)
        {
            if (!IsTheme(themeId)) throw new ArgumentException("Choose Workshop, Patio, or Market.", nameof(themeId));
            ThemeId = themeId;
        }

        internal static bool IsTheme(string id) => id == "workshop" || id == "patio" || id == "market";

        internal static string CheckedName(string value)
        {
            string name = value?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 48)
                throw new ArgumentException("Track name must contain 1–48 characters.", nameof(value));
            foreach (char character in name)
                if (char.IsControl(character) || character == '<' || character == '>')
                    throw new ArgumentException("Track name contains unsupported characters.", nameof(value));
            return name;
        }
    }

    /// <summary>
    /// Versioned local JSON only. Loaded coordinates are recomputed from the allowlisted kit,
    /// so a file cannot invent sockets, scene objects, or race authority.
    /// </summary>
    public sealed class InGameTrackDraftStore
    {
        private const int SchemaVersion = 3;
        private const int MaximumFileBytes = 262144;
        private readonly string directory;
        private readonly InGameTrackLimits limits;

        [Serializable]
        private sealed class SavedDraft
        {
            public int schemaVersion;
            public string kitVersion;
            public string localId;
            public string name;
            public string themeId;
            public float roadWidth;
            public TrackRaceFormat raceFormat;
            public bool legacyCheckpoints;
            public int finishPieceId;
            public string activeBranchId;
            public SavedBranch[] branches;
            public SavedPiece[] route;
            public SavedProp[] props;
        }

        [Serializable]
        private sealed class SavedBranch
        {
            public string id;
            public int splitPieceId;
            public int mergePieceId;
        }

        [Serializable]
        private sealed class SavedProp
        {
            public string id;
            public int routePiece = 0;
            public int pieceId;
            public float u;
            public float v;
            public float yaw;
        }

        [Serializable]
        private sealed class SavedPiece
        {
            public string id;
            public int x;
            public int z;
            public int level;
            public int heading;
            public int surface;
            public int pieceId;
            public string branchId;
            public float offsetX;
            public float offsetZ;
            public float entryWidth;
            public float exitWidth;
            public TrackWidthAlignment alignment;
            public bool checkpoint;
        }

        // Keep the serialized shape of an unmodified legacy layout, including its hash.
        [Serializable]
        private sealed class LegacyDraft
        {
            public int schemaVersion = 2;
            public string kitVersion = InGameTrackKit.LegacyVersion;
            public string localId;
            public string name;
            public string themeId;
            public float roadWidth;
            public LegacyPiece[] route;
            public LegacyProp[] props;
        }

        [Serializable]
        private sealed class LegacyPiece
        {
            public string id;
            public int x;
            public int z;
            public int level;
            public int heading;
            public int surface;
        }

        [Serializable]
        private sealed class LegacyProp
        {
            public string id;
            public int routePiece;
            public float u;
            public float v;
            public float yaw;
        }

        public InGameTrackDraftStore(InGameTrackLimits limits = null, string storageDirectory = null)
        {
            this.limits = limits ?? new InGameTrackLimits();
            directory = storageDirectory ?? Path.Combine(Application.persistentDataPath, "TrackDrafts");
        }

        public IReadOnlyList<string> ListLocalIds()
        {
            if (!Directory.Exists(directory)) return Array.Empty<string>();
            var ids = new List<string>();
            try
            {
                foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
                {
                    string id = Path.GetFileNameWithoutExtension(path);
                    if (IsValidLocalId(id)) ids.Add(id);
                    if (ids.Count >= 256) break;
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning("[TrackEditor] Local draft list is unavailable: " + exception.Message);
            }
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        public bool TrySave(InGameTrackDraft draft, out string error)
        {
            if (draft == null) { error = "There is no track draft to save."; return false; }
            if (!IsValidLocalId(draft.LocalId)) { error = "The track draft ID is invalid."; return false; }
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(Encode(draft), true) + "\n");
            if (bytes.Length > MaximumFileBytes) { error = "Track draft exceeds the file size limit."; return false; }
            string path = Path.Combine(directory, draft.LocalId + ".json");
            string temporary = path + ".tmp";
            string backup = path + ".bak";
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(temporary, bytes);
                if (File.Exists(path))
                {
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(path, backup);
                }
                try { File.Move(temporary, path); }
                catch
                {
                    if (!File.Exists(path) && File.Exists(backup)) File.Move(backup, path);
                    throw;
                }
                // Keep the last good revision so an interrupted subsequent save can recover.
                error = null;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                error = "Track draft could not be saved: " + exception.Message;
                return false;
            }
        }

        public bool TryLoad(string localId, out InGameTrackDraft draft, out string error)
        {
            draft = null;
            if (!IsValidLocalId(localId)) { error = "The track draft ID is invalid."; return false; }
            string path = Path.Combine(directory, localId + ".json");
            if (!File.Exists(path) && File.Exists(path + ".bak")) path += ".bak";
            try
            {
                if (!File.Exists(path)) { error = "Track draft was not found."; return false; }
                var info = new FileInfo(path);
                if (info.Length <= 0 || info.Length > MaximumFileBytes)
                { error = "Track draft has an invalid file size."; return false; }
                return TryDecode(File.ReadAllText(path, Encoding.UTF8), localId, out draft, out error);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is ArgumentException)
            {
                error = "Track draft could not be loaded: " + exception.Message;
                return false;
            }
        }

        internal static string Snapshot(InGameTrackDraft draft)
        {
            SavedDraft data = EncodeCurrent(draft);
            data.activeBranchId = draft.Layout.ActiveBranchId;
            return JsonUtility.ToJson(data);
        }

        internal bool TryRestoreSnapshot(string snapshot, out InGameTrackDraft draft, out string error) =>
            TryDecode(snapshot, null, out draft, out error);

        private bool TryDecode(string json, string expectedId, out InGameTrackDraft draft, out string error)
        {
            draft = null;
            try
            {
                SavedDraft data = JsonUtility.FromJson<SavedDraft>(json);
                if (data == null || data.schemaVersion < 1 || data.schemaVersion > SchemaVersion ||
                    !IsValidLocalId(data.localId) || expectedId != null && data.localId != expectedId ||
                    !InGameTrackDraft.IsTheme(data.themeId) || data.route == null ||
                    data.route.Length < 1 || data.route.Length > limits.MaximumPieces)
                { error = "Track draft has an incompatible schema or route."; return false; }

                bool legacy = data.schemaVersion < SchemaVersion;
                if (legacy
                    ? data.kitVersion != InGameTrackKit.LegacyVersion && data.kitVersion != InGameTrackKit.PreviousVersion
                    : data.kitVersion != InGameTrackKit.Version)
                { error = "Track draft has an incompatible road kit."; return false; }
                string name = InGameTrackDraft.CheckedName(data.name);
                float roadWidth = data.schemaVersion == 1
                    ? InGameTrackDraft.LegacyRoadWidth
                    : InGameTrackDraft.CheckedRoadWidth(data.roadWidth);
                SavedPiece first = data.route[0];
                if (first == null || first.id != InGameTrackKit.StartId || first.x != 0 || first.z != 0 ||
                    first.heading < 0 || first.heading > 7 || first.surface != (int)TrackRoadSurface.Standard ||
                    legacy && first.level != 0 ||
                    !legacy && (first.pieceId != 1 || first.branchId != InGameTrackLayout.MainBranchId ||
                        first.offsetX != 0 || first.offsetZ != 0 || first.entryWidth != 0 || first.exitWidth != 0 ||
                        first.alignment != TrackWidthAlignment.Centerline))
                { error = "Track draft has an invalid start piece."; return false; }

                var layout = new InGameTrackLayout(limits, first.heading,
                    advanced: !legacy && !data.legacyCheckpoints, defaultRoadWidth: roadWidth);
                if (!layout.TrySetStartLevel(first.level, out error)) return false;
                if (legacy)
                {
                    for (int index = 1; index < data.route.Length; index++)
                    {
                        SavedPiece piece = data.route[index];
                        if (piece == null || piece.id == InGameTrackKit.TaperId || piece.level < 0 ||
                            !SameEntry(piece, layout.OpenEnd, true) ||
                            !layout.TryAppend(piece.id, (TrackRoadSurface)piece.surface, out error))
                        { error = $"Track draft piece {index + 1} is invalid or disconnected."; return false; }
                    }
                }
                else if (!TryRestoreGraph(data, layout, out error)) return false;

                var result = new InGameTrackDraft(data.localId, name, data.themeId, layout, roadWidth);
                if (data.props != null)
                {
                    if (data.props.Length > 64)
                    { error = "Track draft has too many props."; return false; }
                    foreach (SavedProp prop in data.props)
                        if (prop == null || !result.TryAddProp(prop.id, legacy ? prop.routePiece : prop.pieceId - 1,
                                prop.u, prop.v, prop.yaw, out error))
                        { error = "Track draft contains an invalid prop."; return false; }
                }
                draft = result;
                error = null;
                return true;
            }
            catch (ArgumentException exception)
            {
                error = "Track draft could not be loaded: " + exception.Message;
                return false;
            }
        }

        private static bool TryRestoreGraph(SavedDraft data, InGameTrackLayout layout, out string error)
        {
            if (!layout.TrySetRaceFormat(data.raceFormat, out error)) return false;
            if (data.branches == null || data.branches.Length < 1 || data.branches.Length > data.route.Length)
            { error = "Track draft has an invalid branch list."; return false; }
            var branches = new Dictionary<string, SavedBranch>(StringComparer.Ordinal);
            foreach (SavedBranch branch in data.branches)
            {
                if (branch == null || string.IsNullOrEmpty(branch.id) ||
                    branch.splitPieceId < 0 || branch.splitPieceId > data.route.Length ||
                    branch.mergePieceId < 0 || branch.mergePieceId > data.route.Length ||
                    !branches.TryAdd(branch.id, branch))
                { error = "Track draft has an invalid or duplicate branch."; return false; }
            }
            if (!branches.TryGetValue(InGameTrackLayout.MainBranchId, out SavedBranch main) ||
                main.splitPieceId != 0 || main.mergePieceId != 0)
            { error = "Track draft has no valid main road."; return false; }
            if (data.route[0].checkpoint && !layout.TrySetCheckpoint(1, true, out error)) return false;
            for (int index = 1; index < data.route.Length; index++)
            {
                SavedPiece saved = data.route[index];
                if (saved == null || saved.pieceId != index + 1 || string.IsNullOrEmpty(saved.branchId) ||
                    !branches.TryGetValue(saved.branchId, out SavedBranch branch) ||
                    !Enum.IsDefined(typeof(TrackRoadSurface), saved.surface))
                { error = $"Track draft piece {index + 1} is invalid."; return false; }

                var surface = (TrackRoadSurface)saved.surface;
                bool placed;
                if (InGameTrackKit.IsFork(saved.id))
                    placed = layout.TryFork(branch.splitPieceId, saved.id == "fork-left", saved.entryWidth,
                        surface, out error);
                else if (!layout.TrySelectBranch(saved.branchId))
                { error = $"Track draft piece {index + 1} has no fork."; return false; }
                else if (InGameTrackKit.IsMerge(saved.id))
                    placed = layout.TryMerge(branch.mergePieceId, out error) &&
                             layout.TrySetSurface(index, surface);
                else
                    placed = layout.TryAppend(saved.id, surface, saved.entryWidth, saved.exitWidth, saved.alignment,
                        false, out error);

                if (!placed)
                { error = $"Track draft piece {index + 1} is invalid or disconnected. {error}"; return false; }
                TrackPiecePlacement piece = layout.Route[index];
                if (piece.Spec.Id != saved.id || piece.BranchId != saved.branchId ||
                    !SameEntry(saved, piece.Entry, false) || piece.EntryWidth != saved.entryWidth ||
                    piece.ExitWidth != saved.exitWidth || piece.Alignment != saved.alignment)
                { error = $"Track draft piece {index + 1} does not match its road connections."; return false; }
                if (saved.checkpoint && !layout.TrySetCheckpoint(saved.pieceId, true, out error)) return false;
            }
            if (layout.Branches.Count != branches.Count || layout.IsLegacyCheckpoints != data.legacyCheckpoints)
            { error = "Track draft has inconsistent branch or checkpoint settings."; return false; }
            foreach (TrackBranch branch in layout.Branches)
            {
                SavedBranch saved = branches[branch.Id];
                if (branch.SplitPieceId != saved.splitPieceId || branch.MergePieceId != saved.mergePieceId)
                { error = "Track draft has inconsistent junctions."; return false; }
            }
            if (data.finishPieceId != 0 && !layout.TrySetFinish(data.finishPieceId, out error)) return false;
            layout.TrySelectBranch(string.IsNullOrEmpty(data.activeBranchId) ? InGameTrackLayout.MainBranchId :
                data.activeBranchId);
            error = null;
            return true;
        }

        private static bool SameEntry(SavedPiece saved, TrackSocket entry, bool legacy) =>
            saved.x == entry.X && saved.z == entry.Z && saved.level == entry.Level &&
            saved.heading == entry.Heading && (legacy ||
                Math.Abs(saved.offsetX - entry.OffsetX) < .0001f &&
                Math.Abs(saved.offsetZ - entry.OffsetZ) < .0001f);

        public bool TryDuplicate(string localId, out InGameTrackDraft copy, out string error)
        {
            copy = null;
            if (!TryLoad(localId, out InGameTrackDraft source, out error)) return false;
            string suffix = " Copy";
            string name = source.Name.Length + suffix.Length > 48
                ? source.Name.Substring(0, 48 - suffix.Length) + suffix
                : source.Name + suffix;
            copy = new InGameTrackDraft(Guid.NewGuid().ToString("N"), name,
                source.ThemeId, source.Layout, source.RoadWidth);
            foreach (InGameTrackProp prop in source.Props)
                if (!copy.TryAddProp(prop.Spec.Id, prop.RoutePiece, prop.U, prop.V,
                        prop.Yaw, out error))
                { copy = null; return false; }
            if (TrySave(copy, out error)) return true;
            copy = null;
            return false;
        }

        public bool TryDelete(string localId, out string error)
        {
            if (!IsValidLocalId(localId))
            { error = "The track draft ID is invalid."; return false; }
            string path = Path.Combine(directory, localId + ".json");
            try
            {
                if (!File.Exists(path) && !File.Exists(path + ".bak"))
                { error = "Track draft was not found."; return false; }
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
                error = null;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                error = "Track draft could not be deleted: " + exception.Message;
                return false;
            }
        }

        public static string ContentRevision(InGameTrackDraft draft)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            object data = Encode(draft);
            byte[] canonical = Encoding.UTF8.GetBytes(JsonUtility.ToJson(data, false));
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(canonical);
            string version = data is LegacyDraft ? "layout-v2-" : "layout-v3-";
            return version + BitConverter.ToString(hash).Replace("-", string.Empty)
                .Substring(0, 48).ToLowerInvariant();
        }

        /// <summary>Writes a portable JSON copy for Unity Editor import or later friend sharing.</summary>
        public bool TryExport(InGameTrackDraft draft, out string exportedPath, out string error)
        {
            exportedPath = null;
            if (!TrySave(draft, out error)) return false;
            string source = Path.Combine(directory, draft.LocalId + ".json");
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                DownloadTrackLayout(draft.LocalId + ".json", File.ReadAllText(source, Encoding.UTF8));
                exportedPath = draft.LocalId + ".json";
                error = null;
                return true;
            }
            catch (Exception exception)
            {
                error = "Track layout could not be downloaded: " + exception.Message;
                return false;
            }
#else
            string exportDirectory = Path.Combine(Application.persistentDataPath, "TrackExports");
            string destination = Path.Combine(exportDirectory, draft.LocalId + ".json");
            try
            {
                Directory.CreateDirectory(exportDirectory);
                File.Copy(source, destination, true);
                exportedPath = destination;
                error = null;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                error = "Track layout could not be exported: " + exception.Message;
                return false;
            }
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal", EntryPoint = "ReReVoltDownloadTrackLayout")]
        private static extern void DownloadTrackLayout(string fileName, string json);
#endif

        private static object Encode(InGameTrackDraft draft)
        {
            if (!draft.Layout.IsLegacyCheckpoints || draft.Layout.Route.Any(piece =>
                piece.Entry.Level < 0 || piece.EntryWidth != 0 || piece.ExitWidth != 0 ||
                piece.Alignment != TrackWidthAlignment.Centerline) || draft.Layout.Route[0].Entry.Level != 0)
                return EncodeCurrent(draft);
            return new LegacyDraft
            {
                localId = draft.LocalId, name = draft.Name, themeId = draft.ThemeId, roadWidth = draft.RoadWidth,
                route = draft.Layout.Route.Select(piece => new LegacyPiece
                {
                    id = piece.Spec.Id, x = piece.Entry.X, z = piece.Entry.Z, level = piece.Entry.Level,
                    heading = piece.Entry.Heading, surface = (int)piece.Surface
                }).ToArray(),
                props = draft.Props.Select(prop => new LegacyProp
                {
                    id = prop.Spec.Id, routePiece = prop.RoutePiece, u = prop.U, v = prop.V, yaw = prop.Yaw
                }).ToArray()
            };
        }

        private static SavedDraft EncodeCurrent(InGameTrackDraft draft)
        {
            var result = new SavedDraft
            {
                schemaVersion = SchemaVersion,
                kitVersion = InGameTrackKit.Version,
                localId = draft.LocalId,
                name = draft.Name,
                themeId = draft.ThemeId,
                roadWidth = draft.RoadWidth,
                raceFormat = draft.Layout.RaceFormat,
                legacyCheckpoints = draft.Layout.IsLegacyCheckpoints,
                finishPieceId = draft.Layout.FinishPieceId,
                branches = draft.Layout.Branches.Select(branch => new SavedBranch
                {
                    id = branch.Id, splitPieceId = branch.SplitPieceId, mergePieceId = branch.MergePieceId
                }).ToArray(),
                route = new SavedPiece[draft.Layout.Route.Count],
                props = new SavedProp[draft.Props.Count]
            };
            for (int i = 0; i < result.route.Length; i++)
            {
                TrackPiecePlacement piece = draft.Layout.Route[i];
                result.route[i] = new SavedPiece
                {
                    id = piece.Spec.Id, x = piece.Entry.X, z = piece.Entry.Z,
                    level = piece.Entry.Level, heading = piece.Entry.Heading,
                    surface = (int)piece.Surface, pieceId = piece.PieceId, branchId = piece.BranchId,
                    offsetX = piece.Entry.OffsetX, offsetZ = piece.Entry.OffsetZ,
                    entryWidth = piece.EntryWidth, exitWidth = piece.ExitWidth,
                    alignment = piece.Alignment, checkpoint = piece.IsCheckpoint
                };
            }
            for (int i = 0; i < result.props.Length; i++)
            {
                InGameTrackProp prop = draft.Props[i];
                result.props[i] = new SavedProp
                {
                    id = prop.Spec.Id, pieceId = draft.Layout.Route[prop.RoutePiece].PieceId,
                    u = prop.U, v = prop.V, yaw = prop.Yaw
                };
            }
            return result;
        }

        private static bool IsValidLocalId(string id) =>
            id != null && id.Length == 32 && Guid.TryParseExact(id, "N", out _);
    }
}
