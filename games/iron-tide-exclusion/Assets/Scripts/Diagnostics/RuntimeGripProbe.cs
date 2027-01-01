#if TIDE_QA
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// -gripprobe <folder> in an independent graphical QA station run. Captures
// player-camera frames, including the interruption of a live drum replacement.
public sealed class RuntimeGripProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        var args=Environment.GetCommandLineArgs();
        bool inspect=Array.IndexOf(args,"-inhandprobe")>=0;
        string mode=inspect?"-inhandprobe":"-gripprobe";
        int at=Array.IndexOf(args,mode);
        if(at<0) return;
        foreach(string arg in args)
            if(arg!=mode && ProductMenuController.IsDiagnostic(arg)) return;
        var host=new GameObject("Operator grip QA");
        DontDestroyOnLoad(host);
        var probe=host.AddComponent<RuntimeGripProbe>();
        probe.inspectOnly=inspect;
        probe.output=at+1<args.Length?args[at+1]:"";
    }

    private PlayerController player;
    private WeaponSystem gun;
    private string output;
    private float previousStep;
    private int errors, captures, samples;
    private OperatorAction action;
    private bool done,inspectOnly;
    private RuntimeInspectionStudy inspection;
    private double deadline;
    private readonly WaitForEndOfFrame end=new WaitForEndOfFrame();

    private static void Require(bool success,string reason)
    {
        if(!success) throw new InvalidOperationException(reason);
    }

    private void Awake()
    {
        previousStep=Time.captureDeltaTime;
        Time.captureDeltaTime=1f/60f;
        deadline=Time.realtimeSinceStartupAsDouble+100;
        Application.logMessageReceived+=Error;
    }
    private void Error(string text,string stack,LogType type)
    {
        if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert) ++errors;
    }
    private void Update()
    {
        if(!done && Time.realtimeSinceStartupAsDouble>deadline) Finish("timeout");
    }
    private void OnDestroy()
    {
        Application.logMessageReceived-=Error;
        if(player) player.ProbeInput=null;
        Time.captureDeltaTime=previousStep;
    }
    private void Finish(string cause)
    {
        if(done) return;
        done=true;
        Application.logMessageReceived-=Error;
        if(player) player.ProbeInput=null;
        Time.captureDeltaTime=previousStep;
        bool valid=inspectOnly ? inspection!=null && inspection.Passed && gun && captures==gun.SlotCount*3+4 :
            captures==16 && samples==68;
        bool pass=cause==null && errors==0 && valid;
        if(inspectOnly && inspection!=null) samples=inspection.Samples;
        string name=inspectOnly?"INHANDPROBE":"GRIPPROBE";
        string log=$"{name}_{(pass?"PASS":"FAIL")} samples={samples} frames={captures} errors={errors} folder={output}";
        if(pass) Debug.Log(log);
        else Debug.LogError(log+" reason="+cause);
        Application.Quit(pass?0:29);
    }
    private IEnumerator Start()
    {
        var test=Run();
        while(!done)
        {
            object next=null;
            try
            {
                if(!test.MoveNext()) break;
                next=test.Current;
            }
            catch(Exception e) { Finish(e.ToString()); }
            if(!done) yield return next;
        }
        Finish(null);
    }

    private void Capture(string name)
    {
        var image=ScreenCapture.CaptureScreenshotAsTexture();
        Require(image && image.width==Screen.width && image.height==Screen.height,"backbuffer");
        try
        {
            var signal=FrameSignal.Measure(Raw(image),image.width,image.height);
            Require(signal.Useful,"flat frame "+name);
            byte[] bytes=image.EncodeToPNG();
            string file=Path.Combine(output,$"{captures+1:00}-{name}.png");
            File.WriteAllBytes(file,bytes);
            Require(bytes.Length>4096 && new FileInfo(file).Length==bytes.Length,"incomplete image");
            ++captures;
            string prefix=inspectOnly?"INHAND_IMAGE":"GRIP_IMAGE";
            Debug.Log($"{prefix} key={name} stamp={signal.Signature:x16} bytes={bytes.Length} range={signal}");
        }
        finally { Destroy(image); }
    }
    private static byte[] Raw(Texture2D image)
    {
        if(image.format==TextureFormat.RGBA32) return image.GetRawTextureData();
        var source=image.GetPixels32();
        var rgba=new byte[source.Length*4];
        for(int i=0;i<source.Length;i++)
        {
            rgba[4*i]=source[i].r;
            rgba[4*i+1]=source[i].g;
            rgba[4*i+2]=source[i].b;
            rgba[4*i+3]=source[i].a;
        }
        return rgba;
    }

    private void Visible(PrismRig expected)
    {
        Require(expected && expected.gameObject.activeInHierarchy && gun.PresentedRig==expected &&
            gun.GetComponentsInChildren<PrismRig>().Length==1,"visible rig ownership");
        Require(expected.LeftHand && expected.RightHand && expected.LeftForearm && expected.RightForearm,"missing hands");
    }
    private static Vector3 Grip(PrismRig rig,Transform node) => rig.transform.InverseTransformPoint(node.position);

    private IEnumerator Run()
    {
        Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"graphics required");
        Require(System.Text.RegularExpressions.Regex.IsMatch(output,@"\A[a-zA-Z0-9_][a-zA-Z0-9_-]{0,47}\z"),"folder name");
        output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Evidence","Reviews",output));
        if(Directory.Exists(output) && Directory.GetFileSystemEntries(output).Length>0)
            output+="-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(output);
        while(!PlayerController.Instance) yield return null;
        player=PlayerController.Instance;
        gun=FindAnyObjectByType<WeaponSystem>();
        Require(gun && gun.CurrentSlot==0 && MissionSession.IsAutomated,"isolated deployment only");
        player.SetProbeProtection(100);
        player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,action);
        if(inspectOnly)
        {
            inspection=new RuntimeInspectionStudy();
            var runner=inspection.Run(player,gun,next=>action=next,Capture);
            while(runner.MoveNext()) yield return runner.Current;
            yield break;
        }
        action=OperatorAction.Aim;
        yield return new WaitForSeconds(.63f);
        yield return end;
        Require(gun.Aiming && gun.Rig.SightAligned && gun.Rig.AimAmount>.99f,"initial ADS");
        string[] labels={"ads","drum","empty","return"};
        Vector3 lockedBolt=default;
        Transform bolt=null;
        for(int cycle=0;cycle<4;cycle++)
        {
            if(cycle==1 || cycle==2)
            {
                var active=gun.Rig;
                if(cycle==2)
                {
                    gun.PrepareForProbe(0,1,gun.ReserveIn(0),gun.RoundsIn(1),gun.ReserveIn(1));
                    bolt=Array.Find(active.GetComponentsInChildren<Transform>(true),n=>n.name=="Bolt");
                    Require(bolt,"bolt missing");
                    lockedBolt=Grip(active,bolt);
                }
                int shots=gun.Shots;
                action=OperatorAction.Fire;
                yield return null;
                action=OperatorAction.None;
                yield return new WaitForSeconds(.16f);
                Require(gun.Shots==shots+1,"shot before switch");
                if(cycle==1)
                {
                    action=OperatorAction.Reload;
                    yield return null;
                    action=OperatorAction.None;
                    Require(gun.Reloading,"no reload");
                    while(gun.ReloadProgress<.364f) yield return null;
                }
                yield return end;
                if(cycle==2)
                {
                    Require(gun.MagazineAmmo==0 && (Grip(active,bolt)-lockedBolt).z<-.033f,"spent bolt");
                    lockedBolt=Grip(active,bolt);
                }
            }
            var old=gun.Rig;
            int slot=gun.CurrentSlot;
            int rounds=gun.MagazineAmmo, reserve=gun.ReserveAmmo, before=gun.Shots;
            var held=Grip(old,old.LeftHand);
            var mag=Grip(old,old.Magazine);
            var wrist=old.LeftHand.localRotation;
            var from=old.transform.localPosition;
            var view=player.PlayerCamera;
            float lastWorld=view.fieldOfView, lastOptic=old.Optics.fieldOfView;
            float maxStep=0,start=0,maxDrift=0;
            int exchange=-1;
            string tag=labels[cycle];
            Capture(tag+"-start");
            // Cover both direct shortcuts and wraparound in four captures per transition.
            action=cycle==1 ? OperatorAction.Primary : cycle==2 && gun.SlotCount==3 ?
                OperatorAction.Magnetic : OperatorAction.ChangeWeapon;
            int destination=cycle==0 ? 1 : cycle==2 ? gun.SlotCount-1 : 0;
            for(int i=0;i<=16;i++)
            {
                yield return null;
                yield return end;
                if(i==0) start=Time.time;
                Require(Mathf.Abs(Time.time-start-i/60f)<.0003f,"sample cadence");
                Require(gun.CurrentSlot==destination && !gun.Reloading && gun.Shots==before,"fire or reload leaked");
                Require(gun.RoundsIn(slot)==rounds && gun.ReserveIn(slot)==reserve,"spent resources");
                Require(i>=15 || gun.Drawing,"draw too short");
                Require(i<16 || !gun.Drawing,"draw too long");
                if(i<6)
                {
                    Visible(old);
                    Require(gun.LoweringWeapon,"lost old grip");
                    maxDrift=Mathf.Max(maxDrift,Vector3.Distance(held,Grip(old,old.LeftHand)),Vector3.Distance(mag,Grip(old,old.Magazine)));
                    Require(maxDrift<.0001f && Quaternion.Angle(wrist,old.LeftHand.localRotation)<.1f,"interrupted grip reset");
                    if(i==0) Require(Vector3.Distance(from,old.transform.localPosition)<.0001f,"first-frame displacement");
                    if(i==4) Require(old.transform.localPosition.y<from.y-.09f,"no withdrawal");
                }
                else
                {
                    if(exchange<0) exchange=i;
                    Visible(gun.Rig);
                    Require(!gun.LoweringWeapon && !old.gameObject.activeSelf,"double grip");
                }
                float world=view.fieldOfView,optical=old.Optics.fieldOfView;
                maxStep=Mathf.Max(maxStep,Mathf.Abs(lastWorld-world),Mathf.Abs(lastOptic-optical));
                Require(world>=lastWorld-.01f && optical>=lastOptic-.01f && maxStep<5.5f,"lens discontinuity");
                if(i==0) Require(maxStep<.01f,"first-frame FOV jump");
                lastWorld=world;
                lastOptic=optical;
                if(i==3 || i==9 || i==16) Capture(tag+"-"+(i==3?"out":i==9?"in":"ready"));
                if(i<14 && i>0) Require(!gun.TryFireForTest(),"bypassed draw lock");
                // Repeated switch and fire during the lock must both be refused.
                action=i<12 ? OperatorAction.ChangeWeapon|OperatorAction.Fire : OperatorAction.None;
                ++samples;
            }
            Require(Mathf.Abs(lastWorld-PlayerController.BaseFov)<.01f && Mathf.Abs(lastOptic-78)<.01f,"lens not restored");
            Require(gun.Rig.AmmoDisplay==gun.MagazineAmmo,"new readout");
            Debug.Log($"GRIP_CHANGE test={tag} old={slot} new={gun.CurrentSlot} handoverFrame={exchange} driftMm={maxDrift*1000:F4} maxFovDelta={maxStep:F3} locked=True");
        }
        Require(gun.CurrentSlot==0 && gun.MagazineAmmo==0 && Vector3.Distance(lockedBolt,Grip(gun.Rig,bolt))<.0001f,"lost empty state");
        // A restore may arrive before the next model owns the image.
        gun.SwitchForTest();
        yield return null;
        yield return end;
        Require(gun.LoweringWeapon && gun.CurrentSlot==1,"early restore setup");
        gun.PrepareForProbe(0,11,40,3,16,3.75f);
        Visible(gun.Rig);
        Require(!gun.Drawing && !gun.LoweringWeapon && gun.MagazineAmmo==11 && gun.Rig.AmmoDisplay==11 &&
            Mathf.Abs(gun.PulseCooldownRemaining-3.75f)<.01f,"early restore");
        gun.SwitchForTest();
        yield return new WaitForSeconds(.144f);
        Require(gun.Drawing && !gun.LoweringWeapon && gun.Profile.Heavy,"late restore setup");
        gun.PrepareForProbe(1,10,20,4,13);
        Visible(gun.Rig);
        Require(!gun.Drawing && gun.CurrentSlot==1 && gun.MagazineAmmo==4 && gun.Rig.AmmoDisplay==4,"late restore");
        Debug.Log("GRIP_RESTORE early=True late=True empty=True");
    }
}
#endif
