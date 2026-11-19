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

        #endregion

        #region Engine
        [Header("Engine")]
        [SerializeField] private float maxMotorTorque = 800f; // Maximum torque the engine can apply to the wheels
        [SerializeField] private float maxBrakeTorque = 2000f; // Maximum torque the brakes can apply to the wheels
        [SerializeField] private float maxSpeed = 25f; // Maximum speed in m/s (90 km/h)

        #endregion
       
        #region Steering
        [Header("Steering")]
        [SerializeField] private float maxSteerAngle = 35f; // Maximum steering angle in degrees
        [SerializeField] private float steerSpeed = 5f; // Speed at which the wheels steer towards the target angle, the smoothing rate
        #endregion

        #region Drifting
        [Header("Drift")]
        [SerializeField] private float normalRearGrip = 1.5f; // Sideways stiffness
        [SerializeField] private float driftRearGrip = 0.4f; // Reduced when drifting
        [SerializeField] private float driftThreshold = 0.8f; // Brake input threshold to enter drift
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
        private float currentSteerAngle;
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
        private HandlingModelId selectedHandlingModel = HandlingModelId.A;
        private IVehicleHandlingModelRuntime handlingModelRuntime;
        private DirectionChangeTimer directionChangeTimer;

        public bool HasCombatModifier => combatGrip < 1f || combatMotor < 1f || combatSteering < 1f;
        public float CombatGripMultiplier => combatGrip;
        public float AverageRoadGripMultiplier =>
            (surfaceFrontLeft + surfaceFrontRight + surfaceRearLeft + surfaceRearRight) * .25f;
        internal float CombatSteeringMultiplier => combatSteering;
        internal float MaximumSpeedMetersPerSecond => maxSpeed;
        internal float MaximumSteerAngle => maxSteerAngle;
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
            SetWheelSidewaysStiffness(wheelRL, (IsDrifting ? driftRearGrip : normalRearGrip) * combatGrip);
            SetWheelSidewaysStiffness(wheelRR, (IsDrifting ? driftRearGrip : normalRearGrip) * combatGrip);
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
        public bool IsDrifting { get; private set; } // True when the car is drifting, determined by brake input and speed
        public bool IsConfigured => wheelFL != null && wheelFR != null && wheelRL != null && wheelRR != null;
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
            if (!inputEnabled)
            {
                wheelRL.motorTorque = wheelRR.motorTorque = 0f;
                ApplyBrake(maxBrakeTorque); // Apply brakes to stop the car if input is disabled
                EngineRpm = ArcadeEngineTachometer.Step(EngineRpm, 0f, 0f, false, Time.fixedDeltaTime);
                return;
            }

            SampleRoadGrip();
            GetHandlingModelRuntime().FixedStep(this);
            if (GroundedWheelCount == 0) ApplyAirControl();
            ApplyForwardRoadGrip(wheelFL, forwardLeftBaseline, surfaceFrontLeft);
            ApplyForwardRoadGrip(wheelFR, forwardRightBaseline, surfaceFrontRight);
            ApplyForwardRoadGrip(wheelRL, rearLeftForwardBaseline, surfaceRearLeft);
            ApplyForwardRoadGrip(wheelRR, rearRightForwardBaseline, surfaceRearRight);
            RecordHandlingSample();
            EngineRpm = ArcadeEngineTachometer.Step(EngineRpm, CurrentSpeed, ThrottleInput,
                IsDrifting, Time.fixedDeltaTime);
        }

        private void OnCollisionEnter(Collision collision) => PreserveWallSlide(collision);

        private void OnCollisionStay(Collision collision) => PreserveWallSlide(collision);

        private void PreserveWallSlide(Collision collision)
        {
            if (!inputEnabled || !IsConfigured || vehicleRigidBody == null ||
                collision.collider == null || collision.collider.attachedRigidbody != null) return;
            Vector3 incoming = Vector3.ProjectOnPlane(prePhysicsVelocity, Vector3.up);
            Vector3 wall = Vector3.zero;
            float strongestApproach = float.NegativeInfinity;
            for (int i = 0; i < collision.contactCount; i++)
            {
                Vector3 normal = collision.GetContact(i).normal;
                if (Mathf.Abs(normal.y) > .4f) continue;
                Vector3 horizontal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
                float approach = -Vector3.Dot(incoming, horizontal);
                if (approach <= strongestApproach) continue;
                wall = normal;
                strongestApproach = approach;
            }
            if (ArcadeGlancingCollision.TryRestore(prePhysicsVelocity, vehicleRigidBody.linearVelocity,
                    wall, out Vector3 restored))
                vehicleRigidBody.linearVelocity = restored;
        }

        internal void FixedStepBaselineHandling()
        {
            // Preserve the accepted Stage 5 Model A call order and calculations exactly.
            HandleSteering();
            HandleMotor();
            HandleDrift();
            ApplyDownforce();
            UpdateWheelMeshes();
        }

        internal void FixedStepDirectionAwareWheelHandling(float steerAngle, float motorInput, float brakeFraction)
        {
            wheelFL.steerAngle = steerAngle;
            wheelFR.steerAngle = steerAngle;
            float torque = motorInput * maxMotorTorque * combatMotor;
            wheelRL.motorTorque = torque;
            wheelRR.motorTorque = torque;
            ApplyBrake(Mathf.Clamp01(brakeFraction) * maxBrakeTorque);
            HandleDrift();
            ApplyDownforce();
            UpdateWheelMeshes();
        }

        internal void FixedStepBalancedArcadeYawHandling(float steerAngle, float motorInput, float brakeFraction)
        {
            wheelFL.steerAngle = steerAngle;
            wheelFR.steerAngle = steerAngle;
            float torque = motorInput * maxMotorTorque * combatMotor;
            wheelRL.motorTorque = torque;
            wheelRR.motorTorque = torque;
            ApplyBrake(Mathf.Clamp01(brakeFraction) * maxBrakeTorque);
            HandleDrift();
            ApplyBalancedArcadeYawAssist();
            ApplyDownforce();
            UpdateWheelMeshes();
        }

        internal void FixedStepDeliberateDriftHandling(float steerAngle, float motorInput,
            float brakeFraction, DeliberateDriftDecision drift)
        {
            wheelFL.steerAngle = steerAngle;
            wheelFR.steerAngle = steerAngle;
            float torque = motorInput * maxMotorTorque * combatMotor;
            wheelRL.motorTorque = torque;
            wheelRR.motorTorque = torque;
            ApplyBrake(Mathf.Clamp01(brakeFraction) * maxBrakeTorque);
            IsDrifting = drift.IsDrifting;
            ApplyDeliberateDriftGrip(drift.RearGripMultiplier);
            if (drift.ShouldApplyAssistance)
            {
                vehicleRigidBody.AddTorque(transform.up *
                    (drift.YawAccelerationDegreesPerSecondSquared * Mathf.Deg2Rad), ForceMode.Acceleration);
                vehicleRigidBody.AddForce(transform.right * drift.LateralAccelerationMetersPerSecondSquared,
                    ForceMode.Acceleration);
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
                (assist.YawAccelerationDegreesPerSecondSquared * Mathf.Deg2Rad), ForceMode.Acceleration);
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
            meshFL ??= frontLeft.transform.Find("WheelVisual");
            meshFR ??= frontRight.transform.Find("WheelVisual");
            meshRL ??= rearLeft.transform.Find("WheelVisual");
            meshRR ??= rearRight.transform.Find("WheelVisual");
            CacheFrontGrip();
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

        private void HandleMotor()
        {
            float currentSpeed = vehicleRigidBody.linearVelocity.magnitude;
            float torque = 0f;

            if (currentSpeed < maxSpeed)
            {
                torque = ThrottleInput * maxMotorTorque * combatMotor;
            }

            // Rear wheel drive
            wheelRL.motorTorque = torque;
            wheelRR.motorTorque = torque;

            // Braking
            float brake = BrakeInput * maxBrakeTorque;
            ApplyBrake(brake);
        }

        private void ApplyBrake(float brakeTorque)
        {
            wheelFL.brakeTorque = brakeTorque;
            wheelFR.brakeTorque = brakeTorque;
            wheelRL.brakeTorque = brakeTorque;
            wheelRR.brakeTorque = brakeTorque;
        }
        #endregion

        #region Steering
        private void HandleSteering()
        {
            float targetAngle = SteerInput * maxSteerAngle * combatSteering;
            currentSteerAngle = Mathf.Lerp(currentSteerAngle, targetAngle, steerSpeed * Time.fixedDeltaTime);
        
            wheelFL.steerAngle = currentSteerAngle;
            wheelFR.steerAngle = currentSteerAngle;
        }

        #endregion

        #region Drifting
        private void HandleDrift()
        {
            IsDrifting = BrakeInput > driftThreshold && CurrentSpeed > 2f; // Simple condition to enter drift

            float rearGrip = (IsDrifting ? driftRearGrip : normalRearGrip) * combatGrip;

            SetWheelSidewaysStiffness(wheelRL, rearGrip);
            SetWheelSidewaysStiffness(wheelRR, rearGrip);
        }


        private void SetWheelSidewaysStiffness(WheelCollider wheel, float stiffness)
        {
            WheelFrictionCurve curve = wheel.sidewaysFriction;
            float roadGrip = wheel == wheelFL ? surfaceFrontLeft : wheel == wheelFR ? surfaceFrontRight :
                wheel == wheelRL ? surfaceRearLeft : surfaceRearRight;
            curve.stiffness = stiffness * roadGrip;
            wheel.sidewaysFriction = curve;
        }
        #endregion

        #region Downforce
        private void ApplyDownforce()
        {
            if (GroundedWheelCount == 0) return;
            vehicleRigidBody.AddForce(-transform.up * downforce * vehicleRigidBody.linearVelocity.magnitude);
        }

        private void ApplyAirControl()
        {
            Vector3 worldUp = Vector3.up;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, worldUp);
            if (heading.sqrMagnitude < .01f)
                heading = Vector3.Cross(transform.right, worldUp);
            heading.Normalize();

            // Throttle lifts the nose, while the brake or reverse input tips it down.
            float pitchInput = Mathf.Clamp01(ThrottleInput) - Mathf.Clamp01(Mathf.Max(BrakeInput, -ThrottleInput));
            float pitch = (4f + 13f * pitchInput) * Mathf.Deg2Rad;
            Vector3 landingUp = worldUp * Mathf.Cos(pitch) - heading * Mathf.Sin(pitch);
            Vector3 spin = vehicleRigidBody.angularVelocity;
            Vector3 tilt = Vector3.Cross(transform.up, landingUp) * 19f -
                Vector3.ProjectOnPlane(spin, worldUp) * 5f;
            float yawRate = Mathf.Clamp(SteerInput, -1f, 1f) * 1.05f * combatSteering;
            float yaw = Mathf.Clamp((yawRate - Vector3.Dot(spin, worldUp)) * 4.5f, -4f, 4f);
            vehicleRigidBody.AddTorque(Vector3.ClampMagnitude(tilt, 12f) + worldUp * yaw, ForceMode.Acceleration);
        }

        #endregion

        #region Wheel Meshes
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
            prePhysicsVelocity = Vector3.zero;
            vehicleRigidBody.linearVelocity = Vector3.zero;
            vehicleRigidBody.angularVelocity = Vector3.zero;
            vehicleRigidBody.position = pose.position;
            vehicleRigidBody.rotation = pose.rotation;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            ThrottleInput = SteerInput = BrakeInput = currentSteerAngle = 0f;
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
