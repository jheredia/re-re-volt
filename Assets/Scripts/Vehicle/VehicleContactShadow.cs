using UnityEngine;
using UnityEngine.Rendering;

namespace Vehicle
{
    /// <summary>Draws one soft ground patch from an existing support sample.</summary>
    internal static class VehicleContactShadow
    {
        private static readonly int Opacity = Shader.PropertyToID("_ContactOpacity");
        private static Material material;
        private static Mesh quad;

        internal static void Draw(Transform car, Vector3 point, Vector3 normal, float modelScale,
            ref MaterialPropertyBlock properties)
        {
            if (normal.y < .55f || Vector3.Dot(car.up, normal) < .4f) return;
            float height = Vector3.Dot(car.position - point, normal);
            float lift = Mathf.InverseLerp(.46f, .68f, height);
            if (height < .12f || lift >= 1f) return;
            if (material == null) material = Resources.Load<Material>("VehicleArt/ContactShadow");
            if (quad == null) quad = Resources.Load<Mesh>("VehicleArt/ContactShadowQuad");
            if (material == null || quad == null) return;

            Vector3 center = car.position - normal * (height - .009f);
            Quaternion rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(car.forward, normal), normal);
            float size = modelScale / VehicleModelPrefab.DefaultScale * (1f + .2f * lift);
            var matrix = Matrix4x4.TRS(center, rotation, new Vector3(.43f, 1f, .66f) * size);
            properties ??= new MaterialPropertyBlock();
            properties.SetFloat(Opacity, .27f * (1f - lift));
            var render = new RenderParams(material)
            {
                layer = car.gameObject.layer,
                worldBounds = new Bounds(center, Vector3.one * 1.45f * size),
                matProps = properties,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off
            };
            Graphics.RenderMesh(render, quad, 0, matrix);
        }
    }
}
