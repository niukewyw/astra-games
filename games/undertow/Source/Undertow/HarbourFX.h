#pragma once

#include "TideStage.h"
#include "HarbourRam.h"
#include "HarbourHullFlow.h"
#include "HarbourWashline.h"

struct FWaterPatch;
struct FSwimmer;

// Rendering and secondary rigid motion are isolated from the combat clock/RNG.
// Positions, velocities, lengths, accelerations and solver impulses use SI units
// until the final procedural mesh/component write.
namespace UndertowFX
{
    enum class EGrain : uint8 { Drop, Vapour, Exhaust, Metal, Chip, Scale, Glass, Arc, Ember, Stone, Brine };
    enum class EContact : uint8 { Palm, Leg, Animal, Hull, Hook, Wire, Edge, Bow, Prop, Vent, Face };
    enum class EStock : uint8 { Steel, Armour, Hide, Shell, Stone, Window, Cable, Machinery, Rubber };
    enum class EQuay : uint8 { Lantern, Freight, Buffer };
    struct FGrain
    {
        FVector P,V,Spin;
        FLinearColor Tint;
        double Time=0,Life=0,Radius=0,Seed=0,Heat=0,Drag=0;
        EGrain Kind=EGrain::Drop;
        uint8 Bounces=0;
    };
    // Motion classes describe how momentum is delivered to the interface.
    enum class EWash : uint8 { Impact, Cut, Cavitate, Slide, Bow, Drain, Pressure };
    struct FBreaker
    {
        FVector Origin,Axis,Carry;
        double Age=0,Span=0,Radius=0,Speed=0,Rise=0,Seed=0,Spread=0,Life=0;
        double Strength=0.,Weight=0.;
        int32 Shedding=0;
        EWash Wash=EWash::Impact;
        bool Jet=false;
    };
    // Resoluble ballistic water packets at a large change in displaced volume.
    // Time along a jet is travel since release, not a texture animation phase.
    enum class ETransfer : uint8 { Cleave, Pile, Breakout, Return, Ram, Pulse, Stride };
    struct FJet
    {
        FVector Origin,Velocity,Slip,Wind;
        double Born=0.,Delay=0.,Life=0.,Tail=0.,Drag=0.,Radius=0.,Seed=0.,Curl=0.;
        double Weight=0.;
        int32 Vent=0;
        ETransfer Mode=ETransfer::Cleave;
        bool Returned=false;
    };
    struct FChurn
    {
        FVector Origin,Axis;
        FVector Drift=FVector::ZeroVector;
        bool Turbulent=false;
        double Age=0,Radius=0,Span=0,Speed=0,Width=0,Seed=0,Life=0,Opacity=0;
    };
    struct FRill
    {
        FVector Point,Velocity;
        double Born=0.;
    };
    struct FTrack
    {
        FVector At=FVector::ZeroVector,V=FVector::ZeroVector;
        double Draft=0,Hold=0,Cool=0,Load=0,Drip=0,Fan=0;
        double Spill=0.,Flow=0.,Width=0.,WetFraction=-1.,Travelled=0.;
        TArray<FRill,TInlineAllocator<8>> History;
        FRill Source{};
        bool Seen=false;
    };
    struct FEdge
    {
        FVector Root,Tip;
        double Born=0.;
        FVector Turn=FVector::ZeroVector,MateRoot=FVector::ZeroVector,MateTurn=FVector::ZeroVector,Mate=FVector::ZeroVector;
        bool Double=false;
    };
    struct FCondensation
    {
        FVector Position;
        double Born;
    };
    struct FFlightTrace
    {
        FVector Base=FVector::ZeroVector,Axis=FVector::ForwardVector;
        double Fired=-100.,Entry=-100.;
        bool Live=false,Submerged=false;
        TArray<FCondensation,TInlineAllocator<32>> Points;
        void Clear()
        {
            Fired=Entry=-100.;Live=Submerged=false;Points.Reset();
        }
        void Add(FVector At,double Moment)
        {
            if(At.ContainsNaN())return;
            if(Points.Num()){
                const double Gap=FVector::DistSquared(Points.Last().Position,At);
                if(Gap<.003){Points.Last().Position=At;return;}
                if(Points.Num()>1 && Moment-Points[Points.Num()-2].Born<.014 && Gap<22.){
                    Points.Last()=FCondensation{At,Moment};
                    return;
                }
                if(Points.Num()>=32)Points.RemoveAt(0,1,EAllowShrinking::No);
            }
            Points.Add(FCondensation{At,Moment});
        }
    };
    struct FYardRound
    {
        FVector At=FVector::ZeroVector;
        bool Live=false;
    };
    // Time left on wet two-metre stock intervals, measured from the eye.
    // A tensioned run may be longer than the amount paid onto the water.
    struct FGuideFilm
    {
        static constexpr int32 Cells=160;
        FVector Mouth=FVector::ZeroVector;
        double Stock=0.,Budget=0.,Stamp=0.,Rinse=0.;
        float Wet[Cells]{};
        bool Primed=false;
    };
    struct FToolSpray
    {
        TArray<FEdge> Trail;
        FFlightTrace Shot[3];
        FYardRound Yard[3];
        FVector BladePoint=FVector::ZeroVector,FistPoint=FVector::ZeroVector,OtherPoint=FVector::ZeroVector;
        FGuideFilm Guide;
        double BladeDrops=0.,ExhaustAge=0.,RamCool=0.;
        int32 PreviousWeapon=-1,Pass=0;
        bool CableLive=false;
        void ResetVisuals()
        {
            Trail.Reset(24);
            PreviousWeapon=-1;Pass=0;
            Guide={};
            BladeDrops=ExhaustAge=RamCool=0.;
            for(auto& Path:Shot)Path.Clear();
        }
    };
    struct FLens
    {
        int32 Vertex;
        double Emit;
        FColor Tint;
    };
    struct FProp
    {
        UProceduralMeshComponent* Shape=nullptr;
        UPointLightComponent* Light=nullptr;
        FTransform Rest=FTransform::Identity;
        FVector Offset=FVector::ZeroVector,V=FVector::ZeroVector;
        FVector Bend=FVector::ZeroVector,Spin=FVector::ZeroVector;
        TArray<FLens> Lamps;
        EQuay Kind=EQuay::Buffer;
        double Wear=0,Quiet=0;
        bool Broken=false,Sleeping=true;
    };
    struct FPressure
    {
        FVector Source,Direction;
        double Arrived=0,Speed=0,Range=0,Push=0;
        bool Wake=false;
    };
    struct FTelemetry
    {
        int32 Entry=0,Drain=0,Contacts=0,Returned=0,Breakers=0,Debris=0;
        int32 Struck=0,Lost=0,Sliding=0,Window=0,Clip=0,Casts=0;
        int32 Rendered=0,MaxVerts=0,Peak=0,Frames=0;
        int32 Ploughs=0,Sheets=0,Bows=0,Surges=0,Outflow=0,Reused=0;
        int32 StrandDrops=0,Spindrift=0,LoadSamples=0,Surfaces=0,ThroughLens=0;
        int32 BowRoll=0,ShinRoll=0,EdgeWetSamples=0;
        double Aperture=0.,PeakFlux=0.,PeakEdge=0.;
        int32 Splits=0,Landing=0,RimFog=0,JetDraw=0;
        int32 RamSteel=0,RamSkin=0,RamSpray=0,FilmGaps=0;
        int32 FootDraw=0,BrineDraw=0,BrineLand=0;
        int32 WetExits=0,ShedMist=0,ShedDrops=0;
        double JetHeight=0.,JetSpan=0.,FootRise=0.;
        double Height=0.;
        double Time=0,Cpu=0;
    };
}

struct FHarbourFX
{
    FRandomStream WaterRNG{82473},DustRNG{971},PortRNG{85421},SkyRNG{4560},JetRNG{883817};
    TArray<UndertowFX::FGrain> Grains;
    TArray<UndertowFX::FBreaker> Breakers;
    TArray<UndertowFX::FJet> Jets;
    TArray<UndertowFX::FChurn> Wakes;
    TArray<UndertowFX::FTrack> Tracks;
    UndertowFX::FToolSpray Tools[3];
    UndertowFX::FRunningWake Running[3];
    UndertowFX::FRunningHammer TowHammer;
    bool StrideFX=true;
    TArray<UndertowFX::FProp> Parts;
    TArray<UndertowFX::FPressure> Fronts;
    TArray<FVector> Rain;
    TArray<FVector> YardProbe;
    TArray<FVector> CraneKicks;
    TArray<float> CraneWait;
    TArray<double> BowFlow;
    UndertowWake::FFlow FerryWater[6];
    UndertowWake::FSlap FerrySide[2];
    FVector FerryAxis=FVector::ForwardVector;
    FTransform FerryScreenPose=FTransform::Identity;
    FSwimmer SprayPose[3]{};
    bool InspectFerry=false;
    TArray<double> GateKick;
    TArray<FVector> GateSpin;
    FProcMeshSection Film,Fume,Hot,Flake;
    UProceduralMeshComponent* Debris=nullptr;
    USceneComponent* PortShelves[2]{};
    UndertowFX::FTelemetry Stats;
    FVector Air=FVector::ZeroVector,LastShip=FVector::ZeroVector,WindOffset=FVector::ZeroVector;
    FVector ShipV=FVector::ZeroVector,SteamAt=FVector::ZeroVector;
    double Now=0,LastClock=-1,LastPlay=-1,Drift=0,ShellShock=0,WakeAge=0;
    int32 Quality=2,Limit=0,LastMask=-1,LastTarget=-1;
    bool Enabled=true,Verbose=false,Valid=false;
    bool OnTitle=false,InHangar=false,DirectEvent=false;
    FHarbourFX();
    void Prepare(FTideStage& Stage,const FSounding& S,double Dt);
    void ResetQuay();
    void Interact(FTideStage& Stage,const FSounding& S,double Dt);
    void Disturb(const FVector& At,const FVector& Direction,double Strength,double Reach,bool Wet);
    void Impulse(UndertowFX::FProp& Body,const FVector& Force,const FVector& Point,bool Impact);
    void TickQuay(FTideStage& Stage,const FSounding& S,double Dt);
    void Step(FTideStage& Stage,const FSounding& S,double Dt);
    void Advance(const FTideStage& Stage,const FSounding& S,double Dt);
    void Events(const FTideStage& Stage,const FSounding& S);
    void Follow(const FTideStage& Stage,const FSounding& S,double Dt);
    void FollowMachine(const FSounding& WorldState,const FSounding& Unit,double Dt);
    bool RunningStep(const FSounding& Sea,const FSounding& Unit,FVector Point,double Strength);
    void RunningPass(const FSounding& Sea,const FSounding& Unit,double Dt);
    void HammerPass(const FSounding& Sea,const FSounding& Unit,double Dt);
    void FollowBody(const FSounding& WorldState,const FSounding& Creature,double Dt);
    void Probe(const FSounding& S,int32 Index,FVector Point,double Radius,UndertowFX::EContact Type,double Dt,
               const FWaterPatch* Patch=nullptr,double BladeLoad=0.,const FSwimmer* SprayBody=nullptr);
    void Hit(FVector At,FVector Normal,FVector Strike,double Energy,UndertowFX::EStock Stock,bool Cannon=false,bool Slice=false);
    void Spout(const FSounding& S,FVector At,FVector Dir,double Power,double Radius,double Angle,bool Jet=false);
    void Displace(const FSounding& S,FVector At,FVector Dir,double Power,double Radius,double Angle,
                  UndertowFX::EWash Wash,FVector Motion,bool Scrub=false);
    void Foam(FVector Origin,FVector Direction,double Radius,double Span,double Motion,double Width,double Age,double Shade,
              bool Turbulent=false);
    void Puff(FVector P,FVector V,double Radius,double Strength,bool Smoke=false);
    void Grain(UndertowFX::EGrain Kind,FVector P,FVector V,double Radius,double Life,double Drag,double Heat,FLinearColor Tone);
    void Draw(FTideStage& Stage,const FSounding& S);
};
