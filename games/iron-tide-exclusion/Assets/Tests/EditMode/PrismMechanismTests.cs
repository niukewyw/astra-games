using NUnit.Framework;
using UnityEngine;

/// <summary>Exercises the released prefabs and their manual AnimationClipPlayable graph.</summary>
public sealed class PrismMechanismTests
{
    private PrismRig rig, reference;
    private WeaponProfile profile;

    [Test]
    public void ChargeMovesBothRailsInMetresAndMirrorsLightWithoutMovingTheSight()
    {
        rig=Spawn("Magnet");
        var suit=new GameObject("Operator display");
        try
        {
            var field=new OperatorBody.CastSet(suit.transform,rig);
            field.External(true);
            Vector3 Position(Transform node)=>rig.transform.InverseTransformPoint(node.position);
            var left=Part(rig,"CapacitorL");
            var right=Part(rig,"CapacitorR");
            var halo=Part(rig,"ChargeHalo_Mesh");
            var charge=field.Socket(halo).GetComponent<Renderer>();
            Assert.That(field.Socket(halo),Is.Not.SameAs(halo));
            var sight=Part(rig,"Sight");
            var zero=Position(sight);
            var l=Position(left);
            var r=Position(right);
            var block=new MaterialPropertyBlock();
            foreach(float power in new[]{0f,.5f,1f,.35f,0f})
            {
                rig.ChargeForProbe(power);
                field.Present(rig.transform,rig.transform.rotation,0,0,0);
                var slide=Vector3.forward*(.032f*Mathf.SmoothStep(0,1,power));
                Assert.That(Vector3.Distance(Position(left),l+slide),Is.LessThan(.00001f));
                Assert.That(Vector3.Distance(Position(right),r+slide),Is.LessThan(.00001f));
                Assert.That(Vector3.Distance(Position(sight),zero),Is.LessThan(.00001f));
                foreach(var node in new[]{left,right})
                {
                    var copy=field.Socket(node);
                    Assert.That(copy,Is.Not.SameAs(node));
                    Assert.That(Vector3.Distance(copy.localPosition,node.localPosition),Is.LessThan(.00001f));
                }
                charge.GetPropertyBlock(block);
                Assert.That(block.GetColor("_EmissionColor").g,Is.EqualTo(Mathf.Lerp(1.4f,5.6f,power)).Within(.001f));
                Assert.That(charge.sharedMaterial,Is.SameAs(halo.GetComponent<Renderer>().sharedMaterial));
            }
        }
        finally{Object.DestroyImmediate(suit);}
    }
    private PrismRig Spawn(string model)
    {
        profile=Resources.Load<WeaponProfile>("Station/"+model+"Spec");
        Assert.That(profile && profile.IsValid,Is.True);
        var owner=new GameObject("Weapon continuity "+model);
        owner.transform.SetPositionAndRotation(new Vector3(-1f,1.3f,.52f),Quaternion.Euler(-11f,32f,-28f));
        var view=owner.AddComponent<PrismRig>();
        view.OpenForProbe(profile);
        Assert.That(view.GetComponentInChildren<PrismActuator>().Ready,Is.True);
        return view;
    }

    private static void Release(PrismRig view)
    {
        if (!view) return;
        view.CloseForProbe();
        Object.DestroyImmediate(view.gameObject);
    }

    [TearDown]
    public void TearDown()
    {
        Release(rig);
        Release(reference);
    }

    private static Transform Part(PrismRig root,string name)
    {
        foreach (var node in root.GetComponentsInChildren<Transform>(true))
            if (node.name==name) return node;
        Assert.Fail("Missing "+name);
        return null;
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    public void ReloadDuringPumpPreservesWristContactAndLimitsFrameTravel(int fps)
    {
        rig=Spawn("Caldera");
        reference=Spawn("Caldera");
        var pump=Part(rig,"Pump");
        var wrist=Part(rig,"SupportHand");
        var rest=pump.position;
        var baseWrist=Part(reference,"SupportHand");
        float peakSpeed=0f;
        float maxDrift=0f;
        foreach (float delay in new[] {.15f,.19f,.23f,.27f,.31f,.36f,.42f})
        {
            rig.SeekForProbe(delay,0f);
            var prevPump=pump.position;
            var prevHand=wrist.position;
            if (delay==.27f) Assert.That(Vector3.Distance(prevPump,rest),Is.EqualTo(.044f).Within(.0001f));
            for (int frame=1;frame<=Mathf.CeilToInt(.081f*profile.reloadSeconds*fps);frame++)
            {
                float time=(float)frame/fps;
                float phase=time/profile.reloadSeconds;
                rig.SeekForProbe(delay+time,phase);
                reference.SeekForProbe(10f,phase);
                var carry=pump.position-rest;
                var actual=wrist.position-baseWrist.position;
                maxDrift=Mathf.Max(maxDrift,Vector3.Distance(carry,actual));
                peakSpeed=Mathf.Max(peakSpeed,Vector3.Distance(pump.position,prevPump)*fps);
                // This includes the authored hand release on top of the pump stroke.
                Assert.That(Vector3.Distance(wrist.position,prevHand)*fps,Is.LessThan(1.10f));
                prevPump=pump.position;
                prevHand=wrist.position;
                rig.SeekForProbe(delay+time,phase);
                Assert.That(Vector3.Distance(prevHand,wrist.position),Is.LessThan(.00001f));
            }
            Assert.That(Vector3.Distance(pump.position,rest),Is.LessThan(.00001f));
        }
        Assert.That(peakSpeed,Is.LessThan(.75f),"Pump speed in metres per second");
        Assert.That(maxDrift,Is.LessThan(.0001f),"Wrist and pump separation");
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void UnequipAndReturnClearsInterruptedReloadTriggerAndBolt(string model)
    {
        rig=Spawn(model);
        var nodes=new[] {rig.Magazine,Part(rig,"SupportHand"),Part(rig,"Trigger"),Part(rig,"L_Index3"),
            Part(rig,"R_Index2"),Part(rig,"R_Index3"),Part(rig,"Bolt")};
        var initial=System.Array.ConvertAll(nodes,n=>new Pose(n.position,n.rotation));
        foreach (var sample in new[] {(.03f,0f),(.27f,0f),(.77f,.46f),(1.22f,.81f)})
        {
            rig.SeekForProbe(sample.Item1,sample.Item2);
            if (sample.Item1==.03f)
                Assert.That(Quaternion.Angle(initial[2].rotation,nodes[2].rotation),Is.GreaterThan(12f));
            if (sample.Item2==.46f)
                Assert.That(Vector3.Distance(initial[0].position,nodes[0].position),Is.GreaterThan(.18f));
            rig.gameObject.SetActive(false);
            rig.gameObject.SetActive(true);
            rig.EquipForProbe();
            for (int i=0;i<nodes.Length;i++)
            {
                Assert.That(Vector3.Distance(nodes[i].position,initial[i].position),Is.LessThan(.0001f),nodes[i].name);
                Assert.That(Mathf.Abs(Quaternion.Dot(nodes[i].rotation,initial[i].rotation)),
                    Is.GreaterThan(.999999f),nodes[i].name);
            }
        }
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void EmptyFeedHoldsOpenUntilTheNewMagazineSeats(string model)
    {
        rig=Spawn(model);
        var bolt=Part(rig,"Bolt");
        var rest=bolt.position;
        rig.SeekForProbe(.15f,0f,false);
        Assert.That(Vector3.Distance(bolt.position,rest),Is.LessThan(.00001f));
        rig.SeekForProbe(.15f,0f,true);
        Assert.That(Vector3.Distance(bolt.position,rest),Is.EqualTo(.036f).Within(.0001f));
        rig.EquipForProbe(true);
        Assert.That(Vector3.Distance(bolt.position,rest),Is.EqualTo(.036f).Within(.0001f));
        rig.SeekForProbe(1f,.65f,true);
        Assert.That(Vector3.Distance(bolt.position,rest),Is.EqualTo(.036f).Within(.0001f));
        rig.SeekForProbe(1.5f,.81f,true);
        Assert.That(Vector3.Distance(bolt.position,rest),Is.EqualTo(.042f).Within(.0001f));
        rig.SeekForProbe(1.6f,.88f,true);
        Assert.That(Vector3.Distance(bolt.position,rest),Is.LessThan(.00001f));
        rig.SeekForProbe(1.9f,0f,false);
        Assert.That(Vector3.Distance(bolt.position,rest),Is.LessThan(.00001f));
    }
}
