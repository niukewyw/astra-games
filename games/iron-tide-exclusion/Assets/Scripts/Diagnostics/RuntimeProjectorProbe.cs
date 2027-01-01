#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// Controlled contact lane, not a scored playthrough. Deployment uses the
// actual OperatorInput path and K4 prefab. Only the terminal death check
// injects a damage event, after the entire 30 s cooldown has elapsed.
[DefaultExecutionOrder(205)]
public sealed class RuntimeProjectorProbe : MonoBehaviour
{
    private static readonly Vector3 Deck=new Vector3(139f,0f,156f);
    private PlayerController actor;
    private ArcProjector unit;
    private OperatorAction buttons;
    private int cases,errors;
    private float timeout,previousStep;
    private int previousRate;
    private string stage="boot";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-projectorprobe")>=0)
            new GameObject("K4 deployment verification").AddComponent<RuntimeProjectorProbe>();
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
    private void Finish(bool success,string why)
    {
        if(actor)actor.ProbeInput=null;
        string status=$"stage={stage} cases={cases} errors={errors} t={Time.time:F2} placed={unit?.Placements}"+
            $" bursts={unit?.Bursts} hits={unit?.Strikes} kills={unit?.Eliminations} remaining={unit?.ReadyIn:F2}";
        if(success)Debug.Log("PROJECTORPROBE_PASS "+status);
        else Debug.LogError($"PROJECTORPROBE_FAIL {status} reason={why}");
        Application.Quit(success?0:1);
    }
    private IEnumerator Start()
    {
        Application.logMessageReceived+=Observe;
        previousStep=Time.captureDeltaTime;previousRate=Application.targetFrameRate;
        Time.captureDeltaTime=1f/60f;
        Application.targetFrameRate=-1;
        timeout=Time.realtimeSinceStartup+90f;
        var test=Exercise();
        while(true)
        {
            bool more;
            try { more=test.MoveNext(); }
            catch(Exception error){Finish(false,error.ToString());yield break;}
            if(errors!=0 || Time.realtimeSinceStartup>timeout || (MissionDirector.IsGameOver && stage!="death"))
            {
                Finish(false,"runtime error, timeout or premature end");
                yield break;
            }
            if(!more){Finish(cases==8,"incomplete");yield break;}
            yield return null;
        }
    }
    private void Passed(string details)
    {
        ++cases;
        Debug.Log($"PROJECTORPROBE_CASE stage={stage} {details}");
    }
    private static void Require(bool condition,string reason)
    {
        if(!condition)throw new InvalidOperationException(reason);
    }
    private GameObject Item(string title,Vector3 local)
    {
        var obj=new GameObject(title);
        obj.transform.SetParent(transform,false);
        obj.transform.position=Deck+local;
        return obj;
    }
    private GameObject Block(Vector3 local,Vector3 size)
    {
        var block=Item("Solid",local);
        block.layer=RuntimeNavMeshBuilder.GeometryLayer;
        block.AddComponent<BoxCollider>().size=size;
        Physics.SyncTransforms();
        return block;
    }
    private EnemyAI Guard(float range)
    {
        var obj=Item("K4_fixture_"+range,new Vector3(0,1f,range));
        var body=obj.AddComponent<CapsuleCollider>();
        body.radius=.45f;body.height=1.98f;
        var plate=Item("Extra plate",default);
        plate.transform.SetParent(obj.transform,false);
        plate.transform.localPosition=new Vector3(0,.2f,-.25f);
        plate.AddComponent<SphereCollider>().radius=.3f;
        obj.AddComponent<SteeringMovementAgent>();
        var target=obj.AddComponent<EnemyAI>();
        target.Initialize(EnemyType.Guardian,actor,Array.Empty<Vector3>(),SentinelTuning.EliteGuardian());
        target.enabled=false;
        return target;
    }
    private void Rejected(ProjectorIssue expected)
    {
        Require(!unit.Active && unit.Placements==0 && unit.ReadyIn==0 && unit.Rejection==expected,
            $"expected={expected} result={unit.Rejection} ready={unit.ReadyIn:F2}");
    }
    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Projector)yield return null;
        actor=PlayerController.Instance;
        unit=actor.Projector;
        var gun=actor.Weapon;
        var kit=actor.Kit;
        Require(MissionSession.Mode==ArenaMode.Sweep,"use Sweep");
        Block(Vector3.down*.15f,new Vector3(40,.3f,40));
        actor.ReturnToFloor(Deck+Vector3.up*.025f,0,0);
        actor.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,buttons);
        Physics.SyncTransforms();
        while(!actor.Grounded || gun.DeviceBusy)yield return null;
        Require(unit.ReadyIn==0 && !unit.Active && kit.Full,"bad initial inventory");

        stage="cover";
        var wall=Block(new Vector3(0,1,1.05f),new Vector3(2,2,.035f));
        buttons=OperatorAction.Deploy;
        yield return null;
        Rejected(ProjectorIssue.Blocked);
        wall.SetActive(false);
        for(int i=0;i<5;i++)yield return null;
        Rejected(ProjectorIssue.Blocked);
        buttons=0;yield return null;
        Passed("held=true purchases=0");

        stage="moving-floor";
        var car=Block(new Vector3(0,.03f,2f),new Vector3(1.2f,.06f,1.2f));
        car.AddComponent<Rigidbody>().isKinematic=true;
        Physics.SyncTransforms();
        buttons=OperatorAction.Deploy;yield return null;
        Rejected(ProjectorIssue.Moving);
        car.SetActive(false);
        buttons=0;yield return null;
        Passed("kinematic=true purchases=0");

        stage="busy";
        buttons=OperatorAction.Throw|OperatorAction.CycleGear|OperatorAction.Deploy;
        yield return null;
        Rejected(ProjectorIssue.Busy);
        Require(kit.Selected==PodMode.Arc && kit.Full,"gear cycle consumed a pod");
        buttons=0;yield return null;
        buttons=OperatorAction.Secondary;yield return null;
        Require(gun.Drawing,"weapon transition failed");
        buttons=OperatorAction.Deploy;yield return null;
        Rejected(ProjectorIssue.Busy);
        buttons=0;
        while(gun.Drawing)yield return null;
        buttons=OperatorAction.Knife;yield return null;
        buttons=OperatorAction.Deploy;yield return null;
        Rejected(ProjectorIssue.Busy);
        buttons=0;
        while(kit.Busy || gun.DeviceBusy)yield return null;
        Passed("gear=arc draw=blocked knife=blocked");

        stage="deploy";
        var a=Guard(4.5f);
        var b=Guard(8.25f);
        var c=Guard(12f);
        var d=Guard(15.55f);
        var door=Block(new Vector3(0,1,6.25f),new Vector3(3,2,.06f));
        Physics.SyncTransforms();
        buttons=OperatorAction.Deploy;yield return null;
        Require(unit.Active && unit.Placements==1 && unit.ReadyIn>29.9f && unit.ActiveSeconds>13.9f,
            "deployment failed "+unit.Rejection);
        Vector3 baseAt=unit.Device.transform.position;
        Require(Vector3.Distance(baseAt,Deck+Vector3.forward*2f)<.05f &&
            Vector3.Dot(-unit.Device.transform.forward,actor.transform.forward)>.99f,"placement pose "+baseAt);
        var tip=unit.Device.transform.InverseTransformPoint(unit.Outlet);
        Require(Mathf.Abs(tip.x-.158f)<.045f && Mathf.Abs(tip.y-.201f)<.045f && Mathf.Abs(tip.z-.034f)<.045f,
            "wrong halo "+tip);
        buttons=0;yield return null;
        Passed($"origin={baseAt:F3} outlet={tip:F3} ready={unit.ReadyIn:F2}");

        stage="chain";
        while(unit.Bursts<1 && unit.Active)yield return null;
        Require(unit.Strikes==1 && a.MaxHealth-a.CurrentHealth==18f && b.CurrentHealth==b.MaxHealth,
            "discharge crossed the closed door");
        for(int i=0;i<4;i++)yield return null;
        var values=new MaterialPropertyBlock();
        int illuminated=0;
        foreach(var part in unit.Device.GetComponentsInChildren<Renderer>())
        {
            if(!(part.name.Contains("Halo") || part.name.Contains("Star") || part.name.Contains("Indicator")))continue;
            part.GetPropertyBlock(values);
            float amount=values.GetFloat("_Discharge");
            Require(amount>0 && amount<=1f,"missing light pulse on "+part.name);
            ++illuminated;
        }
        Require(illuminated==3,"expected three signal renderers");
        door.SetActive(false);
        while(unit.Bursts<2 && unit.Active)yield return null;
        Require(unit.Strikes==4 && a.MaxHealth-a.CurrentHealth==36f && b.MaxHealth-b.CurrentHealth==12f &&
            c.MaxHealth-c.CurrentHealth==8f && d.CurrentHealth==d.MaxHealth && kit.Strikes==4,
            $"unexpected chain health {a.CurrentHealth}/{b.CurrentHealth}/{c.CurrentHealth}/{d.CurrentHealth}");
        Passed($"blocked=1 exposed=3 damage=18/12/8 hits={unit.Strikes} lit={illuminated}");

        stage="pause";
        float active=unit.ActiveSeconds,cooldown=unit.ReadyIn;
        ProductMenuController.SetPaused(true);
        for(int i=0;i<20;i++)yield return null;
        Require(ProductMenuController.IsPaused && Mathf.Abs(unit.ReadyIn-cooldown)<.03f &&
            Mathf.Abs(unit.ActiveSeconds-active)<.03f && unit.Strikes==4,"clock or chain moved under pause");
        ProductMenuController.SetPaused(false);
        Passed($"active={active:F2} cooldown={cooldown:F2}");

        stage="expiry";
        while(unit.Active)yield return null;
        Require(!unit.Device && unit.Bursts==10 && unit.Strikes==28 && unit.Eliminations==1 &&
            kit.Strikes==unit.Strikes && kit.Eliminations==1 && kit.Full && gun.Shots==0 &&
            a.State==EnemyState.Dead && d.MaxHealth-d.CurrentHealth==8f && Mathf.Abs(unit.ReadyIn-16f)<.06f,
            $"expiry/receipts bursts={unit.Bursts} hits={unit.Strikes} kills={unit.Eliminations} last={d.CurrentHealth}");
        buttons=OperatorAction.Deploy;yield return null;
        Require(unit.Rejection==ProjectorIssue.Charging,"early reactivation");
        while(unit.ReadyIn>0)yield return null;
        yield return null;
        Require(!unit.Active && unit.Placements==1 && unit.Strikes==28,"hold retriggered across cooldown");
        Passed($"duration=14 readyAfter={Time.time-unit.LastPlacementTime:F2} hits=28 kills=1");

        stage="death";
        buttons=0;yield return null;
        buttons=OperatorAction.Deploy;yield return null;
        Require(unit.Active && unit.Placements==2,"new press failed");
        buttons=0;
        Require(actor.ApplyDamage(new DamageInfo(150f,actor.transform.position,Vector3.back,gameObject)),"death blocked");
        yield return null;
        Require(MissionDirector.IsGameOver && !unit.Active && !unit.Device && unit.Strikes==28,
            "device remained active after death");
        Passed("secondPlacement=true cleanup=true");
    }
}
#endif
