using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

public sealed class PassageYieldTests : NavigationFixture
{
    [Test]
    public void OpposingTrafficPicksOneSideToGiveWay()
    {
        Assert.That(PassageYield.ShouldYield(Vector3.forward, Vector3.forward, Vector3.back, true), Is.False);
        Assert.That(PassageYield.ShouldYield(Vector3.back, Vector3.back, Vector3.forward, false), Is.True);
    }

    [Test]
    public void StationaryGuardAndLeaderAreRespectedButFollowersAreIgnored()
    {
        Assert.That(PassageYield.ShouldYield(Vector3.forward, Vector3.forward, Vector3.zero, true), Is.True);
        Assert.That(PassageYield.ShouldYield(Vector3.forward, Vector3.forward, Vector3.forward, true), Is.True);
        Assert.That(PassageYield.ShouldYield(Vector3.forward, Vector3.back, Vector3.forward, false), Is.False);
        Assert.That(PassageYield.ShouldYield(Vector3.forward, new Vector3(1.3f, 0, .12f), Vector3.left, false), Is.False);
    }

    [Test]
    public void ShoulderAvoidsAnOccupiedLane()
    {
        Box(Vector3.zero, new Vector3(16, .4f, 16));
        Bake();
        var neighbours = new[] {Vector3.forward, Vector3.right * 1.28f};
        Assert.That(PassageYield.TryShoulder(Origin, Vector3.forward, neighbours, neighbours.Length, out var point), Is.True);
        Assert.That(point.x, Is.LessThan(Origin.x - 1));
        Reachable(Origin, point);
    }

    [Test]
    public void CorridorRetreatCannotSlipThroughThinWall()
    {
        Box(Vector3.zero, new Vector3(16, .4f, 16));
        Box(new Vector3(.9f, 3, 0), new Vector3(.16f, 3, 10));
        Bake();
        var neighbours = new[] {Vector3.forward, new Vector3(-1.12f, 0, -.32f)};
        Assert.That(PassageYield.TryShoulder(Origin, Vector3.forward, neighbours, neighbours.Length, out var point), Is.True);
        Assert.That(point.x, Is.LessThan(Origin.x + .5f));
        Assert.That(point.z, Is.LessThan(Origin.z - .9f));
        Reachable(Origin, point);
    }

    [Test]
    public void NoEscapeThroughFourOccupiedLanes()
    {
        Box(Vector3.zero, new Vector3(16, .4f, 16));
        Bake();
        var neighbours = new[] {Vector3.forward, Vector3.left, Vector3.back, Vector3.right};
        Assert.That(PassageYield.TryShoulder(Origin, Vector3.forward, neighbours, neighbours.Length, out _), Is.False);
    }

    [Test]
    public void DockCrossingHasAnOpenShoulderOnTheArrivalSide()
    {
        // Dimensions of Central lock and Central vent from the dock's playable collision.
        Box(Vector3.zero, new Vector3(18, .4f, 18));
        Box(new Vector3(.38f, 2, -3.2f), new Vector3(.97f, 2, 5.49f));
        Box(new Vector3(3.95f, 2, 1.75f), new Vector3(5.49f, 2, .97f));
        Bake();
        Assert.That(NavMesh.SamplePosition(Origin + new Vector3(1.55f, 0, -.31f),
            out var start, .35f, NavMesh.AllAreas), Is.True);
        var neighbours = new[] {new Vector3(-.85f, 0, .64f)};
        Assert.That(PassageYield.TryShoulder(start.position, new Vector3(-.55f, 0, .83f).normalized,
            neighbours, neighbours.Length, out var point), Is.True);
        Assert.That(point.x, Is.GreaterThan(start.position.x + .8f));
        Reachable(start.position, point);
    }
}
