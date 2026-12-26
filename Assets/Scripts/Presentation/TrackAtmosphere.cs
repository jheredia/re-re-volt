using AudioPresentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Presentation
{
    /// <summary>Venue lighting authored on the track root and applied by the front-end lighting owner.</summary>
    [DisallowMultipleComponent]
    public sealed class TrackAtmosphere : MonoBehaviour
    {
        internal enum InkReflectionStyle { OpenSky, CeilingStrips }

        [SerializeField] internal Vector3 sunEuler = new(45f, -30f, 0f);
        [SerializeField] internal Color sunColor = Color.white;
        [SerializeField, Min(0f)] internal float sunIntensity = 1.35f;
        [SerializeField, Range(0f, 1f)] internal float shadowStrength = .78f;
        [SerializeField] internal Color ambientSky = new(.48f, .52f, .6f);
        [SerializeField] internal Color ambientGround = new(.3f, .27f, .24f);
        [SerializeField] internal Color hazeColor = new(.52f, .6f, .67f);
        [SerializeField, Min(0f)] internal float hazeStart = 45f;
        [SerializeField, Min(0f)] internal float hazeEnd = 150f;
        [SerializeField] internal VenueAmbience ambience;
        [SerializeField] private Light[] inkFillFixtures;
        [Header("Ink Lighting")]
        [SerializeField, Range(0f, 1f)] internal float inkShadowTintStrength = .4f;
        [SerializeField, Range(0f, 1f)] internal float inkReflectionStrength = .26f;
        [SerializeField] internal InkReflectionStyle inkReflectionStyle;
        internal Light[] InkFillFixtures => inkFillFixtures;
    }

    /// <summary>Reuses the existing key light for the venue shown by every viewport on this peer.</summary>
    internal sealed class RaceLighting
    {
        private const int FixtureBudget = 5;
        private static readonly int HasFill = Shader.PropertyToID("_VenueInkHasFill");
        private static readonly int FillPositions = Shader.PropertyToID("_VenueInkFillPositions");
        private static readonly int FillColors = Shader.PropertyToID("_VenueInkFillColors");
        private static readonly int SkyTone = Shader.PropertyToID("_VenueInkSkyTone");
        private static readonly int GroundTone = Shader.PropertyToID("_VenueInkGroundTone");
        private static readonly int ReflectionTone = Shader.PropertyToID("_VenueInkReflectionTone");
        private static readonly int ReflectionStyle = Shader.PropertyToID("_VenueInkReflectionStyle");
        private readonly Vector4[] fillPositions = new Vector4[FixtureBudget];
        private readonly Vector4[] fillColors = new Vector4[FixtureBudget];
        private readonly Scene scene;
        private readonly Light sun;
        private readonly Quaternion sunRotation;
        private readonly float sunIntensity;
        private readonly float shadowStrength;
        private readonly Color sunColor;
        private readonly AmbientMode ambientMode;
        private readonly Color ambientSky, ambientEquator, ambientGround;
        private readonly bool fog;
        private readonly FogMode fogMode;
        private readonly Color fogColor;
        private readonly float fogStart, fogEnd;

        internal RaceLighting(Scene scene)
        {
            this.scene = scene;
            if (SceneManager.GetActiveScene() != scene) return;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent(out Light light) || light.type != LightType.Directional) continue;
                sun = light;
                sunRotation = light.transform.rotation;
                sunColor = light.color;
                sunIntensity = light.intensity;
                shadowStrength = light.shadowStrength;
                break;
            }
            ambientMode = RenderSettings.ambientMode;
            ambientSky = RenderSettings.ambientSkyColor;
            ambientEquator = RenderSettings.ambientEquatorColor;
            ambientGround = RenderSettings.ambientGroundColor;
            fog = RenderSettings.fog;
            fogMode = RenderSettings.fogMode;
            fogColor = RenderSettings.fogColor;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
        }

        internal void Apply(TrackAtmosphere atmosphere)
        {
            if (!scene.IsValid() || SceneManager.GetActiveScene() != scene) return;
            if (sun != null)
            {
                sun.transform.rotation = atmosphere != null ? Quaternion.Euler(atmosphere.sunEuler) : sunRotation;
                sun.color = atmosphere != null ? atmosphere.sunColor : sunColor;
                sun.intensity = atmosphere != null ? atmosphere.sunIntensity : sunIntensity;
                sun.shadowStrength = atmosphere != null ? atmosphere.shadowStrength : shadowStrength;
            }

            RenderSettings.ambientMode = atmosphere != null ? AmbientMode.Trilight : ambientMode;
            RenderSettings.ambientSkyColor = atmosphere != null ? atmosphere.ambientSky : ambientSky;
            RenderSettings.ambientEquatorColor = atmosphere != null
                ? Color.Lerp(atmosphere.ambientGround, atmosphere.ambientSky, .46f) : ambientEquator;
            RenderSettings.ambientGroundColor = atmosphere != null ? atmosphere.ambientGround : ambientGround;
            RenderSettings.fog = atmosphere != null ? atmosphere.hazeEnd > atmosphere.hazeStart : fog;
            RenderSettings.fogMode = atmosphere != null ? FogMode.Linear : fogMode;
            RenderSettings.fogColor = atmosphere != null ? atmosphere.hazeColor : fogColor;
            RenderSettings.fogStartDistance = atmosphere != null ? atmosphere.hazeStart : fogStart;
            RenderSettings.fogEndDistance = atmosphere != null ? atmosphere.hazeEnd : fogEnd;
            ApplyInkFixtureFill(atmosphere != null ? atmosphere.InkFillFixtures : null);
            ApplyInkLighting(atmosphere);
        }

        private static void ApplyInkLighting(TrackAtmosphere atmosphere)
        {
            if (atmosphere == null)
            {
                Shader.SetGlobalVector(SkyTone, Vector4.zero);
                Shader.SetGlobalVector(GroundTone, Vector4.zero);
                Shader.SetGlobalVector(ReflectionTone, Vector4.zero);
                Shader.SetGlobalFloat(ReflectionStyle, 0f);
                return;
            }

            Shader.SetGlobalVector(SkyTone, InkChroma(atmosphere.ambientSky, atmosphere.inkShadowTintStrength));
            Shader.SetGlobalVector(GroundTone, InkChroma(atmosphere.ambientGround, 0f));
            Color reflection = Color.Lerp(atmosphere.ambientSky, atmosphere.sunColor, .32f);
            Shader.SetGlobalVector(ReflectionTone, InkChroma(reflection, atmosphere.inkReflectionStrength));
            Shader.SetGlobalFloat(ReflectionStyle, (float)atmosphere.inkReflectionStyle);
        }

        private static Vector4 InkChroma(Color color, float strength)
        {
            Color tone = color.linear;
            float peak = Mathf.Max(.14f, Mathf.Max(tone.r, Mathf.Max(tone.g, tone.b)));
            return new Vector4(tone.r / peak, tone.g / peak, tone.b / peak, strength);
        }

        private void ApplyInkFixtureFill(Light[] fixtures)
        {
            int count = 0;
            if (fixtures != null)
            {
                foreach (Light fixture in fixtures)
                {
                    if (fixture == null || !fixture.isActiveAndEnabled || fixture.type != LightType.Point) continue;
                    Vector3 center = fixture.transform.position;
                    Color color = fixture.color.linear * Mathf.Min(.23f, fixture.intensity * .115f);
                    fillPositions[count] = new Vector4(center.x, center.y, center.z, 1f / Mathf.Max(1f, fixture.range * fixture.range));
                    fillColors[count] = new Vector4(color.r, color.g, color.b, 0f);
                    if (++count == FixtureBudget) break;
                }
                for (int i = count; i < FixtureBudget; i++) fillColors[i] = Vector4.zero;
                Shader.SetGlobalVectorArray(FillPositions, fillPositions);
                Shader.SetGlobalVectorArray(FillColors, fillColors);
            }
            Shader.SetGlobalFloat(HasFill, count > 0 ? 1f : 0f);
        }
    }
}
