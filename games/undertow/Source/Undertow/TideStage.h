#pragma once
#include "CoreMinimal.h"
#include "ProceduralMeshComponent.h"
#include "Sounding.h"

class UMaterialInstanceDynamic;
class UPointLightComponent;
class UDirectionalLightComponent;
class UExponentialHeightFogComponent;
class ACameraActor;
class ATideMode;

struct FBoneSet
{
    TMap<FName,UProceduralMeshComponent*> Links;
    TMap<FName,FVector> Local;
    USceneComponent* Frame=nullptr;
    UMaterialInstanceDynamic* Surface=nullptr;
    UProceduralMeshComponent* Get(FName Name) const {return Links.FindRef(Name);}
    FVector BindAt(FName Name) const {return Local.FindRef(Name);}
    void Pose(FName Name,FRotator Angle,FVector Relative=FVector::ZeroVector) const;
    void Apply(FName Name,const FTransform& PoseInMetres) const;
    FVector Point(FName Name,FVector Offset=FVector::ZeroVector) const;
    void Place(FVector Location,FRotator Angles,float Scale=1) const;
    void Hide(bool Value) const;
};
struct FHarbourPart
{
    FName ID,Parent;
    FVector Pivot;
    FProcMeshSection Mesh;
};
struct FSeaProjection
{
    FVector At=FVector::ZeroVector;
    FRotator Angles=FRotator::ZeroRotator;
    float FOV=76;
};
struct FTideStage
{
    UWorld* World=nullptr;
    AActor* Host=nullptr;
    ACameraActor* Eye=nullptr;
    FBoneSet Rig, Ray, Boat, Passenger, Cabin;
    struct FTactical* Fleet=nullptr;
    UProceduralMeshComponent* Tows[2]{};
    FBoneSet Machines[3],Fauna[3],Wheelhouses[3];
    FBoneSet& BridgeModel(int32 Id);
    void Instruments(const FSounding& S);
    int32 Machine=-1,Quarry=-1;
    bool Preparation=false,ThreatView=false;
    UProceduralMeshComponent* Plinth=nullptr;
    TMap<UProceduralMeshComponent*,TArray<FVector>> Exhibit;
    TMap<UProceduralMeshComponent*,FVector4> SeatCache;
    UMaterialInstanceDynamic* Berth=nullptr;
    TSharedPtr<struct FTideRegion> District;
    void SelectRegion(int32 Id);
    FBoneSet& FrameModel(int32 Id);
    FBoneSet& BeastModel(int32 Id);
    void SelectModels(int32 FrameId,int32 BeastId);
    TArray<FBoneSet> Mills,Locks,Cranes;
    TArray<FHookWeight> Suspensions;
    int32 Survey=0;
    TSharedPtr<struct FReservoir> Pool;
    void PreparePool(FSounding& S);
    void TransferWater(FSounding& S);
    int32 SeaView=0;
    bool InspectHulls=false,HighContactView=false;
    bool ReviewEye=false;
    mutable TSharedPtr<struct FTideEyeSample> TestedEye;
    void AuditHulls(FSounding& S,FTactical& Group,int32 Sample) const;
    bool VolumeWater=true;
    TArray<UMaterialInstanceDynamic*> Alloys;
    TArray<USceneComponent*> Jetty;
    UMaterialInstanceDynamic *Pelagic=nullptr,*Dome=nullptr,*Sea=nullptr,*Windshield=nullptr;
    UMaterialInterface *Glow=nullptr,*Mist=nullptr,*Master=nullptr;
    UProceduralMeshComponent *Sky=nullptr,*Ocean=nullptr,*Wake=nullptr,*Spray=nullptr,*Sparks=nullptr,*Cable=nullptr,*FrontGlass=nullptr;
    UDirectionalLightComponent *Key=nullptr,*Rim=nullptr;
    UExponentialHeightFogComponent* Fog=nullptr;
    UPointLightComponent *Zap=nullptr,*WorkLamp=nullptr,*Gill=nullptr,*DashLight=nullptr,*Binacle=nullptr;
    FSeaProjection Lens;
    class USceneCaptureComponent2D* Reflection=nullptr;
    APlayerController* Controller=nullptr;
    TWeakObjectPtr<UPrimitiveComponent> InteriorMask;
    float BridgePitch=0.f;
    int32 LastQuality=-1;
    bool NoMirror=false;
    void BuildMirror(APlayerController* PC);
    void Refract(const FSounding& Play);
    FVector TacticalCenter=FVector::ZeroVector;
    float ChartExtent=0.f;
    bool OnLaunch=false;
    FVector LaunchEye=FVector::ZeroVector;
    TSharedPtr<struct FTideCameraRoute> CameraRoute;
    static FVector BridgeOffset(int32 Id);
    bool SafetyView(const FSounding& Play,FSeaProjection& View,float Step);
    FSeaProjection FollowLaunch(const FSounding& S,float Step);
    float Fan=0,Reel=0,Stride=0,Move=0,Look=0,Hand=0,Rise=0,Depth=0,Burst=0;
    float Time=0,Previous=0,Speed=0,Focus=0,LineOut=0,Strafe=0,Sway=0;
    bool Live=false,InCab=false,Showcase=false;
    int32 LastStep=-1;
    void Setup(UWorld* InWorld,APlayerController* PC);
    void Refresh(FSounding& Play,float Step);
    USceneComponent* Frame(USceneComponent* Parent=nullptr);
    UProceduralMeshComponent* Part(USceneComponent* Parent,UMaterialInterface* Mat,bool Shadow=false);
    UMaterialInstanceDynamic* Alloy();
    TArray<FHarbourPart> Read(const TCHAR* File);
    FBoneSet Install(const TArray<FHarbourPart>& Parts, FName Select=NAME_None,UMaterialInstanceDynamic* Finish=nullptr,bool Cast=true);
    void BuildSea();
    void BuildQuay();
    void BuildLighting();
    UPointLightComponent* Lamp(FVector Pos,FLinearColor Color,float Cd,float Reach,bool Shadow=false);
    void PoseRig(const FSounding& Play,float Step);
    void PoseLeft(const FSounding& Play);
    void PoseBeast(const FSounding& Play,float Step);
    void PoseYard(const FSounding& Play,float Step);
    void PositionEye(const FSounding& Play,float Step);
    void Hawsers(const FSounding& Play);
    void Effects(const FSounding& Play,float Step);
    TSharedPtr<struct FHarbourFX> Feedback;
};
