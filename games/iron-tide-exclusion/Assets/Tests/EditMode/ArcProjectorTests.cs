using NUnit.Framework;
using UnityEngine;

public sealed class ArcProjectorTests
{
    private static readonly Vector3 Origin=new Vector3(187f,155f,-97f);
    private GameObject rig;
    private readonly EnemyAI[] chain=new EnemyAI[3];
    private readonly Vector3[] impacts=new Vector3[3];

    [SetUp] public void Begin()=>rig=new GameObject("K4 tests");
    [TearDown]
    public void End()
    {
        if(rig)Object.DestroyImmediate(rig);
        Physics.SyncTransforms();
    }

    private GameObject Piece(string name,Vector3 at)
    {
        var obj=new GameObject(name);
        obj.transform.SetParent(rig.transform,false);
        obj.transform.position=Origin+at;
        return obj;
    }
    private BoxCollider Block(Vector3 at,Vector3 size)
    {
        var obj=Piece("Test geometry",at);
        obj.layer=RuntimeNavMeshBuilder.GeometryLayer;
        var body=obj.AddComponent<BoxCollider>();
        body.size=size;
        return body;
    }
    private BoxCollider Floor()=>Block(Vector3.down*.1f,new Vector3(15f,.2f,15f));
    private ProjectorIssue Site(Vector3 facing,out Vector3 point,out Quaternion rotation)
    {
        Physics.SyncTransforms();
        return ProjectorField.Site(Origin+.03f*Vector3.up,facing,out point,out rotation);
    }

    [TestCase(0f)]
    [TestCase(90f)]
    [TestCase(-37f)]
    public void K4PlacesItsFrontFaceTowardTheLookDirection(float yaw)
    {
        Floor();
        Vector3 aim=Quaternion.Euler(0f,yaw,0f)*Vector3.forward;
        Assert.That(Site(aim+Vector3.up*.71f,out var p,out var q),Is.EqualTo(ProjectorIssue.None));
        Assert.That(Vector3.Distance(p,Origin+aim*2f),Is.LessThan(.01f));
        Assert.That(Vector3.Dot(q*Vector3.back,aim),Is.GreaterThan(.999f));
    }

    [Test]
    public void K4RejectsOpenEdgesAndCantilevers()
    {
        Assert.That(Site(Vector3.forward,out _,out _),Is.EqualTo(ProjectorIssue.NoSurface));
        Block(new Vector3(0,-.1f,.55f),new Vector3(6f,.2f,3.18f));
        Assert.That(Site(Vector3.forward,out _,out _),Is.EqualTo(ProjectorIssue.Edge));
    }

    [TestCase("rigid")]
    [TestCase("lift")]
    [TestCase("slope")]
    public void K4RequiresAStationaryLevelFloor(string source)
    {
        var floor=Floor();
        if(source=="rigid")floor.gameObject.AddComponent<Rigidbody>().isKinematic=true;
        if(source=="lift")floor.gameObject.AddComponent<TideLift>();
        if(source=="slope")floor.transform.rotation=Quaternion.Euler(6,0,0);
        var reason=Site(Vector3.forward,out _,out _);
        Assert.That(reason,Is.EqualTo(source=="slope"?ProjectorIssue.Tilt:ProjectorIssue.Moving));
    }

    [Test]
    public void AnOpenSightSlotMustFitTheWholeHousing()
    {
        Floor();
        var left=Block(new Vector3(-.54f,1f,1f),new Vector3(.6f,2f,.1f));
        var right=Block(new Vector3(.54f,1f,1f),new Vector3(.6f,2f,.1f));
        Assert.That(Site(Vector3.forward,out _,out _),Is.EqualTo(ProjectorIssue.Blocked));
        left.transform.position-=Vector3.right*.15f;
        right.transform.position+=Vector3.right*.15f;
        Assert.That(Site(Vector3.forward,out _,out _),Is.EqualTo(ProjectorIssue.None));
    }

    [Test]
    public void WallShoulderAndOverhangLeaveNoPlacement()
    {
        Floor();
        var panel=Block(new Vector3(0,1,.94f),new Vector3(2,2,.012f));
        Assert.That(Site(Vector3.forward,out _,out _),Is.EqualTo(ProjectorIssue.Blocked));
        panel.transform.position=Origin+new Vector3(.195f,.17f,2f);
        panel.size=new Vector3(.018f,.34f,.28f);
        Assert.That(Site(Vector3.forward,out _,out _),Is.Not.EqualTo(ProjectorIssue.None));
        panel.transform.position=Origin+new Vector3(0,.389f,2f);
        panel.size=new Vector3(.44f,.06f,.44f);
        Assert.That(Site(Vector3.forward,out _,out _),Is.Not.EqualTo(ProjectorIssue.None));
    }
    private TacticalKit Equipment()
    {
        var pilot=Piece("Operator",new Vector3(0,0,-2));
        pilot.layer=9;
        var kit=pilot.AddComponent<TacticalKit>();
        kit.Initialize(pilot.AddComponent<PlayerController>(),pilot.AddComponent<WeaponSystem>());
        return kit;
    }
    private EnemyAI Target(TacticalKit kit,float x,float z)
    {
        var body=Piece($"K4 guard {x} {z}",new Vector3(x,1f,z));
        body.AddComponent<CapsuleCollider>().radius=.32f;
        var plate=Piece("Overlapping plate",Vector3.zero);
        plate.transform.SetParent(body.transform,false);
        plate.transform.localPosition=new Vector3(.06f,.1f,-.15f);
        plate.AddComponent<SphereCollider>().radius=.32f;
        body.AddComponent<SteeringMovementAgent>();
        var actor=body.AddComponent<EnemyAI>();
        actor.enabled=false;
        actor.Initialize(EnemyType.Guardian,kit.Owner,null,SentinelTuning.EliteGuardian());
        return actor;
    }
    private int Strike(TacticalKit kit)
    {
        Physics.SyncTransforms();
        return ProjectorField.Discharge(kit,Origin+Vector3.up*.25f,chain,impacts);
    }

    [Test]
    public void AListenerRemovedDuringNoiseDeliveryCannotBreakTheNextReceiver()
    {
        var kit=Equipment();
        var body=Piece("Short lived listener",Vector3.forward);
        body.AddComponent<SteeringMovementAgent>();
        int heard=0;
        void Remove(NoiseEvent noise){if(body)Object.DestroyImmediate(body);}
        void Observe(NoiseEvent noise)=>++heard;
        NoiseSystem.Emitted+=Remove;
        try
        {
            var actor=body.AddComponent<EnemyAI>();
            actor.Initialize(EnemyType.Scout,kit.Owner,null);
            NoiseSystem.Emitted+=Observe;
            NoiseSystem.Emit(Origin,5f,.5f,kit.Owner.gameObject);
            NoiseSystem.Emit(Origin,5f,.5f,kit.Owner.gameObject);
            Assert.That(heard,Is.EqualTo(2));
        }
        finally
        {
            NoiseSystem.Emitted-=Observe;
            NoiseSystem.Emitted-=Remove;
        }
    }

    [Test]
    public void ThreeLinksFallOffAndCountWholeMachinesOnce()
    {
        var kit=Equipment();
        var a=Target(kit,0,4f);
        var b=Target(kit,0,8.35f);
        var c=Target(kit,0,12f);
        var d=Target(kit,0,15f);
        Assert.That(Strike(kit),Is.EqualTo(3));
        Assert.That(a.MaxHealth-a.CurrentHealth,Is.EqualTo(18));
        Assert.That(b.MaxHealth-b.CurrentHealth,Is.EqualTo(12));
        Assert.That(c.MaxHealth-c.CurrentHealth,Is.EqualTo(8));
        Assert.That(d.CurrentHealth,Is.EqualTo(d.MaxHealth));
        Assert.That(kit.Strikes,Is.EqualTo(3));
        Assert.That(kit.Suppressions,Is.Zero);
    }

    [TestCase(2f,0)]
    [TestCase(6f,1)]
    [TestCase(10f,2)]
    public void EveryLinkHasAnIndependentCoverTest(float z,int expected)
    {
        var kit=Equipment();
        Target(kit,0,4f);Target(kit,0,8.35f);Target(kit,0,12f);
        Block(new Vector3(0,1f,z),new Vector3(3,2,.025f));
        Assert.That(Strike(kit),Is.EqualTo(expected));
        Assert.That(kit.Strikes,Is.EqualTo(expected));
    }

    [Test]
    public void RepeatJumpsCannotUseAnOutOfRangeBodyOrTheSameMachine()
    {
        var kit=Equipment();
        var far=Target(kit,0,8.1f);
        Assert.That(Strike(kit),Is.Zero);
        var near=Target(kit,0,3.5f);
        Assert.That(Strike(kit),Is.EqualTo(1));
        Assert.That(far.CurrentHealth,Is.EqualTo(far.MaxHealth));
        Assert.That(near.MaxHealth-near.CurrentHealth,Is.EqualTo(18));
    }

    [Test]
    public void AChainCanBendAroundCoverOnlyThroughVisibleJunctions()
    {
        var kit=Equipment();
        var first=Target(kit,1.9f,3f);
        var middle=Target(kit,1.9f,6.85f);
        var last=Target(kit,0,6.85f);
        Block(new Vector3(0,1f,3.75f),new Vector3(1.25f,2f,.25f));
        Physics.SyncTransforms();
        Assert.That(TacticalImpact.Clear(Origin+.25f*Vector3.up,last.transform.position),Is.False);
        Assert.That(Strike(kit),Is.EqualTo(3));
        Assert.That(chain,Is.EqualTo(new[]{first,middle,last}));
        Assert.That(last.MaxHealth-last.CurrentHealth,Is.EqualTo(8));
    }

    [Test]
    public void AFinalHitBelongsToTheDeviceAndCanContinueTheChain()
    {
        var kit=Equipment();
        var a=Target(kit,0,4f);
        var b=Target(kit,0,7.7f);
        a.ApplyDamage(new DamageInfo(a.MaxHealth-2f,a.transform.position,Vector3.forward,kit.Owner.gameObject));
        Assert.That(Strike(kit),Is.EqualTo(2));
        Assert.That(a.State,Is.EqualTo(EnemyState.Dead));
        Assert.That(kit.Eliminations,Is.EqualTo(1));
        Assert.That(kit.LastHitTime,Is.EqualTo(kit.LastKillTime));
        Assert.That(b.MaxHealth-b.CurrentHealth,Is.EqualTo(12f));
        Assert.That(Strike(kit),Is.EqualTo(1));
        Assert.That(kit.Eliminations,Is.EqualTo(1));
    }

    [Test]
    public void DeployCannotCancelOrShareABusyAction()
    {
        foreach(var action in new[]{OperatorAction.Fire,OperatorAction.Throw,OperatorAction.Knife,
            OperatorAction.CycleGear,OperatorAction.Reload,OperatorAction.Pulse,OperatorAction.Interact,
            OperatorAction.ChangeWeapon,OperatorAction.Primary,OperatorAction.Secondary,OperatorAction.Magnetic,
            OperatorAction.Inspect,OperatorAction.Sprint,OperatorAction.Jump})
            Assert.That(ArcProjector.Conflicting(new OperatorInput(default,default,action|OperatorAction.Deploy)),Is.True,action.ToString());
        Assert.That(ArcProjector.Conflicting(new OperatorInput(default,default,OperatorAction.Deploy)),Is.False);
    }
    [Test]
    public void FilamentExitsTheNearFaceAndThePulseReturnsToIdle()
    {
        foreach(float heading in new[]{-170f,0f,53f,125f})
        {
            var pose=Quaternion.Euler(0f,heading,0f);
            var forward=pose*Vector3.forward;
            var normal=ProjectorArcs.ExitDirection(pose,forward);
            Assert.That(Vector3.Angle(normal,forward),Is.EqualTo(13.75f).Within(.01f));
            Assert.That(Vector3.Dot(ProjectorArcs.ExitDirection(pose,-forward),normal),Is.LessThan(-.999f));
        }
        Assert.That(ProjectorArcs.Pulse(0,false),Is.Zero);
        Assert.That(ProjectorArcs.Pulse(.035f,false),Is.EqualTo(1f));
        Assert.That(ProjectorArcs.Pulse(.085f,true),Is.EqualTo(.32f).Within(.001f));
        Assert.That(ProjectorArcs.Pulse(.34f,true),Is.Zero);
        Assert.That(ProjectorArcs.Pulse(.26f,false),Is.Zero);
    }

    [Test]
    public void OnlyTheThreeSignalPartsPulseAndKeepPreviousOverrides()
    {
        Renderer Make(string name)
        {
            var item=GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name=name;item.transform.SetParent(rig.transform,false);
            item.transform.position=Origin;
            item.GetComponent<Collider>().enabled=false;
            return item.GetComponent<Renderer>();
        }
        var surfaces=new[]{Make("K4_Halo"),Make("K4_Star"),Make("K4_Indicator"),Make("K4_Shell")};
        var property=new MaterialPropertyBlock();
        property.SetFloat("_Prior",.87f);
        surfaces[0].SetPropertyBlock(property);
        var visual=new ProjectorArcs(ProjectorArcs.FindHalo(rig),rig.transform);
        visual.Fire(new EnemyAI[3],new[]{Origin+Vector3.forward*2f},1,20f);
        visual.Refresh(20.06f);
        for(int i=0;i<surfaces.Length;i++)
        {
            surfaces[i].GetPropertyBlock(property);
            if(i==0)Assert.That(property.GetFloat("_Prior"),Is.EqualTo(.87f));
            Assert.That(property.GetFloat("_Discharge")>0,Is.EqualTo(i<3));
        }
        visual.Refresh(20.42f);
        foreach(var part in surfaces)
        {
            part.GetPropertyBlock(property);
            Assert.That(property.GetFloat("_Discharge"),Is.Zero);
        }
    }

    [Test]
    public void DeviceLabelsRespectScaledAmmoScannerAndCaptionBounds()
    {
        Assert.That(new EquipmentLayout(1600f,1f).Stacked,Is.False);
        Assert.That(new EquipmentLayout(1200f,1.5f).Stacked,Is.True);
        foreach(float width in new[]{1200f,1440f,1600f,2100f})
        foreach(float scale in new[]{.75f,1f,1.25f,1.5f})
        {
            var layout=new EquipmentLayout(width,scale);
            var kit=new Rect(width-layout.Right-215*layout.KitScale,900-layout.Bottom-97*layout.KitScale,
                215*layout.KitScale,97*layout.KitScale);
            var scanner=new Rect(40+249*scale,900-38-74*scale,164*scale,74*scale);
            var gun=new Rect(width-46-284*scale,900-36-119*scale,284*scale,119*scale);
            var caption=new Rect(width*.5f-187,900-layout.CaptionOffset,374,38);
            Assert.That(kit.Overlaps(scanner) || kit.Overlaps(gun),Is.False,$"kit {width}, {scale}");
            Assert.That(caption.Overlaps(kit) || caption.Overlaps(gun) || caption.Overlaps(scanner),
                Is.False,$"subtitle {width}, {scale}");
        }
    }

    [Test]
    public void HudShowsReboundKeyAndDistinguishesActivityFromCooldown()
    {
        Assert.That(HUDController.ProjectorText("M4",0,0,ProjectorIssue.None),Does.Contain("M4").And.Contain("就绪"));
        Assert.That(HUDController.ProjectorText("M4",13.91f,29.91f,ProjectorIssue.None),Does.Contain("运作 14"));
        Assert.That(HUDController.ProjectorText("M4",0,15.2f,ProjectorIssue.Charging),Does.Contain("冷却 16"));
        Assert.That(HUDController.ProjectorText("M4",0,0,ProjectorIssue.Edge),Does.Contain("太窄"));
    }
}
