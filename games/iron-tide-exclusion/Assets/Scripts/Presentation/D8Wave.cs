using UnityEngine;
using UnityEngine.Rendering;

// A transient wave rides the actual surface of the blow. The front of
// every radial spoke fades where it encounters solid cover.
internal sealed class D8Wave : MonoBehaviour
{
    private const int Sectors=60,Columns=5,Count=Sectors*Columns;
    private static readonly float[] Profile={-1.1f,-.368f,-.09f,.025f,.18f};
    private readonly Vector3[] directions=new Vector3[Sectors],vertices=new Vector3[Count*2];
    private readonly Color32[] colours=new Color32[Count*2];
    private readonly float[] clearance=new float[Sectors];
    private Mesh surface;
    private float start,radius,energy;
    private const float Lifetime=.381f;

    internal static void Show(Vector3 at,Vector3 normal,float metres,float energy)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || GameSettings.Current.reducedMotion ||
            MissionDirector.IsGameOver || normal.sqrMagnitude<.5f || metres<=0)return;
        var root=new GameObject("D8 recoil wave");
        root.transform.SetPositionAndRotation(at,Quaternion.FromToRotation(Vector3.up,normal));
        root.AddComponent<D8Wave>().Begin(metres,energy);
    }

    private void Begin(float reach,float power)
    {
        radius=reach;
        energy=Mathf.Clamp01(power);
        start=Time.time;
        var indices=new int[Sectors*(Columns-1)*6*2];
        int cursor=0;
        for(int k=0;k<Sectors;k++)
        {
            float a=k*2*Mathf.PI/Sectors;
            var dir=directions[k]=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            clearance[k]=reach+.18f;
            if(Physics.Raycast(transform.position,transform.TransformDirection(dir),out var hit,reach,
                RuntimeNavMeshBuilder.GeometryMask | 1 | (1<<12),QueryTriggerInteraction.Ignore))
                clearance[k]=Mathf.Max(0,hit.distance-.006f);
            for(int band=0;band<2;band++)
            for(int j=0;j<Columns-1;j++)
            {
                int a0=band*Count+k*Columns+j;
                int b0=band*Count+(k+1)%Sectors*Columns+j;
                indices[cursor++]=a0;indices[cursor++]=b0;indices[cursor++]=a0+1;
                indices[cursor++]=a0+1;indices[cursor++]=b0;indices[cursor++]=b0+1;
            }
        }
        surface=new Mesh{name="D8 pressure and rebound"};
        surface.MarkDynamic();
        surface.vertices=vertices;
        surface.uv=new Vector2[vertices.Length];
        surface.colors32=colours;
        surface.triangles=indices;
        surface.bounds=new Bounds(Vector3.zero,Vector3.one*(2*radius+.4f));
        gameObject.AddComponent<MeshFilter>().sharedMesh=surface;
        var renderer=gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        renderer.lightProbeUsage=LightProbeUsage.Off;
        renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        Paint(0);
    }
    private void Update()
    {
        float age=Time.time-start;
        if(age>=Lifetime || MissionDirector.IsGameOver)Destroy(gameObject);
        else if(Time.deltaTime>0)Paint(age/Lifetime);
    }
    private void Paint(float t)
    {
        for(int band=0;band<2;band++)
        {
            float dt=Mathf.Clamp01((t-.088f*band)*(band==0?1.48f:1.12f));
            float r=Mathf.Lerp(.084f,radius*(band==0?1:.79f),1-(1-dt)*(1-dt));
            float weight=(band==1 && dt<=0?0:1)*(1-Mathf.SmoothStep(0,1,dt))*(.6f+.31f*energy);
            float width=(.096f+.156f*dt)*(.64f+.46f*energy);
            for(int i=0;i<Sectors;i++)
            {
                float high=Mathf.Sin((i*7.0f/Sectors-.61f*dt)*Mathf.PI*2);
                float limit=clearance[i];
                float s=r+width*.08f*high;
                float alpha=weight*Mathf.Clamp01((limit-s)*9f);
                for(int j=0;j<Columns;j++)
                {
                    int k=band*Count+i*Columns+j;
                    float span=Mathf.Clamp(s+width*Profile[j],.001f,Mathf.Max(.001f,limit));
                    vertices[k]=directions[i]*span+Vector3.up*((.009f+.036f*dt)+.018f*high*dt);
                    Color hue=band==0?new Color(.21f,.956f,1f):new Color(1f,.56f,.167f);
                    if(j==2)hue=Color.Lerp(hue,Color.white,.611f);
                    hue.a=alpha*(j==2?.867f:j==3?.46f:j==1?.122f:0)*(band==1?.664f:1);
                    colours[k]=hue;
                }
            }
        }
        surface.vertices=vertices;
        surface.colors32=colours;
    }
    private void OnDestroy(){if(surface)Destroy(surface);}
}
