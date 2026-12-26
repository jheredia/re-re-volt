using System;
using System.Collections.Generic;
using AI;
using Core;
using UnityEngine;
using UnityEngine.Rendering;
using Vehicle;

namespace Presentation
{
    /// <summary>Reads race geometry for the in-game debug view without participating in simulation.</summary>
    public sealed class RaceDebugGeometry : MonoBehaviour
    {
        private static readonly Color32 Hitbox = new(81, 229, 255, 255);
        private static readonly Color32 BakedLine = new(159, 252, 100, 200);
        private static readonly Color32 AiTarget = new(208, 255, 104, 255);
        private static readonly Color32 Gate = new(255, 208, 90, 255);
        private static readonly Color32 Recovery = new(244, 161, 255, 255);
        private static readonly int[] BoxEdges =
        {
            0,1, 2,3, 4,5, 6,7, 0,2, 1,3, 4,6, 5,7, 0,4, 1,5, 2,6, 3,7
        };

        private const float RefreshSeconds = .5f;
        private readonly List<VehicleShapes> vehicles = new(LocalPlayerRules.MaximumPlayers);
        private AIDriverController[] drivers = Array.Empty<AIDriverController>();
        private LineMesh trackLines;
        private LineMesh vehicleLines;
        private Material material;
        private double nextRefresh;

        private struct VehicleShapes
        {
            internal VehicleController Vehicle;
            internal BoxCollider Chassis;
            internal WheelCollider[] Wheels;
        }

        public void Initialize(Shader shader)
        {
            material = new Material(shader) { name = "Playtest debug lines", hideFlags = HideFlags.DontSave };
            trackLines = new LineMesh("Track Debug Lines", transform, material);
            vehicleLines = new LineMesh("Vehicle Debug Lines", transform, material);
        }

        private void OnEnable()
        {
            nextRefresh = 0d;
            trackLines?.SetVisible(true);
            vehicleLines?.SetVisible(true);
        }

        private void OnDisable()
        {
            trackLines?.SetVisible(false);
            vehicleLines?.SetVisible(false);
        }

        private void LateUpdate()
        {
            if (trackLines == null) return;
            double now = Time.unscaledTimeAsDouble;
            if (now >= nextRefresh)
            {
                nextRefresh = now + RefreshSeconds;
                RefreshTrackAndRoster();
            }

            vehicleLines.Clear();
            foreach (VehicleShapes shapes in vehicles)
            {
                if (shapes.Vehicle == null || !shapes.Vehicle.isActiveAndEnabled) continue;
                if (shapes.Chassis != null && shapes.Chassis.enabled)
                    DrawBox(vehicleLines, shapes.Chassis, Hitbox);
                foreach (WheelCollider wheel in shapes.Wheels)
                    if (wheel != null && wheel.enabled) DrawWheel(wheel);
            }

            foreach (AIDriverController driver in drivers)
            {
                if (driver == null || !driver.isActiveAndEnabled ||
                    !driver.LastGuidanceTarget.HasValue) continue;
                Vector3 point = driver.LastGuidanceTarget.Value + Vector3.up * .13f;
                vehicleLines.Add(driver.transform.position + Vector3.up * .26f, point, AiTarget);
                DrawPoint(vehicleLines, point, .16f, AiTarget);
            }
            vehicleLines.Upload();
        }

        private void RefreshTrackAndRoster()
        {
            vehicles.Clear();
            foreach (VehicleController car in FindObjectsByType<VehicleController>(FindObjectsInactive.Exclude))
                if (car.isActiveAndEnabled && car.IsConfigured)
                    vehicles.Add(new VehicleShapes
                    {
                        Vehicle = car, Chassis = car.GetComponent<BoxCollider>(),
                        Wheels = car.GetComponentsInChildren<WheelCollider>()
                    });
            drivers = FindObjectsByType<AIDriverController>(FindObjectsInactive.Exclude);

            trackLines.Clear();
            foreach (RaceCheckpoint checkpoint in FindObjectsByType<RaceCheckpoint>(FindObjectsInactive.Exclude))
            {
                if (!checkpoint.isActiveAndEnabled) continue;
                if (checkpoint.TryGetComponent(out BoxCollider trigger))
                    DrawBox(trackLines, trigger, Gate);
                Pose recovery = checkpoint.RecoveryPose;
                Vector3 position = recovery.position + Vector3.up * .12f;
                DrawPoint(trackLines, position, .18f, Recovery);
                trackLines.Add(position, position + recovery.forward * .8f, Recovery);

                if (!checkpoint.TryGetComponent(out AIBakedRacingLine line)) continue;
                for (int i = 1; i < line.Count; i++)
                    trackLines.Add(line.Point(i - 1) + Vector3.up * .07f,
                        line.Point(i) + Vector3.up * .07f, BakedLine);
            }
            trackLines.Upload();
        }

        private void DrawWheel(WheelCollider wheel)
        {
            wheel.GetWorldPose(out Vector3 hub, out Quaternion rotation);
            Vector3 scale = wheel.transform.lossyScale;
            float radius = wheel.radius * Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            Vector3 up = rotation * Vector3.up * radius;
            Vector3 forward = rotation * Vector3.forward * radius;
            Vector3 previous = hub + up;
            const int segments = 16;
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * (2f * Mathf.PI / segments);
                Vector3 point = hub + up * Mathf.Cos(angle) + forward * Mathf.Sin(angle);
                vehicleLines.Add(previous, point, Hitbox);
                previous = point;
            }
            vehicleLines.Add(wheel.transform.TransformPoint(wheel.center), hub, Hitbox);
        }

        private static void DrawBox(LineMesh lines, BoxCollider box, Color32 color)
        {
            Vector3 half = box.size * .5f;
            for (int i = 0; i < BoxEdges.Length; i += 2)
                lines.Add(Corner(BoxEdges[i]), Corner(BoxEdges[i + 1]), color);

            Vector3 Corner(int corner) => box.transform.TransformPoint(box.center +
                new Vector3((corner & 1) == 0 ? -half.x : half.x,
                    (corner & 2) == 0 ? -half.y : half.y, (corner & 4) == 0 ? -half.z : half.z));
        }

        private static void DrawPoint(LineMesh lines, Vector3 point, float size, Color32 color)
        {
            lines.Add(point - Vector3.right * size, point + Vector3.right * size, color);
            lines.Add(point - Vector3.forward * size, point + Vector3.forward * size, color);
            lines.Add(point, point + Vector3.up * size, color);
        }

        private void OnDestroy()
        {
            trackLines?.Dispose();
            vehicleLines?.Dispose();
            if (material != null) Destroy(material);
        }

        private sealed class LineMesh : IDisposable
        {
            private const int VertexLimit = 60000;
            private readonly List<Vector3> points = new();
            private readonly List<Color32> colors = new();
            private readonly List<int> indices = new();
            private readonly GameObject root;
            private readonly Mesh mesh;
            private Matrix4x4 worldToLocal;

            internal LineMesh(string name, Transform parent, Material material)
            {
                root = new GameObject(name) { hideFlags = HideFlags.DontSave };
                root.transform.SetParent(parent, false);
                mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            internal void Clear()
            {
                points.Clear();
                colors.Clear();
                indices.Clear();
                worldToLocal = root.transform.worldToLocalMatrix;
            }

            internal void Add(Vector3 a, Vector3 b, Color32 color)
            {
                if (points.Count >= VertexLimit) return;
                indices.Add(points.Count);
                indices.Add(points.Count + 1);
                points.Add(worldToLocal.MultiplyPoint3x4(a));
                points.Add(worldToLocal.MultiplyPoint3x4(b));
                colors.Add(color);
                colors.Add(color);
            }

            internal void Upload()
            {
                mesh.Clear();
                if (points.Count == 0) return;
                mesh.SetVertices(points);
                mesh.SetColors(colors);
                mesh.SetIndices(indices, MeshTopology.Lines, 0);
            }

            internal void SetVisible(bool visible)
            {
                if (root != null) root.SetActive(visible);
            }

            public void Dispose()
            {
                if (root != null) Destroy(root);
                Destroy(mesh);
            }
        }
    }
}
