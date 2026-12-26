using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AI;
using Core;
using NUnit.Framework;
using Presentation;
using ReReVolt.Online.Contracts;
using ReReVolt.Online.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Vehicle;
using Weapons;

namespace ReReVolt.Tests.Online
{
    public sealed class OnlineRaceHostWorldTests
    {
        private GameObject holder;
        private OnlineRaceHostWorld world;
        private GameManager global;
        private bool ownsGlobal;
        private GameManager.GameState priorState;
        private RaceManager priorRace;
        private float priorScale;

        [SetUp] public void SetUp()
        {
            priorScale = Time.timeScale;
            global = GameManager.Instance;
            ownsGlobal = global == null;
            if (ownsGlobal) global = new GameObject("Online world test global").AddComponent<GameManager>();
            priorState = global.CurrentState; priorRace = global.RaceManager;
            global.ReturnToMainMenu();
            holder = new GameObject("Online World Test");
            var offline = new GameObject("Offline rules"); offline.transform.SetParent(holder.transform);
            global.RaceManager = offline.AddComponent<RaceManager>();
            Assert.That(global.RaceManager.ControlsGlobalGameState, Is.True);
            world = holder.AddComponent<OnlineRaceHostWorld>();
        }
        [UnityTearDown] public IEnumerator TearDown()
        {
            if (world != null) world.Shutdown();
            if (holder != null) Object.Destroy(holder);
            if (global != null)
            {
                if (ownsGlobal) Object.Destroy(global.gameObject);
                else { global.RaceManager = priorRace; global.SetState(priorState); }
            }
            Time.timeScale = priorScale;
            yield return null;
        }
        private static OnlineLobbyAuthority Lobby(string track, int bots, bool friend = false,
            HandlingModelId handlingModel = HandlingModelId.C, string contentRevision = "code-v1")
        {
            var authority = new OnlineLobbyAuthority("host", 12, new[] { track }, track, _ => contentRevision);
            if (friend) Assert.That(authority.AdmitPeer("friend"), Is.EqualTo(OnlineError.None));
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.SetHandlingModel,
                HandlingModel = (int)handlingModel });
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.SetBots, BotCount = bots });
            foreach (var racer in authority.Snapshot().Racers)
                if (!racer.Bot) Apply(authority, racer.Peer,
                    new LobbyCommand { Action = LobbyAction.SetReady, RacerId = racer.Id, Ready = true });
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.Start });
            return authority;
        }

        [UnityTest] public IEnumerator HostAppliesOneSelectedModelToHumanAndBots()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 2, handlingModel: HandlingModelId.D);
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            Assert.That(authority.Snapshot().HandlingModel, Is.EqualTo((int)HandlingModelId.D));
            Assert.That(world.RacerCount, Is.EqualTo(3));
            foreach (LobbyRacer racer in authority.Snapshot().Racers)
            {
                Assert.That(world.TryGetVehicle(racer.Id, out VehicleController vehicle), Is.True);
                Assert.That(vehicle.SelectedHandlingModel, Is.EqualTo(HandlingModelId.D));
                Assert.That(vehicle.ActiveHandlingModel, Is.EqualTo(HandlingModelId.D));
            }
            yield return null;
        }
        [UnityTest] public IEnumerator HostDrivesAuthoredJumpAndReplicatesTheLandingToGuest()
        {
            const string trackId = "upper-workshop-sprint";
            Assert.That(TrackCatalog.TryGet(trackId, out TrackDefinition definition), Is.True);
            var authority = Lobby(trackId, 2, friend: true, contentRevision: definition.ContentRevision);
            uint botId = authority.Snapshot().Racers.Last(racer => racer.Bot).Id;

            var hostLoad = SceneAuthoredTrackPreload.LoadAsync(definition.ScenePath, trackId,
                definition.ContentRevision, expectedRaceFormat: definition.RaceFormat);
            while (!hostLoad.IsCompleted) yield return null;
            using var hostTrack = hostLoad.GetAwaiter().GetResult();
            world.Initialize(authority, preload: hostTrack, trackDefinition: definition);
            var guestLoad = SceneAuthoredTrackPreload.LoadAsync(definition.ScenePath, trackId,
                definition.ContentRevision, expectedRaceFormat: definition.RaceFormat);
            while (!guestLoad.IsCompleted) yield return null;
            using var guestTrack = guestLoad.GetAwaiter().GetResult();
            var guestRoot = new GameObject("Guest visual world");
            guestRoot.transform.SetParent(holder.transform, false);
            var guest = guestRoot.AddComponent<OnlineRaceClientPresentation>();
            guest.Initialize(authority.Snapshot(), "friend", preload: guestTrack, trackDefinition: definition);
            Assert.That(guestRoot.GetComponentsInChildren<AIDriverController>(true), Is.Empty);
            Assert.That(guest.TryGetProxy(botId, out Transform proxy), Is.True);
            Assert.That(world.TryGetVehicle(botId, out var car), Is.True);
            var bot = car.GetComponent<AIDriverController>();

            // Keep the other racers clear while the host-controlled bot takes its natural run-up.
            float startDeadline = Time.realtimeSinceStartup + 6f;
            while (!world.Race.RaceRunning && Time.realtimeSinceStartup < startDeadline) yield return null;
            Assert.That(world.Race.RaceRunning, Is.True);
            foreach (LobbyRacer racer in authority.Snapshot().Racers)
            {
                if (racer.Id == botId) continue;
                Assert.That(world.TryGetVehicle(racer.Id, out var other), Is.True);
                for (int checkpoint = 0; checkpoint < definition.OrderedCheckpointCount; checkpoint++)
                    Assert.That(world.Race.ReportCheckpoint(other.gameObject, checkpoint), Is.True);
                other.Teleport(new Pose(new Vector3(-70f, 3f, 45f + 10f * racer.Id), Quaternion.identity));
                other.GetComponent<Rigidbody>().isKinematic = true;
                other.GetComponent<VehicleRecovery>().enabled = false;
            }
            var receiver = new OnlineDrivingSnapshotReceiver(authority.Snapshot(), 1, definition.OrderedCheckpointCount);
            bool crossedAboveMain = false;
            bool guestSawJump = false;
            bool choseJump = false;
            var trace = new List<string>();
            int ticks = 0;
            float deadline = Time.realtimeSinceStartup + 32f;
            while ((!bot.Racer.IsFinished || proxy.position.x < 135f) && Time.realtimeSinceStartup < deadline)
            {
                DrivingWorldSnapshot snapshot = world.CaptureSnapshot();
                if (receiver.Accept(snapshot) == SnapshotError.None) guest.ApplyAcceptedSnapshot(snapshot);
                Vector3 position = car.transform.position;
                if (ticks++ % 18 == 0)
                    trace.Add($"{world.Race.ElapsedTime:0.0}s at {position}, {car.CurrentSpeed:0.0} kph, " +
                        $"next gate {bot.Racer.NextCheckpointIndex}, recoveries {bot.RecoveryCount}");
                choseJump |= bot.TryGetForkChoice(2, out int liveExit) && liveExit == 3;
                crossedAboveMain |= Mathf.Abs(position.z - 1f) < 2f && position.y > 7f;
                guestSawJump |= Mathf.Abs(proxy.position.z - 1f) < 2f && proxy.position.y > 7f;
                yield return new WaitForFixedUpdate();
            }
            Assert.That(bot.TryGetForkChoice(2, out int exit), Is.True);
            Assert.That(exit, Is.EqualTo(3), $"Bot {botId} chose jump={choseJump}, " +
                $"crossed={crossedAboveMain}.\n" + string.Join("\n", trace));
            Assert.That(bot.Racer.IsFinished && crossedAboveMain && guestSawJump, Is.True,
                $"Bot finished={bot.Racer.IsFinished}, crossed={crossedAboveMain}, guest saw jump={guestSawJump}.\n" +
                string.Join("\n", trace));
            Assert.That(bot.ForkDecisionCount, Is.EqualTo(1));
            Assert.That(bot.Racer.TimingSplitLap, Is.EqualTo(1));
            Assert.That(proxy.position.x, Is.GreaterThan(135f));
            guest.Shutdown();
        }

        [UnityTest] public IEnumerator WorkshopConveyorMovesTheHostCarAndGuestUsesItsSnapshots()
        {
            const string trackId = "upper-workshop-sprint";
            Assert.That(TrackCatalog.TryGet(trackId, out TrackDefinition definition), Is.True);
            var authority = Lobby(trackId, 0, friend: true, contentRevision: definition.ContentRevision);
            uint id = authority.Snapshot().Racers.Single(racer => racer.Peer == "host").Id;
            var hostLoad = SceneAuthoredTrackPreload.LoadAsync(definition.ScenePath, trackId,
                definition.ContentRevision, expectedRaceFormat: definition.RaceFormat);
            while (!hostLoad.IsCompleted) yield return null;
            using var hostTrack = hostLoad.GetAwaiter().GetResult();
            world.Initialize(authority, preload: hostTrack, trackDefinition: definition);
            var guestLoad = SceneAuthoredTrackPreload.LoadAsync(definition.ScenePath, trackId,
                definition.ContentRevision, expectedRaceFormat: definition.RaceFormat);
            while (!guestLoad.IsCompleted) yield return null;
            using var guestTrack = guestLoad.GetAwaiter().GetResult();
            var guestRoot = new GameObject("Guest conveyor presentation");
            guestRoot.transform.SetParent(holder.transform, false);
            var guest = guestRoot.AddComponent<OnlineRaceClientPresentation>();
            guest.Initialize(authority.Snapshot(), "friend", preload: guestTrack, trackDefinition: definition);
            try
            {
                TrackConveyor[] belts = Object.FindObjectsByType<TrackConveyor>(FindObjectsSortMode.None);
                Assert.That(belts, Has.Length.EqualTo(2));
                TrackConveyor hostBelt = belts.Single(belt => belt.GetComponent<BoxCollider>().enabled);
                TrackConveyor guestBelt = belts.Single(belt => !belt.GetComponent<BoxCollider>().enabled);
                Transform guestArrows = guestBelt.transform.Find("Moving direction chevrons");
                Assert.That(guestArrows.GetComponentsInChildren<MeshRenderer>(), Has.Length.EqualTo(8));
                Assert.That(Vector3.Dot(hostBelt.Direction, Vector3.right), Is.GreaterThan(.999f));
                Vector3 initialArrows = guestArrows.localPosition;
                Assert.That(world.TryGetVehicle(id, out VehicleController car), Is.True);
                Assert.That(guest.TryGetProxy(id, out Transform proxy), Is.True);
                float deadline = Time.realtimeSinceStartup + 6f;
                while (!world.Race.RaceRunning && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(world.Race.RaceRunning, Is.True);
                car.GetComponent<VehicleRecovery>().enabled = false;
                var start = new Pose(hostBelt.transform.position + Vector3.up * .45f,
                    hostBelt.transform.rotation);
                BoxCollider zone = hostBelt.GetComponent<BoxCollider>();
                zone.enabled = false;
                car.Teleport(start);
                for (int tick = 0; tick < 25; tick++) yield return new WaitForFixedUpdate();
                float unpowered = car.transform.position.x;
                zone.enabled = true;
                car.Teleport(start);
                var receiver = new OnlineDrivingSnapshotReceiver(authority.Snapshot(), 1, definition.OrderedCheckpointCount);
                float furthestGuest = float.NegativeInfinity;
                for (int tick = 0; tick < 36; tick++)
                {
                    DrivingWorldSnapshot snapshot = world.CaptureSnapshot();
                    if (receiver.Accept(snapshot) == SnapshotError.None) guest.ApplyAcceptedSnapshot(snapshot);
                    furthestGuest = Mathf.Max(furthestGuest, proxy.position.x);
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(car.transform.position.x, Is.GreaterThan(unpowered + .25f),
                    $"Host car at {car.transform.position}, velocity {car.GetComponent<Rigidbody>().linearVelocity}, " +
                    $"grounded wheels {car.GetComponentsInChildren<WheelCollider>().Count(wheel => wheel.isGrounded)}.");
                Assert.That(furthestGuest, Is.GreaterThan(unpowered + .2f));
                Assert.That(guestArrows.localPosition, Is.Not.EqualTo(initialArrows));
                Assert.That(guestBelt.GetComponent<BoxCollider>().enabled, Is.False);
            }
            finally { guest.Shutdown(); }
        }

        private static void Apply(OnlineLobbyAuthority authority, string actor, LobbyCommand command)
        {
            command.Epoch = authority.Epoch; command.Revision = authority.Revision;
            Assert.That(authority.Apply(actor, command, true), Is.EqualTo(OnlineError.None));
        }

        [UnityTest] public IEnumerator FinishedHostViewportFollowsOnlyUnfinishedRacers()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 1, friend: true);
            LobbyRacer[] roster = authority.Snapshot().Racers;
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            var views = holder.AddComponent<OnlineHostLocalPresentation>();
            views.Initialize(authority.Snapshot(), "host", world);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (!world.Race.RaceRunning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.RaceRunning, Is.True);
            Assert.That(world.TryGetSpectatorTarget(roster[0].Id, out _), Is.False);
            Assert.That(views.TryCycleTarget(roster[0].Id), Is.False);
            Finish(roster[0].Id);
            Assert.That(world.TryGetSpectatorTarget(roster[0].Id, out VehicleController leader), Is.True);
            ChaseCamera chase = holder.GetComponentInChildren<ChaseCamera>(true);
            Assert.That(chase.FollowTarget, Is.EqualTo(leader.transform));
            uint otherId = leader == GetVehicle(roster[1].Id) ? roster[2].Id : roster[1].Id;
            Assert.That(views.TryCycleTarget(roster[0].Id), Is.True);
            Assert.That(chase.FollowTarget, Is.EqualTo(GetVehicle(otherId).transform));
            Finish(otherId);
            Assert.That(chase.FollowTarget, Is.EqualTo(leader.transform),
                "A finished watched racer returns the camera to the remaining leader.");
            Assert.That(views.LocalCameraCount, Is.EqualTo(1));

            VehicleController GetVehicle(uint id)
            {
                Assert.That(world.TryGetVehicle(id, out VehicleController vehicle), Is.True);
                return vehicle;
            }

            void Finish(uint id)
            {
                string racerId = "online-" + id;
                for (int i = 0; i < world.Race.TotalLaps * world.Race.CheckpointCount; i++)
                {
                    RacerState state = null;
                    foreach (RacerState racer in world.Race.Racers)
                        if (racer.RacerId == racerId) { state = racer; break; }
                    Assert.That(state, Is.Not.Null);
                    Assert.That(world.Race.ReportCheckpoint(racerId, state.NextCheckpointIndex), Is.True);
                }
            }
        }

        [UnityTest] public IEnumerator HostBuildsGeneratedTracksWithThreeBotsAndNoLocalDevicesOrCameras()
        {
            RaceManager offline = global.RaceManager;
            foreach (var definition in TrackCatalog.Entries)
            {
                var authority = Lobby(definition.Id, 3, contentRevision: definition.ContentRevision);
                world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil,
                    trackDefinition: definition);
                Assert.That(world.RacerCount, Is.EqualTo(4));
                Assert.That(world.CombatInventory, Is.Not.Null);
                Assert.That(holder.GetComponentsInChildren<OnlineHostPickup>().Length, Is.EqualTo(4));
                Assert.That(world.CombatInventory.TryCollect(authority.Snapshot().Racers[0].Id,
                    0, 0, out _), Is.False, "The host cannot grant a pickup during countdown.");
                Assert.That(world.Race.ControlsGlobalGameState, Is.False);
                Assert.That(global.RaceManager, Is.SameAs(offline));
                Assert.That(global.CurrentState, Is.EqualTo(GameManager.GameState.MainMenu));
                Assert.That(holder.GetComponentsInChildren<InputHandler>().Length, Is.Zero);
                Assert.That(holder.GetComponentsInChildren<Camera>().Length, Is.Zero);
                Assert.That(holder.GetComponentsInChildren<AI.AIDriverController>().Length, Is.EqualTo(3));
                var snapshot = world.CaptureSnapshot();
                var receiver = new OnlineDrivingSnapshotReceiver(authority.Snapshot(), definition.LapCount, definition.OrderedCheckpointCount);
                Assert.That(receiver.Accept(snapshot), Is.EqualTo(SnapshotError.None));
                Assert.That(snapshot.Phase, Is.EqualTo(DrivingPhase.Countdown));
                world.Shutdown();
                Assert.That(world.CombatInventory, Is.Null);
                Assert.That(authority.Phase, Is.EqualTo(OnlinePhase.Lobby));
                Assert.That(global.CurrentState, Is.EqualTo(GameManager.GameState.MainMenu));
                yield return null; // Deferred object/material cleanup before building the next track.
            }
        }

        [UnityTest] public IEnumerator AuthoredHostPickupTriggerGrantsOnlyOneHeldWeaponDuringRacing()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0);
            uint human = authority.Snapshot().Racers[0].Id;
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            float deadline = Time.realtimeSinceStartup + 6;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            yield return new WaitForFixedUpdate(); // Enable racing-only pickup triggers.
            Assert.That(world.TryGetVehicle(human, out VehicleController vehicle), Is.True);

            vehicle.Teleport(new Pose(PrototypeCircuitBuilder.GetPickupPosition(0), Quaternion.identity));
            deadline = Time.realtimeSinceStartup + 2;
            while (world.CombatInventory.HeldWeapon(human) == Weapons.WeaponKind.None &&
                   Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();
            Assert.That(world.CombatInventory.HeldWeapon(human), Is.EqualTo(Weapons.WeaponKind.Bolt));
            Assert.That(world.CombatInventory.IsPickupAvailable(0, world.Race.ElapsedTime), Is.False);
            Assert.That(world.CaptureSnapshot().Racers[0].HeldWeapon, Is.EqualTo(Weapons.WeaponKind.Bolt));
            Assert.That(world.CaptureSnapshot().Pickups[0].Available, Is.False);

            vehicle.Teleport(new Pose(PrototypeCircuitBuilder.GetPickupPosition(1), Quaternion.identity));
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(world.CombatInventory.HeldWeapon(human), Is.EqualTo(Weapons.WeaponKind.Bolt));
            Assert.That(world.CombatInventory.IsPickupAvailable(1, world.Race.ElapsedTime), Is.True);
        }

        [UnityTest] public IEnumerator InputsAreHostOwnedAndPeerLossAbortsWithoutChangingOfflineState()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 2, friend: true);
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            uint human = authority.Snapshot().Racers[0].Id;
            int fireRequests = 0;
            world.ActionRequested += (racerId, edges) =>
            {
                if (racerId == human && (edges & InputEdges.Fire) != 0) fireRequests++;
            };
            var frame = new PeerInputFrame { Epoch = 12, Round = authority.Round, Sequence = 1,
                Racers = new[] { new RacerInputCommand { RacerId = human, Sequence = 1, Throttle = 1000,
                    Edges = InputEdges.Fire } } };
            Assert.That(world.SubmitInput("host", frame), Is.EqualTo(InputError.IllegalPhase));
            float deadline = Time.realtimeSinceStartup + 6;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(authority.Phase, Is.EqualTo(OnlinePhase.Racing));
            Assert.That(world.SubmitInput("friend", frame), Is.EqualTo(InputError.NotOwner));
            Assert.That(world.SubmitInput("host", frame), Is.EqualTo(InputError.None));
            yield return new WaitForFixedUpdate(); yield return null;
            Assert.That(world.CaptureSnapshot().Racers[0].AcknowledgedInput, Is.EqualTo(1));
            Assert.That(fireRequests, Is.EqualTo(1), "An owned Fire edge reaches only host action routing.");
            yield return new WaitForFixedUpdate();
            Assert.That(fireRequests, Is.EqualTo(1), "The host must consume a Fire edge once.");
            Assert.That(world.TryGetVehicle(human, out var car), Is.True);
            Assert.That(car.ThrottleInput, Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(.3f);
            yield return new WaitForFixedUpdate();
            Assert.That(car.ThrottleInput, Is.Zero);
            Assert.That(global.CurrentState, Is.EqualTo(GameManager.GameState.MainMenu));
            Assert.That(authority.RemovePeer("friend"), Is.True);
            yield return new WaitForFixedUpdate(); yield return null;
            Assert.That(world.IsInitialized, Is.False);
            Assert.That(world.RacerCount, Is.Zero);
            Assert.That(global.CurrentState, Is.EqualTo(GameManager.GameState.MainMenu));
        }

        [UnityTest] public IEnumerator OwnedFireConsumesHostInventoryButForeignFireCannot()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0, friend: true);
            uint human = authority.Snapshot().Racers[0].Id;
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            float deadline = Time.realtimeSinceStartup + 6;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            Assert.That(world.CombatInventory.TryCollect(human, 0, world.Race.ElapsedTime, out var item), Is.True);
            Assert.That(item, Is.EqualTo(Weapons.WeaponKind.Bolt));
            var frame = new PeerInputFrame { Epoch = authority.Epoch, Round = authority.Round, Sequence = 1,
                Racers = new[] { new RacerInputCommand { RacerId = human, Sequence = 1, Edges = InputEdges.Fire } } };
            Assert.That(world.SubmitInput("friend", frame), Is.EqualTo(InputError.NotOwner));
            Assert.That(world.CombatInventory.HeldWeapon(human), Is.EqualTo(Weapons.WeaponKind.Bolt));
            Assert.That(world.SubmitInput("host", frame), Is.EqualTo(InputError.None));
            yield return new WaitForFixedUpdate();
            Assert.That(world.CombatInventory.HeldWeapon(human), Is.EqualTo(Weapons.WeaponKind.None));
            Assert.That(world.Combat.SimulationTime, Is.GreaterThan(0));
            Assert.That(world.Combat.TryFire(human), Is.False, "A consumed slot cannot be fired again.");
            Assert.That(world.CombatInventory.TryCollect(human, 1, world.Race.ElapsedTime, out item), Is.True);
            Assert.That(item, Is.EqualTo(Weapons.WeaponKind.Oil));
            yield return new WaitForSeconds(.4f);
            Assert.That(world.TryGetVehicle(human, out VehicleController car), Is.True);
            car.Teleport(new Pose(new Vector3(0, 100, 0), Quaternion.identity));
            Assert.That(world.Combat.TryFire(human), Is.False,
                "An oil fire request needs a validated drivable drop point.");
            Assert.That(world.CombatInventory.HeldWeapon(human), Is.EqualTo(Weapons.WeaponKind.Oil));
            world.Shutdown();
            Assert.That(world.Combat, Is.Null);
        }

        [UnityTest] public IEnumerator HostBatteryReplicatesTheAttachmentAndClearsItOnRecovery()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0);
            LobbySnapshot lobby = authority.Snapshot();
            uint driverId = lobby.Racers[0].Id;
            world.Initialize(authority, drawPickup: _ => WeaponKind.BatteryPack);
            yield return WaitForGreen();
            Assert.That(world.TryGetVehicle(driverId, out VehicleController driver), Is.True);
            Assert.That(world.CombatInventory.TryCollect(driverId, 0, world.Race.ElapsedTime, out _), Is.True);
            Assert.That(world.Combat.TryFire(driverId), Is.True);

            Assert.That(driver.CombatBoostActive, Is.True);
            var receiver = new OnlineDrivingSnapshotReceiver(lobby, world.Race.TotalLaps, world.Race.CheckpointCount);
            var snapshot = world.CaptureSnapshot();
            Assert.That(receiver.Accept(snapshot), Is.EqualTo(SnapshotError.None));
            Assert.That(snapshot.Weapons[0].Kind, Is.EqualTo(WeaponKind.BatteryPack));
            world.Combat.Recover(driverId);
            Assert.That(driver.CombatBoostActive, Is.False);
            Assert.That(world.Combat.CaptureWeapons(), Is.Empty);
        }

        [UnityTest] public IEnumerator HostNoodleRecordsOneShoveAndKeepsTheLoopLive()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0, friend: true);
            LobbySnapshot lobby = authority.Snapshot();
            uint sourceId = lobby.Racers[0].Id, targetId = lobby.Racers[1].Id;
            world.Initialize(authority, drawPickup: _ => WeaponKind.PoolNoodle);
            yield return WaitForGreen();
            Assert.That(world.TryGetVehicle(sourceId, out VehicleController driver), Is.True);
            Assert.That(world.TryGetVehicle(targetId, out VehicleController rival), Is.True);
            driver.Teleport(new Pose(new Vector3(100, 10, 0), Quaternion.identity));
            rival.Teleport(new Pose(new Vector3(101.12f, 10, 0), Quaternion.identity));
            Physics.SyncTransforms();
            Assert.That(world.CombatInventory.TryCollect(sourceId, 0, world.Race.ElapsedTime, out _), Is.True);
            Assert.That(world.Combat.TryFire(sourceId), Is.True);
            world.Combat.Step(.02f);
            world.Combat.Step(.02f);

            var receiver = new OnlineDrivingSnapshotReceiver(lobby, world.Race.TotalLaps, world.Race.CheckpointCount);
            var snapshot = world.CaptureSnapshot();
            Assert.That(receiver.Accept(snapshot), Is.EqualTo(SnapshotError.None));
            Assert.That(snapshot.Weapons[0].Kind, Is.EqualTo(WeaponKind.PoolNoodle));
            Assert.That(snapshot.CombatEvents.Length, Is.EqualTo(1));
            Assert.That(snapshot.CombatEvents[0].TargetId, Is.EqualTo(targetId));
            Assert.That(rival.GetComponent<Rigidbody>().linearVelocity.x, Is.GreaterThan(4f));
        }

        private IEnumerator WaitForGreen()
        {
            float deadline = Time.realtimeSinceStartup + 8f;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
        }

        [UnityTest] public IEnumerator HostSpinnerReplicatesCarAndSceneryRicochets()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0, friend: true);
            LobbySnapshot lobby = authority.Snapshot();
            uint shooterId = lobby.Racers[0].Id, targetId = lobby.Racers[1].Id;
            world.Initialize(authority, drawPickup: _ => WeaponKind.Spinner);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            Assert.That(world.TryGetVehicle(shooterId, out VehicleController shooter), Is.True);
            Assert.That(world.TryGetVehicle(targetId, out VehicleController target), Is.True);

            shooter.Teleport(new Pose(new Vector3(100f, 10f, 0f), Quaternion.identity));
            target.Teleport(new Pose(new Vector3(100f, 10f, 6f), Quaternion.identity));
            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.transform.SetParent(holder.transform, false);
            barrier.transform.position = new Vector3(100f, 10f, -3f);
            barrier.transform.localScale = new Vector3(8f, 4f, .2f);
            Physics.SyncTransforms();

            var receiver = new OnlineDrivingSnapshotReceiver(lobby, world.Race.TotalLaps, world.Race.CheckpointCount);
            Assert.That(world.CombatInventory.TryCollect(shooterId, 0, world.Race.ElapsedTime, out _), Is.True);
            Assert.That(receiver.Accept(world.CaptureSnapshot()), Is.EqualTo(SnapshotError.None));
            Assert.That(world.Combat.TryFire(shooterId), Is.True);
            for (int tick = 0; tick < 40 && world.Combat.CaptureEvents().Length < 2; tick++)
                world.Combat.Step(.02f);

            DrivingWorldSnapshot snapshot = world.CaptureSnapshot();
            Assert.That(receiver.Accept(snapshot), Is.EqualTo(SnapshotError.None));
            Assert.That(snapshot.Weapons.Length, Is.EqualTo(1));
            Assert.That(snapshot.Weapons[0].Kind, Is.EqualTo(WeaponKind.Spinner));
            Assert.That(snapshot.Weapons[0].Direction.Z, Is.GreaterThan(.5f));
            Assert.That(snapshot.CombatEvents.Length, Is.EqualTo(2));
            Assert.That(snapshot.CombatEvents[0].Kind, Is.EqualTo(DrivingCombatEventKind.Hit));
            Assert.That(snapshot.CombatEvents[0].TargetId, Is.EqualTo(targetId));
            Assert.That(snapshot.CombatEvents[1].Kind, Is.EqualTo(DrivingCombatEventKind.WorldImpact));
            Assert.That(world.Combat.HitCount, Is.EqualTo(1));
            Assert.That(target.GetComponent<Rigidbody>().linearVelocity.z, Is.GreaterThan(5f));
            Assert.That(target.CombatGripMultiplier, Is.LessThan(.35f));
            world.Combat.Step(.75f);
            Assert.That(target.CombatGripMultiplier, Is.EqualTo(1f));
        }

        [UnityTest] public IEnumerator HostBoltHitsAnotherRacerButNeverTheShooter()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0, friend: true);
            var roster = authority.Snapshot().Racers;
            uint shooterId = roster[0].Id, targetId = roster[1].Id;
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            float deadline = Time.realtimeSinceStartup + 6;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            Assert.That(world.TryGetVehicle(shooterId, out VehicleController shooter), Is.True);
            Assert.That(world.TryGetVehicle(targetId, out VehicleController target), Is.True);
            shooter.Teleport(new Pose(new Vector3(0, 10, 0), Quaternion.identity));
            target.Teleport(new Pose(new Vector3(0, 10, 3), Quaternion.identity));
            Physics.SyncTransforms();
            Assert.That(world.CombatInventory.TryCollect(shooterId, 0, world.Race.ElapsedTime, out _), Is.True);
            Assert.That(world.Combat.TryFire(shooterId), Is.True);
            Assert.That(world.Combat.LiveCount, Is.EqualTo(1));
            Assert.That(world.CaptureSnapshot().Weapons[0].Kind, Is.EqualTo(Weapons.WeaponKind.Bolt));
            deadline = Time.realtimeSinceStartup + 1;
            while (world.Combat.HitCount == 0 && Time.realtimeSinceStartup < deadline)
                yield return new WaitForFixedUpdate();
            Assert.That(world.Combat.HitCount, Is.EqualTo(1), "Only the target accepts the swept Bolt hit.");
            Assert.That(world.Combat.LiveCount, Is.Zero);
            var impact = world.CaptureSnapshot().CombatEvents;
            Assert.That(impact.Length, Is.EqualTo(1));
            Assert.That(impact[0].Kind, Is.EqualTo(DrivingCombatEventKind.Hit));
            Assert.That(impact[0].TargetId, Is.EqualTo(targetId));
        }

        [UnityTest] public IEnumerator HostPublishesFireworkSceneryImpactBeforeTheFuseExpires()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0);
            uint shooterId = authority.Snapshot().Racers[0].Id;
            world.Initialize(authority, drawPickup: _ => Weapons.WeaponKind.Bolt);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            Assert.That(world.TryGetVehicle(shooterId, out VehicleController shooter), Is.True);

            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.transform.SetParent(holder.transform, false);
            barrier.transform.position = new Vector3(100f, 10f, 6f);
            barrier.transform.localScale = new Vector3(4f, 3f, .3f);
            shooter.Teleport(new Pose(new Vector3(100f, 10f, 0f), Quaternion.identity));
            Physics.SyncTransforms();
            Assert.That(world.CombatInventory.TryCollect(shooterId, 0, world.Race.ElapsedTime, out _), Is.True);
            Assert.That(world.Combat.TryFire(shooterId), Is.True);
            world.Combat.Step(.3f);

            Assert.That(world.Combat.LiveCount, Is.Zero);
            Assert.That(world.Combat.HitCount, Is.Zero);
            DrivingCombatEvent[] bursts = world.Combat.CaptureEvents();
            Assert.That(bursts.Length, Is.EqualTo(1));
            Assert.That(bursts[0].Kind, Is.EqualTo(DrivingCombatEventKind.WorldImpact));
            Assert.That(bursts[0].TargetId, Is.Zero);
            Assert.That(bursts[0].Position.Z, Is.EqualTo(5.85f).Within(.02f));
        }

        [UnityTest] public IEnumerator HostFireworkFusePublishesOneBurstAtTheFinalPosition()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0);
            uint shooterId = authority.Snapshot().Racers[0].Id;
            world.Initialize(authority, drawPickup: _ => Weapons.WeaponKind.Bolt);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            Assert.That(world.TryGetVehicle(shooterId, out VehicleController shooter), Is.True);
            shooter.Teleport(new Pose(new Vector3(100f, 10f, 0f), Quaternion.Euler(-35f, 0f, 0f)));
            Physics.SyncTransforms();
            Assert.That(world.CombatInventory.TryCollect(shooterId, 0, world.Race.ElapsedTime, out _), Is.True);
            Assert.That(world.Combat.TryFire(shooterId), Is.True);
            DrivingWeaponState launched = world.Combat.CaptureWeapons()[0];

            world.Combat.Step(Weapons.CombatTuning.BoltLifetime - .1f);
            Assert.That(world.Combat.LiveCount, Is.EqualTo(1));
            Assert.That(world.Combat.CaptureEvents(), Is.Empty);
            world.Combat.Step(.2f);
            world.Combat.Step(.2f);

            Assert.That(world.Combat.LiveCount, Is.Zero);
            Assert.That(world.Combat.HitCount, Is.Zero);
            DrivingCombatEvent[] bursts = world.Combat.CaptureEvents();
            Assert.That(bursts.Length, Is.EqualTo(1));
            Assert.That(bursts[0].Kind, Is.EqualTo(DrivingCombatEventKind.FuseExpired));
            Assert.That(bursts[0].TargetId, Is.Zero);
            Assert.That(bursts[0].Position.Y, Is.EqualTo(launched.Position.Y).Within(.01f));
            Assert.That(bursts[0].Position.Z, Is.EqualTo(launched.Position.Z +
                Weapons.CombatTuning.BoltSpeed * Weapons.CombatTuning.BoltLifetime).Within(.05f));
        }

        [UnityTest] public IEnumerator HostOilArmsOnDrivableRoadAndHitsAnotherRacer()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0, friend: true);
            var roster = authority.Snapshot().Racers;
            uint shooterId = roster[0].Id, targetId = roster[1].Id;
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            float deadline = Time.realtimeSinceStartup + 6;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            Assert.That(world.TryGetVehicle(shooterId, out VehicleController shooter), Is.True);
            Assert.That(world.TryGetVehicle(targetId, out VehicleController target), Is.True);
            shooter.Teleport(new Pose(new Vector3(-15, .6f, -5), Quaternion.identity));
            target.Teleport(new Pose(new Vector3(0, 10, 0), Quaternion.identity));
            Physics.SyncTransforms();
            Assert.That(world.CombatInventory.TryCollect(shooterId, 1, world.Race.ElapsedTime, out var item), Is.True);
            Assert.That(item, Is.EqualTo(Weapons.WeaponKind.Oil));
            Assert.That(world.Combat.TryFire(shooterId), Is.True);
            target.Teleport(new Pose(new Vector3(-15, .6f, -7.7f), Quaternion.identity));
            Physics.SyncTransforms();
            world.Combat.Step(.61f);
            Assert.That(world.Combat.HitCount, Is.EqualTo(1));
            Assert.That(world.Combat.LiveCount, Is.Zero);
            Assert.That(world.CaptureSnapshot().CombatEvents[0].Weapon,
                Is.EqualTo(Weapons.WeaponKind.Oil));
            yield return null;
        }

        [UnityTest] public IEnumerator HostLocalViewsFollowOnlyOwnedAuthoritativeCarsAndReleaseCleanly()
        {
            var authority = new OnlineLobbyAuthority("host", 13,
                new[] { TrackCatalog.Default.Id }, TrackCatalog.Default.Id);
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.AddHuman, Slot = 1 });
            foreach (var racer in authority.Snapshot().Racers)
                Apply(authority, "host", new LobbyCommand { Action = LobbyAction.SetReady,
                    RacerId = racer.Id, Ready = true });
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.Start });
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);

            var views = holder.AddComponent<OnlineHostLocalPresentation>();
            views.Initialize(authority.Snapshot(), "host", world);
            Assert.That(views.LocalCameraCount, Is.EqualTo(2));
            Camera[] cameras = views.GetComponentsInChildren<Camera>();
            Assert.That(cameras.Length, Is.EqualTo(2));
            Assert.That(cameras[0].rect, Is.EqualTo(new Rect(0, .5f, 1, .5f)));
            Assert.That(cameras[1].rect, Is.EqualTo(new Rect(0, 0, 1, .5f)));
            Assert.That(views.GetComponentsInChildren<AudioListener>(), Is.Empty);
            Assert.That(holder.GetComponentsInChildren<VehicleController>().Length, Is.EqualTo(2),
                "Host views must not duplicate authoritative vehicles.");
            views.Shutdown();
            yield return null;
            Assert.That(views.GetComponentsInChildren<Camera>(true), Is.Empty);
        }

        [UnityTest] public IEnumerator OrderedHostCheckpointsProduceResultsAndRetainedIdsCanRematch()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 1);
            var original = authority.Snapshot();
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            float deadline = Time.realtimeSinceStartup + 6;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(world.Race.CurrentState, Is.EqualTo(RaceManager.RaceState.Racing));
            foreach (var racer in original.Racers)
                for (int lap = 0; lap < world.Race.TotalLaps; lap++)
                    for (int cp = 0; cp < world.Race.CheckpointCount; cp++)
                        Assert.That(world.Race.ReportCheckpoint("online-" + racer.Id, cp), Is.True);
            Assert.That(authority.Phase, Is.EqualTo(OnlinePhase.Results));
            var snapshot = world.CaptureSnapshot();
            Assert.That(snapshot.Phase, Is.EqualTo(DrivingPhase.Results));
            Assert.That(snapshot.Racers[0].FinishPosition, Is.EqualTo(1));
            Assert.That(snapshot.Racers[1].FinishPosition, Is.EqualTo(2));
            Assert.That(new OnlineDrivingSnapshotReceiver(original, world.Race.TotalLaps, world.Race.CheckpointCount).Accept(snapshot), Is.EqualTo(SnapshotError.None));
            Assert.That(global.CurrentState, Is.EqualTo(GameManager.GameState.MainMenu));
            world.Shutdown();
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.Rematch });
            foreach (var racer in authority.Snapshot().Racers)
                if (!racer.Bot) Apply(authority, racer.Peer, new LobbyCommand { Action = LobbyAction.SetReady, RacerId = racer.Id, Ready = true });
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.Start });
            yield return null;
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            snapshot = world.CaptureSnapshot();
            Assert.That(snapshot.Round, Is.EqualTo(2));
            Assert.That(snapshot.Racers[0].RacerId, Is.EqualTo(original.Racers[0].Id));
            Assert.That(snapshot.Racers[1].RacerId, Is.EqualTo(original.Racers[1].Id));
            Assert.That(snapshot.Racers[0].FinishPosition, Is.Zero);
            Assert.That(snapshot.Racers[0].CompletedLaps, Is.Zero);
        }

        [UnityTest] public IEnumerator ResultsRemainHostAuthoritativeUntilExplicitRematchAfterWorldCleanup()
        {
            var authority = Lobby(TrackCatalog.Default.Id, 0);
            world.Initialize(authority, drawPickup: index => index % 2 == 0 ? Weapons.WeaponKind.Bolt : Weapons.WeaponKind.Oil);
            float deadline = Time.realtimeSinceStartup + 6;
            while (world.Race.CurrentState == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < deadline) yield return null;
            uint racer = authority.Snapshot().Racers[0].Id;
            for (int lap = 0; lap < world.Race.TotalLaps; lap++)
                for (int checkpoint = 0; checkpoint < world.Race.CheckpointCount; checkpoint++)
                    Assert.That(world.Race.ReportCheckpoint("online-" + racer, checkpoint), Is.True);

            Assert.That(authority.Phase, Is.EqualTo(OnlinePhase.Results));
            world.Shutdown();
            Assert.That(authority.Phase, Is.EqualTo(OnlinePhase.Results),
                "Round teardown must not silently erase the host's results/rematch state.");
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.Rematch });
            Assert.That(authority.Phase, Is.EqualTo(OnlinePhase.Lobby));
        }
    }
}
