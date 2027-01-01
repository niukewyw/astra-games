using NUnit.Framework;
using UnityEngine;

public sealed class SentinelImpactTests
{
    [TestCase(EnemyType.Scout)]
    [TestCase(EnemyType.Guardian)]
    public void OnlyAcceptedDamageReplacesWorldContactAndKillListenersSeeTheLethalContact(EnemyType type)
    {
        var target = new GameObject("Impact target");
        var source = new GameObject("Weapon source");
        try
        {
            target.transform.SetPositionAndRotation(new Vector3(3, 2, 8), Quaternion.Euler(0, 77, 0));
            var player = source.AddComponent<PlayerController>();
            target.AddComponent<CapsuleCollider>();
            target.AddComponent<SteeringMovementAgent>();
            var actor = target.AddComponent<EnemyAI>();
            actor.enabled = false;
            actor.Initialize(type, player, null);
            var first = new DamageInfo(5, new Vector3(3.2f,1.9f,7.8f), new Vector3(.2f,-.1f,1f), source);
            var second = new DamageInfo(actor.MaxHealth, new Vector3(2.7f,2.3f,7.9f), new Vector3(.8f,.1f,.4f), source);
            Assert.That(actor.ApplyDamage(first), Is.True);
            foreach (var amount in new[] { 0f, -2f, float.NaN, float.PositiveInfinity })
            {
                Assert.That(actor.ApplyDamage(new DamageInfo(amount, second.Point, second.Direction, source)), Is.False);
                Assert.That(actor.LastImpactPoint, Is.EqualTo(first.Point));
                Assert.That(actor.LastImpactDirection, Is.EqualTo(first.Direction));
            }
            int kills = 0;
            actor.Killed += () =>
            {
                ++kills;
                Assert.That(actor.LastImpactPoint, Is.EqualTo(second.Point));
                Assert.That(actor.LastImpactDirection, Is.EqualTo(second.Direction));
            };
            Assert.That(actor.ApplyDamage(second), Is.True);
            Assert.That(actor.ApplyDamage(first), Is.False);
            Assert.That(kills, Is.EqualTo(1));
            Assert.That(actor.LastImpactPoint, Is.EqualTo(second.Point));
            Assert.That(actor.LastImpactDirection, Is.EqualTo(second.Direction));
        }
        finally
        {
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(source);
        }
    }
}
