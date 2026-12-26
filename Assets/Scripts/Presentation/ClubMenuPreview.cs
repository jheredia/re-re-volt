using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Vehicle;

namespace Presentation
{
    /// <summary>One offscreen stage for the menu's car and course previews.</summary>
    internal sealed class ClubMenuPreview : MonoBehaviour
    {
        private const int PreviewLayer = 30;
        private const float RouteRadius = 2.2f;
        // Keep preview renderers outside all gameplay cameras without changing their masks.
        private static readonly Vector3 Stage = new(0, -128, -4096);
        private static readonly int MenuStudioLight = Shader.PropertyToID("_MenuStudioLight");
        private static readonly Color32 RoadEdge = new(25, 42, 32, 255);
        private static readonly Color32 Road = new(126, 139, 122, 255);
        private static readonly Color32 Guide = new(255, 178, 63, 255);
        private static readonly Color32 Chalk = new(250, 242, 216, 255);

        [Serializable]
        private sealed class RouteData
        {
            public Vector3[] points = Array.Empty<Vector3>();
        }

        private Camera stageCamera;
        private RenderTexture image;
        private VisualStyleController ink;
        private GameObject subject;
        private Renderer[] carRenderers;
        private Material roadMaterial;
        private Mesh routeMesh, startMesh, finishMesh, arrowMesh;
        private Transform arrow;
        private Vector3[] points;
        private float[] distance;
        private string routeId;
        private VehicleFamilyId? family;
        private float previousAngle, previousTime;
        private int requestFrame = -2, changeFrame = -2, firstImageFrame;

        internal Texture Car(VehicleFamilyId id, float angle)
        {
            EnsureStage();
            if (family != id || subject == null)
            {
                ReleaseSubject();
                family = id;
                subject = NewSubject();
                GameObject model = PrototypeVehicleFactory.CreateMenuVisual(id);
                model.transform.SetParent(subject.transform, false);
                carRenderers = model.GetComponentsInChildren<Renderer>();
                Bounds bounds = carRenderers[0].bounds;
                var lighting = new MaterialPropertyBlock();
                foreach (Renderer renderer in carRenderers)
                {
                    bounds.Encapsulate(renderer.bounds);
                    renderer.gameObject.layer = PreviewLayer;
                    ink.RegisterRenderer(renderer, renderer is MeshRenderer, outlineWidth: PrototypeVehicleFactory.InkOutlineWidth);
                    renderer.GetPropertyBlock(lighting);
                    lighting.SetFloat(MenuStudioLight, 1f);
                    renderer.SetPropertyBlock(lighting);
                }
                model.transform.localPosition = Stage - bounds.center;
                float radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude;
                Aim(new Vector3(3, 2.1f, 4), Mathf.Max(radius * .78f, radius * .50f + bounds.extents.y) * 1.08f);
            }
            return Show(angle, 0);
        }

        internal Texture Course(string id, TextAsset line, bool pointToPoint, float angle, float elapsed,
            bool reversed = false)
        {
            if (line == null) return null;
            if (routeId != id || subject == null)
            {
                Vector3[] authored = JsonUtility.FromJson<RouteData>(line.text)?.points;
                if (authored == null || authored.Length < 3) return null;
                // Preserve the first marker on a circuit even if the asset omits the duplicate closing point.
                if (reversed)
                {
                    if (pointToPoint || (authored[0] - authored[^1]).sqrMagnitude < .0001f) Array.Reverse(authored);
                    else Array.Reverse(authored, 1, authored.Length - 1);
                }
                EnsureStage();
                ReleaseSubject();
                routeId = id;
                subject = NewSubject();
                points = Normalize(authored);
                distance = new float[points.Length];
                for (int i = 1; i < points.Length; i++)
                    distance[i] = distance[i - 1] + Vector3.Distance(points[i - 1], points[i]);

                roadMaterial ??= new Material(Resources.Load<Shader>("ClubMenu/RoutePreview"));
                var ribbon = new Surface();
                ribbon.Strip(points, pointToPoint ? .068f : .145f, 0f, RoadEdge, pointToPoint);
                ribbon.Strip(points, pointToPoint ? .052f : .113f, .012f, Road, pointToPoint);
                ribbon.Strip(points, pointToPoint ? .018f : .025f, .024f, Guide, pointToPoint);
                routeMesh = ribbon.Build("Menu course ribbon");
                AddSurface("Road and racing line", routeMesh);

                var finish = new Surface();
                float tile = pointToPoint ? .026f : .053f;
                for (int row = 0; row < 2; row++)
                for (int col = 0; col < 5; col++)
                    finish.Tile((col - 2.5f) * tile, (row - 1) * tile, tile, (row + col) % 2 == 0 ? Chalk : RoadEdge);
                finishMesh = finish.Build("Menu finish checker");
                if (pointToPoint)
                {
                    var start = new Surface();
                    for (int col = 0; col < 5; col++)
                        start.Tile((col - 2.5f) * tile, -.5f * tile, tile, Chalk);
                    startMesh = start.Build("Menu start bar");
                    PlaceMarker("Start", startMesh, points[0], points[1] - points[0]);
                    PlaceMarker("Finish", finishMesh, points[^1], points[^1] - points[^2]);
                }
                else
                {
                    PlaceMarker("Start and finish", finishMesh, points[0], points[1] - points[0]);
                }

                arrowMesh = new Mesh { name = "Menu racing direction" };
                arrowMesh.vertices = new[] { new Vector3(0, 0, .17f), new Vector3(-.092f, 0, -.07f), new Vector3(.092f, 0, -.07f) };
                arrowMesh.colors32 = new[] { Chalk, Chalk, Chalk };
                arrowMesh.triangles = new[] { 0, 1, 2 };
                arrow = AddSurface("Racing direction", arrowMesh);
                Aim(new Vector3(0, 5, -5), pointToPoint ? 1.96f : 1.76f);
            }
            return Show(angle, elapsed);
        }

        private void EnsureStage()
        {
            if (stageCamera != null) return;
            var root = new GameObject("Club menu render camera") { layer = PreviewLayer };
            root.transform.SetParent(transform, false);
            stageCamera = root.AddComponent<Camera>();
            stageCamera.enabled = false;
            stageCamera.orthographic = true;
            stageCamera.clearFlags = CameraClearFlags.SolidColor;
            stageCamera.backgroundColor = Color.clear;
            stageCamera.cullingMask = 1 << PreviewLayer;
            stageCamera.allowHDR = false;
            stageCamera.allowMSAA = false;
            stageCamera.nearClipPlane = .05f;
            stageCamera.farClipPlane = 18f;
            stageCamera.useOcclusionCulling = false;
            var pipeline = stageCamera.GetUniversalAdditionalCameraData();
            pipeline.renderShadows = false;
            pipeline.renderPostProcessing = false;
            pipeline.requiresColorOption = CameraOverrideOption.Off;
            pipeline.requiresDepthOption = CameraOverrideOption.Off;
            image = new RenderTexture(960, 600, 24, RenderTextureFormat.ARGB32) { name = "Club menu preview" };
            stageCamera.targetTexture = image;
            ink = root.AddComponent<VisualStyleController>();
            ink.SetMode(VisualStyleMode.FullInk);
        }

        private GameObject NewSubject()
        {
            var root = new GameObject("Club menu preview subject") { layer = PreviewLayer };
            root.transform.SetParent(transform, false);
            root.transform.position = Stage;
            firstImageFrame = Time.frameCount + 1;
            previousAngle = previousTime = float.NaN;
            return root;
        }

        private void Aim(Vector3 offset, float verticalSize)
        {
            stageCamera.transform.position = Stage + offset;
            stageCamera.transform.LookAt(Stage);
            stageCamera.orthographicSize = verticalSize;
        }

        private Texture Show(float angle, float elapsed)
        {
            requestFrame = Time.frameCount;
            if (previousAngle != angle || previousTime != elapsed)
            {
                previousAngle = angle;
                previousTime = elapsed;
                subject.transform.localRotation = Quaternion.Euler(0, angle, 0);
                if (arrow != null) PositionArrow(elapsed);
                changeFrame = Time.frameCount;
                stageCamera.enabled = true;
            }
            return Time.frameCount >= firstImageFrame ? image : null;
        }

        private void PositionArrow(float elapsed)
        {
            float target = Mathf.Repeat(elapsed / 5.6f, 1f) * distance[^1];
            int end = Array.BinarySearch(distance, target);
            if (end < 0) end = ~end;
            end = Mathf.Clamp(end, 1, points.Length - 1);
            var from = points[end - 1];
            var to = points[end];
            Vector3 forward = Vector3.ProjectOnPlane(to - from, Vector3.up);
            Quaternion heading = forward.sqrMagnitude > .000001f ? Quaternion.LookRotation(forward) : arrow.localRotation;
            arrow.SetLocalPositionAndRotation(Vector3.Lerp(from, to, Mathf.InverseLerp(distance[end - 1], distance[end], target)) +
                Vector3.up * .062f, heading);
        }

        private Transform AddSurface(string label, Mesh mesh)
        {
            var child = new GameObject(label) { layer = PreviewLayer };
            child.transform.SetParent(subject.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = roadMaterial;
            return child.transform;
        }

        private void PlaceMarker(string label, Mesh mesh, Vector3 position, Vector3 direction)
        {
            AddSurface(label, mesh).SetLocalPositionAndRotation(position + Vector3.up * .042f,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(direction, Vector3.up)));
        }

        private static Vector3[] Normalize(Vector3[] authored)
        {
            Bounds bounds = new(authored[0], Vector3.zero);
            foreach (Vector3 point in authored) bounds.Encapsulate(point);
            float radius = 0f;
            foreach (Vector3 point in authored)
            {
                Vector3 offset = point - bounds.center;
                radius = Mathf.Max(radius, new Vector2(offset.x, offset.z).magnitude);
            }
            var result = new Vector3[authored.Length];
            for (int i = 0; i < result.Length; i++) result[i] = (authored[i] - bounds.center) * (RouteRadius / Mathf.Max(.01f, radius));
            return result;
        }

        private void LateUpdate()
        {
            if (stageCamera != null)
                stageCamera.enabled = requestFrame >= Time.frameCount - 1 && changeFrame >= Time.frameCount - 1;
        }

        private void ReleaseSubject()
        {
            if (carRenderers != null)
            {
                foreach (Renderer renderer in carRenderers)
                    if (ink != null && renderer != null) ink.UnregisterRenderer(renderer);
                carRenderers = null;
            }
            if (subject != null)
            {
                subject.SetActive(false);
                Destroy(subject);
                subject = null;
            }
            Destroy(routeMesh);
            Destroy(startMesh);
            Destroy(finishMesh);
            Destroy(arrowMesh);
            routeMesh = startMesh = finishMesh = arrowMesh = null;
            arrow = null;
            routeId = null;
            family = null;
        }

        private void OnDestroy()
        {
            ReleaseSubject();
            if (stageCamera != null) stageCamera.targetTexture = null;
            if (image != null)
            {
                image.Release();
                Destroy(image);
            }
            Destroy(roadMaterial);
        }

        private sealed class Surface
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Color32> colors = new();
            private readonly List<int> triangles = new();

            public void Strip(Vector3[] route, float width, float lift, Color32 color, bool pointToPoint)
            {
                int start = vertices.Count;
                int segments = route.Length - 1;
                for (int i = 0; i <= segments; i++)
                {
                    int previous = pointToPoint ? Mathf.Max(0, i - 1) : (i + segments - 1) % segments;
                    int next = pointToPoint ? Mathf.Min(segments, i + 1) : (i + 1) % segments;
                    Vector3 direction = route[next] - route[previous];
                    Vector3 lateral = Vector3.Cross(Vector3.up, direction).normalized * width;
                    Vector3 center = route[i] + Vector3.up * lift;
                    vertices.Add(center - lateral);
                    vertices.Add(center + lateral);
                    colors.Add(color);
                    colors.Add(color);
                    if (i > 0) Quad(start + (i - 1) * 2);
                }
            }

            public void Tile(float x, float z, float size, Color32 color)
            {
                int start = vertices.Count;
                vertices.Add(new Vector3(x, 0, z));
                vertices.Add(new Vector3(x + size, 0, z));
                vertices.Add(new Vector3(x, 0, z + size));
                vertices.Add(new Vector3(x + size, 0, z + size));
                for (int i = 0; i < 4; i++) colors.Add(color);
                Quad(start);
            }

            private void Quad(int start)
            {
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
                triangles.Add(start + 1); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            public Mesh Build(string label)
            {
                var mesh = new Mesh { name = label };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                return mesh;
            }
        }
    }
}
