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
        private const int SegmentCount = 12;
        private static readonly Vector2 TopLeft = new(0, 1);
        private static readonly Color ShiftLamp = new Color32(243, 194, 106, 255);
        private static readonly Color LimitLamp = new Color32(250, 125, 103, 255);

        private readonly Image[] rpmSegments = new Image[SegmentCount];
        private readonly RectTransform panel;
        private readonly TextMeshProUGUI speedValue;
        private readonly TextMeshProUGUI engineValue;
        private readonly Color lit, unlit;
        private int lastSpeed = -1, lastEngineRpm = -1, lastLit = -1;

        internal RaceTelemetryDisplay(Transform viewport, Vector2 anchor, float inset, bool compact,
            Color ink, Color cream, Color accent, Color inactive)
        {
            float width = compact ? 202 : 274;
            float height = compact ? 97 : 134;
            panel = RaceHudView.Panel("Race Telemetry", viewport, anchor, -inset, inset,
                width, height, ink, ClubMenuView.Paper);
            RaceHudView.Fill("Instrument Screen", panel, TopLeft, 8, -8, width - 16, compact ? 57 : 78,
                new Color32(17, 49, 38, 255));
            speedValue = RaceHudView.Text("Speed Value", panel, TopLeft, 12, -5,
                compact ? 116 : 152, compact ? 61 : 85, compact ? 52 : 71, cream,
                TextAlignmentOptions.MidlineRight);
            speedValue.overflowMode = TextOverflowModes.Overflow;
            float unitX = compact ? 139 : 184;
            RaceHudView.Text("Speed Unit", panel, TopLeft, unitX, compact ? -17 : -23,
                width - unitX - 10, compact ? 34 : 48, compact ? 21 : 27, accent).text = "km/h";
            RaceHudView.Text("Tach Label", panel, TopLeft, 12, compact ? -65 : -86, 52, 21,
                compact ? 14 : 17, accent).text = "RPM";

            lit = accent;
            unlit = inactive;
            float stripWidth = width - 22;
            float pitch = stripWidth / SegmentCount;
            for (int i = 0; i < SegmentCount; i++)
            {
                float segmentHeight = compact ? 7 + i * .36f : 10 + i * .48f;
                RectTransform segment = RaceHudView.Fill("RPM Segment", panel, TopLeft, 12 + pitch * i,
                    (compact ? -89 : -124) + segmentHeight, pitch - 3, segmentHeight, unlit);
                rpmSegments[i] = segment.GetComponent<Image>();
            }
            if (!compact)
                engineValue = RaceHudView.Text("Engine Value", panel, TopLeft, 97, -85, width - 109, 24, 18,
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
                    Color lamp = i >= 11 ? LimitLamp : i >= 9 ? ShiftLamp : lit;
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
            engineValue.SetText("{0:0}", rpmRounded);
            lastEngineRpm = rpmRounded;
        }

        internal void SetVisible(bool visible) => RaceHudView.Show(panel, visible);

        private static float Bounded(float value, float maximum) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Clamp(value, 0f, maximum);
    }
}
