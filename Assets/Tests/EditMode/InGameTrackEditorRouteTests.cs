using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Presentation;
using UnityEngine;

namespace Tests.EditMode
{
    public sealed class InGameTrackEditorRouteTests
    {
        private sealed class MemoryPreferences : ILocalPreferenceStore
        {
            private readonly Dictionary<string, string> values = new();
            public bool TryRead(string key, out string value) => values.TryGetValue(key, out value);
            public void Write(string key, string value) => values[key] = value;
        }

        [Test]
        public void LevelFilterDistinguishesFlatRoadAndBothEndsOfARamp()
        {
            var layout = new InGameTrackLayout(new InGameTrackLimits(maximumLevel: 5));
            Assert.That(layout.MaximumLevel, Is.EqualTo(5));
            Assert.That(layout.TryAppend("ramp-up", TrackRoadSurface.Standard,
                out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-short", TrackRoadSurface.Standard,
                out error), Is.True, error);

            TrackPiecePlacement ground = layout.Route[0];
            TrackPiecePlacement ramp = layout.Route[1];
            TrackPiecePlacement raised = layout.Route[2];
            Assert.That(ground.TouchesLevel(0), Is.True);
            Assert.That(ground.TouchesLevel(1), Is.False);
            Assert.That(ramp.TouchesLevel(0) && ramp.TouchesLevel(1), Is.True);
            Assert.That(ramp.SampleOnLevel(.2f, 0), Is.True);
            Assert.That(ramp.SampleOnLevel(.8f, 0), Is.False);
            Assert.That(ramp.SampleOnLevel(.8f, 1), Is.True);
            Assert.That(raised.SampleOnLevel(.5f, 1), Is.True);
            Assert.That(raised.SampleOnLevel(.5f, 0), Is.False);
        }

        [Test]
        public void PreviewAndAutoCloseResolveStartWithoutChangingDraftUntilPlaced()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(roadWidth: InGameTrackDraft.LegacyRoadWidth);
            InGameTrackLayout layout = draft.Layout;
            string[] road =
            {
                "straight-short", "corner-left-wide", "straight-long", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "corner-left-wide"
            };
            foreach (string id in road)
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, out string error),
                    Is.True, id + ": " + error);

            int originalCount = layout.Route.Count;
            Assert.That(layout.IsClosed, Is.False);
            Assert.That(layout.TryPreview(InGameTrackKit.CloseId, TrackRoadSurface.Standard,
                out TrackPiecePlacement preview, out string previewError),
                Is.True, previewError);
            Assert.That(preview.Entry, Is.EqualTo(layout.OpenEnd));
            Assert.That(preview.Exit, Is.EqualTo(layout.Route[0].Entry));
            Assert.That(layout.Route.Count, Is.EqualTo(originalCount), "A preview must not place road.");
            Assert.That(layout.TryAppend(InGameTrackKit.CloseId, TrackRoadSurface.Standard,
                out string placeError), Is.True, placeError);
            Assert.That(layout.IsClosed, Is.True);
            Assert.That(layout.ValidateTopology(), Is.Empty);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty,
                "A joined route must also pass the playable-road clearance gate.");
        }

        [Test]
        public void ClosedDraftBakesDeterministicObstacleClearGuidanceWithoutChangingCheckpoints()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(roadWidth: InGameTrackDraft.LegacyRoadWidth);
            string[] road =
            {
                "straight-short", "corner-left-wide", "straight-long", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "corner-left-wide"
            };
            foreach (string id in road)
                Assert.That(draft.Layout.TryAppend(id, TrackRoadSurface.Standard, out string error),
                    Is.True, id + ": " + error);
            Assert.That(draft.Layout.TryAppend(InGameTrackKit.CloseId, TrackRoadSurface.Standard,
                out string closeError), Is.True, closeError);
            Assert.That(draft.TryAddProp("cardboard-crate", 3, .5f, 0f, 0f,
                out string propError), Is.True, propError);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);

            Assert.That(InGameTrackRouteValidator.TryBakePassableLine(draft, out Vector3[][] first),
                Is.True);
            Assert.That(InGameTrackRouteValidator.TryBakePassableLine(draft, out Vector3[][] second),
                Is.True);
            Assert.That(first.Length, Is.EqualTo(draft.Layout.Route.Count));
            for (int piece = 0; piece < first.Length; piece++)
            {
                Assert.That(first[piece].Length, Is.EqualTo(11));
                for (int sample = 0; sample < first[piece].Length; sample++)
                    Assert.That(Vector3.Distance(first[piece][sample], second[piece][sample]),
                        Is.LessThan(.0001f), $"Piece {piece}, sample {sample}");
            }
            TrackPiecePlacement blockedPiece = draft.Layout.Route[3];
            Vector3 obstacleCenter = new(
                (blockedPiece.Entry.X + blockedPiece.Exit.X) * InGameTrackRuntimeBuilder.CellSize * .5f,
                .11f + blockedPiece.Entry.Level * InGameTrackRuntimeBuilder.LevelHeight,
                (blockedPiece.Entry.Z + blockedPiece.Exit.Z) * InGameTrackRuntimeBuilder.CellSize * .5f);
            Assert.That(Vector3.Distance(first[3][5], obstacleCenter), Is.GreaterThan(1.9f),
                "The guide must leave the blocked center lane.");
            Assert.That(draft.Layout.Route.Count, Is.EqualTo(first.Length),
                "Baking guidance must not alter the authoritative checkpoint order.");

            Assert.That(InGameTrackRouteValidator.GetPropIssue(draft, 0), Is.Null);
            Assert.That(draft.TryAddProp("cardboard-crate", 3, .5f, -.6f, 0f,
                out propError), Is.True, propError);
            Assert.That(draft.TryAddProp("cardboard-crate", 3, .5f, .6f, 0f,
                out propError), Is.True, propError);
            Assert.That(InGameTrackRouteValidator.TryBakePassableLine(draft, out _,
                out int secondBlockedPiece), Is.False);
            Assert.That(secondBlockedPiece, Is.EqualTo(3));
            Assert.That(InGameTrackRouteValidator.Validate(draft)[0],
                Does.Contain("Road piece 4"));
            Assert.That(draft.TryAddProp("cardboard-crate", 3, .5f, 1f, 0f,
                out propError), Is.True, propError);
            Assert.That(InGameTrackRouteValidator.GetPropIssue(draft, 3),
                Does.Contain("Extends beyond"));
            Assert.That(InGameTrackRouteValidator.Validate(draft)[0],
                Does.Contain("Prop 4"));
        }

        [Test]
        public void SelectedPropCanMoveOrBeRemovedWithoutChangingOtherProps()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create();
            Assert.That(draft.Layout.TryAppend("straight-short", TrackRoadSurface.Standard,
                out string roadError), Is.True, roadError);
            Assert.That(draft.TryAddProp("cardboard-crate", 1, .3f, -.4f, 30f,
                out string error), Is.True, error);
            Assert.That(draft.TryAddProp("club-flag", 1, .7f, .6f, 0f,
                out error), Is.True, error);
            string before = InGameTrackDraftStore.ContentRevision(draft);
            Assert.That(draft.TryMoveProp(0, 1, .6f, -.2f, 30f, out error), Is.True, error);
            Assert.That(InGameTrackDraftStore.ContentRevision(draft), Is.Not.EqualTo(before));
            Assert.That(draft.Props[0].U, Is.EqualTo(.6f));
            Assert.That(draft.Props[0].V, Is.EqualTo(-.2f));
            Assert.That(draft.Props[0].Yaw, Is.EqualTo(30f));
            Assert.That(draft.Props[1].Spec.Id, Is.EqualTo("club-flag"));
            Assert.That(draft.Props[1].U, Is.EqualTo(.7f));

            string folder = Path.Combine(Path.GetTempPath(),
                "rc-track-prop-edit-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                Assert.That(store.TrySave(draft, out error), Is.True, error);
                Assert.That(store.TryLoad(draft.LocalId, out InGameTrackDraft loaded,
                    out error), Is.True, error);
                Assert.That(loaded.Props[0].U, Is.EqualTo(.6f));
                Assert.That(loaded.Props[0].V, Is.EqualTo(-.2f));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }

            Assert.That(draft.TryMoveProp(0, 99, .5f, 0f, 0f, out error), Is.False);
            Assert.That(draft.TryMoveProp(0, 1, float.NaN, 0f, 0f, out error), Is.False);
            Assert.That(draft.Props[0].U, Is.EqualTo(.6f), "Invalid moves must be atomic.");
            Assert.That(draft.TryRemoveProp(9), Is.False);
            Assert.That(draft.TryRemoveProp(0), Is.True);
            Assert.That(draft.Props.Count, Is.EqualTo(1));
            Assert.That(draft.Props[0].Spec.Id, Is.EqualTo("club-flag"));
        }

        [Test]
        public void SavedDraftCanBeCopiedAndDeletedWithoutAffectingTheCopy()
        {
            string folder = Path.Combine(Path.GetTempPath(),
                "rc-track-library-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                InGameTrackDraft original = InGameTrackDraft.Create("Practice Loop",
                    roadWidth: InGameTrackDraft.LegacyRoadWidth);
                original.SetTheme("patio");
                Assert.That(original.Layout.TryAppend("straight-short", TrackRoadSurface.Slick,
                    out string error), Is.True, error);
                Assert.That(original.TryAddProp("club-flag", 1, .5f, .7f, 15f,
                    out error), Is.True, error);
                Assert.That(store.TrySave(original, out error), Is.True, error);

                Assert.That(store.TryDuplicate(original.LocalId, out InGameTrackDraft copy,
                    out error), Is.True, error);
                Assert.That(copy.LocalId, Is.Not.EqualTo(original.LocalId));
                Assert.That(copy.Name, Is.EqualTo("Practice Loop Copy"));
                Assert.That(copy.ThemeId, Is.EqualTo("patio"));
                Assert.That(copy.RoadWidth, Is.EqualTo(InGameTrackDraft.LegacyRoadWidth));
                Assert.That(copy.Layout.Route[1].Surface, Is.EqualTo(TrackRoadSurface.Slick));
                Assert.That(copy.Props[0].Spec.Id, Is.EqualTo("club-flag"));
                Assert.That(copy.Props[0].Yaw, Is.EqualTo(15f));

                Assert.That(store.TryDelete(original.LocalId, out error), Is.True, error);
                Assert.That(store.TryLoad(original.LocalId, out _, out error), Is.False);
                Assert.That(store.TryLoad(copy.LocalId, out InGameTrackDraft reloaded,
                    out error), Is.True, error);
                Assert.That(reloaded.Name, Is.EqualTo(copy.Name));
                Assert.That(store.ListLocalIds(), Is.EqualTo(new[] { copy.LocalId }));
                Assert.That(store.TryDelete("../escape", out error), Is.False);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ExistingKitOneDraftLoadsWithoutChangingItsPieces()
        {
            string folder = Path.Combine(Path.GetTempPath(), "rc-track-kit-migration-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                InGameTrackDraft draft = InGameTrackDraft.Create();
                Assert.That(draft.Layout.TryAppend("corner-left-tight", TrackRoadSurface.Slick,
                    out string error), Is.True, error);
                Assert.That(store.TrySave(draft, out error), Is.True, error);
                string path = Path.Combine(folder, draft.LocalId + ".json");
                File.WriteAllText(path, File.ReadAllText(path).Replace(InGameTrackKit.LegacyVersion,
                    InGameTrackKit.PreviousVersion));

                Assert.That(store.TryLoad(draft.LocalId, out InGameTrackDraft loaded, out error),
                    Is.True, error);
                Assert.That(loaded.Layout.Route.Count, Is.EqualTo(draft.Layout.Route.Count));
                Assert.That(loaded.Layout.Route[1].Spec.Id, Is.EqualTo("corner-left-tight"));
                Assert.That(loaded.Layout.Route[1].Exit,
                    Is.EqualTo(draft.Layout.Route[1].Exit));
                Assert.That(loaded.RoadWidth, Is.EqualTo(InGameTrackDraft.WideRoadWidth));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void WidthChoicePersistsAndLegacySchemaKeepsOriginalRoadWidth()
        {
            string folder = Path.Combine(Path.GetTempPath(), "rc-track-width-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                InGameTrackDraft draft = InGameTrackDraft.Create();
                Assert.That(draft.RoadWidth, Is.EqualTo(InGameTrackDraft.WideRoadWidth));
                string wideRevision = InGameTrackDraftStore.ContentRevision(draft);
                draft.SetRoadWidth(InGameTrackDraft.LegacyRoadWidth);
                Assert.That(InGameTrackDraftStore.ContentRevision(draft), Is.Not.EqualTo(wideRevision));
                Assert.That(store.TrySave(draft, out string error), Is.True, error);
                Assert.That(store.TryLoad(draft.LocalId, out InGameTrackDraft loaded, out error), Is.True, error);
                Assert.That(loaded.RoadWidth, Is.EqualTo(InGameTrackDraft.LegacyRoadWidth));

                string path = Path.Combine(folder, draft.LocalId + ".json");
                draft.SetRoadWidth(InGameTrackDraft.WideRoadWidth);
                Assert.That(store.TrySave(draft, out error), Is.True, error);
                string currentSchema = File.ReadAllText(path);
                string oldSchema = System.Text.RegularExpressions.Regex.Replace(currentSchema,
                    "\"schemaVersion\"\\s*:\\s*2", "\"schemaVersion\": 1");
                Assert.That(oldSchema, Is.Not.EqualTo(currentSchema));
                File.WriteAllText(path, oldSchema);
                Assert.That(store.TryLoad(draft.LocalId, out loaded, out error), Is.True, error);
                Assert.That(loaded.RoadWidth, Is.EqualTo(InGameTrackDraft.LegacyRoadWidth));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ExistingRoadSurfaceCanChangeWithoutMovingSocketsOrStartGrip()
        {
            string folder = Path.Combine(Path.GetTempPath(),
                "rc-track-surface-edit-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                InGameTrackDraft draft = InGameTrackDraft.Create();
                Assert.That(draft.Layout.TryAppend("straight-short", TrackRoadSurface.Standard,
                    out string error), Is.True, error);
                TrackPiecePlacement placed = draft.Layout.Route[1];
                string originalRevision = InGameTrackDraftStore.ContentRevision(draft);
                Assert.That(draft.Layout.TrySetSurface(0, TrackRoadSurface.Slick), Is.False);
                Assert.That(draft.Layout.TrySetSurface(2, TrackRoadSurface.Slick), Is.False);
                Assert.That(draft.Layout.TrySetSurface(1, (TrackRoadSurface)99), Is.False);
                Assert.That(InGameTrackDraftStore.ContentRevision(draft), Is.EqualTo(originalRevision));

                Assert.That(draft.Layout.TrySetSurface(1, TrackRoadSurface.HighGrip), Is.True);
                Assert.That(draft.Layout.Route[1].Entry, Is.EqualTo(placed.Entry));
                Assert.That(draft.Layout.Route[1].Exit, Is.EqualTo(placed.Exit));
                Assert.That(draft.Layout.Route[0].Surface, Is.EqualTo(TrackRoadSurface.Standard));
                Assert.That(InGameTrackDraftStore.ContentRevision(draft),
                    Is.Not.EqualTo(originalRevision));
                Assert.That(store.TrySave(draft, out error), Is.True, error);
                Assert.That(store.TryLoad(draft.LocalId, out InGameTrackDraft loaded,
                    out error), Is.True, error);
                Assert.That(loaded.Layout.Route[1].Surface, Is.EqualTo(TrackRoadSurface.HighGrip));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void SavedLocalDraftCanBecomePersistedTestDriveSelection()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(roadWidth: InGameTrackDraft.LegacyRoadWidth);
            string[] road =
            {
                "straight-short", "corner-left-wide", "straight-long", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "corner-left-wide"
            };
            foreach (string piece in road)
                Assert.That(draft.Layout.TryAppend(piece, TrackRoadSurface.Standard, out string error),
                    Is.True, error);
            Assert.That(draft.Layout.TryAppend(InGameTrackKit.CloseId, TrackRoadSurface.Standard,
                out string closeError), Is.True, closeError);
            string path = Path.Combine(Application.persistentDataPath, "TrackDrafts", draft.LocalId + ".json");
            try
            {
                var drafts = new InGameTrackDraftStore();
                Assert.That(drafts.TrySave(draft, out string saveError), Is.True, saveError);
                string id = TrackCatalog.LocalDraftTrackId(draft.LocalId);
                Assert.That(TrackCatalog.IsLocalAvailable(id), Is.True);
                var storage = new MemoryPreferences();
                var preferences = new DemoFlowPreferences(storage);
                Assert.That(preferences.SetTrackId(id), Is.True);
                var reloaded = new DemoFlowPreferences(storage);
                reloaded.Load();
                Assert.That(reloaded.TrackId, Is.EqualTo(id));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
        }

        [Test]
        public void SignedElevationsUseTheConfiguredSpanAcrossTheWholeLayout()
        {
            var layout = new InGameTrackLayout(new InGameTrackLimits(maximumLevel: 2), advanced: true);
            Assert.That(new InGameTrackLimits().MaximumLevel, Is.EqualTo(100));
            Assert.That(layout.TrySetStartLevel(-2, out string error), Is.True, error);
            Assert.That(layout.TryAppend("ramp-up", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("ramp-up", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryPreview("ramp-up", TrackRoadSurface.Standard, out _, out error), Is.False);
            Assert.That(error, Does.Contain("2 steps"));
            Assert.That(layout.Route[0].Entry.Level, Is.EqualTo(-2));
            Assert.That(layout.OpenEnd.Level, Is.Zero);
        }

        [Test]
        public void WidthAlignmentMatchesTheRequestedEdgeAtASharedSocket()
        {
            var layout = new InGameTrackLayout(advanced: true);
            const float narrow = 4f;
            foreach (TrackWidthAlignment alignment in Enum.GetValues(typeof(TrackWidthAlignment)))
            {
                Assert.That(layout.TryPreview("straight-short", TrackRoadSurface.Standard, narrow, narrow,
                    alignment, false, out TrackPiecePlacement ghost, out string error), Is.True, error);
                float sign = alignment == TrackWidthAlignment.LeftEdge ? 1f :
                    alignment == TrackWidthAlignment.RightEdge ? -1f : 0f;
                float shift = (InGameTrackDraft.WideRoadWidth - narrow) * .5f;
                Assert.That(ghost.Entry.GridZ * InGameTrackRuntimeBuilder.CellSize,
                    Is.EqualTo(sign * shift).Within(.0001f));
            }

            Assert.That(layout.TryPreview(InGameTrackKit.TaperId, TrackRoadSurface.Standard,
                InGameTrackDraft.WideRoadWidth, narrow, TrackWidthAlignment.LeftEdge, false,
                out TrackPiecePlacement taper, out string taperError), Is.True, taperError);
            Assert.That(taper.WidthAt(.5f, InGameTrackDraft.WideRoadWidth), Is.EqualTo(6.5f));
            Assert.That(taper.Entry, Is.EqualTo(layout.OpenEnd));
            Assert.That(taper.Exit.GridZ, Is.GreaterThan(taper.Entry.GridZ));
        }

        [Test]
        public void ElevatedPointToPointExampleRetainsBranchAndRaceOrderAfterSave()
        {
            const string id = "7dccd51c7fd64d13b3e4b3810c426f7a";
            string examples = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "examples"));
            var exampleStore = new InGameTrackDraftStore(storageDirectory: examples);
            Assert.That(exampleStore.TryLoad(id, out InGameTrackDraft draft, out string error), Is.True, error);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.RaceFormat, Is.EqualTo(TrackRaceFormat.PointToPoint));
            Assert.That(layout.LapCount, Is.EqualTo(1));
            Assert.That(layout.CheckpointCount, Is.EqualTo(3));
            Assert.That(layout.Branches, Has.Count.EqualTo(2));
            TrackBranch ledge = layout.Branches[1];
            Assert.That(ledge.SplitPieceId, Is.EqualTo(2));
            Assert.That(ledge.MergePieceId, Is.GreaterThan(ledge.SplitPieceId));
            Assert.That(ledge.Road[1].Exit.Level, Is.GreaterThan(layout.Route[0].Entry.Level));
            Assert.That(layout.Route[1].EntryWidth, Is.LessThan(draft.RoadWidth));
            Assert.That(layout.TrySetCheckpoint(ledge.Road[1].PieceId, true, out error), Is.True, error);
            Assert.That(layout.ValidateTopology(), Has.Some.Contains("bypass"));
            Assert.That(layout.TrySetCheckpoint(ledge.Road[1].PieceId, false, out error), Is.True, error);
            Assert.That(layout.ValidateTopology(), Is.Empty);

            string folder = Path.Combine(Path.GetTempPath(), "rc-track-sprint-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                Assert.That(store.TrySave(draft, out error), Is.True, error);
                Assert.That(store.TryLoad(id, out InGameTrackDraft loaded, out error), Is.True, error);
                Assert.That(InGameTrackDraftStore.ContentRevision(loaded),
                    Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
                Assert.That(loaded.Layout.Branches[1].Id, Is.EqualTo(ledge.Id));
                Assert.That(loaded.Layout.Branches[1].MergePieceId, Is.EqualTo(ledge.MergePieceId));
                Assert.That(loaded.Layout.CheckpointPieces[1].PieceId, Is.EqualTo(layout.FinishPieceId));
                Assert.That(InGameTrackRouteValidator.TryBakePassableLine(loaded, out Vector3[][] guide), Is.True);
                Assert.That(guide, Has.Length.EqualTo(loaded.Layout.MainRoute.Count));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void RoadOverlapReportsTheSamePieceIndicesTheMapShows()
        {
            var layout = new InGameTrackLayout();
            Assert.That(layout.TryAppend("corner-left-tight", TrackRoadSurface.Standard,
                out string firstError), Is.True, firstError);
            Assert.That(layout.TryAppend("corner-left-tight", TrackRoadSurface.Standard,
                out string secondError), Is.True, secondError);
            var overlaps = InGameTrackRouteValidator.FindRoadOverlaps(layout);
            Assert.That(overlaps, Is.Not.Empty);
            Assert.That(overlaps[0].First + 1, Is.EqualTo(1));
            Assert.That(overlaps[0].Second + 1, Is.EqualTo(3));
            Assert.That(InGameTrackRouteValidator.MinimumDeckClearance, Is.EqualTo(3f));
        }
    }
}
