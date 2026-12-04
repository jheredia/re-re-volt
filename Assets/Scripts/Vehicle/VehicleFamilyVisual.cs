using System;
using System.Collections.Generic;
using UnityEngine;

namespace Vehicle
{
    /// <summary>
    /// Runtime identity and explicit color targets for a generated family silhouette.
    /// Stage 7 lobby integration can recolor these renderers without hierarchy-name searches.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleFamilyVisual : MonoBehaviour
    {
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color BrakeGlow = new(.88f, .08f, .035f);

        private Renderer[] sourceRenderers = Array.Empty<Renderer>();
        private Renderer[] colorableBodyRenderers = Array.Empty<Renderer>();
        private IReadOnlyList<Renderer> sourceRenderersView = Array.Empty<Renderer>();
        private IReadOnlyList<Renderer> colorableBodyRenderersView = Array.Empty<Renderer>();
        private Transform presentationPivot;
        private VehicleController controller;
        private Renderer brakeLamp;
        private MaterialPropertyBlock brakeProperties;
        private bool braking;

        public VehicleFamilyId FamilyId { get; private set; } = VehicleFamilyId.Touring;
        /// <summary>Every renderer owned by the replaceable family silhouette. Wheel visuals are excluded.</summary>
        public IReadOnlyList<Renderer> SourceRenderers => sourceRenderersView;
        public IReadOnlyList<Renderer> ColorableBodyRenderers => colorableBodyRenderersView;
        public Transform PresentationPivot => presentationPivot;
        public float ModelScale { get; private set; } = 1f;

        internal void Initialize(VehicleFamilyId familyId, IReadOnlyList<Renderer> familySourceRenderers,
            IReadOnlyList<Renderer> colorableRenderers, Transform visualPivot, float modelScale)
        {
            if (!VehicleFamilyCatalog.IsDefined(familyId))
                throw new ArgumentOutOfRangeException(nameof(familyId), familyId, "Unknown vehicle family.");
            if (familySourceRenderers == null) throw new ArgumentNullException(nameof(familySourceRenderers));
            if (colorableRenderers == null) throw new ArgumentNullException(nameof(colorableRenderers));
            if (visualPivot == null || visualPivot == transform || !visualPivot.IsChildOf(transform))
                throw new ArgumentException("A family visual requires a child-only presentation pivot.", nameof(visualPivot));

            Renderer[] sourceCopy = CopyAndValidate(familySourceRenderers, nameof(familySourceRenderers));
            Renderer[] colorableCopy = CopyAndValidate(colorableRenderers, nameof(colorableRenderers));
            for (int i = 0; i < colorableCopy.Length; i++)
                if (Array.IndexOf(sourceCopy, colorableCopy[i]) < 0)
                    throw new ArgumentException("Every colorable body renderer must be a family source renderer.",
                        nameof(colorableRenderers));
            for (int i = 0; i < sourceCopy.Length; i++)
                if (!sourceCopy[i].transform.IsChildOf(visualPivot))
                    throw new ArgumentException("Every family renderer must be below the presentation pivot.",
                        nameof(familySourceRenderers));

            SetBrakeLamp(false);
            FamilyId = familyId;
            ModelScale = modelScale;
            sourceRenderers = sourceCopy;
            colorableBodyRenderers = colorableCopy;
            presentationPivot = visualPivot;
            sourceRenderersView = Array.AsReadOnly(sourceRenderers);
            colorableBodyRenderersView = Array.AsReadOnly(colorableBodyRenderers);
            brakeLamp = null;
            braking = false;
            if (familyId != VehicleFamilyId.Touring || !TryGetComponent(out controller)) return;
            foreach (Renderer renderer in sourceRenderers)
                if (renderer.name.EndsWith("Detail_TouringTaillights", StringComparison.Ordinal))
                {
                    brakeLamp = renderer;
                    brakeProperties ??= new MaterialPropertyBlock();
                    break;
                }
        }

        private void LateUpdate()
        {
            if (brakeLamp != null && controller != null)
                SetBrakeLamp(Time.timeScale > 0f && controller.AppliedBrakeFraction >= .2f);
        }

        private void OnDisable() => SetBrakeLamp(false);

        private void SetBrakeLamp(bool lit)
        {
            if (brakeLamp == null || lit == braking) return;
            braking = lit;
            brakeLamp.GetPropertyBlock(brakeProperties);
            brakeProperties.SetColor(EmissionColor, lit ? BrakeGlow : Color.black);
            brakeLamp.SetPropertyBlock(brakeProperties);
        }

        private static Renderer[] CopyAndValidate(IReadOnlyList<Renderer> renderers, string parameterName)
        {
            Renderer[] copy = new Renderer[renderers.Count];
            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    throw new ArgumentException("Vehicle family renderer collections cannot contain null.", parameterName);
                if (Array.IndexOf(copy, renderer, 0, i) >= 0)
                    throw new ArgumentException("Vehicle family renderer collections cannot contain duplicates.", parameterName);
                copy[i] = renderer;
            }
            return copy;
        }
    }
}
