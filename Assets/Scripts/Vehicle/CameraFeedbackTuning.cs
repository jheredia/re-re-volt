using System;
using UnityEngine;

namespace Vehicle
{
    /// <summary>Shared authoring values for the race cameras created at runtime.</summary>
    public sealed class CameraFeedbackTuning : ScriptableObject
    {
        private const string ResourceName = "CameraFeedbackTuning";
        private static CameraFeedbackTuning shared;

        [SerializeField] internal FollowSettings follow = new();
        [SerializeField] internal SpeedSettings speed = new();
        [SerializeField] internal CornerSettings cornering = new();
        [SerializeField] internal AirSettings airborne = new();
        [SerializeField] internal ImpactSettings impacts = new();
        [SerializeField] internal ShotSettings shots = new();
        [SerializeField] internal OcclusionSettings occlusion = new();
        [SerializeField] internal FinishSettings finish = new();

        public float RaceFieldOfView => follow.raceFieldOfView;

        public static CameraFeedbackTuning Shared
        {
            get
            {
                if (shared != null) return shared;
                shared = Resources.Load<CameraFeedbackTuning>(ResourceName);
                if (shared == null)
                {
                    shared = CreateInstance<CameraFeedbackTuning>();
                    shared.hideFlags = HideFlags.HideAndDontSave;
                }
                return shared;
            }
        }

        [Serializable]
        internal sealed class FollowSettings
        {
            [SerializeField, Tooltip("Position relative to the car. Negative Z places the camera behind it.")]
            internal Vector3 offset = new(0f, 3f, -5f);
            [SerializeField, Range(25f, 100f)] internal float raceFieldOfView = 65f;
            [SerializeField, Min(0f)] internal float aimHeight = .4f;
            [SerializeField, Min(.1f)] internal float planarSharpness = 9f;
            [SerializeField, Min(.1f)] internal float yawSharpness = 6f;
            [SerializeField, Min(.1f)] internal float groundHeightSharpness = 11f;
            [SerializeField, Min(0f)] internal float maximumFocusLag = .7f;
            [SerializeField, Range(0f, 1f)] internal float reducedMotionScale = .45f;
        }

        [Serializable]
        internal sealed class SpeedSettings
        {
            [SerializeField, Min(1f)] internal float fullResponseAtKph = 120f;
            [SerializeField, Min(0f)] internal float fieldOfViewGain = 11f;
            [SerializeField, Min(0f)] internal float pullback = 1.05f;
            [SerializeField] internal float heightGain = .2f;
            [SerializeField, Min(0f)] internal float forwardAim = 1.15f;
            [SerializeField, Min(.1f)] internal float responseSharpness = 3.8f;
            [SerializeField, Min(.1f)] internal float fullLoadAtAcceleration = 15f;
            [SerializeField, Min(0f)] internal float accelerationAndBrakingTravel = .24f;
            [SerializeField, Min(.1f)] internal float loadSharpness = 4f;
        }

        [Serializable]
        internal sealed class CornerSettings
        {
            [SerializeField, Tooltip("Route preview distance in metres at low and maximum response speed.")]
            internal Vector2 previewDistance = new(3.5f, 12f);
            [SerializeField, Min(0f)] internal float minimumForwardSpeed = 3f;
            [SerializeField, Min(0f)] internal float maximumRouteDeviation = 6f;
            [SerializeField, Range(0f, 1f), Tooltip("Minimum forward alignment required before the route can influence aim.")]
            internal float minimumAlignment = .25f;
            [SerializeField, Min(.1f), Tooltip("Sideways speed in metres per second for full drift lead.")]
            internal float fullDriftAtSideSpeed = 11f;
            [SerializeField, Min(0f)] internal float steeringLead = .58f;
            [SerializeField, Min(0f)] internal float driftLead = .42f;
            [SerializeField, Tooltip("Maximum route lead in metres while straight and at full lateral slip.")]
            internal Vector2 routeLead = new(1.3f, .45f);
            [SerializeField, Min(.1f)] internal float aimSharpness = 5f;
        }

        [Serializable]
        internal sealed class AirSettings
        {
            [SerializeField] internal float heightGain = .22f;
            [SerializeField, Min(.1f)] internal float heightSharpness = 6f;
            [SerializeField, Range(0f, 1f)] internal float aimFocusBlend = .3f;
            [SerializeField, Min(.1f)] internal float transitionSharpness = 5f;
            [SerializeField, Tooltip("Downward speed in metres per second for minimum and full local landing dip.")]
            internal Vector2 landingSpeed = new(2f, 9f);
            [SerializeField, Tooltip("Minimum and maximum downward camera displacement in metres.")]
            internal Vector2 localLandingDip = new(.025f, .10f);
            [SerializeField, Tooltip("Minimum and maximum downward camera displacement for a remote landing.")]
            internal Vector2 remoteLandingDip = new(.025f, .085f);
        }

        [Serializable]
        internal sealed class ImpactSettings
        {
            [SerializeField, Min(0f)] internal float maximumDisplacement = .18f;
            [SerializeField, Min(.1f)] internal float decaySharpness = 12f;
            [SerializeField, Tooltip("Observed contact impulse for minimum and full camera reaction.")]
            internal Vector2 localCollisionImpulse = new(.75f, 16f);
            [SerializeField, Min(0f)] internal float localCollisionDisplacement = .18f;
            [SerializeField, Min(0f)] internal float localCollisionLift = .045f;
            [SerializeField, Tooltip("Minimum and maximum camera displacement for an inferred remote collision.")]
            internal Vector2 remoteCollisionDisplacement = new(.05f, .13f);
            [SerializeField, Min(0f)] internal float weaponHitDisplacement = .12f;
            [SerializeField, Min(0f)] internal float contactLiftRatio = .32f;
        }

        [Serializable]
        internal sealed class ShotSettings
        {
            [SerializeField] internal Vector3 lookBackOffset = Vector3.zero;
            [SerializeField] internal float lookBackFieldOfViewOffset;
            [SerializeField, Min(0f)] internal float respawnSettleSeconds = .38f;
            [SerializeField] internal Vector3 respawnOffset = new(0f, .2f, .62f);
            [SerializeField, Min(0f)] internal float respawnFieldOfViewReduction = 3.5f;
            [SerializeField] internal Vector3 wideGridOffset = new(.82f, .69f, -.58f);
            [SerializeField] internal Vector3 closeGridOffset = new(.54f, -.58f, 1.05f);
            [SerializeField] internal float wideGridFieldOfViewOffset = 4f;
            [SerializeField] internal float closeGridFieldOfViewOffset = -3f;
            [SerializeField, Min(.1f)] internal float gridTransitionSharpness = 5f;
        }

        [Serializable]
        internal sealed class OcclusionSettings
        {
            [SerializeField, Min(.01f)] internal float boomRadius = .23f;
            [SerializeField, Min(0f)] internal float obstaclePadding = .08f;
            [SerializeField, Min(.1f)] internal float boomReturnSharpness = 7f;
            [SerializeField, Min(0f)] internal float decorationDistance = 5f;
            [SerializeField, Min(0f)] internal float decorationHoldSeconds = .10f;
            [SerializeField, Min(0f)] internal float combatAndPickupDistance = 7f;
            [SerializeField, Min(0f)] internal float foregroundDepthAllowance = .25f;
            [SerializeField, Range(0f, 1f)] internal float minimumForegroundArea = .022f;
            [SerializeField, Tooltip("Minimum projected width and height as fractions of the viewport.")]
            internal Vector2 minimumForegroundSize = new(.14f, .16f);
            [SerializeField] internal Rect forwardRoadCorridor = new(.16f, .04f, .68f, .76f);
        }

        [Serializable]
        internal sealed class FinishSettings
        {
            [SerializeField, Min(0f)] internal float pointToPointHoldSeconds = 1.15f;
            [SerializeField, Range(25f, 100f)] internal float fieldOfView = 46f;
            [SerializeField] internal float yaw = 137f;
            [SerializeField, Range(5f, 78f)] internal float pitch = 17f;
            [SerializeField, Range(2.1f, 9f)] internal float distance = 4.2f;
            [SerializeField, Min(0f)] internal float aimHeight = .36f;
            [SerializeField, Range(.1f, 2f)] internal float replaySpeed = .7f;
            [SerializeField, Min(0f), Tooltip("Hold on the last pose, measured in unscaled seconds.")]
            internal float replayEndHoldSeconds = .7857143f;
            [SerializeField, Min(1f)] internal float replayMaximumDistance = 13f;
        }
    }
}
