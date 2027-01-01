#if TIDE_QA
using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using static SentinelTactics;

// Real Tide_Drain patrol, real lower deck, controlled starting positions.
// No replacement attack, sensor, input handler or visual timing is installed.
[DefaultExecutionOrder(205)]
internal sealed class RuntimeMantleProbe : MonoBehaviour
{
    private static readonly string[] Args=Environment.GetCommandLineArgs();
    private PlayerController player;
    private EnemyAI swimmer;
    private MantleRig rig;
    private NavMeshMovementAgent movement;
    private Vector2 move;
    private OperatorAction actions;
    private int rate,errors,cases,priorRate;
    private float deadline,priorStep;
    private string stage="boot";
    private Vector3 start,goal,lane;
    private int side;
    private GameObject screen;
    private const int Solid=RuntimeNavMeshBuilder.GeometryMask;
    private const QueryTriggerInteraction Ignore=QueryTriggerInteraction.Ignore;
    private const float Approach=8.45f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Args,"-mantleprobe")>=0)
            new GameObject("Tidal pressure trial").AddComponent<RuntimeMantleProbe>();
    }
    private static string Arg(string key)
    {
        int index=Array.IndexOf(Args,key);
        return index>=0 && index+1<Args.Length?Args[index+1]:"";
    }
    private static void Require(bool ok,string note)
    {
        if(!ok)throw new InvalidOperationException(note);
    }
    private void Observe(string message,string trace,LogType kind)
    {
        if(kind is LogType.Error or LogType.Exception or LogType.Assert)++errors;
    }
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        if(player)player.ProbeInput=null;
        if(screen)Destroy(screen);
        Time.captureDeltaTime=priorStep;
        Application.targetFrameRate=priorRate;
    }
    private void Finish(bool ok,string reason)
    {
        string result=$"stage={stage} rate={rate} cases={cases} errors={errors} t={Time.time:F3}"+
            $" tells={swimmer?.MantleSequence} hits={swimmer?.SkillImpacts} interrupts={swimmer?.SkillInterrupts}"+
            $" state={swimmer?.State} pose={swimmer?.transform.position:F3} feet={player?.transform.position:F3}"+
            $" hp={player?.CurrentHealth:F2}";
        if(ok)Debug.Log("MANTLE_PASS "+result);
        else Debug.LogError($"MANTLE_FAIL {result} {reason}");
        Application.Quit(ok?0:1);
    }
    private void Passed(string details)
    {
        ++cases;
        Debug.Log($"MANTLE_CASE stage={stage} t={Time.time:F3} {details}");
    }
    private IEnumerator Start()
    {
        Application.logMessageReceived+=Observe;
        bool preview=Array.IndexOf(Args,"-mantleview")>=0;
        priorStep=Time.captureDeltaTime;
        priorRate=Application.targetFrameRate;
        rate=int.TryParse(Arg("-mantlehz"),out int n)?Mathf.Clamp(n,20,180):60;
        Time.captureDeltaTime=1f/rate;
        if(!preview)Application.targetFrameRate=-1;
        deadline=Time.realtimeSinceStartup+75;
        var run=Exercise(preview);
        while(true)
        {
            bool more;
            try {more=run.MoveNext();}
            catch(Exception issue){Finish(false,issue.ToString());yield break;}
            if(errors>0 || Time.realtimeSinceStartup>deadline || MissionDirector.IsGameOver)
            {
                Finish(false,"errors, timeout or unexpected match end");yield break;
            }
            if(!more){Finish(cases==(preview?2:10),"incomplete trials");yield break;}
            yield return run.Current;
        }
    }

    private void Isolate()
    {
        player=PlayerController.Instance;
        Require(player && MissionSession.AtTide && MissionSession.Mode==ArenaMode.Sweep,"requires tidal sweep");
        player.ProbeInput=()=>new OperatorInput(move,Vector2.zero,actions);
        player.ClearDeploymentProtectionForTest();
        var roster=MissionDirector.Instance.Encounter;
        Require(roster.ActorCount==8,"wrong patrol count");
        int mortars=0,rams=0,menders=0,guards=0;
        for(int i=0;i<roster.ActorCount;i++)
        {
            var a=roster.ActorAt(i);
            Require(a && !a.IsCinder,"wrong species");
            if(a.IsMantle)
            {
                Require(!swimmer && a.name=="Tide_Drain","unexpected mantle "+a.name);
                swimmer=a;
                continue;
            }
            if(a.Type==EnemyType.Guardian)++guards;
            if(a.Archetype==DroneRole.Mortar)++mortars;
            if(a.Archetype==DroneRole.Ram){++rams;Require(a.name=="Tide_Seal","shifted ram");}
            if(a.Archetype==DroneRole.Mender){++menders;Require(a.name=="Tide_Intake","shifted mender");}
            a.gameObject.SetActive(false);
        }
        Require(swimmer && guards==3 && mortars==1 && rams==1 && menders==1,"shifted machine roles");
        rig=swimmer.GetComponentInChildren<MantleRig>();
        movement=swimmer.GetComponent<NavMeshMovementAgent>();
        Require(rig && rig.Bound && movement && movement.IsUsingNavMesh &&
            swimmer.MainHitVolume && swimmer.MainHitVolume.transform==rig.Center &&
            swimmer.GetComponentsInChildren<Collider>().Length==5 &&
            swimmer.Role==SentinelRole.Independent && !swimmer.IsElite,"actor wiring");
        bool graphics=SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null;
        Require((swimmer.GetComponent<MantleWarning>()!=null)==graphics,"warning device mismatch");
        Passed($"name={swimmer.name} spawn={swimmer.transform.position:F3} graphics={graphics}");
    }

    private static bool Navigable(Vector3 a,Vector3 b,float radius)
    {
        if(!NavMesh.SamplePosition(b,out var target,.24f,NavMesh.AllAreas) ||
           NavMesh.Raycast(a,target.position,out _,NavMesh.AllAreas))return false;
        var delta=Flat(b-a);
        return !Physics.CheckBox((a+b)*.5f+Vector3.up*1.04f,
            new Vector3(radius,.9f,delta.magnitude*.5f+.36f),Quaternion.LookRotation(delta),Solid,Ignore);
    }

    private static bool ClearOfSteam(Vector3 a,Vector3 b)
    {
        foreach(var vent in MissionDirector.Instance.Tide.Vents)
        for(int i=0;i<=20;i++)
            if(TideVent.Exposed(vent.transform.InverseTransformPoint(Vector3.Lerp(a,b,i/20f))))return false;
        return true;
    }

    private void FindLane(bool view)
    {
        var ground=new MantlePressure();
        Vector3 home=swimmer.transform.position-Vector3.up*NavMeshMovementAgent.PivotHeight;
        // Prefer the authored patrol start. A fallback is still sampled from
        // this arena's live, connected lower navmesh and physics surfaces.
        for(int p=-1;p<121;p++)
        {
            var seed=p<0?home:new Vector3((p%11-5)*2.8f,0,(p/11-5)*2.8f);
            if(!NavMesh.SamplePosition(seed,out var baseHit,.7f,NavMesh.AllAreas) ||
                !EnemyAI.MantleFloor(baseHit.position,out var floor) || Mathf.Abs(floor.y)>.35f)continue;
            for(int i=0;i<24;i++)
            {
                Vector3 axis=Quaternion.Euler(0,15*((i+1)/2)*(i%2==0?-1:1),0)*Vector3.forward;
                float range=view?3.1f:Approach;
                Vector3 end=floor+axis*range;
                Vector3 beyond=end+axis*(view?.15f:2.26f);
                if(!Navigable(floor,beyond,.54f) || !ClearOfSteam(end,beyond) ||
                    ground.Trace(floor,axis,range,out _,null,0,out _)<Mathf.Min(7f,range)-.001f ||
                    EnemyAI.WingClearance(floor+Vector3.up*NavMeshMovementAgent.PivotHeight,
                        Quaternion.LookRotation(axis))<.92f)continue;
                if(!view && ground.Trace(end,-axis,7,out _,null,0,out _)<6.99f)continue;
                for(int j=-1;j<=1;j+=2)
                {
                    Vector3 lateral=end+Vector3.Cross(axis,Vector3.up)*j*3.4f;
                    if(!view && (!Navigable(end,lateral,.41f) || !ClearOfSteam(end,lateral)))continue;
                    start=floor;lane=axis;goal=end;side=j;
                    Debug.Log($"MANTLE_LANE authored={p<0} origin={start:F3} heading={lane:F3} target={goal:F3} side={side}");
                    return;
                }
            }
        }
        throw new InvalidOperationException("no traversable contact lane near "+home);
    }

    private void Place(bool rear,float pitch)
    {
        swimmer.enabled=false;
        movement.enabled=false;
        swimmer.transform.SetPositionAndRotation(start+Vector3.up*NavMeshMovementAgent.PivotHeight,
            Quaternion.LookRotation(rear?-lane:lane));
        movement.enabled=true;
        swimmer.enabled=true;
        Require(movement.IsUsingNavMesh,"patrol could not rejoin the deck");
        Stand(pitch);
    }
    private void Stand(float pitch=6f)
    {
        move=Vector2.zero;
        player.ReturnToFloor(goal+Vector3.up*.04f,Quaternion.LookRotation(-lane).eulerAngles.y,pitch);
        Physics.SyncTransforms();
    }

    private void TestHit(Collider part,Vector3 direction,float factor)
    {
        Physics.SyncTransforms();
        direction.Normalize();
        var source=part.bounds.center-direction*.8f;
        Require(Physics.Raycast(source,direction,out var hit,1f,PlayerController.QueryMask,Ignore) &&
            hit.collider==part,$"unreachable {part.name} first={hit.collider?.name}");
        float old=swimmer.CurrentHealth;
        Require(swimmer.ApplyDamage(new DamageInfo(3f,hit.point,direction,player.gameObject,part)) &&
            Mathf.Abs(old-swimmer.CurrentHealth-3f*factor)<.002f,$"part {part.name} hp {old}/{swimmer.CurrentHealth}");
    }

    private IEnumerator Exercise(bool preview)
    {
        yield return null;yield return null;
        stage="patrol";
        Isolate();
        stage="lane";
        FindLane(preview);
        if(preview)
        {
            var capture=Photograph();
            while(capture.MoveNext())yield return capture.Current;
            yield break;
        }

        Place(false,6f);
        stage="hearing";
        int noise=swimmer.NoiseAcceptedForProbe;
        NoiseSystem.Emit(start+lane*3f,10f,.8f,gameObject);
        Require(swimmer.NoiseAcceptedForProbe>noise && swimmer.State==EnemyState.Investigate &&
            !swimmer.MantleThreat,"no local investigation or premature attack");
        Passed($"heard={swimmer.NoiseAcceptedForProbe} role={swimmer.Role}");
        float initialHealth=player.CurrentHealth;
        var tuning=MissionSession.Enemy(EnemyType.Mantle);
        float lockedHp=initialHealth-tuning.Damage;
        // Every trial reacquires a target. Only placement between trials is
        // controlled. Evasion during an attack is entirely movement input.
        for(int trial=0;trial<6;trial++)
        {
            if(trial>0)Stand();
            stage=trial switch {
                0=>"approach",1=>"sidestep",2=>"retreat",3=>"pulse-gate",4=>"arc",_=>"death"
            };
            float until=Time.time+6f;
            while(!swimmer.MantleThreat && Time.time<until)yield return null;
            Require(swimmer.MantleThreat && swimmer.SkillActive && swimmer.MantleSequence==trial+1 &&
                swimmer.MantleDanger && swimmer.SkillWarning.Contains("压波") && !swimmer.IsWindingUp &&
                !swimmer.TryGetFireWarning(player.PlayerCamera,out _),"missing danger or gun warning");
            float begin=swimmer.MantleStart,lead=swimmer.MantleDuration;
            Vector3 origin=swimmer.MantleOrigin,axis=swimmer.MantleDirection;
            Require(lead>=.95f && Mathf.Abs(lead-tuning.WindupSeconds)<.001f,"incorrect windup");
            if(trial==0)
            {
                float closed=Flat(origin-start).magnitude;
                Require(closed>.95f && movement.IsUsingNavMesh && swimmer.HasLineOfSight,"no approach");
                Passed($"closed={closed:F3} range={Flat(goal-origin).magnitude:F3} warning={lead:F3}");
                stage="pause";
                while(Time.time-begin<.34f)yield return null;
                Require(rig.HoldingVoiceForProbe && rig.DrawsForProbe==1 &&
                    Mathf.Abs(rig.PitchForProbe*lead-1.12f)<.003f,"inhalation and pressure out of sync");
                ProductMenuController.SetPaused(true);
                yield return null;
                float progress=swimmer.MantleProgress;
                Vector3 pose=rig.Orb.position;
                for(int frame=0;frame<10;frame++)yield return null;
                Require(progress>0 && Mathf.Abs(swimmer.MantleProgress-progress)<.0001f &&
                    Vector3.Distance(pose,rig.Orb.position)<.0001f &&
                    swimmer.SkillWarning.Length==0 && swimmer.SkillImpacts==0,"pause advanced attack");
                Require(AudioListener.pause && rig.HoldingVoiceForProbe && rig.DrawsForProbe==1,
                    "inhalation lost or duplicated at pause");
                ProductMenuController.SetPaused(false);
                Passed($"progress={progress:F3}");
                stage="impact";
                TestHit(rig.Orb.GetComponent<Collider>(),-axis,1.8f);
                TestHit(rig.Fan.GetComponent<Collider>(),axis,1.8f);
                TestHit(rig.Left.GetComponent<Collider>(),-axis,.55f);
                TestHit(rig.Right.GetComponent<Collider>(),axis,1f);
            }
            if(trial==1 || trial==2)
            {
                while(Time.time-begin<.19f)yield return null;
                var before=player.transform.position;
                move=trial==1?new Vector2(side,0):Vector2.down;
                float distance=trial==1?2.6f:1.51f;
                while(Flat(player.transform.position-before).magnitude<distance && Time.time-begin<lead-.15f)
                    yield return null;
                move=Vector2.zero;
                Require(Flat(player.transform.position-before).magnitude>=distance &&
                    !swimmer.MantleDanger && swimmer.SkillWarning.Length==0 &&
                    !MantlePressure.Inside(origin,axis,player.transform.position),"did not evade the frozen sector");
            }
            if(trial==3)
            {
                actions=OperatorAction.Pulse;
                yield return null;
                actions=0;
                Require(swimmer.MantleOpen && swimmer.IsPulseRevealed && swimmer.MantleThreat,"pulse did not open plates");
                TestHit(rig.Left.GetComponent<Collider>(),-axis,1f);
                screen=new GameObject("Pressure stop") {layer=RuntimeNavMeshBuilder.GeometryLayer};
                screen.transform.SetPositionAndRotation((origin+goal)*.5f+Vector3.up*1.05f,Quaternion.LookRotation(axis));
                screen.AddComponent<BoxCollider>().size=new Vector3(3,2.1f,.02f);
                Physics.SyncTransforms();
                Require(!swimmer.MantleDanger && swimmer.MantleReach(axis)<Flat(goal-origin).magnitude &&
                    swimmer.SkillWarning.Length==0,"moving gate not respected");
            }
            if(trial==4)
            {
                while(Time.time-begin<lead*.64f)yield return null;
                Require(!swimmer.MantleOpen && swimmer.MantleThreat,"pulse did not expire before a fresh attack");
                Require(rig.HoldingVoiceForProbe && rig.ReleasesForProbe==4,"missing sustained breath before arc");
                TestHit(rig.Left.GetComponent<Collider>(),-axis,.55f);
                Physics.SyncTransforms();
                int affected=TacticalImpact.Resolve(player.Kit,swimmer.BodyPoint+Vector3.up*.62f,true);
                Require(affected==1 && swimmer.ArcSuppressed && !swimmer.MantleThreat && !swimmer.SkillActive &&
                    swimmer.SkillInterrupts==1,"field did not cancel wave");
                yield return null;
                Require(!rig.HoldingVoiceForProbe && rig.ReleasesForProbe==4,"arc did not silence the warning");
                while(Time.time<begin+lead+.088f)yield return null;
                Require(swimmer.MantleStrikeAge<0 && swimmer.SkillImpacts==1 &&
                    Mathf.Abs(player.CurrentHealth-lockedHp)<.001f,"stored wave hit after interrupt");
                Passed($"open={swimmer.MantleOpen} suppressed={affected} cancelled={swimmer.SkillInterrupts}");
                continue;
            }
            if(trial==5)
            {
                while(Time.time-begin<lead*.21f)yield return null;
                Require(rig.HoldingVoiceForProbe && rig.DrawsForProbe==6,"missing last inhalation");
                int old=MissionDirector.Instance.DisabledEnemies;
                var orb=rig.Orb.GetComponent<Collider>();
                var final=new DamageInfo(150f,orb.bounds.center,-axis,player.gameObject,orb);
                Require(swimmer.ApplyDamage(final) && !swimmer.ApplyDamage(final) && swimmer.State==EnemyState.Dead &&
                    !swimmer.isActiveAndEnabled && !swimmer.SkillActive && !swimmer.MantleOpen,"interrupted death");
                foreach(var part in swimmer.GetComponentsInChildren<Collider>())
                    Require(!part.enabled,"live volume after death: "+part.name);
                while(Time.time<begin+lead+.1f)yield return null;
                Require(swimmer.SkillImpacts==1 && swimmer.SkillInterrupts==1 &&
                    swimmer.WarningSequenceForProbe==0 && swimmer.PlayerImpactsForProbe==0 &&
                    swimmer.MissedShotsForProbe==0 && !swimmer.IsRadioing &&
                    MissionDirector.Instance.DisabledEnemies==old+1 &&
                    Mathf.Abs(player.CurrentHealth-lockedHp)<.001f,"duplicate credit, attack or gunfire");
                Require(!rig.HoldingVoiceForProbe && rig.ReleasesForProbe==4,"orphaned voice on death");
                Debug.Log($"MANTLE_AUDIO draws={rig.DrawsForProbe} releases={rig.ReleasesForProbe} pause=True arc=True retired=True");
                Passed($"credited=1 shots={swimmer.PlayerImpactsForProbe} impacts={swimmer.SkillImpacts}");
                continue;
            }

            while(swimmer.MantleThreat && Time.time<begin+lead+.25f)
            {
                Require(swimmer.MantleOrigin==origin && swimmer.MantleDirection==axis,"tracking after lock");
                yield return null;
            }
            if(screen){Destroy(screen);screen=null;}
            float duration=Time.time-begin;
            Require(!swimmer.MantleThreat && swimmer.MantleStrikeAge>=0 && duration+.0001f>=lead &&
                duration<lead+2.1f/rate && swimmer.SkillImpacts==1 &&
                Mathf.Abs(player.CurrentHealth-lockedHp)<.001f,"early, missed, repeated or occluded impact");
            Passed($"wait={duration:F3} gap={Flat(player.transform.position-origin).magnitude:F3} paid={initialHealth-player.CurrentHealth:F2}");
        }
    }

    private IEnumerator Photograph()
    {
        string id=Arg("-mantleview"),beat=Arg("-mantlebeat");
        Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null &&
            int.TryParse(Arg("-tidePreviewFps"),out int fps) && fps>=24 && fps<=45,"graphics and preview budget required");
        Require(Regex.IsMatch(id,@"\A[a-zA-Z0-9_][a-zA-Z0-9_-]{0,62}\z") &&
            beat is "watch" or "lock" or "pulse" or "rear","bad id or beat");
        string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Evidence","Reviews"));
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,id+"_"+MissionSession.MissionId+"_"+beat+".png");
        Require(!File.Exists(path),"already exists "+path);
        stage="view-"+beat;
        bool rear=beat=="rear";
        Place(rear,beat=="lock" || beat=="pulse"?14f:9f);
        float since=Time.time;
        if(beat=="lock" || beat=="pulse")
        {
            while(!swimmer.MantleThreat && Time.time-since<4f)yield return null;
            Require(swimmer.MantleThreat && swimmer.MantleDanger,"no visible lock");
            float begin=swimmer.MantleStart;
            while(swimmer.MantleProgress<.70f && Time.time-begin<swimmer.MantleDuration)yield return null;
            if(beat=="pulse")
            {
                while(swimmer.MantleStrikeAge<.12f && Time.time-begin<swimmer.MantleDuration+.31f)yield return null;
                Require(swimmer.MantleStrikeAge>=.12f && swimmer.MantleStrikeAge<.12f+1.5f/rate &&
                    swimmer.SkillImpacts==1,"missed pressure wave");
            }
            else Require(swimmer.MantleDanger && swimmer.MantleProgress<.77f,"missed lock");
            Require(swimmer.transform.Find("Mantle pressure"),"no sector renderer");
        }
        else
        {
            // The rear is seen before it turns toward footsteps. No model or
            // free camera is substituted for the live animal.
            for(int i=0;i<(rear?3:8);i++)yield return null;
            Require(!swimmer.MantleThreat,"already threatening");
        }
        var eye=player.PlayerCamera;
        var focus=rear?rig.Fan:rig.Orb;
        Require(eye && eye.isActiveAndEnabled && HUDController.Instance &&
            !Physics.Linecast(eye.transform.position,focus.position,Solid,Ignore),"view blocked");
        var framePoint=eye.WorldToViewportPoint(focus.position);
        Require(framePoint.z>.8f && framePoint.x>.22f && framePoint.x<.78f &&
            framePoint.y>.22f && framePoint.y<.82f,"target outside central view "+framePoint);
        if(rear)Require(Vector3.Dot(swimmer.transform.forward,lane)<-.85f,"rear turned away");
        ReviewRenderBudget.Request();
        yield return new WaitForEndOfFrame();
        var snapshot=ReviewRenderBudget.Read(out var signal,out var method);
        try
        {
            Require(signal.Useful,"flat frame "+signal);
            byte[] data=snapshot.EncodeToPNG();
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
                output.Write(data,0,data.Length);
            Debug.Log($"VIEW_READY path={path} source={method} range={signal} pixels={snapshot.width}x{snapshot.height}");
            Passed($"frame={Time.frameCount} lock={swimmer.MantleProgress:F3} spent={swimmer.MantleStrikeAge:F3} focus={framePoint:F3}");
        }
        finally {Destroy(snapshot);}
    }
}
#endif
