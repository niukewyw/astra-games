using NUnit.Framework;
using UnityEngine;

/// <summary>Checks instantiated assets after Station rebuild. No resources are modified.</summary>
public sealed class SentinelSurfaceTests
{
    [TestCase("SentryScout",true,39)]
    [TestCase("SentryGuardian",true,57)]
    [TestCase("SentryHoist",true,75)]
    [TestCase("TideVent",false,10)]
    [TestCase("TideLatch",false,14)]
    public void EveryLodAndFixtureUsesItsOwnSharedFinish(string name,bool patrol,int count)
    {
        var prefab=Resources.Load<GameObject>("Station/"+name);
        Assert.That(prefab,Is.Not.Null,name);
        var renderers=prefab.GetComponentsInChildren<MeshRenderer>(true);
        Assert.That(renderers.Length,Is.EqualTo(count));
        string family=patrol ? "SentinelPatrol" : "Sentinel";
        int glass=0;
        Material common=null;
        foreach(var renderer in renderers)
        {
            var mat=renderer.sharedMaterial;
            Assert.That(mat,Is.Not.Null,renderer.name);
            if(name=="TideLatch" && (renderer.name=="GlassL_Mesh" || renderer.name=="GlassR_Mesh" ||
                renderer.name=="ShardL_Mesh" || renderer.name=="ShardR_Mesh"))
            {
                Assert.That(mat.name,Is.EqualTo("TideGlass"),renderer.name);
                glass++;
                continue;
            }
            if(!common) common=mat;
            Assert.That(mat,Is.SameAs(common),renderer.name);
            Assert.That(mat.name,Is.EqualTo(family+"Surface"),renderer.name);
        }
        Assert.That(glass,Is.EqualTo(name=="TideLatch" ? 4 : 0));
        Assert.That(common.mainTexture.name,Is.EqualTo(family+"_Base"));
        Assert.That(common.GetTexture("_BumpMap").name,Is.EqualTo(family+"_N"));
        Assert.That(common.GetTexture("_MetallicGlossMap").name,Is.EqualTo(family+"_Metal"));
        Assert.That(common.GetTexture("_EmissionMap").name,Is.EqualTo(family+"_E"));
    }
}
