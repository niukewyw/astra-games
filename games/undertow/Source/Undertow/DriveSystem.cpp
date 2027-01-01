#include "DriveSystem.h"
#include "PoseControls.h"
#include "Sounding.h"
#include "TideStage.h"
#include "HarbourFX.h"

namespace DuctPhysics
{
    // A regulator with separate spool-up and coast-down time constants.
    float Valve(float Old,float Demand,float Dt,float Open,float Shut)
    {
        const float Lambda=1.f-FMath::Exp(-Dt/FMath::Max(.01f,Demand>Old?Open:Shut));
        return FMath::Lerp(Old,Demand,Lambda);
    }
    bool StaticModel(const FSounding& S){return S.GalleryOpen()&&!S.Anim;}
    bool Cover(const FSounding& S){return S.Page==EWatch::Title||(S.Page==EWatch::Options&&S.Back==EWatch::Title);}
}
void FDuctDrive::Advance(const FSounding& S,float Dt)
{
    if(Dt<=0 || DuctPhysics::StaticModel(S)||S.Page==EWatch::Paused)return;
    using namespace DuctPhysics;
    const bool Tug=S.FrameId==1, Rapid=S.FrameId==2;
    const bool Docked=S.GalleryOpen()||Cover(S);
    const bool Off=S.Health<=0 && !Docked;
    const float Speed=FMath::Clamp(float(S.PilotV.Size2D())/(Tug?15.f:21.f),0.f,1.f);
    const float Vent=FMath::Clamp(S.Heat/100.f,0.f,1.f);
    const float Burst=FMath::Clamp(S.Dash/.39f,0.f,1.f);
    const float Hydraulics=S.Charge*.21f+S.Secondary*.18f+S.Recoil*.22f+S.Brace*.093f;
    const float RPMmax=Redline(S.FrameId);
    const bool Test=S.GalleryOpen() && S.EngineView && Prime;
    const float Bench=Test?1.f:(S.EngineView?.229f+.112f*(1+FMath::Sin(S.Clock*1.34f)):.282f+.24f*(1+FMath::Sin(S.Clock*1.34f)));
    // The struck side unloads while its opposite pod checks the roll.
    // Sustained tow builds torque on the winch side. RPM and vane travel
    // are still filtered in the drive, never set to a load sample.
    const auto& P=S.Physics;
    const bool Powered=!Docked&&!Off;
    const float Compression=Powered?FMath::Clamp(float(P.Damper.Pos.X),0.f,1.f):0.f;
    const float Pull=Powered?FMath::Clamp(float(P.Hand.Pos.X),0.f,1.f):0.f;
    const float Counter=Powered?float(.164*P.Damper.Pos.Y-.057*P.Hand.Pos.Y+.071*P.Hand.Pos.Z)+.067f*P.HeelLoad:0.f;
    const float Demand=Docked?(Cover(S)?.282f:Bench):.195f+Speed*.362f+Vent*.28f+Burst*.48f+Hydraulics+(S.Cool>0?.21f:0)
        +Pull*.173f+Compression*.062f;
    const float TargetTrim=FMath::Clamp(S.RigLean*.124f+float(S.PilotV|S.Broadside())*.0054f,-.17f,.17f);
    const float Bias=FMath::Clamp(TargetTrim+Counter,-.21f,.21f);
    Trim=Valve(Trim,Off||Docked?0.f:Bias,Dt,.154f,.19f);
    for(int32 I=0;I<2;++I){
        float Desired=Off?0.f:FMath::Clamp(Demand+(I?-Trim:Trim),.121f,1.f);
        const float Old=RPM[I];
        RPM[I]=Valve(Old,Desired*RPMmax,Dt,Tug?.413f:Rapid?.162f:.273f,Tug?1.18f:Rapid?.598f:.791f);
        float Angle=(Old+RPM[I])*3.f*Dt;
        Phase[I]=FMath::Fmod(Phase[I]+Angle,360.f);
        Secondary[I]=FMath::Fmod(Secondary[I]+Angle*.871f,360.f);
    }
    Fraction=(RPM[0]+RPM[1])/(2.f*RPMmax);
    const float Flow=FMath::Clamp((Fraction-.189f)*1.347f+Vent*.27f,0.f,1.f);
    Pressure=Valve(Pressure,Off?0.f:Flow,Dt,.128f,.377f);
    const float Pitch=-15.f+12.f*(Test?1.f:Burst)-3.f*S.Brace-4.8f*Compression+6.7f*Pull;
    Nozzle=Valve(Nozzle,FMath::Clamp(Pitch,-20.f,1.f),Dt,.197f,.326f);
    // The low-speed transmission covers the first stride before the rotors catch up.
    Output=FMath::Clamp(.982f+.101f*Pressure-.037f*Vent, .94f,1.08f);
}
void FDuctDrive::Apply(const FBoneSet& Model,const FSounding& S)const
{
    PoseHands::Drive(Model,S,*this);
}
void FDuctDrive::Eject(const FBoneSet& Model,const FSounding& S,FHarbourFX& Sea,float Dt)
{
    if(!Sea.Enabled||Dt<=0||!S.Playing()||S.Health<=0||!Model.Frame||Model.Frame->bHiddenInGame)return;
    const bool Tug=S.FrameId==1, Rapid=S.FrameId==2;
    const float Demand=FMath::Clamp(Pressure+S.Dash*.92f+(S.Cool>0?.33f:0.f),0.f,1.f);
    auto& Wake=Sea.Running[S.FrameId];
    const bool Live=Sea.StrideFX && Wake.Stamp==Sea.Now && !Wake.Recovery && Wake.Idle<.21;
    for(int32 I=0;I<2;I++){
        const float Rate=FMath::Max(.0f,Demand*.81f+FMath::Clamp(S.Heat*.0041f,.0f,.29f)-.066f);
        const double Push=Live?Wake.Nozzle[I]:0.;
        const double Duct=FMath::Clamp(double(RPM[I])/Redline(S.FrameId),.0,1.);
        const double Modulation=1.+Push*(.49*Duct+.33*Wake.Surge+.21*Wake.Check);
        Fuel[I]+=FMath::Min(Dt,.06f)*Rate*(Tug?11.f:Rapid?27.f:18.f)*float(Modulation);
        if(Fuel[I]<1.f)continue;
        const FName Name=I?"RotorS":"RotorP";
        const FVector A=Model.Point(Name);
        const FVector X=(Model.Point(Name,FVector(-1,0,0))-A).GetSafeNormal();
        // Run exhaust leaves a housing, not the tip of a spinning rotor.
        // Read the pitched physical shaft but keep the rim basis roll-free.
        const FVector Side=Live?(X^FVector::UpVector).GetSafeNormal(1.e-5,S.Broadside()):
            (Model.Point(Name,FVector(0,1,0))-A).GetSafeNormal();
        const float Radius=Tug?3.84f:Rapid?1.64f:1.42f;
        while(Fuel[I]>=1.f){
            --Fuel[I];
            FVector Center=A+X*(Tug?10.24:Rapid?1.64:3.26);
            if(!Tug&&!Rapid && Sea.WaterRNG.FRand()<.5f)Center=Model.Point(I?"AuxS":"AuxP")+X*3.26;
            if(Live && Push>.03 && Center.Z>6.){
                // Condensation forms at the rim. Split the auxiliary outlet on
                // M01, let M02 bleed sideways on braking, keep M03 collimated.
                const double RimAngle=Sea.WaterRNG.FRand()*UE_TWO_PI;
                const FVector Rim=Side*FMath::Cos(RimAngle)+(Side^X)*FMath::Sin(RimAngle);
                const FVector Outlet=Center+Rim*(Radius*Sea.WaterRNG.FRandRange(.51f,.88f));
                const double Speed=(Rapid?34.:Tug?17.:24.)*(.46+.61*Duct+.24*Wake.Surge);
                const double Bypass=(Tug?7.3:Rapid?2.8:4.6)*Wake.Check;
                const FVector Flow=X*Speed+S.PilotV*.31+Side*((I?1.:-1.)*Bypass)+
                    Rim*(1.14+2.27*Wake.Surge)+FVector(0,0,Tug?2.2:.55);
                const float Alpha=float(FMath::Clamp(.096+.089*Push+.032*Wake.Check,.08,.225));
                const double Life=(Rapid?.51:Tug?.77:.62)*Sea.WaterRNG.FRandRange(.81f,1.12f);
                const double Width=Radius*(Tug?.358:Rapid?.413:.56)*(.78+.32*Push);
                if(Sea.Grains.Num()<Sea.Limit*.62){
                    const bool Cooling=S.Cool>0.f && !Rapid;
                    Sea.Grain(Cooling?UndertowFX::EGrain::Exhaust:UndertowFX::EGrain::Vapour,
                        Outlet,Flow,Width,Life,2.43,.0,Cooling?FLinearColor(.21f,.225f,.245f,Alpha):
                        FLinearColor(.75f,.804f,.85f,Alpha));
                    ++Wake.Exits[I];++Wake.Condensate;
                }
                continue;
            }
            const FVector P=Center+Side*Sea.WaterRNG.FRandRange(-Radius,Radius);
            const FVector Exhaust=X*(6.+Demand*(Rapid?34.:Tug?18.:22.))+
                S.PilotV*.23+FVector::UpVector*(Tug?2.8:.6)+Side*Sea.WaterRNG.FRandRange(-2.1f,2.1f);
            const bool WaterAware=Sea.StrideFX && Wake.Stamp==Sea.Now;
            if(WaterAware && P.Z<12.){
                const double Depth=OceanState::Height(S,P)-P.Z;
                if(Depth>-.31*Radius){
                    Wake.Immerse(P,X,FMath::Max(.0,Depth),Radius,Demand);
                    continue;
                }
            }
            if(P.Z>1.5 || WaterAware)Sea.Puff(P,Exhaust,Radius*(Tug?.57:.82),.082+.179*Demand,S.Cool>0.f && !Rapid);
            else Sea.Spout(S,P,X,Demand*.56,Radius*.82,1.7,true);
        }
    }
}
