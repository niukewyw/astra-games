using NUnit.Framework;
using UnityEngine;

public sealed class PrismWristTests
{
    private PrismRig rig;
    private PrismWrist wrist;
    private WeaponProfile profile;

    private void Spawn(string name)
    {
        profile=Resources.Load<WeaponProfile>("Station/"+name+"Spec");
        var owner=new GameObject("W-8 assembly verification");
        rig=owner.AddComponent<PrismRig>();
        rig.OpenForProbe(profile);
        wrist=rig.Wrist;
        Assert.That(wrist,Is.Not.Null);
    }

    private Transform Part(string name)
    {
        foreach (var node in rig.GetComponentsInChildren<Transform>(true))
            if (node.name==name) return node;
        Assert.Fail("No wrist marker "+name);
        return null;
    }

    [TearDown]
    public void TearDown()
    {
        if (!rig) return;
        rig.CloseForProbe();
        Object.DestroyImmediate(rig.gameObject);
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void W8IsRegisteredToTheCuffInHipSprintAndSightViews(string name)
    {
        Spawn(name);
        var forearm=Part("L_Forearm");
        var palm=Part("L_Hand");
        var frame=wrist.transform;
        Assert.That(frame.parent,Is.SameAs(forearm));
        Assert.That(Vector3.Distance(frame.position,palm.position-frame.forward*.062f+frame.up*.05342f),
            Is.LessThan(.0001f));
        Assert.That(Vector3.Dot((palm.position-forearm.position).normalized,frame.forward),Is.GreaterThan(.999f));
        Assert.That(Vector3.Distance(Part("Zero").position,frame.position),Is.LessThan(.0001f));
        Assert.That(Vector3.Distance(Part("Across").position,frame.position+frame.right*.05f),Is.LessThan(.0001f));
        Assert.That(frame.GetComponentsInChildren<Collider>(true).Length,Is.Zero);
        foreach (var renderer in frame.GetComponentsInChildren<MeshRenderer>(true))
            Assert.That(renderer.gameObject.layer,Is.EqualTo(PrismRig.Layer));
        wrist.Set(.1f,10f,7.9f,false);
        CheckProjection(profile.hipPosition,Vector3.zero,78f);
        CheckProjection(profile.aimPosition,Vector3.zero,53f);
        CheckProjection(profile.hipPosition+new Vector3(-.025f,-.036f,.026f),new Vector3(9,-17,11),78f);
    }

    private void CheckProjection(Vector3 position,Vector3 euler,float verticalFov)
    {
        rig.transform.SetPositionAndRotation(position,Quaternion.Euler(euler));
        var v=wrist.transform.position;
        float halfHeight=v.z*Mathf.Tan(verticalFov*.5f*Mathf.Deg2Rad);
        float normalizedY=.5f+v.y/(2f*halfHeight);
        Assert.That(v.z,Is.GreaterThan(.30f),"Cuff inside near clipping zone");
        Assert.That(normalizedY,Is.InRange(.02f,.3f),"Cuff should stay below the reticle and in view");
        Assert.That(Mathf.Abs(v.x/halfHeight),Is.LessThan(1f));
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void FullPulseNeverTakesOverTheReloadOrTriggerHand(string name)
    {
        Spawn(name);
        var nodes=new[] {Part("SupportHand"),Part("L_Forearm"),Part("L_Hand"),Part("L_Thumb3"),
            Part("L_Index3"),Part("R_Index2"),rig.Magazine,rig.Muzzle};
        var lens=Part("Diaphragm");
        var left=Part("VaneL");
        foreach (float phase in new[] {0f,.04f,.12f,.30f,.52f,.79f,.94f})
        {
            rig.SeekForProbe(.27f,phase);
            wrist.Set(10f,10f,0f,false);
            var snapshot=System.Array.ConvertAll(nodes,n=>new Pose(n.position,n.rotation));
            var start=lens.position;
            var original=left.localRotation;
            wrist.Set(.11f,10f,7.89f,false);
            Assert.That(wrist.Opening,Is.GreaterThan(.99f));
            Assert.That(Vector3.Distance(start,lens.position),Is.EqualTo(.0054f).Within(.00005f));
            Assert.That(Quaternion.Angle(original,left.localRotation),Is.EqualTo(48f).Within(.1f));
            wrist.Set(.40f,10f,7.6f,false);
            Assert.That(wrist.Extension,Is.Zero);
            Assert.That(wrist.Opening,Is.GreaterThan(.99f));
            wrist.Set(1f,10f,7f,false);
            Assert.That(wrist.Opening,Is.Zero);
            Assert.That(Vector3.Distance(start,lens.position),Is.LessThan(.00001f));
            for (int i=0;i<nodes.Length;i++)
            {
                Assert.That(Vector3.Distance(snapshot[i].position,nodes[i].position),Is.LessThan(.00001f),nodes[i].name);
                Assert.That(Mathf.Abs(Quaternion.Dot(snapshot[i].rotation,nodes[i].rotation)),Is.GreaterThan(.99999f),nodes[i].name);
            }
        }
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void DeviceHandshakeAndRestoredCooldownRemainDistinctFromDischarge(string name)
    {
        Spawn(name);
        var icon=Part("Link_Mesh").GetComponent<MeshRenderer>();
        var wave=Part("Wave_Mesh").GetComponent<MeshRenderer>();
        wrist.Set(10f,10f,4.3f,false);
        Assert.That(wrist.Cells,Is.EqualTo(3));
        Assert.That(wrist.Opening,Is.Zero);
        wrist.Set(10f,.13f,4.1f,false);
        Assert.That(wrist.Linking,Is.True);
        Assert.That(icon.forceRenderingOff,Is.False);
        Assert.That(wave.forceRenderingOff,Is.True);
        wrist.Set(.11f,.15f,7.89f,false);
        Assert.That(wrist.Linking,Is.False);
        Assert.That(wrist.Cells,Is.Zero);
        Assert.That(wrist.Opening,Is.GreaterThan(.99f));
        wrist.Set(.11f,.15f,7.89f,true);
        Assert.That(wrist.Opening,Is.EqualTo(.56f).Within(.001f));
        wrist.Set(9f,8f,0f,false);
        Assert.That(wrist.Cells,Is.EqualTo(8));
        Assert.That(wave.forceRenderingOff,Is.False);
        Assert.That(icon.forceRenderingOff,Is.True);
    }
}
