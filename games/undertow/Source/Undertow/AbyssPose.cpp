#include "Sounding.h"
#include "JointSolve.h"

void FAbyssBind::Classify(int32 I,const FString& Name)
{
    using Part=EAbyssPart;
    struct FLabel {const TCHAR* Prefix;Part Role;};
    static const FLabel Map[]={
        {TEXT("Body"),Part::Body},{TEXT("Neck"),Part::Neck},{TEXT("Head"),Part::Head},
        {TEXT("Maw"),Part::Maw},{TEXT("Tongue"),Part::Tongue},{TEXT("Fore"),Part::Fore},
        {TEXT("Wrist"),Part::Wrist},{TEXT("Paw"),Part::Paw},{TEXT("Hind"),Part::Hind},
        {TEXT("Hock"),Part::Hock},{TEXT("Heel"),Part::Heel},{TEXT("Tail"),Part::Tail},
        {TEXT("Fluke"),Part::Fluke},{TEXT("Fin"),Part::Fin},{TEXT("Fan"),Part::Fan},
        {TEXT("Hook"),Part::Hook},{TEXT("Thumb"),Part::Thumb},{TEXT("Palp"),Part::Palp},
        {TEXT("Leg"),Part::Leg},{TEXT("Knee"),Part::Knee},{TEXT("Shin"),Part::Shin},
        {TEXT("Toe"),Part::Toe},{TEXT("Shell"),Part::Shell}};
    Side[I]=Name.EndsWith(TEXT("S"))?1:Name.EndsWith(TEXT("P"))?-1:0;
    for(const auto& Entry:Map)if(Name.StartsWith(Entry.Prefix)){
        Role[I]=Entry.Role;
        if(Role[I]==Part::Head)Head=I;
        if(Role[I]==Part::Maw)Mouth=I;
        if(Role[I]==Part::Tail||Role[I]==Part::Neck){
            if(Name.Len()>4)Order[I]=FMath::Clamp(int32(Name[4]-'A'),0,9);
        }else if(Side[I]&&Name.Len()>=4){
            const auto Last=Name[Name.Len()-2];
            if(Last>='1'&&Last<='3')Order[I]=Last-'1';
        }
        break;
    }
}

namespace Abyss
{
    using Part=EAbyssPart;
    using namespace TideIK;
    // Swing a link about its pivot without adding stretch. Only the dip angle
    // changes, so a broad lateral wave can still sweep across a shoal.
    static FQuat Raise(FVector V,double Height)
    {
        const double Radius=V.Size();
        if(Height<=V.Z||Radius<.01)return FQuat::Identity;
        const double Z=FMath::Min(Radius*.97,Height);
        const double R=FMath::Sqrt(FMath::Max(0.,Radius*Radius-Z*Z));
        return Align(V,V.GetSafeNormal2D()*R+FVector::UpVector*Z);
    }
    // K01 carries its weight on paired lateral elbows. While the foot is
    // pinned the torso may yaw past the old footprint. Keep the upper arm
    // outside the ribs and the knee ahead of the tail socket, letting the
    // lower link take the extra reach. This is a rotation on the joint
    // sphere, so the wrist, collision mesh and rendered pin stay coincident.
    static FQuat Abduct(const FQuat& Body,const FQuat& Upper,FVector Bone,double Side,bool Hind,double Load)
    {
        const FVector V=Body.Inverse().RotateVector(Upper.RotateVector(Bone));
        const double Radius=Bone.Size();
        const double Y=Radius*(Hind?.640+.155*Load:.637);
        const double XLimit=Radius*(Hind?.145-.097*Load:.366);
        const double X=FMath::Clamp(V.X,-XLimit,XLimit);
        const double Span=FMath::Sqrt(FMath::Max(.01,Radius*Radius-X*X));
        const FVector Plane=FVector(0.,V.Y,V.Z).GetSafeNormal(1.e-8,FVector::DownVector)*Span;
        FVector Aim(X,Plane.Y,Plane.Z);
        const double Out=FMath::Clamp(Aim.Y*Side,Y,Radius*(Hind?.814:.925));
        if(Aim.Y*Side!=Out||Aim.Z>0.){
            Aim.Y=Side*Out;
            Aim.Z=-FMath::Sqrt(FMath::Max(.01,Span*Span-Out*Out));
        }
        const FQuat Corrected=(Align(Body.RotateVector(V),Body.RotateVector(Aim))*Upper).GetNormalized();
        const FQuat Plain=(Body*Align(Bone,Aim)).GetNormalized();
        return FQuat::Slerp(Plain,Corrected,Hind?.24:.27);
    }
    static FQuat ShoalTail(const FSwimmer& A,int32 I,const FVector& Joint,const FQuat& Free,double Planted,double Depth)
    {
        const auto& B=*A.Bind;
        const bool Coil=A.Variant==1;
        if(Planted<=0.||(Coil&&B.Order[I]>4))return Free;
        // Let the elevated fin and its two unsupported links pitch and roll.
        // On the trunk, propagate yaw but unload pitch by the next bearing.
        FQuat Supported=(Align(Free.RotateVector(FVector::UpVector),FVector::UpVector)*Free).GetNormalized();
        if(I+1<A.Num&&B.Parent[I+1]==I){
            const FVector ToNext=Supported.RotateVector(B.Local[I+1]);
            // While surfacing there is no foothold yet. The reference plane
            // rises with the swimmer instead of levering the tip upward from
            // the full depth of a dive in one simulation step.
            const double Bed=FTideFrame::Floor+18.+B.Rest[I+1].Z+.28+FMath::Min(0.,Depth);
            Supported=(Raise(ToNext,Bed-Joint.Z)*Supported).GetNormalized();
        }
        FQuat Result=FQuat::Slerp(Free,Supported,Planted);
        if(!Coil&&B.Order[I]==0){
            // Let the first caudal joint follow the pelvis during re-entry.
            // Levelling it against the sea would turn it into the back legs.
            const FQuat Root=A.Link[0].GetRotation();
            const double Cone=FMath::DegreesToRadians(10.);
            const double Offset=Root.AngularDistance(Result);
            if(Offset>Cone)Result=FQuat::Slerp(Root,Result,Cone/Offset);
        }
        return Result;
    }
    // A ribbed shank pivots freely toward the footprint, but the shell
    // collar restricts roll around the link. Remove only the surplus axial
    // component, keeping the distal pin in exactly the requested direction.
    static FQuat Collar(const FQuat& Parent,const FQuat& Goal,const FVector& ToChild,double Degrees)
    {
        const FQuat Local=(Parent.Inverse()*Goal).GetNormalized();
        const FVector Axis=ToChild.GetSafeNormal();
        const double Projected=FVector(Local.X,Local.Y,Local.Z)|Axis;
        if(FMath::Abs(Projected)<=FMath::Abs(Local.W)*FMath::DegreesToRadians(.5*Degrees))return Goal;
        const double Angle=2.*FMath::Atan2(Local.W<0.?-Projected:Projected,FMath::Abs(Local.W));
        const double Limit=FMath::DegreesToRadians(Degrees);
        if(FMath::Abs(Angle)<=Limit)return Goal;
        return (Goal*FQuat(Axis,FMath::Clamp(Angle,-Limit,Limit)-Angle)).GetNormalized();
    }
    // The unrestricted two-link solution can outrun either hinge. At contact,
    // spend part of the same angular budget on vertical clearance first. The
    // path back toward the maximum elevation stays inside each slew cone.
    static FQuat ApproachPlane(FQuat Prior,FVector Rest,double Step,bool RaiseFoot)
    {
        const FVector Axis=Prior.RotateVector(Rest).GetSafeNormal();
        const FQuat Up=Align(Axis,RaiseFoot?FVector::UpVector:FVector::DownVector);
        const double Distance=Up.AngularDistance(FQuat::Identity);
        const FQuat Angle=Distance>Step?FQuat::Slerp(FQuat::Identity,Up,Step/Distance):Up;
        return (Angle*Prior).GetNormalized();
    }
    static void Brace(const FQuat* Previous,int32 Base,int32 Mid,double Dt,const FVector& Upper,
                      const FVector& Lower,double Minimum,FQuat& A,FQuat& B,bool Loaded)
    {
        const double Z=A.RotateVector(Upper).Z+B.RotateVector(Lower).Z;
        const bool RaiseFoot=Z<Minimum-.001;
        if(!RaiseFoot&&(!Loaded||Z<Minimum+.005))return;
        if(!Previous){
            // A spawn already in a loaded stance has no previous slew cone.
            // Preserve the upper clearance and take vertical slack at the ankle.
            const FVector V=B.RotateVector(Lower);
            const double Target=Minimum+.002-A.RotateVector(Upper).Z;
            const FQuat Turn=RaiseFoot?Raise(V,Target):Raise(-V,-Target);
            B=(Turn*B).GetNormalized();
            return;
        }
        // Each hinge stays inside its previous angular cone. During a
        // support change, first spend spare swing on bearing height. The
        // nominal footprint can follow during the next unloaded interval.
        const FQuat H=ApproachPlane(Previous[Base],Upper,Dt*5.1,RaiseFoot);
        const FQuat K=ApproachPlane(Previous[Mid],Lower,Dt*5.6,RaiseFoot);
        const double Clearance=H.RotateVector(Upper).Z+K.RotateVector(Lower).Z-Z;
        if((RaiseFoot?Clearance:-Clearance)<=.0001)return;
        double U=FMath::Min(1.,(Minimum-Z+.004)/Clearance);
        if(!RaiseFoot){
            // Arc height is nonlinear near full extension. Bound the last
            // fraction of travel rather than pushing the toe through the bed.
            double Lo=0.,Hi=U;
            for(int32 I=0;I<7;I++){
                const double T=I?.5*(Lo+Hi):Hi;
                const double Y=FQuat::Slerp(A,H,T).RotateVector(Upper).Z+FQuat::Slerp(B,K,T).RotateVector(Lower).Z;
                if(Y<Minimum+.001)Hi=T;
                else{Lo=T;if(!I)break;}
            }
            U=Lo;
        }
        A=FQuat::Slerp(A,H,U);
        B=FQuat::Slerp(B,K,U);
    }
    // Relative targets. The root starts a movement, short links follow, the
    // travelling wave in the distal tail or frill ends the gesture last.
    struct FIntent
    {
        int32 Kind;
        bool Single;
        double Beat,Time,Speed,Doublet,Chase,Roll,Teeth,Rear,Hook,Side,Dive,Leap,Stagger,Hit,Sink,Song,Turn,Brace,SweepOpen,Cut,Setback,Retrieval,Opening,FairleadArc;
        explicit FIntent(const FSounding& S,double Phase)
        {
            Kind=S.BeastId;
            Single=!S.Formation&&!S.TacticalSlice;
            Beat=Phase;
            Time=S.Clock;
            const double P=S.MoveRatio();
            Speed=FMath::Clamp(S.FoeV.Size2D()/22.,0.,1.);
            Doublet=FMath::Sin(Beat);
            Chase=S.Move==ELeviathan::Rush?Ramp(0,.29,S.MoveTime):0.;
            Side=S.WakeMemory.Side(S.Pattern);
            Roll=FMath::Sin(Time*1.9+.3);
            const bool Bite=S.Move==ELeviathan::Bite;
            const bool Swipe=S.Move==ELeviathan::Rake;
            const bool Burst=S.Move==ELeviathan::Breach;
            Song=S.Move==ELeviathan::Ring?Ramp(0,.66,P):0.;
            Teeth=Bite?Window(.004,.4,.79,.938,P):Burst?Window(.18,.72,.86,.978,P):.62*Song;
            Rear=Bite?Window(.01,.59,.6,.806,P):Swipe?Window(.04,.49,.55,.735,P):0.;
            // Load the arm on the outside, pass the shoulder line once and
            // recover before the body turns back. Let the heavy right chela
            // lag the short left shear; the frilled hunter leads with its neck.
            Brace=S.Move==ELeviathan::Ring?1.:0.;
            Hook=Retrieval=SweepOpen=Opening=Cut=Setback=0.;
            // A flared fairlead can reach the long right chela before the
            // torso arrives. Open the wrist for the excess over its 29 m
            // neutral throat, then close only on the active cutting pass.
            const auto& Chassis=S.Frame();
            const double Width=Chassis.Wrist.Y+FMath::Abs(Chassis.Fairlead.Y);
            const double Beam=Kind==2?FMath::Clamp(Width-29.,0.,7.):0.;
            FairleadArc=.49*Beam*Brace;
            if(Swipe){
                const bool Right=Side>0.;
                const double Shoulder=Kind==2?(Right?.677:.607):(Right?.625:.565);
                Hook=Kind==1?Ramp(.54,.878,P):Ramp(Shoulder,.89,P);
                Retrieval=S.ImpactDone?1.:Ramp(.846,.979,P);
                SweepOpen=1.;
                Opening=1.-Ramp(.04,.24,P);
                if(Kind==0){
                    Cut=Window(Right?.689:.578,Right?.814:.752,.85,.94,P);
                    Setback=12.05+2.35*(1.-Ramp(.08,.42,P))-2.1*Ramp(.75,.86,P);
                }else if(Kind==2){
                    Cut=Window(Right?.733:.662,Right?.844:.814,.85,.94,P);
                    FairleadArc=Right?Beam*Window(.28,.56,.71,.82,P):0.;
                    Setback=(Right?11.1:10.1)+4.4*Hook;
                }
            }
            Turn=Bite?Ramp(.59,.847,P):Burst?Window(.39,.69,.766,.931,P):0.;
            Dive=S.Move==ELeviathan::Plunge?Ramp(0,.27,P):0.;
            Leap=Burst?Window(.28,.69,.79,.991,P):0.;
            Stagger=S.Move==ELeviathan::Exposed?Window(0,.37,S.MoveSpan*.68,S.MoveSpan,S.MoveTime):0.;
            Hit=S.LastHit;
            Sink=S.Move==ELeviathan::Sunk?Ramp(0,1,P):0.;
            Roll*=1.-.97*Sink;Doublet*=1.-.97*Sink;
        }
        FRotator Joint(const FAbyssBind& B,int32 I)const
        {
            const double S=B.Side[I],J=B.Order[I];
            const double Phase=Beat+(S<0?PI:0.);
            const double Drift=1.-.97*Sink;
            const double Wave=Drift*FMath::Sin(Phase);
            const double Front=Wave*Speed,Up=FMath::Max(0.,FMath::Cos(Phase))*Speed;
            const double Flutter=Drift*FMath::Sin(Time*2.36+J*.72+.31*S);
            const double Sweep=(Side==S?1.:.19);
            // A real impact releases the loaded distal links immediately.
            // The shoulder and chest continue through their damped arc.
            const double Claw=Hook*Sweep*(Kind==1&&Side==S?1.-.82*Retrieval:1.);
            const double Tuck=Rear*Sweep;
            const double Reach=Side==S?Cut*(1.-.91*Retrieval):0.;
            const double Shelter=S>0.?Opening:0.;
            const double Spread=Kind==2?(SweepOpen-Reach):0.;
            const double Jaw=1.-Teeth;
            const double Fold=Chase+Dive+Sink;
            const double Stab=Turn+.45*Chase;
            const double Snarl=3.8*Hit+6.51*Stagger;
            // The opposite chela counterbalances the roll. Raise it over
            // the leading walking leg before the loaded side pushes off.
            const double Guard=Kind==2?Ramp(0.,.38,Tuck+Claw+Stab+.8*Dive+4.1*Sink+Stagger):0.;
            const double Counter=Kind==2?Hook*(1.-Sweep)+.67*Ramp(0.,.12,Sink):0.;
            const double Retract=Kind==2&&S<0.?3.6*Hook*(1.-Sweep):0.;
            switch(B.Role[I]){
            case Part::Neck:
                if(Kind==1){
                    const double Serpent=Drift*FMath::Sin(Beat*.87-J*.82);
                    return {3.*Flutter+4.7*Rear-11.6*Turn+5.*Song-9.*Dive+6.*Leap-4.*Stagger,
                        (.58+.083*J)*(6.*Serpent+Side*(8.*Rear-15.*Hook)),2.17*Serpent+1.38*Flutter};
                }
                return {2.5*Roll+7.*Rear-5.*Turn+6.*Teeth-4.*Stagger+1.9*Hit,
                        3.*Doublet+Side*(7.3*Rear-10.2*Hook),-3.3*Roll+Side*(4.25*Hook-7.4*Rear)};
            case Part::Head:
                if(Kind==2)return {FMath::Clamp(1.1*Flutter-5.2*Turn-4.1*Stagger+2.*Rear,-8.,2.6),
                    FMath::Clamp(1.2*Doublet+Side*(2.7*Rear-2.9*Hook),-4.5,4.5),.37*Flutter};
                return {1.81*Flutter+Rear*4.-Turn*7.+Teeth*8.-Stagger*13.+6.4*Hit-8.*Sink,
                    -1.66*Doublet+Side*(Rear*4.3-Hook*4.1)+Hit*S,-1.9*Flutter+Side*(7.*Stagger-3.*Hook)};
            case Part::Maw:
            {
                const auto& Spec=FAbyssProfile::For(Kind);
                const double Close=Spec.JawClose;
                const double Open=Spec.JawOpen;
                const double Lower=FMath::Lerp(Open,Close,Jaw)-Snarl*.31-2.1*Song-4.7*Sink;
                return {FMath::Clamp(Lower-.51*(1.+Roll),Open,Close),0.,0.};
            }
            case Part::Tongue:
                // The short K01 tongue rests on the inner jaw. A negative
                // pitch drives its tip through the teeth when the mouth closes.
                if(Kind==0)return {4.1*Teeth+.96*(1.+Flutter),(1.3+.8*Teeth)*Roll,0.};
                return {4.*Teeth+2.2*Flutter-2.4*Jaw,2.91*Roll,0.};
            case Part::Tail:case Part::Fluke:
            {
                const double Lag=Beat*.76-.69*J;
                const double Amplitude=Drift*((Kind==1?10.3:6.7)+2.34*Speed);
                return {2.9*Drift*FMath::Cos(Lag)+3.67*Dive-3.2*Leap+1.51*Hit,
                    (Kind==0&&J==0?.16:1.)*(Amplitude*FMath::Sin(Lag)*(1.-.54*Sink)+Side*(3.01*Hook-2.76*Rear)),
                    4.55*Drift*FMath::Cos(Lag-.52)+1.44*Stagger};
            }
            case Part::Fore:
                if(Kind==0)return {13.*Front+10.4*Up+22.*Tuck+29.*Claw+8.*Leap-11.*Dive,
                    S*(15.*Tuck-21.*Claw+2.98*Front),S*(4.*Front+6.*Tuck+9.*Claw)};
                if(Kind==1)return {7.*Wave+9.*Tuck+23.*Claw-8.*Fold,
                    S*((S>0.?-9.:-4.)-6.*Tuck-20.*Claw-9.*Stab-8.*Fold), S*(3.*Roll-2.*Tuck-4.*Leap)};
                // K03 has a long crusher to starboard and a shorter port shear.
                // Lift the massive right claw, fold in, and let the body follow.
                return {1.1*Guard+1.4*Counter+(4.2-2.5*Guard)*Front+Tuck*(S>0.?3.:2.)+1.6*Claw-2.*Stagger+1.*Stab,
                    S*(4.8*Guard+1.3*Counter+.6*Tuck+1.3*Claw-.8*Stab),S*(-2.*Guard-5.*Counter-3.*Dive-8.*Ramp(0.,.1,Sink)+(3.1-1.6*Guard)*Flutter-.6*Claw)};
            case Part::Wrist:
                if(Kind==2){
                    const double Lift=Tuck*5.-Claw*1.5+(1.74-.64*Guard)*Wave+1.7*Stab+Retract;
                    const double FoldOut=(S>0.?24.:10.)*Spread-19.*Shelter+21.5*Brace+(S>0.?3.*FairleadArc:0.);
                    return {Lift+4.4*Spread+4.*Guard+6.*Counter-5.6*Shelter,
                        S*(Tuck*3.-Claw*5.+FoldOut-(S>0.?1.:15.)*Reach),S*Claw*1.5};
                }
                return {-5.*Front+4.3*Up+9.*Tuck-12.*Claw+9.*Leap,S*(7.*Tuck-15.*Claw-5.*Stab+(Kind==0?10.*SweepOpen-(S>0.?18.:23.)*Reach:0.)),S*(3.*Wave-8.*Claw)};
            case Part::Paw:
                if(Kind==2)return {Tuck*3.7-Claw*4.+1.7*Wave-Retract,S*(-3.*Claw-1.8*Stab+(S>0.?29.:22.)*Spread+21.*Brace-6.*Reach),S*4.1*Claw};
                return {4.*Wave-9.*Up-12.*Tuck+2.3*Stab, S*(-3.*Front-9.*Claw+(Kind==0?14.*SweepOpen-23.*Reach:0.)),S*(7.*Claw-4.*Tuck)};
            case Part::Hind:return {-11.*Front+7.2*Up-9.*Leap,S*2.23*Wave,S*(-5.1+3.82*Front+3.96*Dive)};
            case Part::Hock:return {-7.*Up+9.*Front-11.*Leap,S*3.12*Wave,-S*4.1*Front};
            case Part::Heel:return {4.2*Front-7.8*Up+6.*Leap,-S*3.*Front,0.};
            case Part::Fin:return {2.*Flutter+2.1*Hit,S*(-2.+.8*Fold-2.*Song-2.*Teeth),-S*((S>0.?7.2:8.9)+3.5*Flutter+1.8*Fold)};
            // The longer right gill turns away from the planted forearm
            // as the neck lengthens. The root stays fixed to the skull.
            case Part::Fan:return {2.*Flutter,S*(-4.+2.5*Fold+2.4*Wave),-S*(5.8+2.2*Flutter+3.*Song+1.5*Teeth+(Single&&Kind==1&&S>0.?3.1*Teeth:0.))};
            case Part::Hook:return {8.*Rear-19.*Claw,S*(18.*Tuck-13.*Claw-8.*Stab+2.1*Flutter),0.};
            case Part::Thumb:return {-8.*Rear+11.*Claw,S*(14.*Claw-11.*Tuck),S*4.2*Flutter};
            case Part::Palp:return {7.*Flutter+9.*Teeth,S*(2.91*Wave+3.2*Song),-S*.98*Roll};
            case Part::Shell:return FRotator::ZeroRotator;
            case Part::Leg:case Part::Knee:case Part::Shin:case Part::Toe:
            {
                const double Gait=Phase+J*2.094;
                const double Walk=FMath::Sin(Gait)*Speed;
                const double High=FMath::Max(0.,FMath::Cos(Gait))*Speed;
                // Roll the first coxa clear of the wide right chela. The
                // downstream bearing solve keeps the loaded toe planted.
                const double FoldKnee=Single&&J==0.&&S>0.?16.*SweepOpen+12.*Opening:0.;
                if(B.Role[I]==Part::Leg)return {4.*Walk-(J==0.?3.1:0.),S*((J==0.?2.:0.)-11.*Walk),S*(5.2*High+5.*Stagger+FoldKnee+(J==1.?4.:J==0.?18.+4.*Dive+12.*Ramp(0.,.12,Sink):0.))};
                if(B.Role[I]==Part::Knee)return {-4.*Walk,-S*4.*Walk,S*(-12.*High-5.4*Stagger+4.*Dive)};
                if(B.Role[I]==Part::Shin)return {6.6*Walk,0.,S*(7.4*High+4.6*Stagger)};
                return {-7.*Walk,0.,-S*8.2*High};
            }
            default:return FRotator::ZeroRotator;
            }
        }
    };
}

// Raise the hand and all its attachments as a unit. K03's shoulder lies
// below the shell lip, so its wrist must take the lift. Rotating at the
// shoulder would pull the cuff through the mantle as the carapace rolls.
static void LiftLowArms(FSwimmer& A,double Weight,const FQuat* Previous=nullptr,double Dt=0.,bool Packed=false)
{
    using Part=EAbyssPart;
    const auto& B=*A.Bind;
    const double Bed=FTideFrame::Floor+.10;
    for(int32 I=1;I<A.Num;++I){
        const auto Role=B.Role[I];
        if(A.Variant==1?Role!=Part::Hook:Role!=Part::Paw)continue;
        FVector Low;
        int32 Shoulder=I;
        while(Shoulder>0&&B.Role[Shoulder]!=(A.Variant==2?Part::Wrist:Part::Fore))Shoulder=B.Parent[Shoulder];
        if(Shoulder<=0)continue;
        const FVector Pivot=A.Link[Shoulder].GetLocation();
        // The second pass handles alternate teeth on a broad palm. Recheck
        // against the bed itself so a float epsilon cannot retrigger it.
        const double Band=A.Variant==0?FTideFrame::Floor-.001:Bed;
        for(int32 Pass=0;Pass<2&&Carapace::Below(A,I,Band-.05*Pass,Low);++Pass){
            FQuat Swing=FQuat::Slerp(FQuat::Identity,Abyss::Raise(Low-Pivot,Bed-Pivot.Z),Weight);
            // The walking plane also spans deep channels. A blocked arm may be
            // several metres below that plane when a body restraint releases.
            // Recover along one arc for the entire chain. Its real clearance,
            // not the nominal waterline, decides when full lift is mandatory.
            if(Previous&&Dt>0.){
                double Fraction=1.;
                for(int32 K=I;K>=Shoulder;K=B.Parent[K]){
                    const auto Q=A.Link[K].GetRotation();
                    // Below the waterline, the long hooks carry more water.
                    // Keep the existing hard clearance check on a shelf.
                    const double LiftRate=Packed&&A.Variant==1&&A.Altitude<-.12f?3.65:6.15;
                    const double Bound=FMath::Max(LiftRate*Dt,Previous[K].AngularDistance(Q));
                    auto Outside=[&](double U){
                        const auto To=FQuat::Slerp(FQuat::Identity,Swing,U);
                        return Previous[K].AngularDistance((To*Q).GetNormalized())>Bound;
                    };
                    if(!Outside(Fraction))continue;
                    double Left=0.,Right=Fraction;
                    for(int32 Step=0;Step<8;++Step){
                        const double Mid=.5*(Left+Right);
                        if(Outside(Mid))Right=Mid;else Left=Mid;
                    }
                    Fraction=Left;
                }
                if(Fraction<1.&&Carapace::KeelRoom(A,.10)>.08)
                    Swing=FQuat::Slerp(FQuat::Identity,Swing,Fraction);
            }
            uint64 Members=uint64(1)<<Shoulder;
            for(int32 J=Shoulder;J<A.Num;J++){
                if(J!=Shoulder&&!(Members&(uint64(1)<<B.Parent[J])))continue;
                Members|=uint64(1)<<J;
                const auto& Current=A.Link[J];
                A.Link[J]=FTransform((Swing*Current.GetRotation()).GetNormalized(),Pivot+Swing.RotateVector(Current.GetLocation()-Pivot));
            }
        }
    }
}

// Compact anatomical stops. Only links with a shared reach need a live
// triangle test. Neutral shell joins are not treated as new contacts.
namespace JointStops {
// Six thick K01 joints have overlapping root boxes even at rest. Cache
// actual mesh supports around a useful normal for each, never a proxy hit.
// A positive interpolation of support values is an upper bound for the
// interpolated normal. Anything ambiguous still uses exact triangle tests.
struct FSupportChart
{
    static constexpr int32 Radius=4, Width=2*Radius+1;
    static constexpr double Step=.165;
    FVector X,Y,N;
    double Bound[2][Width][Width]{};
    void Prepare(const FSwimmer& A,int32 I,int32 J,FVector Axis)
    {
        N=Axis.GetSafeNormal();
        X=(N^FVector::UpVector).GetSafeNormal();
        Y=(N^X);
        for(int32 U=0;U<Width;++U)for(int32 V=0;V<Width;++V){
            const FVector D=N+X*((U-Radius)*Step)+Y*((V-Radius)*Step);
            Bound[0][U][V]=Carapace::Pressure::LocalSupport(A.Variant,I,-D);
            Bound[1][U][V]=Carapace::Pressure::LocalSupport(A.Variant,J,D);
        }
    }
    double Support(int32 Index,FVector D)const
    {
        const double K=D|N;
        if(K<=.5)return 1.e12;
        const double U=(D|X)/(Step*K)+Radius,V=(D|Y)/(Step*K)+Radius;
        if(U<0.||V<0.||U>=Width-1||V>=Width-1)return 1.e12;
        const int32 I=int32(U),J=int32(V);
        const auto& B=Bound[Index];
        return FMath::Lerp(FMath::Lerp(B[I][J],B[I+1][J],U-I),
                           FMath::Lerp(B[I][J+1],B[I+1][J+1],U-I),V-J)*K;
    }
    bool Separated(const FSwimmer& A,int32 I,int32 J,const FQuat* Before=nullptr)const
    {
        const FVector D=A.Link[0].GetRotation().RotateVector(N);
        const auto& L=A.Link[I];const auto& R=A.Link[J];
        const double Distance=(L.GetLocation()-R.GetLocation())|D;
        const double Span=Support(0,L.GetRotation().Inverse().RotateVector(D))+
            Support(1,R.GetRotation().Inverse().RotateVector(D));
        if(!Before||Distance<=Span+.0001)return Distance>Span+.0001;
        // One fixed world-space plane for both poses. Along a rotation the
        // projection of any vertex can bow past its chord by at most
        // radius*angle^2/8. Pivot translation is linear and adds no bow.
        const auto& B=*A.Bind;
        const auto Sag=[&](int32 K){
            const double Angle=Before[K].AngularDistance(A.Link[K].GetRotation());
            return .13*(B.Centre[K].Size()+B.HalfSize[K].Size())*Angle*Angle;
        };
        const double Margin=.0001+Sag(I)+Sag(J);
        if(Distance<=Span+Margin)return false;
        const auto PI0=A.Landmark[I]-Before[I].RotateVector(B.Tip[I]);
        const auto PJ0=A.Landmark[J]-Before[J].RotateVector(B.Tip[J]);
        return ((PI0-PJ0)|D)>Support(0,Before[I].Inverse().RotateVector(D))+
            Support(1,Before[J].Inverse().RotateVector(D))+Margin;
    }
};
struct FLimbs {
    struct FPair { int32 A,B,Plane;double Range; };
    TArray<FPair> Watch;
    FSupportChart Planes[6]{};
    uint64 Branch[FSwimmer::Count]{};
    explicit FLimbs(const FSwimmer& A)
    {
        using E=EAbyssPart;
        const auto& B=*A.Bind;
        for(int32 I=1;I<A.Num;++I){
            int32 Base=I;
            while(B.Parent[Base]>0)Base=B.Parent[Base];
            Branch[I]=Branch[Base]|(uint64(1)<<I);
            Branch[Base]=Branch[I];
        }
        for(int32 I=1;I<A.Num;++I)if(B.Parent[I]>0)Branch[I]=Branch[B.Parent[I]];
        int32 Count=0;
        for(int32 I=1;I<A.Num;++I)for(int32 J=0;J<I;++J){
            if(Carapace::Pressure::JoinedAtRest(A.Variant,I)&(uint64(1)<<J))continue;
            const E U=B.Role[I],V=B.Role[J];
            const bool Side=B.Side[I]==B.Side[J];
            bool Near=false;
            if(A.Variant==0){
                // At a crouch, feet can converge on the lower torso.
                Near=(V==E::Body&&(U==E::Heel||U==E::Hock||U==E::Paw))||
                    (Side&&U==E::Heel&&(V==E::Paw||V==E::Wrist))||
                    (V==E::Neck&&(U==E::Paw||U==E::Wrist))||
                    (V==E::Head&&(U==E::Fore||U==E::Wrist))||
                    (Side&&((U==E::Paw&&V==E::Fore)||(U==E::Heel&&V==E::Hind)))||
                    (U==E::Tail&&(V==E::Hind||V==E::Hock||V==E::Heel||V==E::Tail));
            }else if(A.Variant==1){
                // On the way out of a plunge the fluke can turn below
                // the gills. Its reach includes the base of the neck.
                Near=(V==E::Fan&&(U==E::Wrist||U==E::Fore||U==E::Paw)&&Side)||
                    ((U==E::Tail||U==E::Fluke)&&(V==E::Neck||V==E::Body||V==E::Head||
                     V==E::Fore||V==E::Wrist||V==E::Paw||V==E::Hook||V==E::Thumb||V==E::Fan||V==E::Tail));
            }else{
                Near=(Side&&(V==E::Knee||V==E::Shin)&&B.Order[J]==0&&
                    (U==E::Wrist||U==E::Paw||U==E::Hook))||
                    ((V==E::Shell||V==E::Body)&&U==E::Knee)||
                    (Side&&B.Order[I]==B.Order[J]+1&&
                     (U==E::Knee||U==E::Shin||U==E::Toe)&&
                     (V==E::Knee||V==E::Shin||V==E::Toe));
            }
            if(!Near)continue;
            int32 Plane=-1;
            if(A.Variant==0&&Count<6){
                if(U==E::Wrist&&V==E::Neck){
                    // The shoulder plates and embedded crest are asymmetric.
                    // The chart can reject a motion only on both endpoints
                    // with the rotation margin included.
                    const FVector Axis=B.Side[I]<0?FVector(-.15125,-1.,-.34625):FVector(-.06375,1.,-.45375);
                    Planes[Plane=Count++].Prepare(A,I,J,Axis);
                }
                if(U==E::Tail&&B.Order[I]==0&&V==E::Hind)
                    Planes[Plane=Count++].Prepare(A,I,J,{-.61,-.745*B.Side[J],-.30});
                if(U==E::Fore&&V==E::Head)
                    Planes[Plane=Count++].Prepare(A,I,J,{-.875,.30*B.Side[I],-.38});
            }
            const double Reach=B.HalfSize[I].Size()+B.HalfSize[J].Size()+.0001;
            Watch.Add(FPair{I,J,Plane,Reach*Reach});
        }
    }
};
static const FLimbs& Limbs(const FSwimmer& A)
{
    if(A.Variant==0){static const FLimbs First(A);return First;}
    if(A.Variant==1){static const FLimbs Second(A);return Second;}
    static const FLimbs Third(A);return Third;
}
static bool Withdraw(FSwimmer& A,const FQuat* Previous,uint64 Root,uint64 Neighbour)
{
    using Carapace::Pressure::ClearFold;
    const auto& B=*A.Bind;
    const FQuat Carry=A.Link[0].GetRotation()*Previous[0].Inverse();
    FSwimmer Trial=A;
    uint64 Move=Root;
    int32 Blocked=-1;
    auto Try=[&](){
        for(int32 I=1;I<A.Num;++I)if(Move&(uint64(1)<<I)){
            const auto Q=(Carry*Previous[I]).GetNormalized();
            Trial.Link[I]=FTransform(Q,Trial.Link[B.Parent[I]].TransformPosition(B.Local[I]));
        }
        return ClearFold(Trial,Move,false,&Blocked);
    };
    // A fluke fault may also involve a calf, or a wrist may already be
    // under a second shell plate. Include only the other obstructing limb.
    for(int32 TryIndex=0;!Try();++TryIndex){
        if(TryIndex>=2||Blocked<0)return false;
        if(Neighbour&~Move){Move|=Neighbour;continue;}
        const auto Skip=Carapace::Pressure::JoinedAtRest(A.Variant,Blocked)|Move;
        const uint64 Was=Move;
        for(int32 J=1;J<A.Num;++J){
            if(Skip&(uint64(1)<<J))continue;
            FBlow Hit;
            if(Carapace::JointContact(Trial,Blocked,J,Hit))Move|=Limbs(A).Branch[J];
        }
        if(Move==Was)return false;
    }
    for(int32 I=1;I<A.Num;++I)if(Move&(uint64(1)<<I)){
        A.Link[I]=Trial.Link[I];A.Angular[I]*=.46;
    }
    return true;
}
static void TowDrag(FSwimmer& A,const FQuat* Previous,FVector RootStep,const FSounding& S,double Dt)
{
    // A long curled tail can unwind all its hinges in the same direction.
    // Bound the arc of the material tip relative to the moving torso, not
    // the velocity of the swimmer or of the player hauling it.
    const auto& B=*A.Bind;
    uint64 Chain=0;
    double Travel=0.,Reach=0.;
    for(int32 I=1;I<A.Num;++I){
        const auto Role=B.Role[I];
        if(Role!=EAbyssPart::Tail&&Role!=EAbyssPart::Fluke)continue;
        Chain|=uint64(1)<<I;
        Travel=FMath::Max(Travel,(A.Point(I,B.Tip[I])-A.Landmark[I]-RootStep).SizeSquared());
        Reach=FMath::Max(Reach,(B.Rest[I]+B.Tip[I]-B.Rest[0]).SizeSquared());
    }
    // The raised crest braces on the coil. Start taking up the load at
    // 2.45 resting tip spans/s and ease through a further .16 without a hard stop.
    constexpr double Turn=2.45,Slack=.16;
    if(Reach<1.||Travel<=Reach*Dt*Dt*Turn*Turn||(S.Physics.PinnedParts()&Chain))return;
    const double Speed=FMath::Sqrt(Travel/Reach)/Dt;
    const double Over=Speed-Turn;
    // Unit slope at onset. Blend the entire serial chain equally and rebuild
    // each child on its new pivot, keeping the previous joint lengths.
    const double Ratio=(Turn+Slack*Over/(Slack+Over))/Speed;
    FSwimmer Slower=A;
    for(int32 I=1;I<A.Num;++I){
        if(!(Chain&(uint64(1)<<I)))continue;
        const auto& Parent=Slower.Link[B.Parent[I]];
        const auto Q=FQuat::Slerp(Previous[I],A.Link[I].GetRotation(),Ratio).GetNormalized();
        Slower.Link[I]=FTransform(Q,Parent.TransformPosition(B.Local[I]));
    }
    if(Carapace::KeelRoom(Slower,.01)<-.000001)return;
    for(int32 I=1;I<A.Num;++I)if(Chain&(uint64(1)<<I)){
        A.Link[I]=Slower.Link[I];
        A.Angular[I]*=Ratio;
    }
}
// A rigid pair can still graze while its shared frame turns. The pivots
// travel on chords; a point on either skin follows a rotation. Allow a
// small shoulder yaw before returning the whole arm to the previous tuck.
static void FreeCheek(FSwimmer& A,const FQuat* Previous,int32 I,int32 J,uint64 Arm)
{
    FBlow H;
    if(!Carapace::JointPassage(A,Previous,I,J,H))return;
    const auto Pivot=A.Link[I].GetLocation();
    const auto Normal=A.Centre(I)-A.Centre(J);
    const double Side=(((H.At-Pivot)^Normal).Z<0.)?-1.:1.;
    // Yaw cannot lift a folded blade away from the crest above it.
    // A hinge about the contact lever cross normal opens the shortest gap.
    const bool Ridge=A.Bind->Role[I]==EAbyssPart::Tail;
    const FVector Axis=Ridge?((H.At-Pivot)^H.Normal).GetSafeNormal():FVector::UpVector;
    if(Axis.SizeSquared()<.99)return;
    const double Step=Ridge?.0006:.0001;
    for(double Turn:{Step,-Step,4.*Step,-4.*Step}){
        const FQuat Q(Axis,Side*Turn);
        auto P=A;
        for(int32 K=I;K<P.Num;++K)if(Arm&(uint64(1)<<K)){
            const auto& Old=A.Link[K];
            P.Link[K]=FTransform((Q*Old.GetRotation()).GetNormalized(),
                                  Pivot+Q.RotateVector(Old.GetLocation()-Pivot));
        }
        if(Carapace::JointPassage(P,Previous,I,J,H)||!Carapace::Pressure::ClearFold(P,Arm,true))continue;
        if(Carapace::KeelRoom(P,.003)<Carapace::KeelRoom(A,.003)-1.e-7)continue;
        for(int32 K=I;K<P.Num;++K)if(Arm&(uint64(1)<<K))A.Link[K]=P.Link[K];
        return;
    }
}
static void Guard(FSwimmer& A,const FQuat* Previous,const FSounding& S)
{
    if(!A.Bind)return;
    const auto& R=Limbs(A);
    FVector Centre[FSwimmer::Count];
    if(A.Variant!=0)for(int32 I=0;I<A.Num;++I)Centre[I]=A.Centre(I);
    const uint64 Pin=S.Physics.PinnedParts();
    for(const auto& Pair:R.Watch){
        const int32 I=Pair.A,J=Pair.B;
        // The outer loop can skim the lifted throat and leave it again
        // between two clear poses as the coil emerges from deep water.
        using Part=EAbyssPart;
        const bool Ascending=A.Variant==1&&S.Move==ELeviathan::Breach;
        // A claw returning under a lowered cheek can be clear at both ends.
        const bool Shoulder=A.Variant==0&&A.Bind->Role[I]==Part::Fore&&A.Bind->Role[J]==Part::Head;
        // A tucked wrist can clear the throat at either end of a turn
        // and still brush it while both links follow their actual chords.
        const bool Throat=A.Variant==0&&A.Bind->Role[I]==Part::Wrist&&A.Bind->Role[J]==Part::Neck;
        // The second knee passes the bottom lip of the spiral shell
        // between stance and lift, even when both poses are clear.
        const bool Skirt=A.Variant==2&&A.Bind->Role[I]==Part::Knee&&A.Bind->Order[I]==1&&A.Bind->Role[J]==Part::Shell;
        const bool Claw=A.Variant==2&&A.Bind->Role[I]==Part::Paw&&A.Bind->Role[J]==Part::Knee&&A.Bind->Order[J]==0;
        const bool Spur=A.Variant==0&&A.Bind->Role[I]==Part::Tail&&A.Bind->Order[I]>=2&&A.Bind->Role[J]==Part::Heel;
        const bool Tuck=A.Variant==0&&((A.Bind->Role[I]==Part::Heel&&(A.Bind->Role[J]==Part::Paw||A.Bind->Role[J]==Part::Wrist))||
            (A.Bind->Role[I]==Part::Hock&&A.Bind->Role[J]==Part::Body));
        // When the weighted tail recoils, the terminal blade and its
        // inboard ridge can meet along an arc between two clear poses.
        const bool Ridge=A.Variant==0&&A.Bind->Role[I]==Part::Tail&&A.Bind->Role[J]==Part::Tail&&
            A.Bind->Order[I]==3&&A.Bind->Order[I]==A.Bind->Order[J]+2;
        const bool WatchArc=Ridge||Shoulder||Throat||Skirt||Claw||Spur||Tuck||(Ascending&&(A.Bind->Role[I]==Part::Tail||A.Bind->Role[I]==Part::Fluke)&&
            (A.Bind->Role[J]==Part::Body||A.Bind->Role[J]==Part::Neck||A.Bind->Role[J]==Part::Head));
        const bool Near=A.Variant==0||(Centre[I]-Centre[J]).SizeSquared()<=Pair.Range;
        if(!Near&&!WatchArc)continue;
        const int32 Index=Pair.Plane;
        if(Index>=0&&R.Planes[Index].Separated(A,I,J,WatchArc?Previous:nullptr))continue;
        FBlow Hit;
        if(!(Near&&Carapace::JointContact(A,I,J,Hit))&&
           !(WatchArc&&Carapace::JointPassage(A,Previous,I,J,Hit)))continue;
        if(Ridge&&Hit.When<1.&&!(Pin&R.Branch[I])){
            // Unload only the outer links. Keep the proximal hinge and
            // the planted tip clearance before resorting to full rollback.
            const uint64 Outer=R.Branch[I]&~((uint64(1)<<I)-1);
            FreeCheek(A,Previous,I,J,Outer);
            if(!Carapace::JointPassage(A,Previous,I,J,Hit)&&!Carapace::JointContact(A,I,J,Hit))continue;
        }
        // Protect the carried part first. If the body itself opposes
        // that limb, keep its last accepted relative orientation. The
        // hand solver still uses its original material-space anchor.
        const bool Pinned=(R.Branch[I]&Pin)&&R.Branch[J];
        const uint64 Primary=R.Branch[Pinned?J:I],Other=R.Branch[Pinned?I:J];
        const bool Pulled=Withdraw(A,Previous,Primary,Other);
        // The plant may move into a claw that was just brought back.
        // With both ends free, bring the opposite branch back as well.
        if(Pulled&&WatchArc&&Other&&!(Pin&Other)&&Carapace::JointPassage(A,Previous,I,J,Hit))
            Withdraw(A,Previous,Primary|Other,0);
        if((Shoulder||Throat)&&!Pinned)FreeCheek(A,Previous,I,J,R.Branch[I]);
        if(Pulled&&A.Variant!=0){
            for(int32 Q=0;Q<A.Num;++Q)Centre[Q]=A.Centre(Q);
        }
    }
}
}

void FSwimmer::Solve(const FSounding& S)
{
    Variant=S.BeastId;
    Bind=Carapace::Skeleton(Variant);
    Num=Bind?Bind->Num:0;
    Id=Bind?Bind->Id:nullptr;
    if(!Bind)return;
    Swim=S.Elapsed*1.89;
    Extension=Stride=SpinalRise=WeightShift=0;LastYaw=S.FoeYaw;
    Surfaced=Covered=false;
    RestWith=0;
    for(int32 I=0;I<Num;I++)Angular[I]=FVector::ZeroVector;
    for(auto& Foot:Feet)Foot=FAbyssFoot{};
    JointStops::Limbs(*this);
    Animate(S,0,true);
}
void FSwimmer::FollowPose(FSounding& S,double Dt)
{
    if(!Bind||Variant!=S.BeastId){Solve(S);return;}
    if(Dt<=0)return;
    const bool Wreck=S.Move==ELeviathan::Sunk;
    if(RestWith){
        // The contact pass owns this support. Do not replay the motor
        // request against it. An impulse or loss of support wakes the pair.
        auto& P=S.Physics;
        if(Wreck&&S.Boss<=0.f&&P.Seated&&FVector::Dist2D(S.Foe,Anchor)<.001&&
           S.FoeV.SizeSquared()<1.e-6&&FMath::Abs(P.VerticalSpeed)<=Dt*38.+.01){
            P.Depth=Altitude;P.VerticalSpeed=0.f;
            RefreshExposure(S);
            return;
        }
        RestWith=0;
    }
    const double Drift=Wreck?1.-.94*FMath::SmoothStep(0.,.82,double(S.MoveRatio())):1.;
    Swim+=Dt*Drift*(1.317+FMath::Min(S.FoeV.Size2D(),51.)*(Variant==1?.119:.244));
    // The shell can still roll after the feet release. Observe how quickly
    // the actual nearest surface is approaching the seabed.
    const bool Settle=Wreck&&this==&S.Physics.Animal;
    const double Film=Settle?.045*FMath::SmoothStep(.35,.56,double(S.MoveRatio())):0.;
    // A long rear foot can reach the shelf while the other tripod still
    // bears the listing shell. Read the approach before the stance opens.
    const bool Rolling=Settle&&Variant==2&&Film<.012;
    const double Probe=Rolling?2.25:Film>0.?Film+.36:0.;
    const double OldRoom=Probe>0.?Carapace::KeelRoom(*this,Probe):0.;
    Animate(S,Dt,false);
    if(Settle){
        // Rolling a claw onto a bank can spend the last few centimetres
        // after the vertical solve. Shift every joint by exactly the same
        // amount, with the same correction to the authoritative body.
        // Loaded toes already sit on their zero-gap bearing surface.
        // Adding a clearance bias while that pin is active would jack the
        // entire body up every tick. Introduce the film only after release.
        const double Room=Carapace::KeelRoom(*this,Probe);
        // Only cushion a descending, previously clear limb. A planted foot
        // must not push the shell higher on each successive solve.
        const double Closing=FMath::Clamp(OldRoom-Room,0.,.90);
        const bool Arriving=Rolling&&OldRoom>.0001&&Closing>.035;
        const double Cushion=Arriving?FMath::Min(.012,.015*Closing):0.;
        const double Gap=FMath::Max(Film,Cushion)-Room;
        const double Width=Arriving?FMath::Max(8.*Film,2.*Closing):8.*Film;
        const double Band=FMath::Clamp(2.5*(OldRoom-Room),0.,Width);
        // Blend the first contact without reducing the required clearance.
        // Once the surface stops approaching, the blend has zero width.
        const double Lift=FMath::Abs(Gap)<Band?(Gap+Band)*(Gap+Band)/(4.*Band):Gap;
        if(Lift<=0.)return;
        for(int32 I=0;I<Num;++I){
            Link[I].AddToTranslation(FVector::UpVector*Lift);
            Landmark[I].Z+=Lift;
        }
        S.Physics.Depth+=float(Lift);
        // Carry the normal velocity imparted by a supporting limb. Without
        // it the root loses all of its upward momentum in the exact tick
        // when the toe rolls off the bank. Bound the contact acceleration.
        const double NormalSpeed=S.Physics.VerticalSpeed;
        const double Stop=FMath::Max(0.,NormalSpeed);
        S.Physics.VerticalSpeed=float(FMath::Clamp(NormalSpeed+Lift/Dt,0.,Stop+54.*Dt));
        Crown.Z+=Lift;
        RefreshExposure(S);
    }
}
void FSwimmer::Animate(const FSounding& S,double Dt,bool Snap)
{
    // A blocked step can carry the animal down as a rigid body while
    // retaining the previous arch. Remember that compression before
    // accepting a new altitude so it cannot unwind in one frame.
    const bool Compressed=!Snap&&Variant!=1&&S.Move==ELeviathan::Recover&&
        SpinalRise>FMath::Max(0.,double(Altitude))+Dt*40.;
    const FVector PriorOffset=Snap?FVector::ZeroVector:Link[Body].GetLocation()-Bind->Rest[Body]-Anchor;
    const double PriorRise=SpinalRise;
    const double PriorAltitude=Altitude;
    const auto LastRoot=Snap?FVector::ZeroVector:Link[Body].GetLocation();
    Anchor=S.Foe;Altitude=S.Physics.Depth;
    using namespace TideIK;
    using Part=EAbyssPart;
    const Abyss::FIntent G(S,Swim);
    // Root tilt limits are independent of head speed. A rear-up and forward
    // extension cannot teleport the contact volume when a stagger interrupts.
    const double Lean=Variant==0?1.:Variant==1?1.28:.67;
    const double Fling=S.Physics.Motion.ThrowTime;
    const double Toss=S.Physics.Tumble;
    // Release the hoist torque continuously instead of levelling a serpentine
    // tail against the walking plane on the very first free-flight tick.
    const double Hoist=FMath::Sin(FMath::Clamp(Fling/.73,0.,1.)*PI)*.32;
    const double Falling=FMath::Sin((1.-Toss)*PI)*S.Physics.TumbleSide;
    const double Drag=Toss>0.?Falling:Hoist;
    const double RollLoad=Toss>0.?FMath::Lerp(FMath::Abs(Hoist),FMath::Abs(Falling),Ramp(.0,.05,1.-Toss)):FMath::Abs(Hoist);
    // When a creature rears, the camera and aim point can rise without
    // lifting the animal bodily off the bottom. A launched or hoisted body
    // leaves the floor explicitly. Release the brace over several steps
    // when the animal is thrown midway through a display.
    const bool Launch=S.Physics.InAir||S.Move==ELeviathan::Breach||S.Move==ELeviathan::Sunk||
        Toss>0.||Fling>0.||S.Physics.Motion.ImpactArmed;
    const double Upward=FMath::Max(0.,double(S.Physics.Depth));
    // The descending root after a ballistic breach has no display to
    // transfer into the neck. Taking up the entire stroke on its first
    // contact frame produces an artificial vertical impulse.
    const bool Rearing=SpinalRise>.0001||S.Move==ELeviathan::Bite||
        S.Move==ELeviathan::Ring||S.Move==ELeviathan::Exposed;
    const double Wanted=Launch||!Rearing||Bind->Morphology()<1.01?0.:Upward;
    SpinalRise=Snap?Wanted:FMath::Min(Upward,SpinalRise+FMath::Clamp(Wanted-SpinalRise,-Dt*20.,Dt*24.));
    if(Compressed&&!Launch)SpinalRise=FMath::Max(SpinalRise,PriorRise-Dt*20.);
    const double FreeRise=S.Physics.Depth-SpinalRise;
    const double Load=FMath::Min(17.,SpinalRise);
    const auto& Water=S.Physics.BeastWater;
    const double Compliance=Snap?0.:.22+.58*Ramp(1.,15.,FMath::Abs(FreeRise));
    const FVector Facing=FRotator(0,S.FoeYaw,0).Vector();
    double List=G.Sink,Nose=G.Sink;
    if(List>0.){
        // On a shelf, let the heavy side settle down the slope instead of
        // rolling up the bank and balancing the body on one upright claw.
        FVector Away;
        const double Room=OceanState::SwimClearance(Variant,S.Foe,Away);
        const double Open=Ramp(-72.,4.,Room);
        const double Outer=(FVector::UpVector^Facing)|Away;
        List*=FMath::Lerp(.16*Outer,1.,Open);
        Nose*=FMath::Lerp(.41*(Facing|Away),1.,Open);
    }
    const double Pitch=Compliance*Water.Attitude.X+(1.24*G.Roll-G.Dive*16.+G.Teeth*4.3+G.Leap*13.3-G.Stagger*7.9+G.Hit*4.1-Nose*16.)*Lean+
        Load*(Variant==0?.97:Variant==1?.23:.83);
    const double Yaw=S.FoeYaw+Compliance*Water.Attitude.Z+G.Doublet*(Variant==1?4.3:1.63)+G.Side*(13.*G.Rear-19.*G.Hook);
    const double Bank=Compliance*Water.Attitude.Y+(G.Side*(-12.*G.Hook+6.6*G.Stagger)+G.Roll*1.31)*Lean+S.Physics.BodyRate.Y+List*103.+Drag*37.;
    // A longer snout already contributes to reach. A fully committed bite
    // should finish in front of the chassis, not through the far shoulder.
    const double ReachCredit=Variant==0&&S.Move==ELeviathan::Bite?
        FMath::Min(6.7,(Bind->Morphology()-1.)*18.):0.;
    const double Lunge=((Variant==1?9.8:Variant==2?6.4:8.1)-ReachCredit)*G.Turn+(Variant==2?4.7:3.9)*G.Hook-3.4*G.Rear-G.Setback;
    Extension=Snap?Lunge:Extension+FMath::Clamp((Lunge-Extension)*(1.-FMath::Exp(-13.*Dt)),-20.*Dt,20.*Dt);
    // Residual arch is a loaded stance, not extra submergence.
    const double BearingRise=Compressed&&!Launch?FreeRise+FMath::Max(0.,SpinalRise-Upward):FreeRise;
    const double Grounded=(1.-Ramp(.12,4.8,FMath::Abs(BearingRise)))*(1.-Ramp(0.,.17,G.Sink));
    // Do not pull the submerged coil flat against a bearing plane while
    // the neck is still rising through it. Take up that support on approach.
    const double Afloat=Variant==1&&S.Move==ELeviathan::Breach?9.:19.;
    const double TailFloat=1.-Ramp(.12,FreeRise>0.?11.:Afloat,FMath::Abs(FreeRise));
    const double Support=TailFloat*(1.-Ramp(0.,.32,G.Sink))*(1.-Ramp(0.,.55,RollLoad));
    const bool Large=Bind->Morphology()>1.01;
    // The recovery starts at the loaded height, including an interrupted
    // swipe. A change of intent must not translate the torso in one tick.
    const double Transfer=Large&&S.Move==ELeviathan::Rake?
        (Variant==0?1.13:.51)*Ramp(.03,.29,S.MoveRatio()):0.;
    WeightShift=Snap?Transfer:WeightShift+(Transfer-WeightShift)*(1.-FMath::Exp(-8.4*Dt));
    const double Suspension=(Variant==0?1.62:Variant==2?2.18:0.)+WeightShift;
    const double HipLift=Load*(Variant==1?0.:Variant==2?.169:.179);
    double Height=FTideFrame::Floor+18.+.36+.24*G.Roll+.21*G.Doublet+FreeRise+HipLift-Suspension*Grounded;
    // A blocked shell can descend with its legs still braced. Carry the
    // accepted heave, limiting only the release of residual suspension.
    const bool Submerged=S.Move==ELeviathan::Breach&&Altitude<-.2f&&!S.Physics.InAir&&
        Toss<=0.&&Fling<=0.&&!S.Physics.Motion.ImpactArmed&&S.Physics.PressureTime[1]>.025f;
    // A launch can start while the old recovery stance is still under
    // pressure. Carry the ballistic altitude in full, but keep releasing
    // the suspended offset at the normal rate until the contact clears.
    const bool Unloading=S.Physics.InAir&&S.Move==ELeviathan::Recover&&
        S.Physics.PressureTime[1]>.025f&&!S.Physics.Hoisted()&&!S.Physics.PinnedParts();
    // A compressed trunk can cross the waterline before its support
    // stroke has finished. Carry the remaining travel through that
    // crossing while the contact load is still unwinding.
    const bool CarryStroke=FMath::Abs(Altitude)>.2f||S.Physics.PressureTime[1]>.025f;
    if(!Snap&&Variant!=1&&S.Formation>0&&CarryStroke&&(!Launch||Submerged||Unloading)&&Dt>0.){
        const double Base=PriorOffset.Z+double(Altitude)-PriorAltitude;
        const double Stroke=Dt*(Variant==2?32.:24.);
        if(FMath::Abs(Height-Base)>Stroke)
            Height=Base+FMath::Clamp(Height-Base,-Stroke,Stroke);
    }
    // A held trunk can still receive a change of heading. On the first
    // free stroke integrate extension in the accepted horizontal frame.
    auto Offset=Facing*Extension;
    // A blocked turn can accumulate while a jaw or carapace rests
    // against a cuff. Give solo creatures the same lateral stroke
    // limit as those travelling in a group.
    if(!Snap&&Dt>0.){
        const FVector Before(PriorOffset.X,PriorOffset.Y,0.);
        const auto Change=Offset-Before;
        const double Budget=40.*Dt;
        if(Change.SizeSquared2D()>Budget*Budget)Offset=Before+Change.GetClampedToMaxSize2D(Budget);
    }
    const FVector CentrePoint=S.Foe+FVector(0,0,Height)+Offset;
    // On losing drive, the heavy struts fold under drag. Ramp out the
    // damping again after the bearing toes have let go.
    const bool Listing=Variant==2&&S.Move==ELeviathan::Sunk;
    const double Tilt=Listing?double(S.MoveRatio()):0.;
    const double FoldDrag=FMath::SmoothStep(0.,.064,Tilt)*(1.-FMath::SmoothStep(.22,.35,Tilt));
    const double StrutRate=FMath::Lerp(3.35,.95,FoldDrag);
    FQuat Previous[Count];
    for(int32 I=0;I<Num;I++){
        const int32 Parent=Bind->Parent[I];
        const auto Role=Bind->Role[I];
        FRotator Angles=I?G.Joint(*Bind,I):FRotator(Pitch,Yaw,Bank);
        if(Role==Part::Neck)Angles.Pitch+=Load*(Variant==1?.297:.18);
        FQuat Target=Angles.Quaternion();
        if(Variant==1&&Role==Part::Fore){
            // The shoulder girdle tracks the thorax as well as the second
            // neck link. Full cervical yaw would drag the arm into the coil.
            const FQuat Spine=Link[Parent].GetRotation().Inverse()*Link[0].GetRotation();
            Target=(FQuat::Slerp(FQuat::Identity,Spine,.45)*Target).GetNormalized();
        }
        if(Variant==2&&Role==Part::Hook){
            const bool Right=Bind->Side[I]>0;
            const bool Active=Bind->Side[I]==G.Side;
            const double Prepared=Active?G.Rear:0.;
            const double Close=Active?G.Hook:0.;
            const double Angle=Close*(Right?2.24:3.6)-Prepared*8.8-(1.-Close)*(1.+G.Roll)*.49;
            const FVector Axis=Right?FVector(.68,.51,.51):FVector(-.24,-.92,.30);
            Target=FQuat(Axis.GetSafeNormal(),FMath::DegreesToRadians(Angle));
        }
        Previous[I]=Snap?FQuat::Identity:Link[I].GetRotation();
        const FQuat Relative=I?Previous[Parent].Inverse()*Previous[I]:Previous[I];
        const bool Loose=Role==Part::Tail||Role==Part::Fan||Role==Part::Tongue;
        const bool Jaw=Role==Part::Maw;
        const double K=!I?16.1:Loose?12.8:Jaw?36.2:21.3;
        const bool Strut=Listing&&(Role==Part::Leg||Role==Part::Knee||Role==Part::Shin||Role==Part::Toe);
        const double Limit=!I?1.82:Loose?1.98:Jaw?3.81:Strut?StrutRate:3.35;
        const double Immersed=Snap?0.:Water.WetPart(I);
        const double Added=Immersed*(Loose?.29:.13);
        const FQuat Local=Snap?Target:Actuate(Relative,Target,Angular[I],Dt,K,.86+Added,Limit/(1.+Added));
        if(!I){
            const FVector Origin=CentrePoint+Bind->Rest[I];
            Link[I]=FTransform(Local,Origin);
            FVector Belly;
            // Sense both separation and penetration. Keep a film of water
            // below the coiled belly while the necks carry the lifted mass.
            const double Bearing=FTideFrame::Floor+(Large?.018:.12);
            // Follow the moving reference during re-entry. A fixed sensor
            // ceiling here would release a two-metre offset in a single tick.
            const double Reference=Bearing+(Large?FreeRise:0.);
            if(Support>0.&&Variant==1&&Carapace::Below(*this,I,Reference+(Large?6.:0.),Belly)){
                Link[I]=FTransform(Local,Origin+FVector::UpVector*((Reference-Belly.Z)*Support));
            }
            // A blocked body can descend as one piece while keeping its
            // previous arch. After seating the belly, allow upward travel
            // plus the combined extension and release rates of SpinalRise.
            // This bounds the recoil before the children inherit the pose.
            if(!Snap&&Variant==1&&S.Formation>0&&!Launch&&Dt>0.){
                const double Lift=FMath::Max(0.,double(Altitude)-PriorAltitude);
                const double Top=LastRoot.Z+Lift+(24.+20.)*Dt;
                const auto At=Link[I].GetLocation();
                if(At.Z>Top)Link[I]=FTransform(Local,FVector(At.X,At.Y,Top));
            }
        }else{
            const FVector Pivot=Link[Parent].TransformPosition(Bind->Local[I]);
            const FQuat Free=(Link[Parent].GetRotation()*Local).GetNormalized();
            FQuat World=Role==Part::Tail?Abyss::ShoalTail(*this,I,Pivot,Free,Support,S.Physics.Depth):Free;
            if(Variant==0&&(Role==Part::Fore||Role==Part::Hind)&&I+1<Num&&Bind->Parent[I+1]==I)
                World=Abyss::Abduct(Link[0].GetRotation(),World,Bind->Local[I+1],Bind->Side[I],Role==Part::Hind,Ramp(.0,.88,WeightShift));
            // On K02 two necks and a three-link arm can unwind in the
            // same direction. Give the shoulder more inertia than the hooks.
            double Cap=Role==Part::Tail?4.8/(1.+.72*Immersed):0.;
            // Keep a released hip inside the same slew cone used on the
            // ground. A floor solve cannot constrain an airborne ankle.
            if(Variant==0){
                if(Role==Part::Hind||Role==Part::Fore)Cap=5.1;
                if(Role==Part::Hock||Role==Part::Wrist)Cap=5.6;
                if(Role==Part::Heel)Cap=5.6;
            }
            if(Variant==1){
                const bool Rest=S.Move==ELeviathan::Recover||S.Move==ELeviathan::Exposed||S.Move==ELeviathan::Scatter;
                if(Rest){
                    if(Role==Part::Neck)Cap=2.6+.58*Bind->Order[I];
                    if(Role==Part::Head)Cap=4.2;
                    if(Role==Part::Fore)Cap=3.7;
                    if(Role==Part::Wrist)Cap=4.6;
                    if(Role==Part::Paw)Cap=5.4;
                }
                if(!Rest){
                    if(Role==Part::Fore)Cap=4.8;
                    if(Role==Part::Wrist)Cap=5.6;
                    if(Role==Part::Paw)Cap=6.5;
                }
                if(Role==Part::Hook||Role==Part::Thumb)Cap=Rest?6.3:7.1;
            }
            if(!Snap&&Variant==1&&Role==Part::Tail&&(Toss>0.||FreeRise>0.)){
                // The torso rolls faster than the lifted fin can settle.
                // Limit the uncoiling rate in that moving frame. Keep the
                // ordinary swing limit in world space as well.
                const FQuat Trunk=Link[0].GetRotation();
                const FQuat Carried=(Trunk*Previous[0].Inverse()*Previous[I]).GetNormalized();
                const double Loading=FMath::Max(Ramp(.0,.05,Toss),Ramp(.0,.52,FreeRise));
                const double MaxBend=FMath::Lerp(5.4,0.85+.083*Bind->Order[I],Loading);
                const double Angle=Carried.AngularDistance(World);
                if(Angle>MaxBend*Dt)World=FQuat::Slerp(Carried,World,MaxBend*Dt/Angle);
            }
            if(Variant!=1&&Role==Part::Paw)Cap=Variant==0?6.05:5.25;
            if(!Snap&&Cap>0.){
                const double Angle=Previous[I].AngularDistance(World);
                if(Angle>Cap*Dt)World=FQuat::Slerp(Previous[I],World,Cap*Dt/Angle);
            }
            Link[I]=FTransform(World,Pivot);
        }
    }
    if(Variant!=1)Plant(S,Dt,Snap?nullptr:Previous);
    const double ArmBearing=(1.-Ramp(.12,4.8,-double(S.Physics.Depth)))*(1.-Ramp(0.,.32,G.Sink));
    if(ArmBearing>0.)LiftLowArms(*this,ArmBearing,Snap?nullptr:Previous,Dt,S.Formation>0);
    if(!Snap&&Variant==1&&Dt>0.&&S.Move==ELeviathan::Ring)
        JointStops::TowDrag(*this,Previous,Link[Body].GetLocation()-LastRoot,S,Dt);
    if(!Snap) JointStops::Guard(*this,Previous,S);
    for(int32 I=0;I<Num;I++)Landmark[I]=Point(I,Bind->Tip[I]);
    Covered=false;
    if(S.Move==ELeviathan::Plunge)Surfaced=false;
    if(S.Physics.Depth<-22.f){
        // A submerged root says very little about metre-scale dorsal fins.
        // Query the maximum of each rigged triangle hierarchy; a tooth or
        // frill must remain hittable until the last vertex clears the swell.
        FVector Crest=Link[0].GetLocation();
        for(int32 I=0;I<Num;++I){
            FVector PointAbove;
            if(Carapace::Above(*this,I,Crest.Z,PointAbove))Crest=PointAbove;
        }
        Crown=Crest;
        RefreshExposure(S);
    }
}

void FSwimmer::RefreshExposure(const FSounding& S)
{
    if(!Bind||S.Physics.Depth>=-22.f){Covered=false;return;}
    // The surface grid updates at 30 Hz, after the rigid bodies. A trough
    // can uncover a crest in that step even when no link has moved. Reuse
    // the same highest point; only re-test the small uncertain band.
    SurfacePoint=Crown;
    // The analytic spectrum has minimum -3.0141 m at unit scale and the
    // displacement grid is limited to +/-2.82 m.
    const double Bound=3.02*OceanState::WaveScale(S)+(S.Water.Displaced?2.83:0.);
    if(Crown.Z< -Bound){Covered=true;return;}
    Covered=Crown.Z<OceanState::Height(S,Crown,true)&&
        !Carapace::AtWaterline(S,*this,-Bound,SurfacePoint);
}

FVector FSwimmer::Target(bool AimHead)const
{
    if(!Bind)return Link[Body].GetLocation();
    const int32 I=AimHead?Bind->Head:Body;
    const FVector Core=Centre(I);
    if(AimHead)return FMath::Lerp(Core,Link[I].GetLocation(),.49);
    return Core+FVector(0,0,2.6);
}

FVector FSwimmer::ReachTarget()const
{
    if(!Bind||Bind->Head<0)return Target(true);
    const int32 I=Bind->Head;
    const FVector Tip=Point(I,Bind->Tip[I]);
    return FMath::Lerp(Tip,Centre(I),.16);
}

// A grounded gait has two alternating groups. K01 uses a diagonal pair; on
// K03 the second leg supports the opposite fore and rear legs as a tripod.
// The contact patch remains in world space even if its parent turns.
void FSwimmer::Plant(const FSounding& S,double Dt,const FQuat* Previous)
{
    using namespace TideIK;
    using Part=EAbyssPart;
    const bool Crab=Variant==2;
    const double Wet=1.-Ramp(.12,4.8,FMath::Abs(S.Physics.Depth-SpinalRise));
    // Keep a bearing toe loaded while the legs fold. Releasing it in
    // one step lets the rigid trunk bounce up when a claw touches the bank.
    // When the crab starts listing, its middle coxa runs out of
    // swivel before a four-legged hip. Unload the toe earlier so the
    // middle knee clears the shell and the foreleg clears the wrist.
    const double Bearing=S.Move==ELeviathan::Sunk?1.-Ramp(.09,Crab?.245:.34,S.MoveRatio()):1.;
    const double Available=S.Physics.InAir?0.:Wet*Bearing;
    // As the torso rises, release its stance gradually but keep its trailing
    // tines clear until the entire foot has left the bottom.
    const double Contact=S.Physics.Depth>=0.f?1.:Available;
    const double DeltaYaw=FMath::FindDeltaAngleDegrees(LastYaw,S.FoeYaw);
    const double Turn=FMath::Abs(DeltaYaw);
    LastYaw=S.FoeYaw;
    const double Moved=Dt*S.FoeV.Size2D()+FMath::DegreesToRadians(Turn)*(Crab?23.:19.);
    const double Speed=Dt>0?Moved/Dt:0.;
    const double HalfStride=Crab?4.87:6.21;
    Stride=FMath::Fmod(Stride+FMath::Min(Moved,Dt*33.)/HalfStride,2.);
    const FQuat Basis=FRotator(0,S.FoeYaw,0).Quaternion();
    // A settled animal braces its feet on the bottom. Allow a
    // sustained stroke or an external load to soften the next placement.
    const bool Anchored=S.Physics.PinnedParts()!=0;
    const double Stress=S.Move!=ELeviathan::Recover||Anchored?1.:
        Ramp(.01,.39,FMath::Abs(S.Physics.Depth-SpinalRise)+S.Physics.Tumble);
    // After a blocked step, a reaching foot can attempt a whole sideways
    // stroke against the hull while the torso is already translating.
    const bool Crowded=Previous&&!Anchored&&S.Shell>0&&S.Boss>0&&S.Move!=ELeviathan::Sunk&&
        FMath::Max(S.Physics.PressureTime[1],S.Physics.PassageLoad[1])>.0001f;
    // A side-swipe can continue past the last blocked step. A loose
    // forefoot following a fast target should not race along the keel
    // as soon as lateral pressure clears.
    const bool Passing=Previous&&!Crab&&!Anchored&&S.Shell>0&&S.Boss>0&&S.Move==ELeviathan::Hunt;
    const FVector AlongHull=(Crowded||Passing)?FRotator(0.,S.Physics.HullYaw,0.).Vector():FVector::ZeroVector;
    double Carry=Stress;
    auto Slew=[&](int32 Index,FQuat Goal,double Limit){
        if(!Previous)return Goal;
        const double Error=Previous[Index].AngularDistance(Goal);
        if(Error<.000001)return Goal;
        if(Carry<=0.)return Error>Dt*Limit?FQuat::Slerp(Previous[Index],Goal,Dt*Limit/Error):Goal;
        const double Turning=Ramp(19.*Dt,63.*Dt,Turn);
        const double Rate=Crab?31.:46.-25.*Turning;
        const double MaxSpeed=Limit*(Crab?1.:1.-.37*Turning);
        const double Free=Dt*(Crab?0.:0.61);
        const double Arc=Free+FMath::Max(0.,Error-Free)*(1.-FMath::Exp(-Rate*Dt));
        const double Distance=FMath::Lerp(Dt*Limit,FMath::Min(Arc,Dt*MaxSpeed),Carry);
        return FQuat::Slerp(Previous[Index],Goal,FMath::Min(1.,Distance/Error));
    };
    int32 CountFeet=0;
    for(int32 I=1;I<Num&&CountFeet<6;I++){
        const auto Which=Bind->Role[I];
        if(Crab?Which!=Part::Toe:Which!=Part::Paw&&Which!=Part::Heel)continue;
        const int32 Mid=Bind->Parent[I],Base=Mid>0?Bind->Parent[Mid]:-1;
        if(Base<=0)continue;
        auto& Foot=Feet[CountFeet++];
        const bool Reverse=Which==Part::Heel||(Crab&&Bind->Order[I]==1);
        const double Phase=FMath::Fmod(Stride+((Bind->Side[I]<0)!=Reverse?1.:0.),2.);
        const bool Raking=S.Move==ELeviathan::Rake&&Which==Part::Paw&&Bind->Side[I]==S.WakeMemory.Side(S.Pattern);
        const double Unload=!Crab&&Which==Part::Paw?1.:0.;
        const double Active=Raking?0.:Available*(1.-Ramp(1.,8.,SpinalRise)*Unload);
        FVector Root=Link[Base].GetLocation();
        const double Surface=FTideFrame::Floor-Bind->Tip[I].Z;
        const double Stance=Which==Part::Heel?1.75:Which==Part::Paw?.82:0.;
        // Replant behind the original stance only when the wind-up is
        // deeper than an ordinary neck recoil. Loaded feet keep their pins.
        const double Behind=FMath::Min(0.,Extension+3.4)*(Crab?.38:.86);
        FVector Nominal=S.Foe+Basis.RotateVector(Bind->Rest[I]+FVector(Behind,Bind->Side[I]*Stance,0.));
        Nominal.Z=Surface;
        if(!Previous||Foot.Plant<.001f){
            Foot.Pin=Foot.From=Foot.Last=Nominal;
            Foot.Yaw=Foot.StartYaw=S.FoeYaw;
            Foot.Bearing=true;
            if(!Previous)Foot.Plant=float(Active);
        }
        // Pressure can stop abruptly when the palm opens. Relax each foot
        // over the following beat so its next stroke still has inertia.
        // A newly hoisted shell starts folding from the active stride.
        if(Crab&&Anchored&&Foot.Reaction==0.f)Foot.Reach=float(Ramp(.06,3.,Speed));
        Foot.Reaction=Anchored?1.f:float(Foot.Reaction*FMath::Exp(-11.*Dt));
        if(Foot.Reaction<.003f)Foot.Reaction=0.f;
        const double Drive=FMath::Max(Stress,double(Foot.Reaction));
        const FVector Motion=Nominal-Foot.Last;
        // During a planted brace, a contact projection can drag the root
        // sideways. Separate it from the commanded rigid-body displacement.
        const FVector Drift=S.FoeV*Dt+(FVector::UpVector^(Nominal-S.Foe))*FMath::DegreesToRadians(DeltaYaw);
        const double Shock=Ramp(0.059,0.19,(Motion-Drift).Size2D());
        Carry=FMath::Max(Drive,Shock);
        const FVector Step=FMath::Lerp(Drift,Motion*(1.-FMath::Exp(-14.*Dt)),Drive);
        Foot.Last=FMath::Lerp(Nominal,Foot.Last+Step,Drive);
        Foot.Reach+=float((Ramp(.06,3.,Speed)-Foot.Reach)*(1.-FMath::Exp(-11.*Dt)));
        const double Weight=FMath::Lerp(Ramp(.06,3.,Speed),double(Foot.Reach),Carry);
        // Overlap the supporting tripods during a lateral rake. The new
        // bearing must take weight before the trailing foot leaves the bed.
        const double Duty=(Crab?.81:1.)-(Crab?.16:.39)*Ramp(0.,.49,WeightShift);
        // A widening swing window can catch a grounded forefoot in the
        // descending half of a stroke it never started. Keep the bearing
        // until the next lift instead of racing to a near-final footprint.
        const bool MissedLift=Previous&&Foot.Bearing&&Which==Part::Paw&&S.Move==ELeviathan::Recover&&
            Foot.Plant>.97f&&Active>.9&&Phase>.5*Duty;
        const bool Moving=Phase<Duty&&Weight>.01&&!MissedLift;
        const double U=Ramp(0.,Duty,Phase);
        const double Lift=Moving?FMath::Sin(PI*Phase/Duty)*Weight*Duty:0.;
        if(Moving){
            if(Foot.Bearing){Foot.From=Foot.Pin;Foot.StartYaw=Foot.Yaw;}
            const FVector FreeLead=Step.GetClampedToMaxSize2D(17.*Dt)*(.47*HalfStride*Weight/FMath::Max(.001,17.*Dt));
            const FVector Lead=FMath::Lerp(Motion.GetSafeNormal2D()*(.47*HalfStride*Weight),FreeLead,Carry);
            const FVector Wanted=FMath::Lerp(Foot.From,Nominal+Lead,U);
            const FVector LastPin=Foot.Pin;
            const FVector Shift=Wanted-LastPin;
            const bool Replant=S.Move==ELeviathan::Recover&&Foot.Plant>.97f&&Active>.9;
            const FVector Path=(Foot.Pin-Foot.From).GetSafeNormal2D();
            const double Backwards=-(Shift|Path);
            // During a turn a planted forelimb can be knocked onto a
            // different arc. Do not fold it an entire stride backwards in
            // one tick. Forward travel and the loaded footprint stay free.
            if((Which==Part::Paw||(Replant&&Which==Part::Heel))&&Backwards>Dt*94.){
                const double Response=Ramp(Dt*94.,Dt*182.,Backwards);
                Carry=FMath::Max(Carry,Response);
                Foot.Pin=FMath::Lerp(Wanted,Foot.Pin+Shift.GetClampedToMaxSize2D(Dt*54.),Response);
            }else Foot.Pin=Wanted;
            // A foot recovering after a push can be pulled straight across
            // its previous path. Ease out this transverse component without
            // shortening the stride along the walking direction.
            if(Replant&&Which==Part::Paw){
                const FVector Advance=Foot.Pin-LastPin;
                const double CrossStep=(Advance^Path).Z;
                const double Across=FMath::Abs(CrossStep);
                if(Across>50.*Dt&&Across*Across>.81*Advance.SizeSquared2D()){
                    const double Bias=Ramp(50.*Dt,77.5*Dt,Across)*Ramp(.90,1.,Across/Advance.Size2D());
                    Carry=FMath::Max(Carry,.84*Bias);
                    Foot.Pin+=(FVector::UpVector^Path)*(CrossStep*(1.-22.5*Dt/Across)*Bias);
                }
            }
            Foot.Pin.Z=Surface+Lift*(Crab?1.57:2.23);
            Foot.Yaw=Foot.StartYaw+FMath::FindDeltaAngleDegrees(Foot.StartYaw,S.FoeYaw)*float(U);
        }else{
            Foot.Pin.Z=Surface;
            Foot.From=Foot.Pin;
        }
        Foot.Bearing=!Moving&&Active>.9;
        Foot.Plant=FMath::FInterpTo(Foot.Plant,float(Active),float(Dt),12.f);
        if(Foot.Plant<=.001f)continue;
        const FVector First=Bind->Local[Mid],Second=Bind->Local[I];
        const FVector Neutral=(First+Second).GetSafeNormal();
        // An almost straight shank still has a deterministic outward bend.
        // Keep the preferred pole perpendicular to the *rest* direction.
        const FVector Bend=First-Neutral*(First|Neutral)+FVector(0.,Bind->Side[I]*Stance*1.52,0.);
        const FVector Side=FVector(.03,Bind->Side[I],.47);
        const FVector Pole=Basis.RotateVector(Bend.GetSafeNormal(1.e-5,Side.GetSafeNormal()));
        const FQuat PlantAngle=FRotator(-7.*Lift,Foot.Yaw,0).Quaternion();
        const FQuat Toe=FQuat::Slerp(Link[I].GetRotation(),PlantAngle,Foot.Plant);
        const FQuat Sole=Slew(I,Toe,5.6);
        FVector Target=FMath::Lerp(Link[I].GetLocation(),Foot.Pin,Foot.Plant);
        // On a bent foot the outside tooth, not the rest-position sole,
        // can be lowest. Account for that before solving knee and ankle.
        double FloorZ=Surface;
        if(Sole.RotateVector(FVector::UpVector).Z<.999999){
            Link[I]=FTransform(Sole,Target);
            FVector Low;
            if(Carapace::Below(*this,I,Target.Z+Bind->Tip[I].Z,Low)){
                FloorZ=Target.Z+FTideFrame::Floor-Low.Z;
            }
        }
        Target.Z+=FMath::Max(0.,FloorZ-Target.Z)*Contact;
        if(Crab&&Contact>.01){
            // A six-legged body has a third driven link at the shell. The
            // short outer links cannot on their own keep a tripod down while
            // the shell pitches. Lower the coxa before the knee reaches full
            // extension. Keep the shell pin fixed and retain a small bend.
            const int32 Hip=Bind->Parent[Base];
            const FVector Pin=Link[Hip].GetLocation();
            const FQuat Free=Link[Hip].GetRotation();
            const FVector Local=Bind->Local[Base];
            const FVector Axis=Free.RotateVector(Local);
            const double Radius=Axis.Size();
            const double Reach=First.Size()+Second.Size()-.5;
            const double Z=FMath::Clamp(FloorZ+Reach-Pin.Z,-Radius+.002,Axis.Z);
            const FVector Across=Axis.GetSafeNormal2D(1.e-8,Basis.RotateVector(Side.GetSafeNormal2D()));
            const FVector Lower=Across*FMath::Sqrt(FMath::Max(0.,Radius*Radius-Z*Z))+FVector::UpVector*Z;
            const FQuat HingeTarget=FQuat::Slerp(Free,(Align(Axis,Lower)*Free).GetNormalized(),Contact);
            // The asymmetrical middle socket on the starboard side
            // runs under a low spiral ridge. Keep the coxa behind the
            // lip before solving the two remaining segments for the toe.
            FQuat Coxa=HingeTarget;
            if(Bind->Order[Base]==1&&Bind->Side[Base]>0){
                const auto Ahead=Link[0].GetRotation().RotateVector(FVector::ForwardVector).GetSafeNormal2D();
                const auto Span=Coxa.RotateVector(Local);
                const double Forward=Span|Ahead;
                const double Lead=2.7;
                if(Forward>Lead){
                    const auto Out=FVector::UpVector^Ahead;
                    const double SideSpan=FMath::Sqrt(FMath::Max(0.,Span.SizeSquared2D()-Lead*Lead));
                    const auto TargetSpan=Ahead*Lead+Out*SideSpan+FVector::UpVector*Span.Z;
                    Coxa=(Align(Span,TargetSpan)*Coxa).GetNormalized();
                }
            }
            const FQuat Fixed=Slew(Hip,Abyss::Collar(Link[Bind->Parent[Hip]].GetRotation(),Coxa,Local,27.),3.16);
            Link[Hip]=FTransform(Fixed,Pin);
            Root=Link[Hip].TransformPosition(Local);
        }
        FTransform A,B;
        Limb(Basis,Root,Target,First,Second,Pole,A,B);
        // A fast change of heading can put a fixed heel beneath the
        // abdomen. Give the shin room before the ankle crosses the hip.
        const double Inboard=Which==Part::Heel?1.-Ramp(.81,1.08,Link[0].InverseTransformPosition(Target).Y/Bind->Rest[I].Y):0.;
        const double Space=FMath::Max(Inboard,Ramp(0.,.88,WeightShift));
        const FQuat Upper=Crab?A.GetRotation():Abyss::Abduct(Link[0].GetRotation(),A.GetRotation(),First,Bind->Side[I],Which==Part::Heel,Space);
        FQuat Hinge=Slew(Base,Crab?Abyss::Collar(Link[Bind->Parent[Base]].GetRotation(),Upper,First,28.):Upper,5.1);
        FQuat Lower=B.GetRotation();
        if(Which==Part::Heel){
            // A fixed foot should not force all the torso's yaw into the
            // calf. Release twist around the ankle axis without sliding the sole.
            const FQuat Body=Link[0].GetRotation();
            const FQuat Solved=Body*Align(Second,Body.Inverse().RotateVector(Lower.RotateVector(Second)));
            const FQuat Untwist(Second.GetSafeNormal(),FMath::DegreesToRadians(Bind->Side[I]*5.4*Space));
            Lower=(FQuat::Slerp(Lower,Solved,.62)*Untwist).GetNormalized();
        }
        FQuat Shank=Slew(Mid,Crab?Abyss::Collar(Hinge,Lower,Second,32.):Lower,5.6);
        if((Crowded||Passing)&&(Crab||Which==Part::Paw)){
            const FVector At=Landmark[Crab?Mid:I];
            const FVector NearHull=FMath::ClosestPointOnSegment(At,S.Boat-AlongHull*22.,S.Boat+AlongHull*22.);
            const double Shelter=1.-Ramp(15.,23.,(At-NearHull).Size2D());
            if(Shelter>0.){
                // Budget motion at both the knee and ankle relative to the
                // moving shoulder. A folding knee can travel far while the
                // ankle itself is nearly stationary. Keep its vertical arc.
                const FVector WasA=Previous[Base].RotateVector(First),WasB=Previous[Mid].RotateVector(Second);
                const FVector NowA=Hinge.RotateVector(First),NowB=Shank.RotateVector(Second);
                const FVector StepA=NowA-WasA,StepB=NowB-WasB;
                const double Travel=FMath::Max(StepA.Size2D(),(StepA+StepB).Size2D());
                if(Travel>(Crowded?62.:108.)*Dt){
                    const double Planted=Crowded?1.:.65*Ramp(108.*Dt,134.*Dt,Travel);
                    const double Ease=FMath::Min((Travel-62.*Dt)/Travel,.87)*Shelter*Planted;
                    auto Brake=[&](const FVector& From,const FVector& To,FQuat& Joint,const FQuat& Prior,double Rate){
                        const FVector Plane=FMath::Lerp(To,From,Ease);
                        const FVector Aim=Plane.GetSafeNormal2D(1.e-8,To.GetSafeNormal2D())*To.Size2D()+FVector::UpVector*To.Z;
                        const FQuat Adjusted=(Align(To,Aim)*Joint).GetNormalized();
                        const double Delta=Prior.AngularDistance(Adjusted);
                        Joint=Delta>Rate*Dt?FQuat::Slerp(Prior,Adjusted,Rate*Dt/Delta):Adjusted;
                    };
                    Brake(WasA,NowA,Hinge,Previous[Base],5.1);
                    Brake(WasB,NowB,Shank,Previous[Mid],5.6);
                }
            }
        }
        if(Contact>.95){
            // Start loading the incoming tripod before the departing toe
            // unloads. Use its actual swing height as the target; a yawing
            // shell must not leave the foot hanging when weight transfers.
            const bool Landing=Crab&&Moving&&U>(Drive>0.?.34:.54);
            // The touchdown arc starts to carry its own weight near the apex.
            // Switching abruptly to the entire arc height would reverse a bent
            // knee before the bearing tripod had time to change.
            const double Arc=Crab&&Moving?Ramp(.04,.78,U):0.;
            double Minimum=FloorZ+FMath::Max(0.,Target.Z-FloorZ)*Arc-Root.Z;
            const bool Loaded=(Foot.Bearing||Landing)&&Foot.Plant>.97f&&(Crab||SpinalRise+WeightShift>.01);
            if(Crab&&Loaded&&Drive>0.){
                // Blend the downward stroke only. A point that would pass
                // through the bed must still be raised without a delay.
                const double Touch=Landing?FMath::Lerp(U>.54?1.:0.,Ramp(.34,.86,U),Drive):1.;
                const double BearingFraction=Touch*Ramp(.90,1.,Active);
                if(BearingFraction<1.){
                    const double At=Hinge.RotateVector(First).Z+Shank.RotateVector(Second).Z;
                    if(At>Minimum)Minimum=FMath::Lerp(At,Minimum,BearingFraction);
                }
            }
            Abyss::Brace(Previous,Base,Mid,Dt,First,Second,Minimum,Hinge,Shank,Loaded);
        }
        Link[Base]=FTransform(Hinge,Root);
        Link[Mid]=FTransform(Shank,Link[Base].TransformPosition(First));
        Link[I]=FTransform(Sole,Link[Mid].TransformPosition(Second));
    }
}
