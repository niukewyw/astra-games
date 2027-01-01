#include "TideRegion.h"

#if !UE_BUILD_SHIPPING
#include "Components/PointLightComponent.h"
#include "GameFramework/Actor.h"
#include "HAL/PlatformTime.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"

// Opt-in game-thread regression. Geometry and transforms are the actual
// registered components. Only the scenario clock and cue source are synthetic.
// No writes to the match, fleet, controller or replay stream.
void FTideRegion::RunProbe(FTideStage& Stage)
{
    if(ProbeDone)return;
    ProbeDone=true;
    if(!FParse::Param(FCommandLine::Get(),TEXT("RegionProbe")))return;
    const double Begin=FPlatformTime::Seconds();
    const int32 ReturnId=Active;
    int32 Checks=0,Faults=0,Surfaces=0;
    FHarbourFX& FX=*Stage.Feedback;
    auto Scenario=MakeUnique<FSounding>();
    FSounding& S=*Scenario;
    S.Page=EWatch::Battle;
    S.Formation=2;
    S.Physics.Ready=false; // isolate aggregate cue responses from character sweeps
    auto Verify=[&](bool Good,const TCHAR* Key){
        ++Checks;
        if(!Good){
            ++Faults;
            UE_LOG(LogTemp,Error,TEXT("REGION_CHECK FAIL id=%d case=%s t=%.3f"),Active,Key,S.Clock);
        }
        return Good;
    };
    auto Frame=[&](float Dt=1.f/60.f){
        S.Clock+=Dt;
        S.Elapsed+=Dt;
        Stage.PoseYard(S,Dt);
        S.Cues.Reset();
    };
    auto Choose=[&](int32 Id){
        Stage.SelectRegion(Id);
        S.Region=Id;
        S.Page=EWatch::Battle;
        Frame();
        return Verify(Active==Id && Banks[Id].Loaded,TEXT("selection"));
    };
    auto OnlyCurrent=[&](){
        for(int32 I=0;I<3;++I){
            const auto& Map=Banks[I];
            if(!Map.Loaded)continue;
            const bool Visible=Shown && I==Active;
            const auto& Nodes=(I==Active)?Stage.Jetty:Map.Roots;
            if(!Nodes.Num())return false;
            for(auto* Node:Nodes)if(!Node || bool(Node->bHiddenInGame)==Visible)return false;
            for(auto* Lamp:Map.Lights)if(!Lamp || Lamp->IsVisible()!=Visible)return false;
        }
        return true;
    };
    auto Contact=[&](UProceduralMeshComponent* Target,FVector Local,FVector HalfTrace,int32 Surface,const TCHAR* Kind){
        if(!Verify(Target!=nullptr,Kind))return false;
        const FTransform& T=Target->GetComponentTransform();
        const FVector Point=T.TransformPosition(100.*Local)*.01;
        const FVector Span=T.TransformVectorNoScale(HalfTrace);
        FVector At,Normal;
        const bool Found=RegionMotion::SweepSurface(Target,Point-Span,Point+Span,.008,At,&Normal);
        if(!Verify(Found,Kind))return false;
        const FVector Direction=Span.GetSafeNormal();
        const double RangeError=FVector::Distance(At,FMath::ClosestPointOnSegment(At,Point-Span,Point+Span));
        if(!Verify(!At.ContainsNaN() && Normal.IsNormalized() && (Normal|Direction)<=.0001 &&
                   RangeError<.009,TEXT("surface-normal-and-point")))return false;
        ++Surfaces;
        S.Emit(EBeat::Crash,At,1.16f,Normal,Direction,Surface);
        UE_LOG(LogTemp,Display,TEXT("REGION_CHECK sample id=%d kind=%s at=%.3f,%.3f,%.3f cos=%.4f missMm=%.3f"),
            Active,Kind,At.X,At.Y,At.Z,Normal|Direction,1000.*RangeError);
        return true;
    };
    auto Emission=[](UProceduralMeshComponent* Mesh){
        int32 Lit=0;
        if(Mesh)if(auto* Section=Mesh->GetProcMeshSection(0)){
            for(const auto& V:Section->ProcVertexBuffer)if(V.UV1.X>.01)++Lit;
        }
        return Lit;
    };
    auto Gallery=[&](){
        S.Page=EWatch::Hangar;
        Frame();
        Verify(!Shown && OnlyCurrent() && Stage.Boat.Frame && Stage.Boat.Frame->bHiddenInGame,TEXT("gallery-hidden"));
        S.Page=EWatch::Battle;
        Frame();
        Verify(Shown && OnlyCurrent() && Stage.Boat.Frame && !Stage.Boat.Frame->bHiddenInGame,TEXT("gallery-restore"));
    };
    UE_LOG(LogTemp,Display,TEXT("REGION_CHECK begin returning=%d"),ReturnId);
    Choose(0);
    const int32 OriginalParts=FX.Parts.Num(),OriginalRoots=Stage.Jetty.Num();
    const auto* Vessel=Stage.Boat.Frame;
    const auto* Port=Stage.Jetty.Num()?Stage.Jetty[0]:nullptr;
    Verify(OriginalParts==170 && Port && Vessel && Stage.Cranes.Num()==10 && Stage.Locks.Num()==2 &&
           Stage.Suspensions.Num()==10 && Stage.Mills.Num()==10 && OnlyCurrent(),TEXT("port-inventory"));
    UProceduralMeshComponent* Pulley=nullptr;
    UProceduralMeshComponent* FirstPost=nullptr;
    UProceduralMeshComponent* FirstGuard=nullptr;
    int32 LightVertices=0;
    bool Visuals=false;
    if(Choose(1)){
        Gallery();
        Visuals=FX.Enabled;
        const bool Complete=Verify(Drifts.Num()==9 && Floes.Num()==8 && FX.Parts.Num()==11 && Hoist &&
            Gates.Num()==2 && Stage.Cranes.IsEmpty() && Stage.Locks.IsEmpty() && Stage.Mills.IsEmpty() &&
            Stage.Suspensions.IsEmpty() && Runners.IsEmpty() && Scarps.IsEmpty(),TEXT("fjord-inventory"));
        if(Complete){
            Pulley=Hoist;
            auto& Lamp=FX.Parts[0];
            auto& Piece=Floes[0];
            FirstPost=Lamp.Shape;
            LightVertices=Emission(FirstPost);
            Verify(LightVertices>0 && Lamp.Light && Lamp.Light->Intensity>0.f,TEXT("intact-lamp"));
            FVector Out;
            Verify(!RegionMotion::SweepSurface(Hoist,Pin+FVector(19.,-33.,-61.),Pin+FVector(19.,33.,-61.),.24,Out),
                TEXT("miss-hook"));
            Verify(!RegionMotion::SweepSurface(Gates[0].Body,FVector(-253.,-130.,30.),FVector(-253.,-179.,30.),.01,Out),
                TEXT("gate-clearance"));
            S.Emit(EBeat::Crash,FVector(55.,0.,10.),1.3f,-FVector::RightVector,FVector::RightVector,ContactSurface::Shore);
            Frame();
            Verify(!Strikes && !Splits && !Lamp.Broken,TEXT("isolated-impact"));
            Contact(Pulley,FVector(0.,0.,-61.),FVector(20.,0.,0.),ContactSurface::Shore,TEXT("hoist"));
            Contact(Piece.L,FVector::ZeroVector,FVector(0.,0.,-12.),ContactSurface::Shore,TEXT("ice"));
            Contact(FirstPost,FVector(0.,-2.42,7.22),FVector(0.,5.,0.),ContactSurface::Shore,TEXT("lamp"));
            Contact(Gates[0].Body,FVector(0.,21.,10.),FVector(0.,-14.,0.),ContactSurface::Gate,TEXT("gate"));
            const int32 N=S.Cues.Num();
            for(int32 K=0;K<N;K++){const FCue Duplicate=S.Cues[K];S.Cues.Add(Duplicate);}
            Frame();
            const double GatePeak=Gates[0].Response.Size();
            Verify(Strikes==3 && Splits==1 && Piece.Cleaved && HoistHold>0. && Hanging.V.X>4. &&
                Gates[0].Response.Y<-.001 && Gates[1].Response.IsNearlyZero(),TEXT("fjord-unique-reactions"));
            Verify(Lamp.Broken && Lamp.Light && Lamp.Light->Intensity==0.f &&
                Emission(FirstPost)==0 && Lamp.Lamps.Num()==LightVertices,TEXT("extinguish"));
            // Swapping the real target ID must retain the already broken
            // lamp, disabled ice seam, transit fronts and particle state.
            const int32 Motes=FX.Grains.Num(),Waves=FX.Fronts.Num(),Broken=FX.Stats.Lost;
            const double ClockBefore=FX.Now;
            S.BeastId=1;
            Frame(0.f);
            Verify(ClockBefore==FX.Now && FX.Fronts.Num()==Waves && FX.Grains.Num()==Motes &&
                FX.Stats.Lost==Broken && Broken>0 && FX.Parts[0].Broken && Splits==1 &&
                Floes.Num()==8 && Floes[0].Cleaved,TEXT("lock-retains-fjord"));
            const FTransform Holding=Pulley->GetComponentTransform();
            const double Gap=Piece.Gap;
            S.Page=EWatch::Paused;
            Frame(0.f);
            Verify(Holding.Equals(Pulley->GetComponentTransform(),1.e-8) && Gap==Piece.Gap &&
                Gates[0].Response.Size()==GatePeak,TEXT("fjord-paused"));
            S.Page=EWatch::Battle;
            for(int32 K=0;K<160;++K)Frame();
            const double Spacing=.01*FVector::Distance(Piece.L->GetComponentLocation(),Piece.R->GetComponentLocation());
            const double Swing=FMath::RadiansToDegrees(FMath::Acos(FMath::Clamp(-Hanging.Axis.Z,-1.,1.)));
            Verify(Piece.Gap>.45*Piece.Radius && Spacing>2.*Piece.Half+.74*Piece.Radius &&
                Splits==1 && !Floes[1].Cleaved,TEXT("cleaved-world-gap"));
            Verify(Swing>1. && Swing<31. && Hanging.Tension>0. && Gates[0].Response.Size()<.001,TEXT("hang-and-settle"));
            Verify(Lamp.Bend.Size()>1. && Lamp.Sleeping,TEXT("post-settled"));
            UE_LOG(LogTemp,Display,TEXT("REGION_CHECK fjord split=%d spacing=%.3f swingDeg=%.3f tension=%.1f gateMm=%.3f lampRad=%.3f unlit=%d"),
                Splits,Spacing,Swing,Hanging.Tension,1000.*GatePeak,Lamp.Bend.Size(),LightVertices);
        }
    }
    if(Choose(2)){
        Gallery();
        const bool Complete=Verify(Runners.Num()==7 && Scarps.Num()==8 && Gates.Num()==2 && FX.Parts.Num()==5 &&
            !Hoist && Floes.IsEmpty() && Drifts.IsEmpty() && Stage.Cranes.IsEmpty() && Stage.Locks.IsEmpty() &&
            Stage.Suspensions.IsEmpty() && Stage.Mills.IsEmpty(),TEXT("caldera-inventory"));
        if(Complete){
            auto& Drive=Runners[0];
            auto& Rock=Scarps[0];
            FirstGuard=Drive.Guard;
            const double InitialSpeed=FMath::Abs(Drive.Speed);
            S.Emit(EBeat::Crash,Drive.Vent+FVector(15.,0.,0.),1.3f,-FVector::RightVector,FVector::RightVector,ContactSurface::Shore);
            Frame();
            Verify(Trips==0 && Drive.Wear==0.,TEXT("unstruck-valve"));
            Contact(Drive.Guard,FVector(0.,0.,5.),FVector(0.,9.,0.),ContactSurface::Shore,TEXT("guard"));
            Contact(Rock.Body,Rock.Mask-Rock.Root,FVector(0.,-20.,0.),ContactSurface::Shore,TEXT("scarp"));
            Contact(Gates[0].Body,FVector(0.,21.,10.),FVector(0.,-14.,0.),ContactSurface::Gate,TEXT("gate"));
            Frame();
            Verify(Trips==1 && Drive.Tripped && Drive.Release>5. && Falls==1 && Rock.Detached &&
                !Runners[1].Tripped && !Scarps[1].Detached && Gates[0].Response.Y<-.001,TEXT("caldera-unique-reactions"));
            const double ClockBefore=FX.Now;
            S.BeastId=2;
            Frame(0.f);
            Verify(ClockBefore==FX.Now && Trips==1 && Falls==1 && Runners.Num()==7 &&
                Scarps.Num()==8 && Runners[0].Tripped && Scarps[0].Detached,TEXT("lock-retains-caldera"));
            const double HeldFlow=Drive.Release;
            const FTransform Position=Rock.Body->GetComponentTransform();
            S.Page=EWatch::Paused;
            Frame(0.f);
            Verify(HeldFlow==Drive.Release && Position.Equals(Rock.Body->GetComponentTransform(),1.e-8),TEXT("caldera-paused"));
            S.Page=EWatch::Battle;
            for(int32 K=0;K<216;++K)Frame();
            const double Drop=Rock.Root.Z-.01*Rock.Body->GetComponentLocation().Z;
            Verify(Rock.Splashed && Drop>35. && Rock.Angle>1.5 && Falls==1,TEXT("scarp-submerged"));
            Verify(Drive.Deflection>1.09 && FMath::Abs(Drive.Speed)<InitialSpeed*.16 &&
                FMath::Abs(Runners[1].Speed)>.026 && Drive.Release>0.,TEXT("trip-coastdown"));
            const double Speed=FMath::Abs(Drive.Speed);
            for(int32 K=0;K<114;++K)Frame();
            Verify(Drive.Release<=0. && Drive.Tripped && FMath::Abs(Drive.Speed)<Speed,TEXT("pressure-exhausted"));
            UE_LOG(LogTemp,Display,TEXT("REGION_CHECK caldera trips=%d valveRad=%.3f rate0=%.4f rate36=%.4f fall=%d drop=%.3f wet=%d"),
                Trips,Drive.Deflection,InitialSpeed,Speed,Falls,Drop,int32(Rock.Splashed));
        }
    }
    const int32 Before=Stage.Host->GetComponents().Num();
    for(int32 K=0;K<2;++K){
        if(Choose(1)){
            Verify(OnlyCurrent() && Hoist==Pulley && Splits==0 && Floes.Num()==8 && !Floes[0].Cleaved &&
                FX.Parts.Num()==11 && FX.Parts[0].Shape==FirstPost && !FX.Parts[0].Broken &&
                FX.Parts[0].Light && FX.Parts[0].Light->Intensity>0.f && Emission(FirstPost)==LightVertices,
                TEXT("fjord-revisit"));
        }
        if(Choose(2)){
            Verify(OnlyCurrent() && Trips==0 && Falls==0 && Runners.Num()==7 && Runners[0].Guard==FirstGuard &&
                !Runners[0].Tripped && Scarps.Num()==8 && !Scarps[0].Detached,TEXT("caldera-revisit"));
        }
        if(Choose(0)){
            Verify(OnlyCurrent() && Stage.Jetty.Num()==OriginalRoots && Stage.Jetty.Num()>0 && Stage.Jetty[0]==Port &&
                FX.Parts.Num()==OriginalParts && Stage.Locks.Num()==2 && Stage.Cranes.Num()==10 &&
                Stage.Suspensions.Num()==10 && Vessel==Stage.Boat.Frame,TEXT("port-revisit"));
        }
    }
    Stage.SelectRegion(ReturnId);
    const int32 After=Stage.Host->GetComponents().Num();
    Verify(Before==After && ReturnId==Active && Vessel==Stage.Boat.Frame && OnlyCurrent(),TEXT("cache-stable"));
    Verify(Surfaces==7,TEXT("contact-count"));
    // The calling PoseYard now reinstates the real clock and boat transform.
    FX.LastClock=-1.;Fresh=true;Sample=-1.;LastDraw=-1.;
    UE_LOG(LogTemp,Display,TEXT("REGION_CHECK %s checks=%d errors=%d surfaces=%d components=%d/%d restored=%d fx=%d ms=%.1f"),
        Faults?TEXT("FAILED"):TEXT("PASS"),Checks,Faults,Surfaces,Before,After,Active,int32(Visuals),
        1000.*(FPlatformTime::Seconds()-Begin));
}
#endif
