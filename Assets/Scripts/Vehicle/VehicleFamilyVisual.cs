using System;
using System.Collections.Generic;
using Core;
using Presentation;
using UnityEngine;

namespace Vehicle
{
    /// <summary>
    /// Owns a generated car's paint, visual wear, and explicit driver color targets.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleFamilyVisual : MonoBehaviour
    {
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ClubPanel = Shader.PropertyToID("_ClubPanel");
        private static readonly int ClubAccent = Shader.PropertyToID("_ClubAccent");
        private static readonly int ClubDust = Shader.PropertyToID("_ClubDust");
        private static readonly int ClubScuffs = Shader.PropertyToID("_ClubScuffs");
        private static readonly Color BrakeGlow = new(.88f, .08f, .035f);
        private static readonly Color BrakeLens = new(1f, .28f, .14f);
        private static readonly Color NeutralDust = new(.48f, .41f, .32f);
        private const float WearInterval = .1f;
        private const float WearStep = .035f;

        private Renderer[] sourceRenderers = Array.Empty<Renderer>();
        private Renderer[] colorableBodyRenderers = Array.Empty<Renderer>();
        private IReadOnlyList<Renderer> sourceRenderersView = Array.Empty<Renderer>();
        private IReadOnlyList<Renderer> colorableBodyRenderersView = Array.Empty<Renderer>();
        private Transform presentationPivot;
        private VehicleController controller;
        private Renderer brakeLamp;
        private MaterialPropertyBlock brakeProperties;
        private Color brakeRestColor;
        private MaterialPropertyBlock wearProperties;
        private Transform[] proxyWheels;
        private readonly float[] proxyWheelRoll = new float[4];
        private VehicleMechanicalDetails mechanicalDetails;
        private VehiclePresentationResponseOwner bodyResponseOwner;
        private PresentationResponseLevel motionLevel = PresentationResponseLevel.Full;
        private Vector3 supportPoint, supportNormal;
        private MaterialPropertyBlock shadowProperties;
        private float nextSupportSample;
        private bool hasSupport;
        private RaceManager race;
        private RacerState racer;
        private Color dustColor;
        private Vector4 scuffs, shownScuffs;
        private float dust, shownDust, lastWearSample, previousRemoteRaceTime;
        private float tireRadius, targetForwardSpeed, targetYaw, wheelSpeed, wheelYaw;
        private float remoteRpm, bodyPitch, bodyRoll, landingDip, airTime, fallingSpeed;
        private Rigidbody simulatedBody;
        private bool braking;

        private bool IsSimulatedRacing => isActiveAndEnabled && race != null && race.RaceRunning &&
            racer != null && !racer.IsFinished && Time.timeScale > 0f;

        public VehicleFamilyId FamilyId { get; private set; } = VehicleFamilyId.Touring;
        /// <summary>Every renderer owned by the replaceable family silhouette. Wheel visuals are excluded.</summary>
        public IReadOnlyList<Renderer> SourceRenderers => sourceRenderersView;
        public IReadOnlyList<Renderer> ColorableBodyRenderers => colorableBodyRenderersView;
        public Transform PresentationPivot => presentationPivot;
        public float ModelScale { get; private set; } = 1f;

        internal void Initialize(VehicleFamilyId familyId, IReadOnlyList<Renderer> familySourceRenderers,
            IReadOnlyList<Renderer> colorableRenderers, Transform visualPivot, float modelScale)
        {
            if (!VehicleFamilyCatalog.IsDefined(familyId))
                throw new ArgumentOutOfRangeException(nameof(familyId), familyId, "Unknown vehicle family.");
            if (familySourceRenderers == null) throw new ArgumentNullException(nameof(familySourceRenderers));
            if (colorableRenderers == null) throw new ArgumentNullException(nameof(colorableRenderers));
            if (visualPivot == null || visualPivot == transform || !visualPivot.IsChildOf(transform))
                throw new ArgumentException("A family visual requires a child-only presentation pivot.", nameof(visualPivot));

            Renderer[] sourceCopy = CopyAndValidate(familySourceRenderers, nameof(familySourceRenderers));
            Renderer[] colorableCopy = CopyAndValidate(colorableRenderers, nameof(colorableRenderers));
            for (int i = 0; i < colorableCopy.Length; i++)
                if (Array.IndexOf(sourceCopy, colorableCopy[i]) < 0)
                    throw new ArgumentException("Every colorable body renderer must be a family source renderer.",
                        nameof(colorableRenderers));
            for (int i = 0; i < sourceCopy.Length; i++)
                if (!sourceCopy[i].transform.IsChildOf(visualPivot))
                    throw new ArgumentException("Every family renderer must be below the presentation pivot.",
                        nameof(familySourceRenderers));

            SetBrakeLamp(false);
            mechanicalDetails?.Dispose();
            FamilyId = familyId;
            ModelScale = modelScale;
            sourceRenderers = sourceCopy;
            colorableBodyRenderers = colorableCopy;
            presentationPivot = visualPivot;
            sourceRenderersView = Array.AsReadOnly(sourceRenderers);
            colorableBodyRenderersView = Array.AsReadOnly(colorableBodyRenderers);
            brakeLamp = null;
            braking = false;
            if (controller != null) controller.WallGrindObserved -= OnWallGrind;
            TryGetComponent(out controller);
            TryGetComponent(out simulatedBody);
            if (controller != null) controller.WallGrindObserved += OnWallGrind;
            mechanicalDetails = VehicleMechanicalDetails.Bind(sourceRenderers, controller);
            wearProperties ??= new MaterialPropertyBlock();
            ResetRaceWear();
            ResetMechanicalMotion();
            if (controller == null) return;
            foreach (Renderer renderer in sourceRenderers)
                if (renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null &&
                    filter.sharedMesh.name is "Detail_TouringTaillights" or "Detail_TruckTaillights")
                {
                    brakeLamp = renderer;
                    brakeProperties ??= new MaterialPropertyBlock();
                    brakeLamp.GetPropertyBlock(brakeProperties);
                    brakeRestColor = brakeProperties.GetColor(BaseColor);
                    break;
                }
        }

        internal static void ConfigureClubPaint(Renderer renderer, Mesh mesh, VehicleFamilyId family)
        {
            Bounds bounds = mesh.bounds;
            // Roof and wing art reads from above. Door and tailgate panels read from their outward faces.
            int projection = mesh.name switch
            {
                "Body" or "Body_TruckBedLeft" or "Body_TruckBedRight" => 1,
                "Body_TruckTailgate" or "Body_TouringSpoiler" or "Body_DriftWing" => 2,
                _ => 0
            };
            float centerX = projection == 1 ? bounds.center.z : bounds.center.x;
            float centerY = projection == 0 ? bounds.center.z : bounds.center.y;
            float width = projection == 1 ? bounds.size.z : bounds.size.x;
            float height = projection == 0 ? bounds.size.z : bounds.size.y;
            Color accent = family switch
            {
                VehicleFamilyId.Buggy => new(.69f, .78f, .24f),
                VehicleFamilyId.RcTruck => new(.29f, .72f, .79f),
                VehicleFamilyId.Drift => new(.97f, .42f, .58f),
                _ => new(1f, .64f, .23f)
            };
            MaterialPropertyBlock properties = new();
            renderer.GetPropertyBlock(properties);
            properties.SetVector(VisualStyleController.ClubPaintId, new Vector4((int)family, projection, 0f, 1f));
            properties.SetVector(ClubPanel, new Vector4(centerX, centerY,
                1f / Mathf.Max(.01f, width), 1f / Mathf.Max(.01f, height)));
            properties.SetColor(ClubAccent, accent);
            renderer.SetPropertyBlock(properties);
        }

        public void BindRaceWear(RaceManager raceManager, RacerState racerState)
        {
            if (race != null) race.RaceStateChanged -= OnRaceStateChanged;
            race = raceManager;
            racer = racerState;
            if (race != null) race.RaceStateChanged += OnRaceStateChanged;
            ResetRaceWear();
        }

        public void SetMotionLevel(PresentationResponseLevel level) => motionLevel = level;

        internal void SetBodyResponseOwner(VehiclePresentationResponseOwner owner) => bodyResponseOwner = owner;

        internal float ChassisTravelScale => FamilyId switch
        {
            VehicleFamilyId.RcTruck => 1.15f,
            VehicleFamilyId.Buggy => 1.08f,
            VehicleFamilyId.Drift => .7f,
            _ => 1f
        };

        private float MotionScale => motionLevel switch
        {
            PresentationResponseLevel.Off => 0f,
            PresentationResponseLevel.Reduced => .45f,
            _ => 1f
        };

        internal void BindProxyWheels(Transform[] wheelVisuals, float radius)
        {
            proxyWheels = wheelVisuals;
            SetProxyTireRadius(radius);
        }

        internal void SetProxyTireRadius(float radius) => tireRadius = radius;

        public void SetRemoteWheelMotion(float forwardMetersPerSecond, float yawRadiansPerSecond)
        {
            if (proxyWheels == null) return;
            targetForwardSpeed = forwardMetersPerSecond;
            targetYaw = yawRadiansPerSecond;
        }

        public void SetRemoteMechanicalState(float rpm, bool supported, Vector3 contact, Vector3 normal,
            float landing, bool reset)
        {
            if (reset) ResetMechanicalMotion();
            remoteRpm = rpm;
            hasSupport = supported;
            supportPoint = contact;
            supportNormal = normal;
            if (landing > 0f) landingDip = .025f + .055f * landing;
        }

        public void ResetRaceWear()
        {
            bool wasVisible = shownDust > 0f || shownScuffs != Vector4.zero;
            dust = 0f;
            scuffs = Vector4.zero;
            dustColor = NeutralDust;
            previousRemoteRaceTime = 0f;
            lastWearSample = Time.time;
            if (wasVisible) PublishWear();
        }

        /// <summary>Uses the visible track surface resolved at the accepted snapshot position.</summary>
        public void SampleRemoteWear(float raceElapsed, float speedKph, bool tireScrub,
            TrackSurfaceKind surface = TrackSurfaceKind.Unclassified, bool supported = true)
        {
            if (!isActiveAndEnabled || controller != null) return;
            float seconds = Mathf.Clamp(raceElapsed - previousRemoteRaceTime, 0f, .25f);
            previousRemoteRaceTime = raceElapsed;
            if (supported) AccumulateSurfaceDust(speedKph, tireScrub, surface, seconds);
        }

        public void AddScuff(Vector3 point, float amount)
        {
            if (!isActiveAndEnabled || controller != null && !IsSimulatedRacing) return;
            Vector3 local = transform.InverseTransformPoint(point);
            if (Mathf.Abs(local.x) > Mathf.Abs(local.z) * .7f)
            {
                if (local.x < 0f) scuffs.x = Mathf.Clamp01(scuffs.x + amount);
                else scuffs.y = Mathf.Clamp01(scuffs.y + amount);
            }
            else if (local.z > 0f) scuffs.z = Mathf.Clamp01(scuffs.z + amount);
            else scuffs.w = Mathf.Clamp01(scuffs.w + amount);
        }

        private void LateUpdate()
        {
            if (presentationPivot == null) return;
            if (brakeLamp != null && controller != null)
                SetBrakeLamp(Time.timeScale > 0f && controller.AppliedBrakeFraction >= .2f);

            float now = Time.time;
            if (IsSimulatedRacing && now - lastWearSample >= WearInterval)
            {
                SampleWheelDust(Mathf.Min(.25f, now - lastWearSample));
                lastWearSample = now;
            }

            if (dust - shownDust >= WearStep || (scuffs - shownScuffs).sqrMagnitude >= WearStep * WearStep)
                PublishWear();
            if (proxyWheels != null) AnimateProxyWheels();
            UpdateMechanicalPresentation(now);
        }

        private void AnimateProxyWheels()
        {
            float delta = Mathf.Min(Time.unscaledDeltaTime, .05f);
            float blend = 1f - Mathf.Exp(-14f * delta);
            wheelSpeed = Mathf.Lerp(wheelSpeed, targetForwardSpeed, blend);
            wheelYaw = Mathf.Lerp(wheelYaw, targetYaw, blend);
            float wheelbase = proxyWheels[1].localPosition.z - proxyWheels[0].localPosition.z;
            float turnSpeed = Mathf.Abs(wheelSpeed) >= .8f ? wheelYaw * wheelbase : 0f;
            float degreesPerMeter = Mathf.Rad2Deg / Mathf.Max(.01f, tireRadius * ModelScale);
            for (int i = 0; i < proxyWheels.Length; i++)
            {
                Transform wheel = proxyWheels[i];
                float forward = wheelSpeed - (turnSpeed == 0f ? 0f : wheelYaw * wheel.localPosition.x);
                float steer = wheel.localPosition.z <= 0f || turnSpeed == 0f ? 0f : Mathf.Clamp(
                    Mathf.Atan(turnSpeed / (Mathf.Max(.3f, Mathf.Abs(forward)) * Mathf.Sign(wheelSpeed))) * Mathf.Rad2Deg,
                    -30f, 30f);
                float rollingSpeed = forward / Mathf.Cos(steer * Mathf.Deg2Rad);
                proxyWheelRoll[i] = Mathf.Repeat(proxyWheelRoll[i] + rollingSpeed * delta * degreesPerMeter, 360f);
                wheel.localRotation = Quaternion.Euler(0f, steer, 0f) *
                    Quaternion.AngleAxis(proxyWheelRoll[i], Vector3.right);
            }
        }

        private void UpdateMechanicalPresentation(float now)
        {
            float steer, forward, rpm, load, slip;
            float delta;
            if (controller != null)
            {
                if (now >= nextSupportSample)
                {
                    nextSupportSample = now + .05f;
                    hasSupport = controller.TryGetPresentationGround(out supportPoint, out supportNormal);
                }
                bool driving = IsSimulatedRacing;
                steer = driving ? controller.SteerInput : 0f;
                forward = driving ? controller.SignedLongitudinalSpeed : 0f;
                rpm = driving ? controller.EngineRpm : 0f;
                load = driving ? Mathf.Abs(controller.ThrottleInput) * .55f - controller.AppliedBrakeFraction : 0f;
                slip = driving && controller.HasTireScrub ? 1f : 0f;
                delta = Mathf.Min(Time.deltaTime, .05f);
                UpdateSimulatedLanding(driving, delta);
            }
            else
            {
                steer = Mathf.Clamp(wheelYaw * .45f, -1f, 1f);
                forward = wheelSpeed;
                rpm = remoteRpm;
                load = Mathf.Clamp((targetForwardSpeed - wheelSpeed) * Mathf.Sign(wheelSpeed) * .25f, -1f, 1f);
                slip = 0f;
                delta = Mathf.Min(Time.unscaledDeltaTime, .05f);
            }

            float motion = MotionScale;
            float speed = Mathf.InverseLerp(0f, 18f, Mathf.Abs(forward));
            if (bodyResponseOwner == null || !bodyResponseOwner.isActiveAndEnabled)
            {
                float blend = 1f - Mathf.Exp(-10f * delta);
                bodyPitch = Mathf.Lerp(bodyPitch, -load * 2.4f, blend);
                bodyRoll = Mathf.Lerp(bodyRoll, -steer * (2f + 4f * speed), blend);
                float travel = motion * ChassisTravelScale;
                presentationPivot.localRotation = Quaternion.Euler(bodyPitch * travel, 0f, bodyRoll * travel);
                presentationPivot.localPosition = Vector3.down * (landingDip * travel);
            }
            mechanicalDetails?.UpdateMotion(delta, motion, forward, steer, slip, rpm, landingDip, ModelScale);
            landingDip *= Mathf.Exp(-14f * delta);
            if (hasSupport && sourceRenderers.Length > 0 && sourceRenderers[0] != null && !sourceRenderers[0].forceRenderingOff)
                VehicleContactShadow.Draw(transform, supportPoint, supportNormal, ModelScale, ref shadowProperties);
        }

        private void UpdateSimulatedLanding(bool driving, float delta)
        {
            if (!driving || simulatedBody == null)
            {
                airTime = fallingSpeed = landingDip = 0f;
                return;
            }
            if (controller.GroundedWheelCount == 0)
            {
                airTime += delta;
                fallingSpeed = Mathf.Max(fallingSpeed, -simulatedBody.linearVelocity.y);
                return;
            }
            if (airTime >= .085f && fallingSpeed > 1.8f)
                landingDip = Mathf.Lerp(.035f, .09f, Mathf.InverseLerp(1.8f, 8f, fallingSpeed));
            airTime = fallingSpeed = 0f;
        }

        private void SampleWheelDust(float seconds)
        {
            if (controller == null || controller.CurrentSpeed < 8f ||
                !controller.TryGetRearTireContact(out WheelHit hit)) return;

            TrackSurfaceMarker.TryResolve(hit.collider, out TrackSurfaceKind surface);
            AccumulateSurfaceDust(controller.CurrentSpeed, controller.HasTireScrub, surface, seconds);
        }

        private void AccumulateSurfaceDust(float speed, bool scrubbing, TrackSurfaceKind surface, float seconds)
        {
            (Color color, float rate) = surface switch
            {
                TrackSurfaceKind.WorkbenchWood => (new Color(.60f, .42f, .27f), .026f),
                TrackSurfaceKind.Cardboard => (new Color(.66f, .48f, .28f), .034f),
                TrackSurfaceKind.Foam => (new Color(.68f, .62f, .49f), .026f),
                TrackSurfaceKind.Rubber => (new Color(.29f, .27f, .25f), .015f),
                TrackSurfaceKind.CuttingMat => (new Color(.40f, .45f, .35f), .010f),
                TrackSurfaceKind.Metal => (new Color(.50f, .52f, .53f), .008f),
                _ => (NeutralDust, .015f)
            };
            AccumulateDust(speed, scrubbing, color, rate, seconds);
        }

        private void AccumulateDust(float speed, bool scrubbing, Color color, float rate, float seconds)
        {
            float added = Mathf.Min(1f - dust, rate * seconds * Mathf.InverseLerp(8f, 84f, speed) *
                (scrubbing ? 1.65f : 1f));
            if (added <= 0f) return;
            dust += added;
            dustColor = Color.Lerp(dustColor, color, added / dust);
        }

        private void PublishWear()
        {
            Color pigment = dustColor;
            pigment.a = dust;
            foreach (Renderer renderer in colorableBodyRenderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(wearProperties);
                wearProperties.SetColor(ClubDust, pigment);
                wearProperties.SetVector(ClubScuffs, scuffs);
                renderer.SetPropertyBlock(wearProperties);
            }
            shownDust = dust;
            shownScuffs = scuffs;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsSimulatedRacing || collision.contactCount == 0) return;
            ContactPoint contact = collision.GetContact(0);
            if (Mathf.Abs(Vector3.Dot(contact.normal, transform.up)) > .65f) return;
            float amount = Mathf.InverseLerp(1.5f, 9f, collision.relativeVelocity.magnitude) * .45f;
            if (amount > .02f) AddScuff(contact.point, amount);
        }

        private void OnRaceStateChanged(RaceManager.RaceState state)
        {
            if (state == RaceManager.RaceState.Idle || state == RaceManager.RaceState.Countdown) ResetRaceWear();
            else if (state == RaceManager.RaceState.Racing) lastWearSample = Time.time;
        }

        private void OnWallGrind(Vector3 point, Vector3 _) => AddScuff(point, .045f);

        private void OnDisable()
        {
            SetBrakeLamp(false);
            ResetRaceWear();
            ResetMechanicalMotion();
        }

        internal void ResetMechanicalMotion()
        {
            remoteRpm = bodyPitch = bodyRoll = landingDip = airTime = fallingSpeed = 0f;
            hasSupport = false;
            nextSupportSample = 0f;
            mechanicalDetails?.Reset();
            if (presentationPivot != null && bodyResponseOwner == null)
                presentationPivot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (proxyWheels == null) return;
            targetForwardSpeed = targetYaw = wheelSpeed = wheelYaw = 0f;
            Array.Clear(proxyWheelRoll, 0, proxyWheelRoll.Length);
            foreach (Transform wheel in proxyWheels)
                if (wheel != null) wheel.localRotation = Quaternion.identity;
        }

        private void OnDestroy()
        {
            if (race != null) race.RaceStateChanged -= OnRaceStateChanged;
            if (controller != null) controller.WallGrindObserved -= OnWallGrind;
            mechanicalDetails?.Dispose();
        }

        private void SetBrakeLamp(bool lit)
        {
            if (brakeLamp == null || lit == braking) return;
            braking = lit;
            brakeLamp.GetPropertyBlock(brakeProperties);
            brakeProperties.SetColor(BaseColor, lit ? BrakeLens : brakeRestColor);
            brakeProperties.SetColor(EmissionColor, lit ? BrakeGlow : Color.black);
            brakeLamp.SetPropertyBlock(brakeProperties);
        }

        private static Renderer[] CopyAndValidate(IReadOnlyList<Renderer> renderers, string parameterName)
        {
            Renderer[] copy = new Renderer[renderers.Count];
            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    throw new ArgumentException("Vehicle family renderer collections cannot contain null.", parameterName);
                if (Array.IndexOf(copy, renderer, 0, i) >= 0)
                    throw new ArgumentException("Vehicle family renderer collections cannot contain duplicates.", parameterName);
                copy[i] = renderer;
            }
            return copy;
        }
    }
}
