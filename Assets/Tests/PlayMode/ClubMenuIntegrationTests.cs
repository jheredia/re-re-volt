using System.Collections;
using Core;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    public sealed class ClubMenuIntegrationTests : InputTestFixture
    {
        private GameObject root;
        private GameBootstrap bootstrap;
        private Keyboard keyboard;
        private string savedPreferences;
        private bool hadPreferences;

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
            Time.timeScale = 1f;
        }
    }
}
