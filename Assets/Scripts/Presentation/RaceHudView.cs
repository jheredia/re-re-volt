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
        private readonly RectTransform board, driver, statusPanel, item, calloutPanel;
        private readonly TextMeshProUGUI progress, driverText, status, countdown, weaponName, callout;
        private readonly TextMeshProUGUI venueTitle, raceBanner;
        private readonly RectTransform venuePanel, raceBannerPanel;
        private readonly Image[] startLamps = new Image[3];
        private float raceBannerUntil;
        private int lastFinish;
        private readonly Dictionary<WeaponKind, RawImage> weaponIcons = new();
        private readonly RaceTimingDisplay timing;
        private readonly RaceTelemetryDisplay telemetry;
        private readonly DriverPersonaDefinition persona;
        private readonly string playerTag;
        private readonly bool compact, split;
        private readonly float inset, boardWidth;
        private (int Lap, int Laps, int Position, int Field) lastProgress = (-1, -1, -1, -1);
        private WeaponKind lastWeapon = (WeaponKind)(-1);
        private VehicleFamilyId lastFamily = (VehicleFamilyId)(-1);
        private HandlingModelId lastHandling = (HandlingModelId)(-1);
        private float lastBoardHeight;
        private int lastCountdown = -2;

        public GameObject Root { get; }
        public bool HasPortrait { get; }
        public int BestLapCentiseconds => timing.BestLapCentiseconds;
        public string BestLapTime => timing.BestLapTime;

        public RaceHudView(Transform parent, string name, int playerIndex, int displayIndex,
            int localCount, DriverPortraitAtlas portraits)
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
            inset = compact ? 20 : 27;
            boardWidth = compact ? 316 : 350;
            playerTag = $"P{playerIndex + 1}";
            persona = DriverPersonaCatalog.GetForPlayerSlot(playerIndex);

            float driverWidth = compact ? 420 : 540;
            float driverHeight = compact ? 88 : 108;
            driver = Panel("WorkshopLabel", viewportRoot, TopLeft, inset, 0, driverWidth, driverHeight,
                ClubMenuView.Ink, ClubMenuView.Cream);
            Texture portrait = portraits?.GetTexture(persona.PortraitSheet);
            HasPortrait = portrait != null;
            float driverInset = 14;
            if (HasPortrait)
            {
                float size = compact ? 64 : 88;
                float padding = compact ? 12 : 10;
                RawImage image = Icon("HudPortrait_" + playerTag, driver, TopLeft, padding, -padding, size, size, portrait);
                image.uvRect = persona.PortraitUv;
                driverInset = size + 2 * padding;
            }
            driverText = Text("RaceData", driver, TopLeft, driverInset, 0, driverWidth - driverInset - 12,
                driverHeight, compact ? 28 : 32, ClubMenuView.Cream);
            driverText.textWrappingMode = compact ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
            Show(driver, false);

            board = Panel("Race Timing", viewportRoot, TopLeft, inset, -inset, boardWidth, 100,
                ClubMenuView.Cream, ClubMenuView.Ink);
            progress = Text("Race Progress", board, TopLeft, 14, -8, boardWidth - 28, 36,
                compact ? 27 : 31, ClubMenuView.Ink);
            if (compact)
            {
                driverText.enableAutoSizing = progress.enableAutoSizing = true;
                driverText.fontSizeMin = 18f;
                driverText.fontSizeMax = 28f;
                progress.fontSizeMin = 18f;
                progress.fontSizeMax = 27f;
            }
            timing = RaceTimingDisplay.Create(board, boardWidth, compact);

            statusPanel = Panel("Race Status", viewportRoot, TopLeft, inset, 0, compact ? 335 : 386, 40,
                ClubMenuView.Ink, ClubMenuView.Cream);
            status = Text("Status", statusPanel, TopLeft, 11, 0, statusPanel.sizeDelta.x - 22, 40,
                compact ? 25 : 27, ClubMenuView.Cream);
            Show(statusPanel, false);

            float itemWidth = compact ? 226 : 262;
            float itemHeight = compact ? 55 : 72;
            item = Panel("WeaponIdentity", viewportRoot, Vector2.zero, inset, inset, itemWidth, itemHeight,
                ClubMenuView.Ink, ClubMenuView.Cream);
            float iconSize = compact ? 41 : 54;
            float iconY = (itemHeight - iconSize) * .5f;
            foreach (WeaponDefinition weapon in WeaponCatalog.Pickups)
            {
                string node = weapon.Kind == WeaponKind.Oil ? "OilIcon" : weapon.Icon;
                RawImage icon = Icon(node, item, Vector2.zero, 9, iconY, iconSize, iconSize,
                    Resources.Load<Texture2D>("WeaponArt/" + weapon.Icon));
                icon.gameObject.SetActive(false);
                weaponIcons.Add(weapon.Kind, icon);
            }
            weaponName = Text("WeaponName", item, TopLeft, iconSize + 15, 0, itemWidth - iconSize - 25,
                itemHeight, compact ? 28 : 32, ClubMenuView.Cream);
            weaponName.enableAutoSizing = true;
            weaponName.fontSizeMin = 22;
            weaponName.fontSizeMax = compact ? 28 : 32;
            calloutPanel = Panel("Combat Feedback", viewportRoot, Vector2.zero, inset,
                inset + itemHeight + 10, compact ? 260 : 306, 40, ClubMenuView.Ink, ClubMenuView.Cream);
            callout = Text("Combat Callout", calloutPanel, TopLeft, 10, 0, calloutPanel.sizeDelta.x - 20,
                40, compact ? 24 : 27, ClubMenuView.Cream);
            SetItem(WeaponKind.None, null, true);

            telemetry = new RaceTelemetryDisplay(viewportRoot, BottomRight, inset, compact,
                ClubMenuView.Ink, ClubMenuView.Cream, Aqua, ShadedInk);

            countdown = Text("Countdown", viewportRoot, new Vector2(.5f, .62f), 0, 0,
                compact ? 222 : 340, compact ? 116 : 172, compact ? 86 : 130, ClubMenuView.Cream,
                TextAlignmentOptions.Center);
            var outline = countdown.gameObject.AddComponent<Outline>();
            outline.effectColor = ClubMenuView.Ink;
            outline.effectDistance = new Vector2(4, -4);
            float plaqueWidth = compact ? 334f : 596f;
            venuePanel = Panel("Starting Grid Title", viewportRoot, new Vector2(.5f, .82f), compact ? 69f : 0f, 0f,
                plaqueWidth, compact ? 54f : 70f, ClubMenuView.Ink, Aqua);
            venueTitle = Text("Venue", venuePanel, TopLeft, 12, -3, plaqueWidth - 24, compact ? 48 : 63,
                compact ? 28 : 39, ClubMenuView.Cream, TextAlignmentOptions.Center);
            venueTitle.enableAutoSizing = true;
            venueTitle.fontSizeMin = compact ? 20 : 27;
            venueTitle.fontSizeMax = compact ? 28 : 39;
            float bannerWidth = compact ? 250f : 320f;
            raceBannerPanel = Panel("Race Event", viewportRoot, new Vector2(.5f, .82f), compact ? 34f : 0f, 0, bannerWidth, 40,
                ClubMenuView.Ink, Aqua);
            raceBanner = Text("Race Event Text", raceBannerPanel, TopLeft, 7, 0, bannerWidth - 14, 40,
                compact ? 25 : 29, ClubMenuView.Cream, TextAlignmentOptions.Center);
            Show(raceBannerPanel, false);
            for (int i = 0; i < startLamps.Length; i++)
                startLamps[i] = Fill("Start Lamp", countdown.rectTransform, new Vector2(.5f, 0f),
                    (i - 1) * 24f, compact ? 7f : 10f, 17f, 5f, ShadedInk).GetComponent<Image>();
            SetCountdown(-1);
        }

        public void SetRace(int lap, int laps, int position, int field, int finishPosition,
            float lapSeconds, float elapsed, string message)
        {
            bool newBest = timing.ObserveLap(lap, laps, finishPosition, lapSeconds, elapsed);
            if (finishPosition > 0 && lastFinish == 0)
                ShowRaceEvent(finishPosition == 1 && field > 1 ? "RACE WINNER" : "FINISH", 1.7f);
            else if (finishPosition == 0 && laps > 1 && lap == laps && lastProgress.Lap == laps - 1)
                ShowRaceEvent("FINAL LAP", 1.5f);
            else if (newBest && lap > 2)
                ShowRaceEvent("BEST LAP", 1.35f);
            if (elapsed <= 0f && lastProgress.Lap > 1 && lap <= 1) raceBannerUntil = 0f;
            lastFinish = finishPosition;
            Show(raceBannerPanel, Time.unscaledTime < raceBannerUntil);

            var progressState = (lap, laps, position, field);
            if (lastProgress != progressState)
            {
                string place = field > 1 ? $"POS {position}/{field}" : string.Empty;
                string lapCount = laps > 0 ? $"LAP {Mathf.Clamp(lap, 1, laps)}/{laps}" : string.Empty;
                string summary = place.Length == 0 ? lapCount : lapCount.Length == 0 ? place : place + "  " + lapCount;
                progress.text = split ? (summary.Length == 0 ? playerTag : playerTag + "  " + summary) : summary;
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
            status.text = message ?? string.Empty;
            Show(statusPanel, !string.IsNullOrEmpty(message));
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

        private void ShowRaceEvent(string label, float duration)
        {
            raceBanner.text = label;
            raceBannerUntil = Time.unscaledTime + duration;
        }

        public void SetVenueTitle(string displayName)
        {
            venueTitle.text = displayName ?? string.Empty;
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

        public void SetItem(WeaponKind kind, string feedback, bool showItem)
        {
            if (lastWeapon != kind)
            {
                if (weaponIcons.TryGetValue(lastWeapon, out RawImage previous)) previous.gameObject.SetActive(false);
                if (weaponIcons.TryGetValue(kind, out RawImage current)) current.gameObject.SetActive(current.texture != null);
                weaponName.text = kind == WeaponKind.None ? "EMPTY" : CombatLabels.Name(kind);
                weaponName.color = kind == WeaponKind.None ? EmptyInk : ClubMenuView.Cream;
                lastWeapon = kind;
            }
            Show(item, showItem);
            callout.text = feedback ?? string.Empty;
            Show(calloutPanel, showItem && !string.IsNullOrEmpty(feedback));
        }

        public void SetTelemetry(float speedKph, float engineRpm) => telemetry.SetTelemetry(speedKph, engineRpm);

        public string StatusText =>
            (lastCountdown > 0 ? $"{playerTag}   START IN {lastCountdown}" : split ? progress.text : playerTag + "   " + progress.text) +
            "\n" + (statusPanel.gameObject.activeSelf ? status.text : string.Empty) +
            "\n" + timing.StatusText + "\n" + (item.gameObject.activeSelf ? weaponName.text : string.Empty) +
            (calloutPanel.gameObject.activeSelf ? "\n" + callout.text : string.Empty);

        private void PositionStatus()
        {
            float driverSpace = driver.gameObject.activeSelf ? driver.sizeDelta.y + 10 : 0;
            statusPanel.anchoredPosition = new Vector2(inset, -inset - lastBoardHeight - driverSpace - 10);
        }

        private static void Show(RectTransform rect, bool visible)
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
