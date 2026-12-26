using System;
using Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Vehicle
{
    [RequireComponent(typeof(Camera))]
    public sealed class ChaseCamera : MonoBehaviour
    {
        private readonly RaycastHit[] obstructionHits = new RaycastHit[24];
        private CameraFeedbackTuning tuning;

        private Transform target;
        private Rigidbody targetBody;
        private VehicleController targetVehicle;
        private CameraObstacleMap obstacles;
        private CameraCourseGuide courseGuide;
        private RaceManager courseRace;
        private Vector3 remoteVelocity;
        private Vector3 previousTargetPosition;
        private Vector3 followFocus;
        private Vector3 impulse;
        private Vector3 presentationPositionOffset;
        private Vector3 presentationLookOffset;
        private float fieldOfViewOverride;
        private float heading;
        private float speedBlend;
        private float loadBlend;
        private float lookSide;
        private float airBlend;
        private float clearDistance;
        private float previousForwardSpeed;
        private float gridFraming;
        private int gridCountdown;
        private int remoteCheckpoint = -1;
        private float landingSpeed;
        private float recoveryRemaining;
        private bool wasAirborne;
        private bool remoteAirborne;
        private bool motionSampled;
        private Func<bool> lookBackHeld;
        private bool lookingBack;
        private bool dynamicFraming = true;
        private PresentationResponseLevel motionLevel = PresentationResponseLevel.Full;

        public Camera Camera { get; private set; }
        public Transform FollowTarget => target;
        public float BaselineFieldOfView => tuning.RaceFieldOfView;

        private float MotionScale => motionLevel switch
        {
            PresentationResponseLevel.Off => 0f,
            PresentationResponseLevel.Reduced => tuning.follow.reducedMotionScale,
            _ => 1f
        };

        private void Awake()
        {
            tuning = CameraFeedbackTuning.Shared;
            Camera = GetComponent<Camera>();
            UniversalAdditionalCameraData cameraData = Camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            Camera.fieldOfView = BaselineFieldOfView;
        }

        public void Initialize(Transform vehicle)
        {
            target = vehicle;
            targetBody = target != null ? target.GetComponent<Rigidbody>() : null;
            targetVehicle = target != null ? target.GetComponent<VehicleController>() : null;
            remoteVelocity = Vector3.zero;
            remoteAirborne = false;
            remoteCheckpoint = -1;
            SnapToTarget();
        }

        public void SetMotionLevel(PresentationResponseLevel level)
        {
            motionLevel = level;
            if (level != PresentationResponseLevel.Off) return;
            gridFraming = 0f;
            ClearPresentationResponse();
        }

        public void SetDynamicFraming(bool enabled) => dynamicFraming = enabled;

        public void BindLookBack(Func<bool> isHeld) => lookBackHeld = isHeld;

        public void SetObstacleMap(CameraObstacleMap map) => obstacles = map;

        public void SetCourseGuide(CameraCourseGuide guide, RaceManager race = null)
        {
            courseGuide = guide;
            courseRace = race;
            lookSide = 0f;
        }

        public void SetGridCountdown(int count) => gridCountdown = count;

        // Network proxies already have host-measured velocity. Sampling the interpolated pose
        // would turn packet jitter into visible acceleration and camera movement.
        public void SetRemoteMotion(Vector3 velocity, bool airborne = false, int nextCheckpoint = -1)
        {
            remoteVelocity = velocity;
            remoteAirborne = airborne;
            remoteCheckpoint = nextCheckpoint;
        }

        public void AddImpulse(Vector3 worldDisplacement)
        {
            if (motionLevel == PresentationResponseLevel.Off) return;
            impulse = Vector3.ClampMagnitude(impulse + worldDisplacement, tuning.impacts.maximumDisplacement);
        }

        public void AddContactImpulse(Vector3 contact, float strength)
        {
            if (target == null) return;
            Vector3 away = Vector3.ProjectOnPlane(target.position - contact, Vector3.up).normalized;
            AddImpulse((away + Vector3.up * tuning.impacts.contactLiftRatio) * strength);
        }

        public void PresentWeaponImpact(Vector3 contact) => AddContactImpulse(contact, tuning.impacts.weaponHitDisplacement);

        public void PresentRemoteCollision(Vector3 contact, float strength) =>
            AddContactImpulse(contact, Interpolate(tuning.impacts.remoteCollisionDisplacement, strength));

        public void PresentRemoteLanding(float strength) =>
            AddImpulse(Vector3.down * Interpolate(tuning.airborne.remoteLandingDip, strength));

        internal void PresentLocalCollision(Vector3 normal, float contactImpulse)
        {
            CameraFeedbackTuning.ImpactSettings hits = tuning.impacts;
            float strength = Mathf.InverseLerp(hits.localCollisionImpulse.x, hits.localCollisionImpulse.y, contactImpulse);
            Vector3 away = -Vector3.ProjectOnPlane(normal, Vector3.up);
            AddImpulse((away * hits.localCollisionDisplacement + Vector3.up * hits.localCollisionLift) * strength);
        }

        public void SetPresentationResponse(Vector3 positionOffset, Vector3 lookOffset, float fieldOfView)
        {
            presentationPositionOffset = positionOffset;
            presentationLookOffset = lookOffset;
            fieldOfViewOverride = fieldOfView;
            if (isActiveAndEnabled) Camera.fieldOfView = fieldOfView;
        }

        public void ClearPresentationResponse()
        {
            impulse = Vector3.zero;
            presentationPositionOffset = presentationLookOffset = Vector3.zero;
            fieldOfViewOverride = 0f;
            speedBlend = loadBlend = lookSide = airBlend = 0f;
            landingSpeed = recoveryRemaining = 0f;
            motionSampled = wasAirborne = false;
            // The highlight or photo camera owns the lens while the chase driver is disabled.
            if (isActiveAndEnabled) Camera.fieldOfView = BaselineFieldOfView;
        }

        public void SnapToTarget() => SnapToTarget(false);

        public void ReframeAfterRecovery() => SnapToTarget(true);

        private void SnapToTarget(bool recovering)
        {
            if (target == null) return;
            ClearPresentationResponse();
            previousTargetPosition = target.position;
            followFocus = target.position + Vector3.up * tuning.follow.aimHeight;
            heading = TargetHeading(heading);
            lookingBack = WantsLookBack();
            recoveryRemaining = recovering && dynamicFraming && MotionScale > 0f ? tuning.shots.respawnSettleSeconds : 0f;
            float settle = recoveryRemaining > 0f ? MotionScale : 0f;
            Vector3 rig = tuning.follow.offset + tuning.shots.respawnOffset * settle;
            if (lookingBack) rig += tuning.shots.lookBackOffset;
            Vector3 desired = target.position + Quaternion.Euler(0f, heading + (lookingBack ? 180f : 0f), 0f) * rig;
            clearDistance = GetClearDistance(followFocus, desired - followFocus);
            PositionCamera(followFocus, desired - followFocus, followFocus);
            SetRaceLens(lookingBack, -tuning.shots.respawnFieldOfViewReduction * settle);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            float delta = Time.unscaledDeltaTime;
            if ((target.position - previousTargetPosition).sqrMagnitude > 64f) SnapToTarget();
            previousTargetPosition = target.position;
            bool back = WantsLookBack();
            bool switchedView = back != lookingBack;
            lookingBack = back;

            CameraFeedbackTuning.FollowSettings follow = tuning.follow;
            CameraFeedbackTuning.SpeedSettings speedResponse = tuning.speed;
            CameraFeedbackTuning.CornerSettings corner = tuning.cornering;
            CameraFeedbackTuning.AirSettings air = tuning.airborne;
            CameraFeedbackTuning.ShotSettings shots = tuning.shots;
            float scale = dynamicFraming ? MotionScale : 0f;
            float settling = recoveryRemaining > 0f && shots.respawnSettleSeconds > 0f
                ? Mathf.SmoothStep(0f, 1f, recoveryRemaining / shots.respawnSettleSeconds) * scale : 0f;
            recoveryRemaining = Mathf.Max(0f, recoveryRemaining - delta);
            Vector3 velocity = targetVehicle != null ? targetVehicle.PresentationVelocity :
                targetBody != null ? targetBody.linearVelocity : remoteVelocity;
            Vector3 planarVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
            heading = Mathf.LerpAngle(heading, TargetHeading(heading), Ease(follow.yawSharpness, delta));
            Quaternion aim = Quaternion.Euler(0f, heading, 0f);
            Vector3 forward = aim * Vector3.forward;
            Vector3 right = aim * Vector3.right;
            float forwardSpeed = Vector3.Dot(planarVelocity, forward);
            float speed = Mathf.Clamp01(planarVelocity.magnitude * 3.6f / speedResponse.fullResponseAtKph);
            float acceleration = motionSampled ? (forwardSpeed - previousForwardSpeed) / Mathf.Max(delta, .001f) : 0f;
            previousForwardSpeed = forwardSpeed;
            bool airborne = targetVehicle != null
                ? targetVehicle.IsConfigured && targetVehicle.GroundedWheelCount == 0 : remoteAirborne;
            if (targetVehicle != null && scale > 0f && motionSampled && wasAirborne && !airborne && landingSpeed > air.landingSpeed.x)
            {
                float strength = Mathf.InverseLerp(air.landingSpeed.x, air.landingSpeed.y, landingSpeed);
                AddImpulse(Vector3.down * Interpolate(air.localLandingDip, strength));
            }
            landingSpeed = airborne ? Mathf.Max(landingSpeed, -velocity.y) : 0f;
            wasAirborne = airborne;
            motionSampled = true;

            float gridTarget = Mathf.InverseLerp(1f, 3f, gridCountdown) * MotionScale;
            gridFraming = Mathf.Lerp(gridFraming, gridTarget, Ease(shots.gridTransitionSharpness, delta));
            float gridWide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, 1f, gridFraming));
            float gridClose = Mathf.Sin(Mathf.PI * gridFraming) * MotionScale;
            speedBlend = Mathf.Lerp(speedBlend, speed * scale, Ease(speedResponse.responseSharpness, delta));
            float load = Mathf.Clamp(acceleration / speedResponse.fullLoadAtAcceleration, -1f, 1f);
            loadBlend = Mathf.Lerp(loadBlend, load * scale, Ease(speedResponse.loadSharpness, delta));
            airBlend = Mathf.Lerp(airBlend, airborne ? scale : 0f, Ease(air.transitionSharpness, delta));
            // Short lateral lead keeps the next corner visible without rotating the horizon with a slide.
            float slip = Mathf.Clamp(Vector3.Dot(planarVelocity, right) / corner.fullDriftAtSideSpeed, -1f, 1f);
            float steer = targetVehicle != null ? targetVehicle.SteerInput : 0f;
            float bend = back || forwardSpeed < corner.minimumForwardSpeed || scale <= 0f ? 0f : LeadIntoCurve(forward, right, speed);
            float lateral = steer * corner.steeringLead + slip * corner.driftLead + bend * Interpolate(corner.routeLead, Mathf.Abs(slip));
            lookSide = Mathf.Lerp(lookSide, lateral * speedBlend, Ease(corner.aimSharpness, delta));
            impulse *= Mathf.Exp(-tuning.impacts.decaySharpness * delta);

            Vector3 focus = target.position + Vector3.up * follow.aimHeight;
            float planarResponse = Ease(follow.planarSharpness, delta);
            followFocus.x = Mathf.Lerp(followFocus.x, focus.x, planarResponse);
            followFocus.y = Mathf.Lerp(followFocus.y, focus.y, Ease(Mathf.Lerp(follow.groundHeightSharpness, air.heightSharpness, airBlend), delta));
            followFocus.z = Mathf.Lerp(followFocus.z, focus.z, planarResponse);
            followFocus = focus + Vector3.ClampMagnitude(followFocus - focus, follow.maximumFocusLag);
            Vector3 rig = follow.offset + new Vector3(0f, speedResponse.heightGain * speedBlend + air.heightGain * airBlend,
                -speedResponse.pullback * speedBlend - speedResponse.accelerationAndBrakingTravel * loadBlend) +
                shots.wideGridOffset * gridWide + shots.closeGridOffset * gridClose + shots.respawnOffset * settling;
            if (back) rig += shots.lookBackOffset;
            Quaternion viewHeading = back ? Quaternion.Euler(0f, heading + 180f, 0f) : aim;
            Vector3 desired = followFocus + viewHeading * (rig - Vector3.up * follow.aimHeight) + impulse * scale +
                presentationPositionOffset;
            Vector3 boom = desired - focus;
            float allowed = GetClearDistance(focus, boom);
            // Each side gets its own clearance on the cut rather than inheriting the previous view's boom length.
            float boomReturn = Ease(tuning.occlusion.boomReturnSharpness, delta);
            clearDistance = switchedView ? allowed : Mathf.Min(allowed, Mathf.Lerp(clearDistance, allowed, boomReturn));
            float visibility = Mathf.Clamp01(clearDistance / Mathf.Max(.01f, boom.magnitude));
            Vector3 forwardLead = forward * (speedResponse.forwardAim * speedBlend);
            Vector3 lead = back ? -forwardLead : forwardLead + right * lookSide;
            Vector3 look = Vector3.Lerp(focus, followFocus, air.aimFocusBlend * airBlend) +
                (lead + presentationLookOffset) * visibility;
            PositionCamera(focus, boom, look);
            SetRaceLens(back, speedResponse.fieldOfViewGain * speedBlend + shots.wideGridFieldOfViewOffset * gridWide +
                shots.closeGridFieldOfViewOffset * gridClose - shots.respawnFieldOfViewReduction * settling);
        }

        private float LeadIntoCurve(Vector3 forward, Vector3 right, float speed)
        {
            if (courseGuide == null) return 0f;
            int nextCheckpoint = remoteCheckpoint;
            if (courseRace != null && courseRace.TryGetRacer(target.gameObject, out RacerState racer))
                nextCheckpoint = racer.NextCheckpointIndex;
            float distance = Interpolate(tuning.cornering.previewDistance, speed);
            if (!courseGuide.TrySampleDirection(nextCheckpoint, target.position, distance, out Vector3 guide) ||
                Vector3.Dot(forward, guide) < tuning.cornering.minimumAlignment) return 0f;
            return Vector3.Dot(right, guide);
        }

        private void SetRaceLens(bool lookBack, float feedback)
        {
            float authored = BaselineFieldOfView + feedback + (lookBack ? tuning.shots.lookBackFieldOfViewOffset : 0f);
            Camera.fieldOfView = fieldOfViewOverride > 0f ? fieldOfViewOverride : Mathf.Clamp(authored, 1f, 179f);
        }

        private void PositionCamera(Vector3 focus, Vector3 boom, Vector3 look)
        {
            transform.position = focus + boom.normalized * clearDistance;
            Vector3 direction = look - transform.position;
            if (direction.sqrMagnitude > .0001f) transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }

        public void FrameShowcase(Vector3 focus, Vector3 offsetFromFocus, float fov)
        {
            clearDistance = GetClearDistance(focus, offsetFromFocus);
            PositionCamera(focus, offsetFromFocus, focus);
            Camera.fieldOfView = fov;
        }

        internal void FrameTrackside(Vector3 position, Vector3 focus, float fov)
        {
            Vector3 direction = focus - position;
            Quaternion rotation = direction.sqrMagnitude > .001f
                ? Quaternion.LookRotation(direction, Vector3.up) : transform.rotation;
            transform.SetPositionAndRotation(position, rotation);
            Camera.fieldOfView = fov;
        }

        private float GetClearDistance(Vector3 focus, Vector3 boom)
        {
            float distance = boom.magnitude;
            if (distance < .01f) return distance;
            Vector3 direction = boom / distance;
            CameraFeedbackTuning.OcclusionSettings clearance = tuning.occlusion;
            if (obstacles != null) return obstacles.GetClearDistance(focus, direction, distance, clearance.boomRadius, clearance.obstaclePadding);
            if (Physics.SphereCast(focus, clearance.boomRadius, direction, out RaycastHit cameraBoundary,
                    distance, CameraObstacleMap.CameraClearanceMask, QueryTriggerInteraction.Collide))
                distance = Mathf.Max(.04f, cameraBoundary.distance - clearance.obstaclePadding);
            int count = Physics.SphereCastNonAlloc(focus, clearance.boomRadius, direction, obstructionHits,
                distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = obstructionHits[i];
                Collider collider = hit.collider;
                if (collider == null || collider.attachedRigidbody != null || collider.transform.IsChildOf(target))
                    continue;
                distance = Mathf.Min(distance, Mathf.Max(.04f, hit.distance - clearance.obstaclePadding));
            }
            return distance;
        }

        private float TargetHeading(float fallback)
        {
            Vector3 planarForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            return planarForward.sqrMagnitude > .04f
                ? Mathf.Atan2(planarForward.x, planarForward.z) * Mathf.Rad2Deg : fallback;
        }

        private bool WantsLookBack() => dynamicFraming && lookBackHeld?.Invoke() == true;

        private static float Interpolate(Vector2 endpoints, float fraction) => Mathf.Lerp(endpoints.x, endpoints.y, fraction);

        private static float Ease(float rate, float delta) => 1f - Mathf.Exp(-rate * delta);
    }
}
