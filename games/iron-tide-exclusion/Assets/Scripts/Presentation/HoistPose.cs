using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mechanical presentation only. The encounter owns world movement, hit volumes,
/// damage, weak-point sequencing and the descent clock.
/// </summary>
// In editor fixtures the renderer owns native geometry too. There are no
// autonomous animation callbacks. Only the call site advances the clock.
[ExecuteAlways,DisallowMultipleComponent]
public sealed class HoistPose : MonoBehaviour
{
    public Transform Muzzle { get; private set; }
    public Transform MuzzleL { get; private set; }
    public Transform MuzzleR { get; private set; }
    public Transform EyeFocus { get; private set; }
    public Transform WeakL { get; private set; }
    public Transform WeakR { get; private set; }
    public Transform WeakCore { get; private set; }
    public bool Bound { get; private set; }
    public bool Settled { get; private set; }
    public bool CoreExposed { get; private set; }
    public float LeftRecoil { get; private set; }
    public float RightRecoil { get; private set; }
    public float CentralRecoil { get; private set; }

    private Transform model;
    private Pivot hull, gimbal, iris, winch;
    private Bank left, right;
    private Pivot[] joints, pressureLocks;
    private float pressureAge;
    private Surface[] surfaces;
    private float oldYaw, turnRate, clock, attack, impact, yaw, pitch, kickTime, buckle;
    private Vector3 previous, velocity;
    private int lastBroken;
    private GroundContact contacts;

#if UNITY_EDITOR || TIDE_QA
    public int SupportedPoints => contacts==null ? 0 : contacts.Supported;
#endif

    // Contact samples are in the parked model frame. See hoist_contact.py for
    // the four measured load paths and the actual lowest vertices in metres.
    // The near and far rings share the same centre. Their hard core softens as
    // the hull rebounds. Only the final 28 percent of the collapse submits work.
    private sealed class GroundContact
    {
        internal int Supported { get; private set; }
        private const int Sides=16, Rings=4, Points=1+Rings*Sides;
        private static readonly Vector3[] Feet={
            new Vector3(-.30772f,-1.09999f,-.84262f),new Vector3(.09473f,-1.09999f,-.89204f),
            new Vector3(-.19239f,-1.09975f,.94624f),new Vector3(.41559f,-1.09975f,.87159f)
        };
        private static readonly float[] Radius={ .16f,.38f,.68f,1f };
        private static readonly float[] Opacity={ .84f,.43f,.14f,0f };
        private static readonly Quaternion ParkInverse=Quaternion.Inverse(Quaternion.Euler(-49.55f,7f,0f));
        private readonly Vector3[] vertices=new Vector3[Feet.Length*Points];
        private readonly Color32[] tint=new Color32[Feet.Length*Points];
        private readonly int[] indices=new int[Feet.Length*(2*Rings-1)*Sides*3];
        private readonly Vector3[] radial=new Vector3[Sides];
        private readonly Transform root;
        private readonly MeshRenderer shadow;
        private readonly Mesh mesh;
        private bool cropped, hasEdges;
        private int triangleCount;

        internal GroundContact(Transform parent,int layer)
        {
            root=parent;
            for(int i=0;i<Sides;i++)
            {
                float angle=i*(2f*Mathf.PI/Sides);
                radial[i]=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            }
            var node=new GameObject("H41 ground contact");
            node.transform.SetParent(parent,false);
            node.layer=layer;
            mesh=new Mesh {name="H41 airframe contact"};
            mesh.MarkDynamic();
            node.AddComponent<MeshFilter>().sharedMesh=mesh;
            shadow=node.AddComponent<MeshRenderer>();
            shadow.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
            shadow.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            shadow.receiveShadows=false;
            shadow.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            shadow.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;
            shadow.reflectionProbeUsage=UnityEngine.Rendering.ReflectionProbeUsage.Off;
            shadow.enabled=false;
        }

        private void Tri(int x,int y,int z)
        {
            indices[triangleCount++]=x;
            indices[triangleCount++]=y;
            indices[triangleCount++]=z;
        }
        private static bool Floor(Vector3 p,float length,out RaycastHit hit)
        {
            return Physics.Raycast(p+Vector3.up*.045f,Vector3.down,out hit,length+.045f,
                RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore) && hit.normal.y>.985f;
        }

        internal void Project(float rocking,bool settled)
        {
            triangleCount=Supported=0;
            var shift=Quaternion.Euler(-49.55f+3f*rocking,7f,0f)*ParkInverse;
            bool edges=false;
            for (int k=0;k<Feet.Length;k++)
            {
                var support=root.TransformPoint(shift*Feet[k]+Vector3.up*(.06f*rocking));
                if(!Floor(support,.31f,out var hit)) continue;
                float gap=support.y-hit.point.y;
                if(gap<-.009f || gap>.29f) continue;
                int offset=Supported++*Points;
                var center=hit.point+hit.normal*.0034f;
                float rise=Mathf.Clamp01(gap/.29f);
                byte strength=(byte)Mathf.RoundToInt((k<2 ? 168f : 155f)*(1f-Ease(0,.29f,gap)));
                vertices[offset]=root.InverseTransformPoint(center);
                tint[offset]=new Color32(6,7,10,strength);
                for(int i=0;i<Sides;i++)
                {
                    var r=radial[i];
                    var stride=k<2 ? new Vector3(.317f*r.x,0,.274f*r.z) :
                        new Vector3(.355f*r.x,0,.213f*r.z);
                    stride=Vector3.ProjectOnPlane(root.TransformVector(stride),hit.normal)*(1f+rise*.49f);
                    // Probe the outer edge on first contact, when resting and
                    // again if a previous sample met an edge or raised obstacle.
                    if(!cropped || hasEdges || settled)
                    {
                        Vector3 end=center+stride;
                        if(!Floor(end,.021f,out var rim) || Mathf.Abs(rim.point.y-end.y)>.014f)
                        {
                            edges=true;
                            stride*=.5f;
                            end=center+stride;
                            if(!Floor(end,.021f,out rim) || Mathf.Abs(rim.point.y-end.y)>.014f)
                                stride=Vector3.zero;
                        }
                    }
                    for(int j=0;j<Rings;j++)
                    {
                        int a=offset+1+j*Sides+i;
                        int b=offset+1+j*Sides+(i+1)%Sides;
                        vertices[a]=root.InverseTransformPoint(center+stride*Radius[j]);
                        tint[a]=new Color32(6,7,10,(byte)(strength*Opacity[j]));
                        if(j==0) Tri(offset,b,a);
                        else { Tri(a-Sides,b,a);Tri(a-Sides,b-Sides,b); }
                    }
                }
            }
            hasEdges=edges;
            cropped=true;
            shadow.enabled=Supported>0 && shadow.sharedMaterial;
            if(!shadow.enabled) return;
            mesh.vertices=vertices;
            mesh.colors32=tint;
            mesh.SetTriangles(indices,0,triangleCount,0,true);
        }

        internal void Clear()
        {
            if(!shadow) return;
            Supported=0;
            cropped=hasEdges=false;
            shadow.enabled=false;
        }
        internal void Dispose()
        {
            if(!mesh) return;
            if(Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    private void OnDestroy() => contacts?.Dispose();

    // A model delta must be applied around the original FBX frame. Cache all four
    // transforms before any joint is posed, including non-unit import scales.
    private sealed class Pivot
    {
        internal readonly Transform Node;
        private readonly Quaternion frame, inverse, home;
        private readonly Vector3 origin, x, y, z;

        internal Pivot(Transform node, Transform reference)
        {
            Node=node;
            home=node.localRotation;
            origin=node.localPosition;
            frame=Quaternion.Inverse(reference.rotation)*node.rotation;
            inverse=home*Quaternion.Inverse(frame);
            x=node.parent.InverseTransformVector(reference.TransformVector(Vector3.right));
            y=node.parent.InverseTransformVector(reference.TransformVector(Vector3.up));
            z=node.parent.InverseTransformVector(reference.TransformVector(Vector3.forward));
        }
        internal void Reset() => Node.SetLocalPositionAndRotation(origin,home);
        internal void Aim(Quaternion rotation) => Node.rotation=rotation*frame;
        internal void Rotate(float rx,float ry,float rz) => Node.localRotation=inverse*Quaternion.Euler(rx,ry,rz)*frame;
        internal void Spin(Vector3 axis,float angle) => Node.localRotation=inverse*Quaternion.AngleAxis(angle,axis)*frame;
        internal void Slide(float dx,float dy,float dz) => Node.localPosition=origin+x*dx+y*dy+z*dz;
    }

    private sealed class Map
    {
        private readonly Dictionary<string,Transform> parts=new Dictionary<string,Transform>();
        internal readonly Transform Root;
        internal readonly List<Pivot> Joints=new List<Pivot>(24);
        internal Map(Transform model)
        {
            Root=model;
            foreach (var child in model.GetComponentsInChildren<Transform>(true))
                if (!parts.ContainsKey(child.name)) parts.Add(child.name,child);
        }
        internal Transform Socket(string key)
        {
            if (parts.TryGetValue(key,out var value)) return value;
            throw new InvalidOperationException("Hoist missing joint "+key);
        }
        internal Pivot Part(string key)
        {
            var joint=new Pivot(Socket(key),Root);
            Joints.Add(joint);
            return joint;
        }
    }

    private sealed class Bank
    {
        internal readonly Pivot Wing, Duct, Rotor, Lift, Impeller, Cannon, Tool, Tine;
        internal readonly Vector3 MainAxis, BowAxis;
        internal readonly int Side;
        internal float Age=10f, Phase, MainPhase, BowPhase, AimYaw, AimPitch, Damage;
        internal Bank(Map map,string tag,int side)
        {
            Side=side;
            Wing=map.Part("Wing"+tag);
            Duct=map.Part("Duct"+tag);
            Rotor=map.Part("Rotor"+tag);
            Lift=map.Part("Lift"+tag);
            Impeller=map.Part("Impeller"+tag);
            Cannon=map.Part("Cannon"+tag);
            Tool=map.Part("Tool"+tag);
            Tine=map.Part("Tine"+tag);
            MainAxis=map.Root.InverseTransformDirection(
                map.Socket("Rotor"+tag+"Axis").position-Rotor.Node.position).normalized;
            BowAxis=map.Root.InverseTransformDirection(
                map.Socket("Impeller"+tag+"Axis").position-Impeller.Node.position).normalized;
            if (MainAxis.sqrMagnitude<.99f || BowAxis.sqrMagnitude<.99f)
                throw new InvalidOperationException("Hoist turbine has no axis.");
        }
    }

    private enum Finish { Shell, Optic, Left, Right, Core, GunL, GunR, IntakeL, IntakeR, WingL, WingR, Count }
    private sealed class Surface
    {
        private static readonly int Emission=Shader.PropertyToID("_EmissionColor");
        private static readonly int Tint=Shader.PropertyToID("_Color");
        internal readonly List<MeshRenderer> Parts=new List<MeshRenderer>();
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        private Color emission, tint;
        private bool hidden, initialized;
        internal void Set(Color glow,Color color,bool hide=false)
        {
            if (initialized && hidden==hide && (hide || emission==glow && tint==color)) return;
            bool change=!initialized || hide!=hidden;
            hidden=hide;
            initialized=true;
            emission=glow;
            tint=color;
            block.SetColor(Emission,glow);
            block.SetColor(Tint,color);
            foreach (var part in Parts)
            {
                // LODGroup retains ownership of renderer.enabled. Sockets stay alive
                // for sparks, impacts and the encounter's trigger teardown.
                if (change) part.forceRenderingOff=hide;
                if (!hide) part.SetPropertyBlock(block);
            }
        }
    }

    private static Finish Select(string name)
    {
        if (name.StartsWith("WeakL_Mesh",StringComparison.Ordinal)) return Finish.Left;
        if (name.StartsWith("WeakR_Mesh",StringComparison.Ordinal)) return Finish.Right;
        if (name.StartsWith("WeakCore_Mesh",StringComparison.Ordinal)) return Finish.Core;
        if (name.StartsWith("WingL_Mesh",StringComparison.Ordinal)) return Finish.WingL;
        if (name.StartsWith("WingR_Mesh",StringComparison.Ordinal)) return Finish.WingR;
        if (name.StartsWith("ToolL_Mesh",StringComparison.Ordinal)) return Finish.GunL;
        if (name.StartsWith("ToolR_Mesh",StringComparison.Ordinal)) return Finish.GunR;
        if (name.StartsWith("DuctL_Mesh",StringComparison.Ordinal) ||
            name.StartsWith("LiftL_Mesh",StringComparison.Ordinal)) return Finish.IntakeL;
        if (name.StartsWith("DuctR_Mesh",StringComparison.Ordinal) ||
            name.StartsWith("LiftR_Mesh",StringComparison.Ordinal)) return Finish.IntakeR;
        if (name.StartsWith("Eye_Mesh",StringComparison.Ordinal) ||
            name.StartsWith("Beacon_Mesh",StringComparison.Ordinal)) return Finish.Optic;
        return Finish.Shell;
    }

    public void Bind(Transform model)
    {
        if (!model || model.parent!=transform)
            throw new ArgumentException("Expected a dedicated visual child.",nameof(model));
        if (Bound)
        {
            foreach (var joint in joints) if (joint.Node) joint.Reset();
            foreach (var surface in surfaces)
                foreach (var part in surface.Parts)
                    if (part) { part.SetPropertyBlock(null); part.forceRenderingOff=false; }
        }
        Bound=false;
        contacts?.Clear();
        this.model=model;
        var rig=new Map(model);
        Muzzle=rig.Socket("Muzzle");
        MuzzleL=rig.Socket("MuzzleL");
        MuzzleR=rig.Socket("MuzzleR");
        EyeFocus=rig.Socket("EyeFocus");
        WeakL=rig.Socket("WeakL");
        WeakR=rig.Socket("WeakR");
        WeakCore=rig.Socket("WeakCore");
        hull=rig.Part("Hull");
        gimbal=rig.Part("Gimbal");
        iris=rig.Part("Iris");
        winch=rig.Part("Winch");
        left=new Bank(rig,"L",-1);
        right=new Bank(rig,"R",1);
        surfaces=new Surface[(int)Finish.Count];
        for (int i=0;i<surfaces.Length;i++) surfaces[i]=new Surface();
        foreach (var plate in model.GetComponentsInChildren<MeshRenderer>(true))
            surfaces[(int)Select(plate.name)].Parts.Add(plate);
        for (int i=0;i<surfaces.Length;i++)
            if (surfaces[i].Parts.Count==0)
                throw new InvalidOperationException("No Hoist renderers for "+(Finish)i);
        // Only the three rendered copies unlock. WeakCore and VentCore remain
        // in their original local frames for targeting and hit effects.
        var collars=surfaces[(int)Finish.Core].Parts;
        pressureLocks=new Pivot[collars.Count];
        for(int i=0;i<collars.Count;i++) pressureLocks[i]=rig.Part(collars[i].name);
        joints=rig.Joints.ToArray();
        pressureAge=0f;
        previous=transform.position;
        oldYaw=transform.eulerAngles.y;
        velocity=Vector3.zero;
        kickTime=10f;
        lastBroken=0;
        attack=impact=clock=turnRate=yaw=pitch=buckle=0f;
        LeftRecoil=RightRecoil=CentralRecoil=0f;
        Settled=CoreExposed=false;
        Paint(0,0f);
        Bound=true;
    }

    /// <summary>-1 port, +1 starboard, 0 center. Recoil starts at the next Drive.</summary>
    public void Discharge(int gun)
    {
        if (!Bound || Settled || Time.timeScale<=0f) return;
        if (gun==0) kickTime=0f;
        else
        {
            var bank=gun<0 ? left : right;
            bank.Age=0f;
        }
    }

    internal void ShowDisplay(float dt,Vector3 aim,float charge,bool open)
        =>Advance(dt,aim,charge,0,open?3:0,0);

    public void Drive(Vector3 targetWorld,float charge01,float hit01,int brokenMask,float collapse01)
    {
        if (Time.timeScale<=0f) return;
        Advance(Time.deltaTime,targetWorld,charge01,hit01,brokenMask,collapse01);
    }

#if UNITY_EDITOR || TIDE_QA
    public void TickForProbe(float dt,Vector3 target,float charge=0f,float hit=0f,int broken=0,float collapse=0f)
        => Advance(dt,target,charge,hit,broken,collapse);
#endif

    private static float Follow(float dt,float rate) => 1f-Mathf.Exp(-dt*rate);
    private static float Ease(float start,float end,float t) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(start,end,t));
    private static float Pulse(float age) => Mathf.Exp(-age*11f);
    private static float Quantize(float value) => Mathf.Round(value*20f)*.05f;
    private static Color Glow(float r,float g,float b) => new Color(r,g,b,1f);

    private void Advance(float dt,Vector3 target,float charge,float hit,int mask,float collapse)
    {
        if (dt<=0f || !Bound || Settled || !model) return;
        collapse=Mathf.Clamp01(collapse);
        mask &= 7;
        var here=transform.position;
        var heading=transform.eulerAngles.y;
        var delta=here-previous;
        bool skip=delta.sqrMagnitude>9f || dt>.25f;
        var movement=skip ? Vector3.zero : transform.InverseTransformDirection(delta/dt);
        velocity=Vector3.Lerp(velocity,Vector3.ClampMagnitude(movement,6f),Follow(dt,7f));
        float spin=skip ? 0f : Mathf.Clamp(Mathf.DeltaAngle(oldYaw,heading)/dt,-240f,240f);
        turnRate=Mathf.Lerp(turnRate,spin,Follow(dt,8f));
        previous=here;
        oldYaw=heading;
        clock+=dt;
        float fold=Ease(.035f,.72f,collapse);
        float live=1f-fold;
        float power=1f-Ease(.01f,.67f,collapse);
        if ((mask & ~lastBroken)!=0) buckle=1f;
        lastBroken=mask;
        buckle*=Mathf.Exp(-dt*4f);
        attack=Mathf.Lerp(attack,Mathf.Clamp01(charge)*power,Follow(dt,15f));
        impact=Mathf.Max(Mathf.Clamp01(hit),impact*Mathf.Exp(-dt*10f))*live;
        LeftRecoil=Pulse(left.Age)*live;
        RightRecoil=Pulse(right.Age)*live;
        CentralRecoil=Pulse(kickTime)*live;
        kickTime=Mathf.Min(10f,kickTime+dt);
        float combined=CentralRecoil+.54f*(LeftRecoil+RightRecoil);
        float roll=Mathf.Clamp(-turnRate*.029f-velocity.x*1.7f,-10f,10f);
        float forward=Mathf.Clamp(velocity.z*1.62f,-7f,8f);
        float hum=Mathf.Sin(clock*2.84f);
        float list=(left.Damage-right.Damage)*2.8f;
        float rattle=Mathf.Sin(clock*26f)*buckle*live;
        float rocking=Mathf.Sin(Mathf.PI*Ease(.72f,1f,collapse));
        hull.Rotate((forward-.95f*hum-4f*combined-4f*impact)*live-49.55f*fold+3f*rocking,
            -turnRate*.013f*live+7f*fold,
            (roll+list+2.2f*impact+1.13f*hum)*live+2f*rattle+12f*Mathf.Sin(fold*Mathf.PI));
        hull.Slide(.023f*Mathf.Cos(clock*1.7f)*live,
            (.047f*hum-.032f*attack)*live+.06f*rocking,
            -.084f*combined-.025f*impact);
        // The central rangefinder counter-rotates a banking hull. The winch trails
        // both braking and cornering, while the jaws close on a charged shot.
        AimAngles(target-gimbal.Node.position,out float demandYaw,out float demandPitch);
        yaw=Mathf.Lerp(yaw,Mathf.Clamp(demandYaw,-28f,28f),Follow(dt,12f));
        pitch=Mathf.Lerp(pitch,Mathf.Clamp(demandPitch,-18f,23f),Follow(dt,12f));
        var sight=Quaternion.Euler(pitch-4f*CentralRecoil,yaw,roll*.08f);
        gimbal.Aim(model.rotation*Quaternion.Slerp(sight,Quaternion.Euler(-37f,4f,0f),fold));
        gimbal.Slide(0f,0f,-.069f*CentralRecoil);
        iris.Rotate(0f,0f,(attack*67f+13f*Mathf.Sin(clock*1.2f))*live);
        winch.Rotate((forward*1.25f+hum*2.7f+5f*combined)*live-3.29f*fold,
            (-turnRate*.042f+5f*Mathf.Sin(clock*1.15f))*live,
            (-.68f*roll+1.8f*hum)*live);
        PoseBank(left,dt,target,LeftRecoil,(mask&1)!=0,fold,power);
        PoseBank(right,dt,target,RightRecoil,(mask&2)!=0,fold,power);
        CoreExposed=(mask&7)==3 && collapse<=0f;
        MovePressureLocks(dt);
        Paint(mask,collapse);
        Settled=collapse>=1f;
        if(collapse>=.72f)
        {
            if(contacts==null) contacts=new GroundContact(transform,model.gameObject.layer);
            contacts.Project(rocking,Settled);
        }
        else contacts?.Clear();
    }

    private void MovePressureLocks(float dt)
    {
        pressureAge=CoreExposed ? Mathf.Min(.45f,pressureAge+dt) : 0f;
        float unlock=Ease(0f,.225f,pressureAge);
        float release=Ease(.075f,.335f,pressureAge);
        float stop=Mathf.Sin(Mathf.PI*Ease(.225f,.425f,pressureAge));
        float turn=28f*unlock+2f*stop;
        float travel=.012f*release+.005f*stop-.009f*CentralRecoil*unlock;
        for (int i=0;i<pressureLocks.Length;i++)
        {
            pressureLocks[i].Rotate(0f,0f,turn);
            pressureLocks[i].Slide(0f,0f,travel);
        }
    }

    private void AimAngles(Vector3 offset,out float azimuth,out float elevation)
    {
        var d=model.InverseTransformDirection(offset);
        azimuth=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
        elevation=-Mathf.Atan2(d.y,Mathf.Sqrt(d.x*d.x+d.z*d.z))*Mathf.Rad2Deg;
    }

    private void PoseBank(Bank bank,float dt,Vector3 target,float recoil,bool damaged,float fold,float power)
    {
        float s=bank.Side;
        bank.Damage=Mathf.Lerp(bank.Damage,damaged ? 1f : 0f,Follow(dt,8f));
        float active=1f-fold;
        float shake=bank.Damage*Mathf.Sin(clock*31f+s);
        float beat=Mathf.Sin(clock*2.84f+.53f*s);
        bank.Wing.Rotate((beat-2.7f*recoil+shake)*active,0f,
            s*((-2.45f*bank.Damage+1.81f*attack+beat*1.7f)*active+3f*fold));
        bank.Duct.Rotate((2.1f*beat-velocity.z*.68f+shake)*active,0f,1.7f*s*attack*active);
        bank.Lift.Rotate((velocity.z*.55f-beat*2f-shake)*active,0f,-2f*s*attack*active);
        // Front and rear banks have opposing rotation and unequal axial speeds.
        float speed=(1f-.32f*bank.Damage+.11f*shake+.14f*attack)*power;
        bank.MainPhase=Mathf.Repeat(bank.MainPhase+dt*662f*speed,360f);
        bank.BowPhase=Mathf.Repeat(bank.BowPhase+dt*813f*speed,360f);
        bank.Rotor.Spin(bank.MainAxis,s*bank.MainPhase);
        bank.Impeller.Spin(bank.BowAxis,-s*bank.BowPhase);
        bank.Tine.Rotate(0f,0f,s*((3f-6.4f*attack+2.5f*beat)*active+8f*fold));

        AimAngles(target-bank.Cannon.Node.position,out float azimuth,out float elevation);
        // Inward yaw is limited by the center accumulator, outward yaw by the lift duct.
        bank.AimYaw=Mathf.Lerp(bank.AimYaw,s*Mathf.Clamp(s*azimuth,-11f,19f),Follow(dt,10f));
        bank.AimPitch=Mathf.Lerp(bank.AimPitch,Mathf.Clamp(elevation,-10f,23f),Follow(dt,10f));
        var firing=Quaternion.Euler(bank.AimPitch-3.4f*recoil,bank.AimYaw,0f);
        var park=Quaternion.Euler(-30f,7f+6f*s,0f);
        bank.Cannon.Aim(model.rotation*Quaternion.Slerp(firing,park,fold));
        bank.Tool.Slide(0f,0f,.018f*attack*active-.105f*recoil);
        bank.Phase=Mathf.Repeat(bank.Phase+dt*(attack*42f+recoil*485f)*power,120f);
        bank.Tool.Rotate(0f,0f,s*bank.Phase);
        bank.Age=Mathf.Min(10f,bank.Age+dt);
    }

    private void Paint(int mask,float collapse)
    {
        float energy=Quantize(1f-Ease(.015f,.59f,collapse));
        float charged=Quantize(attack*energy);
        float flash=Quantize(impact);
        var shell=Color.Lerp(Color.white,Glow(1.92f,1.22f,.84f),flash);
        var body=Color.Lerp(shell,Glow(.681f,.685f,.7f),Quantize(collapse));
        var active=Glow(1.14f,1.03f,.69f)*energy;
        surfaces[(int)Finish.Shell].Set(active,body);
        surfaces[(int)Finish.Optic].Set(Glow(1.42f+charged*3.1f,.73f+.86f*charged,.52f)*energy,body);
        // An exposed copper socket can look like a fresh target in direct sun.
        // Leave the damaged bank cool and dark after the hot cartridge has gone.
        var scorched=body*Glow(.27f,.38f,.48f);
        surfaces[(int)Finish.WingL].Set((mask&1)!=0 ? Color.black : active,(mask&1)!=0 ? scorched : body);
        surfaces[(int)Finish.WingR].Set((mask&2)!=0 ? Color.black : active,(mask&2)!=0 ? scorched : body);
        surfaces[(int)Finish.IntakeL].Set(active*((mask&1)!=0 ? .29f : 1f),body);
        surfaces[(int)Finish.IntakeR].Set(active*((mask&2)!=0 ? .29f : 1f),body);
        float warning=charged*Quantize(2.55f+.74f*Mathf.Sin(clock*15f));
        var barrels=Color.Lerp(body,Glow(1.2f,.78f,.46f),.58f*charged);
        surfaces[(int)Finish.GunL].Set(active*(1f+warning+Quantize(LeftRecoil)*4f),barrels);
        surfaces[(int)Finish.GunR].Set(active*(1f+warning+Quantize(RightRecoil)*4f),barrels);
        float beat=Quantize(.5f+.5f*Mathf.Sin(clock*(CoreExposed ? 8f : 4.9f)));
        var red=Glow(1.97f+beat*1.14f,.72f+.24f*beat,.56f)*energy;
        surfaces[(int)Finish.Left].Set(red,body,(mask&1)!=0);
        surfaces[(int)Finish.Right].Set(red,body,(mask&2)!=0);
        surfaces[(int)Finish.Core].Set(CoreExposed ? red*(1.16f+.21f*charged) : Color.black,
            CoreExposed ? body : Glow(.38f,.44f,.49f),(mask&4)!=0);
    }

}
