#include "HarbourFX.h"
#include "HarbourFleet.h"
#include "TideRegion.h"
#include "Components/PointLightComponent.h"

namespace HarbourKinetics
{
    using namespace UndertowFX;
    constexpr double G=9.80665,PostLength=7.42;
    FVector RestPoint(const FProp& Body)
    {
        return Body.Rest.GetLocation()*.01;
    }
    void Extinguish(FProp& Body,bool Off)
    {
        if(!Body.Light)return;
        Body.Light->SetIntensity(Off?0.f:393.f);
        const FProcMeshSection* Original=Body.Shape->GetProcMeshSection(0);
        if(!Original)return;
        FProcMeshSection Part=*Original;
        if(Off && !Body.Lamps.Num()){
            for(int32 I=0;I<Part.ProcVertexBuffer.Num();++I){
                const FProcMeshVertex& V=Part.ProcVertexBuffer[I];
                if(V.UV1.X>.01)Body.Lamps.Add(FLens{I,V.UV1.X,V.Color});
            }
        }
        for(const FLens& Bulb:Body.Lamps){
            FProcMeshVertex& V=Part.ProcVertexBuffer[Bulb.Vertex];
            V.UV1.X=Off?0.:Bulb.Emit;
            V.Color=Off?FColor(68,72,75):Bulb.Tint;
        }
        if(Body.Lamps.Num())Body.Shape->SetProcMeshSection(0,Part);
    }
    void Spring(FVector& Position,FVector& V,double K,double D,double Dt)
    {
        V=(V-Position*(K*K*Dt))/(1.+2.*D*K*Dt+K*K*Dt*Dt);
        Position+=V*Dt;
    }
    FVector Support(const FProp& Body)
    {
        if(Body.Kind==EQuay::Lantern)return Body.Shape->GetComponentTransform().TransformPosition(FVector(0,-242,722))*.01;
        if(Body.Kind==EQuay::Buffer)return Body.Shape->GetComponentTransform().TransformPosition(FVector(0,-139,0))*.01;
        return Body.Shape->GetComponentLocation()*.01;
    }
    double ImpactFactor(double Radius,double Distance)
    {
        return 1.-FMath::SmoothStep(.12,1.,Distance/Radius);
    }
    // Swept probe against the actual moving fitting, in its own frame.
    // Springs and hinges use local displacement. Never feed a visual impulse
    // back to the machine, whose hard contacts belong to FDynamics.
    bool SweepBody(const FProp& Body,FVector A,FVector B,double Radius,FVector& At)
    {
        const FTransform T=Body.Shape->GetComponentTransform();
        const FVector PA=T.InverseTransformPosition(A*100.)*.01;
        const FVector PB=T.InverseTransformPosition(B*100.)*.01;
        if(Body.Kind==EQuay::Lantern){
            FVector Q,P;
            FMath::SegmentDistToSegmentSafe(PA,PB,FVector::ZeroVector,FVector(0,0,7.34),Q,P);
            if(FVector::DistSquared(P,Q)>FMath::Square(Radius+.24)){
                P=FVector(0,-2.42,7.22);
                Q=FMath::ClosestPointOnSegment(P,PA,PB);
                if(FVector::DistSquared(P,Q)>FMath::Square(Radius+.87))return false;
            }
            At=T.TransformPosition(P*100.)*.01;
            return true;
        }
        const bool Buffer=Body.Kind==EQuay::Buffer;
        const FVector C=Buffer?FVector(0,-.87,.0):FVector::ZeroVector;
        const FVector Extent=(Buffer?FVector(1.37,.90,6.18):FVector(6.46,2.29,1.66))+FVector(Radius);
        const FVector D=PB-PA,P0=PA-C;
        double Enter=0.,Exit=1.;
        for(int32 K=0;K<3;++K){
            if(FMath::Abs(D[K])<1.e-8){
                if(FMath::Abs(P0[K])>Extent[K])return false;
                continue;
            }
            const double Lo=(-Extent[K]-P0[K])/D[K],Hi=(Extent[K]-P0[K])/D[K];
            Enter=FMath::Max(Enter,FMath::Min(Lo,Hi));
            Exit=FMath::Min(Exit,FMath::Max(Lo,Hi));
            if(Enter>Exit)return false;
        }
        const FVector Q=P0+D*Enter;
        const FVector Gap=Extent-FVector(Radius);
        At=T.TransformPosition((C+Q.BoundToBox(-Gap,Gap))*100.)*.01;
        return true;
    }
}

void FHarbourFX::ResetQuay()
{
    using namespace HarbourKinetics;
    for(auto& B:Parts){
        if(B.Broken)Extinguish(B,false);
        B.Offset=B.V=B.Bend=B.Spin=FVector::ZeroVector;
        B.Wear=B.Quiet=0;
        B.Broken=false;B.Sleeping=true;
        B.Shape->SetWorldTransform(B.Rest);
    }
    Fronts.Reset();
    YardProbe.Reset();
    for(auto& History:Tools){
        History.CableLive=false;
        for(auto& Round:History.Yard)Round.Live=false;
    }
    GateKick.Reset();
    GateSpin.Reset();
    CraneKicks.Reset();
    CraneWait.Reset();
}

void FHarbourFX::Disturb(const FVector& At,const FVector& Direction,double Strength,double Reach,bool Wet)
{
    if(Strength<=.02)return;
    if(Fronts.Num()>=48)Fronts.RemoveAtSwap(0,1,EAllowShrinking::No);
    UndertowFX::FPressure P;
    P.Source=At;P.Direction=Direction.GetSafeNormal2D();
    P.Arrived=-1.e-4;
    P.Speed=Wet?21.:337.;
    P.Range=Reach;
    P.Push=Strength;
    P.Wake=Wet;
    Fronts.Add(P);
}

void FHarbourFX::Impulse(UndertowFX::FProp& B,const FVector& Force,const FVector& Point,bool Impact)
{
    using namespace HarbourKinetics;
    if(Force.SizeSquared()<.0025)return;
    const FVector Local=B.Rest.GetRotation().UnrotateVector(Force);
    const FVector Arm=B.Rest.InverseTransformPosition(Point*100.)*.01-B.Offset;
    B.Sleeping=false;
    if(Impact){B.Quiet=.43;++Stats.Struck;}
    if(B.Kind==EQuay::Buffer){
        // The bolted inboard edge stays fixed. The outer face moves into
        // the rubber stack and has a much slower hysteretic return.
        const double Normal=FMath::Max(Local.Y,.11*Local.Size2D());
        B.V.Y=FMath::Min(13.,B.V.Y+Normal*.78);
        B.V.X=FMath::Clamp(B.V.X+Local.X*.15,-3.,3.);
        return;
    }
    if(B.Kind==EQuay::Freight){
        // Heavy loaded freight stays put under small acoustic impulses.
        const double Speed=Local.Size2D();
        if(Speed>.92){
            B.V+=Local.GetSafeNormal2D()*FMath::Min(7.6,(Speed-.92)*.68);
            B.V.Z+=FMath::Min(1.23,(Speed-.92)*.093);
            B.Spin.Z=FMath::Clamp(B.Spin.Z+(Arm^Local).Z*.011,-.45,.45);
            ++Stats.Sliding;
        }
        return;
    }
    if(B.Broken)return;
    const double Lever=FMath::Clamp(Arm.Z/PostLength,.18,1.);
    const FVector Kick=Local.GetSafeNormal2D()*(Local.Size()*Lever);
    B.Spin=(B.Spin+Kick*(1.33/PostLength)).GetClampedToMaxSize(2.72);
    B.Wear+=FMath::Square(FMath::Max(0.,Kick.Size()-.94))*(Impact?.084:.023);
    if(B.Wear<1. && B.Spin.Size()<1.96)return;
    const FVector Bulb=Support(B);
    B.Broken=true;++Stats.Lost;
    Extinguish(B,true);
    B.Spin=B.Spin.GetSafeNormal2D(1.e-6,FVector::RightVector)*FMath::Clamp(B.Spin.Size(),.58,2.02);
    Hit(Bulb,FVector::UpVector,Force,.61,EStock::Window);
    Hit(RestPoint(B)+FVector(0,0,.43),FVector::UpVector,Force,.32,EStock::Machinery);
}

void FHarbourFX::Interact(FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace HarbourKinetics;
    if(!S.Physics.Ready || !S.Playing() || Dt<1.e-7)return;
    const FHarbourActors Actors(Stage,S);
    constexpr int32 ProbeCount=YardCount;
    const bool New=YardProbe.Num()!=ProbeCount;
    if(New)YardProbe.SetNumZeroed(ProbeCount);
    auto Test=[&](FVector A,FVector B,double Radius,double Energy,bool Projectile){
        if(Stage.District.IsValid() && Stage.District->Active)Stage.District->Sweep(*this,S,A,B,Radius,Energy,Projectile);
        if(FMath::Max(FMath::Abs(A.Y),FMath::Abs(B.Y))<178. || FMath::Min(A.Z,B.Z)>72.)return;
        const FVector Direction=(B-A).GetSafeNormal();
        for(auto& Part:Parts){
            if(Part.Quiet>0 || Part.Broken)continue;
            if(FMath::Abs(RestPoint(Part).X-B.X)>25.+FMath::Abs(A.X-B.X))continue;
            FVector At;
            if(!SweepBody(Part,A,B,Radius,At))continue;
            const FVector Push=Direction*Energy;
            Impulse(Part,Push,At,true);
            Hit(At,-Direction,Direction,FMath::Clamp(Energy*.054,.2,1.26),Part.Kind==EQuay::Buffer?EStock::Rubber:EStock::Steel,Projectile);
        }
        for(int32 I=0;I<Stage.Cranes.Num();++I){
            if(CraneWait[I]>0)continue;
            const FHookWeight& H=Stage.Suspensions[I];
            const FVector Pin=Stage.Cranes[I].Point(TEXT("Hoist"));
            const FVector Foot=Pin+H.Axis*H.Span;
            FVector Q,P;
            FMath::SegmentDistToSegmentSafe(A,B,Pin+H.Axis*1.6,Foot+H.Axis*2.36,Q,P);
            const double Frac=FMath::Clamp(FVector::Distance(Pin,P)/H.Span,.09,1.);
            if(FVector::DistSquared(P,Q)>FMath::Square(Radius+(Frac>.85?1.24:.48)))continue;
            CraneKicks[I]+=Direction*FMath::Min(12.,Energy*Frac);
            Hit(P,-Direction,Direction,FMath::Min(.74,Energy*.049),EStock::Cable,Projectile);
            CraneWait[I]=.45f;
            ++Stats.Struck;
        }
    };
    auto Cast=[&](int32 I,FVector B,double Radius,bool Active=true){
        const FVector A=YardProbe[I];YardProbe[I]=B;
        if(!Active || New || A.ContainsNaN() || B.ContainsNaN())return;
        const double Speed=FVector::Distance(A,B)/Dt;
        if(Speed>5. && Speed<440.)Test(A,B,Radius,FMath::Clamp(Speed*.34,1.,23.),false);
    };
    for(const FSounding* Crew:Actors.Operators){
        if(!Crew || !Crew->Physics.Ready || Crew->Health<=0.f)continue;
        const auto& M=Crew->Physics.Machine;
        const int32 Start=Crew->FrameId*YardStride;
        auto& History=Tools[Crew->FrameId];
        Cast(Start,M.Knuckles,3.71);
        Cast(Start+1,M.Palm,3.06);
        const bool Cutting=Crew->Left==1 && Crew->Sweep>0 && !Crew->Switching();
        const bool Driving=Crew->FrameId==1;
        Cast(Start+2,Driving?M.HammerFace:M.CutTip,Driving?2.27:.58,Cutting);
        Cast(Start+7,M.CutMate,.52,Cutting && Crew->FrameId==2 && !M.CutMate.IsNearlyZero());
        Cast(Start+3,M.Ankle[0].GetLocation(),4.1);
        Cast(Start+4,M.Ankle[1].GetLocation(),4.1);
        Cast(Start+5,Crew->Physics.Line.Hook,.74,Crew->Physics.Line.Live && History.CableLive);
        Cast(Start+6,M.Chest.GetLocation(),9.34);
        for(int32 Tube=0;Tube<FMachine::Ports(Crew->FrameId);++Tube){
            const auto& Shot=Crew->Physics.Round(Tube);
            auto& Previous=History.Yard[Tube];
            bool Launch=false;
            for(const auto& Cue:S.Cues){
                if(Cue.Kind==EBeat::Discharge && Cue.Emitter==Crew->FrameId && Cue.Tube==Tube &&
                   FVector::DistSquared(Cue.At,Shot.Origin)<.04){
                    Launch=true;break;
                }
            }
            // A chamber on delayed ignition has no moving projectile to sweep.
            if(Shot.Delay<=0.f && (Launch || Previous.Live) && !Shot.Wet){
                const double Radius=Crew->FrameId==1?.842:Crew->FrameId==0?.205:0.;
                Test(Launch?Shot.Origin:Previous.At,Shot.At,Radius,Crew->FrameId==1?21.:14.,true);
            }
            Previous.At=Shot.At;
            Previous.Live=Shot.Flying && !Shot.Wet && Shot.Delay<=0.f;
        }
        History.CableLive=Crew->Physics.Line.Live;
    }
    for(const FSounding* Body:Actors.Creatures){
        if(!Body || FHarbourActors::Submerged(*Body))continue;
        const auto& Animal=Body->Physics.Animal;
        const int32 Start=YardAnimal+Body->BeastId*FAbyssBind::Capacity;
        for(int32 I=0;I<Animal.Num;++I)Cast(Start+I,Animal.Landmark[I],I?1.82:8.1);
    }
}

void FHarbourFX::TickQuay(FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace HarbourKinetics;
    CraneKicks.Reset(Stage.Cranes.Num());
    CraneKicks.AddZeroed(Stage.Cranes.Num());
    if(CraneWait.Num()!=Stage.Cranes.Num())CraneWait.SetNumZeroed(Stage.Cranes.Num());
    if(GateKick.Num()!=Stage.Locks.Num()){
        GateKick.SetNumZeroed(Stage.Locks.Num());
        GateSpin.SetNumZeroed(Stage.Locks.Num());
    }
    if(S.GalleryOpen() || Dt<=0.)return;
    for(auto& Wait:CraneWait)Wait=FMath::Max(0.f,Wait-float(Dt));
    for(auto& B:Parts)B.Quiet=FMath::Max(0.,B.Quiet-Dt);
    // The owner aggregates all companions here. Direct hits resolve before
    // swept limbs and the travelling pressure front, so the same collision
    // cannot pay out twice. Never infer an escort's strike from the lead rig.
    if(S.Playing())for(const FCue& Cue:S.Cues){
        if(Stage.District.IsValid() && Stage.District->Active)Stage.District->CueImpulse(*this,S,Cue);
        if(Cue.Kind!=EBeat::Crash || Cue.Surface!=ContactSurface::Shore || Cue.Size<=0.)continue;
        const FVector Dir=Cue.Direction.GetSafeNormal(1.e-7,-Cue.Normal.GetSafeNormal());
        if(Dir.IsNearlyZero() || Dir.ContainsNaN() || Cue.At.ContainsNaN())continue;
        for(auto& B:Parts){
            if(B.Broken || B.Quiet>0. || FVector::DistSquared(Cue.At,RestPoint(B))>11.*11.)continue;
            FVector Contact;
            if(!RegionMotion::SweepSurface(B.Shape,Cue.At-.12*Dir,Cue.At+.12*Dir,.31,Contact))continue;
            Impulse(B,Dir*FMath::Min(21.,19.*double(Cue.Size)),Contact,true);
        }
    }
    Interact(Stage,S,Dt);
    for(const auto& Cue:S.Cues){
        const double Q=Cue.Size;
        switch(Cue.Kind){
        case EBeat::Step:Disturb(Cue.At,Cue.Direction,1.4*Q,63.,true);break;
        case EBeat::Brace:Disturb(Cue.At,FVector::ZeroVector,2.1*Q,74.,true);break;
        case EBeat::Crash:
        case EBeat::Hurt:
        {
            const bool Wall=Cue.Surface==ContactSurface::Shore || Cue.Surface==ContactSurface::Gate;
            Disturb(Cue.At,Cue.Direction,(Wall?29.:5.7)*Q,Wall?94.:136.,false);
            if(Cue.At.Z<9.)Disturb(Cue.At,Cue.Direction,5.2*Q,83.,true);
            if(Cue.Surface==ContactSurface::Gate){
                for(int32 I=0;I<Stage.Locks.Num();++I){
                    if(FVector::Dist2D(Cue.At,Stage.Locks[I].Point(TEXT("Gate")))<62.){
                        GateSpin[I]=Cue.Direction.GetSafeNormal2D();
                        GateKick[I]=FMath::Min(1.4,Q+GateKick[I]);
                    }
                }
            }
            break;
        }
        case EBeat::Dive:
        case EBeat::Splash:Disturb(Cue.At,Cue.Direction,5.4*Q,118.,true);break;
        case EBeat::Ring:Disturb(Cue.At,FVector::ZeroVector,13.*Q,155.,true);break;
        case EBeat::Dying:Disturb(Cue.At,Cue.Direction,9.7*Q,159.,true);break;
        case EBeat::Pulse:Disturb(Cue.At,FVector::ZeroVector,19.*Q,165.,false);break;
        case EBeat::Discharge:
            Disturb(Cue.At,Cue.Direction,(Cue.Emitter==0?2.28:Cue.Emitter==1?5.12:6.3)*Q,142.,false);
            break;
        case EBeat::Implode:
            Disturb(Cue.At,Cue.Direction,8.8*Q,111.,false);
            if(Cue.At.Z<9.)Disturb(Cue.At,Cue.Direction,15.8*Q,154.,true);
            break;
        default:break;
        }
    }
    // A wave at the sea wall arrives much later than the muzzle report. Each
    // object receives a single impulse at the crossing of the expanding front.
    for(int32 I=Fronts.Num()-1;I>=0;--I){
        FPressure& P=Fronts[I];
        const double From=P.Arrived;
        P.Arrived=FMath::Min(P.Range,P.Arrived+Dt*P.Speed);
        if(Stage.District.IsValid() && Stage.District->Active)Stage.District->Wave(P,From);
        auto Arrive=[&](FVector At,FVector& Out){
            FVector Delta=At-P.Source;
            if(P.Wake)Delta.Z=0;
            const double R=Delta.Size();
            if(R<=From || R>P.Arrived)return false;
            const FVector Dir=Delta.GetSafeNormal(1.e-7,FVector::RightVector);
            const double Dot=P.Direction.IsNearlyZero()?1.:FMath::Clamp((P.Direction|Dir)*.57+.59,.23,1.);
            const double Decay=ImpactFactor(P.Range,R)/(1.+FMath::Square(R/(P.Wake?39.:21.)));
            Out=Dir*(P.Push*Dot*Decay);
            return true;
        };
        if(!P.Wake){
            for(int32 J=0;J<Stage.Cranes.Num();++J){
                const auto& H=Stage.Suspensions[J];
                const FVector Pin=Stage.Cranes[J].Point(TEXT("Hoist"));
                FVector Force;
                if(Arrive(Pin+H.Axis*H.Span,Force))CraneKicks[J]+=Force.GetClampedToMaxSize(9.);
            }
        }
        for(auto& B:Parts){
            const bool Buffer=B.Kind==EQuay::Buffer;
            if(P.Wake!=Buffer || B.Broken || B.Quiet>0.)continue;
            const FVector At=RestPoint(B)+FVector(0,0,B.Kind==EQuay::Lantern?5.62:0.);
            FVector Force;
            if(!Arrive(At,Force) || Force.SizeSquared()<.035)continue;
            Impulse(B,Force,At,false);
            if(Buffer && Force.SizeSquared()>1.48){
                const FVector Face=Support(B);
                const FVector N=B.Rest.GetRotation().RotateVector(-FVector::RightVector);
                Spout(S,Face,N,FMath::Clamp(.23+.105*Force.Size(),.3,1.15),1.37,1.96);
            }
        }
        if(P.Arrived>=P.Range)Fronts.RemoveAtSwap(I,1,EAllowShrinking::No);
    }
    const int32 Count=FMath::Clamp(FMath::CeilToInt32(Dt*90.),1,32);
    const double H=FMath::Min(Dt,.34)/Count;
    for(auto& B:Parts){
        if(B.Sleeping)continue;
        FTransform Pose=B.Rest;
        if(B.Kind==EQuay::Buffer){
            for(int32 K=0;K<Count;++K){
                Spring(B.Offset,B.V,16.,.51,H);
                B.Offset.Y=FMath::Clamp(B.Offset.Y,-.06,.64);
            }
            Pose.SetScale3D(FVector(1.+.042*B.Offset.Y,1.-B.Offset.Y,1.+.009*B.Offset.Y));
            Pose.AddToTranslation(B.Rest.GetRotation().RotateVector(FVector(100.*B.Offset.X,0,0)));
            if(B.V.SizeSquared()+B.Offset.SizeSquared()<1.e-5){B.Sleeping=true;Pose=B.Rest;}
        }else if(B.Kind==EQuay::Freight){
            for(int32 K=0;K<Count;++K){
                B.Offset+=B.V*H;
                B.V.Z-=G*H;
                if(B.Offset.Z<=0.){
                    if(B.V.Z<-.79){
                        const FVector Base=Support(B)+FVector(0,0,-1.49);
                        Hit(Base,FVector::UpVector,B.Rest.GetRotation().RotateVector(B.V),.22,EStock::Steel);
                    }
                    B.Offset.Z=0;B.V.Z=B.V.Z<-.38?-B.V.Z*.11:0.;
                    const double Speed=B.V.Size2D();
                    const double Factor=FMath::Max(0.,1.-G*.48*H/FMath::Max(.0001,Speed));
                    B.V.X*=Factor;B.V.Y*=Factor;
                    B.Spin.Z*=FMath::Exp(-H*3.34);
                }
                B.Bend.Z=FMath::Clamp(B.Bend.Z+B.Spin.Z*H,-.24,.24);
                for(int32 Axis=0;Axis<2;++Axis){
                    const double LimitHere=Axis==0?11.27:6.1;
                    if(FMath::Abs(B.Offset[Axis])<LimitHere)continue;
                    B.Offset[Axis]=FMath::Clamp(B.Offset[Axis],-LimitHere,LimitHere);
                    B.V[Axis]*=-.14;
                }
            }
            Pose.SetRotation(B.Rest.GetRotation()*FQuat(FVector::UpVector,B.Bend.Z));
            Pose.AddToTranslation(B.Rest.GetRotation().RotateVector(B.Offset*100.));
            B.Sleeping=B.V.SizeSquared()+B.Spin.SizeSquared()<.0001;
        }else{
            if(B.Broken){
                const FVector Direction=B.Spin.GetSafeNormal2D(1.e-7,B.Bend.GetSafeNormal2D(1.e-7,FVector::RightVector));
                FVector Fall=B.Bend.GetSafeNormal2D(1.e-7,Direction);
                if((B.Spin|Fall)<0. && B.Bend.Size()<.11)Fall=Direction;
                double Angle=B.Bend.Size();
                double Speed=B.Spin|Fall;
                // Lower of the shade and arm touches the deck first.
                const double Stop=FMath::Clamp(1.48+FMath::Atan2(2.42*Fall.Y,PostLength),1.12,1.51);
                for(int32 K=0;K<Count;++K){
                    Speed+=(1.5*G/PostLength*FMath::Sin(Angle)-.46*Speed)*H;
                    Angle+=Speed*H;
                    if(Angle>=Stop){
                        Angle=Stop;
                        if(Speed>.49){
                            FVector At=RestPoint(B)+B.Rest.GetRotation().RotateVector(Fall*7.25+FVector(0,-2.04,0));
                            At.Z=11.13;
                            Hit(At,FVector::UpVector,FVector::DownVector,.22,EStock::Steel);
                        }
                        Speed=-.13*Speed;
                        if(FMath::Abs(Speed)<.061){Speed=0;B.Sleeping=true;break;}
                    }
                }
                B.Spin=Fall*Speed;
                B.Bend=Fall*Angle;
            }else{
                for(int32 K=0;K<Count;++K)Spring(B.Bend,B.Spin,5.9,.126,H);
                if(B.Bend.SizeSquared()+B.Spin.SizeSquared()<.000003){
                    B.Bend=B.Spin=FVector::ZeroVector;B.Sleeping=true;
                }
            }
            const FVector Hinge=(FVector::UpVector^B.Bend).GetSafeNormal(1.e-8,FVector::ForwardVector);
            Pose.SetRotation(B.Rest.GetRotation()*FQuat(Hinge,B.Bend.Size()));
        }
        B.Shape->SetWorldTransform(Pose);
    }
    for(int32 I=0;I<Stage.Locks.Num();++I){
        const double Kick=GateKick[I];
        if(Kick<.001)continue;
        const double T=S.Clock;
        Stage.Locks[I].Pose(TEXT("Scanner"),FRotator(4.3*Kick*FMath::Sin(T*14.8),
            FMath::Fmod(T*22.,360.)+Kick*GateSpin[I].Y*7.4,2.6*Kick*FMath::Cos(T*13.2)));
        GateKick[I]*=FMath::Exp(-2.2*Dt);
    }
}
