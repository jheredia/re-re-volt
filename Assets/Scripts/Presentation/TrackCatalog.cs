using System;
using System.Collections.Generic;
using Core;
using UnityEngine;

namespace Presentation
{
    /// <summary>The complete runtime product owned by one authored track builder.</summary>
    public interface ITrackRuntime : IDisposable
    {
        GameObject Root { get; }
        Transform[] Grid { get; }
        RaceCheckpoint[] Checkpoints { get; }
        LayerMask DrivableMask { get; }
        IReadOnlyList<Vector3> PickupPositions { get; }
    }

    public delegate ITrackRuntime TrackRuntimeBuilder(RaceManager race, Transform parent,
        VisualStyleController visualStyle);

    /// <summary>Stable metadata and construction seam for one authored race course.</summary>
    public sealed class TrackDefinition
    {
        public TrackDefinition(string id, string displayName, string flowDescription, string previewMetadata,
            int lapCount, int orderedCheckpointCount, TrackRuntimeBuilder builder, string scenePath = null,
            string contentRevision = "code-v1", TrackRaceFormat raceFormat = TrackRaceFormat.Circuit)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A track needs a stable ID.", nameof(id));
            if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("A track needs a name.", nameof(displayName));
            if (lapCount < 1) throw new ArgumentOutOfRangeException(nameof(lapCount));
            if (!RaceManager.IsValidRaceFormat(raceFormat, lapCount))
                throw new ArgumentException("The race format is invalid for the supplied lap count.", nameof(raceFormat));
            if (orderedCheckpointCount < 1) throw new ArgumentOutOfRangeException(nameof(orderedCheckpointCount));
            Id = id.Trim();
            DisplayName = displayName.Trim();
            FlowDescription = string.IsNullOrWhiteSpace(flowDescription) ? "FLOW PREVIEW PENDING" : flowDescription.Trim();
            PreviewMetadata = string.IsNullOrWhiteSpace(previewMetadata) ? "NO PREVIEW" : previewMetadata.Trim();
            LapCount = lapCount;
            RaceFormat = raceFormat;
            OrderedCheckpointCount = orderedCheckpointCount;
            Builder = builder;
            ScenePath = scenePath;
            ContentRevision = contentRevision;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public string FlowDescription { get; }
        public string PreviewMetadata { get; }
        public int LapCount { get; }
        public TrackRaceFormat RaceFormat { get; }
        public string RaceFormatLabel => RaceFormat == TrackRaceFormat.PointToPoint ? "POINT-TO-POINT" : $"{LapCount} LAPS";
        public int OrderedCheckpointCount { get; }
        public bool IsAvailable => Builder != null || !string.IsNullOrWhiteSpace(ScenePath);
        public bool IsSceneAuthored => !string.IsNullOrWhiteSpace(ScenePath);
        public string ScenePath { get; }
        public string ContentRevision { get; }
        public string BaseTrackId { get; private set; }
        public bool IsReversed => BaseTrackId != null;
        internal TrackRuntimeBuilder Builder { get; }

        internal TrackDefinition CreateReverse(TrackRuntimeBuilder builder = null) =>
            new TrackDefinition(TrackCatalog.ReverseId(Id), DisplayName + " / REVERSE",
                "Race the circuit in the opposite direction.", PreviewMetadata, LapCount,
                OrderedCheckpointCount, builder, ScenePath, ContentRevision, RaceFormat) { BaseTrackId = Id };
    }

    /// <summary>
    /// Generated definitions remain available to the editor and test harnesses.
    /// The beta lineup uses the three finished scene slots and eligible custom scenes.
    /// </summary>
    public static class TrackCatalog
    {
        public const string WorkshopCircuitId = "rc-club-workshop";
        public const string PatioSweepId = "sunset-patio-sweep";
        public const string MarketAislesId = "market-aisle-dash";
        public const string BridgeExhibitionId = "club-bridge-exhibition";
        public const string GlasshouseRooftopId = "glasshouse-rooftop";

        private static readonly TrackDefinition[] entries =
        {
            new(WorkshopCircuitId, "RC CLUB WORKSHOP",
                "BALANCED FOUR-CORNER CLUB CIRCUIT",
                "CUTTING-MAT ROAD / WORKSHOP SCALE / 8 CHECKPOINTS",
                3, PrototypeCircuitBuilder.OrderedCheckpointCount,
                (race, parent, visualStyle) => PrototypeCircuitBuilder.Build(race, parent, visualStyle)),
            new(PatioSweepId, "SUNSET PATIO SWEEP",
                "FAST, WIDE SWEEPS AROUND A CLUB PATIO",
                "TERRACOTTA PATIO / LONG ARCS / 11 CHECKPOINTS",
                3, 11, Stage9CAuthoredTrackBuilder.BuildPatioSweep),
            new(MarketAislesId, "MARKET AISLE DASH",
                "TECHNICAL STOP-AND-TURN STORAGE AISLES",
                "CARDBOARD LANES / SWITCHBACKS / 11 CHECKPOINTS",
                3, 11, Stage9CAuthoredTrackBuilder.BuildMarketAisles),
            new(BridgeExhibitionId, "CLUB BRIDGE EXHIBITION",
                "FLOWING S-BENDS WITH A LOW SHOW BRIDGE",
                "METAL DECK / GENTLE ELEVATION / 12 CHECKPOINTS",
                3, 12, Stage9CAuthoredTrackBuilder.BuildBridgeExhibition)
        };

        private static readonly string[] betaSceneIds = { GlasshouseRooftopId, MarketAislesId, PatioSweepId };
        private static TrackDefinition[] registeredEntries = BuildRegisteredEntries();
        private static TrackDefinition[] selectableEntries = BuildRaceLineup(registeredEntries);

        // Generated builders remain a useful synchronous subset for existing callers.
        public static IReadOnlyList<TrackDefinition> Entries => entries;
        public static IReadOnlyList<TrackDefinition> SelectableEntries => selectableEntries;
        public static IReadOnlyList<TrackDefinition> LocalEntries => selectableEntries;
        public static TrackDefinition Default => entries[0];
        public static TrackDefinition SelectableDefault => selectableEntries[0];
        internal static string ReverseId(string id) => id + "-reverse";

        public static IReadOnlyList<TrackDefinition> BuildLocalCatalog()
        {
            var result = new List<TrackDefinition>(selectableEntries);
            var registeredIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (TrackDefinition entry in registeredEntries) registeredIds.Add(entry.Id);
            foreach (TrackDefinition draft in BuildDraftCatalog(includeReverse: true))
                if (!registeredIds.Contains(draft.Id)) result.Add(draft);
            return result;
        }

        public static IReadOnlyList<TrackDefinition> BuildDraftCatalog() => BuildDraftCatalog(includeReverse: false);

        private static IReadOnlyList<TrackDefinition> BuildDraftCatalog(bool includeReverse)
        {
            var result = new List<TrackDefinition>();
            var store = new InGameTrackDraftStore();
            foreach (string localId in store.ListLocalIds())
            {
                if (!store.TryLoad(localId, out InGameTrackDraft draft, out _)) continue;
                if (InGameTrackRouteValidator.Validate(draft).Count != 0) continue;
                TrackDefinition definition = CreateDraftDefinition(draft, LocalDraftTrackId(localId));
                result.Add(definition);
                if (includeReverse && definition.RaceFormat == TrackRaceFormat.Circuit)
                    result.Add(definition.CreateReverse((race, parent, style) =>
                        InGameTrackRuntimeBuilder.Build(draft, race, parent, style, reversed: true)));
            }
            return result;
        }

        public static TrackDefinition CreateDraftDefinition(InGameTrackDraft draft, string id)
        {
            InGameTrackLayout layout = draft.Layout;
            return new TrackDefinition(id, draft.Name.ToUpperInvariant(),
                    layout.RaceFormat == TrackRaceFormat.PointToPoint ? "PLAYER-BUILT POINT-TO-POINT" : "PLAYER-BUILT CLUB LOOP",
                    "SAVED LAYOUT / " + layout.CheckpointCount + " CHECKPOINTS",
                    layout.LapCount, layout.CheckpointCount,
                    (race, parent, style) => InGameTrackRuntimeBuilder.Build(draft, race, parent, style),
                    contentRevision: InGameTrackDraftStore.ContentRevision(draft), raceFormat: layout.RaceFormat);
        }

        public static string LocalDraftTrackId(string localId) => "local-" + localId;

        /// <summary>Refresh after an Editor authoring command changes the manifest without a domain reload.</summary>
#if UNITY_EDITOR
        public static void ReloadSceneManifest(string json)
        {
            registeredEntries = BuildRegisteredEntries(json);
            selectableEntries = BuildRaceLineup(registeredEntries);
        }
#endif

        private static TrackDefinition[] BuildRaceLineup(TrackDefinition[] registered)
        {
            var lineup = new List<TrackDefinition>();
            foreach (string id in betaSceneIds)
            {
                TrackDefinition scene = Array.Find(registered, track => track.Id == id && track.IsSceneAuthored);
                if (scene == null) return registered;
                lineup.Add(scene);
            }
            foreach (TrackDefinition track in registered)
                if (track.IsSceneAuthored && !track.IsReversed && !SceneTrackManifest.IsBuiltInTrackId(track.Id) &&
                    track.Id != GlasshouseRooftopId)
                    lineup.Add(track);
            // Keep the regular season lineup together. Reverse races use the same track picker.
            foreach (TrackDefinition track in registered)
                if (track.IsReversed && lineup.Exists(forward => forward.Id == track.BaseTrackId))
                    lineup.Add(track);
            return lineup.ToArray();
        }

        private static TrackDefinition[] BuildRegisteredEntries(string manifestJson = null)
        {
            var result = new List<TrackDefinition>(entries.Length);
            result.AddRange(entries);
            if (manifestJson == null)
            {
                TextAsset asset = Resources.Load<TextAsset>(SceneTrackManifest.ResourceName);
                if (asset == null)
                {
                    Debug.LogError("[TrackCatalog] Missing scene track manifest: " + SceneTrackManifest.AssetPath);
                    return result.ToArray();
                }
                manifestJson = asset.text;
            }
            try
            {
                SceneTrackManifest manifest = SceneTrackManifest.Parse(manifestJson);
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (TrackDefinition builtIn in result) ids.Add(builtIn.Id);
                foreach (SceneTrackRecord track in manifest.Tracks)
                {
                    var definition = new TrackDefinition(track.Id, track.DisplayName, track.Description,
                        track.PreviewMetadata, track.LapCount, track.OrderedCheckpointCount,
                        null, track.ScenePath, track.ContentRevision, track.RaceFormat);
                    if (track.OverridesBuiltIn)
                    {
                        int index = -1;
                        for (int i = 0; i < entries.Length; i++)
                            if (string.Equals(entries[i].Id, track.Id, StringComparison.Ordinal))
                            { index = i; break; }
                        if (index < 0) throw new FormatException($"Unknown built-in override '{track.Id}'.");
                        result[index] = definition;
                    }
                    else
                    {
                        if (!ids.Add(track.Id))
                            throw new FormatException($"Scene track ID '{track.Id}' conflicts with an existing track.");
                        result.Add(definition);
                    }
                    if (track.SupportsReverse) result.Add(definition.CreateReverse());
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("[TrackCatalog] Invalid scene track manifest: " + exception.Message);
                return (TrackDefinition[])entries.Clone();
            }
            return result.ToArray();
        }

        public static bool TryGet(string id, out TrackDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(id)) return false;
            for (int i = 0; i < registeredEntries.Length; i++)
            {
                if (!string.Equals(registeredEntries[i].Id, id, StringComparison.Ordinal)) continue;
                definition = registeredEntries[i];
                return true;
            }
            return false;
        }

        public static bool IsAvailable(string id) => TryGet(id, out TrackDefinition definition) && definition.IsAvailable;

        public static bool TryGetLocal(string id, out TrackDefinition definition)
        {
            if (TryGet(id, out definition)) return true;
            // Saved in-game layouts are discovered at runtime and are not part of
            // the static scene catalog. Preferences must recognize the same local
            // entries that TrackSession can select after the editor saves a draft.
            if (!string.IsNullOrEmpty(id) && id.StartsWith("local-", StringComparison.Ordinal))
                foreach (TrackDefinition local in BuildLocalCatalog())
                    if (string.Equals(local.Id, id, StringComparison.Ordinal))
                    {
                        definition = local;
                        return true;
                    }
            definition = null;
            return false;
        }

        public static bool IsLocalAvailable(string id) => TryGetLocal(id, out TrackDefinition definition) && definition.IsAvailable;
    }

    /// <summary>Explicit local-session track choice; suitable for later serialization by Stage 10 authority.</summary>
    public sealed class TrackSession
    {
        private readonly TrackDefinition[] entries;
        private readonly Dictionary<string, TrackDefinition> entriesById;
        private int selectedIndex;

        public TrackSession(IReadOnlyList<TrackDefinition> catalog, string preferredTrackId = null)
        {
            if (catalog == null || catalog.Count == 0) throw new ArgumentException("A track catalog cannot be empty.", nameof(catalog));
            entries = new TrackDefinition[catalog.Count];
            entriesById = new Dictionary<string, TrackDefinition>(catalog.Count, StringComparer.Ordinal);
            int firstAvailable = -1;
            for (int i = 0; i < catalog.Count; i++)
            {
                TrackDefinition definition = catalog[i] ?? throw new ArgumentException("Track entries cannot be null.", nameof(catalog));
                if (!entriesById.TryAdd(definition.Id, definition))
                    throw new ArgumentException($"Duplicate track ID '{definition.Id}'.", nameof(catalog));
                entries[i] = definition;
                if (firstAvailable < 0 && definition.IsAvailable) firstAvailable = i;
            }
            if (firstAvailable < 0) throw new ArgumentException("A track catalog needs at least one available entry.", nameof(catalog));

            selectedIndex = firstAvailable;
            if (!string.IsNullOrWhiteSpace(preferredTrackId))
                for (int i = 0; i < entries.Length; i++)
                    if (entries[i].IsAvailable && string.Equals(entries[i].Id, preferredTrackId, StringComparison.Ordinal))
                        selectedIndex = i;
        }

        public IReadOnlyList<TrackDefinition> Entries => entries;
        public TrackDefinition SelectedTrack => entries[selectedIndex];
        public string SelectedTrackId => SelectedTrack.Id;
        public bool CanStart => SelectedTrack.IsAvailable;

        public bool TryGetDefinition(string id, out TrackDefinition definition) =>
            entriesById.TryGetValue(id ?? string.Empty, out definition);

        public bool TrySelect(string id)
        {
            if (!entriesById.TryGetValue(id ?? string.Empty, out TrackDefinition definition)) return false;
            for (int i = 0; i < entries.Length; i++)
            {
                if (!ReferenceEquals(entries[i], definition)) continue;
                selectedIndex = i;
                return true;
            }
            return false;
        }

        public bool TryCycle(int direction)
        {
            if (direction == 0) return false;
            selectedIndex = (selectedIndex + (direction < 0 ? -1 : 1) + entries.Length) % entries.Length;
            return true;
        }

        public ITrackRuntime BuildSelected(RaceManager race, Transform parent = null,
            VisualStyleController visualStyle = null)
        {
            if (!CanStart) throw new InvalidOperationException($"Track '{SelectedTrackId}' is not available.");
            if (SelectedTrack.IsSceneAuthored)
                throw new InvalidOperationException($"Track '{SelectedTrackId}' requires an additive scene load.");
            ITrackRuntime runtime = SelectedTrack.Builder(race, parent, visualStyle);
            if (runtime == null) throw new InvalidOperationException($"Track '{SelectedTrackId}' returned no runtime.");
            return runtime;
        }
    }
}
