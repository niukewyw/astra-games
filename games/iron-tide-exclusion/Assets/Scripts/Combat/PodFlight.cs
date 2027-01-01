using UnityEngine;

// One 90 Hz centre sweep for both sight and live throws. Sampling this
// struct performs geometry queries only. The actual pod owns all effects,
// sounds, damage, pulse clocks and interaction with AI.
internal struct PodFlight
{
    internal const int Rate=90, Steps=117, MaxBounces=7;
    internal const float StepTime=1f/Rate;
    internal readonly PodMode Mode;
    internal readonly Vector3 Launch;
    internal Vector3 Position { get; private set; }
    internal Vector3 Velocity { get; private set; }
    internal Vector3 Normal { get; private set; }
    internal RaycastHit LastHit { get; private set; }
    internal int Ticks { get; private set; }
    internal int Bounces { get; private set; }
    internal bool Resting { get; private set; }
    internal bool Deployed { get; private set; }
    internal float Elapsed=>Ticks*StepTime;

    internal PodFlight(PodMode mode,Vector3 origin,Vector3 velocity)
    {
        if((uint)mode>(uint)PodMode.Decoy)throw new System.ArgumentOutOfRangeException(nameof(mode));
        this=default;
        Mode=mode;
        Launch=Position=origin;
        Velocity=velocity;
        Normal=Vector3.up;
    }

    internal static Vector3 InitialSpeed(Vector3 aim,Vector3 drift)=>
        aim*14.5f+Vector3.up*2.1f+drift*.24f;

    internal void Enclosed()=>Resting=true;

    internal void Step()
    {
        if(Deployed)return;
        ++Ticks;
        if(!Resting)Travel();
        if(Ticks>=Steps)Deployed=true;
    }

    private void Travel()
    {
        Velocity+=Vector3.down*(16f*StepTime);
        Vector3 delta=Velocity*StepTime;
        if(delta.sqrMagnitude<1e-10f)return;
        Vector3 axis=delta.normalized;
        if(!Physics.SphereCast(Position,TacticalImpact.PodRadius,axis,out var impact,
            delta.magnitude,PlayerController.QueryMask,QueryTriggerInteraction.Ignore))
        {
            Position+=delta;
            return;
        }
        Position+=axis*Mathf.Max(0f,impact.distance-.004f);
        LastHit=impact;
        Normal=impact.normal;
        if(Mode!=PodMode.Pulse)
        {
            // A beacon binds to its first point in world space. A moving
            // opponent can leave the field, including the unit it hit.
            Deployed=true;
            return;
        }
        ++Bounces;
        float toward=Vector3.Dot(Velocity,Normal);
        Velocity=Vector3.ProjectOnPlane(Velocity,Normal)*.66f-Normal*Mathf.Min(0f,toward)*.42f;
        Resting=(Normal.y>.55f && Velocity.sqrMagnitude<2.25f) || Bounces>=MaxBounces;
    }
}
