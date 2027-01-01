#pragma once
#include "CoreMinimal.h"
struct FBoneSet;
struct FSounding;
struct FHarbourFX;

// One paired drive per machine. Stored on the simulation, so the rotors
// retain their momentum across camera cuts and target handovers.
struct FDuctDrive
{
    float RPM[2]={0.f,0.f}, Phase[2]={0.f,0.f}, Secondary[2]={0.f,0.f};
    float Fraction=0.f, Pressure=0.f, Nozzle=-12.f, Trim=0.f;
    int32 Bank=0;
    bool Prime=false;
    float Output=1.f, Fuel[2]={0.f,0.f};
    float ThrustFactor() const { return Output; }
    void Advance(const FSounding& S,float Delta);
    void Apply(const FBoneSet& Model,const FSounding& S) const;
    void Eject(const FBoneSet& Model,const FSounding& S,FHarbourFX& Sea,float Dt);
    static float ShoulderLift(float Pitch)
    {
        // Clear the rotor before a wide draw reaches its outer edge. A shallow
        // dwell lets the blade cross without the whole nacelle chasing it.
        auto Ramp=[](float V){
            return V<=-4.f?0.f:V>=4.f?V:(V+4.f)*(V+4.f)/16.f;
        };
        const float Travel=Ramp(Pitch-9.f)-Ramp(Pitch-52.f)+Ramp(.875f*(Pitch-28.f)-43.f);
        return FMath::Clamp(Travel,0.f,68.25f);
    }
    static float Redline(int32 Model) {return Model==1?62.f:Model==2?119.f:89.f;}
};
