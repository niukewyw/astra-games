using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public sealed class T6SurfaceTests
{
    private static GameObject Asset=>Resources.Load<GameObject>("Station/T6");

    [Test]
    public void GameplayAssetRetainsSixLampsAndRegisteredGlass()
    {
        var prop=Object.Instantiate(Asset);
        try
        {
            Assert.That(prop.GetComponentsInChildren<Collider>(true),Is.Empty);
            Assert.That(prop.GetComponentsInChildren<MonoBehaviour>(true),Is.Empty);
            Assert.That(prop.GetComponentsInChildren<Rigidbody>(true),Is.Empty);
            var pieces=prop.GetComponentsInChildren<MeshRenderer>(true);
            Assert.That(pieces.Length,Is.EqualTo(7));
            var material=pieces[0].sharedMaterial;
            var bounds=pieces[0].bounds;
            var names=new HashSet<string>();
            uint triangles=0;
            foreach(var part in pieces)
            {
                Assert.That(names.Add(part.name));
                Assert.That(part.sharedMaterials.Length==1 && part.sharedMaterial==material);
                Assert.That(part.shadowCastingMode,Is.EqualTo(ShadowCastingMode.On));
                var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(!mesh.isReadable && mesh.subMeshCount==1);
                foreach(var tag in new[]{VertexAttribute.Normal,VertexAttribute.Tangent,
                    VertexAttribute.TexCoord0,VertexAttribute.TexCoord1,VertexAttribute.TexCoord2})
                    Assert.That(mesh.HasVertexAttribute(tag),Is.True,tag.ToString());
                T6Art.CheckChannels(part.transform,mesh);
                if(part.name=="T6_Optic")
                {
                    Vector3 horizontal=material.GetVector("_FaceRight");
                    Vector3 vertical=material.GetVector("_FaceUp");
                    Assert.That(Vector3.Dot(part.transform.TransformDirection(horizontal),Vector3.left),Is.GreaterThan(.999f));
                    Assert.That(Vector3.Dot(part.transform.TransformDirection(vertical),Vector3.up),Is.GreaterThan(.999f));
                }
                bounds.Encapsulate(part.bounds);
                triangles+=mesh.GetIndexCount(0)/3;
            }
            Assert.That(triangles,Is.EqualTo(110136));
            Assert.That(Vector3.Distance(bounds.size,new Vector3(.42951f,.50589f,.18395f)),Is.LessThan(.0006f));
            Assert.That(Vector3.Distance(bounds.center,new Vector3(0,.00522f,-.02814f)),Is.LessThan(.0006f));
            Assert.That(material.shader.name,Is.EqualTo("Iron Tide/T6 return shield"));
            Assert.That(!ShaderUtil.ShaderHasError(material.shader));
        }
        finally {Object.DestroyImmediate(prop);}
    }

    [TestCase("_MainTex","T6_Coat",4096,true)]
    [TestCase("_Response","T6_Response",4096,false)]
    [TestCase("_Caustic","T6_Caustic",1024,true)]
    public void CoatingHasExpectedSampling(string field,string label,int size,bool srgb)
    {
        var surface=Asset.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
        var tex=surface.GetTexture(field) as Texture2D;
        Assert.That(tex && tex.name==label);
        Assert.That(!tex.isReadable && tex.mipmapCount>1 && tex.wrapMode==TextureWrapMode.Clamp);
        var source=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
        Assert.That(source.sRGBTexture,Is.EqualTo(srgb));
        Assert.That(!source.alphaIsTransparency && source.filterMode==FilterMode.Trilinear);
        var target=source.GetPlatformTextureSettings("Standalone");
        Assert.That(target.overridden && target.maxTextureSize==size && target.format==TextureImporterFormat.BC7);
    }

    [TestCase(.24f)]
    [TestCase(1f)]
    [TestCase(2.16f)]
    public void SlidingFourQuadrantsDoesNotAffectTheHandOrAnotherInstance(float scale)
    {
        var moving=Object.Instantiate(Asset);
        var bench=Object.Instantiate(Asset);
        try
        {
            var root=moving.transform;
            root.localScale=Vector3.one*scale;
            root.SetPositionAndRotation(new Vector3(7.5f,-.93f,3.1f),Quaternion.Euler(34,-78,118));
            var rig=new T6Rig(root);
            var other=new T6Rig(bench.transform);
            var nodes=moving.GetComponentsInChildren<MeshRenderer>(true);
            var snap=new MaterialPropertyBlock();
            var original=new Dictionary<Transform,Vector3>();
            foreach(var part in nodes)original.Add(part.transform,root.InverseTransformPoint(part.transform.position));
            other.Drive(0,6,0,0,0);
            for(int k=-1;k<=101;k++)
            {
                float slide=k*.01f;
                int bars=k%8;
                rig.Drive(slide,bars,2,-1,k);
                foreach(var part in nodes)
                {
                    var delta=root.InverseTransformPoint(part.transform.position)-original[part.transform];
                    Vector2 dir=part.name switch {
                        "T6_Port"=>new Vector2(1,1),"T6_Starboard"=>new Vector2(-1,1),
                        "T6_Intake"=>new Vector2(1,-1),"T6_Exhaust"=>new Vector2(-1,-1),_=>Vector2.zero};
                    var travel=Mathf.Clamp01(slide)*new Vector3(.011592f*dir.x,.010458f*dir.y,0);
                    Assert.That((delta-travel).magnitude,Is.LessThan(.000012f),part.name);
                    part.GetPropertyBlock(snap);
                    var expected=new Vector4(Mathf.Clamp01(slide),Mathf.Clamp(bars,0,6),1,0);
                    Assert.That(snap.GetVector("_Guard"),Is.EqualTo(expected));
                    Assert.That(snap.GetFloat("_FlowTime"),Is.EqualTo(k));
                }
            }
            rig.Drive(0,0,0,0,8);
            foreach(var part in nodes)Assert.That((root.InverseTransformPoint(part.transform.position)-original[part.transform]).magnitude,Is.LessThan(.000012f));
            foreach(var part in bench.GetComponentsInChildren<MeshRenderer>(true))
            {
                part.GetPropertyBlock(snap);
                Assert.That(snap.GetVector("_Guard"),Is.EqualTo(new Vector4(0,6,0,0)));
                Assert.That(part.sharedMaterial.GetVector("_Guard"),Is.EqualTo(new Vector4(0,6,0,0)));
            }
            Assert.That(rig.Bars==0 && other.Bars==6);
        }
        finally {Object.DestroyImmediate(moving);Object.DestroyImmediate(bench);}
    }

    [TestCase("Latch",18240)]
    [TestCase("Catch",27360)]
    [TestCase("Full",36288)]
    [TestCase("Return",74880)]
    [TestCase("Close",17568)]
    public void SoundTakesMatchTheAuthoredSampleCounts(string part,int samples)
    {
        var clip=Resources.Load<AudioClip>("Audio/T6"+part);
        Assert.That(clip,Is.Not.Null);
        Assert.That(clip.channels==1 && clip.frequency==48000);
        Assert.That(clip.samples,Is.EqualTo(samples));
    }
}
