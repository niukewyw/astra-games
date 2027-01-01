using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using A=OperatorAction;

public sealed class D8SurfaceTests
{
    private static GameObject Asset=>Resources.Load<GameObject>("Station/D8");

    [TestCase(-85)]
    [TestCase(-47)]
    [TestCase(-18)]
    [TestCase(0)]
    [TestCase(23)]
    [TestCase(38)]
    [TestCase(72)]
    [TestCase(85)]
    public void ShoulderPoleLimitsFlexionWithoutStretchingEitherArmLink(float pitch)
    {
        var facing=OperatorGesture.RotorBend(Quaternion.identity,pitch,1);
        Vector3 shoulder=new Vector3(.196f,1.377f,-.131f);
        var rest=new Vector3(-.254424f,-.121706f,-.095963f);
        foreach(float distance in new[]{.185f,.338f,.457f,.551f,.608f})
        for(int yaw=-74;yaw<=66;yaw+=10)
        {
            var q=Quaternion.Euler(pitch,yaw,0);
            var wrist=shoulder+q*Vector3.forward*distance;
            var palm=q*Quaternion.Euler(25,52+yaw*.32f,pitch*1.87f);
            var pole=D8Motion.Relax(shoulder,wrist,rest.magnitude,facing,rest,1,ref palm);
            var elbow=OperatorPose.Elbow(shoulder,wrist,rest.magnitude,pole,1);
            Assert.That(Vector3.Distance(wrist,elbow),Is.EqualTo(rest.magnitude).Within(.00002f));
            Assert.That(Vector3.Distance(shoulder,elbow),Is.EqualTo(OperatorPose.UpperArm).Within(.00002f));
            Assert.That(Vector3.Angle(palm*rest,elbow-wrist),Is.LessThan(59.1f));
        }
    }

    [Test]
    public void RelaxationIsNeutralAtRestAndDuringTheCarryHandoff()
    {
        var w=new Vector3(.29f,-.18f,.44f);
        var pole=Quaternion.Euler(0,12,0);
        var axis=OperatorPose.Elbow(Vector3.zero,w,.298f,pole,1)-w;
        var palm=Quaternion.identity;
        Assert.That(D8Motion.Relax(Vector3.zero,w,.298f,pole,axis,1,ref palm),Is.EqualTo(pole));
        Assert.That(palm,Is.EqualTo(Quaternion.identity));
        Assert.That(D8Motion.Relax(Vector3.zero,w,.298f,pole,-axis,0,ref palm),Is.EqualTo(pole));
        Assert.That(palm,Is.EqualTo(Quaternion.identity));
    }

    [Test]
    public void TwoLodsShareTheRigAndPreserveARealGripDatum()
    {
        Assert.That(Asset,Is.Not.Null);
        Assert.That(Asset.GetComponentInChildren<Collider>(true),Is.Null);
        Assert.That(Asset.GetComponentInChildren<Rigidbody>(true),Is.Null);
        Assert.That(Asset.GetComponentInChildren<MonoBehaviour>(true),Is.Null);
        var group=Asset.GetComponent<LODGroup>();
        var levels=group.GetLODs();
        Assert.That(levels.Length,Is.EqualTo(2));
        Assert.That(levels[0].screenRelativeTransitionHeight,Is.InRange(.1f,.15f));
        Assert.That(levels[1].screenRelativeTransitionHeight,Is.Zero);
        Assert.That(Asset.GetComponentsInChildren<MeshRenderer>(true).Length,Is.EqualTo(8));
        Assert.That(D8Motion.Curl.Length,Is.EqualTo(15));
        Assert.That(D8Motion.Palm.magnitude,Is.InRange(.079f,.09f));
        Assert.That(D8Rig.Stroke,Is.EqualTo(.011088f).Within(.000001f));
        for(int i=0;i<levels.Length;i++)
        {
            var components=levels[i].renderers;
            var labels=new HashSet<string>();
            Assert.That(components.Length,Is.EqualTo(4));
            var coating=components[0].sharedMaterial;
            var box=components[0].bounds;
            Assert.That(coating.shader.name,Is.EqualTo("Iron Tide/D8 impact enamel"));
            uint faces=0;
            foreach(var part in components)
            {
                box.Encapsulate(part.bounds);
                Assert.That(part.sharedMaterial,Is.SameAs(coating));
                Assert.That(part.sharedMaterials.Length,Is.EqualTo(1));
                var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh && mesh.subMeshCount==1 && mesh.HasVertexAttribute(VertexAttribute.Normal) &&
                    mesh.HasVertexAttribute(VertexAttribute.Tangent) && mesh.HasVertexAttribute(VertexAttribute.TexCoord2));
                faces+=mesh.GetIndexCount(0)/3;
                labels.Add(part.name);
            }
            Assert.That(faces,Is.EqualTo(i==0?98452:18140));
            Assert.That(labels,Is.EquivalentTo(new[]{"D8_Stock","D8_Boot","D8_Anvil","D8_Spool"}));
            Assert.That(box.Contains(Vector3.zero));
            Assert.That(Vector3.Distance(box.size,new Vector3(.24735f,.38737f,.09048f)),Is.LessThan(.0025f));
            Assert.That(box.max.y,Is.InRange(.258f,.266f));
            Assert.That(Mathf.Abs(box.center.x),Is.LessThan(.006f));
        }
    }

    [TestCase(0,"_MainTex","D8_Coat",4096,true)]
    [TestCase(0,"_Response","D8_Response",4096,false)]
    [TestCase(1,"_MainTex","D8_Coat",1024,true)]
    [TestCase(1,"_Response","D8_Response",1024,false)]
    public void SurfaceMapsCarryAddressablePaintAndLinearResponse(int index,string key,string name,int size,bool srgb)
    {
        var coating=Asset.GetComponent<LODGroup>().GetLODs()[index].renderers[0].sharedMaterial;
        var tex=coating.GetTexture(key) as Texture2D;
        Assert.That(tex && tex.name==name && !tex.isReadable && tex.mipmapCount>1);
        var path=AssetDatabase.GetAssetPath(tex);
        Assert.That(path.Contains("/Field/"),Is.EqualTo(index==1));
        var info=(TextureImporter)AssetImporter.GetAtPath(path);
        Assert.That(!info.alphaIsTransparency && info.sRGBTexture==srgb &&
            tex.wrapMode==TextureWrapMode.Clamp && info.filterMode==FilterMode.Trilinear);
        var target=info.GetPlatformTextureSettings("Standalone");
        Assert.That(target.overridden && target.maxTextureSize==size && target.format==TextureImporterFormat.BC7);
    }

    [TestCase(.278f)]
    [TestCase(1f)]
    [TestCase(4.92f)]
    public void TheAnvilAndBootTravelTogetherWhileTheLampRotorTurnsIndependently(float scale)
    {
        var tool=Object.Instantiate(Asset);
        var spare=Object.Instantiate(Asset);
        try
        {
            var root=tool.transform;
            root.SetPositionAndRotation(new Vector3(10,-8,6),Quaternion.Euler(-37,57,-92));
            root.localScale=new Vector3(.91f,1.05f,1.17f)*scale;
            var rig=new D8Rig(root);
            var parked=new D8Rig(spare.transform);
            var nodes=tool.GetComponentsInChildren<MeshRenderer>(true);
            var block=new MaterialPropertyBlock();
            var home=System.Array.ConvertAll(nodes,r=>root.worldToLocalMatrix*r.transform.localToWorldMatrix);
            for(int step=0;step<=64;step++)
            {
                float phase=step/64f;
                float spring=Mathf.Sin(phase*Mathf.PI);
                float angle=(phase-.56f)*4.2f;
                rig.Drive(angle,spring,phase,.31f,true);
                for(int i=0;i<nodes.Length;i++)
                {
                    var part=nodes[i];
                    var neutral=home[i];
                    var basis=root.worldToLocalMatrix*part.transform.localToWorldMatrix*neutral.inverse;
                    var point=new Vector3(.115f,.212f,.006f);
                    var expected=point;
                    if(part.name=="D8_Anvil")expected.x-=D8Rig.Stroke*spring;
                    if(part.name=="D8_Boot")
                    {
                        expected.x-=(point.x-D8Rig.Seal.x)*(42f/90f)*spring;
                        Assert.That(Vector3.Distance(basis.MultiplyPoint3x4(D8Rig.Seal),D8Rig.Seal),Is.LessThan(.00003f));
                    }
                    if(part.name=="D8_Spool")
                    {
                        expected=D8Rig.Hub+Quaternion.AngleAxis(120*angle,Vector3.forward)*(point-D8Rig.Hub);
                        Assert.That(Vector3.Distance(basis.MultiplyPoint3x4(D8Rig.Hub),D8Rig.Hub),Is.LessThan(.00003f));
                    }
                    var actual=basis.MultiplyPoint3x4(point);
                    Assert.That(Vector3.Distance(actual,expected),Is.LessThan(.00003f),$"{part.name} at {step} {actual:F6} vs {expected:F6}");
                    part.GetPropertyBlock(block);
                    var impact=block.GetVector("_Impact");
                    Assert.That(Vector4.Distance(impact,new Vector4(phase,spring,.31f,1)),Is.LessThan(.00001f));
                    Assert.That(part.sharedMaterial.GetVector("_Impact"),Is.EqualTo(Vector4.zero));
                }
            }
            rig.Drive(0,0,-1,-1,false);
            for(int i=0;i<nodes.Length;i++)
            {
                var now=root.worldToLocalMatrix*nodes[i].transform.localToWorldMatrix;
                Assert.That(Vector3.Distance(now.MultiplyPoint3x4(Vector3.zero),home[i].MultiplyPoint3x4(Vector3.zero)),Is.LessThan(.00002f));
            }
            Assert.That(parked.Recoil+parked.Charge+parked.Phase,Is.Zero);
            foreach(var item in spare.GetComponentsInChildren<MeshRenderer>())
            {
                item.GetPropertyBlock(block);
                Assert.That(block.GetVector("_Impact"),Is.EqualTo(Vector4.zero));
            }
        }
        finally{Object.DestroyImmediate(tool);Object.DestroyImmediate(spare);}
    }

    [TestCase(.1f)]
    [TestCase(.23f)]
    [TestCase(.43f)]
    [TestCase(.717f)]
    [TestCase(.853f)]
    public void ReleasingOrBrakingDoesNotSkipToAFullTurn(float wait)
    {
        foreach(bool release in new[]{true,false})
        {
            var state=new D8Action();
            state.Tick(0,A.Maul,A.Maul,true);
            state.Tick(.5f,A.Aim,A.Aim,true);
            state.Tick(.5f+wait,A.Aim,0,true);
            float before=state.Rotor;
            if(release)state.Tick(.5f+wait,0,0,true);
            else state.Tick(.5f+wait,A.CycleGear,A.CycleGear,true);
            Assert.That(Mathf.DeltaAngle(before*120,state.Rotor*120),Is.EqualTo(0).Within(.0005f));
            state.Tick(.5f+wait+.235f,0,0,true);
            state.Tick(.5f+wait+.87f,0,0,true);
            Assert.That(state.Rotor,Is.EqualTo(Mathf.Round(state.Rotor)).Within(.0001f));
        }
    }

    [TestCase(false,false)]
    [TestCase(false,true)]
    [TestCase(true,false)]
    [TestCase(true,true)]
    public void OpticalHitTimingAndClearSightDoNotRequireCameraShake(bool outside,bool reduced)
    {
        foreach(int move in new[]{0,1,2})
        {
            var action=new D8Action();
            action.Tick(0,A.Maul,A.Maul,true);
            action.Tick(.5f,0,0,true);
            float t=1.5f;
            if(move==1)
            {
                action.Tick(.81f,A.Fire,A.Fire,true);
                action.Tick(1f,0,0,true);
                action.Tick(1.29f,0,0,true);
            }
            if(move==2)action.Tick(.701f,A.Aim,A.Aim,true);
            var button=move==2?0:A.Fire;
            action.Tick(t,button,button,true);
            Assert.That(action.Moving && action.Reverse==(move==1) && action.Heavy==(move==2));
            float beat=t+action.ContactTime;
            Assert.That(action.Tick(beat,0,0,true),Is.EqualTo(D8Action.Cue.Contact));
            var pose=D8Motion.Local(action,outside,reduced,0,0,beat);
            var impact=pose.position+pose.rotation*D8Rig.Face;
            Assert.That(new Vector2(impact.x,impact.y).magnitude,Is.LessThan(.0001f));
            Assert.That(impact.z,Is.InRange(.58f,.66f));
            Assert.That((pose.rotation*Vector3.right).z,Is.GreaterThan(.61f));
            Assert.That(action.Recoil,Is.Zero);
            action.Impact(1);
            action.Tick(beat+.029f,0,0,true);
            Assert.That(action.Recoil,Is.InRange(.51f,1f));
            action.Tick(t+action.Period+.005f,0,0,true);
            Assert.That(action.Recoil,Is.Zero);
            var idle=D8Motion.Local(action,outside,reduced,0,0,t+1);
            Assert.That((idle.position+idle.rotation*D8Rig.Face).x,Is.GreaterThan(.085f));
        }
    }

    [Test]
    public void DisplayAnimationOnlyDrivesTheSecondPageAndHonoursReducedMotion()
    {
        var root=new GameObject("D8 reference").transform;
        try
        {
            using var item=new GearSpecimen(root,7);
            Assert.That(item.Info.Hammer && item.Hammer.Body==item.Body);
            item.Present(1,D8Action.WindTime+.26f+D8Action.HeavyContact+.026f,false);
            Assert.That(item.Hammer.Charge,Is.EqualTo(1f));
            Assert.That(item.Hammer.Recoil,Is.GreaterThan(.95f));
            item.Present(1,1.28f,true);
            Assert.That(item.Hammer.Recoil+item.Hammer.Phase,Is.Zero);
            Assert.That(item.Hammer.Charge,Is.EqualTo(1f));
            item.Present(2,.15f,false);
            Assert.That(item.Hammer.Charge+item.Hammer.Recoil+item.Hammer.Phase,Is.Zero);
            var head=item.Preset(1,out _,out _,out float near)-item.Body.localPosition;
            var grip=item.Preset(2,out _,out _,out float far)-item.Body.localPosition;
            Assert.That(Vector3.Distance(head,D8Rig.Hub),Is.LessThan(.05f));
            Assert.That(grip.magnitude,Is.LessThan(.02f));
            Assert.That(item.HalfHeight(1.777f,near),Is.InRange(.089f,.132f));
            Assert.That(item.HalfHeight(1.777f,far),Is.InRange(.068f,.10f));
        }
        finally{Object.DestroyImmediate(root.gameObject);}
    }

    [TestCase("D8Draw",18576)]
    [TestCase("D8Swing",13872)]
    [TestCase("D8Back",15648)]
    [TestCase("D8Impact",24000)]
    [TestCase("D8Coil",42720)]
    [TestCase("D8Plunge",18720)]
    [TestCase("D8Crush",49536)]
    [TestCase("D8Brake",14304)]
    public void FoleyUsesTheAuthoredMonoSamples(string id,int samples)
    {
        var clip=Resources.Load<AudioClip>("Audio/"+id);
        Assert.That(clip && clip.channels==1 && clip.frequency==48000);
        Assert.That(clip.samples,Is.EqualTo(samples));
    }
}
