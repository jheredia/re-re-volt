using UnityEngine;

namespace Vehicle
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class VehicleModelPrefab : MonoBehaviour
    {
        public const float DefaultScale = .5625f;
        public const float GroundOffset = .45f;

        internal static readonly Color TireColor = new(.035f, .045f, .055f);
        internal static readonly Color HubColor = new(.24f, .24f, .23f);

        [SerializeField] private VehicleArtDefinition art;

        internal VehicleArtDefinition Art => art;
        internal float Scale => Mathf.Max(.01f, transform.localScale.x);

        internal static Vector3 ScalePoint(Vector3 point, float scale) =>
            (point + Vector3.up * GroundOffset) * scale - Vector3.up * GroundOffset;

        internal static Vector3 ScaleWheelCenter(Transform vehicle, Vector3 center, float radius,
            float oldScale, float scale)
        {
            Vector3 up = vehicle.up;
            Vector3 planarOffset = Vector3.ProjectOnPlane(center - vehicle.position, up);
            return center + planarOffset * (scale / oldScale - 1f) + up * (radius * (scale - oldScale));
        }

        private void OnEnable()
        {
            if (art == null) return;
            foreach (VehicleArtDefinition.Part part in art.Parts)
            {
                if (part.Mesh == null) continue;
                Transform child = transform.Find(part.Mesh.name);
                if (child != null && child.TryGetComponent(out Renderer renderer))
                    PrototypeVehicleFactory.SetPartColor(renderer, part.Color);
            }

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name == "WheelVisual") PrototypeVehicleFactory.SetPartColor(renderer, TireColor);
                else if (renderer.name == "WheelHub") PrototypeVehicleFactory.SetPartColor(renderer, HubColor);
            }
        }
    }
}
