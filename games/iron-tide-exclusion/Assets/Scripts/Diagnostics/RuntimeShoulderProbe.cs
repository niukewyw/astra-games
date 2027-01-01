#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// -batchmode -nographics -shoulderprobe. Uses the live controller, world
// colliders, viewmodel bones and authoring data. Never creates a render target.
[DefaultExecutionOrder(200)]
public sealed class RuntimeShoulderProbe : MonoBehaviour,IDamageable,IInteractable
{
    private static readonly Vector3 Deck=new Vector3(165f,0,155f);
    private PlayerController player;
    private WeaponSystem gun;
    private OperatorBody suit;
    private OperatorAction keys;
    private Camera eye,optics,shoulder;
    private Transform fixtures;
    private GameSettings original;
    private int cases,errors,contacts,uses;
    private float previousDelta;
    private string stage="bind";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-shoulderprobe")>=0)
            new GameObject("Shoulder view target").AddComponent<RuntimeShoulderProbe>();
    }

    bool IDamageable.ApplyDamage(DamageInfo hit)
    {
        if(!player || hit.Source!=player.gameObject || hit.Amount<=0)return false;
        ++contacts;
        return true;
    }

    InteractionHint IInteractable.Prompt=>InteractionHint.Use("测试交互");
    void IInteractable.Interact(PlayerController actor){if(actor==player)++uses;}

    private void OnEnable()
    {
        previousDelta=Time.captureDeltaTime;
        Time.captureDeltaTime=1f/60f;
        Application.logMessageReceived+=Observe;
    }
    private void Observe(string message,string trace,LogType type)
    {
        if(type is LogType.Error or LogType.Exception or LogType.Assert)++errors;
    }

    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        if(original!=null)GameSettings.Current=original;
        if(player)player.ProbeInput=null;
        Time.captureDeltaTime=previousDelta;
    }

    private IEnumerator Start()
    {
        double deadline=Time.realtimeSinceStartupAsDouble+65;
        var run=Exercise();
        string cause=null;
        while(true)
        {
            if(errors!=0 || MissionDirector.IsGameOver || Time.realtimeSinceStartupAsDouble>deadline)
            {
                cause="runtime error, early exit or timeout";
                break;
            }
            try {if(!run.MoveNext())break;}
            catch(Exception ex){cause=ex.ToString();break;}
            yield return null;
        }
        if(ProductMenuController.IsPaused)ProductMenuController.SetPaused(false);
        enabled=false;
        bool pass=cause==null && cases==15 && errors==0;
        string report=$"stage={stage} cases={cases} errors={errors} shots={gun?.Shots} contacts={contacts} uses={uses} slots={gun?.SlotCount}";
        if(pass)Debug.Log("SHOULDERPROBE_PASS "+report);
        else Debug.LogError($"SHOULDERPROBE_FAIL {report} {cause}");
        Application.Quit(pass?0:32);
    }

    private static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException(reason);
    }
    private void Passed(string data)
    {
        ++cases;
        Debug.Log($"SHOULDERPROBE_CASE stage={stage} {data}");
    }

    private GameObject Cover(Vector3 centre,Vector3 size)
    {
        var block=new GameObject("Fixture"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        block.transform.SetParent(fixtures,false);
        block.transform.position=Deck+centre;
        block.AddComponent<BoxCollider>().size=size;
        Physics.SyncTransforms();
        return block;
    }

    private static Transform Child(Transform root,string key)
    {
        var node=Array.Find(root.GetComponentsInChildren<Transform>(true),part=>part.name==key);
        Check(node,"missing "+key);
        return node;
    }

    private void View(bool third)
    {
        Check(OperatorCamera.IsThirdPerson==third && OperatorCamera.Display(player)==(third?shoulder:eye),
            "active lens mismatch");
        Check(eye.isActiveAndEnabled!=third && optics.isActiveAndEnabled!=third &&
            (!shoulder || shoulder.isActiveAndEnabled==third),"competing renderers");
        Check(player.GetComponentsInChildren<AudioListener>(true).Length==1,"duplicate listener");
        var lamp=player.transform.Find("Suit bounce");
        if(shoulder || lamp)
        {
            var light=lamp?lamp.GetComponent<Light>():null;
            Check(light && light.isActiveAndEnabled==third && light.cullingMask==(1<<OperatorBody.Layer) &&
                  light.shadows==LightShadows.None && light.renderMode==LightRenderMode.ForceVertex,"suit light isolation");
        }
        if(!third)return;
        Check((shoulder.cullingMask&(1<<PrismRig.Layer))==0 &&
            (shoulder.cullingMask&(1<<OperatorBody.Layer))!=0,"layer isolation");
        var active=gun.PresentedRig;
        var muzzle=OperatorCamera.Socket(active.Muzzle);
        Check(muzzle!=active.Muzzle && muzzle.gameObject.layer==OperatorBody.Layer &&
            muzzle.gameObject.activeInHierarchy,"missing world muzzle");
        var counter=Child(active.transform,"LiveMagazineDisplay");
        var actual=OperatorCamera.Socket(counter);
        Check(actual!=counter && actual.GetComponent<Renderer>().enabled &&
            actual.GetComponent<MeshFilter>().sharedMesh==counter.GetComponent<MeshFilter>().sharedMesh,
            "stale world ammunition plate");
        Check(OperatorCamera.Socket(active.Wrist.transform)!=active.Wrist.transform,"missing wrist device");
    }

    private static bool Visible(Camera lens,Vector3 world)
    {
        var p=lens.WorldToViewportPoint(world);
        return p.z>lens.nearClipPlane && p.x>.008f && p.x<.992f && p.y>.008f && p.y<.992f;
    }
    private float Arm=>Vector3.Distance(eye.transform.position,shoulder.transform.position);
    private float Lateral=>Vector3.Dot(shoulder.transform.position-eye.transform.position,player.transform.right);

    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit || !ProductMenuController.Instance)yield return null;
        player=PlayerController.Instance;
        original=GameSettings.Current;
        GameSettings.Current=original.Clone();
        GameSettings.Current.reducedMotion=false;
        gun=player.Weapon;
        eye=player.PlayerCamera;
        optics=gun.Rig.Optics;
        fixtures=new GameObject("Shoulder test lane").transform;
        Cover(new Vector3(0,-.15f,0),new Vector3(40,.3f,48));
        player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,keys);
        player.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
        player.SetProbeProtection(100);
        while(!player.Grounded || gun.Drawing || ProductMenuController.IsPaused)yield return null;
        Check(MissionSession.IsAutomated && gun.SlotCount==3 && !OperatorCamera.Requested &&
            !OperatorCamera.LeftShoulder,"default or arsenal");
        keys=OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        Check(!OperatorCamera.Requested && !OperatorCamera.LeftShoulder,"first person changed shoulder");
        View(false);
        var eyeOffset=eye.transform.localPosition;
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        yield return null;
        shoulder=OperatorCamera.Display(player);
        suit=player.GetComponent<OperatorBody>();
        Check(shoulder && shoulder!=eye && suit && OperatorCamera.Requested && Lateral>.48f,"shoulder not bound");
        View(true);
        Check(Vector3.Distance(eyeOffset,eye.transform.localPosition)<.003f,"logical eye moved");
        var helmet=Child(suit.transform,"Helmet").GetComponent<Renderer>();
        Check(helmet.shadowCastingMode==ShadowCastingMode.On &&
            Visible(shoulder,helmet.bounds.center+Vector3.up*helmet.bounds.extents.y) &&
            Visible(shoulder,suit.Ankle(0)-Vector3.up*OperatorPose.BootHeight) &&
            Visible(shoulder,suit.Ankle(1)-Vector3.up*OperatorPose.BootHeight),"head or feet cropped");
        float HeelMargin()
        {
            float edge=1f;
            for(int i=0;i<2;i++)
            {
                var heel=suit.Ankle(i)-Vector3.up*OperatorPose.BootHeight-player.transform.forward*.074f;
                edge=Mathf.Min(edge,shoulder.WorldToViewportPoint(heel).y);
            }
            return edge;
        }
        float open=Arm;
        float free=HeelMargin();
        Check(free>=.039f,"open heel margin "+free);
        var shortened=Cover(new Vector3(0,1.4f,-2.18f),new Vector3(3,3,.05f));
        Physics.SyncTransforms();
        yield return null;
        float backed=HeelMargin();
        Check(backed>=.038f && backed<=.071f && Arm<open-.19f,
            $"short boom heel margin {backed:F5} ground={suit.FloorOffset:F4} arm={Arm:F4}");
        shortened.SetActive(false);
        Physics.SyncTransforms();
        for(int i=0;i<12;i++)yield return null;
        Passed($"arm={open:F3} helmet=True feet=2 listeners=1 free={free:F4} wall={backed:F4}");

        stage="sight";
        var target=gameObject.AddComponent<BoxCollider>();
        target.size=Vector3.one*.24f;
        transform.position=shoulder.transform.TransformPoint(Vector3.forward*4.6f);
        Physics.SyncTransforms();
        keys=OperatorAction.Interact;
        yield return null;
        Check(uses==1,"shoulder interaction missed");
        keys=OperatorAction.Aim;
        for(int i=0;i<14;i++)yield return null;
        Check(gun.Aiming && gun.PresentedRig.AimAmount>.99f && Arm<open-.55f,"sight did not close");
        transform.position=shoulder.transform.TransformPoint(Vector3.forward*10f);
        Physics.SyncTransforms();
        var sight=OperatorCamera.SightRay(player,gun.Profile.reach);
        Check(Vector3.Distance(sight.origin,eye.transform.position)<.0001f &&
            ShotTrace.Cast(sight,gun.Profile.reach,out var hit) && hit.collider==target,"reticle convergence");
        keys|=OperatorAction.Fire;
        yield return null;
        keys=OperatorAction.Aim;
        Check(contacts==1 && gun.Shots==1 && gun.Hits==1,"shot missed at reticle");
        Passed($"distance={Arm:F3} contacts={contacts} uses={uses}");
        target.enabled=false;

        stage="reload";
        keys=OperatorAction.Reload;
        yield return null;
        keys=0;
        Check(gun.Reloading,"reload rejected");
        while(gun.ReloadProgress<.31f)yield return null;
        View(true);
        var live=gun.Rig.Magazine;
        var field=OperatorCamera.Socket(live);
        Check(field!=live && Vector3.Distance(live.localPosition,field.localPosition)<.0001f,"magazine drift");
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        yield return null;
        View(false);
        Check(gun.Reloading && helmet.shadowCastingMode==ShadowCastingMode.ShadowsOnly,"reload interruption");
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        while(gun.Reloading)yield return null;
        yield return null;
        View(true);
        Check(gun.MagazineAmmo==gun.MagazineSize && gun.Rig.AmmoDisplay==gun.MagazineSize,"reload count");
        Passed($"ammo={gun.MagazineAmmo} toggles=2");

        stage="low-rail";
        player.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
        for(int i=0;i<8;i++)yield return null;
        var lowBarrier=Cover(new Vector3(0,eye.transform.position.y-Deck.y-.18f,-.55f),new Vector3(3,.17f,.07f));
        Physics.SyncTransforms();
        yield return null;
        View(true);
        float rise=shoulder.transform.position.y-eye.transform.position.y;
        Check(rise>.16f && Arm>1 && Arm<1.5f,"failed to pull over low rail");
        lowBarrier.SetActive(false);
        for(int i=0;i<24;i++)yield return null;
        View(true);
        Check(Arm>open-.08f,"stuck on low rail");
        Passed($"rise={rise:F3} restored={Arm:F3}");

        stage="cover";
        player.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
        var rear=Cover(new Vector3(0,1.25f,-1f),new Vector3(4f,3.4f,.05f));
        yield return null;
        Check(OperatorCamera.IsThirdPerson && Arm>.58f && Arm<.99f,"rear wall collision");
        float pulled=Arm;
        rear.transform.position+=Vector3.forward*.55f;
        Physics.SyncTransforms();
        yield return null;
        View(false);
        Check(OperatorCamera.Requested,"tight cover reset preference");
        rear.SetActive(false);
        for(int i=0;i<6;i++){yield return null;View(false);}
        rear.SetActive(true);
        yield return null;
        View(false);
        rear.SetActive(false);
        for(int i=0;i<27;i++)yield return null;
        View(true);
        Check(Arm>open-.08f,"camera did not recover");
        var barrier=Cover(new Vector3(0,1.5f,.485f),new Vector3(3,3,.035f));
        keys=OperatorAction.Aim;
        for(int i=0;i<16;i++)yield return null;
        var bore=OperatorCamera.Socket(gun.Rig.Muzzle);
        Check(bore.position.z<barrier.transform.position.z-.017f,"barrel crossed wall");
        var line=OperatorCamera.SightRay(player,gun.Profile.reach);
        Check(OperatorCamera.Cast(player,line,gun.Profile.reach,gun.Rig.Muzzle,out var blocked) &&
            blocked.collider.gameObject==barrier,"barrel ignored wall");
        barrier.SetActive(false);
        Passed($"near={pulled:F3} fallback=True wallGap={barrier.transform.position.z-bore.position.z:F3}");

        stage="slots";
        keys=OperatorAction.Secondary;
        yield return null;
        keys=0;
        Check(gun.CurrentSlot==1 && gun.PresentedSlot==0 && gun.Drawing,"secondary input");
        float delta=0,previous=shoulder.fieldOfView;
        while(gun.Drawing)
        {
            yield return null;
            delta=Mathf.Max(delta,Mathf.Abs(previous-shoulder.fieldOfView));
            previous=shoulder.fieldOfView;
        }
        View(true);
        Check(gun.Profile.Heavy && delta<5.5f && OperatorCamera.Socket(gun.Rig.LeftRail)!=gun.Rig.LeftRail &&
            OperatorCamera.Socket(gun.Rig.RightRail)!=gun.Rig.RightRail,"double bore or field of view");
        keys=OperatorAction.Magnetic;
        yield return null;
        keys=0;
        while(gun.Drawing)yield return null;
        View(true);
        Check(gun.CurrentSlot==2 && gun.Rig.Magnetic,"magnetic switch");
        Passed($"maxFovStep={delta:F3} slot={gun.CurrentSlot}");

        stage="charge";
        var rail=Child(gun.Rig.transform,"CapacitorL");
        var other=Child(gun.Rig.transform,"CapacitorR");
        var halo=Child(gun.Rig.transform,"ChargeHalo_Mesh").GetComponent<Renderer>();
        var railHome=gun.Rig.transform.InverseTransformPoint(rail.position);
        var otherHome=gun.Rig.transform.InverseTransformPoint(other.position);
        keys=OperatorAction.Fire;
        while(gun.ChargeProgress<.71f)yield return null;
        var projection=OperatorCamera.Socket(halo.transform).GetComponent<Renderer>();
        var sample=new MaterialPropertyBlock();
        projection.GetPropertyBlock(sample);
        float fieldGlow=sample.GetColor("_EmissionColor").g;
        halo.GetPropertyBlock(sample);
        float slide=gun.Rig.transform.InverseTransformPoint(rail.position).z-railHome.z;
        float mirrored=gun.Rig.transform.InverseTransformPoint(other.position).z-otherHome.z;
        Check(slide>.021f && Mathf.Abs(slide-mirrored)<.0001f && fieldGlow>3 &&
            Mathf.Abs(fieldGlow-sample.GetColor("_EmissionColor").g)<.0001f,"charge geometry or glow");
        Check(Vector3.Distance(OperatorCamera.Socket(rail).localPosition,rail.localPosition)<.0001f &&
            OperatorCamera.Socket(rail)!=rail,"charge proxy");
        ProductMenuController.SetPaused(true);
        float power=gun.ChargeProgress;
        Vector3 position=shoulder.transform.position;
        for(int i=0;i<5;i++)yield return null;
        View(true);
        Check(ProductMenuController.IsPaused && power==gun.ChargeProgress && shoulder.transform.position==position,
            "paused shoulder moved or charge advanced");
        ProductMenuController.SetPaused(false);
        keys=OperatorAction.ChangeWeapon;
        yield return null;
        keys=0;
        while(gun.Drawing)yield return null;
        Check(gun.CurrentSlot==0 && gun.Shots==1 && gun.RoundsIn(2)==gun.ProfileAt(2).capacity,"charge spent on switch");
        Passed($"travelMm={slide*1000:F2} glow={fieldGlow:F2} paused=True cancel=True");

        stage="blade";
        var kit=player.Kit;
        var right=gun.Rig.RightHand;
        var rest=right.localPosition;
        keys=OperatorAction.Knife|OperatorAction.Fire;
        yield return null;
        keys=0;
        while(kit.Age<.145f)yield return null;
        var blade=gun.Gestures.Prop;
        Check(blade && blade.gameObject.activeInHierarchy && blade.gameObject.layer==OperatorBody.Layer &&
            Vector3.Distance(OperatorCamera.Socket(right).position,blade.position)<.105f,"blade detached");
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        yield return null;
        View(false);
        Check(gun.Gestures.Prop==blade && blade.gameObject.layer==PrismRig.Layer && kit.Slashes==1 &&
            gun.Shots==1 && Vector3.Distance(right.position,blade.position)<.105f,"knife transfer");
        while(kit.Busy)yield return null;
        yield return null;
        Check(!gun.Gestures.Prop && !blade.gameObject.activeInHierarchy &&
            Vector3.Distance(right.localPosition,rest)<.00015f,"blade recovery");
        Passed($"cuts={kit.Slashes} layerTransfer=True");

        stage="throw";
        keys=OperatorAction.Throw;
        yield return null;
        keys=0;
        while(kit.Age<.16f)yield return null;
        var pod=gun.Gestures.Prop;
        Check(pod && pod.gameObject.layer==PrismRig.Layer,"first-person pod");
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        while(!kit.Committed)yield return null;
        var expected=kit.ReleasePosition(TacticalKit.HandPoint(player,OperatorCamera.SightRay(player,32f)));
        // This coroutine resumes after the release and before the next LateUpdate.
        // The attached unit still has its final pre-release pose at 60 Hz.
        float gap=Vector3.Distance(expected,pod.position);
        Check(kit.Thrown==1 && pod.gameObject.layer==OperatorBody.Layer && gap<.022f,"release gap "+gap);
        yield return null;
        Check(!gun.Gestures.Prop && !pod.gameObject.activeInHierarchy,"pod duplicated after release");
        while(kit.Busy)yield return null;
        yield return null;
        View(true);
        Passed($"releaseGapMm={1000*gap:F2} throws={kit.Thrown}");

        stage="swap";
        player.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
        for(int i=0;i<24;i++)yield return null;
        View(true);
        float before=Lateral,largest=0;
        Vector3 logical=eye.transform.localPosition;
        keys=OperatorAction.SwapShoulder;
        for(int i=0;i<18;i++)
        {
            yield return null;
            keys=0;
            View(true);
            Check(OperatorCamera.LeftShoulder && Lateral<=before+.008f,"shoulder reversed");
            largest=Mathf.Max(largest,Mathf.Abs(before-Lateral));
            before=Lateral;
        }
        Check(Lateral<-.57f && largest<.23f && Vector3.Distance(logical,eye.transform.localPosition)<.004f,
            $"swap travel {Lateral} step {largest}");
        Check(Visible(shoulder,helmet.bounds.center) && HeelMargin()>.035f,"left framing");
        Passed($"left={Lateral:F3} maxStep={largest:F3} listeners=1");

        stage="left-use";
        target.enabled=true;
        target.size=Vector3.one*.28f;
        transform.position=shoulder.transform.TransformPoint(Vector3.forward*4.55f);
        Physics.SyncTransforms();
        keys=OperatorAction.Interact;
        yield return null;
        keys=0;
        Check(uses==2,"left interaction missed");
        var occluder=Cover(new Vector3(-.19f,1.42f,.76f),new Vector3(.32f,1.05f,.035f));
        yield return null;
        var centre=shoulder.ViewportPointToRay(new Vector3(.5f,.5f,0f));
        Check(ShotTrace.Cast(centre,5f,out var clear) && clear.collider==target,"left lens test lacks parallax");
        var eyeRay=OperatorCamera.SightRay(player,3.2f);
        Check(ShotTrace.Cast(eyeRay,3.2f,out var obstacle) && obstacle.collider.gameObject==occluder,
            "eye ignored cover");
        keys=OperatorAction.Interact;
        yield return null;
        keys=0;
        Check(uses==2,"operated through cover");
        occluder.SetActive(false);
        target.enabled=false;
        Passed($"uses={uses} blocked=True");

        stage="aim-swap";
        keys=OperatorAction.Aim;
        for(int i=0;i<28;i++)yield return null;
        Check(gun.Aiming && Lateral<-.45f,"left ADS");
        target.size=Vector3.one*.38f;
        transform.position=shoulder.transform.TransformPoint(Vector3.forward*10f);
        target.enabled=true;
        Physics.SyncTransforms();
        var initial=OperatorCamera.SightRay(player,gun.Profile.reach);
        Check(ShotTrace.Cast(initial,gun.Profile.reach,out var mark) && mark.collider==target,"left aim fixture");
        float maxDrift=0f;
        for(int leg=0;leg<2;leg++)
        {
            keys=OperatorAction.SwapShoulder|OperatorAction.Aim;
            for(int i=0;i<15;i++)
            {
                yield return null;
                keys=OperatorAction.Aim;
                View(true);
                var ray=OperatorCamera.SightRay(player,gun.Profile.reach);
                Check(gun.Aiming && Vector3.Distance(ray.origin,eye.transform.position)<.0001f &&
                      ShotTrace.Cast(ray,gun.Profile.reach,out var focus) && focus.collider==target,"lost ADS focus");
                Check(OperatorCamera.Cast(player,ray,gun.Profile.reach,gun.Rig.Muzzle,out var trace) &&
                      trace.collider==target,"shoulder bore mismatch");
                maxDrift=Mathf.Max(maxDrift,Vector3.Distance(mark.point,trace.point));
            }
            Check(leg==0?Lateral>.45f:Lateral<-.45f,"incomplete ADS travel");
        }
        Check(maxDrift<.018f,"aim drift "+maxDrift);
        keys|=OperatorAction.Fire;
        yield return null;
        keys=0;
        Check(contacts==2 && gun.Shots==2 && gun.Hits==2,"left shot missed");
        target.enabled=false;
        Passed($"markDriftMm={maxDrift*1000f:F2} shots={gun.Shots} contacts={contacts}");

        stage="swap-cover";
        for(int i=0;i<35;i++)yield return null;
        player.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
        yield return null;
        var close=Cover(new Vector3(0,1.25f,-.46f),new Vector3(4f,3.4f,.05f));
        yield return null;
        View(false);
        Check(OperatorCamera.LeftShoulder && OperatorCamera.Requested,"left preference lost against rear cover");
        keys=OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        View(false);
        Check(!OperatorCamera.LeftShoulder && OperatorCamera.Requested,"swap under cover ignored");
        close.SetActive(false);
        for(int i=0;i<30;i++)yield return null;
        View(true);
        Check(Lateral>.57f,"right shoulder not restored");
        GameSettings.Current.reducedMotion=true;
        var fence=Cover(new Vector3(0,1.35f,shoulder.transform.position.z-Deck.z),new Vector3(.06f,2.5f,.12f));
        keys=OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        View(false);
        Check(OperatorCamera.LeftShoulder && OperatorCamera.Requested,"post changed the side");
        for(int i=0;i<22;i++)yield return null;
        View(true);
        Check(Lateral<-.57f,"failed to emerge left of post");
        fence.SetActive(false);
        keys=OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        View(true);
        Check(!OperatorCamera.LeftShoulder && Lateral>.57f,"instant reduced-motion switch");
        GameSettings.Current.reducedMotion=false;
        Passed("rear=True post=True fallback=True reduced=True");

        stage="swap-input";
        keys=OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        float halfway=Lateral;
        ProductMenuController.SetPaused(true);
        keys=OperatorAction.SwapShoulder;
        for(int i=0;i<4;i++)yield return null;
        Check(ProductMenuController.IsPaused && OperatorCamera.LeftShoulder && Mathf.Abs(halfway-Lateral)<.001f,
            "swap progressed or reversed during pause");
        keys=0;
        ProductMenuController.SetPaused(false);
        for(int i=0;i<18;i++)yield return null;
        Check(Lateral<-.57f,"resume lost shoulder");
        keys=OperatorAction.ToggleView|OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        View(false);
        Check(!OperatorCamera.Requested && OperatorCamera.LeftShoulder,"simultaneous keys changed preference");
        yield return null;
        keys=OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        View(false);
        Check(OperatorCamera.LeftShoulder,"first person changed stored shoulder");
        keys=OperatorAction.ToggleView|OperatorAction.SwapShoulder;
        yield return null;
        keys=0;
        View(true);
        Check(OperatorCamera.LeftShoulder && Lateral<-.57f,"view return changed shoulder");
        Passed("pause=True firstPersonIgnored=True togglePriority=True");

        stage="session";
        OperatorCamera.Suspend(player);
        View(false);
        Check(OperatorCamera.Requested,"menu lost preference");
        yield return null;
        yield return null;
        View(true);
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        yield return null;
        View(false);
        Check(!OperatorCamera.Requested && OperatorCamera.LeftShoulder && player.GetComponentsInChildren<Camera>(true).Length==3,
            "view preference or duplicate cameras");
        Passed("suspend=True resume=True firstPerson=True");
    }
}
#endif
