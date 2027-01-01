using NUnit.Framework;
using UnityEngine;

// Tests the final pooled line vertices through two actual, independent cameras.
// Recoil, lens changes and a yaw step happen after the original world-space shot.
public sealed class MuzzleProjectionTests
{
    private GameObject host;
    private Camera world,hands;
    private PrismRig rig;
    private CombatEffects fx;
    private WeaponProfile profile;

    private Camera Lens(string label,Transform parent,float fov)
    {
        var camera=new GameObject(label).AddComponent<Camera>();
        camera.enabled=false;
        camera.transform.SetParent(parent,false);
        camera.pixelRect=new Rect(0,0,1600,900);
        camera.aspect=16f/9f;
        camera.nearClipPlane=.012f;
        camera.fieldOfView=fov;
        return camera;
    }

    private void Equip(string model)
    {
        host=new GameObject("Muzzle projection fixture");
        world=Lens("World",host.transform,97f);
        world.transform.SetPositionAndRotation(new Vector3(-8.6f,2.1f,12f),Quaternion.Euler(11,48,1));
        hands=Lens("Viewmodel",world.transform,78f);
        fx=host.AddComponent<CombatEffects>();
        fx.Prepare(world,hands);
        profile=Resources.Load<WeaponProfile>("Station/"+model+"Spec");
        Assert.That(profile && profile.IsValid,Is.True);
        rig=new GameObject(model).AddComponent<PrismRig>();
        rig.transform.SetParent(hands.transform,false);
        rig.transform.localPosition=profile.hipPosition;
        rig.OpenForProbe(profile);
    }

    [TearDown]
    public void Release()
    {
        if (rig) rig.CloseForProbe();
        if (host) Object.DestroyImmediate(host);
    }

    private Vector3 Shoot()
    {
        var endpoint=world.ViewportToWorldPoint(new Vector3(.51f,.46f,25f));
        fx.Flash(rig,profile.Heavy);
        if (profile.Heavy)
        {
            fx.Trace(rig.LeftRail,endpoint,profile.trail,true);
            fx.Trace(rig.RightRail,endpoint+world.transform.right*.63f,profile.trail,true);
        }
        else fx.Trace(rig.Muzzle,endpoint,profile.trail,false);
        return endpoint;
    }

    private void Aligned(float seconds)
    {
        fx.SeekForProbe(seconds);
        bool aligned=fx.CheckBoresForProbe(rig,profile.Heavy,out var flashes,out var traces,out var error);
        Assert.That(flashes,Is.EqualTo(profile.Heavy ? 14 : 9));
        Assert.That(traces,Is.EqualTo(profile.Heavy ? 2 : 1));
        Assert.That(error,Is.LessThan(.1f),"visible muzzle to tracer error in pixels");
        Assert.That(aligned,Is.True,"wrong rail, lamp or world endpoint");
    }

    [TestCase("PrismV2",62f)]
    [TestCase("PrismV2",104f)]
    [TestCase("Caldera",62f)]
    [TestCase("Caldera",104f)]
    public void RecoilAndFocusChangesKeepBothLensesAligned(string model,float worldFov)
    {
        Equip(model);
        var stale=rig.Muzzle.position;
        Vector3 end=Shoot();
        rig.transform.localPosition+=new Vector3(0,.003f,-.037f)*profile.recoil;
        rig.transform.localRotation=Quaternion.Euler(-3.2f*profile.recoil,0,-.58f*profile.recoil);
        world.fieldOfView=worldFov;
        Vector2 before=hands.WorldToScreenPoint(stale);
        Vector2 current=hands.WorldToScreenPoint(rig.Muzzle.position);
        Assert.That(Vector2.Distance(before,current),Is.GreaterThan(5f),"fixture did not reproduce the original gap");
        Aligned(0);
        hands.fieldOfView=64f;
        world.fieldOfView=worldFov*.81f;
        world.transform.Rotate(2,-8,0,Space.Self);
        rig.transform.localPosition=Vector3.Lerp(profile.hipPosition,profile.aimPosition,.5f);
        Aligned(1f/60f);
        hands.fieldOfView=53f;
        world.fieldOfView=worldFov*.67f;
        rig.transform.SetLocalPositionAndRotation(profile.aimPosition,Quaternion.identity);
        Aligned(2f/60f);
        int endpointCount=0;
        foreach (var line in host.GetComponentsInChildren<LineRenderer>())
            if (line.enabled && line.gameObject.layer==0 && Vector3.Distance(line.GetPosition(1),end)<.00001f)
                endpointCount++;
        Assert.That(endpointCount,Is.EqualTo(1),"original world hit was lost or duplicated");
    }

    [Test]
    public void AWallCloserThanTheWeaponNeverDrawsABackwardRay()
    {
        Equip("PrismV2");
        var wall=world.ViewportToWorldPoint(new Vector3(.5f,.5f,.28f));
        fx.Trace(rig.Muzzle,wall,profile.trail,false);
        fx.SeekForProbe(0f);
        foreach (var line in host.GetComponentsInChildren<LineRenderer>()) Assert.That(line.enabled,Is.False);
    }

    [Test]
    public void InactiveWeaponReleasesAllAttachedEffectsWithoutReappearing()
    {
        Equip("Caldera");
        Shoot();
        Aligned(0f);
        rig.gameObject.SetActive(false);
        fx.SeekForProbe(.012f);
        rig.gameObject.SetActive(true);
        fx.SeekForProbe(.027f);
        foreach (var line in host.GetComponentsInChildren<LineRenderer>()) Assert.That(line.enabled,Is.False);
        Assert.That(fx.GetComponentInChildren<Light>().enabled,Is.False);
    }

    [Test]
    public void DebrisCannotOverwriteAnUnrenderedShot()
    {
        Equip("Caldera");
        var end=Shoot();
        for (int i=0;i<4;i++) fx.Rupture(end,true);
        Aligned(0f);
        fx.SeekForProbe(.06f);
        Assert.That(fx.GetComponentInChildren<Light>().enabled,Is.False);
        int fragments=0;
        foreach (var line in host.GetComponentsInChildren<LineRenderer>())
            if (line.enabled)
            {
                Assert.That(line.gameObject.layer,Is.EqualTo(0));
                fragments++;
            }
        Assert.That(fragments,Is.GreaterThan(0),"debris unexpectedly cleared with the shot");
    }
}
