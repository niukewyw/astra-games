using System;
using System.Collections.Generic;
using UnityEngine;

// The thorax alone is solid for movement, sight and area effects. Smaller
// plates travel on the same joints as the rendered pieces at either LOD.
// Their trigger layer is reserved for direct contact, never path clearance.
internal sealed class BracerContact
{
    // The previous swept cylinder had a .345 m radius. Deduct the extra
    // length of the pads from travel and return that time to the warning.
    internal const float Radius=.345f, NoseReach=.948f, ExtraReach=NoseReach-Radius;
    private const float JawRadius=.112f;
    private const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;
    private const int Mask=Physics.DefaultRaycastLayers;
    private readonly Transform owner;
    private readonly RaycastHit[] sweeps=new RaycastHit[16];
    private readonly Collider[] overlaps=new Collider[8];
    private readonly List<Collider> parts=new List<Collider>(24);
    private readonly Transform chassis;
    internal BracerRig Rig { get; }
    internal CapsuleCollider Hull { get; }
    internal Vector3 Center => chassis.TransformPoint(Hull.center);
    // Stay inside the forward cap for first-solid perception, just behind
    // the optics. The open jaws can otherwise occlude their own sightline.
    internal Vector3 Eye => chassis.TransformPoint(new Vector3(0,.171f,.642f));
    internal bool Ready => Rig && Rig.Ready && Rig.Nose && Hull && parts.Count==24;

    internal BracerContact(EnemyAI actor,BracerRig rig)
    {
        if(!rig || !rig.Ready || !rig.Nose || !rig.transform.IsChildOf(actor.transform))
            throw new InvalidOperationException("Incomplete K-12 assembly");
        owner=actor.transform;
        Rig=rig;
        chassis=Pin("Chassis");
        // Legacy scripted fixtures may supply a standing capsule. It must
        // never coexist with the low chassis or block rounds above the dog.
        if(actor.TryGetComponent<CapsuleCollider>(out var standing))standing.enabled=false;
        Hull=chassis.gameObject.AddComponent<CapsuleCollider>();
        Hull.direction=2;
        Hull.radius=.224f;
        Hull.height=1.442f;
        Hull.center=new Vector3(0,.133f,.052f);
        parts.Add(Hull);

        // All dimensions in metres relative to the named bind pivot.
        // Leave the space under the keel and between the paired feet open.
        Box(chassis,"Visor",0,.096f,.660f,.337f,.252f,.279f);
        Box(chassis,"Crown",0,.350f,.237f,.338f,.188f,.463f);
        Box(chassis,"Pelvis",0,.133f,-.558f,.494f,.249f,.442f);
        Box(chassis,"Turbines",0,.373f,-.18f,.244f,.141f,.384f);
        Box(chassis,"Keel",0,-.109f,.197f,.267f,.114f,.566f);
        Link(chassis,"Left shoulder",new Vector3(-.227f,.214f,.135f),new Vector3(-.227f,.193f,.398f),.117f);
        Link(chassis,"Right shoulder",new Vector3(.227f,.214f,.135f),new Vector3(.227f,.193f,.398f),.117f);
        Box(Pin("High"),"Upper pad",0,-.018f,.161f,.217f,.08f,.247f);
        Box(Pin("Low"),"Lower pad",0,-.012f,.164f,.217f,.080f,.249f);
        Leg("LF",true);
        Leg("RF",true);
        Leg("LH",false);
        Leg("RH",false);
    }

    private Transform Pin(string name)
    {
        var pin=Rig.Pin(name);
        if(!pin)throw new InvalidOperationException("Missing K-12 bearing "+name);
        return pin;
    }
    private void Leg(string name,bool fore)
    {
        var upper=Pin(name+"Upper");
        var lower=Pin(name+"Lower");
        var foot=Pin(name+"Paw");
        if(fore)
        {
            Link(upper,"Arm",Vector3.zero,new Vector3(0,-.281f,.052f),.098f);
            Link(lower,"Strut",Vector3.zero,new Vector3(0,-.211f,.144f),.083f);
        }
        else
        {
            // The hind piston telescopes. Each rigid half stops at its own
            // sleeve instead of reaching through the knee when it retracts.
            Link(upper,"Hip",new Vector3(0,-.068f,.018f),new Vector3(0,-.091f,-.164f),.097f);
            Link(Pin(name+"Slide"),"Sleeve",Vector3.zero,new Vector3(0,.093f,.18f),.078f);
            Link(lower,"Shin",Vector3.zero,new Vector3(0,-.266f,.094f),.075f);
        }
        Box(foot,"Shoe",0,-.048f,fore?.026f:.021f,.222f,.106f,fore?.284f:.245f);
    }
    private static Transform Socket(Transform joint,string name)
    {
        var target=new GameObject(name){layer=ShotTrace.AppendageLayer};
        target.transform.SetParent(joint,false);
        return target.transform;
    }
    private void Box(Transform joint,string name,float x,float y,float z,float w,float h,float d)
    {
        var plate=Socket(joint,name).gameObject.AddComponent<BoxCollider>();
        plate.center=new Vector3(x,y,z);
        plate.size=new Vector3(w,h,d);
        plate.isTrigger=true;
        parts.Add(plate);
    }
    private void Link(Transform joint,string name,Vector3 a,Vector3 b,float radius)
    {
        var socket=Socket(joint,name);
        socket.SetLocalPositionAndRotation((a+b)*.5f,Quaternion.FromToRotation(Vector3.forward,b-a));
        var link=socket.gameObject.AddComponent<CapsuleCollider>();
        link.direction=2;
        link.radius=radius;
        link.height=(b-a).magnitude+2f*radius;
        link.isTrigger=true;
        parts.Add(link);
    }
    internal static bool IsLimb(Collider volume) =>
        volume && volume.isTrigger && volume.gameObject.layer==ShotTrace.AppendageLayer &&
        volume.GetComponentInParent<EnemyAI>() is { Archetype:DroneRole.Ram };

    // A joint may momentarily graze the far side of a closing door. Check
    // the actual contact back to the thorax, not back to the player's eye:
    // a returning disc can hit from a different direction to its owner.
    internal bool Accept(DamageInfo hit) =>
        !hit.Volume || (float.IsFinite(hit.Point.sqrMagnitude) && hit.Volume.transform.IsChildOf(Rig.transform) &&
            !TacticalImpact.Embedded(hit.Point) && TacticalImpact.Clear(hit.Point,Center));

    // A low, thin shutter may sit under the extended jaws without touching
    // the thorax yet. Keep both the running surface and the impact clear.
    internal static bool CanReach(Vector3 pivot,Vector3 chest,CharacterController motor)
    {
        const float ankle=.21f;
        var low=pivot-Vector3.up*(NavMeshMovementAgent.PivotHeight-ankle);
        return motor && !TacticalImpact.Embedded(low) && !TacticalImpact.Embedded(chest) &&
            TacticalImpact.Clear(low,motor.transform.position+Vector3.up*ankle) &&
            TacticalImpact.Clear(chest,motor.bounds.center);
    }

    internal void Disarm()
    {
        foreach(var part in parts)if(part)part.enabled=false;
    }

    // Navigation can smooth small steps and span a thin lip. Require a
    // physical deck under the entire charge, including the final metre
    // between the hull and the player, even when the player is above it.
    internal const float Slice=.16f;
    internal static bool Support(Vector3 from,Vector3 axis,float step,out Vector3 to,out float grade)
    {
        const float height=NavMeshMovementAgent.PivotHeight;
        grade=0f;
        to=from+axis*step;
        if(!Physics.Raycast(to,Vector3.down,out var floor,height+.21f,
            RuntimeNavMeshBuilder.GeometryMask,Solid) || floor.normal.y<.72f)return false;
        to.y=floor.point.y+height;
        // Sample the plane, not delta-Y divided by a tiny final frame.
        // Navmesh base offset and rasterisation can differ by centimetres.
        grade=-Vector3.Dot(floor.normal,axis)/floor.normal.y;
        return Mathf.Abs(to.y-from.y)<=.18f;
    }

    internal static bool Connected(Vector3 from,Vector3 axis,float distance)
    {
        while(distance>.001f)
        {
            float step=Mathf.Min(Slice,distance);
            if(!Support(from,axis,step,out from,out _))return false;
            distance-=step;
        }
        return true;
    }

    // A broad shoulder sweep and a narrower one for the projecting jaws
    // start at the centre, so a barrier already between them wins as well.
    // All returned distances are horizontal travel of the actor's pivot.
    internal bool Sweep(Vector3 from,Vector3 axis,float grade,float step,
        out Collider blocker,out float clearance,out Vector3 point)
    {
        var floor=from-Vector3.up*NavMeshMovementAgent.PivotHeight;
        var bottom=floor+Vector3.up*.555f;
        var top=floor+Vector3.up*.636f;
        blocker=null;
        point=floor+Vector3.up*.59f;
        clearance=step;
        // A closing door or a player can already overlap the cast origin.
        int count=Physics.OverlapCapsuleNonAlloc(bottom,top,Radius,overlaps,Mask,Solid);
        if(count==overlaps.Length)return false;
        for(int i=0;i<count;i++)
        {
            var part=overlaps[i];
            if(!part || part.transform.IsChildOf(owner))continue;
            if(blocker && part.GetComponentInParent<PlayerController>())continue;
            blocker=part;
            point=part.bounds.ClosestPoint(bottom);
            clearance=0f;
        }
        if(blocker)return true;
        var direction=(axis+Vector3.up*grade).normalized;
        float horizontal=Vector3.Dot(direction,axis);
        if(horizontal<.5f)return false;
        // The pads retract during wind-up. Their measured projection may
        // shorten a sweep, but cannot extend the originally marked lane.
        var nose=Rig.Nose.position-owner.position;
        float reach=Mathf.Clamp(Vector3.Dot(nose,axis),.79f,NoseReach);
        var pad=floor+Vector3.up*Mathf.Clamp(nose.y+NavMeshMovementAgent.PivotHeight,.45f,.67f);
        bool clear=Cast(bottom,top,direction,horizontal,step,Radius,.339f,ref blocker,ref clearance,ref point) &&
            Cast(pad-Vector3.up*.043f,pad+Vector3.up*.043f,direction,horizontal,step,JawRadius,reach-JawRadius,
                ref blocker,ref clearance,ref point);
        clearance=Mathf.Max(0f,clearance);
        return clear;
    }
    private bool Cast(Vector3 bottom,Vector3 top,Vector3 direction,float horizontal,float step,float radius,
        float lead,ref Collider blocker,ref float clearance,ref Vector3 point)
    {
        int count=Physics.CapsuleCastNonAlloc(bottom,top,radius,direction,sweeps,(step+lead)/horizontal,Mask,Solid);
        if(count==sweeps.Length)return false;
        for(int i=0;i<count;i++)
        {
            var touch=sweeps[i];
            var part=touch.collider;
            if(!part || part.transform.IsChildOf(owner))continue;
            float distance=touch.distance*horizontal-lead;
            if(distance>clearance || (blocker && distance==clearance && part.GetComponentInParent<PlayerController>()))continue;
            blocker=part;
            point=touch.point;
            clearance=distance;
        }
        return true;
    }
}
