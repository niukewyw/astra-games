using System;
using UnityEngine;

/// <summary>Permanent art and traversal anchors of the well. Simulation lives on TideOperation.</summary>
public sealed class TideDeck : MonoBehaviour
{
    public const float Gallery=5.25f;
    [SerializeField] private TideProfile profile;
    [SerializeField] private Transform entry,low,high,car;
    [SerializeField] private Transform[] vents,locks,supplies;
    [SerializeField] private MeshRenderer coreLight,exitLight;
    [SerializeField] private MareDeck.Patrol[] guards;
    [SerializeField] private TidePlantDrive plant;
    public TideProfile Profile=>profile;
    public Transform Entry=>entry;
    public Transform Car=>car;
    public Transform[] Vents=>vents;
    public Transform[] Latches=>locks;
    public Transform[] Supplies=>supplies;
    public MareDeck.Patrol[] Guards=>guards;
    public Transform Ring=>high;
    private MaterialPropertyBlock material;
    private Quaternion lowOrigin,highOrigin;
    private float rotation;
    private float velocity=1f,goal=1f;
    private int lastMask=-1;
#if UNITY_EDITOR
    public void AuthorPlant(Transform wheel,Transform west,Transform east)
        =>plant=new TidePlantDrive(wheel,west,east);

    public void Author(TideProfile settings,Transform spawn,Transform rotorA,Transform rotorB,Transform platform,
        Transform[] jets,Transform[] cabinets,Transform[] kits,MeshRenderer signal,MeshRenderer departure,MareDeck.Patrol[] patrols)
    {
        profile=settings; entry=spawn; low=rotorA; high=rotorB; car=platform;
        vents=jets; locks=cabinets; supplies=kits; coreLight=signal; exitLight=departure; guards=patrols;
        ValidateDeck();
    }
#endif
    public void ValidateDeck()
    {
        static bool Ready(Transform[] anchors,int n)=>anchors!=null && anchors.Length==n && Array.TrueForAll(anchors,x=>x);
        if(!profile || !profile.Valid || !entry || !low || !high || !car || !coreLight || !exitLight ||
           plant==null || !plant.Valid ||
           !Ready(vents,4) || !Ready(locks,2) || !Ready(supplies,2) || guards==null || guards.Length<1)
            throw new InvalidOperationException("Missing installation in the Tidal Well");
    }
    private void Awake()
    {
        ValidateDeck();
        material=new MaterialPropertyBlock();
        WorkshopAnchor.Pin(low);
        WorkshopAnchor.Pin(high);
        lowOrigin=low.rotation;
        highOrigin=high.rotation;
        plant.Bind(transform);
        SetStage(0);
    }
    private void Tint(MeshRenderer slot,Color color)
    {
        slot.GetPropertyBlock(material);
        material.SetColor("_Color",color);
        material.SetColor("_EmissionColor",color*2.15f);
        slot.SetPropertyBlock(material);
    }
    public void SetStage(int mask)
    {
        if(mask==lastMask) return;
        lastMask=mask;
        goal=mask==7?.095f:mask==3?1.57f:1.0f;
        plant.SetStage(mask,GameSettings.Current.reducedMotion);
        Tint(coreLight,mask==7?new Color(.10f,1f,.76f):mask==3?new Color(1f,.38f,.07f):new Color(.16f,.70f,.57f));
        Tint(exitLight,mask==7?new Color(.1f,1f,.7f):new Color(.46f,.095f,.025f));
    }
    private void Update()
    {
        if(Time.deltaTime<=0 || MissionDirector.IsGameOver) return;
        plant.Step(Time.deltaTime,GameSettings.Current.reducedMotion);
        velocity=Mathf.MoveTowards(velocity,goal,Time.deltaTime*.68f);
        rotation+=velocity*Time.deltaTime*(GameSettings.Current.reducedMotion ? .16f : 1f);
        low.rotation=Quaternion.AngleAxis(rotation*profile.lowSpeed,Vector3.up)*lowOrigin;
        high.rotation=Quaternion.AngleAxis(rotation*profile.highSpeed,Vector3.up)*highOrigin;
    }
}
