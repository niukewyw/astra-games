using UnityEngine;
using UnityEngine.AI;
using static SentinelTactics;

public enum DroneRole { Patrol, Ram, Mortar, Mender }
internal enum DronePhase { Idle, Brace, Rush, Mark, Link, Recover }

// Role-specific actions use the same sight, sound, deployment and
// health as the rest of the encounter. A role is distinct from squad duty.
public sealed partial class EnemyAI
{
    private const float RamRange=7.2f, RamSpeed=10.4f, RamWarning=.78f;
    private const float RepairRadius=8f, RepairLead=.58f, RepairBeat=.32f;
    private const int RepairCapacity=3;
    public DroneRole Archetype { get; private set; }
    public string RoleLabel => IsMantle?"盾鳐":IsCinder?"熔甲虫":Archetype switch
    {
        DroneRole.Ram=>"冲撞猎犬",
        DroneRole.Mortar=>"迫击炮机",
        DroneRole.Mender=>"维修机",
        _=>Type==EnemyType.Guardian?"重装守卫":"巡察机"
    };
    public bool SkillActive => MantleThreat || CinderThreat || Skill!=DronePhase.Idle && Skill!=DronePhase.Recover;
    public float SkillProgress => IsMantle?MantleProgress:IsCinder?CinderProgress:Skill==DronePhase.Idle ? 0f :
        Mathf.Clamp01((Time.time-skillAt)/Mathf.Max(.01f,skillDuration));
    public bool GroundDanger => player && ((Skill==DronePhase.Mark && shellPlan.Threatens(player)) ||
        (flying && flying.Threatens(player)));
    public static bool IncomingMortar(PlayerController actor) => actor && DroneShell.DangerAt(actor);
    public string SkillWarning
    {
        get
        {
            if(!player || player.CurrentHealth<=0 || ProductMenuController.IsPaused || MissionDirector.IsGameOver)return "";
            if(IsMantle)return MantleDanger?"压波  ·  横移或后撤":"";
            if(CinderThreat)return "扑咬  ·  横移或后撤";
            if(GroundDanger)return "迫击  ·  离开落点";
            if((Skill==DronePhase.Brace || Skill==DronePhase.Rush) && InRushLane())
                return "冲撞  ·  横移";
            return "";
        }
    }
    internal DronePhase Skill { get; private set; }
    private Vector3 RepairSocket => Bracer!=null ? BodyPoint : transform.position+Vector3.up*.18f;
    internal Vector3 SkillPoint => Skill==DronePhase.Link && recipient ? recipient.RepairSocket : skillPoint;
    internal Vector3 SkillOrigin => droneRig && droneRig.Outlet ? droneRig.Outlet.position :
        transform.position+Vector3.up*.144f+transform.forward*.354f;
    internal float SkillRange => rushLeft+(Archetype==DroneRole.Ram?BracerContact.ExtraReach:0f);
    internal Vector3 RushAxis => lane;
    internal int RepairPacks => RepairCapacity-links;
    internal DroneArc PlannedArc => shellPlan;
    private float skillAt,skillDuration,nextSkill,nextLinkScan,rushLeft,repairAt;
    private int links,repairTicks;
    private Vector3 skillPoint,lane;
    private EnemyAI recipient;
    private DroneArc shellPlan;
    private DroneShell flying;
    private Collider[] repairSearch;
    private NavMeshAgent navigator;
    private DroneRig droneRig;
    internal BracerContact Bracer => Archetype==DroneRole.Ram && droneRig ? droneRig.Bracer : null;

    public void SetRole(DroneRole role)
    {
        if(!initialized || IsWildlife || State==EnemyState.Dead || Archetype==role)return;
        if(Archetype!=DroneRole.Patrol || (uint)role>(uint)DroneRole.Mender)return;
        Archetype=role;
        if(role==DroneRole.Ram)navigator=GetComponent<NavMeshAgent>();
        if(role==DroneRole.Mender)repairSearch=new Collider[64];
        droneRig=gameObject.AddComponent<DroneRig>();
        droneRig.Bind(this);
    }

    private void Phase(DronePhase phase,float now,float seconds)
    {
        Skill=phase;
        skillAt=now;
        skillDuration=seconds;
        movement.Stop();
    }

    private void DisarmSkill()
    {
        Skill=DronePhase.Idle;
        recipient=null;
    }

    private void InterruptSkill(float now)
    {
        if(!SkillActive)return;
#if TIDE_QA || UNITY_EDITOR
        ++SkillInterrupts;
#endif
        RecoverSkill(now,.65f);
    }

    private void RecoverSkill(float now,float pause)
    {
        Phase(DronePhase.Recover,now,pause);
        recipient=null;
        contact.LoseSight();
        readyAt=Mathf.Max(readyAt,now+pause);
        nextSkill=Mathf.Max(nextSkill,now+pause+.15f);
        scanAt=now+pause;
    }

    // Called before the perception scan. Once a lane or landing point is
    // committed the player is free to leave it. No updates can retarget it.
    private bool UpdateSkill(float now)
    {
        bool elapsed=now-skillAt>=skillDuration;
        switch(Skill)
        {
            case DronePhase.Recover:
                if(!elapsed)return true;
                DisarmSkill();
                break;
            case DronePhase.Brace:
                Face(lane);
                if(elapsed)
                {
                    Phase(DronePhase.Rush,now,rushLeft/RamSpeed+.1f);
                    AudioFeedback.Instance?.DroneLaunch(transform.position,false);
                }
                return true;
            case DronePhase.Rush:
                if(elapsed || !AdvanceRush())RecoverSkill(now,1.36f);
                return true;
            case DronePhase.Mark:
                Face(skillPoint-transform.position);
                if(elapsed)
                {
                    flying=DroneShell.Launch(shellPlan,player,this);
                    AudioFeedback.Instance?.DroneLaunch(shellPlan.Start,true);
                    nextSkill=now+4.65f;
                    RecoverSkill(now,.68f);
                }
                return true;
            case DronePhase.Link:
                UpdateRepair(now);
                return true;
        }
        if(Archetype!=DroneRole.Mender || links>=RepairCapacity || IsWindingUp ||
            now<readyAt || now<nextSkill || now<nextLinkScan)return false;
        nextLinkScan=now+.28f;
        recipient=FindRecipient();
        if(!recipient)return false;
        ++links;
        maneuver=Maneuver.None;
        repairTicks=0;
        repairAt=now+RepairLead;
        Phase(DronePhase.Link,now,RepairLead+2*RepairBeat);
        DroneCue();
        return true;
    }

    private void DroneCue()
    {
        AudioFeedback.Instance?.DroneTell(transform.position,Archetype);
#if TIDE_QA || UNITY_EDITOR
        ++SkillWarnings;
#endif
    }

    private bool BeginAttackSkill(float now)
    {
        if(Archetype==DroneRole.Mender || IsWindingUp || !contact.Visible)return false;
        Vector3 delta=Flat(contact.Position-transform.position);
        float distance=delta.magnitude;
        bool aligned=distance>.01f && Vector3.Dot(delta/distance,transform.forward)>.95f;
        bool ready=aligned && now>=nextSkill && now>=readyAt;
        if(Archetype==DroneRole.Mortar)
        {
            if(!ready || distance<4.5f || distance>tuning.WeaponRange || !HasFireSight())return false;
            nextSkill=now+.45f;
            Vector3 outlet=droneRig && droneRig.Outlet ? droneRig.Outlet.position :
                transform.position+Vector3.up*1.22f+transform.forward*.30f;
            if(!TacticalImpact.Clear(Eye,outlet) || !DroneArc.Plan(outlet,contact.Position,this,out shellPlan))
                return false;
            maneuver=Maneuver.None;
            skillPoint=shellPlan.End;
            Phase(DronePhase.Mark,now,.86f);
            DroneCue();
            return true;
        }
        // A ram has no ranged weapon. Pursue the last observed position
        // through the ordinary movement adapter until a clear lane opens.
        if(Archetype!=DroneRole.Ram)return false;
        maneuver=Maneuver.None;
        if(now<deploymentEndsAt) { movement.Stop(); return true; }
        float elevation=player.transform.position.y+NavMeshMovementAgent.PivotHeight-transform.position.y;
        if(ready && distance<=RamRange && Mathf.Abs(elevation)<.8f && HasFireSight())
        {
            lane=delta/distance;
            if(CanBrace(distance,elevation))
            {
                // Preserve the old painted endpoint and earliest frontal
                // contact time despite the longer chassis and moving pads.
                rushLeft=Mathf.Min(RamRange+.7f,distance+1.25f)-BracerContact.ExtraReach;
                skillPoint=transform.position+lane*SkillRange;
                Phase(DronePhase.Brace,now,RamWarning+BracerContact.ExtraReach/RamSpeed);
                DroneCue();
                return true;
            }
            nextSkill=now+.1f;
        }
        if(distance>1.18f)FollowContact(now,1f);
        else movement.Stop();
        return true;
    }

    private bool CanBrace(float distance,float elevation)
    {
        var from=transform.position;
        var motor=player.GetComponent<CharacterController>();
        if(Bracer==null || !BracerContact.CanReach(from,BodyPoint,motor))return false;
        float grade=elevation/distance;
        if(!Bracer.Sweep(from,lane,grade,distance,out var blocker,out float travel,out _) ||
            (blocker && blocker.GetComponentInParent<PlayerController>()!=player))return false;
        if(travel>.001f && navigator && navigator.isActiveAndEnabled && navigator.isOnNavMesh &&
            navigator.Raycast(from+lane*travel+Vector3.up*(grade*travel-NavMeshMovementAgent.PivotHeight),out _))return false;
        return BracerContact.Connected(from,lane,distance);
    }

    private bool InRushLane()
    {
        Vector3 offset=Flat(player.transform.position-transform.position);
        float depth=Vector3.Dot(offset,lane);
        float radius=player.GetComponent<CharacterController>().radius+.38f;
        return depth>=-.05f && depth<SkillRange+radius && (offset-depth*lane).sqrMagnitude<=radius*radius &&
            Mathf.Abs(player.transform.position.y+NavMeshMovementAgent.PivotHeight-transform.position.y)<.9f &&
            TacticalImpact.Clear(BodyPoint,player.GetComponent<CharacterController>().bounds.center);
    }

    private bool AdvanceRush()
    {
        float step=Mathf.Min(rushLeft,RamSpeed*Time.deltaTime);
        // Even on long frames, sweep the actual grade of each section.
        // No damage until the hull can move to the legal contact position.
        var at=transform.position;
        Collider obstruction=null;
        Vector3 impact=default;
        float moved=0f;
        while(step>.0001f)
        {
            float slice=Mathf.Min(BracerContact.Slice,step);
            if(!BracerContact.Support(at,lane,slice,out var proposed,out float grade))return false;
            if(!Bracer.Sweep(at,lane,grade,slice,out obstruction,out float clearance,out impact))return false;
            float advance=obstruction?Mathf.Max(0f,clearance-.018f):slice;
            at=Vector3.Lerp(at,proposed,advance/slice);
            moved+=advance;
            if(obstruction)break;
            step-=slice;
        }
        if(!navigator)navigator=GetComponent<NavMeshAgent>();
        if(navigator && navigator.isActiveAndEnabled && navigator.isOnNavMesh)
        {
            if(moved>.001f && navigator.Raycast(at-Vector3.up*NavMeshMovementAgent.PivotHeight,out _))return false;
            navigator.Move(at-transform.position);
        }
        else transform.position=at;
        rushLeft-=moved;
        if(obstruction && obstruction.GetComponentInParent<PlayerController>()==player)
        {
            var motor=player.GetComponent<CharacterController>();
            var point=motor.bounds.center;
            var gap=Flat(motor.transform.position-at);
            float radius=motor.radius+BracerContact.NoseReach+.024f;
            var chest=at+Vector3.up*(.61f-NavMeshMovementAgent.PivotHeight);
            if(gap.sqrMagnitude<=radius*radius && InRushLane() && BracerContact.CanReach(at,chest,motor) &&
                BracerContact.Connected(at,lane,Vector3.Dot(gap,lane)) &&
                player.ApplyDamage(new DamageInfo(tuning.Damage*2.5f,point,lane,gameObject)))
            {
#if TIDE_QA || UNITY_EDITOR
                ++SkillImpacts;
#endif
                TacticalSignals.Contact(point,-lane,true,5);
            }
            return false;
        }
        if(obstruction)
        {
            TacticalSignals.Contact(impact,-lane,false,5);
            return false;
        }
        return rushLeft>.005f;
    }

    private bool CanRepair(EnemyAI ally)
    {
        if(!ally || ally==this || !ally.isActiveAndEnabled || !ally.initialized || ally.player!=player ||
            ally.State==EnemyState.Dead || ally.IsWildlife || ally.Archetype==DroneRole.Mender || ally.CurrentHealth>=ally.MaxHealth)return false;
        Vector3 start=SkillOrigin,end=ally.RepairSocket;
        return (end-start).sqrMagnitude<=RepairRadius*RepairRadius && !TacticalImpact.Embedded(start) &&
            TacticalImpact.Clear(transform.position,start) && TacticalImpact.Clear(start,end);
    }

    private EnemyAI FindRecipient()
    {
        int hits=Physics.OverlapSphereNonAlloc(transform.position,RepairRadius+.55f,repairSearch,
            PlayerController.QueryMask & ~RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore);
        EnemyAI result=null;
        float best=0f;
        for(int i=0;i<hits;i++)
        {
            var ally=repairSearch[i].GetComponentInParent<EnemyAI>();
            if(!CanRepair(ally))continue;
            float need=1f-ally.CurrentHealth/ally.MaxHealth;
            if(need<=best)continue;
            best=need;
            result=ally;
        }
        return result;
    }

    private void UpdateRepair(float now)
    {
        if(!CanRepair(recipient)) { InterruptSkill(now); return; }
        Face(recipient.transform.position-transform.position);
        if(now<repairAt)return;
        recipient.CurrentHealth=Mathf.Min(recipient.MaxHealth,recipient.CurrentHealth+8f);
        ++repairTicks;
        repairAt+=RepairBeat;
        AudioFeedback.Instance?.KitSwitch(SkillPoint);
        if(repairTicks<3 && recipient.CurrentHealth<recipient.MaxHealth)return;
        nextSkill=now+4.5f;
        RecoverSkill(now,.42f);
    }

#if TIDE_QA || UNITY_EDITOR
    internal int SkillWarnings { get; private set; }
    internal bool CanRepairForProbe(EnemyAI ally)=>CanRepair(ally);
    internal int SkillInterrupts { get; private set; }
    internal int SkillImpacts { get; private set; }
    internal void CountShellImpact() => ++SkillImpacts;
    internal bool HasShell => flying;
#endif
}
