using System;
using System.Collections.Generic;
using Core;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using UnityEngine.UI;
using Vehicle;
using Weapons;

namespace ReReVolt.Online.Unity
{
    /// <summary>
    /// Peer-local, read-only race information. Host labels use the exact published
    /// snapshot; client labels use only snapshots accepted by the receiver.
    /// </summary>
    public sealed class OnlineRaceHud : MonoBehaviour
    {
        private sealed class LocalLabel
        {
            public uint RacerId;
            public int Slot;
            public RaceHudView View;
            public VehicleFamilyId Family;
            public string CombatCallout;
            public float CombatCalloutUntil;
        }

        private readonly List<LocalLabel> labels = new List<LocalLabel>(4);
        private OnlineRaceMessageRouting routing;
        private GameObject canvasRoot;
        private ulong epoch;
        private uint round;
        private int totalLaps;
        private int totalRacers;
        private HandlingModelId handling;
        private bool wasCountingDown;
        private float goUntil;
        private uint lastCombatEventId;

        public int LocalLabelCount => labels.Count;
        public string LocalResultHighlights { get; private set; }

        /// <summary>Read-only diagnostic text for a local racer; never exposes UI or race authority.</summary>
        public bool TryGetLocalStatus(uint racerId, out string status)
        {
            foreach (LocalLabel label in labels)
                if (label.RacerId == racerId)
                {
                    status = label.View.StatusText;
                    return true;
                }
            status = null;
            return false;
        }

        public void Initialize(LobbySnapshot lockedRoster, string localPeer)
        {
            if (canvasRoot != null) throw new InvalidOperationException("The online HUD already owns a round.");
            if (lockedRoster == null || lockedRoster.Racers == null || lockedRoster.Round == 0 ||
                string.IsNullOrWhiteSpace(localPeer) ||
                !TrackCatalog.TryGet(lockedRoster.TrackId, out TrackDefinition track) || !track.IsAvailable)
                throw new ArgumentException("A locked roster, authenticated peer, and available track are required.");

            var owned = new List<LobbyRacer>(4);
            foreach (LobbyRacer racer in lockedRoster.Racers)
                if (racer != null && !racer.Bot && string.Equals(racer.Peer, localPeer, StringComparison.Ordinal))
                    owned.Add(racer);
            owned.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            if (owned.Count == 0 || owned.Count > LocalPlayerRules.MaximumPlayers)
                throw new ArgumentException("This peer needs one to four local human racers.", nameof(localPeer));

            epoch = lockedRoster.Epoch;
            round = lockedRoster.Round;
            totalLaps = track.RaceFormat == TrackRaceFormat.PointToPoint
                ? 0
                : lockedRoster.LapOverride > 0 ? lockedRoster.LapOverride : track.LapCount;
            totalRacers = lockedRoster.Racers.Length;
            handling = HandlingModelCatalog.ResolveImplementedModel((HandlingModelId)lockedRoster.HandlingModel);
            try
            {
                canvasRoot = new GameObject("Online Race HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasRoot.transform.SetParent(transform, false);
                Canvas canvas = canvasRoot.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 350;
                CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = .5f;
                for (int i = 0; i < owned.Count; i++)
                {
                    LobbyRacer racer = owned[i];
                    var view = new RaceHudView(canvasRoot.transform, $"Online Viewport {i + 1}", racer.Slot,
                        i, owned.Count, DriverPortraitAtlas.Runtime);
                    view.SetVenueTitle(track.DisplayName);
                    var family = (VehicleFamilyId)racer.VehicleFamily;
                    view.SetRace(1, totalLaps, 0, 0, 0, 0, 0, null);
                    view.SetDriver(family, handling, true);
                    labels.Add(new LocalLabel { RacerId = racer.Id, Slot = racer.Slot, View = view, Family = family });
                }
            }
            catch
            {
                Shutdown();
                throw;
            }
        }

        public void Bind(OnlineRaceMessageRouting messageRouting)
        {
            if (canvasRoot == null || routing != null || messageRouting == null)
                throw new InvalidOperationException("Initialize an unbound HUD before connecting a race router.");
            routing = messageRouting;
            if (routing.IsHost) routing.HostSnapshotPublished += ApplySnapshot;
            else
            {
                routing.SnapshotAccepted += ApplySnapshot;
                if (routing.LatestSnapshot != null) ApplySnapshot(routing.LatestSnapshot);
            }
        }

        /// <summary>Render only a host-published or contract-accepted snapshot; no gameplay state is written.</summary>
        public void ApplySnapshot(DrivingWorldSnapshot snapshot)
        {
            if (canvasRoot == null || snapshot == null || snapshot.Racers == null ||
                snapshot.Epoch != epoch || snapshot.Round != round) return;
            if (snapshot.CombatEvents != null)
                foreach (DrivingCombatEvent effect in snapshot.CombatEvents)
                {
                    if (effect.Id <= lastCombatEventId) continue;
                    if (effect.Kind == DrivingCombatEventKind.Hit)
                        foreach (LocalLabel label in labels)
                        {
                            if (label.RacerId == effect.TargetId)
                                label.CombatCallout = CombatLabels.ReceivedHit(effect.Weapon);
                            else if (label.RacerId == effect.ShooterId)
                                label.CombatCallout = CombatLabels.LandedHit(effect.Weapon);
                            else continue;
                            label.CombatCalloutUntil = Time.unscaledTime + 1.1f;
                        }
                    else if (effect.Kind == DrivingCombatEventKind.WorldImpact &&
                             effect.Weapon == WeaponKind.Bolt)
                        foreach (LocalLabel label in labels)
                            if (label.RacerId == effect.ShooterId)
                            {
                                label.CombatCallout = "BLOCKED";
                                label.CombatCalloutUntil = Time.unscaledTime + 1.1f;
                            }
                    lastCombatEventId = effect.Id;
                }
            bool countingDown = snapshot.Phase == DrivingPhase.Countdown;
            float now = Time.unscaledTime;
            if (wasCountingDown && snapshot.Phase == DrivingPhase.Racing) goUntil = now + .9f;
            wasCountingDown = countingDown;
            int countdown = countingDown ? snapshot.Countdown
                : snapshot.Phase == DrivingPhase.Racing && now < goUntil ? 0 : -1;

            foreach (LocalLabel label in labels)
            {
                for (int i = 0; i < snapshot.Racers.Length; i++)
                {
                    DrivingRacerState state = snapshot.Racers[i];
                    if (state.RacerId != label.RacerId) continue;
                    bool finished = state.FinishPosition > 0;
                    string status = !finished ? null : snapshot.Phase == DrivingPhase.Racing
                        ? "SPECTATE  ·  TAB/RB NEXT"
                        : "LOBBY REMATCH";
                    label.View.SetDriver(label.Family, handling, countingDown);
                    label.View.SetCountdown(countdown);
                    label.View.SetRace(state.CompletedLaps + 1, totalLaps, state.PositionInRace, totalRacers,
                        state.FinishPosition, state.LapElapsed, finished ? state.FinishTime : snapshot.Elapsed, status);
                    label.View.SetItem(state.HeldWeapon, now < label.CombatCalloutUntil ? label.CombatCallout : null, !finished);
                    label.View.SetTelemetry(state.SpeedKph, state.EngineRpm);
                    break;
                }
            }
            if (snapshot.Phase == DrivingPhase.Results && LocalResultHighlights == null)
                LocalResultHighlights = BuildLocalResultHighlights(snapshot.Racers);
        }

        private string BuildLocalResultHighlights(DrivingRacerState[] racers)
        {
            LocalLabel bestOwner = null;
            string bestTime = null;
            int bestCentiseconds = int.MaxValue;
            int ownFinish = 0;
            float ownTime = 0f;
            foreach (LocalLabel label in labels)
            {
                if (labels.Count == 1)
                    foreach (DrivingRacerState racer in racers)
                        if (racer.RacerId == label.RacerId)
                        {
                            ownFinish = racer.FinishPosition;
                            ownTime = racer.FinishTime;
                            break;
                        }
                int centiseconds = label.View.BestLapCentiseconds;
                if (centiseconds <= 0 || centiseconds >= bestCentiseconds) continue;
                bestCentiseconds = centiseconds;
                bestTime = label.View.BestLapTime;
                bestOwner = label;
            }

            string result = ownFinish > 0 ? $"Finished #{ownFinish}  ·  {RaceTimingDisplay.FormatTime(ownTime)}" : null;
            if (bestOwner == null) return result ?? string.Empty;
            string lap = labels.Count == 1 ? $"Best lap  ·  {bestTime}" : $"P{bestOwner.Slot + 1} best lap  ·  {bestTime}";
            return result != null ? result + "\n" + lap : lap;
        }

        public void Shutdown()
        {
            if (routing != null)
            {
                routing.HostSnapshotPublished -= ApplySnapshot;
                routing.SnapshotAccepted -= ApplySnapshot;
            }
            routing = null;
            labels.Clear();
            LocalResultHighlights = null;
            if (canvasRoot != null)
            {
                canvasRoot.SetActive(false);
                if (Application.isPlaying) Destroy(canvasRoot); else DestroyImmediate(canvasRoot);
            }
            canvasRoot = null;
            epoch = 0;
            round = 0;
            lastCombatEventId = 0;
            totalLaps = totalRacers = 0;
            wasCountingDown = false;
            goUntil = 0;
        }

        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
