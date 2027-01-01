using UnityEngine;

// The operator owns both the clock and the loose world model. A cancelled
// placement, rebind, equipment switch or supply locker cannot reset the clock.
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed class ArcProjector : MonoBehaviour
{
    public const float Lifetime=14f, Cooldown=30f, Radius=8f, Hop=4.5f, Interval=1.4f;
    public const int Links=3;
    private const float Warmup=.35f;
    private const OperatorAction Conflicts=OperatorAction.Maul|OperatorAction.Fire|OperatorAction.Throw|OperatorAction.Knife|
        OperatorAction.CycleGear|OperatorAction.Reload|OperatorAction.Inspect|OperatorAction.Pulse|
        OperatorAction.ChangeWeapon|OperatorAction.Primary|OperatorAction.Secondary|OperatorAction.Magnetic|
        OperatorAction.Interact|OperatorAction.Jump|OperatorAction.Sprint;
    private readonly EnemyAI[] chain=new EnemyAI[Links];
    private readonly Vector3[] impacts=new Vector3[Links];
    private PlayerController owner;
    private TacticalKit kit;
    private WeaponSystem gun;
    private GameObject station;
    private ProjectorArcs visual;
    private bool held;
    private float readyAt, expires, nextScan, rejectedUntil;
    private ProjectorIssue denied;
    public int Placements { get; private set; }
    public int Bursts { get; private set; }
    public int Strikes { get; private set; }
    public int Eliminations { get; private set; }
    public float LastPlacementTime { get; private set; }=-30f;
    public bool Active=>station && Time.time<expires;
    internal Transform Mount=>Active?station.transform:null;
    public float ActiveSeconds=>Active?Mathf.Max(0f,expires-Time.time):0f;
    public float ReadyIn=>Mathf.Max(0f,readyAt-Time.time);
    internal ProjectorIssue Rejection=>Time.time<rejectedUntil?denied:ProjectorIssue.None;
    internal static float Damage(int link)=>link switch { 0=>18f, 1=>12f, 2=>8f, _=>0f };
    internal static bool Conflicting(OperatorInput frame)=>frame.Has(Conflicts);

    internal void Bind(PlayerController actor)
    {
        if(owner || !actor || actor.gameObject!=gameObject || !actor.Weapon || !actor.Kit)return;
        owner=actor;
        kit=actor.Kit;
        gun=actor.Weapon;
    }

    internal void Read(OperatorInput frame)
    {
        if(!isActiveAndEnabled || !owner || !owner.isActiveAndEnabled || !gun || !kit ||
           MissionDirector.IsGameOver || ProductMenuController.IsPaused || Time.deltaTime<=0f ||
           owner.CurrentHealth<=0)return;
        bool down=frame.Has(OperatorAction.Deploy);
        bool press=down && !held;
        held=down;
        if(!press)return;
        if(ReadyIn>0f || station){Reject(ProjectorIssue.Charging);return;}
        if(kit.Occupied || gun.DeviceBusy || Conflicting(frame)){Reject(ProjectorIssue.Busy);return;}
        if(!owner.Grounded){Reject(ProjectorIssue.Airborne);return;}
        var ray=OperatorCamera.SightRay(owner,32f);
        var look=Vector3.ProjectOnPlane(ray.direction,Vector3.up);
        if(look.sqrMagnitude<.01f)look=owner.transform.forward;
        var issue=ProjectorField.Site(owner.transform.position,look,out var at,out var pose);
        if(issue!=ProjectorIssue.None){Reject(issue);return;}

        var template=Resources.Load<GameObject>("Station/K4");
        if(!template){Reject(ProjectorIssue.Unavailable);return;}
        var device=Instantiate(template,at,pose);
        device.name="K4";
        foreach(var solid in device.GetComponentsInChildren<Collider>(true))solid.enabled=false;
        Renderer halo=ProjectorArcs.FindHalo(device);
        if(!halo || TacticalImpact.Embedded(halo.bounds.center))
        {
            device.SetActive(false);
            Destroy(device);
            Reject(halo?ProjectorIssue.Occupied:ProjectorIssue.Unavailable);
            return;
        }
        station=device;
        visual=new ProjectorArcs(halo,device.transform);
        rejectedUntil=0f;
        ++Placements;
        LastPlacementTime=Time.time;
        readyAt=Time.time+Cooldown;
        expires=Time.time+Lifetime;
        nextScan=Time.time+Warmup;
        gun.NotifyDeviceUse();
        AudioFeedback.Instance?.KitCast(at);
        NoiseSystem.Emit(at,7f,.42f,device);
    }
    private void Reject(ProjectorIssue issue)
    {
        denied=issue;
        rejectedUntil=Time.time+1.55f;
        if(issue!=ProjectorIssue.Charging)AudioFeedback.Instance?.KitSwitch(owner.transform.position);
    }

    private bool Stopped=>!owner || !owner.isActiveAndEnabled || !kit || !kit.isActiveAndEnabled ||
        owner.CurrentHealth<=0 || MissionDirector.IsGameOver;
    private void Update()
    {
        if(!station)return;
        if(Stopped || !Active){Retract();return;}
        if(ProductMenuController.IsPaused || Time.deltaTime<=0f)return;
        float now=Time.time;
        if(now>=nextScan)
        {
            // A very long frame must never pay several missed hits at once.
            do nextScan+=Interval; while(nextScan<=now);
            int before=kit.Eliminations;
            int affected=ProjectorField.Discharge(kit,visual.Outlet,chain,impacts);
            if(affected>0)
            {
                ++Bursts;
                Strikes+=affected;
                Eliminations+=kit.Eliminations-before;
                visual.Fire(chain,impacts,affected,now);
                AudioFeedback.Instance?.KitEmit(visual.Outlet,PodMode.Arc);
                NoiseSystem.Emit(visual.Outlet,8f,.45f,station);
            }
        }
        visual.Refresh(now);
    }
    private void LateUpdate()
    {
        // MissionDirector settles after weapon updates and freezes time.
        if(station && Stopped)Retract();
    }
    private void OnDisable()=>Retract();
    private void OnDestroy()=>Retract();
    private void Retract()
    {
        if(station)
        {
            station.SetActive(false);
            Destroy(station);
        }
        station=null;
        visual=null;
        System.Array.Clear(chain,0,chain.Length);
    }

#if TIDE_QA || UNITY_EDITOR
    internal GameObject Device=>station;
    internal Vector3 Outlet=>visual!=null?visual.Outlet:default;
#endif
}
