using System;
using System.Collections.Generic;
using System.Text;
using AI;
using Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Vehicle;
using Weapons;

namespace Presentation
{
    /// <summary>Owned-player lobby, split HUD, pause, disconnect, and results presentation.</summary>
    [DisallowMultipleComponent]
    public sealed class LocalRacePresentation : MonoBehaviour
    {
        public enum DemoFlowPage
        {
            Title,
            Setup,
            Race,
            Results
        }

        private enum PauseReason
        {
            None,
            Manual,
            Disconnect
        }

        private readonly Dictionary<int, RaceHudView> raceHuds = new();
        private readonly List<RawImage> lobbyPortraits = new();
        private readonly List<Vector3> nearbyRacers = new(LocalPlayerRules.MaximumPlayers - 1);
        private readonly Dictionary<int, WeaponKind> heldWeapons = new();
        private readonly string[] combatCallouts = new string[LocalPlayerRules.MaximumPlayers];
        private readonly float[] combatCalloutUntil = new float[LocalPlayerRules.MaximumPlayers];
        private RaceManager race;
        private VehicleManager vehicles;
        private AIManager ai;
        private Canvas canvas;
        private GameObject lobbyPanel;
        private GameObject lobbyPortraitRoot;
        private TextMeshProUGUI lobbyTitle;
        private TextMeshProUGUI lobbySubtitle;
        private TextMeshProUGUI lobbyPlayers;
        private GameObject hudRoot;
        private TextMeshProUGUI finishCameraHelp;
        private RaceFinishCamera finishCamera;
        private int finishCameraClosedFrame = -1, captureFrame = -1;
        private bool hidePhotoHelp;
        private int countdown = -1;
        private GameObject modalPanel;
        private TextMeshProUGUI modalHeading;
        private TextMeshProUGUI modalBody;
        private TextMeshProUGUI modalFooter;
        private PauseReason pauseReason;
        private bool confirmingQuit;
        private int pauseInputFrame = -1;
        private int selectedSettingsRow;
        private float nextHudRefresh;
        private float countdownHideAt = -1f;
        private string latestResultsBody;
        private float showResultsAt;
        private bool configured;
        private bool subscribed;
        private DriverPortraitAtlas portraitAtlas;
        private DemoFlowPreferences preferences;
        private LocalRaceVfxPresentation vfxPresentation;
        private TrackSession tracks;
        private CameraCourseGuide hudCourse;
        private string soloRecordKey;
        private bool hasTimingSplit;
        private Func<int, bool> trackSelectionCommand;
        private Func<bool> trackReady;
        private string trackSelectionMessage;
        private bool applyingPreferences;
        private bool useClubMenu;

        public int HudCount => raceHuds.Count;
        public int LobbyPortraitCount => lobbyPortraits.Count;
        public bool PortraitAtlasAvailable =>
            portraitAtlas?.GetTexture(DriverPortraitSheet.Founders) != null;
        public bool LobbyVisible => useClubMenu
            ? race != null && race.CurrentState == RaceManager.RaceState.Idle
            : lobbyPanel != null && lobbyPanel.activeSelf;
        public bool ModalVisible => modalPanel != null && modalPanel.activeSelf;
        public bool IsPaused => pauseReason != PauseReason.None;
        internal bool IsManuallyPaused => pauseReason == PauseReason.Manual;
        internal bool ConfirmingQuit => confirmingQuit;
        public Canvas PresentationCanvas => canvas;
        public DemoFlowPage CurrentPage { get; private set; } = DemoFlowPage.Title;
        public string TitleText => lobbyTitle != null ? lobbyTitle.text : string.Empty;
        public string LobbyText => lobbyPlayers != null ? lobbyPlayers.text : string.Empty;
        public string ModalHeadingText => modalHeading != null ? modalHeading.text : string.Empty;
        public string ModalBodyText => modalBody != null ? modalBody.text : string.Empty;
        public string ModalFooterText => modalFooter != null ? modalFooter.text : string.Empty;
        internal bool HoldingResults => showResultsAt > 0f && Time.unscaledTime < showResultsAt;
        internal bool FinishCameraActive => finishCamera?.Active == true;
        internal bool OwnsFinishCameraInput => FinishCameraActive || finishCameraClosedFrame == Time.frameCount;
        internal bool CanWatchHighlight => finishCamera?.CanReplay == true && vehicles.Players.Count == 1;
        internal bool CanOpenPhoto => finishCamera?.CanFrame == true && vehicles.Players.Count == 1;
        internal string RaceWinner { get; private set; }
        public string PreferenceRecoveryMessage => preferences?.RecoveryMessage ?? string.Empty;
        public int SelectedBotCount => ai?.SelectedBotCount ?? 0;
        public PresentationResponseLevel ControllerVibrationSetting => preferences?.ControllerVibration ?? PresentationResponseLevel.Full;
        public PresentationResponseLevel CameraMotionSetting => preferences?.CameraMotion ?? PresentationResponseLevel.Full;
        public PresentationResponseLevel VehicleMotionSetting => preferences?.VehicleMotion ?? PresentationResponseLevel.Full;
        public VfxDensityLevel VfxDensitySetting => preferences?.VfxDensity ?? VfxDensityLevel.Full;
        public string SelectedTrackId => tracks?.SelectedTrackId ?? string.Empty;
        public string TrackSelectionMessage => trackSelectionMessage;
        public void UseClubMenu()
        {
            useClubMenu = true;
            lobbyPanel.SetActive(false);
            vehicles.AllowControllerJoining = false;
        }

        public bool SelectedTrackAvailable => (tracks == null || tracks.CanStart) && (trackReady == null || trackReady());

        public void SetTrackSession(TrackSession session)
        {
            tracks = session ?? throw new ArgumentNullException(nameof(session));
            RefreshLobbyText();
        }

        internal void SetTracksideReplay(GameObject trackRoot) =>
            finishCamera.SetTrackside(trackRoot.GetComponentInChildren<TracksideReplay>());

        internal void SetHudCourse(CameraCourseGuide course, bool hasAuthoredTimingSplit = false)
        {
            hudCourse = course;
            hasTimingSplit = hasAuthoredTimingSplit;
            foreach (RaceHudView view in raceHuds.Values) view.SetCourse(course);
        }

        /// <summary>Updates the HUD for a player's single-slot weapon inventory.</summary>
        public void SetWeaponSlot(int playerIndex, string weaponName)
        {
            WeaponKind kind = CombatLabels.FromName(weaponName);
            if (kind == WeaponKind.None) heldWeapons.Remove(playerIndex);
            else heldWeapons[playerIndex] = kind;
            RefreshHudText();
        }

        /// <summary>Brief peer-local feedback for an authoritative hit; it never changes combat state.</summary>
        public void ShowCombatCallout(int playerIndex, string message)
        {
            if (playerIndex < 0 || playerIndex >= combatCallouts.Length || string.IsNullOrEmpty(message)) return;
            combatCallouts[playerIndex] = message;
            combatCalloutUntil[playerIndex] = Time.unscaledTime + 1.1f;
            RefreshHudText();
        }

        public void Configure(RaceManager raceManager, VehicleManager vehicleManager,
            VisualStyleController visualStyleController = null, DriverPortraitAtlas portraitAtlasSource = null,
            DemoFlowPreferences preferenceSource = null, AIManager aiManager = null,
            TrackSession trackSession = null, Func<int, bool> selectTrackCommand = null,
            Func<bool> isTrackReady = null)
        {
            if (raceManager == null) throw new ArgumentNullException(nameof(raceManager));
            if (vehicleManager == null) throw new ArgumentNullException(nameof(vehicleManager));
            if (configured) Unsubscribe();
            finishCamera?.Reset();

            race = raceManager;
            vehicles = vehicleManager;
            ai = aiManager;
            portraitAtlas = portraitAtlasSource;
            preferences = preferenceSource;
            tracks = trackSession;
            trackSelectionCommand = selectTrackCommand;
            trackReady = isTrackReady;
            finishCamera = new RaceFinishCamera(visualStyleController);
            visualStyleController?.SetMode(VisualStyleMode.FullInk);
            ApplyPresentationResponseSettings();
            BuildInterface();
            configured = true;
            Subscribe();
            RefreshPlayerPresentation();
            ApplyRaceState(race.CurrentState);
        }

        /// <summary>
        /// Explicit accessibility settings seam shared by the manual pause UI and automated tests.
        /// </summary>
        public bool SetPresentationResponseSettings(PresentationResponseLevel cameraMotion,
            PresentationResponseLevel vehicleMotion)
        {
            if (preferences == null) return false;
            bool saved = preferences.SetPresentationResponseLevels(cameraMotion, vehicleMotion);
            ApplyPresentationResponseSettings();
            RefreshLobbyText();
            if (pauseReason == PauseReason.Manual) ShowManualPauseModal();
            return saved;
        }

        /// <summary>Attaches the optional pooled world-VFX owner after combat composition.</summary>
        public void AttachVfxPresentation(LocalRaceVfxPresentation owner)
        {
            vfxPresentation = owner;
            vfxPresentation?.SetDensity(VfxDensitySetting);
            RefreshLobbyText();
            if (pauseReason == PauseReason.Manual) ShowManualPauseModal();
        }

        /// <summary>Explicit settings API; no new InputHandler binding is introduced.</summary>
        public bool SetVfxDensitySetting(VfxDensityLevel level)
        {
            if (preferences == null) return false;
            bool saved = preferences.SetVfxDensity(level);
            vfxPresentation?.SetDensity(VfxDensitySetting);
            RefreshLobbyText();
            if (pauseReason == PauseReason.Manual) ShowManualPauseModal();
            return saved;
        }

        public void SetControllerVibrationSetting(PresentationResponseLevel level)
        {
            if (preferences == null) return;
            preferences.SetControllerVibration(level);
            vehicles.SetControllerVibration(level);
        }

        private void ApplyPresentationResponseSettings()
        {
            if (vehicles == null) return;
            vehicles.SetPresentationResponseLevels(CameraMotionSetting, VehicleMotionSetting);
            ai?.SetVehicleMotionLevel(VehicleMotionSetting);
            vehicles.SetControllerVibration(ControllerVibrationSetting);
        }

        private void Subscribe()
        {
            if (subscribed) return;
            race.RaceStateChanged += ApplyRaceState;
            race.CountdownChanged += OnCountdownChanged;
            race.RacerFinished += RecordFinish;
            race.RaceCompleted += OnRaceCompleted;
            vehicles.PlayerJoined += OnPlayerJoined;
            vehicles.PlayerLeft += OnPlayerLeft;
            vehicles.PauseRequested += OnPauseRequested;
            vehicles.ConfirmRequested += OnConfirmRequested;
            vehicles.BackRequested += OnBackRequested;
            vehicles.HandlingModelChanged += OnHandlingModelChanged;
            vehicles.VehicleFamilyChanged += OnVehicleFamilyChanged;
            vehicles.ControllerConnectionChanged += OnControllerConnectionChanged;
            if (ai != null) ai.SelectedBotCountChanged += OnSelectedBotCountChanged;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (race != null)
            {
                race.RaceStateChanged -= ApplyRaceState;
                race.CountdownChanged -= OnCountdownChanged;
                race.RacerFinished -= RecordFinish;
                race.RaceCompleted -= OnRaceCompleted;
            }
            if (vehicles != null)
            {
                vehicles.PlayerJoined -= OnPlayerJoined;
                vehicles.PlayerLeft -= OnPlayerLeft;
                vehicles.PauseRequested -= OnPauseRequested;
                vehicles.ConfirmRequested -= OnConfirmRequested;
                vehicles.BackRequested -= OnBackRequested;
                vehicles.HandlingModelChanged -= OnHandlingModelChanged;
                vehicles.VehicleFamilyChanged -= OnVehicleFamilyChanged;
                vehicles.ControllerConnectionChanged -= OnControllerConnectionChanged;
            }
            if (ai != null) ai.SelectedBotCountChanged -= OnSelectedBotCountChanged;
            subscribed = false;
        }

        private void OnEnable()
        {
            if (!configured) return;
            Subscribe();
            RefreshPlayerPresentation();
            ApplyRaceState(race.CurrentState);
        }

        private void OnDisable()
        {
            finishCamera?.Reset();
            if (finishCameraHelp != null) finishCameraHelp.gameObject.SetActive(false);
            Unsubscribe();
        }

        private void Update()
        {
            if (!configured) return;
            if (FinishCameraActive)
            {
                UpdateFinishCamera();
                return;
            }

            if (hudRoot.activeSelf)
                foreach (RaceHudView view in raceHuds.Values) view.Tick(Time.unscaledTime);

            if (useClubMenu && race.CurrentState == RaceManager.RaceState.Racing && !IsPaused &&
                vehicles.Players.Count == 1 && finishCamera.ShouldRecord(Time.unscaledTime))
                RecordRacePositions();

            if (!useClubMenu) ReadPausedSettingsInput();
            if (!useClubMenu) ReadTrackSelectionInput();

            if (countdownHideAt > 0f && Time.unscaledTime >= countdownHideAt)
            {
                OnCountdownChanged(-1);
            }

            if (Time.unscaledTime >= nextHudRefresh)
            {
                nextHudRefresh = Time.unscaledTime + .1f;
                RefreshHudText();
            }

            if (showResultsAt > 0f && !HoldingResults)
            {
                showResultsAt = 0f;
                if (race.CurrentState == RaceManager.RaceState.Finished) ShowResultsModal();
            }

        }

        private void RecordRacePositions()
        {
            LocalPlayer player = vehicles.Players[0];
            if (player.Vehicle != null) finishCamera.Record(player.Racer, player.Vehicle.transform);
            if (ai != null)
                foreach (AIDriverController bot in ai.Drivers)
                    if (bot != null) finishCamera.Record(bot.Racer, bot.transform);
        }

        private void RecordFinish(RacerState racer)
        {
            if (!useClubMenu || vehicles.Players.Count != 1 || racer.FinishPosition != 1) return;
            LocalPlayer player = vehicles.Players[0];
            if (player.Racer == racer && player.Vehicle != null)
                finishCamera.Record(racer, player.Vehicle.transform, true);
            else if (ai != null)
                foreach (AIDriverController bot in ai.Drivers)
                    if (bot != null && bot.Racer == racer)
                    {
                        finishCamera.Record(racer, bot.transform, true);
                        break;
                    }
        }

        internal void StartFinishCamera(bool replay)
        {
            if (!CanOpenPhoto || race.CurrentState != RaceManager.RaceState.Finished ||
                !finishCamera.Open(vehicles.Players[0].ChaseCamera, replay)) return;
            hidePhotoHelp = false;
            captureFrame = -1;
            hudRoot.SetActive(false);
            HideModal();
            finishCameraHelp.text = finishCamera.InTracksideReplay ? "TRACKSIDE REPLAY    ESC / B   RESULTS" :
                replay ? "FINISH HIGHLIGHT    ESC / B   RESULTS" : PhotoInstructions;
            finishCameraHelp.gameObject.SetActive(true);
        }

        private void UpdateFinishCamera()
        {
            if (vehicles.Players.Count != 1 || !vehicles.Players[0].IsConnected)
            {
                CloseFinishCamera();
                return;
            }
            InputDevice device = vehicles.Players[0].Input.PairedDevice;
            Vector2 orbit = Vector2.zero;
            float zoom = 0f;
            bool back = false, toggleHelp = false;
#if !UNITY_WEBGL || UNITY_EDITOR
            bool capture = false;
#endif
            if (device is Keyboard keys)
            {
                orbit = new Vector2((keys.rightArrowKey.isPressed ? 1 : 0) - (keys.leftArrowKey.isPressed ? 1 : 0),
                    (keys.upArrowKey.isPressed ? 1 : 0) - (keys.downArrowKey.isPressed ? 1 : 0));
                zoom = (keys.eKey.isPressed ? 1 : 0) - (keys.qKey.isPressed ? 1 : 0);
                back = keys.escapeKey.wasPressedThisFrame;
                toggleHelp = keys.jKey.wasPressedThisFrame;
#if !UNITY_WEBGL || UNITY_EDITOR
                capture = keys.kKey.wasPressedThisFrame;
#endif
            }
            else if (device is Gamepad pad)
            {
                orbit = pad.rightStick.ReadValue();
                zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                back = pad.buttonEast.wasPressedThisFrame;
                toggleHelp = pad.buttonWest.wasPressedThisFrame;
#if !UNITY_WEBGL || UNITY_EDITOR
                capture = pad.buttonNorth.wasPressedThisFrame;
#endif
            }
            bool replay = finishCamera.InReplay;
            if (back || !finishCamera.Update(replay ? Vector2.zero : orbit, replay ? 0f : zoom))
            {
                CloseFinishCamera();
                return;
            }
            if (replay) return;
            if (toggleHelp) hidePhotoHelp = !hidePhotoHelp;
#if !UNITY_WEBGL || UNITY_EDITOR
            if (capture && Time.frameCount > captureFrame + 1)
            {
                captureFrame = Time.frameCount;
                string path = System.IO.Path.Combine(Application.persistentDataPath,
                    $"After Hours RC {DateTime.UtcNow:yyyy-MM-dd HH-mm-ss-fff}.png");
                ScreenCapture.CaptureScreenshot(path);
            }
#endif
            finishCameraHelp.gameObject.SetActive(!hidePhotoHelp && Time.frameCount > captureFrame + 1);
        }

        private void CloseFinishCamera()
        {
            finishCamera.Close();
            finishCameraClosedFrame = Time.frameCount;
            finishCameraHelp.gameObject.SetActive(false);
            hudRoot.SetActive(true);
            ShowResultsModal();
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private const string PhotoInstructions = "PHOTO MODE    ARROWS / RIGHT STICK   ORBIT    Q,E / LT,RT   ZOOM    J / X   HIDE    ESC / B   RESULTS";
#else
        private const string PhotoInstructions = "PHOTO MODE    ARROWS / RIGHT STICK   ORBIT    Q,E / LT,RT   ZOOM    K / Y   SAVE    J / X   HIDE    ESC / B   RESULTS";
#endif

        private void ReadTrackSelectionInput()
        {
            if (race.CurrentState != RaceManager.RaceState.Idle || tracks == null ||
                trackSelectionCommand == null || vehicles.Players.Count == 0 || AnyPlayerDisconnected())
                return;
            for (int i = 0; i < vehicles.Players.Count; i++)
            {
                LocalPlayer player = vehicles.Players[i];
                if (player == null || !player.IsConnected || player.Input == null) continue;
                InputDevice device = player.Input.PairedDevice;
                bool pressed = device is Keyboard keyboard && keyboard.spaceKey.wasPressedThisFrame ||
                               device is Gamepad pad && pad.buttonWest.wasPressedThisFrame;
                if (!pressed) continue;
                if (!trackSelectionCommand(1))
                    trackSelectionMessage = "TRACK CHANGE COULD NOT BE APPLIED — CURRENT TRACK IS ACTIVE";
                else if (trackReady == null)
                    trackSelectionMessage = string.Empty;
                RefreshLobbyText();
                return;
            }
        }

        /// <summary>Setup-only status from the owner of an asynchronous track load.</summary>
        public void SetTrackSelectionMessage(string message)
        {
            trackSelectionMessage = message ?? string.Empty;
            RefreshLobbyText();
        }

        private void OnConfirmRequested(LocalPlayer player)
        {
            // Paused settings have one UI-owned input path, even if gameplay Confirm becomes available.
            if (pauseReason == PauseReason.Manual) return;
            if (AnyPlayerDisconnected()) return;
            if (race.CurrentState == RaceManager.RaceState.Idle) StartRaceFromLobby();
            else if (race.CurrentState == RaceManager.RaceState.Finished) StartRematch();
        }

        private void ReadPausedSettingsInput()
        {
            if (pauseReason != PauseReason.Manual || race.CurrentState != RaceManager.RaceState.Racing ||
                AnyPlayerDisconnected()) return;

            for (int i = 0; i < vehicles.Players.Count; i++)
            {
                LocalPlayer player = vehicles.Players[i];
                if (!player.IsConnected || !player.User.valid) continue;
                foreach (InputDevice device in player.User.pairedDevices)
                {
                    if (!device.added || !device.enabled) continue;
                    bool pressed = device is Keyboard keyboard
                        ? keyboard.enterKey.wasPressedThisFrame
                        : device is Gamepad pad && pad.buttonSouth.wasPressedThisFrame;
                    bool quit = device is Keyboard quitKey
                        ? quitKey.qKey.wasPressedThisFrame
                        : device is Gamepad quitPad && quitPad.buttonNorth.wasPressedThisFrame;
                    if (quit && i == 0)
                    {
                        confirmingQuit = true;
                        ShowManualPauseModal();
                        return;
                    }
                    if (!pressed) continue;
                    if (confirmingQuit)
                    {
                        if (i == 0) ResetToLobby();
                        return;
                    }
                    if (!CanEditPausedSettings(player)) continue;

                    CycleSelectedPausedSetting();
                    selectedSettingsRow = (selectedSettingsRow + 1) % 3;
                    ShowManualPauseModal();
                }
            }
        }

        private void OnBackRequested(LocalPlayer player)
        {
            if (race.CurrentState == RaceManager.RaceState.Finished) ResetToLobby();
        }

        private bool CanEditPausedSettings(LocalPlayer player)
        {
            if (!isActiveAndEnabled || preferences == null || player == null || !player.IsConnected ||
                race.CurrentState != RaceManager.RaceState.Racing || pauseReason != PauseReason.Manual ||
                AnyPlayerDisconnected()) return false;
            for (int i = 0; i < vehicles.Players.Count; i++)
                if (ReferenceEquals(vehicles.Players[i], player)) return true;
            return false;
        }

        private void CycleSelectedPausedSetting()
        {
            switch (selectedSettingsRow)
            {
                case 0:
                    SetPresentationResponseSettings((PresentationResponseLevel)(((int)CameraMotionSetting + 1) % 3),
                        VehicleMotionSetting);
                    break;
                case 1:
                    SetPresentationResponseSettings(CameraMotionSetting,
                        (PresentationResponseLevel)(((int)VehicleMotionSetting + 1) % 3));
                    break;
                default:
                    SetVfxDensitySetting((VfxDensityLevel)(((int)VfxDensitySetting + 1) % 3));
                    break;
            }
        }

        private void OnHandlingModelChanged(LocalPlayer player)
        {
            if (!applyingPreferences && preferences != null)
                preferences.SetRaceHandlingModel(vehicles.RaceHandlingModel);
            RefreshLobbyText();
            RefreshHudText();
        }

        private void OnVehicleFamilyChanged(LocalPlayer player)
        {
            SavePlayerPreferences(player);
            RefreshLobbyText();
            RefreshHudText();
        }

        internal void StartRaceFromLobby()
        {
            if (vehicles.Players.Count == 0 || AnyPlayerDisconnected()) return;
            if (!SelectedTrackAvailable)
            {
                if (trackReady == null || trackReady())
                    trackSelectionMessage = "SELECTED TRACK IS NOT AVAILABLE — CHOOSE AN AVAILABLE TRACK";
                RefreshLobbyText();
                return;
            }
            if (ai != null && !ai.PrepareRaceRoster())
            {
                RefreshLobbyText();
                return;
            }
            vehicles.AllowControllerJoining = false;
            vehicles.SetAllVehiclesEnabled(false);
            if (!race.StartRace())
            {
                ai?.ReleaseBotsForLobby();
                vehicles.AllowControllerJoining = !useClubMenu;
                RefreshLobbyText();
            }
        }

        internal void StartRematch()
        {
            latestResultsBody = null;
            pauseReason = PauseReason.None;
            Time.timeScale = 1f;
            race.ResetRace();
            StartRaceFromLobby();
        }

        internal void ResetToLobby()
        {
            latestResultsBody = null;
            confirmingQuit = false;
            pauseReason = PauseReason.None;
            Time.timeScale = 1f;
            race.ResetRace();
            ai?.ReleaseBotsForLobby();
        }

        private void OnSelectedBotCountChanged(int count) => RefreshLobbyText();

        private void OnPlayerJoined(LocalPlayer player)
        {
            ApplySavedPlayerPreferences(player);
            RefreshPlayerPresentation();
        }

        private void OnPlayerLeft(int playerIndex)
        {
            RefreshPlayerPresentation();
        }

        private void OnPauseRequested(LocalPlayer player) => ToggleManualPause();

        internal void ToggleManualPause()
        {
            if (Time.frameCount == pauseInputFrame || race.CurrentState != RaceManager.RaceState.Racing ||
                pauseReason == PauseReason.Disconnect)
                return;

            pauseInputFrame = Time.frameCount;
            if (pauseReason == PauseReason.Manual)
            {
                if (confirmingQuit)
                {
                    confirmingQuit = false;
                    ShowManualPauseModal();
                    return;
                }
                pauseReason = PauseReason.None;
                Time.timeScale = 1f;
                vehicles.SetAllVehiclesEnabled(true);
                if (GameManager.Instance != null) GameManager.Instance.ResumeGame();
                HideModal();
            }
            else
            {
                pauseReason = PauseReason.Manual;
                confirmingQuit = false;
                selectedSettingsRow = 0;
                vehicles.SetAllVehiclesEnabled(false);
                if (GameManager.Instance != null) GameManager.Instance.PauseGame();
                else Time.timeScale = 0f;
                ShowManualPauseModal();
            }
        }

        internal void BeginQuitConfirmation()
        {
            if (IsManuallyPaused) confirmingQuit = true;
        }

        private void ShowManualPauseModal()
        {
            if (useClubMenu)
            {
                HideModal();
                return;
            }
            if (confirmingQuit)
            {
                ShowModal("QUIT RACE?", "Return to setup and end this race.",
                    "ENTER / A / CROSS   QUIT RACE\nESC / MENU / START   BACK");
                return;
            }
            string recoveryLine = string.IsNullOrEmpty(PreferenceRecoveryMessage)
                ? string.Empty
                : $"\nNOTICE  {PreferenceRecoveryMessage}";
            string responseLine = $"\n{(selectedSettingsRow == 0 ? "> " : "  ")}CAMERA MOTION  {GetResponseLabel(CameraMotionSetting)}" +
                $"\n{(selectedSettingsRow == 1 ? "> " : "  ")}VEHICLE MOTION  {GetResponseLabel(VehicleMotionSetting)}";
            string vfxLine = $"\n{(selectedSettingsRow == 2 ? "> " : "  ")}VFX DENSITY  {GetVfxDensityLabel(VfxDensitySetting)}";
            ShowModal("RACE PAUSED / SETTINGS",
                "DRIVING AND THE WORKSHOP CLOCK ARE SUSPENDED." + responseLine + vfxLine + recoveryLine,
                "ENTER / A / CROSS   CYCLE VALUE, THEN NEXT ROW\nQ / Y / TRIANGLE   QUIT RACE\nESC / MENU / START   RESUME");
        }

        private void OnControllerConnectionChanged(LocalPlayer player)
        {
            if (player.IsConnected)
            {
                if (AnyPlayerDisconnected())
                {
                    ShowDisconnectPrompt();
                    if (race.CurrentState == RaceManager.RaceState.Idle) RefreshLobbyText();
                }
                else
                {
                    if (pauseReason == PauseReason.Disconnect && race.CurrentState == RaceManager.RaceState.Racing)
                    {
                        pauseReason = PauseReason.None;
                        Time.timeScale = 1f;
                        vehicles.SetAllVehiclesEnabled(true);
                        if (GameManager.Instance != null) GameManager.Instance.ResumeGame();
                        HideModal();
                    }
                    else if (race.CurrentState == RaceManager.RaceState.Idle)
                    {
                        pauseReason = PauseReason.None;
                        HideModal();
                        RefreshLobbyText();
                    }
                    else if (race.CurrentState == RaceManager.RaceState.Finished)
                    {
                        pauseReason = PauseReason.None;
                        ShowResultsModal();
                    }
                }
                return;
            }

            if (race.CurrentState == RaceManager.RaceState.Countdown)
            {
                race.ResetRace();
            }
            if (race.CurrentState == RaceManager.RaceState.Racing)
            {
                pauseReason = PauseReason.Disconnect;
                vehicles.SetAllVehiclesEnabled(false);
                if (GameManager.Instance != null) GameManager.Instance.PauseGame();
                else Time.timeScale = 0f;
            }
            ShowDisconnectPrompt();
            RefreshLobbyText();
        }

        private bool AnyPlayerDisconnected()
        {
            for (int i = 0; i < vehicles.Players.Count; i++)
                if (!vehicles.Players[i].IsConnected) return true;
            return false;
        }

        private void ApplyRaceState(RaceManager.RaceState state)
        {
            if (!configured) return;
            switch (state)
            {
                case RaceManager.RaceState.Idle:
                    soloRecordKey = null;
                    finishCamera.Reset();
                    finishCameraHelp.gameObject.SetActive(false);
                    RaceWinner = null;
                    latestResultsBody = null;
                    showResultsAt = 0f;
                    Array.Clear(combatCallouts, 0, combatCallouts.Length);
                    Array.Clear(combatCalloutUntil, 0, combatCalloutUntil.Length);
                    CurrentPage = vehicles.Players.Count == 0 ? DemoFlowPage.Title : DemoFlowPage.Setup;
                    vehicles.AllowControllerJoining = !useClubMenu;
                    vehicles.SetAllVehiclesEnabled(true);
                    lobbyPanel.SetActive(!useClubMenu);
                    hudRoot.SetActive(false);
                    OnCountdownChanged(-1);
                    if (!AnyPlayerDisconnected()) HideModal();
                    RefreshLobbyText();
                    break;
                case RaceManager.RaceState.Countdown:
                    CurrentPage = DemoFlowPage.Race;
                    vehicles.AllowControllerJoining = false;
                    lobbyPanel.SetActive(false);
                    hudRoot.SetActive(true);
                    BindSoloRecord();
                    HideModal();
                    RefreshHudText();
                    break;
                case RaceManager.RaceState.Racing:
                    CurrentPage = DemoFlowPage.Race;
                    vehicles.AllowControllerJoining = false;
                    lobbyPanel.SetActive(false);
                    hudRoot.SetActive(true);
                    if (pauseReason == PauseReason.None) vehicles.SetAllVehiclesEnabled(true);
                    RefreshHudText();
                    break;
                case RaceManager.RaceState.Finished:
                    CurrentPage = DemoFlowPage.Results;
                    vehicles.AllowControllerJoining = false;
                    vehicles.SetAllVehiclesEnabled(false);
                    Time.timeScale = 0f;
                    OnCountdownChanged(-1);
                    break;
            }
        }

        private void OnCountdownChanged(int number)
        {
            countdown = number;
            countdownHideAt = number == 0 ? Time.unscaledTime + .9f : -1f;
            foreach (RaceHudView view in raceHuds.Values)
            {
                if (number > 0) view.SetVenueTitle(tracks?.SelectedTrack?.DisplayName,
                    race.RaceFormat == TrackRaceFormat.Circuit ? race.TotalLaps : 0);
                view.SetCountdown(number);
            }
        }

        private void OnRaceCompleted(IReadOnlyList<RacerState> standings)
        {
            pauseReason = PauseReason.None;
            CurrentPage = DemoFlowPage.Results;
            RefreshHudText();
            RaceWinner = standings.Count > 0 ? standings[0].DisplayName : null;
            StringBuilder results = new StringBuilder(216);
            for (int i = 0; i < standings.Count; i++)
            {
                RacerState racer = standings[i];
                results.Append(i + 1).Append("  ").Append(racer.DisplayName.ToUpperInvariant())
                    .Append("      ").Append(FormatTime(racer.FinishTime));
                if (raceHuds.TryGetValue(racer.PlayerIndex, out RaceHudView view) && view.BestLapTime is { } best)
                    results.Append("    BEST ").Append(best);
                results.AppendLine();
            }
            if (soloRecordKey != null && vehicles.Players.Count == 1 &&
                raceHuds.TryGetValue(vehicles.Players[0].PlayerIndex, out RaceHudView soloHud))
            {
                if (soloHud.PersonalBestResult is { } comparison) results.AppendLine().AppendLine(comparison);
                RacerState racer = vehicles.Players[0].Racer;
                int record = hasTimingSplit && race.RaceFormat == TrackRaceFormat.Circuit
                    ? RaceTimingDisplay.Centiseconds(racer.BestLapTime) : soloHud.RecordCandidateCentiseconds;
                preferences.SetRaceRecord(soloRecordKey, record,
                    RaceTimingDisplay.Centiseconds(racer.BestLapTimingSplitSeconds));
            }
            latestResultsBody = results.ToString();
            foreach (LocalPlayer player in vehicles.Players)
            {
                if (!useClubMenu || !LocalRaceSpectator.IsHoldingFinish(race, player.Racer)) continue;
                showResultsAt = Mathf.Max(showResultsAt, Time.unscaledTime + LocalRaceSpectator.FinishHoldSeconds -
                    (race.ElapsedTime - player.Racer.FinishTime));
            }
            if (!HoldingResults) ShowResultsModal();
        }

        private void ShowResultsModal()
        {
            if (FinishCameraActive || string.IsNullOrEmpty(latestResultsBody)) return;
            ShowModal("FINAL BOARD", latestResultsBody, "ENTER / A   REMATCH     ESC / B   LOBBY");
        }

        private void RefreshPlayerPresentation()
        {
            if (hudRoot == null) return;
            foreach (RaceHudView view in raceHuds.Values)
            {
                view.Root.SetActive(false);
                Destroy(view.Root);
            }
            raceHuds.Clear();

            int count = vehicles.Players.Count;
            for (int index = 0; index < count; index++)
            {
                int slot = vehicles.Players[index].PlayerIndex;
                var view = new RaceHudView(hudRoot.transform, $"Player_{slot + 1}_HUD", slot, index, count);
                view.SetCourse(hudCourse);
                view.SetCountdown(countdown);
                raceHuds.Add(slot, view);
            }
            RebuildLobbyPortraits();
            RefreshHudText();
            RefreshLobbyText();
        }

        private void RefreshHudText()
        {
            if (vehicles == null) return;
            int total = race.Racers.Count;
            int laps = race.RaceFormat == TrackRaceFormat.Circuit ? race.TotalLaps : 0;
            float elapsed = race.ElapsedTime;
            bool showDrivers = race.CurrentState == RaceManager.RaceState.Countdown;
            foreach (LocalPlayer player in vehicles.Players)
            {
                int slot = player.PlayerIndex;
                if (!raceHuds.TryGetValue(slot, out RaceHudView view)) continue;
                if (player.Vehicle == null || player.ChaseCamera == null) continue;
                RacerState racer = player.Racer;
                view.SetDriver(player.FamilyVisual?.FamilyId ?? VehicleFamilyCatalog.DefaultId,
                    player.Vehicle.SelectedHandlingModel, showDrivers);
                string status = !player.IsConnected ? "INPUT LOST"
                    : racer.IsFinished && race.RaceRunning && !LocalRaceSpectator.IsHoldingFinish(race, racer)
                        ? "SPECTATE  ·  TAB/RB NEXT"
                        : null;
                Transform target = player.ChaseCamera.FollowTarget;
                RacerState watched = null;
                if (racer.IsFinished && race.RaceRunning && target != null && target != player.Vehicle.transform)
                    race.TryGetRacer(target.gameObject, out watched);
                view.SetSpectator(watched?.DisplayName, watched?.CurrentLap ?? 0, laps, watched?.CurrentPosition ?? 0, total);
                view.SetRace(racer.CurrentLap, laps, racer.CurrentPosition, total, racer.FinishPosition,
                    racer.LapElapsedAt(elapsed), racer.IsFinished ? racer.FinishTime : elapsed, status,
                    racer.NextCheckpointIndex, race.CheckpointCount, hasTimingSplit,
                    racer.TimingSplitLap, racer.TimingSplitSeconds);
                heldWeapons.TryGetValue(slot, out WeaponKind weapon);
                view.SetItem(weapon, Time.unscaledTime < combatCalloutUntil[slot] ? combatCallouts[slot] : null,
                    race.RaceRunning && !racer.IsFinished, race.RaceRunning);
                view.SetTelemetry(player.Vehicle.CurrentSpeed, player.Vehicle.EngineRpm);
                bool navigate = race.RaceRunning && (!racer.IsFinished || watched != null);
                Transform focused = watched != null ? target : player.Vehicle.transform;
                nearbyRacers.Clear();
                if (navigate) CollectRivalPositions(focused);
                view.SetNavigation(focused.position, player.Vehicle.PresentationVelocity,
                    (watched ?? racer).NextCheckpointIndex, nearbyRacers, elapsed, navigate,
                    !IsPaused && player.IsConnected && !racer.IsFinished);
            }
        }

        private void CollectRivalPositions(Transform focused)
        {
            foreach (LocalPlayer other in vehicles.Players)
                if (!other.Racer.IsFinished && other.Vehicle != null && other.Vehicle.transform != focused)
                    nearbyRacers.Add(other.Vehicle.transform.position);
            if (ai == null) return;
            foreach (AIDriverController bot in ai.Drivers)
                if (bot != null && bot.transform != focused && bot.Racer is { IsFinished: false })
                    nearbyRacers.Add(bot.transform.position);
        }

        private void BindSoloRecord()
        {
            soloRecordKey = null;
            foreach (RaceHudView view in raceHuds.Values) view.SetPersonalRecord(0);
            TrackDefinition track = tracks?.SelectedTrack;
            if (preferences == null || track == null || vehicles.Players.Count != 1) return;
            LocalPlayer seat = vehicles.Players[0];
            if (!raceHuds.TryGetValue(seat.PlayerIndex, out RaceHudView hud)) return;
            VehicleFamilyId family = seat.FamilyVisual?.FamilyId ?? VehicleFamilyCatalog.DefaultId;
            soloRecordKey = $"{track.Id}/{track.ContentRevision}/{(int)family}/{(int)seat.Vehicle.SelectedHandlingModel}/{(int)track.RaceFormat}";
            int record = preferences.GetRaceRecord(soloRecordKey, out int splitRecord);
            hud.SetPersonalRecord(record, splitRecord);
        }

        private void RefreshLobbyText()
        {
            if (lobbyPlayers == null || vehicles == null) return;
            bool titlePage = vehicles.Players.Count == 0;
            if (race.CurrentState == RaceManager.RaceState.Idle)
                CurrentPage = titlePage ? DemoFlowPage.Title : DemoFlowPage.Setup;
            lobbyTitle.text = titlePage ? "AFTER-HOURS RC CLUB" : "SET UP YOUR TEST RUN";
            TrackDefinition selectedTrack = tracks?.SelectedTrack;
            string raceFormatLabel = selectedTrack?.RaceFormatLabel ?? $"{race.TotalLaps} LAPS";
            lobbySubtitle.text = titlePage
                ? $"{(selectedTrack?.DisplayName ?? "WORKBENCH CIRCUIT")}  /  1–4 LOCAL DRIVERS"
                : $"CHOOSE CAR, SHARED HANDLING, AND TRACK  /  {raceFormatLabel}";
            StringBuilder builder = new StringBuilder(240);
            if (!string.IsNullOrEmpty(PreferenceRecoveryMessage))
                builder.Append("NOTICE: ").AppendLine(PreferenceRecoveryMessage).AppendLine();
            if (titlePage)
            {
                builder.AppendLine("A NEIGHBORHOOD TEST NIGHT IS READY.");
                builder.AppendLine("ENTER   JOIN WITH KEYBOARD");
                builder.AppendLine("MENU / START   JOIN WITH A GAMEPAD");
                builder.AppendLine("F8   ONLINE CONNECTION (KEYBOARD)");
                builder.AppendLine("F9   CREATE OR EDIT A LOCAL TRACK (MOUSE + KEYBOARD)");
                builder.AppendLine("ADD UP TO FOUR LOCAL DRIVERS, THEN PICK A CAR AND HANDLING MODEL.");
                lobbyPlayers.text = builder.ToString();
                return;
            }
            else
            {
                for (int i = 0; i < vehicles.Players.Count; i++)
                {
                    LocalPlayer player = vehicles.Players[i];
                    DriverPersonaDefinition persona = DriverPersonaCatalog.GetForPlayerSlot(player.PlayerIndex);
                    if (GetPortraitTexture(persona) != null) builder.Append("    ");
                    builder.Append("P").Append(player.PlayerIndex + 1).Append("  ")
                        .Append(player.Input.IsKeyboardPlayer ? "KEYBOARD  " : "GAMEPAD  ")
                        .Append(HandlingModelCatalog.GetPublicLabel(player.Vehicle.SelectedHandlingModel)).Append("  ")
                        .Append(player.IsConnected ? "READY  " : "RECONNECT DEVICE  ")
                        .Append(GetVehicleFamilyLabel(player)).Append("   ")
                        .Append(persona.Callsign).AppendLine();
                }
                if (selectedTrack != null)
                {
                    builder.Append("TRACK  ").Append(selectedTrack.DisplayName).Append("  [")
                        .Append(!SelectedTrackAvailable && selectedTrack.IsAvailable ? "LOADING" :
                            selectedTrack.IsAvailable ? "AVAILABLE" : "UNAVAILABLE").Append("]  ")
                        .Append(raceFormatLabel).Append("  /  ").Append(selectedTrack.FlowDescription)
                        .AppendLine("  [SPACE / X-SQUARE]");
                    if (!string.IsNullOrEmpty(trackSelectionMessage))
                        builder.Append("NOTICE: ").AppendLine(trackSelectionMessage);
                }
                else builder.AppendLine();
                if (AnyPlayerDisconnected()) builder.Append("RECONNECT BEFORE STARTING");
                else if (SelectedTrackAvailable)
                    builder.Append("ENTER / A / CROSS   START ")
                        .Append(selectedTrack?.RaceFormat == TrackRaceFormat.PointToPoint
                            ? "POINT-TO-POINT RACE" : $"{selectedTrack?.LapCount ?? race.TotalLaps}-LAP RACE");
                else builder.Append(trackReady != null && !trackReady()
                    ? "START LOCKED — WAIT FOR TRACK TO LOAD"
                    : "START LOCKED — TRACK UNAVAILABLE");
                if (ai != null)
                {
                    builder.AppendLine().Append("AI TEST CARS  ").Append(ai.SelectedBotCount)
                        .Append(" / ").Append(ai.MaximumSelectableBots)
                        .Append("   [B / L3 CYCLE]");
                    if (!string.IsNullOrEmpty(ai.LastRosterError))
                        builder.AppendLine().Append("NOTICE: ").Append(ai.LastRosterError);
                }
            }
            builder.AppendLine();
            builder.Append("FEEDBACK  CAMERA ").Append(GetResponseLabel(CameraMotionSetting)).Append("   VEHICLE ")
                .Append(GetResponseLabel(VehicleMotionSetting)).Append("   VFX ")
                .Append(GetVfxDensityLabel(VfxDensitySetting)).AppendLine("  [PAUSE MENU]");
            builder.Append("LOBBY CAR: UP/DOWN OR W/S   GAMEPAD DPAD UP/DOWN\n" +
                           "RACE MODEL: LEFT/RIGHT OR Q/E   PAD DPAD OR LB/RB\n" +
                           "AI TEST CARS: B / L3   LEAVE LOBBY: ESC / VIEW\n" +
                           "DRIVE: WASD/ARROWS, SHIFT BRAKE   GAMEPAD RT/LT, STICK, A BRAKE\n" +
                           "FIRE: SPACE / X   RECOVER: R / Y   PAUSE: ESC / MENU");
            lobbyPlayers.text = builder.ToString();
        }

        private static string GetResponseLabel(PresentationResponseLevel level) => level switch
        {
            PresentationResponseLevel.Off => "OFF",
            PresentationResponseLevel.Reduced => "REDUCED",
            _ => "FULL"
        };

        private static string GetVfxDensityLabel(VfxDensityLevel level) => level switch
        {
            VfxDensityLevel.Off => "OFF",
            VfxDensityLevel.Reduced => "REDUCED",
            _ => "FULL"
        };

        private void RebuildLobbyPortraits()
        {
            for (int i = 0; i < lobbyPortraits.Count; i++)
                if (lobbyPortraits[i] != null) Destroy(lobbyPortraits[i].gameObject);
            lobbyPortraits.Clear();
            if (portraitAtlas == null || lobbyPortraitRoot == null || vehicles == null) return;

            for (int i = 0; i < vehicles.Players.Count; i++)
            {
                LocalPlayer player = vehicles.Players[i];
                DriverPersonaDefinition persona = DriverPersonaCatalog.GetForPlayerSlot(player.PlayerIndex);
                Texture portraitTexture = GetPortraitTexture(persona);
                if (portraitTexture == null) continue;
                RawImage portrait = CreatePortrait($"LobbyPortrait_P{player.PlayerIndex + 1}",
                    lobbyPortraitRoot.transform, portraitTexture, persona.PortraitUv);
                RectTransform portraitRect = portrait.rectTransform;
                portraitRect.anchorMin = new Vector2(0f, 1f);
                portraitRect.anchorMax = new Vector2(0f, 1f);
                portraitRect.pivot = new Vector2(0f, 1f);
                portraitRect.anchoredPosition = new Vector2(0f, -i * 35f);
                portraitRect.sizeDelta = new Vector2(32f, 32f);
                lobbyPortraits.Add(portrait);
            }
        }

        private Texture GetPortraitTexture(DriverPersonaDefinition persona)
        {
            return persona == null || portraitAtlas == null
                ? null
                : portraitAtlas.GetTexture(persona.PortraitSheet);
        }

        private static string GetVehicleFamilyLabel(LocalPlayer player)
        {
            return player?.FamilyVisual == null
                ? "VEHICLE ?"
                : VehicleFamilyCatalog.GetPublicLabel(player.FamilyVisual.FamilyId);
        }

        private void ShowDisconnectPrompt()
        {
            StringBuilder lost = new StringBuilder();
            for (int i = 0; i < vehicles.Players.Count; i++)
                if (!vehicles.Players[i].IsConnected)
                    lost.Append("PLAYER ").Append(vehicles.Players[i].PlayerIndex + 1).AppendLine(" INPUT DEVICE DISCONNECTED");
            ShowModal("INPUT CHECK", lost.ToString(), "RECONNECT THE SAME DEVICE TO CONTINUE");
        }

        private void ShowModal(string heading, string body, string footer)
        {
            modalHeading.text = heading;
            modalBody.text = body;
            modalFooter.text = footer;
            modalPanel.SetActive(true);
        }

        private void HideModal()
        {
            if (modalPanel != null) modalPanel.SetActive(false);
        }

        private void BuildInterface()
        {
            if (canvas != null) return;
            GameObject canvasObject = new GameObject("LocalRace_UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;

            hudRoot = CreateUiObject("SplitHUD", canvas.transform);
            Stretch(hudRoot.GetComponent<RectTransform>());

            finishCameraHelp = CreateText("Finish Camera Controls", canvas.transform, 22f, ClubMenuView.Cream,
                TextAlignmentOptions.Center, FontStyles.Bold);
            RectTransform help = finishCameraHelp.rectTransform;
            help.anchorMin = new Vector2(.05f, 0f);
            help.anchorMax = new Vector2(.95f, .11f);
            help.offsetMin = help.offsetMax = Vector2.zero;
            var helpOutline = finishCameraHelp.gameObject.AddComponent<Outline>();
            helpOutline.effectColor = ClubMenuView.Ink;
            helpOutline.effectDistance = new Vector2(2f, -2f);
            finishCameraHelp.gameObject.SetActive(false);

            lobbyPanel = CreatePanel("Lobby", canvas.transform, new Color(.035f, .045f, .045f, .92f));
            RectTransform lobbyRect = lobbyPanel.GetComponent<RectTransform>();
            lobbyRect.anchorMin = new Vector2(.18f, .17f);
            lobbyRect.anchorMax = new Vector2(.82f, .83f);
            lobbyRect.offsetMin = Vector2.zero;
            lobbyRect.offsetMax = Vector2.zero;
            CreateTapeStrip(lobbyPanel.transform, new Color(.96f, .64f, .08f, 1f));

            lobbyTitle = CreateText("Title", lobbyPanel.transform, 62f, new Color(.98f, .7f, .12f),
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            lobbyTitle.text = "AFTER-HOURS RC CLUB";
            lobbyTitle.rectTransform.anchorMin = new Vector2(0f, .76f);
            lobbyTitle.rectTransform.anchorMax = new Vector2(1f, .98f);
            lobbyTitle.rectTransform.offsetMin = new Vector2(55f, 0f);
            lobbyTitle.rectTransform.offsetMax = new Vector2(-40f, 0f);

            lobbySubtitle = CreateText("Subtitle", lobbyPanel.transform, 25f, new Color(.72f, .84f, .82f),
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            lobbySubtitle.text = "WORKBENCH CIRCUIT  /  1–4 LOCAL DRIVERS";
            lobbySubtitle.rectTransform.anchorMin = new Vector2(0f, .68f);
            lobbySubtitle.rectTransform.anchorMax = new Vector2(1f, .78f);
            lobbySubtitle.rectTransform.offsetMin = new Vector2(58f, 0f);
            lobbySubtitle.rectTransform.offsetMax = new Vector2(-40f, 0f);

            lobbyPlayers = CreateText("PlayersAndControls", lobbyPanel.transform, 29f, Color.white,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            lobbyPlayers.enableAutoSizing = true;
            lobbyPlayers.fontSizeMin = 22f;
            lobbyPlayers.fontSizeMax = 29f;
            lobbyPlayers.rectTransform.anchorMin = new Vector2(0f, .06f);
            lobbyPlayers.rectTransform.anchorMax = new Vector2(1f, .66f);
            lobbyPlayers.rectTransform.offsetMin = new Vector2(58f, 10f);
            lobbyPlayers.rectTransform.offsetMax = new Vector2(-45f, -10f);

            lobbyPortraitRoot = CreateUiObject("LobbyPortraits", lobbyPanel.transform);
            RectTransform lobbyPortraitRect = lobbyPortraitRoot.GetComponent<RectTransform>();
            lobbyPortraitRect.anchorMin = new Vector2(0f, .06f);
            lobbyPortraitRect.anchorMax = new Vector2(1f, .66f);
            lobbyPortraitRect.offsetMin = new Vector2(58f, 10f);
            lobbyPortraitRect.offsetMax = new Vector2(-45f, -10f);

            modalPanel = CreatePanel("Modal", canvas.transform, new Color(.035f, .045f, .045f, .96f));
            RectTransform modalRect = modalPanel.GetComponent<RectTransform>();
            modalRect.anchorMin = new Vector2(.25f, .25f);
            modalRect.anchorMax = new Vector2(.75f, .75f);
            modalRect.offsetMin = Vector2.zero;
            modalRect.offsetMax = Vector2.zero;
            CreateTapeStrip(modalPanel.transform, new Color(.76f, .12f, .1f, 1f));

            modalHeading = CreateText("Heading", modalPanel.transform, 54f, new Color(.98f, .7f, .12f),
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            modalHeading.rectTransform.anchorMin = new Vector2(0f, .72f);
            modalHeading.rectTransform.anchorMax = new Vector2(1f, .98f);
            modalHeading.rectTransform.offsetMin = new Vector2(48f, 0f);
            modalHeading.rectTransform.offsetMax = new Vector2(-35f, 0f);
            modalBody = CreateText("Body", modalPanel.transform, 32f, Color.white,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            modalBody.rectTransform.anchorMin = new Vector2(0f, .22f);
            modalBody.rectTransform.anchorMax = new Vector2(1f, .72f);
            modalBody.rectTransform.offsetMin = new Vector2(48f, 0f);
            modalBody.rectTransform.offsetMax = new Vector2(-35f, 0f);
            modalFooter = CreateText("Footer", modalPanel.transform, 24f, new Color(.72f, .84f, .82f),
                TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            modalFooter.rectTransform.anchorMin = new Vector2(0f, .04f);
            modalFooter.rectTransform.anchorMax = new Vector2(1f, .23f);
            modalFooter.rectTransform.offsetMin = new Vector2(48f, 0f);
            modalFooter.rectTransform.offsetMax = new Vector2(-35f, 0f);
            modalPanel.SetActive(false);
        }

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            GameObject item = new GameObject(name, typeof(RectTransform));
            item.transform.SetParent(parent, false);
            return item;
        }

        private static GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(parent, false);
            Image image = panel.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return panel;
        }

        private static TextMeshProUGUI CreateText(string name, Transform parent, float size, Color color,
            TextAlignmentOptions alignment, FontStyles style)
        {
            GameObject item = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            item.transform.SetParent(parent, false);
            TextMeshProUGUI text = item.GetComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.fontStyle = style;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static RawImage CreatePortrait(string name, Transform parent, Texture texture, Rect uvRect)
        {
            GameObject item = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            item.transform.SetParent(parent, false);
            RawImage portrait = item.GetComponent<RawImage>();
            portrait.texture = texture;
            portrait.uvRect = uvRect;
            portrait.color = Color.white;
            portrait.raycastTarget = false;
            return portrait;
        }

        private static void CreateTapeStrip(Transform parent, Color color)
        {
            GameObject strip = CreatePanel("TapeStrip", parent, color);
            RectTransform rect = strip.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(.5f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, 14f);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public static string FormatTime(float seconds) => RaceTimingDisplay.FormatTime(seconds);

        private void ApplySavedPlayerPreferences(LocalPlayer player)
        {
            if (preferences == null || player == null) return;
            applyingPreferences = true;
            try
            {
                HandlingModelId desiredHandling = preferences.RaceHandlingModel;
                if (player.Vehicle.SelectedHandlingModel != desiredHandling)
                    vehicles.TryCycleHandlingModel(player.PlayerIndex, 1);

                VehicleFamilyId desiredFamily = preferences.GetVehicleFamily(player.PlayerIndex);
                for (int attempt = 0; attempt < VehicleFamilyCatalog.Count &&
                     player.FamilyVisual != null && player.FamilyVisual.FamilyId != desiredFamily; attempt++)
                    if (!vehicles.TryCycleVehicleFamily(player.PlayerIndex, 1)) break;

                if (player.Vehicle.SelectedHandlingModel != desiredHandling || player.FamilyVisual == null ||
                    player.FamilyVisual.FamilyId != desiredFamily)
                    preferences.ReportRecovery("A SAVED PLAYER SETUP COULD NOT BE RESTORED — CURRENT VALUES ARE ACTIVE");
            }
            finally
            {
                applyingPreferences = false;
            }
        }

        private void SavePlayerPreferences(LocalPlayer player)
        {
            if (applyingPreferences || preferences == null || player?.FamilyVisual == null) return;
            preferences.SetPlayerSelection(player.PlayerIndex, player.Vehicle.SelectedHandlingModel,
                player.FamilyVisual.FamilyId);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (pauseReason != PauseReason.None) Time.timeScale = 1f;
        }
    }
}
