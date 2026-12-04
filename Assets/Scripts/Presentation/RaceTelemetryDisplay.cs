using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Vehicle;

namespace Presentation
{
    /// <summary>Digital speed and a presentation-only engine tachometer for one viewport.</summary>
    internal sealed class RaceTelemetryDisplay
    {
        public const float MaximumSpeedKph = 320f;
        public const float MaximumEngineRpm = 9000f;
        private const int SegmentCount = 10;
        private static readonly Vector2 TopLeft = new(0, 1);
        private static readonly Color ShiftLamp = new Color32(243, 194, 106, 255);
        private static readonly Color LimitLamp = new Color32(250, 125, 103, 255);

        private readonly Image[] rpmSegments = new Image[SegmentCount];
        private readonly TextMeshProUGUI speedValue;
        private readonly TextMeshProUGUI engineValue;
        private readonly Color lit, unlit;
        private int lastSpeed = -1, lastEngineRpm = -1, lastLit = -1;

        internal RaceTelemetryDisplay(Transform viewport, Vector2 anchor, float inset, bool compact,
            Color ink, Color cream, Color accent, Color inactive)
        {
            float width = compact ? 214 : 312;
            float height = compact ? 92 : 133;
            Transform panel = RaceHudView.Panel("Race Telemetry", viewport, anchor, -inset, inset,
                width, height, ink, cream);
            speedValue = RaceHudView.Text("Speed Value", panel, TopLeft, 14, -5,
                compact ? 107 : 151, compact ? 64 : 87, compact ? 48 : 70, cream,
                TextAlignmentOptions.MidlineRight);
            speedValue.overflowMode = TextOverflowModes.Overflow;
            float unitX = compact ? 131 : 175;
            RaceHudView.Text("Speed Unit", panel, TopLeft, unitX, compact ? -11 : -21,
                width - unitX - 10, compact ? 39 : 49, compact ? 25 : 31, cream).text = "km/h";

            lit = accent;
            unlit = inactive;
            float stripWidth = compact ? width - 28 : 148;
            float pitch = stripWidth / SegmentCount;
            for (int i = 0; i < SegmentCount; i++)
            {
                RectTransform segment = RaceHudView.Fill("RPM Segment", panel, TopLeft, 14 + pitch * i,
                    compact ? -74 : -101, pitch - 3, compact ? 7 : 13, unlit);
                rpmSegments[i] = segment.GetComponent<Image>();
            }
            if (!compact)
                engineValue = RaceHudView.Text("Engine Value", panel, TopLeft, 169, -91, width - 179, 34, 22,
                    cream, TextAlignmentOptions.MidlineRight);
            SetTelemetry(0, ArcadeEngineTachometer.IdleRpm);
        }

        internal void SetTelemetry(float speedKph, float engineRpm)
        {
            float speed = Bounded(speedKph, MaximumSpeedKph);
            float rpm = Bounded(engineRpm, MaximumEngineRpm);
            int segments = Mathf.RoundToInt(rpm / MaximumEngineRpm * SegmentCount);
            if (segments != lastLit)
            {
                for (int i = 0; i < rpmSegments.Length; i++)
                {
                    Color lamp = i >= 9 ? LimitLamp : i >= 7 ? ShiftLamp : lit;
                    rpmSegments[i].color = i < segments ? lamp : unlit;
                }
                lastLit = segments;
            }
            int speedRounded = Mathf.RoundToInt(speed);
            if (speedRounded != lastSpeed)
            {
                speedValue.SetText("{0:0}", speedRounded);
                lastSpeed = speedRounded;
            }
            if (engineValue == null) return;
            int rpmRounded = Mathf.RoundToInt(rpm / 50f) * 50;
            if (rpmRounded == lastEngineRpm) return;
            engineValue.SetText("{0:0} RPM", rpmRounded);
            lastEngineRpm = rpmRounded;
        }

        private static float Bounded(float value, float maximum) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Clamp(value, 0f, maximum);
    }
}
