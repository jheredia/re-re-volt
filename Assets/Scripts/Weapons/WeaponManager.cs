using System;
using System.Collections.Generic;
using AI;
using Core;
using Presentation;
using UnityEngine;
using Vehicle;

namespace Weapons
{
    /// <summary>Only combat authority: inventory, active simulation time, weapons, effects, and cleanup.</summary>
    public sealed class WeaponManager : MonoBehaviour
    {
        // Source-renderer budgets exclude controller-owned Full Ink outline renderers.
        public const int BoltLiveRendererBudget = 5;
        public const int OilLiveRendererBudget = 4;
        public const int BoltDisruptionRendererBudget = 3;
        public const int OilDisruptionRendererBudget = 3;
        public const int BurstRendererBudget = 3;

        [SerializeField, Min(0f)] private float fireCooldown = (float)CombatTuning.FireCooldown;
        [SerializeField, Min(.1f)] private float projectileSpeed = CombatTuning.BoltSpeed;
        [SerializeField, Min(.1f)] private float projectileLifetime = CombatTuning.BoltLifetime;
        [SerializeField, Min(.05f)] private float projectileRadius = CombatTuning.BoltRadius;
        [SerializeField, Min(0f)] private float impactDuration = BoltImpactResponse.DisruptionSeconds;
        [SerializeField, Min(0f)] private float impactVelocityChange = BoltImpactResponse.MaximumSpeedLoss;
        [SerializeField, Range(0f, 1f)] private float impactMotorMultiplier = BoltImpactResponse.MotorMultiplier;
        [SerializeField, Range(0f, 1f)] private float impactSteeringMultiplier = CombatTuning.BoltSteeringMultiplier;
        [SerializeField, Min(.1f)] private float oilLifetime = CombatTuning.OilLifetime;
        [SerializeField, Min(.1f)] private float oilRadius = CombatTuning.OilRadius;
        [SerializeField, Min(0f)] private float oilArmingDelay = CombatTuning.OilArmingDelay;
        [SerializeField, Min(0f)] private float oilShooterGrace = CombatTuning.OilShooterGrace;
        [SerializeField, Min(0f)] private float oilDuration = CombatTuning.OilDuration;
        [SerializeField, Range(0f, 1f)] private float oilGripMultiplier = CombatTuning.OilGripMultiplier;
        [SerializeField, Range(0f, 1f)] private float oilMotorMultiplier = CombatTuning.OilMotorMultiplier;
        [SerializeField, Range(0f, 1f)] private float oilSteeringMultiplier = CombatTuning.OilSteeringMultiplier;
        [SerializeField, Min(0f)] private float recoveryGrace = CombatTuning.RecoveryGrace;
        [SerializeField, Min(1)] private int maximumLiveWeapons = 16;
        [SerializeField, Min(1)] private int maximumFeedbackEffects = 16;
        [SerializeField, Min(.1f)] private float feedbackLifetime = .45f;

        private class RacerCombat
        {
            internal VehicleController Vehicle;
            internal VehicleRecovery Recovery;
            internal RacerState Racer;
            internal int Slot;
            internal double ImpactUntil, OilUntil, SpinnerSlipUntil, SafeUntil;
            internal Action OnRecovered;
            internal GameObject Feedback;
        }

        private sealed class PlayerCombat : RacerCombat
        {
            internal LocalPlayer Player;
            internal readonly CombatInventory Inventory = new();
        }

        private sealed class Burst
        {
            internal GameObject Visual;
            internal double Until;
        }

        private Func<int, WeaponKind> drawPickup;
        private readonly List<PickupSpawner> spawners = new();
        private readonly List<LiveCombatWeapon> liveWeapons = new();
        private readonly List<Burst> bursts = new();
        private readonly PlayerCombat[] players = new PlayerCombat[LocalPlayerRules.MaximumPlayers];
        private readonly RacerCombat[] bots = new RacerCombat[LocalPlayerRules.MaximumPlayers - 1];
        private IReadOnlyList<PickupSpawner> spawnerView;
        private IReadOnlyList<LiveCombatWeapon> weaponView;
        private RaceManager race;
        private VehicleManager vehicles;
        private AIManager ai;
        private LocalRacePresentation presentation;
        private LayerMask drivableMask;
        private bool configured, subscribed;
        private bool externalTransientVfxOwner;
        private GameObject combatRoot;

        public double SimulationTime { get; private set; }
        public IReadOnlyList<PickupSpawner> Pickups => spawnerView ??= spawners.AsReadOnly();
        public IReadOnlyList<LiveCombatWeapon> LiveWeapons => weaponView ??= liveWeapons.AsReadOnly();
        public int FeedbackCount => bursts.Count;
        public int FeedbackCapacity => maximumFeedbackEffects;
        public int LiveWeaponCapacity => maximumLiveWeapons;
        public int FeedbackSourceRendererCapacity =>
            maximumFeedbackEffects * BurstRendererBudget +
            LocalPlayerRules.MaximumPlayers * BoltDisruptionRendererBudget;
        public int LiveWeaponSourceRendererCapacity => maximumLiveWeapons * BoltLiveRendererBudget;
        public float FeedbackLifetime => feedbackLifetime;
        public int DisruptionFeedbackCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < players.Length; i++)
                    if (players[i]?.Feedback != null) count++;
                return count;
            }
        }
        public event Action<LocalPlayer, WeaponKind> WeaponCollected;
        public event Action<LocalPlayer, WeaponKind> WeaponFired;
        public event Action<LocalPlayer, WeaponKind> WeaponHit;
        public event Action<WeaponSpawnedPresentationPayload> WeaponPresentationSpawned;
        public event Action<LiveCombatWeapon> WeaponPresentationRemoved;
        public event Action<WeaponResolvedPresentationPayload> WeaponPresentationResolved;
        public event Action<PickupAcquiredPresentationPayload> PickupPresentationAcquired;
        public event Action CombatCleared;
        internal CombatWeaponArt Art { get; private set; }

        // Runtime triggers only, between checkpoints and clear of their recovery search lanes.
        public static Vector3 GetPickupPosition(int index) => PrototypeCircuitBuilder.GetPickupPosition(index);

        /// <summary>Matches combat pickups and surface probes to the selected idle-session track.</summary>
        public bool TryReconfigureTrack(LayerMask groundMask, IReadOnlyList<Vector3> pickupPositions)
        {
            if (!configured || race == null || race.CurrentState != RaceManager.RaceState.Idle ||
                pickupPositions == null)
                return false;
            ClearAllWeapons();
            drivableMask = groundMask;
            for (int i = spawners.Count - 1; i >= pickupPositions.Count; i--)
            {
                PickupSpawner spawner = spawners[i];
                spawners.RemoveAt(i);
                if (spawner == null) continue;
                spawner.gameObject.SetActive(false);
                Destroy(spawner.gameObject);
            }

            for (int i = 0; i < spawners.Count; i++)
                if (spawners[i] != null) spawners[i].transform.position = pickupPositions[i];
            for (int i = spawners.Count; i < pickupPositions.Count; i++)
                AddPickup(i, pickupPositions[i]);
            return true;
        }

        public void Configure(RaceManager raceManager, VehicleManager roster,
            LocalRacePresentation hud, LayerMask groundMask, VisualStyleController visualStyleController = null,
            AIManager aiRoster = null, Func<int, WeaponKind> drawPickup = null)
        {
            if (configured) throw new InvalidOperationException("Combat is already configured.");
            if (raceManager == null || roster == null || hud == null) throw new ArgumentNullException();
            race = raceManager;
            vehicles = roster;
            ai = aiRoster;
            presentation = hud;
            drivableMask = groundMask;
            this.drawPickup = drawPickup;
            Art = new CombatWeaponArt(visualStyleController);
            combatRoot = new GameObject("Stage4_RuntimeCombat");
            combatRoot.transform.SetParent(transform, false);
            for (int i = 0; i < 4; i++)
                AddPickup(i, GetPickupPosition(i));
            configured = true;
            if (isActiveAndEnabled) Subscribe();
        }

        private void AddPickup(int index, Vector3 position)
        {
            GameObject point = new GameObject($"Pickup_{index + 1}");
            point.transform.SetParent(combatRoot.transform, false);
            point.transform.position = position;
            PickupSpawner spawner = point.AddComponent<PickupSpawner>();
            spawners.Add(spawner);
            spawner.Configure(this, index, drawPickup);
        }

        private void OnEnable()
        {
            if (!configured) return;
            combatRoot.SetActive(true);
            Subscribe();
        }

        private void Subscribe()
        {
            if (subscribed) return;
            race.RaceStateChanged += OnRaceStateChanged;
            race.RacerFinished += OnRacerFinished;
            vehicles.PlayerJoined += OnPlayerJoined;
            vehicles.PlayerLeft += OnPlayerLeft;
            vehicles.FireRequested += OnFireRequested;
            if (ai != null)
            {
                ai.BotPresentationAdded += OnBotAdded;
                ai.BotPresentationRemoving += OnBotRemoving;
            }
            subscribed = true;
            foreach (LocalPlayer player in vehicles.Players) OnPlayerJoined(player);
            if (ai != null)
                for (int i = 0; i < ai.Drivers.Count; i++)
                {
                    AIDriverController driver = ai.Drivers[i];
                    if (driver != null)
                        RegisterBot(i, driver.GetComponent<VehicleController>(), driver.GetComponent<VehicleRecovery>());
                }
        }

        private void OnPlayerJoined(LocalPlayer player)
        {
            if (players[player.PlayerIndex] != null) return;
            PlayerCombat state = new()
            {
                Player = player,
                Vehicle = player.Vehicle,
                Racer = player.Racer,
                Recovery = player.Recovery,
                Slot = player.PlayerIndex
            };
            WatchRecovery(state);
            players[player.PlayerIndex] = state;
            PublishSlot(state);
        }

        private void OnBotAdded(AIVehiclePresentationHandle handle) =>
            RegisterBot(handle.BotIndex, handle.Vehicle, handle.Recovery);

        private void RegisterBot(int index, VehicleController vehicle, VehicleRecovery recovery)
        {
            if (bots[index] != null || vehicle == null || recovery == null ||
                !race.TryGetRacer(vehicle.gameObject, out RacerState racer)) return;
            RacerCombat state = new()
            {
                Vehicle = vehicle,
                Recovery = recovery,
                Racer = racer,
                Slot = players.Length + index
            };
            bots[index] = state;
            WatchRecovery(state);
        }

        private void OnBotRemoving(AIVehiclePresentationHandle handle) => RemoveBot(handle.BotIndex);

        private void RemoveBot(int index)
        {
            RacerCombat state = bots[index];
            if (state == null) return;
            ClearDisruption(state);
            if (state.Recovery != null) state.Recovery.Recovered -= state.OnRecovered;
            bots[index] = null;
        }

        private void WatchRecovery(RacerCombat state)
        {
            state.OnRecovered = () => Recover(state);
            state.Recovery.Recovered += state.OnRecovered;
        }

        private void OnPlayerLeft(int index)
        {
            PlayerCombat state = players[index];
            if (state == null) return;
            ClearPlayer(state);
            if (state.Player.Recovery != null) state.Player.Recovery.Recovered -= state.OnRecovered;
            players[index] = null;
        }

        public WeaponKind HeldWeapon(int index) => index >= 0 && index < players.Length
            ? players[index]?.Inventory.Held ?? WeaponKind.None : WeaponKind.None;

        private bool CanSimulate
        {
            get
            {
                if (!isActiveAndEnabled || !configured || !race.RaceRunning || Time.timeScale <= 0f || !vehicles.isActiveAndEnabled)
                    return false;
                foreach (LocalPlayer player in vehicles.Players)
                    if (!player.IsConnected || (!player.Racer.IsFinished && player.Input.GameplaySuspended)) return false;
                return true;
            }
        }

        private bool CanParticipate(PlayerCombat state) => state != null && CanSimulate &&
            state.Player.Vehicle != null && state.Player.Vehicle.isActiveAndEnabled &&
            state.Player.Input.isActiveAndEnabled && !state.Player.Input.GameplaySuspended &&
            state.Player.IsConnected && !state.Player.Racer.IsFinished;

        private RacerCombat ResolveRacer(Collider collider)
        {
            Rigidbody body = collider != null ? collider.attachedRigidbody : null;
            if (body == null) return null;
            for (int i = 0; i < players.Length; i++)
                if (players[i]?.Vehicle != null && players[i].Vehicle.gameObject == body.gameObject) return players[i];
            for (int i = 0; i < bots.Length; i++)
                if (bots[i]?.Vehicle != null && bots[i].Vehicle.gameObject == body.gameObject) return bots[i];
            return null;
        }

        internal LocalPlayer ResolvePlayer(Collider collider) => (ResolveRacer(collider) as PlayerCombat)?.Player;
        internal int ResolveTargetSlot(Collider collider) => ResolveRacer(collider)?.Slot ?? -1;
        internal int TargetSlotCount => players.Length + bots.Length;

        internal void TryCollect(PickupSpawner spawner, Collider collider)
        {
            LocalPlayer player = ResolvePlayer(collider);
            if (player == null || !spawners.Contains(spawner)) return;
            PlayerCombat state = players[player.PlayerIndex];
            if (!CanParticipate(state) || SimulationTime < state.SafeUntil || !spawner.TryCollect(state.Inventory)) return;
            PublishSlot(state);
            ShowBurst(spawner.transform.position, state.Inventory.Held);
            PublishPickupPresentation(new PickupAcquiredPresentationPayload(spawner.PickupIndex, player,
                state.Inventory.Held, spawner.transform.position));
            WeaponCollected?.Invoke(player, state.Inventory.Held);
        }

        private void OnFireRequested(LocalPlayer player)
        {
            PlayerCombat state = players[player.PlayerIndex];
            if (state == null || state.Player != player || !CanParticipate(state) ||
                !state.Inventory.CanFire(SimulationTime) || liveWeapons.Count >= maximumLiveWeapons) return;
            WeaponKind kind = state.Inventory.Held;
            if (WeaponCatalog.AttachesToCar(kind))
                foreach (LiveCombatWeapon active in liveWeapons)
                    if (active != null && active.Kind == kind && active.Shooter == player) return;

            if (!CombatWeaponPlacement.TryPrepare(player.Vehicle, kind, drivableMask, out CombatWeaponLaunch launch,
                projectileRadius, projectileSpeed, projectileLifetime, oilRadius)) return;
            if (!state.Inventory.TryFire(SimulationTime, fireCooldown, out kind)) return;

            string label = kind switch
            {
                WeaponKind.Bolt => "Firework",
                WeaponKind.Oil => "Oil",
                WeaponKind.Spinner => "Spinner",
                _ => CombatLabels.Name(kind)
            };
            GameObject weaponObject = new GameObject("Live " + label);
            weaponObject.transform.SetParent(combatRoot.transform, false);
            weaponObject.transform.SetPositionAndRotation(launch.Position,
                CombatWeaponArt.LiveRotation(kind, launch.Direction));
            LiveCombatWeapon weapon = weaponObject.AddComponent<LiveCombatWeapon>();
            weapon.Initialize(this, player, kind, launch, oilLifetime, oilRadius, oilArmingDelay, oilShooterGrace);
            liveWeapons.Add(weapon);
            Transform motionPart = Art.BuildLive(weapon.transform, kind, oilRadius, out Transform detail);
            weapon.SetMotionParts(motionPart, detail);
            if (launch.Flight != null || weapon.IsAttachment)
                weaponObject.AddComponent<NearCameraPresentationOccludable>()
                    .Configure(NearCameraOcclusionKind.CombatOrPickup, player.Vehicle.transform);
            PublishSlot(state);
            PublishWeaponSpawned(new WeaponSpawnedPresentationPayload(weapon, player, kind, launch.Position, launch.Direction));
            WeaponFired?.Invoke(player, kind);
        }

        private void FixedUpdate()
        {
            if (!CanSimulate) return;
            float delta = Time.fixedDeltaTime;
            SimulationTime += delta;
            foreach (PickupSpawner spawner in spawners) spawner.Step(delta);
            for (int i = liveWeapons.Count - 1; i >= 0; i--)
            {
                LiveCombatWeapon weapon = liveWeapons[i];
                if (weapon != null && weapon.Step(delta)) continue;
                RemoveWeapon(i);
            }
            foreach (PlayerCombat state in players) StepDisruption(state, delta);
            foreach (RacerCombat state in bots) StepDisruption(state, delta);
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                Burst burst = bursts[i];
                if (SimulationTime >= burst.Until || burst.Visual == null)
                {
                    if (burst.Visual != null)
                    {
                        UnregisterVisualTree(burst.Visual);
                        Destroy(burst.Visual);
                    }
                    bursts.RemoveAt(i);
                }
                else burst.Visual.transform.localScale = Vector3.one * (float)(.3f + 2f * (1f - (burst.Until - SimulationTime) / feedbackLifetime));
            }
        }

        private void StepDisruption(RacerCombat state, float delta)
        {
            if (state?.Vehicle == null ||
                (state.ImpactUntil == 0 && state.OilUntil == 0 && state.SpinnerSlipUntil == 0)) return;
            if (SimulationTime >= state.OilUntil && SimulationTime >= state.ImpactUntil)
            {
                state.ImpactUntil = state.OilUntil = 0;
                ReleaseDisruptionFeedback(state);
            }
            if (SimulationTime >= state.SpinnerSlipUntil) state.SpinnerSlipUntil = 0;
            ApplyCombatModifiers(state);
            if (state.Feedback != null) state.Feedback.transform.Rotate(Vector3.up, 180f * delta);
        }

        internal bool TryHit(LiveCombatWeapon source, Collider collider, out LocalPlayer target)
        {
            RacerCombat state = ResolveRacer(collider);
            PlayerCombat playerState = state as PlayerCombat;
            target = playerState?.Player;
            if (state?.Vehicle == null || !state.Vehicle.isActiveAndEnabled || state.Racer.IsFinished ||
                SimulationTime < state.SafeUntil || (playerState != null && !CanParticipate(playerState))) return false;
            Rigidbody body = collider.attachedRigidbody;
            if (source.Kind == WeaponKind.Spinner)
            {
                if (!source.TryBump(body)) return false;
                state.SpinnerSlipUntil = SimulationTime + CombatTuning.SpinnerGripDuration;
                ApplyCombatModifiers(state);
            }
            else if (source.Kind == WeaponKind.PoolNoodle || source.Kind == WeaponKind.DecoyBox)
            {
                if (!source.TryUtilityBump(collider)) return false;
                ShowBurst(collider.ClosestPoint(source.Position), source.Kind);
            }
            else
            {
                if (source.Kind == WeaponKind.Bolt)
                {
                    state.ImpactUntil = SimulationTime + impactDuration;
                    body.linearVelocity = BoltImpactResponse.VelocityAfterHit(body.linearVelocity, impactVelocityChange);
                }
                else state.OilUntil = SimulationTime + oilDuration;
                ApplyCombatModifiers(state);
                ReleaseDisruptionFeedback(state);
                state.Feedback = new GameObject("Combat disruption feedback");
                state.Feedback.transform.SetParent(state.Vehicle.transform, false);
                Art.BuildDisruption(state.Feedback.transform, source.Kind);
                ShowBurst(state.Vehicle.transform.position + Vector3.up * .7f, source.Kind);
            }

            if (target != null)
            {
                presentation?.ShowCombatCallout(target.PlayerIndex,
                    CombatLabels.ReceivedHit(source.Kind));
                WeaponHit?.Invoke(target, source.Kind);
            }
            if (source.Shooter != target)
                presentation?.ShowCombatCallout(source.Shooter.PlayerIndex,
                    CombatLabels.LandedHit(source.Kind));
            return true;
        }

        private void ApplyCombatModifiers(RacerCombat state)
        {
            bool oil = SimulationTime < state.OilUntil;
            bool impact = SimulationTime < state.ImpactUntil;
            bool spinnerSlip = SimulationTime < state.SpinnerSlipUntil;
            float grip = Mathf.Min(oil ? oilGripMultiplier : 1f, spinnerSlip ? CombatTuning.SpinnerGripMultiplier : 1f);
            state.Vehicle.SetCombatModifiers(grip,
                impact ? impactMotorMultiplier : oil ? oilMotorMultiplier : 1f,
                Mathf.Min(impact ? impactSteeringMultiplier : 1f, oil ? oilSteeringMultiplier : 1f));
        }

        internal void NotifyWeaponResolved(LiveCombatWeapon source, LocalPlayer target, Vector3 point,
            Collider collider, bool acceptedHit)
        {
            if (source == null) return;
            if (source.Kind == WeaponKind.Bolt && !acceptedHit && collider != null)
                presentation?.ShowCombatCallout(source.Shooter.PlayerIndex, "BLOCKED");
            PublishWeaponResolved(new WeaponResolvedPresentationPayload(source, source.Shooter, target,
                source.Kind, point, source.Direction, collider, acceptedHit));
        }

        internal void ShowBurst(Vector3 position, WeaponKind kind)
        {
            if (externalTransientVfxOwner) return;
            if (bursts.Count >= maximumFeedbackEffects) return;
            GameObject visual = new GameObject(CombatLabels.Name(kind) + " impact pulse");
            visual.transform.SetParent(combatRoot.transform, false);
            visual.transform.localScale = Vector3.one * .3f;
            visual.transform.position = position;
            Art.BuildBurst(visual.transform, kind);
            bursts.Add(new Burst { Visual = visual, Until = SimulationTime + feedbackLifetime });
        }

        private void PublishSlot(PlayerCombat state)
        {
            if (presentation != null) presentation.SetWeaponSlot(state.Player.PlayerIndex,
                CombatLabels.Name(state.Inventory.Held));
        }

        private void Recover(RacerCombat state)
        {
            ClearDisruption(state);
            state.SafeUntil = SimulationTime + recoveryGrace;
            if (state is PlayerCombat player)
                for (int i = liveWeapons.Count - 1; i >= 0; i--)
                    if (liveWeapons[i] != null && liveWeapons[i].IsAttachment && liveWeapons[i].Shooter == player.Player)
                        RemoveWeapon(i);
        }

        private void ClearDisruption(RacerCombat state)
        {
            state.ImpactUntil = state.OilUntil = state.SpinnerSlipUntil = state.SafeUntil = 0;
            if (state.Vehicle != null) state.Vehicle.ClearCombatModifiers();
            ReleaseDisruptionFeedback(state);
        }

        private void ReleaseDisruptionFeedback(RacerCombat state)
        {
            if (state.Feedback != null)
            {
                UnregisterVisualTree(state.Feedback);
                state.Feedback.SetActive(false);
                Destroy(state.Feedback);
            }
            state.Feedback = null;
        }

        private void ClearPlayer(PlayerCombat state)
        {
            state.Inventory.Reset();
            ClearDisruption(state);
            PublishSlot(state);
            for (int i = liveWeapons.Count - 1; i >= 0; i--)
                if (liveWeapons[i] == null || liveWeapons[i].Shooter == state.Player) RemoveWeapon(i);
        }

        private void RemoveWeapon(int index)
        {
            LiveCombatWeapon weapon = liveWeapons[index];
            if (weapon != null)
            {
                weapon.Release();
                PublishWeaponRemoved(weapon);
                UnregisterVisualTree(weapon.gameObject);
                weapon.gameObject.SetActive(false);
                Destroy(weapon.gameObject);
            }
            liveWeapons.RemoveAt(index);
        }

        private void OnRacerFinished(RacerState racer)
        {
            if (racer.IsHuman && racer.PlayerIndex >= 0 && racer.PlayerIndex < players.Length && players[racer.PlayerIndex] != null)
                ClearPlayer(players[racer.PlayerIndex]);
            else
                foreach (RacerCombat bot in bots)
                    if (bot?.Racer == racer) ClearDisruption(bot);
        }

        private void OnRaceStateChanged(RaceManager.RaceState state)
        {
            if (state != RaceManager.RaceState.Racing) ClearAllWeapons();
        }

        /// <summary>Full combat reset, including inventory, pickup sequence, timers, feedback and handling.</summary>
        public void ClearAllWeapons()
        {
            foreach (PlayerCombat state in players) if (state != null) ClearPlayer(state);
            foreach (RacerCombat state in bots) if (state != null) ClearDisruption(state);
            for (int i = liveWeapons.Count - 1; i >= 0; i--) RemoveWeapon(i);
            foreach (Burst burst in bursts)
                if (burst.Visual != null)
                {
                    UnregisterVisualTree(burst.Visual);
                    burst.Visual.SetActive(false);
                    Destroy(burst.Visual);
                }
            bursts.Clear();
            SimulationTime = 0;
            foreach (PickupSpawner spawner in spawners) if (spawner != null) spawner.ResetPickup();
            PublishPresentationEvent(CombatCleared);
        }

        private void PublishWeaponSpawned(WeaponSpawnedPresentationPayload payload)
        {
            try { WeaponPresentationSpawned?.Invoke(payload); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        private void PublishWeaponRemoved(LiveCombatWeapon weapon)
        {
            try { WeaponPresentationRemoved?.Invoke(weapon); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        private void PublishWeaponResolved(WeaponResolvedPresentationPayload payload)
        {
            try { WeaponPresentationResolved?.Invoke(payload); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        private void PublishPickupPresentation(PickupAcquiredPresentationPayload payload)
        {
            try { PickupPresentationAcquired?.Invoke(payload); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        private void PublishPresentationEvent(Action callback)
        {
            try { callback?.Invoke(); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        /// <summary>
        /// Presentation handoff used by the pooled Stage 9B owner. It suppresses only legacy transient bursts;
        /// persistent pickup, live-weapon, disruption, inventory, and combat authority remain unchanged.
        /// </summary>
        public void SetExternalTransientVfxOwner(bool active)
        {
            externalTransientVfxOwner = active;
            if (!active) return;
            foreach (Burst burst in bursts)
                if (burst.Visual != null)
                {
                    UnregisterVisualTree(burst.Visual);
                    burst.Visual.SetActive(false);
                    Destroy(burst.Visual);
                }
            bursts.Clear();
        }

        private void OnDisable()
        {
            if (!configured) return;
            ClearAllWeapons();
            if (subscribed)
            {
                if (ai != null)
                {
                    ai.BotPresentationAdded -= OnBotAdded;
                    ai.BotPresentationRemoving -= OnBotRemoving;
                }
                if (race != null) { race.RaceStateChanged -= OnRaceStateChanged; race.RacerFinished -= OnRacerFinished; }
                if (vehicles != null)
                {
                    vehicles.PlayerJoined -= OnPlayerJoined;
                    vehicles.PlayerLeft -= OnPlayerLeft;
                    vehicles.FireRequested -= OnFireRequested;
                }
            }
            subscribed = false;
            for (int i = 0; i < players.Length; i++) OnPlayerLeft(i);
            for (int i = 0; i < bots.Length; i++) RemoveBot(i);
            if (combatRoot != null) combatRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (combatRoot != null)
            {
                UnregisterVisualTree(combatRoot);
                Destroy(combatRoot);
            }
        }

        internal void UnregisterVisualTree(GameObject visualRoot) => Art?.UnregisterTree(visualRoot);
    }
}
