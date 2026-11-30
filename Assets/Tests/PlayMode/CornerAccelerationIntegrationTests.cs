using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    public sealed class CornerAccelerationIntegrationTests
    {
        [UnityTest]
        public IEnumerator BothModelsPullAwayFromRestOnASteepRamp()
        {
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var grade = Quaternion.Euler(-20f, 0f, 0f);
            Vector3 normal = grade * Vector3.up;
            Vector3 uphill = grade * Vector3.forward;
            Vector3 origin = Vector3.up * 100f;
            platform.transform.SetPositionAndRotation(origin - normal * .5f, grade);
            platform.transform.localScale = new Vector3(30f, 1f, 30f);
            var fixedStep = new WaitForFixedUpdate();

            try
            {
                foreach (HandlingModelId model in new[] { HandlingModelId.C, HandlingModelId.D })
                {
                    GameObject car = PrototypeVehicleFactory.Create(new Pose(origin + normal * .55f, grade));
                    try
                    {
                        VehicleController vehicle = car.GetComponent<VehicleController>();
                        Assert.That(vehicle.TrySelectHandlingModel(model), Is.True);
                        vehicle.BrakeInput = 1f;
                        for (int i = 0; i < 40; i++) yield return fixedStep;

                        Rigidbody body = car.GetComponent<Rigidbody>();
                        Vector3 start = body.position;
                        vehicle.BrakeInput = 0f;
                        vehicle.ThrottleInput = 1f;
                        for (int i = 0; i < 75; i++) yield return fixedStep;

                        Assert.That(Vector3.Dot(body.position - start, uphill), Is.GreaterThan(1f), model.ToString());
                        Assert.That(Vector3.Dot(body.linearVelocity, uphill) * 3.6f, Is.GreaterThan(8f), model.ToString());
                    }
                    finally
                    {
                        Object.Destroy(car);
                    }
                    yield return null;
                }
            }
            finally
            {
                Object.Destroy(platform);
            }
        }

        [UnityTest]
        public IEnumerator BothModelsCanAccelerateWhileHoldingFullSteering()
        {
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.transform.position = new Vector3(0f, 99.5f, 0f);
            platform.transform.localScale = new Vector3(100f, 1f, 100f);
            var fixedStep = new WaitForFixedUpdate();

            try
            {
                foreach (HandlingModelId model in new[] { HandlingModelId.C, HandlingModelId.D })
                {
                    GameObject car = PrototypeVehicleFactory.Create(new Pose(Vector3.up * 100.55f,
                        Quaternion.identity));
                    try
                    {
                        VehicleController vehicle = car.GetComponent<VehicleController>();
                        Assert.That(vehicle.TrySelectHandlingModel(model), Is.True);
                        for (int i = 0; i < 40; i++) yield return fixedStep;

                        Rigidbody body = car.GetComponent<Rigidbody>();
                        body.linearVelocity = Vector3.forward * 6f;
                        vehicle.ThrottleInput = 1f;
                        vehicle.SteerInput = 1f;
                        for (int i = 0; i < 75; i++) yield return fixedStep;

                        Assert.That(vehicle.CurrentSpeed, Is.GreaterThan(23.35f),
                            $"Model {model} should gain speed at full steering");
                        Assert.That(Vector3.Angle(Vector3.forward, car.transform.forward), Is.GreaterThan(35f),
                            $"Model {model} should still turn sharply");
                    }
                    finally
                    {
                        Object.Destroy(car);
                    }
                    yield return null;
                }
            }
            finally
            {
                Object.Destroy(platform);
            }
        }
    }
}
