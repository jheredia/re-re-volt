using System.Collections;
using System.IO;
using AI;
using Core;
using NUnit.Framework;
using Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Vehicle;
using Weapons;

namespace Tests.PlayMode
{
    public sealed class Stage4CombatIntegrationTests : InputTestFixture
    {
        private GameObject root;
        private RaceManager race;
        private VehicleManager roster;
        private LocalRacePresentation hud;
        private WeaponManager combat;
        private AIManager ai;
        private PrototypeCircuitBuilder.Result circuit;
        private Gamepad padA, padB;
        private LocalPlayer a, b;
        private WeaponKind? pickupOverride;

        public override void Setup()
        {
            base.Setup();
            pickupOverride = null;
            Time.timeScale = 1f;
            root = new GameObject("Stage4CombatTest");
            race = root.AddComponent<RaceManager>();
            Assert.That(race.ConfigureRace(3, 8), Is.True);
            circuit = PrototypeCircuitBuilder.Build(race, root.transform);
            roster = root.AddComponent<VehicleManager>();
            Assert.That(roster.Configure(race, circuit.Grid), Is.True);
            hud = root.AddComponent<LocalRacePresentation>();
            hud.Configure(race, roster);
            ai = root.AddComponent<AIManager>();
            Assert.That(ai.Configure(race, roster, circuit.Grid, circuit.Checkpoints, circuit.DrivableMask), Is.True);
            combat = root.AddComponent<WeaponManager>();
            combat.Configure(race, roster, hud, circuit.DrivableMask, aiRoster: ai, drawPickup: index => pickupOverride ?? (index % 2 == 0 ? WeaponKind.Bolt : WeaponKind.Oil));
            padA = InputSystem.AddDevice<Gamepad>();
            padB = InputSystem.AddDevice<Gamepad>();
            Assert.That(roster.TryJoinGamepad(padA, out a), Is.True);
            Assert.That(roster.TryJoinGamepad(padB, out b), Is.True);
            a.Recovery.ConfigureGroundMask(circuit.DrivableMask);
            b.Recovery.ConfigureGroundMask(circuit.DrivableMask);
            Physics.SyncTransforms();
        }

        public override void TearDown()
        {
            Time.timeScale = 1f;
            Object.DestroyImmediate(root);
            circuit?.Dispose();
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator SpinnerPickupRevealsItsIconAndShovesARivalIntoASlide()
        {
            pickupOverride = WeaponKind.Spinner;
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.Spinner);
            AssertHud("SPINNER", "EMPTY");
            Assert.That(System.Array.Exists(hud.GetComponentsInChildren<UnityEngine.UI.RawImage>(),
                image => image.name == "SpinnerIcon" && image.texture != null), Is.True);

            Place(a, new Vector3(-15f, .8f, 3f), 0);
            Place(b, new Vector3(-15f, .8f, 9f), 0);
            bool hitRival = false;
            float forwardBump = 0f;
            var targetBody = b.Vehicle.GetComponent<Rigidbody>();
            combat.WeaponHit += (target, kind) =>
            {
                if (target != b || kind != WeaponKind.Spinner) return;
                hitRival = true;
                forwardBump = targetBody.linearVelocity.z;
            };
            yield return Press(padA, GamepadButton.West);
            float deadline = Time.realtimeSinceStartup + 1f;
            while (!hitRival && Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();

            Assert.That(hitRival, Is.True);
            Assert.That(combat.LiveWeapons.Count, Is.EqualTo(1));
            LiveCombatWeapon spinner = combat.LiveWeapons[0];
            Assert.That(spinner.Direction.z, Is.LessThan(-.5f));
            Assert.That(spinner.transform.Find("Fidget spinner rotor").childCount, Is.EqualTo(4));
            Assert.That(forwardBump, Is.GreaterThan(5f), "The bump follows the incoming shot, before it ricochets.");
            Assert.That(b.Vehicle.CombatGripMultiplier, Is.LessThan(.35f));
            yield return new WaitForSeconds(.8f);
            Assert.That(b.Vehicle.CombatGripMultiplier, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator BatteryActivatesFromTheHudAndAcceleratesOnlyUntilExpiry()
        {
            pickupOverride = WeaponKind.BatteryPack;
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.BatteryPack);
            AssertHud("BATTERY PACK", "EMPTY");
            Place(a, new Vector3(-15f, .8f, 3f), 0f);
            Place(b, new Vector3(15f, .8f, 3f), 0f);
            yield return new WaitForSeconds(.4f);
            yield return Press(padA, GamepadButton.West);

            Assert.That(a.Vehicle.CombatBoostActive, Is.True);
            Assert.That(b.Vehicle.CombatBoostActive, Is.False);
            Assert.That(FindWeapon(WeaponKind.BatteryPack).transform.Find("Battery sparks"), Is.Not.Null);
            yield return new WaitForSeconds(.55f);
            Assert.That(a.Vehicle.GetComponent<Rigidbody>().linearVelocity.z, Is.GreaterThan(2f));

            yield return new WaitForSeconds(.9f);
            Assert.That(a.Vehicle.CombatBoostActive, Is.False);
            Assert.That(FindWeapon(WeaponKind.BatteryPack), Is.Null);
        }

        [UnityTest]
        public IEnumerator NoodleShovesARivalOnceAndStaysAttached()
        {
            pickupOverride = WeaponKind.PoolNoodle;
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.PoolNoodle);
            AssertHud("POOL NOODLE", "EMPTY");
            Vector3 origin = new(-15f, .8f, 3f);
            Place(a, origin, 0f);
            Place(b, origin + Vector3.right * 1.12f, 0f);
            int hits = 0;
            float shove = 0f;
            Rigidbody rival = b.Vehicle.GetComponent<Rigidbody>();
            combat.WeaponHit += (target, kind) =>
            {
                if (target != b || kind != WeaponKind.PoolNoodle) return;
                hits++;
                shove = rival.linearVelocity.x;
            };
            yield return Press(padA, GamepadButton.West);
            yield return new WaitForSeconds(.15f);

            Assert.That(hits, Is.EqualTo(1));
            Assert.That(shove, Is.GreaterThan(3f));
            LiveCombatWeapon noodle = FindWeapon(WeaponKind.PoolNoodle);
            Assert.That(noodle, Is.Not.Null);
            Place(a, origin + Vector3.forward * 2f, 0f);
            Place(b, origin + Vector3.forward * 2f + Vector3.right * 1.12f, 0f);
            yield return new WaitForSeconds(.18f);
            Assert.That(hits, Is.EqualTo(1));
            Assert.That(noodle.Position.z, Is.EqualTo(a.Vehicle.transform.position.z).Within(.05f));
        }

        [UnityTest]
        public IEnumerator DecoyArmsBeforeLaunchingTheFirstRacerAndClearsTheirMomentum()
        {
            pickupOverride = WeaponKind.DecoyBox;
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.DecoyBox);
            AssertHud("DECOY BOX", "EMPTY");
            Place(a, new Vector3(-15f, 10f, 3f), 0f);
            yield return Press(padA, GamepadButton.West);
            Assert.That(combat.HeldWeapon(a.PlayerIndex), Is.EqualTo(WeaponKind.DecoyBox));
            Assert.That(FindWeapon(WeaponKind.DecoyBox), Is.Null);

            Place(a, new Vector3(-15f, .8f, 3f), 0f);
            Place(b, new Vector3(15f, .8f, 3f), 0f);
            yield return Press(padA, GamepadButton.West);

            LiveCombatWeapon trap = FindWeapon(WeaponKind.DecoyBox);
            Assert.That(trap, Is.Not.Null);
            Assert.That(trap.Position.z, Is.LessThan(a.Vehicle.transform.position.z));
            Assert.That(trap.IsArmed, Is.False);
            int hits = 0;
            Vector3 launchVelocity = default;
            float launchHeight = 0f;
            Rigidbody rival = b.Vehicle.GetComponent<Rigidbody>();
            combat.WeaponHit += (target, kind) =>
            {
                if (target != b || kind != WeaponKind.DecoyBox) return;
                hits++;
                launchVelocity = rival.linearVelocity;
                launchHeight = rival.position.y;
            };
            Place(b, trap.Position + Vector3.up * .10f, 0f);
            yield return new WaitForSeconds(.17f);
            Assert.That(hits, Is.Zero);
            Place(b, new Vector3(15f, .8f, 3f), 0f);
            yield return new WaitForSeconds(CombatTuning.DecoyArmingDelay);
            Assert.That(trap.IsArmed, Is.True);

            Place(b, trap.Position + new Vector3(0f, .10f, -.64f), 0f);
            rival.linearVelocity = new Vector3(2f, -.5f, 18f);
            yield return new WaitForSeconds(.25f);
            Assert.That(hits, Is.EqualTo(1));
            Assert.That(launchVelocity.y, Is.GreaterThan(7.5f));
            Assert.That(new Vector2(launchVelocity.x, launchVelocity.z).magnitude, Is.LessThan(.02f));
            Assert.That(rival.position.y - launchHeight, Is.GreaterThan(1f));
            Assert.That(FindWeapon(WeaponKind.DecoyBox), Is.Null);
            Assert.That(combat.HeldWeapon(b.PlayerIndex), Is.EqualTo(WeaponKind.None));
        }

        [UnityTest]
        public IEnumerator TwoPlayersCollectFireAndReceiveBothWeaponsIndependently()
        {
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.Bolt);
            yield return Collect(b, 1, WeaponKind.Oil);
            AssertHud("FIREWORK", "OIL");
            Place(a, new Vector3(-15f, .8f, 3f), 0);
            Place(b, new Vector3(-15f, .8f, 9f), 0);
            yield return Press(padA, GamepadButton.West);
            Assert.That(combat.HeldWeapon(0), Is.EqualTo(WeaponKind.None));
            Assert.That(combat.HeldWeapon(1), Is.EqualTo(WeaponKind.Oil));
            yield return new WaitForSeconds(.3f);
            Assert.That(b.Vehicle.HasCombatModifier, Is.True, "P1 projectile hit P2.");
            Assert.That(a.Vehicle.HasCombatModifier, Is.False);
            yield return new WaitForSeconds(1.1f);
            Assert.That(b.Vehicle.HasCombatModifier, Is.False);

            Place(b, new Vector3(15f, .8f, 4f), 180);
            Place(a, new Vector3(15f, .8f, 11f), 180);
            yield return Press(padB, GamepadButton.West);
            Assert.That(combat.LiveWeapons.Count, Is.EqualTo(1));
            Vector3 oil = combat.LiveWeapons[0].transform.position;
            Place(a, oil + Vector3.up * .65f, 180);
            yield return new WaitForSeconds(.8f);
            Assert.That(a.Vehicle.CombatGripMultiplier, Is.EqualTo(.18f).Within(.001f));
            Assert.That(b.Vehicle.HasCombatModifier, Is.False);
            yield return new WaitForSeconds(2.6f);
            Assert.That(a.Vehicle.HasCombatModifier, Is.False);

            // Both sites have respawned and the racers can swap roles.
            yield return WaitForPickupsAvailable(0, 1);
            yield return Collect(a, 1, WeaponKind.Oil);
            yield return Collect(b, 0, WeaponKind.Bolt);
            Place(a, new Vector3(0f, .8f, 15f), 90);
            Place(b, new Vector3(-6f, .8f, 15f), 90);
            yield return Press(padB, GamepadButton.West);
            yield return new WaitForSeconds(.3f);
            Assert.That(a.Vehicle.HasCombatModifier, Is.True, "P2 projectile hit P1.");
            yield return new WaitForSeconds(1.1f);
            Place(a, new Vector3(0f, .8f, -15f), 270);
            Place(b, new Vector3(6f, .8f, -15f), 270);
            yield return Press(padA, GamepadButton.West);
            oil = combat.LiveWeapons[0].transform.position;
            Place(b, oil + Vector3.up * .65f, 270);
            yield return new WaitForSeconds(.8f);
            Assert.That(b.Vehicle.CombatGripMultiplier, Is.EqualTo(.18f).Within(.001f));
            yield return new WaitForSeconds(2.6f);
            Assert.That(b.Vehicle.HasCombatModifier, Is.False);
        }

        [UnityTest]
        public IEnumerator BothWeaponsDisruptALocalBotAndResetClearsTheEffect()
        {
            Assert.That(ai.TrySetSelectedBotCount(1), Is.True);
            Assert.That(ai.PrepareRaceRoster(), Is.True);
            VehicleController bot = ai.Drivers[0].GetComponent<VehicleController>();
            bot.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
            yield return StartRace();

            yield return Collect(a, 0, WeaponKind.Bolt);
            yield return Collect(b, 1, WeaponKind.Oil);
            Place(a, new Vector3(-15f, .8f, 3f), 0);
            bot.Teleport(new Pose(new Vector3(-15f, .8f, 9f), Quaternion.identity));
            Physics.SyncTransforms();
            yield return Press(padA, GamepadButton.West);
            yield return new WaitForSeconds(.3f);
            Assert.That(bot.HasCombatModifier, Is.True, "A local AI car must receive the Bolt disruption.");

            Place(b, new Vector3(15f, .8f, 4f), 180);
            yield return Press(padB, GamepadButton.West);
            LiveCombatWeapon oil = FindWeapon(WeaponKind.Oil);
            bot.Teleport(new Pose(oil.transform.position + Vector3.up * .65f, Quaternion.identity));
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.8f);
            Assert.That(bot.CombatGripMultiplier, Is.EqualTo(.18f).Within(.001f));

            race.ResetRace();
            Assert.That(bot.HasCombatModifier, Is.False);
        }

        [UnityTest]
        public IEnumerator PickupsPauseDisconnectGraceExpiryAndRecoveryAreSafe()
        {
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.Bolt);
            Place(a, WeaponManager.GetPickupPosition(1), 90);
            yield return new WaitForSeconds(.1f);
            Assert.That(combat.Pickups[1].IsAvailable, Is.True, "Full slot cannot consume another box.");
            Place(a, new Vector3(-15f, .8f, -3f), 0);
            yield return Collect(b, 1, WeaponKind.Oil);
            Place(a, new Vector3(-15f, .8f, -3f), 0);
            Place(b, new Vector3(15f, .8f, 3f), 180);
            yield return Press(padA, GamepadButton.West);
            Assert.That(a.Vehicle.HasCombatModifier, Is.False, "Projectile permanently excludes shooter.");
            yield return Press(padB, GamepadButton.West);
            LiveCombatWeapon oil = FindWeapon(WeaponKind.Oil);
            Place(b, oil.transform.position + Vector3.up * .65f, 180);
            yield return new WaitForSeconds(.75f);
            Assert.That(b.Vehicle.HasCombatModifier, Is.False, "Shooter grace outlasts arming.");
            yield return Press(padA, GamepadButton.Start);
            double stopped = combat.SimulationTime;
            float age = oil.Age;
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(combat.SimulationTime, Is.EqualTo(stopped));
            Assert.That(oil.Age, Is.EqualTo(age));
            yield return Press(padB, GamepadButton.West);
            Assert.That(combat.HeldWeapon(1), Is.EqualTo(WeaponKind.None));
            yield return Press(padA, GamepadButton.Start);
            InputSystem.RemoveDevice(padB);
            yield return Frames();
            stopped = combat.SimulationTime;
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(combat.SimulationTime, Is.EqualTo(stopped));
            InputSystem.AddDevice(padB);
            yield return Frames();
            yield return new WaitForSeconds(.6f);
            Assert.That(b.Vehicle.HasCombatModifier, Is.True, "Shooter can drive into armed oil after grace.");
            Assert.That(b.Recovery.TryRecover(), Is.True);
            Assert.That(b.Vehicle.HasCombatModifier, Is.False, "Recovery clears disruption immediately.");
            yield return new WaitForSeconds(.1f);
            Assert.That(b.Vehicle.HasCombatModifier, Is.False);
            yield return new WaitForSeconds(5f);
            Assert.That(combat.LiveWeapons.Count, Is.Zero);
            Assert.That(combat.Pickups[0].IsAvailable, Is.True);
        }

        [UnityTest]
        public IEnumerator FinishRematchLobbyAndDisableRemoveAllCombatState()
        {
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.Bolt);
            yield return Collect(b, 1, WeaponKind.Oil);
            Place(a, new Vector3(-15f, .8f, 3f), 0);
            Place(b, new Vector3(-15f, .8f, 9f), 0);
            yield return Press(padA, GamepadButton.West);
            yield return new WaitForSeconds(.3f);
            Assert.That(b.Vehicle.HasCombatModifier, Is.True);
            Finish(b);
            Assert.That(b.Vehicle.HasCombatModifier, Is.False);
            Assert.That(combat.HeldWeapon(1), Is.EqualTo(WeaponKind.None));
            yield return Press(padB, GamepadButton.West);
            Assert.That(combat.LiveWeapons.Count, Is.Zero);
            Finish(a);
            AssertClean();
            yield return Press(padA, GamepadButton.South);
            Assert.That(race.CurrentState, Is.EqualTo(RaceManager.RaceState.Countdown));
            AssertClean();
            yield return WaitForRaceStart();
            yield return Collect(a, 1, WeaponKind.Oil);
            Place(a, new Vector3(0f, .8f, 15f), 90);
            yield return Press(padA, GamepadButton.West);
            yield return Collect(b, 0, WeaponKind.Bolt);
            Assert.That(combat.LiveWeapons.Count, Is.EqualTo(1));
            race.ResetRace();
            AssertClean();
            Assert.That(hud.LobbyVisible, Is.True);
            yield return StartRace();
            yield return Collect(a, 1, WeaponKind.Oil);
            Place(a, new Vector3(0f, .8f, 15f), 90);
            yield return Press(padA, GamepadButton.West);
            combat.enabled = false;
            AssertClean();
            combat.enabled = true;
            Assert.That(combat.HeldWeapon(0), Is.EqualTo(WeaponKind.None));
        }

        [UnityTest]
        public IEnumerator FireworkFollowsDownhillRoadAtConstantSpeed()
        {
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.Bolt);
            GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.transform.SetParent(root.transform, false);
            ramp.layer = PrototypeCircuitBuilder.DrivableLayer;
            ramp.transform.SetPositionAndRotation(new Vector3(80f, 0f, 0f), Quaternion.Euler(22f, 0f, 0f));
            ramp.transform.localScale = new Vector3(8f, .2f, 54f);
            Physics.SyncTransforms();
            Vector3 launch = new Vector3(80f, 15f, -12f);
            Assert.That(Physics.Raycast(launch, Vector3.down, out RaycastHit road, 30f, circuit.DrivableMask), Is.True);
            a.Vehicle.Teleport(new Pose(road.point + Vector3.up * .62f, Quaternion.Euler(-32f, 0f, 0f)));
            a.Vehicle.GetComponent<Rigidbody>().useGravity = false;
            Physics.SyncTransforms();
            yield return Press(padA, GamepadButton.West);
            LiveCombatWeapon firework = FindWeapon(WeaponKind.Bolt);
            Assert.That(firework, Is.Not.Null);

            Vector3 start = firework.Position;
            float startAge = firework.Age;
            yield return new WaitForSeconds(.2f);
            Assert.That(FindWeapon(WeaponKind.Bolt), Is.SameAs(firework));
            Vector3 end = firework.Position;
            Assert.That(end.y, Is.LessThan(start.y), "The rocket should descend with the road.");
            Assert.That(Physics.Raycast(end + Vector3.up, Vector3.down, out RaycastHit endRoad, 3f, circuit.DrivableMask), Is.True);
            Assert.That(Physics.Raycast(start + Vector3.up, Vector3.down, out RaycastHit startRoad, 3f, circuit.DrivableMask), Is.True);
            Assert.That(end.y - endRoad.point.y, Is.EqualTo(start.y - startRoad.point.y).Within(.06f));
            Assert.That(Vector3.Distance(start, end),
                Is.EqualTo((firework.Age - startAge) * CombatTuning.BoltSpeed).Within(.1f));
        }

        [UnityTest]
        public IEnumerator FireworkPresentationMovesOnFramesBetweenPhysicsSteps()
        {
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.Bolt);
            Place(a, new Vector3(100f, 8f, 0f), 0);
            a.Vehicle.GetComponent<Rigidbody>().useGravity = false;

            float originalFixedStep = Time.fixedDeltaTime;
            float originalCaptureStep = Time.captureDeltaTime;
            try
            {
                Time.fixedDeltaTime = .08f;
                Time.captureDeltaTime = .01f;
                yield return Press(padA, GamepadButton.West);
                LiveCombatWeapon firework = FindWeapon(WeaponKind.Bolt);
                Assert.That(firework, Is.Not.Null);

                bool renderedBetweenTicks = false;
                for (int i = 0; i < 32 && !renderedBetweenTicks; i++)
                {
                    double tick = Time.fixedTimeAsDouble;
                    Vector3 previous = firework.transform.position;
                    yield return null;
                    if (tick != Time.fixedTimeAsDouble || firework.Age == 0f) continue;
                    float travel = firework.transform.position.z - previous.z;
                    if (travel < .01f) continue;
                    Assert.That(travel, Is.EqualTo(CombatTuning.BoltSpeed * Time.captureDeltaTime).Within(.04f));
                    Assert.That(firework.transform.position.z, Is.LessThanOrEqualTo(firework.Position.z));
                    renderedBetweenTicks = true;
                }
                Assert.That(renderedBetweenTicks, Is.True);
            }
            finally
            {
                Time.captureDeltaTime = originalCaptureStep;
                Time.fixedDeltaTime = originalFixedStep;
            }
        }

        [UnityTest]
        public IEnumerator FireworkBurstsOnSceneryAndAnUnobstructedShotExpires()
        {
            yield return StartRace();
            yield return Collect(a, 0, WeaponKind.Bolt);
            var resolutions = new System.Collections.Generic.List<WeaponResolvedPresentationPayload>();
            combat.WeaponPresentationResolved += resolutions.Add;
            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.transform.SetParent(root.transform, false);
            barrier.transform.position = new Vector3(80f, 8f, 6f);
            barrier.transform.localScale = new Vector3(4f, 3f, .3f);
            a.Vehicle.GetComponent<Rigidbody>().useGravity = false;
            Place(a, new Vector3(80f, 8f, 0f), 0);
            yield return Press(padA, GamepadButton.West);
            yield return new WaitForSeconds(.3f);
            Assert.That(combat.LiveWeapons, Is.Empty);
            Assert.That(resolutions.Count, Is.EqualTo(1));
            Assert.That(resolutions[0].Point.z, Is.EqualTo(5.85f).Within(.02f));
            Assert.That(resolutions[0].Collider, Is.SameAs(barrier.GetComponent<Collider>()));
            Assert.That(resolutions[0].AcceptedHit, Is.False);

            yield return Collect(a, 2, WeaponKind.Bolt);
            Place(a, new Vector3(100f, 8f, 0f), 0);
            yield return Press(padA, GamepadButton.West);
            LiveCombatWeapon firework = FindWeapon(WeaponKind.Bolt);
            Assert.That(firework, Is.Not.Null);
            Place(a, firework.transform.position + Vector3.forward * 2f, 0);
            yield return new WaitForSeconds(.2f);
            Assert.That(a.Vehicle.HasCombatModifier, Is.False);
            Assert.That(FindWeapon(WeaponKind.Bolt), Is.SameAs(firework));
            Assert.That(resolutions.Count, Is.EqualTo(1));
            yield return new WaitForSeconds(CombatTuning.BoltLifetime - firework.Age + .08f);
            Assert.That(combat.LiveWeapons.Count, Is.Zero);
            Assert.That(resolutions.Count, Is.EqualTo(2));
            Assert.That(resolutions[1].Collider, Is.Null);
            Assert.That(resolutions[1].Point.z, Is.EqualTo(1.25f + CombatTuning.BoltSpeed * CombatTuning.BoltLifetime).Within(.05f));
        }

        [UnityTest]
        public IEnumerator UnclaimedOilExpiresAndSuspendedInputCannotFireHeldWeapon()
        {
            yield return StartRace();
            yield return Collect(a, 1, WeaponKind.Oil);
            yield return Collect(b, 0, WeaponKind.Bolt);
            roster.SetAllVehiclesEnabled(false);
            double stopped = combat.SimulationTime;
            yield return Press(padA, GamepadButton.West);
            yield return new WaitForSeconds(.2f);
            Assert.That(combat.SimulationTime, Is.EqualTo(stopped));
            Assert.That(combat.HeldWeapon(0), Is.EqualTo(WeaponKind.Oil));
            Assert.That(combat.LiveWeapons.Count, Is.Zero);
            roster.SetAllVehiclesEnabled(true);
            Place(a, new Vector3(0f, .8f, 15f), 90);
            Place(b, new Vector3(15f, .8f, -5f), 180);
            yield return Press(padA, GamepadButton.West);
            Assert.That(combat.LiveWeapons.Count, Is.EqualTo(1));
            yield return new WaitForSeconds(8.5f);
            Assert.That(combat.LiveWeapons.Count, Is.EqualTo(1), "Unclaimed oil stays until its lifetime expires.");
            Assert.That(a.Vehicle.HasCombatModifier, Is.False, "A stationary shooter is clear of the drop footprint.");
            yield return new WaitForSeconds(.6f);
            Assert.That(combat.LiveWeapons.Count, Is.Zero);
            Assert.That(combat.FeedbackCount, Is.Zero);
            Assert.That(combat.HeldWeapon(1), Is.EqualTo(WeaponKind.Bolt));
        }

        [UnityTest]
        public IEnumerator CaptureProjectileAndOilPickupVisualReview()
        {
            GameObject lighting = new GameObject("Visual review directional light");
            lighting.transform.SetParent(root.transform, false);
            lighting.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = lighting.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            yield return StartRace();
            // Let editor shader compilation finish before recording runtime materials.
            yield return new WaitForSeconds(2f);
            yield return Collect(a, 0, WeaponKind.Bolt);
            yield return Collect(b, 1, WeaponKind.Oil);
            Place(a, new Vector3(-15f, .8f, 6f), 0);
            Place(b, new Vector3(15f, .8f, -3f), 180);
            // Freeze immediately after the combat subscriber creates the shot. Four input-helper
            // frames can otherwise let a fast bolt reach the barrier before a slow editor captures it.
            System.Action<LocalPlayer> freezeShot = player => { if (player == a) Time.timeScale = 0f; };
            roster.FireRequested += freezeShot;
            try
            {
                yield return Press(padA, GamepadButton.West);
                Assert.That(FindWeapon(WeaponKind.Bolt), Is.Not.Null);
                yield return Capture("projectile");
            }
            finally
            {
                roster.FireRequested -= freezeShot;
                Time.timeScale = 1f;
            }
            Place(b, new Vector3(0f, .8f, 15f), 90);
            yield return Press(padB, GamepadButton.West);
            Place(b, new Vector3(-7f, .8f, 15f), 90);
            yield return new WaitForSeconds(5.1f); // Show the armed slick together with the respawned pickup box.
            Assert.That(FindWeapon(WeaponKind.Oil), Is.Not.Null);
            Assert.That(FindWeapon(WeaponKind.Oil).IsArmed, Is.True);
            yield return Capture("oil-pickup");
        }

        private IEnumerator StartRace()
        {
            Assert.That(race.StartRace(), Is.True);
            yield return WaitForRaceStart();
        }

        private IEnumerator WaitForRaceStart()
        {
            // Wait for the state under test, allowing frame scheduling overhead during editor stalls.
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!race.RaceRunning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(race.RaceRunning, Is.True, "Countdown must enter Racing within 10 seconds.");
        }

        private IEnumerator Collect(LocalPlayer player, int box, WeaponKind expected)
        {
            Assert.That(combat.Pickups[box].IsAvailable, Is.True);
            Place(player, WeaponManager.GetPickupPosition(box), 0);
            yield return new WaitForSeconds(.1f);
            Assert.That(combat.HeldWeapon(player.PlayerIndex), Is.EqualTo(expected));
            Assert.That(combat.Pickups[box].IsAvailable, Is.False);
        }

        private IEnumerator WaitForPickupsAvailable(params int[] boxes)
        {
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool allAvailable = true;
                for (int i = 0; i < boxes.Length; i++)
                    allAvailable &= combat.Pickups[boxes[i]].IsAvailable;
                if (allAvailable) yield break;
                yield return null;
            }

            for (int i = 0; i < boxes.Length; i++)
                Assert.That(combat.Pickups[boxes[i]].IsAvailable, Is.True,
                    $"Pickup {boxes[i]} must respawn within its documented active-time cooldown.");
        }

        private static void Place(LocalPlayer player, Vector3 position, float yaw)
        {
            player.Vehicle.Teleport(new Pose(position, Quaternion.Euler(0, yaw, 0)));
            player.ChaseCamera.SnapToTarget();
            Physics.SyncTransforms();
        }

        private LiveCombatWeapon FindWeapon(WeaponKind kind)
        {
            foreach (LiveCombatWeapon weapon in combat.LiveWeapons) if (weapon.Kind == kind) return weapon;
            return null;
        }

        private void AssertHud(string first, string second)
        {
            string text = "";
            foreach (TextMeshProUGUI label in hud.GetComponentsInChildren<TextMeshProUGUI>()) text += label.text;
            Assert.That(text, Does.Contain(first));
            Assert.That(text, Does.Contain(second));
        }

        private void Finish(LocalPlayer player)
        {
            for (int guard = 0; guard < 24 && !player.Racer.IsFinished; guard++)
                Assert.That(race.ReportCheckpoint(player.Racer.RacerId, player.Racer.NextCheckpointIndex), Is.True);
            Assert.That(player.Racer.IsFinished, Is.True);
        }

        private void AssertClean()
        {
            Assert.That(combat.HeldWeapon(0), Is.EqualTo(WeaponKind.None));
            Assert.That(combat.HeldWeapon(1), Is.EqualTo(WeaponKind.None));
            Assert.That(combat.LiveWeapons.Count, Is.Zero);
            Assert.That(combat.FeedbackCount, Is.Zero);
            Assert.That(a.Vehicle.HasCombatModifier, Is.False);
            Assert.That(b.Vehicle.HasCombatModifier, Is.False);
            foreach (PickupSpawner pickup in combat.Pickups) Assert.That(pickup.IsAvailable, Is.True);
        }

        private static IEnumerator Press(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            yield return Frames();
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames();
        }

        private static IEnumerator Frames() { yield return null; yield return null; }

        private IEnumerator Capture(string suffix)
        {
            string path = "/private/tmp/re-re-volt-stage4-" + suffix + ".png";
            if (File.Exists(path)) File.Delete(path);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path, 1);
            for (int frame = 0; frame < 120 && !File.Exists(path); frame++) yield return null;
            Assert.That(File.Exists(path), Is.True, path);
        }
    }
}
