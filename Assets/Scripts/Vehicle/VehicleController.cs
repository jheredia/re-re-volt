using System;
using System.Collections.Generic;
using UnityEngine;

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

        #endregion

        #region Engine
        [Header("Engine")]
        [SerializeField] private float maxMotorTorque = 800f; // Maximum torque the engine can apply to the wheels
        [SerializeField] private float maxBrakeTorque = 2000f; // Maximum torque the brakes can apply to the wheels
        [SerializeField] private float maxSpeed = 25f; // Maximum speed in m/s (90 km/h)

        #endregion
       
        #region Steering
        [Header("Steering")]
        [SerializeField] private float maxSteerAngle = 40f; // Maximum steering angle in degrees
        #endregion

        #region Grip
        [Header("Grip")]
        [SerializeField] private float normalRearGrip = 1.5f; // Sideways stiffness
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
        private float nextWallSparkTime;
        private const float LandingRecoverySeconds = .18f;
        private const float ChassisRockMaxSpeed = 1.25f;
        private const float ChassisRockRollRate = 3.25f;
        private const float ChassisRockMaxRollAcceleration = 36f;
        private const float ChassisRockSideAcceleration = 4.5f;
        private readonly HashSet<Collider> chassisSupports = new();
        private float airborneSeconds;
        private float landingSeconds;
        private float LandingGrip => Mathf.Lerp(.5f, 1f, 1f - landingSeconds / LandingRecoverySeconds);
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
        public float AverageRoadGripMultiplier =>
            (surfaceFrontLeft + surfaceFrontRight + surfaceRearLeft + surfaceRearRight) * .25f;
        internal float CombatSteeringMultiplier => combatSteering;
        internal float MaximumSpeedMetersPerSecond => maxSpeed;
        internal float MaximumSteerAngle => maxSteerAngle * 1.15f;
        internal float SpeedMetersPerSecond => vehicleRigidBody != null ? vehicleRigidBody.linearVelocity.magnitude : 0f;
        internal float SignedLongitudinalSpeed => vehicleRigidBody != null
            ? Vector3.Dot(vehicleRigidBody.linearVelocity, transform.forward)
            : 0f;
        internal float LateralSpeed => vehicleRigidBody != null
            ? Vector3.Dot(vehicleRigidBody.linearVelocity, transform.right)
            : 0f;
        internal float CurrentYawRateDegreesPerSecond => vehicleRigidBody != null
            ? Vector3.Dot(vehicleRigidBody.angularVelocity, transform.up) * Mathf.Rad2Deg
            : 0f;
        internal int GroundedWheelCount => IsConfigured
            ? (wheelFL.isGrounded ? 1 : 0) + (wheelFR.isGrounded ? 1 : 0) +
              (wheelRL.isGrounded ? 1 : 0) + (wheelRR.isGrounded ? 1 : 0)
            : 0;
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
        public float CurrentSpeed => vehicleRigidBody != null ? vehicleRigidBody.linearVelocity.magnitude * 3.6f: 0f; // km/h
        /// <summary>Measured spin of the two driven WheelColliders; this is wheel RPM, not motor shaft RPM.</summary>
        public float RearWheelRpm => wheelRL != null && wheelRR != null
            ? (Mathf.Abs(wheelRL.rpm) + Mathf.Abs(wheelRR.rpm)) * .5f : 0f;
        /// <summary>Presentation-only virtual engine revs; no gearbox or motor torque depends on this value.</summary>
        public float EngineRpm { get; private set; } = ArcadeEngineTachometer.IdleRpm;
        public bool IsDrifting { get; private set; }
        public bool IsConfigured => wheelFL != null && wheelFR != null && wheelRL != null && wheelRR != null;
        public event Action<Vector3, Vector3> WallGrindObserved;
        #endregion


        private void Awake()
        {
            TryGetComponent<Rigidbody>(out vehicleRigidBody);
            if (vehicleRigidBody == null)            {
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
            if (!IsConfigured) return;
            prePhysicsVelocity = vehicleRigidBody.linearVelocity;
            prePhysicsAngularVelocity = vehicleRigidBody.angularVelocity;
            if (!inputEnabled)
            {
                airborneSeconds = landingSeconds = 0f;
                wheelRL.motorTorque = wheelRR.motorTorque = 0f;
                ApplyBrake(maxBrakeTorque); // Apply brakes to stop the car if input is disabled
                EngineRpm = ArcadeEngineTachometer.Step(EngineRpm, 0f, 0f, false, Time.fixedDeltaTime);
                UpdateWheelMeshes();
                return;
            }

            SampleRoadGrip();
            int groundedWheels = GroundedWheelCount;
            UpdateLanding(groundedWheels);
            GetHandlingModelRuntime().FixedStep(this);
            if (!TryRockChassis(groundedWheels))
            {
                if (groundedWheels == 0) ApplyAirControl();
                else if (landingSeconds > 0f) StabilizeTouchdown();
            }
            if (groundedWheels >= 2) ApplyCorneringAssist();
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
            if (other.attachedRigidbody != null)
            {
                if (!inputEnabled) return;
                Vector3 velocityChange = Vector3.ProjectOnPlane(prePhysicsVelocity - vehicleRigidBody.linearVelocity,
                    Vector3.up);
                if (velocityChange.sqrMagnitude >= 25f && handlingModelRuntime is DeliberateDriftHandlingModelRuntime drift)
                    drift.CancelDrift();
                return;
            }
            Vector3 incoming = Vector3.ProjectOnPlane(prePhysicsVelocity, Vector3.up);
            ContactPoint contact = default;
            float strongestApproach = float.NegativeInfinity;
            bool hasChassisSupport = false;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint candidate = collision.GetContact(i);
                Vector3 normal = candidate.normal;
                if (normal.y > .4f && candidate.thisCollider is not WheelCollider) hasChassisSupport = true;
                if (!inputEnabled || Mathf.Abs(normal.y) > .4f) continue;
                Vector3 horizontal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
                float approach = -Vector3.Dot(incoming, horizontal);
                if (approach <= strongestApproach) continue;
                contact = candidate;
                strongestApproach = approach;
            }
            // Sleeping rigidbodies keep their support until a contact exits.
            if (hasChassisSupport) chassisSupports.Add(other);
            else chassisSupports.Remove(other);

            if (!inputEnabled) return;
            WallImpactKind impact = ArcadeGlancingCollision.Resolve(prePhysicsVelocity, vehicleRigidBody.linearVelocity,
                contact.normal, out Vector3 restored);
            if (impact == WallImpactKind.None) return;
            if (restored != vehicleRigidBody.linearVelocity) vehicleRigidBody.linearVelocity = restored;
            if (impact != WallImpactKind.Grind)
            {
                if (handlingModelRuntime is DeliberateDriftHandlingModelRuntime drift) drift.CancelDrift();
                return;
            }

            vehicleRigidBody.angularVelocity = ArcadeGlancingCollision.LimitGrindYaw(
                prePhysicsAngularVelocity, vehicleRigidBody.angularVelocity);
            Vector3 alongWall = Vector3.ProjectOnPlane(incoming, Vector3.ProjectOnPlane(contact.normal, Vector3.up));
            if (alongWall.sqrMagnitude < 4f || Time.fixedTime < nextWallSparkTime || WallGrindObserved == null) return;
            nextWallSparkTime = Time.fixedTime + .14f;
            WallGrindObserved(contact.point + contact.normal * .06f, alongWall.normalized);
        }

        internal void FixedStepBalancedArcadeYawHandling(float steerAngle, float motorInput, float brakeFraction)
        {
            ApplyWheelDrive(steerAngle, motorInput, brakeFraction);
            IsDrifting = false;
            ApplyBaselineCombatGrip();
            ApplyBalancedArcadeYawAssist();
            ApplyDownforce();
            UpdateWheelMeshes();
        }

        internal void FixedStepDeliberateDriftHandling(float steerAngle, float motorInput,
            float brakeFraction, DeliberateDriftDecision drift)
        {
            ApplyWheelDrive(steerAngle, motorInput, brakeFraction);
            IsDrifting = drift.IsDrifting;
            ApplyDeliberateDriftGrip(drift.RearGripMultiplier);
            if (drift.ShouldApplyAssistance)
            {
                vehicleRigidBody.AddTorque(transform.up *
                    (drift.YawAccelerationDegreesPerSecondSquared * Mathf.Deg2Rad * LandingGrip),
                    ForceMode.Acceleration);
                // Bend the slide toward its target without using alignment as another brake.
                Vector3 travel = Vector3.ProjectOnPlane(vehicleRigidBody.linearVelocity, transform.up);
                Vector3 correction = transform.right * (drift.LateralAccelerationMetersPerSecondSquared * LandingGrip);
                vehicleRigidBody.AddForce(Vector3.ProjectOnPlane(correction, travel), ForceMode.Acceleration);
            }
            ApplyDownforce();
            UpdateWheelMeshes();
        }

        private void ApplyBalancedArcadeYawAssist()
        {
            int groundedWheels = (wheelFL.isGrounded ? 1 : 0) + (wheelFR.isGrounded ? 1 : 0) +
                                 (wheelRL.isGrounded ? 1 : 0) + (wheelRR.isGrounded ? 1 : 0);
            float signedLongitudinalSpeed = Vector3.Dot(vehicleRigidBody.linearVelocity, transform.forward);
            float currentYawRate = Vector3.Dot(vehicleRigidBody.angularVelocity, transform.up) * Mathf.Rad2Deg;
            BalancedArcadeYawDecision assist = BalancedArcadeYawModel.EvaluateYawAssist(SteerInput,
                signedLongitudinalSpeed, maxSpeed, currentYawRate, groundedWheels, IsDrifting, combatSteering);
            if (!assist.ShouldApply) return;

            vehicleRigidBody.AddTorque(transform.up *
                (assist.YawAccelerationDegreesPerSecondSquared * Mathf.Deg2Rad * LandingGrip),
                ForceMode.Acceleration);
        }

        private void ApplyCorneringAssist()
        {
            float speed = SignedLongitudinalSpeed / Mathf.Max(.01f, maxSpeed);
            float midSpeed = Mathf.InverseLerp(.24f, .44f, speed) *
                (1f - Mathf.InverseLerp(.64f, .9f, speed));
            if (midSpeed <= 0f || Mathf.Abs(SteerInput) <= BalancedArcadeYawModel.SteeringDeadZone) return;

            // Turn the travel direction instead of adding wheel angle and scrubbing the front tires.
            Vector3 cornerDirection = Vector3.Cross(transform.up, vehicleRigidBody.linearVelocity).normalized;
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
            SetWheelSidewaysStiffness(wheelFL, frontLeftGrip * combatGrip);
            SetWheelSidewaysStiffness(wheelFR, frontRightGrip * combatGrip);
            float rearGrip = normalRearGrip * Mathf.Clamp01(rearGripMultiplier) * combatGrip;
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
            float yawRate = Vector3.Dot(vehicleRigidBody.angularVelocity, transform.up) * Mathf.Rad2Deg;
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

        private void SampleRoadGrip()
        {
            surfaceFrontLeft = WheelRoadGrip(wheelFL);
            surfaceFrontRight = WheelRoadGrip(wheelFR);
            surfaceRearLeft = WheelRoadGrip(wheelRL);
            surfaceRearRight = WheelRoadGrip(wheelRR);
        }

        private static float WheelRoadGrip(WheelCollider wheel)
        {
            if (!wheel.GetGroundHit(out WheelHit hit) || hit.collider == null ||
                !hit.collider.TryGetComponent(out RoadGripSurface marker)) return 1f;
            return marker.Multiplier;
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
            wheelRL.motorTorque = wheelRR.motorTorque = motorInput * maxMotorTorque * combatMotor;
            float torque = Mathf.Clamp01(brakeFraction) * maxBrakeTorque;
            ApplyBrake(torque);
            if (torque > 0f && Mathf.Abs(steerAngle) > 2f)
            {
                float speedBlend = Mathf.InverseLerp(1.5f, 5f, SpeedMetersPerSecond);
                LimitCornerBrake(wheelFL, surfaceFrontLeft, speedBlend);
                LimitCornerBrake(wheelFR, surfaceFrontRight, speedBlend);
                LimitCornerBrake(wheelRL, surfaceRearLeft, speedBlend);
                LimitCornerBrake(wheelRR, surfaceRearRight, speedBlend);
            }

            // A small traction-dependent launch assist helps a stopped car climb back onto a ramp.
            if (motorInput <= 0f || torque > 0f) return;
            float boost = 2.2f * (1f - Mathf.InverseLerp(3f, 10f, SpeedMetersPerSecond));
            if (boost <= 0f) return;
            Vector3 rearContact = Vector3.zero;
            if (wheelRL.GetGroundHit(out WheelHit left) && left.normal.y > .55f)
                rearContact += left.normal * surfaceRearLeft;
            if (wheelRR.GetGroundHit(out WheelHit right) && right.normal.y > .55f)
                rearContact += right.normal * surfaceRearRight;
            if (rearContact.sqrMagnitude < .01f) return;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, rearContact).normalized;
            vehicleRigidBody.AddForce(heading * (motorInput * boost * combatMotor * combatGrip *
                Mathf.Clamp01(rearContact.magnitude * .5f)), ForceMode.Acceleration);
        }

        private void LimitCornerBrake(WheelCollider wheel, float roadGrip, float blend)
        {
            if (!wheel.GetGroundHit(out WheelHit hit)) return;
            float tractionTorque = .78f * hit.force * wheel.radius * roadGrip * combatGrip;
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
            vehicleRigidBody.AddForce(-transform.up *
                (downforce * SpeedMetersPerSecond * support * LandingGrip));
        }

        private void UpdateLanding(int groundedWheels)
        {
            if (groundedWheels == 0)
            {
                airborneSeconds += Time.fixedDeltaTime;
                landingSeconds = 0f;
                return;
            }

            landingSeconds = airborneSeconds >= .06f
                ? LandingRecoverySeconds
                : Mathf.Max(0f, landingSeconds - Time.fixedDeltaTime);
            airborneSeconds = 0f;
        }

        private void StabilizeTouchdown()
        {
            Vector3 normal = Vector3.zero;
            if (wheelFL.GetGroundHit(out WheelHit fl)) normal += fl.normal;
            if (wheelFR.GetGroundHit(out WheelHit fr)) normal += fr.normal;
            if (wheelRL.GetGroundHit(out WheelHit rl)) normal += rl.normal;
            if (wheelRR.GetGroundHit(out WheelHit rr)) normal += rr.normal;
            if (normal.y < .5f) return;
            normal.Normalize();
            Vector3 tilt = Vector3.Cross(transform.up, normal) * 16f -
                Vector3.ProjectOnPlane(vehicleRigidBody.angularVelocity, normal) * 5f;
            vehicleRigidBody.AddTorque(Vector3.ClampMagnitude(tilt, 10f) *
                (landingSeconds / LandingRecoverySeconds), ForceMode.Acceleration);
        }

        private void ApplyAirControl()
        {
            Vector3 worldUp = Vector3.up;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, worldUp);
            if (heading.sqrMagnitude < .01f)
                heading = Vector3.Cross(transform.right, worldUp);
            heading.Normalize();

            // Throttle lifts the nose, while the brake or reverse input tips it down.
            float pitchInput = Mathf.Clamp01(ThrottleInput) -
                Mathf.Clamp01(Mathf.Max(IsDrifting ? 0f : BrakeInput, -ThrottleInput));
            float pitch = (4f + 13f * pitchInput) * Mathf.Deg2Rad;
            Vector3 landingUp = worldUp * Mathf.Cos(pitch) - heading * Mathf.Sin(pitch);
            Vector3 spin = vehicleRigidBody.angularVelocity;
            Vector3 tilt = Vector3.Cross(transform.up, landingUp) * 19f -
                Vector3.ProjectOnPlane(spin, worldUp) * 5f;
            float yawRate = Mathf.Clamp(SteerInput, -1f, 1f) * 1.05f * combatSteering;
            float yaw = Mathf.Clamp((yawRate - Vector3.Dot(spin, worldUp)) * 4.5f, -4f, 4f);
            vehicleRigidBody.AddTorque(Vector3.ClampMagnitude(tilt, 12f) + worldUp * yaw, ForceMode.Acceleration);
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
        internal void SetWheelVisualScale(float scale) => wheelVisualScale = scale;

        private void UpdateWheelMeshes()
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
            if (wheelVisualScale != 1f)
                pos = VehicleModelPrefab.ScaleWheelCenter(transform, pos, collider.radius, 1f, wheelVisualScale);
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
            ClearCombatModifiers();
            chassisSupports.Clear();
            prePhysicsVelocity = Vector3.zero;
            prePhysicsAngularVelocity = Vector3.zero;
            nextWallSparkTime = 0f;
            airborneSeconds = landingSeconds = 0f;
            vehicleRigidBody.linearVelocity = Vector3.zero;
            vehicleRigidBody.angularVelocity = Vector3.zero;
            vehicleRigidBody.position = pose.position;
            vehicleRigidBody.rotation = pose.rotation;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            ThrottleInput = SteerInput = BrakeInput = 0f;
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
        }
        #endregion
    }
}
