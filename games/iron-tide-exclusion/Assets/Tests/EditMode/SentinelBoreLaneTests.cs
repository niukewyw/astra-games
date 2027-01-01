using NUnit.Framework;
using UnityEngine;

public sealed class SentinelBoreLaneTests : NavigationFixture
{
    private GameObject objects;
    private Transform actor;
    private CapsuleCollider friend;
    private SentinelTactics tactics;
    private static Vector3 Target=>Origin+new Vector3(0,1.6f,7.5f);
    private static Vector3 LocalBore=>new Vector3(.626f,.03f,.57f);

    [SetUp]
    public void SetLane()
    {
        Box(Vector3.zero,new Vector3(20,.4f,20));
        Bake();
        tactics=new SentinelTactics();
        objects=new GameObject("Moving lane bodies");
        actor=Body("Guardian",0,0,.48f).transform;
        friend=Body("Scout",.59f,1.96f,.36f);
        Physics.SyncTransforms();
    }

    private CapsuleCollider Body(string name,float x,float z,float radius)
    {
        var body=new GameObject(name);
        body.transform.SetParent(objects.transform);
        body.transform.position=Origin+new Vector3(x,NavMeshMovementAgent.PivotHeight,z);
        var capsule=body.AddComponent<CapsuleCollider>();
        capsule.radius=radius;
        capsule.height=2f;
        return capsule;
    }

    [TearDown]
    public void ClearBodies() { if(objects) Object.DestroyImmediate(objects); }

    [Test]
    public void FriendAcrossTheRightTubeDoesNotBaitTheEyeIntoTheSameBlindLane()
    {
        var bore=new SentinelBore(actor.TransformPoint(LocalBore),Vector3.forward);
        Assert.That(tactics.CandidateClear(actor,Origin,Target,LocalBore),Is.False);
        Assert.That(tactics.FindFiringGap(actor,Target,bore,1,null,-1,out var goal),Is.True);
        Assert.That(goal.x,Is.LessThan(Origin.x-.9f));
        Assert.That(tactics.CandidateClear(actor,Vector3.MoveTowards(goal,Origin,SentinelTactics.GapStop),
            Target,LocalBore),Is.True);
        Reachable(Origin,goal);
    }

    [Test]
    public void ASolidFirstHitCannotBeReclassifiedAsAFriendBehindCover()
    {
        var eye=actor.position+Vector3.up*EnemyAI.EyeOffset;
        var observer=actor.gameObject.AddComponent<EnemyAI>();
        friend.gameObject.AddComponent<EnemyAI>();
        friend.transform.position=Origin+new Vector3(0f,1f,3f);
        Physics.SyncTransforms();
        Assert.That(SentinelVision.FriendAtLastSight(eye,Target,observer),Is.True);
        friend.isTrigger=true;
        Assert.That(SentinelVision.FriendAtLastSight(eye,Target,observer),Is.False);
        friend.isTrigger=false;
        Box(new Vector3(0f,2.1f,1.2f),new Vector3(2,2.1f,.2f));
        Physics.SyncTransforms();
        Assert.That(SentinelVision.FriendAtLastSight(eye,Target,observer),Is.False);
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void FullyScreenedHeavyCanEarnANewLaneAroundAStationaryScout(int side)
    {
        var local=new Vector3(side*LocalBore.x,LocalBore.y,LocalBore.z);
        var bore=new SentinelBore(actor.TransformPoint(local),Vector3.forward);
        var observer=actor.gameObject.AddComponent<EnemyAI>();
        friend.gameObject.AddComponent<EnemyAI>();
        friend.transform.position=Origin+new Vector3(local.x*.25f,1f,3f);
        Physics.SyncTransforms();
        var eye=actor.position+Vector3.up*EnemyAI.EyeOffset;
        Assert.That(SentinelVision.FriendAtLastSight(eye,Target,observer),Is.True);
        Assert.That(bore.Clear(eye,Target,null),Is.False);
        Assert.That(tactics.FindFiringGap(actor,Target,bore,side,null,-1,out var goal),Is.True);
        var stop=Vector3.MoveTowards(goal,Origin,SentinelTactics.GapStop);
        Assert.That(Mathf.Abs(stop.x-Origin.x),Is.GreaterThan(.5f));
        Assert.That(tactics.CandidateClear(actor,stop,Target,local),Is.True);
        Assert.That(tactics.CandidateClear(actor,goal,Target,local),Is.True);
        Reachable(Origin,goal);
    }

    [Test]
    public void RequestedGoalCanSeePlayerButActualStopWouldBeBlocked()
    {
        friend.radius=.24f;
        friend.transform.position=Origin+new Vector3(.485f,1.05f,1.96f);
        Physics.SyncTransforms();
        var requested=Origin+new Vector3(1.18f,0,-.18f);
        var stop=Vector3.MoveTowards(requested,Origin,SentinelTactics.GapStop);
        Assert.That(tactics.CandidateClear(actor,requested,Target,LocalBore),Is.True);
        Assert.That(tactics.CandidateClear(actor,stop,Target,LocalBore),Is.False);
        var bore=new SentinelBore(actor.TransformPoint(LocalBore),Vector3.forward);
        Assert.That(tactics.FindFiringGap(actor,Target,bore,1,null,-1,out var goal),Is.True);
        Assert.That(goal.x,Is.LessThan(Origin.x-.9f));
    }

    [Test]
    public void EmbeddedDynamicCoverIsRejectedEvenWhenItsExitRayMisses()
    {
        friend.transform.position=actor.TransformPoint(LocalBore);
        friend.radius=.12f;
        Physics.SyncTransforms();
        Assert.That(tactics.CandidateClear(actor,Origin,Target,LocalBore),Is.False);
        friend.isTrigger=true;
        Assert.That(tactics.CandidateClear(actor,Origin,Target,LocalBore),Is.True);
    }

    [Test]
    public void MovingHardwareAcrossTheWeaponArmInvalidatesAnOtherwiseOpenStation()
    {
        var eye=actor.position+Vector3.up*EnemyAI.EyeOffset;
        var tip=actor.TransformPoint(LocalBore);
        friend.transform.position=Vector3.Lerp(eye,tip,.76f);
        friend.radius=.07f;
        Physics.SyncTransforms();
        Assert.That(Physics.Linecast(eye,Target),Is.False);
        Assert.That(Physics.Linecast(tip,Target),Is.False);
        Assert.That(Physics.Linecast(eye,tip),Is.True);
        Assert.That(tactics.CandidateClear(actor,Origin,Target,LocalBore),Is.False);
        friend.enabled=false;
        Assert.That(tactics.CandidateClear(actor,Origin,Target,LocalBore),Is.True);
    }

    private bool Opening(SentinelRole role,float remaining,Vector3 target,out Vector3 goal)
    {
        var bore=new SentinelBore(actor.TransformPoint(LocalBore),Vector3.forward);
        return tactics.FindOpening(actor,target,bore,role,3.8f,remaining,null,-1,out goal);
    }

    [TestCase(SentinelRole.LeftWing,-1)]
    [TestCase(SentinelRole.RightWing,1)]
    public void FirstBoundUsesOnlyItsAssignedSideAndAvailableTime(SentinelRole role,int side)
    {
        friend.enabled=false;
        Assert.That(Opening(role,.74f,Target,out var far),Is.True);
        Assert.That(Opening(role,.4f,Target,out var near),Is.True);
        Assert.That((near.x-Origin.x)*side,Is.GreaterThan(.8f));
        Assert.That((far.x-near.x)*side,Is.GreaterThan(.6f));
        Assert.That(Mathf.Abs(near.x-Origin.x)-SentinelTactics.GapStop,Is.LessThan(3.8f*.4f));
        Assert.That(Opening(role,.2f,Target,out _),Is.False);
        Assert.That(Opening(role,.74f,Target+Vector3.up*5.25f,out _),Is.False);
        Assert.That(Opening(role,.74f,Target-Vector3.forward*5f,out _),Is.False);
        Reachable(Origin,far);
        Reachable(Origin,near);
    }

    [Test]
    public void OpeningLeavesTimeToSettleBeforeTheFirstFireReservation()
    {
        friend.enabled=false;
        float left=.68f;
        Assert.That(Opening(SentinelRole.LeftWing,left,Target,out var goal),Is.True);
        float distance=SentinelTactics.Flat(goal-Origin).magnitude-SentinelTactics.GapStop;
        float travel=distance/(3.8f*SentinelTactics.EntrySpeed);
        Assert.That(SentinelTactics.EntrySettle,Is.GreaterThan(.1f));
        Assert.That(travel+SentinelTactics.EntrySettle,Is.LessThan(left));
    }

    [TestCase(SentinelRole.Support)]
    [TestCase(SentinelRole.Leader)]
    [TestCase(SentinelRole.LeftEscort)]
    [TestCase(SentinelRole.RightEscort)]
    [TestCase(SentinelRole.Independent)]
    public void NoDeploymentDriftForOtherRoles(SentinelRole role)
    {
        friend.enabled=false;
        Assert.That(Opening(role,.74f,Target,out _),Is.False);
    }

    [Test]
    public void RightWingNeverCrossesOverWhenItsSideIsScreened()
    {
        friend.enabled=false;
        Box(new Vector3(1.5f,2f,3f),new Vector3(2.5f,2f,.35f));
        Physics.SyncTransforms();
        Assert.That(Opening(SentinelRole.RightWing,.74f,Target,out _),Is.False);
        Assert.That(Opening(SentinelRole.LeftWing,.74f,Target,out var goal),Is.True);
        Assert.That(goal.x,Is.LessThan(Origin.x));
    }

    [Test]
    public void PlayerAndDepartingSelfAreNotObstaclesButAnotherBodyIs()
    {
        friend.enabled=false;
        var target=Body("Player",0,7.5f,.34f);
        target.gameObject.AddComponent<PlayerController>();
        Physics.SyncTransforms();
        Assert.That(tactics.CandidateClear(actor,Origin,Target,LocalBore),Is.True);
        Body("Third party",0,4f,.18f);
        Physics.SyncTransforms();
        Assert.That(tactics.CandidateClear(actor,Origin,Target,LocalBore),Is.False);
    }
}
