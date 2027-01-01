using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Owns a single arena round, including its spawns, score and end condition.</summary>
[DefaultExecutionOrder(130)]
public sealed class MissionDirector : MonoBehaviour
{
    public static MissionDirector Instance {get;private set;}
    public static bool IsGameOver {get;private set;}
    public bool Victory {get;private set;}
    public int DisabledEnemies=>kills.Count;
    public float Duration=>finished>=0f?finished:Mathf.Max(0f,Time.time-started);
    public CombatEncounter Encounter {get;private set;}
    public TideOperation Tide {get;private set;}
    public CryoRecovery Cooling {get;private set;}
    public LiftWarden Warden {get;private set;}
    public bool BossActive=>Warden && !Cleared(LiftWarden.Serial);
    public bool RouteGateOpened=>station && !station.NorthGate.activeSelf;
    public bool SentriesOffline {get;private set;}
    public int Wave {get;private set;}
    public int Areas {get;private set;}
    public int WavesCleared {get;private set;}
    public int ActiveArea=>Mathf.Min(Areas,ArenaRules.Areas-1);
    public Vector3 CaptureCenter=>layout.Zone(ActiveArea);
    public float Capture {get;private set;}
    public bool InZone {get;private set;}
    public bool Contested {get;private set;}
    public bool Resting=>nextWaveAt>0f;
    public float RestTime=>Resting?Mathf.Max(0f,nextWaveAt-Time.time):0f;
    public int PendingSquads=>pending;
    public int EnemiesLeft=>(Encounter?Encounter.AliveCount:0) + (BossActive?1:0) +
        (MissionSession.Mode==ArenaMode.Sweep ? LiveTurrets+(MissionSession.AtDock && !Warden?1:0):0);
    internal ArenaRules.Points Breakdown=>new(DisabledEnemies,specials,Areas,WavesCleared,player?player.CurrentHealth:0,Duration,Victory);
    public int Score=>Breakdown.Total;
    public bool NewBest {get;private set;}
    public string RecordNotice {get;private set;}
    public string KillLabel {get;private set;}
    public int LiveTurrets
    {
        get
        {
            if(!Cooling || SentriesOffline)return 0;
            int sum=0;
            for(int i=0;i<2;i++)
            {
                var turret=Cooling.Sentry(i);
                if(turret && !turret.Disabled && !turret.PoweredDown)++sum;
            }
            return sum;
        }
    }
    private HeliosStation station;
    private PlayerController player;
    private ArenaLayout layout;
    private CaptureBoundary ring;
    private readonly HashSet<string> kills=new HashSet<string>(StringComparer.Ordinal);
    private float started,finished=-1,spawnAfter,nextWaveAt=-1,waitingSince,alertAt;
    private int pending,deployments,specials,seed;
    private bool ready,noticed,enteredArea;
    private SupplyLocker[] lockers;
    private void Awake()
    {
        Instance=this;
        IsGameOver=false;
        started=Time.time;
    }
    private void OnDestroy()
    {
        if(Instance!=this)return;
        Instance=null;
        IsGameOver=false;
        Time.timeScale=1;
    }
    public void RegisterRouteGate(HeliosStation deck)=>station=deck;
    public void BindCooling(CryoRecovery room){Cooling=room;room.Bind(this);}
    public void IsolateTurrets()=>SentriesOffline=true;
    public void BindWell(TideDeck deck)
    {
        Tide=deck.gameObject.AddComponent<TideOperation>();
        Tide.Bind(deck,this);
    }
    internal void Initialize(PlayerController pilot,CombatEncounter encounter,ArenaLayout positions)
    {
        player=pilot;
        Encounter=encounter;
        layout=positions;
        lockers=FindObjectsByType<SupplyLocker>();
        if(!MissionSession.Playing)return;
        seed=MissionSession.IsAutomated?17:UnityEngine.Random.Range(0,1650);
        started=Time.time;
        ready=true;
        if(MissionSession.Mode==ArenaMode.Survival)BeginWave();
        if(MissionSession.Mode==ArenaMode.Control)
        {
            ring=CaptureBoundary.Create(transform);
            BeginArea();
        }
        Debug.Log($"ARENA_READY map={MissionSession.MissionId} mode={MissionSession.Mode} level={MissionSession.Difficulty} enemies={EnemiesLeft} supplies={lockers.Length}");
    }

    private void BeginWave()
    {
        ++Wave;
        nextWaveAt=-1;
        Queue(ArenaRules.Squads(Wave));
        if(Wave==ArenaRules.Waves && MissionSession.AtDock)CallWarden();
        else HUDController.Instance?.ShowMessage($"第 {Wave} 波  /  {ArenaRules.Waves}    敌群接近",1.9f);
    }
    private void BeginArea()
    {
        Capture=0;
        enteredArea=InZone=Contested=false;
        ring.Place(CaptureCenter,Areas);
        Queue(Areas==0?1:2);
        HUDController.Instance?.ShowMessage($"{(char)('A'+Areas)} 区  ·  守住光圈，敌人进圈时占领暂停",2.5f);
    }
    private void Queue(int count)
    {
        pending=count;
        spawnAfter=Time.time+.2f;
        waitingSince=spawnAfter;
        noticed=false;
    }
    private void Deploy()
    {
        if(pending<=0 || Time.time<spawnAfter || (Tide && Tide.Lift.Moving))return;
        bool zone=MissionSession.Mode==ArenaMode.Control;
        if(zone && !ArenaWildlife.DispatchAllowed(Areas,pending,Duration,
            (player.transform.position-CaptureCenter).sqrMagnitude,Capture))return;
        Vector3 wanted=zone?CaptureCenter:player.transform.position;
        if(!NavMesh.SamplePosition(wanted,out var sample,1.8f,NavMesh.AllAreas))
        {
            if(!Tide || !NavMesh.SamplePosition(new Vector3(0,Tide.Lift.Up?TideDeck.Gallery:0,15.6f),out sample,3,NavMesh.AllAreas))
            {
                spawnAfter=Time.time+.45f;
                return;
            }
        }
        var points=layout.Entries(sample.position,seed+(deployments*43));
        var pattern=(deployments%2)==0?SquadFormation.Crossfire:SquadFormation.Escort;
        bool elite=(zone?Areas==2:Wave>=4) && pending==1;
        string id=(zone?"Point":"Wave")+deployments;
        bool beast=ArenaWildlife.Accompanies(MissionSession.MissionId,MissionSession.Mode,Wave,Areas,pending);
        int mantle=ArenaWildlife.MantleSlot(MissionSession.MissionId,MissionSession.Mode,Wave,Areas,pending);
        if(Encounter.TryDeploy(id,pattern,points,sample.position,elite,beast,mantle))
        {
            ++deployments;
            --pending;
            if(zone && Areas>0 && pending==0)
            {
                var first=Encounter.ActorCount>=CombatEncounter.SquadSize?
                    Encounter.ActorAt(Encounter.ActorCount-CombatEncounter.SquadSize):null;
                if(first)HUDController.Instance?.Caption("增援接近",first.transform.position,1.55f,2);
#if UNITY_EDITOR || TIDE_QA
                if(MissionSession.IsAutomated)Debug.Log($"SECTOR_DEFENSE area={Areas} capture={Capture:F3} entered={enteredArea} time={Duration:F2}");
#endif
            }
            spawnAfter=Time.time+ArenaWildlife.NextArrival(MissionSession.MissionId,zone,Areas);
            waitingSince=spawnAfter;
            alertAt=Time.time+.35f;
            noticed=false;
            return;
        }
        spawnAfter=Time.time+.48f;
        if(!noticed && Time.time-waitingSince>4f)
        {
            Debug.LogWarning($"ENTRY_DEFERRED {id} reason={Encounter.LastDeployFailure}");
            if(!zone)HUDController.Instance?.ShowMessage("前往开阔地带  ·  敌方小队正在重新集结",2f);
            noticed=true;
        }
    }

    private void Update()
    {
        if(!ready || !player || IsGameOver || ProductMenuController.IsPaused || Time.deltaTime<=0)return;
        switch(MissionSession.Mode)
        {
            case ArenaMode.Sweep:
                if(MissionSession.AtDock && !Warden && Encounter.AliveCount<=3)CallWarden();
                if(EnemiesLeft==0)Finish(true);
                break;
            case ArenaMode.Survival:
                if(Resting)
                {
                    if(Time.time>=nextWaveAt)BeginWave();
                    return;
                }
                Deploy();
                if(pending==0 && EnemiesLeft==0)
                {
                    WavesCleared=Wave;
                    if(Wave>=ArenaRules.Waves){Finish(true);return;}
                    nextWaveAt=Time.time+ArenaRules.RestSeconds;
                    Resupply();
                    HUDController.Instance?.ShowMessage("本波清除  ·  生命、弹药和投掷物已补充",2.5f);
                }
                else if(Time.time>=alertAt && Encounter.AliveCount>0)
                {
                    // Emit a short bearing, never a permanent wall-penetrating target lock.
                    NoiseSystem.Emit(player.transform.position,65,.94f,player.gameObject);
                    alertAt=Time.time+9.5f;
                }
                break;
            case ArenaMode.Control:
                Deploy();
                Occupy();
                break;
        }
    }

    private void Resupply()
    {
        player.Recover(MissionSession.Difficulty=="veteran"?18:32);
        player.Weapon.Resupply(0,55);
        player.Weapon.Resupply(1,11);
        player.Weapon.Resupply(2,5);
        player.Kit.Refill();
        foreach(var item in lockers)item.ResetStock();
    }
    private void Occupy()
    {
        var zone=CaptureCenter;
        InZone=ArenaRules.Inside(zone,player.transform.position);
        if(InZone)enteredArea=true;
        Contested=false;
        for(int i=0;i<Encounter.ActorCount;i++)
        {
            var enemy=Encounter.ActorAt(i);
            if(enemy && enemy.State!=EnemyState.Dead &&
                ArenaRules.Inside(zone,enemy.transform.position-Vector3.up*NavMeshMovementAgent.PivotHeight))
            { Contested=true;break; }
        }
        Capture=ArenaRules.Occupy(Capture,Time.deltaTime,InZone,Contested,ArenaRules.HoldSeconds(MissionSession.Difficulty));
        ring.Refresh(Capture,InZone,Contested);
        if(Capture<1f)return;
        AudioFeedback.Instance?.PlayRelayAt(zone+Vector3.up);
        ++Areas;
        if(Areas==ArenaRules.Areas){Finish(true);return;}
        Resupply();
        BeginArea();
    }

    private void CallWarden()
    {
        if(Warden || !MissionSession.AtDock)return;
        Warden=new GameObject(LiftWarden.Serial).AddComponent<LiftWarden>();
        Warden.Initialize(this,player);
    }
    public void CompleteWarden()
    {
        if(!Warden || !Warden.Crashing || !RecordDefeat(LiftWarden.Serial))return;
        specials+=4;
        KillLabel="H-41 吊运机";
        HUDController.Instance?.ShowMessage("重型吊运机已摧毁",2f);
    }
    public void OnPulse(Transform view)
    {
        if(!view || IsGameOver || !player)return;
        var origin=player.transform.position;
        var decoy=PulseProjection.Project(origin,view.forward,view.position.y-origin.y);
        if(Tide)Tide.Pulse(view);
        if(Cooling && Cooling.Divert(origin,decoy))
            HUDController.Instance?.ShowMessage("巡检锁定已打断",1.6f);
        if(BossActive && Warden.Divert(origin,decoy))
            HUDController.Instance?.ShowMessage("吊运机已转向诱饵",1.6f);
    }
    public bool Cleared(string id)=>kills.Contains(id);
    public bool RecordDefeat(string id)
    {
        if(IsGameOver || string.IsNullOrWhiteSpace(id) || !kills.Add(id))return false;
        KillLabel="巡检机";
        return true;
    }
    public void NotifyEnemyDefeated(EnemyAI unit)
    {
        if(!unit || unit.State!=EnemyState.Dead || !RecordDefeat(unit.name))return;
        KillLabel=unit.RoleLabel;
        if(unit.IsElite || unit.IsWildlife || unit.Archetype!=DroneRole.Patrol)++specials;
    }

    public void FailMission()=>Finish(false);
    private void Finish(bool success)
    {
        if(IsGameOver || !ready)return;
        finished=Mathf.Max(.01f,Time.time-started);
        IsGameOver=true;
        Victory=success;
        Time.timeScale=0f;
        AudioListener.pause=true;
        try
        {
            var records=ArenaRecords.Read(out string notice);
            NewBest=records.Record(MissionSession.MissionId,MissionSession.Mode,MissionSession.Difficulty,success,finished,Score);
            if(!records.Save(out _)) {notice="本局战绩未能写入磁盘";NewBest=false;}
            RecordNotice=notice;
        }
        catch(Exception error)
        {
            Debug.LogWarning("Score storage unavailable "+error.GetType().Name);
            RecordNotice="本局战绩无法保存";
            NewBest=false;
        }
        Debug.Log($"ARENA_FINISHED won={success} kills={DisabledEnemies} time={finished:0.00} score={Score}");
        ProductMenuController.Instance?.ShowResult(success);
    }
}
