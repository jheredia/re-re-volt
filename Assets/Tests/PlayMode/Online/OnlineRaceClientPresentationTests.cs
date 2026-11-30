using System.Collections;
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
    public sealed class OnlineRaceClientPresentationTests
    {
        private GameObject holder;
        private OnlineRaceClientPresentation presentation;

        [SetUp]
        public void SetUp()
        {
            holder = new GameObject("Online client presentation test");
            presentation = holder.AddComponent<OnlineRaceClientPresentation>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (presentation != null) presentation.Shutdown();
            if (holder != null) Object.Destroy(holder);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AcceptedSnapshotsMoveVisualOnlyProxiesAndCreateOnlyPeerLocalSplitViews()
        {
            LobbySnapshot roster = LockedRoster();
            roster.Racers[0].VehicleFamily = (int)VehicleFamilyId.Buggy;
            roster.Racers[2].VehicleFamily = (int)VehicleFamilyId.Drift;
            presentation.Initialize(roster, "host");
            yield return null; // Primitive collider destruction is deferred by Unity in play mode.

            Assert.That(presentation.ProxyCount, Is.EqualTo(3));
            Assert.That(presentation.LocalCameraCount, Is.EqualTo(2));
            Assert.That(holder.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
            foreach (Collider collider in holder.GetComponentsInChildren<Collider>(true))
                Assert.That(collider.enabled, Is.False, "Client track geometry must never run collision authority.");
            Assert.That(holder.GetComponentsInChildren<WheelCollider>(true), Is.Empty);
            Assert.That(holder.GetComponentsInChildren<VehicleController>(true), Is.Empty);
            Assert.That(holder.GetComponentsInChildren<AudioListener>(true), Is.Empty);

            DrivingWorldSnapshot snapshot = Snapshot(roster);
            presentation.ApplyAcceptedSnapshot(snapshot);
            Assert.That(presentation.TryGetProxy(roster.Racers[0].Id, out Transform first), Is.True);
            Assert.That(first.position, Is.EqualTo(new Vector3(2, .4f, -1)));
            Assert.That(presentation.TryGetProxy(roster.Racers[2].Id, out Transform remote), Is.True);
            Assert.That(remote.position, Is.EqualTo(new Vector3(-4, .5f, 3)));
            Assert.That(first.GetComponent<VehicleFamilyVisual>().FamilyId, Is.EqualTo(VehicleFamilyId.Buggy));
            Assert.That(remote.GetComponent<VehicleFamilyVisual>().FamilyId, Is.EqualTo(VehicleFamilyId.Drift));
            Assert.That(presentation.TryGetLocalCamera(roster.Racers[0].Id, out Camera upper), Is.True);
            Assert.That(presentation.TryGetLocalCamera(roster.Racers[1].Id, out Camera lower), Is.True);
            Assert.That(upper.rect, Is.EqualTo(new Rect(0, .5f, 1, .5f)));
            Assert.That(lower.rect, Is.EqualTo(new Rect(0, 0, 1, .5f)));
            Assert.That(presentation.TryGetLocalCamera(roster.Racers[2].Id, out _), Is.False);

            // Ordinary accepted motion eases only the visual proxy; recovery and
            // large host corrections snap without dragging the chase camera.
            DrivingWorldSnapshot movement = Snapshot(roster);
            movement.Sequence = 2;
            movement.Racers[0].Position = new WorldVector(4, .4f, -1);
            presentation.ApplyAcceptedSnapshot(movement);
            Assert.That(first.position.x, Is.EqualTo(2).Within(.01f));
            yield return new WaitForSecondsRealtime(.16f);
            yield return null;
            Assert.That(first.position.x, Is.EqualTo(4).Within(.01f));

            DrivingWorldSnapshot recovery = Snapshot(roster);
            recovery.Sequence = 3;
            recovery.Racers[0].Position = new WorldVector(20, .4f, 5);
            recovery.Racers[0].RecoveryRevision = 1;
            presentation.ApplyAcceptedSnapshot(recovery);
            Assert.That(first.position, Is.EqualTo(new Vector3(20, .4f, 5)));

            presentation.Shutdown();
            yield return null;
            Assert.That(holder.GetComponentsInChildren<Camera>(true), Is.Empty);
        }

        [UnityTest]
        public IEnumerator AcceptedCombatRepairStateCreatesOnlyColliderlessClientVisuals()
        {
            LobbySnapshot roster = LockedRoster();
            presentation.Initialize(roster, "host");
            var combat = holder.AddComponent<OnlineCombatPresentation>();
            combat.Initialize(presentation.PickupPositions, false);
            DrivingWorldSnapshot snapshot = Snapshot(roster);
            snapshot.Phase = DrivingPhase.Racing;
            snapshot.Countdown = 0;
            snapshot.Pickups[0].Available = true;
            snapshot.Weapons = new[] { new DrivingWeaponState { Id = 1, ShooterId = roster.Racers[0].Id,
                Kind = WeaponKind.Bolt, Position = new WorldVector(-15, 1, 2),
                Direction = new WorldVector(0, 0, 1), Age = .1f } };
            snapshot.CombatEvents = new[] { new DrivingCombatEvent { Id = 1, WeaponId = 1,
                ShooterId = roster.Racers[0].Id, TargetId = roster.Racers[1].Id,
                Weapon = WeaponKind.Bolt, Kind = DrivingCombatEventKind.Hit,
                Position = new WorldVector(-15, 1, 3) } };
            combat.ApplySnapshot(snapshot);
            Assert.That(combat.VisiblePickupCount, Is.EqualTo(1));
            Assert.That(combat.LiveWeaponViewCount, Is.EqualTo(1));
            Assert.That(combat.ActivePulseCount, Is.EqualTo(1));
            combat.ApplySnapshot(snapshot);
            Assert.That(combat.ActivePulseCount, Is.EqualTo(1), "Repair history must not replay an effect twice.");
            yield return null;
            Assert.That(holder.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
            foreach (Collider collider in holder.GetComponentsInChildren<Collider>(true))
                Assert.That(collider.enabled, Is.False);
            snapshot.Pickups[0].Available = false;
            snapshot.Weapons = System.Array.Empty<DrivingWeaponState>();
            combat.ApplySnapshot(snapshot);
            Assert.That(combat.VisiblePickupCount, Is.Zero);
            Assert.That(combat.LiveWeaponViewCount, Is.Zero);
            combat.Shutdown();
        }

        [UnityTest]
        public IEnumerator FinishedLocalRacerFollowsTheLeadingUnfinishedProxyInTheSameViewport()
        {
            LobbySnapshot roster = LockedRoster();
            presentation.Initialize(roster, "host");
            yield return null;
            DrivingWorldSnapshot snapshot = Snapshot(roster);
            snapshot.Phase = DrivingPhase.Racing;
            snapshot.Countdown = 0;
            snapshot.Racers[0].FinishPosition = 1;
            snapshot.Racers[0].PositionInRace = 1;
            snapshot.Racers[1].PositionInRace = 2;
            snapshot.Racers[2].PositionInRace = 3;
            presentation.ApplyAcceptedSnapshot(snapshot);
            Assert.That(presentation.TryGetLocalCamera(roster.Racers[0].Id, out Camera first), Is.True);
            Assert.That(presentation.TryGetLocalCamera(roster.Racers[1].Id, out Camera second), Is.True);
            Assert.That(presentation.TryGetProxy(roster.Racers[1].Id, out Transform secondProxy), Is.True);
            Assert.That(first.GetComponent<ChaseCamera>().FollowTarget, Is.EqualTo(secondProxy));
            Assert.That(second.GetComponent<ChaseCamera>().FollowTarget, Is.EqualTo(secondProxy));
            Assert.That(presentation.LocalCameraCount, Is.EqualTo(2));

            Assert.That(presentation.TryGetProxy(roster.Racers[2].Id, out Transform botProxy), Is.True);
            Assert.That(presentation.TryCycleTarget(roster.Racers[1].Id), Is.False,
                "An unfinished local racer cannot change its chase camera.");
            Assert.That(presentation.TryCycleTarget(roster.Racers[0].Id), Is.True);
            Assert.That(first.GetComponent<ChaseCamera>().FollowTarget, Is.EqualTo(botProxy));
            Assert.That(second.GetComponent<ChaseCamera>().FollowTarget, Is.EqualTo(secondProxy));
            snapshot.Racers[1].FinishPosition = 2;
            presentation.ApplyAcceptedSnapshot(snapshot);
            Assert.That(first.GetComponent<ChaseCamera>().FollowTarget, Is.EqualTo(botProxy));
            Assert.That(second.GetComponent<ChaseCamera>().FollowTarget, Is.EqualTo(botProxy));
            Assert.That(holder.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
        }

        private static LobbySnapshot LockedRoster()
        {
            var authority = new OnlineLobbyAuthority("host", 81,
                new[] { TrackCatalog.Default.Id }, TrackCatalog.Default.Id);
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.AddHuman, Slot = 1 });
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.SetBots, BotCount = 1 });
            foreach (LobbyRacer racer in authority.Snapshot().Racers)
                if (!racer.Bot)
                    Apply(authority, racer.Peer, new LobbyCommand { Action = LobbyAction.SetReady, RacerId = racer.Id, Ready = true });
            Apply(authority, "host", new LobbyCommand { Action = LobbyAction.Start });
            return authority.Snapshot();
        }

        private static void Apply(OnlineLobbyAuthority authority, string peer, LobbyCommand command)
        {
            command.Epoch = authority.Epoch;
            command.Revision = authority.Revision;
            Assert.That(authority.Apply(peer, command, true), Is.EqualTo(OnlineError.None));
        }

        private static DrivingWorldSnapshot Snapshot(LobbySnapshot roster)
        {
            return new DrivingWorldSnapshot
            {
                Epoch = roster.Epoch, Round = roster.Round, Sequence = 1, Tick = 1, TrackId = roster.TrackId,
                Phase = DrivingPhase.Countdown, Countdown = 3, Elapsed = 0,
                Racers = new[]
                {
                    State(roster.Racers[0].Id, new WorldVector(2, .4f, -1)),
                    State(roster.Racers[1].Id, new WorldVector(5, .4f, -2)),
                    State(roster.Racers[2].Id, new WorldVector(-4, .5f, 3))
                },
                Pickups = new[] { new DrivingPickupState { Index = 0 },
                    new DrivingPickupState { Index = 1 },
                    new DrivingPickupState { Index = 2 },
                    new DrivingPickupState { Index = 3 } },
                Weapons = System.Array.Empty<DrivingWeaponState>(),
                CombatEvents = System.Array.Empty<DrivingCombatEvent>()
            };
        }

        private static DrivingRacerState State(uint id, WorldVector position) => new DrivingRacerState
        {
            RacerId = id, Position = position, Rotation = new WorldRotation { W = 1 }, PositionInRace = 1,
            FinishTime = -1
        };
    }
}
