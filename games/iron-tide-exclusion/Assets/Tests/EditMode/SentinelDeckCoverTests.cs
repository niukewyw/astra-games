using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

public sealed class SentinelDeckCoverTests : NavigationFixture
{
    private const float Height=5.25f;
    private static Vector3 Feet=>Origin+new Vector3(0,Height,-7);
    private static Vector3 Pivot=>Feet+Vector3.up*NavMeshMovementAgent.PivotHeight;
    private static Vector3 Observed=>Origin+new Vector3(0,1.62f,14);
    private static Vector3 Eye(Vector3 ground)=>ground+Vector3.up*(NavMeshMovementAgent.PivotHeight+EnemyAI.EyeOffset);
    private static bool Blocked(Vector3 place)=>Physics.Linecast(Eye(place),Observed,
        RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore);

    private void MakeGallery(bool rail,bool cramped=false)
    {
        Box(new Vector3(0,0,13),new Vector3(8,.35f,5));
        Box(new Vector3(0,Height,cramped ? -6.75f : -9.5f),new Vector3(9,.36f,cramped ? 2.5f : 8));
        if(rail) Box(new Vector3(0,Height+1.06f,-5.65f),new Vector3(9,1.13f,.29f));
        Bake();
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void TheApproachAndTheReturnStayOnTheObserversOwnGallery(int side)
    {
        MakeGallery(true);
        var tactics=new SentinelTactics();
        Assert.That(Blocked(Feet),Is.False);
        Assert.That(tactics.FindInvestigationPoint(Pivot,Observed,out _),Is.False);
        Assert.That(tactics.FindDeckScreen(Pivot,Observed,side,out var hide,out var peek),Is.True);
        Assert.That((hide.x-Feet.x)*side,Is.GreaterThan(.45f));
        Assert.That(Mathf.Abs(hide.y-Height),Is.LessThan(.2f));
        Assert.That(Mathf.Abs(peek.y-Height),Is.LessThan(.2f));
        Assert.That(Blocked(hide),Is.True);
        Assert.That(Blocked(Vector3.MoveTowards(hide,Feet,.51f)),Is.True);
        Assert.That(Blocked(Vector3.MoveTowards(peek,hide,.49f)),Is.False);
        Assert.That(Blocked(peek),Is.False);
        Assert.That(NavMesh.Raycast(hide,peek,out _,NavMesh.AllAreas),Is.False);
        Reachable(Feet,hide);
        Reachable(hide,peek);
    }

    [Test]
    public void BareEdgeCannotPretendToBeAParapet()
    {
        MakeGallery(false);
        Assert.That(new SentinelTactics().FindDeckScreen(Pivot,Observed,1,out _,out _),Is.False);
    }

    [Test]
    public void NoRetreatBeyondAnUnwalkableEdge()
    {
        MakeGallery(true,true);
        Assert.That(new SentinelTactics().FindDeckScreen(Pivot,Observed,1,out _,out _),Is.False);
    }

    [Test]
    public void OrdinarySameDeckContactDoesNotTriggerDeckCover()
    {
        MakeGallery(true);
        Assert.That(new SentinelTactics().FindDeckScreen(Pivot,Observed+Vector3.up*Height,1,out _,out _),Is.False);
    }
}
