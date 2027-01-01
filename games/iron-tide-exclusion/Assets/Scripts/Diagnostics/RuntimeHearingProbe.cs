#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// Controlled test of actual shot, damage and pulse emitters. Each receiver is
// a native station or dock guard. No direct noise, hit, aim or AI commands.
[DefaultExecutionOrder(180)]
public sealed class RuntimeHearingProbe : MonoBehaviour
{
    private PlayerController player;
    private WeaponSystem weapon;
    private Vector3 station;
    private string phase="setup";
    private int errors, cases;
    private float deadline;
    private bool done;
    private static readonly bool WalkTest=Array.IndexOf(Environment.GetCommandLineArgs(),"-pulsestep")>=0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(),"-hearingprobe")>=0)
            new GameObject("Acoustic bearing verification").AddComponent<RuntimeHearingProbe>();
    }

    private void OnEnable()=>Application.logMessageReceived+=Observe;
    private void OnDisable()=>Application.logMessageReceived-=Observe;
    private void Observe(string message,string trace,LogType type)
    {
        if (type is LogType.Error or LogType.Exception or LogType.Assert) ++errors;
    }

    private IEnumerator Start()
    {
        deadline=Time.realtimeSinceStartup+24f;
        var test=Exercise();
        while(!done)
        {
            bool next;
            try { next=test.MoveNext(); }
            catch(Exception ex) { Finish(false,ex.ToString()); yield break; }
            if(!next || errors!=0)
            {
                Finish(!next && errors==0 && cases==(WalkTest ? 7 : 5),"runtime errors or incomplete checks");
                yield break;
            }
            yield return null;
        }
    }

    private void Update()
    {
        if(!done && deadline>0 && Time.realtimeSinceStartup>deadline) Finish(false,"watchdog");
    }

    private void Finish(bool ok,string reason)
    {
        if(done)return;
        done=true;
        if(ok) Debug.Log($"HEARINGPROBE_PASS mission={MissionSession.MissionId} cases={cases} shots={(WalkTest ? 4 : 3)} pulses=1 isolated=True errors=0");
        else Debug.LogError($"HEARINGPROBE_FAIL mission={MissionSession.MissionId} phase={phase} cases={cases} errors={errors} reason={reason}");
        Application.Quit(ok ? 0 : 58);
    }

    private IEnumerator Exercise()
    {
        player=FindAnyObjectByType<PlayerController>();
        weapon=FindAnyObjectByType<WeaponSystem>();
        var actors=PatrolFixtures.All();
        var scouts=Array.FindAll(actors,a=>a.Type==EnemyType.Scout);
        var guards=Array.FindAll(actors,a=>a.Type==EnemyType.Guardian);
        Require(player && weapon && player.PlayerCamera && guards.Length>=2 && scouts.Length>=2 &&
            MissionSession.IsAutomated && MissionSession.Playing && !MissionSession.AtTide &&
            RuntimeNavMeshBuilder.Instance && RuntimeNavMeshBuilder.Instance.IsBuilt,"requires the station or dock");
        for(int i=0;i<actors.Length;i++) Park(actors[i],i);
        player.enabled=weapon.enabled=false;
        Vector3 feet=MissionSession.AtDock ? new Vector3(0,-.08f,-21.35f) : new Vector3(-6,-.08f,-10.5f);
        station=new Vector3(feet.x,1,feet.z+7.5f);
        player.transform.SetPositionAndRotation(feet,Quaternion.identity);
        var camera=player.PlayerCamera.transform;
        camera.localRotation=Quaternion.identity;
        Physics.SyncTransforms();
        while(player.ProtectionSeconds>0)yield return null;
        int shots=weapon.Shots, pulses=weapon.PulseCount;
        Debug.Log($"HEARING_SETUP controlled=True stationary=True mission={MissionSession.MissionId} hp={player.CurrentHealth:F1} protection={player.ProtectionSeconds:F3}");

        phase="friendly";
        var source=guards[0];
        var listener=scouts[0];
        Require(source.Archetype==DroneRole.Patrol && listener.Archetype==DroneRole.Patrol,
            "missing ordinary gun patrol pair");
        Debug.Log($"HEARING_PAIR source={source.name} listener={listener.name} target={guards[1].name} other={scouts[1].name}");
        Place(source,station,Vector3.back,true);
        float timeout=Time.time+3f;
        float hp=player.CurrentHealth;
        while(!source.IsWindingUp || (1-source.AttackWindup01)*source.TuningForProbe.WindupSeconds>.055f)
        {
            Require(Time.time<timeout && player.CurrentHealth==hp,$"missing live charge state={source.State} los={source.HasLineOfSight} weapon={source.Archetype} eye={source.transform.position} hp={player.CurrentHealth}");
            yield return null;
        }
        Place(listener,station+new Vector3(1.65f,0,-1),Vector3.right,true);
        while(source.FireFlashRemaining<=0)
        {
            Require(Time.time<timeout && !listener.HasLineOfSight,"premature contact");
            yield return null;
        }
        Require(source.PlayerImpactsForProbe==1 && player.CurrentHealth<hp && listener.FriendHeadingsForProbe==1 &&
            listener.NoiseAcceptedForProbe==0 && listener.State==EnemyState.Patrol,"ally discharge became an attack destination or was ignored");
        Park(source,Array.IndexOf(actors,source));
        float by=Time.time+.095f;
        while(Time.time<by)yield return null;
        Require(listener.BearingTurnForProbe>8f && !listener.HasLineOfSight && !listener.IsWindingUp &&
            listener.State==EnemyState.Patrol,"did not orient without pursuing ally");
        Debug.Log($"HEARING_CASE cue=ally shot=True turn={listener.BearingTurnForProbe:F2} acquired=False");
        ++cases;

        phase="rifle";
        float prior=listener.BearingTurnForProbe;
        camera.rotation=Quaternion.LookRotation(Vector3.back);
        Fire();
        Require(listener.RifleHeadingsForProbe==1 && listener.RifleAcceptedForProbe==1 &&
            listener.ImpactHeadingsForProbe==0 && listener.State==EnemyState.Investigate,"clear gunshot did not replace friendly bearing");
        by=Time.time+.13f;
        while(Time.time<by && !listener.HasLineOfSight)yield return null;
        float turned=listener.BearingTurnForProbe-prior;
        Require(turned>12f && listener.CurrentHealth==listener.MaxHealth && !listener.IsWindingUp,"missing rifle response or blind shot");
        Debug.Log($"HEARING_CASE cue=rifle accepted={listener.RifleAcceptedForProbe} turn={turned:F2} hurt=False");
        ++cases;
        Park(listener,Array.IndexOf(actors,listener));

        phase="impact";
        by=Time.time+.28f;
        while(Time.time<by)yield return null;
        var target=guards[1];
        Place(target,station,Vector3.forward,true);
        camera.LookAt(target.transform.position);
        Fire();
        Require(target.CurrentHealth<target.MaxHealth && target.CurrentHealth>0 && target.ImpactHeadingsForProbe==1 &&
            !target.HasLineOfSight,"back shot missing or target already tracking");
        by=Time.time+.20f;
        while(Time.time<by)yield return null;
        Require(target.BearingTurnForProbe>20 && !target.HasLineOfSight && !target.IsWindingUp,
            "back hit supplied a target or failed to turn");
        Debug.Log($"HEARING_CASE cue=impact turn={target.BearingTurnForProbe:F2} damage={target.MaxHealth-target.CurrentHealth:F1} sight=False");
        ++cases;
        Park(target,Array.IndexOf(actors,target));

        phase="muffled";
        var remote=scouts[1];
        var wall=new GameObject("Acoustic divider"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        wall.transform.position=station-Vector3.forward*3.75f;
        wall.AddComponent<BoxCollider>().size=new Vector3(5,3,.25f);
        Place(remote,station,Vector3.back,true);
        camera.LookAt(remote.transform.position);
        Fire();
        Vector3 estimate=remote.AimPoint;
        Require(remote.RifleAcceptedForProbe==1 && remote.MuffledAcceptedForProbe==1 &&
            remote.RifleHeadingsForProbe==0 && remote.CurrentHealth==remote.MaxHealth &&
            estimate.z>wall.transform.position.z+RuntimeNavMeshBuilder.Radius && estimate.z<station.z-.5f &&
            Vector3.Distance(estimate,feet)>3f,"wall did not keep the hidden firing position private");
        by=Time.time+.41f;
        while(Time.time<by)
        {
            Require(!remote.HasLineOfSight && !remote.IsWindingUp && remote.PlayerImpactsForProbe==0,"tracked through screen");
            yield return null;
        }
        Debug.Log($"HEARING_CASE cue=muffled accepted={remote.MuffledAcceptedForProbe} immediateBearing=False damage=0 estimate={estimate:F2} wallZ={wall.transform.position.z:F2} sourceZ={feet.z:F2}");
        ++cases;

        phase="pulse";
        if(WalkTest) Place(listener,feet+new Vector3(0f,1.08f,1.85f),Vector3.forward,true);
        weapon.PulseForTest();
        Require(remote.IsPulseRevealed && !remote.IsWindingUp && weapon.PulseCount==pulses+1 && weapon.Shots==shots+3,
            "pulse or ammunition count missing");
        Vector3 decoy=remote.AimPoint;
        Require(decoy.z>feet.z+.75f && decoy.z<wall.transform.position.z &&
            remote.State==EnemyState.Investigate,"decoy was behind the divider or not investigated");
        Debug.Log($"HEARING_CASE cue=pulse point={decoy:F2} wallZ={wall.transform.position.z:F2} alert=True sight=False");
        ++cases;
        if(WalkTest)
        {
            phase="quiet step";
            Require(!listener.HasLineOfSight && listener.State==EnemyState.Investigate &&
                (listener.AimPoint-decoy).sqrMagnitude<.001f,"nearby listener did not follow the same pulse");
            int priorSteps=listener.DeferredStepsForProbe, priorShots=listener.RifleAcceptedForProbe;
            player.ReturnToFloor(feet,0,0);
            player.ProbeInput=()=>new OperatorInput(Vector2.right,Vector2.zero,OperatorAction.None);
            player.enabled=true;
            by=Time.time+.45f;
            while(listener.DeferredStepsForProbe==priorSteps)
            {
                Require(Time.time<by && !listener.IsWindingUp && !listener.HasLineOfSight &&
                    (listener.AimPoint-decoy).sqrMagnitude<.001f,"quiet walk overrode the pulse or emitted no nearby step");
                yield return null;
            }
            player.enabled=false;
            player.ProbeInput=null;
            Require(!player.IsSprinting && player.Grounded && !listener.IsWindingUp && !listener.HasLineOfSight &&
                listener.State==EnemyState.Investigate && (listener.AimPoint-decoy).sqrMagnitude<.001f,
                "ordinary walking broke the decoy");
            Debug.Log($"HEARING_CASE cue=walk deferred={listener.DeferredStepsForProbe-priorSteps} grounded=True decoy={decoy:F2} operator={player.transform.position:F2}");
            ++cases;

            phase="loud override";
            camera.rotation=Quaternion.LookRotation(Vector3.back);
            Fire();
            Require(listener.RifleAcceptedForProbe==priorShots+1 && !listener.HasLineOfSight && !listener.IsWindingUp &&
                (listener.AimPoint-player.transform.position).sqrMagnitude<.001f &&
                (listener.AimPoint-decoy).sqrMagnitude>1f && weapon.Shots==shots+4,
                "nearby unobstructed discharge did not break the decoy");
            Debug.Log($"HEARING_CASE cue=override rifle=True newClue={listener.AimPoint:F2} directSight=False");
            ++cases;
        }
        Destroy(wall);
    }

    private void Fire()
    {
        Physics.SyncTransforms();
        int before=weapon.MagazineAmmo;
        Require(weapon.TryFireForTest() && weapon.MagazineAmmo==before-1,"normal round did not leave magazine");
    }

    private static void Park(EnemyAI actor,int index)=>Place(actor,new Vector3(15f,1f,-4f+index*2.5f),Vector3.left,false);
    private static void Place(EnemyAI actor,Vector3 point,Vector3 direction,bool active)
    {
        var nav=actor.GetComponent<NavMeshMovementAgent>();
        actor.enabled=false;
        nav.enabled=false;
        actor.transform.SetPositionAndRotation(point,Quaternion.LookRotation(direction));
        nav.enabled=active;
        actor.enabled=active;
        Physics.SyncTransforms();
    }

    private static void Require(bool success,string reason)
    {
        if(!success)throw new InvalidOperationException(reason);
    }
}
#endif
