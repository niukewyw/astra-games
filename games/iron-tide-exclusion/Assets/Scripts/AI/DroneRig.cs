using System;
using UnityEngine;
using UnityEngine.Rendering;

// Gunships mount their equipment on a stock hull. A ram has its own body
// and suspension, sharing only the committed-lane signal with other roles.
[DefaultExecutionOrder(65),DisallowMultipleComponent]
internal sealed class DroneRig : MonoBehaviour
{
    private static readonly int Emission=Shader.PropertyToID("_EmissionColor");
    private static readonly Color Heat=new Color(1f,.22f,.035f);
    private static readonly Color Repair=new Color(.13f,1f,.68f);
    private static readonly Color Advance=new Color(1f,.78f,.18f);
    internal static bool Draw => SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null;
    private EnemyAI actor;
    private Transform module,left,right,emitter;
    private Quaternion leftRest,rightRest;
    private Renderer alarm,leftGuide,rightGuide;
    private MaterialPropertyBlock lamps;
    private readonly Collider[] volumes=new Collider[2];
    private LineRenderer marker;
    private DronePhase previous;
    private float travel;
    private bool lost;
    internal Transform Outlet => emitter;
    internal BracerContact Bracer { get; private set; }
    internal bool Installed => Bracer!=null ? Bracer.Ready && emitter :
        module && left && right && alarm && emitter && volumes[0] && volumes[1] &&
        (actor.Archetype!=DroneRole.Mender || (leftGuide && rightGuide));

    internal void Bind(EnemyAI source)
    {
        actor=source;
        if(source.Archetype==DroneRole.Ram)
        {
            var asset=Resources.Load<GameObject>("Station/Bracer");
            if(!asset)throw new InvalidOperationException("Missing K-12 Bracer");
            var body=Instantiate(asset,transform,false);
            body.name="BracerVisual";
            body.transform.SetLocalPositionAndRotation(Vector3.down*NavMeshMovementAgent.PivotHeight,Quaternion.identity);
            if(!body.TryGetComponent<BracerRig>(out var chassis))throw new InvalidOperationException("Missing BracerRig");
            chassis.Bind(source);
            Bracer=new BracerContact(source,chassis);
            emitter=chassis.Nose;
            actor.Killed+=Disarm;
            return;
        }
        Mount(source.Type,source.Archetype,false);
    }

    internal void MountDisplay(EnemyType body,DroneRole type)=>Mount(body,type,true);
    internal void ShowDisplay(DroneRole type,float phase)
    {
        Pivot(type,Mathf.SmoothStep(0,1,phase*1.65f));
        if(!Draw || !alarm)return;
        var hue=type==DroneRole.Ram?Heat:type==DroneRole.Mender?Repair:Advance;
        SetLight(hue*Mathf.Lerp(1.35f,5f,phase));
    }
    private void Mount(EnemyType body,DroneRole type,bool display)
    {
        var part=Resources.Load<GameObject>("Station/Drone"+type);
        if(!part)
        {
            if(display)throw new InvalidOperationException("Missing role equipment "+type);
            return;
        }
        var joint=FindJoint(transform,body==EnemyType.Guardian?"Torso":"Hull");
        module=Instantiate(part,transform,false).transform;
        if(joint)module.SetParent(joint,true);
        left=FindJoint(module,"DriveL");
        right=FindJoint(module,"DriveR");
        emitter=FindJoint(module,"Outlet");
        var lamp=FindJoint(module,"Alarm_Mesh");
        if(lamp)alarm=lamp.GetComponent<Renderer>();
        if(type==DroneRole.Mender)
        {
            var a=FindJoint(module,"AlarmL_Mesh");
            var b=FindJoint(module,"AlarmR_Mesh");
            if(a && b)
            {
                leftGuide=a.GetComponent<Renderer>();
                rightGuide=b.GetComponent<Renderer>();
            }
        }
        if(!left || !right || !alarm || !emitter)throw new InvalidOperationException("Incomplete drone module "+part.name);
        leftRest=left.localRotation;
        rightRest=right.localRotation;
        lamps=new MaterialPropertyBlock();
        for(int i=0;!display && i<volumes.Length;i++)
        {
            var socket=FindJoint(module,i==0?"HitL":"HitR");
            if(!socket)throw new InvalidOperationException("Missing attack surface "+part.name);
            var hit=new GameObject("Module target"){layer=ShotTrace.AppendageLayer};
            hit.transform.SetParent(socket,false);
            var sphere=hit.AddComponent<SphereCollider>();
            sphere.isTrigger=true;
            sphere.radius=(type==DroneRole.Ram?.12f:.145f)/Mathf.Abs(socket.lossyScale.x);
            volumes[i]=sphere;
        }
        if(type==DroneRole.Ram)
            foreach(var render in GetComponentsInChildren<MeshRenderer>(true))
                if(render.name.StartsWith("Weapon_Mesh",StringComparison.Ordinal))render.forceRenderingOff=true;
        if(!display)actor.Killed+=Disarm;
    }

    private static Transform FindJoint(Transform root,string id)
    {
        foreach(var node in root.GetComponentsInChildren<Transform>(true))
            if(node.name==id)return node;
        return null;
    }
    private void OnDestroy() { if(actor)actor.Killed-=Disarm; }
    private void Disarm()
    {
        lost=true;
        Bracer?.Disarm();
        foreach(var shape in volumes)if(shape)shape.enabled=false;
        if(marker)marker.enabled=false;
        if(alarm && Draw)SetLight(Color.black);
    }
    private void SetLight(Color value)
    {
        alarm.GetPropertyBlock(lamps);
        lamps.SetColor(Emission,value);
        alarm.SetPropertyBlock(lamps);
        if(leftGuide)leftGuide.SetPropertyBlock(lamps);
        if(rightGuide)rightGuide.SetPropertyBlock(lamps);
    }
    private void LateUpdate()
    {
        if(!actor || lost || actor.State==EnemyState.Dead || ProductMenuController.IsPaused)return;
        var phase=actor.Skill;
        var kind=actor.Archetype;
        float fraction=actor.SkillProgress;
        float desired=phase==DronePhase.Rush ? 0f : actor.SkillActive ? Mathf.SmoothStep(0,1,fraction*1.65f):0f;
        travel=Mathf.MoveTowards(travel,desired,Time.deltaTime*(phase==DronePhase.Rush?9f:4.3f));
        if(module)Pivot(kind,travel);
        if(!Draw)return;
        if(alarm)
        {
            var color=kind==DroneRole.Ram?Heat:kind==DroneRole.Mender?Repair:Advance;
            float weight=phase==DronePhase.Recover?.22f:actor.SkillActive?Mathf.Lerp(2.5f,6f,fraction):1.35f;
            if(actor.ArcSuppressed)color=TacticalSignals.Tint(PodMode.Arc);
            if(!GameSettings.Current.reducedMotion && actor.HitFlashRemaining>0f)
                color=Color.Lerp(color,Color.white,actor.HitFlashRemaining*5.6f);
            SetLight(color*weight);
        }
        if(phase!=previous)
        {
            if(marker)
            {
                marker.enabled=false;
                Destroy(marker.gameObject);
                marker=null;
            }
            previous=phase;
            if(phase==DronePhase.Mark)marker=GroundMarker(transform,actor.SkillPoint);
            else if(phase==DronePhase.Brace)marker=RushMarker(transform);
            else if(phase==DronePhase.Link)marker=TacticalSignals.Strand(transform,"Repair beam",2);
        }
        if(!marker)return;
        switch(phase)
        {
            case DronePhase.Link:
                marker.SetPosition(0,emitter?emitter.position:actor.SkillOrigin);
                marker.SetPosition(1,actor.SkillPoint);
                marker.startWidth=marker.endWidth=fraction<.44f?.022f:.061f;
                marker.startColor=Color.white;
                marker.endColor=Repair;
                break;
            case DronePhase.Brace:
                marker.startWidth=marker.endWidth=.035f+fraction*.025f;
                marker.startColor=Heat;
                marker.endColor=Advance;
                break;
            case DronePhase.Mark:
                TintMarker(marker,.08f+fraction*.27f);
                break;
        }
    }

    private void Pivot(DroneRole kind,float progress)
    {
        // Pose the ballistic sockets even on a server without graphics.
        Vector3 axis=kind==DroneRole.Ram?module.up:module.forward;
        float angle=(kind==DroneRole.Ram?19f:kind==DroneRole.Mender?-27f:18f)*progress;
        left.localRotation=AngAxisSafe(-angle,left,axis)*leftRest;
        right.localRotation=AngAxisSafe(angle,right,axis)*rightRest;
    }

    private static Quaternion AngAxisSafe(float degrees,Transform joint,Vector3 axis) =>
        Quaternion.AngleAxis(degrees,joint.parent.InverseTransformDirection(axis));

    private LineRenderer RushMarker(Transform owner)
    {
        var axis=actor.RushAxis;
        var side=Vector3.Cross(Vector3.up,axis);
        var lift=Vector3.down*(NavMeshMovementAgent.PivotHeight-.048f);
        float distance=actor.SkillRange;
        // Build once when the lane locks. Follow the same deck samples
        // as the sweep, including ramps and the far edge of a landing.
        int segments=Mathf.CeilToInt(distance/BracerContact.Slice);
        var path=new Vector3[segments+1];
        path[0]=owner.position;
        int last=0;
        float spacing=distance/Mathf.Max(1,segments);
        while(last<segments)
        {
            var at=path[last];
            if(!BracerContact.Support(at,axis,spacing,out var next,out _) ||
                Physics.Linecast(at+lift,next+lift,RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore))break;
            path[++last]=next;
        }
        if(last==0)return null;
        int shoulder=Mathf.Max(0,last-3);
        int rows=(shoulder+2)/3+1;
        var line=TacticalSignals.Strand(owner,"Impact lane",rows*2+1);
        for(int i=0;i<rows;i++)
        {
            var p=path[Mathf.Min(i*3,shoulder)];
            line.SetPosition(i,LaneEdge(p,side)+lift);
            line.SetPosition(rows*2-i,LaneEdge(p,-side)+lift);
        }
        line.SetPosition(rows,path[last]+lift);
        return line;
    }

    private static Vector3 LaneEdge(Vector3 pivot,Vector3 side)
    {
        const float half=BracerContact.Radius*.5f;
        if(!BracerContact.Support(pivot,side,half,out var mid,out _))return pivot;
        return BracerContact.Support(mid,side,half,out var edge,out _)?edge:mid;
    }

    internal static LineRenderer GroundMarker(Transform root,Vector3 target)
    {
        const int pieces=40;
        var line=TacticalSignals.Strand(root,"Marked impact",pieces);
        line.loop=true;
        for(int i=0;i<pieces;i++)
        {
            var axis=Quaternion.Euler(0,360f*i/pieces,0)*Vector3.forward;
            float radius=DroneArc.Radius;
            if(Physics.Raycast(target,axis,out var hit,radius,RuntimeNavMeshBuilder.GeometryMask,
                QueryTriggerInteraction.Ignore))radius=Mathf.Max(.01f,hit.distance-.04f);
            var outer=target+axis*radius;
            if(Physics.Raycast(outer+Vector3.up*.22f,Vector3.down,out var floor,.78f,
                RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore))outer=floor.point+floor.normal*.05f;
            line.SetPosition(i,outer);
        }
        TintMarker(line,.1f);
        return line;
    }
    internal static void TintMarker(LineRenderer line,float progress)
    {
        line.startColor=line.endColor=Color.Lerp(Advance,Heat,progress);
        line.startWidth=line.endWidth=.058f+.078f*progress;
    }
}

public sealed partial class AudioFeedback
{
    internal void DroneTell(Vector3 at,DroneRole role)
    {
        if(role==DroneRole.Mender)One(signal,at,.37f,1.35f,1f,82);
        else
        {
            One(warning,at,.42f,role==DroneRole.Ram?.82f:1.28f,.9f,46);
            One(handling[1],at,.29f,role==DroneRole.Ram?.72f:1.23f,1f,75);
        }
    }
    internal void DroneLaunch(Vector3 at,bool shell) =>
        One(shell?heavy:shutter,at,.59f,shell?.72f:1.49f,.95f,55);
}
