using System;
using AI;
using Core;
using UnityEngine;
using Vehicle;

namespace Presentation
{
    /// <summary>Retargets only a finished local racer's existing viewport to an unfinished car.</summary>
    [DisallowMultipleComponent]
    public sealed class LocalRaceSpectator : MonoBehaviour
    {
        private RaceManager race;
        private VehicleManager humans;
        private AIManager bots;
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
                if (!owner.Racer.IsFinished || owner.ChaseCamera == null) continue;
                Transform target = FindLeadingUnfinished(owner.Racer);
                if (target == null) continue;
                owner.PresentationResponse?.SetSuspended(true);
                if (owner.ChaseCamera.FollowTarget != target)
                {
                    owner.ChaseCamera.Initialize(target);
                    owner.Camera.GetComponent<NearCameraPresentationOcclusion>()?.Initialize(target);
                }
            }
        }

        private Transform FindLeadingUnfinished(RacerState owner)
        {
            int bestPosition = int.MaxValue;
            Transform best = null;
            foreach (LocalPlayer candidate in humans.Players)
                Consider(candidate.Racer, candidate.Vehicle != null ? candidate.Vehicle.transform : null);
            foreach (AIDriverController candidate in bots.Drivers)
                if (candidate != null) Consider(candidate.Racer, candidate.transform);
            return best;

            void Consider(RacerState racer, Transform vehicle)
            {
                if (racer == null || racer == owner || racer.IsFinished || vehicle == null ||
                    racer.CurrentPosition >= bestPosition) return;
                bestPosition = racer.CurrentPosition;
                best = vehicle;
            }
        }

        private void RestoreOwnViews()
        {
            if (humans == null) return;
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
