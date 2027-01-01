#if TIDE_QA
using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

// Diagnostic single poses. Null-Gfx logic probes never enter this path.
[DefaultExecutionOrder(310)]
internal sealed class ArenaView : MonoBehaviour
{
    private static readonly string[] Args=Environment.GetCommandLineArgs();
    private static string Arg(string name,string fallback=null)
    {
        int n=Array.IndexOf(Args,name);
        return n>=0 && n+1<Args.Length?Args[n+1]:fallback;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Arg("-arenaview")!=null || Arg("-titleview")!=null)new GameObject("Art direction lens").AddComponent<ArenaView>();
    }
    private OperatorAction action;
    private int errors;
    private string pose,label;
    private void OnEnable()=>Application.logMessageReceived+=Log;
    private void OnDisable()=>Application.logMessageReceived-=Log;
    private void Log(string msg,string trace,LogType type)
    {
        if(type is LogType.Exception or LogType.Error or LogType.Assert)++errors;
    }
    private IEnumerator Start()
    {
        var run=Survey();
        for(int i=0;i<480;i++)
        {
            bool more;
            try {more=run.MoveNext();}
            catch(Exception ex){Debug.LogError($"VIEW_FAIL pose={pose} {ex}");Application.Quit(3);yield break;}
            if(errors>0)break;
            if(!more){Debug.Log($"VIEW_PASS pose={pose} id={label}");Application.Quit(0);yield break;}
            yield return run.Current;
        }
        Debug.LogError($"VIEW_FAIL timeout pose={pose} errors={errors}");
        Application.Quit(3);
    }

    private static void Closeup(PlayerController player,Vector3 centre,Vector3 eye,float angle)
    {
        var camera=new GameObject("Device inspection").AddComponent<Camera>();
        camera.CopyFrom(OperatorCamera.Display(player));
        camera.gameObject.AddComponent<StationLens>().Exterior=true;
        camera.cullingMask=(camera.cullingMask|1<<OperatorBody.Layer)&~(1<<PrismRig.Layer);
        camera.aspect=ReviewRenderBudget.OutputAspect;
        camera.fieldOfView=Camera.HorizontalToVerticalFieldOfView(angle,camera.aspect);
        camera.nearClipPlane=.018f;
        camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(centre-eye));
        camera.enabled=true;
        HUDController.Instance.GetComponentInChildren<UIDocument>().rootVisualElement.style.opacity=0;
        ReviewRenderBudget.Only=camera;
    }

    private IEnumerator Survey()
    {
        bool title=Arg("-titleview")!=null;
        label=Arg(title?"-titleview":"-arenaview");
        if(!Regex.IsMatch(label,@"\A[a-zA-Z0-9_][a-zA-Z0-9_-]{0,62}\z") || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
            throw new InvalidOperationException("Need pose id and a graphics device");
        string basePath=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Evidence","Reviews"));
        Directory.CreateDirectory(basePath);
        pose=Arg("-pose",title?"title":"plate");
        if(!Regex.IsMatch(pose,@"\A[a-zA-Z0-9_-]{1,32}\z"))throw new InvalidOperationException("Bad pose");
        string path=Path.Combine(basePath,label+"_"+MissionSession.MissionId+"_"+pose+".png");
        if(File.Exists(path))throw new InvalidOperationException("Pose already exists "+path);
        yield return null;
        if(MissionSession.AtBathyal && pose is "plate" or "airlock" or "reference" or "detail")
            BathyalWinch.Instance.HoldPose=true;
        if(MissionSession.AtStratus && pose is "plate" or "airlock")
            StratusCatalyst.Instance.HoldPose=true;
        yield return null;
        var menu=ProductMenuController.Instance;
        var player=PlayerController.Instance;
        if(!player || !menu)throw new InvalidOperationException("Scene load failed");
        if(float.TryParse(Arg("-tideHudScale"),System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,out float reportedScale))
        {
            if(reportedScale<.75f || reportedScale>1.5f)throw new ArgumentOutOfRangeException("scale");
            GameSettings.Current.hudScale=reportedScale;
        }
        player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,action);
        player.SetProbeProtection(45);
        if(title)
        {
            if(!ProductMenuController.IsTitle)throw new InvalidOperationException("Expected title");
            float settle=.7f;
            if(pose is "setup" or "arraymenu" or "deepmenu")
            {
                menu.VerifyCommand("deploy");
                if(pose!="setup")
                    for(int i=0;i<MissionSession.MapIndex(pose=="deepmenu"?MissionSession.BathyalId:MissionSession.StratusId);i++)menu.VerifyCommand("map");
            }
            else if(pose=="travel")menu.VerifyTransit();
            else if(pose=="scores")menu.VerifyCommand("scores");
            else if(pose=="quit")menu.VerifyCommand("quit");
            else if(pose.StartsWith("guide",StringComparison.Ordinal))
            {
                menu.VerifyCommand("guide");
                if(int.TryParse(pose.Substring(5),out int chapter))menu.VerifyCommand("read-"+chapter);
            }
            else if(pose.StartsWith("settings",StringComparison.Ordinal))
            {
                menu.VerifyCommand("settings");
                if(int.TryParse(pose.Substring(8),out int i))menu.VerifyTab(i);
            }
            else if(pose=="operator"||pose=="mask"||pose=="back"||pose=="kit")
            {
                menu.VerifyCommand("exhibit");
                if(pose=="back")menu.VerifyCommand("exhibit-focus-2");
                if(pose=="mask")menu.VerifyCommand("exhibit-focus-1");
                if(pose=="kit")menu.VerifyCommand("exhibit-kit");
            }
            else if(pose is "t6front" or "t6back")menu.VerifyGearPose("gear_6_0");
            else if(pose is "a4front" or "a4back" or "a4field" or "a4open")menu.VerifyGearPose("gear_3_0");
            else if(pose is "l5front" or "l5back" or "l5field" or "l5open")menu.VerifyGearPose("gear_4_0");
            else if(pose is "d8front" or "d8back" or "d8field" or "d8open")menu.VerifyGearPose("gear_7_0");
            else if(pose=="rotorplan")menu.VerifyGearPose("gear_5_0");
            else if(pose.StartsWith("gear_",StringComparison.Ordinal))menu.VerifyGearPose(pose);
            else if(pose is "mantleplan" or "bracerplan" || pose.StartsWith("threat_",StringComparison.Ordinal))
            {
                var frame=pose.Split('_');
                bool plan=pose is "mantleplan" or "bracerplan";
                var kind=pose=="bracerplan"?ThreatSpecimen.Kind.Ram:ThreatSpecimen.Kind.Mantle;
                int page=plan?Array.FindIndex(ThreatSpecimen.Guide,card=>card.Id==kind):int.Parse(frame[1]);
                int detail=plan?0:int.Parse(frame[2]);
                if(page<0 || page>=ThreatSpecimen.Guide.Length || detail<0 || detail>2)
                    throw new InvalidOperationException("Bad guide frame");
                menu.VerifyCommand("exhibit");
                menu.VerifyCommand("exhibit-foes");
                for(int n=0;n<page;n++)menu.VerifyCommand("threat-next");
                menu.VerifyCommand("exhibit-focus-"+detail);
                if(detail==1)
                {
                    // Capture the open mantle before the short discharge.
                    if(ThreatSpecimen.Guide[page].Id==ThreatSpecimen.Kind.Mantle)settle=.52f;
                    else if(ThreatSpecimen.Guide[page].Id==ThreatSpecimen.Kind.Ram)settle=.40f;
                    else yield return new WaitForSecondsRealtime(.68f);
                }
            }
            else if(pose is "inspect" or "shotgun" or "magnet")
            {
                menu.VerifyCommand("inspect");
                if(pose!="inspect")menu.VerifyCommand("cycle-model");
                if(pose=="magnet")menu.VerifyCommand("cycle-model");
            }
            else if(pose!="title")throw new InvalidOperationException("Bad title pose");
            yield return new WaitForSecondsRealtime(settle);
            if(pose is "t6front" or "t6back" or "a4front" or "a4back" or "a4field" or "a4open" or
                "l5front" or "l5back" or "l5field" or "l5open")
            {
                bool rear=pose.EndsWith("back",StringComparison.Ordinal);
                var rig=menu.VerifyRotorRig;
                var cam=rig.HoldGearReference(rear,pose.EndsWith("field",StringComparison.Ordinal),
                    pose.EndsWith("open",StringComparison.Ordinal));
                float half=pose.EndsWith("open",StringComparison.Ordinal)?816:627;
                string code=rig.Handheld.Info.Asset;
                float pitch=code=="T6"?T6Rig.Pitch:BeaconRig.Pitch;
                foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
                    doc.rootVisualElement.style.opacity=0;
                ReviewRenderBudget.Only=cam;
                yield return null;
                Vector2 Pixel(Vector3 p)
                {
                    Vector3 q=cam.WorldToViewportPoint(rig.Selected.TransformPoint(p));
                    return 2*half*new Vector2(q.x,1-q.y);
                }
                var centre=Pixel(Vector3.zero);
                var check=Pixel(new Vector3(-300f,7f,0)*pitch);
                if(Vector2.Distance(centre,new Vector2(half,half))>.1f ||
                   Vector2.Distance(check,new Vector2(half+(rear?-300:300),half-7))>.1f || Screen.width!=Screen.height)
                    throw new InvalidOperationException($"{code} optics shifted {centre} {check} {Screen.width}x{Screen.height}");
                Debug.Log($"VIEW_{code}ORTHO datum={centre:F3} probe={check:F3} rear={rear} pixels={Screen.width}");
            }
            if(pose is "d8front" or "d8back" or "d8field" or "d8open")
            {
                bool rear=pose=="d8back";
                var rig=menu.VerifyRotorRig;
                var lens=rig.HoldGearReference(rear,pose=="d8field",pose=="d8open");
                foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
                    doc.rootVisualElement.style.opacity=0;
                ReviewRenderBudget.Only=lens;
                yield return null;
                Vector2 Pixel(Vector3 offset)
                {
                    var pos=lens.WorldToViewportPoint(rig.Selected.TransformPoint(offset));
                    return new Vector2(1024*pos.x,1536*(1-pos.y));
                }
                var grip=Pixel(Vector3.zero);
                var hub=Pixel(D8Rig.Hub);
                if(Vector2.Distance(grip,new Vector2(rear?503:521,1026))>.2f ||
                   Vector2.Distance(hub,new Vector2(rear?428.25f:595.75f,224.25f))>.2f ||
                   Mathf.Abs(ReviewRenderBudget.OutputAspect-2f/3)>.001f)
                    throw new InvalidOperationException($"D8 framing shifted {grip} {hub} {ReviewRenderBudget.OutputAspect}");
                Debug.Log($"VIEW_D8ORTHO grip={grip:F3} spindle={hub:F3} profile={pose} rear={rear}");
            }
            if(pose=="bracerplan")
            {
                var side=menu.VerifyRotorRig.HoldBracerReference(out var datum);
                foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
                    doc.rootVisualElement.style.opacity=0;
                ReviewRenderBudget.Only=side;
                yield return null;
                Vector2 Pixel(Vector3 local)
                {
                    var p=side.WorldToViewportPoint(datum.TransformPoint(local));
                    return new Vector2(1536*p.x,1024*(1-p.y));
                }
                var deck=Pixel(Vector3.zero);
                var check=Pixel(new Vector3(.17f,.136f,.136f));
                if(!side.orthographic || Mathf.Abs(ReviewRenderBudget.OutputAspect-1.5f)>.001f ||
                   Vector2.Distance(deck,new Vector2(741,900))>.1f ||
                   Vector2.Distance(check,new Vector2(641,800))>.1f)
                    throw new InvalidOperationException($"K-12 framing shifted {deck} {check} {ReviewRenderBudget.OutputAspect}");
                Debug.Log($"VIEW_BRACERORTHO deck={deck:F3} probe={check:F3} width={side.orthographicSize*3:F5} target={Screen.width}x{Screen.height}");
            }
            if(pose=="mantleplan")
            {
                var front=menu.VerifyMantleReference(out var orb);
                foreach(var doc in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
                    doc.rootVisualElement.style.opacity=0;
                ReviewRenderBudget.Only=front;
                yield return null;
                Vector2 Pixel(Vector3 world)
                {
                    var p=front.WorldToViewportPoint(world);
                    return new Vector2(1536*p.x,1024*(1-p.y));
                }
                var eye=Pixel(orb.position);
                var right=Pixel(orb.position+Vector3.left*.1f);
                if(Vector2.Distance(eye,new Vector2(768,400))>.1f || Vector2.Distance(right,new Vector2(868,400))>.1f)
                    throw new InvalidOperationException($"Mantle reference moved {eye} {right}");
                Debug.Log($"VIEW_MANTLEORTHO eye={eye:F3} minusX100={right:F3} height={front.orthographicSize*2:F3} target={Screen.width}x{Screen.height}");
            }
            if(pose=="rotorplan")
            {
                var rig=menu.VerifyRotorRig;
                var item=rig.Selected;
                var top=new GameObject("Rotor proof").AddComponent<Camera>();
                top.CopyFrom(rig.Camera);
                top.orthographic=true;
                top.aspect=Screen.width/(float)Screen.height;
                top.orthographicSize=.102828f/top.aspect;
                top.transform.SetPositionAndRotation(item.TransformPoint(new Vector3(.001968f,.4f,-.000328f)),
                    item.rotation*Quaternion.Euler(90f,0f,0f));
                foreach(var view in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
                    view.rootVisualElement.style.opacity=0;
                ReviewRenderBudget.Only=top;
                top.enabled=true;
                yield return null;
                Debug.Log($"VIEW_ROTORTHO {item.position:F6} camera={top.transform.position:F6} width={top.orthographicSize*2*top.aspect:F6}");
            }
        }
        else if(pose=="plate" || pose=="airlock" || pose=="reference" || pose=="detail" || pose=="disk")
        {
            for(int i=0;i<5;i++)yield return null;
            var camera=new GameObject("Survey").AddComponent<Camera>();
            camera.CopyFrom(player.PlayerCamera);
            camera.transform.SetPositionAndRotation(player.PlayerCamera.transform.position,player.PlayerCamera.transform.rotation);
            camera.gameObject.AddComponent<StationLens>().Exterior=MissionSession.AtDock || MissionSession.AtForge || MissionSession.AtStratus || MissionSession.AtBathyal;
            camera.cullingMask&=~((1<<PrismRig.Layer)|(1<<OperatorBody.Layer));
            camera.aspect=Screen.width/(float)Screen.height;
            camera.fieldOfView=Camera.HorizontalToVerticalFieldOfView(86,camera.aspect);
            camera.enabled=true;
            var doc=HUDController.Instance.GetComponentInChildren<UIDocument>();
            doc.rootVisualElement.style.opacity=0;
            ReviewRenderBudget.Only=camera;
            if(MissionSession.AtBathyal)BathyalDeck.ConfigureReference(camera,pose=="airlock");
            else if(MissionSession.AtStratus)StratusDeck.ConfigureReference(camera,pose=="airlock");
            else if(MissionSession.AtForge)ForgeDeck.ConfigureReference(camera);
            else if(MissionSession.AtDock)camera.transform.SetPositionAndRotation(new Vector3(-4.6f,3.6f,-19.5f),Quaternion.Euler(-6f,19f,0));
            else if(MissionSession.AtTide)camera.transform.SetPositionAndRotation(new Vector3(-8.7f,6.83f,-10.22f),Quaternion.Euler(14,38,0));
            else camera.transform.SetPositionAndRotation(new Vector3(-1.25f,1.72f,-10.4f),Quaternion.Euler(-3.5f,6,0));
            if(pose=="disk")
            {
                var area=MissionDirector.Instance.GetComponentInChildren<CaptureBoundary>();
                if(!area || !area.Datum)throw new InvalidOperationException("Inspection needs Control mode");
                var anchor=area.Datum;
                const float elevation=1.37f;
                camera.orthographic=true;
                camera.orthographicSize=.627f/camera.aspect;
                camera.transform.SetPositionAndRotation(anchor.TransformPoint(new Vector3(.003f,elevation,-.021f)),
                    anchor.rotation*Quaternion.Euler(90,0,0));

            }
            if(pose=="detail")
            {
                var x=Arg("-eye","0,1.65,-24.5,0,0,70").Split(',');
                float N(int i)=>float.Parse(x[i],System.Globalization.CultureInfo.InvariantCulture);
                ForgeDeck.ConfigureReference(camera,new Vector3(N(0),N(1),N(2)),Quaternion.Euler(N(3),N(4),0),N(5));
            }
            // Capture a clean selection plate from the live map. Only the
            // QA view omits moving enemy silhouettes and their warning meshes.
            if(Array.IndexOf(Args,"-vacant")>=0)
            {
                int actors=0,hidden=0;
                foreach(var enemy in FindObjectsByType<EnemyAI>())
                {
                    ++actors;
                    foreach(var surface in enemy.GetComponentsInChildren<Renderer>(true))
                    {
                        ++hidden;
                        surface.forceRenderingOff=true;
                    }
                }
                Debug.Log($"VIEW_ARCHITECTURE unitCount={actors} renderers={hidden}");
            }
            Time.timeScale=0;
            yield return null;
            yield return null;
            Debug.Log($"VIEW_LENS lens={camera.fieldOfView:F3} eye={camera.transform.position} euler={camera.transform.eulerAngles} rect={camera.pixelRect}");
        }
        else
        {
            if(!MissionSession.Playing)throw new InvalidOperationException("Expected live arena");
            yield return new WaitForSeconds(.6f);
            if(pose is "portside" or "bell" or "bellthird" or "bridge" or "approach" or "water" or "hatch" or "sump" or "deckhouse")
            {
                var deck=FindAnyObjectByType<BathyalDeck>();
                var winch=BathyalWinch.Instance;
                if(!deck || !winch)throw new InvalidOperationException("Missing winch");
                Time.captureDeltaTime=1f/60;
                if(pose=="bridge")player.ReturnToFloor(new Vector3(-17.31f,4.373f,3.64f),68f,2f);
                else if(pose=="water")player.ReturnToFloor(new Vector3(-7.2f,.053f,-.4f),-29f,-31f);
                else if(pose=="hatch")player.ReturnToFloor(new Vector3(1.58f,.076f,-22.28f),194f,-2f);
                else if(pose=="deckhouse")player.ReturnToFloor(new Vector3(-13.833f,4.326f,5.681f),29f,2.5f);
                else if(pose=="approach")player.ReturnToFloor(new Vector3(10.228f,.063f,.671f),29.83f,0f);
                else
                {
                    var target=deck.Consoles[0].transform.position+Vector3.up*.34f;
                    var feet=new Vector3(-7.327f,.048f,8.282f);
                    var aim=Quaternion.LookRotation(target-feet-Vector3.up*1.62f).eulerAngles;
                    player.ReturnToFloor(feet,aim.y,Mathf.DeltaAngle(0,aim.x));
                    Physics.SyncTransforms();
                    yield return new WaitForSeconds(.35f);
                    if(pose!="portside")
                    {
                        action=OperatorAction.Interact;
                        yield return null;
                        action=0;
                        if(!winch.Moving)throw new InvalidOperationException("Missed winch");
                        yield return new WaitForSeconds(2.86f);
                        if(!winch.Raised)throw new InvalidOperationException("Bell still landed");
                        if(pose=="sump")player.ReturnToFloor(new Vector3(2.97f,.259f,7.78f),-48f,-34f);
                        else player.ReturnToFloor(new Vector3(-.32f,.064f,-4.18f),.83f,-10f);
                        if(pose=="bellthird")
                        {
                            action=OperatorAction.ToggleView;
                            yield return null;
                            action=0;
                        }
                    }
                }
                yield return new WaitForSeconds(.49f);
                Debug.Log($"VIEW_BATHYAL pose={pose} y={winch.Height:F3} third={OperatorCamera.IsThirdPerson} feet={player.transform.position:F2}");
            }
            else if(Regex.IsMatch(pose,@"^(a4|l5|pulse)(hold|third|left|drop|fitted|contact|close)$"))
            {
                Time.captureDeltaTime=1f/60;
                var kit=player.Kit;
                var mode=pose.StartsWith("a4",StringComparison.Ordinal)?PodMode.Arc:
                    pose.StartsWith("l5",StringComparison.Ordinal)?PodMode.Decoy:PodMode.Pulse;
                bool third=pose.EndsWith("third") || pose.EndsWith("left") || pose.EndsWith("fitted");
                bool inspect=pose.EndsWith("contact");
                bool low=inspect || pose.EndsWith("drop");
                float angle=low?41:pose.EndsWith("close")?75:mode==PodMode.Pulse?25:10;
                player.ReturnToFloor(player.transform.position+Vector3.up*.024f,player.Yaw,angle);
                if(third)
                {
                    action=OperatorAction.ToggleView;
                    yield return null;
                    action=0;
                    yield return null;
                    if(pose.EndsWith("left"))
                    {
                        action=OperatorAction.SwapShoulder;
                        yield return null;
                        action=0;
                    }
                }
                while(kit.Selected!=mode)
                {
                    action=OperatorAction.CycleGear;
                    yield return null;
                    action=0;
                    yield return null;
                }
                yield return new WaitForSeconds(.35f);
                action=OperatorAction.Throw|OperatorAction.ThrowHeld;
                yield return null;
                action=OperatorAction.ThrowHeld;
                yield return new WaitForSeconds(.48f);
                if(!kit.Primed || kit.TraceForProbe.Count<2 || third!=OperatorCamera.IsThirdPerson)
                    throw new InvalidOperationException("Missing throw sight");
                var trace=kit.TraceForProbe;
                var end=trace.End;
                var item=player.Weapon.Gestures.Prop;
                if(!item || !item.gameObject.activeInHierarchy || !item.name.StartsWith(TacticalSignals.Model(mode)))
                    throw new InvalidOperationException("Missing fitted prop");
                Debug.Log($"VIEW_OPTIC id={mode} state={kit.Advice} range={trace.Distance:F2} turns={end.Bounces} tick={end.Ticks} position={item.position} mode={third}");
                if(low)
                {
                    action=0;
                    while(!kit.Committed)yield return null;
                    var pod=FindAnyObjectByType<TacticalPod>();
                    if(!pod || pod.Mode!=mode)throw new InvalidOperationException("Missing pod");
                    if(Quaternion.Angle(pod.Shell.rotation,PodMotion.Release(player.PlayerCamera.transform.rotation))>.08f)
                        throw new InvalidOperationException("Release angle");
                    while(!pod.Deployed)yield return null;
                    if(pod.Model==null)throw new InvalidOperationException("No active field");
                    while(pod.FieldAge<TacticalPod.FieldInterval+.049f)yield return null;
                    if(pod.Model.Extension<.99f || pod.Pulses!=2 || pod.Model.Lamps!=TacticalPod.Limit(mode)-1)
                        throw new InvalidOperationException("Field lamps or travel");
                    var hit=pod.Flight.LastHit;
                    float foot=Vector3.Dot(pod.Shell.position-hit.point,hit.normal);
                    Debug.Log($"VIEW_DROP id={mode} pulses={pod.Pulses} footMM={foot*1000:F3} normal={hit.normal} gap={Vector3.Distance(pod.transform.position,end.Position):F6}");
                    if(inspect)
                    {
                        var offset=mode==PodMode.Arc?new Vector3(.107f,.082f,.398f):new Vector3(-.112f,.097f,.411f);
                        Closeup(player,pod.Shell.position,pod.Shell.TransformPoint(offset),36);
                    }
                }
                if(pose.EndsWith("fitted"))
                {
                    Vector3 centre=item.position;
                    Closeup(player,centre,item.TransformPoint(new Vector3(.191f,.116f,.433f)),44);
                }
            }
            else if(pose.StartsWith("d8",StringComparison.Ordinal))
            {
                Time.captureDeltaTime=1f/60;
                bool outside=pose is "d8actor" or "d8third" or "d8left" or "d8drive" or "d8grip" or "d8fieldarm";
                var kit=player.Kit;
                var strike=kit.Maul;
                if(outside)
                {
                    action=OperatorAction.ToggleView;
                    yield return null;
                    action=0;
                    yield return null;
                    if(pose=="d8left")
                    {
                        action=OperatorAction.SwapShoulder;
                        yield return null;
                        action=0;
                    }
                    if(!OperatorCamera.IsThirdPerson)throw new InvalidOperationException("Missing shoulder");
                }
                if(pose is "d8wave" or "d8drive")
                {
                    player.ReturnToFloor(player.transform.position+.031f*Vector3.up,player.Yaw,55);
                    Physics.SyncTransforms();
                }
                action=OperatorAction.Maul;
                yield return null;
                action=0;
                yield return new WaitForSeconds(.48f);
                if(!kit.CarryingMaul || !player.Weapon.Gestures.Prop)throw new InvalidOperationException("Missing tool");
                if(pose is "d8charge" or "d8left" or "d8wave" or "d8drive")
                {
                    action=OperatorAction.Aim;
                    yield return new WaitForSeconds(.852f);
                    if(pose is "d8wave" or "d8drive")
                    {
                        action=0;
                        yield return new WaitForSeconds(.27f);
                        if(strike.Bursts!=1)throw new InvalidOperationException("Missed floor");
                    }
                }
                else if(pose is "d8inspect" or "d8heel")
                {
                    action=OperatorAction.Inspect;
                    yield return null;
                    action=0;
                    yield return new WaitForSeconds(pose=="d8inspect"?.41f:1.126f);
                }
                else if(pose is "d8fore" or "d8return")
                {
                    action=OperatorAction.Fire;
                    yield return new WaitForSeconds(pose=="d8fore"?.114f:.58f);
                }
                if(pose is "d8actor" or "d8grip" or "d8fieldarm")
                {
                    var item=player.Weapon.Gestures.Prop;
                    if(pose=="d8grip")
                    {
                        Vector3 focus=item.TransformPoint(new Vector3(0,.058f,0));
                        Closeup(player,focus,item.TransformPoint(new Vector3(-.169f,.112f,-.523f)),42);
                    }
                    else
                    {
                        Vector3 centre=player.transform.position+new Vector3(.096f,pose=="d8actor"?1.361f:.942f,.124f);
                        // Look across the shoulder so the tool clears the visor.
                        var reverse=Quaternion.Euler(0,player.Yaw,0);
                        var delta=pose=="d8actor"?new Vector3(-.587f,.135f,1.653f):new Vector3(-.897f,.041f,2.921f);
                        Closeup(player,centre,centre+reverse*delta,pose=="d8actor"?59:70);
                    }
                }
                Debug.Log($"VIEW_D8 pose={pose} state={strike.State} power={strike.Charge:F2} time={strike.Age:F3} bursts={strike.Bursts}");
            }
            else if(pose is "t6hold" or "t6third" or "t6left" or "t6actor" or "t6wave")
            {
                Time.captureDeltaTime=1f/60;
                if(pose is "t6third" or "t6left" or "t6actor")
                {
                    action=OperatorAction.ToggleView;
                    yield return null;
                    action=0;
                    yield return null;
                    if(pose=="t6left")
                    {
                        action=OperatorAction.SwapShoulder;
                        yield return null;
                        action=0;
                    }
                }
                var scout=RuntimeGuardProbe.Encounter(player);
                var counter=player.Kit.Guard;
                float limit=Time.time+5.5f;
                while(!RuntimeGuardProbe.React(scout) && Time.time<limit)yield return null;
                if(!RuntimeGuardProbe.React(scout))throw new InvalidOperationException("No warning");
                action=OperatorAction.Guard;
                while(counter.Catches==0 && Time.time<limit)yield return null;
                if(counter.TimedCatches!=1 || counter.Bars<4)throw new InvalidOperationException("Missed patrol");
                yield return new WaitForSeconds(pose=="t6actor"?.26f:.145f);
                if(pose=="t6wave")
                {
                    action=0;
                    yield return null;
                    yield return new WaitForSeconds(.034f);
                    if(counter.Bursts!=1 || counter.Targets!=1)throw new InvalidOperationException("No counter");
                }
                if(pose=="t6actor")
                {
                    var camera=new GameObject("Guard inspection").AddComponent<Camera>();
                    camera.CopyFrom(player.PlayerCamera);
                    camera.gameObject.AddComponent<StationLens>().Exterior=true;
                    camera.cullingMask=(camera.cullingMask|1<<OperatorBody.Layer)&~(1<<PrismRig.Layer);
                    camera.aspect=Screen.width/(float)Screen.height;
                    camera.fieldOfView=Camera.HorizontalToVerticalFieldOfView(46,camera.aspect);
                    Vector3 center=player.transform.position+new Vector3(.06f,1.31f,.15f);
                    Vector3 eye=center+new Vector3(-1.07f,.11f,1.9f);
                    camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(center-eye));
                    camera.enabled=true;
                    HUDController.Instance.GetComponentInChildren<UIDocument>().rootVisualElement.style.opacity=0;
                    ReviewRenderBudget.Only=camera;
                }
                Debug.Log($"VIEW_T6 charge={counter.Bars} caught={counter.Catches} hit={counter.Targets} text={HUDController.Instance.GuardLabelForProbe}");
            }
            else if(pose is "charge" or "spark")
            {
                var field=StratusCatalyst.Instance;
                if(!field)throw new InvalidOperationException("Need the collector");
                Time.captureDeltaTime=1f/60f;
                var foot=player.transform.position;
                var line=field.transform.position-(foot+Vector3.up*1.62f);
                float pitch=-Mathf.Atan2(line.y,new Vector2(line.x,line.z).magnitude)*Mathf.Rad2Deg;
                int rounds=pose=="charge"?2:3;
                for(int i=0;i<rounds;i++)
                {
                    player.ReturnToFloor(foot,Quaternion.LookRotation(line).eulerAngles.y,pitch);
                    Physics.SyncTransforms();
                    action=OperatorAction.Fire;
                    yield return null;
                    action=0;
                    if(i==rounds-1)break;
                    yield return new WaitForSeconds(.18f);
                }
                if(pose=="charge")
                {
                    yield return new WaitForSeconds(.27f);
                    if(Mathf.Abs(field.Fraction-.68f)>.001f)throw new InvalidOperationException("Collector load");
                }
                else
                {
                    for(int i=0;i<220 && field.Pulses==0;i++)yield return null;
                    if(field.Pulses==0)throw new InvalidOperationException("No pulse during encounter");
                    yield return new WaitForSeconds(.106f);
                }
                Debug.Log($"VIEW_STRATUS shots={player.Weapon.Shots} charge={field.Fraction:F2} arcs={field.LastLinks} kills={field.Kills} age={field.LastPulseAge:F3} status={HUDController.Instance.CollectorForProbe}");
            }
            else if(pose is "rotor" or "rotorleft" or "rotorback" or "rotorflight" or "rotorreturn" or "rotorcharge")
            {
                Time.captureDeltaTime=1f/60f;
                if(pose is "rotorleft" or "rotorback")
                {
                    action=OperatorAction.ToggleView;
                    yield return null;
                    action=0;
                    yield return new WaitForSeconds(.38f);
                    if(pose=="rotorleft")
                    {
                        action=OperatorAction.SwapShoulder;
                        yield return null;
                        action=0;
                        yield return new WaitForSeconds(.29f);
                    }
                    if(!OperatorCamera.IsThirdPerson||OperatorCamera.LeftShoulder!=(pose=="rotorleft"))
                        throw new InvalidOperationException("Missing R8 shoulder");
                }
                var kit=player.Kit;
                for(int i=0;i<3 && kit.Selected!=PodMode.Rotor;i++)
                {
                    action=OperatorAction.CycleGear;
                    yield return null;
                    action=0;
                    yield return null;
                }
                if(kit.Selected!=PodMode.Rotor)throw new InvalidOperationException("Missing rotor");
                action=OperatorAction.Throw;
                yield return null;
                action=0;
                bool launch=pose is "rotorflight" or "rotorreturn" or "rotorcharge";
                while(kit.Busy && kit.Age<(launch?.428f:.166f))yield return null;
                if(!kit.Busy || kit.RotorFlying!=launch)throw new InvalidOperationException("Wrong rotor beat");
                if(pose is "rotorreturn" or "rotorcharge")
                {
                    action=OperatorAction.Throw;
                    yield return null;
                    action=0;
                    if(!kit.RotorReturning)throw new InvalidOperationException("Missed recall");
                    if(pose=="rotorcharge")
                    {
                        while(kit.RotorFlying || kit.Busy)yield return null;
                        if(kit.RotorRecovery<=0f)throw new InvalidOperationException("No return");
                    }
                }
                Debug.Log($"VIEW_R8 t={kit.Age:F3} shoulder={OperatorCamera.IsThirdPerson} left={OperatorCamera.LeftShoulder} flying={kit.RotorFlying} recall={kit.RotorReturning} charge={kit.RotorRecovery:F2}");
            }
            else if(pose=="third" || pose=="left")
            {
                action=OperatorAction.ToggleView;
                yield return null;
                action=0;
                yield return new WaitForSeconds(.38f);
                if(!OperatorCamera.IsThirdPerson)throw new InvalidOperationException("Shoulder unavailable");
                if(pose=="left")
                {
                    action=OperatorAction.SwapShoulder;
                    yield return null;
                    action=0;
                    yield return new WaitForSeconds(.29f);
                    if(!OperatorCamera.IsThirdPerson || !OperatorCamera.LeftShoulder)
                        throw new InvalidOperationException("Left shoulder unavailable");
                }
            }
            else if(pose=="cinder"||pose=="bite")
            {
                var hunter=RuntimeCinderProbe.Isolate(player,out var lane);
                float limit=Time.time+6;
                if(pose=="bite")player.ReturnToFloor(player.transform.position+Vector3.up*.03f,player.Yaw,29);
                while(hunter.CinderProgress<.82f && Time.time<limit)yield return null;
                if(!hunter.CinderThreat)throw new InvalidOperationException("No approach");
                Time.timeScale=0;
                if(pose=="cinder")
                {
                    var camera=new GameObject("Cinder lens").AddComponent<Camera>();
                    camera.CopyFrom(player.PlayerCamera);
                    camera.gameObject.AddComponent<StationLens>().Exterior=true;
                    camera.cullingMask&=~((1<<PrismRig.Layer)|(1<<OperatorBody.Layer));
                    camera.aspect=Screen.width/(float)Screen.height;
                    camera.fieldOfView=Camera.HorizontalToVerticalFieldOfView(47,camera.aspect);
                    Vector3 center=hunter.BodyPoint+lane*.07f;
                    Vector3 eye=center+Quaternion.Euler(0,-34,0)*lane*2.34f+Vector3.up*.59f;
                    camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(center-eye));
                    camera.enabled=true;
                    HUDController.Instance.GetComponentInChildren<UIDocument>().rootVisualElement.style.opacity=0;
                    ReviewRenderBudget.Only=camera;
                }
                yield return null;
                Debug.Log($"VIEW_BITE eyes={hunter.EyeCluster} progress={hunter.CinderProgress:F3}");
            }
            else if(pose=="deployed")
            {
                player.ReturnToFloor(player.transform.position+Vector3.up*.02f,player.Yaw,24f);
                yield return null;
                action=OperatorAction.Deploy;
                yield return null;
                action=0;
                yield return new WaitForSeconds(.39f);
                if(!player.Projector.Active)throw new InvalidOperationException("No deployment");
                Debug.Log($"VIEW_PROJECTOR {player.Projector.Outlet} {player.Projector.Strikes}");
            }
            else if(pose=="defeat")
            {
                player.ClearDeploymentProtectionForTest();
                player.ApplyDamage(new DamageInfo(500,player.transform.position,Vector3.up,gameObject));
                yield return null;
                if(!MissionDirector.IsGameOver || MissionDirector.Instance.Victory)throw new InvalidOperationException("No defeat");
                menu.VerifyResults();
                yield return new WaitForSecondsRealtime(.28f);
            }
            else if(pose is "pause" or "hammerpause")
            {
                if(pose=="hammerpause")
                {
                    action=OperatorAction.Maul;
                    yield return null;
                    action=0;
                    yield return new WaitForSecondsRealtime(.9f);
                    if(!player.Kit.Maul.Equipped)throw new InvalidOperationException("D8 not equipped");
                }
                ProductMenuController.SetPaused(true);
                yield return new WaitForSecondsRealtime(.28f);
            }
            else if(pose=="magnet")
            {
                action=OperatorAction.Magnetic;
                yield return null;
                action=0;
                yield return new WaitForSeconds(.73f);
                action=OperatorAction.Fire;
                yield return new WaitForSeconds(.69f);
            }
            else if(pose=="contested")
            {
                var round=MissionDirector.Instance;
                var zone=round.CaptureCenter;
                player.ReturnToFloor(zone+new Vector3(0,.1f,-2.5f),0,20);
                for(int frame=0;frame<330 && !round.Contested;frame++)yield return null;
                if(!round.Contested)throw new InvalidOperationException("No contender");
                Debug.Log($"VIEW_CONTEST level={round.ActiveArea} seconds={round.Duration:F3} held={round.Capture:F3}");
            }
            else if(pose=="control")
            {
                var zone=MissionDirector.Instance.CaptureCenter;
                player.ReturnToFloor(zone+new Vector3(0,.1f,-2.1f),0,24);
                yield return new WaitForSeconds(3.05f);
            }
            else if(pose!="hud")throw new InvalidOperationException("Unknown gameplay pose");
        }
        ReviewRenderBudget.Request();
        yield return new WaitForEndOfFrame();
        if(pose is "rotorreturn" or "rotorflight" or "rotorcharge")
        {
            var state=HUDController.Instance.RotorLabelForProbe;
            string expected=pose=="rotorreturn"?"回程":pose=="rotorflight"?"去程":"充能";
            if(!state.EndsWith(expected,StringComparison.Ordinal))throw new InvalidOperationException("Late rotor status "+state);
            Debug.Log($"VIEW_ROTORHUD frame={Time.frameCount} state={state}");
        }
        var snapshot=ReviewRenderBudget.Read(out var signal,out var method);
        try
        {
            if(!signal.Useful)throw new InvalidOperationException("Flat pose "+signal);
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            {
                var data=snapshot.EncodeToPNG();
                file.Write(data,0,data.Length);
            }
            Debug.Log($"VIEW_READY path={path} source={method} range={signal} pixels={snapshot.width}x{snapshot.height}");
        }
        finally {Destroy(snapshot);}
    }
}
#endif
