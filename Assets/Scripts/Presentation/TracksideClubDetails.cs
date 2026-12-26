using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Presentation
{
    /// <summary>One venue notice with club lettering and a small set of cosmetic props moved by passing cars.</summary>
    [DisallowMultipleComponent]
    public sealed class TracksideClubDetails : MonoBehaviour
    {
        private const int MaximumReactiveProps = 12;
        private const float SampleInterval = .04f;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private string eventName;
        [SerializeField] private Vector3 placardPosition;
        [SerializeField] private Vector3 placardEuler = new(0f, 90f, 0f);
        [SerializeField] private Vector2 placardSize = new(3.2f, .72f);
        [SerializeField] private Color letteringAccent = new(.42f, .75f, .68f);
        [SerializeField] private VenuePlacardStyle placardStyle;
        [SerializeField] private MeshRenderer[] reactiveProps;

        private struct Prop
        {
            internal Transform Part;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Vector3 Hinge;
            internal Vector3 Center;
            internal float Phase, Breeze, Travel, Wake;
        }

        private readonly List<Prop> props = new(MaximumReactiveProps);
        private GameObject placardObject;
        private Mesh placardMesh;
        private Mesh movingMesh;
        private Material placardMaterial;
        private Texture2D paintPalette;
        private bool built;
        private float motion = 1f;
        private float nextSample;
        private float lastSample;

        internal void Activate()
        {
            if (built) return;
            built = true;
            if (!string.IsNullOrWhiteSpace(eventName))
            {
                try { BuildPlacard(); }
                catch (Exception error)
                {
                    if (placardObject != null) placardObject.SetActive(false);
                    Release(placardObject);
                    ReleasePlacardAssets();
                    Debug.LogWarning($"[Track] Club placard could not be created: {error.Message}", this);
                }
            }
            if (reactiveProps == null) return;
            foreach (MeshRenderer renderer in reactiveProps)
            {
                if (props.Count == MaximumReactiveProps) break;
                AddProp(renderer, .55f);
            }
        }

        internal void SetDensity(VfxDensityLevel density)
        {
            float next = density == VfxDensityLevel.Off ? 0f : density == VfxDensityLevel.Reduced ? .45f : 1f;
            if (next == motion) return;
            motion = next;
            if (motion == 0f) RestorePropPoses();
        }

        internal void ObserveRacer(Vector3 position, float speedKph)
        {
            if (!isActiveAndEnabled || motion <= 0f || speedKph < 12f) return;
            float speed = Mathf.InverseLerp(12f, 90f, speedKph);
            for (int i = 0; i < props.Count; i++)
            {
                Prop prop = props[i];
                float distanceSquared = (prop.Center - position).sqrMagnitude;
                if (distanceSquared >= 81f) continue;
                prop.Wake = Mathf.Max(prop.Wake, (1f - distanceSquared / 81f) * speed);
                props[i] = prop;
            }
        }

        private void AddProp(MeshRenderer renderer, float breeze, float travel = 3.2f, bool hingeAtOrigin = false)
        {
            if (renderer == null || renderer.isPartOfStaticBatch || renderer.GetComponentInChildren<Collider>(true) != null ||
                renderer.GetComponentInParent<Rigidbody>(true) != null || renderer.GetComponentInChildren<Rigidbody>(true) != null)
                return;
            Transform part = renderer.transform;
            foreach (Prop prop in props)
                if (prop.Part == part) return;
            Bounds local = renderer.localBounds;
            props.Add(new Prop
            {
                Part = part,
                Position = part.localPosition,
                Rotation = part.localRotation,
                Hinge = hingeAtOrigin ? Vector3.zero : Vector3.Scale(local.center + Vector3.up * local.extents.y, part.localScale),
                Center = renderer.bounds.center,
                Phase = props.Count * .87f,
                Breeze = breeze,
                Travel = travel
            });
        }

        private void LateUpdate()
        {
            if (props.Count == 0 || motion <= 0f || Time.timeScale <= 0f) return;
            float now = Time.time;
            if (now < nextSample) return;
            float delta = Mathf.Clamp(now - lastSample, 0f, .2f);
            nextSample = now + SampleInterval;
            lastSample = now;
            float damping = Mathf.Exp(-5f * delta);
            for (int i = 0; i < props.Count; i++)
            {
                Prop prop = props[i];
                if (prop.Part == null) continue;
                float angle = (Mathf.Sin(now * 2.2f + prop.Phase) * prop.Breeze +
                    Mathf.Sin(now * 13f + prop.Phase) * prop.Wake * prop.Travel) * motion;
                Quaternion rotation = prop.Rotation * Quaternion.Euler(angle, 0f, angle * .4f);
                Vector3 adjustment = prop.Rotation * prop.Hinge - rotation * prop.Hinge;
                prop.Part.SetLocalPositionAndRotation(prop.Position + adjustment, rotation);
                prop.Wake *= damping;
                props[i] = prop;
            }
        }

        private void BuildPlacard()
        {
            Shader shader = Shader.Find("ReReVolt/InkLit");
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (shader == null || font == null) return;

            paintPalette = VenuePlacardArt.CreatePalette(placardStyle, letteringAccent);
            placardMaterial = new Material(shader) { name = "Club placard paint" };
            placardMaterial.SetTexture(BaseMap, paintPalette);
            placardMaterial.SetColor(EmissionColor, new Color(.015f, .012f, .009f));
            placardMesh = VenuePlacardArt.CreateBoard(placardStyle, placardSize);
            MeshRenderer board = CreatePaintedRenderer("After Hours RC Club Placard", transform, placardMesh);
            placardObject = board.gameObject;
            board.transform.SetLocalPositionAndRotation(placardPosition, Quaternion.Euler(placardEuler));

            var lettering = new GameObject("Painted Club Lettering", typeof(RectTransform), typeof(TextMeshPro));
            lettering.transform.SetParent(board.transform, false);
            TextMeshPro label = lettering.GetComponent<TextMeshPro>();
            label.font = font;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = 1f;
            label.fontSizeMax = 6f;
            label.color = ClubMenuView.Cream;
            string accent = ColorUtility.ToHtmlStringRGB(letteringAccent);
            string siteNotice = VenuePlacardArt.SiteNotice(placardStyle);
            if (siteNotice == null)
            {
                lettering.transform.localPosition = Vector3.back * .016f;
                label.rectTransform.sizeDelta = placardSize * .91f;
                label.text = $"AFTER HOURS RC CLUB\n<color=#{accent}><size=74%>{eventName}</size></color>";
                AddProp(board, .18f);
            }
            else
            {
                lettering.transform.localPosition = new Vector3(-placardSize.x * .09f, 0f, -.019f);
                label.rectTransform.sizeDelta = Vector2.Scale(placardSize, new Vector2(.71f, .70f));
                label.text = $"<size=57%>AFTER HOURS RC CLUB</size>\n<color=#{accent}>{eventName}</color>\n<size=47%>{siteNotice}</size>";
                movingMesh = VenuePlacardArt.CreateMovingDetail(placardStyle, placardSize, out Vector3 detailPosition);
                if (movingMesh != null)
                {
                    MeshRenderer detail = CreatePaintedRenderer(movingMesh.name, board.transform, movingMesh);
                    detail.transform.localPosition = detailPosition;
                    AddProp(detail, .68f, travel: 7.2f, hingeAtOrigin: true);
                }
            }
            lettering.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            placardObject.AddComponent<NearCameraPresentationOccludable>().Configure(NearCameraOcclusionKind.Decoration);
        }

        private MeshRenderer CreatePaintedRenderer(string name, Transform parent, Mesh mesh)
        {
            var painted = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            painted.transform.SetParent(parent, false);
            painted.GetComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = painted.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = placardMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void RestorePropPoses()
        {
            for (int i = 0; i < props.Count; i++)
            {
                Prop prop = props[i];
                if (prop.Part != null) prop.Part.SetLocalPositionAndRotation(prop.Position, prop.Rotation);
                prop.Wake = 0f;
                props[i] = prop;
            }
        }

        private void OnDisable() => RestorePropPoses();

        private void OnDestroy() => ReleasePlacardAssets();

        private void ReleasePlacardAssets()
        {
            Release(placardMesh);
            Release(movingMesh);
            Release(placardMaterial);
            Release(paintPalette);
            placardMesh = movingMesh = null;
            placardMaterial = null;
            paintPalette = null;
        }

        private static void Release(Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying) Destroy(resource); else DestroyImmediate(resource);
        }
    }
}
