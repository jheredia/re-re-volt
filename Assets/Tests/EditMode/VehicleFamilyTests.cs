using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Vehicle;

namespace Tests.EditMode
{
    public sealed class VehicleFamilyTests
    {
        private readonly List<GameObject> created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < created.Count; i++)
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        [Test]
        public void CatalogExposesExactlyFourFamiliesInStablePublicOrder()
        {
            Assert.That(VehicleFamilyCatalog.Count, Is.EqualTo(4));
            Assert.That(VehicleFamilyCatalog.DefaultId, Is.EqualTo(VehicleFamilyId.Touring));
            Assert.That(VehicleFamilyCatalog.Definitions, Has.Count.EqualTo(4));
            Assert.That(VehicleFamilyCatalog.Definitions[0].Id, Is.EqualTo(VehicleFamilyId.Touring));
            Assert.That(VehicleFamilyCatalog.Definitions[0].PublicLabel, Is.EqualTo("TOURING"));
            Assert.That(VehicleFamilyCatalog.Definitions[1].Id, Is.EqualTo(VehicleFamilyId.Buggy));
            Assert.That(VehicleFamilyCatalog.Definitions[1].PublicLabel, Is.EqualTo("BUGGY"));
            Assert.That(VehicleFamilyCatalog.Definitions[2].Id, Is.EqualTo(VehicleFamilyId.RcTruck));
            Assert.That(VehicleFamilyCatalog.Definitions[2].PublicLabel, Is.EqualTo("RC TRUCK"));
            Assert.That(VehicleFamilyCatalog.Definitions[3].Id, Is.EqualTo(VehicleFamilyId.Drift));
            Assert.That(VehicleFamilyCatalog.Definitions[3].PublicLabel, Is.EqualTo("DRIFT"));
        }

        [Test]
        public void WrappingIsDeterministicForPositiveNegativeAndUnknownInputs()
        {
            Assert.That(VehicleFamilyCatalog.Wrap(VehicleFamilyId.Touring, -1), Is.EqualTo(VehicleFamilyId.Drift));
            Assert.That(VehicleFamilyCatalog.Wrap(VehicleFamilyId.Drift, 1), Is.EqualTo(VehicleFamilyId.Touring));
            Assert.That(VehicleFamilyCatalog.Wrap(VehicleFamilyId.Buggy, 9), Is.EqualTo(VehicleFamilyId.RcTruck));
            Assert.That(VehicleFamilyCatalog.Wrap(VehicleFamilyId.Buggy, -10), Is.EqualTo(VehicleFamilyId.Drift));
            Assert.That(VehicleFamilyCatalog.Wrap((VehicleFamilyId)99, 1), Is.EqualTo(VehicleFamilyId.Buggy));
            Assert.That(VehicleFamilyCatalog.Wrap(VehicleFamilyId.Touring, int.MinValue),
                Is.EqualTo(VehicleFamilyId.Touring));
        }

        [Test]
        public void DefaultFactoryEntryCreatesTouringFamilyAtRequestedPose()
        {
            Pose pose = new Pose(new Vector3(4f, 3f, 2f), Quaternion.Euler(0f, 37f, 0f));
            GameObject vehicle = Track(PrototypeVehicleFactory.Create(pose));

            Assert.That(vehicle.transform.position, Is.EqualTo(pose.position));
            Assert.That(vehicle.transform.rotation, Is.EqualTo(pose.rotation));
            Assert.That(vehicle.GetComponent<VehicleFamilyVisual>().FamilyId, Is.EqualTo(VehicleFamilyId.Touring));
        }

        [Test]
        public void EveryFamilyHasDistinctTaggedBodyVisualsAndIdenticalCompetitiveSetup()
        {
            GameObject baseline = Track(PrototypeVehicleFactory.Create(default, VehicleFamilyId.Touring));
            Rigidbody baselineBody = baseline.GetComponent<Rigidbody>();
            BoxCollider baselineChassis = baseline.GetComponent<BoxCollider>();
            WheelCollider[] baselineWheels = GetOrderedWheels(baseline);

            foreach (VehicleFamilyDefinition definition in VehicleFamilyCatalog.Definitions)
            {
                GameObject vehicle = definition.Id == VehicleFamilyId.Touring
                    ? baseline
                    : Track(PrototypeVehicleFactory.Create(default, definition.Id));
                VehicleFamilyVisual visual = vehicle.GetComponent<VehicleFamilyVisual>();
                Renderer[] allRenderers = vehicle.GetComponentsInChildren<Renderer>(true);
                Rigidbody rigidbody = vehicle.GetComponent<Rigidbody>();
                BoxCollider chassis = vehicle.GetComponent<BoxCollider>();
                WheelCollider[] wheels = GetOrderedWheels(vehicle);

                Assert.That(visual, Is.Not.Null);
                Assert.That(visual.FamilyId, Is.EqualTo(definition.Id));
                Assert.That(visual.SourceRenderers.Count, Is.GreaterThan(visual.ColorableBodyRenderers.Count));
                Assert.That(visual.ColorableBodyRenderers.Count, Is.GreaterThanOrEqualTo(2));
                Assert.That(GetFamilyPresentationPivot(vehicle).Find("Body"), Is.Not.Null);
                foreach (Renderer source in visual.SourceRenderers)
                {
                    CollectionAssert.Contains(allRenderers, source);
                    Assert.That(source.name, Does.Not.StartWith("WheelVisual"));
                    Assert.That(source, Is.TypeOf<MeshRenderer>());
                }
                foreach (Renderer colorable in visual.ColorableBodyRenderers)
                {
                    Assert.That(colorable.name, Does.StartWith("Body"));
                    CollectionAssert.Contains(allRenderers, colorable);
                    Assert.That(colorable, Is.TypeOf<MeshRenderer>());
                }

                Assert.That(vehicle.GetComponent<VehicleController>().IsConfigured, Is.True);
                Assert.That(rigidbody.mass, Is.EqualTo(baselineBody.mass));
                Assert.That(rigidbody.interpolation, Is.EqualTo(baselineBody.interpolation));
                Assert.That(rigidbody.collisionDetectionMode, Is.EqualTo(baselineBody.collisionDetectionMode));
                Assert.That(chassis.size, Is.EqualTo(baselineChassis.size));
                Assert.That(wheels, Has.Length.EqualTo(4));
                for (int i = 0; i < wheels.Length; i++)
                {
                    Assert.That(wheels[i].transform.localPosition,
                        Is.EqualTo(baselineWheels[i].transform.localPosition));
                    Assert.That(wheels[i].radius, Is.EqualTo(baselineWheels[i].radius));
                    Assert.That(wheels[i].mass, Is.EqualTo(baselineWheels[i].mass));
                    Assert.That(wheels[i].suspensionDistance, Is.EqualTo(baselineWheels[i].suspensionDistance));
                    Assert.That(wheels[i].suspensionSpring.spring,
                        Is.EqualTo(baselineWheels[i].suspensionSpring.spring));
                    Assert.That(wheels[i].suspensionSpring.damper,
                        Is.EqualTo(baselineWheels[i].suspensionSpring.damper));
                }

                Collider[] colliders = vehicle.GetComponentsInChildren<Collider>(true);
                Assert.That(colliders, Has.Length.EqualTo(5),
                    "Generated visual primitives must not alter the shared collision footprint.");
                foreach (Renderer renderer in allRenderers)
                    Assert.That(renderer, Is.TypeOf<MeshRenderer>(),
                        "Every prototype renderer must remain eligible for current visual-style discovery.");
            }

            Assert.That(GetFamilyPresentationPivot(baseline).Find("Body_TouringCabin"), Is.Not.Null);
            Assert.That(GetFamilyPresentationPivot(FindFamily(VehicleFamilyId.Buggy)).Find("Body_BuggyCockpit"),
                Is.Not.Null);
            Assert.That(GetFamilyPresentationPivot(FindFamily(VehicleFamilyId.RcTruck)).Find("Body_TruckCab"),
                Is.Not.Null);
            Assert.That(GetFamilyPresentationPivot(FindFamily(VehicleFamilyId.Drift)).Find("Body_DriftWing"),
                Is.Not.Null);
        }

        [Test]
        public void ModelPrefabsUseTheDefaultScaleInLocalAndOnlineCars()
        {
            const float scale = .5625f;
            Assert.That(VehicleModelPrefab.DefaultScale, Is.EqualTo(scale));
            GameObject rig = Resources.Load<GameObject>("ClubVehiclePhysics");
            Assert.That(rig, Is.Not.Null);
            BoxCollider rigChassis = rig.GetComponent<BoxCollider>();
            Assert.That(rig.GetComponent<VehicleController>().IsConfigured, Is.True);
            foreach (VehicleFamilyDefinition family in VehicleFamilyCatalog.Definitions)
            {
                GameObject model = Resources.Load<GameObject>($"VehicleArt/Club{family.Id}/Model");
                Assert.That(model, Is.Not.Null);
                Assert.That(model.transform.localScale, Is.EqualTo(Vector3.one * scale));
                Assert.That(model.GetComponentsInChildren<Collider>(true), Is.Empty);
                Assert.That(model.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
                Assert.That(model.transform.Find("Wheel_FL/WheelVisual/WheelHub"), Is.Not.Null);

                Pose pose = new Pose(Vector3.zero, Quaternion.identity);
                GameObject local = Track(PrototypeVehicleFactory.Create(pose, family.Id));
                GameObject proxy = Track(PrototypeVehicleFactory.CreatePresentationProxy(pose, family.Id));
                Assert.That(proxy.GetComponentsInChildren<Renderer>(true),
                    Has.Length.EqualTo(proxy.GetComponent<VehicleFamilyVisual>().SourceRenderers.Count + 8));
                Assert.That(local.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(local.GetComponent<BoxCollider>().size, Is.EqualTo(rigChassis.size));
                Assert.That(local.GetComponent<BoxCollider>().center, Is.EqualTo(rigChassis.center));
                foreach (WheelCollider wheel in local.GetComponentsInChildren<WheelCollider>())
                {
                    Vector3 anchor = wheel.transform.localPosition;
                    Vector3 modelAxle = model.transform.Find(wheel.name).localPosition * scale;
                    Assert.That(anchor.x, Is.EqualTo(modelAxle.x).Within(.0001f));
                    Assert.That(anchor.z, Is.EqualTo(modelAxle.z).Within(.0001f));
                }
                Assert.That(local.transform.Find("Wheel_FL").GetComponent<WheelCollider>().radius, Is.EqualTo(.25f));
                Assert.That(local.transform.Find("Wheel_FL/WheelVisual").localScale, Is.EqualTo(Vector3.one * scale));
                Assert.That(GetFamilyPresentationPivot(local).Find("Body").localScale, Is.EqualTo(Vector3.one * scale));
                Assert.That(GetFamilyPresentationPivot(proxy).Find("Body").localScale, Is.EqualTo(Vector3.one * scale));
                Assert.That(proxy.transform.Find("WheelVisual").localPosition.y,
                    Is.EqualTo(-.309375f).Within(.0001f));
            }
        }

        [Test]
        public void FamilySwapUsesTheEditedPrefabScaleAndRetainsTheWheelObjects()
        {
            GameObject model = Resources.Load<GameObject>("VehicleArt/ClubRcTruck/Model");
            Assert.That(model, Is.Not.Null);
            Vector3 savedScale = model.transform.localScale;
            try
            {
                model.transform.localScale = Vector3.one * .6f;
                var pose = new Pose(Vector3.zero, Quaternion.identity);
                GameObject car = Track(PrototypeVehicleFactory.Create(pose));
                Transform tire = car.transform.Find("Wheel_FL/WheelVisual");
                Transform pivot = GetFamilyPresentationPivot(car);
                float tireContactY = tire.position.y - .25f * tire.localScale.y;

                using var replacement = PrototypeVehicleFactory.PrepareFamilyVisualReplacement(car, VehicleFamilyId.RcTruck);
                replacement.Commit();

                Assert.That(GetFamilyPresentationPivot(car), Is.SameAs(pivot));
                Assert.That(pivot.Find("Body").localScale, Is.EqualTo(Vector3.one * .6f));
                Assert.That(car.transform.Find("Wheel_FL/WheelVisual"), Is.SameAs(tire));
                Assert.That(tire.localScale, Is.EqualTo(Vector3.one * .6f));
                Assert.That(tire.parent.localPosition.x, Is.EqualTo(-.36f).Within(.0001f));
                Assert.That(tire.parent.localPosition.z, Is.EqualTo(.33f).Within(.0001f));
                Assert.That(tire.localPosition.x, Is.Zero.Within(.0001f));
                Assert.That(tire.localPosition.z, Is.Zero.Within(.0001f));
                Assert.That(tire.position.y - .25f * tire.localScale.y, Is.EqualTo(tireContactY).Within(.0001f));
            }
            finally
            {
                model.transform.localScale = savedScale;
            }
        }

        [Test]
        public void FactoryRejectsUnknownFamilyBeforeCreatingAPlayerObject()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                PrototypeVehicleFactory.Create(default, (VehicleFamilyId)99));
        }

        [Test]
        public void StagedReplacementRollsBackWithoutTouchingCurrentVehicle()
        {
            GameObject vehicle = Track(PrototypeVehicleFactory.Create(default, VehicleFamilyId.Touring));
            VehicleFamilyVisual visual = vehicle.GetComponent<VehicleFamilyVisual>();
            Transform presentationPivot = GetFamilyPresentationPivot(vehicle);
            Renderer originalBody = presentationPivot.Find("Body").GetComponent<Renderer>();
            int originalChildCount = vehicle.transform.childCount;
            int originalVisualChildCount = presentationPivot.childCount;

            VehicleFamilyVisualReplacement replacement =
                PrototypeVehicleFactory.PrepareFamilyVisualReplacement(vehicle, VehicleFamilyId.Buggy);

            Assert.That(visual.FamilyId, Is.EqualTo(VehicleFamilyId.Touring));
            Assert.That(presentationPivot.Find("Body").GetComponent<Renderer>(), Is.SameAs(originalBody));
            Assert.That(replacement.NewSourceRenderers, Has.Count.GreaterThan(visual.SourceRenderers.Count));
            foreach (Renderer staged in replacement.NewSourceRenderers)
                Assert.That(staged.gameObject.activeSelf, Is.False);

            replacement.Dispose();

            Assert.That(visual.FamilyId, Is.EqualTo(VehicleFamilyId.Touring));
            Assert.That(presentationPivot.Find("Body").GetComponent<Renderer>(), Is.SameAs(originalBody));
            Assert.That(vehicle.transform.childCount, Is.EqualTo(originalChildCount));
            Assert.That(presentationPivot.childCount, Is.EqualTo(originalVisualChildCount));
        }

        [Test]
        public void CommittedReplacementPreservesRootPhysicsWheelsAndController()
        {
            GameObject vehicle = Track(PrototypeVehicleFactory.Create(default, VehicleFamilyId.Touring));
            Rigidbody body = vehicle.GetComponent<Rigidbody>();
            BoxCollider chassis = vehicle.GetComponent<BoxCollider>();
            VehicleController controller = vehicle.GetComponent<VehicleController>();
            WheelCollider[] wheels = GetOrderedWheels(vehicle);
            VehicleFamilyVisual visual = vehicle.GetComponent<VehicleFamilyVisual>();

            VehicleFamilyVisualReplacement replacement =
                PrototypeVehicleFactory.PrepareFamilyVisualReplacement(vehicle, VehicleFamilyId.RcTruck);
            replacement.Commit();

            Assert.That(vehicle.GetComponent<Rigidbody>(), Is.SameAs(body));
            Assert.That(vehicle.GetComponent<BoxCollider>(), Is.SameAs(chassis));
            Assert.That(vehicle.GetComponent<VehicleController>(), Is.SameAs(controller));
            Assert.That(vehicle.GetComponent<VehicleFamilyVisual>(), Is.SameAs(visual));
            Assert.That(GetOrderedWheels(vehicle), Is.EqualTo(wheels));
            Assert.That(visual.FamilyId, Is.EqualTo(VehicleFamilyId.RcTruck));
            Assert.That(GetFamilyPresentationPivot(vehicle).Find("Body_TruckCab"), Is.Not.Null);
            Assert.That(GetFamilyPresentationPivot(vehicle).Find("Body_TouringCabin"), Is.Null);
            Assert.That(vehicle.GetComponentsInChildren<Collider>(true), Has.Length.EqualTo(5));
        }

        private GameObject Track(GameObject gameObject)
        {
            created.Add(gameObject);
            return gameObject;
        }

        private GameObject FindFamily(VehicleFamilyId familyId)
        {
            return created.Find(gameObject =>
                gameObject != null && gameObject.GetComponent<VehicleFamilyVisual>()?.FamilyId == familyId);
        }

        private static Transform GetFamilyPresentationPivot(GameObject vehicle)
        {
            Assert.That(vehicle, Is.Not.Null);
            VehicleFamilyVisual visual = vehicle.GetComponent<VehicleFamilyVisual>();
            Assert.That(visual, Is.Not.Null);
            Assert.That(visual.PresentationPivot, Is.Not.Null);
            return visual.PresentationPivot;
        }

        private static WheelCollider[] GetOrderedWheels(GameObject vehicle)
        {
            return new[]
            {
                vehicle.transform.Find("Wheel_FL").GetComponent<WheelCollider>(),
                vehicle.transform.Find("Wheel_FR").GetComponent<WheelCollider>(),
                vehicle.transform.Find("Wheel_RL").GetComponent<WheelCollider>(),
                vehicle.transform.Find("Wheel_RR").GetComponent<WheelCollider>()
            };
        }
    }
}
