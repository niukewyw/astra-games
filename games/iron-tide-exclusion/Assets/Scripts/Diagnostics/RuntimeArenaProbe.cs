#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Exercises real encounter assembly, damage routing, victory and file round trips.
// The matrix deliberately drives damage and visits grounded checkpoints. The
// separate play-through drives normal controls and never uses those shortcuts.
[DefaultExecutionOrder(270)]
internal sealed class RuntimeArenaProbe : MonoBehaviour
{
    private MissionDirector round;
    private PlayerController player;
    private OperatorAction buttons;
    private bool lift,all,failed;
    private int errors,finished;
    private string activity="entry";
    private float deadline;
    private static readonly string[] Args=Environment.GetCommandLineArgs();
    private static bool Option(string arg)=>Array.IndexOf(Args,arg)>=0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Attach()
    {
        if(!Option("-arenaprobe") && !Option("-liftprobe"))return;
        var host=new GameObject("Round audit");
        DontDestroyOnLoad(host);
        host.AddComponent<RuntimeArenaProbe>();
    }
    private void OnEnable()=>Application.logMessageReceived+=Observe;
    private void OnDisable()=>Application.logMessageReceived-=Observe;
    private void Observe(string message,string trace,LogType kind)
    {
        if(kind is LogType.Error or LogType.Exception or LogType.Assert)++errors;
    }
    private static void Require(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException(message);
    }
    private void Fail(string reason)
    {
        if(failed)return;
        failed=true;
        Debug.LogError($"ARENA_FAIL map={MissionSession.MissionId} mode={MissionSession.Mode} level={MissionSession.Difficulty} stage={activity} errors={errors} completed={finished} reason={reason}");
        Application.Quit(1);
    }

    private IEnumerator Start()
    {
        lift=Option("-liftprobe");
        all=Option("-matrix");
        deadline=Time.realtimeSinceStartup+(all ? 580:100);
        var run=Exercise();
        while(!failed)
        {
            bool more;
            try {more=run.MoveNext();}
            catch(Exception issue){Fail(issue.ToString());yield break;}
            if(errors!=0 || Time.realtimeSinceStartup>deadline){Fail("logged error or timeout");yield break;}
            if(!more)
            {
                Debug.Log($"ARENA_PASS completed={finished} lift={lift} matrix={all} errors={errors}");
                Application.Quit(0);
                yield break;
            }
            yield return null;
        }
    }

    private IEnumerator Exercise()
    {
        int count=all?ArenaRecords.Count:1;
        Time.captureDeltaTime=1f/30f;
        for(int match=0;match<count;match++)
        {
            string map=all?MissionSession.MapAt(match/9):MissionSession.MissionId;
            string level=all?MissionSession.LevelAt(match%3):MissionSession.Difficulty;
            var mode=all?(ArenaMode)(match/3%3):MissionSession.Mode;
            if(match!=0 || map!=MissionSession.MissionId || level!=MissionSession.Difficulty || mode!=MissionSession.Mode)
            {
                activity="redeploy";
                var last=round;
                Require(MissionSession.Deploy(map,mode,level),"travel refused");
                for(int i=0;i<100 && (MissionDirector.Instance==last || !MissionDirector.Instance);i++)yield return null;
                Require(MissionDirector.Instance && MissionDirector.Instance!=last,"arena did not change");
            }
            yield return null;
            yield return null;
            Application.targetFrameRate=-1;
            player=PlayerController.Instance;
            round=MissionDirector.Instance;
            activity="spawn";
            Require(MissionSession.Playing && !MissionDirector.IsGameOver && !ProductMenuController.IsPaused,"not playing");
            Require(round && player && round.Encounter && player.Kit && player.Weapon,"missing runtime");
            Require(RuntimeNavMeshBuilder.Instance.IsBuilt,"missing navigation");
            Require(MissionSession.MissionId==map && MissionSession.Mode==mode && MissionSession.Difficulty==level,"selection lost");
            Require(NavMesh.SamplePosition(player.transform.position,out _,2,NavMesh.AllAreas),"spawn is off the floor");
            Require(FindObjectsByType<SupplyLocker>().Length>=1,"no supply lockers");
            Require(player.Weapon.SlotCount==3,"missing firearms");
            player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,buttons);
            player.SetProbeProtection(150f);
            if(Option("-mechanisms"))
            {
                Require(!all && !lift && mode==ArenaMode.Sweep && (MissionSession.AtForge || round.Cooling),
                    "mechanisms needs a single station or forge sweep");
                var controls=MissionSession.AtForge?CheckHeat():CheckIsolation();
                while(controls.MoveNext())yield return null;
                ++finished;
                yield break;
            }
            if(lift)
            {
                var travel=Travel();
                while(travel.MoveNext())yield return null;
                ++finished;
                yield break;
            }
            if(mode==ArenaMode.Sweep)
            {
                Require(round.Encounter.ActorCount==(map==MissionSession.StationId?6:8),"wrong patrol size");
                Require(round.EnemiesLeft==(MissionSession.AtDock?9:8),"wrong initial counter");
            }
            else Require(round.PendingSquads>0 && round.EnemiesLeft==0,"opening wave must be deferred");
            if(MissionSession.AtStratus)
                Require(Assigned("Updraft") && StratusCatalyst.Instance,"no collector or wind bus");
            else Require(!Assigned("Updraft") && !StratusCatalyst.Instance,"cross-map collector state");
            if(MissionSession.AtBathyal)
                Require(Assigned("Sounding") && BathyalWinch.Instance && !BathyalWinch.Instance.Raised,"missing winch or ocean bus");
            else Require(!Assigned("Sounding") && !BathyalWinch.Instance,"cross-map winch state");
            var old=ArenaRecords.Read(out string note).Get(map,mode,level);
            Require(note=="","records "+note);
            var run=Match();
            while(run.MoveNext())yield return null;
            activity="record";
            var saved=ArenaRecords.Read(out note).Get(map,mode,level);
            Require(round.Victory && MissionDirector.IsGameOver && Time.timeScale==0 && AudioListener.pause,"victory didn't pause");
            Require(saved.wins==old.wins+1 && saved.attempts==old.attempts+1 && saved.highScore==Math.Max(old.highScore,round.Score) &&
                saved.fastest>0 && saved.fastest<=round.Duration+.01f && note=="","save/score mismatch "+note);
            if(mode==ArenaMode.Control)Require(round.Areas==3 && round.Capture>=1 && round.Encounter.WavesDeployed==5,"control incomplete");
            if(mode==ArenaMode.Survival)Require(round.WavesCleared==5 && round.Encounter.WavesDeployed==8,"survival incomplete");
            if(mode!=ArenaMode.Control && MissionSession.AtDock)Require(round.Cleared(LiftWarden.Serial),"warden credit");
            int kills=mode==ArenaMode.Survival?24:mode==ArenaMode.Control?15:8;
            if(MissionSession.AtDock && mode!=ArenaMode.Control)++kills;
            Require(round.DisabledEnemies==kills,$"credited {round.DisabledEnemies}/{kills}");
            ++finished;
            Debug.Log($"ROUND_VERIFIED {map} {mode} {level} kills={round.DisabledEnemies} score={saved.highScore} duration={saved.fastest:F2}");
        }
        if(!all)yield break;
        var book=ArenaRecords.Read(out string warning);
        Require(warning=="","bad book");
        for(int i=0;i<count;i++)Require(book.Get(MissionSession.MapAt(i/9),(ArenaMode)(i/3%3),MissionSession.LevelAt(i%3)).wins==1,"record overwritten");
    }

    private static bool Assigned(string clip)
    {
        foreach(var voice in AudioFeedback.Instance.GetComponentsInChildren<AudioSource>())
            if(voice.clip && voice.clip.name==clip)return true;
        return false;
    }

    // Static test stations set up the sight line. Interaction itself is driven through the same
    // frame, ray, reach and collision mask as E. This suite does not claim unaided travel.
    private IEnumerator CheckIsolation()
    {
        var hall=round.Cooling;
        Require(hall && !hall.Ready && !hall.Online && round.LiveTurrets==2,"station state");
        foreach(var device in new[]{hall.Exchange,hall.Feed,hall.Drain,hall.Exchange})
        {
            activity="regulator "+device.name;
            var t=device.transform;
            Vector3 stand=t.TransformPoint(0,.06f,1.79f);
            Vector3 target=t.TransformPoint(0,.96f,.36f);
            Vector3 look=(target-(stand+Vector3.up*1.62f)).normalized;
            float yaw=Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
            float pitch=-Mathf.Asin(look.y)*Mathf.Rad2Deg;
            if(!hall.Ready && device.Terminal)player.ResumeAt(stand,yaw,pitch,40f);
            else player.ReturnToFloor(stand,yaw,pitch);
            player.SetProbeProtection(45f);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            Require(hall.Inside,"apparatus not in the loop");
            Require(Physics.Raycast(OperatorCamera.SightRay(player,3.2f),out var hit,3.2f,PlayerController.QueryMask,
                    QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<CryoRegulator>()==device,
                    "no line of sight to "+device.name+" hit="+(hit.collider?hit.collider.name:"none"));
            buttons=OperatorAction.Interact;
            yield return null;
            buttons=0;
            yield return null;
            if(device.Terminal)
            {
                Require(hall.Online==hall.Ready,"breaker bypass");
                if(!hall.Ready)
                    Require(!Assigned("MeterClasp") && round.LiveTurrets==2,"premature feedback");
                continue;
            }
            Require(device.Turning && !device.Open && Assigned("ValveStroke"),"wheel did not start");
            int state=hall.State;
            for(int i=0;i<34 && device.Turning;i++)yield return null;
            Require(device.Open && hall.State==(state|device.Branch) && Assigned("StopCock"),"no physical stop");
            float hp=player.CurrentHealth;
            buttons=OperatorAction.Interact;
            yield return null;
            buttons=0;
            yield return null;
            Require(!device.Turning && player.CurrentHealth==hp,"repeat triggered another heal");
        }
        Require(hall.Online && round.LiveTurrets==0 && hall.Sentry(0).PoweredDown && hall.Sentry(1).PoweredDown,
            "overhead heads still active");
        Require(Assigned("MeterClasp") && Mathf.Abs(player.CurrentHealth-76f)<.001f,"breaker clasp or healing");
        Debug.Log("STATION_INTERACTION valves=2 blocked=true breaker=true sentries=0 hp=76 cues=3");
    }

    private IEnumerator CheckHeat()
    {
        var vent=FindAnyObjectByType<ForgeHeat>();
        Require(vent && vent.Bridge && vent.Current==ForgeHeat.Stage.Cold,"missing bridge");
        activity="grating alert";
        // Remove combat from this fixture. Keep the controller, thermal damage and gate timing live.
        for(int i=0;i<round.Encounter.ActorCount;i++)
            round.Encounter.ActorAt(i).gameObject.SetActive(false);
        player.ClearDeploymentProtectionForTest();
        var landing=vent.Bridge.TransformPoint(0,.55f,0);
        player.ReturnToFloor(landing,0,0);
        Physics.SyncTransforms();
        bool warning=false,release=false;
        float start=Time.time;
        while(Time.time-start<ForgeHeat.CycleSeconds+.2f)
        {
            yield return null;
            var feet=vent.Bridge.InverseTransformPoint(player.transform.position);
            if(!ForgeHeat.Exposed(feet))throw new InvalidOperationException($"sensor moved at {Time.time-start:F2}s feet={feet:F3}");
            if(vent.Current==ForgeHeat.Stage.Warning && !warning)
            {
                Require(Assigned("Cycle") && !Assigned("Bleed"),"wrong pre-release sound");
                warning=true;
            }
            if(vent.Current==ForgeHeat.Stage.Venting && !release)
            {
                Require(warning && Assigned("Bleed"),"no discharge audio");
                release=true;
            }
            if(release && vent.Current==ForgeHeat.Stage.Cold)break;
        }
        Require(release && vent.Current==ForgeHeat.Stage.Cold && vent.DamageCount==3 &&
            player.CurrentHealth==79f,$"vent paid {vent.DamageCount}, hp {player.CurrentHealth}");
        activity="grating sides";
        player.ReturnToFloor(vent.Bridge.TransformPoint(1.51f,.55f,0),0,0);
        Physics.SyncTransforms();
        for(int i=0;i<425;i++)
        {
            yield return null;
            Require(!ForgeHeat.Exposed(vent.Bridge.InverseTransformPoint(player.transform.position)),"left safe bank");
        }
        Require(vent.DamageCount==3 && player.CurrentHealth==79f,"bank took vent damage");
        Debug.Log("FOUNDRY_INTERACTION warning=true release=true cooled=true cues=2 hits=3 hp=79 bank=true");
    }

    private IEnumerator Travel()
    {
        activity="lift";
        Require(round.Tide && round.Tide.Lift,"requires -map tidal");
        var car=round.Tide.Lift;
        Require(!car.Up && !car.Moving,"lift started upstairs");
        car.Interact(player);
        Require(!car.Moving,"remote activation");
        for(int pass=0;pass<2;pass++)
        {
            Vector3 feet=car.Platform.position+Vector3.up*.07f;
            Vector3 delta=car.Button-(feet+Vector3.up*1.62f);
            float yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
            float pitch=-Mathf.Asin(delta.normalized.y)*Mathf.Rad2Deg;
            player.ReturnToFloor(feet,yaw,pitch);
            Physics.SyncTransforms();
            yield return null;
            Require(car.Aboard(player.transform.position),"car detection failed");
            buttons=OperatorAction.Interact;
            yield return null;
            buttons=0;
            Require(car.Moving,$"button unreachable feet={player.transform.position} target={car.Button}");
            float start=Time.time;
            bool paused=false;
            while(car.Moving && Time.time-start<16f)
            {
                yield return null;
                Require(car.Aboard(player.transform.position),"rider lost "+player.transform.position);
                if(paused || Time.time-start<1.7f)continue;
                ProductMenuController.SetPaused(true);
                float hold=car.Height;
                yield return null;
                yield return null;
                Require(ProductMenuController.IsPaused && hold==car.Height,"hoist moved during pause");
                ProductMenuController.SetPaused(false);
                paused=true;
            }
            Require(paused && !car.Moving && car.Up==(pass==0),"landing failed");
            Require(Mathf.Abs(player.transform.position.y-(car.Up?TideDeck.Gallery:0))<.18f,"wrong landing height");
            Debug.Log($"LIFT_TRAVEL up={car.Up} y={player.transform.position.y:F2} paused={paused} elapsed={Time.time-start:F2}");
        }
    }

    private void VerifyPlate(int sector)
    {
        var boundary=round.GetComponentInChildren<CaptureBoundary>();
        Require(boundary && boundary.Datum,"missing plate assembly");
        var datum=boundary.Datum;
        Vector3 baseline=datum.position;
        Vector3 center=round.CaptureCenter;
        Require(Mathf.Abs(baseline.x-center.x)+Mathf.Abs(baseline.z-center.z)<.001f,
            "ring and plate axes differ");
        var marker=datum.GetComponentInChildren<MeshRenderer>();
        Require(marker && datum.GetComponentsInChildren<MeshRenderer>(true).Length==1 &&
            datum.GetComponentsInChildren<Collider>(true).Length==0 &&
            marker.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)==24464*3,"plate mesh or collider");
        var block=new MaterialPropertyBlock();
        marker.GetPropertyBlock(block);
        Vector4 state=block.GetVector("_Status"),id=block.GetVector("_Sector");
        Require(id[sector]==1f && id.sqrMagnitude==1f && Mathf.Abs(state.x-round.Capture)<.0001f &&
            state.y==(round.InZone?1:0) && state.z==(round.Contested?1:0),"plate signal not synchronised");
        bool previous=GameSettings.Current.reducedMotion;
        try
        {
            GameSettings.Current.reducedMotion=true;
            boundary.Refresh(.625f,true,true);
            marker.GetPropertyBlock(block);
            Require(block.GetVector("_Status")==new Vector4(.625f,1,1,0) &&
                    block.GetVector("_Sector")==id,"warning changed the sector or animates in reduced motion");
            boundary.Refresh(.625f,false,false);
            marker.GetPropertyBlock(block);
            Require(block.GetVector("_Status")==new Vector4(.625f,0,0,0),"progress does not survive leaving the zone");
        }
        finally
        {
            GameSettings.Current.reducedMotion=previous;
            boundary.Refresh(round.Capture,round.InZone,round.Contested);
        }
        // Sample the centre, supporting ring and vulnerable outside chamfer.
        float error=0;
        for(int i=0;i<33;i++)
        {
            float angle=i*Mathf.PI/8;
            var mark=baseline+(i==0?0:i<=16?.39f:.589f)*new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            Require(Physics.Raycast(mark+Vector3.up*.2f,Vector3.down,out var hit,.48f,
                RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore),"gap beneath plate "+mark);
            error=Mathf.Max(error,Mathf.Abs(hit.point.y-baseline.y));
        }
        Debug.Log($"CONTROL_PLATE map={MissionSession.MissionId} area={sector} base={baseline:F4} delta={error:F4} yaw={datum.eulerAngles.y:F1} progress={state.x:F4} samples=33");
        Require(error<.009f,"uneven plate footprint");
    }

    // Authored slots before the K-12 change. Keep these independent of
    // SelectRole so that a shift in the scout index cannot verify itself.
    private static string[] RamSlots(ArenaMode mode)
    {
        if(mode==ArenaMode.Control)return MissionSession.AtDock ?
            new[]{"Point0_2"} : new[]{"Point0_2","Point2_2","Point4_2"};
        if(mode==ArenaMode.Survival)return MissionSession.AtDock || MissionSession.AtForge ?
            new[]{"Wave0_2","Wave4_2","Wave6_2"} : new[]{"Wave0_2","Wave2_2","Wave4_2","Wave6_2"};
        return MissionSession.MissionId switch
        {
            MissionSession.StationId=>new[]{"Sentinel_C"},
            MissionSession.TideId=>new[]{"Tide_Seal"},
            MissionSession.DockId=>new[]{"Watch_Cargo"},
            MissionSession.ForgeId=>new[]{"Runner"},
            MissionSession.StratusId=>new[]{"Return runner","Upper west"},
            MissionSession.BathyalId=>new[]{"Dry dock","Compressor check"},
            _=>throw new InvalidOperationException("Missing K-12 patrol map")
        };
    }

    private IEnumerator Match()
    {
        int visited=-1;
        int mantleSlots=0;
        float start=Time.time;
        var combat=round.Encounter;
        var mode=MissionSession.Mode;
        var rams=RamSlots(mode);
        int present=0;
        float ramHealth=(mode==ArenaMode.Sweep?MissionSession.Enemy(EnemyType.Scout):
            SentinelTuning.For(EnemyType.Scout)).Health;
        while(!MissionDirector.IsGameOver)
        {
            Require(Time.time-start<86f,$"timeout pending={round.PendingSquads} active={round.EnemiesLeft} error={combat.LastDeployFailure} zone={round.ActiveArea} capture={round.Capture}");
            if(mode==ArenaMode.Control && visited!=round.ActiveArea)
            {
                activity="capture "+round.ActiveArea;
                visited=round.ActiveArea;
                player.ReturnToFloor(round.CaptureCenter+Vector3.up*.04f,0,0);
                Physics.SyncTransforms();
                yield return null;
                Require(round.InZone,"anchor outside its own capture volume");
                VerifyPlate(visited);
            }
            else if(mode==ArenaMode.Survival)activity="wave "+round.Wave;
            if(round.Resting)
            {
                Require(combat.AliveCount==0 && round.PendingSquads==0,"resupply started early");
                yield return null;
                continue;
            }
            for(int i=0;i<combat.ActorCount;i++)
            {
                var actor=combat.ActorAt(i);
                if(!actor || actor.State==EnemyState.Dead)continue;
                if(actor.IsMantle)
                {
                    int slot=mode switch {
                        ArenaMode.Sweep when MissionSession.AtTide && actor.name=="Tide_Drain"=>1,
                        ArenaMode.Sweep when MissionSession.AtStratus && actor.name=="Aerostat"=>1,
                        ArenaMode.Sweep when MissionSession.AtBathyal && actor.name=="Diver escort"=>1,
                        ArenaMode.Control when actor.name=="Point3_2"=>1,
                        ArenaMode.Survival when actor.name=="Wave3_2"=>1,
                        ArenaMode.Survival when actor.name=="Wave6_1"=>2,
                        _=>0
                    };
                    Require((MissionSession.AtTide || MissionSession.AtStratus || MissionSession.AtBathyal) && slot!=0 && (mantleSlots&slot)==0 &&
                        !actor.IsElite && actor.Role==SentinelRole.Independent && actor.MainHitVolume &&
                        actor.GetComponentInChildren<MantleRig>() is { Bound:true },
                        "invalid mantle deployment "+actor.name);
                    mantleSlots|=slot;
                }
                bool ram=actor.Archetype==DroneRole.Ram;
                if(ram)
                {
                    int index=Array.IndexOf(rams,actor.name);
                    Require(index>=0 && (present & (1<<index))==0 && actor.Type==EnemyType.Scout &&
                        !actor.IsElite && Mathf.Approximately(actor.MaxHealth,ramHealth) &&
                        actor.Bracer!=null && actor.Bracer.Ready && actor.MainHitVolume.enabled &&
                        actor.GetComponent<NavMeshMovementAgent>().IsUsingNavMesh &&
                        !actor.GetComponent<SentinelPose>() && !actor.GetComponent<SentinelSignals>(),
                        "invalid K-12 deployment "+actor.name);
                    present|=1<<index;
                }
                Vector3 body=ram?actor.BodyPoint:actor.transform.position;
                actor.ApplyDamage(Hit(body));
                if(ram)
                {
                    Require(actor.State==EnemyState.Dead && !actor.MainHitVolume.enabled && !actor.SkillActive,
                        "unfinished K-12 defeat "+actor.name);
                    foreach(var part in actor.GetComponentsInChildren<Collider>(true))
                        Require(!part.enabled,"active K-12 part after defeat "+part.name);
                }
            }
            if(mode==ArenaMode.Sweep && round.LiveTurrets>0)
            {
                activity="R04";
                if(!round.Cooling.Inside)
                {
                    player.ReturnToFloor(ArenaLayout.Floor(0,22.75f)+Vector3.up*.04f,0,0);
                    Physics.SyncTransforms();
                    yield return null;
                }
                for(int i=0;i<2;i++)
                {
                    var unit=round.Cooling.Sentry(i);
                    if(unit.Vulnerable)unit.ApplyDamage(Hit(unit.Source));
                }
            }
            if(round.BossActive && round.Warden.Active)
            {
                activity="H41";
                var boss=round.Warden;
                if(!boss.CoreExposed)
                    Require(!boss.Tank(2).ApplyDamage(Hit(boss.Tank(2).transform.position)),"protected core took damage");
                int index=boss.CoreExposed?2:boss.Tank(0).Broken?1:0;
                var tank=boss.Tank(index);
                Require(tank.ApplyDamage(Hit(tank.transform.position)),"weak point rejected");
            }
            yield return null;
        }
        Require(mantleSlots==((MissionSession.AtTide || MissionSession.AtStratus || MissionSession.AtBathyal)?(mode==ArenaMode.Survival?3:1):0),
            $"missing mantle deployment map={MissionSession.MissionId} mode={mode} slots={mantleSlots}");
        Require(present==(1<<rams.Length)-1,$"missing K-12 map={MissionSession.MissionId} mode={mode} slots={present}");
        Debug.Log($"BRACER_ROSTER map={MissionSession.MissionId} mode={mode} count={rams.Length} hp={ramHealth:F0}");
    }

    private DamageInfo Hit(Vector3 point)=>new DamageInfo(5000f,point,
        (point-player.PlayerCamera.transform.position).normalized,player.gameObject);
}
#endif
