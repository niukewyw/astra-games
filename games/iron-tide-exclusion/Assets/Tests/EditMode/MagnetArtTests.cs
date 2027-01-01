using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class MagnetArtTests
{
    private static Transform Model()
    {
        var spec = Resources.Load<WeaponProfile>("Station/MagnetSpec");
        Assert.That(spec, Is.Not.Null);
        Assert.That(spec.IsValid && !spec.Heavy, Is.True);
        Assert.That(spec.viewModel, Is.EqualTo(Resources.Load<GameObject>("Station/Magnet")));
        return spec.viewModel.transform;
    }

    [Test]
    public void MagnetRetainsTheStandardHandsAndAimLine()
    {
        var root = Model();
        var nodes = root.GetComponentsInChildren<Transform>(true);
        Vector3 At(string name) => root.InverseTransformPoint(nodes.Single(t => t.name == name).position);
        Assert.That(Vector3.Distance(At("Muzzle") - At("Breech"), Vector3.forward * .521f),
            Is.LessThan(.0005f));
        Assert.That(Vector3.Distance(At("Sight"), new Vector3(0, .125f, .057f)), Is.LessThan(.0005f));
        Assert.That(Vector3.Distance(At("Magazine"), new Vector3(0, -.024f, .108f)), Is.LessThan(.0005f));
        var hands = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Assert.That(hands, Has.Length.EqualTo(2));
        foreach (var hand in hands)
        {
            Assert.That(hand.bones.Length, Is.GreaterThanOrEqualTo(17));
            Assert.That(hand.bones.All(t => t != null), Is.True);
            Assert.That(hand.sharedMaterial.name, Is.EqualTo("PrismSurface"));
        }
    }

    [Test]
    public void TheChargeEmitterAndBothSlidingShoesHaveIndependentNodes()
    {
        var root = Model();
        var nodes = root.GetComponentsInChildren<Transform>(true);
        var halo = nodes.Single(t => t.name == "ChargeHalo_Mesh").GetComponent<MeshRenderer>();
        Assert.That(halo, Is.Not.Null);
        var surface = halo.sharedMaterial;
        Assert.That(surface.name, Is.EqualTo("MagnetSurface"));
        Assert.That(surface.renderQueue, Is.LessThan(3000));
        Assert.That(surface.GetTexture("_EmissionMap"), Is.Not.Null);
        Assert.That(surface.HasProperty("_EmissionColor"), Is.True);
        foreach (var side in new[] { -1, 1 })
        {
            var runner = nodes.Single(t => t.name == (side < 0 ? "CapacitorL" : "CapacitorR"));
            var start = root.InverseTransformPoint(runner.position);
            Assert.That(Vector3.Distance(start, new Vector3(.05f * side, .068f, -.006f)),
                Is.LessThan(.0005f));
            Assert.That(runner.GetComponentsInChildren<MeshRenderer>(true), Has.Length.EqualTo(1));
            Assert.That(halo.transform.IsChildOf(runner), Is.False);
        }
    }

    [Test]
    public void TheReloadClipBindsToMagnetWithoutReplacingTheP7Take()
    {
        var root = Model();
        var actuator = root.GetComponent<PrismActuator>();
        Assert.That(actuator, Is.Not.Null);
        using var data = new SerializedObject(actuator);
        var clip = data.FindProperty("reload").objectReferenceValue as AnimationClip;
        Assert.That(clip, Is.Not.Null);
        Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo("Assets/Art/Integrated/MagnetReload.anim"));
        var paths = AnimationUtility.GetCurveBindings(clip).Select(b => b.path).Distinct().ToArray();
        Assert.That(paths.Length, Is.GreaterThanOrEqualTo(18));
        Assert.That(paths.Any(p => p.EndsWith("/Magazine")), Is.True);
        foreach (var path in paths) Assert.That(root.Find(path), Is.Not.Null, path);
    }
}
