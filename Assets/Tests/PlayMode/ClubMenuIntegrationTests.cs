using System.Collections;
using System.Reflection;
using AI;
using Core;
using NUnit.Framework;
using Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Vehicle;
using Weapons;

namespace Tests.PlayMode
{
    public sealed class ClubMenuIntegrationTests : InputTestFixture
    {
        private GameObject root;
        private GameBootstrap bootstrap;
        private Keyboard keyboard;
        private string savedPreferences;
        private bool hadPreferences;
        private string testDraftId;

        public override void Setup()
        {
            base.Setup();
            hadPreferences = PlayerPrefs.HasKey(DemoFlowPreferences.StorageKey);
            savedPreferences = PlayerPrefs.GetString(DemoFlowPreferences.StorageKey);
            PlayerPrefs.DeleteKey(DemoFlowPreferences.StorageKey);
            keyboard = InputSystem.AddDevice<Keyboard>();
            root = new GameObject("Club menu test");
            bootstrap = root.AddComponent<GameBootstrap>();
            Assert.That(bootstrap.InitializeNow(), Is.True);
            bootstrap.EnableFrontEndMenu();
        }

        [UnityTest]
        public IEnumerator OptionsRestoresFocusAndSoloKeepsTheConfirmedTrack()
        {
            yield return AwaitMenu("main");
            yield return KeyPress(Key.DownArrow);
            yield return KeyPress(Key.DownArrow);
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("options");
            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("main");
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("options");
            Assert.That(bootstrap.VehicleManager.Players, Is.Empty);
            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("main");
            yield return KeyPress(Key.UpArrow);
            yield return KeyPress(Key.UpArrow);
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local-tracks");
            Assert.That(bootstrap.VehicleManager.Players.Count, Is.EqualTo(1));
            Assert.That(bootstrap.VehicleManager.Players[0].Input.PairedDevice, Is.SameAs(keyboard));
            yield return TrackLoaded();
            yield return KeyPress(Key.RightArrow);
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local-cars");
            string trackId = bootstrap.TrackSession.SelectedTrackId;
            Assert.That(trackId, Is.EqualTo(TrackCatalog.MarketAislesId));
            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("local-tracks");
            Assert.That(bootstrap.TrackSession.SelectedTrackId, Is.EqualTo(trackId));
            yield return TrackLoaded();
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local-cars");
            Assert.That(bootstrap.TrackSession.SelectedTrackId, Is.EqualTo(trackId));
            yield return KeyPress(Key.RightArrow);
            yield return KeyPress(Key.Enter);
            Assert.That(bootstrap.VehicleManager.Players[0].FamilyVisual.FamilyId, Is.EqualTo(VehicleFamilyId.Buggy));
            Assert.That(bootstrap.VehicleManager.RaceHandlingModel, Is.EqualTo(HandlingModelId.D));
            Assert.That(bootstrap.AIManager.SelectedBotCount, Is.Zero);
            yield return KeyPress(Key.UpArrow);
            yield return KeyPress(Key.Enter);
            yield return KeyPress(Key.Enter);
            Assert.That(bootstrap.AIManager.SelectedBotCount, Is.EqualTo(2));
            yield return KeyPress(Key.DownArrow);
            yield return KeyPress(Key.Enter);
            Assert.That(bootstrap.RaceManager.CurrentState, Is.EqualTo(RaceManager.RaceState.Countdown));
            Assert.That(bootstrap.AIManager.ActiveBotCount, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator SoloPauseKeepsTheDrivingHudAndExitReturnsToMain()
        {
            yield return StartSoloRace();
            Transform hud = bootstrap.Presentation.PresentationCanvas.transform.Find("SplitHUD/Player_1_HUD");
            bootstrap.Presentation.SetWeaponSlot(0, CombatLabels.Firework);
            Canvas.ForceUpdateCanvases();
            var weapon = hud.Find("WeaponIdentity/WeaponName").GetComponent<TextMeshProUGUI>();
            weapon.ForceMeshUpdate();
            Assert.That(weapon.text, Is.EqualTo(CombatLabels.Firework));
            Assert.That(weapon.isTextOverflowing, Is.False);

            var diagnostics = root.GetComponent<PlaytestDiagnostics>();
            Assert.That(diagnostics.InputVisible, Is.False);
            yield return KeyPress(Key.H);
            Assert.That(diagnostics.InputVisible, Is.True);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.D, Key.LeftShift));
            yield return null;
            yield return null;
            string inputs = root.transform.Find("Playtest Diagnostics HUD/Drive Input/Readout")
                .GetComponent<TextMeshProUGUI>().text;
            Assert.That(inputs, Does.Contain("THR +100%").And.Contain("STEER +100%").And.Contain("BRK 100%"));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return KeyPress(Key.H);
            Assert.That(diagnostics.InputVisible, Is.False);

            LocalPlayer player = bootstrap.VehicleManager.Players[0];
            player.Vehicle.GetComponent<Rigidbody>().linearVelocity = player.Vehicle.transform.forward * 10f;
            yield return new WaitForSecondsRealtime(.15f);
            var speed = hud.Find("Race Telemetry/Speed Value").GetComponent<TextMeshProUGUI>();
            speed.ForceMeshUpdate();
            Assert.That(int.Parse(speed.text), Is.GreaterThan(0));
            Assert.That(speed.textInfo.characterCount, Is.GreaterThan(0));

            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("race-pause");
            Assert.That(bootstrap.Presentation.IsPaused, Is.True);
            Assert.That(hud.Find("WorkshopLabel").gameObject.activeSelf, Is.False);
            yield return KeyPress(Key.Enter);
            Assert.That(bootstrap.Presentation.IsPaused, Is.False);
            Assert.That(bootstrap.RaceManager.RaceRunning, Is.True);
            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("race-pause");
            yield return KeyPress(Key.Q);
            yield return AwaitMenu("race-quit");
            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("race-pause");
            Assert.That(bootstrap.Presentation.IsPaused, Is.True);

            yield return KeyPress(Key.Q);
            yield return AwaitMenu("race-quit");
            yield return KeyPress(Key.Enter);
            yield return AssertStayedAtMain();
        }

        [UnityTest]
        public IEnumerator SoloResultsBackReturnsToMainWithoutStartingARematch()
        {
            yield return StartSoloRace();
            RacerState racer = bootstrap.VehicleManager.Players[0].Racer;
            RaceManager race = bootstrap.RaceManager;
            for (int lap = 0; lap < race.TotalLaps; lap++)
                for (int checkpoint = 0; checkpoint < race.CheckpointCount; checkpoint++)
                    Assert.That(race.ReportCheckpoint(racer.RacerId, checkpoint), Is.True);
            yield return AwaitMenu("local-results");
            yield return KeyPress(Key.Escape);
            yield return AssertStayedAtMain();
        }

        private IEnumerator StartSoloRace()
        {
            yield return AwaitMenu("main");
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local-tracks");
            yield return TrackLoaded();
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local-cars");
            yield return KeyPress(Key.Enter);
            yield return KeyPress(Key.Enter);
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!bootstrap.RaceManager.RaceRunning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(bootstrap.RaceManager.RaceRunning, Is.True);
        }

        private IEnumerator AssertStayedAtMain()
        {
            yield return AwaitMenu("main");
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(bootstrap.RaceManager.CurrentState, Is.EqualTo(RaceManager.RaceState.Idle));
            Assert.That(bootstrap.VehicleManager.Players, Is.Empty);
            Assert.That(Time.timeScale, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TrackPagingReturnsToThePreviousTrackAndCarCarouselWraps()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return AwaitMenu("main");
            yield return PadPress(pad, GamepadButton.South);
            yield return AwaitMenu("local-tracks");
            yield return TrackLoaded();
            Assert.That(bootstrap.TrackSession.Entries.Count, Is.GreaterThanOrEqualTo(4));
            string previousTrack = bootstrap.TrackSession.Entries[2].Id;

            yield return PadPress(pad, GamepadButton.DpadRight);
            yield return PadPress(pad, GamepadButton.DpadRight);
            yield return PadPress(pad, GamepadButton.DpadDown);
            yield return PadPress(pad, GamepadButton.South);
            yield return PadPress(pad, GamepadButton.DpadLeft);
            yield return PadPress(pad, GamepadButton.South);
            yield return AwaitMenu("local-cars");
            Assert.That(bootstrap.TrackSession.SelectedTrackId, Is.EqualTo(previousTrack));

            yield return PadPress(pad, GamepadButton.DpadLeft);
            yield return PadPress(pad, GamepadButton.South);
            Assert.That(bootstrap.VehicleManager.Players[0].FamilyVisual.FamilyId, Is.EqualTo(VehicleFamilyId.Drift));
            yield return PadPress(pad, GamepadButton.East);
            yield return AwaitMenu("local-tracks");
            yield return TrackLoaded();
            yield return PadPress(pad, GamepadButton.South);
            yield return AwaitMenu("local-cars");
            Assert.That(bootstrap.TrackSession.SelectedTrackId, Is.EqualTo(previousTrack));
        }

        [UnityTest]
        public IEnumerator BackLeavesAnEmptyLocalLobbyAndRestoresTheMultiplayerChoice()
        {
            yield return AwaitMenu("main");
            yield return KeyPress(Key.DownArrow);
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("multiplayer");
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local");
            yield return KeyPress(Key.Delete);
            Assert.That(bootstrap.VehicleManager.Players, Is.Empty);
            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("multiplayer");
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local");
        }

        [UnityTest]
        public IEnumerator LocalLobbyJoinsFourDevicesAndSeatTwoCanChooseItsOwnCar()
        {
            yield return AwaitMenu("main");
            yield return KeyPress(Key.DownArrow);
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("multiplayer");
            yield return KeyPress(Key.Enter);
            yield return AwaitMenu("local");
            var second = InputSystem.AddDevice<Gamepad>();
            yield return PadPress(second, GamepadButton.Start);
            yield return PadPress(InputSystem.AddDevice<Gamepad>(), GamepadButton.Start);
            yield return PadPress(InputSystem.AddDevice<Gamepad>(), GamepadButton.Start);
            Assert.That(bootstrap.VehicleManager.Players.Count, Is.EqualTo(4));
            var local = bootstrap.VehicleManager.Players[1];
            yield return PadPress(second, GamepadButton.South);
            yield return AwaitMenu("local-cars");
            yield return PadPress(second, GamepadButton.DpadRight);
            yield return PadPress(second, GamepadButton.South);
            yield return AwaitMenu("local");
            Assert.That(local.FamilyVisual.FamilyId, Is.EqualTo(VehicleFamilyId.Buggy));
            Assert.That(bootstrap.VehicleManager.Players[0].FamilyVisual.FamilyId, Is.EqualTo(VehicleFamilyId.Touring));
            InputSystem.RemoveDevice(second);
            yield return null;
            Assert.That(local.IsConnected, Is.False);
            Assert.That(bootstrap.VehicleManager.Players.Count, Is.EqualTo(4));
            InputSystem.AddDevice(second);
            yield return null;
            Assert.That(local.IsConnected, Is.True);
            yield return KeyPress(Key.Escape);
            yield return AwaitMenu("multiplayer");
            Assert.That(bootstrap.VehicleManager.Players, Is.Empty);
        }

        [UnityTest]
        public IEnumerator TrackLabPreparesReverseDriveFromAnUnbakedFinishOnlyDraft()
        {
            yield return AwaitMenu("main");
            yield return TrackLoaded();
            Assert.That(bootstrap.TrackEditor.Open(), Is.True);
            InGameTrackDraft draft = InGameTrackDraft.Create("Reverse Test Drive", advanced: true);
            testDraftId = draft.LocalId;
            foreach (string piece in new[]
            {
                "straight-short", "corner-left-wide", "straight-long", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "straight-short",
                "corner-left-wide", "straight-long", "straight-short", "corner-left-wide", InGameTrackKit.CloseId
            })
                Assert.That(draft.Layout.TryAppend(piece, TrackRoadSurface.Standard, out string error), Is.True, error);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);
            Assert.That(draft.Layout.CheckpointCount, Is.EqualTo(1));

            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var editor = bootstrap.TrackEditor;
            typeof(InGameTrackEditorController).GetMethod("SetDraft", instance).Invoke(editor, new object[] { draft });
            typeof(InGameTrackEditorController).GetMethod("PrepareTestDrive", instance).Invoke(editor, new object[] { true });
            Assert.That(editor.IsOpen, Is.False);
            yield return TrackLoaded();
            yield return AwaitMenu("local-cars");

            Assert.That(bootstrap.ActiveTrackId, Is.EqualTo(TrackCatalog.LocalDraftTrackId(testDraftId) + "-reverse"));
            Assert.That(bootstrap.TrackSession.SelectedTrack.IsReversed, Is.True);
            Assert.That(bootstrap.TrackSession.SelectedTrack.IsSceneAuthored, Is.False);
            Assert.That(bootstrap.VehicleManager.Players, Has.Count.EqualTo(1));
            Assert.That(bootstrap.Checkpoints, Has.Length.EqualTo(1));
            var line = bootstrap.Checkpoints[0].GetComponent<AIBakedRacingLine>();
            Vector3 outgoing = line.Point(1) - line.Point(0);
            Assert.That(Vector3.Dot(bootstrap.Grid[^1].position - line.Point(0), outgoing), Is.GreaterThan(0f),
                "A finish-only reverse grid should start past the line.");
            Assert.That(Vector3.Dot(bootstrap.Grid[^1].forward, outgoing), Is.GreaterThan(0f));
        }

        [UnityTest]
        public IEnumerator CreateTrackSharesMainMenuFocusAndReturnsToIt()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return AwaitMenu("main");
            for (int i = 0; i < 3; i++) yield return PadPress(pad, GamepadButton.DpadDown);
            yield return PadPress(pad, GamepadButton.South);
            Assert.That(bootstrap.TrackEditor.IsOpen, Is.True);
            Assert.That(bootstrap.VehicleManager.Players, Is.Empty);

            yield return PadPress(pad, GamepadButton.East);
            Assert.That(bootstrap.TrackEditor.IsOpen, Is.False);
            yield return AwaitMenu("main");
            yield return KeyPress(Key.Enter);
            Assert.That(bootstrap.TrackEditor.IsOpen, Is.True);
        }

        private IEnumerator KeyPress(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private static IEnumerator PadPress(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
        }

        private IEnumerator AwaitMenu(string name)
        {
            float deadline = Time.realtimeSinceStartup + 4f;
            while (bootstrap.ClubMenu.ActiveMenu != name && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(bootstrap.ClubMenu.ActiveMenu, Is.EqualTo(name));
        }

        private IEnumerator TrackLoaded()
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (bootstrap.TrackLoadPending && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(bootstrap.TrackLoadPending, Is.False);
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            string trackPath = null;
            if (bootstrap != null)
            {
                yield return TrackLoaded();
                trackPath = bootstrap.TrackSession?.SelectedTrack?.ScenePath;
            }
            if (root != null) Object.Destroy(root);
            if (GameManager.Instance != null) Object.Destroy(GameManager.Instance.gameObject);
            yield return null;
            if (!string.IsNullOrEmpty(trackPath))
            {
                float deadline = Time.realtimeSinceStartup + 15f;
                while (SceneManager.GetSceneByPath(trackPath).isLoaded && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(SceneManager.GetSceneByPath(trackPath).isLoaded, Is.False);
            }
            if (hadPreferences) PlayerPrefs.SetString(DemoFlowPreferences.StorageKey, savedPreferences);
            else PlayerPrefs.DeleteKey(DemoFlowPreferences.StorageKey);
            PlayerPrefs.Save();
            if (testDraftId != null) new InGameTrackDraftStore().TryDelete(testDraftId, out _);
            Time.timeScale = 1f;
        }
    }
}
