using NUnit.Framework;
using UnityEngine;

public sealed class CoveredAdvanceTests : NavigationFixture
{
    [TestCase(1)]
    [TestCase(-1)]
    public void RadioBoundCanUseACornerWithoutInventingAFiringPosition(int side)
    {
        Box(Vector3.zero, new Vector3(18, .3f, 18));
        Box(new Vector3(0, 3, 4), new Vector3(8, 3, .6f));
        Bake();
        var tactics = new SentinelTactics();
        var team = new SentinelSquad(null, new EnemyAI[3], SquadFormation.Crossfire);
        var actor = Origin + Vector3.up * NavMeshMovementAgent.PivotHeight;
        var report = actor + Vector3.forward * 7f;
        Assert.That(tactics.FindCoveredApproach(actor, report, side, team, 1, out var bound), Is.True);
        Assert.That(SentinelTactics.Flat(bound - actor).magnitude, Is.InRange(1f, 3.3f));
        Reachable(Origin, bound);
        Assert.That(Physics.Linecast(bound + Vector3.up * (NavMeshMovementAgent.PivotHeight + EnemyAI.EyeOffset),
            report, RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore), Is.True);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void NoOrderAcrossADisconnectedWallOrDeck(int deck)
    {
        Box(Vector3.zero, new Vector3(16, .3f, 16));
        if (deck == 0) Box(new Vector3(0, 3, 3), new Vector3(17, 3, .6f));
        else Box(Vector3.up * 5.25f, new Vector3(16, .3f, 16));
        Bake();
        var tactics = new SentinelTactics();
        var team = new SentinelSquad(null, new EnemyAI[3], SquadFormation.Crossfire);
        var actor = Origin + Vector3.up * NavMeshMovementAgent.PivotHeight;
        var report = actor + Vector3.forward * 6 + Vector3.up * (5.25f * deck);
        Assert.That(tactics.FindCoveredApproach(actor, report, 1, team, 1, out _), Is.False);
    }

    [TestCase(-2, 2, 3, true)]
    [TestCase(2, -2, 3, true)]
    [TestCase(-2, -1, 3, false)]
    [TestCase(-2, 2, -2, false)]
    [TestCase(-2, 2, 7, false)]
    public void AStrideCannotCutThroughAnActiveFriendlyShot(float start, float end, float z, bool crosses)
    {
        Assert.That(SentinelSquad.CrossesLane(new Vector3(start, 1, z), new Vector3(end, 1, z),
            Vector3.up, Vector3.forward * 6), Is.EqualTo(crosses));
    }
}

public sealed class PeripheralResponseTests
{
    [TestCase(0f)]
    [TestCase(31.5f)]
    [TestCase(-45f)]
    [TestCase(360f)]
    public void StepIsPerpendicularToDisplayedSectorForEveryHeading(float yaw)
    {
        var route = new Vector3(.6f, 0, -.8f);
        for (int sector = 0; sector < 8; ++sector)
        {
            var side = RuntimePeripheralResponse.Lateral(sector, yaw, route);
            var threat = Quaternion.Euler(0, yaw + sector * 45f, 0) * Vector3.forward;
            Assert.That(side.magnitude, Is.EqualTo(1).Within(.0001f));
            Assert.That(Vector3.Dot(side, route), Is.GreaterThanOrEqualTo(0));
            Assert.That(Vector3.Dot(side, threat), Is.EqualTo(0).Within(.0001f));
        }
    }
}
