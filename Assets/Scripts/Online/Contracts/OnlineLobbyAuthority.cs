using System;
using System.Collections.Generic;
using Core;

namespace ReReVolt.Online.Contracts
{
    public enum OnlinePhase { Lobby, Countdown, Racing, Results, Loading }
    public enum LobbyAction { AddHuman, RemoveHuman, SetReady, SelectTrack, SetBots, Start, Rematch, SetHandlingModel, SetVehicleFamily, SetLaps, SendChat }
    public enum OnlineError
    {
        None, WrongEpoch, StaleRevision, UnknownPeer, NotHost, NotOwner, Capacity,
        InvalidCommand, Locked, NotReady, IncompatibleBuild, SimulationUnavailable
    }

    [Serializable]
    public sealed class LobbyCommand
    {
        public ulong Epoch;
        public ulong Revision;
        public LobbyAction Action;
        public uint RacerId;
        public byte Slot;
        public bool Ready;
        public int BotCount;
        public int HandlingModel;
        public int LapOverride;
        public int VehicleFamily;
        public string TrackId;
        public string Message;
    }

    [Serializable]
    public sealed class LobbyChatLine
    {
        public string Peer;
        public string Message;
    }

    [Serializable]
    public sealed class LobbyRacer
    {
        public uint Id;
        public string Peer;
        public int Slot;
        public bool Bot;
        public bool Ready;
        public int VehicleFamily;
    }

    [Serializable]
    public sealed class LobbySnapshot
    {
        public ulong Epoch;
        public ulong Revision;
        public uint Round;
        public string HostPeer;
        public string TrackId;
        public string TrackContentRevision;
        public int HandlingModel;
        public int LapOverride;
        public OnlinePhase Phase;
        public string[] Peers;
        public LobbyRacer[] Racers;
        public LobbyChatLine[] Chat;
    }

    /// <summary>Only the host holds this mutable state. Actor IDs come from the transport envelope.</summary>
    public sealed class OnlineLobbyAuthority
    {
        public const int MaximumChatLength = 120;
        public const int MaximumChatLines = 6;
        private readonly OnlineRacerRoster roster;
        private readonly string host;
        private readonly HashSet<string> tracks;
        private readonly Func<string, string> trackRevision;
        private readonly Func<string, bool> requiresLoad;
        private readonly Func<string, bool> canOverrideLaps;
        private readonly List<string> peers = new List<string>(4);
        private readonly HashSet<uint> ready = new HashSet<uint>();
        private readonly Dictionary<uint, int> families = new Dictionary<uint, int>();
        private readonly Queue<LobbyChatLine> chat = new Queue<LobbyChatLine>(MaximumChatLines);
        private string track;
        private string sharedTrack;
        private int lapOverride;
        // Keep existing wire IDs 2 (C) and 3 (D).
        private int handlingModel = 3;
        public static bool SupportsHandlingModel(int id) => id is 2 or 3;
        // Stable wire indices match the four entries in VehicleFamilyCatalog. Zero remains Touring.
        public static bool SupportsVehicleFamily(int id) => id is >= 0 and <= 3;
        public ulong Epoch => roster.Epoch;
        public ulong Revision { get; private set; }
        public uint Round { get; private set; }
        public OnlinePhase Phase { get; private set; }

        public OnlineLobbyAuthority(string hostPeer, ulong epoch, IEnumerable<string> trackIds, string initialTrack,
            Func<string, string> revision = null, Func<string, bool> loadRequired = null,
            Func<string, bool> supportsLapOverride = null)
        {
            tracks = new HashSet<string>(trackIds ?? throw new ArgumentNullException(nameof(trackIds)), StringComparer.Ordinal);
            if (!tracks.Contains(initialTrack)) throw new ArgumentException("Initial track must be in the catalog.");
            roster = new OnlineRacerRoster(hostPeer, epoch);
            host = hostPeer;
            track = initialTrack;
            trackRevision = revision ?? (_ => "code-v1");
            requiresLoad = loadRequired ?? (_ => false);
            canOverrideLaps = supportsLapOverride ?? (_ => true);
            peers.Add(host);
            roster.AddHuman(host, 0, Epoch, roster.Revision, out _);
        }

        /// <summary>Admission includes one human; an admitted peer can never be an accidental spectator.</summary>
        public OnlineError AdmitPeer(string authenticatedPeer)
        {
            if (string.IsNullOrWhiteSpace(authenticatedPeer)) return OnlineError.UnknownPeer;
            if (peers.Contains(authenticatedPeer)) return OnlineError.None;
            if (Phase != OnlinePhase.Lobby) return OnlineError.Locked;
            if (peers.Count >= 4 || roster.Count >= 4) return OnlineError.Capacity;
            var error = roster.AddPeer(host, authenticatedPeer, Epoch, roster.Revision);
            if (error != OnlineRosterError.None) return Map(error);
            error = roster.AddHuman(authenticatedPeer, 0, Epoch, roster.Revision, out _);
            if (error != OnlineRosterError.None)
            {
                roster.RemovePeer(host, authenticatedPeer, Epoch, roster.Revision);
                return Map(error);
            }
            peers.Add(authenticatedPeer);
            Changed();
            return OnlineError.None;
        }

        /// <summary>Peer loss aborts an active race to the retained lobby. Host loss is handled by the client.</summary>
        public bool RemovePeer(string authenticatedPeer)
        {
            if (authenticatedPeer == host || !peers.Contains(authenticatedPeer)) return false;
            roster.SetLocked(host, false, Epoch, roster.Revision);
            foreach (var racer in roster.Snapshot())
                if (racer.PeerId == authenticatedPeer) families.Remove(racer.Id);
            roster.RemovePeer(host, authenticatedPeer, Epoch, roster.Revision);
            peers.Remove(authenticatedPeer);
            Phase = OnlinePhase.Lobby;
            Changed();
            return true;
        }

        public OnlineError Apply(string authenticatedPeer, LobbyCommand command, bool simulationAvailable)
        {
            if (command == null) return OnlineError.InvalidCommand;
            if (command.Epoch != Epoch) return OnlineError.WrongEpoch;
            if (!peers.Contains(authenticatedPeer ?? string.Empty)) return OnlineError.UnknownPeer;
            if (command.Revision != Revision) return OnlineError.StaleRevision;
            if (command.Action == LobbyAction.Rematch)
            {
                if (authenticatedPeer != host) return OnlineError.NotHost;
                if (Phase != OnlinePhase.Results) return OnlineError.Locked;
                Phase = OnlinePhase.Lobby;
                roster.SetLocked(host, false, Epoch, roster.Revision);
                Changed();
                return OnlineError.None;
            }
            if (Phase != OnlinePhase.Lobby) return OnlineError.Locked;
            OnlineRosterError rosterError;
            switch (command.Action)
            {
                case LobbyAction.AddHuman:
                    rosterError = roster.AddHuman(authenticatedPeer, command.Slot, Epoch, roster.Revision, out _);
                    if (rosterError != OnlineRosterError.None) return Map(rosterError);
                    Changed();
                    return OnlineError.None;
                case LobbyAction.RemoveHuman:
                    if (!roster.OwnsHuman(authenticatedPeer, command.RacerId)) return OnlineError.NotOwner;
                    int owned = 0;
                    foreach (var racer in roster.Snapshot())
                        if (!racer.IsBot && racer.PeerId == authenticatedPeer) owned++;
                    if (owned <= 1) return OnlineError.InvalidCommand; // Leave the peer session to remove its final human.
                    rosterError = roster.RemoveHuman(authenticatedPeer, command.RacerId, Epoch, roster.Revision);
                    if (rosterError != OnlineRosterError.None) return Map(rosterError);
                    families.Remove(command.RacerId);
                    Changed();
                    return OnlineError.None;
                case LobbyAction.SetVehicleFamily:
                    if (!roster.OwnsHuman(authenticatedPeer, command.RacerId)) return OnlineError.NotOwner;
                    if (!SupportsVehicleFamily(command.VehicleFamily)) return OnlineError.InvalidCommand;
                    int previousFamily = families.TryGetValue(command.RacerId, out var family) ? family : 0;
                    if (previousFamily == command.VehicleFamily) return OnlineError.None;
                    if (command.VehicleFamily == 0) families.Remove(command.RacerId);
                    else families[command.RacerId] = command.VehicleFamily;
                    Revision++;
                    return OnlineError.None;
                case LobbyAction.SetReady:
                    if (!roster.OwnsHuman(authenticatedPeer, command.RacerId)) return OnlineError.NotOwner;
                    if (command.Ready) ready.Add(command.RacerId); else ready.Remove(command.RacerId);
                    Revision++;
                    return OnlineError.None;
                case LobbyAction.SelectTrack:
                    if (authenticatedPeer != host) return OnlineError.NotHost;
                    if (string.IsNullOrEmpty(command.TrackId) ||
                        (command.TrackId != sharedTrack && !tracks.Contains(command.TrackId))) return OnlineError.InvalidCommand;
                    if (track == command.TrackId) return OnlineError.None;
                    track = command.TrackId;
                    lapOverride = 0;
                    Changed();
                    return OnlineError.None;
                case LobbyAction.SetLaps:
                    if (authenticatedPeer != host) return OnlineError.NotHost;
                    if (!canOverrideLaps(track) ||
                        command.LapOverride < 1 || command.LapOverride > RaceSession.MaximumSelectableLaps)
                        return OnlineError.InvalidCommand;
                    if (lapOverride == command.LapOverride) return OnlineError.None;
                    lapOverride = command.LapOverride;
                    Changed();
                    return OnlineError.None;
                case LobbyAction.SendChat:
                    string message = command.Message?.Trim();
                    if (!IsValidChatMessage(message)) return OnlineError.InvalidCommand;
                    if (chat.Count == MaximumChatLines) chat.Dequeue();
                    chat.Enqueue(new LobbyChatLine { Peer = authenticatedPeer, Message = message });
                    return OnlineError.None;
                case LobbyAction.SetBots:
                    if (authenticatedPeer != host) return OnlineError.NotHost;
                    ulong previous = roster.Revision;
                    rosterError = roster.SetBotCount(host, command.BotCount, Epoch, roster.Revision);
                    if (rosterError != OnlineRosterError.None) return Map(rosterError);
                    if (previous != roster.Revision) Changed();
                    return OnlineError.None;
                case LobbyAction.SetHandlingModel:
                    if (authenticatedPeer != host) return OnlineError.NotHost;
                    if (!SupportsHandlingModel(command.HandlingModel))
                        return OnlineError.InvalidCommand;
                    if (handlingModel == command.HandlingModel) return OnlineError.None;
                    handlingModel = command.HandlingModel;
                    Changed();
                    return OnlineError.None;
                case LobbyAction.Start:
                    if (authenticatedPeer != host) return OnlineError.NotHost;
                    if (!simulationAvailable) return OnlineError.SimulationUnavailable;
                    if (!AllReady()) return OnlineError.NotReady;
                    if (Round == uint.MaxValue) return OnlineError.InvalidCommand;
                    roster.SetLocked(host, true, Epoch, roster.Revision);
                    Round++;
                    Phase = track == sharedTrack || requiresLoad(track) ? OnlinePhase.Loading : OnlinePhase.Countdown;
                    Revision++;
                    return OnlineError.None;
                default: return OnlineError.InvalidCommand;
            }
        }

        // These are deliberately host-runtime methods, never deserialized client actions.
        public bool TrySelectSharedTrack(string id)
        {
            if (Phase != OnlinePhase.Lobby || string.IsNullOrEmpty(id) || tracks.Contains(id)) return false;
            sharedTrack = track = id;
            lapOverride = 0;
            Changed();
            return true;
        }

        public bool BeginCountdown()
        {
            if (Phase != OnlinePhase.Loading) return false;
            Phase = OnlinePhase.Countdown;
            Revision++;
            return true;
        }

        public bool BeginRace()
        {
            if (Phase != OnlinePhase.Countdown) return false;
            Phase = OnlinePhase.Racing;
            Revision++;
            return true;
        }

        public bool CompleteRace()
        {
            if (Phase != OnlinePhase.Racing) return false;
            Phase = OnlinePhase.Results;
            Revision++;
            return true;
        }

        /// <summary>Host-runtime abort after composition failure or an interrupted active round.</summary>
        public bool AbortRound()
        {
            if (Phase != OnlinePhase.Loading && Phase != OnlinePhase.Countdown && Phase != OnlinePhase.Racing) return false;
            Phase = OnlinePhase.Lobby;
            roster.SetLocked(host, false, Epoch, roster.Revision);
            Changed();
            return true;
        }

        public bool OwnsHuman(string peer, uint racer) => roster.OwnsHuman(peer, racer);

        public LobbySnapshot Snapshot()
        {
            var racers = roster.Snapshot();
            var result = new LobbyRacer[racers.Length];
            for (int i = 0; i < racers.Length; i++)
                result[i] = new LobbyRacer { Id = racers[i].Id, Peer = racers[i].PeerId,
                    Slot = racers[i].LocalSlot.HasValue ? racers[i].LocalSlot.Value : -1,
                    Bot = racers[i].IsBot, Ready = racers[i].IsBot || ready.Contains(racers[i].Id),
                    VehicleFamily = families.TryGetValue(racers[i].Id, out var family) ? family : 0 };
            return new LobbySnapshot { Epoch = Epoch, Revision = Revision, Round = Round,
                HostPeer = host, TrackId = track, TrackContentRevision = trackRevision(track),
                HandlingModel = handlingModel, LapOverride = lapOverride,
                Phase = Phase, Peers = peers.ToArray(), Racers = result,
                Chat = Array.ConvertAll(chat.ToArray(), line => new LobbyChatLine { Peer = line.Peer, Message = line.Message }) };
        }

        public static bool IsValidChatMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message) || message.Length > MaximumChatLength) return false;
            foreach (char character in message)
                if (char.IsControl(character) || character == '<' || character == '>') return false;
            return true;
        }

        private bool AllReady()
        {
            bool human = false;
            foreach (var racer in roster.Snapshot())
            {
                if (racer.IsBot) continue;
                human = true;
                if (!ready.Contains(racer.Id)) return false;
            }
            return human;
        }

        private void Changed() { ready.Clear(); Revision++; }
        private static OnlineError Map(OnlineRosterError error)
        {
            switch (error)
            {
                case OnlineRosterError.None: return OnlineError.None;
                case OnlineRosterError.PeerCapacity:
                case OnlineRosterError.RacerCapacity: return OnlineError.Capacity;
                case OnlineRosterError.NotHost: return OnlineError.NotHost;
                case OnlineRosterError.NotOwner: return OnlineError.NotOwner;
                default: return OnlineError.InvalidCommand;
            }
        }
    }
}
