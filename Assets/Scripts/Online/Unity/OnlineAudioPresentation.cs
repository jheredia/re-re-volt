using System;
using AudioPresentation;
using Core;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using Weapons;
using Vehicle;

namespace ReReVolt.Online.Unity
{
    /// <summary>
    /// Peer-local cue adapter. It borrows the offline session's bounded central 2D mix;
    /// accepted snapshots are observations, never an audio-driven gameplay authority.
    /// </summary>
    public sealed class OnlineAudioPresentation : MonoBehaviour
    {
        private readonly uint[] localRacers = new uint[4];
        private readonly int[] localSlots = new int[4];
        private readonly int[] completedLaps = new int[4];
        private readonly VehicleFamilyId[] families = new VehicleFamilyId[4];
        private readonly WeaponKind[] held = new WeaponKind[4];
        private readonly uint[] recovery = new uint[4];
        private readonly float[] lastSpeed = new float[4];
        private readonly float[] lastVerticalSpeed = new float[4];
        private readonly bool[] wasGrounded = new bool[4];
        private RcAudioPresentation audio;
        private OnlineRaceMessageRouting routing;
        private OnlineLocalInputSender driverInput;
        private OnlineRaceHostWorld hostWorld;
        private OnlineRaceClientPresentation clientPresentation;
        private ulong epoch, lastSequence;
        private uint round, lastWeaponId, lastEventId;
        private string trackId;
        private int localCount, lastCountdown, totalLaps;
        private float lastElapsed;
        private DrivingPhase lastPhase;
        private bool hasSnapshot, ownsAudio;

        public int LocalRacerCount => localCount;

        public void Initialize(LobbySnapshot roster, string localPeer, RcAudioPresentation sessionAudio, TrackDefinition trackDefinition = null)
        {
            if (ownsAudio || roster?.Racers == null || roster.Round == 0 ||
                string.IsNullOrWhiteSpace(localPeer) || sessionAudio == null || !sessionAudio.IsConfigured)
                throw new ArgumentException("A configured audio session and locked local roster are required.");
            for (int i = 0; i < roster.Racers.Length; i++)
            {
                LobbyRacer racer = roster.Racers[i];
                if (racer == null || racer.Bot || !string.Equals(racer.Peer, localPeer, StringComparison.Ordinal)) continue;
                if (localCount >= localRacers.Length) throw new ArgumentException("Too many local racers.", nameof(roster));
                int insertion = localCount;
                while (insertion > 0 && localSlots[insertion - 1] > racer.Slot)
                {
                    localSlots[insertion] = localSlots[insertion - 1];
                    localRacers[insertion] = localRacers[insertion - 1];
                    families[insertion] = families[insertion - 1];
                    insertion--;
                }
                localSlots[insertion] = racer.Slot;
                localRacers[insertion] = racer.Id;
                families[insertion] = (VehicleFamilyId)racer.VehicleFamily;
                localCount++;
            }
            if (localCount == 0) throw new ArgumentException("An online audio peer must own a human racer.", nameof(roster));
            epoch = roster.Epoch;
            round = roster.Round;
            trackId = roster.TrackId;
            totalLaps = OnlineLobbyProtocol.TryResolveRoundTrack(roster, trackDefinition, out TrackDefinition track) && track.RaceFormat == TrackRaceFormat.Circuit
                ? Mathf.Max(0, roster.LapOverride > 0 ? roster.LapOverride : track.LapCount) : 0;
            audio = sessionAudio;
            try
            {
                audio.BeginOnlineRound(localCount);
                ownsAudio = true;
            }
            catch { Shutdown(); throw; }
        }

        public void Bind(OnlineRaceMessageRouting messageRouting)
        {
            if (!ownsAudio || routing != null || messageRouting == null)
                throw new InvalidOperationException("Initialize the online audio adapter before binding a router.");
            routing = messageRouting;
            if (routing.IsHost) routing.HostSnapshotPublished += ApplySnapshot;
            else
            {
                routing.SnapshotAccepted += ApplySnapshot;
                if (routing.LatestSnapshot != null) ApplySnapshot(routing.LatestSnapshot);
            }
        }

        internal void ConfigureDrivingFeedback(OnlineLocalInputSender input, OnlineRaceHostWorld host,
            OnlineRaceClientPresentation client)
        {
            driverInput = input;
            hostWorld = host;
            clientPresentation = client;
        }

        public void ApplySnapshot(DrivingWorldSnapshot snapshot)
        {
            if (!ownsAudio || snapshot?.Racers == null || snapshot.Weapons == null ||
                snapshot.CombatEvents == null || snapshot.Epoch != epoch || snapshot.Round != round ||
                !string.Equals(snapshot.TrackId, trackId, StringComparison.Ordinal) ||
                snapshot.Sequence <= lastSequence) return;

            bool first = !hasSnapshot;
            if (snapshot.Phase == DrivingPhase.Countdown && snapshot.Countdown > 0 &&
                (first || snapshot.Countdown != lastCountdown)) audio.TryPlayCue(AudioCueId.Countdown);
            else if (!first && lastPhase == DrivingPhase.Countdown && snapshot.Phase == DrivingPhase.Racing)
                audio.TryPlayCue(AudioCueId.Go);
            else if (!first && lastPhase != DrivingPhase.Results && snapshot.Phase == DrivingPhase.Results)
                audio.TryPlayCue(AudioCueId.Finish);

            bool finalLap = false;
            for (int i = 0; i < localCount; i++)
            {
                for (int j = 0; j < snapshot.Racers.Length; j++)
                {
                    DrivingRacerState state = snapshot.Racers[j];
                    if (state.RacerId != localRacers[i]) continue;
                    audio.SetOnlineEngineTelemetry(i, state.SpeedKph, state.EngineRpm, families[i]);
                    CaptureDrive(i, state, snapshot.Phase == DrivingPhase.Racing && state.FinishPosition == 0,
                        snapshot.Elapsed - lastElapsed, !first && lastPhase == DrivingPhase.Racing);
                    if (!first && snapshot.Phase == DrivingPhase.Racing && totalLaps > 1 && state.FinishPosition == 0 &&
                        completedLaps[i] < state.CompletedLaps && state.CompletedLaps == totalLaps - 1)
                        audio.TryPlayPlayerCue(AudioCueId.FinalLap, i);
                    completedLaps[i] = state.CompletedLaps;
                    finalLap |= totalLaps > 1 && state.CompletedLaps == totalLaps - 1 && state.FinishPosition == 0;
                    if (!first && snapshot.Phase == DrivingPhase.Racing)
                    {
                        if (state.RecoveryRevision > recovery[i]) audio.TryPlayPlayerCue(AudioCueId.Recovery, i);
                        if (held[i] == WeaponKind.None && state.HeldWeapon != WeaponKind.None)
                            audio.TryPlayPlayerCue(AudioCueId.Pickup, i);
                    }
                    held[i] = state.HeldWeapon;
                    recovery[i] = state.RecoveryRevision;
                    break;
                }
            }

            for (int i = 0; i < snapshot.Weapons.Length; i++)
            {
                DrivingWeaponState weapon = snapshot.Weapons[i];
                if (!first && weapon.Id > lastWeaponId && TryLocalIndex(weapon.ShooterId, out int slot) &&
                    snapshot.Phase == DrivingPhase.Racing)
                    audio.TryPlayPlayerCue(RcAudioCueData.WeaponLaunch(weapon.Kind), slot);
                lastWeaponId = Math.Max(lastWeaponId, weapon.Id);
            }
            for (int i = 0; i < snapshot.CombatEvents.Length; i++)
            {
                DrivingCombatEvent effect = snapshot.CombatEvents[i];
                if (!first && effect.Id > lastEventId && snapshot.Phase == DrivingPhase.Racing)
                {
                    if (effect.Kind == DrivingCombatEventKind.Hit &&
                        (TryLocalIndex(effect.TargetId, out int listener) || TryLocalIndex(effect.ShooterId, out listener)))
                        audio.TryPlayWeaponContact(effect.Weapon, listener, true);
                    else if ((effect.Kind == DrivingCombatEventKind.WorldImpact ||
                              effect.Kind == DrivingCombatEventKind.FuseExpired) &&
                        effect.Weapon is WeaponKind.Bolt or WeaponKind.Oil or WeaponKind.Spinner &&
                        TryLocalIndex(effect.ShooterId, out int shooter))
                        audio.TryPlayWeaponContact(effect.Weapon, shooter, false);
                    else if (effect.Kind == DrivingCombatEventKind.WallGrind && TryLocalIndex(effect.ShooterId, out int scraping))
                        audio.PresentScrape(scraping, lastSpeed[scraping]);
                }
                lastEventId = Math.Max(lastEventId, effect.Id);
            }
            audio.SetOnlineSoundState(snapshot.Phase switch
            {
                DrivingPhase.Countdown => RaceManager.RaceState.Countdown,
                DrivingPhase.Racing => RaceManager.RaceState.Racing,
                DrivingPhase.Results => RaceManager.RaceState.Finished,
                _ => RaceManager.RaceState.Idle
            }, finalLap);
            lastSequence = snapshot.Sequence;
            lastPhase = snapshot.Phase;
            lastCountdown = snapshot.Countdown;
            lastElapsed = snapshot.Elapsed;
            hasSnapshot = true;
        }

        private void CaptureDrive(int slot, DrivingRacerState state, bool driving, float interval, bool continuing)
        {
            if (hostWorld != null && hostWorld.TryGetVehicle(state.RacerId, out VehicleController hostVehicle))
            {
                audio.SetOnlineDriveState(slot, driving, 0f, 0f, false, default, 0f, 0f, hostVehicle);
                lastSpeed[slot] = state.SpeedKph;
                return;
            }

            TrackSurfaceKind surface = TrackSurfaceKind.Unclassified;
            bool grounded = clientPresentation != null && clientPresentation.TryGetRoadAudioSurface(state.RacerId, out surface) ||
                state.TireScrubDepth > 0;
            float load = 0f, brake = 0f, driftSlip = 0f, brakeSlip = 0f;
            bool continuousSample = driving && continuing && interval is > .012f and < .24f && state.RecoveryRevision == recovery[slot];
            if (driving)
            {
                float throttle = 0f;
                driverInput?.ReadAudioIntent(state.RacerId, out throttle, out brake);
                Vector3 velocity = new(state.Velocity.X, state.Velocity.Y, state.Velocity.Z);
                Quaternion orientation = new(state.Rotation.X, state.Rotation.Y, state.Rotation.Z, state.Rotation.W);
                float longitudinal = Vector3.Dot(velocity, orientation * Vector3.forward);
                if (Mathf.Abs(longitudinal) > 1.1f && throttle * longitudinal < 0f)
                    brake = Mathf.Max(brake, Mathf.Abs(throttle));
                load = Mathf.Abs(throttle) * (grounded ? 1f : .65f);
                if (state.TireScrubDepth > 0)
                {
                    float lateral = Mathf.Abs(Vector3.Dot(velocity, orientation * Vector3.right));
                    driftSlip = Mathf.InverseLerp(.35f, 5.8f, lateral);
                    float deceleration = continuousSample ? (lastSpeed[slot] - state.SpeedKph) / (3.6f * interval) : 0f;
                    brakeSlip = Mathf.InverseLerp(1.4f, 12f, deceleration) * brake;
                }
                if (continuousSample && grounded && wasGrounded[slot] && state.SpeedKph > 9f && lastVerticalSpeed[slot] < -.75f)
                {
                    float rebound = state.Velocity.Y - lastVerticalSpeed[slot];
                    if (rebound > 1.45f) audio.PresentSuspension(slot, Mathf.InverseLerp(1.45f, 5f, rebound));
                }
            }
            audio.SetOnlineDriveState(slot, driving, load, brake, grounded, surface, driftSlip, brakeSlip);
            lastSpeed[slot] = state.SpeedKph;
            lastVerticalSpeed[slot] = state.Velocity.Y;
            wasGrounded[slot] = grounded;
        }

        private bool TryLocalIndex(uint racerId, out int index)
        {
            for (int i = 0; i < localCount; i++)
                if (localRacers[i] == racerId) { index = i; return true; }
            index = -1;
            return false;
        }

        public void Shutdown()
        {
            if (routing != null)
            {
                routing.HostSnapshotPublished -= ApplySnapshot;
                routing.SnapshotAccepted -= ApplySnapshot;
            }
            routing = null;
            driverInput = null;
            hostWorld = null;
            clientPresentation = null;
            if (ownsAudio && audio != null) audio.EndOnlineRound();
            audio = null;
            ownsAudio = false;
            Array.Clear(localRacers, 0, localRacers.Length);
            Array.Clear(localSlots, 0, localSlots.Length);
            Array.Clear(completedLaps, 0, completedLaps.Length);
            Array.Clear(held, 0, held.Length);
            Array.Clear(recovery, 0, recovery.Length);
            Array.Clear(lastSpeed, 0, lastSpeed.Length);
            Array.Clear(lastVerticalSpeed, 0, lastVerticalSpeed.Length);
            Array.Clear(wasGrounded, 0, wasGrounded.Length);
            epoch = lastSequence = 0;
            round = lastWeaponId = lastEventId = 0;
            trackId = null;
            localCount = lastCountdown = 0;
            lastElapsed = 0f;
            hasSnapshot = false;
        }

        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
