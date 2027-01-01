using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Collision ramps are continuous. Resolve the visible support locally
/// without changing the controller, navigation or collision mesh.</summary>
internal readonly struct OperatorFooting
{
    internal readonly Vector3 Point,Normal;
    internal readonly BoxCollider Deck;
    internal readonly float TreadHalf;
    internal readonly Vector3 TreadCentre;
    private readonly Vector3 treadAxis;

    internal OperatorFooting(RaycastHit hit)
    {
        Point=hit.point;
        Normal=hit.normal;
        Deck=hit.collider as BoxCollider;
        TreadHalf=0;
        TreadCentre=default;
        treadAxis=default;
        if(!Deck || Normal.y>.97f || Normal.y<.72f)return;

        // Recognise only the authored Forge and Bathyal stair flights.
        var frame=Deck.transform;
        var size=Vector3.Scale(Deck.size,frame.lossyScale);
        if(Vector3.Dot(frame.up,Normal)<.9999f)return;
        float run=size.z*Normal.y,rise=Mathf.Abs(frame.forward.y)*size.z;
        int count;
        if(Mathf.Abs(size.x-3.6f)<=.001f && Mathf.Abs(size.y-.28f)<=.001f &&
           Mathf.Abs(rise-2.85f)<=.002f && Mathf.Min(Mathf.Abs(run-8f),Mathf.Abs(run-8.5f))<=.002f)count=27;
        else if(Mathf.Abs(size.x-2.361f)<=.001f && Mathf.Abs(size.y-.164f)<=.001f &&
           Mathf.Abs(rise-4.32f)<=.002f && Mathf.Abs(run-4.5f)<=.002f)count=20;
        else return;
        Vector3 origin=frame.TransformPoint(Deck.center)+Normal*(size.y*.5f);
        float station=Vector3.Dot(Point-origin,frame.forward)/size.z+.5f;
        int index=Mathf.Clamp(Mathf.FloorToInt(station*count),0,count-1);
        // The anti-skid bars stand 6.5 mm above the middle tangent.
        TreadCentre=origin+frame.forward*(((index+.5f)/count-.5f)*size.z)+Vector3.up*.0065f;
        Point=new Vector3(Point.x,TreadCentre.y,Point.z);
        Normal=Vector3.up;
        TreadHalf=run/(2*count)-.0035f;
        treadAxis=Vector3.Cross(frame.right,Normal);
    }

    internal float Gap(Vector3 point)=>Vector3.Dot(point-Point,Normal)/Normal.y;
    internal float LugDepth(Vector3 point)=>Mathf.Abs(Vector3.Dot(point-TreadCentre,treadAxis))<=TreadHalf+.0035f?
        TreadCentre.y-point.y:0;
}

/// <summary>Two boot-sized occlusion patches in a single depth-tested mesh.
/// The heel, waist and toe use the measured last. No texture, second camera,
/// extra light or per-frame material. Omitted away from a support surface.</summary>
internal sealed class OperatorTreadShadow
{
    private const int Sides=12,Rings=4,Count=1+Sides*Rings;
    private static readonly float[] Spread={.30f,.51f,.74f,1f};
    private static readonly float[] Weight={.87f,.53f,.17f,0};
    private readonly Vector3[] vertices=new Vector3[2*Count];
    private readonly Color32[] colors=new Color32[2*Count];
    private readonly Vector2[] outline=new Vector2[Sides];
    private readonly Mesh mesh;
    private readonly MeshRenderer renderer;
    private Matrix4x4 local;
    internal int Supported { get; private set; }

    internal OperatorTreadShadow(Transform root)
    {
        var node=new GameObject("F17 sole contact"){layer=OperatorBody.Layer};
        node.transform.SetParent(root,false);
        var indices=new int[2*Sides*(2*Rings-1)*3];
        int k=0;
        for(int i=0;i<Sides;i++)
        {
            float a=i*(2*Mathf.PI/Sides);
            outline[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            for(int offset=0;offset<2*Count;offset+=Count)
            for(int j=0;j<Rings;j++)
            {
                int v=offset+1+j*Sides+i,w=offset+1+j*Sides+(i+1)%Sides;
                indices[k++]=j==0?offset:v-Sides;
                indices[k++]=w;
                indices[k++]=v;
                if(j==0)continue;
                indices[k++]=v-Sides;
                indices[k++]=w-Sides;
                indices[k++]=w;
            }
        }
        mesh=new Mesh{name="F17 contact patches"};
        mesh.MarkDynamic();
        mesh.vertices=vertices;
        mesh.colors32=colors;
        mesh.triangles=indices;
        node.AddComponent<MeshFilter>().sharedMesh=mesh;
        renderer=node.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        renderer.lightProbeUsage=LightProbeUsage.Off;
        renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        renderer.enabled=false;
    }

    internal void Begin(Transform root)
    {
        local=root.worldToLocalMatrix;
        Supported=0;
    }

    internal void Project(in OperatorFooting floor,Vector3 ankle,Quaternion foot,float gap)
    {
        if(!floor.Deck || gap>.142f || gap<-.036f)return;
        var box=floor.Deck;
        var frame=box.transform;
        bool stair=floor.TreadHalf>0;
        var n=floor.Normal;
        if(!stair && Vector3.Dot(frame.up,n)<.999f)return;
        float fade=Mathf.InverseLerp(.142f,0,gap);
        float alpha=157f*fade*fade;
        var front=Vector3.ProjectOnPlane(foot*Vector3.forward,n).normalized;
        var across=Vector3.Cross(n,front);
        var anchor=ankle+foot*new Vector3(0,-OperatorPose.BootHeight,.051f);
        var center=anchor+n*(.0032f-Vector3.Dot(anchor-floor.Point,n));
        // Crop to the support polygon before it can spill across an edge.
        var pivot=stair?floor.TreadCentre:frame.TransformPoint(box.center);
        var east=frame.right;
        var north=Vector3.Cross(east,n);
        var extent=Vector3.Scale(box.size,frame.lossyScale)*.5f;
        float half=stair?floor.TreadHalf:extent.z;
        float x=Vector3.Dot(center-pivot,east),z=Vector3.Dot(center-pivot,north);
        center+=east*(Mathf.Clamp(x,-extent.x,extent.x)-x)+north*(Mathf.Clamp(z,-half,half)-z);
        int handle=Supported++*Count;
        vertices[handle]=local.MultiplyPoint3x4(center);
        colors[handle]=new Color32(4,5,7,(byte)alpha);
        for(int i=0;i<Sides;i++)
        {
            var r=outline[i];
            var reach=(across*(r.x*.168f)+front*(r.y*.272f))*(1.2f-fade*.2f);
            var end=center+reach;
            float u=Vector3.Dot(end-pivot,east),v=Vector3.Dot(end-pivot,north);
            reach+=east*(Mathf.Clamp(u,-extent.x,extent.x)-u)+north*(Mathf.Clamp(v,-half,half)-v);
            var radius=local.MultiplyVector(reach);
            for(int j=0;j<Rings;j++)
            {
                int index=handle+1+j*Sides+i;
                vertices[index]=vertices[handle]+radius*Spread[j];
                colors[index]=new Color32(4,5,7,(byte)(alpha*Weight[j]));
            }
        }
    }

    internal void Upload()
    {
        bool active=Supported>0 && renderer.sharedMaterial;
        if(renderer.enabled!=active)renderer.enabled=active;
        if(!active)return;
        if(Supported==1)System.Array.Clear(colors,Count,Count);
        mesh.vertices=vertices;
        mesh.colors32=colors;
        mesh.RecalculateBounds();
    }

    internal void Hide()
    {
        Supported=0;
        if(renderer)renderer.enabled=false;
    }

    internal void Dispose()
    {
        if(mesh)Object.Destroy(mesh);
    }
}
