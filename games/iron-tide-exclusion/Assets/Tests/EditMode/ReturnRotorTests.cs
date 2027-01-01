using NUnit.Framework;
using UnityEngine;

public sealed class ReturnRotorTests
{
    private static readonly Vector3 Hand=new Vector3(176f,193f,211f);
    private static readonly Vector3 Catch=Hand-Vector3.forward*.3f;
    private static readonly Ray Sight=new Ray(Catch,Vector3.forward);
    private GameObject root;
    private TacticalKit kit;

    [SetUp]
    public void Bench()
    {
        root=new GameObject("R8 isolated lane");
        var body=Piece("Operator",Catch);
        body.layer=9;
        kit=body.AddComponent<TacticalKit>();
        kit.Initialize(body.AddComponent<PlayerController>(),body.AddComponent<WeaponSystem>());
    }

    [TearDown]
    public void Clean()
    {
        if(root)Object.DestroyImmediate(root);
        Physics.SyncTransforms();
    }

    private GameObject Piece(string label,Vector3 location)
    {
        var obj=new GameObject(label);
        obj.transform.SetParent(root.transform,false);
        obj.transform.position=location;
        return obj;
    }

    private BoxCollider Block(float distance,float width=.016f)
    {
        var box=Piece("Shutter",Hand+Vector3.forward*distance).AddComponent<BoxCollider>();
        box.size=new Vector3(3f,3f,width);
        Physics.SyncTransforms();
        return box;
    }

    private EnemyAI Guard(float z,float x=0f)
    {
        var shell=Piece("R8 guard",Hand+new Vector3(x,0f,z));
        shell.AddComponent<CapsuleCollider>().radius=.35f;
        var plate=Piece("Overlapping plate",shell.transform.position+Vector3.forward*.1f);
        plate.transform.SetParent(shell.transform,true);
        plate.AddComponent<SphereCollider>().radius=.28f;
        shell.AddComponent<SteeringMovementAgent>();
        var enemy=shell.AddComponent<EnemyAI>();
        enemy.enabled=false;
        enemy.Initialize(EnemyType.Guardian,kit.Owner,null,SentinelTuning.EliteGuardian());
        Physics.SyncTransforms();
        return enemy;
    }

    private ReturnRotor Cast()
    {
        Physics.SyncTransforms();
        var rotor=ReturnRotor.Launch(kit,Catch,Hand,Sight);
        Assert.That(rotor,Is.Not.Null);
        return rotor;
    }

    [Test]
    public void FourthSlotUsesOneChargeAndStartsFlat()
    {
        var pilot=kit.Owner;
        pilot.transform.rotation=Quaternion.Euler(12f,57f,8f);
        Assert.That(TacticalKit.NameOf(PodMode.Rotor),Is.EqualTo("R8 磁返轮"));
        Assert.That(TacticalKit.Limit(PodMode.Rotor),Is.EqualTo(1));
        Assert.That(TacticalKit.Limit((PodMode)4),Is.Zero);
        Assert.That(kit.Stock(PodMode.Rotor),Is.EqualTo(1));
        Assert.That(kit.RotorRecovery,Is.Zero);
        Assert.That(kit.RotorFlying || kit.RotorReturning,Is.False);
        Assert.That(Quaternion.Angle(TacticalKit.RotorPose(pilot),Quaternion.Euler(0,57f,0)),Is.LessThan(.05f));
        Assert.That(ReturnRotor.Radius,Is.GreaterThanOrEqualTo(.103f));
    }

    [TestCase(-.31f)]
    [TestCase(-.15f)]
    [TestCase(.055f)]
    [TestCase(.195f)]
    public void EmbeddedAnchorHandTransferAndFirstCentimetresMustAllBeOpen(float distance)
    {
        Block(distance);
        Assert.That(ReturnRotor.Launch(kit,Catch,Hand,Sight),Is.Null);
        Assert.That(kit.Full && kit.Thrown==0 && kit.Strikes==0);
    }

    [TestCase(.004f)]
    [TestCase(.01667f)]
    [TestCase(.11f)]
    [TestCase(2f)]
    public void SweptFlightPiercesTwoCompositeTargetsExactlyOncePerLeg(float seconds)
    {
        var front=Guard(3f);
        var rear=Guard(13f);
        var beyond=Guard(17.7f);
        using var rotor=Cast();
        var state=ReturnRotor.Status.Flying;
        for(int frame=0;frame<600 && state==ReturnRotor.Status.Flying;frame++)
            state=rotor.Advance(Catch,seconds);
        Assert.That(state,Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(rotor.Outbound,Is.EqualTo(17f).Within(.001f));
        Assert.That(Vector3.Distance(rotor.Position,Catch),Is.LessThan(.001f));
        Assert.That(kit.Strikes,Is.EqualTo(4));
        Assert.That(front.MaxHealth-front.CurrentHealth,Is.EqualTo(124f));
        Assert.That(rear.MaxHealth-rear.CurrentHealth,Is.EqualTo(124f));
        Assert.That(beyond.CurrentHealth,Is.EqualTo(beyond.MaxHealth));
        Assert.That(kit.Owner.CurrentHealth,Is.EqualTo(100f));
    }

    [Test]
    public void ImmediateRecallInsideABodyCanHitItOnceAgainButCannotResetTheReturnLeg()
    {
        var target=Guard(3f);
        using var rotor=Cast();
        rotor.Advance(Catch,3f/18f);
        Assert.That(target.MaxHealth-target.CurrentHealth,Is.EqualTo(52f));
        rotor.Recall();
        rotor.Advance(Catch,.002f);
        Assert.That(target.MaxHealth-target.CurrentHealth,Is.EqualTo(124f));
        rotor.Recall();
        Assert.That(rotor.Advance(Catch,.25f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(kit.Strikes,Is.EqualTo(2));
    }

    [Test]
    public void ReturningToAMovedHandCreatesADifferentHitLane()
    {
        var straight=Guard(6f);
        // Advance twelve metres then move the receiving hand three metres right.
        // The return crosses x ~= 1.46 m at z = 6 m. Guard takes depth first.
        var side=Guard(z:6f,x:1.5f);
        var outside=Guard(z:1.5f,x:6f);
        using var rotor=Cast();
        rotor.Advance(Catch,12f/18f);
        Assert.That(straight.MaxHealth-straight.CurrentHealth,Is.EqualTo(52f));
        Assert.That(side.CurrentHealth,Is.EqualTo(side.MaxHealth));
        rotor.Recall();
        var receiver=Catch+Vector3.right*3f;
        Assert.That(rotor.Advance(receiver,1f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(Vector3.Distance(receiver,rotor.Position),Is.LessThan(.001f));
        Assert.That(straight.MaxHealth-straight.CurrentHealth,Is.EqualTo(52f));
        Assert.That(side.MaxHealth-side.CurrentHealth,Is.EqualTo(72f));
        Assert.That(outside.CurrentHealth,Is.EqualTo(outside.MaxHealth));
        Assert.That(kit.Strikes,Is.EqualTo(2));
    }

    [Test]
    public void CrowdedTriggerLaneCannotHideAThinWallOrPayTheTargetBehindIt()
    {
        var front=Guard(1.5f);
        var rear=Guard(4.5f);
        for(int i=0;i<40;i++)
        {
            var trigger=Block(.45f+.045f*i);
            trigger.gameObject.layer=ShotTrace.AppendageLayer;
            trigger.isTrigger=true;
        }
        Block(3f);
        using var rotor=Cast();
        Assert.That(rotor.Advance(Catch,1f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(rotor.Outbound,Is.InRange(2.87f,2.91f));
        Assert.That(front.MaxHealth-front.CurrentHealth,Is.EqualTo(124f));
        Assert.That(rear.CurrentHealth,Is.EqualTo(rear.MaxHealth));
        Assert.That(kit.Strikes,Is.EqualTo(2));
    }

    [Test]
    public void TheOuterRimTurnsEvenWhenTheReticleMissesTheWall()
    {
        var rear=Guard(5f);
        var edge=Block(3f);
        edge.size=new Vector3(.1f,1f,.04f);
        edge.transform.position+=Vector3.right*.146f;
        Physics.SyncTransforms();
        Assert.That(Physics.Raycast(Sight,out var first,8f));
        Assert.That(first.collider.GetComponentInParent<EnemyAI>(),Is.SameAs(rear));
        using var rotor=Cast();
        Assert.That(rotor.Advance(Catch,1f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(rotor.Outbound,Is.InRange(2.8f,3f));
        Assert.That(rear.CurrentHealth,Is.EqualTo(rear.MaxHealth));
    }

    [Test]
    public void DisposedFlightNeverReentersTheLaneOrRegistersLateContacts()
    {
        var awaiting=Guard(5f);
        using var rotor=Cast();
        rotor.Advance(Catch,.1f);
        var last=rotor.Position;
        rotor.Dispose();
        rotor.Recall();
        Assert.That(rotor.Advance(Catch,1f),Is.EqualTo(ReturnRotor.Status.Lost));
        Assert.That(rotor.Position,Is.EqualTo(last));
        Assert.That(kit.Strikes,Is.Zero);
        Assert.That(awaiting.CurrentHealth,Is.EqualTo(awaiting.MaxHealth));
    }

    [Test]
    public void EnemyProtrudingThroughClosedShutterDoesNotTakeDamage()
    {
        var behind=Guard(3.15f);
        Block(3f);
        using var rotor=Cast();
        Assert.That(rotor.Advance(Catch,1f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(behind.CurrentHealth,Is.EqualTo(behind.MaxHealth));
        Assert.That(kit.Strikes,Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AClosedReturnLaneOrEnclosingDoorForfeitsTheRing(bool embedded)
    {
        var target=Guard(2f);
        using var rotor=Cast();
        rotor.Advance(Catch,6f/18f);
        var paused=rotor.Position;
        Assert.That(rotor.Advance(Catch,0f),Is.EqualTo(ReturnRotor.Status.Flying));
        Assert.That(rotor.Position,Is.EqualTo(paused));
        Block(embedded?6f:4f);
        rotor.Recall();
        Assert.That(rotor.Advance(Catch,.7f),Is.EqualTo(ReturnRotor.Status.Lost));
        Assert.That(rotor.Advance(Catch,.7f),Is.EqualTo(ReturnRotor.Status.Lost));
        Assert.That(rotor.Position.z,Is.GreaterThan(Hand.z+4f));
        Assert.That(target.MaxHealth-target.CurrentHealth,Is.EqualTo(52f));
        Assert.That(kit.Strikes,Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ArmouredHardwareStillRequiresAnAimedWeapon(bool freight)
    {
        var mount=Piece("Protected hardware",Hand+Vector3.forward*4f);
        if(freight)mount.AddComponent<LiftTank>().Install(null,2,90f,.22f);
        else CryoSentryTarget.Attach(null,mount.transform,false);
        var rear=Guard(6f);
        using var rotor=Cast();
        Assert.That(rotor.Advance(Catch,1f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(rotor.Outbound,Is.InRange(3f,3.9f));
        if(freight)Assert.That(mount.GetComponent<LiftTank>().Health,Is.EqualTo(90f));
        Assert.That(rear.CurrentHealth,Is.EqualTo(rear.MaxHealth));
        Assert.That(kit.Strikes,Is.Zero);
    }

    [Test]
    public void CinderEyesKeepTheirDirectHitModifierWithoutPayingTheThoraxAgain()
    {
        var body=Piece("Cinder",Hand+Vector3.forward*5f);
        var visual=Object.Instantiate(Resources.Load<GameObject>("Station/Cinder"),body.transform,false);
        body.AddComponent<SteeringMovementAgent>();
        var cinder=body.AddComponent<EnemyAI>();
        cinder.enabled=false;
        var stats=SentinelTuning.For(EnemyType.Cinder);
        stats.Health=160f;
        cinder.Initialize(EnemyType.Cinder,kit.Owner,null,stats);
        cinder.AttachCinder(visual.GetComponent<CinderRig>());
        Physics.SyncTransforms();
        var direction=(cinder.MainHitVolume.bounds.center-cinder.EyeCluster).normalized;
        var hand=cinder.EyeCluster-direction*3f;
        var anchor=hand-direction*.25f;
        Assert.That(Physics.SphereCast(hand,ReturnRotor.Radius,direction,out var first,5f));
        Assert.That(first.collider,Is.SameAs(cinder.WeakPointForProbe));
        using var rotor=ReturnRotor.Launch(kit,anchor,hand,new Ray(anchor,direction));
        Assert.That(rotor,Is.Not.Null);
        rotor.Advance(anchor,.28f);
        Assert.That(kit.Strikes,Is.EqualTo(1));
        Assert.That(cinder.MaxHealth-cinder.CurrentHealth,Is.EqualTo(104f));
    }
}
