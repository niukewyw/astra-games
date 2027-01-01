using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public sealed class ControlPlateTests
{
    private GameObject fixture;
    private MeshRenderer panel;

    [SetUp]
    public void Create()
    {
        var template=Resources.Load<GameObject>("Station/ControlPlate");
        Assert.That(template,Is.Not.Null);
        fixture=Object.Instantiate(template,Vector3.zero,Quaternion.identity);
        var surfaces=fixture.GetComponentsInChildren<MeshRenderer>(true);
        Assert.That(surfaces,Has.Length.EqualTo(1));
        panel=surfaces[0];
    }

    [TearDown]
    public void Clear(){if(fixture)Object.DestroyImmediate(fixture);}

    [Test]
    public void WalkwayRetainsItsOwnCollisionAndPlateIsRecessed()
    {
        Assert.That(fixture.GetComponentsInChildren<Collider>(true),Is.Empty);
        Assert.That(fixture.GetComponentsInChildren<Rigidbody>(true),Is.Empty);
        Assert.That(panel.bounds.min.y,Is.EqualTo(-.010f).Within(.0001f));
        Assert.That(panel.bounds.max.y,Is.EqualTo(.037f).Within(.0001f));
        Assert.That(panel.bounds.size.x,Is.EqualTo(1.2f).Within(.0001f));
        Assert.That(panel.bounds.size.z,Is.EqualTo(1.2f).Within(.0001f));
    }

    [Test]
    public void OneSurfaceRetainsBothIndexAndPaintFields()
    {
        var mesh=panel.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(mesh.subMeshCount,Is.EqualTo(1));
        Assert.That(mesh.GetIndexCount(0)/3,Is.EqualTo(24464));
        Assert.That(panel.sharedMaterials,Has.Length.EqualTo(1));
        foreach(var key in new[]{VertexAttribute.Normal,VertexAttribute.Tangent,VertexAttribute.TexCoord0,VertexAttribute.TexCoord1})
            Assert.That(mesh.HasVertexAttribute(key),Is.True,key.ToString());
        var finish=panel.sharedMaterial;
        Assert.That(finish.shader.name,Is.EqualTo("Iron Tide/Capture plate"));
        Assert.That(finish.GetVector("_Sector"),Is.EqualTo(new Vector4(1,0,0,0)));
        Assert.That(finish.GetVector("_Status"),Is.EqualTo(Vector4.zero));
    }

    [TestCase("_MainTex",2048)]
    [TestCase("_Milling",2048)]
    [TestCase("_Ink",1024)]
    public void TextureHasSafeEdgesAndDistanceMips(string property,int width)
    {
        var tex=panel.sharedMaterial.GetTexture(property) as Texture2D;
        Assert.That(tex,Is.Not.Null);
        Assert.That(tex.width,Is.EqualTo(width));
        Assert.That(tex.height,Is.EqualTo(width));
        Assert.That(tex.wrapMode,Is.EqualTo(TextureWrapMode.Clamp));
        Assert.That(tex.mipmapCount,Is.GreaterThan(6));
        Assert.That(tex.isReadable,Is.False);
    }
}
