#if TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Exercises the authored game deck and the real weapon/input/collision pipeline.
// Actor starting positions are controlled for the range and masking cases.
[DefaultExecutionOrder(208)]
internal sealed class RuntimeStratusProbe : MonoBehaviour
{
    private static readonly string[] Args=Environment.GetCommandLineArgs();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Args,"-stratusprobe")>=0)
            new GameObject("Stratus electrical acceptance").AddComponent<RuntimeStratusProbe>();
    }
    private int errors,cases,rate;
    private PlayerController player;
    private MissionDirector match;
    private StratusCatalyst collector;
    private StratusDeck deck;
    private readonly List<EnemyAI> actors=new();
    private Vector2 move;
    private OperatorAction action;
    private string stage="launch";
    private static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException(reason);
    }
    private void Passed(string message)
    {
        ++cases;
        Debug.Log($"STRATUS_CASE {stage} {message} t={Time.time:F3}");
    }
    private void Observe(string text,string trace,LogType type)
    {
        if(type is LogType.Error or LogType.Exception or LogType.Assert)++errors;
    }
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        if(player)player.ProbeInput=null;
    }
    private void Finish(bool valid,string why)
    {
        string detail=$"hz={rate} cases={cases} stage={stage} errors={errors} feet={player?.transform.position:F3}"+
            $" pulses={collector?.Pulses} links={collector?.LastLinks} fraction={collector?.Fraction:F2}"+
            $" kills={collector?.Kills} shots={player?.Weapon?.Shots} t={Time.time:F3}";
        if(valid)Debug.Log("STRATUS_PASS "+detail);
        else Debug.LogError($"STRATUS_FAIL {detail} {why}");
        Application.Quit(valid?0:1);
    }
    private IEnumerator Start()
    {
        Application.logMessageReceived+=Observe;
        int choice=Array.IndexOf(Args,"-arrayhz");
        if(choice<0 || choice+1>=Args.Length || !int.TryParse(Args[choice+1],out rate))rate=60;
        rate=Mathf.Clamp(rate,20,180);
        Application.targetFrameRate=-1;
        Time.captureDeltaTime=1f/rate;
        var max=Time.realtimeSinceStartup+110f;
        var run=CheckField();
        while(true)
        {
            bool more;
            try {more=run.MoveNext();}
            catch(Exception ex){Finish(false,ex.ToString());yield break;}
            if(errors>0 || MissionDirector.IsGameOver || Time.realtimeSinceStartup>max || Time.time>80f)
            {
                Finish(false,"error, match over or timeout");
                yield break;
            }
            if(!more){Finish(cases==11,"missing cases");yield break;}
            yield return run.Current;
        }
    }
    private static Vector3 Heel(Vector3 floor,float tolerance,string label)
    {
        bool onDeck=NavMesh.SamplePosition(floor,out var hit,tolerance,NavMesh.AllAreas);
        Check(onDeck && Mathf.Abs(hit.position.y-floor.y)<.3f,
            $"detached {label} expected={floor:F3} nearest={hit.position:F3} delta={hit.distance:F2}");
        return hit.position;
    }
    private void Connect()
    {
        deck.ValidateDeck();
        var origin=Heel(deck.Entry.position,.25f,"entry");
        NavMeshPath path=new();
        int legs=0;
        float drift=0f;
        void Walk(Vector3 dest,string id,float distance=.58f)
        {
            var floor=Heel(dest,distance,id);
            Check(NavMesh.CalculatePath(origin,floor,NavMesh.AllAreas,path) &&
                path.status==NavMeshPathStatus.PathComplete,"no path "+id);
            drift=Mathf.Max(drift,Vector3.Distance(dest,floor));
            ++legs;
        }
        foreach(var post in deck.Guards)
            foreach(var point in post.points)Walk(point-Vector3.up*NavMeshMovementAgent.PivotHeight,post.id);
        foreach(var point in deck.Reserves)Walk(point-Vector3.up*NavMeshMovementAgent.PivotHeight,"reserve");
        foreach(var point in deck.Zones)Walk(point,"capture",.3f);
        foreach(var stock in deck.Supplies)Walk(stock.position+stock.forward*1.32f,"resupply",.6f);
        Check(legs==44,"missing route");
        Passed($"paths={legs} maxDrift={drift:F4} navTriangles={RuntimeNavMeshBuilder.Instance.TriangleCount}");
    }
    private void Stand(Vector3 floor,float heading,float pitch=0)
    {
        player.ReturnToFloor(floor+Vector3.up*.055f,heading,pitch);
        Physics.SyncTransforms();
    }
    private void Aim(Vector3 feet)
    {
        var delta=deck.Field.transform.position-(feet+Vector3.up*1.62f);
        player.ReturnToFloor(feet,Quaternion.LookRotation(delta).eulerAngles.y,
            -Mathf.Atan2(delta.y,new Vector2(delta.x,delta.z).magnitude)*Mathf.Rad2Deg);
        Physics.SyncTransforms();
    }
    private EnemyAI Place(string name,float x,float z)
    {
        var ai=actors.Find(a=>a.name==name);
        Check(ai!=null,"missing patrol "+name);
        ai.gameObject.SetActive(false);
        ai.transform.position=Heel(new Vector3(x,0,z),.6f,name)+Vector3.up*NavMeshMovementAgent.PivotHeight;
        ai.gameObject.SetActive(true);
        Physics.SyncTransforms();
        Check(ai.isActiveAndEnabled && ai.MainHitVolume && ai.GetComponent<NavMeshMovementAgent>().IsUsingNavMesh,
            "failed to rejoin "+name);
        return ai;
    }
    private IEnumerator CheckField()
    {
        yield return null;
        yield return null;
        deck=FindAnyObjectByType<StratusDeck>();
        collector=StratusCatalyst.Instance;
        match=MissionDirector.Instance;
        player=PlayerController.Instance;
        Check(MissionSession.AtStratus && MissionSession.Mode==ArenaMode.Sweep && deck && collector && player,
            "run -map stratus -mode Sweep");
        player.ProbeInput=()=>new OperatorInput(move,Vector2.zero,action);
        player.SetProbeProtection(120f);
        for(int i=0;i<match.Encounter.ActorCount;i++)
        {
            var ai=match.Encounter.ActorAt(i);
            actors.Add(ai);
            ai.gameObject.SetActive(false);
        }
        stage="routes";
        Check(actors.Count==8,"patrol count");
        Connect();
        var field=deck.Field;
        var centre=field.transform.position;
        var entry=new Vector3(0,.025f,-14);
        var eye=StratusDeck.ReferenceEye;
        var axis=(centre-eye).normalized;
        stage="masks";
        Check(ShotTrace.Cast(new Ray(eye,axis),50f,out var contact) && contact.collider==field,"no sight to ball");
        Check(ShotTrace.Cast(new Ray(eye,(centre+Vector3.right*2.94f-eye).normalized),50f,out var rim) &&
              rim.collider.name.StartsWith("Band",StringComparison.Ordinal),"ring hole "+rim.collider?.name);
        Check(!collector.Clear(centre+Vector3.right*8f) && collector.Clear(centre+Vector3.back*8f) &&
              !collector.Clear(centre+Vector3.back*18.01f),"rim or range");
        bool Copper(float amount,GameObject owner,Collider volume,Vector3 pt) =>
            collector.ApplyDamage(new DamageInfo(amount,pt,axis,owner,volume));
        Check(!Copper(80f,player.gameObject,null,contact.point) &&
              !Copper(20f,actors[0].gameObject,field,contact.point) &&
              !Copper(float.NaN,player.gameObject,field,contact.point) &&
              !Copper(float.PositiveInfinity,player.gameObject,field,contact.point) &&
              !Copper(21f,player.gameObject,field,centre) && collector.Fraction==0,"invalid input charged field");
        Passed($"target={contact.point:F3} rim={rim.collider.name} excluded=5");

        stage="foothold";
        Stand(new Vector3(-18.126f,0,-14.55f),0f);
        move=Vector2.up;
        float limit=Time.time+3.3f;
        while(player.transform.position.z < -5.85f && Time.time<limit)yield return null;
        move=Vector2.zero;
        var pos=player.transform.position;
        Check(pos.y>1.48f && pos.z> -6f,"forward ramp blocked");
        Passed($"upper={pos:F3}");
        stage="crossover";
        Stand(new Vector3(-14.93f,1.56f,7.25f),90f);
        move=Vector2.up;
        limit=Time.time+3f;
        while(player.transform.position.x< -7.82f && Time.time<limit)yield return null;
        move=Vector2.zero;
        yield return new WaitForSeconds(.21f);
        pos=player.transform.position;
        Check(pos.y<.12f && pos.x> -7.99f,"cross ramp blocked");
        Passed($"lower={pos:F3}");
        stage="underpass";
        Stand(new Vector3(-5.019f,0,.01f),-90);
        move=Vector2.up;
        limit=Time.time+2.84f;
        while(player.transform.position.x> -11.517f && Time.time<limit)yield return null;
        move=Vector2.zero;
        Check(player.transform.position.x< -11.47f,"portal snag");
        action=OperatorAction.Crouch|OperatorAction.ToggleView;
        yield return null;
        action=OperatorAction.Crouch;
        yield return new WaitForSeconds(.49f);
        Check(OperatorCamera.IsThirdPerson && player.IsCrouched,"third person crouch");
        action=OperatorAction.ToggleView;
        yield return null;
        action=0;
        yield return new WaitForSeconds(.45f);
        Check(!OperatorCamera.IsThirdPerson && !player.IsCrouched,"standing first person");
        Passed($"underpass={player.transform.position:F3} crouch=True view=True");

        stage="store";
        Aim(entry);
        yield return new WaitForSeconds(.38f);
        var gun=player.Weapon;
        int shots=gun.Shots;
        Check(!gun.IsMagnetic && gun.CurrentSlot==0,"start on carbine");
        for(int i=0;i<3;i++)
        {
            Aim(entry);
            action=OperatorAction.Fire;
            yield return null;
            action=0;
            yield return new WaitForSeconds(.24f);
            float expected=Mathf.Min(1,(i+1)*.34f);
            Check(gun.Shots==shots+i+1 && Mathf.Abs(collector.Fraction-expected)<.001f,"P7 step "+i);
        }
        Check(collector.Armed && collector.Pulses==0,"empty deck consumed shot");
        Passed($"P7={gun.Shots-shots} charged={collector.Fraction:F2} cues={HUDController.Instance.CollectorForProbe}");
        stage="occluded";
        // West abutment and the solid left bearing are real level cover.
        var hidden=Place("South inspection",-6.19f,4.03f);
        Check(!collector.Clear(hidden.MainHitVolume.bounds.center),"test enemy not under cover");
        var hp=hidden.CurrentHealth;
        yield return new WaitForSeconds(.208f);
        Check(hidden.CurrentHealth==hp && collector.Armed && collector.Pulses==0,"passed through ring");
        Passed($"occluded={hidden.name} hp={hp}");
        hidden.gameObject.SetActive(false);

        stage="pulse";
        var heavy=Place("East bank",.018f,-1.946f);
        var first=Place("Trim station",-1.787f,-2.755f);
        var second=Place("Upper west",1.966f,-3.361f);
        var last=Place("Return runner",-3.055f,-5.327f);
        foreach(var ai in new[]{heavy,first,second,last})
            Check(collector.Clear(ai.MainHitVolume.bounds.center),"fixture not clear "+ai.name);
        int before=match.DisabledEnemies;
        limit=Time.time+.51f;
        while(collector.Pulses==0 && Time.time<limit)yield return null;
        Check(collector.Pulses==1 && collector.LastLinks==3 && collector.Fraction==0f &&
              heavy.ArcSuppressed && Mathf.Abs(heavy.CurrentHealth-heavy.MaxHealth+StratusCatalyst.Damage)<.01f &&
              first.State==EnemyState.Dead && second.State==EnemyState.Dead && last.CurrentHealth==last.MaxHealth &&
              match.DisabledEnemies==before+2 && collector.Kills==2,"nearest three, stun, credit");
        Check(!Copper(100,player.gameObject,field,contact.point),"charged during cooldown");
        Passed($"shield={heavy.CurrentHealth} kills={collector.Kills} outside={last.CurrentHealth} cooldown={collector.ReadyIn:F2}");
        last.gameObject.SetActive(false);
        heavy.gameObject.SetActive(false);
        stage="interlock";
        ProductMenuController.SetPaused(true);
        float then=collector.ReadyIn;
        var saved=deck.Gimbal.rotation;
        for(int i=0;i<10;i++)yield return null;
        Check(collector.ReadyIn==then && Quaternion.Angle(deck.Gimbal.rotation,saved)<.03f &&
              !Copper(100,player.gameObject,field,contact.point),"pause leakage");
        ProductMenuController.SetPaused(false);
        bool reduced=GameSettings.Current.reducedMotion;
        GameSettings.Current.reducedMotion=true;
        yield return null;
        saved=deck.Gimbal.rotation;
        yield return new WaitForSeconds(.27f);
        Check(Quaternion.Angle(deck.Gimbal.rotation,saved)<.03f,"motion reduction");
        GameSettings.Current.reducedMotion=false;
        action=OperatorAction.Magnetic;
        yield return null;
        action=0;
        while(collector.ReadyIn>0f)yield return null;
        Check(gun.IsMagnetic && Quaternion.Angle(deck.Gimbal.rotation,saved)>25f &&
            !collector.Armed && collector.Pulses==1,"reset or missing gimbal");
        GameSettings.Current.reducedMotion=reduced;
        Passed("pause=True reducedMotion=True restored=True");

        stage="railgun";
        Aim(entry);
        yield return new WaitForSeconds(.19f);
        shots=gun.Shots;
        action=OperatorAction.Fire;
        limit=Time.time+1.9f;
        while(gun.Shots==shots && Time.time<limit)yield return null;
        action=0;
        yield return new WaitForSeconds(.28f);
        Check(collector.Armed && gun.Shots==shots+1 && collector.Pulses==1,"M6 did not store full energy");
        Passed($"M6={gun.Shots-shots} stored={collector.Fraction}");
        stage="scatter";
        Place("Return runner",1.19f,-3.817f);
        limit=Time.time+.69f;
        while(collector.Pulses==1 && Time.time<limit)yield return null;
        Check(collector.Pulses==2 && collector.Kills==3 && collector.LastLinks==1,"release held energy");
        action=OperatorAction.Secondary|OperatorAction.ToggleView;
        yield return null;
        action=0;
        Aim(new Vector3(0,.018f,-1.925f));
        while(collector.ReadyIn>0)yield return null;
        yield return null;
        Check(gun.CurrentSlot==1 && OperatorCamera.IsThirdPerson,"B9 shoulder selection");
        var live=OperatorCamera.SightRay(player,40);
        Check(ShotTrace.Cast(live,40f,out contact) && contact.collider==field,"shoulder obstructed");
        shots=gun.Shots;
        action=OperatorAction.Fire;
        yield return null;
        action=0;
        yield return new WaitForSeconds(.29f);
        Check(gun.Shots==shots+1 && collector.Armed && collector.Pulses==2 && match.DisabledEnemies==3,
            "B9 third-person grouping or duplicate credit");
        Passed($"B9={gun.Shots-shots} aim=third stored=True links={collector.LastLinks}");
    }
}
#endif
