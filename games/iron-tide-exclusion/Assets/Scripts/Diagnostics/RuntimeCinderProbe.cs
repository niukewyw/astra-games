#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Fixture for the authored ground hunter. The lane is on the real Forge deck.
// Isolate the patrol, place the operator before each trial, then let the real
// sight, navigation, movement, damage, physics and animation do the work.
[DefaultExecutionOrder(205)]
internal sealed class RuntimeCinderProbe : MonoBehaviour
{
    private PlayerController actor;
    private EnemyAI bug;
    private Vector2 move;
    private int rate,errors,cases;
    private string stage="boot";
    private float previousStep,timeout;
    private int previousRate;
    private static readonly string[] Args=Environment.GetCommandLineArgs();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Args,"-cinderprobe")>=0)
            new GameObject("Cinder contact lane").AddComponent<RuntimeCinderProbe>();
    }
    private static void Require(bool condition,string reason)
    {
        if(!condition)throw new InvalidOperationException(reason);
    }
    private void Observe(string message,string trace,LogType type)
    {
        if(type is LogType.Error or LogType.Exception or LogType.Assert)++errors;
    }
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        if(actor)actor.ProbeInput=null;
        Time.captureDeltaTime=previousStep;
        Application.targetFrameRate=previousRate;
    }
    private void Finish(bool ok,string reason)
    {
        string result=$"rate={rate} stage={stage} cases={cases} errors={errors} t={Time.time:F2} hp={actor?.CurrentHealth:F2}"+
            $" tells={bug?.CinderTells} swings={bug?.CinderSwings} hits={bug?.CinderHits} pose={bug?.transform.position:F2}"+
            $" feet={actor?.transform.position:F2} state={bug?.State}";
        if(ok)Debug.Log("CINDERPROBE_PASS "+result);
        else Debug.LogError($"CINDERPROBE_FAIL {result} {reason}");
        Application.Quit(ok?0:1);
    }
    private void Passed(string details)
    {
        ++cases;
        Debug.Log($"CINDERPROBE_CASE {stage} t={Time.time:F3} {details}");
    }
    private IEnumerator Start()
    {
        Application.logMessageReceived+=Observe;
        int n=Array.IndexOf(Args,"-cinderhz");
        previousStep=Time.captureDeltaTime;previousRate=Application.targetFrameRate;
        rate=n>=0&&n+1<Args.Length && int.TryParse(Args[n+1],out var hz)?Mathf.Clamp(hz,20,180):60;
        Time.captureDeltaTime=1f/rate;Application.targetFrameRate=-1;
        timeout=Time.realtimeSinceStartup+65;
        var run=Exercise();
        while(true)
        {
            bool more;
            try{more=run.MoveNext();}
            catch(Exception e){Finish(false,e.ToString());yield break;}
            if(errors>0||Time.realtimeSinceStartup>timeout||MissionDirector.IsGameOver)
            {
                Finish(false,"error, timeout or unexpected end");yield break;
            }
            if(!more){Finish(cases==9,"missing case");yield break;}
            yield return null;
        }
    }
    internal static EnemyAI Isolate(PlayerController player,out Vector3 lane)
    {
        var group=MissionDirector.Instance.Encounter;
        EnemyAI chosen=null;
        const float range=4.85f;
        float best=float.MaxValue;
        for(int i=0;i<group.ActorCount;i++)
        {
            var a=group.ActorAt(i);
            if(!a||!a.IsCinder)continue;
            float d=(a.transform.position-new Vector3(-6.76f,1.05f,-2.81f)).sqrMagnitude;
            if(d>=best)continue;
            chosen=a;best=d;
        }
        Require(chosen,"No Cinder patrol");
        for(int i=0;i<group.ActorCount;i++)
        {
            var a=group.ActorAt(i);
            if(a && a!=chosen)a.gameObject.SetActive(false);
        }
        Vector3 foot=EnemyAI.CinderFloor(chosen.transform.position);
        for(int i=0;i<24;i++)
        {
            var v=Quaternion.Euler(0,15*((i+1)/2)*(i%2==0?-1:1),0)*Vector3.back;
            Vector3 target=foot+v*range;
            if(!NavMesh.SamplePosition(target,out var goal,.25f,NavMesh.AllAreas) ||
                NavMesh.Raycast(foot,goal.position,out _,NavMesh.AllAreas) ||
                Physics.SphereCast(foot+Vector3.up*.66f,.49f,v,out _,range+.6f,RuntimeNavMeshBuilder.GeometryMask,
                    QueryTriggerInteraction.Ignore))continue;
            var across=Vector3.Cross(v,Vector3.up);
            if(Physics.SphereCast(target+Vector3.up*.67f,.41f,across,out _,2.65f,RuntimeNavMeshBuilder.GeometryMask,
                QueryTriggerInteraction.Ignore))continue;
            chosen.transform.rotation=Quaternion.LookRotation(v);
            player.ReturnToFloor(goal.position+Vector3.up*.04f,Quaternion.LookRotation(-v).eulerAngles.y,19);
            Physics.SyncTransforms();
            lane=v;
            Debug.Log($"CINDER_LANE name={chosen.name} feet={foot:F3} target={goal.position:F3} heading={lane:F3}");
            return chosen;
        }
        throw new InvalidOperationException("No suitable Forge lane at "+foot);
    }
    private void TestDirectHit(Collider target,float factor)
    {
        Physics.SyncTransforms();
        bool front=target==bug.WeakPointForProbe;
        Vector3 from=front?actor.PlayerCamera.transform.position:target.bounds.center+Vector3.up*1.18f;
        Vector3 toward=(target.bounds.center-from).normalized;
        Require(Physics.Raycast(from,toward,out var hit,3.3f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
            && hit.collider==target,$"missed {target.name} first={hit.collider?.name}");
        float hp=bug.CurrentHealth;
        Require(bug.ApplyDamage(new DamageInfo(4,hit.point,toward,actor.gameObject,hit.collider)),"rejected direct hit");
        Require(Mathf.Abs(hp-bug.CurrentHealth-4*factor)<.002f,$"factor expected={factor} paid={hp-bug.CurrentHealth}");
    }
    private IEnumerator Exercise()
    {
        yield return null;yield return null;
        actor=PlayerController.Instance;
        Require(actor && MissionSession.AtForge && MissionSession.Mode==ArenaMode.Sweep,"need Forge Sweep");
        actor.ProbeInput=()=>new OperatorInput(move,Vector2.zero,0);
        actor.SetProbeProtection(0);
        bug=Isolate(actor,out var lane);
        var rig=bug.CarapaceForProbe;
        var shell=bug.MainHitVolume;
        var eye=bug.WeakPointForProbe;
        var tuning=MissionSession.Enemy(EnemyType.Cinder);
        Require(shell && eye && rig.Bound && shell.transform==rig.Thorax && eye.transform==rig.Head,"bad bindings");
        Vector3 home=bug.transform.position;
        stage="pursuit";
        float until=Time.time+5;
        while(!bug.CinderThreat && Time.time<until)yield return null;
        Require(bug.CinderThreat && bug.CinderTells==1 && bug.SkillWarning.Length>0 &&
            Vector3.Distance(home,bug.transform.position)>1.8f,"did not close and warn");
        Passed($"approach={Vector3.Distance(home,bug.transform.position):F3} range={Vector3.Distance(EnemyAI.CinderFloor(bug.transform.position),actor.transform.position):F3}");
        float tell=Time.time;
        Vector3 start=bug.transform.position;
        stage="pause";
        while(bug.CinderProgress<.35f && Time.time<tell+.8f)yield return null;
        ProductMenuController.SetPaused(true);
        yield return null;
        Vector3 head=rig.Head.position;
        float progress=bug.CinderProgress;
        for(int frame=0;frame<12;frame++)yield return null;
        Require(progress>.32f && Mathf.Abs(bug.CinderProgress-progress)<.0001f && bug.CinderSwings==0 &&
            Vector3.Distance(head,rig.Head.position)<.0001f && bug.SkillWarning.Length==0,"paused cast changed");
        ProductMenuController.SetPaused(false);
        var drift=Vector3.Distance(start,bug.transform.position);
        Require(drift<.12f,$"sliding before bite {drift:F3}");
        Passed($"progress={progress:F3} drift={drift:F3}");
        stage="volumes";
        TestDirectHit(eye,2);
        TestDirectHit(shell,1.35f);
        float prior=bug.CurrentHealth;
        Require(bug.ApplyDamage(new DamageInfo(4,rig.Thorax.position,-lane,actor.gameObject)) &&
            Mathf.Abs(prior-bug.CurrentHealth-4)<.001f,"area multiplier leaked");
        Passed($"eye=2 shell=1.35 indirect=1 hp={bug.CurrentHealth:F1}");
        stage="impact";
        float hp=actor.CurrentHealth;
        while(bug.CinderSwings==0 && Time.time<tell+1.5f)yield return null;
        yield return null;
        float travel=Vector3.Dot(bug.transform.position-start,lane);
        float wait=bug.CinderLastLand-tell;
        Require(wait>=tuning.WindupSeconds+.089f && wait<tuning.WindupSeconds+.092f+2.1f/rate &&
            bug.CinderHits==1 && bug.CinderSwings==1 && Mathf.Abs(hp-actor.CurrentHealth-tuning.Damage)<.005f &&
            travel>.09f && travel<.88f,$"strike wait={wait:F3} travel={travel:F3} damage={hp-actor.CurrentHealth:F2}");
        Passed($"warnToDamage={wait:F4} lunge={travel:F3} paid={hp-actor.CurrentHealth:F2}");
        hp=actor.CurrentHealth;
        stage="relaxed";
        TestDirectHit(shell,1);
        Require(!bug.CinderThreat && bug.SkillWarning.Length==0,"did not release");
        Passed($"shell=1 hp={bug.CurrentHealth:F1}");
        string[] trials={"dodge","screen","interrupt","defeat"};
        foreach(string trial in trials)
        {
            stage=trial;
            // Return the player to the same relative distance during recovery.
            // Keep the hunter on its own NavMesh path, with all cooldowns intact.
            Vector3 spot=EnemyAI.CinderFloor(bug.transform.position)+lane*1.95f;
            actor.ReturnToFloor(spot+Vector3.up*.04f,Quaternion.LookRotation(-lane).eulerAngles.y,24);
            Physics.SyncTransforms();
            until=Time.time+5.5f;
            while(!bug.CinderThreat && Time.time<until)yield return null;
            Require(bug.CinderThreat && bug.SkillWarning.Length>0 && Mathf.Abs(hp-actor.CurrentHealth)<.001f,
                "missing new warning or unexpected damage");
            tell=Time.time;
            int swings=bug.CinderSwings;
            Vector3 fixedHeading=bug.transform.forward;
            start=bug.transform.position;
            while(Time.time<tell+.157f)yield return null;
            if(trial=="dodge")
            {
                move=Vector2.right;
                while(Time.time<tell+.56f)yield return null;
                move=default;
                while(Time.time<tell+tuning.WindupSeconds+.19f)yield return null;
                float side=Vector3.Dot(actor.transform.position-spot,Vector3.Cross(lane,Vector3.up));
                Require(side>1.4f && bug.CinderSwings==swings+1 && actor.CurrentHealth==hp &&
                    Vector3.Angle(fixedHeading,bug.transform.forward)<1f,$"followed operator or lane blocked {side:F2}");
                Passed($"side={side:F3} hp={actor.CurrentHealth:F1}");
            }
            else if(trial=="screen")
            {
                var wall=new GameObject("Closing gate"){layer=RuntimeNavMeshBuilder.GeometryLayer};
                var mid=(EnemyAI.CinderFloor(start)+actor.transform.position)*.5f;
                wall.transform.SetPositionAndRotation(mid+Vector3.up*1.1f,Quaternion.LookRotation(fixedHeading));
                wall.AddComponent<BoxCollider>().size=new Vector3(2.4f,2.5f,.12f);
                Physics.SyncTransforms();
                while(Time.time<tell+tuning.WindupSeconds+.19f)yield return null;
                travel=Vector3.Dot(bug.transform.position-start,fixedHeading);
                Require(bug.CinderSwings==swings+1 && actor.CurrentHealth==hp && travel<.36f,$"gate penetration {travel:F3}");
                wall.SetActive(false);
                Destroy(wall);
                Passed($"travel={travel:F3} hp={actor.CurrentHealth:F1}");
            }
            else if(trial=="interrupt")
            {
                Require(bug.SuppressByArc() && !bug.CinderThreat && bug.ArcSuppressed,"field did not cancel cast");
                while(Time.time<tell+.63f)yield return null;
                Require(bug.CinderSwings==swings && !bug.CinderThreat && actor.CurrentHealth==hp,"stored bite after field");
                Passed($"swings={swings} hp={hp:F1}");
            }
            else
            {
                int before=MissionDirector.Instance.DisabledEnemies;
                Require(bug.ApplyDamage(new DamageInfo(140,eye.bounds.center,-lane,actor.gameObject,eye)),"defeat rejected");
                Require(!bug.CinderThreat && !bug.SkillActive && bug.SkillWarning.Length==0 && rig.IsDead &&
                    !shell.enabled && !eye.enabled && !bug.SuppressByArc(),"dead actor still dangerous");
                while(Time.time<tell+1.3f)yield return null;
                Require(MissionDirector.Instance.DisabledEnemies==before+1 && bug.CinderSwings==swings && actor.CurrentHealth==hp &&
                    !bug.ApplyDamage(new DamageInfo(4,eye.transform.position,-lane,actor.gameObject,eye)),"count or duplicate");
                Passed($"added=1 folded={rig.Thorax.position.y:F3}");
            }
        }
    }
}
#endif
