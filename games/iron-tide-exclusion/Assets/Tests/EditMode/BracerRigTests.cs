using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using static BracerKinematics;

public sealed class BracerKinematicsTests
{
    [TestCase(false,-1f)]
    [TestCase(false, 1f)]
    [TestCase(true, -1f)]
    [TestCase(true,  1f)]
    public void BearingsReachTheAuthoredStanceWithoutGrowingAnyLink(bool hind,float side)
    {
        var arm=hind?new Vector3(.0068f*side,-.19040f,-.37264f):new Vector3(.00544f*side,-.31416f,.01768f);
        var shin=hind?new Vector3(.0068f*side,-.27744f,.07888f):new Vector3(.00680f*side,-.23936f,.12512f);
        float extension=SagittalLength(arm);
        for(int frame=0;frame<=100;frame++)
        {
            float fraction=frame*.01f;
            float stroke=hind?fraction:0f;
            var aim=arm+shin+Vector3.forward*((hind?PortraitHind:PortraitFore)*fraction);
            var pose=Solve(arm,shin,aim,stroke);
            Assert.That(Vector3.Distance(pose.Endpoint(shin),aim),Is.LessThan(.00002f));
            Assert.That(pose.Sleeve.x,Is.EqualTo(arm.x));
            Assert.That(SagittalLength(pose.Sleeve),
                Is.EqualTo(Mathf.Lerp(extension,MinSleeve,stroke)).Within(.00001f));
            if(frame!=0)continue;
            Assert.That(Quaternion.Angle(pose.Upper,Quaternion.identity),Is.LessThan(.06f));
            Assert.That(Quaternion.Angle(pose.Lower,Quaternion.identity),Is.LessThan(.06f));
        }
    }

    [TestCase(-.123f)]
    [TestCase(.123f)]
    public void APlantedHindFootCanBankWithoutStretchOrSingularity(float offset)
    {
        var arm=new Vector3(.0068f,-.1904f,-.37264f);
        var shin=new Vector3(.0068f,-.27744f,.07888f);
        var point=arm+shin+new Vector3(offset,.04f,.07f);
        var pose=Solve(arm,shin,point,.35f);
        Assert.That(Vector3.Distance(pose.Endpoint(shin),point),Is.LessThan(.00002f));
        foreach(var limit in new[]{Vector3.zero,new Vector3(offset,-2,1)})
        {
            var saturated=Solve(arm,shin,limit,1f);
            Assert.That(float.IsFinite(saturated.Endpoint(shin).sqrMagnitude));
            Assert.That(saturated.Endpoint(shin).magnitude,Is.LessThanOrEqualTo(arm.magnitude+shin.magnitude+.00001f));
            Assert.That(SagittalLength(saturated.Sleeve),Is.InRange(MinSleeve-.00001f,SagittalLength(arm)+.00001f));
        }
    }
}

// The production prefab must work at either LOD on the null graphics device.
// All contact checks use world positions, in an isolated lane above the scene.
public sealed class BracerRigTests
{
    private static readonly string[] Feet={"LFPaw","RFPaw","LHPaw","RHPaw"};
    private static readonly float[] ToSole={.10744f,.10744f,.11288f,.11288f};
    private GameObject lane;
    private EnemyAI actor;
    private PlayerController player;

    [SetUp]
    public void Open()
    {
        lane=new GameObject("Suspension test lane");
        lane.transform.position=new Vector3(38,151,-64);
    }

    [TearDown]
    public void Close()
    {
        if(actor)actor.enabled=false;
        Object.DestroyImmediate(lane);
        Physics.SyncTransforms();
    }

    private GameObject Piece(string label,Vector3 position)
    {
        var piece=new GameObject(label);
        piece.transform.SetParent(lane.transform,false);
        piece.transform.localPosition=position;
        return piece;
    }

    private BracerRig DisplayUnit()
    {
        var asset=Resources.Load<GameObject>("Station/Bracer");
        Assert.That(asset,Is.Not.Null);
        var item=Object.Instantiate(asset,lane.transform,false);
        var rig=item.GetComponent<BracerRig>();
        Assert.That(rig && rig.Ready);
        return rig;
    }

    private BracerRig Deploy(float gradient=0f)
    {
        var ground=Piece("Deck",Vector3.zero);
        ground.layer=RuntimeNavMeshBuilder.GeometryLayer;
        ground.transform.localRotation=Quaternion.Euler(-gradient,0f,0f);
        var deck=ground.AddComponent<BoxCollider>();
        deck.center=Vector3.down*.1f;
        deck.size=new Vector3(20,.2f,40);
        var pilot=Piece("Operator",Vector3.forward*9f);
        pilot.layer=9;
        pilot.AddComponent<CharacterController>();
        player=pilot.AddComponent<PlayerController>();
        var unit=Piece("Ram",Vector3.up*NavMeshMovementAgent.PivotHeight);
        unit.AddComponent<SteeringMovementAgent>();
        actor=unit.AddComponent<EnemyAI>();
        actor.enabled=false;
        actor.Initialize(EnemyType.Scout,player,null);
        Physics.SyncTransforms();
        actor.SetRole(DroneRole.Ram);
        Physics.SyncTransforms();
        return actor.Bracer.Rig;
    }

    private static void Near(Vector3 actual,Vector3 expected,float tolerance=.0002f)
    {
        Assert.That(Vector3.Distance(actual,expected),Is.LessThan(tolerance),
            $"actual={actual:F5} expected={expected:F5}");
    }

    private static void MatchLods(BracerRig rig,float threat,float vital,float minPulse=0f)
    {
        var skins=rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Assert.That(skins.Length,Is.EqualTo(2));
        var block=new MaterialPropertyBlock();
        float pulse=-1f;
        foreach(var skin in skins)
        {
            skin.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_Threat"),Is.EqualTo(threat).Within(.00001f));
            Assert.That(block.GetFloat("_Vital"),Is.EqualTo(vital).Within(.00001f));
            float flash=block.GetFloat("_Pulse");
            Assert.That(flash,Is.InRange(minPulse,minPulse>0f?1f:0f));
            if(pulse>=0f)Assert.That(flash,Is.EqualTo(pulse));
            pulse=flash;
        }
    }

    [Test]
    public void BothSkinsShareAllSeventeenPhysicalBearingsAndNoPersistentHitboxes()
    {
        var rig=DisplayUnit();
        Assert.That(rig.GetComponentsInChildren<Collider>(true),Is.Empty);
        var bearings=new HashSet<Transform>();
        foreach(var pin in new[]{"Chassis","High","Low","LHSlide","RHSlide"})bearings.Add(rig.Pin(pin));
        foreach(var prefix in new[]{"LF","RF","LH","RH"})
        foreach(var suffix in new[]{"Upper","Lower","Paw"})bearings.Add(rig.Pin(prefix+suffix));
        Assert.That(bearings.Count,Is.EqualTo(17));
        Assert.That(bearings.Contains(null),Is.False);
        Assert.That(rig.Nose.parent,Is.SameAs(rig.Pin("Chassis")));
        Assert.That(bearings.Contains(rig.Nose),Is.False);
        var skins=rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Assert.That(skins.Length,Is.EqualTo(2));
        foreach(var skin in skins)
        {
            Assert.That(skin.bones.Length,Is.EqualTo(17));
            Assert.That(bearings.SetEquals(skin.bones));
        }
        Assert.Throws<System.InvalidOperationException>(()=>rig.Author(skins[0],skins[0]));
    }

    [Test]
    public void PortraitCanOpenBothJawsAndReturnToTheCalibratedShortSleeveStance()
    {
        var rig=DisplayUnit();
        var root=rig.transform;
        root.localRotation=Quaternion.Euler(7,29,0);
        var high=rig.Pin("High");
        var low=rig.Pin("Low");
        int count=rig.GetComponentsInChildren<Transform>(true).Length;
        for(int step=0;step<2;step++)
        {
            rig.Display(-1f);
            Near(root.InverseTransformPoint(rig.Pin("LFPaw").position),new Vector3(-.26656f,.10744f,.47872f));
            Near(root.InverseTransformPoint(rig.Pin("RFPaw").position),new Vector3(.26656f,.10744f,.48144f));
            Near(root.InverseTransformPoint(rig.Pin("LHPaw").position),new Vector3(-.238f,.11288f,-.76160f));
            Near(root.InverseTransformPoint(rig.Pin("RHPaw").position),new Vector3(.238f,.11288f,-.44608f));
            Near(root.InverseTransformPoint(rig.Nose.position),new Vector3(0,.59704f,.935952f));
            Assert.That(SagittalLength(rig.Pin("RHSlide").localPosition),Is.EqualTo(MinSleeve).Within(.0001f));
            MatchLods(rig,0f,1f);
            rig.Display(1.1f);
            Assert.That(Quaternion.Angle(high.localRotation,Quaternion.Euler(-10,0,0)),Is.LessThan(.06f));
            Assert.That(Quaternion.Angle(low.localRotation,Quaternion.Euler(10,0,0)),Is.LessThan(.06f));
            Near(rig.Nose.position,(high.TransformPoint(UpperPad)+low.TransformPoint(LowerPad))*.5f);
            Assert.That(rig.Pin("Chassis").localPosition.y,Is.LessThan(.53f));
            MatchLods(rig,1f,1f);
        }
        Assert.That(rig.GetComponentsInChildren<Transform>(true).Length,Is.EqualTo(count));
    }

    [TestCase(0f)]
    [TestCase(8f)]
    [TestCase(-8f)]
    public void EverySoleMeetsTheWalkablePlaneAndFollowsItsNormal(float incline)
    {
        var rig=Deploy(incline);
        Vector3 normal=Quaternion.Euler(-incline,0,0)*Vector3.up;
        for(int i=0;i<4;i++)
        {
            var paw=rig.Pin(Feet[i]);
            var floor=rig.ContactForTest(i);
            Assert.That(rig.PlantedForTest(i));
            Assert.That(Mathf.Abs(Vector3.Dot(floor-lane.transform.position,normal)),Is.LessThan(.0002f));
            Assert.That(Vector3.Dot(paw.up,normal),Is.GreaterThan(.9999f));
            Near(paw.position-paw.up*ToSole[i],floor);
        }
        Assert.That(Vector3.Dot(rig.Pin("Chassis").up,normal),Is.GreaterThan(.9999f));
    }

    [Test]
    public void WalkingLiftsEachShoeAnchorsTheLoadedDiagonalAndSettlesBothPairs()
    {
        var rig=Deploy();
        var previous=new Vector3[4];
        var lastPlanted=new bool[4];
        var lift=new float[4];
        var loadedFrames=new int[4];
        for(int step=0;step<84;step++)
        {
            actor.transform.position+=Vector3.forward*.024f;
            rig.AdvanceForTest(1f/120f);
            for(int i=0;i<4;i++)
            {
                var paw=rig.Pin(Feet[i]);
                var sole=paw.position-paw.up*ToSole[i];
                lift[i]=Mathf.Max(lift[i],sole.y-lane.transform.position.y);
                bool planted=rig.PlantedForTest(i);
                if(planted && lastPlanted[i])
                {
                    Near(sole,previous[i],.0004f);
                    Near(sole,rig.ContactForTest(i),.0004f);
                    loadedFrames[i]++;
                }
                previous[i]=sole;
                lastPlanted[i]=planted;
            }
        }
        for(int step=0;step<45;step++)rig.AdvanceForTest(1f/90f);
        for(int i=0;i<4;i++)
        {
            Assert.That(lift[i],Is.GreaterThan(.065f));
            Assert.That(loadedFrames[i],Is.GreaterThan(18));
            Assert.That(rig.PlantedForTest(i));
            Assert.That(rig.Pin(Feet[i]).position.y-lane.transform.position.y,Is.EqualTo(ToSole[i]).Within(.0005f));
        }
    }

    [TestCase(250f,0f)]
    [TestCase(-337.5f,3.8f)]
    public void SteeringCountsTheOuterFootArcSoTheLoadedShoeDoesNotSkid(float degrees,float speed)
    {
        var rig=Deploy();
        const float dt=1f/60f;
        int samples=0;
        for(int frame=1;frame<=30;frame++)
        {
            actor.transform.rotation=Quaternion.Euler(0,degrees*frame*dt,0);
            actor.transform.position+=actor.transform.forward*(speed*dt);
            rig.AdvanceForTest(dt);
            for(int i=0;i<4;i++)
            {
                if(!rig.PlantedForTest(i))continue;
                var shoe=rig.Pin(Feet[i]);
                Near(shoe.position-shoe.up*ToSole[i],rig.ContactForTest(i),.001f);
                samples++;
            }
        }
        Assert.That(samples,Is.GreaterThan(30));
    }

    [TestCase(30)]
    [TestCase(120)]
    public void BothJawsStayInsideTheCompensatedRushEnvelopeEvenWhenTheGaitAdvances(int rate)
    {
        var rig=Deploy();
        float dt=1f/rate;
        rig.AdvanceForTest(dt,DronePhase.Brace,1f);
        Assert.That(rig.Pin("Chassis").localPosition.z,Is.InRange(-.06f,-.05f));
        MatchLods(rig,1f,1f);
        var alert=rig.Nose.position;
        rig.Display(0f);
        rig.AdvanceForTest(0f,DronePhase.Rush,0f);
        Near(rig.Nose.position,alert);
        for(int frame=0;frame<rate*.6f;frame++)
        {
            actor.transform.position+=Vector3.forward*(10.4f*dt);
            rig.AdvanceForTest(dt,DronePhase.Rush,frame*dt/.6f);
            var nose=rig.transform.InverseTransformPoint(rig.Nose.position);
            Assert.That(nose.z,Is.InRange(.924f,BracerContact.NoseReach));
            Assert.That(nose.y,Is.InRange(.48f,.59f));
            Near(rig.Nose.position,(rig.Pin("High").TransformPoint(UpperPad)+
                rig.Pin("Low").TransformPoint(LowerPad))*.5f);
        }
        MatchLods(rig,1f,1f);
        rig.AdvanceForTest(dt,DronePhase.Recover);
        MatchLods(rig,0f,1f);
    }

    [Test]
    public void ElectricalInterruptionDropsTheWarningAndClosesTheJawsOnBothSkins()
    {
        var rig=Deploy();
        actor.enabled=true;
        rig.AdvanceForTest(.016f,DronePhase.Brace,.85f);
        MatchLods(rig,.28f+.72f*Smooth(.85f),1f);
        Assert.That(actor.SuppressByArc());
        rig.AdvanceForTest(.016f,DronePhase.Brace,.97f);
        MatchLods(rig,0f,1f,.4f);
        Assert.That(Quaternion.Angle(rig.Pin("High").localRotation,Quaternion.identity),Is.LessThan(.06f));
        Assert.That(Quaternion.Angle(rig.Pin("Low").localRotation,Quaternion.identity),Is.LessThan(.06f));
    }

    [Test]
    public void ARealHitReactsOnceAndDeathSettlesWithNoActiveContactsOrEmissivePower()
    {
        var rig=Deploy();
        var chassis=rig.Pin("Chassis");
        var neutral=chassis.localPosition;
        bool Strike(float amount)=>actor.ApplyDamage(new DamageInfo(amount,actor.BodyPoint,
            Vector3.right,player.gameObject,actor.MainHitVolume));
        Assert.That(Strike(7f));
        rig.AdvanceForTest(.016f);
        Assert.That(chassis.localPosition.z,Is.LessThan(neutral.z-.015f));
        MatchLods(rig,0f,1f,.5f);
        for(int frame=0;frame<15;frame++)rig.AdvanceForTest(.02f);
        MatchLods(rig,0f,1f);
        Assert.That(Strike(actor.MaxHealth));
        Assert.That(actor.State,Is.EqualTo(EnemyState.Dead));
        foreach(var part in actor.GetComponentsInChildren<Collider>(true))Assert.That(!part.enabled);
        for(int frame=0;frame<40;frame++)rig.AdvanceForTest(.02f);
        MatchLods(rig,0f,0f);
        Assert.That(chassis.localPosition.y,Is.LessThan(neutral.y-.2f));
        var rest=rig.Nose.position;
        rig.AdvanceForTest(.1f,DronePhase.Rush,1f);
        Near(rig.Nose.position,rest);
    }
}
