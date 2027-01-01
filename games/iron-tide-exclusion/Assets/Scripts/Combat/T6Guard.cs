using UnityEngine;

// Absolute deadlines keep identical decisions at 24, 60 and 144 Hz. This
// contains no particle, input or camera state. The kit owns the trigger edge.
internal sealed class T6Guard
{
    internal const float Raise=.12f, Timely=.4f, Hold=2.8f, Recovery=.39f;
    internal const float Cooldown=6f, DryCooldown=1.8f, Reach=18f;
    internal const int Capacity=T6Rig.Capacity;
    internal const float HalfAngle=56;
    private static readonly float MinimumFacing=Mathf.Cos(HalfAngle*Mathf.Deg2Rad);
    private float start,ready,release;
    internal bool Active { get; private set; }
    internal bool Released { get; private set; }
    internal int Bars { get; private set; }
    internal int Catches { get; private set; }
    internal int TimedCatches { get; private set; }
    internal int Bursts { get; private set; }
    internal int Targets { get; private set; }
    internal float CaughtDamage { get; private set; }
    internal float HitAt { get; private set; }=-10;
    internal float PerfectAt { get; private set; }=-10;
    internal float FiredAt { get; private set; }=-10;
    internal float RejectedAt { get; private set; }=-10;
    internal float Duration=>(Released?release-start:Hold)+Recovery;
    internal float TimeLeft(float now)=>Active && !Released?Mathf.Max(0,start+Hold-now):0;
    internal float ReadyIn(float now)=>Mathf.Max(0,ready-now);
    internal float DropAge(float now)=>Active && Released?Mathf.Max(0,now-release):0;
    internal bool Blocking(float now)=>Active && !Released && now>=start+Raise && now<start+Hold;
    internal float Impact(float now)=>Mathf.Clamp01(1-(now-HitAt)/.23f);
    internal float Pulse(float now)=>Mathf.Clamp01(1-(now-FiredAt)/.315f);
    internal float Lift(float now)
    {
        if(!Active)return 0;
        float rise=Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,start+Raise,Released?release:now));
        float drop=Released?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.069f,Recovery*.96f,DropAge(now))):0;
        return rise*(1-drop);
    }
    internal float Extension(float now)
    {
        if(!Active)return 0;
        float opening=Mathf.SmoothStep(0,1,Mathf.InverseLerp(start+.036f,start+Raise,Released?release:now));
        return opening*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.058f,.262f,DropAge(now))));
    }
    internal bool Begin(float now)
    {
        if(Active || now<ready || !float.IsFinite(now)){RejectedAt=now;return false;}
        start=now;
        Bars=0;
        Active=true;
        Released=false;
        return true;
    }
    internal static bool Facing(Vector3 forward,Vector3 incoming)
    {
        float length2=forward.sqrMagnitude*incoming.sqrMagnitude;
        return length2>1e-9f && float.IsFinite(length2) &&
            -Vector3.Dot(forward,incoming)>=MinimumFacing*Mathf.Sqrt(length2);
    }
    internal bool Catch(float now,Vector3 forward,Vector3 incoming,float damage)
    {
        if(!Blocking(now) || !(damage>0) || !float.IsFinite(damage) || !Facing(forward,incoming))return false;
        Catches++;
        CaughtDamage+=damage;
        int charge=Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(damage,30f)/5),2,Capacity);
        if(now<start+Timely)
        {
            charge+=2;
            TimedCatches++;
            PerfectAt=now;
        }
        Bars=Mathf.Min(Capacity,Bars+charge);
        HitAt=now;
        return true;
    }
    // Exactly one event per press, including an empty release. A late
    // frame never grants extra defensive time or extra counter pulses.
    internal bool Advance(float now,bool held,out int power)
    {
        power=0;
        if(!Active)return false;
        if(Released)
        {
            if(now>=release+Recovery)Active=false;
            return false;
        }
        if(held && now<start+Hold)return false;
        release=Mathf.Clamp(now,start,start+Hold);
        Released=true;
        power=Bars;
        ready=release+(power>0?Cooldown:DryCooldown);
        if(power>0){FiredAt=now;Bursts++;}
        return true;
    }
    internal void Cancel(float now)
    {
        if(Active && !Released)ready=now+(Bars>0?Cooldown:DryCooldown);
        Active=Released=false;
        Bars=0;
    }
    internal void Hit()=>Targets++;
    internal static float Damage(int bars,float distance)
    {
        if(bars<1 || !float.IsFinite(distance) || distance<0 || distance>Reach)return 0;
        return (18+14*Mathf.Min(Capacity,bars))*Mathf.Lerp(1,.73f,Mathf.InverseLerp(4,Reach,distance));
    }
    internal static float Cone(int bars)=>17+2.5f*Mathf.Clamp(bars,0,Capacity);
    internal static bool Inside(int bars,Vector3 axis,Vector3 offset)
    {
        float length=offset.sqrMagnitude;
        if(bars<=0 || !(length>1e-8f) || length>Reach*Reach)return false;
        return Vector3.Dot(axis.normalized,offset)>=Mathf.Cos(Cone(bars)*Mathf.Deg2Rad)*Mathf.Sqrt(length);
    }
}
