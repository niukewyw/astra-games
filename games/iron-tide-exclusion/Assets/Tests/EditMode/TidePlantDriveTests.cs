using System;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TidePlantDriveTests
{
    private Transform frame, wheel, west, east;
    private Quaternion wheelHome, westHome, eastHome;
    private TidePlantDrive plant;

    private static Transform Joint(Transform parent, string key)
        => Array.Find(parent.GetComponentsInChildren<Transform>(true), t => t.name == key);

    [SetUp]
    public void Mount()
    {
        frame = new GameObject("Plant drive test").transform;
        frame.SetPositionAndRotation(new Vector3(5.5f, 2f, -1f), Quaternion.Euler(4f, 71f, -8f));
        Transform Instance(string key, Vector3 point, float yaw)
        {
            var source = Resources.Load<GameObject>("Station/FoundryTide" + key);
            Assert.That(source, Is.Not.Null);
            var unit = Object.Instantiate(source, frame, false).transform;
            unit.SetLocalPositionAndRotation(point, Quaternion.Euler(0f, yaw, 0f));
            return unit;
        }
        wheel = Joint(Instance("Condense", new Vector3(18, 0, 6), -90), "TideImpeller");
        Transform a = Instance("BankA", new Vector3(-3.87f, 3.38f, -9.17f), 180);
        Transform b = Instance("BankB", new Vector3(3.87f, 3.38f, -9.17f), 180);
        west = Joint(a, "LockFlag");
        east = Joint(b, "LockFlag");
        wheelHome = wheel.rotation;
        westHome = west.rotation;
        eastHome = east.rotation;
        plant = new TidePlantDrive(wheel, a, b);
        plant.Bind(frame);
    }

    [TearDown]
    public void Dispose() => Object.DestroyImmediate(frame.gameObject);

    private void Flags(float angleA, float angleB)
    {
        Assert.That(Quaternion.Angle(westHome, west.rotation), Is.EqualTo(angleA).Within(.1f));
        Assert.That(Quaternion.Angle(eastHome, east.rotation), Is.EqualTo(angleB).Within(.1f));
    }

    private void Rotor(float angle)
    {
        var expected = Quaternion.AngleAxis(angle, -frame.right) * wheelHome;
        Assert.That(Quaternion.Angle(expected, wheel.rotation), Is.LessThan(.11f));
    }

    [TestCase(0, 24)]
    [TestCase(1, 39)]
    [TestCase(2, 12)]
    [TestCase(3, 54)]
    [TestCase(7, 0)]
    public void RestoringBeforeTheFirstFrameSetsBothBanksAndTheCoolingLoad(int mask, float speed)
    {
        plant.SetStage(0, false);
        plant.SetStage(mask, false);
        Flags((mask & 1) != 0 ? 90f : 0f, (mask & 2) != 0 ? 90f : 0f);
        plant.Step(1f, false);
        Rotor(speed);
        var pos = frame.InverseTransformPoint(wheel.position);
        Assert.That(Vector3.Distance(pos, new Vector3(18.609f, 8.377f, 5.692f)), Is.LessThan(.0004f));
    }

    [Test]
    public void OneSideTurnsIndependentlyAndThePauseHoldsItsPose()
    {
        plant.SetStage(0, false);
        plant.Step(.1f, false);
        plant.SetStage(2, false);
        plant.Step(.2f, false);
        Flags(0, 45);
        Quaternion held = wheel.rotation;
        plant.Step(0, false);
        Flags(0, 45);
        Assert.That(wheel.rotation, Is.EqualTo(held));
        plant.Step(.2f, false);
        Flags(0, 90);
        plant.SetStage(3, true);
        Flags(90, 90);
        held = wheel.rotation;
        plant.Step(1, true);
        Assert.That(Quaternion.Angle(held, wheel.rotation), Is.EqualTo(9f).Within(.1f));
    }

    [TestCase(1)]
    [TestCase(90)]
    [TestCase(490)]
    public void SyncCoastsToRestWithoutExtrapolatingTheFinalFrame(int samples)
    {
        plant.SetStage(3, false);
        plant.Step(.5f, false);
        plant.SetStage(7, false);
        for (int i=0; i<samples; i++) plant.Step(3.5f / samples, false);
        Rotor(27f + 81f);
        plant.Step(90, false);
        Rotor(108f);
        Flags(90, 90);
    }
}
