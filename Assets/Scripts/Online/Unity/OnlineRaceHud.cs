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
        private readonly Dictionary<uint, string> racerNames = new Dictionary<uint, string>(4);
        private readonly List<Vector3> nearbyRacers = new(3);
        private Func<uint, uint> watchedRacer;
        private OnlineRaceMessageRouting routing;
        private GameObject canvasRoot;
        private ulong epoch;
        private uint round;
        private int totalLaps;
        private int totalRacers;
        private int checkpointCount;
        private HandlingModelId handling;
        private bool wasCountingDown;
        private float goUntil;
        private uint lastCombatEventId;

        private bool hasTimingSplit;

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

        public void Initialize(LobbySnapshot lockedRoster, string localPeer, CameraCourseGuide course = null,
            Func<uint, uint> spectatorTarget = null, TrackDefinition trackDefinition = null, bool hasAuthoredTimingSplit = false)
        {
            if (canvasRoot != null) throw new InvalidOperationException("The online HUD already owns a round.");
            if (lockedRoster == null || lockedRoster.Racers == null || lockedRoster.Round == 0 ||
                string.IsNullOrWhiteSpace(localPeer) ||
                !OnlineLobbyProtocol.TryResolveRoundTrack(lockedRoster, trackDefinition, out TrackDefinition track))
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
            checkpointCount = track.OrderedCheckpointCount;
            handling = HandlingModelCatalog.ResolveImplementedModel((HandlingModelId)lockedRoster.HandlingModel);
            watchedRacer = spectatorTarget;
            hasTimingSplit = hasAuthoredTimingSplit;
            try
            {
                foreach (LobbyRacer entrant in lockedRoster.Racers)
                    if (entrant != null) racerNames[entrant.Id] = entrant.Bot ? $"AI {entrant.Id}" : $"RACER {entrant.Id}";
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
                    var view = new RaceHudView(canvasRoot.transform, $"Online Viewport {i + 1}", racer.Slot, i, owned.Count);
                    view.SetCourse(course);
                    view.SetVenueTitle(track.DisplayName, totalLaps);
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
            bool racing = snapshot.Phase == DrivingPhase.Racing;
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
                    string status = !finished ? null : racing
                        ? "SPECTATE  ·  TAB/RB NEXT"
                        : "LOBBY REMATCH";
                    DrivingRacerState focus = state;
                    string watchedName = null;
                    if (finished && racing && watchedRacer?.Invoke(state.RacerId) is uint target && target != 0)
                        foreach (DrivingRacerState candidate in snapshot.Racers)
                        {
                            if (candidate.RacerId != target || candidate.FinishPosition > 0) continue;
                            focus = candidate;
                            racerNames.TryGetValue(target, out watchedName);
                            break;
                        }
                    label.View.SetSpectator(watchedName, focus.CompletedLaps + 1, totalLaps, focus.PositionInRace, totalRacers);
                    label.View.SetDriver(label.Family, handling, countingDown);
                    label.View.SetCountdown(countdown);
                    label.View.SetRace(state.CompletedLaps + 1, totalLaps, state.PositionInRace, totalRacers,
                        state.FinishPosition, state.LapElapsed, finished ? state.FinishTime : snapshot.Elapsed, status,
                        state.NextCheckpoint, checkpointCount, hasTimingSplit, state.TimingSplitLap, state.TimingSplitSeconds);
                    label.View.SetItem(state.HeldWeapon, now < label.CombatCalloutUntil ? label.CombatCallout : null,
                        racing && !finished, racing);
                    label.View.SetTelemetry(state.SpeedKph, state.EngineRpm);
                    nearbyRacers.Clear();
                    bool showNavigation = racing && (!finished || watchedName != null);
                    if (showNavigation)
                        foreach (DrivingRacerState opponent in snapshot.Racers)
                            if (opponent.FinishPosition == 0 && opponent.RacerId != focus.RacerId)
                                nearbyRacers.Add(Vector(opponent.Position));
                    label.View.SetNavigation(Vector(focus.Position), Vector(focus.Velocity),
                        focus.NextCheckpoint, nearbyRacers, snapshot.Elapsed, showNavigation, !finished);
                    break;
                }
            }
            if (snapshot.Phase == DrivingPhase.Results && LocalResultHighlights == null)
                LocalResultHighlights = BuildLocalResultHighlights(snapshot.Racers);
        }

        private static Vector3 Vector(WorldVector value) => new(value.X, value.Y, value.Z);

        private void Update()
        {
            float now = Time.unscaledTime;
            foreach (LocalLabel label in labels) label.View.Tick(now);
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
            if (bestOwner != null)
            {
                string lap = labels.Count == 1 ? $"Best lap  ·  {bestTime}" : $"P{bestOwner.Slot + 1} best lap  ·  {bestTime}";
                result = result == null ? lap : result + "\n" + lap;
            }
            foreach (DrivingRacerState racer in racers)
                if (racer.FinishPosition == 1 && racerNames.TryGetValue(racer.RacerId, out string name))
                    return result == null ? $"Club winner  ·  {name}" : $"Club winner  ·  {name}\n{result}";
            return result ?? string.Empty;
        }

        public void Shutdown()
        {
            if (routing != null)
            {
                routing.HostSnapshotPublished -= ApplySnapshot;
                routing.SnapshotAccepted -= ApplySnapshot;
            }
            routing = null;
            watchedRacer = null;
            labels.Clear();
            racerNames.Clear();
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
            totalLaps = totalRacers = checkpointCount = 0;
            wasCountingDown = false;
            goUntil = 0;
        }

        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
