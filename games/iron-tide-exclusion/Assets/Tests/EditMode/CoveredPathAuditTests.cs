using NUnit.Framework;
using UnityEngine;

public sealed class CoveredPathAuditTests
{
    [Test]
    public void PendingFramesOldTargetsAndUnrelatedTravelNeverAdvanceTheOrder()
    {
        var audit = new CoveredPathAudit();
        var destination = Vector3.forward * 3;
        audit.Begin(null, destination, Vector3.forward);
        audit.Sample(Vector3.zero, Vector3.forward * 6, true, 1, 1);
        audit.Sample(Vector3.forward, destination, false, 2, 2);
        audit.Sample(Vector3.forward * 2, destination, true, 3, 3);
        audit.Sample(Vector3.forward * 2.6f, destination, true, 3, 3);
        Assert.That(audit.Samples, Is.EqualTo(1));
        audit.Sample(new Vector3(1, 0, 2.1f), destination, true, 4, 4);
        Assert.That(audit.Verified, Is.False);
        Assert.That(audit.Progress, Is.EqualTo(.1f).Within(.0001f));
        audit.Sample(new Vector3(1, 0, 2.25f), destination, true, 5, 5);
        Assert.That(audit.Verified, Is.True);
        Assert.That(audit.Began, Is.EqualTo(3));
    }

    [Test]
    public void DroppedPathCannotBeStitchedAcrossASecondDestination()
    {
        var audit = new CoveredPathAudit();
        var target = Vector3.right * 2;
        audit.Begin(null, target, Vector3.right);
        audit.Sample(Vector3.zero, target, true, 0, 0);
        audit.Sample(target, target + Vector3.up * 5.25f, true, 1, 1);
        audit.Sample(target, target, true, 2, 2);
        Assert.That(audit.Samples, Is.EqualTo(1));
        Assert.That(audit.Verified, Is.False);
        audit.Begin(null, target, Vector3.right);
        audit.Sample(Vector3.zero, target, true, 3, 3);
        audit.Sample(Vector3.right, target, true, 4, 4);
        Assert.That(audit.Verified, Is.True);
    }
}
