using UnityEngine;

/// <summary>Metric two-link solution shared by both sides of the maintenance suit.
/// No feet, hands or cloth participate in physics. The character capsule owns movement.</summary>
public static class OperatorPose
{
    public const float Upper=.439f, Lower=.427f, BootHeight=.099f;
    public const float Span=Upper+Lower-.002f;
    internal const float UpperArm=.322f;

    internal readonly struct Torso
    {
        public readonly Quaternion Rotation;
        public readonly float Axial;
        public readonly Vector3 Collar,LeftShoulder,RightShoulder;

        public Torso(Vector3 waist,Vector3 eye,Quaternion facing,float pitch,float turn,float shoulderTurn=0)
        {
            float down=Mathf.SmoothStep(0,1,Mathf.InverseLerp(15f,74f,pitch));
            var axis=eye-facing*Vector3.forward*(.119f+.198f*down)-waist;
            var upright=Quaternion.FromToRotation(Vector3.up,axis)*facing;
            Rotation=upright*Quaternion.AngleAxis(Mathf.Lerp(17f,3f,down)+turn*2+shoulderTurn,Vector3.up);
            Axial=Mathf.Clamp(axis.magnitude/.647f,.725f,1.14f);
            Collar=waist+Rotation*new Vector3(0,.557f*Axial,-.005f);
            var centre=waist+Rotation*new Vector3(0,.434f*Axial,0);
            var spread=Rotation*(Vector3.right*.217f);
            LeftShoulder=centre-spread;
            RightShoulder=centre+spread;
        }
    }

    // The receiver and tactical prop own both wrist targets. These offsets
    // move the mass of the suit under them, in metres and degrees.
    internal readonly struct Balance
    {
        internal readonly Vector3 Shift;
        internal readonly float Shoulders,Hips,Glance;
        private Balance(Vector3 shift,float shoulders,float hips,float glance=0)
        {
            Shift=shift; Shoulders=shoulders; Hips=hips; Glance=glance;
        }

        internal Balance Scaled(float weight)=>new Balance(Shift*weight,
            Shoulders*weight,Hips*weight,Glance*weight);

        private static float Ease(float start,float end,float t)=>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,t));

        internal static Balance Brace(T6Guard guard,float now)
        {
            var up=guard.Lift(now);
            var absorb=guard.Impact(now);
            var push=guard.Pulse(now);
            return new Balance(new Vector3(.016f*up,-.033f*up,.022f*up-.037f*absorb+.029f*push),
                -7f*up+3.2f*absorb-4f*push,3.5f*up);
        }

        // Draw back the throwing shoulder, transfer the weight through the
        // gameplay event, then follow across the body and come back to rest.
        internal static Balance Delivery(bool blade,float age,float eventAt,float duration)
        {
            float wind=eventAt*(blade?.38f:.56f);
            float follow=eventAt+(duration-eventAt)*.27f;
            float pass=Ease(wind,eventAt,age);
            float prepare=Ease(0,wind,age)*(1-pass);
            float drive=pass*(1-Ease(follow,duration,age));
            float finish=Ease(eventAt,follow,age)*(1-Ease(follow,duration,age));
            float windYaw=blade?6.5f:9f;
            float finishYaw=blade?5f:3.5f;
            var shift=new Vector3(.011f*prepare-(blade?.021f:.012f)*finish,
                -.007f*prepare-.016f*drive,-.014f*prepare+.027f*drive-.005f*finish);
            return new Balance(shift,windYaw*prepare-9f*drive-finishYaw*finish,
                windYaw*.46f*prepare-4.2f*drive-1.2f*finish);
        }

        internal static Balance Maul(D8Action stroke)
        {
            if(stroke.Winding)
            {
                float tuck=Ease(0,.84f,stroke.Charge);
                return new Balance(new Vector3(.023f,.014f,-.035f)*tuck,14f*tuck,5.75f*tuck);
            }
            if(!stroke.Moving)return default;
            float t=stroke.Age,pass=stroke.ContactTime;
            float through=Ease(.23f*pass,pass,t);
            float load=(1-through)*(stroke.Heavy?Ease(0,.84f,stroke.Charge):Ease(0,.24f*pass,t));
            float into=through*(1-Ease(pass+.082f,stroke.Period,t));
            float sign=stroke.Reverse?-1:1;
            float wind=(stroke.Heavy?14f:10f)*load;
            float turn=(stroke.Heavy?19f:17.5f)*into;
            var shift=new Vector3(sign*(.023f*load-.031f*into),
                (stroke.Heavy?.014f:-.008f)*load-(stroke.Heavy?.067f:.023f)*into,
                -.035f*load+(stroke.Heavy?.068f:.047f)*into-.019f*stroke.Recoil);
            return new Balance(shift,sign*(wind-turn),sign*(.41f*wind-.36f*turn));
        }

        internal static Balance Reload(float progress)
        {
            float reach=Ease(.04f,.31f,progress)*(1-Ease(.54f,.9f,progress));
            float seat=Ease(.53f,.71f,progress)*(1-Ease(.71f,.95f,progress));
            return new Balance(new Vector3(-.012f*reach,-.012f*reach-.006f*seat,.009f*reach),
                6f*reach-2.1f*seat,2.3f*reach-.8f*seat);
        }

        internal static Balance Deploy(float elapsed)
        {
            float press=Ease(0,.106f,elapsed)*(1-Ease(.144f,.34f,elapsed));
            return new Balance(new Vector3(-.009f,-.008f,.012f)*press,5.5f*press,2f*press,.6f*press);
        }
    }

    // Dimensions from the last collar ring and the inner helmet cuff in
    // Tools/Atelier/suit.py, relative to their own pivots. Unlike the view,
    // the pressure seal has to stay attached when a landing shortens the torso.
    internal static Pose Helmet(Vector3 collar,Quaternion facing,float pitch,float lean,Vector2 gaze)
    {
        float nod=Mathf.Clamp(Mathf.Clamp(pitch*.53f,-26f,38f)+gaze.y,-33f,45f);
        var q=facing*Quaternion.Euler(nod,gaze.x,-lean*7f);
        return new Pose(collar-q*new Vector3(0,-.106f,.013f),q);
    }

    internal static Vector2 Attention(Vector3 head,Quaternion facing,float pitch,Vector3 equipment,
        float inspection,float reload)
    {
        float loading=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.025f,.235f,reload))*
            (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.673f,.962f,reload)));
        float amount=Mathf.Max(inspection*.91f,loading*.64f);
        if(amount<=0) return Vector2.zero;
        var v=Quaternion.Inverse(facing)*(equipment-head);
        float z=Mathf.Max(.074f,v.z);
        float yaw=Mathf.Atan2(v.x,z)*Mathf.Rad2Deg;
        float nod=Mathf.Atan2(-v.y,Mathf.Sqrt(v.x*v.x+z*z))*Mathf.Rad2Deg;
        return new Vector2(Mathf.Clamp(yaw,-27f,27f),
            Mathf.Clamp(nod-Mathf.Clamp(pitch*.53f,-26f,38f),-21f,28f))*amount;
    }

    // Both hands are attached to the same gun. Bring that whole silhouette
    // back into reach rather than pulling individual fingers off the stock.
    internal static Vector3 GripShift(Vector3 left,Vector3 right,float leftLength,float rightLength)
    {
        float a=UpperArm+leftLength-.008f, b=UpperArm+rightLength-.008f;
        if(left.sqrMagnitude<=a*a && right.sqrMagnitude<=b*b) return Vector3.zero;
        Vector3 shift=Vector3.zero;
        for(int i=0;i<6;i++)
        {
            var first=left+shift;
            if(first.sqrMagnitude>a*a) shift+=first*(a/first.magnitude-1f);
            var other=right+shift;
            if(other.sqrMagnitude<=b*b) break;
            shift+=other*(b/other.magnitude-1f);
        }
        return shift;
    }

    internal static Vector3 Elbow(Vector3 shoulder,Vector3 wrist,float lower,Quaternion facing,int side)
    {
        Vector3 line=wrist-shoulder;
        float span=line.magnitude;
        var axis=span>.00001f?line/span:facing*Vector3.forward;
        float d=Mathf.Clamp(span,Mathf.Abs(UpperArm-lower)+.002f,UpperArm+lower-.003f);
        float v=(d*d+lower*lower-UpperArm*UpperArm)/(2*d);
        float offset=Mathf.Sqrt(Mathf.Max(0,lower*lower-v*v));
        var guide=Vector3.ProjectOnPlane(facing*new Vector3(.68f*side,-1,-.43f),axis);
        if(guide.sqrMagnitude<.0001f)guide=Vector3.ProjectOnPlane(facing*Vector3.back,axis);
        return wrist-v*axis+offset*guide.normalized;
    }

    // Both inputs are shoulder-relative vectors in the unscaled chest frame.
    // A bent elbow can move on a circle around the shoulder-to-wrist line.
    // Intersect that circle with the outer envelope of the pack and bottle.
    // This changes the bend plane only. The wrist and both bone lengths stay fixed.
    internal static Vector3 ClearPack(Vector3 elbow,Vector3 wrist)
    {
        const float easing=.008f;
        if(elbow.z>=-.034f+easing)return elbow;
        // The canister projects further to the left than the back plate.
        // An elbow farther outboard can safely travel farther back.
        var outboard=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.005f,.055f,elbow.x));
        var plane=new Vector3(-.60f*outboard,0,1);
        float room=Vector3.Dot(elbow,plane)+.034f+.029f*outboard;
        if(room>=easing || wrist.sqrMagnitude<1e-6f)return elbow;
        var axis=wrist.normalized;
        var centre=axis*Vector3.Dot(elbow,axis);
        var radial=elbow-centre;
        var guide=plane-axis*Vector3.Dot(plane,axis);
        float magnitude=guide.magnitude,radius=radial.magnitude;
        if(magnitude<.0001f || radius<.0001f)return elbow;
        guide/=magnitude;
        float shortage=room< -easing?-room:(easing-room)*(easing-room)/(4f*easing);
        float along=Vector3.Dot(radial,guide);
        float reach=along+shortage/magnitude;
        if(reach>=radius)return centre+guide*radius;
        var tangent=radial-guide*along;
        if(tangent.sqrMagnitude<1e-10f)
        {
            tangent=Vector3.Cross(guide,axis);
            if(tangent.y>0)tangent=-tangent;
        }
        return centre+guide*reach+tangent.normalized*Mathf.Sqrt(Mathf.Max(0,radius*radius-reach*reach));
    }

    public static Vector3 Hinge(Vector3 hip, Vector3 ankle, Vector3 front)
    {
        var line=ankle-hip;
        float distance=line.magnitude;
        Vector3 axis=distance>.00001f ? line/distance : Vector3.down;
        var guide=Vector3.ProjectOnPlane(front,axis);
        if(guide.sqrMagnitude<1e-6f)
            guide=Vector3.ProjectOnPlane(Mathf.Abs(axis.x)<.6f?Vector3.right:Vector3.forward,axis);
        float d=Mathf.Clamp(distance,Mathf.Abs(Upper-Lower)+.002f,Span);
        float a=(d*d+Upper*Upper-Lower*Lower)/(2*d);
        var bend=Mathf.Sqrt(Mathf.Max(0f,Upper*Upper-a*a));
        // At a bevel or high ledge, share any unavoidable extra reach between both links.
        return hip+axis*(a+(distance-d)*.5f)+guide.normalized*bend;
    }

    /// <summary>Critical damping in closed form. A landing begins at zero displacement
    /// with non-zero speed, so a position-only overshoot guard would suppress the first beat.</summary>
    public static void Recover(float dt,bool steady,ref float displacement,ref float velocity)
    {
        if(steady) { displacement=velocity=0; return; }
        const float rate=18.5f;
        float scale=Mathf.Exp(-rate*dt);
        float impulse=velocity+displacement*rate;
        displacement=(displacement+impulse*dt)*scale;
        velocity=(velocity-impulse*(rate*dt))*scale;
        if(Mathf.Abs(displacement)<.00001f && Mathf.Abs(velocity)<.0002f)displacement=velocity=0;
    }

    public static float PelvisLimit(Vector3 hip, Vector3 ankle)
    {
        Vector3 delta=ankle-hip;
        return ankle.y+Mathf.Sqrt(Mathf.Max(.04f,Span*Span-delta.x*delta.x-delta.z*delta.z));
    }

    internal readonly struct Footfall
    {
        internal readonly Vector3 Point;
        internal readonly float Yaw,Pitch,Rise;
        internal readonly bool Loaded;
        internal Footfall(Vector3 point,float yaw,float pitch,float rise,bool loaded)
        {
            Point=point; Yaw=yaw; Pitch=pitch; Rise=rise; Loaded=loaded;
        }
    }

    // The stance changes width while stepping. During a stationary squat
    // the pelvis and knees move independently of the planted boots.
    internal struct Stance
    {
        internal Stop Recovery;
        internal float Low;
        private bool striding;

        internal void Advance(in Footfall left,in Footfall right,float heading,float low,
            float dt,bool moving,bool reset)
        {
            if(reset || moving)
            {
                Recovery=default;
                Low=low;
            }
            else if(striding)Recovery=new Stop(left,right,heading);
            striding=moving;
            if(Recovery.Active)Recovery.Advance(dt);
        }
    }

    // A wall can stop the controller in one frame. Keep the weight on the
    // loaded boot while the free boot lands, then pick up the trailing boot.
    // Neither foot is interpolated across the floor while bearing weight.
    internal struct Stop
    {
        private const float Land=.12f, Recover=.14f;
        private readonly Footfall left,right;
        private readonly int lead;
        private float elapsed;
        internal readonly float Heading;
        internal readonly bool Active=>lead!=0 && elapsed<Land+Recover;

        internal Stop(Footfall a,Footfall b,float heading)
        {
            left=a; right=b;
            Heading=heading;
            lead=a.Loaded!=b.Loaded?(a.Loaded?1:-1):a.Rise<=b.Rise?-1:1;
            elapsed=0;
        }
        internal void Advance(float dt)=>elapsed+=dt;

        internal readonly Footfall At(int side,Vector3 target,float yaw)
        {
            var start=side<0?left:right;
            float t=side==lead?elapsed/Land:(elapsed-(start.Loaded?Land:0f))/Recover;
            if(t<=0f)return start;
            if(t>=1f)return new Footfall(target,yaw,0,0,true);
            float f=Mathf.SmoothStep(0,1,t);
            var point=Vector3.Lerp(start.Point,target,f);
            float span=Vector3.Distance(start.Point,target);
            float arc=4*t*(1-t);
            float rise=start.Rise*(1-f)+arc*arc*Mathf.Clamp(.017f+.117f*span-.4f*start.Rise,0,.065f);
            return new Footfall(point,Mathf.LerpAngle(start.Yaw,yaw,f),start.Pitch*(1-f),rise,false);
        }
    }

    // At rest the soles stay fixed through small sight adjustments. A larger
    // turn moves the outside foot first, then draws up the trailing foot.
    // Very fast mouse turns may drag the stance to the anatomical twist limit.
    internal struct Pivot
    {
        private float left,right,start,progress;
        private int moving;
        internal readonly float Heading(int side)=>side<0?left:right;
        internal readonly float Lift(int side)
        {
            if(side!=moving)return 0f;
            float arch=4f*progress*(1f-progress);
            return .043f*arch*arch;
        }

        internal void Advance(float heading,float dt,bool reset)
        {
            if(reset)
            {
                left=right=heading;
                moving=0;
                return;
            }
            const float limit=58f;
            left=heading+Mathf.Clamp(Mathf.DeltaAngle(heading,left),-limit,limit);
            right=heading+Mathf.Clamp(Mathf.DeltaAngle(heading,right),-limit,limit);
            if(moving==0)
            {
                float l=Mathf.DeltaAngle(left,heading),r=Mathf.DeltaAngle(right,heading);
                float spread=Mathf.Abs(l-r);
                if(Mathf.Max(Mathf.Abs(l),Mathf.Abs(r))<19f && spread<8f)return;
                moving=spread<1f?(r>0?1:-1):Mathf.Abs(l)>Mathf.Abs(r)?-1:1;
                start=Heading(moving);
                progress=0;
            }
            float delta=Mathf.DeltaAngle(start,heading);
            progress=Mathf.Min(1,progress+dt*(5.6f+.032f*Mathf.Abs(delta)));
            float liftOff=Mathf.SmoothStep(1f,0f,progress);
            float next=heading-Mathf.Clamp(delta*liftOff,-limit,limit);
            if(moving<0)left=next;
            else right=next;
            if(progress>=1f)moving=0;
        }
    }

    public readonly struct Step
    {
        public readonly float Travel, Rise, Roll, Support, Width;
        public Step(float travel,float rise,float roll,float support,float width=.113f)
        {
            Travel=travel; Rise=rise; Roll=roll; Support=support; Width=width;
        }
    }

    public static Step Stride(float cycle,float speed,float time,float low,float run,float lateral=0f)
    {
        float t=Mathf.Repeat(cycle,1f);
        float dist=Mathf.Max(.01f,speed*time);
        float half=Mathf.Min(.318f+.056f*run-.081f*low,dist*.245f);
        // A side step opens the stance before landing. Clamping the boot
        // against a moving centre line would pull a loaded foot over the deck.
        lateral=Mathf.Abs(lateral);
        half=Mathf.Min(half,.18f/Mathf.Max(.1f,lateral));
        float width=.113f+Mathf.Max(.04f*low,.019f*run+half*lateral);
        float support=2*half/dist;
        if(t<=support)
            return new Step(half-t*dist,0f,0f,1f,width);

        // Match both position and velocity at toe-off and heel strike. The
        // eighth powers localise the backward motion to the ends of the arc.
        float s=(t-support)/(1f-support);
        float dip=Mathf.Sin(Mathf.PI*s);
        float z=Mathf.Lerp(-half,half,s*s*(3-2*s));
        float u=1-s,uu=u*u,ss=s*s;
        float a=uu*uu,b=ss*ss;
        z-=(dist-2*half)*(s*a*a-u*b*b);
        float high=(.128f+.115f*run-.049f*low)*dip*dip*(1.23f-.46f*s);
        float angle=(25f+20f*run-9f*low)*Mathf.Sin(s*2*Mathf.PI)*dip+6f*dip;
        return new Step(z,high,angle,0f,width);
    }
}
