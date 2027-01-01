using NUnit.Framework;
using UnityEngine;

public sealed class SentinelAttentionTests
{
    [Test]
    public void AGlanceAtAnotherSentryDoesNotSupplyACombatTarget()
    {
        var aim=default(SentinelAttention);
        var contact=default(SentinelAwareness);
        Assert.That(aim.Listen(new Vector3(6,2,0),3,SentinelCue.Friendly),Is.True);
        Assert.That(aim.Direction,Is.EqualTo(Vector3.right));
        Assert.That(aim.Active(3.4f),Is.True);
        Assert.That(aim.Urgent(3.4f),Is.False);
        Assert.That(aim.Active(3.45f),Is.False);
        Assert.That(contact.Remembered(3.4f),Is.False);
    }

    [Test]
    public void ARecentRealImpactTakesPriorityOverAConflictingSound()
    {
        var aim=default(SentinelAttention);
        Assert.That(aim.Listen(Vector3.left,1,SentinelCue.Rifle),Is.True);
        Assert.That(aim.Listen(Vector3.back,1.05f,SentinelCue.Impact),Is.True);
        Assert.That(aim.Listen(Vector3.right,1.20f,SentinelCue.Rifle),Is.False);
        Assert.That(aim.Listen(Vector3.left,1.28f,SentinelCue.Friendly),Is.False);
        Assert.That(aim.Direction,Is.EqualTo(Vector3.back));
        Assert.That(aim.Listen(Vector3.right,1.34f,SentinelCue.Rifle),Is.True);
        Assert.That(aim.Direction,Is.EqualTo(Vector3.right));
    }

    [Test]
    public void QuietRejectedCuesCannotKeepAStaleBearingAlive()
    {
        var aim=default(SentinelAttention);
        Assert.That(aim.Listen(Vector3.forward,5,SentinelCue.Rifle),Is.True);
        Assert.That(aim.Listen(Vector3.right,5.15f,SentinelCue.Friendly),Is.False);
        Assert.That(aim.Urgent(5.69f),Is.True);
        Assert.That(aim.Active(5.71f),Is.False);
        Assert.That(aim.Urgent(5.71f),Is.False);
    }

    [TestCase(0f,0f,0f)]
    [TestCase(float.NaN,1f,2f)]
    [TestCase(1f,float.PositiveInfinity,2f)]
    [TestCase(1f,0f,float.NaN)]
    [TestCase(1f,0f,-1f)]
    public void InvalidOrVerticalStimulusCannotReplaceDirection(float x,float z,float time)
    {
        var aim=default(SentinelAttention);
        Assert.That(aim.Listen(Vector3.back,.5f,SentinelCue.Impact),Is.True);
        Assert.That(aim.Listen(new Vector3(x,20,z),time,SentinelCue.Impact),Is.False);
        Assert.That(aim.Direction,Is.EqualTo(Vector3.back));
        Assert.That(aim.Active(1.21f),Is.False);
    }
}
