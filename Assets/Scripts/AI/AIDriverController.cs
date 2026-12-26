using System;
using System.Collections.Generic;
using Core;
using Presentation;
using UnityEngine;
using Vehicle;

namespace AI
{
    /// <summary>Deterministic command produced from one bot's local target geometry.</summary>
    public readonly struct AIDrivingDecision
    {
        public AIDrivingDecision(float throttle, float steer, float brake)
        {
            Throttle = Mathf.Clamp(throttle, -1f, 1f);
            Steer = Mathf.Clamp(steer, -1f, 1f);
            Brake = Mathf.Clamp01(brake);
        }

        public float Throttle { get; }
        public float Steer { get; }
        public float Brake { get; }
    }

    /// <summary>Shared steering, throttle, and braking policy for race opponents.</summary>
    public static class AIDrivingPolicy
    {
        private const float LaneOffset = .65f;

        public static AIDrivingDecision Evaluate(Vector3 localTarget, float speedKilometresPerHour,
            bool prepareForUpcomingTurn = false)
        {
            float targetAngle = Mathf.Atan2(localTarget.x, localTarget.z) * Mathf.Rad2Deg;
            float absoluteAngle = Mathf.Abs(targetAngle);
            float steer = Mathf.Clamp(targetAngle / 32f, -1f, 1f);
            float throttle = absoluteAngle > 70f ? .28f : absoluteAngle > 42f ? .52f : .92f;
            float brake = absoluteAngle > 58f && speedKilometresPerHour > 20f ? .65f : 0f;
            if (prepareForUpcomingTurn)
            {
                throttle = Mathf.Min(throttle, .52f);
                if (speedKilometresPerHour > 20f) brake = Mathf.Max(brake, .65f);
            }
            return new AIDrivingDecision(throttle, steer, brake);
        }

        public static AIDrivingDecision EvaluateBaked(Vector3 localTarget, float speedKph, float roadLimitKph)
        {
            float angle = Mathf.Atan2(localTarget.x, localTarget.z) * Mathf.Rad2Deg;
            float facing = Mathf.InverseLerp(18f, 85f, Mathf.Abs(angle));
            // The racing line already budgets speed for corners. Reserve the larger lift
            // for a bot that is pointed well away from its guide and needs to recover.
            float headingPenalty = Mathf.Lerp(Mathf.Sqrt(facing), facing, .55f);
            float targetSpeed = Mathf.Min(roadLimitKph, Mathf.Lerp(130f, 13f, headingPenalty));
            float throttle = Mathf.Lerp(1f, .42f, facing) *
                (1f - Mathf.InverseLerp(targetSpeed - 2f, targetSpeed + 1f, speedKph));
            float brake = .65f * Mathf.InverseLerp(targetSpeed + 1.5f, targetSpeed + 10f, speedKph);
            return new AIDrivingDecision(throttle, angle / 29f, brake);
        }

        /// <summary>
        /// Keeps a spawned bot on the same side of the first straight as its grid position. This avoids
        /// crossing through another grid occupant before the route has had room to separate the cars.
        /// </summary>
        public static float CalculateSpawnLaneOffset(Vector3 gridPosition, Vector3 firstCheckpointPosition,
            Vector3 firstCheckpointRight)
        {
            firstCheckpointRight.y = 0f;
            if (firstCheckpointRight.sqrMagnitude < .001f) return 0f;
            firstCheckpointRight.Normalize();
            Vector3 fromCheckpoint = gridPosition - firstCheckpointPosition;
            fromCheckpoint.y = 0f;
            float signedLateralOffset = Vector3.Dot(fromCheckpoint, firstCheckpointRight);
            return Mathf.Abs(signedLateralOffset) < .01f ? 0f : Mathf.Sign(signedLateralOffset) * LaneOffset;
        }

        /// <summary>
        /// Finds the lane-aligned corner between two perpendicular route legs. The point is guidance only:
        /// authoritative race progress still comes exclusively from ordered checkpoint triggers.
        /// </summary>
        public static bool TryCalculateTurnPoint(Vector3 previousPosition, Vector3 previousForward,
            Vector3 targetPosition, Vector3 targetForward, out Vector3 turnPoint)
        {
            turnPoint = default;
            previousForward.y = 0f;
            targetForward.y = 0f;
            if (previousForward.sqrMagnitude < .001f || targetForward.sqrMagnitude < .001f) return false;
            previousForward.Normalize();
            targetForward.Normalize();
            if (Mathf.Abs(Vector3.Dot(previousForward, targetForward)) > .1f) return false;

            float cross = previousForward.x * targetForward.z - previousForward.z * targetForward.x;
            if (Mathf.Abs(cross) < .1f) return false;

            Vector3 delta = targetPosition - previousPosition;
            float distanceAlongPrevious = (delta.x * targetForward.z - delta.z * targetForward.x) / cross;
            Vector3 candidate = previousPosition + previousForward * distanceAlongPrevious;
            float distanceBeforeTarget = Vector3.Dot(targetPosition - candidate, targetForward);
            if (distanceAlongPrevious <= .1f || distanceBeforeTarget <= .1f) return false;

            candidate.y = Mathf.Lerp(previousPosition.y, targetPosition.y, .5f);
            turnPoint = candidate;
            return true;
        }
    }

    /// <summary>
    /// Drives one non-human racer through the existing VehicleController command seam.
    /// Checkpoint triggers remain the only lap authority; recovery only repositions to an
    /// already accepted checkpoint and never advances race progress.
    /// </summary>
    [RequireComponent(typeof(VehicleController), typeof(VehicleRecovery), typeof(Rigidbody))]
    public sealed class AIDriverController : MonoBehaviour
    {
        private const float StuckSpeedKilometresPerHour = 1.25f;
        private const float StuckRecoverySeconds = 2.75f;
        private const float OffTrackRecoverySeconds = 1.5f;
        private const float ProgressRecoverySeconds = 8f;
        private const float TurnCommitDistance = 5f;
        private const float JumpBrakingPreview = 40f;
        private const float JumpRunupDistance = 8f;
        private const float LandingRunout = 7f;
        private const float TrafficBrakingAcceleration = 6f;

        private readonly Dictionary<int, int> forkChoices = new();
        private AIBranchCourse branchCourse;
        private AIBranchTemperament temperament;
        private ulong? onlineBranchSeed;
        private uint observedRound;
        private int observedLap;
        private int branchTarget = -1;
        private Rigidbody body;
        private AIBakedRacingLine currentBranchLine;
        private AIBakedRacingLine upcomingBranchLine;
        private AIBranchCourse.Section currentSection;
        private AIBranchCourse.Section upcomingSection;
        private AIBranchCourse.Jump activeJump;
        private AIBranchCourse.Jump lastLandedJump;

        private readonly RaycastHit[] queryHits = new RaycastHit[8];
        private VehicleController vehicle;
        private VehicleRecovery recovery;
        private RaceManager race;
        private RacerState racer;
        private Transform[] checkpoints;
        private AIBakedRacingLine[] bakedLines;
        private Pose startingPose;
        private LayerMask drivableMask;
        private int vehicleMask;
        private float laneOffset;
        private float stuckSeconds;
        private float offTrackSeconds;
        private float progressStallSeconds;
        private float bestSegmentProgress;
        private int observedTargetIndex = -1;
        private int guidanceTargetIndex = -1;
        private Vector3 turnGuidancePosition;
        private Vector3 turnIncomingDirection;
        private bool turnGuidanceActive;
        private bool initialized;

        public RacerState Racer => racer;
        public VehicleController Vehicle => vehicle;
        public bool IsInitialized => initialized;
        public AIDrivingDecision LastDecision { get; private set; }
        internal Vector3? LastGuidanceTarget { get; private set; }
        public int RecoveryCount { get; private set; }
        public int ForkDecisionCount { get; private set; }

        public bool TryGetForkChoice(int splitPieceId, out int exitPieceId) =>
            forkChoices.TryGetValue(splitPieceId, out exitPieceId);

        public static AIBranchTemperament BranchTemperamentForBot(int botIndex) => (botIndex % 3) switch
        {
            0 => AIBranchTemperament.Cautious,
            1 => AIBranchTemperament.Confident,
            _ => AIBranchTemperament.Balanced
        };

        private void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            body = GetComponent<Rigidbody>();
            recovery = GetComponent<VehicleRecovery>();
            vehicleMask = LayerMask.GetMask("VehicleChassis");
            vehicle.SetInputEnabled(false);
        }

        public void Initialize(RaceManager raceManager, RacerState racerState, Transform[] orderedCheckpoints,
            VehicleRecovery vehicleRecovery, LayerMask roadMask, float deterministicLaneOffset,
            AIBranchTemperament branchTemperament = AIBranchTemperament.Balanced, ulong? branchSeed = null)
        {
            if (raceManager == null) throw new ArgumentNullException(nameof(raceManager));
            if (racerState == null || racerState.IsHuman)
                throw new ArgumentException("An AI driver requires a registered non-human racer.", nameof(racerState));
            if (orderedCheckpoints == null || orderedCheckpoints.Length != raceManager.CheckpointCount)
                throw new ArgumentException("AI guidance must match the authoritative ordered checkpoint count.",
                    nameof(orderedCheckpoints));
            for (int i = 0; i < orderedCheckpoints.Length; i++)
                if (orderedCheckpoints[i] == null)
                    throw new ArgumentException("AI guidance cannot contain a missing checkpoint.",
                        nameof(orderedCheckpoints));

            race = raceManager;
            racer = racerState;
            checkpoints = (Transform[])orderedCheckpoints.Clone();
            bakedLines = new AIBakedRacingLine[checkpoints.Length];
            for (int i = 0; i < checkpoints.Length; i++)
                bakedLines[i] = checkpoints[i].GetComponent<AIBakedRacingLine>();
            branchCourse = checkpoints[0].GetComponentInParent<AIBranchCourse>();
            if (branchCourse != null && !branchCourse.isActiveAndEnabled) branchCourse = null;
            temperament = branchTemperament;
            onlineBranchSeed = branchSeed;
            if (branchCourse != null && currentBranchLine == null)
            {
                currentBranchLine = CreateBranchLine("Current AI route");
                upcomingBranchLine = CreateBranchLine("Upcoming AI route");
            }
            ResetForkChoices();
            if (recovery != null) recovery.Recovered -= OnRecovered;
            recovery = vehicleRecovery != null ? vehicleRecovery : GetComponent<VehicleRecovery>();
            recovery.Recovered += OnRecovered;
            drivableMask = roadMask;
            laneOffset = Mathf.Clamp(deterministicLaneOffset, -1.1f, 1.1f);
            startingPose = new Pose(transform.position, transform.rotation);
            initialized = true;
            ResetDecisionState();
        }

        public void SetDrivingEnabled(bool enabled)
        {
            bool canDrive = enabled && initialized && racer != null && !racer.IsFinished;
            vehicle.SetInputEnabled(canDrive);
            if (canDrive) return;
            vehicle.ThrottleInput = 0f;
            vehicle.SteerInput = 0f;
            vehicle.BrakeInput = 0f;
            LastDecision = default;
            LastGuidanceTarget = null;
        }

        /// <summary>Called on the physics cadence by the roster owner while racing is authoritative.</summary>
        public void Tick(float deltaTime)
        {
            if (!initialized || race == null || !race.RaceRunning || racer == null || racer.IsFinished ||
                Time.timeScale <= 0f)
            {
                SetDrivingEnabled(false);
                return;
            }

            if (vehicle.IsTraversingLoop)
            {
                ResetDecisionState();
                return;
            }

            int targetIndex = Mathf.Clamp(racer.NextCheckpointIndex, 0, checkpoints.Length - 1);
            Transform target = checkpoints[targetIndex];
            Vector3 targetPosition = target.position + target.right * laneOffset;
            float speed = vehicle.CurrentSpeed;
            AIBakedRacingLine baked = bakedLines[targetIndex];
            float segmentProgress;
            Vector3 guide;
            bool clearingJump = false;
            if (baked != null && baked.Count >= 2)
            {
                AIBakedRacingLine nextLine = HasNextSegment(targetIndex)
                    ? bakedLines[(targetIndex + 1) % checkpoints.Length] : null;
                float spawnOffset = targetIndex == 0 && racer.LastCheckpointIndex < 0 ? laneOffset : 0f;
                if (branchCourse != null) ResolveBranchRoute(targetIndex, speed);
                float limit;
                if (currentSection != null)
                {
                    int piece = race.TrackedRoadPiece(racer.RacerId);
                    var (first, last) = currentSection.SegmentsAt(piece);
                    AIBranchCourse.JumpSpan span = currentSection.Jumps.Count == 0 ? default :
                        ResolveJump(currentSection.Line.ProjectDistance(transform.position, first, last));
                    guide = currentSection.Line.SampleDrivingGuide(transform.position, speed,
                        upcomingSection?.Line ?? nextLine, spawnOffset, out limit, out segmentProgress, first, last,
                        span.Jump == null ? int.MaxValue : span.TakeoffPoint);
                    if (span.Jump != null)
                        clearingJump = GuideJump(span.Jump, ref guide, ref limit);
                }
                else
                {
                    guide = baked.SampleDrivingGuide(transform.position, speed, nextLine, spawnOffset,
                        out limit, out segmentProgress);
                }
                Vector3 localGuide = transform.InverseTransformPoint(guide);
                if (activeJump == null && vehicle.GroundedWheelCount >= 2)
                    limit = LimitSpeedForTraffic(limit);
                LastDecision = clearingJump
                    ? new AIDrivingDecision(.18f, Mathf.Clamp(localGuide.x * .14f, -.4f, .4f), 0f)
                    : AIDrivingPolicy.EvaluateBaked(localGuide, speed, limit);
            }
            else
            {
                guide = ResolveGuidancePosition(targetIndex, targetPosition);
                LastDecision = AIDrivingPolicy.Evaluate(transform.InverseTransformPoint(guide), speed,
                    HasUpcomingPerpendicularTurn(targetIndex, targetPosition));
                segmentProgress = CalculateSegmentProgress(targetIndex, targetPosition);
            }
            LastGuidanceTarget = guide;
            vehicle.SetInputEnabled(true);
            vehicle.ThrottleInput = LastDecision.Throttle;
            vehicle.SteerInput = LastDecision.Steer;
            vehicle.BrakeInput = LastDecision.Brake;

            UpdateRecovery(deltaTime, LastDecision.Throttle, targetIndex, segmentProgress, clearingJump);
        }

        private float LimitSpeedForTraffic(float speedLimitKph)
        {
            Vector3 travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            float speed = travel.magnitude;
            if (speed < 2f) return speedLimitKph;

            Vector3 direction = travel / speed;
            Vector3 origin = transform.position + direction * .6f + Vector3.up * .1f;
            int count = Physics.SphereCastNonAlloc(origin, .42f, direction, queryHits, 2f + speed * .8f,
                vehicleMask, QueryTriggerInteraction.Ignore);
            float followingGap = .75f + speed * .2f;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = queryHits[i];
                Rigidbody other = hit.rigidbody;
                if (other == null || other == body) continue;
                float leadingSpeed = Mathf.Max(0f, Vector3.Dot(other.linearVelocity, direction));
                if (leadingSpeed >= speed - .5f) continue;

                float brakingRoom = Mathf.Max(0f, hit.distance - followingGap);
                float approachSpeed = Mathf.Sqrt(leadingSpeed * leadingSpeed + 2f * TrafficBrakingAcceleration * brakingRoom);
                speedLimitKph = Mathf.Min(speedLimitKph, approachSpeed * 3.6f);
            }
            return speedLimitKph;
        }

        private AIBranchCourse.JumpSpan ResolveJump(float distance)
        {
            foreach (AIBranchCourse.JumpSpan span in currentSection.Jumps)
            {
                if (span.Jump.LinkedRamps && span.Jump == lastLandedJump) continue;
                Vector3 position = transform.position;
                Vector3 direction = span.Jump.Direction;
                float beyondLanding = Vector3.Dot(position - span.Jump.Landing.position, direction);
                bool landed = span.Jump.LinkedRamps
                    ? beyondLanding >= -1.4f && span.Jump.HasLanded(vehicle)
                    : beyondLanding >= 0f && vehicle.GroundedWheelCount > 0 && position.y >= span.Jump.Landing.position.y - 1f;
                if (landed && span.Jump.LinkedRamps) lastLandedJump = span.Jump;
                if (landed && activeJump == span.Jump) activeJump = null;
                if (!landed && distance >= span.Start - JumpBrakingPreview && distance <= span.End + LandingRunout &&
                    beyondLanding < LandingRunout) return span;
            }
            return default;
        }

        private bool GuideJump(AIBranchCourse.Jump jump, ref Vector3 guide, ref float limit)
        {
            Vector3 position = transform.position;
            Vector3 direction = jump.Direction;
            Vector3 fromLip = position - jump.Takeoff.position;
            float along = Vector3.Dot(fromLip, direction);
            float span = Vector3.Dot(jump.Landing.position - jump.Takeoff.position, direction);
            if (along < -JumpRunupDistance)
            {
                // Long straights allow the car to reach full speed before a jump.
                // Budget braking along the approach without taking over steering early.
                if (jump.LinkedRamps)
                {
                    const float brakingAcceleration = 5f;
                    float launchSpeed = jump.LaunchKph / 3.6f;
                    float approachSpeed = Mathf.Sqrt(launchSpeed * launchSpeed + 2f * brakingAcceleration * -along);
                    limit = Mathf.Min(limit, approachSpeed * 3.6f);
                }
                return false;
            }
            activeJump = jump;
            limit = Mathf.Min(limit, jump.LaunchKph + (jump.LinkedRamps ? 0f : 2f));
            guide = jump.Takeoff.position + direction * (along + 10f);
            float height = Mathf.Lerp(jump.Takeoff.position.y, jump.Landing.position.y, along / span);
            return vehicle.GroundedWheelCount == 0 && along > -.4f && along < span + LandingRunout && position.y >= height - .6f;
        }

        private void OnRecovered()
        {
            lastLandedJump = null;
            if (activeJump != null)
            {
                int split = 0;
                foreach (var choice in forkChoices)
                    if (choice.Value == activeJump.EntryPieceId) { split = choice.Key; break; }
                // A failed attempt returns to the last legal gate. Follow the ground continuation from there.
                if (split != 0) forkChoices[split] = branchCourse.PreferredExit(split);
                activeJump = null;
                branchTarget = -1;
            }
            ResetDecisionState();
        }

        private void OnDestroy()
        {
            if (recovery != null) recovery.Recovered -= OnRecovered;
        }

        private AIBakedRacingLine CreateBranchLine(string label)
        {
            var line = new GameObject(label);
            line.transform.SetParent(transform, false);
            return line.AddComponent<AIBakedRacingLine>();
        }

        private void ResolveBranchRoute(int targetIndex, float speedKph)
        {
            if (race.RoundSequence != observedRound || racer.CurrentLap != observedLap)
                ResetForkChoices();
            if (branchTarget != targetIndex)
                BuildBranchSections(targetIndex);
            if (currentSection == null) return;

            int piece = race.TrackedRoadPiece(racer.RacerId);
            var (first, last) = currentSection.SegmentsAt(piece);
            float travelled = currentSection.Line.ProjectDistance(transform.position, first, last);
            float horizon = Mathf.Clamp(5f + speedKph / 3.6f * .9f, 7f, 18f);
            if (!TryCommitFork(currentSection, -travelled, horizon) &&
                !TryCommitFork(upcomingSection, currentSection.Line.Length - travelled, horizon))
                return;

            BuildBranchSections(targetIndex);
            // The new route can have a different distance to the same gate.
            observedTargetIndex = -1;
        }

        private bool TryCommitFork(AIBranchCourse.Section section, float offset, float horizon)
        {
            if (section == null) return false;
            foreach (AIBranchCourse.Fork fork in section.Forks)
            {
                if (forkChoices.ContainsKey(fork.PieceId)) continue;
                float distance = offset + fork.Distance;
                if (distance > horizon) return false;
                if (distance < -1f || Vector3.Dot(transform.forward, fork.Direction) < .15f) continue;
                float approachKph = Mathf.Max(0f, Vector3.Dot(body.linearVelocity, fork.Direction)) * 3.6f;
                if (branchCourse.WaitForJumpApproach(fork.PieceId, temperament, approachKph, distance)) return false;
                float draw = AIBranchCourse.SeededDraw(onlineBranchSeed ?? race.RoundSequence,
                    racer.RacerId, fork.PieceId, racer.CurrentLap);
                forkChoices.Add(fork.PieceId, branchCourse.ChooseExit(fork.PieceId, temperament, approachKph, draw));
                ForkDecisionCount++;
                return true;
            }
            return false;
        }

        private void BuildBranchSections(int targetIndex)
        {
            branchTarget = targetIndex;
            currentBranchLine.MaximumSpeedKph = bakedLines[targetIndex].MaximumSpeedKph;
            currentSection = branchCourse.BuildSection(targetIndex, currentBranchLine, forkChoices);
            int nextIndex = targetIndex + 1;
            upcomingSection = null;
            if (nextIndex >= checkpoints.Length || bakedLines[nextIndex] == null) return;
            upcomingBranchLine.MaximumSpeedKph = bakedLines[nextIndex].MaximumSpeedKph;
            upcomingSection = branchCourse.BuildSection(nextIndex, upcomingBranchLine, forkChoices);
        }

        private void ResetForkChoices()
        {
            lastLandedJump = null;
            if (race != null && observedRound != race.RoundSequence) ForkDecisionCount = 0;
            observedRound = race?.RoundSequence ?? 0;
            observedLap = racer?.CurrentLap ?? 0;
            forkChoices.Clear();
            activeJump = null;
            currentSection = null;
            upcomingSection = null;
            branchTarget = -1;
        }

        private Vector3 ResolveGuidancePosition(int targetIndex, Vector3 targetPosition)
        {
            if (guidanceTargetIndex != targetIndex)
            {
                guidanceTargetIndex = targetIndex;
                Pose previous = SegmentStart(targetIndex);
                Vector3 previousForward = previous.rotation * Vector3.forward;
                turnIncomingDirection = Vector3.ProjectOnPlane(previousForward, Vector3.up).normalized;
                turnGuidanceActive = AIDrivingPolicy.TryCalculateTurnPoint(previous.position, previousForward,
                    targetPosition, checkpoints[targetIndex].forward, out turnGuidancePosition);
            }

            if (turnGuidanceActive && Vector3.Dot(transform.position - turnGuidancePosition,
                    turnIncomingDirection) >= -TurnCommitDistance)
                turnGuidanceActive = false;
            return turnGuidanceActive ? turnGuidancePosition : targetPosition;
        }

        private bool HasUpcomingPerpendicularTurn(int targetIndex, Vector3 targetPosition)
        {
            if (!HasNextSegment(targetIndex)) return false;
            int upcomingIndex = (targetIndex + 1) % checkpoints.Length;
            Transform upcoming = checkpoints[upcomingIndex];
            Vector3 upcomingPosition = upcoming.position + upcoming.right * laneOffset;
            return AIDrivingPolicy.TryCalculateTurnPoint(targetPosition, checkpoints[targetIndex].forward,
                upcomingPosition, upcoming.forward, out _);
        }

        public void ResetToGrid(Pose gridPose)
        {
            recovery.ResetToGrid(gridPose);
            startingPose = gridPose;
            RecoveryCount = 0;
            ForkDecisionCount = 0;
            ResetForkChoices();
            ResetDecisionState();
        }

        private float CalculateSegmentProgress(int targetIndex, Vector3 targetPosition)
        {
            Vector3 start = SegmentStart(targetIndex).position;
            Vector3 segment = targetPosition - start;
            float denominator = segment.sqrMagnitude;
            float progress = denominator > .001f
                ? Vector3.Dot(transform.position - start, segment) / denominator
                : 0f;
            return Mathf.Clamp01(progress);
        }

        private bool HasNextSegment(int targetIndex) =>
            targetIndex + 1 < checkpoints.Length || race.RaceFormat == TrackRaceFormat.Circuit;

        private Pose SegmentStart(int targetIndex)
        {
            if (targetIndex == 0 && race.RaceFormat == TrackRaceFormat.PointToPoint) return startingPose;
            Transform previous = checkpoints[(targetIndex - 1 + checkpoints.Length) % checkpoints.Length];
            return new Pose(previous.position + previous.right * laneOffset, previous.rotation);
        }

        private void UpdateRecovery(float deltaTime, float throttle, int targetIndex, float segmentProgress,
            bool clearingJump)
        {
            if (clearingJump)
            {
                offTrackSeconds = progressStallSeconds = stuckSeconds = 0f;
                return;
            }
            bool tryingToMove = throttle > .2f;
            stuckSeconds = tryingToMove && vehicle.CurrentSpeed < StuckSpeedKilometresPerHour
                ? stuckSeconds + Mathf.Max(0f, deltaTime)
                : 0f;

            int hitCount = Physics.RaycastNonAlloc(transform.position + Vector3.up * .7f, Vector3.down,
                queryHits, 3f, drivableMask, QueryTriggerInteraction.Ignore);
            offTrackSeconds = hitCount == 0
                ? offTrackSeconds + Mathf.Max(0f, deltaTime)
                : 0f;

            if (targetIndex != observedTargetIndex)
            {
                observedTargetIndex = targetIndex;
                bestSegmentProgress = segmentProgress;
                progressStallSeconds = 0f;
            }
            else if (segmentProgress > bestSegmentProgress + .01f)
            {
                bestSegmentProgress = segmentProgress;
                progressStallSeconds = 0f;
            }
            else
            {
                progressStallSeconds += Mathf.Max(0f, deltaTime);
            }

            if (stuckSeconds < StuckRecoverySeconds && offTrackSeconds < OffTrackRecoverySeconds &&
                progressStallSeconds < ProgressRecoverySeconds) return;
            if (recovery.TryRecover()) RecoveryCount++;
            ResetDecisionState();
        }

        private void ResetDecisionState()
        {
            stuckSeconds = 0f;
            offTrackSeconds = 0f;
            progressStallSeconds = 0f;
            bestSegmentProgress = 0f;
            observedTargetIndex = -1;
            guidanceTargetIndex = -1;
            turnGuidanceActive = false;
            LastDecision = default;
            LastGuidanceTarget = null;
            if (vehicle == null) return;
            vehicle.ThrottleInput = 0f;
            vehicle.SteerInput = 0f;
            vehicle.BrakeInput = 0f;
        }

        private void OnDisable()
        {
            if (vehicle != null) SetDrivingEnabled(false);
        }
    }
}
