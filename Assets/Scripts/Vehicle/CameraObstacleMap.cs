using System.Collections.Generic;
using UnityEngine;

namespace Vehicle
{
    /// <summary>Static camera geometry copied from authored boxes before a visual track disables its colliders.</summary>
    public sealed class CameraObstacleMap
    {
        private readonly Obstacle[] obstacles;

        private readonly struct Obstacle
        {
            internal readonly Matrix4x4 WorldToLocal;
            internal readonly Vector3 Center, Extents, LocalRadius, WorldMin, WorldMax;

            internal Obstacle(BoxCollider source)
            {
                Transform transform = source.transform;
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

        private CameraObstacleMap(Obstacle[] obstacles) => this.obstacles = obstacles;

        public static CameraObstacleMap Capture(Transform track)
        {
            BoxCollider[] boxes = track.GetComponentsInChildren<BoxCollider>(true);
            var captured = new List<Obstacle>(boxes.Length);
            foreach (BoxCollider box in boxes)
            {
                // A preloaded scene has an inactive track root during binding.
                if (!box.enabled || box.isTrigger || box.attachedRigidbody != null ||
                    !ActiveBelowRoot(box.transform, track)) continue;
                captured.Add(new Obstacle(box));
            }
            return new CameraObstacleMap(captured.ToArray());
        }

        private static bool ActiveBelowRoot(Transform part, Transform root)
        {
            for (; part != root; part = part.parent)
                if (!part.gameObject.activeSelf) return false;
            return true;
        }

        internal float GetClearDistance(Vector3 origin, Vector3 direction, float distance, float clearance)
        {
            Vector3 end = origin + direction * distance;
            Vector3 padding = Vector3.one * clearance;
            Vector3 queryMin = Vector3.Min(origin, end) - padding;
            Vector3 queryMax = Vector3.Max(origin, end) + padding;
            float clear = distance;

            foreach (Obstacle obstacle in obstacles)
            {
                if (obstacle.WorldMin.x > queryMax.x || obstacle.WorldMax.x < queryMin.x ||
                    obstacle.WorldMin.y > queryMax.y || obstacle.WorldMax.y < queryMin.y ||
                    obstacle.WorldMin.z > queryMax.z || obstacle.WorldMax.z < queryMin.z) continue;
                Vector3 localOrigin = obstacle.WorldToLocal.MultiplyPoint3x4(origin) - obstacle.Center;
                Vector3 localDirection = obstacle.WorldToLocal.MultiplyVector(direction);
                Vector3 extents = obstacle.Extents + obstacle.LocalRadius * clearance;
                float entry = 0f, exit = clear;
                if (ClipAxis(localOrigin.x, localDirection.x, extents.x, ref entry, ref exit) &&
                    ClipAxis(localOrigin.y, localDirection.y, extents.y, ref entry, ref exit) &&
                    ClipAxis(localOrigin.z, localDirection.z, extents.z, ref entry, ref exit) && entry > .001f)
                    clear = Mathf.Min(clear, Mathf.Max(.04f, entry - .08f));
            }

            return clear;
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
