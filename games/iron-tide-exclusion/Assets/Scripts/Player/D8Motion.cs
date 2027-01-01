using UnityEngine;

// The handle anchor is shared by both FBXs. Palm is in the original gun
// frame. Cant takes a point from that frame into the handle frame.
internal static class D8Motion
{
    internal static readonly Vector3 Palm=new Vector3(-0.053212f,0.011246f,0.063393f);
    internal static readonly Quaternion Cant=Quaternion.Euler(-2.14604f,100.933f,-0.779281f);
    internal static readonly float[] Curl={-28.219f,-21.794f,-12.3836f,0.511126f,0.688696f,3.37091f,1.15291f,6.77481f,1.91902f,-5.65608f,-0.796023f,0.894374f,2.84039f,-1.52805f,-0.877957f};
    internal const float ThumbRoll=1.78536f;
    private const int World=RuntimeNavMeshBuilder.GeometryMask | 1 | (1<<12);

    private static float Ease(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
    internal static float Grasp(float lift)=>Ease(0,.29f,lift);

    private static Pose Mount(float x,float y,float z,float pitch,float yaw,float roll) =>
        new Pose(new Vector3(x,y,z),Quaternion.Euler(pitch,yaw,roll));

    private static Pose Blend(Pose a,Pose b,float weight)=>new Pose(Vector3.Lerp(a.position,b.position,weight),
        Quaternion.Slerp(a.rotation,b.rotation,weight));

    // Solve the orientation from the outward face normal and a hint for
    // the handle. The centre of the striking surface crosses the sight at
    // ContactTime. Changing the attack speed does not move the key pose.
    internal static Pose Contact(bool heavy,bool reverse,bool outside)
    {
        Vector3 normal=heavy?new Vector3(.03f,-.74f,.72f):reverse?
            new Vector3(.636f,-.046f,.792f):new Vector3(-.683f,-.151f,.725f);
        Vector3 handle=heavy?new Vector3(-.284f,.63f,.68f):reverse?
            new Vector3(-.406f,.867f,.328f):new Vector3(-.452f,.754f,.385f);
        var shaft=Vector3.ProjectOnPlane(handle,normal).normalized;
        var q=Quaternion.LookRotation(Vector3.Cross(normal,shaft),shaft);
        float depth=outside?.585f:.652f;
        return new Pose(Vector3.forward*depth-q*D8Rig.Face,q);
    }

    private static Pose Cock(Pose idle,float power,bool outside)
    {
        // A tapped secondary is a short punch from the guard. On a
        // sustained hold, draw the shoulder back and expose the gauge.
        var high=outside?Mount(.411f,.018f,.209f,-18,-109,-19):
            Mount(.242f,-.082f,.356f,-12,-112,-23);
        var curl=Blend(idle,high,Ease(0,.84f,power));
        float latch=Ease(.81f,1,power);
        curl.position+=new Vector3(.006f,-.009f,.016f)*latch;
        curl.rotation*=Quaternion.Euler(5*latch,0,2*latch);
        return curl;
    }

    private static Pose Cut(D8Action state,Pose idle,bool outside,float gain)
    {
        bool heavy=state.Heavy,back=state.Reverse;
        float hit=state.ContactTime;
        float time=state.Age;
        float start=hit*(heavy?.11f:.265f);
        float follow=hit+(heavy?.147f:.081f);
        var centre=Contact(heavy,back,outside);
        Pose from=idle;
        Pose ready,finish;
        if(heavy)
        {
            from=Cock(idle,state.Charge,outside);
            ready=Blend(from,outside?Mount(.389f,.087f,.21f,-22,-103,-14):
                Mount(.268f,.012f,.321f,-26,-106,-17),gain*.62f);
            finish=Mount(.108f,-.296f,.373f,67,-81,6);
        }
        else if(back)
        {
            ready=Mount(.046f,-.207f,.369f,32,-113,41);
            finish=outside?Mount(.482f,-.227f,.299f,41,-51,-31):Mount(.396f,-.261f,.375f,38,-61,-25);
        }
        else
        {
            ready=outside?Mount(.436f,-.103f,.281f,-7,-132,-25):
                Mount(.309f,-.13f,.331f,-10,-137,-17);
            finish=Mount(.007f,-.229f,.378f,42,-137,37);
        }
        if(!heavy)ready=Blend(idle,ready,gain);
        if(time<start)return Blend(from,ready,Ease(0,start,time));

        // Match the spatial tangent on both sides of the contact sample.
        // A hit damps the follow-through and compresses the return spring.
        var landed=state.Committed && state.SinceHit<=time;
        float travel=gain*(landed?.625f:1f);
        finish=Blend(centre,finish,travel);
        var velocity=(finish.position-ready.position)/(follow-start);
        if(time<hit)
        {
            float u=Mathf.InverseLerp(start,hit,time);
            var p=Blend(ready,centre,u*u*(2-u));
            p.position=Vector3.Lerp(ready.position,centre.position,u*u*(3-2*u))-velocity*((hit-start)*u*u*(1-u));
            return p;
        }
        if(time<follow)
        {
            float u=Mathf.InverseLerp(hit,follow,time);
            var p=Blend(centre,finish,u*(1+u*(1-u)));
            p.position=Vector3.Lerp(centre.position,finish.position,u*u*(3-2*u))+velocity*((follow-hit)*u*(1-u)*(1-u));
            return p;
        }
        float recover=Ease(follow,state.Period,time);
        var backTo=Blend(finish,idle,recover);
        backTo.position.y-=(heavy?.087f:.059f)*4*gain*recover*(1-recover);
        return backTo;
    }

    internal static Pose Local(D8Action state,bool outside,bool reduced,float crouch,float run,float time)
    {
        float gain=reduced?.68f:1;
        float lift=state.RaiseWeight;
        float up=Ease(.212f,1,lift);
        Pose rest=outside?Mount(.32f,-.575f+.188f*crouch,.239f+.12f*crouch,38,-106,-14):
            Mount(.415f,-.577f,.24f,39,-107,-19);
        Pose idle=outside?Mount(.311f,-.173f,.366f,9,-131,-5):
            Mount(.208f,-.167f,.352f,4,-136,-6);
        var breath=reduced?0:Mathf.Sin(2.23f*time);
        idle.position+=new Vector3(.0013f,.0027f,.001f)*breath;
        var p=Blend(rest,idle,up);
        if(state.Moving)p=Cut(state,idle,outside,gain);
        else if(state.Winding)p=Cock(idle,state.Progress,outside);
        else if(state.Inspecting)
        {
            float age=state.Progress;
            float read=Ease(0,.274f,age)*(1-Ease(.763f,1,age));
            var side=outside?Mount(.167f,-.144f,.364f,7,-154,18):Mount(.093f,-.195f,.296f,5,-159,19);
            var heel=outside?Mount(.137f,-.11f,.319f,-7,-102,9):Mount(.021f,-.147f,.329f,-4,-92,9);
            p=Blend(idle,Blend(side,heel,Ease(.29f,.65f,age)),read);
        }
        else if(run>0)
        {
            float pace=reduced?0:Mathf.Sin(time*12.2f);
            var low=Mount(outside?.352f:.259f,-.258f+.016f*pace,.302f+.021f*pace,19,-133,-13+3*pace);
            p=Blend(p,low,run*up);
        }
        float kick=state.Recoil*(reduced?.34f:1);
        p.position+=p.rotation*Vector3.left*(.021f*kick);
        p.rotation*=Quaternion.Euler(-2*kick,0,4*kick);
        return p;
    }

    // In a narrow aisle an extended arc would fold the wrist into the
    // chest. Turn the long axis along the wall before shortening the reach.
    private static Pose InsideGuard(Pose p)
    {
        var hand=p.position;
        hand.x=.311f+(hand.x-.237f)*.396f;
        hand.y=Mathf.Clamp(hand.y,-.481f,.064f);
        hand.z=.193f+(hand.z-.263f)*.341f;
        var turn=Quaternion.Slerp(Quaternion.Euler(1,-154,-3),p.rotation,.352f);
        return new Pose(hand,turn);
    }

    private static void Clearance(Vector3 eye,Quaternion rotation,ref Vector3 point)
    {
        var centre=point+rotation*new Vector3(.002f,.208f,0);
        var path=centre-eye;
        float length=path.magnitude;
        if(length>.001f && Physics.BoxCast(eye,new Vector3(.126f,.063f,.047f),path/length,
            out var hit,rotation,length,World,QueryTriggerInteraction.Ignore))
            point+=hit.normal*(Mathf.Max(0,-Vector3.Dot(path/length,hit.normal))*(length-hit.distance)+.004f);
        // On an upstroke the through-slot and the heel of the hand can
        // actually be closer to a wall than the striking head.
        path=point+rotation*Vector3.down*.104f-eye;
        length=path.magnitude;
        if(length>.001f && Physics.SphereCast(eye,.048f,path/length,out var rear,length,World,QueryTriggerInteraction.Ignore))
            point+=rear.normal*(Mathf.Max(0,-Vector3.Dot(path/length,rear.normal))*(length-rear.distance)+.005f);
    }

    internal struct Transition
    {
        private bool valid,external;
        private D8Action.Step previous;
        private float start,duration;
        private Pose last,from;

        internal Pose Continue(D8Action state,Pose target,bool outside,float t)
        {
            if(!valid || outside!=external || state.State==D8Action.Step.Draw)duration=0;
            else if(previous!=state.State)
            {
                bool early=previous==D8Action.Step.Inspect ||
                    previous==D8Action.Step.Wind && !state.Heavy ||
                    state.State==D8Action.Step.Lower || t-start<duration;
                duration=early?(state.Moving?.095f:.159f):0;
                start=t;
                from=last;
            }
            previous=state.State;
            valid=true;
            external=outside;
            last=duration>0 && t<start+duration?Blend(from,target,Ease(0,duration,t-start)):target;
            return last;
        }
    }

    internal static OperatorGesture.Motion Raise(D8Action state,Transform eye,bool reduced,bool outside,float height,
        float run,ref Transition transition)
    {
        float grasp=Grasp(state.RaiseWeight);
        float crouch=Ease(1.48f,1.06f,height);
        var local=Local(state,outside,reduced,crouch,run,Time.time);
        local=transition.Continue(state,local,outside,Time.time);
        var basis=eye.rotation;
        if(outside)
        {
            float pitch=Mathf.Asin(Mathf.Clamp(-eye.forward.y,-1,1))*Mathf.Rad2Deg;
            var level=eye.rotation*Quaternion.Euler(-pitch,0,0);
            float close=0;
            if(Physics.SphereCast(eye.position,.079f,level*Vector3.forward,out var wall,
                .733f,World,QueryTriggerInteraction.Ignore))
                close=Ease(.686f,.397f,wall.distance);
            if(close>0)local=Blend(local,InsideGuard(local),close);
            // Keep the shoulder crosshair to the side of a fully cocked
            // head, even when the player is looking up past the rafters.
            float high=Ease(34,60,-pitch)*Ease(.29f,1,state.RaiseWeight)*(1-close);
            if(high>0)
            {
                float wind=state.Winding?state.Progress:state.Heavy?state.Charge*(1-Ease(0,.19f,state.Age)):0;
                local.position+=new Vector3(-.183f,-.11f,.096f)*(high*wind);
            }
            float tilt=Mathf.Clamp(pitch,-47,33)*Ease(.15f,.91f,state.RaiseWeight)*(1-close);
            basis=level*Quaternion.Euler(tilt,0,0);
        }
        var rotation=basis*local.rotation;
        var point=eye.position+basis*local.position;
        if(outside && grasp>.05f)Clearance(eye.position,rotation,ref point);
        return new OperatorGesture.Motion(point,rotation,grasp,0,grasp>=.999f);
    }

    // A rigid cuff can strike either end of the tool when swinging above
    // eye level or down toward a floor plate. Move the elbow pole first.
    // Its allowable arc is about the shoulder-to-wrist axis, so neither link
    // changes length. Use the bind direction to limit the remaining flexion.
    internal static Quaternion Relax(Vector3 shoulder,Vector3 wrist,float lower,Quaternion facing,
        Vector3 rest,float weight,ref Quaternion palm,Vector3 impactAxis=default,float contact=0)
    {
        if(weight<=0)return facing;
        var neutral=(palm*rest).normalized;
        var elbow=OperatorPose.Elbow(shoulder,wrist,lower,facing,1);
        float bend=Vector3.Angle(neutral,elbow-wrist);
        if(bend<=48)return facing;
        var axis=(wrist-shoulder).normalized;
        var tangent=Vector3.Cross(axis,elbow-wrist).normalized;
        // A bounded tangent keeps the plane continuous when the target is
        // directly behind the pole. Avoid an unconstrained 180 degree roll.
        float twist=1.79f*Ease(48,95,bend)*weight*Vector3.Dot(tangent,neutral);
        if(Mathf.Abs(twist)>1e-6f)
        {
            facing=Quaternion.AngleAxis(Mathf.Atan(twist)*Mathf.Rad2Deg,axis)*facing;
            elbow=OperatorPose.Elbow(shoulder,wrist,lower,facing,1);
            bend=Vector3.Angle(neutral,elbow-wrist);
        }
        // Near impact, roll around the segment from the wrist to the
        // striking face. This leaves the contact point on the original arc.
        if(contact>0 && bend>50)
        {
            var fore=(elbow-wrist).normalized;
            float slope=Vector3.Dot(impactAxis,Vector3.Cross(neutral,fore));
            float spin=Mathf.Clamp(slope*122f,-38,38)*Ease(50,70,bend)*contact*weight;
            var roll=Quaternion.AngleAxis(spin,impactAxis);
            palm=roll*palm;
            neutral=roll*neutral;
            bend=Vector3.Angle(neutral,fore);
        }
        // Smoothly join the unconstrained and limited curves over 10 degrees.
        float excess=bend-54-6*contact;
        if(excess>0)
        {
            float angle=excess<10?excess*excess*.05f:excess-5;
            var q=Quaternion.FromToRotation(neutral,elbow-wrist);
            palm=Quaternion.Slerp(Quaternion.identity,q,angle*weight/bend)*palm;
        }
        return facing;
    }

    internal static Quaternion Fit(Transform wrist,Transform fore,Vector3 shoulder,Quaternion seat,
        OperatorGesture.Motion frame,Quaternion facing,Vector3 rest,D8Action strike)
    {
        var turn=frame.Rotation*Cant;
        Vector3 target=frame.Grip-turn*Palm;
        var desired=Quaternion.Slerp(wrist.rotation,turn*Quaternion.Inverse(seat),frame.Weight);
        var point=Vector3.Lerp(wrist.position,target,frame.Weight);
        float lower=Vector3.Distance(wrist.position,fore.position);
        point=Vector3.MoveTowards(shoulder,point,OperatorPose.UpperArm+lower-.011f);
        float contact=strike.Moving?1-Ease(.02f,.107f,Mathf.Abs(strike.Age-strike.ContactTime)):0;
        var lever=contact>0?(frame.Rotation*D8Rig.Face+turn*Palm).normalized:Vector3.zero;
        facing=Relax(shoulder,point,lower,facing,rest,frame.Weight,ref desired,lever,contact);
        var q=desired*Quaternion.Inverse(wrist.rotation);
        fore.SetPositionAndRotation(point+q*(fore.position-wrist.position),q*fore.rotation);
        wrist.SetPositionAndRotation(point,desired);
        return facing;
    }
}
