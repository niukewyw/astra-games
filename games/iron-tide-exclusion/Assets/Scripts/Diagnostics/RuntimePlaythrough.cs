#if TIDE_QA
using System;
using UnityEngine;

// Single-player acceptance run. Only the regular OperatorInput callback controls
// the character. No fixture, command console, grants or restart after a death.
[DefaultExecutionOrder(205)]
public sealed partial class RuntimePlaythrough : MonoBehaviour
{
    private PlayerController player;
    private MissionDirector mission;
    private WeaponSystem gun;
    private TacticalKit kit;
    private bool started, done, wasReloading;
    private int hz=60, priorRate, frames, errors, reloads, changes, lastSlot, kills, lastShots, lastThrows;
    private readonly int[] shots=new int[3];
    private float priorStep, deadline, nextReport, health, distance;
    private string error="", task="boot";
    private Vector3 previous;
    private Vector3 Feet=>player.transform.position;
    private Camera Eye=>player.PlayerCamera;
    private Camera View=>shoulderRun?OperatorCamera.Display(player):Eye;
    private float Now=>mission.Duration;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-battleprobe")>=0)
            new GameObject("Operator playthrough").AddComponent<RuntimePlaythrough>();
    }
    private void OnEnable()
    {
        Application.logMessageReceived+=Observe;
        priorStep=Time.captureDeltaTime;
        deadline=Time.realtimeSinceStartup+180f;
    }
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        if(started && player)player.ProbeInput=null;
        if(started){Time.captureDeltaTime=priorStep;Application.targetFrameRate=priorRate;}
    }
    private void Observe(string text,string trace,LogType type)
    {
        if(done || type is not (LogType.Error or LogType.Exception or LogType.Assert))return;
        if(++errors==1)error=text;
    }
    private void Begin()
    {
        mission=MissionDirector.Instance;
        player=PlayerController.Instance;
        if(!mission || !mission.Encounter || !player || !player.PlayerCamera ||
           !player.Weapon || player.Weapon.SlotCount<3 || !player.Kit)return;
        if(player.ProbeInput!=null){Finish(false,"input_already_bound");return;}
        var args=Environment.GetCommandLineArgs();
        if(!ReadProfile(args)){Finish(false,"invalid_battletrial");return;}
        hardware=Array.IndexOf(args,"-battlehardware")>=0;
        handling=human || Array.IndexOf(args,"-battlehandling")>=0;
        deployField=Array.IndexOf(args,"-battleprojector")>=0;
        alternateShoulder=Array.IndexOf(args,"-battleswap")>=0;
        shoulderRun=alternateShoulder || Array.IndexOf(args,"-battleshoulder")>=0;
        if(shoulderRun)lastLeft=OperatorCamera.LeftShoulder;
        if(deployField && !player.Projector){Finish(false,"projector_missing");return;}
        if(hardware && (MissionSession.Mode!=ArenaMode.Sweep ||
            (!mission.Cooling && !MissionSession.AtDock))){Finish(false,"hardware_requires_helios_or_mare_sweep");return;}
        int index=Array.IndexOf(args,"-battlehz");
        if(index>=0 && (index+1>=args.Length || !int.TryParse(args[index+1],out hz) ||
                        hz is not (30 or 60 or 120))){Finish(false,"invalid_battlehz");return;}
        gun=player.Weapon;
        kit=player.Kit;
        lastSlot=gun.CurrentSlot;
        health=player.CurrentHealth;
        previous=Feet;
        PlanWalk();
        priorRate=Application.targetFrameRate;
        Time.captureDeltaTime=1f/hz;
        Application.targetFrameRate=-1;
        started=true;
        player.ProbeInput=ReadInput;
        Debug.Log("BATTLE_BEGIN "+Header+" "+Status());
        if(metrics)MeasurePressure();
        nextReport=4f;
    }
    private string Header=>$"map={MissionSession.MissionId} mode={MissionSession.Mode} level={MissionSession.Difficulty} hz={hz}"+
        $" handling={handling} hardware={hardware} projector={deployField}"+
        (metrics?$" metrics=True human={human} trial={trial}":"")+
        (shoulderRun?$" shoulder=True swap={alternateShoulder}":"");
    private string Status()
    {
        if(!started)return "stage=boot";
        if(!mission || !player || !gun || !kit)return $"stage={task} pos={previous:F2} frames={frames} operator_lost";
        return $"t={Now:F2} frames={frames} stage={task} pos={Feet:F2} hp={player.CurrentHealth:F1} walked={distance:F1}"+
            $" kills={mission.DisabledEnemies} left={mission.EnemiesLeft} target={contactName} goal={routeName} waypoint={waypoint:F2}"+
            $" slot={gun.CurrentSlot} ammo={gun.MagazineAmmo}/{gun.ReserveAmmo} shots={gun.Shots} hits={gun.Hits}"+
            $" bySlot={shots[0]}/{shots[1]}/{shots[2]} changes={changes} reloads={reloads} pulses={gun.PulseCount}"+
            $" throws={kit.Thrown} arcs={kit.Suppressions} lures={kit.Lures} slashes={kit.Slashes} strikes={kit.Strikes}"+
            $" lift={rodeLift} wave={mission.Wave} zones={mission.Areas} recoveries={recoveries}"+
            $" damage={taken:F1} wounds={wounds} dodges={sidesteps}"+
            (handling?$" notices={notices.Count} offscreen={offscreen} charges={ramSignals} marks={markSignals}":"")+
            (hardware?$" magneticHardware={hardwareHits} markedKills={hardwareKills} parts={finishedParts}":"")+
            (deployField?" "+FieldStatus():"")+
            (shoulderRun?$" lens={LensName} swaps={swaps} eyeReturns={fallbacks}":"");
    }
    private void Finish(bool pass,string why)
    {
        if(done)return;
        done=true;
        if(started && player)player.ProbeInput=null;
        if(started && metrics)ReportPressure();
        if(started && shoulderRun)ReportShoulder(pass);
        string line=$"{Header} reason={why} errors={errors} "+Status();
        if(pass)Debug.Log("BATTLE_PASS "+line);
        else
        {
            if(mission && mission.Encounter)
                for(int i=0;i<mission.Encounter.ActorCount;i++)
                {
                    var actor=mission.Encounter.ActorAt(i);
                    if(actor && actor.State!=EnemyState.Dead)
                        Debug.Log($"BATTLE_REMAINING {actor.name} role={actor.Archetype} hp={actor.CurrentHealth:F0} pos={actor.transform.position:F2}");
                }
            Debug.LogError("BATTLE_FAIL "+line);
        }
        if(pass && TryDebrief())return;
        Application.Quit(pass?0:1);
    }
    private void Update()
    {
        if(done)return;
        try
        {
            if(errors>0){Finish(false,"engine_error "+error);return;}
            if(Time.realtimeSinceStartup>deadline){Finish(false,"wall_timeout");return;}
            if(!started){Begin();return;}
            if(!mission || !player || !gun || !kit){Finish(false,"operator_lost");return;}
            Vector3 step=Feet-previous;
            previous=Feet;
            distance+=Flat(step).magnitude;
            if(step.magnitude>1f){Finish(false,"position_discontinuity");return;}
            if(shoulderRun)MeasureShoulder();
            if(gun.CurrentSlot!=lastSlot){++changes;lastSlot=gun.CurrentSlot;}
            if(gun.Shots>lastShots)
            {
                shots[lastSlot]+=gun.Shots-lastShots;lastShots=gun.Shots;
                if(hardware && gun.IsMagnetic && !VerifyHardware())return;
            }
            bool reload=gun.Reloading;
            bool loaded=wasReloading && !reload && gun.MagazineAmmo>beforeLoad && loadSlot==lastSlot;
            if(!wasReloading && reload){beforeLoad=gun.MagazineAmmo;loadSlot=lastSlot;}
            if(loaded)++reloads;
            wasReloading=reload;
            if(health>player.CurrentHealth){taken+=health-player.CurrentHealth;++wounds;}
            if(metrics)MeasurePressure();
            if(deployField)ObserveField();
            if(handling && lastArc!=kit.Suppressions)
            {
                lastArc=kit.Suppressions;
                Debug.Log($"BATTLE_ARC t={Now:F2} suppressions={lastArc} stage={task} target={contactName}");
            }
            if(health!=player.CurrentHealth || lastThrows!=kit.Thrown || kills!=mission.DisabledEnemies || loaded || Now>=nextReport)
            {
                Debug.Log("BATTLE_STEP "+Status());
                nextReport=Now+4f;
                health=player.CurrentHealth;lastThrows=kit.Thrown;kills=mission.DisabledEnemies;
            }
            if(MissionDirector.IsGameOver)
            {
                bool victory=mission.Victory && frames>0 && distance>2f && gun.Shots>0 && player.CurrentHealth>0f;
                if(victory && shoulderRun && (thirdShots==0 || lostViewFrames!=0 || swaps!=swapPresses ||
                   (alternateShoulder && (swaps==0 || leftFrames==0 || rightFrames==0))))
                {
                    Finish(false,"insufficient_shoulder_coverage");
                    return;
                }
                if(victory && hardware && (hardwareKills==0 || finishedParts!=(MissionSession.AtDock?7:3)))
                {
                    Finish(false,"insufficient_hardware_coverage");
                    return;
                }
                if(victory && deployField && (player.Projector.Placements<1 || player.Projector.Strikes<1))
                {
                    Finish(false,"insufficient_projector_coverage");
                    return;
                }
                Finish(victory,victory?"victory":mission.Victory?"incomplete_run":"defeat");
            }
            else if(Now>240f)Finish(false,"match_timeout");
        }
        catch(Exception ex){Finish(false,"update "+ex);}
    }
    private int beforeLoad,loadSlot;
    private static Vector3 Flat(Vector3 v)=>new Vector3(v.x,0f,v.z);
    private OperatorInput ReadInput()
    {
        if(done || !started || MissionDirector.IsGameOver)return default;
        try
        {
            ++frames;
            Scan();
            if(hardware)ObserveHardware();
            var wish=Navigate(out Vector3 lookAt,out OperatorAction action);
            Act(ref wish,ref lookAt,ref action);
            Vector3 delta=lookAt-Eye.transform.position;
            float yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
            float pitch=-Mathf.Atan2(delta.y,Flat(delta).magnitude)*Mathf.Rad2Deg;
            Vector2 look=new Vector2(Mathf.DeltaAngle(player.Yaw,yaw),-Mathf.DeltaAngle(player.Pitch,pitch));
            if(shoulderRun)ReadShoulder(lookAt,ref look,ref action);
            look=human?ManualLook(look):Vector2.ClampMagnitude(look,(handling?TurnRate:300f)*Time.deltaTime);
            Vector3 local=Quaternion.Euler(0f,-player.Yaw-look.x,0f)*wish;
            return new OperatorInput(new Vector2(local.x,local.z),look,action);
        }
        catch(Exception ex){Finish(false,"input "+ex);return default;}
    }
}
#endif
