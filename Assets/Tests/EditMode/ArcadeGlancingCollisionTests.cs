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
        public void GrindingPivotsTowardTravelAndPreservesPitchAndRoll()
        {
            Vector3 result = ArcadeGlancingCollision.AlignWallYaw(new Vector3(0f, .3f, 0f),
                new Vector3(2f, 4f, -1f), Vector3.right + Vector3.forward, Vector3.forward, Vector3.up, .02f);
            Assert.That(result.x, Is.EqualTo(2f));
            Assert.That(result.y, Is.EqualTo(-.78f).Within(.001f));
            Assert.That(result.z, Is.EqualTo(-1f));
        }

        [Test]
        public void AlongWallSpeedAboveTheRetentionFloorIsKept()
        {
            Vector3 after = new Vector3(0f, 1f, 9.9f);
            Assert.That(ArcadeGlancingCollision.TryRestore(new Vector3(2f, 0f, 10f),
                after, Vector3.left, out Vector3 result), Is.False);
            Assert.That(result, Is.EqualTo(after));
        }

        [Test]
        public void DownhillGrindRestoresSpeedAlongTheRoadNotHorizontally()
        {
            Quaternion slope = Quaternion.Euler(25f, 0f, 0f);
            Vector3 normal = slope * Vector3.up;
            Vector3 before = slope * new Vector3(2f, 0f, 10f);
            WallImpactKind result = ArcadeGlancingCollision.Resolve(before, Vector3.zero, Vector3.left,
                normal, out Vector3 restored);
            Assert.That(result, Is.EqualTo(WallImpactKind.Grind));
            Assert.That(Vector3.Dot(restored, normal), Is.Zero.Within(.001f));
            Assert.That(Vector3.Dot(restored, slope * Vector3.forward), Is.GreaterThan(7f));
        }

        [Test]
        public void GroundedSideImpactLimitsAddedLiftAndTiltWithoutChangingTravelOrYaw()
        {
            Vector3 normal = Quaternion.Euler(25f, 0f, 0f) * Vector3.up;
            Vector3 travel = Vector3.ProjectOnPlane(new Vector3(0f, 0f, 15f), normal);
            Vector3 rising = travel + normal * 2f;
            Vector3 bounced = travel + normal * 9f;
            Vector3 limited = ArcadeGlancingCollision.LimitImpactLift(rising, bounced, normal);
            Assert.That(Vector3.Dot(limited, normal), Is.EqualTo(2.6f).Within(.001f));
            Assert.That(Vector3.Distance(Vector3.ProjectOnPlane(limited, normal), travel), Is.LessThan(.001f));
            Assert.That(ArcadeGlancingCollision.LimitImpactLift(rising, travel - normal * 3f, normal),
                Is.EqualTo(travel - normal * 3f));

            Vector3 yaw = normal * 3f;
            Vector3 angular = yaw + Vector3.right * 8f;
            limited = ArcadeGlancingCollision.LimitImpactTilt(Vector3.zero, angular, normal);
            Assert.That(Vector3.Dot(limited, normal), Is.EqualTo(3f).Within(.001f));
            Assert.That(Vector3.ProjectOnPlane(limited, normal).magnitude, Is.EqualTo(1.5f).Within(.001f));
        }
    }
}
