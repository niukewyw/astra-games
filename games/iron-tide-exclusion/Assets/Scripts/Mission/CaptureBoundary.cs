using UnityEngine;
using UnityEngine.Rendering;

internal sealed class CaptureBoundary : MonoBehaviour
{
    private Material field;
    private Mesh fieldMesh;
    private static readonly int Status=Shader.PropertyToID("_Status");
    private static readonly int Sector=Shader.PropertyToID("_Sector");
    private MaterialPropertyBlock values;
    private MeshRenderer marker;
    internal Transform Datum {get;private set;}

    internal static CaptureBoundary Create(Transform root)
    {
        var go=new GameObject("Capture boundary");
        go.transform.SetParent(root,false);
        var boundary=go.AddComponent<CaptureBoundary>();
        var template=Resources.Load<GameObject>("Station/ControlPlate");
        if(!template)throw new System.InvalidOperationException("Missing capture plate");
        boundary.Datum=Instantiate(template,go.transform,false).transform;
        boundary.values=new MaterialPropertyBlock();
        boundary.marker=boundary.Datum.GetComponentInChildren<MeshRenderer>(true);
        if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)boundary.Build();
        return boundary;
    }
    private void Build()
    {
        var shader=Resources.Load<Shader>("Presentation/CaptureZone");
        if(!shader || !shader.isSupported)throw new System.InvalidOperationException("Missing arena boundary shader");
        field=new Material(shader){hideFlags=HideFlags.DontSave};
        const int n=96;
        var vertices=new Vector3[1+2*(n+1)];
        var indices=new int[n*9];
        for(int i=0;i<=n;++i)
        {
            float angle=i*(2*Mathf.PI/n);
            Vector3 rim=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*ArenaRules.Radius;
            int a=1+2*i;
            vertices[a]=rim;
            vertices[a+1]=rim+Vector3.up*.54f;
            if(i==n)break;
            int t=i*9;
            indices[t]=0;indices[t+1]=a;indices[t+2]=a+2;
            indices[t+3]=a;indices[t+4]=a+1;indices[t+5]=a+2;
            indices[t+6]=a+2;indices[t+7]=a+1;indices[t+8]=a+3;
        }
        fieldMesh=new Mesh{name="Projected command circle",hideFlags=HideFlags.DontSave};
        fieldMesh.vertices=vertices;
        fieldMesh.triangles=indices;
        gameObject.AddComponent<MeshFilter>().sharedMesh=fieldMesh;
        var renderer=gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=field;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        renderer.lightProbeUsage=LightProbeUsage.Off;
    }
    internal void Place(Vector3 floor,int sector)
    {
        // Keep gameplay centred on the navigation anchor. The visible body
        // sits on actual paving, including the upper deck of the tidal well.
        var travel=floor-Datum.position;
        float bearing=sector==0?0:Mathf.Round(Mathf.Atan2(travel.x,travel.z)*Mathf.Rad2Deg/90f)*90;
        transform.position=floor+Vector3.up*.046f;
        if(Physics.Raycast(floor+Vector3.up*.23f,Vector3.down,out var hit,.50f,
               RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore) && hit.normal.y>.98f)
            floor.y=hit.point.y;
        Datum.SetPositionAndRotation(floor,Quaternion.Euler(0,bearing,0));
        values.SetVector(Sector,sector==0?new Vector4(1,0,0,0):sector==1?new Vector4(0,1,0,0):new Vector4(0,0,1,0));
        Refresh(0,false,false);
    }
    internal void Refresh(float fraction,bool inside,bool opposed)
    {
        var state=new Vector4(fraction,inside?1:0,opposed?1:0,GameSettings.Current.reducedMotion?0:Time.time);
        if(field)field.SetVector(Status,state);
        values.SetVector(Status,state);
        marker.SetPropertyBlock(values);
    }
    private void OnDestroy(){if(fieldMesh)Destroy(fieldMesh);if(field)Destroy(field);}
}
