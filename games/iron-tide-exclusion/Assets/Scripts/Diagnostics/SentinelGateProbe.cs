#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Open the authored north shutter through its relay. Three live AI cases,
// then a stationary occupant to isolate collision and death clearance.
// All four cases retain the real colliders, motor and damage system.
[DefaultExecutionOrder(180)]
public sealed class SentinelGateProbe : MonoBehaviour
{
    private PlayerController player;
    private CharacterController body;
    private SentinelGateContact contacts;
    private WeaponSystem gun;
    private EnemyAI[] roster, guards;
    private Bounds gate;
    private bool forward, done;
    private int errors, cases;
    private int previousRate,hz=120,stalls;
    private float previousStep;
    private bool stallTest;
    private readonly System.Collections.Generic.List<Vector3> track=new(32);
    private float deadline;
    private string stage="setup";
    private Vector3 Feet(float z) => new Vector3(gate.center.x,-.075f,gate.center.z+z);
    private enum Approach { Moving, Wounded, Blocked }

    // Crossing the station's Z coordinate elsewhere is insufficient. Require
    // the full capsule to enter from the south and sample both halves of this
    // specific opening, with no jump or shortcut around the gate returns.
    private struct Crossing
    {
        private Vector3 previous;
        private bool started;
        private int halves;
        public int samples;
        public float peakStep,offset;
        public void Track(Bounds gate,Vector3 position,float radius)
        {
            if (!started)
            {
                Require(position.z+radius<gate.min.z,"crossing did not start south of gate");
                started=true;
            }
            else
            {
                peakStep=Mathf.Max(peakStep,SentinelTactics.Flat(position-previous).magnitude);
                Require(peakStep<.25f,$"discontinuous gate step {peakStep:F5}m dt={Time.deltaTime:F5}s from={previous:F4} to={position:F4}");
            }
            previous=position;
            if (position.z<gate.min.z || position.z>gate.max.z) return;
            samples++;
            halves|=position.z<gate.center.z ? 1 : 2;
            offset=Mathf.Max(offset,Mathf.Abs(position.x-gate.center.x));
            Require(offset+radius<=gate.extents.x+.02f,$"crossing outside shutter {position:F3}");
        }
        public bool Cleared(Bounds gate,float radius) => halves==3 && previous.z-radius>gate.max.z;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(),"-gateprobe")>=0)
            new GameObject("North shutter traffic verification").AddComponent<SentinelGateProbe>();
    }

    private void OnEnable() => Application.logMessageReceived+=Observe;
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        if(player)player.ProbeStride=null;
        Time.captureDeltaTime=previousStep;
        Application.targetFrameRate=previousRate;
    }
    private void Observe(string message,string trace,LogType type)
    {
        if (type is LogType.Error or LogType.Exception or LogType.Assert) errors++;
    }

    private IEnumerator Start()
    {
        previousRate=Application.targetFrameRate;
        previousStep=Time.captureDeltaTime;
        var args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"-gatehz");
        if(index>=0 && (index+1>=args.Length || !int.TryParse(args[index+1],out hz) || hz is not (24 or 60 or 120 or 144)))
        {
            Finish(false,"invalid step rate");
            yield break;
        }
        stallTest=Array.IndexOf(args,"-gatestall")>=0;
        Application.targetFrameRate=-1;
        Time.captureDeltaTime=1f/hz;
        deadline=Time.realtimeSinceStartup+35f;
        var run=Exercise();
        while (!done)
        {
            bool more;
            try { more=run.MoveNext(); }
            catch (Exception ex) { Finish(false,ex.ToString()); yield break; }
            if (!more || errors>0)
            {
                Finish(!more && cases==4 && errors==0 && stalls==(stallTest?2:0),"missing cases or runtime errors");
                yield break;
            }
            yield return null;
        }
    }

    private void Update()
    {
        if (!done && deadline>0f && Time.realtimeSinceStartup>deadline) Finish(false,"watchdog");
    }

    private void Finish(bool passed,string reason)
    {
        if(done)return;
        done=true;
        if(player) player.ProbeInput=null;
        if(passed)Debug.Log($"GATEPROBE_PASS cases={cases} shots={gun.Shots} hits={gun.Hits} hp={player.CurrentHealth:F1} controlled=True errors=0 hz={hz} stalls={stalls}");
        else Debug.LogError($"GATEPROBE_FAIL stage={stage} cases={cases} errors={errors} reason={reason}");
        Application.Quit(passed ? 0 : 61);
    }

    private static void Require(bool valid,string reason)
    {
        if (!valid) throw new InvalidOperationException(reason);
    }

    private IEnumerator Exercise()
    {
        var level=FindAnyObjectByType<HeliosStation>();
        var mission=MissionDirector.Instance;
        player=PlayerController.Instance;
        gun=FindAnyObjectByType<WeaponSystem>();
        roster=PatrolFixtures.All();
        guards=PatrolFixtures.Rifles(roster,EnemyType.Guardian);
        Require(MissionSession.IsAutomated && MissionSession.Playing && MissionSession.Mode==ArenaMode.Sweep &&
            MissionSession.MissionId==MissionSession.StationId && MissionSession.Difficulty=="standard" &&
            mission && level && !level.NorthGate.activeSelf && player && gun && gun.CurrentSlot==0 && gun.Shots==0 &&
            PatrolFixtures.Station(roster) && guards.Length==2 && RuntimeNavMeshBuilder.Instance.IsBuilt,"station fixture unavailable");
        body=player.GetComponent<CharacterController>();
        contacts=player.gameObject.AddComponent<SentinelGateContact>();
        var gateShape=level.NorthGate.GetComponent<BoxCollider>();
        gate=new Bounds(gateShape.transform.TransformPoint(gateShape.center),Vector3.Scale(gateShape.size,gateShape.transform.lossyScale));
        foreach(var actor in roster) Park(actor);
        player.ProbeInput=()=>new OperatorInput(forward?Vector2.up:Vector2.zero,Vector2.zero,OperatorAction.None);
        gun.enabled=false;
        Physics.SyncTransforms();
        yield return null;
        Require(mission.RouteGateOpened && RuntimeNavMeshBuilder.Instance.IsBuilt,"north shutter must be open at spawn");
        while(player.ProtectionSeconds>0f) yield return null;
        Require(body.enabled && body.detectCollisions && gate.size.x>2f*body.radius &&
            NavMesh.SamplePosition(Feet(-3.5f),out var near,.4f,NavMesh.AllAreas) &&
            NavMesh.SamplePosition(Feet(3.1f),out var far,.4f,NavMesh.AllAreas) &&
            !NavMesh.Raycast(near.position,far.position,out _,NavMesh.AllAreas),"no walkable gate");
        Debug.Log($"GATE_SETUP center={gate.center:F2} width={gate.size.x:F2} depth={gate.size.z:F2} radius={body.radius:F2} skin={body.skinWidth:F3} shield={player.ProtectionSeconds:F2}");
        foreach(var test in new[]{Convoy(),PlayerPass(guards[1],Approach.Moving),
            PlayerPass(guards[0],Approach.Wounded),PlayerPass(guards[1],Approach.Blocked)})
        {
            while(test.MoveNext()) yield return null;
            ++cases;
            forward=false;
            foreach(var actor in guards) Park(actor);
            yield return null;
        }
    }

    private void Park(EnemyAI actor)
    {
        actor.enabled=false;
        actor.GetComponent<NavMeshMovementAgent>().enabled=false;
        actor.transform.position=new Vector3(15f,1f,-4f+Array.IndexOf(roster,actor)*2.5f);
    }

    private NavMeshMovementAgent Place(EnemyAI actor,float z,Vector3 direction)
    {
        var nav=actor.GetComponent<NavMeshMovementAgent>();
        actor.transform.SetPositionAndRotation(Feet(z)+Vector3.up*NavMeshMovementAgent.PivotHeight,
            Quaternion.LookRotation(direction));
        nav.enabled=actor.enabled=true;
        Physics.SyncTransforms();
        Require(nav.IsUsingNavMesh && actor.GetComponent<CapsuleCollider>().enabled,"failed to bind live guardian");
        return nav;
    }

    private IEnumerator Convoy()
    {
        stage="convoy";
        var lead=Place(guards[0],-1.9f,Vector3.forward);
        var rear=Place(guards[1],-3.8f,Vector3.forward);
        Vector3 clue=Feet(3.15f);
        foreach(var actor in guards) actor.ReceivePulse(clue);
        float start=Time.time,first=-1f,closest=float.PositiveInfinity;
        float radius=guards[0].GetComponent<CapsuleCollider>().radius;
        Crossing front=default,back=default;
        while(true)
        {
            Vector3 a=guards[0].transform.position,b=guards[1].transform.position;
            float age=Time.time-start;
            closest=Mathf.Min(closest,SentinelTactics.Flat(a-b).magnitude);
            Require(age<4.5f && lead.IsUsingNavMesh && rear.IsUsingNavMesh && lead.FailedPaths+rear.FailedPaths==0 &&
                lead.RecoveryCount+rear.RecoveryCount==0 && !guards[0].IsWindingUp && !guards[1].IsWindingUp,
                $"convoy blocked a={a:F3} b={b:F3} age={age:F3} closest={closest:F3}");
            front.Track(gate,a,radius);
            back.Track(gate,b,radius);
            float clear=gate.max.z+radius;
            if(first<0f && a.z>clear)first=age;
            if(b.z>clear)
            {
                Require(first>=0f && first<age && front.Cleared(gate,radius) && back.Cleared(gate,radius) &&
                    closest>=2f*radius-.02f,$"convoy overlap or incomplete crossing gap={closest:F3}");
                Debug.Log($"GATE_CASE route=convoy clue=controlled firstS={first:F3} secondS={age:F3} minCenterM={closest:F3} maxOffsetM={Mathf.Max(front.offset,back.offset):F3} samples={front.samples}+{back.samples} yields={lead.PassageCounters.plans+rear.PassageCounters.plans} recoveries=0");
                yield break;
            }
            yield return null;
        }
    }

    private IEnumerator PlayerPass(EnemyAI actor,Approach approach)
    {
        bool withdraw=approach==Approach.Wounded, close=approach==Approach.Blocked;
        stage=approach.ToString();
        // A live guardian can clear its own firing lane before the fourth
        // hit. In the collision fixture stop decisions, not collision or
        // damage. This makes death the sole reason the route opens.
        player.ReturnToFloor(Feet(close?-.94f:-3.55f),0f,0f);
        var nav=Place(actor,withdraw?gate.extents.z+.72f:0f,Vector3.back);
        var capsule=actor.GetComponent<CapsuleCollider>();
        contacts.Occupant=capsule;
        if(close)
        {
            actor.enabled=false;
            Require(capsule.enabled && !capsule.isTrigger && nav.IsUsingNavMesh && actor.CurrentHealth==actor.MaxHealth,
                "invalid stationary occupant");
        }
        float start=Time.time,end=start+6f,contact=0f,closest=float.PositiveInfinity;
        var startGuard=actor.transform.position;
        int shots=gun.Shots,touchFrames=0;
        while(!close && !actor.HasLineOfSight)
        {
            Require(Time.time-start<1.5f,"no initial contact");
            yield return null;
        }
        if(withdraw)
        {
            Fire(actor);
            float due=Time.time+.15f;
            while(Time.time<due)yield return null;
            Fire(actor);
            while(actor.BraceAge<.25f)
            {
                Require(Time.time-start<2f,$"no defensive step hp={actor.CurrentHealth} pos={actor.transform.position:F3} route={actor.WithdrawalForProbe}");
                yield return null;
            }
        }
        var route=actor.WithdrawalForProbe;
        var previous=player.transform.position;
        float entered=Time.time,nextShot=0f,hold=0f;
        bool obstructed=false,repositioned=false;
        Crossing crossing=default;
        crossing.Track(gate,previous,body.radius);
        bool inject=stallTest && (withdraw||close);
        float framePeak=0f;
        player.ProbeStride=track.Add;
        forward=true;
        while(player.transform.position.z<gate.max.z+body.radius+.3f)
        {
            // Inject a 58 ms frame during a full-speed crossing, and a
            // separate 125 ms one while pinned against an intact defender.
            bool slow=inject && (withdraw?previous.z>=gate.min.z-.25f:hold>.05f);
            if(slow)Time.captureDeltaTime=withdraw?.058f:.125f;
            track.Clear();
            yield return null;
            if(slow)Time.captureDeltaTime=1f/hz;
            var position=player.transform.position;
            float distance=SentinelTactics.Flat(position-actor.transform.position).magnitude;
            float delta=SentinelTactics.Flat(position-previous).magnitude;
            Require(track.Count>0 && (position-track[^1]).sqrMagnitude<1e-8f,"untracked change in position");
            foreach(var point in track)crossing.Track(gate,point,body.radius);
            framePeak=Mathf.Max(framePeak,delta);
            if(!slow)Require(delta<.25f,$"discontinuous frame delta={delta:F5} dt={Time.deltaTime:F5} n={track.Count}");
            else
            {
                float dt=Time.deltaTime;
                float duration=withdraw?.058f:.125f;
                Require(Mathf.Abs(dt-duration)<.0001f && track.Count>1 &&
                    (withdraw?Mathf.Abs(delta-5.2f*duration)<.001f:contacts.Touched && delta<.005f && capsule.enabled),
                    $"bad slow frame t={dt:F6} moved={delta:F5} n={track.Count} touched={contacts.Touched}");
                Debug.Log($"GATE_STALL route={stage} dt={dt:F6} deltaM={delta:F5} segments={track.Count} peakStepM={crossing.peakStep:F5} contact={contacts.Touched} solid={capsule.enabled}");
                ++stalls;
                inject=false;
            }
            repositioned|=actor.IsRepositioning;
            previous=position;
            if(capsule.enabled)closest=Mathf.Min(closest,distance);
            Require(Time.time<end && body.enabled && body.detectCollisions && player.ProtectionSeconds==0f &&
                !MissionDirector.IsGameOver && (actor.State==EnemyState.Dead || nav.IsUsingNavMesh) &&
                nav.FailedPaths==0 && nav.RecoveryCount==0,
                $"failed passage player={position:F3} guard={actor.transform.position:F3} route={route} contact={contact:F3} gap={closest:F3} shots={gun.Shots-shots} step={crossing.peakStep:F3}");
            if(contacts.Touched) ++touchFrames;
            bool stopped=capsule.enabled && contacts.Touched &&
                (body.collisionFlags&CollisionFlags.Sides)!=0 && delta<Time.deltaTime*.25f;
            hold=stopped ? hold+Time.deltaTime : 0f;
            contact=Mathf.Max(contact,hold);
            if (close && capsule.enabled)
            {
                Require(position.z<gate.min.z && SentinelTactics.Flat(actor.transform.position-startGuard).magnitude<.01f,
                    $"stationary gate bypass player={position:F3} occupant={actor.transform.position:F3}");
                if(!stopped || contact<.2f || Time.time<nextShot) continue;
                obstructed=true;
                Fire(actor);
                nextShot=Time.time+.15f;
                Debug.Log($"GATE_CONTACT fixture=stationary shot={gun.Shots-shots} stoppedS={contact:F3} playerZ={position.z:F3} guardHp={actor.CurrentHealth:F1} solid={capsule.enabled}");
            }
        }
        player.ProbeStride=null;
        float shifted=SentinelTactics.Flat(actor.transform.position-startGuard).magnitude;
        Require(crossing.Cleared(gate,body.radius) && Mathf.Abs(player.transform.position.x-gate.center.x)<gate.extents.x &&
            closest>=body.radius+capsule.radius-body.skinWidth-.025f &&
            (close ? obstructed && !capsule.enabled && actor.State==EnemyState.Dead && gun.Shots-shots==4 :
             withdraw ? route!=WithdrawalRoute.None && actor.CurrentHealth>0f && gun.Shots-shots==2 :
                repositioned && shifted>1f && gun.Shots==shots && actor.CurrentHealth==actor.MaxHealth),
            $"invalid crossing gap={closest:F3} blocked={obstructed} stopped={contact:F3} route={route} hp={actor.CurrentHealth} shots={gun.Shots-shots} shifted={shifted:F3}");
        Debug.Log($"GATE_CASE route={stage} fixture={(close?"stationary":"live")} retreat={route} travelS={Time.time-entered:F3} stoppedS={contact:F3} touchFrames={touchFrames} minCenterM={closest:F3} peakStepM={crossing.peakStep:F3} peakFrameM={framePeak:F5} samples={crossing.samples} offsetM={crossing.offset:F3} shiftedM={shifted:F3} shots={gun.Shots-shots} guardHp={actor.CurrentHealth:F1} recoveries=0 shield=0");
    }

    private void Fire(EnemyAI actor)
    {
        int hits=gun.Hits;
        float hp=actor.CurrentHealth;
        player.PlayerCamera.transform.LookAt(actor.transform.position+Vector3.up*.12f);
        Physics.SyncTransforms();
        Require(gun.TryFireForTest() && gun.Hits==hits+1 && actor.CurrentHealth<hp,"P7 did not hit gate occupant");
    }
}
#endif
