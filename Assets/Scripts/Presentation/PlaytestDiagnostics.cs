using System;
using System.Globalization;
using System.Text;
using Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Vehicle;

namespace Presentation
{
    /// <summary>One screen-wide playtest display, shared by local and online views.</summary>
    [DisallowMultipleComponent]
    public sealed class PlaytestDiagnostics : MonoBehaviour
    {
        private const float SampleSeconds = 1f;
        private readonly float[] frameTimes = new float[1024];
        private readonly StringBuilder inputReadout = new(240);
        private int sampledFrames;
        private float sampleDuration;
        private TextMeshProUGUI timingLabel;
        private TextMeshProUGUI geometryLegend;
        private TextMeshProUGUI inputLabel;
        private TextMeshProUGUI captureLabel;
        private RaceDebugGeometry geometry;
        private GameBootstrap game;
        private Func<StringBuilder, int> onlineInputs;
        private PlaytestRunCapture.Context? onlineCaptureContext;
        private PlaytestRunCapture capture;
        private bool recording;
        private double hideCaptureStatusAt;
        private bool debugEnabled;

        public bool TimingVisible => timingLabel != null && timingLabel.gameObject.activeInHierarchy;
        public bool GeometryVisible => geometry != null && geometry.enabled;
        public bool InputVisible => inputLabel != null && inputLabel.gameObject.activeInHierarchy;
        public bool IsRecordingOnline => recording && capture.IsOnline;

        internal void Configure(GameBootstrap bootstrap) => game = bootstrap;
        public void SetOnlineInputSource(Func<StringBuilder, int> source) => onlineInputs = source;

        public void SetOnlineCaptureContext(bool isHost, string track, int humans, int bots)
        {
            if (recording) StopCapture();
            onlineCaptureContext = new PlaytestRunCapture.Context(isHost ? "host" : "joiner", track, humans, bots);
        }

        public void ClearOnlineCaptureContext()
        {
            if (IsRecordingOnline) StopCapture();
            onlineCaptureContext = null;
        }

        public void RecordOnlineSnapshot(double observedAt, ulong sequence, float raceSeconds, ulong rttMs,
            int payloadBytes, bool reliable, int nextCheckpoint, ulong acknowledgedInput, uint recoveryRevision)
        {
            if (IsRecordingOnline)
                capture.AddSnapshot(observedAt, sequence, raceSeconds, rttMs, payloadBytes, reliable,
                    nextCheckpoint, acknowledgedInput, recoveryRevision);
        }

        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.pKey.wasPressedThisFrame &&
                    (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed))
                    ToggleRunCapture();
                else if (keys.f10Key.wasPressedThisFrame || keys.pKey.wasPressedThisFrame)
                    SetTimingVisible(!TimingVisible);
                if (keys.backquoteKey.wasPressedThisFrame || keys.hKey.wasPressedThisFrame)
                    SetGeometryVisible(!debugEnabled);
            }

            if (hideCaptureStatusAt > 0 && Time.unscaledTimeAsDouble >= hideCaptureStatusAt)
            {
                hideCaptureStatusAt = 0;
                captureLabel.transform.parent.gameObject.SetActive(false);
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

        private void LateUpdate()
        {
            if (recording)
            {
                var players = game?.VehicleManager?.Players;
                int checkpoint = !capture.IsOnline && players != null && players.Count > 0
                    ? players[0].Racer.NextCheckpointIndex : -1;
                float raceSeconds = capture.IsOnline ? -1f : game?.RaceManager?.ElapsedTime ?? -1f;
                capture.AddFrame(raceSeconds, checkpoint);
                if (capture.AtLimit) StopCapture();
            }

            if (!debugEnabled || inputLabel == null) return;
            inputReadout.Clear().Append("DRIVE INPUT");
            int rows = onlineInputs != null ? onlineInputs(inputReadout) : AppendLocalInputs();
            RectTransform panel = (RectTransform)inputLabel.transform.parent;
            panel.gameObject.SetActive(rows != 0);
            if (rows == 0) return;
            panel.anchoredPosition = new Vector2(-12, TimingVisible ? -74 : -12);
            panel.sizeDelta = new Vector2(439, 30 + rows * 26);
            inputLabel.SetText(inputReadout);
        }

        private void ToggleRunCapture()
        {
            if (capture != null)
            {
                recording = false;
                try
                {
                    string saved = capture.Export();
                    capture = null;
                    Debug.Log("[Playtest] Exported run: " + saved);
                    ShowCaptureStatus("Run exported", 5);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Playtest] Run export failed: " + exception.Message);
                    ShowCaptureStatus("Export failed   Shift+P to retry");
                }
                return;
            }

            if (!onlineCaptureContext.HasValue &&
                game?.RaceManager?.CurrentState is not (RaceManager.RaceState.Countdown or RaceManager.RaceState.Racing))
            {
                ShowCaptureStatus("Enter a race to record", 5);
                return;
            }

            var context = onlineCaptureContext ?? new PlaytestRunCapture.Context("offline", game.ActiveTrackId,
                game.VehicleManager.Players.Count, game.AIManager.ActiveBotCount);
            capture = new PlaytestRunCapture(context, game?.VisualStyle?.Mode.ToString());
            recording = true;
            ShowCaptureStatus("Recording run   Shift+P to export");
        }

        private void StopCapture()
        {
            recording = false;
            ShowCaptureStatus("Run captured   Shift+P to export");
        }

        private void ShowCaptureStatus(string message, int seconds = 0)
        {
            EnsureUi();
            captureLabel ??= CreatePanel(timingLabel.transform.parent.parent, "Run Capture",
                new Vector2(.5f, 1f), new Vector2(0f, -12f), new Vector2(390f, 36f));
            captureLabel.SetText(message);
            captureLabel.transform.parent.gameObject.SetActive(true);
            hideCaptureStatusAt = seconds > 0 ? Time.unscaledTimeAsDouble + seconds : 0;
        }

        private int AppendLocalInputs()
        {
            if (game == null || game.RaceManager?.CurrentState is not (RaceManager.RaceState.Racing or RaceManager.RaceState.Countdown))
                return 0;
            foreach (LocalPlayer player in game.VehicleManager.Players)
            {
                var vehicle = player.Vehicle;
                AppendInput(inputReadout, player.PlayerIndex, vehicle.ThrottleInput, vehicle.SteerInput, vehicle.BrakeInput);
            }
            return game.VehicleManager.Players.Count;
        }

        public static void AppendInput(StringBuilder readout, int slot, float throttle, float steer, float brake)
        {
            readout.AppendFormat(CultureInfo.InvariantCulture,
                "\nP{0}   THR {1:+0;-0;0}%   STEER {2:+0;-0;0}%   BRK {3:0}%",
                slot + 1, throttle * 100f, steer * 100f, brake * 100f);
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
            debugEnabled = visible;
            if (!visible && timingLabel == null) return;
            if (visible && geometry == null)
            {
                Shader shader = Resources.Load<Shader>("PlaytestDebugLines");
                if (shader == null)
                    Debug.LogWarning("[Playtest] The race debug shader could not be loaded.", this);
                else
                {
                    geometry = gameObject.AddComponent<RaceDebugGeometry>();
                    geometry.Initialize(shader);
                }
            }
            EnsureUi();
            if (geometry != null) geometry.enabled = visible;
            geometryLegend.transform.parent.gameObject.SetActive(GeometryVisible);
            if (!visible) inputLabel.transform.parent.gameObject.SetActive(false);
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
            inputLabel = CreatePanel(root.transform, "Drive Input", Vector2.one,
                new Vector2(-12, -12), new Vector2(439, 56));
            inputLabel.fontSize = 20;
            inputLabel.alignment = TextAlignmentOptions.MidlineLeft;
            inputLabel.margin = new Vector4(10, 3, 8, 3);
            inputLabel.transform.parent.gameObject.SetActive(false);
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
