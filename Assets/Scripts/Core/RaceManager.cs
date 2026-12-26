using System;
using System.Collections;
using System.Collections.Generic;
using Presentation;
using UnityEngine;

namespace Core
{
    /// <summary>
    /// Unity-facing race coordinator. It owns countdown timing and maps scene
    /// vehicles to the deterministic RaceSession rules model.
    /// </summary>
    public class RaceManager : MonoBehaviour
    {
        public enum RaceState
        {
            Idle,
            Countdown,
            Racing,
            Finished
        }

        [Header("Race Settings")]
        [Min(1)]
        [SerializeField] private int totalLaps = 3;
        [Min(0f)]
        [SerializeField] private float countdownTime = 3f;
        [Min(1)]
        [SerializeField] private int checkpointCount = 1;

        private readonly Dictionary<GameObject, string> racerIdsByVehicle = new();
        private readonly Dictionary<string, TrackProgressGuide.Cursor> progressCursors = new();
        private TrackProgressGuide trackProgress;
        private RaceSession session;
        private Coroutine countdownRoutine;

        public event Action<RaceState> RaceStateChanged;
        public event Action<int> CountdownChanged;
        public event Action<RacerState> RacerRegistered;
        public event Action<RacerState> RacerProgressChanged;
        public event Action<RacerState> RacerFinished;
        public event Action<IReadOnlyList<RacerState>> RaceCompleted;

        public RaceState CurrentState { get; private set; } = RaceState.Idle;
        public TrackRaceFormat RaceFormat { get; private set; }
        public int TotalLaps => session?.TotalLaps ?? Mathf.Max(1, totalLaps);
        public int CheckpointCount => session?.CheckpointCount ?? Mathf.Max(1, checkpointCount);
        public float ElapsedTime => session?.ElapsedTime ?? 0f;
        internal float LowestRecoveryRoadHeight { get; set; } = float.PositiveInfinity;
        /// <summary>Online composition owns its own session lifecycle; offline defaults remain global.</summary>
        public bool ControlsGlobalGameState { get; set; } = true;
        internal uint RoundSequence { get; private set; }
        public bool RaceRunning => CurrentState == RaceState.Racing;
        public IReadOnlyList<RacerState> Racers => session?.Standings ?? Array.Empty<RacerState>();

        internal static bool IsValidRaceFormat(TrackRaceFormat raceFormat, int laps) =>
            (raceFormat == TrackRaceFormat.Circuit && laps >= 1) ||
            (raceFormat == TrackRaceFormat.PointToPoint && laps == 1);

        private void Awake()
        {
            CreateSession();
        }

        private void Update()
        {
            if (RaceRunning)
            {
                session.AdvanceTime(Time.deltaTime);
            }
        }

        private void FixedUpdate()
        {
            if (!RaceRunning || trackProgress == null) return;
            foreach (var entry in racerIdsByVehicle)
            {
                if (entry.Key == null || !session.TryGetRacer(entry.Value, out RacerState racer) || racer.IsFinished)
                    continue;
                progressCursors.TryGetValue(racer.RacerId, out TrackProgressGuide.Cursor cursor);
                if (!trackProgress.TrySample(entry.Key.transform.position, racer.NextCheckpointIndex, ref cursor, out float progress))
                    continue;
                progressCursors[racer.RacerId] = cursor;
                session.TrySetSegmentProgress(racer.RacerId, progress);
            }
        }

        internal int TrackedRoadPiece(string racerId) =>
            progressCursors.TryGetValue(racerId, out TrackProgressGuide.Cursor cursor) ? cursor.PieceId : 0;

        public void ConfigureTrackProgress(GameObject trackRoot)
        {
            TrackProgressGuide guide = trackRoot != null ? trackRoot.GetComponent<TrackProgressGuide>() : null;
            trackProgress = guide != null && guide.TryPrepare(CheckpointCount) ? guide : null;
            progressCursors.Clear();
        }

        private void OnDisable()
        {
            if (countdownRoutine != null)
            {
                StopCoroutine(countdownRoutine);
                countdownRoutine = null;
                session.Reset();
                SetState(RaceState.Idle);
            }
        }

        private void OnValidate()
        {
            totalLaps = Mathf.Max(1, totalLaps);
            checkpointCount = Mathf.Max(1, checkpointCount);
            countdownTime = Mathf.Max(0f, countdownTime);
        }

        /// <summary>Configures a runtime-built track before racers register.</summary>
        public bool ConfigureRace(int laps, int orderedCheckpointCount,
            TrackRaceFormat raceFormat = TrackRaceFormat.Circuit)
        {
            EnsureSession();
            if (CurrentState != RaceState.Idle || session.RacerCount > 0 || orderedCheckpointCount < 1 ||
                !IsValidRaceFormat(raceFormat, laps))
            {
                return false;
            }

            totalLaps = laps;
            checkpointCount = orderedCheckpointCount;
            RaceFormat = raceFormat;
            CreateSession();
            return true;
        }

        /// <summary>Applies a lobby track change while retaining joined racer identities and device ownership.</summary>
        public bool TryReconfigureIdleRace(int laps, int orderedCheckpointCount,
            TrackRaceFormat raceFormat = TrackRaceFormat.Circuit)
        {
            EnsureSession();
            if (CurrentState != RaceState.Idle || orderedCheckpointCount < 1 ||
                !IsValidRaceFormat(raceFormat, laps) ||
                !session.TryReconfigure(laps, orderedCheckpointCount))
                return false;
            totalLaps = laps;
            checkpointCount = orderedCheckpointCount;
            RaceFormat = raceFormat;
            return true;
        }

        public RacerState RegisterRacer(
            string racerId,
            GameObject vehicleObject,
            string displayName,
            bool isHuman,
            int playerIndex = -1)
        {
            EnsureSession();
            if (vehicleObject == null || racerIdsByVehicle.ContainsKey(vehicleObject))
            {
                Debug.LogError("[RaceManager] A racer needs a unique vehicle object.", this);
                return null;
            }

            if (!session.TryRegisterRacer(racerId, displayName, isHuman, playerIndex, out RacerState racer))
            {
                Debug.LogError($"[RaceManager] Could not register racer '{racerId}'. Check ID, player index, state, and the four-racer limit.", this);
                return null;
            }

            racerIdsByVehicle.Add(vehicleObject, racerId);
            RacerRegistered?.Invoke(racer);
            return racer;
        }

        public bool UnregisterRacer(GameObject vehicleObject)
        {
            EnsureSession();
            if (vehicleObject == null ||
                !racerIdsByVehicle.TryGetValue(vehicleObject, out string racerId) ||
                !session.TryUnregisterRacer(racerId))
            {
                return false;
            }

            racerIdsByVehicle.Remove(vehicleObject);
            progressCursors.Remove(racerId);
            return true;
        }

        public void ClearRacers()
        {
            EnsureSession();
            if (CurrentState != RaceState.Idle)
            {
                Debug.LogWarning("[RaceManager] Racers can only be cleared while the race is idle.", this);
                return;
            }

            CreateSession();
            racerIdsByVehicle.Clear();
        }

        public bool TryGetRacer(GameObject vehicleOrChild, out RacerState racer)
        {
            racer = null;
            return TryResolveRacerId(vehicleOrChild, out string racerId) && session.TryGetRacer(racerId, out racer);
        }

        public bool ReportCheckpoint(GameObject vehicleOrChild, int checkpointIndex)
        {
            return TryResolveRacerId(vehicleOrChild, out string racerId) &&
                   ReportCheckpoint(racerId, checkpointIndex);
        }

        public bool ReportCheckpoint(string racerId, int checkpointIndex)
        {
            EnsureSession();
            if (!session.TryGetRacer(racerId, out RacerState racer))
            {
                return false;
            }

            bool wasFinished = racer.IsFinished;
            if (!session.TryPassCheckpoint(racerId, checkpointIndex))
            {
                return false;
            }

            if (trackProgress != null && !racer.IsFinished)
                progressCursors[racerId] = trackProgress.AtAcceptedGate(checkpointIndex);
            RacerProgressChanged?.Invoke(racer);
            if (!wasFinished && racer.IsFinished)
            {
                RacerFinished?.Invoke(racer);
            }

            if (session.Phase == RacePhase.Finished)
            {
                SetState(RaceState.Finished);
                if (ControlsGlobalGameState && GameManager.Instance != null)
                {
                    GameManager.Instance.EndGame();
                }

                RaceCompleted?.Invoke(session.Standings);
            }

            return true;
        }

        public bool ReportTimingSplit(GameObject vehicleOrChild, int nextCheckpointIndex)
        {
            EnsureSession();
            return TryResolveRacerId(vehicleOrChild, out string racerId) &&
                session.TryRecordTimingSplit(racerId, nextCheckpointIndex);
        }

        public bool ReportSegmentProgress(GameObject vehicleOrChild, float normalizedProgress)
        {
            EnsureSession();
            return TryResolveRacerId(vehicleOrChild, out string racerId) &&
                   session.TrySetSegmentProgress(racerId, normalizedProgress);
        }

        public void ReportRecovery(GameObject vehicleOrChild, Vector3 position)
        {
            if (!TryResolveRacerId(vehicleOrChild, out string racerId) ||
                !session.TryGetRacer(racerId, out RacerState racer) || racer.IsFinished) return;
            progressCursors.Remove(racerId);
            var cursor = default(TrackProgressGuide.Cursor);
            float progress = 0f;
            if (trackProgress != null && trackProgress.TrySample(position, racer.NextCheckpointIndex, ref cursor, out progress))
                progressCursors[racerId] = cursor;
            session.TrySetSegmentProgress(racerId, progress);
        }

        public bool StartRace()
        {
            EnsureSession();
            if (CurrentState != RaceState.Idle || session.RacerCount == 0)
            {
                Debug.LogWarning("[RaceManager] StartRace requires an idle race with at least one registered racer.", this);
                return false;
            }

            session.Reset();
            progressCursors.Clear();
            RoundSequence++;
            SetState(RaceState.Countdown);
            if (ControlsGlobalGameState && GameManager.Instance != null)
            {
                GameManager.Instance.SetState(GameManager.GameState.Loading);
            }

            countdownRoutine = StartCoroutine(CountdownRoutine());
            return true;
        }

        /// <summary>Resets progress while retaining joined racers for a rematch.</summary>
        public void ResetRace()
        {
            EnsureSession();
            if (countdownRoutine != null)
            {
                StopCoroutine(countdownRoutine);
                countdownRoutine = null;
            }

            session.Reset();
            progressCursors.Clear();
            SetState(RaceState.Idle);
            CountdownChanged?.Invoke(-1);

            if (ControlsGlobalGameState && GameManager.Instance != null)
            {
                GameManager.Instance.ReturnToMainMenu();
            }
        }

        private IEnumerator CountdownRoutine()
        {
            float remaining = countdownTime;
            int shownNumber = -1;

            while (remaining > 0f)
            {
                int nextNumber = Mathf.CeilToInt(remaining);
                if (nextNumber != shownNumber)
                {
                    shownNumber = nextNumber;
                    CountdownChanged?.Invoke(shownNumber);
                }

                float step = Mathf.Min(1f, remaining);
                yield return new WaitForSecondsRealtime(step);
                remaining -= step;
            }

            countdownRoutine = null;
            if (!session.Begin())
            {
                Debug.LogError("[RaceManager] The race session could not enter Racing state.", this);
                SetState(RaceState.Idle);
                yield break;
            }

            CountdownChanged?.Invoke(0);
            SetState(RaceState.Racing);
            if (ControlsGlobalGameState && GameManager.Instance != null)
            {
                GameManager.Instance.StartGame();
            }
        }

        private bool TryResolveRacerId(GameObject vehicleOrChild, out string racerId)
        {
            racerId = null;
            if (vehicleOrChild == null)
            {
                return false;
            }

            Transform candidate = vehicleOrChild.transform;
            while (candidate != null)
            {
                if (racerIdsByVehicle.TryGetValue(candidate.gameObject, out racerId))
                {
                    return true;
                }

                candidate = candidate.parent;
            }

            return false;
        }

        private void CreateSession()
        {
            session = new RaceSession(Mathf.Max(1, totalLaps), Mathf.Max(1, checkpointCount));
            racerIdsByVehicle.Clear();
            progressCursors.Clear();
        }

        private void EnsureSession()
        {
            if (session == null)
            {
                CreateSession();
            }
        }

        private void SetState(RaceState newState)
        {
            if (CurrentState == newState)
            {
                return;
            }

            CurrentState = newState;
            RaceStateChanged?.Invoke(newState);
        }
    }
}
