#include "TideStage.h"
#include "HAL/IConsoleManager.h"
#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Components/DirectionalLightComponent.h"
#include "Components/PointLightComponent.h"
#include "Components/ExponentialHeightFogComponent.h"
#include "Engine/World.h"
#include "Engine/DirectionalLight.h"
#include "Engine/ExponentialHeightFog.h"
#include "GameFramework/PlayerController.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Materials/MaterialInterface.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "HAL/PlatformTime.h"
#if WITH_EDITOR
#include "AssetCompilingManager.h"
#endif

namespace SeaBuilder
{
    struct FDiskPoint
    {
        float XYZ[3],N[3];
        uint8 RGBA[4];
        float Metal,Rough,Emit,Family,Edge;
        void Unpack(FProcMeshVertex& To) const
        {
            To.Position=FVector(XYZ[0],XYZ[1],XYZ[2])*100.;
            To.Normal=FVector(N[0],N[1],N[2]).GetSafeNormal(1.e-9,FVector::UpVector);
            FVector Along=FMath::Abs(N[2])>.92?FVector::RightVector:FVector::UpVector;
            To.Tangent=FProcMeshTangent((Along^To.Normal).GetSafeNormal(),false);
            To.Color=FColor(RGBA[0],RGBA[1],RGBA[2],RGBA[3]);
            To.UV0=FVector2D(Metal,Rough);
            To.UV1=FVector2D(Emit,Family);
            To.UV2=FVector2D(XYZ[0],XYZ[1]);
            To.UV3=FVector2D(XYZ[2],Edge);
        }
    };
    struct FDiskPiece
    {
        ANSICHAR Name[24],Parent[24];
        float Pivot[3];uint32 Points,Indices;
    };
    static_assert(sizeof(FDiskPoint)==48 && sizeof(FDiskPiece)==68);
    UMaterialInterface* Material(const TCHAR* Name)
    {
        FString Path=FString::Printf(TEXT("/Game/Surface/%s.%s"),Name,Name);
        UMaterialInterface* Result=LoadObject<UMaterialInterface>(nullptr,*Path);
        if(!Result) UE_LOG(LogTemp,Error,TEXT("TIDE missing surface %s"),*Path);
        return Result;
    }
    void Grid(FProcMeshSection& Section,int32 NX,int32 NY,TFunctionRef<FVector(int32,int32)> Position,bool WorldUV)
    {
        Section.ProcVertexBuffer.Reserve((NX+1)*(NY+1));
        Section.ProcIndexBuffer.Reserve(NX*NY*6);
        for(int32 J=0;J<=NY;++J) for(int32 I=0;I<=NX;++I)
        {
            FVector P=Position(I,J);
            FProcMeshVertex V;
            V.Position=P*100.;
            V.Normal=FVector::UpVector;
            V.UV0=WorldUV ? FVector2D(P.X,P.Y) : FVector2D(double(I)/NX,double(J)/NY);
            Section.SectionLocalBox+=V.Position;
            const uint32 Off=Section.ProcVertexBuffer.Add(V);
            if(I && J){
                uint32 D=Off-NX-2,C=Off-1,B=Off-NX-1;
                Section.ProcIndexBuffer.Append({D,C,Off,D,Off,B});
            }
        }
        Section.SectionLocalBox=Section.SectionLocalBox.ExpandBy(1500.);
    }
}
void FBoneSet::Pose(FName Name,FRotator Angle,FVector Relative) const
{
    auto* C=Get(Name);
    if(!C)return;
    const FVector Position=(Local.FindRef(Name)+Relative)*100.;
    C->SetRelativeLocationAndRotation(Position,Angle);
    // A winch turns past vertical with every revolution. The automatic
    // quaternion-to-rotator conversion can snap near +/-90 degrees even
    // for a single-axis drum. Restore the supplied local angle, without
    // rotating the rendered child away from the physical spindle.
    if(!C->GetRelativeTransform().GetRotation().Equals(Angle.Quaternion(),1.e-6)){
        C->SetRelativeRotationExact(Angle);
        C->UpdateComponentToWorld();
    }
}
FVector FBoneSet::Point(FName Name,FVector Offset) const
{
    auto* Component=Get(Name);
    if(Component) return Component->GetComponentTransform().TransformPosition(Offset*100.)*.01;
    return Frame?Frame->GetComponentLocation()*.01:FVector::ZeroVector;
}
void FBoneSet::Apply(FName Name,const FTransform& PoseInMetres) const
{
    if(auto* C=Get(Name))C->SetWorldLocationAndRotation(PoseInMetres.GetLocation()*100.,PoseInMetres.GetRotation());
}
void FBoneSet::Place(FVector Location,FRotator Angles,float Scale) const
{
    if(Frame) Frame->SetWorldTransform(FTransform(Angles,Location*100.,FVector(Scale)));
}
void FBoneSet::Hide(bool Value) const
{
    if(Frame && Frame->bHiddenInGame!=Value) Frame->SetHiddenInGame(Value,true);
}
USceneComponent* FTideStage::Frame(USceneComponent* Parent)
{
    USceneComponent* Node=NewObject<USceneComponent>(Host);
    Node->SetMobility(EComponentMobility::Movable);
    if(USceneComponent* Base=Parent ? Parent : Host->GetRootComponent())Node->SetupAttachment(Base);
    else Host->SetRootComponent(Node);
    Host->AddInstanceComponent(Node);
    Node->RegisterComponent();
    return Node;
}
UProceduralMeshComponent* FTideStage::Part(USceneComponent* Parent,UMaterialInterface* Mat,bool Shadow)
{
    auto* Mesh=NewObject<UProceduralMeshComponent>(Host);
    Mesh->SetMobility(EComponentMobility::Movable);
    Mesh->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Mesh->SetGenerateOverlapEvents(false);
    Mesh->SetCanEverAffectNavigation(false);
    Mesh->bUseAsyncCooking=false;
    Mesh->SetCastShadow(Shadow);
    Mesh->SetupAttachment(Parent?Parent:Host->GetRootComponent());
    Host->AddInstanceComponent(Mesh);
    Mesh->SetMaterial(0,Mat);
    Mesh->RegisterComponent();
    return Mesh;
}
UMaterialInstanceDynamic* FTideStage::Alloy()
{
    auto* Instance=UMaterialInstanceDynamic::Create(Master,Host);
    Alloys.Add(Instance);
    return Instance;
}
TArray<FHarbourPart> FTideStage::Read(const TCHAR* File)
{
    const FString Path=FPaths::ProjectContentDir()/TEXT("Payload")/(FString(File)+TEXT(".utm"));
    TArray<uint8> Bytes;
    TArray<FHarbourPart> Goods;
    if(!FFileHelper::LoadFileToArray(Bytes,*Path)||Bytes.Num()<8||FMemory::Memcmp(Bytes.GetData(),"UTM3",4))
    {
        UE_LOG(LogTemp,Warning,TEXT("TIDE absent model %s"),*Path);
        return Goods;
    }
    uint32 Count=0;
    FMemory::Memcpy(&Count,Bytes.GetData()+4,4);
    if(Count>512)return Goods;
    int64 Offset=8;
    int32 Total=0;
    for(uint32 J=0;J<Count;++J)
    {
        SeaBuilder::FDiskPiece H;
        if (Offset+sizeof(H)>uint64(Bytes.Num())) return {};
        FMemory::Memcpy(&H,Bytes.GetData()+Offset,sizeof(H));
        Offset+=sizeof(H);
        if(H.Points>5000000||H.Indices>15000000||Offset+H.Points*48LL+H.Indices*4LL>Bytes.Num()||H.Name[23]||H.Parent[23])return {};
        FHarbourPart& PartInfo=Goods.AddDefaulted_GetRef();
        PartInfo.ID=FName(ANSI_TO_TCHAR(H.Name));
        PartInfo.Parent=FName(ANSI_TO_TCHAR(H.Parent));
        PartInfo.Pivot=FVector(H.Pivot[0],H.Pivot[1],H.Pivot[2]);
        auto& Section=PartInfo.Mesh;
        Section.ProcVertexBuffer.SetNum(H.Points);
        for(uint32 I=0;I<H.Points;++I)
        {
            SeaBuilder::FDiskPoint P;
            FMemory::Memcpy(&P,Bytes.GetData()+Offset,sizeof(P));Offset+=sizeof(P);
            auto& Vertex=Section.ProcVertexBuffer[I];
            P.Unpack(Vertex);
            Section.SectionLocalBox+=Vertex.Position;
        }
        Section.ProcIndexBuffer.SetNumUninitialized(H.Indices);
        FMemory::Memcpy(Section.ProcIndexBuffer.GetData(),Bytes.GetData()+Offset,4*H.Indices);
        Offset+=4LL*H.Indices;
        for(uint32 Index:Section.ProcIndexBuffer)if(Index>=H.Points)return {};
        Total+=H.Indices/3;
    }
    UE_LOG(LogTemp,Display,TEXT("TIDE %s, %d groups, %d triangles"),File,Goods.Num(),Total);
    return Goods;
}
FBoneSet FTideStage::Install(const TArray<FHarbourPart>& Parts,FName Select,UMaterialInstanceDynamic* Finish,bool Cast)
{
    FBoneSet Model;
    Model.Surface=Finish?Finish:Pelagic;
    Model.Frame=Frame();
    TMap<FName,FVector> Pivots;
    for(auto& Entry:Parts)
    {
        if(!Select.IsNone() && Entry.ID!=Select && !Pivots.Contains(Entry.Parent))continue;
        USceneComponent* Parent=Model.Get(Entry.Parent);
        FVector Offset=Entry.Pivot;
        if(Parent)Offset-=Pivots.FindRef(Entry.Parent);
        else if(!Select.IsNone())Offset=FVector::ZeroVector;
        Pivots.Add(Entry.ID,Entry.Pivot);
        auto* Node=Part(Parent ? Parent : Model.Frame,Model.Surface,Cast);
        Node->SetProcMeshSection(0,Entry.Mesh);
        Node->SetRelativeLocation(100.*Offset);
        Model.Links.Add(Entry.ID,Node);
        Model.Local.Add(Entry.ID,Offset);
    }
    return Model;
}
UPointLightComponent* FTideStage::Lamp(FVector Pos,FLinearColor Color,float Cd,float Reach,bool Shadow)
{
    auto* Light=NewObject<UPointLightComponent>(Host);
    Light->SetupAttachment(Host->GetRootComponent());
    Light->SetMobility(EComponentMobility::Movable);
    Light->SetIntensityUnits(ELightUnits::Candelas);
    Light->SetCastShadows(Shadow);
    Light->SetIntensity(Cd);
    Light->SetLightColor(Color);
    Light->SetAttenuationRadius(Reach*100);
    Light->SetSourceRadius(FMath::Min(135.f,Reach*3.f));
    Light->SetWorldLocation(Pos*100.);
    Host->AddInstanceComponent(Light);
    Light->RegisterComponent();
    return Light;
}
void FTideStage::BuildLighting()
{
    auto Sun=[&](FRotator Aim,float Lux,FLinearColor Hue,bool Shadows)
    {
        auto* Source=World->SpawnActor<ADirectionalLight>();
        auto* Light=CastChecked<UDirectionalLightComponent>(Source->GetLightComponent());
        Light->SetMobility(EComponentMobility::Movable);
        Light->SetIntensity(Lux);
        Light->SetLightColor(Hue);
        Light->SetCastShadows(Shadows);
        Light->SetDynamicShadowDistanceMovableLight(48000.f);
        Light->SetDynamicShadowCascades(4);
        Light->SetShadowBias(.34f);
        Light->SetShadowSlopeBias(.39f);
        Light->SetLightSourceAngle(2.8f);
        Light->SetWorldRotation(Aim);
        return Light;
    };
    Key=Sun(FRotator(-41,51,0),4.25f,FLinearColor(.76f,.86f,1),true);
    Rim=Sun(FRotator(-19,-155,0),3.5f,FLinearColor(1,.62f,.44f),false);
    auto* Haze=World->SpawnActor<AExponentialHeightFog>();
    Fog=Haze->GetComponent();
    Fog->SetMobility(EComponentMobility::Movable);
    Fog->SetFogDensity(.038f);
    Fog->SetFogHeightFalloff(.32f);
    Fog->SetFogInscatteringColor(FLinearColor(.053f,.092f,.149f));
    Fog->SetFogMaxOpacity(.825f);
    Fog->SetStartDistance(11400.f);
    Fog->SetFogCutoffDistance(680000.f);
    Fog->SetVolumetricFog(false);
    Zap=Lamp({},FLinearColor(1,.38f,.13f),0,79.f);
    WorkLamp=Lamp({},FLinearColor(.58f,.79f,1),1300,78.f);
    Gill=Lamp({},FLinearColor(1,.058f,.021f),0,49.f);
    DashLight=Lamp({},FLinearColor(.3f,.63f,1),0,34.f);
    Binacle=Lamp({},FLinearColor(1,.63f,.4f),0,3.4f);
}
void FTideStage::BuildSea()
{
    using namespace SeaBuilder;
    Sky=Part(nullptr,Dome);
    Sky->SetBoundsScale(1.1f);
    FProcMeshSection Cloud;
    Grid(Cloud,56,36,[](int32 I,int32 J){
        return FRotator(J*5.-90.,I*360./56.,0).Vector()*9200.;
    },false);
    Sky->SetProcMeshSection(0,Cloud);
    Ocean=Part(nullptr,Sea);
    FProcMeshSection Water;
    Grid(Water,800,480,[](int32 I,int32 J){
        auto Axis=[](int32 Index,int32 Fine)
        {
            double d=FMath::Abs(Index);
            if(d>Fine)d=Fine+(FMath::Pow(1.166,d-Fine)-1.)*10.2;
            return d*(Index<0?-1.:1.)*1.34;
        };
        return FVector(Axis(I-400,361)+65.,Axis(J-240,201),0.);
    },true);
    Ocean->SetProcMeshSection(0,Water);
    Ocean->SetBoundsScale(1.25f);
    FrontGlass=Part(nullptr,Windshield);
    FProcMeshSection Glass;
    Grid(Glass,12,8,[](int32 I,int32 J){return FVector(1.69,(I-6)*.35,(4-J)*.286);},false);
    FrontGlass->SetProcMeshSection(0,Glass);
    FrontGlass->SetTranslucentSortPriority(13);
    Sparks=Part(nullptr,Glow);
    Spray=Part(nullptr,Mist);
    Wake=Part(nullptr,Glow);
    Cable=Part(nullptr,Pelagic,true);
    Sparks->SetTranslucentSortPriority(4);
    Wake->SetTranslucentSortPriority(8);
}
void FTideStage::Setup(UWorld* InWorld,APlayerController* PC)
{
    using namespace SeaBuilder;
    World=InWorld;
    Host=World->SpawnActor<AActor>();
    Frame();
    Master=Material(TEXT("M_Alloy"));
    Pelagic=Alloy();
    Dome=UMaterialInstanceDynamic::Create(Material(TEXT("M_Sky")),Host);
    VolumeWater=!FParse::Param(FCommandLine::Get(),TEXT("SurfaceSea"));
    Sea=UMaterialInstanceDynamic::Create(Material(VolumeWater?TEXT("M_Tide"):TEXT("M_Water")),Host);
    UE_LOG(LogTemp,Display,TEXT("TIDE water volume=%d 12 bands"),int(VolumeWater));
    Windshield=UMaterialInstanceDynamic::Create(Material(TEXT("M_Glass")),Host);
    Glow=Material(TEXT("M_Sparks"));
    Mist=UMaterialInstanceDynamic::Create(Material(TEXT("M_Spray")),Host);
    BuildSea();
    BuildLighting();
    if(FParse::Param(FCommandLine::Get(),TEXT("NoKeyShade"))){
        Key->SetCastShadows(false);
        UE_LOG(LogTemp,Display,TEXT("TIDE key shadow test OFF"));
    }
    if(FParse::Param(FCommandLine::Get(),TEXT("NoSeaSpec"))){
        Key->SetSpecularScale(0.f);Rim->SetSpecularScale(0.f);
        UE_LOG(LogTemp,Display,TEXT("TIDE direct specular test OFF"));
    }
    if(FParse::Param(FCommandLine::Get(),TEXT("NoWaterSSR"))){
        if(auto* V=IConsoleManager::Get().FindConsoleVariable(TEXT("r.Water.SingleLayer.Reflection")))V->Set(0,ECVF_SetByCode);
        UE_LOG(LogTemp,Display,TEXT("TIDE SLW screen reflection test OFF"));
    }
    BuildMirror(PC);
    FProcMeshSection Ground;
    Grid(Ground,8,8,[](int32 I,int32 J){return FVector((I-4)*800.,(J-4)*800.,0.);},true);
    for(auto& V:Ground.ProcVertexBuffer){
        V.Color=FColor(58,56,56,255);
        V.UV2=V.UV0;
        V.UV0=FVector2D(.06,.59);
        V.UV1=FVector2D(0,31.);
        V.Tangent=FProcMeshTangent(1.,0.,0.);
    }
    Berth=UMaterialInstanceDynamic::Create(Material(TEXT("M_Berth")),Host);
    Plinth=Part(nullptr,Berth,false);
    Plinth->SetProcMeshSection(0,Ground);
    Plinth->SetVisibility(false);

    BuildQuay();
    if(auto* Windows=Boat.Get("Saloon")){
        Windows->SetMaterial(0,Material(TEXT("M_Porthole")));
        Windows->SetCastShadow(false);
    }
    Eye=World->SpawnActor<ACameraActor>();
    Eye->GetCameraComponent()->bConstrainAspectRatio=false;
    Eye->GetCameraComponent()->SetFieldOfView(76.f);
    auto& PP=Eye->GetCameraComponent()->PostProcessSettings;
    PP.bOverride_AutoExposureMethod=true;PP.AutoExposureMethod=AEM_Manual;
    PP.bOverride_AutoExposureApplyPhysicalCameraExposure=true;PP.AutoExposureApplyPhysicalCameraExposure=false;
    PP.bOverride_AutoExposureMinBrightness=true;PP.AutoExposureMinBrightness=1.f;
    PP.bOverride_AutoExposureMaxBrightness=true;PP.AutoExposureMaxBrightness=1.f;
    PP.bOverride_AutoExposureBias=true;PP.AutoExposureBias=0.f;
    PP.bOverride_BloomIntensity=true;PP.BloomIntensity=.53f;
    PP.bOverride_BloomThreshold=true;PP.BloomThreshold=.61f;
    PP.bOverride_VignetteIntensity=true;PP.VignetteIntensity=.38f;
    PP.bOverride_MotionBlurAmount=true;PP.MotionBlurAmount=0.f;
    PP.bOverride_AmbientOcclusionIntensity=true;PP.AmbientOcclusionIntensity=1.1f;
    PP.bOverride_AmbientOcclusionRadius=true;PP.AmbientOcclusionRadius=187.f;
    PP.bOverride_AmbientOcclusionRadiusInWS=true;PP.AmbientOcclusionRadiusInWS=true;
    PP.bOverride_ColorSaturation=true;PP.ColorSaturation=FVector4(1.,1.,1.,.96);
    PC->bAutoManageActiveCameraTarget=false;
    PC->SetViewTarget(Eye);
#if WITH_EDITOR
    FAssetCompilingManager::Get().FinishAllCompilation();
#endif
    Live=true;
}

FBoneSet& FTideStage::FrameModel(int32 Id)
{
    check(Id>=0&&Id<3);
    auto& Result=Machines[Id];
    if(!Result.Frame){
        auto Parts=Read(Id==0?TEXT("m01"):Id==1?TEXT("m02"):TEXT("m03"));
        Result=Install(Parts,NAME_None,Alloy());
        Result.Surface->SetVectorParameterValue("Shipyard",FLinearColor(1.f,float(Id),0.f,0.f));
        Result.Hide(true);
        if(!Result.Get("RotorP")||!Result.Get("RotorS")||!Result.Get("Press")||!Result.Get("Head"))
            UE_LOG(LogTemp,Error,TEXT("TIDE incomplete machine M0%d"),Id+1);
    }
    return Result;
}
FBoneSet& FTideStage::BeastModel(int32 Id)
{
    check(Id>=0&&Id<3);
    auto& Result=Fauna[Id];
    if(!Result.Frame){
        auto Parts=Read(Id==0?TEXT("k01"):Id==1?TEXT("k02"):TEXT("k03"));
        Result=Install(Parts,NAME_None,Alloy());
        Result.Hide(true);
        // Separate the organic finish from hull wear, including wingmen's targets.
        Result.Surface->SetVectorParameterValue("Shipyard",FLinearColor(0.f,0.f,1.f+float(Id),0.f));
        if(!Result.Get("Body"))UE_LOG(LogTemp,Error,TEXT("TIDE incomplete creature K0%d"),Id+1);
    }
    return Result;
}
void FTideStage::SelectModels(int32 FrameId,int32 BeastId)
{
    if(Machine!=FrameId){
        Rig.Hide(true);
        Machine=FrameId;
        Cabin.Hide(true);
        Cabin=BridgeModel(FrameId);
        Rig=FrameModel(FrameId);
        Rig.Hide(false);
        LastStep=-1;
        Speed=0;
    }
    if(Quarry!=BeastId){
        Ray.Hide(true);
        Quarry=BeastId;
        Ray=BeastModel(BeastId);
        Ray.Hide(false);
        Depth=0;
    }
}
