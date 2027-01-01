using NUnit.Framework;
using UnityEngine;

public sealed class PrismInspectionTests
{
    [TestCase("PrismV2",false)]
    [TestCase("Caldera",false)]
    [TestCase("Magnet",false)]
    [TestCase("PrismV2",true)]
    [TestCase("Caldera",true)]
    [TestCase("Magnet",true)]
    public void ServicePoseUsesTheSkinnedHandWithoutMovingASeatedMagazineOrEmptyBolt(string model,bool reduced)
    {
        var profile=Resources.Load<WeaponProfile>("Station/"+model+"Spec");
        var rig=new GameObject("Service contact "+model).AddComponent<PrismRig>();
        try
        {
            rig.OpenForProbe(profile);
            var nodes=rig.GetComponentsInChildren<Transform>(true);
            Transform Part(string key) => System.Array.Find(nodes,t=>t.name==key);
            var bolt=Part("Bolt");
            var finger=Part("R_Index2");
            var trigger=Part("Trigger");
            rig.EquipForProbe(true);
            var handHome=rig.LeftHand.position;
            var support=rig.RightHand.position;
            var tab=trigger.localRotation;
            var index=finger.localRotation;
            var feed=rig.Magazine.position;
            var lockRot=rig.Magazine.localRotation;
            var open=bolt.localPosition;
            var driver=new PrismInspection();
            var previous=handHome;
            float maxTravel=0,maxSpeed=0,maxTurn=0,maxIndex=0;
            const int n=240;
            float dt=(profile.Heavy?1.66f:1.42f)/n;
            for(int i=0;i<=n;i++)
            {
                float t=(float)i/n;
                var pose=driver.Advance(true,profile.Heavy,t,reduced,dt,false,false,false,0);
                rig.SampleGrip(1f,0f,true,pose);
                var hand=rig.LeftHand.position;
                maxTravel=Mathf.Max(maxTravel,Vector3.Distance(hand,handHome));
                maxSpeed=Mathf.Max(maxSpeed,Vector3.Distance(previous,hand)/dt);
                maxTurn=Mathf.Max(maxTurn,Quaternion.Angle(Quaternion.identity,Quaternion.Euler(pose.Angles))*pose.Weight);
                maxIndex=Mathf.Max(maxIndex,Quaternion.Angle(index,finger.localRotation));
                Assert.That(Vector3.Distance(feed,rig.Magazine.position),Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(lockRot,rig.Magazine.localRotation),Is.LessThan(.1f));
                Assert.That(Vector3.Distance(open,bolt.localPosition),Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(support,rig.RightHand.position),Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(tab,trigger.localRotation),Is.LessThan(.1f));
                Assert.That(pose.Grip,Is.InRange(0f,profile.Heavy?.289f:.296f));
                previous=hand;
            }
            Assert.That(Vector3.Distance(previous,handHome),Is.LessThan(.0001f));
            Assert.That(maxTravel,Is.GreaterThan(profile.Heavy?.15f:.055f));
            Assert.That(maxIndex,Is.InRange(3f,7f));
            Assert.That(maxTurn,reduced?Is.InRange(26f,47f):Is.InRange(53f,74f));
            Assert.That(maxSpeed,Is.LessThan(3.8f));
        }
        finally
        {
            rig.CloseForProbe();
            Object.DestroyImmediate(rig.gameObject);
        }
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    public void AllInterruptionsAreBoundedAndCannotReintroduceTheServiceTimer(int hz)
    {
        float step=1f/hz;
        foreach(bool heavy in new[]{true,false})
        foreach(float t in new[]{.09f,.28f,.49f,.63f,.83f,.96f})
        foreach(int action in new[]{0,1,2,3})
        {
            var driver=new PrismInspection();
            var start=driver.Advance(true,heavy,t,false,step,false,false,false,0f);
            var previous=start;
            for(int i=1;i<=Mathf.CeilToInt(.53f*hz);i++)
            {
                float phase=action==2?i*step/(heavy?1.86f:1.15f):0f;
                var pose=driver.Advance(false,heavy,0,false,step,action==0 && i==1,action==2,action==1,phase);
                Assert.That(pose.Weight,Is.LessThanOrEqualTo(previous.Weight+.0001f));
                if(action==0 || i*step>.124f)
                    Assert.That(pose.Weight,Is.Zero);
                if(action==1 && i*step>.094f)
                    Assert.That(pose.Weight,Is.Zero);
                if(action==2 && phase<start.Grip) Assert.That(pose.Grip,Is.EqualTo(start.Grip).Within(.0001f));
                if((action!=2 || phase>=start.Grip) && i*step>.14f) Assert.That(pose.Grip,Is.Zero);
                previous=pose;
            }
        }
    }
}
