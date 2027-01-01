using System;
using UnityEngine;
using static BracerKinematics;

// One set of rigid joints drives both skins and the live contact shapes.
// Navigation alone moves the owner. No part of the pose depends on visibility.
[DisallowMultipleComponent,DefaultExecutionOrder(75)]
public sealed class BracerRig : MonoBehaviour
{
    private static readonly string[] Names={
        "Chassis","High","Low",
        "LFUpper","LFLower","LFPaw","RFUpper","RFLower","RFPaw",
        "LHUpper","LHLower","LHPaw","RHUpper","RHLower","RHPaw","LHSlide","RHSlide"
    };
    private static readonly int ThreatID=Shader.PropertyToID("_Threat");
    private static readonly int VitalID=Shader.PropertyToID("_Vital");
    private static readonly int PulseID=Shader.PropertyToID("_Pulse");
    [SerializeField] private SkinnedMeshRenderer detail,distant;
    [SerializeField] private Transform[] joints;
    [SerializeField] private Vector3[] bind;
    [SerializeField] private Transform nose;
    private MaterialPropertyBlock block;
    private Vector3 painted;
    private EnemyAI owner;
    private Vector3 lastPosition;
    private Quaternion lastRotation;
    private float clock,phase,gait,groundHeight,slope,bank,nextGround;
    private float lastHealth,flinch,impactSide,impactAge=1f,fall;
    private bool moving,settled;
    private DronePhase previous;
    private struct Foot
    {
        internal Vector3 lastRest,point,start,normal,target;
        internal Quaternion sole;
        internal float lift,cycle,takeoff;
        internal bool swing;
    }
    private readonly Foot[] feet=new Foot[4];
    internal Transform Nose=>nose;
    internal Transform Pin(string key)
    {
        int i=Array.IndexOf(Names,key);
        return i>=0 && joints!=null && joints.Length>i ? joints[i] : null;
    }
    public bool Ready
    {
        get
        {
            if(!detail || !distant || detail==distant || !detail.sharedMesh || !distant.sharedMesh || !nose ||
                joints?.Length!=Names.Length || bind?.Length!=Names.Length)return false;
            for(int i=0;i<Names.Length;i++)if(!joints[i])return false;
            return true;
        }
    }
    private static int Hip(int leg)=>3+leg*3;

#if UNITY_EDITOR
    public void Author(SkinnedMeshRenderer near,SkinnedMeshRenderer field)
    {
        if(!near || !field || near==field || !near.transform.IsChildOf(transform) ||
           !field.transform.IsChildOf(transform))
            throw new InvalidOperationException("K-12 requires two skins on the same root.");
        var high=near.bones;
        var low=field.bones;
        if(high.Length!=Names.Length || low.Length!=Names.Length)
            throw new InvalidOperationException("Expected all 17 K-12 bearings in each LOD.");
        joints=new Transform[Names.Length];
        bind=new Vector3[Names.Length];
        for(int i=0;i<Names.Length;i++)
        {
            string label=Names[i];
            var bone=Array.Find(high,t=>t && (t.name==label || t.name=="Bracer_"+label || t.name=="Pivot • "+label));
            if(!bone || !bone.IsChildOf(transform) || Array.IndexOf(low,bone)<0)
                throw new InvalidOperationException("Missing shared K-12 bearing "+label);
            if(Quaternion.Angle(bone.rotation,transform.rotation)>.05f ||
                (bone.localScale-Vector3.one).sqrMagnitude>1e-6f)
                throw new InvalidOperationException("Non-metric K-12 bearing "+label);
            joints[i]=bone;
            bind[i]=transform.InverseTransformPoint(bone.position);
        }
        void Parent(int i,Transform expected)
        {
            if(joints[i].parent!=expected)throw new InvalidOperationException("K-12 parent mismatch "+Names[i]);
        }
        Parent(0,transform);
        Parent(1,joints[0]);
        Parent(2,joints[0]);
        for(int i=0;i<4;i++)
        {
            int hip=Hip(i);
            Parent(hip,joints[0]);
            if(i>=2)Parent(13+i,joints[hip]);
            Parent(hip+1,i<2?joints[hip]:joints[13+i]);
            Parent(hip+2,joints[hip+1]);
            if(i>=2 && (bind[13+i]-bind[hip+1]).sqrMagnitude>1e-8f)
                throw new InvalidOperationException("K-12 knee and sleeve must be concentric.");
            if(SagittalLength(bind[hip+1]-bind[hip])<.28f ||
               SagittalLength(bind[hip+2]-bind[hip+1])<.22f || bind[hip+2].y<.09f || bind[hip+2].y>.13f)
                throw new InvalidOperationException("K-12 link scale mismatch "+Names[hip]);
        }
        if((bind[0]-Vector3.up*.58752f).sqrMagnitude>1e-6f ||
           (bind[1]-new Vector3(0,.6732f,.65008f)).sqrMagnitude>1e-6f ||
           (bind[2]-new Vector3(0,.55216f,.64464f)).sqrMagnitude>1e-6f)
            throw new InvalidOperationException("K-12 bind axes differ from the fabrication record.");
        detail=near;
        distant=field;
        if(!nose)nose=new GameObject("Bracer pad centre").transform;
        nose.SetParent(joints[0],false);
        nose.localRotation=Quaternion.identity;
        Head(0);
    }
#endif

    internal void Bind(EnemyAI source)
    {
        if(!Ready || !source || source.Archetype!=DroneRole.Ram || !transform.IsChildOf(source.transform))
            throw new InvalidOperationException("Invalid K-12 rig or combat owner.");
        owner=source;
        lastHealth=source.CurrentHealth;
        clock=Mathf.Repeat(source.transform.position.x*.61f+source.transform.position.z*.37f,2f);
        phase=gait=flinch=fall=0;
        impactAge=1f;
        moving=settled=false;
        previous=DronePhase.Idle;
        Step(0,true,owner.Skill,owner.SkillProgress);
    }

    // Rebuild from the bearings on every call, including phase zero. The
    // guide's right hind paw uses the calibrated telescopic portrait stance.
    internal void Display(float phase)
    {
        if(owner || !Ready)return;
        float open=Mathf.Clamp01(phase);
        joints[0].SetLocalPositionAndRotation(bind[0]+new Vector3(0,-.064f,-.053f)*open,
            Quaternion.AngleAxis(1.4f*open,Vector3.right));
        Head(open);
        for(int i=0;i<4;i++)
        {
            var point=bind[Hip(i)+2];
            if(i==3)point.z+=PortraitHind;
            if(i==1)point.z+=PortraitFore;
            Place(i,point,Quaternion.identity,i==3?1f:i==2?open*.25f:0f);
        }
        Paint(open,1f,0f);
    }

    private void Head(float opening)
    {
        joints[1].localRotation=Quaternion.AngleAxis(-10f*opening,Vector3.right);
        joints[2].localRotation=Quaternion.AngleAxis(10f*opening,Vector3.right);
        // The common outlet is the measured centre of both moving tread faces.
        nose.localPosition=(joints[1].localPosition+joints[1].localRotation*UpperPad+
            joints[2].localPosition+joints[2].localRotation*LowerPad)*.5f;
    }
    private void Place(int leg,Vector3 target,Quaternion sole,float compression)
    {
        int i=Hip(leg);
        var body=joints[0];
        var hip=body.localPosition+body.localRotation*(bind[i]-bind[0]);
        var pose=Solve(bind[i+1]-bind[i],bind[i+2]-bind[i+1],target-hip,leg<2?0:compression);
        joints[i].localRotation=Quaternion.Inverse(body.localRotation)*pose.Upper;
        if(leg>=2)joints[13+leg].localPosition=pose.Sleeve;
        joints[i+1].localRotation=Quaternion.Inverse(pose.Upper)*pose.Lower;
        joints[i+2].localRotation=Quaternion.Inverse(pose.Lower)*sole;
    }
    private void Paint(float threat,float life,float pulse)
    {
        var next=new Vector3(Mathf.Clamp01(threat),Mathf.Clamp01(life),Mathf.Clamp01(pulse));
        if(block!=null && next.Equals(painted))return;
        painted=next;
        block??=new MaterialPropertyBlock();
        void Tint(SkinnedMeshRenderer skin)
        {
            skin.GetPropertyBlock(block);
            block.SetFloat(ThreatID,painted.x);
            block.SetFloat(VitalID,painted.y);
            block.SetFloat(PulseID,painted.z);
            skin.SetPropertyBlock(block);
        }
        Tint(detail);
        Tint(distant);
    }

    private void LateUpdate()
    {
        if(owner && !settled && Time.deltaTime>0f && !ProductMenuController.IsPaused)
            Step(Time.deltaTime,false,owner.Skill,owner.SkillProgress);
    }

    private void Step(float dt,bool reset,DronePhase skill,float progress)
    {
        var anchor=transform.position;
        var facing=transform.rotation;
        var delta=anchor-lastPosition;
        delta.y=0f;
        float turn=Quaternion.Angle(lastRotation,facing)*Mathf.Deg2Rad;
        // Lateral hip travel is shorter than the available sagittal reach.
        // Count the outside paw's arc too, otherwise it skids on a fast turn.
        float fore=Vector3.Dot(delta,transform.forward);
        float sideTravel=1.30f*Mathf.Abs(Vector3.Dot(delta,transform.right))+.95f*turn;
        float travel=Mathf.Sqrt(fore*fore+sideTravel*sideTravel);
        reset|=travel>1.15f || Mathf.Abs(anchor.y-lastPosition.y)>.62f;
        if(reset)travel=0f;
        lastPosition=anchor;
        lastRotation=facing;
        clock+=dt;
        bool reduced=GameSettings.Current.reducedMotion;
        bool dead=owner.State==EnemyState.Dead;
        bool stunned=!dead && owner.ArcSuppressed;
        bool rush=!dead && !stunned && skill==DronePhase.Rush;
        bool brace=!dead && !stunned && skill==DronePhase.Brace;
        bool stride=!dead && !stunned && travel>.00025f;
        float motion=reduced?.32f:1f;
        if(owner.CurrentHealth<lastHealth)
        {
            flinch=1f;
            impactSide=Mathf.Clamp(transform.InverseTransformDirection(owner.LastImpactDirection).x,-1f,1f);
        }
        lastHealth=owner.CurrentHealth;
        if(previous==DronePhase.Rush && skill==DronePhase.Recover && !stunned)impactAge=0;
        previous=skill;
        if(dead)fall+=dt;
        float collapse=Smooth(fall/.54f);
        float impact=1f-Smooth(impactAge/.33f);
        float pressure=brace?Smooth(progress):0f;
        float open=rush?1f-.74f*Smooth(progress*2.6f):
            brace?Smooth(progress*1.38f):.23f*impact+.14f*collapse;

        float run=rush?1f:0f;
        float cycle=Mathf.Lerp(WalkStride,RunStride,run);
        if(stride)
        {
            // Start with a short loaded step. The first planted rear foot
            // cannot reach half a stride behind its rest position.
            if(!moving)phase=rush?0f:fore<0f?.30f:.24f;
            phase=Mathf.Repeat(phase+travel/cycle,1f);
        }
        gait=reset?0f:Mathf.MoveTowards(gait,stride?1f:0f,dt*(stride?14f:7f));
        bool sample=reset || stride || moving || fall>0 || nextGround<=clock;
        if(sample)nextGround=clock+.09f;
        float along=0f,across=0f,y=0f,meanZ=0f;
        for(int i=0;i<4;i++)
        {
            ref Foot foot=ref feet[i];
            AdvanceFoot(i,ref foot,dt,stride,reset,sample,travel,cycle,run,collapse);
            var local=transform.InverseTransformPoint(foot.point);
            y+=local.y;
            meanZ+=local.z;
            along+=(i<2?local.y:-local.y);
            across+=(i%2==1?local.y:-local.y);
            var normal=transform.InverseTransformDirection(foot.normal);
            foot.sole=Quaternion.FromToRotation(Vector3.up,normal);
            foot.target=local+normal*bind[Hip(i)+2].y+Vector3.up*foot.lift;
        }
        moving=stride;
        // Estimate the deck plane, not the height of the airborne paw.
        // A mesh agent can be several centimetres above the actual floor.
        float grade=Mathf.Clamp(along/(2f*(1.24f-.18f*gait)),-.51f,.51f);
        float camber=Mathf.Clamp(across/1.01f,-.36f,.36f);
        float damp=reset?1f:1f-Mathf.Exp(-20f*dt);
        groundHeight=Mathf.Lerp(groundHeight,Mathf.Clamp((y-meanZ*grade)*.25f,-.28f,.28f),damp);
        slope=Mathf.Lerp(slope,-Mathf.Atan(grade)*Mathf.Rad2Deg,damp);
        bank=Mathf.Lerp(bank,Mathf.Atan(camber)*Mathf.Rad2Deg,damp);

        float beat=Mathf.Sin(phase*2f*Mathf.PI);
        float bob=Mathf.Sin(phase*4f*Mathf.PI);
        float lean=dead?0:pressure;
        float roll=(.94f*beat*gait-4.3f*flinch*impactSide)*motion;
        float pitch=.62f*bob*gait*motion+lean*1.5f+impact*3.7f+flinch*.86f;
        float drop=.048f*gait+.076f*lean+.045f*impact+(stunned?.047f:0f);
        float breath=.0032f*Mathf.Sin(clock*3.5f)*(1f-gait);
        float height=(breath+.008f*bob*gait)*motion-drop;
        float surge=-.055f*lean-.020f*flinch-.035f*impact;
        if(rush)
        {
            // Keep the real bumper within the compensated charge envelope.
            pitch=1.55f+.78f*beat*motion;
            height=-.067f+.006f*bob*motion;
            surge=.007f*beat*motion;
        }
        if(dead)
        {
            float side=impactSide>0f?-1f:1f;
            height=Mathf.Lerp(height,-.282f,collapse);
            pitch=Mathf.Lerp(pitch,3.8f,collapse);
            roll=Mathf.Lerp(roll,side*11f,collapse);
            surge=Mathf.Lerp(surge,-.052f,collapse);
        }
        var body=bind[0]+new Vector3(0,groundHeight+height,surge);
        var rotation=Quaternion.Euler(slope+pitch,0,bank+roll);
        if(!rush && !dead)LimitHeight(ref body,rotation);
        joints[0].SetLocalPositionAndRotation(body,rotation);
        Head(open);
        for(int i=0;i<4;i++)
        {
            var f=feet[i];
            float tuck=.41f*lean+.23f*gait+.39f*Mathf.Clamp01(f.lift/.10f)+.72f*collapse;
            Place(i,f.target,f.sole,tuck);
        }
        float threat=rush?1f:brace?.28f+.72f*pressure:0f;
        float pulse=stunned?.82f:Mathf.Max(flinch,owner.IsPulseRevealed?.42f:0f);
        Paint(dead?0f:threat,1f-Smooth(fall/.42f),dead?0f:pulse*(reduced?.52f:1f));
        flinch=Mathf.MoveTowards(flinch,0f,dt*6.3f);
        impactAge+=dt;
        if(fall>=.69f)settled=true;
    }

    // Reach the ground by yielding at the suspension. The links remain
    // rigid and the hinge never has to reverse through a straight knee.
    private void LimitHeight(ref Vector3 body,Quaternion rotation)
    {
        float limit=body.y;
        for(int i=0;i<4;i++)
        {
            int hip=Hip(i);
            var joint=rotation*(bind[hip]-bind[0]);
            var end=feet[i].target;
            var d=end-body-joint;
            float span=SagittalLength(bind[hip+1]-bind[hip])+SagittalLength(bind[hip+2]-bind[hip+1])-.002f;
            float height=Mathf.Sqrt(Mathf.Max(0f,span*span-d.x*d.x-d.z*d.z));
            limit=Mathf.Min(limit,end.y+height-joint.y);
        }
        body.y=Mathf.Max(body.y-.064f,limit);
    }

    private void AdvanceFoot(int index,ref Foot foot,float dt,bool stride,bool reset,bool sample,
        float travel,float cycle,float run,float collapse)
    {
        bool front=index<2;
        var home=bind[Hip(index)+2];
        home.y=0f;
        var world=transform.TransformPoint(home);
        var flow=world-foot.lastRest;
        foot.lastRest=world;
        flow.y=0;
        if(reset)
        {
            foot.point=foot.start=world;
            foot.lift=foot.cycle=0;
            foot.normal=Vector3.up;
            foot.swing=false;
        }
        if(stride)
        {
            float stance=Mathf.Lerp(.5f,.265f,run);
            float time=Mathf.Repeat(phase+Offset(index,run),1f);
            bool swing=time>=stance;
            var rest=world+transform.forward*(front?-.107f:.114f);
            var advance=Vector3.ClampMagnitude(flow*(cycle/travel),cycle);
            if(swing)
            {
                if(!moving || !foot.swing || time<foot.cycle)
                {
                    foot.start=foot.point;
                    // Unload the first diagonal from where it actually
                    // stood instead of jumping to a half-finished swing.
                    foot.takeoff=!moving?Mathf.Max(stance,time-travel/cycle):stance;
                }
                float t=(time-foot.takeoff)/(1f-foot.takeoff);
                var aim=rest+advance*(1f-time+stance*.5f);
                var contact=Vector3.Lerp(foot.start,aim,Smooth(t));
                foot.point.x=contact.x;
                foot.point.z=contact.z;
                float arc=Mathf.Sin(t*Mathf.PI);
                foot.lift=Mathf.Lerp(.092f,.138f,run)*arc*arc;
            }
            else
            {
                if(moving && (foot.swing || time<foot.cycle))
                {
                    var plant=rest+advance*(stance*.5f-time);
                    foot.point.x=plant.x;
                    foot.point.z=plant.z;
                }
                foot.lift=0f;
            }
            foot.swing=swing;
            foot.cycle=time;
        }
        else if(!reset)
        {
            // On stopping, finish the short settling step. Never freeze
            // an airborne shoe because movement stopped during its swing.
            var target=world+transform.right*((index%2==0?-1:1)*.075f*collapse);
            target+=transform.forward*((front?.115f:.074f)*collapse);
            target.y=foot.point.y;
            if(foot.swing || (target-foot.point).sqrMagnitude>.015f || collapse>0)
            {
                foot.point=Vector3.MoveTowards(foot.point,target,dt*2.5f);
                foot.swing=(target-foot.point).sqrMagnitude>.001f;
                sample=true;
            }
            foot.lift=Mathf.MoveTowards(foot.lift,0f,dt*1.65f);
        }
        if(!sample)return;
        var origin=foot.point;
        origin.y=transform.position.y+.83f;
        if(Physics.Raycast(origin,Vector3.down,out var hit,1.68f,
            RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore) &&
            hit.normal.y>.68f && Mathf.Abs(hit.point.y-transform.position.y)<.60f)
        {
            foot.point.y=hit.point.y;
            foot.normal=hit.normal;
        }
        else
        {
            foot.point.y=transform.position.y;
            foot.normal=Vector3.up;
        }
    }

#if UNITY_EDITOR
    internal void AdvanceForTest(float dt,DronePhase skill=DronePhase.Idle,float progress=0f)
    {
        if(owner && !settled && dt>0f)Step(dt,false,skill,progress);
    }
    internal Vector3 ContactForTest(int index)=>feet[index].point;
    internal bool PlantedForTest(int index)=>!feet[index].swing && feet[index].lift<.001f;
#endif
}
