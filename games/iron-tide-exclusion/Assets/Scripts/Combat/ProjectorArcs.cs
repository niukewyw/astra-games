using UnityEngine;
using UnityEngine.Rendering;

// One pair of reusable strands per hop. Damage has already been resolved
// along the unobstructed centre segment before a strand is displayed.
internal sealed class ProjectorArcs
{
    private const int Edges=12;
    private static readonly int Discharge=Shader.PropertyToID("_Discharge");
    private readonly Renderer ring;
    private readonly Renderer[] emitters;
    private readonly Quaternion mount;
    private readonly MaterialPropertyBlock material;
    private readonly LineRenderer[] core, fringe;
    private readonly Vector3[] points=new Vector3[Edges+1];
    private readonly Vector3[] contact=new Vector3[ArcProjector.Links];
    private readonly EnemyAI[] tracked=new EnemyAI[ArcProjector.Links];
    private float started=-10f,lastPulse;
    private int links;
    internal Vector3 Outlet=>ring.bounds.center;

    internal static Renderer FindHalo(GameObject device)
    {
        foreach(var part in device.GetComponentsInChildren<Renderer>(true))
            if(part.name.IndexOf("Halo",System.StringComparison.OrdinalIgnoreCase)>=0)return part;
        return null;
    }

    private static bool Signal(Renderer part)
    {
        string name=part.name;
        return name.Contains("Halo") || name.Contains("Star") || name.Contains("Indicator");
    }

    internal static float Pulse(float age,bool quiet)
    {
        float peak=quiet?.085f:.035f;
        float end=quiet?.34f:.25f;
        if(age<=0f || age>=end)return 0f;
        float t=age<peak?age/peak:(end-age)/(end-peak);
        return Mathf.SmoothStep(0f,quiet?.32f:1f,t);
    }

    // The authored holder is canted 13.75 degrees. Exit through the face
    // toward the target before lifting clear of the housing and porcelain.
    internal static Vector3 ExitDirection(Quaternion pose,Vector3 travel)
    {
        Vector3 normal=pose*(Quaternion.Euler(0,-13.75f,0)*Vector3.forward);
        return Vector3.Dot(normal,travel)>=0?normal:-normal;
    }

    internal ProjectorArcs(Renderer halo,Transform root)
    {
        ring=halo;
        mount=root.rotation;
        emitters=System.Array.FindAll(root.GetComponentsInChildren<Renderer>(true),Signal);
        material=new MaterialPropertyBlock();
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        core=new LineRenderer[ArcProjector.Links];
        fringe=new LineRenderer[ArcProjector.Links];
        for(int i=0;i<core.Length;i++)
        {
            LineRenderer Create(string name)
            {
                var line=TacticalSignals.Strand(root,name,Edges+1);
                line.numCornerVertices=2;
                line.numCapVertices=2;
                line.enabled=false;
                return line;
            }
            core[i]=Create("K4 filament "+i);
            fringe[i]=Create("K4 corona "+i);
        }
    }
    internal void Fire(EnemyAI[] chain,Vector3[] endpoints,int count,float now)
    {
        started=now;
        if(core==null)return;
        links=count;
        Vector3 prior=Outlet;
        for(int i=0;i<count;i++)
        {
            contact[i]=endpoints[i];
            tracked[i]=chain[i];
            CombatEffects.Instance?.Impact(contact[i],(prior-contact[i]).normalized,true,3);
            prior=contact[i];
        }
    }

    internal void Refresh(float now)
    {
        if(!ring)return;
        bool quiet=GameSettings.Current.reducedMotion;
        float pulse=Pulse(now-started,quiet);
        if(pulse!=lastPulse)
        {
            foreach(var part in emitters)
            {
                if(!part)continue;
                part.GetPropertyBlock(material);
                material.SetFloat(Discharge,pulse);
                part.SetPropertyBlock(material);
            }
            lastPulse=pulse;
        }
        if(core==null || links==0)return;
        float age=Mathf.Clamp01((now-started)/(quiet?.34f:.25f));
        float power=age<1f?1f-age*age:0f;
        Vector3 previous=Outlet;
        for(int i=0;i<core.Length;i++)
        {
            if(!core[i] || !fringe[i])continue;
            if(i>=links || power<=0f)
            {
                core[i].enabled=fringe[i].enabled=false;
                continue;
            }
            var actor=tracked[i];
            if(actor && actor.State!=EnemyState.Dead && actor.TryGetComponent(out CapsuleCollider capsule) && capsule.enabled)
                contact[i]=capsule.bounds.center;
            Vector3 next=contact[i];
            if(!TacticalImpact.Clear(previous,next))
            {
                // Once a door closes, do not draw a disconnected downstream hop.
                links=i;
                core[i].enabled=fringe[i].enabled=false;
                continue;
            }
            Curve(previous,next,i,quiet?0:age,quiet);
            float width=Mathf.Lerp(.032f,.019f,i*.5f)*power;
            Paint(core[i],width,new Color(.81f,.98f,1f,power));
            Paint(fringe[i],width*3.6f,new Color(.10f,.66f,1f,power*.38f));
            previous=next;
        }
        if(power<=0f)links=0;
    }
    private void Paint(LineRenderer line,float width,Color color)
    {
        line.enabled=true;
        line.startWidth=width;
        line.endWidth=width*.75f;
        line.startColor=line.endColor=color;
        line.SetPositions(points);
    }
    private void Curve(Vector3 from,Vector3 to,int jump,float t,bool quiet)
    {
        points[0]=from;
        points[Edges]=to;
        int start=0;
        if(jump==0)
        {
            var exit=ExitDirection(mount,to-from);
            points[1]=from+exit*.135f+Vector3.up*.018f;
            points[2]=from+exit*.22f+Vector3.up*.225f;
            start=2;
        }
        var dir=to-points[start];
        var forward=dir.normalized;
        Vector3 right=Vector3.Cross(Mathf.Abs(forward.y)>.9f?Vector3.forward:Vector3.up,forward).normalized;
        Vector3 up=Vector3.Cross(forward,right);
        float size=Mathf.Min(.20f,dir.magnitude*.05f)*(quiet?.46f:1f);
        for(int i=start+1;i<Edges;i++)
        {
            float u=(i-start)/(float)(Edges-start);
            float phase=i*2.65f+t*3.7f+jump*1.7f;
            Vector3 offset=right*(Mathf.Sin(phase)*.58f+Mathf.Sin(u*6.28f)*.62f)+
                up*(.86f+Mathf.Cos(phase*.69f)*.52f);
            points[i]=points[start]+dir*u+offset*(size*Mathf.Sin(u*Mathf.PI));
        }
        for(int i=1;i<=Edges;i++)
            if(Physics.Linecast(points[i-1],points[i],RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore))
            {
                for(int j=1;j<Edges;j++)points[j]=Vector3.Lerp(from,to,j/(float)Edges);
                break;
            }
    }
}
