#pragma once
#include "HarbourRun.h"

namespace UndertowFX
{
    // Five bands through the M02 hammer. Coordinates below are support vertices
    // measured on BladeC in chord / cheek / shaft axes, in metres from the boss.
    // Only skin touching water is eligible for a running wake. This is not a
    // damage proxy, and the physical weapon splash always takes precedence.
    struct FRunningHammer
    {
        struct FSupport {double D,N,Z;};
        FTransform Prior{FQuat::Identity,FVector::ZeroVector};
        FVector Centre=FVector::ZeroVector,Axis=FVector::ForwardVector;
        FVector PendingAt=FVector::ZeroVector,PendingAxis=FVector::ForwardVector;
        FVector Ends[5]{},Speed[5]{};
        double Stamp=-10.,LastTouch=-10.,QuietUntil=-10.,Aired=0.,LastDepth=0.;
        double Due=-10.,Size=0.,Depth=0.,BossHeight=0.,Rise=0.,Width=0.,SpeedM=0.;
        double Film=0.,NextDrip=-10.,TraceTime=-10.;
        int32 Exits=0,Skims=0,Rolls=0,Drips=0;
        bool Touch=false,Roll=false,Release=false,Skim=false;

        // The authored support bands and the old spherical probes must never
        // own the same running head. Park all three head probes together so
        // they cannot replay an old crossing after a lift, skim or real hit.
        bool OwnsHead(double Now)const {return Stamp==Now;}

        void Cancel(double Now)
        {
            Due=-10.;QuietUntil=Now+.44;
        }
        void Update(const FSounding& Sea,const FSounding& Unit,const FRunningWake& Run,double Now,double Dt)
        {
            Roll=Release=Skim=Touch=false;
            const auto& P=Unit.Physics;
            const auto& M=P.Machine;
            const auto& Tool=M.Elbow[0];
            const bool Fresh=FMath::Abs(Now-Stamp-Dt)<.002 && Dt>0. && Dt<.14;
            if(Unit.FrameId!=1 || Run.Recovery || Unit.Left!=1 || Unit.Switching() || Run.Load<.072 ||
               Run.Stamp!=Now || !M.Primed){
                Aired=Film=Rise=SpeedM=0.;Due=Stamp=NextDrip=-10.;return;
            }
            Stamp=Now;
            const FVector Offset=FTideMelee::HammerOffset();
            const FVector Chord=Tool.TransformVectorNoScale(FTideFrame::BladeAxis());
            const FVector Cheek=Tool.TransformVectorNoScale(FTideFrame::BladeNormal());
            const FVector Stem=Tool.TransformVectorNoScale(FVector::UpVector);
            const FVector Boss=Tool.TransformPosition(Offset);
            BossHeight=Boss.Z-OceanState::Height(Sea,Boss);
            const double W=FMath::Clamp(P.MechWater.EdgeWet,.0,1.);
            const double Drag=FMath::Clamp(double(P.MechWater.EdgeLoad),.0,1.);
            // No wave at a dry head. The next downward stroke is armed only
            // after the whole tool spent a short interval clear of the water.
            constexpr FSupport Tip[]={{6.21472,2.31828,2.39468},{6.21678,1.73508,2.97565},
                                      {5.68348,2.69210,2.60495},{5.67894,1.85310,3.58401},
                                      {5.67892,2.63015,2.80700},{5.74730,1.78530,3.57238},
                                      {5.88270,1.67970,3.41262}};
            constexpr FSupport Mid[]={{3.92500,2.64282,2.82717},{3.92500,1.89718,3.57282},
                                      {3.92500,1.73500,3.64000}};
            constexpr FSupport Hub[]={{0.,2.74550,.38886},{0.,2.53199,1.20884},
                                      {1.72374,2.54545,2.25987},{1.72402,1.67015,3.09346}};
            const double SignN=Cheek.Z>0.?-1.:1.;
            const double SignZ=Stem.Z>0.?-1.:1.;
            const double N=FMath::Abs(Cheek.Z),Z=FMath::Abs(Stem.Z);
            FVector MidPoint=FVector::ZeroVector,Motion=FVector::ZeroVector;
            double Weight=0.;
            int32 Edge=0;
            Depth=-1.e6;
            for(int32 I=0;I<5;++I){
                const double Side=I<2?-1.:I>2?1.:Chord.Z>0.?-1.:1.;
                const auto Pick=[&](const auto& Points){
                    double Min=1.e6;
                    FSupport Result{};
                    for(auto V:Points){
                        const double Height=V.D*Side*Chord.Z-V.N*N-V.Z*Z;
                        if(Height<Min){Min=Height;Result=V;}
                    }
                    return Result;
                };
                const FSupport Point=I==0 || I==4?Pick(Tip):I==2?Pick(Hub):Pick(Mid);
                const FVector Foot=FTideFrame::BladeAxis()*(Point.D*Side)+FTideFrame::BladeNormal()*(Point.N*SignN)+
                                   FVector::UpVector*(Point.Z*SignZ);
                const FVector Local=Offset+Foot;
                const FVector Low=Tool.TransformPosition(Local);
                Ends[I]=Low;
                Speed[I]=Fresh?(Low-Prior.TransformPosition(Local))/Dt-OceanState::Current(Sea,Low):FVector::ZeroVector;
                const double Immersion=OceanState::Height(Sea,Low)-Low.Z;
                if(Immersion>Depth){Depth=Immersion;Edge=I;}
                if(Immersion<=.0)continue;
                const FVector High=Boss+Chord*(Point.D*Side)-(Low-Boss-Chord*(Point.D*Side));
                const double Clear=High.Z-OceanState::Height(Sea,High);
                if(Clear<=.0)continue;
                const double F=Immersion/(Immersion+Clear);
                const double Influence=FMath::Clamp(4.*F*(1.-F),.0,1.);
                const FVector Contact=FMath::Lerp(Low,High,F);
                MidPoint+=Contact*Influence;
                Motion+=Speed[I]*Influence;
                Weight+=Influence;
            }
            Prior=Tool;
            Touch=Depth>.035;
            const bool Active=Now>=QuietUntil;
            const bool Physical=P.Splashed && Unit.Sweep>.09f && Unit.Sweep<.95f;
            if(Physical && Active)Cancel(Now);
            if(!Fresh){Aired=0.;LastDepth=Depth;Film=0.;Due=-10.;}
            SpeedM=0.;
            if(Touch && Weight>.035 && W>.001){
                MidPoint=MidPoint/Weight;
                Motion=Motion/Weight;
                SpeedM=Motion.Size2D();
                const double Centred=1.-FMath::SmoothStep(-.83,1.61,BossHeight);
                const double Wet=FMath::Clamp(.42*Weight+W*1.24,.0,1.);
                const double Front=FMath::SmoothStep(4.,29.,SpeedM);
                const double Target=Run.Load*Wet*Front*(.37+.63*Centred)*(.59+.61*Drag);
                // A corner skimming at high speed pushes a low lip. Clip the
                // smoothed history too, so lifting a previously immersed head
                // cannot tow a crest through the air.
                const double Limit=.115+.844*(1.-FMath::SmoothStep(-1.31,.98,BossHeight));
                Rise=FMath::Min(Limit,FRunningWake::Ease(Rise,Target,Dt,.072));
                Centre=MidPoint;Centre.Z=OceanState::Height(Sea,MidPoint);
                const FVector Forward=Motion.GetSafeNormal2D(1.e-6,Run.Heading);
                Axis=Forward;
                Width=FMath::Clamp(1.11+1.09*Weight,1.1,4.93);
                Roll=Rise>.035 && Fresh && Active && !Physical;
                Film=FMath::Max(Film,FMath::Min(1.,1.71*W+.71*Drag));
                if(Fresh && Active && !Physical && Aired>.14 && LastDepth<=.035 && -Speed[Edge].Z>6.1){
                    // Delay the light skim by two 30 Hz intervals. If the
                    // face itself strikes, its genuine splash cancels this.
                    Due=Now+.063;
                    PendingAt=Ends[Edge];
                    PendingAt.Z=OceanState::Height(Sea,PendingAt);
                    PendingAxis=Speed[Edge].GetSafeNormal2D(1.e-5,Forward);
                    const double Normal=FMath::Clamp(-Speed[Edge].Z/51.,.0,1.);
                    Size=FMath::Clamp(Run.Load*(.083+.149*Normal+.185*Wet),.072,BossHeight<=.0?.37:.23);
                }
                LastTouch=Now;
            }else Rise*=FMath::Exp(-Dt/.067);
            if(Touch)Aired=0.;
            else Aired+=Dt;
            if(Due>.0 && Now>=Due){
                Skim=Now>=QuietUntil && !Physical && Now-Due<.12 && Touch && W>.001;
                if(Skim){++Skims;QuietUntil=Now+.37;}
                Due=-10.;
            }
            Roll=Roll && !Skim && Due<.0;
            if(Roll)++Rolls;
            if(Fresh && !Touch && Film>.065 && LastDepth>.0 && Now-LastTouch<.14 &&
               Speed[Edge].Z>3.2 && Active && !Physical){
                Release=true;++Exits;NextDrip=Now;
            }
            Film*=FMath::Exp(-Dt*(Touch?.84:4.7));
            LastDepth=Depth;
        }
    };
}
