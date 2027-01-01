using NUnit.Framework;
using UnityEngine;

public sealed class MantleTerrainWarningTests
{
    private const int DeckLayer=RuntimeNavMeshBuilder.GeometryLayer;
    private readonly Vector3 origin=new Vector3(138,214,-327);
    private GameObject root;
    private MantlePressure pressure;
    private MantleSector field;

    [SetUp]
    public void Setup()
    {
        root=new GameObject("Mantle surface fixture");
        pressure=new MantlePressure();
        field=new MantleSector(Trace,Blocked);
    }

    [TearDown]
    public void Cleanup()
    {
        Object.DestroyImmediate(root);
        Physics.SyncTransforms();
    }

    private BoxCollider Box(Vector3 center,Vector3 size,int layer=DeckLayer,float pitch=0)
    {
        var item=new GameObject("Deck test block") {layer=layer};
        item.transform.SetParent(root.transform,false);
        item.transform.SetPositionAndRotation(origin+center,Quaternion.Euler(pitch,0,0));
        var box=item.AddComponent<BoxCollider>();
        box.size=size;
        return box;
    }

    private bool Blocked(Vector3 a,Vector3 b)=>pressure.Segment(a,b)<1;

    private float Trace(Vector3 direction,out Vector3 end,Vector3[] floor,int offset,out int count)=>
        pressure.Trace(origin,direction,EnemyAI.MantleRange,out end,floor,offset,out count);

    private void Lock()
    {
        Physics.SyncTransforms();
        Assert.IsTrue(field.Lock(origin,Vector3.forward,0));
    }

    [TestCase(-2.2f)]
    [TestCase(2.2f)]
    public void SlopedDeckUnderEquipmentKeepsItsTrueSurface(float pitch)
    {
        var tilt=Quaternion.Euler(pitch,0,0);
        Box(tilt*Vector3.down*.125f,new Vector3(10,.25f,17),DeckLayer,pitch);
        Box(new Vector3(0,1.60f,4),new Vector3(10,.36f,9));
        Lock();
        int mid=MantleSector.Rays/2;
        Assert.AreEqual(EnemyAI.MantleRange,field.Reach(mid),.001f);
        Assert.IsTrue(field.Locate(mid,5f,out var foot));
        Assert.AreEqual(origin.y-5f*Mathf.Tan(pitch*Mathf.Deg2Rad),foot.y,.001f);
        Assert.IsTrue(field.Joined(origin,foot-Vector3.right*.14f,foot+Vector3.right*.14f));
        var wave=new MantleWave(field);
        wave.Build(new MantleBeat(true,.68f,-1,false),Vector3.zero,false);
        Assert.Greater(wave.GroundVertices,0);
        float error=0;
        for(int i=0;i<wave.GroundVertices;i++)
        {
            var p=wave.Points[i];
            error=Mathf.Max(error,Mathf.Abs(p.y-.035f+p.z*Mathf.Tan(pitch*Mathf.Deg2Rad)));
        }
        Assert.Less(error,.002f);
    }

    [Test]
    public void AThinDoorBetweenTwoOpenRaysBreaksTheirArcButATriggerDoesNot()
    {
        Box(Vector3.down*.1f,new Vector3(11,.2f,16));
        // The post sits between the central ray and the neighbouring 3° ray.
        // The outer chord is clear, but the line to its midpoint is shadowed.
        var post=Box(new Vector3(.0785f,.38f,3),new Vector3(.046f,.76f,.14f),0);
        Lock();
        int mid=MantleSector.Rays/2;
        Assert.IsTrue(field.Locate(mid,6,out var left));
        Assert.IsTrue(field.Locate(mid+1,6,out var right));
        Assert.IsFalse(field.Joined(origin,left,right));
        post.isTrigger=true;
        Physics.SyncTransforms();
        Assert.IsTrue(field.Joined(origin,left,right));
        post.isTrigger=false;
        post.transform.position=origin+new Vector3(0,.38f,3);
        Physics.SyncTransforms();
        field.Refresh(.125f);
        Assert.That(field.Reach(mid),Is.InRange(2.8f,3f));
        Assert.IsFalse(field.Locate(mid,3.2f,out _));
    }

    [Test]
    public void AShallowCrestOccludesTheChordButNotThePressureWave()
    {
        float slope=4f;
        float rise=1.5f*Mathf.Tan(slope*Mathf.Deg2Rad);
        float length=3.02f/Mathf.Cos(slope*Mathf.Deg2Rad);
        for(int i=0;i<2;i++)
        {
            float pitch=i==0?-slope:slope;
            var center=new Vector3(0,rise,1.5f+i*3f);
            Box(center+Quaternion.Euler(pitch,0,0)*Vector3.down*.10f,
                new Vector3(10,.2f,length),DeckLayer,pitch);
        }
        Lock();
        var mid=origin+Vector3.forward*5.7f;
        Assert.IsTrue(EnemyAI.MantleFloor(mid,out var at));
        Assert.IsTrue(Blocked(origin,at));
        Assert.IsTrue(field.Joined(origin,at-Vector3.right*.15f,at+Vector3.right*.15f));
    }

    [Test]
    public void SideDecksDoNotBridgeATrenchOrUseTheFloorBelow()
    {
        Box(new Vector3(0,-.1f,.85f),new Vector3(10,.2f,3.7f));
        Box(new Vector3(0,-.1f,5.7f),new Vector3(10,.2f,4.6f));
        for(int side=-1;side<=1;side+=2)
            Box(new Vector3(.25f*side,-.1f,3),new Vector3(.23f,.2f,1.4f));
        Box(new Vector3(0,-2f,3),new Vector3(10,.3f,10));
        Box(new Vector3(0,2.2f,3),new Vector3(10,.3f,10));
        Lock();
        int mid=MantleSector.Rays/2;
        Assert.That(field.Reach(mid),Is.InRange(2.4f,2.71f));
        Assert.IsFalse(field.Locate(mid,3.1f,out _));
        var center=origin+Vector3.forward*3.1f;
        Assert.IsTrue(EnemyAI.MantleFloor(center+Vector3.right*.18f,out var right));
        Assert.IsTrue(EnemyAI.MantleFloor(center-Vector3.right*.18f,out var left));
        Assert.IsFalse(EnemyAI.MantleFloor(center,out _));
        Assert.IsFalse(field.Joined(origin,left,right));
    }

    [Test]
    public void AStepCannotDrawAVerticalCurtainAcrossTwoLevels()
    {
        Box(new Vector3(-1,-.1f,3),new Vector3(2,.2f,9));
        Box(new Vector3(1,.15f,3),new Vector3(2,.2f,9));
        Physics.SyncTransforms();
        var center=origin+Vector3.forward*4;
        Assert.IsTrue(EnemyAI.MantleFloor(center-Vector3.right*.065f,out var left));
        Assert.IsTrue(EnemyAI.MantleFloor(center+Vector3.right*.065f,out var right));
        Assert.IsFalse(field.Joined(origin,left,right));
    }
}
