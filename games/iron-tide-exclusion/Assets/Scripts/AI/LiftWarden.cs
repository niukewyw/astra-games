using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// H-41 circles a cargo rail. Tracking needs a solid line of sight, then a frozen sightline telegraphs the attack.
/// A pulse redirects the targeting system but does not destroy a tank or deal free damage.
/// </summary>
[DisallowMultipleComponent]
public sealed class LiftWarden : MonoBehaviour,IDamageable
{
    public const string Serial="Hoist_41";
    private const int HullLayer=12;
    private const int SightLayers=Physics.DefaultRaycastLayers & ~(1<<HullLayer) & ~(1<<PrismRig.Layer);
    private readonly LiftTank[] tanks=new LiftTank[3];
    private MissionDirector operation;
    private HoistPose pose;
    private LiftTuning tuning;
    private PlayerController player;
    private BoxCollider hull;
    private LineRenderer sight;
    private Material targetingBeam;
    private void OnDestroy() {if(targetingBeam) Destroy(targetingBeam);}
    private AudioSource turbine;
    private Light lamp;
    private float start,ready,chargeAt=-1f,hitAt=-5f,fallAt=-1f,stunUntil,hintAt,freezeUntil,damageFactor;
    private float nextPoll,visibleAt=-9f,armTime,fallSeconds,flashUntil;
    private bool seen,locked,landed;
    private int weapon=1;
    private Vector3 lastSight,lockedPoint,jam,fallOrigin;
    private Quaternion fallHeading;
    public int BrokenMask {get;private set;}
    public int Volleys {get;private set;}
    public int Diversions {get;private set;}
    public bool CoreExposed => (BrokenMask&3)==3;
    public bool Crashing=>fallAt>=0f;
    public bool Active=>!Crashing && Time.time>=start+tuning.approachSeconds;
    public bool IsCharging=>chargeAt>=0f;
    public bool Locked=>locked;
    public float Charge=>IsCharging?Mathf.Clamp01((Time.time-chargeAt)/armTime):0f;
    public LiftTank Tank(int index)=>tanks[index];
    public Transform Focus=>pose.EyeFocus;
    public float Ratio(int index)=>tanks[index].Health/tanks[index].Capacity;
    private bool Diverted=>Time.time<freezeUntil;

#if UNITY_EDITOR || TIDE_QA
    // Observations only. The dock fixture drives all motion, shots and the
    // diversion through the same input frame as a player.
    internal Vector3 ProbeLockPoint => lockedPoint;
    internal Vector3 ProbeDecoy => jam;
    internal Vector3 ProbeShotOrigin { get; private set; }
    internal Vector3 ProbeShotEnd { get; private set; }
    internal bool ProbeDirectHit { get; private set; }
    internal bool ProbeDiverted => Diverted;
    internal bool ProbeLanded => landed;
    internal float ProbeWarning => armTime;
    internal float ProbeLockDuration => tuning.cannonLock;
    internal float ProbeInitialDamage => tuning.damage * damageFactor;
#endif

    public void Initialize(MissionDirector owner,PlayerController pilot)
    {
        operation=owner; player=pilot; start=Time.time;
        tuning=Resources.Load<LiftTuning>("Station/LiftTuning");
        if(!tuning || !tuning.Valid) throw new InvalidOperationException("Invalid H-41 settings");
        transform.SetPositionAndRotation(tuning.arrival,Quaternion.identity);
        var visual=Instantiate(Resources.Load<GameObject>("Station/SentryHoist"),transform,false);
        pose=gameObject.AddComponent<HoistPose>();
        pose.Bind(visual.transform);
        if(!pose.Bound) throw new InvalidOperationException("Hoist failed rig binding");
        bool easy=MissionSession.Difficulty=="casual",hard=MissionSession.Difficulty=="veteran";
        float resistance=easy?.63f:hard?1.16f:1f;
        armTime=tuning.warningSeconds*(easy?1.25f:hard?.87f:1f);
        damageFactor=easy?.51f:hard?1.4f:1f;
        fallSeconds=tuning.fallTime;
        tanks[0]=TankAt(pose.WeakL,0,tuning.tankHealth*resistance,.253f);
        tanks[1]=TankAt(pose.WeakR,1,tuning.tankHealth*resistance,.253f);
        tanks[2]=TankAt(pose.WeakCore,2,tuning.coreHealth*resistance,.321f);
        hull=gameObject.AddComponent<BoxCollider>();
        gameObject.layer=HullLayer;
        hull.center=new Vector3(0f,.072f,-.21f);
        hull.size=new Vector3(2.54f,1.41f,1.39f);
        ready=start+tuning.approachSeconds+.54f;
        lastSight=tuning.hover+Vector3.forward*8f;
        turbine=AudioFeedback.Instance.LiftRotor(transform);
        sight=gameObject.AddComponent<LineRenderer>();
        sight.useWorldSpace=true;sight.loop=false;sight.positionCount=2;
        var guide=Resources.Load<Shader>("Presentation/LockBeam");
        if(guide && guide.isSupported) targetingBeam=new Material(guide){name="H-41 targeting beam"};
        sight.sharedMaterial=targetingBeam?targetingBeam:Resources.Load<Material>("RuntimeSprites");
        sight.shadowCastingMode=ShadowCastingMode.Off;
        sight.receiveShadows=false;sight.numCapVertices=3;
        sight.enabled=false;
        lamp=new GameObject("Capacitor flash").AddComponent<Light>();
        lamp.transform.SetParent(transform,false);
        lamp.type=LightType.Point;
        lamp.color=new Color(1,.26f,.06f);
        lamp.range=6f;
        lamp.shadows=LightShadows.None;
        lamp.enabled=false;
        HUDController.Instance?.ShowMessage("H-41 吊运机  ·  先击破两侧红色散热罐",5.3f);
        HUDController.Instance?.Caption("吊运机接近",tuning.hover,2.2f,3);
    }
    private LiftTank TankAt(Transform anchor,int id,float hp,float radius)
    {
        var mount=new GameObject("Vulnerable "+id);
        mount.transform.SetParent(anchor,false);
        var result=mount.AddComponent<LiftTank>();
        result.Install(this,id,hp,radius);
        return result;
    }
    private Transform Socket=>weapon<0 ? pose.MuzzleL : weapon>0 ? pose.MuzzleR : pose.Muzzle;

    public bool ApplyDamage(DamageInfo damage)
    {
        if(!Active || MissionDirector.IsGameOver) return false;
        if(Time.time>=hintAt)
        {
            hintAt=Time.time+2.1f;
            HUDController.Instance?.ShowMessage(CoreExposed?"核心已暴露  ·  瞄准下部红色接口":"外壳可偏转弹丸  ·  击破两侧红色散热罐",2f);
        }
        return false;
    }

    public void Struck(LiftTank tank,DamageInfo damage)
    {
        hitAt=Time.time;
        if (!tank.Broken) return;
        BrokenMask|=1<<tank.Index;
        var location=tank.transform.position;
        CombatEffects.Instance?.Rupture(location,tank.Index==2);
        AudioFeedback.Instance?.LiftBreak(location,tank.Index==2);
        CancelCharge();
        stunUntil=Time.time+(CoreExposed?1.5f:1.02f);
        ready=stunUntil;
        if (tank.Index==2)
        {
            hull.enabled=false;
            fallAt=Time.time;
            fallOrigin=transform.position;
            fallHeading=transform.rotation;
            HUDController.Instance?.ShowMessage("核心失效  ·  注意坠落区域",2.15f);
        }
        else
        {
            HUDController.Instance?.ShowMessage(CoreExposed?"两侧冷却失效  ·  击破腹部核心":"冷却受损  ·  另一侧散热罐仍在运行",2.25f);
        }
    }

    public bool Divert(Vector3 source,Vector3 point)
    {
        if (!Active || (transform.position-source).sqrMagnitude>34f*34f || Time.time<stunUntil) return false;
        if (Physics.Linecast(source+Vector3.up*1.4f,pose.EyeFocus.position,RuntimeNavMeshBuilder.GeometryMask,
            QueryTriggerInteraction.Ignore)) return false;
        CancelCharge();
        freezeUntil=Time.time+tuning.jamSeconds;
        jam=point+Vector3.up*1.2f;
        Diversions++;
        ready=freezeUntil+.21f;
        return true;
    }

    private void Update()
    {
        if (!player || MissionDirector.IsGameOver || Time.deltaTime<=0f) return;
        float now=Time.time;
        if(Crashing) { Fall(now);return; }
        float t=now-start;
        float entrance=Mathf.Clamp01(t/tuning.approachSeconds);
        float wave=Mathf.Max(0,t-tuning.approachSeconds);
        var point=tuning.hover+new Vector3(tuning.travel*Mathf.Sin(.395f*wave),.35f*Mathf.Sin(wave*1.1f),.41f*Mathf.Sin(wave*.611f));
        transform.position=Vector3.Lerp(tuning.arrival,point,Mathf.SmoothStep(0,1,entrance));
        if(now>=nextPoll)
        {
            nextPoll=now+.08f;
            seen=Observe(out var observed);
            if (seen) {lastSight=observed;visibleAt=now;}
        }
        var goal=Diverted?jam:locked?lockedPoint:now-visibleAt<3f?lastSight:
            transform.position+Quaternion.Euler(0,Mathf.Sin(t*.8f)*83f,0)*Vector3.forward*10f;
        Vector3 planar=goal-transform.position;
        planar.y=0;
        if(planar.sqrMagnitude>.01f)
            transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(planar),Time.deltaTime*(Diverted?155f:91f));
        if(Active && now>=stunUntil && !Diverted) Attack(now);
        pose.Drive(goal,Charge,Mathf.Clamp01(1f-(now-hitAt)/.19f),BrokenMask,0f);
        turbine.volume=GameSettings.Current.effectsVolume*(.38f+.17f*Charge);
        turbine.pitch=.92f+.09f*Mathf.Sin(t*.83f)+.16f*Charge;
        if(IsCharging) ShowBeam();
        lamp.enabled=IsCharging || flashUntil>now;
        if(lamp.enabled)
        {
            lamp.transform.position=Socket.position;
            lamp.intensity=flashUntil>now?5.4f:Charge*1.8f;
        }
    }

    private bool Observe(out Vector3 contact)
    {
        contact=Vector3.zero;
        var eye=pose.EyeFocus.position;
        var top=player.PlayerCamera.transform.position;
        Vector3 dir=top-eye;
        if(dir.sqrMagnitude>tuning.SensorRadius*tuning.SensorRadius) return false;
        if (Physics.Raycast(eye,dir.normalized,out var hit,dir.magnitude+.28f,SightLayers,QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<PlayerController>()!=player) return false;
            contact=top;
            return true;
        }
        var sternum=top-Vector3.up*.36f;
        dir=sternum-eye;
        if(!Physics.Raycast(eye,dir.normalized,out hit,dir.magnitude+.28f,SightLayers,QueryTriggerInteraction.Ignore)
            || hit.collider.GetComponentInParent<PlayerController>()!=player) return false;
        contact=sternum;
        return true;
    }

    private void Attack(float now)
    {
        if (!IsCharging)
        {
            if(now<ready || !seen || Vector3.Angle(transform.forward,lastSight-transform.position)>54f) return;
            weapon=CoreExposed?0:-weapon;
            chargeAt=now;
            lockedPoint=lastSight;
            AudioFeedback.Instance?.LiftCharge(Socket.position);
            return;
        }
        float remaining=armTime-(now-chargeAt);
        if (!locked)
        {
            if(!seen) {CancelCharge();ready=now+.44f;return;}
            lockedPoint=lastSight;
            if(remaining<=tuning.cannonLock) locked=true;
        }
        if(remaining>0) return;
        Vector3 from=Socket.position;
        Vector3 dir=(lockedPoint-from).normalized;
        bool impact=Physics.Raycast(from,dir,out var hit,tuning.SensorRadius,SightLayers,QueryTriggerInteraction.Ignore);
        var end=impact?hit.point:from+dir*tuning.SensorRadius;
        bool direct=impact && hit.collider.GetComponentInParent<PlayerController>()==player;
#if UNITY_EDITOR || TIDE_QA
        ProbeShotOrigin=from;
        ProbeShotEnd=end;
        ProbeDirectHit=direct;
#endif
        if(direct)
        {
            float damage=(CoreExposed?tuning.finalDamage:tuning.damage)*damageFactor;
            player.ApplyDamage(new DamageInfo(damage,end,dir,gameObject));
        }
        if (impact && !direct) CombatEffects.Instance?.Impact(end,hit.normal,false,11);
        CombatEffects.Instance?.Beam(from,end);
        pose.Discharge(weapon);
        AudioFeedback.Instance?.EnemyBlast(from,true);
        flashUntil=now+.12f;
        Volleys++;
        CancelCharge();
        ready=now+(CoreExposed?tuning.coreRecovery:tuning.recovery);
    }

    private void ShowBeam()
    {
        var origin=Socket.position;
        Vector3 dir=(lockedPoint-origin).normalized;
        var end=Physics.Raycast(origin,dir,out var hit,tuning.SensorRadius,SightLayers,QueryTriggerInteraction.Ignore)
            ? hit.point:lockedPoint;
        sight.SetPosition(0,origin);
        sight.SetPosition(1,end);
        sight.startWidth=targetingBeam?.035f+Charge*.046f:.008f;
        sight.endWidth=targetingBeam?(locked?.044f:.025f):.003f;
        sight.startColor=locked?new Color(1f,.095f,.035f,.96f):new Color(1f,.50f,.09f,.65f);
        sight.endColor=sight.startColor;
        sight.enabled=true;
    }
    private void CancelCharge()
    {
        chargeAt=-1;
        locked=false;
        sight.enabled=false;
    }
    private void Fall(float now)
    {
        float t=Mathf.Clamp01((now-fallAt)/fallSeconds);
        float descent=Mathf.Clamp01(t/.72f);
        float ring=Mathf.Max(0,(t-.72f)/.28f);
        var floor=fallOrigin;
        floor.y=1.0f;
        transform.position=Vector3.Lerp(fallOrigin,floor,descent*descent)+Vector3.up*(Mathf.Sin(ring*Mathf.PI)*.14f);
        transform.rotation=fallHeading*Quaternion.Euler(0,Mathf.SmoothStep(0,23,t),0);
        pose.Drive(lastSight,0,0,7,t);
        turbine.pitch=Mathf.Max(.12f,1f-1.1f*t);
        turbine.volume=GameSettings.Current.effectsVolume*.55f*(1-t);
        lamp.enabled=false;
        if(!landed && descent>=1f)
        {
            landed=true;
            CombatEffects.Instance?.Rupture(transform.position+Vector3.down*.62f,true);
            AudioFeedback.Instance?.LiftBreak(transform.position,true);
        }
        if(t<1) return;
        turbine.Stop();
        operation.CompleteWarden();
        enabled=false;
    }
}
