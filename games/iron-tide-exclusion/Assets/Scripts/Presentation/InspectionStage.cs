using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

/// <summary>Owns a tabletop set independent of the live arena. It never parents, fires or animates a player's gun.</summary>
internal sealed class InspectionStage : IDisposable
{
    private const int Layer=29;
    private const int Mask=1<<Layer;
    private static readonly Vector3 Origin=new Vector3(112,32,68);
    private readonly List<(Light light, int mask)> masks=new();
    private readonly Camera world,optics,lens;
    private readonly bool wasWorld,wasOptics;
    private readonly GameObject root;
    private readonly Transform[] models;
    private readonly WeaponProfile[] catalog;
    private readonly InspectionCradle cradle;
    private InspectionCradle.Fit seat;
    private readonly Light previousSun;
    private readonly Light key;
    private readonly InspectionLens focus;
    private readonly bool effects;
    private bool sampled;
    private float shadowRange;
    private int pixels;
    private readonly Color sky,equator,ground;
    private Vector2 hover,pan;
    private Quaternion orientation=Quaternion.identity;
    private float elapsed,lift,magnification,zoom,angularSpeed;
    private int slot;
    private bool released;
    public Camera Camera=>lens;
    public WeaponProfile Profile=>catalog[slot];
    public int Count=>catalog.Length;
    public int Slot=>slot;
    public WeaponProfile Next=>catalog[(slot+1)%Count];
    public bool Magnetic=>slot==2;
    public bool Inspecting {get;private set;}
    public Transform Selected=>models[slot];
    public float Magnification=>magnification;
    public float Blend=>lift;

    public InspectionStage(PlayerController player)
    {
        var furniture=Resources.Load<GameObject>("Station/Inspection");
        var gun=player.Weapon;
        if(!furniture || !gun || gun.SlotCount==0)
            throw new InvalidOperationException("Missing maintenance kit or weapon profiles");
        catalog=new WeaponProfile[gun.SlotCount];
        models=new Transform[catalog.Length];
        for(int i=0;i<catalog.Length;i++)catalog[i]=gun.ProfileAt(i);
        OperatorCamera.Suspend(player);
        world=player.PlayerCamera;
        optics=gun && gun.Rig ? gun.Rig.Optics : null;
        wasWorld=world.enabled;
        wasOptics=optics && optics.enabled;
        previousSun=RenderSettings.sun;
        sky=RenderSettings.ambientSkyColor;
        equator=RenderSettings.ambientEquatorColor;
        ground=RenderSettings.ambientGroundColor;
        shadowRange=QualitySettings.shadowDistance;
        pixels=QualitySettings.pixelLightCount;
        root=new GameObject("M07 bench") {layer=Layer};
        root.transform.position=Origin;
        try
        {
            foreach(var l in Object.FindObjectsByType<Light>())
            {
                if((l.cullingMask&Mask)==0) continue;
                masks.Add((l,l.cullingMask));
                l.cullingMask&=~Mask;
            }
            // Outdoor sky lights would flatten the unlit side of the case.
            RenderSettings.ambientSkyColor=new Color(.36f,.395f,.414f);
            RenderSettings.ambientEquatorColor=new Color(.156f,.169f,.19f);
            RenderSettings.ambientGroundColor=new Color(.076f,.071f,.063f);
            QualitySettings.shadowDistance=3.6f;
            QualitySettings.pixelLightCount=Mathf.Max(4,pixels);
            var props=Object.Instantiate(furniture,root.transform,false);
            cradle=props.GetComponent<InspectionCradle>();
            if(!cradle)throw new InvalidOperationException("Uncalibrated case");
            foreach(var part in props.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=Layer;
            key=StationLighting.Directional(root.transform,"Canopy",new Color(1,.86f,.693f),1.08f,
                Mask,new Vector3(56,-41,0));
            key.shadows=LightShadows.Soft;
            key.shadowStrength=.87f;
            key.shadowBias=.022f;
            key.shadowNormalBias=.25f;
            key.shadowNearPlane=.045f;
            key.shadowCustomResolution=2048;
            RenderSettings.sun=key;
            AddLamp("Knuckle strip",new Vector3(-.3f,.29f,.235f),new Color(1,.805f,.56f),1.19f,.87f);
            AddLamp("Case lamp",new Vector3(.24f,.29f,.235f),new Color(1,.878f,.67f),1.03f,.76f);
            AddLamp("Bay rim",new Vector3(.7f,.47f,-.22f),new Color(.395f,.632f,1),2.6f,1.26f);
            lens=Child("Inspection lens").AddComponent<Camera>();
            lens.clearFlags=CameraClearFlags.SolidColor;
            lens.backgroundColor=new Color(.025f,.033f,.038f);
            lens.cullingMask=Mask;
            lens.nearClipPlane=.025f;
            lens.farClipPlane=6;
            lens.useOcclusionCulling=false;
            lens.allowHDR=true;
            lens.allowMSAA=true;
            lens.renderingPath=RenderingPath.Forward;
            lens.depth=world.depth;
            focus=lens.gameObject.AddComponent<InspectionLens>();
            effects=focus.enabled;
            world.enabled=false;
            if(optics) optics.enabled=false;
            Select(0);
            Inspect(false);
            Place();
        }
        catch { Dispose(); throw; }
    }

    private GameObject Child(string label)
    {
        var part=new GameObject(label) {layer=Layer};
        part.transform.SetParent(root.transform,false);
        return part;
    }

    private void AddLamp(string Name,Vector3 local,Color color,float power,float reach)
    {
        var lamp=StationLighting.Pool(root.transform,Name,Origin+local,color,power,reach);
        lamp.cullingMask=Mask;
        lamp.renderMode=LightRenderMode.ForcePixel;
    }

    // Capture the static bay once, before a display model can reflect its own silhouette.
    private void CaptureBay()
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || !QualitySettings.realtimeReflectionProbes) return;
        var probe=Child("Bench reflection").AddComponent<ReflectionProbe>();
        probe.transform.localPosition=new Vector3(0,.13f,0);
        probe.size=new Vector3(3.5f,2,2.7f);
        probe.mode=ReflectionProbeMode.Realtime;
        probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        probe.resolution=256;
        probe.intensity=1.24f;
        probe.importance=10;
        probe.hdr=true;
        probe.cullingMask=Mask;
        probe.nearClipPlane=.028f;
        probe.farClipPlane=5;
        probe.clearFlags=ReflectionProbeClearFlags.SolidColor;
        probe.backgroundColor=new Color(.19f,.208f,.24f);
        probe.RenderProbe();
    }

    internal void Cover(bool covered)
    {
        if(!released && root)root.SetActive(!covered);
    }

    public void Select(int index)
    {
        slot=(index+models.Length)%models.Length;
        seat=cradle.Place(Profile);
        if(!models[slot])
        {
            models[slot]=PrismActuator.CreateDisplay(Profile,root.transform);
            foreach(var r in models[slot].GetComponentsInChildren<MeshRenderer>())
                r.reflectionProbeUsage=ReflectionProbeUsage.Simple;
        }
        for(int i=0;i<models.Length;i++)
            if(models[i]) models[i].gameObject.SetActive(i==slot);
        ResetPose();
    }

    public void Inspect(bool value)
    {
        Inspecting=value;
        // An opaque title plate needs a clear but no equipment draw calls or defocus pass.
        // Keep one isolated camera alive as the target for the overlay in batch and retail.
        lens.cullingMask=value?Mask:0;
        lens.allowHDR=value;
        lens.allowMSAA=value;
        focus.enabled=value && effects;
        if(value && !sampled)
        {
            // Probe the work surface before putting the current weapon on it.
            Selected.gameObject.SetActive(false);
            try { CaptureBay(); sampled=true; }
            finally { Selected.gameObject.SetActive(true); }
        }
        if(!value) angularSpeed=0;
    }

    public void ResetPose()
    {
        orientation=Quaternion.identity;
        pan=Vector2.zero;
        magnification=0;
        angularSpeed=0;
    }

    public void Turn(Vector2 degrees,float roll=0)
    {
        if(!Inspecting) return;
        orientation=(Quaternion.AngleAxis(roll,Vector3.forward)*
                     Quaternion.AngleAxis(-degrees.x,Vector3.up)*
                     Quaternion.AngleAxis(degrees.y,Vector3.right)*orientation).normalized;
        angularSpeed=0;
    }
    public void Spin(float speed) => angularSpeed=Inspecting?Mathf.Clamp(speed,-174,174):0;
    public void Pan(Vector2 movement)
    {
        if(!Inspecting || !lens) return;
        float scale=2*Mathf.Tan(lens.fieldOfView*Mathf.Deg2Rad*.5f);
        pan.x=Mathf.Clamp(pan.x+movement.x*scale,-.332f,.332f);
        pan.y=Mathf.Clamp(pan.y+movement.y*scale,-.173f,.173f);
    }

    public void QualityChanged()
    {
        // A new preset has already replaced the old world settings. Preserve these for teardown.
        pixels=QualitySettings.pixelLightCount;
        shadowRange=QualitySettings.shadowDistance;
        QualitySettings.shadowDistance=3.6f;
        QualitySettings.pixelLightCount=Mathf.Max(4,pixels);
    }

    public void Magnify(float amount)
    {
        if(Inspecting) magnification=Mathf.Clamp01(magnification+amount);
    }

    public void Advance(float seconds,Vector2 cursor)
    {
        if(released || !lens || (!Inspecting && lift<=0)) return;
        float dt=Mathf.Clamp(seconds,0,.1f);
        bool reduced=GameSettings.Current.reducedMotion;
        elapsed+=dt;
        hover=Vector2.Lerp(hover,Vector2.ClampMagnitude(cursor,1),1-Mathf.Exp(-dt*5.4f));
        lift=reduced?(Inspecting?1:0):Mathf.MoveTowards(lift,Inspecting?1:0,dt*1.54f);
        zoom=reduced?magnification:Mathf.Lerp(zoom,magnification,1-Mathf.Exp(-dt*12));
        if(!reduced && Mathf.Abs(angularSpeed)>.2f)
        {
            orientation=Quaternion.AngleAxis(angularSpeed*dt,Vector3.up)*orientation;
            angularSpeed*=Mathf.Exp(-dt*5.4f);
        }
        Place();
    }

    private void Place()
    {
        bool reduced=GameSettings.Current.reducedMotion;
        float mix=lift*lift*(3-2*lift);
        float dx=reduced?0:Mathf.Sin(elapsed*.19f)*.054f+hover.x*.036f;
        float dz=reduced?0:Mathf.Sin(elapsed*.28f)*.023f+hover.y*.024f;
        Vector3 rest=new Vector3(0,seat.height,0);
        Vector3 center=Vector3.Lerp(rest,new Vector3(0,.46f,-.183f),mix);
        Vector3 eye=Vector3.Lerp(new Vector3(.382f+dx,.785f+dz,-.835f+dz),
                                new Vector3(.012f,.73f,-1.09f),mix);
        // Start with the receiver on its pads. Roll its broadside toward the lens as it rises.
        var basis=Quaternion.LookRotation(center-eye,Vector3.up);
        var measured=seat.center;
        var prone=Quaternion.Euler(0,90,90);
        Quaternion presented=basis*orientation*Quaternion.Euler(0,90,0);
        Quaternion attitude=Quaternion.Slerp(prone,presented,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,1,mix)));
        Selected.SetLocalPositionAndRotation(center-attitude*measured,attitude);
        float wide=Mathf.InverseLerp(1.78f,2.45f,lens.aspect);
        float landscape=Mathf.Lerp(47.8f,39.5f,wide);
        float fov=Mathf.Lerp(41.2f-2.7f*wide,Mathf.Lerp(landscape,22f,zoom),mix);
        float shift=Mathf.Lerp(.633f,.643f,mix);
        Vector3 target=center-basis*new Vector3(pan.x,pan.y,0)*mix;
        Frame(lens,Origin+eye,Origin+target,fov,shift);
        focus.Focus=Vector3.Dot(lens.transform.forward,Origin+center-lens.transform.position);
        focus.Inspection=mix;
        key.intensity=Mathf.Lerp(1.08f,1.23f,mix);
    }

    public void Dispose()
    {
        if(released) return;
        released=true;
        if(root) {root.SetActive(false);Object.Destroy(root);}
        if(world) world.enabled=wasWorld;
        if(optics) optics.enabled=wasOptics;
        foreach(var saved in masks) if(saved.light)saved.light.cullingMask=saved.mask;
        if(RenderSettings.sun==key)RenderSettings.sun=previousSun;
        QualitySettings.shadowDistance=shadowRange;
        QualitySettings.pixelLightCount=pixels;
        RenderSettings.ambientSkyColor=sky;
        RenderSettings.ambientEquatorColor=equator;
        RenderSettings.ambientGroundColor=ground;
    }
    private static void Frame(Camera view,Vector3 eye,Vector3 focus,float fov,float screenX)
    {
        float narrow=Mathf.InverseLerp(1.69f,1.28f,view.aspect);
        fov+=12.5f*narrow;
        screenX=.5f+(screenX-.5f)*Mathf.Lerp(1f,.785f,narrow);
        float slope=(screenX*2f-1f)*view.aspect*Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
        var axis=Quaternion.LookRotation(focus-eye,Vector3.up);
        view.transform.SetPositionAndRotation(eye,axis*Quaternion.Euler(0,-Mathf.Atan(slope)*Mathf.Rad2Deg,0));
        view.fieldOfView=fov;
    }
}
