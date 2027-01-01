using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Light suspended in the air below a louver. Rasterize the exit face only.
/// A world camera supplies opaque depth, including the units that cross the shaft.</summary>
public sealed class WorkMist : MonoBehaviour
{
    private Material scatter;
    private Mesh segment;
    private MeshRenderer volume;
    private int previous=-1;

    public static void Attach(Light lamp,Vector3 along,float halfLength,float strength,float length)
    {
        if(!Application.isPlaying || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
#if UNITY_EDITOR || TIDE_QA
        if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-clearair")>=0)return;
#endif
        var shader=Resources.Load<Shader>("Presentation/WorkMist");
        if(!shader || !shader.isSupported)return;
        var shaft=new GameObject("Work light scatter").AddComponent<WorkMist>();
        shaft.transform.SetParent(lamp.transform,false);
        Vector3 forward=lamp.transform.forward;
        Vector3 normal=Vector3.Cross(forward,along);
        shaft.transform.rotation=Quaternion.LookRotation(forward,normal);
        shaft.Initialize(lamp,shader,halfLength,strength,length);
    }

    private void Initialize(Light lamp,Shader shader,float width,float strength,float length)
    {
        float slope=Mathf.Tan(lamp.spotAngle*.5f*Mathf.Deg2Rad)*.73f;
        segment=BuildFrustum(width,.116f,slope,length);
        gameObject.AddComponent<MeshFilter>().sharedMesh=segment;
        scatter=new Material(shader){name="Dust in the work lights",hideFlags=HideFlags.DontSave};
        scatter.SetColor("_Tint",Color.Lerp(lamp.color,Color.white,.18f));
        scatter.SetVector("_Profile",new Vector4(width,.116f,slope,length));
        scatter.SetFloat("_Strength",strength);
        volume=gameObject.AddComponent<MeshRenderer>();
        volume.shadowCastingMode=ShadowCastingMode.Off;
        volume.receiveShadows=false;
        volume.reflectionProbeUsage=ReflectionProbeUsage.Off;
        volume.lightProbeUsage=LightProbeUsage.Off;
        volume.sharedMaterial=scatter;
        Update();
    }

    private void Update()
    {
        int quality=QualitySettings.GetQualityLevel();
        if(quality==previous)return;
        previous=quality;
        volume.enabled=quality>=3;
    }
    private void OnDestroy()
    {
        if(scatter)Destroy(scatter);
        if(segment)Destroy(segment);
    }

    private static Mesh BuildFrustum(float halfWidth,float halfHeight,float slope,float length)
    {
        const int sides=24;
        var points=new Vector3[sides*2+2];
        var triangles=new int[sides*12];
        int index=0;
        int top=sides*2,foot=top+1;
        points[foot]=new Vector3(0,0,length);
        void Tri(int a,int b,int c)
        {
            triangles[index++]=a;
            triangles[index++]=b;
            triangles[index++]=c;
        }
        for(int i=0;i<sides;i++)
        {
            int j=(i+1)%sides;
            float a=i*Mathf.PI*2f/sides;
            float x=Mathf.Cos(a),y=Mathf.Sin(a);
            points[i]=new Vector3(x*halfWidth,y*halfHeight,0);
            points[sides+i]=new Vector3(x*(halfWidth+length*slope),y*(halfHeight+length*slope),length);
            Tri(top,j,i);
            Tri(foot,sides+i,sides+j);
            Tri(i,j,sides+i);
            Tri(j,sides+j,sides+i);
        }
        var mesh=new Mesh{name="Louver light volume",hideFlags=HideFlags.DontSave,vertices=points,triangles=triangles};
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }
}
