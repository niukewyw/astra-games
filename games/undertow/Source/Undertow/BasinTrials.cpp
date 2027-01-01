#include "Reservoir.h"
#include "Tactical.h"
#include <cmath>

// These use the exact gameplay solver and the exact model-space bodies with
// no RHI and no visual FX. They catch frame-dependent forcing, cloned wakes
// on target changes, degenerate or unstable free surfaces and stale data.
bool FReservoir::Verify()
{
    int32 Tests=0,Failure=0;
    auto Check=[&](bool Pass,const TCHAR* Label,double A=0.,double B=0.,double C=0.){
        ++Tests;
        if(!Pass){
            ++Failure;
            UE_LOG(LogTemp,Error,TEXT("BASIN FAIL %s %.7f %.7f %.7f"),Label,A,B,C);
        }else UE_LOG(LogTemp,Display,TEXT("BASIN pass %s %.7f %.7f %.7f"),Label,A,B,C);
    };
    FReservoir Tank;
    auto Power=[&](){
        double Energy=0.;
        for(int J=W;J<Count-W;J++)
            Energy+=FMath::Square(Tank.Rate[J])+.25*9.80665*10.3*(FMath::Square(Tank.Eta[J+W]-Tank.Eta[J])+FMath::Square(Tank.Eta[J+1]-Tank.Eta[J]));
        return Energy;
    };
    const FVector Centre(36.,0.,0.);
    const FVector Right(1.,0.,0.);
    auto Probe=[&](double Radius){return Tank.At(Centre+Radius*Right,false).Z;};
    for(int T=0;T<90;++T)Tank.Solve();
    Check(Power()==0.&&Tank.Peak==0.f,TEXT("rest"));
    const double C=std::sqrt(9.80665*10.3);
    Check(C/(Hz*Dx)<.7071,TEXT("CFL"),C,C/(Hz*Dx));
    Tank.Displace(Centre,12.,5.4f);
    double Total=0.,Volumes=0.;
    for(auto V:Tank.Rate){Total+=V;Volumes+=FMath::Abs(V);}
    const double MaxE=Power();
    Check(MaxE>2.&&FMath::Abs(Total)/Volumes<.013,TEXT("symmetric impact volume"),Total,Volumes,MaxE);
    double Peak[2]={0.,0.},Arrival[2]={0.,0.};
    double Error=0.,Min=0.,Max=0.,Tail=0.;
    for(int T=1;T<=360;T++){
        Tank.Solve();
        if(T==3){Min=Probe(0);Max=Probe(8);}
        for(int J=0;J<2;J++){
            const auto Z=Probe(16.+J*20.);
            if(Z>Peak[J]){Peak[J]=Z;Arrival[J]=T/Hz;}
            Error=FMath::Max(Error,FMath::Abs(Z-Probe(-16.-J*20.)));
        }
        if(T==315)Tail=Power();
    }
    Check(Min<-.15&&Max>.03&&Error<.0003,TEXT("crater lip symmetry"),Min,Max,Error);
    const double Csim=20./FMath::Max(.01,Arrival[1]-Arrival[0]);
    Check(FMath::Abs(C-Csim)/C<.137&&Arrival[0]>.5,TEXT("propagation m per s"),Arrival[0],Arrival[1],Csim);
    Check(Peak[0]>Peak[1]&&Peak[1]>.002,TEXT("radial decay"),Peak[0],Peak[1]);
    Check(Tail<.025*MaxE&&Power()<Tail,TEXT("long time damping"),MaxE,Tail,Power());

    Tank.Clear();
    Tank.Swept(0,Centre,9.,5.,1.);
    Tank.Swept(0,Centre+2.*Right,9.,0.,1.);
    Tank.Swept(0,Centre+34.*Right,9.,8.,1.);
    Check(Power()==0.&&Tank.Stamps==0,TEXT("dry or discontinuous poses do not trail"));
    Tank.Swept(0,Centre,9.,8.,1.);
    Tank.Swept(0,Centre+.53*Right,9.,8.,1.);
    Tank.Solve();
    const auto Front=Probe(6.),Back=Probe(-6.);
    const auto V=Tank.At(Centre,true);
    Check(Front>0.&&Back<0.&&V.X<0.&&V.Z<0.,TEXT("swept bow and stern"),Front,Back,V.Z);
    const double Interp=Probe(3.)-(Probe(2.)+Probe(4.))*.5;
    Check(FMath::Abs(Interp)<1.e-6&&Probe(918.)==0.,TEXT("bilinear sampling and open boundary"),Interp);
    for(int T=0;T<148;T++){
        for(int J=0;J<3;++J)Tank.Displace(Centre+FVector(0.,J*.78,0.),18.,7.32f);
        Tank.Solve();
    }
    int Bad=0;
    for(int J=0;J<Count;++J)
        Bad+=!FMath::IsFinite(Tank.Eta[J]+Tank.Rate[J]+Tank.Air[J])||Tank.Air[J]<0.f||Tank.Air[J]>1.f||FMath::Abs(Tank.Eta[J])>2.82f;
    Check(!Bad&&Tank.Peak>1.19f,TEXT("repeated pressure and bounded aeration"),Bad,Tank.Peak,Power());

    // A pair of translated six-point catamaran wakes. The outer vessel
    // crosses the old grid seam and carries a live wake up to its berth.
    // Fractional stations are dyadic, keeping the same cell phases on
    // both paths. Compare both surface height and flow with no swell.
    Tank.Clear();
    int BerthMissing=0;
    double BerthError=0.,BerthPower=0.,BerthMargin=1.e5;
    const FVector Inlet(416.,0.,0.);
    for(int T=0;T<=320;++T){
        FVector Station[6];
        for(int I=0;I<6;++I){
            const int Pair=I%3;
            const double Span=Pair==0?5.84:Pair==1?4.76:6.12;
            const FVector P(-370.-T*.15625+(Pair==0?-27.5:Pair==1?-16.25:25.125),22.+(I<3?-8.25:8.25),0.);
            Station[I]=P;
            BerthMargin=FMath::Min(BerthMargin,P.X-1.81*Span-(Left+23.*Dx));
            Tank.Swept(I,P,Span,Span,1.2f);
            Tank.Swept(6+I,P+Inlet,Span,Span,1.2f);
        }
        Tank.Solve();
        if(T<4)continue;
        for(auto P:Station){
            bool Active=false;
            for(double Offset:{-4.,0.,4.}){
                const auto A=P+Offset*Right;
                const auto B=A+Inlet;
                const double H0=Tank.At(A,false).Z;
                const auto Current=Tank.At(A,true);
                const double Gap=FMath::Abs(H0-Tank.At(B,false).Z)+FVector::Distance(Current,Tank.At(B,true));
                const double Flow=H0*H0+Current.SizeSquared();
                BerthPower+=Flow;
                BerthError=FMath::Max(BerthError,Gap);
                Active|=Flow>1.e-9;
            }
            if(!Active)++BerthMissing;
        }
    }
    Check(BerthMargin>0.&&BerthMissing==0&&Tank.Stamps==3840,TEXT("six live loads through west mooring"),BerthMargin,BerthMissing,Tank.Stamps);
    Check(BerthPower>1.&&BerthError<2.e-4,TEXT("translated berth wave height and flow"),BerthError,BerthPower);
    Tank.Clear();

    // Measure the finite-depth spectral RMS over the ocean, with no wakes.
    TUniquePtr<FSounding> Body=MakeUnique<FSounding>();
    FSounding& S=*Body;
    for(int Id=0;Id<3;Id++){
        S.Region=Id;S.Clock=11.05f;
        double A=0.,A2=0.;int N=0;
        for(int X=-170;X<170;++X)for(int Y=-77;Y<77;++Y){
            const auto Height=OceanState::Height(S,{X*2.3,Y*3.26,0.});
            A+=Height;A2+=Height*Height;N++;
        }
        const double Hs=4.*std::sqrt(A2/N-FMath::Square(A/N));
        const double Expected=OceanState::SignificantHeight(S);
        Check(FMath::Abs(Hs-Expected)<.12&&FMath::Abs(A/N)<.045,TEXT("spectrum and significant height"),Id,Hs,Expected);
    }
    for(int Formation=0;Formation<3;Formation++){
        FVector End{},Tilt{};
        double Field=0.,Integrated=0.;
        int Retained=0;
        for(int RateHz:{30,60}){
            TUniquePtr<FTactical> Group=MakeUnique<FTactical>();
            S.Formation=Formation;S.Region=Formation;S.FrameId=Formation;S.BeastId=Formation;S.Clock=0;
            S.Reset(EWatch::Battle);
            Tank.Bind(S,Group.Get());
            for(int I=0;I<RateHz*7;I++){
                FOrder Order;
                Order.Forward=I<RateHz*3?1.f:0.f;
                Order.Right=I>=RateHz*3?.41f:0.f;
                Order.Dash=I==RateHz;
                if(I==RateHz*4&&Group->Engaged)Group->Cycle(S);
                if(I==RateHz*5)Order.Shock=true;
                Tank.Bind(S,Group.Get());Group->Update(S,1.f/RateHz,Order);
                S.Cues.Reset();
            }
            bool Bodies=S.Physics.MechWater.Displaced>1.&&S.Water.Context==&Tank;
            if(Group->Engaged){
                for(const auto& E:Group->Tracks)Bodies&=E.Water.Context==&Tank&&E.Physics.BeastWater.Count>0;
                for(int I=0;I<Group->Friends;I++)
                    Bodies&=Group->Escorts[I].Water.Context==&Tank&&Group->Escorts[I].Physics.MechWater.Count>0;
            }
            Check(Bodies&&Tank.Stamps>300&&Tank.Waves>0&&Tank.Tick>=110&&Tank.Tick<=211,TEXT("all hulls share one basin"),Tank.Stamps,Tank.Waves,Tank.Tick);
            const FVector Attitude(S.Physics.Heave,S.Physics.Pitch,S.Physics.Roll);
            const double Energy=Power();
            UE_LOG(LogTemp,Display,TEXT("BASIN run formation=%d hz=%d ms=%.4f peak=%.4f E=%.3f displacement=%.2f"),Formation,RateHz,
                1000.*Tank.Cost/FMath::Max(1,Tank.Tick),Tank.Peak,Energy,S.Physics.MechWater.Displaced);
            if(RateHz==30){
                End=S.Pilot;Tilt=Attitude;Field=Energy;Integrated=Tank.Peak;Retained=Tank.Stamps;
            }else{
                const double Difference=FVector::Distance(Attitude,Tilt)+FVector::Distance(S.Pilot,End);
                Check(Difference<.002&&FMath::Abs(Field-Energy)<.002&&Retained==Tank.Stamps&&Integrated==Tank.Peak,
                    TEXT("same fixed inputs across render rates"),Difference,Field-Energy,Integrated-Tank.Peak);
            }
            S.Change(EWatch::Paused);
            const int Previous=Tank.Tick;
            Group->Update(S,1.f/RateHz,FOrder());
            Check(Tank.Tick==Previous&&Energy==Power(),TEXT("pause preserves water state"));
        }
    }
    S.Reset(EWatch::Battle);Tank.Bind(S,nullptr);
    Check(Tank.Tick==0&&Tank.Peak==0.f&&Power()==0.,TEXT("fresh sortie cleared"));
    UE_LOG(LogTemp,Display,TEXT("TIDE basin %d checks %d failures"),Tests,Failure);
    return !Failure;
}
