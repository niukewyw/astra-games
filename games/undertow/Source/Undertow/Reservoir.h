#pragma once
#include "CoreMinimal.h"
#include "Sounding.h"

struct FTactical;
class UTexture2D;
class UMaterialInstanceDynamic;

// A single Eulerian water surface shared by the six swimmers, the ferry,
// hull physics and render passes. SI units. Constant-time bilinear queries.
struct FReservoir
{
    // Include both hulls at the west mooring (-420 m), their full pressure
    // footprints and a quiet approach to the 23-cell absorbing boundary.
    static constexpr int32 W=544,H=256,Count=W*H;
    static constexpr float Dx=2.f,Left=-.5f*W*Dx,South=-.5f*H*Dx,Hz=30.f;
    struct FProbe
    {
        FVector Last=FVector::ZeroVector;
        bool Live=false;
    };
    FProbe Source[54];
    FTactical* Fleet=nullptr;
    TArray<float> Eta,Rate,Lateral,Air,Loss;
    UTexture2D* WaterMap=nullptr;
    UMaterialInstanceDynamic* Bound[7]{};
    float Drenched[7]{};
    void Coat(UMaterialInstanceDynamic* Mat,int32 Body,float Wet,float Step);
    float Debt=0;
    int32 LastTick=-1,Tick=0;
    int32 Stamps=0,Waves=0;
    double Cost=0;
    float Peak=0.f;
    FReservoir();
    void Clear();
    void Bind(FSounding& Leader,FTactical* Group);
    void Upload(UMaterialInstanceDynamic* Mat);
    void Displace(FVector At,double Radius,float Kick);
    void Swept(int32 Id,FVector At,double Width,double Depth,float Scale);
    void Machine(const FSounding& A);
    void Animal(const FSounding& A);
    void Hull(const FSounding& A);
    void Advance(FSounding& S,float Dt);
    void Solve();
    FVector At(FVector Location,bool Speed) const;
    static bool Verify();
};
