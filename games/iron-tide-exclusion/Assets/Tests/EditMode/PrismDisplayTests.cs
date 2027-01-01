using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class PrismDisplayTests
{
    [Test]
    public void ReceiverPadsFitEveryWeaponWithoutAccumulatingTravel()
    {
        var asset=Resources.Load<GameObject>("Station/Inspection");
        var bench=Object.Instantiate(asset);
        try
        {
            var cradle=bench.GetComponent<InspectionCradle>();
            var rear=System.Array.Find(bench.GetComponentsInChildren<Transform>(),p=>p.name.StartsWith("ShoeA_"));
            var front=System.Array.Find(bench.GetComponentsInChildren<Transform>(),p=>p.name.StartsWith("ShoeB_"));
            var first=Vector3.zero;
            foreach(string key in new[]{"PrismV2","Caldera","Magnet","PrismV2"})
            {
                var profile=Resources.Load<WeaponProfile>("Station/"+key+"Spec");
                var fit=cradle.Place(profile);
                Assert.That(fit.profile,Is.SameAs(profile));
                Assert.That(fit.aftTravel,Is.InRange(-.005f,.010f));
                Assert.That(fit.foreTravel,Is.InRange(-.005f,.010f));
                Assert.That(fit.height,Is.InRange(.025f,.125f));
                var measured=new Vector3(bench.transform.InverseTransformPoint(rear.position).y,
                    bench.transform.InverseTransformPoint(front.position).y,fit.height);
                Assert.That(measured.x,Is.EqualTo(fit.aftTravel).Within(.00001f));
                Assert.That(measured.y,Is.EqualTo(fit.foreTravel).Within(.00001f));
                if(key!="PrismV2")continue;
                if(first==Vector3.zero)first=measured;
                else Assert.That(Vector3.Distance(first,measured),Is.LessThan(.00001f));
            }
        }
        finally {Object.DestroyImmediate(bench);}
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void WorkbenchHasOnlyTheSolidWeaponWithUnmodifiedHierarchy(string key)
    {
        var profile=Resources.Load<WeaponProfile>("Station/"+key+"Spec");
        var parent=new GameObject("Workbench") {layer=26};
        parent.transform.SetPositionAndRotation(new Vector3(-19,3,26),Quaternion.Euler(-4,39,8));
        try
        {
            var display=PrismActuator.CreateDisplay(profile,parent.transform);
            Assert.That(display.parent,Is.SameAs(parent.transform));
            var all=display.GetComponentsInChildren<Transform>(true);
            Transform Part(string id)=>System.Array.Find(all,t=>t.name==id);
            foreach(var t in all) Assert.That(t.gameObject.layer,Is.EqualTo(26));
            foreach(var keyName in new[]{"SupportHand","TriggerHand","Reticle","L_Index1","R_Thumb3"})
                Assert.That(Part(keyName).gameObject.activeInHierarchy,Is.False,keyName);
            Assert.That(display.GetComponentsInChildren<SkinnedMeshRenderer>(),Is.Empty);
            Assert.That(display.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length,Is.EqualTo(2));
            Assert.That(display.GetComponentInChildren<Animator>().enabled,Is.False);
            Assert.That(display.GetComponentInChildren<PrismActuator>().Ready,Is.False);
            Assert.That(Part("Bolt").gameObject.activeInHierarchy);
            Assert.That(Part("Magazine").gameObject.activeInHierarchy);
            if(profile.Heavy) Assert.That(Part("Pump").gameObject.activeInHierarchy);
            var direction=Part("Muzzle").position-Part("Breech").position;
            Assert.That(Vector3.Dot(direction.normalized,display.forward),Is.GreaterThan(.9999f));
            int solid=0;
            foreach(var part in display.GetComponentsInChildren<MeshRenderer>())
            {
                bool opaque=part.sharedMaterial.renderQueue<3000;
                Assert.That(part.shadowCastingMode,Is.EqualTo(opaque ? ShadowCastingMode.On : ShadowCastingMode.Off));
                if(opaque) solid++;
            }
            Assert.That(solid,Is.GreaterThanOrEqualTo(4));
            Assert.That(profile.viewModel.GetComponent<PrismActuator>().enabled,Is.True);
            foreach(var skin in profile.viewModel.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                Assert.That(skin.enabled,Is.True);
        }
        finally { Object.DestroyImmediate(parent); }
    }
}
