using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Presentation
{
    /// <summary>Per-viewport lap and race clocks placed just beneath the driver's status badge.</summary>
    public sealed class RaceTimingDisplay
    {
        private readonly TextMeshProUGUI lap;
        private readonly TextMeshProUGUI race;
        private int lastLap = -1;
        private int lastRace = -1;
        private bool pointToPoint;

        private RaceTimingDisplay(TextMeshProUGUI lap, TextMeshProUGUI race)
        {
            this.lap = lap;
            this.race = race;
        }

        public string StatusText => pointToPoint ? race.text : lap.text + "   " + race.text;

        public static RaceTimingDisplay Create(RectTransform badge, int localPlayerCount, bool pointToPoint = false)
        {
            bool compact = localPlayerCount >= 3;
            var panel = new GameObject("Race Timing", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(badge.parent, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = badge.anchorMin;
            rect.anchorMax = badge.anchorMax;
            rect.pivot = badge.pivot;
            rect.anchoredPosition = badge.anchoredPosition + Vector2.down * (badge.sizeDelta.y + 4f);
            rect.sizeDelta = new Vector2(Mathf.Min(badge.sizeDelta.x, compact ? 252f : 312f), compact ? 30f : 36f);

            Image background = panel.GetComponent<Image>();
            background.color = new Color(.025f, .055f, .065f, .88f);
            background.raycastTarget = false;

            float fontSize = compact ? 16f : 20f;
            RaceTimingDisplay display = new(
                CreateClock(panel.transform, "Lap Time", fontSize, new Color(.99f, .78f, .33f), 0f),
                CreateClock(panel.transform, "Race Time", fontSize, Color.white, .5f));
            display.SetTimes(0f, 0f, pointToPoint);
            return display;
        }

        public void SetTimes(float lapSeconds, float raceSeconds, bool pointToPoint = false)
        {
            if (this.pointToPoint != pointToPoint)
            {
                this.pointToPoint = pointToPoint;
                lap.gameObject.SetActive(!pointToPoint);
                race.rectTransform.anchorMin = new Vector2(pointToPoint ? 0f : .5f, 0f);
                lastRace = -1;
            }
            int lapCentiseconds = pointToPoint ? lastLap : Centiseconds(lapSeconds);
            int raceCentiseconds = Centiseconds(raceSeconds);
            if (lastLap != lapCentiseconds)
            {
                lap.text = "LAP " + FormatCentiseconds(lapCentiseconds);
                lastLap = lapCentiseconds;
            }
            if (lastRace != raceCentiseconds)
            {
                race.text = (pointToPoint ? "ELAPSED " : "RACE ") + FormatCentiseconds(raceCentiseconds);
                lastRace = raceCentiseconds;
            }
        }

        public static string FormatTime(float seconds) => FormatCentiseconds(Centiseconds(seconds));

        private static TextMeshProUGUI CreateClock(Transform parent, string name, float size,
            Color color, float left)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            item.transform.SetParent(parent, false);
            RectTransform rect = item.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(left, 0f);
            rect.anchorMax = new Vector2(left + .5f, 1f);
            rect.offsetMin = new Vector2(10f, 0f);
            rect.offsetMax = new Vector2(-4f, 0f);

            var text = item.GetComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .65f;
            text.fontSizeMax = size;
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static int Centiseconds(float seconds)
        {
            if (float.IsNaN(seconds) || seconds <= 0f) return 0;
            return (int)Math.Min(int.MaxValue, Math.Round(seconds * 100d));
        }

        private static string FormatCentiseconds(int time) =>
            FormattableString.Invariant($"{time / 6000:00}:{time / 100 % 60:00}.{time % 100:00}");
    }
}
