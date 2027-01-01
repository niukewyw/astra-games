#if TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Controlled, off-map contact lane. Uses the deployed operator, production
// machine factory, skill state machine, movement adapter and actual collision.
// The arc cases isolate the production field resolver at a known location.
// The matching input, airborne and timed-field case runs in -kitprobe.
[DefaultExecutionOrder(205)]
public sealed class RuntimeDroneProbe : MonoBehaviour
{
    private static readonly Vector3 Deck=new Vector3(115f,0f,120f);
    private PlayerController player;
    private GameObject fixtures;
    private EnemyAI subject;
    private Vector2 move;
    private OperatorAction controls;
    private bool checkedBracer;
    private int cases,errors;
    private float deadline,stageLimit;
    private string stage="boot";
    private NavMeshData localSurface;
    private NavMeshDataInstance registration;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-droneprobe")>=0)
            new GameObject("Drone contact verification").AddComponent<RuntimeDroneProbe>();
    }
    private void OnEnable()=>Application.logMessageReceived+=Observe;
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        if(fixtures)fixtures.SetActive(false);
        if(registration.valid)registration.Remove();
        if(localSurface)Destroy(localSurface);
    }
    private void Observe(string text,string trace,LogType kind)
    {
        if(kind is LogType.Error or LogType.Exception or LogType.Assert)++errors;
    }
    private void Finish(bool pass,string why)
    {
        if(player)player.ProbeInput=null;
        string status=$"stage={stage} cases={cases} errors={errors} t={Time.time:F2} hp={player?.CurrentHealth:F1} state={subject?.State} phase={subject?.Skill} notices={subject?.SkillWarnings} hits={subject?.SkillImpacts} interrupts={subject?.SkillInterrupts}";
        if(pass)Debug.Log("DRONEPROBE_PASS "+status);
        else Debug.LogError($"DRONEPROBE_FAIL {status} {why}");
        Application.Quit(pass?0:1);
    }
    private IEnumerator Start()
    {
        deadline=Time.realtimeSinceStartup+60f;
        stageLimit=Time.time+12f;
        var run=Exercise();
        for(;;)
        {
            bool more;
            try { more=run.MoveNext(); }
            catch(Exception exception) { Finish(false,exception.ToString()); yield break; }
            if(!more || Time.realtimeSinceStartup>deadline || Time.time>stageLimit || errors>0 || MissionDirector.IsGameOver)
            {
                Finish(!more && errors==0 && cases==9 && checkedBracer && !MissionDirector.IsGameOver,
                    "timeout, early exit or player error");
                yield break;
            }
            yield return null;
        }
    }
    private void Prepare(string name)
    {
        stage=name;
        stageLimit=Time.time+8f;
        move=Vector2.zero;
        controls=OperatorAction.None;
        if(fixtures)fixtures.SetActive(false);
        fixtures=new GameObject("Lane "+name);
        fixtures.transform.SetParent(transform,false);
        player.ReturnToFloor(Deck+Vector3.up*.025f,0f,0f);
    }
    private void Passed(string result)
    {
        ++cases;
        Debug.Log($"DRONEPROBE_CASE stage={stage} role={subject.Archetype} warnings={subject.SkillWarnings} impacts={subject.SkillImpacts} interrupts={subject.SkillInterrupts} {result}");
    }
    private static void Require(bool condition,string reason)
    {
        if(!condition)throw new InvalidOperationException(reason);
    }
    private GameObject Block(Vector3 position,Vector3 size)
    {
        var block=new GameObject("Solid barrier"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        block.transform.SetParent(fixtures?fixtures.transform:transform,false);
        block.transform.position=Deck+position;
        block.AddComponent<BoxCollider>().size=size;
        Physics.SyncTransforms();
        return block;
    }
    private void BuildContactLane()
    {
        // One disconnected, temporary flat patch. Do not rebake or move
        // the map's existing surface, actors or registered obstacles.
        var source=new NavMeshBuildSource
        {
            shape=NavMeshBuildSourceShape.Box,
            transform=Matrix4x4.TRS(Deck+Vector3.down*.15f,Quaternion.identity,Vector3.one),
            size=new Vector3(40,.3f,40)
        };
        var settings=NavMesh.GetSettingsByID(0);
        settings.agentRadius=RuntimeNavMeshBuilder.Radius;
        settings.agentHeight=RuntimeNavMeshBuilder.Height;
        settings.agentClimb=.35f;
        localSurface=NavMeshBuilder.BuildNavMeshData(settings,new List<NavMeshBuildSource>{source},
            new Bounds(Deck,new Vector3(40,6,40)),Vector3.zero,Quaternion.identity);
        Require(localSurface,"isolated navigation data missing");
        registration=NavMesh.AddNavMeshData(localSurface);
        Require(registration.valid,"isolated navigation registration failed");
    }
    private EnemyAI Deploy(DroneRole role,float x,float z,bool watch=true)
    {
        var unit=new GameObject("DroneFixture "+stage+" "+role);
        unit.transform.SetParent(fixtures.transform,false);
        unit.transform.position=Deck+new Vector3(x,NavMeshMovementAgent.PivotHeight,z);
        unit.transform.forward=watch?Vector3.back:Vector3.forward;
        var type=role==DroneRole.Mortar?EnemyType.Guardian:EnemyType.Scout;
        var enemy=GameBootstrap.CreateMachine(unit,type,role,player,Array.Empty<Vector3>(),SentinelTuning.For(type));
        var navigation=unit.GetComponent<NavMeshMovementAgent>();
        Require(navigation.IsUsingNavMesh,"fixture cannot bind the production movement adapter");
        if(role!=DroneRole.Patrol)
            Require(unit.TryGetComponent<DroneRig>(out var rig) && rig.Installed,"missing prefab, hit zones or assembly");
        Require(enemy.Archetype==role && enemy.MaxHealth==SentinelTuning.For(type).Health,"archetype changed base health");
        Physics.SyncTransforms();
        return enemy;
    }
    private void Arc()
    {
        int prior=subject.SkillInterrupts;
        var where=subject.transform.position+Vector3.up*.25f;
        int count=TacticalImpact.Resolve(player.Kit,where,true);
        Require(count>=1 && subject.ArcSuppressed && subject.SkillInterrupts==prior+1 &&
            !subject.SkillActive && !subject.IsWindingUp && subject.SkillWarning=="","arc interruption");
    }
    private OperatorInput InputFrame()
    {
        Vector2 look=Vector2.zero;
        if(controls!=OperatorAction.None && subject && subject.State!=EnemyState.Dead)
        {
            var delta=subject.BodyPoint-player.PlayerCamera.transform.position;
            float yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
            float pitch=-Mathf.Atan2(delta.y,new Vector2(delta.x,delta.z).magnitude)*Mathf.Rad2Deg;
            look=new Vector2(Mathf.DeltaAngle(player.Yaw,yaw),-Mathf.DeltaAngle(player.Pitch,pitch));
        }
        return new OperatorInput(move,look,controls);
    }

    private Collider[] InspectBracer()
    {
        var unit=subject.transform;
        var bracer=subject.Bracer;
        Require(bracer!=null && bracer.Ready && bracer.Rig.Nose==subject.GetComponent<DroneRig>().Outlet &&
            !unit.GetComponent<SentinelPose>() && !unit.GetComponent<SentinelSignals>() &&
            !unit.GetComponent<Collider>() && !unit.Find("ScoutVisual"),"stacked or incomplete K-12");
        var primary=subject.MainHitVolume;
        Require(primary==bracer.Hull && primary.direction==2 && primary.enabled && !primary.isTrigger &&
            PassageYield.PassageRoot(primary)==unit,"missing low torso or passage owner");
        var all=unit.GetComponentsInChildren<Collider>(true);
        Require(all.Length==24,"unexpected physical assembly "+all.Length);
        foreach(var piece in all)
            Require(piece.enabled && (piece==primary || BracerContact.IsLimb(piece)),"invalid part "+piece.name);
        var side=unit.right;
        Require(Physics.Raycast(subject.BodyPoint+side,-side,out var body,2f,PlayerController.QueryMask,
            QueryTriggerInteraction.Ignore) && body.collider==primary,"torso not solid");
        Require(!ShotTrace.Cast(new Ray(unit.position+Vector3.up*.34f+side,-side),2f,out _),"ghost standing hitbox");
        var foot=bracer.Rig.Pin("RFPaw").GetComponentInChildren<Collider>();
        Require(foot && ShotTrace.Cast(new Ray(foot.bounds.center+side*.62f,-side),1f,out var shoe) &&
            shoe.collider==foot,"right forefoot cannot be shot");
        return all;
    }

    // Extra checks use a single K-12, separate from the original nine
    // role scenarios. Real inputs drive the weapon and increment the HUD.
    private IEnumerator Pursuit()
    {
        Prepare("bracer-pursuit");
        subject=Deploy(DroneRole.Ram,0f,10.5f);
        var volumes=InspectBracer();
        var root=subject.transform;
        var foot=subject.Bracer.Rig.Pin("RFPaw");
        var start=root.position;
        var rest=root.InverseTransformPoint(foot.position);
        float stride=0;
        while(subject.Skill!=DronePhase.Brace)
        {
            Require(!subject.IsWindingUp && !subject.ArcSuppressed,"unarmed unit used rifle");
            stride=Mathf.Max(stride,Vector3.Distance(rest,root.InverseTransformPoint(foot.position)));
            yield return null;
        }
        float walk=Vector3.Distance(start,root.position);
        Require(walk>3f && stride>.025f && subject.SkillWarning!="" &&
            subject.GetComponent<NavMeshMovementAgent>().IsUsingNavMesh,
            $"pursuit travel={walk:F3} paw={stride:F3}");
        Arc();
        var wall=Block(new Vector3(0,1.5f,2.3f),new Vector3(5f,3f,.038f));
        var gun=player.Weapon;
        int shots=gun.Shots,hits=gun.Hits;
        int score=MissionDirector.Instance.DisabledEnemies;
        controls=OperatorAction.Aim|OperatorAction.Fire;
        while(gun.Shots==shots)yield return null;
        Require(subject.CurrentHealth==subject.MaxHealth && gun.Hits==hits,"paid through thin cover");
        wall.SetActive(false);
        Physics.SyncTransforms();
        while(subject.State!=EnemyState.Dead)
        {
            Require(gun.Shots-shots<=9 && player.CurrentHealth>0,"K-12 not reachable by normal rounds");
            yield return null;
        }
        controls=OperatorAction.None;
        Require(gun.Hits>hits && !subject.SkillActive && !subject.IsWindingUp &&
            MissionDirector.Instance.DisabledEnemies==score+1 && MissionDirector.Instance.KillLabel==subject.RoleLabel,
            "missing shot, duplicate defeat or active rush after death");
        foreach(var piece in volumes)if(piece)Require(!piece.enabled,"dead contact "+piece.name);
        checkedBracer=true;
        Debug.Log($"BRACER_CONTACT travel={walk:F3} paw={stride:F3} plates={volumes.Length-1} wallHits=0 shots={gun.Shots-shots} hits={gun.Hits-hits} deaths=1 liveVolumes=0");
    }
    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit)yield return null;
        player=PlayerController.Instance;
        player.ProbeInput=InputFrame;
        Block(new Vector3(0,-.15f,0),new Vector3(40,.3f,40));
        BuildContactLane();
        player.ReturnToFloor(Deck+Vector3.up*.025f,0f,0f);
        while(!player.Grounded || player.ProtectionSeconds>0f)yield return null;

        foreach(string test in new[]{"ram-hit","ram-dodge","ram-block","ram-arc"})
        {
            Prepare(test);
            float hp=player.CurrentHealth;
            subject=Deploy(DroneRole.Ram,0f,5.6f);
            while(subject.Skill!=DronePhase.Brace)yield return null;
            Require(subject.SkillWarning!="" && subject.HasLineOfSight,"charge not signalled");
            var mark=subject.SkillPoint;
            float warned=Time.time;
            while(Time.time<warned+.23f)yield return null;
            Require(player.CurrentHealth==hp && subject.Skill==DronePhase.Brace,"instant impact");
            if(test=="ram-dodge")move=Vector2.right;
            if(test=="ram-block")Block(new Vector3(0,1.5f,2.3f),new Vector3(5f,3f,.055f));
            if(test=="ram-arc")Arc();
            while(subject.SkillActive)
            {
                Require((subject.SkillPoint-mark).sqrMagnitude<.0001f,"lane followed operator");
                if(player.transform.position.x>Deck.x+2.65f)move=Vector2.zero;
                yield return null;
            }
            move=Vector2.zero;
            float hurt=hp-player.CurrentHealth;
            float gap=subject.transform.position.z-Deck.z;
            if(test=="ram-hit")
            {
                Require(hurt>0f && subject.SkillImpacts==1 && Time.time-warned>.75f,"no physical hit or lost warning");
                Require(Time.time-warned>1.20f && gap>1f && gap<1.39f,"early contact or buried in player");
            }
            else Require(hurt==0f && subject.SkillImpacts==0,"unfair ram hit");
            if(test=="ram-block")Require(gap>2.3f && subject.SkillOrigin.z-Deck.z>2.30f,"crossed a closing wall");
            if(test=="ram-dodge")Require(gap<.45f && player.transform.position.x-Deck.x>1f,"dodge did not clear the lane");
            Passed($"damage={hurt:F2} response={Time.time-warned:F2} endZ={gap:F2}");
        }

        var chase=Pursuit();
        while(chase.MoveNext())yield return null;

        foreach(string test in new[]{"mortar-hit","mortar-dodge","mortar-block","mortar-arc"})
        {
            Prepare(test);
            float hp=player.CurrentHealth;
            subject=Deploy(DroneRole.Mortar,0f,8.5f);
            while(subject.Skill!=DronePhase.Mark)yield return null;
            Require(subject.GroundDanger && subject.SkillWarning!="","no ground cue");
            var prediction=subject.SkillPoint;
            float warned=Time.time;
            while(Time.time<warned+.25f)yield return null;
            if(test=="mortar-arc")
            {
                Arc();
                while(Time.time<warned+1.05f)yield return null;
                Require(!subject.HasShell && player.CurrentHealth==hp,"interrupted shell still fired");
            }
            else
            {
                while(!subject.HasShell)yield return null;
                Require(subject.GroundDanger && EnemyAI.IncomingMortar(player) && player.CurrentHealth==hp,"no in-flight warning");
                if(test=="mortar-dodge")
                {
                    move=Vector2.right;
                    subject.ApplyDamage(new DamageInfo(subject.MaxHealth,subject.transform.position,Vector3.forward,player.gameObject));
                    Require(subject.State==EnemyState.Dead && EnemyAI.IncomingMortar(player),"shell vanished with launcher");
                }
                if(test=="mortar-block")Block(new Vector3(0f,2.8f,3.6f),new Vector3(5f,5.6f,.045f));
                while(subject.HasShell)
                {
                    if(player.transform.position.x>Deck.x+3.4f)move=Vector2.zero;
                    Require((subject.SkillPoint-prediction).sqrMagnitude<.0001f,"impact marker shifted");
                    yield return null;
                }
                move=Vector2.zero;
                if(test=="mortar-hit")Require(subject.SkillImpacts==1 && hp-player.CurrentHealth>0f && Time.time-warned>1.65f,
                    "no physical strike at marked point");
                else Require(subject.SkillImpacts==0 && player.CurrentHealth==hp,"damage outside landing zone");
            }
            Passed($"damage={hp-player.CurrentHealth:F2} response={Time.time-warned:F2} mark={prediction-Deck}");
        }

        Prepare("mender");
        var bulkhead=Block(new Vector3(0,1.5f,5),new Vector3(.075f,3f,4f));
        var ally=Deploy(DroneRole.Patrol,-2f,5f,false);
        subject=Deploy(DroneRole.Mender,2f,5f,false);
        Require(ally.ApplyDamage(new DamageInfo(37f,ally.transform.position,Vector3.up,player.gameObject)),"recipient setup");
        float start=ally.CurrentHealth,until=Time.time+.74f;
        while(Time.time<until)yield return null;
        Require(!subject.SkillActive && subject.RepairPacks==3 && start==ally.CurrentHealth,"repaired through cover");
        bulkhead.SetActive(false);
        while(subject.Skill!=DronePhase.Link)yield return null;
        Arc();
        while(subject.Skill!=DronePhase.Link)yield return null;
        Require(start==ally.CurrentHealth,"arc allowed a repair tick");
        subject.ApplyDamage(new DamageInfo(2f,subject.transform.position,Vector3.up,player.gameObject));
        Require(!subject.SkillActive && subject.SkillInterrupts==2,"direct fire did not interrupt repair");
        while(subject.Skill!=DronePhase.Link)yield return null;
        while(subject.Skill==DronePhase.Link)yield return null;
        Require(subject.RepairPacks==0 && subject.SkillWarnings==3 && ally.CurrentHealth-start==24f,"unbounded repair or missed link");
        Passed($"restored={ally.CurrentHealth-start} packs={subject.RepairPacks} shielded=0");
    }
}
#endif
