using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core;
using Presentation;
using ReReVolt.Online.Contracts;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ReReVolt.Online.Unity
{
    /// <summary>NGO envelope adapter. Remote actor identity is always the callback sender, never JSON.</summary>
    public sealed class OnlineLobbyProtocol : IDisposable
    {
        private const string Channel = "rrv.lobby.v1";
        private const int ProtocolVersion = 9;
        private const int TrackChunkBytes = 4096;
        private const string SharedTrackPrefix = "shared-";
        private const int MaximumBytes = 8192;
        [Serializable]
        private sealed class Envelope
        {
            public int Version;
            public string Build;
            public bool Hello;
            public LobbyCommand Command;
            public LobbySnapshot Snapshot;
            public OnlineError Error;
            public bool TrackLoadReport;
            public bool TrackLoadSucceeded;
            public string TrackId;
            public string TrackContentRevision;
            public uint Round;
            public int TrackLength;
            public int TrackOffset;
            public string TrackChunk;
        }
        private sealed class Budget { public double Start; public int Count; }
        private readonly NetworkManager network;
        private readonly string build;
        private readonly OnlineLobbyAuthority authority;
        private readonly HashSet<ulong> admitted = new HashSet<ulong>();
        private readonly Dictionary<ulong, double> awaiting = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, Budget> budgets = new Dictionary<ulong, Budget>();
        private readonly Dictionary<ulong, double> rejected = new Dictionary<ulong, double>();
        private readonly List<ulong> scratch = new List<ulong>(4);
        private readonly Dictionary<ulong, int> queuedTrackOffsets = new();
        private readonly InGameTrackDraftStore trackStore = new();
        private byte[] sharedTrackBytes;
        private byte[] incomingTrackBytes;
        private int incomingTrackOffset;
        private string incomingTrackId;
        private string incomingTrackRevision;
        private double lastTrackChunkAt;
        private readonly HashSet<ulong> loadedPeers = new HashSet<ulong>();
        private double loadingStarted;
        private readonly double createdAt;
        private double nextHello;
        private double requestStarted;
        private bool disposed;
        private Func<LobbySnapshot, bool> roundComposition;
        public LobbySnapshot Snapshot { get; private set; }
        public TrackDefinition SharedTrack { get; private set; }

        public bool TryGetTrack(string id, out TrackDefinition track)
        {
            if (SharedTrack != null && SharedTrack.Id == id)
            {
                track = SharedTrack;
                return true;
            }
            return TrackCatalog.TryGet(id, out track);
        }
        internal static bool TryResolveRoundTrack(LobbySnapshot roster, TrackDefinition supplied, out TrackDefinition track)
        {
            track = supplied;
            if (track == null) return TrackCatalog.TryGet(roster.TrackId, out track) && track.IsAvailable;
            return track.IsAvailable && track.Id == roster.TrackId && track.ContentRevision == roster.TrackContentRevision;
        }

        public string LocalPeer => Peer(network.LocalClientId);
        public bool IsHost => authority != null;
        /// <summary>Host-only authority, exposed only for the validated round-composition boundary.</summary>
        public OnlineLobbyAuthority HostAuthority => authority;
        public NetworkManager Network => network;
        public OnlineError LastError { get; private set; }
        public string TerminalMessage { get; private set; }
        public bool RequestPending { get; private set; }
        public event Action<LobbySnapshot> SnapshotChanged;

        public OnlineLobbyProtocol(NetworkManager network, double now)
        {
            this.network = network != null ? network : throw new ArgumentNullException(nameof(network));
            if (!network.IsConnectedClient) throw new InvalidOperationException("Transport must connect before lobby negotiation.");
            createdAt = lastTrackChunkAt = now;
            build = CompatibilityFingerprint();
            if (network.IsHost)
            {
                var ids = new List<string>(4);
                foreach (var entry in TrackCatalog.SelectableEntries) if (entry.IsAvailable) ids.Add(entry.Id);
                byte[] epochBytes = Guid.NewGuid().ToByteArray();
                ulong epoch = BitConverter.ToUInt64(epochBytes, 0);
                authority = new OnlineLobbyAuthority(LocalPeer, epoch == 0 ? 1UL : epoch, ids,
                    TrackCatalog.SelectableDefault.Id, id => TryGetTrack(id, out var track) ? track.ContentRevision : null,
                    id => TryGetTrack(id, out var track) && track.IsSceneAuthored,
                    id => TryGetTrack(id, out var track) && track.RaceFormat == TrackRaceFormat.Circuit);
                admitted.Add(network.LocalClientId);
                Snapshot = authority.Snapshot();
            }
            network.CustomMessagingManager.RegisterNamedMessageHandler(Channel, Receive);
            network.OnClientDisconnectCallback += OnDisconnected;
        }

        public void Tick(double now)
        {
            if (disposed || TerminalMessage != null) return;
            if (!network.IsConnectedClient)
            { TerminalMessage = "Transport disconnected. Host or join a new session."; return; }
            if (!IsHost)
            {
                if (RequestPending && now - requestStarted >= 5)
                { TerminalMessage = "Host did not answer the lobby command. Leave and retry."; return; }
                if (Snapshot != null) return;
                if (now - Math.Max(createdAt, lastTrackChunkAt) >= 15)
                { TerminalMessage = "Host lobby negotiation timed out. Retry with a compatible build."; return; }
                if (now < nextHello) return;
                nextHello = now + 1;
                Send(NetworkManager.ServerClientId, new Envelope { Hello = true });
                return;
            }
            if (authority.Phase == OnlinePhase.Loading && now - loadingStarted >= 20)
            {
                authority.AbortRound();
                loadedPeers.Clear();
                LastError = OnlineError.SimulationUnavailable;
                Broadcast(OnlineError.SimulationUnavailable);
            }
            SendPendingTrackChunks();
            foreach (ulong id in network.ConnectedClientsIds)
                if (!admitted.Contains(id) && !awaiting.ContainsKey(id) && !rejected.ContainsKey(id)) awaiting.Add(id, now);
            scratch.Clear();
            foreach (var item in awaiting) if (now - item.Value >= 15) scratch.Add(item.Key);
            foreach (ulong id in scratch) Reject(id, OnlineError.IncompatibleBuild, now);
            scratch.Clear();
            foreach (var item in rejected) if (now >= item.Value) scratch.Add(item.Key);
            foreach (ulong id in scratch)
            {
                rejected.Remove(id);
                network.DisconnectClient(id);
            }
        }

        public bool TryShareTrack(InGameTrackDraft draft, out string error)
        {
            if (disposed || !IsHost || authority.Phase != OnlinePhase.Lobby || !network.IsListening)
            {
                error = "The host can share a track while the lobby is open.";
                return false;
            }
            if (draft == null)
            {
                error = "Choose a saved track draft.";
                return false;
            }
            // Both peers build from the same decoded kit layout. Freeze it at the saved revision.
            string json = InGameTrackDraftStore.EncodePortableJson(draft);
            if (!trackStore.TryReadPortableJson(json, out InGameTrackDraft decoded, out error)) return false;
            IReadOnlyList<string> issues = InGameTrackRouteValidator.Validate(decoded);
            if (issues.Count != 0)
            {
                error = issues[0];
                return false;
            }
            TrackDefinition definition = TrackCatalog.CreateDraftDefinition(decoded, SharedTrackPrefix + decoded.LocalId);
            if (!authority.TrySelectSharedTrack(definition.Id))
            {
                error = "The lobby changed before the shared track could be selected.";
                return false;
            }
            SharedTrack = definition;
            sharedTrackBytes = Encoding.UTF8.GetBytes(json);
            queuedTrackOffsets.Clear();
            foreach (ulong peer in admitted)
                if (peer != network.LocalClientId) queuedTrackOffsets[peer] = 0;
            LastError = OnlineError.None;
            Broadcast();
            error = null;
            return true;
        }

        private void SendPendingTrackChunks()
        {
            if (queuedTrackOffsets.Count == 0) return;
            scratch.Clear();
            scratch.AddRange(queuedTrackOffsets.Keys);
            foreach (ulong peer in scratch)
            {
                int offset = queuedTrackOffsets[peer];
                int count = Math.Min(TrackChunkBytes, sharedTrackBytes.Length - offset);
                Send(peer, new Envelope {
                    TrackId = SharedTrack.Id, TrackContentRevision = SharedTrack.ContentRevision,
                    TrackLength = sharedTrackBytes.Length, TrackOffset = offset,
                    TrackChunk = Convert.ToBase64String(sharedTrackBytes, offset, count)
                });
                if (offset + count == sharedTrackBytes.Length)
                {
                    queuedTrackOffsets.Remove(peer);
                    SendSnapshot(peer);
                }
                else queuedTrackOffsets[peer] = offset + count;
            }
        }

        private bool AcceptTrackChunk(Envelope message)
        {
            if (message.TrackId == null || !message.TrackId.StartsWith(SharedTrackPrefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(message.TrackId.Substring(SharedTrackPrefix.Length), "N", out _) ||
                string.IsNullOrEmpty(message.TrackContentRevision) || message.TrackContentRevision.Length > 64 ||
                message.TrackLength <= 0 || message.TrackLength > InGameTrackDraftStore.MaximumFileBytes ||
                message.TrackOffset < 0 || message.TrackOffset >= message.TrackLength ||
                message.TrackChunk.Length > ((TrackChunkBytes + 2) / 3) * 4) return false;

            if (message.TrackOffset == 0)
            {
                incomingTrackBytes = new byte[message.TrackLength];
                incomingTrackOffset = 0;
                incomingTrackId = message.TrackId;
                incomingTrackRevision = message.TrackContentRevision;
            }
            if (incomingTrackBytes == null || incomingTrackBytes.Length != message.TrackLength ||
                message.TrackOffset != incomingTrackOffset || incomingTrackId != message.TrackId ||
                incomingTrackRevision != message.TrackContentRevision) return false;

            int expected = Math.Min(TrackChunkBytes, message.TrackLength - incomingTrackOffset);
            if (!Convert.TryFromBase64String(message.TrackChunk, incomingTrackBytes.AsSpan(incomingTrackOffset, expected),
                    out int written) || written != expected) return false;
            incomingTrackOffset += written;
            lastTrackChunkAt = Time.realtimeSinceStartupAsDouble;
            if (incomingTrackOffset != incomingTrackBytes.Length) return true;

            string json;
            try { json = new UTF8Encoding(false, true).GetString(incomingTrackBytes); }
            catch (DecoderFallbackException) { return false; }
            incomingTrackBytes = null;
            if (!trackStore.TryReadPortableJson(json, out InGameTrackDraft draft, out _) ||
                SharedTrackPrefix + draft.LocalId != incomingTrackId ||
                InGameTrackDraftStore.ContentRevision(draft) != incomingTrackRevision ||
                InGameTrackRouteValidator.Validate(draft).Count != 0) return false;
            SharedTrack = TrackCatalog.CreateDraftDefinition(draft, incomingTrackId);
            return true;
        }

        public void Submit(LobbyCommand command)
        {
            if (disposed || Snapshot == null || TerminalMessage != null || RequestPending || command == null) return;
            command.Epoch = Snapshot.Epoch;
            command.Revision = Snapshot.Revision;
            LastError = OnlineError.None;
            if (IsHost) Apply(network.LocalClientId, command);
            else { RequestPending = true; requestStarted = Time.realtimeSinceStartupAsDouble; Send(NetworkManager.ServerClientId, new Envelope { Command = command }); }
        }

        /// <summary>
        /// Installs the host-only owner of a validated countdown. Returning false rolls
        /// the lobby back to an unlocked state rather than publishing a broken round.
        /// </summary>
        public void SetRoundCompositionHandler(Func<LobbySnapshot, bool> handler)
        {
            if (!IsHost) throw new InvalidOperationException("Only the NGO host may compose an online round.");
            roundComposition = handler;
        }

        /// <summary>Reports only the current locked scene and content revision; no path or object crosses the wire.</summary>
        public void ReportTrackLoaded(bool success, string trackId, string contentRevision, uint round)
        {
            if (disposed || Snapshot == null || Snapshot.Phase != OnlinePhase.Loading ||
                Snapshot.Round != round) return;
            var report = new Envelope { TrackLoadReport = true, TrackLoadSucceeded = success,
                TrackId = trackId, TrackContentRevision = contentRevision, Round = round };
            if (IsHost) AcceptTrackLoad(network.LocalClientId, report);
            else Send(NetworkManager.ServerClientId, report);
        }

        private void Receive(ulong sender, FastBufferReader reader)
        {
            if (disposed || TerminalMessage != null) return;
            // No unbounded string/array deserialization from the wire.
            if (reader.Length < sizeof(int) || reader.Length > MaximumBytes + sizeof(int)) return;
            if (IsHost && (!network.ConnectedClients.ContainsKey(sender) || rejected.ContainsKey(sender))) return;
            if (!IsHost && sender != NetworkManager.ServerClientId) return;
            if (IsHost && !WithinBudget(sender, Time.realtimeSinceStartupAsDouble)) return;
            Envelope message;
            try
            {
                reader.ReadValueSafe(out int size);
                if (size < 2 || size > MaximumBytes || reader.Length - reader.Position != size) return;
                var bytes = new byte[size];
                for (int i = 0; i < size; i++) reader.ReadValueSafe(out bytes[i]);
                message = JsonUtility.FromJson<Envelope>(Encoding.UTF8.GetString(bytes));
            }
            catch (Exception exception) when (exception is ArgumentException || exception is OverflowException)
            { return; }
            if (message == null) return;
            if (message.Version != ProtocolVersion || message.Build != build)
            {
                if (IsHost) Reject(sender, OnlineError.IncompatibleBuild, Time.realtimeSinceStartupAsDouble);
                else TerminalMessage = "Incompatible online build or track catalog. Install the same build on both peers.";
                return;
            }
            if (IsHost)
            {
                if (message.Hello)
                {
                    var error = authority.AdmitPeer(Peer(sender));
                    if (error != OnlineError.None) { Reject(sender, error, Time.realtimeSinceStartupAsDouble); return; }
                    if (admitted.Add(sender) && SharedTrack != null)
                        queuedTrackOffsets[sender] = 0;
                    awaiting.Remove(sender);
                    Broadcast();
                }
                else if (admitted.Contains(sender) && message.TrackLoadReport) AcceptTrackLoad(sender, message);
                else if (admitted.Contains(sender) && message.Command != null) Apply(sender, message.Command);
                return;
            }
            if (!string.IsNullOrEmpty(message.TrackChunk))
            {
                if (!AcceptTrackChunk(message))
                {
                    incomingTrackBytes = null;
                    TerminalMessage = "The shared track could not be verified. Leave and rejoin the lobby.";
                }
                return;
            }
            RequestPending = false;
            LastError = message.Error;
            if (message.Error == OnlineError.Capacity || message.Error == OnlineError.Locked ||
                message.Error == OnlineError.IncompatibleBuild)
            {
                // Capacity/locked replies with a snapshot are ordinary rejected lobby edits.
                if (message.Snapshot == null)
                    TerminalMessage = Describe(message.Error);
            }
            if (!ValidSnapshot(message.Snapshot) || Array.IndexOf(message.Snapshot.Peers, LocalPeer) < 0) return;
            if (Snapshot != null && (message.Snapshot.Epoch != Snapshot.Epoch || message.Snapshot.Revision < Snapshot.Revision)) return;
            Snapshot = message.Snapshot;
            SnapshotChanged?.Invoke(Snapshot);
        }

        private void Apply(ulong sender, LobbyCommand command)
        {
            bool start = command.Action == LobbyAction.Start;
            OnlineError error = authority.Apply(Peer(sender), command, simulationAvailable: !start || roundComposition != null);
            if (error == OnlineError.None && start && authority.Phase == OnlinePhase.Loading)
            {
                loadedPeers.Clear();
                loadingStarted = Time.realtimeSinceStartupAsDouble;
            }
            if (error == OnlineError.None && start && authority.Phase == OnlinePhase.Countdown)
            {
                if (!ComposeRound()) error = OnlineError.SimulationUnavailable;
            }
            if (sender == network.LocalClientId) LastError = error;
            if (error == OnlineError.None) Broadcast();
            else if (sender != network.LocalClientId)
                SendSnapshot(sender, error);
            else if (start && error == OnlineError.SimulationUnavailable)
                Broadcast(error);
        }

        private void AcceptTrackLoad(ulong sender, Envelope report)
        {
            if (authority.Phase != OnlinePhase.Loading) return;
            LobbySnapshot locked = authority.Snapshot();
            if (report.Round != locked.Round || report.TrackId != locked.TrackId ||
                report.TrackContentRevision != locked.TrackContentRevision || !report.TrackLoadSucceeded)
            {
                authority.AbortRound();
                loadedPeers.Clear();
                LastError = OnlineError.SimulationUnavailable;
                Broadcast(OnlineError.SimulationUnavailable);
                return;
            }
            loadedPeers.Add(sender);
            foreach (string peer in locked.Peers)
                if (!ulong.TryParse(peer, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ||
                    !loadedPeers.Contains(id)) return;
            if (!authority.BeginCountdown() || !ComposeRound())
            {
                authority.AbortRound();
                LastError = OnlineError.SimulationUnavailable;
            }
            loadedPeers.Clear();
            Broadcast(authority.Phase == OnlinePhase.Lobby ? OnlineError.SimulationUnavailable : OnlineError.None);
        }

        private bool ComposeRound()
        {
            Snapshot = authority.Snapshot();
            try { if (roundComposition != null && roundComposition(Snapshot)) return true; }
            catch (Exception exception) { Debug.LogException(exception); }
            authority.AbortRound();
            return false;
        }

        private void Broadcast(OnlineError error = OnlineError.None)
        {
            Snapshot = authority.Snapshot();
            if (error != OnlineError.None) LastError = error;
            SnapshotChanged?.Invoke(Snapshot);
            foreach (ulong peer in admitted)
                if (peer != network.LocalClientId) SendSnapshot(peer, error);
        }

        private void SendSnapshot(ulong peer, OnlineError error = OnlineError.None)
        {
            if (!queuedTrackOffsets.ContainsKey(peer))
                Send(peer, new Envelope { Snapshot = Snapshot, Error = error });
        }

        /// <summary>Publishes a phase change owned by the composed host race world.</summary>
        public void PublishAuthoritySnapshot()
        {
            if (!disposed && IsHost) Broadcast();
        }

        private void Reject(ulong peer, OnlineError error, double now)
        {
            awaiting.Remove(peer);
            rejected[peer] = now + .5;
            Send(peer, new Envelope { Error = error });
        }

        private bool WithinBudget(ulong peer, double now)
        {
            if (!budgets.TryGetValue(peer, out Budget budget))
            { budget = new Budget { Start = now }; budgets.Add(peer, budget); }
            if (now - budget.Start >= 1) { budget.Start = now; budget.Count = 0; }
            return ++budget.Count <= 16;
        }

        private void Send(ulong recipient, Envelope message)
        {
            if (disposed || !network.IsListening) return;
            message.Version = ProtocolVersion;
            message.Build = build;
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if (bytes.Length > MaximumBytes) throw new InvalidOperationException("Lobby message exceeds protocol bound.");
            using (var writer = new FastBufferWriter(bytes.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(bytes.Length);
                foreach (byte value in bytes) writer.WriteValueSafe(value);
                network.CustomMessagingManager.SendNamedMessage(Channel, recipient, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private void OnDisconnected(ulong peer)
        {
            if (!IsHost)
            { TerminalMessage = "Host connection lost. Host migration is unavailable. Create or join a new session."; return; }
            awaiting.Remove(peer);
            rejected.Remove(peer);
            budgets.Remove(peer);
            admitted.Remove(peer);
            queuedTrackOffsets.Remove(peer);
            if (authority.RemovePeer(Peer(peer))) Broadcast();
        }

        private bool ValidSnapshot(LobbySnapshot snapshot)
        {
            if (snapshot == null || snapshot.Epoch == 0 || snapshot.Racers == null || snapshot.Racers.Length > 4 ||
                snapshot.Peers == null || snapshot.Peers.Length < 1 || snapshot.Peers.Length > 4 ||
                !TryGetTrack(snapshot.TrackId, out var track) || !track.IsAvailable ||
                snapshot.TrackContentRevision != track.ContentRevision ||
                snapshot.LapOverride < 0 || snapshot.LapOverride > RaceSession.MaximumSelectableLaps ||
                (snapshot.LapOverride > 0 && track.RaceFormat != TrackRaceFormat.Circuit) ||
                !OnlineLobbyAuthority.SupportsHandlingModel(snapshot.HandlingModel) ||
                !Enum.IsDefined(typeof(OnlinePhase), snapshot.Phase)) return false;
            if (snapshot.Chat != null)
            {
                if (snapshot.Chat.Length > OnlineLobbyAuthority.MaximumChatLines) return false;
                foreach (LobbyChatLine line in snapshot.Chat)
                    if (line == null || !ulong.TryParse(line.Peer, NumberStyles.None, CultureInfo.InvariantCulture, out _) ||
                        !OnlineLobbyAuthority.IsValidChatMessage(line.Message)) return false;
            }
            var peers = new HashSet<string>(snapshot.Peers, StringComparer.Ordinal);
            if (peers.Count != snapshot.Peers.Length || !peers.Contains(snapshot.HostPeer)) return false;
            var ids = new HashSet<uint>();
            var slots = new HashSet<string>(StringComparer.Ordinal);
            foreach (var racer in snapshot.Racers)
            {
                if (racer == null || racer.Id == 0 || !ids.Add(racer.Id) || !peers.Contains(racer.Peer) ||
                    !OnlineLobbyAuthority.SupportsVehicleFamily(racer.VehicleFamily)) return false;
                if (racer.Bot)
                { if (racer.Slot != -1 || racer.Peer != snapshot.HostPeer || racer.VehicleFamily != 0) return false; }
                else if (racer.Slot < 0 || racer.Slot > 3 || !slots.Add(racer.Peer + ":" + racer.Slot)) return false;
            }
            return true;
        }

        private static string CompatibilityFingerprint()
        {
            // Bump protocol/content revision whenever wire semantics or online gameplay compatibility changes.
            var text = new StringBuilder("rrv-stage10-lobby-13|").Append(Application.version);
            foreach (var entry in TrackCatalog.SelectableEntries)
            {
                text.Append('|').Append(entry.Id).Append(':').Append(entry.LapCount).Append(':')
                    .Append(entry.OrderedCheckpointCount).Append(':').Append(entry.IsAvailable)
                    .Append(':').Append(entry.IsSceneAuthored)
                    .Append(':').Append(entry.ContentRevision);
                if (entry.RaceFormat != TrackRaceFormat.Circuit)
                    text.Append(':').Append(entry.RaceFormat);
            }
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())));
        }

        public static string Describe(OnlineError error)
        {
            switch (error)
            {
                case OnlineError.None: return string.Empty;
                case OnlineError.Capacity: return "Four racer slots are occupied. Host: reduce bots or remove a local racer before inviting another peer.";
                case OnlineError.StaleRevision: return "Lobby changed. Review the refreshed roster and retry.";
                case OnlineError.NotHost: return "Only the host can change track, bots or start the race.";
                case OnlineError.NotOwner: return "This racer belongs to another peer.";
                case OnlineError.NotReady: return "Every human racer must be ready.";
                case OnlineError.Locked: return "Race already started. Wait for the host to return to the lobby.";
                case OnlineError.IncompatibleBuild: return "Both peers must use the same online build and track catalog.";
                case OnlineError.SimulationUnavailable: return "The host could not prepare this online race. Return to the lobby and retry.";
                default: return "Lobby command rejected. Review the roster and retry.";
            }
        }

        private static string Peer(ulong id) => id.ToString(CultureInfo.InvariantCulture);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (network == null) return;
            network.OnClientDisconnectCallback -= OnDisconnected;
            network.CustomMessagingManager?.UnregisterNamedMessageHandler(Channel);
            SnapshotChanged = null;
            roundComposition = null;
        }
    }
}
