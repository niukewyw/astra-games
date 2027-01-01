using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

public sealed class SentinelWithdrawalTests : NavigationFixture
{
    private Transform actor;
    private static readonly Vector3 Mount = new Vector3(.626f,.03f,.57f);

    [SetUp]
    public void Place()
    {
        actor = new GameObject("Guardian lane").transform;
        actor.position = Origin + Vector3.up * NavMeshMovementAgent.PivotHeight;
    }

    [TearDown]
    public void Clear() { if (actor) Object.DestroyImmediate(actor.gameObject); }

    [TestCase(EnemyType.Guardian, 96f, 62f, true, true)]
    [TestCase(EnemyType.Guardian, 130f, 65f, true, true)]
    [TestCase(EnemyType.Guardian, 62f, 28f, true, false)]
    [TestCase(EnemyType.Guardian, 96f, 62f, false, false)]
    [TestCase(EnemyType.Guardian, 96f, 0f, true, false)]
    [TestCase(EnemyType.Guardian, 97f, 66f, true, false)]
    [TestCase(EnemyType.Scout, 96f, 62f, true, false)]
    public void OnlyAVisibleNonlethalThresholdCrossingTriggersTheManeuver(
        EnemyType kind, float before, float after, bool seen, bool expected)
    {
        Assert.That(SentinelTactics.Wounded(kind, before, after, 130f, seen), Is.EqualTo(expected));
    }

    private WithdrawalRoute Plan(Vector3 target, int side, out Vector3 goal, out Vector3 peek)
    {
        var bore = new SentinelBore(actor.TransformPoint(Mount), actor.forward);
        return new SentinelTactics().FindWithdrawal(actor, target, bore, side, null, -1, out goal, out peek);
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void OpenAisleGivesGroundOnTheChosenSideWithinOneShortBound(int side)
    {
        Box(Vector3.zero, new Vector3(18,.3f,18));
        Bake();
        Vector3 target = Origin + new Vector3(0,1.6f,7.5f);
        Assert.That(Plan(target,side,out var goal,out _), Is.EqualTo(WithdrawalRoute.Backstep));
        var stop = Vector3.MoveTowards(goal,Origin,.49f);
        Assert.That((stop.x-Origin.x)*side, Is.GreaterThan(.7f));
        Assert.That(Origin.z-stop.z, Is.GreaterThan(1f));
        Assert.That(Vector3.Distance(Origin,goal), Is.LessThan(2.5f));
        Assert.That(new SentinelTactics().CandidateClear(actor,stop,target,Mount), Is.True);
        Assert.That(NavMesh.Raycast(Origin,goal,out _,NavMesh.AllAreas), Is.False);
        Reachable(Origin,goal);
    }

    [Test]
    public void RetreatPrefersRealCoverWithAWalkableReturnOverAnOpenBackstep()
    {
        Box(Vector3.zero, new Vector3(18,.3f,18));
        Box(new Vector3(0,2,0), new Vector3(1,2,5.5f));
        Bake();
        actor.position += new Vector3(-1.22f,0,3.6f);
        actor.forward = Vector3.right;
        Vector3 target = Origin + new Vector3(6.5f,1.6f,3.6f);
        var feet = actor.position-Vector3.up*NavMeshMovementAgent.PivotHeight;
        Assert.That(Plan(target,1,out var hide,out var peek), Is.EqualTo(WithdrawalRoute.Cover));
        bool Screened(Vector3 p) => Physics.Linecast(p+Vector3.up*(EnemyAI.EyeOffset+NavMeshMovementAgent.PivotHeight),
            target,RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore);
        Assert.That(Screened(feet), Is.False);
        Assert.That(Screened(Vector3.MoveTowards(hide,feet,.52f)), Is.True);
        Assert.That(Screened(Vector3.MoveTowards(peek,hide,.49f)), Is.False);
        Reachable(feet,hide);
        Reachable(hide,peek);
    }

    [Test]
    public void NoGuessAcrossDecksAndNoWithdrawalOverAnOpenLedge()
    {
        Box(new Vector3(0,0,4),new Vector3(18,.3f,9.5f));
        Bake();
        var target = Origin + new Vector3(0,1.6f,7.5f);
        Assert.That(Plan(target,1,out _,out _), Is.EqualTo(WithdrawalRoute.None));
        Assert.That(Plan(target+Vector3.up*5.25f,1,out _,out _), Is.EqualTo(WithdrawalRoute.None));
    }
}
