using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class SignalReceiver : MonoBehaviour
{
    [SerializeField] private int side;
    [SerializeField] private Transform hand;
    [SerializeField] private MeshRenderer pilot;
    private Quaternion zero;
    private MaterialPropertyBlock block;
    private static readonly int Tint=Shader.PropertyToID("_Color");
    private static readonly int Light=Shader.PropertyToID("_EmissionColor");
    public int Side=>side;
    public Vector3 Face=>pilot.transform.position+transform.forward*.032f;
    public Vector3 Normal=>transform.forward;
    public bool Engaged {get;private set;}
    public bool Calibrated {get;private set;}
    public float Sample {get;private set;}
    public string Location=>side==SignalLink.West ? "西廊" : "东廊";
    private float nextTick;

#if UNITY_EDITOR
    public void Author(int flag,Transform needle,MeshRenderer pickup)
    {
        side=flag;
        hand=needle;
        pilot=pickup;
    }
#endif

    internal void Bind(int mask,bool available)
    {
        if(!pilot || !hand || (side!=SignalLink.West && side!=SignalLink.East))
            throw new InvalidOperationException("Invalid receiving head "+name);
        if(block==null)
        {
            block=new MaterialPropertyBlock();
            WorkshopAnchor.Pin(hand);
            zero=hand.localRotation;
        }
        Calibrated=(mask&side)!=0;
        Engaged=available && !Calibrated;
        Sample=Calibrated?1f:0f;
        Apply(0);
        enabled=Engaged;
    }
    internal bool Matches(Transform view)
    {
        var p=Face;
        return Engaged && SignalLink.InBeam(view.position,view.forward,p,Normal) &&
            !Physics.Linecast(view.position,p,RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore);
    }
    internal void Read(float value)
    {
        Sample=Mathf.Clamp01(value);
        Apply(Time.time);
    }
    private void Update()
    {
        if(Time.deltaTime<=0 || MissionDirector.IsGameOver || Sample>0 || Time.time<nextTick)return;
        nextTick=Time.time+.05f;
        Apply(Time.time);
    }
    private void Apply(float t)
    {
        // The dial is driven about its forward world axis. The FBX parent supplies a Z-up conversion.
        float cycle=Mathf.Repeat(t+(side==SignalLink.West?0:.41f),1.6f);
        float pulse=Engaged && !GameSettings.Current.reducedMotion ?
            Mathf.SmoothStep(0,1,Mathf.Clamp01(1f-Mathf.Abs(cycle-.49f)*2.3f)):0f;
        float fraction=Sample+(1f-Sample)*pulse*.071f;
        hand.localRotation=Quaternion.AngleAxis(Mathf.Lerp(120f,-111f,fraction),
            hand.parent.InverseTransformDirection(Normal))*zero;
        var color=Calibrated?new Color(.1f,.97f,.61f):
            Engaged?Color.Lerp(new Color(.68f,.24f,1f),new Color(.32f,.97f,1f),Sample):
            new Color(.19f,.12f,.26f);
        pilot.GetPropertyBlock(block);
        block.SetColor(Tint,color*.75f);
        block.SetColor(Light,color*(Engaged ? 1.18f+.68f*pulse : Calibrated?1.3f:.14f));
        pilot.SetPropertyBlock(block);
    }
}
