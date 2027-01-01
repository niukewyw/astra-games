using NUnit.Framework;
using UnityEngine;

public sealed class CryoSentryLogicTests
{
    private static readonly Vector3 Pivot = new Vector3(0f, 3f, 23f);
    private static readonly Vector3 Point = new Vector3(0f, 1.5f, 16f);
    private static CryoSentryLogic Fresh(bool reverse = false, string difficulty = "standard")
        => new CryoSentryLogic(Pivot, Vector3.back, 0, reverse, difficulty);
    private static CryoObservation Seen(float speed = 0f, bool crouched = false, bool sprint = false)
        => new CryoObservation(Point, true, true, speed, crouched, sprint);

    [Test]
    public void BothDoorsAndTheCompartmentBoundaryAreNecessary()
    {
        Assert.That(CryoSentryLogic.Inside(true, true, 13.601f), Is.True);
        Assert.That(CryoSentryLogic.Inside(false, true, 16f), Is.False);
        Assert.That(CryoSentryLogic.Inside(true, false, 16f), Is.False);
        foreach (var z in new[] { 0f, 13.6f, float.NaN, float.PositiveInfinity })
            Assert.That(CryoSentryLogic.Inside(true, true, z), Is.False);
    }

    [Test]
    public void RotatedConeHasFiniteRangeAndAnEllipticalEdge()
    {
        var axis = Quaternion.Euler(25f, 77f, 0f);
        bool Inside(Vector3 local) => CryoSentryLogic.InCone(Pivot, axis, Pivot + axis * local);
        Assert.That(Inside(new Vector3(0, 0, 17.99f)), Is.True);
        Assert.That(Inside(new Vector3(0, 0, 18.1f)), Is.False);
        Assert.That(Inside(new Vector3(0, 0, -3)), Is.False);
        Assert.That(Inside(new Vector3(2.5f, 0, 10)), Is.True);
        Assert.That(Inside(new Vector3(2.8f, 0, 10)), Is.False);
        Assert.That(Inside(new Vector3(0, -4.9f, 10)), Is.True);
        Assert.That(Inside(new Vector3(0, -5.2f, 10)), Is.False);
        Assert.That(Inside(new Vector3(2.5f, 4.9f, 10)), Is.False);
    }

    [Test]
    public void SweepIsIndependentOfHiddenTargetsAndReachesBothStops()
    {
        var a = Fresh();
        var b = Fresh(true);
        float minimum = 0f, maximum = 0f;
        for (int i = 0; i < 700; ++i)
        {
            a.Tick(.01f, Pivot, false, Seen(8, false, true));
            b.Tick(.01f, Pivot, false, default);
            Assert.That(a.Detection01, Is.Zero);
            Assert.That(a.IsCharging || a.HasLineOfSight, Is.False);
            Assert.That(a.AimPoint.x, Is.EqualTo(-b.AimPoint.x).Within(.0002f));
            float angle = Vector3.SignedAngle(Vector3.back,
                Vector3.ProjectOnPlane(a.AimPoint - Pivot, Vector3.up), Vector3.up);
            minimum = Mathf.Min(minimum, angle);
            maximum = Mathf.Max(maximum, angle);
        }
        Assert.That(minimum, Is.EqualTo(-52f).Within(.02f));
        Assert.That(maximum, Is.EqualTo(52f).Within(.02f));
    }

    [Test]
    public void BriefCrouchCanSlipThroughButSustainedExposureCanStillBeCaught()
    {
        float Acquire(CryoObservation sight)
        {
            var model = Fresh();
            for (int frame = 1; frame <= 240; ++frame)
                if (model.Tick(.01f, Pivot, true, sight) == CryoAction.Charge) return frame * .01f;
            return 100f;
        }
        Assert.That(Acquire(Seen(8f, false, true)), Is.InRange(.20f, .23f));
        Assert.That(Acquire(Seen(4.9f)), Is.InRange(.42f, .45f));
        Assert.That(Acquire(Seen()), Is.InRange(.69f, .72f));
        Assert.That(Acquire(Seen(2.5f, true)), Is.InRange(1.84f, 1.87f));
        var stealth = Fresh();
        for (int i = 0; i < 85; i++) stealth.Tick(.01f, Pivot, true, Seen(2.5f, true));
        Assert.That(stealth.Alerted, Is.False);
        Assert.That(stealth.Detection01, Is.InRange(.44f, .48f));
        for (int i = 0; i < 60; i++) stealth.Tick(.01f, Pivot, true, default);
        Assert.That(stealth.Detection01, Is.Zero);
    }

    [TestCase(30, "casual", 1.08f)]
    [TestCase(60, "standard", .94f)]
    [TestCase(120, "veteran", .84f)]
    public void FrozenShotCannotLeadASidestepOrShortenItsWarning(int fps, string level, float warning)
    {
        var model = Fresh(false, level);
        float step = 1f / fps;
        int start = -1, locked = -1, shot = -1;
        for (int frame = 0; frame < fps * 3; ++frame)
        {
            Vector3 goal = locked < 0 ? Point : Point + Vector3.right;
            var seen = new CryoObservation(goal, true, true, 4.8f, false, false);
            var action = model.Tick(step, Pivot, true, seen);
            if (action == CryoAction.Charge) start = frame;
            if (model.Locked && locked < 0) locked = frame;
            if (locked >= 0) Assert.That(model.AimPoint, Is.EqualTo(Point));
            if (action == CryoAction.Fire) { shot = frame; break; }
        }
        Assert.That(start, Is.GreaterThan(0));
        Assert.That(locked, Is.GreaterThan(start));
        Assert.That((shot - start) * step, Is.InRange(warning - .0001f, warning + step + .0001f));
        Assert.That((shot - locked) * step, Is.InRange(.28f - step, .28f + step));
        Assert.That(model.IsCharging || model.Locked, Is.False);
        for (int i = 0; i < fps; ++i)
            Assert.That(model.Tick(step, Pivot, true, Seen()), Is.EqualTo(CryoAction.None));
    }

    private static CryoSentryLogic Charging()
    {
        var model = Fresh();
        for (int i = 0; i < 200 && !model.Locked; ++i) model.Tick(.01f, Pivot, true, Seen());
        Assert.That(model.Locked, Is.True);
        return model;
    }

    [TestCase("sensor")]
    [TestCase("barrel")]
    [TestCase("door")]
    public void CoverOrLeavingDuringLockClearsTheLiveWarning(string obstruction)
    {
        var model = Charging();
        var sight = obstruction == "sensor" ? default : new CryoObservation(Point, false, true, 0, false, false);
        var result = model.Tick(.016f, Pivot, obstruction != "door", sight);
        Assert.That(result, Is.EqualTo(CryoAction.None));
        Assert.That(model.IsCharging || model.Locked, Is.False);
        Assert.That(model.Remaining, Is.Zero);
        if (obstruction == "door") Assert.That(model.Alerted || model.HasLineOfSight, Is.False);
        for (int i = 0; i < 30; ++i)
            Assert.That(model.Tick(.01f, Pivot, true, Seen()), Is.EqualTo(CryoAction.None));
    }

    [Test]
    public void ImpactMemoryExpiresWithoutAVisualConfirmation()
    {
        var model = Fresh();
        model.Disturb(Point);
        Assert.That(model.Alerted, Is.True);
        for (int i = 0; i < 120; ++i)
        {
            Assert.That(model.Tick(.01f, Pivot, true, default), Is.EqualTo(CryoAction.None));
            Assert.That(model.AimPoint, Is.EqualTo(Point));
            Assert.That(model.HasLineOfSight, Is.False);
        }
        for (int i = 0; i < 90; ++i) model.Tick(.01f, Pivot, true, default);
        Assert.That(model.Alerted || model.IsCharging, Is.False);
        Assert.That(model.AimPoint, Is.Not.EqualTo(Point));
        Assert.That(model.WarningSequence, Is.Zero);
    }

    [Test]
    public void PulseCancelsAnActualLockAndCannotBeOverriddenByAnotherHit()
    {
        var model = Charging();
        var bait = Point + Vector3.right * 3;
        model.Divert(bait);
        model.Disturb(Point);
        Assert.That(model.IsCharging || model.Locked || model.Alerted || model.HasLineOfSight, Is.False);
        for (int i = 0; i < 320; ++i)
        {
            Assert.That(model.Tick(.01f, Pivot, true, Seen(8f, false, true)), Is.EqualTo(CryoAction.None));
            Assert.That(model.AimPoint, Is.EqualTo(bait));
            Assert.That(model.Detection01, Is.Zero);
        }
        for (int i = 0; i < 45; ++i)
            Assert.That(model.Tick(.01f, Pivot, true, Seen()), Is.EqualTo(CryoAction.None));
        Assert.That(model.Jammed, Is.False);
        Assert.That(model.WarningSequence, Is.EqualTo(1));
    }

    [Test]
    public void MisalignmentAndFrameHitchesCannotProduceAnInstantShot()
    {
        var model = Fresh();
        var sight = new CryoObservation(Point, true, false, 5, false, false);
        for (int i = 0; i < 140; ++i)
            Assert.That(model.Tick(.01f, Pivot, true, sight), Is.EqualTo(CryoAction.None));
        Assert.That(model.Tick(.01f, Pivot, true, Seen()), Is.EqualTo(CryoAction.Charge));
        Assert.That(model.Tick(1.3f, Pivot, true, Seen()), Is.EqualTo(CryoAction.None));
        Assert.That(model.Remaining, Is.GreaterThan(.85f));
        float before = model.Charge01;
        foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            Assert.That(model.Tick(invalid, Pivot, true, Seen()), Is.EqualTo(CryoAction.None));
        Assert.That(model.Charge01, Is.EqualTo(before));
    }

    [Test]
    public void DestroyedHeadCannotRestartAfterExitAndReentry()
    {
        var model = Charging();
        model.Disable();
        model.Disturb(Point);
        model.Divert(Point);
        for (int i = 0; i < 350; ++i)
            Assert.That(model.Tick(.02f, Pivot, i >= 60, Seen()), Is.EqualTo(CryoAction.None));
        Assert.That(model.Disabled, Is.True);
        Assert.That(model.HasLineOfSight || model.Alerted || model.Jammed || model.IsCharging, Is.False);
        Assert.That(model.WarningSequence, Is.EqualTo(1));
    }
}
