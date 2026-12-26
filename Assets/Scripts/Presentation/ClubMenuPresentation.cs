using UnityEngine;
using UnityEngine.InputSystem;
using Core;
using Vehicle;
using static Presentation.ClubMenuView;

namespace Presentation
{
    public interface IClubOnlineMenu
    {
        bool IsOpen { get; }
        bool ShowsScreen { get; }
        string ReturnMessage { get; }
        void Open(bool host);
        void Draw(ClubMenuView view);
        void Back();
    }

    /// <summary>Routes the front end into the existing local race and Relay owners.</summary>
    public sealed class ClubMenuPresentation : MonoBehaviour
    {
        private enum ScreenPage { Main, Multiplayer, Options, RaceSfx, LocalLobby, Tracks, Cars }

        private GameBootstrap game;
        private ClubMenuView view;
        private ClubMenuPreview previewStage;
        private ScreenPage page;
        private bool solo;
        private bool showedPause;
        private int carSeat;
        private string notice;
        private string pickerNotice;
        private VehicleManager Vehicles => game.VehicleManager;
        private RaceManager Race => game.RaceManager;
        private LocalRacePresentation Local => game.Presentation;
        private LocalPlayer HostSeat => Vehicles.Players.Count > 0 ? Vehicles.Players[0] : null;
        private LocalPlayer CarSeat => FindSeat(carSeat);
        public IClubOnlineMenu Online { get; set; }
        public bool CanOpenTrackEditor => page == ScreenPage.Main && Online?.IsOpen != true;
        public string ActiveMenu => view?.Page;

        public void Configure(GameBootstrap bootstrap)
        {
            game = bootstrap;
            previewStage = gameObject.AddComponent<ClubMenuPreview>();
            Vehicles.ClubMenuOwnsInput = true;
            Local.UseClubMenu();
        }

        internal void FocusTrackEditorEntry() => view?.SetFocus("main", "create-track");

        public bool PrepareTrackEditorDrive(Keyboard keyboard)
        {
            if (!TryJoin(keyboard)) return false;
            solo = true;
            OpenCar(HostSeat);
            return true;
        }

        private bool TryJoin(InputDevice device)
        {
            bool previous = Vehicles.AllowControllerJoining;
            Vehicles.AllowControllerJoining = true;
            try
            {
                if (device is Gamepad pad) return Vehicles.TryJoinGamepad(pad, out _);
                return device is Keyboard keyboard && Vehicles.TryJoinKeyboard(keyboard, out _);
            }
            finally { Vehicles.AllowControllerJoining = previous; }
        }

        private void Update()
        {
            if (game == null || game.TrackEditor.IsOpen) return;
            bool online = Online?.IsOpen == true;
            if (!online && Local.OwnsFinishCameraInput)
            {
                view?.Hide();
                return;
            }
            bool paused = !online && Local.IsManuallyPaused;
            if (!online && Local.HoldingResults) return;
            view ??= new ClubMenuView(previewStage);
            if (showedPause != paused)
            {
                showedPause = paused;
                if (paused) view.SetFocus("race-pause", "resume");
                view.Hide();
            }
            if (!online && !paused && Race.CurrentState is not (RaceManager.RaceState.Idle or RaceManager.RaceState.Finished)) return;
            if (view.LastPaintedFrame < Time.frameCount - 1)
            {
                if (ShowsScreen) view.Collect(DrawCurrentScreen);
                else view.Hide();
            }
            if (ShowsScreen && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && view.Click()) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && ReadDevice(keyboard, online)) return;
            foreach (Gamepad pad in Gamepad.all)
                if (ReadDevice(pad, online)) return;
        }

        private bool ReadDevice(InputDevice device, bool online)
        {
            bool up, down, left, right, confirm, back, join, leaveSeat, quit;
            if (device is Keyboard keys)
            {
                up = keys.upArrowKey.wasPressedThisFrame;
                down = keys.downArrowKey.wasPressedThisFrame;
                left = keys.leftArrowKey.wasPressedThisFrame;
                right = keys.rightArrowKey.wasPressedThisFrame;
                confirm = keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame;
                back = keys.escapeKey.wasPressedThisFrame;
                join = confirm;
                leaveSeat = keys.deleteKey.wasPressedThisFrame;
                quit = keys.qKey.wasPressedThisFrame;
            }
            else if (device is Gamepad pad)
            {
                up = pad.dpad.up.wasPressedThisFrame || pad.leftStick.up.wasPressedThisFrame;
                down = pad.dpad.down.wasPressedThisFrame || pad.leftStick.down.wasPressedThisFrame;
                left = pad.dpad.left.wasPressedThisFrame || pad.leftStick.left.wasPressedThisFrame;
                right = pad.dpad.right.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame;
                confirm = pad.buttonSouth.wasPressedThisFrame;
                back = pad.buttonEast.wasPressedThisFrame;
                join = pad.startButton.wasPressedThisFrame;
                leaveSeat = pad.selectButton.wasPressedThisFrame;
                quit = pad.buttonNorth.wasPressedThisFrame;
            }
            else return false;
            if (online)
            {
                if (back) { Online.Back(); view.Hide(); return true; }
                if (!Online.ShowsScreen) return false;
            }
            else
            {
                LocalPlayer player = FindDevice(device);
                if (Local.IsManuallyPaused)
                {
                    if (player?.IsConnected != true || HasDisconnectedSeat()) return false;
                    if (quit && player == HostSeat) { OpenQuitConfirmation(); view.Hide(); return true; }
                    if (back)
                    {
                        // Escape already routes through the paired InputHandler's pause command.
                        if (device is Gamepad) Local.ToggleManualPause();
                        view.Hide();
                        return true;
                    }
                    return Navigate(device, up, down, left, right, confirm);
                }
                if (back && device is Keyboard && Race.CurrentState == RaceManager.RaceState.Idle && HasDisconnectedSeat())
                {
                    Back();
                    view.Hide();
                    return true;
                }
                if (Race.CurrentState == RaceManager.RaceState.Finished)
                {
                    if (player == null || !player.IsConnected || HasDisconnectedSeat()) return false;
                    if (back) { ExitLocalRace(); return true; }
                }
                else if (page == ScreenPage.LocalLobby)
                {
                    if (player == null)
                    {
                        if (back && HostSeat == null)
                        {
                            LeaveLocal();
                            view.Hide();
                            return true;
                        }
                        if (!join) return false;
                        if (TryJoin(device)) notice = null;
                        else notice = "No seat is available for that device.";
                        return true;
                    }
                    if (leaveSeat)
                    {
                        Vehicles.TryLeavePlayer(player.PlayerIndex);
                        view.Hide();
                        return true;
                    }
                    if (player != HostSeat)
                    {
                        if (!confirm || !player.IsConnected) return false;
                        if (view.Focus == "start") StartLocal();
                        else OpenCar(player);
                        view.Hide();
                        return true;
                    }
                }
                else if (page == ScreenPage.Cars && player != CarSeat || page == ScreenPage.Tracks && player != HostSeat)
                    return false;
                if (back) { Back(); view.Hide(); return true; }
            }
            return Navigate(device, up, down, left, right, confirm);
        }

        private bool Navigate(InputDevice device, bool up, bool down, bool left, bool right, bool confirm)
        {
            if (confirm) return view.Confirm(device);
            if (up || down || left || right)
            {
                view.Move(new Vector2(right ? 1 : left ? -1 : 0, down ? 1 : up ? -1 : 0));
                return true;
            }
            return false;
        }

        private LocalPlayer FindDevice(InputDevice device)
        {
            foreach (var player in Vehicles.Players)
                if (player.Input.PairedDevice == device) return player;
            return null;
        }

        private LocalPlayer FindSeat(int slot)
        {
            foreach (var player in Vehicles.Players) if (player.PlayerIndex == slot) return player;
            return null;
        }

        private bool ShowsScreen => game != null && !game.TrackEditor.IsOpen && (Online?.IsOpen == true
            ? Online.ShowsScreen : Local.IsManuallyPaused || (!Local.HoldingResults && !Local.FinishCameraActive &&
                Race.CurrentState is RaceManager.RaceState.Idle or RaceManager.RaceState.Finished));

        private void OnGUI()
        {
            if (ShowsScreen) (view ??= new ClubMenuView(previewStage)).Draw(DrawCurrentScreen,
                overlay: Online?.IsOpen != true && Local.IsManuallyPaused);
            else view?.Hide();
        }

        private void DrawCurrentScreen()
        {
            if (Online?.IsOpen == true) Online.Draw(view);
            else if (Local.IsManuallyPaused) DrawPause();
            else if (Race.CurrentState == RaceManager.RaceState.Finished) DrawResults();
            else DrawLocal();
        }

        private void DrawPause()
        {
            bool confirming = Local.ConfirmingQuit;
            view.OverlayPage(confirming ? "race-quit" : "race-pause");
            var card = new Rect(225, confirming ? 123 : 65, 350, confirming ? 217 : 328);
            view.Card(card, Cream);
            Fill(new Rect(card.x, card.y, card.width, 49), Green);
            Checkers(card.x + 16, card.y + 19, Cream);
            view.Text(new Rect(card.x + 52, card.y, 282, 49), confirming ? "EXIT RACE?" : "RACE PAUSED",
                25, Cream, true);
            string exitLabel = solo ? "Exit to Main Menu" : "Exit to Local Lobby";
            bool hostConnected = HostSeat?.IsConnected == true;
            if (confirming)
            {
                view.Text(new Rect(246, 181, 310, 48), "This ends the current race.", 16, Ink);
                view.Button("stay", new Rect(246, 261, 144, 38), "Stay Paused", Local.ToggleManualPause);
                view.Button("exit", new Rect(400, 261, 154, 38), exitLabel, device =>
                {
                    if (OwnsSeat(HostSeat, device)) ExitLocalRace();
                }, hostConnected);
            }
            else
            {
                view.Button("resume", new Rect(246, 125, 308, 38), "Resume Race", Local.ToggleManualPause);
                view.Button("camera", new Rect(246, 177, 308, 34), "Camera Motion  ·  " + Local.CameraMotionSetting, () =>
                    Local.SetPresentationResponseSettings(Next(Local.CameraMotionSetting), Local.VehicleMotionSetting));
                view.Button("vehicle", new Rect(246, 220, 308, 34), "Vehicle Motion  ·  " + Local.VehicleMotionSetting, () =>
                    Local.SetPresentationResponseSettings(Local.CameraMotionSetting, Next(Local.VehicleMotionSetting)));
                view.Button("vfx", new Rect(246, 263, 308, 34), "VFX Density  ·  " + Local.VfxDensitySetting, () =>
                    Local.SetVfxDensitySetting((VfxDensityLevel)(((int)Local.VfxDensitySetting + 1) % 3)));
                view.Text(new Rect(246, 299, 308, 20), "HOLD C / LB   LOOK BACK", 13, Ink,
                    alignment: TextAnchor.MiddleCenter);
                view.Button("exit", new Rect(246, 322, 308, 36), exitLabel, device =>
                {
                    if (OwnsSeat(HostSeat, device)) OpenQuitConfirmation();
                }, hostConnected);
            }
            view.Text(new Rect(card.x + 12, card.yMax - 27, card.width - 24, 22),
                "A / Enter  Confirm      B / Esc  Back", 13, Ink, alignment: TextAnchor.MiddleCenter);
        }

        private void OpenQuitConfirmation()
        {
            Local.BeginQuitConfirmation();
            view.SetFocus("race-quit", "exit");
        }

        private void ExitLocalRace()
        {
            Local.ResetToLobby();
            if (solo)
            {
                LeaveLocal();
                view.SetFocus("main", "solo");
            }
            else ChangePage(ScreenPage.LocalLobby);
            view.Hide();
        }

        private void DrawLocal()
        {
            switch (page)
            {
                case ScreenPage.Main: DrawMain(); break;
                case ScreenPage.Multiplayer: DrawMultiplayer(); break;
                case ScreenPage.Options: DrawOptions(); break;
                case ScreenPage.RaceSfx: DrawRaceSfx(); break;
                case ScreenPage.LocalLobby: DrawLobby(); break;
                case ScreenPage.Tracks:
                    view.DrawTracks("local-tracks", solo ? "SINGLE PLAYER / TRACK" : "LOCAL SPLIT-SCREEN / TRACK",
                        game.TrackSession.Entries, game.TrackSession.SelectedTrackId,
                        pickerNotice ?? NonEmpty(Local.TrackSelectionMessage), false, true, id =>
                        {
                            if (!game.TrySelectTrack(id)) { pickerNotice = "Wait for the current track load to finish."; return; }
                            pickerNotice = null;
                            if (solo) OpenCar(HostSeat);
                            else page = ScreenPage.LocalLobby;
                        }, Back);
                    break;
                case ScreenPage.Cars: DrawLocalCars(); break;
            }
        }

        private void DrawMain()
        {
            view.ScreenPage("main", string.Empty, string.Empty);
            Tile(new Rect(0, 0, Width, Height), view.Texture("Art/Stage8/WorkbenchSurface", false), Paper);
            Fill(new Rect(0, 0, Width, Height), new Color(0, 0, 0, .24f));
            Tile(new Rect(394, 11, 404, 398), view.Texture("Art/Stage8/CuttingMatRoad", false), Green);
            Border(new Rect(407, 24, 378, 370), Paper, 1);
            view.DrawCarPreview(new Rect(407, 48, 375, 327), VehicleFamilyId.Buggy, false);
            view.Card(new Rect(20, 32, 373, 360), Cream);
            Border(new Rect(30, 42, 353, 340), Ink, 2);
            Texture2D wordmark = view.Texture("wordmark");
            if (wordmark != null) Tile(new Rect(45, 59, 310, 147), wordmark, Color.clear, ScaleMode.ScaleToFit);
            else view.Text(new Rect(50, 57, 315, 143), "AFTER HOURS\nRC CLUB", 48, Ink, true, wrap: true);
            view.MainChoice("solo", new Rect(48, 221, 314, 36), "Single Player", device => EnterLocal(true, device));
            view.MainChoice("multiplayer", new Rect(48, 263, 314, 36), "Multiplayer", _ => ChangePage(ScreenPage.Multiplayer));
            view.MainChoice("options", new Rect(48, 305, 314, 36), "Options", _ => ChangePage(ScreenPage.Options));
            view.MainChoice("create-track", new Rect(48, 352, 314, 28), "Create Track", _ => game.TrackEditor.Open(), secondary: true);
            view.Tape(new Rect(30, 23, 95, 16));
            if (notice != null) view.Text(new Rect(402, 375, 377, 33), notice, 14, Cream, true, wrap: true);
            view.Footer(back: false);
        }

        private void DrawMultiplayer()
        {
            view.ScreenPage("multiplayer", "MULTIPLAYER", "AFTER HOURS RC CLUB");
            view.Card(new Rect(25, 76, 358, 285), Cream);
            view.Card(new Rect(403, 76, 372, 285), Cream);
            view.Tape(new Rect(48, 66, 81, 15));
            view.Text(new Rect(45, 98, 320, 54), "LOCAL SPLIT-SCREEN", 24, Ink, true);
            view.Text(new Rect(45, 158, 307, 53), "Share this screen with up to four drivers.", 16, Ink, wrap: true);
            view.Button("local", new Rect(44, 304, 320, 40), "Open Local Lobby", device => EnterLocal(false, device));
            view.Text(new Rect(423, 98, 332, 54), "ONLINE", 29, Ink, true);
            view.Text(new Rect(423, 158, 332, 53), "Race friends in a private lobby.", 16, Ink, wrap: true);
            view.Button("host", new Rect(423, 251, 330, 40), "Host Private Game", () => Online?.Open(true), Online != null);
            view.Button("join", new Rect(423, 304, 330, 40), "Join by Code", () => Online?.Open(false), Online != null);
            view.Text(new Rect(27, 373, 600, 30), notice ?? Online?.ReturnMessage, 14, Cream, true, wrap: true);
            view.Button("back", new Rect(655, 371, 118, 33), "Back", Back);
            view.Footer();
        }

        private void DrawOptions()
        {
            view.ScreenPage("options", "OPTIONS", "AFTER HOURS RC CLUB");
            DemoFlowPreferences settings = game.DemoPreferences;
            view.Card(new Rect(54, 80, 692, 302), Cream);
            view.Tape(new Rect(78, 73, 83, 14));
            view.Text(new Rect(78, 91, 308, 38), "RACE FEEDBACK", 24, Ink, true);
            view.Text(new Rect(414, 91, 308, 38), "AUDIO MIX", 24, Ink, true);
            view.Button("camera", new Rect(78, 136, 308, 37), "Camera Motion  ·  " + Local.CameraMotionSetting, () =>
                Local.SetPresentationResponseSettings(Next(Local.CameraMotionSetting), Local.VehicleMotionSetting));
            view.Button("vehicle", new Rect(78, 181, 308, 37), "Vehicle Motion  ·  " + Local.VehicleMotionSetting, () =>
                Local.SetPresentationResponseSettings(Local.CameraMotionSetting, Next(Local.VehicleMotionSetting)));
            view.Button("vfx", new Rect(78, 226, 308, 37), "VFX Density  ·  " + Local.VfxDensitySetting, () =>
                Local.SetVfxDensitySetting((VfxDensityLevel)(((int)Local.VfxDensitySetting + 1) % 3)));
            view.Button("vibration", new Rect(78, 271, 308, 37), "Controller Vibration  ·  " + Local.ControllerVibrationSetting, () =>
                Local.SetControllerVibrationSetting(Next(Local.ControllerVibrationSetting)));
            view.Button("master", new Rect(414, 136, 308, 37), $"Master  ·  {settings.MasterVolume}%", () =>
                SetMix(NextVolume(settings.MasterVolume), settings.MusicVolume, settings.EffectsVolume, settings.AmbienceVolume));
            view.Button("music", new Rect(414, 181, 308, 37), $"Music  ·  {settings.MusicVolume}%", () =>
                SetMix(settings.MasterVolume, NextVolume(settings.MusicVolume), settings.EffectsVolume, settings.AmbienceVolume));
            view.Button("effects", new Rect(414, 226, 308, 37), $"Effects  ·  {settings.EffectsVolume}%", () =>
                SetMix(settings.MasterVolume, settings.MusicVolume, NextVolume(settings.EffectsVolume), settings.AmbienceVolume));
            view.Button("ambience", new Rect(414, 271, 308, 37), $"Ambience  ·  {settings.AmbienceVolume}%", () =>
                SetMix(settings.MasterVolume, settings.MusicVolume, settings.EffectsVolume, NextVolume(settings.AmbienceVolume)));
            view.Button("back", new Rect(78, 323, 308, 37), "Back", Back);
            view.Button("race-sfx", new Rect(414, 323, 308, 37), "Race SFX", () => ChangePage(ScreenPage.RaceSfx));
            view.Footer("Change setting");
        }

        private void DrawRaceSfx()
        {
            view.ScreenPage("race-sfx", "RACE SFX", "OPTIONS");
            DemoFlowPreferences settings = game.DemoPreferences;
            view.Card(new Rect(223, 80, 354, 312), Cream);
            view.Tape(new Rect(246, 73, 83, 14));
            view.Button("motor", new Rect(246, 102, 308, 37), $"Motor  ·  {settings.MotorVolume}%", () =>
                SetRaceSfxMix(NextVolume(settings.MotorVolume), settings.TiresVolume, settings.ImpactsVolume, settings.WeaponsVolume));
            view.Button("tires", new Rect(246, 147, 308, 37), $"Tires  ·  {settings.TiresVolume}%", () =>
                SetRaceSfxMix(settings.MotorVolume, NextVolume(settings.TiresVolume), settings.ImpactsVolume, settings.WeaponsVolume));
            view.Button("impacts", new Rect(246, 192, 308, 37), $"Impacts  ·  {settings.ImpactsVolume}%", () =>
                SetRaceSfxMix(settings.MotorVolume, settings.TiresVolume, NextVolume(settings.ImpactsVolume), settings.WeaponsVolume));
            view.Button("weapons", new Rect(246, 237, 308, 37), $"Weapons  ·  {settings.WeaponsVolume}%", () =>
                SetRaceSfxMix(settings.MotorVolume, settings.TiresVolume, settings.ImpactsVolume, NextVolume(settings.WeaponsVolume)));
            view.Button("back", new Rect(246, 302, 308, 37), "Back", Back);
            if (!string.IsNullOrEmpty(settings.RecoveryMessage))
                view.Text(new Rect(246, 343, 308, 40), settings.RecoveryMessage, 12, Ink, wrap: true);
            view.Footer("Change setting");
        }

        private void SetMix(int master, int music, int effects, int ambience)
        {
            game.DemoPreferences.SetAudioMix(master, music, effects, ambience);
            game.ApplyAudioMix();
        }

        private void SetRaceSfxMix(int motor, int tires, int impacts, int weapons)
        {
            game.DemoPreferences.SetRaceSfxMix(motor, tires, impacts, weapons);
            game.ApplyAudioMix();
        }

        private static int NextVolume(int volume) => volume >= 100 ? 0 : Mathf.Min(100, (volume / 25 + 1) * 25);

        private static PresentationResponseLevel Next(PresentationResponseLevel level) =>
            (PresentationResponseLevel)(((int)level + 1) % 3);

        private void EnterLocal(bool single, InputDevice device)
        {
            solo = single;
            device ??= Keyboard.current;
            if (device == null && Gamepad.all.Count > 0) device = Gamepad.all[0];
            if (Vehicles.Players.Count == 0 && !TryJoin(device) && single)
            {
                notice = "Connect a keyboard or controller to race.";
                return;
            }
            if (single) OpenTracks();
            else ChangePage(ScreenPage.LocalLobby);
        }

        private void DrawLobby()
        {
            view.ScreenPage("local", "LOCAL SPLIT-SCREEN", "MULTIPLAYER / LOCAL");
            view.Card(new Rect(24, 64, 429, 329), Cream);
            view.Card(new Rect(472, 64, 304, 329), Cream);
            Fill(new Rect(38, 77, 401, 39), Green);
            Checkers(48, 91, Cream);
            view.Text(new Rect(82, 77, 270, 38), "DRIVERS", 22, Cream, true);
            view.Text(new Rect(343, 77, 87, 38), $"{Vehicles.Players.Count} / 4", 15, Cream, true, TextAnchor.MiddleRight);
            for (int i = 0; i < 4; i++)
            {
                int slot = i;
                LocalPlayer player = FindSeat(slot);
                var rect = new Rect(38, 126 + i * 48, 401, 43);
                if (player == null)
                {
                    Fill(rect, Paper);
                    view.Text(new Rect(rect.x + 8, rect.y, 390, rect.height), $"P{i + 1}  ·  Open  ·  Menu / Start or Enter to join", 14, Ink);
                    continue;
                }
                string host = player == HostSeat ? " · Host" : string.Empty;
                string family = VehicleFamilyCatalog.GetPublicLabel(player.FamilyVisual?.FamilyId ?? VehicleFamilyId.Touring);
                string state = player.IsConnected ? "Ready" : "Reconnect";
                string device = player.Input.IsKeyboardPlayer ? "Keyboard" : "Gamepad";
                view.Button("car-" + slot, rect, $"P{i + 1}{host}   {family} · {device}   {state}", source =>
                {
                    if (OwnsSeat(player, source)) OpenCar(player);
                    else notice = $"Use P{slot + 1}’s device to select their car.";
                }, player.IsConnected);
            }
            view.Button("leave", new Rect(38, 333, 137, 34), "Leave Lobby", LeaveLocal);
            view.Text(new Rect(186, 327, 244, 49), "View / Select or Delete to leave your seat", 12, Ink, wrap: true);
            view.Text(new Rect(487, 71, 275, 42), "RACE SETTINGS", 22, Ink, true);
            var track = game.TrackSession.SelectedTrack;
            view.Button("track", new Rect(487, 125, 274, 37), track.DisplayName, OpenTracks, HostSeat != null);
            view.Button("ai", new Rect(487, 175, 154, 37), "AI opponents  ·  " + game.AIManager.SelectedBotCount,
                () => game.AIManager.TryCycleSelectedBotCount(), HostSeat != null);
            if (track.RaceFormat == TrackRaceFormat.Circuit)
                view.Button("laps", new Rect(651, 175, 110, 37), "Laps · " + Race.TotalLaps, CycleLocalLaps,
                    HostSeat != null && Local.SelectedTrackAvailable);
            view.Button("my-car", new Rect(487, 225, 274, 37), "Change My Car", source => OpenCar(source == null ? HostSeat : FindDevice(source)),
                HostSeat?.IsConnected == true);
            view.Text(new Rect(489, 268, 267, 60), notice ?? StartBlocker() ?? NonEmpty(game.AIManager.LastRosterError) ?? HandlingModelCatalog.GetPublicLabel(Vehicles.RaceHandlingModel),
                14, Rust, true, wrap: true);
            view.Button("start", new Rect(487, 333, 274, 34), "Start Race", StartLocal, StartBlocker() == null);
            view.Footer();
        }

        private bool OwnsSeat(LocalPlayer player, InputDevice device) => device == null ? player == HostSeat : FindDevice(device) == player;

        private void DrawLocalCars()
        {
            LocalPlayer player = CarSeat;
            string model = HandlingModelCatalog.GetPublicLabel(Vehicles.RaceHandlingModel);
            view.DrawCars("local-cars", solo ? "SINGLE PLAYER / CAR" : $"LOCAL SPLIT-SCREEN / P{carSeat + 1}",
                player?.FamilyVisual?.FamilyId ?? VehicleFamilyId.Touring, model,
                pickerNotice ?? (solo ? StartBlocker() ?? NonEmpty(game.AIManager.LastRosterError) : HasDisconnectedSeat() ? "Reconnect the missing device." : null),
                id =>
                {
                    if (player == null || !Vehicles.TrySelectVehicleFamily(carSeat, id))
                        pickerNotice = "Reconnect the missing device to choose a car.";
                    else
                    {
                        pickerNotice = null;
                        if (solo) view.SetFocus("local-cars", "primary");
                        else Back();
                    }
                }, () => SetHandling(HandlingModelId.C), () => SetHandling(HandlingModelId.D),
                solo ? "Start Race" : "Return to Lobby", solo ? StartLocal : Back, !solo || StartBlocker() == null, Back,
                solo ? () => game.AIManager.TryCycleSelectedBotCount() : null, game.AIManager.SelectedBotCount,
                solo && Local.SelectedTrackAvailable && Race.RaceFormat == TrackRaceFormat.Circuit ? CycleLocalLaps : null,
                Race.TotalLaps);
        }

        private void CycleLocalLaps()
        {
            if (!Local.SelectedTrackAvailable || Race.RaceFormat != TrackRaceFormat.Circuit) return;
            Race.TryReconfigureIdleRace(Race.TotalLaps % RaceSession.MaximumSelectableLaps + 1,
                Race.CheckpointCount, Race.RaceFormat);
        }

        private void SetHandling(HandlingModelId model)
        {
            if (Vehicles.RaceHandlingModel != model) Vehicles.TryCycleHandlingModel(carSeat, 1);
        }

        private void DrawResults()
        {
            view.ScreenPage("local-results", "RACE RESULTS", solo ? "SINGLE PLAYER" : "LOCAL SPLIT-SCREEN");
            view.Card(new Rect(151, 73, 498, 324), Cream);
            bool connected = !HasDisconnectedSeat() && Vehicles.Players.Count > 0;
            if (!string.IsNullOrEmpty(Local.RaceWinner))
                view.Text(new Rect(175, 87, 449, 34), "CLUB WINNER  ·  " + Local.RaceWinner, 24, Ink, bold: true);
            view.Text(new Rect(175, 128, 450, 134), Local.ModalBodyText, 18, Ink, wrap: true,
                alignment: TextAnchor.UpperLeft);
            view.Button("rematch", new Rect(175, 329, 208, 39), "Rematch", Local.StartRematch, connected);
            view.Button("back", new Rect(404, 329, 220, 39), solo ? "Back to Main Menu" : "Back to Lobby", ExitLocalRace, connected);
            if (Local.CanOpenPhoto)
            {
                view.Button("highlight", new Rect(175, 281, 208, 35), "Finish Highlight",
                    () => Local.StartFinishCamera(true), connected && Local.CanWatchHighlight);
                view.Button("photo", new Rect(404, 281, 220, 35), "Photo Mode",
                    () => Local.StartFinishCamera(false), connected);
            }
            view.Footer();
        }

        private bool HasDisconnectedSeat()
        {
            foreach (var player in Vehicles.Players) if (!player.IsConnected) return true;
            return false;
        }

        private string StartBlocker()
        {
            if (Vehicles.Players.Count == 0) return "Join a driver to start.";
            foreach (var player in Vehicles.Players)
                if (!player.IsConnected) return $"Reconnect P{player.PlayerIndex + 1}’s device to start.";
            if (!Local.SelectedTrackAvailable) return NonEmpty(Local.TrackSelectionMessage) ?? "Wait for the track to load.";
            return null;
        }

        private static string NonEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

        private void StartLocal()
        {
            if (StartBlocker() == null) Local.StartRaceFromLobby();
        }

        private void OpenTracks()
        {
            pickerNotice = null;
            page = ScreenPage.Tracks;
            view?.SetFocus("local-tracks", "track-" + game.TrackSession.SelectedTrackId);
        }

        private void OpenCar(LocalPlayer player)
        {
            if (player == null) return;
            carSeat = player.PlayerIndex;
            pickerNotice = null;
            page = ScreenPage.Cars;
            view?.SetFocus("local-cars", "car-" + (int)(player.FamilyVisual?.FamilyId ?? VehicleFamilyId.Touring));
        }

        private void ChangePage(ScreenPage target)
        {
            page = target;
            notice = null;
        }

        private void Back()
        {
            switch (page)
            {
                case ScreenPage.Main: return;
                case ScreenPage.Options:
                case ScreenPage.Multiplayer: ChangePage(ScreenPage.Main); break;
                case ScreenPage.RaceSfx: ChangePage(ScreenPage.Options); break;
                case ScreenPage.LocalLobby: LeaveLocal(); break;
                case ScreenPage.Tracks:
                    if (solo) LeaveLocal();
                    else ChangePage(ScreenPage.LocalLobby);
                    break;
                case ScreenPage.Cars:
                    if (solo) OpenTracks();
                    else ChangePage(ScreenPage.LocalLobby);
                    break;
            }
        }

        private void LeaveLocal()
        {
            for (int i = Vehicles.Players.Count - 1; i >= 0; i--)
                Vehicles.TryLeavePlayer(Vehicles.Players[i].PlayerIndex);
            ChangePage(solo ? ScreenPage.Main : ScreenPage.Multiplayer);
        }
    }
}
