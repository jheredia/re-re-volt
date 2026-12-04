using System;
using System.Threading;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using Vehicle;
using Weapons;

namespace ReReVolt.Online.Unity
{
    /// <summary>
    /// Owns the short boundary between an accepted online lobby and the isolated
    /// race presentation/world. It does not create a second lobby, alter offline
    /// composition, or decide race authority: the host world and protocol retain
    /// those responsibilities.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineRoundCoordinator : MonoBehaviour
    {
        private OnlineLobbyProtocol protocol;
        private GameBootstrap bootstrap;
        private OnlineRaceHostWorld hostWorld;
        private Func<int, WeaponKind> drawPickup;
        private OnlineHostLocalPresentation hostPresentation;
        private OnlineRaceClientPresentation clientPresentation;
        private OnlineLocalInputSender localInput;
        private OnlineRaceHud raceHud;
        private OnlineCombatPresentation combatPresentation;
        private OnlineAudioPresentation onlineAudio;
        private OnlineRaceMessageRouting routing;
        private DrivingWorldSnapshot tireSnapshot;
        private uint lastHostCameraCombatEvent;
        private double tireSnapshotReceivedAt;
        private bool initialized;
        private bool stopping;
        private GameObject suspendedOfflineCircuit;
        private bool offlineCircuitWasActive;
        private Canvas suspendedOfflineCanvas;
        private bool offlineCanvasWasEnabled;
        private SceneAuthoredTrackPreload scenePreload;
        private CancellationTokenSource sceneLoadCancellation;
        private uint loadingRound;

        private PresentationResponseLevel CameraMotion =>
            bootstrap.DemoPreferences?.CameraMotion ?? PresentationResponseLevel.Full;
        private PresentationResponseLevel ControllerVibration =>
            bootstrap.DemoPreferences?.ControllerVibration ?? PresentationResponseLevel.Full;

        public bool IsRoundActive => hostWorld != null || clientPresentation != null;
        public bool IsHostRound => hostWorld != null;
        internal string LocalResultHighlights => raceHud?.LocalResultHighlights;
        public void SetLocalControlsSuspended(bool suspended)
        {
            localInput?.SetControlsSuspended(suspended);
            hostPresentation?.SetRumbleSuspended(suspended);
            clientPresentation?.SetRumbleSuspended(suspended);
        }
        public event Action RoundStarted;
        public event Action<string> RoundStopped;

        public void Initialize(OnlineLobbyProtocol lobbyProtocol, GameBootstrap stageBootstrap,
            Func<int, WeaponKind> drawPickup = null)
        {
            if (initialized) throw new InvalidOperationException("This online round coordinator is already initialized.");
            protocol = lobbyProtocol ?? throw new ArgumentNullException(nameof(lobbyProtocol));
            bootstrap = stageBootstrap ?? throw new ArgumentNullException(nameof(stageBootstrap));
            this.drawPickup = drawPickup;
            protocol.SnapshotChanged += OnLobbySnapshot;
            if (protocol.IsHost) protocol.SetRoundCompositionHandler(ComposeHostRound);
            initialized = true;
            if (protocol.Snapshot != null) OnLobbySnapshot(protocol.Snapshot);
        }

        private bool ComposeHostRound(LobbySnapshot lockedRoster)
        {
            if (!initialized || !protocol.IsHost || IsRoundActive || lockedRoster == null ||
                lockedRoster.Phase != OnlinePhase.Countdown || protocol.HostAuthority == null)
                return false;

            try
            {
                hostWorld = gameObject.AddComponent<OnlineRaceHostWorld>();
                hostWorld.Aborted += OnHostAborted;
                hostWorld.Initialize(protocol.HostAuthority, bootstrap.VisualStyle, scenePreload, drawPickup: drawPickup);
                scenePreload = null;
                routing = new OnlineRaceMessageRouting(protocol.Network, lockedRoster, hostWorld);
                hostPresentation = gameObject.AddComponent<OnlineHostLocalPresentation>();
                hostPresentation.Initialize(lockedRoster, protocol.LocalPeer, hostWorld,
                    CameraMotion);
                localInput = gameObject.AddComponent<OnlineLocalInputSender>();
                localInput.Initialize(lockedRoster, protocol.LocalPeer, protocol, routing);
                hostPresentation.BindControllerRumble(localInput, ControllerVibration);
                localInput.SpectateNextRequested += OnSpectateNextRequested;
                raceHud = gameObject.AddComponent<OnlineRaceHud>();
                raceHud.Initialize(lockedRoster, protocol.LocalPeer);
                raceHud.Bind(routing);
                combatPresentation = gameObject.AddComponent<OnlineCombatPresentation>();
                combatPresentation.Initialize(hostWorld.PickupPositions, true, bootstrap.VisualStyle);
                combatPresentation.Bind(routing);
                if (bootstrap.AudioPresentation != null)
                {
                    onlineAudio = gameObject.AddComponent<OnlineAudioPresentation>();
                    onlineAudio.Initialize(lockedRoster, protocol.LocalPeer, bootstrap.AudioPresentation);
                    onlineAudio.Bind(routing);
                }
                SuspendOfflinePresentation();
                bootstrap.ApplyTrackAtmosphere(hostWorld != null ? hostWorld.TrackPresentationRoot :
                    clientPresentation.TrackPresentationRoot);
                bootstrap.VfxPresentation?.SetOnlineTireFeedback(true);
                routing.HostSnapshotPublished += CaptureTireSnapshot;
                hostWorld.Race.RaceStateChanged += OnHostRaceStateChanged;
                RoundStarted?.Invoke();
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                CleanupRound(publishHostAbort: false, "Online host round could not start: " + exception.Message);
                return false;
            }
        }

        private void OnLobbySnapshot(LobbySnapshot snapshot)
        {
            if (!initialized || snapshot == null) return;
            if (snapshot.Phase == OnlinePhase.Lobby)
            {
                CancelSceneLoad();
                if (IsRoundActive) CleanupRound(publishHostAbort: false, "Online round returned to the lobby.");
                return;
            }

            if (snapshot.Phase == OnlinePhase.Loading)
            {
                if (loadingRound != snapshot.Round) _ = LoadSceneForRoundAsync(snapshot);
                return;
            }

            // The host composes synchronously from the accepted Start command. Clients
            // wait for the host's locked roster and own presentation only.
            if (protocol.IsHost || IsRoundActive) return;
            try
            {
                clientPresentation = gameObject.AddComponent<OnlineRaceClientPresentation>();
                clientPresentation.Initialize(snapshot, protocol.LocalPeer, bootstrap.VisualStyle, scenePreload,
                    CameraMotion);
                scenePreload = null;
                routing = new OnlineRaceMessageRouting(protocol.Network, snapshot, pickupCount: clientPresentation.PickupPositions.Count);
                clientPresentation.BindAcceptedSnapshots(routing);
                localInput = gameObject.AddComponent<OnlineLocalInputSender>();
                localInput.Initialize(snapshot, protocol.LocalPeer, protocol, routing);
                clientPresentation.BindControllerRumble(localInput, ControllerVibration);
                localInput.SpectateNextRequested += OnSpectateNextRequested;
                raceHud = gameObject.AddComponent<OnlineRaceHud>();
                raceHud.Initialize(snapshot, protocol.LocalPeer);
                raceHud.Bind(routing);
                combatPresentation = gameObject.AddComponent<OnlineCombatPresentation>();
                combatPresentation.Initialize(clientPresentation.PickupPositions, false, bootstrap.VisualStyle);
                combatPresentation.Bind(routing);
                if (bootstrap.AudioPresentation != null)
                {
                    onlineAudio = gameObject.AddComponent<OnlineAudioPresentation>();
                    onlineAudio.Initialize(snapshot, protocol.LocalPeer, bootstrap.AudioPresentation);
                    onlineAudio.Bind(routing);
                }
                SuspendOfflinePresentation();
                bootstrap.ApplyTrackAtmosphere(hostWorld != null ? hostWorld.TrackPresentationRoot :
                    clientPresentation.TrackPresentationRoot);
                bootstrap.VfxPresentation?.SetOnlineTireFeedback(true);
                routing.SnapshotAccepted += CaptureTireSnapshot;
                RoundStarted?.Invoke();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                CleanupRound(publishHostAbort: false, "Online client round could not start: " + exception.Message);
            }
        }

        private async System.Threading.Tasks.Task LoadSceneForRoundAsync(LobbySnapshot snapshot)
        {
            CancelSceneLoad();
            loadingRound = snapshot.Round;
            if (!TrackCatalog.TryGet(snapshot.TrackId, out TrackDefinition definition) ||
                !definition.IsSceneAuthored || definition.ContentRevision != snapshot.TrackContentRevision)
            {
                protocol?.ReportTrackLoaded(false, snapshot.TrackId, snapshot.TrackContentRevision, snapshot.Round);
                return;
            }
            var cancellation = new CancellationTokenSource();
            sceneLoadCancellation = cancellation;
            try
            {
                SceneAuthoredTrackPreload loaded = await SceneAuthoredTrackPreload.LoadAsync(
                    definition.ScenePath, definition.Id, definition.ContentRevision, cancellation.Token,
                    definition.RaceFormat);
                if (cancellation.IsCancellationRequested || protocol == null ||
                    protocol.Snapshot?.Phase != OnlinePhase.Loading ||
                    protocol.Snapshot.Round != snapshot.Round)
                { loaded.Dispose(); return; }
                scenePreload = loaded;
                protocol.ReportTrackLoaded(true, snapshot.TrackId, snapshot.TrackContentRevision, snapshot.Round);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                if (!cancellation.IsCancellationRequested)
                    protocol?.ReportTrackLoaded(false, snapshot.TrackId, snapshot.TrackContentRevision, snapshot.Round);
            }
        }

        private void CancelSceneLoad()
        {
            sceneLoadCancellation?.Cancel();
            sceneLoadCancellation?.Dispose();
            sceneLoadCancellation = null;
            scenePreload?.Dispose();
            scenePreload = null;
            loadingRound = 0;
        }

        private void FixedUpdate()
        {
            // OnlineRaceHostWorld has an earlier execution order, making this an
            // explicit post-physics snapshot cadence rather than a per-frame send.
            if (hostWorld != null && routing != null)
                routing.PublishHostSnapshot(Time.realtimeSinceStartupAsDouble);
        }

        private void Update()
        {
            if (initialized && protocol != null && protocol.TerminalMessage != null && IsRoundActive)
                CleanupRound(publishHostAbort: protocol.IsHost, protocol.TerminalMessage);
        }

        private void CaptureTireSnapshot(DrivingWorldSnapshot snapshot)
        {
            tireSnapshot = snapshot;
            tireSnapshotReceivedAt = Time.realtimeSinceStartupAsDouble;
            if (snapshot.Phase == DrivingPhase.Racing)
                foreach (DrivingRacerState racer in snapshot.Racers)
                    bootstrap.ObserveOnlineTracksideRacer(new Vector3(racer.Position.X, racer.Position.Y, racer.Position.Z), racer.SpeedKph);
            if (hostPresentation == null || snapshot.CombatEvents == null) return;
            foreach (DrivingCombatEvent hit in snapshot.CombatEvents)
            {
                if (hit.Id <= lastHostCameraCombatEvent || hit.Kind != DrivingCombatEventKind.Hit) continue;
                hostPresentation.PresentWeaponHit(hit.TargetId, new Vector3(hit.Position.X, hit.Position.Y, hit.Position.Z));
                lastHostCameraCombatEvent = hit.Id;
            }
        }

        private void LateUpdate()
        {
            LocalRaceVfxPresentation vfx = bootstrap?.VfxPresentation;
            if (vfx == null || tireSnapshot == null) return;
            bool moving = tireSnapshot.Phase == DrivingPhase.Racing &&
                Time.realtimeSinceStartupAsDouble - tireSnapshotReceivedAt <= .35;
            for (int slot = 0; slot < tireSnapshot.Racers.Length; slot++)
            {
                DrivingRacerState state = tireSnapshot.Racers[slot];
                if (moving && state.TireScrubDepth > 0)
                {
                    if (hostWorld != null && hostWorld.TryGetVehicle(state.RacerId, out var vehicle) &&
                        vehicle.TryGetRearTireContact(out WheelHit hit))
                    {
                        vfx.UpdateOnlineTireFeedback(slot, true, hit.point, hit.normal);
                        continue;
                    }
                    if (clientPresentation != null && clientPresentation.TryGetProxy(state.RacerId, out Transform proxy))
                    {
                        Vector3 point = proxy.position - .6f * proxy.forward - (.001f * state.TireScrubDepth) * proxy.up;
                        vfx.UpdateOnlineTireFeedback(slot, true, point, proxy.up);
                        continue;
                    }
                }
                vfx.UpdateOnlineTireFeedback(slot, false, default, default);
            }
        }

        private void OnHostRaceStateChanged(Core.RaceManager.RaceState state)
        {
            // The input sender gates controls on the published lobby phase. The host
            // world enters Racing after countdown, so that transition must reach all
            // peers before their first race input can be submitted.
            if (state == Core.RaceManager.RaceState.Racing ||
                state == Core.RaceManager.RaceState.Finished)
                protocol?.PublishAuthoritySnapshot();
        }

        private void OnSpectateNextRequested(uint localRacerId)
        {
            if (hostPresentation != null) hostPresentation.TryCycleTarget(localRacerId);
            else clientPresentation?.TryCycleTarget(localRacerId);
        }

        private void OnHostAborted(string reason)
        {
            if (!stopping) CleanupRound(publishHostAbort: true, reason);
        }

        /// <summary>Called by the lobby entry on leave, connection failure and destruction.</summary>
        public void AbortRound(string reason = "Online round ended.") => CleanupRound(publishHostAbort: protocol != null && protocol.IsHost, reason);

        private void CleanupRound(bool publishHostAbort, string reason)
        {
            if (stopping) return;
            stopping = true;
            bool hadRound = IsRoundActive;
            if (protocol == null || protocol.Snapshot?.Phase == OnlinePhase.Lobby)
                CancelSceneLoad();
            if (hostWorld != null)
            {
                if (hostWorld.Race != null) hostWorld.Race.RaceStateChanged -= OnHostRaceStateChanged;
                hostWorld.Aborted -= OnHostAborted;
            }
            if (localInput != null)
            {
                hostPresentation?.SetRumbleSuspended(true);
                clientPresentation?.SetRumbleSuspended(true);
                localInput.SpectateNextRequested -= OnSpectateNextRequested;
                localInput.Shutdown();
                Destroy(localInput);
                localInput = null;
            }
            if (raceHud != null)
            {
                raceHud.Shutdown();
                Destroy(raceHud);
                raceHud = null;
            }
            if (combatPresentation != null)
            {
                combatPresentation.Shutdown();
                Destroy(combatPresentation);
                combatPresentation = null;
            }
            if (onlineAudio != null)
            {
                onlineAudio.Shutdown();
                Destroy(onlineAudio);
                onlineAudio = null;
            }
            if (routing != null)
            {
                routing.HostSnapshotPublished -= CaptureTireSnapshot;
                routing.SnapshotAccepted -= CaptureTireSnapshot;
                routing.Dispose();
            }
            routing = null;
            tireSnapshot = null;
            lastHostCameraCombatEvent = 0;
            bootstrap?.VfxPresentation?.SetOnlineTireFeedback(false);
            if (hostPresentation != null)
            {
                hostPresentation.Shutdown();
                Destroy(hostPresentation);
                hostPresentation = null;
            }
            if (clientPresentation != null)
            {
                clientPresentation.Shutdown();
                Destroy(clientPresentation);
                clientPresentation = null;
            }
            if (hostWorld != null)
            {
                hostWorld.Shutdown();
                Destroy(hostWorld);
                hostWorld = null;
            }
            RestoreOfflinePresentation();
            if (publishHostAbort) protocol?.PublishAuthoritySnapshot();
            stopping = false;
            if (hadRound) RoundStopped?.Invoke(reason);
        }

        private void OnDisable() => DisposeCoordinator();
        private void OnDestroy() => DisposeCoordinator();

        private void SuspendOfflinePresentation()
        {
            if (bootstrap == null) return;
            bootstrap.GetComponent<PlaytestDiagnostics>()?.SetOnlineInputSource(localInput.AppendDebugInputs);
            suspendedOfflineCircuit = bootstrap.CircuitRoot;
            if (suspendedOfflineCircuit != null)
            {
                offlineCircuitWasActive = suspendedOfflineCircuit.activeSelf;
                suspendedOfflineCircuit.SetActive(false);
            }
            suspendedOfflineCanvas = bootstrap.Presentation != null ? bootstrap.Presentation.PresentationCanvas : null;
            if (suspendedOfflineCanvas != null)
            {
                offlineCanvasWasEnabled = suspendedOfflineCanvas.enabled;
                suspendedOfflineCanvas.enabled = false;
            }
        }

        private void RestoreOfflinePresentation()
        {
            if (bootstrap != null) bootstrap.GetComponent<PlaytestDiagnostics>()?.SetOnlineInputSource(null);
            if (suspendedOfflineCircuit != null) suspendedOfflineCircuit.SetActive(offlineCircuitWasActive);
            if (suspendedOfflineCanvas != null) suspendedOfflineCanvas.enabled = offlineCanvasWasEnabled;
            if (bootstrap != null) bootstrap.ApplyTrackAtmosphere(bootstrap.CircuitRoot);
            suspendedOfflineCircuit = null;
            suspendedOfflineCanvas = null;
        }

        private void DisposeCoordinator()
        {
            if (!initialized) return;
            CleanupRound(publishHostAbort: false, "Online round coordinator was disabled.");
            CancelSceneLoad();
            if (protocol != null)
            {
                protocol.SnapshotChanged -= OnLobbySnapshot;
                if (protocol.IsHost) protocol.SetRoundCompositionHandler(null);
            }
            RoundStarted = null;
            RoundStopped = null;
            protocol = null;
            bootstrap = null;
            initialized = false;
        }
    }
}
