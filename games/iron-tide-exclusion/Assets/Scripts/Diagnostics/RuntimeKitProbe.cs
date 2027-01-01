#if TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// An isolated physics lane. The operator, camera, input, equipment, ammo,
// pause and health are the deployment's real instances. Disabled sentries
// provide fixed damage targets. Arc and hearing use running AI instead.
[DefaultExecutionOrder(200)]
public sealed class RuntimeKitProbe : MonoBehaviour
{
    private static readonly Vector3 Deck=new Vector3(115f,0f,120f);
    private GameObject fixtures;
    private PlayerController player;
    private TacticalKit kit;
    private WeaponSystem gun;
    private OperatorAction buttons;
    private int errors,cases,signals;
    private bool done;
    private EnemyAI charging;
    private bool interrupted;
    private float deadline,previousStep,previousScale;
    private const int ExpectedCases=12;
    private Vector3 lure;
    private string stage="boot";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-kitprobe")>=0)
            new GameObject("Equipment verification").AddComponent<RuntimeKitProbe>();
    }

    private void OnEnable()
    {
        Application.logMessageReceived+=Observe;
        NoiseSystem.Emitted+=Heard;
    }
    private void OnDisable()
    {
        Application.logMessageReceived-=Observe;
        NoiseSystem.Emitted-=Heard;
    }
    private void Observe(string message,string trace,LogType type)
    {
        if(type is LogType.Error or LogType.Exception or LogType.Assert)++errors;
    }
    private void Heard(NoiseEvent noise)
    {
        if(!noise.Source || !noise.Source.TryGetComponent<TacticalPod>(out var source))return;
        // Emit is synchronous. The field first makes sound, then applies
        // its effect, so this captures the gun immediately before the hit.
        if(source.Mode==PodMode.Arc && charging && charging.IsWindingUp)interrupted=true;
        if(source.EmittingDecoy)
        {
            ++signals;
            lure=noise.Position;
        }
    }
    private IEnumerator Start()
    {
        previousStep=Time.captureDeltaTime;
        previousScale=Time.timeScale;
        deadline=Time.realtimeSinceStartup+50f;
        var run=Exercise();
        while(!done)
        {
            bool more;
            try { more=run.MoveNext(); }
            catch(Exception error) { Finish(false,error.ToString()); yield break; }
            if(!more || errors!=0 || Time.realtimeSinceStartup>deadline || MissionDirector.IsGameOver)
            {
                Finish(!more && cases==ExpectedCases && errors==0 && !MissionDirector.IsGameOver &&
                    Time.realtimeSinceStartup<=deadline,"runtime error, early exit or timeout");
                yield break;
            }
            yield return null;
        }
    }
    private void Finish(bool pass,string reason)
    {
        done=true;
        if(player)player.ProbeInput=null;
        if(ProductMenuController.IsPaused)ProductMenuController.SetPaused(false);
        Time.captureDeltaTime=previousStep;
        Time.timeScale=previousScale;
        if(!pass && gun)reason+=$" slot={gun.CurrentSlot} draw={gun.Drawing} charge={gun.Charging} coil={gun.CoilPower:F4} ammo={gun.MagazineAmmo} shots={gun.Shots} keys={buttons}";
        string status=$"stage={stage} cases={cases} errors={errors} elapsed={Time.time:F2} hp={player?.CurrentHealth:F1} throws={kit?.Thrown} hits={kit?.Strikes} arc={kit?.Suppressions} decoy={signals}";
        if(pass)Debug.Log("KITPROBE_PASS "+status);
        else Debug.LogError($"KITPROBE_FAIL {status} {reason}");
        Application.Quit(pass?0:1);
    }
    private static void Require(bool condition,string reason)
    {
        if(!condition)throw new InvalidOperationException(reason);
    }
    private void Passed(string report)
    {
        ++cases;
        Debug.Log($"KITPROBE_CASE stage={stage} {report}");
    }
    private void Prepare(string next,float pitch)
    {
        stage=next;
        if(fixtures)fixtures.SetActive(false);
        fixtures=new GameObject("Fixtures "+stage);
        fixtures.transform.SetParent(transform,false);
        player.ReturnToFloor(Deck+Vector3.up*.025f,0f,pitch);
    }
    private GameObject Wall(Vector3 point,Vector3 size)
    {
        var block=new GameObject("Fixture wall"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        block.transform.SetParent(fixtures?fixtures.transform:transform,false);
        block.transform.position=Deck+point;
        block.AddComponent<BoxCollider>().size=size;
        return block;
    }
    private EnemyAI Unit(float x,float z,bool live=false,bool scout=false,bool extra=false)
    {
        var body=new GameObject($"EquipmentFixture_{stage}_{x}_{z}");
        body.transform.SetParent(fixtures.transform,false);
        body.transform.position=Deck+new Vector3(x,NavMeshMovementAgent.PivotHeight,z);
        var capsule=body.AddComponent<CapsuleCollider>();
        capsule.height=scout?1.48f:2.02f;
        capsule.radius=scout?.36f:.48f;
        capsule.center=Vector3.up*(scout?.16f:-.04f);
        if(extra)
        {
            var plate=new GameObject("Additional armor");
            plate.transform.SetParent(body.transform,false);
            plate.transform.localPosition=new Vector3(0f,.37f,-.12f);
            plate.AddComponent<SphereCollider>().radius=.43f;
        }
        body.AddComponent<SteeringMovementAgent>();
        var enemy=body.AddComponent<EnemyAI>();
        var type=scout?EnemyType.Scout:EnemyType.Guardian;
        enemy.Initialize(type,player,Array.Empty<Vector3>(),scout || live?
            SentinelTuning.For(type):SentinelTuning.EliteGuardian());
        enemy.enabled=live;
        return enemy;
    }
    private TacticalPod Released(PodMode mode)
    {
        var pod=FindAnyObjectByType<TacticalPod>();
        Require(pod && pod.Mode==mode && !pod.Deployed,"missing or wrong release");
        return pod;
    }

    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit)yield return null;
        player=PlayerController.Instance;
        gun=player.Weapon;
        kit=player.Kit;
        player.ProbeInput=()=>new OperatorInput(Vector2.zero,Vector2.zero,buttons);
        Wall(new Vector3(0,-.15f,0),new Vector3(50,.3f,50));
        Prepare("knife-cover",8f);
        var front=Unit(0f,1.25f,scout:true);
        var rear=Unit(0f,2.05f,scout:true);
        var cover=Wall(new Vector3(0f,1.4f,.68f),new Vector3(3f,2.8f,.04f));
        Physics.SyncTransforms();
        while(player.ProtectionSeconds>0f || gun.Drawing || !player.Grounded)yield return null;
        Require(kit.Full && kit.Count==2 && kit.Refill()==0 && kit.Selected==PodMode.Pulse,"wrong initial loadout");
        int shots=gun.Shots;
        buttons=OperatorAction.Knife|OperatorAction.Fire;
        yield return null;
        buttons=0;
        Require(kit.Busy && kit.Action==TacticalAction.Knife && kit.Slashes==0,"strike has no windup");
        while(kit.Busy)yield return null;
        Require(kit.Slashes==1 && kit.Strikes==0 && front.CurrentHealth==front.MaxHealth && gun.Shots==shots,
            "blade crossed cover or firearm also fired");
        Passed($"slashes={kit.Slashes} shots={gun.Shots-shots} blockedHp={front.CurrentHealth}");

        stage="knife-contact";
        cover.SetActive(false);
        buttons=OperatorAction.Knife;
        yield return null;
        while(kit.Busy)yield return null;
        for(int i=0;i<4;i++)yield return null;
        buttons=0;
        Require(front.State==EnemyState.Dead && rear.CurrentHealth==rear.MaxHealth && kit.Strikes==1 &&
            kit.Eliminations==1 && kit.Slashes==2 && !kit.Busy && kit.LastKillTime==kit.LastHitTime,"held blade duplicated or missed");
        Passed($"hits={kit.Strikes} deaths={kit.Eliminations} rearHp={rear.CurrentHealth}");

        Prepare("pulse-cover",45f);
        var exposed=Unit(-1.1f,6.2f,scout:true);
        var plated=Unit(1.15f,6.2f,extra:true);
        var blocked=Unit(2.6f,6.2f);
        Wall(new Vector3(1.9f,1.5f,6.2f),new Vector3(.05f,3f,8f));
        yield return null;
        buttons=OperatorAction.Throw;
        yield return null;
        Require(kit.Busy && kit.Count==2 && kit.Thrown==0,"stock changed during windup");
        ProductMenuController.SetPaused(true);
        float age=kit.Age;
        for(int i=0;i<6;i++)yield return null;
        Require(ProductMenuController.IsPaused && kit.Count==2 && kit.Thrown==0 && kit.Age==age,"pause at windup");
        ProductMenuController.SetPaused(false);
        while(kit.Thrown==0)yield return null;
        var pulse=Released(PodMode.Pulse);
        Require(kit.Count==1 && kit.Thrown==1,"wrong release cost");
        kit.Initialize(player,gun);
        ProductMenuController.SetPaused(true);
        Vector3 frozen=pulse.transform.position;
        for(int i=0;i<6;i++)yield return null;
        Require(kit.Count==1 && !pulse.Deployed && pulse.transform.position==frozen,"pause moved pod or restored stock");
        ProductMenuController.SetPaused(false);
        while(!pulse.Deployed)yield return null;
        buttons=0;
        float expected=TacticalImpact.PulseDamage(Vector3.Distance(pulse.transform.position,plated.GetComponent<CapsuleCollider>().bounds.center));
        string impact=$"point={pulse.transform.position-Deck} bounces={pulse.Bounces} scout={exposed.CurrentHealth:F2} armor={plated.CurrentHealth:F2} behind={blocked.CurrentHealth:F2}";
        Require(pulse.Bounces>0 && kit.Thrown==1 && kit.Strikes==3 && kit.Eliminations==2 &&
            exposed.State==EnemyState.Dead && Mathf.Abs(plated.CurrentHealth-(plated.MaxHealth-expected))<.01f &&
            blocked.CurrentHealth==blocked.MaxHealth,"splash, bounce, duplicate or cover "+impact);
        Passed(impact+" pause=windup+flight");
        while(pulse)yield return null;

        Prepare("self",85f);
        float hp=player.CurrentHealth;
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.Thrown<2)yield return null;
        pulse=Released(PodMode.Pulse);
        while(pulse)yield return null;
        float emptyAt=Time.time;
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        Require(player.CurrentHealth<hp && player.CurrentHealth>=hp-35.01f && kit.Count==0 && kit.Thrown==2 &&
            !kit.Busy && kit.LastEmptyTime>=emptyAt,"self damage or empty stock bypass");
        Passed($"damage={hp-player.CurrentHealth:F2} left={kit.Count}");

        Prepare("arc",12f);
        var live=Unit(1.3f,4.5f,live:true);
        charging=live;
        live.transform.forward=(Deck+Vector3.up*NavMeshMovementAgent.PivotHeight-live.transform.position).normalized;
        var model=Instantiate(Resources.Load<GameObject>("Station/SentryGuardian"),live.transform,false);
        model.name="GuardianVisual";
        model.transform.localPosition=Vector3.zero;
        var pose=live.gameObject.AddComponent<SentinelPose>();
        pose.Bind(live,model.transform);
        live.gameObject.AddComponent<SentinelSignals>().Bind(live,pose);
        var shielded=Unit(1.3f,6.4f,live:true);
        Wall(new Vector3(0f,1.5f,5.6f),new Vector3(9f,3f,.08f));
        buttons=OperatorAction.CycleGear;
        yield return null;
        Require(kit.Selected==PodMode.Arc && kit.Count==1,"arc selection");
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.Thrown<3)yield return null;
        var field=Released(PodMode.Arc);
        while(!field.Deployed)yield return null;
        Vector3 stopped=live.transform.position;
        Vector3 fieldAt=field.transform.position;
        Require(live.ArcSuppressed && !shielded.ArcSuppressed && kit.Suppressions==1,"first field pulse "+(fieldAt-Deck));
        while(field)
        {
            Require(!shielded.ArcSuppressed && field.transform.position==fieldAt,"field moved or crossed barrier");
            if(live.ArcSuppressed)
                Require(!live.IsWindingUp && (live.transform.position-stopped).sqrMagnitude<.0001f,"suppression allowed a shot or step");
            else stopped=live.transform.position;
            yield return null;
        }
        while(live.ArcSuppressed)yield return null;
        Require(kit.Suppressions==TacticalPod.ArcPulses && live.CurrentHealth==live.MaxHealth &&
            shielded.CurrentHealth==shielded.MaxHealth && interrupted && live.PlayerImpactsForProbe==0,
            $"field missed an open firing lane warnings={live.WarningSequenceForProbe} interrupted={interrupted} impacts={live.PlayerImpactsForProbe}");
        int warnings=live.WarningSequenceForProbe;
        float resumeBy=Time.time+2.3f;
        while(!live.IsWindingUp && Time.time<resumeBy)yield return null;
        Require(live.IsWindingUp && live.WarningSequenceForProbe>warnings && live.PlayerImpactsForProbe==0,
            "field expiry did not require a fresh warning");
        Passed($"point={fieldAt-Deck} pulses={kit.Suppressions} interrupted={interrupted} shielded=0 hp={live.CurrentHealth} newWarning={live.WarningSequenceForProbe}");
        charging=null;

        Prepare("decoy",12f);
        var listener=Unit(-2f,2.7f,live:true);
        var distant=Unit(22f,2.7f,live:true);
        buttons=OperatorAction.CycleGear;
        yield return null;
        Require(kit.Selected==PodMode.Decoy && kit.Count==1,"decoy selection");
        buttons=OperatorAction.Throw;
        yield return null;
        buttons=0;
        while(kit.Thrown<4)yield return null;
        var beacon=Released(PodMode.Decoy);
        while(!beacon.Deployed)yield return null;
        Require(signals==1 && listener.NoiseAcceptedForProbe>0 && !listener.HasLineOfSight &&
            !listener.IsPulseRevealed && listener.State==EnemyState.Investigate &&
            (lure-beacon.transform.position).sqrMagnitude<.001f,"no range-limited sound investigation");
        float distance=Vector3.Distance(lure,listener.transform.position);
        while(beacon)yield return null;
        float approach=distance-Vector3.Distance(lure,listener.transform.position);
        Require(approach>.5f && signals==TacticalPod.DecoyPulses && kit.Lures==signals && distant.NoiseAcceptedForProbe==0 &&
            listener.CurrentHealth==listener.MaxHealth && !listener.IsPulseRevealed && kit.Refill()==4 && kit.Refill()==0 && kit.Full,
            $"lure, distance or refill failed travel={approach:F2} heard={listener.NoiseAcceptedForProbe} far={distant.NoiseAcceptedForProbe}");
        Passed($"signals={signals} approach={approach:F2} heard={listener.NoiseAcceptedForProbe} outside=0 refill=4");

        Prepare("magnetic",2f);
        var first=Unit(0f,4f,extra:true);
        var second=Unit(0f,7f,extra:true);
        var third=Unit(0f,10f);
        Wall(new Vector3(0f,1.5f,8.5f),new Vector3(5f,3f,.05f));
        yield return null;
        Require(gun.SlotCount>=3,"M6 missing");
        while(!gun.IsMagnetic)
        {
            buttons=OperatorAction.ChangeWeapon;
            yield return null;
            buttons=0;
            while(gun.Drawing)yield return null;
        }
        int ammo=gun.MagazineAmmo;
        buttons=OperatorAction.Fire;
        while(!gun.Charging)yield return null;
        // A stationary simulation must preserve a real, nonzero windup.
        float frozenCharge=gun.ChargeProgress;
        Time.timeScale=0f;
        for(int i=0;i<5;i++)yield return null;
        Require(frozenCharge>0 && gun.Charging && frozenCharge==gun.ChargeProgress &&
            gun.MagazineAmmo==ammo && gun.Shots==shots,"M6 changed while time was stopped");
        Time.timeScale=1f;
        // PlayerController clears Frame during zero-time ticks. Resume one
        // held tick so the menu interrupts a live trigger, not that blank frame.
        yield return null;
        Require(player.Frame.Has(OperatorAction.Fire) && gun.Charging && gun.ChargeProgress>frozenCharge,
            "stopped windup did not resume");

        // Opening Pause intentionally disarms the trigger. A held input after
        // resume cannot count as a fresh press, even via the raw QA input.
        ProductMenuController.SetPaused(true);
        float progress=gun.ChargeProgress;
        Require(ProductMenuController.IsPaused && progress==0 && !gun.Charging && gun.CoilPower==0,
            "pause retained charge");
        for(int i=0;i<5;i++)yield return null;
        Require(progress==gun.ChargeProgress && gun.MagazineAmmo==ammo,"M6 changed on pause");
        ProductMenuController.SetPaused(false);
        float suppressUntil=Time.time+M6Charge.Seconds+.12f;
        while(Time.time<suppressUntil)
        {
            yield return null;
            Require(!gun.Charging && gun.CoilPower==0 && gun.Shots==shots && gun.MagazineAmmo==ammo,
                "held input rearmed after pause");
        }
        buttons=0;
        yield return null;
        Require(gun.Shots==shots && gun.MagazineAmmo==ammo,"cancelled charge fired on release");
        buttons=OperatorAction.Fire;
        yield return null;
        Require(gun.Charging && gun.ChargeProgress>0,"fresh M6 trigger did not arm");
        while(gun.Shots==shots)yield return null;
        float heldUntil=Time.time+M6Charge.Seconds+1.2f;
        while(Time.time<heldUntil)yield return null;
        buttons=0;
        string lane=$"shots={gun.Shots-shots} ammo={ammo-gun.MagazineAmmo} first={first.CurrentHealth:F2} second={second.CurrentHealth:F2} third={third.CurrentHealth:F2}";
        Require(gun.Shots==shots+1 && gun.MagazineAmmo==ammo-1 && first.State==EnemyState.Dead &&
            Mathf.Abs(second.CurrentHealth-(second.MaxHealth-M6Discharge.Damage(1f,1)))<.01f &&
            third.CurrentHealth==third.MaxHealth,"beam penetration stopped incorrectly "+lane);
        Passed(lane);

        // Keep all seven previous cases on the original clock. The following
        // single-frame presses need a known input interval on every machine.
        Time.captureDeltaTime=1f/60f;
        var handling=MagneticHandling();
        while(handling.MoveNext())yield return null;
    }

    private IEnumerator MagneticHandling()
    {
        int before=gun.Shots,ammo=gun.MagazineAmmo,hitCount=gun.Hits;
        Require(ammo==4 && gun.MagazineSize==5 && !OperatorCamera.Requested,"unexpected M6 loadout");
        Prepare("magnetic-cancel",0f);
        var blocked=Unit(0,4);
        // A 0.39 m front face drives the 0.839 m resting muzzle to 97% fold.
        Wall(new Vector3(0,1.5f,.41f),new Vector3(3,3,.04f));
        Physics.SyncTransforms();

        // Three identical one-frame taps at full retention. Interrupt the
        // first at the menu and the second with a switch. Allow only the last.
        for(int attempt=0;attempt<3;attempt++)
        {
            if(attempt==2)
            {
                Passed("pendingPause=True pendingSwitch=True drawTapIgnored=True");
                stage="magnetic-wall";
            }
            float stop=Time.time+1f;
            while(gun.Rig.Fold<.93f && Time.time<stop)yield return null;
            Require(gun.Rig.Fold>=.93f && gun.IsMagnetic && !gun.Drawing,"M6 did not fold at wall");
            buttons=OperatorAction.Fire;
            yield return null;
            float stored=gun.ChargeProgress;
            Require(gun.Charging && Mathf.Abs(stored-Time.deltaTime/M6Charge.Seconds)<.00001f,
                "tap accumulated the wrong amount");
            buttons=0;
            yield return null;
            float released=Time.time;
            Require(!gun.Charging && gun.CoilPower==stored && gun.Shots==before &&
                gun.MagazineAmmo==ammo && gun.Rig.Fold>.046f,"released M6 fired before pointing");
            if(attempt==0)
            {
                ProductMenuController.SetPaused(true);
                Require(ProductMenuController.IsPaused && gun.CoilPower==0,"paused tap remained queued");
                yield return null;
                ProductMenuController.SetPaused(false);
                for(int i=0;i<12;i++)yield return null;
            }
            else if(attempt==1)
            {
                buttons=OperatorAction.Primary;
                yield return null;
                buttons=0;
                Require(gun.Drawing && gun.CurrentSlot==0 && gun.LoweringWeapon,"switch failed during lift");
                while(gun.Drawing)yield return null;
                buttons=OperatorAction.Magnetic;
                yield return null;
                Require(gun.Drawing && gun.IsMagnetic,"M6 draw failed");
                buttons=OperatorAction.Fire;
                yield return null;
                buttons=0;
                while(gun.Drawing)yield return null;
                for(int i=0;i<8;i++)yield return null;
            }
            else
            {
                while(gun.Shots==before && Time.time-released<.063f)
                {
                    Require(gun.CoilPower==stored && !gun.Charging,"queued tap gained charge");
                    yield return null;
                }
                float delay=Time.time-released;
                Require(gun.Shots==before+1 && gun.MagazineAmmo==ammo-1 && gun.CoilPower==0 &&
                    gun.Rig.Fold<.046f && delay<=.0625f && gun.Hits==hitCount &&
                    blocked.CurrentHealth==blocked.MaxHealth,"tap delayed, fired folded, or crossed cover");
                Passed($"power={stored:F5} delayMs={delay*1000:F2} fold={gun.Rig.Fold:F4} cover=True");
                break;
            }
            Require(gun.Shots==before && gun.CoilPower==0 && !gun.Charging && gun.MagazineAmmo==ammo &&
                blocked.CurrentHealth==blocked.MaxHealth,"interrupted tap fired");
        }

        buttons=OperatorAction.ToggleView;
        yield return null;
        buttons=0;
        yield return null;
        Require(OperatorCamera.IsThirdPerson && !OperatorCamera.LeftShoulder,"no initial right shoulder");
        foreach(bool left in new[]{true,false})
        {
            Prepare(left?"magnetic-left":"magnetic-right",0f);
            Physics.SyncTransforms();
            buttons=OperatorAction.Aim;
            for(int i=0;i<45;i++)yield return null;
            Require(gun.Aiming && gun.Rig.AimAmount>.99f && OperatorCamera.IsThirdPerson,"ADS failed");
            var eye=player.PlayerCamera.transform;
            var lens=OperatorCamera.Display(player).transform;
            var target=Unit(0f,6f);
            target.transform.position=lens.position+lens.forward*8f;
            Physics.SyncTransforms();
            before=gun.Shots;
            hitCount=gun.Hits;
            ammo=gun.MagazineAmmo;
            buttons=OperatorAction.Fire|OperatorAction.Aim;
            for(int i=0;i<5;i++)yield return null;
            float initial=gun.ChargeProgress;
            buttons|=OperatorAction.SwapShoulder;
            yield return null;
            buttons=OperatorAction.Fire|OperatorAction.Aim;
            for(int i=0;i<16;i++)yield return null;
            float power=gun.ChargeProgress;
            float side=Vector3.Dot(lens.position-eye.position,player.transform.right);
            Require(OperatorCamera.IsThirdPerson && OperatorCamera.LeftShoulder==left &&
                (left?-side:side)>.45f && OperatorCamera.Socket(gun.Rig.Muzzle)!=gun.Rig.Muzzle &&
                initial>0 && power>initial && gun.Charging && gun.Aiming && gun.Shots==before,
                "switch interrupted charge or lost the shoulder muzzle");
            var sight=OperatorCamera.SightRay(player,gun.Profile.reach);
            Require(ShotTrace.Cast(sight,gun.Profile.reach,out var hit) &&
                hit.collider.GetComponentInParent<EnemyAI>()==target,"ADS lost target during shoulder switch");
            buttons=OperatorAction.Aim;
            yield return null;
            float damage=target.MaxHealth-target.CurrentHealth;
            Require(gun.Shots==before+1 && gun.Hits==hitCount+1 && gun.MagazineAmmo==ammo-1 &&
                !gun.Charging && gun.CoilPower==0 && Mathf.Abs(damage-M6Discharge.Damage(power,0))<.01f,
                "shoulder discharge missed or used wrong charge");
            Passed($"side={side:F3} power={power:F4} damage={damage:F2} ammo={gun.MagazineAmmo}");
        }

        buttons=OperatorAction.ToggleView;
        yield return null;
        buttons=0;
        yield return null;
        Prepare("magnetic-last",0f);
        Physics.SyncTransforms();
        Require(!OperatorCamera.IsThirdPerson && gun.MagazineAmmo==1 && gun.ReserveAmmo>=gun.MagazineSize,
            "unexpected final M6 round");
        before=gun.Shots;
        int reserve=gun.ReserveAmmo;
        buttons=OperatorAction.Fire;
        while(Time.time<gun.LastFireTime+gun.Profile.interval)
        {
            Require(!gun.Charging && gun.Shots==before,"M6 bypassed cooldown");
            yield return null;
        }
        Require(gun.Charging,"held fire missed first ready frame");
        while(gun.Shots==before)yield return null;
        Require(gun.Shots==before+1 && gun.MagazineAmmo==0 && !gun.Charging,"last round failed");
        float fired=gun.LastFireTime;
        while(!gun.Reloading)yield return null;
        Require(Time.time>=fired+gun.Profile.interval && gun.MagazineAmmo==0,"early reload");
        while(gun.Reloading)yield return null;
        float until=Time.time+M6Charge.Seconds+.2f;
        while(Time.time<until)
        {
            Require(!gun.Charging && gun.CoilPower==0 && gun.Shots==before+1 &&
                gun.MagazineAmmo==gun.MagazineSize && gun.ReserveAmmo==reserve-gun.MagazineSize,
                "held last round rearmed through reload");
            yield return null;
        }
        buttons=0;
        yield return null;
        Require(gun.Shots==before+1 && gun.Rig.AmmoDisplay==gun.MagazineSize,"reload count or release");
        var fresh=Unit(0,4);
        Physics.SyncTransforms();
        buttons=OperatorAction.Fire;
        yield return null;
        float tap=gun.ChargeProgress;
        buttons=0;
        yield return null;
        Require(tap>0 && gun.Shots==before+2 && gun.MagazineAmmo==gun.MagazineSize-1 &&
            Mathf.Abs(fresh.MaxHealth-fresh.CurrentHealth-M6Discharge.Damage(tap,0))<.01f,
            "fresh trigger after refill failed");
        Passed($"auto=1 rearmedOnRelease=True reserve={gun.ReserveAmmo} fresh={tap:F5}");
    }
}
#endif
