using NUnit.Framework;
using UnityEngine;

// Separate elevated fixtures prevent any open scene's terrain and player
// from participating in the contact and hit-volume checks.
public sealed class MantleHuntTests
{
    private static readonly Vector3 Origin=new Vector3(162,180,211);
    private static readonly Vector3 Forward=Vector3.forward;
    private GameObject root;
    private MantlePressure profile;

    [SetUp]
    public void Setup()
    {
        root=new GameObject("Isolated tide deck");
        root.transform.position=Origin;
        profile=new MantlePressure();
    }

    [TearDown]
    public void Cleanup()
    {
        // Do not leave noise subscriptions behind in a shared EditMode run.
        foreach(var a in root.GetComponentsInChildren<EnemyAI>())a.enabled=false;
        Object.DestroyImmediate(root);
        Physics.SyncTransforms();
    }

    private GameObject Piece(string name,Vector3 relative)
    {
        var obj=new GameObject(name);
        obj.transform.SetParent(root.transform,false);
        obj.transform.localPosition=relative;
        return obj;
    }

    private BoxCollider Block(Vector3 location,Vector3 size,int layer=RuntimeNavMeshBuilder.GeometryLayer)
    {
        var part=Piece("Panel",location);
        part.layer=layer;
        var box=part.AddComponent<BoxCollider>();
        box.size=size;
        Physics.SyncTransforms();
        return box;
    }

    private void Deck()=>Block(new Vector3(0,-.1f,3.5f),new Vector3(8,.2f,9));

    [TestCase(0,7,true)]
    [TestCase(0,7.01f,false)]
    [TestCase(17.9f,6,true)]
    [TestCase(-17.9f,6,true)]
    [TestCase(18.1f,6,false)]
    [TestCase(-18.1f,6,false)]
    [TestCase(180,2,false)]
    public void PressureUsesThePublishedHorizontalSector(float yaw,float range,bool accepted)
    {
        var point=Origin+Quaternion.Euler(0,yaw,0)*Forward*range;
        Assert.That(MantlePressure.Inside(Origin,Forward,point),Is.EqualTo(accepted));
    }

    [Test]
    public void RenderSamplesAndGroundContactUseTheSameDeck()
    {
        Deck();
        var foot=Origin+7*Forward;
        var samples=new Vector3[EnemyAI.MantleSamples+2];
        float span=profile.Trace(Origin,Forward,8,out var end,samples,1,out int count);
        Assert.That(span,Is.EqualTo(7f));
        Assert.That(count,Is.EqualTo(32));
        Assert.That(samples[0],Is.EqualTo(Vector3.zero));
        Assert.That(samples[count+1],Is.EqualTo(Vector3.zero));
        Assert.That(samples[count],Is.EqualTo(end));
        for(int i=1;i<=count;i++)
            Assert.That(Vector3.Distance(samples[i],Origin+7f*i/count*Forward),Is.LessThan(.001f));
        Assert.That(profile.Contains(Origin,Forward,foot+Vector3.up*.27f),Is.True);
        Assert.That(profile.Contains(Origin,Forward,foot+Vector3.up*.35f),Is.False);
        Assert.That(profile.Contains(Origin,Forward,foot-Vector3.up*.2f),Is.False);
        Assert.That(profile.Contains(Origin,Forward,foot+Vector3.up*3f),Is.False);
        Assert.That(profile.Trace(Origin,Vector3.up,7f,out _,null,0,out _),Is.Zero);
    }

    [TestCase(RuntimeNavMeshBuilder.GeometryLayer)]
    [TestCase(0)]
    public void AThinMovingWallImmediatelyCutsBothTheTraceAndThePaidHit(int layer)
    {
        Deck();
        var wall=Block(new Vector3(0,1,2.85f),new Vector3(3,2,.014f),layer);
        var far=Origin+Forward*5.7f;
        Assert.That(profile.Contains(Origin,Forward,far),Is.False);
        Assert.That(profile.Contains(Origin,Forward,Origin+Forward*2.4f),Is.True);
        var reach=profile.Trace(Origin,Forward,7,out var end,null,0,out var count);
        Assert.That(count,Is.InRange(12,14));
        Assert.That(reach,Is.InRange(2.60f,2.85f));
        Assert.That(end.z,Is.LessThan(wall.bounds.min.z));
        Assert.That(profile.Segment(Origin,far),Is.LessThan(.5f));
        wall.transform.position+=Vector3.right*3;
        Physics.SyncTransforms();
        Assert.That(profile.Contains(Origin,Forward,far),Is.True);
        wall.transform.position=Origin+Vector3.up;
        Physics.SyncTransforms();
        Assert.That(profile.Trace(Origin,Forward,7f,out _,null,0,out _),Is.Zero);
    }

    [Test]
    public void TriggersAndOtherCombatantsCannotBeTreatedAsProtectiveWalls()
    {
        Deck();
        Block(new Vector3(0,.5f,3),new Vector3(1,1,.02f),0).gameObject.AddComponent<EnemyAI>();
        Block(new Vector3(0,.5f,4),new Vector3(1,1,.02f),0).isTrigger=true;
        Physics.SyncTransforms();
        Assert.That(profile.Contains(Origin,Forward,Origin+6*Forward),Is.True);
    }

    [TestCase(1,0)]
    [TestCase(.15f,0)]
    [TestCase(0,.51f)]
    [TestCase(0,-.51f)]
    [TestCase(0,-.18f)]
    public void PressureDoesNotJumpVoidsOrTransferBetweenLevels(float gap,float step)
    {
        Block(new Vector3(0,-.1f,1),new Vector3(4,.2f,4));
        Block(new Vector3(0,step-.1f,5.5f+gap),new Vector3(4,.2f,5));
        // A visible lower deck and a non-deck item cannot bridge the hole.
        Block(new Vector3(0,-2,3.5f),new Vector3(8,.2f,9));
        Block(new Vector3(0,-.1f,3.5f),new Vector3(8,.2f,9),0);
        Assert.That(profile.Contains(Origin,Forward,Origin+Forward*5+Vector3.up*step),Is.False);
        Assert.That(profile.Trace(Origin,Forward,7,out _,null,0,out _),Is.LessThan(3.3f));
    }

    [TestCase(-1,.43f,0)]
    [TestCase(1,.625f,.5f)]
    [TestCase(-1,.92f,1)]
    public void NearestWallFoldsBothWingsInTheLocalFrame(int side,float width,float room)
    {
        var heading=Quaternion.Euler(0,41,0);
        var wall=Block(heading*Vector3.right*(side*(width+.05f)),new Vector3(.1f,2,1.2f));
        wall.transform.rotation=heading;
        Physics.SyncTransforms();
        Assert.That(EnemyAI.WingClearance(Origin,heading),Is.EqualTo(room).Within(.035f));
    }

    [TestCase(0f,.42f,.41f)]
    [TestCase(.15f,.605f,.57f)]
    [TestCase(-.15f,.765f,.73f)]
    [TestCase(.25f,.46f,.73f)]
    public void APostAtEitherFanEdgeLimitsTailExtensionInLocalMeters(float x,float distance,float expected)
    {
        var facing=Quaternion.Euler(0,73,0);
        var wall=Block(facing*new Vector3(x,0,-distance-.04f),new Vector3(.032f,1,.08f));
        wall.transform.rotation=facing;
        Physics.SyncTransforms();
        Assert.That(EnemyAI.TailClearance(Origin,facing),Is.EqualTo(expected).Within(.008f));
    }

    [Test]
    public void TailRoomStartsAtTheAvailableDistanceBeforeTheFirstPose()
    {
        Block(new Vector3(0,.1f,-.655f),new Vector3(2,1,.1f));
        var ai=Spawn(Pilot(),EnemyType.Mantle,Vector3.zero);
        Assert.That(ai.MantleTailLimit,Is.EqualTo(.57f).Within(.008f));
        Assert.That(ai.MantleTailRoom,Is.EqualTo(.5f).Within(.025f));
    }

    [Test]
    public void OnlyOrdinaryScoutSlotsInMantleHabitatsAreReplaced()
    {
        Assert.That((int)EnemyType.Cinder,Is.EqualTo(2));
        Assert.That((int)EnemyType.Mantle,Is.EqualTo(3));
        Assert.That(SentinelTuning.For(EnemyType.Mantle).IsValid,Is.True);
        Assert.That(SentinelTuning.For(EnemyType.Mantle).WindupSeconds,Is.GreaterThanOrEqualTo(.95f));
        foreach(string map in new[]{"helios","tidal","mare","forge","stratus","bathyal"})
        {
            bool tide=map=="tidal",mixed=tide || map=="stratus" || map=="bathyal";
            Assert.That(ArenaWildlife.Patrol(map,"Tide_Drain",EnemyType.Scout),
                Is.EqualTo(tide?EnemyType.Mantle:EnemyType.Scout));
            Assert.That(ArenaWildlife.Patrol(map,"Tide_Seal",EnemyType.Scout),Is.EqualTo(EnemyType.Scout));
            Assert.That(ArenaWildlife.Patrol(map,"Tide_Drain",EnemyType.Guardian),Is.EqualTo(EnemyType.Guardian));
            Assert.That(ArenaWildlife.Patrol(map,"Tide_Drain",EnemyType.Cinder),Is.EqualTo(EnemyType.Cinder));
            int group=0,arrivals=0;
            for(int wave=1;wave<=ArenaRules.Waves;wave++)
            for(int p=ArenaRules.Squads(wave);p>0;p--,group++)
            {
                int slot=ArenaWildlife.MantleSlot(map,ArenaMode.Survival,wave,0,p);
                if(slot==0)continue;
                VerifyOrdinarySlot(map,ArenaMode.Survival,wave,0,p,group,slot);
                Assert.That(wave==3 && p==1 || wave==5 && p==2,Is.True);
                arrivals++;
            }
            Assert.That(arrivals,Is.EqualTo(mixed?2:0));
            group=arrivals=0;
            for(int zone=0;zone<ArenaRules.Areas;zone++)
            for(int p=zone==0?1:2;p>0;p--,group++)
            {
                Assert.That(ArenaWildlife.MantleSlot(map,ArenaMode.Sweep,0,zone,p),Is.Zero);
                int slot=ArenaWildlife.MantleSlot(map,ArenaMode.Control,0,zone,p);
                if(slot==0)continue;
                VerifyOrdinarySlot(map,ArenaMode.Control,0,zone,p,group,slot);
                Assert.That(zone==2 && p==2,Is.True);
                arrivals++;
            }
            Assert.That(arrivals,Is.EqualTo(mixed?1:0));
        }
    }

    private static void VerifyOrdinarySlot(string map,ArenaMode mode,int wave,int zone,int pending,int group,int slot)
    {
        Assert.That(slot,Is.InRange(1,CombatEncounter.SquadSize-1));
        Assert.That(ArenaWildlife.Accompanies(map,mode,wave,zone,pending),Is.False);
        int formerRole=(group*2+slot-1)%4;
        Assert.That(formerRole==0 || formerRole==3,Is.True,"would remove a ram or a mender");
    }

    private PlayerController Pilot()
    {
        var body=Piece("Operator",new Vector3(0,-1.05f,4));
        body.layer=9;
        return body.AddComponent<PlayerController>();
    }

    private EnemyAI Spawn(PlayerController pilot,EnemyType type,Vector3 position,float health=0)
    {
        var obj=Piece(type.ToString(),position);
        obj.AddComponent<SteeringMovementAgent>();
        var ai=obj.AddComponent<EnemyAI>();
        ai.enabled=false;
        var tuning=SentinelTuning.For(type);
        if(health>0)tuning.Health=health;
        ai.Initialize(type,pilot,null,tuning);
        ai.enabled=true;
        if(type==EnemyType.Mantle)
        {
            var animal=Resources.Load<GameObject>("Station/Mantle");
            Assert.That(animal,Is.Not.Null);
            var rig=Object.Instantiate(animal,obj.transform,false).GetComponent<MantleRig>();
            ai.AttachMantle(rig);
            Assert.That(rig.Bound,Is.True);
        }
        Physics.SyncTransforms();
        return ai;
    }

    [Test]
    public void WildlifeCannotJoinTheRadioNetReceiveMachineRepairsOrTakeFriendlyFire()
    {
        var player=Pilot();
        var ai=Spawn(player,EnemyType.Mantle,Vector3.zero);
        var repair=Spawn(player,EnemyType.Scout,Vector3.right*2);
        var machine=Spawn(player,EnemyType.Guardian,Vector3.left*2);
        ai.JoinSquad(null,1,true);
        ai.SetRole(DroneRole.Ram);
        Assert.That(ai.Role,Is.EqualTo(SentinelRole.Independent));
        Assert.That(ai.RoleLabel,Is.EqualTo("盾鳐"));
        Assert.That(ai.Archetype,Is.EqualTo(DroneRole.Patrol));
        Assert.That(ai.IsElite || ai.IsRadioing || ai.IsWindingUp,Is.False);
        Assert.That(ai.ApplyDamage(new DamageInfo(5,ai.BodyPoint,-Forward,repair.gameObject)),Is.False);
        Assert.That(ai.CurrentHealth,Is.EqualTo(ai.MaxHealth));
        Assert.That(ai.ApplyDamage(new DamageInfo(5,ai.BodyPoint,-Forward,player.gameObject)),Is.True);
        Assert.That(machine.ApplyDamage(new DamageInfo(5,machine.BodyPoint,-Forward,player.gameObject)),Is.True);
        Assert.That(repair.CanRepairForProbe(machine),Is.True,"open machine repair control");
        Assert.That(repair.CanRepairForProbe(ai),Is.False);
    }

    [Test]
    public void FiveLinkedVolumesUseTravelDirectionAndAnUnobstructedPulseToResolveArmor()
    {
        var player=Pilot();
        var ai=Spawn(player,EnemyType.Mantle,Vector3.zero);
        var rig=ai.GetComponentInChildren<MantleRig>();
        Assert.Throws<System.InvalidOperationException>(()=>ai.AttachMantle(rig));
        Assert.That(ai.GetComponentsInChildren<Collider>().Length,Is.EqualTo(5));
        Assert.That(ai.MainHitVolume.transform,Is.EqualTo(rig.Center));
        Assert.That(ai.BodyPoint,Is.EqualTo(rig.Center.position));
        var orb=rig.Orb.GetComponent<SphereCollider>();
        var tail=rig.Fan.GetComponent<BoxCollider>();
        var left=rig.Left.GetComponent<BoxCollider>();
        var right=rig.Right.GetComponent<BoxCollider>();
        Assert.That(orb.radius,Is.EqualTo(.058f));
        Assert.That(tail.size,Is.EqualTo(new Vector3(.31f,.19f,.14f)));
        Assert.That(left.size,Is.EqualTo(new Vector3(.61f,.26f,.42f)));
        Assert.That(right.size,Is.EqualTo(left.size));
        void Direct(Collider part,Vector3 direction,float factor,bool weak=false)
        {
            float prior=ai.CurrentHealth;
            Assert.That(ai.ApplyDamage(new DamageInfo(4,part?part.bounds.center:ai.BodyPoint,direction,player.gameObject,part)),Is.True);
            Assert.That(prior-ai.CurrentHealth,Is.EqualTo(4*factor).Within(.001f));
            Assert.That(ai.MantleWeakHit,Is.EqualTo(weak));
        }
        Direct(ai.MainHitVolume,-Forward,.55f);
        Direct(left,-Forward,.55f);
        Direct(right,-Forward,.55f);
        Direct(ai.MainHitVolume,Forward,1f);
        Direct(right,Forward,1f);
        Direct(null,-Forward,1f);
        Direct(orb,-Forward,1.8f,true);
        Direct(tail,Forward,1.8f,true);
        var wall=Block(new Vector3(0,.25f,2),new Vector3(2,2,.02f));
        ai.ReceivePulse(ai.BodyPoint);
        Assert.That(ai.IsPulseRevealed,Is.True);
        Assert.That(ai.MantleOpen,Is.False);
        Direct(left,-Forward,.55f);
        wall.enabled=false;
        Physics.SyncTransforms();
        ai.ReceivePulse(ai.BodyPoint);
        Assert.That(ai.MantleOpen,Is.True);
        Direct(left,-Forward,1f);
        Direct(orb,-Forward,1.8f,true);
    }

    [TestCase(0)]
    [TestCase(RuntimeNavMeshBuilder.GeometryLayer)]
    public void AClosingPanelBetweenTheFanAndBodyRejectsEvenAVisibleFirstHit(int layer)
    {
        var player=Pilot();
        var ai=Spawn(player,EnemyType.Mantle,Vector3.zero);
        var fan=ai.GetComponentInChildren<MantleRig>().Fan.GetComponent<BoxCollider>();
        var wall=Block(Vector3.Lerp(ai.BodyPoint,fan.bounds.center,.85f)-Origin,new Vector3(2,2,.014f),layer);
        var ray=new Ray(fan.bounds.center-Forward,Forward);
        Assert.That(Physics.Raycast(ray,out var hit,2f,PlayerController.QueryMask,QueryTriggerInteraction.Ignore),Is.True);
        Assert.That(hit.collider,Is.EqualTo(fan),"fixture must hit the protruding tip first");
        var direct=new DamageInfo(5,hit.point,Forward,player.gameObject,hit.collider);
        Assert.That(ai.ApplyDamage(direct),Is.False);
        Assert.That(M6Discharge.Fire(player,ray,null,4f,1f,out _),Is.Zero);
        Assert.That(ai.CurrentHealth,Is.EqualTo(ai.MaxHealth));
        Assert.That(ai.MantleWeakHit,Is.False);
        wall.enabled=false;
        Physics.SyncTransforms();
        Assert.That(ai.ApplyDamage(direct),Is.True);
        Assert.That(ai.MantleWeakHit,Is.True);
        Assert.That(ai.CurrentHealth,Is.EqualTo(ai.MaxHealth-9).Within(.001f));
    }

    [TestCase(1,1.8f)]
    [TestCase(-1,1.8f)]
    public void AChargedM6TraversesTheEyeHullAndTailAsOneTargetAndStopsAtTheWall(int side,float factor)
    {
        var player=Pilot();
        var ai=Spawn(player,EnemyType.Mantle,Vector3.zero,340f);
        var rig=ai.GetComponentInChildren<MantleRig>();
        var focus=side==1?rig.Orb:rig.Fan;
        var axis=-Forward*side;
        var ray=new Ray(focus.position-axis*3f,axis);
        var beyond=Spawn(player,EnemyType.Mantle,axis*4f,340f);
        Block(axis*2f+Vector3.up*.3f,new Vector3(2,2,.014f));
        Assert.That(M6Discharge.Fire(player,ray,null,11f,1f,out bool kill),Is.EqualTo(1));
        Assert.That(kill,Is.False);
        Assert.That(ai.MantleWeakHit,Is.True);
        Assert.That(ai.MaxHealth-ai.CurrentHealth,Is.EqualTo(162f*factor).Within(.002f));
        Assert.That(beyond.CurrentHealth,Is.EqualTo(beyond.MaxHealth));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ARealRingPaysOneContactPerLegAndUsesItsReturnBearing(bool center)
    {
        var player=Pilot();
        var kit=player.gameObject.AddComponent<TacticalKit>();
        kit.Initialize(player,player.gameObject.AddComponent<WeaponSystem>());
        var ai=Spawn(player,EnemyType.Mantle,Vector3.zero,300f);
        var rig=ai.GetComponentInChildren<MantleRig>();
        var point=center?rig.Orb.position:rig.Right.position;
        var hand=point+Forward*4;
        var eye=hand+Forward*.25f;
        using var ring=ReturnRotor.Launch(kit,eye,hand,new Ray(eye,-Forward));
        Assert.That(ring,Is.Not.Null);
        Assert.That(ring.Advance(eye,.4f),Is.EqualTo(ReturnRotor.Status.Flying));
        Assert.That(kit.Strikes,Is.EqualTo(1));
        Assert.That(ai.MantleWeakHit,Is.EqualTo(center));
        Assert.That(ai.MaxHealth-ai.CurrentHealth,Is.EqualTo(52f*(center?1.8f:.55f)).Within(.002f));
        Assert.That(ai.LastImpactDirection.z,Is.LessThan(-.99f));
        ring.Recall();
        Assert.That(ring.Advance(eye,.5f),Is.EqualTo(ReturnRotor.Status.Caught));
        Assert.That(kit.Strikes,Is.EqualTo(2));
        Assert.That(ai.MantleWeakHit,Is.EqualTo(center));
        Assert.That(ai.MaxHealth-ai.CurrentHealth,Is.EqualTo(center?124f*1.8f:52f*.55f+72f).Within(.002f));
        Assert.That(ai.LastImpactDirection.z,Is.GreaterThan(.99f));
    }
}
