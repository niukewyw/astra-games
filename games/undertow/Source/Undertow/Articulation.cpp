#include "Sounding.h"
#include "JointSolve.h"
#include "BearingPads.h"

namespace Pivots
{
    static const FVector Up(0,0,1),Down(0,0,-1);

    static FQuat Orient(const FQuat& Frame,FVector Rest,FVector Direction)
    {
        return (TideIK::Align(Frame.RotateVector(Rest),Direction)*Frame).GetNormalized();
    }

    // The bore is displaced from the elbow, so aim from the rotating mouth of
    // the carriage. Solve for an axis through the target instead of bending a
    // launched round back toward it. Out-of-reach shots remain on the real bore.
    static FQuat Sight(FVector Pivot,FVector Target,FVector Offset,double Facing)
    {
        FQuat Q=FRotator(69.,Facing,0).Quaternion();
        for(int I=0;I<5;I++){
            const FRotator A=(Target-Pivot-Q.RotateVector(Offset)).Rotation();
            Q=FRotator(90.+A.Pitch,A.Yaw,0).Quaternion();
        }
        return Q;
    }

    static FQuat ClearFloor(FQuat Orientation,FVector Origin,FVector Probe,double Margin,FVector Ahead)
    {
        const FVector V=Orientation.RotateVector(Probe);
        const double Limit=FTideFrame::Floor+Margin-Origin.Z;
        if(V.Z>=Limit)return Orientation;
        // Solve the ground contact on the joint sphere. Lifting a tool must
        // never change the length of either arm segment or move an anchor.
        const double Z=FMath::Clamp(Limit,-V.Size()+.001,V.Size()-.001);
        const FVector H=V.GetSafeNormal2D(.0001,Ahead);
        const FVector Goal=H*FMath::Sqrt(FMath::Max(0.,V.SizeSquared()-Z*Z))+Up*Z;
        return (TideIK::Align(V,Goal)*Orientation).GetNormalized();
    }

    // A resting palm supports weight through the underside of the fingers.
    // Project the actual support vertex, then repeat if rolling the wrist
    // changes the contacting digit. Never extend a wrist to fake contact.
    static FVector GripPad(int32 Frame,double Side,const FQuat& Q)
    {
        FVector N=Q.UnrotateVector(Up);N.Y*=Side;
        FVector Pad=BearingPads::Palm(Frame,N);
        Pad.Y*=Side;
        return Q.RotateVector(Pad);
    }

    static FQuat SeatHand(int32 Frame,double Side,FVector Origin,FQuat Q,FVector Ahead,double Reserve)
    {
        for(int32 Pass=0;Pass<5;++Pass){
            const FVector V=GripPad(Frame,Side,Q);
            const double Z=FMath::Clamp(FTideFrame::Floor+.025-Origin.Z,-V.Size()+Reserve,V.Size()-.00001);
            if(FMath::Abs(Z-V.Z)<.0005)break;
            const FVector Target=V.GetSafeNormal2D(.00001,Ahead)*FMath::Sqrt(FMath::Max(0.,V.SizeSquared()-Z*Z))+Up*Z;
            Q=(TideIK::Align(V,Target)*Q).GetNormalized();
        }
        return Q;
    }

    static double ShinClearance(int32 Frame,const FTransform& Lower)
    {
        const FVector N=Lower.GetRotation().UnrotateVector(Up);
        return Lower.GetLocation().Z-FTideFrame::Floor+(N|BearingPads::Shin(Frame,N));
    }

    static double FloorLimit(const FTideFrame& Spec,const FQuat& HipFrame,FVector Origin,
        const FStrider& Foot,int32 I)
    {
        const FVector Offset=HipFrame.RotateVector(FTideFrame::Side(Spec.Hip-Spec.Pelvis,I));
        const double Reach=(Spec.Knee-Spec.Hip).Size()+(Spec.Foot-Spec.Knee).Size()-.064;
        const double Gap2=(Origin+Offset-Foot.At).SizeSquared2D();
        const double Below=FMath::Sqrt(FMath::Max(0.,Reach*Reach-Gap2));
        return Foot.At.Z+Below-Offset.Z;
    }
}

static void PlaceLeftPorts(FMachine& R,const FSounding& S,const FCarriage& Track)
{
    const FVector Up=FVector::UpVector,Down=FVector::DownVector;
    const auto& Spec=S.Frame();
    R.CutRoot=R.Elbow[0].TransformPosition(FTideFrame::Blade()+Up*Track.First());
    R.CutTip=R.Elbow[0].TransformPosition(Spec.BladeEnd()+Up*Track.Third());
    R.CutMateBase=R.CutRoot;
    R.CutMate=R.CutTip;
    R.HammerFace=R.CutTip;R.HammerAxis=FVector::ZeroVector;
    if(S.FrameId==2){
        const FVector Spacing=R.Elbow[0].TransformVectorNoScale(FTideMelee::Fork(0.));
        const FVector FarSpan=R.Elbow[0].TransformVectorNoScale(FTideMelee::Fork(32.));
        const FVector Tip=R.CutTip+R.Elbow[0].TransformVectorNoScale(FTideMelee::Curve());
        R.CutMateBase=R.CutRoot-Spacing;R.CutMate=Tip-FarSpan;
        R.CutRoot+=Spacing;R.CutTip=Tip+FarSpan;
    }else if(S.FrameId==1){
        R.HammerAxis=R.Elbow[0].TransformVectorNoScale(-FTideFrame::BladeAxis());
        R.HammerFace=R.Elbow[0].TransformPosition(FTideMelee::HammerOffset()+Up*Track.Third())+R.HammerAxis*6.25;
    }
    R.Muzzle=R.Elbow[0].TransformPosition(Spec.Rail()+Up*Track.End());
    R.Bore=R.Elbow[0].TransformVectorNoScale(Down);
    R.Socket=R.Elbow[0].TransformPosition(Spec.Bolt());
}

static FVector ElbowRelief(const FSounding& S)
{
    const double Load=TideIK::Ramp(0.,.115,S.Physics.Motion.GripTime);
    // Under sustained load the salvage rig brings the elbow a little in,
    // keeping the far edge of the upper arm clear of a projecting brow.
    const double LoadSplay=-.5*S.Physics.Motion.HandSpring*TideIK::Ramp(.3,1.2,S.Physics.Motion.GripTime);
    const double Outside=S.BeastId==0?(S.FrameId==1?4.5+LoadSplay:9.):
        S.BeastId==2&&S.FrameId!=1?9.7:1.9;
    return (S.Broadside()*Outside+S.Forward()*(Outside>2.?4.:0.))*Load;
}

bool TideSupport::Plant(FMachine& R,const FSounding& S,int32 Side,FVector Anchor)
{
    const auto& Spec=S.Frame();
    const FVector Hip=R.Femur[Side].GetLocation();
    const FVector Upper=FTideFrame::Side(Spec.Knee-Spec.Hip,Side);
    const FVector Lower=FTideFrame::Side(Spec.Foot-Spec.Knee,Side);
    if((Anchor-Hip).Size()>Upper.Size()+Lower.Size()-.02)return false;
    const auto A=R.Femur[Side].GetRotation();
    const auto B=R.Tibia[Side].GetRotation();
    FTransform Thigh,Shin;
    TideIK::Limb(A,Hip,Anchor,Upper,Lower,R.Tibia[Side].GetLocation()-Hip,Thigh,Shin);
    const FQuat NewShin=(TideIK::Align(B.RotateVector(Lower),Anchor-Shin.GetLocation())*B).GetNormalized();
    if(Thigh.GetRotation().AngularDistance(A)>.075||NewShin.AngularDistance(B)>.075)return false;
    R.Femur[Side]=Thigh;
    R.Tibia[Side]=FTransform(NewShin,Shin.GetLocation());
    R.Ankle[Side]=FTransform(R.Ankle[Side].GetRotation(),R.Tibia[Side].TransformPosition(Lower));
    return true;
}

// A side pull brings the long forearm past the upper edge of the thigh.
// Open the elbow around the line through the two pinned joints before the
// skin catches, even if the operator lets go of the movement keys.
static double HipRelief(const FMachine& R,const FSounding& S)
{
    if(S.FrameId==1){
        // A loaded palm follows its material point. Pivot the thick
        // upper arm about the two seated bearings before the exchange
        // drags the sleeve across the brow.
        const auto Root=R.Shoulder[0].GetLocation();
        const auto Pin=R.LeftHand.GetLocation();
        const auto Axis=(Pin-Root).GetSafeNormal();
        const auto Joint=R.Elbow[0].GetLocation();
        const auto Out=R.Chest.TransformVectorNoScale(FVector(.85,-1.,0.).GetSafeNormal());
        const double Edge=(Joint-R.Chest.GetLocation())|Out;
        if(Edge>=26.7)return 0.;
        const auto Radial=Joint-Root-Axis*((Joint-Root)|Axis);
        const double A=Radial|Out,B=(Axis^Radial)|Out;
        const double Span2=A*A+B*B;
        if(Span2<.01)return 0.;
        const double Target=FMath::Min(FMath::Sqrt(Span2),A+26.7-Edge);
        const double Sweep=FMath::Atan2(FMath::Abs(B),A)-FMath::Atan2(
            FMath::Sqrt(FMath::Max(0.,Span2-Target*Target)),Target);
        return (B<0.?-1.:1.)*FMath::Clamp(FMath::RadiansToDegrees(Sweep),0.,126.)*
            TideIK::Ramp(.001,.076,S.Physics.Motion.GripTime);
    }
    if(S.FrameId!=2)return 0.;
    const auto Local=R.Spine.InverseTransformPosition(R.Elbow[0].GetLocation());
    // Carry the elbow outside the hip before the turning torso closes
    // on it. The shoulder and captured hand are the two fixed pins.
    if(S.Physics.Motion.ThrowTime>0.f){
        const auto Out=R.Chest.TransformVectorNoScale(-FVector::RightVector);
        const auto Hinge=R.Elbow[0].GetLocation();
        const auto Root=R.Shoulder[0].GetLocation();
        const double Room=(Hinge-R.Chest.GetLocation())|Out;
        if(Room<22.2){
            const auto Axis=(R.LeftHand.GetLocation()-Root).GetSafeNormal();
            const auto Radial=Hinge-Root-Axis*((Hinge-Root)|Axis);
            const double A=Radial|Out,B=(Axis^Radial)|Out;
            const double Side=FMath::Clamp(22.2-Room+A,0.,FMath::Sqrt(A*A+B*B));
            const double Span=FMath::Sqrt(FMath::Max(0.,A*A+B*B-Side*Side));
            if(B<-.1){
                const double Reach=FMath::Atan2(-B,A)-FMath::Atan2(Span,Side);
                return -FMath::Clamp(FMath::RadiansToDegrees(Reach),0.,128.)*
                    TideIK::Ramp(.0001,.136,S.Physics.Motion.GripTime);
            }
        }
    }
    return -27.*TideIK::Ramp(-18.5,-14.1,Local.Y)*TideIK::Ramp(.8,4.1,Local.X)*
        (1.-TideIK::Ramp(2.4,8.,FMath::Abs(Local.Z)));
}

// The wrist and shoulder pins determine an elbow circle, not a unique
// elbow. Near full flexion the projected pole can pass through its axis.
// Continue from the last loaded bearing, preserving both link lengths and
// the exact wrist pin as the elbow finds its new side of the circle.
static void FollowGrip(FMachine& R,const FSounding& S)
{
    const auto& Previous=S.Physics.StartMachine;
    if(!Previous.Primed||S.Physics.Motion.GripTime<=.001f)return;
    const auto& Arm=R.Shoulder[0];const auto& Cuff=R.Elbow[0];
    const auto& A=Previous.Shoulder[0];const auto& B=Previous.Elbow[0];
    constexpr double Budget=.112;
    if(Arm.GetRotation().AngularDistance(A.GetRotation())<=Budget&&
       Cuff.GetRotation().AngularDistance(B.GetRotation())<=Budget)return;
    const FVector Root=Arm.GetLocation(),Pin=R.LeftHand.GetLocation();
    const auto Axis=(Pin-Root).GetSafeNormal();
    if(Axis.IsNearlyZero())return;
    const auto Target=Cuff.GetLocation()-Root;
    const auto Before=B.GetLocation()-A.GetLocation();
    const auto Centre=Axis*(Target|Axis);
    const auto Pole=Target-Centre;
    const auto Old=Before-Axis*(Before|Axis);
    FVector Offset=Target;
    if(!Old.IsNearlyZero()&&!Pole.IsNearlyZero()){
        const auto From=Old.GetSafeNormal();
        const double Swing=FMath::Atan2(Axis|(From^Pole),From|Pole);
        const double Range=.068*FMath::Min(Target.Size(),(Pin-Cuff.GetLocation()).Size())/Pole.Size();
        if(FMath::Abs(Swing)>Range)
            Offset=Centre+FQuat(Axis,FMath::Clamp(Swing,-Range,Range)).RotateVector(From)*Pole.Size();
    }
    // The two candidate rotations both map the authored bone to the
    // accepted bearing. Their only difference is twist about that bone.
    const auto Turn=[](const FTransform& Prior,FVector OldAxis,const FTransform& Wanted,FVector Aim,FVector Chosen){
        const auto Held=(TideIK::Align(OldAxis,Chosen)*Prior.GetRotation()).GetNormalized();
        const auto Next=(TideIK::Align(Aim,Chosen)*Wanted.GetRotation()).GetNormalized();
        const double Twist=Held.AngularDistance(Next);
        if(Twist<.052)return Next;
        return FQuat::Slerp(Held,Next,.052/Twist).GetNormalized();
    };
    FVector Joint=Root+Offset;
    const auto Fore=Previous.LeftHand.GetLocation()-B.GetLocation();
    auto Upper=Turn(A,Before,Arm,Target,Offset);
    auto Lower=Turn(B,Fore,Cuff,Pin-Cuff.GetLocation(),Pin-Joint);
    double Peak=FMath::Max(A.GetRotation().AngularDistance(Upper),B.GetRotation().AngularDistance(Lower));
    if(Peak>2.*Budget&&Pole.SizeSquared()>1.e-8){
        // The shoulder moved under load. A pole taken from the upper link
        // alone can turn the forearm much farther than the shoulder.
        const auto Tail=Pin-Root-Centre;
        const auto UpperScale=1./FMath::Max(1.e-8,Before.Size()*Target.Size());
        const auto LowerScale=1./FMath::Max(1.e-8,Fore.Size()*(Pin-Cuff.GetLocation()).Size());
        const double Radius2=Pole.SizeSquared();
        const auto TryBearing=[&](FVector Bearing){
            if(Bearing.SizeSquared()<1.e-16)return;
            const auto Lever=Centre+Bearing.GetSafeNormal(1.e-16)*FMath::Sqrt(Radius2);
            const auto Hinge=Root+Lever;
            const auto Lift=Turn(A,Before,Arm,Target,Lever);
            const auto Swing=Turn(B,Fore,Cuff,Pin-Cuff.GetLocation(),Pin-Hinge);
            const double Cost=FMath::Max(A.GetRotation().AngularDistance(Lift),B.GetRotation().AngularDistance(Swing));
            if(Cost+.00001<Peak){Peak=Cost;Upper=Lift;Lower=Swing;Joint=Hinge;}
        };
        const auto Other=Axis*(Fore|Axis)-Fore;
        TryBearing(Old);
        TryBearing(Other);
        // On this hinge circle each link's direction cosine is affine
        // in its bearing. The worst turn is smallest at an extremum of
        // either cosine or where both agree. Include the bounded twist
        // when scoring the resulting orientations.
        const auto Delta=Old*UpperScale-Other*LowerScale;
        const auto Length2=Delta.SizeSquared();
        if(Length2>1.e-16){
            const double Bias=(Tail|Fore)*LowerScale-(Centre|Before)*UpperScale;
            const auto Foot=Delta*(Bias/Length2);
            const double Margin=Radius2-Foot.SizeSquared();
            if(Margin>=0.){
                const auto Side=(Axis^Delta)*FMath::Sqrt(Margin/Length2);
                TryBearing(Foot+Side);
                TryBearing(Foot-Side);
            }
        }
    }
    const auto Basis=R.Chest.GetRotation().Inverse();
    R.Shoulder[0]=FTransform(Upper,Root);
    R.Elbow[0]=FTransform(Lower,Joint);
    R.UpperLocal[0]=(Basis*Upper).GetNormalized();
    R.LowerLocal[0]=(Basis*Lower).GetNormalized();
    PlaceLeftPorts(R,S,FCarriage(S));
}

void FMachine::Solve(const FSounding& S,float Dt)
{
    using namespace TideIK;
    using namespace Pivots;
    const FDynamics& P=S.Physics;
    const auto& M=P.Motion;
    const auto& Spec=S.Frame();
    const double ExtraSize=S.Locked&&P.Animal.Bind?P.Animal.Bind->Morphology()-1.:0.;
    const bool Snap=!Primed||Dt<=0;
    const FQuat WristRest=Snap?FQuat::Identity:(Elbow[0].GetRotation().Inverse()*LeftHand.GetRotation()).GetNormalized();
    PalmCommitted=false;
    if(S.FrameId==1&&!S.Left&&!P.Line.Live){
        // Rotate the unloaded saddle clear of the outside of the arm.
        // Hold through the knee transfer and feed back at the motor rate.
        const double Weight=FMath::Max(0.,double(M.Down));
        const double Reset=.80*FMath::Sqrt(Weight)+.49*M.Rise-.09;
        const double HoldBack=Ramp(.01,.20,M.Rise)*FMath::Clamp(Reset,0.,1.);
        const float Target=float(FMath::Max(HoldBack,Ramp(0.,1.,Weight)));
        GuideBank=Snap?Target:FMath::Clamp(Target,GuideBank-2.82f*Dt,GuideBank+3.08f*Dt);
    }else GuideBank=0.f;
    FCarriage Track(S);
    // Follow the material point with the forearm once the jaws close.
    if(!Snap&&S.Left==0&&P.LastSlide.Tool==0&&M.HeldPart>=0)
        Track.PalmShift=PalmDrive;
    // Return from a contact stop at the hydraulic feed rate.
    if(!Snap){
        const auto Request=Track.PalmShift-PalmDrive;
        const double Rate=S.Left==1?126.:47.;
        Track.PalmShift=PalmDrive+Request.GetClampedToMaxSize(double(Dt)*Rate);
    }
    PalmDrive=Track.PalmShift;
    PalmCommitted=true;
    const double T=S.Clock;
    const FVector Front=S.Forward(),Across=S.Broadside();
    const FQuat Frame=FRotator(0,S.Heading,0).Quaternion();
    const FQuat Hips=FRotator(0,M.HipYaw,0).Quaternion();
    const double Walk=FMath::Clamp(P.GroundSpeed/Spec.Advance,0.,1.);
    const double Roll=P.Carrier.Pos.Y;
    const double Wind=S.PunchCycle();
    const double Smash=Window(.07,.384,.51,.991,Wind);
    const bool Hook=M.ComboStep==2;
    const bool Finish=M.ComboStep==3;
    const double Pull=FMath::Max(double(S.Charge),S.Recoil>0?FMath::Lerp(.5,1.,double(S.StoredCharge))*(1-Ramp(.03,.35,Wind)):0.);
    const double Stab=Window(.203,.405,.465,.74,Wind);
    const double Slash=P.BladeBlocked&&S.Sweep>0?
        (1.-P.BladeStop/1.01)*(1.-Ramp(.0,.075,double(P.BladeStop-S.Sweep))):
        S.Sweep>0?(1.01-S.Sweep)/1.01:0.;
    SlicePass=S.Left==1?FTideMelee::Pass(S.FrameId,S.Sweep):0;
    SlicePhase=S.Left==1?Slash:0.;
    // The body leads the shoulder, the shoulder leads the cutting edge.
    // A large sword needs the whole stroke for acceleration and braking.
    const double Swish=Ramp(.0,.535,Slash);
    const double Fold=1.-Ramp(.62,1.,Slash);
    const double SetSword=Slash>0.?FMath::Lerp(double(S.Force),1.,Ramp(0.,.295,Slash)):double(S.Secondary);
    const double Draw=S.Left!=1?0.:S.FrameId==0?SetSword*(1.-Swish):
        Slash>0?FMath::Max(double(S.Force),Ramp(0,.16,Slash))*(1.-Ramp(.14,.53,Slash)):S.Secondary;
    const double Deploy=S.Left==1?S.Extension:0.;
    const double Drive=Ramp(.218,.591,Slash);
    const double Return=Ramp(.407,.676,Slash);
    const double Crossing=Ramp(.078,.335,Slash)-Return;
    // Deliberate pitch in free aim lowers the entire chain into the
    // water. During tracking the target's own height owns this motion.
    const double Dive=S.Locked?0.:Ramp(12.,40.,-double(S.Pitch))*Window(.045,.419,.62,.967,Slash);
    const double Stamp=S.FrameId==1?Drive*Fold*Deploy:0.;
    const double Hew=S.FrameId==0?.47*Swish*(1.-Ramp(.549,1.,Slash))*Deploy:S.FrameId==1?.29*Stamp:
        (.61*Crossing-.39*Return)*Fold*Deploy;
    // A tall horned opponent calls for a wide outside pick-up. Preserve
    // the established clearance on a lock change during the active stroke.
    // The overhead wind-up occupies the left shoulder lane. If that
    // lane is obstructed, carry low; only a real sweep may stop the tool.
    FBlow Obstruction;
    const FVector ToolLane=S.Pilot-Across*S.Frame().Arm.Y+Up*21.;
    const bool Tight=S.FrameId==1&&S.Left==1&&S.Locked&&S.Sweep<=0.&&FMath::Abs(S.Pilot.Y)>48.&&
        Carapace::SweepHarbour(S.Region,ToolLane,ToolLane+Front*74.,2.71,Obstruction);
    const double Outline=S.FrameId==1&&S.Left==1&&S.Locked&&!Tight?
        Ramp(0.,.16,ExtraSize)*(1.-Ramp(91.,126.,S.Range())):0.;
    const double CrossHorn=S.BeastId==0?1.:0.;
    if(Snap){CrestClearance=Outline;InsideArc=CrossHorn;}
    else if(S.Sweep<=0.){
        CrestClearance+=FMath::Clamp(Outline-CrestClearance,-3.1*Dt,3.1*Dt);
        InsideArc+=FMath::Clamp(CrossHorn-InsideArc,-3.1*Dt,3.1*Dt);
    }
    const double WindYaw=Draw*(S.FrameId==0?12.:S.FrameId==1?7.+(30.-13.*InsideArc)*CrestClearance:15.);
    const double Kick=S.Afterglow/.34;
    const double Pulse=FMath::Sin(T*1.36);
    const double Step=FMath::Clamp((P.Feet[0].At-P.Feet[1].At)|Front,-17.,17.)/17.;
    // The pelvis follows the advancing leg. The shoulders wind the other
    // way; a raised weapon isolates the shoulder from this oscillation.
    const double Run=Ramp(.09,.91,M.Run);
    const double ArmLoad=FMath::Clamp(FMath::Max(P.Trigger,P.Haul)+Draw+Smash+Pull,0.,1.);
    const double CounterStep=Run*Step*(1.-ArmLoad);
    const double Brace=S.Brace;
    const double Flinch=M.Flinch,Scatter=M.ImpactSide*Flinch;
    const double Low=M.Crouch,Trip=M.Down;
    const double LegHeight=Spec.Pelvis.Z-Spec.Foot.Z;
    const double Knee=M.Kneel;
    const double Reach=M.GrabReach,Resistance=P.Hand.Pos.X;
    const double Fling=M.ThrowTime>0?1.-M.ThrowTime/.73:0.;
    // Do not wind the tug past its shoulder while the gripped point is
    // fixed. Let the hips finish the turn after the pilot releases the load.
    const double GatherLoad=S.FrameId==1?.29+.71*Ramp(.285,.452,Fling):1.;
    const double Twist=Window(.0,.32,.48,.94,Fling)*GatherLoad;
    const double Sling=Window(.31,.54,.62,.98,Fling);
    const double Recover=M.Rise;
    const double Counter=M.CounterStroke;
    const double ShoulderLean=FMath::Clamp(double(M.StepLoad)*1.4,0.,1.);
    const double FoldDepth=S.FrameId==1?.228:.314;
    const double SeatDepth=S.FrameId==1?.694:S.FrameId==2?.719:.763;
    const double LeanIn=S.FrameId==1?.68:S.FrameId==2&&S.BeastId==0?.04:.38;
    // Focus can move from a tucked jaw to a long snout in one input
    // tick. The seat must not inherit that full reach in a single step.
    double RequestedLean=S.Left==0&&S.BeastId!=2?LeanIn:1.;
    // With a captured low shoulder, shift the seat aft while the
    // extending wrist passes the front edge of the thigh armour.
    if(S.FrameId==2&&!S.Left&&M.ThrowTime>0.f&&M.HeldPart>=0&&M.HeldPart<P.Animal.Num){
        const auto Await=P.Animal.Point(M.HeldPart,M.Grip)-S.Pilot;
        const double Height=Await.Z-Spec.Pelvis.Z-FTideFrame::Floor;
        const double LowPin=(1.-Ramp(7.,18.,Height))*(1.-Ramp(23.,35.,Await.Size2D()));
        RequestedLean-=1.58*LowPin;
    }
    GripLean=Snap||Reach<.07?RequestedLean:
        FMath::Clamp(RequestedLean,GripLean-3.6*Dt,GripLean+3.6*Dt);
    const double EmptyReach=Reach*GripLean;
    const double TorsoDrop=.218*Low+FoldDepth*Knee+SeatDepth*Trip+.13*Reach+.076*Smash+.051*Twist+.101*Stamp;
    // Distribute the last part of the fall between both hands and the
    // planted heels, leaving the rear jets above the bed.
    const double SeatTravel=(S.FrameId==1?.54:S.FrameId==2?4.66:3.24)*Trip;
    const double Drop=FMath::Clamp(TorsoDrop,0.,.818)*LegHeight+SeatTravel;
    const double Sink=FMath::Lerp(P.Carrier.Pos.Z,0.,Trip);
    // The chest reacts to a new blow immediately. Side thrust reaches the
    // load-bearing hip through a slower hydraulic circuit, so the bent knee
    // does not jump laterally when struck during a fall or from the other side.
    const float Transfer=float(Scatter*1.32+M.ImpactSide*Trip*3.2+P.Damper.Pos.Y*.41
        +P.HeelLoad*.94-P.Hand.Pos.Y*.88);
    const float Demand=FMath::FInterpTo(LoadTransfer,Transfer,Dt,float(14.6*Spec.Servo));
    LoadTransfer=Snap?Transfer:FMath::FInterpConstantTo(LoadTransfer,Demand,Dt,float(17.8*Spec.Servo));
    FVector Origin=S.Pilot+Up*(Spec.Pelvis.Z+FTideFrame::Floor+Sink+.17*Pulse-Drop)
        +Across*(P.Stroke-M.SideCut*1.61+LoadTransfer)
        +Front*(-Brace*1.96-Low*2.6+ShoulderLean*1.81+Smash*3.61+EmptyReach*4.43+Resistance*1.48-Trip*2.81+Recover*2.71-Twist*2.);
    // The projecting rim on this frame is carried by the hip yaw ring.
    // Let the loaded hip trail its mate on a long stride. Reach the same
    // two foot pins and counter-steer the chest on the existing spring.
    const double StepYaw=Step*5.+Smash*(-6.)+Hew*7.;
    double StrideYaw=0.;
    if(S.FrameId==0&&!Snap){
        const FVector Fwd=Hips.RotateVector(FVector::ForwardVector);
        const double LeftTrail=(Origin-P.Feet[0].At)|Fwd;
        const double RightTrail=(Origin-P.Feet[1].At)|Fwd;
        const double Length=RightTrail-LeftTrail;
        const double Stretch=Ramp(3.9,20.4,FMath::Abs(Length))*Ramp(5.1,11.,FMath::Max(LeftTrail,RightTrail));
        const double Request=(Length>0.?20.5:-20.5)*Stretch*(1.-Ramp(.06,.49,Trip+Knee+Low));
        const FVector Last=Hips.UnrotateVector(Spine.GetRotation().RotateVector(FVector::ForwardVector));
        const double PrevYaw=FMath::Clamp(FMath::RadiansToDegrees(FMath::Atan2(Last.Y,Last.X))-StepYaw,-20.5,20.5);
        // Only a planted leg with a longitudinal offset can carry this
        // part of the yaw. A body pushed sideways must not store that
        // rotation as a stride after the feet return to the same line.
        const double Support=Ramp(0.,.28,Stretch);
        StrideYaw=FMath::Clamp(Request,PrevYaw-210.*Dt,PrevYaw+210.*Dt)*Support;
    }
    FQuat Pelvis=(Hips*FRotator(-4.1*Low+Trip*9.,StepYaw+StrideYaw,
        Roll*.27+Knee*5.1+M.ImpactSide*Trip*9.2-M.SideCut*3.4+M.RunBank*2.).Quaternion()).GetNormalized();
    // A knockdown cancels the strike immediately, while the loaded
    // hip still has to travel back from the accepted punch position.
    const bool Tripped=M.DownTime>0.f&&M.FallSpan-M.DownTime<.18f;
    // Cancelling a throw frees the target immediately. Until the arm
    // comes back in, unload the torso through the same hydraulic seat
    // even if the interrupted throw belonged to an off-focus target.
    const bool Releasing=M.HeldPart<0&&M.ThrowTime<=0.f&&M.GrabWindow<=0.f&&
        M.GrabDelay>.34f&&M.GrabReach>.25f;
    if(!Snap&&(P.SeatRecovery>0.f||Tripped||Releasing)){
        // The input and attack clocks keep running through a block.
        // On release, recover the distance between the requested seat
        // and the last accepted bearing without replaying it in one tick.
        const FVector Carried=Spine.GetLocation()+(S.Pilot-P.StartPilot);
        const double Speed=47.*Spec.Servo;
        const auto Travel=(Origin-Carried).GetClampedToMaxSize2D(Speed*Dt);
        Origin.X=Carried.X+Travel.X;Origin.Y=Carried.Y+Travel.Y;
        Origin.Z=FMath::Max(Origin.Z,Carried.Z+GripSink-62.*Dt);
    }
    // Contact and hip steering continue while the pilot falls. The
    // sliding seat can latch first. Let the bearing finish unwinding
    // at its own rate even when the initial impact interval has ended.
    if(!Snap){
        const auto Prior=Spine.GetRotation();
        const double Arc=Prior.AngularDistance(Pelvis);
        const double Stroke=Dt*((P.SeatRecovery>0.f||M.DownTime>0.f||Releasing)?4.25:6.85);
        if(Arc>Stroke)Pelvis=FQuat::Slerp(Prior,Pelvis,Stroke/Arc).GetNormalized();
    }
    for(int I=0;I<2;I++)
        Origin.Z=FMath::Min(Origin.Z,FloorLimit(Spec,Pelvis,Origin,P.Feet[I],I));
    // If a fully loaded ankle lifts, the geometric reach cap can disappear in
    // one step. Limit upward travel to the oil rate rather than copying that
    // ankle jump into the cockpit. Downward travel still honours both soles.
    if(!Snap){
        const double LiftRate=LegHeight*(.94+.32*FMath::Max(Trip,Knee));
        Origin.Z=FMath::Min(Origin.Z,Spine.GetLocation().Z+GripSink+LiftRate*Dt);
        if(Trip>.12)Origin.Z=FMath::Max(Origin.Z,Spine.GetLocation().Z+GripSink-62.*Dt);
    }
    // During a stumble out of a kneel an ankle can pass directly under
    // its hip. Keep both links within their minimum folded reach as well.
    if(Trip>.2){
        const double Span=FMath::Abs((Spec.Knee-Spec.Hip).Size()-(Spec.Foot-Spec.Knee).Size())+.54;
        for(int32 I=0;I<2;I++){
            const auto Offset=Pelvis.RotateVector(FTideFrame::Side(Spec.Hip-Spec.Pelvis,I));
            const FVector D=P.Feet[I].At-Origin-Offset;
            Origin.Z+=FMath::Max(0.,D.Z+Span-D.SizeSquared2D()/(4.*Span));
        }
    }
    Spine=FTransform(Pelvis,Origin);

    // Yaw of the pelvis trails the chest as the operator turns toward a new
    // target. The neck is stabilised independently of a punch or an impact.
    const double YawLag=FMath::Clamp(double(FMath::FindDeltaAngleDegrees(M.HipYaw,S.Heading)),-56.,56.);
    const double BodyPitch=P.Carrier.Pos.X-Brace*6.-Smash*(Finish?3.:7.)+Pull*3.4+Pulse*.8-Hew*6.+Kick*4.-Stamp*8.+(S.FrameId==1?Draw*5.:0.)
        -Low*11.5+Knee*5.-EmptyReach*14.-Resistance*5.4+Flinch*9.+Trip*(S.FrameId==2?52.:60.)-Recover*33.-Sling*9.-ShoulderLean*4.5+M.Rebound*4.;
    const double BodyYaw=YawLag+P.MechWater.Attitude.Z-Smash*(Hook?35.:24.)+Pull*21.+P.Haul*10.-11.*Step+Hew*34.-WindYaw
        +Reach*13.+Resistance*4.6+Twist*24.-Sling*48.-Scatter*13.+Knee*9.-Counter*6.
        +P.Damper.Pos.Z*6.8-P.Hand.Pos.Z*4.3-5.2*CounterStep+Run*ArmLoad*Step*6.;
    const double BodyRoll=-Roll*1.21+Pull*4.-Smash*4.4+Hew*9.-Draw*(S.FrameId==1?3.:7.)-Knee*5.+Scatter*15.1+
        M.ImpactSide*(Trip*13.+Recover*8.)+Sling*15.-Twist*7.
        +P.Damper.Pos.Y*4.2-P.Hand.Pos.Y*4.6+P.HeelLoad*2.6;
    // A folded hip leaves little clearance beneath the service deck.
    // Bleed off opposing twist and bank on the way into a knockdown,
    // retaining the ordinary chest actuator and its recovery rate.
    const double TrunkTwistReserve=S.FrameId==0?1.-.57*Ramp(.20,.75,Trip):1.;
    const FQuat ChestTarget=FRotator(BodyPitch,BodyYaw*TrunkTwistReserve-StrideYaw,BodyRoll*TrunkTwistReserve).Quaternion();
    auto RequestedChest=ChestTarget;
    if(S.FrameId==1&&M.HeldPart>=0&&M.HeldPart<P.Animal.Num){
        // Yield before the winch on the captured wrist reaches the
        // breastplate. Keep the seat and the contact point in place.
        const auto& Patch=P.Animal.Link[M.HeldPart];
        const auto WristAxis=(Patch.GetRotation()*M.CapturedWrist).GetNormalized();
        const auto Pin=Patch.TransformPosition(M.Grip)-WristAxis.RotateVector(M.HandContact);
        const auto Perch=Spine.TransformPosition(Spec.Hull-Spec.Pelvis);
        const auto Axis=(Pelvis*ChestLocal).Inverse().RotateVector(Pin-Perch);
        const auto Out=FVector(.78,-1.,0.).GetSafeNormal();
        const double Load=(1.-Ramp(21.,29.,Axis|Out))*Ramp(2.,8.,Axis.Z)*Ramp(.01,.105,M.GripTime);
        if(Load>0.)RequestedChest=(ChestTarget*FQuat(Out^Up,.43*Load)).GetNormalized();
    }
    ChestLocal=Snap?RequestedChest:Actuate(ChestLocal,RequestedChest,ChestRate,Dt,24.*Spec.Servo,.83,3.91);
    Chest=FTransform((Pelvis*ChestLocal).GetNormalized(),Spine.TransformPosition(Spec.Hull-Spec.Pelvis));
    // Yield at the knees before the elbow reaches its hard stop. The hand
    // and the captured surface keep their own rigid pivots through the pull.
    double Yield=0.;
    if(M.HeldPart>=0&&M.HeldPart<P.Animal.Num){
        const FVector ShoulderPin=Chest.TransformPosition(FTideFrame::Side(Spec.Arm-Spec.Hull,0));
        const FVector Held=ShoulderPin-P.Animal.Point(M.HeldPart,M.Grip);
        const double MaxLength=(Spec.Elbow-Spec.Arm).Size()+
            (FTideFrame::Side(Spec.Wrist-Spec.Elbow,0)+Track.PalmShift+M.HandContact).Size()-.39;
        const double Height=FMath::Sqrt(FMath::Max(0.,MaxLength*MaxLength-Held.SizeSquared2D()));
        Yield=FMath::Clamp(Held.Z-Height,0.,.16*LegHeight);
    }
    GripSink=Snap?float(Yield):FMath::FInterpConstantTo(GripSink,float(Yield),Dt,Yield>GripSink?17.2f:9.7f);
    if(GripSink>.0001f){
        Origin.Z-=GripSink;
        Spine=FTransform(Pelvis,Origin);
        Chest=FTransform(Chest.GetRotation(),Spine.TransformPosition(Spec.Hull-Spec.Pelvis));
    }
    // The wrist bearing can swivel against a captured ridge. Lean only
    // when the required palm position would otherwise straighten the arm.
    const bool Carrying=M.HeldPart>=0&&M.HeldPart<P.Animal.Num;
    FQuat ClampedWrist=FQuat::Identity;
    FVector LoadedWrist=FVector::ZeroVector;
    if(Carrying){
        const auto& Patch=P.Animal.Link[M.HeldPart];
        ClampedWrist=(Patch.GetRotation()*M.CapturedWrist).GetNormalized();
        LoadedWrist=Patch.TransformPosition(M.Grip)-ClampedWrist.RotateVector(M.HandContact);
        const FVector Trunnion=FTideFrame::Side(Spec.Arm-Spec.Hull,0);
        const double PadRise=Ramp(0.,.11,M.GripTime);
        const double Reserve=.05+PadRise*(S.BeastId==0?2.42:1.29);
        const double LinkA=(Spec.Elbow-Spec.Arm).Size();
        const double LinkB=(Spec.Wrist-Spec.Elbow+Track.PalmShift).Size();
        double Span=LinkA+LinkB-Reserve;
        // The last few centimetres of a straightening elbow cost a
        // large angle. Budget its hinge sweep before asking the chest
        // to lean, preserving both rigid lengths and the palm contact.
        if(!Snap){
            const double Squared=LinkA*LinkA+LinkB*LinkB;
            const double Twice=2.*LinkA*LinkB;
            const double LastSpan2=(LeftHand.GetLocation()-Shoulder[0].GetLocation()).SizeSquared();
            const double BendCos=FMath::Clamp((LastSpan2-Squared)/Twice,-1.,1.);
            const double StrokeAngle=8.75*Spec.Servo*Dt;
            const double StrokeCos=FMath::Cos(StrokeAngle);
            if(BendCos<StrokeCos){
                const double Next=BendCos*StrokeCos+FMath::Sqrt(1.-BendCos*BendCos)*FMath::Sin(StrokeAngle);
                Span=FMath::Min(Span,FMath::Sqrt(Squared+Twice*Next));
            }
        }
        if((LoadedWrist-Chest.TransformPosition(Trunnion)).Size()>Span){
            FTransform Back,Arm;
            Limb(Chest.GetRotation(),Chest.GetLocation(),LoadedWrist,Trunnion,Down*Span,
                Chest.TransformVectorNoScale(Trunnion),Back,Arm);
            Chest=Back;
            ChestLocal=(Pelvis.Inverse()*Chest.GetRotation()).GetNormalized();
        }
    }
    const double TrackPitch=S.Locked?.42*FMath::Clamp(double(S.Pitch),-24.,17.):.61*S.Pitch;
    // The paired blades cross the bow during the return cut. Clear the
    // visor with a small neck movement on the existing damped actuator.
    const double ChinUp=(S.Left==1&&S.FrameId==2?6.:0.)*Window(.32,.49,.68,.83,Slash);
    double BridgePitch=TrackPitch-BodyPitch*.57+Pulse*.34-Trip*4.-Recover*3.+ChinUp;
    double BridgeRoll=-BodyRoll*.52-Pulse*.51;
    if(S.FrameId==1){
        // The wheelhouse sill is 2.45 m above its bearing. The foredeck
        // beneath the five panes is 1.93 m up. Level the wheelhouse as
        // the chest folds, then ease into the stop on the low corner.
        BridgeRoll*=.31+.69*Ramp(-8.,9.,BridgePitch);
        const double StopPitch=-2.63+1.08*FMath::Sqrt(BridgeRoll*BridgeRoll+.04);
        const double Lift=BridgePitch-StopPitch;
        BridgePitch=StopPitch+.5*(Lift+FMath::Sqrt(Lift*Lift+.81));
    }
    const FQuat Look=FRotator(BridgePitch,
        FMath::Clamp(-S.Aim*.47-(BodyYaw-YawLag)*.64-Step*3.,-31.,31.),BridgeRoll).Quaternion();
    NeckLocal=Snap?Look:Actuate(NeckLocal,Look,NeckRate,Dt,21.,.93,2.31);
    Head=FTransform((Chest.GetRotation()*NeckLocal).GetNormalized(),Chest.TransformPosition(Spec.Head-Spec.Hull));
    for(int I=0;I<2;I++){
        const double Side=I?1.:-1.;
        const auto& Foot=P.Feet[I];
        const FVector Hip=Spine.TransformPosition(FTideFrame::Side(Spec.Hip-Spec.Pelvis,I));
        const FVector UpperLeg=FTideFrame::Side(Spec.Knee-Spec.Hip,I);
        const FVector Shin=FTideFrame::Side(Spec.Foot-Spec.Knee,I);
        // The tug's shin carries a broad outboard ankle flange. Bring its
        // knee in during the seat transfer, keeping the foot at the same pin.
        const double Gather=S.FrameId==1?.46*4.*Trip*(1.-Trip)-(I?.18*Knee*Ramp(.0,.042,Trip):0.):0.;
        const FVector Pole=Hips.RotateVector(FVector(1.,Side*(.139+.136*Low-Gather),Trip*2.87));
        const FTransform PreviousKnee=Snap?FTransform(FQuat::Identity,Hip):Tibia[I];
        Limb(Hips,Hip,Foot.At,UpperLeg,Shin,Pole,Femur[I],Tibia[I]);
        // At full compression the projecting heel hoses sweep behind the
        // lumbar drains. Clock the lower link about its own two bearings,
        // including a replacement solution after angular rate limiting.
        const double HeelTurn=S.FrameId==0?
            -Side*31.*Ramp(.18,.50,Trip)*(1.-Ramp(10.4,17.2,(Foot.At-Hip).Size())):0.;
        auto ClearHose=[&](FTransform& Link){
            if(HeelTurn!=0.){
                const auto Rod=Link.GetRotation().RotateVector(Shin).GetSafeNormal();
                const FQuat Hinge(Rod,FMath::DegreesToRadians(HeelTurn));
                Link=FTransform((Hinge*Link.GetRotation()).GetNormalized(),Link.GetLocation());
            }
        };
        ClearHose(Tibia[I]);
        if(I==1){
            KneePlane=100.;
            if(Knee>.2&&Trip<.21){
                // Sweep the rear knee around the fixed hip-to-ankle axis.
                // The metal shin guard can touch before the kneecap does.
                const double Heel=((Hip-Foot.At)|Hips.RotateVector(FVector::ForwardVector));
                const double Placed=Ramp(.32*LegHeight,(S.FrameId==0?.466:.53)*LegHeight,Heel);
                double Lo=0.,Hi=.96*Placed*Ramp(.20,.96,Knee)*(1.-Ramp(.0,.21,Trip));
                FTransform Thigh,Shank;
                for(int32 It=0;It<10;++It){
                    const double KneeBlend=It==0?Hi:.5*(Lo+Hi);
                    Limb(Hips,Hip,Foot.At,UpperLeg,Shin,FMath::Lerp(Pole,Down,KneeBlend),Thigh,Shank);
                    if(ShinClearance(S.FrameId,Shank)<.026)Hi=KneeBlend;
                    else{
                        Lo=KneeBlend;Femur[I]=Thigh;Tibia[I]=Shank;
                        if(It==0)break;
                    }
                }
            }
            if(!Snap&&(Knee>.02||Trip>.01)){
                const double Angle=PreviousKnee.GetRotation().AngularDistance(Tibia[I].GetRotation());
                if(Angle>Dt*10.6){
                    const FVector Previous=PreviousKnee.GetLocation()-Hip;
                    const FVector Move=Tibia[I].GetLocation()-Hip;
                    const FVector Limited=FMath::Lerp(Previous,Move,Dt*10.6/Angle);
                    FTransform Thigh,Shank;
                    Limb(Hips,Hip,Foot.At,UpperLeg,Shin,Limited,Thigh,Shank);
                    ClearHose(Shank);
                    if(ShinClearance(S.FrameId,Shank)>.015){Femur[I]=Thigh;Tibia[I]=Shank;}
                }
            }
            if(Knee>.2&&Trip<.21)KneePlane=ShinClearance(S.FrameId,Tibia[I]);
        }
        if(S.FrameId==1&&Trip>.15){
            // The broad thigh cover has to roll out of the opposite cover
            // in a fall. Rotate about the two physical pins; moving either
            // endpoint would drag the planted foot or detach the knee.
            const FVector Axis=(Tibia[I].GetLocation()-Hip).GetSafeNormal();
            // At full compression the two inner corners of the covers
            // close again. Finish the clocking on the femur pins before
            // the knee reaches its last ten percent of travel.
            const double Cam=28.*Ramp(.15,.64,Trip)+5.5*Ramp(.74,.90,Trip);
            const FQuat Clocked(Axis,-Side*FMath::DegreesToRadians(Cam));
            Femur[I]=FTransform((Clocked*Femur[I].GetRotation()).GetNormalized(),Hip);
        }
        Ankle[I]=FTransform(FRotator(Foot.Pitch,Foot.Yaw,0),Tibia[I].TransformPosition(Shin));
        const FVector Pivot=Chest.TransformPosition(FTideFrame::Side(Spec.Arm-Spec.Hull,I));
        const FVector Upper=FTideFrame::Side(Spec.Elbow-Spec.Arm,I);
        const FVector Wrist=FTideFrame::Side(Spec.Wrist-Spec.Elbow,I);
        const double Pump=Walk*Step*Side*(1.-Run*2.55)*(1.-Run*ArmLoad*.86);
        const double Hurt=(Side*M.ImpactSide>0.?1.:.27)*Flinch
            +.21*P.Damper.Pos.X+.19*Side*P.Damper.Pos.Y;
        const double Guard=Brace*(1.-Smash)*(1.-Pull)*(1.-Reach);
        const bool Heavy=S.FrameId==1;
        const double Bend=Low*17.+Knee*4.+Brace*11.+Run*(1.-ArmLoad)*(Heavy?17.:24.);
        const double Reflex=S.Dash*16.+M.Brake*11.-M.StepLoad*3.;
        // Kick the elbows out as lateral thrusters load the trailing skate.
        const double SideTravel=FMath::Clamp(FMath::Abs(double(M.SideCut))+.91*S.Dash,0.,1.);
        // The broad frame rolls its free wrist clear as the driving knee
        // comes forward. On release the pole arm carries the counterweight.
        const double Balance=Heavy&&I?Window(.21,.45,.77,.99,Fling):0.;
        // The returning sleeve trails the palm at the end of a throw. Keep
        // a little abduction in the interceptor's long arm until it has
        // crossed the upper thigh. Drive the requested pose through both
        // servos, then let the elbow settle against the normal idle stop.
        const double ReturnOut=!I&&S.FrameId==2&&!S.Left&&M.GrabWindow<=0.f&&M.HeldPart<0?
            4.1*Window(.014,.064,.26,.56,Reach):0.;
        const double SweepOut=SideTravel*(Heavy?18.8:6.7)+Balance*5.1+ReturnOut;
        FQuat UpperArm=Chest.GetRotation()*FRotator(-Pump*18.-Reflex+Bend*.51-Hurt*16.+7.*Trip,
            -Side*13.*Guard,-Side*((Heavy?12.:S.FrameId==2&&I?7.1:3.)+Hurt*18.+Low*6.+Trip*29.+SweepOut)).Quaternion();
        FQuat Forearm=UpperArm*FRotator(13.+Bend+Pump*7.+Hurt*27.+Reflex,
            0,Heavy?-Side*2.7*SideTravel:0.).Quaternion();
        const bool Gun=I==0&&S.Left==2;
        const bool Sword=I==0&&S.Left==1;
        const double Ext=Ramp(0.,.91,double(S.Extension));
        // The wind-down of the capacitors can outlast a slot change. Bring
        // the sight back to its carrying angle before folding the receiver
        // next to the torso. Live rounds keep their undisturbed firing line.
        const double SightDrive=Gun&&S.Requested!=S.Left?
            P.Trigger*Ramp(.54,.997,S.Extension):P.Trigger;
        const double SightLine=I==0&&!Sword?(Gun?SightDrive:P.Haul):0.;
        const double Hold=I==0?Reach:0.;
        const double GuardArm=Guard*(1.-SightLine)*(1.-Trip)*(1.-Recover);
        const double AddedMass=P.MechWater.ArmLoad[I]+(Sword?.64*P.MechWater.EdgeLoad:0.);
        const double Stiffness=Spec.Servo*(27.+31.*Smash+16.*Pull+12.*FMath::Abs(Hew)+11.*Hold+12.*SightLine);
        FVector Goal=FVector::ZeroVector;
        auto ReachFor=[&](FVector Target,FVector End,FVector ElbowPole,double Weight){
            if(Weight<=0)return;
            FTransform A,B;
            Limb(Frame,Pivot,Target,Upper,End,ElbowPole,A,B);
            UpperArm=FQuat::Slerp(UpperArm,A.GetRotation(),Weight);
            Forearm=FQuat::Slerp(Forearm,B.GetRotation(),Weight);
        };
        if(I==0){
            if(Sword){
                if(!S.FrameId){
                    // Let the shoulder drive through the cut, rather than
                    // piling all three speed peaks on a short wrist flick.
                    // The brake starts before the blade reaches the far hip.
                    const double Lift=SetSword*(1.-Ramp(.542,1.,Slash));
                    const double PressIn=Ramp(.004,.571,Slash);
                    const double Cross=Ramp(.048,.61,Slash);
                    const double Elevation=-58.+(37.-8.*PressIn)*Lift+Low*9.+Knee*6.-Dive*22.;
                    const double Swing=-36.+(-16.+52.*PressIn)*Lift;
                    const FVector ElbowDir=FRotator(Elevation,S.Heading+Swing,0.).Vector();
                    UpperArm=FQuat::Slerp(UpperArm,Orient(Frame,Upper,ElbowDir),Ext);
                    const FVector Base=Pivot+UpperArm.RotateVector(Upper);
                    const FVector Aim=S.Locked?S.Foe+Up*(14.6+P.Depth)+S.FoeV*.069:
                        S.Pilot+Up*46.+FRotator(S.Pitch,S.Heading,0).Vector()*185.;
                    const FRotator Bearing=(Aim-Base).Rotation();
                    const double Lead=FMath::Clamp(FMath::FindDeltaAngleDegrees(double(S.Heading),Bearing.Yaw),-28.,28.);
                    const double Level=FMath::Clamp(Bearing.Pitch+5.,-28.,-10.);
                    const double ArmPitch=FMath::Lerp(-43.+Low*8.+Knee*7.,FMath::Lerp(8.,Level,Cross),Lift)-Dive*(34.-5.*Low);
                    const double Yaw=S.Heading-20.+(-23.+(61.+.38*Lead)*Cross)*Lift;
                    Forearm=FQuat::Slerp(Forearm,FRotator(ArmPitch+90.,Yaw,13.-27.*Cross*Lift).Quaternion(),Ext);
                }else{
                    // Plant both shoulders for the hammer, or swing a shorter,
                    // opposed pair of cuts while keeping the wrist in motion.
                    const double Raise=Slash>0?FMath::Max(double(S.Force),Ramp(0.,Heavy?.21:.105,Slash)):Draw;
                    const double ReachTool=Raise*(1.-Ramp(Heavy?.60:.695,1.,Slash));
                    const double ArcTravel=Heavy?Drive:Crossing;
                    // Keep the drawing elbow below the intake. The second
                    // hydraulic link folds over it to raise the impact mass.
                    const double Crest=Heavy?CrestClearance:0.;
                    // The second hook needs an open route across the crown.
                    // Lift on the inside of the return, then seat the other
                    // edge on the far cheek before pulling it back.
                    const bool Rake=!Heavy&&S.Locked;
                    const double Over=Rake?InsideArc:0.;
                    const double Arc=Rake?Window(.198,.296,.354+.06*Over,.493+.045*Over,Slash):0.;
                    const double DrawBack=Rake?Window(.158,.205,.251,.371,Slash):0.;
                    const double FarSide=Rake?Window(.223,.421,.477,.704,Slash):0.;
                    const double ElbowLift=(97.-9.*InsideArc)*(1.-Ramp(.21+.01*InsideArc,.61+.055*InsideArc,Slash));
                    const double LiftAngle=Heavy?36.-12.*Drive+ElbowLift*Crest:44.+6.*Crossing+(36.+13.*Over)*Arc;
                    const double Spread=Heavy?(-34.-(42.-32.*InsideArc)*Crest)*(1.-Drive)+12.*InsideArc*Crest*Drive:-21.+31.*Crossing-42.*DrawBack+(13.-13.*Over)*FarSide;
                    const FVector ElbowDir=FRotator(-58.+LiftAngle*ReachTool+Low*9.+Knee*6.-(Heavy?0.:Dive*(34.-10.*Low)),
                        S.Heading+FMath::Lerp(-36.,Spread,ReachTool),0.).Vector();
                    UpperArm=FQuat::Slerp(UpperArm,Orient(Frame,Upper,ElbowDir),Ext);
                    const FVector Base=Pivot+UpperArm.RotateVector(Upper);
                    const FVector Aim=S.Locked?S.Foe+Up*(14.6+P.Depth)+S.FoeV*.056:
                        S.Pilot+Up*46.+FRotator(S.Pitch,S.Heading,0).Vector()*185.;
                    const auto SightAngle=(Aim-Base).Rotation();
                    const double Lead=FMath::Clamp(FMath::FindDeltaAngleDegrees(double(S.Heading),SightAngle.Yaw),-41.,41.);
                    const double Baseline=FMath::Clamp(SightAngle.Pitch,-54.,-9.);
                    const double Carry=-43.+Low*8.+Knee*7.;
                    // Bring the hammer in over a broad crest before turning
                    // the face downward. The horns remain solid throughout.
                    const double AttackPitch=Heavy?FMath::Lerp(27.+(47.+14.*InsideArc)*Crest,Baseline-29.+(6.-8.*InsideArc)*Crest,ArcTravel):
                        FMath::Lerp(Baseline+6.+14.*(1.-Crossing)-17.*Return-(Rake?6.:0.),62.,Arc);
                    // A suspended hammer cannot steer sideways with the
                    // target during its drop. Match the bearing mostly with
                    // the chassis and keep the wrist over its own shoulder.
                    const double RollOver=(-1.+64.*InsideArc)*(1.-Drive)+(-15.+32.5*InsideArc)*Drive;
                    const double Feint=Ramp(.079,.205,Slash);
                    const double RakeYaw=Lead-34.+54.*Feint-66.*DrawBack+46.*FarSide-(68.+20.*Over)*Ramp(.48-.076*Over,.689+.014*Over,Slash);
                    const double AimYaw=Heavy?.31*Lead-8.+1.5*Drive+Crest*RollOver:Rake?RakeYaw:Lead-33.+56.*Crossing;
                    // Keep the heavy head clear of the flared cheek while
                    // raising it. Only cut inward once the haft is above it.
                    const double Outside=FMath::Lerp(-74.,AimYaw,Ramp(.55,.99,ReachTool));
                    const double Yaw=S.Heading+FMath::Lerp(FMath::Lerp(-20.,AimYaw,ReachTool),Outside,Crest*(1.-Drive));
                    const double Incline=FMath::Lerp(Carry,AttackPitch,ReachTool)-(Heavy?0.:Dive*(45.-17.*Low));
                    // Rotate the hammer crossbar about the handle so -Chord
                    // is the descending strike face. The hooked edges use a
                    // shallower roll, reversing their bevel on the back-cut.
                    const double Indexing=FMath::Lerp(41.,54.,Ramp(.289,.427,Slash));
                    const double Clocking=Heavy?Indexing*ReachTool:8.-26.*Crossing+12.*Return;
                    const FQuat Pose=FRotator(90.+Incline,Yaw,0.).Quaternion()*FRotator(0.,Clocking,0.).Quaternion();
                    Forearm=FQuat::Slerp(Forearm,Pose,Ext);
                }
            }else{
                const double Blend=Gun?Ext:P.Haul;
                const double Ready=Gun?SightDrive:1.;
                // Before a compressed long gun clears the leading knee,
                // carry its elbow away from the upper shin. The bore still
                // sights the target relative to the resulting real joint.
                const double Outboard=Gun&&S.FrameId==2?
                    (.46*Low+.16*Knee)*Ramp(4.,14.,double(P.RailBack)):0.;
                const FVector Lateral=Front*(.31+Ready*.62)-Across*(.62-.36*Ready+Outboard)-Up*(.94-Ready*.42+(Heavy?.27:.63)*Kick-Low*.27);
                UpperArm=FQuat::Slerp(UpperArm,Orient(Frame,Upper,Lateral),Blend);
                const FQuat Carry=FRotator(45.+Low*13.+Knee*9.,S.Heading-17.,0).Quaternion();
                Forearm=FQuat::Slerp(Forearm,Carry,Blend);
            }
            if(Hold>0){
                // In free aim reach straight ahead. Locked aim may choose a
                // surface to reach for, but never creates the grip by itself.
                const double HeadZ=FMath::Clamp(P.Animal.Target(true).Z,5.,32.);
                Goal=S.Pilot+Front*FMath::Clamp(double(S.Range())-26.,18.,36.)-Across*4.81+Up*HeadZ;
                if(!S.Locked)Goal=S.Pilot+Front*29.-Across*7.+Up*(17.+S.Pitch*.51);
                else if(S.BeastId==1){
                    Goal=P.Animal.ReachTarget()-Across*.87;
                    // The jaw rises during the throw. Turn the palm slightly
                    // inboard on the approach to clear the shoulder fairing.
                    if(S.FrameId==0)Goal+=Across*(2.*Hold);
                    // The low salvage rig closes on the lower jaw, not the
                    // nose of a serpent rearing above its shoulder.
                    if(Heavy&&ExtraSize>0.&&P.Animal.Bind->Mouth>=0){
                        const auto Jaw=P.Animal.Bind->Mouth;
                        const auto Rim=P.Animal.Point(Jaw,P.Animal.Bind->Tip[Jaw]);
                        const auto Lower=FMath::Lerp(P.Animal.Centre(Jaw),Rim,.44)-Across*2.5;
                        Goal=FMath::Lerp(Goal,Lower,Ramp(0.,.18,ExtraSize));
                    }
                }
                if(M.HeldPart>=0&&M.HeldPart<P.Animal.Num)
                    Goal=P.Animal.Point(M.HeldPart,M.Grip);
                if(M.ThrowTime>0&&M.HeldPart<0){
                    const FVector Lifted=S.Pilot+Front*32.-Across*13.+Up*(26.+LegHeight*.23);
                    const FVector Released=S.Pilot+Front*37.+Across*9.+Up*21.;
                    Goal=FMath::Lerp(M.ReleasePoint,Lifted,Ramp(.36,.5,Fling));
                    Goal=FMath::Lerp(Goal,Released,Ramp(.47,.73,Fling));
                    // Roll out of the release outside the breastplate first.
                    FVector LocalGoal=Chest.InverseTransformPosition(Goal);
                    const double Clear=1.-Ramp(17.,26.,FMath::Abs(LocalGoal.Y));
                    LocalGoal.X=FMath::Max(LocalGoal.X,(Heavy?26.:19.)*Clear);
                    LocalGoal.Y=FMath::Min(LocalGoal.Y,-2.);
                    Goal=Chest.TransformPosition(LocalGoal);
                }
                if(M.HeldPart<0){
                    // Sweep around the outside of the thigh both before
                    // first contact and when the open hand returns to rest.
                    const double Outside=4.*Hold*(1.-Hold);
                    Goal+=Front*(5.4*Outside)-Across*((Heavy?21.:17.)*Outside);
                    // Curl over the shell's horizontal pincers before reaching
                    // down. A straight approach traps the bracer between the
                    // feelers and the wrist and then levers the torso away.
                    if(S.FrameId==0&&S.BeastId==2&&S.Locked&&M.GrabWindow>0.f)
                        Goal+=(Up*24.+Across*8.)*Outside;
                    // The long-legged frame clears the raised knee before
                    // curling its fingers over the contact patch.
                    if(S.FrameId==2&&M.GrabWindow>0){
                        Goal+=(Front*1.56+Up*.98)*Hold;
                        // Keep the long sleeve beyond the brow. Approach
                        // from above, lowering the knuckles onto the rim.
                        if(!S.BeastId&&S.Locked)
                            Goal+=(Up*11.-Across*9.)*Hold+(Up*8.-Across)*Outside;
                    }
                    // Reach over the leading claw or curl around the brow.
                    // A lower entry puts the sleeve into the cheek before the thumb.
                    if(S.Locked&&M.GrabWindow>0.f){
                        if(Heavy&&S.BeastId==0)Goal+=(Up*12.-Across*7.)*Hold;
                        // Close below the lower lip of the jaw. A higher
                        // contact lets the rising snout trap the folded palm
                        // against the heavy chest when the load comes off.
                        if(Heavy&&S.BeastId==1)Goal-=(Across*2.+Up*.65)*Hold;
                        // At an oblique approach the forearm comes across
                        // the gill fan or the knee hinge before the torso.
                        // Reach over that seam, with room for the thumb.
                        if(Heavy&&S.BeastId!=0){
                            const double SideAccess=Ramp(.28,.80,FMath::Abs(Across|FRotator(0.,S.FoeYaw,0.).Vector()));
                            const FVector Guide=S.BeastId==1?(Up-Across)*2.:Up*3.;
                            Goal+=Guide*(SideAccess*Hold);
                        }
                        if(S.BeastId==2&&S.FrameId==2)Goal+=Up*(6.*Hold);
                    }
                    // The curved brow gives the deep wrist a purchase above
                    // the cheek. Approach the outside horn, not the jaw hinge.
                    if(!S.FrameId&&!S.BeastId&&S.Locked&&M.GrabWindow>0)
                        Goal+=(Up*14.-Across*6.)*(Hold*Ramp(0.,.34,ExtraSize));
                }
                ReachFor(Goal,Wrist+(M.HeldPart>=0?M.HandContact:Spec.Pad),-Across-Front*.66-Up*.15,Hold);
            }
        }else{
            const FVector Ram=Wrist+Down*(4.*Stab);
            const FVector Neutral=Pivot+UpperArm.RotateVector(Upper)+Forearm.RotateVector(Ram+Spec.Pad);
            FVector Target=S.Pilot+Front*FMath::Clamp(S.Range()-21.,22.,42.)+Across*2.8+
                Up*FMath::Clamp(13.7+P.Depth,8.,30.);
            if(!S.Locked)Target=S.Pilot+Front*32.+Up*FMath::Clamp(18.+32.*FMath::Tan(FMath::DegreesToRadians(double(S.Pitch))),4.,39.);
            else if(S.BeastId==1)Target=P.Animal.ReachTarget()+Across*.84;
            else if(Heavy&&Run>.001&&P.Animal.Bind&&P.Animal.Bind->Mouth>=0){
                // The short frame must lift a running straight under the jaw.
                // Keep the thrust axis ahead of the shoulder. Chasing the
                // lip laterally after first contact would turn it into a hook.
                const int32 Mandible=P.Animal.Bind->Mouth;
                const FVector Rim=P.Animal.Point(Mandible,P.Animal.Bind->Tip[Mandible]);
                const FVector Chin=FMath::Lerp(Rim,P.Animal.ReachTarget(),.57);
                Target.Z+=Run*FMath::Clamp(Chin.Z-Target.Z,-4.,14.);
                Target+=Across*(Run*FMath::Clamp((Chin-Target)|Across,-3.6,3.6));
            }
            if(S.Locked&&P.Animal.Bind&&Smash>.0){
                // At clinch range a fully extended straight puts the elbow
                // against the snout. Fold the joint and guide the pads to
                // the exposed brow before adding combo motion.
                const FVector Brow=P.Animal.ReachTarget();
                const double Short=1.-Ramp(16.,33.,(Brow-S.Pilot)|Front);
                const double ReachIn=FMath::Clamp((Brow-S.Pilot)|Front,13.,26.);
                const double SideIn=FMath::Clamp((Brow-S.Pilot)|Across,-3.,9.);
                const FVector Inside=S.Pilot+Front*(ReachIn+2.)+Across*SideIn+
                    Up*FMath::Clamp(Brow.Z-S.Pilot.Z,13.,Spec.Arm.Z*.79);
                Target=FMath::Lerp(Target,Inside,Short);
            }
            if(Hook)Target+=Across*(11.-22.*Ramp(.2,.56,Wind))+Up*2.;
            if(Finish)Target+=Up*(-5.+16.*Ramp(.24,.61,Wind));
            Target-=Front*(M.Rebound*3.5);
            const FVector DrawBack=S.Pilot-Front*6.8+Across*(Hook?32.:27.)+Up*(Finish?23.:Spec.Arm.Z*.63);
            FVector Aim=FMath::Lerp(Neutral,DrawBack,Pull);
            Aim=FMath::Lerp(Aim,Target,Smash);
            const double Effort=FMath::Clamp(FMath::Max(Pull*1.46,Smash*1.4),0.,1.);
            ReachFor(Aim,Ram+Spec.Pad,Across*(Hook?1.43:Heavy?1.19:1.04)-Front+Up*(Finish?-.54:.12),Effort);
        }
        if(GuardArm>0){
            // Sweep out and forwards before crossing the chest. The broad
            // frame carries its first knuckle past the glacis, never into it.
            const double Arc=4.*GuardArm*(1.-GuardArm);
            const double Width=(I?4.3:8.1)+(Heavy?3.4:0.)+Arc*(Heavy?16.2:9.8);
            const FVector Shield=Head.GetLocation()+Front*((I?16.6:18.)+(Heavy?6.9:0.)+4.3*Arc)
                +Across*Side*Width-Up*(I?3.1:6.5);
            const FVector Force=Across*Side*(Heavy?2.19:1.57)-Front*.14-Up*.78;
            ReachFor(Shield,Wrist+Spec.Pad,Force,GuardArm*(I?.991:Sword?.57:Gun&&S.FrameId==2?.53:.89));
        }
        if(Trip>0||Recover>0){
            // The interceptor has a tall elbow shield. Reach further out to
            // arrest a fall without folding that shield back into the cap.
            // Pass the outer face of a folded knee before the arm takes
            // the weight of the upper deck. A loaded port hand must
            // not be obliged to release its grip to plant a third foot.
            const double Shoe=Heavy&&(I||(!S.Left&&!P.Line.Live))?14.8:0.;
            const double Outrigger=Heavy?18.4+Shoe:S.FrameId==2?(I?26.5:19.3):11.;
            const double BraceAhead=FMath::Lerp(S.FrameId==2?4.5:Heavy?-5.1:-3.2,13.6,Recover);
            const FVector Floor=S.Pilot+Across*Side*(Spec.Arm.Y+Outrigger+Recover*4.6)+Front*BraceAhead
                +Up*(FTideFrame::Floor+(S.FrameId==0?2.41:4.1));
            const double Splay=.85+(Heavy?1.2:.19)*Recover;
            const FVector ElbowPole=Chest.GetRotation().RotateVector({.34,Side*Splay,-1.63});
            ReachFor(Floor,Wrist+Spec.Pad,ElbowPole,FMath::Clamp(Trip+Recover,0.,1.));
        }
        // Integrate rotations around the physical pins. Always rebuild
        // translations from the new rotation, even on an interrupted gesture.
        const FQuat Base=Chest.GetRotation(),Inverse=Base.Inverse();
        FQuat Local=(Inverse*UpperArm).GetNormalized();
        if(Heavy||(S.FrameId==2&&Trip>.05)){
            // Cap movement follows forward elevation. Limit abduction around
            // the duct wall separately, preserving the axial twist of the ram.
            const FVector Axis=Local.RotateVector(Down);
            // During a fall the cuff passes outside the raised shin.
            // Let the low shoulder bearing open as the upper drive
            // reaches the planted-hand quadrant, then close on recovery.
            const bool Landing=Heavy&&(I||(!S.Left&&!P.Line.Live));
            const double Latch=Landing?Ramp(.18,.63,Trip)*(1.-Ramp(.40,.90,Recover)):0.;
            const double RollLimit=FMath::DegreesToRadians(22.5+22.*Latch);
            const double Y=FMath::Clamp(Axis.Y,-FMath::Sin(RollLimit),FMath::Sin(RollLimit));
            const double Swing=FMath::Clamp(FMath::Atan2(Axis.X,-Axis.Z),FMath::DegreesToRadians(-41.),FMath::DegreesToRadians(109.));
            const double Radius=FMath::Sqrt(1.-Y*Y);
            const FVector AimAxis(Radius*FMath::Sin(Swing),Y,-Radius*FMath::Cos(Swing));
            Local=(TideIK::Align(Axis,AimAxis)*Local).GetNormalized();
        }
        // A clearance stop can move as the torso yaws under a trapped
        // tool. Apply servo travel to the joint itself so release cannot
        // snap the full reach of the tool through the opponent in one tick.
        const FQuat PreviousShoulder=Snap?FQuat::Identity:UpperLocal[I];
        const FQuat PreviousSleeve=Snap?FQuat::Identity:LowerLocal[I];
        auto BufferStep=[&](const FQuat& Old,const FQuat& Command,double Peak){
            if(Snap)return Command;
            const double Arc=Old.AngularDistance(Command);
            return Arc>Peak*Dt?FQuat::Slerp(Old,Command,(Peak*Dt)/Arc).GetNormalized():Command;
        };
        UpperLocal[I]=Snap?Local:Actuate(UpperLocal[I],Local,UpperRate[I],Dt,Stiffness,.81+.14*AddedMass,7.15*Spec.Servo/(1.+.13*AddedMass));
        FQuat UpperPose=ClearFloor((Base*UpperLocal[I]).GetNormalized(),Pivot,Upper,
            S.FrameId==1?6.7:5.41,Front);
        // Guide the interceptor's elbow outside the rising knee. On
        // the blade side the returning cuff must also clear the chest
        // before the next punch twists the shoulder across it.
        if(S.FrameId==2&&Trip<.01&&((I&&Wind>0.)||(!I&&S.Left==1))){
            const FVector Span=UpperPose.RotateVector(Upper);
            const FVector Out=I?Spine.TransformVectorNoScale(FVector::RightVector):Chest.TransformVectorNoScale(-FVector::RightVector);
            const double ArmOrigin=(Pivot-(I?Spine:Chest).GetLocation())|Out;
            const double Lateral=Span|Out;
            const FVector ElbowInSpine=Spine.InverseTransformPosition(Pivot+Span);
            const double Phase=I?Window(.04,.235,.738,.94,Wind)*(1.-Ramp(7.,15.,ElbowInSpine.X))*(1.-Ramp(4.,11.,ElbowInSpine.Z)):1.;
            const double Room=(I?19.*Phase:10.3)-ArmOrigin;
            if(Phase>0.&&Lateral<Room){
                const double MinSide=FMath::Min(Span.Size()*.83,Room);
                const FVector Target=Out*MinSide+(Span-Out*Lateral).GetSafeNormal(1.e-7,Front)*FMath::Sqrt(FMath::Max(0.,Span.SizeSquared()-MinSide*MinSide));
                UpperPose=(TideIK::Align(Span,Target)*UpperPose).GetNormalized();
                UpperPose=BufferStep(Base*PreviousShoulder,UpperPose,7.65*Spec.Servo);
            }
        }
        if(!I&&!S.Left&&S.FrameId!=2&&M.HeldPart<0&&!P.Line.Live&&(M.GrabWindow<=0.f||Heavy)&&Reach>.025&&Trip<.01){
            // The unloaded palm can still trail a turning chest. Brake
            // the elbow before the fairlead takes the inside of the knee.
            const FVector Out=Spine.TransformVectorNoScale(-FVector::RightVector);
            const FVector Span=UpperPose.RotateVector(Upper);
            const double Room=(Pivot-Spine.GetLocation())|Out;
            const FVector SleevePin=Spine.InverseTransformPosition(Pivot+Span+Forearm.RotateVector(Wrist+Track.PalmShift));
            const double LowReach=(1.-Ramp(Heavy?12.:8.,Heavy?21.:15.,SleevePin.Z))*
                (1.-Ramp(Heavy?18.:13.,Heavy?25.:21.,SleevePin.X));
            const double ElbowMargin=(Heavy?25.4:19.2)*Ramp(.025,.135,Reach)*LowReach;
            const double SideClearance=FMath::Min(Span.Size()*.80,ElbowMargin-Room);
            if((Span|Out)<SideClearance){
                const FVector D=(Span-Out*(Span|Out)).GetSafeNormal(1.e-8,Front);
                const FVector Safe=Out*SideClearance+D*FMath::Sqrt(FMath::Max(0.,Span.SizeSquared()-SideClearance*SideClearance));
                UpperPose=BufferStep(Base*PreviousShoulder,(TideIK::Align(Span,Safe)*UpperPose).GetNormalized(),7.65*Spec.Servo);
            }
        }
        // Match the acquired local surface exactly. A few metres of spring
        // lag are acceptable in free motion, but never while two bodies touch.
        // The pressing ram may turn across the breastplate. The long
        // interceptor sleeve can instead fall inside the hip, particularly
        // when its free hand trails the target. Keep the elbow behind a
        // stop that moves with the relevant plate, preserving link length.
        const bool LowSleeve=!I&&S.FrameId==2&&(!S.Left||(Gun&&SightLine<=.001))&&M.HeldPart<0&&!P.Line.Live;
        const bool BarrelStop=Heavy&&!I&&Gun&&SightLine>0.;
        // A punch with a deployed gun can swing behind the shoulder.
        // The starboard ram must clear the turning chest as it retracts.
        const bool RamStop=I&&!S.FrameId&&S.Left==2;
        if(Trip<.01&&Recover<.01&&(LowSleeve||BarrelStop||(I&&(Heavy||S.FrameId==2||RamStop)&&Wind>0.&&Run<.28))){
            const auto& Bearing=BarrelStop||RamStop||(I&&Heavy)?Chest:Spine;
            const auto Out=Bearing.TransformVectorNoScale(FVector::RightVector*Side);
            const auto ArmSpan=UpperPose.RotateVector(Upper);
            const auto Hinge=Bearing.InverseTransformPosition(Pivot+ArmSpan);
            const double Overlap=BarrelStop?Window(1.,6.,13.,18.,Hinge.Z)*Ramp(4.,12.,Hinge.X)*SightLine:
                I?Window(.07,.24,.73,.95,Wind)*(Heavy?1.-Ramp(11.,18.,Hinge.X):1.-Ramp(4.,8.,Hinge.X)):
                (1.-Ramp(5.,11.,Hinge.X))*(1.-Ramp(4.,10.,Hinge.Z));
            const double Distance=(BarrelStop?19.3:I?(Heavy?20.9:17.5):20.1)*Overlap-((Pivot-Bearing.GetLocation())|Out);
            if(Overlap>0.&&(ArmSpan|Out)<Distance){
                const auto Tangent=(ArmSpan-Out*(ArmSpan|Out)).GetSafeNormal(1.e-8,Front);
                const double TargetSide=FMath::Min(ArmSpan.Size()*.86,Distance);
                const auto Safe=Out*TargetSide+Tangent*FMath::Sqrt(FMath::Max(0.,ArmSpan.SizeSquared()-TargetSide*TargetSide));
                UpperPose=BufferStep(Base*PreviousShoulder,(TideIK::Align(ArmSpan,Safe)*UpperPose).GetNormalized(),7.65*Spec.Servo);
            }
        }
        if(!I&&S.FrameId==0&&!S.Left&&M.HeldPart<0&&Reach>.02&&Trip<.01&&!P.Line.Live){
            // A moving opponent may pass the chest while the fingers
            // are open. Carry the elbow around the shoulder's front edge.
            const auto Span=UpperPose.RotateVector(Upper);
            const auto Out=Chest.TransformVectorNoScale(FVector(.40,-1.,0.).GetSafeNormal());
            const double SideRoom=FMath::Min(Span.Size()*.90,15.0-((Pivot-Chest.GetLocation())|Out));
            if((Span|Out)<SideRoom){
                const auto Forward=(Span-Out*(Span|Out)).GetSafeNormal(1.e-8,Front);
                const auto Safe=Out*SideRoom+Forward*FMath::Sqrt(FMath::Max(0.,Span.SizeSquared()-SideRoom*SideRoom));
                UpperPose=BufferStep(Base*PreviousShoulder,(TideIK::Align(Span,Safe)*UpperPose).GetNormalized(),7.65*Spec.Servo);
            }
        }
        if(Heavy&&I&&Wind>.10&&Trip<.01&&Recover<.01){
            // The return piston can travel over the right cowl as the
            // chassis turns away. Hold the elbow ahead of that aperture.
            const auto Span=UpperPose.RotateVector(Upper);
            const auto Hinge=Chest.InverseTransformPosition(Pivot+Span);
            const auto TravelPalm=Chest.InverseTransformPosition(Pivot+Span+(Base*PreviousSleeve).RotateVector(Wrist+Spec.Pad));
            const auto Weight=Window(.10,.30,.79,.98,Wind)*Ramp(-.4,3.0,TravelPalm.Z)*
                (1.-Ramp(22.0,29.,TravelPalm.Y))*(1.-Ramp(12.,18.,TravelPalm.X));
            if(Weight>0.&&Hinge.X<.45){
                const auto Bow=Chest.TransformVectorNoScale(FVector::ForwardVector);
                const double Room=FMath::Lerp(Hinge.X,.45,Weight)-((Pivot-Chest.GetLocation())|Bow);
                const auto Tangent=(Span-Bow*(Span|Bow)).GetSafeNormal(1.e-8,Across);
                const auto Safe=Bow*Room+Tangent*FMath::Sqrt(FMath::Max(0.,Span.SizeSquared()-Room*Room));
                UpperPose=BufferStep(Base*PreviousShoulder,(TideIK::Align(Span,Safe)*UpperPose).GetNormalized(),7.65*Spec.Servo);
            }
        }
        if(I&&Heavy&&Trip>.26&&Recover<.48){
            // Following a stalled fall the seated boot can already be raised
            // under the returning ram. Carry the upper link around the shin
            // in the outer quadrant, reserving the vertical stroke for
            // the actual finger support solver below.
            const auto Span=UpperPose.RotateVector(Upper);
            const auto KneePin=Tibia[1].GetLocation();
            const auto AnklePin=Ankle[1].GetLocation();
            const auto FootLocal=Spine.InverseTransformPosition(AnklePin);
            const double Load=Ramp(.26,.67,Trip)*(1.-Ramp(.15,.48,Recover))*
                Ramp(-21.,-15.,FootLocal.Z);
            const auto SideAxis=Spine.TransformVectorNoScale(FVector::RightVector).GetSafeNormal2D(.0001,Across);
            const auto Ahead=FVector(SideAxis.Y,-SideAxis.X,0.);
            const double Lateral=Span|SideAxis;
            const double AheadGap=FMath::Min((AnklePin-Pivot)|Ahead,(KneePin-Pivot)|Ahead);
            const double Advance=Span|Ahead;
            const double Limit=FMath::Max(-3.,AheadGap-10.4);
            if(Load>0.&&Lateral>0.&&Advance>Limit){
                const double Space=FMath::Lerp(Advance,Limit,Load);
                const double Rest=FMath::Lerp(-8.25,-5.8,Ramp(29.6,34.3,Pivot.Z-FTideFrame::Floor));
                const double Raise=FMath::Lerp(Span.Z,FMath::Max(Span.Z,Rest),Load);
                const auto Safe=Ahead*Space+SideAxis*FMath::Sqrt(FMath::Max(0.,Span.SizeSquared()-Raise*Raise-Space*Space))+Up*Raise;
                UpperPose=BufferStep(Base*PreviousShoulder,(TideIK::Align(Span,Safe)*UpperPose).GetNormalized(),7.65*Spec.Servo);
            }
        }
        // The interceptor parks its unfired rail beside a folded knee.
        // Push the physical elbow outboard of the shin during weight transfer.
        // Keep the old shoulder slew rate and leave the hand-floor solve last.
        const bool Stowing=Gun&&S.FrameId==2&&!P.Line.Live&&SightLine<=.001&&!Carrying;
        if(Stowing&&Trip>.75){
            const auto Span=UpperPose.RotateVector(Upper);
            const auto FromKnee=Tibia[0].GetLocation();
            const auto Rod=Ankle[0].GetLocation()-FromKnee;
            const double Along=FMath::Clamp(((Pivot+Span-FromKnee)|Rod)/FMath::Max(1.,Rod.SizeSquared()),0.,1.);
            const auto Gap=Pivot-FromKnee-Rod*Along;
            const double Radius=11.6*Ramp(.75,.95,Trip);
            if((Gap+Span).SizeSquared()<Radius*Radius){
                const auto Out=Gap.GetSafeNormal(.0001,-Across);
                const double Limit=(Radius*Radius-Gap.SizeSquared()-Span.SizeSquared())/(2.*FMath::Max(.001,Gap.Size()));
                const double Room=FMath::Min(.93*Span.Size(),Limit);
                const auto Tangent=(Span-Out*(Span|Out)).GetSafeNormal(.0001,-Across);
                const auto Safe=Out*Room+Tangent*FMath::Sqrt(FMath::Max(0.,Span.SizeSquared()-Room*Room));
                UpperPose=BufferStep(Base*PreviousShoulder,(TideIK::Align(Span,Safe)*UpperPose).GetNormalized(),7.65*Spec.Servo);
            }
        }
        const bool Attached=I==0&&Carrying;
        if(Attached){
            Goal=P.Animal.Point(M.HeldPart,M.Grip);
            FTransform LiftA,LiftB;
            const FVector PadPin=Wrist+Track.PalmShift;
            const FVector PalmPole=LoadedWrist-ClampedWrist.RotateVector(PadPin)-Pivot-ElbowRelief(S);
            Limb(Frame,Pivot,LoadedWrist,Upper,PadPin,PalmPole,LiftA,LiftB);
            UpperPose=Orient(UpperPose,Upper,LiftA.TransformVectorNoScale(Upper));
        }
        UpperLocal[I]=(Inverse*UpperPose).GetNormalized();
        Shoulder[I]=FTransform(UpperPose,Pivot);
        const FVector Joint=Shoulder[I].TransformPosition(Upper);
        const bool Sighting=SightLine>0&&Hold<=.001&&Trip<.05;
        const FVector WeaponAxis=Gun?Spec.Rail():Spec.Bolt();
        const FVector Offset(WeaponAxis.X,WeaponAxis.Y,0.);
        if(Sighting){
            const double Speed=Gun?FDynamics::ExitSpeed(S.FrameId,P.Fire?P.ShotPower:S.Secondary):FDynamics::TetherSpeed(S.FrameId);
            const double Length=-WeaponAxis.Z;
            Goal=P.Animal.Target(true);
            const double Flight=FMath::Max(0.,((Goal-Joint).Size()-Length)/Speed);
            Goal+=S.FoeV*Flight+Up*(4.905*Flight*Flight);
            if(!S.Locked)Goal=S.Pilot+Up*(Spec.Head.Z+FTideFrame::Floor)+FRotator(S.Pitch,S.Heading,0).Vector()*192.;
            // Only the loaded forearm follows the released fitting until it
            // seats. Turning the torso or changing targets remains independent.
            if(!Gun&&((S.Linked&&S.CatchTime<=0)||(!S.Linked&&P.Line.Live)))Goal=P.Line.Hook;
            if(((Goal-Joint).GetSafeNormal()|Front)<-.12)Goal=Joint+Front*150.-Up*20.;
            const FQuat Aim=Sight(Joint,Goal,Offset,S.Heading);
            Forearm=FQuat::Slerp(Forearm,Aim,SightLine);
        }
        const FQuat Desired=(Inverse*Forearm).GetNormalized();
        LowerLocal[I]=Snap?Desired:Actuate(LowerLocal[I],Desired,LowerRate[I],Dt,Stiffness+5.,.83+.26*AddedMass,8.75*Spec.Servo/(1.+.25*AddedMass));
        FQuat Sleeve=(Base*LowerLocal[I]).GetNormalized();
        if(Sword&&!Snap&&P.MechWater.EdgeWet>.0001&&Trip<.05){
            // A long plate rotating through water has quadratic torque
            // loss. Solve v1 + k*v1^2 = v0 using the previous wetted drag.
            // Preserve the bearing and both link lengths; re-check the
            // actual floor afterwards, never clamp a reported tip speed.
            const FQuat Past=Elbow[I].GetRotation();
            FQuat Change=Sleeve*Past.Inverse();
            if(Change.W<0.)Change=Change*(-1.);
            const FVector V(Change.X,Change.Y,Change.Z);
            const double Angle=2.*FMath::Atan2(V.Size(),FMath::Max(0.,Change.W));
            const double Torque=FMath::Max(0.,-(P.MechWater.EdgeTorqueKNm|V.GetSafeNormal()));
            if(Angle>.00001&&Torque>0.){
                const double Inertia=Spec.Mass*FMath::Square(Spec.LastBlade)*(Heavy?.034:S.FrameId==2?.013:.017);
                const double Loss=Torque*Dt*Dt/(Inertia*Angle);
                const double DriveRatio=2./(1.+FMath::Sqrt(1.+4.*Loss));
                Sleeve=FQuat::Slerp(Past,Sleeve,DriveRatio).GetNormalized();
                LowerRate[I]*=DriveRatio;
            }
        }
        const FVector Face=Wrist+Spec.Pad+Down*(I?4.*Stab:0.);
        if(!I&&S.FrameId!=0&&Sword&&!Attached&&Trip<.01){
            // When forced across the chest keep the talon outside the
            // armoured collar. Rotate the intact tool about the elbow.
            const FVector Lever=Sleeve.RotateVector(Wrist+Track.PalmShift+Spec.Pad);
            const FVector PalmInChest=Chest.InverseTransformPosition(Joint+Lever);
            // The upper plates sit behind the visor. Above their lip the
            // only obstruction is the visor rim, so the forearm can cross
            // close to the centre without shortening the hammer stroke.
            const double GuardedRim=Wind>0.?Window(.06,.24,.45,.70,Wind):0.;
            const double Collar=Heavy?(1.-Ramp(24.3+1.5*GuardedRim,27.5+3.5*GuardedRim,PalmInChest.X))*Window(1.,9.,21.+3.*GuardedRim,25.+2.5*GuardedRim,PalmInChest.Z):
                (1.-Ramp(15.+5.*GuardedRim,22.+7.*GuardedRim,PalmInChest.X))*Window(-1.,9.,15.+5.*GuardedRim,23.+7.*GuardedRim,PalmInChest.Z);
            const double Visor=Window(8.,16.,18.,25.,PalmInChest.X)*Window(21.,26.,30.,35.,PalmInChest.Z);
            const double Keep=Heavy?FMath::Max(15.*Collar,(Wind>0.?5.2:1.2)*Visor):15.*Collar;
            const FVector Out=Chest.TransformVectorNoScale(-FVector::RightVector);
            const double Length=Lever.Size();
            const double Push=FMath::Min(Length*.93,Keep-((Joint-Chest.GetLocation())|Out));
            if(Keep>0.&&Push>(Lever|Out)){
                const FVector Way=(Lever-Out*(Lever|Out)).GetSafeNormal(1.e-8,Front);
                const FVector Safe=Out*Push+Way*FMath::Sqrt(FMath::Max(0.,Length*Length-Push*Push));
                Sleeve=(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized();
            }
        }
        if(Heavy&&!I&&Sword&&!Attached&&Trip<.01&&Wind>.04){
            // The inside hammer backswing can carry the palm behind
            // the brow. Take the recovery over the visor and compressor
            // rim in front of the helmet, rather than through either.
            const auto Lever=Sleeve.RotateVector(Face+Track.PalmShift);
            const auto At=Chest.InverseTransformPosition(Joint+Lever);
            const auto Ahead=Chest.TransformVectorNoScale(FVector::ForwardVector);
            const double Lift=Window(.04,.26,.80,.99,Wind)*Window(19.,24.,36.,43.,At.Z)*Ramp(-28.,-14.,At.Y);
            const auto Seat=(Joint-Chest.GetLocation())|Ahead;
            const double ReachOut=FMath::Min(.92*Lever.Size(),FMath::Lerp(At.X,19.65,Lift)-Seat);
            if(Lift>0.&&(Lever|Ahead)<ReachOut){
                const auto Tangent=(Lever-Ahead*(Lever|Ahead)).GetSafeNormal(1.e-8,Up);
                const auto Safe=Ahead*ReachOut+Tangent*FMath::Sqrt(FMath::Max(0.,Lever.SizeSquared()-ReachOut*ReachOut));
                Sleeve=(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized();
            }
        }
        if(I&&(Heavy||S.FrameId==2||!S.Locked)&&Wind>0.&&Trip<.02){
            // The broad ram can trail a turning stance. Keep its edge on
            // the far side of the thigh until the wrist clears the thigh.
            // Rotate around the actual elbow instead of offsetting the fist.
            const FVector Lever=Sleeve.RotateVector(Face);
            const FVector LocalHand=Spine.InverseTransformPosition(Joint+Lever);
            const double Pocket=Heavy&&S.Locked?(1.-Ramp(8.,24.,LocalHand.X))*(1.-Ramp(5.,16.,LocalHand.Z)):
                (1.-Ramp(18.,29.,LocalHand.X))*(1.-Ramp(-3.,10.,LocalHand.Z));
            const double Keep=(Heavy?26.5:S.FrameId==2?22.:20.)*Pocket*Window(.01,.16,.745,.98,Wind);
            const FVector Out=Spine.TransformVectorNoScale(FVector::RightVector);
            const double Length=Lever.Size();
            const double Push=FMath::Min(Length*.92,Keep-((Joint-Spine.GetLocation())|Out));
            if(Keep>0.&&Push>(Lever|Out)){
                const FVector Way=(Lever-Out*(Lever|Out)).GetSafeNormal(1.e-8,Front);
                const FVector Safe=Out*Push+Way*FMath::Sqrt(FMath::Max(0.,Length*Length-Push*Push));
                Sleeve=(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized();
            }
        }
        if(!I&&!S.Left&&S.FrameId!=2&&!Attached&&Reach>.018&&Trip<.02&&!P.Line.Live){
            // An unoccupied palm can take the short route through the knee
            // when its target crosses below the hull. Pivot on the existing
            // hinge and keep the wrist outside that moving compartment.
            const FVector Out=Spine.TransformVectorNoScale(-FVector::RightVector);
            const FVector Span=Sleeve.RotateVector(Wrist+Track.PalmShift);
            const FVector LocalPin=Spine.InverseTransformPosition(Joint+Span);
            const double Width=(Heavy?23.1:21.6)*Ramp(.018,.095,Reach)*
                (1.-Ramp(Heavy?16.:13.,Heavy?24.:21.,LocalPin.X))*(1.-Ramp(2.,9.,LocalPin.Z));
            const double OffsetY=FMath::Min(Span.Size()*.87,Width-((Joint-Spine.GetLocation())|Out));
            if(Width>0.&&(Span|Out)<OffsetY){
                const FVector Lead=(Span-Out*(Span|Out)).GetSafeNormal(1.e-8,Front);
                const FVector Safe=Out*OffsetY+Lead*FMath::Sqrt(FMath::Max(0.,Span.SizeSquared()-OffsetY*OffsetY));
                Sleeve=BufferStep(Base*PreviousSleeve,(TideIK::Align(Span,Safe)*Sleeve).GetNormalized(),9.15*Spec.Servo);
            }
        }
        if(Heavy&&!I&&!S.Left&&!Attached&&Trip<.01&&Hold<=.001&&(Wind>0.||P.Line.Live)){
            // The off hand crosses the near edge of the breastplate when
            // counterbalancing a punch. Walk the cuff round that corner on
            // the elbow bearing, including the first turn of the drum.
            const auto Lever=Sleeve.RotateVector(Wrist+Track.PalmShift);
            const auto ChestHinge=Chest.InverseTransformPosition(Joint);
            const auto Out=Chest.TransformVectorNoScale(FVector(.45,-1.,0.).GetSafeNormal());
            const double Edge=(P.Line.Live?22.4:16.95)*Window(1.,6.,13.,18.,ChestHinge.Z)*Ramp(4.,12.,ChestHinge.X)*(P.Line.Live?1.:Ramp(.02,.19,Wind));
            if(Edge>0.&&((Joint+Lever-Chest.GetLocation())|Out)<Edge){
                const auto Tangent=(Lever-Out*(Lever|Out)).GetSafeNormal(1.e-8,Front);
                const double Room=FMath::Clamp(Edge-((Joint-Chest.GetLocation())|Out),-.98*Lever.Size(),.98*Lever.Size());
                const auto Safe=Out*Room+Tangent*FMath::Sqrt(FMath::Max(0.,Lever.SizeSquared()-Room*Room));
                Sleeve=BufferStep(Base*PreviousSleeve,(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized(),9.15*Spec.Servo);
            }
        }
        const bool Braking=I&&Run<.28&&(S.FrameId==2||(Wind>0.&&Heavy)||(!S.FrameId&&(S.Left!=0||Flinch>.015)));
        if(Trip<.01&&Recover<.01&&(LowSleeve||Braking)){
            // Include the leading knuckles in the lower stop. The
            // elbow still seats on its trunnion and the wrist follows
            // its ordinary angular limit as the knee moves past it.
            const auto Out=Spine.TransformVectorNoScale(FVector::RightVector*Side);
            const auto Lever=Sleeve.RotateVector(I?Face:Face+Track.PalmShift);
            const auto Centre=Spine.InverseTransformPosition(Joint+Lever);
            const double Far=Heavy?25.:S.FrameId==2?30.:22.;
            const double FrontGate=I?1.-Ramp(Far-6.,Far+2.5,Centre.X):1.-Ramp(8.,16.,Centre.X);
            const double Unloaded=1.-Ramp(.04,.28,Run);
            const double SwingLoad=(I&&S.FrameId!=2?FMath::Max(Window(.02,.15,.84,.99,Wind),
                !S.FrameId&&S.Left!=0?1.-Ramp(7.,13.,Centre.X):0.):1.)*Unloaded;
            const double Width=(Heavy?25.5:S.FrameId==2?22.5:20.0)*SwingLoad*FrontGate*(1.-Ramp(-.5,9.,Centre.Z));
            const double Room=FMath::Min(Lever.Size()*.90,Width-((Joint-Spine.GetLocation())|Out));
            if(Width>0.&&(Lever|Out)<Room){
                const auto Tangent=(Lever-Out*(Lever|Out)).GetSafeNormal(1.e-8,Front);
                const auto Safe=Out*Room+Tangent*FMath::Sqrt(FMath::Max(0.,Lever.SizeSquared()-Room*Room));
                Sleeve=BufferStep(Base*PreviousSleeve,(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized(),9.15*Spec.Servo);
            }
        }
        if(!I&&S.FrameId==0&&!S.Left&&!Attached&&Reach>.02&&Trip<.01&&!P.Line.Live){
            const auto Lever=Sleeve.RotateVector(Wrist+Track.PalmShift);
            const auto Out=Chest.TransformVectorNoScale(FVector(.54,-1.,0.).GetSafeNormal());
            const double Room=FMath::Min(Lever.Size()*.9,16.3-((Joint-Chest.GetLocation())|Out));
            if((Lever|Out)<Room){
                const auto Fwd=(Lever-Out*(Lever|Out)).GetSafeNormal(1.e-8,Front);
                const auto Safe=Out*Room+Fwd*FMath::Sqrt(FMath::Max(0.,Lever.SizeSquared()-Room*Room));
                Sleeve=BufferStep(Base*PreviousSleeve,(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized(),9.15*Spec.Servo);
            }
        }
        if(I&&Heavy&&(Wind<.12||Hurt>.18)&&Trip<.01&&Recover<.01&&(Run<.28||Hurt>.18)){
            // Both links meet at the elbow. Limit the angle there so
            // the fingertips finish their return outside the knee rim.
            const auto ToElbow=Joint-Tibia[1].GetLocation();
            const auto Lever=Sleeve.RotateVector(Face);
            const double Clearance=Wind<.12?12.9:14.15*Ramp(.18,.45,Hurt);
            if((ToElbow+Lever).SizeSquared()<Clearance*Clearance){
                const auto N=ToElbow.GetSafeNormal(1.e-8,Across);
                const double ReachOut=FMath::Min(.96*Lever.Size(),(Clearance*Clearance-ToElbow.SizeSquared()-Lever.SizeSquared())/(2.*FMath::Max(.01,ToElbow.Size())));
                const auto Tangent=(Lever-N*(Lever|N)).GetSafeNormal(1.e-8,Front);
                const auto Safe=N*ReachOut+Tangent*FMath::Sqrt(FMath::Max(0.,Lever.SizeSquared()-ReachOut*ReachOut));
                Sleeve=BufferStep(Base*PreviousSleeve,(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized(),9.15*Spec.Servo);
            }
        }
        if(!I&&Heavy&&!Attached&&!S.Left&&!P.Line.Live&&Trip<.01&&Recover<.01&&Wind>0.){
            // At full turn the lower leg can pass behind the retracted
            // palm. Protect that segment through the return stroke.
            const auto Lever=Sleeve.RotateVector(Face+Track.PalmShift);
            const auto ShinStart=Tibia[0].GetLocation();
            const auto Rod=Ankle[0].GetLocation()-ShinStart;
            const double Along=FMath::Clamp(((Joint+Lever-ShinStart)|Rod)/FMath::Max(.01,Rod.SizeSquared()),0.,1.);
            const auto Gap=Joint-ShinStart-Rod*Along;
            const double Radius=16.2*Window(.035,.15,.8,.96,Wind);
            if((Gap+Lever).SizeSquared()<Radius*Radius){
                const auto Out=Gap.GetSafeNormal(1.e-8,-Across);
                const double Room=FMath::Min(.93*Lever.Size(),(Radius*Radius-Gap.SizeSquared()-Lever.SizeSquared())/(2.*FMath::Max(.01,Gap.Size())));
                const auto Tangent=(Lever-Out*(Lever|Out)).GetSafeNormal(1.e-8,Front);
                const auto Safe=Out*Room+Tangent*FMath::Sqrt(FMath::Max(0.,Lever.SizeSquared()-Room*Room));
                Sleeve=BufferStep(Base*PreviousSleeve,(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized(),9.15*Spec.Servo);
            }
        }
        // Carry the breech over the leg as the hip turns through the return.
        // Check the cuff and, when deployed, the front and rear of the breech.
        if(Stowing&&Trip<.24){
            auto KeepOff=[&](FVector Mark,double Radius){
                const auto Lever=Sleeve.RotateVector(Mark);
                const auto Gap=[&](const FVector& SegmentA,const FVector& SegmentB){
                    const auto Rod=SegmentB-SegmentA;
                    const double Along=FMath::Clamp(((Joint+Lever-SegmentA)|Rod)/FMath::Max(1.,Rod.SizeSquared()),0.,1.);
                    return Joint-SegmentA-Rod*Along;
                };
                const auto KneePin=Tibia[0].GetLocation();
                const auto ShankGap=Gap(KneePin,Ankle[0].GetLocation());
                const auto ThighGap=Gap(Femur[0].GetLocation(),KneePin);
                const auto Delta=(ShankGap+Lever).SizeSquared()<(ThighGap+Lever).SizeSquared()?ShankGap:ThighGap;
                if((Lever+Delta).SizeSquared()>=Radius*Radius)return;
                const auto Out=Delta.GetSafeNormal(.0001,-Across);
                const double Limit=(Radius*Radius-Delta.SizeSquared()-Lever.SizeSquared())/(2.*FMath::Max(.001,Delta.Size()));
                const double Room=FMath::Min(.94*Lever.Size(),Limit);
                if((Lever|Out)>=Room)return;
                const auto Tangent=(Lever-Out*(Lever|Out)).GetSafeNormal(.0001,-Across);
                const auto Safe=Out*Room+Tangent*FMath::Sqrt(FMath::Max(0.,Lever.SizeSquared()-Room*Room));
                Sleeve=BufferStep(Base*PreviousSleeve,(TideIK::Align(Lever,Safe)*Sleeve).GetNormalized(),9.15*Spec.Servo);
            };
            KeepOff({1.5,-1.5,-8.5},11.9);
            if(Track.A>.02&&S.Extension>.02){
                KeepOff({4.,-1.,-13.5},13.3);
                KeepOff({4.,-1.,-20.5},12.4);
            }
        }
        const FVector OpenSide=Front+Across*(I?.36:-.36);
        const double Margin=S.FrameId==1?7.88:S.FrameId==2?5.5:6.24;
        if(((Sword&&S.FrameId!=0)||(I&&Wind>0.))&&Trip<.01&&Hold<=.001)Sleeve=BufferStep(Base*PreviousSleeve,Sleeve,9.12*Spec.Servo);
        if(Attached)Sleeve=Orient(ClampedWrist,Wrist+Track.PalmShift,LoadedWrist-Joint);
        Sleeve=ClearFloor(Sleeve,Joint,Face,Margin,OpenSide.GetSafeNormal());
        if(!I&&S.FrameId==0)Sleeve=ClearFloor(Sleeve,Joint,{-1.64,-5.58,-7.25},.72,Front);
        if(!I&&S.Extension>.001){
            if(Sword){
                if(Track.A>.03)Sleeve=ClearFloor(Sleeve,Joint,{4.33,-5.,-22.55+Track.First()},1.96,Front);
                if(Track.B>.025)Sleeve=ClearFloor(Sleeve,Joint,{4.33,-5.,-32.49+Track.Second()},1.72,Front);
                if(!S.FrameId&&Track.C>.021)Sleeve=ClearFloor(Sleeve,Joint,Spec.BladeEnd()+Up*Track.Third(),.21,Front);
                if(S.FrameId&&Track.C>.021){
                    for(int32 Pass=0;Pass<2;Pass++)
                        Sleeve=ClearFloor(Sleeve,Joint,FTideMelee::Lowest(S.FrameId,Sleeve,Track),.12,Front);
                }
            }
            if(Gun&&Track.A>.02)Sleeve=ClearFloor(Sleeve,Joint,Spec.Rail()+Up*Track.End(),3.21,Front);
        }
        const double Load=Ramp(.55,.975,Trip)*(1.-Ramp(.04,.58,Recover));
        WristPlane[I]=100.;
        if(Load>0.){
            // Leave some wrist travel in reserve until weight has settled.
            // Pointing a finger dead vertical creates a singular velocity at
            // first contact, followed by a visible outward snap.
            const double Spare=.09+.72*(1.-Ramp(.93,.993,Trip));
            const FQuat Supported=SeatHand(S.FrameId,Side,Joint,Sleeve,OpenSide.GetSafeNormal(),Spare);
            Sleeve=FQuat::Slerp(Sleeve,Supported,Load).GetNormalized();
            const bool Braced=Heavy&&!I&&!S.Left&&!P.Line.Live&&!Attached&&P.StartMachine.Primed;
            const auto Prior=Snap?FQuat::Identity:Braced?
                (P.StartMachine.Chest.GetRotation()*PreviousSleeve).GetNormalized():Elbow[I].GetRotation();
            if(!Snap){
                const double Arc=Prior.AngularDistance(Sleeve);
                if(Arc>11.*Dt){
                    const FQuat Buffered=FQuat::Slerp(Prior,Sleeve,11.*Dt/Arc).GetNormalized();
                    if(Joint.Z+GripPad(S.FrameId,Side,Buffered).Z>FTideFrame::Floor+.023)Sleeve=Buffered;
                }
            }
            WristPlane[I]=Joint.Z+GripPad(S.FrameId,Side,Sleeve).Z-FTideFrame::Floor;
        }
        LowerLocal[I]=(Inverse*Sleeve).GetNormalized();
        Elbow[I]=FTransform(Sleeve,Joint);
        double Open=.32+.21*Walk+.16*Pulse;
        if(!I){
            FQuat HandPose=Sleeve;
            if(Attached)HandPose=ClampedWrist;
            else if(!Snap){
                // The wrist can still be rolled when the next cassette
                // takes over or a knockdown begins. Bleed off that rotation
                // at the actuator rate even after the active slot changes.
                const double RollArc=WristRest.AngularDistance(FQuat::Identity);
                if(RollArc>5.6*Dt)HandPose=(Sleeve*FQuat::Slerp(WristRest,FQuat::Identity,5.6*Dt/RollArc)).GetNormalized();
            }
            LeftHand=FTransform(HandPose,Elbow[0].TransformPosition(Wrist+Track.PalmShift));
            Palm=LeftHand.TransformPosition(Spec.Pad);
            PlaceLeftPorts(*this,S,Track);
            AimCosine=Sighting?(Bore|(Goal-Joint-Elbow[0].TransformVectorNoScale(Offset)).GetSafeNormal()):-1.;
            Open*=1.-FMath::Max(SightLine,Sword?Ramp(.0,.235,double(S.Extension)):Gun?Ext:0.);
            if(Hold>0)Open=M.HeldPart>=0?0.:M.ThrowTime>0?Ramp(.28,.47,Fling):.97*Hold;
        }else{
            Tool=Mount(Elbow[I],Wrist+Down*(4.*Stab),FRotator(-Pull*3.,0,0));
            Knuckles=Press(Spec.Pad);
            Open*=1.-FMath::Clamp(Pull*4.+Smash*3.+Wind*2.,0.,1.);
        }
        Open=FMath::Lerp(Open,.74,FMath::Clamp(Trip+Recover,0.,1.));
        const float Loose=float(FMath::Clamp(Open*(1.-GuardArm),0.,1.));
        Fingers[I]=Snap?Loose:FMath::FInterpTo(Fingers[I],Loose,Dt,Loose>Fingers[I]?10.f:22.f);
        Fingers[I]=FMath::Lerp(Fingers[I],float(BearingPads::Open),float(Ramp(.33,.55,Trip)));
        // The wide salvage grapple shares clearance with the last two
        // knuckles. Release that stop once the emergency cassette retracts.
        if(!I&&M.HeldPart>=0)Fingers[I]=M.GripSpread;
        if(Heavy&&!I&&S.Left==0&&(P.Line.Live||(!M.Recovering()&&S.Health>0.f)))
            Fingers[I]=FMath::Min(Fingers[I],.355f);
    }
    if(S.FrameId==1&&!Carrying&&!S.Left&&!P.Line.Live&&Trip>.46){
        // Unload the inside of the broad shank. Rotate the elbow around
        // the two fixed pivots, with a second small twist of the cuff.
        // The hand remains seated, and the next servo tick starts from
        // the driven angles, without accumulating the passive bearing.
        const double Stop=Ramp(.46,.90,Trip)*(1.-Ramp(.29,.92,Recover));
        const auto UpperDrive=UpperLocal[0],LowerDrive=LowerLocal[0];
        TideGrip::Swivel(*this,S,26.*Stop,10.*Stop);
        UpperLocal[0]=UpperDrive;LowerLocal[0]=LowerDrive;
    }
    if(Carrying){
        const double Orbit=M.GripTrim+HipRelief(*this,S);
        if(Orbit!=0.||M.GripRoll!=0.f)TideGrip::Swivel(*this,S,Orbit,M.GripRoll);
        FollowGrip(*this,S);
    }
    Primed=true;
}

// Re-seat the arm after a capture or a contact projection. Every pivot
// retains its authored length, including the newly articulated wrist.
void TideGrip::Align(FSounding& S)
{
    auto& P=S.Physics;
    auto& R=P.Machine;
    const auto& M=P.Motion;
    if(M.HeldPart<0||M.HeldPart>=P.Animal.Num)return;
    const auto& F=S.Frame();
    const auto& Patch=P.Animal.Link[M.HeldPart];
    const FQuat Hand=(Patch.GetRotation()*M.CapturedWrist).GetNormalized();
    const FVector Pin=Patch.TransformPosition(M.Grip)-Hand.RotateVector(M.HandContact);
    const FVector Root=R.Shoulder[0].GetLocation();
    const FVector Upper=FTideFrame::Side(F.Elbow-F.Arm,0);
    const FVector Lower=FTideFrame::Side(F.Wrist-F.Elbow,0)+FCarriage(S).PalmShift;
    FTransform A,B;
    const FVector Pole=Pin-Hand.RotateVector(Lower)-Root-ElbowRelief(S);
    TideIK::Limb(R.Shoulder[0].GetRotation(),Root,Pin,Upper,Lower,Pole,A,B);
    R.Shoulder[0]=A;
    const FVector Joint=B.GetLocation();
    const FQuat Sleeve=(TideIK::Align(Hand.RotateVector(Lower),Pin-Joint)*Hand).GetNormalized();
    R.Elbow[0]=FTransform(Sleeve,Joint);
    R.LeftHand=FTransform(Hand,R.Elbow[0].TransformPosition(Lower));
    R.Palm=R.LeftHand.TransformPosition(F.Pad);
    PlaceLeftPorts(R,S,FCarriage(S));
    R.UpperLocal[0]=(R.Chest.GetRotation().Inverse()*A.GetRotation()).GetNormalized();
    R.LowerLocal[0]=(R.Chest.GetRotation().Inverse()*Sleeve).GetNormalized();
    const double Orbit=M.GripTrim+HipRelief(R,S);
    if(Orbit!=0.||M.GripRoll!=0.f)Swivel(R,S,Orbit,M.GripRoll);
    FollowGrip(R,S);
}

void TideGrip::Swivel(FMachine& R,const FSounding& S,double Angle,double Roll)
{
    // The free elbow orbit is the shoulder-to-wrist line. Neither the palm
    // nor the shoulder translates. Roll the sleeve only enough to maintain
    // its pin, so a protrusion can pass the side of a jaw under load.
    const auto& F=S.Frame();
    const FCarriage Track(S);
    const FVector Arm=FTideFrame::Side(F.Elbow-F.Arm,0);
    const FVector Wrist=FTideFrame::Side(F.Wrist-F.Elbow,0)+Track.PalmShift;
    const FVector Root=R.Shoulder[0].GetLocation(),Pin=R.LeftHand.GetLocation();
    const FQuat Orbit((Pin-Root).GetSafeNormal(1.e-7,FVector::DownVector),FMath::DegreesToRadians(Angle));
    // Shift the hinge on its orbit with the shortest swing. Composing the
    // orbit quaternion directly would also wind the upper-arm armour about
    // its own axis once per solver pass, even when the hand is stationary.
    const FQuat Rest=R.Shoulder[0].GetRotation();
    const FVector Axis=Rest.RotateVector(Arm);
    const FQuat Upper=(TideIK::Align(Axis,Orbit.RotateVector(Axis))*Rest).GetNormalized();
    R.Shoulder[0]=FTransform(Upper,Root);
    const FVector Hinge=R.Shoulder[0].TransformPosition(Arm);
    // A separate hydraulic bearing rotates the shroud around its joint
    // line. The captured hand stays pressed on the same animal triangle.
    const FQuat Rotate((Pin-Hinge).GetSafeNormal(1.e-7,FVector::DownVector),FMath::DegreesToRadians(Roll));
    const FQuat Sleeve=(Rotate*TideIK::Align(R.Elbow[0].TransformVectorNoScale(Wrist),Pin-Hinge)*R.Elbow[0].GetRotation()).GetNormalized();
    R.Elbow[0]=FTransform(Sleeve,Hinge);
    R.UpperLocal[0]=(R.Chest.GetRotation().Inverse()*Upper).GetNormalized();
    R.LowerLocal[0]=(R.Chest.GetRotation().Inverse()*Sleeve).GetNormalized();
    PlaceLeftPorts(R,S,Track);
}
