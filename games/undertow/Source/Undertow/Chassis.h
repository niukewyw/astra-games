#pragma once
#include "CoreMinimal.h"

struct FSounding;
struct FOrder;
struct FBlow;
struct FMachine;
struct FSwimmer;
struct FCarriage;
namespace TideSupport { bool Plant(FMachine& R,const FSounding& S,int32 Side,FVector Anchor); }
namespace TideGrip { void Align(FSounding& S); void Swivel(FMachine& R,const FSounding& S,double Angle,double Roll=0.); }

// Bind pivots are metres in the authored rest pose. Positive Y is starboard.
// Only positive-side pivots are stored. Neither mesh nor solver uses a mirrored scale.
struct FTideFrame
{
    FVector Pelvis,Hull,Head,Hip,Knee,Foot,Arm,Elbow,Wrist,Pad;
    double Mass,Advance,Burst,Servo,Turn,Reel,PressTime;
    int32 DefaultTool;
    double LastBlade,Barrel;
    FVector Fairlead;
    static const FTideFrame& For(int32 FrameId);
    static FVector Side(FVector P,int32 SideIndex){P.Y*=SideIndex?1.:-1.;return P;}
    static constexpr double Floor=-10.3;
    double FootZ()const{return Floor+Foot.Z;}
    FVector Bolt()const{return Fairlead;}
    static FVector Blade(){return {4.,-5.,-12.};}
    static FVector BladeNormal(){return {.8090169943749475,.5877852522924731,0.};}
    static FVector BladeAxis(){return {.5877852522924731,-.8090169943749475,0.};}
    // Deployed steel cross section, measured down from the first cutting edge.
    void BladeSection(double Along,double& Offset,double& HalfWidth)const;
    FVector BladeEnd()const{return {5.02,-5.,-LastBlade};}
    FVector Rail()const{return {4.,-1.,-Barrel};}
    // Last usable stroke at full extension, leaving room for both
    // recoil circuits and the shoulder fairing at short range.
    double MaxSetback()const{return Barrel<33.?9.2:Barrel<40.?12.4:22.8;}
};

// Rated running gear. Speed and acceleration are in SI units. Each cadence
// is the duration of one unloaded leg swing, not a complete gait cycle.
struct FRunningGear
{
    float Cruise,AdvanceRate,ArrestRate,SideRatio,ReverseRatio,StepTime,Energy;
    static const FRunningGear& For(int32 FrameId);
};

struct FTideMelee
{
    static FVector HammerOffset(){return {5.02,-5.,-40.36};}
    static double Gap(double Along){return 1.35+2.45*FMath::SmoothStep(0.,32.,Along);}
    static FVector Fork(double Along){return FTideFrame::BladeNormal()*Gap(Along);}
    static FVector Curve(){return FTideFrame::BladeAxis()*4.;}
    static FVector Lowest(int32 Frame,const FQuat& Sleeve,const FCarriage& Track);
    static void Trace(const FSounding& Owner,const FMachine& Previous,const FSwimmer& Before,
                      bool Solid,uint64 Links,FBlow& Hit);
    // One damage slot per pass and opponent. Sweep is remaining movement time.
    static int32 Pass(int32 Frame,float Sweep)
    {
        if(Sweep<=.265f||Sweep>=.863f)return 0;
        return Frame==2&&Sweep<=.54f?2:1;
    }
    static float ImpactScale(const FSounding& Owner,const FBlow& Hit,int32 Stroke);
    static float DamageScale(int32 Frame,int32 Stroke)
    {
        return Frame==1?1.24f:Frame==2?(Stroke==2?.56f:.60f):1.f;
    }
};

struct FAbyssProfile
{
    // Per-anatomy hydrodynamic and approach limits. No model state is stored here.
    double Mass;
    float Hunt,Stop,BiteRange,ClawRange,SongRange,Approach,Turn,Escape;
    float Windup,Swipe,Howl,Breach,Exposed;
    float JawClose,JawOpen;
    static const FAbyssProfile& For(int32 BeastId);
};

// Travel of the left arm tools. Shared by the collision probes and the three serial slides.
struct FCarriage
{
    double A,B,C,Recoil,BladeStroke,RailStroke,Setback,GuardStroke,Receiver;
    double Buffer=0.,EdgeReturn=0.,SafetyTravel=0.;
    double BridgeAngle=0.;
    double Stow()const{return SafetyTravel;}
    // The dart, guide and winding drum share an external sliding saddle.
    // Tilt outboard about the forearm cross-pin during the last part of
    // the stroke. The rear stop never drives a solid claw through the reel.
    int32 Carrier=0;
    double StrokeFraction()const{
        return FMath::Clamp(SafetyTravel/(Carrier==0?10.2:Carrier==1?10.7:8.4),0.,1.);
    }
    double RollRadians()const{
        return (Carrier==0?0.4800:Carrier==1?0.3880:0.4450)*StrokeFraction();
    }
    FRotator SaddleAngle()const{
        if(BridgeAngle>0.)return (FQuat(FVector::UpVector,BridgeAngle)*FQuat(FVector::ForwardVector,-RollRadians())).GetNormalized().Rotator();
        return FRotator(0.,0.,57.29577951308232*RollRadians());
    }
    FVector SaddleShift(FVector Bind)const{
        if(SafetyTravel<=0.)return FVector::ZeroVector;
        const FVector Pin=Carrier==0?FVector(.44,-4.92,-2.66):
                          Carrier==1?FVector(.10,-6.00,-3.87):FVector(1.64,-3.84,-3.68);
        const FQuat Swing(FVector::ForwardVector,-RollRadians());
        // The narrow forearm also cams the base clear of the upper bearing.
        const double Cam=-(Carrier==0?0.8000:Carrier==1?0.5000:1.1300)*StrokeFraction();
        const double Feed=(Carrier==0?0.6500:Carrier==1?0.6800:0.6400)*SafetyTravel;
        // At full stow the outside cam clears the upper-arm collar.
        // The launcher, reel and gland all remain on the same carriage.
        // At the back of the cam the fairlead lip passes the return
        // shoulder. Keep all three bodies on the same outboard ramp.
        // The packing boss rides a short eccentric lip only while the
        // spare saddle is stowed against the arm, before it swings out.
        const double Rise=Carrier==0?.49:Carrier==1?.14+0.82*(1.-FMath::SmoothStep(.05,.84,BridgeAngle)):.14;
        const double Lift=Rise*FMath::SmoothStep(.65,.84,StrokeFraction())+
            (Carrier==2?.125*FMath::SmoothStep(.70,1.,StrokeFraction()):0.);
        const FVector Base=Pin+Swing.RotateVector(Bind-Pin)-Bind+FVector(0.,Cam-Lift,Feed);
        // The heavy ring finger closes past the aft end of the brake.
        // Keep the three fittings seated and the powered launch axis clear.
        if(Carrier==2)return Base+FVector(0.,-2.,-2.94)*FMath::SmoothStep(.10,.93,StrokeFraction());
        if(BridgeAngle<=0.)return Base;
        // Free the shoulder lip midway through the turn and seat the
        // cartridge again on the outside guide. The three pins stay rigid.
        const double Turn=BridgeAngle/FMath::DegreesToRadians(80.);
        const double Camber=4.*Turn*(1.-Turn);
        // Seat the rear bearing along the inclined part of the guide.
        // The drum, gland and cartridge stay on the same carriage until
        // it straightens for launch.
        const auto Heel=FVector(.42,-.24,-1.66)*FMath::SmoothStep(.0,.76,Turn);
        return FQuat(FVector::UpVector,BridgeAngle).RotateVector(
            Bind+Base+FVector(0.,-1.45*Camber,-3.45*Turn)+Heel)-Bind;
    }
    FVector DartSlide()const{
        return SaddleShift(Carrier==0?FVector(4.,-8.,-19.8):
                           Carrier==1?FVector(4.,-11.,-22.6):FVector(4.,-7.2,-19.));
    }
    FVector FairleadSlide()const{
        return SaddleShift(Carrier==0?FVector(4.,-8.,-10.9):
                           Carrier==1?FVector(4.,-11.,-13.18):FVector(4.,-7.2,-12.21));
    }
    FVector DrumSlide()const{
        return SaddleShift(Carrier==0?FVector(.31,-8.99,-4.67):
                           Carrier==1?FVector(.59,-10.86,-5.14):FVector(1.04,-7.84,-5.37));
    }
    FRotator DrumAngle(double PaidOut)const{
        const FRotator Spool(-PaidOut*28.3,0.,0.);
        if(SafetyTravel<=0.)return Spool;
        return (SaddleAngle().Quaternion()*Spool.Quaternion()).GetNormalized().Rotator();
    }
    double FairleadTravel()const{return FairleadSlide().Z;}
    FVector PalmShift=FVector::ZeroVector;
    explicit FCarriage(const FSounding& S);
    // The high saddle clears the elbow race in both directions.
    double First()const{return GuardStroke*(1.-A);}
    double Second()const{return First()+9.76*(1.-B);}
    double Third()const{return Second()+BladeStroke*(1.-C)+FMath::Min(BladeStroke*C,EdgeReturn);}
    // First slide hits the upper-arm shroud beyond 3 m. Most of the
    // axial fold now occurs in the two stages further down the barrel.
    // The paired launchers have a second recoil damper on the internal
    // barrel. On a close shot, hand the last part of travel to that damper
    // rather than driving the broad loading cradle through the upper arm.
    double Breech()const{
        // The light cradle cannot return faster than the hydraulic slide
        // when the pilot releases sprint mid-shot. The inner barrel takes
        // the balance of the unchanged 3.80 m muzzle stroke.
        const double Outer=Carrier==0?1.19:Receiver-.71*Buffer;
        return 1.13*(1.-A)+Outer*Recoil;
    }
    double Carriage()const{return 1.13*(1.-A)+1.9*Recoil+RailStroke*(1.-B)+FMath::Max(0.,Setback-6.7)*B;}
    double End()const{return Carriage()+6.7*(1.-C)+1.9*Recoil+FMath::Min(6.7,Setback)*C;}
    double RailC()const{return FMath::Max(Carriage(),End()-3.8);}
    double Rails()const{return RailStroke>10.?Breech()+(RailC()-Breech())*.293:
        FMath::Max(Carriage(),End()-5.15-2.15*Recoil*Buffer)
            -(Receiver<1.5?.71*(1.-A):0.);}
    double RailB()const{return .5*(Rails()+RailC());}
};

// Independent controls, actuators and feedback. All durations are simulation seconds.
struct FOperatorMotion
{
    float Crouch=0,Kneel=0,Down=0,DownTime=0,Rise=0,ImpactSide=1;
    float Run=0,RunBrake=0,RunLean=0,RunBank=0,RunHold=0;
    FVector FootProjection=FVector::ZeroVector;
    float LastGlow=0;
    double BufferStart=0.,BufferSlide=0.,EdgeReturn=0.;
    int32 Strides=0;
    float CrouchRate=0,KneelRate=0,FallRate=0;
    float GrabReach=0,GripTime=0,ThrowTime=0,GrabWindow=0,GrabDelay=0;
    float StepLoad=0,CounterStroke=0,PunchBuffer=0,ComboTime=0;
    float Stability=1,Flinch=0;
    float HipYaw=0,HipRate=0,Rebound=0;
    float LowTime=0,Start=0,SideCut=0,Brake=0;
    float AttackTime=.98f,FallSpan=0,RiseTime=0,FlinchAge=0;
    float HandSpring=0,GripSpread=0,GripTrim=0,GripRoll=0;
    bool Throwing=false;
    bool GrabRequested=false,ImpactArmed=false;
    int32 HeldPart=-1,ComboStep=0,HitSide=-1;
    int32 Grabs=0,Throws=0,Falls=0,Reversals=0,LostPins=0;
    FVector Grip=FVector::ZeroVector,ThrowDirection=FVector::ForwardVector;
    FVector ReleasePoint=FVector::ZeroVector;
    FVector HandContact=FVector::ZeroVector,HoldSpan=FVector::ZeroVector;
    FQuat CapturedWrist=FQuat::Identity;
    bool Recovering()const{return DownTime>0 || Down>.2f;}
    bool Grappling()const{return HeldPart>=0 || GrabWindow>0 || ThrowTime>0;}
};

enum class EAbyssPart : uint8
{
    Other,Body,Neck,Head,Maw,Tongue,Fore,Wrist,Paw,Hind,Hock,Heel,Tail,Fluke,
    Fin,Fan,Hook,Thumb,Palp,Leg,Knee,Shin,Toe,Shell
};

struct FAbyssBind
{
    enum {Capacity=64};
    int32 Num=0;
    FName Id[Capacity];
    int32 Parent[Capacity]{},Order[Capacity]{},Side[Capacity]{};
    EAbyssPart Role[Capacity]{};
    int32 Head=-1,Mouth=-1;
    // World scale drip outlets, drawn from actual surface vertices in bone space.
    static constexpr int32 GutterCount=10;
    FVector Gutter[Capacity][GutterCount]{};
    void Classify(int32 Index,const FString& Name);
    FVector Rest[Capacity]{},Local[Capacity]{},Tip[Capacity]{},Centre[Capacity]{},HalfSize[Capacity]{};
    // The authored models grow about the same -18 m footprint. The root
    // displacement encodes that scale, so the original bodies remain 1:1.
    double Morphology()const{return 1.+Rest[0].Z/18.;}
    int32 Find(FName Name)const
    {
        for(int32 I=0;I<Num;I++)if(Name==Id[I])return I;
        return -1;
    }
};
