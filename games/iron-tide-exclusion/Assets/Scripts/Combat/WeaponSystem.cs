using System;
using UnityEngine;

public sealed class WeaponSystem : MonoBehaviour
{
    private sealed class Slot
    {
        public WeaponProfile Spec;
        public int Rounds, Reserve;
        public float ReadyAt;
        public PrismRig View;
    }
    private Slot[] arsenal = Array.Empty<Slot>();
    private Slot Active => arsenal[CurrentSlot];
    public int CurrentSlot { get; private set; }
    public int SlotCount => arsenal.Length;
    public bool IsMagnetic => CurrentSlot==2;
    public bool Charging => IsMagnetic && charge.Charging;
    public float ChargeProgress => Charging ? charge.Progress : 0f;
    internal float CoilPower=>IsMagnetic?charge.StoredPower:0f;
    private M6Charge charge;
    public WeaponProfile Profile => Active.Spec;
    public int MagazineSize => Active.Spec.capacity;
    public int MagazineAmmo => Active.Rounds;
    public int ReserveAmmo => Active.Reserve;
    public float PulsePeriod=>8f;
    public float PulseCooldownRemaining => Mathf.Max(0f,pulseReadyAt-Time.time);
    public int Shots { get; private set; }
    public int Hits { get; private set; }
    public int PulseCount { get; private set; }
    // All grips share event times, including a switch during the release.
    private float pulseVisualAt=-10f, deviceVisualAt=-10f;
    internal float PulseVisualAge => Time.time-pulseVisualAt;
    internal float DeviceVisualAge => Time.time-deviceVisualAt;
    internal bool DeviceBusy=>queuedShot || charge.Pending || Drawing || Reloading || Inspecting || Charging ||
        Time.time-LastFireTime<.16f || DeviceVisualAge<.34f || PulseVisualAge<.36f;
    internal void NotifyDeviceUse()
    {
        inspectionActive=false;
        deviceVisualAt=Time.time;
    }
    public float LastHitTime { get; private set; } = -10f;
    public float LastKillTime { get; private set; } = -10f;
    public float LastFireTime { get; private set; } = -10f;
    public PrismRig Rig => Active.View;
    internal PrismRig ViewAt(int slot) => arsenal[slot].View;
    internal WeaponProfile ProfileAt(int slot) => arsenal[slot].Spec;
    internal OperatorGesture Gestures { get; private set; }
    // The inventory switches on the input frame. The retiring grip remains
    // visible until both hands have carried the old weapon below the frame.
    public PrismRig PresentedRig => retiring ? retiring : Rig;
    public int PresentedSlot => retiring ? retiringSlot : CurrentSlot;
    private int retiringSlot;
    public WeaponProfile PresentedProfile => arsenal[PresentedSlot].Spec;
    public bool LoweringWeapon => retiring;
    private PrismRig retiring;
    private float changeAt;
    private Vector2 changeFov;
    internal float ChangeAge => Time.time-changeAt;
    public bool Aiming { get; private set; }
    public bool Reloading { get; private set; }
    public float ReloadProgress => Reloading ? Mathf.Clamp01(1f - (reloadEndAt-Time.time)/Profile.reloadSeconds) : 0f;
    public bool Drawing => Time.time < drawUntil;
    private bool inspectionActive;
    private float inspectionStarted, inspectionHealth;
    public int InspectionCount { get; private set; }
    public float InspectionSeconds => Profile.Heavy ? 1.66f : 1.42f;
    public bool Inspecting => inspectionActive && owner && owner.enabled && owner.CurrentHealth>=inspectionHealth &&
        !MissionDirector.IsGameOver && Time.time-inspectionStarted<InspectionSeconds;
    public float InspectProgress => Inspecting ? Mathf.Clamp01((Time.time-inspectionStarted)/InspectionSeconds) : 0f;

    private void InspectionInput(OperatorInput frame)
    {
        bool pressed=frame.Has(OperatorAction.Inspect);
        bool blocked=Drawing || Reloading || Aiming || queuedShot || charge.Pending || Charging || owner.IsSprinting ||
            frame.Has(OperatorAction.Fire|OperatorAction.Aim|OperatorAction.Reload|OperatorAction.ChangeWeapon|
                OperatorAction.Pulse|OperatorAction.Interact|OperatorAction.Sprint|OperatorAction.Jump);
        if(inspectionActive)
        {
            if(!Inspecting || blocked || pressed) inspectionActive=false;
            return;
        }
        if(!pressed || blocked || !owner.Grounded || Rig.AimAmount>.04f || Time.time-LastFireTime<(Profile.Heavy?.48f:.18f) ||
            DeviceVisualAge<.35f || PulseVisualAge<.6f) return;
        inspectionStarted=Time.time;
        inspectionHealth=owner.CurrentHealth;
        inspectionActive=true;
        InspectionCount++;
    }
    public int RoundsIn(int slot) => arsenal[slot].Rounds;
    public int ReserveIn(int slot) => arsenal[slot].Reserve;
    private PlayerController owner;
    private Camera world;
    private float pulseReadyAt, reloadEndAt, drawUntil;
    private int mechanism;
    private CombatEffects fx;
    private ImpactScars scarring;
    private bool queuedShot;

    public void Initialize(PlayerController player, Camera playerCamera)
    {
        owner = player;
        world = playerCamera;
        var optics = new GameObject("ViewmodelCamera").AddComponent<Camera>();
        optics.transform.SetParent(world.transform,false);
        optics.CopyFrom(world);
        optics.fieldOfView = 78f;
        optics.clearFlags = CameraClearFlags.Depth;
        optics.cullingMask = 1 << PrismRig.Layer;
        optics.depth = world.depth + 1f;
        optics.nearClipPlane = .012f;
        optics.farClipPlane = 5f;
        optics.useOcclusionCulling = false;
        world.cullingMask &= ~(1 << PrismRig.Layer);
        string[] names = { "PrismV2","Caldera","Magnet" };
        var magnetic=Resources.Load<WeaponProfile>("Station/MagnetSpec");
        arsenal=new Slot[magnetic ? names.Length : names.Length-1];
        for (int i = 0; i < arsenal.Length; i++)
        {
            var spec = i==2?magnetic:Resources.Load<WeaponProfile>("Station/"+names[i]+"Spec");
            if (spec == null || !spec.IsValid) throw new InvalidOperationException("Missing weapon specification " + names[i]);
            var item = new GameObject(names[i]+" Rig").AddComponent<PrismRig>();
            item.transform.SetParent(transform,false);
            var slot = new Slot { Spec=spec, Rounds=spec.capacity, Reserve=spec.startingReserve, View=item };
            arsenal[i] = slot;
            item.Attach(this,player,spec,optics);
            item.gameObject.SetActive(i==0);
        }
        Gestures=gameObject.AddComponent<OperatorGesture>();
        Gestures.Bind(player,this);
        fx = new GameObject("Ballistic effects").AddComponent<CombatEffects>();
        fx.Prepare(world,optics);
        scarring=ImpactScars.Install(fx.transform,world);
        Rig.Prepare(Active.Rounds,false);
    }

#if UNITY_EDITOR || TIDE_QA
    internal void PrepareForProbe(int index,int primary,int reserve,int secondary,int heavyReserve,float pulseRemaining=0f,
        int magnetic=-1,int magneticReserve=-1)
    {
        if (index<0 || index>=arsenal.Length || primary<0 || primary>arsenal[0].Spec.capacity ||
            secondary<0 || secondary>arsenal[1].Spec.capacity || reserve<0 || heavyReserve<0 ||
            magnetic< -1 || magneticReserve< -1 || (SlotCount>2 && magnetic>arsenal[2].Spec.capacity))
            throw new ArgumentException("Invalid ammunition state");
        arsenal[0].Rounds = primary;
        arsenal[0].Reserve = reserve;
        arsenal[1].Rounds = secondary;
        arsenal[1].Reserve = heavyReserve;
        if(SlotCount>2)
        {
            if(magnetic>=0)arsenal[2].Rounds=magnetic;
            if(magneticReserve>=0)arsenal[2].Reserve=magneticReserve;
        }
        pulseReadyAt=Time.time+Mathf.Clamp(pulseRemaining,0,PulsePeriod);
        owner.Kit?.Maul.Interrupt(true);
        pulseVisualAt=deviceVisualAt=-10f;
        Equip(index,false);
    }
#endif

    private void Equip(int slot,bool raise)
    {
        Gestures?.Restore();
        CancelCharge();
        queuedShot=false;
        inspectionActive=false;
        Aiming = Reloading = false;
        var visible=PresentedRig;
        retiringSlot=PresentedSlot;
        CurrentSlot = slot;
        changeAt = Time.time;
        drawUntil = changeAt + (raise ? PrismRig.ChangeSeconds : 0f);
        if (raise)
        {
            retiring=visible;
            changeFov=new Vector2(world.fieldOfView,visible.Optics.fieldOfView);
            retiring.BeginWithdrawal(changeFov);
            return;
        }
        // Diagnostic loads can interrupt the transition at either side of the handover.
        retiring=null;
        if (visible!=Rig) visible.gameObject.SetActive(false);
        Rig.Prepare(MagazineAmmo,false);
    }

    private int fromMelee=-1;
    internal void ReceiveFromMaul(OperatorAction choice)
    {
        var command=new OperatorInput(Vector2.zero,Vector2.zero,choice);
        int next=RequestedSlot(command,CurrentSlot,SlotCount);
        if(next!=CurrentSlot)Equip(next,false);
        fromMelee=Time.frameCount;
    }

    private void TransferGrip()
    {
        if (!retiring || ChangeAge<PrismRig.HandoverSeconds) return;
        retiring.gameObject.SetActive(false);
        retiring=null;
        Rig.Prepare(MagazineAmmo,true);
        Rig.ReceiveGrip(changeAt,changeFov);
    }

    internal static int RequestedSlot(OperatorInput frame,int current,int count)
    {
        if(count<=0)return current;
        if(frame.Has(OperatorAction.Primary))return 0;
        if(frame.Has(OperatorAction.Secondary))return count>1?1:current;
        if(frame.Has(OperatorAction.Magnetic))return count>2?2:current;
        return frame.Has(OperatorAction.ChangeWeapon)?(current+1)%count:current;
    }

#if UNITY_EDITOR || TIDE_QA
    private bool forcedAim;
    public void AimForTest(bool active) => forcedAim = active;
    public void SetProbeReserve(int rounds) => Active.Reserve = Mathf.Clamp(rounds,0,500);
    public bool TryFireForTest() => TryFire();
    public int FireForTest() { int before = MagazineAmmo; Fire(); return before-MagazineAmmo; }
    public bool IsReloadingForTest => Reloading;
    public void ReloadForTest() => StartReload();
    public void SwitchForTest() => Equip((CurrentSlot+1)%SlotCount,true);
    public void PulseForTest() => EmitPulse();
#endif

    private void Update()
    {
        if (!owner || MissionDirector.IsGameOver || ProductMenuController.IsPaused || Time.deltaTime<=0f)
        {
            queuedShot=false;
            if(!owner || MissionDirector.IsGameOver || (ProductMenuController.IsPaused && charge.Pending))CancelCharge();
            return;
        }
        TransferGrip();
        if(owner.Kit && (owner.Kit.UsingHands || fromMelee==Time.frameCount) && !Drawing && !Reloading)
        {
            Aiming=inspectionActive=queuedShot=false;
            CancelCharge();
            if(owner.Kit.CarryingMaul)
            {
                if(owner.enabled && !owner.Kit.Occupied && owner.Frame.Has(OperatorAction.Pulse))EmitPulse();
                HUDController.Instance?.SetWeapon(this);
            }
            else if(fromMelee==Time.frameCount)HUDController.Instance?.SetWeapon(this);
            return;
        }
        var frame = owner.enabled ? owner.Frame : default;
        if(owner.Kit && owner.Kit.Maul.Blocked!=0)
            frame=new OperatorInput(frame.Move,frame.LookDegrees,frame.Actions&~owner.Kit.Maul.Blocked);
        if(!frame.Has(OperatorAction.Fire))charge.ReleaseTrigger();
        int next=RequestedSlot(frame,CurrentSlot,SlotCount);
        if (!Drawing && next!=CurrentSlot)
        {
            Equip(next,true);
            return;
        }
        bool aim = frame.Has(OperatorAction.Aim);
#if UNITY_EDITOR || TIDE_QA
        aim |= forcedAim;
#endif
        Aiming = aim && !Reloading && !Drawing;
        InspectionInput(frame);
        if (frame.Has(OperatorAction.Pulse)) EmitPulse();
        if (Reloading)
        {
            if (mechanism==0 && ReloadProgress>=.3f) { mechanism++; AudioFeedback.Instance?.PlayMechanism(owner.transform.position,1,Profile.Heavy); }
            if (mechanism==1 && ReloadProgress>=.72f) { mechanism++; AudioFeedback.Instance?.PlayMechanism(owner.transform.position,2,Profile.Heavy); }
            if (Time.time>=reloadEndAt) FinishReload();
        }
        else if (!Drawing)
        {
            // Buffer only a ready trigger during the short transition out of retention.
            // No queued shot can survive a reload, switch, pause or lost focus.
            if(IsMagnetic)
            {
                // A valid reload can interrupt the short final lift as well
                // as the windup, including the frame the barrel comes level.
                if((charge.Charging || charge.Pending) && frame.Has(OperatorAction.Reload))StartReload();
                if(!Reloading)AdvanceCharge(frame.Has(OperatorAction.Fire));
            }
            else if ((frame.Has(OperatorAction.Fire) || queuedShot) && Time.time>=Active.ReadyAt)
            {
                queuedShot=MagazineAmmo>0 && !Rig.PointForShot();
                if(!queuedShot)TryFire();
            }
            if (frame.Has(OperatorAction.Reload)) StartReload();
        }
        HUDController.Instance?.SetWeapon(this);
    }

    private void OnApplicationFocus(bool focused)
    {
        if(!focused){inspectionActive=false;InterruptTrigger();}
    }

    // A filtered menu input must never be treated as releasing a charged
    // rail shot. Drop it before the simulation stops, without touching ammo.
    internal void InterruptTrigger()
    {
        queuedShot=false;
        CancelCharge();
    }

    private void OnDisable()=>CancelCharge();

    private void CancelCharge()
    {
        if(charge.Charging)M6Discharge.Charge(owner,false);
        charge.Interrupt(owner && owner.Frame.Has(OperatorAction.Fire));
    }

    private void AdvanceCharge(bool held)
    {
        if(!owner.enabled){CancelCharge();return;}
        if(Time.time<Active.ReadyAt)return;
        if(held && MagazineAmmo==0){StartReload();return;}
        bool was=charge.Charging;
        if(!held && !was && !charge.Pending)return;
        bool aligned=Rig.PointForShot();
        bool fired=charge.Advance(held,Time.deltaTime,aligned,out var power);
        if(!was && charge.Charging)M6Discharge.Charge(owner,true);
        if(was && charge.Pending)M6Discharge.Charge(owner,false);
        if(fired)Fire(power);
    }

    private bool TryFire()
    {
        if (Time.time<Active.ReadyAt || Drawing || Reloading || MissionDirector.IsGameOver || ProductMenuController.IsPaused ||
            (owner.Kit && owner.Kit.UsingHands)) return false;
        int before = MagazineAmmo;
        Fire();
        return before != MagazineAmmo;
    }

    // A broken side tank earns a hit marker only. The last R04 plate
    // or H-41 core earns the kill marker without issuing a second receipt.
    internal static bool FinishedTarget(IDamageable target)=>target switch
    {
        EnemyAI unit=>unit.State==EnemyState.Dead,
        CryoSentry head=>head.Disabled,
        CryoSentryTarget part=>part.GetComponentInParent<CryoSentry>() is { Disabled:true },
        LiftTank tank=>tank.Index==2 && tank.Broken,
        _=>false
    };

    private void Fire(float power=1f)
    {
        inspectionActive=false;
        if (MagazineAmmo<=0) { StartReload(); return; }
        var data = Profile;
        Active.Rounds--;
        Active.ReadyAt = Time.time + data.interval;
        Shots++;
        LastFireTime = Time.time;
        float impulse=IsMagnetic?M6Discharge.Recoil(data.recoil,power):data.recoil;
        Rig.Shot(impulse);
        if(IsMagnetic)
        {
            var exit=OperatorCamera.Socket(Rig.Muzzle);
            var beam=OperatorCamera.ShotRay(owner,data.reach,exit.position);
            fx.Flash(Rig,false);
            float reach=data.reach;
            if(OperatorCamera.IsThirdPerson)
                reach-=Mathf.Max(0,Vector3.Dot(beam.origin-world.transform.position,beam.direction));
            int struck=M6Discharge.Fire(owner,beam,Rig.Muzzle,reach,power,out bool eliminated);
            if(struck>0){Hits++;LastHitTime=Time.time;}
            if(eliminated)LastKillTime=Time.time;
            owner.ReceiveImpulse(impulse,Aiming);
            return;
        }
        NoiseSystem.Emit(owner.transform.position,data.noiseRadius,1f,owner.gameObject);
        AudioFeedback.Instance?.PlayShotAt(owner.transform.position,data.Heavy);
        var center = OperatorCamera.SightRay(owner,data.reach);
        var t = world.transform;
        fx.Flash(Rig,data.Heavy);
        bool hitEnemy = false;
        // A centre pellet and eight stratified off-axis rays; no random miss at point blank.
        float radius = Mathf.Tan(data.spread*Mathf.Deg2Rad)*(Aiming ? .72f : 1f);
        for (int i=0;i<data.projectiles;++i)
        {
            var ray = center;
            if (i>0)
            {
                float azimuth = i*2.399963f + Shots*.721f;
                float shell = radius*Mathf.Sqrt(i/(data.projectiles-1f));
                ray.direction = (center.direction+shell*(t.right*Mathf.Cos(azimuth)+t.up*Mathf.Sin(azimuth))).normalized;
            }
            Vector3 end = ray.GetPoint(data.reach);
            Transform exit = !data.Heavy ? Rig.Muzzle : (i%2)==0 ? Rig.LeftRail : Rig.RightRail;
            if (OperatorCamera.Cast(owner,ray,data.reach,exit,out var trace))
            {
                end = trace.point;
                float distance=OperatorCamera.IsThirdPerson ? Vector3.Distance(center.origin,end) : trace.distance;
                var receiver = trace.collider.GetComponentInParent<IDamageable>();
                bool accepted = receiver != null && receiver.ApplyDamage(new DamageInfo(data.DamageAt(distance),end,ray.direction,owner.gameObject,trace.collider));
                if (accepted)
                {
                    LastHitTime = Time.time;
                    hitEnemy = true;
                    if (FinishedTarget(receiver)) LastKillTime = Time.time;
                }
                if(receiver==null && scarring)scarring.Record(trace,ray.direction,data.Heavy,Shots*17+i);
                if (i==0) AudioFeedback.Instance?.PlayImpact(end,accepted);
                if (i==0 || accepted || (i%3)==1) fx.Impact(end,trace.normal,accepted);
            }
            if (i<3 || (i%2)==0)
            {
                fx.Trace(exit,end,data.trail,data.Heavy);
            }
        }
        if (hitEnemy) Hits++;
        // Resolve every pellet on the sight line the user saw, then impart momentum.
        owner.ReceiveImpulse(impulse,Aiming);
    }
    public int Resupply(int slot,int quantity)
    {
        if (slot<0 || slot>=arsenal.Length || quantity<=0) return 0;
        var item=arsenal[slot];
        int accepted=Mathf.Min(quantity,Mathf.Max(0,item.Spec.startingReserve-item.Reserve));
        item.Reserve+=accepted;
        return accepted;
    }
    public bool Empty
    {
        get
        {
            foreach(var item in arsenal)if(item.Rounds>0 || item.Reserve>0)return false;
            return true;
        }
    }

    private void StartReload()
    {
        if (Reloading || MagazineAmmo>=MagazineSize || ReserveAmmo<=0 || Drawing || (owner.Kit && owner.Kit.CarryingMaul)) return;
        CancelCharge();
        inspectionActive=false;
        queuedShot=false;
        mechanism = 0;
        AudioFeedback.Instance?.PlayMechanism(owner.transform.position,0,Profile.Heavy);
        Reloading = true;
        Aiming = false;
        reloadEndAt = Time.time + Profile.reloadSeconds;
    }
    private void FinishReload()
    {
        int loaded = Mathf.Min(MagazineSize-MagazineAmmo,ReserveAmmo);
        Active.Rounds+=loaded;
        Active.Reserve-=loaded;
        Reloading=false;
    }
    private void EmitPulse()
    {
        inspectionActive=false;
        if (Time.time<pulseReadyAt) return;
        pulseReadyAt = Time.time+PulsePeriod;
        PulseCount++;
        pulseVisualAt=Time.time;
        Vector3 origin = owner.transform.position;
        NoiseSystem.Emit(origin,34f,.8f,owner.gameObject);
        Vector3 decoy = PulseProjection.Project(origin, world.transform.forward, world.transform.position.y - origin.y);
        NoiseSystem.Emit(decoy,12f,.95f,owner.gameObject);
        int revealed = 0;
        var encounter=MissionDirector.Instance?.Encounter;
        int actors=encounter?encounter.ActorCount:0;
        for(int i=0;i<actors;i++)
        {
            var enemy=encounter.ActorAt(i);
            if (!enemy || !enemy.gameObject.activeInHierarchy || enemy.State==EnemyState.Dead ||
                (origin-enemy.transform.position).sqrMagnitude>34*34) continue;
            enemy.ReceivePulse(decoy);
            revealed++;
        }
        fx.Scan(origin);
        AudioFeedback.Instance?.PlayPulseAt(origin);
        HUDController.Instance?.ShowMessage($"战术脉冲  ·  发现 {revealed} 个信号",1.4f);
        MissionDirector.Instance?.OnPulse(world.transform);
    }
}
