using UnityEngine;
using static SentinelTactics;

// Shared world-space profile for warning geometry and the actual pressure hit.
// Refreshing a warning never moves the lock or remembers a player position.
public sealed partial class EnemyAI
{
    public const float MantleRange=7f, MantleHalfAngle=18f;
    public const int MantleSamples=32;
    private MantlePressure mantleTerrain;

    public bool MantleDanger=>MantleThreat && player && player.CurrentHealth>0 &&
        mantleTerrain.Contains(MantleOrigin,MantleDirection,player.transform.position);

    public float MantleReach(Vector3 horizontalDirection)=>MantleReach(horizontalDirection,out _);
    public float MantleReach(Vector3 horizontalDirection,out Vector3 end)=>
        MantleReach(horizontalDirection,out end,null,0,out _);
    internal bool MantleBlocked(Vector3 groundA,Vector3 groundB)=>
        mantleTerrain==null || mantleTerrain.Segment(groundA,groundB)<1f;

    internal float MantleReach(Vector3 horizontalDirection,out Vector3 end,Vector3[] floor,int offset,out int count)
    {
        if(mantleTerrain!=null)
            return mantleTerrain.Trace(MantleOrigin,horizontalDirection,MantleRange,out end,floor,offset,out count);
        count=0;
        end=MantleOrigin;
        return 0f;
    }

    // Sample only the authored deck. Equipment, bodies, triggers and the deck
    // below a gap cannot create ground underneath a pressure wave.
    internal static bool MantleFloor(Vector3 expected,out Vector3 point)
    {
        point=default;
        if(!float.IsFinite(expected.sqrMagnitude) ||
           !Physics.Raycast(expected+Vector3.up*.41f,Vector3.down,out var hit,.82f,
               RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore) ||
           hit.normal.y<.88f || Mathf.Abs(hit.point.y-expected.y)>.38f)return false;
        point=hit.point;
        return true;
    }
}

internal sealed class MantlePressure
{
    private const float Step=EnemyAI.MantleRange/EnemyAI.MantleSamples;
    private const int World=PlayerController.QueryMask;
    private const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;
    private static readonly float MinDot=Mathf.Cos(EnemyAI.MantleHalfAngle*Mathf.Deg2Rad);
    private static readonly Vector3 Half=new Vector3(.018f,.38f,.018f);
    private static readonly Vector3 Raise=Vector3.up*.431f;
    private readonly RaycastHit[] hits=new RaycastHit[16];
    private readonly Collider[] overlaps=new Collider[12];

    internal static bool Inside(Vector3 origin,Vector3 axis,Vector3 feet)
    {
        var flat=Flat(feet-origin);
        return flat.sqrMagnitude<=EnemyAI.MantleRange*EnemyAI.MantleRange &&
            Vector3.Dot(Flat(axis).normalized,flat.normalized)>=MinDot;
    }

    internal bool Contains(Vector3 origin,Vector3 axis,Vector3 feet)
    {
        if(!Inside(origin,axis,feet))return false;
        var offset=Flat(feet-origin);
        float distance=offset.magnitude;
        float reached=Trace(origin,offset,distance,out var underfoot,null,0,out _);
        float height=feet.y-underfoot.y;
        return reached>=distance && height>=-.14f && height<=.29f;
    }

    private static bool Obstacle(Collider item)=>item && !item.GetComponentInParent<EnemyAI>() &&
        !item.GetComponentInParent<PlayerController>();

    private bool Embedded(Vector3 ground)
    {
        int count=Physics.OverlapBoxNonAlloc(ground+Raise,Half,overlaps,Quaternion.identity,World,Solid);
        if(count==overlaps.Length)return true;
        for(int i=0;i<count;i++)
            if(Obstacle(overlaps[i]))return true;
        return false;
    }

    // A downward sample alone can miss a thin gate between two valid points.
    // Sweep a low vertical strip, following the local slope, even on short legs.
    internal float Segment(Vector3 from,Vector3 to)
    {
        var delta=to-from;
        float span=delta.magnitude;
        if(span<.00001f)return 0f;
        int count=Physics.BoxCastNonAlloc(from+Raise,Half,delta/span,hits,Quaternion.identity,span,World,Solid);
        if(count==hits.Length)return 0f;
        float fraction=1f;
        for(int i=0;i<count;i++)
            if(Obstacle(hits[i].collider))
                fraction=Mathf.Min(fraction,Mathf.Max(0f,hits[i].distance-.012f)/span);
        return fraction;
    }

    internal float Trace(Vector3 origin,Vector3 direction,float cap,out Vector3 end,
        Vector3[] floor,int offset,out int count)
    {
        end=origin;
        count=0;
        var along=Flat(direction);
        if(!float.IsFinite(along.sqrMagnitude) || along.sqrMagnitude<.000001f || !(cap>0f) ||
            !EnemyAI.MantleFloor(origin,out var start) || Mathf.Abs(start.y-origin.y)>.10f ||
            Embedded(start))return 0f;
        along.Normalize();
        end=start;
        float travelled=0f;
        cap=Mathf.Min(cap,EnemyAI.MantleRange);
        for(int i=1;i<=EnemyAI.MantleSamples && travelled<cap;i++)
        {
            float next=Mathf.Min(i*Step,cap);
            // Keep a small drain, missing stair or vertical lip from being
            // bridged just because the next regular sample is back on deck.
            if(!EnemyAI.MantleFloor(origin+along*((travelled+next)*.5f),out var mid) ||
               !EnemyAI.MantleFloor(origin+along*next,out var sample) ||
               Mathf.Abs(mid.y-end.y)>.09f || Mathf.Abs(sample.y-mid.y)>.09f)break;
            float safe=Segment(end,sample);
            if(safe<=0f)break;
            end=Vector3.Lerp(end,sample,safe);
            travelled=safe==1f?next:Mathf.Lerp(travelled,next,safe);
            if(floor!=null && (uint)(offset+count)<floor.Length)floor[offset+count]=end;
            count++;
            if(safe<1f)break;
        }
        return travelled;
    }
}
