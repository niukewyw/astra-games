using UnityEngine;

// A radial profile is sampled by the attack itself. Distances are measured along
// the horizontal locked direction. Every stored point stays on its own deck.
internal sealed class MantleSector
{
    internal const int Rays=13;
    private const int Samples=EnemyAI.MantleSamples;
    private const float Range=EnemyAI.MantleRange;
    private const float Step=Range/Samples;
    private const float Interval=.112f/Rays;

    internal delegate float Profile(Vector3 direction,out Vector3 end,Vector3[] floor,int offset,out int count);
    internal delegate bool Surface(Vector3 at,out Vector3 point);
    internal delegate bool Obstruction(Vector3 from,Vector3 to);
    private readonly Profile sample;
    private readonly Surface support;
    private readonly Obstruction blocked;
    private readonly Vector3[] directions=new Vector3[Rays];
    private readonly Vector3[] ground=new Vector3[Rays*Samples];
    private readonly float[] distances=new float[Rays*Samples];
    private readonly int[] counts=new int[Rays];
    private const int Slots=Samples+1;
    private readonly byte[] bridges=new byte[(Rays-1)*Slots];
    private readonly float[] shadowReach=new float[Rays-1];
    private int cursor;
    private float next;
    internal Vector3 Origin {get;private set;}
    internal Vector3 Forward {get;private set;}
    internal Vector3 Right {get;private set;}

    internal MantleSector(Profile trace,Obstruction obstacle,Surface surface=null)
    {
        sample=trace;
        support=surface??EnemyAI.MantleFloor;
        blocked=obstacle;
    }

    internal float Reach(int lane)=>counts[lane]>0 ? distances[lane*Samples+counts[lane]-1] : 0;
    internal Vector3 Direction(int lane)=>directions[lane];
    internal int Count(int lane)=>counts[lane];
    internal Vector3 Ground(int lane,int index)=>ground[lane*Samples+index];
    internal float Distance(int lane,int index)=>distances[lane*Samples+index];

    internal bool Lock(Vector3 origin,Vector3 direction,float now)
    {
        direction.y=0;
        if(!float.IsFinite(direction.sqrMagnitude) || direction.sqrMagnitude<.0001f ||
            !float.IsFinite(origin.sqrMagnitude))return false;
        Origin=origin;
        Forward=direction.normalized;
        Right=Vector3.Cross(Vector3.up,Forward);
        for(int lane=0;lane<Rays;lane++)
        {
            float angle=(2f*lane/(Rays-1)-1f)*EnemyAI.MantleHalfAngle*Mathf.Deg2Rad;
            directions[lane]=Forward*Mathf.Cos(angle)+Right*Mathf.Sin(angle);
            Read(lane);
        }
        next=now+Interval;
        cursor=0;
        return true;
    }

    // A moving door must mask a live telegraph, but running the entire profile
    // on every render frame would waste hundreds of floor probes per enemy.
    internal void Refresh(float now)
    {
        if(now<next)return;
        int work=Mathf.Min(Rays,1+Mathf.FloorToInt((now-next)/Interval));
        for(int i=0;i<work;i++)
        {
            Read(cursor);
            cursor=(cursor+1)%Rays;
        }
        next=work==Rays?now+Interval:next+work*Interval;
    }

    private void Read(int lane)
    {
        int offset=lane*Samples;
        var direction=directions[lane];
        float length=sample(direction,out var end,ground,offset,out int count);
        counts[lane]=0;
        if(lane>0)Invalidate(lane-1);
        if(lane<Rays-1)Invalidate(lane);
        if(!float.IsFinite(length) || length<=0 || count<1 || count>Samples)return;
        ground[offset+count-1]=end;
        float previous=0;
        for(int j=0;j<count;j++)
        {
            var point=ground[offset+j];
            float d=Vector3.Dot(point-Origin,direction);
            if(!float.IsFinite(point.sqrMagnitude) || d<=previous || d>Mathf.Min(length,Range)+.001f)break;
            distances[offset+j]=d;
            counts[lane]++;
            previous=d;
        }
    }

    private void Invalidate(int lane)
    {
        System.Array.Clear(bridges,lane*Slots,Slots);
        shadowReach[lane]=-1f;
    }

    // No extrapolation through a wall or over a missing step. The last sample
    // can be much shorter than the nominal .219 metre interval.
    internal bool Locate(int lane,float at,out Vector3 floor)
    {
        floor=Origin;
        int size=counts[lane];
        if(size==0 || !float.IsFinite(at) || at<0 || at>Reach(lane)+.0001f)return false;
        int j=Mathf.Clamp(Mathf.FloorToInt(at/Step),0,size-1);
        while(j>0 && Distance(lane,j-1)>at)j--;
        while(j+1<size && Distance(lane,j)<at)j++;
        var a=j>0?Ground(lane,j-1):Origin;
        float low=j>0?Distance(lane,j-1):0;
        floor=Vector3.Lerp(a,Ground(lane,j),Mathf.InverseLerp(low,Distance(lane,j),at));
        return true;
    }

    // Neighbours may straddle a thin post, the lip of a trench or two decks.
    // Test their midpoint before joining them. A height discontinuity stays
    // broken instead of becoming a sloping graphic between the two floors.
    internal bool Joined(Vector3 origin,Vector3 left,Vector3 right,int lane=-1)
    {
        var step=right-left;
        float height=Mathf.Abs(step.y);
        step.y=0;
        float span=step.magnitude;
        if(height>.027f+.54f*span || span<.001f)return false;
        var mid=(left+right)*.5f;
        if(!support(mid,out var floor) || Mathf.Abs(floor.y-mid.y)>.041f)return false;
        if(blocked(left,right))return false;
        if(span<.119f || !blocked(origin,mid))return true;

        // A protected post casts a shadow between two clear lanes. A low
        // crest can also block a straight sweep, so ask the attack to follow
        // the ground in this direction before breaking a valid contour.
        var axis=mid-origin;
        axis.y=0;
        float distance=axis.magnitude;
        if(distance<.001f)return false;
        // Arcs in one angular gap share a bearing. An oblique clipped rim
        // can differ, so its own query must not overwrite that profile.
        bool radial=lane>=0 && Mathf.Abs(Vector3.Dot(step,axis))<.002f;
        if(radial && shadowReach[lane]>=0)return shadowReach[lane]+.001f>=distance;
        float reach=sample(axis/distance,out _,null,0,out _);
        if(radial)shadowReach[lane]=reach;
        return reach+.001f>=distance;
    }

    internal bool Link(int lane,float at,Vector3 left,Vector3 right,bool rim=false)
    {
        int id=lane*Slots+(rim?Samples:Mathf.Clamp(Mathf.FloorToInt(at/Step),0,Samples-1));
        if(bridges[id]==0)bridges[id]=Joined(Origin,left,right,lane)?(byte)1:(byte)2;
        return bridges[id]==1;
    }
}
