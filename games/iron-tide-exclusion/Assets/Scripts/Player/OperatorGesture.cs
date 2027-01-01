using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One active right-hand grip, shared by the weapon lens and the
/// articulated field suit. Tool pivots use the artist's handle centres.</summary>
[DefaultExecutionOrder(110)]
public sealed class OperatorGesture : MonoBehaviour
{
    internal readonly struct Motion
    {
        public readonly Vector3 Grip;
        public readonly Quaternion Rotation;
        public readonly float Weight,Open;
        public readonly bool Visible;
        public Motion(Vector3 p,Quaternion q,float weight,float open,bool visible)
        {
            Grip=p; Rotation=q; Weight=weight; Open=open; Visible=visible;
        }
    }

    private static float Ease(float from,float to,float age)=>
        Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,age));

    internal static Motion Evaluate(TacticalAction action,float age,bool released,bool reduced)
    {
        float gain=reduced?.68f:1;
        if(action==TacticalAction.Knife)
        {
            // Pull the blade across centre on the same beat as the hit.
            float cut=Ease(.065f,TacticalKit.KnifeStrike,age);
            float through=Ease(TacticalKit.KnifeStrike,.265f,age);
            float recover=Ease(.265f,.437f,age);
            float blend=Ease(0,.086f,age)*(1-Ease(.37f,TacticalKit.KnifeDuration,age));
            Vector3 wind=new Vector3(.28f,-.194f,.286f);
            var point=Vector3.Lerp(wind,new Vector3(.022f,-.126f,.49f),cut);
            point=Vector3.Lerp(point,new Vector3(-.177f*gain,-.202f,.407f),through);
            point=Vector3.Lerp(point,new Vector3(.185f,-.254f,.27f),recover);
            float sweep=18-53*cut-28*through+71*recover;
            var rotation=Quaternion.Euler(27+45*cut+22*through-64*recover,
                sweep*gain,(-12+32*cut+17*through-38*recover)*gain);
            return new Motion(point,rotation,blend,0,blend>.22f);
        }
        if(action==TacticalAction.Throw)
            return PodMotion.Lift(age,released,reduced,false,Pose.identity,new Vector3(.13f,-.08f,.25f));
        return new Motion(Vector3.zero,Quaternion.identity,0,0,false);
    }

    // The three-lobed ring lies across the upturned palm. All dimensions
    // are expressed in the ring's own XZ plane, with the upper face at +Y.
    internal static readonly Vector3 RotorOffset=new Vector3(-.014f,.049f,.1215f);
    private const float RotorReady=TacticalKit.PodRelease-.018f;
    private static readonly Quaternion PalmUp=Quaternion.Euler(0,-24f,-90f);

    internal static Motion RotorMotion(float age,bool released,bool reduced,bool outside,Pose eye,Pose launch)
    {
        float rise=Ease(outside?.035f:.084f,.167f,age);
        // Arrive at the launch pose just before the last possible display
        // frame. A 30 Hz step can straddle the simulation's release beat.
        float cast=Ease(.182f,RotorReady,age);
        float follow=Ease(TacticalKit.PodRelease,.456f,age);
        float reset=Ease(.455f,.67f,age);
        float weight=Ease(0,.094f,age)*(1-Ease(.54f,TacticalKit.PodDuration,age));
        float gain=reduced?.65f:1f;
        // Wind up outside the right shoulder so the helmet does not cover
        // the three tips when the viewing shoulder changes.
        Vector3 high=outside ? new Vector3(.456f,-.036f,.204f) : new Vector3(.166f,-.087f,.312f);
        Vector3 low=outside ? new Vector3(.354f,-.242f,.194f) : new Vector3(.205f,-.228f,.26f);
        // Avoid folding the wrist back onto the throwing shoulder when
        // looking down or overextending it into a low roof on the follow-through.
        float level=0,overhead=0;
        if(outside)
        {
            float up=Mathf.Clamp((eye.rotation*Vector3.forward).y,-1f,1f);
            float pitch=-Mathf.Asin(up)*Mathf.Rad2Deg;
            level=-pitch*(pitch<0?.84f:.58f)*Ease(10,70,Mathf.Abs(pitch));
            low.y+=.165f*Ease(42,82,pitch);
            overhead=Ease(-37,-82,pitch);
        }
        // The left hand holds the slung receiver below the optics.
        // Lift around its right side before crossing toward the reticle.
        var start=outside?low:new Vector3(.302f,-.344f,.243f);
        var point=Vector3.Lerp(start,high,rise);
        var tilt=Quaternion.Euler(-19f-(outside?28f:14f)*rise+level,(outside?9f:-7f-6f*rise)*gain,8f*gain);
        var centre=Vector3.Lerp(eye.position+eye.rotation*point,launch.position,cast);
        var rotation=Quaternion.Slerp(eye.rotation*tilt,launch.rotation,cast);
        var arc=new Vector3(.122f-.055f*gain,-.117f,.388f+.072f*gain)+new Vector3(.062f,-.162f,-.176f)*overhead;
        var reach=Vector3.Lerp(arc,low,reset);
        centre=Vector3.Lerp(centre,eye.position+eye.rotation*reach,follow);
        var turn=Quaternion.Euler(8f-24f*reset+.87f*level,-12f*gain,(28f+39f*reset)*gain);
        rotation=Quaternion.Slerp(rotation,eye.rotation*turn,follow);
        float open=Ease(TacticalKit.PodRelease,.387f,age)*(1-Ease(.474f,.65f,age));
        return new Motion(centre,rotation,weight,open,!released && age>=.09f && age<TacticalKit.PodRelease);
    }

    internal sealed class Hand
    {
        private readonly Transform[] bones;
        private readonly Vector3[] positions;
        private readonly Quaternion[] rotations;
        private readonly Vector3[] axes;
        private readonly Quaternion grip,foreGrip;
        private readonly Quaternion[] tray,braced,hammer;
        private readonly Quaternion[][] carry;
        private readonly Vector3 elbowAxis;
        private int saved;
        internal Vector3 RestAxis => elbowAxis;
        internal Quaternion Seat => Quaternion.Inverse(grip);
        internal Quaternion RotorSeat => Seat*Quaternion.Inverse(PalmUp);
        private static readonly string[] Fingers={"R_Index1","R_Index2","R_Index3","R_Middle2","R_Middle3",
            "R_Ring2","R_Ring3","R_Little2","R_Little3","R_Thumb1",
            "R_Middle1","R_Ring1","R_Little1","R_Thumb2","R_Thumb3"};
        private static readonly float[] Open={13,18,19,43,37,39,37,37,35,-17};
        // Flatten the four pads independently. The thumb passes through
        // the near notch to squeeze the lip without crossing the aperture.
        private static readonly float[] Support={-6.9f,27,46,62,45,63,46,63,46,8,3.3f,2.6f,.4f,1.2f,-10};
        private static readonly float[] Flick={6,4,6,7,6,6,7,5,6,-7,3,2,2,-4,-3};

        internal Hand(PrismRig rig)
        {
            var nodes=rig.RightHand.GetComponentsInChildren<Transform>(true);
            bones=new Transform[2+Fingers.Length];
            bones[0]=rig.RightForearm;
            bones[1]=rig.RightHand;
            grip=Quaternion.Inverse(rig.transform.rotation)*bones[1].rotation;
            foreGrip=Quaternion.Inverse(bones[1].rotation)*bones[0].rotation;
            elbowAxis=bones[1].InverseTransformDirection(bones[0].position-bones[1].position);
            tray=new Quaternion[bones.Length];
            braced=new Quaternion[bones.Length];
            hammer=new Quaternion[bones.Length];
            carry=new Quaternion[PodMotion.Seats.Length][];
            for(int j=0;j<carry.Length;j++)carry[j]=new Quaternion[bones.Length];
            positions=new Vector3[bones.Length];
            rotations=new Quaternion[bones.Length];
            axes=new Vector3[bones.Length];
            for(int i=2;i<bones.Length;i++)
            {
                var digit=System.Array.Find(nodes,node=>node.name==Fingers[i-2]);
                bones[i]=digit;
                if(!digit)continue;
                axes[i]=digit.InverseTransformDirection(rig.transform.up);
                var angle=Quaternion.AngleAxis(Support[i-2],axes[i]);
                if(digit.name=="R_Thumb1")
                    angle*=Quaternion.AngleAxis(2,digit.InverseTransformDirection(rig.transform.forward));
                tray[i]=digit.localRotation*angle;
                var curl=Quaternion.AngleAxis(T6Motion.Curl[i-2],axes[i]);
                if(digit.name=="R_Thumb1")
                    curl*=Quaternion.AngleAxis(T6Motion.ThumbRoll,digit.InverseTransformDirection(rig.transform.forward));
                braced[i]=digit.localRotation*curl;
                var close=Quaternion.AngleAxis(D8Motion.Curl[i-2],axes[i]);
                if(digit.name=="R_Thumb1")
                    close*=Quaternion.AngleAxis(D8Motion.ThumbRoll,digit.InverseTransformDirection(rig.transform.forward));
                hammer[i]=digit.localRotation*close;
                for(int j=0;j<carry.Length;j++)
                {
                    var mount=PodMotion.Seats[j];
                    var fit=Quaternion.AngleAxis(mount.Curl[i-2],axes[i]);
                    if(digit.name=="R_Thumb1")
                        fit*=Quaternion.AngleAxis(mount.ThumbRoll,digit.InverseTransformDirection(rig.transform.forward));
                    carry[j][i]=digit.localRotation*fit;
                }
            }
        }

        internal void Carry(Motion pose,Transform eye)
        {
            Set(pose.Grip-pose.Rotation*RotorOffset,pose.Rotation*PalmUp,pose.Weight,pose.Open,eye,true);
        }

        internal void Set(Vector3 wrist,Quaternion rotation,float weight,float open,Transform eye,bool rotor=false,bool shield=false,int pod=-1,bool mallet=false)
        {
            saved=(rotor || shield || mallet || pod>=0)?bones.Length:2+Open.Length;
            for(int i=0;i<saved;i++)
            {
                if(!bones[i])continue;
                positions[i]=bones[i].localPosition;
                rotations[i]=bones[i].localRotation;
            }
            var fore=bones[0];
            var hand=bones[1];
            var axis=fore.position-hand.position;
            var guide=eye.TransformDirection(new Vector3(.44f,-.67f,-.77f)).normalized;
            var target=Vector3.Lerp(hand.position,wrist,weight);
            var final=Quaternion.Slerp(hand.rotation,rotation*grip,weight);
            var steer=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(axis,guide),weight);
            var sleeve=steer*fore.rotation;
            if(rotor || shield || mallet || pod>=0)
            {
                // Supinate the cuff with the palm while keeping the wrist
                // and elbow centres fixed. The world solver then aims the arm.
                var roll=Quaternion.FromToRotation(final*elbowAxis,steer*axis)*final*foreGrip;
                sleeve=Quaternion.Slerp(sleeve,roll,weight);
            }
            fore.SetPositionAndRotation(target+steer*axis,sleeve);
            hand.SetPositionAndRotation(target,final);
            for(int i=2;i<saved;i++)
            {
                if(!bones[i])continue;
                if(pod>=0)
                {
                    float swing=i-2<Open.Length?Open[i-2]:Flick[i-2];
                    var thrown=carry[pod][i]*Quaternion.AngleAxis(swing*open,axes[i]);
                    bones[i].localRotation=Quaternion.Slerp(rotations[i],thrown,Mathf.Clamp01(weight*4));
                    continue;
                }
                if(shield || mallet)
                {
                    bones[i].localRotation=Quaternion.Slerp(rotations[i],mallet?hammer[i]:braced[i],Mathf.Clamp01(weight*12));
                    continue;
                }
                if(rotor)
                {
                    var spread=tray[i]*Quaternion.AngleAxis(Flick[i-2]*open,axes[i]);
                    bones[i].localRotation=Quaternion.Slerp(rotations[i],spread,weight);
                    continue;
                }
                float curl=i<=4 ? -12f : 0f;
                float degrees=Mathf.Lerp(curl,Open[i-2],open)*weight;
                bones[i].localRotation=rotations[i]*Quaternion.AngleAxis(degrees,axes[i]);
            }
        }
        internal void Restore()
        {
            for(int i=0;i<saved;i++)
                if(bones[i])bones[i].SetLocalPositionAndRotation(positions[i],rotations[i]);
            saved=0;
        }
    }

    private sealed class Tool
    {
        internal readonly Transform Root;
        private readonly Transform[] parts;
        private readonly Renderer[] surfaces;
        private int layer=-1;
        internal Tool(Transform root)
        {
            Root=root;
            parts=root.GetComponentsInChildren<Transform>(true);
            surfaces=root.GetComponentsInChildren<Renderer>(true);
        }

        internal void Place(Transform wrist,Vector3 offset,Quaternion orient,int target)
        {
            if(layer!=target)
            {
                layer=target;
                foreach(var part in parts)part.gameObject.layer=target;
                foreach(var surface in surfaces)
                    surface.shadowCastingMode=target==PrismRig.Layer || surface.name=="A4_Glaze"?ShadowCastingMode.Off:ShadowCastingMode.On;
            }
            Root.SetPositionAndRotation(wrist.position+wrist.rotation*offset,wrist.rotation*orient);
        }
    }

    private Hand[] grips;
    private Hand adjusted;
    private Tool knife,rotor,guard,maul,held;
    private readonly Tool[] pods=new Tool[PodMotion.Seats.Length];
    private T6Rig shield;
    private Motion shieldFrame,maulFrame;
    private D8Rig striker;
    private D8Motion.Transition transition;
    private float carryRun;
    private Transform hand;
    private PlayerController actor;
    private Vector3 offset;
    private Quaternion orient;
    private Motion rotorFrame,podFrame;
    private float releaseWeight;
#if TIDE_QA
    internal Transform Prop => held?.Root;
#endif

    internal void Bind(PlayerController player,WeaponSystem gun)
    {
        actor=player;
        grips=new Hand[gun.SlotCount];
        for(int i=0;i<grips.Length;i++)grips[i]=new Hand(gun.ViewAt(i));
    }

    internal void Restore()
    {
        adjusted?.Restore();
        adjusted=null;
    }

    private void Show(Tool item)
    {
        if(held==item)return;
        if(held!=null && held.Root)held.Root.gameObject.SetActive(false);
        held=item;
        if(item!=null)item.Root.gameObject.SetActive(true);
    }

    private Tool Load(string key)
    {
        var prefab=Resources.Load<GameObject>("Station/"+key);
        return prefab?new Tool(Instantiate(prefab,transform,false).transform):null;
    }

    // The shoulder view shifts the weapon host toward the chest. Remove
    // that shift from the free hand and keep both glove links in reach.
    internal static void FitRotor(Transform wrist,Transform fore,Vector3 shoulder,Quaternion mount,Motion frame)
    {
        float span=OperatorPose.UpperArm+Vector3.Distance(wrist.position,fore.position)-.008f;
        var rotation=Quaternion.Slerp(wrist.rotation,frame.Rotation*Quaternion.Inverse(mount),frame.Weight);
        var target=Vector3.Lerp(wrist.position,frame.Grip-frame.Rotation*RotorOffset,frame.Weight);
        var position=Vector3.MoveTowards(shoulder,target,span);
        var turn=rotation*Quaternion.Inverse(wrist.rotation);
        fore.SetPositionAndRotation(position+turn*(fore.position-wrist.position),turn*fore.rotation);
        wrist.SetPositionAndRotation(position,rotation);
    }

    // At high elevation with a full left lean, an upturned wrist can cross
    // the normal elbow pole. Roll it outboard before solving either link.
    internal static Quaternion RotorBend(Quaternion facing,float pitch,float weight)
    {
        float turn=Ease(23f,64f,Mathf.Abs(pitch))*weight;
        return turn>0f ? facing*Quaternion.Euler(0,13f*turn,49f*turn) : facing;
    }

    // The right glove is free of the weapon. Aim the actual palm at the
    // physical release, including a shortened toss against near cover.
    internal Quaternion MatchGuard(Transform wrist,Transform fore,Vector3 shoulder,Quaternion facing)
    {
        if(adjusted==null)return facing;
        T6Motion.Fit(wrist,fore,shoulder,adjusted.Seat,shieldFrame);
        return RotorBend(facing,actor.Pitch,shieldFrame.Weight);
    }

    internal Quaternion MatchMaul(Transform wrist,Transform fore,Vector3 shoulder,Quaternion facing)
    {
        if(adjusted==null)return facing;
        var pole=RotorBend(facing,actor.Pitch,maulFrame.Weight);
        return D8Motion.Fit(wrist,fore,shoulder,adjusted.Seat,maulFrame,pole,adjusted.RestAxis,actor.Kit.Maul);
    }

    internal Quaternion MatchRelease(Transform wrist,Transform fore,Vector3 shoulder,Quaternion facing)
    {
        if(releaseWeight<=0 || !actor.Kit || actor.Kit.Action!=TacticalAction.Throw)return facing;
        if(actor.Kit.Selected==PodMode.Rotor)
        {
            FitRotor(wrist,fore,shoulder,orient,rotorFrame);
            return RotorBend(facing,actor.Pitch,rotorFrame.Weight);
        }
        if(adjusted==null)return facing;
        PodMotion.Fit(wrist,fore,shoulder,adjusted.Seat,podFrame,PodMotion.Seats[(int)actor.Kit.Selected]);
        return RotorBend(facing,actor.Pitch,podFrame.Weight);
    }

    internal void Animate(PrismRig rig,int slot)
    {
        releaseWeight=0;
        var kit=actor.Kit;
        if(!kit || !kit.UsingHands){carryRun=0;Show(null);return;}
        if(kit.CarryingMaul)
        {
            Swing(kit.Maul,rig,slot);
            return;
        }
        if(kit.Guarding)
        {
            Brace(kit.Guard,rig,slot);
            return;
        }
        bool blade=kit.Action==TacticalAction.Knife;
        var eye=actor.PlayerCamera.transform;
        bool ring=kit.Action==TacticalAction.Throw && kit.Selected==PodMode.Rotor;
        var reduced=GameSettings.Current.reducedMotion;
        var frame=ring ? PrepareRotor(kit,eye,reduced) :
            blade ? Evaluate(kit.Action,kit.Age,kit.Committed,reduced) : PreparePod(kit,eye,reduced);
        float amount=frame.Weight;
        // The support hand keeps the weapon on a low sling throughout the gesture.
        float lower=ring || blade || OperatorCamera.IsThirdPerson?.247f:.286f;
        rig.transform.localPosition+=new Vector3(-.112f,-lower,-.046f)*amount;
        rig.transform.localRotation*=Quaternion.Euler(19*amount,-23*amount,17*amount);
        adjusted=grips[slot];
        hand=rig.RightHand;
        if(ring)
        {
            adjusted.Carry(frame,eye);
            orient=adjusted.RotorSeat;
            offset=orient*RotorOffset;
            rotorFrame=frame;
            releaseWeight=amount;
            if(frame.Visible && rotor==null)rotor=Load("R8");
            Show(frame.Visible?rotor:null);
            return;
        }
        if(!blade)
        {
            HoldPod(kit,eye,frame);
            return;
        }
        var toolRotation=eye.rotation*frame.Rotation;
        var grip=eye.TransformPoint(frame.Grip);
        var centre=new Vector3(-.048f,0,.061f);
        adjusted.Set(grip-toolRotation*centre,toolRotation,amount,frame.Open,eye);
        offset=adjusted.Seat*centre;
        orient=adjusted.Seat*Quaternion.Euler(-78,0,0);
        if(!frame.Visible){Show(null);return;}
        if(knife==null)knife=Load("FoundryMineKnife");
        Show(knife);
    }

    private Motion PreparePod(TacticalKit kit,Transform eye,bool reduced)
    {
        float age=kit.Age;
        Vector3 launch=eye.position;
        if(age>PodMotion.Hold && age<.45f)
        {
            var handPoint=TacticalKit.HandPoint(actor,OperatorCamera.SightRay(actor,32f));
            launch=kit.ReleasePosition(handPoint);
        }
        return PodMotion.Lift(age,kit.Committed,reduced,OperatorCamera.IsThirdPerson,
            new Pose(eye.position,eye.rotation),launch);
    }

    private void HoldPod(TacticalKit kit,Transform eye,Motion frame)
    {
        int index=(int)kit.Selected;
        var mount=PodMotion.Seats[index];
        var palm=frame.Rotation*Quaternion.Inverse(mount.Cant);
        adjusted.Set(frame.Grip-palm*mount.Palm,palm,frame.Weight,frame.Open,eye,pod:index);
        orient=adjusted.Seat*mount.Cant;
        offset=adjusted.Seat*mount.Palm;
        releaseWeight=frame.Weight;
        podFrame=frame;
        if(!frame.Visible){Show(null);return;}
        if(pods[index]==null)
        {
            pods[index]=Load(TacticalSignals.Model(kit.Selected));
            if(pods[index]==null)throw new System.InvalidOperationException("Missing "+kit.Selected+" model");
            TacticalSignals.Prepare(pods[index].Root,kit.Selected);
        }
        Show(pods[index]);
    }

    private void Swing(D8Action state,PrismRig rig,int slot)
    {
        var eye=actor.PlayerCamera.transform;
        bool reduced=GameSettings.Current.reducedMotion;
        carryRun=Mathf.MoveTowards(carryRun,actor.IsSprinting && !state.Restricts?1:0,Time.deltaTime*7);
        maulFrame=D8Motion.Raise(state,eye,reduced,OperatorCamera.IsThirdPerson,
            eye.position.y-actor.transform.position.y,carryRun,ref transition);
        float lift=maulFrame.Weight;
        rig.transform.localPosition+=new Vector3(-.237f,-.291f,-.036f)*lift;
        rig.transform.localRotation*=Quaternion.Euler(34*lift,-31*lift,14*lift);
        adjusted=grips[slot];
        hand=rig.RightHand;
        var rotation=maulFrame.Rotation*D8Motion.Cant;
        adjusted.Set(maulFrame.Grip-rotation*D8Motion.Palm,rotation,lift,0,eye,mallet:true);
        orient=adjusted.Seat*Quaternion.Inverse(D8Motion.Cant);
        offset=adjusted.Seat*D8Motion.Palm;
        if(!maulFrame.Visible){Show(null);return;}
        if(maul==null)
        {
            maul=Load("D8");
            if(maul==null)throw new System.InvalidOperationException("Missing D8");
            striker=new D8Rig(maul.Root);
        }
        Show(maul);
        striker.Drive(state.Rotor,state.Recoil,state.Charge,reduced?0:state.Flash,state.Winding);
    }

    private void Brace(T6Guard state,PrismRig rig,int slot)
    {
        var eye=actor.PlayerCamera.transform;
        bool reduced=GameSettings.Current.reducedMotion;
        shieldFrame=T6Motion.Raise(state,eye,reduced,OperatorCamera.IsThirdPerson,eye.position.y-actor.transform.position.y);
        float lift=shieldFrame.Weight;
        rig.transform.localPosition+=new Vector3(-.221f,-.251f,-.027f)*lift;
        rig.transform.localRotation*=Quaternion.Euler(31*lift,-28*lift,12*lift);
        adjusted=grips[slot];
        hand=rig.RightHand;
        var rotation=shieldFrame.Rotation*T6Motion.Cant;
        adjusted.Set(shieldFrame.Grip-rotation*T6Motion.Palm,rotation,lift,0,eye,false,true);
        orient=adjusted.Seat*Quaternion.Inverse(T6Motion.Cant);
        offset=adjusted.Seat*T6Motion.Palm-orient*T6Rig.Grip;
        if(!shieldFrame.Visible){Show(null);return;}
        if(guard==null)
        {
            guard=Load("T6");
            if(guard==null)throw new System.InvalidOperationException("Missing T6 grip");
            shield=new T6Rig(guard.Root);
        }
        Show(guard);
        float now=Time.time;
        shield.Drive(state.Extension(now),state.Released?0:state.Bars,
            reduced?0:state.Impact(now),reduced?0:state.Pulse(now),reduced?0:now);
    }

    // Keep the same grip on both sides of a corner. A fixed probe in the
    // shoulder frame tucks the whole wind-up before the rim touches a wall.
    // A second sweep fits the actual centre to walls, jambs and the ceiling.
    internal sealed class RotorCover
    {
        private const int Mask=RuntimeNavMeshBuilder.GeometryMask | 1 | (1<<12);
        private readonly RaycastHit[] hits=new RaycastHit[8];
        private readonly float[] correction=new float[8];

        internal Vector3 Fit(Vector3 eye,Quaternion facing,Vector3 point,Vector3 launch,float age)
        {
            const float probe=.37f;
            if(age<RotorReady)
            {
                var axis=facing*new Vector3(.84f,0,.54f).normalized;
                int sides=Physics.SphereCastNonAlloc(eye,ReturnRotor.Radius,axis,hits,probe,Mask,QueryTriggerInteraction.Ignore);
                float tuck=0;
                for(int i=0;i<sides;i++)
                {
                    float slope=-Vector3.Dot(axis,hits[i].normal);
                    float room=ReturnRotor.Radius+hits[i].distance*slope;
                    tuck=Mathf.Max(tuck,Ease(.30f,.177f,room)*Ease(0,.07f,(probe-hits[i].distance)*slope));
                }
                var low=eye+facing*new Vector3(.216f,-.24f,.28f);
                point=Vector3.Lerp(point,Vector3.Lerp(low,launch,Ease(.182f,RotorReady,age)),tuck);
            }
            var travel=point-eye;
            float length=travel.magnitude;
            if(length<.0001f)return point;
            var direction=travel/length;
            float radius=Mathf.Lerp(ReturnRotor.Radius,.053f,Ease(TacticalKit.PodRelease,.449f,age));
            int count=Physics.SphereCastNonAlloc(eye,radius,direction,hits,length,Mask,QueryTriggerInteraction.Ignore);
            if(count==0)return point;
            // Dykstra projections retain the tangent motion when the nearest
            // contact switches between adjoining surfaces. No per-frame lists.
            for(int pass=0;pass<(count>1?5:1);pass++)
            for(int i=0;i<count;i++)
            {
                var normal=hits[i].normal;
                float prior=pass==0 ? 0f : correction[i];
                float depth=Vector3.Dot(normal,direction*hits[i].distance-travel);
                float amount=Mathf.Max(0,prior+depth);
                travel+=normal*(amount-prior);
                correction[i]=amount;
            }
            return eye+travel;
        }
    }

    private RotorCover cover;
    private Motion PrepareRotor(TacticalKit kit,Transform eye,bool reduced)
    {
        bool outside=OperatorCamera.IsThirdPerson;
        var pose=new Pose(eye.position,eye.rotation);
        var facing=TacticalKit.RotorPose(actor);
        float age=kit.Age;
        var launch=new Pose(eye.position,facing);
        if(age>.182f && age<.456f)
        {
            var logical=TacticalKit.HandPoint(actor,OperatorCamera.SightRay(actor,TacticalKit.RotorReach));
            var point=kit.ReleasePosition(logical);
            // A cancelled throw returns to a low guard. Preserve the logical
            // launch centre and horizontal bearing on every permitted throw.
            if((point-logical).sqrMagnitude>.000001f)
                point=outside ? eye.position+facing*new Vector3(.19f,-.20f,.302f) :
                    eye.TransformPoint(new Vector3(.196f,-.181f,.204f));
            else if(outside && age>=RotorReady && age<=TacticalKit.PodRelease)
                return RotorMotion(age,kit.Committed,reduced,true,pose,new Pose(logical,facing));
            launch.position=point;
        }
        var frame=RotorMotion(age,kit.Committed,reduced,outside,pose,launch);
        if(!outside || frame.Weight<=0f)return frame;
        cover??=new RotorCover();
        var grip=cover.Fit(eye.position,facing,frame.Grip,launch.position,age);
        return new Motion(grip,frame.Rotation,frame.Weight,frame.Open,frame.Visible);
    }

    private void LateUpdate()
    {
        if(held==null)return;
        if(!actor || !actor.Kit || !actor.Kit.UsingHands || MissionDirector.IsGameOver)
        {
            Show(null);
            return;
        }
        held.Place(OperatorCamera.Socket(hand),offset,orient,
            OperatorCamera.IsThirdPerson?OperatorBody.Layer:PrismRig.Layer);
    }

    private void OnDisable()
    {
        Restore();
        Show(null);
    }
}
