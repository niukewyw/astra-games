using UnityEngine;

// Both the boundary fill and the acoustic front use the actor's scaled clock.
// A cancelled tell has no strike age. It must never flash like a real attack.
internal readonly struct MantleBeat
{
    internal const float Afterglow=.19f;
    internal readonly bool Visible,Fired,Quiet;
    internal readonly float Progress,Level,Front,EyeRadius;

    internal MantleBeat(bool active,float progress,float strikeAge,bool quiet)
    {
        Fired=!active && strikeAge>=0 && strikeAge<Afterglow;
        Visible=Fired || active;
        Quiet=quiet;
        Progress=Fired?1:Mathf.Clamp01(progress);
        float decay=Fired?Mathf.Clamp01(strikeAge/Afterglow):0;
        Level=!Visible?0:Fired?1-Mathf.SmoothStep(0,1,decay):.65f+.29f*Progress;
        Front=quiet?0:Fired?Mathf.Lerp(.12f,1f,decay*1.56f):.105f+.856f*Progress;
        EyeRadius=quiet?.094f:Fired?.076f+.039f*decay:.105f-.029f*Progress;
    }
}

// One vertex-coloured sprite mesh per active animal. No full-screen mask or
// transparent fill over the reticle. All spans are bounded by measured ground.
internal sealed class MantleWave
{
    // 124 edge quads, up to 121 cut dashes, 120 arc segments and 48 eye quads.
    private const int Capacity=424;
    private const float Near=.40f;
    private const float Range=EnemyAI.MantleRange;
    private static readonly Vector3 Lift=Vector3.up*.035f;
    private static readonly Color Shell=new Color(1f,.92f,.77f);
    private static readonly Color Coral=new Color(1f,.207f,.265f);
    private static readonly Color Current=new Color(.18f,.94f,.84f);
    internal readonly Vector3[] Points=new Vector3[4*Capacity];
    internal readonly Color32[] Colors=new Color32[4*Capacity];
    internal readonly int[] Triangles=new int[6*Capacity];
    internal int Vertices {get;private set;}
    internal int Indices=>Vertices/4*6;
    internal int GroundVertices {get;private set;}
    private readonly MantleSector field;
    private MantleBeat beat;

    internal MantleWave(MantleSector sector)
    {
        field=sector;
        for(int i=0;i<Capacity;i++)
        {
            int a=6*i,v=4*i;
            Triangles[a]=v;
            Triangles[a+1]=v+1;
            Triangles[a+2]=v+2;
            Triangles[a+3]=v;
            Triangles[a+4]=v+2;
            Triangles[a+5]=v+3;
        }
    }

    private void Put(Vector3 point,Color tint,float opacity)
    {
        Points[Vertices]=point-field.Origin;
        tint.a=opacity*beat.Level;
        Colors[Vertices++]=tint;
    }

    private void Strip(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color tint,float core,float soft)
    {
        Put(a,tint,core);
        Put(b,tint,core);
        Put(c,tint,soft);
        Put(d,tint,soft);
    }

    internal void Build(MantleBeat signal,Vector3 eye,bool drawEye)
    {
        Vertices=GroundVertices=0;
        beat=signal;
        if(!signal.Visible || signal.Level<=0f)return;
        Edge(0,1);
        Edge(MantleSector.Rays-1,-1);
        for(int i=1;i<MantleSector.Rays-1;i++)Cut(i);
        // Persistent interrupted arcs make the sector readable without colour
        // or motion. The brighter crest reaches the rim at the end of the tell.
        // From three metres away the moving front can pass under the camera.
        // Two inner ribs retain the origin and spread of the threat in view.
        Arc(.805f,.093f,Shell,beat.Fired?.86f:.63f);
        Arc(1.255f,.063f,Coral,beat.Fired?.92f:.71f,true);
        for(int i=1;i<=3;i++)
            Arc(Range*.25f*i,.042f,Current,beat.Fired?.77f:beat.Quiet?.52f:.29f,true);
        if(!beat.Quiet)
        {
            float front=Range*beat.Front;
            Arc(front,.176f,beat.Fired?Shell:Coral,beat.Fired?.79f:.49f);
            Arc(front,.045f,Shell,.98f);
            if(front>1.2f)Arc(front-.36f,.039f,Current,.63f);
        }
        Arc(Range,.115f,Coral,.93f,false,true);
        Arc(Range,.034f,Shell,.95f,false,true);
        GroundVertices=Vertices;
        if(drawEye)Eye(eye);
    }

    // Inset the lines, so the bright outer edge always marks the real limit.
    private void Edge(int lane,int sign)
    {
        if(!field.Locate(lane,Near,out var a))return;
        var inward=Vector3.Cross(Vector3.up,field.Direction(lane))*sign;
        int count=field.Count(lane);
        float before=Near;
        for(int i=0;i<count;i++)
        {
            float at=field.Distance(lane,i);
            if(at<=Near)continue;
            var b=field.Ground(lane,i);
            var p=a+Lift;
            var q=b+Lift;
            float lit=Mathf.Clamp01((Range*beat.Progress-at)*4f+1f);
            var line=Color.Lerp(Coral,Shell,lit);
            float w0=Mathf.Min(.061f,.112f*before);
            float w1=Mathf.Min(.061f,.112f*at);
            Strip(p,q,q+inward*w1,p+inward*w0,Coral,.94f,.035f);
            Strip(p,q,q+inward*(w1*.36f),p+inward*(w0*.36f),line,.97f,.85f);
            before=at;
            a=b;
        }
    }

    // A doorway can hide both outer edges and leave only a single working
    // ray. Mark the open side of a cut with short deck-aligned dashes. Never
    // reach across the shadow to the distant endpoint of the next ray.
    private void Cut(int lane)
    {
        float end=field.Reach(lane);
        float left=field.Reach(lane-1),right=field.Reach(lane+1);
        if(end-Mathf.Min(left,right)<=.22f)return;
        var side=Vector3.Cross(Vector3.up,field.Direction(lane));
        for(int i=field.Count(lane)-1;i>0;i-=3)
        {
            float at=field.Distance(lane,i-1);
            bool wallLeft=at>=left,wallRight=at>=right;
            if(at<Near || (!wallLeft && !wallRight))break;
            // An isolated path stays inside the width of the attack's sweep.
            var inset=side*(wallLeft && wallRight?.014f:.028f);
            var low=wallRight?-inset:Vector3.zero;
            var high=wallLeft?inset:Vector3.zero;
            var a=field.Ground(lane,i-1)+Lift;
            var b=field.Ground(lane,i)+Lift;
            var tint=at<=Range*beat.Progress?Shell:Coral;
            Strip(a+low,b+low,b+high,a+high,tint,.93f,.65f);
        }
    }

    private void Arc(float distance,float width,Color color,float opacity,bool broken=false,bool rim=false)
    {
        for(int i=0;i<MantleSector.Rays-1;i++)
        {
            float left=rim?field.Reach(i):distance;
            float right=rim?field.Reach(i+1):distance;
            float min=Mathf.Min(left,right);
            // A short lane beside an open one is a shadow, never a chord.
            if(min<Near+width || Mathf.Abs(left-right)>.22f ||
                !field.Locate(i,left,out var a) || !field.Locate(i+1,right,out var b) ||
                !field.Locate(i,left-width,out var d) || !field.Locate(i+1,right-width,out var c) ||
                !field.Link(i,min,a,b,rim))continue;
            if(broken)
            {
                var tip=(b-a)*.13f;
                var baseLine=(c-d)*.13f;
                a+=tip; b-=tip;
                d+=baseLine; c-=baseLine;
            }
            Strip(a+Lift,b+Lift,c+Lift,d+Lift,color,opacity,broken?opacity*.93f:.021f);
        }
    }

    // A split pearl rim preserves the pupil and follows its vertical bob.
    private void Eye(Vector3 eye)
    {
        float radius=beat.EyeRadius;
        float width=beat.Quiet?.012f:beat.Fired?.021f:.009f+.004f*beat.Progress;
        var center=eye+field.Forward*.082f;
        var glint=Color.Lerp(Current,Shell,beat.Progress);
        for(int side=-1;side<=1;side+=2)
        {
            Vector3 prev=default;
            for(int j=0;j<=12;j++)
            {
                float a=(-68f+136f*j/12f)*Mathf.Deg2Rad;
                var radial=field.Right*(side*.90f*Mathf.Cos(a))+Vector3.up*Mathf.Sin(a);
                if(j>0)
                {
                    float taper=Mathf.Sin((j-.5f)*(Mathf.PI/12f));
                    var p=center+prev*radius;
                    var q=center+radial*radius;
                    Strip(p,q,q+radial*(width*1.75f),p+prev*(width*1.75f),Coral,.78f*taper,0);
                    Strip(p,q,q-radial*(width*taper),p-prev*(width*taper),glint,.98f*taper,.72f*taper);
                }
                prev=radial;
            }
        }
    }
}
