#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class ProductMenuController
{
    internal static bool TryGearPose(string pose,out int index,out int detail)
    {
        index=detail=-1;
        if(pose==null || pose.Length!=8 || !pose.StartsWith("gear_",StringComparison.Ordinal) ||
           pose[6]!='_' || pose[5]<'0' || pose[5]>='0'+GearSpecimen.Guide.Length ||
           pose[7]<'0' || pose[7]>'2')return false;
        index=pose[5]-'0';
        detail=pose[7]-'0';
        return true;
    }

#if TIDE_QA
    internal TacticalStage VerifyRotorRig=>exhibit;
    internal Camera VerifyMantleReference(out Transform orb)=>exhibit.HoldMantleReference(out orb);
    internal void VerifyGearPose(string pose)
    {
        if(!TryGearPose(pose,out int index,out int detail))throw new InvalidOperationException("Bad equipment frame");
        VerifyCommand("exhibit");
        VerifyCommand("exhibit-kit");
        for(int i=0;i<index;i++)VerifyCommand("gear-next");
        VerifyCommand("exhibit-focus-"+detail);
        Require(exhibit.GearIndex==index && exhibit.Detail==detail,"Unexpected equipment frame "+pose);
    }
#endif

    private void VerifyEquipmentGuide(Action<string> click)
    {
        var camera=exhibit.Camera;
        var initial=exhibit.Selected;
        var home=camera.transform.position;
        var rotation=camera.transform.rotation;
        float fov=camera.fieldOfView;
        float worldTime=Time.time;
        void Settle(){for(int n=0;n<16;n++)exhibit.Advance(.08f);}
        void CheckHome()
        {
            Require(exhibit.Launcher && exhibit.Selected==initial && exhibit.GearIndex==0 &&
                Mathf.Abs(exhibit.Zoom-.14f)<.001f && Mathf.Abs(camera.fieldOfView-fov)<.01f &&
                Vector3.Distance(home,camera.transform.position)<.001f &&
                Quaternion.Angle(rotation,camera.transform.rotation)<.1f,"Original K4 framing changed");
        }
        CheckHome();
        int count=GearSpecimen.Guide.Length;
        Require(count==8 && GearSpecimen.Guide[5].Rotor && GearSpecimen.Guide[6].Shield &&
            GearSpecimen.Guide[7].Hammer,"Expected R8, T6 and D8 at the end");
        for(int i=0;i<count;i++)
        {
            var card=GearSpecimen.Guide[i];
            var obj=exhibit.Selected;
            Require(exhibit.Section==1 && exhibit.GearIndex==i && exhibit.Detail==0 &&
                !exhibit.InspectingThreat && obj.gameObject.activeInHierarchy,"Gear page "+i);
            Require(view.Body.Q<Label>(className:"exhibit-title")?.text==card.Title &&
                view.Body.Q<Label>(className:"exhibit-caption")?.text==$"{i+1:00} / {count:00}",
                "Gear title or counter "+i);
            Require(obj.name.StartsWith(card.Asset,StringComparison.Ordinal) &&
                !obj.GetComponentInChildren<Collider>(true) && !obj.GetComponentInChildren<Rigidbody>(true) &&
                !obj.GetComponentInChildren<MonoBehaviour>(true) && !obj.GetComponentInChildren<AudioSource>(true),
                "Live or wrong equipment "+i);
            foreach(var t in obj.GetComponentsInChildren<Transform>(true))
                Require(t.gameObject.layer==TacticalStage.Layer,"Gear layer "+t.name);
            var gear=exhibit.Handheld;
            if(gear!=null)
            {
                Require(Mathf.Abs(gear.Shape.min.y)<.0002f && gear.Span>.1f && (card.Shield?Mathf.Abs(gear.Span-.50589f)<.0004f:
                    card.Hammer?Mathf.Abs(gear.Span-.38737f)<.001f:gear.Span<.36f),
                    "Unseated or rescaled equipment "+i+" "+gear.Shape);
                if(card.Rotor)
                {
                    var original=Resources.Load<GameObject>("Station/R8").GetComponentInChildren<MeshRenderer>();
                    var parts=obj.GetComponentsInChildren<MeshRenderer>();
                    Require(parts.Length==1 && !parts[0].HasPropertyBlock() &&
                        parts[0].sharedMaterial==original.sharedMaterial && !obj.GetComponentInChildren<TrailRenderer>(true),
                        "R8 finish or flight effects changed in the guide");
                }
                else if(card.Beacon)
                {
                    var rig=gear.Beacon;
                    Require(rig!=null && rig.Mode==card.Mode && BeaconRig.Model(rig.Mode)==card.Asset &&
                        rig.Lamps==rig.Capacity && rig.Extension==0f,"Wrong beacon "+i);
                    var levels=obj.GetComponent<LODGroup>().GetLODs();
                    Require(levels.Length==2,"Missing field LOD");
                    foreach(var level in levels)
                    {
                        Require(level.renderers.Length==(rig.Mode==PodMode.Arc?3:4),"Missing transducer surface");
                        var block=new MaterialPropertyBlock();
                        foreach(var part in level.renderers)
                        {
                            part.GetPropertyBlock(block);
                            Require(block.GetVector("_Reading")==new Vector4(0,rig.Capacity,0,1) &&
                                part.name.StartsWith(card.Asset+"_",StringComparison.Ordinal),"Wrong lamp address or material "+part);
                        }
                    }
                }
                else if(card.Pod)
                {
                    var parts=obj.GetComponentsInChildren<MeshRenderer>();
                    var latch=Array.Find(parts,r=>r.name=="PulseCarry");
                    var signal=Array.Find(parts,r=>r.name=="Signal_PulsePod");
                    Require(latch && signal,"Pod features "+i);
                    var master=Resources.Load<GameObject>("Station/FoundryPulsePod");
                    var original=Array.Find(master.GetComponentsInChildren<MeshRenderer>(),r=>r.name=="PulseCarry");
                    Require(card.Mode==PodMode.Pulse && Quaternion.Angle(original.transform.localRotation,
                        latch.transform.localRotation)<.12f,"Wrong pulse carry angle");
                    var block=new MaterialPropertyBlock();
                    signal.GetPropertyBlock(block);
                    var tint=block.GetColor("_EmissionColor");
                    Require(((Vector4)(tint-TacticalSignals.Tint(card.Mode.Value)*3.25f)).sqrMagnitude<.0001f,
                        "Wrong field signal "+i+" "+tint);
                }
            }
            for(int detail=0;detail<3;detail++)
            {
                click("exhibit-focus-"+detail);
                Settle();
                Require(exhibit.Detail==detail && exhibitPresets[detail].ClassListContains("active") &&
                    exhibitPresets[detail].Q<Label>(className:"command-label")?.text==card.Labels[detail] &&
                    exhibitDescription.text==card.Describe(detail,GameSettings.Current) && Time.time==worldTime,
                    "Gear page or paused time "+i+"/"+detail);
                if(gear==null)continue;
                if(card.Hammer)
                {
                    var rig=gear.Hammer;
                    var levels=obj.GetComponent<LODGroup>().GetLODs();
                    Require(rig!=null && rig.Body==obj && levels.Length==2 && levels[0].renderers.Length==4 &&
                        levels[1].renderers.Length==4 && (detail==1?rig.Charge>.98f:rig.Charge==0),
                        "D8 actuator or meter "+detail+" "+rig?.Charge);
                }
                if(card.Shield)
                    Require(gear.Shield!=null && gear.Shield.Bars==6 && gear.Shield.Extension==(detail==1?1:0) &&
                        obj.GetComponentsInChildren<MeshRenderer>().Length==7,"T6 bearings "+detail);
                if(card.Beacon)
                {
                    bool deployed=detail==1 || detail==2 && card.Mode==PodMode.Arc;
                    Require(gear.Beacon.Extension==(deployed?1f:0f) &&
                        gear.Beacon.Lamps==(detail==1 && !GameSettings.Current.reducedMotion?gear.Beacon.Capacity-2:gear.Beacon.Capacity),
                        "Beacon detail sequencing "+card.Asset+" "+detail+" "+gear.Beacon.Lamps);
                }
                var focus=gear.Preset(detail,out float yaw,out _,out float zoom);
                Require(Mathf.Abs(Mathf.DeltaAngle(exhibit.Yaw,yaw))<.01f && Mathf.Abs(exhibit.Zoom-zoom)<.001f,
                    "Gear preset "+i+"/"+detail);
                foreach(float aspect in new[]{1.25f,4f/3,16f/9,21f/9,32f/9})
                {
                    camera.aspect=aspect;
                    exhibit.Advance(.016f);
                    var aim=camera.WorldToViewportPoint(obj.parent.TransformPoint(focus));
                    Require(aim.z>camera.nearClipPlane && aim.z<camera.farClipPlane &&
                        aim.x>.60f && aim.x<.68f && Mathf.Abs(aim.y-.5f)<.002f,"Gear aim "+i+"/"+detail+" "+aim);
                    if(card.Mode==PodMode.Decoy && detail==1)
                    {
                        // Rotated wing tips are furthest from the diaphragm.
                        // Use the measured inboard and outboard corners at full travel.
                        foreach(int side in new[]{-1,1})
                        {
                            float x=side<0?-340.75f:345.25f;
                            var pivot=new Vector3(x,-267,0);
                            var turn=Quaternion.AngleAxis(side<0?32f:-32f,Vector3.forward);
                            foreach(float depth in new[]{-95f,95f})
                            {
                                var apex=new Vector3(203*side,607f,depth);
                                var world=obj.TransformPoint((pivot+turn*(apex-pivot))*BeaconRig.Pitch);
                                var frame=camera.WorldToViewportPoint(world);
                                Require(frame.x>.323f && frame.x<.978f && frame.y>.04f && frame.y<.963f &&
                                    frame.z>camera.nearClipPlane && frame.z<camera.farClipPlane,
                                    "L5 open wings cropped "+aspect+" "+frame.ToString("F4"));
                            }
                        }
                    }
                    if(card.Rotor)
                    {
                        Vector3 OnRotor(float x,float y,float z)=>
                            camera.WorldToViewportPoint(obj.TransformPoint(new Vector3(x,y,z)));
                        var stamp=OnRotor(.009f,.012f,.069f);
                        var screw=OnRotor(.03f,.012f,.082f);
                        var hub=OnRotor(0,0,0);
                        if(detail==0)
                            Require(stamp.y>hub.y && screw.x>stamp.x && screw.y>stamp.y &&
                                Vector3.Dot(camera.transform.up,obj.forward)>.999f,"R8 top orientation");
                        else if(detail==1)
                            Require(stamp.x>.43f && screw.x<.93f && stamp.y>.22f && screw.y<.82f &&
                                screw.y-stamp.y>.12f,"R8 label and screw closeup");
                        else
                        {
                            var winding=OnRotor(.011f,.009f,.045f);
                            Require(hub.x>.44f && hub.x<.81f && hub.y>.31f && hub.y<.71f &&
                                winding.x>.35f && winding.x<.96f && winding.y<.94f && winding.y-hub.y>.15f,
                                "R8 aperture and winding closeup");
                        }
                    }
                    if(detail!=0)continue;
                    for(int corner=0;corner<8;corner++)
                    {
                        var signs=new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1);
                        var local=gear.Shape.center+Vector3.Scale(signs,gear.Shape.extents);
                        var p=camera.WorldToViewportPoint(obj.parent.TransformPoint(local));
                        Require(p.z>camera.nearClipPlane && p.z<camera.farClipPlane && p.x>.32f && p.x<.98f &&
                            p.y>.02f && p.y<.98f,"Clipped gear "+i+" aspect="+aspect+" "+p);
                    }
                }
                camera.ResetAspect();
            }
            exhibit.Adjust(86,.024f,9,-.19f);
            exhibit.Pan(new Vector2(-.08f,.05f));
            Settle();
            FrameExhibit(0);
            Settle();
            Require(exhibit.Detail==0 && exhibit.GearIndex==i && exhibitDescription.text==card.Describe(0,GameSettings.Current),
                "Equipment reset changed page "+i);
            if(card.Rotor)
            {
                Require(RenderSettings.sun && Mathf.Abs(RenderSettings.sun.intensity-.79f)<.01f,"R8 ceramic exposure");
                var hub=camera.WorldToViewportPoint(obj.position);
                exhibit.Pan(new Vector2(0,.06f));
                Settle();
                Require(camera.WorldToViewportPoint(obj.position).y>hub.y+.04f,"R8 top view pan");
                FrameExhibit(0);
                Settle();
                Require(Vector3.Distance(hub,camera.WorldToViewportPoint(obj.position))<.002f,"R8 pan reset");
            }
            Debug.Log($"EXHIBIT_GEAR index={i} asset={card.Asset} presets=3 mode={card.Mode?.ToString()??"none"}");
            click("gear-next");
            Require(!obj.gameObject.activeInHierarchy && view.Selected=="gear-next","Equipment still visible "+i);
        }
        CheckHome();
        Require(Mathf.Abs(RenderSettings.sun.intensity-1.14f)<.01f,"Guide lighting not restored");
        click("gear-prev");
        Require(exhibit.GearIndex==count-1 && view.Selected=="gear-prev","Gear reverse wrap");
        view.Change(1);
        CheckHome();
        click("gear-next");
        var blade=exhibit.Selected;
        NextPage(1);
        Require(!blade.gameObject.activeInHierarchy && exhibit.InspectingThreat && !view.SelectKey("gear-next"),
            "Equipment persisted into enemy guide");
        NextPage(-1);
        CheckHome();
    }

    private void VerifyBracerFrame(ThreatSpecimen subject,int detail)
    {
        var root=subject.Body;
        var rig=root.GetComponentInChildren<BracerRig>(true);
        Require(subject.Info.Asset=="Bracer" && rig && rig.Ready && !rig.enabled && rig.Nose &&
            !root.GetComponentInChildren<DroneRig>(true) && !root.GetComponentInChildren<SentinelPose>(true) &&
            !root.GetComponentInChildren<Rigidbody>(true),"Expected an isolated K-12");
        var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Require(skins.Length==2 && skins[0].bones.Length==17 && skins[1].bones.Length==17,
            "K-12 detail or field skin missing");
        var bones=skins[1].bones;
        foreach(var pin in skins[0].bones)Require(pin && Array.IndexOf(bones,pin)>=0,"Detached K-12 skin");
        var high=rig.Pin("High");
        var low=rig.Pin("Low");
        float spread=Quaternion.Angle(high.localRotation,low.localRotation);
        Require(Mathf.Abs(spread-20f*subject.Progress)<.08f,"K-12 jaw opening "+spread);
        if(detail==1)
        {
            var hint=view.Root.Q<Label>("menu-hint").text;
            Require(hint.Contains(HeliosUI.KeyName(BindingAction.MoveLeft)) &&
                hint.Contains(HeliosUI.KeyName(BindingAction.MoveRight)),"K-12 movement prompt");
        }
        var lens=exhibit.Camera;
        foreach(float aspect in new[]{1.25f,4f/3f,16f/9f,21f/9f,32f/9f})
        {
            lens.aspect=aspect;
            exhibit.Advance(.016f);
            void Visible(Vector3 world)
            {
                var p=lens.WorldToViewportPoint(world);
                Require(p.z>lens.nearClipPlane && p.z<lens.farClipPlane &&
                    p.x>.32f && p.x<.98f && p.y>.02f && p.y<.98f,
                    $"K-12 framing {detail}/{aspect:F2} {p}");
            }
            if(detail==0)
            {
                for(int i=0;i<8;i++)
                {
                    var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                    Visible(root.parent.TransformPoint(subject.Shape.center+Vector3.Scale(sign,subject.Shape.extents)));
                }
            }
            else
            {
                Visible(high.position);
                Visible(low.position);
                Visible(rig.Nose.position);
            }
        }
        lens.ResetAspect();
    }

    private void VerifyThreatFrame(int detail)
    {
        var subject=exhibit.Threat;
        var card=subject.Info;
        Require(exhibit.Detail==detail && exhibitPresets[detail].ClassListContains("active") &&
            exhibitPresets[detail].Q<Label>(className:"command-label")?.text==card.Labels[detail] &&
            exhibitDescription.text==card.Details[detail],"Enemy detail "+subject.Index+"/"+detail);
        if(card.Id==ThreatSpecimen.Kind.Ram)VerifyBracerFrame(subject,detail);
        if(card.Id!=ThreatSpecimen.Kind.Mantle)return;
        var rig=subject.Body.GetComponentInChildren<MantleRig>(true);
        Require(rig && rig.Bound && !rig.enabled && !subject.Body.GetComponentInChildren<Rigidbody>(true),
            "Live or missing Mantle rig");
        if(detail!=1)
        {
            var action=detail==0?BindingAction.Pulse:BindingAction.Throw;
            Require(view.Root.Q<Label>("menu-hint").text.Contains(HeliosUI.KeyName(action)),
                "Stale Mantle hint "+detail);
        }
        var camera=exhibit.Camera;
        foreach(float aspect in new[]{1.25f,4f/3,16f/9,21f/9,32f/9})
        {
            camera.aspect=aspect;
            exhibit.Advance(.016f);
            if(detail==0)
            {
                for(int i=0;i<8;i++)
                {
                    var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                    var corner=subject.Shape.center+Vector3.Scale(sign,subject.Shape.extents);
                    var p=camera.WorldToViewportPoint(subject.Body.parent.TransformPoint(corner));
                    Require(p.z>camera.nearClipPlane && p.z<camera.farClipPlane &&
                        p.x>.32f && p.x<.98f && p.y>.02f && p.y<.98f,"Mantle wing framing "+aspect+" "+p);
                }
            }
            else
            {
                var socket=detail==1?rig.Orb:rig.Fan;
                var p=camera.WorldToViewportPoint(socket.position);
                var axis=Vector3.Dot(camera.transform.forward,subject.Body.forward);
                Require((detail==1?axis<-.8f:axis>.7f) && p.x>.52f && p.x<.76f &&
                    p.y>.31f && p.y<.69f && p.z>camera.nearClipPlane && p.z<camera.farClipPlane,
                    "Mantle socket framing "+detail+"/"+aspect+" "+p);
            }
        }
        camera.ResetAspect();
    }

    // Invoked by -exhibitprobe in a QA player. Works with -nographics.
    private IEnumerator RunExhibitProbe()
    {
        yield return null;
        bool HasK4()=>Resources.Load<GameObject>("Station/K4");
        void Click(string key)
        {
            Require(view.SelectKey(key),"Missing equipment command "+key);
            view.Activate();
        }
        void Test()
        {
            Require(MissionSession.IsAutomated && bypass && !MissionSession.Playing,"Equipment test requires title start");
            ShowTitle();
            var main=PlayerController.Instance;
            var weapon=main.Weapon;
            int rounds=weapon.MagazineAmmo;
            int slot=weapon.CurrentSlot;
            var kit=main.Kit;
            var inventory=(kit.Selected,kit.Stock(PodMode.Pulse),kit.Stock(PodMode.Arc),kit.Stock(PodMode.Decoy),
                kit.Stock(PodMode.Rotor),kit.Thrown,kit.Slashes,main.Projector.Placements);
            Require(IsPaused && IsTitle && bench!=null,"Title workbench");
            Camera previous=bench.Camera;
            var sun=RenderSettings.sun;
            var selected=bench.Selected;
            Require(view.SelectKey("inspect"),"Weapon inspection missing");
            view.Move(1);
            Require(view.Selected=="exhibit","Exhibit command order");
            view.Activate();
            Require(section==Section.Exhibit && exhibit!=null && !exhibit.Launcher && !previous.isActiveAndEnabled,"Enter showcase");
            Require(view.Body.Q<Button>("exhibit-focus-2")!=null,"Detail commands not mounted");
            Require(!main.PlayerCamera.enabled && !weapon.Rig.Optics.enabled && exhibit.Camera.isActiveAndEnabled,"One camera");
            var op=exhibit.Selected;
            Require(!op.IsChildOf(main.transform),"Operator clone parent");
            var skins=op.GetComponentsInChildren<SkinnedMeshRenderer>();
            Require(skins.Length==2 && op.GetComponentsInChildren<MeshRenderer>().Length==13,"Operator mesh count");
            foreach(var skin in skins)
            {
                Require(skin.bones.Length==17 && skin.sharedMaterial && skin.enabled,"Glove binding");
                foreach(var b in skin.bones)Require(b.IsChildOf(op),"Live bone reused");
            }
            foreach(int id in new[]{1,2,0})
            {
                Click("exhibit-focus-"+id);
                for(int tick=0;tick<16;tick++)exhibit.Advance(.06f);
                Require(exhibit.Detail==id && (id==0?exhibit.Zoom<.02f:exhibit.Zoom>.6f),"View selection");
                if(id==0)
                {
                    foreach(float y in new[]{0f,1.772f})
                    {
                        var p=exhibit.Camera.WorldToViewportPoint(op.position+Vector3.up*y);
                        Require(p.z>0 && p.x>.47f && p.x<.87f && p.y>.018f && p.y<.982f,"Boot or helmet cropped "+p);
                    }
                }
            }
            foreach(float aspect in new[]{1.25f,4f/3,16f/9,21f/9,32f/9})
            {
                exhibit.Camera.aspect=aspect;
                exhibit.Advance(.016f);
                var anchor=op.position+Vector3.up*exhibit.Height;
                var start=exhibit.Camera.WorldToViewportPoint(anchor);
                exhibit.Pan(new Vector2(.06f,-.06f));
                for(int i=0;i<12;i++)exhibit.Advance(.08f);
                var end=exhibit.Camera.WorldToViewportPoint(anchor);
                Require(end.x>start.x+.041f && end.y<start.y-.04f,"Pan lost at aspect "+aspect);
                FrameExhibit(0);
                for(int i=0;i<12;i++)exhibit.Advance(.08f);
                Require(Vector3.Distance(start,exhibit.Camera.WorldToViewportPoint(anchor))<.002f,"Pan not reset");
            }
            exhibit.Camera.ResetAspect();
            float yaw=exhibit.Yaw;
            exhibit.Adjust(119,.4f,7,.62f);
            for(int i=0;i<12;i++)exhibit.Advance(.08f);
            Require(Mathf.Abs(Mathf.DeltaAngle(yaw,exhibit.Yaw))>115 && exhibit.Height>1.18f && exhibit.Zoom>.55f,"Turn, lift and zoom");
            bool previousMotion=GameSettings.Current.reducedMotion;
            try
            {
                GameSettings.Current.reducedMotion=true;
                FrameExhibit(0);
                float before=exhibit.Yaw;
                exhibit.Spin(110);exhibit.Advance(.08f);
                Require(Mathf.Abs(Mathf.DeltaAngle(exhibit.Yaw,before))<.001f && exhibit.Zoom==0,"Reduced motion reset");
            }
            finally{GameSettings.Current.reducedMotion=previousMotion;}
            Require(exhibit.HasLauncher==HasK4(),"K4 asset gate");
            if(HasK4())
            {
                Click("exhibit-kit");
                Require(!op.gameObject.activeInHierarchy && exhibit.Launcher && exhibit.Selected!=op,"K4 selection");
                VerifyEquipmentGuide(Click);
                Click("exhibit-focus-2");
                exhibit.Advance(.1f);
                Click("exhibit-suit");
                Require(!exhibit.Launcher && op.gameObject.activeInHierarchy && exhibit.Zoom==0,"Suit restore");
            }
            else Require(!view.SelectKey("exhibit-kit"),"Orphan K4 tab");
            Click("exhibit-foes");
            float worldTime=Time.time;
            int models=ThreatSpecimen.Guide.Length;
            int visited=0,quiet=0;
            Require(models==9 && ThreatSpecimen.Guide[8].Id==ThreatSpecimen.Kind.Mantle,"Missing ninth enemy");
            for(int i=0;i<models;i++)
            {
                var specimen=exhibit.Threat;
                Require(exhibit.InspectingThreat && specimen.Index==i && !exhibit.Launcher && !op.gameObject.activeInHierarchy,"Wrong page "+i);
                Require(specimen.Info.Details.Length==3 && exhibitDescription.text==specimen.Info.Details[0],"Description "+i);
                Require(view.Body.Q<Label>(className:"exhibit-title")?.text==specimen.Info.Title &&
                    view.Body.Q<Label>(className:"exhibit-caption")?.text==$"{i+1:00} / {models:00}","Enemy page "+i);
                var subject=specimen.Body;
                Require(!subject.GetComponentInChildren<EnemyAI>(true) && !subject.GetComponentInChildren<Collider>(true) &&
                    !subject.GetComponentInChildren<WeaponSystem>(true) && !subject.GetComponentInChildren<AudioSource>(true),"Gameplay component "+i);
                foreach(var n in subject.GetComponentsInChildren<Transform>(true))
                    Require(n.gameObject.layer==TacticalStage.Layer,"Unisolated node "+n.name);
                Click("exhibit-focus-0");
                VerifyThreatFrame(0);
                visited++;
                foreach(float aspect in new[]{1.333333f,1.7777778f,2.37f})
                {
                    exhibit.Camera.aspect=aspect;
                    exhibit.Advance(.02f);
                    Vector3 c=subject.parent.TransformPoint(specimen.Shape.center);
                    Vector3 a=exhibit.Camera.WorldToViewportPoint(c);
                    var low=exhibit.Camera.WorldToViewportPoint(c-Vector3.up*specimen.Shape.extents.y);
                    var high=exhibit.Camera.WorldToViewportPoint(c+Vector3.up*specimen.Shape.extents.y);
                    Require(a.x>.54f && a.x<.75f && low.y>.021f && high.y<.98f &&
                        a.z>exhibit.Camera.nearClipPlane && a.z<exhibit.Camera.farClipPlane,"Framing "+i+" "+aspect+" "+a+" "+low+" "+high);
                }
                exhibit.Camera.ResetAspect();
                for(int id=1;id<3;id++)
                {
                    Click("exhibit-focus-"+id);
                    float peak=0;
                    for(int j=0;j<70;j++)
                    {
                        exhibit.Advance(.052f);
                        peak=Mathf.Max(peak,specimen.Progress);
                    }
                    Require(peak>.68f && exhibit.Detail==id && exhibitDescription.text==specimen.Info.Details[id] &&
                        Time.time==worldTime,"Motion or focus "+i+"/"+id);
                    VerifyThreatFrame(id);
                    visited++;
                    if(id==2&&specimen.Info.Id==ThreatSpecimen.Kind.Hoist)
                        Require(specimen.OpenCore,"Latch sequence did not complete");
                }
                try
                {
                    GameSettings.Current.reducedMotion=true;
                    for(int id=0;id<3;id++)
                    {
                        Click("exhibit-focus-"+id);
                        float pose=specimen.Progress;
                        var anchor=specimen.Focus();
                        exhibit.Spin(120);
                        exhibit.Advance(.08f);
                        VerifyThreatFrame(id);
                        specimen.Preset(out float expectedYaw,out _,out float expectedZoom);
                        Require(specimen.Progress==pose && Vector3.Distance(anchor,specimen.Focus())<.0001f &&
                            Mathf.Abs(Mathf.DeltaAngle(exhibit.Yaw,expectedYaw))<.01f &&
                            Mathf.Abs(exhibit.Zoom-expectedZoom)<.001f && Time.time==worldTime,
                            "Reduced enemy motion "+i+"/"+id);
                        quiet++;
                    }
                }
                finally{GameSettings.Current.reducedMotion=previousMotion;}
                Click("exhibit-focus-0");
                for(int j=0;j<20;j++)exhibit.Advance(.072f);
                var box=specimen.Shape;
                Debug.Log($"EXHIBIT_ITEM index={i} kind={specimen.Info.Id} extent={box.size:F3} center={box.center:F3} origin={subject.localPosition:F3}");
                Click("threat-next");
                Require(!subject.gameObject.activeInHierarchy,"Left duplicate specimen "+i);
            }
            Require(visited==27 && quiet==visited && exhibit.Threat.Index==0,"Incomplete enemy guide traversal");
            Debug.Log($"EXHIBIT_THREATS views={visited} reduced={quiet}");
            Click("threat-prev");
            Require(exhibit.Threat.Index==models-1,"Reverse direction");
            Click("threat-next");
            Click("exhibit-suit");
            Require(!exhibit.InspectingThreat && op.gameObject.activeInHierarchy && exhibit.Zoom==0 && !view.SelectKey("threat-next"),"Restore suit from threat");
            Back();
            Require(exhibit==null && view.Selected=="exhibit" && section==Section.Commands,"Keyboard return");
            Require(!op.gameObject.activeInHierarchy && previous.isActiveAndEnabled && bench.Selected==selected && RenderSettings.sun==sun,"Restore workbench");
            Click("inspect");Back();
            Require(view.Selected=="inspect","Weapon inspection regression");
            Click("exhibit");Click("exhibit-close");
            Require(exhibit==null && view.Selected=="exhibit","Pointer return");
            Click("exhibit");Click("exhibit-foes");EnterGameplay();
            Require(stage==Stage.Gameplay && exhibit==null && bench==null && main.PlayerCamera.enabled && weapon.Rig.Optics.enabled,"Cleanup");
            Require(weapon.CurrentSlot==slot && weapon.MagazineAmmo==rounds,"Live inventory changed");
            Require(inventory==(kit.Selected,kit.Stock(PodMode.Pulse),kit.Stock(PodMode.Arc),kit.Stock(PodMode.Decoy),
                kit.Stock(PodMode.Rotor),kit.Thrown,kit.Slashes,main.Projector.Placements),"Tactical inventory changed");
        }
        try
        {
            Test();
            Debug.Log("EXHIBIT_PASS F17=13 gloves=2 joints=34 presets=3 k4="+HasK4()+" threats="+ThreatSpecimen.Guide.Length+" cleanup=true");
            Application.Quit(0);
        }
        catch(Exception ex)
        {
            Debug.LogError("EXHIBIT_FAIL "+ex);
            Application.Quit(4);
        }
    }
}
#endif
