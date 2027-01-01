using UnityEngine;

// The simulated weapon reads the physical barrel once. It does not drive
// animation or assume FBX nodes share Unity's +Z rest orientation.
internal interface ISentinelBore
{
    bool TryGetChargingBore(out SentinelBore bore);
}

internal readonly struct SentinelBore
{
    internal const float PitchLimit=27f, YawLimit=32f;
    private const float Lip=.025f;
    private const QueryTriggerInteraction Ignore=QueryTriggerInteraction.Ignore;
    private const int Structure=RuntimeNavMeshBuilder.GeometryMask;
    private static readonly float TanPitch=Mathf.Tan(PitchLimit*Mathf.Deg2Rad);
    private static readonly float TanYaw=Mathf.Tan(YawLimit*Mathf.Deg2Rad);
    private static readonly float AlignedCos=Mathf.Cos(2f*Mathf.Deg2Rad);
    internal readonly Vector3 Origin,Axis;

    internal SentinelBore(Vector3 origin,Vector3 axis)
    {
        Origin=origin;
        Axis=axis.normalized;
    }

    // The body can turn further, but a fixed gun cannot elevate or traverse
    // through its hard stop. Forward is the upright actor's heading.
    internal bool WithinTravel(Vector3 forward,Vector3 mark)
    {
        var line=mark-Origin;
        float depth=Vector3.Dot(forward,line);
        float lateral=line.x*forward.z-line.z*forward.x;
        return depth>.03f && Mathf.Abs(lateral)<=depth*TanYaw &&
            line.y*line.y<=(line.x*line.x+line.z*line.z)*TanPitch*TanPitch;
    }

    internal bool Aligned(Vector3 mark)=>Vector3.Dot(Axis,(mark-Origin).normalized)>=AlignedCos;

    // A settled mount can still graze the opposite side of a capsule edge
    // from the frozen aim, even when Vector3.Angle rounds to zero. Trace
    // both first contacts without snapping the physical axis to the mark.
    internal bool TryRelease(Vector3 mark,float range,PlayerController player,out Vector3 end,out bool onTarget)
    {
        end=default;
        onTarget=false;
        if (!Aligned(mark)) return false;
        const int mask=Physics.DefaultRaycastLayers;
        bool lane=Physics.Raycast(Origin,(mark-Origin).normalized,out var locked,range,mask,Ignore);
        if (lane && locked.collider.GetComponentInParent<EnemyAI>()) return false;
        bool impact=Physics.Raycast(Origin,Axis,out var hit,range,mask,Ignore);
        if (impact && hit.collider.GetComponentInParent<EnemyAI>()) return false;

        // The tracer stops on the physical bore. Weapon sway must neither
        // award a near miss nor reclaim a player's successful late dodge.
        end=impact ? hit.point : Origin+Axis*range;
        onTarget=lane && impact && player &&
            locked.collider.GetComponentInParent<PlayerController>()==player &&
            hit.collider.GetComponentInParent<PlayerController>()==player;
        return true;
    }

    internal bool HousingClear(Vector3 eye,int mask=Structure)=>
        !Physics.CheckSphere(Origin,Lip,mask,Ignore) &&
        !Physics.Linecast(eye,Origin,mask,Ignore);

    // An open ray to empty space is valid for an already locked miss. A
    // positive target hit still requires a fresh, separate player collider.
    internal bool Clear(Vector3 eye,Vector3 mark,PlayerController player)
    {
        // A ray starting inside a collider can ignore it. Include movable
        // machinery and other guards at the tip and across the mounting arm.
        if(!HousingClear(eye,Physics.DefaultRaycastLayers))return false;
        if(!Physics.Linecast(Origin,mark,out var hit,Physics.DefaultRaycastLayers,Ignore))return true;
        return player && hit.collider.GetComponentInParent<PlayerController>()==player;
    }
}
