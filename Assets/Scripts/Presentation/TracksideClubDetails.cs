using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Presentation
{
    /// <summary>One authored club placard and a small set of cosmetic props moved by passing cars.</summary>
    [DisallowMultipleComponent]
    public sealed class TracksideClubDetails : MonoBehaviour
    {
        private const int MaximumReactiveProps = 12;
        private const float SampleInterval = .04f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private string eventName;
        [SerializeField] private Vector3 placardPosition;
        [SerializeField] private Vector3 placardEuler = new(0f, 90f, 0f);
        [SerializeField] private Vector2 placardSize = new(3.2f, .72f);
        [SerializeField] private Color letteringAccent = new(.42f, .75f, .68f);
        [SerializeField] private MeshRenderer[] reactiveProps;

        private struct Prop
        {
            internal Transform Part;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Vector3 Hinge;
            internal Vector3 Center;
            internal float Phase, Breeze, Wake;
        }

        private readonly List<Prop> props = new(MaximumReactiveProps);
        private GameObject placardObject;
        private Mesh placardMesh;
        private Material placardMaterial;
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
                    Release(placardMesh);
                    Release(placardMaterial);
                    placardMesh = null;
                    placardMaterial = null;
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

        private void AddProp(MeshRenderer renderer, float breeze)
        {
            if (renderer == null || renderer.isPartOfStaticBatch || renderer.GetComponentInChildren<Collider>(true) != null)
                return;
            Transform part = renderer.transform;
            Bounds local = renderer.localBounds;
            props.Add(new Prop
            {
                Part = part,
                Position = part.localPosition,
                Rotation = part.localRotation,
                Hinge = Vector3.Scale(local.center + Vector3.up * local.extents.y, part.localScale),
                Center = renderer.bounds.center,
                Phase = props.Count * .87f,
                Breeze = breeze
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
            for (int i = 0; i < props.Count; i++)
            {
                Prop prop = props[i];
                if (prop.Part == null) continue;
                float angle = (Mathf.Sin(now * 2.2f + prop.Phase) * prop.Breeze +
                    Mathf.Sin(now * 13f + prop.Phase) * prop.Wake * 3.2f) * motion;
                Quaternion rotation = prop.Rotation * Quaternion.Euler(angle, 0f, angle * .21f);
                Vector3 adjustment = prop.Rotation * prop.Hinge - rotation * prop.Hinge;
                prop.Part.SetLocalPositionAndRotation(prop.Position + adjustment, rotation);
                prop.Wake *= Mathf.Exp(-5f * delta);
                props[i] = prop;
            }
        }

        private void BuildPlacard()
        {
            Shader shader = Shader.Find("ReReVolt/InkLit");
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (shader == null || font == null) return;

            var board = new GameObject("After Hours RC Club Placard", typeof(MeshFilter), typeof(MeshRenderer));
            placardObject = board;
            board.transform.SetParent(transform, false);
            board.transform.SetLocalPositionAndRotation(placardPosition, Quaternion.Euler(placardEuler));
            float halfWidth = placardSize.x * .5f;
            float halfHeight = placardSize.y * .5f;
            placardMesh = new Mesh
            {
                name = "Club placard face",
                vertices = new[]
                {
                    new Vector3(-halfWidth, -halfHeight, 0f), new Vector3(-halfWidth, halfHeight, 0f),
                    new Vector3(halfWidth, halfHeight, 0f), new Vector3(halfWidth, -halfHeight, 0f)
                },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            placardMesh.RecalculateNormals();
            placardMesh.RecalculateBounds();
            board.GetComponent<MeshFilter>().sharedMesh = placardMesh;
            placardMaterial = new Material(shader) { name = "Club placard enamel" };
            placardMaterial.SetColor(BaseColor, new Color(.045f, .082f, .071f));
            placardMaterial.SetColor(EmissionColor, new Color(.013f, .023f, .019f));
            MeshRenderer renderer = board.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = placardMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var lettering = new GameObject("Painted Club Lettering", typeof(RectTransform), typeof(TextMeshPro));
            lettering.transform.SetParent(board.transform, false);
            lettering.transform.localPosition = Vector3.back * .016f;
            TextMeshPro label = lettering.GetComponent<TextMeshPro>();
            label.font = font;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = 1f;
            label.fontSizeMax = 6f;
            label.rectTransform.sizeDelta = placardSize * .91f;
            label.color = ClubMenuView.Cream;
            label.text = $"AFTER HOURS RC CLUB\n<color=#{ColorUtility.ToHtmlStringRGB(letteringAccent)}><size=74%>{eventName}</size></color>";
            lettering.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            board.AddComponent<NearCameraPresentationOccludable>().Configure(NearCameraOcclusionKind.Decoration);
            AddProp(renderer, .18f);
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

        private void OnDestroy()
        {
            Release(placardMesh);
            Release(placardMaterial);
        }

        private static void Release(Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying) Destroy(resource); else DestroyImmediate(resource);
        }
    }
}
