using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Local suit and silhouette. All rendering follows the live operator and the
/// moving grip. It never writes to the capsule, camera, inventory or navigation.</summary>
[DefaultExecutionOrder(75)]
public sealed class OperatorBody : MonoBehaviour
{
    internal const int Layer=28;
    private PlayerController pilot;
    private CharacterController motor;
    private WeaponSystem weapon;
    private Camera eyes;
    private Transform suit;
    private Joint helmet,chest,belt;
    private readonly Limb[] legs={new Limb(-1),new Limb(1)};
    private CastSet[] sets;
    private OperatorPose.Pivot pivot;
    private OperatorPose.Stance stance;
    private OperatorTreadShadow contacts;
    private float phase,run,low,walk,flight,landing,oldYaw,floorBias,pelvis,walkSpeed;
    private Vector3 lastRoot,direction;
    private float prevVertical,gradeWeight;
    private Vector2 gaze;
    private bool external;
    private bool initialized,grounded;
    private static readonly Vector3 Up=Vector3.up;
    private const int World=RuntimeNavMeshBuilder.GeometryMask;

    private sealed class Joint
    {
        public readonly Transform Node;
        private readonly Quaternion basis;
        private readonly Vector3 scale,lengthAxis;
        public readonly Renderer Surface;
        public Joint(Dictionary<string,Transform> bones,string name,bool visible=true)
        {
            Node=bones[name];
            Surface=Node.GetComponent<Renderer>();
            basis=Node.rotation;
            scale=Node.localScale;
            var axis=Quaternion.Inverse(basis)*Up;
            lengthAxis=new Vector3(Mathf.Round(Mathf.Abs(axis.x)),Mathf.Round(Mathf.Abs(axis.y)),Mathf.Round(Mathf.Abs(axis.z)));
            if(!visible)Surface.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
        }
        public void Put(Vector3 p,Quaternion q,float length=1)
        {
            Node.SetPositionAndRotation(p,q*basis);
            Node.localScale=Vector3.Scale(scale,Vector3.one+lengthAxis*(length-1));
        }
        public Quaternion Along(Vector3 p,Vector3 end,Quaternion facing,float nominal)
        {
            var axis=p-end;
            var q=Quaternion.FromToRotation(facing*Up,axis)*facing;
            Put(p,q,Mathf.Clamp(axis.magnitude/nominal,.49f,1.62f));
            return q;
        }
    }

    private sealed class Limb
    {
        public readonly int Sign;
        public Joint Arm,Thigh,Knee,Calf,Boot;
        public bool Planted,OnFloor,Loaded;
        public OperatorPose.Footfall LastFoot;
        public Vector3 Anchor,Ankle,Hip,Normal=Vector3.up;
        public Quaternion Foot;
        public float FootY,Swing,Error;
#if TIDE_QA
        public OperatorFooting Surface;
#endif
        public Limb(int sign) { Sign=sign; }
        public void Prepare(Dictionary<string,Transform> parts)
        {
            string side=Sign<0?"L":"R";
            Arm=new Joint(parts,"Sleeve"+side,false);
            Thigh=new Joint(parts,"Thigh"+side);
            Knee=new Joint(parts,"Knee"+side);
            Calf=new Joint(parts,"Calf"+side);
            Boot=new Joint(parts,"Boot"+side);
        }
    }

    // Each live weapon has a matching physical silhouette. Sight calibration stays in the
    // optical rig. The world rig copies the same fingers and bolt, but solves each elbow
    // from the actual shoulder and wrist. In particular, a steep downward look cannot
    // rotate the support elbow through the operator's back.
    internal sealed class CastSet
    {
        private readonly List<Renderer> targets=new List<Renderer>(32);
        private readonly List<Renderer> sources=new List<Renderer>(32);
        private readonly Dictionary<Transform,Transform> joints=new Dictionary<Transform,Transform>(90);
        private readonly List<Transform> live=new List<Transform>(90);
        private readonly List<Transform> shadow=new List<Transform>(90);
        private readonly Transform host;
        private readonly MaterialPropertyBlock signals=new MaterialPropertyBlock();
        private readonly List<int> painted=new List<int>(6);
        private readonly List<bool> screens=new List<bool>(32);
        private bool exposed;
        private readonly PrismRig rig;
        private readonly Transform leftFore,rightFore,leftHand,rightHand,breech,magazine,muzzle;
        internal Vector3 Interest => Vector3.MoveTowards(breech.position,magazine.position,.11f);
        private Transform Copy(Transform src)
        {
            if(!src)return null;
            if(joints.TryGetValue(src,out var found))return found;
            if(!src.IsChildOf(rig.transform))throw new InvalidOperationException("Grip skeleton is not under receiver "+src.name);
            var node=new GameObject(src.name){layer=Layer}.transform;
            node.SetParent(Copy(src.parent),false);
            node.SetLocalPositionAndRotation(src.localPosition,src.localRotation);
            node.localScale=src.localScale;
            joints.Add(src,node);
            live.Add(src);
            shadow.Add(node);
            return node;
        }
        public CastSet(Transform parent,PrismRig grip)
        {
            rig=grip;
            host=new GameObject("Load-bearing grip"){layer=Layer}.transform;
            host.SetParent(parent,false);
            joints.Add(grip.transform,host);
            var gloves=Resources.Load<GameObject>("OperatorGrip");
            if(!gloves) throw new InvalidOperationException("F17 field gloves missing");
            var cuts=gloves.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach(var source in grip.GetComponentsInChildren<Renderer>(true))
            {
                if(!source.sharedMaterial)continue;
                bool screen=source.GetComponent<PrismReadout>() || source.GetComponent<PrismWrist>();
                if(!screen && source.sharedMaterial.renderQueue>=3000)continue;
                var filter=source.GetComponent<MeshFilter>();
                if(!(source is SkinnedMeshRenderer) && (!filter || !filter.sharedMesh))continue;
                var node=Copy(source.transform).gameObject;
                Renderer proxy;
                if(source is SkinnedMeshRenderer skin)
                {
                    var copy=node.AddComponent<SkinnedMeshRenderer>();
                    // The optical rig extends its textile past the camera crop.
                    // The world arm has a formed elbow cup and the same hand bones.
                    var field=Array.Find(cuts,item=>item.name==source.name);
                    if(!field) throw new InvalidOperationException("Missing sleeve cut for "+source.name);
                    copy.sharedMesh=field.sharedMesh;
                    var bones=skin.bones;
                    var links=field.bones;
                    for(int i=0;i<links.Length;++i)
                    {
                        var name=links[i].name;
                        var bone=Array.Find(bones,part=>part.name==name);
                        if(!bone) throw new InvalidOperationException("Missing glove joint "+name);
                        links[i]=Copy(bone);
                    }
                    copy.bones=links;
                    copy.rootBone=Copy(skin.rootBone);
                    copy.localBounds=skin.localBounds;
                    copy.updateWhenOffscreen=true;
                    proxy=copy;
                }
                else
                {
                    node.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                    proxy=node.AddComponent<MeshRenderer>();
                }
                proxy.sharedMaterials=source.sharedMaterials;
                if(source.HasPropertyBlock() || source.name=="ChargeHalo_Mesh")painted.Add(sources.Count);
                screens.Add(screen);
                proxy.receiveShadows=!screen;
                proxy.shadowCastingMode=screen?ShadowCastingMode.Off:ShadowCastingMode.ShadowsOnly;
                if(screen)proxy.enabled=false;
                sources.Add(source);
                targets.Add(proxy);
            }
            leftFore=Copy(grip.LeftForearm);
            rightFore=Copy(grip.RightForearm);
            leftHand=Copy(grip.LeftHand);
            rightHand=Copy(grip.RightHand);
            breech=Copy(grip.Breech);
            magazine=Copy(grip.Magazine);
            muzzle=Copy(grip.Muzzle);
            Copy(grip.LeftRail);
            Copy(grip.RightRail);
        }
        internal Transform Socket(Transform source) =>
            source && joints.TryGetValue(source,out var result) ? result : source;

        internal void Align(PlayerController pilot,WeaponSystem weapon)
        {
            var eye=pilot.PlayerCamera.transform;
            if(!weapon.Drawing && !weapon.Reloading && !weapon.Inspecting &&
                !(pilot.Kit && pilot.Kit.UsingHands) && !pilot.IsSprinting)
            {
                Vector3 target=OperatorCamera.AimPoint(pilot,weapon.PresentedProfile.reach);
                var axis=target-muzzle.position;
                if(Vector3.Dot(axis,eye.forward)>.05f)
                {
                    // Correct shoulder parallax while retaining the local
                    // recoil, bolt, inspection and carry offsets of the grip.
                    var basePose=host.rotation*Quaternion.Inverse(rig.transform.localRotation);
                    var correction=Quaternion.FromToRotation(basePose*Vector3.forward,axis);
                    host.rotation=Quaternion.RotateTowards(Quaternion.identity,correction,32)*host.rotation;
                }
            }
            float sling=pilot.Kit && pilot.Kit.CarryingMaul?D8Motion.Grasp(pilot.Kit.Maul.RaiseWeight):
                PodMotion.Sling(pilot.Kit);
            if(sling>0 || (pilot.Kit && pilot.Kit.Guarding))
            {
                // The left hand carries the lowered receiver independently
                // of the raised tool. Looking up at a wall must not pivot
                // the magazine into the lower plate, or put it in the visor.
                var level=Quaternion.Euler(0,pilot.Yaw,0);
                float hold=sling>0?sling:T6Motion.Grasp(pilot.Kit.Guard.Lift(Time.time));
                var rest=eye.position+level*new Vector3(-.279f,-.342f,.143f);
                host.SetPositionAndRotation(Vector3.Lerp(host.position,rest,hold),
                    Quaternion.Slerp(host.rotation,level*Quaternion.Euler(69,-6,8),hold));
            }
            // Move the entire receiver, including both wrists, behind cover.
            var from=eye.position;
            var line=muzzle.position-from;
            float span=line.magnitude;
            if(span>.001f && Physics.SphereCast(from,.053f,line/span,out var hit,span+.046f,
                RuntimeNavMeshBuilder.GeometryMask | 1,QueryTriggerInteraction.Ignore))
                host.position-=line/span*Mathf.Max(0,span-hit.distance+.046f);
        }
        public void Show(bool on)
        {
            if(host.gameObject.activeSelf!=on)host.gameObject.SetActive(on);
        }
        public void Present(Transform eye,Quaternion facing,float pitch,float low,float lean)
        {
            Show(true);
            float high=Mathf.InverseLerp(-18f,-84f,pitch);
            float down=Mathf.SmoothStep(0,1,Mathf.InverseLerp(3f,84f,pitch));
            var physical=facing*Quaternion.Euler(Mathf.Clamp(pitch*.94f,-64,69),0,-lean*7f);
            var q=physical*Quaternion.Inverse(eye.rotation);
            var point=eye.position+q*(rig.transform.position-eye.position);
            point+=facing*new Vector3(-.066f*lean+.064f*rig.AimAmount,
                -.022f+.048f*down+.025f*low,-.119f+.355f*down+.109f*high);
            host.SetPositionAndRotation(point,q*rig.transform.rotation);
            if(exposed)
                foreach(int index in painted)
                {
                    sources[index].GetPropertyBlock(signals);
                    targets[index].SetPropertyBlock(signals);
                }
            for(int i=0;i<live.Count;i++)
            {
                var src=live[i];
                shadow[i].SetLocalPositionAndRotation(src.localPosition,src.localRotation);
                if(shadow[i].localScale!=src.localScale)shadow[i].localScale=src.localScale;
            }
            for(int i=0;i<targets.Count;i++)
            {
                bool shown=(!screens[i] || exposed) && sources[i].enabled &&
                    !sources[i].forceRenderingOff && sources[i].gameObject.activeInHierarchy;
                if(targets[i].enabled!=shown)targets[i].enabled=shown;
            }
        }
        internal void FitShoulders(Vector3 left,Vector3 right,float oneHanded=0)
        {
            var shift=OperatorPose.GripShift(leftHand.position-left,rightHand.position-right,
                Vector3.Distance(leftFore.position,leftHand.position),Vector3.Distance(rightFore.position,rightHand.position));
            if(oneHanded>0)
            {
                float reach=OperatorPose.UpperArm+Vector3.Distance(leftFore.position,leftHand.position)-.008f;
                var single=Vector3.MoveTowards(left,leftHand.position,reach)-leftHand.position;
                shift=Vector3.Lerp(shift,single,oneHanded);
            }
            if(shift.sqrMagnitude>1e-10f)host.position+=shift;
        }
        public Vector3 Elbow(int side,Vector3 shoulder,Quaternion facing,Quaternion? chest=null)
        {
            var fore=side<0?leftFore:rightFore;
            var hand=side<0?leftHand:rightHand;
            var wrist=hand.position;
            var orient=hand.rotation;
            var prev=wrist-fore.position;
            var elbow=OperatorPose.Elbow(shoulder,wrist,prev.magnitude,facing,side);
            if(side<0 && exposed && chest.HasValue)
            {
                var local=Quaternion.Inverse(chest.Value);
                var arm=local*(elbow-shoulder);
                var clear=OperatorPose.ClearPack(arm,local*(wrist-shoulder));
                if((clear-arm).sqrMagnitude>1e-12f)elbow=shoulder+chest.Value*clear;
            }
            fore.SetPositionAndRotation(elbow,Quaternion.FromToRotation(prev,wrist-elbow)*fore.rotation);
            hand.SetPositionAndRotation(wrist,orient);
            return elbow;
        }
        public void External(bool show)
        {
            exposed=show;
            for(int i=0;i<targets.Count;i++)
            {
                if(screens[i])targets[i].enabled=show;
                else targets[i].shadowCastingMode=show?ShadowCastingMode.On:ShadowCastingMode.ShadowsOnly;
            }
        }
    }

    internal static void Fit(PlayerController pilot,WeaponSystem weapon,bool requested=false)
    {
        if(!requested && (SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || Application.isBatchMode))return;
        var asset=Resources.Load<GameObject>("Station/FoundryShoreOperator");
        if(!asset)throw new InvalidOperationException("Pressure suit prefab required");
        var body=pilot.gameObject.AddComponent<OperatorBody>();
        body.pilot=pilot;
        body.eyes=pilot.PlayerCamera;
        body.motor=pilot.GetComponent<CharacterController>();
        body.weapon=weapon;
        body.sets=new CastSet[weapon.SlotCount];
        var root=Instantiate(asset).transform;
        root.name="F17 Pressure suit";
        var parts=new Dictionary<string,Transform>();
        foreach(var t in root.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer=Layer;
            parts[t.name]=t;
        }
        body.chest=new Joint(parts,"Spine");
        body.belt=new Joint(parts,"Belt");
        body.helmet=new Joint(parts,"Helmet",false);
        foreach(var leg in body.legs) leg.Prepare(parts);
        WorkshopAnchor.Pin(root);
        root.SetParent(pilot.transform,false);
        body.suit=root;
        body.direction=pilot.transform.forward;
        body.oldYaw=pilot.Yaw;
        body.lastRoot=pilot.transform.position;
        body.floorBias=-body.motor.skinWidth;
    }

    private static bool Floor(Vector3 p,out RaycastHit floor)
    {
        return Physics.Raycast(p+Up*.39f,Vector3.down,out floor,.94f,World,QueryTriggerInteraction.Ignore)
            && floor.normal.y>.594f;
    }

    private void LateUpdate()
    {
        if(!eyes || !suit || !weapon)return;
        bool show=OperatorCamera.Display(eyes).isActiveAndEnabled && !MissionDirector.IsGameOver;
        if(suit.gameObject.activeSelf!=show)suit.gameObject.SetActive(show);
        if(!show) { initialized=false;return; }
        if(Time.deltaTime<=0f && initialized)return;
        float dt=Mathf.Clamp(Time.deltaTime,.0005f,.063f);
        float previousGround=lastRoot.y+floorBias;
        var pos=transform.position;
        Vector3 delta=pos-lastRoot;
        bool snap=!initialized || delta.sqrMagnitude>1.35f;
        lastRoot=pos;
        var velocity=pilot.TravelVelocity;
        float vertical=velocity.y;
        velocity.y=0;
        float speed=Mathf.Min(8.25f,velocity.magnitude);
        bool land=motor.isGrounded;
        if(snap)
        {
            walk=run=flight=landing=phase=walkSpeed=0;
            oldYaw=pilot.Yaw;
            direction=transform.forward;
            foreach(var leg in legs){leg.Loaded=leg.Planted=false;leg.Normal=Up;}
        }
        if(!snap && !grounded && land && prevVertical< -2.8f)
            landing=Mathf.Min(1f,-prevVertical*.131f);
        prevVertical=vertical;
        grounded=land;
        float blend=snap ? 1f:1-Mathf.Exp(-dt*21);
        walk=Mathf.MoveTowards(walk,Mathf.Clamp01(speed/1.45f),dt*8.1f);
        run=Mathf.MoveTowards(run,Mathf.InverseLerp(5.4f,7.8f,speed),dt*5.8f);
        walkSpeed=Mathf.Lerp(walkSpeed,speed,blend);
        low=Mathf.InverseLerp(1.8f,1.15f,motor.height);
        flight=Mathf.MoveTowards(flight,land ? 0f:1f,dt*(land?13:7));
        if(land)flight=0;
        else if(vertical< -1f && Floor(pos,out var arrival))
            flight=Mathf.Min(flight,Mathf.InverseLerp(.08f,.49f,pos.y-arrival.point.y));
        landing=Mathf.MoveTowards(landing,0,dt*4.85f);
        if(speed>.321f)direction=Vector3.RotateTowards(direction,velocity.normalized,dt*15.22f,1);
        // Two contacts per complete left-right cycle. Preserve distance along a planted foot.
        float period=.46f+.18f*low-.08f*run;
        if(land && speed>.16f)phase=Mathf.Repeat(phase+dt/period,1f);
        if(walk==0)phase=0;
        float yaw=Mathf.DeltaAngle(oldYaw,pilot.Yaw);
        oldYaw=Mathf.MoveTowardsAngle(oldYaw,pilot.Yaw,dt*(82f+Mathf.Abs(yaw)*6f+walk*183f));
        if(Mathf.Abs(Mathf.DeltaAngle(oldYaw,pilot.Yaw))>19f)
            oldYaw=pilot.Yaw-19f*Mathf.Sign(yaw);
        stance.Advance(legs[0].LastFoot,legs[1].LastFoot,oldYaw,low,dt,
            speed>.16f && land && external,snap || !land || !external);
        if(stance.Recovery.Active)pivot.Advance(stance.Recovery.Heading,dt,true);
        else pivot.Advance(oldYaw,dt,snap || !land || walk>0 || !external);
        var frame=Quaternion.AngleAxis(oldYaw,Up);
        float lean=pilot.LeanAmount;
        float grade=0f;
        if(land && Floor(pos,out var rootHit))
        {
            floorBias=Mathf.Clamp(rootHit.point.y-pos.y,-.21f,.051f);
            grade=-Vector3.Dot(direction,rootHit.normal)/rootHit.normal.y;
        }
        else if(snap)floorBias=-motor.skinWidth;
        float slope=external && land?Mathf.InverseLerp(.05f,.30f,Mathf.Abs(grade))*walk:0;
        gradeWeight=snap || !land?slope:Mathf.MoveTowards(gradeWeight,slope,dt*8);
        var centre=pos+Up*floorBias;
        float strength=walk*(1-flight);
        float twist=Mathf.Sin((phase-.09f)*Mathf.PI*2)*strength;
        var balance=LoadTransfer();
        var hips=frame*Quaternion.AngleAxis(-twist*(5+run*5)-lean*3+balance.Hips,Up);
        var waist=centre+frame*new Vector3(.081f*lean+.019f*twist,0,
             -.094f-.076f*low-.145f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(12,82,pilot.Pitch)));
        waist+=frame*balance.Shift;
        float intended=centre.y+.938f+balance.Shift.y-.42f*low-.073f*landing-.037f*flight-.038f*lean*lean
            -strength*(.021f*(1-Mathf.Cos(phase*Mathf.PI*4))+.026f*run);
        float goal=intended;
        if(external)
        {
            contacts??=new OperatorTreadShadow(suit);
            contacts.Begin(suit);
        }
        foreach(var leg in legs)
        {
            Step(leg,frame,centre,dt,period,snap,vertical);
            leg.Hip=waist+hips*(Vector3.right*(leg.Sign*.105f));
            goal=Mathf.Min(goal,OperatorPose.PelvisLimit(leg.Hip,leg.Ankle));
        }
        // Carry the pelvis with the ramp, damp the difference to each
        // discrete tread and reserve knee flexion for the downhill foot.
        // The eye, capsule and weapon remain independent of this suspension.
        float reserve=gradeWeight*(.060f-.085f*grade)*(1f-low);
        goal=Mathf.Clamp(goal,intended-.175f,intended-reserve);
        float carried=pelvis+(centre.y-previousGround)*gradeWeight;
        float rate=Mathf.Lerp(37f,12f,gradeWeight);
        pelvis=snap?goal:Mathf.Lerp(carried,goal,1-Mathf.Exp(-dt*rate));
        pelvis=Mathf.Clamp(pelvis,goal-.041f-.082f*gradeWeight,goal+.022f);
        waist.y=pelvis;
        belt.Put(waist,hips);
        foreach(var leg in legs)
        {
            leg.Hip.y=pelvis;
            var facing=frame*Quaternion.AngleAxis(leg.Sign*(8f+low*13+flight*4),Up);
            var k=OperatorPose.Hinge(leg.Hip,leg.Ankle,facing*Vector3.forward);
            var upper=leg.Thigh.Along(leg.Hip,k,facing,OperatorPose.Upper);
            var lower=leg.Calf.Along(k,leg.Ankle,facing,OperatorPose.Lower);
            leg.Knee.Put(k,Quaternion.Slerp(upper,lower,.49f));
            leg.Boot.Put(leg.Ankle,leg.Foot);
        }
        if(external)contacts.Upload();
        PoseSpine(waist,twist,balance,dt,snap);
        initialized=true;
    }

    private void Step(Limb leg,Quaternion frame,Vector3 centre,float dt,float period,bool snap,float vertical)
    {
        int side=leg.Sign;
        float across=Vector3.Dot(direction,transform.right);
        var step=OperatorPose.Stride(phase+(side<0?0:.5f),walkSpeed,period,low,run,across);
        ref readonly var stop=ref stance.Recovery;
        float stanceLow=stance.Low;
        float gain=stop.Active?0:walk*(1-flight);
        float turnLift=pivot.Lift(side);
        float heading=stop.Active?stop.Heading:walk<=0 && grounded?pivot.Heading(side):oldYaw;
        if(stop.Active || (walk<=0 && grounded))frame=Quaternion.AngleAxis(heading,Up);
        float angle=side*(6.1f+7f*stanceLow)+12f*across*gain;
        float yaw=heading+angle;
        var q=centre+frame*new Vector3(side*Mathf.Lerp(.144f+.04f*stanceLow,step.Width,gain),0,
            -.026f-side*(.062f+.061f*stanceLow)*(1-gain));
        q+=direction*(step.Travel*gain);
        q+=frame*Vector3.forward*(flight*(side<0?.141f:-.159f));
        var planar=q-centre;
        float length=planar.magnitude;
        if(length>.23f && Physics.SphereCast(centre+Up*.164f,.075f,planar/length,out var wall,
            length+.126f,World,QueryTriggerInteraction.Ignore) && wall.normal.y<.39f)
            q=centre+planar*(Mathf.Clamp(wall.distance-.127f,.104f,length)/length);

        float along=Vector3.Dot(direction,transform.forward);
        float pitch=step.Roll*gain*(.2f+.8f*along)+flight*(side<0?4f:31f)*Mathf.Clamp01(.73f+vertical*.065f);
        float lift=step.Rise*gain+flight*(side<0?.225f:.089f)+turnLift;
        if(stop.Active)
        {
            var settling=stop.At(side,q,yaw);
            q=settling.Point;
            q.y=centre.y;
            yaw=settling.Yaw;
            pitch=settling.Pitch;
            lift=settling.Rise;
            leg.Planted=settling.Loaded;
            leg.Loaded=false;
            leg.Anchor=q;
        }
        else
        {
            bool movingSupport=step.Support>0 && gain>.52f && grounded;
            var drift=leg.Anchor-q;
            drift.y=0;
            if(movingSupport && leg.Loaded && drift.sqrMagnitude<.009f)
            {
                q.x=leg.Anchor.x;
                q.z=leg.Anchor.z;
            }
            else leg.Anchor=q;
            leg.Loaded=movingSupport;
            leg.Planted=movingSupport || (grounded && walk==0 && turnLift==0);
        }
        leg.LastFoot=new OperatorPose.Footfall(q,yaw,pitch,lift,leg.Planted);
        var flat=stop.Active?Quaternion.AngleAxis(yaw,Up):frame*Quaternion.AngleAxis(angle,Up);
        var normal=Up;
        float floor=centre.y;
        var support=default(OperatorFooting);
        leg.OnFloor=false;
        if(grounded && Floor(q,out var hit))
        {
            support=new OperatorFooting(hit);
            float height=support.Point.y;
            leg.OnFloor=height>=centre.y-.18f && height<=centre.y+.205f;
            floor=Mathf.Clamp(height,centre.y-.18f,centre.y+.205f);
            normal=support.Normal;
        }
        leg.Normal=Vector3.Slerp(leg.Normal,normal,snap?1:1-Mathf.Exp(-dt*31));
        var orientation=Quaternion.FromToRotation(Up,leg.Normal)*flat*Quaternion.AngleAxis(pitch,Vector3.right);
        var sole=new Vector3(q.x,floor,q.z)+leg.Normal*OperatorPose.BootHeight;
        // The end lugs are 82 mm behind and 188 mm ahead of the ankle.
        // The toe curves up at the last two rows. Sample both ends in the
        // rotated frame so descent has the same protection as ascent.
        var toe=sole+orientation*new Vector3(0,.007f-OperatorPose.BootHeight,.188f);
        var heel=sole+orientation*new Vector3(0,-OperatorPose.BootHeight,-.082f);
        float correction=0f;
        if(leg.OnFloor)
        {
            correction=Mathf.Max(0,-Mathf.Min(support.Gap(toe),support.Gap(heel)));
            EndSupport(toe,centre.y,ref correction,ref support);
            if(external || normal.y<.999f || support.TreadHalf>0)
                EndSupport(heel,centre.y,ref correction,ref support);
            // A planted boot may bridge a riser. Its frontmost lug curves
            // up 7 mm, while the next two rows are only 2 and 0 mm high.
            if(support.TreadHalf>0)
            {
                var ball=sole+orientation*new Vector3(0,-OperatorPose.BootHeight,.129f);
                var tread=sole+orientation*new Vector3(0,.002f-OperatorPose.BootHeight,.159f);
                correction=Mathf.Max(correction,Mathf.Max(support.LugDepth(ball),support.LugDepth(tread)));
            }
        }
        float target=sole.y+correction;
        leg.FootY=(snap || !grounded || leg.Planted || landing>.51f)?target:
            Mathf.Max(target-lift,Mathf.MoveTowards(leg.FootY,target,dt*3.83f));
        sole.y=leg.FootY+lift;
        leg.Swing=lift;
        leg.Error=leg.Planted && leg.OnFloor?leg.FootY-target:0;
        leg.Ankle=sole;
        leg.Foot=orientation;
        if(external && leg.OnFloor)contacts.Project(support,sole,orientation,sole.y-target);
#if TIDE_QA
        leg.Surface=support;
#endif
    }

    private static void EndSupport(Vector3 end,float y,ref float correction,ref OperatorFooting support)
    {
        if(!Floor(new Vector3(end.x,y,end.z),out var hit))return;
        var candidate=new OperatorFooting(hit);
        float demand=candidate.Point.y-end.y;
        if(demand<=correction || demand>.169f || candidate.Point.y-y>.23f)return;
        correction=demand;
        support=candidate;
    }

    private OperatorPose.Balance LoadTransfer()
    {
        if(!external)return default;
        var kit=pilot.Kit;
        OperatorPose.Balance pose;
        if(kit && kit.Guarding)pose=OperatorPose.Balance.Brace(kit.Guard,Time.time);
        else if(kit && kit.CarryingMaul)pose=OperatorPose.Balance.Maul(kit.Maul);
        else if(kit && kit.Busy)
        {
            bool knife=kit.Action==TacticalAction.Knife;
            float contact=knife?TacticalKit.KnifeStrike:TacticalKit.PodRelease;
            pose=OperatorPose.Balance.Delivery(knife,kit.Age,contact,kit.Duration);
        }
        else if(weapon.Reloading)pose=OperatorPose.Balance.Reload(weapon.ReloadProgress);
        else
        {
            // Only a successful remote placement warrants a glance at the
            // left cuff. Firing, inspecting, movement and aim take precedence.
            var station=pilot.Projector;
            if(!station || Time.time-station.LastPlacementTime>=.34f ||
                weapon.LastFireTime>=station.LastPlacementTime || weapon.Drawing || weapon.Inspecting ||
                weapon.Charging || weapon.Aiming || pilot.IsSprinting ||
                pilot.Frame.Has(OperatorAction.Fire|OperatorAction.Aim|OperatorAction.Pulse))return default;
            pose=OperatorPose.Balance.Deploy(Time.time-station.LastPlacementTime);
        }
        float strength=GameSettings.Current.reducedMotion?.42f:1f;
        return pose.Scaled(strength*(1f-.29f*low-.18f*run));
    }

    private void PoseSpine(Vector3 waist,float turn,OperatorPose.Balance balance,float dt,bool snap)
    {
        var grip=weapon.PresentedRig;
        var view=eyes.transform;
        var level=Quaternion.AngleAxis(pilot.Yaw,Up);
        var torso=new OperatorPose.Torso(waist,view.position,level,pilot.Pitch,turn,balance.Shoulders);
        chest.Put(waist,torso.Rotation,torso.Axial);
        bool show=external || QualitySettings.shadows!=ShadowQuality.Disable;
        var look=Vector2.zero;
        if(show)
        {
            int current=weapon.PresentedSlot;
            if(sets[current]==null)
            {
                sets[current]=new CastSet(suit,grip);
                if(external) sets[current].External(true);
            }
            var pose=sets[current];
            for(int i=0;i<sets.Length;i++)if(i!=current)sets[i]?.Show(false);
            pose.Present(view,level,pilot.Pitch,low,pilot.LeanAmount);
            if(OperatorCamera.IsThirdPerson)pose.Align(pilot,weapon);
            bool braced=OperatorCamera.IsThirdPerson && pilot.Kit && pilot.Kit.Guarding;
            bool swinging=OperatorCamera.IsThirdPerson && pilot.Kit && pilot.Kit.CarryingMaul;
            float single=swinging?D8Motion.Grasp(pilot.Kit.Maul.RaiseWeight):braced?T6Motion.Grasp(pilot.Kit.Guard.Lift(Time.time)):
                OperatorCamera.IsThirdPerson?PodMotion.Sling(pilot.Kit):0;
            pose.FitShoulders(torso.LeftShoulder,torso.RightShoulder,single);
            var rightBend=level;
            if(swinging)
                rightBend=weapon.Gestures.MatchMaul(pose.Socket(grip.RightHand),pose.Socket(grip.RightForearm),
                    torso.RightShoulder,level);
            else if(braced)
                rightBend=weapon.Gestures.MatchGuard(pose.Socket(grip.RightHand),pose.Socket(grip.RightForearm),
                    torso.RightShoulder,level);
            else if(OperatorCamera.IsThirdPerson && pilot.Kit && pilot.Kit.Action==TacticalAction.Throw)
                rightBend=weapon.Gestures.MatchRelease(pose.Socket(grip.RightHand),pose.Socket(grip.RightForearm),
                    torso.RightShoulder,level);
            foreach(var leg in legs)
            {
                var shoulder=leg.Sign<0?torso.LeftShoulder:torso.RightShoulder;
                var elbow=pose.Elbow(leg.Sign,shoulder,leg.Sign<0?level:rightBend,torso.Rotation);
                leg.Arm.Along(shoulder,elbow,torso.Rotation,.326f);
#if TIDE_QA
                if(leg.Sign<0)
                {
                    var local=Quaternion.Inverse(torso.Rotation);
                    LeftSleeve=local*(elbow-shoulder);
                    LeftWrist=local*(pose.Socket(grip.LeftHand).position-shoulder);
                    SpineScale=torso.Axial;
                }
#endif
            }
            var rest=OperatorPose.Helmet(torso.Collar,level,pilot.Pitch,pilot.LeanAmount,Vector2.zero);
            look=OperatorPose.Attention(rest.position,level,pilot.Pitch,pose.Interest,
                grip.InspectionWeight,weapon.ReloadProgress);
            if(balance.Glance>0 && grip.Wrist)
                look=OperatorPose.Attention(rest.position,level,pilot.Pitch,
                    pose.Socket(grip.Wrist.transform).position,balance.Glance,0);
        }
        else for(int i=0;i<sets.Length;i++)sets[i]?.Show(false);
        gaze=snap?look:Vector2.Lerp(gaze,look,1f-Mathf.Exp(-dt*19f));
        var seated=OperatorPose.Helmet(torso.Collar,level,pilot.Pitch,pilot.LeanAmount,gaze);
        helmet.Put(seated.position,seated.rotation);
    }

    internal Transform Socket(Transform source)
    {
        if(!weapon || sets==null)return source;
        var set=sets[weapon.PresentedSlot];
        return set!=null ? set.Socket(source) : source;
    }

    // Use the contact plane from the feet solver. A controller placed near
    // the floor can have less than a complete skin width under its origin.
    internal float FloorOffset=>initialized && grounded?floorBias:-motor.skinWidth;

    internal void External(bool show)
    {
        external=show;
        if(!external)contacts?.Hide();
        var mode=show?ShadowCastingMode.On:ShadowCastingMode.ShadowsOnly;
        helmet.Surface.shadowCastingMode=mode;
        foreach(var pose in sets)pose?.External(show);
        foreach(var leg in legs)leg.Arm.Surface.shadowCastingMode=mode;
    }
    private void OnDestroy()=>contacts?.Dispose();

#if TIDE_QA
    internal bool Settling=>stance.Recovery.Active;
    internal Quaternion ChestAngle=>chest.Node.rotation;
    internal Quaternion BeltAngle=>belt.Node.rotation;
    internal Quaternion HeadAngle=>helmet.Node.rotation;
    internal Vector3 LeftSleeve { get; private set; }
    internal Vector3 LeftWrist { get; private set; }
    internal float SpineScale { get; private set; }
    internal int SupportedPatches=>contacts?.Supported??0;
    internal Quaternion FootOrientation(int side)=>legs[side].Foot;
    internal OperatorFooting Support(int side)=>legs[side].Surface;
    internal float SoleError => Mathf.Max(Mathf.Abs(legs[0].Error),Mathf.Abs(legs[1].Error));
    internal Vector3 Ankle(int side)=>legs[side].Ankle;
    internal float Lift(int side)=>legs[side].Swing;
    internal bool Contact(int side)=>legs[side].Planted && legs[side].OnFloor;
    internal bool FeetVisible
    {
        get
        {
            if(!initialized || !suit || !suit.gameObject.activeInHierarchy || !eyes || !eyes.enabled)return false;
            foreach(var leg in legs)
            {
                var p=eyes.WorldToViewportPoint(leg.Ankle+leg.Foot*new Vector3(0,-.022f,.134f));
                if(p.z>eyes.nearClipPlane && p.x>.055f && p.x<.945f && p.y>.048f && p.y<.946f)return true;
            }
            return false;
        }
    }
#endif
}
