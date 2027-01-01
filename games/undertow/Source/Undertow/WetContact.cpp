#include "Sounding.h"

namespace ContactEnvelope
{
    constexpr double FerryRadius=44.;
    static bool NearStructure(const FSounding& S,const FVector& Root0,const FVector& End0,
        const FVector& Root1,const FVector& End1,double Padding)
    {
        const FVector Lo=Root0.ComponentMin(End0).ComponentMin(Root1.ComponentMin(End1));
        const FVector Hi=Root0.ComponentMax(End0).ComponentMax(Root1.ComponentMax(End1));
        if(FMath::Max(-Lo.Y,Hi.Y)+Padding>=Carapace::ShoreEdge)return true;
        if(S.Saved||S.Shell<=0.)return false;
        const FVector Vessel(S.Boat.X,S.Boat.Y,S.Physics.Heave);
        const FVector Closest=Vessel.ComponentMax(Lo).ComponentMin(Hi);
        return (Closest-Vessel).SizeSquared()<=FMath::Square(FerryRadius+Padding);
    }
}

bool FDynamics::Structures(const FSounding& S,const FVector& A,const FVector& B,double Radius,FBlow& Result)const
{
    const double Limit=Result.When;
    Carapace::SweepHarbour(S.Region,A,B,Radius,Result);
    if(Result.When<=0.||S.Saved||S.Shell<=0.)return Result.When<Limit;
    const FVector Vessel(S.Boat.X,S.Boat.Y,Heave);
    // Preserve the tilted bow and the real openings between railing bars.
    const FVector Gap=FMath::ClosestPointOnSegment(Vessel,A,B)-Vessel;
    if(Gap.SizeSquared()<FMath::Square(ContactEnvelope::FerryRadius+Radius)){
        const FTransform Pose(FRotator(Pitch,HullYaw,Roll),Vessel);
        Carapace::SweepFerry(S.Region,Pose,A,B,Radius,Result);
    }
    return Result.When<Limit;
}
void FDynamics::Deflect(FSounding& S,const FBlow& Hit,float Strength,int32 Weapon,int32 Tube)
{
    // All debris and local prop reactions are emitted by the presentation
    // layer from this single event. A friendly projectile does not score.
    ++WallHits;
    S.EmitImpact(EBeat::Crash,Hit,Strength,Weapon,Tube);
    if(Hit.Surface==ContactSurface::Ferry)PushHull(S,Hit.At,Hit.Direction*(Strength*.61));
    if(Hit.At.Z<2.)S.Ripple(Hit.At,.66f*Strength);
}

void FDynamics::Strike(FSounding& S,float Dt,const FMachine& Last,const FSwimmer& Before)
{
    auto Wet=[&](FVector A,FVector B,bool& Done,double Power,int32 Weapon=-1){
        if(Done||B.Z>A.Z||B.Z>5.)return;
        const double Start=A.Z-OceanState::Height(S,A),End=B.Z-OceanState::Height(S,B);
        if(Start>=0&&End<=0){
            const FVector Spot=FMath::Lerp(A,B,Start/FMath::Max(1.e-6,Start-End));
            S.Ripple(Spot,Power);S.Emit(EBeat::Splash,Spot,Power,FVector::UpVector,(B-A).GetSafeNormal(),ContactSurface::Water,Weapon);
            Done=true;WaterHits++;
        }
    };
    if(S.Sweep>.98f)Splashed=false;
    if(S.Recoil>.961f)HammerWet=false;
    if(S.Left==1&&S.Sweep>.09f&&S.Sweep<.95f){
        if(S.FrameId==1)Wet(Last.HammerFace,Machine.HammerFace,Splashed,1.12+S.Force*.45,1);
        if(S.FrameId==2)Wet(Last.CutMate,Machine.CutMate,Splashed,.72+S.Force*.26,1);
        Wet(Last.CutTip,Machine.CutTip,Splashed,.84+S.Force*.38,1);
        const int32 StrokePass=FTideMelee::Pass(S.FrameId,S.Sweep);
        if(!BladeBlocked&&StrokePass){
            FBlow Hit;
            // Cull on the full mechanism. The outer arc has the other
            // blade, its curved back and the 7.60 m terminal gap to clear.
            const double PadBlade=S.FrameId==0?3.46:S.FrameId==1?8.42:10.8;
            const bool Solid=ContactEnvelope::NearStructure(S,Last.CutRoot,Last.CutTip,Machine.CutRoot,Machine.CutTip,PadBlade);
            const uint64 Links=S.Cut||S.Underwater()?0:Carapace::Candidates(Before,Animal,
                Last.CutRoot,Last.CutTip,Machine.CutRoot,Machine.CutTip,PadBlade);
            if(S.FrameId!=0&&(Solid||Links)){
                FTideMelee::Trace(S,Last,Before,Solid,Links,Hit);
            }else if(Solid||Links){
                const auto& Frame=S.Frame();
                const double Span=Frame.LastBlade-12.;
                const int32 Rows=FMath::CeilToInt(Span/.71);
                const FVector Axis=FTideFrame::BladeAxis();
                const FVector OldAxis=Last.Elbow[0].TransformVectorNoScale(Axis);
                const FVector NewAxis=Machine.Elbow[0].TransformVectorNoScale(Axis);
                for(int32 I=0;I<=Rows&&Hit.When>0.;++I){
                    const double Fraction=double(I)/Rows;
                    double Spine,Width;
                    Frame.BladeSection(Fraction*Span,Spine,Width);
                    const FVector Camber(Spine-1.02*Fraction,0.,0.);
                    const FVector Start=FMath::Lerp(Last.CutRoot,Last.CutTip,Fraction)+Last.Elbow[0].TransformVectorNoScale(Camber);
                    const FVector Finish=FMath::Lerp(Machine.CutRoot,Machine.CutTip,Fraction)+Machine.Elbow[0].TransformVectorNoScale(Camber);
                    // Five overlapping tracks at the throat, three on the
                    // middle bevel, one where the two cutting edges converge.
                    const int32 Sides=Width>1.39?2:Width>.46?1:0;
                    const double Spacing=Sides?(Width-.46)/Sides:0.;
                    for(int32 Row=-Sides;Row<=Sides&&Hit.When>0.;++Row){
                        const double Radius=FMath::Abs(Row)==Sides?.46:.425+.15*Width;
                        const FVector A=Start+OldAxis*(Spacing*Row);
                        const FVector B=Finish+NewAxis*(Spacing*Row);
                        if(Solid)Structures(S,A,B,Radius,Hit);
                        if(Links)Carapace::Sweep(Before,Animal,A,B,Radius,Hit,Links);
                    }
                }
            }
                // A single stalled edge cannot earn the second hook hit.
                // Wait for a return across the target, measured at the
                // contacting steel, not at the end of the visual trail.
                if(S.FrameId==2&&StrokePass==2&&Hit.Hit()){
                    const auto Local=Machine.Elbow[0].InverseTransformPosition(Hit.At);
                    const FVector StrokeDelta=Hit.At-Last.Elbow[0].TransformPosition(Local);
                    const auto ReturnAxis=-S.Broadside();
                    if((StrokeDelta|ReturnAxis)<double(Dt)*2.4||(Hit.Direction|ReturnAxis)<.48)Hit=FBlow();
                }
                if(Hit.Obstacle()){
                S.Cut=true;BladeBlocked=true;BladeStop=S.Sweep;BladeResist=.22f;
                Deflect(S,Hit,.79f+S.Force*.4f,1);
                Motion.Rebound=.58f;
                S.Impulse+=Hit.Normal.GetSafeNormal2D()*(S.Fastened?.48:2.87);
                Seat.Rate.Y+=6.5;Carrier.Rate.Y+=15.;
            }else if(Hit.Hit()){
                S.Cut=true;
                SwordHits++;
                // Resolve momentum where the moving surface actually struck.
                // On a returning hook its velocity can oppose the tip's.
                const FVector Sample=Machine.Elbow[0].InverseTransformPosition(Hit.At);
                const FVector EdgeVelocity=(Hit.At-Last.Elbow[0].TransformPosition(Sample))/Dt;
                const double Transfer=FMath::Clamp(EdgeVelocity.Size()/105.,.42,1.36);
                const float Scale=FTideMelee::ImpactScale(S,Hit,StrokePass);
                const float Leverage=Scale/FTideMelee::DamageScale(S.FrameId,StrokePass);
                const double Force=Transfer*(7.+S.Force*11.)*Leverage;
                S.FoeV+=EdgeVelocity.GetSafeNormal2D()*Force;
                S.Impulse-=EdgeVelocity.GetSafeNormal2D()*Force*(S.Fastened?.08:.38);
                const bool Heavy=S.FrameId==1;
                BladeResist=Heavy?.222f*Leverage:S.FrameId==2?(StrokePass==1?.067f:.103f):.16f;
                if(Heavy){
                    const double Sink=FMath::Clamp(-EdgeVelocity.Z/112.,0.,1.22)*Leverage;
                    VerticalSpeed-=Sink*6.4;
                    Carrier.Rate.X+=Sink*22.;
                    Seat.Rate.Z-=Sink*11.;
                }
                const double Side=StrokePass==2?-.81:1.;
                Seat.Rate.Y+=Transfer*Side*8.;Carrier.Rate.Y+=Transfer*Side*17.;
                S.ContactDamage(false,S.Force,Hit,0,Scale);
            }
        }
        if(!S.Cut&&S.Sweep<.265f){S.Cut=true;S.Say(ESignal::Miss,.74f);}
    }
    if(S.Recoil>0&&S.PunchCycle()>.09f&&!S.Slammed){
        const FVector Pad=S.Frame().Pad;
        Wet(Last.Press(Pad),Machine.Press(Pad),HammerWet,.98+S.StoredCharge*.21);
        FBlow Hit;
        {
            // Four articulated finger pads span local X, with measured spans
            // and contact radii from each frame's closed KnuckleS and CurlS.
            const double Radius=S.FrameId==1?1.63:S.FrameId==2?.91:1.16;
            const double Half=S.FrameId==1?3.91:S.FrameId==2?1.88:2.46;
            const double Face=S.FrameId==1?-9.78:S.FrameId==2?-5.43:-6.49;
            const FVector A=Last.Press({0,0,Face+Radius}),B=Machine.Press({0,0,Face+Radius});
            const double Reach=Radius+FMath::Sqrt(Half*Half+Radius*Radius+.21*.21)+.001;
            const uint64 Links=S.Underwater()?0:Carapace::Candidates(Before,Animal,A,A,B,B,Reach);
            const bool Solid=ContactEnvelope::NearStructure(S,A,A,B,B,Reach);
            for(int J=0;(Solid||Links)&&J<4&&Hit.When>0.;J++){
                const double X=Half*(J/1.5-1.);
                for(double Y:{-1.,.0,1.}){
                    const FVector P(X,Y*Radius,Face+Radius+.21*Y*Y);
                    if(Solid)Structures(S,Last.Press(P),Machine.Press(P),Radius,Hit);
                    if(Links)Carapace::Sweep(Before,Animal,Last.Press(P),Machine.Press(P),Radius,Hit,Links);
                }
            }
        }
        if(!Hit.Hit()&&!Hit.Obstacle()&&!S.Underwater()&&S.PunchCycle()>=.21f&&S.PunchCycle()<=.575f)
            Carapace::PressContact(S,Last,Before,Dt,Hit);
        if(Hit.Obstacle()){
            S.Slammed=true;HammerResist=.18f;Motion.Rebound=.8f;
            Deflect(S,Hit,.92f+.47f*S.StoredCharge);
            S.Impulse+=Hit.Normal.GetSafeNormal2D()*(S.Fastened?.89:4.62);
            Seat.Rate.X+=8.5;Carrier.Rate.X+=23.;
        }else if(Hit.Hit()){
            S.Slammed=true;HammerHits++;HammerResist=.128f;
            Motion.Rebound=.74f;
            double Transfer=FMath::Clamp(FVector::Distance(Machine.Press(Pad),Last.Press(Pad))/(Dt*71.),.48,1.35);
            S.Impulse-=S.Forward()*(Transfer*(S.Fastened?.9:5.7));
            Seat.Rate.X+=Transfer*10.;Carrier.Rate.X+=Transfer*31.;
            S.ImpactAt(Hit);
        }else if(S.PunchCycle()>.579f){S.Slammed=true;S.Say(ESignal::Miss,.74f);}
    }
    if(S.Shock>0&&!PulseHit){
        double Distance=16.+146.*(1.-S.Shock/1.38);
        if(S.Range()<Distance+19. && !(S.Underwater()&&Depth<-22.f)){
            PulseHit=true;S.Impact(true);
        }
    }
}
namespace StrikeSurfaces
{
    static uint64 Active(const FSounding& S,const FSwimmer& Animal)
    {
        using Part=EAbyssPart;
        if(!Animal.Bind)return 0;
        const bool Bite=S.Move==ELeviathan::Bite,Swipe=S.Move==ELeviathan::Rake;
        if(!Bite&&!Swipe)return ~uint64(0);
        uint64 Mask=0;
        const int32 Lead=S.WakeMemory.Side(S.Pattern);
        for(int32 I=0;I<Animal.Num;I++){
            const auto Role=Animal.Bind->Role[I];
            const bool Jaw=Role==Part::Head||Role==Part::Maw;
            const bool Edge=Role==Part::Paw||Role==Part::Hook||Role==Part::Thumb||Role==Part::Wrist;
            // A stationary flank, decorative frill or trailing foot can push
            // the chassis aside. Only the committed arm or jaw can wound it.
            const bool Live=Bite?(Jaw||(S.BeastId==2&&Edge&&Animal.Bind->Side[I]>0)):
                Edge&&Animal.Bind->Side[I]==Lead;
            if(Live)Mask|=uint64(1)<<I;
        }
        return Mask;
    }
}

void FDynamics::EnemyContact(FSounding& S,float Dt,const FMachine& Last,const FSwimmer& Before)
{
    const bool Rush=S.Move==ELeviathan::Rush;
    const bool Bite=S.Move==ELeviathan::Bite;
    const bool Launch=S.Move==ELeviathan::Breach;
    const bool Rake=S.Move==ELeviathan::Rake;
    if(!Rush&&!Bite&&!Launch&&!Rake)return;
    const bool FullCommit=Rush||S.MoveRatio()>=(Bite?.833f:Launch?.78f:.796f);
    if(!Rush&&S.MoveRatio()<(Bite?.762f:Launch?.495f:.713f))return;
    // Once committed, a bite follows the captured lane. A glancing
    // brush against the cheek still blocks movement beyond the jaw width.
    const FVector Lane=FVector::UpVector^S.AttackVec;
    const double Miss=FMath::Abs((S.Pilot-S.Mark)|Lane);
    const bool Cleared=Bite&&Miss>FMath::Max(11.,double(S.Frame().Hip.Y)+7.);
    if(S.Health>0.f&&!S.ImpactDone&&!Cleared&&S.Range()<109.f){
        FBlow Hit;
        const uint64 Live=StrikeSurfaces::Active(S,Animal);
        if(!FullCommit||!S.Underwater())Carapace::Incoming(S,Before,Live,Hit);
        auto Probe=[&](const FTransform& A,const FTransform& B,FVector Offset,double Radius){
            if(!FullCommit||Hit.Hit())return;
            Carapace::Sweep(Before,Animal,A.TransformPosition(Offset),B.TransformPosition(Offset),Radius,Hit,Live,Bite);
        };
        Probe(Last.Spine,Machine.Spine,{0,0,0},5.62);
        Probe(Last.Chest,Machine.Chest,{1,0,9},11.5);
        for(int I=0;I<2 && Hit.When>0.;I++){
            Probe(Last.Femur[I],Machine.Femur[I],{2.,I?2.1:-2.1,-7},5.4);
            Probe(Last.Tibia[I],Machine.Tibia[I],{0,0,-3},5.6);
            Probe(Last.Tibia[I],Machine.Tibia[I],{-3.2,0,-9.8},4.6);
            Probe(Last.Ankle[I],Machine.Ankle[I],{4.,0.,2.16},4.8);
            Probe(Last.Shoulder[I],Machine.Shoulder[I],{0,0,0},7.3);
            Probe(Last.Elbow[I],Machine.Elbow[I],{1.,0.,-7.},5.1);
        }
        if(Hit.Hit()){
            S.ImpactDone=true;Contact=Hit.At;LastContact=Hit;
            LastContact.Direction=-Hit.Direction;
            if(S.Fastened&&S.Block>0)S.Strain=110.f;
            S.Receive((Bite?20.f:Launch?26.f:22.f)*(1.f+.09f*(S.Phase-1)));
            if(Rush&&S.Fastened&&S.Stun<=0)S.Strain=105;
            Seat.Rate+=FVector(-19.,Hit.Normal.Y*15.,-.4)*(S.Fastened?.42:1.);
            S.FoeV*=S.Fastened?.24:.52;
        }
    }
    if(Rush&&!S.HitBoat&&!S.Saved&&S.Shell>0.f&&S.Strain<100.f&&FVector::Dist2D(S.Foe,S.Boat)<138.f){
        const FTransform Vessel(FRotator(Pitch,HullYaw,Roll),FVector(S.Boat.X,S.Boat.Y,Heave));
        FBlow Touch;
        if(Carapace::FerryImpact(S.Region,Vessel,Animal,Touch)){
            const FVector Point=Vessel.InverseTransformPosition(Touch.At);
            const FVector BoatSpeed=Dt>0.?(Touch.At-PreviousHull.TransformPosition(Point))/Dt:ShipV;
            const FVector StepVelocity=Dt>0.?(Touch.At-Before.Link[Touch.Surface].TransformPosition(Touch.Local))/Dt:S.FoeV;
            const FVector Incoming=StepVelocity-BoatSpeed;
            Touch.Direction=Incoming.GetSafeNormal(1.e-8,S.FoeV.GetSafeNormal());
            if((Touch.Direction|Touch.Normal)>0.)Touch.Normal=-Touch.Normal;
            // The twin floats displace roughly 1,650 t at design draft.
            // A limb carries part of the animal's motion; a fast tip alone
            // must never impart the momentum of the entire body.
            const double ActiveMass=.13*S.Beast().Mass;
            const FVector Push=(S.FoeV-BoatSpeed+(StepVelocity-S.FoeV).GetClampedToMaxSize(24.)*.38)*
                (ActiveMass/(1650.+ActiveMass));
            PushHull(S,Touch.At,Push);
            LastContact=Touch;
            S.Receive(35.f,true);
            S.FoeV*=-.28;
            S.Pattern++;S.Attacks++;
            S.Attack(ELeviathan::Recover,1.54f);
        }
    }
}
