#include "Dynamics.h"
#include "Sounding.h"
#include <cmath>
void FHookWeight::Swing(double Dt,FVector Air,FVector DeltaVelocity)
{
    if(Dt<=0)return;
    constexpr double G=9.80665;
    V+=FVector::VectorPlaneProject(DeltaVelocity,Axis);
    const int Steps=FMath::Clamp(FMath::CeilToInt(Dt*120.-1.e-5),1,60);
    const double H=FMath::Min(Dt,.5)/Steps;
    for(int I=0;I<Steps;I++){
        const FVector Relative=Air-V;
        // Projected area of the block, tackle and the pair of ropes is approximately 6.1 m².
        const FVector A=FVector(0,0,-G)+Relative*(.5*1.24*1.19*6.1*Relative.Size()/Mass)-V*.075;
        Tension=Mass*FMath::Max(0.,(Axis|A)+V.SizeSquared()/Span);
        V+=FVector::VectorPlaneProject(A,Axis)*H;
        Axis=(Axis+V*(H/Span)).GetSafeNormal(1.e-12,FVector::DownVector);
        V=FVector::VectorPlaneProject(V,Axis);
    }
}
void FPendulum::Follow(const FVector& Target,float Dt,double Frequency,double Damping)
{
    // Implicit spring update. Damping here is a fraction of critical damping.
    const double K=Frequency*Frequency;
    Rate=(Rate+(Target-Pos)*(Dt*K))/(1.+2.*Dt*Frequency*Damping+Dt*Dt*K);
    Pos+=Dt*Rate;
}
namespace Ground
{
    FVector Rest(const FSounding& S,int I){
        const double K=I==0?-1.:1.;
        const auto& Spec=S.Frame();
        const auto& M=S.Physics.Motion;
        const double Scale=(Spec.Pelvis.Z-Spec.Foot.Z)/34.;
        const FVector Front=FRotator(0,M.HipYaw,0).Vector(),Side=FVector::UpVector^Front;
        const double Lead=I?-17.7:12.6;
        // Step onto the front heel before lowering the trailing knee. A fall
        // plants both heels ahead of the hip to keep the linkage clear of the floor.
        const double X=Spec.Foot.X+K*S.Brace*3.76+Scale*(Lead*M.Kneel+16.*M.Down+M.SideCut*K*3.);
        const double Width=Spec.Foot.Y+S.Brace*1.76+1.5*M.Crouch+1.25*M.Down;
        return S.Pilot+Front*X+Side*K*Width+FVector(0,0,Spec.FootZ());
    }
    double Ease(double T){return T*T*(3.-2.*T);}

    // Lower hull of the actual tread in ankle-local X/Z. The rim extends
    // beyond the flat; projecting the bounding rectangle floats a pitched boot.
    static double TreadRise(int32 Model,double Radians)
    {
        struct FProfile{double Height,Heel,Flat,Toe;};
        static constexpr FProfile Profiles[]={
            {6.,6.13996,9.12496,9.67701},
            {5.,6.82667,11.13002,11.68211},
            {5.,5.97644,9.60350,10.07851}};
        const auto& Shoe=Profiles[FMath::Clamp(Model,0,2)];
        const double Z=FMath::Cos(Radians),X=FMath::Sin(Radians);
        double Depth=Shoe.Height*Z;
        if(X>=0.)Depth+=X*Shoe.Heel;
        else{
            Depth-=X*Shoe.Flat;
            // Lower bead, first bevel and the two corners of the toe plate.
            auto Edge=[&](double Inset,double Lift){
                Depth=FMath::Max(Depth,(Shoe.Height-Lift)*Z-(Shoe.Toe-Inset)*X);
            };
            Edge(.339,.034);
            Edge(.28848,.05508);
            Edge(.01656,.26052);
            Edge(0.,.298);
        }
        return FMath::Max(Depth-Shoe.Height,0.);
    }

    // Project the moving boot out of the planted boot in the latter's frame.
    // Envelopes come from the heel, toe, and outside rails of each UTM mesh.
    void ClearSole(FStrider& Swing,const FStrider& Support,int32 I,int32 FrameId)
    {
        const double HalfLength=FrameId==1?9.82:FrameId==2?8.27:8.34;
        const double HalfWidth=FrameId==1?8.08:FrameId==2?5.26:5.87;
        const double Offset=FrameId==1?1.886:FrameId==2?1.836:1.357;
        const FVector Front=FRotator(0,Support.Yaw,0).Vector();
        const FVector Out=(FVector::UpVector^Front)*(I?1.:-1.);
        const FVector Moving=FRotator(0,Swing.Yaw,0).Vector();
        const FVector Span=Swing.At-Support.At+(Moving-Front)*Offset;
        const double C=FMath::Abs(Front|Moving),R=FMath::Abs(Out|Moving);
        const double Along=HalfLength*(1.+C)+HalfWidth*R;
        const double Across=HalfWidth*(1.+C)+HalfLength*R;
        if(FMath::Abs(Span|Front)<Along){
            const double Clearance=FMath::Max(0.,Across+.16-(Span|Out));
            Swing.At+=Out*Clearance;
        }
    }
}
void FDynamics::Initialize(FSounding& S)
{
    Carapace::PrepareHarbour(S.Region);
    Carapace::PrepareMachine(S.FrameId);
    Ready=true;Seated=false;PreviousPilot=S.Pilot;OldYaw=S.Heading;
    PreviousHull=FTransform(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
    Motion.HipYaw=S.Heading;Motion.HipRate=0.f;
    for(int I=0;I<2;I++){
        auto& F=Feet[I];
        F.At=F.Lock=F.From=F.Goal=Ground::Rest(S,I);
        F.Yaw=F.FromYaw=S.Heading;
    }
    Animal.Solve(S);
    Machine.Solve(S);
    if(this==&S.Physics&&Animal.Bind&&S.Page==EWatch::Battle)Carapace::FitBerth(S);
    RememberArms();
    MechWater.Rig(S,Machine,0.);
    BeastWater.Beast(S,Animal,0.);
    Line.Reset(Machine.Socket);
    Line.Live=false;DartLimit=-1.f;
}
void FDynamics::FeetOnDeck(FSounding& S,float Dt)
{
    using namespace Ground;
    const double Neutral=S.Frame().FootZ();
    const FVector Velocity=(S.Pilot-PreviousPilot)/Dt;
    const FVector Accel=((Velocity-LastVelocity)/Dt).GetClampedToMaxSize(126.);
    GroundSpeed=FMath::FInterpTo(GroundSpeed,float(Velocity.Size2D()),Dt,6.8f);
    TurnRate=FMath::FInterpTo(TurnRate,FMath::FindDeltaAngleDegrees(OldYaw,S.Heading)/Dt,Dt,9.f);
    PreviousPilot=S.Pilot;OldYaw=S.Heading;LastVelocity=Velocity;
    SeatRecovery=FMath::Max(0.f,SeatRecovery-Dt);
    const auto& Spec=S.Frame();
    const float Gain=float(Spec.Servo);
    const auto& Gear=FRunningGear::For(S.FrameId);
    const float Running=FMath::SmoothStep(.11f,.88f,Motion.Run)*FMath::SmoothStep(3.f,float(Spec.Advance),GroundSpeed);
    const double Continuation=FMath::SmoothStep(0.,.37,double(Motion.Run));
    Damper.Follow(FVector::ZeroVector,Dt,21.*Gain,.47);
    Hand.Follow(GripDemand,Dt,18.*Gain,.71);
    // Load the heel on the opposite side before full thrust, then catch
    // the chassis on the leading foot as the nozzles return to trim.
    const double BurstPhase=S.Dash>0?1.-S.Dash/.72:1.;
    const double Start=FMath::SmoothStep(0.,.12,BurstPhase)*(1.-FMath::SmoothStep(.13,.39,BurstPhase));
    const double Stop=FMath::SmoothStep(.53,.76,BurstPhase)*(1.-FMath::SmoothStep(.8,1.,BurstPhase));
    const float Shift=float((S.DashVec|S.Broadside())*(Stop-Start));
    HeelLoad=FMath::FInterpTo(HeelLoad,Shift,Dt,18.f*Gain);
    const float BodyError=FMath::FindDeltaAngleDegrees(Motion.HipYaw,S.Heading+Motion.SideCut*14.f);
    const float W=10.f*Gain;
    Motion.HipRate=(Motion.HipRate+BodyError*Dt*W*W)/(1.f+1.78f*Dt*W+Dt*Dt*W*W);
    Motion.HipRate=FMath::Clamp(Motion.HipRate,-221.f*Gain,221.f*Gain);
    Motion.HipYaw=float(FRotator::NormalizeAxis(Motion.HipYaw+Motion.HipRate*Dt));
    const double Side=FMath::Clamp(Velocity|S.Broadside(),-23.,23.);
    const double Forward=FMath::Clamp(Velocity|S.Forward(),-23.,23.);
    Landing=FMath::Max(0.f,Landing-Dt*3.9f);
    // The rear heel must lift before the knee descends. Carry the toe pitch
    // between footfalls so a planted boot never teleports on entry or release.
    const float RearPitch=Motion.LowTime>.48f||Motion.Kneel>.29f?(S.FrameId==1?-15.8f:-21.f):0.f;
    if(Feet[0].Down() && Feet[1].Down()){
        float Error[2];
        for(int I=0;I<2;I++){
            const FVector Q=Rest(S,I);
            Error[I]=FVector::Dist2D(Feet[I].Lock,Q)+FMath::Abs(FMath::FindDeltaAngleDegrees(Feet[I].Yaw,Motion.HipYaw))*.068f;
            if(I)Error[I]+=FMath::Abs(Feet[I].Pitch-RearPitch)*.168f;
        }
        int N=Next;
        // A forward run alternates even if the weight of a deployed tool
        // makes the foot just put down slightly farther from its hip.
        if(Error[1-N]>Error[N]+2.2f+Running*3.8f)N=1-N;
        // At the start of a sidestep unweight the leading skate first.
        if(GroundSpeed<5.f && FMath::Abs(Side)>FMath::Abs(Forward)+.6 && Error[1-N]>1.2f)N=Side>0?1:0;
        if(Error[N]>(GroundSpeed<.52?1.15f:2.16f)){
            auto& F=Feet[N];F.From=F.Lock;F.FromYaw=F.Yaw;F.FromPitch=F.Pitch;F.GoalPitch=N?RearPitch:0.f;F.Clock=0;
            F.Duration=FMath::Clamp((.608f-.0091f*GroundSpeed-.00114f*FMath::Abs(TurnRate))/Gain,.213f,.55f);
            // Load is taken once at toe-off. A planted pin never slides
            // because its immersion changed under a passing wave.
            F.Duration*=1.f+.082f*MechWater.FootLoad[N];
            F.Skim=float(FMath::SmoothStep(11.,34.,Velocity.Size2D()));
            F.Pace=Running*(1.f-FMath::SmoothStep(.01f,.28f,S.Dash));
            const float Corner=FMath::Clamp(FMath::Abs(TurnRate)/130.f,0.f,1.f);
            const float Cycle=Gear.StepTime*(1.f+.055f*MechWater.FootLoad[N]-.19f*Corner);
            F.Duration=FMath::Lerp(F.Duration,Cycle,F.Pace);
            if(F.GoalPitch!=F.FromPitch||Motion.Kneel>.025f||Motion.Down>.08f||Motion.Rise>.03f)F.Duration=.255f;
            // Preserve the planted foot. Switch support before it runs out of travel.
            const auto D=Rest(S,1-N)-Feet[1-N].Lock;
            const auto V=Velocity.GetSafeNormal2D();
            double Allowance=FMath::Sqrt(FMath::Max(0.,107.1-D.SizeSquared2D()+FMath::Square(D|V)))-(D|V);
            const double Limit=Allowance/FMath::Max(Velocity.Size2D()+1.,16.);
            F.Duration=FMath::Lerp(FMath::Clamp(F.Duration,.215f,float(FMath::Max(.215,Limit))),
                F.Duration,F.Pace);
            // Touch down half a stance ahead of the moving hip. With this
            // placement the load-bearing leg passes over its pin at midstance.
            F.Goal=Rest(S,N)+(Velocity*(F.Duration*(1.46f+.04f*F.Pace))).GetClampedToMaxSize2D(16.);
            Next=1-N;
        }
    }
    float Stride=0;
    for(int I=0;I<2;I++){
        auto& F=Feet[I];
        const FVector Anchor=Rest(S,I);
        // Only a true overextension can drag the support foot. A brace or a
        // kneel changes the *next* landing target, never today's contact patch.
        const FVector Hip=S.Pilot+FRotator(0,Motion.HipYaw,0).RotateVector(FTideFrame::Side(Spec.Hip-Spec.Pelvis,I));
        const FVector Delta=F.Lock-Hip;
        const double Reach=(Spec.Knee-Spec.Hip).Size()+(Spec.Foot-Spec.Knee).Size();
        const double MaxPlanar=Reach*(.64+.16*FMath::Max(Motion.Kneel,Motion.Down));
        if(F.Down()&&Delta.SizeSquared2D()>MaxPlanar*MaxPlanar){
            F.Lock=Hip+Delta.GetSafeNormal2D()*MaxPlanar+FVector(0.,0.,Delta.Z);
        }
        if(!F.Down()){
            const double SupportDistance=FVector::Dist2D(Feet[1-I].Lock,Rest(S,1-I));
            const double Skating=FMath::SmoothStep(7.,17.,Velocity.Size2D());
            const FVector Mate=S.Pilot+FRotator(0,Motion.HipYaw,0).RotateVector(FTideFrame::Side(Spec.Hip-Spec.Pelvis,1-I));
            const FVector Lever=Mate-Feet[1-I].Lock;
            const FVector Along=Velocity.GetSafeNormal2D();
            const double Lead=Lever|Along;
            const double Left=FMath::Sqrt(FMath::Max(0.,FMath::Square(Reach*.595)-Lever.SizeSquared2D()+Lead*Lead))-Lead;
            const double ToLand=FMath::Max(.019,Left/FMath::Max(Velocity.Size2D(),1.));
            const double Shorten=FMath::Clamp((F.Duration-F.Clock)/ToLand,1.,4.6);
            F.Skim=FMath::Max(F.Skim,float(FMath::SmoothStep(11.,34.,Velocity.Size2D())));
            // An express change of support is useful for a lone dash. On a
            // sustained command, shortening every step compounds the deficit:
            // both feet land behind the hip. Use the true remaining reach.
            const double Recovery=1.46*FMath::SmoothStep(8.8,10.6,SupportDistance)*(1.-Continuation);
            const double Rate=1.+Skating*FMath::Max(Shorten-1.,Recovery);
            F.Clock=FMath::Min(F.Clock+Dt*float(Rate),F.Duration);
            const float Phase=F.Clock/F.Duration;
            // Both the heel and the toe must leave and reach the ground with
            // zero vertical speed. A linear sine edge snaps a loaded shin at
            // the stance-to-swing handover, especially after a stagger.
            const float Arc=float(FMath::Sin(PI*Phase));
            const float L=Arc*Arc;
            // An accelerated wet stride skims instead of driving a five
            // metre vertical stroke through its compressed swing interval.
            const float Height=FMath::Clamp(float(FVector::Dist2D(F.From,F.Goal))*.196f,1.24f,4.86f)
                *(1.f-.52f*Motion.Crouch-.27f*Motion.Down)*(1.f-(.69f-.47f*F.Pace)*F.Skim);
            if(Phase<.68f){
                const FVector Desired=Anchor+(Velocity*(F.Duration*(1.62-.12*F.Pace-Phase))).GetClampedToMaxSize2D(16.);
                F.Goal=FMath::VInterpTo(F.Goal,Desired,Dt,8.5f);
            }
            F.Goal=Anchor+(F.Goal-Anchor).GetClampedToMaxSize2D(11.);
            const FVector Prior=F.At;
            F.At=FMath::Lerp(F.From,F.Goal,Ease(Phase));
            F.At.Z=Neutral+L*Height;
            F.Yaw=F.FromYaw+FMath::FindDeltaAngleDegrees(F.FromYaw,Motion.HipYaw)*Ease(Phase);
            F.Pitch=FMath::Lerp(F.FromPitch,F.GoalPitch,float(Ease(Phase)))-L*(11.f-Phase*19.f);
            // Rock on the toe or heel while the boot lifts. In a short shuffle,
            // the toe arc can exceed the requested centre of ankle clearance.
            const double Incline=FMath::DegreesToRadians(double(F.Pitch));
            F.At.Z+=TreadRise(S.FrameId,Incline);
            ClearSole(F,Feet[1-I],I,S.FrameId);
            // A sudden knockdown can displace the nominal foot goal by a full
            // stride. Follow the new normal with the existing step, and settle
            // at the furthest point the ankle actuator can physically reach.
            // One boot covers two support lengths during a swing. The cubic
            // swing needs three times the cruise speed at its midpoint.
            const double Limit=FMath::Max(Spec.Advance*(S.Dash>0?5.33:3.57),Gear.Cruise*3.16*Continuation);
            F.At=Prior+(F.At-Prior).GetClampedToMaxSize2D(Limit*Dt);
            F.Activity=L;
            Stride+=(I?1:-1)*L;
            if(F.Down()){
                F.Lock=F.At;
                const float Strength=FMath::Clamp(float(PI*Height/F.Duration/27),.29f,1.33f);
                Landing=Strength;
                S.StepIndex++;
                if(Motion.Run>.35f&&GroundSpeed>Spec.Advance*.6)++Motion.Strides;
                const FVector Foot=F.Lock+S.Forward()*1.7;
                S.Emit(EBeat::Step,Foot,Strength);
                S.Ripple(Foot,Strength);
                S.Jolt=FMath::Max(S.Jolt,.218f*Strength);
                Carrier.Rate.Z-=Strength*6.1f;
                Seat.Rate+=FVector(.79,0,-1.67)*Strength;
            }
        }else{F.At=F.Lock;F.Activity=0;}
    }
    Stroke=FMath::FInterpTo(Stroke,Stride*1.12f,Dt,10.2f);
    FVector Desired(-Forward*.21-((Accel|S.Forward())*.024)-S.Dash*6.+S.Hurt*7.6,
                    Side*.31+((Accel|S.Broadside())*.037)+TurnRate*.011,
                    -S.Brace*3.84-S.Dash*5.7-.54*FMath::Abs(Stride)-.115*Line.Load);
    Desired.X+=Motion.Brake*4.2-Motion.StepLoad*4.6-Motion.RunLean*4.9;
    Desired.Y+=HeelLoad*4.1+Hand.Pos.Y*2.3+Motion.RunBank*3.1;
    Desired.Z-=Running*(1.06-.61*FMath::Abs(Stride))+.76*Motion.RunBrake;
    Desired.Z-=Motion.Brake*1.45+Motion.StepLoad*1.25+Start*1.58+Stop*1.17+Damper.Pos.X*1.11;
    Desired.X+=MechWater.Attitude.X;
    Desired.Y+=MechWater.Attitude.Y;
    Desired.Z+=.17*FMath::Clamp(MechWater.DragKN.Z/(Spec.Mass*9.80665),-1.,1.)+
        .31*MechWater.LiftKN/(Spec.Mass*9.80665);
    Carrier.Follow(Desired,Dt,8.3*Gain,.79);
    FVector Driver(-.006*(Accel|S.Forward()),-.004*(Accel|S.Broadside()),-Landing*.017);
    Seat.Follow(Driver,Dt,12.,.66);
}
void FDynamics::PushHull(const FSounding& S,FVector Point,FVector Kick)
{
    // Incoming delta-v in world metres per second. Keep the accumulated
    // response on the same vessel: a shell strike must not truncate a ram.
    const FTransform Pose(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
    Kick=Kick.GetClampedToMaxSize(17.);
    ShipV+=FVector(Kick.X,Kick.Y,0.);
    const FVector Arm=Pose.InverseTransformPosition(Point)+FVector(0.,0.,1.35);
    const FVector Local=Pose.InverseTransformVectorNoScale(Kick);
    // About the submerged reaction centre. The effective squared radii
    // include the bridge mass and entrained water. Unreal's positive roll
    // lowers +Y. Positive pitch raises +X, reversing both torque signs.
    const FVector Torque=Local^Arm;
    ShipImpulse=FMath::Clamp(ShipImpulse+float(FMath::RadiansToDegrees(Torque.X/119.)),-76.f,76.f);
    Buoy.Rate.X=FMath::Clamp(Buoy.Rate.X+FMath::RadiansToDegrees(Torque.Y/342.),-38.,38.);
    Buoy.Rate.Z=FMath::Clamp(Buoy.Rate.Z+.38*Kick.Z,-5.4,5.4);
}

namespace Ground
{
    // A strike already owns priority, damage and the first contact effect.
    // While the ram retracts, keep the remaining outer sleeve on this side
    // of the same solid. Probe the end section along its *own* axis to find
    // the length the telescopic slide can still carry in the available gap.
    static void CatchBlade(FSounding& S,float Dt)
    {
        auto& P=S.Physics;
        auto& Return=P.Motion.EdgeReturn;
        if(S.Left!=1||S.Extension<=.65f){Return=0.;return;}
        if(Return<=0.&&FMath::Abs(S.Pilot.Y)<71.)return;
        const FCarriage Track(S);
        const double Stroke=Track.BladeStroke*Track.C;
        const double Prior=FMath::Min(Stroke,Return);
        auto& M=P.Machine;
        const auto& Joint=M.Elbow[0];
        const FVector Axis=Joint.TransformVectorNoScale(FVector::DownVector);
        const FVector Width=Joint.TransformVectorNoScale(FTideFrame::BladeAxis());
        const FVector Normal=Joint.TransformVectorNoScale(FTideFrame::BladeNormal());
        FBlow Face;
        double Required=0.;
        auto Row=[&](FVector Point,double Radius){
            const FVector Full=Point+Axis*Prior;
            FBlow Touch;
            if(!Carapace::SweepHarbour(S.Region,Full-Axis*Stroke,Full,Radius,Touch))return;
            const double In=(1.-Touch.When)*Stroke;
            if(In>Required){Required=In;Face=Touch;}
        };
        if(S.FrameId==1){
            for(int Cross=-2;Cross<=2;Cross++)
                for(int Edge:{-1,1})Row(M.CutTip+Width*(Cross*2.45)+Normal*(Edge*1.32)-Axis*1.26,1.91);
        }else if(S.FrameId==2){
            for(FVector Tip:{M.CutTip,M.CutMate}){
                Row(Tip,.63);
                // The hooked end is not a straight chord. The two points
                // on either side of its curved knee leave a gap at d=30.6.
                Row(Tip-Width*1.67-Axis*1.4-Joint.TransformVectorNoScale(FVector(.119,0.,0.)),.72);
                Row(Tip-Width*3.16-Axis*3.,1.37);
                Row(Tip-Width*4.86-Axis*6.,1.69);
            }
        }else{
            Row(M.CutTip,.55);
            Row(M.CutTip-Axis*6.,.85);
            Row(M.CutTip-Axis*13.,1.44);
        }
        const double Limit=Required>0.?Required+.09:0.;
        Return=FMath::Min(Stroke,FMath::Max(Limit,Prior-Dt*28.));
        const FVector Slide=Axis*(Prior-Return);
        M.CutTip+=Slide;M.CutMate+=Slide;M.HammerFace+=Slide;
        if(Required>0.&&!P.BladeBlocked&&S.Sweep>.09f){
            S.Cut=true;P.BladeBlocked=true;P.BladeStop=S.Sweep;P.BladeResist=.22f;
            P.Motion.Rebound=.58f;
            P.Deflect(S,Face,.54f+S.Force*.32f,1);
            P.Seat.Rate.Y+=4.;P.Carrier.Rate.Y+=8.;
        }
    }

    // Keep the pilot's stance far enough off permanent concrete to swing a
    // knee and carry the selected tool. The striking end can travel further:
    // its first contact still comes from the authored mesh in Strike().
    static void BankRunout(FSounding& S,float Dt)
    {
        if(FMath::Abs(S.Pilot.Y)<71.)return;
        const double Base=S.FrameId==1?40.2:38.7;
        const double Reach=S.Left==1?(S.FrameId==2?50.7:52.2):
                           S.Left==2?(S.FrameId==2?63.8:48.6):Base;
        const double Margin=Base+(Reach-Base)*FMath::SmoothStep(.0,.58,double(S.Extension));
        auto Approach=[&](FVector Axis,double Room){
            if(Room>=Margin+7.)return;
            const double Gap=Room-Margin;
            const double In=FMath::Min(0.,(S.PilotV+S.Impulse)|Axis);
            const double Speed=FMath::Sqrt(2.*107.*FMath::Max(0.,Gap));
            if(In< -Speed){
                const double Load=FMath::Clamp(1.+Speed/In,0.,1.);
                S.PilotV-=Axis*(FMath::Min(0.,S.PilotV|Axis)*Load);
                S.Impulse-=Axis*(FMath::Min(0.,S.Impulse|Axis)*Load);
                if(In< -7.)S.Physics.Motion.Brake=FMath::Max(S.Physics.Motion.Brake,float(Load));
            }
            // Equipping a longer tool or arriving from a side lane must not
            // teleport the machine. Also take back this tick's excess travel.
            if(Gap<0.)S.Pilot+=Axis*FMath::Min(-Gap,Dt*(17.-In));
        };
        const double Side=S.Pilot.Y<0.?-1.:1.;
        Approach(FVector(0.,-Side,0.),215.36-FMath::Abs(S.Pilot.Y));
        const FVector ToGate=S.Pilot-FVector(-253.,168.*Side,0.);
        if(FMath::Abs(ToGate.X)>92.||FMath::Abs(ToGate.Y)>92.)return;
        const FVector Near(FMath::Clamp(ToGate.X,-24.85,24.85),FMath::Clamp(ToGate.Y,-24.18,24.18),0.);
        const FVector Delta=ToGate-Near;
        Approach(Delta.GetSafeNormal2D(1.e-8,FVector(0.,-Side,0.)),Delta.Size2D());
    }
}

void FDynamics::ContactMotion(FSounding& S,float Dt,bool StageOnly)
{
    Ground::BankRunout(S,Dt);
    auto Impact=[&](const FVector& Normal,double DepthAt,FVector At,bool Vessel){
        if(DepthAt<=0)return;
        FVector Relative=S.PilotV+S.Impulse;
        if(Vessel&&Dt>0.){
            const FTransform Pose(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
            const FVector Prior=PreviousHull.TransformPosition(Pose.InverseTransformPosition(At));
            Relative-=((At-Prior)/Dt).GetClampedToMaxSize(29.);
        }
        const double In=FMath::Min(0.,Relative|Normal);
        S.Pilot+=Normal*DepthAt;
        S.PilotV-=Normal*FMath::Min(0.,S.PilotV|Normal);
        S.Impulse-=Normal*FMath::Min(0.,S.Impulse|Normal);
        if(In<-6. && Crush<=0){
            Crush=.86f;WallHits++;
            double Thump=FMath::Min(1.45,-In/32.);
            S.Impulse-=Normal*(In*.215);
            S.Dash=0;
            Carrier.Rate.X+=Thump*29.;Seat.Rate.X+=Thump*11.;
            S.Shake=FMath::Max(S.Shake,float(Thump*.56));
            if(!Vessel){
                // The navigation radius stays conservative. Resolve feedback
                // on the actual wall instead of an invisible movement limit.
                const FVector Near=S.Pilot+FVector(0,0,6.8);
                FBlow Edge;
                if(Carapace::SweepHarbour(S.Region,Near,Near-Normal*67.,.18,Edge)){
                    S.EmitImpact(EBeat::Crash,Edge,float(.6*Thump));
                    At=Edge.At;
                }
                S.Ripple(At,float(Thump));
            }else{
                const FTransform Pose(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
                // The closest vessel rail is only the broad movement
                // envelope. Find an actual facing panel for the contact.
                for(double Z:{6.8,4.8,1.4,-.75,10.5}){
                    const FVector Near(S.Pilot.X,S.Pilot.Y,Heave+Z);
                    FBlow Face;
                    if(!Carapace::SweepFerry(S.Region,Pose,Near,Near-Normal*64.,0.,Face))continue;
                    S.EmitImpact(EBeat::Crash,Face,float(.6*Thump));
                    S.Ripple(Face.At,float(Thump));
                    PushHull(S,Face.At,.31*In*Normal);
                    break;
                }
            }
        }
    };
    Crush=FMath::Max(0.f,Crush-Dt);
    constexpr double Rail=187.;
    for(int K:{-1,1}){
        Impact(FVector(0,-K,0),S.Pilot.Y*K-Rail,FVector(S.Pilot.X,204*K,0),false);
        const FVector P(-253,168*K,0),N=(S.Pilot-P).GetSafeNormal2D(1.e-8,FVector::ForwardVector);
        Impact(N,49.-FVector::Dist2D(S.Pilot,P),P+30.*N,false);
    }
    S.Pilot.X=FMath::Clamp(S.Pilot.X,-355.,452.);
    if(StageOnly)return;
    const FVector A=S.Boat+FRotator(0,HullYaw,0).Vector()*18.;
    const FVector B=S.Boat-FRotator(0,HullYaw,0).Vector()*16.;
    FVector Center=FMath::ClosestPointOnSegment(S.Pilot,A,B);
    FVector D=(S.Pilot-Center).GetSafeNormal2D(1e-8,FVector::RightVector);
    Impact(D,27.-FVector::Dist2D(S.Pilot,Center),Center+9.*D,true);
    // Submerged passage does not suddenly eject the pilot when a breach begins.
    // Grow the support radius with the area actually emerging above the sea.
    const double Clearance=42.*FMath::SmoothStep(-34.,-6.,double(Depth));
    if(S.Range()<Clearance){
        const FVector N=(S.Pilot-S.Foe).GetSafeNormal2D(1e-8,S.Forward()*-1.);
        const double Gap=FMath::Min(Clearance-S.Range(),Dt*42.);
        const double Ratio=S.Fastened?.06:.39;
        const double In=FMath::Min(0.,(S.PilotV+S.Impulse-S.FoeV)|N);
        S.Pilot+=N*(Gap*Ratio);S.Foe-=N*(Gap*(1.-Ratio));
        S.Impulse-=N*In*Ratio*.65;
        S.FoeV+=N*In*(1.-Ratio)*.68;
    }
}
void FDynamics::SettleFinal(FSounding& S,float Dt)
{
    // Keep rollback references local to this recovery step. Unlike a
    // disabled escort in live play, no battle step refreshed them here.
    PreviousPilot=S.Pilot;
    PreviousHull=FTransform(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
    PilotCorrection=AnimalCorrection=BoatCorrection=FVector::ZeroVector;
    Motion.FootProjection=FVector::ZeroVector;
    ContactSteps=0;
    Settle(S,Dt);
}
void FDynamics::Flood(const FSounding& S,float Dt)
{
    // The wreck follows the same collision transaction as the live ship.
    // Advance the accepted pose only, never jump to wall-clock animation time
    // after a swimmer or a pilot has blocked a step.
    ShipV=Buoy.Rate=FVector::ZeroVector;
    ShipImpulse=0.f;
    if(FloodTime==0.)Buoy.Pos={Pitch,Roll,Heave};
    const double Change=FMath::SmoothStep(0.,1.,(FloodTime+Dt)*.23)-
                        FMath::SmoothStep(0.,1.,FloodTime*.23);
    Buoy.Pos+=FVector(-9.,28.,-9.)*Change;
    Pitch=float(Buoy.Pos.X);Roll=float(Buoy.Pos.Y);Heave=float(Buoy.Pos.Z);
}
void FDynamics::Hull(FSounding& S,float Dt)
{
    // Reuse the last accepted step. A rejected heading has zero prior
    // slew, so there is no latent angular jump to apply on release.
    const double LastSlew=FRotator::NormalizeAxis(HullYaw-PreviousHull.GetRotation().Rotator().Yaw);
    PreviousHull=FTransform(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
    FVector Route=S.Boat-Wake;
    Route.Z=0;
    const double PassageSpeed=S.Opt.Level==0?4.22:3.42;
    if(!S.Saved){
        Route.X-=Dt*PassageSpeed;
        Route.Y=92.+FMath::Sin(S.Elapsed*.06f)*8.-70.*FMath::SmoothStep(0.f,1.f,float((122.-Route.X)/370.-.52)*2.5f);
    }else{
        // The last mooring common to all three approaches leaves the 30 m
        // bow clear of the western city, ice apron and basalt shelf. Brake
        // the route only; swell, impact and restoring drift stay independent.
        constexpr double Mooring=-420.;
        const double Remaining=Route.X-Mooring;
        if(Remaining>0.){
            const double ClearGate=FMath::SmoothStep(0.,28.,-248.-Route.X);
            const double Approach=FMath::Lerp(PassageSpeed,5.2,ClearGate);
            // d^(2/3) at the end reaches rest in finite time with acceleration
            // easing back to zero. The slope at the start of braking is zero.
            const double U=Remaining<46.?std::cbrt(Remaining/46.):1.;
            const double Advance=Approach*U*U*(3.-2.*U);
            Route.X=FMath::Max(Mooring,Route.X-Dt*Advance);
        }
    }
    // Broadside drag on the 59 m by 3 m projected waterplane. Implicit
    // drag remains dissipative even when a full ram and a lateral push
    // enter the same physics step.
    const auto Lateral=FVector::UpVector^FRotator(0.,HullYaw,0.).Vector();
    const double SideSlip=ShipV|Lateral;
    const double SwayFactor=(.5*1.025*59.*3./2250.)*Dt*FMath::Max(0.,FMath::Abs(SideSlip)-17.);
    ShipV-=Lateral*(SideSlip*SwayFactor/(1.+SwayFactor));
    ShipV+=(-Wake*.61-ShipV*1.15)*Dt;
    Wake+=ShipV*Dt;
    S.Boat=Route+Wake;
    if(S.Progress()>=.9999f && !S.Saved){
        S.Saved=true;S.Say(ESignal::Safe,3.f);S.Emit(EBeat::Save,S.Boat);
        if(S.Cargo)S.Attack(ELeviathan::Scatter,1.83f);
    }
    double Lead=FMath::SmoothStep(.49,.72,double(S.Progress()))*(1-FMath::SmoothStep(.72,.94,double(S.Progress())));
    // A lateral impact can turn the bow through a fairway bend, but it
    // cannot command a full reversal. Keep the ordinary steering response.
    const double SideTurn=FMath::Clamp(ShipV.Y*1.5,-34.,34.);
    const float Rudder=FMath::FInterpTo(HullYaw,180.f+float(Lead*34.-SideTurn),Dt,1.4f);
    const float MaxSweep=float(FMath::RadiansToDegrees(17./29.5)*Dt);
    float Helm=FMath::Clamp(Rudder,HullYaw-MaxSweep,HullYaw+MaxSweep);
    if(FMath::Abs(ShipV.Y)>17.&&FMath::Abs(LastSlew)<2.){
        // Maximum slew at a 29.5 m bow builds over one pendulum response.
        const float Ramp=MaxSweep*3.54f*Dt;
        const float Coast=HullYaw+float(LastSlew);
        Helm=FMath::Clamp(Helm,Coast-Ramp,Coast+Ramp);
    }
    HullYaw=FMath::Clamp(Helm,HullYaw-MaxSweep,HullYaw+MaxSweep);
    // A catamaran has two immersed waterplanes. Sample the moving float
    // centrelines, never the open tunnel. Approximate the as-built breadth
    // at each longitudinal station (the bow tapers earlier than the stern).
    const FTransform Pose(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
    constexpr double Breadth[5]={5.24,5.30,5.30,5.30,4.38};
    double W=0.,X=0.,H=0.,XX=0.,XH=0.,YH=0.;
    for(int32 I=0;I<5;++I){
        const double Arm=12.*(I-2),Area=Breadth[I];
        for(int32 Side:{-1,1}){
            const FVector At=Pose.TransformPosition({Arm,8.22*Side,0.});
            // At -3 m the keel breaks free; beyond +4.11 m the bridging
            // deck takes the crest. Do not pull on a dry float.
            const double Level=At.Z+FMath::Clamp(double(OceanState::Height(S,At,false))-At.Z,-3.,4.11);
            W+=Area;X+=Area*Arm;H+=Area*Level;
            XX+=Area*Arm*Arm;XH+=Area*Arm*Level;YH+=Area*Side*Level;
        }
    }
    const double Slope=(W*XH-X*H)/(W*XX-X*X);
    const FVector Average(FMath::RadiansToDegrees(FMath::Atan(Slope)),
        -FMath::RadiansToDegrees(FMath::Atan(YH/(8.22*W))),(H-X*Slope)/W);
    constexpr double BuoyFrequency=3.54;
    if(ShipImpulse!=0.f){
        // Limit added roll energy to the interval in which both outer keel
        // edges are still wetted. For a spring, rate^2 + k * angle^2 is
        // proportional to its energy. Reversals can always unload it.
        const double Draft=FMath::Clamp(3.+Average.Z-Heave,0.,3.);
        const double DryAngle=FMath::RadiansToDegrees(FMath::Atan(Draft/(8.22+.5*Breadth[1])));
        const double ProposedRoll=Buoy.Rate.Y+double(ShipImpulse);
        const double Heel=Roll-Average.Y;
        const double Stored=ProposedRoll*Heel>0.?Heel*Heel:0.;
        const double Reserve=BuoyFrequency*FMath::Sqrt(FMath::Max(0.,DryAngle*DryAngle-Stored));
        const double Keep=ProposedRoll*Buoy.Rate.Y>0.?FMath::Abs(Buoy.Rate.Y):0.;
        const double Limit=FMath::Max(Keep,Reserve);
        Buoy.Rate.Y=FMath::Clamp(ProposedRoll,-Limit,Limit);
        ShipImpulse=0.f;
    }
    Buoy.Follow(Average,Dt,BuoyFrequency,.57);
    Pitch=Buoy.Pos.X;Roll=Buoy.Pos.Y;Heave=Buoy.Pos.Z;
}
void FDynamics::VerticalMotion(FSounding& S,float Dt)
{
    const float Before=Depth;
    Tumble=FMath::Max(0.f,Tumble-Dt);
    if(InAir&&S.Move!=ELeviathan::Sunk){
        // Once clear of the water the breach is ballistic. Buoyancy recovers only at re-entry.
        Depth+=VerticalSpeed*Dt-4.903325f*Dt*Dt;
        VerticalSpeed-=9.80665f*Dt;
        if(Depth<=3.4f&&VerticalSpeed<0){
            InAir=false;
            const float Speed=FMath::Clamp(-VerticalSpeed/11.f,.37f,1.81f);
            S.Ripple(S.Foe,1.72f*Speed);
            S.Emit(EBeat::Splash,S.Foe,Speed);
            S.Shake=FMath::Max(S.Shake,Speed*.41f*(1.f-FMath::Clamp(S.Range()/166.f,0.f,1.f)));
        }
        return;
    }
    InAir=false;
    const bool Diving=S.Move==ELeviathan::Plunge;
    // A fast attack timer may finish just before the body clears the
    // surface. Keep the last upward drive through ballistic hand-off,
    // independent of the recovery pose; do not coast through gravity.
    // A prior breach cannot power a later recovery from an unrelated
    // attack. The deeper hulls can still have 6 m to clear when the AI
    // changes pose. Preserve their last drive for at most 0.68 s.
    if(S.Move!=ELeviathan::Breach&&S.Move!=ELeviathan::Recover)Animal.Surfaced=false;
    const bool FollowThrough=S.Move==ELeviathan::Recover&&Animal.Surfaced&&
        S.MoveTime<.68f&&Depth<3.4f&&VerticalSpeed>0.f;
    const bool Launch=S.Move==ELeviathan::Breach||FollowThrough;
    const bool Hoist=Hoisted();
    // The platform beneath a standing rig and the deeper swimming lane
    // have separate vertical datums. The larger bodies need room for the
    // entire carapace, not just the centre of mass, to pass under a trough.
    const bool Large=Animal.Bind&&Animal.Bind->Morphology()>1.01;
    const float DiveDepth=Large?(S.BeastId==0?61.f:S.BeastId==1?71.f:68.f):39.f;
    const float Ratio=DiveDepth/39.f;
    float Desired=Hoist?8.21f:S.Depth();
    // Fin wash does not vanish at the instant the stun timer expires.
    // A swimmer still ascending toward the surface carries the existing
    // recovery stroke into the first glide; no extra impulse is applied.
    if(!Hoist&&S.Bouts>0&&Depth<0.f&&VerticalSpeed>0.f&&
        (S.Move==ELeviathan::Scatter||S.Move==ELeviathan::Trace)){
        Desired=FMath::Max(Desired,6.f*FMath::SmoothStep(4.f,15.f,VerticalSpeed));
    }
    if(!Hoist&&Large){
        if(Diving)Desired=-DiveDepth*FMath::SmoothStep(0.f,.48f,S.MoveRatio());
        if(Launch)Desired=FollowThrough?16.f:-DiveDepth+(DiveDepth+16.f)*FMath::SmoothStep(.037f,.641f,S.MoveRatio());
        if(S.Move==ELeviathan::Sunk)Desired*=Ratio;
    }
    if(!Hoist&&(Diving||Launch||Depth< -16.f)&&S.Move!=ELeviathan::Sunk){
        // A late hit, tow or formation separation can displace an already
        // committed swim. Brake only the component entering the shoal;
        // retain tangential momentum. Never snap the creature up or cut its
        // vertical velocity. The spring below still owns both accelerations.
        FVector Inward;
        const double Room=OceanState::SwimClearance(S.BeastId,S.Foe,Inward);
        constexpr double Brake=51.;
        const double Closing=FMath::Max(0.,-(S.FoeV|Inward));
        const double Halt=Closing*Closing/(2.*Brake);
        const double Clearance=Room-Halt;
        if(Clearance<0.&&Closing>0.){
            const double Limit=FMath::Sqrt(2.*Brake*FMath::Max(0.,Room));
            S.FoeV+=Inward*FMath::Min(Closing-Limit,2.*Brake*Dt);
        }
        // smoothstep's steepest chart gradient is 1.5*105.7/78. Account
        // for that loss of keel room and for the spring's downward stroke.
        const double MaxDepth=FMath::Max(0.,DiveDepth*1.08+2.034*FMath::Min(0.,Clearance));
        Desired=FMath::Max(Desired,float(-MaxDepth));
    }
    if(S.Move==ELeviathan::Sunk){
        // A listing wreck comes to rest on a shelf. Let the spring absorb
        // the approach before the final rigid contact corrects the roll.
        const double RatioToRest=S.MoveTime/FMath::Max(.01f,S.MoveSpan);
        const double Wash=FMath::SmoothStep(0.,.25,RatioToRest)*(1.-FMath::SmoothStep(.83,1.325,RatioToRest));
        const double Room=Carapace::KeelRoom(Animal,24.);
        // As the animal turns, a passing claw can reach the bed before
        // the torso. The last wash supplies clearance through the roll,
        // then drains away, leaving a small compliant contact tolerance.
        Desired=FMath::Max(Desired,float(Depth+.69*(.16+5.4*Wash-Room)));
    }
    if(!Hoist&&(S.Move==ELeviathan::Stalk||S.Move==ELeviathan::Rush)&&
        (FMath::Abs(S.Foe.Y)>68.||FMath::Abs(S.Foe.X+253.)<154.)){
        // A shallow ambush cannot tuck a loaded foot into the bank.
        // Feather the depth command using the actual limb clearance;
        // the same vertical spring still supplies the braking force.
        const double Room=Carapace::KeelRoom(Animal,12.);
        if(Room<12.)Desired=FMath::Max(Desired,float(Depth+.83*(.16-Room)));
    }
    const float K=Diving?5.34f:Launch?5.89f:4.39f;
    float V=(VerticalSpeed+(Desired-Depth)*Dt*K*K)/(1.f+1.65f*Dt*K+Dt*Dt*K*K);
    // Terminal speeds and buoyant braking prevent animation cuts from becoming impulses.
    const float Deep=FMath::SmoothStep(4.f,38.f,-Depth);
    const float Boost=1.f+(Ratio-1.f)*Deep;
    V=FMath::Clamp(V,-33.f*(Diving?Ratio:Boost),Launch?FMath::Clamp(11.8f-Depth*.91f,10.f,38.f*Boost):19.f);
    const float A=Hoist?63.f:Launch?49.f*Boost:Diving?43.f*Ratio:37.f;
    const float Old=VerticalSpeed;
    VerticalSpeed+=FMath::Clamp(V-VerticalSpeed,-A*Dt,A*Dt);
    if(Before<-.1f&&!Hoist){
        // Only the submerged, unrestrained stroke bears this load. Never
        // trim the ballistic branch or reverse the motion on the last tick.
        const double Sign=VerticalSpeed>=0.f?1.:-1.;
        const double Ballast=BeastWater.LiftKN/S.Beast().Mass;
        const double WaterBrake=FMath::Max(0.,-Sign*(BeastWater.DragKN.Z/S.Beast().Mass+Ballast))*.16;
        const double Lost=FMath::Min(FMath::Abs(double(VerticalSpeed)),Dt*WaterBrake/(1.+WaterBrake/4.8));
        VerticalSpeed-=float(Sign*Lost);
    }
    Depth+=(Old+VerticalSpeed)*.5f*Dt;
    if((Launch||Tumble>0.f)&&Before<3.4f&&Depth>=3.4f&&VerticalSpeed>0)InAir=true;
}
void FDynamics::SurfaceMotion(FSounding& S,float Dt)
{
    Animal.FollowPose(S,Dt);
    if(S.Move==ELeviathan::Breach&&!Animal.Surfaced&&Depth<-22.f&&!Animal.Covered){
        const FVector Edge=Animal.SurfacePoint;
        const double Sea=OceanState::Height(S,Edge,true);
        if(Edge.Z>=Sea&&VerticalSpeed>0.f){
            Animal.Surfaced=true;
            const FVector At(Edge.X,Edge.Y,Sea);
            S.Ripple(At,2.36f);
            S.Emit(EBeat::Splash,At,1.74f,FVector::UpVector,FVector::UpVector,ContactSurface::Water);
        }
    }
}
void FDynamics::Step(FSounding& S,float Dt,bool Follower,const FSwimmer* GrabStart)
{
    if(!Ready)Initialize(S);
    const FMachine Last=Machine;
    const FSwimmer Before=Animal;
    PilotCorrection=AnimalCorrection=BoatCorrection=FVector::ZeroVector;
    Motion.FootProjection=FVector::ZeroVector;
    ContactSteps=0;
    AdvanceDart(S,Dt);
    MachinePart=AnimalPart=-1;Slip=0.f;
    RememberArms();
    if(!Follower){
        BodyRate*=FMath::Exp(-Dt*3.5);
        VerticalMotion(S,Dt);
    }
    Haul=FMath::FInterpConstantTo(Haul,S.Linked||Line.Live?1.f:0.f,Dt,4.9f);
    // On a physical jam, stop driving a long rail into the obstacle.
    const float AimDemand=BoreHold>.01f?.17f:1.f;
    Trigger=FMath::FInterpConstantTo(Trigger,S.Left==2&&(S.Drawn||Fire||S.Coils>.73f)?AimDemand:0.f,Dt,3.17f);
    ContactMotion(S,Dt,Follower);
    FeetOnDeck(S,Dt);
    if(!Follower)SurfaceMotion(S,Dt);
    TrackBore(S,Dt);
    Machine.Solve(S,Dt);
    MechWater.Rig(S,Machine,Dt);
    MechWater.Edge(S,Last,Machine,Dt);
    MechWater.Resist(S.PilotV,S.Frame().Mass,Dt,true);
    if(!Follower){
        BeastWater.Beast(S,Animal,Dt);
        BeastWater.Resist(S.FoeV,S.Beast().Mass,Dt,false);
    }
    Grapnel(S,Dt,Before);
    FireControl(S,Dt,Before);
    // The escort receives a swimmer which has already advanced during
    // this tick. Sweep from the same instant as the previous hand pose.
    const bool PriorMatches=Follower&&GrabStart&&GrabStart->Variant==S.BeastId&&
        GrabStart->Bind==Animal.Bind&&GrabStart->Num==Animal.Num;
    if(S.Page==EWatch::Battle)HandleGrip(S,Dt,Last,PriorMatches?*GrabStart:Before);
    // Reset once on the physical return cut. Tactical replays deliberately
    // keep their caller's per-enemy hit mask when running Strike again.
    if(Machine.SlicePass==2&&Last.SlicePass==1&&!BladeBlocked)S.Cut=false;
    if(S.Page==EWatch::Battle)Strike(S,Dt,Last,Before);
    Ground::CatchBlade(S,Dt);
    if(!Follower&&S.Page==EWatch::Battle)EnemyContact(S,Dt,Last,Before);
    if(!Follower&&!S.TacticalSlice)Carapace::Constrain(S,Dt,nullptr,0,nullptr,0,&Before);
}
