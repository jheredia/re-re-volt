using System;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;
using Vehicle;
using static Presentation.ClubMenuView;

namespace ReReVolt.Online.Unity
{
    public sealed partial class OnlineLobbyEntry
    {
        private enum ClubPicker { None, Track, Car }
        private ClubPicker clubPicker;
        private bool clubLeaving;
        private bool clubWasJoined;
        private bool clubHostRequest;
        private string clubReturnMessage;
        private uint clubCarRacer;
        private int clubPendingFamily = -1;
        private bool clubTypedCode;
        private bool ClubRoundInProgress => roundCoordinator != null && roundCoordinator.IsRoundActive &&
            protocol?.Snapshot?.Phase != OnlinePhase.Results;

        bool IClubOnlineMenu.IsOpen => visible;
        bool IClubOnlineMenu.ShowsScreen => visible && (!ClubRoundInProgress || leavePrompt);
        string IClubOnlineMenu.ReturnMessage => clubReturnMessage;

        void IClubOnlineMenu.Open(bool host)
        {
            if (visible || lobby.State != OnlineLobbySession.LobbyState.Idle || bootstrap.VehicleManager.Players.Count != 0) return;
            Open();
            code = string.Empty;
            failure = null;
            clubReturnMessage = null;
            clubWasJoined = false;
            clubLeaving = false;
            clubPendingFamily = -1;
            clubTypedCode = false;
            clubHostRequest = host;
            clubPicker = ClubPicker.None;
            localSlot = 0;
            enteringCode = !host;
            if (host) Connect(true);
        }

        private void UpdateClubMenu()
        {
            if (lobby.State == OnlineLobbySession.LobbyState.Joined) clubWasJoined = true;
            if (lobby.State == OnlineLobbySession.LobbyState.Idle && (clubLeaving || clubWasJoined))
            {
                clubReturnMessage = failure ?? lobby.Message;
                Close();
                return;
            }
            if (lobby.State == OnlineLobbySession.LobbyState.Idle && !clubHostRequest && lobby.Error != OnlineConnectionError.None)
                enteringCode = true;
            if (enteringCode && Keyboard.current?.backspaceKey.wasPressedThisFrame == true && code.Length > 0)
                code = code.Substring(0, code.Length - 1);
            if (protocol?.Snapshot?.Phase != OnlinePhase.Lobby) clubPicker = ClubPicker.None;
            if (clubPendingFamily >= 0 && protocol != null && !protocol.RequestPending)
            {
                var racers = protocol.Snapshot?.Racers;
                var racer = racers == null ? null : Array.Find(racers, candidate => candidate.Id == clubCarRacer);
                if (racer?.VehicleFamily == clubPendingFamily && clubPicker == ClubPicker.Car)
                    clubPicker = ClubPicker.None;
                clubPendingFamily = -1;
            }
        }

        void IClubOnlineMenu.Back()
        {
            if (!visible) return;
            if (ClubRoundInProgress)
            {
                leavePrompt = !leavePrompt;
                roundCoordinator.SetLocalControlsSuspended(leavePrompt);
            }
            else if (clubPicker != ClubPicker.None) clubPicker = ClubPicker.None;
            else if (lobby.State == OnlineLobbySession.LobbyState.Joined) LeaveClub();
            else if (lobby.State == OnlineLobbySession.LobbyState.Idle)
            {
                clubReturnMessage = failure ?? (lobby.Error != OnlineConnectionError.None ? lobby.Message : null);
                Close();
            }
            else
            {
                clubLeaving = true;
                lobby.Cancel();
            }
        }

        private void LeaveClub()
        {
            clubLeaving = true;
            clubPicker = ClubPicker.None;
            leavePrompt = false;
            failure = null;
            Leave();
        }

        void IClubOnlineMenu.Draw(ClubMenuView view)
        {
            if (ClubRoundInProgress && leavePrompt)
            {
                DrawOnlineMessage(view, "LEAVE THIS SESSION?", "Your cars receive neutral controls while this menu is open.",
                    "Leave Session", LeaveClub, "Resume Race", () => ((IClubOnlineMenu)this).Back());
                return;
            }
            if (enteringCode) { DrawJoinCode(view); return; }
            if (lobby.State != OnlineLobbySession.LobbyState.Joined || protocol?.Snapshot == null)
            {
                bool retry = lobby.State == OnlineLobbySession.LobbyState.Idle && clubHostRequest;
                DrawOnlineMessage(view, retry ? "HOST PRIVATE GAME" : "PRIVATE ONLINE GAME", failure ?? lobby.Message,
                    retry ? "Retry" : null, retry ? () => Connect(true) : null, "Back", () => ((IClubOnlineMenu)this).Back());
                return;
            }
            LobbySnapshot snapshot = protocol.Snapshot;
            if (snapshot.Phase == OnlinePhase.Loading)
            {
                DrawOnlineMessage(view, "LOADING TRACK", "The race starts when all peers finish loading the matching track.",
                    null, null, "Leave Session", LeaveClub);
                return;
            }
            if (snapshot.Phase == OnlinePhase.Results)
            {
                DrawOnlineMessage(view, "RACE COMPLETE", protocol.IsHost ? "Rematch returns everyone to the lobby to ready up again." : "Waiting for the host to rematch.",
                    protocol.IsHost ? "Rematch" : null, () => Submit(new LobbyCommand { Action = LobbyAction.Rematch }),
                    "Leave Session", LeaveClub);
                return;
            }
            if (clubPicker == ClubPicker.Track)
            {
                view.DrawTracks("online-tracks", "MULTIPLAYER / TRACK", TrackCatalog.SelectableEntries, snapshot.TrackId,
                    null, !protocol.IsHost, !protocol.RequestPending, trackId =>
                    {
                        Submit(new LobbyCommand { Action = LobbyAction.SelectTrack, TrackId = trackId });
                        clubPicker = ClubPicker.None;
                    }, () => clubPicker = ClubPicker.None);
                return;
            }
            if (clubPicker == ClubPicker.Car)
            {
                var racer = Array.Find(snapshot.Racers, candidate => candidate.Id == clubCarRacer && candidate.Peer == protocol.LocalPeer);
                if (racer != null)
                {
                    view.DrawCars("online-cars", "MULTIPLAYER / CAR", (VehicleFamilyId)racer.VehicleFamily,
                        HandlingModelCatalog.GetPublicLabel((HandlingModelId)snapshot.HandlingModel) + " · Set by host",
                        protocol.RequestPending ? "Waiting for host…" : NonEmptyError(), id =>
                        {
                            if (protocol.RequestPending) return;
                            if ((int)id == racer.VehicleFamily) { clubPicker = ClubPicker.None; return; }
                            clubPendingFamily = (int)id;
                            Submit(new LobbyCommand { Action = LobbyAction.SetVehicleFamily, RacerId = racer.Id, VehicleFamily = (int)id });
                        },
                        null, null, "Return to Lobby", () => clubPicker = ClubPicker.None, true, () => clubPicker = ClubPicker.None);
                    return;
                }
                clubPicker = ClubPicker.None;
            }
            DrawPrivateLobby(view, snapshot);
        }

        private void DrawJoinCode(ClubMenuView view)
        {
            view.ScreenPage("join-code", "JOIN BY CODE", "MULTIPLAYER / ONLINE");
            if (clubTypedCode)
            {
                view.SetFocus("join-code", "code-join");
                clubTypedCode = false;
            }
            view.Card(new Rect(103, 60, 594, 341), Cream);
            view.Tape(new Rect(126, 55, 74, 13));
            Fill(new Rect(124, 76, 552, 51), Green);
            view.Text(new Rect(140, 76, 518, 51), code.Length == 0 ? "Type or select the join code" : code, 23, Cream, true);
            for (int i = 0; i < CodeAlphabet.Length; i++)
            {
                char character = CodeAlphabet[i];
                var rect = new Rect(124 + i % 9 * 62, 142 + i / 9 * 44, 53, 37);
                view.Button("code-" + character, rect, character.ToString(), () =>
                {
                    if (code.Length < 12) code += character;
                });
            }
            if (!string.IsNullOrEmpty(failure) || lobby.Error != OnlineConnectionError.None)
                view.Text(new Rect(124, 316, 551, 35), failure ?? lobby.Message, 12, Rust, true, wrap: true);
            view.Button("code-join", new Rect(124, 355, 170, 34), "Join Game", () =>
            {
                enteringCode = false;
                Connect(false);
            }, code.Length > 0);
            view.Button("code-delete", new Rect(309, 355, 173, 34), "Delete", () => code = code.Substring(0, code.Length - 1), code.Length > 0);
            view.Button("code-back", new Rect(497, 355, 178, 34), "Back", () => ((IClubOnlineMenu)this).Back());
            view.Footer("Confirm");
        }

        private void DrawPrivateLobby(ClubMenuView view, LobbySnapshot snapshot)
        {
            view.ScreenPage("online-lobby", "PRIVATE LOBBY", "MULTIPLAYER / ONLINE");
            view.Card(new Rect(24, 64, 430, 329), Cream);
            view.Tape(new Rect(43, 58, 87, 15));
            Fill(new Rect(38, 77, 401, 39), Green);
            Checkers(48, 91, Cream);
            view.Text(new Rect(81, 77, 250, 39), "RACE GRID", 22, Cream, true);
            view.Text(new Rect(345, 77, 87, 39), $"{snapshot.Racers.Length} / 4", 15, Cream, true, TextAnchor.MiddleRight);
            LobbyRacer own = FindLocal(snapshot, localSlot);
            if (own == null)
                foreach (var racer in snapshot.Racers)
                    if (!racer.Bot && racer.Peer == protocol.LocalPeer) { own = racer; localSlot = racer.Slot; break; }
            int unready = 0;
            for (int i = 0; i < 4; i++)
            {
                var rect = new Rect(38, 125 + i * 43, 401, 39);
                LobbyRacer racer = i < snapshot.Racers.Length ? snapshot.Racers[i] : null;
                if (racer == null)
                {
                    Fill(rect, Paper);
                    view.Text(new Rect(rect.x + 9, rect.y, rect.width - 18, rect.height), "Open slot  ·  Invite another driver", 14, Ink);
                    continue;
                }
                if (!racer.Bot && !racer.Ready) unready++;
                bool owned = !racer.Bot && racer.Peer == protocol.LocalPeer;
                string driver = racer.Bot ? "AI" : owned ? $"You · P{racer.Slot + 1}" :
                    racer.Peer == snapshot.HostPeer ? $"Host · P{racer.Slot + 1}" :
                    $"Guest {Array.IndexOf(snapshot.Peers, racer.Peer)} · P{racer.Slot + 1}";
                if (owned && racer.Peer == snapshot.HostPeer) driver += " · Host";
                string family = VehicleFamilyCatalog.GetPublicLabel((VehicleFamilyId)racer.VehicleFamily);
                string status = racer.Bot ? "AI slot" : racer.Ready ? "Ready" : "Not ready";
                if (owned)
                    view.Button("racer-" + racer.Id, rect, (racer.Id == own?.Id ? "✓ " : "") + $"{driver}   {family}   {status}",
                        () => localSlot = racer.Slot);
                else
                {
                    Fill(rect, Paper);
                    view.Text(new Rect(rect.x + 9, rect.y, rect.width - 18, rect.height), $"{driver}   {family}   {status}", 15, Ink);
                }
            }
            bool pending = protocol.RequestPending;
            int availableDevices = OnlineLocalInputSender.AvailableRacerCapacity();
            int localHumans = CountLocalHumans(snapshot);
            view.Button("leave", new Rect(38, 335, 71, 34), "Leave", LeaveClub);
            view.Button("add", new Rect(118, 335, 133, 34), "Add Driver", () => AddClubHuman(snapshot),
                !pending && snapshot.Racers.Length < 4 && localHumans < availableDevices);
            view.Button("remove", new Rect(261, 335, 178, 34), "Remove Selected Driver", () =>
                Submit(new LobbyCommand { Action = LobbyAction.RemoveHuman, RacerId = own.Id }), !pending && own != null && localHumans > 1);
            bool host = protocol.IsHost;
            view.Card(new Rect(471, 64, 305, 59), host ? Orange : Cream);
            view.Text(new Rect(484, 72, 279, 41), host ? "JOIN CODE   " + lobby.JoinCode : "CONNECTED TO HOST", 21, Ink, true);
            view.Card(new Rect(471, 136, 305, 257), Cream);
            view.Text(new Rect(485, 140, 279, 31), host ? "RACE SETTINGS" : "RACE SETTINGS · SET BY HOST", 17, Ink, true);
            string trackName = TrackCatalog.TryGet(snapshot.TrackId, out var definition) ? definition.DisplayName : snapshot.TrackId;
            view.Button("track", new Rect(485, 175, 277, 33), (host ? "Track · " : "View · ") + trackName, () =>
            {
                clubPicker = ClubPicker.Track;
                view.SetFocus("online-tracks", "track-" + snapshot.TrackId);
            });
            int bots = CountBots(snapshot);
            string model = HandlingModelCatalog.GetPublicLabel((HandlingModelId)snapshot.HandlingModel);
            if (host)
            {
                view.Button("ai", new Rect(485, 214, 128, 31), "AI opponents · " + bots, () => Submit(new LobbyCommand
                {
                    Action = LobbyAction.SetBots, BotCount = (bots + 1) % (Math.Min(3, 4 - snapshot.Racers.Length + bots) + 1)
                }));
                view.Button("handling", new Rect(623, 214, 139, 31), model, () => Submit(new LobbyCommand
                {
                    Action = LobbyAction.SetHandlingModel,
                    HandlingModel = (int)HandlingModelCatalog.Cycle((HandlingModelId)snapshot.HandlingModel)
                }));
            }
            else view.Text(new Rect(491, 213, 270, 31), $"AI opponents · {bots}     {model}", 15, Ink, true);
            view.Button("car", new Rect(485, 253, 132, 32), "Change My Car", () =>
            {
                clubCarRacer = own.Id;
                clubPicker = ClubPicker.Car;
                view.SetFocus("online-cars", "car-" + own.VehicleFamily);
            }, own != null);
            view.Button("ready", new Rect(625, 253, 137, 32), own?.Ready == true ? "Mark Not Ready" : "Mark Ready",
                () => TrySetLocalReady(snapshot, own), own != null && !pending && (own.Ready || localHumans <= availableDevices));
            string blocker = pending ? "Waiting for host…" : localHumans > availableDevices ? "Connect enough local devices." :
                unready > 0 ? $"Waiting for {unready} {(unready == 1 ? "racer" : "racers")} to ready up." : null;
            string message = failure ?? NonEmptyError() ?? blocker ?? (host ? "All racers are ready." : "All ready. Waiting for host.");
            view.Text(new Rect(486, 288, 275, 50), message, 13, Rust, true, wrap: true);
            if (host) view.Button("start", new Rect(485, 344, 277, 33), "Start Race", () => TryStartOnlineRace(snapshot), blocker == null);
            view.Footer();
        }

        private void AddClubHuman(LobbySnapshot snapshot)
        {
            int slot = 0;
            while (slot < 4 && FindLocal(snapshot, slot) != null) slot++;
            if (slot == 4) return;
            localSlot = slot;
            TryAddLocalHuman(snapshot);
        }

        private string NonEmptyError()
        {
            string value = OnlineLobbyProtocol.Describe(protocol.LastError);
            return string.IsNullOrEmpty(value) ? null : value;
        }

        private static void DrawOnlineMessage(ClubMenuView view, string title, string description,
            string primary, Action activate, string secondary, Action back)
        {
            view.ScreenPage("online-" + title, title, "MULTIPLAYER / ONLINE");
            view.Card(new Rect(158, 121, 484, 208), Cream);
            view.Tape(new Rect(180, 114, 85, 15));
            view.Text(new Rect(179, 144, 442, 99), description, 17, Ink, wrap: true);
            if (primary != null) view.Button("primary", new Rect(179, 269, 203, 42), primary, activate);
            view.Button("back", new Rect(primary == null ? 179 : 414, 269, primary == null ? 442 : 207, 42), secondary, back);
            view.Footer();
        }
    }
}
