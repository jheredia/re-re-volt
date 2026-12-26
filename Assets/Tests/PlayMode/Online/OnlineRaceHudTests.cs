using System.Collections;
using NUnit.Framework;
using Presentation;
using ReReVolt.Online.Contracts;
using ReReVolt.Online.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Weapons;
using TMPro;

namespace ReReVolt.Tests.Online
{
    public sealed class OnlineRaceHudTests
    {
        [UnityTest]
        public IEnumerator CompactHudFitsTheTimingSplitAndPersonalBestDelta()
        {
            var canvasObject = new GameObject("Compact timing HUD", typeof(Canvas));
            try
            {
                var view = new RaceHudView(canvasObject.transform, "Driver HUD", 0, 0, 4);
                view.SetPersonalRecord(30000, 12000);
                view.SetRace(1, 0, 1, 4, 0, 240f, 240f, null,
                    hasTimingSplit: true, timingSplitLap: 1, timingSplitSeconds: 239.12f);
                yield return null;
                var banner = view.Root.transform.Find("Race Event/Race Event Text").GetComponent<TextMeshProUGUI>();
                banner.ForceMeshUpdate();
                Assert.That(banner.text, Does.Contain("+119.12s PB"));
                Assert.That(banner.isTextTruncated, Is.False);
            }
            finally { Object.Destroy(canvasObject); }
        }

        [UnityTest]
        public IEnumerator LocalHudShowsOnlyOwnedRacersFromRoundSnapshotsAndCleansUp()
        {
            var holder = new GameObject("Online HUD test");
            var hud = holder.AddComponent<OnlineRaceHud>();
            var roster = new LobbySnapshot
            {
                Epoch = 71,
                Round = 2,
                TrackId = TrackCatalog.Default.Id,
                Phase = OnlinePhase.Countdown,
                Racers = new[]
                {
                    new LobbyRacer { Id = 11, Peer = "host", Slot = 0 },
                    new LobbyRacer { Id = 12, Peer = "host", Slot = 1 },
                    new LobbyRacer { Id = 13, Peer = "friend", Slot = 0 }
                }
            };
            try
            {
                hud.Initialize(roster, "host", spectatorTarget: id => id == 11 ? 13u : 0u);
                Assert.That(hud.LocalLabelCount, Is.EqualTo(2));
                Assert.That(hud.TryGetLocalStatus(13, out _), Is.False,
                    "A remote peer must not get a local HUD label.");
                var countdown = Snapshot(roster, DrivingPhase.Countdown);
                countdown.Countdown = 3;
                hud.ApplySnapshot(countdown);
                Transform firstViewport = holder.transform.Find("Online Race HUD/Online Viewport 1");
                Assert.That(firstViewport.Find("WorkshopLabel").gameObject.activeInHierarchy, Is.True);
                Assert.That(firstViewport.Find("WorkshopLabel/HudPortrait_P1"), Is.Null);
                Assert.That(hud.TryGetLocalStatus(11, out string first), Is.True);
                Assert.That(first, Does.Contain("P1   START IN 3"));
                Assert.That(first, Does.Contain("LAP 00:00.00"));
                Assert.That(hud.TryGetLocalStatus(12, out string second), Is.True);
                Assert.That(second, Does.Contain("P2   START IN 3"));

                var racing = Snapshot(roster, DrivingPhase.Racing);
                racing.Elapsed = 63.4f;
                racing.Racers[0].CompletedLaps = 1;
                racing.Racers[0].LapElapsed = 11.4f;
                racing.Racers[1].LapElapsed = racing.Elapsed;
                racing.Racers[0].PositionInRace = 2;
                racing.Racers[0].HeldWeapon = WeaponKind.Bolt;
                hud.ApplySnapshot(racing);
                Assert.That(firstViewport.Find("WorkshopLabel").gameObject.activeSelf, Is.False);
                Assert.That(firstViewport.Find("WeaponIdentity/FireworkIcon").gameObject.activeSelf, Is.True);
                Assert.That(hud.TryGetLocalStatus(11, out first), Is.True);
                Assert.That(first, Does.Contain("LAP 2/" + TrackCatalog.Default.LapCount));
                Assert.That(first, Does.Contain("POS 2/3"));
                Assert.That(first, Does.Contain("LAP 00:11.40"));
                Assert.That(first, Does.Contain("RACE 01:03.40"));
                Assert.That(first, Does.Contain("FIREWORK"));
                Assert.That(first, Does.Contain("FIREWORK PICKED UP"));
                Assert.That(hud.TryGetLocalStatus(12, out second), Is.True);
                Assert.That(second, Does.Contain("P2"));
                Assert.That(second, Does.Contain("LAP 01:03.40"));

                racing.CombatEvents = new[] { new DrivingCombatEvent
                {
                    Id = 1, ShooterId = 11, TargetId = 12, Weapon = WeaponKind.Bolt,
                    Kind = DrivingCombatEventKind.Hit
                } };
                hud.ApplySnapshot(racing);
                Assert.That(hud.TryGetLocalStatus(11, out first), Is.True);
                Assert.That(first, Does.Contain("HIT!"));
                Assert.That(first, Does.Contain("LAP 00:11.40"));
                Assert.That(hud.TryGetLocalStatus(12, out second), Is.True);
                Assert.That(second, Does.Contain("FIREWORK HIT"));
                racing.CombatEvents = new[] { new DrivingCombatEvent
                {
                    Id = 2, ShooterId = 11, Weapon = WeaponKind.Bolt,
                    Kind = DrivingCombatEventKind.WorldImpact
                } };
                hud.ApplySnapshot(racing);
                Assert.That(hud.TryGetLocalStatus(11, out first), Is.True);
                Assert.That(first, Does.Contain("BLOCKED"));

                racing.Racers[0].FinishPosition = 1;
                racing.Racers[0].FinishTime = 63.4f;
                racing.Racers[0].LapElapsed = 23.4f;
                racing.Elapsed = 70f;
                hud.ApplySnapshot(racing);
                Assert.That(hud.TryGetLocalStatus(11, out first), Is.True);
                Assert.That(first, Does.Contain("TAB/RB NEXT"));
                Assert.That(firstViewport.Find("Spectator/Watched Racer").GetComponent<TextMeshProUGUI>().text,
                    Is.EqualTo("RACER 13"));
                Assert.That(firstViewport.Find("Race Telemetry").gameObject.activeSelf, Is.False);
                Assert.That(first, Does.Contain("LAP 00:23.40"));
                Assert.That(first, Does.Contain("RACE 01:03.40"));

                string accepted = first;
                racing.Epoch++;
                hud.ApplySnapshot(racing);
                Assert.That(hud.TryGetLocalStatus(11, out first), Is.True);
                Assert.That(first, Is.EqualTo(accepted), "A different session must not repaint local status.");

                var result = Snapshot(roster, DrivingPhase.Results);
                result.Racers[0].FinishPosition = 1;
                result.Racers[0].FinishTime = 73.2f;
                hud.ApplySnapshot(result);
                Assert.That(hud.TryGetLocalStatus(11, out first), Is.True);
                Assert.That(first, Does.Contain("FINISHED #1"));
                Assert.That(first, Does.Contain("01:13.2"));
                Assert.That(first, Does.Contain("LOBBY REMATCH"));
            }
            finally
            {
                hud.Shutdown();
                Object.Destroy(holder);
            }
            yield return null;
            Assert.That(hud == null, Is.True);
        }

        [UnityTest]
        public IEnumerator PointToPointShowsElapsedTimeAndFreezesItAtTheFinish()
        {
            var holder = new GameObject("Online point-to-point HUD test");
            var hud = holder.AddComponent<OnlineRaceHud>();
            var roster = new LobbySnapshot
            {
                Epoch = 72,
                Round = 1,
                TrackId = "rio-claro-descent",
                Phase = OnlinePhase.Countdown,
                Racers = new[] { new LobbyRacer { Id = 11, Peer = "host", Slot = 0 } }
            };
            try
            {
                hud.Initialize(roster, "host");
                var snapshot = Snapshot(roster, DrivingPhase.Racing);
                snapshot.Elapsed = 11.74f;
                hud.ApplySnapshot(snapshot);
                Assert.That(hud.TryGetLocalStatus(11, out string running), Is.True);
                Assert.That(running, Does.Contain("ELAPSED 00:11.74"));
                Assert.That(running, Does.Not.Contain("LAP "));
                Assert.That(running, Does.Not.Contain("1/1"));

                snapshot.Racers[0].FinishPosition = 1;
                snapshot.Racers[0].FinishTime = 13.22f;
                snapshot.Elapsed = 21.4f;
                hud.ApplySnapshot(snapshot);
                Assert.That(hud.TryGetLocalStatus(11, out string finished), Is.True);
                Assert.That(finished, Does.Contain("FINISHED #1"));
                Assert.That(finished, Does.Contain("00:13.22"));
                Assert.That(finished, Does.Not.Contain("00:21.40"));
            }
            finally
            {
                hud.Shutdown();
                Object.Destroy(holder);
            }
            yield return null;
        }

        private static DrivingWorldSnapshot Snapshot(LobbySnapshot roster, DrivingPhase phase) =>
            new DrivingWorldSnapshot
            {
                Epoch = roster.Epoch,
                Round = roster.Round,
                TrackId = roster.TrackId,
                Phase = phase,
                Racers = new[]
                {
                    new DrivingRacerState { RacerId = 11, PositionInRace = 1 },
                    new DrivingRacerState { RacerId = 12, PositionInRace = 2 },
                    new DrivingRacerState { RacerId = 13, PositionInRace = 3 }
                }
            };
    }
}
