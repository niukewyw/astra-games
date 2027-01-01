#include "TideMode.h"
#include "TideStage.h"
#include "Reservoir.h"
#include "HAL/PlatformMisc.h"

// Controlled full-engine shots. These deliberately establish equal mark,
// distance and bearing to compare timing. Never used for the normal mission.
void ATideMode::TankTests()
{
    const bool Tools=QA.StartsWith(TEXT("out"));
    const bool Fall=QA.StartsWith(TEXT("roll"));
    const bool Series=QA.EndsWith(TEXT("film"));
    const int Count=Tools?10:Fall?9:3;
    const int Span=Tools?150:Fall?132:210;
    if(Frame<31)return;
    const int I=(Frame-31)/Span,J=(Frame-31)%Span;
    if(I>=Count){
        if(Frame>=33+Count*Span)FPlatformMisc::RequestExit(false);
        return;
    }
    const bool Deep=Tools&&I==9;
    const int Id=Tools?(Deep?1:I/3):Fall?I%3:I;
    const int Slot=Tools?(Deep?2:I%3):Fall?(I<3?1:2):FTideFrame::For(Id).DefaultTool;
    if(J==0){
        Fleet.Leave(S);
        S.FrameId=Id;S.BeastId=Fall?0:Id;S.Region=Deep?0:Id;S.Formation=0;
        S.Reset(EWatch::Battle);
        S.Clock=Tools?4.81f:1.f;
        S.Pilot=FVector(0.,0.,0.);
        const double Separation=Deep||Fall?252.:Tools?(Slot==1?58.:Slot==0?145.:151.):147.;
        S.Foe=FVector(Separation,0,0);
        S.Boat=FVector(111.,99.,0.);
        S.Left=S.Requested=Slot;
        S.Attack(ELeviathan::Recover,14.f);
        S.CameraMode=Tools?(Slot==1||Deep?4:0):4;
        if(Deep){S.Locked=false;S.Pitch=-26.f;}
        S.Physics.Initialize(S);
        Stage->OnLaunch=false;
        if(Tools)UE_LOG(LogTemp,Display,TEXT("TIDE ordnance f=%d id=%d slot=%d test=%d"),Frame,Id,Slot,I);
    }
    if(Tools){
        Input.Harpoon=Slot==0&&J==12;
        Input.Line=J>=12&&J<(Slot==0?86:42);
        Input.Anchor=Id==1&&Slot==0&&J>=30&&J<86;
        S.Hidden=J>=92;
        if(J==96&&!Deep)S.CameraMode=4;
    }else if(Fall){
        S.Hidden=true;
        if(J==5||J==16||J==27){
            S.Physics.LastContact.Surface=0;
            S.Physics.LastContact.At=S.Pilot+FVector(10.,5.,0.);
            S.Receive(I>=6?41.f:26.f);
        }
        Input.Dash=I/3==1&&J==41;
        if(I/3==1)S.CameraMode=2;
    }else{
        Input.Forward=J>12&&J<88?.69f:0.f;
        Input.Dash=J==33;
        Input.Charge=J>=92&&J<122;
        Input.Punch=J==92;
        S.Hidden=J<162;
        S.CameraMode=J<150?4:J<183?0:1;
        if(QA==TEXT("waterlook")){Stage->SeaView=1+int(J/35);S.Hidden=true;S.CameraMode=0;}
    }
    if(J%15==0&&Stage->Pool){
        const auto& Basin=*Stage->Pool;
        UE_LOG(LogTemp,Display,TEXT("TIDE pool f=%d at=%d:%d stamp=%d wave=%d peak=%.3f Hs=%.3f ms=%.4f lens=%.1f water=%.2f down=%.3f rise=%.3f hp=%.2f damage=%.2f"),
            Frame,I,J,Basin.Stamps,Basin.Waves,Basin.Peak,OceanState::SignificantHeight(S),Basin.Cost*1000./FMath::Max(1,Basin.Tick),
            Stage->Lens.At.Z,OceanState::Height(S,Stage->Lens.At),S.Physics.Motion.Down,S.Physics.Motion.Rise,S.Health,S.BossMax-S.Boss);
    }
    if(Series||(Tools&&(J==10||J%5==3||(J>=41&&J<=67)||(J>=16&&J<=34&&Slot==0)))||
       (Fall&&J%5==2)||(!Tools&&!Fall&&J%7==5))
        Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}
