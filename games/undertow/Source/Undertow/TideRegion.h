#pragma once

#include "HarbourFX.h"

// A bank owns references only. All generated components are registered instance
// components of FTideStage::Host. Parking exchanges the active simulation lists
// so an invisible prop can never take an impulse from a different map.
namespace RegionMotion
{
    bool SweepSurface(UProceduralMeshComponent* Mesh,FVector A,FVector B,double Radius,FVector& Point,FVector* OutNormal=nullptr);
}

struct FTideRegion
{
    struct FBank
    {
        FBoneSet Coast,Works,Yard;
        TArray<USceneComponent*> Roots;
        TArray<UPointLightComponent*> Lights;
        TArray<FBoneSet> Mills,Locks,Cranes;
        TArray<FHookWeight> Suspensions;
        TArray<UndertowFX::FProp> Fittings;
        UProceduralMeshComponent* Ash=nullptr;
        UProceduralMeshComponent* Fire=nullptr;
        UPointLightComponent* Mouth=nullptr;
        UPointLightComponent* Shore=nullptr;
        bool Loaded=false,Rejected=false;
    };
    struct FFloe
    {
        UProceduralMeshComponent* L=nullptr;
        UProceduralMeshComponent* R=nullptr;
        FVector Centre=FVector::ZeroVector;
        FVector Axis=FVector::ForwardVector;
        FVector Offset=FVector::ZeroVector;
        FVector Velocity=FVector::ZeroVector;
        double Half=0.,Radius=0.,Wear=0.,Gap=0.,Spin=0.,SpinRate=0.,Age=0.,Wait=0.,Lift=0.,LiftRate=0.;
        bool Cleaved=false;
    };
    struct FRunner
    {
        UProceduralMeshComponent* Body=nullptr;
        UProceduralMeshComponent* Guard=nullptr;
        FVector Axis=FVector::ZeroVector;
        FVector Vent=FVector::ZeroVector;
        double Phase=0.,Speed=0.,Wear=0.,Wait=0.,Deflection=0.,BendRate=0.,Release=0.,NextJet=0.;
        bool Tripped=false;
    };
    struct FScarp
    {
        UProceduralMeshComponent* Body=nullptr;
        FVector Root=FVector::ZeroVector;
        FVector Mask=FVector::ZeroVector;
        FVector Axis=FVector::RightVector;
        FVector Drift=FVector::ZeroVector;
        double Radius=0.,Wear=0.,Age=0.,Wait=0.,Angle=0.,Rate=0.;
        bool Detached=false,Splashed=false;
    };
    struct FLock
    {
        UProceduralMeshComponent* Body=nullptr;
        FVector Foot=FVector::ZeroVector;
        FVector Response=FVector::ZeroVector;
        FVector Rate=FVector::ZeroVector;
        double Hold=0.;
    };

    FBank Banks[3];
    int32 Active=0;
    TArray<FFloe> Floes;
    TArray<FRunner> Runners;
    TArray<FScarp> Scarps;
    TArray<FLock> Gates;
    TArray<UProceduralMeshComponent*> Drifts;
    TArray<FVector> DriftCentres;
    UProceduralMeshComponent* Hoist=nullptr;
    FHookWeight Hanging;
    FVector Pin=FVector::ZeroVector,Impulse=FVector::ZeroVector;
    FProcMeshSection AshVolume,Clinkers;
    FRandomStream Random{31423};
    int32 Strikes=0,Splits=0,Trips=0,Falls=0,SwitchCount=0;
    double HoistHold=0.,LastDraw=-1.,Sample=-1.,NextBoil=0.,NextSpray=0.,LastReport=0.;
    bool Shown=true,Fresh=true;
#if !UE_BUILD_SHIPPING
    bool ProbeDone=false;
    void RunProbe(FTideStage& Stage);
#endif

    void Select(FTideStage& Stage,int32 Id);
    bool Build(FTideStage& Stage,int32 Id);
    void Visibility(FTideStage& Stage,bool Show);
    void Start(FTideStage& Stage,const FSounding& S,double Dt);
    void CueImpulse(FHarbourFX& FX,const FSounding& S,const FCue& Cue);
    void Sweep(FHarbourFX& FX,const FSounding& S,FVector A,FVector B,double Radius,double Energy,bool Projectile,bool Reported=false);
    void Wave(const UndertowFX::FPressure& Front,double From);
    void Tick(FTideStage& Stage,const FSounding& S,double Dt);
    void Atmosphere(FTideStage& Stage,const FSounding& S,double Dt);
    void Crack(FHarbourFX& FX,const FSounding& S,FFloe& Floe,FVector Point,FVector V,double Energy,bool Projectile);
    void Trip(FHarbourFX& FX,FRunner& Rotor,FVector Point,FVector V,double Energy,bool Projectile,bool Reported);
    void Fracture(FHarbourFX& FX,FScarp& Rock,FVector Point,FVector V,double Energy,bool Projectile,bool Reported);
};
