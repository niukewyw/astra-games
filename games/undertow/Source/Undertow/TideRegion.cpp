#include "TideRegion.h"
#include "Components/PointLightComponent.h"
#include "HAL/PlatformTime.h"

namespace RegionAssets
{
    FName Numbered(const TCHAR* Prefix,int32 I,const TCHAR* Tail=TEXT(""))
    {
        return FName(*FString::Printf(TEXT("%s%d%s"),Prefix,I,Tail));
    }
    void Exchange(FTideStage& Stage,FTideRegion::FBank& Bank)
    {
        Swap(Stage.Jetty,Bank.Roots);
        Swap(Stage.Cranes,Bank.Cranes);
        Swap(Stage.Suspensions,Bank.Suspensions);
        Swap(Stage.Mills,Bank.Mills);
        Swap(Stage.Locks,Bank.Locks);
        Swap(Stage.Feedback->Parts,Bank.Fittings);
    }
    void IndexLights(FTideRegion::FBank& Bank,const FTideStage& Stage)
    {
        for(USceneComponent* Root:Stage.Jetty){
            if(auto* L=Cast<UPointLightComponent>(Root))Bank.Lights.AddUnique(L);
        }
        for(const auto& Prop:Stage.Feedback->Parts)if(Prop.Light)Bank.Lights.AddUnique(Prop.Light);
    }
}

void FTideStage::SelectRegion(int32 Id)
{
    // BuildQuay supplies the original city and exactly one shared Ferry.
    if(!Feedback.IsValid())return;
    if(!District.IsValid()){
        District=MakeShared<FTideRegion>();
        District->Banks[0].Loaded=true;
        RegionAssets::IndexLights(District->Banks[0],*this);
    }
    District->Select(*this,FMath::Clamp(Id,0,2));
}

void FTideRegion::Visibility(FTideStage& Stage,bool Show)
{
    if(Shown==Show)return;
    Shown=Show;
    for(USceneComponent* Root:Stage.Jetty){
        if(Root)Root->SetHiddenInGame(!Show,true);
    }
    // Local lamp switches remain intact. A failed bulb still has zero
    // intensity when its parent hierarchy becomes visible again.
    for(UPointLightComponent* Light:Banks[Active].Lights){
        if(Light)Light->SetVisibility(Show);
    }
}

bool FTideRegion::Build(FTideStage& Stage,int32 Id)
{
    using namespace RegionAssets;
    FBank& Map=Banks[Id];
    const bool Ice=Id==1;
    const double Begin=FPlatformTime::Seconds();
    int32 Faces=0,Clusters=0;
    auto ReadLayer=[&](const TCHAR* File,FName Expected,bool Shadow,FBoneSet& Set){
        const auto Source=Stage.Read(File);
        if(!Source.ContainsByPredicate([&](const FHarbourPart& P){return P.ID==Expected;}))return false;
        for(const auto& Part:Source)Faces+=Part.Mesh.ProcIndexBuffer.Num()/3;
        Clusters+=Source.Num();
        Set=Stage.Install(Source,NAME_None,nullptr,Shadow);
        Set.Hide(true);Map.Roots.Add(Set.Frame);
        return true;
    };
    if(!ReadLayer(Ice?TEXT("fjordcoast"):TEXT("calderacoast"),Ice?FName(TEXT("Glacier")):FName(TEXT("Volcano")),false,Map.Coast) ||
       !ReadLayer(Ice?TEXT("fjordworks"):TEXT("calderaworks"),Ice?FName(TEXT("IceHoist")):FName(TEXT("Transfer")),Ice,Map.Works) ||
       !ReadLayer(Ice?TEXT("fjordyard"):TEXT("calderayard"),Ice?FName(TEXT("Slip")):FName(TEXT("TideRotor0")),true,Map.Yard)){
        Map.Rejected=true;
        UE_LOG(LogTemp,Warning,TEXT("REGION rejected id=%d, previous map kept active"),Id);
        return false;
    }
    if(Stage.Feedback.IsValid() && Stage.Feedback->PortShelves[Id-1]){
        // Installed alongside the ship once, parked with the owning bank.
        Map.Roots.Add(Stage.Feedback->PortShelves[Id-1]);
    }
    auto Light=[&](FVector Point,FLinearColor Hue,float Strength,float Radius){
        UPointLightComponent* Fixture=Stage.Lamp(Point,Hue,Strength,Radius);
        Fixture->SetVisibility(false);
        Map.Lights.Add(Fixture);
        return Fixture;
    };
    auto Fixed=[&](FVector Point,FLinearColor Hue,float Strength,float Radius){
        auto* Fixture=Light(Point,Hue,Strength,Radius);
        Map.Roots.Add(Fixture);
        return Fixture;
    };
    const FLinearColor Amber(1.f,.49f,.16f),Day(.44f,.73f,1.f);
    // Hinge and optical arm are part of the same movable mesh. Keep the
    // illumination separate from the emissive polygon and reset both on restart.
    for(int32 I=0;I<12;++I){
        auto* Model=Map.Yard.Get(Numbered(TEXT("QuayPole"),I));
        if(!Model)continue;
        auto& Fitting=Map.Fittings.AddDefaulted_GetRef();
        Fitting.Shape=Model;
        Fitting.Rest=Model->GetComponentTransform();
        Fitting.Kind=UndertowFX::EQuay::Lantern;
        Fitting.Light=Light(Fitting.Rest.TransformPosition(FVector(0,-242.,693.))*.01,Amber,393.f,22.f);
        Fitting.Light->AttachToComponent(Model,FAttachmentTransformRules::KeepWorldTransform);
    }
    for(int32 S:{-1,1}){
        Fixed(FVector(-253.,S*145.,30.),Ice?Day:Amber,1430.f,42.f);
    }
    if(Ice){
        Fixed(FVector(96.,218.,71.),Amber,2640.f,46.f);
        Fixed(FVector(-338.,221.,67.),Amber,2170.f,36.f);
        Fixed(FVector(244.,229.,30.),Day,2220.f,53.f);
        Fixed(FVector(326.,-230.,28.),Day,2110.f,53.f);
        if(auto* Block=Map.Works.Get(TEXT("IceHoist"))){
            auto* Spot=Light(Map.Works.Point(TEXT("IceHoist"),FVector(-6.,0.,-50.)),Amber,972.f,29.f);
            Spot->AttachToComponent(Block,FAttachmentTransformRules::KeepWorldTransform);
        }
    }else{
        // Falloff is tied to the mouth. No directional or exposure settings
        // are touched here; those are controlled by the active climate rig.
        for(int32 I=0;I<7;++I){
            const double X=-49.+76.*I;
            Fixed(FVector(X-8.,208.,32.),I%2?FLinearColor(1.f,.51f,.17f):FLinearColor(1.f,.68f,.31f),2260.f,45.f);
        }
        Fixed(FVector(-78.,221.,62.),Day,1760.f,51.f);
        Map.Mouth=Fixed(FVector(1265.,-441.,488.),FLinearColor(1.f,.13f,.02f),221000.f,239.f);
        Map.Shore=Fixed(FVector(784.,-248.,48.),FLinearColor(1.f,.218f,.036f),41700.f,123.f);
        Map.Ash=Stage.Part(Map.Coast.Frame,Stage.Mist,false);
        Map.Ash->SetTranslucentSortPriority(-3);
        Map.Fire=Stage.Part(Map.Coast.Frame,Stage.Glow,false);
        Map.Fire->SetTranslucentSortPriority(-2);
    }
    Map.Loaded=true;
    UE_LOG(LogTemp,Display,TEXT("REGION build id=%d parts=%d triangles=%d posts=%d lights=%d ms=%.2f"),
        Id,Clusters,Faces,Map.Fittings.Num(),Map.Lights.Num(),(FPlatformTime::Seconds()-Begin)*1000.);
    return true;
}

void FTideRegion::Select(FTideStage& Stage,int32 Id)
{
    if(Id==Active || Banks[Id].Rejected)return;
    const bool Cached=Banks[Id].Loaded;
    if(!Cached && !Build(Stage,Id))return;
    // At all times there is exactly one owner of each contact list. Existing
    // meshes and their immutable vertex sections are reused on every revisit.
    const int32 Outgoing=Active;
    Visibility(Stage,false);
    Stage.Feedback->ResetQuay();
    RegionAssets::Exchange(Stage,Banks[Outgoing]);
    RegionAssets::Exchange(Stage,Banks[Id]);
    Active=Id;Fresh=true;Sample=-1.;LastDraw=-1.;
    Stage.Feedback->LastClock=-1.;
    Visibility(Stage,true);
    ++SwitchCount;
    UE_LOG(LogTemp,Display,TEXT("REGION selected old=%d id=%d cached=%d switches=%d roots=%d posts=%d portCranes=%d oldLocks=%d"),
        Outgoing,Id,int32(Cached),SwitchCount,Stage.Jetty.Num(),Stage.Feedback->Parts.Num(),Stage.Cranes.Num(),Stage.Locks.Num());
}

void FTideRegion::Start(FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace RegionAssets;
    Visibility(Stage,!S.GalleryOpen());
    // The visual clock resets together with the contact ledger after restart,
    // title, hangar and player-model transitions. Paused frames are read-only.
    if(!Active || !Shown)return;
    const double T=Stage.Feedback->Now;
    if(!Fresh && T>=Sample && (T>Dt+1.e-6 || T==Sample))return;
    Fresh=false;Sample=T;LastDraw=-1.;LastReport=0.;
    Strikes=Splits=Trips=Falls=0;
    Floes.Reset();Runners.Reset();Scarps.Reset();Gates.Reset();Drifts.Reset();DriftCentres.Reset();
    Hoist=nullptr;Impulse=FVector::ZeroVector;
    HoistHold=NextBoil=NextSpray=0.;
    Random.Reset();
    FBank& B=Banks[Active];
    auto AtRest=[](const FBoneSet& Set,FName Name){
        Set.Pose(Name,FRotator::ZeroRotator);
        return Set.Get(Name);
    };
    for(FName Key:{FName(TEXT("GateP")),FName(TEXT("GateS"))}){
        if(auto* Shape=AtRest(B.Yard,Key)){
            auto& Gate=Gates.AddDefaulted_GetRef();
            Gate.Body=Shape;
            Gate.Foot=Shape->GetComponentLocation()*.01;
        }
    }
    if(Active==1){
        Hoist=AtRest(B.Works,TEXT("IceHoist"));
        Pin=B.Works.Point(TEXT("IceHoist"));
        Hanging=FHookWeight();
        Hanging.Span=65.74;Hanging.Mass=18240.;
        for(int32 I=0;I<9;++I){
            if(auto* Mesh=AtRest(B.Coast,Numbered(TEXT("Floes"),I))){
                Drifts.Add(Mesh);
                DriftCentres.Add(Mesh->GetComponentLocation()*.01);
            }
        }
        for(int32 I=0;I<8;++I){
            auto* L=AtRest(B.Yard,Numbered(TEXT("Break"),I,TEXT("L")));
            auto* R=AtRest(B.Yard,Numbered(TEXT("Break"),I,TEXT("R")));
            if(!L || !R)continue;
            auto& Piece=Floes.AddDefaulted_GetRef();
            Piece.L=L;Piece.R=R;
            const FVector A=L->GetComponentLocation()*.01,Q=R->GetComponentLocation()*.01;
            Piece.Centre=(A+Q)*.5;Piece.Axis=(Q-A).GetSafeNormal();
            Piece.Half=.5*FVector::Distance(A,Q);
            Piece.Radius=Piece.Half/.44;
        }
    }else{
        for(int32 I=0;I<7;++I){
            auto* Rotor=AtRest(B.Yard,Numbered(TEXT("TideRotor"),I));
            if(!Rotor)continue;
            auto& Drive=Runners.AddDefaulted_GetRef();
            Drive.Body=Rotor;
            Drive.Axis=Rotor->GetComponentLocation()*.01;
            Drive.Speed=(.113+.012*FMath::Sin(1.731*I))*(I%2?-1.:1.);
            Drive.Guard=AtRest(B.Yard,Numbered(TEXT("BurstGuard"),I));
            Drive.Vent=Drive.Axis+FVector(-31.,-14.4,-3.1);
        }
        for(int32 I=0;I<8;++I){
            auto* Rock=AtRest(B.Yard,Numbered(TEXT("Scarp"),I));
            if(!Rock)continue;
            auto& Cap=Scarps.AddDefaulted_GetRef();
            Cap.Body=Rock;
            Cap.Root=Rock->GetComponentLocation()*.01;
            if(const auto* M=Rock->GetProcMeshSection(0)){
                Cap.Mask=Cap.Root+M->SectionLocalBox.GetCenter()*.01;
                Cap.Radius=.0083*M->SectionLocalBox.GetExtent().GetMax();
            }
        }
    }
    UE_LOG(LogTemp,Display,TEXT("REGION ready id=%d gates=%d rotors=%d floes=%d ice=%d rocks=%d hoist=%d"),
       Active,Gates.Num(),Runners.Num(),Drifts.Num(),Floes.Num(),Scarps.Num(),int32(Hoist!=nullptr));
}
