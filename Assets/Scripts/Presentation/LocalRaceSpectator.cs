using System;
using AI;
using Core;
using UnityEngine;
using UnityEngine.InputSystem;
using Vehicle;

namespace Presentation
{
    /// <summary>Retargets only a finished local racer's existing viewport to an unfinished car.</summary>
    [DisallowMultipleComponent]
    public sealed class LocalRaceSpectator : MonoBehaviour
    {
        internal static float FinishHoldSeconds => CameraFeedbackTuning.Shared.finish.pointToPointHoldSeconds;
        private RaceManager race;
        private VehicleManager humans;
        private AIManager bots;
        private readonly RacerState[] selectedTargets = new RacerState[LocalPlayerRules.MaximumPlayers];
        private readonly RacerState[] watchedTargets = new RacerState[LocalPlayerRules.MaximumPlayers];
        private bool subscribed;

        public void Configure(RaceManager raceManager, VehicleManager humanRoster, AIManager botRoster)
        {
            if (raceManager == null || humanRoster == null || botRoster == null)
                throw new ArgumentNullException();
            Unsubscribe();
            race = raceManager;
            humans = humanRoster;
            bots = botRoster;
            if (isActiveAndEnabled) Subscribe();
        }

        private void OnEnable() => Subscribe();
        private void OnDisable() => Unsubscribe();
        private void OnDestroy() => Unsubscribe();

        private void Update()
        {
            if (race == null || race.CurrentState != RaceManager.RaceState.Racing ||
                Time.timeScale <= 0f || humans == null) return;
            foreach (LocalPlayer owner in humans.Players)
            {
                if (race.RaceFormat == TrackRaceFormat.PointToPoint && owner.Racer.IsFinished &&
                    watchedTargets[owner.PlayerIndex] == null && !IsHoldingFinish(race, owner.Racer))
                    RefreshFinishedViews();
                if (!owner.Racer.IsFinished || !owner.IsConnected || !owner.User.valid) continue;
                foreach (InputDevice device in owner.User.pairedDevices)
                {
                    if (!device.added || !device.enabled) continue;
                    bool next = (device is Keyboard keyboard && keyboard.tabKey.wasPressedThisFrame) ||
                                (device is Gamepad gamepad && gamepad.rightShoulder.wasPressedThisFrame);
                    if (!next) continue;
                    TryCycleTarget(owner.PlayerIndex);
                    break;
                }
            }
        }

        /// <summary>Changes only this finished local player's camera target.</summary>
        public bool TryCycleTarget(int playerIndex)
        {
            if (race == null || race.CurrentState != RaceManager.RaceState.Racing ||
                humans == null || playerIndex < 0 || playerIndex >= selectedTargets.Length) return false;
            foreach (LocalPlayer owner in humans.Players)
            {
                if (owner.PlayerIndex != playerIndex || !owner.Racer.IsFinished ||
                    IsHoldingFinish(race, owner.Racer)) continue;
                RacerState current = watchedTargets[playerIndex];
                RacerState next = FindNextUnfinished(owner.Racer, current?.CurrentPosition ?? -1);
                if (next == null || next == current) return false;
                selectedTargets[playerIndex] = next;
                RefreshFinishedViews();
                return true;
            }
            return false;
        }

        private void Subscribe()
        {
            if (subscribed || race == null) return;
            race.RacerFinished += OnRacerFinished;
            race.RacerProgressChanged += OnRacerProgressChanged;
            race.RaceStateChanged += OnRaceStateChanged;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed || race == null) return;
            race.RacerFinished -= OnRacerFinished;
            race.RacerProgressChanged -= OnRacerProgressChanged;
            race.RaceStateChanged -= OnRaceStateChanged;
            subscribed = false;
        }

        private void OnRacerFinished(RacerState _) => RefreshFinishedViews();
        private void OnRacerProgressChanged(RacerState _) => RefreshFinishedViews();

        private void OnRaceStateChanged(RaceManager.RaceState state)
        {
            if (state == RaceManager.RaceState.Idle) RestoreOwnViews();
        }

        private void RefreshFinishedViews()
        {
            foreach (LocalPlayer owner in humans.Players)
            {
                if (!owner.Racer.IsFinished || owner.ChaseCamera == null || IsHoldingFinish(race, owner.Racer)) continue;
                int slot = owner.PlayerIndex;
                RacerState chosen = selectedTargets[slot];
                Transform target = FindVehicle(chosen);
                if (chosen == null || chosen.IsFinished || target == null)
                {
                    selectedTargets[slot] = null;
                    chosen = FindNextUnfinished(owner.Racer, -1);
                    target = FindVehicle(chosen);
                }
                if (target == null) continue;
                watchedTargets[slot] = chosen;
                if (owner.ChaseCamera.FollowTarget != target)
                {
                    owner.PresentationResponse?.SetSuspended(true);
                    owner.ChaseCamera.Initialize(target);
                    owner.Camera.GetComponent<NearCameraPresentationOcclusion>()?.Initialize(target);
                }
            }
        }

        internal static bool IsHoldingFinish(RaceManager race, RacerState racer) =>
            racer.IsFinished && race.RaceFormat == TrackRaceFormat.PointToPoint &&
            race.ElapsedTime - racer.FinishTime < FinishHoldSeconds;

        private RacerState FindNextUnfinished(RacerState owner, int afterPosition)
        {
            RacerState leader = null;
            RacerState next = null;
            foreach (LocalPlayer candidate in humans.Players)
                Consider(candidate.Racer, candidate.Vehicle != null);
            foreach (AIDriverController candidate in bots.Drivers)
                if (candidate != null) Consider(candidate.Racer, true);
            return next ?? leader;

            void Consider(RacerState racer, bool hasVehicle)
            {
                if (racer == null || racer == owner || racer.IsFinished || !hasVehicle) return;
                if (leader == null || racer.CurrentPosition < leader.CurrentPosition) leader = racer;
                if (racer.CurrentPosition > afterPosition &&
                    (next == null || racer.CurrentPosition < next.CurrentPosition)) next = racer;
            }
        }

        private Transform FindVehicle(RacerState racer)
        {
            if (racer == null) return null;
            foreach (LocalPlayer candidate in humans.Players)
                if (candidate.Racer == racer && candidate.Vehicle != null) return candidate.Vehicle.transform;
            foreach (AIDriverController candidate in bots.Drivers)
                if (candidate != null && candidate.Racer == racer) return candidate.transform;
            return null;
        }

        private void RestoreOwnViews()
        {
            if (humans == null) return;
            Array.Clear(selectedTargets, 0, selectedTargets.Length);
            Array.Clear(watchedTargets, 0, watchedTargets.Length);
            foreach (LocalPlayer owner in humans.Players)
            {
                if (owner.Vehicle == null || owner.ChaseCamera == null) continue;
                owner.ChaseCamera.Initialize(owner.Vehicle.transform);
                owner.Camera.GetComponent<NearCameraPresentationOcclusion>()?.Initialize(owner.Vehicle.transform);
                owner.PresentationResponse?.SetSuspended(false);
            }
        }
    }
}
