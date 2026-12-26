using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Presentation
{
    /// <summary>Isolated render and picking stage for a draft, including unfinished layouts.</summary>
    internal sealed class InGameTrackOrbit : IDisposable
    {
        private const int RenderLayer = 30;
        private const int PropPickLayer = 29;
        private static readonly Vector3 Stage = new(0f, -512f, -8192f);
        private static readonly int StudioLight = Shader.PropertyToID("_MenuStudioLight");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static int nextScene;
        private readonly Scene scene;
        private readonly PhysicsScene physics;
        private readonly Camera camera;
        private readonly RenderTexture image;
        private readonly Material template;
        private readonly List<Mesh> meshes = new();
        private readonly List<Mesh> previewMeshes = new();
        private readonly List<Mesh> propPreviewMeshes = new();
        private readonly List<Renderer> renderers = new();
        private readonly Dictionary<Collider, int> roads = new();
        private readonly Dictionary<Collider, int> props = new();
        private readonly List<TrackSweeper> sweepers = new();
        private readonly List<Renderer> maskedRoadRenderers = new();
        private readonly MaterialPropertyBlock paint = new();
        private Material[] palette;
        private GameObject model;
        private GameObject ghost;
        private GameObject roadGhost;
        private TrackPiecePlacement roadGhostPlacement;
        private InGameTrackDraft roadGhostDraft;
        private TrackSweeper ghostSweeper;
        private InGameTrackProp ghostAnchor;
        private InGameTrackDraft draft;
        private GameObject[] roadObjects = Array.Empty<GameObject>();
        private GameObject[] propObjects = Array.Empty<GameObject>();
        private Renderer[][] propRenderers = Array.Empty<Renderer[]>();
        private int selectedProp = -1;
        private int selectedRoad = -1;
        private Bounds bounds;
        private Bounds groundBounds;
        private Vector3 focus;
        private float yaw, pitch, distance;
        private float lastPointOfViewAspect;
        private int requestFrame = -2;
        private int changeFrame = -2;
        private bool hasAnimatedConveyors;
        private float nextAnimationFrame;
        private float sweeperPreviewOrigin;
        private bool disposed;

        internal readonly struct SocketMarker
        {
            internal readonly string BranchId;
            internal readonly int Level;
            internal readonly Vector2 Point;
            internal readonly Rect Button;

            internal SocketMarker(string branchId, int level, Vector2 point, Rect button)
            {
                BranchId = branchId;
                Level = level;
                Point = point;
                Button = button;
            }
        }

        private readonly List<SocketMarker> socketMarkers = new();

        internal InGameTrackOrbit()
        {
            template = Resources.Load<Material>("VehicleOpaqueMaterial");
            scene = SceneManager.CreateScene($"Track Lab Preview {++nextScene}", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            var rig = new GameObject("Track Lab Camera");
            SceneManager.MoveGameObjectToScene(rig, scene);
            camera = rig.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.16f, .23f, .23f);
            camera.cullingMask = 1 << RenderLayer;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.fieldOfView = 39f;
            camera.nearClipPlane = .2f;
            camera.useOcclusionCulling = false;
            var pipeline = camera.GetUniversalAdditionalCameraData();
            pipeline.renderPostProcessing = false;
            pipeline.renderShadows = false;
            pipeline.requiresColorOption = CameraOverrideOption.Off;
            pipeline.requiresDepthOption = CameraOverrideOption.Off;
            image = new RenderTexture(960, 500, 24, RenderTextureFormat.ARGB32) { name = "Track Lab 3D" };
            camera.targetTexture = image;
        }

        internal Texture Image => image;

        internal void Rebuild(InGameTrackDraft savedDraft, bool resetCamera)
        {
            ClearModel();
            draft = savedDraft;
            palette = InGameTrackRuntimeBuilder.CreatePalette(template, draft.ThemeId);
            model = new GameObject("Track Lab Draft");
            SceneManager.MoveGameObjectToScene(model, scene);
            model.transform.position = Stage;
            var route = draft.Layout.Route;
            InGameTrackRuntimeBuilder.BuildGround(model.transform, draft, palette[0], renderers);
            groundBounds = renderers[0].bounds;
            renderers[0].GetComponent<Collider>().enabled = false;
            Decorate(renderers[0]);

            bounds = new Bounds(InGameTrackRuntimeBuilder.World(route[0].Entry), Vector3.zero);
            roadObjects = new GameObject[route.Count];
            var wallOpenings = InGameTrackRouteValidator.FindWallOpenings(draft);
            var wallJoins = InGameTrackRuntimeBuilder.FindWallJoins(draft, wallOpenings);
            for (int i = 0; i < route.Count; i++)
            {
                renderers.Clear();
                GameObject piece = InGameTrackRuntimeBuilder.BuildPiece(model.transform, route[i], i,
                    draft.RoadWidth, draft.Layout.UsesLegacyGeometry, palette, renderers, meshes, route, wallOpenings, wallJoins);
                InGameTrackRuntimeBuilder.ApplyCourtyardPaving(draft, route[i], piece, true);
                roadObjects[i] = piece;
                foreach (Collider collider in piece.GetComponentsInChildren<Collider>())
                {
                    if (collider.gameObject.layer == InGameTrackRuntimeBuilder.DrivableLayer) roads.Add(collider, i);
                    else collider.enabled = false;
                }
                foreach (Renderer renderer in renderers)
                {
                    Decorate(renderer);
                    bounds.Encapsulate(renderer.bounds.min - Stage);
                    bounds.Encapsulate(renderer.bounds.max - Stage);
                }
            }

            propObjects = new GameObject[draft.Props.Count];
            propRenderers = new Renderer[draft.Props.Count][];
            hasAnimatedConveyors = false;
            sweeperPreviewOrigin = Time.unscaledTime;
            for (int i = 0; i < draft.Props.Count; i++)
            {
                renderers.Clear();
                InGameTrackProp anchor = draft.Props[i];
                hasAnimatedConveyors |= anchor.Spec.IsConveyor && anchor.ConveyorSpeed > 0f;
                GameObject prop = InGameTrackRuntimeBuilder.BuildProp(model.transform, draft, anchor, palette, renderers, meshes);
                if (anchor.Spec.IsSweeper) sweepers.Add(prop.GetComponentInChildren<TrackSweeper>());
                propObjects[i] = prop;
                propRenderers[i] = renderers.ToArray();
                foreach (Collider collider in prop.GetComponentsInChildren<Collider>()) collider.enabled = false;
                Bounds pickBounds = renderers[0].bounds;
                foreach (Renderer renderer in renderers)
                {
                    Decorate(renderer);
                    if (!anchor.Spec.IsSweeper) pickBounds.Encapsulate(renderer.bounds);
                }
                var pick = new GameObject("Prop selection") { layer = PropPickLayer };
                // An independent selection box also makes signs and narrow flags easy to select.
                pick.transform.SetParent(model.transform, false);
                pick.transform.position = pickBounds.center;
                var box = pick.AddComponent<BoxCollider>();
                box.size = pickBounds.size + Vector3.one * .16f;
                props.Add(box, i);
                if (anchor.IsGroundMounted)
                {
                    bounds.Encapsulate(pickBounds.min - Stage);
                    bounds.Encapsulate(pickBounds.max - Stage);
                }
            }

            selectedProp = -1;
            selectedRoad = -1;
            if (resetCamera) ResetView();
            else Aim();
            Physics.SyncTransforms();
        }

        internal void SetLevel(int? level)
        {
            for (int i = 0; i < roadObjects.Length; i++)
                roadObjects[i].SetActive(!level.HasValue || draft.Layout.Route[i].TouchesLevel(level.Value));
            foreach (var entry in props)
            {
                InGameTrackProp prop = draft.Props[entry.Value];
                bool visible = !level.HasValue || (prop.IsGroundMounted ? draft.Layout.GroundLevel == level.Value :
                    draft.Layout.Route[prop.RoutePiece].SampleOnLevel(prop.U, level.Value));
                propObjects[entry.Value].SetActive(visible);
                entry.Key.gameObject.SetActive(visible);
            }
            HideGhost();
            Physics.SyncTransforms();
            Changed();
        }

        internal bool TryProject(Vector3 position, Rect viewport, out Vector2 point)
        {
            Vector3 projected = camera.WorldToViewportPoint(Stage + position);
            point = new Vector2(viewport.x + projected.x * viewport.width,
                viewport.y + (1f - projected.y) * viewport.height);
            return projected.z > camera.nearClipPlane;
        }

        internal IReadOnlyList<SocketMarker> LayoutOpenSockets(Rect viewport, int? level)
        {
            socketMarkers.Clear();
            foreach (TrackBranch branch in draft.Layout.Branches)
            {
                if (!draft.Layout.TryGetOpenEnd(branch.Id, out TrackSocket end) ||
                    level.HasValue && end.Level != level.Value) continue;
                Vector3 position = InGameTrackRuntimeBuilder.World(end) + Vector3.up * .28f;
                if (TryProject(position, viewport, out Vector2 point) && viewport.Contains(point) &&
                    TryPlaceSocketButton(point, viewport, out Rect button))
                    socketMarkers.Add(new SocketMarker(branch.Id, end.Level, point, button));
            }
            return socketMarkers;
        }

        private bool TryPlaceSocketButton(Vector2 point, Rect viewport, out Rect button)
        {
            const float width = 122f, height = 23f, gap = 3f;
            float left = viewport.xMin + 4f, right = viewport.xMax - width - 4f;
            float top = viewport.yMin + 4f, bottom = viewport.yMax - height - 4f;
            float x = Mathf.Clamp(point.x - width * .5f, left, right);
            float y = Mathf.Clamp(point.y - height - 9f, top, bottom);
            button = new Rect(x, y, width, height);
            if (Available(button)) return true;

            // Keep stacked socket labels independently clickable, even in the All view.
            for (float offset = height + gap; offset <= bottom - top; offset += height + gap)
            {
                button.y = y - offset;
                if (button.y >= top && Available(button)) return true;
                button.y = y + offset;
                if (button.y <= bottom && Available(button)) return true;
            }
            for (float column = left; column <= right; column += width + gap)
                for (float row = top; row <= bottom; row += height + gap)
                {
                    button.position = new Vector2(column, row);
                    if (Available(button)) return true;
                }
            return false;

            bool Available(Rect candidate)
            {
                foreach (SocketMarker marker in socketMarkers)
                    if (marker.Button.Overlaps(candidate)) return false;
                return true;
            }
        }

        internal void PreviewRoad(TrackPiecePlacement placement, InGameTrackDraft prospective = null,
            Func<int, Vector3, bool> wallOpenings = null)
        {
            if (roadGhost != null && roadGhostPlacement.Equals(placement) && roadGhostDraft == prospective) return;
            HideRoadPreview();
            renderers.Clear();
            roadGhost = InGameTrackRuntimeBuilder.BuildPiece(model.transform, placement, placement.PieceId - 1,
                draft.RoadWidth, prospective?.Layout.UsesLegacyGeometry ?? draft.Layout.UsesLegacyGeometry, palette,
                renderers, previewMeshes, prospective?.Layout.Route ?? draft.Layout.Route, wallOpenings);
            foreach (Collider collider in roadGhost.GetComponentsInChildren<Collider>()) collider.enabled = false;
            foreach (Renderer renderer in renderers) Decorate(renderer);
            Tint(renderers, new Color(.23f, .68f, .69f));
            if (prospective != null && placement.PieceId <= roadObjects.Length)
                foreach (Renderer original in roadObjects[placement.PieceId - 1].GetComponentsInChildren<Renderer>())
                {
                    if (!original.enabled) continue;
                    original.enabled = false;
                    maskedRoadRenderers.Add(original);
                }
            roadGhostPlacement = placement;
            roadGhostDraft = prospective;
            if (TrackLoopGeometry.IsLoop(placement.Spec))
            {
                Bounds preview = renderers[0].bounds;
                foreach (Renderer renderer in renderers) preview.Encapsulate(renderer.bounds);
                focus = preview.center - Stage;
                Vector3 forward = InGameTrackRuntimeBuilder.Direction(placement.Entry.Heading);
                yaw = Quaternion.LookRotation(forward).eulerAngles.y - 62f;
                pitch = 27f;
                distance = Mathf.Max(18f, preview.extents.magnitude * 3.1f);
                Aim();
            }
            Changed();
        }

        internal void HideRoadPreview()
        {
            if (roadGhost == null) return;
            roadGhost.SetActive(false);
            InGameTrackRuntimeBuilder.DestroyOwned(roadGhost);
            foreach (Mesh mesh in previewMeshes) InGameTrackRuntimeBuilder.DestroyOwned(mesh);
            previewMeshes.Clear();
            roadGhost = null;
            roadGhostDraft = null;
            foreach (Renderer renderer in maskedRoadRenderers)
                if (renderer) renderer.enabled = true;
            maskedRoadRenderers.Clear();
            Changed();
        }

        internal void Select(int index)
        {
            if (index == selectedProp) return;
            if (selectedProp >= 0) Tint(propRenderers[selectedProp], null);
            selectedProp = index;
            if (index >= 0) Tint(propRenderers[index], new Color(.98f, .67f, .25f));
            Changed();
        }

        internal void SelectRoad(int index)
        {
            if (index == selectedRoad) return;
            if (selectedRoad >= 0) Tint(roadObjects[selectedRoad].GetComponentsInChildren<Renderer>(true), null);
            selectedRoad = index;
            if (index >= 0) Tint(roadObjects[index].GetComponentsInChildren<Renderer>(true), new Color(.96f, .67f, .26f));
            Changed();
        }

        internal int PickProp(Vector2 viewport)
        {
            Ray ray = camera.ViewportPointToRay(viewport);
            if (physics.Raycast(ray.origin, ray.direction, out RaycastHit hit, camera.farClipPlane,
                    (1 << RenderLayer) | (1 << PropPickLayer), QueryTriggerInteraction.Ignore) &&
                props.TryGetValue(hit.collider, out int index))
                return index;

            // At overview zoom a sign or cone can be only a few pixels wide.
            int nearest = -1;
            float best = .035f * .035f;
            foreach (var entry in props)
            {
                if (!entry.Key.gameObject.activeInHierarchy) continue;
                Vector3 center = entry.Key.transform.position;
                Vector3 projected = camera.WorldToViewportPoint(center);
                if (projected.z <= 0f) continue;
                var offset = new Vector2((projected.x - viewport.x) * camera.aspect, projected.y - viewport.y);
                float squared = offset.sqrMagnitude;
                if (squared >= best) continue;

                Vector3 toProp = center - camera.transform.position;
                if (physics.Raycast(camera.transform.position, toProp.normalized, toProp.magnitude,
                        1 << RenderLayer, QueryTriggerInteraction.Ignore))
                    continue;
                nearest = entry.Value;
                best = squared;
            }
            return nearest;
        }

        internal bool PickRoad(Vector2 viewport, out int index, out float u, out float v)
        {
            Ray ray = camera.ViewportPointToRay(viewport);
            if (physics.Raycast(ray.origin, ray.direction, out RaycastHit hit, camera.farClipPlane,
                    1 << RenderLayer, QueryTriggerInteraction.Ignore) && roads.TryGetValue(hit.collider, out index))
            {
                (u, v) = RoadAnchor(draft.Layout.Route[index], draft.RoadWidth, hit.point - Stage);
                return true;
            }
            index = -1;
            u = v = 0f;
            return false;
        }

        internal bool PickGround(Vector2 viewport, out float x, out float z)
        {
            Ray ray = camera.ViewportPointToRay(viewport);
            var plane = new Plane(Vector3.up, new Vector3(0f, groundBounds.max.y, 0f));
            if (plane.Raycast(ray, out float distance))
            {
                Vector3 point = ray.GetPoint(distance);
                if (point.x >= groundBounds.min.x && point.x <= groundBounds.max.x &&
                    point.z >= groundBounds.min.z && point.z <= groundBounds.max.z)
                {
                    x = point.x - Stage.x;
                    z = point.z - Stage.z;
                    return true;
                }
            }
            x = z = 0f;
            return false;
        }

        private static (float u, float v) RoadAnchor(TrackPiecePlacement piece, float width, Vector3 point)
        {
            float u = 0f;
            float best = float.PositiveInfinity;
            Vector3 previous = InGameTrackRuntimeBuilder.Sample(piece, 0f);
            bool loop = TrackLoopGeometry.IsLoop(piece.Spec);
            int sections = loop ? TrackLoopGeometry.Sections : InGameTrackRuntimeBuilder.DeckSections;
            for (int i = 1; i <= sections; i++)
            {
                Vector3 next = InGameTrackRuntimeBuilder.Sample(piece, i / (float)sections);
                Vector3 edge = next - previous;
                Vector3 delta = point - previous;
                if (!loop) edge.y = delta.y = 0f;
                float t = edge.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector3.Dot(delta, edge) / edge.sqrMagnitude) : 0f;
                float distanceSquared = (delta - edge * t).sqrMagnitude;
                if (distanceSquared < best)
                {
                    best = distanceSquared;
                    u = (i - 1 + t) / sections;
                }
                previous = next;
            }
            Vector3 offset = point - InGameTrackRuntimeBuilder.Sample(piece, u);
            Vector3 side = InGameTrackRouteValidator.PropSide(piece, u);
            side.y = 0f;
            float halfWidth = piece.WidthAt(u, width) * .5f;
            float v = Vector3.Dot(offset, side) / Mathf.Max(.001f, halfWidth * side.sqrMagnitude);
            return (u, Mathf.Clamp(v, -1f, 1f));
        }

        internal void Preview(InGameTrackProp anchor)
        {
            if (ghost != null && ghostAnchor.Spec == anchor.Spec && ghostAnchor.RoutePiece == anchor.RoutePiece &&
                Mathf.Abs(ghostAnchor.U - anchor.U) < .0005f && Mathf.Abs(ghostAnchor.V - anchor.V) < .002f &&
                ghostAnchor.Yaw == anchor.Yaw && ghostAnchor.ConveyorSpeed == anchor.ConveyorSpeed &&
                ghostAnchor.SweeperRpm == anchor.SweeperRpm)
                return;

            bool build = ghost == null || ghostAnchor.Spec != anchor.Spec ||
                ghostAnchor.ConveyorSpeed != anchor.ConveyorSpeed || ghostAnchor.SweeperRpm != anchor.SweeperRpm ||
                (anchor.Spec.IsTeeterBridge && draft.Layout.Route[anchor.RoutePiece].WidthAt(anchor.U, draft.RoadWidth) !=
                    draft.Layout.Route[ghostAnchor.RoutePiece].WidthAt(ghostAnchor.U, draft.RoadWidth));
            if (build)
            {
                HideGhost();
                renderers.Clear();
                ghost = InGameTrackRuntimeBuilder.BuildProp(model.transform, draft, anchor, palette, renderers, propPreviewMeshes);
                if (anchor.Spec.IsSweeper) ghostSweeper = ghost.GetComponentInChildren<TrackSweeper>();
                foreach (Collider collider in ghost.GetComponentsInChildren<Collider>()) collider.enabled = false;
                foreach (Renderer renderer in renderers) Decorate(renderer);
                Tint(renderers, new Color(.48f, .9f, .86f));
            }
            else if (anchor.Spec.IsRamp)
            {
                Pose pose = InGameTrackRuntimeBuilder.RampPropPose(draft, anchor);
                ghost.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            }
            else if (anchor.Spec.IsPickupSpawn)
            {
                TrackPiecePlacement piece = draft.Layout.Route[anchor.RoutePiece];
                Vector3 contact = InGameTrackRouteValidator.PickupPosition(piece, anchor.U, anchor.V, draft.RoadWidth);
                Pose pose = InGameTrackRuntimeBuilder.PickupPadPose(piece, anchor.U, contact);
                ghost.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            }
            else if (anchor.Spec.IsFoamChicaneBlock || anchor.Spec.IsTeeterBridge)
            {
                TrackPiecePlacement piece = draft.Layout.Route[anchor.RoutePiece];
                Vector3 road = InGameTrackRouteValidator.PropPosition(piece, anchor, draft.RoadWidth);
                Pose pose = anchor.Spec.IsTeeterBridge ? InGameTrackRuntimeBuilder.TeeterBridgePose(piece, anchor, road) :
                    InGameTrackRuntimeBuilder.FoamBlockPose(piece, anchor, road);
                ghost.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            }
            else
            {
                TrackPiecePlacement piece = draft.Layout.Route[anchor.RoutePiece];
                TrackPiecePlacement previous = draft.Layout.Route[ghostAnchor.RoutePiece];
                Vector3 oldPosition = InGameTrackRouteValidator.PropPosition(previous, ghostAnchor, draft.RoadWidth);
                Vector3 position = InGameTrackRouteValidator.PropPosition(piece, anchor, draft.RoadWidth);
                ghost.transform.localPosition += position - oldPosition;
                Quaternion yawOffset = Quaternion.Euler(0f, anchor.Yaw, 0f);
                if (anchor.Spec.SignDirection != TrackSignDirection.None)
                {
                    Vector3 travel = InGameTrackRuntimeBuilder.Tangent(piece, anchor.U);
                    travel.y = 0f;
                    yawOffset = Quaternion.LookRotation(-travel) * yawOffset;
                }
                else if (anchor.Spec.IsConveyor)
                    yawOffset = InGameTrackRuntimeBuilder.DeckPropRotation(piece, anchor.U, anchor.Yaw);
                else if (anchor.Spec.IsSweeper)
                    yawOffset = InGameTrackRuntimeBuilder.SweeperRotation(
                        InGameTrackRuntimeBuilder.Tangent(piece, anchor.U), anchor.Yaw);
                ghost.transform.localRotation = yawOffset;
            }
            ghostAnchor = anchor;
            Changed();
        }

        internal void HideGhost()
        {
            if (ghost == null) return;
            ghost.SetActive(false);
            InGameTrackRuntimeBuilder.DestroyOwned(ghost);
            foreach (Mesh mesh in propPreviewMeshes) InGameTrackRuntimeBuilder.DestroyOwned(mesh);
            propPreviewMeshes.Clear();
            ghost = null;
            ghostSweeper = null;
            Changed();
        }

        internal void Show(float aspect)
        {
            requestFrame = Time.frameCount;
            if (!Mathf.Approximately(lastPointOfViewAspect, aspect))
            {
                lastPointOfViewAspect = aspect;
                camera.aspect = aspect;
                Changed();
            }
        }

        internal void LateUpdate()
        {
            bool showing = requestFrame >= Time.frameCount - 1;
            bool animating = sweepers.Count != 0 || ghostSweeper != null || hasAnimatedConveyors ||
                ghost != null && ghostAnchor.Spec.IsConveyor && ghostAnchor.ConveyorSpeed > 0f;
            float now = Time.unscaledTime;
            bool animationFrame = showing && animating && now >= nextAnimationFrame;
            if (animationFrame) nextAnimationFrame = now + 1f / 15f;
            camera.enabled = showing && (changeFrame >= Time.frameCount - 1 || animationFrame);
            if (!camera.enabled) return;
            foreach (TrackSweeper sweeper in sweepers) sweeper.PresentAt(now - sweeperPreviewOrigin);
            if (ghostSweeper != null) ghostSweeper.PresentAt(now - sweeperPreviewOrigin);
        }

        internal void ResetView()
        {
            focus = bounds.center;
            yaw = -32f;
            pitch = 60f;
            distance = Mathf.Max(16f, bounds.extents.magnitude * 2.35f);
            Aim();
        }

        internal void Orbit(Vector2 delta)
        {
            yaw += delta.x * .48f;
            pitch = Mathf.Clamp(pitch + delta.y * .42f, 8f, 88f);
            Aim();
        }

        internal void Zoom(float steps)
        {
            distance = Mathf.Clamp(distance * Mathf.Exp(steps * .16f), 4f, Mathf.Max(40f, bounds.size.magnitude * 4f));
            Aim();
        }

        internal void Pan(Vector2 delta)
        {
            Quaternion yawRotation = Quaternion.Euler(0f, yaw, 0f);
            focus += yawRotation * new Vector3(-delta.x, 0f, -delta.y) * (distance * .0032f);
            Aim();
        }

        private void Aim()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            camera.transform.SetPositionAndRotation(Stage + focus - rotation * Vector3.forward * distance, rotation);
            camera.farClipPlane = Mathf.Max(120f, distance + bounds.size.magnitude * 6f);
            Changed();
        }

        private void Changed()
        {
            changeFrame = Time.frameCount;
            camera.enabled = true;
        }

        private void Decorate(Renderer renderer)
        {
            renderer.gameObject.layer = RenderLayer;
            paint.Clear();
            paint.SetFloat(StudioLight, 1f);
            renderer.SetPropertyBlock(paint);
        }

        private void Tint(IEnumerable<Renderer> source, Color? color)
        {
            foreach (Renderer renderer in source)
            {
                paint.Clear();
                paint.SetFloat(StudioLight, 1f);
                if (color.HasValue)
                {
                    Color tint = color.Value;
                    if (renderer.TryGetComponent(out TrackAuthoringVisual visual) && visual.PreserveSourceMaterial)
                        tint = Color.Lerp(renderer.sharedMaterial.color, tint, .35f);
                    paint.SetColor(BaseColor, tint);
                }
                renderer.SetPropertyBlock(paint);
            }
        }

        private void ClearModel()
        {
            HideGhost();
            HideRoadPreview();
            if (model != null) model.SetActive(false);
            InGameTrackRuntimeBuilder.DestroyOwned(model);
            if (palette != null)
                foreach (Material material in palette) InGameTrackRuntimeBuilder.DestroyOwned(material);
            foreach (Mesh mesh in meshes) InGameTrackRuntimeBuilder.DestroyOwned(mesh);
            meshes.Clear();
            roads.Clear();
            props.Clear();
            sweepers.Clear();
            renderers.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearModel();
            camera.enabled = false;
            camera.targetTexture = null;
            image.Release();
            InGameTrackRuntimeBuilder.DestroyOwned(image);
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
        }
    }
}
