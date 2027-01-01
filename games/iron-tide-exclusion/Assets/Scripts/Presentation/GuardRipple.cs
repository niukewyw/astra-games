using UnityEngine;
using UnityEngine.Rendering;

// A widening pressure front and the fainter return behind it. Moving only
// along a fixed ray would give the same silhouette at the eye at every depth.
// This is purely visual. T6Counter resolves the entire attack at release.
internal sealed class GuardRipple : MonoBehaviour
{
    internal const float Life=.315f;
    private const int Count=88,Width=6,Bands=2;
    private const int Span=Count*Width;
    private readonly Vector3[] points=new Vector3[Span*Bands];
    private readonly Color32[] colors=new Color32[Span*Bands];
    private readonly Vector2[] radial=new Vector2[Count];
    private static readonly float[] Profile={-5.8f,-1.46f,-.35f,.11f,.84f,3.2f};
    private static readonly Color[] Light={
        new Color(.08f,.48f,.44f,0),new Color(.1f,.82f,.61f,.22f),
        new Color(.32f,1,.75f,.58f),new Color(.834f,1,.88f,.92f),
        new Color(.18f,1,.79f,.25f),new Color(.23f,.73f,.68f,0)};
    private Mesh sheet;
    private float start,slope,width;

    public static void Show(Ray aim,int power,Vector3 up)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || GameSettings.Current.reducedMotion ||
           MissionDirector.IsGameOver || power<=0)return;
        var wave=new GameObject("T6 pressure front").AddComponent<GuardRipple>();
        wave.Begin(aim,power,up);
    }

    private void Begin(Ray aim,int power,Vector3 up)
    {
        start=Time.time;
        slope=T6Guard.Cone(power)*Mathf.Deg2Rad;
        width=.006f+.00072f*power;
        transform.SetPositionAndRotation(aim.origin,Quaternion.LookRotation(aim.direction,up));
        var indices=new int[Count*(Width-1)*6*Bands];
        int n=0;
        for(int i=0;i<Count;i++)
        {
            float a=(2*Mathf.PI/Count)*i;
            radial[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            for(int band=0;band<Bands;band++)
                for(int j=0;j<Width-1;j++)
                {
                    int a0=band*Span+i*Width+j;
                    int a1=band*Span+((i+1)%Count)*Width+j;
                    indices[n++]=a0;indices[n++]=a1;indices[n++]=a0+1;
                    indices[n++]=a0+1;indices[n++]=a1;indices[n++]=a1+1;
                }
        }
        sheet=new Mesh {name="T6 bow and afterflow"};
        sheet.MarkDynamic();
        sheet.vertices=points;
        sheet.colors32=colors;
        sheet.uv=new Vector2[points.Length];
        sheet.triangles=indices;
        sheet.bounds=new Bounds(Vector3.forward*(T6Guard.Reach*.5f),Vector3.one*(T6Guard.Reach*1.28f));
        gameObject.AddComponent<MeshFilter>().sharedMesh=sheet;
        var surface=gameObject.AddComponent<MeshRenderer>();
        surface.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
        surface.shadowCastingMode=ShadowCastingMode.Off;
        surface.receiveShadows=false;
        surface.lightProbeUsage=LightProbeUsage.Off;
        surface.reflectionProbeUsage=ReflectionProbeUsage.Off;
        surface.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        Paint(0);
    }

    private void OnDestroy()
    {
        if(sheet)Destroy(sheet);
    }

    private void Update()
    {
        float t=(Time.time-start)/Life;
        if(t>=1 || MissionDirector.IsGameOver || GameSettings.Current.reducedMotion)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        if(Time.deltaTime>0)Paint(t);
    }

    // Values are normalised lifetime and fraction of the strike's half angle.
    internal static float Spread(float t,bool echo)
    {
        float left=1-Mathf.Clamp01(t);
        return echo?.115f+.84f*(1-left*left):.19f+.81f*(1-left*left*left);
    }

    private void Paint(float t)
    {
        Vector3 origin=transform.position;
        Quaternion axis=transform.rotation;
        float left=1-t,fade=left*left;
        for(int band=0;band<Bands;band++)
        {
            bool echo=band>0;
            float reach=Mathf.Lerp(.57f,T6Guard.Reach,1-fade)*(echo?.78f:1);
            float extent=slope*Spread(t,echo);
            float ribbon=width*(echo?.59f:1)*(.79f+.445f*t);
            for(int i=0;i<Count;i++)
            {
                float a=(2*Mathf.PI/Count)*i;
                float ridge=Mathf.Sin(4*a-6*t+.63f*band);
                float flow=Mathf.Sin(11*a+7*t)*.16f+Mathf.Sin(3*a-4*t)*.25f;
                float polar=extent*(1+.034f*ridge+.037f*flow);
                Vector2 r=radial[i];
                float s=Mathf.Sin(polar),c=Mathf.Cos(polar);
                var normal=new Vector3(r.x*s,r.y*s,c);
                var tangent=new Vector3(r.x*c,r.y*c,-s);
                float radius=reach*(.982f+.016f*ridge);
                float alpha=fade*(echo?.62f:.92f)*(.78f+flow);
                // Melt the crest into the surface. A spoke never gets moved
                // to the far side of the obstacle as the front travels on.
                if(Physics.Raycast(origin,axis*normal,out var hit,radius+.06f,
                    PlayerController.QueryMask,QueryTriggerInteraction.Ignore))
                {
                    alpha*=Mathf.Clamp01(1+(hit.distance-radius)/(.14f+radius*.15f));
                    radius=Mathf.Max(0,hit.distance-.062f);
                }
                int index=band*Span+i*Width;
                for(int j=0;j<Width;j++)
                {
                    float offset=ribbon*Profile[j];
                    points[index+j]=radius*(normal*(1-.5f*offset*offset)+tangent*offset);
                    Color shade=Light[j];
                    shade.a*=alpha;
                    colors[index+j]=shade;
                }
            }
        }
        sheet.SetVertices(points,0,points.Length,MeshUpdateFlags.DontRecalculateBounds);
        sheet.SetColors(colors,0,colors.Length,MeshUpdateFlags.DontRecalculateBounds);
    }
}
