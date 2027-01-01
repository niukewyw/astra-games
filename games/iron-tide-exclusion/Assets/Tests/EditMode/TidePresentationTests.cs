using System;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

/// <summary>Probe the actual calibrated prefabs at an oblique world pose,
/// including generated steam geometry and shutter endpoints.</summary>
public sealed class TidePresentationTests
{
    private GameObject fixture;
    private Transform wall;
    private T Mount<T>(string id) where T:Component
    {
        var prefab=Resources.Load<GameObject>("Station/"+id);
        Assert.That(prefab,Is.Not.Null,"missing calibrated "+id);
        fixture=Object.Instantiate(prefab);
        wall=fixture.transform;
        wall.SetPositionAndRotation(new Vector3(-4.7f,3.2f,5.1f),Quaternion.Euler(9,129,-11));
        return fixture.AddComponent<T>();
    }

    [TearDown]
    public void Clear()
    {
        if (fixture) Object.DestroyImmediate(fixture);
    }

    private Transform Part(string id)
    {
        var node=Array.Find(wall.GetComponentsInChildren<Transform>(true),t=>t.name==id);
        Assert.That(node,Is.Not.Null,id);
        return node;
    }
    private Vector3 Point(Transform t)=>wall.InverseTransformPoint(t.position);
    private static void Near(Vector3 actual,Vector3 expected)
        =>Assert.That(Vector3.Distance(actual,expected),Is.LessThan(.0005f),actual+" vs "+expected);
    private MeshRenderer Surface(string key)=>Part(key).GetComponent<MeshRenderer>();
    private static void Draws(MeshRenderer renderer,bool expected)
        =>Assert.That(renderer.enabled && !renderer.forceRenderingOff,Is.EqualTo(expected),renderer.name);

    [Test]
    public void RealVentMapsThreeOutletsAndHasNoDamageColliders()
    {
        var vent=Mount<TideVentRig>("TideVent");
        int before=wall.GetComponentsInChildren<Collider>(true).Length;
        vent.Bind(wall);
        int after=wall.GetComponentsInChildren<Transform>(true).Length;
        vent.Bind(wall);
        Assert.That(vent.Bound);
        Assert.That(wall.GetComponentsInChildren<Transform>(true).Length,Is.EqualTo(after));
        Assert.That(wall.GetComponentsInChildren<Collider>(true).Length,Is.EqualTo(before));
        Near(Point(vent.JetL),new Vector3(-.626f,.862f,.222f));
        Near(Point(vent.JetC),new Vector3(0,.862f,.222f));
        Near(Point(vent.JetR),new Vector3(.626f,.862f,.222f));
        Near(Point(vent.Impact),new Vector3(0,.862f,4.5f));
        Near(Point(vent.WarningSource),new Vector3(.095f,1.718f,.237f));
        Draws(Surface("Purge mist"),false);
        Draws(Surface("Pressure boundary"),false);
    }

    [Test]
    public void WarningMovesMechanicsWithoutGasAndReleaseClearsTheEntireOpening()
    {
        var vent=Mount<TideVentRig>("TideVent");
        vent.Bind(wall);
        var hi=Part("GateUpper");
        var lo=Part("GateLower");
        var rotor=Part("ImpellerC");
        var gauge=Part("GaugeNeedle");
        var high=Point(hi);
        var low=Point(lo);
        var fan=rotor.rotation;
        var zero=gauge.rotation;
        vent.SeekForProbe(.72f,0,.08f);
        Assert.That(vent.Opening,Is.InRange(.1f,.45f));
        Assert.That(Quaternion.Angle(gauge.rotation,zero),Is.GreaterThan(100));
        Assert.That(Quaternion.Angle(rotor.rotation,fan),Is.GreaterThan(5));
        Draws(Surface("Purge mist"),false);
        Draws(Surface("Pressure boundary"),true);
        vent.SeekForProbe(1,1,.05f);
        Near(Point(hi),high+Vector3.up*.318f);
        Near(Point(lo),low-Vector3.up*.318f);
        Draws(Surface("Purge mist"),true);
        vent.SeekForProbe(0,0,.016f);
        Draws(Surface("Purge mist"),false);
        Draws(Surface("Pressure boundary"),false);
        vent.SeekForProbe(0,0,.4f);
        Near(Point(hi),high);
        Near(Point(lo),low);
        Assert.That(Quaternion.Angle(gauge.rotation,zero),Is.LessThan(.1f));
    }

    [Test]
    public void PressureEdgesMatchGameplayAndFogUsesOneReusableMesh()
    {
        var vent=Mount<TideVentRig>("TideVent");
        vent.Bind(wall);
        var fog=Part("Purge mist").GetComponent<MeshFilter>().sharedMesh;
        var border=Part("Pressure boundary").GetComponent<MeshFilter>().sharedMesh;
        int nodes=wall.GetComponentsInChildren<Transform>(true).Length;
        for(int i=0;i<121;i++) vent.SeekForProbe(1,1,1f/60f);
        Assert.That(Part("Purge mist").GetComponent<MeshFilter>().sharedMesh,Is.SameAs(fog));
        Assert.That(fog.vertexCount,Is.EqualTo(312));
        Assert.That(border.vertexCount,Is.EqualTo(144));
        var v=border.vertices;
        for (int side=0;side<2;side++)
        {
            float sign=side==0 ? -1f : 1f;
            int offset=side*72;
            float edge=side==0 ? v[offset].x : v[offset+1].x;
            Assert.That(edge,Is.EqualTo(1.02f*sign).Within(.0001f));
            Assert.That(v[offset].z,Is.EqualTo(.17f).Within(.0001f));
            Assert.That(v[offset+2].z,Is.EqualTo(4.56f).Within(.0001f));
            Assert.That(TideVent.Exposed(new Vector3(edge-.001f*sign,0,2)),Is.True);
            Assert.That(TideVent.Exposed(new Vector3(edge+.001f*sign,0,2)),Is.False);
        }
        float far=0;
        foreach (var p in fog.vertices)
        {
            Assert.That(float.IsFinite(p.sqrMagnitude),Is.True);
            far=Mathf.Max(far,p.z);
        }
        Assert.That(far,Is.GreaterThan(4.48f));
        Assert.That(wall.GetComponentsInChildren<Transform>(true).Length,Is.EqualTo(nodes));
    }

    [Test]
    public void LeverMovesFirstThenBothShuttersClearTheShotCapsules()
    {
        var latch=Mount<TideLatchRig>("TideLatch");
        latch.Bind(wall);
        var arm=Point(latch.Handle);
        Near(arm,new Vector3(0,.675f,.57f));
        Near(Point(latch.TubeL),new Vector3(-.31f,1.48f,.443f));
        Near(Point(latch.TubeR),new Vector3(.31f,1.48f,.443f));
        var a=Part("ShieldL");
        var b=Part("ShieldR");
        var a0=Point(a);
        var b0=Point(b);
        latch.SetState(.17f,0);
        Assert.That(Point(latch.Handle).y,Is.LessThan(arm.y-.048f));
        Near(Point(a),a0);
        Near(Point(b),b0);
        for(int i=0;i<=120;i++) latch.SetState(i/120f,0);
        Near(Point(a),a0+Vector3.left*.538f);
        Near(Point(b),b0+Vector3.right*.538f);
        Assert.That(Mathf.Abs(Point(a).x)-.266f,Is.GreaterThan(.31f+.159f));
        Assert.That(Point(latch.Handle).y,Is.LessThan(.57f));
        latch.SetState(0,0);
        Near(Point(latch.Handle),arm);
        Near(Point(a),a0);
        Near(Point(b),b0);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void BothBreakOrdersKeepTheOtherTargetLive(int first)
    {
        var latch=Mount<TideLatchRig>("TideLatch");
        latch.Bind(wall);
        latch.SetState(1,0);
        string hit=first==1?"L":"R",other=first==1?"R":"L";
        var lens=Surface("GlassL_Mesh").sharedMaterial;
        Assert.That(lens.name,Is.EqualTo("TideGlass"));
        Assert.That(lens.color.a,Is.InRange(.2f,.35f));
        Assert.That(lens.renderQueue,Is.GreaterThanOrEqualTo(3000));
        Assert.That(lens.GetFloat("_ZWrite"),Is.Zero);
        foreach (var id in new[]{"GlassL_Mesh","GlassR_Mesh","ShardL_Mesh","ShardR_Mesh"})
            Assert.That(Surface(id).sharedMaterial,Is.SameAs(lens));
        latch.SetState(1,first);
        Draws(Surface("Core"+hit+"_Mesh"),false);
        Draws(Surface("Glass"+hit+"_Mesh"),false);
        Draws(Surface("Shard"+hit+"_Mesh"),true);
        Draws(Surface("Rupture"+hit+"_Mesh"),true);
        Draws(Surface("Glass fragments "+hit),true);
        Draws(Surface("Core"+other+"_Mesh"),true);
        Draws(Surface("Glass fragments "+other),false);
        latch.StepForProbe(.8f);
        latch.SetState(1,3);
        Draws(Surface("Glass fragments "+hit),false);
        Draws(Surface("Glass fragments "+other),true);
        latch.StepForProbe(.8f);
        Draws(Surface("Glass fragments "+other),false);
        Draws(Surface("Core"+other+"_Mesh"),false);
        latch.SetState(0,0);
        Draws(Surface("Core"+hit+"_Mesh"),true);
        Draws(Surface("Rupture"+hit+"_Mesh"),false);
    }

    [Test]
    public void RestoredBrokenCabinetDoesNotPlayTheImpactTwice()
    {
        var latch=Mount<TideLatchRig>("TideLatch");
        latch.Bind(wall);
        latch.SetState(1f,3);
        latch.SetState(1f,3);
        foreach (var side in new[]{"L","R"})
        {
            Draws(Surface("Glass fragments "+side),false);
            Draws(Surface("Core"+side+"_Mesh"),false);
            Draws(Surface("Shard"+side+"_Mesh"),true);
        }
    }
}
