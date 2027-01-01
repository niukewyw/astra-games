using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public class MantleSurfaceTests
{
    // Independent measurements from the evaluated Blender skin, in millimetres.
    // X is reversed on the way to Unity. World yaw must not change these limits.
    [TestCase("Rest",0f,0f,0f,0f,0f,0f,0f,0f,-743.129f,-349.3642f,-697.8f,743.129f,298.8001f,455.8539f)]
    [TestCase("Glide",0.89f,1f,0f,0f,0f,0f,0f,0f,-754.3151f,-316.1631f,-706.3625f,755.4946f,292.1869f,457.6888f)]
    [TestCase("Lift",2.1f,1f,0f,0f,0f,0f,0f,0f,-750.1114f,-312.7386f,-693.7925f,747.3883f,316.9819f,455.8741f)]
    [TestCase("Break",2.4f,0.67f,1f,0f,0f,0f,0f,0f,-757.2617f,-294.1614f,-701.2253f,757.3957f,296.5575f,469.9588f)]
    [TestCase("Draw",2.5f,0.22f,0f,1f,0f,0f,0f,0f,-745.5019f,-303.6742f,-699.329f,745.7981f,318.7833f,463.675f)]
    [TestCase("Displace",2.6f,0.52f,0f,0f,1f,0f,0f,0f,-746.9025f,-395.9149f,-706.8436f,748.0915f,261.9168f,456.129f)]
    [TestCase("Recover",3.6f,0.68f,0f,0f,0f,0f,0f,0f,-744.8682f,-337.0881f,-695.4491f,742.8128f,310.2214f,453.1969f)]
    [TestCase("Strait",4f,0.72f,0f,0f,0f,1f,0.26f,0f,-380.3214f,-765.0919f,-577.9445f,380.3214f,298.9302f,454.2545f)]
    [TestCase("Shelter",4.5f,0.5f,0f,0f,0f,1f,1f,0f,-380.3214f,-774.259f,-383.7653f,380.3214f,289.7632f,457.431f)]
    [TestCase("Tunnel",0.67f,0.92f,1f,1f,0f,1f,1f,0f,-380.3214f,-732.796f,-382.0058f,380.3214f,331.7116f,478.1905f)]
    [TestCase("Recoil",1.57f,0.5f,0.7f,0f,1f,0.41f,0.77f,0f,-525.5169f,-594.0297f,-409.6275f,525.5118f,267.152f,460.454f)]
    [TestCase("Folded",0f,0f,0f,0f,0f,1f,1f,1f,-380.3214f,-1220.222f,-385.3423f,380.3214f,-156.2875f,455.8539f)]
    public void SkinAndSitesFollowTheEvaluatedSource(string pose,float clock,float amp,float open,float brace,
        float kick,float wing,float tail,float fall,float x,float y,float z,float xx,float yy,float zz)
    {
        var source=Resources.Load<GameObject>("Station/Mantle");
        var actor=Object.Instantiate(source,new Vector3(-3.9f,2.1f,7.7f),Quaternion.Euler(0,37,0));
        var mesh=new Mesh();
        try
        {
            var rig=actor.GetComponent<MantleRig>();
            rig.FlightForTest(clock,amp,open,brace,kick,wing,tail,fall);
            var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.BakeMesh(mesh);
            Matrix4x4 toActor=actor.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            Vector3 min=Vector3.positiveInfinity,max=Vector3.negativeInfinity;
            float eye=float.PositiveInfinity,fan=float.PositiveInfinity;
            var toFan=rig.Fan.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            var toOrb=rig.Orb.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            foreach(var v in mesh.vertices)
            {
                var p=toActor.MultiplyPoint3x4(v)*1000f;
                min=Vector3.Min(min,p);
                max=Vector3.Max(max,p);
                eye=Mathf.Min(eye,toOrb.MultiplyPoint3x4(v).magnitude);
                fan=Mathf.Min(fan,toFan.MultiplyPoint3x4(v).magnitude);
            }
            Assert.That(Vector3.Distance(new Vector3(x,y,z),min),Is.LessThan(.35f),$"{pose} min {min:F3}");
            Assert.That(Vector3.Distance(new Vector3(xx,yy,zz),max),Is.LessThan(.35f),$"{pose} max {max:F3}");
            Assert.That(eye,Is.LessThan(.058f),"eye hit site detached");
            Assert.That(fan,Is.LessThan(.070f),"tail hit site detached");
            void CheckSpan(Transform site,float a,float b,float c)
            {
                var toLocal=actor.transform.worldToLocalMatrix*site.localToWorldMatrix;
                for(int i=0;i<8;i++)
                {
                    var pt=toLocal.MultiplyPoint3x4(new Vector3((i&1)==0?a:-a,(i&2)==0?b:-b,(i&4)==0?c:-c));
                    Assert.That(Mathf.Abs(pt.x),Is.LessThan(.77f-.36f*wing),pose+" width");
                    Assert.That(-pt.z,Is.LessThan(.73f-.32f*tail),pose+" depth");
                }
            }
            CheckSpan(rig.Left,.305f,.13f,.21f);
            CheckSpan(rig.Right,.305f,.13f,.21f);
            CheckSpan(rig.Fan,.155f,.095f,.07f);
        }
        finally
        {
            Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(actor);
        }
    }

    [Test]
    public void PrefabCarriesPackedSkinAndTwoRegisteredMaps()
    {
        var source=Resources.Load<GameObject>("Station/Mantle");
        Assert.IsTrue(source.GetComponent<MantleRig>().Bound);
        var all=source.GetComponentsInChildren<Renderer>(true);
        Assert.That(all.Length,Is.EqualTo(1));
        var skin=(SkinnedMeshRenderer)all[0];
        Assert.AreEqual(23,skin.bones.Length);
        Assert.AreEqual(SkinQuality.Bone2,skin.quality);
        Assert.AreEqual(1,skin.sharedMesh.subMeshCount);
        Assert.AreEqual(67020*3,skin.sharedMesh.GetIndexCount(0));
        Assert.IsTrue(skin.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord1));
        Assert.IsTrue(skin.sharedMesh.HasVertexAttribute(VertexAttribute.Tangent));
        var mat=skin.sharedMaterial;
        Assert.AreEqual("Iron Tide/Mantle",mat.shader.name);
        foreach(var property in new[]{"_MainTex","_Response"})
        {
            var map=(Texture2D)mat.GetTexture(property);
            Assert.AreEqual(4096,map.width);
            Assert.AreEqual(4096,map.height);
            Assert.AreEqual(13,map.mipmapCount);
            Assert.AreEqual(property=="_MainTex",map.isDataSRGB);
        }
    }

    [TestCase("Draw",53760)]
    [TestCase("Surge",43056)]
    [TestCase("Nick",17760)]
    [TestCase("Fall",83664)]
    public void FoleyMatchesItsAnimationWindow(string role,int samples)
    {
        var clip=Resources.Load<AudioClip>("Audio/Mantle"+role);
        Assert.IsTrue(clip);
        Assert.AreEqual(1,clip.channels);
        Assert.AreEqual(48000,clip.frequency);
        Assert.AreEqual(samples,clip.samples);
    }
}
