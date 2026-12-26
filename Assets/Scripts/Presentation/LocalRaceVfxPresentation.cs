using System;
using System.Collections.Generic;
using AI;
using AudioPresentation;
using Core;
using UnityEngine;
using Vehicle;
using Weapons;

namespace Presentation
{
    public enum RaceVfxFamily
    {
        Collision = 0,
        SkidSmoke = 1,
        BoltTravel = 2,
        BoltImpact = 3,
        OilImpact = 4,
        PickupRecovery = 5,
        SpinnerImpact = 6,
        BatteryDash = 7,
        NoodleImpact = 8,
        DecoyImpact = 9
    }

    public readonly struct VfxPoolMetrics
    {
        public VfxPoolMetrics(int warmCapacity, int hardActiveCap, int created, int active,
            int highWater, int requests, int drops)
        {
            WarmCapacity = warmCapacity;
            HardActiveCap = hardActiveCap;
            Created = created;
            Active = active;
            HighWater = highWater;
            Requests = requests;
            Drops = drops;
        }

        public int WarmCapacity { get; }
        public int HardActiveCap { get; }
        public int Created { get; }
        public int Active { get; }
        public int HighWater { get; }
        public int Requests { get; }
        public int Drops { get; }
    }

    /// <summary>
    /// Bounded world-space feedback owner. It observes authority, never writes it, and owns no camera or HUD content.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalRaceVfxPresentation : MonoBehaviour
    {
        public const int CollisionWarmCapacity = 12;
        public const int CollisionHardActiveCap = 12;
        public const int SkidWarmCapacity = 4;
        public const int SkidHardActiveCap = 4;
        public const int BoltTravelWarmCapacity = 16;
        public const int BoltTravelHardActiveCap = 16;
        public const int BoltImpactWarmCapacity = 12;
        public const int BoltImpactHardActiveCap = 12;
        public const int OilImpactWarmCapacity = 8;
        public const int OilImpactHardActiveCap = 8;
        public const int SpinnerImpactCapacity = 8;
        public const int BatteryDashCapacity = 4;
        public const int NoodleImpactCapacity = 8;
        public const int DecoyImpactCapacity = 8;
        public const int CueWarmCapacity = 8;
        public const int CueHardActiveCap = 8;
        public const int RenderersPerEntry = 3;

        private static readonly Color SpinnerAccent = new(.16f, .9f, .76f);
        private static readonly Color BatteryAccent = new(.8f, .97f, .25f);
        private static readonly Color NoodleAccent = new(.98f, .39f, .55f);
        private static readonly Color CardboardAccent = new(.82f, .52f, .28f);

        private enum CombatMotion { None, Launch, Hit, WorldImpact, Pickup }

        private sealed class PooledEntry
        {
            internal GameObject Root;
            internal Transform[] Elements;
            internal Renderer[] Renderers;
            internal bool Active;
            internal float StartedAt;
            internal float ReleaseAt;
            internal float ScrubStrength;
            internal float InitialScale;
            internal Vector3 Origin;
            internal CombatMotion Motion;
            internal int RecipientPlayerIndex = -1;
            internal Transform FollowTarget;
            internal LiveCombatWeapon TrackedWeapon;
            internal TrackSurfaceKind Surface;
        }

        private sealed class VfxPool
        {
            private readonly LocalRaceVfxPresentation owner;
            private readonly RaceVfxFamily family;
            private readonly List<PooledEntry> entries;
            private int active;

            internal VfxPool(LocalRaceVfxPresentation owner, RaceVfxFamily family, int warmCapacity,
                int hardActiveCap)
            {
                this.owner = owner;
                this.family = family;
                WarmCapacity = Mathf.Clamp(warmCapacity, 0, hardActiveCap);
                HardActiveCap = Mathf.Max(1, hardActiveCap);
                entries = new List<PooledEntry>(HardActiveCap);
                for (int i = 0; i < WarmCapacity; i++) entries.Add(owner.CreateEntry(family, i));
            }

            internal int WarmCapacity { get; }
            internal int HardActiveCap { get; }
            internal int HighWater { get; private set; }
            internal int Requests { get; private set; }
            internal int Drops { get; private set; }
            internal int Active => active;
            internal IReadOnlyList<PooledEntry> Entries => entries;

            internal PooledEntry Acquire()
            {
                Requests++;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Active) continue;
                    Activate(entries[i]);
                    return entries[i];
                }

                if (entries.Count < HardActiveCap)
                {
                    PooledEntry entry = owner.CreateEntry(family, entries.Count);
                    entries.Add(entry);
                    Activate(entry);
                    return entry;
                }

                Drops++;
                return null;
            }

            private void Activate(PooledEntry entry)
            {
                owner.ResetEntry(entry);
                entry.Active = true;
                entry.Root.SetActive(true);
                active++;
                if (active > HighWater) HighWater = active;
            }

            internal void Release(PooledEntry entry)
            {
                if (entry == null || !entry.Active) return;
                owner.ResetEntry(entry);
                entry.Active = false;
                entry.Root.SetActive(false);
                active--;
            }

            internal void ReleaseAll()
            {
                for (int i = 0; i < entries.Count; i++) Release(entries[i]);
            }

            internal void Dispose()
            {
                ReleaseAll();
                for (int i = 0; i < entries.Count; i++) owner.DisposeEntry(entries[i]);
                entries.Clear();
            }

            internal VfxPoolMetrics Metrics => new(WarmCapacity, HardActiveCap, entries.Count, active,
                HighWater, Requests, Drops);
        }

        private sealed class HumanBinding
        {
            internal LocalPlayer Player;
            internal VehicleImpactAudioEmitter Impact;
            internal Action<RecoveryPresentationPayload> Recovered;
            internal Action<WheelHit, float> Landed;
        }

        private sealed class AIBinding
        {
            internal AIVehiclePresentationHandle Handle;
            internal Action<RecoveryPresentationPayload> Recovered;
        }

        [SerializeField, Min(0f)] private float minimumCollisionImpulse = .75f;

        private readonly VfxPool[] pools = new VfxPool[(int)RaceVfxFamily.DecoyImpact + 1];
        private readonly HumanBinding[] humans = new HumanBinding[LocalPlayerRules.MaximumPlayers];
        private readonly List<AIBinding> bots = new(3);
        private readonly PooledEntry[] skidByPlayer = new PooledEntry[LocalPlayerRules.MaximumPlayers];
        private readonly TrailRenderer[] tireMarks = new TrailRenderer[LocalPlayerRules.MaximumPlayers];
        private MaterialPropertyBlock properties;
        private RaceManager race;
        private VehicleManager vehicles;
        private AIManager ai;
        private WeaponManager weapons;
        private VisualStyleController visualStyle;
        private GameObject vfxRoot;
        private Material effectMaterial;
        private bool configured;
        private bool subscribed;
        private bool onlineTireFeedback;
        private VfxDensityLevel density = VfxDensityLevel.Full;

        public VfxDensityLevel Density => density;
        public int SuppressedRequestCount { get; private set; }
        public int SurfaceClassificationMissCount { get; private set; }
        public int RegisteredSourceRendererCount { get; private set; }

        public void Configure(RaceManager raceManager, VehicleManager humanRoster, AIManager aiRoster,
            WeaponManager weaponManager, VisualStyleController styleController, VfxDensityLevel initialDensity)
        {
            if (configured) throw new InvalidOperationException("Local race VFX is already configured.");
            race = raceManager != null ? raceManager : throw new ArgumentNullException(nameof(raceManager));
            vehicles = humanRoster != null ? humanRoster : throw new ArgumentNullException(nameof(humanRoster));
            weapons = weaponManager != null ? weaponManager : throw new ArgumentNullException(nameof(weaponManager));
            visualStyle = styleController != null
                ? styleController
                : throw new ArgumentNullException(nameof(styleController));
            ai = aiRoster;
            ValidateDensity(initialDensity);
            density = initialDensity;

            properties = new MaterialPropertyBlock();
            vfxRoot = new GameObject("LocalRace_PooledVfx");
            vfxRoot.transform.SetParent(transform, false);
            effectMaterial = CreateEffectMaterial();
            pools[(int)RaceVfxFamily.Collision] = new VfxPool(this, RaceVfxFamily.Collision,
                CollisionWarmCapacity, CollisionHardActiveCap);
            pools[(int)RaceVfxFamily.SkidSmoke] = new VfxPool(this, RaceVfxFamily.SkidSmoke,
                SkidWarmCapacity, SkidHardActiveCap);
            pools[(int)RaceVfxFamily.BoltTravel] = new VfxPool(this, RaceVfxFamily.BoltTravel,
                BoltTravelWarmCapacity, BoltTravelHardActiveCap);
            pools[(int)RaceVfxFamily.BoltImpact] = new VfxPool(this, RaceVfxFamily.BoltImpact,
                BoltImpactWarmCapacity, BoltImpactHardActiveCap);
            pools[(int)RaceVfxFamily.OilImpact] = new VfxPool(this, RaceVfxFamily.OilImpact,
                OilImpactWarmCapacity, OilImpactHardActiveCap);
            pools[(int)RaceVfxFamily.SpinnerImpact] = new VfxPool(this, RaceVfxFamily.SpinnerImpact,
                SpinnerImpactCapacity, SpinnerImpactCapacity);
            pools[(int)RaceVfxFamily.BatteryDash] = new VfxPool(this, RaceVfxFamily.BatteryDash,
                BatteryDashCapacity, BatteryDashCapacity);
            pools[(int)RaceVfxFamily.NoodleImpact] = new VfxPool(this, RaceVfxFamily.NoodleImpact,
                NoodleImpactCapacity, NoodleImpactCapacity);
            pools[(int)RaceVfxFamily.DecoyImpact] = new VfxPool(this, RaceVfxFamily.DecoyImpact,
                DecoyImpactCapacity, DecoyImpactCapacity);
            pools[(int)RaceVfxFamily.PickupRecovery] = new VfxPool(this, RaceVfxFamily.PickupRecovery,
                CueWarmCapacity, CueHardActiveCap);
            configured = true;
            if (isActiveAndEnabled)
            {
                weapons.SetExternalTransientVfxOwner(true);
                Subscribe();
            }
        }

        public void SetDensity(VfxDensityLevel level)
        {
            ValidateDensity(level);
            if (density != level) ClearActiveEffects();
            density = level;
        }

        public VfxPoolMetrics GetPoolMetrics(RaceVfxFamily family)
        {
            int index = (int)family;
            if (index < 0 || index >= pools.Length) throw new ArgumentOutOfRangeException(nameof(family));
            VfxPool pool = pools[index];
            return pool != null ? pool.Metrics : default;
        }

        public int GetActiveElementCount(RaceVfxFamily family)
        {
            VfxPool pool = GetPool(family);
            int count = 0;
            IReadOnlyList<PooledEntry> entries = pool.Entries;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Active)
                    for (int elementIndex = 0; elementIndex < entries[i].Elements.Length; elementIndex++)
                        if (entries[i].Elements[elementIndex].gameObject.activeSelf) count++;
            return count;
        }

        public int GetActiveRecipientCount(int playerIndex)
        {
            int count = 0;
            for (int poolIndex = 0; poolIndex < pools.Length; poolIndex++)
            {
                VfxPool pool = pools[poolIndex];
                if (pool == null) continue;
                IReadOnlyList<PooledEntry> entries = pool.Entries;
                for (int entryIndex = 0; entryIndex < entries.Count; entryIndex++)
                    if (entries[entryIndex].Active && entries[entryIndex].RecipientPlayerIndex == playerIndex) count++;
            }
            return count;
        }

        public bool TryPresentCollision(VehicleImpactPayload payload)
        {
            if (!CanPresent()) return Suppress();
            if (payload.Impulse < minimumCollisionImpulse) return false;
            if (!TryResolveCollisionSurface(payload.OtherCollider, out TrackSurfaceKind surface))
            {
                SurfaceClassificationMissCount++;
                return false;
            }
            if (payload.Normal.sqrMagnitude < .0001f) return false;
            PooledEntry entry = Acquire(RaceVfxFamily.Collision);
            if (entry == null) return false;
            LayoutElements(RaceVfxFamily.Collision, entry.Elements);
            float strength = Mathf.Clamp01(payload.Impulse / 12f);
            int recipient = payload.HasLocalPlayer
                ? payload.PlayerIndex
                : WorldRecipient(payload.PresentationSubjectId);
            ConfigureEntry(entry, recipient, payload.Point,
                Quaternion.FromToRotation(Vector3.up, payload.Normal.normalized), CollisionColor(surface),
                Mathf.Lerp(.75f, 1.35f, strength), ScaledDuration(.28f));
            entry.Surface = surface;
            return true;
        }

        public bool TryPresentWeaponResolved(WeaponResolvedPresentationPayload payload)
        {
            if (payload.Direction.sqrMagnitude < .0001f) return false;
            if (!payload.AcceptedHit && payload.Kind is not (WeaponKind.Bolt or WeaponKind.Spinner))
                return false;
            Transform target = payload.AcceptedHit
                ? payload.Target?.Vehicle?.transform ?? payload.Collider?.attachedRigidbody?.transform
                : null;
            return TryPresentCombatImpact(payload.Kind, payload.Point, payload.Direction, payload.AcceptedHit,
                payload.TargetPlayerIndex, target);
        }

        public bool TryPresentCombatImpact(WeaponKind kind, Vector3 point, Vector3 direction, bool accepted,
            int recipient, Transform target)
        {
            if (!CanPresent()) return Suppress();
            if (CombatFamily(kind) is not RaceVfxFamily family || kind == WeaponKind.BatteryPack) return false;
            PooledEntry entry = Acquire(family);
            if (entry == null) return false;
            float duration = accepted ? kind switch
            {
                WeaponKind.Spinner => CombatTuning.SpinnerGripDuration,
                WeaponKind.PoolNoodle => .38f,
                _ => .52f
            } : .25f;
            Color color = CombatColor(kind);
            if (kind == WeaponKind.Bolt && accepted) color = new Color(1f, .78f, .22f);
            Quaternion rotation = CombatHeading(direction);
            ConfigureEntry(entry, recipient, target != null ? target.position + Vector3.up * .65f : point,
                rotation, color, accepted ? 1.25f : .78f, ScaledDuration(duration));
            entry.FollowTarget = target;
            entry.Motion = accepted ? CombatMotion.Hit : CombatMotion.WorldImpact;
            return true;
        }

        public bool TryPresentPickup(PickupAcquiredPresentationPayload payload) =>
            TryPresentCombatPickup(payload.Kind, payload.Point, payload.CollectorPlayerIndex);

        public bool TryPresentCombatPickup(WeaponKind kind, Vector3 point, int recipient = -1)
        {
            if (!CanPresent()) return Suppress();
            PooledEntry entry = Acquire(RaceVfxFamily.PickupRecovery);
            if (entry == null) return false;
            ConfigureEntry(entry, recipient, point, Quaternion.identity, CombatColor(kind), 1.15f,
                ScaledDuration(.39f));
            entry.Motion = CombatMotion.Pickup;
            return true;
        }

        public bool TryPresentRecovery(int playerIndex, RecoveryPresentationPayload payload)
        {
            if (!CanPresent()) return Suppress();
            PooledEntry entry = Acquire(RaceVfxFamily.PickupRecovery);
            if (entry == null) return false;
            ConfigureEntry(entry, playerIndex, payload.Destination.position, payload.Destination.rotation,
                new Color(.35f, .92f, 1f), 1.25f, ScaledDuration(.65f));
            return true;
        }

        public void ClearActiveEffects()
        {
            for (int i = 0; i < pools.Length; i++) pools[i]?.ReleaseAll();
            for (int i = 0; i < skidByPlayer.Length; i++) skidByPlayer[i] = null;
            foreach (TrailRenderer mark in tireMarks)
            {
                if (mark == null) continue;
                mark.emitting = false;
                mark.Clear();
            }
        }

        public void SetOnlineTireFeedback(bool active)
        {
            if (onlineTireFeedback == active) return;
            onlineTireFeedback = active;
            ClearActiveEffects();
        }

        public void UpdateOnlineTireFeedback(int slot, bool scrubbing, Vector3 point, Vector3 normal)
        {
            if (!onlineTireFeedback || !CanPresent() || !scrubbing)
                ReleaseSkid(slot);
            else
                ShowSkid(slot, point, normal, TrackSurfaceKind.Unclassified);
        }

        public bool TryPresentWeaponSpawned(WeaponSpawnedPresentationPayload payload)
        {
            if (payload.Weapon == null && payload.Kind != WeaponKind.BatteryPack) return false;
            if (payload.Direction.sqrMagnitude < .0001f) return false;
            if (payload.Kind != WeaponKind.Bolt)
                return TryPresentCombatLaunch(payload.Kind, payload.Point, payload.Direction, payload.SourcePlayerIndex);
            if (!CanPresent()) return Suppress();
            bool flash = TryPresentCombatLaunch(payload.Kind, payload.Point, payload.Direction, payload.SourcePlayerIndex);
            PooledEntry entry = Acquire(RaceVfxFamily.BoltTravel);
            if (entry == null) return flash;
            ConfigureEntry(entry, payload.SourcePlayerIndex, payload.Point, CombatHeading(payload.Direction), CombatColor(WeaponKind.Bolt),
                1f, float.PositiveInfinity);
            entry.FollowTarget = payload.Weapon.transform;
            entry.TrackedWeapon = payload.Weapon;
            return true;
        }

        public bool TryPresentCombatLaunch(WeaponKind kind, Vector3 point, Vector3 direction, int recipient = -1)
        {
            if (!CanPresent()) return Suppress();
            if (CombatFamily(kind) is not RaceVfxFamily family) return false;
            PooledEntry entry = Acquire(family);
            if (entry == null) return false;
            float scale = kind is WeaponKind.DecoyBox or WeaponKind.Oil ? .7f : 1f;
            float duration = kind == WeaponKind.BatteryPack ? .36f : .2f;
            ConfigureEntry(entry, recipient, point + Vector3.up * .15f, CombatHeading(direction), CombatColor(kind),
                scale, ScaledDuration(duration));
            entry.Motion = CombatMotion.Launch;
            return true;
        }

        private static RaceVfxFamily? CombatFamily(WeaponKind kind) => kind switch
        {
            WeaponKind.Bolt => RaceVfxFamily.BoltImpact,
            WeaponKind.Spinner => RaceVfxFamily.SpinnerImpact,
            WeaponKind.Oil => RaceVfxFamily.OilImpact,
            WeaponKind.BatteryPack => RaceVfxFamily.BatteryDash,
            WeaponKind.PoolNoodle => RaceVfxFamily.NoodleImpact,
            WeaponKind.DecoyBox => RaceVfxFamily.DecoyImpact,
            _ => null
        };

        private static Color CombatColor(WeaponKind kind) => kind switch
        {
            WeaponKind.Bolt => new Color(1f, .56f, .12f),
            WeaponKind.Spinner => SpinnerAccent,
            WeaponKind.Oil => new Color(.69f, .30f, .98f),
            WeaponKind.BatteryPack => BatteryAccent,
            WeaponKind.PoolNoodle => NoodleAccent,
            WeaponKind.DecoyBox => CardboardAccent,
            _ => new Color(1f, .82f, .45f)
        };

        private static Quaternion CombatHeading(Vector3 direction)
        {
            Vector3 heading = Vector3.ProjectOnPlane(direction, Vector3.up);
            return heading.sqrMagnitude > .0001f ? Quaternion.LookRotation(heading) : Quaternion.identity;
        }

        private void Subscribe()
        {
            if (!configured || subscribed) return;
            race.RaceStateChanged += OnRaceStateChanged;
            vehicles.PlayerJoined += OnPlayerJoined;
            vehicles.PlayerLeft += OnPlayerLeft;
            weapons.WeaponPresentationSpawned += OnWeaponSpawned;
            weapons.WeaponPresentationRemoved += OnWeaponRemoved;
            weapons.WeaponPresentationResolved += OnWeaponResolved;
            weapons.PickupPresentationAcquired += OnPickupAcquired;
            weapons.CombatCleared += OnCombatCleared;
            if (ai != null)
            {
                ai.BotPresentationAdded += OnBotAdded;
                ai.BotPresentationRemoving += OnBotRemoving;
            }
            subscribed = true;
            for (int i = 0; i < vehicles.Players.Count; i++) OnPlayerJoined(vehicles.Players[i]);
            if (ai != null)
                for (int i = 0; i < ai.Drivers.Count; i++)
                {
                    AIDriverController driver = ai.Drivers[i];
                    if (driver == null) continue;
                    VehicleController vehicle = driver.GetComponent<VehicleController>();
                    VehicleRecovery recovery = driver.GetComponent<VehicleRecovery>();
                    VehicleImpactAudioEmitter impact = driver.GetComponent<VehicleImpactAudioEmitter>();
                    if (vehicle != null && recovery != null && impact != null)
                        OnBotAdded(new AIVehiclePresentationHandle(i, vehicle, recovery, impact));
                }
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            race.RaceStateChanged -= OnRaceStateChanged;
            vehicles.PlayerJoined -= OnPlayerJoined;
            vehicles.PlayerLeft -= OnPlayerLeft;
            weapons.WeaponPresentationSpawned -= OnWeaponSpawned;
            weapons.WeaponPresentationRemoved -= OnWeaponRemoved;
            weapons.WeaponPresentationResolved -= OnWeaponResolved;
            weapons.PickupPresentationAcquired -= OnPickupAcquired;
            weapons.CombatCleared -= OnCombatCleared;
            if (ai != null)
            {
                ai.BotPresentationAdded -= OnBotAdded;
                ai.BotPresentationRemoving -= OnBotRemoving;
            }
            for (int i = 0; i < humans.Length; i++) RemoveHumanBinding(i);
            for (int i = bots.Count - 1; i >= 0; i--) RemoveBotBinding(bots[i].Handle);
            subscribed = false;
        }

        private void OnPlayerJoined(LocalPlayer player)
        {
            if (player == null || player.PlayerIndex < 0 || player.PlayerIndex >= humans.Length ||
                humans[player.PlayerIndex] != null) return;
            VehicleImpactAudioEmitter impact = player.Vehicle.GetComponent<VehicleImpactAudioEmitter>();
            HumanBinding binding = new() { Player = player, Impact = impact };
            binding.Recovered = payload => OnRecovered(player.PlayerIndex, payload);
            binding.Landed = (contact, strength) => OnLanding(player.PlayerIndex, contact, strength);
            if (player.PresentationResponse != null) player.PresentationResponse.Landed += binding.Landed;
            if (impact != null) impact.ImpactObserved += OnImpactObserved;
            player.Vehicle.WallGrindObserved += OnWallGrind;
            player.Recovery.RecoveredAt += binding.Recovered;
            humans[player.PlayerIndex] = binding;
        }

        private void OnPlayerLeft(int playerIndex)
        {
            RemoveHumanBinding(playerIndex);
            ReleaseRecipient(playerIndex);
        }

        private void RemoveHumanBinding(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex >= humans.Length) return;
            HumanBinding binding = humans[playerIndex];
            if (binding == null) return;
            if (binding.Impact != null) binding.Impact.ImpactObserved -= OnImpactObserved;
            if (binding.Player?.Vehicle != null) binding.Player.Vehicle.WallGrindObserved -= OnWallGrind;
            if (binding.Player?.Recovery != null) binding.Player.Recovery.RecoveredAt -= binding.Recovered;
            if (binding.Player?.PresentationResponse != null) binding.Player.PresentationResponse.Landed -= binding.Landed;
            humans[playerIndex] = null;
            skidByPlayer[playerIndex] = null;
        }

        private void OnBotAdded(AIVehiclePresentationHandle handle)
        {
            if (handle.Vehicle == null || handle.Recovery == null || handle.ImpactEmitter == null) return;
            for (int i = 0; i < bots.Count; i++)
                if (bots[i].Handle.Vehicle == handle.Vehicle) return;
            AIBinding binding = new() { Handle = handle };
            int recipient = WorldRecipient(handle.ImpactEmitter.PresentationSubjectId);
            binding.Recovered = payload => OnRecovered(recipient, payload);
            handle.ImpactEmitter.ImpactObserved += OnImpactObserved;
            handle.Vehicle.WallGrindObserved += OnWallGrind;
            handle.Recovery.RecoveredAt += binding.Recovered;
            bots.Add(binding);
        }

        private void OnBotRemoving(AIVehiclePresentationHandle handle) => RemoveBotBinding(handle);

        private void RemoveBotBinding(AIVehiclePresentationHandle handle)
        {
            for (int i = bots.Count - 1; i >= 0; i--)
            {
                AIBinding binding = bots[i];
                if (binding.Handle.Vehicle != handle.Vehicle) continue;
                if (binding.Handle.ImpactEmitter != null)
                    binding.Handle.ImpactEmitter.ImpactObserved -= OnImpactObserved;
                if (binding.Handle.Vehicle != null) binding.Handle.Vehicle.WallGrindObserved -= OnWallGrind;
                if (binding.Handle.Recovery != null)
                    binding.Handle.Recovery.RecoveredAt -= binding.Recovered;
                if (binding.Handle.ImpactEmitter != null)
                    ReleaseRecipient(WorldRecipient(binding.Handle.ImpactEmitter.PresentationSubjectId));
                bots.RemoveAt(i);
            }
        }

        private void OnImpactObserved(VehicleImpactPayload payload)
        {
            if (race.RaceRunning) TryPresentCollision(payload);
        }

        private void OnWallGrind(Vector3 point, Vector3 alongWall)
        {
            if (!race.RaceRunning || !CanPresent()) return;
            PooledEntry entry = Acquire(RaceVfxFamily.Collision);
            if (entry == null) return;
            for (int i = 0; i < entry.Elements.Length; i++)
            {
                float side = i - 1f;
                Transform spark = entry.Elements[i];
                spark.localPosition = new Vector3(side * .07f, .04f + i * .06f, .15f + i * .08f);
                spark.localRotation = Quaternion.Euler(-8f - i * 9f, side * 13f, 0f);
                spark.localScale = new Vector3(.035f, .035f, .33f + i * .11f);
            }
            ConfigureEntry(entry, -1, point, Quaternion.LookRotation(-alongWall + Vector3.up * .18f),
                new Color(1f, .58f, .12f), 1f, ScaledDuration(.19f));
        }

        private void OnLanding(int playerIndex, WheelHit contact, float strength)
        {
            if (!race.RaceRunning) return;
            TrackSurfaceMarker.TryResolve(contact.collider, out TrackSurfaceKind surface);
            PresentDrivingContact(playerIndex, contact.point, contact.normal, strength, true, surface);
        }

        public void PresentRemoteDrivingContact(Vector3 point, Vector3 normal, float strength, bool landing) =>
            PresentDrivingContact(-1, point, normal, strength, landing, TrackSurfaceKind.Unclassified);

        private void PresentDrivingContact(int playerIndex, Vector3 point, Vector3 normal, float strength, bool landing,
            TrackSurfaceKind surface)
        {
            if (!CanPresent()) return;
            PooledEntry entry = Acquire(RaceVfxFamily.Collision);
            if (entry == null) return;
            if (!landing) LayoutElements(RaceVfxFamily.Collision, entry.Elements);
            else for (int i = 0; i < entry.Elements.Length; i++)
            {
                float side = i - 1f;
                Transform dust = entry.Elements[i];
                dust.localPosition = new Vector3(side * .22f, .04f + i * .055f, side * -.09f);
                dust.localRotation = Quaternion.Euler(0f, side * 42f, 7f);
                dust.localScale = new Vector3(.23f, .09f, .37f);
            }
            ConfigureEntry(entry, playerIndex, point + normal * .04f,
                Quaternion.FromToRotation(Vector3.up, normal), CollisionColor(surface),
                Mathf.Lerp(.48f, 1.1f, strength), ScaledDuration(.26f));
        }

        private void OnRecovered(int playerIndex, RecoveryPresentationPayload payload)
        {
            ReleaseRecipient(playerIndex);
            if (race.RaceRunning) TryPresentRecovery(playerIndex, payload);
        }

        private void OnWeaponSpawned(WeaponSpawnedPresentationPayload payload) => TryPresentWeaponSpawned(payload);
        private void OnWeaponRemoved(LiveCombatWeapon weapon) => ReleaseTrackedWeapon(weapon);
        private void OnWeaponResolved(WeaponResolvedPresentationPayload payload) => TryPresentWeaponResolved(payload);
        private void OnPickupAcquired(PickupAcquiredPresentationPayload payload) => TryPresentPickup(payload);
        private void OnCombatCleared() => ClearActiveEffects();

        private void OnRaceStateChanged(RaceManager.RaceState state)
        {
            if (state != RaceManager.RaceState.Racing) ClearActiveEffects();
        }

        private void Update()
        {
            if (!configured) return;
            float now = Time.time;
            for (int poolIndex = 0; poolIndex < pools.Length; poolIndex++)
            {
                VfxPool pool = pools[poolIndex];
                IReadOnlyList<PooledEntry> entries = pool.Entries;
                for (int entryIndex = 0; entryIndex < entries.Count; entryIndex++)
                {
                    PooledEntry entry = entries[entryIndex];
                    if (!entry.Active) continue;
                    if (poolIndex == (int)RaceVfxFamily.BoltTravel && entry.FollowTarget == null)
                    {
                        pool.Release(entry);
                        continue;
                    }
                    if (entry.TrackedWeapon != null && !entry.TrackedWeapon.gameObject.activeInHierarchy)
                    {
                        pool.Release(entry);
                        continue;
                    }
                    if (entry.TrackedWeapon == null && entry.FollowTarget != null && !entry.FollowTarget.gameObject.activeInHierarchy)
                    {
                        pool.Release(entry);
                        continue;
                    }
                    if (entry.FollowTarget != null && entry.Motion != CombatMotion.Hit)
                    {
                        entry.Root.transform.SetPositionAndRotation(entry.FollowTarget.position,
                            entry.FollowTarget.rotation);
                    }
                    if (now >= entry.ReleaseAt)
                    {
                        pool.Release(entry);
                        continue;
                    }
                    AnimateEntry(entry, (RaceVfxFamily)poolIndex, now);
                }
            }
            UpdateSkidSmoke();
        }

        private void UpdateSkidSmoke()
        {
            if (onlineTireFeedback) return;
            if (density == VfxDensityLevel.Off || !race.RaceRunning || Time.timeScale <= 0f)
            {
                ReleaseSkids();
                return;
            }

            for (int playerIndex = 0; playerIndex < humans.Length; playerIndex++)
            {
                HumanBinding binding = humans[playerIndex];
                VehicleController vehicle = binding?.Player?.Vehicle;
                if (vehicle == null || !vehicle.isActiveAndEnabled || !vehicle.HasTireScrub ||
                    !vehicle.TryGetRearTireContact(out WheelHit hit))
                {
                    ReleaseSkid(playerIndex);
                    continue;
                }
                TrackSurfaceMarker.TryResolve(hit.collider, out TrackSurfaceKind surface);
                float slip = Mathf.Max(Mathf.Abs(hit.sidewaysSlip), Mathf.Abs(hit.forwardSlip));
                ShowSkid(playerIndex, hit.point, hit.normal, surface, Mathf.InverseLerp(.1f, .85f, slip));
            }
        }

        private void ShowSkid(int slot, Vector3 point, Vector3 normal, TrackSurfaceKind surface,
            float strength = .6f)
        {
            TrailRenderer mark = tireMarks[slot];
            if (mark == null)
            {
                var markObject = new GameObject("Tire Mark " + (slot + 1));
                markObject.transform.SetParent(vfxRoot.transform, false);
                mark = markObject.AddComponent<TrailRenderer>();
                mark.emitting = false;
                mark.sharedMaterial = effectMaterial;
                mark.alignment = LineAlignment.TransformZ;
                mark.time = 1.1f;
                mark.minVertexDistance = .19f;
                mark.startWidth = .15f;
                mark.endWidth = .12f;
                mark.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mark.receiveShadows = false;
                Color rubber = new(.11f, .10f, .09f);
                properties.Clear();
                properties.SetColor("_Color", rubber);
                properties.SetColor("_BaseColor", rubber);
                properties.SetColor("_EmissionColor", Color.black);
                mark.SetPropertyBlock(properties);
                tireMarks[slot] = mark;
            }
            Vector3 markPoint = point + normal * .02f;
            if ((!mark.emitting && (mark.transform.position - markPoint).sqrMagnitude > .25f) ||
                (mark.transform.position - markPoint).sqrMagnitude > 16f)
                mark.Clear();
            mark.transform.SetPositionAndRotation(markPoint, Quaternion.FromToRotation(Vector3.forward, normal));
            mark.emitting = strength > .18f;

            Vector3 smokePoint = point + normal * .08f;
            Quaternion smokeRotation = Quaternion.FromToRotation(Vector3.up, normal);
            Color smokeColor = surface == TrackSurfaceKind.Unclassified ? new Color(.55f, .54f, .51f) : CollisionColor(surface);
            PooledEntry entry = skidByPlayer[slot];
            if (entry == null || !entry.Active)
            {
                entry = Acquire(RaceVfxFamily.SkidSmoke);
                if (entry == null) return;
                skidByPlayer[slot] = entry;
                ConfigureEntry(entry, slot, smokePoint, smokeRotation, smokeColor, 1f, float.PositiveInfinity);
            }
            if (entry.Surface != surface) ApplyEntryColor(entry, smokeColor);
            entry.Surface = surface;
            entry.ScrubStrength = Mathf.Lerp(entry.ScrubStrength, strength, 1f - Mathf.Exp(-12f * Time.deltaTime));
            entry.Root.transform.SetPositionAndRotation(smokePoint, smokeRotation);
        }

        private static bool TryResolveCollisionSurface(Collider otherCollider, out TrackSurfaceKind surface)
        {
            if (otherCollider != null && otherCollider.GetComponentInParent<VehicleController>() != null)
            {
                surface = TrackSurfaceKind.VehicleContact;
                return true;
            }

            return TrackSurfaceMarker.TryResolve(otherCollider, out surface);
        }

        private void ReleaseSkids()
        {
            for (int i = 0; i < skidByPlayer.Length; i++) ReleaseSkid(i);
        }

        private void ReleaseSkid(int playerIndex)
        {
            if (tireMarks[playerIndex] != null) tireMarks[playerIndex].emitting = false;
            PooledEntry entry = skidByPlayer[playerIndex];
            if (entry != null) GetPool(RaceVfxFamily.SkidSmoke).Release(entry);
            skidByPlayer[playerIndex] = null;
        }

        private void ReleaseTrackedWeapon(LiveCombatWeapon weapon)
        {
            if (weapon == null) return;
            VfxPool pool = GetPool(RaceVfxFamily.BoltTravel);
            IReadOnlyList<PooledEntry> entries = pool.Entries;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Active && entries[i].TrackedWeapon == weapon) pool.Release(entries[i]);
        }

        public void ReleaseRecipient(int playerIndex)
        {
            for (int poolIndex = 0; poolIndex < pools.Length; poolIndex++)
            {
                VfxPool pool = pools[poolIndex];
                IReadOnlyList<PooledEntry> entries = pool.Entries;
                for (int entryIndex = 0; entryIndex < entries.Count; entryIndex++)
                    if (entries[entryIndex].Active && entries[entryIndex].RecipientPlayerIndex == playerIndex)
                        pool.Release(entries[entryIndex]);
            }
            if (playerIndex >= 0 && playerIndex < skidByPlayer.Length)
            {
                skidByPlayer[playerIndex] = null;
                TrailRenderer mark = tireMarks[playerIndex];
                if (mark != null)
                {
                    mark.emitting = false;
                    mark.Clear();
                }
            }
        }

        private PooledEntry Acquire(RaceVfxFamily family) => GetPool(family).Acquire();

        private VfxPool GetPool(RaceVfxFamily family)
        {
            int index = (int)family;
            if (index < 0 || index >= pools.Length) throw new ArgumentOutOfRangeException(nameof(family));
            VfxPool pool = pools[index];
            return pool ?? throw new InvalidOperationException("Local race VFX has not been configured.");
        }

        private bool CanPresent() => configured && isActiveAndEnabled && density != VfxDensityLevel.Off;

        private bool Suppress()
        {
            SuppressedRequestCount++;
            return false;
        }

        private float ScaledDuration(float fullDuration) => density == VfxDensityLevel.Reduced
            ? fullDuration * .65f
            : fullDuration;

        private void ConfigureEntry(PooledEntry entry, int recipientPlayerIndex, Vector3 point,
            Quaternion rotation, Color color, float scale, float duration)
        {
            entry.RecipientPlayerIndex = recipientPlayerIndex;
            entry.StartedAt = Time.time;
            entry.ReleaseAt = float.IsPositiveInfinity(duration) ? float.PositiveInfinity : Time.time + duration;
            entry.Origin = point;
            entry.InitialScale = scale;
            entry.Root.transform.SetPositionAndRotation(point, rotation);
            entry.Root.transform.localScale = Vector3.one * scale;
            int visibleElements = density == VfxDensityLevel.Reduced ? 1 : RenderersPerEntry;
            for (int i = 0; i < entry.Elements.Length; i++)
                entry.Elements[i].gameObject.SetActive(i < visibleElements);
            ApplyEntryColor(entry, color);
        }

        private void ApplyEntryColor(PooledEntry entry, Color color)
        {
            for (int i = 0; i < entry.Renderers.Length; i++)
            {
                properties.Clear();
                properties.SetColor("_BaseColor", color);
                properties.SetColor("_Color", color);
                properties.SetColor("_EmissionColor", color * .35f);
                entry.Renderers[i].SetPropertyBlock(properties);
            }
        }

        private PooledEntry CreateEntry(RaceVfxFamily family, int index)
        {
            GameObject root = new GameObject($"{family}_{index + 1:00}");
            root.transform.SetParent(vfxRoot.transform, false);
            Transform[] elements = new Transform[RenderersPerEntry];
            Renderer[] renderers = new Renderer[RenderersPerEntry];
            Mesh authoredMesh = family switch
            {
                RaceVfxFamily.BoltTravel => CombatWeaponArt.GetMesh("FireworkStreamer"),
                RaceVfxFamily.BoltImpact => CombatWeaponArt.GetMesh("FireworkBurst"),
                RaceVfxFamily.OilImpact => CombatWeaponArt.GetMesh("OilSplash"),
                RaceVfxFamily.SpinnerImpact => CombatWeaponArt.GetMesh("RicochetChip"),
                RaceVfxFamily.BatteryDash => CombatWeaponArt.GetMesh("BatterySpark"),
                RaceVfxFamily.NoodleImpact => CombatWeaponArt.GetMesh("NoodleFleck"),
                RaceVfxFamily.DecoyImpact => CombatWeaponArt.GetMesh("CardboardScrap"),
                RaceVfxFamily.PickupRecovery => CombatWeaponArt.GetMesh("FireworkEmber"),
                _ => null
            };
            for (int i = 0; i < RenderersPerEntry; i++)
            {
                string label = $"{family}_Element_{i + 1}";
                GameObject element;
                Renderer renderer;
                if (authoredMesh != null)
                {
                    element = new GameObject(label);
                    element.transform.SetParent(root.transform, false);
                    renderer = CombatWeaponArt.AddMesh(element, authoredMesh, effectMaterial, visualStyle, true);
                }
                else
                {
                    element = GameObject.CreatePrimitive(family == RaceVfxFamily.SkidSmoke
                        ? PrimitiveType.Sphere : PrimitiveType.Cube);
                    element.name = label;
                    element.transform.SetParent(root.transform, false);
                    Collider collider = element.GetComponent<Collider>();
                    collider.enabled = false;
                    DestroyOwned(collider);
                    renderer = element.GetComponent<Renderer>();
                    renderer.sharedMaterial = effectMaterial;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    visualStyle.RegisterRenderer(renderer, false);
                }
                RegisteredSourceRendererCount++;
                elements[i] = element.transform;
                renderers[i] = renderer;
            }
            LayoutElements(family, elements);
            root.AddComponent<NearCameraPresentationOccludable>()
                .Configure(NearCameraOcclusionKind.CombatOrPickup);
            root.SetActive(false);
            return new PooledEntry { Root = root, Elements = elements, Renderers = renderers };
        }

        private static void LayoutElements(RaceVfxFamily family, Transform[] elements)
        {
            for (int i = 0; i < elements.Length; i++)
            {
                float side = i - 1f;
                elements[i].localPosition = family switch
                {
                    RaceVfxFamily.Collision => new Vector3(side * .24f, .08f + i * .06f, .12f * i),
                    RaceVfxFamily.SkidSmoke => new Vector3(side * .32f, .08f, -.2f * i),
                    RaceVfxFamily.BoltTravel => new Vector3(side * .16f, 0f, -.42f - i * .22f),
                    RaceVfxFamily.BatteryDash => new Vector3(i == 0 ? 0f : (i == 1 ? -.45f : .45f),
                        i == 0 ? .28f : 0f, -.38f - .2f * i),
                    RaceVfxFamily.NoodleImpact => Quaternion.Euler(0f, i * 120f, 0f) *
                        new Vector3(0f, .16f + i * .10f, .31f),
                    RaceVfxFamily.DecoyImpact => Quaternion.Euler(0f, i * 120f, 0f) *
                        new Vector3(0f, .20f + i * .10f, .37f),
                    RaceVfxFamily.SpinnerImpact => Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, .13f, .36f),
                    RaceVfxFamily.BoltImpact => Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * .32f,
                    RaceVfxFamily.OilImpact => new Vector3(side * .32f, .12f + i * .08f, .12f * (i % 2)),
                    _ => Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * .42f
                };
                elements[i].localRotation = family switch
                {
                    RaceVfxFamily.BoltImpact => Quaternion.Euler(0f, i * 120f, 18f),
                    RaceVfxFamily.SpinnerImpact => Quaternion.Euler(-34f, i * 120f, 0f),
                    RaceVfxFamily.BatteryDash => Quaternion.Euler(-12f, 0f, -34f + 34f * i),
                    RaceVfxFamily.NoodleImpact => Quaternion.Euler(-26f, i * 120f, -30f + 25f * i),
                    RaceVfxFamily.DecoyImpact => Quaternion.Euler(-38f + 26f * i, i * 120f, -40f + 32f * i),
                    _ => Quaternion.Euler(0f, i * 37f, i % 2 == 0 ? 20f : -20f)
                };
                elements[i].localScale = family switch
                {
                    RaceVfxFamily.Collision => new Vector3(.08f, .08f, .42f),
                    RaceVfxFamily.SkidSmoke => Vector3.one * (.22f + i * .06f),
                    RaceVfxFamily.BoltTravel => new Vector3(.23f, .14f, .42f),
                    RaceVfxFamily.BoltImpact => new Vector3(.31f, .24f, .76f),
                    RaceVfxFamily.OilImpact => new Vector3(.48f, .23f, .38f),
                    RaceVfxFamily.SpinnerImpact => new Vector3(.28f, .2f, .62f),
                    RaceVfxFamily.BatteryDash => new Vector3(.64f, .85f, 1.35f - .22f * i),
                    RaceVfxFamily.NoodleImpact => Vector3.one * (.42f - .055f * i),
                    RaceVfxFamily.DecoyImpact => Vector3.one * (.62f - .08f * i),
                    _ => new Vector3(.16f, .16f, .42f)
                };
            }
        }

        private static void AnimateEntry(PooledEntry entry, RaceVfxFamily family, float now)
        {
            float pulse = 1f + Mathf.Sin(now * (family == RaceVfxFamily.SkidSmoke ? 5f : 12f)) * .08f;
            if (family == RaceVfxFamily.BoltTravel)
            {
                float age = now - entry.StartedAt;
                entry.Root.transform.Rotate(0f, 0f, age * 205f, Space.Self);
                entry.Root.transform.localScale = new Vector3(.84f, .84f, 1.25f + .1f * Mathf.Sin(age * 40f));
            }
            else if (family == RaceVfxFamily.SkidSmoke)
                entry.Root.transform.localScale = Vector3.one * (pulse * Mathf.Lerp(.30f, 1.1f, entry.ScrubStrength));
            else
            {
                float duration = entry.ReleaseAt - entry.StartedAt;
                float normalized = duration > 0f && !float.IsInfinity(duration)
                    ? Mathf.Clamp01((now - entry.StartedAt) / duration)
                    : 0f;
                Transform root = entry.Root.transform;
                if (family == RaceVfxFamily.BatteryDash)
                {
                    root.localScale = Vector3.one * Mathf.Lerp(1f, .22f, normalized * normalized);
                    root.position = entry.Origin - root.forward * (.33f * normalized);
                }
                else if (entry.Motion == CombatMotion.None)
                    root.localScale *= 1f + Time.deltaTime * Mathf.Lerp(1.2f, .1f, normalized);
                else
                    AnimateCombatCue(entry, family, root, normalized);
            }
        }

        private static void AnimateCombatCue(PooledEntry entry, RaceVfxFamily family, Transform root, float progress)
        {
            float arc = Mathf.Sin(progress * Mathf.PI);
            Vector3 origin = entry.Origin;
            float scale = entry.InitialScale * (.7f + .7f * arc) * (1f - .8f * progress * progress);
            switch (entry.Motion)
            {
                case CombatMotion.Pickup:
                    root.position = origin + Vector3.up * (.12f + 1.25f * progress);
                    root.localRotation = Quaternion.Euler(0f, 90f * progress, 0f);
                    break;
                case CombatMotion.Launch:
                    root.position = origin - root.forward * (.28f * progress) + Vector3.up * (.28f * progress);
                    break;
                default:
                    if (entry.FollowTarget != null)
                        origin = entry.FollowTarget.position + Vector3.up * .65f;
                    float rise = family == RaceVfxFamily.OilImpact ? .15f : .6f;
                    root.position = origin + Vector3.up * (rise * arc);
                    if (family is RaceVfxFamily.SpinnerImpact or RaceVfxFamily.DecoyImpact)
                        root.Rotate(0f, 145f * Time.deltaTime, 0f, Space.World);
                    break;
            }

            root.localScale = family == RaceVfxFamily.OilImpact
                ? new Vector3(scale, scale * .55f, scale)
                : Vector3.one * scale;
        }

        private void ResetEntry(PooledEntry entry)
        {
            entry.RecipientPlayerIndex = -1;
            entry.FollowTarget = null;
            entry.TrackedWeapon = null;
            entry.StartedAt = 0f;
            entry.ReleaseAt = 0f;
            entry.Surface = TrackSurfaceKind.Unclassified;
            entry.ScrubStrength = 0f;
            entry.InitialScale = 1f;
            entry.Origin = Vector3.zero;
            entry.Motion = CombatMotion.None;
            entry.Root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            entry.Root.transform.localScale = Vector3.one;
            for (int i = 0; i < entry.Renderers.Length; i++)
            {
                entry.Elements[i].gameObject.SetActive(false);
                entry.Renderers[i].SetPropertyBlock(null);
            }
        }

        private void DisposeEntry(PooledEntry entry)
        {
            if (entry == null) return;
            for (int i = 0; i < entry.Renderers.Length; i++)
            {
                if (entry.Renderers[i] == null) continue;
                visualStyle.UnregisterRenderer(entry.Renderers[i]);
                RegisteredSourceRendererCount--;
            }
        }

        private static Color CollisionColor(TrackSurfaceKind surface) => surface switch
        {
            TrackSurfaceKind.Metal => new Color(1f, .62f, .12f),
            TrackSurfaceKind.CuttingMat => new Color(.62f, .78f, .58f),
            TrackSurfaceKind.Foam => new Color(1f, .82f, .38f),
            TrackSurfaceKind.Cardboard => new Color(.72f, .46f, .24f),
            TrackSurfaceKind.Rubber => new Color(.36f, .38f, .42f),
            TrackSurfaceKind.VehicleContact => new Color(.82f, .92f, 1f),
            _ => new Color(.7f, .5f, .3f)
        };

        private static int WorldRecipient(int presentationSubjectId) => -Mathf.Max(0, presentationSubjectId) - 2;

        private static Material CreateEffectMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material material = new(shader)
            {
                name = "Local Race Shared VFX",
                color = Color.white,
                enableInstancing = true,
                hideFlags = HideFlags.DontSave
            };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .15f);
            material.EnableKeyword("_EMISSION");
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", Color.white * .2f);
            return material;
        }

        private static void ValidateDensity(VfxDensityLevel level)
        {
            if (!Enum.IsDefined(typeof(VfxDensityLevel), level)) throw new ArgumentOutOfRangeException(nameof(level));
        }

        private static void DestroyOwned(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        private void OnEnable()
        {
            if (!configured) return;
            if (weapons != null) weapons.SetExternalTransientVfxOwner(true);
            Subscribe();
        }

        private void OnDisable()
        {
            if (!configured) return;
            ClearActiveEffects();
            Unsubscribe();
            if (weapons != null) weapons.SetExternalTransientVfxOwner(false);
        }

        private void OnDestroy()
        {
            if (!configured) return;
            Unsubscribe();
            ClearActiveEffects();
            if (weapons != null) weapons.SetExternalTransientVfxOwner(false);
            for (int i = 0; i < pools.Length; i++)
            {
                pools[i]?.Dispose();
                pools[i] = null;
            }
            if (effectMaterial != null) DestroyOwned(effectMaterial);
            if (vfxRoot != null) DestroyOwned(vfxRoot);
            configured = false;
        }
    }
}
