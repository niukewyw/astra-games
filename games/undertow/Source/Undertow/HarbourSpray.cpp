#include "HarbourFX.h"
#include "HarbourFleet.h"
#include "HarbourWash.h"
#include "HarbourSpill.h"
#include "WaterLoad.h"
#include "HAL/IConsoleManager.h"
#include "HAL/PlatformTime.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"

namespace FerryWetRim
{
    static FVector Place(const FSounding& World,const FSwimmer& Animal,const FVector& Initial,
                         const FVector& Cast,double Radius,double Limit)
    {
        // Trace from the water just outside the emitter towards its source.
        // Limit the adjustment near articulated claws to their local span.
        FBlow Touch;
        const double Distance=FMath::Min(.63*Radius,Limit);
        if(!Carapace::Sweep(Animal,Animal,Initial+Cast*Distance,Initial,0.,Touch))return Initial;
        const double Out=(Touch.At-Initial)|Cast;
        if(Out<0. || Out>Distance || (Touch.Normal|Cast)<.09)return Initial;
        FVector Source=Touch.At+Cast*FMath::Min(.22,.07*Radius);
        const double Level=OceanState::Height(World,Source)+.18;
        if(FMath::Abs(Level-Initial.Z)>.73)return Initial;
        Source.Z=Level;
        return Source;
    }
}

// Both transforms use world metres, including their translations.
// The emitter is world-locked. Express its old position in the new hull
// frame as well so a passing bow cannot slip through a still spray packet.
namespace FerryWaterScreen
{
    // The hydrodynamic samples belong inside the two floats. Spray belongs
    // on their outer skin. Follow the local waterline back to a real plate
    // and recheck once if a steep wave or rolling hull shifted that line.
    inline FVector Outside(const FSounding& S,const FTransform& Hull,
                           const UndertowWake::FFlow& Flow,int32 Index,FVector At)
    {
        const double Fore=Index<2?.64:Index<4?-1.32:.08;
        const FVector Out=(Flow.Out+Flow.Ahead*Fore).GetSafeNormal2D(1.e-8,Flow.Out);
        for(int32 Pass=0;Pass<2;++Pass){
            FBlow Contact;
            if(!Carapace::SweepFerry(S.Region,Hull,At+Out*6.,At,0.,Contact))break;
            At=Contact.At+Out*.19;
            At.Z=OceanState::Height(S,At)+.18;
        }
        return At;
    }
    inline bool Intersects(int32 Region,const FTransform& Before,const FTransform& Now,
                           const FVector& Old,const FVector& End,FBlow& Touch)
    {
        const FVector Relative=End-Now.GetLocation();
        // Outside the complete ferry envelope plus one frame of relative
        // translation. The second test retains a fast lateral entry.
        const double StepSq=(End-Old-(Now.GetLocation()-Before.GetLocation())).SizeSquared();
        if(Relative.SizeSquared()>2.*(1024.+StepSq))return false;
        const FVector A=Before.InverseTransformPosition(Old);
        const FVector B=Now.InverseTransformPosition(End);
        if((A.Z< -3.6 && B.Z< -3.6)||(A.Z>26.9 && B.Z>26.9) ||
           (A.Y>12.1 && B.Y>12.1)||(A.Y< -12.1 && B.Y< -12.1) ||
           (A.X>30.5 && B.X>30.5)||(A.X< -30.5 && B.X< -30.5))return false;
        const FVector Start=Now.TransformPosition(A);
        if((End-Start).SizeSquared()<1.e-12)return false;
        return Carapace::SweepFerry(Region,Now,Start,End,0.,Touch);
    }
}

// Ram jets live in world metres. Stop only the coherent leading edge.
// Already released drops keep their own momentum after a solid intercept.
namespace RamSheetContact
{
    struct FScreen
    {
        const FSwimmer* Body[3]={};
        const FSwimmer* Previous[3]={};
    };

    inline bool Stop(const FSounding& S,const UndertowFX::FJet& Jet,double Time,double Dt,
                     const FTransform& Before,const FTransform& Accepted,const FScreen& Actors,
                     FBlow& Touch)
    {
        if(Jet.Mode!=UndertowFX::ETransfer::Ram || Jet.Returned || Time<=0. || Time>Jet.Life)return false;
        // Release can occur mid-frame. Clip this segment to the time spent
        // in flight and ignore a contact hidden below the moving interface.
        const FVector Last=UndertowSpill::Along(Jet,FMath::Max(.0,Time-Dt));
        const FVector Head=UndertowSpill::Along(Jet,Time);
        bool Blocked=FerryWaterScreen::Intersects(S.Region,Before,Accepted,Last,Head,Touch);
        for(int32 I=0;I<3;++I){
            if(!Actors.Body[I] || !Actors.Body[I]->Bind)continue;
            const FSwimmer& B=*Actors.Body[I];
            const FSwimmer& A=Actors.Previous[I] && Actors.Previous[I]->Bind==B.Bind?*Actors.Previous[I]:B;
            if(Carapace::Sweep(A,B,Last,Head,0.,Touch))Blocked=true;
        }
        return Blocked && Touch.At.Z>OceanState::Height(S,Touch.At)+.075;
    }

    inline FVector Slide(const UndertowFX::FJet& Jet,double Time,const FVector& Axis)
    {
        const FVector Flow=UndertowSpill::Rate(Jet,Time);
        const double Off=FMath::Clamp(.16*FMath::Abs(Flow|Axis),.51,2.78);
        return FVector::VectorPlaneProject(Flow,Axis)*.43+Axis*Off;
    }
}

namespace FerryContactFilm
{
    inline double DryFraction(bool BodyHit,double Gap)
    {
        // The emitter laterally scatters particles up to .63 m and offsets by .15 m.
        // Only restore the full dry-grain fan when clear of the interface.
        return BodyHit ? FMath::SmoothStep(.18,.87,Gap) : 1.;
    }

    inline bool Remember(const UndertowWake::FSlap& Live,const UndertowWake::FSlap& Next)
    {
        // A transferred pulse can keep the far-side downwash only when the side
        // is not already responding to its own contact. Prefer the latest direct
        // impact. Do not increase the number of lanes or extend a live pulse.
        if(Next.Share>=.5 || Live.Share<.5 || Live.Load<.09)return true;
        const double Elapsed=Next.Time-Live.Time;
        if(Elapsed<0. || Elapsed>=1.17)return true;
        const double Remaining=Live.Envelope(FMath::Max(.17,Elapsed));
        return Remaining<Next.Load*(.30+.70*Next.Share);
    }
}

namespace AirWater
{
    using namespace UndertowFX;
    static TAutoConsoleVariable<int32> ContactFX(TEXT("ut.SeaFX"),1,
        TEXT("Show transient contact, water and weather effects. 0 keeps physics, scenery and the hawser."));
    constexpr double G=9.80665;
    const FLinearColor FoamTone(.68f,.78f,.84f,.89f);
    FVector Radial(double Angle){return FVector(FMath::Cos(Angle),FMath::Sin(Angle),0);}
    FVector Flat(FVector P){P.Z=0;return P;}
    FVector Top(const FSounding& S,FVector P){P.Z=OceanState::Height(S,P);return P;}
    FVector UnitFan(FRandomStream& Random,FVector N,double Spread)
    {
        const FVector U=(N^FVector::UpVector).GetSafeNormal(1.e-6,FVector::ForwardVector);
        const FVector V=N^U;
        const double Angle=Random.FRand()*UE_TWO_PI;
        const double R=FMath::Sqrt(double(Random.FRand()))*Spread;
        return (N+(U*FMath::Cos(Angle)+V*FMath::Sin(Angle))*R).GetSafeNormal(1.e-6,N);
    }
    bool Offshore(FVector P)
    {
        if(FMath::Abs(P.Y)>216.49 && FMath::Abs(P.X)<460.)return false;
        if(FMath::Abs(P.X+253.)<23.8 && FMath::Abs(P.Y)>145. && FMath::Abs(P.Y)<202.)return false;
        return true;
    }
    bool Solid(EGrain Kind)
    {
        return Kind==EGrain::Metal || Kind==EGrain::Chip || Kind==EGrain::Scale || Kind==EGrain::Glass || Kind==EGrain::Stone;
    }
    // Shed a finite number of breakaway crests, each from the local free
    // surface at the physical time of rupture. Irregularly spaced packets
    // peel into ballistic drops and much lighter wind-following spindrift.
    // The clock and the packet sequence do not depend on the render rate.
    void Erode(FHarbourFX& FX,const FSounding& S,FBreaker& B)
    {
        using namespace UndertowWash;
        if(B.Age<.055 || B.Rise<2.4)return;
        const bool Plume=B.Wash==EWash::Cavitate || B.Wash==EWash::Pressure;
        const bool Thin=B.Wash==EWash::Slide || B.Wash==EWash::Bow || B.Wash==EWash::Drain;
        const double Intensity=FMath::Clamp(.32+.55*B.Strength+.021*B.Rise,.34,1.55);
        const int32 Count=FMath::Clamp(FMath::RoundToInt32((3.6+1.51*B.Span)*Intensity*
            (Thin?.77:Plume?1.4:1.)*(.48+.26*FX.Quality)),2,Plume?20:13);
        const double End=FMath::Min(.64*B.Life,B.Rise/(G+.213*B.Rise)*1.28);
        const double Due=FMath::Clamp((B.Age-.055)/FMath::Max(.024,End-.055),.0,1.);
        const int32 Ready=FMath::Min(Count,1+FMath::FloorToInt32(Due*Count));
        const double Budget=double(FX.Grains.Num())/FMath::Max(FX.Limit,1);
        if(Budget>.61){B.Shedding=Ready;return;}
        const double Rate=1.-FMath::SmoothStep(.31,.61,Budget);
        for(;B.Shedding<Ready;++B.Shedding){
            const int32 K=B.Shedding;
            const double T=.055+(End-.055)*K/Count;
            if(B.Age-T>.118)continue;
            FRandomStream Stream(27539+FMath::RoundToInt32(75469.*B.Seed)+K*1733);
            if(Stream.FRand()>Rate)continue;
            const double Offset=FMath::Frac(B.Seed*.719+K*.618033989);
            const double U=.09+.82*Offset;
            const FShear L(B,U);
            const FArcTime When(T,Resistance(B.Wash));
            const FVector Linear=L.Velocity(B);
            const FVector Prevailing=FX.Air*.22;
            const FVector Original=Position(B.Origin+L.Launch,Linear,Prevailing,When);
            const FVector Travel=Tangent(Linear,Prevailing,When);
            const double H=Original.Z-OceanState::Height(S,Original);
            if(H<.24 || !Offshore(Original))continue;
            const FVector Tip=Original+L.Cross*((.2+.13*B.Radius)*L.Lobe);
            const double Spill=FMath::Clamp(.37+.58*B.Strength+.16*L.Tooth,.42,1.38);
            const FVector Directed=Travel+L.Radial*(.56+Spill*.97)+L.Cross*Stream.FRandRange(-1.2f,1.2f);
            // Preserve the crest velocity. Later fragments are smaller and
            // carried farther by the wind than the leading ligament.
            const int32 Set=1+int32(Stream.FRand()<(FX.Quality==0?.19:.76))+int32(Plume);
            for(int32 J=0;J<Set;++J){
                const double Fine=Stream.FRand();
                const double Radius=(.027+.079*Fine*Fine)*(.73+.44*Spill);
                const FVector Along=L.Cross*Stream.FRandRange(-1.93f,1.93f);
                const FVector V=Directed*(.86+.36*Stream.FRand())+Along+
                    FVector(0.,0.,(.83+4.81*Stream.FRand())*Spill);
                const double Drag=.39+.87*(1.-Fine);
                const FArcTime Advance(B.Age-T,Drag);
                const FVector At=Position(Tip+Along*.093,V,FX.Air*.24,Advance);
                FX.Grain(EGrain::Drop,At,Tangent(V,FX.Air*.24,Advance),Radius,
                    FMath::Clamp(.44+FMath::Max(.0,V.Z)*.17+.12*H,.57,2.82),Drag,0.,FoamTone);
                ++FX.Stats.StrandDrops;
            }
            if(K%2==0 || L.Tooth>.63 || Plume){
                const FVector Gust=FX.Air*.19+FVector(0.,0.,2.7+1.47*Spill)+Directed*.43;
                const double Width=(.46+.82*Stream.FRand())*FMath::Sqrt(Spill);
                const double Alpha=.19*FMath::Min(1.3,Spill)*(.68+.43*Stream.FRand());
                FX.Grain(EGrain::Vapour,Tip+Gust*(B.Age-T),Gust,Width,
                    .57+.54*Stream.FRand(),2.47,.0,FLinearColor(.88f,.905f,.94f,float(Alpha)));
                ++FX.Stats.Spindrift;
            }
        }
    }
    inline const FWaterPatch* ContactPatch(const FWaterLoad& Batch,int32 Part)
    {
        // Robot loads are dense and ordered. Swimmers have gaps for fine
        // fins and spines, and their stable part numbers vary by species.
        if(Part>=0 && Part<Batch.Count && Batch.Sample[Part].Part==Part)return Batch.Sample+Part;
        for(int32 I=0;I<Batch.Count;++I)if(Batch.Sample[I].Part==Part)return Batch.Sample+I;
        return nullptr;
    }
    // Water lifted by the hide is still attached while the head clears.
    // Ten independent samples per large lobe. They release at the level of
    // the *moving* ocean and continue under gravity after the limb has turned.
    // Flux is a source term, never a licence to spawn from a dry surface.
    void Peel(FHarbourFX& FX,const FSounding& Sea,const FSounding& S,double Dt)
    {
        if(Dt<=0.)return;
        const auto& A=S.Physics.Animal;
        const auto& Load=S.Physics.BeastWater;
        if(!A.Bind||Load.Shape!=S.BeastId+3||!Load.Count)return;
        const int32 First=FootprintCount+S.BeastId*FWaterLoad::Capacity*FAbyssBind::GutterCount;
        const int32 Last=First+Load.Count*FAbyssBind::GutterCount;
        if(FX.Tracks.Num()<Last)FX.Tracks.SetNum(Last);
        for(int32 I=0;I<Load.Count;I++){
            const auto& Mass=Load.Sample[I];
            const int32 Id=Mass.Part;
            if(Id<0||Id>=A.Num)continue;
            const auto Role=A.Bind->Role[Id];
            const bool Main=Role==EAbyssPart::Body||Role==EAbyssPart::Shell;
            if(!Main&&Role!=EAbyssPart::Head&&Role!=EAbyssPart::Neck&&Role!=EAbyssPart::Fore&&
                Role!=EAbyssPart::Tail&&Role!=EAbyssPart::Fluke)continue;
            const double Flux=FMath::Max(0.,-double(Mass.Flux));
            const double Head=Flux/(Flux+610.);
            const double Width=FMath::Clamp(double(Mass.Radius)*.092,.31,Main?1.74:1.12);
            const int32 Row=First+I*FAbyssBind::GutterCount;
            const int32 Count=Main?FAbyssBind::GutterCount:Role==EAbyssPart::Head?8:4;
            for(int32 L=0;L<Count;L++){
                const int32 K=Count==4?(L<2?L+2:L+4):L;
                auto& T=FX.Tracks[Row+K];
                const auto P=A.Point(Id,A.Bind->Gutter[Id][K]);
                const double Level=FMath::Abs(P.Z)>10.?0.:OceanState::Height(Sea,P);
                const double Gap=P.Z-Level;
                const FVector Travel=P-T.At;
                const double Prior=T.Draft;
                if(!T.Seen || Travel.SizeSquared()>FMath::Square(2.7+Dt*218.)){
                    T=FTrack{};T.Seen=true;T.At=P;T.Draft=Gap;
                    T.WetFraction=0.;continue;
                }
                T.At=P;T.Draft=Gap;T.Cool=FMath::Max(.0,T.Cool-Dt);
                T.V=FMath::Lerp(T.V,Travel/Dt,1.-FMath::Exp(-17.*Dt));
                T.Hold=FMath::Max(0.,T.Hold-Dt);
                if(Gap<=0.){
                    T.Load=FMath::Min(1.,T.Load+Dt*4.4);
                    T.Hold=0.;T.WetFraction=0.;T.History.Reset();
                    continue;
                }
                const FVector Out=(P-Mass.At).GetSafeNormal2D(1.e-6,FVector::ForwardVector);
                if(Prior<=0. && T.Load>.17 && T.Cool<=0. && Offshore(P)){
                    const double Rate=FMath::Max(T.V.Z,double(Mass.Relative.Z)*.72);
                    const double Gain=FMath::SmoothStep(2.,21.,Rate)*(.48+.52*Head)*T.Load;
                    if(Gain>.145){
                        const FVector Water=P-Travel*FMath::Clamp(Gap/(Gap-Prior),.0,1.);
                        T.Cool=.53;T.Hold=.55+.91*Gain;
                        T.WetFraction=Gain;
                        ++FX.Stats.WetExits;
                        FX.Displace(Sea,Water,Out,Gain*(Main?1.62:1.09),Width*2.81,1.83,EWash::Cavitate,T.V);
                        FX.Foam(Water,Out,Width*1.7,2.91,3.+4.6*Gain,Width*2.2,2.76,.87*Gain);
                    }
                }
                T.Load=FMath::Max(0.,T.Load-Dt/.9);
                if(T.Hold<=0.||Gap<.09||!Offshore(P))continue;
                const double Life=T.Hold/(.55+.91*T.WetFraction);
                const double Flow=FMath::Sqrt(T.WetFraction*Life);
                const FVector Carry=T.V.GetClampedToMaxSize(54.)*.36+Out*(1.36+3.8*Flow)-FVector::UpVector*(3.1+2.8*Life);
                const auto Source=P+Out*(Width*.21);
                T.Source=FRill{Source,Carry,FX.Now};
                T.Width=Width*Flow;
                if(!T.History.Num()||FX.Now-T.History.Last().Born>=.039){
                    if(T.History.Num()>=8)T.History.RemoveAt(0,1,EAllowShrinking::No);
                    T.History.Add(T.Source);++FX.Stats.Outflow;
                }
                // Discrete packets are emitted per second, independent of the
                // capture frame rate. Newly shed mist no longer inherits turns.
                T.Fan+=Dt*Flow*(Main?46.:31.);
                const double Fraction=FMath::Frac(T.Fan);
                const int32 N=FMath::Min(5,FMath::FloorToInt32(T.Fan));
                T.Fan=Fraction;
                for(int32 J=0;J<N && FX.Grains.Num()<FX.Limit*.65;++J){
                    auto& R=FX.WaterRNG;
                    const FVector Side=FVector::UpVector^Out;
                    const auto Q=Source+Side*(Width*R.FRandRange(-.93f,.93f));
                    const auto Drift=Carry+Side*R.FRandRange(-2.5f,2.5f)+Out*R.FRandRange(-.42f,3.1f);
                    if(R.FRand()<.28f){
                        FX.Grain(EGrain::Brine,Q,Drift*.73+FX.Air*.13,Width*(1.08+.44*Flow),1.81,1.43,0,
                                 FLinearColor(.85f,.9f,.94f,float(.18+.13*Flow)));
                        ++FX.Stats.ShedMist;
                    }else{
                        FX.Grain(EGrain::Drop,Q,Drift+FVector(0,0,R.FRandRange(-3.4f,2.3f)),
                            (.057+.14*Flow)*R.FRandRange(.69f,1.26f),2.77,.41,0,FoamTone);
                        ++FX.Stats.ShedDrops;
                    }
                }
            }
        }
    }
    // Collision proxy for the stepped saloon, after deck and elliptical bow.
    double FerryDeck(FVector P)
    {
        if(P.X>29.2 || P.X< -28.6 || FMath::Abs(P.Y)>11.29)return -100.;
        if(P.X>13. && FMath::Square((P.X-13.)/16.)+FMath::Square(P.Y/11.3)>1.)return -100.;
        if(P.X> -10. && P.X<18.9 && FMath::Abs(P.Y)<7.7)return 16.14;
        if(P.X> -23.4 && P.X<23.7 && FMath::Abs(P.Y)<9.71)return 12.91;
        if(P.X> -21.5 && P.X<24.3 && FMath::Abs(P.Y)<10.42)return 9.41;
        return 5.57;
    }
}

FHarbourFX::FHarbourFX()
{
    Verbose=FParse::Param(FCommandLine::Get(),TEXT("SeaFXStats"));
    InspectFerry=FParse::Param(FCommandLine::Get(),TEXT("FerryFlow"));
    StrideFX=!FParse::Param(FCommandLine::Get(),TEXT("NoStrideFX"));
    Grains.Reserve(2380);
    Breakers.Reserve(54);
    Jets.Reserve(124);
    Wakes.Reserve(128);
    Rain.Reserve(4800);
    for(auto& History:Tools)History.Trail.Reserve(24);
    Tracks.Reserve(UndertowFX::FootprintCount);
    YardProbe.Reserve(UndertowFX::YardCount);
    Parts.Reserve(170);
    Fronts.Reserve(48);
}

void FHarbourFX::Prepare(FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace AirWater;
    const bool Title=S.Page==EWatch::Title || (S.Page==EWatch::Options && S.Back==EWatch::Title);
    // Lock cycling swaps opponents in a fixed formation. Preserve the sea
    // clock, debris, travelling fronts and failed equipment through that swap.
    const int32 Mask=S.FrameId*8+(S.Formation>0?2+S.Formation:S.BeastId);
    bool Begin=false;
    for(const auto& C:S.Cues)Begin|=C.Kind==EBeat::Boot;
    const bool Restart=LastClock<0 || S.Clock+1.e-5<LastClock || S.Elapsed+.001<LastPlay || Begin ||
                       Title!=OnTitle || S.GalleryOpen()!=InHangar || Mask!=LastMask;
    static const bool Dry=FParse::Param(FCommandLine::Get(),TEXT("NoSeaFX"));
    const bool Active=!Dry && ContactFX.GetValueOnGameThread()!=0 && !S.GalleryOpen();
    if(!Debris){
        Debris=Stage.Part(nullptr,Stage.Pelagic,false);
        Debris->SetVisibility(false);
        Stage.Wake->SetMaterial(0,Stage.Mist);
        Stage.Wake->SetTranslucentSortPriority(1);
        Stage.Spray->SetTranslucentSortPriority(2);
        Stage.Sparks->SetTranslucentSortPriority(3);
    }
    if(Restart || Enabled!=Active){
        Grains.Reset();Breakers.Reset();Jets.Reset();Wakes.Reset();Tracks.Reset();Rain.Reset();
        BowFlow.Reset();
        for(auto& Sample:FerryWater)Sample={};
        for(auto& Side:FerrySide)Side={};
        SkyRNG.Reset();WaterRNG.Reset();DustRNG.Reset();JetRNG.Reset();
        ShellShock=WakeAge=Drift=0.;
        for(auto& History:Tools)History.ResetVisuals();
        for(auto& Wake:Running)Wake={};
        TowHammer={};
        Valid=false;
    }
    if(Restart){
        Now=0.;ResetQuay();Stats={};
        PortRNG.Reset();
        for(auto& Weight:Stage.Suspensions){
            Weight.Axis=FVector::DownVector;
            Weight.V=FVector::ZeroVector;
            Weight.Tension=0;
        }
        if(Verbose)UE_LOG(LogTemp,Display,TEXT("SEAFX start frame=%d beast=%d enabled=%d pierParts=%d"),S.FrameId,S.BeastId,int32(Active),Parts.Num());
    }
    if(Verbose && !Restart && LastTarget!=S.BeastId){
        UE_LOG(LogTemp,Display,TEXT("SEAFX lock old=%d id=%d mask=%d time=%.4f live=%d fronts=%d lost=%d"),
           LastTarget,S.BeastId,Mask,Now,Grains.Num(),Fronts.Num(),Stats.Lost);
    }
    LastTarget=S.BeastId;
    OnTitle=Title;InHangar=S.GalleryOpen();LastMask=Mask;Enabled=Active;
    LastClock=S.Clock;LastPlay=S.Elapsed;
    Now+=Dt;
    Quality=FMath::Clamp(S.Opt.Quality,0,2);
    Limit=Quality==0?780:Quality==1?1490:2320;
    const double Wind=OceanState::SeaWind(S.Clock);
    Air=FVector(-.53,.843,.018)*Wind*(.89+.087*FMath::Cos(S.Clock*.61));
    if(Restart)WindOffset=FVector::ZeroVector;
    WindOffset+=FVector(Air.X,Air.Y,0.)*(.43*Dt);
    if(Enabled && Dt>0.)Advance(Stage,S,Dt);
    if(Enabled && StrideFX && Dt>0. && S.Playing() && S.Physics.Ready){
        const FHarbourActors Map(Stage,S);
        for(const auto* A:Map.Operators){
            if(A && A->Physics.Ready && A->Health>0.f)Running[A->FrameId].Update(*A,Now,Dt);
        }
    }
}

void FHarbourFX::Grain(UndertowFX::EGrain Kind,FVector P,FVector V,double Radius,double Life,double Drag,double Heat,FLinearColor Tone)
{
    using namespace AirWater;
    if(!Enabled || Radius<.003 || Life<=0)return;
    const bool Water=Kind==EGrain::Drop || Kind==EGrain::Vapour || Kind==EGrain::Exhaust || Kind==EGrain::Brine;
    // In a six-body melee leave room for freshly emitted primary bursts.
    const int32 Budget=Water?Limit-Limit/(DirectEvent?10:5):Limit;
    if(Grains.Num()>=Budget){++Stats.Clip;return;}
    FRandomStream& R=Water?WaterRNG:DustRNG;
    auto& G0=Grains.AddDefaulted_GetRef();
    G0.Kind=Kind;G0.P=P;G0.V=V;
    G0.Tint=Tone;
    G0.Life=Life;G0.Radius=Radius;G0.Drag=Drag;G0.Heat=Heat;
    G0.Seed=R.FRand()*47.;
    if(Solid(Kind)){
        G0.Spin=FVector(R.FRandRange(-13.f,13.f),R.FRandRange(-17.f,17.f),R.FRandRange(-9.f,9.f));
        ++Stats.Debris;
    }else G0.Spin=FVector::ZeroVector;
}

void FHarbourFX::Puff(FVector P,FVector V,double Radius,double Strength,bool Smoke)
{
    using namespace AirWater;
    const float Alpha=float(FMath::Clamp(Strength,.012,.72));
    const FLinearColor Tint=Smoke?FLinearColor(.21f,.225f,.245f,Alpha):FLinearColor(.75f,.804f,.85f,Alpha);
    Grain(Smoke?EGrain::Exhaust:EGrain::Vapour,P,V,Radius,WaterRNG.FRandRange(.72f,1.89f)*(Smoke?1.45:1.),1.71,0,Tint);
}

void FHarbourFX::Foam(FVector Origin,FVector Direction,double Radius,double Span,double Motion,double Width,double Life,double Shade,bool Turbulent)
{
    using namespace AirWater;
    if(!Enabled || !Offshore(Origin))return;
    const int32 Max=Quality==2?122:Quality==1?84:48;
    if(Wakes.Num()>=Max){
        // Recycle the most faded patch. A new droplet must not evict a bow wave.
        int32 Pick=INDEX_NONE;double Score=Shade;
        for(int32 I=0;I<Wakes.Num();I++){
            const auto& W=Wakes[I];
            const double Weight=W.Opacity*(1.-W.Age/W.Life);
            if(Weight<Score){Pick=I;Score=Weight;}
        }
        if(Pick==INDEX_NONE)return;
        Wakes.RemoveAtSwap(Pick,1,EAllowShrinking::No);
    }
    auto& W=Wakes.AddDefaulted_GetRef();
    W.Origin=Origin;W.Axis=Direction.GetSafeNormal2D(1.e-6,FVector::ForwardVector);
    W.Radius=Radius;W.Span=Span;W.Speed=Motion;W.Width=Width;
    W.Seed=WaterRNG.FRand()*23.;W.Life=Life;W.Opacity=Shade;
    W.Turbulent=Turbulent;
}

void FHarbourFX::Spout(const FSounding& S,FVector At,FVector Dir,double Power,double Radius,double Angle,bool Jet)
{
    Displace(S,At,Dir,Power,Radius,Angle,Jet?UndertowFX::EWash::Cut:UndertowFX::EWash::Impact,FVector::ZeroVector);
}

void FHarbourFX::Displace(const FSounding& S,FVector At,FVector Dir,double Power,double Radius,double Angle,
                          UndertowFX::EWash Wash,FVector Motion,bool Scrub)
{
    using namespace AirWater;
    using namespace UndertowWash;
    if(!Enabled || Power<.04 || At.ContainsNaN() || Motion.ContainsNaN())return;
    if(!Offshore(At)){
        // Only the seaward edge is wet. A land strike further inland cannot
        // push a phantom splash into the shipping channel.
        if(FMath::Abs(At.Y)>216.4+Radius+2.8)return;
        At.Y=FMath::Clamp(At.Y,-215.87,215.87);
        if(!Offshore(At))return;
    }
    const bool Slice=Wash==EWash::Cut;
    const bool Plough=Wash==EWash::Slide;
    const bool Bow=Wash==EWash::Bow;
    const bool Drain=Wash==EWash::Drain;
    const bool Pressure=Wash==EWash::Pressure;
    const bool Hollow=Wash==EWash::Cavitate;
    const bool Trail=Plough || Bow || Drain;
    auto& R=WaterRNG;
    const double Strength=FMath::Clamp(Power,.06,2.14);
    const FVector Forward=Flat(Dir).GetSafeNormal(1.e-6,Radial(R.FRand()*UE_TWO_PI));
    At=Top(S,At);
    const double H=FMath::Sqrt(Strength);
    const double Lift=(Pressure?20.7:Hollow?14.3:Plough?9.84:Bow?8.31:Drain?6.7:Slice?15.9:12.8)*H;
    const double Speed=(Pressure?12.9:Hollow?9.06:Plough?10.2:Bow?7.87:Drain?4.3:Slice?11.8:12.1)*H;
    const double Bias=Drain?.21:Plough?.44:Bow?.58:.27;
    const FVector Carry=Flat(Motion).GetClampedToMaxSize(24.)*Bias+Forward*(Speed*(Trail?.073:.19));
    FBreaker B{};
    B.Origin=At;B.Axis=Forward;B.Carry=Carry;B.Span=Angle;
    B.Radius=Radius;B.Speed=Speed*R.FRandRange(.87f,1.12f);
    B.Rise=Lift*R.FRandRange(.89f,1.07f);B.Jet=Pressure || Hollow || Slice;
    B.Seed=R.FRand()*29.;B.Spread=R.FRandRange(.84f,1.17f);
    B.Wash=Wash;B.Strength=Strength;
    const double Flight=B.Rise*2./G;
    B.Life=FMath::Clamp(.078+Flight*(Trail?.68:Pressure?.71:.665),.38,Pressure?2.46:1.88);
    B.Weight=(.4+H)*FMath::Clamp(FMath::Sqrt(Radius),.77,2.7)*
        (DirectEvent?1.45:Trail?.66:1.)*(Pressure?1.67:1.);
    const int32 LimitSheets=Quality==2?53:Quality==1?35:20;
    bool Added=false;
    if(Strength>(Trail?.089:.116)){
        const int32 Budget=LimitSheets-(DirectEvent?0:Trail?7:3);
        int32 Pick=INDEX_NONE;
        if(Breakers.Num()>=Budget){
            double Lowest=B.Weight*.86;
            for(int32 I=0;I<Breakers.Num();++I){
                const auto& Old=Breakers[I];
                const double Cost=Old.Weight*(1.-FMath::SmoothStep(.37,1.,Old.Age/Old.Life));
                if(Cost<Lowest){Pick=I;Lowest=Cost;}
            }
        }
        if(Pick!=INDEX_NONE){Breakers[Pick]=B;Added=true;++Stats.Reused;}
        else if(Breakers.Num()<Budget){Breakers.Add(B);Added=true;}
        if(Added){
            ++Stats.Breakers;
            if(Plough)++Stats.Ploughs;
            if(Bow)++Stats.Bows;
            if(Pressure || Hollow)++Stats.Surges;
        }
    }
    // Detached water shares the lobes and the impulse of its parent sheet.
    // A large contact owns the fragment budget over a low, continuous wake.
    const double Cost=FMath::Clamp(double(Grains.Num())/FMath::Max(Limit,1),.0,1.);
    const double Room=DirectEvent?1.:1.-.82*FMath::SmoothStep(.33,.74,Cost);
    const double Share=Trail?(Added?.19:.086):B.Jet?.82:.73;
    const int32 Count=FMath::RoundToInt32(FMath::Clamp((8.+Radius*2.2+Angle*3.4)*Strength*
        (.52+.24*Quality)*Room*Share,0.,DirectEvent?64.:26.));
    for(int32 I=0;I<Count;++I){
        const FShear Cut(B,(I+R.FRand())/Count);
        const double F=R.FRand();
        const double Size=FMath::Clamp((.047+.153*F*F)*(.76+.48*H),.032,.37);
        FVector V=Cut.Velocity(B);
        V+=Cut.Cross*R.FRandRange(-2.1f,2.1f);
        V*=R.FRandRange(.74f,1.22f);
        const FVector From=Top(S,At+Cut.Launch)+FVector(0,0,.14);
        Grain(EGrain::Drop,From,V,Size,FMath::Clamp(.31+V.Z*.217,.64,5.1),
              Resistance(Wash)+.17*(1.-F),0.,FoamTone);
        if(I%7==1)Puff(From+FVector(0,0,.31),V*.86,.38+H*R.FRandRange(.4f,1.26f),.24*H);
    }
    if(Trail)return;
    Foam(At,Forward,Radius,Angle,Speed*1.12,1.02+1.88*H,1.4+.81*H,.72,Scrub);
    if(Strength>.77)Foam(At,-Forward,Radius*.85,Angle*.78,Speed*.86,1.87,2.02,.41,Scrub);
}

void FHarbourFX::Hit(FVector At,FVector Normal,FVector Strike,double Energy,UndertowFX::EStock Stock,bool Cannon,bool Slice)
{
    using namespace AirWater;
    if(!Enabled || Energy<=.025)return;
    ++Stats.Contacts;
    FRandomStream& R=DustRNG;
    const bool Armour=Stock==EStock::Armour || Stock==EStock::Shell;
    const bool Flesh=Stock==EStock::Hide;
    const bool Rock=Stock==EStock::Stone;
    const bool Glass=Stock==EStock::Window;
    const bool Metal=Stock==EStock::Steel || Stock==EStock::Machinery || Stock==EStock::Cable;
    const bool Rubber=Stock==EStock::Rubber;
    const FVector Incoming=Strike.GetSafeNormal(1.e-7,-Normal.GetSafeNormal(1.e-7,FVector::ForwardVector));
    FVector N=Normal.GetSafeNormal(1.e-7,-Incoming);
    if((N|Incoming)>.03)N=-N;
    const double Load=FMath::Clamp(Energy,.08,2.04);
    const double Speed=FMath::Sqrt(Load);
    const double Inward=FMath::Max(0.,-(Incoming|N));
    const FVector Skid=FVector::VectorPlaneProject(Incoming,N);
    const FVector Scatter=(N*(.44+.73*Inward)+Skid*(Slice?2.14:1.08)).GetSafeNormal(1.e-7,N);
    const double QualityScale=.47+.265*Quality;
    const double Quantity=Metal?57.:Cannon?34.:Armour?(Slice?19.:8.):Rock?6.:Glass?4.:0.;
    const int32 Sparks=FMath::RoundToInt32(Quantity*Load*QualityScale);
    const FVector Lateral=(N^Scatter).GetSafeNormal(1.e-6,(N^FVector::UpVector).GetSafeNormal(1.e-6,FVector::RightVector));
    const FVector Start=At+N*.15;
    for(int32 I=0;I<Sparks;++I){
        const double Fan=I%4==0?1.96:Slice?.29:.94;
        const FVector Axis=UnitFan(R,Scatter,Fan);
        FVector V=Axis*(Cannon?67.:48.)*R.FRandRange(.32f,1.37f)*Speed;
        if((V|N)<.4)V+=N*(.4-(V|N));
        const double Heat=R.FRandRange(1.8f,5.7f)*(Cannon?1.61:1.);
        const bool WhiteHot=I%7==0;
        const FLinearColor Hue=WhiteHot?FLinearColor(1.f,.917f,.69f,.97f):FLinearColor(1.f,.61f,.294f,.93f);
        Grain(EGrain::Ember,Start+Lateral*R.FRandRange(-.58f,.58f),V,R.FRandRange(.045f,.144f)*Speed,
              R.FRandRange(.154f,.68f)*Speed,1.61,Heat,Hue);
    }
    if(Cannon || (Stock==EStock::Machinery && Load>.48)){
        for(int32 I=0;I<(Cannon?12:5);++I){
            Grain(EGrain::Arc,Start,UnitFan(R,Scatter,1.43)*Speed*R.FRandRange(19.f,58.f),R.FRandRange(.048f,.163f),
                  R.FRandRange(.067f,.18f),1.34,6.,FLinearColor(.61f,.836f,1.f,.93f));
        }
    }
    const int32 SolidCount=FMath::RoundToInt32((Flesh?1.:Rubber?3.:Glass?19.:Cannon?22.:13.)*Load*QualityScale);
    const EGrain Kind=Glass?EGrain::Glass:Rock?EGrain::Stone:Armour||Flesh?EGrain::Scale:Rubber?EGrain::Chip:EGrain::Metal;
    const FLinearColor Tint=Glass?FLinearColor(.51f,.69f,.78f,.88f):Stock==EStock::Shell?FLinearColor(.51f,.46f,.34f):
              Rock?FLinearColor(.34f,.335f,.32f):Armour||Flesh?FLinearColor(.153f,.17f,.19f):
              Rubber?FLinearColor(.074f,.08f,.085f):FLinearColor(.36f,.396f,.415f);
    for(int32 I=0;I<SolidCount;++I){
        const double Size=R.FRandRange(.08f,.51f)*(Armour?1.45:Metal?.87:1.04)*Speed;
        const FVector V=UnitFan(R,Scatter,1.83)*Speed*R.FRandRange(5.f,22.f)+FVector(0,0,R.FRandRange(1.f,6.4f));
        const double Heat=Metal&&I%3==0?.61:.0;
        Grain(Kind,Start+Lateral*R.FRandRange(-.63f,.63f),V,Size,R.FRandRange(1.47f,4.17f),Glass?.47:.164,Heat,Tint);
    }
    const int32 Wet=Flesh||Armour?FMath::RoundToInt32(32.*Load*QualityScale):4;
    for(int32 I=0;I<Wet;++I){
        const auto V=UnitFan(R,Scatter,1.62)*Speed*R.FRandRange(7.f,26.f);
        Grain(EGrain::Drop,Start,V,R.FRandRange(.044f,.186f)*Speed,R.FRandRange(1.4f,3.2f),.34,0,FoamTone);
    }
    for(int32 I=0;I<FMath::RoundToInt32((Cannon?11.:Rock?8.:5.)*Load);++I){
        const FVector D=UnitFan(R,Scatter,1.8);
        Puff(Start+D*.31,D*Speed*R.FRandRange(4.f,16.f),R.FRandRange(.47f,1.83f)*Speed,
             (Rock?.43:Cannon?.36:.26)*Speed,Rock || (Metal && I%3==0));
    }
    if(Metal || Cannon || Glass || Slice){
        Grain(EGrain::Arc,Start,N*1.8,(Cannon?2.15:.91)*Speed,.094,.13,Cannon?9.5:4.6,
              Cannon?FLinearColor(.64f,.856f,1.f,.87f):FLinearColor(1.f,.814f,.49f,.80f));
    }
}

void FHarbourFX::Advance(const FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace AirWater;
    const FTransform Ferry=Stage.Boat.Frame?Stage.Boat.Frame->GetComponentTransform():FTransform::Identity;
    const FVector Ship=Ferry.GetLocation()*.01;
    const FTransform Before=FerryScreenPose;
    FerryScreenPose=FTransform(Ferry.GetRotation(),Ship);
    const bool Continuous=Valid && Stage.Boat.Frame &&
        FVector::DistSquared(Before.GetLocation(),Ship)<=FMath::Square(12.+Dt*96.);
    // Constant acceleration and linear drag are integrated analytically.
    // There is no frame-rate-dependent multiplication of gravity or damping.
    int32 Returns=0;
    for(int32 I=Wakes.Num()-1;I>=0;--I){
        auto& W=Wakes[I];
        if(W.Turbulent && W.Age==0.){
            const FVector Flow=Flat(OceanState::Current(S,W.Origin));
            W.Drift=(.41*Flow+.022*Flat(Air)).GetClampedToMaxSize(1.63);
        }
        W.Age+=Dt;
        if(W.Age>=W.Life)Wakes.RemoveAtSwap(I,1,EAllowShrinking::No);
    }
    for(int32 I=Breakers.Num()-1;I>=0;--I){
        auto& B=Breakers[I];B.Age+=Dt;
        if(B.Age>=B.Life)Breakers.RemoveAtSwap(I,1,EAllowShrinking::No);
    }
    for(int32 I=Grains.Num()-1;I>=0;--I){
        auto& D=Grains[I];
        D.Time+=Dt;
        if(D.Time>=D.Life || D.P.Z< -8. || D.P.ContainsNaN()){
            Grains.RemoveAtSwap(I,1,EAllowShrinking::No);continue;
        }
        const FVector Old=D.P;
        const bool Cloud=D.Kind==EGrain::Vapour || D.Kind==EGrain::Exhaust;
        const bool Heavy=Solid(D.Kind);
        const double Lift=Cloud?(D.Kind==EGrain::Exhaust?7.16:4.18):-G;
        const bool Brine=D.Kind==EGrain::Brine;
        const FVector Airflow=Air*(Cloud?.57:Brine?.43:Heavy?.074:D.Kind==EGrain::Drop?.24:.16);
        const double Damping=FMath::Max(.001,D.Drag);
        const FVector Target=Airflow+FVector(0,0,Lift/Damping);
        const double E=FMath::Exp(-Damping*Dt);
        D.P+=Target*Dt+(D.V-Target)*((1.-E)/Damping);
        D.V=Target+(D.V-Target)*E;
        // A drop or a mist packet stops on a wet plate. A hot projectile,
        // exhaust plume and rebounding debris keep their own responses.
        if(Continuous && (Brine || D.Kind==EGrain::Drop || D.Kind==EGrain::Vapour)){
            FBlow Touch;
            if(FerryWaterScreen::Intersects(S.Region,Before,FerryScreenPose,Old,D.P,Touch)){
                Grains.RemoveAtSwap(I,1,EAllowShrinking::No);
                continue;
            }
        }
        if(Cloud || D.P.Z>22.)continue;
        if(Brine){
            // Entrained sea droplets settle with gravity + high drag. Unlike
            // steam they lose height and merge back into the surface.
            if(D.P.Z<7.2 && D.P.Z<=OceanState::Height(S,D.P)){
                Grains.RemoveAtSwap(I,1,EAllowShrinking::No);++Stats.BrineLand;
            }
            continue;
        }
        // Sweep the last segment against the quay and deck. Rebounding pieces
        // quickly lose normal speed and stop instead of bouncing forever.
        FVector N=FVector::UpVector;
        double Ground=-100.,OldGround=-100.;
        bool Hard=false;
        const bool Pier=FMath::Abs(D.P.Y)>=216.46 && FMath::Abs(D.P.X)<460.;
        if(Pier){
            if(FMath::Abs(Old.Y)<216.46 && D.P.Z<11.02){
                N=FVector(0,D.P.Y>0?-1.:1.,0);
                Ground=OldGround=-216.46;
            }else Ground=OldGround=11.02;
            Hard=true;
        }else if(FVector::DistSquared2D(Ship,D.P)<1180.){
            const FVector P=Ferry.InverseTransformPosition(D.P*100.)*.01;
            const double Deck=FerryDeck(P);
            if(Deck>0.){
                N=Ferry.GetRotation().GetUpVector();
                const FVector Surface=Ferry.TransformPosition(FVector(P.X,P.Y,Deck)*100.)*.01;
                Ground=OldGround=Surface|N;Hard=true;
            }
        }
        const double R=Heavy?D.Radius*.29:.0;
        if(Hard && (D.P|N)-R<Ground && (Old|N)-R>=OldGround-.05 && (D.V|N)<0.){
            D.P+=N*(Ground+R+.014-(D.P|N));
            if(!Heavy || ++D.Bounces>2 || D.V.SizeSquared()<3.){
                Grains.RemoveAtSwap(I,1,EAllowShrinking::No);continue;
            }
            D.V=FVector::VectorPlaneProject(D.V,N)*.54-N*((D.V|N)*.23);
            D.Spin*=.51;
            D.Heat*=.48;
        }
        if(D.P.Z>7.2)continue;
        const double Surface=OceanState::Height(S,D.P);
        if(D.P.Z>=Surface-.04)continue;
        if(D.V.Z>0. && D.Time<.19){D.P.Z=Surface+.04;continue;}
        if(D.V.Z< -2. && (Heavy || D.Radius>.137) && Returns<10){
            ++Stats.Returned;++Returns;
            const FVector Mark(D.P.X,D.P.Y,Surface);
            const double Splash=FMath::Clamp(-D.V.Z*.032,.14,.78);
            const FVector Forward=D.V.GetSafeNormal2D(1.e-6,FVector::ForwardVector);
            Foam(Mark,Forward,.17,4.43,2.34+Splash,.22+.75*Splash,.52+Splash*.54,.48);
            if(Heavy && D.Radius>.31){
                const FVector V=FVector::VectorPlaneProject(D.V,FVector::UpVector)*.15+FVector(0,0,3.+Splash*6.);
                D.P=Mark+FVector(0,0,.1);
                D.Kind=D.Heat>.2?EGrain::Vapour:EGrain::Drop;
                D.Time=0;D.V=V;D.Drag=.76;D.Radius*=D.Heat>.2?1.8:.45;
                D.Tint=FoamTone;D.Life=.69;D.Heat=0.;D.Bounces=2;
                continue;
            }
        }
        Grains.RemoveAtSwap(I,1,EAllowShrinking::No);
    }
    for(auto& Crest:Breakers)Erode(*this,S,Crest);
    // The body index survives a tactical retarget. Read all active poses
    // and update just the links required by the next relative sweep.
    const FHarbourActors FleetView(Stage,S);
    RamSheetContact::FScreen Screen;
    for(int32 I=0;I<3;++I){
        const FSounding* Body=FleetView.Creatures[I];
        if(!Body || FHarbourActors::Submerged(*Body))continue;
        Screen.Body[I]=&Body->Physics.Animal;
        if(Continuous)Screen.Previous[I]=&SprayPose[I];
    }
    if(Continuous)for(auto& Stream:Jets){
        const double Age=Now-Stream.Born-Stream.Delay;
        FBlow Strike;
        if(!RamSheetContact::Stop(S,Stream,Age,Dt,Before,FerryScreenPose,Screen,Strike))continue;
        Stream.Returned=true;
        if(Strike.Surface==ContactSurface::Ferry)++Stats.RamSteel;
        else ++Stats.RamSkin;
        if(Grains.Num()<Limit*.68){
            const FVector N=Strike.Normal.GetSafeNormal(1.e-8,FVector::UpVector);
            Grain(EGrain::Brine,Strike.At+N*.24,RamSheetContact::Slide(Stream,Age,N),
                FMath::Clamp(.66*Stream.Radius,.26,1.09),.63,1.67,.0,FLinearColor(.8f,.87f,.94f,.21f));
            ++Stats.RamSpray;
        }
    }
    for(int32 I=0;I<3;++I){
        auto& Past=SprayPose[I];
        const auto* Body=Screen.Body[I];
        Past.Bind=Body?Body->Bind:nullptr;
        Past.Num=Body?Body->Num:0;
        if(Body){
            Past.Variant=Body->Variant;
            for(int32 J=0;J<Past.Num;++J)Past.Link[J]=Body->Link[J];
        }
    }
    UndertowSpill::Advance(*this,S);
}

namespace AirWater
{
    struct FShinStrike
    {
        FVector Point=FVector::ZeroVector,Relative=FVector::ZeroVector;
        FVector Axis=FVector::ForwardVector;
        double Flux=0.,Radius=0.,Long=0.,Wide=0.;
        bool Touch=false;
        FShinStrike(const FSounding& Sea,const FSounding& Unit,int32 Leg)
        {
            const auto& P=Unit.Physics;
            const auto& Rig=P.Machine;
            const auto& H=P.MechWater;
            const FVector Boot=Rig.Ankle[Leg].GetLocation();
            const FVector Knee=Rig.Tibia[Leg].GetLocation();
            const FWaterPatch* Load=H.Count>8+Leg && H.Sample[8+Leg].Part==8+Leg?&H.Sample[8+Leg]:nullptr;
            const double Level=Load?Load->Surface:OceanState::Height(Sea,Boot);
            const double Along=FMath::Clamp((Level-Boot.Z)/FMath::Max(1.,Knee.Z-Boot.Z),.0,1.);
            Point=FMath::Lerp(Boot,Knee,Along);
            if(Load){
                Point+=Flat(Load->At-FMath::Lerp(Boot,Knee,.58))*.57;
                Flux=FMath::Abs(double(Load->Flux));
                Relative=Flat(Load->Relative);
            }else Relative=Flat(Unit.PilotV);
            Axis=Rig.Tibia[Leg].GetRotation().GetForwardVector().GetSafeNormal2D(1.e-5,Unit.Forward());
            const double Taper=Load?FMath::Clamp(.88-.31*double(Load->Wet),.53,.88):.71;
            Long=(Unit.FrameId==1?9.:Unit.FrameId==2?7.:8.2)*Taper;
            Wide=(Unit.FrameId==1?7.9:Unit.FrameId==2?5.7:6.2)*Taper;
            Radius=.5*(Long+Wide);
            if(!Offshore(Point))return;
            Point=Top(Sea,Point);
            Touch=Boot.Z<Point.Z+Radius*.8 && Knee.Z>Point.Z-Radius;
        }
        double Support(FVector Direction)const
        {
            const double A=Direction|Axis;
            const double B=Direction|(FVector::UpVector^Axis);
            return 1./FMath::Sqrt(FMath::Square(A/Long)+FMath::Square(B/Wide)+1.e-8);
        }
        // Sample the exact ellipse drawn by ShinRoll. Jets launched from the
        // submerged ankle pivot stay inside the armour until well behind it.
        // These low-priority strands cannot replace an impact or a weapon jet.
        int32 Cast(FHarbourFX& FX,const FSounding& Sea,const FSounding& Unit,int32 Leg,
                   FVector Path,double Energy,bool Decel)const
        {
            const bool Heavy=Unit.FrameId==1,Fast=Unit.FrameId==2;
            const int32 Cap=FX.Quality==2?35:FX.Quality==1?22:12;
            if(!Touch || FX.Jets.Num()>=Cap || FX.Grains.Num()>=FX.Limit*.61)return 0;
            const FVector Right=FVector::UpVector^Path;
            const double Side=(Right|Unit.Broadside())*(Leg?1.:-1.)>=0.?1.:-1.;
            const double H=FMath::Sqrt(FMath::Clamp(Energy,.26,1.32));
            const int32 Max=Decel?3:Heavy?5:Fast?3:4;
            const int32 Count=FMath::Min(Cap-FX.Jets.Num(),FX.Quality==2?Max:FX.Quality==1?Max-1:2);
            auto& R=FX.JetRNG;
            int32 Emitted=0;
            for(int32 J=0;J<Count;++J){
                const double T=(J+R.FRandRange(.08f,.92f))/Count;
                const double Yaw=Side*((Decel?-.17:.14)+T*(Heavy?1.51:Fast?1.22:1.37));
                const FVector Bearing=Path*FMath::Cos(Yaw)+Right*FMath::Sin(Yaw);
                const FVector From=Point+Bearing*(Support(Bearing)*1.015);
                if(!Offshore(From))continue;
                // Outboard sheets peel away from the shoulder of the shin.
                // A heavy boot sheds a high heel. A fast leg flings it aft.
                const FVector Sweep=(Bearing+Right*(Side*.34)-Path*(T*(Fast?1.16:Decel?.21:.62))).GetSafeNormal();
                const double Speed=(Heavy?13.1:Fast?17.4:15.2)*H*R.FRandRange(.82f,1.13f);
                const double Rise=(Heavy?16.1:Fast?12.7:14.5)*H*R.FRandRange(.79f,1.09f)*
                    (.79+.21*FMath::Sin(PI*T));
                const double Time=FX.Now;
                auto& Jet=FX.Jets.AddDefaulted_GetRef();
                Jet.Mode=ETransfer::Stride;
                Jet.Origin=Top(Sea,From)-FVector(0,0,.097);
                Jet.Velocity=Sweep*Speed+Path*(FMath::Min(Unit.PilotV.Size2D(),37.)*(Decel?.39:.22))+FVector(0,0,Rise);
                Jet.Slip=FVector::UpVector^Sweep;
                Jet.Wind=FX.Air*.21;
                Jet.Born=Time;
                Jet.Delay=.095*T+.019*R.FRand();
                Jet.Life=FMath::Clamp(2.*Rise/G+.34,.88,4.1);
                Jet.Tail=(Fast?.212:.291)*R.FRandRange(.81f,1.16f);
                Jet.Radius=(Heavy?1.31:Fast?.89:1.09)*H*R.FRandRange(.72f,1.17f);
                Jet.Seed=R.FRandRange(0.f,47.f);
                Jet.Curl=Side*R.FRandRange(.52f,1.36f);
                Jet.Drag=R.FRandRange(.36f,.48f);
                Jet.Weight=.21*H;
                ++Emitted;++FX.Stats.Splits;
            }
            return Emitted;
        }
    };
}

bool FHarbourFX::RunningStep(const FSounding& Sea,const FSounding& Unit,FVector Point,double Strength)
{
    using namespace AirWater;
    auto& Drive=Running[Unit.FrameId];
    if(!StrideFX || Drive.Stamp!=Now)return false;
    const int32 Leg=Drive.TakeFoot(Unit,Point);
    if(Leg<0)return false;
    const FShinStrike Shore(Sea,Unit,Leg);
    // The foot switch closes on the sea floor. Release at the intersection
    // of the same tibia with the moving surface, never out of a dry limb.
    const bool Heavy=Unit.FrameId==1,Fast=Unit.FrameId==2;
    const double Sign=Leg?1.:-1.;
    const FVector Out=Unit.Broadside()*Sign;
    const double Q=Shore.Flux/(Shore.Flux+392.);
    const double Loaded=FMath::Clamp(Strength*(.54+.25*Drive.Load+.24*Q+.12*Drive.Check)*
        (Heavy?1.19:Fast?.914:1.)*(1.+.13*Sign*Drive.Side),.21,1.51);
    if(Shore.Touch){
        const FVector Lead=(Drive.Heading+Out*(Heavy?.38:Fast?.58:.49)).GetSafeNormal2D(1.e-6,Drive.Heading);
        const FVector Roll=(Out-Drive.Heading*(Fast?1.13:Heavy?.26:.63)).GetSafeNormal2D(1.e-6,Out);
        const FVector Carry=Flat(Unit.PilotV)*.38+Shore.Relative.GetClampedToMaxSize(22.)*.37;
        const double Radius=Shore.Radius;
        Drive.Packets+=Shore.Cast(*this,Sea,Unit,Leg,Drive.Heading,Loaded,false);
        // Replaces, rather than stacks with, the two normal walking plumes.
        // A broad front absorbs the load. The trailing lip curls outboard.
        Displace(Sea,Shore.Point,Lead,Loaded,Radius*1.13,Heavy?3.97:Fast?2.36:3.12,EWash::Impact,Carry);
        Displace(Sea,Shore.Point,Roll,Loaded*(Fast?.76:.59),Radius*1.10,
            Fast?1.49:2.28,EWash::Slide,Carry*.41);
        Foam(Shore.Point,Roll,Radius*.96,1.86,6.7+Drive.Speed*.125,Heavy?2.16:1.63,1.64,.42);
    }
    if(Verbose){
        UE_LOG(LogTemp,Display,TEXT("SEAFX stridehit t=%.5f id=%d count=%d strides=%d step=%d leg=%d contact=%d surface=%d speed=%.4f flux=%.4f power=%.5f px=%.3f py=%.3f pz=%.3f attack=%d"),
            Now,Unit.FrameId,Drive.Hits,Drive.Strides,Unit.StepIndex,Leg,int32(Unit.Physics.Feet[Leg].Down()),
            int32(Shore.Touch),Drive.Speed,Shore.Flux,Loaded,Shore.Point.X,Shore.Point.Y,Shore.Point.Z,int32(Drive.Attacking));
    }
    return true;
}

void FHarbourFX::HammerPass(const FSounding& Sea,const FSounding& Unit,double Dt)
{
    using namespace AirWater;
    auto& Rim=TowHammer;
    Rim.Update(Sea,Unit,Running[1],Now,Dt);
    if(Rim.Stamp!=Now)return;
    if(Rim.Skim && Offshore(Rim.PendingAt)){
        // This is the light, clipped leading edge outside the strike centre.
        // Never add a second gameplay splash, broad weapon burst or decal.
        const FVector At=Top(Sea,Rim.PendingAt);
        const FVector Tangent=FVector::UpVector^Rim.PendingAxis;
        const FVector Push=Rim.PendingAxis*FMath::Clamp(.38*Rim.SpeedM,4.,14.);
        Displace(Sea,At,Rim.PendingAxis,Rim.Size,1.68,1.41,EWash::Slide,Push);
        Foam(At,Rim.PendingAxis,1.46,1.91,6.3,1.07,.81,.29);
        const int32 Count=Quality==2?9:Quality==1?6:3;
        for(int32 J=0;J<Count && Grains.Num()<Limit*.61;++J){
            const double Row=(J+WaterRNG.FRand())/Count*2.-1.;
            const FVector Place=Top(Sea,At+Tangent*Row)+FVector(0.,0.,.119);
            const FVector V=Push*.76+Tangent*(Row*8.2)+FVector(0,0,(4.1+Rim.Size*19.3)*(1.-.39*Row*Row));
            if(J%3==1)Grain(EGrain::Brine,Place,V,.61,1.31,1.74,0.,FLinearColor(.81f,.86f,.91f,.29f));
            else Grain(EGrain::Drop,Place,V,.12,1.52,.642,0.,FoamTone);
        }
    }
    // Finite beads leave the actual wet faces during the first part of the
    // lift. Their position no longer follows the tool once released.
    if(Rim.Touch || Rim.Film<.046 || Rim.Aired>.21 || Now<Rim.QuietUntil)Rim.NextDrip=-10.;
    if(Rim.NextDrip>=0. && Now>=Rim.NextDrip){
        Rim.NextDrip+=.052;
        const int32 Count=Quality==2?5:Quality==1?3:2;
        for(int32 J=0;J<Count && Grains.Num()<Limit*.59;++J){
            const int32 Slot=J*4/(Count-1);
            const FVector P=Rim.Ends[Slot];
            const double Lift=P.Z-OceanState::Height(Sea,P);
            if(Lift<.061 || Lift>22.7 || !Offshore(P))continue;
            const FVector Carry=Rim.Speed[Slot].GetClampedToMaxSize(20.5);
            const FVector V=Carry*WaterRNG.FRandRange(.29f,.51f)+FVector(0,0,-2.13);
            Grain(EGrain::Drop,P,V,(.051+.112*Rim.Film)*WaterRNG.FRandRange(.76f,1.36f),
                FMath::Min(3.87,1.47+.098*Lift),.48,0.,FoamTone);
            if((J==0 || J==Count-1) && Rim.Film>.26)
                Grain(EGrain::Brine,P,V*.38,.37,.73,1.49,0.,FLinearColor(.82f,.87f,.91f,.22f));
            ++Rim.Drips;
        }
    }
    if(Verbose && (Rim.Release || Rim.Skim || Now>=Rim.TraceTime)){
        Rim.TraceTime=Now+.095;
        const FVector Head=Unit.Physics.Machine.HammerFace;
        UE_LOG(LogTemp,Display,TEXT("SEAFX hammer t=%.5f id=1 center=%.5f face=%.5f depth=%.5f wet=%.5f pressure=%.5f speed=%.4f roll=%d lift=%.5f emit=%d exit=%d drips=%d skim=%d edge=%d"),
            Now,Rim.BossHeight,Head.Z-OceanState::Height(Sea,Head),Rim.Depth,Unit.Physics.MechWater.EdgeWet,
            Rim.Skim?Rim.Size:0.,Rim.SpeedM,int32(Rim.Roll),Rim.Rise,
            int32(Rim.Release),Rim.Exits,Rim.Drips,int32(Rim.Skim),Rim.Skims);
    }
}

void FHarbourFX::RunningPass(const FSounding& Sea,const FSounding& Unit,double Dt)
{
    using namespace AirWater;
    if(!StrideFX)return;
    auto& Drive=Running[Unit.FrameId];
    if(Drive.Stamp!=Now)return;
    if(Unit.FrameId==1)HammerPass(Sea,Unit,Dt);
    const auto& P=Unit.Physics;
    const auto& Motion=P.Motion;
    if(Drive.Arrived<Drive.Vented){
        for(auto& Event:Drive.Gas){
            if(Event.Time<0. || Event.Time>Now)continue;
            Event.Time=-1.;
            ++Drive.Arrived;
            if(!Offshore(Event.At))continue;
            const FVector Clear=Top(Sea,Event.At);
            const double Work=Event.Strength;
            Foam(Clear,Event.Axis,Event.Radius,3.47,1.7+1.88*Work,Event.Radius*.49,1.18,.13+.31*Work);
            if(Work>.31){
                const FVector Vent=Event.Axis*(3.+Work*4.)+FVector(0,0,1.04+4.13*Work);
                Displace(Sea,Clear,Event.Axis,.48*Work,Event.Radius*.79,2.4,EWash::Slide,Vent);
                Grain(EGrain::Brine,Clear+FVector(0,0,.24),Vent,Event.Radius*.316,.78,1.43,0.,
                    FLinearColor(.81f,.86f,.90f,.24f));
            }
        }
    }
    const bool Arrest=Drive.Pulse==FRunningWake::Arrest;
    const bool Slide=Drive.Pulse==FRunningWake::Skid;
    const bool Live=Drive.Pulse!=FRunningWake::None;
    const bool Heavy=Unit.FrameId==1,Fast=Unit.FrameId==2;
    int32 Touch=0;
    if(!Drive.Recovery && (Live || Drive.Load>.057 || Drive.Check>.046)){
        for(int32 I=0;I<2;++I){
            const FShinStrike Shore(Sea,Unit,I);
            if(!Shore.Touch){Drive.Travel[I]=0.;continue;}
            ++Touch;
            const double Sign=I?1.:-1.;
            const FVector Out=Unit.Broadside()*Sign;
            const double Braced=P.Feet[I].Down()?1.:.51;
            if(Live){
                // Roll over the old heading on a reversal. On a short dash
                // the aft fan opens only after measured forward travel.
                const FVector Axis=Arrest?Drive.Inertia:Slide?Unit.DashVec.GetSafeNormal2D(1.e-5,Drive.Heading):Drive.Heading;
                const FVector Fan=(Out*.78+Axis*(Arrest?.85:Slide?-.91:-.63)).GetSafeNormal2D(1.e-5,Out);
                const double Amp=FMath::Clamp((Arrest?.93:Slide?.74:.49)*Braced*(Heavy?1.15:Fast?.93:1.)*
                    (1.+.21*Sign*Drive.Side),.12,1.16);
                const FVector Inflow=Axis*(FMath::Min(Drive.Speed,31.)*(Arrest?.7:-.29));
                if(Arrest || Slide)Drive.Packets+=Shore.Cast(*this,Sea,Unit,I,Axis,Amp,true);
                Displace(Sea,Shore.Point,Fan,Amp,Shore.Radius*1.11,Arrest?2.48:1.78,EWash::Slide,Inflow);
                Foam(Shore.Point,Fan,Shore.Radius,Arrest?2.12:1.72,7.62+Drive.Speed*.09,2.16,1.31,.47);
            }
            // Integrate travel, not ticks. A planted leg has no continuous
            // spray source until the shin actually displaces the surface.
            const double Flow=FMath::Min(76.,Shore.Relative.Size2D());
            const double Transit=FMath::Clamp((Flow-3.8)*.021,.0,1.);
            const double Rate=(.31+.3*Quality)*Transit*(Drive.Load+.36*Drive.Check)*
                (1.+.25*Sign*Drive.Side)*(1.+.24*Drive.Plant[I]);
            Drive.Travel[I]+=Rate*Flow*Dt;
            const double Pitch=Fast?1.68:Heavy?2.16:1.94;
            const int32 Count=FMath::FloorToInt32(Drive.Travel[I]/Pitch);
            Drive.Travel[I]-=Count*Pitch;
            if(!Count || Grains.Num()>=Limit*.6)continue;
            const FVector Direction=Shore.Relative.GetSafeNormal2D(1.e-5,Drive.Heading);
            const FVector Along=(Direction*.36+Out-.28*Drive.Heading).GetSafeNormal2D(1.e-5,Out);
            for(int32 K=0;K<FMath::Min(Count,4);++K){
                const double Fraction=(K+WaterRNG.FRand())/Count;
                const FVector Source=Top(Sea,Shore.Point+Along*(Shore.Support(Along)*WaterRNG.FRandRange(.96f,1.15f))-
                    Direction*(Fraction*FMath::Min(3.7,Flow*Dt)))+FVector(0,0,.23);
                const double Rise=WaterRNG.FRandRange(4.4f,9.3f)*(.85+.28*Drive.Load);
                const FVector FlowV=Along*WaterRNG.FRandRange(4.6f,11.2f)+Direction*(.164*Flow)+FVector(0,0,Rise);
                Grain(EGrain::Brine,Source,FlowV,WaterRNG.FRandRange(.18f,Heavy?.56f:.43f),1.28,1.36,0.,
                    FLinearColor(.8f,.84f,.9f,.35f));
                ++Drive.FootJets;
            }
        }
    }else Drive.Travel[0]=Drive.Travel[1]=0.;
    Drive.Missed+=Drive.Unclaimed;
    if(Live && Touch>0)++Drive.Cross;
    if(Verbose && (Live || Drive.Unclaimed || Now>=Drive.TraceTime)){
        Drive.TraceTime=Now+.095;
        UE_LOG(LogTemp,Display,TEXT("SEAFX stride t=%.5f id=%d run=%.5f brake=%.5f lean=%.5f bank=%.5f speed=%.4f dash=%.5f down=%.5f recovery=%d d0=%d d1=%d attack=%d step=%d strides=%d hits=%d lost=%d pulse=%d starts=%d stops=%d slides=%d surf=%d wet=%d jets=%d packets=%d vapour=%d vent0=%d vent1=%d rpm0=%.3f rpm1=%.3f pressure=%.5f out0=%.5f out1=%.5f load=%.5f decel=%.5f drowned=%d surfaced=%d deepest=%.4f"),
            Now,Unit.FrameId,Motion.Run,Motion.RunBrake,Motion.RunLean,Motion.RunBank,Drive.Speed,Unit.Dash,Motion.Down,
            int32(Drive.Recovery),int32(P.Feet[0].Down()),int32(P.Feet[1].Down()),int32(Drive.Attacking),
            Unit.StepIndex,Drive.Strides,Drive.Hits,Drive.Missed,int32(Drive.Pulse),Drive.Starts,Drive.Stops,Drive.Slides,
            Touch,Drive.Cross,Drive.FootJets,Drive.Packets,Drive.Condensate,Drive.Exits[0],Drive.Exits[1],Unit.Engine.RPM[0],Unit.Engine.RPM[1],
            Unit.Engine.Pressure,Drive.Nozzle[0],Drive.Nozzle[1],Drive.Load,Drive.Check,Drive.Vented,Drive.Arrived,Drive.MaxDepth);
    }
}

void FHarbourFX::Events(const FTideStage& Stage,const FSounding& S)
{
    using namespace AirWater;
    const FHarbourActors Actors(Stage,S);
    DirectEvent=true;
    for(const FCue& C:S.Cues){
        const FSounding& Owner=Actors.OperatorFor(C,S);
        const FSounding& Enemy=Actors.CreatureFor(C,S);
        const auto& M=Owner.Physics.Machine;
        const auto& A=Enemy.Physics.Animal;
        const int32 Id=Owner.FrameId;
        if(Id<0 || Id>=BodiesPerSide || (C.Weapon==2 && (C.Tube<0 || C.Tube>=FMachine::Ports(Id))))continue;
        const int32 Tube=FMath::Clamp(C.Tube,0,FMachine::Ports(Id)-1);
        const auto& Shot=Owner.Physics.Round(Tube);
        auto& History=Tools[Id];
        const FVector Hammer=History.PreviousWeapon<0?Owner.Forward():(M.Knuckles-History.FistPoint).GetSafeNormal(1.e-7,Owner.Forward());
        const FVector Cut=History.PreviousWeapon!=1?Owner.Forward():(M.CutTip-History.BladePoint).GetSafeNormal(1.e-7,Owner.Forward());
        const FVector P=C.At;
        const double Size=FMath::Clamp(double(C.Size),.04,2.36);
        // Classify by the source at physical contact, even when switching
        // weapons, hitting another target, or firing a delayed tube.
        const bool Rail=C.Weapon==2;
        const bool Slice=C.Weapon==1 && Id!=1;
        const bool Pile=C.Weapon==1 && Id==1;
        const FVector D=C.Direction.GetSafeNormal(1.e-7,Rail?Shot.Velocity.GetSafeNormal():Slice?Cut:Hammer);
        switch(C.Kind){
        case EBeat::Step:
        {
            if(RunningStep(S,Owner,P,Size))break;
            const FVector Lead=Owner.PilotV.GetSafeNormal2D(1.e-7,Owner.Forward());
            const double Mass=Owner.FrameId==1?1.18:Owner.FrameId==2?.86:1.;
            Spout(S,P,Lead,Size*.82*Mass,5.43,4.7);
            Spout(S,P,-Lead,Size*.41*Mass,4.85,2.6);
            break;
        }
        case EBeat::Brace:
            for(int32 I=0;I<2;++I){
                const FVector At=M.Ankle[I].GetLocation();
                Spout(S,At,Owner.Broadside()*(I?1.:-1.),Size*.62,5.2,3.04);
            }
            if(Size>1.11)Hit(P,C.Normal,-Owner.Forward(),.75,EStock::Steel);
            break;
        case EBeat::Crash:
        case EBeat::Hurt:
        {
            EStock Surface=EStock::Armour;
            if(C.Kind==EBeat::Hurt)Surface=EStock::Steel;
            else if(C.Surface==ContactSurface::Shore)Surface=EStock::Stone;
            else if(C.Surface==ContactSurface::Gate)Surface=P.Z>6.?EStock::Machinery:EStock::Stone;
            else if(C.Surface==ContactSurface::Ferry)Surface=EStock::Steel;
            else if(C.Surface>=0 && C.Surface<A.Num && A.Id){
                const FString Name=A.Id[C.Surface].ToString();
                if(Enemy.BeastId==2)Surface=EStock::Shell;
                if(Name.Contains(TEXT("Fin")) || Name.Contains(TEXT("Fluke")) || Name.Contains(TEXT("Maw")) ||
                     (Enemy.BeastId==1 && (Name.StartsWith(TEXT("Tail")) || Name.StartsWith(TEXT("Neck")))))Surface=EStock::Hide;
            }
            const FVector Dir=C.Kind==EBeat::Hurt?C.Direction.GetSafeNormal(1.e-6,-Owner.Forward()):D;
            const bool Secondary=Rail && Id==1 && FVector::DistSquared(Shot.At,P)>2.89;
            const double Gap=P.Z-OceanState::Height(S,P);
            const bool BodyHit=C.Surface==ContactSurface::Ferry && C.Kind==EBeat::Crash && C.Weapon<0;
            // A submerged ram still transfers its full wet impulse below.
            // Do not send buried hot fragments through the air-side emitter.
            const double Exposure=FerryContactFilm::DryFraction(BodyHit || (C.Kind==EBeat::Hurt && C.Weapon<0),Gap);
            Hit(P,C.Normal,Dir,Size*(Pile?1.15:Secondary?.54:1.)*Exposure,Surface,Rail && !Secondary,Slice);
            if(Pile && C.Kind==EBeat::Crash){
                const FVector Out=C.Normal.GetSafeNormal(1.e-6,-Dir);
                const FVector Across=(Out^FVector::UpVector).GetSafeNormal(1.e-6,Owner.Broadside());
                for(int32 Sign:{-1,1}){
                    Puff(P+Out*.67,Out*8.+Across*(11.*Sign),2.71,.44,Surface==EStock::Stone);
                }
                const FVector Back=M.HammerFace-M.HammerAxis*9.5;
                if(Back.Z>.61)Puff(Back,-M.HammerAxis*8.+FVector(0,0,3.11),1.34,.39);
                History.RamCool=.22;
            }
            const bool ShipRam=BodyHit && Size>.78 && Stage.Boat.Frame;
            if(C.Surface==ContactSurface::Ferry && Stage.Boat.Frame){
                const auto T=Stage.Boat.Frame->GetComponentTransform();
                const FTransform Accepted(T.GetRotation(),T.GetLocation()*.01);
                FVector Scar;
                const bool Welded=UndertowWake::Attach(S.Region,Accepted,P,C.Normal,Scar);
                if(Welded){
                    SteamAt=Scar;
                    ShellShock=FMath::Max(ShellShock,Size);
                }
                if(InspectFerry)UE_LOG(LogTemp,Display,TEXT("FERRYFX hit t=%.5f r=%d welded=%d offset=%.6f x=%.4f y=%.4f z=%.4f ox=%.4f oy=%.4f oz=%.4f weapon=%d"),
                    Now,S.Region,int32(Welded),FVector::Distance(Accepted.TransformPosition(Scar),P),
                    Scar.X,Scar.Y,Scar.Z,P.X,P.Y,P.Z,C.Weapon);
                // One wet-side response per physical ram. The opposite
                // pontoon only rolls water as it bears on the local current.
                if(ShipRam && Welded){
                    const UndertowWake::FTransferPair Split(Scar.Y,Quality);
                    const double X=FMath::Clamp(Scar.X,-28.84,29.12);
                    const double Fore=FMath::SmoothStep(19.4,29.1,FMath::Abs(X))*(X<0.?-1.:1.);
                    const double Coupled=FMath::Clamp(Size*(.73+.19*FMath::Abs(C.Normal|Dir)),.0,1.18);
                    for(int32 Bank:{1,-1}){
                        const double Side=Split.Sign*Bank;
                        const double Share=Split.Share(Bank>0);
                        const int32 Lanes=Split.Lanes(Bank>0);
                        const auto Edge=UndertowWake::SideAt(S,Accepted,X,Side);
                        const int32 Which=Side<0.?0:1;
                        const UndertowWake::FSlap IncomingPulse{X,Now,Coupled*Edge.Wet,Share};
                        if(FerryContactFilm::Remember(FerrySide[Which],IncomingPulse))FerrySide[Which]=IncomingPulse;
                        const double Energy=IncomingPulse.Load;
                        if(InspectFerry)UE_LOG(LogTemp,Display,TEXT("FERRY_BANK t=%.5f r=%d i=%d primary=%d x=%.4f wet=%.5f power=%.5f residual=%.5f share=%.5f lanes=%d"),
                            Now,S.Region,Which,int32(Bank>0),X,Edge.Wet,Energy,Edge.Residual,Share,Lanes);
                        if(!Lanes || Energy<.09)continue;
                        const FVector Face=Accepted.GetRotation().RotateVector(FVector(.94*Fore,Side,0.)).GetSafeNormal2D();
                        const FVector Relative=ShipV-OceanState::Current(S,Edge.Point);
                        const FVector Airborne=Face*FMath::Max(.0,Relative|Face)+
                            FVector::VectorPlaneProject(Flat(Relative),Face)*.64-Dir*3.1;
                        UndertowSpill::Throw(*this,S,ETransfer::Ram,Edge.Point,Face,.79*Energy*(.66+.34*Share),3.38+1.79*Share,Airborne,Lanes);
                        Displace(S,Edge.Point,Face,.72*Energy*Share,1.37+.99*Share,1.77,EWash::Slide,Airborne);
                    }
                }
            }
            if(!ShipRam && Gap<8. && Gap> -10.){
                Spout(S,P,C.Normal.GetSafeNormal2D(1.e-7,-Dir),Size*FMath::Clamp((10.-Gap)*.081,.12,1.),Rail?1.2:3.7,3.46,Rail);
            }
            if(Verbose && C.Kind==EBeat::Crash)UE_LOG(LogTemp,Display,TEXT("ARM_FX hit frame=%d tube=%d t=%.5f weapon=%d surface=%d strength=%.4f"),
                Id,Tube,Now,C.Weapon,C.Surface,Size);
            if(Verbose)UE_LOG(LogTemp,Display,TEXT("SEAFX hit px=%.2f py=%.2f pz=%.2f face=%d stock=%d energy=%.3f rail=%d slice=%d cos=%.3f emitter=%d creature=%d"),
                P.X,P.Y,P.Z,C.Surface,int32(Surface),Size,int32(Rail),int32(Slice),(C.Normal|Dir),C.Emitter,C.Creature);
            break;
        }
        case EBeat::Launch:
            ++Stats.Casts;
            if(Verbose)UE_LOG(LogTemp,Display,TEXT("ARM_FX cast frame=%d t=%.5f socketDelta=%.3f"),Id,Now,FVector::Distance(P,M.Socket));
            if(Id==1)Puff(P,-Owner.Broadside()*11.+FVector(0,0,2.3),1.92,.47);
            if(Id==2)Grain(EGrain::Arc,P,Owner.Forward()*4.,1.48,.11,.1,3.68,FLinearColor(.37f,.81f,.97f,.79f));
            for(int32 I=0;I<(Id==1?8:4);++I)Puff(P,UnitFan(WaterRNG,C.Direction.GetSafeNormal(1.e-5,(Owner.Physics.Line.Hook-P).GetSafeNormal(1.e-5,Owner.Forward())),1.03)*12.,
                .72+WaterRNG.FRand(),.31);
            break;
        case EBeat::Catch:
            Hit(P,C.Normal,C.Direction.GetSafeNormal(1.e-4,(P-M.Socket).GetSafeNormal()),(Id==1?.74:Id==2?.34:.58)*Size,EStock::Cable);
            if(P.Z<3.)Spout(S,P,P-M.Socket,.52,1.27,2.21);
            break;
        case EBeat::Snapped:
            if(Owner.Physics.Line.Live && Owner.Physics.Line.Load>.21)Hit(P,M.Socket-Owner.Physics.Line.Hook,Owner.Physics.Line.Hook-M.Socket,.41,EStock::Cable);
            break;
        case EBeat::Dive:
            for(int32 Side:{-1,1})Spout(S,P,FRotator(0,Enemy.FoeYaw+84.*Side,0).Vector(),.8*Size,17.,2.28);
            break;
        case EBeat::Splash:
            if(Size<=.43)break; // distant thunder carries a quiet audio cue here
            if(Rail){
                auto& Path=History.Shot[Tube];
                if(Path.Fired>-1.)Path.Add(P,Now);
                Path.Entry=Now;Path.Submerged=true;
                if(Id==1){
                    // The entry cavity is distinct from the delayed underwater burst.
                    Displace(S,P,D,.64*Size,1.03,2.83,EWash::Cavitate,D*9.6);
                    Foam(P,D,.74,4.26,8.6,1.1,1.43,.71);
                }else if(Id==0){
                    Spout(S,P,D,.86*Size,.46,1.84,true);
                    Foam(P,D,.49,3.75,11.3,.79,1.43,.68);
                }else{
                    Spout(S,P,D,1.3*Size,1.14,3.73,true);
                    Spout(S,P,-D,.96*Size,1.8,2.38,true);
                    Foam(P,D,.89,5.9,21.,1.85,2.3,.87);
                }
                if(Verbose)UE_LOG(LogTemp,Display,TEXT("ARM_FX entry frame=%d tube=%d t=%.5f fromLaunch=%.4f"),Id,Tube,Now,Now-Path.Fired);
            }else if(C.Surface==ContactSurface::Water){
                if(Slice || Pile){
                    if(Pile && StrideFX)TowHammer.Cancel(Now);
                    // WetContact admits one true downstroke per crossing.
                    // Follow the actual cut direction, or the hammer chord.
                    const FVector Lead=Pile?M.HammerAxis:D;
                    const double Resistance=FMath::Clamp(double(Owner.Physics.MechWater.EdgeLoad),.0,1.);
                    UndertowSpill::Throw(*this,S,Pile?ETransfer::Pile:ETransfer::Cleave,P,
                        Lead.GetSafeNormal2D(1.e-6,Owner.Forward()),Size*(1.+.27*Resistance),
                        Pile?5.37:Id==2?7.26:8.37,D*23.);
                }else if(C.Weapon<0 && C.Direction.Z>.86 && A.Surfaced){
                    // The breach point can be sixty metres away from the
                    // simulated root. Use the first exposed surface point.
                    const FVector Face=FRotator(0,Enemy.FoeYaw,0).Vector();
                    const double Exit=FMath::Clamp(FMath::Abs(double(Enemy.Physics.VerticalSpeed))/52.,.0,1.);
                    const double Spread=Enemy.BeastId==1?9.9:14.41;
                    UndertowSpill::Throw(*this,S,ETransfer::Breakout,P,Face,
                        Size*(.76+.39*Exit),Spread,Enemy.FoeV);
                    for(int32 Side:{-1,1}){
                        const FVector Across=(FVector::UpVector^Face)*Side;
                        Displace(S,P,Across+Face*.21,.93*Size,Spread,2.78,EWash::Cavitate,Enemy.FoeV);
                    }
                }
                const double Radius=Slice?.82:Pile?4.28:C.Weapon==0?.71:2.76;
                Spout(S,P,D,Size,Radius,Slice?1.53:3.72,true);
                if(Pile)Spout(S,P,-D,.79*Size,4.31,2.17,false);
            }else{
                const FVector Face=FRotator(0,Enemy.FoeYaw,0).Vector();
                if(Enemy.Physics.VerticalSpeed< -2.f && FVector::Dist2D(P,Enemy.Foe)<6.){
                    const double Entry=FMath::Min(1.,-Enemy.Physics.VerticalSpeed/14.);
                    UndertowSpill::Throw(*this,S,ETransfer::Return,P,Face,Size*(.89+.32*Entry),
                        Enemy.BeastId==1?11.17:18.81,Enemy.FoeV);
                }
                for(int32 Side:{-1,1}){
                    const FVector Lateral=(FVector::UpVector^Face)*Side;
                    Spout(S,P,Lateral+Face*.16,Size*.91,Enemy.BeastId==1?9.5:15.2,2.53);
                    Spout(S,P+Face*12.,Lateral+Face*.83,Size*.64,7.41,1.71,true);
                }
            }
            break;
        case EBeat::Ring:
        case EBeat::Pulse:
        case EBeat::Dying:
        {
            const bool Pulse=C.Kind==EBeat::Pulse;
            const bool End=C.Kind==EBeat::Dying;
            const double Radius=Pulse?12.:End?24.:21.;
            for(int32 K=0;K<5;++K){
                const FVector Dir=Radial(K*1.25664+WaterRNG.FRand()*.28);
                Spout(S,P,Dir,Size*(Pulse?.97:End?1.17:.82),Radius,1.32);
            }
            if(Pulse){
                for(int32 I=0;I<2;++I)Puff(M.Elbow[I].GetLocation(),Owner.Broadside()*(I?11.:-11.)+FVector(0,0,5),1.83,.29);
            }
            break;
        }
        case EBeat::Discharge:
        {
            auto& Path=History.Shot[Tube];
            const FVector Bore=C.Direction.GetSafeNormal(1.e-6,Shot.Velocity.GetSafeNormal(1.e-6,M.Bore));
            Path.Clear();
            Path.Axis=Bore;Path.Base=P;Path.Fired=Now;Path.Live=true;
            Path.Add(P,Now-FMath::Min(.065,double(Shot.Elapsed)));
            const FVector U=(Bore^FVector::UpVector).GetSafeNormal(1.e-6,Owner.Broadside());
            const FVector V=Bore^U;
            const bool Triple=Id==0,Mortar=Id==1;
            const FLinearColor Ion=Triple?FLinearColor(.46f,.83f,.96f,.88f):
                Mortar?FLinearColor(1.f,.62f,.273f,.87f):FLinearColor(.63f,.81f,1.f,.85f);
            const int32 Num=Triple?9:Mortar?16:22;
            for(int32 I=0;I<Num;++I){
                const double Angle=I*2.39996+Tube;
                const FVector Side=U*FMath::Cos(Angle)+V*FMath::Sin(Angle);
                const FVector Exit=P+Side*(Triple?.52:Mortar?1.17:1.08);
                const FVector Jet=Bore*WaterRNG.FRandRange(27.f,Mortar?53.f:95.f)+Side*WaterRNG.FRandRange(4.f,18.f);
                Grain(Mortar?EGrain::Ember:EGrain::Arc,Exit,Jet,
                    (Triple?.048:.077)+.075*WaterRNG.FRand(),.061+.104*WaterRNG.FRand(),1.62,
                    Mortar?2.87:3.53,Ion);
                if((I&1)==0){
                    Puff(Exit+Bore*.35,Bore*(Mortar?11.:2.)+Side*(Mortar?12.:7.),
                        (Triple?.61:Mortar?1.32:.84)+WaterRNG.FRand()*.88,Mortar?.39:.24,Mortar);
                }
            }
            // Warm propellant, a three-port cold fan, or a very short rail flash.
            Grain(EGrain::Arc,P+Bore*(Mortar?1.92:.96),Bore*7.,Triple?1.23:Mortar?2.43:1.89,
                Mortar?.097:.062,.14,Triple?4.7:Mortar?6.8:9.3,Ion);
            const double Draft=P.Z-OceanState::Height(S,P);
            if(Draft<4.1 && Draft>-7. && Offshore(P))Spout(S,P,Bore,.41*Size,Mortar?2.36:.71,2.71,false);
            if(Verbose)UE_LOG(LogTemp,Display,TEXT("ARM_FX fire frame=%d tube=%d t=%.5f eventAt=(%.3f,%.3f,%.3f) errorMM=%.4f dir=%.5f strength=%.3f"),
                Id,Tube,Now,P.X,P.Y,P.Z,FVector::Distance(P,Shot.Origin)*1000.,Bore|M.Bore,Shot.Strength);
            break;
        }
        case EBeat::Implode:
        {
            // The blast may have hit a dry shell. Only a wetted or sufficiently
            // close event can drive the surface. Never re-emit collision damage.
            const double Height=P.Z-OceanState::Height(S,P);
            const bool Wet=Shot.Wet || C.Surface==ContactSurface::Water;
            const FVector Out=C.Normal.GetSafeNormal(1.e-6,-D);
            if(Wet || (Height<7. && Offshore(P))){
                const double Transfer=Wet?1.:FMath::Clamp(1.-Height/7.,.06,.89);
                const FVector Crown=Top(S,P);
                const FVector Axis=D.GetSafeNormal2D(1.e-6,Owner.Forward());
                if(Wet)UndertowSpill::Throw(*this,S,ETransfer::Pulse,Crown,Axis,
                    Transfer*Size,3.76,D*3.6);
                Displace(S,Crown,Axis,Transfer*Size*1.12,2.38,3.92,EWash::Pressure,D*6.4);
                Displace(S,Crown,-Axis,Transfer*Size*.87,3.27,2.88,EWash::Pressure,D*4.3);
                for(int32 I=0;I<5;++I){
                    const FVector Front=Radial(I*1.256637+Tube*.34);
                    Foam(Crown,Front,2.83,1.49,17.3,3.14,2.17,Transfer*.85);
                    Puff(Crown+Front*2.31+FVector(0,0,1.31),Front*6.48+FVector(0,0,11.),1.77,Transfer*.37);
                }
            }
            if(!Wet){
                for(int32 I=0;I<15;++I){
                    const FVector Fan=UnitFan(DustRNG,Out,2.78);
                    Puff(P+Fan*2.21,Fan*DustRNG.FRandRange(4.f,16.f)+FVector(0,0,4.6),2.13,.43,I%3!=0);
                    Grain(EGrain::Ember,P+Out*.61,Fan*DustRNG.FRandRange(15.f,43.f),.19,.43,1.2,4.6,
                        FLinearColor(1.f,.539f,.14f,.87f));
                }
                Grain(EGrain::Arc,P+Out*1.13,Out*6.,4.27,.146,.2,7.8,FLinearColor(1.f,.69f,.36f,.91f));
            }
            if(Verbose)UE_LOG(LogTemp,Display,TEXT("ARM_FX implode frame=%d tube=%d t=%.5f submerged=%.3f wet=%d depth=%.3f"),
                Id,Tube,Now,Shot.Submerged,int32(Wet),-Height);
            break;
        }
        case EBeat::Conduction:
        {
            const FVector Face=C.Normal.GetSafeNormal(1.e-6,(M.Socket-P).GetSafeNormal(1.e-6,-D));
            Grain(EGrain::Arc,P+Face*.17,Face,1.58,.09,.07,6.,FLinearColor(.38f,.73f,1.f,.86f));
            for(int32 I=0;I<13;++I){
                const FVector Fan=UnitFan(DustRNG,Face,2.23);
                Grain(EGrain::Arc,P+Face*.25,Fan*DustRNG.FRandRange(17.f,52.f),
                    DustRNG.FRandRange(.047f,.15f),.12,.65,3.89,FLinearColor(.38f,.68f,.96f,.88f));
            }
            if(FMath::Abs(P.Z-OceanState::Height(S,P))<2.1)Spout(S,P,Face,.32,.78,2.12,false);
            if(Verbose)UE_LOG(LogTemp,Display,TEXT("ARM_FX conduction frame=%d t=%.5f phase=%.3f hookDelta=%.3f"),
                Id,Now,Owner.Physics.PulsePhase,FVector::Distance(Owner.Physics.Line.Hook,P));
            break;
        }
        default:break;
        }
    }
    DirectEvent=false;
}

void FHarbourFX::Probe(const FSounding& S,int32 Index,FVector P,double Radius,UndertowFX::EContact Type,double Dt,
                        const FWaterPatch* Patch,double BladeLoad,const FSwimmer* SprayBody)
{
    using namespace AirWater;
    if(Index<0 || P.ContainsNaN() || Dt<=0.)return;
    if(!Tracks.IsValidIndex(Index))Tracks.SetNum(Index+1);
    auto& T=Tracks[Index];
    const double Level=P.Z>10.+Radius || P.Z< -10.-Radius?0.:OceanState::Height(S,P);
    const double Draft=P.Z-Level;
    auto* FloatFlow=Index<6?&FerryWater[Index]:nullptr;
    const double Wet=Patch?double(Patch->Wet):-1.;
    const double OldWet=T.WetFraction;
    T.WetFraction=Wet;
    if(!T.Seen || FVector::DistSquared(T.At,P)>FMath::Square(6.+Dt*520.)){
        T=FTrack();T.Seen=true;T.At=P;T.Draft=Draft;T.WetFraction=Wet;
        if(FloatFlow)FloatFlow->Sample(FerryAxis,Index,T.V,OceanState::Current(S,{P.X,P.Y,Level}),Level);
        return;
    }
    const FVector Velocity=(P-T.At)/Dt;
    const FVector Last=T.At;
    const double Earlier=T.Draft;
    const FVector Prior=T.V;
    T.Spill=FMath::Max(0.,T.Spill-Dt);
    T.V=FMath::Lerp(T.V,Velocity,1.-FMath::Exp(-Dt*16.));
    T.Cool=FMath::Max(0.,T.Cool-Dt);T.Hold=FMath::Max(0.,T.Hold-Dt);
    T.At=P;T.Draft=Draft;
    if(FloatFlow)FloatFlow->Sample(FerryAxis,Index,T.V,OceanState::Current(S,{P.X,P.Y,Level}),Level);
    const bool Bow=Type==EContact::Bow;
    const bool Prop=Type==EContact::Prop;
    const bool Leg=Type==EContact::Leg;
    const bool Wire=Type==EContact::Wire;
    const bool Hull=Type==EContact::Hull;
    // Deep trunk and fin-centre samples shed the same irregular sheet as the skin.
    const bool BrokenWake=Hull && SprayBody!=nullptr;
    const bool Tool=Type==EContact::Palm || Type==EContact::Edge || Type==EContact::Hook;
    const bool Creature=Type==EContact::Animal;
    const bool Striker=Type==EContact::Face;
    // Keep skin crossings for blades, ropes, fingertips and unmeasured
    // appendages. A partial volume can plough through a crest while both
    // its centre and the end of the bone stay on the same side of it.
    const double Q=Patch?FMath::Abs(double(Patch->Flux)):0.;
    const double Pressure=Q/(Q+478.);
    const double Volume=Patch?double(Patch->Displaced)/(double(Patch->Displaced)+137.):0.;
    const double Interface=Patch?4.*Wet*(1.-Wet):0.;
    const bool Exchange=Patch && OldWet>=0. && Q>81. && FMath::Abs(Wet-OldWet)>.0005;
    const bool Flood=Exchange && Patch->Flux>0.f && OldWet<.134 && Wet>=.134;
    const bool Emerge=Exchange && Patch->Flux<0.f && OldWet>=.119 && Wet<.119;
    if(Patch && Q>1.){
        ++Stats.LoadSamples;
        Stats.PeakFlux=FMath::Max(Stats.PeakFlux,Q);
    }
    const bool InBand=Interface>.027 && FMath::Abs(Draft)<Radius*1.88+2.;
    if(!Flood && !Emerge && !InBand){
        if(Draft>Radius+3. && Earlier>Radius+3. && T.Hold<=0.)return;
        if(Draft< -Radius-4. && Earlier< -Radius-4.){T.Hold=1.34;return;}
    }
    if(!Offshore(P))return;
    const bool Enter=Flood || (!Emerge && Earlier>0. && Draft<=0.);
    const bool Leave=Emerge || (!Flood && Earlier<=0. && Draft>0.);
    const double Speed=FloatFlow?FloatFlow->Through.Size():Velocity.Size();
    const FVector RelativeFlow=FloatFlow?FloatFlow->Through:
        InBand?FMath::Lerp(T.V,Patch->Relative,.44+.29*Pressure):T.V;
    const double Horizontal=FloatFlow?FloatFlow->Drive:RelativeFlow.Size2D();
    T.Travelled+=Dt*FMath::Min(12.,Horizontal);
    const double Vertical=FMath::Max(FMath::Abs(Draft-Earlier)/Dt,
        Flood || Emerge?FMath::Abs(Patch->Relative.Z)*.74+9.*Pressure:.0);
    const FVector Forward=FloatFlow?FloatFlow->Direction():RelativeFlow.GetSafeNormal2D(1.e-6,S.Forward());
    const FVector Side=FVector::UpVector^(FloatFlow?FloatFlow->Ahead:Forward);
    const double Touch=FMath::Max(1.-FMath::SmoothStep(.06,1.18,FMath::Abs(Draft)/Radius),
        InBand?Interface*(.46+.29*Volume+.25*Pressure):.0);
    if((Enter || Leave) && T.Cool<=0. && Vertical>1.4 && !Prop){
        const bool VolumeContact=Flood || Emerge;
        const FVector Anchor=VolumeContact?
            FVector(Patch->At.X,Patch->At.Y,Patch->Surface):
            FMath::Lerp(Last,P,FMath::Clamp(Earlier/(Earlier-Draft),0.,1.));
        if(VolumeContact)++Stats.Surfaces;
        const double Scale=Wire?.19:Leg?.73:Bow?.49:Type==EContact::Edge?.38:1.;
        const double Impulse=(.048*Vertical+.012*Speed)*Scale;
        const double Power=FMath::Clamp(Impulse+Pressure*(.33+.21*Volume)+.31*BladeLoad,.08,
            Creature?1.29:Patch?1.19:Striker?1.37:.93+.19*BladeLoad);
        if(Enter){
            ++Stats.Entry;
            if(Power>.12)Displace(S,Anchor,Forward,Power,Radius*.73,Leg?4.18:Tool?2.11:3.4,
                Tool?EWash::Cut:Bow?EWash::Bow:Striker || Vertical>11.?EWash::Cavitate:EWash::Impact,
                VolumeContact?Patch->Relative:FloatFlow?RelativeFlow:Velocity,Creature || Striker || Leg || FloatFlow || BrokenWake);
        }else{
            T.Hold=Tool?2.24:Wire?.72:3.26;
            if(!Wire)Displace(S,Anchor,-Forward,Power*.52,Radius*.71,2.57,EWash::Drain,FloatFlow?RelativeFlow:Velocity);
        }
        T.Cool=Wire?.31:Leg?.29:Bow?.42:.46;
    }
    if(Draft<0.)T.Hold=Wire?.71:Type==EContact::Edge?1.13:2.28;
    if(Touch>.05 && Horizontal>.9){
        const double Relative=FMath::Clamp(Horizontal/(Prop?6.:Bow?8.:Leg?27.:19.),.04,1.54);
        const double Scale=(Wire?.18:Leg?.89:Tool?.69:Creature?1.04:1.)*Touch*(1.+.21*Interface*Pressure+.23*BladeLoad);
        T.Load+=Dt*Relative*Scale*(Bow?12.:Prop?9.:Leg?8.:Hull?4.:5.);
        // Turn the outer lobe toward the water displaced by a planted foot.
        // A high tangential speed transfers momentum even without a crossing.
        const double Bend=FMath::Clamp(((Prior-T.V)|Side)/FMath::Max(Horizontal*Dt*3.,1.),-1.,1.);
        const bool Surface=Leg || Tool || Creature || Bow || Striker || (Hull && Radius<10.);
        if(Surface && T.Spill<=0. && (Horizontal>4.1 || (Bow && Horizontal>2.5)) && Touch>.22 && T.Cool<.19){
            const double Sign=FloatFlow?(Index%2?1.:-1.):FMath::Abs(Bend)>.32?(Bend>0.?1.:-1.):
                FMath::Cos(T.Flow+double(Index)*1.87)>0.?1.:-1.;
            const double Strength=FMath::Clamp(Relative*Scale*(.5+.43*FMath::Abs(Bend)),.085,1.14);
            const FVector Sweep=Side*Sign+Forward*(Bow?.27:Tool?.73:.54);
            const FVector At=P+Side*(Sign*Radius*.31)-Forward*(.17*Radius);
            if(Bow){
                Displace(S,At,Sweep,.78*Strength,Radius*.37,1.36,EWash::Bow,RelativeFlow);
            }else{
                Displace(S,At,Sweep,Strength*(Leg?1.17:1.),Radius*.49,Tool?1.32:1.81,
                         EWash::Slide,RelativeFlow);
            }
            T.Spill=FMath::Clamp((.34+Radius*.028)/(1.+.76*Relative),.116,.51);
            T.Flow+=2.67;
        }
        const double Busy=FMath::Clamp(double(Grains.Num())/FMath::Max(1,Limit),0.,1.);
        const double Rate=1.-.77*FMath::SmoothStep(.24,.66,Busy);
        T.Fan+=Dt*Relative*Scale*Rate*(Bow?77.:Prop?52.:Leg?43.:Creature?19.:19.);
        if(T.Load>1.){
            T.Load=FMath::Frac(T.Load);
            const double Width=Prop?2.38:Bow?1.73:Wire?.27:Radius*.47+.63;
            const double Power=FMath::Clamp(Relative*Scale,.12,1.);
            if(Bow){
                const FVector Out=Side*(Index%2?1.:-1.);
                Foam(P,Out-Forward*.32,Radius*.56,1.86,3.3+Relative*1.8,Width,3.96,.75*Power,true);
            }else if(Prop){
                Foam(P,FloatFlow?FloatFlow->Wake():-Forward,.58,2.38,3.51,Width,4.37,.68*Power,true);
            }else{
                Foam(P,FloatFlow?FloatFlow->Out:Forward,Radius*.73,3.78,5.8*Relative,Width,1.58+1.3*Power,.79*Power,FloatFlow || Creature || Striker || Leg || BrokenWake);
            }
        }
        const int32 Count=FMath::Min(10,FMath::FloorToInt32(T.Fan));
        T.Fan=FMath::Frac(T.Fan);
        for(int32 I=0;I<Count;++I){
            const double U=WaterRNG.FRand();
            const double Sign=FloatFlow?(Index%2?1.:-1.):U>.5?1.:-1.;
            const FVector Cast=Side*Sign;
            FVector At=FMath::Lerp(Last,P,WaterRNG.FRand())+Cast*(Radius*WaterRNG.FRandRange(.27f,.86f));
            At=Top(S,At)+FVector(0,0,.18);
            // Trace the central displacement and existing mist packets only.
            // The emitter count, timing, material and source relative speed stay intact.
            if(SprayBody && ((BrokenWake && Radius>=10.) || U>.81))
                At=FerryWetRim::Place(S,*SprayBody,At,Cast,Radius,3.55);
            if(FloatFlow)At=FerryWaterScreen::Outside(S,FerryScreenPose,*FloatFlow,Index,At);
            const FVector SprayAxis=FloatFlow&&Prop?FloatFlow->Wake()*4.:Forward*(Prop?-4.:2.);
            const FVector V=Cast*WaterRNG.FRandRange(1.f,7.f)*Relative+SprayAxis+
                FVector(0,0,(Prop?3.4:Bow?6.9:10.7)*Relative*(.41+.72*U));
            Grain(EGrain::Drop,At,V,.058+.134*U,.81+U*1.49,.38,0,FoamTone);
            if(U>.81)Puff(At,V*.82,.49+.32*Relative,.19*Scale);
        }
    }
    // A wet edge visibly sheds a finite sheet. Each sample carries its own
    // world position and velocity so sudden turns leave earlier water behind.
    if(!Prop && !Bow && T.Hold>0. && Draft>.14){
        const double Flow=Wire?.54:Striker?9.2:Tool?6.8:Leg?8.6:Creature?4.1:2.9;
        const double Load=FMath::Clamp(T.Hold,.0,1.);
        const FVector Carry=T.V.GetClampedToMaxSize(43.)*(Tool?.65:Leg?.46:.48);
        const double Cut=FMath::Min(Radius*(Hull?.43:Tool?.26:Leg?.37:.18),Draft*.74);
        const FVector Source=P-FVector(0.,0.,Cut);
        if(!Wire && Radius>.57 && Load>.11 && (T.V.Z>-.34*Speed || Draft>1.75)){
            const double Width=FMath::Clamp(Radius*.154,.13,1.34)*FMath::Sqrt(Load);
            T.Source=FRill{Source,Carry-FVector(0.,0.,2.22+.56*Radius),Now};
            if(!T.History.Num() || Now-T.History.Last().Born>.25)T.History.Reset();
            if(!T.History.Num() || Now-T.History.Last().Born>=.038){
                if(T.History.Num()>=8)T.History.RemoveAt(0,1,EAllowShrinking::No);
                T.History.Add(T.Source);
                T.Width=Width;
                ++Stats.Outflow;
            }
        }
        T.Drip+=Dt*Flow*Load*(1.+.017*FMath::Min(Speed,80.));
        while(T.Drip>=1.){
            T.Drip-=1.;
            const FVector R=Radial(WaterRNG.FRand()*UE_TWO_PI);
            const FVector At=FMath::Lerp(Last,P,WaterRNG.FRand())+R*(Radius*WaterRNG.FRandRange(.0f,.23f))-FVector(0,0,Cut);
            Grain(EGrain::Drop,At,Carry+R*1.11+FVector(0,0,-2.36),WaterRNG.FRandRange(.046f,.126f),3.4,.29,0,FoamTone);
            ++Stats.Drain;
        }
    }
}

void FHarbourFX::Follow(const FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace AirWater;
    const FTransform Boat=Stage.Boat.Frame?Stage.Boat.Frame->GetComponentTransform():FTransform::Identity;
    const FVector Ship=Boat.GetLocation()*.01;
    const FVector Axis=Boat.GetRotation().GetForwardVector();
    const FVector Port=Boat.GetRotation().GetRightVector();
    const bool NewShip=!Valid || FVector::DistSquared(LastShip,Ship)>FMath::Square(12.+Dt*96.);
    ShipV=NewShip?FVector::ZeroVector:FMath::Lerp(ShipV,(Ship-LastShip)/Dt,1.-FMath::Exp(-Dt*7.));
    LastShip=Ship;
    FerryAxis=Axis.GetSafeNormal2D(1.e-8,FVector::ForwardVector);
    if(NewShip){
        for(int32 I=0;I<6&&Tracks.IsValidIndex(I);I++)Tracks[I]=FTrack();
        BowFlow.Reset();
        for(auto& Side:FerrySide)Side={};
        ShellShock=0.;
    }
    // Read the accepted transform and current-frame speed before routing
    // the impact cue. Sparks stay at the original contact point.
    Events(Stage,S);
    auto Keel=[&](FVector Local){return Boat.TransformPosition(Local*100.)*.01;};
    for(int32 I=0;I<2;++I){
        Probe(S,I,Keel(UndertowWake::Local(I)),2.36,EContact::Bow,Dt);
        Probe(S,I+2,Keel(UndertowWake::Local(I+2)),2.32,EContact::Prop,Dt);
        Probe(S,I+4,Keel(UndertowWake::Local(I+4)),1.85,EContact::Hull,Dt);
    }
    if(BowFlow.Num()<5)BowFlow.SetNumZeroed(5);
    if(ShellShock>.05 && BowFlow.Num()>1){
        BowFlow[1]+=Dt*ShellShock*13.;
        while(BowFlow[1]>=1.){
            BowFlow[1]-=1.;
            const FVector Plume=Keel(SteamAt);
            const double Gap=Plume.Z-OceanState::Height(S,Plume);
            if(Gap>.12){
                Puff(Plume,Port*WaterRNG.FRandRange(-1.f,1.f)+FVector(0,0,4.8),1.65,.36,S.Shell<51);
            }else if(Gap> -2.8){
                const auto& Wash=FerryWater[SteamAt.Y<0.?0:1];
                Foam(Top(S,Plume),Wash.Wake(),.43,.88,1.35,.83,1.72,.29*ShellShock,true);
            }
        }
        ShellShock*=FMath::Exp(-Dt*(S.Shell<33?.37:1.24));
    }
    for(int32 I=0;I<2;++I){
        const auto& Stem=FerryWater[I];
        const auto& Stern=FerryWater[2+I];
        BowFlow[2+I]+=Dt*(.14+.32*FMath::Min(12.,Stem.Drive));
        const double Pass=Stern.Wash(Tracks[2+I].Draft,2.32);
        double& Tail=BowFlow[I?4:0];
        Tail+=Dt*FMath::Clamp((Pass-.46)*.43,0.,4.7);
        if(Tail>=1.){
            Tail=FMath::Frac(Tail);
            const double Power=FMath::SmoothStep(.46,3.9,Pass);
            Foam(Top(S,Tracks[2+I].At),Stern.Wake(),1.2,1.56,3.9,3.1,5.61,.49*Power,true);
        }
    }
    if(InspectFerry&&!OnTitle&&!InHangar){
        const auto& P=S.Physics;
        const FTransform Expected(FRotator(P.Pitch,P.HullYaw,P.Roll),{S.Boat.X,S.Boat.Y,P.Heave});
        const double D=FVector::Distance(Ship,Expected.GetLocation());
        const double Angle=FMath::RadiansToDegrees(Boat.GetRotation().AngularDistance(Expected.GetRotation()));
        double Error=0.;
        for(int32 I=0;I<6;I++){
            const auto& F=FerryWater[I];
            const auto& T=Tracks[I];
            Error=FMath::Max(Error,FVector::Distance(T.At,Expected.TransformPosition(UndertowWake::Local(I))));
            UE_LOG(LogTemp,Display,TEXT("FERRYFX sample t=%.6f i=%d vx=%.5f vy=%.5f vz=%.5f ux=%.5f uy=%.5f uz=%.5f along=%.5f cross=%.5f drive=%.5f slap=%.5f out=%.5f draft=%.5f"),
                Now,I,T.V.X,T.V.Y,T.V.Z,F.Water.X,F.Water.Y,F.Water.Z,F.Along,F.Cross,F.Drive,F.Slap,double(F.Wake()|F.Out),T.Draft);
        }
        UE_LOG(LogTemp,Display,TEXT("FERRYFX pose t=%.6f r=%d page=%d hp=%.2f flood=%.6f x=%.5f y=%.5f z=%.5f pitch=%.5f yaw=%.5f roll=%.5f centre=%.7f angle=%.7f stations=%.7f"),
            Now,S.Region,int32(S.Page),S.Shell,P.FloodTime,Ship.X,Ship.Y,Ship.Z,P.Pitch,P.HullYaw,P.Roll,D,Angle,Error);
    }

    if(!S.Physics.Ready || OnTitle)return;
    const FHarbourActors Actors(Stage,S);
    for(const auto* Unit:Actors.Operators){
        if(Unit && Unit->Physics.Ready && Unit->Health>0.f)FollowMachine(S,*Unit,Dt);
    }
    for(const auto* Body:Actors.Creatures){
        if(Body && !FHarbourActors::Submerged(*Body))FollowBody(S,*Body,Dt);
    }
}

void FHarbourFX::FollowBody(const FSounding& WorldState,const FSounding& S,double Dt)
{
    using namespace AirWater;
    const auto& A=S.Physics.Animal;
    const int32 Base=FirstBody+S.BeastId*BodyStride;
    Peel(*this,WorldState,S,Dt);
    // Every cluster is a world-space motion sample. In particular the fins
    // can exit, drain and re-enter while the main body remains submerged.
    if(A.Bind){
        for(int32 I=0;I<A.Num;++I){
            const double Length=(A.Bind->Tip[I]-A.Bind->Centre[I]).Size();
            const double Radius=FMath::Clamp(Length*.27,1.17,S.BeastId==1?3.7:5.1);
            const bool Large=I==0 || Length>11.;
            const FWaterPatch* Patch=ContactPatch(S.Physics.BeastWater,I);
            Probe(WorldState,Base+I,A.Landmark[I],Radius,EContact::Animal,Dt,Large?nullptr:Patch,0.,&A);
            if(Large){
                Probe(WorldState,Base+FAbyssBind::Capacity+I,A.Centre(I),I==0?17.1:Radius*1.67,EContact::Hull,Dt,Patch,0.,&A);
            }
        }
    }
    if(A.Num){
        const auto& Body=A.Link[0];
        const double Width=S.BeastId==0?13.9:S.BeastId==1?7.2:15.4;
        for(int32 I=0;I<2;++I){
            const FVector Sample=Body.TransformPosition({2.3,(I?1.:-1.)*Width,-6.5});
            Probe(WorldState,Base+2*FAbyssBind::Capacity+I,Sample,8.,EContact::Animal,Dt,nullptr,0.,&A);
        }
    }
}

namespace AirWater
{
    // A line can slip out against the motor or be stopped by an arrest.
    // Only physical turns pass wet stock over the mouth of the fairlead.
    template<typename DraftAt,typename LevelAt,typename CurrentAt,typename EmitDrop>
    static void ShedGuide(UndertowFX::FGuideFilm& Film,const FSounding& Unit,double Stamp,double Dt,
                          DraftAt Draft,LevelAt Level,CurrentAt Current,EmitDrop Emit)
    {
        const auto& Machine=Unit.Physics.Machine;
        const auto& Wire=Unit.Physics.Line;
        const auto& Seat=Wire.Shoe;
        if(Unit.Left!=0||!Wire.Live||!Seat.Set||Seat.Span<=1.25||Dt<=0.||Dt>.12){
            if(Film.Primed)Film={};
            return;
        }
        const int32 Id=Unit.FrameId;
        // Root sits at local z=-.24. The three authored front edges are
        // at -.8792, -.822 and -.805, including the guide's sliding saddle.
        const auto Axis=(Seat.In-Seat.Root).GetSafeNormal();
        const auto Lip=Seat.Root+Axis*(Id==0?.6392:Id==1?.582:.565);
        const double Stock=Wire.PaidOut;
        const double Travel=Stock-Film.Stock;
        const auto Shift=Lip-Film.Mouth;
        const bool Live=Film.Primed&&Stamp>=Film.Stamp&&Stamp-Film.Stamp<.175&&
            FMath::Abs(Travel)<=410.*Dt+.08&&Shift.SizeSquared()<FMath::Square(1.+Dt*295.);
        if(!Live)Film={};
        Film.Primed=true;Film.Mouth=Lip;Film.Stock=Stock;Film.Stamp=Stamp;
        constexpr double Pitch=2.;
        constexpr float Hold=3.8f;
        const auto Cell=[&](double Run){return FMath::Clamp(int32(Run/Pitch),0,UndertowFX::FGuideFilm::Cells-1);};
        for(auto& Age:Film.Wet)Age=FMath::Max(0.f,Age-float(Dt));
        // The existing water probes sample every second visible link. Link
        // indices migrate at a bend, so use the actual polyline arclength.
        constexpr int32 End=FSteelLine::Links;
        double Arc[End+1]{};
        auto Last=Seat.Root;
        for(int32 I=1;I<=End;++I){
            const auto Point=Wire.Exposed(I,Machine.Socket);
            Arc[I]=Arc[I-1]+FVector::Distance(Point,Last);Last=Point;
        }
        if(Arc[End]<1.)return;
        const double Surface=Level(Lip);
        if(Lip.Z<Surface)Film.Rinse=1.;
        else Film.Rinse=FMath::Max(0.,Film.Rinse-2.65*Dt);
        double Upper=Lip.Z-Surface,Previous=Stock;
        for(int32 I=2;I<=End;I+=2){
            const double Lower=I==End?Seat.Eye.Z-Level(Seat.Eye):Draft(I);
            const double Next=Stock*(1.-Arc[I]/Arc[End]);
            if(Upper<0.||Lower<0.){
                const double T=FMath::Abs(Upper)/FMath::Max(.00001,FMath::Abs(Upper)+FMath::Abs(Lower));
                const double Hit=FMath::Lerp(Previous,Next,T);
                const int32 Start=Cell(Lower<0.?Next:Hit),Finish=Cell(Upper<0.?Previous:Hit);
                for(int32 K=Start;K<=Finish;++K)Film.Wet[K]=Hold;
            }
            Previous=Next;Upper=Lower;
        }
        if(!Live||Lip.Z<Surface+.22||FMath::Abs(Travel)<.0001){
            Film.Budget=0.;return;
        }
        const double First=FMath::Min(Stock,Stock-Travel),After=FMath::Max(Stock,Stock-Travel);
        double Volume=0.;
        for(int32 K=Cell(First);K<=Cell(After);++K){
            const double WetRun=FMath::Max(0.,FMath::Min(After,Pitch*(K+1))-FMath::Max(First,Pitch*K));
            const double Coat=Film.Wet[K]/Hold;
            // Integrate the same loss per metre at every presentation rate.
            const double Retained=FMath::Exp(-.735*WetRun/Pitch);
            Volume+=(Pitch/1.47)*Coat*Coat*(1.-Retained*Retained);
            Film.Wet[K]*=float(Retained);
        }
        // The soaked wiper retains one small charge on emerging. It
        // cannot continue throwing water when only dry stock passes.
        const auto Flush=Film.Rinse*(1.-FMath::Exp(-.42*FMath::Abs(Travel)));
        Volume=FMath::Max(Volume,Flush*3.5);Film.Rinse-=Flush;
        if(Volume<=.00001){Film.Budget=0.;return;}
        const FVector Water=Current({Lip.X,Lip.Y,Surface})*FMath::Clamp(1.-(Lip.Z-Surface)*.2,0.,1.);
        const auto Relative=Shift/Dt-Water;
        const double Rate=Travel/Dt;
        const auto Run=Relative+Axis*Rate;
        const double Strip=FMath::Clamp(Run.Size()/40.,.0,1.);
        Film.Budget+=FMath::Min(56.*Dt,Volume*(.22+.28*Strip+.14*FMath::Clamp(double(Wire.Load),0.,1.)));
        if(Film.Budget<1.)return;
        // The drum rotates about its local Y spindle. Follow the winding
        // direction on that saddle rather than aiming at a distant tooth.
        const auto Spool=FCarriage(Unit).DrumAngle(Stock).Quaternion();
        const auto Axle=Machine.Elbow[0].TransformVectorNoScale(Spool.RotateVector(FVector::RightVector));
        const auto Mark=Machine.Elbow[0].TransformVectorNoScale(Spool.RotateVector(FVector::ForwardVector));
        const auto Side=(Axle^Axis).GetSafeNormal()*(Travel<0.?-1.:1.);
        const auto Across=(Axis^Side).GetSafeNormal();
        const auto Carry=Water+Relative.GetClampedToMaxSize(46.)*.92;
        const double Speed=FMath::Clamp(FMath::Abs(Rate)*.046,1.2,8.2);
        while(Film.Budget>=1.){
            Film.Budget-=1.;
            const auto Out=(Side+Across*(.57*(Mark|Axis)+.08*FMath::Sin(Film.Budget*4.3))).GetSafeNormal();
            const auto Point=Lip+Out*.53+Axis*.16;
            if(Point.Z<=Level(Point)+.10)continue;
            const auto V=Carry+Out*(2.15+Speed)+Axis*(Travel<0.?1.1:2.+Speed);
            Emit(Point,V,.067+.022*(Mark|Side));
        }
    }
}

void FHarbourFX::FollowMachine(const FSounding& WorldState,const FSounding& S,double Dt)
{
    using namespace AirWater;
    auto& History=Tools[S.FrameId];
    const int32 Base=FirstTool+S.FrameId*ToolStride-10;
    const auto& Hydro=S.Physics.MechWater;
    static_assert(ToolStride>=40,"Upper arm contacts overlap the next chassis");
    const auto& M=S.Physics.Machine;
    const auto& Frame=S.Frame();
    for(int32 I=0;I<2;++I){
        const auto& Ankle=M.Ankle[I];
        const FVector Foot=Ankle.GetLocation(),Knee=M.Tibia[I].GetLocation();
        const FVector Shin=FMath::Lerp(Foot,Knee,FMath::Clamp((0.-Foot.Z)/FMath::Max(1.,Knee.Z-Foot.Z),0.,1.));
        const double Footprint=FMath::Clamp(FMath::Sqrt(Frame.Mass/3260.),.78,1.29);
        Probe(WorldState,Base+10+I*4,Ankle.TransformPosition({3.05,0.,3.17}),5.12*Footprint,EContact::Leg,Dt,ContactPatch(Hydro,10+I));
        Probe(WorldState,Base+11+I*4,Shin,3.94*Footprint,EContact::Leg,Dt,ContactPatch(Hydro,8+I));
        Probe(WorldState,Base+12+I*4,Knee,4.47*Footprint,EContact::Hull,Dt);
        Probe(WorldState,Base+13+I*4,M.Elbow[I].GetLocation(),3.77*Footprint,EContact::Hull,Dt,ContactPatch(Hydro,4+I));
        if(const FWaterPatch* Upper=ContactPatch(Hydro,2+I))
            Probe(WorldState,Base+48+I,Upper->At,FMath::Clamp(double(Upper->Radius),2.41,6.74),EContact::Hull,Dt,Upper);
    }
    RunningPass(WorldState,S,Dt);
    Probe(WorldState,Base+18,M.Palm,3.74,EContact::Palm,Dt,ContactPatch(Hydro,6));
    Probe(WorldState,Base+19,M.Knuckles,4.03,EContact::Palm,Dt,ContactPatch(Hydro,7));
    Probe(WorldState,Base+20,M.Spine.GetLocation(),7.9,EContact::Hull,Dt,ContactPatch(Hydro,1));
    Probe(WorldState,Base+21,M.Chest.GetLocation(),10.3,EContact::Hull,Dt,ContactPatch(Hydro,0));
    // Sample the moving body at both forged tips, never on the space
    // separating them. The two end points come straight from articulation.
    const int32 Id=S.FrameId;
    const bool Active=S.Left==1 && !S.Switching();
    const bool Twin=Id==2;
    const bool Pile=Id==1;
    const double BladeLoad=Active?FMath::Clamp(.47*Hydro.EdgeWet+.79*Hydro.EdgeLoad,.0,1.):.0;
    if(BladeLoad>.002){
        ++Stats.EdgeWetSamples;
        Stats.PeakEdge=FMath::Max(Stats.PeakEdge,BladeLoad);
    }
    auto Park=[&](int32 Slot){if(Tracks.IsValidIndex(Base+Slot))Tracks[Base+Slot].Seen=false;};
    auto EdgeAt=[&](double U,bool Mate){
        if(!Twin)return FMath::Lerp(M.CutRoot,M.CutTip,U);
        const double D=32.*U;
        const double Bend=D<10.?-.13*D:D<20.?-1.3-.04*(D-10.):D<26.?-1.7+.8*(D-20.)/6.:
            D<29.?-.9+1.7*(D-26.)/3.:.8+3.2*(D-29.)/3.;
        const FVector Width=FTideMelee::Fork(D)-FMath::Lerp(FTideMelee::Fork(0.),FTideMelee::Fork(32.),U);
        const FVector Adjust=FTideFrame::BladeAxis()*(Bend-4.*U)+(Mate?-Width:Width);
        const FVector A=Mate?M.CutMateBase:M.CutRoot;
        const FVector B=Mate?M.CutMate:M.CutTip;
        return FMath::Lerp(A,B,U)+M.Elbow[0].TransformVectorNoScale(Adjust);
    };
    if(Active && Pile){
        const FVector Coax=M.HammerFace-M.HammerAxis*6.25;
        if(StrideFX && TowHammer.OwnsHead(Now)){
            Park(22);Park(23);Park(24);
        }else{
            Probe(WorldState,Base+22,Coax,3.87,EContact::Hull,Dt,nullptr,BladeLoad);
            Probe(WorldState,Base+23,M.HammerFace,3.04,EContact::Face,Dt,nullptr,BladeLoad);
            Probe(WorldState,Base+24,Coax-M.HammerAxis*5.8,2.76,EContact::Face,Dt,nullptr,BladeLoad);
        }
        Probe(WorldState,Base+25,FMath::Lerp(M.CutRoot,Coax,.5),1.69,EContact::Edge,Dt,nullptr,BladeLoad);
    }else if(Active){
        for(int32 I=0;I<4;++I){
            const double U=(I+1)*.25;
            Probe(WorldState,Base+22+I,EdgeAt(U,false),Twin?.81:1.12,EContact::Edge,Dt,nullptr,BladeLoad);
            if(Twin)Probe(WorldState,Base+42+I,EdgeAt(U,true),.81,EContact::Edge,Dt,nullptr,BladeLoad);
        }
    }else{
        for(int32 I=0;I<4;++I){Park(22+I);Park(42+I);}
    }
    for(int32 Tube=0;Tube<FMachine::Ports(Id);++Tube){
        const int32 Slot=Tube==0?26:45+Tube;
        if(S.Left==2 && !S.Switching())Probe(WorldState,Base+Slot,M.Port(Id,Tube),Twin?1.72:Pile?1.39:.94,EContact::Edge,Dt);
        else Park(Slot);
        auto& Path=History.Shot[Tube];
        const auto& Shot=S.Physics.Round(Tube);
        while(Path.Points.Num()>1 && Now-Path.Points[1].Born>.426)Path.Points.RemoveAt(0,1,EAllowShrinking::No);
        if(Shot.Delay>0.)continue;
        if(Shot.Flying && (!Path.Live || FVector::DistSquared(Path.Base,Shot.Origin)>.014)){
            // Catch a projectile in flight if effects have just been re-enabled.
            Path.Clear();
            Path.Base=Shot.Origin;Path.Axis=Shot.Velocity.GetSafeNormal(1.e-6,M.Bore);
        }
        if(!Shot.Wet && !Path.Submerged && (Path.Live || Shot.Flying))Path.Add(Shot.At,Now);
        Path.Live=Shot.Flying;
        Path.Submerged=Path.Submerged || Shot.Wet;
    }
    const auto& Line=S.Physics.Line;
    if(Line.Live){
        Probe(WorldState,Base+27,Line.Shoe.Set?Line.Shoe.Pose.TransformPosition({0.,0.,-1.2}):Line.Hook,.71,EContact::Hook,Dt);
        for(int32 I=2;I<FSteelLine::Links;I+=2)Probe(WorldState,Base+28+I/2,Line.Exposed(I,M.Socket),.38,EContact::Wire,Dt);
    }else if(Tracks.IsValidIndex(Base+27)){
        for(int32 I=27;I<28+FSteelLine::Links/2 && Tracks.IsValidIndex(Base+I);++I)Tracks[Base+I].Seen=false;
    }
    // The ram uses two opposed escape valves. The narrow sickle pair is
    // sampled independently on each side of a direction reversal.
    const bool Swing=Active && History.PreviousWeapon==1 && M.SlicePhase>.025 && M.SlicePhase<.976;
    const double Lifetime=Twin?.096:.124;
    while(History.Trail.Num() && Now-History.Trail[0].Born>Lifetime)History.Trail.RemoveAt(0,1,EAllowShrinking::No);
    if(!Active || M.SlicePass!=History.Pass)History.Trail.Reset();
    const FVector Tip=Pile?M.HammerFace:M.CutTip;
    const double Speed=FVector::Distance(History.BladePoint,Tip)/Dt;
    History.RamCool=FMath::Max(0.,History.RamCool-Dt);
    if(Swing && Speed>24. && Speed<510.){
        const double Weight=FMath::Clamp(Speed/147.,.0,1.);
        if(Pile){
            if(History.RamCool<=0. && M.HammerFace.Z>1.){
                History.RamCool=.24;
                const FVector U=M.Elbow[0].TransformVectorNoScale(FTideFrame::BladeNormal());
                const FVector Back=M.HammerFace-M.HammerAxis*10.1;
                for(int32 Side:{-1,1}){
                    const FVector Jet=U*Side;
                    Puff(Back+Jet*2.18,Jet*11.-M.HammerAxis*8.1,1.24,.24+.13*Weight);
                }
            }
        }else{
            const bool Sample=!History.Trail.Num() || Now-History.Trail.Last().Born>=.005;
            if(Sample && History.Trail.Num()<28){
                auto& Edge=History.Trail.AddDefaulted_GetRef();
                Edge.Root=EdgeAt(.58,false);Edge.Tip=Tip;Edge.Born=Now;
                Edge.Turn=EdgeAt(.85,false);Edge.Double=Twin;
                if(Twin){
                    Edge.Mate=M.CutMate;Edge.MateRoot=EdgeAt(.58,true);Edge.MateTurn=EdgeAt(.85,true);
                }
            }
            History.BladeDrops+=Dt*Weight*(Twin?73.:54.);
            while(History.BladeDrops>=1.){
                History.BladeDrops-=1.;
                const bool Mate=Twin && WaterRNG.FRand()<.5f;
                const FVector P=EdgeAt(WaterRNG.FRandRange(.67f,1.f),Mate);
                const FVector V=(Mate?M.CutMate-History.OtherPoint:Tip-History.BladePoint)*(.134/Dt);
                if(P.Z>-.6)Grain(EGrain::Drop,P,V,Twin?.057:.076,.64,1.22,.0,FoamTone);
            }
        }
    }
    if(Verbose && Swing){
        const double Face=Pile?M.HammerAxis.Size():0.;
        UE_LOG(LogTemp,Display,TEXT("ARM_FX sweep frame=%d t=%.5f pass=%d stage=%.5f speed=%.4f tipGap=%.4f face=%.5f trail=%d"),
            Id,Now,M.SlicePass,M.SlicePhase,Speed,FVector::Distance(M.CutTip,M.CutMate),Face,History.Trail.Num());
    }
    History.Pass=M.SlicePass;

    // Vent at the active ram, loaded winch and the recoiling breech. The
    // coolant cloud is advected away from its origin rather than parented.
    History.ExhaustAge+=Dt*(S.Cool>0.f?22.:S.Heat>70.f?6.:2.4)*FMath::Clamp(S.Heat/68.,.0,1.);
    while(History.ExhaustAge>=1.){
        History.ExhaustAge-=1.;
        const bool Hauling=S.Left==0 && Line.Live;
        const bool Rail=S.Left==2 && !S.Switching();
        const FVector Vent=Hauling?M.Socket:Rail?M.Muzzle-M.Bore*6.12:M.Elbow[1].TransformPosition({-1.57,3.8,-2.4});
        const FVector V=Hauling?-S.Broadside()*7.:Rail?-M.Bore*6.:S.Broadside()*4.;
        if(Vent.Z>1.)Puff(Vent,V+FVector(0,0,5.4),1.23+WaterRNG.FRand(),S.Cool>0?.41:.25);
    }
    ShedGuide(History.Guide,S,Now,Dt,
        [&](int32 Link){return Tracks[Base+28+Link/2].Draft;},
        [&](FVector Point){return OceanState::Height(WorldState,Point);},
        [&](FVector Point){return OceanState::Current(WorldState,Point);},
        [&](FVector Point,FVector Velocity,double Size){
            Grain(EGrain::Drop,Point,Velocity,Size,1.07,.68,0,FoamTone);
        });
    History.PreviousWeapon=S.Left;
    History.FistPoint=M.Knuckles;
    History.BladePoint=Tip;
    History.OtherPoint=M.CutMate;
}

void FHarbourFX::Step(FTideStage& Stage,const FSounding& S,double Dt)
{
    const double Begin=Verbose?FPlatformTime::Seconds():0.;
    if(!Enabled){
        Stage.Sparks->SetVisibility(false);Stage.Spray->SetVisibility(false);
        Stage.Wake->SetVisibility(false);Debris->SetVisibility(false);
        return;
    }
    if(Dt<=0. && Valid)return;
    if(Dt>0.)Follow(Stage,S,Dt);
    Draw(Stage,S);
    Valid=true;
    if(Verbose){
        const int32 Verts=Hot.ProcVertexBuffer.Num()+Film.ProcVertexBuffer.Num()+Fume.ProcVertexBuffer.Num()+Flake.ProcVertexBuffer.Num();
        Stats.Peak=FMath::Max(Stats.Peak,Grains.Num());
        Stats.MaxVerts=FMath::Max(Stats.MaxVerts,Verts);
        ++Stats.Frames;
        Stats.Cpu+=FPlatformTime::Seconds()-Begin;
        if(Now>=Stats.Time+2. || Stats.Frames==1){
            UE_LOG(LogTemp,Display,TEXT("SEAFX t=%.3f entries=%d drains=%d bursts=%d waterReturns=%d impacts=%d chips=%d frames=%d contacts=%d broken=%d moved=%d casts=%d live=%d peak=%d skipped=%d maxVerts=%d meanDrawMs=%.3f"),
                Now,Stats.Entry,Stats.Drain,Stats.Breakers,Stats.Returned,Stats.Contacts,Stats.Debris,Stats.Frames,
                Stats.Struck,Stats.Lost,Stats.Sliding,Stats.Casts,Grains.Num(),Stats.Peak,Stats.Clip,Stats.MaxVerts,1000.*Stats.Cpu/Stats.Frames);
            UE_LOG(LogTemp,Display,TEXT("SEAFX roll t=%.3f front=%d slide=%d bow=%d cavities=%d draws=%d release=%d reuse=%d high=%.3f"),
                Now,Breakers.Num(),Stats.Ploughs,Stats.Bows,Stats.Surges,Stats.Sheets,Stats.Outflow,Stats.Reused,Stats.Height);
            UE_LOG(LogTemp,Display,TEXT("SEAFX crest t=%.3f plumes=%d drops=%d load=%d exchange=%d flux=%.3f near=%d coverage=%.4f"),
                Now,Stats.Spindrift,Stats.StrandDrops,Stats.LoadSamples,Stats.Surfaces,Stats.PeakFlux,Stats.ThroughLens,Stats.Aperture);
            UE_LOG(LogTemp,Display,TEXT("SEAFX rollup t=%.3f stems=%d shins=%d blade=%d resistance=%.4f"),
                Now,Stats.BowRoll,Stats.ShinRoll,Stats.EdgeWetSamples,Stats.PeakEdge);
            UE_LOG(LogTemp,Display,TEXT("SEAFX spill t=%.3f packets=%d returned=%d mist=%d draws=%d high=%.3f spread=%.3f"),
                Now,Stats.Splits,Stats.Landing,Stats.RimFog,Stats.JetDraw,Stats.JetHeight,Stats.JetSpan);
            UE_LOG(LogTemp,Display,TEXT("SEAFX screen t=%.3f steel=%d skin=%d redirect=%d gaps=%d"),
                Now,Stats.RamSteel,Stats.RamSkin,Stats.RamSpray,Stats.FilmGaps);
            UE_LOG(LogTemp,Display,TEXT("SEAFX skirt t=%.3f low=%d rise=%.3f wisps=%d settled=%d"),
                Now,Stats.FootDraw,Stats.FootRise,Stats.BrineDraw,Stats.BrineLand);
            UE_LOG(LogTemp,Display,TEXT("SEAFX peel t=%.3f exits=%d fog=%d drops=%d"),
                Now,Stats.WetExits,Stats.ShedMist,Stats.ShedDrops);
            Stats.Time=Now;
        }
    }
}
