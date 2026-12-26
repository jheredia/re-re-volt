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
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    public sealed class TrackVerticalLoopTests
    {
        private const string DemoId = "68a9a35bfbf44ab38b3508316179d474";
        private GameObject root;
        private ITrackRuntime track;
        private RaceManager race;
        private TrackVerticalLoop loop;

        [UnityTest]
        public IEnumerator ACarCanAccelerateFromTheGridCompleteTheLoopAndFinishInOrder()
        {
            BuildRoundTripDemo();
            VehicleController car = AddRacer(true, out RacerState racer);
            var accepted = new List<int>();
            race.RacerProgressChanged += state => accepted.Add(state.LastCheckpointIndex);
            Assert.That(race.StartRace(), Is.True);
            car.SetInputEnabled(true);
            car.ThrottleInput = 1f;
            yield return FinishLoop(car, racer);
            Assert.That(accepted, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(racer.TimingSplitLap, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ASlowEntryStaysOnNormalPhysics()
        {
            BuildRoundTripDemo();
            Transform entry = loop.transform;
            var approach = new Pose(entry.position - entry.forward * 2f + Vector3.up * .55f, entry.rotation);
            VehicleController car = AddRacer(true, out RacerState racer, approach);
            Assert.That(race.StartRace(), Is.True);
            car.SetInputEnabled(true);
            Rigidbody body = car.GetComponent<Rigidbody>();
            body.linearVelocity = entry.forward * 6f;
            float farthest = -2f;
            for (int i = 0; i < 60; i++)
            {
                yield return new WaitForFixedUpdate();
                farthest = Mathf.Max(farthest, entry.InverseTransformPoint(body.position).z);
                Assert.That(body.isKinematic, Is.False);
            }
            Assert.That(farthest, Is.GreaterThan(.4f));
            Assert.That(racer.IsFinished, Is.False);
        }

        [UnityTest]
        public IEnumerator ALocalBotUsesTheSameSpeedGatedLoopAndFinishes()
        {
            BuildRoundTripDemo();
            VehicleController car = AddRacer(false, out RacerState racer);
            var driver = car.gameObject.AddComponent<AIDriverController>();
            driver.Initialize(race, racer, Array.ConvertAll(track.Checkpoints, gate => gate.transform),
                car.GetComponent<VehicleRecovery>(), track.DrivableMask, 0f);
            Assert.That(race.StartRace(), Is.True);
            yield return FinishLoop(car, racer, driver);
            Assert.That(driver.RecoveryCount, Is.Zero);
        }

        private IEnumerator FinishLoop(VehicleController car, RacerState racer, AIDriverController driver = null)
        {
            Rigidbody body = car.GetComponent<Rigidbody>();
            bool traversed = false, inverted = false;
            var trace = new List<string>();
            int ticks = 0;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!racer.IsFinished && Time.realtimeSinceStartup < deadline)
            {
                if (driver != null) driver.Tick(Time.fixedDeltaTime);
                traversed |= body.isKinematic;
                inverted |= body.isKinematic && Vector3.Dot(car.transform.up, Vector3.up) < -.7f;
                if (ticks++ % 30 == 0)
                    trace.Add($"{car.transform.position} {car.CurrentSpeed:0.0} km/h, loop={body.isKinematic}, gate={racer.LastCheckpointIndex}");
                yield return new WaitForFixedUpdate();
            }
            string diagnostics = string.Join("\n", trace);
            Assert.That(traversed && inverted, Is.True, diagnostics);
            Assert.That(body.isKinematic, Is.False, diagnostics);
            Assert.That(racer.IsFinished, Is.True, diagnostics);
        }

        private void BuildRoundTripDemo()
        {
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad(DemoId, out InGameTrackDraft original, out string error), Is.True, error);
            Assert.That(store.TryReadPortableJson(InGameTrackDraftStore.EncodePortableJson(original),
                out InGameTrackDraft restored, out error), Is.True, error);
            Assert.That(InGameTrackDraftStore.ContentRevision(restored), Is.EqualTo(InGameTrackDraftStore.ContentRevision(original)));
            Assert.That(restored.Layout.Route[4].Walls, Is.EqualTo(TrackRoadWalls.Both));
            Assert.That(InGameTrackRouteValidator.Validate(restored), Is.Empty);

            root = new GameObject("Loop trial race");
            race = root.AddComponent<RaceManager>();
            race.ControlsGlobalGameState = false;
            typeof(RaceManager).GetField("countdownTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(race, 0f);
            Assert.That(race.ConfigureRace(restored.Layout.LapCount, restored.Layout.CheckpointCount, restored.Layout.RaceFormat), Is.True);
            track = InGameTrackRuntimeBuilder.Build(restored, race, root.transform);
            loop = track.Root.GetComponentInChildren<TrackVerticalLoop>();
            Assert.That(loop, Is.Not.Null);
            race.ConfigureTrackProgress(track.Root);
            VehicleRecovery.ConfigureTrackFallRecovery(race, track);
        }

        private VehicleController AddRacer(bool human, out RacerState racer, Pose? initialPose = null)
        {
            var grid = new Pose(track.Grid[0].position, track.Grid[0].rotation);
            GameObject car = PrototypeVehicleFactory.Create(initialPose ?? grid);
            car.transform.SetParent(root.transform, true);
            var recovery = car.AddComponent<VehicleRecovery>();
            recovery.Initialize(grid, race);
            recovery.ConfigureGroundMask(track.DrivableMask);
            racer = race.RegisterRacer("loop-probe", car, "Loop probe", human, human ? 0 : -1);
            Assert.That(racer, Is.Not.Null);
            Physics.SyncTransforms();
            return car.GetComponent<VehicleController>();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            track?.Dispose();
            if (root != null) UnityEngine.Object.Destroy(root);
            yield return null;
        }
    }
}
