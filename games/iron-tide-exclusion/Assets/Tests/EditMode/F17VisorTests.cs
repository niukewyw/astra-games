using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class F17VisorTests
{
    private const string Studio = "_F17Studio";

    private static MeshRenderer Helmet(GameObject root) =>
        Array.Find(root.GetComponentsInChildren<MeshRenderer>(true), r => r.name == "Helmet");

    [Test]
    public void OriginalVisorSlotDefaultsToSceneReflections()
    {
        var helmet = Helmet(Resources.Load<GameObject>("Station/FoundryShoreOperator"));
        var materials = helmet.sharedMaterials;
        Assert.That(materials.Length, Is.EqualTo(helmet.GetComponent<MeshFilter>().sharedMesh.subMeshCount));
        Assert.That(Array.FindAll(materials, m => m.HasProperty(Studio)).Length, Is.EqualTo(1));
        var visor = materials[3];
        Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(visor)),
                    Is.EqualTo("d9e41c016991fdb49885b7e3065ceaa9"));
        Assert.That(visor.shader.name, Is.EqualTo("Iron Tide/F17 Visor"));
        Assert.That(ShaderUtil.ShaderHasError(visor.shader), Is.False);
        Assert.That(visor.GetFloat(Studio), Is.Zero);
        Assert.That(visor.GetFloat("_Metallic"), Is.EqualTo(.368f).Within(.0001f));
        Assert.That(visor.GetFloat("_Glossiness"), Is.EqualTo(.916f).Within(.0001f));
        Assert.That(visor.enableInstancing, Is.True);
    }

    [Test]
    public void ExhibitEnablesStudioOnlyForItsOwnGlass()
    {
        var fixture = new GameObject("F17 fixture");
        try
        {
            var source = Resources.Load<GameObject>("Station/FoundryShoreOperator");
            var sample = OperatorExhibit.Create(fixture.transform, null, TacticalStage.Layer);
            var other = Object.Instantiate(source, fixture.transform);
            var probe = new MaterialPropertyBlock();
            var helmet = Helmet(sample.gameObject);
            var property = Shader.PropertyToID(Studio);
            var stock = Helmet(source).sharedMaterials[3];
            Assert.That(helmet.sharedMaterials[3], Is.SameAs(stock));
            foreach (var renderer in sample.GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    renderer.GetPropertyBlock(probe, slot);
                    Assert.That(probe.GetFloat(property), Is.EqualTo(renderer == helmet && slot == 3 ? 1f : 0f));
                }
            }
            Helmet(other).GetPropertyBlock(probe, 3);
            Assert.That(probe.GetFloat(property), Is.Zero);
            Assert.That(stock.GetFloat(property), Is.Zero);
        }
        finally { Object.DestroyImmediate(fixture); }
    }
}
