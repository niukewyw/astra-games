using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Weapon-space pose. The world ray and the sight share a centre even with a separate viewmodel lens.</summary>
public sealed class PrismRig : MonoBehaviour
{
    public const int Layer = 30;
    internal const float ChangeSeconds=.25f;
    internal const float HandoverSeconds=.094f;
    private Vector3 leavingPosition;
    private Quaternion leavingRotation;
    private Vector2 changeFov;
    public Transform LeftForearm { get; private set; }
    public Transform RightForearm { get; private set; }
    public Transform LeftHand { get; private set; }
    public Transform RightHand { get; private set; }
    private WeaponProfile profile;
    private Transform pump, support;
    private PrismInspection inspection;
    private Vector3 magazineSeat;
    private Quaternion magazineLock;
    internal float InspectionGrip { get; private set; }
    internal float InspectionWeight { get; private set; }
    private Vector3 pumpHome, supportHome, sampledWrist;
    private float sampledPhase=-1f;
    private float drawAt = -10f;
    public Transform LeftRail { get; private set; }
    public Transform RightRail { get; private set; }
    private Camera optics, view;
    private Transform reticle, bolt, trigger;
    private Transform capacitorLeft,capacitorRight;
    private Vector3 leftIdle,rightIdle;
    private Renderer halo;
    private MaterialPropertyBlock chargeBlock;
    private float chargeTravel,chargePull,shotImpulse;
    private static readonly int Emission=Shader.PropertyToID("_EmissionColor");
    internal bool Magnetic => halo;
    private PrismActuator animator;
    public PrismWrist Wrist { get; private set; }
    public Transform Magazine { get; private set; }
    private Vector3 boltHome;
    private readonly Mechanism[] pull = new Mechanism[3];
    private readonly struct Mechanism
    {
        private readonly Transform node;
        private readonly Quaternion bind, reference;
        private readonly Vector3 axis;
        private readonly float angle;
        public Mechanism(Transform node,Transform gun,Vector3 axis,float angle)
        {
            this.node = node;
            this.axis = axis;
            this.angle = angle;
            reference = Quaternion.Inverse(gun.rotation)*node.rotation;
            bind = node.localRotation*Quaternion.Inverse(reference);
        }
        public void Seek(float progress) => node.localRotation = bind * Quaternion.AngleAxis(angle*progress,axis)*reference;
    }
    private PrismReadout readout;
    private float kickAt = -100f, movePhase, sprint, bob, aimAmount;
    private Vector2 drag;
    private CharacterController motor;
    private PlayerController carrier;
    private Vector3 restingTip;
    private WeaponCarriage carriage;
    private float pointAmount,pointUntil;
    internal float Fold=>carriage.Compression*(1-Mathf.SmoothStep(0,1,aimAmount))*(1-Mathf.SmoothStep(0,1,pointAmount));
    internal bool PointForShot()
    {
        pointUntil=Time.time+.19f;
        return Magnetic ? M6Handling.CanFire(Fold,sprint) : Fold<.046f;
    }
    internal float Compression=>carriage.Compression;
    internal float HandLift=>carriage.Lift;
    private WeaponSystem weapon;
    private float rootRoll;
    public Transform Muzzle { get; private set; }
    public Transform Breech { get; private set; }
    public Camera Optics => optics;
    public float AimAmount => aimAmount;
    public int AmmoDisplay => readout.Value;
    public bool SightAligned
    {
        get
        {
            var s = optics.WorldToViewportPoint(reticle.position);
            return s.z > 0f && Mathf.Abs(s.x-.5f)<.0015f && Mathf.Abs(s.y-.5f)<.0015f;
        }
    }

    public void Attach(WeaponSystem system, PlayerController player,WeaponProfile data, Camera sharedOptics)
    {
        weapon = system;
        profile = data;
        motor = player.GetComponent<CharacterController>();
        carrier = player;
        view = player.PlayerCamera;
        var nodes=BindMechanism();
        restingTip=profile.hipPosition+transform.InverseTransformPoint(Muzzle.position);
        readout = new GameObject("LiveMagazineDisplay").AddComponent<PrismReadout>();
        readout.transform.SetParent(transform,false);
        readout.Bind(transform,nodes["Display"],nodes["DisplayRight"],nodes["DisplayTop"]);
        readout.SetCount(profile.capacity,profile.capacity);
        foreach (Transform bone in transform.GetComponentsInChildren<Transform>(true)) bone.gameObject.layer = Layer;

        optics = sharedOptics;
        transform.localPosition = profile.hipPosition;
        reticle.gameObject.SetActive(false);
    }

    private Dictionary<string,Transform> BindMechanism()
    {
        var visual = Instantiate(profile.viewModel,transform,false);
        visual.name = profile.Heavy ? "CalderaVisual" : "PrismCarbineVisual";
        var nodes = new Dictionary<string,Transform>(80);
        foreach(var t in visual.GetComponentsInChildren<Transform>(true)) nodes[t.name] = t;
        if(nodes.TryGetValue("ChargeHalo_Mesh",out var coil))
        {
            halo=coil.GetComponent<Renderer>();
            chargeBlock=new MaterialPropertyBlock();
            capacitorLeft=nodes["CapacitorL"];
            capacitorRight=nodes["CapacitorR"];
            leftIdle=capacitorLeft.localPosition;
            rightIdle=capacitorRight.localPosition;
            SetCharge(0);
        }
        Muzzle = nodes["Muzzle"];
        Breech = nodes["Breech"];
        LeftForearm=nodes["L_Forearm"];
        LeftHand=nodes["L_Hand"];
        RightForearm=nodes["R_Forearm"];
        RightHand=nodes["R_Hand"];
        support = nodes["SupportHand"];
        supportHome = support.localPosition;
        if (profile.Heavy)
        {
            LeftRail = nodes["MuzzleLeft"];
            RightRail = nodes["MuzzleRight"];
            pump = nodes["Pump"];
            pumpHome = pump.localPosition;
        }
        reticle = nodes["Reticle"];
        bolt = nodes["Bolt"];
        trigger = nodes["Trigger"];
        Magazine = nodes["Magazine"];
        magazineSeat=Magazine.localPosition;
        magazineLock=Magazine.localRotation;
        animator = visual.GetComponent<PrismActuator>();
        Wrist=PrismWrist.Mount(transform,nodes["L_Forearm"],nodes["L_Hand"],
            visual.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterial);
        boltHome = bolt.localPosition;
        pull[0] = new Mechanism(trigger,transform,Vector3.right,14f);
        pull[1] = new Mechanism(nodes["R_Index2"],transform,Vector3.up,-6.4f);
        pull[2] = new Mechanism(nodes["R_Index3"],transform,Vector3.up,-3f);
        return nodes;
    }

    // The reload clip gives an absolute wrist position. Keep that sample separate
    // from the pump offset so a paused or repeated phase cannot accumulate motion.
    private void SampleMechanism(float elapsed,float phase,bool empty,bool force=false)
    {
        animator.Sample(phase,force);
        float pullBack=Ramp(.74f,.81f,phase);
        float release=1f-Ramp(.81f,.87f,phase);
        float cycle=Mathf.Sin(Mathf.PI*Mathf.Clamp01(elapsed/.087f));
        // An empty chamber catches at the rear stop until the new feed seats.
        float held=empty ? Ramp(0f,.0435f,elapsed)*release : 0f;
        float boltTravel=Mathf.Max(.036f*Mathf.Max(cycle,held),.042f*pullBack*release);
        bolt.localPosition=boltHome+LocalOffset(bolt,transform,Vector3.back*boltTravel);
        float travel=Ramp(0,.02f,elapsed)*(1f-Ramp(.05f,.106f,elapsed));
        travel=Mathf.Max(travel,chargePull);
        for(int i=0;i<pull.Length;i++) pull[i].Seek(travel);
        if (pump)
        {
            if (phase<=0f) sampledWrist=supportHome;
            else if (force || phase!=sampledPhase) sampledWrist=support.localPosition;
            // The off hand departs the fore-end after the initial release beat.
            // Blend the physical pump stroke out while that beat is playing.
            float stroke=Ramp(.15f,.27f,elapsed)*(1f-Ramp(.27f,.46f,elapsed));
            float carry=1f-Ramp(0f,.078f,phase);
            var delta=Vector3.back*(.044f*stroke*carry);
            pump.localPosition=pumpHome+LocalOffset(pump,transform,delta);
            support.localPosition=sampledWrist+LocalOffset(support,transform,delta);
            sampledPhase=phase;
        }
    }

#if UNITY_EDITOR
    public void OpenForProbe(WeaponProfile data)
    {
        profile=data;
        BindMechanism();
        animator.OpenForProbe();
        SampleMechanism(100f,0f,false,true);
    }
    public void SeekForProbe(float elapsed,float phase,bool empty=false)
        => SampleMechanism(elapsed,phase,empty);
    internal void ChargeForProbe(float value) => SetCharge(Mathf.Clamp01(value));
    public void EquipForProbe(bool empty=false) => SampleMechanism(100f,0f,empty,true);
    public void CloseForProbe() => animator.CloseForProbe();
#endif

    public void Prepare(int rounds, bool raise)
    {
        gameObject.SetActive(true);
        inspection=default;
        InspectionWeight=InspectionGrip=chargePull=0f;
        if(halo && chargeTravel>0f)SetCharge(0f);
        SampleMechanism(100f,0f,rounds==0,true);
        UpdateWrist();
        aimAmount = 0;
        reticle.gameObject.SetActive(false);
        readout.SetCount(rounds,profile.capacity);
        kickAt = -100f;
        drawAt = raise ? Time.time : -10f;
        sprint = bob = movePhase = rootRoll = 0;
        drag = Vector2.zero;
        carriage=default;
        pointAmount=0;
        pointUntil=-1;
        transform.localPosition = profile.hipPosition;
        transform.localRotation = Quaternion.identity;
        if(!raise) SetLens(new Vector2(PlayerController.BaseFov,78f));
    }

    internal void BeginWithdrawal(Vector2 lens)
    {
        // Freeze the exact sampled grip, including a partially removed magazine
        // or a spent chamber. Only the parent moves until the closing frame.
        leavingPosition=transform.localPosition;
        leavingRotation=transform.localRotation;
        changeFov=lens;
    }

    internal void ReceiveGrip(float start,Vector2 lens)
    {
        drawAt=start;
        changeFov=lens;
        ApplyTransfer(false,Time.time-drawAt);
    }

    private void SetLens(Vector2 lens)
    {
        view.fieldOfView=lens.x;
        optics.fieldOfView=lens.y;
    }

    private static Vector2 ChangeLens(Vector2 from,float age)
    {
        return Vector2.Lerp(from,new Vector2(PlayerController.BaseFov,78f),Ramp(0,.168f,age));
    }

    private static Pose GripPose(Pose from,bool heavy,bool lowering,float age,float motion)
    {
        // Carry through the bottom edge with nonzero speed. Braking before the
        // handover produces a visibly empty frame even on a smooth timeline.
        float p=lowering ? Mathf.Clamp01(age/HandoverSeconds)
            : 1f-Mathf.InverseLerp(HandoverSeconds,ChangeSeconds,age);
        float drop=lowering ? p*p*(2f-p) : p*p;
        float arc=4f*drop*(1f-drop)*motion;
        float catching=lowering ? 0f : (1f-Ramp(.61f,.98f,1f-p))*Ramp(.33f,.7f,1f-p)*motion;
        Vector3 low=new Vector3(heavy?.207f:.237f,heavy?-.411f:-.390f,heavy?.218f:.195f);
        var roll=Quaternion.Euler(heavy?39f:42f,(heavy?11f:18f)*motion,(heavy?15f:21f)*motion);
        var position=Vector3.Lerp(from.position,low,drop)
            +new Vector3(lowering?.015f:-.026f,.004f,-.023f)*arc
            +new Vector3(0,.009f,.005f)*catching;
        var rotation=Quaternion.Slerp(from.rotation,roll,drop)
            *Quaternion.Euler(-1.2f*catching,arc*(lowering?4f:-6f),arc*(lowering?4f:-3f));
        return new Pose(position,rotation);
    }

    private void ApplyTransfer(bool lowering,float age)
    {
        var start=lowering ? new Pose(leavingPosition,leavingRotation)
            : new Pose(transform.localPosition,transform.localRotation);
        var pose=GripPose(start,profile.Heavy,lowering,age,GameSettings.Current.reducedMotion?.28f:1f);
        transform.SetLocalPositionAndRotation(pose.position,pose.rotation);
        SetLens(ChangeLens(changeFov,age));
    }

#if UNITY_EDITOR
    public static Pose TransferForProbe(Pose from,bool heavy,bool lowering,float age,float motion)
        => GripPose(from,heavy,lowering,age,motion);
    public static Vector2 LensForProbe(Vector2 from,float age) => ChangeLens(from,age);
    public static float HandoverForProbe => HandoverSeconds;
#endif

    private void UpdateWrist()
    {
        Wrist.Set(weapon.PulseVisualAge,weapon.DeviceVisualAge,weapon.PulseCooldownRemaining*(8f/weapon.PulsePeriod),
            GameSettings.Current.reducedMotion);
    }

    public void Shot()=>Shot(profile.recoil);

    internal void Shot(float impulse)
    {
        shotImpulse=impulse;
        kickAt = Time.time;
        if(InspectionWeight>0)
        {
            // The effects system reads the sockets in the same shot frame.
            transform.SetLocalPositionAndRotation(profile.hipPosition,Quaternion.identity);
        }
        rootRoll = (weapon.MagazineAmmo % 2 == 0 ? 1f : -1f) * .58f;
        readout.SetCount(weapon.MagazineAmmo,profile.capacity);
    }

    private static Vector3 LocalOffset(Transform bone, Transform gun, Vector3 displacement) =>
        bone.parent.InverseTransformVector(gun.TransformVector(displacement));

    private void SetCharge(float power)
    {
        if(!halo)return;
        chargeTravel=power;
        var travel=Vector3.forward*(.032f*Mathf.SmoothStep(0,1,power));
        capacitorLeft.localPosition=leftIdle+LocalOffset(capacitorLeft,transform,travel);
        capacitorRight.localPosition=rightIdle+LocalOffset(capacitorRight,transform,travel);
        halo.GetPropertyBlock(chargeBlock);
        chargeBlock.SetColor(Emission,Color.Lerp(Color.white*1.4f,new Color(.63f,1f,1f)*5.6f,power));
        halo.SetPropertyBlock(chargeBlock);
    }

    private static float Ramp(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

    private void LateUpdate()
    {
        if (!weapon || ProductMenuController.IsPaused || MissionDirector.IsGameOver || Time.deltaTime<=0f) return;
        weapon.Gestures?.Restore();
        if (weapon.LoweringWeapon)
        {
            if(halo && chargeTravel>0)SetCharge(Mathf.Max(0,chargeTravel-Time.deltaTime*9f));
            ApplyTransfer(true,weapon.ChangeAge);
            if(weapon.ChangeAge>.014f && reticle.gameObject.activeSelf) reticle.gameObject.SetActive(false);
            UpdateWrist();
            return;
        }
        float dt = Time.deltaTime;
        float elapsed = Time.time - kickAt;
        float punch = (1f-Ramp(.008f,profile.Heavy?.34f:.145f,elapsed))*Mathf.Exp(-elapsed*(profile.Heavy?6f:10f))*shotImpulse;
        float r = weapon.ReloadProgress;
        float loading = Ramp(0,.23f,r)*(1-Ramp(.78f,1,r));
        aimAmount = Mathf.MoveTowards(aimAmount,weapon.Aiming ? 1f : 0f,dt*6.8f);
        float sight = Mathf.SmoothStep(0,1,aimAmount);
        float ready = (1f-loading)*(1f-sight);
        var velocity = carrier.TravelVelocity;
        var eye=view.transform;
        float clearance=WeaponCarriage.Clearance(eye.position,eye.rotation,restingTip);
        carriage.Advance(clearance,velocity.y,Vector3.Dot(velocity,carrier.transform.right),motor.isGrounded,dt);
        velocity.y = 0f;
        float speed = velocity.magnitude;
        bob = Mathf.Lerp(bob,motor.isGrounded?Mathf.Clamp01(speed/5.2f):0f,1-Mathf.Exp(-12f*dt));
        movePhase += dt * Mathf.PI/(carrier.IsCrouched?.64f:carrier.IsSprinting?.32f:.46f);
        bool lifting=Time.time<pointUntil || carrier.Frame.Has(OperatorAction.Fire);
        bool railLift=Magnetic && lifting;
        sprint=railLift?M6Handling.Raise(sprint,0f,dt):
            Mathf.MoveTowards(sprint,speed>6 && elapsed>.2f ? ready : 0,dt*6f);
        float lean = Mathf.Cos(movePhase);
        // Use the same filtered input as the camera. Scale to angular velocity
        // so the same turn feels consistent at 60 and 120 Hz.
        Vector2 look=carrier.Frame.LookDegrees/Mathf.Max(.1f,dt*228f);
        drag = Vector2.Lerp(drag,Vector2.ClampMagnitude(look,3f),1f-Mathf.Exp(-16f*dt));
        float breathing = Mathf.Sin(Time.time*2.4f);
        var sway = new Vector3(bob*lean*.012f - drag.x*.0028f,breathing*.0018f + bob*Mathf.Sin(2*movePhase)*.008f - drag.y*.0023f,0);
        float drawAge=Time.time-drawAt;
        float motion = GameSettings.Current.reducedMotion ? .28f : 1f;
        pointAmount=railLift?M6Handling.Raise(pointAmount,1f,dt):
            Mathf.MoveTowards(pointAmount,lifting?1f:0f,dt*(lifting?12.5f:5.9f));
        float carry=ready*(1f-sprint)*(1f-Mathf.SmoothStep(0f,1f,pointAmount));
        carriage.Offset(carry,motion,carrier.LeanAmount,out var tucked,out var cant);
        transform.localPosition = Vector3.Lerp(profile.hipPosition,profile.aimPosition,sight) + sway*ready*motion + tucked
            + profile.reloadOffset*loading + new Vector3(-.025f,-.036f,.026f)*sprint
            + new Vector3(0,.003f,-.037f)*punch*Mathf.Lerp(1,.41f,sight);
        transform.localRotation = Quaternion.Euler(
            cant.x+(drag.y*.45f+bob*lean*.62f)*ready*motion - punch*Mathf.Lerp(3.2f,.74f,sight) + loading*profile.reloadEuler.x + sprint*9f,
            cant.y+drag.x*-.51f*ready*motion + loading*profile.reloadEuler.y - sprint*17f,
            cant.z+loading*profile.reloadEuler.z + rootRoll*punch + bob*lean*ready*1.15f*motion + sprint*11f);
        var service=inspection.Advance(weapon.Inspecting,profile.Heavy,weapon.InspectProgress,
            GameSettings.Current.reducedMotion,dt,elapsed<.11f,weapon.Reloading,weapon.Aiming,r);
        service.Apply(transform);
        if(drawAge<ChangeSeconds) ApplyTransfer(false,drawAge);
        else SetLens(new Vector2(Mathf.Lerp(PlayerController.BaseFov,PlayerController.BaseFov*.67f,sight),
            Mathf.Lerp(78f,53f,sight)));
        if (reticle.gameObject.activeSelf != (sight>.96f)) reticle.gameObject.SetActive(sight>.96f);
        float stored=halo?weapon.CoilPower:0f;
        if(halo)chargePull=M6Handling.Trigger(chargePull,stored,dt,elapsed);
        SampleGrip(elapsed,r,weapon.MagazineAmmo==0,service);
        if(halo)
        {
            float value=stored>0f?stored:Mathf.Max(0,chargeTravel-dt*9f);
            if(value!=chargeTravel)SetCharge(value);
        }
        weapon.Gestures?.Animate(this,weapon.CurrentSlot);
        UpdateWrist();
        readout.SetCount(weapon.MagazineAmmo,profile.capacity);
    }

    internal void SampleGrip(float elapsed,float phase,bool empty,PrismInspection.Frame service)
    {
        InspectionWeight=service.Weight;
        InspectionGrip=service.Grip;
        SampleMechanism(elapsed,Mathf.Max(phase,service.Grip),empty);
        if(service.Grip>0f && service.Grip>=phase)
            Magazine.SetLocalPositionAndRotation(magazineSeat,magazineLock);
        if(service.EaseIndex>0f && elapsed>.11f && chargePull==0f)
        {
            pull[1].Seek(-.72f*service.EaseIndex);
            pull[2].Seek(-.89f*service.EaseIndex);
        }
    }
}

// Both the wall fold (70.3°) and the sprint cant (17°) move the muzzle
// sideways. Let a released rail shot finish pointing without resuming sprint.
internal static class M6Handling
{
    internal static bool CanFire(float fold,float sprint)=>fold+.25f*sprint<.046f;
    internal static float Raise(float value,float target,float dt)=>Mathf.MoveTowards(value,target,dt*16f);

    // Use the authored trigger and index pivots throughout the windup. The
    // last fraction remains available for the normal break and release.
    internal static float Trigger(float value,float power,float dt,float sinceShot)=>
        sinceShot<.02f?1f:Mathf.MoveTowards(value,power>0f?Mathf.Lerp(.65f,.91f,power):0f,dt*16f);
}
