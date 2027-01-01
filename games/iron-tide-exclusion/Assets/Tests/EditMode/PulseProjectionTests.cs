using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

public sealed class PulseProjectionTests : NavigationFixture
{
    private void Ramp()
    {
        Box(new Vector3(0, 2, -6), new Vector3(16, .3f, 6.2f));
        Box(new Vector3(0, 1, 0), new Vector3(16, .3f, 6.5f), Mathf.Atan2(2, 6) * Mathf.Rad2Deg);
        Box(new Vector3(0, 0, 7), new Vector3(16, .3f, 8.2f));
    }

    [Test]
    public void HighPlatformProjectsToReachableLowerDeck()
    {
        Ramp();
        Bake();
        var start = Origin + new Vector3(0, 2.12f, -5);
        var point = PulseProjection.Project(start, Vector3.forward);
        Assert.That(point.z - Origin.z, Is.InRange(4.7f, 5.3f));
        Assert.That(point.y, Is.InRange(-.16f, .2f));
        Reachable(start, point);
        var pivot = Origin + new Vector3(2, NavMeshMovementAgent.PivotHeight, 5);
        var oldAirbornePoint = Origin + new Vector3(0, 2.12f, 5);
        Assert.That(PulseProjection.Investigation(pivot, oldAirbornePoint, new NavMeshPath(), out var goal), Is.True);
        Assert.That(goal.y, Is.InRange(-.16f, .2f));
    }

    [Test]
    public void ActualStandingEyeCanClearTheRestWhileCrouchingStaysInCover()
    {
        Ramp();
        // A 1.02 m raised cheek at the front edge of a 2 m high firing position.
        Box(new Vector3(0, 3.02f, -4.02f), new Vector3(3.5f, 1.02f, .4f));
        Bake();
        var start = Origin + new Vector3(0, 2.08f, -5);
        var standing = PulseProjection.Project(start, Vector3.forward, 1.62f);
        var low = PulseProjection.Project(start, Vector3.forward, .97f);
        Assert.That(standing.z - Origin.z, Is.InRange(4.7f, 5.3f));
        Assert.That(low.z - Origin.z, Is.LessThan(-4.22f));
        Reachable(start, standing);
        Reachable(start, low);
    }

    [Test]
    public void WallStopsDecoyButAnActualSoundCanBeInvestigatedAroundIt()
    {
        Box(Vector3.zero, new Vector3(18, .4f, 18));
        Box(new Vector3(0, 4, 0), new Vector3(6, 4, .22f));
        Bake();
        var start = Origin + new Vector3(0, .06f, -4);
        var point = PulseProjection.Project(start, Vector3.forward);
        Assert.That(point.z - Origin.z, Is.InRange(-1.8f, -.3f));
        Reachable(start, point);
        var clue = Origin + new Vector3(0, .05f, 5);
        Assert.That(PulseProjection.Investigation(start + Vector3.up, clue, new NavMeshPath(), out var goal), Is.True);
        Assert.That(goal.z - Origin.z, Is.GreaterThan(4.5f));
        Reachable(start, goal);
    }

    [Test]
    public void ProjectionParallelToThinWallKeepsTheOriginalSide()
    {
        Box(Vector3.zero, new Vector3(18, .4f, 18));
        Box(new Vector3(0, 3, 0), new Vector3(.15f, 3, 16));
        Bake();
        var start = Origin + new Vector3(-1.1f, .06f, -5);
        var point = PulseProjection.Project(start, Vector3.forward);
        Assert.That(point.x - Origin.x, Is.LessThan(-.4f));
        Assert.That(point.z - Origin.z, Is.GreaterThan(4.5f));
        Reachable(start, point);
    }

    [Test]
    public void MissingFloorPullsTheClueBackFromTheEdge()
    {
        Box(new Vector3(0, 0, -2), new Vector3(16, .4f, 12));
        Bake();
        var start = Origin + new Vector3(0, .06f, -4);
        var point = PulseProjection.Project(start, Vector3.forward);
        Assert.That(point.z - Origin.z, Is.InRange(2.4f, 3.95f));
        Reachable(start, point);
        Assert.That(PulseProjection.Investigation(start + Vector3.up,
            Origin + new Vector3(0, 0, 10), new NavMeshPath(), out _), Is.False);
    }

    [Test]
    public void DisconnectedRoofIsRejectedEvenWhenItHasItsOwnWalkablePolygon()
    {
        Ramp();
        Box(new Vector3(0, 1.3f, 6), new Vector3(4, 1.3f, 4));
        Bake();
        var start = Origin + new Vector3(0, 2.12f, -5);
        var roof = Origin + new Vector3(0, 1.35f, 5);
        Assert.That(NavMesh.SamplePosition(roof, out _, .25f, NavMesh.AllAreas), Is.True);
        var point = PulseProjection.Project(start, Vector3.forward);
        Assert.That(point.z - Origin.z, Is.LessThan(4f));
        Reachable(start, point);
        Assert.That(PulseProjection.Investigation(start + Vector3.up, roof, new NavMeshPath(), out _), Is.False);
    }

    [Test]
    public void LookingStraightUpDoesNotCreateADistantClue()
    {
        Box(Vector3.zero, new Vector3(12, .4f, 12));
        Bake();
        var start = Origin + Vector3.up * .05f;
        Assert.That(Vector3.Distance(start, PulseProjection.Project(start, Vector3.up)), Is.LessThan(.2f));
        Assert.That(PulseProjection.Investigation(start, Vector3.positiveInfinity, new NavMeshPath(), out _), Is.False);
    }
}
