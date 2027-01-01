#pragma once
#include "CoreMinimal.h"

struct FSounding;
enum class ELeviathan : uint8;

// The observer samples the last resolved pose before this tick's Act.
// It has no access to orders, controls, queued dodges or future motion.
struct FWakeMemory
{
    enum class ERead : uint8 { Plain, Crossing, Brace, Habit };
    struct FGlance
    {
        FVector At=FVector::ZeroVector;
        FVector CrossAxis=FVector::ZeroVector;
        double Time=0.;
        int32 Turn=-1;
        bool Held=false,Hit=false;
        double Front=0.,Edge=0.;
    };
    struct FEyes
    {
        // Two glances of latency at 12 Hz. Bank a step once per strike,
        // so one long dash cannot train the animal by itself.
        FGlance Buffer[3]{},Last{};
        int32 InputCount=0,Seen=0,ScoredTurn=-1,Chain=0,Evaded=0;
        double Next=0.,SideSpeed=0.,Held=0.,Crossing=0.,Past=0.,Away=100.;
        double MinDelay=100.,LastDelay=0.;
        void See(const FGlance& G)
        {
            if(G.Time+1.e-6<Next)return;
            Next=G.Time+1./12.;
            Buffer[InputCount%3]=G;
            if(++InputCount<3)return;
            const FGlance& P=Buffer[InputCount%3];
            LastDelay=G.Time-P.Time;
            MinDelay=FMath::Min(MinDelay,LastDelay);
            const double Dt=P.Time-Last.Time;
            if(Seen++==0||Dt<=0.||Dt>.26){
                Last=P;
                SideSpeed=Held=Crossing=Past=0.;
                return;
            }
            Away+=Dt;
            if(Away>17.5){Chain=Evaded=0;}
            const FVector Travel=P.At-Last.At;
            const double Slide=Travel|Last.CrossAxis;
            const bool Active=!P.Hit&&!Last.Hit&&Travel.Size2D()<76.*Dt;
            const double Now=Active?Slide/Dt:0.;
            const bool Steady=Now*SideSpeed>=0.;
            SideSpeed=FMath::Lerp(SideSpeed,Now,Steady?.48:.76);
            Crossing=Active&&Steady&&FMath::Abs(Now)>4.8?FMath::Min(.65,Crossing+Dt):0.;
            Held=P.Held&&Active&&FMath::Abs(Now)<4.?FMath::Min(1.2,Held+Dt):0.;
            if(P.Turn!=Last.Turn||!Active||P.Turn<0)Past=0.;
            else if(P.Turn!=ScoredTurn){
                Past+=Slide;
                if(FMath::Abs(Past)>5.4&&FMath::Abs(Now)>6.){
                    const int32 Side=Past>0.?1:-1;
                    Chain=Side==Evaded&&P.Turn==ScoredTurn+1?FMath::Min(3,Chain+1):1;
                    Evaded=Side;ScoredTurn=P.Turn;Away=0.;
                }
            }
            Last=P;
        }
        ERead Classify(int32 NextAttack=-1)const
        {
            if(Held>=.4)return ERead::Brace;
            // A stationary beat, skipped attack or phase change breaks the run,
            // even when there has not yet been a fresh side step to score.
            if(Chain>=2&&(NextAttack<0||NextAttack==ScoredTurn+1))return ERead::Habit;
            if(Crossing>=.16&&FMath::Abs(SideSpeed)>5.)return ERead::Crossing;
            return ERead::Plain;
        }
    } Eyes;
    bool Enabled=true;
    bool Pending=false,Locked=false,OpenLane=false,LongReach=false;
    ERead Mode=ERead::Plain;
    int32 Bank=0,Claw=0;
    double Shoulder=1.;
    double Age=0.,Nose=0.,Pause=0.,Offset=0.,Sell=0.;
    int32 Plans=0;
    void Watch(const FSounding& S,double Dt);
    FVector Hunt(const FSounding& S,FVector Pace,FVector Forward,FVector Right,double Limit,double Dt);
    void Start(FSounding& S,ELeviathan From);
    int32 Side(int32 Pattern)const{return Locked&&Claw?Claw:(Pattern&1)?-1:1;}
    bool Check()const{return Pending&&Sell<Pause&&Sell>0.;}
    bool WideStance()const{
        return Enabled&&OpenLane&&Mode==ERead::Brace&&LongReach;
    }
    double Cushion()const{
        // Trigger a defensive swing while the planted machine's gauntlets
        // are still outside the animal, staying inside the 8 m approach band.
        return Pending&&Mode==ERead::Brace&&Eyes.Held>.4?7.:0.;
    }
};
