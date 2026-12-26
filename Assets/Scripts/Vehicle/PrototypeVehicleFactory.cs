using System;
using System.Collections.Generic;
using Presentation;
using UnityEngine;

namespace Vehicle
{
    /// <summary>
    /// Stages a generated family silhouette beside the current one so its rendering dependencies can be
    /// registered before the old silhouette is destroyed. Dispose without committing to leave the car unchanged.
    /// </summary>
    public sealed class VehicleFamilyVisualReplacement : IDisposable
    {
        private readonly VehicleFamilyVisual target;
        private readonly VehicleFamilyId oldFamilyId;
        private readonly float oldModelScale;
        private readonly float newModelScale;
        private readonly Renderer[] oldSourceRenderers;
        private readonly Renderer[] oldColorableBodyRenderers;
        private readonly Renderer[] newSourceRenderers;
        private readonly Renderer[] newColorableBodyRenderers;
        private readonly IReadOnlyList<Renderer> newSourceRenderersView;
        private readonly IReadOnlyList<Renderer> newColorableBodyRenderersView;
        private bool completed;

        internal VehicleFamilyVisualReplacement(VehicleFamilyVisual targetVisual, VehicleFamilyId targetFamilyId,
            IReadOnlyList<Renderer> stagedSourceRenderers, IReadOnlyList<Renderer> stagedColorableBodyRenderers,
            float modelScale)
        {
            target = targetVisual ?? throw new ArgumentNullException(nameof(targetVisual));
            TargetFamilyId = targetFamilyId;
            oldFamilyId = targetVisual.FamilyId;
            oldModelScale = targetVisual.ModelScale;
            newModelScale = modelScale;
            oldSourceRenderers = Copy(targetVisual.SourceRenderers);
            oldColorableBodyRenderers = Copy(targetVisual.ColorableBodyRenderers);
            newSourceRenderers = Copy(stagedSourceRenderers);
            newColorableBodyRenderers = Copy(stagedColorableBodyRenderers);
            newSourceRenderersView = Array.AsReadOnly(newSourceRenderers);
            newColorableBodyRenderersView = Array.AsReadOnly(newColorableBodyRenderers);
        }

        public VehicleFamilyId TargetFamilyId { get; }
        public IReadOnlyList<Renderer> NewSourceRenderers => newSourceRenderersView;
        public IReadOnlyList<Renderer> NewColorableBodyRenderers => newColorableBodyRenderersView;

        /// <summary>Promotes the staged parts and retires only the previous family-owned visual objects.</summary>
        public void Commit()
        {
            if (completed) throw new InvalidOperationException("This vehicle-family replacement is already complete.");
            if (target == null) throw new InvalidOperationException("The target vehicle was destroyed before replacement.");

            bool resized = false;
            try
            {
                // Validate and publish the family first. The remaining operations are local GameObject state changes.
                target.Initialize(TargetFamilyId, newSourceRenderers, newColorableBodyRenderers,
                    target.PresentationPivot, newModelScale);
                for (int i = 0; i < oldSourceRenderers.Length; i++)
                {
                    Renderer renderer = oldSourceRenderers[i];
                    if (renderer == null) continue;
                    renderer.gameObject.name = PrototypeVehicleFactory.RetiredPartPrefix + renderer.gameObject.name;
                    renderer.gameObject.SetActive(false);
                }
                for (int i = 0; i < newSourceRenderers.Length; i++)
                {
                    Renderer renderer = newSourceRenderers[i];
                    if (renderer == null) continue;
                    string name = renderer.gameObject.name;
                    if (name.StartsWith(PrototypeVehicleFactory.StagedPartPrefix, StringComparison.Ordinal))
                        renderer.gameObject.name = name.Substring(PrototypeVehicleFactory.StagedPartPrefix.Length);
                    renderer.gameObject.SetActive(true);
                }

                PrototypeVehicleFactory.ApplyWheelArt(target.gameObject, TargetFamilyId);
                PrototypeVehicleFactory.RescalePresentation(target, oldModelScale);
                resized = true;
                DestroyRendererObjects(oldSourceRenderers);
                completed = true;
            }
            catch
            {
                target.Initialize(oldFamilyId, oldSourceRenderers, oldColorableBodyRenderers,
                    target.PresentationPivot, oldModelScale);
                PrototypeVehicleFactory.ApplyWheelArt(target.gameObject, oldFamilyId);
                if (resized) PrototypeVehicleFactory.RescalePresentation(target, newModelScale);
                for (int i = 0; i < oldSourceRenderers.Length; i++)
                {
                    Renderer renderer = oldSourceRenderers[i];
                    if (renderer == null) continue;
                    string name = renderer.gameObject.name;
                    if (name.StartsWith(PrototypeVehicleFactory.RetiredPartPrefix, StringComparison.Ordinal))
                        renderer.gameObject.name = name.Substring(PrototypeVehicleFactory.RetiredPartPrefix.Length);
                    renderer.gameObject.SetActive(true);
                }
                for (int i = 0; i < newSourceRenderers.Length; i++)
                {
                    Renderer renderer = newSourceRenderers[i];
                    if (renderer == null) continue;
                    if (!renderer.gameObject.name.StartsWith(PrototypeVehicleFactory.StagedPartPrefix,
                            StringComparison.Ordinal))
                        renderer.gameObject.name = PrototypeVehicleFactory.StagedPartPrefix + renderer.gameObject.name;
                    renderer.gameObject.SetActive(false);
                }
                throw;
            }
        }

        public void Dispose()
        {
            if (completed) return;
            DestroyRendererObjects(newSourceRenderers);
            completed = true;
        }

        private static Renderer[] Copy(IReadOnlyList<Renderer> renderers)
        {
            Renderer[] copy = new Renderer[renderers.Count];
            for (int i = 0; i < renderers.Count; i++) copy[i] = renderers[i];
            return copy;
        }

        private static void DestroyRendererObjects(IReadOnlyList<Renderer> renderers)
        {
            HashSet<GameObject> destroyed = new HashSet<GameObject>();
            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !destroyed.Add(renderer.gameObject)) continue;
                renderer.gameObject.SetActive(false);
                PrototypeVehicleFactory.DestroyGeneratedObject(renderer.gameObject);
            }
        }
    }

    /// <summary>Spawns the shared physics prefab and installs the selected club car model.</summary>
    public static class PrototypeVehicleFactory
    {
        public const float InkOutlineWidth = .014f;
        internal const string PhysicsPrefabResource = "ClubVehiclePhysics";
        private const string OpaqueMaterialResource = "VehicleOpaqueMaterial";
        private const string VehicleArtRoot = "VehicleArt/Club";
        private const string WheelVisualName = "WheelVisual";
        private const string WheelHubName = "WheelHub";
        internal const string StagedPartPrefix = "__StagedFamily__";
        internal const string RetiredPartPrefix = "__RetiredFamily__";

        public static GameObject Create(Pose pose)
        {
            return Create(pose, VehicleFamilyCatalog.DefaultId);
        }

        /// <summary>
        /// Builds one of the four visual families on the shared race physics prefab.
        /// </summary>
        public static GameObject Create(Pose pose, VehicleFamilyId familyId)
        {
            if (!VehicleFamilyCatalog.IsDefined(familyId))
                throw new ArgumentOutOfRangeException(nameof(familyId), familyId, "Unknown vehicle family.");

            Quaternion rotation = pose.rotation.Equals(default(Quaternion)) ? Quaternion.identity : pose.rotation;
            GameObject car = UnityEngine.Object.Instantiate(LoadPhysicsPrefab(), pose.position, rotation);
            car.name = "PrototypeVehicle";

            List<Renderer> sourceRenderers = new(10);
            List<Renderer> colorableBodyRenderers = new(8);
            Transform visualPivot = CreatePresentationPivot(car.transform);
            float scale = CreateSilhouette(visualPivot, familyId, sourceRenderers, colorableBodyRenderers,
                string.Empty, true);

            var wheelArt = LoadWheelArt(familyId);
            foreach (WheelCollider wheel in car.GetComponentsInChildren<WheelCollider>())
            {
                wheel.transform.localPosition = VehicleModelPrefab.ScaleAxle(wheel.transform.localPosition,
                    scale / VehicleModelPrefab.DefaultScale);
                Transform visual = CreateWheelArt(wheel.transform, wheelArt);
                visual.localPosition = wheel.center + Vector3.up * (wheel.radius * (scale - 1f));
                visual.localScale = Vector3.one * scale;
            }

            VehicleController controller = car.GetComponent<VehicleController>();
            controller.BindWheelVisuals();
            controller.SetWheelVisualGeometry(scale, wheelArt.Tire.bounds.extents);
            car.AddComponent<VehicleFamilyVisual>().Initialize(familyId, sourceRenderers, colorableBodyRenderers,
                visualPivot, scale);
            return car;
        }

        /// <summary>
        /// Builds only the generated visual hierarchy used by an online snapshot client.
        /// It deliberately has no Rigidbody, WheelCollider, VehicleController, or collision
        /// components: the host is the sole simulation authority for online rounds.
        /// </summary>
        public static GameObject CreatePresentationProxy(Pose pose, VehicleFamilyId familyId = VehicleFamilyId.Touring) =>
            CreatePresentationVisual(pose, familyId, "OnlineVehiclePresentationProxy", true);

        internal static GameObject CreateMenuVisual(VehicleFamilyId familyId) =>
            CreatePresentationVisual(new Pose(Vector3.zero, Quaternion.identity), familyId, "Club car preview");

        private static GameObject CreatePresentationVisual(Pose pose, VehicleFamilyId familyId, string objectName,
            bool animateWheels = false)
        {
            if (!VehicleFamilyCatalog.IsDefined(familyId))
                throw new ArgumentOutOfRangeException(nameof(familyId), familyId, "Unknown vehicle family.");

            GameObject proxy = new GameObject(objectName);
            proxy.transform.SetPositionAndRotation(pose.position, pose.rotation);
            List<Renderer> sourceRenderers = new(10);
            List<Renderer> colorableBodyRenderers = new(8);
            Transform visualPivot = CreatePresentationPivot(proxy.transform);
            float scale = CreateSilhouette(visualPivot, familyId, sourceRenderers, colorableBodyRenderers,
                string.Empty, true);
            var wheelArt = LoadWheelArt(familyId);
            Transform[] proxyWheels = animateWheels ? new Transform[4] : null;
            Transform rig = LoadPhysicsPrefab().transform;
            // The proxy steering calculation expects rear then front for each side.
            string[] anchors = { "Wheel_RL", "Wheel_FL", "Wheel_RR", "Wheel_FR" };
            for (int i = 0; i < anchors.Length; i++)
            {
                WheelCollider suspension = rig.Find(anchors[i]).GetComponent<WheelCollider>();
                Vector3 anchor = VehicleModelPrefab.ScaleAxle(suspension.transform.localPosition + suspension.center,
                    scale / VehicleModelPrefab.DefaultScale);
                Transform wheel = CreateWheelArt(proxy.transform, wheelArt);
                wheel.localPosition = anchor + Vector3.up * (suspension.radius * (scale - 1f) -
                    suspension.suspensionDistance * (1f - suspension.suspensionSpring.targetPosition));
                wheel.localScale = Vector3.one * scale;
                if (proxyWheels != null) proxyWheels[i] = wheel;
            }
            VehicleFamilyVisual visual = proxy.AddComponent<VehicleFamilyVisual>();
            visual.Initialize(familyId, sourceRenderers, colorableBodyRenderers, visualPivot, scale);
            if (proxyWheels != null) visual.BindProxyWheels(proxyWheels, wheelArt.Tire.bounds.extents.y);
            return proxy;
        }

        /// <summary>
        /// Builds an inactive replacement silhouette while leaving the current visual and all root gameplay state intact.
        /// The caller may register <see cref="VehicleFamilyVisualReplacement.NewSourceRenderers"/> transactionally,
        /// then commit, or dispose to roll back.
        /// </summary>
        public static VehicleFamilyVisualReplacement PrepareFamilyVisualReplacement(GameObject vehicle,
            VehicleFamilyId familyId)
        {
            if (vehicle == null) throw new ArgumentNullException(nameof(vehicle));
            if (!VehicleFamilyCatalog.IsDefined(familyId))
                throw new ArgumentOutOfRangeException(nameof(familyId), familyId, "Unknown vehicle family.");

            VehicleFamilyVisual current = vehicle.GetComponent<VehicleFamilyVisual>();
            if (current == null || current.SourceRenderers.Count == 0)
                throw new InvalidOperationException("Only vehicles with a generated VehicleFamilyVisual can replace families.");
            for (int i = 0; i < current.SourceRenderers.Count; i++)
            {
                Renderer source = current.SourceRenderers[i];
                if (source == null || source.gameObject == vehicle || !source.transform.IsChildOf(vehicle.transform))
                    throw new InvalidOperationException("The current family visual no longer owns a valid child renderer.");
            }

            List<Renderer> stagedSources = new(10);
            List<Renderer> stagedColorable = new(8);
            try
            {
                float scale = CreateSilhouette(current.PresentationPivot, familyId, stagedSources, stagedColorable,
                    StagedPartPrefix, false);
                return new VehicleFamilyVisualReplacement(current, familyId, stagedSources, stagedColorable, scale);
            }
            catch
            {
                Transform pivot = current.PresentationPivot;
                for (int i = pivot.childCount - 1; i >= 0; i--)
                {
                    GameObject child = pivot.GetChild(i).gameObject;
                    if (child.name.StartsWith(StagedPartPrefix, StringComparison.Ordinal))
                        DestroyGeneratedObject(child);
                }
                throw;
            }
        }

        private static GameObject LoadPhysicsPrefab() =>
            Resources.Load<GameObject>(PhysicsPrefabResource) ??
            throw new InvalidOperationException($"Missing vehicle physics prefab Resources/{PhysicsPrefabResource}.");

        private static Transform CreatePresentationPivot(Transform vehicleRoot)
        {
            GameObject pivot = new GameObject("PresentationVisualPivot");
            pivot.transform.SetParent(vehicleRoot, false);
            return pivot.transform;
        }

        private static float CreateSilhouette(Transform parent, VehicleFamilyId familyId,
            List<Renderer> sourceRenderers, List<Renderer> colorableBodyRenderers, string namePrefix, bool active)
        {
            string folder = VehicleArtRoot + familyId + "/";
            VehicleModelPrefab prefab = Resources.Load<GameObject>(folder + "Model")?.GetComponent<VehicleModelPrefab>();
            VehicleArtDefinition art = prefab != null && prefab.Art != null
                ? prefab.Art
                : Resources.Load<VehicleArtDefinition>(folder + "Parts");
            float scale = prefab != null ? prefab.Scale : VehicleModelPrefab.DefaultScale;
            if (art == null || art.Parts.Count == 0)
                throw new InvalidOperationException($"Missing authored RC body parts for {familyId}.");

            foreach (VehicleArtDefinition.Part part in art.Parts)
            {
                string name = namePrefix + part.Mesh.name;
                Transform template = prefab != null ? prefab.transform.Find(part.Mesh.name) : null;
                Renderer renderer;
                if (template != null && template.TryGetComponent(out Renderer original))
                {
                    renderer = UnityEngine.Object.Instantiate(original, parent, false);
                    renderer.name = name;
                    renderer.transform.localPosition = template.localPosition * scale -
                        Vector3.up * VehicleModelPrefab.GroundOffset;
                    renderer.transform.localScale = template.localScale * scale;
                    SetPartColor(renderer, part.Color);
                    renderer.gameObject.SetActive(active);
                }
                else
                {
                    renderer = CreateArtPart(parent, name, part.Mesh, part.Color, active);
                    renderer.transform.localPosition = VehicleModelPrefab.ScalePoint(Vector3.zero, scale);
                    renderer.transform.localScale = Vector3.one * scale;
                }
                sourceRenderers.Add(renderer);
                if (part.TintWithDriver)
                {
                    colorableBodyRenderers.Add(renderer);
                    VehicleFamilyVisual.ConfigureClubPaint(renderer, part.Mesh, familyId);
                }
            }
            return scale;
        }

        private static Renderer CreateArtPart(Transform parent, string name, Mesh mesh, Color color,
            bool active = true)
        {
            if (mesh == null) throw new InvalidOperationException($"Missing authored RC mesh {name}.");
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            Renderer renderer = part.AddComponent<MeshRenderer>();
            ConfigurePartMaterial(renderer, color);
            part.SetActive(active);
            return renderer;
        }

        private static void ConfigurePartMaterial(Renderer renderer, Color color)
        {
            Material opaqueMaterial = Resources.Load<Material>(OpaqueMaterialResource);
            if (opaqueMaterial == null || opaqueMaterial.shader == null)
                throw new InvalidOperationException($"Missing player-safe vehicle material Resources/{OpaqueMaterialResource}.");
            renderer.sharedMaterial = opaqueMaterial;
            SetPartColor(renderer, color);
        }

        internal static void SetPartColor(Renderer renderer, Color color)
        {
            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", color);
            properties.SetColor("_Color", color);
            renderer.SetPropertyBlock(properties);
        }

        private static (Mesh Tire, Mesh Hub) LoadWheelArt(VehicleFamilyId familyId)
        {
            string folder = VehicleArtRoot + familyId + "/";
            Transform wheel = Resources.Load<GameObject>(folder + "Model")?.transform.Find("Wheel_FL/" + WheelVisualName);
            Mesh tire = wheel?.GetComponent<MeshFilter>()?.sharedMesh;
            Mesh hub = wheel?.Find(WheelHubName)?.GetComponent<MeshFilter>()?.sharedMesh;
            return (tire ?? Resources.Load<Mesh>(folder + "Tire") ?? Resources.Load<Mesh>(VehicleArtRoot + "Buggy/Tire"),
                hub ?? Resources.Load<Mesh>(folder + WheelHubName) ?? Resources.Load<Mesh>(VehicleArtRoot + "Buggy/WheelHub"));
        }

        internal static void ApplyWheelArt(GameObject vehicle, VehicleFamilyId familyId)
        {
            var wheelArt = LoadWheelArt(familyId);
            if (vehicle.TryGetComponent(out VehicleFamilyVisual visual))
                visual.SetProxyTireRadius(wheelArt.Tire.bounds.extents.y);
            if (vehicle.TryGetComponent(out VehicleController controller) && visual != null)
                controller.SetWheelVisualGeometry(visual.ModelScale, wheelArt.Tire.bounds.extents);
            foreach (MeshFilter filter in vehicle.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name == WheelVisualName)
                    VisualStyleController.SetImportedMesh(filter, wheelArt.Tire);
                else if (filter.name == WheelHubName)
                    VisualStyleController.SetImportedMesh(filter, wheelArt.Hub);
            }
        }

        internal static void RescalePresentation(VehicleFamilyVisual visual, float previousScale)
        {
            float scale = visual.ModelScale;
            if (scale == previousScale) return;

            float ratio = scale / previousScale;
            foreach (MeshFilter filter in visual.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name != WheelVisualName) continue;
                Transform wheel = filter.transform;
                if (wheel.parent.TryGetComponent(out WheelCollider collider))
                {
                    Transform axle = collider.transform;
                    axle.localPosition = VehicleModelPrefab.ScaleAxle(axle.localPosition, ratio);
                    wheel.localPosition += Vector3.up * (collider.radius * (scale - previousScale));
                }
                else
                    wheel.localPosition = VehicleModelPrefab.ScalePoint(wheel.localPosition, scale / previousScale);
                wheel.localScale = Vector3.one * scale;
            }
        }

        private static Transform CreateWheelArt(Transform parent, (Mesh Tire, Mesh Hub) art)
        {
            Transform tire = CreateArtPart(parent, WheelVisualName, art.Tire, VehicleModelPrefab.TireColor).transform;
            CreateArtPart(tire, WheelHubName, art.Hub, VehicleModelPrefab.HubColor);
            return tire;
        }

        internal static void DestroyGeneratedObject(UnityEngine.Object generated)
        {
            if (generated == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(generated);
            else UnityEngine.Object.DestroyImmediate(generated);
        }
    }
}
