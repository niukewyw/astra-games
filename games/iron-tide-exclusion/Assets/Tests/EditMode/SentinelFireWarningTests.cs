using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SentinelFireWarningTests
{
    private GameObject root;
    private Camera view;

    [SetUp]
    public void Open()
    {
        root = new GameObject("Warning fixture");
        view = root.AddComponent<Camera>();
        view.enabled = false;
        view.aspect = 16f / 9f;
        view.nearClipPlane = .1f;
        view.farClipPlane = 80f;
        view.fieldOfView = 60f;
    }

    [TearDown]
    public void Close() => Object.DestroyImmediate(root);

    private SentinelFireWarning Signal(Vector3 source, float elapsed = .5f, float hold = 0f, int sequence = 1)
        => new SentinelFireWarning(null, sequence, EnemyType.Guardian, view, source, .68f, elapsed, hold, .20f);

    [TestCase(0, 0, 10, false)]
    [TestCase(-14, 0, 10, true)]
    [TestCase(0, 9, 10, true)]
    [TestCase(0, 0, -10, true)]
    [TestCase(0, 0, 100, true)]
    public void BearingUsesShooterOriginAndCameraProjection(float x, float y, float z, bool outside)
    {
        var source = new Vector3(x, y, z);
        var result = Signal(source);
        Assert.That(result.Offscreen, Is.EqualTo(outside));
        Assert.That(Vector3.Distance(result.Direction, source.normalized), Is.LessThan(.00001f));
        Assert.That(result.Source, Is.EqualTo(source));
    }

    [Test]
    public void RotatingTheCameraChangesProjectionWithoutMovingTheThreat()
    {
        var first = Signal(Vector3.back * 6);
        root.transform.rotation = Quaternion.Euler(0, 180, 0);
        var second = Signal(first.Source);
        Assert.That(first.Offscreen && !second.Offscreen, Is.True);
        Assert.That(first.Direction, Is.EqualTo(second.Direction));
    }

    [Test]
    public void AStaggerRetainsLockedAimAndExtendsEta()
    {
        var charging = Signal(Vector3.forward, .41f);
        var frozen = Signal(Vector3.forward, .51f);
        var staggered = Signal(Vector3.forward, .51f, .12f);
        Assert.That(charging.AimLocked, Is.False);
        Assert.That(staggered.AimLocked && frozen.AimLocked, Is.True);
        Assert.That(staggered.Progress, Is.EqualTo(frozen.Progress));
        Assert.That(staggered.Remaining, Is.EqualTo(.29f).Within(.0001f));
        Assert.That(frozen.Remaining, Is.EqualTo(.17f).Within(.0001f));
    }

    [Test]
    public void CoexistingWarningsKeepEqualTimeOrder()
    {
        var list = new List<SentinelFireWarning>(3);
        Signal(Vector3.forward, .2f, 0, 8).AppendSorted(list);
        Signal(Vector3.right, .55f, 0, 12).AppendSorted(list);
        Signal(Vector3.left, .55f, 0, 2).AppendSorted(list);
        Assert.That(list.ConvertAll(w => w.Sequence), Is.EqualTo(new[] { 12, 2, 8 }));
    }

    [Test]
    public void InactiveEncounterClearsLastFrameAndNeverPublishesUninitializedActors()
    {
        var list = new List<SentinelFireWarning> { Signal(Vector3.forward) };
        var encounter = root.AddComponent<CombatEncounter>();
        var actor = root.AddComponent<EnemyAI>();
        Assert.That(actor.TryGetFireWarning(view, out _), Is.False);
        Assert.That(encounter.CollectFireWarnings(view, list), Is.Zero);
        Assert.That(list, Is.Empty);
        list.Add(Signal(Vector3.back));
        Assert.That(encounter.CollectFireWarnings(null, list), Is.Zero);
        Assert.That(list, Is.Empty);
    }
}
