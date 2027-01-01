using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Drives only the dedicated presentation child. Navigation, hit detection, firing
/// and the actor's lifetime remain entirely owned by the encounter and EnemyAI.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(30)]
public sealed class SentinelPose : MonoBehaviour, ISentinelBore
{
    // A shot's effects can use this socket after LateUpdate. The next shot from
    // the heavy starts on the three-tube tool, then alternates sides.
    public Transform Muzzle { get; private set; }
    // Charge the physical barrel that will fire, including the second salvo.
    public Transform ChargingMuzzle => heavy && Bound ? (firingRight ? armL.Muzzle : armR.Muzzle) : Muzzle;
    private Vector3 scoutAxis;

    bool ISentinelBore.TryGetChargingBore(out SentinelBore bore)
    {
        bore=default;
        if(!this || !Bound || Settled || !isActiveAndEnabled || !model)return false;
        var muzzle=ChargingMuzzle;
        if(!muzzle)return false;
        var axis=heavy ? (firingRight ? armL.Axis : armR.Axis) : scoutAxis;
        bore=new SentinelBore(muzzle.position,muzzle.TransformDirection(axis));
        return true;
    }

    public Transform EyeFocus { get; private set; }
    public bool Bound { get; private set; }
    public bool Settled { get; private set; }
    public float Charge { get; private set; }
    public float Recoil { get; private set; }
    public float Impact { get; private set; }
    internal float Brace { get; private set; }
    public enum ImpactZone { Body, Optics, Port, Starboard, PortLeg, StarboardLeg }
    public ImpactZone Struck { get; private set; }
    public Vector3 ImpactLocal { get; private set; }
    private Vector3 incoming = Vector3.back;
    private float flashRemaining;
    public int Footfalls { get; private set; }
    public float RotorPhase { get; private set; }
    public float LastGroundError { get; private set; }
    public float LastFootSlide { get; private set; }
    public bool LeftPlanted => heavy && left != null && !left.Swing;
    public bool RightPlanted => heavy && right != null && !right.Swing;

    private const float RootHeight = 1.09f;
    private const float RestTolerance = .072f;
    private EnemyAI actor;
    private Transform model;
    private bool heavy, falling, fireWasOn, hitWasOn, firingRight, preferLeft;
    private Vector3 restPosition, previousPosition, velocity;
    private Quaternion restRotation;
    private float previousYaw, yawSpeed, clock, scanOffset, aimYaw, aimPitch;
    private float fireAge, hitAge, hitSide, movement, deadRotor, dyingTime;
    private float supportDrop;
    private Joint hull, gimbal, iris, fin, weapon, torso, head;
    private Wing port, starboard;
    private Arm armL, armR;
    private Leg left, right;
    private Joint[] joints;
    private SupportPoint[] groundContacts;

    // Convert a delta in model coordinates into the FBX's rest frame once.
    // This handles imported axis correction and non-unit intermediary scales.
    private sealed class Joint
    {
        internal readonly Transform Node;
        internal readonly Quaternion Basis;
        internal readonly Vector3 Rest;
        private readonly Quaternion before, initial;
        private readonly Vector3 home, right, up, forward;
        private Quaternion collapseRotation;
        private Vector3 collapsePosition;

        internal Joint(Transform node, Transform space)
        {
            Node = node;
            Basis = Quaternion.Inverse(space.rotation) * node.rotation;
            initial = node.localRotation;
            before = initial * Quaternion.Inverse(Basis);
            home = node.localPosition;
            Rest = space.InverseTransformPoint(node.position);
            var parent = node.parent;
            right = parent.InverseTransformVector(space.TransformVector(Vector3.right));
            up = parent.InverseTransformVector(space.TransformVector(Vector3.up));
            forward = parent.InverseTransformVector(space.TransformVector(Vector3.forward));
        }

        internal void Rotate(Quaternion delta) => Node.localRotation = before * delta * Basis;
        internal void Rotate(float pitch, float yaw, float roll)
            => Rotate(Quaternion.Euler(pitch, yaw, roll));
        internal void Absolute(Quaternion world) => Node.rotation = world * Basis;
        internal void Slide(float x, float y, float z) => Node.localPosition = home + right*x + up*y + forward*z;
        internal void Reset() => Node.SetLocalPositionAndRotation(home, initial);
        internal void Capture()
        {
            collapseRotation = Node.localRotation;
            collapsePosition = Node.localPosition;
        }
        internal void Fall(float progress, float pitch = 0f, float yaw = 0f, float roll = 0f)
        {
            var target = before * Quaternion.Euler(pitch,yaw,roll) * Basis;
            Node.SetLocalPositionAndRotation(Vector3.Lerp(collapsePosition,home,progress),
                Quaternion.Slerp(collapseRotation,target,progress));
        }
    }

    private readonly struct SupportPoint
    {
        private readonly Transform node;
        private readonly Vector3 point;
        internal SupportPoint(Joint part, Transform space, Vector3 rest)
        {
            node = part.Node;
            point = node.InverseTransformPoint(space.TransformPoint(rest));
        }
        internal float Height => node.TransformPoint(point).y;
    }

    // This short-lived index is discarded after Bind. No transform search, mesh
    // access or animator allocations occur in the frame loop.
    private sealed class Rig
    {
        private readonly Dictionary<string,Transform> nodes = new Dictionary<string,Transform>(64);
        private readonly List<Joint> joints = new List<Joint>(24);
        private readonly List<SupportPoint> supports = new List<SupportPoint>(48);
        internal readonly Transform Space;

        internal Rig(Transform model)
        {
            Space = model;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                if (!nodes.ContainsKey(t.name)) nodes.Add(t.name,t);
        }
        internal Transform Get(string name)
        {
            if (nodes.TryGetValue(name,out var result)) return result;
            throw new InvalidOperationException($"Sentinel '{Space.name}' is missing socket '{name}'.");
        }
        internal Joint Part(string name)
        {
            var joint = new Joint(Get(name), Space);
            joints.Add(joint);
            return joint;
        }
        internal void Contact(Joint part, float x, float y, float z)
            => supports.Add(new SupportPoint(part,Space,new Vector3(x,y,z)));
        internal void Finish(SentinelPose pose)
        {
            pose.joints = joints.ToArray();
            pose.groundContacts = supports.ToArray();
        }
    }

    private sealed class Wing
    {
        internal readonly Joint Root, Duct, Rotor;
        internal readonly Vector3 Axis;
        internal readonly int Sign;
        internal Wing(Rig rig, string suffix, int s)
        {
            Sign = s;
            Root = rig.Part("Wing"+suffix);
            Duct = rig.Part("Duct"+suffix);
            Rotor = rig.Part("Rotor"+suffix);
            Axis = (rig.Space.InverseTransformPoint(rig.Get("RotorAxis"+suffix).position)-Rotor.Rest).normalized;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                rig.Contact(Duct,s*.623f+.245f*Mathf.Cos(a),.108f-.104f*Mathf.Sin(a),
                    -.068f+.219f*Mathf.Sin(a));
            }
        }
        internal void Spin(float phase) => Rotor.Rotate(Quaternion.AngleAxis(phase*Sign,Axis));
        internal void Hover(float phase, float beat, float bank, float drive, float charge,float struck)
        {
            Root.Rotate(-3f*beat-9f*struck,0f,Sign*(beat*4f - 7f*charge-14f*struck) - .3f*bank);
            Duct.Rotate(3f*beat+drive*7f+6f*struck,0f,-.6f*bank + Sign*(charge*6f+7f*struck));
            Spin(phase);
        }
        internal void Crash(float t, float phase, float ring)
        {
            Root.Fall(t,Sign*11f,Sign*8f,-Sign*(Sign>0 ? 42f : 31f)+3f*ring);
            Duct.Fall(t,Sign*17f+4f*ring,0f,Sign*(39f-7f*ring));
            Spin(phase);
        }
    }

    private sealed class Arm
    {
        internal readonly Joint Shoulder, Elbow, Cannon;
        internal readonly Transform Muzzle;
        internal readonly int Sign;
        internal readonly Vector3 RestBore, Axis;
        internal Arm(Rig rig, string suffix, int s)
        {
            Sign = s;
            Shoulder = rig.Part("Shoulder"+suffix);
            Elbow = rig.Part("Elbow"+suffix);
            Cannon = rig.Part("Cannon"+suffix);
            Muzzle = rig.Get("Muzzle"+suffix);
            Axis = Muzzle.InverseTransformDirection(rig.Space.forward);
            RestBore = rig.Space.InverseTransformPoint(Muzzle.position) - Cannon.Rest;
            rig.Contact(Shoulder,.612f*s,.42f,-.35f);
            rig.Contact(Shoulder,.636f*s,.592f,-.315f);
            rig.Contact(Elbow,.625f*s,-.054f,-.218f);
            rig.Contact(Cannon,.721f*s,-.082f,.39f);
            rig.Contact(Cannon,.616f*s,-.08f,.5f);
        }
        internal void Collapse(float t, float ring)
        {
            Shoulder.Fall(t,14f + Sign*5f,Sign*8f,Sign*26f);
            Elbow.Fall(t,29f - Sign*12f+2.8f*ring,-Sign*8f,0f);
            Cannon.Fall(t,3f-6f*ring,0f,(2f+4f*ring)*Sign);
        }
    }

    private sealed class Leg
    {
        private const float PivotDegrees = 38f, MaxStepSeconds = .32f, MinStepSeconds = .097f;
        internal readonly Joint Hip, Knee, Ankle, Toe;
        internal readonly Transform Sole;
        internal readonly Vector3 Upper, Lower, Pole, Home;
        internal readonly float UpperLength, LowerLength;
        internal Vector3 Foot, Start, LastHome, CurrentHome, HomeVelocity, PreviousSole;
        internal Quaternion Yaw, StartYaw;
        private Quaternion landingYaw;
        private Vector3 landing;
        private bool hasGoal;
        internal bool Swing, WasGrounded;
        internal float Elapsed, Duration, Lift, Pitch, Curl;
        internal float Gap => Flat(CurrentHome-Foot).magnitude;

        internal Leg(Rig rig, Transform owner, string suffix, int sign)
        {
            Hip = rig.Part("Hip"+suffix);
            Knee = rig.Part("Knee"+suffix);
            Ankle = rig.Part("Ankle"+suffix);
            Toe = rig.Part("Toe"+suffix);
            Sole = rig.Get("Sole"+suffix);
            Upper = Knee.Rest-Hip.Rest;
            Lower = Ankle.Rest-Knee.Rest;
            UpperLength = Upper.magnitude;
            LowerLength = Lower.magnitude;
            Pole = Vector3.ProjectOnPlane(Upper,Upper + Lower).normalized;
            Home = owner.InverseTransformPoint(Ankle.Node.position);
            float x = .322f*sign;
            rig.Contact(Ankle,x,-1.09f,-.157f);
            rig.Contact(Ankle,x,-1.03f,-.208f);
            rig.Contact(Knee,x,-.49f,-.328f);
            rig.Contact(Hip,.31f*sign,-.39f,-.304f);
            rig.Contact(Toe,x,-1.09f,.315f);
            rig.Contact(Toe,x,-1.02f,.347f);
            Reset(owner);
        }

        internal void Reset(Transform owner)
        {
            CurrentHome = LastHome = Foot = owner.TransformPoint(Home);
            HomeVelocity = Vector3.zero;
            Yaw = owner.rotation;
            Elapsed = Duration = Pitch = Curl = 0f;
            Swing = WasGrounded = false;
        }

        internal void Observe(Transform owner, float dt)
        {
            CurrentHome = owner.TransformPoint(Home);
            HomeVelocity = Vector3.ClampMagnitude(Flat(CurrentHome-LastHome) / dt,4f);
            LastHome = CurrentHome;
            if (!Swing) Foot.y = CurrentHome.y;
        }

        // A pivot can rotate almost around the inside ankle. Distance alone
        // would leave its tread behind until the machine faced backwards.
        internal float Demand(Transform owner)
            => Mathf.Max(Gap,.0076f * Quaternion.Angle(Yaw,owner.rotation));

        internal void Begin(Leg support,float turnRate)
        {
            Swing = true;
            Start = Foot;
            StartYaw = Yaw;
            Elapsed = 0f;
            float speed = support.HomeVelocity.magnitude;
            float used = Vector3.Dot(support.CurrentHome-support.Foot,support.HomeVelocity.normalized);
            // Allow the support leg to roll into the new step without letting
            // a long turn use up all its range of motion.
            float travel=(.29f-used)/Mathf.Max(.7f,speed);
            float pace=.486f/Mathf.Max(.8f,Mathf.Max(speed,HomeVelocity.magnitude));
            float pivot=PivotDegrees/Mathf.Max(1f,Mathf.Abs(turnRate));
            Duration=Mathf.Clamp(Mathf.Min(travel,Mathf.Min(pace,pivot)),MinStepSeconds,MaxStepSeconds);
            Lift=Mathf.Max(.062f,Mathf.Lerp(.045f,.114f,Mathf.Max(speed/2.5f,Gap/.65f)));
            hasGoal=false;
        }

        internal bool Advance(Transform owner,Leg support,float dt,Vector3 travelVelocity,float turnRate)
        {
            // A step started from rest may still have most of its swing left
            // when navigation reaches full speed. Re-evaluate the loaded ankle's
            // travel budget without jumping the airborne foot ahead in its arc.
            float speed = support.HomeVelocity.magnitude;
            // On a tight pivot the support velocity is tangential, so the
            // angular step budget from Begin remains the better prediction.
            if (speed > .7f && Duration > MinStepSeconds && Mathf.Abs(turnRate)*MaxStepSeconds < PivotDegrees)
            {
                float phase = Elapsed/Duration;
                float used = Vector3.Dot(support.CurrentHome-support.Foot,support.HomeVelocity/speed);
                float remaining = (.29f-used)/speed;
                float duration = Mathf.Max(MinStepSeconds,remaining / Mathf.Max(.001f,1f-phase));
                if (duration < Duration)
                {
                    Duration = duration;
                    Elapsed = phase*Duration;
                }
            }
            Elapsed += dt;
            float t = Mathf.Clamp01(Elapsed/Duration);
            float k = t*t*(3f-2f*t);
            // Predict the arc traced by the ankle around the body, separately
            // from the walker's straight-line velocity. Track a changing target
            // without snapping an airborne foot to the deck on reversals.
            const float lead=.083f;
            float wait=Mathf.Max(0f,Duration-Elapsed);
            float turn=turnRate*wait+Mathf.Clamp(lead*turnRate,-14f,14f);
            var future=owner.rotation*Quaternion.AngleAxis(turn,Vector3.up);
            var shift=travelVelocity*(wait+lead)+future*Home-owner.rotation*Home;
            Vector3 goal=CurrentHome+Vector3.ClampMagnitude(shift,.226f+wait*3.3f);
            if(!hasGoal)
            {
                landing=goal;
                landingYaw=future;
                hasGoal=true;
            }
            else
            {
                landing=Vector3.MoveTowards(landing,goal,dt*(4.4f-1.5f*k));
                landingYaw=Quaternion.RotateTowards(landingYaw,future,420f*dt);
            }
            float h = Mathf.Sin(t*Mathf.PI);
            h *= h;
            Foot = Vector3.Lerp(Start,landing,k) + Vector3.up*(Lift*h);
            Yaw = Quaternion.Slerp(StartYaw,landingYaw,k);
            Pitch = 8f*h*Mathf.Sin(2f*t*Mathf.PI);
            Curl = 5f*h;
            if (t<1f) return false;
            Swing = false;
            Foot = landing;
            Pitch = Curl = 0f;
            return true;
        }

        internal float SupportDrop(Transform space, Vector3 up)
        {
            if (Swing) return 0f;
            // The outside ankle can be beyond full extension when the walker
            // accelerates sideways out of cover. Solve for the minimum vertical
            // displacement of the hips that keeps the loaded foot reachable.
            Vector3 chord = Hip.Rest - space.InverseTransformPoint(Foot);
            float reach = UpperLength + LowerLength - .0004f;
            if (chord.sqrMagnitude <= reach*reach) return 0f;
            float height = Vector3.Dot(chord,up);
            float planarSq = chord.sqrMagnitude - height*height;
            return Mathf.Max(0f,height - Mathf.Sqrt(Mathf.Max(0f,reach*reach - planarSq)));
        }

        internal void Solve(SentinelPose pose)
        {
            Vector3 chord = pose.model.InverseTransformPoint(Foot) - Hip.Rest;
            float d = Mathf.Clamp(chord.magnitude,Mathf.Abs(UpperLength-LowerLength)+.0001f,
                UpperLength+LowerLength-.0001f);
            Vector3 axis = chord.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(Pole,axis).normalized;
            float along = (UpperLength*UpperLength - LowerLength*LowerLength + d*d) / (2f*d);
            float rise = Mathf.Sqrt(Mathf.Max(0f,UpperLength*UpperLength - along*along));
            Vector3 upper = axis*along + bend*rise;
            Vector3 lower = axis*d - upper;
            Quaternion space = pose.model.rotation;
            Hip.Absolute(space * Quaternion.FromToRotation(Upper,upper));
            Knee.Absolute(space * Quaternion.FromToRotation(Lower,lower));
            Ankle.Absolute(Yaw * Quaternion.AngleAxis(Pitch,Vector3.right));
            Toe.Rotate(Curl,0f,0f);
            Vector3 contact = Sole.position;
            if (!Swing)
            {
                float floor = pose.transform.position.y-RootHeight;
                pose.LastGroundError = Mathf.Max(pose.LastGroundError,Mathf.Abs(contact.y-floor));
                if (WasGrounded)
                    pose.LastFootSlide = Mathf.Max(pose.LastFootSlide,Flat(contact-PreviousSole).magnitude);
            }
            WasGrounded = !Swing;
            PreviousSole = contact;
        }

        internal void Collapse(float t, int sign, float ring)
        {
            Hip.Fall(t,18f+sign*7f,sign*12f,sign*9f);
            Knee.Fall(t,-45f+sign*6f);
            Ankle.Fall(t,28f,0f,sign*8f);
            Toe.Fall(t,11f+11f*ring);
        }
    }

    public void Bind(EnemyAI source, Transform visual)
    {
        if (source == null || source.transform != transform)
            throw new ArgumentException("The pose must be on its owning actor.",nameof(source));
        Setup(source.Type,visual);
        actor = source;
        source.BindBore(this);
    }

    // The field guide owns only the visual child. No EnemyAI, noise listener or hit volume.
    internal void MountDisplay(EnemyType type,Transform visual)=>Setup(type,visual);

    internal void ShowDisplay(float dt, Vector3 aim,float charge,bool fire,bool brace)
        =>Evaluate(dt,aim,.85f,charge,false,fire,false,0,false,brace);

    private void Setup(EnemyType type, Transform visual)
    {
        if (visual == null || visual.parent != transform)
            throw new ArgumentException("Expected a dedicated presentation child.",nameof(visual));
        if (Bound) Restore();
        Bound = false;
        actor = null;
        model = visual;
        restPosition = model.localPosition;
        restRotation = model.localRotation;
        heavy = type==EnemyType.Guardian;
        var rig = new Rig(model);
        Muzzle = rig.Get("Muzzle");
        scoutAxis = Muzzle.InverseTransformDirection(model.forward);
        EyeFocus = rig.Get("EyeFocus");
        if (heavy)
        {
            torso = rig.Part("Torso");
            head = rig.Part("Head");
            armL = new Arm(rig,"L",-1);
            armR = new Arm(rig,"R",1);
            left = new Leg(rig,transform,"L",-1);
            right = new Leg(rig,transform,"R",1);
            foreach (int s in new[] {-1,1})
            {
                rig.Contact(torso,.231f*s,.172f,-.462f);
                rig.Contact(torso,.231f*s,.632f,-.462f);
                rig.Contact(torso,.232f*s,.728f,-.397f);
                rig.Contact(head,.225f*s,.625f,-.184f);
            }
            rig.Contact(torso,-.247f,1.007f,-.362f);
            rig.Contact(torso,0f,.263f,-.468f);
        }
        else
        {
            hull = rig.Part("Hull");
            gimbal = rig.Part("Gimbal");
            iris = rig.Part("Iris");
            fin = rig.Part("Fin");
            weapon = rig.Part("Weapon");
            port = new Wing(rig,"L",-1);
            starboard = new Wing(rig,"R",1);
            rig.Contact(weapon,0f,-.103f,.413f);
            rig.Contact(gimbal,0f,.456f,.394f);
            rig.Contact(fin,-.119f,.864f,-.398f);
            foreach (int s in new[] {-1,1})
            {
                rig.Contact(hull,s*.15f,-.524f,.088f);
                rig.Contact(hull,s*.165f,-.34f,.126f);
                rig.Contact(gimbal,s*.194f,.59f,.356f);
                rig.Contact(gimbal,s*.164f,.456f,.34f);
            }
        }
        rig.Finish(this);
        previousPosition = transform.position;
        previousYaw = transform.eulerAngles.y;
        velocity = Vector3.zero;
        clock = yawSpeed = movement = aimYaw = aimPitch = dyingTime = supportDrop = 0f;
        scanOffset = Mathf.Repeat(previousPosition.x*1.73f + previousPosition.z*.63f,Mathf.PI*2f);
        fireAge = hitAge = 10f;
        Struck=ImpactZone.Body;
        ImpactLocal=Vector3.zero;
        incoming=Vector3.back;
        flashRemaining=0f;
        hitSide = previousPosition.x < 0f ? -1f : 1f;
        fireWasOn = hitWasOn = falling = Settled = firingRight = false;
        preferLeft = true;
        Footfalls = 0;
        RotorPhase = LastGroundError = LastFootSlide = Recoil = Impact = Charge = Brace = 0f;
        Bound = true;
    }

    private void Restore()
    {
        if (model) model.SetLocalPositionAndRotation(restPosition,restRotation);
        foreach (var joint in joints)
            if (joint.Node) joint.Reset();
    }

    private void CommitTube()
    {
        firingRight = !firingRight;
        Muzzle = firingRight ? armR.Muzzle : armL.Muzzle;
    }

    internal void FreezeShot(bool gameOver,bool justFired)
    {
        // The lethal shot can freeze the world in Update, before the
        // pose sees its rising edge. Latch the tube without advancing time.
        if(!gameOver || !heavy || fireWasOn || !justFired || !Bound || Settled)return;
        CommitTube();
        fireWasOn=true;
    }

    private void LateUpdate()
    {
        if (!Bound || Settled || !actor || !model) return;
        if (Time.timeScale<=0f || Time.deltaTime<=0f)
        {
            FreezeShot(MissionDirector.IsGameOver,actor.State!=EnemyState.Dead && actor.FireFlashRemaining>0f);
            return;
        }
        float remaining=actor.HitFlashRemaining;
        if(remaining>0f && (remaining>flashRemaining+.0001f || !hitWasOn))
            RegisterImpact(actor.LastImpactPoint,actor.LastImpactDirection);
        flashRemaining=remaining;
        Evaluate(Time.deltaTime,actor.AimPoint,actor.Alert01,actor.AttackWindup01,
            remaining>0f,actor.FireFlashRemaining>0f,actor.State==EnemyState.Dead,
            actor.DeathElapsed,actor.IsRadioing,actor.BraceAge>=0f);
    }

    private void RegisterImpact(Vector3 point,Vector3 direction)
    {
        incoming=direction.sqrMagnitude>.00001f ? transform.InverseTransformDirection(direction.normalized) : Vector3.back;
        var local=transform.InverseTransformPoint(point);
        // Area damage can omit a surface point. Do not infer a side from
        // the world origin or an arbitrary AI spawn location.
        if(local.sqrMagnitude>1.8f || direction.sqrMagnitude<.00001f) local=Vector3.zero;
        ImpactLocal=local;
        hitSide=Mathf.Clamp(local.x/.37f-incoming.x*.21f,-1f,1f);
        if(heavy && local.y<-.22f) Struck=local.x<0f ? ImpactZone.PortLeg : ImpactZone.StarboardLeg;
        else if(Mathf.Abs(local.x)>(heavy ? .349f : .326f))
            Struck=local.x<0f ? ImpactZone.Port : ImpactZone.Starboard;
        else Struck=local.y>.358f ? ImpactZone.Optics : ImpactZone.Body;
        hitAge=0f;
    }

    private float SideImpulse(int sign)
        => Struck==(sign<0 ? ImpactZone.Port : ImpactZone.Starboard) ? Impact : 0f;

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    private static float Follow(float dt, float sharpness) => 1f-Mathf.Exp(-dt*sharpness);
    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t*t*(3f-2f*t);
    }

    private void Evaluate(float dt, Vector3 target, float alert, float charge, bool hit, bool fired,
        bool dead, float deathElapsed, bool radio, bool bracing)
    {
        if (dt <= 0f || !Bound || Settled || !model) return;
        if (dead || falling)
        {
            Collapse(deathElapsed,dt);
            return;
        }

        var position = transform.position;
        float yaw = transform.eulerAngles.y;
        var displacement = Flat(position-previousPosition);
        bool discontinuity = dt>.25f || displacement.sqrMagnitude>1f;
        if (discontinuity && heavy) { left.Reset(transform); right.Reset(transform); supportDrop = 0f; }
        Vector3 speed = discontinuity ? Vector3.zero : Vector3.ClampMagnitude(displacement/dt,7f);
        float turn = discontinuity ? 0f : Mathf.Clamp(Mathf.DeltaAngle(previousYaw,yaw)/dt,-320f,320f);
        velocity = Vector3.Lerp(velocity,transform.InverseTransformDirection(speed),Follow(dt,13f));
        yawSpeed = Mathf.Lerp(yawSpeed,turn,Follow(dt,9f));
        previousPosition = position;
        previousYaw = yaw;
        movement = Mathf.Clamp01(velocity.magnitude/(heavy ? 2.35f : 3.8f));
        clock = clock+dt;
        // Compress the legs and tuck both tools on a defensive step. Look
        // remains independently stabilized. Restore aim before a new shot.
        float guard = heavy && bracing && !fired && charge<=0f ? 1f : 0f;
        Brace = Mathf.Lerp(Brace,guard,Follow(dt,guard>Brace ? 11f : 18f));
        Charge = Mathf.Lerp(Charge,Mathf.Clamp01(charge),Follow(dt,charge>Charge ? 18f : 24f));
        if (hit && !hitWasOn) hitAge = 0f;
        if (fired && !fireWasOn)
        {
            fireAge = 0f;
            if (heavy) CommitTube();
        }
        hitWasOn = hit;
        fireWasOn = fired;
        Impact = Mathf.Exp(-hitAge * 11f) * Mathf.Cos(hitAge*23f);
        Recoil = Mathf.Exp(-fireAge * (heavy ? 13f : 16f));
        hitAge = Mathf.Min(10f, hitAge+dt);
        fireAge = Mathf.Min(10f,fireAge+dt);

        float scan = Mathf.Sin(clock*1.61f + scanOffset);
        Vector3 direction = transform.InverseTransformDirection(target - (position + Vector3.up*.46f));
        float demandYaw = Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        float demandPitch = -Mathf.Atan2(direction.y,Flat(direction).magnitude)*Mathf.Rad2Deg;
        float attentiveness = Mathf.Max(alert,charge);
        aimYaw = Mathf.Lerp(aimYaw,Mathf.Lerp(scan*(heavy ? 8f : 14f),
            Mathf.Clamp(demandYaw,-32f,32f),attentiveness),Follow(dt,14f));
        aimPitch = Mathf.Lerp(aimPitch,Mathf.Lerp(2f+Mathf.Cos(clock*1.33f+scanOffset)*2.5f,
            Mathf.Clamp(demandPitch,-26f,32f),attentiveness),Follow(dt,14f));
        if (heavy) Walk(dt,target,attentiveness,radio,speed,turn);
        else Fly(dt,target,attentiveness,radio);
    }

    private void Fly(float dt, Vector3 target, float alert, bool radio)
    {
        float cycle = clock*3.45f+scanOffset;
        float beat = Mathf.Sin(cycle);
        float y = (.039f*beat+.009f*Mathf.Sin(cycle*2.31f))*(1f-.68f*alert);
        float bank = Mathf.Clamp(-yawSpeed*.033f - velocity.x*3.1f,-14f,14f);
        float pitch = Mathf.Clamp(velocity.z*2.3f,-8f,11f);
        var strike=incoming*(Impact*.042f);
        hull.Slide(.012f*Mathf.Cos(cycle*.69f)+strike.x,y - .027f*Charge + .013f*Impact+strike.y,-.048f*Recoil+strike.z);
        hull.Rotate(pitch-5f*Recoil+incoming.z*9f*Impact,-yawSpeed*.018f+7f*hitSide*Impact,
            bank-hitSide*9f*Impact);
        float spin = 760f + movement*465f + Charge*355f;
        RotorPhase = Mathf.Repeat(RotorPhase+dt*spin,360f);
        port.Hover(RotorPhase,beat,bank,movement,Charge,SideImpulse(-1));
        starboard.Hover(RotorPhase,beat,bank,movement,Charge,SideImpulse(1));
        // Independent gimbal stabilizes the optic while the airframe banks.
        float opticalKick=Struck==ImpactZone.Optics ? 11f : 2f;
        gimbal.Absolute(model.rotation * Quaternion.Euler(aimPitch+opticalKick*Impact,aimYaw,bank*.15f));
        iris.Rotate(0f,0f,Mathf.Sin(cycle*.68f)*21f+Charge*120f-Recoil*30f);
        fin.Rotate(-pitch + (radio ? 17f : 4f)*Mathf.Cos(cycle*1.23f),0f,bank*.2f);
        weapon.Slide(0f,0f,.013f*Charge-.05f*Recoil);
        AimTool(weapon,weapon.Node.position,target,alert,9f+pitch*.3f,0f);
    }

    private void Walk(float dt, Vector3 target, float alert, bool radio,Vector3 speed,float turn)
    {
        left.Observe(transform,dt);
        right.Observe(transform,dt);
        if (!left.Swing && !right.Swing)
        {
            float a = left.Demand(transform);
            float b = right.Demand(transform);
            float tolerance = speed.sqrMagnitude > .0144f ? .042f : RestTolerance;
            if (Mathf.Max(a,b)>tolerance)
            {
                // Share a long arc between both legs, even when the outside
                // ankle has travelled much further than the inside ankle.
                bool alternate=Mathf.Abs(a-b)<.01f || Mathf.Min(a,b)>.049f;
                bool chooseL = alternate ? preferLeft : a>b;
                if (chooseL) left.Begin(right,turn);
                else right.Begin(left,turn);
                preferLeft = !chooseL;
            }
        }
        Leg active = left.Swing ? left : right.Swing ? right : null;
        float step = 0f;
        if (active != null)
        {
            if (active.Advance(transform,active==left ? right : left,dt,speed,turn)) Footfalls++;
            float t = Mathf.Clamp01(active.Elapsed/active.Duration);
            step = (active==left ? 1f : -1f)*Mathf.Sin(t*Mathf.PI);
        }
        float breathing = Mathf.Sin(clock*2.51f+scanOffset);
        float bob = .013f*step*step - .032f*Charge - .022f*Impact + .003f*breathing - .045f*Brace;
        model.localPosition = restPosition + new Vector3(step*.016f,bob,0f)+Flat(incoming)*(.012f*Impact);
        // Share one adjustment between both hips. Let the chassis rise smoothly
        // when the loaded leg lifts, without displacing the actor or its collider.
        var up = model.InverseTransformDirection(Vector3.up);
        float drop = Mathf.Max(left.SupportDrop(model,up),right.SupportDrop(model,up));
        supportDrop = Mathf.Max(Mathf.Min(drop,.14f),Mathf.MoveTowards(supportDrop,0f,dt*.55f));
        model.position -= model.TransformVector(up*supportDrop);
        LastGroundError = LastFootSlide = 0f;
        left.Solve(this);
        right.Solve(this);

        float twist = Mathf.Clamp(aimYaw*.43f - yawSpeed*.017f,-15f,15f);
        torso.Rotate(2f*movement - 4.3f*Recoil + 6f*incoming.z*Impact + 4.1f*Charge + 8f*Brace,
            twist + step*3.7f+hitSide*(7f*Impact+9f*Brace),step*2.2f - hitSide*5f*Impact);
        float opticalKick=Struck==ImpactZone.Optics ? 10f : 3f;
        head.Absolute(model.rotation * Quaternion.Euler(aimPitch-3f*Recoil+opticalKick*incoming.z*Impact,
            aimYaw + (radio ? 4f : 0f),step*.65f));
        SwingArm(armL,target,alert,step,!firingRight);
        SwingArm(armR,target,alert,step,firingRight);
    }

    private void SwingArm(Arm arm, Vector3 target, float alert, float step, bool activeShot)
    {
        float s = arm.Sign;
        float kick = activeShot ? Recoil : 0f;
        float pendulum = 5f*step*s*(1f-alert);
        float struck=SideImpulse(arm.Sign);
        arm.Shoulder.Rotate(pendulum-5f*Charge-4f*kick-10f*struck+7f*Brace,6f*s*struck,s*(4f+Charge*3f-7f*struck));
        arm.Elbow.Rotate(4f*(1f-alert)-Charge*3f-kick*4.3f+8f*struck-11f*Brace,0f,0f);
        arm.Cannon.Slide(0f,0f,.018f*Charge-.067f*kick-.032f*Brace);
        Vector3 crossSection = arm.RestBore - Vector3.forward*arm.RestBore.z;
        Vector3 origin = arm.Cannon.Node.position + model.rotation*crossSection;
        AimTool(arm.Cannon,origin,target,alert*(1f-Brace),10f+pendulum+7f*Brace,kick);
    }

    private void AimTool(Joint tool, Vector3 origin, Vector3 target, float alert, float idlePitch, float kick)
    {
        Vector3 v = model.InverseTransformDirection(target-origin);
        float yaw = Mathf.Clamp(Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg,-SentinelBore.YawLimit,SentinelBore.YawLimit);
        float elevation = Mathf.Clamp(-Mathf.Atan2(v.y,Flat(v).magnitude)*Mathf.Rad2Deg,-SentinelBore.PitchLimit,SentinelBore.PitchLimit);
        tool.Absolute(model.rotation*Quaternion.Euler(Mathf.Lerp(idlePitch,elevation,alert)-kick*3.3f,
            Mathf.Lerp(aimYaw*.28f,yaw,alert),0f));
    }

    private void Collapse(float reportedTime, float dt)
    {
        if (!falling)
        {
            falling = true;
            dyingTime = Mathf.Max(0f,reportedTime);
            deadRotor = RotorPhase;
            foreach (Joint joint in joints) joint.Capture();
        }
        else dyingTime = Mathf.Max(reportedTime,dyingTime+dt);

        float life = heavy ? 1.18f : .91f;
        float t = Mathf.Clamp01(dyingTime/life);
        float bottom = Ease(t*1.48f);
        float fold = Ease(t*1.23f);
        float bounce = Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.68f)/.24f));
        float anticipation = Mathf.Sin(Mathf.PI*bottom);
        // A short, damped vibration after the chassis strikes the deck. Both
        // the displacement and its derivative reach zero at the pose cutoff.
        float u = Mathf.Clamp01((t-.68f)/.32f);
        float attenuation = (1f-u)*(1f-u);
        float ringL = Mathf.Sin(u*16.5f)*attenuation;
        float ringR = Mathf.Sin(u*21.1f)*attenuation;
        model.localPosition = restPosition;
        if (heavy)
        {
            model.localRotation = restRotation * Quaternion.Euler(-84f*bottom+3f*bounce,
                11f*bottom,-6f*bottom);
            torso.Fall(fold,15f-7f*anticipation,-7f,6f);
            head.Fall(fold,17f-3.8f*ringL,-13f,-8f);
            armL.Collapse(fold,ringL);
            armR.Collapse(fold,ringR);
            left.Collapse(fold,-1,ringR);
            right.Collapse(fold,1,ringL);
        }
        else
        {
            model.localRotation = restRotation * Quaternion.Euler(95f*bottom-5f*bounce,
                23f*bottom,-11f*bottom);
            hull.Fall(fold);
            fin.Fall(fold,-31f+12f*ringL);
            gimbal.Fall(fold,14f,23f);
            iris.Fall(fold);
            weapon.Fall(fold,27f);
            RotorPhase = Mathf.Repeat(deadRotor + 280f*(1f-Mathf.Pow(1f-t,3f)),360f);
            port.Crash(fold,RotorPhase,ringL);
            starboard.Crash(fold,RotorPhase,ringR);
        }
        // These probes live on moving extremities, not a world AABB. Only the
        // model is displaced. The disabled AI, collider and nav agent are untouched.
        float min = float.PositiveInfinity;
        foreach (var contact in groundContacts) min = Mathf.Min(min,contact.Height);
        float floor = transform.position.y-RootHeight;
        float correction = Mathf.Max(-4.905f*dyingTime*dyingTime,floor-min);
        model.position += Vector3.up*(correction+(heavy ? .037f : .06f)*bounce);
        LastGroundError = Mathf.Abs(min+correction-floor);
        LastFootSlide = 0f;
        Recoil = Charge = Impact = Brace = 0f;
        Settled = t>=1f;
    }

#if UNITY_EDITOR || TIDE_QA
    internal string SupportForProbe => $"drop={supportDrop:F4} left={left.Gap:F4}/{left.Swing} right={right.Gap:F4}/{right.Swing}";

    // Drives the same pose path with a controlled clock and the actual imported FBX.
    public void BindForProbe(EnemyType type, Transform visual) => Setup(type,visual);
    public void ImpactForProbe(Vector3 point,Vector3 direction) => RegisterImpact(point,direction);
    public void TickForProbe(float dt, Vector3 target, float alert=0f, float charge=0f,
        bool hit=false, bool fired=false, bool dead=false, float deathElapsed=0f, bool radio=false, bool bracing=false)
        => Evaluate(dt,target,alert,charge,hit,fired,dead,deathElapsed,radio,bracing);
#endif
}
