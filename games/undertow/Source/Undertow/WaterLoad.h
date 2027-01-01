#pragma once
#include "CoreMinimal.h"

struct FSounding;
struct FMachine;
struct FSwimmer;

// Physics and presentation share world metres and seconds. Positive flux means
// increasing immersion, even when it is a crest moving over a stationary foot.
struct FWaterPatch
{
    FVector At=FVector::ZeroVector,Relative=FVector::ZeroVector;
    float Surface=0,Radius=0,Wet=0,Displaced=0,Flux=0;
    int32 Part=-1;
    FQuat PriorFrame=FQuat::Identity;
};

// One history per physical body. Mech indices: hull, pelvis, then P/S pairs
// for upper arm, forearm, palm, shin and foot. Beast indices are bind indices.
struct FWaterLoad
{
    static constexpr int32 Capacity=18;
    FWaterPatch Sample[Capacity];
    int32 Count=0,Shape=-1;
    FVector DragKN=FVector::ZeroVector,MomentKNm=FVector::ZeroVector;
    FVector Attitude=FVector::ZeroVector;
    double Displaced=0.,CapacityM3=0.,DissipatedKW=0.,LiftKN=0.;
    float ArmLoad[2]{},FootLoad[2]{};
    FVector EdgeDragKN=FVector::ZeroVector,EdgeTorqueKNm=FVector::ZeroVector;
    double EdgeKW=0.,EdgeWet=0.;
    float EdgeLoad=0.f;
    void Edge(const FSounding& S,const FMachine& Before,const FMachine& Body,double Dt);
    static double Fraction(double SurfaceMinusCentre,double Radius);
    void Rig(const FSounding& S,const FMachine& Body,double Dt);
    void Beast(const FSounding& S,const FSwimmer& Body,double Dt);
    double WetPart(int32 Part)const;
    // Available authority left after ballast and motor compensation.
    // Returns the drop in planar speed (m/s) without changing its bearing.
    double Resist(FVector& Velocity,double Mass,double Dt,bool Powered)const;
};
