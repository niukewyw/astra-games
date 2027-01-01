#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// The first shot is fired by a live patrol on Helios. The remaining
// controlled contacts isolate source, bearing, banking, pause, wall, timing
// and input semantics without relying on accidental AI timing.
[DefaultExecutionOrder(205)]
internal sealed class RuntimeGuardProbe : MonoBehaviour
{
    private static readonly Vector3 Deck=new Vector3(124f,2f,141f);
    private PlayerController player;
    private TacticalKit kit;
    private GameObject scene;
    private OperatorAction buttons;
    private int errors,cases,previousRate;
    private int hz=60;
    private float previousStep;
    private string stage="boot";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-guardprobe")>=0)
            new GameObject("T6 guard verification").AddComponent<RuntimeGuardProbe>();
    }

    private void Observe(string message,string trace,LogType type)
    {
        if(type is LogType.Exception or LogType.Error or LogType.Assert)errors++;
    }
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        Time.captureDeltaTime=previousStep;
        Application.targetFrameRate=previousRate;
        if(player)player.ProbeInput=null;
    }

    private IEnumerator Start()
    {
        previousRate=Application.targetFrameRate;
        previousStep=Time.captureDeltaTime;
        Application.logMessageReceived+=Observe;
        Application.targetFrameRate=-1;
        string[] args=Environment.GetCommandLineArgs();
        int key=Array.IndexOf(args,"-guardhz");
        if(key>=0 && (key+1>=args.Length || !int.TryParse(args[key+1],out hz) || hz is not (24 or 60 or 144)))
        {
            Finish(false,"Expected 24, 60 or 144 Hz");
            yield break;
        }
        Time.captureDeltaTime=1f/hz;
        var exercise=Exercise();
        float deadline=Time.realtimeSinceStartup+148f;
        for(int frame=0;frame<82*hz;frame++)
        {
            bool next;
            try{next=exercise.MoveNext();}
            catch(Exception problem){Finish(false,problem.ToString());yield break;}
            if(errors>0 || Time.realtimeSinceStartup>deadline || (MissionDirector.IsGameOver && stage!="death"))break;
            if(!next){Finish(cases==10,"missing case");yield break;}
            yield return null;
        }
        Finish(false,"timeout, early end or runtime error");
    }

    private void Finish(bool pass,string reason)
    {
        if(player)player.ProbeInput=null;
        if(ProductMenuController.IsPaused)ProductMenuController.SetPaused(false);
        string summary=$"stage={stage} hz={hz} cases={cases} errors={errors} caught={kit?.Guard.Catches} "+
            $"precise={kit?.Guard.TimedCatches} bursts={kit?.Guard.Bursts} targets={kit?.Guard.Targets} "+
            $"hp={player?.CurrentHealth:F1} stock={kit?.Full} time={Time.time:F2}";
        if(pass)Debug.Log("GUARD_PASS "+summary);
        else Debug.LogError("GUARD_FAIL "+summary+" "+reason);
        Application.Quit(pass?0:1);
    }
    private static void Require(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException(why);
    }
    private void Passed(string info)=>Debug.Log($"GUARD_CASE n={++cases} stage={stage} {info}");

    internal static EnemyAI Encounter(PlayerController actor)
    {
        var units=PatrolFixtures.All();
        var scout=Array.Find(units,e=>e.Type==EnemyType.Scout && e.Archetype==DroneRole.Patrol);
        Require(scout,"No patrol on this map");
        int next=0;
        foreach(var enemy in units)
        {
            enemy.enabled=false;
            var mover=enemy.GetComponent<NavMeshMovementAgent>();
            mover.enabled=false;
            if(enemy!=scout)enemy.transform.position=new Vector3(15,1,-5+2.5f*next++);
        }
        actor.ReturnToFloor(new Vector3(-6,.018f,-10.5f),0,4.3f);
        actor.ClearDeploymentProtectionForTest();
        scout.transform.SetPositionAndRotation(new Vector3(-6,1,-3f),Quaternion.LookRotation(Vector3.back));
        scout.GetComponent<NavMeshMovementAgent>().enabled=true;
        scout.enabled=true;
        Physics.SyncTransforms();
        return scout;
    }

    internal static bool React(EnemyAI scout)=>
        scout.IsWindingUp && (1-scout.AttackWindup01)*scout.TuningForProbe.WindupSeconds<.281f;

    private EnemyAI Target(float x,float z,bool additional=false)
    {
        var body=new GameObject("T6 controlled target "+x+" "+z);
        body.transform.SetParent(scene.transform,false);
        body.transform.position=Deck+new Vector3(x,NavMeshMovementAgent.PivotHeight,z);
        var cap=body.AddComponent<CapsuleCollider>();
        cap.height=2.04f;cap.radius=.46f;cap.center=Vector3.down*.045f;
        if(additional)
        {
            var node=new GameObject("Collar");
            node.transform.SetParent(body.transform,false);
            node.transform.localPosition=new Vector3(.04f,.43f,-.24f);
            node.AddComponent<SphereCollider>().radius=.285f;
        }
        body.AddComponent<SteeringMovementAgent>();
        var e=body.AddComponent<EnemyAI>();
        e.Initialize(EnemyType.Guardian,player,Array.Empty<Vector3>(),SentinelTuning.EliteGuardian());
        e.enabled=false;
        return e;
    }
    private void Wall(Vector3 at,Vector3 extent)
    {
        var fixture=new GameObject("T6 wall"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        fixture.transform.SetParent(scene.transform,false);
        fixture.transform.position=Deck+at;
        fixture.AddComponent<BoxCollider>().size=extent;
    }
    private bool Shot(Vector3 incoming,GameObject source,float dmg=7)
        =>player.ApplyDamage(new DamageInfo(dmg,player.PlayerCamera.transform.position,incoming,source));

    private void CheckHand(int bars)
    {
        var gun=player.Weapon;
        var model=gun.Gestures.Prop;
        Require(kit.Guarding && model && model.gameObject.activeInHierarchy && model.name.StartsWith("T6"),"not holding T6");
        int layer=OperatorCamera.IsThirdPerson?OperatorBody.Layer:PrismRig.Layer;
        var wrist=OperatorCamera.Socket(gun.PresentedRig.RightHand);
        var p=model.InverseTransformPoint(wrist.position);
        float offset=Vector3.Distance(p,T6Rig.Grip-T6Motion.Cant*T6Motion.Palm);
        Require(offset<.00017f,$"wrist detached {offset:F6} {p:F6}");
        var data=new MaterialPropertyBlock();
        int tracks=0;
        foreach(var r in model.GetComponentsInChildren<MeshRenderer>())
        {
            Require(r.gameObject.layer==layer,"wrong prop layer "+r.name);
            r.GetPropertyBlock(data);
            Vector4 state=data.GetVector("_Guard");
            Require(Mathf.Abs(state.y-bars)<.1f && state.x>=.999f,$"stale lamps {state} vs {bars}");
            if(r.name is "T6_Port" or "T6_Starboard" or "T6_Intake" or "T6_Exhaust")
            {
                var delta=model.InverseTransformPoint(r.transform.position);
                Require(Mathf.Abs(delta.magnitude-.015612f)<.0001f,"guide "+r.name+" "+delta.magnitude);
                tracks++;
            }
        }
        Require(tracks==4 && !model.GetComponentInChildren<Collider>(),"guide count or hidden collider");
        Debug.Log($"GUARD_MOUNT outside={OperatorCamera.IsThirdPerson} left={OperatorCamera.LeftShoulder} slot={gun.CurrentSlot} wrist_mm={offset*1000:F4} lamps={bars}");
    }
    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit)yield return null;
        player=PlayerController.Instance;
        kit=player.Kit;
        var gun=player.Weapon;
        var guard=kit.Guard;
        player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,buttons);
        while(gun.Drawing)yield return null;
        int shots=gun.Shots,ammo=gun.MagazineAmmo;

        stage="patrol";
        var patrol=Encounter(player);
        var hp=player.CurrentHealth;
        var cladding=HeliosStation.Survey(FindAnyObjectByType<HeliosStation>().transform);
        Require(cladding.Length>=20,"missing camera cladding "+cladding.Length);
        foreach(int shoulderSide in new[]{1,-1})
        {
            var eye=new Vector3(-6,1.635f,-10.5f);
            var arm=OperatorCamera.Boom(Quaternion.Euler(4.3f,0,0),64,0,1.62f,shoulderSide);
            float stop=OperatorCamera.ClearDistance(eye,arm,.117f);
            var lens=eye+arm.normalized*stop;
            Require(stop>1.68f && lens.z>=-12.556f,"wall in shoulder camera "+shoulderSide+" "+lens);
        }
        var until=Time.time+6f;
        while(!React(patrol) && Time.time<until)yield return null;
        Require(React(patrol),"no warning");
        buttons=OperatorAction.Guard|OperatorAction.Fire|OperatorAction.Throw|OperatorAction.Knife|
            OperatorAction.Pulse|OperatorAction.Deploy|OperatorAction.Magnetic|OperatorAction.Reload;
        while(guard.Catches==0 && Time.time<until)yield return null;
        Require(guard.Catches==1 && guard.TimedCatches==1 && guard.Bars>=4 &&
            patrol.PlayerImpactsForProbe>=1 && patrol.DamageEventsForProbe==0 && player.CurrentHealth==hp,
            $"did not absorb live hit shots={patrol.PlayerImpactsForProbe} hp={player.CurrentHealth} caught={guard.Catches} precise={guard.TimedCatches}");
        buttons=OperatorAction.Guard;
        yield return null;
        CheckHand(guard.Bars);
        Require(kit.Thrown==0 && kit.Slashes==0 && gun.Shots==shots && gun.MagazineAmmo==ammo && !gun.Reloading &&
            !gun.Charging && player.Projector.Placements==0 && gun.CurrentSlot==0 && gun.PulseCooldownRemaining<=0,
            "conflicting action leaked");
        float before=patrol.CurrentHealth;
        buttons=0;
        yield return null;
        Require(guard.Released && guard.Bursts==1 && guard.Targets==1 && patrol.CurrentHealth<before &&
            (patrol.ArcSuppressed || patrol.State==EnemyState.Dead),"live counter missed "+patrol.State+" "+guard.Targets);
        patrol.enabled=false;
        patrol.GetComponent<NavMeshMovementAgent>().enabled=false;
        Passed($"impacts={patrol.PlayerImpactsForProbe} hp={hp} before={before} after={patrol.CurrentHealth} absorbed={guard.CaughtDamage:F2}");

        scene=new GameObject("T6 calibration lane");
        Wall(new Vector3(0,-.18f,0),new Vector3(54,.36f,54));
        player.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
        var center=Target(0,6,true);
        var left=Target(-2,6);
        var hidden=Target(2.6f,8);
        var far=Target(-3,21);
        var side=Target(-6.9f,5);
        var back=Target(0,-5);
        Wall(new Vector3(1.35f,1.6f,4),new Vector3(.91f,3.2f,.045f));
        Physics.SyncTransforms();

        stage="cooldown";
        while(kit.Busy)yield return null;
        buttons=OperatorAction.Guard;
        yield return null;
        Require(!kit.Busy && guard.ReadyIn(Time.time)>5 && !gun.Gestures.Prop,"premature redeployment");
        while(guard.ReadyIn(Time.time)>0)yield return null;
        for(int i=0;i<3;i++)yield return null;
        Require(!kit.Busy,"auto-repeat when held");
        buttons=0;
        yield return null;
        Passed("fresh press required");

        stage="arc";
        buttons=OperatorAction.Guard;
        yield return null;
        Require(kit.Guarding && !guard.Blocking(Time.time) && Shot(Vector3.back,center.gameObject,1),"early immunity");
        while(kit.Age<.49f)yield return null;
        Require(Shot(Vector3.forward,back.gameObject,1) && Shot(Vector3.left,side.gameObject,1) &&
            Shot(Vector3.back,player.gameObject,1) && Shot(Vector3.back,null,1) && Shot(Vector3.zero,center.gameObject,1),
            "wrong bearing, owner or source blocked");
        Require(guard.Bars==0 && player.CurrentHealth==hp-6,"health or charge leaked");
        for(int i=1;i<=3;i++)
        {
            Require(!Shot(Vector3.back,center.gameObject) && guard.Bars==i*2,"lamp sequence");
            yield return null;
            CheckHand(i*2);
        }
        Require(!Shot(Vector3.back,center.gameObject,80) && guard.Bars==6 && player.CurrentHealth==hp-6,"saturated guard");
        Require(guard.TimedCatches==1,"late bonus");
        Passed("rear side self environment zero pass, full=6");

        stage="cover";
        int targets=guard.Targets;
        float health=center.CurrentHealth,other=left.CurrentHealth;
        buttons=0;
        yield return null;
        Require(guard.Targets-targets==2 && center.CurrentHealth<health && left.CurrentHealth<other,"cone or duplicate contact "+guard.Targets);
        foreach(var safe in new[]{hidden,far,back,side})Require(safe.CurrentHealth==safe.MaxHealth,"unauthorised receipt "+safe.name);
        Require(kit.Full && guard.Bursts==2,"lost inventory");
        Passed($"hit=2 center={health-center.CurrentHealth:F2} edge={other-left.CurrentHealth:F2} wall=0 rear=0 far=0 side=0");

        stage="empty";
        while(guard.ReadyIn(Time.time)>0)yield return null;
        buttons=OperatorAction.Guard;
        yield return null;
        while(kit.Age<.28f)yield return null;
        CheckHand(0);
        buttons=0;
        yield return null;
        Require(guard.Released && guard.Bursts==2 && guard.ReadyIn(Time.time)>1.69f && guard.ReadyIn(Time.time)<1.84f,"free damage");
        Passed("no impact no wave");

        stage="interrupt";
        while(guard.ReadyIn(Time.time)>0)yield return null;
        buttons=OperatorAction.Guard;
        yield return null;
        while(kit.Age<.16f)yield return null;
        Require(!Shot(Vector3.back,center.gameObject,15) && guard.Bars==5,"setup");
        ProductMenuController.SetPaused(true);
        for(int i=0;i<4;i++)yield return null;
        Require(ProductMenuController.IsPaused && !kit.Busy && !guard.Active && guard.Bars==0,"pause retained armed release");
        buttons=0;
        ProductMenuController.SetPaused(false);
        yield return null;
        Require(guard.Bursts==2 && guard.ReadyIn(Time.time)>5.6f && !gun.Gestures.Prop,"release crossed pause");
        Passed("pause cleared bank");

        stage="body";
        buttons=OperatorAction.Secondary;
        yield return null;
        buttons=0;
        while(gun.Drawing || guard.ReadyIn(Time.time)>0)yield return null;
        Require(gun.CurrentSlot==1,"secondary not selected");
        buttons=OperatorAction.Guard|OperatorAction.ToggleView;
        yield return null;
        buttons=OperatorAction.Guard;
        while(kit.Age<.46f)yield return null;
        Require(OperatorCamera.IsThirdPerson,"no outside pose");
        CheckHand(0);
        buttons|=OperatorAction.SwapShoulder;
        yield return null;
        buttons=OperatorAction.Guard;
        while(kit.Age<.9f)yield return null;
        Require(OperatorCamera.LeftShoulder,"no left pose");
        CheckHand(0);
        Require(!Shot(Vector3.back,center.gameObject,9),"third-person hit bypassed");
        while(kit.Age<1.7f)yield return null;
        CheckHand(2);
        while(!guard.Released)yield return null;
        Require(kit.Age>=T6Guard.Hold-.001f && kit.Age<T6Guard.Hold+.05f && guard.Bursts==3,"late expiry "+kit.Age);
        Require(Shot(Vector3.back,center.gameObject,1),"immunity after discharge");
        while(kit.Busy)yield return null;
        buttons=0;
        yield return null;
        Passed("auto=1 both shoulders");

        stage="charge";
        buttons=OperatorAction.Magnetic|OperatorAction.ToggleView;
        yield return null;
        buttons=0;
        while(gun.Drawing || guard.ReadyIn(Time.time)>0)yield return null;
        Require(!OperatorCamera.IsThirdPerson && gun.CurrentSlot==2,"failed to enter magnetic rig");
        buttons=OperatorAction.Fire;
        while(gun.ChargeProgress<.25f)yield return null;
        buttons=OperatorAction.Guard|OperatorAction.Fire;
        yield return null;
        buttons=OperatorAction.Guard;
        while(kit.Age<.35f)yield return null;
        Require(kit.Guarding && !gun.Charging && gun.Shots==shots,"charge fired through shield");
        CheckHand(0);
        Require(!Shot(Vector3.back,center.gameObject,14),"lift failed");
        kit.OnApplicationFocus(false);
        buttons=0;
        yield return null;
        Require(!kit.Busy && !guard.Active && guard.Bursts==3 && !gun.Charging && gun.Shots==shots,"focus release");
        Passed("focus cancelled charge and block");

        stage="protected";
        while(guard.ReadyIn(Time.time)>0)yield return null;
        buttons=OperatorAction.Guard;
        yield return null;
        while(kit.Age<.16f)yield return null;
        int count=guard.Catches;
        float remaining=player.CurrentHealth;
        player.SetProbeProtection(.26f);
        Require(!Shot(Vector3.back,center.gameObject,100) && !Shot(Vector3.forward,back.gameObject,100) &&
            guard.Catches==count && guard.Bars==0 && player.CurrentHealth==remaining,"protected spawn charged");
        while(player.ProtectionSeconds>0)yield return null;
        Require(!Shot(Vector3.back,center.gameObject,50) && guard.Bars==6 &&
            guard.TimedCatches==3 && guard.Catches==count+1,"arming after deployment protection");
        yield return null;
        CheckHand(6);
        Require(AudioFeedback.Instance && AudioFeedback.Instance.GuardVoicesForProbe,"incomplete T6 cue set");
        Passed("immune=2 paid=0 charges=0 after=6 cues=5");

        stage="death";
        float rear=back.CurrentHealth;
        Require(Shot(Vector3.forward,back.gameObject,200) && player.IsDeadForTest,"blocked lethal rear hit");
        buttons=0;
        yield return null;
        Require(!kit.Busy && !guard.Active && guard.Bars==0 && guard.Bursts==3 &&
            !gun.Gestures.Prop && back.CurrentHealth==rear && MissionDirector.IsGameOver,"discharged after death");
        Passed("incoming=rear bank=0 cleanup=true");
    }
}
#endif
