#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Controlled station fixture. Insert a real obstruction after aim freezes,
/// including an optional simultaneous view and muzzle interruption. The actor
/// must break its warning, navigate and earn an entirely new shot while the
/// obstacle stays on the original ray.
/// </summary>
[DefaultExecutionOrder(180)]
public sealed class RuntimeBoreProbe : MonoBehaviour
{
    private PlayerController player;
    private EnemyAI subject, ally;
    private string step="boot";
    private int errors, cases;
    private static readonly bool IncludeClip=Array.IndexOf(Environment.GetCommandLineArgs(),"-boreclip")>=0;
    private static readonly bool TestScreen=Array.IndexOf(Environment.GetCommandLineArgs(),"-borequeue")>=0;
    private static readonly bool Crossing=Array.IndexOf(Environment.GetCommandLineArgs(),"-borecross")>=0;
    private static int Expected=>Crossing ? 2 : TestScreen ? 1 : IncludeClip ? 3 : 2;
    private bool finished;
    private float deadline;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(),"-boreprobe")<0) return;
        new GameObject("Barrel lane verification").AddComponent<RuntimeBoreProbe>();
    }

    private void OnEnable()=>Application.logMessageReceived+=CountErrors;
    private void OnDisable()=>Application.logMessageReceived-=CountErrors;
    private void CountErrors(string message,string trace,LogType type)
    {
        if (type==LogType.Error || type==LogType.Exception || type==LogType.Assert) ++errors;
    }

    private IEnumerator Start()
    {
        deadline=Time.realtimeSinceStartup+28f;
        var run=Exercise();
        while (!finished)
        {
            bool next;
            try { next=run.MoveNext(); }
            catch (Exception error) { Finish(false,error.ToString()); yield break; }
            if (!next || errors!=0) { Finish(!next && cases==Expected && errors==0,"runtime errors or missing case"); yield break; }
            yield return null;
        }
    }

    private void Update()
    {
        if (!finished && deadline>0f && Time.realtimeSinceStartup>deadline) Finish(false,"watchdog");
    }

    private void Finish(bool ok,string reason)
    {
        if (finished) return;
        finished=true;
        if (ok) Debug.Log($"BOREPROBE_PASS controlled=True cases={cases} canceled={cases} repositioned={(Crossing?0:cases)} rearmed={cases} errors={errors}");
        else Debug.LogError($"BOREPROBE_FAIL step={step} actor={(subject ? subject.name : "none")} errors={errors} reason={reason}");
        Application.Quit(ok ? 0 : 57);
    }

    private IEnumerator Exercise()
    {
        var actors=PatrolFixtures.All();
        var scouts=PatrolFixtures.Rifles(actors,EnemyType.Scout);
        var guards=PatrolFixtures.Rifles(actors,EnemyType.Guardian);
        player=FindAnyObjectByType<PlayerController>();
        var gun=FindAnyObjectByType<WeaponSystem>();
        Require(PatrolFixtures.Station(actors) && scouts.Length==2 && guards.Length==2 && player && player.PlayerCamera && gun &&
            RuntimeNavMeshBuilder.Instance && RuntimeNavMeshBuilder.Instance.IsBuilt && Time.timeScale>0f,"station did not initialize");
        for (int i=0;i<actors.Length;++i) Park(actors[i],i);
        ally=scouts[1];
        player.enabled=gun.enabled=false;
        player.transform.SetPositionAndRotation(new Vector3(-6f,-.08f,-10.5f),Quaternion.identity);
        player.PlayerCamera.transform.localRotation=Quaternion.identity;
        Physics.SyncTransforms();
        var motor=player.GetComponent<CharacterController>();
        Require(motor && motor.enabled && motor.detectCollisions,"missing live player controller");
        Debug.Log($"BOREPROBE_SETUP controlled=True player={(Crossing?"sidestep":"stationary")} capsule=True hp={player.CurrentHealth:F1} protection={player.ProtectionSeconds:F3}");
        while (player.ProtectionSeconds>0f) yield return null;
        var lineup=TestScreen ? new[]{guards[0]} :
            IncludeClip ? new[]{scouts[0],guards[0],guards[1]} : new[]{scouts[0],guards[0]};
        foreach (var actor in lineup)
        {
            subject=actor;
            var run=Crossing?PassBehindMark():Interrupt(actor.Type==EnemyType.Guardian,actor==guards[1]);
            while (run.MoveNext()) yield return null;
            Park(subject,Array.IndexOf(actors,subject));
            Park(ally,Array.IndexOf(actors,ally));
            ++cases;
            yield return null;
        }
    }

    // A dodge leaves the locked point empty. One passing ally behind that
    // point, present for a single late pose, used to hide the warning for
    // a few frames without interrupting the almost complete shot.
    private IEnumerator PassBehindMark()
    {
        step="crossing";
        var camera=player.PlayerCamera;
        var pose=subject.GetComponent<SentinelPose>();
        var from=new Vector3(-6f,-.08f,-9.4f);
        player.ReturnToFloor(from,0,0);
        Place(subject,new Vector3(-6f,1f,-3f),Vector3.back,true);
        float limit=Time.time+3f;
        SentinelFireWarning prior;
        while(!subject.TryGetFireWarning(camera,out prior) || !prior.AimLocked || prior.Remaining>.16f)
        {
            Require(Time.time<limit && Shots==0,"missing freeze");
            yield return null;
        }
        var muzzle=pose.ChargingMuzzle.position;
        var mark=subject.AimPoint;
        var axis=(mark-muzzle).normalized;
        player.ReturnToFloor(from+Vector3.right*.85f,0,0);
        Physics.SyncTransforms();
        Require(EyeClear() && subject.TryGetFireWarning(camera,out _) &&
                !Physics.Linecast(muzzle,mark,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"dodge blocked");
        var crossing=mark+axis*.986f;
        Place(ally,crossing,Vector3.back,false);
        Require(EyeClear() && Physics.Raycast(muzzle,axis,out var hit,subject.TuningForProbe.WeaponRange,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<EnemyAI>()==ally &&
            hit.distance>Vector3.Distance(muzzle,mark) && !subject.TryGetFireWarning(camera,out _),
            "ally did not mask continuation");
        float cutAt=Time.time, hp=player.CurrentHealth, friendly=ally.CurrentHealth;
        yield return null;
        Park(ally,5);
        Require(Shots==0 && (!subject.IsWindingUp || subject.WarningSequenceForProbe!=prior.Sequence),
            "stale windup survived final-pose occlusion");
        limit=Time.time+4.2f;
        SentinelFireWarning next;
        while(!subject.TryGetFireWarning(camera,out next))
        {
            Require(Time.time<limit && Shots==0,"no fresh warning");
            yield return null;
        }
        Require(next.Sequence!=prior.Sequence && !next.AimLocked && next.Remaining>=subject.TuningForProbe.WindupSeconds-.04f,
            "stale progress");
        while(Shots==0)
        {
            Require(Time.time<limit && subject.TryGetFireWarning(camera,out var visible) && visible.Sequence==next.Sequence,
                "broken second warning");
            yield return null;
        }
        float age=Time.time-cutAt;
        Require(age>=subject.TuningForProbe.WindupSeconds && ally.CurrentHealth==friendly && Shots==1 &&
            Mathf.Abs(hp-player.CurrentHealth-subject.TuningForProbe.Damage)<.01f,"restarted too late or false hit");
        Debug.Log($"BOREPROBE_CROSS type={subject.Type} lateMask=True fresh=True prior={prior.Sequence} next={next.Sequence} elapsed={age:F3}");
    }

    private IEnumerator Interrupt(bool friendly,bool embedded)
    {
        step="acquire";
        var pose=subject.GetComponent<SentinelPose>();
        var camera=player.PlayerCamera;
        Require(pose && pose.Bound && pose.ChargingMuzzle,"missing live barrel");
        var tuning=subject.TuningForProbe;
        float hp=player.CurrentHealth, friendHp=ally.CurrentHealth;
        Place(subject,new Vector3(-6f,1f,-3f),Vector3.back,true);
        float until=Time.time+3f;
        SentinelFireWarning first;
        while (!subject.TryGetFireWarning(camera,out first) || !first.AimLocked || first.Remaining>.145f)
        {
            Require(Time.time<until && Shots==0,"no first full freeze");
            yield return null;
        }

        step="block";
        Vector3 start=subject.transform.position, muzzle=pose.ChargingMuzzle.position, mark=subject.AimPoint;
        Require(FirstHit(muzzle,mark).GetComponentInParent<PlayerController>()==player,"first ray not clear");
        var point=Vector3.Lerp(muzzle,mark,.2f);
        GameObject barrier=null;
        Collider blocker;
        if (friendly)
        {
            if(TestScreen)
            {
                point=Vector3.Lerp(start,mark,.40f);
                point.x+=(muzzle.x-start.x)*.25f;
            }
            else if(embedded) point=muzzle+SentinelTactics.Flat(muzzle-start).normalized*.13f;
            else point.x+=Mathf.Sign(muzzle.x-start.x)*.09f;
            point.y=1f;
            Place(ally,point,Vector3.back,false);
            blocker=ally.GetComponent<CapsuleCollider>();
        }
        else
        {
            barrier=new GameObject("QA short rail"){layer=RuntimeNavMeshBuilder.GeometryLayer};
            barrier.transform.position=point;
            var box=barrier.AddComponent<BoxCollider>();
            box.size=new Vector3(.74f,.24f,.16f);
            blocker=box;
            Physics.SyncTransforms();
        }
        bool BlocksOriginal()=>blocker && blocker.enabled && (embedded
            ? (blocker.ClosestPoint(muzzle)-muzzle).sqrMagnitude<.000001f
            : FirstHit(muzzle,mark)==blocker);
        bool BlocksEye()=>FirstHit(start+Vector3.up*EnemyAI.EyeOffset,mark)==blocker;
        Require(BlocksOriginal() && EyeClear()!=TestScreen && BlocksEye()==TestScreen,"incorrect interruption geometry");
        if(embedded)
        {
            var outgoing=FirstHit(muzzle,mark);
            Require(outgoing.GetComponentInParent<PlayerController>()==player,
                "expected outward ray to skip the enclosing capsule");
            Debug.Log($"BOREPROBE_CLIP inside=True outwardPlayer=True body={blocker.name} eye=True");
        }
        Require(!subject.TryGetFireWarning(camera,out _),"blocked HUD cue still active");
        yield return null;
        Require(!subject.IsWindingUp && (TestScreen || subject.HasLineOfSight) && EyeClear()!=TestScreen && Shots==0 &&
            player.CurrentHealth==hp && ally.CurrentHealth==friendHp,"first warning not canceled cleanly");

        if (TestScreen)
        {
            step="yield";
            float untilHold=Time.time+SentinelAwareness.ReacquisitionSeconds*.8f;
            while (Time.time<untilHold)
            {
                Require(!subject.IsWindingUp && !EyeClear() && Shots==0 &&
                    (subject.AimPoint-mark).sqrMagnitude<.0001f &&
                    SentinelTactics.Flat(subject.transform.position-start).sqrMagnitude<.05f*.05f,
                    "chased through a friend, changed the last visual mark or fired blindly");
                yield return null;
            }
            Require(!subject.HasLineOfSight,"full interruption did not invalidate sight");
        }

        step="reposition";
        until=Time.time+6f;
        SentinelFireWarning retry;
        while (!subject.TryGetFireWarning(camera,out retry))
        {
            Require(Time.time<until && Shots==0 && player.CurrentHealth==hp && ally.CurrentHealth==friendHp,
                "no fresh warning from a viable firing lane");
            yield return null;
        }
        Vector3 delta=subject.transform.position-start;
        float shift=new Vector2(delta.x,delta.z).magnitude;
        if (TestScreen)
        {
            var motor=subject.GetComponent<NavMeshMovementAgent>();
            Require(BlocksEye() && subject.HasLineOfSight && EyeClear() &&
                Mathf.Abs(delta.x)>.5f && Mathf.Abs(delta.x)>Mathf.Abs(delta.z) &&
                motor.IsUsingNavMesh && motor.FailedPaths==0 && subject.RecoveryCount==0,
                $"no lateral reacquisition around the stationary ally delta={delta:F3}");
            Debug.Log($"BOREPROBE_YIELD eyeBlocked=True gunBlocked=True firstCanceled=True sideM={delta.x:F3} forwardM={-delta.z:F3} reobserved=True nav=True");
        }
        Require(retry.Sequence>first.Sequence && shift>.4f && shift<=2.1f && retry.Remaining>=tuning.WindupSeconds-.01f &&
            BlocksOriginal(),$"invalid retry prior={first.Sequence} next={retry.Sequence} shift={shift:F3} " +
            $"remaining={retry.Remaining:F3} expected={blocker.name} position={subject.transform.position:F3}");
        float began=Time.time;
        bool locked=false;
        Vector3 frozen=default;
        step="rearm";
        while (Shots==0)
        {
            Require(Time.time<until && subject.TryGetFireWarning(camera,out var visible) &&
                visible.Sequence==retry.Sequence && ally.CurrentHealth==friendHp && player.CurrentHealth==hp,
                "missed or replaced second warning");
            if (subject.AttackWindup01>=1f-.15f/tuning.WindupSeconds)
            {
                if (!locked) frozen=subject.AimPoint;
                locked=true;
                Require(Vector3.Distance(frozen,subject.AimPoint)<.001f,"frozen mark drifted");
            }
            yield return null;
        }
        float duration=Time.time-began;
        float damage=hp-player.CurrentHealth;
        Vector3 from=subject.LastShotOrigin, end=subject.LastShotEnd;
        var tube=pose.ChargingMuzzle;
        float releaseError=Vector3.Distance(from,tube.position);
        float angle=Vector3.Angle(frozen-from,end-from);
        Require(locked && duration>=tuning.WindupSeconds-.01f && subject.FireFlashRemaining>0f &&
            Shots==1 && subject.PlayerImpactsForProbe==1 && subject.DamageEventsForProbe==1 &&
            Mathf.Abs(damage-tuning.Damage)<.01f && ally.CurrentHealth==friendHp,"invalid fresh shot or damage");
        Require(EyeClear() && BlocksOriginal() && FirstHit(from,frozen).GetComponentInParent<PlayerController>()==player &&
            releaseError<.001f && angle<.1f,"release ray, barrel or persistent obstruction mismatch");
        Require(((ISentinelBore)pose).TryGetChargingBore(out var bore) &&
            Physics.Raycast(bore.Origin,bore.Axis,out var physical,tuning.WeaponRange,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            physical.collider.GetComponentInParent<PlayerController>()==player &&
            Vector3.Distance(physical.point,end)<.001f,"shot missed physical bore or used a different contact point");
        // Let the real LateUpdate discharge, tracer and observer run at the firing point.
        yield return null;
        Require(pose.Muzzle==tube && pose.Recoil>0f && Shots==1,"visual discharge used another barrel");
        Debug.Log($"BOREPROBE_CASE type={subject.Type} obstacle={(TestScreen ? "fullAlly" : embedded ? "insideAlly" : friendly ? "ally" : "rail")} eye={!TestScreen} cut=True canceled=True " +
            $"prior={first.Sequence} next={retry.Sequence} beforeMs={first.Remaining*1000f:F1} shiftM={shift:F3} " +
            $"windupMs={duration*1000f:F1} requiredMs={tuning.WindupSeconds*1000f:F1} damage={damage:F1} friendDamage={friendHp-ally.CurrentHealth:F1} " +
            $"originMm={releaseError*1000f:F3} aimDeg={angle:F3}");
        if (barrier) { barrier.SetActive(false); Destroy(barrier); }
    }

    private int Shots=>subject.PlayerImpactsForProbe+subject.MissedShotsForProbe;
    private bool EyeClear()=>SentinelVision.CanSee(subject.transform.position+Vector3.up*EnemyAI.EyeOffset,
        subject.transform.forward,player.PlayerCamera.transform.position,subject.TuningForProbe.SightRange,player);

    private static Collider FirstHit(Vector3 from,Vector3 target)
    {
        Require(Physics.Linecast(from,target,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),
            $"empty physical lane from {from:F3} to {target:F3}");
        return hit.collider;
    }

    private static void Park(EnemyAI actor,int index)=>Place(actor,new Vector3(15f,1f,-4f+index*2.5f),Vector3.left,false);
    private static void Place(EnemyAI actor,Vector3 position,Vector3 forward,bool active)
    {
        var navigation=actor.GetComponent<NavMeshMovementAgent>();
        actor.enabled=false;
        navigation.enabled=false;
        actor.transform.SetPositionAndRotation(position,Quaternion.LookRotation(forward));
        navigation.enabled=active;
        actor.enabled=active;
        Physics.SyncTransforms();
    }

    private static void Require(bool value,string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }
}
#endif
