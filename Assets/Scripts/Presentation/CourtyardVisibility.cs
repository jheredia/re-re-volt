using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Presentation
{
    /// <summary>
    /// Conservative fallback for additive races where the host scene owns Unity's occlusion data.
    /// Only static scenery belongs here. Never change the availability of gameplay objects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CourtyardVisibility : MonoBehaviour
    {
        [SerializeField] private BoxCollider[] buildings;
        [SerializeField] private MeshRenderer[] scenery;

        private sealed class Cell
        {
            public Bounds Bounds;
            public readonly List<MeshRenderer> Parts = new();
            public bool Hidden;
        }

        private readonly Plane[] frustum = new Plane[6];
        private readonly List<Cell> cells = new();
        private readonly List<Bounds> solids = new();

        private void Start()
        {
            foreach (var building in buildings)
            {
                // Visual-only peers disable colliders. Use the authored, axis-aligned
                // dimensions, which remain valid with a disabled physics component.
                var t = building.transform;
                var size = t.TransformVector(building.size);
                solids.Add(new Bounds(t.TransformPoint(building.center),
                    new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) - Vector3.one * .2f));
            }

            var grid = new Dictionary<Vector3Int, Cell>();
            foreach (var part in scenery)
            {
                var bounds = part.bounds;
                bounds.Expand(.5f); // Wind animation.
                var key = Vector3Int.FloorToInt(bounds.center / 15f);
                if (bounds.size.sqrMagnitude > 400f || !grid.TryGetValue(key, out var cell))
                {
                    cell = new Cell { Bounds = bounds };
                    cells.Add(cell);
                    if (bounds.size.sqrMagnitude <= 400f) grid.Add(key, cell);
                }
                cell.Bounds.Encapsulate(bounds);
                cell.Parts.Add(part);
            }
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += Cull;
        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Cull;
            foreach (var cell in cells) SetHidden(cell, false);
        }

        private static void SetHidden(Cell cell, bool hidden)
        {
            if (cell.Hidden == hidden) return;
            cell.Hidden = hidden;
            foreach (var part in cell.Parts)
                if (part) part.forceRenderingOff = hidden;
        }

        private void Cull(ScriptableRenderContext context, Camera camera)
        {
            var eye = camera.transform.position;
            bool active = camera.useOcclusionCulling && !camera.orthographic && !camera.stereoEnabled;
            if (active) GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            foreach (var cell in cells)
            {
                var bounds = cell.Bounds;
                bool hidden = false;
                // Keep nearby shadow casters. The patio's shadow distance is 50 m.
                if (active && bounds.SqrDistance(eye) > 75f * 75f && GeometryUtility.TestPlanesAABB(frustum, bounds))
                {
                    foreach (var solid in solids)
                    {
                        if (!Behind(eye, bounds, solid, 0, 2, camera.nearClipPlane) &&
                            !Behind(eye, bounds, solid, 2, 0, camera.nearClipPlane)) continue;
                        hidden = true;
                        break;
                    }
                }
                SetHidden(cell, hidden);
            }
        }

        // Project the entire target box onto one facade. All four extrema on both
        // depth planes must fit inside that facade before hiding anything.
        private static bool Behind(Vector3 eye, Bounds target, Bounds wall, int depth, int across, float near)
        {
            var offset = wall.center - eye;
            float sign = Mathf.Sign(offset[depth]);
            float plane = Mathf.Abs(offset[depth]) - wall.extents[depth];
            if (plane <= near + 1f) return false;
            var center = target.center - eye;
            float first = sign * center[depth] - target.extents[depth];
            if (first <= plane) return false;
            float a = plane / first;
            float b = plane / (first + 2 * target.extents[depth]);
            return Inside(center[across], target.extents[across], offset[across], wall.extents[across], a, b)
                && Inside(center.y, target.extents.y, offset.y, wall.extents.y, a, b);
        }

        private static bool Inside(float p, float radius, float mid, float half, float a, float b) =>
            Mathf.Abs(p * a - mid) + radius * a < half && Mathf.Abs(p * b - mid) + radius * b < half;
    }
}
