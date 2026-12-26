using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AI;
using Core;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Users;
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    /// <summary>Exercises a saved in-game draft through its real local runtime and race authority.</summary>
    public sealed class InGameTrackLocalDriveIntegrationTests : InputTestFixture
    {
        private GameObject root;
        private ITrackRuntime runtime;
        private string storageDirectory;

        public override void Setup()
        {
            base.Setup();
            Time.timeScale = 1f;
            storageDirectory = Path.Combine(Path.GetTempPath(),
                "rc-local-track-playmode-" + Guid.NewGuid().ToString("N"));
        }

        public override void TearDown()
        {
            Time.timeScale = 1f;
            runtime?.Dispose();
            runtime = null;
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            root = null;
            if (Directory.Exists(storageDirectory)) Directory.Delete(storageDirectory, true);
            Assert.That(InputUser.all.Count, Is.Zero);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator SavedWideDraftBuildsSupportedGridCheckpointsPropsAndPickups()
        {
            InGameTrackDraft draft = SaveAndReloadWideLoop();
            RaceManager race = CreateRace(draft);
            runtime = InGameTrackRuntimeBuilder.Build(draft, race, root.transform);
            Physics.SyncTransforms();

            Assert.That(runtime.Grid, Has.Length.EqualTo(4));
            Assert.That(runtime.Checkpoints, Has.Length.EqualTo(draft.Layout.Route.Count));
            Assert.That(runtime.PickupPositions, Has.Count.EqualTo(4));
            Assert.That(runtime.Root.transform.Find("Prop_cardboard-crate"), Is.Not.Null);
            Assert.That(runtime.Root.transform.Find("Prop_cardboard-crate")
                .GetComponent<Collider>().enabled, Is.True);
            for (int i = 0; i < runtime.Grid.Length; i++)
                Assert.That(Physics.Raycast(runtime.Grid[i].position + Vector3.up * 2f,
                    Vector3.down, out _, 5f, runtime.DrivableMask,
                    QueryTriggerInteraction.Ignore), Is.True, $"Grid {i + 1} lacks drivable road.");
            for (int i = 0; i < runtime.PickupPositions.Count; i++)
                Assert.That(Physics.Raycast(runtime.PickupPositions[i] + Vector3.up * 3f,
                    Vector3.down, out _, 6f, runtime.DrivableMask,
                    QueryTriggerInteraction.Ignore), Is.True, $"Pickup {i + 1} lacks road.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator SavedWideDraftSupportsHumanDrivingRecoveryAndOrderedBotLaps() => DriveSavedDraft(false);

        [UnityTest]
        public IEnumerator SavedWideDraftSupportsHumanDrivingRecoveryAndOrderedReverseBotLaps() => DriveSavedDraft(true);

        private IEnumerator DriveSavedDraft(bool reversed)
        {
            InGameTrackDraft draft = SaveAndReloadWideLoop();
            RaceManager race = CreateRace(draft);
            runtime = InGameTrackRuntimeBuilder.Build(draft, race, root.transform, reversed: reversed);
            VehicleManager humans = root.AddComponent<VehicleManager>();
            Assert.That(humans.Configure(race, runtime.Grid), Is.True);
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Assert.That(humans.TryJoinKeyboard(keyboard, out LocalPlayer human), Is.True);
            human.Recovery.ConfigureGroundMask(runtime.DrivableMask);
            AIManager ai = root.AddComponent<AIManager>();
            Assert.That(ai.Configure(race, humans, runtime.Grid, runtime.Checkpoints,
                runtime.DrivableMask), Is.True);
            Assert.That(ai.TrySetSelectedBotCount(1), Is.True);
            Assert.That(ai.PrepareRaceRoster(), Is.True, ai.LastRosterError);
            AIDriverController bot = ai.Drivers[0];
            root.AddComponent<LocalRaceSpectator>().Configure(race, humans, ai);
            Assert.That(bot.Vehicle.SelectedHandlingModel,
                Is.EqualTo(human.Vehicle.SelectedHandlingModel));
            var accepted = new List<int>(race.CheckpointCount * race.TotalLaps);
            race.RacerProgressChanged += racer =>
            {
                if (ReferenceEquals(racer, bot.Racer)) accepted.Add(racer.LastCheckpointIndex);
            };

            Physics.SyncTransforms();
            Assert.That(race.StartRace(), Is.True);
            float startDeadline = Time.realtimeSinceStartup + 5f;
            while (!race.RaceRunning && Time.realtimeSinceStartup < startDeadline) yield return null;
            Assert.That(race.RaceRunning, Is.True);

            Vector3 humanStart = human.Vehicle.GetComponent<Rigidbody>().position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            float driveDeadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < driveDeadline)
                yield return new WaitForFixedUpdate();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(Vector3.Distance(human.Vehicle.GetComponent<Rigidbody>().position,
                humanStart), Is.GreaterThan(.5f), "The local player must drive on the generated road.");

            // Park the human clear of the route so this measures the bot's own physical crossings.
            human.Vehicle.Teleport(new Pose(new Vector3(500f, 2f, 500f), Quaternion.identity));
            Physics.SyncTransforms();
            int humanGuard = race.TotalLaps * race.CheckpointCount + 1;
            while (!human.Racer.IsFinished && humanGuard-- > 0)
                Assert.That(race.ReportCheckpoint(human.Racer.RacerId,
                    human.Racer.NextCheckpointIndex), Is.True);
            Assert.That(human.Recovery.TryRecover(), Is.False,
                "A finished car must stay clear of the live route when it falls below the track.");
            Assert.That(human.ChaseCamera.FollowTarget, Is.EqualTo(bot.transform),
                "A finished local player keeps their own viewport and follows an unfinished bot.");

            bot.Vehicle.Teleport(new Pose(new Vector3(-500f, 3f, -500f), Quaternion.identity));
            Physics.SyncTransforms();
            float recoveryDeadline = Time.realtimeSinceStartup + 5f;
            while (bot.RecoveryCount == 0 && Time.realtimeSinceStartup < recoveryDeadline)
                yield return new WaitForFixedUpdate();
            Assert.That(bot.RecoveryCount, Is.GreaterThanOrEqualTo(1),
                "The generated course must provide a usable recovery pose.");

            const float lapBudgetSeconds = 90f;
            float finishDeadline = Time.realtimeSinceStartup + lapBudgetSeconds;
            while (!bot.Racer.IsFinished && Time.realtimeSinceStartup < finishDeadline)
                yield return new WaitForFixedUpdate();
            Assert.That(bot.Racer.IsFinished, Is.True,
                $"Generated-track bot timed out: lap={bot.Racer.CurrentLap}/{race.TotalLaps}, " +
                $"next={bot.Racer.NextCheckpointIndex}, crossings={accepted.Count}, " +
                $"speed={bot.Vehicle.CurrentSpeed:0.0}km/h, recoveries={bot.RecoveryCount}, " +
                $"position={bot.transform.position}.");
            Assert.That(accepted, Has.Count.EqualTo(race.TotalLaps * race.CheckpointCount));
            for (int i = 0; i < accepted.Count; i++)
                Assert.That(accepted[i], Is.EqualTo(i % race.CheckpointCount),
                    $"Generated-track bot skipped crossing {i}.");
            Assert.That(race.CurrentState, Is.EqualTo(RaceManager.RaceState.Finished));
            race.ResetRace();
            Assert.That(human.ChaseCamera.FollowTarget, Is.EqualTo(human.Vehicle.transform),
                "Lobby return restores the player's own chase target.");
        }

        [UnityTest]
        public IEnumerator UpperWorkshopSprintBuildsTwoSignsAndRecordsOnePhysicalSharedSplit()
        {
            string path = Path.Combine(Application.dataPath, "..", "docs", "examples",
                "7dccd51c7fd64d13b3e4b3810c426f7a.json");
            var store = new InGameTrackDraftStore(storageDirectory: storageDirectory);
            Assert.That(store.TryImportFile(path, out InGameTrackDraft draft, out string error), Is.True, error);
            RaceManager race = CreateRace(draft);
            runtime = InGameTrackRuntimeBuilder.Build(draft, race, root.transform);
            Assert.That(runtime.Root.transform.Find("Prop_direction-sign-left"), Is.Not.Null);
            Assert.That(runtime.Root.transform.Find("Prop_direction-sign-straight"), Is.Not.Null);
            TrackTimingSplit[] splits = runtime.Root.GetComponentsInChildren<TrackTimingSplit>();
            Assert.That(splits, Has.Length.EqualTo(1));
            TrackTimingSplit split = splits[0];
            Assert.That(split.NextCheckpointIndex, Is.EqualTo(1));

            var car = new GameObject("Timing probe");
            car.transform.SetParent(root.transform);
            var body = car.AddComponent<Rigidbody>();
            body.useGravity = false;
            car.AddComponent<SphereCollider>().radius = .2f;
            RacerState driver = race.RegisterRacer("probe", car, "Driver", true, 0);
            Vector3 forward = split.transform.forward;
            body.position = split.transform.position + forward * 1.5f;
            Physics.SyncTransforms();
            Assert.That(race.StartRace(), Is.True);
            yield return null;
            Assert.That(race.RaceRunning, Is.True);
            Assert.That(race.ReportCheckpoint("probe", 0), Is.True);

            body.linearVelocity = -forward * 15f;
            for (int frame = 0; frame < 10; frame++) yield return new WaitForFixedUpdate();
            Assert.That(driver.TimingSplitLap, Is.Zero, "Reverse crossings must be ignored.");
            body.linearVelocity = forward * 15f;
            for (int frame = 0; frame < 12 && driver.TimingSplitLap == 0; frame++)
                yield return new WaitForFixedUpdate();

            Assert.That(driver.TimingSplitLap, Is.EqualTo(1));
            Assert.That(driver.TimingSplitSeconds, Is.GreaterThan(0f));
            Assert.That(driver.NextCheckpointIndex, Is.EqualTo(1));
            Assert.That(driver.IsFinished, Is.False);
            Assert.That(race.ReportCheckpoint("probe", 1), Is.True);
            Assert.That(race.ReportCheckpoint("probe", 2), Is.True);
            Assert.That(driver.IsFinished, Is.True);
        }

        [UnityTest]
        public IEnumerator SprintStandingsUpdateDuringADriveAndRecoveryReseedsFromTheRoad()
        {
            string examples = Path.Combine(Application.dataPath, "..", "docs", "examples");
            var store = new InGameTrackDraftStore(storageDirectory: examples);
            Assert.That(store.TryLoad("7dccd51c7fd64d13b3e4b3810c426f7a",
                out InGameTrackDraft draft, out string error), Is.True, error);
            RaceManager race = CreateRace(draft);
            runtime = InGameTrackRuntimeBuilder.Build(draft, race, root.transform);
            Assert.That(runtime.Root.GetComponent<TrackProgressGuide>(), Is.Not.Null);
            race.ConfigureTrackProgress(runtime.Root);

            GameObject wideCar = new("Wide road racer");
            GameObject ledgeCar = new("Ledge racer");
            wideCar.transform.SetParent(root.transform);
            ledgeCar.transform.SetParent(root.transform);
            RaceCheckpoint forkGate = runtime.Checkpoints[0];
            wideCar.transform.position = ledgeCar.transform.position = forkGate.RecoveryPose.position;
            RacerState wide = race.RegisterRacer("wide", wideCar, "Wide", true, 0);
            RacerState ledge = race.RegisterRacer("ledge", ledgeCar, "Ledge", true, 1);
            Assert.That(race.StartRace(), Is.True);
            Assert.That(race.ReportCheckpoint(wide.RacerId, 0), Is.True);
            Assert.That(race.ReportCheckpoint(ledge.RacerId, 1), Is.False);
            Assert.That(race.ReportCheckpoint(ledge.RacerId, 0), Is.True);

            TrackPiecePlacement top = draft.Layout.Route[4];
            Vector3 raised = DeckCenter(top);
            ledgeCar.transform.position = raised;
            race.ReportRecovery(ledgeCar, raised);
            wideCar.transform.position = DeckCenter(draft.Layout.Route[6]);
            race.ReportRecovery(wideCar, wideCar.transform.position);
            yield return new WaitForFixedUpdate();
            Assert.That(ledge.CurrentPosition, Is.EqualTo(1));

            // Drive through the main-road pieces. The ranking changes before the routes rejoin.
            for (int id = 7; id <= 11; id++)
            {
                TrackPiecePlacement piece = draft.Layout.Route[id - 1];
                for (int step = 0; step < 4; step++)
                {
                    wideCar.transform.position = Vector3.Lerp(DeckPoint(piece.Entry), DeckPoint(piece.Exit), step * .25f);
                    yield return new WaitForFixedUpdate();
                }
            }
            Assert.That(wide.CurrentPosition, Is.EqualTo(1));
            Assert.That(wide.NextCheckpointIndex, Is.EqualTo(1));
            Assert.That(ledge.NextCheckpointIndex, Is.EqualTo(1));

            wideCar.transform.position = forkGate.RecoveryPose.position;
            race.ReportRecovery(wideCar, wideCar.transform.position);
            Assert.That(wide.SegmentProgress, Is.Zero);
            Assert.That(ledge.CurrentPosition, Is.EqualTo(1));
            Assert.That(wide.NextCheckpointIndex, Is.EqualTo(1));
            race.ResetRace();
            Assert.That(wide.SegmentProgress, Is.Zero);
            Assert.That(ledge.SegmentProgress, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ConfidentBotCommitsToRaisedBranchAndDrivesThroughSharedGates()
            => DriveSprintWithBot(AIBranchTemperament.Confident, 25f, 3, true);

        [UnityTest]
        public IEnumerator CautiousBotUsesMainRoadWithSameSeedAndApproach()
            => DriveSprintWithBot(AIBranchTemperament.Cautious, 25f, 7, true);

        [UnityTest]
        public IEnumerator ConfidentBotUsesMainRoadWhenApproachIsTooFast()
            => DriveSprintWithBot(AIBranchTemperament.Confident, 67f, 7, false);

        [UnityTest]
        public IEnumerator AnotherSeedCanKeepAConfidentBotOnTheMainRoad()
            => DriveSprintWithBot(AIBranchTemperament.Confident, 25f, 7, false, 1);

        private IEnumerator DriveSprintWithBot(AIBranchTemperament temperament, float speedKph,
            int expectedExit, bool driveToFinish, ulong seed = 6)
        {
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad("7dccd51c7fd64d13b3e4b3810c426f7a",
                out InGameTrackDraft draft, out string error), Is.True, error);
            RaceManager race = CreateRace(draft);
            runtime = InGameTrackRuntimeBuilder.Build(draft, race, root.transform);
            race.ConfigureTrackProgress(runtime.Root);
            VehicleRecovery.ConfigureTrackFallRecovery(race, runtime);
            Assert.That(runtime.Root.GetComponent<AIBranchCourse>(), Is.Not.Null);
            foreach (RaceCheckpoint gate in runtime.Checkpoints)
                Assert.That(gate.GetComponent<AIBakedRacingLine>().Count, Is.GreaterThan(1));

            var approach = new Pose(new Vector3(24f, 4.22f, 1f), Quaternion.LookRotation(Vector3.right));
            GameObject car = PrototypeVehicleFactory.Create(approach);
            car.transform.SetParent(root.transform);
            var recovery = car.AddComponent<VehicleRecovery>();
            recovery.Initialize(approach, race);
            recovery.ConfigureGroundMask(runtime.DrivableMask);
            RacerState racer = race.RegisterRacer("branch-probe", car, "Branch probe", false);
            var driver = car.AddComponent<AIDriverController>();
            Transform[] gates = Array.ConvertAll(runtime.Checkpoints, gate => gate.transform);
            driver.Initialize(race, racer, gates, recovery, runtime.DrivableMask, 0f, temperament, seed);
            var accepted = new List<int>();
            race.RacerProgressChanged += state => accepted.Add(state.LastCheckpointIndex);
            Physics.SyncTransforms();
            Assert.That(race.StartRace(), Is.True);

            var body = car.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.right * (speedKph / 3.6f);
            driver.Tick(Time.fixedDeltaTime);
            Assert.That(driver.TryGetForkChoice(2, out int chosenExit), Is.True);
            Assert.That(chosenExit, Is.EqualTo(expectedExit));
            driver.Tick(Time.fixedDeltaTime);
            Assert.That(driver.ForkDecisionCount, Is.EqualTo(1));
            if (!driveToFinish) yield break;

            // A successful recovery for the same lap preserves the committed exit even at a different speed.
            Assert.That(recovery.TryRecover(), Is.True);
            bool sawRaisedRoad = false;
            float deadline = Time.realtimeSinceStartup + 27f;
            while (!racer.IsFinished && Time.realtimeSinceStartup < deadline)
            {
                driver.Tick(Time.fixedDeltaTime);
                Vector3 position = car.transform.position;
                sawRaisedRoad |= position.x > 66f && position.x < 79f && position.y > 7.25f && position.z > 9f;
                yield return new WaitForFixedUpdate();
            }
            Assert.That(racer.IsFinished, Is.True, $"Bot exited onto piece {chosenExit}, next gate {racer.NextCheckpointIndex}, " +
                $"at {car.transform.position}, with {driver.RecoveryCount} recoveries.");
            Assert.That(accepted, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(racer.TimingSplitLap, Is.EqualTo(1));
            Assert.That(sawRaisedRoad, Is.EqualTo(expectedExit == 3));
            Assert.That(driver.ForkDecisionCount, Is.EqualTo(1));
            Assert.That(driver.TryGetForkChoice(2, out int finishChoice) && finishChoice == chosenExit, Is.True);
        }

        [UnityTest]
        public IEnumerator OrbitPicksAndSavesSceneryOnTheVisibleDeckOfAnUnfinishedTrack()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create("Stacked scenery", roadWidth: 7f, advanced: true);
            foreach (string road in new[] { "ramp-up", "ramp-up", "corner-left-tight", "corner-left-tight",
                         "straight-long", "straight-long", "corner-left-tight", "straight-short" })
                Assert.That(draft.Layout.TryAppend(road, TrackRoadSurface.Standard, out string issue), Is.True, issue);
            Assert.That(draft.Layout.HasFinish, Is.False);
            Assert.That(draft.TryAddProp("direction-sign-left", 0, .75f, 0f, 0f, out string error), Is.True, error);
            Assert.That(draft.TryAddProp("direction-sign-right", 8, .5f, 0f, 0f, out error), Is.True, error);

            Type orbitType = typeof(InGameTrackDraft).Assembly.GetType("Presentation.InGameTrackOrbit", true);
            using var orbit = (IDisposable)Activator.CreateInstance(orbitType, true);
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            Invoke("Rebuild", draft, true);
            var camera = (Camera)orbitType.GetField("camera", instance).GetValue(orbit);
            Vector3 stage = (Vector3)orbitType.GetField("Stage", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            camera.transform.SetPositionAndRotation(stage + new Vector3(12f, 45f, 0f),
                Quaternion.LookRotation(Vector3.down, Vector3.forward));

            (int upper, float u, _) = PickRoad();
            Assert.That(upper, Is.EqualTo(8));
            Assert.That(u, Is.EqualTo(.5f).Within(.03f));
            Assert.That((int)Invoke("PickProp", new Vector2(.5f, .5f)), Is.EqualTo(1));
            Assert.That((int)Invoke("PickProp", new Vector2(.516f, .5f)), Is.EqualTo(1),
                "A small screen-space offset must still select the visible prop.");

            root = new GameObject("Scenery placement commands");
            var editor = root.AddComponent<InGameTrackEditorController>();
            var store = new InGameTrackDraftStore(storageDirectory: storageDirectory);
            SetEditorField("draft", draft);
            SetEditorField("store", store);
            SetEditorField("orbit", orbit);
            SetEditorField("inspectedPropIndex", 1);
            SetEditorField("movingProp", true);
            SetEditorField("propYaw", 30f);
            EditorCommand("SetMapLevel", 0);
            Assert.That(EditorField("inspectedPropIndex").GetValue(editor), Is.EqualTo(1),
                "Changing decks must keep the prop being moved selected.");
            Invoke("SetLevel", 0);
            (int lower, float lowerU, float lowerV) = PickRoad();
            Assert.That(lower, Is.EqualTo(0));
            Assert.That((int)Invoke("PickProp", new Vector2(.5f, .5f)), Is.EqualTo(0));

            EditorCommand("CommitPropAnchor", lower, lowerU, lowerV);
            Assert.That(CurrentDraft().Props[1].RoutePiece, Is.EqualTo(0));
            EditorCommand("Undo");
            Assert.That(CurrentDraft().Props[1].RoutePiece, Is.EqualTo(8));
            EditorCommand("Redo");
            Assert.That(store.TrySave(CurrentDraft(), out error), Is.True, error);
            Assert.That(store.TryLoad(draft.LocalId, out InGameTrackDraft reloaded, out error), Is.True, error);
            Assert.That(reloaded.Props[1].RoutePiece, Is.EqualTo(0));
            Assert.That(reloaded.Props[1].Yaw, Is.EqualTo(30f));
            yield break;

            object Invoke(string method, params object[] arguments) =>
                orbitType.GetMethod(method, instance).Invoke(orbit, arguments);

            FieldInfo EditorField(string name) => typeof(InGameTrackEditorController).GetField(name, instance);
            void SetEditorField(string name, object value) => EditorField(name).SetValue(editor, value);
            InGameTrackDraft CurrentDraft() => (InGameTrackDraft)EditorField("draft").GetValue(editor);
            void EditorCommand(string method, params object[] arguments) =>
                typeof(InGameTrackEditorController).GetMethod(method, instance).Invoke(editor, arguments);

            (int index, float longitudinal, float lateral) PickRoad()
            {
                object[] arguments = { new Vector2(.5f, .5f), 0, 0f, 0f };
                Assert.That((bool)Invoke("PickRoad", arguments), Is.True, "The viewport ray must hit a road deck.");
                return ((int)arguments[1], (float)arguments[2], (float)arguments[3]);
            }
        }

        private static Vector3 DeckCenter(TrackPiecePlacement piece) =>
            (DeckPoint(piece.Entry) + DeckPoint(piece.Exit)) * .5f;

        private static Vector3 DeckPoint(TrackSocket socket) =>
            new(socket.GridX * InGameTrackRuntimeBuilder.CellSize,
                .71f + socket.Level * InGameTrackRuntimeBuilder.LevelHeight,
                socket.GridZ * InGameTrackRuntimeBuilder.CellSize);

        private InGameTrackDraft SaveAndReloadWideLoop()
        {
            InGameTrackDraft draft = InGameTrackDraft.Create("Wide Club Test");
            string[] pieces =
            {
                "straight-short", "corner-left-wide", "straight-long", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "corner-left-wide"
            };
            foreach (string piece in pieces)
                Assert.That(draft.Layout.TryAppend(piece, TrackRoadSurface.Standard,
                    out string error), Is.True, piece + ": " + error);
            Assert.That(draft.Layout.TryAppend(InGameTrackKit.CloseId,
                TrackRoadSurface.Standard, out string closeError), Is.True, closeError);
            Assert.That(draft.TryAddProp("cardboard-crate", 3, .5f, 0f, 0f,
                out string propError), Is.True, propError);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty,
                "The default-width saved draft must be physically valid before building.");
            var store = new InGameTrackDraftStore(storageDirectory: storageDirectory);
            Assert.That(store.TrySave(draft, out string saveError), Is.True, saveError);
            Assert.That(store.TryLoad(draft.LocalId, out InGameTrackDraft reloaded,
                out string loadError), Is.True, loadError);
            Assert.That(reloaded.RoadWidth, Is.EqualTo(InGameTrackDraft.WideRoadWidth));
            Assert.That(reloaded.Props, Has.Count.EqualTo(1));
            return reloaded;
        }

        private RaceManager CreateRace(InGameTrackDraft draft)
        {
            root = new GameObject("InGameTrackLocalDriveTest");
            RaceManager race = root.AddComponent<RaceManager>();
            typeof(RaceManager).GetField("countdownTime", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(race, 0f);
            Assert.That(race.ConfigureRace(draft.Layout.LapCount, draft.Layout.CheckpointCount, draft.Layout.RaceFormat), Is.True);
            return race;
        }
    }
}
