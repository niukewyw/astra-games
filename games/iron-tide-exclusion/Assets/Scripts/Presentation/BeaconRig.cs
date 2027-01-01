using System;
using UnityEngine;

// The near and field meshes share pivots, lamp addresses and a single
// stroke. A camera cut may select another LOD at any point during a pulse.
internal sealed class BeaconRig
{
    internal const float Pitch=.000092f;
    internal const float MaxAngle=32f, Rise=102f*Pitch, Excursion=7.25f*Pitch;
    internal const float OpenTime=.208f, CloseTime=.153f;
    private static readonly int Reading=Shader.PropertyToID("_Reading");
    private static readonly int Ticker=Shader.PropertyToID("_Ticker");
    private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
    private readonly MeshRenderer[] parts;
    private readonly Joint[] joints;
    private Vector4 last=new Vector4(-1,-1,-1,-1);
    private float lastTime=-1;
    internal readonly Transform Body;
    internal readonly PodMode Mode;
    internal int Capacity=>Mode==PodMode.Arc ? TacticalPod.ArcPulses : TacticalPod.DecoyPulses;
    internal int Lamps=>(int)last.y;
    internal float Extension=>last.x;
    internal float Amplitude=>last.z;
    internal float Power=>last.w;
    internal static bool Supported(PodMode mode)=>mode==PodMode.Arc || mode==PodMode.Decoy;
    internal static string Model(PodMode mode)=>mode switch
    {
        PodMode.Arc=>"A4",
        PodMode.Decoy=>"L5",
        _=>throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private readonly struct Joint
    {
        private readonly Transform node;
        private readonly Vector3 origin,arm,axis,stroke;
        private readonly Quaternion bind;
        private readonly float angle;
        private readonly bool voice;
        internal Joint(Transform body,Transform child)
        {
            node=child;
            bind=child.localRotation;
            var basis=child.parent.worldToLocalMatrix*body.localToWorldMatrix;
            bool port=child.name=="L5_Port";
            bool wing=port || child.name=="L5_Starboard";
            voice=child.name=="L5_Reed";
            if(!wing && !voice && child.name!="A4_Electrode")throw new InvalidOperationException(child.name);
            Vector3 pivot=new Vector3(port?345.25f:-340.75f,-267,0)*Pitch;
            origin=wing?basis.MultiplyPoint3x4(pivot):child.localPosition;
            arm=child.localPosition-origin;
            axis=basis.MultiplyVector(Vector3.forward).normalized;
            angle=wing?(port?-MaxAngle:MaxAngle):0;
            stroke=wing?Vector3.zero:basis.MultiplyVector(voice?Vector3.forward*Excursion:Vector3.up*Rise);
        }

        internal void Set(float travel,float vibration)
        {
            if(angle==0)node.localPosition=origin+stroke*(voice?vibration:travel);
            else
            {
                var q=Quaternion.AngleAxis(travel*angle,axis);
                node.SetLocalPositionAndRotation(origin+q*arm,q*bind);
            }
        }
    }

    internal BeaconRig(Transform body,PodMode mode)
    {
        Body=body;
        Mode=mode;
        string id=Model(mode);
        parts=body.GetComponentsInChildren<MeshRenderer>(true);
        joints=new Joint[mode==PodMode.Arc?2:6];
        int n=0;
        foreach(var part in parts)
        {
            if(!part.name.StartsWith(id+"_",StringComparison.Ordinal))throw new InvalidOperationException(part.name);
            if(part.name=="L5_Case"||part.name=="A4_Case"||part.name=="A4_Glaze")continue;
            if(n==joints.Length)throw new InvalidOperationException("Repeated actuator in "+id);
            joints[n++]=new Joint(body,part.transform);
        }
        if(n!=joints.Length || parts.Length!=(mode==PodMode.Arc?6:8))
            throw new InvalidOperationException("Missing detail level or actuator in "+id);
        Standby();
    }

    internal void Standby()=>Drive(0,Capacity,0,1,0);
    internal void Drive(float travel,int lit,float beat,float power,float time)
    {
        var state=new Vector4(Mathf.Clamp01(travel),Mathf.Clamp(lit,0,Capacity),
            Mathf.Clamp01(beat),Mathf.Clamp01(power));
        if(state==last && time==lastTime)return;
        if(state.x!=last.x || state.z!=last.z)
            for(int i=0;i<joints.Length;i++)joints[i].Set(state.x,state.z);
        last=state;lastTime=time;
        block.SetVector(Reading,state);
        block.SetFloat(Ticker,time);
        for(int i=0;i<parts.Length;i++)parts[i].SetPropertyBlock(block);
    }

    internal void Active(float age,int pulses,bool reduced)
    {
        float remaining=TacticalPod.Lifetime(Mode)-age;
        float travel=Ease(age/OpenTime)*Ease(remaining/CloseTime);
        float phase=age-Mathf.Max(0,pulses-1)*TacticalPod.FieldInterval;
        float beat=pulses==0?0:Impulse(phase);
        int spent=pulses-(phase<.091f && pulses>0?1:0);
        Drive(travel,Capacity-spent,reduced?0:beat,Ease(remaining/.194f),reduced?0:age);
    }

    internal static float Impulse(float phase)
    {
        // A quick compression, rebound and a much smaller trailing response.
        if(phase<=0 || phase>=.368f)return 0f;
        return Ease(phase/.034f)*(1-Ease((phase-.055f)/.166f))
            +.24f*Ease((phase-.153f)/.075f)*(1-Ease((phase-.228f)/.14f));
    }

    internal static float Ease(float u)
    {
        u=Mathf.Clamp01(u);
        return u*u*u*(10f+u*(-15f+6f*u));
    }
}
