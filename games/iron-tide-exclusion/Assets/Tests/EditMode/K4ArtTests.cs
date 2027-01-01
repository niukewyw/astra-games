using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public sealed class K4ArtTests
{
    [Test]
    public void PublishedDeviceUsesMetricAnchorsAndFourDrawSurfaces()
    {
        var source=Resources.Load<GameObject>("Station/K4");
        Assert.That(source,Is.Not.Null);
        var root=Object.Instantiate(source,Vector3.zero,Quaternion.identity);
        try
        {
            var parts=new Dictionary<string,MeshRenderer>();
            uint total=0;
            foreach(var item in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                parts.Add(item.name,item);
                var mesh=item.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.subMeshCount,Is.EqualTo(1));
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.Normal),Is.True);
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord0),Is.True);
                total+=mesh.GetIndexCount(0)/3;
            }
            Assert.That(total,Is.EqualTo(66364));
            Assert.That(parts.Count,Is.EqualTo(4));
            Assert.That(root.GetComponentsInChildren<Collider>(true),Is.Empty);
            var core=new Vector3(.15809547f,.20076184f,.03419114f);
            foreach(string id in new[]{"K4_Star","K4_Halo"})
                Assert.That(Vector3.Distance(core,parts[id].bounds.center), Is.LessThan(.00025f));
            var body=parts["K4_Shell"];
            var box=body.bounds;
            Assert.That(Mathf.Abs(box.min.y),Is.LessThan(.00015f));
            Assert.That(Vector3.Distance(box.size,new Vector3(.650591f,.374717f,.275977f)),Is.LessThan(.0008f));
            Assert.That(body.GetComponent<MeshFilter>().sharedMesh.HasVertexAttribute(VertexAttribute.Tangent),Is.True);
            Assert.That(parts["K4_Star"].sharedMaterial.shader.name,Is.EqualTo("Iron Tide/K4 ion lamp"));
            Assert.That(parts["K4_Star"].sharedMaterial.GetFloat("_Star"),Is.EqualTo(1));
            Assert.That(parts["K4_Indicator"].sharedMaterial.GetFloat("_Star"),Is.Zero);
            Assert.That(parts["K4_Halo"].sharedMaterial.shader.name,Is.EqualTo("Iron Tide/K4 circulating field"));
            Assert.That(body.sharedMaterial.shader.name,Is.EqualTo("Iron Tide/K4 ceramic and enamel"));
            foreach(string slot in new[]{"_MainTex","_Response"})
            {
                var stock=(Texture2D)body.sharedMaterial.GetTexture(slot);
                Assert.That(stock,Is.Not.Null);
                Assert.That(stock.width,Is.EqualTo(4096));
                Assert.That(stock.height,Is.EqualTo(4096));
                Assert.That(stock.mipmapCount,Is.EqualTo(13));
                Assert.That(stock.wrapMode,Is.EqualTo(TextureWrapMode.Clamp));
                Assert.That(stock.filterMode,Is.EqualTo(FilterMode.Trilinear));
            }
        }
        finally {Object.DestroyImmediate(root);}
    }
}
