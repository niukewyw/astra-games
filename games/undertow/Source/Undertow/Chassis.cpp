#include "Chassis.h"
#include "Sounding.h"

const FTideFrame& FTideFrame::For(int32 FrameId)
{
    static const FTideFrame Frames[3]={
        // M01, all-purpose hydraulic strider.
        {{0,0,40},{0,0,44},{2,0,65},{0,6,40},{4,8.4,24.6},{-.6,10.5,6},
         {-0.,15,60},{-3,19,46},{1,21,38},{2,0,-4.5},3260.,18.1,57.,1.,153.,24.6,.98,1,51.,31.,{4.,-8.,-21.}},
        // M02, high bollard pull, broad stance, heavier ram.
        {{0,0,32},{0,0,35},{4,0,51},{0,7,32},{4,11,19.5},{-1,13,5},
         {0,18,49},{-3,22,34},{1,24,24},{2,0,-6.5},5190.,15.6,46.,.84,126.,31.4,1.09,0,44.,35.,{4.,-11.,-23.8}},
        // M03, high ground clearance, light steering and short actuator return.
        {{0,0,43},{0,0,46},{2,0,66},{0,5,43},{4,8,25},{-1,12,5},
         {0,13,61},{-3,17,46},{1,19,35},{2,0,-4},2480.,22.4,66.,1.23,184.,21.7,.85,2,44.,49.,{4.,-7.2,-20.2}}
    };
    return Frames[FMath::Clamp(FrameId,0,2)];
}
const FRunningGear& FRunningGear::For(int32 FrameId)
{
    static constexpr FRunningGear Gears[3]={
        {32.8f,57.5f,74.f,.782f,.711f,.306f,3.02f},
        {26.6f,42.8f,58.f,.742f,.675f,.358f,3.46f},
        {41.1f,77.4f,97.f,.815f,.754f,.270f,2.83f}
    };
    return Gears[FMath::Clamp(FrameId,0,2)];
}
void FTideFrame::BladeSection(double Along,double& Offset,double& HalfWidth)const
{
    // Each slide starts ten metres beyond its parent, with a short overlap.
    // The middle station carries 69% of the base width. The axial camber
    // stays along local X even though the flats have a 54 degree cant.
    const int32 Segment=Along<=10.55?0:Along<=20.49?1:2;
    const double Length=Segment==0?10.55:Segment==1?10.49:LastBlade-32.;
    const double Base=Segment==0?2.38:Segment==1?1.98:1.47;
    const double End=Segment==0?2.04:Segment==1?1.56:.036;
    const double Station=Length*.57;
    const double D=FMath::Clamp(Along-10.*Segment,.19,Length);
    const bool First=D<Station;
    const double Phase=First?(D-.19)/(Station-.19):(D-Station)/(Length-Station);
    const double Middle=FMath::Lerp(Base,End,.31);
    HalfWidth=First?FMath::Lerp(Base,Middle,Phase):FMath::Lerp(Middle,End,Phase);
    Offset=First?.112*Phase:FMath::Lerp(.112,Segment==2?1.02:.33,Phase);
}
FCarriage::FCarriage(const FSounding& S)
{
    Carrier=S.FrameId;
    const double E=S.Extension;
    GuardStroke=S.FrameId==1?5.56:6.35;
    // The broad canister receiver has less room at the elbow. The next
    // stage takes the balance. Unobstructed full recoil remains 3.80 m.
    Receiver=S.FrameId==1?1.13:1.90;
    BladeStroke=S.Frame().LastBlade-32.49;
    RailStroke=S.Frame().Barrel-26.5;
    Setback=FMath::Clamp(double(S.Physics.RailBack),0.,RailStroke+6.7);
    if(S.FrameId==1)Buffer=FMath::SmoothStep(6.,11.,Setback);
    else{
        // A low firing stance brings the receiver against the elbow stock.
        // Take up the remainder on the internal damper without moving the
        // muzzle or changing recoil timing.
        Buffer=FMath::Max(FMath::SmoothStep(.21,.86,double(S.Physics.Motion.Crouch)),
            S.FrameId?0.:FMath::SmoothStep(.0,.65,double(S.Physics.Motion.Run)));
    }
    A=FMath::SmoothStep(.07,.49,E);
    B=FMath::SmoothStep(.33,.73,E);
    C=FMath::SmoothStep(.59,.987,E);
    if(S.Left==1){
        // Shift the whole fist on its wrist carriage before deploying the
        // guard. The two slides share a sleeve and never move the blade axis.
        const double Travel=S.FrameId==1?7.75:5.5;
        EdgeReturn=S.Physics.Motion.EdgeReturn;
        PalmShift=FTideFrame::BladeNormal()*(Travel*FMath::SmoothStep(0.,.30,E));
        A=FMath::SmoothStep(.28,.55,E);
        B=FMath::SmoothStep(.46,.8,E);
        C=FMath::SmoothStep(.65,.987,E);
    }
    // The slide has a position before the next discharge. A repeated flash
    // must never move the muzzle back to its rest position instantaneously.
    Recoil=S.Physics.Motion.BufferSlide;
    // Draw the dart back into the guide before an open-hand reach or a
    // guard. The cable exit stays fixed and cannot retract under tension.
    if(!S.Left&&!S.Physics.Line.Live&&!S.Linked&&!S.GalleryOpen()){
        const double Lift=FMath::Max(double(S.Physics.Motion.GrabReach),double(S.Brace));
        SafetyTravel=(S.FrameId==0?10.2:S.FrameId==1?10.7:8.4)*FMath::SmoothStep(0.,.66,Lift);
        // Advance the knuckles on the wrist slide as the line head seats.
        // The free knuckle is the leading contact, not the cable fairing.
        const double Feed=S.FrameId==0?1.87:S.FrameId==1?1.49:2.12;
        // The longer travel on the fast frame has to seat one tick earlier.
        // A moving palm on a contact-limited sleeve would pull the captured
        // surface off its original pin even while the elbow is stationary.
        const double Seated=S.FrameId==2?.615:.65;
        PalmShift=FVector::DownVector*(Feed*FMath::SmoothStep(0.,Seated,double(S.Physics.Motion.GrabReach)));
    }
    if(!S.Left&&!S.Physics.Line.Live&&S.Physics.DartLimit>=0.f)SafetyTravel=S.Physics.DartLimit;
    if(Carrier==1&&SafetyTravel>0.)
        BridgeAngle=FMath::DegreesToRadians(80.)*FMath::Min(StrokeFraction(),double(S.Physics.Machine.GuideBank));
    // References after a rollback must describe the accepted hand slide.
    if(S.Physics.Machine.PalmCommitted&&!S.GalleryOpen())PalmShift=S.Physics.Machine.PalmDrive;
}
const FAbyssProfile& FAbyssProfile::For(int32 BeastId)
{
    static const FAbyssProfile Forms[3]={
        // K01 drives through a bite. K02 fights behind a tall, flexible neck.
        // K03 braces its shell on a wide tripod before an asymmetric pincer.
        {4930.,31.f,49.f,64.f,62.f,141.f,55.f,111.f,41.f,1.57f,1.84f,1.92f,3.13f,2.95f,10.5f,-7.f},
        {3820.,35.f,47.f,62.f,60.f,153.f,58.f,137.f,48.f,1.39f,1.66f,2.14f,3.19f,2.71f,1.8f,-9.1f},
        {6710.,27.f,47.f,60.f,68.f,126.f,49.f,86.f,33.f,1.71f,2.07f,2.21f,3.47f,3.26f,.74f,-4.6f}
    };
    return Forms[FMath::Clamp(BeastId,0,2)];
}
