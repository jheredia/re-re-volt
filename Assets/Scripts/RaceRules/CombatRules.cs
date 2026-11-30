using System;

namespace Weapons
{
    public enum WeaponKind { None, Bolt, Oil }

    public static class CombatLabels
    {
        public const string Firework = "FIREWORK";
        public const string Oil = "OIL";

        public static string Name(WeaponKind kind) => kind switch
        {
            WeaponKind.Bolt => Firework,
            WeaponKind.Oil => Oil,
            _ => string.Empty
        };

        public static string ReceivedHit(WeaponKind kind) =>
            kind == WeaponKind.Oil ? "OIL SLIP" : Firework + " HIT";

        public static string LandedHit(WeaponKind kind) => Name(kind) + " HIT!";
    }

    /// <summary>Default tuning shared by solo, split-screen, and the online host.</summary>
    public static class CombatTuning
    {
        public const double FireCooldown = .35;
        public const float PickupRespawn = 5f;
        public const float RecoveryGrace = .75f;

        public const float BoltSpeed = 32f;
        public const float BoltLifetime = 3f;
        public const float BoltRadius = .3f;
        public const float BoltSteeringMultiplier = .5f;

        public const float OilLifetime = 9f;
        public const float OilRadius = 1.35f;
        public const float OilArmingDelay = .6f;
        public const float OilShooterGrace = 1.2f;
        public const float OilDuration = 2.5f;
        public const float OilGripMultiplier = .18f;
        public const float OilMotorMultiplier = .65f;
        public const float OilSteeringMultiplier = .45f;
    }

    /// <summary>One slot and a fire cooldown, driven only by the combat owner's simulation clock.</summary>
    public sealed class CombatInventory
    {
        private double nextFireTime;
        public WeaponKind Held { get; private set; }

        public bool TryCollect(WeaponKind weapon)
        {
            if (Held != WeaponKind.None || (weapon != WeaponKind.Bolt && weapon != WeaponKind.Oil)) return false;
            Held = weapon;
            return true;
        }

        public bool CanFire(double time) => Held != WeaponKind.None && time >= nextFireTime;

        public bool TryFire(double time, double cooldown, out WeaponKind weapon)
        {
            weapon = WeaponKind.None;
            if (!CanFire(time) || double.IsNaN(cooldown) || cooldown < 0) return false;
            weapon = Held;
            Held = WeaponKind.None;
            nextFireTime = time + cooldown;
            return true;
        }

        public void Reset()
        {
            Held = WeaponKind.None;
            nextFireTime = 0;
        }
    }

    /// <summary>A mystery pickup only draws an item when an eligible racer collects it.</summary>
    public sealed class PickupCycle
    {
        private static readonly Random random = new();
        private readonly int index;
        private readonly double cooldown;
        private readonly Func<int, WeaponKind> draw;
        private double availableAt;

        public PickupCycle(int index, double respawnSeconds, Func<int, WeaponKind> draw = null)
        {
            if (index < 0 || double.IsNaN(respawnSeconds) || double.IsInfinity(respawnSeconds) || respawnSeconds <= 0)
                throw new ArgumentOutOfRangeException();
            this.index = index;
            cooldown = respawnSeconds;
            this.draw = draw;
        }

        public bool IsAvailable(double time) => time >= availableAt;

        public bool TryCollect(CombatInventory inventory, double time)
        {
            if (!IsAvailable(time) || inventory == null || inventory.Held != WeaponKind.None) return false;
            WeaponKind item = draw != null ? draw(index) : random.Next(2) == 0 ? WeaponKind.Bolt : WeaponKind.Oil;
            if (!inventory.TryCollect(item)) return false;
            availableAt = time + cooldown;
            return true;
        }

        public void Reset() => availableAt = 0;
    }
}
