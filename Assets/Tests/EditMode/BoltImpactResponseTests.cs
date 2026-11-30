using NUnit.Framework;
using UnityEngine;
using Weapons;

namespace Tests.EditMode
{
    public sealed class BoltImpactResponseTests
    {
        [Test]
        public void MovingTargetLosesBoundedSpeedWithoutReversingOrChangingVerticalMotion()
        {
            Vector3 velocity = new Vector3(0f, 2f, 20f);
            Vector3 result = BoltImpactResponse.VelocityAfterHit(velocity, BoltImpactResponse.MaximumSpeedLoss);
            Assert.That(result, Is.EqualTo(new Vector3(0f, 2f, 15f)));
        }

        [Test]
        public void SlowOrStationaryTargetDoesNotReverse()
        {
            Assert.That(BoltImpactResponse.VelocityAfterHit(Vector3.zero, 3f),
                Is.EqualTo(Vector3.zero));
            Assert.That(BoltImpactResponse.VelocityAfterHit(Vector3.forward * 2f, 3f).z,
                Is.EqualTo(.9f).Within(.001f));
        }

        [Test]
        public void ZeroResponseLeavesVelocityUntouched()
        {
            Vector3 velocity = new Vector3(-4f, .5f, 8f);
            Assert.That(BoltImpactResponse.VelocityAfterHit(velocity, 0f), Is.EqualTo(velocity));
        }
    }
}
