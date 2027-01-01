using NUnit.Framework;
using UnityEngine;

public sealed class HoistPoseTests
{
    private GameObject owner;
    private Transform root, model;
    private HoistPose pose;
    private const float Dt=1f/60f;
    private Vector3 Target => root.TransformPoint(new Vector3(1f,-1.4f,8f));

    [SetUp]
    public void SetUp()
    {
        var prefab=Resources.Load<GameObject>("Station/SentryHoist");
        Assert.That(prefab,Is.Not.Null,"Run station bake before inspecting the Hoist rig.");
        owner=new GameObject("H41 motion verification");
        root=owner.transform;
        root.SetPositionAndRotation(new Vector3(2f,1.10f,-3f),Quaternion.Euler(0f,-41f,0f));
        model=Object.Instantiate(prefab,root,false).transform;
        pose=owner.AddComponent<HoistPose>();
        pose.Bind(model);
    }

    [TearDown]
    public void TearDown()
    {
        if (owner) Object.DestroyImmediate(owner);
    }

    private Transform Part(string name)
    {
        foreach (var child in model.GetComponentsInChildren<Transform>(true))
            if (child.name==name) return child;
        Assert.Fail("Missing "+name);
        return null;
    }

    private static float Emission(MeshRenderer part)
    {
        var block=new MaterialPropertyBlock();
        part.GetPropertyBlock(block);
        return block.GetColor("_EmissionColor").r;
    }

    private void CheckWeak(Transform part,bool hidden,bool active)
    {
        var faces=part.GetComponentsInChildren<MeshRenderer>(true);
        Assert.That(faces.Length,Is.EqualTo(3));
        foreach (var face in faces)
        {
            Assert.That(face.forceRenderingOff,Is.EqualTo(hidden),face.name);
            if (!hidden) Assert.That(Emission(face)>1f,Is.EqualTo(active),face.name);
        }
        Assert.That(part.gameObject.activeInHierarchy,Is.True);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void BothSideOrdersExposeTheCoreAndHideEveryLodWithoutOwningPhysics(int first)
    {
        var target=pose.WeakCore.gameObject.AddComponent<SphereCollider>();
        target.isTrigger=true;
        CheckWeak(pose.WeakL,false,true);
        CheckWeak(pose.WeakR,false,true);
        CheckWeak(pose.WeakCore,false,false);
        pose.TickForProbe(Dt,Target,broken:first);
        CheckWeak(pose.WeakL,first==1,true);
        CheckWeak(pose.WeakR,first==2,true);
        CheckWeak(pose.WeakCore,false,false);
        Assert.That(pose.CoreExposed,Is.False);
        pose.TickForProbe(Dt,Target,broken:3);
        CheckWeak(pose.WeakL,true,false);
        CheckWeak(pose.WeakR,true,false);
        CheckWeak(pose.WeakCore,false,true);
        Assert.That(pose.CoreExposed,Is.True);
        pose.TickForProbe(Dt,Target,broken:7);
        CheckWeak(pose.WeakCore,true,false);
        Assert.That(target.enabled,Is.True);
        Assert.That(pose.CoreExposed,Is.False);
        pose.Bind(model);
        CheckWeak(pose.WeakL,false,true);
        CheckWeak(pose.WeakR,false,true);
        CheckWeak(pose.WeakCore,false,false);
    }

    [Test]
    public void BayonetLockTurnsTheThreeRenderedCollarsWhileLeavingTheShotSocketInPlace()
    {
        var core=pose.WeakCore;
        var hub=core.localPosition;
        var frame=core.localRotation;
        var vent=Part("VentCore");
        var ventHome=vent.localPosition;
        var rings=core.GetComponentsInChildren<MeshRenderer>(true);
        Assert.That(rings.Length,Is.EqualTo(3));
        var home=System.Array.ConvertAll(rings,r=>r.transform.localRotation);
        var rest=System.Array.ConvertAll(rings,r=>r.transform.localPosition);
        pose.TickForProbe(Dt,Target,broken:1);
        for(int j=0;j<3;j++) Assert.That(Quaternion.Angle(home[j],rings[j].transform.localRotation),Is.LessThan(.01f));
        for(int i=0;i<32;i++)
        {
            pose.TickForProbe(Dt,Target,broken:3);
            if(i==6) Frozen(0f);
            for(int j=1;j<3;j++)
            {
                Assert.That(Quaternion.Angle(rings[0].transform.localRotation,rings[j].transform.localRotation),Is.LessThan(.01f));
                Assert.That(Vector3.Distance(rings[0].transform.position,rings[j].transform.position),Is.LessThan(.0001f));
            }
            Assert.That(core.localPosition,Is.EqualTo(hub));
            Assert.That(core.localRotation,Is.EqualTo(frame));
            Assert.That(vent.localPosition,Is.EqualTo(ventHome));
        }
        foreach (var part in rings)
            Assert.That(Vector3.Distance(part.transform.position,core.position),Is.EqualTo(.012f).Within(.0001f));
        Assert.That(Quaternion.Angle(home[0],rings[0].transform.localRotation),Is.EqualTo(28f).Within(.03f));
        pose.Bind(model);
        for(int i=0;i<rings.Length;i++)
        {
            Assert.That(rings[i].transform.localPosition,Is.EqualTo(rest[i]));
            Assert.That(Quaternion.Angle(rings[i].transform.localRotation,home[i]),Is.LessThan(.01f));
        }
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(1)]
    public void DischargeMovesOneToolAndLetsItReturn(int gun)
    {
        var socket=gun<0 ? pose.MuzzleL : gun>0 ? pose.MuzzleR : pose.Muzzle;
        var tool=Part(gun<0 ? "ToolL" : gun>0 ? "ToolR" : "Gimbal");
        var start=tool.localPosition;
        var source=root.position;
        var heading=root.rotation;
        Assert.That(root.InverseTransformPoint(socket.position).z,Is.GreaterThan(1.1f));
        for (int i=0;i<32;i++) pose.TickForProbe(Dt,Target,charge:1f);
        var armed=tool.parent.TransformPoint(tool.localPosition);
        var relative=tool.parent.InverseTransformPoint(armed);
        pose.Discharge(gun);
        pose.TickForProbe(Dt,Target,charge:1f);
        Assert.That(Vector3.Distance(tool.position,tool.parent.TransformPoint(relative)),Is.GreaterThan(.061f));
        Assert.That(pose.LeftRecoil>.9f,Is.EqualTo(gun<0));
        Assert.That(pose.CentralRecoil>.9f,Is.EqualTo(gun==0));
        Assert.That(pose.RightRecoil>.9f,Is.EqualTo(gun>0));
        for (int i=0;i<60;i++) pose.TickForProbe(Dt,Target);
        Assert.That(Vector3.Distance(tool.position,tool.parent.TransformPoint(start)),Is.LessThan(.001f));
        Assert.That(root.position,Is.EqualTo(source));
        Assert.That(root.rotation,Is.EqualTo(heading));
    }

    [Test]
    public void FourIndependentRotorsAndStabilizedOpticFreezeAtZeroDelta()
    {
        var rotors=new[] {Part("RotorL"),Part("RotorR"),Part("ImpellerL"),Part("ImpellerR")};
        var original=System.Array.ConvertAll(rotors,o=>o.localRotation);
        var eye=pose.EyeFocus.position;
        for (int i=0;i<8;i++) pose.TickForProbe(Dt,Target,charge:.5f,hit:.65f);
        Assert.That(Vector3.Distance(pose.EyeFocus.position,eye),Is.GreaterThan(.01f));
        for (int i=0;i<rotors.Length;i++)
            Assert.That(Quaternion.Angle(rotors[i].localRotation,original[i]),Is.GreaterThan(50f));
        Frozen(0f);
        Assert.That(pose.Settled,Is.False);
        CheckWeak(pose.WeakL,false,true);
    }

    private void Frozen(float dt)
    {
        var nodes=model.GetComponentsInChildren<Transform>(true);
        var snapshot=System.Array.ConvertAll(nodes,n=>new Pose(n.localPosition,n.localRotation));
        pose.TickForProbe(dt,Vector3.zero,1f,1f,7,1f);
        for (int i=0;i<nodes.Length;i++)
        {
            Assert.That(nodes[i].localPosition,Is.EqualTo(snapshot[i].position),nodes[i].name);
            Assert.That(nodes[i].localRotation,Is.EqualTo(snapshot[i].rotation),nodes[i].name);
        }
    }

    private GameObject Slab(float width=4f,float length=4f,float forward=0f)
    {
        var slab=new GameObject("H41 measured test floor");
        slab.layer=RuntimeNavMeshBuilder.GeometryLayer;
        root.position=new Vector3(-1475.23f,21.1f,737.01f);
        slab.transform.SetPositionAndRotation(root.TransformPoint(0,-1.25f,forward),root.rotation);
        slab.AddComponent<BoxCollider>().size=new Vector3(width,.3f,length);
        Physics.SyncTransforms();
        return slab;
    }

    [Test]
    public void CrashBuildsContactOnlyOnTheFourMeasuredSupportsAndReleasesNativeMesh()
    {
        var floor=Slab();
        try
        {
            pose.TickForProbe(Dt,Target,broken:7,collapse:.70f);
            Assert.That(pose.SupportedPoints,Is.Zero);
            Assert.That(root.Find("H41 ground contact"),Is.Null);
            pose.TickForProbe(Dt,Target,broken:7,collapse:.72f);
            var contacts=root.Find("H41 ground contact");
            Assert.That(contacts,Is.Not.Null);
            var render=contacts.GetComponent<MeshRenderer>();
            var mesh=contacts.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(render.enabled,Is.True);
            Assert.That(render.sharedMaterial,Is.SameAs(Resources.Load<Material>("RuntimeSprites")));
            Assert.That(pose.SupportedPoints,Is.EqualTo(4));
            Assert.That(mesh.triangles.Length,Is.EqualTo(4*16*7*3));
            int first=mesh.colors32[0].a;
            pose.TickForProbe(Dt,Target,broken:7,collapse:.86f);
            Assert.That(mesh.colors32[0].a,Is.LessThan(first));
            pose.TickForProbe(Dt,Target,broken:7,collapse:1f);
            Assert.That(mesh.colors32[0].a,Is.EqualTo(first).Within(1));
            Assert.That(mesh.colors32[64].a,Is.Zero);
            foreach(var v in mesh.vertices)
                Assert.That(contacts.TransformPoint(v).y,Is.EqualTo(20.0034f).Within(.0005f));
            Assert.That(contacts.GetComponentsInChildren<Collider>(true),Is.Empty);
            var block=new MaterialPropertyBlock();
            Part("Hull_Mesh").GetComponent<MeshRenderer>().GetPropertyBlock(block);
            var tint=block.GetColor("_Color");
            Assert.That(tint.r,Is.InRange(.64f,.73f));
            Assert.That(Emission(Part("Eye_Mesh").GetComponent<MeshRenderer>()),Is.Zero);
            pose.Bind(model);
            Assert.That(render.enabled,Is.False);
            Assert.That(pose.SupportedPoints,Is.Zero);
            pose.TickForProbe(Dt,Target,broken:7,collapse:1f);
            Assert.That(contacts.GetComponent<MeshFilter>().sharedMesh,Is.SameAs(mesh));
            Object.DestroyImmediate(owner);
            Assert.That(mesh==null,Is.True,"Released the temporary shadow mesh.");
        }
        finally {Object.DestroyImmediate(floor);}
    }

    [TestCase(false,2)]
    [TestCase(true,0)]
    public void WreckContactSkipsMissingFloorAndTriggers(bool trigger,int expected)
    {
        var floor=Slab(3f,.72f,-.86f);
        try
        {
            floor.GetComponent<BoxCollider>().isTrigger=trigger;
            Physics.SyncTransforms();
            pose.TickForProbe(Dt,Target,broken:7,collapse:1f);
            Assert.That(pose.SupportedPoints,Is.EqualTo(expected));
            var node=root.Find("H41 ground contact");
            Assert.That(node.GetComponent<MeshRenderer>().enabled,Is.EqualTo(expected>0));
            if(expected!=0)
                Assert.That(node.GetComponent<MeshFilter>().sharedMesh.triangles.Length,Is.EqualTo(expected*16*7*3));
        }
        finally {Object.DestroyImmediate(floor);}
    }

    [Test]
    public void CollapsedAirframeRestsOnItsRearAndBothJawsThenStops()
    {
        Vector3 start=root.position;
        for (int i=0;i<=132;i++) pose.TickForProbe(Dt,Target,broken:7,collapse:i/132f);
        Assert.That(pose.Settled,Is.True);
        Assert.That(root.position,Is.EqualTo(start));
        foreach (string name in new[] {"Hull_Mesh","TineL_Mesh","TineR_Mesh"})
        {
            var t=Part(name);
            var mesh=t.GetComponent<MeshFilter>().sharedMesh;
            float bottom=float.PositiveInfinity;
            foreach (var vertex in mesh.vertices)
                bottom=Mathf.Min(bottom,t.TransformPoint(vertex).y);
            Assert.That(bottom,Is.EqualTo(0f).Within(.003f),name);
        }
        Assert.That(Emission(Part("Eye_Mesh").GetComponent<MeshRenderer>()),Is.Zero);
        Frozen(.5f);
    }
}
