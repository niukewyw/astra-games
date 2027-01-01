using System;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class CinderHuntTests
{
    [TestCase(0, 1.49f, .69f, true)]
    [TestCase(0, 1.491f, 0f, false)]
    [TestCase(0, 1.48f, .691f, false)]
    [TestCase(35, 1.37f, -.69f, true)]
    [TestCase(-35, .78f, .3f, true)]
    [TestCase(-39, .78f, .3f, false)]
    [TestCase(90, .4f, .4f, false)]
    [TestCase(180, .4f, 0f, false)]
    public void NoRearConeSideSnapOrDeckSkipping(int angle,float distance,float elevation,bool result)
    {
        var v=Quaternion.Euler(0,angle,0)*Vector3.forward;
        var foot=v*distance + Vector3.up*elevation;
        Assert.That(EnemyAI.WithinJaws(Vector3.zero,Vector3.forward,foot,1.49f),Is.EqualTo(result));
    }

    [Test]
    public void ChitinSharesAHealthPoolButOnlyTheEyeVolumeDoublesDirectHits()
    {
        var actor=new GameObject("Hunt fixture");
        var pilot=new GameObject("Operator");
        try
        {
            actor.transform.position=new Vector3(196,20.05f,-117);
            var prefab=Resources.Load<GameObject>("Station/Cinder");
            var skin=Object.Instantiate(prefab,actor.transform,false).GetComponent<CinderRig>();
            actor.AddComponent<SteeringMovementAgent>();
            var ai=actor.AddComponent<EnemyAI>();
            ai.enabled=false;
            Assert.Throws<InvalidOperationException>(()=>ai.AttachCinder(skin));
            ai.Initialize(EnemyType.Cinder,pilot.AddComponent<PlayerController>(),null);
            ai.AttachCinder(skin);
            Assert.Throws<InvalidOperationException>(()=>ai.AttachCinder(skin));
            Assert.That(ai.RoleLabel,Is.EqualTo("熔甲虫"));
            Assert.That(ai.MainHitVolume.transform,Is.EqualTo(skin.Thorax));
            Assert.That(ai.MainHitVolume.direction,Is.EqualTo(2));
            Assert.That(ai.WeakPointForProbe.transform,Is.EqualTo(skin.Head));
            Assert.That(ai.GetComponentsInChildren<Collider>().Length,Is.EqualTo(2));
            Assert.That(ai.CarapaceDamage(9,ai.MainHitVolume),Is.EqualTo(9));
            Assert.That(ai.CarapaceDamage(9,ai.WeakPointForProbe),Is.EqualTo(18));
            Assert.That(ai.CarapaceDamage(9,pilot.AddComponent<SphereCollider>()),Is.EqualTo(9));
            Assert.That(ai.CarapaceDamage(9,null),Is.EqualTo(9));
            var floor=EnemyAI.CinderFloor(actor.transform.position);
            Assert.That(Vector3.Distance(skin.transform.position,floor),Is.LessThan(.0001f));
            skin.Advance(1f/60);
            Physics.SyncTransforms();
            Vector3 before=ai.EyeCluster;
            skin.Windup(1);
            skin.Advance(1f/60);
            Physics.SyncTransforms();
            Assert.That(Vector3.Distance(before,ai.EyeCluster), Is.GreaterThan(.018f));
            Assert.That(Vector3.Distance(skin.Head.TransformPoint(ai.WeakPointForProbe.center),ai.EyeCluster),
                Is.LessThan(.0001f));
            Assert.That(ai.BodyPoint,Is.EqualTo(skin.Thorax.position));
        }
        finally
        {
            Object.DestroyImmediate(actor);
            Object.DestroyImmediate(pilot);
            Physics.SyncTransforms();
        }
    }

    [TestCase("forge","Crucible",true)]
    [TestCase("forge","Furnace aisle",true)]
    [TestCase("forge","Runner",false)]
    [TestCase("mare","Watch_Pier",true)]
    [TestCase("mare","Crucible",false)]
    [TestCase("tidal","Watch_Pier",false)]
    [TestCase("helios","Crucible",false)]
    public void PatrolChangesOnlyNamedLightSlots(string map,string post,bool insect)
    {
        Assert.That(ArenaWildlife.Patrol(map,post,EnemyType.Scout),
            Is.EqualTo(insect?EnemyType.Cinder:EnemyType.Scout));
        Assert.That(ArenaWildlife.Patrol(map,post,EnemyType.Guardian),Is.EqualTo(EnemyType.Guardian));
        Assert.That(ArenaWildlife.Patrol(map,post,EnemyType.Cinder),Is.EqualTo(EnemyType.Cinder));
    }

    [TestCase("forge",4,2)]
    [TestCase("mare",4,2)]
    [TestCase("helios",3,1)]
    [TestCase("tidal",3,1)]
    public void ReinforcementAnimalsLeaveTheOpeningRoomAndFirstWaveClear(string map,int waves,int zones)
    {
        int count=0;
        for(int wave=1;wave<=ArenaRules.Waves;wave++)
        {
            int inWave=0;
            for(int p=ArenaRules.Squads(wave);p>=0;p--)
                if(ArenaWildlife.Accompanies(map,ArenaMode.Survival,wave,0,p))
                {
                    Assert.That(p,Is.Positive);
                    Assert.That(wave,Is.GreaterThan(1));
                    inWave++;
                }
            Assert.That(inWave,Is.LessThanOrEqualTo(1));
            count+=inWave;
        }
        Assert.That(count,Is.EqualTo(waves));
        count=0;
        for(int z=0;z<ArenaRules.Areas;z++)
        for(int p=z==0?1:2;p>=0;p--)
        {
            Assert.That(ArenaWildlife.Accompanies(map,ArenaMode.Sweep,0,z,p),Is.False);
            if(!ArenaWildlife.Accompanies(map,ArenaMode.Control,0,z,p))continue;
            Assert.That(z,Is.Positive);
            Assert.That(p,Is.Positive);
            count++;
        }
        Assert.That(count,Is.EqualTo(zones));
    }

    [Test]
    public void ExposedControlExitsRetainAnExtraSecondOfApproach()
    {
        foreach(string id in new[]{"forge","mare","helios","tidal"})
        {
            Assert.That(ArenaWildlife.NextArrival(id,false,0),Is.EqualTo(2.8f));
            Assert.That(ArenaWildlife.NextArrival(id,true,0),Is.EqualTo(4.25f));
            for(int z=1;z<=2;z++)
                Assert.That(ArenaWildlife.NextArrival(id,true,z),
                    Is.EqualTo((id=="forge" || (id=="helios" && z==2))?5.78f:4.25f));
        }
    }

    [TestCase("ToeL",.260f)]
    [TestCase("ToeR",.289f)]
    [TestCase("Rattle",.640f)]
    [TestCase("Bite",.325f)]
    [TestCase("Fall",1.130f)]
    public void SpatialCueIsMonoWithTheDesignedDuration(string id,float duration)
    {
        var clip=Resources.Load<AudioClip>("Audio/Cinder"+id);
        Assert.That(clip,Is.Not.Null);
        Assert.That(clip.channels,Is.EqualTo(1));
        Assert.That(clip.frequency,Is.EqualTo(48000));
        Assert.That(clip.length,Is.EqualTo(duration).Within(.012f));
        if(id=="Rattle")Assert.That(clip.length,Is.LessThanOrEqualTo(SentinelTuning.For(EnemyType.Cinder).WindupSeconds));
    }
}
