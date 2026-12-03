using System;
using TMPro;
using UnityEngine;

namespace Presentation
{
    /// <summary>Race and current-lap times displayed on one driver's timing card.</summary>
    public sealed class RaceTimingDisplay
    {
        private static readonly Vector2 TopLeft = new(0, 1);
        private readonly RectTransform clocks;
        private readonly TextMeshProUGUI title, race, lap;
        private readonly bool compact;
        private int lastLap = -1, lastRace = -1, lastFinish = -1;
        private bool pointToPoint;
        private string lapTime, raceTime;

        private RaceTimingDisplay(RectTransform clocks, TextMeshProUGUI title, TextMeshProUGUI race,
            TextMeshProUGUI lap, bool compact)
        {
            this.clocks = clocks;
            this.title = title;
            this.race = race;
            this.lap = lap;
            this.compact = compact;
        }

        public string StatusText => (lastFinish > 0 ? title.text + "   " : string.Empty) + (pointToPoint
            ? "ELAPSED " + raceTime
            : "LAP " + lapTime + "   RACE " + raceTime);

        internal static RaceTimingDisplay Create(Transform board, float width, bool compact)
        {
            var clocks = new GameObject("Clocks", typeof(RectTransform)).GetComponent<RectTransform>();
            clocks.SetParent(board, false);
            clocks.anchorMin = clocks.anchorMax = clocks.pivot = TopLeft;
            clocks.sizeDelta = new Vector2(width, 101);
            TextMeshProUGUI title = RaceHudView.Text("Timing Title", clocks, TopLeft, 14, 0,
                width - 76, 33, compact ? 22 : 25, ClubMenuView.Ink);
            TextMeshProUGUI race = RaceHudView.Text("Race Time", clocks, TopLeft, 14, -27,
                width - 28, compact ? 56 : 70, compact ? 43 : 56, ClubMenuView.Ink);
            TextMeshProUGUI lap = RaceHudView.Text("Lap Time", clocks, TopLeft, 15, -96,
                width - 30, 35, 26, ClubMenuView.Ink);
            title.overflowMode = race.overflowMode = lap.overflowMode = TextOverflowModes.Overflow;
            for (int i = 0; i < 6; i++)
                RaceHudView.Fill("Checker", clocks, TopLeft, width - 61 + i * 8, -4 - (i % 2) * 8,
                    8, 8, ClubMenuView.Ink);
            return new RaceTimingDisplay(clocks, title, race, lap, compact);
        }

        internal float SetTimes(float lapSeconds, float raceSeconds, bool isPointToPoint, int finish, bool showProgress)
        {
            float top = showProgress ? 43 : 11;
            clocks.anchoredPosition = new Vector2(0, -top);
            if (pointToPoint != isPointToPoint || lastFinish != finish)
            {
                pointToPoint = isPointToPoint;
                lastFinish = finish;
                title.text = finish > 0 ? $"FINISHED #{finish}" : pointToPoint ? "ELAPSED" : "RACE TIME";
                lap.gameObject.SetActive(!pointToPoint && !compact && finish == 0);
            }
            int lapCentiseconds = Centiseconds(lapSeconds);
            int raceCentiseconds = Centiseconds(raceSeconds);
            if (lastLap != lapCentiseconds)
            {
                lapTime = FormatCentiseconds(lapCentiseconds);
                lap.text = "LAP TIME  " + lapTime;
                lastLap = lapCentiseconds;
            }
            if (lastRace != raceCentiseconds)
            {
                raceTime = FormatCentiseconds(raceCentiseconds);
                race.text = raceTime;
                lastRace = raceCentiseconds;
            }
            return top + (lap.gameObject.activeSelf ? 135 : compact ? 88 : 102);
        }

        public static string FormatTime(float seconds) => FormatCentiseconds(Centiseconds(seconds));

        private static int Centiseconds(float seconds)
        {
            if (float.IsNaN(seconds) || seconds <= 0f) return 0;
            return (int)Math.Min(int.MaxValue, Math.Round(seconds * 100d));
        }

        private static string FormatCentiseconds(int time) =>
            FormattableString.Invariant($"{time / 6000:00}:{time / 100 % 60:00}.{time % 100:00}");
    }
}
