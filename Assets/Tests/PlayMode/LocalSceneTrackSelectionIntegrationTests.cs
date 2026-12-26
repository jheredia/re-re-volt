using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using AI;
using Core;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    public sealed class LocalSceneTrackSelectionIntegrationTests : InputTestFixture
    {
        private static readonly string CoursePath = SceneTrackManifest.ScenePathFor(TrackCatalog.GlasshouseRooftopId);
        private GameObject root;
        private string savedPreferences;
        private bool hadPreferences;

        public override void Setup()
        {
            base.Setup();
            hadPreferences = PlayerPrefs.HasKey(DemoFlowPreferences.StorageKey);
            savedPreferences = hadPreferences ? PlayerPrefs.GetString(DemoFlowPreferences.StorageKey) : null;
            PlayerPrefs.DeleteKey(DemoFlowPreferences.StorageKey);
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator LocalSetupLoadsAuthoredSceneAndSwitchesToAnotherAfterRace()
        {
            root = new GameObject("Local scene track selection test");
            GameBootstrap bootstrap = root.AddComponent<GameBootstrap>();
            Assert.That(bootstrap.InitializeNow(), Is.True);
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Assert.That(bootstrap.VehicleManager.TryJoinKeyboard(keyboard, out LocalPlayer human), Is.True);
            Assert.That(bootstrap.AIManager.TrySetSelectedBotCount(1), Is.True);

            Assert.That(bootstrap.TrackSession.SelectedTrackId, Is.EqualTo(TrackCatalog.GlasshouseRooftopId));
            Assert.That(bootstrap.TrackLoadPending, Is.True);
            Assert.That(bootstrap.Presentation.SelectedTrackAvailable, Is.False);
            Assert.That(bootstrap.Presentation.LobbyText, Does.Contain("START LOCKED"));
            Assert.That(bootstrap.TryCycleTrack(1), Is.False, "Selection is locked while the additive scene loads.");
            yield return WaitForTrack(bootstrap);

            Assert.That(bootstrap.ActiveTrackId, Is.EqualTo(TrackCatalog.GlasshouseRooftopId));
            Assert.That(bootstrap.CircuitRoot.GetComponent<TrackAuthoringRoot>(), Is.Not.Null);
            Assert.That(bootstrap.Grid, Has.Length.EqualTo(4));
            Assert.That(bootstrap.Checkpoints, Has.Length.EqualTo(10));
            Assert.That(bootstrap.RaceManager.TotalLaps, Is.EqualTo(3));
            Assert.That(bootstrap.Presentation.SelectedTrackAvailable, Is.True);
            Assert.That(bootstrap.DemoPreferences.TrackId, Is.EqualTo(TrackCatalog.GlasshouseRooftopId));
            Assert.That(bootstrap.AIManager.SelectedBotCount, Is.EqualTo(1));
            AssertPickupsMatchScene(bootstrap);
            Assert.That(SceneManager.GetSceneByPath(CoursePath).isLoaded, Is.True);

            Assert.That(bootstrap.AIManager.PrepareRaceRoster(), Is.True);
            Assert.That(bootstrap.AIManager.ActiveBotCount, Is.EqualTo(1));
            Assert.That(bootstrap.RaceManager.StartRace(), Is.True);
            bootstrap.RaceManager.ResetRace();
            Assert.That(bootstrap.AIManager.ReleaseBotsForLobby(), Is.True);
            Assert.That(bootstrap.TrySelectTrack(TrackCatalog.PatioSweepId), Is.True);
            yield return WaitForTrack(bootstrap);
            Assert.That(bootstrap.ActiveTrackId, Is.EqualTo(TrackCatalog.PatioSweepId));
            Assert.That(bootstrap.CircuitRoot.GetComponent<TrackAuthoringRoot>(), Is.Not.Null);
            AssertPickupsMatchScene(bootstrap);
            Assert.That(SceneManager.GetSceneByPath(CoursePath).isLoaded, Is.False);
            Assert.That(bootstrap.DemoPreferences.TrackId, Is.EqualTo(TrackCatalog.PatioSweepId));
            Assert.That(bootstrap.VehicleManager.Players, Has.Count.EqualTo(1));
            Assert.That(human.IsConnected, Is.True);
        }

        [UnityTest]
        public IEnumerator ReverseSelectionReusesTheSceneAndFlipsGateOrderGridAndRacingLine()
        {
            root = new GameObject("Reverse track selection test");
            var bootstrap = root.AddComponent<GameBootstrap>();
            Assert.That(bootstrap.InitializeNow(), Is.True);
            yield return WaitForTrack(bootstrap);

            const string forwardId = TrackCatalog.PatioSweepId;
            Assert.That(bootstrap.TrySelectTrack(forwardId), Is.True);
            yield return WaitForTrack(bootstrap);
            Assert.That(bootstrap.ActiveTrackId, Is.EqualTo(forwardId));
            var forwardGates = bootstrap.Checkpoints.Select(gate => gate.transform.position).ToArray();
            var forwardGrid = bootstrap.Grid[0].forward;
            var forwardLine = bootstrap.Checkpoints[^1].GetComponent<AIBakedRacingLine>();
            Vector3 first = forwardLine.Point(0), last = forwardLine.Point(forwardLine.Count - 1);
            var forwardScene = bootstrap.CircuitRoot.scene;
            string scenePath = forwardScene.path;

            string reverseId = forwardId + "-reverse";
            Assert.That(bootstrap.TrySelectTrack(reverseId), Is.True);
            yield return WaitForTrack(bootstrap);
            Assert.That(bootstrap.ActiveTrackId, Is.EqualTo(reverseId));
            Assert.That(bootstrap.DemoPreferences.TrackId, Is.EqualTo(reverseId));
            Assert.That(bootstrap.CircuitRoot.scene.path, Is.EqualTo(scenePath));
            Assert.That(forwardScene.isLoaded, Is.False);
            Assert.That(Vector3.Dot(bootstrap.Grid[0].forward, forwardGrid), Is.LessThan(-.99f));
            Assert.That(Vector3.Dot(bootstrap.Grid[0].position - last, forwardGrid), Is.GreaterThan(0f));
            Physics.SyncTransforms();
            for (int i = 0; i < forwardGates.Length; i++)
            {
                RaceCheckpoint gate = bootstrap.Checkpoints[i];
                int original = i == forwardGates.Length - 1 ? i : forwardGates.Length - 2 - i;
                Assert.That(gate.CheckpointIndex, Is.EqualTo(i));
                Assert.That(gate.transform.position, Is.EqualTo(forwardGates[original]));
                Assert.That(Physics.Raycast(gate.RecoveryPose.position, Vector3.down, 1.5f,
                    bootstrap.CircuitRoot.GetComponent<TrackAuthoringRoot>().DrivableMask,
                    QueryTriggerInteraction.Ignore), Is.True, $"Reverse recovery for gate {i + 1} needs road support.");
            }
            var reverseLine = bootstrap.Checkpoints[0].GetComponent<AIBakedRacingLine>();
            Assert.That(reverseLine.Point(0), Is.EqualTo(last));
            Assert.That(reverseLine.Point(reverseLine.Count - 1), Is.EqualTo(first));

            Assert.That(bootstrap.TrySelectTrack(forwardId), Is.True);
            yield return WaitForTrack(bootstrap);
            Assert.That(bootstrap.Checkpoints.Select(gate => gate.transform.position), Is.EqualTo(forwardGates));
        }

        [UnityTest]
        public IEnumerator UpperWorkshopHighlightCutsToTheAuthoredCamerasForTheWinningRoute()
        {
            root = new GameObject("Trackside replay test");
            var bootstrap = root.AddComponent<GameBootstrap>();
            Assert.That(bootstrap.InitializeNow(), Is.True);
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Assert.That(bootstrap.VehicleManager.TryJoinKeyboard(keyboard, out LocalPlayer driver), Is.True);
            bootstrap.EnableFrontEndMenu();
            yield return WaitForTrack(bootstrap);
            Assert.That(bootstrap.TrySelectTrack("upper-workshop-sprint"), Is.True);
            yield return WaitForTrack(bootstrap);
            Assert.That(bootstrap.ActiveTrackId, Is.EqualTo("upper-workshop-sprint"));
            var authored = bootstrap.CircuitRoot.GetComponentInChildren<TracksideReplay>();
            Assert.That(authored.Shots.Select(shot => shot.CameraPosition.name),
                Is.EqualTo(new[] { "Fork", "Jump", "Landing", "Finish" }));

            var race = bootstrap.RaceManager;
            typeof(RaceManager).GetField("countdownTime", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(race, 0f);
            Assert.That(bootstrap.AIManager.TrySetSelectedBotCount(0), Is.True);
            var presentation = bootstrap.Presentation;
            MethodInfo openHighlight = typeof(LocalRacePresentation).GetMethod("StartFinishCamera",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Rigidbody body = driver.Vehicle.GetComponent<Rigidbody>();

            yield return ReplayRoute(true, new[] { "Fork", "Jump", "Landing", "Finish" });
            yield return ReplayRoute(false, new[] { "Fork", "Finish" });

            // Photo mode still uses its own orbit camera.
            openHighlight.Invoke(presentation, new object[] { false });
            yield return null;
            Assert.That(driver.ChaseCamera.enabled, Is.False);
            Assert.That(ShotUnderCamera(), Is.Null);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return null;
            yield return null;
            Assert.That(driver.ChaseCamera.enabled, Is.True);

            IEnumerator ReplayRoute(bool jumpRoute, string[] expected)
            {
                race.ResetRace();
                Assert.That(race.StartRace(), Is.True);
                foreach (RaceCheckpoint gate in bootstrap.Checkpoints)
                    gate.GetComponent<Collider>().enabled = false;
                body.isKinematic = true;
                yield return Samples(new Vector3(26f, 4.2f, 1f), new Vector3(39f, 4.2f, jumpRoute ? 5f : 1f));
                if (jumpRoute)
                {
                    yield return Samples(new Vector3(72f, 9.4f, 8f), new Vector3(81.6f, 10.2f, -.6f));
                    yield return Samples(new Vector3(84f, 7f, -3f), new Vector3(92f, 5.7f, -8.8f));
                }
                else yield return Samples(new Vector3(71f, 4.2f, -7f), new Vector3(92f, 4.2f, 12f));

                yield return Samples(new Vector3(133f, 4.2f, 1f), new Vector3(143f, 4.2f, 1f));
                body.isKinematic = false;
                for (int gate = 0; gate < race.CheckpointCount; gate++)
                    Assert.That(race.ReportCheckpoint(driver.Racer.RacerId, gate), Is.True);
                Assert.That(race.CurrentState, Is.EqualTo(RaceManager.RaceState.Finished));
                openHighlight.Invoke(presentation, new object[] { true });
                Assert.That(driver.ChaseCamera.enabled, Is.False);

                var observed = new List<string>();
                float deadline = Time.realtimeSinceStartup + 8f;
                while (!driver.ChaseCamera.enabled && Time.realtimeSinceStartup < deadline)
                {
                    TracksideReplay.Shot shot = ShotUnderCamera();
                    Assert.That(shot, Is.Not.Null, "The replay must use a fixed trackside camera.");
                    if (observed.Count == 0 || observed[^1] != shot.CameraPosition.name)
                        observed.Add(shot.CameraPosition.name);
                    Assert.That(driver.ChaseCamera.Camera.fieldOfView, Is.EqualTo(shot.FieldOfView));
                    Transform proxy = GameObject.Find("Club Finish Highlight").transform;
                    Vector3 viewport = driver.ChaseCamera.Camera.WorldToViewportPoint(proxy.position);
                    Assert.That(viewport.z, Is.GreaterThan(0f));
                    Assert.That(viewport.x, Is.InRange(.3f, .7f));
                    Assert.That(viewport.y, Is.InRange(.3f, .7f));
                    yield return null;
                }
                Assert.That(observed, Is.EqualTo(expected));
                Assert.That(driver.ChaseCamera.enabled, Is.True, "The replay must return to the results screen.");
            }

            IEnumerator Samples(Vector3 start, Vector3 end)
            {
                for (int i = 0; i < 7; i++)
                {
                    body.position = Vector3.Lerp(start, end, i / 6f);
                    body.rotation = Quaternion.LookRotation(end - start);
                    yield return new WaitForSecondsRealtime(.07f);
                }
            }

            TracksideReplay.Shot ShotUnderCamera() => authored.Shots.FirstOrDefault(shot =>
                Vector3.Distance(shot.CameraPosition.position, driver.ChaseCamera.transform.position) < .001f);
        }

        [UnityTest]
        public IEnumerator DestroyingSetupDuringSceneLoadCancelsAndUnloadsIt()
        {
            root = new GameObject("Cancel local scene track test");
            GameBootstrap bootstrap = root.AddComponent<GameBootstrap>();
            Assert.That(bootstrap.InitializeNow(), Is.True);
            Assert.That(bootstrap.TrackLoadPending, Is.True);

            Object.Destroy(root);
            root = null;
            yield return new WaitForSecondsRealtime(.5f);
            Scene scene = SceneManager.GetSceneByPath(CoursePath);
            Assert.That(!scene.IsValid() || !scene.isLoaded, Is.True,
                "Canceled additive loading must release the authored scene.");
        }

        private static void AssertPickupsMatchScene(GameBootstrap bootstrap)
        {
            TrackAuthoringAnchor[] anchors = bootstrap.CircuitRoot.GetComponentsInChildren<TrackAuthoringAnchor>(true)
                .Where(anchor => anchor.Kind == TrackAnchorKind.Pickup)
                .OrderBy(anchor => anchor.Index)
                .ToArray();
            Assert.That(bootstrap.WeaponManager.Pickups, Has.Count.EqualTo(anchors.Length));
            Assert.That(bootstrap.WeaponManager.GetComponentsInChildren<PickupSpawner>(), Has.Length.EqualTo(anchors.Length));
            for (int index = 0; index < anchors.Length; index++)
            {
                PickupSpawner pickup = bootstrap.WeaponManager.Pickups[index];
                Assert.That(pickup.PickupIndex, Is.EqualTo(anchors[index].Index));
                Assert.That(pickup.transform.position, Is.EqualTo(anchors[index].transform.position));
            }
        }

        private static IEnumerator WaitForTrack(GameBootstrap bootstrap)
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while (bootstrap.TrackLoadPending && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(bootstrap.TrackLoadPending, Is.False, "Selected scene track did not finish loading or unloading.");
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (root != null) Object.Destroy(root);
            if (GameManager.Instance != null) Object.Destroy(GameManager.Instance.gameObject);
            yield return null;
            Scene scene = SceneManager.GetSceneByPath(CoursePath);
            if (scene.IsValid() && scene.isLoaded)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
                if (unload != null) yield return unload;
            }
            if (hadPreferences) PlayerPrefs.SetString(DemoFlowPreferences.StorageKey, savedPreferences);
            else PlayerPrefs.DeleteKey(DemoFlowPreferences.StorageKey);
            PlayerPrefs.Save();
            Time.timeScale = 1f;
            Assert.That(InputUser.all.Count, Is.Zero);
            base.TearDown();
        }
    }
}
