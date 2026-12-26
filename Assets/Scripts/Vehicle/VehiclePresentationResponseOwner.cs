using System;
using AudioPresentation;
using Core;
using UnityEngine;
using UnityEngine.InputSystem.Users;

namespace Vehicle
{
    /// <summary>Owns only one human camera's composition and generated-family visual pivot.</summary>
    [DisallowMultipleComponent]
    public sealed class VehiclePresentationResponseOwner : MonoBehaviour
    {
        private const float FullImpulseDistance = .18f;
        private const float FullLeanDegrees = 8f;
        private ChaseCamera chaseCamera;
        private VehicleController vehicle;
        private VehicleRecovery recovery;
        private RaceManager race;
        private VehicleImpactAudioEmitter impactEmitter;
        private int playerIndex = -1;
        private PresentationResponseLevel cameraLevel = PresentationResponseLevel.Full;
        private PresentationResponseLevel vehicleLevel = PresentationResponseLevel.Full;
        private Vector3 impulse;
        private float airTime;
        private float fallingSpeed;
        private float landingCompression;
        private float longitudinalLoad;
        private Rigidbody body;
        private WheelCollider[] wheels;
        private RacerRumble rumble;
        private float nextSurfaceRumble;
        private Vector3 pivotBasePosition;
        private Quaternion pivotBaseRotation;
        private Transform cachedPivot;
        private VehicleFamilyVisual familyVisual;
        private bool initialized;
        private bool suspended;

        public event Action<WheelHit, float> Landed;
        public int PlayerIndex => playerIndex;
        public PresentationResponseLevel CameraLevel => cameraLevel;
        public PresentationResponseLevel VehicleLevel => vehicleLevel;

        public void Initialize(int index, ChaseCamera chase, VehicleController controlledVehicle,
            VehicleRecovery vehicleRecovery, RaceManager raceManager, VehicleImpactAudioEmitter emitter)
        {
            ClearResponse();
            Unsubscribe();
            playerIndex = index;
            chaseCamera = chase;
            vehicle = controlledVehicle;
            familyVisual = vehicle != null ? vehicle.GetComponent<VehicleFamilyVisual>() : null;
            familyVisual?.SetBodyResponseOwner(this);
            body = vehicle != null ? vehicle.GetComponent<Rigidbody>() : null;
            wheels = vehicle != null ? vehicle.GetComponentsInChildren<WheelCollider>() : Array.Empty<WheelCollider>();
            recovery = vehicleRecovery;
            race = raceManager;
            impactEmitter = emitter;
            CachePivotBaseline();
            if (impactEmitter != null) impactEmitter.ImpactObserved += OnImpactObserved;
            if (recovery != null) recovery.Recovered += OnRecovered;
            if (vehicle != null) vehicle.WallGrindObserved += OnWallGrind;
            if (race != null)
            {
                race.RaceStateChanged += OnRaceStateChanged;
                race.CountdownChanged += OnCountdown;
            }
            initialized = true;
        }

        public void ConfigureRumble(InputUser user, PresentationResponseLevel vibrationLevel)
        {
            rumble?.Reset();
            rumble = new RacerRumble(user, vibrationLevel);
        }

        public void SetVibrationLevel(PresentationResponseLevel level) => rumble?.SetLevel(level);
        public void SetRumbleSuspended(bool suspended) => rumble?.SetSuspended(suspended);

        public void PresentWeaponHit(Vector3 point)
        {
            if (suspended || chaseCamera == null || vehicle == null || chaseCamera.FollowTarget != vehicle.transform) return;
            chaseCamera.PresentWeaponImpact(point);
            rumble?.Pulse(.36f, .44f, .13f);
        }

        public void SetLevels(PresentationResponseLevel cameraMotion, PresentationResponseLevel vehicleMotion)
        {
            cameraLevel = Validate(cameraMotion);
            vehicleLevel = Validate(vehicleMotion);
            familyVisual?.SetMotionLevel(vehicleLevel);
            chaseCamera?.SetMotionLevel(cameraLevel);
            if (cameraLevel == PresentationResponseLevel.Off && vehicleLevel == PresentationResponseLevel.Off)
                ClearResponse();
        }

        public void SetSuspended(bool isSuspended)
        {
            suspended = isSuspended;
            chaseCamera?.SetDynamicFraming(!suspended || chaseCamera.FollowTarget != vehicle?.transform);
            if (suspended) ClearResponse();
        }

        public void ClearResponse()
        {
            rumble?.Reset();
            impulse = Vector3.zero;
            airTime = fallingSpeed = landingCompression = longitudinalLoad = 0f;
            if (chaseCamera != null) chaseCamera.ClearPresentationResponse();
            RestorePivotBaseline();
        }

        private void Update()
        {
            if (!initialized || chaseCamera == null || vehicle == null || race == null) return;
            rumble?.Tick();
            bool followsOwnedCar = chaseCamera.FollowTarget == vehicle.transform;
            bool racing = !suspended && race.CurrentState == RaceManager.RaceState.Racing;
            chaseCamera.SetDynamicFraming(racing || !followsOwnedCar);
            if (!racing)
            {
                ClearResponse();
                return;
            }

            float delta = Time.unscaledDeltaTime;
            impulse = Vector3.Lerp(impulse, Vector3.zero, 1f - Mathf.Exp(-11f * delta));
            float speed01 = Mathf.Clamp01(vehicle.SpeedMetersPerSecond / Mathf.Max(.01f, vehicle.MaximumSpeedMetersPerSecond));

            int support = vehicle.GroundedWheelCount;
            landingCompression *= Mathf.Exp(-14f * delta);
            float brake = vehicle.AppliedBrakeFraction;
            float load = Mathf.Abs(vehicle.ThrottleInput) * .55f * (1f - brake) - brake;
            longitudinalLoad = Mathf.Lerp(longitudinalLoad, load, 1f - Mathf.Exp(-8f * delta));
            if (vehicle.IsConfigured && support == 0 && body != null)
            {
                airTime += delta;
                fallingSpeed = Mathf.Max(fallingSpeed, -body.linearVelocity.y);
            }
            else
            {
                if (airTime >= .085f && fallingSpeed > 1.8f && TryGetLandingContact(out WheelHit contact))
                {
                    float strength = Mathf.InverseLerp(1.8f, 8f, fallingSpeed);
                    landingCompression = .035f + .055f * strength;
                    Landed?.Invoke(contact, strength);
                    rumble?.Pulse(Mathf.Lerp(.16f, .55f, strength), .15f, .12f);
                }
                airTime = fallingSpeed = 0f;
            }
            if (rumble != null && Time.unscaledTime >= nextSurfaceRumble && vehicle.HasTireScrub &&
                vehicle.TryGetRearTireContact(out WheelHit tire))
            {
                float slip = Mathf.InverseLerp(.18f, .85f, Mathf.Max(Mathf.Abs(tire.sidewaysSlip), Mathf.Abs(tire.forwardSlip)));
                if (slip > 0f)
                {
                    rumble.Pulse(vehicle.IsDrifting ? .12f * slip : .25f * slip, .27f * slip, .09f);
                    nextSurfaceRumble = Time.unscaledTime + .18f;
                }
            }
            ApplyVisualMotion(speed01, vehicle.SteerInput, vehicle.IsDrifting, support);
        }

        private bool TryGetLandingContact(out WheelHit contact)
        {
            foreach (WheelCollider wheel in wheels)
                if (wheel != null && wheel.GetGroundHit(out contact)) return true;
            contact = default;
            return false;
        }

        /// <summary>Presentation-only sample seam; writes only the generated visual child, never vehicle authority.</summary>
        public void ApplyVisualMotion(float speed01, float steer, bool isDrifting, int groundedWheelCount)
        {
            CachePivotBaseline();
            if (cachedPivot == null) return;
            float vehicleScale = Scale(vehicleLevel) * (familyVisual != null ? familyVisual.ChassisTravelScale : 1f);
            float drift = isDrifting ? 1f : 0f;
            float airborne = groundedWheelCount == 0 ? 1f : 0f;
            float lean = (-steer * (2f + 4f * speed01) - drift * steer * 2f) * vehicleScale;
            Vector3 recoil = impulse * vehicleScale;
            cachedPivot.localPosition = pivotBasePosition + new Vector3(recoil.x * .35f,
                (-airborne * .015f * .35f - landingCompression) * vehicleScale, recoil.z * .35f);
            cachedPivot.localRotation = pivotBaseRotation * Quaternion.Euler(
                recoil.z * 12f - longitudinalLoad * 2.4f * vehicleScale,
                0f, Mathf.Clamp(lean + recoil.x * FullLeanDegrees, -FullLeanDegrees, FullLeanDegrees));
        }

        private void OnImpactObserved(VehicleImpactPayload payload)
        {
            if (!isActiveAndEnabled || suspended || payload.PlayerIndex != playerIndex || race == null ||
                race.CurrentState != RaceManager.RaceState.Racing || payload.Normal.y > .65f ||
                chaseCamera.FollowTarget != vehicle.transform) return;
            Vector3 localNormal = vehicle.transform.InverseTransformDirection(payload.Normal);
            float intensity = Mathf.InverseLerp(.75f, 16f, payload.Impulse);
            Vector3 kick = new Vector3(-localNormal.x, .25f, -localNormal.z) * (FullImpulseDistance * intensity);
            impulse += kick;
            chaseCamera.PresentLocalCollision(payload.Normal, payload.Impulse);
            impulse = Vector3.ClampMagnitude(impulse, FullImpulseDistance);
            if (intensity > .05f) rumble?.Pulse(intensity * .65f, intensity * .35f, .13f);
        }

        private void OnWallGrind(Vector3 point, Vector3 direction)
        {
            if (suspended || race == null || !race.RaceRunning || chaseCamera.FollowTarget != vehicle.transform ||
                Time.unscaledTime < nextSurfaceRumble) return;
            rumble?.Pulse(.05f, .31f, .09f);
            nextSurfaceRumble = Time.unscaledTime + .18f;
        }

        private void OnRecovered()
        {
            ClearResponse();
            if (chaseCamera != null && chaseCamera.FollowTarget == vehicle.transform)
            {
                chaseCamera.ReframeAfterRecovery();
                if (!suspended && race != null && race.RaceRunning) rumble?.Pulse(.18f, .11f, .11f);
            }
        }

        private void OnCountdown(int count) => chaseCamera?.SetGridCountdown(count);

        private void OnRaceStateChanged(RaceManager.RaceState state)
        {
            if (state != RaceManager.RaceState.Racing) ClearResponse();
        }

        private void CachePivotBaseline()
        {
            Transform pivot = familyVisual != null ? familyVisual.PresentationPivot : null;
            if (pivot == cachedPivot || pivot == null) return;
            RestorePivotBaseline();
            cachedPivot = pivot;
            pivotBasePosition = pivot.localPosition;
            pivotBaseRotation = pivot.localRotation;
        }

        private void RestorePivotBaseline()
        {
            if (cachedPivot == null) return;
            cachedPivot.localPosition = pivotBasePosition;
            cachedPivot.localRotation = pivotBaseRotation;
        }

        private void OnDisable() => ClearResponse();

        private void OnDestroy()
        {
            ClearResponse();
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            familyVisual?.SetBodyResponseOwner(null);
            if (impactEmitter != null) impactEmitter.ImpactObserved -= OnImpactObserved;
            if (recovery != null) recovery.Recovered -= OnRecovered;
            if (vehicle != null) vehicle.WallGrindObserved -= OnWallGrind;
            if (race != null)
            {
                race.RaceStateChanged -= OnRaceStateChanged;
                race.CountdownChanged -= OnCountdown;
            }
        }

        private static float Scale(PresentationResponseLevel level) => level switch
        {
            PresentationResponseLevel.Off => 0f,
            PresentationResponseLevel.Reduced => .45f,
            _ => 1f
        };

        private static PresentationResponseLevel Validate(PresentationResponseLevel level) =>
            System.Enum.IsDefined(typeof(PresentationResponseLevel), level) ? level : PresentationResponseLevel.Full;
    }
}
