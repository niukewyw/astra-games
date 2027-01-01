using UnityEngine;
using UnityEngine.Rendering;

// The path, contact rings and endpoint live in world space, with normal
// depth testing. No markers are painted on the HUD through walls.
internal sealed class PodGuide
{
    private const int Segments=32;
    private readonly GameObject root;
    private readonly Material stroke;
    private readonly LineRenderer arc,landing,pin;
    private readonly LineRenderer[] turns=new LineRenderer[PodFlight.MaxBounces];
    private static readonly Vector2[] Circle=Outline();

    internal static PodGuide Create(Transform owner)=>
        SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null?null:new PodGuide(owner);

    private PodGuide(Transform owner)
    {
        root=new GameObject("Throw sight");
        root.transform.SetParent(owner,false);
        arc=TacticalSignals.Strand(root.transform,"Flight",0);
        var shader=Resources.Load<Shader>("Presentation/ThrowSight");
        if(shader && shader.isSupported)
        {
            stroke=new Material(shader){name="Throw sight stroke"};
            arc.sharedMaterial=stroke;
        }
        arc.textureMode=LineTextureMode.Tile;
        arc.numCornerVertices=2;
        arc.startWidth=.009f;
        arc.endWidth=stroke?.112f:.032f;
        landing=TacticalSignals.Strand(root.transform,"Trigger",Segments);
        landing.loop=true;
        pin=TacticalSignals.Strand(root.transform,"Centre",2);
        pin.numCapVertices=4;
        for(int i=0;i<turns.Length;i++)
        {
            turns[i]=TacticalSignals.Strand(root.transform,"Rebound",Segments);
            turns[i].loop=true;
        }
    }

    internal void Hide()
    {
        if(root.activeSelf)root.SetActive(false);
    }

    internal void Dispose()
    {
        if(stroke)Object.Destroy(stroke);
        if(root)Object.Destroy(root);
    }

    private static Vector2[] Outline()
    {
        var circle=new Vector2[Segments];
        for(int i=0;i<Segments;i++)
        {
            float angle=2f*Mathf.PI*i/Segments;
            circle[i]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        }
        return circle;
    }

    private static void Ring(LineRenderer line,Vector3 point,Vector3 normal,float size,Color color)
    {
        var q=Quaternion.FromToRotation(Vector3.up,normal);
        var x=q*Vector3.right*size;
        var z=q*Vector3.forward*size;
        for(int i=0;i<Segments;i++)line.SetPosition(i,point+x*Circle[i].x+z*Circle[i].y);
        line.startWidth=line.endWidth=size*.139f;
        line.startColor=line.endColor=color;
    }

    internal void Show(PodPrediction trace)
    {
        if(trace.Count==0){Hide();return;}
        if(!root.activeSelf)root.SetActive(true);
        var end=trace.End;
        Color color=trace.State==PodPrediction.Advice.Close?new Color(1f,.17f,.062f):TacticalSignals.Tint(end.Mode);
        arc.enabled=trace.Count>1;
        if(arc.enabled)
        {
            arc.startColor=arc.endColor=color;
            arc.positionCount=trace.Count;
            arc.SetPositions(trace.Path);
        }
        for(int i=0;i<turns.Length;i++)
        {
            bool visible=i<end.Bounces && (trace.Turns[i]-end.Position).sqrMagnitude>.0676f;
            turns[i].enabled=visible;
            if(visible)Ring(turns[i],trace.Turns[i],trace.Normals[i],.107f,Color.Lerp(color,Color.white,.42f));
        }
        // A pulse can detonate in midair. Orient its ring vertically to
        // the thrower instead of implying a surface at the previous bounce.
        var normal=end.Normal;
        var toward=end.Launch-end.Position;
        if((!end.LastHit.collider || (end.LastHit.point-end.Position).sqrMagnitude>.029f) && toward.sqrMagnitude>.01f)
            normal=toward.normalized;
        float radius=Mathf.Clamp(trace.Distance*.018f,.172f,.335f);
        Ring(landing,end.Position,normal,radius,color);
        pin.startColor=pin.endColor=Color.Lerp(color,Color.white,.49f);
        pin.startWidth=pin.endWidth=radius*.19f;
        pin.SetPosition(0,end.Position);
        pin.SetPosition(1,end.Position+normal*radius*.73f);
    }
}
