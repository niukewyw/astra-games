using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class TacticalExhibitTests
{
    [Test]
    public void EquipmentUsesLiveBindingsAndKeepsTheProjectorFirst()
    {
        var settings=new GameSettings();
        var guide=GearSpecimen.Guide;
        Assert.That(guide.Length,Is.EqualTo(8));
        Assert.That(guide[0].Asset,Is.EqualTo("K4"));
        Assert.That(guide[1].Asset,Is.EqualTo("FoundryMineKnife"));
        Assert.That(guide[2].Asset,Is.EqualTo("FoundryPulsePod"));
        Assert.That(guide[3].Asset,Is.EqualTo("A4"));
        Assert.That(guide[4].Asset,Is.EqualTo("L5"));
        Assert.That(guide[5].Asset,Is.EqualTo("R8"));
        Assert.That(GearSpecimen.Cycle(4,1),Is.EqualTo(5));
        Assert.That(GearSpecimen.Cycle(0,-1),Is.EqualTo(7));
        Assert.That(GearSpecimen.Cycle(5,1),Is.EqualTo(6));
        Assert.That(GearSpecimen.Cycle(6,1),Is.EqualTo(7));
        Assert.That(GearSpecimen.Cycle(7,1),Is.Zero);
        Assert.That(settings.TryBind(BindingAction.Deploy,KeyCode.Mouse3,out _),Is.True);
        Assert.That(settings.TryBind(BindingAction.Knife,KeyCode.Keypad6,out _),Is.True);
        Assert.That(settings.TryBind(BindingAction.Throw,KeyCode.LeftAlt,out _),Is.True);
        Assert.That(settings.TryBind(BindingAction.CycleGear,KeyCode.Mouse4,out _),Is.True);
        Assert.That(guide[0].Describe(0,settings),Does.Contain(HeliosUI.KeyName(KeyCode.Mouse3)));
        Assert.That(guide[1].Describe(0,settings),Does.Contain(HeliosUI.KeyName(KeyCode.Keypad6)));
        var names=new HashSet<string>();
        for(int i=0;i<guide.Length;i++)
        {
            var card=guide[i];
            Assert.That(names.Add(card.Title),Is.True);
            Assert.That(Resources.Load<GameObject>("Station/"+card.Asset),Is.Not.Null);
            Assert.That(new HashSet<string>(card.Labels).Count,Is.EqualTo(3));
            var lines=new HashSet<string>();
            for(int detail=0;detail<3;detail++)
            {
                string text=card.Describe(detail,settings);
                Assert.That(text.Length,Is.InRange(8,42));
                Assert.That(lines.Add(text),Is.True);
                Assert.That(ProductMenuController.TryGearPose($"gear_{i}_{detail}",out var index,out var point),Is.True);
                Assert.That((index,point),Is.EqualTo((i,detail)));
            }
            if(i==7)
            {
                Assert.That(card.Hammer && !card.Rotor && !card.Pod && !card.Mode.HasValue);
                Assert.That(card.Asset,Is.EqualTo("D8"));
                Assert.That(settings.TryBind(BindingAction.Maul,KeyCode.RightShift,out _));
                Assert.That(card.Describe(0,settings),Does.Contain(HeliosUI.KeyName(KeyCode.RightShift)));
                Assert.That(card.Describe(0,settings),Does.Contain(HeliosUI.KeyName(KeyCode.Mouse0)));
                Assert.That(card.Describe(0,settings),Does.Contain(HeliosUI.KeyName(KeyCode.Mouse1)));
                continue;
            }
            if(i==6)
            {
                Assert.That(card.Shield && !card.Rotor && !card.Pod && !card.Mode.HasValue);
                Assert.That(card.Asset,Is.EqualTo("T6"));
                Assert.That(settings.TryBind(BindingAction.Guard,KeyCode.RightBracket,out _));
                Assert.That(card.Describe(0,settings),Does.Contain(HeliosUI.KeyName(KeyCode.RightBracket)));
                continue;
            }
            if(i<2)continue;
            var mode=(PodMode)(i-2);
            Assert.That(card.Mode,Is.EqualTo(mode));
            Assert.That(card.Title,Is.EqualTo(TacticalKit.NameOf(mode)));
            var description=card.Describe(0,settings);
            Assert.That(description,Does.Contain(HeliosUI.KeyName(KeyCode.Mouse4)));
            Assert.That(description,Does.Contain(HeliosUI.KeyName(KeyCode.LeftAlt)));
        }
        foreach(string bad in new[]{"gear_1","gear_0_3","gear_5_3","gear_8_0","gear_A_0","gear_1_a","gear_3_2_",null})
            Assert.That(ProductMenuController.TryGearPose(bad,out _,out _),Is.False);
    }

    [Test]
    public void ThrowInstructionsKeepThePurposeVisibleWithLongCustomKeys()
    {
        var settings=new GameSettings();
        var plain=new GameSettings();
        Assert.That(settings.TryBind(BindingAction.CycleGear,KeyCode.KeypadMultiply,out _),Is.True);
        Assert.That(settings.TryBind(BindingAction.Throw,KeyCode.RightBracket,out _),Is.True);
        foreach(var card in GearSpecimen.Guide)
        {
            if(!card.Mode.HasValue)continue;
            string[] lines=card.Describe(0,settings).Split('\n');
            Assert.That(lines.Length,Is.EqualTo(3));
            Assert.That(lines[0],Does.Contain(HeliosUI.KeyName(KeyCode.KeypadMultiply)));
            Assert.That(lines[1],Does.Contain(HeliosUI.KeyName(KeyCode.RightBracket)));
            string[] simple=card.Describe(0,plain).Split('\n');
            Assert.That(simple.Length,Is.EqualTo(2));
            Assert.That(lines[2],Is.EqualTo(simple[1]));
            Assert.That(lines[2].Length,Is.LessThan(15));
        }
    }

    [Test]
    public void RotorGuideDistinguishesRecallFromRecoveryAndLoss()
    {
        var card=GearSpecimen.Guide[5];
        var controls=new GameSettings();
        Assert.That(card.Title,Is.EqualTo("R8 磁返轮"));
        Assert.That(card.Mode,Is.EqualTo(PodMode.Rotor));
        Assert.That(card.Pod,Is.False);
        Assert.That(card.Labels[1],Does.Contain("R8").And.Contain("螺栓"));
        Assert.That(card.Labels[2],Does.Contain("中孔").And.Contain("线圈"));
        var casting=card.Describe(0,controls);
        Assert.That(casting,Does.Contain("X").And.Contain("G").And.Contain("松开").And.Contain("召回"));
        var flight=card.Describe(1,controls);
        Assert.That(flight,Does.Contain("52").And.Contain("72").And.Contain("17 米").And.Contain("折返"));
        var recovery=card.Describe(2,controls);
        Assert.That(recovery,Does.Contain("横移").And.Contain("5 秒").And.Contain("受阻").And.Contain("补给"));
        foreach(string page in new[]{casting,flight,recovery})
        {
            var lines=page.Split('\n');
            Assert.That(lines.Length,Is.LessThanOrEqualTo(3));
            foreach(string line in lines)Assert.That(line.Length,Is.LessThanOrEqualTo(15));
        }
    }

    [Test]
    public void RotorExhibitKeepsTheFlightFinishAndFramesTheUpperBladeAndOpenHub()
    {
        var mount=new GameObject("R8 turntable").transform;
        mount.SetPositionAndRotation(new Vector3(112,43,68),Quaternion.Euler(0,114,0));
        try
        {
            var prefab=Resources.Load<GameObject>("Station/R8");
            Assert.That(prefab,Is.Not.Null);
            var original=prefab.GetComponentInChildren<MeshRenderer>(true);
            Assert.That(original,Is.Not.Null);
            var finish=original.sharedMaterial;
            Assert.That(finish.shader.name,Is.EqualTo("Iron Tide/R8 rotor"));
            Assert.That(finish.GetTexture("_MainTex"),Is.Not.Null);
            Assert.That(finish.GetTexture("_Response"),Is.Not.Null);
            var glow=finish.GetFloat("_Glow");
            Assert.That(glow,Is.Positive);
            Transform body;
            using(var gear=new GearSpecimen(mount,5))
            {
                body=gear.Body;
                Assert.That(body.parent,Is.SameAs(mount));
                Assert.That(body.localScale,Is.EqualTo(Vector3.one));
                Assert.That(body.localRotation,Is.EqualTo(Quaternion.identity));
                Assert.That(body.localPosition.x,Is.Zero);
                Assert.That(body.localPosition.z,Is.Zero);
                Assert.That(gear.Shape.min.y,Is.EqualTo(0f).Within(.0001f));
                Assert.That(gear.Span,Is.InRange(.17f,.21f));
                Assert.That(gear.Shape.size.y,Is.InRange(.025f,.038f));
                Assert.That(body.GetComponentsInChildren<Collider>(true),Is.Empty);
                Assert.That(body.GetComponentsInChildren<MonoBehaviour>(true),Is.Empty);
                Assert.That(body.GetComponentsInChildren<TrailRenderer>(true),Is.Empty);
                foreach(var child in body.GetComponentsInChildren<Transform>(true))
                    Assert.That(child.gameObject.layer,Is.EqualTo(TacticalStage.Layer));
                var parts=body.GetComponentsInChildren<MeshRenderer>(true);
                Assert.That(parts.Length,Is.EqualTo(1));
                Assert.That(parts[0].GetComponent<MeshFilter>().sharedMesh,Is.SameAs(original.GetComponent<MeshFilter>().sharedMesh));
                Assert.That(parts[0].sharedMaterial,Is.SameAs(finish));
                Assert.That(parts[0].HasPropertyBlock(),Is.False);
                var plan=gear.Preset(0,out float yaw,out float pitch,out float whole);
                Assert.That(plan,Is.EqualTo(gear.Shape.center));
                Assert.That(yaw,Is.Zero);
                Assert.That(pitch,Is.EqualTo(90f));
                var tip=gear.Preset(1,out _,out float top,out float blade)-body.localPosition;
                var hub=gear.Preset(2,out _,out float tilt,out float grip)-body.localPosition;
                Assert.That(top,Is.InRange(55f,80f));
                Assert.That(tilt,Is.InRange(35f,52f));
                Assert.That(Vector3.Distance(tip,new Vector3(.009f,.012f,.069f)),Is.LessThan(.016f));
                Assert.That(Vector3.Distance(tip,new Vector3(.030f,.012f,.082f)),Is.LessThan(.016f));
                Assert.That(hub.magnitude,Is.LessThan(.015f));
                foreach(float aspect in new[]{1.25f,16f/9,32f/9})
                {
                    float half=gear.HalfHeight(aspect,whole);
                    Assert.That(gear.Shape.extents.x/(aspect*half),Is.LessThan(.58f));
                    Assert.That(gear.Shape.extents.z/half,Is.InRange(.58f,.9f));
                    Assert.That(gear.HalfHeight(aspect,blade),Is.InRange(.025f,.04f));
                    Assert.That(gear.HalfHeight(aspect,grip),Is.InRange(.042f,.07f));
                }
            }
            Assert.That(!body,Is.True);
            Assert.That(original.sharedMaterial,Is.SameAs(finish));
            Assert.That(finish.GetFloat("_Glow"),Is.EqualTo(glow));
        }
        finally{Object.DestroyImmediate(mount.gameObject);}
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void GearUsesFullScaleIsolatedPartsAndDistinctViews(int index)
    {
        var mount=new GameObject("Handheld guide test").transform;
        mount.SetPositionAndRotation(new Vector3(112,43,68),Quaternion.Euler(0,114,0));
        try
        {
            Transform body;
            using(var gear=new GearSpecimen(mount,index))
            {
                body=gear.Body;
                Assert.That(body.parent,Is.SameAs(mount));
                Assert.That(body.localScale,Is.EqualTo(Vector3.one));
                Assert.That(gear.Shape.min.y,Is.EqualTo(0f).Within(.0001f));
                Assert.That(gear.Span,index==1?Is.InRange(.336f,.338f):Is.InRange(.11f,.144f));
                Assert.That(body.GetComponentInChildren<Collider>(true),Is.Null);
                Assert.That(body.GetComponentInChildren<MonoBehaviour>(true),Is.Null);
                foreach(var child in body.GetComponentsInChildren<Transform>(true))
                    Assert.That(child.gameObject.layer,Is.EqualTo(TacticalStage.Layer));
                var source=Resources.Load<GameObject>("Station/"+gear.Info.Asset);
                var parts=body.GetComponentsInChildren<MeshFilter>(true);
                var original=source.GetComponentsInChildren<MeshFilter>(true);
                Assert.That(parts.Length,Is.EqualTo(original.Length));
                for(int i=0;i<parts.Length;i++)Assert.That(parts[i].sharedMesh,Is.SameAs(original[i].sharedMesh));
                var full=gear.Preset(0,out _,out _,out float whole);
                var a=gear.Preset(1,out _,out _,out float close);
                var b=gear.Preset(2,out _,out _,out float tight);
                Assert.That(Vector3.Distance(a,b),Is.GreaterThan(.03f));
                Assert.That(Vector3.Distance(a,full),Is.GreaterThan(.025f));
                Assert.That(Vector3.Distance(b,full),Is.GreaterThan(.025f));
                foreach(float aspect in new[]{1.25f,16f/9,32f/9})
                {
                    Assert.That(gear.HalfHeight(aspect,whole),Is.GreaterThan(gear.HalfHeight(aspect,close)));
                    Assert.That(gear.HalfHeight(aspect,close),Is.GreaterThan(gear.HalfHeight(aspect,tight)));
                }
            }
            Assert.That(!body,Is.True);
        }
        finally{Object.DestroyImmediate(mount.gameObject);}
    }

    [TestCase(2,0f)]
    public void PodGuideMatchesFieldLightsAndLatchWithoutEditingAsset(int index,float angle)
    {
        var mount=new GameObject("Pod guide copy test").transform;
        try
        {
            var source=Resources.Load<GameObject>("Station/FoundryPulsePod").transform;
            MeshRenderer Part(Transform root,string name)=>System.Array.Find(root.GetComponentsInChildren<MeshRenderer>(true),p=>p.name==name);
            var clasp=Part(source,"PulseCarry").transform;
            var rest=clasp.localRotation;
            var material=Part(source,"Signal_PulsePod").sharedMaterial;
            var initial=material.GetColor("_EmissionColor");
            using(var gear=new GearSpecimen(mount,index))
            {
                var latch=Part(gear.Body,"PulseCarry").transform;
                Assert.That(Quaternion.Angle(rest,latch.localRotation),Is.EqualTo(angle).Within(.12f));
                var light=Part(gear.Body,"Signal_PulsePod");
                var values=new MaterialPropertyBlock();
                light.GetPropertyBlock(values);
                var expected=TacticalSignals.Tint(gear.Info.Mode.Value)*3.25f;
                var difference=values.GetColor("_EmissionColor")-expected;
                Assert.That(((Vector4)difference).sqrMagnitude,Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(mount.TransformPoint(gear.Preset(1,out _,out _,out _)),light.transform.position),
                    Is.LessThan(.0001f));
                Assert.That(light.sharedMaterial,Is.SameAs(material));
            }
            Assert.That(clasp.localRotation,Is.EqualTo(rest));
            Assert.That(material.GetColor("_EmissionColor"),Is.EqualTo(initial));
        }
        finally{Object.DestroyImmediate(mount.gameObject);}
    }

    [TestCase(3,PodMode.Arc,4)]
    [TestCase(4,PodMode.Decoy,5)]
    public void FieldGuidePulsesMeterAndActuatorWithoutEditingAsset(int index,PodMode mode,int bars)
    {
        var pivot=new GameObject("Beacon rig under a turned root").transform;
        pivot.rotation=Quaternion.Euler(48f,128f,13f);
        try
        {
            var source=Resources.Load<GameObject>("Station/"+BeaconRig.Model(mode));
            var master=source.GetComponentsInChildren<MeshRenderer>();
            using var item=new GearSpecimen(pivot,index);
            var specimen=item.Body.GetComponentsInChildren<MeshRenderer>();
            Assert.That(item.Beacon.Mode,Is.EqualTo(mode));
            Assert.That(item.Beacon.Lamps,Is.EqualTo(bars));
            Assert.That(item.Beacon.Extension,Is.Zero);
            Assert.That(master.Length,Is.EqualTo(mode==PodMode.Arc?6:8));
            var block=new MaterialPropertyBlock();
            item.Present(1,TacticalPod.FieldInterval+.173f,false);
            Assert.That(item.Beacon.Extension,Is.EqualTo(1));
            Assert.That(item.Beacon.Lamps,Is.EqualTo(bars-2));
            for(int i=0;i<master.Length;i++)
            {
                Assert.That(master[i].HasPropertyBlock(),Is.False);
                Assert.That(master[i].sharedMaterial,Is.SameAs(specimen[i].sharedMaterial));
                specimen[i].GetPropertyBlock(block);
                Assert.That(block.GetVector("_Reading").y,Is.EqualTo(bars-2));
                Assert.That(master[i].sharedMaterial.GetVector("_Reading").y,Is.EqualTo(bars));
            }
            item.Present(1,0,true);
            Assert.That(item.Beacon.Extension,Is.EqualTo(1));
            Assert.That(item.Beacon.Amplitude,Is.Zero);
            Assert.That(item.Beacon.Lamps,Is.EqualTo(bars));
            item.Present(0,0,false);
            for(int i=0;i<master.Length;i++)
            {
                Assert.That(Quaternion.Angle(master[i].transform.localRotation,specimen[i].transform.localRotation),Is.LessThan(.1f));
                Assert.That(Vector3.Distance(master[i].transform.localPosition,specimen[i].transform.localPosition),Is.LessThan(.00001f));
            }
        }
        finally{Object.DestroyImmediate(pivot.gameObject);}
    }

    [TestCase(0f)]
    [TestCase(117f)]
    public void NeutralFixturePreservesAllHandsAndIndependentPlacement(float yaw)
    {
        var origin=new GameObject("Exhibit test").transform;
        origin.SetPositionAndRotation(new Vector3(-21.345f,13.76f,8.1f),Quaternion.Euler(0,yaw,0));
        try
        {
            var root=OperatorExhibit.Create(origin,null,TacticalStage.Layer);
            Assert.That(root.parent,Is.SameAs(origin));
            Assert.That(root.localPosition,Is.EqualTo(Vector3.zero));
            var nodes=new Dictionary<string,Transform>();
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                nodes[t.name]=t;
                Assert.That(t.gameObject.layer,Is.EqualTo(TacticalStage.Layer));
            }
            Vector3 Local(string name)=>origin.InverseTransformPoint(nodes[name].position);
            Assert.That(root.GetComponentsInChildren<MeshRenderer>().Length,Is.EqualTo(13));
            Assert.That(root.GetComponentsInChildren<SkinnedMeshRenderer>().Length,Is.EqualTo(2));
            Assert.That(root.GetComponentsInChildren<Collider>().Length,Is.Zero);
            Assert.That(Vector3.Distance(Local("Helmet"),Vector3.up*1.612f),Is.LessThan(.0001f));
            var source=Resources.Load<GameObject>("Station/PrismV2");
            var controls=source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var prior=System.Array.Find(controls,k=>k.name==skin.name);
                Assert.That(prior,Is.Not.Null);
                Assert.That(skin.sharedMaterial,Is.SameAs(prior.sharedMaterial));
                Assert.That(skin.bones.Length,Is.EqualTo(17));
                foreach(var bone in skin.bones)Assert.That(bone.IsChildOf(root),Is.True);
                Assert.That(skin.sharedMesh,Is.Not.SameAs(prior.sharedMesh));
            }
            foreach(var key in new[]{"L","R"})
            {
                int sign=key=="L"?-1:1;
                var wrist=Local(key+"_Hand");
                var elbow=Local(key+"_Forearm");
                // The support glove is longer. A natural bend at each elbow
                // puts both sets of fingertips on the same datum in the study.
                Assert.That(Vector3.Distance(wrist,new Vector3(.374f*sign,key=="L"?.901f:.89f,.088f)),Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(wrist,elbow),Is.EqualTo(key=="L"?.340359f:.297914f).Within(.0001f));
                Assert.That(Local("Boot"+key).x,Is.EqualTo(sign*.159f).Within(.0001f));
                var upper=nodes["Sleeve"+key];
                Assert.That(Vector3.Distance(Local("Sleeve"+key),elbow),Is.InRange(.19f,.29f));
                Assert.That(upper.localRotation,Is.Not.EqualTo(Quaternion.identity));
                foreach(string finger in new[]{"Thumb","Index","Middle","Ring","Little"})
                {
                    var start=Local(key+"_"+finger+1);
                    var end=Local(key+"_"+finger+3);
                    Assert.That(start.y,Is.GreaterThan(end.y));
                    Assert.That(Vector3.Distance(start,end),Is.InRange(.023f,.093f));
                }
            }
        }
        finally{Object.DestroyImmediate(origin.gameObject);}
    }

    [TestCase(1.3333f)]
    [TestCase(1.7778f)]
    [TestCase(2.3889f)]
    public void CameraFitsWholeSubjectAndPreservesDetailRange(float aspect)
    {
        float pose=TacticalStage.HalfHeight(false,0,aspect,0);
        Assert.That(1.772f/(2*pose),Is.InRange(.76f,.81f));
        Assert.That(TacticalStage.HalfHeight(false,0,aspect,1),Is.InRange(.21f,.26f));
        foreach(float radius in new[]{.32f,.47f,.59f})
        {
            float half=TacticalStage.HalfHeight(true,radius,aspect,0);
            Assert.That(radius/half,Is.LessThan(.87f));
            Assert.That(radius/(2*aspect*half),Is.LessThan(.26f));
            Assert.That(TacticalStage.HalfHeight(true,radius,aspect,1),Is.LessThan(half*.5f));
        }
        Assert.That(Resources.Load<StyleSheet>("TacticalExhibit"),Is.Not.Null);
    }
}
