using NUnit.Framework;
using UnityEngine;

public sealed class IronTideExclusionContractTests
{
    [Test]
    public void NoiseEventPreservesTacticalInformation()
    {
        var source = new GameObject("NoiseTestSource");
        var position = new Vector3(3f, 1f, -2f);
        var noise = new NoiseEvent(position, 26f, 0.8f, source);
        Assert.That(noise.Position, Is.EqualTo(position));
        Assert.That(noise.Radius, Is.EqualTo(26f));
        Assert.That(noise.Intensity, Is.EqualTo(0.8f));
        Assert.That(noise.Source, Is.SameAs(source));
        Object.DestroyImmediate(source);
    }

    [Test]
    public void DamageInfoCarriesSourceAndDirection()
    {
        var source = new GameObject("DamageTestSource");
        var info = new DamageInfo(34f, Vector3.forward, Vector3.right, source);
        Assert.That(info.Amount, Is.EqualTo(34f));
        Assert.That(info.Point, Is.EqualTo(Vector3.forward));
        Assert.That(info.Direction, Is.EqualTo(Vector3.right));
        Assert.That(info.Source, Is.SameAs(source));
        Object.DestroyImmediate(source);
    }

    [Test]
    public void EnemyStateContractContainsMemoryLoopStates()
    {
        Assert.That(System.Enum.IsDefined(typeof(EnemyState), EnemyState.Patrol), Is.True);
        Assert.That(System.Enum.IsDefined(typeof(EnemyState), EnemyState.Investigate), Is.True);
        Assert.That(System.Enum.IsDefined(typeof(EnemyState), EnemyState.Combat), Is.True);
        Assert.That(System.Enum.IsDefined(typeof(EnemyState), EnemyState.Search), Is.True);
        Assert.That(System.Enum.IsDefined(typeof(EnemyState), EnemyState.Dead), Is.True);
    }
}
