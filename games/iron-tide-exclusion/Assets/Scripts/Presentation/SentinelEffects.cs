using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One unlit, vertex-coloured batch per firing or collapsing machine. All points
/// are in the actor frame, outside the animated model and its contact probes.
/// </summary>
internal sealed class SentinelEffects
{
    private const int Puffs=13;
    private const int Segments=12;
    internal const float ExhaustTime=1.89f;
    private readonly Transform frame;
    private readonly bool heavy;
    private readonly float phase;
    private readonly MeshRenderer surface;
    private readonly Mesh mesh;
    private readonly Vector3[] points=new Vector3[416];
    private readonly Color32[] colors=new Color32[416];
    private readonly int[] indices=new int[1650];
    private readonly Vector3[] emissions=new Vector3[Puffs];
    private Vector3 right,up,front;
    private int vertex,element,emitted;

    internal SentinelEffects(Transform owner,bool guardian)
    {
        frame=owner;
        heavy=guardian;
        phase=Mathf.Repeat(owner.position.z*3.1f+owner.position.x*4.35f,Mathf.PI*2);
        var sprite=Resources.Load<Material>("RuntimeSprites");
        if (!sprite) throw new InvalidOperationException("No emissive sprite surface");
        var node=new GameObject("Pressure and exhaust");
        node.transform.SetParent(frame,false);
        mesh=new Mesh {name="Sentinel transient batch"};
        mesh.MarkDynamic();
        mesh.vertices=points;
        mesh.colors32=colors;
        mesh.uv=new Vector2[points.Length];
        mesh.bounds=new Bounds(Vector3.zero,new Vector3(4.6f,5.6f,4.6f));
        node.AddComponent<MeshFilter>().sharedMesh=mesh;
        surface=node.AddComponent<MeshRenderer>();
        surface.sharedMaterial=sprite;
        surface.enabled=false;
        surface.shadowCastingMode=ShadowCastingMode.Off;
        surface.receiveShadows=false;
        surface.lightProbeUsage=LightProbeUsage.Off;
        surface.reflectionProbeUsage=ReflectionProbeUsage.Off;
        surface.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
    }

    private void Begin(Transform eye)
    {
        vertex=element=0;
        right=eye ? frame.InverseTransformDirection(eye.right) : Vector3.left;
        up=eye ? frame.InverseTransformDirection(eye.up) : Vector3.up;
        front=-Vector3.Cross(right,up);
    }
    private int Point(Vector3 p,Color c)
    {
        points[vertex]=p;
        colors[vertex]=c;
        return vertex++;
    }
    private void Triangle(int a,int b,int c)
    {
        indices[element++]=a;
        indices[element++]=b;
        indices[element++]=c;
    }
    private void Submit()
    {
        if (element==0) { Hide(); return; }
        mesh.SetVertices(points,0,points.Length,MeshUpdateFlags.DontRecalculateBounds);
        mesh.SetColors(colors,0,colors.Length,MeshUpdateFlags.DontRecalculateBounds);
        mesh.SetTriangles(indices,0,element,0,false);
        surface.enabled=true;
    }
    private Vector3 Radial(float a) => right*Mathf.Cos(a)+up*Mathf.Sin(a);

    // Two nested falloff rings avoid an opaque cutout or a hard rim. Disturb
    // the perimeter for pressure smoke but keep the lens bloom circular.
    private void Halo(Vector3 origin,float radius,Color tint,float swirl=0f,float aspect=1f)
    {
        int center=Point(origin,tint);
        var middle=tint;
        middle.a*=.44f;
        tint.a=0f;
        for(int i=0;i<Segments;i++)
        {
            float a=i*(2*Mathf.PI/Segments);
            float l=radius;
            if(swirl!=0f)
                l*=1f+.13f*Mathf.Sin(3f*a+swirl)+.085f*Mathf.Cos(5f*a-swirl);
            var v=(right*Mathf.Cos(a)+up*(Mathf.Sin(a)*aspect))*l;
            int first=Point(origin+v*.42f,middle);
            Point(origin+v,tint);
            int next=i+1<Segments ? first+2 : center+1;
            Triangle(center,first,next);
            Triangle(first,first+1,next+1);
            Triangle(first,next+1,next);
        }
    }
    private void Streak(Vector3 p,Vector3 v,float width,Color start,Color end)
    {
        Vector3 tangent=Vector3.Cross(front,v).normalized*width;
        int n=Point(p-tangent,start);
        Point(p+tangent,start);
        Point(p+v+tangent*.27f,end);
        Point(p+v-tangent*.27f,end);
        Triangle(n,n+1,n+2);
        Triangle(n,n+2,n+3);
    }

    internal void Energize(Transform eye,Transform bore,float windup,float flash,float clock)
    {
        Begin(eye);
        var center=frame.InverseTransformPoint(bore.position)+front*.012f;
        float scale=heavy ? 1.19f : 1f;
        if(flash>0)
        {
            // A hot bloom and rapidly collapsing flare stay on the shot barrel.
            float k=Mathf.Sqrt(flash);
            Halo(center,.335f*scale*k,new Color(1f,.24f,.035f,.81f*k));
            for(int i=0;i<7;i++)
            {
                float a=i*(2*Mathf.PI/7)+phase+clock*1.3f;
                Streak(center,Radial(a)*((i%3==0?.255f:.176f)*k*scale),.025f*k,
                    new Color(1f,.95f,.67f,.96f),new Color(1f,.38f,.065f,0f));
            }
            Halo(center,.106f*scale*k,new Color(1f,1f,.91f,1f));
        }
        else
        {
            float k=Mathf.SmoothStep(0,1,windup);
            float pulse=.5f+.5f*Mathf.Sin(15f*clock+phase);
            float r=(.097f+.102f*k+.023f*pulse)*scale;
            Halo(center,r*1.32f,new Color(1f,.17f,.025f,.3f+.55f*k));
            // Three bent filaments converge on the active bore before release.
            for(int i=0;i<3;i++)
            {
                float a=phase+clock*3.2f+i*2f*Mathf.PI/3;
                const int sections=5;
                for(int j=0;j<sections;j++)
                {
                    float f=(float)j/sections;
                    var from=Radial(a+f*.91f)*(r*(.99f-.73f*f));
                    var to=Radial(a+(f+.2f)*.91f)*(r*(.99f-.73f*(f+.2f)));
                    var c=new Color(1f,.41f+.44f*f,.07f+.29f*f,.28f+.63f*k);
                    Streak(center+from,(to-from)*1.12f,.005f+.009f*k,c,c);
                }
            }
            Halo(center,(.031f+.063f*k)*scale,new Color(1f,.91f,.61f,.8f+.2f*k));
        }
        Submit();
    }

    internal void Exhaust(Transform eye,Vector3 emitter,float elapsed)
    {
        if(elapsed>=ExhaustTime) { Hide(); return; }
        Begin(eye);
        // Only record the emission point when a puff starts. Earlier puffs
        // keep rising in place while the broken body falls and rolls away.
        Vector3 source=frame.InverseTransformPoint(emitter);
        int count=Mathf.Min(Puffs,1+Mathf.FloorToInt(elapsed/.074f));
        while(emitted<count) emissions[emitted++]=source;
        for(int i=0;i<count;i++)
        {
            float t=elapsed-.074f*i;
            float a=phase+i*2.39996f;
            float life=.73f+.09f*(i%4);
            if(t<0f || t>=life) continue;
            float u=t/life;
            float size=(heavy?.143f:.112f)+u*(.264f+.024f*(i%3));
            float drift=(.06f+.14f*u)*Mathf.Sin(a+u*3.5f)+.15f*u*u;
            Vector3 p=emissions[i]+new Vector3(drift,t*(.91f+.084f*(i%5)),
                Mathf.Cos(a+u*3.1f)*(.08f+.085f*u));
            float alpha=Mathf.SmoothStep(0f,1f,u*7.2f)*(1f-u);
            var smoke=Color.Lerp(new Color(.085f,.091f,.105f),new Color(.68f,.71f,.76f),u);
            if(i<3) smoke=Color.Lerp(smoke,new Color(.56f,.25f,.097f),Mathf.Clamp01(1f-u*3.8f));
            smoke.a=alpha*(i%3==0?.85f:.72f);
            Halo(p,size,smoke,a+4f*u,.79f+.53f*u);
        }
        if(elapsed<.55f)
        {
            for(int i=0;i<14;i++)
            {
                float a=phase+i*2.39996f;
                float t=elapsed-(i%4)*.016f;
                float fade=Mathf.Clamp01(1f-t/(.29f+.063f*(i%5)));
                if(t<0f || fade<=0f) continue;
                float speed=1.2f+.32f*(i%6);
                var v=new Vector3(speed*Mathf.Sin(a),1f+speed*Mathf.Cos(a),.7f+.44f*Mathf.Cos(a*3));
                var p=emissions[0]+t*v+Vector3.down*(4.905f*t*t);
                if(p.y< -1.06f) continue;
                Streak(p,(v-Vector3.up*(9.81f*t))*(-.052f),.0095f*Mathf.Sqrt(fade),
                    new Color(1f,.93f,.62f,fade),new Color(1f,.34f,.035f,0));
            }
        }
        Submit();
    }

    internal void Hide() { if(surface.enabled) surface.enabled=false; }
    internal void Release()
    {
        if (!mesh) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
        else UnityEngine.Object.DestroyImmediate(mesh);
    }
}
