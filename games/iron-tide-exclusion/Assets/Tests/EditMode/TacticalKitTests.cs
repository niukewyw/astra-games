using NUnit.Framework;
using UnityEngine;

public sealed class TacticalKitTests
{
    private static readonly Vector3 Origin=new Vector3(145.5f,212.4f,-94f);
    private GameObject root;

    [TearDown]
    public void Clean()
    {
        if(root)Object.DestroyImmediate(root);
    }

    private BoxCollider Barrier(float z,float width=.025f)
    {
        if(!root)root=new GameObject("Test lane");
        var barrier=new GameObject("Panel"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        barrier.transform.SetParent(root.transform,false);
        barrier.transform.position=Origin+Vector3.forward*z;
        var solid=barrier.AddComponent<BoxCollider>();
        solid.size=new Vector3(1f,2f,width);
        Physics.SyncTransforms();
        return solid;
    }

    private TacticalKit Operator()
    {
        root=new GameObject("Test lane");
        var pilot=new GameObject("Operator"){layer=9};
        pilot.transform.SetParent(root.transform,false);
        pilot.transform.position=Origin-Vector3.forward*9f;
        var kit=pilot.AddComponent<TacticalKit>();
        kit.Initialize(pilot.AddComponent<PlayerController>(),pilot.AddComponent<WeaponSystem>());
        return kit;
    }

    private EnemyAI Target(PlayerController owner,float z,bool extra=true)
    {
        var unit=new GameObject("Armored target");
        unit.transform.SetParent(root.transform,false);
        unit.transform.position=Origin+Vector3.forward*z;
        unit.AddComponent<CapsuleCollider>().radius=.34f;
        unit.AddComponent<SteeringMovementAgent>();
        var ai=unit.AddComponent<EnemyAI>();
        ai.enabled=false;
        ai.Initialize(EnemyType.Guardian,owner,null,SentinelTuning.EliteGuardian());
        if(extra)
        {
            // A second solid shape overlaps the body. A separate targetable
            // trigger sits farther forward, as on a moving weapon mount.
            foreach(bool wing in new[]{false,true})
            {
                var plate=new GameObject(wing?"Tracking volume":"Hull plate")
                    {layer=wing?ShotTrace.AppendageLayer:0};
                plate.transform.SetParent(unit.transform,false);
                plate.transform.localPosition=Vector3.back*(wing?.38f:.24f);
                var sphere=plate.AddComponent<SphereCollider>();
                sphere.radius=.17f;
                sphere.isTrigger=wing;
            }
        }
        return ai;
    }

    [Test]
    public void ReplacingAndDestroyingEffectsLeavesANullSafeContactPath()
    {
        root=new GameObject("Pool lifetime");
        CombatEffects Prepare(string id)
        {
            var host=new GameObject(id);
            host.transform.SetParent(root.transform,false);
            var view=host.AddComponent<Camera>();
            view.enabled=false;
            var fx=host.AddComponent<CombatEffects>();
            fx.Prepare(view,view);
            return fx;
        }
        var old=Prepare("First deployment");
        var active=Prepare("Next deployment");
        Object.DestroyImmediate(old.gameObject);
        Assert.That(CombatEffects.Instance,Is.SameAs(active));
        active.gameObject.SetActive(false);
        Assert.That(ReferenceEquals(CombatEffects.Instance,null),Is.True);
        active.gameObject.SetActive(true);
        Assert.That(CombatEffects.Instance,Is.SameAs(active));
        Object.DestroyImmediate(active.gameObject);
        Assert.That(ReferenceEquals(CombatEffects.Instance,null),Is.True);
        Assert.DoesNotThrow(()=>TacticalSignals.Contact(Origin,Vector3.up,true,2));
    }

    [Test]
    public void StockIsDistinctAndInitializingTwiceDoesNotDuplicateResources()
    {
        root=new GameObject("Test kit");
        var kit=root.AddComponent<TacticalKit>();
        Assert.That(kit.Refill(),Is.Zero);
        var owner=root.AddComponent<PlayerController>();
        var gun=root.AddComponent<WeaponSystem>();
        kit.Initialize(owner,gun);
        kit.Initialize(owner,gun);
        Assert.That(kit.Full,Is.True);
        Assert.That(kit.Stock(PodMode.Pulse),Is.EqualTo(2));
        Assert.That(kit.Stock(PodMode.Arc),Is.EqualTo(1));
        Assert.That(kit.Stock(PodMode.Decoy),Is.EqualTo(1));
        Assert.That((int)PodMode.Rotor,Is.EqualTo(3));
        Assert.That(kit.Stock(PodMode.Rotor),Is.EqualTo(1));
        Assert.That(kit.Stock((PodMode)(-1)),Is.Zero);
        Assert.That(kit.Stock((PodMode)4),Is.Zero);
        Assert.That(kit.Refill(),Is.Zero);
        Assert.That(kit.Owner,Is.SameAs(owner));
    }

    [TestCase(.16f)]
    [TestCase(.26f)]
    [TestCase(.41f)]
    public void HandCannotReleaseOnTheFarSideOfAThinBarrier(float distance)
    {
        var wall=Barrier(distance);
        Assert.That(TacticalImpact.ReleasePoint(Origin,Origin+Vector3.forward*.52f,out var point),Is.True);
        Assert.That(point.z+TacticalImpact.PodRadius,Is.LessThan(wall.bounds.min.z));
        Assert.That(point.z,Is.GreaterThanOrEqualTo(Origin.z));
        Assert.That(TacticalImpact.Clear(point,Origin+Vector3.forward),Is.False);
    }

    [Test]
    public void AnEmbeddedAnchorCannotCastOrLaunchThroughASurface()
    {
        Barrier(0f);
        var aim=new Ray(Origin+Vector3.forward*.1f,Vector3.forward);
        Barrier(1.2f);
        Assert.That(TacticalImpact.Embedded(Origin),Is.True);
        Assert.That(TacticalImpact.ReleasePoint(Origin,aim.GetPoint(.4f),out _),Is.False);
        Assert.That(TacticalImpact.Blade(Origin,aim,out _),Is.False);
    }

    [Test]
    public void SwingMeetsTheFirstPhysicalSurfaceEvenWhenTheEyeIsOffset()
    {
        var wall=Barrier(.62f);
        var target=Barrier(1.22f);
        var ray=new Ray(Origin,Vector3.forward);
        Assert.That(TacticalImpact.Blade(Origin,ray,out var hit),Is.True);
        Assert.That(hit.collider,Is.SameAs(wall));
        Assert.That(TacticalImpact.Blade(Origin,new Ray(ray.GetPoint(.78f),ray.direction),out _),Is.False);
        wall.isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(TacticalImpact.Blade(Origin,ray,out hit),Is.True);
        Assert.That(hit.collider,Is.SameAs(target));
        Assert.That(TacticalImpact.Clear(Origin,ray.GetPoint(1f)),Is.True);
    }

    [Test]
    public void ATargetBeyondTheStrikeRadiusCannotBeReachedByTheSweptTip()
    {
        Barrier(TacticalKit.KnifeReach+.08f);
        Assert.That(TacticalImpact.Blade(Origin,new Ray(Origin,Vector3.forward),out _),Is.False);
    }

    [Test]
    public void BodiesDontProvideBlastCoverButAWallBehindThemStillDoes()
    {
        var guard=Barrier(.55f);
        guard.gameObject.AddComponent<EnemyAI>();
        var to=Origin+Vector3.forward*2f;
        Assert.That(TacticalImpact.Clear(Origin,to),Is.True);
        Barrier(1.37f);
        Assert.That(TacticalImpact.Clear(Origin,to),Is.False);
    }

    [Test]
    public void OneBlastDeduplicatesBodiesIgnoresMovementTriggersAndRespectsCover()
    {
        var kit=Operator();
        var nearest=Target(kit.Owner,1f);
        var inline=Target(kit.Owner,2.12f);
        var hidden=Target(kit.Owner,3.6f);
        Barrier(.34f).isTrigger=true;
        var wall=Barrier(2.85f);
        Physics.SyncTransforms();
        Assert.That(TacticalImpact.Resolve(kit,wall.bounds.center,false),Is.Zero);
        Assert.That(kit.Strikes,Is.Zero);
        Assert.That(TacticalImpact.Resolve(kit,Origin,false),Is.EqualTo(2));
        Assert.That(kit.Strikes,Is.EqualTo(2));
        Assert.That(nearest.CurrentHealth,Is.EqualTo(nearest.MaxHealth-TacticalImpact.PulseDamage(1f)).Within(.01f));
        Assert.That(inline.CurrentHealth,Is.EqualTo(inline.MaxHealth-TacticalImpact.PulseDamage(2.12f)).Within(.01f));
        Assert.That(hidden.CurrentHealth,Is.EqualTo(hidden.MaxHealth));
        Assert.That(kit.Owner.CurrentHealth,Is.EqualTo(100f));
    }

    [TestCase(.25f,1,false)]
    [TestCase(.7f,2,false)]
    [TestCase(1f,3,false)]
    [TestCase(1f,2,true)]
    public void BeamLimitsApplyToWholeEnemiesAcrossOverlappingArmor(float power,int expected,bool cover)
    {
        var owner=Operator().Owner;
        var targets=new[]{Target(owner,2f),Target(owner,4f),Target(owner,6f),Target(owner,8f)};
        Barrier(.6f).isTrigger=true;
        if(cover)Barrier(5f);
        Physics.SyncTransforms();
        int hits=M6Discharge.Fire(owner,new Ray(Origin,Vector3.forward),null,12f,power,out bool eliminated);
        Assert.That(hits,Is.EqualTo(expected));
        Assert.That(eliminated,Is.EqualTo(power==1f));
        for(int i=0;i<targets.Length;i++)
        {
            float damage=i<expected?M6Discharge.Damage(power,i):0f;
            Assert.That(targets[i].CurrentHealth,Is.EqualTo(Mathf.Max(0,targets[i].MaxHealth-damage)).Within(.01f));
        }
    }

    // Use the actual tank and hull receivers. Bind the handful of state
    // fields needed in this isolated lane, without starting the flight,
    // audio loop, lighting, attack phases or loading a full arena.
    private LiftWarden HoistFixture()
    {
        var host=new GameObject("H-41 test body");
        host.transform.SetParent(root.transform,false);
        host.transform.position=Origin+Vector3.forward*4f;
        var ship=host.AddComponent<LiftWarden>();
        var solid=host.AddComponent<BoxCollider>();
        solid.size=Vector3.one;
        solid.enabled=false;
        var beam=host.AddComponent<LineRenderer>();
        var profile=Resources.Load<LiftTuning>("Station/LiftTuning");
        Assert.That(profile,Is.Not.Null);
        void Set(string key,object value)
        {
            var field=typeof(LiftWarden).GetField(key,System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            Assert.That(field,Is.Not.Null,key);
            field.SetValue(ship,value);
        }
        Set("tuning",profile);
        Set("start",Time.time-profile.approachSeconds-1f);
        Set("hull",solid);
        Set("sight",beam);
        return ship;
    }

    private static LiftTank HoistPart(LiftWarden ship,int index,float z,float hp=142f)
    {
        var item=new GameObject("H-41 part "+index);
        item.transform.SetParent(ship.transform,false);
        item.transform.position=Origin+Vector3.forward*z;
        var part=item.AddComponent<LiftTank>();
        part.Install(ship,index,hp,.26f);
        Physics.SyncTransforms();
        return part;
    }

    [TestCase("hull")]
    [TestCase("wall")]
    [TestCase("closed-core")]
    public void MagneticCannotSkipAnArmoredHoistPart(string guard)
    {
        var owner=Operator().Owner;
        var ship=HoistFixture();
        if(guard=="hull")ship.GetComponent<BoxCollider>().enabled=true;
        if(guard=="wall")Barrier(3f);
        if(guard=="closed-core")HoistPart(ship,2,4f);
        var side=HoistPart(ship,0,5f);
        var rear=Target(owner,7f);
        Physics.SyncTransforms();
        int hits=M6Discharge.Fire(owner,new Ray(Origin,Vector3.forward),null,12f,1f,out bool eliminated);
        Assert.That(hits,Is.Zero);
        Assert.That(eliminated,Is.False);
        Assert.That(side.Health,Is.EqualTo(side.Capacity));
        Assert.That(rear.CurrentHealth,Is.EqualTo(rear.MaxHealth));
        Assert.That(ship.BrokenMask,Is.Zero);
    }

    [Test]
    public void MagneticStopsAtEachTankAndOnlyAnExposedCoreEarnsAKill()
    {
        var owner=Operator().Owner;
        var ship=HoistFixture();
        var left=HoistPart(ship,0,2f);
        var right=HoistPart(ship,1,4f);
        var core=HoistPart(ship,2,6f);
        var rear=Target(owner,8f);
        Physics.SyncTransforms();
        for(int index=0;index<3;index++)
        {
            int hits=M6Discharge.Fire(owner,new Ray(Origin,Vector3.forward),null,12f,1f,out bool down);
            Assert.That(hits,Is.EqualTo(1));
            Assert.That(down,Is.EqualTo(index==2));
            Assert.That(ship.BrokenMask,Is.EqualTo((1<<(index+1))-1));
            Assert.That(left.Broken,Is.True);
            Assert.That(right.Broken,Is.EqualTo(index>=1));
            Assert.That(core.Broken,Is.EqualTo(index==2));
            Assert.That(rear.CurrentHealth,Is.EqualTo(rear.MaxHealth));
        }
        Assert.That(ship.Crashing,Is.True);
    }

    [Test]
    public void MagneticKeepsImpactFalloffBeforeHittingHardware()
    {
        var owner=Operator().Owner;
        var ship=HoistFixture();
        var first=Target(owner,2f);
        var tank=HoistPart(ship,0,4f,180f);
        var rear=Target(owner,6f);
        Physics.SyncTransforms();
        int hits=M6Discharge.Fire(owner,new Ray(Origin,Vector3.forward),null,12f,1f,out bool eliminated);
        Assert.That(hits,Is.EqualTo(2));
        Assert.That(eliminated,Is.True);
        Assert.That(first.State,Is.EqualTo(EnemyState.Dead));
        Assert.That(tank.Health,Is.EqualTo(180f-162f*.78f).Within(.01f));
        Assert.That(rear.CurrentHealth,Is.EqualTo(rear.MaxHealth));
    }

    [Test]
    public void GearModeRotationPreservesModelBindPoseAcrossRepeatedChanges()
    {
        root=new GameObject("Device");
        var parent=new GameObject("Import Pivot").transform;
        var handle=new GameObject("PulseCarry").transform;
        parent.SetParent(root.transform,false);
        handle.SetParent(parent,false);
        parent.localRotation=Quaternion.Euler(-84f,33f,6f);
        handle.localRotation=Quaternion.Euler(36f,42f,90f);
        var rest=handle.localRotation;
        var initial=handle.rotation;
        TacticalKit.StylePod(root.transform,PodMode.Arc);
        var arc=handle.rotation;
        Assert.That(Quaternion.Angle(arc,Quaternion.AngleAxis(42f,root.transform.right)*initial),Is.LessThan(.1f));
        TacticalKit.StylePod(root.transform,PodMode.Decoy);
        Assert.That(Quaternion.Angle(initial,handle.rotation),Is.EqualTo(86f).Within(.1f));
        TacticalKit.StylePod(root.transform,PodMode.Arc);
        Assert.That(Quaternion.Angle(arc,handle.rotation),Is.LessThan(.1f));
        root.transform.rotation=Quaternion.Euler(-32f,94f,7f);
        TacticalKit.StylePod(root.transform,PodMode.Pulse);
        Assert.That(Quaternion.Angle(rest,handle.localRotation),Is.LessThan(.1f));
    }

    [Test]
    public void CloseBlastKillsAGuardianWhileAnEliteCanSurviveAndTheEdgeFallsOff()
    {
        float peak=TacticalImpact.PulseDamage(0f);
        Assert.That(peak,Is.GreaterThanOrEqualTo(SentinelTuning.For(EnemyType.Guardian).Health));
        Assert.That(peak,Is.LessThan(SentinelTuning.EliteGuardian().Health));
        float prior=peak;
        for(int i=1;i<=32;i++)
        {
            float damage=TacticalImpact.PulseDamage(TacticalKit.PulseRadius*i/32f);
            Assert.That(damage,Is.InRange(1f,prior));
            prior=damage;
        }
        Assert.That(prior,Is.LessThan(SentinelTuning.For(EnemyType.Scout).Health));
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(144)]
    public void FullChargeReleasesExactlyOnceWhileTheTriggerRemainsHeld(int frames)
    {
        M6Charge charge=default;
        float dt=1f/frames;
        int shots=0;
        for(int i=0;i<frames*4;i++)
        {
            if(!charge.Advance(true,dt,out float release))continue;
            Assert.That(release,Is.EqualTo(1f));
            Assert.That((i+1)*dt,Is.InRange(M6Charge.Seconds-.0001f,M6Charge.Seconds+dt));
            ++shots;
        }
        Assert.That(shots,Is.EqualTo(1));
        Assert.That(charge.Charging,Is.False);
        Assert.That(charge.Advance(false,dt,out _),Is.False);
        Assert.That(charge.Advance(true,dt,out _),Is.False);
        Assert.That(charge.Advance(false,dt,out float power),Is.True);
        Assert.That(power,Is.EqualTo(dt/M6Charge.Seconds).Within(.00001f));
    }

    [Test]
    public void ChargeRetainsElapsedTimeThroughPauseAndCancelsWithoutAShot()
    {
        M6Charge charge=default;
        Assert.That(charge.Advance(true,.55f,out _),Is.False);
        Assert.That(charge.Advance(false,0f,out _),Is.False);
        Assert.That(charge.Advance(true,float.NaN,out _),Is.False);
        Assert.That(charge.Progress,Is.EqualTo(.5f).Within(.0001f));
        Assert.That(charge.Advance(false,.01f,out float release),Is.True);
        Assert.That(release,Is.EqualTo(.5f).Within(.0001f));
        Assert.That(charge.Advance(true,.4f,out _),Is.False);
        charge.Cancel();
        Assert.That(charge.Advance(false,.02f,out _),Is.False);
        Assert.That(charge.Charging,Is.False);
        Assert.That(charge.Progress,Is.Zero);
    }

    [TestCase(0f,1,46f)]
    [TestCase(.49f,1,102.84f)]
    [TestCase(.5f,2,104f)]
    [TestCase(.94f,2,155.04f)]
    [TestCase(.95f,3,156.2f)]
    [TestCase(1f,3,162f)]
    public void ChargeDeterminesDamageAndBodyPenetrationLimit(float power,int count,float peak)
    {
        Assert.That(M6Discharge.TargetLimit(power),Is.EqualTo(count));
        Assert.That(M6Discharge.Damage(power,0),Is.EqualTo(peak).Within(.01f));
        Assert.That(M6Discharge.Damage(power,1),Is.EqualTo(peak*.78f).Within(.01f));
        Assert.That(M6Discharge.Damage(power,2),Is.EqualTo(peak*.78f*.78f).Within(.01f));
    }
}
