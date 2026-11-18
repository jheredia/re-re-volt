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
        public IEnumerator SavedWideDraftSupportsHumanDrivingRecoveryAndOrderedBotLaps()
        {
            InGameTrackDraft draft = SaveAndReloadWideLoop();
            RaceManager race = CreateRace(draft);
            runtime = InGameTrackRuntimeBuilder.Build(draft, race, root.transform);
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
            Assert.That(race.ConfigureRace(3, draft.Layout.Route.Count), Is.True);
            return race;
        }
    }
}
