using System;
using NUnit.Framework;
using ReReVolt.Online.Contracts;
using Weapons;

namespace ReReVolt.Tests.Online
{
    public sealed class OnlineDrivingSnapshotTests
    {
        private OnlineLobbyAuthority authority;
        private OnlineDrivingSnapshotReceiver receiver;
        private uint human, bot;
        [SetUp] public void SetUp()
        {
            authority = new OnlineLobbyAuthority("host", 12, new[] { "a" }, "a");
            Apply(new LobbyCommand { Action = LobbyAction.SetBots, BotCount = 1 });
            var roster = authority.Snapshot(); human = roster.Racers[0].Id; bot = roster.Racers[1].Id;
            Apply(new LobbyCommand { Action = LobbyAction.SetReady, RacerId = human, Ready = true });
            Apply(new LobbyCommand { Action = LobbyAction.Start });
            receiver = new OnlineDrivingSnapshotReceiver(authority.Snapshot(), 3, 8);
        }
        private void Apply(LobbyCommand command)
        {
            command.Epoch = authority.Epoch; command.Revision = authority.Revision;
            Assert.That(authority.Apply("host", command, true), Is.EqualTo(OnlineError.None));
        }
        private DrivingWorldSnapshot Snapshot(ulong sequence = 1)
        {
            return new DrivingWorldSnapshot
            {
                Epoch = 12, Round = authority.Round, Sequence = sequence, Tick = sequence,
                TrackId = "a", Phase = DrivingPhase.Racing, Elapsed = 10,
                Racers = new[] {
                    new DrivingRacerState { RacerId = human, PositionInRace = 1, FinishTime = -1, Rotation = new WorldRotation { W = 1 } },
                    new DrivingRacerState { RacerId = bot, PositionInRace = 2, FinishTime = -1, Rotation = new WorldRotation { W = 1 } }
                },
                Pickups = new[] {
                    new DrivingPickupState { Index = 0, Available = true },
                    new DrivingPickupState { Index = 1, Available = true },
                    new DrivingPickupState { Index = 2, Available = true },
                    new DrivingPickupState { Index = 3, Available = true }
                },
                Weapons = Array.Empty<DrivingWeaponState>(),
                CombatEvents = Array.Empty<DrivingCombatEvent>()
            };
        }
        [Test] public void AcceptsTrackPickupCountAndRejectsMismatchedSnapshots()
        {
            receiver = new OnlineDrivingSnapshotReceiver(authority.Snapshot(), 3, 8, 13);
            var candidate = Snapshot();
            candidate.Pickups = new DrivingPickupState[13];
            for (int i = 0; i < candidate.Pickups.Length; i++)
                candidate.Pickups[i] = new DrivingPickupState
                    { Index = i, Available = true };
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            candidate = Snapshot(2);
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void ReorderedDroppedAndDuplicateSnapshotsDoNotRollbackState()
        {
            Assert.That(receiver.Accept(Snapshot(1)), Is.EqualTo(SnapshotError.None));
            Assert.That(receiver.Accept(Snapshot(4)), Is.EqualTo(SnapshotError.None));
            Assert.That(receiver.Accept(Snapshot(3)), Is.EqualTo(SnapshotError.Stale));
            Assert.That(receiver.Accept(Snapshot(4)), Is.EqualTo(SnapshotError.Stale));
            var candidate = Snapshot(5); candidate.Tick = 3;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.Stale));
            Assert.That(receiver.Latest.Sequence, Is.EqualTo(4));
        }
        [Test] public void SnapshotInputAndOutputCannotMutateRepairBaseline()
        {
            var candidate = Snapshot();
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            candidate.Racers[0].FinishPosition = 2;
            candidate.Pickups[0].Available = false;
            candidate.Sequence = 500;
            var copy = receiver.Latest; copy.Racers[0].FinishTime = 99; copy.Sequence = 600;
            copy.Pickups[1].Available = false;
            Assert.That(receiver.Latest.Sequence, Is.EqualTo(1));
            Assert.That(receiver.Latest.Racers[0].FinishPosition, Is.Zero);
            Assert.That(receiver.Latest.Racers[0].FinishTime, Is.EqualTo(-1));
            Assert.That(receiver.Latest.Pickups[0].Available, Is.True);
            Assert.That(receiver.Latest.Pickups[1].Available, Is.True);
        }
        [Test] public void RejectsForeignSessionRoundAndTrack()
        {
            var candidate = Snapshot(); candidate.Epoch++;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.WrongEpoch));
            candidate = Snapshot(); candidate.Round++;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.WrongRound));
            candidate = Snapshot(); candidate.TrackId = "b";
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.WrongTrack));
            Assert.That(receiver.Latest, Is.Null);
        }
        [Test] public void RejectsPartialDuplicateAndForeignRacersAtomically()
        {
            var candidate = Snapshot(); candidate.Racers = new[] { candidate.Racers[0] };
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidRoster));
            candidate = Snapshot(); candidate.Racers[1].RacerId = human;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidRoster));
            candidate = Snapshot(); candidate.Racers[1].RacerId = 999;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidRoster));
            Assert.That(receiver.Latest, Is.Null);
        }
        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(float.NegativeInfinity)]
        public void RejectsNonfinitePhysics(float invalid)
        {
            var candidate = Snapshot(); candidate.Racers[0].Position.X = invalid;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].Velocity.Z = invalid;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].AngularVelocity.Y = invalid;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].Rotation.W = invalid;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].EngineRpm = invalid;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].LapElapsed = invalid;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void RejectsEngineTelemetryBeyondVirtualRedline()
        {
            var candidate = Snapshot();
            candidate.Racers[0].EngineRpm = DrivingRacerState.MaximumEngineRpm + 1f;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void RejectsBadRotationProgressAndStandings()
        {
            var candidate = Snapshot(); candidate.Racers[0].Rotation.W = 0;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].NextCheckpoint = 8;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].PositionInRace = 2;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].CompletedLaps = 3;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].HeldWeapon = (WeaponKind)99;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate = Snapshot(); candidate.Racers[0].LapElapsed = candidate.Elapsed + .1f;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void AcceptsHostHeldWeaponButNotInventoryDuringCountdown()
        {
            var candidate = Snapshot(); candidate.Racers[0].HeldWeapon = WeaponKind.Bolt;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            Assert.That(receiver.Latest.Racers[0].HeldWeapon, Is.EqualTo(WeaponKind.Bolt));
            var countdownReceiver = new OnlineDrivingSnapshotReceiver(authority.Snapshot(), 3, 8);
            candidate.Phase = DrivingPhase.Countdown; candidate.Elapsed = 0; candidate.Countdown = 3;
            for (int i = 0; i < candidate.Pickups.Length; i++) candidate.Pickups[i].Available = false;
            Assert.That(countdownReceiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void BoundedCombatRepairStateRejectsForgedWeaponsAndPickups()
        {
            var candidate = Snapshot();
            candidate.Weapons = new[] { new DrivingWeaponState { Id = 1, ShooterId = human,
                Kind = WeaponKind.Bolt, Position = new WorldVector(1, 2, 3),
                Direction = new WorldVector(0, 0, 1), Age = .1f } };
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            candidate.Weapons[0].Age = 50;
            Assert.That(receiver.Latest.Weapons[0].Age, Is.EqualTo(.1f));
            var latest = receiver.Latest; latest.Pickups[0].Available = false;
            Assert.That(receiver.Latest.Pickups[0].Available, Is.True);

            var next = Snapshot(2); next.Weapons = (DrivingWeaponState[])candidate.Weapons.Clone();
            next.Weapons[0].ShooterId = bot;
            Assert.That(receiver.Accept(next), Is.EqualTo(SnapshotError.InvalidState));
            next.Weapons[0].ShooterId = human; next.Weapons[0].Age = .1f;
            next.Weapons[0].Direction.Z = 2;
            Assert.That(receiver.Accept(next), Is.EqualTo(SnapshotError.InvalidState));
            next = Snapshot(2); next.Pickups[2].Index = 1;
            Assert.That(receiver.Accept(next), Is.EqualTo(SnapshotError.InvalidState));
            next = Snapshot(2); next.Phase = DrivingPhase.Countdown;
            Assert.That(receiver.Accept(next), Is.EqualTo(SnapshotError.InvalidState));
            next = Snapshot(2); next.CombatEvents = new[] { new DrivingCombatEvent { Id = 1,
                WeaponId = 1, ShooterId = bot, TargetId = human, Weapon = WeaponKind.Bolt,
                Kind = DrivingCombatEventKind.Hit, Position = new WorldVector(1, 2, 3) } };
            Assert.That(receiver.Accept(next), Is.EqualTo(SnapshotError.InvalidState));
            next.CombatEvents[0].ShooterId = human;
            Assert.That(receiver.Accept(next), Is.EqualTo(SnapshotError.None));
            next.CombatEvents[0].TargetId = 0;
            Assert.That(receiver.Latest.CombatEvents[0].TargetId, Is.EqualTo(human));
            next = Snapshot(3);
            Assert.That(receiver.Accept(next), Is.EqualTo(SnapshotError.InvalidState),
                "A racing snapshot cannot silently erase the bounded event history.");
        }
        [Test] public void AcceptsMissedCheckpointUpdatesAndRecoveryCorrectionsWithoutReversingProgress()
        {
            var candidate = Snapshot(); candidate.Racers[0].NextCheckpoint = 4;
            candidate.Racers[0].LapElapsed = 10f;
            candidate.Racers[0].AcknowledgedInput = 20; candidate.Racers[0].RecoveryRevision = 1;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            candidate = Snapshot(2); candidate.Racers[0].CompletedLaps = 1; candidate.Racers[0].NextCheckpoint = 1;
            candidate.Racers[0].LapElapsed = 1f;
            candidate.Racers[0].AcknowledgedInput = 30; candidate.Racers[0].RecoveryRevision = 2;
            candidate.Racers[0].Position = new WorldVector(-15, .7f, 2);
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            candidate.Sequence++; candidate.Racers[0].AcknowledgedInput = 29;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate.Racers[0].AcknowledgedInput = 30; candidate.Racers[0].RecoveryRevision = 1;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate.Racers[0].RecoveryRevision = 2; candidate.Racers[0].NextCheckpoint = 0;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate.Racers[0].NextCheckpoint = 1; candidate.Racers[0].LapElapsed = .9f;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void ResultsRequireACompleteConsistentFinishOrder()
        {
            var candidate = Snapshot(); candidate.Phase = DrivingPhase.Results;
            for (int i = 0; i < candidate.Pickups.Length; i++) candidate.Pickups[i].Available = false;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            for (int i = 0; i < candidate.Racers.Length; i++)
            {
                candidate.Racers[i].CompletedLaps = 3; candidate.Racers[i].FinishPosition = i + 1;
                candidate.Racers[i].FinishTime = 9 + i;
                candidate.Racers[i].LapElapsed = 4 + i;
            }
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            candidate.Sequence++; candidate.Racers[0].LapElapsed = 4.1f;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
            candidate.Racers[0].LapElapsed = 4f; candidate.Racers[0].FinishTime = 8f;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void CountdownCannotContainRaceProgressOrReappearAfterStart()
        {
            var candidate = Snapshot(); candidate.Phase = DrivingPhase.Countdown; candidate.Countdown = 3;
            candidate.Elapsed = 0;
            for (int i = 0; i < candidate.Pickups.Length; i++) candidate.Pickups[i].Available = false;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.None));
            Assert.That(receiver.Accept(Snapshot(2)), Is.EqualTo(SnapshotError.None));
            candidate.Sequence = 3; candidate.Tick = 3; candidate.Elapsed = 10;
            Assert.That(receiver.Accept(candidate), Is.EqualTo(SnapshotError.InvalidState));
        }
        [Test] public void AbortingCountdownUnlocksRosterAndRequiresRenewedReadiness()
        {
            uint id = authority.Snapshot().Racers[0].Id;
            Assert.That(authority.AbortRound(), Is.True);
            Assert.That(authority.AbortRound(), Is.False);
            Assert.That(authority.Phase, Is.EqualTo(OnlinePhase.Lobby));
            Assert.That(authority.Snapshot().Racers[0].Ready, Is.False);
            Assert.That(authority.Snapshot().Racers[0].Id, Is.EqualTo(id));
            Assert.That(authority.AdmitPeer("friend"), Is.EqualTo(OnlineError.None));
        }
    }
}
