#if TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Exercises the authored game deck and the real weapon/input/collision pipeline.
// Actor starting positions are controlled for the range and masking cases.
[DefaultExecutionOrder(208)]
internal sealed class RuntimeBathyalProbe : MonoBehaviour
{
    private static readonly string[] Args=Environment.GetCommandLineArgs();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Args,"-bathyalprobe")>=0)
            new GameObject("Bathyal winch acceptance").AddComponent<RuntimeBathyalProbe>();
    }
    private int errors,cases,rate;
    private PlayerController player;
    private MissionDirector match;
    private BathyalWinch winch;
    private BathyalDeck deck;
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
        Debug.Log($"BATHYAL_CASE {stage} {message} t={Time.time:F3}");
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
            $" lift={winch?.Height:F3} trips={winch?.Trips} cut={winch?.Cut} t={Time.time:F3}";
        if(valid)Debug.Log("BATHYAL_PASS "+detail);
        else Debug.LogError($"BATHYAL_FAIL {detail} {why}");
        Application.Quit(valid?0:1);
    }
    private IEnumerator Start()
    {
        Application.logMessageReceived+=Observe;
        int choice=Array.IndexOf(Args,"-bathyalhz");
        if(choice<0 || choice+1>=Args.Length || !int.TryParse(Args[choice+1],out rate))rate=60;
        rate=Mathf.Clamp(rate,20,180);
        Application.targetFrameRate=-1;
        Time.captureDeltaTime=1f/rate;
        var max=Time.realtimeSinceStartup+110f;
        var run=Exercise();
        while(true)
        {
            bool more;
            try {more=run.MoveNext();}
            catch(Exception ex){Finish(false,ex.ToString());yield break;}
            if(errors>0 || MissionDirector.IsGameOver || Time.realtimeSinceStartup>max || Time.time>120f)
            {
                Finish(false,"error, match over or timeout");
                yield break;
            }
            if(!more){Finish(cases==15,"missing cases");yield break;}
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
        foreach(var control in deck.Consoles)Walk(control.transform.position-control.transform.forward*1.47f-Vector3.up*.775f,"switch",.57f);
        foreach(var station in deck.Culvert)Walk(station,"culvert",.59f);
        Check(legs==51,"missing route");
        Passed($"paths={legs} maxDrift={drift:F4} navTriangles={RuntimeNavMeshBuilder.Instance.TriangleCount}");
    }
    private void Stand(Vector3 floor,float heading,float pitch=0)
    {
        player.ReturnToFloor(floor+Vector3.up*.055f,heading,pitch);
        Physics.SyncTransforms();
    }
    private Vector3 Centre=>new Vector3(deck.Mechanism.position.x,.253f,deck.Mechanism.position.z);
    private void Face(Transform target,Vector3 feet,float h)
    {
        var direction=target.position+Vector3.up*h-feet-Vector3.up*1.62f;
        var q=Quaternion.LookRotation(direction).eulerAngles;
        Stand(feet,q.y,Mathf.DeltaAngle(0,q.x));
    }
    private void Panel(int i)
    {
        var t=deck.Consoles[i].transform;
        var at=t.position-t.forward*1.67f;
        Face(t,new Vector3(at.x,0,at.z),.26f);
    }
    private bool Sounding(string name)
    {
        foreach(var voice in AudioFeedback.Instance.GetComponentsInChildren<AudioSource>())
            if(voice.clip && voice.clip.name==name)return true;
        return false;
    }
    private void Lane(bool open)
    {
        const int all=NavMesh.AllAreas;
        Vector3 lo=Heel(Centre+new Vector3(0,-.253f,-6.4f),.36f,"south");
        Vector3 hi=Heel(Centre+new Vector3(0,-.253f,6.4f),.36f,"north");
        Check(NavMesh.SamplePosition(Centre,out var heel,.38f,all)==open,"centre cut incorrect");
        Check(NavMesh.Raycast(lo,hi,out var nav,all)!=open,$"path blocked={nav.hit} at {nav.position:F3}");
        var path=new NavMeshPath();
        Check(NavMesh.CalculatePath(lo,hi,all,path) && path.status==NavMeshPathStatus.PathComplete,
            "missing route around bell");
        Vector3 from=lo+Vector3.up*1.61f;
        bool hit=ShotTrace.Cast(new Ray(from,Vector3.forward),12.77f,out var contact);
        Check(open?!hit:hit && contact.collider.GetComponentInParent<BathyalWinch>()==winch,
            $"wrong fire lane collider={contact.collider?.name} at {contact.point:F3}");
        bool body=Physics.CapsuleCast(from-Vector3.up*.97f,from+Vector3.up*.13f,.32f,Vector3.forward,
            out var where,12.72f,RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore);
        Check(open?!body:body && where.collider.GetComponentInParent<BathyalWinch>()==winch,
            $"wrong body lane collider={where.collider?.name} at {where.point:F3}");
        Debug.Log($"BATHYAL_LANE open={open} path={path.corners.Length} nav={nav.position:F2} hit={contact.point:F3} capsule={where.point:F3}");
    }
    private IEnumerator Traverse(Vector3 start,Vector3 end,float heading,float limit)
    {
        Stand(start,heading);
        yield return new WaitForSeconds(.22f);
        float until=Time.time+limit;
        move=Vector2.up;
        var axis=Vector3.ProjectOnPlane(end-start,Vector3.up).normalized;
        while(Vector3.Dot(end-player.transform.position,axis)>0 && Time.time<until)yield return null;
        move=Vector2.zero;
        yield return new WaitForSeconds(.29f);
        Check((player.transform.position-end).magnitude<.52f && player.Grounded,
            $"traverse stalled at {player.transform.position:F3} target {end:F3}");
    }

    // Follow the authored flight in both directions. A walking character
    // should not repeatedly become airborne and trigger landing feedback.
    private IEnumerator Downhill()
    {
        stage="descent";
        int legs=0;
        foreach(float z in new[]{3.50f,2.926f,4.036f})
        foreach(bool sprint in new[]{false,true})
        {
            Stand(new Vector3(-16.616f,4.32f,z),90f);
            yield return new WaitForSeconds(.25f);
            float until=Time.time+3.5f;
            move=Vector2.up;
            action=sprint?OperatorAction.Sprint:0;
            float apex=0, air=0, free=0, dy=0, mean=0;
            int lands=0, inspects=0;
            while(player.transform.position.x < -10.133f && Time.time<until)
            {
                yield return null;
                var p=player.transform.position;
                if(p.x< -15.51f || p.x> -10.989f)continue;
                if(!player.Grounded)
                {
                    free+=Time.deltaTime;
                    air=Mathf.Max(air,free);
                }
                else if(free>.0001f){lands++;free=0;}
                float rampHeight=(-11f-p.x)*.96f;
                apex=Mathf.Max(apex,p.y-rampHeight);
                mean+=p.y-rampHeight;
                ++inspects;
                dy=Mathf.Min(dy,player.TravelVelocity.y);
            }
            action=0;
            move=Vector2.zero;
            yield return new WaitForSeconds(.37f);
            var foot=player.transform.position;
            Debug.Log($"BATHYAL_DESCENT sprint={sprint} z={z:F3} end={foot:F3} air={air:F3} gap={apex:F3} mean={mean/Mathf.Max(1,inspects):F3} vy={dy:F2} lands={lands}");
            Check(player.Grounded && foot.x> -10.24f && Mathf.Abs(foot.z-z)<.22f && foot.y<.17f && inspects>6,
                "descent blocked");
            Check(air<.0001f && apex<.226f && lands==0,"uncommanded flight on downhill grade");
            legs++;
        }
        Stand(new Vector3(-13.5f,2.63f,3.5f),90f);
        yield return new WaitForSeconds(.29f);
        Check(player.Grounded,"jump start");
        var start=player.transform.position;
        action=OperatorAction.Jump;
        yield return null;
        action=0;
        yield return new WaitForSeconds(.28f);
        var gain=player.transform.position.y-start.y;
        Check(!player.Grounded && gain>.91f,"cannot jump on slope");
        yield return new WaitForSeconds(.71f);
        Check(player.Grounded,"jump missed deck");
        Passed($"walks={legs} jump={gain:F3}");
    }
    private IEnumerator Exercise()
    {
        yield return null;
        yield return null;
        deck=FindAnyObjectByType<BathyalDeck>();
        winch=BathyalWinch.Instance;
        match=MissionDirector.Instance;
        player=PlayerController.Instance;
        Check(MissionSession.AtBathyal && MissionSession.Mode==ArenaMode.Sweep && deck && winch && player,
            "run -map bathyal -mode Sweep");
        player.ProbeInput=()=>new OperatorInput(move,Vector2.zero,action);
        player.SetProbeProtection(156f);
        for(int i=0;i<match.Encounter.ActorCount;i++)
        {
            var ai=match.Encounter.ActorAt(i);
            Check(ai.GetComponent<NavMeshMovementAgent>().IsUsingNavMesh,"patrol detached "+ai.name);
            actors.Add(ai);
            ai.gameObject.SetActive(false);
        }
        yield return new WaitForSeconds(.21f);
        stage="routes";
        Check(actors.Count==8,"patrol count");
        Connect();

        var downhill=Downhill();
        while(downhill.MoveNext())yield return downhill.Current;

        stage="landed";
        Check(!winch.Raised && !winch.Moving && winch.Cut && Sounding("Sounding") &&
            !Sounding("Capstan") && !Sounding("Updraft"),"bad initial condition");
        var scale=deck.Falls.localScale;
        var origin=deck.Bell.position;
        var shaft=deck.Truck.position;
        var head=deck.Falls.position;
        int axis=winch.CableAxis;
        float slack=head.y-shaft.y;
        float error=0;
        void Rig()
        {
            var shift=Vector3.up*winch.Height;
            error=Mathf.Max(error,Vector3.Distance(deck.Mechanism.position,origin+shift));
            error=Mathf.Max(error,Vector3.Distance(deck.Bell.position,origin+shift));
            error=Mathf.Max(error,Vector3.Distance(deck.Truck.position,shaft+shift));
            error=Mathf.Max(error,Vector3.Distance(deck.Falls.position,head));
            var expected=scale;
            expected[axis]*=(slack-winch.Height)/slack;
            error=Mathf.Max(error,Vector3.Distance(deck.Falls.localScale,expected)*slack/scale.magnitude);
            Check(error<.00005f,"drifting joint "+error);
        }
        Rig();
        Lane(false);
        Passed($"rope={slack:F3} axis={axis}");

        stage="raise";
        Panel(0);
        yield return new WaitForSeconds(.27f);
        float begin=Time.time;
        action=OperatorAction.Interact;
        yield return null;
        action=0;
        Check(winch.Moving && !winch.Status.CanUse && Sounding("Capstan"),"no lift from port");
        bool paused=false;
        float old=0;
        while(winch.Moving && Time.time-begin<3f)
        {
            Rig();
            Check(winch.Height>=old,"reversed upstroke");
            old=winch.Height;
            if(!paused && old>.65f)
            {
                float tide=winch.Phase;
                ProductMenuController.SetPaused(true);
                yield return null;
                yield return null;
                Check(old==winch.Height && winch.Phase==tide && AudioListener.pause && !winch.Operate(player),"pause moved bell");
                ProductMenuController.SetPaused(false);
                paused=true;
            }
            yield return null;
        }
        Rig();
        // A pause requested in a coroutine runs before LateUpdate but after
        // game time advances. Count the active steps that actually drove the
        // joints, excluding that frame and the frame observing the stop.
        float duration=winch.DriveSeconds;
        Check(paused && winch.Raised && !winch.Cut && winch.Height==deck.Height &&
            duration>=BathyalWinch.StrokeTime-.0001f && duration<BathyalWinch.StrokeTime+1.01f/rate,"bad stroke "+duration);
        Check(winch.Status.CanUse && !winch.Interlocked,"controls unavailable");
        Lane(true);
        Passed($"seconds={duration:F3} stroke={winch.Height:F3} error={error:G4} pause=True");

        stage="cross";
        var south=Centre-new Vector3(0,.253f,7.64f);
        var north=Centre+new Vector3(0,-.253f,7.33f);
        IEnumerator leg=Traverse(south,north,0,4.3f);
        bool inside=false;
        while(leg.MoveNext())
        {
            if((player.transform.position-Centre).sqrMagnitude<.44f)
            {
                Check(winch.Interlocked && !winch.Status.CanUse && !winch.Operate(player),"walk under bell");
                inside=true;
            }
            yield return leg.Current;
        }
        Check(inside && !winch.Interlocked,"stayed occupied");
        Passed($"walking={player.transform.position:F2}");

        stage="personnel";
        Stand(Centre,0);
        action=OperatorAction.Crouch|OperatorAction.ToggleView;
        yield return null;
        action=OperatorAction.Crouch;
        yield return new WaitForSeconds(.4f);
        Check(OperatorCamera.IsThirdPerson && player.IsCrouched && winch.Interlocked && !winch.Operate(player),
            "crouched operator not protected");
        action=0;
        Panel(1);
        yield return new WaitForSeconds(.5f);
        Check(!winch.Interlocked,"cannot clear");
        action=OperatorAction.Interact;
        yield return null;
        action=0;
        Check(winch.Cut && winch.Moving,"shoulder view failed to use starboard");
        yield return new WaitForSeconds(.47f);
        float partial=winch.Height;
        Stand(Centre,180);
        action=OperatorAction.ToggleView;
        yield return null;
        action=0;
        yield return null;
        Rig();
        Check(winch.Trips==1 && winch.Height>=partial && !winch.Cut,"safety trip without reversal");
        while(winch.Moving)yield return null;
        Check(winch.Interlocked && winch.Raised && !OperatorCamera.IsThirdPerson,"safety stop");
        Passed($"reversal={partial:F4} trips={winch.Trips} camera=True");

        stage="escort";
        Panel(0);
        var heavy=actors.Find(x=>x.name=="Ballast");
        var at=Heel(Centre,.38f,heavy.name)+Vector3.up*NavMeshMovementAgent.PivotHeight;
        heavy.transform.position=at;
        heavy.gameObject.SetActive(true);
        Physics.SyncTransforms();
        yield return null;
        yield return null;
        Check(heavy.GetComponent<NavMeshMovementAgent>().IsUsingNavMesh && winch.Interlocked,"AI not supported");
        action=OperatorAction.Interact;
        yield return null;
        action=0;
        Check(winch.Interlocked && winch.Raised && winch.Trips==1,"lowered on an enemy");
        heavy.gameObject.SetActive(false);
        yield return null;
        yield return null;
        Check(!winch.Interlocked,"cleared AI retained lock");
        Passed($"actor={heavy.name} at={at:F3}");

        stage="pods";
        foreach(var kind in new[]{PodMode.Arc,PodMode.Decoy})
        {
            var shot=new PodFlight(kind,Centre+Vector3.up*.42f,Vector3.down*2f);
            var unit=TacticalPod.Launch(player.Kit,shot,Quaternion.identity);
            // A beacon opens on first contact, earlier than the grenade fuse.
            float end=Time.time+.399f;
            while(unit && !unit.Deployed && Time.time<end)yield return null;
            yield return null;
            Check(unit && unit.Deployed && unit.Pulses==1,"first pulse missed "+kind);
            Check(winch.Interlocked && !winch.Operate(player),"lowered on "+kind);
            yield return new WaitForSeconds(TacticalPod.FieldInterval);
            Check(unit.Pulses==2 && winch.Interlocked,"second pulse or interlock "+kind);
            yield return new WaitForSeconds(TacticalPod.Lifetime(kind)+.08f);
            Check(!unit && !winch.Interlocked,"expired pod still blocked "+kind);
        }
        Passed("pods=2 expired=2");

        stage="K4";
        Stand(Centre-Vector3.forward*2f,0,9f);
        yield return new WaitForSeconds(.43f);
        action=OperatorAction.Deploy;
        yield return null;
        action=0;
        Check(player.Projector.Active,"K4 failed "+player.Projector.Rejection);
        Panel(1);
        yield return new WaitForSeconds(.34f);
        Check(player.Projector.Mount && winch.Interlocked && !winch.Operate(player),"K4 failed to block");
        yield return new WaitForSeconds(player.Projector.ActiveSeconds+.17f);
        Check(!player.Projector.Active && !winch.Interlocked,"K4 failed to clear");
        Passed("station=True expired=True");

        stage="land";
        GameSettings.Current.reducedMotion=true;
        var rest=deck.Rotors[1].rotation;
        var hold=winch.Phase;
        action=OperatorAction.Interact;
        yield return null;
        action=0;
        Check(winch.Moving && winch.Cut,"no downstroke");
        old=deck.Height;
        while(winch.Moving)
        {
            Rig();
            Check(winch.Height<=old,"reversed close");
            old=winch.Height;
            yield return null;
        }
        Check(!winch.Raised && winch.Cut && winch.Height==0 && winch.Phase==hold && deck.Rotors[1].rotation==rest,
            "reduced motion or landing");
        GameSettings.Current.reducedMotion=false;
        Rig();
        Lane(false);
        Passed($"reducedMotion=True error={error:G4}");

        stage="stair";
        leg=Traverse(new Vector3(-10.26f,0,3.5f),new Vector3(-16.34f,4.32f,3.5f),-90,3.45f);
        while(leg.MoveNext())yield return leg.Current;
        Passed($"west={player.transform.position:F3}");

        stage="ramp";
        leg=Traverse(new Vector3(17.518f,0,-6.75f),new Vector3(17.518f,3.5f,4.45f),0,4.2f);
        while(leg.MoveNext())yield return leg.Current;
        Passed($"east={player.transform.position:F3}");

        stage="culvert";
        var bend=deck.Culvert[2];
        var enter=deck.Culvert[0]-Quaternion.Euler(0,29.83f,0)*Vector3.forward*.58f;
        Stand(enter,29.83f);
        yield return new WaitForSeconds(.22f);
        move=Vector2.up;
        float until=Time.time+6.25f;
        while(player.transform.position.z<bend.z-.12f && Time.time<until)yield return null;
        Check(Vector3.Distance(bend,player.transform.position)<.42f,"snag at bend");
        move=new Vector2(-Mathf.Sin(29.83f*Mathf.Deg2Rad),Mathf.Cos(29.83f*Mathf.Deg2Rad));
        while(player.transform.position.z<19.22f && Time.time<until)yield return null;
        move=Vector2.zero;
        yield return new WaitForSeconds(.3f);
        Check(Mathf.Abs(player.transform.position.y)<.1f && player.transform.position.z>=19.2f && player.Grounded,
            "culvert return");
        Passed($"bend={bend:F2} end={player.transform.position:F3}");

        stage="stock";
        foreach(var spot in deck.Supplies)
        {
            var originFace=spot.position+spot.forward*1.63f;
            player.ResumeAt(originFace+Vector3.up*.05f,spot.eulerAngles.y+180f,13f,49f);
            yield return new WaitForSeconds(.32f);
            action=OperatorAction.Interact;
            yield return null;
            action=0;
            var locker=spot.GetComponent<SupplyLocker>();
            Check(locker.Spent && player.CurrentHealth==89f,"unreachable locker "+spot.name);
            yield return new WaitForSeconds(.91f);
            Check(locker.Complete,"locker did not open "+spot.name);
        }
        Passed("lockers=2");

        stage="rebake";
        var builder=RuntimeNavMeshBuilder.Instance;
        int sources=builder.SourceCount;
        builder.Rebuild();
        yield return new WaitForSeconds(.34f);
        Check(builder.LastBuildSucceeded && builder.SourceCount==sources,"nav rebuild");
        Lane(false);
        Panel(0);
        yield return new WaitForSeconds(.27f);
        action=OperatorAction.Interact;
        yield return null;
        action=0;
        yield return new WaitForSeconds(2.78f);
        Rig();
        Lane(true);
        Check(winch.Raised && !winch.Cut && winch.Trips==1,"bell after rebake");
        builder.Rebuild();
        yield return new WaitForSeconds(.34f);
        Check(builder.LastBuildSucceeded && builder.SourceCount==sources,"elevated nav rebuild");
        Lane(true);
        Passed($"sources={sources} rebuilds={builder.BuildCount} error={error:G4}");
    }
}
#endif
