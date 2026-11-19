using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Presentation
{
    /// <summary>One screen-wide playtest display, shared by local and online views.</summary>
    [DisallowMultipleComponent]
    public sealed class PlaytestDiagnostics : MonoBehaviour
    {
        private const float SampleSeconds = 1f;
        private readonly float[] frameTimes = new float[1024];
        private int sampledFrames;
        private float sampleDuration;
        private TextMeshProUGUI timingLabel;
        private TextMeshProUGUI geometryLegend;
        private RaceDebugGeometry geometry;

        public bool TimingVisible => timingLabel != null && timingLabel.gameObject.activeInHierarchy;
        public bool GeometryVisible => geometry != null && geometry.enabled;

        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.f10Key.wasPressedThisFrame || keys.pKey.wasPressedThisFrame)
                    SetTimingVisible(!TimingVisible);
                if (keys.backquoteKey.wasPressedThisFrame || keys.hKey.wasPressedThisFrame)
                    SetGeometryVisible(!GeometryVisible);
            }

            if (!TimingVisible) return;
            float delta = Time.unscaledDeltaTime;
            if (delta <= 0f) return;
            frameTimes[sampledFrames++] = delta * 1000f;
            sampleDuration += delta;
            if (sampleDuration < SampleSeconds && sampledFrames < frameTimes.Length) return;

            Array.Sort(frameTimes, 0, sampledFrames);
            int percentile = Mathf.CeilToInt(sampledFrames * .95f) - 1;
            timingLabel.SetText("{0:0} FPS   {1:0.0} ms avg\nP95 {2:0.0} ms   MAX {3:0.0} ms",
                sampledFrames / sampleDuration, sampleDuration * 1000f / sampledFrames,
                frameTimes[percentile], frameTimes[sampledFrames - 1]);
            sampledFrames = 0;
            sampleDuration = 0f;
        }

        public void SetTimingVisible(bool visible)
        {
            if (!visible && timingLabel == null) return;
            EnsureUi();
            timingLabel.transform.parent.gameObject.SetActive(visible);
            sampledFrames = 0;
            sampleDuration = 0f;
            if (visible) timingLabel.SetText("Measuring frame time…");
        }

        public void SetGeometryVisible(bool visible)
        {
            if (geometry == null)
            {
                if (!visible) return;
                Shader shader = Resources.Load<Shader>("PlaytestDebugLines");
                if (shader == null)
                {
                    Debug.LogWarning("[Playtest] The race debug shader could not be loaded.", this);
                    return;
                }
                geometry = gameObject.AddComponent<RaceDebugGeometry>();
                geometry.Initialize(shader);
            }
            EnsureUi();
            geometry.enabled = visible;
            geometryLegend.transform.parent.gameObject.SetActive(visible);
        }

        private void EnsureUi()
        {
            if (timingLabel != null) return;
            var root = new GameObject("Playtest Diagnostics HUD", typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = .5f;

            timingLabel = CreatePanel(root.transform, "Frame Timing", Vector2.one,
                new Vector2(-12f, -12f), new Vector2(232f, 52f));
            geometryLegend = CreatePanel(root.transform, "Race Debug Legend", new Vector2(.5f, 0f),
                new Vector2(0f, 12f), new Vector2(530f, 28f));
            geometryLegend.SetText("<color=#51E5FF>Hitboxes</color>   <color=#9FFC64>AI line / target</color>   " +
                "<color=#FFD05A>Checkpoint</color>   <color=#F4A1FF>Recovery</color>");
            geometryLegend.transform.parent.gameObject.SetActive(false);
            timingLabel.transform.parent.gameObject.SetActive(false);
        }

        private static TextMeshProUGUI CreatePanel(Transform parent, string name, Vector2 anchor,
            Vector2 offset, Vector2 size)
        {
            var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            Image background = panel.GetComponent<Image>();
            background.color = new Color(.022f, .029f, .035f, .88f);
            background.raycastTarget = false;

            var textObject = new GameObject("Readout", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(panel.transform, false);
            var text = textObject.GetComponent<TextMeshProUGUI>();
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.sizeDelta = Vector2.zero;
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 16f;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            text.color = new Color(.92f, .97f, .98f);
            return text;
        }
    }
}
