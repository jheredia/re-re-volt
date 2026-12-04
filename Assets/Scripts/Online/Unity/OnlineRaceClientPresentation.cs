using System;
using System.Collections.Generic;
using Core;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using Vehicle;

namespace ReReVolt.Online.Unity
{
    /// <summary>
    /// Client-only view of host-accepted driving snapshots. This component owns visual
    /// proxy cars, a non-colliding visual course, and peer-local chase cameras;
    /// it never creates vehicle physics, input devices, or a client race simulation.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class OnlineRaceClientPresentation : MonoBehaviour
    {
        private const float TeleportDistance = 8f;
        private const float MinimumBlendSeconds = .035f;
        private const float MaximumBlendSeconds = .12f;

        private sealed class Proxy
        {
            public uint RacerId;
            public GameObject Car;
            public Renderer[] Renderers;
            public Vector3 FromPosition, TargetPosition;
            public Quaternion FromRotation, TargetRotation;
            public double ReceivedAt, PreviousReceivedAt;
            public float BlendSeconds;
            public uint RecoveryRevision;
            public bool HasState;
            public bool Snapped;
            public bool Recovered;
            public float ScrubSpeed;
            public Vector3 Velocity;
        }

        private sealed class LocalView
        {
            public uint RacerId;
            public Camera Camera;
            public ChaseCamera Chase;
            public uint PreferredTargetId;
            public uint WatchedTargetId;
            public RacerRumble Rumble;
            public float NextScrubRumble;
        }

        private readonly Dictionary<uint, Proxy> proxies = new Dictionary<uint, Proxy>(4);
        private readonly List<LocalView> localViews = new List<LocalView>(4);
        private readonly List<LobbyRacer> localHumans = new List<LobbyRacer>(4);
        private OnlineRaceMessageRouting routing;
        private VisualStyleController visualStyle;
        private ITrackRuntime visualTrack;
        private CameraObstacleMap cameraObstacles;
        private GameObject content;
        private LobbySnapshot roster;
        private DrivingWorldSnapshot latestSnapshot;
        private bool initialized;
        private uint lastCameraCombatEvent;

        internal GameObject TrackPresentationRoot => visualTrack?.Root;
        public bool IsInitialized => initialized;
        public int ProxyCount => proxies.Count;
        public int LocalCameraCount => localViews.Count;
        public IReadOnlyList<Vector3> PickupPositions => visualTrack?.PickupPositions;

        /// <summary>
        /// Creates the static client presentation roster. The caller must pass the locked
        /// roster and its own authenticated peer id; no state in this class is authoritative.
        /// </summary>
        public void Initialize(LobbySnapshot lockedRoster, string localPeer, VisualStyleController style = null,
            SceneAuthoredTrackPreload preload = null, PresentationResponseLevel cameraMotion = PresentationResponseLevel.Full)
        {
            if (initialized || content != null) throw new InvalidOperationException("This client presentation already owns a round.");
            if (lockedRoster == null || lockedRoster.Phase == OnlinePhase.Lobby ||
                lockedRoster.Phase == OnlinePhase.Loading || lockedRoster.Round == 0 ||
                lockedRoster.Racers == null || lockedRoster.Racers.Length < 1 || lockedRoster.Racers.Length > LocalPlayerRules.MaximumPlayers ||
                string.IsNullOrWhiteSpace(localPeer))
                throw new ArgumentException("A locked race roster and authenticated local peer are required.");

            roster = Copy(lockedRoster);
            visualStyle = style;
            localHumans.Clear();
            var ids = new HashSet<uint>();
            foreach (LobbyRacer racer in roster.Racers)
            {
                if (racer == null || racer.Id == 0 || !ids.Add(racer.Id))
                    throw new ArgumentException("The locked roster contains an invalid racer.", nameof(lockedRoster));
                if (!racer.Bot && string.Equals(racer.Peer, localPeer, StringComparison.Ordinal))
                    localHumans.Add(racer);
            }
            localHumans.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            if (localHumans.Count == 0)
                throw new ArgumentException("The local peer does not own a human racer in this roster.", nameof(localPeer));

            try
            {
                content = new GameObject("Online Client Presentation " + roster.Round);
                content.transform.SetParent(transform, false);
                // The client needs the selected course to see and navigate, but it
                // never runs local checkpoint, collision, or race authority.
                if (!TrackCatalog.TryGet(roster.TrackId, out TrackDefinition definition) || !definition.IsAvailable)
                    throw new InvalidOperationException("The selected online track is unavailable.");
                GameObject rulesObject = new GameObject("Visual Track Rules (Inactive)");
                rulesObject.transform.SetParent(content.transform, false);
                RaceManager visualRules = rulesObject.AddComponent<RaceManager>();
                visualRules.ControlsGlobalGameState = false;
                if (!visualRules.ConfigureRace(definition.LapCount, definition.OrderedCheckpointCount, definition.RaceFormat))
                    throw new InvalidOperationException("The visual track rejected its authored configuration.");
                visualTrack = definition.IsSceneAuthored
                    ? (preload ?? throw new InvalidOperationException("Authored online track was not preloaded."))
                        .Bind(definition.Id, null, visualStyle, SceneTrackMode.VisualOnly)
                    : new TrackSession(TrackCatalog.Entries, roster.TrackId)
                        .BuildSelected(visualRules, content.transform, visualStyle);
                cameraObstacles = visualTrack is SceneAuthoredTrackRuntime authored
                    ? authored.CameraObstacles : CameraObstacleMap.Capture(visualTrack.Root.transform);
                foreach (Collider collider in visualTrack.Root.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
                foreach (LobbyRacer racer in roster.Racers) CreateProxy(racer);
                for (int i = 0; i < localHumans.Count; i++) CreateLocalView(localHumans[i], i, cameraMotion);
                RefreshViewports();
                initialized = true;
            }
            catch
            {
                Shutdown();
                throw;
            }
        }

        /// <summary>Connects this view only to snapshots already accepted by the routing contract.</summary>
        public void BindAcceptedSnapshots(OnlineRaceMessageRouting messageRouting)
        {
            if (!initialized) throw new InvalidOperationException("Initialize client presentation before binding snapshots.");
            if (routing != null) throw new InvalidOperationException("This client presentation is already bound to a router.");
            if (messageRouting == null || messageRouting.IsHost)
                throw new ArgumentException("Only a non-host routing client can feed this presentation.", nameof(messageRouting));
            routing = messageRouting;
            routing.SnapshotAccepted += ApplyAcceptedSnapshot;
            DrivingWorldSnapshot latest = routing.LatestSnapshot;
            if (latest != null) ApplyAcceptedSnapshot(latest);
        }

        /// <summary>
        /// Applies an already-validated snapshot. It only targets proxy transforms and never
        /// writes a Rigidbody, WheelCollider, race manager, or local input state.
        /// </summary>
        public void ApplyAcceptedSnapshot(DrivingWorldSnapshot snapshot)
        {
            if (!initialized || snapshot == null || snapshot.Racers == null) return;
            latestSnapshot = snapshot;
            foreach (DrivingRacerState state in snapshot.Racers)
            {
                if (!proxies.TryGetValue(state.RacerId, out Proxy proxy) || proxy.Car == null) continue;
                Vector3 position = Vector(state.Position);
                Quaternion rotation = Rotation(state.Rotation);
                double now = Time.realtimeSinceStartupAsDouble;
                bool snap = !proxy.HasState || state.RecoveryRevision != proxy.RecoveryRevision ||
                    Vector3.Distance(proxy.TargetPosition, position) >= TeleportDistance;
                if (snap)
                {
                    proxy.Car.transform.SetPositionAndRotation(position, rotation);
                    proxy.FromPosition = proxy.TargetPosition = position;
                    proxy.FromRotation = proxy.TargetRotation = rotation;
                    proxy.BlendSeconds = 0;
                }
                else
                {
                    AdvanceProxy(proxy, now);
                    proxy.FromPosition = proxy.Car.transform.position;
                    proxy.FromRotation = proxy.Car.transform.rotation;
                    proxy.TargetPosition = position;
                    proxy.TargetRotation = rotation;
                    proxy.BlendSeconds = Mathf.Clamp((float)(now - proxy.PreviousReceivedAt),
                        MinimumBlendSeconds, MaximumBlendSeconds);
                }
                proxy.ReceivedAt = proxy.PreviousReceivedAt = now;
                proxy.Recovered = proxy.HasState && proxy.RecoveryRevision != state.RecoveryRevision;
                proxy.RecoveryRevision = state.RecoveryRevision;
                proxy.ScrubSpeed = state.TireScrubDepth > 0 && state.FinishPosition == 0 ? state.SpeedKph : 0f;
                proxy.Snapped = snap;
                proxy.Velocity = Vector(state.Velocity);
                proxy.HasState = true;
            }
            RefreshSpectatorViews(snapshot);
            foreach (LocalView view in localViews)
            {
                uint targetId = view.WatchedTargetId != 0 ? view.WatchedTargetId : view.RacerId;
                if (!proxies.TryGetValue(targetId, out Proxy proxy) || !proxy.HasState) continue;
                if (proxy.Snapped) view.Chase.SnapToTarget();
                view.Chase.SetDynamicFraming(snapshot.Phase == DrivingPhase.Racing);
                view.Chase.SetGridCountdown(snapshot.Phase == DrivingPhase.Countdown ? snapshot.Countdown : 0);
                view.Chase.SetRemoteMotion(proxy.Velocity);
                if (snapshot.Phase != DrivingPhase.Racing) view.Rumble?.Reset();
                if (targetId != view.RacerId || snapshot.Phase != DrivingPhase.Racing) continue;
                if (proxy.Recovered)
                {
                    view.Chase.AddImpulse(Vector3.up * .038f);
                    view.Rumble?.Pulse(.18f, .11f, .11f);
                }
                if (view.Rumble != null && proxy.ScrubSpeed > 0f && Time.unscaledTime >= view.NextScrubRumble)
                {
                    view.Rumble.Pulse(.07f, Mathf.Lerp(.12f, .26f, Mathf.InverseLerp(6f, 90f, proxy.ScrubSpeed)), .09f);
                    view.NextScrubRumble = Time.unscaledTime + .18f;
                }
            }
            if (snapshot.CombatEvents == null) return;
            foreach (DrivingCombatEvent hit in snapshot.CombatEvents)
            {
                if (hit.Id <= lastCameraCombatEvent) continue;
                foreach (LocalView view in localViews)
                {
                    if (view.WatchedTargetId != 0 || snapshot.Phase != DrivingPhase.Racing) continue;
                    if (hit.Kind == DrivingCombatEventKind.Hit && view.RacerId == hit.TargetId)
                    {
                        view.Chase.AddContactImpulse(Vector(hit.Position), .12f);
                        view.Rumble?.Pulse(.36f, .44f, .13f);
                    }
                    if (hit.Kind == DrivingCombatEventKind.WallGrind && view.RacerId == hit.ShooterId)
                        view.Rumble?.Pulse(.05f, .31f, .09f);
                }
                lastCameraCombatEvent = hit.Id;
            }
        }

        internal void BindControllerRumble(OnlineLocalInputSender input, PresentationResponseLevel level)
        {
            foreach (LocalView view in localViews)
                if (input.TryGetPairedUser(view.RacerId, out var user)) view.Rumble = new RacerRumble(user, level);
        }

        internal void SetRumbleSuspended(bool suspended)
        {
            foreach (LocalView view in localViews) view.Rumble?.SetSuspended(suspended);
        }

        private void RefreshSpectatorViews(DrivingWorldSnapshot snapshot)
        {
            if (snapshot.Phase != DrivingPhase.Racing) return;
            foreach (LocalView view in localViews)
            {
                bool finished = false;
                foreach (DrivingRacerState state in snapshot.Racers)
                    if (state.RacerId == view.RacerId) { finished = state.FinishPosition > 0; break; }
                if (!finished || view.Chase == null) continue;
                int leadingPosition = int.MaxValue;
                Transform target = null;
                uint targetId = 0;
                foreach (DrivingRacerState state in snapshot.Racers)
                {
                    if (state.FinishPosition > 0 || !proxies.TryGetValue(state.RacerId, out Proxy proxy) ||
                        proxy.Car == null) continue;
                    if (state.RacerId == view.PreferredTargetId)
                    {
                        targetId = state.RacerId;
                        target = proxy.Car.transform;
                        break;
                    }
                    if (state.PositionInRace >= leadingPosition) continue;
                    leadingPosition = state.PositionInRace;
                    targetId = state.RacerId;
                    target = proxy.Car.transform;
                }
                if (view.PreferredTargetId != 0 && view.PreferredTargetId != targetId)
                    view.PreferredTargetId = 0;
                view.WatchedTargetId = targetId;
                if (target != null && view.Chase.FollowTarget != target)
                {
                    view.Chase.Initialize(target);
                    view.Chase.GetComponent<NearCameraPresentationOcclusion>().Initialize(target);
                }
            }
        }

        /// <summary>Changes one finished local view using only accepted host standings and visual proxies.</summary>
        public bool TryCycleTarget(uint localRacerId)
        {
            DrivingWorldSnapshot snapshot = latestSnapshot;
            if (!initialized || snapshot?.Phase != DrivingPhase.Racing || snapshot.Racers == null) return false;
            LocalView view = null;
            foreach (LocalView candidate in localViews)
                if (candidate.RacerId == localRacerId) { view = candidate; break; }
            if (view == null || view.Chase == null) return false;
            bool ownerFinished = false;
            int currentPosition = -1;
            foreach (DrivingRacerState state in snapshot.Racers)
            {
                if (state.RacerId == localRacerId) ownerFinished = state.FinishPosition > 0;
                if (state.RacerId == view.WatchedTargetId && state.FinishPosition == 0)
                    currentPosition = state.PositionInRace;
            }
            if (!ownerFinished) return false;
            uint nextId = 0;
            int nextPosition = int.MaxValue;
            uint leaderId = 0;
            int leadingPosition = int.MaxValue;
            foreach (DrivingRacerState state in snapshot.Racers)
            {
                if (state.FinishPosition > 0 || !proxies.TryGetValue(state.RacerId, out Proxy proxy) ||
                    proxy.Car == null) continue;
                if (state.PositionInRace < leadingPosition)
                {
                    leadingPosition = state.PositionInRace;
                    leaderId = state.RacerId;
                }
                if (state.PositionInRace > currentPosition && state.PositionInRace < nextPosition)
                {
                    nextPosition = state.PositionInRace;
                    nextId = state.RacerId;
                }
            }
            if (nextId == 0) nextId = leaderId;
            if (nextId == 0 || nextId == view.WatchedTargetId) return false;
            view.PreferredTargetId = nextId;
            RefreshSpectatorViews(snapshot);
            return true;
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            foreach (LocalView view in localViews) view.Rumble?.Tick();
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (Proxy proxy in proxies.Values) AdvanceProxy(proxy, now);
        }

        private static void AdvanceProxy(Proxy proxy, double now)
        {
            if (!proxy.HasState || proxy.Car == null || proxy.BlendSeconds <= 0) return;
            float blend = Mathf.Clamp01((float)((now - proxy.ReceivedAt) / proxy.BlendSeconds));
            proxy.Car.transform.SetPositionAndRotation(
                Vector3.LerpUnclamped(proxy.FromPosition, proxy.TargetPosition, blend),
                Quaternion.SlerpUnclamped(proxy.FromRotation, proxy.TargetRotation, blend));
        }

        public bool TryGetProxy(uint racerId, out Transform proxy)
        {
            if (proxies.TryGetValue(racerId, out Proxy value) && value.Car != null)
            {
                proxy = value.Car.transform;
                return true;
            }
            proxy = null;
            return false;
        }

        public bool TryGetLocalCamera(uint racerId, out Camera camera)
        {
            for (int i = 0; i < localViews.Count; i++)
            {
                if (localViews[i].RacerId != racerId) continue;
                camera = localViews[i].Camera;
                return camera != null;
            }
            camera = null;
            return false;
        }

        private void CreateProxy(LobbyRacer racer)
        {
            GameObject car = PrototypeVehicleFactory.CreatePresentationProxy(new Pose(Vector3.zero, Quaternion.identity),
                (VehicleFamilyId)racer.VehicleFamily);
            car.name = "Online Presentation Racer " + racer.Id;
            car.transform.SetParent(content.transform, true);
            Renderer[] renderers = car.GetComponentsInChildren<Renderer>(true);
            try
            {
                if (visualStyle != null)
                    for (int i = 0; i < renderers.Length; i++)
                        visualStyle.RegisterRenderer(renderers[i], renderers[i] is MeshRenderer,
                            outlineWidth: PrototypeVehicleFactory.InkOutlineWidth);
                proxies.Add(racer.Id, new Proxy { RacerId = racer.Id, Car = car, Renderers = renderers });
            }
            catch
            {
                if (visualStyle != null)
                    for (int i = 0; i < renderers.Length; i++) visualStyle.UnregisterRenderer(renderers[i]);
                Release(car);
                throw;
            }
        }

        private void CreateLocalView(LobbyRacer racer, int displayIndex, PresentationResponseLevel cameraMotion)
        {
            if (!proxies.TryGetValue(racer.Id, out Proxy proxy) || proxy.Car == null)
                throw new InvalidOperationException("A local player camera requires a presentation proxy.");
            GameObject cameraObject = new GameObject("Online Player Camera " + (displayIndex + 1));
            cameraObject.transform.SetParent(content.transform, false);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 500f;
            camera.fieldOfView = 65f;
            camera.depth = 10 + displayIndex;
            ChaseCamera chase = cameraObject.AddComponent<ChaseCamera>();
            chase.SetMotionLevel(cameraMotion);
            chase.SetObstacleMap(cameraObstacles);
            chase.Initialize(proxy.Car.transform);
            cameraObject.AddComponent<NearCameraPresentationOcclusion>().Initialize(proxy.Car.transform);
            localViews.Add(new LocalView { RacerId = racer.Id, Camera = camera, Chase = chase });
        }

        private void RefreshViewports()
        {
            for (int i = 0; i < localViews.Count; i++)
            {
                Viewport viewport = LocalPlayerRules.GetViewport(localViews.Count, i);
                localViews[i].Camera.rect = new Rect(viewport.X, viewport.Y, viewport.Width, viewport.Height);
            }
        }

        public void Shutdown()
        {
            if (routing != null) routing.SnapshotAccepted -= ApplyAcceptedSnapshot;
            routing = null;
            lastCameraCombatEvent = 0;
            foreach (Proxy proxy in proxies.Values)
                if (visualStyle != null && proxy.Renderers != null)
                    for (int i = 0; i < proxy.Renderers.Length; i++) visualStyle.UnregisterRenderer(proxy.Renderers[i]);
            proxies.Clear();
            foreach (LocalView view in localViews) view.Rumble?.Reset();
            localViews.Clear();
            localHumans.Clear();
            visualTrack?.Dispose();
            visualTrack = null;
            cameraObstacles = null;
            if (content != null)
            {
                content.SetActive(false);
                Release(content);
            }
            content = null;
            roster = null;
            latestSnapshot = null;
            visualStyle = null;
            initialized = false;
        }

        private static Vector3 Vector(WorldVector value) => new Vector3(value.X, value.Y, value.Z);
        private static Quaternion Rotation(WorldRotation value) => new Quaternion(value.X, value.Y, value.Z, value.W);
        private static void Release(GameObject value)
        {
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
        private static LobbySnapshot Copy(LobbySnapshot source)
        {
            LobbyRacer[] racers = new LobbyRacer[source.Racers.Length];
            for (int i = 0; i < racers.Length; i++)
            {
                LobbyRacer racer = source.Racers[i];
                racers[i] = racer == null ? null : new LobbyRacer
                {
                    Id = racer.Id, Peer = racer.Peer, Slot = racer.Slot, Bot = racer.Bot,
                    Ready = racer.Ready, VehicleFamily = racer.VehicleFamily
                };
            }
            return new LobbySnapshot
            {
                Epoch = source.Epoch, Revision = source.Revision, Round = source.Round, HostPeer = source.HostPeer,
                TrackId = source.TrackId, TrackContentRevision = source.TrackContentRevision,
                HandlingModel = source.HandlingModel, Phase = source.Phase, Peers = source.Peers == null ? null : (string[])source.Peers.Clone(), Racers = racers
            };
        }

        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
