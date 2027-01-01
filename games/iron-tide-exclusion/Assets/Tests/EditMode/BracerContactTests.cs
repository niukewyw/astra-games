using NUnit.Framework;
using UnityEngine;

// Run far above any open scene. The same prefab, direct-contact rays and
// character capsule are used in the headless deployment fixture.
public sealed class BracerContactTests
{
    private static readonly Vector3 Site=new Vector3(188f,159f,228f);
    private static readonly Vector3 Pivot=Vector3.up*NavMeshMovementAgent.PivotHeight;
    private GameObject fixture;
    private PlayerController player;

    [SetUp]
    public void StartLane()
    {
        fixture=new GameObject("K-12 lane");
        fixture.transform.position=Site;
        var pilot=Piece("Operator",Vector3.forward*3);
        pilot.layer=9;
        var motor=pilot.AddComponent<CharacterController>();
        motor.radius=.3f;
        motor.height=1.8f;
        motor.center=Vector3.up*.9f;
        player=pilot.AddComponent<PlayerController>();
    }

    [TearDown]
    public void EndLane()
    {
        foreach(var actor in fixture.GetComponentsInChildren<EnemyAI>(true))actor.enabled=false;
        Object.DestroyImmediate(fixture);
        Physics.SyncTransforms();
    }
    private GameObject Piece(string label,Vector3 relative)
    {
        var child=new GameObject(label);
        child.transform.SetParent(fixture.transform,false);
        child.transform.localPosition=relative;
        return child;
    }
    private BoxCollider Block(Vector3 center,Vector3 size)
    {
        var obj=Piece("Deck",center);
        obj.layer=RuntimeNavMeshBuilder.GeometryLayer;
        var box=obj.AddComponent<BoxCollider>();
        box.size=size;
        Physics.SyncTransforms();
        return box;
    }
    private EnemyAI Ram(bool standing=false)
    {
        var unit=Piece("Ram",Pivot);
        if(standing)unit.AddComponent<CapsuleCollider>();
        unit.AddComponent<SteeringMovementAgent>();
        var subject=unit.AddComponent<EnemyAI>();
        subject.enabled=false;
        subject.Initialize(EnemyType.Scout,player,null);
        subject.SetRole(DroneRole.Ram);
        subject.SetRole(DroneRole.Ram);
        Physics.SyncTransforms();
        return subject;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SingleLowBodyFollowsTheChassisAndNeverInheritsStandingArmor(bool standing)
    {
        var actor=Ram(standing);
        var bracer=actor.Bracer;
        Assert.That(bracer.Ready && actor.GetComponent<DroneRig>().Installed);
        Assert.That(actor.GetComponentsInChildren<BracerRig>(true).Length,Is.EqualTo(1));
        Assert.That(actor.GetComponents<DroneRig>().Length,Is.EqualTo(1));
        Assert.That(actor.GetComponent<SentinelPose>() || actor.GetComponent<SentinelSignals>(),Is.False);
        Assert.That(actor.Type,Is.EqualTo(EnemyType.Scout));
        Assert.That(actor.MaxHealth,Is.EqualTo(SentinelTuning.For(EnemyType.Scout).Health));
        Assert.That(actor.MainHitVolume,Is.SameAs(bracer.Hull));
        Assert.That(bracer.Hull.direction,Is.EqualTo(2));
        Assert.That(bracer.Hull.transform,Is.SameAs(bracer.Rig.Pin("Chassis")));
        Assert.That(PassageYield.PassageRoot(bracer.Hull),Is.SameAs(actor.transform));
        Assert.That(Vector3.Distance(bracer.Hull.bounds.center,actor.BodyPoint),Is.LessThan(.001f));
        Assert.That(actor.EyeCluster.y-Site.y,Is.InRange(.61f,.87f));
        Assert.That(actor.BodyPoint.y-Site.y,Is.InRange(.58f,.82f));
        Assert.That(actor.SkillOrigin,Is.EqualTo(bracer.Rig.Nose.position));
        Assert.That(ShotTrace.Cast(new Ray(Site+Vector3.up*1.39f+Vector3.right,-Vector3.right),2f,out _),Is.False);
        Assert.That(ShotTrace.Cast(new Ray(Site+Vector3.up*.22f+Vector3.right,-Vector3.right),2f,out _),Is.False);
        Assert.That(Physics.Raycast(actor.BodyPoint+Vector3.right,-Vector3.right,out var hit,2f,
            PlayerController.QueryMask,QueryTriggerInteraction.Ignore));
        Assert.That(hit.collider,Is.SameAs(bracer.Hull));
        int solids=0,limbs=0;
        foreach(var part in actor.GetComponentsInChildren<Collider>())
        {
            if(!part.enabled)continue;
            if(part.isTrigger)
            {
                Assert.That(BracerContact.IsLimb(part));
                ++limbs;
            }
            else ++solids;
        }
        Assert.That(solids,Is.EqualTo(1));
        Assert.That(limbs,Is.EqualTo(23));
    }

    [TestCase("RFPaw")]
    [TestCase("RHPaw")]
    public void AFootTracksItsJointAndCanBeShotOrCutWithoutReachingThroughCover(string id)
    {
        var actor=Ram();
        var pin=actor.Bracer.Rig.Pin(id);
        var shoe=pin.GetComponentInChildren<BoxCollider>();
        var previous=shoe.bounds.center;
        pin.position+=Vector3.right*.123f;
        Physics.SyncTransforms();
        var at=shoe.bounds.center;
        Assert.That(Vector3.Distance(at,previous),Is.EqualTo(.123f).Within(.0001f));
        var ray=new Ray(at+Vector3.right,-Vector3.right);
        Assert.That(ShotTrace.Cast(ray,1.35f,out var shot));
        Assert.That(shot.collider,Is.SameAs(shoe));
        Assert.That(TacticalImpact.Blade(ray.origin,ray,out var blade));
        Assert.That(blade.collider,Is.SameAs(shoe));
        var wall=Block(at-Site+Vector3.right*.45f,new Vector3(.02f,2,2));
        Assert.That(TacticalImpact.Blade(ray.origin,ray,out var stopped));
        Assert.That(stopped.collider,Is.SameAs(wall));
        Assert.That(ShotTrace.Cast(ray,1.35f,out var guarded));
        Assert.That(guarded.collider,Is.SameAs(wall));
        // If the knee clips a moving shutter, the exposed shoe cannot
        // carry that shot back through the shutter to the hidden dog.
        wall.transform.position=at-Vector3.right*.20f;
        Physics.SyncTransforms();
        var damage=new DamageInfo(7f,shot.point,ray.direction,player.gameObject,shot.collider);
        Assert.That(actor.ApplyDamage(damage),Is.False);
        Assert.That(actor.CurrentHealth,Is.EqualTo(actor.MaxHealth));
        wall.enabled=false;
        Physics.SyncTransforms();
        Assert.That(actor.ApplyDamage(damage));
        Assert.That(actor.CurrentHealth,Is.EqualTo(actor.MaxHealth-7f));
    }

    [Test]
    public void LowReturnRingCrossesTwoFeetOncePerPassAndDeathRetiresAllVolumes()
    {
        var actor=Ram();
        var pieces=actor.GetComponentsInChildren<Collider>(true);
        var pad=actor.Bracer.Rig.Pin("RFPaw").GetComponentInChildren<BoxCollider>();
        var kit=player.gameObject.AddComponent<TacticalKit>();
        kit.Initialize(player,player.gameObject.AddComponent<WeaponSystem>());
        var origin=pad.bounds.center+Vector3.right*2;
        using var rotor=ReturnRotor.Launch(kit,origin,origin-Vector3.right*.25f,new Ray(origin,-Vector3.right));
        Assert.That(rotor,Is.Not.Null);
        Assert.That(rotor.Advance(origin,.2f),Is.EqualTo(ReturnRotor.Status.Flying));
        Assert.That(actor.CurrentHealth,Is.EqualTo(actor.MaxHealth-ReturnRotor.OutDamage));
        Assert.That(kit.Strikes,Is.EqualTo(1));
        rotor.Recall();
        Assert.That(rotor.Advance(origin,.3f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(actor.State,Is.EqualTo(EnemyState.Dead));
        Assert.That(kit.Strikes,Is.EqualTo(2));
        Assert.That(kit.Eliminations,Is.EqualTo(1));
        foreach(var volume in pieces)Assert.That(!volume || !volume.enabled);
    }

    [TestCase(0f,true)]
    [TestCase(.51f,true)]
    [TestCase(.75f,false)]
    public void BroadShouldersAndNarrowPadsRespectLateralDodge(float offset,bool expected)
    {
        var actor=Ram();
        player.transform.position+=Vector3.right*offset;
        Physics.SyncTransforms();
        Assert.That(actor.Bracer.Sweep(actor.transform.position,Vector3.forward,0,3f,out var hit,out float gap,out _));
        if(expected)
        {
            Assert.That(hit,Is.SameAs(player.GetComponent<CharacterController>()));
            Assert.That(gap,offset==0?Is.InRange(1.67f,2.02f):Is.InRange(2.16f,2.55f));
        }
        else Assert.That(!hit);
    }

    [TestCase(0f)]
    [TestCase(.45f)]
    [TestCase(2.25f)]
    public void AClosingPanelWinsBeforeTheOperatorEvenAtTheCastOrigin(float distance)
    {
        var actor=Ram();
        var wall=Block(new Vector3(0,.6f,distance),new Vector3(2,1.2f,.012f));
        Assert.That(actor.Bracer.Sweep(actor.transform.position,Vector3.forward,0,3f,out var hit,out float gap,out _));
        Assert.That(hit,Is.SameAs(wall));
        Assert.That(gap,Is.InRange(0f,Mathf.Max(0f,distance-.78f)));
        wall.isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(actor.Bracer.Sweep(actor.transform.position,Vector3.forward,0,3f,out hit,out _,out _));
        Assert.That(hit,Is.SameAs(player.GetComponent<CharacterController>()));
    }

    [TestCase(0f,0f,true)]
    [TestCase(.12f,0f,true)]
    [TestCase(-.12f,0f,true)]
    [TestCase(.28f,0f,false)]
    [TestCase(-.28f,0f,false)]
    [TestCase(0f,.36f,false)]
    public void RunupNeedsAnUnbrokenWalkableDeck(float rise,float gap,bool possible)
    {
        Block(new Vector3(0,-.1f,0),new Vector3(3,.2f,2));
        Block(new Vector3(0,rise-.1f,2.5f+gap),new Vector3(3,.2f,3));
        Assert.That(BracerContact.Connected(Site+Pivot,Vector3.forward,3),Is.EqualTo(possible));
    }

    [Test]
    public void RailUnderTheJawsCanBlockTheLastMetreDespiteClearChestSight()
    {
        var actor=Ram();
        var motor=player.GetComponent<CharacterController>();
        var at=actor.transform.position;
        Assert.That(BracerContact.CanReach(at,actor.BodyPoint,motor));
        var rail=Block(new Vector3(0,.14f,.746f),new Vector3(2,.28f,.008f));
        Assert.That(TacticalImpact.Clear(actor.BodyPoint,motor.bounds.center));
        Assert.That(BracerContact.CanReach(at,actor.BodyPoint,motor),Is.False);
        rail.isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(BracerContact.CanReach(at,actor.BodyPoint,motor));
    }

    [Test]
    public void MenderConnectsToTheWoundedChassisBelowTheOldGunshipSocket()
    {
        var actor=Ram();
        actor.enabled=true;
        var tender=Piece("Mender",Pivot-Vector3.right*4);
        tender.AddComponent<SteeringMovementAgent>();
        var helper=tender.AddComponent<EnemyAI>();
        helper.enabled=false;
        helper.Initialize(EnemyType.Scout,player,null);
        helper.SetRole(DroneRole.Mender);
        Physics.SyncTransforms();
        Assert.That(helper.CanRepairForProbe(actor),Is.False);
        Assert.That(actor.ApplyDamage(new DamageInfo(10f,actor.BodyPoint,Vector3.back,player.gameObject,actor.MainHitVolume)));
        Assert.That(helper.CanRepairForProbe(actor));
        Block(new Vector3(-.93f,.50f,0),new Vector3(.02f,1f,3));
        Assert.That(helper.CanRepairForProbe(actor),Is.False);
    }

    [TestCase(9f)]
    [TestCase(-9f)]
    public void FractionalLastStepUsesTheRampNormalEvenWithAMeshOffset(float rise)
    {
        var ramp=Block(new Vector3(0,-.1f,0),new Vector3(3,.2f,10));
        ramp.transform.localRotation=Quaternion.Euler(-rise,0,0);
        Physics.SyncTransforms();
        var start=Site+Pivot+Vector3.up*.065f;
        Assert.That(BracerContact.Support(start,Vector3.forward,.006f,out _,out float grade));
        Assert.That(grade,Is.EqualTo(Mathf.Tan(Mathf.Deg2Rad*rise)).Within(.0001f));
        Assert.That(BracerContact.Connected(start,Vector3.forward,3f));
    }
}
