using System;
using UnityEngine;

// All LODs share the handle origin. Anchor the bellows by its rear plane
// while the piston moves. No hierarchy changes or material clones at runtime.
internal sealed class D8Rig
{
    internal const float Pitch=.000264f, Stroke=42*Pitch;
    internal static readonly Vector3 Hub=new Vector3(-74.75f,801.75f,0)*Pitch;
    internal static readonly Vector3 Seal=new Vector3(201,781,0)*Pitch;
    internal static readonly Vector3 Face=new Vector3(475.75f,787.3f,0)*Pitch;
    private readonly struct Joint
    {
        readonly Transform node;
        readonly Vector3 origin,offset,scale,axis;
        readonly Quaternion bind;
        readonly int phase,component;

        internal Joint(Transform root,Transform t)
        {
            node=t;
            bind=t.localRotation;
            scale=t.localScale;
            var basis=t.parent.worldToLocalMatrix*root.localToWorldMatrix;
            phase=t.name switch
            {
                "D8_Anvil"=>0,
                "D8_Boot"=>1,
                "D8_Spool"=>2,
                _=>throw new InvalidOperationException("Unexpected D8 part "+t.name)
            };
            Vector3 local=Quaternion.Inverse(bind)*basis.MultiplyVector(Vector3.right).normalized;
            component=Mathf.Abs(local.x)>.999f?0:Mathf.Abs(local.y)>.999f?1:2;
            if(phase==1 && Mathf.Abs(local[component])<.999f)
                throw new InvalidOperationException("D8 bellows authored off axis");
            axis=basis.MultiplyVector(phase==2?Vector3.forward:Vector3.right).normalized;
            origin=phase==0?t.localPosition:basis.MultiplyPoint3x4(phase==1?Seal:Hub);
            offset=phase==0?basis.MultiplyVector(Vector3.left*Stroke):t.localPosition-origin;
        }

        internal void Set(float recoil,float turns)
        {
            if(phase==0)node.localPosition=origin+recoil*offset;
            else if(phase==1)
            {
                Vector3 stretch=scale;
                float reduction=(42f/90f)*recoil;
                stretch[component]*=1-reduction;
                node.localScale=stretch;
                node.localPosition=origin+offset-axis*(Vector3.Dot(axis,offset)*reduction);
            }
            else
            {
                var q=Quaternion.AngleAxis(turns*120,axis);
                node.SetLocalPositionAndRotation(origin+q*offset,q*bind);
            }
        }
    }

    private static readonly int Display=Shader.PropertyToID("_Impact");
    private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
    private readonly MeshRenderer[] renderers;
    private readonly Joint[] parts=new Joint[6];
    internal Transform Body { get; }
    private Vector4 prior=new Vector4(-1,-1,-1,-1);
    internal float Phase { get; private set; }=-1;
    internal float Charge=>prior.x;
    internal float Recoil=>prior.y;
    internal D8Rig(Transform body)
    {
        Body=body;
        renderers=body.GetComponentsInChildren<MeshRenderer>(true);
        int count=0;
        foreach(var r in renderers)
        {
            if(r.name=="D8_Stock")continue;
            if(count>=parts.Length)throw new InvalidOperationException("Unexpected D8 assembly count");
            parts[count++]=new Joint(body,r.transform);
        }
        if(renderers.Length!=8 || count!=6)throw new InvalidOperationException("D8 LOD or actuator missing");
        Drive(0,0,0,0,false);
    }

    internal void Drive(float phase,float recoil,float charge,float hit,bool reading)
    {
        Vector4 now=new Vector4(Mathf.Clamp01(charge),Mathf.Clamp01(recoil),Mathf.Clamp01(hit),reading?1:0);
        if(phase!=Phase || now.y!=prior.y)
        {
            Phase=phase;
            for(int i=0;i<parts.Length;i++)parts[i].Set(now.y,phase);
        }
        if(now==prior)return;
        prior=now;
        block.SetVector(Display,now);
        for(int i=0;i<renderers.Length;i++)renderers[i].SetPropertyBlock(block);
    }
}
