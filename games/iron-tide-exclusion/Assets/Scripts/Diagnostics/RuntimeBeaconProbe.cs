#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// Static collision lane for sight, input and live impact comparisons.
// This runs in the built player. The predictor never sees future movement.
[DefaultExecutionOrder(205)]
internal sealed class RuntimeBeaconProbe : MonoBehaviour
{
    private static readonly Vector3 Deck=new Vector3(124f,2f,141f);
    private PlayerController player;
    private TacticalKit kit;
    private int noise,targets;
    private float largest;
    private OperatorAction buttons;
    private int errors,cases,previousRate;
    private int hz=60;
    private float previousStep;
    private string stage="boot";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-beaconprobe")>=0)
            new GameObject("Throw sight verification").AddComponent<RuntimeBeaconProbe>();
    }

    private void Observe(string message,string trace,LogType type)
    {
        if(type is LogType.Exception or LogType.Error or LogType.Assert)errors++;
    }
    private void OnDisable()
    {
        NoiseSystem.Emitted-=Heard;
        Application.logMessageReceived-=Observe;
        Time.captureDeltaTime=previousStep;
        Application.targetFrameRate=previousRate;
        if(player)player.ProbeInput=null;
    }

    private IEnumerator Start()
    {
        previousRate=Application.targetFrameRate;
        previousStep=Time.captureDeltaTime;
        NoiseSystem.Emitted+=Heard;
        Application.logMessageReceived+=Observe;
        Application.targetFrameRate=-1;
        string[] args=Environment.GetCommandLineArgs();
        int key=Array.IndexOf(args,"-beaconhz");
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
            if(!next){Finish(cases==12,"missing case");yield break;}
            yield return null;
        }
        Finish(false,"timeout, early end or runtime error");
    }

    private void Finish(bool pass,string reason)
    {
        if(player)player.ProbeInput=null;
        if(ProductMenuController.IsPaused)ProductMenuController.SetPaused(false);
        string summary=$"stage={stage} hz={hz} cases={cases} errors={errors} thrown={kit?.Thrown} "+
            $"compared={targets} maxGapMM={largest*1000:F4} noise={noise} time={Time.time:F2}";
        if(pass)Debug.Log("BEACON_PASS "+summary);
        else Debug.LogError("BEACON_FAIL "+summary+" "+reason);
        Application.Quit(pass?0:1);
    }
    private static void Require(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException(why);
    }
    private void Passed(string info)=>Debug.Log($"BEACON_CASE n={++cases} stage={stage} {info}");

    private void Heard(NoiseEvent ping)
    {
        if(ping.Source && ping.Source.TryGetComponent<TacticalPod>(out _))noise++;
    }

    private static GameObject Box(Vector3 at,Vector3 size)
    {
        var obj=new GameObject("Throw lane"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        obj.transform.position=Deck+at;
        obj.AddComponent<BoxCollider>().size=size;
        return obj;
    }

    private const OperatorAction Hold=OperatorAction.ThrowHeld;
    private const OperatorAction Draw=OperatorAction.Throw|Hold;

    private void CheckQuiet()
    {
        Require(kit.Primed && !kit.Committed && kit.Age==PodMotion.Hold,"draw timing");
        Require(kit.Full && kit.Thrown==0 && !FindAnyObjectByType<TacticalPod>() && noise==0,"sight side effects");
        Require(kit.TraceForProbe?.Count>1 && kit.Advice!=PodPrediction.Advice.Blocked,"missing sight");
    }

    private void CheckClear()
    {
        Require(!kit.Busy && !kit.Primed && kit.Advice==PodPrediction.Advice.Off,"still armed");
        Require(kit.Full && kit.Thrown==0 && noise==0 && kit.Selected==PodMode.Pulse,"cancel cost or cycle");
    }

    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit)yield return null;
        player=PlayerController.Instance;
        kit=player.Kit;
        var gun=player.Weapon;
        player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,buttons);
        player.SetProbeProtection(122f);
        foreach(var unit in PatrolFixtures.All())
        {
            unit.enabled=false;
            unit.GetComponent<NavMeshMovementAgent>().enabled=false;
        }
        var deck=Box(Vector3.down*.25f,new Vector3(62,.5f,62));
        var stop=Box(new Vector3(0,4.1f,4.1f),new Vector3(21,9,.18f));
        stop.SetActive(false);
        player.ReturnToFloor(Deck+Vector3.up*.015f,0,45);
        while(!player.Grounded || gun.Drawing)yield return null;
        int shots=gun.Shots;

        stage="hold";
        buttons=Draw;
        yield return null;
        buttons=Hold;
        while(!kit.Primed)yield return null;
        var initial=kit.TraceForProbe.End;
        buttons|=OperatorAction.Fire;
        for(int i=0;i<hz*2;i++)
        {
            CheckQuiet();
            Require(gun.Shots==shots && (kit.TraceForProbe.End.Position-initial.Position).sqrMagnitude<1e-6f,
                "slipped or fired during prolonged hold");
            yield return null;
        }
        Passed($"span=2s points={kit.TraceForProbe.Count} reserve={kit.Count} bounces={initial.Bounces}");

        stage="cancel";
        buttons=Hold|OperatorAction.CycleGear;
        yield return null;
        Require(kit.Stowing && !kit.Primed && kit.Advice==PodPrediction.Advice.Off,"no retraction");
        buttons=Hold;
        for(int i=0;i<hz/2;i++)yield return null;
        CheckClear();
        buttons=0;
        yield return null;
        Passed("redraw=0 reserve=2");

        stage="menu";
        buttons=Draw;
        yield return null;
        buttons=Hold;
        while(!kit.Primed)yield return null;
        ProductMenuController.SetPaused(true);
        for(int i=0;i<3;i++)yield return null;
        Require(ProductMenuController.IsPaused,"pause rejected");
        CheckClear();
        buttons=0;
        ProductMenuController.SetPaused(false);
        for(int i=0;i<hz/2;i++)yield return null;
        CheckClear();
        Passed("visible=0 free=1");

        stage="focus";
        foreach(bool prime in new[]{false,true})
        {
            buttons=Draw;
            yield return null;
            buttons=Hold;
            if(prime)while(!kit.Primed)yield return null;
            kit.OnApplicationFocus(false);
            CheckClear();
            buttons=0;
            kit.OnApplicationFocus(true);
            for(int i=0;i<hz/2;i++)yield return null;
            CheckClear();
        }
        Passed("draw=clear ready=clear");

        stage="camera";
        buttons=Draw;
        yield return null;
        buttons=Hold;
        while(!kit.Primed)yield return null;
        foreach(var action in new[]{OperatorAction.ToggleView,OperatorAction.SwapShoulder,OperatorAction.ToggleView})
        {
            buttons=Hold|action;
            yield return null;
            buttons=Hold;
            for(int i=0;i<hz/2;i++)yield return null;
            CheckQuiet();
            Require(OperatorCamera.IsThirdPerson==OperatorCamera.Requested,"view unavailable");
            var prop=gun.Gestures.Prop;
            Require(prop && prop.gameObject.activeInHierarchy && prop.name.StartsWith("FoundryPulsePod",StringComparison.Ordinal),
                "missing glove model");
            Require(prop.gameObject.layer==(OperatorCamera.IsThirdPerson?OperatorBody.Layer:PrismRig.Layer),"wrong render layer");
        }
        Require(!OperatorCamera.IsThirdPerson && OperatorCamera.LeftShoulder,"not back to lens");
        Passed("lens=1 right=1 left=1");

        stage="danger";
        player.ReturnToFloor(Deck+Vector3.up*.01f,0,86);
        for(int i=0;i<hz/2;i++)yield return null;
        CheckQuiet();
        Require(kit.Advice==PodPrediction.Advice.Close,"no short fuse warning");
        Passed($"self=1 metres={kit.ThrowDistance:F3}");
        buttons=Hold|OperatorAction.CycleGear;
        yield return null;
        buttons=0;
        while(kit.Busy)yield return null;
        CheckClear();

        // Two bounce paths, a floor contact, a wall attachment and an
        // airborne timeout. All use the player's actual release and ray.
        for(int attempt=0;attempt<5;attempt++)
        {
            stage=new[]{"bounce","bank","floor","wall","fuse"}[attempt];
            bool wall=attempt==1 || attempt==3;
            float pitch=new[]{45f,8f,13f,7f,-65f}[attempt];
            stop.SetActive(wall);
            var mode=attempt<2?PodMode.Pulse:attempt==2?PodMode.Arc:PodMode.Decoy;
            player.ReturnToFloor(Deck+Vector3.up*.01f,0,pitch);
            while(kit.Selected!=mode)
            {
                buttons=OperatorAction.CycleGear;
                yield return null;
                buttons=0;
                yield return null;
            }
            if(attempt==4)kit.Refill();
            for(int i=0;i<hz/2;i++)yield return null;
            int reserve=kit.Count;
            int before=noise;
            buttons=Draw;
            yield return null;
            buttons=Hold;
            while(!kit.Primed)yield return null;
            for(int i=0;i<hz/3;i++)yield return null;
            var forecast=kit.TraceForProbe.End;
            var prop=gun.Gestures.Prop;
            Require(prop && prop.name.StartsWith(TacticalSignals.Model(mode),StringComparison.Ordinal),"wrong prop");
            Require(kit.Count==reserve && reserve>0 && noise==before && kit.Thrown==attempt,"prediction spent stock or emitted noise");
            buttons=0;
            while(kit.Thrown==attempt)yield return null;
            var pod=FindAnyObjectByType<TacticalPod>();
            Require(pod && pod.Mode==mode && kit.Count==reserve-1 && kit.Advice==PodPrediction.Advice.Off,"release failed");
            float drift=Vector3.Distance(forecast.Launch,pod.Flight.Launch);
            Require(drift<.0005f,"unstable launch "+drift);
            while(!pod.Deployed)yield return null;
            float gap=Vector3.Distance(forecast.Position,pod.transform.position);
            var actual=pod.Flight;
            largest=Mathf.Max(largest,gap);
            Require(gap<.0005f && pod.Bounces==forecast.Bounces && actual.Ticks==forecast.Ticks,
                $"landing drift={gap} turns={pod.Bounces}/{forecast.Bounces} ticks={actual.Ticks}/{forecast.Ticks}");
            Require(attempt<2?pod.Bounces>0:pod.Bounces==0,"wrong rebound");
            Require(attempt==4?!actual.LastHit.collider:actual.LastHit.collider==(wall&&attempt==3?stop:deck).GetComponent<Collider>(),
                "wrong contact surface");
            targets++;
            int count=0;
            while(pod)
            {
                count=pod.Pulses;
                Require(pod.transform.position==actual.Position && kit.Thrown==attempt+1,"field drift");
                yield return null;
            }
            Require(count==TacticalPod.Limit(mode),"pulse count "+count);
            Passed($"mode={mode} pulses={count} ticks={actual.Ticks} bounces={actual.Bounces} gapMM={gap*1000:F5} p={actual.Position-Deck}");
            while(kit.Busy)yield return null;
        }

        Require(AudioFeedback.Instance && AudioFeedback.Instance.BeaconVoices,"missing positional device cues");
        stage="rotor";
        buttons=OperatorAction.CycleGear;
        yield return null;
        Require(kit.Selected==PodMode.Rotor,"ring selection");
        player.ReturnToFloor(Deck+Vector3.up*.01f,0,1f);
        buttons=Draw;
        yield return null;
        buttons=Hold;
        for(int i=0;i<hz/2;i++)yield return null;
        Require(!kit.Primed && kit.Advice==PodPrediction.Advice.Off && kit.Thrown==6 && kit.RotorFlying,"rotor changed");
        buttons=Draw;
        yield return null;
        Require(kit.RotorReturning,"recall failed");
        Passed($"flying={kit.RotorFlying} return={kit.RotorReturning}");
    }
}
#endif
