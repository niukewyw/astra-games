using System;
using NUnit.Framework;

public sealed class CaptureIntegrityTests
{
    [TestCase(60, 120)]
    [TestCase(60, 60)]
    [TestCase(30, 144)]
    [TestCase(30, 50)]
    public void StableCadenceEnqueuesOneActualFramePerSlot(int target, int presentations)
    {
        var timer = new CaptureClock(target);
        int due = 0;
        for (int i = 0; i < presentations * 20; ++i)
        {
            double now = i / (double)presentations;
            if (timer.Due(now)) ++due;
            Assert.That(timer.Due(now), Is.False, "repeated callback fabricated a second frame");
        }
        Assert.That(due, Is.EqualTo(target * 20));
        Assert.That(timer.MissedSlots, Is.Zero);
    }

    [Test]
    public void JitterDoesNotTurnSixtyPresentationsIntoThirty()
    {
        var timer = new CaptureClock(60);
        for (int i = 0; i < 1800; ++i)
        {
            double now = i / 60.0 + (i % 2 == 0 ? .0004 : -.0004);
            Assert.That(timer.Due(now), Is.True);
        }
        Assert.That(timer.MissedSlots, Is.Zero);
    }

    [Test]
    public void LateFramesAreCountedWithoutBurstOrPhaseReset()
    {
        var timer = new CaptureClock(60);
        Assert.That(timer.Due(0), Is.True);
        Assert.That(timer.Due(.101), Is.True);
        Assert.That(timer.MissedSlots, Is.EqualTo(5));
        Assert.That(timer.Due(.102), Is.False);
        Assert.That(timer.Due(7.0 / 60), Is.True);
        Assert.That(timer.MissedSlots, Is.EqualTo(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptureClock(0));
    }

    [TestCase(443, 17.5927, .041856, false)]
    [TestCase(2674, 71.0228, .031115, false)]
    [TestCase(2239, 61.4259, .029573, false)]
    [TestCase(5281, 136.789, .033867, false)]
    [TestCase(599, 10, .021, true)]
    [TestCase(600, 10, .031, false)]
    public void CaptureRateIsNotInferredFromRequestedFps(int frames, double seconds, double p95, bool expected)
        => Assert.That(CaptureClock.AtTarget(frames, seconds, 60, p95), Is.EqualTo(expected));

    [TestCase(.0131, 17.6, 17.5927, .02, true)]
    [TestCase(.0097, 136.7893, 136.7890, .05, true)]
    [TestCase(.2, 9.8, 10, .001, false)]
    [TestCase(.01, 9.6, 10, .001, false)]
    [TestCase(.01, 10, 10, .4, false)]
    [TestCase(.01, 0, .01, 0, false)]
    public void OffsetAndDriftAreCheckedSeparately(double offset, double audio, double stop, double worst, bool expected)
        => Assert.That(CaptureClock.SoundAligned(offset, audio, stop, worst), Is.EqualTo(expected));

    [TestCase(31, 31, 32)]
    [TestCase(0, 0, 0)]
    public void EmptyBackbufferCannotPassWithChangingAlpha(int r, int g, int b)
    {
        var bytes = new byte[64 * 36 * 4];
        for (int i = 0; i < bytes.Length; i += 4)
        {
            bytes[i] = (byte)r; bytes[i + 1] = (byte)g; bytes[i + 2] = (byte)b; bytes[i + 3] = (byte)(i % 255);
        }
        var signal = FrameSignal.Measure(bytes, 64, 36);
        Assert.That(signal.Flat, Is.True);
        Assert.That(signal.Useful, Is.False);
        Assert.That(signal.Min, Is.EqualTo(r));
        Assert.That(signal.Max, Is.EqualTo(r));

        bytes[(64 + 1) * 4] = 255;
        var valid = FrameSignal.Measure(bytes, 64, 36);
        Assert.That(valid.Flat, Is.False);
        Assert.That(valid.Useful, Is.True);
        Assert.That(valid.Signature, Is.Not.EqualTo(signal.Signature));
        Assert.Throws<ArgumentException>(() => FrameSignal.Measure(bytes, 65, 36));
    }

    [Test]
    public void StaticReviewRetainsItsTwelveStepContrastRequirement()
    {
        FrameSignal values = default;
        values.Add(0, 0, 0);
        values.Add(11, 11, 11);
        Assert.That(values.Useful, Is.False);
        Assert.That(values.Flat, Is.False);
        values.Add(12, 12, 12);
        Assert.That(values.Useful, Is.True);
    }
}
