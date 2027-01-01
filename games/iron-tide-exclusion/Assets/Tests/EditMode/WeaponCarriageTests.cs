using NUnit.Framework;
using UnityEngine;

public sealed class WeaponCarriageTests
{
    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    public void LandingDipsOnceAndSettles(int fps)
    {
        var c=new WeaponCarriage();
        float dt=1f/fps;
        for(int i=0;i<fps/2;i++)c.Advance(0,-7f,0,false,dt);
        Assert.That(c.Lift,Is.GreaterThan(.01f));
        float low=0;
        int turns=0;
        bool pastLow=false;
        for(int i=0;i<fps;i++)
        {
            float previous=c.Lift;
            c.Advance(0,0,0,true,dt);
            low=Mathf.Min(low,c.Lift);
            if(c.Lift>previous+.0001f && !pastLow){pastLow=true; turns++;}
            if(c.Lift<previous-.0001f && pastLow){pastLow=false; turns++;}
        }
        Assert.That(low,Is.InRange(-.031f,-.013f));
        Assert.That(turns,Is.EqualTo(1));
        Assert.That(c.Lift,Is.EqualTo(0).Within(.0001f));
    }

    [Test]
    public void SightHasNoCarriageTranslationOrRotation()
    {
        var c=new WeaponCarriage();
        for(int i=0;i<30;i++)c.Advance(1f,-6f,4f,false,1f/60);
        Assert.That(c.Compression,Is.GreaterThan(.993f));
        c.Offset(0,1,-1,out var position,out var angle);
        Assert.That(position,Is.EqualTo(Vector3.zero));
        Assert.That(angle,Is.EqualTo(Vector3.zero));
        float hold=c.Compression;
        c.Advance(0f,0f,0f,true,0);
        Assert.That(c.Compression,Is.EqualTo(hold));
        for(int i=0;i<60;i++)c.Advance(0,0,0,true,1f/60);
        Assert.That(c.Compression,Is.LessThan(.0001f));
    }

    [Test]
    public void SweepIgnoresTriggersAndPlayerButFindsNarrowBarrelObstructions()
    {
        Vector3 start=new Vector3(126,105,155);
        Vector3 tip=new Vector3(.18f,-.198f,.84f);
        var block=new GameObject("Catch");
        try
        {
            var box=block.AddComponent<BoxCollider>();
            box.size=new Vector3(.081f,.19f,.085f);
            block.transform.position=start+tip*.76f;
            Physics.SyncTransforms();
            float Sweep()=>WeaponCarriage.Clearance(start,Quaternion.identity,tip);
            block.layer=RuntimeNavMeshBuilder.GeometryLayer;
            Assert.That(Sweep(),Is.InRange(.31f,.88f));
            box.isTrigger=true;
            Assert.That(Sweep(),Is.Zero);
            box.isTrigger=false;
            block.layer=9;
            Assert.That(Sweep(),Is.Zero);
        }
        finally{Object.DestroyImmediate(block);}
    }
}
