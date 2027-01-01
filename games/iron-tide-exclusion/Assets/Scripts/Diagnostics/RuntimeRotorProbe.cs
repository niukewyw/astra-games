#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// Controlled firing lane. Only target placement and the fatal damage at
// shutdown are fixtures. Launch, recall, sidestep and locker use go through
// the operator's normal input, collision and ammunition paths.
[DefaultExecutionOrder(205)]
internal sealed class RuntimeRotorProbe : MonoBehaviour
{
    private static readonly Vector3 Deck=new Vector3(136f,3f,126f);
    private PlayerController player;
    private TacticalKit kit;
    private GameObject scene;
    private OperatorAction buttons;
    private Vector2 movement;
    private int errors,cases,previousRate;
    private int hz=60;
    private float previousStep;
    private string stage="boot";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rotorprobe")>=0)
            new GameObject("R8 equipment verification").AddComponent<RuntimeRotorProbe>();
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
        int key=Array.IndexOf(args,"-rotorhz");
        if(key>=0 && (key+1>=args.Length || !int.TryParse(args[key+1],out hz) || hz is not (30 or 60 or 120)))
        {
            Finish(false,"Expected 30, 60 or 120 Hz");
            yield break;
        }
        Time.captureDeltaTime=1f/hz;
        var exercise=Exercise();
        float deadline=Time.realtimeSinceStartup+90f;
        for(int frame=0;frame<50*hz;frame++)
        {
            bool next;
            try{next=exercise.MoveNext();}
            catch(Exception problem){Finish(false,problem.ToString());yield break;}
            if(errors>0 || Time.realtimeSinceStartup>deadline || (MissionDirector.IsGameOver && stage!="death"))break;
            if(!next){Finish(cases==7,"missing case");yield break;}
            yield return null;
        }
        Finish(false,"timeout, early end or runtime error");
    }

    private void Finish(bool pass,string reason)
    {
        if(player)player.ProbeInput=null;
        string status=$"stage={stage} cases={cases} errors={errors} time={Time.time:F3} throws={kit?.Thrown}"+
            $" hits={kit?.Strikes} stock={kit?.Stock(PodMode.Rotor)} flying={kit?.RotorFlying}"+
            $" returning={kit?.RotorReturning} cooldown={kit?.RotorRecovery:F2}";
        if(pass)Debug.Log("ROTOR_PASS "+status+$" hz={hz} cues=4");
        else Debug.LogError("ROTOR_FAIL "+status+" reason="+reason);
        Application.Quit(pass?0:1);
    }

    private static void Require(bool condition,string issue)
    {
        if(!condition)throw new InvalidOperationException(issue);
    }
    private void Passed(string details)
    {
        ++cases;
        Debug.Log($"ROTOR_CASE stage={stage} {details}");
    }

    private GameObject Item(string label,Vector3 relative)
    {
        var obj=new GameObject(label);
        obj.transform.SetParent(scene?scene.transform:transform,false);
        obj.transform.position=Deck+relative;
        return obj;
    }
    private void Lane(string label)
    {
        stage=label;
        buttons=0;
        movement=Vector2.zero;
        if(scene)scene.SetActive(false);
        scene=new GameObject("R8 "+stage);
        scene.transform.SetParent(transform,false);
        player.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
    }
    private void Plate(float z)
    {
        var wall=Item("Return shutter",new Vector3(0,1.5f,z));
        wall.layer=RuntimeNavMeshBuilder.GeometryLayer;
        wall.AddComponent<BoxCollider>().size=new Vector3(6,3,.016f);
        Physics.SyncTransforms();
    }
    private EnemyAI Guard(float x,float z)
    {
        var unit=Item("R8 "+stage+" guard "+z,new Vector3(x,1f,z));
        var hull=unit.AddComponent<CapsuleCollider>();
        hull.height=2.02f;
        hull.radius=.48f;
        var part=new GameObject("Overlapping shoulder");
        part.transform.SetParent(unit.transform,false);
        part.transform.localPosition=new Vector3(0,.54f,.07f);
        part.AddComponent<SphereCollider>().radius=.42f;
        unit.AddComponent<SteeringMovementAgent>();
        var actor=unit.AddComponent<EnemyAI>();
        actor.enabled=false;
        actor.Initialize(EnemyType.Guardian,player,null,SentinelTuning.EliteGuardian());
        Physics.SyncTransforms();
        return actor;
    }
    private static float Loss(EnemyAI unit)=>unit.MaxHealth-unit.CurrentHealth;

    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit)yield return null;
        player=PlayerController.Instance;
        kit=player.Kit;
        player.ProbeInput=()=>new OperatorInput(movement,Vector2.zero,buttons);
        var floor=Item("Equipment deck",Vector3.down*.15f);
        floor.layer=RuntimeNavMeshBuilder.GeometryLayer;
        floor.AddComponent<BoxCollider>().size=new Vector3(52,.3f,52);
        Lane("hand");
        Plate(.43f);
        while(!player.Grounded || player.Weapon.Drawing)yield return null;
        int shots=player.Weapon.Shots;
        Require(kit.Selected==PodMode.Pulse && kit.Full && kit.Stock(PodMode.Rotor)==1,"initial stock");
        for(int i=1;i<=7;i++)
        {
            buttons=OperatorAction.CycleGear;
            yield return null;
            yield return null;
            Require(kit.Selected==(PodMode)(i%4),"gear skipped, repeated or failed to wrap");
            buttons=0;
            yield return null;
        }
        Require(kit.Selected==PodMode.Rotor && kit.Label=="R8 磁返轮" && kit.Count==1,"R8 selection");
        buttons=OperatorAction.Throw|OperatorAction.Fire;
        yield return null;
        Require(kit.Action==TacticalAction.Throw && kit.Count==1 && !kit.RotorFlying,"no release windup");
        buttons=OperatorAction.Throw;
        ProductMenuController.SetPaused(true);
        float age=kit.Age;
        for(int i=0;i<5;i++)yield return null;
        Require(kit.Age==age && !kit.Committed && kit.Count==1,"windup advanced while paused");
        ProductMenuController.SetPaused(false);
        while(kit.Busy)yield return null;
        for(int i=0;i<4;i++)yield return null;
        Require(!kit.Busy && !kit.RotorFlying && kit.Full && kit.Thrown==0 && player.Weapon.Shots==shots,
            "wall consumed stock, retriggered or fired gun");
        Passed("cycle=4 blocked=true ammoSpent=0 paused=true");

        Lane("early");
        var compound=Guard(0,3.6f);
        yield return null;
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.Busy && !kit.Committed)yield return null;
        var early=kit.RotorForProbe;
        Require(early!=null && kit.Thrown==1 && kit.Count==0 && !kit.Full,"failed clear throw");
        kit.Initialize(player,player.Weapon);
        Require(kit.Refill()==0 && kit.Refill()==0 && kit.Count==0,"duplicate on outbound resupply");
        ProductMenuController.SetPaused(true);
        var frozen=early.Position;
        for(int i=0;i<6;i++)yield return null;
        Require(kit.RotorFlying && early.Position==frozen && !kit.RotorReturning,"flight advanced during pause");
        ProductMenuController.SetPaused(false);
        while(early.Outbound<4.8f && kit.RotorFlying)yield return null;
        Require(kit.Busy && kit.Committed && !kit.RotorReturning && Loss(compound)==52f && kit.Strikes==1,
            "compound contact or release timing");
        buttons=OperatorAction.Throw;
        yield return null;
        Require(kit.Busy && kit.RotorReturning && kit.Thrown==1 && kit.Refill()==0,"early recall ignored or duplicated");
        while(kit.RotorFlying)yield return null;
        Require(!kit.RotorReturning && Loss(compound)==124f && kit.Strikes==2 && kit.Count==0 &&
            Mathf.Abs(kit.RotorRecovery-5f)<.01f,"missing second contact or recovery");
        Passed($"heldReturn=true turnM={early.Outbound:F2} contacts=2 dealt={Loss(compound):F0}");

        stage="recovery";
        float caught=Time.time, recovery=kit.RotorRecovery;
        ProductMenuController.SetPaused(true);
        for(int i=0;i<6;i++)yield return null;
        Require(kit.RotorRecovery==recovery && kit.Count==0,"recovery advanced while paused");
        ProductMenuController.SetPaused(false);
        Require(kit.Refill()==0 && kit.Count==0,"locker bypassed recovery");
        while(kit.Count==0)yield return null;
        float elapsed=Time.time-caught;
        for(int i=0;i<5;i++)yield return null;
        Require(elapsed>=4.99f && elapsed<5.05f && kit.Thrown==1 && !kit.Busy && kit.Full &&
            kit.RotorRecovery==0f && kit.Refill()==0,"wrong recovery time or held throw repeated");
        Passed($"seconds={elapsed:F3} stock={kit.Count} repeated=false");

        Lane("sidestep");
        var near=Guard(0,6f);
        var side=Guard(1.4f,8.5f);
        yield return null;
        buttons=OperatorAction.Throw;
        yield return null;
        while(kit.Busy && !kit.Committed)yield return null;
        var turn=kit.RotorForProbe;
        Require(turn!=null && kit.Thrown==2,"second launch");
        while(kit.RotorFlying && turn.Outbound<3f)yield return null;
        movement=Vector2.right;
        while(kit.RotorFlying && !kit.RotorReturning && player.transform.position.x-Deck.x<2.8f)yield return null;
        movement=Vector2.zero;
        while(kit.RotorFlying && !kit.RotorReturning)yield return null;
        float shift=player.transform.position.x-Deck.x;
        Require(kit.RotorReturning && Mathf.Abs(turn.Outbound-17f)<.001f &&
            shift>2.7f && Loss(near)==52f && Loss(side)==0f,
            $"unexpected turn at {turn.Outbound:F2} shift={shift:F2} hit={Loss(near)}/{Loss(side)}");
        while(kit.RotorFlying)yield return null;
        var gap=Vector3.Distance(turn.Position,player.transform.position+Vector3.up*1.54f);
        Require(kit.RotorRecovery>0f && gap<.015f && Loss(near)==52f && Loss(side)==72f && kit.Strikes==4,
            $"return missed moving receiver or wrong target gap={gap:F3} hit={Loss(near)}/{Loss(side)}");
        buttons=0;
        Passed($"turnM={turn.Outbound:F2} shiftM={shift:F2} returnGapM={gap:F3} separateTargets=true");
        while(kit.Count==0)yield return null;

        Lane("wall");
        var exposed=Guard(0,2.5f);
        var behind=Guard(0,6f);
        Plate(4f);
        yield return null;
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.Busy && !kit.Committed)yield return null;
        var bounce=kit.RotorForProbe;
        Require(bounce!=null,"wall lane release");
        while(kit.RotorFlying && !kit.RotorReturning)yield return null;
        Require(kit.RotorReturning && bounce.Outbound>3.4f && bounce.Outbound<3.9f &&
            Loss(exposed)==52f && Loss(behind)==0f,"hard wall did not turn the disc");
        while(kit.RotorFlying)yield return null;
        Require(Loss(exposed)==124f && Loss(behind)==0f && kit.Strikes==6 && kit.RotorRecovery>0f,"wall bypass");
        Passed($"turnM={bounce.Outbound:F2} nearDamage={Loss(exposed)} protectedDamage={Loss(behind)}");
        while(kit.Count==0)yield return null;

        Lane("loss");
        var target=Guard(0,2.5f);
        yield return null;
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.Busy && !kit.Committed)yield return null;
        var lost=kit.RotorForProbe;
        Require(lost!=null,"return lane release");
        while(kit.RotorFlying && lost.Outbound<7.2f)yield return null;
        Plate(4f);
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.RotorFlying)yield return null;
        Require(lost.Position.z>Deck.z+4f && kit.Count==0 && kit.RotorRecovery==0f &&
            Loss(target)==52f && kit.Strikes==7,"obstructed return credited a catch or hit through cover");
        float waitUntil=Time.time+5.2f;
        while(Time.time<waitUntil)yield return null;
        buttons=OperatorAction.Throw;
        yield return null;
        Require(!kit.Busy && kit.Thrown==4 && kit.Count==0 && kit.LastEmptyTime==Time.time,
            "lost rotor regenerated");
        Lane("locker");
        var locker=Item("Real R8 supply",Vector3.forward*2f).AddComponent<SupplyLocker>();
        locker.Install();
        Physics.SyncTransforms();
        yield return null;
        buttons=OperatorAction.Interact;
        yield return null;
        buttons=0;
        yield return null;
        Require(locker.Spent && kit.Count==1 && kit.Full && kit.Refill()==0 && !kit.RotorFlying,
            "locker failed to replace exactly one lost ring");
        Passed($"lostAtM={lost.Position.z-Deck.z:F2} throughWall=0 automatic=0 supplies=1");

        Lane("death");
        var survivor=Guard(0,13f);
        yield return null;
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.Busy)yield return null;
        buttons=OperatorAction.CycleGear;
        yield return null;
        buttons=0;
        Require(kit.Selected==PodMode.Pulse && kit.RotorFlying && kit.Stock(PodMode.Rotor)==0 &&
            kit.Thrown==5 && player.Weapon.Shots==shots,"changing gear duplicated or cancelled flight");
        Require(player.CurrentHealth==100f && player.ApplyDamage(new DamageInfo(150f,player.transform.position,
            Vector3.back,gameObject)),"failed terminal fixture or self damage");
        yield return null;
        Require(MissionDirector.IsGameOver && !kit.RotorFlying && !kit.RotorReturning &&
            kit.Stock(PodMode.Rotor)==0 && Loss(survivor)==0f && kit.Strikes==7,"rotor survived death");
        Require(AudioFeedback.Instance && AudioFeedback.Instance.RotorVoicesForProbe,"missing rotor cue");
        Passed("gearChanged=true cleanup=true selfDamage=0");
    }
}
#endif
