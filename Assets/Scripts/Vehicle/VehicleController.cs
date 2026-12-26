using System;
using System.Collections.Generic;
using UnityEngine;
using Weapons;

namespace Vehicle
{

    /// <summary>
    /// Arcade RC-car driving controller using Unity WheelColliders.
    /// Handles engine torque, braking, steering, drifting and surface friction.
    /// Attach to a vehicle Rigidbody. Requries 4 WheelColliders as children, named "Wheel_FL", "Wheel_FR", "Wheel_RL" and "Wheel_RR".
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        #region Wheel References
        // Wheel Colliders
        [Header("Wheel Colliders")]
        [SerializeField] private WheelCollider wheelFL;
        [SerializeField] private WheelCollider wheelFR;
        [SerializeField] private WheelCollider wheelRL;
        [SerializeField] private WheelCollider wheelRR;

        // Wheel Meshes        
        [Header("Wheel Meshes")]
        [SerializeField] private Transform meshFL;
        [SerializeField] private Transform meshFR;
        [SerializeField] private Transform meshRL;
        [SerializeField] private Transform meshRR;
        [SerializeField, HideInInspector] private float wheelVisualScale = 1f;
        [SerializeField, HideInInspector] private Vector2 tireProfile;

        #endregion

        #region Engine
        [Header("Engine")]
        [SerializeField] private float maxMotorTorque = 800f; // Maximum torque the engine can apply to the wheels
        [SerializeField] private float maxBrakeTorque = 2000f; // Maximum torque the brakes can apply to the wheels
        [SerializeField] private float maxSpeed = 120f / 3.6f; // Travel speed cap in m/s

        #endregion

        #region Steering
        [Header("Steering")]
        [SerializeField] private float maxSteerAngle = 40f; // Maximum steering angle in degrees
        #endregion

        #region Grip
        [Header("Grip")]
        [SerializeField] private float normalRearGrip = 1.5f; // Sideways stiffness
        private const float CoastingDriftSidewaysGrip = .78f;
        #endregion

        #region Downforce
        [Header("Stability")]
        [SerializeField] private float downforce = 50f; // Downforce applied to the car
        #endregion

        #region Centre of Mass
        [Header("Center of Mass")]
        [SerializeField] private Vector3 centerOfMassOffset = new Vector3(0, -0.2f, 0); // Lowering the center of mass for better stability
        #endregion

        #region Runtime State
        private Rigidbody vehicleRigidBody;
        private Vector3 prePhysicsVelocity;
        private Vector3 prePhysicsAngularVelocity;
        private Vector3 roadNormal = Vector3.up;
        private bool supportedBeforePhysics;
        private float nextWallSparkTime;
        private const float LandingRecoverySeconds = .18f;
        private const float BriefAirborneSeconds = .10f;
        private const float MaximumLandingRebound = .65f;
        private const float ChassisRockMaxSpeed = 1.25f;
        private const float ChassisRockRollRate = 3.25f;
        private const float ChassisRockMaxRollAcceleration = 36f;
        private const float ChassisRockSideAcceleration = 4.5f;
        private int trackBarrierLayer;
        private readonly HashSet<Collider> chassisSupports = new();
        private float airborneSeconds;
        private float landingSeconds;
        private Vector3 landingNormal = Vector3.up;
        private float LandingGrip => Mathf.Lerp(.85f, 1f, 1f - landingSeconds / LandingRecoverySeconds);
        private bool inputEnabled = true; // Can be used to disable input when the car is flipped or during cutscenes
        private float combatGrip = 1f;
        private float combatMotor = 1f;
        private float combatSteering = 1f;
        private float frontLeftGrip = 1f;
        private float frontRightGrip = 1f;
        private float forwardLeftBaseline = 1f;
        private float forwardRightBaseline = 1f;
        private float rearLeftForwardBaseline = 1f;
        private float rearRightForwardBaseline = 1f;
        private float surfaceFrontLeft = 1f;
        private float surfaceFrontRight = 1f;
        private float surfaceRearLeft = 1f;
        private float surfaceRearRight = 1f;
        private HandlingModelId selectedHandlingModel = HandlingModelCatalog.Default;
        private IVehicleHandlingModelRuntime handlingModelRuntime;
        private DirectionChangeTimer directionChangeTimer;

        public bool HasCombatModifier => combatGrip < 1f || combatMotor < 1f || combatSteering < 1f;
        public float CombatGripMultiplier => combatGrip;
        public bool CombatBoostActive { get; private set; }

        public void SetCombatBoost(bool active) => CombatBoostActive = active;
        public float AverageRoadGripMultiplier =>
            (surfaceFrontLeft + surfaceFrontRight + surfaceRearLeft + surfaceRearRight) * .25f;
        internal float CombatSteeringMultiplier => combatSteering;
        internal float MaximumSpeedMetersPerSecond => maxSpeed;
        // Raising the speed cap should not retune steering assistance at existing speeds.
        internal float SteeringReferenceSpeedMetersPerSecond => Mathf.Min(maxSpeed, 25f);
        internal float MaximumSteerAngle => maxSteerAngle * 1.15f;
        internal float SpeedMetersPerSecond => vehicleRigidBody != null ? vehicleRigidBody.linearVelocity.magnitude : 0f;
        internal float SignedLongitudinalSpeed => vehicleRigidBody != null
            ? Vector3.Dot(vehicleRigidBody.linearVelocity, transform.forward)
            : 0f;
        internal float LateralSpeed => vehicleRigidBody != null
            ? Vector3.Dot(vehicleRigidBody.linearVelocity, transform.right)
            : 0f;
        internal float CurrentYawRateDegreesPerSecond => vehicleRigidBody != null
            ? Vector3.Dot(vehicleRigidBody.angularVelocity, roadNormal) * Mathf.Rad2Deg
            : 0f;
        internal int GroundedWheelCount => IsConfigured
            ? (wheelFL.isGrounded ? 1 : 0) + (wheelFR.isGrounded ? 1 : 0) +
              (wheelRL.isGrounded ? 1 : 0) + (wheelRR.isGrounded ? 1 : 0)
            : 0;

        internal bool HasWheelContact(Collider surface) => surface != null && IsConfigured &&
            (Touches(wheelFL, surface) || Touches(wheelFR, surface) || Touches(wheelRL, surface) || Touches(wheelRR, surface));

        private static bool Touches(WheelCollider wheel, Collider surface) =>
            wheel.GetGroundHit(out WheelHit hit) && hit.collider == surface;
        public HandlingModelId SelectedHandlingModel => selectedHandlingModel;
        public HandlingModelId ActiveHandlingModel => GetHandlingModelRuntime().Id;
        public bool HasHandlingModelFallback => SelectedHandlingModel != ActiveHandlingModel;
        public HandlingMotionSample CurrentHandlingSample { get; private set; }
        public bool IsDirectionChangeMeasuring => directionChangeTimer.IsMeasuring;
        public double DirectionChangeElapsedSeconds => directionChangeTimer.ElapsedSeconds;
        public int CompletedDirectionChanges => directionChangeTimer.CompletedCount;
        public DirectionChangeMeasurement LastDirectionChange => directionChangeTimer.LastCompleted;

        // These multipliers never enable input or mutate the authored handling values.
        public void SetCombatModifiers(float grip, float motor, float steering)
        {
            combatGrip = Mathf.Clamp01(grip);
            combatMotor = Mathf.Clamp01(motor);
            combatSteering = Mathf.Clamp01(steering);
            GetHandlingModelRuntime().OnCombatModifiersChanged(this);
        }

        internal void ApplyBaselineCombatGrip()
        {
            if (!IsConfigured) return;
            SetWheelSidewaysStiffness(wheelFL, frontLeftGrip * combatGrip);
            SetWheelSidewaysStiffness(wheelFR, frontRightGrip * combatGrip);
            SetWheelSidewaysStiffness(wheelRL, normalRearGrip * combatGrip);
            SetWheelSidewaysStiffness(wheelRR, normalRearGrip * combatGrip);
        }

        public void ClearCombatModifiers() => SetCombatModifiers(1f, 1f, 1f);

        // Raw inputs (set by InputHandler or AIDriverController)
        [HideInInspector] public float ThrottleInput; // -1 to 1
        [HideInInspector] public float BrakeInput; // 0 to 1
        [HideInInspector] public float SteerInput; // -1 to 1

        // Computed
        internal bool IsTraversingLoop { get; private set; }
        private CollisionDetectionMode previousLoopCollisionMode;
        internal float LoopTraversalSpeed { private get; set; }
        public float CurrentSpeed => (IsTraversingLoop ? LoopTraversalSpeed : SpeedMetersPerSecond) * 3.6f;
        public Vector3 PresentationVelocity => IsTraversingLoop ? transform.forward * LoopTraversalSpeed :
            vehicleRigidBody != null ? vehicleRigidBody.linearVelocity : Vector3.zero;
        /// <summary>Measured spin of the two driven WheelColliders; this is wheel RPM, not motor shaft RPM.</summary>
        public float RearWheelRpm => wheelRL != null && wheelRR != null
            ? (Mathf.Abs(wheelRL.rpm) + Mathf.Abs(wheelRR.rpm)) * .5f : 0f;
        /// <summary>Presentation-only virtual engine revs; no gearbox or motor torque depends on this value.</summary>
        public float EngineRpm { get; private set; } = ArcadeEngineTachometer.IdleRpm;
        public bool IsDrifting { get; private set; }
        internal float AppliedBrakeFraction { get; private set; }
        public bool HasTireScrub => inputEnabled && (IsDrifting || AppliedBrakeFraction >= .55f) &&
            GroundedWheelCount > 0 && CurrentSpeed >= 6f;
        public bool IsConfigured => wheelFL != null && wheelFR != null && wheelRL != null && wheelRR != null;
        public event Action<Vector3, Vector3> WallGrindObserved;
        #endregion


        private void Awake()
        {
            trackBarrierLayer = LayerMask.NameToLayer("TrackBarrier");
            TryGetComponent<Rigidbody>(out vehicleRigidBody);
            if (vehicleRigidBody == null)
            {
                Debug.LogError("VehicleController requires a Rigidbody component.");
                enabled = false;
                return;
            }

            // Set the center of mass for better stability
            vehicleRigidBody.centerOfMass = centerOfMassOffset;
            if (IsConfigured) CacheFrontGrip();
            GetHandlingModelRuntime();
        }

        void FixedUpdate()
        {
            if (!IsConfigured || IsTraversingLoop) return;
            Vector3 previousVelocity = prePhysicsVelocity;
            prePhysicsVelocity = vehicleRigidBody.linearVelocity;
            prePhysicsAngularVelocity = vehicleRigidBody.angularVelocity;
            if (!inputEnabled)
            {
                AppliedBrakeFraction = 0f;
                supportedBeforePhysics = false;
                airborneSeconds = landingSeconds = 0f;
                wheelRL.motorTorque = wheelRR.motorTorque = 0f;
                ApplyBrake(maxBrakeTorque); // Apply brakes to stop the car if input is disabled
                EngineRpm = ArcadeEngineTachometer.Step(EngineRpm, 0f, 0f, false, Time.fixedDeltaTime);
                return;
            }

            Vector3 contactNormal = SampleRoadGrip();
            int groundedWheels = GroundedWheelCount;
            supportedBeforePhysics = groundedWheels >= 2;
            float travelCap = CombatBoostActive ? Mathf.Max(maxSpeed, CombatTuning.BatterySpeedCap) : maxSpeed;
            Vector3 travelVelocity = prePhysicsVelocity;
            if (CombatBoostActive && supportedBeforePhysics && BrakeInput <= .05f && ThrottleInput >= 0f)
            {
                Vector3 boostDirection = Vector3.ProjectOnPlane(transform.forward, roadNormal).normalized;
                travelVelocity += boostDirection * (CombatTuning.BatteryAcceleration * combatMotor * Time.fixedDeltaTime);
            }
            // Clamp travel, not suspension or jump velocity, and keep the requested motor torque.
            Vector3 limitedVelocity = DirectionAwareWheelColliderModel.LimitTravelSpeed(
                travelVelocity, airborneSeconds >= BriefAirborneSeconds && groundedWheels == 0
                    ? Vector3.up : roadNormal, travelCap);
            if (limitedVelocity != prePhysicsVelocity) vehicleRigidBody.linearVelocity = limitedVelocity;
            prePhysicsVelocity = limitedVelocity;
            UpdateLanding(groundedWheels, previousVelocity, contactNormal);
            if (landingSeconds > 0f && groundedWheels > 0 && contactNormal.sqrMagnitude > .5f)
            {
                // Absorb suspension kickback, without removing speed along the road.
                float rebound = Vector3.Dot(prePhysicsVelocity, contactNormal) - MaximumLandingRebound;
                if (rebound > 0f)
                {
                    prePhysicsVelocity -= contactNormal * rebound;
                    vehicleRigidBody.linearVelocity = prePhysicsVelocity;
                }
            }
            GetHandlingModelRuntime().FixedStep(this);
            if (!TryRockChassis(groundedWheels))
            {
                if (groundedWheels == 0) ApplyAirControl();
                else if (groundedWheels >= 2 && landingSeconds > 0f) StabilizeTouchdown();
            }
            // Slicks reduce drive and braking traction as well as lateral grip.
            float traction = Mathf.Lerp(.65f, 1f, combatGrip);
            ApplyForwardRoadGrip(wheelFL, forwardLeftBaseline, surfaceFrontLeft * traction);
            ApplyForwardRoadGrip(wheelFR, forwardRightBaseline, surfaceFrontRight * traction);
            ApplyForwardRoadGrip(wheelRL, rearLeftForwardBaseline, surfaceRearLeft * traction);
            ApplyForwardRoadGrip(wheelRR, rearRightForwardBaseline, surfaceRearRight * traction);
            RecordHandlingSample();
            EngineRpm = ArcadeEngineTachometer.Step(EngineRpm, CurrentSpeed, ThrottleInput,
                IsDrifting, Time.fixedDeltaTime);
        }

        private void OnCollisionEnter(Collision collision) => HandleCollision(collision);

        private void OnCollisionStay(Collision collision) => HandleCollision(collision);

        private void OnCollisionExit(Collision collision) => chassisSupports.Remove(collision.collider);

        private void OnDisable() => chassisSupports.Clear();

        private void HandleCollision(Collision collision)
        {
            Collider other = collision.collider;
            if (!IsConfigured || vehicleRigidBody == null || other == null) return;
            bool dynamicBody = other.attachedRigidbody != null;
            bool trackBarrier = other.gameObject.layer == trackBarrierLayer;
            Vector3 supportNormal = supportedBeforePhysics ? roadNormal : Vector3.up;
            Vector3 incoming = Vector3.ProjectOnPlane(prePhysicsVelocity, supportNormal);
            ContactPoint contact = default;
            float strongestApproach = float.NegativeInfinity;
            bool hasChassisSupport = false;
            bool hasSideContact = false;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint candidate = collision.GetContact(i);
                Vector3 normal = candidate.normal;
                if (normal.y > .4f && candidate.thisCollider is not WheelCollider) hasChassisSupport = true;
                float alignment = Mathf.Abs(Vector3.Dot(normal, supportNormal));
                hasSideContact |= alignment < .6f;
                if (!inputEnabled || dynamicBody || (trackBarrier ? Mathf.Abs(normal.y) : alignment) > .4f) continue;
                Vector3 wallNormal = Vector3.ProjectOnPlane(normal, supportNormal).normalized;
                float approach = -Vector3.Dot(incoming, wallNormal);
                if (approach <= strongestApproach) continue;
                contact = candidate;
                strongestApproach = approach;
            }
            if (dynamicBody)
            {
                if (!inputEnabled) return;
                if (supportedBeforePhysics && hasSideContact) LimitContactKick();
                Vector3 velocityChange = Vector3.ProjectOnPlane(prePhysicsVelocity - vehicleRigidBody.linearVelocity,
                    supportNormal);
                if (velocityChange.sqrMagnitude >= 25f && handlingModelRuntime is DeliberateDriftHandlingModelRuntime drift)
                    drift.CancelDrift();
                return;
            }
            // Sleeping rigidbodies keep their support until a contact exits.
            if (hasChassisSupport) chassisSupports.Add(other);
            else chassisSupports.Remove(other);

            if (!inputEnabled) return;

            if ((supportedBeforePhysics && hasSideContact) ||
                (IsDrifting && landingSeconds > 0f && hasChassisSupport))
                LimitContactKick();
            bool tippedAgainstBarrier = trackBarrier && Vector3.Dot(transform.up, supportNormal) < .78f;
            if (tippedAgainstBarrier)
            {
                if (contact.normal.sqrMagnitude > .5f) ReleaseFromBarrier(contact.normal);
                return;
            }

            WallImpactKind impact = ArcadeGlancingCollision.Resolve(prePhysicsVelocity, vehicleRigidBody.linearVelocity,
                contact.normal, supportNormal, out Vector3 restored);
            if (restored != vehicleRigidBody.linearVelocity) vehicleRigidBody.linearVelocity = restored;
            if (impact == WallImpactKind.None) return;

            Vector3 alongWall = Vector3.ProjectOnPlane(incoming, Vector3.ProjectOnPlane(contact.normal, supportNormal));
            if (impact != WallImpactKind.Stop && supportedBeforePhysics && alongWall.sqrMagnitude > 1f)
            {
                // A reverse scrape follows the wall with the rear leading.
                Vector3 facing = transform.forward;
                Vector3 wallHeading = Vector3.Dot(facing, incoming) >= 0f ? alongWall : -alongWall;
                vehicleRigidBody.angularVelocity = ArcadeGlancingCollision.AlignWallYaw(
                    prePhysicsAngularVelocity, vehicleRigidBody.angularVelocity, facing, wallHeading,
                    supportNormal, Time.fixedDeltaTime);
            }
            if (impact != WallImpactKind.Grind)
            {
                if (handlingModelRuntime is DeliberateDriftHandlingModelRuntime drift) drift.CancelDrift();
                return;
            }

            if (alongWall.sqrMagnitude < 4f || Time.fixedTime < nextWallSparkTime || WallGrindObserved == null) return;
            nextWallSparkTime = Time.fixedTime + .14f;
            WallGrindObserved(contact.point + contact.normal * .06f, alongWall.normalized);
        }

        private void ReleaseFromBarrier(Vector3 contactNormal)
        {
            // A tipped chassis can otherwise keep sliding between the bank and rail.
            Vector3 away = Vector3.ProjectOnPlane(contactNormal, Vector3.up).normalized;
            Vector3 along = Vector3.Cross(Vector3.up, away);
            Vector3 velocity = vehicleRigidBody.linearVelocity;
            float alongSpeed = Vector3.Dot(velocity, along);
            float slowed = Mathf.MoveTowards(alongSpeed, 0f, 36f * Time.fixedDeltaTime);
            float separation = Mathf.Max(0f, 1.25f - Vector3.Dot(velocity, away));
            vehicleRigidBody.linearVelocity = velocity + along * (slowed - alongSpeed) + away * separation;
        }

        private void LimitContactKick()
        {
            // Keep travel and yaw while limiting kickback from a bump or drift touchdown.
            Vector3 velocity = ArcadeGlancingCollision.LimitImpactLift(
                prePhysicsVelocity, vehicleRigidBody.linearVelocity, roadNormal);
            Vector3 angular = ArcadeGlancingCollision.LimitImpactTilt(
                prePhysicsAngularVelocity, vehicleRigidBody.angularVelocity, roadNormal);
            if (velocity != vehicleRigidBody.linearVelocity) vehicleRigidBody.linearVelocity = velocity;
            if (angular != vehicleRigidBody.angularVelocity) vehicleRigidBody.angularVelocity = angular;
        }

        internal void FixedStepBalancedArcadeYawHandling(float steerAngle, float motorInput, float brakeFraction)
        {
            ApplyWheelDrive(steerAngle, motorInput, brakeFraction);
            IsDrifting = false;
            ApplyBaselineCombatGrip();
            ApplyBalancedArcadeYawAssist();
            if (supportedBeforePhysics) ApplyCorneringAssist();
            ApplyDownforce();
        }

        internal void FixedStepDeliberateDriftHandling(float steerAngle, float motorInput,
            float brakeFraction, DeliberateDriftDecision drift)
        {
            ApplyWheelDrive(steerAngle, motorInput, brakeFraction);
            IsDrifting = drift.IsDrifting;
            ApplyDeliberateDriftGrip(drift.RearGripMultiplier);
            if (drift.ShouldApplyAssistance)
            {
                vehicleRigidBody.AddTorque(roadNormal *
                    (drift.YawAccelerationDegreesPerSecondSquared * Mathf.Deg2Rad * LandingGrip),
                    ForceMode.Acceleration);
                // Bend the slide toward its target without using alignment as another brake.
                Vector3 travel = Vector3.ProjectOnPlane(vehicleRigidBody.linearVelocity, roadNormal);
                Vector3 correction = Vector3.ProjectOnPlane(transform.right, roadNormal).normalized *
                    (drift.LateralAccelerationMetersPerSecondSquared * LandingGrip);
                vehicleRigidBody.AddForce(Vector3.ProjectOnPlane(correction, travel), ForceMode.Acceleration);
            }
            else if (supportedBeforePhysics) ApplyCorneringAssist();
            ApplyDownforce();
        }

        private void ApplyBalancedArcadeYawAssist()
        {
            int groundedWheels = (wheelFL.isGrounded ? 1 : 0) + (wheelFR.isGrounded ? 1 : 0) +
                                 (wheelRL.isGrounded ? 1 : 0) + (wheelRR.isGrounded ? 1 : 0);
            float signedLongitudinalSpeed = Vector3.Dot(vehicleRigidBody.linearVelocity, transform.forward);
            float currentYawRate = CurrentYawRateDegreesPerSecond;
            BalancedArcadeYawDecision assist = BalancedArcadeYawModel.EvaluateYawAssist(SteerInput,
                signedLongitudinalSpeed, SteeringReferenceSpeedMetersPerSecond, currentYawRate,
                groundedWheels, IsDrifting, combatSteering);
            if (!assist.ShouldApply) return;

            vehicleRigidBody.AddTorque(roadNormal *
                (assist.YawAccelerationDegreesPerSecondSquared * Mathf.Deg2Rad * LandingGrip),
                ForceMode.Acceleration);
        }

        private void ApplyCorneringAssist()
        {
            Vector3 travel = Vector3.ProjectOnPlane(vehicleRigidBody.linearVelocity, roadNormal);
            float travelSpeed = travel.magnitude;
            float stability = Mathf.InverseLerp(20f, 30f, travelSpeed);
            if (stability > 0f)
            {
                Vector3 side = Vector3.ProjectOnPlane(transform.right, roadNormal).normalized;
                float sideways = Vector3.Dot(travel, side);
                float excessSlip = Mathf.Max(0f, Mathf.Abs(sideways) - travelSpeed * .10f);
                float correction = Mathf.Min(excessSlip * 4f, 12f) * stability *
                    AverageRoadGripMultiplier * combatGrip * LandingGrip;
                // Settle a fast steering reversal without braking the car or damping a deliberate drift.
                vehicleRigidBody.AddForce(Vector3.ProjectOnPlane(-side * (Mathf.Sign(sideways) * correction), travel),
                    ForceMode.Acceleration);
            }

            float speed = SignedLongitudinalSpeed / Mathf.Max(.01f, SteeringReferenceSpeedMetersPerSecond);
            float midSpeed = Mathf.InverseLerp(.24f, .44f, speed) *
                (1f - Mathf.InverseLerp(.64f, .9f, speed));
            if (midSpeed <= 0f || Mathf.Abs(SteerInput) <= BalancedArcadeYawModel.SteeringDeadZone) return;

            // Turn the travel direction instead of adding wheel angle and scrubbing the front tires.
            Vector3 cornerDirection = Vector3.Cross(roadNormal, travel).normalized;
            float acceleration = Mathf.Clamp(SteerInput, -1f, 1f) * 4f * midSpeed * combatSteering *
                combatGrip * AverageRoadGripMultiplier * LandingGrip;
            vehicleRigidBody.AddForce(cornerDirection * acceleration, ForceMode.Acceleration);
        }

        internal void ResetDirectionAwareWheelState()
        {
            if (!IsConfigured) return;
            wheelFL.steerAngle = wheelFR.steerAngle = 0f;
            wheelRL.motorTorque = wheelRR.motorTorque = 0f;
        }

        internal void ApplyDeliberateDriftGrip(float rearGripMultiplier)
        {
            if (!IsConfigured) return;
            float grip = combatGrip;
            if (IsDrifting)
            {
                // Reduce tire scrub while coasting and blend back to normal drift grip as power returns.
                float power = Mathf.InverseLerp(DirectionAwareWheelColliderModel.ThrottleDeadZone, .5f, ThrottleInput);
                grip *= Mathf.Lerp(CoastingDriftSidewaysGrip, 1f, power);
                // Set the tire grip before the first wheel touches to avoid catching the slide abruptly.
                float touchdown = Mathf.Max(Mathf.InverseLerp(.04f, .14f, airborneSeconds),
                    landingSeconds / LandingRecoverySeconds);
                grip *= Mathf.Lerp(1f, .70f, touchdown);
            }
            SetWheelSidewaysStiffness(wheelFL, frontLeftGrip * grip);
            SetWheelSidewaysStiffness(wheelFR, frontRightGrip * grip);
            float rearGrip = normalRearGrip * Mathf.Clamp01(rearGripMultiplier) * grip;
            SetWheelSidewaysStiffness(wheelRL, rearGrip);
            SetWheelSidewaysStiffness(wheelRR, rearGrip);
        }

        internal void ResetDeliberateDriftState()
        {
            IsDrifting = false;
            ResetDirectionAwareWheelState();
            ApplyDeliberateDriftGrip(1f);
        }

        public bool TrySelectHandlingModel(HandlingModelId model)
        {
            if (!HandlingModelCatalog.IsDefined(model)) return false;
            if (handlingModelRuntime != null && selectedHandlingModel == model) return true;
            handlingModelRuntime?.Reset(this);
            selectedHandlingModel = model;
            handlingModelRuntime = VehicleHandlingModelFactory.Create(model);
            directionChangeTimer.Reset();
            CurrentHandlingSample = default;
            handlingModelRuntime.Reset(this);
            return true;
        }

        private IVehicleHandlingModelRuntime GetHandlingModelRuntime()
        {
            if (handlingModelRuntime == null) handlingModelRuntime = VehicleHandlingModelFactory.Create(selectedHandlingModel);
            return handlingModelRuntime;
        }

        private void RecordHandlingSample()
        {
            Vector3 localVelocity = transform.InverseTransformDirection(vehicleRigidBody.linearVelocity);
            float yawRate = CurrentYawRateDegreesPerSecond;
            CurrentHandlingSample = HandlingMetrics.CreateMotionSample(localVelocity.z, localVelocity.x, yawRate, IsDrifting);
            directionChangeTimer.Step(Time.fixedDeltaTime, ThrottleInput, localVelocity.z, out _);
        }

        // Input Enable/Disable

        public void SetInputEnabled(bool enabled)
        {
            inputEnabled = enabled;
            if (!enabled)
            {
                ThrottleInput = 0f;
                SteerInput = 0f;
                BrakeInput = 0f;
                IsDrifting = false;
                directionChangeTimer.Cancel();
                GetHandlingModelRuntime().Reset(this);
                if (IsConfigured)
                {
                    wheelRL.motorTorque = wheelRR.motorTorque = 0f;
                    ApplyBrake(maxBrakeTorque);
                }
            }
        }

        public void ConfigureWheels(WheelCollider frontLeft, WheelCollider frontRight, WheelCollider rearLeft, WheelCollider rearRight)
        {
            wheelFL = frontLeft;
            wheelFR = frontRight;
            wheelRL = rearLeft;
            wheelRR = rearRight;
            BindWheelVisuals();
            CacheFrontGrip();
        }

        internal void BindWheelVisuals()
        {
            if (meshFL == null) meshFL = wheelFL.transform.Find("WheelVisual");
            if (meshFR == null) meshFR = wheelFR.transform.Find("WheelVisual");
            if (meshRL == null) meshRL = wheelRL.transform.Find("WheelVisual");
            if (meshRR == null) meshRR = wheelRR.transform.Find("WheelVisual");
        }

        private void CacheFrontGrip()
        {
            frontLeftGrip = wheelFL.sidewaysFriction.stiffness;
            frontRightGrip = wheelFR.sidewaysFriction.stiffness;
            forwardLeftBaseline = wheelFL.forwardFriction.stiffness;
            forwardRightBaseline = wheelFR.forwardFriction.stiffness;
            rearLeftForwardBaseline = wheelRL.forwardFriction.stiffness;
            rearRightForwardBaseline = wheelRR.forwardFriction.stiffness;
        }

        private Vector3 SampleRoadGrip()
        {
            Vector3 normal = Vector3.zero;
            surfaceFrontLeft = WheelRoadGrip(wheelFL, ref normal);
            surfaceFrontRight = WheelRoadGrip(wheelFR, ref normal);
            surfaceRearLeft = WheelRoadGrip(wheelRL, ref normal);
            surfaceRearRight = WheelRoadGrip(wheelRR, ref normal);
            if (normal.sqrMagnitude > .01f)
            {
                // Ignore individual wheel jitter and blend changes at ramp and bank transitions.
                normal.Normalize();
                float blend = airborneSeconds >= BriefAirborneSeconds ? 1f :
                    1f - Mathf.Exp(-12f * Time.fixedDeltaTime);
                roadNormal = Vector3.Slerp(roadNormal, normal, blend).normalized;
                return normal;
            }
            return Vector3.zero;
        }

        private static float WheelRoadGrip(WheelCollider wheel, ref Vector3 normal)
        {
            if (!wheel.GetGroundHit(out WheelHit hit) || hit.collider == null) return 1f;
            if (hit.normal.y > .4f) normal += hit.normal;
            return hit.collider.TryGetComponent(out RoadGripSurface marker) ? marker.Multiplier : 1f;
        }

        private static void ApplyForwardRoadGrip(WheelCollider wheel, float baseline, float multiplier)
        {
            WheelFrictionCurve curve = wheel.forwardFriction;
            float stiffness = baseline * multiplier;
            if (Mathf.Approximately(curve.stiffness, stiffness)) return;
            curve.stiffness = stiffness;
            wheel.forwardFriction = curve;
        }

        #region Motor

        internal DirectionAwareDriveDecision EvaluateDirectionAwareDrive(float signedLongitudinalSpeed)
        {
            float speed = SpeedMetersPerSecond;
            bool hasUphillTraction = false;
            if (speed < DirectionAwareWheelColliderModel.UphillRestartSpeed &&
                Mathf.Abs(signedLongitudinalSpeed) > DirectionAwareWheelColliderModel.DirectionSwitchSpeed &&
                ThrottleInput * signedLongitudinalSpeed < 0f && BrakeInput <= 0f && combatMotor > 0f)
            {
                Vector3 requestedDirection = transform.forward * Mathf.Sign(ThrottleInput);
                hasUphillTraction = CanDriveUphill(wheelRL, requestedDirection) ||
                                    CanDriveUphill(wheelRR, requestedDirection);
            }
            return DirectionAwareWheelColliderModel.EvaluateDrive(ThrottleInput, BrakeInput,
                signedLongitudinalSpeed, speed, maxSpeed, hasUphillTraction);
        }

        private static bool CanDriveUphill(WheelCollider wheel, Vector3 requestedDirection)
        {
            if (!wheel.GetGroundHit(out WheelHit hit) || hit.collider == null ||
                hit.collider.attachedRigidbody != null || hit.normal.y < .8f) return false;

            return Vector3.ProjectOnPlane(requestedDirection, hit.normal).y >= .12f;
        }

        private void ApplyWheelDrive(float steerAngle, float motorInput, float brakeFraction)
        {
            wheelFL.steerAngle = wheelFR.steerAngle = steerAngle;
            AppliedBrakeFraction = Mathf.Clamp01(brakeFraction);
            wheelRL.motorTorque = wheelRR.motorTorque = motorInput * (1f - AppliedBrakeFraction) *
                maxMotorTorque * combatMotor;
            float torque = AppliedBrakeFraction * maxBrakeTorque;
            ApplyBrake(torque);
            float cornerBrake = 0f;
            if (torque > 0f && Mathf.Abs(steerAngle) > 2f)
            {
                cornerBrake = Mathf.InverseLerp(1.5f, 5f, SpeedMetersPerSecond);
                LimitCornerBrake(wheelFL, surfaceFrontLeft, cornerBrake, .22f);
                LimitCornerBrake(wheelFR, surfaceFrontRight, cornerBrake, .22f);
                LimitCornerBrake(wheelRL, surfaceRearLeft, cornerBrake, .42f);
                LimitCornerBrake(wheelRR, surfaceRearRight, cornerBrake, .42f);
            }
            if (AppliedBrakeFraction > 0f && GroundedWheelCount >= 2)
            {
                Vector3 travel = Vector3.ProjectOnPlane(vehicleRigidBody.linearVelocity, roadNormal);
                float speed = travel.magnitude;
                // Add stopping force while letting the wheels keep their cornering grip.
                float assist = Mathf.Lerp(5.5f, 8f, cornerBrake) *
                    AppliedBrakeFraction * AverageRoadGripMultiplier * combatGrip *
                    Mathf.InverseLerp(1.5f, 9f, speed);
                vehicleRigidBody.AddForce(-travel.normalized * Mathf.Min(assist, speed / Time.fixedDeltaTime),
                    ForceMode.Acceleration);
            }

            if (motorInput <= 0f || torque > 0f) return;
            float launch = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 9f, SpeedMetersPerSecond));
            if (launch <= 0f) return;

            float demand = motorInput * combatMotor;
            // Scale the low-speed pedal with tire load, then blend into the authored torque as speed rises.
            Vector3 rearContact = ApplyLaunchTorque(wheelRL, surfaceRearLeft, demand, launch) +
                                  ApplyLaunchTorque(wheelRR, surfaceRearRight, demand, launch);
            if (rearContact.sqrMagnitude < .01f) return;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, rearContact).normalized;
            vehicleRigidBody.AddForce(heading * (demand * 4.7f * launch * combatGrip *
                Mathf.Clamp01(rearContact.magnitude * .5f)), ForceMode.Acceleration);
        }

        private Vector3 ApplyLaunchTorque(WheelCollider wheel, float roadGrip, float demand, float launch)
        {
            if (!wheel.GetGroundHit(out WheelHit hit) || hit.normal.y <= .55f) return Vector3.zero;
            float tractionTorque = hit.force * wheel.radius * wheel.forwardFriction.stiffness * 1.5f;
            wheel.motorTorque = Mathf.Lerp(maxMotorTorque, Mathf.Min(maxMotorTorque, tractionTorque), launch) * demand;
            return hit.normal * roadGrip;
        }

        private void LimitCornerBrake(WheelCollider wheel, float roadGrip, float blend, float tractionShare)
        {
            if (!wheel.GetGroundHit(out WheelHit hit)) return;
            // Reserve more of the steered tires' traction for turning.
            float tractionTorque = tractionShare * hit.force * wheel.radius * roadGrip * combatGrip;
            float roadSpeed = Mathf.Abs(Vector3.Dot(vehicleRigidBody.GetPointVelocity(hit.point), hit.forwardDir));
            if (roadSpeed > 2f)
            {
                float tireSpeed = Mathf.Abs(wheel.rpm) * wheel.radius * (Mathf.PI / 30f);
                // Give a slowing tire a chance to roll again before it starts to skid.
                tractionTorque *= Mathf.InverseLerp(.65f, .90f, tireSpeed / roadSpeed);
            }
            float requested = wheel.brakeTorque;
            wheel.brakeTorque = Mathf.Lerp(requested, Mathf.Min(requested, tractionTorque), blend);
        }

        private void ApplyBrake(float brakeTorque)
        {
            wheelFL.brakeTorque = brakeTorque;
            wheelFR.brakeTorque = brakeTorque;
            wheelRL.brakeTorque = brakeTorque;
            wheelRR.brakeTorque = brakeTorque;
        }

        public bool TryGetRearTireContact(out WheelHit hit)
        {
            hit = default;
            return IsConfigured && (wheelRL.GetGroundHit(out hit) || wheelRR.GetGroundHit(out hit));
        }

        internal bool TryGetPresentationGround(out Vector3 point, out Vector3 normal)
        {
            if (IsConfigured && (wheelRL.GetGroundHit(out WheelHit hit) || wheelRR.GetGroundHit(out hit) ||
                wheelFL.GetGroundHit(out hit) || wheelFR.GetGroundHit(out hit)))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }
            point = default;
            normal = Vector3.up;
            return false;
        }

        internal bool TryGetRearAudioContact(out WheelHit hit, out float compression)
        {
            hit = default;
            compression = 0f;
            if (!IsConfigured) return false;
            bool left = wheelRL.GetGroundHit(out WheelHit leftHit);
            bool right = wheelRR.GetGroundHit(out WheelHit rightHit);
            if (!left && !right) return false;
            if (!right || left && TotalSlip(leftHit) >= TotalSlip(rightHit)) hit = leftHit;
            else hit = rightHit;
            if (left) compression = SuspensionCompression(wheelRL);
            if (right) compression = left ? (compression + SuspensionCompression(wheelRR)) * .5f : SuspensionCompression(wheelRR);
            return true;
        }

        private static float TotalSlip(WheelHit hit) => Mathf.Abs(hit.sidewaysSlip) + Mathf.Abs(hit.forwardSlip);

        private static float SuspensionCompression(WheelCollider wheel)
        {
            wheel.GetWorldPose(out Vector3 center, out _);
            float extension = wheel.center.y - wheel.transform.InverseTransformPoint(center).y;
            return 1f - Mathf.Clamp01(extension / Mathf.Max(.01f, wheel.suspensionDistance));
        }
        #endregion

        #region Drifting
        private void SetWheelSidewaysStiffness(WheelCollider wheel, float stiffness)
        {
            WheelFrictionCurve curve = wheel.sidewaysFriction;
            float roadGrip = wheel == wheelFL ? surfaceFrontLeft : wheel == wheelFR ? surfaceFrontRight :
                wheel == wheelRL ? surfaceRearLeft : surfaceRearRight;
            float adjustedStiffness = stiffness * roadGrip * LandingGrip;
            if (Mathf.Approximately(curve.stiffness, adjustedStiffness)) return;
            curve.stiffness = adjustedStiffness;
            wheel.sidewaysFriction = curve;
        }
        #endregion

        #region Downforce
        private void ApplyDownforce()
        {
            float support = Mathf.InverseLerp(1f, 4f, GroundedWheelCount);
            vehicleRigidBody.AddForce(-roadNormal *
                (downforce * SpeedMetersPerSecond * support));
        }

        private void UpdateLanding(int groundedWheels, Vector3 previousVelocity, Vector3 contactNormal)
        {
            landingSeconds = Mathf.Max(0f, landingSeconds - Time.fixedDeltaTime);
            if (groundedWheels == 0)
            {
                airborneSeconds += Time.fixedDeltaTime;
                return;
            }

            if (airborneSeconds >= BriefAirborneSeconds && contactNormal.sqrMagnitude > .5f &&
                Vector3.Dot(previousVelocity, contactNormal) < -.5f &&
                Vector3.Dot(transform.up, contactNormal) > .65f)
            {
                landingSeconds = LandingRecoverySeconds;
                landingNormal = contactNormal;
            }
            else if (landingSeconds > 0f && Vector3.Dot(contactNormal, landingNormal) < .95f)
            {
                // A new ramp or bank is not the same landing surface.
                landingSeconds = 0f;
            }
            airborneSeconds = 0f;
        }

        internal void LaunchVertically(float speed)
        {
            // Landing damping would otherwise absorb a launch just after the car touches down.
            landingSeconds = airborneSeconds = 0f;
            vehicleRigidBody.linearVelocity = Vector3.up * speed;
        }

        private void StabilizeTouchdown()
        {
            Vector3 tilt = Vector3.Cross(transform.up, roadNormal) * 16f -
                Vector3.ProjectOnPlane(vehicleRigidBody.angularVelocity, roadNormal) * 5f;
            vehicleRigidBody.AddTorque(Vector3.ClampMagnitude(tilt, 10f) *
                (landingSeconds / LandingRecoverySeconds), ForceMode.Acceleration);
        }

        private void ApplyAirControl()
        {
            // Briefly losing contact on a crest is not an intentional jump.
            float authority = Mathf.InverseLerp(.04f, .14f, airborneSeconds);
            if (authority <= 0f) return;
            Vector3 worldUp = Vector3.up;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, worldUp);
            if (heading.sqrMagnitude < .01f)
                heading = Vector3.Cross(transform.right, worldUp);
            heading.Normalize();

            // Throttle lifts the nose, while the brake or reverse input tips it down.
            float pitchInput = Mathf.Clamp01(ThrottleInput) -
                Mathf.Clamp01(Mathf.Max(IsDrifting ? 0f : BrakeInput, -ThrottleInput));
            float descending = Mathf.InverseLerp(.5f, -2.5f, vehicleRigidBody.linearVelocity.y);
            // Level out around the apex so holding throttle does not drive the rear bumper into the landing.
            float pitch = Mathf.Lerp(4f + 13f * pitchInput, 3f * pitchInput, descending) * Mathf.Deg2Rad;
            Vector3 landingUp = worldUp * Mathf.Cos(pitch) - heading * Mathf.Sin(pitch);
            Vector3 spin = vehicleRigidBody.angularVelocity;
            Vector3 tilt = Vector3.Cross(transform.up, landingUp) * 19f -
                Vector3.ProjectOnPlane(spin, worldUp) * 5f;
            float yawRate = Mathf.Clamp(SteerInput, -1f, 1f) * 1.05f * combatSteering;
            Vector3 travel = Vector3.ProjectOnPlane(vehicleRigidBody.linearVelocity, worldUp);
            if (IsDrifting && travel.sqrMagnitude > 9f)
            {
                // Keep air steering responsive without rotating the car broadside to its travel.
                float slipAngle = Vector3.SignedAngle(travel, heading, worldUp);
                float excessSlip = Mathf.InverseLerp(28f, 46f, Mathf.Abs(slipAngle));
                yawRate = Mathf.Lerp(yawRate, -Mathf.Sign(slipAngle) * 1.05f * combatSteering, excessSlip);
            }
            float yaw = Mathf.Clamp((yawRate - Vector3.Dot(spin, worldUp)) * 4.5f, -4f, 4f);
            vehicleRigidBody.AddTorque((Vector3.ClampMagnitude(tilt, 12f) + worldUp * yaw) * authority,
                ForceMode.Acceleration);
        }

        private bool TryRockChassis(int groundedWheels)
        {
            float steering = Mathf.Clamp(SteerInput, -1f, 1f) * combatSteering;
            if (chassisSupports.Count == 0 || groundedWheels > 2 || Mathf.Abs(steering) <= .2f || vehicleRigidBody.isKinematic ||
                prePhysicsVelocity.sqrMagnitude > ChassisRockMaxSpeed * ChassisRockMaxSpeed || transform.up.y < .4f)
                return false;

            chassisSupports.RemoveWhere(support => support == null || !support.enabled ||
                !support.gameObject.activeInHierarchy || support.attachedRigidbody != null);
            if (chassisSupports.Count == 0) return false;

            Vector3 rollAxis = transform.forward;
            float targetRollRate = -steering * ChassisRockRollRate;
            float rollRate = Vector3.Dot(vehicleRigidBody.angularVelocity, rollAxis);
            float rollAcceleration = Mathf.Clamp((targetRollRate - rollRate) * 16f,
                -ChassisRockMaxRollAcceleration, ChassisRockMaxRollAcceleration);
            vehicleRigidBody.AddTorque(rollAxis * rollAcceleration, ForceMode.Acceleration);
            Vector3 side = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            vehicleRigidBody.AddForce(side * (steering * ChassisRockSideAcceleration), ForceMode.Acceleration);
            return true;
        }

        #endregion

        #region Wheel Meshes
        internal void SetWheelVisualGeometry(float scale, Vector3 tireExtents)
        {
            wheelVisualScale = scale;
            tireProfile = new Vector2(tireExtents.x, Mathf.Max(tireExtents.y, tireExtents.z)) * scale;
        }

        // Sample after the solver and Rigidbody interpolation, when the rendered chassis has its final pose.
        private void LateUpdate()
        {
            SyncMesh(wheelFL, meshFL);
            SyncMesh(wheelFR, meshFR);
            SyncMesh(wheelRL, meshRL);
            SyncMesh(wheelRR, meshRR);
        }

        private void SyncMesh(WheelCollider collider, Transform mesh)
        {
            if (collider == null || mesh == null) return;
            collider.GetWorldPose(out Vector3 pos, out Quaternion rot);
            Vector3 up = collider.transform.up;
            pos += up * (collider.radius * (wheelVisualScale - 1f));
            if (tireProfile.y > 0f && collider.GetGroundHit(out WheelHit hit))
            {
                // A banked tire touches the road with its shoulder. GetWorldPose describes the center line.
                float alignment = Vector3.Dot(up, hit.normal);
                if (alignment > .35f)
                {
                    float axleDot = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(rot * Vector3.right, hit.normal)));
                    float treadDepth = tireProfile.x * axleDot + tireProfile.y * Mathf.Sqrt(1f - axleDot * axleDot);
                    float penetration = treadDepth - Vector3.Dot(pos - hit.point, hit.normal);
                    if (penetration > 0f) pos += up * Mathf.Min(penetration / alignment, collider.suspensionDistance);
                }
            }
            mesh.SetPositionAndRotation(pos, rot);
        }

        #endregion

        #region Vehicle Reset
        public void ResetVehicle()
        {
            if (TryGetComponent(out VehicleRecovery recovery)) recovery.TryRecover();
        }

        public void Teleport(Pose pose)
        {
            if (IsTraversingLoop) EndLoopTraversal(Vector3.zero);
            ClearCombatModifiers();
            chassisSupports.Clear();
            prePhysicsVelocity = Vector3.zero;
            prePhysicsAngularVelocity = Vector3.zero;
            roadNormal = Vector3.up;
            supportedBeforePhysics = false;
            nextWallSparkTime = 0f;
            airborneSeconds = landingSeconds = 0f;
            vehicleRigidBody.linearVelocity = Vector3.zero;
            vehicleRigidBody.angularVelocity = Vector3.zero;
            vehicleRigidBody.position = pose.position;
            vehicleRigidBody.rotation = pose.rotation;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            ThrottleInput = SteerInput = BrakeInput = 0f;
            AppliedBrakeFraction = 0f;
            IsDrifting = false;
            EngineRpm = ArcadeEngineTachometer.IdleRpm;
            directionChangeTimer.Cancel();
            CurrentHandlingSample = default;
            GetHandlingModelRuntime().Reset(this);
            if (IsConfigured)
            {
                wheelRL.motorTorque = wheelRR.motorTorque = 0f;
                wheelFL.steerAngle = wheelFR.steerAngle = 0f;
                ApplyBrake(0f);
            }
            if (TryGetComponent(out VehicleFamilyVisual visual)) visual.ResetMechanicalMotion();
        }

        internal void BeginLoopTraversal()
        {
            IsTraversingLoop = true;
            previousLoopCollisionMode = vehicleRigidBody.collisionDetectionMode;
            vehicleRigidBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            vehicleRigidBody.isKinematic = true;
        }

        internal void EndLoopTraversal(Vector3 velocity)
        {
            IsTraversingLoop = false;
            vehicleRigidBody.isKinematic = false;
            vehicleRigidBody.collisionDetectionMode = previousLoopCollisionMode;
            vehicleRigidBody.linearVelocity = velocity;
            vehicleRigidBody.angularVelocity = Vector3.zero;
            roadNormal = Vector3.up;
            airborneSeconds = landingSeconds = 0f;
        }
        #endregion
    }
}
