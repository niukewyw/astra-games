#if TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// A temporary contact target exercises the regular interaction and wrist
// animation path on any deployed map. It exists only in this diagnostic.
[DefaultExecutionOrder(-500)]
public sealed class RuntimeWristProbe : MonoBehaviour,IInteractable
{
    private int links;
    InteractionHint IInteractable.Prompt=>InteractionHint.Use("测试腕部接口");
    void IInteractable.Interact(PlayerController actor){if(actor==player)links++;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(),"-wristprobe")<0) return;
        var owner=new GameObject("W-8 first person QA");
        DontDestroyOnLoad(owner);
        owner.AddComponent<RuntimeWristProbe>();
    }

    private readonly HashSet<ulong> seen=new HashSet<ulong>();
    private PlayerController player;
    private WeaponSystem gun;
    private OperatorAction input;
    private Vector2 move;
    private float previousDelta;
    private double deadline;
    private int errors, count;
    private string stage="bootstrap", folder;
    private bool finished;
    private PrismWrist Wrist => gun.Rig.Wrist;
    private Vector3 Local(Transform t) => gun.Rig.transform.InverseTransformPoint(t.position);
    private static void Require(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private void Check(bool ok,string reason)
    {
        // Keep the other captures available for visual diagnosis after a
        // non-fatal framing or pose failure. Every failure rejects the run.
        if (ok) return;
        errors++;
        Debug.LogWarning($"WRIST_CHECK_FAIL stage={stage} reason={reason}");
    }

    private void Awake()
    {
        deadline=Time.realtimeSinceStartupAsDouble+150;
        previousDelta=Time.captureDeltaTime;
        Time.captureDeltaTime=1f/60f;
        Application.logMessageReceived+=CountError;
    }

    private void CountError(string message,string stack,LogType kind)
    {
        if (kind==LogType.Error || kind==LogType.Exception || kind==LogType.Assert) errors++;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartupAsDouble>deadline) Finish("timed out");
    }

    private void OnDestroy()
    {
        Application.logMessageReceived-=CountError;
        Time.captureDeltaTime=previousDelta;
        if (player) player.ProbeInput=null;
    }

    private void Finish(string failure=null)
    {
        if (finished) return;
        finished=true;
        Application.logMessageReceived-=CountError;
        Time.captureDeltaTime=previousDelta;
        if (player) player.ProbeInput=null;
        if (failure!=null || errors!=0 || count!=16)
        {
            Debug.LogError($"WRISTPROBE_FAIL stage={stage} count={count} errors={errors} reason={failure ?? "pose or capture"}");
            Application.Quit(24);
            return;
        }
        Debug.Log($"WRISTPROBE_PASS count={count} unique={seen.Count} errors=0 path={folder}");
        Application.Quit(0);
    }

    private IEnumerator Start()
    {
        // Observe exceptions from all nested steps, including PNG decoding.
        var steps=new Stack<IEnumerator>();
        steps.Push(Run());
        while (!finished && steps.Count>0)
        {
            object next=null;
            try
            {
                var cursor=steps.Peek();
                if (!cursor.MoveNext()) { steps.Pop(); continue; }
                next=cursor.Current;
                if (next is IEnumerator child) { steps.Push(child); continue; }
            }
            catch (Exception error) { Finish(error.ToString()); }
            if (!finished) yield return next;
        }
        if (!finished) Finish();
    }

    private IEnumerator Tap(OperatorAction key)
    {
        var held=input;
        input|=key;
        yield return null;
        input=held;
    }

    private IEnumerator Pulse(bool aiming,bool reloading)
    {
        string weapon=gun.CurrentSlot==0 ? "P7" : "B9";
        stage=weapon+" pulse";
        int before=gun.PulseCount;
        Require(gun.PulseCooldownRemaining==0f && gun.Aiming==aiming && gun.Reloading==reloading,
            "unexpected state before Q");
        yield return Tap(OperatorAction.Pulse);
        Require(gun.PulseCount==before+1 && gun.PulseCooldownRemaining>7.9f,"Q not accepted");
        while (gun.PulseVisualAge<.112f) yield return null;
        yield return Capture(weapon+"-pulse");
        Check(Wrist.Opening>.54f && Wrist.Extension>.0029f && Wrist.Cells==0 && !Wrist.Linking,"pulse extension");
        Check(gun.Aiming==aiming && gun.Reloading==reloading && (!aiming || gun.Rig.SightAligned),"Q changed weapon posture");
        float age=gun.PulseVisualAge;
        yield return Tap(OperatorAction.Pulse);
        Check(gun.PulseCount==before+1 && gun.PulseVisualAge>age,"cooldown restarted the mechanism");
        while (gun.PulseVisualAge<.388f) yield return null;
        yield return Capture(weapon+"-vent");
        Check(Wrist.Opening>.54f && Wrist.Extension<.0001f && Wrist.Cells==0,"vent stroke");
        Check(gun.Aiming==aiming && gun.Reloading==reloading,"vent changed weapon posture");
    }

    private IEnumerator Shot(string weapon)
    {
        stage=weapon+" fire";
        int before=gun.Shots;
        yield return Tap(OperatorAction.Fire);
        Require(gun.Shots==before+1 && gun.MagazineAmmo==gun.MagazineSize-1,"shot rejected");
        yield return Capture(weapon+"-fire");
        Vector3 muzzle=gun.Rig.Optics.WorldToViewportPoint(gun.Rig.Muzzle.position);
        Check(muzzle.z>gun.Rig.Optics.nearClipPlane && muzzle.x>0 && muzzle.x<1 && muzzle.y>0 && muzzle.y<1,
            "muzzle off screen");
        var fx=CombatEffects.Instance;
        Require(fx,"missing effects");
        for (int frame=0;frame<3;frame++)
        {
            if (frame!=0) { yield return null; yield return new WaitForEndOfFrame(); }
            bool ok=fx.CheckBoresForProbe(gun.Rig,gun.Profile.Heavy,out int flashes,out int traces,out float gap);
            Check(ok && flashes==(gun.Profile.Heavy ? 14 : 9) && traces==(gun.Profile.Heavy ? 6 : 1),"flash or trace detached");
            Debug.Log($"WRIST_SHOT weapon={weapon} muzzle={gun.Rig.Optics.WorldToViewportPoint(gun.Rig.Muzzle.position):F4} shotAge={Time.time-gun.LastFireTime:F4} flashes={flashes} traces={traces} maxGapPixels={gap:F6}");
        }
    }

    private IEnumerator Reload(bool heavy)
    {
        string weapon=heavy ? "B9" : "P7";
        stage=weapon+" reload";
        var seat=Local(gun.Rig.Magazine);
        int reserve=gun.ReserveAmmo;
        yield return Tap(OperatorAction.Reload);
        Require(gun.Reloading,"reload did not start");
        if (heavy) yield return Pulse(false,true);
        while (gun.Reloading && gun.ReloadProgress<.305f) yield return null;
        Require(gun.Reloading && gun.ReloadProgress<.33f,"missed magazine grip");
        yield return Capture(weapon+(heavy ? "-drum" : "-grip"));
        if (!heavy) VerifySleeve();
        while (gun.Reloading && gun.ReloadProgress<.5f) yield return null;
        if (!heavy) yield return Capture("P7-out",false);
        else yield return new WaitForEndOfFrame();
        float drop=seat.y-Local(gun.Rig.Magazine).y;
        Check(drop>.25f,"failed to withdraw magazine");
        while (gun.Reloading) yield return null;
        yield return new WaitForEndOfFrame();
        float returnError=Vector3.Distance(seat,Local(gun.Rig.Magazine));
        Check(returnError<.001f && gun.MagazineAmmo==gun.MagazineSize && gun.ReserveAmmo==reserve-1
            && gun.Rig.AmmoDisplay==gun.MagazineSize,"magazine not seated or ammunition mismatch");
        Check(Wrist.Opening<.001f && Wrist.Extension<.0001f,"wrist did not settle");
        Debug.Log($"WRIST_RELOAD weapon={weapon} drop={drop:F4} seatError={returnError:F6} remaining={gun.ReserveAmmo}");
    }

    private void VerifySleeve()
    {
        // HUD elements can hide a truncated sleeve in screenshots. Test the
        // actual skinned textile cap independently of every overlay.
        var skin=Array.Find(gun.Rig.GetComponentsInChildren<SkinnedMeshRenderer>(),
            s=>s.name=="SupportHand_Mesh");
        Require(skin,"missing support skin");
        var bones=skin.bones;
        var wrist=Array.Find(bones,t=>t && t.name=="L_Hand");
        var elbow=Array.Find(bones,t=>t && t.name=="L_Forearm");
        Require(wrist && elbow,"missing elbow frame");
        var axis=(elbow.position-wrist.position).normalized;
        Mesh baked=new Mesh();
        try
        {
            skin.BakeMesh(baked,false);
            var vertices=baked.vertices;
            for (int i=0;i<vertices.Length;i++) vertices[i]=skin.transform.TransformPoint(vertices[i]);
            float length=0f;
            foreach (var p in vertices) length=Mathf.Max(length,Vector3.Dot(p-wrist.position,axis));
            int edge=0;
            float maxY=float.NegativeInfinity;
            foreach (var p in vertices)
            {
                if (Vector3.Dot(p-wrist.position,axis)<length-.016f) continue;
                var v=gun.Rig.Optics.WorldToViewportPoint(p);
                if (v.z<=gun.Rig.Optics.nearClipPlane) continue;
                edge++;
                maxY=Mathf.Max(maxY,v.y);
            }
            Check(length>.51f && length<.55f && edge>=10 && maxY<0f,"visible support sleeve end");
            Debug.Log($"WRIST_SLEEVE length={length:F5} edgeVertices={edge} highestViewportY={maxY:F5}");
        }
        finally { Destroy(baked); }
    }

    private IEnumerator Run()
    {
        Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"graphical player required");
        var args=Environment.GetCommandLineArgs();
        int key=Array.IndexOf(args,"-wristprobe");
        string name=key+1<args.Length && !args[key+1].StartsWith("-",StringComparison.Ordinal)
            ? args[key+1] : "WristReview";
        Require(System.Text.RegularExpressions.Regex.IsMatch(name,@"\A[a-zA-Z0-9_-]{1,48}\z"),"invalid run label");
        folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Evidence","Reviews",name));
        Directory.CreateDirectory(folder);
        while (!PlayerController.Instance) yield return null;
        Require(MissionSession.IsAutomated,"isolated deployment required");
        player=PlayerController.Instance;
        player.ProbeInput=()=>new OperatorInput(move,Vector2.zero,input);
        player.SetProbeProtection(120f);
        gun=FindAnyObjectByType<WeaponSystem>();
        Require(gun && gun.CurrentSlot==0 && gun.Rig && Wrist,"missing P7 or W-8");
        yield return new WaitForSeconds(.66f);
        Debug.Log($"WRIST_SETUP {Screen.width}x{Screen.height} captureDelta={Time.captureDeltaTime:F6} build={Application.buildGUID} protection=True");
        yield return Tap(OperatorAction.Interact);
        yield return Capture("P7-hip");
        Check(gun.DeviceVisualAge>1f && !Wrist.Linking && Wrist.Cells==8 && Wrist.Opening==0,"idle or unfocused interaction");
        input=OperatorAction.Aim;
        yield return new WaitForSeconds(.27f);
        yield return Capture("P7-ads");
        Check(gun.Aiming && gun.Rig.SightAligned,"P7 sight");
        yield return Pulse(true,false);
        input=OperatorAction.None;
        yield return new WaitForSeconds(.57f);
        yield return Shot("P7");
        yield return new WaitForSeconds(.17f);
        yield return Reload(false);

        stage="contact fixture";
        transform.position=player.PlayerCamera.transform.TransformPoint(new Vector3(0,0,.64f));
        var target=gameObject.AddComponent<BoxCollider>();
        target.size=Vector3.one*.18f;
        Physics.SyncTransforms();
        yield return Tap(OperatorAction.Interact);
        Require(links==1 && gun.DeviceVisualAge<.04f,"contact did not accept interact");
        target.enabled=false;
        yield return new WaitForSeconds(.117f);
        yield return Capture("P7-device");
        Check(Wrist.Linking && Wrist.Opening>.20f && Wrist.Extension>.0012f,"interaction handshake");
        yield return new WaitForSeconds(.7f);

        stage="heavy draw";
        yield return Tap(OperatorAction.ChangeWeapon);
        yield return new WaitForSeconds(.38f);
        Require(gun.CurrentSlot==1 && !gun.Drawing && Wrist,"B9 not equipped");
        var pump=Array.Find(gun.Rig.GetComponentsInChildren<Transform>(),t=>t.name=="Pump");
        Require(pump,"no pump");
        var pumpHome=Local(pump);
        yield return Capture("B9-hip");
        Check(!Wrist.Linking && Wrist.Opening==0 && Wrist.Cells==8-Mathf.CeilToInt(gun.PulseCooldownRemaining),
            "switch lost wrist state");
        input=OperatorAction.Aim;
        yield return new WaitForSeconds(.28f);
        yield return Capture("B9-ads");
        Check(gun.Aiming && gun.Rig.SightAligned,"B9 sight");
        input=OperatorAction.None;
        yield return new WaitForSeconds(.3f);
        while (gun.PulseCooldownRemaining>0) yield return null;
        yield return Shot("B9");
        while (Time.time-gun.LastFireTime<.259f) yield return null;
        yield return Capture("B9-pump");
        float stroke=pumpHome.z-Local(pump).z;
        Check(Mathf.Abs(stroke-.044f)<.001f,"pump stroke");
        Debug.Log($"WRIST_PUMP stroke={stroke:F6}");
        yield return Reload(true);
        stage="sprint";
        while (gun.PulseCooldownRemaining>0) yield return null;
        input=OperatorAction.Sprint;
        move=Vector2.up;
        yield return new WaitForSeconds(.33f);
        Require(player.IsSprinting,"sprint rejected");
        yield return Tap(OperatorAction.Pulse);
        Require(gun.PulseCount==3 && player.IsSprinting,"Q during sprint");
        while (gun.PulseVisualAge<.11f) yield return null;
        yield return Capture("B9-sprint");
        Check(Wrist.Opening>.54f && Wrist.Extension>.0029f && player.IsSprinting,"sprint extension");
        input=OperatorAction.None;
        move=Vector2.zero;
        while (gun.PulseCooldownRemaining>0) yield return null;
        // Fourth trigger validates the unmodified hip input without adding a
        // seventeenth image. All four releases wait for the actual cooldown.
        yield return Tap(OperatorAction.Pulse);
        Require(gun.PulseCount==4 && !player.IsSprinting && !gun.Reloading && !gun.Aiming,"normal Q");
        while (gun.PulseVisualAge<.11f) yield return null;
        yield return new WaitForEndOfFrame();
        Check(Wrist.Opening>.54f && Wrist.Extension>.0029f,"normal extension");
        yield return new WaitForSeconds(.85f);
        Check(Wrist.Opening==0 && Wrist.Extension==0,"normal release");
        Debug.Log($"WRIST_ACTIONS pulses={gun.PulseCount} shots={gun.Shots} contacts={links} reloaded={gun.RoundsIn(0)}/{gun.RoundsIn(1)}");
    }

    private IEnumerator Capture(string label,bool visible=true)
    {
        stage=$"{count+1:D2}-{label}";
        yield return new WaitForEndOfFrame();
        var shot=ScreenCapture.CaptureScreenshotAsTexture();
        Texture2D disk=null;
        try
        {
            Require(shot && shot.width==Screen.width && shot.height==Screen.height,"backbuffer capture failed");
            string path=Path.Combine(folder,stage+".png");
            var encoded=shot.EncodeToPNG();
            File.WriteAllBytes(path,encoded);
            byte[] data=File.ReadAllBytes(path);
            Require(data.Length>1024 && data.Length==encoded.Length && data[0]==137 && data[1]==80 &&
                data[2]==78 && data[3]==71,"PNG missing or malformed");
            for (int n=0;n<data.Length;n++)
                if (data[n]!=encoded[n]) throw new IOException("PNG readback mismatch");
            disk=new Texture2D(2,2,TextureFormat.RGBA32,false);
            Require(ImageConversion.LoadImage(disk,data,false) && disk.width==shot.width && disk.height==shot.height,
                "PNG failed decode or dimensions changed");
            int min=255,max=0;
            ulong stamp=14695981039346656037UL;
            for (int y=1;y<36;y++)
            for (int x=1;x<64;x++)
            {
                Color32 p=disk.GetPixel(x*disk.width/64,y*disk.height/36);
                int light=(54*p.r+183*p.g+19*p.b)>>8;
                min=Math.Min(min,light);
                max=Math.Max(max,light);
                stamp=unchecked((stamp^(uint)light)*1099511628211UL);
            }
            Check(max-min>24 && seen.Add(stamp),"duplicate or uniform screenshot");

            // Use the real center icon, not just the forearm pivot. Check that
            // the rendered image contains a legible, high-contrast sample near
            // it. Magazine extraction intentionally moves the wrist offscreen.
            var camera=gun.Rig.Optics;
            string symbol=Wrist.Linking ? "Link_Mesh" : "Wave_Mesh";
            var icon=Array.Find(Wrist.GetComponentsInChildren<MeshRenderer>(),r=>r.name==symbol);
            Require(icon,"missing "+symbol);
            var center=camera.WorldToViewportPoint(icon.bounds.center);
            var edge=camera.WorldToViewportPoint(icon.bounds.center+camera.transform.right*.018f);
            int radius=Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(edge.x-center.x)*disk.width),3,disk.height/6);
            int cx=Mathf.RoundToInt(center.x*disk.width),cy=Mathf.RoundToInt(center.y*disk.height);
            int lo=255,hi=0,ink=0,samples=0;
            for (int y=Math.Max(0,cy-radius);y<=Math.Min(disk.height-1,cy+radius);y++)
            for (int x=Math.Max(0,cx-radius);x<=Math.Min(disk.width-1,cx+radius);x++)
            {
                Color32 p=disk.GetPixel(x,y);
                int light=(54*p.r+183*p.g+19*p.b)>>8;
                lo=Math.Min(lo,light);
                hi=Math.Max(hi,light);
                if ((p.b>145 && p.g>110 && p.b>p.r+35) || (p.r>155 && p.g>90 && p.r>p.b+35)
                    || (p.r>190 && p.g>190 && p.b>190)) ink++;
                samples++;
            }
            if (visible)
            {
                Check(icon.enabled && !icon.forceRenderingOff && icon.isVisible &&
                    center.z>camera.nearClipPlane && center.z<camera.farClipPlane &&
                    center.x>0 && center.x<1 && center.y>0 && center.y<1,"icon off screen");
                Check(hi-lo>42 && ink>=Math.Max(3,samples/900),"insufficient local symbol contrast");
            }
            Debug.Log($"WRIST_CAPTURE name={stage} bytes={data.Length} verified=True stamp={stamp:X16} icon={symbol} viewport={center:F4} ink={ink}/{samples} luma={lo}..{hi} open={Wrist.Opening:F3} liftMM={Wrist.Extension*1000:F3} cells={Wrist.Cells} aim={gun.Rig.AimAmount:F3} reload={gun.ReloadProgress:F3} pulseAge={gun.PulseVisualAge:F4}");
            count++;
        }
        finally
        {
            if (shot) Destroy(shot);
            if (disk) Destroy(disk);
        }
    }
}
#endif
