using AI;
using System.Collections;
using System.IO;
using System.Linq;
using TMPro;
using NUnit.Framework;
using Presentation;
using ReReVolt.Online.Contracts;
using ReReVolt.Online.Unity;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;
using UnityEngine.TestTools;

namespace ReReVolt.Tests.Online
{
    /// <summary>Two real NGO peers over local UDP. This does not validate Unity Relay or remote networks.</summary>
    public sealed class OnlineTwoPeerRematchTransportTests : InputTestFixture
    {
        private const ushort Port = 38003;
        private GameObject hostRoot, clientRoot;
        private NetworkManager hostNetwork, clientNetwork;
        private OnlineLobbyProtocol hostLobby, clientLobby;
        private OnlineRoundCoordinator hostRound, clientRound;

        [UnityTest]
        public IEnumerator ResultsRematchAndSecondRoundRetainPeerOwnershipAndReleaseRoundDevices()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Gamepad hostPad = InputSystem.AddDevice<Gamepad>();
            Gamepad clientPad = InputSystem.AddDevice<Gamepad>();

            yield return ConnectPeers();
            (uint hostId, uint clientId) = RacerIds();
            float deadline;

            // Both readiness commands traverse the actual lobby protocol; only the
            // authoritative host can start a composed race.
            yield return ReadyAndStart(hostId, clientId, 1);
            OnlineRaceHostWorld firstWorld = hostRoot.GetComponent<OnlineRaceHostWorld>();
            Assert.That(firstWorld, Is.Not.Null);
            Assert.That(hostRoot.GetComponent<OnlineHostLocalPresentation>().LocalCameraCount, Is.EqualTo(1));
            Assert.That(clientRoot.GetComponent<OnlineRaceClientPresentation>().LocalCameraCount, Is.EqualTo(1));
            Assert.That(hostRoot.GetComponent<OnlineLocalInputSender>().LocalRacerCount, Is.EqualTo(1));
            Assert.That(clientRoot.GetComponent<OnlineLocalInputSender>().LocalRacerCount, Is.EqualTo(1));
            Assert.That(InputUser.FindUserPairedToDevice(keyboard).HasValue, Is.True);
            Assert.That(InputUser.FindUserPairedToDevice(clientPad).HasValue, Is.True);

            // Report ordered checkpoints through RaceManager, the same authority
            // used by physical trigger crossings. Do not set phase or lap fields.
            for (int lap = 0; lap < firstWorld.Race.TotalLaps; lap++)
                for (int checkpoint = 0; checkpoint < firstWorld.Race.CheckpointCount; checkpoint++)
                {
                    Assert.That(firstWorld.Race.ReportCheckpoint("online-" + hostId, checkpoint), Is.True);
                    Assert.That(firstWorld.Race.ReportCheckpoint("online-" + clientId, checkpoint), Is.True);
                }
            Assert.That(hostLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Results));
            Assert.That(firstWorld.CaptureSnapshot().Phase, Is.EqualTo(DrivingPhase.Results));

            deadline = Time.realtimeSinceStartup + 5f;
            while ((clientLobby.Snapshot?.Phase != OnlinePhase.Results ||
                    !HasStatus(clientRoot.GetComponent<OnlineRaceHud>(), clientId, "FINISHED")) &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(clientLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Results),
                "The remote peer must receive the host-owned Results phase.");
            Assert.That(HasStatus(clientRoot.GetComponent<OnlineRaceHud>(), clientId, "FINISHED"), Is.True,
                "The client HUD must consume a Results driving snapshot, not just a lobby phase.");

            hostLobby.Submit(new LobbyCommand { Action = LobbyAction.Rematch });
            Assert.That(hostLobby.LastError, Is.EqualTo(OnlineError.None));
            deadline = Time.realtimeSinceStartup + 5f;
            while ((clientLobby.Snapshot?.Phase != OnlinePhase.Lobby ||
                    hostRound.IsRoundActive || clientRound.IsRoundActive) &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(hostLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Lobby));
            Assert.That(clientLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Lobby));
            Assert.That(hostRound.IsRoundActive || clientRound.IsRoundActive, Is.False);
            Assert.That(hostLobby.Snapshot.Round, Is.EqualTo(1));
            AssertStableOwnership(hostLobby.Snapshot, hostId, clientId);
            AssertStableOwnership(clientLobby.Snapshot, hostId, clientId);
            yield return null; // Let deferred component destruction complete before rebinding devices.
            Assert.That(hostRoot.GetComponent<OnlineLocalInputSender>() == null, Is.True);
            Assert.That(clientRoot.GetComponent<OnlineLocalInputSender>() == null, Is.True);
            Assert.That(hostRoot.GetComponentsInChildren<Camera>(true), Is.Empty);
            Assert.That(clientRoot.GetComponentsInChildren<Camera>(true), Is.Empty);
            Assert.That(InputUser.FindUserPairedToDevice(keyboard).HasValue, Is.False);
            Assert.That(InputUser.FindUserPairedToDevice(hostPad).HasValue, Is.False);
            Assert.That(InputUser.FindUserPairedToDevice(clientPad).HasValue, Is.False);

            yield return ReadyAndStart(hostId, clientId, 2);
            OnlineRaceHostWorld secondWorld = hostRoot.GetComponent<OnlineRaceHostWorld>();
            Assert.That(secondWorld, Is.Not.Null);
            Assert.That(secondWorld, Is.Not.SameAs(firstWorld));
            Assert.That(hostRoot.GetComponent<OnlineHostLocalPresentation>().LocalCameraCount, Is.EqualTo(1));
            Assert.That(clientRoot.GetComponent<OnlineRaceClientPresentation>().LocalCameraCount, Is.EqualTo(1));
            Assert.That(hostRoot.GetComponent<OnlineLocalInputSender>().LocalRacerCount, Is.EqualTo(1));
            Assert.That(clientRoot.GetComponent<OnlineLocalInputSender>().LocalRacerCount, Is.EqualTo(1));
            Assert.That(InputUser.FindUserPairedToDevice(keyboard).HasValue, Is.True);
            Assert.That(InputUser.FindUserPairedToDevice(clientPad).HasValue, Is.True);

            deadline = Time.realtimeSinceStartup + 3f;
            ulong acknowledged = 0;
            while (acknowledged == 0 && Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                foreach (DrivingRacerState state in secondWorld.CaptureSnapshot().Racers)
                    if (state.RacerId == clientId) acknowledged = state.AcknowledgedInput;
                yield return null;
            }
            Assert.That(acknowledged, Is.GreaterThan(0),
                "The retained client racer must submit fresh input in round two.");
            deadline = Time.realtimeSinceStartup + 2f;
            while (!HasStatus(clientRoot.GetComponent<OnlineRaceHud>(), clientId, "LAP") &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(HasStatus(clientRoot.GetComponent<OnlineRaceHud>(), clientId, "LAP"), Is.True,
                "The client needs a fresh round-two HUD snapshot rather than stale Results text.");

            clientNetwork.Shutdown();
            deadline = Time.realtimeSinceStartup + 3f;
            while (hostRound.IsRoundActive && Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(hostRound.IsRoundActive, Is.False,
                "Disconnect must abort the new host round rather than retain a ghost racer.");
            Assert.That(hostLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Lobby));
            Assert.That(hostLobby.Snapshot.Racers, Has.Length.EqualTo(1));
            yield return null;
            Assert.That(InputUser.FindUserPairedToDevice(keyboard).HasValue, Is.False);
            Assert.That(InputUser.FindUserPairedToDevice(hostPad).HasValue, Is.False);
        }

        [UnityTest]
        public IEnumerator HostSharesMultiChunkPointToPointTrackAndGuestFinishesOnIt()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();

            InGameTrackDraft draft = InGameTrackDraft.Create("Shared Elevated Sprint", roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetStartLevel(2, out string error), Is.True, error);
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out error), Is.True, error);
            for (int i = 0; i < 32; i++)
                Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySetCheckpoint(layout.MainRoute[5].PieceId, true, out error), Is.True, error);
            Assert.That(layout.TrySetCheckpoint(layout.MainRoute[19].PieceId, true, out error), Is.True, error);
            Assert.That(draft.TrySetTimingSplit(layout.MainRoute[12].PieceId, out error), Is.True, error);
            Assert.That(layout.TrySetFinish(layout.MainRoute[^1].PieceId, out error), Is.True, error);
            Assert.That(layout.TrySetWalls(layout.MainRoute[1].PieceId, TrackRoadWalls.Both), Is.True);
            Assert.That(draft.TryAddProp("conveyor", 1, .5f, 0f, 0f, out error, 4f), Is.True, error);
            Assert.That(InGameTrackDraftStore.EncodePortableJson(draft).Length, Is.GreaterThan(4096));

            // The slot already exists when the guest negotiates its first snapshot.
            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            (uint hostId, uint clientId) = RacerIds();
            string id = hostLobby.Snapshot.TrackId;
            string initialRevision = InGameTrackDraftStore.ContentRevision(draft);
            Assert.That(clientLobby.Snapshot.TrackId, Is.EqualTo(id));
            Assert.That(clientLobby.Snapshot.TrackContentRevision, Is.EqualTo(initialRevision));
            Assert.That(clientLobby.TryGetTrack(id, out TrackDefinition remote), Is.True);
            Assert.That(remote.RaceFormat, Is.EqualTo(TrackRaceFormat.PointToPoint));
            Assert.That(remote.OrderedCheckpointCount, Is.EqualTo(3));
            Assert.That(TrackCatalog.TryGet(id, out _), Is.False);
            Assert.That(new InGameTrackDraftStore().TryLoad(draft.LocalId, out _, out _), Is.False);
            Assert.That(clientLobby.TryShareTrack(draft, out _), Is.False);

            hostLobby.Submit(new LobbyCommand { Action = LobbyAction.SetReady, RacerId = hostId, Ready = true });
            draft.Rename("Shared Elevated Sprint Updated");
            string updatedRevision = InGameTrackDraftStore.ContentRevision(draft);
            Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error);
            Assert.That(hostLobby.Snapshot.TrackId, Is.EqualTo(id));
            Assert.That(Ready(hostLobby.Snapshot, hostId), Is.False);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (clientLobby.Snapshot.TrackContentRevision != updatedRevision && Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(clientLobby.Snapshot.TrackContentRevision, Is.EqualTo(updatedRevision));
            Assert.That(clientLobby.SharedTrack.ContentRevision, Is.EqualTo(updatedRevision));

            yield return ReadyAndStart(hostId, clientId, 1);
            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            Assert.That(world.Race.CheckpointCount, Is.EqualTo(3));
            Assert.That(world.TryGetVehicle(clientId, out var car), Is.True);
            Assert.That(car.transform.position.y, Is.GreaterThan(InGameTrackRuntimeBuilder.LevelHeight));
            TrackConveyor hostBelt = hostRoot.GetComponentInChildren<TrackConveyor>();
            TrackConveyor guestBelt = clientRoot.GetComponentInChildren<TrackConveyor>();
            Assert.That(hostBelt.BeltSpeed, Is.EqualTo(4f));
            Assert.That(guestBelt.BeltSpeed, Is.EqualTo(4f));
            Assert.That(hostBelt.GetComponent<BoxCollider>().enabled, Is.True);
            Assert.That(guestBelt.GetComponent<BoxCollider>().enabled, Is.False);
            Assert.That(hostRoot.GetComponentsInChildren<MeshCollider>().Count(wall => wall.name.StartsWith("Wall ")),
                Is.EqualTo(2));
            Assert.That(clientRoot.GetComponentsInChildren<MeshCollider>().Count(wall =>
                wall.name.StartsWith("Wall ") && !wall.enabled), Is.EqualTo(2));
            var client = clientRoot.GetComponent<OnlineRaceClientPresentation>();
            Assert.That(client.TryGetProxy(clientId, out Transform proxy), Is.True);
            car.Teleport(new Pose(hostBelt.transform.position + Vector3.up * .45f, hostBelt.transform.rotation));
            float beltCenter = hostBelt.transform.position.x;
            deadline = Time.realtimeSinceStartup + 4f;
            while ((car.transform.position.x < beltCenter + .6f || proxy.position.x < beltCenter + .5f) &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(car.transform.position.x, Is.GreaterThan(beltCenter + .6f));
            Assert.That(proxy.position.x, Is.GreaterThan(beltCenter + .5f));
            Assert.That(world.Race.ReportCheckpoint("online-" + clientId, 0), Is.True);
            Assert.That(world.Race.ReportTimingSplit(car.gameObject, 1), Is.True);
            Assert.That(world.Race.ReportTimingSplit(car.gameObject, 1), Is.False);
            deadline = Time.realtimeSinceStartup + 3f;
            bool sawSplit = false;
            while (!sawSplit && Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
                var remoteHud = clientRoot.GetComponent<OnlineRaceHud>();
                sawSplit = remoteHud.GetComponentsInChildren<TMP_Text>().Any(label => label.text.StartsWith("SPLIT"));
            }
            Assert.That(sawSplit, Is.True, "The guest HUD must show the authoritative timing split.");

            for (int checkpoint = 0; checkpoint < world.Race.CheckpointCount; checkpoint++)
            {
                Assert.That(world.Race.ReportCheckpoint("online-" + hostId, checkpoint), Is.True);
                if (checkpoint != 0)
                    Assert.That(world.Race.ReportCheckpoint("online-" + clientId, checkpoint), Is.True);
            }
            Assert.That(hostLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Results));

            deadline = Time.realtimeSinceStartup + 5f;
            while ((clientLobby.Snapshot.Phase != OnlinePhase.Results ||
                    !HasStatus(clientRoot.GetComponent<OnlineRaceHud>(), clientId, "FINISHED")) &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(clientLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Results));
            Assert.That(HasStatus(clientRoot.GetComponent<OnlineRaceHud>(), clientId, "FINISHED"), Is.True);
        }

        [UnityTest]
        public IEnumerator SharedSweeperPushesCarsOnTheHostAndFollowsSnapshotsOnTheGuest()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var draft = InGameTrackDraft.Create("Sweeper Practice", roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySetFinish(3, out error), Is.True, error);
            Assert.That(draft.TryAddProp("rotating-sweeper", 1, .48f, -.55f, 15f, out error,
                sweeperRpm: -30f), Is.True, error);

            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            Assert.That(clientLobby.Snapshot.TrackContentRevision, Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
            (uint hostId, uint guestId) = RacerIds();
            yield return ReadyAndStart(hostId, guestId, 1);
            TrackSweeper hostSweeper = hostRoot.GetComponentInChildren<TrackSweeper>();
            TrackSweeper guestSweeper = clientRoot.GetComponentInChildren<TrackSweeper>();
            Assert.That(hostSweeper.SignedRpm, Is.EqualTo(-30f));
            Assert.That(guestSweeper.SignedRpm, Is.EqualTo(-30f));
            Assert.That(hostSweeper.GetComponent<BoxCollider>().enabled, Is.True);
            Assert.That(guestSweeper.GetComponent<BoxCollider>().enabled, Is.False);
            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            var client = clientRoot.GetComponent<OnlineRaceClientPresentation>();
            Assert.That(world.TryGetVehicle(guestId, out var car), Is.True);
            Assert.That(client.TryGetProxy(guestId, out Transform proxy), Is.True);
            Vector3 pivot = hostSweeper.transform.position;
            Vector3 at = pivot + Vector3.right * 1.35f + Vector3.up * .14f;
            var pose = new Pose(at, Quaternion.LookRotation(Vector3.right));
            var body = car.GetComponent<Rigidbody>();

            BoxCollider arm = hostSweeper.GetComponent<BoxCollider>();
            arm.enabled = false;
            car.Teleport(pose);
            float deadline = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < deadline) { TickLobbies(); yield return null; }
            Assert.That(Mathf.Abs(car.transform.position.z - at.z), Is.LessThan(.1f));
            arm.enabled = true;
            car.Teleport(pose);
            bool pushed = false;
            deadline = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                pushed |= body.linearVelocity.z > 1.3f;
                if (pushed && proxy.position.z > at.z + .2f) break;
                yield return null;
            }
            Assert.That(pushed, Is.True, "The counterclockwise arm should push the car sideways on the host.");
            Assert.That(proxy.position.z, Is.GreaterThan(at.z + .2f));
            Assert.That(Quaternion.Angle(hostSweeper.transform.localRotation, guestSweeper.transform.localRotation),
                Is.LessThan(32f), "The arm's guest pose should follow the authoritative race clock.");
            Assert.That(guestSweeper.GetComponent<BoxCollider>().enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator SharedSlalomPoleBendsOnTheHostAndReturnsOnBothPeers()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var draft = InGameTrackDraft.Create("Slalom Practice", roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.SlalomPoleId, 1, .5f, .3f, 0f, out error), Is.True, error);

            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            Assert.That(clientLobby.Snapshot.TrackContentRevision, Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
            (uint hostId, uint guestId) = RacerIds();
            yield return ReadyAndStart(hostId, guestId, 1);
            var hostPole = hostRoot.GetComponentInChildren<TrackSlalomPole>();
            var guestPole = clientRoot.GetComponentInChildren<TrackSlalomPole>();
            Assert.That(hostPole.GetComponent<BoxCollider>().enabled, Is.True);
            Assert.That(guestPole.GetComponent<BoxCollider>().enabled, Is.False);
            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            Assert.That(world.TryGetVehicle(guestId, out var car), Is.True);
            Vector3 start = hostPole.transform.position - Vector3.right * 1.8f + Vector3.up * .14f;
            car.Teleport(new Pose(start, Quaternion.LookRotation(Vector3.right)));
            car.GetComponent<Rigidbody>().linearVelocity = Vector3.right * 9f;

            bool hostBent = false, guestBent = false;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                hostBent |= hostPole.PackedBend != 0;
                guestBent |= guestPole.PackedBend != 0;
                if (hostBent && guestBent && hostPole.PackedBend == 0 && guestPole.PackedBend == 0) break;
                yield return null;
            }
            Assert.That(hostBent, Is.True, "The guest car should hit the pole in the host's physics world.");
            Assert.That(guestBent, Is.True, "The hit should be visible on the guest through host snapshots.");
            Assert.That(hostPole.PackedBend, Is.Zero);
            Assert.That(guestPole.PackedBend, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SharedFoamBlockMovesOnHostContactAndFollowsTheHostForTheGuest()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var draft = InGameTrackDraft.Create("Foam Chicane Practice", roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.FoamChicaneBlockId, 1, .5f, .3f, 0f, out error),
                Is.True, error);

            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            Assert.That(clientLobby.Snapshot.TrackContentRevision, Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
            (uint hostId, uint guestId) = RacerIds();
            yield return ReadyAndStart(hostId, guestId, 1);
            var hostBlock = hostRoot.GetComponentInChildren<TrackFoamChicaneBlock>();
            var guestBlock = clientRoot.GetComponentInChildren<TrackFoamChicaneBlock>();
            Assert.That(hostBlock.GetComponent<BoxCollider>().enabled, Is.True);
            Assert.That(guestBlock.GetComponent<BoxCollider>().enabled, Is.False);
            Assert.That(guestBlock.GetComponent<Rigidbody>().isKinematic, Is.True);
            Vector3 original = hostBlock.transform.position;
            Assert.That(Vector3.Distance(guestBlock.transform.position, original), Is.LessThan(.08f));
            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            Assert.That(world.TryGetVehicle(guestId, out var car), Is.True);
            Vector3 approach = original - Vector3.right * 2.2f - Vector3.up * .23f + Vector3.forward * .45f;
            car.Teleport(new Pose(approach, Quaternion.LookRotation(Vector3.right)));
            car.GetComponent<Rigidbody>().linearVelocity = Vector3.right * 10f;

            float deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                if (guestBlock.transform.position.x > original.x + .6f &&
                    Vector3.Distance(guestBlock.transform.position, hostBlock.transform.position) < .3f &&
                    Quaternion.Angle(guestBlock.transform.rotation, hostBlock.transform.rotation) < 8f) break;
                yield return null;
            }
            Assert.That(hostBlock.transform.position.x, Is.GreaterThan(original.x + .6f));
            Assert.That(guestBlock.transform.position.x, Is.GreaterThan(original.x + .6f));
            Assert.That(Vector3.Distance(guestBlock.transform.position, hostBlock.transform.position), Is.LessThan(.3f));
            Assert.That(Quaternion.Angle(guestBlock.transform.rotation, hostBlock.transform.rotation), Is.LessThan(8f));
            Assert.That(guestBlock.GetComponent<BoxCollider>().enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator SharedTeeterBridgeRespondsToCarLoadAndFollowsTheHostOnTheGuest()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var draft = InGameTrackDraft.Create("Teeter Practice", roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            for (int i = 0; i < 5; i++)
                Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.TeeterBridgeId, 1, .5f, 0f, 0f, out error), Is.True, error);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);
            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            (uint hostId, uint guestId) = RacerIds();
            yield return ReadyAndStart(hostId, guestId, 1);
            var hostBridge = hostRoot.GetComponentInChildren<TrackTeeterBridge>();
            var guestBridge = clientRoot.GetComponentInChildren<TrackTeeterBridge>();
            Assert.That(hostBridge.GetComponentsInChildren<BoxCollider>().Count(collider => collider.enabled), Is.EqualTo(3));
            Assert.That(guestBridge.GetComponentsInChildren<BoxCollider>().Any(collider => collider.enabled), Is.False);
            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            Assert.That(world.TryGetVehicle(guestId, out var car), Is.True);

            Transform bridge = hostBridge.transform;
            Vector3 end = bridge.TransformPoint(new Vector3(0f, .51f, 1.45f));
            car.Teleport(new Pose(end, bridge.rotation));
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                if (hostBridge.Tilt > 2f && guestBridge.Tilt > 2f &&
                    Mathf.Abs(hostBridge.Tilt - guestBridge.Tilt) < .8f) break;
                yield return null;
            }
            Assert.That(hostBridge.Tilt, Is.GreaterThan(2f));
            Assert.That(guestBridge.Tilt, Is.GreaterThan(2f));
            Assert.That(Mathf.Abs(hostBridge.Tilt - guestBridge.Tilt), Is.LessThan(.8f));

            car.Teleport(new Pose(bridge.TransformPoint(new Vector3(0f, .15f, -5f)), bridge.rotation));
            deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline &&
                   (Mathf.Abs(hostBridge.Tilt) > .25f || Mathf.Abs(guestBridge.Tilt) > .25f))
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(Mathf.Abs(hostBridge.Tilt), Is.LessThanOrEqualTo(.25f));
            Assert.That(Mathf.Abs(guestBridge.Tilt), Is.LessThanOrEqualTo(.25f));
        }

        [UnityTest]
        public IEnumerator SavedUpperWorkshopGapSharesItsOpenSpanAndHostRecovery()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad("584341d731a84e92aee37644360c7b13", out InGameTrackDraft draft, out string error), Is.True, error);
            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            Assert.That(clientLobby.Snapshot.TrackContentRevision, Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
            (uint hostId, uint guestId) = RacerIds();
            yield return ReadyAndStart(hostId, guestId, 1);
            var hostJump = hostRoot.GetComponentInChildren<AIBranchCourse>().Jumps.Single();
            var guestJump = clientRoot.GetComponentInChildren<AIBranchCourse>().Jumps.Single();
            Assert.That(guestJump.GapPieceId, Is.EqualTo(hostJump.GapPieceId));
            Assert.That(guestJump.Takeoff.position, Is.EqualTo(hostJump.Takeoff.position));
            Assert.That(guestJump.Landing.position, Is.EqualTo(hostJump.Landing.position));
            Assert.That(hostRoot.GetComponentInChildren<TrackJumpRecovery>().GetComponent<BoxCollider>().enabled, Is.True);
            Assert.That(clientRoot.GetComponentInChildren<TrackJumpRecovery>().GetComponent<BoxCollider>().enabled, Is.False);
            Vector3 middle = Vector3.Lerp(hostJump.Takeoff.position, hostJump.Landing.position, .45f);
            Assert.That(Physics.Raycast(middle + Vector3.up * 2f, Vector3.down, out RaycastHit below, 12f,
                1 << InGameTrackRuntimeBuilder.DrivableLayer, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(below.point.y, Is.InRange(3.5f, 4f));
        }

        [UnityTest]
        public IEnumerator SharedLoopUsesHostTraversalAndShowsTheInvertedCarOnTheGuest()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad("68a9a35bfbf44ab38b3508316179d474", out InGameTrackDraft draft, out string error), Is.True, error);
            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            Assert.That(clientLobby.Snapshot.TrackContentRevision, Is.EqualTo(InGameTrackDraftStore.ContentRevision(draft)));
            (uint hostId, uint guestId) = RacerIds();
            yield return ReadyAndStart(hostId, guestId, 1);

            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            var presentation = clientRoot.GetComponent<OnlineRaceClientPresentation>();
            var hostLoop = hostRoot.GetComponentInChildren<TrackVerticalLoop>();
            var guestLoop = clientRoot.GetComponentInChildren<TrackVerticalLoop>();
            Assert.That(hostLoop.GetComponent<BoxCollider>().enabled, Is.True);
            Assert.That(guestLoop.GetComponent<BoxCollider>().enabled, Is.False);
            Assert.That(world.TryGetVehicle(guestId, out var car), Is.True);
            Assert.That(presentation.TryGetProxy(guestId, out Transform proxy), Is.True);
            Assert.That(world.Race.ReportCheckpoint(car.gameObject, 0), Is.True);
            Transform entry = hostLoop.transform;
            car.Teleport(new Pose(entry.position - entry.forward * 2.5f + Vector3.up * .55f, entry.rotation));
            var body = car.GetComponent<Rigidbody>();
            body.linearVelocity = entry.forward * 19f;
            bool hostInverted = false, guestInverted = false;
            float deadline = Time.realtimeSinceStartup + 7f;
            while (Time.realtimeSinceStartup < deadline && (!guestInverted || body.isKinematic))
            {
                TickLobbies();
                hostInverted |= body.isKinematic && car.transform.up.y < -.6f;
                guestInverted |= proxy.up.y < -.6f;
                yield return null;
            }
            Assert.That(hostInverted, Is.True);
            Assert.That(guestInverted, Is.True);
            Assert.That(body.isKinematic, Is.False);
            Assert.That(world.Race.TryGetRacer(car.gameObject, out var racer), Is.True);
            Assert.That(racer.LastCheckpointIndex, Is.GreaterThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator GuestReceivesHostStandingsBeforeBranchesMerge()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad("7dccd51c7fd64d13b3e4b3810c426f7a",
                out InGameTrackDraft draft, out string error), Is.True, error);

            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            (uint hostId, uint clientId) = RacerIds();
            yield return ReadyAndStart(hostId, clientId, 1);
            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            Assert.That(world.TryGetVehicle(hostId, out var hostCar), Is.True);
            Assert.That(world.TryGetVehicle(clientId, out var guestCar), Is.True);
            Assert.That(world.Race.ReportCheckpoint(hostCar.gameObject, 0), Is.True);
            Assert.That(world.Race.ReportCheckpoint(guestCar.gameObject, 0), Is.True);

            PutOnRoad(hostCar, 36f, 6f, 2);
            PutOnRoad(guestCar, 20f, 0f, 1);
            var guestHud = clientRoot.GetComponent<OnlineRaceHud>();
            yield return ExpectGuestPosition(2);

            PutOnRoad(guestCar, 54f, 0f, 1);
            yield return ExpectGuestPosition(1);
            Assert.That(world.Race.TryGetRacer(guestCar.gameObject, out var guest), Is.True);
            Assert.That(guest.NextCheckpointIndex, Is.EqualTo(1));
            Assert.That(world.CaptureSnapshot().Racers.Single(racer => racer.RacerId == clientId).PositionInRace, Is.EqualTo(1));

            void PutOnRoad(Vehicle.VehicleController car, float x, float z, int level)
            {
                float cellSize = InGameTrackRuntimeBuilder.CellSize;
                var position = new Vector3(x * cellSize, .71f + level * InGameTrackRuntimeBuilder.LevelHeight, z * cellSize);
                car.Teleport(new Pose(position, Quaternion.LookRotation(Vector3.right)));
                world.Race.ReportRecovery(car.gameObject, position);
            }

            IEnumerator ExpectGuestPosition(int expected)
            {
                string status = $"POS {expected}/2";
                float deadline = Time.realtimeSinceStartup + 4f;
                while (!HasStatus(guestHud, clientId, status) && Time.realtimeSinceStartup < deadline)
                {
                    TickLobbies();
                    yield return null;
                }
                Assert.That(HasStatus(guestHud, clientId, status), Is.True, status);
            }
        }

        [UnityTest]
        public IEnumerator HostCommitsBotAtForkAndGuestFollowsSnapshots()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Gamepad>();
            InputSystem.AddDevice<Gamepad>();
            var store = new InGameTrackDraftStore(storageDirectory: Path.Combine(Application.dataPath, "..", "docs", "examples"));
            Assert.That(store.TryLoad("7dccd51c7fd64d13b3e4b3810c426f7a",
                out InGameTrackDraft draft, out string error), Is.True, error);

            yield return ConnectPeers(() => Assert.That(hostLobby.TryShareTrack(draft, out error), Is.True, error));
            (uint hostId, uint clientId) = RacerIds();
            hostLobby.Submit(new LobbyCommand { Action = LobbyAction.SetBots, BotCount = 1 });
            Assert.That(hostLobby.LastError, Is.EqualTo(OnlineError.None));
            uint botId = hostLobby.Snapshot.Racers.Single(racer => racer.Bot).Id;
            ulong botRosterRevision = hostLobby.Snapshot.Revision;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (clientLobby.Snapshot.Revision != botRosterRevision && Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(clientLobby.Snapshot.Revision, Is.EqualTo(botRosterRevision));

            yield return ReadyAndStart(hostId, clientId, 1, expectedBots: 1);
            var world = hostRoot.GetComponent<OnlineRaceHostWorld>();
            var guestView = clientRoot.GetComponent<OnlineRaceClientPresentation>();
            Assert.That(world.TryGetVehicle(botId, out var botCar), Is.True);
            var bot = botCar.GetComponent<AIDriverController>();
            Assert.That(bot, Is.Not.Null);
            Assert.That(clientRoot.GetComponent<OnlineRaceHostWorld>(), Is.Null);
            Assert.That(clientRoot.GetComponentsInChildren<AIDriverController>(true), Is.Empty);
            Assert.That(guestView.TryGetProxy(botId, out Transform proxy), Is.True);

            deadline = Time.realtimeSinceStartup + 17f;
            while ((!bot.Racer.IsFinished || proxy.position.x < 115f) && Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(bot.TryGetForkChoice(2, out int chosen), Is.True);
            Assert.That(chosen, Is.EqualTo(3).Or.EqualTo(7));
            Assert.That(bot.ForkDecisionCount, Is.EqualTo(1));
            Assert.That(bot.Racer.IsFinished, Is.True, $"Host bot on exit {chosen} stopped at {botCar.transform.position}.");
            Assert.That(bot.Racer.TimingSplitLap, Is.EqualTo(1));
            Assert.That(proxy.position.x, Is.GreaterThan(115f));
            var snapshot = world.CaptureSnapshot().Racers.Single(racer => racer.RacerId == botId);
            Assert.That(snapshot.FinishPosition, Is.GreaterThan(0));
        }

        private IEnumerator ConnectPeers(System.Action onHostReady = null)
        {
            hostRoot = new GameObject("Rematch transport host");
            var hostTransport = hostRoot.AddComponent<UnityTransport>();
            hostTransport.SetConnectionData("127.0.0.1", Port, "127.0.0.1");
            hostNetwork = hostRoot.AddComponent<NetworkManager>();
            hostNetwork.NetworkConfig = new NetworkConfig { NetworkTransport = hostTransport, EnableSceneManagement = false };
            Assert.That(hostNetwork.StartHost(), Is.True);

            clientRoot = new GameObject("Rematch transport client");
            var clientTransport = clientRoot.AddComponent<UnityTransport>();
            clientTransport.SetConnectionData("127.0.0.1", Port);
            clientNetwork = clientRoot.AddComponent<NetworkManager>();
            clientNetwork.NetworkConfig = new NetworkConfig { NetworkTransport = clientTransport, EnableSceneManagement = false };
            Assert.That(clientNetwork.StartClient(), Is.True);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!clientNetwork.IsConnectedClient && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(clientNetwork.IsConnectedClient, Is.True);

            hostLobby = new OnlineLobbyProtocol(hostNetwork, Time.realtimeSinceStartupAsDouble);
            onHostReady?.Invoke();
            clientLobby = new OnlineLobbyProtocol(clientNetwork, Time.realtimeSinceStartupAsDouble);
            hostRound = hostRoot.AddComponent<OnlineRoundCoordinator>();
            clientRound = clientRoot.AddComponent<OnlineRoundCoordinator>();
            hostRound.Initialize(hostLobby, hostRoot.AddComponent<GameBootstrap>());
            clientRound.Initialize(clientLobby, clientRoot.AddComponent<GameBootstrap>());
            deadline = Time.realtimeSinceStartup + 5f;
            while ((clientLobby.Snapshot == null || hostLobby.Snapshot.Racers.Length != 2) &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(clientLobby.Snapshot, Is.Not.Null);
            Assert.That(hostLobby.Snapshot.Racers, Has.Length.EqualTo(2));
        }

        private (uint hostId, uint clientId) RacerIds()
        {
            uint hostId = 0, clientId = 0;
            foreach (LobbyRacer racer in hostLobby.Snapshot.Racers)
                if (racer.Peer == hostLobby.LocalPeer) hostId = racer.Id;
                else if (racer.Peer == clientLobby.LocalPeer) clientId = racer.Id;
            Assert.That(hostId, Is.Not.Zero);
            Assert.That(clientId, Is.Not.Zero);
            Assert.That(hostId, Is.Not.EqualTo(clientId));

            return (hostId, clientId);
        }

        private IEnumerator ReadyAndStart(uint hostId, uint clientId, uint expectedRound, int expectedBots = 0)
        {
            clientLobby.Submit(new LobbyCommand { Action = LobbyAction.SetReady, RacerId = clientId, Ready = true });
            float deadline = Time.realtimeSinceStartup + 5f;
            while ((!Ready(hostLobby.Snapshot, clientId) || clientLobby.RequestPending) &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(clientLobby.LastError, Is.EqualTo(OnlineError.None));
            Assert.That(Ready(hostLobby.Snapshot, clientId), Is.True);
            hostLobby.Submit(new LobbyCommand { Action = LobbyAction.SetReady, RacerId = hostId, Ready = true });
            hostLobby.Submit(new LobbyCommand { Action = LobbyAction.Start });
            Assert.That(hostLobby.LastError, Is.EqualTo(OnlineError.None));
            Assert.That(hostLobby.Snapshot.Round, Is.EqualTo(expectedRound));
            Assert.That(hostLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Loading));

            deadline = Time.realtimeSinceStartup + 7f;
            while ((!clientRound.IsRoundActive || clientLobby.Snapshot?.Phase != OnlinePhase.Racing) &&
                   Time.realtimeSinceStartup < deadline)
            {
                TickLobbies();
                yield return null;
            }
            Assert.That(hostRound.IsHostRound && clientRound.IsRoundActive, Is.True);
            Assert.That(clientLobby.Snapshot.Phase, Is.EqualTo(OnlinePhase.Racing));
            Assert.That(clientLobby.Snapshot.Round, Is.EqualTo(expectedRound));
            AssertStableOwnership(hostLobby.Snapshot, hostId, clientId, expectedBots);
            AssertStableOwnership(clientLobby.Snapshot, hostId, clientId, expectedBots);
        }

        private static bool Ready(LobbySnapshot snapshot, uint racerId)
        {
            if (snapshot?.Racers == null) return false;
            foreach (LobbyRacer racer in snapshot.Racers)
                if (racer.Id == racerId) return racer.Ready;
            return false;
        }

        private void AssertStableOwnership(LobbySnapshot snapshot, uint hostId, uint clientId, int expectedBots = 0)
        {
            Assert.That(snapshot.Racers, Has.Length.EqualTo(2 + expectedBots));
            LobbyRacer[] humans = snapshot.Racers.Where(racer => !racer.Bot).ToArray();
            Assert.That(humans, Has.Length.EqualTo(2));
            Assert.That(humans[0].Id, Is.EqualTo(hostId));
            Assert.That(humans[0].Peer, Is.EqualTo(hostLobby.LocalPeer));
            Assert.That(humans[0].Slot, Is.Zero);
            Assert.That(humans[1].Id, Is.EqualTo(clientId));
            Assert.That(humans[1].Peer, Is.EqualTo(clientLobby.LocalPeer));
            Assert.That(humans[1].Slot, Is.Zero);
        }

        private static bool HasStatus(OnlineRaceHud hud, uint racerId, string part) =>
            hud != null && hud.TryGetLocalStatus(racerId, out string status) && status.Contains(part);

        private void TickLobbies()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            hostLobby?.Tick(now);
            clientLobby?.Tick(now);
        }

        [UnityTearDown]
        public IEnumerator CleanupPeers()
        {
            hostRound?.AbortRound();
            clientRound?.AbortRound();
            hostLobby?.Dispose();
            clientLobby?.Dispose();
            if (clientNetwork != null && clientNetwork.IsListening) clientNetwork.Shutdown();
            float deadline = Time.realtimeSinceStartup + 3f;
            while (clientNetwork != null && clientNetwork.IsListening && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (hostNetwork != null && hostNetwork.IsListening) hostNetwork.Shutdown();
            deadline = Time.realtimeSinceStartup + 3f;
            while (hostNetwork != null && hostNetwork.IsListening && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (clientRoot != null) Object.Destroy(clientRoot);
            if (hostRoot != null) Object.Destroy(hostRoot);
            yield return null;
        }
    }
}
