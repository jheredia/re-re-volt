using System;
using System.Collections.Generic;

namespace Weapons
{
    public enum WeaponKind { None, Bolt, Oil, Spinner, BatteryPack, PoolNoodle, DecoyBox }

    public enum WeaponDeployment { None, Projectile, Slick, CarAttachment, Decoy }

    public readonly struct WeaponDefinition
    {
        internal WeaponDefinition(WeaponKind kind, string label, string icon, float lifetime, WeaponDeployment deployment)
        {
            Kind = kind;
            Label = label;
            Icon = icon;
            Lifetime = lifetime;
            Deployment = deployment;
        }

        public WeaponKind Kind { get; }
        public string Label { get; }
        public string Icon { get; }
        public float Lifetime { get; }
        public WeaponDeployment Deployment { get; }
    }

    public static class WeaponCatalog
    {
        public static IReadOnlyList<WeaponDefinition> Pickups { get; } = Array.AsReadOnly(new WeaponDefinition[]
        {
            new(WeaponKind.Bolt, CombatLabels.Firework, "FireworkIcon", CombatTuning.BoltLifetime, WeaponDeployment.Projectile),
            new(WeaponKind.Oil, CombatLabels.Oil, "OilCanIcon", CombatTuning.OilLifetime, WeaponDeployment.Slick),
            new(WeaponKind.Spinner, CombatLabels.Spinner, "SpinnerIcon", CombatTuning.SpinnerLifetime, WeaponDeployment.Projectile),
            new(WeaponKind.BatteryPack, "BATTERY PACK", "BatteryIcon", CombatTuning.BatteryDuration, WeaponDeployment.CarAttachment),
            new(WeaponKind.PoolNoodle, "POOL NOODLE", "PoolNoodleIcon", CombatTuning.NoodleDuration, WeaponDeployment.CarAttachment),
            new(WeaponKind.DecoyBox, "DECOY BOX", "DecoyBoxIcon", CombatTuning.DecoyLifetime, WeaponDeployment.Decoy)
        });

        public static WeaponDefinition Get(WeaponKind kind)
        {
            for (int i = 0; i < Pickups.Count; i++)
                if (Pickups[i].Kind == kind) return Pickups[i];
            return default;
        }

        public static bool AttachesToCar(WeaponKind kind) => Get(kind).Deployment == WeaponDeployment.CarAttachment;
    }

    public static class CombatLabels
    {
        public const string Firework = "FIREWORK";
        public const string Oil = "OIL";
        public const string Spinner = "SPINNER";

        public static string Name(WeaponKind kind) => WeaponCatalog.Get(kind).Label ?? string.Empty;

        public static WeaponKind FromName(string name)
        {
            name = name?.Trim();
            foreach (WeaponDefinition weapon in WeaponCatalog.Pickups)
                if (string.Equals(name, weapon.Label, StringComparison.OrdinalIgnoreCase)) return weapon.Kind;
            return WeaponKind.None;
        }

        public static string ReceivedHit(WeaponKind kind) =>
            kind == WeaponKind.Oil ? "OIL SLIP" : Name(kind) + " HIT";

        public static string LandedHit(WeaponKind kind) => Name(kind) + " HIT!";
    }

    /// <summary>Default tuning shared by solo, split-screen, and the online host.</summary>
    public static class CombatTuning
    {
        public const double FireCooldown = .35;
        public const float PickupRespawn = 5f;
        public const float RecoveryGrace = .75f;

        // Both track-following shots need closing speed against the club car's 120 km/h cap.
        public const float BoltSpeed = 48f;
        public const float BoltLifetime = 3f;
        public const float BoltRadius = .3f;
        public const float BoltSteeringMultiplier = .5f;

        public const float SpinnerSpeed = 42f;
        public const float SpinnerLifetime = 4.5f;
        public const float SpinnerRadius = .35f;
        public const int SpinnerMaxBounces = 5;
        public const float SpinnerBumpSpeed = 6f;
        public const float SpinnerGripMultiplier = .30f;
        public const float SpinnerGripDuration = .65f;

        public const float BatteryDuration = 1.25f;
        public const float BatterySpeedCap = 135f / 3.6f;
        public const float BatteryAcceleration = 11f;
        public const float NoodleDuration = 2f;
        public const float NoodleRadius = 1.04f;
        public const float NoodleShove = 4.5f;
        public const float DecoyLifetime = 6f;
        public const float DecoyArmingDelay = .5f;
        public const float DecoyHalfWidth = .43f;
        public const float DecoyLaunchSpeed = 8f;
        public const float DecoySpinSpeed = 65f;

        public static float LifetimeFor(WeaponKind kind) => WeaponCatalog.Get(kind).Lifetime;
        public static bool IsPickup(WeaponKind kind) => WeaponCatalog.Get(kind).Kind != WeaponKind.None;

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
            if (Held != WeaponKind.None || !CombatTuning.IsPickup(weapon)) return false;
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
            WeaponKind item = draw != null ? draw(index) : WeaponCatalog.Pickups[random.Next(WeaponCatalog.Pickups.Count)].Kind;
            if (!inventory.TryCollect(item)) return false;
            availableAt = time + cooldown;
            return true;
        }

        public void Reset() => availableAt = 0;
    }
}
