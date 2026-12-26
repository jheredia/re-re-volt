using System;
using System.Collections.Generic;
using AI;
using Core;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using Weapons;
using Vehicle;

namespace ReReVolt.Online.Unity
{
    /// <summary>
    /// Host-only world owner. It must be composed into an isolated gameplay scene/root,
    /// never alongside an active offline circuit. No local players, devices or cameras are created here.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class OnlineRaceHostWorld : MonoBehaviour
    {
        private sealed class Racer
        {
            public uint Id;
            public VehicleController Vehicle;
            public Rigidbody Body;
            public VehicleRecovery Recovery;
            public AIDriverController Bot;
            public RacerState Progress;
            public Renderer[] Renderers;
            public ulong AcknowledgedInput;
            public uint RecoveryRevision;
            public Action RecoveryHandler;
        }
        private readonly List<Racer> racers = new List<Racer>(4);
        private OnlineHostPickup[] pickups = Array.Empty<OnlineHostPickup>();
        private TrackSlalomPole[] slalomPoles = Array.Empty<TrackSlalomPole>();
        private TrackFoamChicaneBlock[] foamBlocks = Array.Empty<TrackFoamChicaneBlock>();
        private TrackTeeterBridge[] teeterBridges = Array.Empty<TrackTeeterBridge>();
        private OnlineLobbyAuthority authority;
        private OnlineInputAuthority input;
        private LobbySnapshot roster;
        private ITrackRuntime track;
        private VisualStyleController visualStyle;
        internal GameObject TrackPresentationRoot => track?.Root;
        internal LayerMask DrivableMask => track == null ? default : track.DrivableMask;
        internal CameraCourseGuide CaptureCameraCourse() => CameraCourseGuide.Capture(track, Race.RaceFormat);
        private GameObject content;
        private ulong tick, snapshotSequence;
        private int countdown = 3;
        private bool initialized;
        public RaceManager Race { get; private set; }
        public OnlineCombatInventoryAuthority CombatInventory { get; private set; }
        public OnlineHostCombat Combat { get; private set; }
        public bool IsInitialized => initialized;
        public int RacerCount => racers.Count;
        public IReadOnlyList<Vector3> PickupPositions => track?.PickupPositions;
        public event Action<uint, InputEdges> ActionRequested;
        public event Action<string> Aborted;

        /// <summary>The host must first validate Start and lock the roster in Countdown.</summary>
        public void Initialize(OnlineLobbyAuthority lobby, VisualStyleController style = null,
            SceneAuthoredTrackPreload preload = null, Func<int, WeaponKind> drawPickup = null,
            PresentationResponseLevel vehicleMotion = PresentationResponseLevel.Full, TrackDefinition trackDefinition = null)
        {
            if (initialized || content != null) throw new InvalidOperationException("This world already owns a round.");
            if (lobby == null || lobby.Phase != OnlinePhase.Countdown || lobby.Round == 0)
                throw new ArgumentException("A host-authorized countdown is required.", nameof(lobby));
            authority = lobby;
            visualStyle = style;
            roster = lobby.Snapshot();
            try
            {
                if (!OnlineLobbyProtocol.TryResolveRoundTrack(roster, trackDefinition, out TrackDefinition definition))
                    throw new InvalidOperationException("The selected track is unavailable.");
                content = new GameObject("Online Host Round " + roster.Round);
                content.transform.SetParent(transform, false);
                Race = content.AddComponent<RaceManager>();
                Race.ControlsGlobalGameState = false;
                if (!Race.ConfigureRace(definition.LapCount, definition.OrderedCheckpointCount, definition.RaceFormat))
                    throw new InvalidOperationException("Online race rules rejected track configuration.");
                track = definition.IsSceneAuthored
                    ? (preload ?? throw new InvalidOperationException("Authored online track was not preloaded."))
                        .Bind(definition.BaseTrackId ?? definition.Id, Race, style, SceneTrackMode.Authoritative,
                            definition.IsReversed)
                    : new TrackSession(new[] { definition }, roster.TrackId)
                        .BuildSelected(Race, content.transform, style);
                slalomPoles = track.Root.GetComponentsInChildren<TrackSlalomPole>(true);
                if (slalomPoles.Length > DrivingWorldSnapshot.MaximumSlalomPoles)
                    throw new InvalidOperationException("The online track exceeds the slalom pole limit.");
                foamBlocks = track.Root.GetComponentsInChildren<TrackFoamChicaneBlock>(true);
                if (foamBlocks.Length > DrivingWorldSnapshot.MaximumFoamBlocks)
                    throw new InvalidOperationException("The online track exceeds the movable foam block limit.");
                teeterBridges = track.Root.GetComponentsInChildren<TrackTeeterBridge>(true);
                if (teeterBridges.Length > DrivingWorldSnapshot.MaximumTeeterBridges)
                    throw new InvalidOperationException("The online track exceeds the teeter bridge limit.");
                if (track.Grid == null || track.Grid.Length < roster.Racers.Length || track.Checkpoints == null ||
                    track.Checkpoints.Length != definition.OrderedCheckpointCount)
                    throw new InvalidOperationException("Online track runtime is incomplete.");
                if (roster.LapOverride > 0 &&
                    !Race.TryReconfigureIdleRace(roster.LapOverride, definition.OrderedCheckpointCount, definition.RaceFormat))
                    throw new InvalidOperationException("Online race rules rejected the host's lap selection.");
                VehicleRecovery.ConfigureTrackFallRecovery(Race, track);
                Race.ConfigureTrackProgress(track.Root);
                var checkpoints = new Transform[track.Checkpoints.Length];
                for (int i = 0; i < checkpoints.Length; i++) checkpoints[i] = track.Checkpoints[i].transform;
                int botIndex = 0;
                for (int i = 0; i < roster.Racers.Length; i++)
                {
                    LobbyRacer identity = roster.Racers[i];
                    CreateRacer(identity, i, checkpoints, vehicleMotion, botIndex);
                    if (identity.Bot) botIndex++;
                }
                if (track.PickupPositions == null)
                    throw new InvalidOperationException("Online track pickup sites are missing.");
                pickups = new OnlineHostPickup[track.PickupPositions.Count];
                CombatInventory = new OnlineCombatInventoryAuthority(authority, pickups.Length, drawPickup);
                Combat = new OnlineHostCombat(CombatInventory, Race, track.DrivableMask);
                foreach (Racer racer in racers)
                    Combat.Register(racer.Id, racer.Vehicle, racer.Body, racer.Progress);
                var pickupArt = new CombatWeaponArt(style);
                for (int i = 0; i < pickups.Length; i++)
                {
                    GameObject site = new GameObject("Online pickup " + (i + 1));
                    site.transform.SetParent(content.transform, false);
                    pickups[i] = site.AddComponent<OnlineHostPickup>();
                    pickups[i].Initialize(this, i, track.PickupPositions[i], pickupArt);
                }
                input = new OnlineInputAuthority(authority);
                Race.RaceStateChanged += OnRaceStateChanged;
                Race.CountdownChanged += OnCountdownChanged;
                Race.RacerFinished += OnRacerFinished;
                initialized = true;
                if (!Race.StartRace()) throw new InvalidOperationException("Online countdown could not start.");
            }
            catch { Shutdown(); throw; }
        }

        private void CreateRacer(LobbyRacer identity, int gridIndex, Transform[] checkpoints,
            PresentationResponseLevel motion, int botIndex)
        {
            Transform grid = track.Grid[gridIndex];
            Pose pose = new Pose(grid.position, grid.rotation);
            GameObject car = PrototypeVehicleFactory.Create(pose, (VehicleFamilyId)identity.VehicleFamily);
            car.name = "Online Racer " + identity.Id;
            car.transform.SetParent(content.transform, true);
            var racer = new Racer { Id = identity.Id, Vehicle = car.GetComponent<VehicleController>(), Body = car.GetComponent<Rigidbody>() };
            racers.Add(racer); // Own the object before any later setup can fail.
            if (!racer.Vehicle.TrySelectHandlingModel((HandlingModelId)roster.HandlingModel))
                throw new InvalidOperationException("The selected race handling model is unavailable.");
            racer.Vehicle.SetInputEnabled(false);
            racer.Recovery = car.AddComponent<VehicleRecovery>();
            racer.Recovery.Initialize(pose, Race);
            racer.Recovery.ConfigureGroundMask(track.DrivableMask);
            racer.RecoveryHandler = () => { racer.RecoveryRevision++; Combat?.Recover(racer.Id); };
            racer.Recovery.Recovered += racer.RecoveryHandler;
            racer.Progress = Race.RegisterRacer("online-" + identity.Id, car,
                identity.Bot ? "AI " + identity.Id : "RACER " + identity.Id, !identity.Bot, identity.Bot ? -1 : gridIndex);
            if (racer.Progress == null) throw new InvalidOperationException("Online racer registration failed.");
            VehicleFamilyVisual visual = car.GetComponent<VehicleFamilyVisual>();
            visual.BindRaceWear(Race, racer.Progress);
            visual.SetMotionLevel(motion);
            if (visualStyle != null)
            {
                racer.Renderers = car.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer renderer in racer.Renderers)
                    visualStyle.RegisterRenderer(renderer, renderer is MeshRenderer,
                        outlineWidth: PrototypeVehicleFactory.InkOutlineWidth);
            }
            if (identity.Bot)
            {
                racer.Bot = car.AddComponent<AIDriverController>();
                float lane = AIDrivingPolicy.CalculateSpawnLaneOffset(pose.position, checkpoints[0].position, checkpoints[0].right);
                ulong seed = roster.Epoch ^ ((ulong)roster.Round << 32);
                racer.Bot.Initialize(Race, racer.Progress, checkpoints, racer.Recovery, track.DrivableMask, lane,
                    AIDriverController.BranchTemperamentForBot(botIndex), seed);
            }
        }

        public InputError SubmitInput(string transportPeer, PeerInputFrame frame)
        {
            if (!initialized) return InputError.IllegalPhase;
            return input.Accept(transportPeer, frame, Time.realtimeSinceStartupAsDouble);
        }

        private void FixedUpdate()
        {
            if (!initialized) return;
            if (authority.Round != roster.Round || authority.Phase == OnlinePhase.Lobby)
            {
                Shutdown();
                Aborted?.Invoke("The host roster changed or a peer left. Return to the retained lobby.");
                return;
            }
            tick++;
            bool canDrive = Race.RaceRunning && Time.timeScale > 0;
            for (int i = 0; i < pickups.Length; i++)
                if (pickups[i] != null)
                    pickups[i].Refresh(canDrive && CombatInventory.IsPickupAvailable(i, Race.ElapsedTime));
            foreach (var racer in racers)
            {
                if (racer.Bot != null)
                {
                    racer.Bot.SetDrivingEnabled(canDrive);
                    if (canDrive) racer.Bot.Tick(Time.fixedDeltaTime);
                    continue;
                }
                bool active = canDrive && !racer.Progress.IsFinished;
                racer.Vehicle.SetInputEnabled(active);
                if (!active) continue;
                var command = input.Consume(racer.Id, Time.realtimeSinceStartupAsDouble);
                racer.AcknowledgedInput = command.Sequence;
                racer.Vehicle.ThrottleInput = command.Throttle / 1000f;
                racer.Vehicle.BrakeInput = command.Brake / 1000f;
                racer.Vehicle.SteerInput = command.Steer / 1000f;
                if ((command.Edges & InputEdges.Recover) != 0) racer.Recovery.TryRecover();
                if ((command.Edges & InputEdges.Fire) != 0) Combat.TryFire(racer.Id);
                InputEdges forwarded = command.Edges & (InputEdges.Fire | InputEdges.Pause);
                if (forwarded != InputEdges.None) ActionRequested?.Invoke(racer.Id, forwarded);
            }
            if (canDrive) Combat.Step(Time.fixedDeltaTime);
        }

        /// <summary>Call after physics at the network snapshot cadence; no send or allocation occurs every physics tick.</summary>
        public DrivingWorldSnapshot CaptureSnapshot()
        {
            if (!initialized || Race.CurrentState == RaceManager.RaceState.Idle)
                throw new InvalidOperationException("No online round is active.");
            float elapsed = Race.ElapsedTime;
            var states = new DrivingRacerState[racers.Count];
            for (int i = 0; i < racers.Count; i++)
            {
                var racer = racers[i];
                Vector3 p = racer.Body.position, v = racer.Vehicle.PresentationVelocity, a = racer.Body.angularVelocity;
                Quaternion q = racer.Body.rotation;
                int tireScrubDepth = 0;
                if (Race.RaceRunning && !racer.Progress.IsFinished && racer.Vehicle.HasTireScrub &&
                    racer.Vehicle.TryGetRearTireContact(out WheelHit tireContact))
                    tireScrubDepth = Mathf.Clamp(Mathf.RoundToInt(Vector3.Dot(p - tireContact.point, q * Vector3.up) * 1000f), 1, 2000);
                states[i] = new DrivingRacerState
                {
                    RacerId = racer.Id, Position = Vector(p), Velocity = Vector(v), AngularVelocity = Vector(a),
                    Rotation = new WorldRotation { X = q.x, Y = q.y, Z = q.z, W = q.w },
                    SpeedKph = BoundedTelemetry(racer.Vehicle.CurrentSpeed, DrivingRacerState.MaximumSpeedKph),
                    EngineRpm = BoundedTelemetry(racer.Vehicle.EngineRpm, DrivingRacerState.MaximumEngineRpm),
                    LapElapsed = racer.Progress.LapElapsedAt(elapsed),
                    TireScrubDepth = tireScrubDepth,
                    CompletedLaps = racer.Progress.CompletedLaps, NextCheckpoint = racer.Progress.NextCheckpointIndex,
                    PositionInRace = racer.Progress.CurrentPosition, FinishPosition = racer.Progress.FinishPosition,
                    FinishTime = racer.Progress.FinishTime, AcknowledgedInput = racer.AcknowledgedInput,
                    Split = DrivingRacerState.PackTimingSplit(racer.Progress.TimingSplitLap, racer.Progress.TimingSplitSeconds),
                    RecoveryRevision = racer.RecoveryRevision,
                    HeldWeapon = CombatInventory.HeldWeapon(racer.Id)
                };
            }
            var pickupStates = new DrivingPickupState[pickups.Length];
            for (int i = 0; i < pickupStates.Length; i++)
                pickupStates[i] = new DrivingPickupState { Index = i,
                    Available = Race.RaceRunning && CombatInventory.IsPickupAvailable(i, elapsed) };
            int[] poleBends = slalomPoles.Length == 0 ? null : new int[slalomPoles.Length];
            for (int i = 0; i < slalomPoles.Length; i++) poleBends[i] = slalomPoles[i].PackedBend;
            int[] teeterAngles = teeterBridges.Length == 0 ? null : new int[teeterBridges.Length];
            for (int i = 0; i < teeterBridges.Length; i++)
                teeterAngles[i] = Mathf.Clamp(Mathf.RoundToInt(teeterBridges[i].Tilt * 10f),
                    -DrivingWorldSnapshot.MaximumTeeterAngleTenths, DrivingWorldSnapshot.MaximumTeeterAngleTenths);
            return new DrivingWorldSnapshot
            {
                Epoch = roster.Epoch, Round = roster.Round, Sequence = ++snapshotSequence, Tick = tick,
                TrackId = roster.TrackId, Elapsed = elapsed, Racers = states,
                Pickups = pickupStates, Weapons = Combat.CaptureWeapons(), CombatEvents = Combat.CaptureEvents(),
                SlalomPoleBends = poleBends,
                FoamBlockPoses = CaptureFoamBlockPoses(),
                TeeterAngles = teeterAngles,
                Phase = Race.CurrentState == RaceManager.RaceState.Countdown ? DrivingPhase.Countdown :
                    Race.CurrentState == RaceManager.RaceState.Finished ? DrivingPhase.Results : DrivingPhase.Racing,
                Countdown = Race.CurrentState == RaceManager.RaceState.Countdown ? countdown : 0
            };
        }

        public bool TryGetVehicle(uint racerId, out VehicleController vehicle)
        {
            foreach (var racer in racers) if (racer.Id == racerId) { vehicle = racer.Vehicle; return true; }
            vehicle = null;
            return false;
        }

        /// <summary>Read-only camera target for a finished local racer; host race progress remains authoritative.</summary>
        public bool TryGetSpectatorTarget(uint finishedRacerId, out VehicleController target)
        {
            return TryGetSpectatorTarget(finishedRacerId, 0, out _, out target);
        }

        /// <summary>Retains a requested unfinished target, or falls back to the current leader.</summary>
        public bool TryGetSpectatorTarget(uint finishedRacerId, uint preferredRacerId,
            out uint targetId, out VehicleController target)
        {
            targetId = 0;
            target = null;
            Racer owner = null;
            foreach (Racer racer in racers)
                if (racer.Id == finishedRacerId) { owner = racer; break; }
            if (owner?.Progress == null || !owner.Progress.IsFinished) return false;
            int leadingPosition = int.MaxValue;
            foreach (Racer racer in racers)
            {
                if (racer.Progress == null || racer.Progress.IsFinished || racer.Vehicle == null) continue;
                if (racer.Id == preferredRacerId)
                {
                    targetId = racer.Id;
                    target = racer.Vehicle;
                    return true;
                }
                if (racer.Progress.CurrentPosition >= leadingPosition) continue;
                leadingPosition = racer.Progress.CurrentPosition;
                targetId = racer.Id;
                target = racer.Vehicle;
            }
            return target != null;
        }

        /// <summary>Returns the next unfinished racer by standing, wrapping after the last.</summary>
        public bool TryGetNextSpectatorTarget(uint finishedRacerId, uint currentTargetId,
            out uint targetId, out VehicleController target)
        {
            targetId = 0;
            target = null;
            if (!TryGetSpectatorTarget(finishedRacerId, 0, out uint leaderId, out VehicleController leader))
                return false;
            int currentPosition = -1;
            foreach (Racer racer in racers)
                if (racer.Id == currentTargetId && racer.Progress != null && !racer.Progress.IsFinished)
                    currentPosition = racer.Progress.CurrentPosition;
            int nextPosition = int.MaxValue;
            foreach (Racer racer in racers)
            {
                if (racer.Progress == null || racer.Progress.IsFinished || racer.Vehicle == null ||
                    racer.Progress.CurrentPosition <= currentPosition ||
                    racer.Progress.CurrentPosition >= nextPosition) continue;
                nextPosition = racer.Progress.CurrentPosition;
                targetId = racer.Id;
                target = racer.Vehicle;
            }
            if (target != null) return true;
            targetId = leaderId;
            target = leader;
            return true;
        }

        private int[] CaptureFoamBlockPoses()
        {
            if (foamBlocks.Length == 0) return null;
            var poses = new int[foamBlocks.Length * DrivingWorldSnapshot.FoamBlockPoseSize];
            for (int i = 0; i < foamBlocks.Length; i++)
            {
                int offset = i * DrivingWorldSnapshot.FoamBlockPoseSize;
                Vector3 displacement = foamBlocks[i].Displacement;
                Vector3 angles = foamBlocks[i].Rotation.eulerAngles;
                poses[offset] = PackOffset(displacement.x);
                poses[offset + 1] = PackOffset(displacement.y);
                poses[offset + 2] = PackOffset(displacement.z);
                poses[offset + 3] = PackAngle(angles.x) | (PackAngle(angles.y) << 8) | (PackAngle(angles.z) << 16);
            }
            return poses;

            static int PackOffset(float meters) => Mathf.RoundToInt(Mathf.Clamp(meters * 100f,
                -DrivingWorldSnapshot.MaximumFoamBlockOffsetCm, DrivingWorldSnapshot.MaximumFoamBlockOffsetCm));
            static int PackAngle(float degrees) => Mathf.RoundToInt(degrees * (256f / 360f)) & 255;
        }

        private static float BoundedTelemetry(float value, float maximum) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Clamp(value, 0f, maximum);

        internal void TryCollectPickup(int pickupIndex, Collider collider)
        {
            if (!initialized || !Race.RaceRunning || Time.timeScale <= 0 || collider == null ||
                pickupIndex < 0 || pickupIndex >= pickups.Length) return;
            Rigidbody body = collider.attachedRigidbody;
            if (body == null) return;
            foreach (Racer racer in racers)
            {
                if (racer.Body != body || racer.Progress.IsFinished) continue;
                if (CombatInventory.TryCollect(racer.Id, pickupIndex, Race.ElapsedTime, out _))
                    pickups[pickupIndex].Refresh(false);
                return;
            }
        }

        private void OnCountdownChanged(int value) => countdown = Mathf.Clamp(value, 0, 3);
        private void OnRaceStateChanged(RaceManager.RaceState state)
        {
            if (state == RaceManager.RaceState.Racing) authority.BeginRace();
            else if (state == RaceManager.RaceState.Finished)
            {
                Combat?.Clear();
                CombatInventory?.Clear();
                authority.CompleteRace();
            }
            else if (state == RaceManager.RaceState.Idle) authority.AbortRound();
        }
        private void OnRacerFinished(RacerState state)
        {
            foreach (Racer racer in racers)
                if (racer.Progress == state) { Combat?.Finish(racer.Id); return; }
        }
        private static WorldVector Vector(Vector3 value) => new WorldVector(value.x, value.y, value.z);

        public void Shutdown()
        {
            initialized = false;
            if (Race != null)
            {
                Race.RaceStateChanged -= OnRaceStateChanged;
                Race.CountdownChanged -= OnCountdownChanged;
                Race.RacerFinished -= OnRacerFinished;
                Race.ResetRace(); // This RaceManager explicitly does not control the offline global state.
            }
            foreach (var racer in racers)
            {
                if (racer.Recovery != null) racer.Recovery.Recovered -= racer.RecoveryHandler;
                if (racer.Vehicle != null) racer.Vehicle.SetInputEnabled(false);
                if (visualStyle != null && racer.Renderers != null)
                    foreach (Renderer renderer in racer.Renderers) visualStyle.UnregisterRenderer(renderer);
            }
            racers.Clear();
            visualStyle = null;
            for (int i = 0; i < pickups.Length; i++) pickups[i] = null;
            CombatInventory?.Clear();
            CombatInventory = null;
            Combat?.Clear();
            Combat = null;
            authority?.AbortRound();
            GameObject trackRoot = track?.Root;
            if (trackRoot != null) trackRoot.SetActive(false);
            track?.Dispose();
            bool rootStillOwned = track != null && track.Root != null;
            track = null;
            slalomPoles = Array.Empty<TrackSlalomPole>();
            foamBlocks = Array.Empty<TrackFoamChicaneBlock>();
            teeterBridges = Array.Empty<TrackTeeterBridge>();
            if (rootStillOwned && trackRoot != null) Release(trackRoot);
            if (content != null) { content.SetActive(false); Release(content); }
            content = null; Race = null; input = null;
            tick = snapshotSequence = 0; countdown = 3;
        }
        private static void Release(GameObject value)
        {
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
