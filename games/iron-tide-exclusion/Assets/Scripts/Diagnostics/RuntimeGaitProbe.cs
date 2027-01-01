#if TIDE_QA
using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>-batchmode -nographics -map forge -gaitprobe [output-directory].
/// Add -covermotion for a dedicated close-cover run. No frame capture.</summary>
[DefaultExecutionOrder(220)]
public sealed class RuntimeGaitProbe : MonoBehaviour
{
    private static readonly Vector3 Lane=new Vector3(165,1,155);
    private PlayerController player;
    private WeaponSystem gun;
    private OperatorBody suit;
    private Vector2 travel,look;
    private OperatorAction keys;
    private string stage;
    private float previousStep;
    private int errors,cases;
    private bool capture,cover;
    private float wallZ;
    private readonly StringBuilder trace=new StringBuilder("case,tick,scale,ux,uy,uz,wx,wy,wz,chest_deg,belt_deg,head_deg,fold,wall_mm,pitch_deg,lean,muzzle_gap_mm\n");

    private sealed class Samples
    {
        public int Frames,Contacts,Pairs,Swings,Treads,Air,Tool,Missing;
        public float Slip,Gap,Penetration,Rise,LeftGap,RightGap,HandDelta,StopTravel;
        public int Settling,Unsupported;
        public readonly Vector3[] Last=new Vector3[2];
        public readonly bool[] Planted=new bool[2];
        public Vector3 PreviousHand;
        public Quaternion Chest,Belt,Head;
        public float ShoulderTravel,HipTravel,Glance,PropGap,Fold;
        public float MuzzleGap=float.PositiveInfinity;
    }
    private Samples sample;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-gaitprobe")>=0)
            new GameObject("F17 action audit").AddComponent<RuntimeGaitProbe>();
    }

    private void OnEnable()
    {
        previousStep=Time.captureDeltaTime;
        Time.captureDeltaTime=1f/60f;
        Application.logMessageReceived+=Observe;
    }

    private void OnDisable()
    {
        if(player)player.ProbeInput=null;
        Time.captureDeltaTime=previousStep;
        Application.logMessageReceived-=Observe;
    }

    private void Observe(string message,string stack,LogType type)
    {
        if(type is LogType.Error or LogType.Assert or LogType.Exception)++errors;
    }

    private IEnumerator Start()
    {
        cover=Array.IndexOf(Environment.GetCommandLineArgs(),"-covermotion")>=0;
        var runner=Exercise();
        string cause=null;
        double end=Time.realtimeSinceStartupAsDouble+75;
        while(true)
        {
            try
            {
                Require(errors==0 && !MissionDirector.IsGameOver && Time.realtimeSinceStartupAsDouble<end,
                    "runtime error, timeout or game ended");
                if(!runner.MoveNext())break;
            }
            catch(Exception ex){cause=ex.ToString();break;}
            yield return null;
        }
        capture=false;
        enabled=false;
        try
        {
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-gaitprobe")+1;
            if(index<args.Length && !args[index].StartsWith("-",StringComparison.Ordinal))
            {
                var folder=Directory.CreateDirectory(args[index]);
                File.WriteAllText(Path.Combine(folder.FullName,"F17_motion.csv"),trace.ToString());
            }
        }
        catch(Exception ex){cause=ex.ToString();}
        var summary=$"cases={cases} errors={errors} stage={stage} map={MissionSession.MissionId}";
        bool passed=cause==null && errors==0 && cases==(cover?24:21);
        if(passed)Debug.Log("GAITPROBE_PASS "+summary);
        else Debug.LogError($"GAITPROBE_FAIL {summary} {cause}");
        Application.Quit(passed?0:33);
    }

    private static void Require(bool test,string message)
    {
        if(!test)throw new InvalidOperationException(message);
    }

    private void Begin(string name)
    {
        stage=name;
        sample=new Samples();
        capture=true;
    }

    private void End()
    {
        capture=false;
        var s=sample;
        Debug.Log($"GAITPROBE_CASE name={stage} frames={s.Frames} lost={s.Missing} contacts={s.Contacts} " +
            $"pairs={s.Pairs} swings={s.Swings} treads={s.Treads} air={s.Air} tools={s.Tool} " +
            $"slipMm={1000*s.Slip:F3} gapMm={1000*s.Gap:F3} sinkMm={1000*s.Penetration:F3} " +
            $"riseMm={1000*s.Rise:F2} leftMm={1000*s.LeftGap:F3} rightMm={1000*s.RightGap:F3} " +
            $"handStepMm={1000*s.HandDelta:F2} chestDeg={s.ShoulderTravel:F2} " +
            $"hipDeg={s.HipTravel:F2} headDeg={s.Glance:F2} propMm={s.PropGap*1000:F3}"+
            (cover?$" fold={s.Fold:F3} muzzleMm={1000*s.MuzzleGap:F2}"+
                $" settle={s.Settling} unsupported={s.Unsupported} stopStepMm={1000*s.StopTravel:F3}":""));
        Require(s.Frames>=6 && s.Missing==0,"external pose lost");
        Require(s.LeftGap<.0003f && s.RightGap<.0003f,"hand detached from receiver");
        Require(s.PropGap<.0004f,"tool centre detached from the glove");
        ++cases;
    }

    // Independently sample the heel, ball and two rows of rising toe lugs
    // from the published sole rather than trusting the IK target residual.
    private static float LowestLug(Vector3 ankle,Quaternion orientation)
    {
        float result=float.MaxValue;
        void Lug(float z,float h)
        {
            var p=ankle+orientation*new Vector3(0,h-OperatorPose.BootHeight,z);
            if(!Physics.Raycast(p+Vector3.up*.32f,Vector3.down,out var hit,.72f,
                RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore))return;
            float y=hit.point.y;
            // The fixture has the measured 27 rises, six-and-a-half mm ribs.
            if(Mathf.Abs(p.x-Lane.x)<1.6f && p.z>=Lane.z+20 && p.z<Lane.z+28)
                y=Lane.y+(Mathf.Floor((p.z-Lane.z-20)*27/8)+.5f)*(2.85f/27)+.0065f;
            result=Mathf.Min(result,p.y-y);
        }
        Lug(-.081f,0);
        Lug(.022f,0);
        Lug(.129f,0);
        Lug(.159f,.002f);
        Lug(.187f,.007f);
        return result;
    }

    private void LateUpdate()
    {
        if(!capture)return;
        var s=sample;
        if(!suit || !OperatorCamera.IsThirdPerson){++s.Missing;return;}
        var rig=gun.PresentedRig;
        var host=suit.Socket(rig.transform);
        var right=suit.Socket(rig.RightHand);
        float Grip(Transform hand)=>Vector3.Distance(suit.Socket(hand).position,
            host.TransformPoint(rig.transform.InverseTransformPoint(hand.position)));
        s.LeftGap=Mathf.Max(s.LeftGap,Grip(rig.LeftHand));
        if(!player.Kit.Busy)s.RightGap=Mathf.Max(s.RightGap,Grip(rig.RightHand));
        var prop=gun.Gestures.Prop;
        if(prop)
        {
            ++s.Tool;
            // Invert the published mount. Compare the three coordinates of
            // the wrist, so a prop on the wrong side at the right radius fails.
            var kit=player.Kit;
            Vector3 anchor;
            if(kit.Action==TacticalAction.Knife)
                anchor=Quaternion.Inverse(Quaternion.Euler(-78,0,0))*new Vector3(-.048f,0,.061f);
            else if(kit.Selected==PodMode.Rotor)anchor=OperatorGesture.RotorOffset;
            else
            {
                var mount=PodMotion.Seats[(int)kit.Selected];
                anchor=Quaternion.Inverse(mount.Cant)*mount.Palm;
            }
            var inferred=prop.position-prop.rotation*anchor;
            s.PropGap=Mathf.Max(s.PropGap,Vector3.Distance(right.position,inferred));
        }
        var handPosition=player.transform.InverseTransformPoint(right.position);
        if(s.Frames>0)s.HandDelta=Mathf.Max(s.HandDelta,Vector3.Distance(s.PreviousHand,handPosition));
        s.PreviousHand=handPosition;
        if(!player.Grounded && suit.SupportedPatches==0)++s.Air;
        if(suit.Settling)
        {
            ++s.Settling;
            if(!suit.Contact(0) && !suit.Contact(1))++s.Unsupported;
        }
        for(int i=0;i<2;i++)
        {
            var p=suit.Ankle(i);
            if(suit.Settling && s.Frames>0)
                s.StopTravel=Mathf.Max(s.StopTravel,Vector3.ProjectOnPlane(p-s.Last[i],Vector3.up).magnitude);
            bool contact=suit.Contact(i);
            s.Rise=Mathf.Max(s.Rise,suit.Lift(i));
            if(contact)
            {
                ++s.Contacts;
                if(suit.Support(i).TreadHalf>0)++s.Treads;
                if(s.Planted[i])
                {
                    ++s.Pairs;
                    s.Slip=Mathf.Max(s.Slip,Vector3.ProjectOnPlane(p-s.Last[i],Vector3.up).magnitude);
                }
                float gap=LowestLug(p,suit.FootOrientation(i));
                s.Gap=Mathf.Max(s.Gap,gap);
                s.Penetration=Mathf.Max(s.Penetration,-gap);
            }
            else if(s.Planted[i])++s.Swings;
            s.Last[i]=p;
            s.Planted[i]=contact;
        }
        if(s.Frames==0)
        {
            s.Chest=suit.ChestAngle;
            s.Belt=suit.BeltAngle;
            s.Head=suit.HeadAngle;
        }
        float chest=Quaternion.Angle(s.Chest,suit.ChestAngle);
        float belt=Quaternion.Angle(s.Belt,suit.BeltAngle);
        float head=Quaternion.Angle(s.Head,suit.HeadAngle);
        s.ShoulderTravel=Mathf.Max(s.ShoulderTravel,chest);
        s.HipTravel=Mathf.Max(s.HipTravel,belt);
        s.Glance=Mathf.Max(s.Glance,head);
        float clearance=cover?wallZ-suit.Socket(rig.Muzzle).position.z:0;
        float standoff=cover?wallZ-player.transform.position.z:0;
        s.MuzzleGap=Mathf.Min(s.MuzzleGap,clearance);
        s.Fold=Mathf.Max(s.Fold,rig.Fold);
        var u=suit.LeftSleeve;
        var w=suit.LeftWrist;
        trace.AppendLine(FormattableString.Invariant(
            $"{stage},{s.Frames},{suit.SpineScale:F6},{u.x:F6},{u.y:F6},{u.z:F6},{w.x:F6},{w.y:F6},{w.z:F6},{chest:F3},{belt:F3},{head:F3},{rig.Fold:F5},{1000*standoff:F3},{player.Pitch:F3},{player.LeanAmount:F4},{1000*clearance:F3}"));
        ++s.Frames;
    }

    private void Block(Vector3 point,Vector3 size,float pitch=0)
    {
        var block=new GameObject("Gait lane"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        block.transform.SetParent(transform,false);
        block.transform.SetPositionAndRotation(Lane+point,Quaternion.Euler(pitch,0,0));
        block.AddComponent<BoxCollider>().size=size;
    }

    private void Fixtures()
    {
        Block(new Vector3(0,-.15f,0),new Vector3(40,.3f,40));
        float pitch=-Mathf.Atan2(2.85f,8)*Mathf.Rad2Deg;
        var normal=Quaternion.Euler(pitch,0,0)*Vector3.up;
        Block(new Vector3(0,2.85f*.5f,24)-normal*.14f,
            new Vector3(3.6f,.28f,Mathf.Sqrt(64f+2.85f*2.85f)),pitch);
        Block(new Vector3(0,2.70f,32),new Vector3(8,.3f,8));
        Physics.SyncTransforms();
    }

    // A real motor walks into a test wall. Do not set a folded fraction,
    // bone transforms or a prescribed standoff. Each entry begins at rest.
    private IEnumerator Cover()
    {
        const float front=1.5f;
        wallZ=Lane.z+front;
        Block(new Vector3(0,1.55f,front+.05f),new Vector3(11,4,.10f));
        Physics.SyncTransforms();
        for(int slot=0;slot<3;slot++)
        {
            player.ReturnToFloor(Lane+Vector3.up*.025f,0,0);
            if(slot!=0)
            {
                keys=slot==1?OperatorAction.Secondary:OperatorAction.Magnetic;
                yield return null;
                keys=0;
                while(gun.Drawing)yield return null;
                keys=OperatorAction.CycleGear;
                yield return null;
                keys=0;
            }
            for(int i=0;i<22;i++)yield return null;
            Require(gun.CurrentSlot==slot && player.Kit.Selected==(PodMode)slot,"cover loadout");
            Begin("approach"+slot);
            travel=Vector2.up;
            for(int i=0;i<26;i++)yield return null;
            travel=Vector2.zero;
            for(int i=0;i<17;i++)yield return null;
            End();
            Require(sample.Fold>.8f && player.Grounded,"insufficient weapon retraction");
            Require(sample.Pairs>=30 && sample.Slip<.001f && sample.Settling>=14 &&
                sample.Unsupported==0 && sample.StopTravel<.055f &&
                sample.Gap<.002f && sample.Penetration<.002f,"unstable wall stop");

            foreach(var stance in new[]{OperatorAction.None,OperatorAction.LeanLeft,
                OperatorAction.LeanRight,OperatorAction.Crouch})
            {
                Begin(stance.ToString()+slot);
                keys=stance;
                for(int i=0;i<91;i++)
                {
                    // Look up 24 degrees, down 56 and settle back at level.
                    look=new Vector2(0,i<11?0:i<23?2:i<63?-2:2);
                    yield return null;
                }
                look=Vector2.zero;
                End();
                Require(sample.Contacts==2*sample.Frames && sample.Slip<.001f &&
                    sample.Gap<.002f && sample.Penetration<.002f,"unstable covered stance");
            }
            Begin("sight"+slot);
            keys=OperatorAction.Aim;
            for(int i=0;i<22;i++)yield return null;
            keys=0;
            for(int i=0;i<22;i++)yield return null;
            End();
            Require(sample.MuzzleGap>=0,"aiming muzzle crossed cover");
            Require(sample.Contacts==2*sample.Frames && sample.Slip<.001f &&
                sample.Gap<.002f && sample.Penetration<.002f,"unstable crouch release");

            foreach(var use in new[]{OperatorAction.Knife,OperatorAction.Throw})
            {
                bool blade=use==OperatorAction.Knife;
                var pose=blade?OperatorAction.LeanLeft:OperatorAction.Crouch;
                int frames=blade?10:21;
                keys=pose;
                for(int i=0;i<frames;i++)
                {
                    look=new Vector2(0,-2);
                    yield return null;
                }
                look=Vector2.zero;
                Begin((blade?"blade":"pod")+slot);
                keys=pose|use;
                yield return null;
                keys=pose;
                Require(player.Kit.Busy,"cover action rejected");
                while(player.Kit.Busy)yield return null;
                for(int i=0;i<8;i++)yield return null;
                End();
                Require(sample.Tool>5 && !gun.Gestures.Prop,"cover prop activation");
                keys=0;
                for(int i=0;i<frames;i++)
                {
                    look=new Vector2(0,2);
                    yield return null;
                }
                look=Vector2.zero;
                for(int i=0;i<16;i++)yield return null;
            }
        }
    }

    private IEnumerator Exercise()
    {
        while(!PlayerController.Instance || !PlayerController.Instance.Kit || !ProductMenuController.Instance)
            yield return null;
        player=PlayerController.Instance;
        gun=player.Weapon;
        player.SetProbeProtection(120);
        player.ProbeInput=()=>new OperatorInput(travel,look,keys);
        Fixtures();
        while(!player.Grounded || gun.Drawing || ProductMenuController.IsPaused)yield return null;
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        for(int i=0;i<9;i++)yield return null;
        suit=player.GetComponent<OperatorBody>();
        Require(suit && MissionSession.IsAutomated && OperatorCamera.IsThirdPerson,"third-person bind");
        if(cover)
        {
            var lane=Cover();
            while(lane.MoveNext())yield return null;
            yield break;
        }
        Begin("spawn");
        for(int i=0;i<12;i++)yield return null;
        End();
        Require(suit.SupportedPatches==2 && sample.Contacts==24 && sample.Gap<.002f &&
            sample.Penetration<.002f && sample.Slip<.001f,"standing sole or contact patch");

        player.ReturnToFloor(Lane+Vector3.up*.035f,0,0);
        for(int i=0;i<15;i++)yield return null;
        Begin("turn");
        for(int i=0;i<95;i++)
        {
            look=new Vector2(i<52?2.1f:0,0);
            yield return null;
        }
        End();
        Require(sample.Swings>=3 && sample.Rise>.03f && sample.Contacts>=sample.Frames &&
            sample.Slip<.001f,"pivot did not transfer weight");

        foreach(var entry in new[]{
            ("walk",Vector2.up,OperatorAction.None),
            ("strafe",Vector2.right,OperatorAction.None),
            ("back",Vector2.down,OperatorAction.None),
            ("sprint",(Vector2.up+Vector2.right).normalized,OperatorAction.Sprint),
            ("crouch",Vector2.left,OperatorAction.Crouch)})
        {
            travel=entry.Item2;
            keys=entry.Item3;
            player.ReturnToFloor(Lane+Vector3.up*.03f,0,0);
            for(int i=0;i<24;i++)yield return null;
            Begin(entry.Item1);
            for(int i=0;i<96;i++)yield return null;
            End();
            Require(sample.Swings>=4 && sample.Pairs>=10 && sample.Rise>.045f &&
                sample.Slip<.001f && sample.Gap<.002f && sample.Penetration<.002f,"unstable flat stride");
        }

        keys=0;
        travel=Vector2.up;
        for(int n=0;n<2;n++)
        {
            bool up=n==0;
            player.ReturnToFloor(Lane+(up?new Vector3(0,.03f,18.8f):new Vector3(0,2.88f,29.2f)),up?0:180,0);
            for(int i=0;i<11;i++)yield return null;
            Begin(up?"ascent":"descent");
            for(int i=0;i<126;i++)yield return null;
            End();
            Require(sample.Treads>12 && sample.Slip<.001f && sample.Gap<.003f && sample.Penetration<.003f,
                "stair support missed a visible tread");
        }

        travel=Vector2.zero;
        player.ReturnToFloor(Lane+Vector3.up*.025f,0,0);
        for(int i=0;i<18;i++)yield return null;
        Begin("jump");
        keys=OperatorAction.Jump;
        yield return null;
        keys=0;
        for(int i=0;i<126;i++)yield return null;
        End();
        Require(sample.Air>15 && player.Grounded && suit.SupportedPatches==2,"landing did not recover");

        Begin("look");
        for(int i=0;i<132;i++)
        {
            look=new Vector2(0,i<33?2:i<99?-2:2);
            keys=i<66?OperatorAction.LeanLeft:OperatorAction.LeanRight;
            yield return null;
        }
        look=Vector2.zero;
        keys=0;
        End();
        for(int i=0;i<16;i++)yield return null;

        Begin("deploy");
        keys=OperatorAction.Deploy;
        yield return null;
        keys=0;
        for(int i=0;i<26;i++)yield return null;
        End();
        Require(player.Projector.Placements==1 && sample.Glance>2f && sample.ShoulderTravel>1.8f &&
            sample.HipTravel>.6f && !gun.Gestures.Prop,"K4 remote did not glance at the cuff");

        foreach(var action in new[]{OperatorAction.Knife,OperatorAction.Throw})
        {
            Begin(action==OperatorAction.Knife?"knife":"throw");
            keys=action;
            yield return null;
            keys=0;
            Require(player.Kit.Busy,"action did not start");
            while(player.Kit.Busy)yield return null;
            for(int i=0;i<4;i++)yield return null;
            End();
            Require(sample.Tool>6 && !gun.Gestures.Prop,"prop did not return");
            Require(sample.ShoulderTravel>4 && sample.HipTravel>1.6f,"no weight transfer at delivery");
        }

        for(int slot=0;slot<3;slot++)
        {
            if(slot!=0)
            {
                keys=slot==1?OperatorAction.Secondary:OperatorAction.Magnetic;
                yield return null;
                keys=0;
                while(gun.Drawing)yield return null;
            }
            Require(gun.CurrentSlot==slot,"weapon slot did not change");
            int previous=gun.Shots;
            keys=OperatorAction.Fire;
            for(int i=0;i<(slot==2?35:1);i++)yield return null;
            keys=0;
            for(int i=0;i<12;i++)yield return null;
            Require(gun.Shots==previous+1,"no round to replace");
            Begin("reload"+slot);
            keys=OperatorAction.Reload;
            yield return null;
            keys=0;
            Require(gun.Reloading,"reload did not start");
            while(gun.Reloading)yield return null;
            for(int i=0;i<6;i++)yield return null;
            End();
            Require(gun.MagazineAmmo==gun.MagazineSize,"reload did not finish");
            Require(sample.ShoulderTravel>1.8f && sample.HipTravel>.65f,"no shoulder movement on reload");
            if(slot==0)continue;

            // The remaining receivers have different wrist spans. Stress
            // the low sling while crouching and while looking up in a lean.
            player.ReturnToFloor(Lane+Vector3.up*.03f,0,slot==1?38f:-42f);
            var stance=slot==1?OperatorAction.Crouch:OperatorAction.LeanLeft;
            keys=stance|OperatorAction.CycleGear;
            yield return null;
            keys=stance;
            for(int i=0;i<20;i++)yield return null;
            Require(player.Kit.Selected==(PodMode)slot,"device type did not advance");
            foreach(var use in new[]{OperatorAction.Knife,OperatorAction.Throw})
            {
                Begin((use==OperatorAction.Knife?"knife":"throw")+slot);
                keys=stance|use;
                yield return null;
                keys=stance;
                Require(player.Kit.Busy,"secondary gesture did not begin");
                while(player.Kit.Busy)yield return null;
                for(int i=0;i<5;i++)yield return null;
                End();
                Require(sample.Tool>6 && !gun.Gestures.Prop,"unexpected tool duration");
            }
            keys=0;
            player.ReturnToFloor(Lane+Vector3.up*.03f,0,0);
            for(int i=0;i<17;i++)yield return null;
        }
        keys=OperatorAction.ToggleView;
        yield return null;
        keys=0;
        yield return null;
        Require(!OperatorCamera.Requested && suit.SupportedPatches==0,"sole overlay leaked to first person");
    }
}
#endif
