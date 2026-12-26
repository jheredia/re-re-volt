using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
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
        public void PlacedPickupSpawnsRoundTripAndCanReplaceTheAutomaticPads()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            var layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.PickupSpawnId, 1, .8f, .5f, 0f, out error), Is.True, error);
            Assert.That(draft.TryMoveProp(0, 2, .7f, -.4f, 0f, out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            var owner = new GameObject("Pickup spawn test");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using (var automatic = InGameTrackRuntimeBuilder.Build(draft, race))
                    Assert.That(automatic.PickupPositions, Has.Count.EqualTo(5));

                draft.SetAutomaticPickups(false);
                Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                    out var restored, out error), Is.True, error);
                Assert.That(restored.UseAutomaticPickups, Is.False);
                Assert.That(restored.Props[0].Spec.IsPickupSpawn);
                Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);
                using (var authored = InGameTrackRuntimeBuilder.Build(restored, race))
                {
                    Assert.That(authored.PickupPositions, Has.Count.EqualTo(1));
                    Assert.That(authored.PickupPositions[0].x, Is.EqualTo(43.2f).Within(.1f));
                    Assert.That(authored.PickupPositions[0].z, Is.EqualTo(1.8f).Within(.03f));
                }
                Assert.That(restored.TryRemoveProp(0), Is.True);
                using var empty = InGameTrackRuntimeBuilder.Build(restored, race);
                Assert.That(empty.PickupPositions, Is.Empty);
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        [Test]
        public void CustomPatioJunctionsKeepTheirConnectionsWallsAndSettingsAfterImport()
        {
            string examples = Path.Combine(Application.dataPath, "..", "docs", "examples");
            var store = new InGameTrackDraftStore(storageDirectory: examples);
            Assert.That(store.TryLoad("294ec0cb8821486884bf6b6be678a0b3", out var original, out string error), Is.True, error);
            TrackBranch originalBranch = original.Layout.Branches[1];
            int forkId = originalBranch.Road[0].PieceId, mergeId = originalBranch.Road[^1].PieceId;
            var forkShape = new TrackJunctionShape(Mathf.Atan(.6f) * Mathf.Rad2Deg, 4.5f, 20f);
            var mergeShape = new TrackJunctionShape(4f, 6f, 22f);
            Assert.That(store.TryReshapeJunction(original, forkId, forkShape, out var forkDraft, out error), Is.True, error);
            Assert.That(store.TryReshapeJunction(forkDraft, mergeId, mergeShape, out var tuned, out error), Is.True, error);
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(tuned), out var restored, out error), Is.True, error);

            TrackBranch branch = restored.Layout.Branches[1];
            var fork = branch.Road[0];
            var merge = branch.Road[^1];
            Assert.That(branch.Id, Is.EqualTo(originalBranch.Id));
            Assert.That(branch.SplitPieceId, Is.EqualTo(originalBranch.SplitPieceId));
            Assert.That(branch.MergePieceId, Is.EqualTo(originalBranch.MergePieceId));
            Assert.That(fork.Junction, Is.EqualTo(forkShape));
            Assert.That(merge.Junction, Is.EqualTo(mergeShape));
            Assert.That(merge.Walls, Is.EqualTo(originalBranch.Road[^1].Walls));
            Assert.That(merge.WidthAt(.5f, restored.RoadWidth), Is.EqualTo(mergeShape.Width));
            Assert.That(merge.Entry, Is.EqualTo(branch.Road[^2].Exit));
            Assert.That(merge.Exit, Is.EqualTo(restored.Layout.Route[branch.MergePieceId - 1].Entry));
            Assert.That(restored.Layout.CheckpointCount, Is.EqualTo(original.Layout.CheckpointCount));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);
        }

        [Test]
        public void ShallowForkPreviewSetsExitOffsetWithoutMovingTheSplitSocket()
        {
            var layout = new InGameTrackLayout(advanced: true);
            var shape = new TrackJunctionShape(18f, 4.75f, 32f);
            Assert.That(layout.TryPreviewFork(1, true, 7f, TrackRoadSurface.Standard, shape,
                out var preview, out string error), Is.True, error);
            Assert.That(preview.Entry, Is.EqualTo(layout.MainRoute[0].Exit));
            Assert.That(preview.Exit.GridX - preview.Entry.GridX, Is.EqualTo(16f).Within(.0001f));
            Assert.That(preview.Exit.GridZ - preview.Entry.GridZ,
                Is.EqualTo(16f * Mathf.Tan(18f * Mathf.Deg2Rad)).Within(.0001f));
            Assert.That(preview.ExitWidth, Is.EqualTo(4.75f));
            Assert.That(layout.TryFork(1, true, 7f, TrackRoadSurface.Standard, shape, out error), Is.True, error);
            Assert.That(layout.Route[^1].Exit, Is.EqualTo(preview.Exit));
            Assert.That(layout.TryPreviewFork(1, false, 7f, TrackRoadSurface.Standard,
                new TrackJunctionShape(float.NaN, 4.75f, 32f), out _, out _), Is.False);
        }

        [Test]
        public void CourtyardLayoutPreservesItsFlushPavingThemeAndLongStraightAfterImport()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            draft.SetTheme("courtyard");
            Assert.That(draft.Layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(draft.Layout.TryAppend("straight-24m", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(draft.Layout.TrySnapToFinish(out error), Is.True, error);

            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(restored.ThemeId, Is.EqualTo("courtyard"));
            TrackPiecePlacement straight = restored.Layout.Route[1];
            Assert.That((straight.Exit.GridX - straight.Entry.GridX) * InGameTrackRuntimeBuilder.CellSize, Is.EqualTo(24f));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);
        }

        [TestCase("ramp-up-right", 0, 1, false)]
        [TestCase("ramp-down-right", 4, -1, false)]
        [TestCase("ramp-up-right", 0, 1, true)]
        public void CompactSpiralCarriesLaneGradesThroughTheJoinAfterReload(string ramp, int startLevel, int rise,
            bool diagonal)
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            var layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TrySetStartLevel(startLevel, out error), Is.True, error);
            if (diagonal)
                Assert.That(layout.TryAppend("transition-left-45", TrackRoadSurface.Standard, out error), Is.True, error);
            int rampIndex = layout.Route.Count;
            for (int i = 0; i < 4; i++)
                Assert.That(layout.TryAppend(ramp, TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend(diagonal ? "diagonal-long" : "straight-long",
                TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            TrackPiecePlacement first = restored.Layout.Route[rampIndex];
            Assert.That(first.Exit, Is.EqualTo(layout.Route[rampIndex].Exit));
            Vector3 entry = SocketPosition(first.Entry);
            Vector3 forward = diagonal ? new Vector3(1f, 0f, -1f).normalized : Vector3.right;
            Vector3 outward = Vector3.Cross(Vector3.up, -forward);
            float centerRadius = Vector3.Distance(entry, SocketPosition(first.Exit)) / Mathf.Sqrt(2f);
            Vector3 pivot = entry - outward * centerRadius;

            var owner = new GameObject("Compact spiral seam");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(restored, race);
                Physics.SyncTransforms();
                Transform roads = track.Root.transform.Find("Roads");
                Collider before = roads.Find($"Road_{rampIndex:000}_{ramp}/Deck").GetComponent<Collider>();
                Collider after = roads.Find($"Road_{rampIndex + 1:000}_{ramp}/Deck").GetComponent<Collider>();
                const float near = .055f;
                foreach (float laneOffset in new[] { -4f, 0f, 4f })
                {
                    float radius = centerRadius + laneOffset;
                    RaycastHit lead = Hit(before, radius, Mathf.PI * .5f - near);
                    RaycastHit exit = Hit(after, radius, Mathf.PI * .5f + near);
                    float seamHeight = (startLevel + rise) * InGameTrackRuntimeBuilder.LevelHeight + .22f;
                    float gradeIn = (seamHeight - lead.point.y) / (radius * near);
                    float gradeOut = (exit.point.y - seamHeight) / (radius * near);
                    float expectedGrade = rise * InGameTrackRuntimeBuilder.LevelHeight / (radius * Mathf.PI * .5f);
                    Assert.That(gradeIn, Is.EqualTo(expectedGrade).Within(.055f));
                    Assert.That(gradeOut, Is.EqualTo(gradeIn).Within(.035f));
                }

                TrackPiecePlacement leadIn = restored.Layout.Route[rampIndex - 1];
                Collider flatRoad = roads.Find($"Road_{rampIndex - 1:000}_{leadIn.Spec.Id}/Deck").GetComponent<Collider>();
                RaycastHit flat = HitPoint(flatRoad, entry - forward * .1f);
                Assert.That(Hit(before, centerRadius, .018f).point.y, Is.EqualTo(flat.point.y).Within(.005f));
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }

            RaycastHit Hit(Collider road, float radius, float angle) =>
                HitPoint(road, pivot + (forward * Mathf.Sin(angle) + outward * Mathf.Cos(angle)) * radius);

            static Vector3 SocketPosition(TrackSocket socket) => new(socket.GridX * InGameTrackRuntimeBuilder.CellSize,
                0f, socket.GridZ * InGameTrackRuntimeBuilder.CellSize);

            static RaycastHit HitPoint(Collider road, Vector3 point)
            {
                Assert.That(road.Raycast(new Ray(point + Vector3.up * 20f, Vector3.down),
                    out RaycastHit hit, 20f), Is.True, $"Missed {road.transform.parent.name} at {point}.");
                return hit;
            }
        }

        [TestCase("corner-left-tight", 7f, .10f, .42f, "Deck")]
        [TestCase("corner-right-tight", 7f, .91f, -.42f, "Deck")]
        [TestCase("gap-jump-cross-right", 12f, .32f, 0f, "Takeoff Ramp")]
        public void RoadColliderFollowsTheDrivingSurfaceAtTightTurnsAndJumpTakeoff(string id, float width,
            float station, float lane, string deckName)
        {
            var draft = InGameTrackDraft.Create(roadWidth: width, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, width, width, TrackWidthAlignment.Centerline,
                false, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            var owner = new GameObject("Road collider coverage");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(draft, race);
                Physics.SyncTransforms();
                var deck = track.Root.transform.Find($"Roads/Road_001_{id}/{deckName}").GetComponent<Collider>();
                var sample = typeof(InGameTrackRuntimeBuilder).GetMethod("DeckPoint", BindingFlags.NonPublic | BindingFlags.Static);
                var point = (Vector3)sample.Invoke(null, new object[] { layout.Route[1], station, draft.RoadWidth, lane * width });
                Assert.That(deck.Raycast(new Ray(point + Vector3.up, Vector3.down), out RaycastHit hit, 2f), Is.True);
                Assert.That(hit.point.y, Is.EqualTo(point.y + .11f).Within(.14f));
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        [Test]
        public void TimberCrestKeepsItsWoodSurfaceAndFlatSocketsAfterReload()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            var layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend(InGameTrackKit.TimberCrestId, TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft loaded, out error), Is.True, error);
            var crest = loaded.Layout.Route[1];
            Assert.That(crest.Exit, Is.EqualTo(loaded.Layout.Route[2].Entry));
            Assert.That(crest.Entry.Level, Is.EqualTo(crest.Exit.Level));

            var owner = new GameObject("Timber crest collider");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(loaded, race);
                var deck = track.Root.transform.Find("Roads/Road_001_timber-crest/Deck");
                var collider = deck.GetComponent<MeshCollider>();
                Assert.That(deck.GetComponent<TrackSurfaceMarker>().Kind, Is.EqualTo(TrackSurfaceKind.WorkbenchWood));
                Physics.SyncTransforms();
                Assert.That(HeightAt(28f) - HeightAt(16.05f), Is.EqualTo(.55f).Within(.008f));
                Assert.That(HeightAt(39.95f), Is.EqualTo(HeightAt(16.05f)).Within(.005f));

                float HeightAt(float x)
                {
                    Assert.That(collider.Raycast(new Ray(new Vector3(x, 5f, 0f), Vector3.down),
                        out RaycastHit hit, 7f), Is.True);
                    return hit.point.y;
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        [Test]
        public void WideRampIsSmoothAcrossTheInsideLaneAndCarriesAConveyorSurface()
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            var layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("ramp-up-left-wide", TrackRoadSurface.Conveyor, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(restored.Layout.Route[1].Surface, Is.EqualTo(TrackRoadSurface.Conveyor));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);
            var owner = new GameObject("Curved belt test");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var runtime = InGameTrackRuntimeBuilder.Build(restored, race);
                var road = runtime.Root.transform.Find("Roads/Road_001_ramp-up-left-wide");
                Collider deck = road.Find("Deck").GetComponent<Collider>();
                var belt = road.GetComponentInChildren<TrackConveyor>();
                Assert.That(belt.GetComponent<BoxCollider>().enabled, Is.True);
                Physics.SyncTransforms();
                Vector3 prior = default;
                for (int i = 0; i <= 20; i++)
                {
                    float angle = Mathf.PI * .5f * (i + .1f) / 20.2f;
                    var ray = new Vector3(16f + Mathf.Sin(angle) * 10.5f, 8f, 16f - Mathf.Cos(angle) * 10.5f);
                    Assert.That(deck.Raycast(new Ray(ray, Vector3.down), out RaycastHit hit, 10f), Is.True);
                    Assert.That(hit.normal.y, Is.GreaterThan(.95f));
                    if (i > 0) Assert.That(hit.point.y - prior.y, Is.InRange(0f, .24f));
                    prior = hit.point;
                }
                Assert.That(prior.y, Is.EqualTo(3.72f).Within(.035f));
                belt.Bind(null);
                Assert.That(belt.GetComponent<BoxCollider>().enabled, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        [Test]
        public void FreeRampsKeepTheirPositionAndHaveDrivableDecksAfterReload()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.LaunchRampId, -1, 9f, 10f, 90f, out error), Is.True, error);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.LandingRampId, -1, 22f, 10f, 90f, out error), Is.True, error);
            Assert.That(draft.TryAddProp("cardboard-crate", -1, 4f, 9f, 0f, out _), Is.False);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(restored.Props[0].IsGroundMounted, Is.True);
            Assert.That(restored.Props[0].Yaw, Is.EqualTo(90f));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);
            var owner = new GameObject("Standalone ramps test");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var runtime = InGameTrackRuntimeBuilder.Build(restored, race);
                Physics.SyncTransforms();
                AssertDeck("Prop_launch-ramp", 9f, ascends: true);
                AssertDeck("Prop_landing-ramp", 22f, ascends: false);

                void AssertDeck(string name, float center, bool ascends)
                {
                    var ramp = runtime.Root.transform.Find(name);
                    var deck = ramp.GetComponent<MeshCollider>();
                    Assert.That(deck.gameObject.layer, Is.EqualTo(InGameTrackRuntimeBuilder.DrivableLayer));
                    Assert.That(deck.Raycast(new Ray(new Vector3(center - 2.15f, 4f, 10f), Vector3.down),
                        out RaycastHit entry, 8f), Is.True);
                    Assert.That(deck.Raycast(new Ray(new Vector3(center + 2.15f, 4f, 10f), Vector3.down),
                        out RaycastHit exit, 8f), Is.True);
                    Assert.That((exit.point.y - entry.point.y) * (ascends ? 1f : -1f), Is.GreaterThan(1f));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        [Test]
        public void RemovingABranchTailPreservesLaterRoutesAndAnchorsOnReload()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryFork(2, true, 4f, TrackRoadSurface.Standard, out error), Is.True, error);
            string first = layout.ActiveBranchId;
            Assert.That(layout.TryAppend("straight-short", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySelectBranch(InGameTrackLayout.MainBranchId), Is.True);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryFork(5, false, 4f, TrackRoadSurface.Standard, out error), Is.True, error);
            string second = layout.ActiveBranchId;
            Assert.That(draft.TryAddProp("club-flag", 3, .5f, 0f, 0f, out error), Is.True, error);
            Assert.That(draft.TryAddProp("conveyor", 4, .5f, 0f, 0f, out error), Is.True, error);
            Assert.That(draft.TrySetTimingSplit(5, out error), Is.True, error);
            Assert.That(draft.TryRemoveBranchEnd(first, out int removed), Is.True);
            Assert.That(removed, Is.EqualTo(4));
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(restored.Layout.Branches[2].Id, Is.EqualTo(second));
            Assert.That(restored.Layout.Branches[2].SplitPieceId, Is.EqualTo(4));
            Assert.That(restored.TimingSplitPieceId, Is.EqualTo(4));
            Assert.That(restored.Props, Has.Count.EqualTo(1));
            Assert.That(restored.Props[0].RoutePiece, Is.EqualTo(3));
        }

        [Test]
        public void SwappingRoadReflowsTheNextSocketAndPreservesRoadSettings()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-short", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-short", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySetWalls(2, TrackRoadWalls.Right), Is.True);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(draft.TryAddProp("club-flag", 2, .5f, .2f, 15f, out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TrySwapRoad(draft, 1, "straight-long", draft.RoadWidth,
                out InGameTrackDraft swapped, out error), Is.True, error);
            Assert.That(swapped.Layout.Route[2].Entry, Is.EqualTo(swapped.Layout.Route[1].Exit));
            Assert.That(swapped.Layout.Route[2].Entry, Is.Not.EqualTo(layout.Route[2].Entry));
            Assert.That(swapped.Layout.Route[1].Walls, Is.EqualTo(TrackRoadWalls.Right));
            Assert.That(swapped.Layout.FinishPieceId, Is.EqualTo(3));
            Assert.That(swapped.Props[0].RoutePiece, Is.EqualTo(2));
            Assert.That(swapped.Props[0].Yaw, Is.EqualTo(15f));
        }

        [Test]
        public void ElevatedBranchCanPreviewAGradedOrAirborneJoinAndReloadTheDrop()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryFork(2, true, 4f, TrackRoadSurface.Standard, out error), Is.True, error);
            string branch = layout.ActiveBranchId;
            Assert.That(layout.TryAppend("ramp-up", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySelectBranch(InGameTrackLayout.MainBranchId), Is.True);
            foreach (string id in new[] { "straight-long", "straight-long", "straight-long", "straight-short", "straight-long" })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, out error), Is.True, error);
            int target = layout.MainRoute[^1].PieceId;
            Assert.That(layout.TrySelectBranch(branch), Is.True);
            Assert.That(layout.TryPreviewMerge(target, TrackMergeStyle.Road, out TrackPiecePlacement graded, out error), Is.True, error);
            Assert.That(graded.Exit.Level, Is.LessThan(graded.Entry.Level));
            Assert.That(layout.TryPreviewMerge(target, TrackMergeStyle.Jump, out _, out error), Is.True, error);
            Assert.That(layout.TryMerge(target, TrackMergeStyle.Drop, out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(restored.Layout.Branches[1].MergePieceId, Is.EqualTo(target));
            Assert.That(restored.Layout.Branches[1].Road[^1].Spec.Id, Is.EqualTo("merge-drop"));
        }

        [Test]
        public void CurvedRampsAndFullWidthConveyorBuildAfterReload()
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            foreach (string id in new[] { "ramp-up-left", "conveyor-straight", "ramp-down-right", "straight-long" })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(restored.Layout.Route[1].Exit.Level, Is.EqualTo(1));
            Assert.That(restored.Layout.Route[1].Exit.Heading, Is.EqualTo(6));
            Assert.That(restored.Layout.Route[3].Exit.Level, Is.Zero);
            Assert.That(restored.Layout.Route[3].Exit.Heading, Is.Zero);

            var raceObject = new GameObject("Conveyor road test race");
            try
            {
                var race = raceObject.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(restored, race);
                TrackConveyor belt = track.Root.GetComponentInChildren<TrackConveyor>();
                Assert.That(belt, Is.Not.Null);
                Assert.That(Vector3.Distance(belt.Direction, Vector3.forward), Is.LessThan(.001f));
                Assert.That(belt.GetComponent<BoxCollider>().size.x, Is.GreaterThan(11.5f));
                Assert.That(belt.GetComponent<BoxCollider>().enabled, Is.True);
                belt.Bind(null);
                Assert.That(belt.GetComponent<BoxCollider>().enabled, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(raceObject); }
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
        public void PortableReadPreservesIdentityWithoutSaving()
        {
            string folder = Path.Combine(Path.GetTempPath(), "rc-track-portable-" + Guid.NewGuid().ToString("N"));
            var store = new InGameTrackDraftStore(storageDirectory: folder);
            InGameTrackDraft source = InGameTrackDraft.Create("Upper Sprint", advanced: true);
            Assert.That(source.Layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(source.Layout.TryAppend("straight-short", TrackRoadSurface.Slick, out error), Is.True, error);

            string json = InGameTrackDraftStore.EncodePortableJson(source);
            Assert.That(store.TryReadPortableJson(json, out InGameTrackDraft decoded, out error), Is.True, error);
            Assert.That(decoded.LocalId, Is.EqualTo(source.LocalId));
            Assert.That(InGameTrackDraftStore.ContentRevision(decoded), Is.EqualTo(InGameTrackDraftStore.ContentRevision(source)));
            Assert.That(Directory.Exists(folder), Is.False);
        }

        [Test]
        public void ImportKeepsBothDraftsWhenARevisionConflicts()
        {
            string folder = Path.Combine(Path.GetTempPath(), "rc-track-import-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                InGameTrackDraft source = InGameTrackDraft.Create("Original Loop");
                string path = Path.Combine(folder, "friend-track.json");
                Directory.CreateDirectory(folder);
                File.WriteAllText(path, InGameTrackDraftStore.EncodePortableJson(source));

                Assert.That(store.TryImportFile(path, out InGameTrackDraft first, out string error), Is.True, error);
                Assert.That(first.LocalId, Is.EqualTo(source.LocalId));
                Assert.That(store.TryImportFile(path, out InGameTrackDraft same, out error), Is.True, error);
                Assert.That(same.LocalId, Is.EqualTo(first.LocalId));
                Assert.That(store.ListLocalIds(), Is.EqualTo(new[] { first.LocalId }));

                source.Rename("Revised Loop");
                File.WriteAllText(path, InGameTrackDraftStore.EncodePortableJson(source));
                Assert.That(store.TryImportFile(path, out InGameTrackDraft imported, out error), Is.True, error);
                Assert.That(imported.LocalId, Is.Not.EqualTo(first.LocalId));
                Assert.That(store.TryLoad(first.LocalId, out InGameTrackDraft original, out error), Is.True, error);
                Assert.That(original.Name, Is.EqualTo("Original Loop"));
                Assert.That(store.TryLoad(imported.LocalId, out InGameTrackDraft revised, out error), Is.True, error);
                Assert.That(revised.Name, Is.EqualTo("Revised Loop"));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void PortableReadRejectsOversizedUtf8AndUnknownRoadPieces()
        {
            var store = new InGameTrackDraftStore();
            string oversized = new string('é', InGameTrackDraftStore.MaximumFileBytes / 2 + 1);
            Assert.That(store.TryReadPortableJson(oversized, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("256 KB"));

            InGameTrackDraft source = InGameTrackDraft.Create();
            Assert.That(source.Layout.TryAppend("straight-short", TrackRoadSurface.Standard, out error), Is.True, error);
            string invalid = InGameTrackDraftStore.EncodePortableJson(source).Replace("straight-short", "unknown-road");
            Assert.That(store.TryReadPortableJson(invalid, out _, out error), Is.False);
            Assert.That(error, Does.Contain("invalid"));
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

            Assert.That(draft.TimingSplitPieceId, Is.EqualTo(ledge.MergePieceId));
            Assert.That(draft.Props, Has.Count.EqualTo(2));
            Assert.That(draft.Props[0].Spec.SignDirection, Is.EqualTo(TrackSignDirection.Left));
            Assert.That(draft.Props[1].Spec.SignDirection, Is.EqualTo(TrackSignDirection.Straight));
            Assert.That(draft.TrySetTimingSplit(ledge.Road[1].PieceId, out error), Is.False);
            Assert.That(draft.TrySetTimingSplit(layout.MainRoute[2].PieceId, out error), Is.True, error);
            Assert.That(InGameTrackRouteValidator.GetTimingSplitIssue(draft), Does.Contain("bypass"));
            Assert.That(draft.TrySetTimingSplit(ledge.MergePieceId, out error), Is.True, error);
            string folder = Path.Combine(Path.GetTempPath(), "rc-track-sprint-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new InGameTrackDraftStore(storageDirectory: folder);
                Assert.That(store.TrySave(draft, out error), Is.True, error);
                Assert.That(store.TryLoad(id, out InGameTrackDraft loaded, out error), Is.True, error);
                Assert.That(InGameTrackDraftStore.ContentRevision(loaded),
                    Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
                Assert.That(loaded.TimingSplitPieceId, Is.EqualTo(draft.TimingSplitPieceId));
                Assert.That(loaded.Props[0].Spec.Id, Is.EqualTo(draft.Props[0].Spec.Id));
                Assert.That(loaded.Props[1].Spec.Id, Is.EqualTo(draft.Props[1].Spec.Id));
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
        public void DefaultWidthCircuitKeepsSeparatedRoadEndsRaceable()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(advanced: true);
            string[] road =
            {
                "straight-short", "corner-left-wide", "straight-long", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "corner-left-wide",
                InGameTrackKit.CloseId
            };
            foreach (string id in road)
                Assert.That(draft.Layout.TryAppend(id, TrackRoadSurface.Standard,
                    draft.RoadWidth, draft.RoadWidth, TrackWidthAlignment.Centerline, false, out string error),
                    Is.True, error);

            Assert.That(draft.Layout.IsClosed, Is.True);
            Assert.That(InGameTrackRouteValidator.FindRoadOverlaps(draft.Layout, draft.RoadWidth), Is.Empty);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);
        }

        [Test]
        public void CloseConnectorFillsAShortGapAfterWidthChanges()
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            foreach (string id in new[] { "straight-short", "corner-left-wide", "straight-long", "straight-short",
                         "corner-left-wide", "straight-long", "straight-short", "straight-short", "corner-left-wide" })
                Append(id, 12f);
            Append("straight-long", 4f, TrackWidthAlignment.RightEdge);
            Append("straight-short", 8f, TrackWidthAlignment.LeftEdge);
            Append("corner-left-wide", 8f);
            Assert.That(layout.OpenEnd.GridX, Is.EqualTo(-1f).Within(.0001f));
            Assert.That(layout.TryPreview(InGameTrackKit.CloseId, TrackRoadSurface.Standard, out var connector,
                out string error), Is.True, error);
            Assert.That(connector.Exit, Is.EqualTo(layout.Route[0].Entry));
            Append(InGameTrackKit.CloseId, 8f);
            Assert.That(layout.IsClosed, Is.True);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft loaded, out error), Is.True, error);
            Assert.That(loaded.Layout.IsClosed, Is.True);

            void Append(string id, float width, TrackWidthAlignment alignment = TrackWidthAlignment.Centerline)
            {
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, width, width, alignment, false,
                    out string issue), Is.True, issue);
            }
        }

        [Test]
        [TestCase("corner-left-tight")]
        [TestCase("corner-right-tight")]
        public void NineMeterTightTurnAndStraightsMakeARaceableDraft(string turn)
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            foreach (string id in new[] { "straight-short", turn, "straight-short" })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, 9, 9,
                    TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TrySetFinish(4, out error), Is.True, error);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(restored.Layout.Route[2].Exit, Is.EqualTo(layout.Route[2].Exit));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);
        }

        [Test]
        public void ConveyorAndExtraWideRoadWallsRoundTripAndBuildWithTheirSettings()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            foreach (string id in new[] { "straight-short", "corner-left-tight", "straight-short" })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, 12f, 12f,
                    TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TrySetWalls(2, TrackRoadWalls.Both), Is.True);
            Assert.That(layout.TrySetWalls(3, TrackRoadWalls.Left), Is.True);
            Assert.That(layout.TrySetFinish(4, out error), Is.True, error);
            Assert.That(draft.TryAddProp("conveyor", 1, .5f, 0f, 90f, out error), Is.True, error);
            Assert.That(draft.TrySetConveyorSpeed(0, 6.5f), Is.True);
            Assert.That(draft.TrySetConveyorSpeed(0, float.NaN), Is.False);
            string json = InGameTrackDraftStore.EncodePortableJson(draft);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(json, out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(store.TryReadPortableJson(json.Replace("6.5", "9.5"), out _, out _), Is.False);
            Assert.That(restored.RoadWidth, Is.EqualTo(12f));
            Assert.That(restored.Layout.Route[1].Walls, Is.EqualTo(TrackRoadWalls.Both));
            Assert.That(restored.Layout.Route[2].Spec.Id, Is.EqualTo("corner-left-tight-12m"));
            Assert.That(restored.Props[0].Yaw, Is.EqualTo(90f));
            Assert.That(restored.Props[0].ConveyorSpeed, Is.EqualTo(6.5f));
            Assert.That(InGameTrackDraftStore.ContentRevision(restored), Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);

            var raceObject = new GameObject("Scenery settings race");
            try
            {
                var race = raceObject.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(restored, race);
                TrackConveyor belt = track.Root.GetComponentInChildren<TrackConveyor>();
                Assert.That(belt.GetComponent<BoxCollider>().isTrigger, Is.True);
                Assert.That(belt.GetComponent<BoxCollider>().enabled, Is.True);
                Assert.That(belt.BeltSpeed, Is.EqualTo(6.5f));
                Assert.That(Vector3.Dot(belt.Direction, Vector3.back), Is.GreaterThan(.999f));
                Transform road = track.Root.transform.Find("Roads/Road_001_straight-short");
                Assert.That(road.Find("Wall Left").GetComponent<MeshCollider>().enabled, Is.True);
                Assert.That(road.Find("Wall Right").GetComponent<MeshCollider>().enabled, Is.True);
                Physics.SyncTransforms();
                Vector3 across = road.position + Vector3.right * 4f + Vector3.up * .35f;
                int barrier = 1 << LayerMask.NameToLayer("TrackBarrier");
                Assert.That(Physics.Raycast(across, Vector3.forward, out RaycastHit left, 7f, barrier), Is.True);
                Assert.That(left.distance, Is.EqualTo(5.91f).Within(.05f));
                Assert.That(Physics.Raycast(across, Vector3.back, 7f, barrier), Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(raceObject); }
        }

        [Test]
        public void ConnectedBanksShareTheirRaisedEdgeAndEaseToFlatAfterReload()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            foreach (string id in new[] { "straight-banked-right", "corner-left-banked", "straight-long" })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, 12f, 12f,
                    TrackWidthAlignment.Centerline, id == "corner-left-banked", out error), Is.True, error);
            Assert.That(layout.TrySetWalls(3, TrackRoadWalls.Both), Is.True);
            Assert.That(layout.TrySetFinish(4, out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft loaded, out error), Is.True, error);
            Assert.That(loaded.Layout.Route[1].Exit, Is.EqualTo(loaded.Layout.Route[2].Entry));
            Assert.That(loaded.Layout.Route[2].Exit, Is.EqualTo(loaded.Layout.Route[3].Entry));
            Assert.That(InGameTrackRouteValidator.Validate(loaded), Is.Empty);

            var raceObject = new GameObject("Banked road test race");
            try
            {
                var race = raceObject.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(loaded, race);
                Transform roads = track.Root.transform.Find("Roads");
                MeshCollider straight = roads.Find("Road_001_straight-banked-right/Deck").GetComponent<MeshCollider>();
                MeshCollider corner = roads.Find("Road_002_corner-left-banked/Deck").GetComponent<MeshCollider>();
                float rise = 12f * Mathf.Tan(12f * Mathf.Deg2Rad);
                Physics.SyncTransforms();
                VerifyBank(straight, -rise, bankAtExit: true);
                VerifyBank(corner, -rise, bankAtExit: false);
                Vector3[] straightVertices = straight.sharedMesh.vertices;
                Vector3[] cornerVertices = corner.sharedMesh.vertices;
                int lastRow = straightVertices.Length / 2 - 9;
                for (int vertex = 0; vertex < 9; vertex++)
                    Assert.That(Vector3.Distance(straight.transform.TransformPoint(straightVertices[lastRow + vertex]),
                        corner.transform.TransformPoint(cornerVertices[vertex])), Is.LessThan(.005f));
                Assert.That(roads.Find("Road_002_corner-left-banked/Wall Left").GetComponent<MeshCollider>().enabled, Is.True);
                Assert.That(Mathf.Abs(track.Checkpoints[0].transform.right.y), Is.GreaterThan(.05f));

                void VerifyBank(MeshCollider collider, float expectedRise, bool bankAtExit)
                {
                    Vector3[] vertices = collider.sharedMesh.vertices;
                    const int row = 9;
                    int end = vertices.Length / 2 - row;
                    int midpoint = end / 2;
                    int flat = bankAtExit ? 0 : end;
                    int bank = bankAtExit ? end : 0;
                    int nearFlat = bankAtExit ? row : end - row;
                    Assert.That(vertices[flat + row - 1].y, Is.EqualTo(vertices[flat].y).Within(.001f));
                    Assert.That(vertices[bank + row - 1].y - vertices[bank].y, Is.EqualTo(expectedRise).Within(.02f));
                    Assert.That(Mathf.Abs(vertices[nearFlat + row - 1].y - vertices[nearFlat].y), Is.LessThan(.05f));
                    float left = vertices[midpoint].y;
                    float right = vertices[midpoint + row - 1].y;
                    Assert.That(right - left, Is.EqualTo(expectedRise).Within(.02f));
                    float low = Mathf.Min(left, right);
                    Assert.That(vertices[midpoint + 4].y - low, Is.EqualTo(Mathf.Abs(expectedRise) * .25f).Within(.02f));
                    Vector3 surface = collider.transform.TransformPoint(vertices[midpoint + 6]);
                    Assert.That(Physics.Raycast(surface + Vector3.up * 5f, Vector3.down, out RaycastHit hit,
                        7f, track.DrivableMask, QueryTriggerInteraction.Ignore), Is.True);
                    Assert.That(hit.collider, Is.SameAs(collider));
                    Assert.That(hit.point.y, Is.EqualTo(surface.y).Within(.02f));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(raceObject); }
        }

        [TestCase(12f, 7f, TrackWidthAlignment.Centerline)]
        [TestCase(12f, 7f, TrackWidthAlignment.LeftEdge)]
        [TestCase(12f, 7f, TrackWidthAlignment.RightEdge)]
        [TestCase(7f, 12f, TrackWidthAlignment.Centerline)]
        [TestCase(7f, 12f, TrackWidthAlignment.LeftEdge)]
        [TestCase(7f, 12f, TrackWidthAlignment.RightEdge)]
        public void BankedStraightAndTurnShareTheDrivingSurfaceAcrossAWidthChange(float beforeWidth, float afterWidth,
            TrackWidthAlignment alignment)
        {
            var draft = InGameTrackDraft.Create(roadWidth: beforeWidth, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TrySetStartLevel(2, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-banked-right", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("corner-left-banked", TrackRoadSurface.Standard, afterWidth, afterWidth, alignment,
                false, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, afterWidth, afterWidth,
                TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft loaded, out error), Is.True, error);

            var owner = new GameObject("Banked width seam test");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(loaded, race);
                Physics.SyncTransforms();
                Transform roads = track.Root.transform.Find("Roads");
                Collider before = roads.Find("Road_001_straight-banked-right/Deck").GetComponent<Collider>();
                Collider after = roads.Find("Road_002_corner-left-banked/Deck").GetComponent<Collider>();
                Transform socket = beforeWidth < afterWidth ? before.transform.parent.Find("Exit") :
                    after.transform.parent.Find("Entry");
                float sampleHeight = socket.position.y + 5f;
                foreach (float offset in new[] { -3f, -1.5f, 0f, 1.5f, 3f })
                {
                    Vector3 point = socket.position + socket.right * offset;
                    point.y = sampleHeight;
                    float approach = HitHeight(before, point - socket.forward * .02f);
                    float departure = HitHeight(after, point + socket.forward * .02f);
                    Assert.That(departure, Is.EqualTo(approach).Within(.015f), $"Lane offset {offset} m.");
                }
                float high = HitHeight(after, socket.position - socket.right * 3f + socket.forward * .02f + Vector3.up * 5f);
                float low = HitHeight(after, socket.position + socket.right * 3f + socket.forward * .02f + Vector3.up * 5f);
                Assert.That(high - low, Is.GreaterThan(.8f), "The joined cross-section must stay banked.");
                Assert.That(InGameTrackRouteValidator.TryBakePassableLine(loaded, out Vector3[][] line), Is.True);
                Vector3 seam = line[2][0];
                Assert.That(Vector3.Distance(line[1][^1], seam), Is.LessThan(.005f));
                Assert.That(HitHeight(after, seam + socket.forward * .02f + Vector3.up * 5f),
                    Is.EqualTo(seam.y + .11f).Within(.015f));
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }

            static float HitHeight(Collider deck, Vector3 position)
            {
                Assert.That(deck.Raycast(new Ray(position, Vector3.down), out RaycastHit hit, 7f), Is.True);
                return hit.point.y;
            }
        }

        [Test]
        public void SweeperSettingsRoundTripWithTheConveyorAndWallSettings()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-short", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySetWalls(2, TrackRoadWalls.Right), Is.True);
            Assert.That(layout.TrySetFinish(3, out error), Is.True, error);
            Assert.That(draft.TryAddProp("conveyor", 1, .25f, 0f, 0f, out error, 3.5f), Is.True, error);
            Assert.That(draft.TryAddProp("rotating-sweeper", 1, .65f, -.55f, 15f, out error,
                sweeperRpm: -35f), Is.True, error);
            Assert.That(draft.TryMoveProp(1, 1, .7f, -.55f, 45f, out error), Is.True, error);
            Assert.That(draft.TrySetSweeperRpm(1, 65f), Is.False);
            Assert.That(draft.TrySetSweeperRpm(1, 0f), Is.False);
            Assert.That(draft.TrySetSweeperRpm(1, -40f), Is.True);

            var store = new InGameTrackDraftStore();
            string json = InGameTrackDraftStore.EncodePortableJson(draft);
            Assert.That(store.TryReadPortableJson(json, out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(store.TryReadPortableJson(json.Replace("-40.0", "-75.0"), out _, out _), Is.False);
            Assert.That(restored.Layout.Route[1].Walls, Is.EqualTo(TrackRoadWalls.Right));
            Assert.That(restored.Props[0].ConveyorSpeed, Is.EqualTo(3.5f));
            Assert.That(restored.Props[1].SweeperRpm, Is.EqualTo(-40f));
            Assert.That(restored.Props[1].Yaw, Is.EqualTo(45f));
            Assert.That(InGameTrackDraftStore.ContentRevision(restored), Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);
        }

        [Test]
        public void JoinedWallsHaveNoEndFacesButOpenEndsStayCapped()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, 6f, 6f,
                TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TryAppend("corner-left-wide", TrackRoadSurface.Standard, 6f, 6f,
                TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, 8f, 8f,
                TrackWidthAlignment.LeftEdge, false, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            for (int id = 2; id <= 4; id++) Assert.That(layout.TrySetWalls(id, TrackRoadWalls.Both), Is.True);

            var owner = new GameObject("Wall seam race");
            try
            {
                var race = owner.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(draft, race);
                Physics.SyncTransforms();
                Transform roads = track.Root.transform.Find("Roads");
                foreach (int side in new[] { -1, 1 })
                {
                    AssertCap(1, side, entry: true, expected: true);
                    AssertCap(1, side, entry: false, expected: false);
                    AssertCap(2, side, entry: true, expected: false);
                    AssertCap(2, side, entry: false, expected: side == 1);
                    AssertCap(3, side, entry: true, expected: side == 1);
                    AssertCap(3, side, entry: false, expected: true);
                }

                void AssertCap(int roadIndex, int side, bool entry, bool expected)
                {
                    TrackPiecePlacement piece = layout.Route[roadIndex];
                    Transform road = roads.GetChild(roadIndex);
                    var wall = road.Find(side < 0 ? "Wall Left" : "Wall Right").GetComponent<MeshCollider>();
                    Vector3[] vertices = wall.sharedMesh.vertices;
                    int end = entry ? 0 : vertices.Length - 4;
                    Vector3 center = Center(end);
                    Vector3 direction = entry ? road.Find("Entry").forward : -road.Find("Exit").forward;
                    var alongWall = new Ray(center - direction * .04f, direction);
                    Assert.That(wall.Raycast(alongWall, out _, .08f), Is.EqualTo(expected),
                        $"Piece {piece.PieceId}, wall {side}, {(entry ? "entry" : "exit")}");
                    int next = end + (entry ? 4 : -4);
                    Vector3 across = wall.transform.TransformDirection(vertices[end + 1] - vertices[end]).normalized * side;
                    var intoWall = new Ray((center + Center(next)) * .5f - across * .3f, across);
                    Assert.That(wall.Raycast(intoWall, out _, .4f), Is.True, "Wall face beside the joint");

                    Vector3 Center(int row) => wall.transform.TransformPoint((vertices[row] + vertices[row + 2]) * .5f);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        [Test]
        public void WallsLeaveOpeningsAtTheWorkshopForkAndMerge()
        {
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad("7dccd51c7fd64d13b3e4b3810c426f7a", out InGameTrackDraft draft,
                out string error), Is.True, error);
            Assert.That(draft.Layout.TrySetWalls(7, TrackRoadWalls.Both), Is.True);
            Assert.That(draft.Layout.TrySetWalls(11, TrackRoadWalls.Both), Is.True);
            var raceObject = new GameObject("Wall openings race");
            try
            {
                var race = raceObject.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(draft.Layout.LapCount, draft.Layout.CheckpointCount,
                    draft.Layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(draft, race);
                Assert.That(TriangleCount("Road_006_straight-long", "Wall Left"),
                    Is.LessThan(TriangleCount("Road_006_straight-long", "Wall Right")));
                Assert.That(TriangleCount("Road_010_straight-long", "Wall Left"),
                    Is.LessThan(TriangleCount("Road_010_straight-long", "Wall Right")));

                int TriangleCount(string road, string wall)
                {
                    Transform section = track.Root.transform.Find($"Roads/{road}/{wall}");
                    return section != null ? section.GetComponent<MeshCollider>().sharedMesh.triangles.Length : 0;
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(raceObject); }
        }

        [Test]
        public void SnapToFinishSelectsTheMainRoadEndAndSurvivesReload()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySnapToFinish(out _), Is.False);
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out _), Is.False);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(layout.FinishPieceId, Is.EqualTo(layout.MainRoute[^1].PieceId));

            var store = new InGameTrackDraftStore();
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(draft),
                out InGameTrackDraft reloaded, out error), Is.True, error);
            Assert.That(reloaded.Layout.FinishPieceId, Is.EqualTo(layout.FinishPieceId));
            Assert.That(InGameTrackRouteValidator.Validate(reloaded), Is.Empty);
        }

        [Test]
        public void TeeterBridgeLeavesTheAutomaticGateAndRecoveryClearOnALongStraight()
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f);
            for (int i = 0; i < 5; i++)
                Assert.That(draft.Layout.TryAppend("straight-long", TrackRoadSurface.Standard, out string error), Is.True, error);
            Assert.That(draft.Layout.IsLegacyCheckpoints, Is.True);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.TeeterBridgeId, 1, .245f, 0f, 0f, out string propError),
                Is.True, propError);
            Assert.That(InGameTrackRouteValidator.GetPropIssue(draft, 0), Is.Null);
            Assert.That(draft.TryMoveProp(0, 1, .5f, 0f, 0f, out propError), Is.True, propError);
            Assert.That(InGameTrackRouteValidator.GetPropIssue(draft, 0), Does.Contain("recovery"));
            Assert.That(draft.TryMoveProp(0, 1, .245f, .2f, 0f, out propError), Is.True, propError);
            Assert.That(InGameTrackRouteValidator.GetPropIssue(draft, 0), Does.Contain("Center"));
        }

        [Test]
        public void NarrowBridgeCanCrossANineMeterRoadAtOneLevelOfClearance()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            foreach ((string id, int width) in new[]
            {
                ("straight-long", 9), ("ramp-up", 9), ("corner-left-wide", 4), ("straight-long", 4),
                ("corner-left-wide", 4), ("straight-long", 4), ("straight-long", 4), ("corner-left-wide", 4),
                ("straight-long", 4), ("bridge-straight", 4), ("bridge-straight", 4), ("straight-short", 4)
            })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, width, width,
                    TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TrySetFinish(layout.MainRoute[^1].PieceId, out error), Is.True, error);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);

            var raceObject = new GameObject("Bridge clearance test race");
            try
            {
                var race = raceObject.AddComponent<Core.RaceManager>();
                Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
                using var track = InGameTrackRuntimeBuilder.Build(draft, race);
                int supports = 0;
                foreach (BoxCollider collider in track.Root.GetComponentsInChildren<BoxCollider>())
                {
                    if (!collider.name.StartsWith("BridgeSupport_", StringComparison.Ordinal)) continue;
                    Assert.That(collider.enabled, Is.True);
                    Assert.That(Mathf.Abs(collider.transform.position.z), Is.GreaterThan(5.2f),
                        "A collidable post must stand outside the 9 m road and its edge clearance.");
                    supports++;
                }
                Assert.That(supports, Is.EqualTo(4), "The two straight spans can move their posts to clear stations.");
            }
            finally { UnityEngine.Object.DestroyImmediate(raceObject); }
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
