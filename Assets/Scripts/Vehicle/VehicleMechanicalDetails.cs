using System;
using Presentation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Vehicle
{
    /// <summary>Owns the small moving hardware meshes attached to a family silhouette.</summary>
    internal sealed class VehicleMechanicalDetails : IDisposable
    {
        private MeshFilter whip;
        private Mesh originalWhip, flexibleWhip;
        private Vector3[] restVertices, bentVertices;
        private Vector3 whipBase;
        private float whipHeight, previousDip;
        private Vector2 bend, bendVelocity, displayedBend;
        private MeshFilter springs;
        private Mesh originalSprings, movingSprings;
        private Vector3[] restSprings, compressedSprings;
        private float[] springWeights;
        private byte[] springCorners;
        private readonly WheelCollider[] springWheels = new WheelCollider[4];
        private readonly float[] springTravel = new float[4];
        private float nextSpringSample;
        private Transform fan;
        private Vector3 fanPosition, fanCenter;
        private Quaternion fanRotation;
        private float fanAngle, fanSpeed;

        internal static VehicleMechanicalDetails Bind(Renderer[] renderers, VehicleController controller)
        {
            VehicleMechanicalDetails details = null;
            foreach (Renderer renderer in renderers)
            {
                if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                Mesh mesh = filter.sharedMesh;
                switch (mesh.name)
                {
                    case "Detail_ReceiverWhip" when mesh.isReadable:
                        details ??= new VehicleMechanicalDetails();
                        details.BindWhip(filter);
                        break;
                    case "Detail_BuggyShockSprings" when mesh.isReadable:
                        details ??= new VehicleMechanicalDetails();
                        details.BindSprings(filter, controller);
                        break;
                    case "Detail_CoolingFanRotor":
                        details ??= new VehicleMechanicalDetails();
                        details.fan = filter.transform;
                        details.fanPosition = filter.transform.localPosition;
                        details.fanRotation = filter.transform.localRotation;
                        details.fanCenter = Vector3.Scale(new Vector3(0f, .382f, -.575f), filter.transform.localScale);
                        break;
                }
            }
            return details;
        }

        private void BindWhip(MeshFilter filter)
        {
            whip = filter;
            originalWhip = filter.sharedMesh;
            restVertices = originalWhip.vertices;
            bentVertices = new Vector3[restVertices.Length];
            whipBase = new Vector3(.185f, .268f, -.27f);
            whipHeight = Mathf.Max(.01f, originalWhip.bounds.max.y - whipBase.y);
            flexibleWhip = BindMovingMesh(whip, .25f);
        }

        private void BindSprings(MeshFilter filter, VehicleController controller)
        {
            springs = filter;
            originalSprings = filter.sharedMesh;
            restSprings = originalSprings.vertices;
            compressedSprings = new Vector3[restSprings.Length];
            springWeights = new float[restSprings.Length];
            springCorners = new byte[restSprings.Length];
            movingSprings = BindMovingMesh(springs, .20f);
            for (int i = 0; i < restSprings.Length; i++)
            {
                Vector3 vertex = restSprings[i];
                springCorners[i] = (byte)Corner(vertex);
                springWeights[i] = Mathf.InverseLerp(.225f, -.105f, vertex.y);
            }
            if (controller == null) return;
            foreach (WheelCollider wheel in controller.GetComponentsInChildren<WheelCollider>())
                springWheels[Corner(controller.transform.InverseTransformPoint(wheel.transform.position))] = wheel;
        }

        private static int Corner(Vector3 position) => (position.x >= 0f ? 1 : 0) + (position.z >= 0f ? 2 : 0);

        private static Mesh BindMovingMesh(MeshFilter filter, float boundsPadding)
        {
            Mesh source = filter.sharedMesh;
            Mesh moving = UnityEngine.Object.Instantiate(source);
            moving.name = source.name;
            moving.hideFlags = HideFlags.DontSave;
            moving.MarkDynamic();
            Bounds bounds = moving.bounds;
            bounds.Expand(boundsPadding);
            moving.bounds = bounds;
            VisualStyleController.SetImportedMesh(filter, moving);
            return moving;
        }

        internal void UpdateMotion(float delta, float motion, float forward, float steer, float slip,
            float rpm, float landingDip, float modelScale)
        {
            if (movingSprings != null && Time.unscaledTime >= nextSpringSample)
            {
                nextSpringSample = Time.unscaledTime + .033f;
                SampleSprings(landingDip * motion / modelScale);
            }

            if (flexibleWhip != null && delta > 0f)
            {
                float speed = Mathf.Clamp(forward / 20f, -1f, 1f);
                Vector2 target = new(-18f * speed, -15f * steer * Mathf.Abs(speed));
                target *= motion;
                if (landingDip > previousDip + .02f) bendVelocity.x += 280f * motion;
                previousDip = landingDip;

                // Substeps keep the damped spring stable through uneven frame pacing.
                int steps = Mathf.CeilToInt(delta / .0125f);
                float step = delta / steps;
                for (int i = 0; i < steps; i++)
                {
                    bendVelocity += ((target - bend) * 420f - bendVelocity * (19f + 5f * slip)) * step;
                    bend += bendVelocity * step;
                }
                if (motion <= 0f) bend = bendVelocity = Vector2.zero;
                if ((bend - displayedBend).sqrMagnitude > .0225f || motion <= 0f && displayedBend != Vector2.zero)
                    ApplyWhipBend(bend);
            }

            if (fan == null) return;
            float targetFanSpeed = rpm > 0f ? Mathf.Lerp(220f, 890f, Mathf.InverseLerp(
                ArcadeEngineTachometer.IdleRpm, ArcadeEngineTachometer.RedlineRpm, rpm)) * motion : 0f;
            fanSpeed = motion > 0f ? Mathf.MoveTowards(fanSpeed, targetFanSpeed, 1400f * delta) : 0f;
            if (fanSpeed <= 0f) return;
            fanAngle = Mathf.Repeat(fanAngle + fanSpeed * delta, 360f);
            ApplyFanRotation();
        }

        private void ApplyWhipBend(Vector2 angle)
        {
            for (int i = 0; i < bentVertices.Length; i++)
            {
                Vector3 offset = restVertices[i] - whipBase;
                float weight = Mathf.Clamp01(offset.y / whipHeight);
                bentVertices[i] = whipBase + Quaternion.Euler(angle.x * weight, 0f, angle.y * weight) * offset;
            }
            displayedBend = angle;
            flexibleWhip.SetVertices(bentVertices, 0, bentVertices.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        private void SampleSprings(float proxyCompression)
        {
            bool changed = false;
            for (int i = 0; i < springWheels.Length; i++)
            {
                WheelCollider wheel = springWheels[i];
                float travel = proxyCompression;
                if (wheel != null)
                {
                    wheel.GetWorldPose(out Vector3 center, out _);
                    travel = (wheel.transform.InverseTransformPoint(center) - wheel.center).y + .5f * wheel.suspensionDistance;
                }
                travel = Mathf.Clamp(travel, -.09f, .075f);
                if (Mathf.Abs(travel - springTravel[i]) < .003f) continue;
                springTravel[i] = travel;
                changed = true;
            }
            if (changed) ApplySpringTravel();
        }

        private void ApplySpringTravel()
        {
            for (int i = 0; i < restSprings.Length; i++)
                compressedSprings[i] = restSprings[i] + Vector3.up * (springWeights[i] * springTravel[springCorners[i]]);
            movingSprings.SetVertices(compressedSprings, 0, compressedSprings.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        private void ApplyFanRotation()
        {
            Quaternion rotation = fanRotation * Quaternion.AngleAxis(fanAngle, Vector3.up);
            fan.SetLocalPositionAndRotation(fanPosition + fanRotation * fanCenter - rotation * fanCenter, rotation);
        }

        internal void Reset()
        {
            bend = bendVelocity = Vector2.zero;
            fanAngle = fanSpeed = previousDip = 0f;
            if (flexibleWhip != null) ApplyWhipBend(Vector2.zero);
            if (fan != null) ApplyFanRotation();
            if (movingSprings != null)
            {
                Array.Clear(springTravel, 0, springTravel.Length);
                nextSpringSample = 0f;
                ApplySpringTravel();
            }
        }

        public void Dispose()
        {
            RestoreMesh(whip, flexibleWhip, originalWhip);
            RestoreMesh(springs, movingSprings, originalSprings);
        }

        private static void RestoreMesh(MeshFilter source, Mesh moving, Mesh original)
        {
            if (moving == null) return;
            if (source != null)
                foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh == moving) filter.sharedMesh = original;
            PrototypeVehicleFactory.DestroyGeneratedObject(moving);
        }
    }
}
