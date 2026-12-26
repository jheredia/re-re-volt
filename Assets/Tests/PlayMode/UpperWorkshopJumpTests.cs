using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AI;
using Core;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using Vehicle;
using Object = UnityEngine.Object;

namespace Tests.PlayMode
{
    public sealed class UpperWorkshopJumpTests
    {
        private const string TrackId = "upper-workshop-sprint";
        private const string RacerId = "jump-probe";
        private GameObject root;
        private ITrackRuntime track;
        private RaceManager race;
        private AIDriverController bot;
        private AIBranchCourse.Jump jump;

        [UnityTest]
        public IEnumerator PortableShortcutLandsAndCrossesTheSharedSplitInOrder()
        {
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad("584341d731a84e92aee37644360c7b13", out InGameTrackDraft draft, out string error), Is.True, error);
            BuildPortable(draft);
            SpawnBot(AIBranchTemperament.Confident);
            var accepted = new List<int>();
            race.RacerProgressChanged += racer => accepted.Add(racer.LastCheckpointIndex);
            Assert.That(race.StartRace(), Is.True);
            var wheels = bot.GetComponentsInChildren<WheelCollider>();
            bool crossed = false, landed = false;
            int ticks = 0;
            var trace = new List<string>();
            float deadline = Time.realtimeSinceStartup + 24f;
            while (!bot.Racer.IsFinished && Time.realtimeSinceStartup < deadline)
            {
                bot.Tick(Time.fixedDeltaTime);
                Vector3 position = bot.transform.position;
                bool grounded = wheels.Any(wheel => wheel.isGrounded);
                crossed |= Mathf.Abs(position.z - 1f) < 2f && position.y > 7f && !grounded;
                landed |= crossed && grounded && position.z < -5f && position.y > 3.9f;
                if (ticks++ % 12 == 0)
                    trace.Add($"{position}, grounded={grounded}, recoveries={bot.RecoveryCount}, gate={bot.Racer.LastCheckpointIndex}");
                yield return new WaitForFixedUpdate();
            }
            Assert.That(bot.TryGetForkChoice(2, out int selected) && selected == jump.EntryPieceId, Is.True);
            Assert.That(crossed && landed, Is.True, "The bot must physically cross the open span and land on the opposite deck.");
            Assert.That(bot.Racer.IsFinished, Is.True, string.Join("\n", trace));
            Assert.That(bot.RecoveryCount, Is.Zero);
            Assert.That(accepted, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(bot.Racer.TimingSplitLap, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator MissingThePortableGapUsesTheLastRecordedRecoveryPose()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            Assert.That(draft.Layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(draft.Layout.TryAppend("gap-jump-medium", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(draft.Layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(draft.Layout.TrySnapToFinish(out error), Is.True, error);
            BuildPortable(draft);
            Vector3 forward = Vector3.ProjectOnPlane(jump.Takeoff.forward, Vector3.up).normalized;
            var runup = new Pose(jump.Takeoff.position - forward * 1.55f + Vector3.up * .12f, Quaternion.LookRotation(forward));
            GameObject car = PrototypeVehicleFactory.Create(runup);
            car.transform.SetParent(root.transform, true);
            var recovery = car.AddComponent<VehicleRecovery>();
            var gridPose = new Pose(track.Grid[0].position, track.Grid[0].rotation);
            recovery.Initialize(gridPose, race);
            recovery.ConfigureGroundMask(track.DrivableMask);
            var markedRecovery = new Pose(gridPose.position + forward * 2f, gridPose.rotation);
            recovery.RecordCheckpoint(markedRecovery);
            var racer = race.RegisterRacer("underspeed", car, "Underspeed probe", true, 0);
            Assert.That(racer, Is.Not.Null);
            bool restored = false;
            recovery.Recovered += () => restored = true;
            Assert.That(race.StartRace(), Is.True);
            car.GetComponent<Rigidbody>().linearVelocity = forward * 4.8f + Vector3.up * 1.1f;
            Physics.SyncTransforms();
            for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
            Vector3 belowCourse = Vector3.Lerp(jump.Takeoff.position, jump.Landing.position, .45f) - Vector3.up * 20f;
            car.GetComponent<VehicleController>().Teleport(new Pose(belowCourse, Quaternion.LookRotation(forward)));
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!restored && Time.realtimeSinceStartup < deadline)
                yield return new WaitForFixedUpdate();
            Assert.That(restored, Is.True);
            Assert.That(Vector3.Distance(car.transform.position, markedRecovery.position), Is.LessThan(1.25f));
            Assert.That(racer.NextCheckpointIndex, Is.Zero);
        }

        [UnityTest]
        public IEnumerator LandingPastTheRampKeepsTheHumanOnTheReceivingRoad()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            Assert.That(draft.Layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(draft.Layout.TryAppend("gap-jump-medium", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(draft.Layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(draft.Layout.TrySnapToFinish(out error), Is.True, error);
            BuildPortable(draft);
            Vector3 forward = Vector3.ProjectOnPlane(jump.Takeoff.forward, Vector3.up).normalized;
            Quaternion heading = Quaternion.LookRotation(forward);
            var recoveryGate = track.Root.GetComponentInChildren<TrackJumpRecovery>();
            var gate = recoveryGate.GetComponent<BoxCollider>();
            GameObject car = PrototypeVehicleFactory.Create(new Pose(
                gate.bounds.center - forward * 3f + Vector3.up * .15f, heading));
            car.transform.SetParent(root.transform, true);
            var recovery = car.AddComponent<VehicleRecovery>();
            recovery.Initialize(new Pose(track.Grid[0].position, track.Grid[0].rotation), race);
            recovery.ConfigureGroundMask(track.DrivableMask);
            Assert.That(race.RegisterRacer("long-landing", car, "Long landing probe", true, 0), Is.Not.Null);
            int resets = 0;
            recovery.Recovered += () => resets++;
            Assert.That(race.StartRace(), Is.True);
            car.GetComponent<Rigidbody>().linearVelocity = forward * 18f;
            Physics.SyncTransforms();
            var attempts = (System.Collections.IDictionary)typeof(TrackJumpRecovery)
                .GetField("attempts", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(recoveryGate);
            for (int i = 0; i < 12 && attempts.Count == 0; i++) yield return new WaitForFixedUpdate();
            Assert.That(attempts.Count, Is.EqualTo(1), "The authoritative takeoff trigger must be armed first.");

            var deck = track.Root.transform.Find("Roads/Road_002_straight-long/Deck").GetComponent<Collider>();
            Vector3 roadCenter = deck.bounds.center;
            car.GetComponent<VehicleController>().Teleport(new Pose(roadCenter + Vector3.up * .95f, heading));
            for (int i = 0; i < 35; i++) yield return new WaitForFixedUpdate();
            Assert.That(car.GetComponentsInChildren<WheelCollider>().Any(wheel =>
                wheel.GetGroundHit(out WheelHit hit) && hit.collider == deck), Is.True);
            Assert.That(attempts.Count, Is.Zero);
            Assert.That(resets, Is.Zero);
        }

        private void BuildPortable(InGameTrackDraft draft)
        {
            root = new GameObject("Track Lab gap jump test");
            race = root.AddComponent<RaceManager>();
            race.ControlsGlobalGameState = false;
            typeof(RaceManager).GetField("countdownTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(race, 0f);
            Assert.That(race.ConfigureRace(draft.Layout.LapCount, draft.Layout.CheckpointCount, draft.Layout.RaceFormat), Is.True);
            track = InGameTrackRuntimeBuilder.Build(draft, race, root.transform);
            jump = track.Root.GetComponent<AIBranchCourse>().Jumps.Single();
            race.ConfigureTrackProgress(track.Root);
            VehicleRecovery.ConfigureTrackFallRecovery(race, track);
        }

        [UnityTest]
        public IEnumerator ConfidentBotLandsCrossoverAndBeatsTheWideRouteInCheckpointOrder()
        {
            yield return LoadTrack();
            Vector3 crossing = Vector3.Lerp(jump.Takeoff.position, jump.Landing.position, .45f);
            Assert.That(Physics.Raycast(crossing + Vector3.up * 2f, Vector3.down, out RaycastHit below,
                12f, track.DrivableMask, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(below.point.y, Is.InRange(3.5f, 4f), "The middle road runs under the open gap.");
            SpawnBot(AIBranchTemperament.Confident);
            var accepted = new List<int>();
            race.RacerProgressChanged += racer => accepted.Add(racer.LastCheckpointIndex);
            Assert.That(race.StartRace(), Is.True);
            var wheels = bot.GetComponentsInChildren<WheelCollider>();
            bool crossedAboveMain = false;
            bool landedAcrossMain = false;
            int ticks = 0;
            var trace = new List<string>();
            float deadline = Time.realtimeSinceStartup + 25f;
            while (!bot.Racer.IsFinished && Time.realtimeSinceStartup < deadline)
            {
                bot.Tick(Time.fixedDeltaTime);
                Vector3 position = bot.transform.position;
                bool grounded = wheels.Any(wheel => wheel.isGrounded);
                crossedAboveMain |= Mathf.Abs(position.z - 1f) < 2f && position.y > 7f && !grounded;
                landedAcrossMain |= crossedAboveMain && position.z < -5f && position.y > 5f && grounded;
                if (ticks++ % 12 == 0)
                    trace.Add($"{position} {bot.Vehicle.CurrentSpeed:0.0} kph, grounded={grounded}, recoveries={bot.RecoveryCount}");
                yield return new WaitForFixedUpdate();
            }
            string diagnostics = string.Join("\n", trace);
            Assert.That(bot.TryGetForkChoice(2, out int exit), Is.True, diagnostics);
            Assert.That(exit, Is.EqualTo(jump.EntryPieceId), diagnostics);
            Assert.That(crossedAboveMain && landedAcrossMain, Is.True, diagnostics);
            Assert.That(bot.Racer.IsFinished, Is.True, diagnostics);
            Assert.That(accepted, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(bot.Racer.TimingSplitLap, Is.EqualTo(1));
            Assert.That(bot.ForkDecisionCount, Is.EqualTo(1));

            float shortcutTime = bot.Racer.FinishTime;
            race.ResetRace();
            Assert.That(race.UnregisterRacer(bot.gameObject), Is.True);
            Object.Destroy(bot.gameObject);
            yield return null;
            SpawnBot(AIBranchTemperament.Cautious);
            Assert.That(race.StartRace(), Is.True);
            deadline = Time.realtimeSinceStartup + 25f;
            while (!bot.Racer.IsFinished && Time.realtimeSinceStartup < deadline)
            {
                bot.Tick(Time.fixedDeltaTime);
                yield return new WaitForFixedUpdate();
            }
            Assert.That(bot.TryGetForkChoice(2, out int wideExit) && wideExit == 7, Is.True);
            Assert.That(bot.Racer.IsFinished, Is.True);
            Assert.That(bot.Racer.TimingSplitLap, Is.EqualTo(1));
            Assert.That(shortcutTime, Is.LessThan(bot.Racer.FinishTime));
        }

        [UnityTest]
        public IEnumerator SlowConfidentBotKeepsTheWideRoad()
            => VerifyGroundChoice(AIBranchTemperament.Confident, 21f);

        [UnityTest]
        public IEnumerator FastCautiousBotKeepsTheWideRoad()
            => VerifyGroundChoice(AIBranchTemperament.Cautious, 56f);

        [UnityTest]
        public IEnumerator MissedJumpRecoversAtLastGateAndUsesGroundWithoutAnotherDraw()
        {
            yield return LoadTrack();
            var approach = new Pose(new Vector3(24f, 4.22f, 1f), Quaternion.LookRotation(Vector3.right));
            SpawnBot(AIBranchTemperament.Confident, approach);
            Assert.That(race.StartRace(), Is.True);
            bot.GetComponent<Rigidbody>().linearVelocity = Vector3.right * 12f;
            bot.Tick(Time.fixedDeltaTime);
            Assert.That(bot.TryGetForkChoice(2, out int chosen) && chosen == jump.EntryPieceId, Is.True);

            Assert.That(race.ReportCheckpoint(bot.gameObject, 0), Is.True);
            var recovery = bot.GetComponent<VehicleRecovery>();
            Pose lastGate = track.Checkpoints[0].RecoveryPose;
            recovery.RecordCheckpoint(lastGate);
            Vector3 beforeLip = jump.Takeoff.position - jump.Takeoff.forward * 2f + Vector3.up * .65f;
            bot.Vehicle.Teleport(new Pose(beforeLip, jump.Takeoff.rotation));
            race.ReportRecovery(bot.gameObject, beforeLip);
            bot.Tick(Time.fixedDeltaTime);

            Vector3 underGap = (jump.Takeoff.position + jump.Landing.position) * .5f - Vector3.up * 7f;
            bot.Vehicle.Teleport(new Pose(underGap, jump.Takeoff.rotation));
            Assert.That(recovery.TryRecover(), Is.True);
            Assert.That(Vector3.Distance(bot.transform.position, lastGate.position), Is.LessThan(1f));
            Assert.That(bot.Racer.NextCheckpointIndex, Is.EqualTo(1));
            Assert.That(race.ReportCheckpoint(bot.gameObject, 2), Is.False);
            Assert.That(bot.TryGetForkChoice(2, out int groundExit) && groundExit == 7, Is.True);
            Assert.That(bot.ForkDecisionCount, Is.EqualTo(1));
        }

        private IEnumerator VerifyGroundChoice(AIBranchTemperament temperament, float approachKph)
        {
            yield return LoadTrack();
            var approach = new Pose(new Vector3(26f, 4.22f, 1f), Quaternion.LookRotation(Vector3.right));
            SpawnBot(temperament, approach);
            Assert.That(race.StartRace(), Is.True);
            bot.GetComponent<Rigidbody>().linearVelocity = Vector3.right * (approachKph / 3.6f);
            bot.Tick(Time.fixedDeltaTime);
            Assert.That(bot.TryGetForkChoice(2, out int exit), Is.True);
            Assert.That(exit, Is.EqualTo(7));
            Assert.That(bot.ForkDecisionCount, Is.EqualTo(1));
        }

        private IEnumerator LoadTrack()
        {
            Assert.That(TrackCatalog.TryGet(TrackId, out TrackDefinition definition), Is.True);
            Assert.That(definition.IsSceneAuthored, Is.True);
            root = new GameObject("Upper Workshop Sprint jump test");
            race = root.AddComponent<RaceManager>();
            race.ControlsGlobalGameState = false;
            typeof(RaceManager).GetField("countdownTime", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(race, 0f);
            Assert.That(race.ConfigureRace(definition.LapCount, definition.OrderedCheckpointCount, definition.RaceFormat),
                Is.True);
            var load = SceneAuthoredTrackRuntime.LoadAsync(definition.ScenePath, TrackId,
                definition.ContentRevision, race, null, SceneTrackMode.Authoritative);
            while (!load.IsCompleted) yield return null;
            track = load.GetAwaiter().GetResult();
            jump = track.Root.GetComponent<AIBranchCourse>().Jumps.Single();
            race.ConfigureTrackProgress(track.Root);
            VehicleRecovery.ConfigureTrackFallRecovery(race, track);
        }

        private void SpawnBot(AIBranchTemperament temperament, Pose? pose = null)
        {
            Transform grid = track.Grid[0];
            Pose start = pose ?? new Pose(grid.position, grid.rotation);
            GameObject car = PrototypeVehicleFactory.Create(start);
            car.transform.SetParent(root.transform, true);
            var recovery = car.AddComponent<VehicleRecovery>();
            recovery.Initialize(start, race);
            recovery.ConfigureGroundMask(track.DrivableMask);
            var racer = race.RegisterRacer(RacerId, car, "Jump probe", false);
            bot = car.AddComponent<AIDriverController>();
            bot.Initialize(race, racer, Array.ConvertAll(track.Checkpoints, gate => gate.transform),
                recovery, track.DrivableMask, 0f, temperament, 7);
            Physics.SyncTransforms();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (root != null) Object.Destroy(root);
            if (track != null)
            {
                track.Dispose();
                if (track is SceneAuthoredTrackRuntime scene && scene.UnloadOperation != null) yield return scene.UnloadOperation;
                track = null;
            }
            yield return null;
        }
    }
}
