using System;
using System.Collections.Generic;
using AudioPresentation;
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
            public VehicleFamilyVisual FamilyVisual;
            public Vector3 FromPosition, TargetPosition;
            public Quaternion FromRotation, TargetRotation;
            public double ReceivedAt, PreviousReceivedAt;
            public float BlendSeconds;
            public uint RecoveryRevision;
            public bool HasState;
            public bool Snapped;
            public bool Recovered;
            public bool Finished;
            public int NextCheckpoint;
            public float ScrubSpeed;
            public Vector3 Velocity;
            public bool Supported;
            public TrackSurfaceKind RoadSurface;
            public float Landing, Impact;
            public float PreviousRaceElapsed, NextImpactAt;
            public Vector3 Contact, ImpactDirection, RoadPoint, RoadNormal;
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
        private CameraCourseGuide cameraCourse;
        private RcAudioPresentation drivingAudio;
        private LocalRaceVfxPresentation drivingVfx;
        private GameObject content;
        private LobbySnapshot roster;
        private DrivingWorldSnapshot latestSnapshot;
        private TrackSweeper[] sweepers = Array.Empty<TrackSweeper>();
        private TrackSlalomPole[] slalomPoles = Array.Empty<TrackSlalomPole>();
        private TrackFoamChicaneBlock[] foamBlocks = Array.Empty<TrackFoamChicaneBlock>();
        private TrackTeeterBridge[] teeterBridges = Array.Empty<TrackTeeterBridge>();
        private float sweeperFromElapsed;
        private float sweeperBlendSeconds;
        private double sweeperReceivedAt;
        private bool initialized;
        private uint lastCameraCombatEvent;

        internal GameObject TrackPresentationRoot => visualTrack?.Root;
        internal CameraCourseGuide HudCourse => cameraCourse;
        public bool IsInitialized => initialized;
        public int ProxyCount => proxies.Count;
        public int LocalCameraCount => localViews.Count;
        public IReadOnlyList<Vector3> PickupPositions => visualTrack?.PickupPositions;

        /// <summary>
        /// Creates the static client presentation roster. The caller must pass the locked
        /// roster and its own authenticated peer id; no state in this class is authoritative.
        /// </summary>
        public void Initialize(LobbySnapshot lockedRoster, string localPeer, VisualStyleController style = null,
            SceneAuthoredTrackPreload preload = null, PresentationResponseLevel cameraMotion = PresentationResponseLevel.Full,
            RcAudioPresentation audio = null, LocalRaceVfxPresentation vfx = null,
            PresentationResponseLevel vehicleMotion = PresentationResponseLevel.Full, TrackDefinition trackDefinition = null)
        {
            if (initialized || content != null) throw new InvalidOperationException("This client presentation already owns a round.");
            if (lockedRoster == null || lockedRoster.Phase == OnlinePhase.Lobby ||
                lockedRoster.Phase == OnlinePhase.Loading || lockedRoster.Round == 0 ||
                lockedRoster.Racers == null || lockedRoster.Racers.Length < 1 || lockedRoster.Racers.Length > LocalPlayerRules.MaximumPlayers ||
                string.IsNullOrWhiteSpace(localPeer))
                throw new ArgumentException("A locked race roster and authenticated local peer are required.");

            roster = Copy(lockedRoster);
            visualStyle = style;
            drivingAudio = audio;
            drivingVfx = vfx;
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
                if (!OnlineLobbyProtocol.TryResolveRoundTrack(roster, trackDefinition, out TrackDefinition definition))
                    throw new InvalidOperationException("The selected online track is unavailable.");
                GameObject rulesObject = new GameObject("Visual Track Rules (Inactive)");
                rulesObject.transform.SetParent(content.transform, false);
                RaceManager visualRules = rulesObject.AddComponent<RaceManager>();
                visualRules.ControlsGlobalGameState = false;
                if (!visualRules.ConfigureRace(definition.LapCount, definition.OrderedCheckpointCount, definition.RaceFormat))
                    throw new InvalidOperationException("The visual track rejected its authored configuration.");
                visualTrack = definition.IsSceneAuthored
                    ? (preload ?? throw new InvalidOperationException("Authored online track was not preloaded."))
                        .Bind(definition.BaseTrackId ?? definition.Id, null, visualStyle, SceneTrackMode.VisualOnly,
                            definition.IsReversed)
                    : new TrackSession(new[] { definition }, roster.TrackId)
                        .BuildSelected(visualRules, content.transform, visualStyle);
                cameraObstacles = visualTrack is SceneAuthoredTrackRuntime authored
                    ? authored.CameraObstacles : CameraObstacleMap.Capture(visualTrack.Root.transform);
                cameraCourse = CameraCourseGuide.Capture(visualTrack, definition.RaceFormat);
                foreach (TrackConveyor conveyor in visualTrack.Root.GetComponentsInChildren<TrackConveyor>(true))
                    conveyor.Bind(null);
                sweepers = visualTrack.Root.GetComponentsInChildren<TrackSweeper>(true);
                foreach (TrackSweeper sweeper in sweepers) sweeper.Bind(null);
                slalomPoles = visualTrack.Root.GetComponentsInChildren<TrackSlalomPole>(true);
                foreach (TrackSlalomPole pole in slalomPoles) pole.Bind(null);
                foamBlocks = visualTrack.Root.GetComponentsInChildren<TrackFoamChicaneBlock>(true);
                foreach (TrackFoamChicaneBlock block in foamBlocks) block.Bind(null);
                teeterBridges = visualTrack.Root.GetComponentsInChildren<TrackTeeterBridge>(true);
                foreach (TrackTeeterBridge bridge in teeterBridges) bridge.Bind(null);
                foreach (TrackJumpRecovery jump in visualTrack.Root.GetComponentsInChildren<TrackJumpRecovery>(true))
                    jump.Bind(null);
                foreach (TrackVerticalLoop loop in visualTrack.Root.GetComponentsInChildren<TrackVerticalLoop>(true))
                    loop.Bind(null);
                foreach (Collider collider in visualTrack.Root.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
                foreach (LobbyRacer racer in roster.Racers) CreateProxy(racer, vehicleMotion);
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
            double now = Time.realtimeSinceStartupAsDouble;
            if (sweepers.Length != 0)
            {
                sweeperFromElapsed = latestSnapshot == null ? snapshot.Elapsed : SweeperElapsed(now);
                sweeperBlendSeconds = latestSnapshot == null ? 0f :
                    Mathf.Clamp((float)(now - sweeperReceivedAt), MinimumBlendSeconds, MaximumBlendSeconds);
                sweeperReceivedAt = now;
            }
            latestSnapshot = snapshot;
            if (snapshot.SlalomPoleBends?.Length == slalomPoles.Length)
                for (int i = 0; i < slalomPoles.Length; i++) slalomPoles[i].PresentBend(snapshot.SlalomPoleBends[i]);
            PresentFoamBlocks(snapshot.FoamBlockPoses);
            if (snapshot.TeeterAngles?.Length == teeterBridges.Length)
                for (int i = 0; i < teeterBridges.Length; i++) teeterBridges[i].PresentTilt(snapshot.TeeterAngles[i] * .1f);
            foreach (DrivingRacerState state in snapshot.Racers)
            {
                if (!proxies.TryGetValue(state.RacerId, out Proxy proxy) || proxy.Car == null) continue;
                Vector3 position = Vector(state.Position);
                Quaternion rotation = Rotation(state.Rotation);
                bool snap = !proxy.HasState || state.RecoveryRevision != proxy.RecoveryRevision ||
                    Vector3.Distance(proxy.TargetPosition, position) >= TeleportDistance;
                Vector3 velocity = Vector(state.Velocity);
                bool racing = snapshot.Phase == DrivingPhase.Racing && state.FinishPosition == 0;
                ObserveDrivingResponse(proxy, position, velocity, racing && !snap, snapshot);
                if (racing) proxy.FamilyVisual?.SampleRemoteWear(snapshot.Elapsed, state.SpeedKph,
                    state.TireScrubDepth > 0, proxy.RoadSurface, proxy.Supported && !snap);
                proxy.FamilyVisual?.SetRemoteMechanicalState(racing ? state.EngineRpm : 0f, proxy.Supported,
                    proxy.RoadPoint, proxy.RoadNormal, proxy.Landing, snap);
                proxy.FamilyVisual?.SetRemoteWheelMotion(
                    racing && !snap ? Vector3.Dot(velocity, rotation * Vector3.forward) : 0f,
                    racing && !snap ? Vector3.Dot(Vector(state.AngularVelocity), rotation * Vector3.up) : 0f);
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
                proxy.Finished = state.FinishPosition > 0;
                proxy.NextCheckpoint = state.NextCheckpoint;
                proxy.Snapped = snap;
                proxy.Velocity = velocity;
                proxy.HasState = true;
                if (proxy.Landing > 0f) drivingVfx?.PresentRemoteDrivingContact(proxy.Contact, Vector3.up, proxy.Landing, true);
                if (proxy.Impact > 0f) drivingVfx?.PresentRemoteDrivingContact(proxy.Contact, -proxy.ImpactDirection, proxy.Impact, false);
            }
            RefreshSpectatorViews(snapshot);
            for (int slot = 0; slot < localViews.Count; slot++)
            {
                LocalView view = localViews[slot];
                uint targetId = view.WatchedTargetId != 0 ? view.WatchedTargetId : view.RacerId;
                if (!proxies.TryGetValue(targetId, out Proxy proxy) || !proxy.HasState) continue;
                view.Chase.SetDynamicFraming(snapshot.Phase == DrivingPhase.Racing);
                if (proxy.Recovered) view.Chase.ReframeAfterRecovery();
                else if (proxy.Snapped) view.Chase.SnapToTarget();
                view.Chase.SetGridCountdown(snapshot.Phase == DrivingPhase.Countdown ? snapshot.Countdown : 0);
                view.Chase.SetRemoteMotion(proxy.Velocity, !proxy.Supported && Mathf.Abs(proxy.Velocity.y) > .75f,
                    proxy.NextCheckpoint);
                if (snapshot.Phase != DrivingPhase.Racing) view.Rumble?.Reset();
                if (targetId != view.RacerId || snapshot.Phase != DrivingPhase.Racing) continue;
                if (proxy.Landing > 0f)
                {
                    view.Chase.PresentRemoteLanding(proxy.Landing);
                    view.Rumble?.Pulse(.1f + .18f * proxy.Landing, .16f, .11f);
                    drivingAudio?.PresentLanding(slot, proxy.Landing);
                }
                if (proxy.Impact > 0f)
                {
                    view.Chase.PresentRemoteCollision(proxy.Contact, proxy.Impact);
                    view.Rumble?.Pulse(.17f + .24f * proxy.Impact, .25f, .12f);
                    drivingAudio?.PresentRemoteImpact(slot, proxy.Impact);
                }
                if (proxy.Recovered) view.Rumble?.Pulse(.18f, .11f, .11f);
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
                if (snapshot.Phase == DrivingPhase.Racing)
                {
                    uint scuffedId = hit.Kind == DrivingCombatEventKind.Hit ? hit.TargetId :
                        hit.Kind == DrivingCombatEventKind.WallGrind ? hit.ShooterId : 0;
                    if (proxies.TryGetValue(scuffedId, out Proxy scuffed))
                        scuffed.FamilyVisual?.AddScuff(Vector(hit.Position), scuffedId == hit.TargetId ? .24f : .045f);
                }
                foreach (LocalView view in localViews)
                {
                    if (view.WatchedTargetId != 0 || snapshot.Phase != DrivingPhase.Racing) continue;
                    if (hit.Kind == DrivingCombatEventKind.Hit && view.RacerId == hit.TargetId)
                    {
                        view.Chase.PresentWeaponImpact(Vector(hit.Position));
                        view.Rumble?.Pulse(.36f, .44f, .13f);
                    }
                    if (hit.Kind == DrivingCombatEventKind.WallGrind && view.RacerId == hit.ShooterId)
                        view.Rumble?.Pulse(.05f, .31f, .09f);
                }
                lastCameraCombatEvent = hit.Id;
            }
        }

        private void ObserveDrivingResponse(Proxy proxy, Vector3 position, Vector3 velocity, bool sample,
            DrivingWorldSnapshot snapshot)
        {
            proxy.Landing = proxy.Impact = 0f;
            int roads = visualTrack.DrivableMask;
            bool supported = cameraObstacles.TryGetRoadContact(position, roads, out proxy.RoadPoint,
                out proxy.RoadSurface, out proxy.RoadNormal);
            float interval = snapshot.Elapsed - proxy.PreviousRaceElapsed;
            if (sample && interval is > .012f and < .24f)
            {
                if (!proxy.Supported && supported && proxy.Velocity.y < -2.4f && velocity.y > proxy.Velocity.y + 1.6f)
                {
                    proxy.Landing = Mathf.InverseLerp(2.2f, 8f, -proxy.Velocity.y);
                    proxy.Contact = proxy.RoadPoint;
                }
                else if (proxy.Supported && supported && snapshot.Elapsed >= proxy.NextImpactAt)
                {
                    Vector3 lost = Vector3.ProjectOnPlane(proxy.Velocity - velocity, Vector3.up);
                    float delta = lost.magnitude;
                    if (delta >= 4f && delta / interval >= 34f && !HasNewWeaponHit(snapshot.CombatEvents, proxy.RacerId))
                    {
                        Vector3 direction = lost / delta;
                        Vector3 nose = position + Vector3.up * .22f;
                        if (cameraObstacles.HasNearbyBarrier(nose, direction, roads) ||
                            HasNearbyCar(snapshot.Racers, proxy.RacerId, position, direction))
                        {
                            proxy.Impact = Mathf.InverseLerp(3.75f, 11f, delta);
                            proxy.ImpactDirection = direction;
                            proxy.Contact = nose + direction * .6f;
                            proxy.NextImpactAt = snapshot.Elapsed + .2f;
                            proxy.FamilyVisual?.AddScuff(proxy.Contact, .18f * proxy.Impact);
                        }
                    }
                }
            }
            proxy.Supported = supported;
            proxy.PreviousRaceElapsed = snapshot.Elapsed;
        }

        private bool HasNewWeaponHit(DrivingCombatEvent[] events, uint racerId)
        {
            if (events == null) return false;
            foreach (DrivingCombatEvent effect in events)
                if (effect.Id > lastCameraCombatEvent && effect.Kind == DrivingCombatEventKind.Hit && effect.TargetId == racerId)
                    return true;
            return false;
        }

        private static bool HasNearbyCar(DrivingRacerState[] racers, uint source, Vector3 position, Vector3 direction)
        {
            foreach (DrivingRacerState other in racers)
            {
                if (other.RacerId == source) continue;
                Vector3 offset = Vector(other.Position) - position;
                if (offset.sqrMagnitude is > .01f and < 2.25f && Vector3.Dot(offset.normalized, direction) > .7f)
                    return true;
            }
            return false;
        }

        internal void BindOwnedControls(OnlineLocalInputSender input, PresentationResponseLevel level)
        {
            foreach (LocalView view in localViews)
            {
                Proxy owned = proxies[view.RacerId];
                view.Chase.BindLookBack(() => owned.HasState && !owned.Finished && input != null && input.IsLookBackHeld(view.RacerId));
                if (input.TryGetPairedUser(view.RacerId, out var user)) view.Rumble = new RacerRumble(user, level);
            }
        }

        internal void SetRumbleSuspended(bool suspended)
        {
            foreach (LocalView view in localViews) view.Rumble?.SetSuspended(suspended);
        }

        private void PresentFoamBlocks(int[] poses)
        {
            int size = DrivingWorldSnapshot.FoamBlockPoseSize;
            if (poses == null || poses.Length != foamBlocks.Length * size) return;
            const float degrees = 360f / 256f;
            for (int i = 0; i < foamBlocks.Length; i++)
            {
                int offset = i * size;
                Vector3 displacement = new Vector3(poses[offset], poses[offset + 1], poses[offset + 2]) * .01f;
                int packed = poses[offset + 3];
                Quaternion rotation = Quaternion.Euler((packed & 255) * degrees,
                    ((packed >> 8) & 255) * degrees, (packed >> 16) * degrees);
                foamBlocks[i].PresentPose(displacement, rotation);
            }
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
            if (sweepers.Length != 0 && latestSnapshot != null)
            {
                float elapsed = SweeperElapsed(now);
                foreach (TrackSweeper sweeper in sweepers) sweeper.PresentAt(elapsed);
            }
        }

        private float SweeperElapsed(double now) => sweeperBlendSeconds > 0f
            ? Mathf.Lerp(sweeperFromElapsed, latestSnapshot.Elapsed, (float)(now - sweeperReceivedAt) / sweeperBlendSeconds)
            : latestSnapshot.Elapsed;

        internal uint WatchedRacer(uint racerId)
        {
            foreach (LocalView view in localViews)
                if (view.RacerId == racerId) return view.WatchedTargetId;
            return 0;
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

        internal bool TryGetRoadAudioSurface(uint racerId, out TrackSurfaceKind surface)
        {
            if (proxies.TryGetValue(racerId, out Proxy proxy) && proxy.HasState && proxy.Supported)
            {
                surface = proxy.RoadSurface;
                return true;
            }
            surface = TrackSurfaceKind.Unclassified;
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

        private void CreateProxy(LobbyRacer racer, PresentationResponseLevel motion)
        {
            GameObject car = PrototypeVehicleFactory.CreatePresentationProxy(new Pose(Vector3.zero, Quaternion.identity),
                (VehicleFamilyId)racer.VehicleFamily);
            car.name = "Online Presentation Racer " + racer.Id;
            car.transform.SetParent(content.transform, true);
            VehicleFamilyVisual visual = car.GetComponent<VehicleFamilyVisual>();
            visual.SetMotionLevel(motion);
            Renderer[] renderers = car.GetComponentsInChildren<Renderer>(true);
            try
            {
                if (visualStyle != null)
                    for (int i = 0; i < renderers.Length; i++)
                        visualStyle.RegisterRenderer(renderers[i], renderers[i] is MeshRenderer,
                            outlineWidth: PrototypeVehicleFactory.InkOutlineWidth);
                proxies.Add(racer.Id, new Proxy { RacerId = racer.Id, Car = car, Renderers = renderers,
                    FamilyVisual = visual });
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
            camera.depth = 10 + displayIndex;
            ChaseCamera chase = cameraObject.AddComponent<ChaseCamera>();
            chase.SetMotionLevel(cameraMotion);
            chase.SetObstacleMap(cameraObstacles);
            chase.SetCourseGuide(cameraCourse);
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
            cameraObstacles?.Dispose();
            visualTrack?.Dispose();
            visualTrack = null;
            cameraObstacles = null;
            cameraCourse = null;
            if (content != null)
            {
                content.SetActive(false);
                Release(content);
            }
            content = null;
            roster = null;
            latestSnapshot = null;
            sweepers = Array.Empty<TrackSweeper>();
            slalomPoles = Array.Empty<TrackSlalomPole>();
            foamBlocks = Array.Empty<TrackFoamChicaneBlock>();
            teeterBridges = Array.Empty<TrackTeeterBridge>();
            visualStyle = null;
            drivingAudio = null;
            drivingVfx = null;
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
