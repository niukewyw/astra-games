#pragma once
#include "CoreMinimal.h"
#include "Chassis.h"
#include "WaterLoad.h"

// All geometry is in metres. The presentation layer converts exactly once to centimetres.
struct FSounding;
struct FBoneSet;
struct FSwimmer;
struct FArticulation
{
    static void Rig(const FBoneSet& Parts,const FSounding& State);
    static void Left(const FBoneSet& Parts,const FSounding& State);
    static void Beast(const FBoneSet& Parts,const FSwimmer& Body);
};
namespace ContactSurface
{
    constexpr int32 Shore=-2,Gate=-3,Ferry=-4,Water=-5;
}
struct FBlow
{
    FVector At=FVector::ZeroVector,Normal=FVector::UpVector,Local=FVector::ZeroVector;
    FVector Direction=FVector::ZeroVector;
    double When=1.00001;
    int32 Surface=-1;
    double Lever=0.; // axial reach from ToolP at the time of a swept hammer contact, in metres
    bool Hit() const {return Surface>=0;}
    bool Obstacle() const {return Surface<=ContactSurface::Shore&&Surface>=ContactSurface::Ferry;}
};
struct FAbyssFoot
{
    FVector Pin=FVector::ZeroVector,From=FVector::ZeroVector,Last=FVector::ZeroVector;
    float Reach=0,Plant=0,Yaw=0,StartYaw=0;
    float Reaction=0; // Remaining load from a grab, decays after release.
    bool Bearing=false;
};
struct FSwimmer
{
    enum {Body=0, Count=FAbyssBind::Capacity};
    int32 Num=0,Variant=0;
    const FAbyssBind* Bind=nullptr;
    const FName* Id=nullptr;
    FTransform Link[Count];
    FVector Anchor=FVector::ZeroVector;
    float Altitude=0.f;
    FVector Angular[Count]{},Landmark[Count]{};
    FAbyssFoot Feet[6];
    double Extension=0,Swim=0,Stride=0,SpinalRise=0,WeightShift=0;
    float LastYaw=0;
    FVector Crown=FVector::ZeroVector,SurfacePoint=FVector::ZeroVector;
    bool Covered=false,Surfaced=false;
    uint8 RestWith=0; // Supported partners, by creature ID. Transient.
    void Animate(const FSounding& S,double Dt,bool Snap);
    void Plant(const FSounding& S,double Dt,const FQuat* Previous);
    int32 Find(FName Name)const{return Bind?Bind->Find(Name):-1;}
    FVector Centre(int32 I)const{return Point(I,Bind->Centre[I]);}
    FVector Target(bool AimHead)const;
    FVector ReachTarget()const;
    void FollowPose(FSounding& S,double Dt);
    // Called after a surface solve as well as after the creature moves.
    void RefreshExposure(const FSounding& S);
    void Solve(const FSounding& S);
    FVector Point(int32 Index,FVector Local) const {return Link[Index].TransformPosition(Local);}
};
namespace Carapace
{
    FVector OnFacet(FVector Point,FVector A,FVector B,FVector C);
    bool Prepare(int32 BeastId=0);
    bool PrepareMachine(int32 FrameId);
    bool PressContact(FSounding& S,const FMachine& Last,const FSwimmer& Before,float Dt,FBlow& Hit);
    bool Incoming(const FSounding& S,const FSwimmer& Before,uint64 Live,FBlow& Result);
    void TranslatePilot(FSounding& S,FVector Delta);
    void TranslateAnimal(FSounding& S,FVector Delta);
    void Constrain(FSounding& S,float Dt,FSounding** Team=nullptr,int32 Drivers=0,FSounding** Foes=nullptr,int32 Swimmers=0,
        const FSwimmer* Before=nullptr);
    const FAbyssBind* Skeleton(int32 BeastId);
    // Keep every link whose BVH may be reached by a set of related probes.
    uint64 Candidates(const FSwimmer& Old,const FSwimmer& Next,const FVector& Root0,const FVector& End0,
        const FVector& Root1,const FVector& End1,double Padding);
    constexpr double ShoreEdge=143.;
    // Sweep a spherical tool between two poses. Returns earliest wet-surface contact.
    bool Sweep(const FSwimmer& Old,const FSwimmer& Next,const FVector& A,const FVector& B,double Radius,FBlow& Result,
        uint64 ActiveParts=~uint64(0),bool Bite=false);
    int32 TriangleCount(int32 BeastId=0);
    // Returns the lowest world-space vertex only when this bone enters the contact band.
    bool AtWaterline(const FSounding& S,const FSwimmer& Creature,double Low,FVector& Witness);
    bool Above(const FSwimmer& Creature,int32 Bone,double Height,FVector& Point);
    bool Below(const FSwimmer& Creature,int32 Bone,double Height,FVector& Point);
    // Conservative clearance below a posed hull, capped to Band metres.
    double KeelRoom(const FSwimmer& Creature,double Band);
    bool FitBerth(FSounding& S);
    bool PrimePassage(FSounding& S,FSounding** Team=nullptr,int32 Drivers=0,FSounding** Foes=nullptr,int32 Swimmers=0);
    int32 BerthContact(FSounding& S);
    bool PrepareHarbour(int32 Region);
    bool SweepHarbour(int32 Region,const FVector& A,const FVector& B,double Radius,FBlow& Result);
    bool SweepFerry(int32 Region,const FTransform& Hull,const FVector& A,const FVector& B,double Radius,FBlow& Result);
    // Actual rigid mesh intersection on this 120 Hz pose. Result.Surface and
    // Local belong to the creature, Normal to the touched vessel / second link.
    bool FerryImpact(int32 Region,const FTransform& Hull,const FSwimmer& Creature,FBlow& Result);
    bool JointContact(const FSwimmer& Creature,int32 First,int32 Second,FBlow& Result);
    bool JointPassage(const FSwimmer& Creature,const FQuat* Before,int32 First,int32 Second,FBlow& Contact);
    namespace Pressure
    {
        // A limb may stay joined to its original neighbours. Every other
        // pair on a displaced branch must retain an open gap.
        uint64 JoinedAtRest(int32 Kind,int32 Part);
        double LocalSupport(int32 Kind,int32 Part,FVector Direction);
        bool ClearFold(const FSwimmer& Pose,uint64 Changed,bool Rigid=false,int32* Obstructed=nullptr);
    }
}
struct FStrider
{
    FVector Lock=FVector::ZeroVector,From=FVector::ZeroVector,Goal=FVector::ZeroVector,At=FVector::ZeroVector;
    float Clock=1,Duration=1,Pitch=0,FromPitch=0,GoalPitch=0,Yaw=0,FromYaw=0,Activity=0,Skim=0,Pace=0;
    bool Down() const {return Clock>=Duration;}
};
struct FMachine
{
    FTransform Spine,Chest,Head;
    FTransform Femur[2],Tibia[2],Ankle[2],Shoulder[2],Elbow[2];
    FTransform Tool,LeftHand;
    FVector Knuckles=FVector::ZeroVector,Palm=FVector::ZeroVector;
    float Fingers[2]{},GripSink=0.f,LoadTransfer=0.f;
    double GripLean=1.;
    double WristPlane[2]{100.,100.},KneePlane=100.;
    FQuat UpperLocal[2]{FQuat::Identity,FQuat::Identity},LowerLocal[2]{FQuat::Identity,FQuat::Identity};
    FVector UpperRate[2]{},LowerRate[2]{},ChestRate=FVector::ZeroVector,NeckRate=FVector::ZeroVector;
    FQuat ChestLocal=FQuat::Identity,NeckLocal=FQuat::Identity;
    double AimCosine=1.,CrestClearance=0.,InsideArc=0.;
    // This drive position belongs to the accepted elbow. The operator
    // may still be calling for more travel while this arm is arrested.
    FVector PalmDrive=FVector::ZeroVector;
    bool PalmCommitted=false;
    bool Primed=false;
    // The carriage belongs to the accepted elbow, including sweep rollback.
    float GuideBank=0.f;

    FVector CutRoot=FVector::ZeroVector,CutTip=FVector::ZeroVector;
    FVector CutMateBase=FVector::ZeroVector,CutMate=FVector::ZeroVector;
    FVector HammerFace=FVector::ZeroVector,HammerAxis=FVector::DownVector;
    int32 SlicePass=0;
    double SlicePhase=0.;
    FVector Muzzle=FVector::ZeroVector,Bore=FVector::ForwardVector,Socket=FVector::ZeroVector;
    FVector Press(FVector Local) const {return Tool.TransformPosition(Local);}
    static int32 Ports(int32 Id){return Id==0?3:Id==1?2:1;}
    static double Channel(int32 Id,int32 Tube){
        if(Id==0)return Tube==0?0.:Tube==1?-3.09:3.09;
        if(Id==1)return Tube==0?-2.69:2.69;
        return 0.;
    }
    FVector Port(int32 Id,int32 Tube) const {
        return Muzzle+Elbow[0].TransformVectorNoScale(FVector(0.,Channel(Id,Tube),0.));
    }
    void Solve(const FSounding& S,float Dt=0.f);
};
struct FPendulum
{
    FVector Pos=FVector::ZeroVector,Rate=FVector::ZeroVector;
    void Follow(const FVector& Target,float Dt,double Frequency,double Damping);
};
// A point mass on a taut pair of crane falls. Direction and velocity are in world space.
struct FHookWeight
{
    FVector Axis=FVector::DownVector,V=FVector::ZeroVector;
    double Span=19.24, Mass=5100, Tension=0;
    void Swing(double Dt,FVector Air,FVector DeltaVelocity=FVector::ZeroVector);
};
struct FSteelLine
{
    // Alternating distance projection on a chain of cable elements.
    static constexpr int Links=28;
    FVector Node[Links+1]{},Old[Links+1]{};
    FVector Grip=FVector::ZeroVector,Hook=FVector::ZeroVector,HookV=FVector::ZeroVector;
    int32 Link=0;
    float Length=0,Load=0,Sent=0,Speed=0,Return=0,Overload=0;
    // The amount of line on the drum has finite take-up speed even
    // when the unstrained length changes abruptly on release.
    float PaidOut=0.f;
    bool Slipping=false;
    void DriveDrum(float Dt){
        PaidOut=FMath::FInterpConstantTo(PaidOut,Live?Length:0.f,Dt,410.f);
    }
    bool Live=false;
    FVector HeadAxis(FVector Socket) const;
    // Hook and Grip carry the tension at the animal's material point.
    // Shoe is the rigid fitting between that point and the exposed cable.
    struct FShoe
    {
        bool Set=false,Docked=false,Crew=false;
        FTransform Pose{FQuat::Identity,FVector::ZeroVector};
        FVector Root=FVector::ZeroVector,Eye=FVector::ZeroVector;
        // Deflection at a sliding contact with a second hull. Keep the
        // contact on a chain vertex to avoid cutting the supporting edge.
        FVector In=FVector::ZeroVector,Out=FVector::ZeroVector;
        FVector Sway[Links+1]{};
        FVector Bend=FVector::ZeroVector;
        // Additional bearing outside the guide while the free run bends back.
        FVector Rim=FVector::ZeroVector;
        int32 Bearing=2;
        int32 Guide=Links/2;
        double Slack=1.;
        double Span=0.;
        double Slide=0.;
        int32 ClampPart=-1,ClampId=-1;
        FTransform Local{FQuat::Identity,FVector::ZeroVector};

        // At a short outside turn, a taut lead can pin the winch hand
        // even after the distal bend has straightened. Inside one jaw
        // length, or on a slack line, let the normal docking path work.
        bool LoadedTurn(double Rear,double Paid)const
        {
            const double BearingSq=Rim.SizeSquared();
            return Span>Rear&&Span<3.*Rear&&Span>Paid&&BearingSq>1.54&&
                Bend.SizeSquared()<=1.54&&36.*BearingSq>Span*Span;
        }
    } Shoe;
    bool UsesFitting(const FVector& Socket) const
    {
        // The centre of tension can be inside the guide while the solid
        // jaws are still being seated against a moving hull.
        return Live&&(Shoe.Set||FVector::Distance(Hook,Socket)>.05);
    }
    // Taut path through the bearings from the most recent accepted
    // world state. Do not charge the spring for free catenary sag.
    double SeatedRun()const
    {
        if(!Shoe.Set||Shoe.Span<.15)return 0.;
        const auto Pivot=FMath::Lerp(Shoe.In,Shoe.Out,double(Shoe.Guide-1)/(Links-2))+Shoe.Bend;
        return FVector::Distance(Shoe.Root,Shoe.In)+Shoe.Rim.Size()+
            FVector::Distance(Shoe.In+Shoe.Rim,Pivot)+FVector::Distance(Pivot,Shoe.Out)+
            FVector::Distance(Shoe.Out,Shoe.Eye);
    }
    FTransform HeadPose(const FVector& Socket) const
    {
        if(Shoe.Set)return Shoe.Pose;
        const FVector Axis=HeadAxis(Socket);
        const double Nose=FMath::Min(1.2,FVector::Distance(Hook,Socket)*.5);
        return FTransform(FQuat::FindBetweenNormals(FVector::DownVector,Axis),Hook-Axis*Nose);
    }
    static FVector Along(const FShoe& Shoe,int32 I)
    {
        if(I<=0)return Shoe.Root;
        if(I>=Links)return Shoe.Eye;
        if(I==1)return Shoe.In;
        if(I==Links-1)return Shoe.Out;
        // Reserve the first and last elements for the gland and the eye.
        // The other nodes keep their order along the span under compression.
        if(!Shoe.Rim.IsNearlyZero()&&Shoe.Bearing>1&&Shoe.Guide>Shoe.Bearing&&I<=Shoe.Guide){
            if(I<=Shoe.Bearing)return Shoe.In+Shoe.Rim*(double(I-1)/(Shoe.Bearing-1));
            const auto Pivot=FMath::Lerp(Shoe.In,Shoe.Out,double(Shoe.Guide-1)/(Links-2))+Shoe.Bend;
            return FMath::Lerp(Shoe.In+Shoe.Rim,Pivot,double(I-Shoe.Bearing)/(Shoe.Guide-Shoe.Bearing));
        }
        const double U=double(I-1)/(Links-2);
        const double Support=I<Shoe.Guide?double(I-1)/(Shoe.Guide-1):double(Links-1-I)/(Links-1-Shoe.Guide);
        return FMath::Lerp(Shoe.In,Shoe.Out,U)+Shoe.Sway[I]*Shoe.Slack+Shoe.Bend*Support;
    }
    FVector Exposed(int32 I,const FVector& Socket) const
    {
        if(Shoe.Set)return Along(Shoe,I);
        return I<=0?Socket:I>=Links?Hook:Node[I];
    }
    double WireSpan(const FVector& Socket)const
    {
        return Shoe.Set?Shoe.Span:FVector::Distance(Socket,Hook);
    }
    void Reset(const FVector& Socket);
    void Integrate(const FVector& Socket,float Dt);
};
struct FFlight
{
    FVector Origin=FVector::ZeroVector,At=FVector::ZeroVector,Velocity=FVector::ZeroVector;
    float Elapsed=0,Strength=0;
    bool Flying=false,Wet=false;
    float Submerged=0.f,Delay=0.f;
    bool Pending()const{return Flying||Delay>0.f;}
};
struct FDynamics
{
    FSwimmer Animal;
    FOperatorMotion Motion;
    FMachine Machine;
    FWaterLoad MechWater,BeastWater;
    // Read-only positions of the other two physical rigs during one
    // formation slice. Never accumulated or transferred with a target.
    FVector CrossingPilots[2]{};
    int32 CrossingCount=0;
    // One temporary view per tactical slice. The other two hands can
    // hold different parts, or lift the same creature together. Do not
    // copy this view to a target when the player changes lock.
    struct FTeamGrip {
        uint8 Part[2]={FSwimmer::Count,FSwimmer::Count};
        bool Lifting=false,SameTarget=true;
    } TeamGrip;
    uint64 PinnedParts()const{
        static_assert(FSwimmer::Count<=64);
        uint64 Pins=0;
        const int32 OwnPart=Motion.HeldPart;
        if(TeamGrip.SameTarget&&OwnPart>=0&&OwnPart<Animal.Num)Pins=uint64(1)<<OwnPart;
        for(uint8 Index:TeamGrip.Part)if(Index<Animal.Num)Pins|=uint64(1)<<Index;
        return Pins;
    }
    bool Hoisted()const{
        return TeamGrip.Lifting||(TeamGrip.SameTarget&&Motion.ImpactArmed&&
            Motion.HeldPart>=0&&Motion.HeldPart<Animal.Num);
    }
    FStrider Feet[2];
    FPendulum Carrier,Seat,Buoy;
    FTransform PreviousHull{FQuat::Identity,FVector::ZeroVector};
    // Seconds of accepted flooding, independent of menu/render timing.
    double FloodTime=0.;
    void SettleFinal(FSounding& S,float Dt);
    void Flood(const FSounding& S,float Dt);
    // Physical state on this machine, independent of its current opponent.
    // Damper axes: compression, lateral shock and yaw torque. Hand axes:
    // carried load, sideways pull and outboard moment about the pelvis.
    FPendulum Damper,Hand;
    FVector GripDemand=FVector::ZeroVector;
    float HeelLoad=0.f;
    // Post-pose separation for this tick, in metres. Includes pressure
    // transferred through another actor when caught between two hulls.
    FVector PilotCorrection=FVector::ZeroVector,AnimalCorrection=FVector::ZeroVector,BoatCorrection=FVector::ZeroVector;
    int32 ContactSteps=0;
    // Contributors to the last ship constraint, before separation.
    // Bits 0..2 denote pilots. Bits 3..5 denote creatures.
    uint8 FerryLoadMask=0;
    bool Seated=false;
    // Store the accepted, visible pose for each individual rigid member.
    // Newly deployed pieces have no previous interval to interpolate.
    uint64 VisiblePrevious=0;
    FTransform LastDisplay[FAbyssBind::Capacity];
    struct FSlidePositions{
        int32 Tool=-1;
        float Stroke=0,Edge=0,Recoil=0,Travel=0,Dart=0;
        bool Received=false;
    } LastSlide;
    int32 Arrests=0;
    int32 GuideArrests=0,GuideFails=0;
    float PressureTime[3]{};
    float PassageLoad[3]{};
    float ShroudPhase[2]{},AuxiliaryPhase[2]{};
    // One-based indices into LastDisplay, scoped to this solved step.
    // The three frames use different hull fittings in the same slots:
    // M01 flaps 0..9, M02 cowling 10, M03 vanes 0/1 and gimbals 2/3.
    uint8 SeatedPitch[11]{},PitchFrame=0;
    // Each cassette is parented to ToolP. Slots 0..4 are the rotating
    // coils, 5 the receiver, 6 the outer slide, 7 the middle slide.
    // A seated link is one-based. Bit 7 requests one recovery step.
    // RackZero is local rest Z in metres, captured only on actual contact.
    uint8 SeatedRack[8]{},ToolFrame=0;
    bool FollowNozzles=false;
    float RackZero[8]{};
    float DartLimit=-1.f;
    // Fully seated at the top of the guide. Never a visibility flag.
    bool DartStowed=false;
    // A near-docked rigid dart can be arrested on a moving forearm
    // before the last two metres of its approach are clear.
    bool WaitingAtGuide=false,RackBlocked=false;
    // Keep a stowed cannon hand in its receiver until the opening is
    // clear. Transient per trial, never used to withdraw an active palm.
    bool PalmInterlock=false;
    FTransform GuideApproach{FQuat::Identity,FVector::ZeroVector};
    void AdvanceDart(const FSounding& S,float Dt);
    int32 ArmStops=0,BodyStops=0;
    int32 MachinePart=-1,AnimalPart=-1;
    float Slip=0.f;
    FQuat StartUpper[2]{FQuat::Identity,FQuat::Identity},StartLower[2]{FQuat::Identity,FQuat::Identity};
    float BoreHold=0.f;
    FMachine StartMachine;
    FStrider StartFeet[2];
    FVector StartPilot=FVector::ZeroVector;
    float StartHipYaw=0.f,StartDrum=0.f,SeatRecovery=0.f;
    void StallHips(){
        // The seat, both knees and the base servo share a bearing.
        // Prevent a hidden yaw debt when the displayed seat is stopped.
        Motion.HipYaw=StartHipYaw;
        Motion.HipRate*=.48f;
        SeatRecovery=.18f;
    }
    void RememberArms(){
        for(auto& Pin:SeatedPitch)Pin=(Pin&&FollowNozzles)?uint8(Pin|128u):0;
        for(auto& Pin:SeatedRack)if(Pin)Pin|=128u;
        StartMachine=Machine;StartPilot=PreviousPilot;StartHipYaw=Motion.HipYaw;
        for(int32 I=0;I<2;++I)StartFeet[I]=Feet[I];
        for(int32 I=0;I<2;I++){StartUpper[I]=Machine.Shoulder[I].GetRotation();StartLower[I]=Machine.Elbow[I].GetRotation();}
    }
    FSteelLine Line;
    FFlight Shot,Wing[2];
    FFlight& Round(int32 I){check(I>=0&&I<3);return I==0?Shot:Wing[I-1];}
    const FFlight& Round(int32 I)const{check(I>=0&&I<3);return I==0?Shot:Wing[I-1];}
    bool InFlight()const{return Shot.Pending()||Wing[0].Pending()||Wing[1].Pending();}
    float PulsePhase=0.f;
    int32 Conductions=0,Bursts=0;
    uint8 Struck=0;
    bool GroupFire=false;
    static double ExitSpeed(int32 Id,float Strength){
        return Id==0?346.+142.*Strength:Id==1?133.+43.*Strength:781.+281.*Strength;
    }
    static double TetherSpeed(int32 Id){return Id==0?417.:Id==1?303.:478.;}
    int32 Fly(FSounding& S,float Dt,const FSwimmer* Before,FSounding** Participants=nullptr);
    void ReleaseRound(FSounding& S,int32 Tube);
    FVector PreviousPilot=FVector::ZeroVector, LastVelocity=FVector::ZeroVector;
    FVector Reaction=FVector::ZeroVector,Contact=FVector::ZeroVector,BodyRate=FVector::ZeroVector;
    float Trigger=0,Haul=0,Depth=0,VerticalSpeed=0,Pitch=0,PitchRate=0,Roll=0,RollRate=0;
    float Pending=0,ShotPower=0,ShipImpulse=0;
    float RailBack=0,FireWait=0,ThrowWait=0;
    float Tumble=0,TumbleSide=1;
    bool Obstructed=false,BladeBlocked=false;
    FVector ShipV=FVector::ZeroVector,Wake=FVector::ZeroVector;
    float Stroke=0,Landing=0,BladeResist=0,BladeStop=0,HammerResist=0,Crush=0;
    float HullYaw=180,OldYaw=0,GroundSpeed=0,TurnRate=0,Heave=0,LastLength=0;
    int32 Next=0,SwordHits=0,HammerHits=0,RailHits=0,WaterHits=0,WallHits=0;
    FBlow LastContact,LastDamage,PendingPalm;
    float ClosingTime=0.f;
    void ContinueReach(){
        // The palm was moved before its latch could seat. Keep only
        // the time still available on the original closing stroke.
        const float Remaining=ClosingTime;
        ReleaseGrip(0.f);
        Motion.GrabWindow=Remaining;
    }
    bool InAir=false, Ready=false,Fire=false,Throw=false,Splashed=false,HammerWet=false,PulseHit=false;
    void Initialize(FSounding& S);
    void Step(FSounding& S,float Dt,bool Follower=false,const FSwimmer* GrabStart=nullptr);
    void StepEnemy(FSounding& S,float Dt);
    void FeetOnDeck(FSounding& S,float Dt);
    void Command(FSounding& S,FOrder& Order,float Dt);
    void Propel(FSounding& S,FVector Choice,float Power,float Dt);
    void HandleGrip(FSounding& S,float Dt,const FMachine& Last,const FSwimmer& Before);
    void ReleaseGrip(float Lockout=0.f);
    void Rebound(FSounding& S,float Amount,bool Deflected);
    void Settle(FSounding& S,float Dt);
    void SurfaceMotion(FSounding& S,float Dt);
    void VerticalMotion(FSounding& S,float Dt);
    void ContactMotion(FSounding& S,float Dt,bool StageOnly=false);
    void Hull(FSounding& S,float Dt);
    void PushHull(const FSounding& S,FVector Point,FVector Kick);
    bool Structures(const FSounding& S,const FVector& A,const FVector& B,double Radius,FBlow& Result)const;
    void Deflect(FSounding& S,const FBlow& Hit,float Strength,int32 Weapon=-1,int32 Tube=0);
    void TrackBore(const FSounding& S,float Dt);
    void FireControl(FSounding& S,float Dt,const FSwimmer& Before);
    void Grapnel(FSounding& S,float Dt,const FSwimmer& Before);
    void LatchGrapnel(FSounding& S,int32 Part,const FVector& Local,const FVector& Normal,const FVector& Along);
    void Strike(FSounding& S,float Dt,const FMachine& Last,const FSwimmer& Before);
    void EnemyContact(FSounding& S,float Dt,const FMachine& Last,const FSwimmer& Before);
};
namespace OceanState
{
    // Positive charted depth in metres below mean sea level. At.Z is ignored.
    double WaterDepth(FVector At);
    bool CanPlunge(const FSounding& S,FVector Target);
    FVector DiveCourse(const FSounding& S,FVector Desired,bool Rising);
    FVector SurfaceCourse(const FSounding& S,FVector Desired,float Response);
    FVector BankSteer(const FSounding& S,FVector Correction);
    double SwimClearance(int32 Kind,FVector At,FVector& Inward);
    double Height(const FSounding& S,FVector At,bool Detailed=true);
    FVector Current(const FSounding& S,FVector At);
    float SignificantHeight(const FSounding& S);
    double SeaWind(float Time);
    float WaveScale(const FSounding& S);
}
