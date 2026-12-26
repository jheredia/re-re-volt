using System;
using System.Collections.Generic;
using Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Vehicle;
using Weapons;

namespace Presentation
{
    /// <summary>One owned driver's HUD. Local and online presenters supply the current race state.</summary>
    public sealed class RaceHudView
    {
        private static readonly Vector2 TopLeft = new(0, 1);
        private static readonly Vector2 BottomRight = new(1, 0);
        private static readonly Color Aqua = new Color32(124, 201, 188, 255);
        private static readonly Color ShadedInk = new Color32(29, 52, 43, 255);
        private static readonly Color EmptyInk = new Color32(164, 177, 157, 255);
        private readonly RectTransform board, driver, statusPanel, item, calloutPanel, spectator;
        private readonly Image itemLamp;
        private readonly TextMeshProUGUI progress, driverText, status, countdown, weaponName, callout;
        private readonly TextMeshProUGUI venueTitle, venueFormat, raceBanner;
        private readonly TextMeshProUGUI watchedName, watchedProgress;
        private readonly RectTransform venuePanel, raceBannerPanel;
        private readonly GameObject finishCheckers;
        private readonly Image[] startLamps = new Image[3];
        private float raceBannerStartedAt, raceBannerUntil;
        private float gainedPositionAt;
        private float sectorStartedAt;
        private int lastFinish, lastCheckpoint = -1, bannerPriority, gainedPosition;
        private readonly Dictionary<WeaponKind, RawImage> weaponIcons = new();
        private readonly RaceTimingDisplay timing;
        private readonly RaceTelemetryDisplay telemetry;
        private readonly RaceHudNavigation navigation;
        private readonly DriverPersonaDefinition persona;
        private readonly string playerTag;
        private readonly bool compact, split;
        private readonly float inset, boardWidth;
        private (int Lap, int Laps, int Position, int Field) lastProgress = (-1, -1, -1, -1);
        private (int Lap, int Laps, int Position, int Field) lastWatched;
        private WeaponKind lastWeapon = (WeaponKind)(-1);
        private VehicleFamilyId lastFamily = (VehicleFamilyId)(-1);
        private HandlingModelId lastHandling = (HandlingModelId)(-1);
        private float lastBoardHeight;
        private int lastCountdown = -2;
        private bool spectating, wrongWay;
        private float pickupUntil;
        private string pickupMessage, progressText = string.Empty;
        private int personalRecord;
        private int personalSplitRecord;
        private int shownTimingSplitLap;

        public GameObject Root { get; }
        public int BestLapCentiseconds => timing.BestLapCentiseconds;
        public string BestLapTime => timing.BestLapTime;
        public int RecordCandidateCentiseconds { get; private set; }
        public string PersonalBestResult => lastFinish == 0 || RecordCandidateCentiseconds <= 0 ? null :
            personalRecord == 0 ? "PERSONAL BEST SET" :
            RecordCandidateCentiseconds < personalRecord ? "NEW PERSONAL BEST" :
            "PB " + FormatDelta(RecordCandidateCentiseconds - personalRecord);

        public RaceHudView(Transform parent, string name, int playerIndex, int displayIndex,
            int localCount)
        {
            Root = new GameObject(name, typeof(RectTransform));
            RectTransform viewportRoot = (RectTransform)Root.transform;
            viewportRoot.SetParent(parent, false);
            Viewport viewport = LocalPlayerRules.GetViewport(localCount, displayIndex);
            viewportRoot.anchorMin = new Vector2(viewport.X, viewport.Y);
            viewportRoot.anchorMax = new Vector2(viewport.X + viewport.Width, viewport.Y + viewport.Height);
            viewportRoot.offsetMin = viewportRoot.offsetMax = Vector2.zero;

            split = localCount > 1;
            compact = localCount >= 3;
            inset = compact ? 18 : 25;
            boardWidth = compact ? 288 : 347;
            playerTag = $"P{playerIndex + 1}";
            persona = DriverPersonaCatalog.GetForPlayerSlot(playerIndex);

            float driverWidth = compact ? 288 : 347;
            float driverHeight = compact ? 61 : 68;
            driver = Panel("WorkshopLabel", viewportRoot, TopLeft, inset, 0, driverWidth, driverHeight,
                ClubMenuView.Green, ClubMenuView.Paper);
            Fill("Driver Ink Stripe", driver, TopLeft, 0, 0, 4, driverHeight, ClubMenuView.Orange);
            driverText = Text("RaceData", driver, TopLeft, 13, 0, driverWidth - 23,
                driverHeight, compact ? 23 : 27, ClubMenuView.Cream);
            Show(driver, false);

            board = Panel("Race Timing", viewportRoot, TopLeft, inset, -inset, boardWidth, 100,
                ClubMenuView.Cream, ClubMenuView.Paper);
            Fill("Timing Spine", board, TopLeft, 0, 0, 4, compact ? 36 : 44, ClubMenuView.Rust);
            progress = Text("Race Progress", board, TopLeft, 12, -1, boardWidth - 24, compact ? 36 : 44,
                compact ? 23 : 29, ClubMenuView.Ink);
            if (compact)
            {
                driverText.enableAutoSizing = progress.enableAutoSizing = true;
                driverText.fontSizeMin = 18f;
                driverText.fontSizeMax = 23f;
                progress.fontSizeMin = 18f;
                progress.fontSizeMax = 25f;
            }
            timing = RaceTimingDisplay.Create(board, boardWidth, compact);

            statusPanel = Panel("Race Status", viewportRoot, TopLeft, inset, 0, compact ? 335 : 386, 40,
                ClubMenuView.Ink, ClubMenuView.Cream);
            status = Text("Status", statusPanel, TopLeft, 11, 0, statusPanel.sizeDelta.x - 22, 40,
                compact ? 25 : 27, ClubMenuView.Cream);
            Show(statusPanel, false);

            spectator = Panel("Spectator", viewportRoot, TopLeft, inset, -inset, boardWidth, compact ? 102 : 120,
                ClubMenuView.Green, ClubMenuView.Paper);
            Text("Spectator Mode", spectator, TopLeft, 12, -4, boardWidth - 24, 23, 16, Aqua).text = "SPECTATING";
            watchedName = Text("Watched Racer", spectator, TopLeft, 12, -26, boardWidth - 24, compact ? 34 : 44,
                compact ? 25 : 32, ClubMenuView.Cream);
            watchedProgress = Text("Watched Progress", spectator, TopLeft, 12, compact ? -60 : -69, boardWidth - 24, 22,
                compact ? 17 : 21, ClubMenuView.Cream);
            Text("Next Racer", spectator, TopLeft, 12, compact ? -82 : -94, boardWidth - 24, 18, 15,
                Aqua).text = "TAB / RB   NEXT RACER";
            Show(spectator, false);

            float itemWidth = compact ? 226 : 262;
            float itemHeight = compact ? 60 : 75;
            item = Panel("WeaponIdentity", viewportRoot, Vector2.zero, inset, inset, itemWidth, itemHeight,
                ClubMenuView.Ink, ClubMenuView.Paper);
            itemLamp = Fill("Inventory Lamp", item, TopLeft, 0, 0, 4, itemHeight, ShadedInk).GetComponent<Image>();
            float iconSize = compact ? 43 : 54;
            float iconY = (itemHeight - iconSize) * .5f;
            foreach (WeaponDefinition weapon in WeaponCatalog.Pickups)
            {
                string node = weapon.Kind == WeaponKind.Oil ? "OilIcon" : weapon.Icon;
                RawImage icon = Icon(node, item, Vector2.zero, 9, iconY, iconSize, iconSize,
                    Resources.Load<Texture2D>("WeaponArt/" + weapon.Icon));
                icon.gameObject.SetActive(false);
                weaponIcons.Add(weapon.Kind, icon);
            }
            Text("Inventory Label", item, TopLeft, iconSize + 15, -4, itemWidth - iconSize - 25,
                21, compact ? 14 : 16, Aqua).text = "WEAPON";
            weaponName = Text("WeaponName", item, TopLeft, iconSize + 15, -20, itemWidth - iconSize - 25,
                itemHeight - 24, compact ? 25 : 31, ClubMenuView.Cream);
            weaponName.enableAutoSizing = true;
            weaponName.fontSizeMin = 22;
            weaponName.fontSizeMax = compact ? 28 : 32;
            calloutPanel = Panel("Combat Feedback", viewportRoot, Vector2.zero, inset,
                inset + itemHeight + 10, compact ? 260 : 306, 40, ClubMenuView.Ink, ClubMenuView.Cream);
            callout = Text("Combat Callout", calloutPanel, TopLeft, 10, 0, calloutPanel.sizeDelta.x - 20,
                40, compact ? 24 : 27, ClubMenuView.Cream);
            callout.enableAutoSizing = true;
            callout.fontSizeMin = 18;
            callout.fontSizeMax = compact ? 24 : 27;
            SetItem(WeaponKind.None, null, false);

            telemetry = new RaceTelemetryDisplay(viewportRoot, BottomRight, inset, compact,
                ClubMenuView.Ink, ClubMenuView.Cream, Aqua, ShadedInk);
            navigation = new RaceHudNavigation(viewportRoot, inset, split);

            countdown = Text("Countdown", viewportRoot, new Vector2(.5f, .62f), 0, 0,
                compact ? 222 : 340, compact ? 116 : 172, compact ? 86 : 130, ClubMenuView.Cream,
                TextAlignmentOptions.Center);
            var outline = countdown.gameObject.AddComponent<Outline>();
            outline.effectColor = ClubMenuView.Ink;
            outline.effectDistance = new Vector2(4, -4);
            float plaqueWidth = compact ? 334f : 596f;
            venuePanel = Panel("Starting Grid Title", viewportRoot, new Vector2(.5f, .82f), compact ? 69f : 0f, 0f,
                plaqueWidth, compact ? 66f : 86f, ClubMenuView.Ink, Aqua);
            venueTitle = Text("Venue", venuePanel, TopLeft, 12, -3, plaqueWidth - 24, compact ? 38 : 47,
                compact ? 28 : 39, ClubMenuView.Cream, TextAlignmentOptions.Center);
            venueTitle.enableAutoSizing = true;
            venueTitle.fontSizeMin = compact ? 20 : 27;
            venueTitle.fontSizeMax = compact ? 28 : 39;
            venueFormat = Text("Race Format", venuePanel, TopLeft, 12, compact ? -42 : -51,
                plaqueWidth - 24, compact ? 17 : 24, compact ? 15 : 22, Aqua, TextAlignmentOptions.Center);
            float bannerWidth = compact ? 278f : 382f;
            raceBannerPanel = Panel("Race Event", viewportRoot, new Vector2(.5f, .82f), compact ? 34f : 0f, 0, bannerWidth, 40,
                ClubMenuView.Ink, Aqua);
            raceBanner = Text("Race Event Text", raceBannerPanel, TopLeft, 7, 0, bannerWidth - 14, 40,
                compact ? 25 : 29, ClubMenuView.Cream, TextAlignmentOptions.Center);
            raceBanner.enableAutoSizing = true;
            raceBanner.fontSizeMin = compact ? 15 : 18;
            raceBanner.fontSizeMax = compact ? 25 : 29;
            finishCheckers = new GameObject("Finish Checkers", typeof(RectTransform));
            finishCheckers.transform.SetParent(raceBannerPanel, false);
            var checks = (RectTransform)finishCheckers.transform;
            checks.anchorMin = Vector2.zero;
            checks.anchorMax = Vector2.one;
            checks.offsetMin = checks.offsetMax = Vector2.zero;
            Color gold = new Color32(255, 221, 151, 255);
            for (int column = 0; column < 3; column++)
            {
                float y = -13f - (column % 2) * 7f;
                Fill("Left Check", checks, TopLeft, 9f + column * 7f, y, 7f, 7f, gold);
                Fill("Right Check", checks, TopLeft, bannerWidth - 16f - column * 7f, y, 7f, 7f, gold);
            }
            finishCheckers.SetActive(false);
            Show(raceBannerPanel, false);
            for (int i = 0; i < startLamps.Length; i++)
                startLamps[i] = Fill("Start Lamp", countdown.rectTransform, new Vector2(.5f, 0f),
                    (i - 1) * 24f, compact ? 7f : 10f, 17f, 5f, ShadedInk).GetComponent<Image>();
            SetCountdown(-1);
        }

        public void SetRace(int lap, int laps, int position, int field, int finishPosition,
            float lapSeconds, float elapsed, string message, int nextCheckpoint = -1, int checkpointCount = 0,
            bool hasTimingSplit = false, int timingSplitLap = 0, float timingSplitSeconds = 0f)
        {
            if (elapsed <= 0f)
            {
                raceBannerUntil = sectorStartedAt = 0f;
                gainedPosition = 0;
                shownTimingSplitLap = 0;
            }
            int previousBest = timing.BestLapCentiseconds;
            timing.ObserveLap(lap, laps, finishPosition, lapSeconds, elapsed);
            RecordCandidateCentiseconds = laps > 0 ? timing.BestLapCentiseconds :
                finishPosition > 0 ? RaceTimingDisplay.Centiseconds(elapsed) : 0;
            if (lap != lastProgress.Lap || nextCheckpoint < lastCheckpoint) sectorStartedAt = 0f;
            if (finishPosition > 0 && lastFinish == 0)
                ShowRaceEvent(finishPosition == 1 && field > 1 ? "RACE WINNER" : "FINISH", 2.3f, 3);
            else if (finishPosition == 0 && laps > 1 && lap == laps && lastProgress.Lap == laps - 1)
                ShowRaceEvent("FINAL LAP", 1.5f, 2);
            if (finishPosition == 0 && timing.LastLapCentiseconds > 0)
            {
                int benchmark = personalRecord > 0 ? personalRecord : previousBest;
                if (benchmark > 0)
                {
                    string delta = FormatDelta(timing.LastLapCentiseconds - benchmark);
                    string comparison = personalRecord > 0 ? "PB" : "BEST";
                    timing.CompareLap($"{delta}  VS {comparison}", timing.LastLapCentiseconds <= benchmark);
                }
                else if (lap > 2) ShowRaceEvent("BEST LAP", 1.35f, 2);
            }

            if (finishPosition == 0 && elapsed > 0f)
            {
                if (hasTimingSplit)
                {
                    if (timingSplitLap == lap && timingSplitLap > shownTimingSplitLap)
                    {
                        shownTimingSplitLap = timingSplitLap;
                        int split = RaceTimingDisplay.Centiseconds(timingSplitSeconds);
                        string delta = personalSplitRecord > 0 ? "  " + FormatDelta(split - personalSplitRecord) + " PB" : string.Empty;
                        ShowRaceEvent("SPLIT " + RaceTimingDisplay.FormatTime(timingSplitSeconds) + delta, 2.25f, 2);
                    }
                }
                else ShowSectorSplit(lap, nextCheckpoint, checkpointCount, laps == 0 ? elapsed : lapSeconds);
                ShowPositionGain(position, field);
            }
            lastFinish = finishPosition;
            lastCheckpoint = nextCheckpoint;
            Show(raceBannerPanel, !spectating && !wrongWay && Time.unscaledTime < raceBannerUntil);

            var progressState = (lap, laps, position, field);
            if (lastProgress != progressState)
            {
                string place = field > 1 && position > 0 ? $"POS {position}/{field}" : string.Empty;
                string lapCount = laps > 0 ? $"LAP {Mathf.Clamp(lap, 1, laps)}/{laps}" : string.Empty;
                string summary = place.Length == 0 ? lapCount : lapCount.Length == 0 ? place : place + "  " + lapCount;
                progressText = split ? (summary.Length == 0 ? playerTag : playerTag + "  " + summary) : summary;
                string styled = place.Length == 0 ? lapCount : lapCount.Length == 0 ? $"<color=#9A3E28>{place}</color>" :
                    $"<color=#9A3E28>{place}</color>    {lapCount}";
                progress.text = split ? (styled.Length == 0 ? playerTag : playerTag + "  " + styled) : styled;
                progress.gameObject.SetActive(progress.text.Length != 0);
                lastProgress = progressState;
            }

            float height = timing.SetTimes(lapSeconds, elapsed, laps == 0, finishPosition, progress.gameObject.activeSelf);
            if (lastBoardHeight != height)
            {
                board.sizeDelta = new Vector2(boardWidth, height);
                driver.anchoredPosition = new Vector2(inset, -inset - height - 10);
                lastBoardHeight = height;
                PositionStatus();
            }
            string label = message ?? string.Empty;
            if (status.text != label) status.text = label;
            Show(statusPanel, !spectating && label.Length != 0);
        }

        public void SetPersonalRecord(int centiseconds, int splitCentiseconds = 0)
        {
            personalRecord = Mathf.Max(0, centiseconds);
            personalSplitRecord = Mathf.Max(0, splitCentiseconds);
        }

        private static string FormatDelta(int delta) => FormattableString.Invariant($"{delta * .01f:+0.00;-0.00;0.00}s");

        public void SetCourse(CameraCourseGuide course) => navigation.SetCourse(course);

        public void SetNavigation(Vector3 position, Vector3 velocity, int checkpoint,
            IReadOnlyList<Vector3> opponents, float elapsed, bool visible, bool alerts)
        {
            if (!visible) navigation.Hide();
            wrongWay = visible && navigation.Update(position, velocity, checkpoint, opponents, elapsed, alerts);
            Show(raceBannerPanel, !spectating && !wrongWay && Time.unscaledTime < raceBannerUntil);
        }

        public void SetSpectator(string name, int lap = 0, int laps = 0, int position = 0, int field = 0)
        {
            spectating = !string.IsNullOrEmpty(name);
            Show(spectator, spectating);
            Show(board, !spectating);
            telemetry.SetVisible(!spectating);
            if (!spectating) return;
            if (watchedName.text != name) watchedName.text = name;
            var watched = (lap, laps, position, field);
            if (lastWatched != watched)
            {
                lastWatched = watched;
                watchedProgress.text = laps > 0 ? $"POS {position}/{field}   LAP {Mathf.Clamp(lap, 1, laps)}/{laps}" :
                    $"POS {position}/{field}";
            }
            Show(statusPanel, false);
            Show(raceBannerPanel, false);
        }

        public void SetDriver(VehicleFamilyId family, HandlingModelId handling, bool visible)
        {
            if (lastFamily != family || lastHandling != handling)
            {
                driverText.text = $"{playerTag}  {persona.Callsign}\n" +
                    $"{VehicleFamilyCatalog.GetPublicLabel(family)}  ·  {HandlingModelCatalog.GetPublicLabel(handling)}";
                lastFamily = family;
                lastHandling = handling;
            }
            if (driver.gameObject.activeSelf == visible) return;
            Show(driver, visible);
            PositionStatus();
        }

        private void ShowSectorSplit(int lap, int nextCheckpoint, int checkpointCount, float clock)
        {
            if (checkpointCount < 3 || lap != lastProgress.Lap || lastCheckpoint < 0 ||
                nextCheckpoint <= lastCheckpoint) return;
            int first = Mathf.CeilToInt(checkpointCount / 3f);
            int second = Mathf.CeilToInt(checkpointCount * 2f / 3f);
            bool skippedFirst = lastCheckpoint < first && nextCheckpoint >= second;
            int sector = lastCheckpoint < second && nextCheckpoint >= second ? 2 :
                lastCheckpoint < first && nextCheckpoint >= first ? 1 : 0;
            if (sector == 0) return;
            // A snapshot may skip a checkpoint. Use its race clock for feedback and keep lap records separate.
            if (!skippedFirst && (sector == 1 || sectorStartedAt > 0f))
                ShowRaceEvent($"SECTOR {sector}   {RaceTimingDisplay.FormatTime(Mathf.Max(0f, clock - sectorStartedAt))}", 1.25f, 1);
            sectorStartedAt = clock;
        }

        private void ShowPositionGain(int position, int field)
        {
            if (field < 2 || position <= 0) return;
            if (lastProgress.Position > 0 && position < lastProgress.Position)
            {
                gainedPosition = position;
                gainedPositionAt = Time.unscaledTime + .35f;
            }
            if (gainedPosition == 0) return;
            if (position > gainedPosition) gainedPosition = 0;
            else if (Time.unscaledTime >= gainedPositionAt)
            {
                ShowRaceEvent($"UP TO P{position}", 1.2f, 1);
                gainedPosition = 0;
            }
        }

        private void ShowRaceEvent(string label, float duration, int priority)
        {
            if (Time.unscaledTime < raceBannerUntil && bannerPriority >= priority) return;
            raceBanner.text = label;
            raceBanner.color = priority == 3 ? new Color32(255, 221, 151, 255) : ClubMenuView.Cream;
            finishCheckers.SetActive(priority == 3);
            bannerPriority = priority;
            raceBannerStartedAt = Time.unscaledTime;
            raceBannerUntil = raceBannerStartedAt + duration;
        }

        public void SetVenueTitle(string displayName, int laps = 0)
        {
            venueTitle.text = displayName ?? string.Empty;
            venueFormat.text = laps > 0 ? $"CLUB GRID  /  {laps} {(laps == 1 ? "LAP" : "LAPS")}" : "CLUB GRID  /  POINT-TO-POINT";
            Show(venuePanel, lastCountdown > 0 && venueTitle.text.Length > 0);
        }

        public void SetCountdown(int number)
        {
            if (lastCountdown == number) return;
            countdown.text = number > 0 ? number.ToString() : number == 0 ? "GO!" : string.Empty;
            countdown.gameObject.SetActive(number >= 0);
            for (int i = 0; i < startLamps.Length; i++)
                startLamps[i].color = number == 0 ? Aqua :
                    i < Mathf.Clamp(4 - number, 0, startLamps.Length) ? ClubMenuView.Cream : ShadedInk;
            Show(venuePanel, number > 0 && venueTitle.text.Length > 0);
            lastCountdown = number;
        }

        public void SetItem(WeaponKind kind, string feedback, bool showItem, bool announcePickup = false)
        {
            float now = Time.unscaledTime;
            if (lastWeapon != kind)
            {
                if (weaponIcons.TryGetValue(lastWeapon, out RawImage previous)) previous.gameObject.SetActive(false);
                if (weaponIcons.TryGetValue(kind, out RawImage current)) current.gameObject.SetActive(current.texture != null);
                weaponName.text = kind == WeaponKind.None ? "EMPTY" : CombatLabels.Name(kind);
                weaponName.color = kind == WeaponKind.None ? EmptyInk : ClubMenuView.Cream;
                if (announcePickup && kind != WeaponKind.None)
                {
                    pickupMessage = weaponName.text + " PICKED UP";
                    pickupUntil = now + 1.3f;
                }
                lastWeapon = kind;
            }
            bool pickup = now < pickupUntil;
            string label = feedback ?? (pickup ? pickupMessage : string.Empty);
            if (callout.text != label) callout.text = label;
            showItem &= !spectating;
            Show(item, showItem);
            Show(calloutPanel, showItem && label.Length > 0);
            if (!showItem) pickupUntil = 0f;
        }

        public void Tick(float now)
        {
            if (!Root.activeInHierarchy) return;
            if (item.gameObject.activeInHierarchy)
            {
                Color target = lastWeapon == WeaponKind.None ? ShadedInk : Aqua;
                float pulse = lastWeapon == WeaponKind.None ? 0f : Mathf.Clamp01((pickupUntil - now - .91f) / .39f);
                itemLamp.color = Color.Lerp(target, ClubMenuView.Orange, pulse);
            }
            if (!raceBannerPanel.gameObject.activeSelf) return;
            if (now >= raceBannerUntil)
            {
                Show(raceBannerPanel, false);
                return;
            }
            float age = now - raceBannerStartedAt;
            float slide = 1f - Mathf.Clamp01(age / .14f);
            Vector2 position = new(compact ? 34f : 0f, 6f * slide * slide);
            if (raceBannerPanel.anchoredPosition != position) raceBannerPanel.anchoredPosition = position;
        }

        public void SetTelemetry(float speedKph, float engineRpm) => telemetry.SetTelemetry(speedKph, engineRpm);

        public string StatusText =>
            (lastCountdown > 0 ? $"{playerTag}   START IN {lastCountdown}" : split ? progressText : playerTag + "   " + progressText) +
            "\n" + status.text +
            "\n" + timing.StatusText + "\n" + (item.gameObject.activeSelf ? weaponName.text : string.Empty) +
            (calloutPanel.gameObject.activeSelf ? "\n" + callout.text : string.Empty);

        private void PositionStatus()
        {
            float driverSpace = driver.gameObject.activeSelf ? driver.sizeDelta.y + 10 : 0;
            statusPanel.anchoredPosition = new Vector2(inset, -inset - lastBoardHeight - driverSpace - 10);
        }

        internal static void Show(RectTransform rect, bool visible)
        {
            if (rect.gameObject.activeSelf != visible) rect.gameObject.SetActive(visible);
        }

        internal static RectTransform Fill(string name, Transform parent, Vector2 anchor,
            float x, float y, float width, float height, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            Place(image.rectTransform, parent, anchor, x, y, width, height);
            image.color = color;
            image.raycastTarget = false;
            return image.rectTransform;
        }

        internal static RectTransform Panel(string name, Transform parent, Vector2 anchor,
            float x, float y, float width, float height, Color fill, Color border)
        {
            RectTransform rect = Fill(name, parent, anchor, x, y, width, height, fill);
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = border;
            outline.effectDistance = new Vector2(2.5f, -2.5f);
            return rect;
        }

        internal static TextMeshProUGUI Text(string name, Transform parent, Vector2 anchor, float x, float y,
            float width, float height, float size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            Place(text.rectTransform, parent, anchor, x, y, width, height);
            text.color = color;
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static RawImage Icon(string name, Transform parent, Vector2 anchor,
            float x, float y, float width, float height, Texture texture)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            Place(image.rectTransform, parent, anchor, x, y, width, height);
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        private static void Place(RectTransform rect, Transform parent, Vector2 anchor, float x, float y, float width, float height)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
