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
        public const float ExtraWideRoadWidth = 12f;
        public const float BoulevardWidth = 16f;
        public const float PlazaWidth = 40f;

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
        public int TimingSplitPieceId { get; private set; }
        public bool UseAutomaticPickups { get; private set; } = true;
        public void SetAutomaticPickups(bool enabled) => UseAutomaticPickups = enabled;
        internal bool UsesCourtyardPaving => ThemeId == "courtyard";
        internal float GroundHeight => Layout.GroundLevel * InGameTrackRuntimeBuilder.LevelHeight +
            (UsesCourtyardPaving ? InGameTrackRuntimeBuilder.RoadThickness * .5f : -.2f);

        public bool TrySetTimingSplit(int pieceId, out string error)
        {
            if (pieceId != 0 && (pieceId <= 1 || pieceId > Layout.Route.Count ||
                Layout.Route[pieceId - 1].BranchId != InGameTrackLayout.MainBranchId))
            {
                error = "Choose a piece on the shared main road for the timing split.";
                return false;
            }
            if (pieceId != 0 && TrackLoopGeometry.IsLoop(Layout.Route[pieceId - 1].Spec))
            {
                error = "Place the timing split on the loop's approach or runout.";
                return false;
            }
            TimingSplitPieceId = pieceId;
            error = null;
            return true;
        }

        public bool TryAddProp(string propId, int routePiece, float u, float v, float yaw, out string error,
            float conveyorSpeed = InGameTrackPropKit.DefaultConveyorSpeed,
            float sweeperRpm = InGameTrackPropKit.DefaultSweeperRpm)
        {
            if (!InGameTrackPropKit.TryGet(propId, out InGameTrackPropSpec spec))
            { error = "Choose an allowlisted prop."; return false; }
            if (props.Count >= 64 || spec.Collides && CountCollidableProps() >= 24)
            { error = "Prop limit reached."; return false; }
            if (spec.IsPickupSpawn && props.Count(prop => prop.Spec.IsPickupSpawn) >= InGameTrackPropKit.MaximumManualPickups)
            { error = $"This draft already has {InGameTrackPropKit.MaximumManualPickups} placed pickup spawns."; return false; }
            if (!ValidPropAnchor(spec, routePiece, u, v, yaw))
            { error = "Place the prop on a supported road surface."; return false; }
            if (spec.IsConveyor && !ValidConveyorSpeed(conveyorSpeed))
            { error = "Choose a conveyor speed between 0 and 8 m/s."; return false; }
            if (spec.IsSweeper && !ValidSweeperRpm(sweeperRpm))
            { error = "Choose a sweeper speed between 5 and 60 rpm."; return false; }
            props.Add(new InGameTrackProp(spec, routePiece, u, v, yaw, conveyorSpeed, sweeperRpm));
            error = null;
            return true;
        }

        public bool TryRemoveLastProp()
        {
            if (props.Count == 0) return false;
            props.RemoveAt(props.Count - 1);
            return true;
        }

        public bool TryRemoveBranchEnd(string branchId, out int removedId)
        {
            if (!Layout.TryRemoveBranchEnd(branchId, out removedId)) return false;
            int index = removedId - 1;
            if (TimingSplitPieceId == removedId) TimingSplitPieceId = 0;
            else if (TimingSplitPieceId > removedId) TimingSplitPieceId--;
            for (int i = props.Count - 1; i >= 0; i--)
            {
                InGameTrackProp prop = props[i];
                if (prop.RoutePiece == index) props.RemoveAt(i);
                else if (prop.RoutePiece > index)
                    props[i] = new InGameTrackProp(prop.Spec, prop.RoutePiece - 1, prop.U, prop.V, prop.Yaw,
                        prop.ConveyorSpeed, prop.SweeperRpm);
            }
            return true;
        }

        public bool TryMoveProp(int index, int routePiece, float u, float v, float yaw,
            out string error)
        {
            if (index < 0 || index >= props.Count)
            { error = "Select a placed prop first."; return false; }
            InGameTrackProp previous = props[index];
            if (!ValidPropAnchor(previous.Spec, routePiece, u, v, yaw))
            { error = "Place the prop on a supported surface."; return false; }
            props[index] = new InGameTrackProp(previous.Spec, routePiece, u, v, yaw, previous.ConveyorSpeed,
                previous.SweeperRpm);
            error = null;
            return true;
        }

        public bool TrySetConveyorSpeed(int index, float speed)
        {
            if (index < 0 || index >= props.Count || !props[index].Spec.IsConveyor || !ValidConveyorSpeed(speed))
                return false;
            InGameTrackProp belt = props[index];
            props[index] = new InGameTrackProp(belt.Spec, belt.RoutePiece, belt.U, belt.V, belt.Yaw, speed);
            return true;
        }

        private static bool ValidConveyorSpeed(float speed) => speed >= 0f && speed <= InGameTrackPropKit.MaximumConveyorSpeed;

        public bool TrySetSweeperRpm(int index, float rpm)
        {
            if (index < 0 || index >= props.Count || !props[index].Spec.IsSweeper || !ValidSweeperRpm(rpm))
                return false;
            InGameTrackProp sweeper = props[index];
            props[index] = new InGameTrackProp(sweeper.Spec, sweeper.RoutePiece, sweeper.U, sweeper.V,
                sweeper.Yaw, sweeper.ConveyorSpeed, rpm);
            return true;
        }

        private static bool ValidSweeperRpm(float rpm)
        {
            float speed = Math.Abs(rpm);
            return speed >= InGameTrackPropKit.MinimumSweeperRpm && speed <= InGameTrackPropKit.MaximumSweeperRpm;
        }

        public bool TryRemoveProp(int index)
        {
            if (index < 0 || index >= props.Count) return false;
            props.RemoveAt(index);
            return true;
        }

        private bool ValidPropAnchor(InGameTrackPropSpec spec, int routePiece, float u, float v, float yaw)
        {
            if (!IsFinite(u) || !IsFinite(v) || !IsFinite(yaw) || yaw < -360f || yaw > 360f) return false;
            if (routePiece == -1)
                return spec.IsRamp && Math.Abs(u) <= Layout.MaximumWorldCoordinate && Math.Abs(v) <= Layout.MaximumWorldCoordinate;
            return routePiece >= 0 && routePiece < Layout.Route.Count && u >= 0f && u <= 1f && v >= -1f && v <= 1f &&
                !TrackLoopGeometry.IsLoop(Layout.Route[routePiece].Spec) &&
                (!spec.IsPickupSpawn || !TrackGapJump.IsAir(Layout.Route[routePiece], u));
        }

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
            if (roadWidth != LegacyRoadWidth && roadWidth != WideRoadWidth && roadWidth != ExtraWideRoadWidth &&
                roadWidth != BoulevardWidth && roadWidth != 24f)
                throw new ArgumentOutOfRangeException(nameof(roadWidth));
            return roadWidth;
        }

        public void Rename(string name) => Name = CheckedName(name);

        public void SetTheme(string themeId)
        {
            if (!IsTheme(themeId)) throw new ArgumentException("Choose Workshop, Patio, Courtyard, or Market.", nameof(themeId));
            ThemeId = themeId;
        }

        internal static bool IsTheme(string id) => id is "workshop" or "patio" or "courtyard" or "market";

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
        private const int GraphSchemaVersion = 3;
        private const int TimingSchemaVersion = 4;
        private const int ScenerySchemaVersion = 5;
        private const int SweeperSchemaVersion = 6;
        private const int JunctionSchemaVersion = 7;
        private const int SchemaVersion = 8;
        public const int MaximumFileBytes = 262144;
        private readonly string directory;
        private readonly InGameTrackLimits limits;

        [Serializable]
        private class SavedDraft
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

        // Keep the v3 DTO intact so existing layouts keep their saved revisions.
        [Serializable]
        private class SavedDraftWithFeatures : SavedDraft
        {
            public int timingSplitPieceId;
        }

        [Serializable]
        private class SavedDraftWithScenery : SavedDraftWithFeatures
        {
            public TrackRoadWalls[] roadWalls;
            public float[] conveyorSpeeds;
        }

        [Serializable]
        private class SavedDraftWithSweepers : SavedDraftWithScenery
        {
            public float[] sweeperRpms;
        }

        [Serializable]
        private class SavedDraftWithJunctions : SavedDraftWithSweepers
        {
            public TrackJunctionShape[] junctionShapes;
        }

        [Serializable]
        private sealed class SavedDraftWithObjectSpawns : SavedDraftWithJunctions
        {
            public bool disableAutomaticPickups;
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
#if UNITY_WEBGL && !UNITY_EDITOR
                ReReVoltFlushTrackDrafts();
#endif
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

        public bool TryReadPortableJson(string json, out InGameTrackDraft draft, out string error)
        {
            draft = null;
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumFileBytes ||
                Encoding.UTF8.GetByteCount(json) > MaximumFileBytes)
            {
                error = "Track JSON must be between 1 byte and 256 KB.";
                return false;
            }
            return TryDecode(json.TrimStart('\uFEFF'), null, out draft, out error);
        }

        public bool TryImportFile(string path, out InGameTrackDraft draft, out string error)
        {
            draft = null;
            try
            {
                using var stream = File.OpenRead(path);
                if (stream.Length <= 0 || stream.Length > MaximumFileBytes)
                {
                    error = "Track JSON must be between 1 byte and 256 KB.";
                    return false;
                }
                using var reader = new BinaryReader(stream);
                int expectedLength = (int)stream.Length;
                byte[] bytes = reader.ReadBytes(expectedLength);
                if (bytes.Length != expectedLength || stream.ReadByte() != -1)
                {
                    error = "Track JSON changed while it was being read.";
                    return false;
                }
                string json = new UTF8Encoding(false, true).GetString(bytes);
                return TryImportPortableJson(json, out draft, out error);
            }
            catch (DecoderFallbackException)
            {
                error = "Track JSON must be UTF-8.";
                return false;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                error = "Track JSON could not be read. Check the file path.";
                return false;
            }
        }

        public bool TryImportPortableJson(string json, out InGameTrackDraft draft, out string error)
        {
            if (!TryReadPortableJson(json, out draft, out error)) return false;
            if (HasSavedFile(draft.LocalId))
            {
                if (TryLoad(draft.LocalId, out InGameTrackDraft existing, out _) &&
                    ContentRevision(existing) == ContentRevision(draft))
                {
                    draft = existing;
                    return true;
                }
                if (!TryCopy(draft, draft.Name, out draft, out error)) return false;
            }
            if (TrySave(draft, out error)) return true;
            draft = null;
            return false;
        }

        private bool HasSavedFile(string localId)
        {
            string path = Path.Combine(directory, localId + ".json");
            return File.Exists(path) || File.Exists(path + ".bak");
        }

        public bool TrySwapRoad(InGameTrackDraft original, int index, string kitId, float taperWidth,
            out InGameTrackDraft draft, out string error)
        {
            draft = null;
            if (index <= 0 || index >= original.Layout.Route.Count ||
                !InGameTrackKit.TryGet(kitId, out _) || InGameTrackKit.IsFork(kitId) ||
                InGameTrackKit.IsMerge(kitId) || kitId == InGameTrackKit.StartId || kitId == InGameTrackKit.CloseId)
            { error = "Choose a regular road piece to swap."; return false; }
            var data = (SavedDraft)EncodeCurrent(original);
            SavedPiece piece = data.route[index];
            if (InGameTrackKit.IsFork(piece.id) || piece.id is "merge-left" or "merge-right")
            { error = "Use Adjust Junction in the 3D view to reshape this connection."; return false; }
            if (InGameTrackKit.IsMerge(piece.id) || piece.id == InGameTrackKit.CloseId)
            { error = "Remove and rebuild this connection to change its route."; return false; }
            float width = piece.entryWidth == 0f ? original.RoadWidth : piece.entryWidth;
            piece.id = InGameTrackKit.FitTightTurn(kitId, width);
            piece.exitWidth = piece.entryWidth;
            if (kitId == InGameTrackKit.TaperId)
            {
                if (taperWidth == width)
                { error = "Choose a taper exit width different from the selected road's width."; return false; }
                piece.entryWidth = width;
                piece.exitWidth = taperWidth;
            }
            if (!TryDecode(JsonUtility.ToJson(data), original.LocalId, out draft, out error, reflow: true)) return false;
            if (!original.Layout.IsClosed || draft.Layout.IsClosed) return true;
            draft = null;
            error = "This replacement would disconnect the circuit from its starting socket.";
            return false;
        }

        public bool TryReshapeJunction(InGameTrackDraft original, int pieceId, TrackJunctionShape shape,
            out InGameTrackDraft draft, out string error)
        {
            draft = null;
            if (pieceId <= 1 || pieceId > original.Layout.Route.Count)
            { error = "Select a fork or a road merge."; return false; }
            TrackPiecePlacement piece = original.Layout.Route[pieceId - 1];
            bool fork = InGameTrackKit.IsFork(piece.Spec.Id);
            if ((!fork && piece.Spec.Id is not ("merge-left" or "merge-right")) ||
                (shape.IsCustom && !shape.IsValid(fork)))
            { error = "Select a fork or a road merge and choose settings within range."; return false; }

            var data = (SavedDraftWithJunctions)EncodeCurrent(original, forceJunctions: true);
            data.activeBranchId = original.Layout.ActiveBranchId;
            data.junctionShapes[pieceId - 1] = shape;
            if (fork && shape.IsCustom)
                data.route[pieceId - 1].entryWidth = data.route[pieceId - 1].exitWidth = shape.Width;
            return TryDecode(JsonUtility.ToJson(data), original.LocalId, out draft, out error, reflow: true);
        }

        private bool TryDecode(string json, string expectedId, out InGameTrackDraft draft, out string error, bool reflow = false)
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

                bool legacy = data.schemaVersion < GraphSchemaVersion;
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
                else
                {
                    if (data.schemaVersion >= JunctionSchemaVersion)
                    {
                        SavedDraftWithJunctions junctions = data.schemaVersion == SchemaVersion
                            ? JsonUtility.FromJson<SavedDraftWithObjectSpawns>(json)
                            : JsonUtility.FromJson<SavedDraftWithJunctions>(json);
                        if (junctions.junctionShapes?.Length != data.route.Length || junctions.junctionShapes[0].IsCustom)
                        { error = "Track draft is missing junction settings."; return false; }
                        data = junctions;
                    }
                    if (!TryRestoreGraph(data, layout, out error, reflow)) return false;
                }

                var result = new InGameTrackDraft(data.localId, name, data.themeId, layout, roadWidth);
                if (data is SavedDraftWithObjectSpawns spawns) result.SetAutomaticPickups(!spawns.disableAutomaticPickups);
                SavedDraftWithSweepers sweepers = data as SavedDraftWithJunctions ??
                    (data.schemaVersion == SweeperSchemaVersion ? JsonUtility.FromJson<SavedDraftWithSweepers>(json) : null);
                SavedDraftWithScenery scenery = sweepers ?? (data.schemaVersion == ScenerySchemaVersion
                    ? JsonUtility.FromJson<SavedDraftWithScenery>(json) : null);
                if (sweepers != null && sweepers.sweeperRpms?.Length != (data.props?.Length ?? 0))
                { error = "Track draft has incomplete sweeper settings."; return false; }
                if (scenery != null)
                {
                    if (scenery.roadWalls?.Length != layout.Route.Count ||
                        scenery.conveyorSpeeds?.Length != (data.props?.Length ?? 0))
                    { error = "Track draft has incomplete road wall or conveyor settings."; return false; }
                    for (int i = 0; i < scenery.roadWalls.Length; i++)
                        if (!layout.TrySetWalls(layout.Route[i].PieceId, scenery.roadWalls[i]))
                        { error = "Track draft has invalid road wall settings."; return false; }
                }
                if (data.props != null)
                {
                    if (data.props.Length > 64)
                    { error = "Track draft has too many props."; return false; }
                    for (int i = 0; i < data.props.Length; i++)
                    {
                        SavedProp prop = data.props[i];
                        if (prop == null || (data.schemaVersion < SchemaVersion && prop.id == InGameTrackPropKit.PickupSpawnId) ||
                            (scenery == null && prop.id == InGameTrackPropKit.ConveyorId) ||
                            (sweepers == null && prop.id == InGameTrackPropKit.SweeperId) ||
                            !result.TryAddProp(prop.id, legacy ? prop.routePiece : prop.pieceId - 1,
                                prop.u, prop.v, prop.yaw, out error,
                                scenery?.conveyorSpeeds[i] ?? InGameTrackPropKit.DefaultConveyorSpeed,
                                sweepers?.sweeperRpms[i] ?? InGameTrackPropKit.DefaultSweeperRpm))
                        { error = "Track draft contains an invalid prop."; return false; }
                    }
                }
                if (data.schemaVersion >= TimingSchemaVersion)
                {
                    var features = scenery ?? JsonUtility.FromJson<SavedDraftWithFeatures>(json);
                    if (!result.TrySetTimingSplit(features.timingSplitPieceId, out error)) return false;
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

        private static bool TryRestoreGraph(SavedDraft data, InGameTrackLayout layout, out string error, bool reflow)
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
                TrackJunctionShape shape = data is SavedDraftWithJunctions tuned ? tuned.junctionShapes[index] : default;
                if (shape.IsCustom && !InGameTrackKit.IsFork(saved.id) && !InGameTrackKit.IsMerge(saved.id))
                { error = $"Track draft piece {index + 1} cannot have junction settings."; return false; }
                bool placed;
                if (InGameTrackKit.IsFork(saved.id))
                    placed = layout.TryFork(branch.splitPieceId, saved.id == "fork-left", saved.entryWidth,
                        surface, shape, saved.branchId, out error);
                else if (!layout.TrySelectBranch(saved.branchId))
                { error = $"Track draft piece {index + 1} has no fork."; return false; }
                else if (InGameTrackKit.IsMerge(saved.id))
                    placed = layout.TryMerge(branch.mergePieceId, saved.id == "merge-drop" ? TrackMergeStyle.Drop :
                        saved.id == "merge-jump" ? TrackMergeStyle.Jump : TrackMergeStyle.Road, shape, out error) &&
                             layout.TrySetSurface(index, surface);
                else
                    placed = layout.TryAppendSavedPiece(saved.id, surface, saved.entryWidth, saved.exitWidth,
                        saved.alignment, out error);

                if (!placed)
                { error = $"Track draft piece {index + 1} is invalid or disconnected. {error}"; return false; }
                TrackPiecePlacement piece = layout.Route[index];
                if (piece.BranchId != saved.branchId || (!reflow &&
                    (piece.Spec.Id != saved.id || !SameEntry(saved, piece.Entry, false) ||
                     piece.EntryWidth != saved.entryWidth || piece.ExitWidth != saved.exitWidth || piece.Alignment != saved.alignment)))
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
            if (!TryCopy(source, name, out copy, out error)) return false;
            if (TrySave(copy, out error)) return true;
            copy = null;
            return false;
        }

        private bool TryCopy(InGameTrackDraft source, string name, out InGameTrackDraft copy, out string error)
        {
            string id;
            do { id = Guid.NewGuid().ToString("N"); } while (HasSavedFile(id));
            copy = new InGameTrackDraft(id, name,
                source.ThemeId, source.Layout, source.RoadWidth);
            copy.SetAutomaticPickups(source.UseAutomaticPickups);
            foreach (InGameTrackProp prop in source.Props)
                if (!copy.TryAddProp(prop.Spec.Id, prop.RoutePiece, prop.U, prop.V,
                        prop.Yaw, out error, prop.ConveyorSpeed, prop.SweeperRpm))
                { copy = null; return false; }
            if (copy.TrySetTimingSplit(source.TimingSplitPieceId, out error)) return true;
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
#if UNITY_WEBGL && !UNITY_EDITOR
                ReReVoltFlushTrackDrafts();
#endif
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
            string version = data is SavedDraftWithObjectSpawns ? "layout-v8-" :
                data is SavedDraftWithJunctions ? "layout-v7-" :
                draft.Layout.Route.Any(piece => piece.Spec.BankDegrees != 0f) ? "layout-bank2-" :
                data is SavedDraftWithSweepers ? "layout-v6-" : data is LegacyDraft ? "layout-v2-" :
                    data is SavedDraftWithFeatures ? "layout-v4-" : "layout-v3-";
            return version + BitConverter.ToString(hash).Replace("-", string.Empty)
                .Substring(0, 48).ToLowerInvariant();
        }

        public static string EncodePortableJson(InGameTrackDraft draft) =>
            JsonUtility.ToJson(Encode(draft ?? throw new ArgumentNullException(nameof(draft))), false);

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

        [DllImport("__Internal")]
        private static extern void ReReVoltFlushTrackDrafts();
#endif

        private static object Encode(InGameTrackDraft draft)
        {
            if (UsesObjectSpawns(draft) || UsesScenerySettings(draft) || UsesTimingFeatures(draft) || !draft.Layout.IsLegacyCheckpoints || draft.Layout.Route.Any(piece =>
                piece.Entry.Level < 0 || piece.EntryWidth != 0 || piece.ExitWidth != 0 ||
                piece.Alignment != TrackWidthAlignment.Centerline || piece.Spec.BankDegrees != 0f) ||
                draft.Layout.Route[0].Entry.Level != 0 || draft.Props.Any(prop => prop.IsGroundMounted))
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

        private static bool UsesObjectSpawns(InGameTrackDraft draft) =>
            !draft.UseAutomaticPickups || draft.Props.Any(prop => prop.Spec.IsPickupSpawn);

        private static bool UsesScenerySettings(InGameTrackDraft draft) =>
            draft.RoadWidth >= InGameTrackDraft.ExtraWideRoadWidth ||
            draft.Layout.Route.Any(piece => piece.Walls != TrackRoadWalls.None || piece.Spec.Id.EndsWith("-12m", StringComparison.Ordinal)) ||
            draft.Props.Any(prop => prop.Spec.IsConveyor || prop.Spec.IsSweeper);

        private static bool UsesTimingFeatures(InGameTrackDraft draft) =>
            draft.TimingSplitPieceId != 0 || draft.Props.Any(prop => prop.Spec.SignDirection != TrackSignDirection.None);

        private static SavedDraft EncodeCurrent(InGameTrackDraft draft, bool forceJunctions = false)
        {
            SavedDraft result;
            bool hasSpawns = UsesObjectSpawns(draft);
            bool hasJunctions = hasSpawns || forceJunctions || draft.Layout.Route.Any(piece => piece.Junction.IsCustom);
            if (hasJunctions || UsesScenerySettings(draft))
            {
                SavedDraftWithScenery scenery;
                if (hasJunctions)
                {
                    SavedDraftWithJunctions junctions = hasSpawns
                        ? new SavedDraftWithObjectSpawns { schemaVersion = SchemaVersion, disableAutomaticPickups = !draft.UseAutomaticPickups }
                        : new SavedDraftWithJunctions { schemaVersion = JunctionSchemaVersion };
                    junctions.junctionShapes = draft.Layout.Route.Select(piece => piece.Junction).ToArray();
                    scenery = junctions;
                }
                else if (draft.Props.Any(prop => prop.Spec.IsSweeper))
                    scenery = new SavedDraftWithSweepers { schemaVersion = SweeperSchemaVersion };
                else
                    scenery = new SavedDraftWithScenery { schemaVersion = ScenerySchemaVersion };
                if (scenery is SavedDraftWithSweepers sweepers)
                    sweepers.sweeperRpms = draft.Props.Select(prop => prop.Spec.IsSweeper ? prop.SweeperRpm : 0f).ToArray();
                scenery.timingSplitPieceId = draft.TimingSplitPieceId;
                scenery.roadWalls = draft.Layout.Route.Select(piece => piece.Walls).ToArray();
                scenery.conveyorSpeeds = draft.Props.Select(prop => prop.Spec.IsConveyor ? prop.ConveyorSpeed : 0f).ToArray();
                result = scenery;
            }
            else if (UsesTimingFeatures(draft))
                result = new SavedDraftWithFeatures { schemaVersion = TimingSchemaVersion, timingSplitPieceId = draft.TimingSplitPieceId };
            else
                result = new SavedDraft { schemaVersion = GraphSchemaVersion };
            result.kitVersion = InGameTrackKit.Version;
            result.localId = draft.LocalId;
            result.name = draft.Name;
            result.themeId = draft.ThemeId;
            result.roadWidth = draft.RoadWidth;
            result.raceFormat = draft.Layout.RaceFormat;
            result.legacyCheckpoints = draft.Layout.IsLegacyCheckpoints;
            result.finishPieceId = draft.Layout.FinishPieceId;
            result.branches = draft.Layout.Branches.Select(branch => new SavedBranch
            {
                id = branch.Id, splitPieceId = branch.SplitPieceId, mergePieceId = branch.MergePieceId
            }).ToArray();
            result.route = new SavedPiece[draft.Layout.Route.Count];
            result.props = new SavedProp[draft.Props.Count];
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
                    id = prop.Spec.Id, pieceId = prop.IsGroundMounted ? 0 : draft.Layout.Route[prop.RoutePiece].PieceId,
                    u = prop.U, v = prop.V, yaw = prop.Yaw
                };
            }
            return result;
        }

        private static bool IsValidLocalId(string id) =>
            id != null && id.Length == 32 && Guid.TryParseExact(id, "N", out _);
    }
}
