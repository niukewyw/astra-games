using NUnit.Framework;
using UnityEngine;

// Exercise the imported hinge bases, not just a synthetic unit vector.
public sealed class SentinelBoreRigTests
{
    private GameObject actor;
    private SentinelPose pose;
    private Vector3 Eye=>actor.transform.position+Vector3.up*EnemyAI.EyeOffset;
    private Vector3 Forward=>actor.transform.forward;

    private void Mount(EnemyType type)
    {
        var prefab=Resources.Load<GameObject>("Station/Sentry"+type);
        Assert.That(prefab,Is.Not.Null);
        actor=new GameObject("Live barrel alignment");
        actor.transform.SetPositionAndRotation(new Vector3(15f,1.09f,24f),Quaternion.Euler(0f,123f,0f));
        var model=Object.Instantiate(prefab,actor.transform,false).transform;
        pose=actor.AddComponent<SentinelPose>();
        pose.BindForProbe(type,model);
    }

    [TearDown]
    public void Release()
    {
        if(actor)Object.DestroyImmediate(actor);
    }

    private SentinelBore Train(Vector3 aim)
    {
        for(int i=0;i<24;++i)pose.TickForProbe(1f/60f,aim,1,1);
        Assert.That(((ISentinelBore)pose).TryGetChargingBore(out var bore),Is.True);
        Assert.That(Vector3.Distance(pose.ChargingMuzzle.position,bore.Origin),Is.LessThan(.0001f));
        Assert.That(bore.Axis.magnitude,Is.EqualTo(1).Within(.0001f));
        return bore;
    }

    [TestCase(EnemyType.Scout,5.25f)]
    [TestCase(EnemyType.Scout,-5.25f)]
    [TestCase(EnemyType.Guardian,5.25f)]
    [TestCase(EnemyType.Guardian,-5.25f)]
    public void OppositeGalleryRetainsALegalLineAtDistance(EnemyType type,float dy)
    {
        Mount(type);
        Vector3 aim=Eye+Forward*16+Vector3.up*dy;
        var bore=Train(aim);
        Assert.That(bore.WithinTravel(Forward,aim),Is.True);
        Assert.That(bore.Aligned(aim),Is.True);
        Assert.That(Vector3.Angle(aim-bore.Origin,bore.Axis),Is.LessThan(.5f));
    }

    [TestCase(EnemyType.Scout,5.25f)]
    [TestCase(EnemyType.Scout,-5.25f)]
    [TestCase(EnemyType.Guardian,5.25f)]
    [TestCase(EnemyType.Guardian,-5.25f)]
    public void ASettledBarrelReallyStopsAtTwentySevenDegrees(EnemyType type,float dy)
    {
        Mount(type);
        Vector3 aim=Eye+Forward*5.8f+Vector3.up*dy;
        var bore=Train(aim);
        float pitch=Mathf.Asin(bore.Axis.y)*Mathf.Rad2Deg;
        Assert.That(pitch,Is.EqualTo(Mathf.Sign(dy)*27f).Within(.08f));
        Assert.That(bore.WithinTravel(Forward,aim),Is.False);
        Assert.That(bore.Aligned(aim),Is.False);
        Assert.That(Vector3.Angle(aim-bore.Origin,bore.Axis),Is.GreaterThan(8f));
    }

    [Test]
    public void RightTubeThenLeftTubeKeepSeparateRestAxes()
    {
        Mount(EnemyType.Guardian);
        var target=Eye+Forward*7f;
        var first=Train(target);
        var charged=pose.ChargingMuzzle;
        Assert.That(charged.name,Is.EqualTo("MuzzleR"));
        Assert.That(first.Aligned(target),Is.True);
        pose.TickForProbe(1f/60f,target,1f,0f,fired:true);
        Assert.That(pose.Muzzle,Is.SameAs(charged));
        Assert.That(pose.ChargingMuzzle.name,Is.EqualTo("MuzzleL"));
        var next=Train(target);
        Assert.That(next.Aligned(target),Is.True);
        Assert.That(Vector3.Distance(first.Origin,next.Origin),Is.GreaterThan(.6f));
        Assert.That(Vector3.Angle(first.Axis,next.Axis),Is.GreaterThan(4f));
        pose.TickForProbe(1f/60f,target,1f,0f,fired:true);
        Assert.That(pose.Muzzle.name,Is.EqualTo("MuzzleL"));
        Assert.That(pose.ChargingMuzzle.name,Is.EqualTo("MuzzleR"));
    }

    [Test]
    public void UnboundOrDisabledPoseDoesNotInventALaunchPoint()
    {
        actor=new GameObject("Unbound");
        var rig=actor.AddComponent<SentinelPose>();
        Assert.That(((ISentinelBore)rig).TryGetChargingBore(out _),Is.False);
        var prefab=Resources.Load<GameObject>("Station/SentryScout");
        rig.BindForProbe(EnemyType.Scout,Object.Instantiate(prefab,actor.transform,false).transform);
        rig.enabled=false;
        Assert.That(((ISentinelBore)rig).TryGetChargingBore(out _),Is.False);
    }
}
