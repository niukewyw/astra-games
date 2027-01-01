using System;
using UnityEngine;

// This wrapper is shared by the bench and the two arm rigs. No MonoBehaviour,
// personal copies of the finish or colliders live on the imported prop.
internal sealed class T6Rig
{
    public static readonly Vector3 Grip = new Vector3(0,.00630f,-.09702f);
    public const float Pitch=.00042f;
    public const int Capacity=6;
    private static readonly int Guard=Shader.PropertyToID("_Guard");
    private static readonly int Tick=Shader.PropertyToID("_FlowTime");
    private readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
    private readonly MeshRenderer[] parts;
    private readonly Transform[] plates=new Transform[4];
    private readonly Vector3[] rest=new Vector3[4],stroke=new Vector3[4];
    private Vector4 previous=new Vector4(-1,-1,-1,-1);
    private float previousTime=-1;
    public Transform Body { get; }
    public float Extension=>previous.x;
    public int Bars=>(int)previous.y;

    public T6Rig(Transform body)
    {
        Body=body;
        parts=body.GetComponentsInChildren<MeshRenderer>(true);
        if(parts.Length!=7)throw new InvalidOperationException("Wrong T6 renderer count");
        Bind(0,"T6_Port",1,1);
        Bind(1,"T6_Starboard",-1,1);
        Bind(2,"T6_Intake",1,-1);
        Bind(3,"T6_Exhaust",-1,-1);
    }

    private void Bind(int i,string label,int sx,int sy)
    {
        var r=Array.Find(parts,p=>p.name==label);
        if(!r)throw new InvalidOperationException("Missing guide "+label);
        var leaf=plates[i]=r.transform;
        rest[i]=leaf.localPosition;
        Vector3 travel=new Vector3(sx*27.6f,sy*24.9f,0)*Pitch;
        stroke[i]=leaf.parent.InverseTransformVector(Body.TransformVector(travel));
    }

    public void Drive(float extension,int lamps,float impact,float release,float time)
    {
        var state=new Vector4(Mathf.Clamp01(extension),Mathf.Clamp(lamps,0,Capacity),
            Mathf.Clamp01(impact),Mathf.Clamp01(release));
        if(state==previous && Mathf.Approximately(previousTime,time))return;
        if(state.x!=previous.x)
            for(int i=0;i<plates.Length;i++)
                plates[i].localPosition=rest[i]+stroke[i]*state.x;
        previous=state;
        previousTime=time;
        properties.SetVector(Guard,state);
        properties.SetFloat(Tick,time);
        for(int i=0;i<parts.Length;i++)parts[i].SetPropertyBlock(properties);
    }
}
