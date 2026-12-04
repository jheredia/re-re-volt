using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Vehicle
{
    [RequireComponent(typeof(Camera))]
    public sealed class ChaseCamera : MonoBehaviour
    {
        private const float CameraClearance = .23f;
        private readonly RaycastHit[] obstructionHits = new RaycastHit[24];

        [SerializeField] private Vector3 offset = new(0f, 3f, -5f);
        [SerializeField, Min(.1f)] private float followSharpness = 9f;
        [SerializeField, Min(.1f)] private float yawSharpness = 6f;
        [SerializeField, Min(1f)] private float speedForFullResponseKph = 120f;
        [SerializeField, Min(0f)] private float speedFovGain = 11f;
        [SerializeField, Min(0f)] private float speedPullback = 1.05f;
        [SerializeField, Min(0f)] private float maximumImpulse = .18f;

        private Transform target;
        private Rigidbody targetBody;
        private VehicleController targetVehicle;
        private CameraObstacleMap obstacles;
        private Vector3 remoteVelocity;
        private Vector3 previousTargetPosition;
        private Vector3 followFocus;
        private Vector3 impulse;
        private Vector3 presentationPositionOffset;
        private Vector3 presentationLookOffset;
        private float fieldOfViewOverride;
        private float baselineFieldOfView;
        private float heading;
        private float speedBlend;
        private float loadBlend;
        private float lookSide;
        private float airBlend;
        private float clearDistance;
        private float previousForwardSpeed;
        private float gridFraming;
        private int gridCountdown;
        private float landingSpeed;
        private bool wasAirborne;
        private bool motionSampled;
        private bool dynamicFraming = true;
        private PresentationResponseLevel motionLevel = PresentationResponseLevel.Full;

        public Camera Camera { get; private set; }
        public Transform FollowTarget => target;
        public float BaselineFieldOfView => baselineFieldOfView;

        private float MotionScale => motionLevel switch
        {
            PresentationResponseLevel.Off => 0f,
            PresentationResponseLevel.Reduced => .45f,
            _ => 1f
        };

        private void Awake()
        {
            Camera = GetComponent<Camera>();
            UniversalAdditionalCameraData cameraData = Camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            baselineFieldOfView = Camera.fieldOfView;
        }

        public void Initialize(Transform vehicle)
        {
            target = vehicle;
            targetBody = target != null ? target.GetComponent<Rigidbody>() : null;
            targetVehicle = target != null ? target.GetComponent<VehicleController>() : null;
            remoteVelocity = Vector3.zero;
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

        public void SetObstacleMap(CameraObstacleMap map) => obstacles = map;

        public void SetGridCountdown(int count) => gridCountdown = count;

        // Network proxies already have host-measured velocity. Sampling the interpolated pose
        // would turn packet jitter into visible acceleration and camera movement.
        public void SetRemoteMotion(Vector3 velocity) => remoteVelocity = velocity;

        public void AddImpulse(Vector3 worldDisplacement)
        {
            if (motionLevel == PresentationResponseLevel.Off) return;
            impulse = Vector3.ClampMagnitude(impulse + worldDisplacement, maximumImpulse);
        }

        public void AddContactImpulse(Vector3 contact, float strength)
        {
            if (target == null) return;
            Vector3 away = Vector3.ProjectOnPlane(target.position - contact, Vector3.up).normalized;
            AddImpulse((away + Vector3.up * .32f) * strength);
        }

        public void SetPresentationResponse(Vector3 positionOffset, Vector3 lookOffset, float fieldOfView)
        {
            presentationPositionOffset = positionOffset;
            presentationLookOffset = lookOffset;
            fieldOfViewOverride = fieldOfView;
            Camera.fieldOfView = fieldOfView;
        }

        public void ClearPresentationResponse()
        {
            impulse = Vector3.zero;
            presentationPositionOffset = presentationLookOffset = Vector3.zero;
            fieldOfViewOverride = 0f;
            speedBlend = loadBlend = lookSide = airBlend = 0f;
            landingSpeed = 0f;
            motionSampled = wasAirborne = false;
            Camera.fieldOfView = baselineFieldOfView;
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            ClearPresentationResponse();
            previousTargetPosition = target.position;
            followFocus = target.position + Vector3.up * .4f;
            heading = TargetHeading(heading);
            Vector3 desired = target.position + Quaternion.Euler(0f, heading, 0f) * offset;
            clearDistance = GetClearDistance(followFocus, desired - followFocus);
            PositionCamera(followFocus, desired - followFocus, followFocus);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            float delta = Time.unscaledDeltaTime;
            if ((target.position - previousTargetPosition).sqrMagnitude > 64f) SnapToTarget();
            previousTargetPosition = target.position;

            float scale = dynamicFraming ? MotionScale : 0f;
            Vector3 velocity = targetBody != null ? targetBody.linearVelocity : remoteVelocity;
            Vector3 planarVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
            heading = Mathf.LerpAngle(heading, TargetHeading(heading), Ease(yawSharpness, delta));
            Quaternion aim = Quaternion.Euler(0f, heading, 0f);
            Vector3 forward = aim * Vector3.forward;
            Vector3 right = aim * Vector3.right;
            float forwardSpeed = Vector3.Dot(planarVelocity, forward);
            float speed = Mathf.Clamp01(planarVelocity.magnitude * 3.6f / speedForFullResponseKph);
            float acceleration = motionSampled ? (forwardSpeed - previousForwardSpeed) / Mathf.Max(delta, .001f) : 0f;
            previousForwardSpeed = forwardSpeed;
            bool airborne = targetVehicle != null && targetVehicle.IsConfigured && targetVehicle.GroundedWheelCount == 0;
            if (scale > 0f && motionSampled && wasAirborne && !airborne && landingSpeed > 2f)
                AddImpulse(Vector3.down * Mathf.Lerp(.025f, .1f, Mathf.InverseLerp(2f, 9f, landingSpeed)));
            landingSpeed = airborne ? Mathf.Max(landingSpeed, -velocity.y) : 0f;
            wasAirborne = airborne;
            motionSampled = true;

            float gridTarget = Mathf.InverseLerp(1f, 3f, gridCountdown) * MotionScale;
            gridFraming = Mathf.Lerp(gridFraming, gridTarget, Ease(5f, delta));
            speedBlend = Mathf.Lerp(speedBlend, speed * scale, Ease(3.8f, delta));
            loadBlend = Mathf.Lerp(loadBlend, Mathf.Clamp(acceleration / 15f, -1f, 1f) * scale, Ease(4f, delta));
            airBlend = Mathf.Lerp(airBlend, airborne ? scale : 0f, Ease(5f, delta));
            // Short lateral lead keeps the next corner visible without rotating the horizon with a slide.
            float slip = Mathf.Clamp(Vector3.Dot(planarVelocity, right) / 11f, -1f, 1f);
            float steer = targetVehicle != null ? targetVehicle.SteerInput : 0f;
            lookSide = Mathf.Lerp(lookSide, (steer * .58f + slip * .42f) * speedBlend, Ease(5f, delta));
            impulse *= Mathf.Exp(-12f * delta);

            Vector3 focus = target.position + Vector3.up * .4f;
            followFocus.x = Mathf.Lerp(followFocus.x, focus.x, Ease(followSharpness, delta));
            followFocus.y = Mathf.Lerp(followFocus.y, focus.y, Ease(Mathf.Lerp(11f, 6f, airBlend), delta));
            followFocus.z = Mathf.Lerp(followFocus.z, focus.z, Ease(followSharpness, delta));
            followFocus = focus + Vector3.ClampMagnitude(followFocus - focus, .7f);
            Vector3 rig = offset + new Vector3(.63f * gridFraming, .2f * speedBlend + .22f * airBlend - .23f * gridFraming,
                -speedPullback * speedBlend - .24f * loadBlend + .36f * gridFraming);
            Vector3 desired = followFocus + aim * (rig - Vector3.up * .4f) + impulse * scale +
                presentationPositionOffset;
            Vector3 boom = desired - focus;
            float allowed = GetClearDistance(focus, boom);
            clearDistance = Mathf.Min(allowed, Mathf.Lerp(clearDistance, allowed, Ease(7f, delta)));
            float visibility = Mathf.Clamp01(clearDistance / Mathf.Max(.01f, boom.magnitude));
            Vector3 look = Vector3.Lerp(focus, followFocus, .3f * airBlend) +
                (forward * (1.15f * speedBlend) + right * lookSide + presentationLookOffset) * visibility;
            PositionCamera(focus, boom, look);
            Camera.fieldOfView = fieldOfViewOverride > 0f ? fieldOfViewOverride :
                baselineFieldOfView + speedFovGain * speedBlend - 3f * gridFraming;
        }

        private void PositionCamera(Vector3 focus, Vector3 boom, Vector3 look)
        {
            transform.position = focus + boom.normalized * clearDistance;
            Vector3 direction = look - transform.position;
            if (direction.sqrMagnitude > .0001f) transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }

        private float GetClearDistance(Vector3 focus, Vector3 boom)
        {
            float distance = boom.magnitude;
            if (distance < .01f) return distance;
            Vector3 direction = boom / distance;
            if (obstacles != null) return obstacles.GetClearDistance(focus, direction, distance, CameraClearance);
            int count = Physics.SphereCastNonAlloc(focus, CameraClearance, direction, obstructionHits,
                distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = obstructionHits[i];
                Collider collider = hit.collider;
                if (collider == null || collider.attachedRigidbody != null || collider.transform.IsChildOf(target))
                    continue;
                distance = Mathf.Min(distance, Mathf.Max(.04f, hit.distance - .08f));
            }
            return distance;
        }

        private float TargetHeading(float fallback)
        {
            Vector3 planarForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            return planarForward.sqrMagnitude > .04f
                ? Mathf.Atan2(planarForward.x, planarForward.z) * Mathf.Rad2Deg : fallback;
        }

        private static float Ease(float rate, float delta) => 1f - Mathf.Exp(-rate * delta);
    }
}
