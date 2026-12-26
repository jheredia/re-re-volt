using UnityEngine;

namespace Presentation
{
    /// <summary>Declares how a scene renderer participates in the existing visual-style controller.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    public sealed class TrackAuthoringVisual : MonoBehaviour
    {
        [SerializeField] private bool outlineEligible;
        [SerializeField] private bool preserveSourceMaterial;
        [Min(0f)]
        [SerializeField] private float outlineWidth;

        public bool OutlineEligible => outlineEligible;
        public bool PreserveSourceMaterial => preserveSourceMaterial;
        public float OutlineWidth => outlineWidth;

        public void Configure(bool includeOutline, bool preserveMaterial = false, float width = 0f)
        {
            outlineEligible = includeOutline;
            preserveSourceMaterial = preserveMaterial;
            outlineWidth = width;
        }
    }
}
