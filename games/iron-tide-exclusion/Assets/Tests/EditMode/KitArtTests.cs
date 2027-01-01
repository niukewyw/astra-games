using System.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class KitArtTests
{
    private static GameObject Load(string id)
    {
        var prefab = Resources.Load<GameObject>("Station/Foundry" + id);
        Assert.That(prefab, Is.Not.Null);
        Assert.That(prefab.transform.localScale, Is.EqualTo(Vector3.one));
        Assert.That(prefab.GetComponentsInChildren<Collider>(true), Is.Empty);
        Assert.That(prefab.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
        Assert.That(prefab.GetComponentsInChildren<Light>(true), Is.Empty);
        foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            Assert.That(renderer.sharedMaterials.All(m => m && m.name.StartsWith("FND_")), Is.True);
        return prefab;
    }

    private static Bounds Extent(GameObject root)
    {
        var result = new Bounds(Vector3.zero, Vector3.zero);
        foreach (var part in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var bounds = part.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                result.Encapsulate(root.transform.InverseTransformPoint(part.transform.TransformPoint(corner)));
            }
        }
        return result;
    }

    [Test]
    public void BeltToolHasAForwardBladeAndPalmOrigin()
    {
        var knife = Load("MineKnife");
        var bounds = Extent(knife);
        Assert.That(bounds.min.z, Is.EqualTo(-.082f).Within(.0004f));
        Assert.That(bounds.max.z, Is.EqualTo(.255f).Within(.0004f));
        var blade = knife.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "KnifeFacet");
        CollectionAssert.AreEquivalent(new[] { "FND_Nickel", "FND_Forge", "FND_Carbon", "FND_Ochre" },
            blade.sharedMaterials.Select(m => m.name));
    }

    [Test]
    public void CarryAndPulseFaceRemainIndependentOfTheFlightBody()
    {
        var pod = Load("PulsePod");
        var nodes = pod.GetComponentsInChildren<MeshRenderer>(true);
        var lever = nodes.Single(r => r.name == "PulseCarry");
        var signal = nodes.Single(r => r.name == "Signal_PulsePod");
        var bounds = Extent(pod);
        Assert.That(bounds.min.y, Is.EqualTo(-.060f).Within(.0004f));
        Assert.That(bounds.max.y, Is.EqualTo(.074f).Within(.0004f));
        Assert.That(bounds.max.z, Is.EqualTo(.042f).Within(.0004f));
        Assert.That(Vector3.Distance(pod.transform.InverseTransformPoint(lever.transform.position),
            Vector3.up * .048f), Is.LessThan(.0003f));
        Assert.That(Vector3.Distance(pod.transform.InverseTransformPoint(signal.transform.position),
            Vector3.forward * .042f), Is.LessThan(.0003f));
        Assert.That(signal.sharedMaterials.Length, Is.EqualTo(1));
        Assert.That(signal.sharedMaterial.name, Is.EqualTo("FND_Cyan"));
        Assert.That(signal.sharedMaterial.HasProperty("_EmissionColor"), Is.True);
    }
}
