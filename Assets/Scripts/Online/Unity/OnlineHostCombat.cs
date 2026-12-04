using System;
using System.Collections.Generic;
using Core;
using ReReVolt.Online.Contracts;
using UnityEngine;
using Vehicle;
using Weapons;

namespace ReReVolt.Online.Unity
{
    /// <summary>Round-scoped host combat simulation. Clients submit Fire edges, never hits or modifiers.</summary>
    public sealed class OnlineHostCombat
    {
        private const int MaximumLiveWeapons = 16;

        private sealed class Racer
        {
            internal uint Id;
            internal VehicleController Vehicle;
            internal Rigidbody Body;
            internal RacerState Progress;
            internal double ImpactUntil, OilUntil, SpinnerSlipUntil, SafeUntil;
            internal Action<Vector3, Vector3> WallGrind;
        }

        private sealed class LiveWeapon
        {
            internal uint Id;
            internal uint ShooterId;
            internal WeaponKind Kind;
            internal Vector3 Position, Direction;
            internal float Age;
            internal TrackProjectileFlight Flight;
            internal UtilityCombatWeapon Utility;
        }

        private readonly OnlineCombatInventoryAuthority inventory;
        private readonly RaceManager race;
        private readonly LayerMask drivableMask;
        private readonly List<Racer> racers = new List<Racer>(4);
        private readonly List<LiveWeapon> weapons = new List<LiveWeapon>(MaximumLiveWeapons);
        private readonly List<DrivingCombatEvent> events = new List<DrivingCombatEvent>(16);
        private readonly Collider[] overlaps = new Collider[32];
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private uint nextWeaponId, nextEventId;

        public double SimulationTime { get; private set; }
        public int LiveCount => weapons.Count;
        public int HitCount { get; private set; }

        public OnlineHostCombat(OnlineCombatInventoryAuthority hostInventory, RaceManager hostRace, LayerMask groundMask)
        {
            inventory = hostInventory ?? throw new ArgumentNullException(nameof(hostInventory));
            race = hostRace ?? throw new ArgumentNullException(nameof(hostRace));
            drivableMask = groundMask;
        }

        public void Register(uint id, VehicleController vehicle, Rigidbody body, RacerState progress)
        {
            if (vehicle == null || body == null || progress == null) throw new ArgumentNullException();
            for (int i = 0; i < racers.Count; i++)
                if (racers[i].Id == id) throw new ArgumentException("Racer ID already registered.", nameof(id));
            var racer = new Racer { Id = id, Vehicle = vehicle, Body = body, Progress = progress };
            racer.WallGrind = (point, _) => RecordWallGrind(racer, point);
            vehicle.WallGrindObserved += racer.WallGrind;
            racers.Add(racer);
        }

        public bool TryFire(uint shooterId)
        {
            if (!CanSimulate || weapons.Count >= MaximumLiveWeapons || !inventory.CanFire(shooterId, race.ElapsedTime))
                return false;
            Racer shooter = Find(shooterId);
            if (shooter == null || shooter.Progress.IsFinished || shooter.Vehicle == null ||
                !shooter.Vehicle.isActiveAndEnabled) return false;
            WeaponKind kind = inventory.HeldWeapon(shooterId);
            if (WeaponCatalog.AttachesToCar(kind))
                foreach (LiveWeapon active in weapons)
                    if (active.Kind == kind && active.ShooterId == shooterId) return false;

            if (!CombatWeaponPlacement.TryPrepare(shooter.Vehicle, kind, drivableMask, out CombatWeaponLaunch launch) ||
                !inventory.TryFire(shooterId, race.ElapsedTime, out kind)) return false;
            weapons.Add(new LiveWeapon
            {
                Id = ++nextWeaponId, ShooterId = shooterId, Kind = kind,
                Position = launch.Position, Direction = launch.Direction, Flight = launch.Flight, Utility = launch.Utility
            });
            launch.Utility?.SetActive(true);
            return true;
        }

        public DrivingWeaponState[] CaptureWeapons()
        {
            var result = new DrivingWeaponState[weapons.Count];
            for (int i = 0; i < weapons.Count; i++)
            {
                LiveWeapon weapon = weapons[i];
                result[i] = new DrivingWeaponState
                {
                    Id = weapon.Id, ShooterId = weapon.ShooterId, Kind = weapon.Kind,
                    Position = new WorldVector(weapon.Position.x, weapon.Position.y, weapon.Position.z),
                    Direction = new WorldVector(weapon.Direction.x, weapon.Direction.y, weapon.Direction.z),
                    Age = weapon.Age
                };
            }
            return result;
        }

        public DrivingCombatEvent[] CaptureEvents() => events.ToArray();

        public void Step(float delta)
        {
            if (!CanSimulate || delta <= 0f) return;
            SimulationTime += delta;
            for (int i = weapons.Count - 1; i >= 0; i--)
                if (!StepWeapon(weapons[i], delta)) RemoveWeapon(i);
            for (int i = 0; i < racers.Count; i++) ApplyModifiers(racers[i]);
        }

        public void Recover(uint racerId)
        {
            Racer racer = Find(racerId);
            if (racer == null) return;
            racer.ImpactUntil = racer.OilUntil = racer.SpinnerSlipUntil = 0;
            racer.SafeUntil = SimulationTime + CombatTuning.RecoveryGrace;
            if (racer.Vehicle != null) racer.Vehicle.ClearCombatModifiers();
            for (int i = weapons.Count - 1; i >= 0; i--)
                if (weapons[i].ShooterId == racerId && weapons[i].Utility?.IsAttachment == true) RemoveWeapon(i);
        }

        public void Finish(uint racerId)
        {
            Racer racer = Find(racerId);
            if (racer == null) return;
            racer.ImpactUntil = racer.OilUntil = racer.SpinnerSlipUntil = racer.SafeUntil = 0;
            if (racer.Vehicle != null) racer.Vehicle.ClearCombatModifiers();
            for (int i = weapons.Count - 1; i >= 0; i--)
                if (weapons[i].ShooterId == racerId) RemoveWeapon(i);
            inventory.ClearRacer(racerId);
        }

        public void Clear()
        {
            for (int i = 0; i < racers.Count; i++)
            {
                Racer racer = racers[i];
                if (racer.Vehicle == null) continue;
                racer.Vehicle.WallGrindObserved -= racer.WallGrind;
                racer.Vehicle.ClearCombatModifiers();
            }
            racers.Clear();
            for (int i = weapons.Count - 1; i >= 0; i--) RemoveWeapon(i);
            SimulationTime = 0;
            HitCount = 0;
            nextWeaponId = nextEventId = 0;
            events.Clear();
        }

        private void RemoveWeapon(int index)
        {
            weapons[index].Utility?.SetActive(false);
            weapons.RemoveAt(index);
        }

        private bool StepWeapon(LiveWeapon weapon, float delta)
        {
            if (weapon.Utility != null)
            {
                if (!weapon.Utility.Step(delta)) return false;
                weapon.Position = weapon.Utility.Position;
                weapon.Direction = weapon.Utility.Direction;
                weapon.Age = weapon.Utility.Age;
                return StepUtility(weapon);
            }

            if (weapon.Flight == null)
            {
                weapon.Age += delta;
                return weapon.Age < CombatTuning.OilLifetime && StepOil(weapon);
            }

            bool flying = weapon.Flight.Step(delta, overlaps, hits, out Collider contact, out Vector3 point);
            weapon.Position = weapon.Flight.Position;
            weapon.Direction = weapon.Flight.Direction;
            weapon.Age = weapon.Flight.Age;
            if (flying && contact == null) return true;

            Racer target = contact != null ? Find(contact.attachedRigidbody) : null;
            bool accepted = target != null && TryHit(weapon, target);
            DrivingCombatEventKind kind = contact == null ? DrivingCombatEventKind.FuseExpired :
                accepted ? DrivingCombatEventKind.Hit : DrivingCombatEventKind.WorldImpact;
            Record(weapon, accepted ? target.Id : 0, point, kind);
            return flying;
        }

        private bool StepUtility(LiveWeapon weapon)
        {
            int count = weapon.Utility.QueryContacts(overlaps);
            if (count == 0 || count == overlaps.Length) return true;
            foreach (Racer racer in racers)
                for (int i = 0; i < count; i++)
                {
                    Collider contact = overlaps[i];
                    if (contact == null || contact.attachedRigidbody != racer.Body || !CanHit(racer) ||
                        !weapon.Utility.TryBump(contact)) continue;
                    HitCount++;
                    Record(weapon, racer.Id, contact.ClosestPoint(weapon.Position), DrivingCombatEventKind.Hit);
                    if (weapon.Utility.ConsumesOnHit) return false;
                    break;
                }
            return true;
        }

        private bool StepOil(LiveWeapon weapon)
        {
            if (weapon.Age < CombatTuning.OilArmingDelay) return true;
            Vector3 center = weapon.Position + weapon.Direction * .35f;
            int count = Physics.OverlapBoxNonAlloc(center, new Vector3(CombatTuning.OilRadius, .5f, CombatTuning.OilRadius), overlaps,
                CombatWeaponPlacement.OilRotation(weapon.Direction), ~0, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return false;
            // Locked roster order gives simultaneous entrants a stable resolution order.
            for (int racerIndex = 0; racerIndex < racers.Count; racerIndex++)
            {
                Racer target = racers[racerIndex];
                if (target.Id == weapon.ShooterId && weapon.Age < CombatTuning.OilShooterGrace) continue;
                for (int i = 0; i < count; i++)
                {
                    Collider collider = overlaps[i];
                    if (collider == null || collider.attachedRigidbody != target.Body) continue;
                    Vector3 nearest = collider.ClosestPoint(center);
                    if (Vector3.ProjectOnPlane(nearest - weapon.Position, weapon.Direction).sqrMagnitude > CombatTuning.OilRadius * CombatTuning.OilRadius)
                        continue;
                    if (TryHit(weapon, target))
                    {
                        Record(weapon, target.Id, nearest, DrivingCombatEventKind.Hit);
                        return false;
                    }
                }
            }
            return true;
        }

        private void Record(LiveWeapon weapon, uint targetId, Vector3 point, DrivingCombatEventKind kind)
        {
            if (events.Count == 16) events.RemoveAt(0);
            events.Add(new DrivingCombatEvent { Id = ++nextEventId, WeaponId = weapon.Id,
                ShooterId = weapon.ShooterId, TargetId = targetId, Weapon = weapon.Kind,
                Kind = kind, Position = new WorldVector(point.x, point.y, point.z) });
        }

        private void RecordWallGrind(Racer racer, Vector3 point)
        {
            if (!CanSimulate || racer.Progress.IsFinished) return;
            if (events.Count == 16)
            {
                int oldestGrind = events.FindIndex(effect => effect.Kind == DrivingCombatEventKind.WallGrind);
                events.RemoveAt(Math.Max(0, oldestGrind));
            }
            events.Add(new DrivingCombatEvent { Id = ++nextEventId, ShooterId = racer.Id,
                Kind = DrivingCombatEventKind.WallGrind, Position = new WorldVector(point.x, point.y, point.z) });
        }

        private bool CanHit(Racer target) => !target.Progress.IsFinished && target.Vehicle != null &&
            target.Vehicle.isActiveAndEnabled && SimulationTime >= target.SafeUntil;

        private bool TryHit(LiveWeapon weapon, Racer target)
        {
            if (!CanHit(target)) return false;
            if (weapon.Kind == WeaponKind.Bolt)
            {
                target.ImpactUntil = SimulationTime + BoltImpactResponse.DisruptionSeconds;
                target.Body.linearVelocity = BoltImpactResponse.VelocityAfterHit(
                    target.Body.linearVelocity, BoltImpactResponse.MaximumSpeedLoss);
            }
            else if (weapon.Kind == WeaponKind.Spinner)
            {
                if (!weapon.Flight.TryBump(target.Body)) return false;
                target.SpinnerSlipUntil = SimulationTime + CombatTuning.SpinnerGripDuration;
            }
            else target.OilUntil = SimulationTime + CombatTuning.OilDuration;
            ApplyModifiers(target);
            HitCount++;
            return true;
        }

        private void ApplyModifiers(Racer racer)
        {
            if (racer.Vehicle == null) return;
            bool oil = SimulationTime < racer.OilUntil;
            bool impact = SimulationTime < racer.ImpactUntil;
            bool spinnerSlip = SimulationTime < racer.SpinnerSlipUntil;
            float grip = Mathf.Min(oil ? CombatTuning.OilGripMultiplier : 1f,
                spinnerSlip ? CombatTuning.SpinnerGripMultiplier : 1f);
            racer.Vehicle.SetCombatModifiers(grip,
                impact ? BoltImpactResponse.MotorMultiplier : oil ? CombatTuning.OilMotorMultiplier : 1f,
                Mathf.Min(impact ? CombatTuning.BoltSteeringMultiplier : 1f, oil ? CombatTuning.OilSteeringMultiplier : 1f));
        }

        private Racer Find(uint id)
        {
            for (int i = 0; i < racers.Count; i++) if (racers[i].Id == id) return racers[i];
            return null;
        }
        private Racer Find(Rigidbody body)
        {
            if (body == null) return null;
            for (int i = 0; i < racers.Count; i++) if (racers[i].Body == body) return racers[i];
            return null;
        }
        private bool CanSimulate => race != null && race.RaceRunning && Time.timeScale > 0f;
    }
}
