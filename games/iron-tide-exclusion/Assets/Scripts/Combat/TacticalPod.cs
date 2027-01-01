using UnityEngine;

// The projectile is a swept volume, not a rigid body attached to the hand.
// Its fuse and its pulses both use game time, including on a headless player.
[DefaultExecutionOrder(-45)]
public sealed class TacticalPod : MonoBehaviour
{
    internal const float Fuse=PodFlight.Steps/(float)PodFlight.Rate, FieldInterval=.82f;
    internal const int ArcPulses=4, DecoyPulses=5;
    internal const float EndTail=.48f;
    internal static int Limit(PodMode mode)=>mode switch
    {
        PodMode.Arc=>ArcPulses,
        PodMode.Decoy=>DecoyPulses,
        PodMode.Pulse=>1,
        _=>throw new System.ArgumentOutOfRangeException(nameof(mode))
    };
    internal static float Lifetime(PodMode mode)=>(Limit(mode)-1)*FieldInterval+EndTail;
    public PodMode Mode { get; private set; }
    public bool EmittingDecoy { get; private set; }
    public bool Deployed=>flight.Deployed;
    public int Pulses { get; private set; }
    public int Bounces=>flight.Bounces;
    private TacticalKit kit;
    private PodFlight flight;
    private float age;
    private int released;
    private GameObject shell;
    private BeaconRig rig;
    private TacticalSignals.Wave wave;
    private Quaternion launchPose,contactPose,landPose;
    private Vector3 previous,seat;
    private float spinTime;
#if UNITY_EDITOR || TIDE_QA
    internal PodFlight Flight=>flight;
    internal BeaconRig Model=>rig;
    internal Transform Shell=>shell?shell.transform:null;
    internal float FieldAge=>Deployed?Mathf.Max(0f,age-flight.Elapsed):0f;
#endif

    internal static TacticalPod Launch(TacticalKit source,PodFlight state,Quaternion orientation)
    {
        var obj=new GameObject("Tactical pod "+state.Mode);
        obj.transform.position=state.Launch;
        var pod=obj.AddComponent<TacticalPod>();
        pod.kit=source;
        pod.Mode=state.Mode;
        pod.flight=state;
        pod.previous=state.Launch;
        pod.released=Time.frameCount;
        pod.launchPose=orientation;
        pod.shell=TacticalSignals.Spawn(obj.transform,state.Mode,out pod.rig);
        if(pod.shell)pod.shell.transform.rotation=orientation;
        return pod;
    }

    private void Update()
    {
        if(!kit || MissionDirector.IsGameOver) { Destroy(gameObject); return; }
        if(ProductMenuController.IsPaused || Time.deltaTime<=0f || released==Time.frameCount)return;
        age+=Time.deltaTime;
        if(!Deployed)
        {
            // A moving solid can enclose the centre between frames. A
            // sweep from inside it could otherwise escape on the far side.
            if(!flight.Resting && TacticalImpact.Embedded(flight.Position))flight.Enclosed();
            int ticks=Mathf.FloorToInt(age*PodFlight.Rate+.0001f);
            while(!Deployed && flight.Ticks<ticks)
            {
                int before=Bounces;
                previous=flight.Position;
                if(!flight.Resting)spinTime+=PodFlight.StepTime;
                flight.Step();
                transform.position=flight.Position;
                if(Bounces!=before && Bounces<=3)
                {
                    var hit=flight.LastHit;
                    TacticalSignals.Contact(hit.point,hit.normal,false,3);
                    NoiseSystem.Emit(hit.point,5f,.34f,gameObject);
                }
            }
            if(shell)
            {
                // Only interpolate the visible shell. Physics, noise and
                // damage always use the fixed-step centre.
                float t=Mathf.Clamp01((age-flight.Elapsed)*PodFlight.Rate);
                var point=Deployed ? flight.Position : Vector3.Lerp(previous,flight.Position,t);
                float turn=spinTime+(flight.Resting || Deployed?0:t*PodFlight.StepTime);
                shell.transform.SetPositionAndRotation(point,launchPose*Quaternion.Euler(turn*410f,0f,turn*128f));
            }
            if(!Deployed)return;
            Deploy();
        }
        float deployAge=Mathf.Max(0f,age-flight.Elapsed);
        int limit=Limit(Mode);
        while(Pulses<limit && deployAge>=Pulses*FieldInterval)
        {
            ++Pulses;
            Emit();
        }
        if(rig!=null)
        {
            float align=BeaconRig.Ease(deployAge/.094f);
            float settle=BeaconRig.Ease((deployAge-.067f)/.091f);
            shell.transform.SetPositionAndRotation(Vector3.Lerp(flight.Position,seat,settle),
                Quaternion.Slerp(contactPose,landPose,align));
            rig.Active(deployAge,Pulses,GameSettings.Current.reducedMotion);
        }
        wave?.Refresh(deployAge-(Pulses-1)*FieldInterval);
        if(Pulses==limit && deployAge>=Lifetime(Mode))Destroy(gameObject);
    }

    internal static Quaternion Facing(Vector3 normal,Vector3 toward)
    {
        var face=Vector3.ProjectOnPlane(toward,normal);
        if(face.sqrMagnitude<.0001f)
            face=Vector3.ProjectOnPlane(Mathf.Abs(normal.y)<.8f?Vector3.up:Vector3.forward,normal);
        return Quaternion.LookRotation(face.normalized,normal);
    }

    private void Deploy()
    {
        if(Mode!=PodMode.Pulse && BathyalWinch.Instance)BathyalWinch.Instance.Track(this);
        if(shell && Mode==PodMode.Pulse)shell.SetActive(false);
        if(rig!=null)
        {
            contactPose=shell.transform.rotation;
            landPose=Facing(flight.Normal,flight.Launch-flight.Position);
            seat=flight.Position;
            var hit=flight.LastHit;
            // Slide the feet down the remaining clearance of the sweep
            // sphere after levelling. A fuse opening in air has no floor.
            if(hit.collider)
            {
                float foot=Mode==PodMode.Arc?.056396f:.0550068f;
                seat=hit.point+flight.Normal*(foot+.0008f);
            }
        }
        wave=TacticalSignals.Wave.Create(transform,flight.Normal,Mode);
    }

    private void OnDestroy()
    {
        if(BathyalWinch.Instance)BathyalWinch.Instance.Forget(this);
    }

    private void Emit()
    {
        var source=transform.position;
        if(TacticalImpact.Embedded(source))return;
        AudioFeedback.Instance?.KitEmit(source,Mode,Pulses);
        switch(Mode)
        {
            case PodMode.Pulse:
                NoiseSystem.Emit(source,30f,1f,gameObject);
                TacticalImpact.Resolve(kit,source,false);
                CombatEffects.Instance?.Rupture(source,true);
                var lastSurface=flight.LastHit;
                if(lastSurface.collider && (lastSurface.point-source).sqrMagnitude<.25f)
                    TacticalSignals.Mark(lastSurface,-lastSurface.normal,true,kit.Thrown);
                break;
            case PodMode.Arc:
                NoiseSystem.Emit(source,10f,.72f,gameObject);
                TacticalImpact.Resolve(kit,source,true);
                break;
            case PodMode.Decoy:
                // A guard can hear this object or miss it. There is no
                // encounter-wide announcement or reveal of a player position.
                EmittingDecoy=true;
                try { NoiseSystem.Emit(source,19f,.84f,gameObject); }
                finally { EmittingDecoy=false; }
                kit.Lure();
                break;
        }
    }
}
