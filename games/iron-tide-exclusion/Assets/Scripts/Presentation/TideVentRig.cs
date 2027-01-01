using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Presentation for a three-outlet purge valve. The encounter owns
/// its cycle, damage and collider. Every moving part uses the wall basis.</summary>
[DisallowMultipleComponent]
public sealed class TideVentRig : MonoBehaviour
{
    public bool Bound { get; private set; }
    public float Opening { get; private set; }
    public float Pressure { get; private set; }
    public float Flow { get; private set; }
    public Transform WarningSource { get; private set; }
    public Transform Impact { get; private set; }
    public Transform JetL { get; private set; }
    public Transform JetC { get; private set; }
    public Transform JetR { get; private set; }

    private TideParts.Joint high,low,gauge;
    private readonly TideParts.Joint[] fans=new TideParts.Joint[3];
    private TideParts.Lamp alarm,side,coil;
    private readonly Vector3[] outlets=new Vector3[3];
    private float clock,spin,blink;
    private Transform boundModel;
    private Light glow;
    private Plume fog;
    private Border guide;
    private Camera view;

    public void Bind(Transform model)
    {
        if (Bound)
        {
            if (model!=boundModel) throw new InvalidOperationException("Vent already bound");
            return;
        }
        var map=new TideParts(transform,model);
        high=map.Movement("GateUpper");
        low=map.Movement("GateLower");
        gauge=map.Movement("GaugeNeedle");
        fans[0]=map.Movement("ImpellerL");
        fans[1]=map.Movement("ImpellerC");
        fans[2]=map.Movement("ImpellerR");
        alarm=map.Emit("Alarm");
        side=map.Emit("WarningStrips");
        coil=map.Emit("HotCoils");
        WarningSource=map.Node("WarningSource");
        Impact=map.Node("Impact");
        JetL=map.Node("JetL");
        JetC=map.Node("JetC");
        JetR=map.Node("JetR");
        outlets[0]=transform.InverseTransformPoint(JetL.position);
        outlets[1]=transform.InverseTransformPoint(JetC.position);
        outlets[2]=transform.InverseTransformPoint(JetR.position);
        var effects=new GameObject("Pressure effects").transform;
        effects.SetParent(transform,false);
        glow=new GameObject("Alarm reflection").AddComponent<Light>();
        glow.transform.SetParent(effects,false);
        glow.transform.localPosition=transform.InverseTransformPoint(WarningSource.position)+Vector3.forward*.34f;
        glow.type=LightType.Point;
        glow.shadows=LightShadows.None;
        glow.renderMode=LightRenderMode.ForceVertex;
        glow.cullingMask=~(1<<PrismRig.Layer);
        glow.range=2.31f;
        glow.enabled=false;
        var sprite=Resources.Load<Material>("RuntimeSprites");
        if (!sprite) throw new InvalidOperationException("Missing RuntimeSprites");
        fog=new Plume(effects,sprite);
        guide=new Border(effects,sprite);
        view=PlayerController.Instance ? PlayerController.Instance.PlayerCamera : Camera.main;
        boundModel=model;
        Bound=true;
        Apply(0f,0f,0f);
    }

    public void SetCycle(float charge01,float jet01)
    {
        if (!Bound || (Application.isPlaying && Time.timeScale==0f)) return;
        Apply(charge01,jet01,Time.deltaTime);
    }

#if UNITY_EDITOR || TIDE_QA
    public void SeekForProbe(float charge,float jet,float seconds) => Apply(charge,jet,seconds);
#endif

    private void Apply(float charge,float jet,float seconds)
    {
        charge=Mathf.Clamp01(charge);
        Flow=Mathf.Clamp01(jet);
        bool releasing=Flow>0;
        bool warning=charge>0 && !releasing;
        float dt=Mathf.Max(seconds,0f);
        clock=Mathf.Repeat(clock+dt,120f);
        blink=Mathf.Repeat(blink+dt*(1.35f+charge*1.25f),1f);
        Pressure=releasing ? Mathf.Max(charge,.82f+.18f*Flow) : charge;
        float pressureWave=releasing ? 1.6f*Mathf.Sin(clock*32f) : .63f*charge*Mathf.Sin(clock*24f);
        gauge.Spin(-130f+260f*Pressure+pressureWave);
        float aperture=releasing ? 1f : .46f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,1f,charge));
        // No gas persists in a safe interval. The doors may still retract.
        Opening=Mathf.Max(aperture,Opening-4.4f*dt);
        high.Slide(.318f*Opening);
        low.Slide(-.318f*Opening);
        spin=Mathf.Repeat(spin+dt*(165f*Opening+331f*Pressure+225f*Flow),360f);
        for (int i=0;i<3;i++) fans[i].Spin((i==1 ? -1f : 1f)*spin);
        float strobe=.5f-.5f*Mathf.Cos(2f*Mathf.PI*blink);
        float power=releasing ? 1.78f+.28f*Mathf.Sin(clock*18f) :
            warning ? .38f+2.14f*strobe : .035f;
        alarm.Paint(new Color(power,power*.53f,power*.21f,1));
        side.Paint(new Color(power*.93f,power*.46f,power*.19f,1));
        float heat=releasing ? 3.1f+Flow : charge*charge*1.65f;
        coil.Paint(new Color(heat,heat*.62f,heat*.42f,1f));
        glow.enabled=warning || releasing;
        glow.color=releasing ? new Color(1f,.245f,.055f) : new Color(1f,.57f,.095f);
        glow.intensity=power*.45f;
        guide.Show(charge,Flow,clock);
        if (!releasing) { fog.Hide(); return; }
        if (!view && PlayerController.Instance) view=PlayerController.Instance.PlayerCamera;
        Vector3 right=view ? transform.InverseTransformDirection(view.transform.right) : Vector3.right;
        Vector3 up=view ? transform.InverseTransformDirection(view.transform.up) : Vector3.up;
        fog.Show(outlets,transform.InverseTransformPoint(Impact.position).z,Flow,clock,right,up);
    }

    private void OnDestroy()
    {
        fog?.Release();
        guide?.Release();
    }

    // A pooled dynamic mesh for each material pass. Fixed capacity and bounds
    // avoid per-particle objects, per-frame allocations and collider side effects.
    private abstract class Batch
    {
        protected readonly Mesh mesh;
        protected readonly MeshRenderer draw;
        protected readonly Vector3[] points;
        protected readonly Color32[] tints;
        protected int used;
        protected Batch(Transform host,Material material,int quads,string name)
        {
            var ob=new GameObject(name);
            ob.transform.SetParent(host,false);
            draw=ob.AddComponent<MeshRenderer>();
            draw.sharedMaterial=material;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.receiveShadows=false;
            draw.lightProbeUsage=LightProbeUsage.Off;
            draw.reflectionProbeUsage=ReflectionProbeUsage.Off;
            draw.enabled=false;
            mesh=new Mesh {name=name};
            mesh.MarkDynamic();
            points=new Vector3[quads*4];
            tints=new Color32[quads*4];
            var uv=new Vector2[quads*4];
            var indices=new int[quads*6];
            for(int i=0;i<quads;i++)
            {
                int a=i*4,b=i*6;
                uv[a]=Vector2.zero; uv[a+1]=Vector2.right; uv[a+2]=Vector2.one; uv[a+3]=Vector2.up;
                indices[b]=a; indices[b+1]=a+1; indices[b+2]=a+2;
                indices[b+3]=a; indices[b+4]=a+2; indices[b+5]=a+3;
            }
            mesh.vertices=points;
            mesh.uv=uv;
            mesh.colors32=tints;
            mesh.triangles=indices;
            mesh.bounds=new Bounds(new Vector3(0,1,2.36f),new Vector3(3.2f,3.1f,5.4f));
            ob.AddComponent<MeshFilter>().sharedMesh=mesh;
        }
        protected void Card(Vector3 center,Vector3 u,Vector3 v,Color tint)
        {
            Color32 color=tint;
            points[used]=center-u-v;
            points[used+1]=center+u-v;
            points[used+2]=center+u+v;
            points[used+3]=center-u+v;
            tints[used]=tints[used+1]=tints[used+2]=tints[used+3]=color;
            used+=4;
        }
        protected void Flush()
        {
            mesh.SetVertices(points,0,used,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetColors(tints,0,used,MeshUpdateFlags.DontRecalculateBounds);
            if (!draw.enabled) draw.enabled=true;
        }
        internal void Hide() { if (draw.enabled) draw.enabled=false; }
        internal virtual void Release() => TideParts.Dispose(mesh);
    }

    private sealed class Border : Batch
    {
        // The outside edges align with the two side faces of the damage volume.
        internal Border(Transform host,Material m) : base(host,m,36,"Pressure boundary") { }
        internal void Show(float pressure,float flow,float t)
        {
            if (pressure==0 && flow==0) { Hide(); return; }
            used=0;
            bool jet=flow>0;
            for(int lane=-1;lane<=1;lane+=2)
            {
                var tint=jet ? new Color(1f,.29f,.055f,.88f) : new Color(1f,.74f,.22f,.72f);
                Card(new Vector3(lane*1.013f,.017f,2.365f),Vector3.right*.007f,Vector3.forward*2.195f,tint);
                for(int j=0;j<17;j++)
                {
                    float phase=Mathf.Repeat(j*.19f-t*(jet ? 1.78f : .74f),1f);
                    tint.a=.32f+.66f*phase;
                    var u=new Vector3(-lane*.033f,0,.031f);
                    Card(new Vector3(lane*.968f,.018f,.36f+.248f*j),u,Vector3.forward*.047f,tint);
                }
            }
            Flush();
        }
    }

    private sealed class Plume : Batch
    {
        private static Texture2D vapor;
        private static int clients;
        private const int Puffs=14, Streaks=6, Eddies=6;
        internal Plume(Transform host,Material m) :
            base(host,m,3*(Puffs+Streaks+Eddies),"Purge mist")
        {
            if (!vapor) vapor=BuildCloud();
            clients++;
            var property=new MaterialPropertyBlock();
            property.SetTexture("_MainTex",vapor);
            draw.SetPropertyBlock(property);
        }

        private static Texture2D BuildCloud()
        {
            const int size=128;
            var map=new Texture2D(size,size,TextureFormat.RGBA32,true)
            {
                name="Condensed steam",
                wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear
            };
            var values=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float u=(x+.5f)/size,v=(y+.5f)/size;
                float dx=2*u-1,dy=2*v-1;
                float r=Mathf.Sqrt(dx*dx+dy*dy);
                float w=2.6f*Mathf.PerlinNoise(12+u*3f,v*3f);
                float a=Mathf.PerlinNoise(w+u*5.2f,4.9f+v*5.2f);
                float b=Mathf.PerlinNoise(v*11.1f,2.3f+u*11.1f+w);
                float c=Mathf.PerlinNoise(3.6f+u*27f,1.1f+v*27f);
                float density=Mathf.Clamp01((a*.58f+b*.29f+c*.13f-.32f)*2.35f+.32f);
                float edge=Mathf.SmoothStep(0,1,Mathf.Clamp01((1f-r)*1.7f));
                values[y*size+x]=new Color32(255,255,255,(byte)(255*density*edge*edge));
            }
            map.SetPixels32(values);
            map.Apply(true,true);
            return map;
        }

        internal void Show(Vector3[] outlets,float depth,float strength,float t,Vector3 right,Vector3 up)
        {
            used=0;
            Vector3 normal=Vector3.Cross(right,up);
            Vector3 broad=Vector3.Cross(normal,Vector3.forward);
            broad=broad.sqrMagnitude<.001f ? right : broad.normalized;
            float opacity=.42f+.58f*strength;
            for(int lane=0;lane<3;lane++)
            {
                Vector3 source=outlets[lane];
                float distance=depth-source.z;
                // A continuous hot centerline connects the exit to the opposite
                // wall even on the first damaging frame. Condensation rolls over it.
                for(int j=0;j<Streaks;j++)
                {
                    float s=(j+.5f)/Streaks;
                    var c=source+Vector3.forward*(distance*s);
                    c.y+=Mathf.Sin(t*14.7f+j*3f+lane)*.044f;
                    Card(c,Vector3.forward*(distance*.15f),broad*(.227f+.092f*s),
                        new Color(1f,.73f+s*.2f,.46f+s*.42f,(.61f-.34f*s)*opacity));
                }
                for(int j=0;j<Puffs;j++)
                {
                    float a=j*2.39996f+lane*1.14f;
                    float phase=Mathf.Repeat(t*1.73f+(j+.15f*lane)/Puffs,1f);
                    float s=phase*(1.51f-.51f*phase);
                    float ang=a+t*(j%2==0 ? 1.73f : -1.21f);
                    float cs=Mathf.Cos(ang),sn=Mathf.Sin(ang);
                    float radius=(.277f+.26f*s)*(.94f+.12f*Mathf.Sin(a+t));
                    var c=source+Vector3.forward*(distance*s);
                    c.x+=Mathf.Sin(a+t*6.4f)*(.045f+s*.077f);
                    c.y+=Mathf.Cos(a-t*3.6f)*(.115f+s*.147f)+.13f*s*s;
                    Vector3 u=(right*cs+up*sn)*radius;
                    Vector3 v=(up*cs-right*sn)*radius*1.06f;
                    float fade=Mathf.Clamp01(Mathf.Min(phase,1-phase)*10f);
                    var color=Color.Lerp(new Color(1f,.82f,.59f),new Color(.75f,.87f,.96f),s);
                    color.a=opacity*fade*(.56f-.18f*s);
                    Card(c,u,v,color);
                }
                // Low velocity wall boil with vertical rather than axial travel.
                for(int j=0;j<Eddies;j++)
                {
                    float s=Mathf.Repeat(t*.97f+(j+.37f*lane)/Eddies,1f);
                    float a=j*1.63f+t*2.6f;
                    float r=.26f+s*.29f;
                    var c=new Vector3(source.x+.14f*Mathf.Sin(a),
                        source.y+.17f*Mathf.Cos(a)+s*s*1.09f,depth-.19f-.23f*s);
                    Card(c,right*r,up*r,new Color(.78f,.88f,.96f,.52f*Mathf.Sin(s*Mathf.PI)*opacity));
                }
            }
            Flush();
        }

        internal override void Release()
        {
            base.Release();
            if (--clients==0) { TideParts.Dispose(vapor); vapor=null; }
        }
    }
}

// FBX pre-rotations and unit roots can differ between exporters. Resolve
// rotations and displacements from the corrected wall frame once at binding.
internal sealed class TideParts
{
    private readonly Transform wall;
    private readonly Dictionary<string,Transform> nodes=new Dictionary<string,Transform>(32);
    internal TideParts(Transform root,Transform model)
    {
        if (!root || !model || (model!=root && !model.IsChildOf(root))) throw new ArgumentException("Expected mounted model");
        wall=root;
        foreach(var child in model.GetComponentsInChildren<Transform>(true))
            if (!nodes.ContainsKey(child.name)) nodes.Add(child.name,child);
    }
    internal Transform Node(string name)
    {
        if (nodes.TryGetValue(name,out var node)) return node;
        throw new InvalidOperationException("Missing pressure part "+name);
    }
    internal Joint Movement(string key) => new Joint(Node(key),wall,Vector3.up,Vector3.forward);
    internal Joint Movement(string key,Vector3 move,Vector3 turn) => new Joint(Node(key),wall,move,turn);
    internal Lamp Emit(string key) => new Lamp(Node(key+"_Mesh").GetComponent<Renderer>());

    internal readonly struct Joint
    {
        private readonly Transform node;
        private readonly Vector3 origin,direction,axis;
        private readonly Quaternion home;
        internal Joint(Transform t,Transform frame,Vector3 move,Vector3 turn)
        {
            node=t;
            origin=t.localPosition;
            home=t.localRotation;
            axis=t.InverseTransformDirection(frame.TransformDirection(turn));
            direction=t.parent.InverseTransformVector(frame.TransformVector(move));
        }
        internal void Slide(float m) => node.localPosition=origin+direction*m;
        internal void Spin(float angle) => node.localRotation=home*Quaternion.AngleAxis(angle,axis);
    }

    internal sealed class Lamp
    {
        private readonly Renderer surface;
        private readonly MaterialPropertyBlock block;
        private readonly int emission;
        private readonly int albedo;
        private Color previous,previousBase;
        internal Lamp(Renderer target)
        {
            if (!target) throw new InvalidOperationException("Missing pressure lens");
            surface=target;
            block=new MaterialPropertyBlock();
            emission=Shader.PropertyToID("_EmissionColor");
            albedo=Shader.PropertyToID("_Color");
            previous=Color.clear;
        }
        internal void Paint(Color tint) => Paint(tint,Color.white);
        internal void Paint(Color tint,Color body)
        {
            if (previous==tint && previousBase==body) return;
            previous=tint;
            previousBase=body;
            block.SetColor(albedo,body);
            block.SetColor(emission,tint);
            surface.SetPropertyBlock(block);
        }
        internal void Visible(bool active) => surface.forceRenderingOff=!active;
    }

    internal static void Dispose(UnityEngine.Object asset)
    {
        if (!asset) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(asset);
        else UnityEngine.Object.DestroyImmediate(asset);
    }
}
