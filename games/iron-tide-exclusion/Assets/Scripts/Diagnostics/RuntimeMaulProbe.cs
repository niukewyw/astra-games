#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;
using A=OperatorAction;
using Step=D8Action.Step;

// Simulate the same operator input at several tick rates. The isolated lane
// contains actual EnemyAI receivers with extra child volumes and solid walls.
// A live enemy in the arena is tested separately before it.
[DefaultExecutionOrder(205)]
internal sealed class RuntimeMaulProbe : MonoBehaviour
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
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-maulprobe")>=0)
            new GameObject("D8 combat verification").AddComponent<RuntimeMaulProbe>();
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
        int key=Array.IndexOf(args,"-maulhz");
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
            if(!next){Finish(cases==14,"missing case");yield break;}
            yield return null;
        }
        Finish(false,"timeout, early end or runtime error");
    }

    private void Finish(bool pass,string reason)
    {
        if(player)player.ProbeInput=null;
        if(ProductMenuController.IsPaused)ProductMenuController.SetPaused(false);
        var maul=kit?.Maul;
        string summary=$"stage={stage} hz={hz} cases={cases} errors={errors} light={maul?.Sweeps} "+
            $"heavy={maul?.Drops} waves={maul?.Bursts} hits={maul?.Hits} peak={maul?.MaxTargets} "+
            $"hp={player?.CurrentHealth:F1} stock={kit?.Full} time={Time.time:F2}";
        if(pass)Debug.Log("MAUL_PASS "+summary);
        else Debug.LogError("MAUL_FAIL "+summary+" "+reason);
        Application.Quit(pass?0:1);
    }
    private static void Require(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException(why);
    }
    private void Passed(string info)=>Debug.Log($"MAUL_CASE n={++cases} stage={stage} {info}");

    private EnemyAI Target(float x,float z,bool additional=false)
    {
        var body=new GameObject("D8 controlled target "+x+" "+z);
        body.transform.SetParent(scene.transform,false);
        body.transform.position=Deck+new Vector3(x,NavMeshMovementAgent.PivotHeight,z);
        var cap=body.AddComponent<CapsuleCollider>();
        cap.height=2.04f;cap.radius=.395f;cap.center=Vector3.down*.045f;
        if(additional)
        {
            var node=new GameObject("Collar");
            node.transform.SetParent(body.transform,false);
            node.transform.localPosition=new Vector3(.04f,.43f,-.24f);
            node.AddComponent<SphereCollider>().radius=.285f;
        }
        body.AddComponent<SteeringMovementAgent>();
        var e=body.AddComponent<EnemyAI>();
        var test=SentinelTuning.EliteGuardian();
        test.Health=3000f;
        e.Initialize(EnemyType.Guardian,player,Array.Empty<Vector3>(),test);
        e.enabled=false;
        return e;
    }
    private GameObject Wall(Vector3 at,Vector3 extent)
    {
        var fixture=new GameObject("D8 wall"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        fixture.transform.SetParent(scene.transform,false);
        fixture.transform.position=Deck+at;
        fixture.AddComponent<BoxCollider>().size=extent;
        return fixture;
    }
    private void Hand(bool charge=false)
    {
        var gun=player.Weapon;
        var model=gun.Gestures.Prop;
        var maul=kit.Maul;
        Require(kit.CarryingMaul && model && model.gameObject.activeInHierarchy &&
            model.name.StartsWith("D8"),"Missing D8 prop "+maul.State);
        int layer=OperatorCamera.IsThirdPerson?OperatorBody.Layer:PrismRig.Layer;
        var wrist=OperatorCamera.Socket(gun.PresentedRig.RightHand);
        var p=model.InverseTransformPoint(wrist.position);
        float offset=Vector3.Distance(p,-(D8Motion.Cant*D8Motion.Palm));
        Require(offset<.00018f,$"Detached wrist {offset:F6} {p:F6}");
        var data=new MaterialPropertyBlock();
        int tracks=0;
        foreach(var r in model.GetComponentsInChildren<MeshRenderer>())
        {
            Require(r.gameObject.layer==layer,"Wrong prop layer "+r.name);
            r.GetPropertyBlock(data);
            Vector4 state=data.GetVector("_Impact");
            Require(!charge || state.x>=.999f && state.w==1f,$"Stale meter {state} {maul.Charge}");
            ++tracks;
        }
        Require(tracks==8 && !model.GetComponentInChildren<Collider>(),"Wrong guide count or hidden collision");
        var hud=HUDController.Instance;
        Require(hud,"HUD missing");
        Debug.Log($"MAUL_HUD layout={hud.ArmoryLayoutForProbe} phase={maul.State} label={hud.MaulLabelForProbe} action={hud.MaulActionForProbe}");
        Require(hud.MaulLabelForProbe=="D8 振击锤" &&
            (!charge || hud.MaulActionForProbe.Contains("松开重击")),"HUD "+hud.MaulLabelForProbe+" "+hud.MaulActionForProbe);
        Debug.Log($"MAUL_MOUNT outside={OperatorCamera.IsThirdPerson} left={OperatorCamera.LeftShoulder} slot={gun.CurrentSlot} wrist_mm={offset*1000:F4} phase={maul.State}");
    }

    private void MoveTo(float pitch)
    {
        player.ReturnToFloor(Deck+Vector3.up*.016f,0,pitch);
        Physics.SyncTransforms();
    }
    private static void Park(EnemyAI unit,float x,float z)=>
        unit.transform.position=Deck+new Vector3(x,NavMeshMovementAgent.PivotHeight,z);

    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit)yield return null;
        player=PlayerController.Instance;
        kit=player.Kit;
        var gun=player.Weapon;
        var maul=kit.Maul;
        player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,buttons);
        while(gun.Drawing)yield return null;
        int shots=gun.Shots,ammo=gun.MagazineAmmo;

        stage="live";
        var patrol=RuntimeGuardProbe.Encounter(player);
        patrol.enabled=false;
        patrol.GetComponent<NavMeshMovementAgent>().enabled=false;
        patrol.transform.position=new Vector3(-6,1,-9.14f);
        player.ReturnToFloor(new Vector3(-6,.032f,-10.5f),0,21);
        Physics.SyncTransforms();
        buttons=A.Maul;
        yield return null;
        buttons=0;
        while(maul.State!=Step.Ready)yield return null;
        yield return null;
        Hand();
        buttons=A.Fire;
        yield return null;
        buttons=0;
        while(!maul.Committed)yield return null;
        Require(maul.Sweeps==1 && maul.Hits==1 && kit.Strikes==1 && kit.Eliminations==1 &&
            patrol.State==EnemyState.Dead && gun.Shots==shots,"Patrol missed or duplicated "+patrol.State+" "+maul.Hits);
        Passed($"live={patrol.Type} defeats={kit.Eliminations} shots={gun.Shots}");
        while(maul.Restricts)yield return null;

        scene=new GameObject("D8 calibration lane");
        Wall(new Vector3(0,-.18f,0),new Vector3(54,.36f,54));
        var centre=Target(0,1.48f,true);
        var left=Target(-1.142f,1.36f);
        var hidden=Target(1.21f,1.51f);
        var far=Target(0,3.48f);
        var side=Target(1.62f,-.23f);
        var back=Target(0,-1.37f);
        var partition=Wall(new Vector3(.573f,1.6f,.692f),new Vector3(.526f,3.2f,.066f));
        MoveTo(0);

        stage="inspection";
        buttons=A.Inspect;
        yield return null;
        buttons=0;
        while(maul.Age<.50f)yield return null;
        Require(maul.Inspecting && !gun.Inspecting && maul.Inspections==1,"Inspect");
        Hand();
        buttons=A.Inspect;
        yield return null;
        buttons=0;
        yield return null;
        Require(maul.State==Step.Ready && !kit.Occupied && kit.UsingHands,"Idle or inspection cancel");
        Passed("inspect=1 canceled=true");
        stage="cleave";
        int prior=maul.Hits;
        buttons=A.Fire;
        while(maul.Sweeps<2)yield return null;
        Require(!maul.Reverse && maul.Hits-prior==2 && maul.MaxTargets==2,"Cleave count "+(maul.Hits-prior));
        Require(Mathf.Abs(centre.MaxHealth-centre.CurrentHealth-96)<.01f &&
            Mathf.Abs(left.MaxHealth-left.CurrentHealth-96*.815f)<.01f,"Wrong direct or side damage");
        while(maul.Sweeps<3)yield return null;
        buttons=0;
        Require(maul.Reverse && maul.Hits-prior==4,"No second cut or wrong sweep");
        Require(Mathf.Abs(centre.MaxHealth-centre.CurrentHealth-207)<.01f &&
            Mathf.Abs(left.MaxHealth-left.CurrentHealth-207*.815f)<.01f,"Wrong reverse damage");
        foreach(var safe in new[]{hidden,far,side,back})
            Require(safe.CurrentHealth==safe.MaxHealth,"Unexpected light damage "+safe.name);
        while(maul.Restricts)yield return null;
        Passed($"perCut=2 direct={centre.MaxHealth-centre.CurrentHealth:F3} flank={left.MaxHealth-left.CurrentHealth:F3} blocked=4");
        stage="cancel";
        buttons=A.Aim;
        while(maul.Charge<1)yield return null;
        yield return null;
        Hand(true);
        buttons=A.Aim|A.CycleGear;
        yield return null;
        buttons=A.Aim;
        for(int i=0;i<4;i++)yield return null;
        buttons=0;
        yield return null;
        Require(!kit.Occupied && maul.InHand && maul.Drops==0 && kit.Selected==PodMode.Pulse,"Cancel changed tool or fired");
        Passed("drops=0 gear=0");
        stage="cover";
        partition.SetActive(false);
        var barrier=Wall(new Vector3(0,1.6f,.706f),new Vector3(12,3.2f,.046f));
        Physics.SyncTransforms();
        prior=maul.Hits;
        float centerLife=centre.CurrentHealth,leftLife=left.CurrentHealth;
        buttons=A.Aim;
        while(maul.Charge<1)yield return null;
        buttons=0;
        // Suppression is a live AI response. Arm the two listeners now,
        // after their controlled positions have been used by the sweep test.
        side.enabled=back.enabled=true;
        while(!maul.Committed)yield return null;
        side.enabled=back.enabled=false;
        Require(maul.Heavy && maul.Drops==1 && maul.Bursts==1,"No wall wave");
        Require(centre.CurrentHealth==centerLife && left.CurrentHealth==leftLife &&
            far.CurrentHealth==far.MaxHealth && hidden.CurrentHealth==hidden.MaxHealth,"Wave through wall");
        Require(maul.Hits-prior==2 && side.CurrentHealth<side.MaxHealth && back.CurrentHealth<back.MaxHealth &&
            side.ArcSuppressed && back.ArcSuppressed,"Expected two stunned targets in front of wall "+(maul.Hits-prior));
        float min=0;
        while(maul.Restricts)
        {
            min=Mathf.Max(min,maul.Recoil);
            yield return null;
        }
        Require(min>.77f,"Spring impulse missed "+min);
        Passed($"stunned=2 blocked=4 peak_recoil={min:F3}");
        barrier.SetActive(false);
        stage="miss";
        MoveTo(-57);
        prior=maul.Hits;
        buttons=A.Aim;
        while(maul.Charge<.24f)yield return null;
        buttons=0;
        while(maul.Restricts)yield return null;
        Require(maul.Drops==2 && maul.Hits==prior && maul.Bursts==1,"Wave while swinging at air");
        Passed("waves=0 hit=0");

        stage="floor";
        Park(centre,0,3.22f);
        Park(far,0,5.98f);
        MoveTo(56);
        prior=maul.Hits;
        float life=player.CurrentHealth;
        buttons=A.Aim;
        while(maul.Charge<1)yield return null;
        buttons=0;
        while(!maul.Committed)yield return null;
        Require(maul.Heavy && maul.Bursts==2 && maul.Hits-prior==5 && maul.MaxTargets==5,
            "Floor wave count "+(maul.Hits-prior));
        Require(centre.CurrentHealth<centerLife && left.CurrentHealth<leftLife &&
            hidden.CurrentHealth<hidden.MaxHealth && far.CurrentHealth==far.MaxHealth &&
            player.CurrentHealth==life,"Ground splash or self damage");
        Require(leftLife-left.CurrentHealth>centerLife-centre.CurrentHealth,"Falloff reversed");
        Passed($"targets=5 nearby={leftLife-left.CurrentHealth:F2} farther={centerLife-centre.CurrentHealth:F2} out=0 self=0");
        while(maul.Restricts)yield return null;
        stage="partial";
        Park(centre,0,1.48f);
        MoveTo(0);
        centerLife=centre.CurrentHealth;
        buttons=A.Aim;
        while(maul.Charge<.4f)yield return null;
        buttons=0;
        while(!maul.Committed)yield return null;
        Require(maul.Heavy && maul.Charge>.4f && maul.Charge<.565f && maul.Bursts==3 &&
            Mathf.Abs(centerLife-centre.CurrentHealth-maul.Damage)<.01f,"Partial direct hit "+maul.Charge);
        Passed($"power={maul.Charge:F4} direct={maul.Damage:F2} radius={maul.Radius:F3}");
        while(maul.Restricts)yield return null;
        stage="interrupt";
        buttons=A.Aim;
        while(maul.Charge<1)yield return null;
        int drops=maul.Drops;
        ProductMenuController.SetPaused(true);
        for(int i=0;i<4;i++)yield return null;
        Require(ProductMenuController.IsPaused && maul.State==Step.Ready &&
            !AudioFeedback.Instance.D8Spinning,"Armed through pause");
        ProductMenuController.SetPaused(false);
        for(int i=0;i<4;i++)yield return null;
        Require(!maul.Restricts,"Held button rearmed on resume");
        buttons=0;
        yield return null;
        buttons=A.Aim;
        while(maul.Charge<.42f)yield return null;
        buttons=0;
        yield return null;
        Require(maul.Heavy && !maul.Committed,"Not in early descent");
        kit.OnApplicationFocus(false);
        float after=Time.time+.39f;
        while(Time.time<after)yield return null;
        Require(maul.InHand && !maul.Restricts && maul.Drops==drops,"Late hit on focus loss");
        Passed("pause=1 focus=1 delayed=0");

        stage="quick";
        int slashes=kit.Slashes;
        buttons=A.Knife;
        yield return null;
        buttons=0;
        Require(kit.Action==TacticalAction.Knife && !maul.InHand && maul.Equipped,"Quick knife");
        while(kit.Busy || maul.State!=Step.Ready)yield return null;
        Require(kit.Slashes==slashes+1,"Missing knife swing");
        Hand();
        buttons=A.Throw|A.ThrowHeld;
        yield return null;
        buttons=A.ThrowHeld;
        while(!kit.Primed)yield return null;
        buttons=A.CycleGear|A.ThrowHeld;
        yield return null;
        buttons=0;
        while(kit.Busy || maul.State!=Step.Ready)yield return null;
        Hand();
        Require(kit.Full && kit.Thrown==0,"Canceled grenade consumed");
        buttons=A.Guard;
        yield return null;
        while(kit.Age<.255f)yield return null;
        buttons=0;
        while(kit.Busy || maul.State!=Step.Ready)yield return null;
        buttons=A.Guard;
        yield return null;
        buttons=0;
        Require(kit.Guard.ReadyIn(Time.time)>0 && maul.State==Step.Ready && !kit.Busy,"Rejection draw");
        yield return null;
        Hand();
        Passed("knife=1 preview=1 returned=3 cooling=1");

        stage="shoulder";
        buttons=A.ToggleView;
        yield return null;
        buttons=0;
        after=Time.time+.28f;
        while(Time.time<after)yield return null;
        Require(OperatorCamera.IsThirdPerson,"No external hand");
        Hand();
        buttons=A.Aim;
        while(maul.Charge<.35f)yield return null;
        buttons=A.SwapShoulder|A.Aim;
        yield return null;
        buttons=A.Aim;
        while(maul.Charge<1)yield return null;
        yield return null;
        Require(OperatorCamera.LeftShoulder,"No left camera");
        Hand(true);
        prior=maul.Hits;
        centerLife=centre.CurrentHealth;
        buttons=0;
        while(!maul.Committed)yield return null;
        Require(maul.Heavy && maul.Hits>prior && centre.CurrentHealth<centerLife &&
            maul.Bursts==4,"No impact over left shoulder");
        while(maul.Restricts)yield return null;
        Passed($"left=1 right=1 targets={maul.Hits-prior} direct={centerLife-centre.CurrentHealth:F2}");

        stage="switch";
        buttons=A.Aim;
        while(maul.Charge<.64f)yield return null;
        buttons=A.Aim|A.Secondary;
        yield return null;
        buttons=A.Fire|A.Aim;
        while(maul.InHand)yield return null;
        for(int i=0;i<7;i++)yield return null;
        Require(!maul.Equipped && gun.CurrentSlot==1 && !gun.Aiming && !gun.Gestures.Prop &&
            gun.Shots==shots && maul.Drops==drops+1,"Hidden gun fired at holster");
        buttons=0;
        yield return null;
        buttons=A.Maul;
        yield return null;
        buttons=0;
        while(maul.State!=Step.Ready)yield return null;
        yield return null;
        Hand();
        buttons=A.Maul;
        yield return null;
        buttons=0;
        while(maul.Equipped)yield return null;
        yield return null;
        Require(gun.CurrentSlot==1 && !gun.Gestures.Prop && !kit.UsingHands,"Toggle failed to restore receiver");
        Passed("ready=1 fired=0 weapon=1");

        stage="magnetic";
        buttons=A.Magnetic|A.ToggleView;
        yield return null;
        buttons=0;
        while(gun.Drawing)yield return null;
        Require(!OperatorCamera.IsThirdPerson && gun.CurrentSlot==2,"Switch to M6 failed");
        buttons=A.Fire;
        while(gun.ChargeProgress<.28f)yield return null;
        buttons=A.Fire|A.Maul;
        yield return null;
        buttons=A.Fire;
        while(maul.State!=Step.Ready)yield return null;
        for(int i=0;i<5;i++)yield return null;
        Hand();
        Require(!gun.Charging && !maul.Moving && gun.Shots==shots,"Charge transferred from gun");
        buttons=0;
        yield return null;
        buttons=A.ChangeWeapon;
        yield return null;
        buttons=0;
        while(maul.Equipped)yield return null;
        yield return null;
        Require(gun.CurrentSlot==0 && gun.MagazineAmmo==ammo && kit.Full,"Wrong selection or spent inventory");
        Require(AudioFeedback.Instance && AudioFeedback.Instance.D8Cues,"Missing D8 sound");
        Passed("m6=1 cycle=1 ammo=stable cues=8");

        stage="death";
        buttons=A.Maul;
        yield return null;
        buttons=0;
        while(maul.State!=Step.Ready)yield return null;
        buttons=A.Aim;
        while(maul.Charge<.91f)yield return null;
        drops=maul.Drops;
        centerLife=centre.CurrentHealth;
        player.ClearDeploymentProtectionForTest();
        Require(player.ApplyDamage(new DamageInfo(200,player.PlayerCamera.transform.position,Vector3.back,centre.gameObject))
            && player.IsDeadForTest,"Expected lethal hit");
        buttons=0;
        yield return null;
        yield return null;
        Require(!maul.Equipped && !gun.Gestures.Prop && maul.Drops==drops && centre.CurrentHealth==centerLife &&
            !AudioFeedback.Instance.D8Spinning && MissionDirector.IsGameOver,"Discharged on death");
        Passed("delayed=0 cleanup=true");
    }
}
#endif
