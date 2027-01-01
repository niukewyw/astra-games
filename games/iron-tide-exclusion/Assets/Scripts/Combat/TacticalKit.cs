using UnityEngine;

public enum TacticalAction { None, Knife, Throw, Guard }
public enum PodMode { Pulse, Arc, Decoy, Rotor=3 }

// One loadout per deployment. Switching weapons, pausing and hiding the
// hands never create stock. A charge is spent only on a successful release.
[DisallowMultipleComponent]
public sealed class TacticalKit : MonoBehaviour
{
    public const float KnifeStrike=.16f, KnifeDuration=.52f, PodRelease=.32f, PodDuration=.78f;
    public const float KnifeReach=1.85f, KnifeDamage=72f;
    public const float PulseRadius=4.8f, ArcRadius=4.25f;
    public const float RotorReach=17f, RotorCooldown=5f;
    public TacticalAction Action { get; private set; }
    public PodMode Selected { get; private set; }
    public int Stock(PodMode mode) => (uint)mode<stock.Length ? stock[(int)mode] : 0;
    public static int Limit(PodMode mode) => mode==PodMode.Pulse ? 2 : (uint)mode<=(uint)PodMode.Rotor ? 1 : 0;
    public int Count => Stock(Selected);
    public int Capacity => Limit(Selected);
    public bool Full => stock[0]==Limit(PodMode.Pulse) && stock[1]==Limit(PodMode.Arc) &&
        stock[2]==Limit(PodMode.Decoy) && stock[3]==Limit(PodMode.Rotor);
    public bool RotorFlying => rotor!=null;
    public bool RotorReturning => rotor!=null && rotor.Returning;
    public float RotorRecovery => Mathf.Max(0f,rotorReadyAt-Time.time);
    public string Label => NameOf(Selected);
    public static string NameOf(PodMode mode) => mode==PodMode.Pulse ? "脉冲手雷" :
        mode==PodMode.Arc ? "A4 电弧场" : mode==PodMode.Rotor ? "R8 磁返轮" : "L5 声波诱饵";
    internal D8Action Maul { get; }=new D8Action();
    private readonly D8Strike maulStrike=new D8Strike();
    internal bool CarryingMaul=>Maul.InHand && !Busy;
    internal bool UsingHands=>Busy || CarryingMaul;
    internal bool Occupied=>Busy || Maul.Restricts;
    internal T6Guard Guard { get; }=new T6Guard();
    public bool Guarding=>Action==TacticalAction.Guard;
    public bool Busy => Action!=TacticalAction.None;
    public bool Primed { get; private set; }
    internal bool Stowing { get; private set; }
    internal PodPrediction.Advice Advice=>prediction?.State??PodPrediction.Advice.Off;
    internal float ThrowDistance=>prediction?.Distance??0;
    public float Age=>!Busy?0:Stowing?Mathf.Max(0f,undoUntil-Time.time):
        Primed?PodMotion.Hold:Mathf.Max(0f,Time.time-started);
    public float Duration => Guarding ? Guard.Duration : Action==TacticalAction.Throw ? PodDuration : Action==TacticalAction.Knife ? KnifeDuration : 0f;
    public float Progress => Busy ? Mathf.Clamp01(Age/Duration) : 0f;
    public bool Committed { get; private set; }
    public float LastHitTime { get; private set; }=-10f;
    public float LastKillTime { get; private set; }=-10f;
    public float LastEmptyTime { get; private set; }=-10f;
    public int Slashes { get; private set; }
    public int Thrown { get; private set; }
    public int Strikes { get; private set; }
    public int Eliminations { get; private set; }
    public int Suppressions { get; private set; }
    public int Lures { get; private set; }
    internal PlayerController Owner => owner;
    private readonly int[] stock=new int[(int)PodMode.Rotor+1];
    private ReturnRotor rotor;
    private float rotorReadyAt;
    private PlayerController owner;
    private WeaponSystem gun;
    private CharacterController motor;
    private float started,undoUntil;
    private bool canAim,sighting;
    private PodPrediction prediction;
    private PodGuide guide;
    private OperatorAction held;
    private bool initialized;

    public void Initialize(PlayerController player,WeaponSystem weapon)
    {
        if(initialized || !player || !weapon || player.gameObject!=gameObject)return;
        owner=player;
        gun=weapon;
        motor=owner.GetComponent<CharacterController>();
        initialized=true;
        Refill();
    }

    public int Refill()
    {
        if(!initialized)return 0;
        int added=0;
        for(int i=0;i<stock.Length;i++)
        {
            // A flying or recharging ring is still owned. A locker may
            // replace only a ring lost on its return path.
            if(i==(int)PodMode.Rotor && (RotorFlying || rotorReadyAt>0f))continue;
            int size=Limit((PodMode)i);
            added+=size-stock[i];
            stock[i]=size;
        }
        return added;
    }

    // Called after look and locomotion. Resolve the physical strike from the
    // player's current sight, not the direction in which the button was pressed.
    public void Tick(OperatorInput input)
    {
        if(!isActiveAndEnabled || !initialized || !owner || !gun || !owner.isActiveAndEnabled ||
            owner.CurrentHealth<=0f || MissionDirector.IsGameOver || ProductMenuController.IsPaused ||
            Time.deltaTime<=0f)return;
        var pressed=input.Actions & ~held;
        held=input.Actions;
        // Recall is a command to the flying ring. It needs no free hand,
        // must work during throw recovery and cannot start another throw.
        if(RotorFlying && Selected==PodMode.Rotor && (pressed & OperatorAction.Throw)!=0)
        {
            rotor.Recall();
            pressed&=~OperatorAction.Throw;
        }
        TickRotor();
        if(Guarding)
        {
            if(Guard.Advance(Time.time,input.Has(OperatorAction.Guard),out int power))
            {
                Committed=true;
                AudioFeedback.Instance?.GuardClose(Anchor,power);
                if(power>0)T6Counter.Release(this,Anchor,OperatorCamera.SightRay(owner,T6Guard.Reach),power);
            }
            if(Guard.Active)return;
            ClearAction();
        }
        if(Busy)
        {
            if(Stowing)
            {
                if(Time.time<undoUntil)return;
                ClearAction();
            }
            else if((canAim || sighting) && TrackThrow(input,pressed))return;
        }
        if(Busy)
        {
            float now=Age;
            if(!Committed && now>=(Action==TacticalAction.Knife?KnifeStrike:PodRelease))
            {
                Committed=true;
                if(Action==TacticalAction.Knife)Strike();
                else Release();
            }
            if(now<Duration)return;
            ClearAction();
        }
        if(!gun.Drawing && !gun.Reloading && (Maul.Equipped || Maul.Blocked!=0 ||
            (pressed&OperatorAction.Maul)!=0))
        {
            var events=Maul.Tick(Time.time,input.Actions,pressed,true);
            if(events!=D8Action.Cue.None)AudioFeedback.Instance?.D8Play(Anchor,events);
            if((events&D8Action.Cue.Contact)!=0)
                maulStrike.Release(this,Anchor,OperatorCamera.SightRay(owner,Maul.Reach));
            if((events&D8Action.Cue.Holstered)!=0)
            {
                gun.ReceiveFromMaul(Maul.ReturnTo);
                return;
            }
            if(Maul.InHand && (Maul.Restricts || (events&D8Action.Cue.Brake)!=0 ||
                (pressed&OperatorAction.CycleGear)==0))return;
        }
        if((pressed & OperatorAction.Guard)!=0 && !gun.Drawing && !gun.Reloading)
        {
            if(!Guard.Begin(Time.time)){Maul.RejectTool();return;}
            Action=TacticalAction.Guard;
            started=Time.time;
            Committed=false;
            AudioFeedback.Instance?.GuardOpen(Anchor);
            return;
        }
        if((pressed & OperatorAction.CycleGear)!=0)
        {
            Maul.RejectTool();
            Selected=(PodMode)(((int)Selected+1)%stock.Length);
            AudioFeedback.Instance?.KitSwitch(owner.transform.position);
            return;
        }
        if(gun.Drawing || gun.Reloading)return;
        if((pressed & OperatorAction.Knife)!=0)
            Action=TacticalAction.Knife;
        else if((pressed & OperatorAction.Throw)!=0)
        {
            if(Count<=0)
            {
                Maul.RejectTool();
                if(Selected==PodMode.Rotor && RotorRecovery>0f)return;
                LastEmptyTime=Time.time;
                AudioFeedback.Instance?.KitSwitch(owner.transform.position);
                return;
            }
            Action=TacticalAction.Throw;
            canAim=Selected!=PodMode.Rotor && input.Has(OperatorAction.ThrowHeld);
        }
        else return;
        started=Time.time;
        Committed=false;
        AudioFeedback.Instance?.KitDraw(owner.transform.position,Action==TacticalAction.Knife);
    }

    // A tap keeps the original throw time. Holding past the draw locks
    // the animation at a fixed pose. No fuse, stock or sound source exists
    // until the physical release. X winds the draw back into the sling.
    private bool TrackThrow(OperatorInput input,OperatorAction pressed)
    {
        if((pressed & OperatorAction.CycleGear)!=0)
        {
            float undo=Mathf.Min(PodMotion.Hold,Age);
            HideTrace();
            Stowing=true;
            undoUntil=Time.time+undo;
            AudioFeedback.Instance?.KitSwitch(owner.transform.position);
            return true;
        }
        if(Primed && !input.Has(OperatorAction.ThrowHeld))
        {
            Primed=false;
            started=Time.time-PodMotion.Hold;
        }
        canAim&=input.Has(OperatorAction.ThrowHeld);
        if(canAim && Age>=PodMotion.Hold)
        {
            sighting=Primed=true;
            started=Time.time-PodMotion.Hold;
        }
        if(sighting && Age<PodRelease)
        {
            prediction??=new PodPrediction();
            if(TryFlight(OperatorCamera.SightRay(owner,32f),out var flight))
                prediction.Trace(flight,motor.bounds.center);
            else prediction.Block();
            if(guide==null && UnityEngine.SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                guide=PodGuide.Create(transform);
            guide?.Show(prediction);
        }
        return Primed;
    }

    private bool TryFlight(Ray ray,out PodFlight flight)
    {
        flight=default;
        if(!TacticalImpact.ReleasePoint(Anchor,HandPoint(owner,ray),out var origin))return false;
        flight=new PodFlight(Selected,origin,PodFlight.InitialSpeed(ray.direction,owner.PlanarVelocity));
        return true;
    }

    private void HideTrace()
    {
        canAim=Primed=sighting=false;
        prediction?.Hide();
        guide?.Hide();
    }

    private void TickRotor()
    {
        if(rotorReadyAt>0f && Time.time>=rotorReadyAt)
        {
            rotorReadyAt=0f;
            stock[(int)PodMode.Rotor]=1;
        }
        if(!RotorFlying)return;
        var status=rotor.Advance(Anchor,Time.deltaTime);
        if(status==ReturnRotor.Status.Flying)return;
        var end=rotor.Position;
        RemoveRotor();
        if(status==ReturnRotor.Status.Caught)
        {
            rotorReadyAt=Time.time+RotorCooldown;
            AudioFeedback.Instance?.RotorCatch(end);
        }
        else if(owner && owner.CurrentHealth>0f && !MissionDirector.IsGameOver)
        {
            AudioFeedback.Instance?.RotorLost(end);
            HUDController.Instance?.ShowMessage("磁返轮受阻，需补给",1.6f);
        }
    }
    private void RemoveRotor()
    {
        rotor?.Dispose();
        rotor=null;
    }
    private void LateUpdate()
    {
        // Death and round end stop operator input, including the
        // frame on which time freezes. Do not leave a detached world prop.
        if(!owner || !owner.isActiveAndEnabled || owner.CurrentHealth<=0f || MissionDirector.IsGameOver)
        {
            if(RotorFlying)RemoveRotor();
            Disarm();
        }
    }
    // A menu, death or lost focus must not manufacture a release event.
    internal void Disarm()
    {
        if(Maul.Equipped)
        {
            AudioFeedback.Instance?.D8Stop();
            Maul.Interrupt(!isActiveAndEnabled || !owner || !owner.isActiveAndEnabled ||
                owner.CurrentHealth<=0f || MissionDirector.IsGameOver);
        }
        if(Guarding)Guard.Cancel(Time.time);
        else if(!canAim && !sighting && !Stowing)return;
        ClearAction();
    }
    internal void OnApplicationFocus(bool focus)
    {
        if(!focus)Disarm();
    }
    internal bool Intercept(DamageInfo hit)
    {
        if(!Guarding || !Guard.Blocking(Time.time) || !owner || !owner.PlayerCamera ||
           !owner.isActiveAndEnabled || ProductMenuController.IsPaused || !T6Counter.Hostile(hit.Source))return false;
        int before=Guard.Bars;
        if(!Guard.Catch(Time.time,owner.PlayerCamera.transform.forward,hit.Direction,hit.Amount))return false;
        bool full=before<T6Guard.Capacity && Guard.Bars==T6Guard.Capacity;
        AudioFeedback.Instance?.GuardBlock(Anchor,Guard.Bars,full);
        return true;
    }
    private void OnDisable()
    {
        Disarm();
        RemoveRotor();
        ClearAction();
    }
    private void OnDestroy()=>guide?.Dispose();

    private void ClearAction()
    {
        HideTrace();
        Stowing=false;
        Action=TacticalAction.None;
        Committed=false;
    }

    private Vector3 Anchor => owner.transform.position+Vector3.up*(motor.height-.26f);
    private void Strike()
    {
        ++Slashes;
        var ray=OperatorCamera.SightRay(owner,KnifeReach);
        AudioFeedback.Instance?.KitSweep(owner.transform.position);
        if(!TacticalImpact.Blade(Anchor,ray,out var hit))return;
        var enemy=hit.collider.GetComponentInParent<EnemyAI>();
        bool accepted=enemy && Hurt(enemy,KnifeDamage,hit.point,ray.direction,hit.collider);
        TacticalSignals.Contact(hit.point,hit.normal,accepted,5);
        if(!enemy)TacticalSignals.Mark(hit,ray.direction,false,Slashes);
        NoiseSystem.Emit(hit.point,accepted?4.5f:6f,.48f,owner.gameObject);
    }

    internal static Vector3 HandPoint(PlayerController actor,Ray ray) =>
        ray.origin+ray.direction*.25f+actor.transform.right*.13f-Vector3.up*.08f;
    public static Quaternion RotorPose(PlayerController actor) =>
        Quaternion.Euler(0f,actor.transform.eulerAngles.y,0f);
    internal Vector3 ReleasePosition(Vector3 logical) =>
        Selected==PodMode.Rotor ? (ReturnRotor.HandOpen(Anchor,logical)?logical:Anchor) :
        TacticalImpact.ReleasePoint(Anchor,logical,out var origin)?origin:Anchor;

    private void Release()
    {
        HideTrace();
        if(Count<=0)return;
        bool ring=Selected==PodMode.Rotor;
        var ray=OperatorCamera.SightRay(owner,ring?RotorReach:32f);
        var hand=HandPoint(owner,ray);
        PodFlight flight=default;
        if(ring)
        {
            rotor=ReturnRotor.Launch(this,Anchor,hand,ray);
            if(!RotorFlying)
            {
                HUDController.Instance?.ShowMessage("磁返轮前方空间不足",1f);
                return;
            }
        }
        else if(!TryFlight(ray,out flight))
        {
            HUDController.Instance?.ShowMessage("投掷空间不足",1f);
            return;
        }
        --stock[(int)Selected];
        ++Thrown;
        if(ring)
        {
            NoiseSystem.Emit(hand,6.5f,.35f,owner.gameObject);
            AudioFeedback.Instance?.RotorSend(hand);
        }
        else
        {
            TacticalPod.Launch(this,flight,PodMotion.Release(owner.PlayerCamera.transform.rotation));
            AudioFeedback.Instance?.KitCast(flight.Launch);
        }
    }

    internal bool Hurt(EnemyAI enemy,float amount,Vector3 point,Vector3 direction,Collider hit=null)
    {
        if(!enemy || enemy.State==EnemyState.Dead || !owner || !enemy.ApplyDamage(
            new DamageInfo(amount,point,direction,owner.gameObject,hit)))return false;
        RegisterStrike(enemy.State==EnemyState.Dead);
        return true;
    }
    internal void RegisterStrike(bool eliminated)
    {
        ++Strikes;
        LastHitTime=Time.time;
        if(eliminated)
        {
            LastKillTime=Time.time;
            ++Eliminations;
        }
    }

    internal void ArcHit() => ++Suppressions;
    internal void Lure() => ++Lures;
    public static void StylePod(Transform root,PodMode mode)
    {
        if(mode!=PodMode.Rotor)TacticalSignals.Style(root,mode);
    }
#if UNITY_EDITOR || TIDE_QA
    internal ReturnRotor RotorForProbe=>rotor;
    internal PodPrediction TraceForProbe=>prediction;
#endif
}
