using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shallow, depth-clipped impact volumes. No colliders, quads or persistent gameplay
/// objects are made on the firing path. A moving host carries its own impact or releases it.</summary>
internal sealed class ImpactScars : MonoBehaviour
{
    private struct Stamp
    {
        public Collider host;
        public Vector3 contact, ray;
        public Quaternion roll;
        public float time, radius, thickness, grain;
    }

    private const int Limit=88;
    private const float Life=68;
    private static readonly int Age=Shader.PropertyToID("_Age");
    private readonly Stamp[] stamps=new Stamp[Limit];
    private Material alloy;
    private Mesh volume;
    private Camera lens;
    private int cursor;
    private MaterialPropertyBlock values;
#if UNITY_EDITOR || TIDE_QA
    public int Accepted {get;private set;}
    public int Submitted {get;private set;}
    public bool HideForCheck { get; set; }
#endif

    public static ImpactScars Install(Transform parent,Camera camera)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return null;
        var shader=Resources.Load<Shader>("Presentation/ImpactScar");
        if(!shader || !shader.isSupported)return null;
        var burns=parent.gameObject.AddComponent<ImpactScars>();
        burns.lens=camera;
        burns.volume=MakeSleeve();
        burns.alloy=new Material(shader){name="Thermal abrasion",hideFlags=HideFlags.DontSave};
        burns.values=new MaterialPropertyBlock();
        return burns;
    }

    public void Record(in RaycastHit hit,Vector3 flight,bool heavy,int seed)
    {
        var host=hit.collider;
        if(!host || host.isTrigger || host.gameObject.layer!=RuntimeNavMeshBuilder.GeometryLayer || hit.distance<.14f)return;
        float front=Vector3.Dot(-flight,hit.normal);
        if(front<.2f)return;
        var here=host.transform;
        float t=hit.normal.y>.98f?.072f:host.TryGetComponent<MeshRenderer>(out _)?.57f:.243f;
        // Heads and fire-control panels in front of the collider do not receive damage
        // from the mark. It is purely a visible subset of the already resolved ray.
        t=Mathf.Min(hit.distance*.7f,t/Mathf.Max(.6f,front));
        // A repeatable grain and temperature for each mark. Sorting or reusing
        // another slot must never make an existing scar change shape.
        float grain=(seed*47%89)/89f;
        cursor=(cursor+1)%Limit;
        stamps[cursor]=new Stamp{
            host=host, time=Time.time,contact=here.InverseTransformPoint(hit.point),
            ray=here.InverseTransformDirection(flight),
            roll=Quaternion.AngleAxis(seed*137.50776f,Vector3.forward),
            radius=(heavy?.06f:.0785f)*(.76f+(seed*31%97)*.00487f),thickness=t,grain=grain
        };
#if UNITY_EDITOR || TIDE_QA
        Accepted++;
#endif
    }

    private void LateUpdate()
    {
#if UNITY_EDITOR || TIDE_QA
        Submitted=0;
        if(HideForCheck)return;
#endif
        var display=OperatorCamera.Display(lens);
        if(!display || !display.enabled || !volume || !alloy)return;
        var render=new RenderParams(alloy)
        {
            camera=display, receiveShadows=false,shadowCastingMode=ShadowCastingMode.Off,
            lightProbeUsage=LightProbeUsage.Off,matProps=values
        };
        var eye=display.transform;
        Vector3 forward=eye.forward, origin=eye.position;
        int quality=QualitySettings.GetQualityLevel();
        int budget=quality>=4?Limit:quality<=1?14:36;
        float now=Time.time;
        for(int i=0;i<budget;i++)
        {
            ref var stain=ref stamps[(cursor+Limit-i)%Limit];
            if(!stain.host)continue;
            float age=now-stain.time;
            if(age>=Life || !stain.host.enabled || !stain.host.gameObject.activeInHierarchy)
            {
                stain=default;
                continue;
            }
            var node=stain.host.transform;
            Vector3 ray=node.TransformDirection(stain.ray);
            Vector3 contact=node.TransformPoint(stain.contact);
            Vector3 delta=contact-origin;
            float range2=delta.sqrMagnitude;
            if(range2>28*28 || Vector3.Dot(delta,forward)<-.2f || Vector3.Dot(delta,ray)<0)continue;
            // Cylinder extends back towards the visible plating from its gameplay collider.
            float depth=stain.thickness;
            var middle=contact+ray*((.077f-depth)*.5f);
            var align=Quaternion.LookRotation(ray,Mathf.Abs(ray.y)>.989f?Vector3.right:Vector3.up)*stain.roll;
            float radius=stain.radius;
            var transformWS=Matrix4x4.TRS(middle,align,new Vector3(radius,radius,(depth+.077f)*.5f));
            float fade=Mathf.Clamp01((Life-age)*.38f)*Mathf.Clamp01((784-range2)/460);
            values.SetVector(Age,new Vector4(age,fade,stain.grain,0));
            Graphics.RenderMesh(render,volume,0,transformWS);
#if UNITY_EDITOR || TIDE_QA
            Submitted++;
#endif
        }
    }

    private static Mesh MakeSleeve()
    {
        const int count=12;
        var v=new Vector3[2*count+2];
        int top=count*2,bottom=top+1;
        v[top]=Vector3.back;
        v[bottom]=Vector3.forward;
        var indices=new int[count*12];
        int n=0;
        void Tri(int a,int b,int c){indices[n++]=a;indices[n++]=b;indices[n++]=c;}
        for(int i=0;i<count;i++)
        {
            int j=(i+1)%count;
            float angle=2f*Mathf.PI*i/count;
            var xy=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
            v[i]=xy+Vector3.back;
            v[count+i]=xy+Vector3.forward;
            Tri(top,j,i);Tri(bottom,count+i,count+j);
            Tri(i,j,count+i);Tri(j,count+j,count+i);
        }
        var mesh=new Mesh{name="Contact sleeve",hideFlags=HideFlags.DontSave,vertices=v,triangles=indices};
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    private void OnDestroy()
    {
        if(alloy)Destroy(alloy);
        if(volume)Destroy(volume);
    }
}
