using NUnit.Framework;
using Vehicle;

namespace Tests.EditMode
{
    public sealed class ArcadeEngineTachometerTests
    {
        [Test]
        public void RevBandsRiseDropAtShiftsAndReachRedlineNearVehicleTopSpeed()
        {
            Assert.That(ArcadeEngineTachometer.TargetRpm(0f, 0f, false),
                Is.EqualTo(ArcadeEngineTachometer.IdleRpm));
            Assert.That(ArcadeEngineTachometer.TargetRpm(25f, 1f, false),
                Is.GreaterThan(ArcadeEngineTachometer.TargetRpm(26f, 1f, false)));
            Assert.That(ArcadeEngineTachometer.TargetRpm(49f, 1f, false),
                Is.GreaterThan(ArcadeEngineTachometer.TargetRpm(50f, 1f, false)));
            Assert.That(ArcadeEngineTachometer.TargetRpm(73f, 1f, false),
                Is.GreaterThan(ArcadeEngineTachometer.TargetRpm(74f, 1f, false)));
            Assert.That(ArcadeEngineTachometer.TargetRpm(90f, 1f, false),
                Is.EqualTo(ArcadeEngineTachometer.RedlineRpm));
        }

        [Test]
        public void ThrottleAndDriftAddBoundedDisplayRevsWithoutInstantNeedlePeg()
        {
            float freeRev = ArcadeEngineTachometer.TargetRpm(0f, 1f, false);
            Assert.That(freeRev, Is.GreaterThan(ArcadeEngineTachometer.IdleRpm));
            Assert.That(freeRev, Is.LessThan(ArcadeEngineTachometer.RedlineRpm));
            Assert.That(ArcadeEngineTachometer.TargetRpm(0f, 1f, true), Is.GreaterThan(freeRev));
            float firstStep = ArcadeEngineTachometer.Step(ArcadeEngineTachometer.IdleRpm,
                0f, 1f, false, .02f);
            Assert.That(firstStep, Is.GreaterThan(ArcadeEngineTachometer.IdleRpm));
            Assert.That(firstStep, Is.LessThan(freeRev));
            Assert.That(ArcadeEngineTachometer.Step(firstStep, 0f, 0f, false, 1f),
                Is.EqualTo(ArcadeEngineTachometer.IdleRpm));
        }

        [Test]
        public void InvalidTelemetryStaysWithinDisplayRange()
        {
            Assert.That(ArcadeEngineTachometer.TargetRpm(float.NaN, float.PositiveInfinity, false),
                Is.EqualTo(ArcadeEngineTachometer.IdleRpm));
            Assert.That(ArcadeEngineTachometer.Step(float.NaN, float.PositiveInfinity, 1f, true, .02f),
                Is.InRange(ArcadeEngineTachometer.IdleRpm, ArcadeEngineTachometer.RedlineRpm));
        }
    }
}
