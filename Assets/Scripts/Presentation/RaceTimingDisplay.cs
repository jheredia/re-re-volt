using System;
using TMPro;
using UnityEngine;

namespace Presentation
{
    /// <summary>One driver's current lap, session best, and finish clock.</summary>
    public sealed class RaceTimingDisplay
    {
        private static readonly Vector2 TopLeft = new(0, 1);
        private readonly RectTransform clocks, splitRule;
        private readonly TextMeshProUGUI title, race, lap, best, bestLabel, comparison;
        private readonly bool compact;
        private int lastLap = -1, lastRace = -1, lastFinish = -1, lastShownBest = -1;
        private bool pointToPoint;
        private int observedLaps, lapStart, bestLap, observedElapsed;
        private float comparisonUntil;

        internal int BestLapCentiseconds => bestLap;
        internal int LastLapCentiseconds { get; private set; }
        internal string BestLapTime => bestLap > 0 ? FormatCentiseconds(bestLap) : null;

        private RaceTimingDisplay(RectTransform clocks, RectTransform splitRule, TextMeshProUGUI title,
            TextMeshProUGUI race, TextMeshProUGUI lap, TextMeshProUGUI best, TextMeshProUGUI bestLabel,
            TextMeshProUGUI comparison, bool compact)
        {
            this.clocks = clocks;
            this.splitRule = splitRule;
            this.title = title;
            this.race = race;
            this.lap = lap;
            this.best = best;
            this.bestLabel = bestLabel;
            this.comparison = comparison;
            this.compact = compact;
        }

        public string StatusText => (lastFinish > 0 ? title.text + "   " : string.Empty) + (pointToPoint
            ? "ELAPSED " + FormatCentiseconds(lastRace)
            : "LAP " + FormatCentiseconds(lastLap) + "   RACE " + FormatCentiseconds(lastRace));

        internal static RaceTimingDisplay Create(Transform board, float width, bool compact)
        {
            var clocks = new GameObject("Clocks", typeof(RectTransform)).GetComponent<RectTransform>();
            clocks.SetParent(board, false);
            clocks.anchorMin = clocks.anchorMax = clocks.pivot = TopLeft;
            clocks.sizeDelta = new Vector2(width, 74);
            float inset = compact ? 12f : 15f;
            float column = (width - 2f * inset) * .5f;
            float labelSize = compact ? 16 : 18;
            float digitSize = compact ? 27 : 36;
            TextMeshProUGUI title = RaceHudView.Text("Timing Title", clocks, TopLeft, inset, -4,
                width - 2f * inset, 22, labelSize, ClubMenuView.Green);
            TextMeshProUGUI race = RaceHudView.Text("Race Time", clocks, TopLeft, inset, -25,
                width - 2f * inset, compact ? 40 : 52, compact ? 36 : 46, ClubMenuView.Ink);
            TextMeshProUGUI lap = RaceHudView.Text("Lap Time", clocks, TopLeft, inset, -26,
                column - 6f, compact ? 34 : 48, digitSize, ClubMenuView.Ink);
            TextMeshProUGUI bestLabel = RaceHudView.Text("Best Label", clocks, TopLeft, inset + column + 9f, -4,
                column - 9f, 22, labelSize, ClubMenuView.Green);
            bestLabel.text = "BEST LAP";
            TextMeshProUGUI best = RaceHudView.Text("Best Lap", clocks, TopLeft, inset + column + 9f, -26,
                column - 9f, compact ? 34 : 48, compact ? 24 : 30, ClubMenuView.Green);
            RectTransform splitRule = RaceHudView.Fill("Clock Divider", clocks, TopLeft, inset + column, -7,
                1.5f, compact ? 51 : 60, new Color32(185, 173, 135, 255));
            TextMeshProUGUI comparison = RaceHudView.Text("Lap Comparison", clocks, TopLeft, inset, compact ? -63 : -78,
                width - 2f * inset, compact ? 21 : 26, compact ? 18 : 23, ClubMenuView.Green);
            comparison.gameObject.SetActive(false);
            return new RaceTimingDisplay(clocks, splitRule, title, race, lap, best, bestLabel, comparison, compact);
        }

        internal void ObserveLap(int lapNumber, int totalLaps, int finish, float lapSeconds, float raceSeconds)
        {
            LastLapCentiseconds = 0;
            int elapsed = Centiseconds(raceSeconds);
            int completed = totalLaps <= 0 ? 0 : finish > 0 ? totalLaps : Mathf.Clamp(lapNumber - 1, 0, totalLaps);
            if (completed < observedLaps || elapsed < observedElapsed || totalLaps <= 0)
            {
                observedLaps = lapStart = bestLap = 0;
                comparisonUntil = 0f;
            }
            observedElapsed = elapsed;
            if (completed == observedLaps) return;

            int lineTime = finish > 0 ? elapsed : Centiseconds(Mathf.Max(0f, raceSeconds - lapSeconds));
            int duration = completed == observedLaps + 1 ? lineTime - lapStart : 0;
            observedLaps = completed;
            lapStart = lineTime;
            LastLapCentiseconds = Mathf.Max(0, duration);
            if (duration > 0 && (bestLap == 0 || duration < bestLap)) bestLap = duration;
        }

        internal void CompareLap(string label, bool faster)
        {
            comparison.text = label;
            comparison.color = faster ? ClubMenuView.Green : ClubMenuView.Rust;
            comparisonUntil = Time.unscaledTime + 2.25f;
        }

        internal float SetTimes(float lapSeconds, float raceSeconds, bool isPointToPoint, int finish, bool showProgress)
        {
            float top = showProgress ? (compact ? 37 : 47) : 8;
            var clockPosition = new Vector2(0, -top);
            if (clocks.anchoredPosition != clockPosition) clocks.anchoredPosition = clockPosition;
            if (pointToPoint != isPointToPoint || lastFinish != finish)
            {
                pointToPoint = isPointToPoint;
                lastFinish = finish;
                title.text = finish > 0 ? $"FINISHED #{finish}" : pointToPoint ? "ELAPSED" : "LAP TIME";
                bool lapMode = !pointToPoint && finish == 0;
                lap.gameObject.SetActive(lapMode);
                best.gameObject.SetActive(lapMode);
                bestLabel.gameObject.SetActive(lapMode);
                splitRule.gameObject.SetActive(lapMode);
                race.gameObject.SetActive(!lapMode);
            }
            int lapCentiseconds = Centiseconds(lapSeconds);
            int raceCentiseconds = Centiseconds(raceSeconds);
            if (lastLap != lapCentiseconds)
            {
                lastLap = lapCentiseconds;
                SetClock(lap, lastLap);
            }
            if (lastRace != raceCentiseconds)
            {
                lastRace = raceCentiseconds;
                SetClock(race, lastRace);
            }
            if (lastShownBest != bestLap)
            {
                lastShownBest = bestLap;
                if (bestLap > 0) SetClock(best, bestLap);
                else best.text = "--:--.--";
            }
            bool showComparison = finish == 0 && !pointToPoint && Time.unscaledTime < comparisonUntil;
            RaceHudView.Show(comparison.rectTransform, showComparison);
            return top + (compact ? 66 : 81) + (showComparison ? 23 : 0);
        }

        private static void SetClock(TextMeshProUGUI label, int time) =>
            label.SetText("{0:00}:{1:00}.{2:00}", time / 6000, time / 100 % 60, time % 100);

        public static string FormatTime(float seconds) => FormatCentiseconds(Centiseconds(seconds));

        internal static int Centiseconds(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0f) return 0;
            return (int)Math.Min(int.MaxValue, Math.Round(seconds * 100d));
        }

        private static string FormatCentiseconds(int time)
        {
            time = Mathf.Max(0, time);
            return FormattableString.Invariant($"{time / 6000:00}:{time / 100 % 60:00}.{time % 100:00}");
        }
    }
}
