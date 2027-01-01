using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Visual-only latch. Mask bit one is local negative X, bit two is
/// positive X. The encounter owns interactivity and cylinder hit volumes.</summary>
[DisallowMultipleComponent]
public sealed class TideLatchRig : MonoBehaviour
{
    public bool Bound { get; private set; }
    public float Opening { get; private set; }
    public float Travel { get; private set; }
    public int ShatteredMask { get; private set; }
    public Transform Handle { get; private set; }
    public Transform TubeL { get; private set; }
    public Transform TubeR { get; private set; }
    private TideParts.Joint lever;
    private Transform boundModel;
    private Bank left,right;
    private bool received;

    public void Bind(Transform model)
    {
        if (Bound)
        {
            if (boundModel!=model) throw new InvalidOperationException("Latch already bound");
            return;
        }
        var map=new TideParts(transform,model);
        lever=map.Movement("Lever",Vector3.up,Vector3.right);
        Handle=map.Node("Handle");
        TubeL=map.Node("TubeL");
        TubeR=map.Node("TubeR");
        var material=Resources.Load<Material>("RuntimeSprites");
        if (!material) throw new InvalidOperationException("Missing RuntimeSprites");
        var effects=new GameObject("Pressure fracture effects").transform;
        effects.SetParent(transform,false);
        left=new Bank(map,"L",-1,TubeL,effects,material);
        right=new Bank(map,"R",1,TubeR,effects,material);
        Bound=true;
        boundModel=model;
        Apply(0,0);
        received=false;
    }

    public void SetState(float open01,int shatteredMask)
    {
        if (!Bound) return;
        float opened=Mathf.Clamp01(open01);
        int mask=shatteredMask&3;
        if (!received || opened!=Opening || mask!=ShatteredMask) Apply(opened,mask);
        received=true;
    }

    private void Apply(float opened,int mask)
    {
        float arm=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.35f,opened));
        lever.Spin(69f*arm);
        Travel=.538f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,1f,opened));
        // Restoring a saved broken latch must not emit another burst.
        int fresh=received ? mask & ~ShatteredMask : 0;
        left.Set(Travel,(mask&1)!=0,(fresh&1)!=0);
        right.Set(Travel,(mask&2)!=0,(fresh&2)!=0);
        ShatteredMask=mask;
        Opening=opened;
    }

    private void Update()
    {
        if (!Bound || Time.deltaTime<=0f) return;
        Step(Time.deltaTime);
    }

    private void Step(float dt)
    {
        left.Fragments.Step(dt);
        right.Fragments.Step(dt);
    }

#if UNITY_EDITOR || TIDE_QA
    public void StepForProbe(float seconds) => Step(seconds);
#endif

    private void OnDestroy()
    {
        left?.Fragments.Release();
        right?.Fragments.Release();
    }

    private sealed class Bank
    {
        private readonly int side;
        private readonly TideParts.Joint cover;
        private readonly TideParts.Lamp core,glass,split,rupture,indicator;
        internal readonly Burst Fragments;
        internal Bank(TideParts map,string tag,int sign,Transform center,Transform fx,Material material)
        {
            side=sign;
            cover=map.Movement("Shield"+tag,Vector3.right,Vector3.up);
            core=map.Emit("Core"+tag);
            glass=map.Emit("Glass"+tag);
            split=map.Emit("Shard"+tag);
            rupture=map.Emit("Rupture"+tag);
            indicator=map.Emit("Indicator"+tag);
            Fragments=new Burst(fx,material,tag,fx.InverseTransformPoint(center.position),sign);
        }

        internal void Set(float travel,bool broken,bool shatter)
        {
            cover.Slide(side*travel);
            glass.Visible(!broken);
            core.Visible(!broken);
            split.Visible(broken);
            rupture.Visible(broken);
            float phase=Mathf.Clamp01(travel/.538f);
            float hot=.28f+.86f*phase;
            core.Paint(new Color(hot*.85f,hot*.39f,hot*.21f,1f),new Color(.85f,.79f,.74f));
            indicator.Paint(broken ? Color.black :
                new Color(.56f+phase*.95f,.4f+phase*.46f,.18f+phase*.22f,1),
                broken ? new Color(.105f,.12f,.137f) : Color.white);
            if (shatter) Fragments.Start();
            else if (!broken) Fragments.Stop();
        }
    }

    // Captive rims are authored geometry. Flying splinters are one pooled
    // translucent draw per tube. They never block the shot to the other tube.
    private sealed class Burst
    {
        private const int Count=26;
        private readonly Mesh mesh;
        private readonly MeshRenderer surface;
        // Each transparent chip has an inset face and a four-sided bright bevel.
        private const int Verts=8;
        private readonly Vector3[] points=new Vector3[Verts*Count];
        private readonly Color32[] tint=new Color32[Verts*Count];
        private readonly Vector3[] origin=new Vector3[Count],velocity=new Vector3[Count];
        private float age;
        private bool active;

        internal Burst(Transform anchor,Material material,string tag,Vector3 center,int sign)
        {
            var ob=new GameObject("Glass fragments "+tag);
            ob.transform.SetParent(anchor,false);
            mesh=new Mesh {name="Glass breakup "+tag};
            mesh.MarkDynamic();
            var indices=new int[30*Count];
            for (int i=0;i<Count;i++)
            {
                float a=i*2.39996f+sign*.41f;
                float speed=1.05f+1.7f*((i*23)%17)/17f;
                float height=(((i*13)%19)/19f-.5f)*.474f;
                float x=.112f*Mathf.Sin(a);
                origin[i]=center+new Vector3(x,height,Mathf.Sqrt(.159f*.159f-x*x));
                velocity[i]=new Vector3(speed*Mathf.Sin(a),.73f+speed*Mathf.Cos(a),
                    .62f+((i*11)%21)*.121f);
                int start=i*Verts, k=i*30;
                for(int n=0;n<4;n++)
                {
                    int j=start+n,next=start+(n+1)%4;
                    indices[k++]=j; indices[k++]=next; indices[k++]=next+4;
                    indices[k++]=j; indices[k++]=next+4; indices[k++]=j+4;
                }
                indices[k++]=start+4; indices[k++]=start+5; indices[k++]=start+6;
                indices[k++]=start+4; indices[k++]=start+6; indices[k]=start+7;
            }
            mesh.vertices=points;
            mesh.triangles=indices;
            mesh.colors32=tint;
            mesh.uv=new Vector2[Verts*Count];
            mesh.bounds=new Bounds(center+Vector3.forward*.93f,new Vector3(4.6f,5.2f,3.8f));
            ob.AddComponent<MeshFilter>().sharedMesh=mesh;
            surface=ob.AddComponent<MeshRenderer>();
            surface.sharedMaterial=material;
            surface.shadowCastingMode=ShadowCastingMode.Off;
            surface.receiveShadows=false;
            surface.lightProbeUsage=LightProbeUsage.Off;
            surface.reflectionProbeUsage=ReflectionProbeUsage.Off;
            surface.enabled=false;
        }
        internal void Start()
        {
            active=true;
            age=0f;
            surface.enabled=true;
            Step(0f);
        }

        internal void Step(float dt)
        {
            if (!active) return;
            age+=Mathf.Max(0,dt);
            if (age>=.72f) { Stop(); return; }
            for (int i=0;i<Count;i++)
            {
                int first=i*Verts;
                float a=i*1.59f+age*(11.3f+i%7*3.7f);
                float len=.014f+(i%5)*.0073f;
                Vector3 p=origin[i]+velocity[i]*age+Vector3.down*(4.905f*age*age);
                float fade=Mathf.Clamp01((.68f+.02f*(i%3)-age)*5f);
                if(p.y<.02f)
                {
                    p.y=.02f;
                    fade=0f;
                }
                float roll=a*.72f+i*.59f;
                Vector3 axis=new Vector3(Mathf.Cos(a),Mathf.Sin(a),Mathf.Cos(a*.35f)*.72f).normalized;
                Vector3 side=new Vector3(-Mathf.Sin(a),Mathf.Cos(a),0);
                Vector3 binormal=side*Mathf.Cos(roll)+Vector3.Cross(axis,side)*Mathf.Sin(roll);
                Vector3 normal=Vector3.Cross(axis,binormal);
                float glint=Mathf.Pow(Mathf.Abs(Vector3.Dot(normal,new Vector3(.39f,.47f,.79f))),7);
                Vector3 u=axis*len,v=binormal*(len*(.21f+.09f*(i%4)));
                points[first]=p+u-v*.45f;
                points[first+1]=p+u*(.34f-.21f*(i%4))+v;
                points[first+2]=p-u*(.62f+.16f*(i%3))+v*.37f;
                points[first+3]=p-u*.34f-v;
                bool gold=i%9==0;
                Color edge=gold ? new Color(1f,.85f,.52f) : new Color(.78f,.965f,1f);
                Color pane=gold ? new Color(.84f,.49f,.16f) : new Color(.31f,.66f,.83f);
                for(int j=0;j<4;j++)
                {
                    int outer=first+j,inner=outer+4;
                    points[inner]=Vector3.Lerp(p,points[outer],.86f)+normal*.0014f;
                    edge.a=fade*(j==0 || j==3 ? .83f : .43f);
                    tint[outer]=edge;
                    var ray=Color.Lerp(pane,edge,glint);
                    ray.a=fade*(.15f+.61f*glint+.095f*((i+j)%3));
                    tint[inner]=ray;
                }
            }
            mesh.SetVertices(points,0,points.Length,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetColors(tint,0,tint.Length,MeshUpdateFlags.DontRecalculateBounds);
        }

        internal void Stop()
        {
            if (!active) return;
            active=false;
            surface.enabled=false;
        }
        internal void Release() => TideParts.Dispose(mesh);
    }
}
