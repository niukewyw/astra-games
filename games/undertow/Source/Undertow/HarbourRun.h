#pragma once
#include "Sounding.h"

// Visual load transfer only. The actuator, contact solve and footfall counter
// are read in their final state for the frame. No write back to the machine.
namespace UndertowFX
{
    struct FRunningWake
    {
        enum EPulse : int32 { None=0, Launch=1, Arrest=2, Skid=3 };
        FVector PreviousV=FVector::ZeroVector,Heading=FVector::ForwardVector;
        FVector Inertia=FVector::ForwardVector,PreviousAt=FVector::ZeroVector;
        double Speed=0.,Load=0.,Drive=0.,Surge=0.,Check=0.,Side=0.,Elapsed=0.;
        double Stamp=-100.,TraceTime=0.,Idle=50.,Dash=0.,Gate=0.,Hold=0.;
        double Travel[2]{},Plant[2]{},Nozzle[2]{};
        int32 Strides=0,Unclaimed=0,Hits=0,Slides=0,Starts=0,Stops=0;
        int32 FootJets=0,Packets=0,Condensate=0,Exits[2]{},Cross=0,Missed=0;
        EPulse Pulse=None;
        bool Stable=false,Braking=false,InRun=false,Recovery=false,Attacking=false;

        // Gas from a submerged duct reaches the interface after the machine
        // has moved away. It does not travel with a camera cut or recoil.
        struct FGas
        {
            FVector At=FVector::ZeroVector,Axis=FVector::ForwardVector;
            double Time=-1.,Radius=0.,Strength=0.;
        };
        FGas Gas[12];
        int32 Vented=0,Arrived=0;
        double MaxDepth=0.;
        void Immerse(FVector At,FVector Axis,double Depth,double Radius,double Power)
        {
            const double R=FMath::Clamp(Depth/(Radius+.15),.0,12.);
            const double Delay=FMath::Clamp(Depth/(3.27+Power*3.9),.025,2.35);
            FGas* Site=nullptr;
            for(auto& Event:Gas){
                if(Event.Time<0.){Site=&Event;break;}
            }
            if(!Site)return;
            Site->Time=Stamp+Delay;
            Site->Axis=Axis.GetSafeNormal2D(1.e-6,-Heading);
            Site->At=At+Site->Axis*(Radius*(.42+.43*FMath::Sqrt(R)))+
                PreviousV.GetClampedToMaxSize(14.)*(.059*Delay);
            Site->Radius=Radius*(.91+.17*FMath::Sqrt(R));
            Site->Strength=FMath::Clamp((.56+Power*.69)/(1.+.58*R),.047,.94);
            MaxDepth=FMath::Max(MaxDepth,Depth);
            ++Vented;
        }

        static double Ease(double Old,double To,double Dt,double Seconds)
        {
            return To+(Old-To)*FMath::Exp(-Dt/Seconds);
        }
        void Update(const FSounding& S,double Now,double Dt)
        {
            if(Dt<=0.)return;
            const auto& P=S.Physics;
            const auto& Motion=P.Motion;
            const auto& Gear=FRunningGear::For(S.FrameId);
            const double Cruise=Gear.Cruise;
            const FVector V(S.PilotV.X,S.PilotV.Y,0.);
            const bool Lost=Now-Stamp>Dt+.075 || Now<Stamp || Dt>.14 ||
                FVector::DistSquared2D(S.Pilot,PreviousAt)>FMath::Square(12.+117.*Dt) ||
                Motion.Strides<Strides;
            if(Lost || !Stable){
                *this=FRunningWake{};
                Heading=V.GetSafeNormal2D(1.e-6,S.Forward());
                PreviousV=V;
                Strides=Motion.Strides;
                Dash=S.Dash;
            }
            Stamp=Now;PreviousAt=S.Pilot;Stable=true;
            Pulse=None;
            Speed=V.Size2D();
            const double PrevSpeed=PreviousV.Size2D();
            Inertia=PreviousV.GetSafeNormal2D(1.e-5,Heading);
            if(Speed>1.8)Heading=V/Speed;
            Recovery=Motion.Recovering() || Motion.Down>.12f || S.Stun>.07f;
            Attacking=S.Sweep>.001f || S.Charge>.04f || S.Recoil>.012f || S.Secondary>.03f ||
                      Motion.ComboStep>0 || Motion.Grappling();
            Unclaimed=Recovery?0:FMath::Max(0,Motion.Strides-Strides);
            Strides=Motion.Strides;
            const double Weight=FMath::SmoothStep(.08,.93,double(Motion.Run));
            const double Glide=FMath::SmoothStep(.0,.15,double(S.Dash));
            const double SpeedRatio=FMath::SmoothStep(.17,.94,Speed/Cruise);
            const double Aim=Recovery?0.:SpeedRatio*FMath::Max(Weight,Glide);
            const double Loading=FMath::Clamp((Speed-PrevSpeed)/(Dt*Gear.AdvanceRate),0.,1.);
            const double Stop=FMath::Clamp((PrevSpeed-Speed)/(Dt*Gear.ArrestRate),0.,1.);
            const double Braced=FMath::SmoothStep(.1,.77,double(Motion.RunBrake));
            const double Strain=Recovery?0.:Braced*FMath::Clamp((Speed+PrevSpeed)/(Cruise*.92),.0,1.);
            const double Turn=FMath::Clamp(double(Motion.RunBank)+((V-PreviousV)|S.Broadside())/(Dt*Gear.AdvanceRate)*.36,-1.,1.);
            Load=Ease(Load,Aim,Dt,Aim>Load?.068:.127);
            Side=Ease(Side,Turn*Aim,Dt,.095);
            Drive=Ease(Drive,Loading*Aim,Dt,.072);
            Check=Ease(Check,Strain*(.74+.26*Stop),Dt,Strain>Check?.036:.124);
            Gate=FMath::Max(0.,Gate-Dt);
            Hold=FMath::Max(0.,Hold-Dt);
            for(double& A:Plant)A*=FMath::Exp(-Dt/.11);
            Surge*=FMath::Exp(-Dt/.147);
            if(Recovery){
                Gate=Hold=0.;Drive=Load=Check=Side=Surge=0.;
                Plant[0]=Plant[1]=Travel[0]=Travel[1]=0.;
                Braking=InRun=false;
            }else{
                // Hold dash until the pod has delivered actual momentum.
                if(S.Dash>Dash+.16)Hold=.175;
                if(Hold>0. && S.Dash>0.f && Speed>.21*Cruise){
                    Pulse=Skid;++Slides;Hold=0.;Gate=.36;Surge=1.;
                }else if(!Braking && Motion.RunBrake>.28f && PrevSpeed>.19*Cruise){
                    Pulse=Arrest;++Stops;Braking=true;Gate=.22;Surge=.67;
                }else if(!InRun && Weight>.45 && Speed>.34*Cruise && Gate<=0. && !Braking){
                    Pulse=Launch;++Starts;Gate=.31;Surge=.76;
                }
                if(Motion.RunBrake<.064f)Braking=false;
                if(Weight<.075)InRun=false;
                else if(Weight>.45 && (Pulse==Launch || Gate>0. || S.Dash>.03))InRun=true;
            }
            const double Hot=FMath::Max(FMath::Max(Load,Check),Surge);
            Idle=Hot>.021?0.:Idle+Dt;
            Elapsed+=Dt;
            for(int32 I=0;I<2;++I){
                const double R=FMath::Clamp(double(S.Engine.RPM[I])/FDuctDrive::Redline(S.FrameId),.0,1.);
                const double Bias=(I?-1.:1.)*Side;
                const double D=Load*(.54+.31*R+.15*Drive)+.31*Surge+.12*Check;
                const double Target=FMath::Clamp(D*(1.+.239*Bias)+.098*Plant[I],.0,1.);
                Nozzle[I]=Recovery?0.:Ease(Nozzle[I],Target,Dt,Target>Nozzle[I]?.057:.087);
            }
            PreviousV=V;Dash=S.Dash;
        }
        // A render tick can cover several physics substeps. Only the physical
        // stride counter grants a pulse. A repeated FCue never creates one.
        int32 TakeFoot(const FSounding& S,const FVector& Contact)
        {
            if(!Stable || Recovery || Unclaimed<1)return -1;
            const auto& F=S.Physics.Feet;
            const FVector Sole=Contact-S.Forward()*1.7;
            const int32 Foot=FVector::DistSquared2D(F[1].Lock,Sole)<FVector::DistSquared2D(F[0].Lock,Sole)?1:0;
            if(FVector::DistSquared2D(F[Foot].Lock,Sole)>6.25)return -1;
            --Unclaimed;Plant[Foot]=1.;++Hits;
            return Foot;
        }
    };
}
