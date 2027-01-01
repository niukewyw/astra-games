#include "HarbourFX.h"
#include "TideRegion.h"
#include "StormStreet.h"
#include "PortScale.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Components/PointLightComponent.h"

namespace QuayParts
{
    using namespace UndertowFX;
    constexpr int32 Fixtures=4,Loads=3,Pads=10,Count=1+Fixtures+Loads+Pads;
    constexpr double LampX[Fixtures]={-46.,0.,46.,89.41};
    constexpr double BollardFront=2.61;
    constexpr double CargoX(int32 I){return -71.+I*58.5;}
    constexpr double PadX(int32 I){return -87.81+18.4*I;}
    FName Id(int32 I){return I==0?FName(TEXT("Dock")):FName(*FString::Printf(TEXT("QuayFitting%02d"),I));}

    // The UTM exporter batches the entire pier. Select only complete islands of
    // its original mesh. Refuse changed cuts instead of opening a hole in a wall.
    int32 Region(FVector P)
    {
        if(P.Z>=11.028 && P.Y>-.98 && P.Y<2.95){
            for(int32 I=0;I<Fixtures;++I){
                const double DX=P.X-LampX[I];
                if(FMath::Abs(DX)<.9 && (P.Z>17.28 || DX*DX+FMath::Square(P.Y-BollardFront)<.22*.22))return I+1;
            }
        }
        if(FMath::Abs(P.Y-13.91)<2.30 && FMath::Abs(P.Z-12.59)<1.70){
            for(int32 I=0;I<Loads;++I)if(FMath::Abs(P.X-CargoX(I))<6.50)return 1+Fixtures+I;
        }
        if(P.Y<-.81 && P.Z>-2.7 && P.Z<9.92){
            for(int32 I=0;I<Pads;++I){
                const double DX=FMath::Abs(P.X-PadX(I));
                if(DX<1.43 && (DX>.63 || P.Y<-1.46))return 1+Fixtures+Loads+I;
            }
        }
        return 0;
    }
    FVector Pivot(int32 I)
    {
        if(!I)return FVector::ZeroVector;
        if(I<=Fixtures)return FVector(LampX[I-1],BollardFront,11.03);
        if(I<=Fixtures+Loads)return FVector(CargoX(I-1-Fixtures),13.91,12.59);
        return FVector(PadX(I-1-Fixtures-Loads),-.85,3.59);
    }
    bool Partition(const TArray<FHarbourPart>& Yard,TArray<FHarbourPart>& Pieces)
    {
        const FHarbourPart* Model=Yard.FindByPredicate([](const FHarbourPart& Part){return Part.ID==TEXT("Dock");});
        if(!Model)return false;
        const FProcMeshSection& Input=Model->Mesh;
        TArray<int32> Groups,Remap;
        Groups.Reserve(Input.ProcVertexBuffer.Num());
        Remap.Reserve(Input.ProcVertexBuffer.Num());
        Pieces.SetNum(Count);
        for(int32 I=0;I<Count;++I){
            Pieces[I].ID=Id(I);
            Pieces[I].Pivot=Pivot(I);
            Pieces[I].Parent=I?Pieces[0].ID:NAME_None;
        }
        for(const FProcMeshVertex& Source:Input.ProcVertexBuffer){
            const int32 I=Region(Source.Position*.01);
            auto& Mesh=Pieces[I].Mesh;
            FProcMeshVertex V=Source;
            V.Position-=Pieces[I].Pivot*100.;
            Mesh.SectionLocalBox+=V.Position;
            Groups.Add(I);
            Remap.Add(Mesh.ProcVertexBuffer.Add(V));
        }
        for(int32 K=0;K+2<Input.ProcIndexBuffer.Num();K+=3){
            const int32 A=Input.ProcIndexBuffer[K],B=Input.ProcIndexBuffer[K+1],C=Input.ProcIndexBuffer[K+2];
            const int32 I=Groups[A];
            if(I!=Groups[B] || I!=Groups[C])return false;
            auto& Indices=Pieces[I].Mesh.ProcIndexBuffer;
            Indices.Add(Remap[A]);Indices.Add(Remap[B]);Indices.Add(Remap[C]);
        }
        int32 Total=0;
        for(auto& P:Pieces){
            if(!P.Mesh.ProcIndexBuffer.Num())return false;
            Total+=P.Mesh.ProcIndexBuffer.Num();
        }
        if(Total!=Input.ProcIndexBuffer.Num())return false;
        UE_LOG(LogTemp,Display,TEXT("QUAY assembly triangles=%d base=%d poles=4 freight=3 buffers=10"),Total/3,Pieces[0].Mesh.ProcIndexBuffer.Num()/3);
        return true;
    }
    void Fit(FTideStage& Stage,const FBoneSet& Dock)
    {
        for(int32 I=1;I<Count;++I){
            UProceduralMeshComponent* Model=Dock.Get(Id(I));
            UPointLightComponent* Lamp=nullptr;
            if(I<=Fixtures){
                const FVector At=Dock.Point(TEXT("Dock"),FVector(LampX[I-1],.19,18.25));
                Lamp=Stage.Lamp(At,FLinearColor(1,.53f,.23f),393.f,23.f);
                if(Model)Lamp->AttachToComponent(Model,FAttachmentTransformRules::KeepWorldTransform);
                else Stage.Jetty.Add(Lamp);
            }
            if(Model){
                auto& Body=Stage.Feedback->Parts.AddDefaulted_GetRef();
                Body.Shape=Model;
                Body.Light=Lamp;
                Body.Rest=Model->GetComponentTransform();
                Body.Kind=I<=Fixtures?EQuay::Lantern:I<=Fixtures+Loads?EQuay::Freight:EQuay::Buffer;
            }
        }
    }
}

void FTideStage::BuildQuay()
{
    Feedback=MakeShared<FHarbourFX>();
    auto Props=Read(TEXT("yard"));
    Boat=Install(Props,"Ferry",Alloy());
    if(!Props.Num())return;
    // Ferry, Saloon and Passenger are indexed together in boat-local space.
    // Keep a handle on the actual display components for transform audits.
    const auto Fittings=Read(TEXT("portscale"));
    auto Dress=[&](FName Name,USceneComponent* Parent){
        if(!Parent || !Fittings.Num())return;
        auto Detail=Install(Fittings,Name,nullptr,false);
        Detail.Frame->AttachToComponent(Parent,FAttachmentTransformRules::KeepRelativeTransform);
    };
    if(Boat.Frame&&Fittings.Num()){
        Passenger=Install(Fittings,TEXT("Passenger"),nullptr,false);
        Passenger.Frame->AttachToComponent(Boat.Frame,FAttachmentTransformRules::KeepRelativeTransform);
    }
    if(Fittings.Num()){
        for(int32 I=0;I<2;++I){
            auto Shelf=Install(Fittings,I==0?FName(TEXT("IcePier")):FName(TEXT("ThermalPier")),nullptr,false);
            Shelf.Hide(true);Feedback->PortShelves[I]=Shelf.Frame;
        }
        UE_LOG(LogTemp,Display,TEXT("PORT_SCALE modules=%d passenger=1 aprons=10 nearTowers=%d rail=1.12m"),
            Fittings.Num(),int32(UE_ARRAY_COUNT(PortScale::NearShore)));
    }
    TArray<FHarbourPart> DockParts;
    const bool Split=QuayParts::Partition(Props,DockParts);
    if(!Split)UE_LOG(LogTemp,Warning,TEXT("QUAY assembly changed, retaining complete dock mesh"));
    // The seaward gap is deliberately left between individual landforms.
    {
        const auto Islands=Read(TEXT("coast"));
        auto Cape=[&](FName Id,FVector At,float Yaw,float Scale){
            FBoneSet Model=Install(Islands,Id,nullptr,false);
            Model.Place(At,FRotator(0,Yaw,0),Scale);
            Jetty.Add(Model.Frame);
        };
        Cape("Cape",{2314,1375,-8},-98,.79f);
        Cape("Kelp",{2340,-1410,-9},-83,.81f);
        Cape("Pasture",{3640,-390,-6},-91,.81f);
    }
    {
        const auto Town=Read(TEXT("city"));
        auto AddTown=[&](FName Id,double X,double Y,double Yaw,float Width,float Height,float Z=11.f){
            auto Asset=Install(Town,Id,nullptr,false);
            // Vary the skyline without changing any footprint or floating the lobby.
            if(Asset.Frame)Asset.Frame->SetWorldTransform(FTransform(FRotator(0,Yaw,0),
                FVector(X,Y,Z)*100.,FVector(Width,Width,Height)));
            Jetty.Add(Asset.Frame);
        };
        for(int Side:{-1,1}){
            for(int I=-2;I<=2;I++)AddTown("Block",I*348.,Side*649.,Side>0?0.:180.,1.f,1.f,0.f);
        }
        for(const auto& Place:StormStreet::Buildings){
            AddTown(FName(Place.Model),Place.X,Place.Y,Place.Yaw,Place.Width,Place.Height);
        }
        // Visible from the centre of the channel, three 21-storey references
        // sit on the old cargo apron. Rooftops are 69-74 m above the pavement.
        for(const auto& Office:PortScale::NearShore){
            AddTown(TEXT("Loft"),Office.X,Office.Y,Office.Yaw,Office.Width,Office.Height);
        }
        for(int I=-2;I<=2;++I){
            AddTown("Block",-810.,I*348.,90.,1.f,1.f,0.f);
            AddTown(I%2?"Inlet":"District",-688.,I*337.,-90.,.86f,.86f);
        }
        AddTown("Needle",-856.,-162.,-74.,1.15f,1.15f);
    }
    {
        // Fabricated return circuits and worker access. All steelwork stays landward
        // of |Y|=260 m. Load the full world-metre hierarchy including nonzero offsets.
        const auto Inland=Read(TEXT("stormworks"));
        if(Inland.Num()){
            auto Supplement=Install(Inland,NAME_None,nullptr,false);
            Jetty.Add(Supplement.Frame);
            for(const auto& Site:StormStreet::Lanterns){
                Jetty.Add(Lamp(FVector(Site.X,Site.Y,Site.Z),FLinearColor(1.f,.51f,.228f),
                    Site.Intensity,Site.Intensity<300.f?10.f:18.f,false));
            }
            UE_LOG(LogTemp,Display,TEXT("STORM_STREET parts=%d buildings=%d turbines=%d task_lights=%d"),
                Inland.Num(),int32(UE_ARRAY_COUNT(StormStreet::Buildings)),int32(UE_ARRAY_COUNT(StormStreet::Turbines)),
                int32(UE_ARRAY_COUNT(StormStreet::Lanterns)));
        }else UE_LOG(LogTemp,Warning,TEXT("STORM_STREET missing inland payload"));
    }
    auto Add=[&](FName What,FVector Pos,double Yaw,float Size=1.f,bool Shadow=true){
        auto Asset=Install(Props,What,nullptr,Shadow);
        Asset.Place(Pos,FRotator(0,Yaw,0),Size);
        Jetty.Add(Asset.Frame);
        return Asset;
    };
    for(int32 S:{-1,1})
    {
        for(int32 Index=-2;Index<=2;++Index){
            const float X=Index*184.f;
            FBoneSet Dock=Install(Split?DockParts:Props,TEXT("Dock"));
            Dock.Place(FVector(X,S*218.,0),FRotator(0,S==1?0:180,0));
            Jetty.Add(Dock.Frame);
            QuayParts::Fit(*this,Dock);
            Dress(TEXT("StormPier"),Dock.Frame);
            const float Size=Index==2?.79f:(Index==0?.97f:.89f);
            Cranes.Add(Add("Crane",FVector(X+17*S,S*247.,11),S==1?-56.+Index*9.:139.-Index*7.,Size));
            auto& Load=Suspensions.AddDefaulted_GetRef();
            Load.Span*=Size;
            Load.Mass*=Size*Size*Size;
            if(Index%2==0)Add("Tank",FVector(X-26,S*301.,10.75),S==1?0:180,1.13f);
        }
        Locks.Add(Add("Gate",FVector(-253,S*170.,0),S==1?0:180));
        Jetty.Add(Lamp(FVector(-247,S*144,62),FLinearColor(1,.6f,.28f),2214,47.f));
        Mills.Add(Add("Mill",{483.+S*7.,S*223.,0.},S==1?-134.:128.,.84f));
        for(const auto& Windmill:StormStreet::Turbines){
            if((Windmill.Y>0.)!=(S>0))continue;
            Mills.Add(Add("Mill",FVector(Windmill.X,Windmill.Y,0.),Windmill.Yaw,Windmill.Scale,false));
        }
    }
}
void FTideStage::PoseYard(const FSounding& S,float Step)
{
#if !UE_BUILD_SHIPPING
    if(District.IsValid() && !District->ProbeDone)District->RunProbe(*this);
#endif
    bool Board=S.Page==EWatch::Title || (S.Page==EWatch::Options && S.Back==EWatch::Title);
    float T=S.Clock;
    FVector Pos=Board?FVector(83,112,0):S.Boat;
    const auto& Hull=S.Physics;
    Pos.Z=Board?OceanState::Height(S,Pos,false)*.6:Hull.Heave;
    Boat.Place(Pos,FRotator(Board?-.18:Hull.Pitch,Board?194.f:Hull.HullYaw,Board?1.9:Hull.Roll));
    Boat.Hide(S.GalleryOpen());
    if(!Feedback.IsValid())Feedback=MakeShared<FHarbourFX>();
    Feedback->Prepare(*this,S,Step);
    if(District.IsValid())District->Start(*this,S,Step);
    else for(auto* Thing:Jetty)if(Thing->bHiddenInGame!=S.GalleryOpen())Thing->SetHiddenInGame(S.GalleryOpen(),true);
    int32 I=0;
    for(auto& Mill:Mills){++I;Mill.Pose("Blades",FRotator(0,0,FMath::Fmod(T*(11+I)+62.f*I,360.f)));}
    if(Step>0.f)for(auto& Lock:Locks)Lock.Pose("Scanner",FRotator(0,FMath::Fmod(T*22.,360.),0));
    Feedback->TickQuay(*this,S,Step);
    if(District.IsValid())District->Tick(*this,S,Step);
    for(int32 J=0;J<Cranes.Num();J++){
        auto& Load=Suspensions[J];
        auto& Crane=Cranes[J];
        const FVector Pin=Crane.Point("Hoist");
        const double Wind=OceanState::SeaWind(T);
        const double Gust=.91+.17*FMath::Sin(.47*T+Pin.X*.006)+.09*FMath::Cos(2.1*T-Pin.Y*.011);
        const FVector Blast=Feedback->CraneKicks.IsValidIndex(J)?Feedback->CraneKicks[J]:FVector::ZeroVector;
        Load.Swing(Step,FVector(-.53,.843,.02)*Wind*Gust,Blast);
        const auto Axis=Crane.Frame->GetComponentQuat().UnrotateVector(Load.Axis);
        Crane.Pose("Hoist",FQuat::FindBetweenNormals(FVector::DownVector,Axis).Rotator());
    }
}
