#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

public sealed partial class ProductMenuController
{
    // Drive real menu commands and the same lens controls used by Manipulate.
    // No OS input is synthesized. The active weapon never becomes the display model.
    private IEnumerator RunInspectionProbe()
    {
        string step="setup",folder=null;
        int errors=0,models=0,poses=0;
        bool headless=SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null;
        if(headless)
        {
            Time.captureDeltaTime=1f/60;
            Application.targetFrameRate=-1;
        }
        var frames=new HashSet<ulong>();
        void CountErrors(string message,string trace,LogType kind)
        {
            if(kind==LogType.Error || kind==LogType.Exception || kind==LogType.Assert ||
               (kind==LogType.Warning && (message.Contains("FontAsset is invalid") ||
                message.Contains("Unable to load font face") || message.Contains("character with Unicode value") ||
                message.Contains("Using native workbench camera")))) errors++;
        }

        IEnumerable<string> Steps()
        {
            Require(MissionSession.IsAutomated && bypass,"isolated diagnostic profile required");
            if(!headless)
            {
                var args=Environment.GetCommandLineArgs();
                int next=Array.IndexOf(args,"-inspectprobe")+1;
                Require(next>0 && next<args.Length && Regex.IsMatch(args[next],@"\A[a-zA-Z0-9_][a-zA-Z0-9_-]{0,62}\z"),
                    "expected a new evidence folder name");
                folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Evidence","Reviews",args[next]));
                Require(!Directory.Exists(folder),"evidence folder already exists");
                Directory.CreateDirectory(folder);
            }
            var player=PlayerController.Instance;
            var gun=player.GetComponentInChildren<WeaponSystem>();
            var world=player.PlayerCamera;
            var optics=gun.Rig.Optics;
            Require(player.ProbeInput==null && world && optics && world.enabled && optics.enabled,"world camera setup");
            var sun=RenderSettings.sun;
            var sky=RenderSettings.ambientSkyColor;
            var equator=RenderSettings.ambientEquatorColor;
            var ground=RenderSettings.ambientGroundColor;
            float shadows=QualitySettings.shadowDistance;
            int pixels=QualitySettings.pixelLightCount;
            var masks=new Dictionary<Light,int>();
            foreach(var light in UnityEngine.Object.FindObjectsByType<Light>()) masks.Add(light,light.cullingMask);
            models=gun.SlotCount;
            var inventory=(gun.CurrentSlot,gun.Shots,player.CurrentHealth);
            var ammo=new (int magazine,int reserve)[models];
            for(int i=0;i<models;i++)ammo[i]=(gun.RoundsIn(i),gun.ReserveIn(i));
            void Press(string key)
            {
                Require(view.SelectKey(key),"missing command "+key);
                view.Activate();
            }
            player.ProbeInput=()=>default;
            try
            {
                ShowTitle();
                Require(bench!=null && bench.Count==models && IsTitle && view.SelectKey("inspect"),"workbench unavailable");
                var camera=bench.Camera;
                var prism=bench.Selected;
                Require(!bench.Profile.Heavy && prism && !prism.IsChildOf(player.transform),"initial model");
                Require(view.SelectKey("deploy"),"Deployment not reachable");
                yield return "01-workbench";
                Press("inspect");
                var primaryRotation=Quaternion.identity;
                var receivers=new Transform[models];
                for(int index=0;index<models;index++)
                {
                    if(index!=0)Press("cycle-model");
                    receivers[index]=bench.Selected;
                    for(int i=0;i<index;i++)Require(!receivers[i].gameObject.activeInHierarchy,"two models visible");
                    Require(bench.Slot==index && bench.Profile==gun.ProfileAt(index) && bench.Magnetic==(index==2) &&
                            bench.Magnification==0f && view.SelectKey("cycle-model"),"weapon selection");
                    string name=bench.Profile.name;
                    yield return $"{index*4+2:D2}-{name}";
                    var baseline=bench.Selected.rotation;
                    if(index==0)primaryRotation=baseline;
                    float fov=camera.fieldOfView;
                    bench.Magnify(1.5f);
                    yield return $"{index*4+3:D2}-{name}-close";
                    Require(bench.Magnification==1 && camera.fieldOfView<fov-1f,"zoom did not engage");
                    foreach(var pause in InspectPan(baseline,Press)) yield return pause;
                    bench.Magnify(-2f);
                    bench.Turn(new Vector2(180,0));
                    yield return $"{index*4+4:D2}-{name}-back";
                    Require(Quaternion.Angle(baseline,bench.Selected.rotation)>179 &&
                            Mathf.Abs(fov-camera.fieldOfView)<.25f,"opposite side or zoom restore");
                    Press("reset-model");
                    bench.Turn(new Vector2(-36,15),-32);
                    bench.Spin(72);
                    yield return $"{index*4+5:D2}-{name}-roll";
                    float angle=Quaternion.Angle(baseline,bench.Selected.rotation);
                    Require(angle>35 && angle<100,"rotation or reset");
                }
                Press("cycle-model");
                Require(bench.Selected==prism && bench.Slot==0 && view.SelectKey("rack"),"primary return");
                for(int i=1;i<models;i++)Require(!receivers[i].gameObject.activeInHierarchy,"stale model");
                yield return $"{models*4+2:D2}-prism-return";
                Require(Quaternion.Angle(primaryRotation,prism.rotation)<.1f && bench.Camera==camera,"pose reset");
                Press("rack");
                Require(section==Section.Commands && view.Selected=="inspect" && !bench.Inspecting,"rack");
                yield return $"{models*4+3:D2}-rack";
                Press("inspect");
                Back();
                Require(section==Section.Commands && !bench.Inspecting,"keyboard back");
                EnterGameplay();
                SetPaused(true);
                Require(stage==Stage.Pause && bench==null && IsPaused && AudioListener.pause && Time.timeScale==0,"pause");
                yield return $"{models*4+4:D2}-pause";
                Require(!camera && world.enabled && optics.enabled,"display teardown");
                foreach(var receiver in receivers)Require(!receiver,"stale display after teardown");
                Press("resume");
                yield return null;
                Require(!IsPaused && !view.Visible && stage==Stage.Gameplay && Time.timeScale==1 && !AudioListener.pause &&
                        world.isActiveAndEnabled && optics.isActiveAndEnabled,"resume");
                Require(RenderSettings.sun==sun && RenderSettings.ambientSkyColor==sky &&
                        RenderSettings.ambientEquatorColor==equator && RenderSettings.ambientGroundColor==ground &&
                        QualitySettings.pixelLightCount==pixels && Mathf.Approximately(shadows,QualitySettings.shadowDistance),"lighting restore");
                foreach(var pair in masks) if(pair.Key) Require(pair.Key.cullingMask==pair.Value,"mask "+pair.Key.name);
                Require(inventory==(gun.CurrentSlot,gun.Shots,player.CurrentHealth),"live player mutated");
                for(int i=0;i<models;i++) Require(ammo[i]==(gun.RoundsIn(i),gun.ReserveIn(i)),"ammunition changed "+i);
                Require(poses==models*4+4 && frames.Count==(headless?0:models*2+4) && errors==0,"pose, frame or error count");
            }
            finally { if(player) player.ProbeInput=null; }
        }

        Application.logMessageReceived+=CountErrors;
        using var sequence=Steps().GetEnumerator();
        try
        {
            while(true)
            {
                try
                {
                    if(!sequence.MoveNext()) break;
                    step=sequence.Current;
                }
                catch(Exception ex) { Fail(ex); yield break; }
                if(step==null) { yield return null; continue; }
                // Native layout and lens interpolation run on unscaled time even when the title pauses the world.
                ++poses;
                if(headless)
                {
                    for(int i=0;i<52;i++)yield return null;
                }
                else
                {
                    yield return new WaitForSecondsRealtime(.84f);
                    yield return new WaitForEndOfFrame();
                }
                try
                {
                    Require(view.Visible && view.Root.panel!=null && IsPaused && AudioListener.pause,"inactive menu");
                    // Save two opposing views per weapon. Zoom and roll still run through
                    // the real controls and their bounds are measured without writing images.
                    if(!headless && !step.EndsWith("-close",StringComparison.Ordinal) && !step.EndsWith("-roll",StringComparison.Ordinal))
                        CaptureMenu(folder,step,frames);
                    foreach(var button in view.Root.Query<Button>().ToList())
                    {
                        if(!button.enabledInHierarchy || headless) continue;
                        var hit=button.panel.Pick(button.worldBound.center);
                        Require(hit==button || (hit!=null && button.Contains(hit)),"covered control "+button.name);
                    }
                    if(!step.EndsWith("-pause",StringComparison.Ordinal)) InspectGeometry(step,headless);
                    Require(errors==0,"engine or font error");
                }
                catch(Exception ex) { Fail(ex); yield break; }
            }
            Debug.Log($"INSPECTPROBE_PASS headless={headless} poses={poses} frames={frames.Count} size={Screen.width}x{Screen.height} models={models} rack=True paused=True resumed=True restored=True errors={errors} folder={folder}");
            Application.Quit(0);
        }
        finally { Application.logMessageReceived-=CountErrors; }

        void Fail(Exception error)
        {
            Debug.LogError($"INSPECTPROBE_FAIL step={step??"resume"} errors={errors} reason={error}");
            Application.Quit(27);
        }
    }

    private IEnumerable<string> InspectPan(Quaternion baseline,Action<string> press)
    {
        var camera=bench.Camera;
        // Exercise the same height-normalized drag as the workbench. Follow a
        // fixed point in the actual model rather than inferring movement from input.
        var selected=bench.Selected;
        var meshes=selected.GetComponentsInChildren<MeshRenderer>();
        var box=meshes[0].bounds;
        for(int i=1;i<meshes.Length;i++) box.Encapsulate(meshes[i].bounds);
        var anchor=box.center;
        Vector2 Project()
        {
            var viewport=camera.WorldToViewportPoint(anchor);
            Require(viewport.z>camera.nearClipPlane && float.IsFinite(viewport.x) &&
                    float.IsFinite(viewport.y),"pan projection");
            return new Vector2(viewport.x*camera.aspect,viewport.y);
        }
        var original=Project();
        var drag=new Vector2(.09f,.055f);
        bench.Pan(drag);
        yield return null;
        var positive=Project()-original;
        bench.Pan(drag*-2);
        yield return null;
        var negative=original-Project();
        Require(positive.x>.035f && positive.y>.018f && negative.x>.035f && negative.y>.018f,
                "two-axis model pan");
        // Extreme drags are checked at the same instant to avoid presenting an
        // offscreen crop to the player. No interpolation or test-only camera pose.
        bench.Pan(Vector2.one*4f);
        bench.Advance(0,Vector2.zero);
        var limit=Project();
        bench.Pan(Vector2.one*4f);
        bench.Advance(0,Vector2.zero);
        float drift=Vector2.Distance(limit,Project());
        Require(drift<.001f && (limit-original).x>positive.x && (limit-original).y>positive.y,
            "pan clamp");
        press("reset-model");
        Require(bench.Magnification==0f && view.SelectKey("cycle-model"),"pan reset command");
        bench.Magnify(1.5f);
        yield return null;
        float error=Vector2.Distance(original,Project());
        Require(error<.003f && bench.Selected==selected && Quaternion.Angle(baseline,selected.rotation)<.1f,
            "pan changed pose or failed to reset");
        string weapon=bench.Profile.name;
        Debug.Log(FormattableString.Invariant($"INSPECT_PAN weapon={weapon} right={positive.x:F5} up={positive.y:F5} left={negative.x:F5} down={negative.y:F5} clamp={drift:F6} reset={error:F6}"));
    }

    private void InspectGeometry(string step,bool headless)
    {
        var player=PlayerController.Instance;
        var model=bench.Selected;
        var lens=bench.Camera;
        var effect=lens.GetComponent<InspectionLens>();
        bool raised=section==Section.Inspect;
        Require(IsTitle && !player.PlayerCamera.enabled && !player.GetComponentInChildren<WeaponSystem>().Rig.Optics.enabled &&
                lens.isActiveAndEnabled && lens.cullingMask==(raised?(1<<29):0) && effect &&
                (headless||!raised?!effect.enabled:effect.isActiveAndEnabled),"camera isolation");
        if(!raised) Require(view.Root.Q<MenuBackdrop>("watch")!=null && !lens.allowHDR && !lens.allowMSAA,"hidden workbench");
        Require(bench.Inspecting==raised && Mathf.Abs(bench.Blend-(raised?1:0))<.001f &&
                Mathf.Abs(effect.Inspection-bench.Blend)<.001f && effect.Focus>0,
                $"unsettled lens section={section} raised={bench.Inspecting} blend={bench.Blend:F3} effect={effect.Inspection:F3} focus={effect.Focus:F3}");
        if(raised) Require(view.Root.Q<Label>("menu-heading")?.text==bench.Profile.displayName,"weapon heading");
        Require(model.gameObject.activeInHierarchy && !model.IsChildOf(player.transform) &&
                model.GetComponentsInChildren<SkinnedMeshRenderer>().Length==0 && !model.GetComponentInChildren<Collider>(),"display isolation");

        // Bounds include empty corners. Report overscan, especially for a deliberate close-up;
        // the final crop and the rail's overlap with the silhouette still need human review.
        float left=float.PositiveInfinity,right=float.NegativeInfinity,low=left,high=right;
        int count=0,visible=0;
        foreach(var render in model.GetComponentsInChildren<MeshRenderer>())
        {
            if(!render.enabled) continue;
            Require(render.gameObject.layer==29,"weapon escaped lens layer");
            count++;
            if(render.isVisible) visible++;
            var box=render.localBounds;
            for(int corner=0;corner<8;corner++)
            {
                var signs=new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1);
                var point=render.transform.TransformPoint(box.center+Vector3.Scale(signs,box.extents));
                var p=lens.WorldToViewportPoint(point);
                Require(float.IsFinite(p.x) && float.IsFinite(p.y) && p.z>lens.nearClipPlane && p.z<lens.farClipPlane,"invalid depth");
                left=Mathf.Min(left,p.x);right=Mathf.Max(right,p.x);
                low=Mathf.Min(low,p.y);high=Mathf.Max(high,p.y);
            }
        }
        var root=view.Root.worldBound;
        float panel=headless?.3f:(view.Body.worldBound.xMax-root.xMin)/root.width;
        Require(((headless || !raised)?count:visible)>0 && left<1 && right>panel && low<1 && high>0,"weapon outside view");
        string weapon=bench.Profile.name;
        Debug.Log(FormattableString.Invariant($"INSPECT_VIEW name={step} weapon={weapon} lift={bench.Blend:F2} zoom={bench.Magnification:F2} fov={lens.fieldOfView:F2} panel={panel:F4} left={left:F4} right={right:F4} low={low:F4} high={high:F4} renderers={count} visible={visible}"));
    }
}
#endif
