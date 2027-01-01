#pragma once
#include "HarbourWash.h"

// Breaking crests visible from water-level cameras. The emissive spray
// shader receives true optical depth strips along the measured trajectories.
// No camera shake, damage, rigid impulses or hydraulic writes occur here.
namespace UndertowSpill
{
    using namespace UndertowFX;
    using namespace UndertowWash;
    inline FVector Up(){return FVector::UpVector;}
    inline FVector Along(const FJet& Strand,double Time)
    {
        const FArcTime Step(Time,Strand.Drag);
        return Position(Strand.Origin,Strand.Velocity,Strand.Wind,Step);
    }
    inline FVector Rate(const FJet& Strand,double Time)
    {
        return Tangent(Strand.Velocity,Strand.Wind,FArcTime(Time,Strand.Drag));
    }
    inline void Throw(FHarbourFX& FX,const FSounding& S,ETransfer Mode,FVector At,FVector Dir,
                      double Work,double Breadth,FVector Momentum,int32 RamLanes=-1)
    {
        if(!FX.Enabled || Work<.14 || At.ContainsNaN() || Momentum.ContainsNaN())return;
        if(FMath::Abs(At.Y)>216.2 && FMath::Abs(At.X)<460.)return;
        At.Z=OceanState::Height(S,At);
        const bool Cut=Mode==ETransfer::Cleave;
        const bool Pile=Mode==ETransfer::Pile;
        const bool Upward=Mode==ETransfer::Breakout;
        const bool Downward=Mode==ETransfer::Return;
        const bool SideImpact=Mode==ETransfer::Ram;
        const bool Beast=Upward || Downward;
        const bool Bubble=Mode==ETransfer::Pulse;
        const double H=FMath::Sqrt(FMath::Clamp(Work,.3,2.08));
        const double Speed=H*(Cut?10.7:Pile?14.6:Upward?16.9:Downward?19.6:SideImpact?12.8:13.2);
        const double Rise=H*(Cut?15.9:Pile?19.4:Upward?21.7:Downward?17.4:SideImpact?16.8:18.6);
        const FVector Axis=Dir.GetSafeNormal2D(1.e-6,FVector::ForwardVector);
        const FVector Lateral=Up()^Axis;
        const FVector Move=(Momentum*FVector(1.,1.,.0)).GetClampedToMaxSize(31.)*(Beast?.24:Cut?.18:.12);
        const int32 Budget=FMath::RoundToInt32((FX.Quality==0?.5:FX.Quality==1?.76:1.)*
            (Cut?14.:Pile?19.:Beast?32.:SideImpact?24.:16.));
        const int32 Count=SideImpact && RamLanes>=0?FMath::Min(Budget,RamLanes):Budget;
        const int32 Limit=FX.Quality==0?54:FX.Quality==1?86:124;
        auto& R=FX.JetRNG;
        const double Initial=R.FRandRange(0.f,57.f);
        const int32 Begin=FX.Stats.Splits;
        for(int32 I=0;I<Count;++I){
            const double U=(I+.09+.82*R.FRand())/Count;
            const double Lane=2.*U-1.;
            const double Extent=FMath::Abs(Lane);
            const double Frequency=Initial+U*15.6;
            const double Rib=.42*FMath::Cos(Frequency)+.24*FMath::Sin(2.13*Frequency)+.34*(2.*R.FRand()-1.);
            const double Side=Lane<0.?-1.:1.;
            FVector Port,Flow;
            if(SideImpact){
                // Splitting at the waterline, thrown away from the steel.
                Port=Lateral*(Lane*Breadth)+Axis*(.24+1.01*R.FRand());
                Flow=(Axis*(.59+.47*R.FRand())+Lateral*(Lane*1.64+.21*Rib)).GetSafeNormal();
            }else if(Beast || Bubble || Pile){
                // Displaced flanks open forward. Leave an irregular wake gap.
                const double A=Lane*(Pile?2.8:Bubble?3.11:2.48)+.11*Rib;
                const double X=FMath::Cos(A),Y=FMath::Sin(A);
                const double Half=Breadth*(.91+.15*Rib);
                Port=(Axis*(X*(Upward?.79:1.))+Lateral*Y)*Half;
                Flow=(Axis*(X+.13*Rib)+Lateral*(Y+.17*Rib)).GetSafeNormal();
            }else{
                // A slicing edge drives two unequal fans along its travel.
                Port=Axis*((Extent-.32)*Breadth)+Lateral*Side*(.37+.92*R.FRand());
                Flow=(Lateral*(Side*(.77+.28*R.FRand()))+Axis*(.36+.89*Extent+.08*Rib)).GetSafeNormal();
            }
            FVector Root=At+Port;
            if(FMath::Abs(Root.Y)>216.2 && FMath::Abs(Root.X)<460.)continue;
            if(FMath::Abs(Root.X+253.)<23.8 && FMath::Abs(Root.Y)>145. && FMath::Abs(Root.Y)<202.)continue;
            Root.Z=OceanState::Height(S,Root)-.14;
            const double Fringe=.97-.24*Extent+.16*Rib;
            const double UpSpeed=Rise*Fringe*(.8+.39*R.FRand());
            const double Pressure=H*Fringe;
            int32 Slot=INDEX_NONE;
            if(FX.Jets.Num()>=Limit){
                double Weak=Pressure*.85;
                for(int32 K=0;K<FX.Jets.Num();++K){
                    const auto& Prior=FX.Jets[K];
                    const double Remain=Prior.Weight*(1.-FMath::SmoothStep(.16,.93,(FX.Now-Prior.Born)/Prior.Life));
                    if(Remain<Weak){Slot=K;Weak=Remain;}
                }
                if(Slot==INDEX_NONE)continue;
            }else Slot=FX.Jets.AddDefaulted();
            auto& Strand=FX.Jets[Slot];
            Strand=FJet{};
            Strand.Mode=Mode;Strand.Origin=Root;
            Strand.Velocity=Flow*(Speed*(.76+.36*R.FRand()+.12*Rib))+Move+Up()*UpSpeed;
            Strand.Slip=Up()^Flow;
            Strand.Wind=FX.Air*.21;
            Strand.Born=FX.Now;
            Strand.Delay=(Cut?.071:SideImpact?.112:.173)*Extent+.037*R.FRand();
            Strand.Life=FMath::Clamp(2.*UpSpeed/9.80665+.55,.92,7.6);
            Strand.Tail=(Cut?.19:Upward?.45:SideImpact?.33:.302)*(.77+.49*R.FRand());
            Strand.Radius=(Cut?.77:Pile?1.25:Beast?1.92:SideImpact?1.33:1.02)*
                (.64+.76*R.FRand())*FMath::Clamp(Pressure,.64,1.29);
            Strand.Seed=R.FRandRange(0.f,47.f);
            Strand.Curl=R.FRandRange(-1.17f,1.17f);
            Strand.Drag=R.FRandRange(.24f,.39f);
            Strand.Weight=Pressure;
            ++FX.Stats.Splits;
        }
        if(FX.Verbose)UE_LOG(LogTemp,Display,TEXT("SEAFX transfer t=%.5f class=%d x=%.2f y=%.2f water=%.2f work=%.3f width=%.2f jets=%d"),
            FX.Now,int32(Mode),At.X,At.Y,At.Z,Work,Breadth,FX.Stats.Splits-Begin);
    }
    inline void Advance(FHarbourFX& FX,const FSounding& S)
    {
        auto& R=FX.JetRNG;
        for(int32 I=FX.Jets.Num()-1;I>=0;--I){
            auto& Jet=FX.Jets[I];
            const double Time=FX.Now-Jet.Born-Jet.Delay;
            if(Time<=.0)continue;
            if(Jet.Returned || Time>Jet.Life){FX.Jets.RemoveAtSwap(I,1,EAllowShrinking::No);continue;}
            const FVector At=Along(Jet,Time);
            const FVector V=Rate(Jet,Time);
            const double Height=At.Z-OceanState::Height(S,At);
            const bool Falling=V.Z<.0;
            if(Height<.0 && Falling){
                if(!Jet.Returned){
                    Jet.Returned=true;
                    ++FX.Stats.Landing;
                    const FVector Point(At.X,At.Y,At.Z-Height);
                    if(Jet.Seed<28.)FX.Foam(Point,V,Jet.Radius*.54,2.03,4.7,Jet.Radius*1.41,1.69,.61);
                    if(FX.Grains.Num()<FX.Limit*.68 && Jet.Seed>12.){
                        FX.Grain(EGrain::Brine,Point+Up()*.46,V*FVector(.32,.32,.0)+Up()*3.71,
                            Jet.Radius*.86,1.35,1.71,.0,FLinearColor(.85f,.9f,.94f,.27f));
                        ++FX.Stats.RimFog;
                    }
                }
                continue;
            }
            if(Height<.21)continue;
            FX.Stats.JetHeight=FMath::Max(FX.Stats.JetHeight,Height);
            FX.Stats.JetSpan=FMath::Max(FX.Stats.JetSpan,FVector::Dist2D(At,Jet.Origin));
            // The coherent mass unravels in stages. Wind strips the finest
            // mist from the sides first, long before the heavy leading head falls.
            constexpr double Ages[]={.064,.154,.312,.527,.798,1.12,1.48,1.96,2.54,3.17,4.01};
            while(Jet.Vent < int32(UE_ARRAY_COUNT(Ages)) && Time>=Ages[Jet.Vent]){
                const int32 N=Jet.Vent++;
                const bool Runner=Jet.Mode==ETransfer::Stride;
                if(FX.Grains.Num()>FX.Limit*.67 || (Runner && N!=0 && N!=2 && N!=5))continue;
                const double Side=R.FRand()<.5f?-1.:1.;
                const FVector Offset=Jet.Slip*(Side*(.14+.79*R.FRand())*Jet.Radius);
                if(N%2==0 || Falling){
                    // Slow, lofted mist retains contact momentum and shears
                    // downwind. Keep the density highest just before collapse.
                    const FVector Gust=V*FVector(.51,.51,.47)+FX.Air*.14+Up()*(Falling?.76:.46);
                    const double Size=Jet.Radius*(Falling?1.17:.78)*(.82+.41*R.FRand());
                    FX.Grain(EGrain::Brine,At+Offset,Gust,Size,Falling?1.43:1.24,
                        1.64,.0,FLinearColor(.85f,.9f,.94f,Falling?.239f:.19f));
                    ++FX.Stats.RimFog;
                }
                const int32 Count=Runner || FX.Grains.Num()>FX.Limit*.51?1:N<3?3:2;
                for(int32 J=0;J<Count;++J){
                    const FVector Drift=Jet.Slip*R.FRandRange(-3.41f,3.41f)+Up()*R.FRandRange(-1.37f,3.62f);
                    const double Fine=R.FRand();
                    FX.Grain(EGrain::Drop,At+Offset,V*(.79+.32*R.FRand())+Drift,.069+.151*Fine,
                        1.01+1.74*Fine,.44+.87*(1.-Fine),.0,FLinearColor(.77f,.85f,.89f,.86f));
                }
            }
        }
    }
}
