using NUnit.Framework;
using UnityEngine;

public sealed class CombatEncounterTests
{
    [Test]
    public void RadioDeliversAFrozenClueAndCannotExtendItsOwnLifetime()
    {
        var observed = new Vector3(1, 2, 3);
        var message = new SentinelSighting(observed, 10);
        observed += Vector3.forward * 5;
        var receiver = new SentinelAwareness();
        Assert.That(receiver.Receive(message, 10.1f), Is.False);
        Assert.That(receiver.Receive(message, 10.4f), Is.True);
        Assert.That(receiver.Position, Is.EqualTo(new Vector3(1, 2, 3)));
        Assert.That(receiver.Position, Is.Not.EqualTo(observed));
        Assert.That(receiver.FromRadio, Is.True);
        Assert.That(receiver.Recognition(10.6f, .2f), Is.Zero);
        Assert.That(receiver.Visible || receiver.Pursuing(10.6f), Is.False);
        Assert.That(receiver.Receive(message, 12.9f), Is.False);
        Assert.That(receiver.Remembered(message.ExpiresAt), Is.False);
        Assert.That(receiver.Receive(message, message.ExpiresAt), Is.False);
    }

    [Test]
    public void RadioCannotOverwriteVisibleOrNewerPersonalEvidence()
    {
        var receiver = new SentinelAwareness();
        receiver.Observe(Vector3.forward, 2);
        Assert.That(receiver.Receive(new SentinelSighting(Vector3.back, 2.1f), 2.5f), Is.False);
        receiver.LoseSight();
        Assert.That(receiver.Receive(new SentinelSighting(Vector3.back, 2.1f), 2.5f), Is.False);
        Assert.That(receiver.Hear(Vector3.left, 3), Is.True);
        Assert.That(receiver.Receive(new SentinelSighting(Vector3.back, 2.5f), 3.1f), Is.False);
        Assert.That(receiver.Position, Is.EqualTo(Vector3.left));
        Assert.That(receiver.Receive(new SentinelSighting(Vector3.back, 3.1f), 3.5f), Is.True);
        receiver.Observe(Vector3.right, 3.6f);
        Assert.That(receiver.FromRadio, Is.False);
        Assert.That(receiver.Recognition(3.6f, .2f), Is.Zero);
        Assert.That(receiver.Position, Is.EqualTo(Vector3.right));
    }

    [Test]
    public void InvalidOrDefaultReportsNeverCreateAContact()
    {
        var receiver = new SentinelAwareness();
        Assert.That(receiver.Receive(default, 0), Is.False);
        Assert.That(receiver.Receive(new SentinelSighting(Vector3.zero, float.NaN), 4), Is.False);
        Assert.That(receiver.Receive(new SentinelSighting(new Vector3(0, float.PositiveInfinity, 0), 3), 4), Is.False);
        Assert.That(receiver.Remembered(4), Is.False);
    }

    [Test]
    public void FireReservationsSeparateWarningsEvenWhenOneAttackIsInterrupted()
    {
        var fire = new SquadFireWindow();
        Assert.That(fire.TryReserve(1, .46f), Is.True);
        Assert.That(fire.TryReserve(1, .68f), Is.False);
        Assert.That(fire.TryReserve(1.46f, .68f), Is.False);
        Assert.That(fire.TryReserve(1.77f, .68f), Is.False);
        Assert.That(fire.TryReserve(1.8f, .68f), Is.True);
        Assert.That(fire.TryReserve(2.5f, .46f), Is.False);
        Assert.That(fire.TryReserve(float.NaN, .5f), Is.False);
        Assert.That(fire.TryReserve(3f, 0f), Is.False);
        Assert.That(fire.TryReserve(3f, .5f), Is.True);
    }

    [Test]
    public void EliteIsMoreDurableWithoutLosingTheDodgeWindow()
    {
        var guard = SentinelTuning.For(EnemyType.Guardian);
        var elite = SentinelTuning.EliteGuardian();
        Assert.That(CombatEncounter.ValidElite(elite), Is.True);
        Assert.That(elite.Health, Is.GreaterThan(guard.Health));
        Assert.That(elite.Speed, Is.GreaterThan(guard.Speed));
        Assert.That(elite.Damage, Is.EqualTo(guard.Damage));
        Assert.That(elite.WindupSeconds, Is.GreaterThanOrEqualTo(guard.WindupSeconds));
        Assert.That(elite.ReactionSeconds, Is.GreaterThanOrEqualTo(guard.ReactionSeconds));
        Assert.That(elite.ShotInterval, Is.GreaterThanOrEqualTo(guard.ShotInterval));
        elite.WindupSeconds = .1f;
        Assert.That(CombatEncounter.ValidElite(elite), Is.False);
        elite = SentinelTuning.EliteGuardian();
        elite.Damage = float.PositiveInfinity;
        Assert.That(CombatEncounter.ValidElite(elite), Is.False);
    }
}
