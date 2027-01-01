#pragma once
#include "CoreMinimal.h"
#include "Dynamics.h"
#include "DriveSystem.h"
#include "WakeMemory.h"

// Simulation coordinates are metres. X points out to sea, Y to the east quay.
enum class EWatch : uint8 { Title, Sortie, Battle, Paused, Victory, Loss, Hangar, Options };
enum class ELeviathan : uint8 { Trace, Hunt, Bite, Rake, Plunge, Breach, Stalk, Rush, Ring, Recover, Exposed, Scatter, Sunk };
enum class EBeat : uint8 { Boot, Step, Launch, Catch, Snapped, Servo, Strike, Crash, Flesh, Roar, Dive, Splash, Strain, Hurt, Ring, Brace, Pulse, Dying, Save, Advance, Click, Shift, Lock, Swipe, Discharge, Precharge, Implode, Conduction };
enum class ESignal : uint8 { None, Gripped, Reel, Guard, Backlash, Break, Pulse, Exposed, Overheat, Miss, Wake, Surge, Combo, Lantern, Safe, Far, Rake, Pursuit, Alarm, Finish };
struct FOrder
{
    int32 Want=-1;
    float Forward=0,Right=0,LookX=0,LookY=0,Scroll=0;
    bool Charge=false,Line=false,Anchor=false,Dash=false,Shock=false;
    bool Punch=false,Harpoon=false,Crouch=false,Grab=false,Sprint=false;
};
struct FCue
{
    EBeat Kind;
    FVector At;
    float Size;
    FVector Normal=FVector::ZeroVector,Direction=FVector::ZeroVector;
    int32 Surface=-1;
    int32 Emitter=-1,Creature=-1;
    int32 Weapon=-1,Tube=0;
};
struct FWave
{
    FVector At = FVector::ZeroVector;
    float Age=10.f;
    float Power=0;
};
struct FHelmSettings
{
    int32 Mix=8, Music=5, Shake=6, Sensitivity=5, Quality=2, Level=1;
    int32 Best=0,Survived=0;
    bool Invert=false, Assist=true, DynamicHUD=true;
};
// The tactical leader and the other actors read the same fixed grid.
// Lifetime belongs to the stage. Independent deterministic tests may supply
// a local grid; a null view is the open ocean without nearby disturbances.
struct FSurfaceView
{
    using FProbe=FVector(*)(const void*,FVector);
    const void* Context=nullptr;
    FProbe Displaced=nullptr;
    FProbe Velocity=nullptr;
    void* Producer=nullptr;
    void (*Advance)(void*,FSounding&,float)=nullptr;
};
struct FSounding
{
    FSurfaceView Water;
    FWakeMemory WakeMemory;
    int32 FrameId=0, BeastId=0, Region=0, Formation=0;
    bool FleetSupport=false;
    const FTideFrame& Frame()const{return FTideFrame::For(FrameId);}
    const FAbyssProfile& Beast()const{return FAbyssProfile::For(BeastId);}
    FDynamics Physics;
    FDuctDrive Engine;
    void SwapOpponent(FSounding& Other);
    void CopyOpponentFrom(const FSounding& Other);
    // Tactical slices take simulation seconds after the world's slow-time
    // modifier. Only the owner of a side advances it. No autonomous page change.
    void IntegrateFollower(float Dt,const FOrder& Input,const FSwimmer* GrabStart=nullptr);
    void IntegrateEnemy(float Dt);
    void ApplyLook(float Dt,const FOrder& Input);
    bool TacticalSlice=false;
    double Owed=0.;
    FOrder Pending;
    void Integrate(float Dt,const FOrder& Input);
    EWatch Page=EWatch::Title, Back=EWatch::Title, LastPage=EWatch::Title;
    ELeviathan Move=ELeviathan::Trace;
    ESignal Message=ESignal::None;
    FHelmSettings Opt;
    FRandomStream Rng{537};
    TArray<FCue> Cues;
    FVector Pilot{38.,-26.,0.}, Foe{205.,15.,0.}, Boat{122.,92.,0.};
    FVector BeamEnd=FVector::ZeroVector,SoundingPoint=FVector::ZeroVector;
    int32 Left=1,Requested=1,Slashes=0,Salvos=0,Held=0;
    float Extension=1,SwapDelay=0,Secondary=0,Sweep=0,Coils=0,Afterglow=0,Force=0,ChangeTime=0;
    bool Cut=false,LeftLock=false,Drawn=false;
    bool Switching() const {return Requested!=Left||Extension<.999f||SwapDelay>0;}
    void Select(int32 Which);
    void Transpose(float Dt);
    void Weapons(float Dt,const FOrder& Order);
    void ContactDamage(bool Cannon,float Strength,const FBlow& Hit,int32 Tube=0,float Attenuation=1.f);
    void ImpactAt(const FBlow& Hit);
    FVector PilotV{0.}, FoeV{0.}, DashVec{0.}, AttackVec{0.}, Mark{0.}, LastStrike{0.}, Impulse{0.};
    FWave Ripples[4];
    float Clock=0,Elapsed=0,PageTime=0,MoveTime=0,MoveSpan=0,Delta=0;
    float Heading=0, Aim=0, Pitch=-12, FoeYaw=180, RigTilt=0, RigLean=0, Travel=0;
    float Health=100, Shell=100, Charge=0,StoredCharge=0,Heat=0, Drive=100, Capacitor=0;
    float Boss=1020, BossMax=1020, Strain=0, Stun=0, Bonus=0, Block=0;
    float Recoil=0, CatchTime=0, Latch=0, Reload=0, Dash=0, SprintDelay=0, Brace=0, Shock=0;
    float Flash=0, Hurt=0, VesselHit=0, Jolt=0, Slow=0, Shake=0, SignalTime=0, Cool=0;
    float LaunchTime=0, Wind=0, Thunder=0, Lightning=0, Scan=0, Final=0, Alarm=0;
    float ComboTime=0, LastHit=0, Foam=0, Intro=0, Counter=0, Hum=0, Pose=0;
    float Orbit=148.f, Elevation=5, Zoom=95.f, Height=34.f;
    int32 StepIndex=0, Phase=1, Attacks=0, Pattern=0, Bouts=0, Hits=0, Parries=0, Chain=0, ChainBest=0, Damage=0, Score=0, Shots=0;
    int32 Cursor=0, Gallery=0, CameraMode=0, WaveIndex=0, Selected=0;
    bool EngineView=false;
    bool Linked=false, Fastened=false, Slammed=false, ImpactDone=false, ChargedOut=false, Locked=true, Released=true;
    bool Cargo=false, Saved=false, Clay=false, Anim=false, Hidden=false, FreshRecord=false, Goal=false, Countered=false, HitBoat=false;
    bool Playing() const {return Page==EWatch::Battle||Page==EWatch::Sortie;}
    bool GalleryOpen() const {return Page==EWatch::Hangar;}
    bool Underwater() const {return Physics.Animal.Covered;}
    float Range() const {return float(FVector::Dist2D(Foe,Pilot));}
    float MoveRatio() const {return FMath::Clamp(MoveTime/FMath::Max(.001f,MoveSpan),0.f,1.f);}
    FVector Forward() const {return FRotator(0,Heading,0).Vector();}
    FVector Broadside() const {return FRotator(0,Heading+90,0).Vector();}
    float Progress() const {return FMath::Clamp(float((122.-Boat.X)/370.),0.f,1.f);}
    void Reset(EWatch To);
    void Change(EWatch To);
    using FSubstep=void (*)(void*,FSounding&,float,const FOrder&);
    void Update(float Dt,const FOrder& Input,void* Context=nullptr,FSubstep GroupStep=nullptr);
    void Act(float Dt,const FOrder& Input);
    void Think(float Dt);
    void Attack(ELeviathan Next,float Duration);
    void Impact(bool Pulse=false);
    void Receive(float Amount,bool OnBoat=false);
    void DamageFoe(float Amount,float Trauma);
    void DropLine(float Delay);
    void Ripple(FVector At,float Power);
    void Emit(EBeat Kind,FVector At,float Power=1.f,FVector Normal=FVector::ZeroVector,
        FVector Direction=FVector::ZeroVector,int32 Surface=-1,int32 Weapon=-1,int32 Tube=0)
    {
        if(Kind==EBeat::Launch||Kind==EBeat::Catch||Kind==EBeat::Snapped||Kind==EBeat::Conduction)Weapon=0;
        if(Kind==EBeat::Discharge||Kind==EBeat::Precharge||Kind==EBeat::Implode)Weapon=2;
        if(Kind==EBeat::Swipe)Weapon=1;
        Cues.Add({Kind,At,Power,Normal,Direction,Surface,FrameId,BeastId,Weapon,Tube});
    }
    void EmitImpact(EBeat Kind,const FBlow& Contact,float Power,int32 Weapon=-1,int32 Tube=0)
    {
        Emit(Kind,Contact.At,Power,Contact.Normal,Contact.Direction,Contact.Surface,Weapon,Tube);
    }
    void Say(ESignal Signal,float Seconds=1.15f);
    float PitchForFoe() const;
    float Depth() const;
    float Windup() const;
    float PunchCycle() const;
    float ThreatRadius() const;
    FOrder Autopilot(bool Aggressive) const;
};
