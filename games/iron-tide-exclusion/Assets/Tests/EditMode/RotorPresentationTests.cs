using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class RotorPresentationTests
{
    [Test]
    public void OneNoncollidingSurfaceIsSeatedAtTheFingerBore()
    {
        var template=Resources.Load<GameObject>("Station/R8");
        Assert.That(template,Is.Not.Null);
        Assert.That(template.transform.localPosition,Is.EqualTo(Vector3.zero));
        Assert.That(template.transform.localRotation,Is.EqualTo(Quaternion.identity));
        Assert.That(template.transform.localScale,Is.EqualTo(Vector3.one));
        Assert.That(template.GetComponentsInChildren<Collider>(true),Is.Empty);
        Assert.That(template.GetComponentsInChildren<Rigidbody>(true),Is.Empty);
        var parts=template.GetComponentsInChildren<MeshRenderer>(true);
        Assert.That(parts,Has.Length.EqualTo(1));
        Assert.That(parts[0].sharedMaterials,Has.Length.EqualTo(1));
        var mesh=parts[0].GetComponent<MeshFilter>().sharedMesh;
        Assert.That(mesh.isReadable,Is.False);
        Assert.That(mesh.subMeshCount,Is.EqualTo(1));
        Assert.That(mesh.GetIndexCount(0)/3,Is.EqualTo(47174));
        foreach(var tag in new[]{VertexAttribute.Tangent,VertexAttribute.Normal,VertexAttribute.TexCoord0,VertexAttribute.TexCoord1})
            Assert.That(mesh.HasVertexAttribute(tag),Is.True,tag.ToString());
    }

    [Test]
    public void ImportedTipsFaceTheOperatorAndStayInsideTheGameplaySweep()
    {
        var part=Resources.Load<GameObject>("Station/R8").GetComponentInChildren<MeshFilter>(true);
        using var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(part.sharedMesh);
        var shell=data[0];
        using var v=new Unity.Collections.NativeArray<Vector3>(shell.vertexCount,Unity.Collections.Allocator.Temp);
        using var tags=new Unity.Collections.NativeArray<Vector2>(shell.vertexCount,Unity.Collections.Allocator.Temp);
        shell.GetVertices(v);
        shell.GetUVs(1,tags);
        float radius=0,bore=1,top=-1,south=1,rear=1,stamp=1;
        for(int i=0;i<shell.vertexCount;i++)
        {
            var p=part.transform.TransformPoint(v[i]);
            radius=Mathf.Max(radius,p.magnitude);
            bore=Mathf.Min(bore,new Vector2(p.x,p.z).magnitude);
            if(Mathf.Abs(tags[i].x-5)<.01f){top=Mathf.Max(top,p.z);south=Mathf.Min(south,p.z);}
            if(Mathf.Abs(tags[i].y-2)<.01f)rear=Mathf.Min(rear,p.y);
            if(Mathf.Abs(tags[i].x-7)<.01f && p.y>.0106f)
                stamp=Mathf.Min(stamp,new Vector2(p.x-.03f,p.z-.08249f).magnitude);
        }
        Assert.That(radius,Is.InRange(.1056f,ReturnRotor.Radius));
        Assert.That(bore,Is.InRange(.0236f,.024f));
        Assert.That(top,Is.EqualTo(.09549f).Within(.0002f));
        Assert.That(south,Is.EqualTo(-.07725f).Within(.0002f));
        Assert.That(stamp,Is.InRange(.0021f,.0045f));
        Assert.That(rear,Is.EqualTo(-.01533f).Within(.0002f));
    }

    [TestCase("_MainTex",true)]
    [TestCase("_Response",false)]
    public void MappedCoatingsRetainTheirIntendedTransferFunction(string prop,bool rgb)
    {
        var mat=Resources.Load<GameObject>("Station/R8").GetComponentInChildren<MeshRenderer>().sharedMaterial;
        var tex=(Texture2D)mat.GetTexture(prop);
        Assert.That(tex.width,Is.EqualTo(2048));
        Assert.That(tex.height,Is.EqualTo(2048));
        Assert.That(tex.mipmapCount,Is.GreaterThan(6));
        Assert.That(tex.wrapMode,Is.EqualTo(TextureWrapMode.Clamp));
        Assert.That(tex.filterMode,Is.EqualTo(FilterMode.Trilinear));
        Assert.That(tex.isReadable,Is.False);
        var importer=(UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(UnityEditor.AssetDatabase.GetAssetPath(tex));
        Assert.That(importer.sRGBTexture,Is.EqualTo(rgb));
        Assert.That(importer.alphaIsTransparency,Is.False);
        Assert.That(importer.GetPlatformTextureSettings("Standalone").format,Is.EqualTo(UnityEditor.TextureImporterFormat.BC7));
    }

    [Test]
    public void OnlyTheAirborneInstanceCanDropToACompactMesh()
    {
        var template=Resources.Load<GameObject>("Station/R8Flight");
        Assert.That(template,Is.Not.Null);
        Assert.That(template.GetComponentsInChildren<Collider>(true),Is.Empty);
        var lod=template.GetComponent<LODGroup>();
        var list=lod.GetLODs();
        Assert.That(list,Has.Length.EqualTo(2));
        Assert.That(lod.size,Is.EqualTo(2*ReturnRotor.Radius).Within(.00001f));
        Assert.That(lod.localReferencePoint,Is.EqualTo(Vector3.zero));
        var stock=Resources.Load<GameObject>("Station/R8");
        Assert.That(stock.GetComponent<LODGroup>(),Is.Null);
        var hero=stock.GetComponentInChildren<MeshRenderer>(true);
        foreach(var level in list)
        {
            Assert.That(level.renderers,Has.Length.EqualTo(1));
            var renderer=level.renderers[0];
            Assert.That(renderer.sharedMaterial,Is.SameAs(hero.sharedMaterial));
            Assert.That(Quaternion.Angle(renderer.transform.rotation,hero.transform.rotation),Is.LessThan(.1f));
        }
        Assert.That(list[0].screenRelativeTransitionHeight,Is.InRange(.05f,.085f));
        Assert.That(list[1].screenRelativeTransitionHeight,Is.Zero);
        Assert.That(list[0].renderers[0].GetComponent<MeshFilter>().sharedMesh,Is.SameAs(hero.GetComponent<MeshFilter>().sharedMesh));
        var reduced=list[1].renderers[0].GetComponent<MeshFilter>().sharedMesh;
        Assert.That(reduced.GetIndexCount(0)/3,Is.EqualTo(6152));
        Assert.That(reduced.isReadable,Is.False);
        Assert.That(list[1].renderers[0].shadowCastingMode,Is.EqualTo(ShadowCastingMode.Off));
    }

    [TestCase(0f)]
    [TestCase(73f)]
    [TestCase(220f)]
    public void FlightBankPreservesReleaseAndRelaxesForAnEarlyCatch(float yaw)
    {
        var basis=Quaternion.Euler(0,yaw,0);
        Quaternion Face(float travelled,float turn,float span,bool reduced=false)=>
            RotorFlightView.Orientation(basis,travelled,turn,span,reduced);
        Assert.That(Quaternion.Angle(Face(0,0,4),basis),Is.LessThan(.07f));
        var fast=Face(8,0,9)*Vector3.up;
        var reduced=Face(8,0,9,true)*Vector3.up;
        Assert.That(Vector3.Angle(Vector3.up,fast),Is.InRange(18f,22f));
        Assert.That(Vector3.Angle(Vector3.up,reduced),Is.LessThan(10f));
        Assert.That(Vector3.Angle(fast,Face(16,0,2)*Vector3.up),Is.LessThan(.06f));
        Assert.That(Vector3.Angle(Vector3.up,Face(.8f,.4f,0)*Vector3.up),Is.LessThan(.06f));
        Assert.That(Vector3.Dot(fast,basis*Vector3.forward),Is.LessThan(-.23f));
        Assert.That(Vector3.Dot(Face(15,3,9)*Vector3.up,basis*Vector3.right),Is.GreaterThan(.19f));
    }

    [TestCase("Send",27168)]
    [TestCase("Turn",19536)]
    [TestCase("Catch",19680)]
    [TestCase("Lost",40320)]
    public void DistinctMonoCuesLoadForEachPhase(string phase,int length)
    {
        var clip=Resources.Load<AudioClip>("Audio/R8"+phase);
        Assert.That(clip,Is.Not.Null);
        Assert.That(clip.frequency,Is.EqualTo(48000));
        Assert.That(clip.channels,Is.EqualTo(1));
        Assert.That(clip.samples,Is.EqualTo(length));
    }

    [Test]
    public void ReboundThrowKeyTakesPriorityDuringFlightAndFollowThrough()
    {
        static string Status(bool flying,bool returning,float remaining,int count)=>
            HUDController.RotorHint("M4","C",flying,returning,remaining,count,TacticalAction.Throw,true);
        Assert.That(Status(true,false,0,0),Is.EqualTo("再按 M4 召回"));
        Assert.That(Status(true,true,0,0),Does.Contain("横移").And.Not.Contains("召回"));
        Assert.That(Status(false,false,4.901f,0),Does.Contain("5").And.Contain("C 切换").And.Not.Contains("补给"));
        Assert.That(Status(false,false,.002f,0),Does.Contain("秒后可投"));
        Assert.That(Status(false,false,0,0),Does.Contain("补给柜").And.Contain("C 切换"));
        Assert.That(Status(false,false,0,1),Does.Contain("受阻"));
        Assert.That(HUDController.RotorHint("M4","C",false,false,0,1,TacticalAction.None,false),
            Does.Contain("M4").And.Contain("C 切换"));
    }
}
