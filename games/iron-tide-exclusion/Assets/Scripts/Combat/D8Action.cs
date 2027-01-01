using System;
using UnityEngine;

// The blade is a quick tool. The D8 remains in hand between strokes. A switch
// is resolved once at holster time, even if its key was released earlier.
internal sealed class D8Action
{
    internal enum Step { Away, Draw, Ready, Forehand, Return, Wind, Plunge, Inspect, Lower, Tool }
    [Flags] internal enum Cue
    {
        None=0, Draw=1, Swing=2, Back=4, Spin=8, Drop=16, Brake=32,
        Contact=64, Holstered=128
    }
    internal const float Raise=.342f, Stow=.268f, LightReach=2.09f, HeavyReach=2.37f;
    internal const float LightContact=.148f, BackContact=.167f, HeavyContact=.221f;
    internal const float ForeTime=.436f, BackTime=.484f, HeavyTime=.798f, WindTime=.72f, CheckTime=1.64f;
    internal const float MaxRadius=3.65f;
    private const OperatorAction Guns=OperatorAction.Primary|OperatorAction.Secondary|
            OperatorAction.Magnetic|OperatorAction.ChangeWeapon;
    private const OperatorAction Tools=OperatorAction.Guard|OperatorAction.Knife|OperatorAction.Throw;
    private const OperatorAction Triggers=OperatorAction.Fire|OperatorAction.Aim;
    internal Step State { get; private set; }
    internal bool Equipped=>State!=Step.Away;
    internal bool InHand=>Equipped && State!=Step.Tool;
    internal bool Moving=>State==Step.Forehand || State==Step.Return || State==Step.Plunge;
    internal bool Winding=>State==Step.Wind;
    internal bool Heavy=>State==Step.Plunge;
    internal bool Reverse=>State==Step.Return;
    internal bool Inspecting=>State==Step.Inspect;
    internal bool Restricts=>InHand && State!=Step.Ready;
    internal float ContactTime=>Heavy?HeavyContact:Reverse?BackContact:LightContact;
    internal float Period=>State switch
    {
        Step.Draw=>Raise, Step.Lower=>Stow, Step.Inspect=>CheckTime, Step.Wind=>WindTime,
        Step.Return=>BackTime, Step.Plunge=>HeavyTime, Step.Forehand=>ForeTime, _=>0
    };
    internal float Age=>Mathf.Max(0,clock-since);
    internal float Progress=>Period>0?Mathf.Clamp01(Age/Period):0;
    internal float RaiseWeight=>!InHand?0:State==Step.Draw?Progress:State==Step.Lower?1-Progress:1;
    internal float Charge=>Winding?Progress:Heavy?power:0f;
    internal float Reach=>Heavy||Winding?HeavyReach:LightReach;
    internal float Damage=>Heavy?Mathf.Lerp(126f,286f,power):Reverse?111:96;
    internal float Radius=>Heavy?Mathf.Lerp(.83f,MaxRadius,power*power):0;
    internal float SinceHit=>Mathf.Max(0,clock-impactAt);
    internal float Recoil=>Amplitude(SinceHit)*strength;
    internal float Flash=>strength*(1-Mathf.SmoothStep(0,1,SinceHit/.237f));
    internal float Rotor
    {
        get
        {
            // Preserve the previous turn on a short release, a canceled
            // charge and interrupted swings. Each detent is one third turn.
            if(Winding)return Mathf.Lerp(turn,Mathf.Floor(turn)+1,Ease(Progress));
            if(Heavy)return Mathf.Lerp(turn,Mathf.Floor(turn)+2,Ease(Age/Mathf.Lerp(.623f,.454f,power)));
            if(Moving)return Mathf.Lerp(turn,Reverse?Mathf.Ceil(turn)-1:Mathf.Floor(turn)+1,Ease(Progress));
            return Mathf.Lerp(turn,Mathf.Round(turn),Ease(Age/.228f));
        }
    }
    internal bool Committed { get; private set; }
    internal int Sweeps { get; private set; }
    internal int Drops { get; private set; }
    internal int Hits { get; private set; }
    internal int Contacts { get; private set; }
    internal int Bursts { get; private set; }
    internal int Inspections { get; private set; }
    internal int MaxTargets { get; private set; }
    internal OperatorAction ReturnTo { get; private set; }
    internal OperatorAction Blocked=>blocked;
    private OperatorAction blocked;
    private float since,clock,turn,power,strength,impactAt=-10,alternateUntil=-10;
    private bool backhand,buffered;

    private static float Ease(float x)
    {
        x=Mathf.Clamp01(x);
        return x*x*x*(10+x*(-15+6*x));
    }
    internal static float Amplitude(float phase)
    {
        if(phase<0 || phase>.253f)return 0;
        return (.35f+.65f*Ease(phase/.024f))*(1-Ease((phase-.026f)/.12f))
             +.185f*Ease((phase-.127f)/.048f)*(1-Ease((phase-.175f)/.078f));
    }
    private void Begin(Step next)
    {
        // A whole rotation is invisible. Bound the phase even after an
        // arbitrarily long combo. Only reset when the model is put away.
        turn=next==Step.Away || next==Step.Tool?0:Mathf.Repeat(Rotor,3);
        State=next;
        since=clock;
        Committed=false;
        buffered=false;
    }

    private Cue Swing()
    {
        bool reverse=backhand && clock<=alternateUntil;
        backhand=!reverse;
        Begin(reverse?Step.Return:Step.Forehand);
        alternateUntil=clock+Period+.46f;
        return reverse?Cue.Back:Cue.Swing;
    }

    // Caller advances in simulation time. No pending operation is fired on
    // a pause, loss of focus or death. Holding a menu button is not an edge.
    internal Cue Tick(float now,OperatorAction held,OperatorAction pressed,bool allowDraw)
    {
        if(!float.IsFinite(now))return Cue.None;
        clock=now;
        blocked&=held;
        held&=~blocked;
        pressed&=~blocked;
        if(!Equipped)
        {
            if(!allowDraw || (pressed&OperatorAction.Maul)==0)return Cue.None;
            blocked|=held&Triggers;
            backhand=false;
            ReturnTo=OperatorAction.None;
            Begin(Step.Draw);
            return Cue.Draw;
        }
        if(State==Step.Tool)
        {
            blocked|=held&Triggers;
            Begin(Step.Draw);
            return Cue.Draw;
        }
        if(State==Step.Lower)
        {
            if((pressed&Guns)!=0)ReturnTo=pressed&Guns;
            if(Age+.00001f<Stow)return Cue.None;
            blocked|=held&Triggers;
            Begin(Step.Away);
            return Cue.Holstered;
        }

        Cue cue=Cue.None;
        if(Moving && !Committed && Age+.00001f>=ContactTime)
        {
            Committed=true;
            if(Heavy)Drops++;else Sweeps++;
            // Report the strike in its original state, even on a long frame.
            // Store a requested holster or buffered second cut for next tick.
            if((pressed&(Guns|OperatorAction.Maul))!=0)ReturnTo=pressed&(Guns|OperatorAction.Maul);
            if(!Heavy && (pressed&OperatorAction.Fire)!=0)buffered=true;
            return Cue.Contact;
        }
        var change=pressed&(Guns|OperatorAction.Maul);
        if(change==0 && Moving)change=ReturnTo;
        if(change!=0)
        {
            if(Winding)cue|=Cue.Brake;
            ReturnTo=change&Guns;
            Begin(Step.Lower);
            return cue;
        }
        if(Moving)
        {
            if(!Heavy && Age>ContactTime && (pressed&OperatorAction.Fire)!=0)buffered=true;
            if(Age+.00001f<Period)return cue;
            if(buffered && (held&OperatorAction.Aim)==0 && (pressed&Tools)==0)return Swing();
            Begin(Step.Ready);
        }

        if(State==Step.Draw)
        {
            if((pressed&OperatorAction.Fire)!=0 && Progress>.36f)buffered=true;
            if(Age+.00001f<Raise)return cue;
            if(buffered && (held&OperatorAction.Aim)==0 && (pressed&Tools)==0)return Swing();
            Begin(Step.Ready);
        }
        if((pressed&Tools)!=0)
        {
            if(Winding)cue|=Cue.Brake;
            blocked|=held&Triggers;
            backhand=false;
            Begin(Step.Tool);
            return cue;
        }
        if(Winding)
        {
            if((pressed&OperatorAction.CycleGear)!=0)
            {
                blocked|=held&Triggers;
                Begin(Step.Ready);
                return Cue.Brake;
            }
            if((held&OperatorAction.Aim)!=0)return cue;
            power=Progress;
            backhand=false;
            Begin(Step.Plunge);
            return Cue.Drop;
        }
        if(Inspecting)
        {
            bool cancel=(pressed&OperatorAction.Inspect)!=0;
            if(Age<CheckTime && !cancel && (held&(Triggers|OperatorAction.Sprint|OperatorAction.Jump))==0 &&
                (pressed&(OperatorAction.Pulse|OperatorAction.Interact|OperatorAction.Deploy))==0)return cue;
            Begin(Step.Ready);
            if(cancel)return cue;
        }
        if((held&OperatorAction.Aim)!=0)
        {
            Begin(Step.Wind);
            return Cue.Spin;
        }
        if((held&OperatorAction.Fire)!=0)return Swing();
        if((pressed&OperatorAction.Inspect)!=0 && (held&OperatorAction.Sprint)==0)
        {
            Inspections++;
            Begin(Step.Inspect);
        }
        return cue;
    }

    // A rejected shield or an empty pouch never transfers the hand to
    // another tool. Consume the command and keep the trigger interlock.
    internal void RejectTool()
    {
        if(State==Step.Tool)Begin(Step.Ready);
    }

    internal void Impact(int opponents)
    {
        ++Contacts;
        if(Heavy)++Bursts;
        Hits+=opponents;
        MaxTargets=Math.Max(MaxTargets,opponents);
        strength=Heavy?.64f+.36f*Charge:Reverse?.626f:.567f;
        impactAt=clock;
    }
    internal void Interrupt(bool away)
    {
        if(!Equipped)return;
        blocked=Triggers;
        ReturnTo=OperatorAction.None;
        backhand=false;
        power=strength=0;
        Begin(away?Step.Away:Step.Ready);
    }
}
