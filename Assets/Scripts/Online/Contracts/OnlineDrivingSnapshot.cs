using System;
using System.Collections.Generic;
using Weapons;

namespace ReReVolt.Online.Contracts
{
    [Serializable]
    public struct WorldVector
    {
        public float X, Y, Z;
        public WorldVector(float x, float y, float z) { X = x; Y = y; Z = z; }
        public bool IsFinite => Finite(X) && Finite(Y) && Finite(Z);
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    [Serializable]
    public struct WorldRotation
    {
        public float X, Y, Z, W;
        public bool IsValid
        {
            get
            {
                if (!WorldVector.Finite(X) || !WorldVector.Finite(Y) || !WorldVector.Finite(Z) || !WorldVector.Finite(W)) return false;
                double squared = (double)X * X + (double)Y * Y + (double)Z * Z + (double)W * W;
                return Math.Abs(squared - 1) <= .02;
            }
        }
    }

    public enum DrivingPhase { Countdown, Racing, Results }
    public enum SnapshotError { None, WrongEpoch, WrongRound, WrongTrack, Stale, InvalidState, InvalidRoster }

    [Serializable]
    public struct DrivingRacerState
    {
        public const float MaximumSpeedKph = 320f;
        public const float MaximumEngineRpm = 9000f;
        public uint RacerId;
        public WorldVector Position, Velocity, AngularVelocity;
        public WorldRotation Rotation;
        // Host measured, bounded display telemetry. Never used for client simulation.
        public float SpeedKph, EngineRpm, LapElapsed;
        // Rear contact depth below the car, in millimeters. Zero means no active tire scrub.
        public int TireScrubDepth;
        public int CompletedLaps, NextCheckpoint, PositionInRace, FinishPosition;
        public float FinishTime;
        // Four lap bits and 28 centisecond bits keep the full combat snapshot within its wire budget.
        private const uint SplitTimeMask = (1u << 28) - 1u;
        public uint Split;
        public int TimingSplitLap => (int)(Split >> 28);
        public int TimingSplitCentiseconds => (int)(Split & SplitTimeMask);
        public float TimingSplitSeconds => TimingSplitCentiseconds / 100f;

        public static uint PackTimingSplit(int lap, float seconds) => lap == 0 ? 0u :
            ((uint)lap << 28) | (uint)Math.Min(SplitTimeMask, Math.Round(seconds * 100d));
        public ulong AcknowledgedInput;
        public uint RecoveryRevision;
        public WeaponKind HeldWeapon;
    }

    [Serializable]
    public struct DrivingPickupState
    {
        public int Index;
        public bool Available;
    }

    [Serializable]
    public struct DrivingWeaponState
    {
        public uint Id, ShooterId;
        public WeaponKind Kind;
        public WorldVector Position, Direction;
        public float Age;
    }

    public enum DrivingCombatEventKind { Hit, WorldImpact, WallGrind, FuseExpired }

    [Serializable]
    public struct DrivingCombatEvent
    {
        public uint Id, WeaponId, ShooterId, TargetId;
        public WeaponKind Weapon;
        public DrivingCombatEventKind Kind;
        public WorldVector Position;
    }

    /// <summary>Host repair state for racers, pickups and the bounded live-weapon set.</summary>
    [Serializable]
    public sealed class DrivingWorldSnapshot
    {
        public const int MaximumSlalomPoles = 64;
        public const int MaximumFoamBlocks = 24;
        public const int FoamBlockPoseSize = 4;
        public const int MaximumFoamBlockOffsetCm = 1000000;
        public const int MaximumTeeterBridges = 64;
        public const int MaximumTeeterAngleTenths = 70;
        public ulong Epoch, Sequence, Tick;
        public uint Round;
        public string TrackId;
        public DrivingPhase Phase;
        public int Countdown;
        public float Elapsed;
        public DrivingRacerState[] Racers;
        public DrivingPickupState[] Pickups;
        public DrivingWeaponState[] Weapons;
        public DrivingCombatEvent[] CombatEvents;
        public int[] SlalomPoleBends;
        // Each block contributes three position offsets in centimeters and three angles packed into one integer.
        public int[] FoamBlockPoses;
        public int[] TeeterAngles;
    }

    /// <summary>Client-side, package-free snapshot validation. No vehicle or race authority is granted.</summary>
    public sealed class OnlineDrivingSnapshotReceiver
    {
        private readonly ulong epoch;
        private readonly uint round;
        private readonly string track;
        private readonly int laps, checkpoints, pickupCount;
        private readonly HashSet<uint> racers = new HashSet<uint>();
        private readonly HashSet<uint> humans = new HashSet<uint>();
        private DrivingWorldSnapshot latest;

        public OnlineDrivingSnapshotReceiver(LobbySnapshot lobby, int totalLaps, int checkpointCount, int pickupCount = 4)
        {
            if (lobby == null || lobby.Epoch == 0 || lobby.Round == 0 || string.IsNullOrEmpty(lobby.TrackId) ||
                (lobby.Phase == OnlinePhase.Lobby || lobby.Phase == OnlinePhase.Loading) ||
                lobby.Racers == null || lobby.Racers.Length < 1 || lobby.Racers.Length > 4 || totalLaps < 1 || checkpointCount < 1 || pickupCount < 0)
                throw new ArgumentException("A locked race roster and valid track rules are required.");
            foreach (var racer in lobby.Racers)
            {
                if (racer == null || racer.Id == 0 || !racers.Add(racer.Id)) throw new ArgumentException("Invalid racer roster.");
                if (!racer.Bot) humans.Add(racer.Id);
            }
            epoch = lobby.Epoch; round = lobby.Round; track = lobby.TrackId;
            laps = totalLaps; checkpoints = checkpointCount; this.pickupCount = pickupCount;
        }

        // Defensive copies prevent caller mutation from changing the ordering/repair baseline.
        public DrivingWorldSnapshot Latest => latest == null ? null : Copy(latest);

        public SnapshotError Accept(DrivingWorldSnapshot candidate)
        {
            if (candidate == null) return SnapshotError.InvalidState;
            if (candidate.Epoch != epoch) return SnapshotError.WrongEpoch;
            if (candidate.Round != round) return SnapshotError.WrongRound;
            if (!string.Equals(candidate.TrackId, track, StringComparison.Ordinal)) return SnapshotError.WrongTrack;
            if (candidate.Sequence == 0 || (latest != null && (candidate.Sequence <= latest.Sequence || candidate.Tick < latest.Tick)))
                return SnapshotError.Stale;
            if (!Enum.IsDefined(typeof(DrivingPhase), candidate.Phase) || !WorldVector.Finite(candidate.Elapsed) || candidate.Elapsed < 0 ||
                candidate.Countdown < 0 || candidate.Countdown > 3 || (candidate.Phase != DrivingPhase.Countdown && candidate.Countdown != 0) ||
                (latest != null && (candidate.Elapsed < latest.Elapsed || (int)candidate.Phase < (int)latest.Phase)))
                return SnapshotError.InvalidState;
            if (candidate.Racers == null || candidate.Racers.Length != racers.Count) return SnapshotError.InvalidRoster;
            if (candidate.Pickups == null || candidate.Pickups.Length != pickupCount ||
                candidate.Weapons == null || candidate.Weapons.Length > 16 ||
                candidate.CombatEvents == null || candidate.CombatEvents.Length > 16) return SnapshotError.InvalidState;
            if (candidate.SlalomPoleBends != null)
            {
                if (candidate.SlalomPoleBends.Length > DrivingWorldSnapshot.MaximumSlalomPoles)
                    return SnapshotError.InvalidState;
                foreach (int bend in candidate.SlalomPoleBends)
                    if (bend < 0 || bend > ushort.MaxValue) return SnapshotError.InvalidState;
            }
            if (candidate.TeeterAngles != null)
            {
                if (candidate.TeeterAngles.Length > DrivingWorldSnapshot.MaximumTeeterBridges)
                    return SnapshotError.InvalidState;
                foreach (int tilt in candidate.TeeterAngles)
                    if (tilt < -DrivingWorldSnapshot.MaximumTeeterAngleTenths ||
                        tilt > DrivingWorldSnapshot.MaximumTeeterAngleTenths) return SnapshotError.InvalidState;
            }
            if (candidate.FoamBlockPoses != null)
            {
                int[] poses = candidate.FoamBlockPoses;
                int size = DrivingWorldSnapshot.FoamBlockPoseSize;
                if (poses.Length > DrivingWorldSnapshot.MaximumFoamBlocks * size || poses.Length % size != 0)
                    return SnapshotError.InvalidState;
                for (int i = 0; i < poses.Length; i++)
                {
                    if (i % size == size - 1)
                    {
                        if (poses[i] < 0 || poses[i] > 0xffffff) return SnapshotError.InvalidState;
                    }
                    else if (poses[i] < -DrivingWorldSnapshot.MaximumFoamBlockOffsetCm ||
                        poses[i] > DrivingWorldSnapshot.MaximumFoamBlockOffsetCm) return SnapshotError.InvalidState;
                }
            }
            for (int i = 0; i < candidate.Pickups.Length; i++)
            {
                DrivingPickupState pickup = candidate.Pickups[i];
                if (pickup.Index != i || (candidate.Phase != DrivingPhase.Racing && pickup.Available)) return SnapshotError.InvalidState;
            }
            var weaponIds = new HashSet<uint>();
            foreach (DrivingWeaponState weapon in candidate.Weapons)
            {
                if (candidate.Phase != DrivingPhase.Racing || weapon.Id == 0 || !weaponIds.Add(weapon.Id) ||
                    !humans.Contains(weapon.ShooterId) ||
                    !CombatTuning.IsPickup(weapon.Kind) ||
                    !weapon.Position.IsFinite || !weapon.Direction.IsFinite || !WorldVector.Finite(weapon.Age) ||
                    weapon.Age < 0 || weapon.Age >= CombatTuning.LifetimeFor(weapon.Kind))
                    return SnapshotError.InvalidState;
                double directionLength = (double)weapon.Direction.X * weapon.Direction.X +
                    (double)weapon.Direction.Y * weapon.Direction.Y + (double)weapon.Direction.Z * weapon.Direction.Z;
                if (Math.Abs(directionLength - 1) > .03) return SnapshotError.InvalidState;
            }
            uint previousEventId = 0;
            foreach (DrivingCombatEvent effect in candidate.CombatEvents)
            {
                if (candidate.Phase != DrivingPhase.Racing || effect.Id <= previousEventId || !effect.Position.IsFinite)
                    return SnapshotError.InvalidState;
                if (effect.Kind == DrivingCombatEventKind.WallGrind)
                {
                    if (effect.WeaponId != 0 || effect.Weapon != WeaponKind.None ||
                        effect.TargetId != 0 || !racers.Contains(effect.ShooterId))
                        return SnapshotError.InvalidState;
                }
                else if (effect.WeaponId == 0 ||
                    !humans.Contains(effect.ShooterId) ||
                    !CombatTuning.IsPickup(effect.Weapon) ||
                    (effect.Kind != DrivingCombatEventKind.Hit && effect.Kind != DrivingCombatEventKind.WorldImpact &&
                     effect.Kind != DrivingCombatEventKind.FuseExpired) ||
                    (effect.Kind == DrivingCombatEventKind.FuseExpired &&
                     WeaponCatalog.Get(effect.Weapon).Deployment != WeaponDeployment.Projectile) ||
                    effect.Weapon == WeaponKind.BatteryPack ||
                    (effect.Kind == DrivingCombatEventKind.Hit ? !racers.Contains(effect.TargetId) : effect.TargetId != 0))
                    return SnapshotError.InvalidState;
                previousEventId = effect.Id;
            }
            if (latest?.CombatEvents != null && latest.CombatEvents.Length > 0 &&
                candidate.Phase == DrivingPhase.Racing &&
                (candidate.CombatEvents.Length == 0 ||
                 candidate.CombatEvents[candidate.CombatEvents.Length - 1].Id <
                 latest.CombatEvents[latest.CombatEvents.Length - 1].Id))
                return SnapshotError.InvalidState;
            var seen = new HashSet<uint>();
            var positions = new HashSet<int>();
            var finishes = new HashSet<int>();
            foreach (var racer in candidate.Racers)
            {
                if (!racers.Contains(racer.RacerId) || !seen.Add(racer.RacerId)) return SnapshotError.InvalidRoster;
                if (!racer.Position.IsFinite || !racer.Velocity.IsFinite || !racer.AngularVelocity.IsFinite || !racer.Rotation.IsValid ||
                    !WorldVector.Finite(racer.SpeedKph) || racer.SpeedKph < 0 || racer.SpeedKph > DrivingRacerState.MaximumSpeedKph ||
                    !WorldVector.Finite(racer.EngineRpm) || racer.EngineRpm < 0 || racer.EngineRpm > DrivingRacerState.MaximumEngineRpm ||
                    racer.TireScrubDepth < 0 || racer.TireScrubDepth > 2000 ||
                    !WorldVector.Finite(racer.LapElapsed) || racer.LapElapsed < 0 || racer.LapElapsed > candidate.Elapsed ||
                    (racer.HeldWeapon != WeaponKind.None && !CombatTuning.IsPickup(racer.HeldWeapon)) ||
                    racer.CompletedLaps < 0 || racer.CompletedLaps > laps || racer.NextCheckpoint < 0 || racer.NextCheckpoint >= checkpoints ||
                    racer.PositionInRace < 1 || racer.PositionInRace > racers.Count || !positions.Add(racer.PositionInRace) ||
                    racer.FinishPosition < 0 || racer.FinishPosition > racers.Count || !WorldVector.Finite(racer.FinishTime))
                    return SnapshotError.InvalidState;
                int currentLap = Math.Min(laps, racer.CompletedLaps + 1);
                if (racer.TimingSplitLap < 0 || racer.TimingSplitLap > currentLap ||
                    (racer.TimingSplitLap == 0 ? racer.Split != 0 :
                        racer.TimingSplitCentiseconds > Math.Round(candidate.Elapsed * 100d)) ||
                    (racer.TimingSplitLap == currentLap &&
                        racer.TimingSplitCentiseconds > Math.Round(racer.LapElapsed * 100d)))
                    return SnapshotError.InvalidState;
                if (racer.FinishPosition > 0)
                {
                    if (racer.PositionInRace != racer.FinishPosition || racer.CompletedLaps != laps || racer.NextCheckpoint != 0 || racer.FinishTime < 0 || racer.FinishTime > candidate.Elapsed ||
                        racer.LapElapsed > racer.FinishTime ||
                        !finishes.Add(racer.FinishPosition)) return SnapshotError.InvalidState;
                }
                else if (racer.CompletedLaps >= laps || racer.FinishTime != -1 || candidate.Phase == DrivingPhase.Results)
                    return SnapshotError.InvalidState;
                if (candidate.Phase == DrivingPhase.Countdown &&
                    (racer.CompletedLaps != 0 || racer.NextCheckpoint != 0 || racer.FinishPosition != 0 || racer.LapElapsed != 0 ||
                     racer.TimingSplitLap != 0 || racer.HeldWeapon != WeaponKind.None)) return SnapshotError.InvalidState;
                if (latest != null)
                    foreach (var previous in latest.Racers)
                    {
                        if (previous.RacerId != racer.RacerId) continue;
                        if (racer.AcknowledgedInput < previous.AcknowledgedInput || racer.RecoveryRevision < previous.RecoveryRevision ||
                            racer.CompletedLaps < previous.CompletedLaps || racer.TimingSplitLap < previous.TimingSplitLap ||
                            (racer.TimingSplitLap == previous.TimingSplitLap && racer.Split != previous.Split) ||
                            (racer.CompletedLaps == previous.CompletedLaps &&
                                (racer.NextCheckpoint < previous.NextCheckpoint || racer.LapElapsed < previous.LapElapsed)) ||
                            (previous.FinishPosition > 0 && (racer.FinishPosition != previous.FinishPosition ||
                                racer.FinishTime != previous.FinishTime || racer.LapElapsed != previous.LapElapsed)))
                            return SnapshotError.InvalidState;
                    }
            }
            for (int i = 1; i <= finishes.Count; i++) if (!finishes.Contains(i)) return SnapshotError.InvalidState;
            latest = Copy(candidate);
            return SnapshotError.None;
        }

        private static DrivingWorldSnapshot Copy(DrivingWorldSnapshot value) => new DrivingWorldSnapshot
        {
            Epoch = value.Epoch, Sequence = value.Sequence, Tick = value.Tick, Round = value.Round,
            TrackId = value.TrackId, Phase = value.Phase, Countdown = value.Countdown, Elapsed = value.Elapsed,
            Racers = (DrivingRacerState[])value.Racers.Clone(),
            Pickups = (DrivingPickupState[])value.Pickups.Clone(), Weapons = (DrivingWeaponState[])value.Weapons.Clone(),
            CombatEvents = (DrivingCombatEvent[])value.CombatEvents.Clone(),
            SlalomPoleBends = value.SlalomPoleBends == null ? null : (int[])value.SlalomPoleBends.Clone(),
            FoamBlockPoses = value.FoamBlockPoses == null ? null : (int[])value.FoamBlockPoses.Clone(),
            TeeterAngles = value.TeeterAngles == null ? null : (int[])value.TeeterAngles.Clone()
        };
    }
}
