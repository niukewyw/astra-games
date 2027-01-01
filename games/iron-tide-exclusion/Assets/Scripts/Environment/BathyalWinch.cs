using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>Pressure bell and its tackle share one stroke. The carriage
/// remains solid to the player, weapon rays and projectiles throughout.</summary>
[DisallowMultipleComponent,DefaultExecutionOrder(140)]
public sealed class BathyalWinch : MonoBehaviour
{
    public const float StrokeTime=2.46f;
    private const float TakeUp=.171f, Travel=StrokeTime-TakeUp, ClearHeight=2.41f;
    private static readonly int Signal=Shader.PropertyToID("_Signal");
    private static readonly int Water=Shader.PropertyToID("_BathyalTime");
    private static readonly int Stroke=Shader.PropertyToID("_BathyalStroke");
    private readonly Quaternion[] bearings=new Quaternion[3];
    private readonly List<TacticalPod> beacons=new(4);
    private BathyalDeck deck;
    private Vector3 home,axle,fallScale;
    private float fallLength;
    private int cableAxis;
    private NavMeshObstacle cut;
    private MaterialPropertyBlock lights;
    private float phase, fraction, takeUp, redUntil;
    private int direction, indicator=-1;
    private bool occupied;
    private AudioFeedback Audio=>AudioFeedback.Instance;

    public static BathyalWinch Instance {get;private set;}
    public bool Moving=>direction!=0;
    public bool Raised=>fraction>=1f && !Moving;
    public float Height {get;private set;}
    public int Trips {get;private set;}
    public bool Interlocked=>Raised && occupied;
    private static bool Live=>MissionSession.Playing && !ProductMenuController.IsPaused &&
        !MissionDirector.IsGameOver && PlayerController.Instance && PlayerController.Instance.CurrentHealth>0f;
    internal InteractionHint Status
    {
        get
        {
            if(direction<0)return "潜水钟下降中";
            if(direction>0)return Time.time<redUntil?"安全停机  ·  正在回升":"潜水钟上升中";
            if(Interlocked)return "钟下有人员或设备  ·  禁止下降";
            return InteractionHint.Use(Raised?"降下潜水钟":"升起潜水钟");
        }
    }
    public void Bind(BathyalDeck site)
    {
        if(!site || site.Mechanism!=transform || deck)
            throw new InvalidOperationException("Winch must be attached to the moving carriage");
        deck=site;
        home=transform.position;
        axle=deck.Truck.position;
        fallScale=deck.Falls.localScale;
        fallLength=deck.Falls.position.y-axle.y;
        var up=deck.Falls.InverseTransformDirection(Vector3.up);
        cableAxis=Mathf.Abs(up.y)>.999f?1:Mathf.Abs(up.z)>.999f?2:
            throw new InvalidOperationException("Incorrect cable tangent");
        for(int n=0;n<bearings.Length;n++)bearings[n]=deck.Rotors[n].rotation;
        foreach(var key in deck.Consoles)key.gameObject.AddComponent<BathyalConsole>().Bind(this);
        if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)lights=new MaterialPropertyBlock();
        // This stationary cut owns the footprint. Exclude the moving shell
        // from the runtime bake so the real landing seat can become a path.
        var footprint=new GameObject("Bell footprint");
        footprint.transform.SetParent(deck.transform,false);
        footprint.transform.position=new Vector3(home.x,1.26f,home.z);
        cut=footprint.AddComponent<NavMeshObstacle>();
        cut.shape=NavMeshObstacleShape.Capsule;
        cut.radius=3.81f;
        cut.height=8.01f;
        cut.carving=true;
        cut.carveOnlyStationary=false;
        Instance=this;
    }
    private void OnDestroy()
    {
        if(Instance!=this)return;
        Instance=null;
        if(lights==null)return;
        Shader.SetGlobalFloat(Water,0);
        Shader.SetGlobalFloat(Stroke,0);
    }

    // The low skids are narrower than the equator. Allow an extra margin
    // around the skids for movement during a frame and for an actor's body.
    internal bool InLandingArea(Vector3 position,float clearance)
    {
        float x=position.x-home.x,z=position.z-home.z;
        float radius=4.24f+clearance;
        return x*x+z*z<radius*radius && position.y<5.12f;
    }
    internal void Track(TacticalPod unit)=>beacons.Add(unit);
    internal void Forget(TacticalPod unit)=>beacons.Remove(unit);
    private bool Occupied()
    {
        var pilot=PlayerController.Instance;
        if(InLandingArea(pilot.transform.position,.34f))return true;
        var mount=pilot.Projector?pilot.Projector.Mount:null;
        if(mount && InLandingArea(mount.position,.32f))return true;
        // K4 and deployed beacons have no solid collider. Protect their
        // actual positions as well as the actor centres, including crouches.
        foreach(var pod in beacons)
            if(pod && pod.Deployed && InLandingArea(pod.transform.position,.14f))return true;
        var group=MissionDirector.Instance.Encounter;
        for(int n=0;n<group.ActorCount;n++)
        {
            var actor=group.ActorAt(n);
            if(actor && actor.gameObject.activeInHierarchy && actor.State!=EnemyState.Dead &&
                InLandingArea(actor.transform.position,.52f))return true;
        }
        return false;
    }
    internal bool Operate(PlayerController pilot)
    {
        if(!deck || !isActiveAndEnabled || !Live || pilot!=PlayerController.Instance || Moving)return false;
        if(Raised && (occupied=Occupied()))
        {
            redUntil=Time.time+1.2f;
            Audio?.KitSwitch(home);
            HUDController.Instance?.Caption("钟下有人员或设备  ·  禁止下降",home,1.45f,2);
            return false;
        }
#if UNITY_EDITOR || TIDE_QA
        DriveSeconds=0;
#endif
        direction=Raised?-1:1;
        redUntil=0;
        takeUp=TakeUp;
        if(direction<0)cut.enabled=true;
        Audio?.PayCable(home,0);
        HUDController.Instance?.Caption(direction>0?"潜水钟上升":"潜水钟下降",home,StrokeTime,1);
        NoiseSystem.Emit(pilot.transform.position,14f,.79f,pilot.gameObject);
        return true;
    }
    private void ReturnToStop()
    {
        ++Trips;
        redUntil=Time.time+StrokeTime;
        direction=fraction>=1?0:1;
        takeUp=0;
        occupied=true;
        cut.enabled=Height<ClearHeight;
        Audio?.PayCable(home,TakeUp+fraction*Travel);
        HUDController.Instance?.Caption("钟下有人员或设备  ·  自动回升",home,1.86f,3);
    }

    internal static float Displacement(float stroke,float t)=>Mathf.SmoothStep(0f,stroke,t);
    private void Move(float elapsed)
    {
#if UNITY_EDITOR || TIDE_QA
        DriveSeconds+=elapsed;
#endif
        if(takeUp>0)
        {
            float pending=Mathf.Min(takeUp,elapsed);
            takeUp-=pending;
            elapsed-=pending;
        }
        if(elapsed<=0)return;
        fraction=Mathf.MoveTowards(fraction,direction>0?1:0,elapsed/Travel);
        Height=Displacement(deck.Height,fraction);
        var lift=Vector3.up*Height;
        transform.position=deck.Bell.position=home+lift;
        deck.Truck.position=axle+lift;
        var paid=fallScale;
        paid[cableAxis]*=(fallLength-Height)/fallLength;
        deck.Falls.localScale=paid;
        if(lights!=null)Shader.SetGlobalFloat(Stroke,Height);
        if(direction>0 && Height>=ClearHeight && cut.enabled)cut.enabled=false;
        if(fraction<=0 || fraction>=1)direction=0;
        Physics.SyncTransforms();
    }
    private void SetLights()
    {
        int state=Interlocked || Time.time<redUntil?3:Moving?1:Raised?2:0;
        if(lights==null || state==indicator)return;
        indicator=state;
        var color=state switch
        {
            1=>new Color(.58f,.84f,1f,1.63f),
            2=>new Color(.056f,1f,.617f,1.49f),
            3=>new Color(1f,.123f,.032f,1.69f),
            _=>new Color(1f,1f,1f,0)
        };
        lights.SetColor(Signal,color);
        deck.Register.SetPropertyBlock(lights);
    }
#if UNITY_EDITOR || TIDE_QA
    internal float DriveSeconds {get;private set;}
    internal bool HoldPose {get;set;}
    internal bool Cut=>cut && cut.enabled;
    internal float Phase=>phase;
    internal int CableAxis=>cableAxis;
#endif
    private void LateUpdate()
    {
        if(!deck || !Live || Time.deltaTime<=0)return;
        if(direction<0 && Occupied())ReturnToStop();
        if(Moving)Move(Time.deltaTime);
        if(Raised)occupied=Occupied();
        SetLights();
#if UNITY_EDITOR || TIDE_QA
        if(HoldPose)phase=0f;
        else
#endif
        if(GameSettings.Current.reducedMotion)return;
        else phase+=Time.deltaTime;
        if(lights!=null)Shader.SetGlobalFloat(Water,phase);
        for(int i=0;i<bearings.Length;i++)
            deck.Rotors[i].rotation=Quaternion.AngleAxis((i==1?-58f:64f+i*4f)*phase,Vector3.forward)*bearings[i];
    }
}
