using UnityEngine;

/// <summary>Critically damped angular displacement, in degrees, sampled once before the next shot.
/// A correction against the kick uses up the remaining return instead of pulling below the aim point.</summary>
public struct AimRecovery
{
    private const float Frequency=18f;
    private const float PeakFactor=2.71828183f*Frequency;
    public Vector2 Offset { get; private set; }
    private Vector2 raw,velocity;
    private int cycle;
    public bool Active => velocity.sqrMagnitude>0 || raw.sqrMagnitude>0;

    public void Kick(float power,bool sighted,bool braced,bool reducedMotion)
    {
        if(!float.IsFinite(power) || power<=0f) return;
        float impulse=Mathf.Min(3f,power)*.58f*(sighted?.64f:1f)*(braced?.84f:1f);
        float side=(cycle++ & 3) switch {0=>.14f,1=>-.24f,2=>-.11f,_=>.21f};
        velocity+=new Vector2(reducedMotion?0f:side,1f)*(PeakFactor*impulse);
        velocity=Vector2.ClampMagnitude(velocity,PeakFactor*2.1f);
    }

    private static float Counter(float current,float hand) =>
        hand*current<0 ? Mathf.MoveTowards(current,0f,Mathf.Abs(hand)) : current;

    /// <summary>Retire only the blocked rise. Mouse look may already be at the pitch limit.</summary>
    public void ClipRise(float blockedDegrees)
    {
        if(blockedDegrees<=0 || !float.IsFinite(blockedDegrees)) return;
        float remaining=Mathf.Max(0,Offset.y-blockedDegrees);
        Offset=new Vector2(Offset.x,remaining);
    }

    // The spring runs independently of frame input. A player can pay off the return
    // displacement, but should not have to fight a different spring at each refresh rate.
    private static float Travel(float from,float to,float unpaid)
    {
        if(from*to<0) return to-unpaid;
        float step=to-from;
        if(from*step>=0) return step;
        return Mathf.Clamp(step,-Mathf.Abs(unpaid),Mathf.Abs(unpaid));
    }

    public Vector2 Tick(float dt,Vector2 hand)
    {
        if(dt<=0 || !float.IsFinite(dt) || !Active) return Vector2.zero;
        float decay=Mathf.Exp(-Frequency*dt);
        var c=velocity+raw*Frequency;
        var next=(raw+c*dt)*decay;
        velocity=(velocity-c*(Frequency*dt))*decay;
        if(next.sqrMagnitude<.0000001f && velocity.sqrMagnitude<.0001f)
        {
            var residual=Offset;
            Offset=raw=velocity=Vector2.zero;
            cycle=0;
            return -residual;
        }
        var step=new Vector2(Travel(raw.x,next.x,Offset.x),Travel(raw.y,next.y,Offset.y));
        var remaining=Offset+step;
        Offset=new Vector2(Counter(remaining.x,hand.x),Counter(remaining.y,hand.y));
        raw=next;
        return step;
    }
}
