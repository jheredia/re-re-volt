using System;
using System.Collections.Generic;
using Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Vehicle
{
    /// <summary>Read-only track queries for cameras and feedback on a non-simulating peer.</summary>
    public sealed class CameraObstacleMap : IDisposable
    {
        internal static readonly int CameraClearanceMask = LayerMask.GetMask("CameraClearance");
        private readonly Obstacle[] obstacles;
        private readonly Scene meshScene;
        private readonly PhysicsScene meshPhysics;
        private readonly Dictionary<Collider, TrackSurfaceKind> meshSurfaces;
        private bool disposed;

        private readonly struct Obstacle
        {
            internal readonly Matrix4x4 WorldToLocal;
            internal readonly Vector3 Center, Extents, LocalRadius, WorldMin, WorldMax;
            internal readonly int Layer;
            internal readonly TrackSurfaceKind Surface;

            internal Obstacle(BoxCollider source)
            {
                Transform transform = source.transform;
                Layer = source.gameObject.layer;
                Surface = SurfaceOf(source);
                WorldToLocal = transform.worldToLocalMatrix;
                Center = source.center;
                Extents = source.size * .5f;
                LocalRadius = new Vector3(RowMagnitude(WorldToLocal, 0), RowMagnitude(WorldToLocal, 1),
                    RowMagnitude(WorldToLocal, 2));

                Matrix4x4 localToWorld = transform.localToWorldMatrix;
                Vector3 worldCenter = localToWorld.MultiplyPoint3x4(Center);
                Vector3 worldExtents = new(ExtentOnAxis(localToWorld, 0, Extents),
                    ExtentOnAxis(localToWorld, 1, Extents), ExtentOnAxis(localToWorld, 2, Extents));
                WorldMin = worldCenter - worldExtents;
                WorldMax = worldCenter + worldExtents;
            }

            private static float RowMagnitude(Matrix4x4 matrix, int row) =>
                new Vector3(matrix[row, 0], matrix[row, 1], matrix[row, 2]).magnitude;

            private static float ExtentOnAxis(Matrix4x4 matrix, int row, Vector3 extent) =>
                Mathf.Abs(matrix[row, 0]) * extent.x + Mathf.Abs(matrix[row, 1]) * extent.y +
                Mathf.Abs(matrix[row, 2]) * extent.z;
        }

        private CameraObstacleMap(Obstacle[] obstacles, Scene meshScene, Dictionary<Collider, TrackSurfaceKind> meshSurfaces)
        {
            this.obstacles = obstacles;
            this.meshScene = meshScene;
            this.meshSurfaces = meshSurfaces;
            if (meshScene.IsValid()) meshPhysics = meshScene.GetPhysicsScene();
        }

        public static CameraObstacleMap Capture(Transform track)
        {
            BoxCollider[] boxes = track.GetComponentsInChildren<BoxCollider>(true);
            var captured = new List<Obstacle>(boxes.Length);
            foreach (BoxCollider box in boxes)
            {
                // A preloaded scene has an inactive track root during binding.
                bool cameraClearance = (CameraClearanceMask & (1 << box.gameObject.layer)) != 0;
                if (!box.enabled || (box.isTrigger && !cameraClearance) || box.attachedRigidbody != null ||
                    !ActiveBelowRoot(box.transform, track)) continue;
                captured.Add(new Obstacle(box));
            }
            Scene meshScene = default;
            var meshSurfaces = new Dictionary<Collider, TrackSurfaceKind>();
            try
            {
                foreach (MeshCollider mesh in track.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (!mesh.enabled || mesh.isTrigger || mesh.attachedRigidbody != null || mesh.sharedMesh == null ||
                        !ActiveBelowRoot(mesh.transform, track)) continue;
                    if (!meshScene.IsValid())
                        meshScene = SceneManager.CreateScene("RC Camera Query " + track.GetEntityId(),
                            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                    // The camera scene is never simulated. These meshes cannot collide with any racer.
                    GameObject copy = new GameObject("Static Track Mesh");
                    SceneManager.MoveGameObjectToScene(copy, meshScene);
                    copy.layer = mesh.gameObject.layer;
                    copy.transform.SetPositionAndRotation(mesh.transform.position, mesh.transform.rotation);
                    copy.transform.localScale = mesh.transform.lossyScale;
                    MeshCollider collider = copy.AddComponent<MeshCollider>();
                    collider.cookingOptions = mesh.cookingOptions;
                    collider.convex = mesh.convex;
                    collider.sharedMesh = mesh.sharedMesh;
                    meshSurfaces.Add(collider, SurfaceOf(mesh));
                }
                if (meshScene.IsValid()) Physics.SyncTransforms();
                return new CameraObstacleMap(captured.ToArray(), meshScene, meshSurfaces);
            }
            catch
            {
                if (meshScene.IsValid()) SceneManager.UnloadSceneAsync(meshScene);
                throw;
            }
        }

        private static bool ActiveBelowRoot(Transform part, Transform root)
        {
            for (; part != root; part = part.parent)
                if (!part.gameObject.activeSelf) return false;
            return true;
        }

        private static TrackSurfaceKind SurfaceOf(Collider source) =>
            source.GetComponentInParent<TrackSurfaceMarker>(true)?.Kind ?? TrackSurfaceKind.Unclassified;

        internal float GetClearDistance(Vector3 origin, Vector3 direction, float distance, float clearance, float padding) =>
            GetHitDistance(origin, direction, distance, clearance, ~0, padding, out _);

        public bool TryGetRoadContact(Vector3 position, int roadMask, out Vector3 contact, out TrackSurfaceKind surface)
            => TryGetRoadContact(position, roadMask, out contact, out surface, out _);

        public bool TryGetRoadContact(Vector3 position, int roadMask, out Vector3 contact, out TrackSurfaceKind surface,
            out Vector3 normal)
        {
            Vector3 origin = position + Vector3.up * .18f;
            const float reach = .82f;
            float distance = GetHitDistance(origin, Vector3.down, reach, 0f, roadMask, 0f, out surface, out normal);
            contact = origin + Vector3.down * distance;
            return distance < reach;
        }

        public bool HasNearbyBarrier(Vector3 origin, Vector3 direction, int roadMask) =>
            GetHitDistance(origin, direction, .95f, .14f, ~(roadMask | CameraClearanceMask), 0f, out _) < .95f;

        private float GetHitDistance(Vector3 origin, Vector3 direction, float distance, float clearance,
            int layerMask, float buffer, out TrackSurfaceKind surface)
            => GetHitDistance(origin, direction, distance, clearance, layerMask, buffer, out surface, out _, false);

        private float GetHitDistance(Vector3 origin, Vector3 direction, float distance, float clearance,
            int layerMask, float buffer, out TrackSurfaceKind surface, out Vector3 normal, bool sampleNormal = true)
        {
            surface = TrackSurfaceKind.Unclassified;
            normal = Vector3.up;
            if (disposed) return distance;
            Vector3 end = origin + direction * distance;
            Vector3 padding = Vector3.one * clearance;
            Vector3 queryMin = Vector3.Min(origin, end) - padding;
            Vector3 queryMax = Vector3.Max(origin, end) + padding;
            float clear = distance;

            foreach (Obstacle obstacle in obstacles)
            {
                if ((layerMask & (1 << obstacle.Layer)) == 0 ||
                    obstacle.WorldMin.x > queryMax.x || obstacle.WorldMax.x < queryMin.x ||
                    obstacle.WorldMin.y > queryMax.y || obstacle.WorldMax.y < queryMin.y ||
                    obstacle.WorldMin.z > queryMax.z || obstacle.WorldMax.z < queryMin.z) continue;
                Vector3 localOrigin = obstacle.WorldToLocal.MultiplyPoint3x4(origin) - obstacle.Center;
                Vector3 localDirection = obstacle.WorldToLocal.MultiplyVector(direction);
                Vector3 extents = obstacle.Extents + obstacle.LocalRadius * clearance;
                float entry = 0f, exit = clear;
                if (ClipAxis(localOrigin.x, localDirection.x, extents.x, ref entry, ref exit) &&
                    ClipAxis(localOrigin.y, localDirection.y, extents.y, ref entry, ref exit) &&
                    ClipAxis(localOrigin.z, localDirection.z, extents.z, ref entry, ref exit) && entry > .001f)
                {
                    clear = Mathf.Min(clear, Mathf.Max(.04f, entry - buffer));
                    surface = obstacle.Surface;
                    if (sampleNormal)
                    {
                        Vector3 contact = localOrigin + entry * localDirection;
                        float x = Mathf.Abs(extents.x - Mathf.Abs(contact.x));
                        float y = Mathf.Abs(extents.y - Mathf.Abs(contact.y));
                        float z = Mathf.Abs(extents.z - Mathf.Abs(contact.z));
                        Vector3 face = y <= x && y <= z ? Vector3.up * Mathf.Sign(contact.y) :
                            x <= z ? Vector3.right * Mathf.Sign(contact.x) : Vector3.forward * Mathf.Sign(contact.z);
                        normal = obstacle.WorldToLocal.transpose.MultiplyVector(face).normalized;
                    }
                }
            }

            if (meshPhysics.IsValid())
            {
                RaycastHit hit;
                bool blocked = clearance > 0f
                    ? meshPhysics.SphereCast(origin, clearance, direction, out hit, clear, layerMask, QueryTriggerInteraction.Ignore)
                    : meshPhysics.Raycast(origin, direction, out hit, clear, layerMask, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    clear = Mathf.Min(clear, Mathf.Max(.04f, hit.distance - buffer));
                    meshSurfaces.TryGetValue(hit.collider, out surface);
                    normal = hit.normal;
                }
            }
            return clear;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (meshScene.IsValid() && meshScene.isLoaded) SceneManager.UnloadSceneAsync(meshScene);
        }

        private static bool ClipAxis(float origin, float direction, float extent, ref float entry, ref float exit)
        {
            if (Mathf.Abs(direction) < .00001f) return Mathf.Abs(origin) <= extent;
            float first = (-extent - origin) / direction;
            float second = (extent - origin) / direction;
            entry = Mathf.Max(entry, Mathf.Min(first, second));
            exit = Mathf.Min(exit, Mathf.Max(first, second));
            return entry <= exit;
        }
    }
}
