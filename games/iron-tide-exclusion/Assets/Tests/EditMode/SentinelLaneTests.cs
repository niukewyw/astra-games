using NUnit.Framework;
using UnityEngine;

public sealed class SentinelLaneTests : NavigationFixture
{
    [TestCase(1)]
    [TestCase(-1)]
    public void ReplanningKeepsTheAssignedSideAndAvoidsTheBlockedPoint(int side)
    {
        Box(Vector3.zero, new Vector3(16, .3f, 16));
        Bake();
        var tactics = new SentinelTactics();
        var team = new SentinelSquad(null, new EnemyAI[3], SquadFormation.Crossfire);
        var actor = Origin + Vector3.up * NavMeshMovementAgent.PivotHeight;
        var contact = actor + Vector3.forward * 6f;
        Assert.That(tactics.FindTeamFlank(actor, contact, side, team, 1, false, default,
            out var initial, out int first), Is.True);
        Assert.That(first, Is.Zero);
        Assert.That(tactics.FindTeamFlank(actor, contact, side, team, 1, true, initial,
            out var revised, out int alternative), Is.True);
        Assert.That(alternative, Is.GreaterThan(0));
        Assert.That((revised.x - actor.x) * side, Is.GreaterThan(1f));
        Assert.That(Vector3.Distance(initial, revised), Is.GreaterThan(1f));
        Reachable(Origin, revised);
    }

    [Test]
    public void NarrowLaneDoesNotBecomeAnOrderThroughTheBoundary()
    {
        Box(Vector3.zero, new Vector3(2.1f, .3f, 14));
        Bake();
        var tactics = new SentinelTactics();
        var team = new SentinelSquad(null, new EnemyAI[3], SquadFormation.Crossfire);
        var origin = Origin + Vector3.up * NavMeshMovementAgent.PivotHeight;
        Assert.That(tactics.FindTeamFlank(origin, origin + Vector3.forward * 6, -1, team, 1, false, default,
            out _, out _), Is.False);
    }

    [Test]
    public void EntirelyObscuredObservationCannotProvideAFiringPosition()
    {
        Box(Vector3.zero, new Vector3(16, .3f, 16));
        Box(new Vector3(0, 3, 3), new Vector3(15, 3, .6f));
        Bake();
        var tactics = new SentinelTactics();
        var team = new SentinelSquad(null, new EnemyAI[3], SquadFormation.Crossfire);
        var origin = Origin + Vector3.up * NavMeshMovementAgent.PivotHeight;
        Assert.That(tactics.FindTeamFlank(origin, origin + Vector3.forward * 6, 1, team, 2, false, default,
            out _, out _), Is.False);
    }

    [TestCase(.1f, 2f, true)]
    [TestCase(.81f, 2f, false)]
    [TestCase(0f, -1f, false)]
    [TestCase(0f, 6f, false)]
    public void OnlyTheSegmentBetweenGuardAndReportBlocksTheLane(float x, float z, bool inside)
    {
        var point = new Vector3(x, 1, z);
        Assert.That(SentinelSquad.InCorridor(point, Vector3.up, Vector3.forward * 5, .72f), Is.EqualTo(inside));
    }

    [Test]
    public void AnotherDeckOrInactiveGuardCannotOccupyALane()
    {
        var peer = new GameObject("Friend in lane");
        try
        {
            var roster = new EnemyAI[3];
            roster[1] = peer.AddComponent<EnemyAI>();
            var team = new SentinelSquad(null, roster, SquadFormation.Crossfire);
            var observation = Origin + Vector3.forward * 6;
            peer.transform.position = Origin + new Vector3(0f, 1, 3);
            Assert.That(team.LaneOpen(0, Origin, observation), Is.False);
            peer.transform.position += Vector3.up * 5.25f;
            Assert.That(team.LaneOpen(0, Origin, observation), Is.True);
            peer.transform.position = Origin + new Vector3(0f, 1, 3);
            roster[1].enabled = false;
            Assert.That(team.LaneOpen(0, Origin, observation), Is.True);
        }
        finally { Object.DestroyImmediate(peer); }
    }
}
