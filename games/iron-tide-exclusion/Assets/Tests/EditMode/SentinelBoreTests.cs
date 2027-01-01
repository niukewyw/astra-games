using NUnit.Framework;
using UnityEngine;

public sealed class SentinelBoreTests
{
    private static readonly Vector3 Eye=new Vector3(460f,130f,780f);
    private static readonly Vector3 Tip=Eye+new Vector3(.72f,-.43f,.65f);
    private static readonly Vector3 Aim=Eye+Vector3.forward*8f;
    private static SentinelBore Barrel=>new SentinelBore(Tip,Aim-Tip);
    private GameObject obstacle, targetBody;

    private PlayerController CapsuleAt(Vector3 center)
    {
        targetBody=new GameObject("Bore release target");
        targetBody.transform.position=center;
        var player=targetBody.AddComponent<PlayerController>();
        var motor=targetBody.GetComponent<CharacterController>();
        motor.center=Vector3.zero;
        motor.height=1.8f;
        motor.radius=.34f;
        Physics.SyncTransforms();
        return player;
    }

    private BoxCollider Screen(Vector3 at,Vector3 size)
    {
        obstacle=new GameObject("Physical bore screen"){ layer=RuntimeNavMeshBuilder.GeometryLayer };
        obstacle.transform.position=at;
        var box=obstacle.AddComponent<BoxCollider>();
        box.size=size;
        Physics.SyncTransforms();
        return box;
    }
    [TearDown]
    public void TearDown()
    {
        if(obstacle)Object.DestroyImmediate(obstacle);
        if(targetBody)Object.DestroyImmediate(targetBody);
    }

    [TestCase(0f,26.95f,true)]
    [TestCase(0f,-26.95f,true)]
    [TestCase(0f,27.2f,false)]
    [TestCase(0f,-27.2f,false)]
    [TestCase(31.9f,23f,true)]
    [TestCase(32.1f,0f,false)]
    [TestCase(-32.1f,0f,false)]
    [TestCase(180f,0f,false)]
    public void MechanicalLimitsRotateWithTheBody(float yaw,float pitch,bool reachable)
    {
        var body=Quaternion.Euler(0f,115f,0f);
        var target=body*Quaternion.Euler(-pitch,yaw,0)*Vector3.forward;
        var barrel=new SentinelBore(Tip,target);
        Assert.That(barrel.WithinTravel(body*Vector3.forward,Tip+target*5),Is.EqualTo(reachable));
    }

    [Test]
    public void ActualAxisMustSettleAtRelease()
    {
        Assert.That(Barrel.Aligned(Aim),Is.True);
        var behind=new SentinelBore(Tip,Quaternion.Euler(0,4,0)*(Aim-Tip));
        Assert.That(behind.WithinTravel(Vector3.forward,Aim),Is.True);
        Assert.That(behind.Aligned(Aim),Is.False);
        Assert.That(behind.TryRelease(Aim,26f,null,out _,out _),Is.False);
        Assert.That(Barrel.WithinTravel(Vector3.forward,Tip),Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void MillimetreGrazeCannotAwardDamageWhenOnlyOneRayTouchesTheCapsule(bool lockTouches)
    {
        var origin=Vector3.up*130f;
        var centre=origin+Vector3.forward*16f;
        var player=CapsuleAt(centre);
        bool Touch(float offset)=>Physics.Raycast(origin,(centre+Vector3.right*offset-origin).normalized,
            out var hit,26f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            hit.collider.GetComponentInParent<PlayerController>()==player;
        // Locate the actual controller silhouette including PhysX query skin.
        // Two rays 2 mm apart at 16 m differ by less than .01 degrees.
        float inside=0f, outside=.6f;
        for(int i=0;i<16;i++)
        {
            float middle=(inside+outside)*.5f;
            if(Touch(middle))inside=middle; else outside=middle;
        }
        inside-=.001f;
        outside+=.001f;
        Assert.That(Touch(inside) && !Touch(outside));
        var mark=centre+Vector3.right*(lockTouches?inside:outside);
        var tip=centre+Vector3.right*(lockTouches?outside:inside);
        var bore=new SentinelBore(origin,tip-origin);
        Assert.That(bore.Aligned(mark) && bore.Clear(origin+Vector3.up*.4f,mark,player));
        Assert.That(bore.TryRelease(mark,26f,player,out var end,out bool paid));
        Assert.That(paid,Is.False);
        Assert.That(Vector3.Distance(origin,end),Is.EqualTo(lockTouches?26f:16f).Within(.1f));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ScreenOnlyOnPhysicalAxisStopsTheShotOrCancelsForAnAlly(bool friendly)
    {
        var origin=Vector3.up*130f;
        var mark=origin+Vector3.forward*16f;
        var player=CapsuleAt(mark);
        var bore=new SentinelBore(origin,mark+Vector3.right*.18f-origin);
        Assert.That(bore.TryRelease(mark,26f,player,out var end,out var paid) && paid);
        Assert.That(Physics.Raycast(origin,bore.Axis,out var first,26f));
        Assert.That(Vector3.Distance(end,first.point),Is.LessThan(.001f));
        var screen=Screen(origin+bore.Axis*8f,Vector3.one*.06f);
        if(friendly)screen.gameObject.AddComponent<EnemyAI>();
        Assert.That(bore.Clear(origin+Vector3.up*.4f,mark,player));
        Assert.That(bore.TryRelease(mark,26f,player,out end,out paid),Is.EqualTo(!friendly));
        Assert.That(paid,Is.False);
        if(!friendly)Assert.That(Vector3.Distance(end,screen.ClosestPoint(end)),Is.LessThan(.001f));
    }

    [Test]
    public void AllyOnlyOnLockedLineStillCancelsAnOpenPhysicalBarrel()
    {
        var origin=Vector3.up*130f;
        var mark=origin+Vector3.forward*16f;
        var player=CapsuleAt(mark);
        var bore=new SentinelBore(origin,mark+Vector3.right*.18f-origin);
        Screen(origin+Vector3.forward*8f,Vector3.one*.06f).gameObject.AddComponent<EnemyAI>();
        Assert.That(Physics.Raycast(origin,bore.Axis,out var first,26f));
        Assert.That(first.collider.GetComponentInParent<PlayerController>(),Is.SameAs(player));
        Assert.That(bore.TryRelease(mark,26f,player,out _,out var paid),Is.False);
        Assert.That(paid,Is.False);
    }

    [Test]
    public void ClearSensorDoesNotAuthorizeABlockedPort()
    {
        Screen(Vector3.Lerp(Tip,Aim,.22f),new Vector3(.24f,.27f,.19f));
        Assert.That(Physics.Linecast(Eye,Aim,RuntimeNavMeshBuilder.GeometryMask),Is.False);
        Assert.That(Barrel.HousingClear(Eye),Is.True);
        Assert.That(Barrel.Clear(Eye,Aim,null),Is.False);
    }

    [Test]
    public void MuzzleThroughCornerIsBlockedEvenWhenBothEndsAreOutside()
    {
        Screen(Vector3.Lerp(Eye,Tip,.58f),Vector3.one*.11f);
        Assert.That(Physics.Linecast(Tip,Aim,RuntimeNavMeshBuilder.GeometryMask),Is.False);
        Assert.That(Barrel.HousingClear(Eye),Is.False);
        Assert.That(Barrel.Clear(Eye,Aim,null),Is.False);
    }

    [Test]
    public void EmbeddedMuzzleCannotExploitAnEmptyOutwardRay()
    {
        Screen(Tip,Vector3.one*.29f);
        Assert.That(Barrel.HousingClear(Eye),Is.False);
        Assert.That(Barrel.Clear(Eye,Aim,null),Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DynamicBodiesCannotEncloseTheMuzzleOrClipItsMount(bool enclosing)
    {
        var at=enclosing ? Tip : Vector3.Lerp(Eye,Tip,.62f);
        var body=Screen(at,Vector3.one*.17f);
        body.gameObject.layer=0;
        Physics.SyncTransforms();
        // The old layer-eight checks and the outward aim ray both miss.
        Assert.That(Barrel.HousingClear(Eye),Is.True);
        Assert.That(Physics.Linecast(Tip,Aim,Physics.DefaultRaycastLayers),Is.False);
        Assert.That(Barrel.Clear(Eye,Aim,null),Is.False);
        body.isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(Barrel.Clear(Eye,Aim,null),Is.True);
    }

    [Test]
    public void TriggersAndBackWallsDoNotCancelADodge()
    {
        var screen=Screen(Vector3.Lerp(Tip,Aim,.5f),Vector3.one*.4f);
        screen.isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(Barrel.Clear(Eye,Aim,null),Is.True);
        screen.isTrigger=false;
        screen.transform.position=Aim+Barrel.Axis;
        Physics.SyncTransforms();
        Assert.That(Barrel.Clear(Eye,Aim,null),Is.True);
    }
}
