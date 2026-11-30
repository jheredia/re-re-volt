using NUnit.Framework;
using UnityEngine;
using Vehicle;

namespace Tests.EditMode
{
    public sealed class ArcadeGlancingCollisionTests
    {
        [Test]
        public void ShallowWallContactRetainsBoundedAlongWallSpeed()
        {
            Vector3 before = new Vector3(2f, 0f, 10f);
            bool changed = ArcadeGlancingCollision.TryRestore(before, Vector3.zero,
                Vector3.left, out Vector3 after);
            Assert.That(changed, Is.True);
            Assert.That(after.z, Is.GreaterThan(7f));
            Assert.That(after.magnitude, Is.LessThanOrEqualTo(before.magnitude + .001f));
            Assert.That(after.x, Is.EqualTo(0f).Within(.001f));
        }

        [Test]
        public void ObliqueWallStrikeKeepsTravelDirectionAlongWall()
        {
            Assert.That(ArcadeGlancingCollision.TryRestore(new Vector3(8f, 0f, 6f),
                new Vector3(.4f, 0f, -1f), Vector3.left, out Vector3 after), Is.True);
            Assert.That(after.z, Is.GreaterThan(3f));
            Assert.That(after.x, Is.EqualTo(0f).Within(.001f));
        }

        [Test]
        public void ContinuedWallContactDoesNotKillParallelMotion()
        {
            Assert.That(ArcadeGlancingCollision.TryRestore(new Vector3(0f, 0f, 2f),
                Vector3.zero, Vector3.left, out Vector3 after), Is.True);
            Assert.That(after, Is.EqualTo(new Vector3(0f, 0f, 2f)));
        }

        [Test]
        public void HeadOnWallStopsHorizontalMotionAndLandingKeepsPhysicalResult()
        {
            Assert.That(ArcadeGlancingCollision.Resolve(Vector3.right * 10f,
                Vector3.left * 2f + Vector3.up, Vector3.left, out Vector3 stopped), Is.EqualTo(WallImpactKind.Stop));
            Assert.That(stopped, Is.EqualTo(Vector3.up));
            Assert.That(ArcadeGlancingCollision.TryRestore(Vector3.forward * 10f,
                Vector3.zero, Vector3.up, out _), Is.False);
        }

        [TestCase(30f, WallImpactKind.Grind)]
        [TestCase(45f, WallImpactKind.Grind)]
        [TestCase(55f, WallImpactKind.Pivot)]
        [TestCase(90f, WallImpactKind.Stop)]
        public void ContactAngleSelectsTheResponse(float angle, WallImpactKind expected)
        {
            Vector3 velocity = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 10f;
            WallImpactKind result = ArcadeGlancingCollision.Resolve(velocity, Vector3.zero, Vector3.left,
                out Vector3 restored);

            Assert.That(result, Is.EqualTo(expected));
            Assert.That(restored.x, Is.Zero.Within(.001f));
        }

        [Test]
        public void GrindingLimitsCollisionYawAndPreservesPitchAndRoll()
        {
            Assert.That(ArcadeGlancingCollision.LimitGrindYaw(new Vector3(0f, .3f, 0f),
                new Vector3(2f, 4f, -1f)), Is.EqualTo(new Vector3(2f, .46f, -1f)));
        }

        [Test]
        public void ExistingAlongWallSpeedIsNeverBoosted()
        {
            Vector3 after = new Vector3(0f, 1f, 9f);
            Assert.That(ArcadeGlancingCollision.TryRestore(new Vector3(2f, 0f, 10f),
                after, Vector3.left, out Vector3 result), Is.False);
            Assert.That(result, Is.EqualTo(after));
        }
    }
}
