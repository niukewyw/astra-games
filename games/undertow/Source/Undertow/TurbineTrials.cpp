#include "TideMode.h"
#include "TideManifest.h"
#include "TideStage.h"

// Exercise the normal hangar controls against fully evaluated, loaded meshes.
// This uses the same transforms as play. No estimates from model dimensions.
namespace UndertowBench
{
    static double Bottom(const FBoneSet& Frame,FName Name)
    {
        auto* C=Frame.Get(Name);
        if(!C||!C->IsVisible())return 999.;
        double Low=999.;
        const auto Transform=C->GetComponentTransform();
        for(int32 I=0;I<C->GetNumSections();++I){
            const auto* Sec=C->GetProcMeshSection(I);
            if(!Sec||!Sec->bSectionVisible)continue;
            for(const auto& V:Sec->ProcVertexBuffer)
                Low=FMath::Min(Low,Transform.TransformPosition(V.Position).Z*.01);
        }
        return Low;
    }
    static float Smooth(int32 Frame,int32 Begin,int32 End)
    {
        return FMath::SmoothStep(float(Begin),float(End),float(Frame));
    }
    static void Dock(FSounding& S,int32 Choice){
        S.FrameId=Choice;
        S.BeastId=Choice;
        S.Gallery=0;
        S.Clay=false;
        S.Anim=false;
        S.Hidden=false;
        OceanLog::Mount(S);
        OceanLog::Inspect(S);
    }
}

void ATideMode::PlantTests()
{
    using namespace UndertowBench;
    constexpr int32 Span=287;
    if(Frame==7)Enter(EWatch::Hangar);
    if(Frame<7)return;
    const int32 Id=(Frame-7)/Span,N=(Frame-7)%Span;
    if(Id>=3){FPlatformMisc::RequestExit(false);return;}
    auto& B=Stage->Rig;
    if(N==0)Dock(S,Id);
    if(N==19)Snapshot(FString::Printf(TEXT("M0%d-house"),Id+1));
    if(N==22)OceanLog::ShowEngine(S);
    if(N==43)Snapshot(FString::Printf(TEXT("M0%d-pair"),Id+1));
    if(N==48)OceanLog::Bank(S,-1);
    if(N==69)Snapshot(FString::Printf(TEXT("M0%d-port"),Id+1));
    if(N==72)S.Engine.Prime=true;
    if(N==88)Snapshot(FString::Printf(TEXT("M0%d-spool"),Id+1));
    if(N==104)OceanLog::Bank(S,1);
    if(N==127)Snapshot(FString::Printf(TEXT("M0%d-starboard"),Id+1));
    if(N==128)S.Engine.Prime=false;
    if(N==147)OceanLog::Bank(S,1);
    if(N==154){S.Anim=false;S.Hidden=true;}
    if(N==162)Snapshot(FString::Printf(TEXT("M0%d-coast"),Id+1));
    if(N==166){S.Anim=true;S.Hidden=false;OceanLog::Inspect(S);}
    if(N==171)Input.Want=0;
    if(N==198)Input.Want=1;
    if(N==221)Snapshot(FString::Printf(TEXT("M0%d-sword"),Id+1));
    if(N==226)Input.Want=2;
    if(N==265)Snapshot(FString::Printf(TEXT("M0%d-gun"),Id+1));

    if(N<2)return;
    const double Z=FMath::Min(Bottom(B,"BladeC"),Bottom(B,"Muzzle"));
    const double Feet=FMath::Min(Bottom(B,"FootS"),Bottom(B,"FootP"));
    const bool Touch=Z<-.005||FMath::Abs(Feet)>.005;
    const auto Rotor=B.Get("RotorP");
    const auto Aux=B.Get("AuxP");
    const auto Star=B.Get("RotorS");
    const double Rotation=Rotor?Rotor->GetRelativeRotation().Roll:-1000.;
    const double SignedError=FRotator::NormalizeAxis(Rotation-S.Engine.Phase[0]);
    const bool Broken=S.EngineView&&N!=22&&(!Rotor||!Star||FMath::Abs(SignedError)>.01||
        FMath::Abs(FRotator::NormalizeAxis(Star->GetRelativeRotation().Roll+S.Engine.Phase[1]))>.01||
        (Id==0&&(!Aux||FMath::Abs(FRotator::NormalizeAxis(Aux->GetRelativeRotation().Roll+S.Engine.Secondary[0]))>.01)));
    if(Touch||Broken||N%6==1){
        UE_LOG(LogTemp,Display,TEXT("TIDE plant id=%d n=%d bank=%d prime=%d active=%d rpm=%.3f rotor=%.3f expected=%.3f pressure=%.3f jet=%.3f h=%.3f boot=%.4f arm=%d touch=%d broken=%d"),
            Id,N,S.Engine.Bank,S.Engine.Prime,S.Anim,S.Engine.RPM[0],Rotation,S.Engine.Phase[0],S.Engine.Pressure,S.Engine.Nozzle,Z,Feet,S.Left,Touch,Broken);
    }
}

void ATideMode::SeaRoom()
{
    using namespace UndertowBench;
    // Three different platforms, one continuous stream of game frames and mix.
    // Joystick, wheel and ordinary controls are used for the camera. Damage and
    // outcomes are entirely determined by simulation.
    constexpr int32 Lead=78;
    constexpr int32 Section=866;
    const int32 Id=(Frame-Lead)/Section;
    const int32 N=(Frame-Lead)%Section;
    if(Frame==57){S.Cursor=1;S.Emit(EBeat::Click,S.Pilot);}
    if(Frame>=Lead && Id>=3){FPlatformMisc::RequestExit(false);return;}
    if(Frame>=Lead){
        if(N==0){
            if(Id>0)Enter(EWatch::Title);
            S.FrameId=Id;S.BeastId=Id;S.Formation=Id;S.Region=Id;
            Enter(EWatch::Hangar);Dock(S,Id);
            S.Orbit=-164.f;S.Anim=true;
        }
        if(N<88){
            Input.Right=.58f-.17f*Smooth(N,18,84);
            if(N==52)S.Hidden=true;
        }
        if(N==88){OceanLog::ShowEngine(S);S.Hidden=false;S.Emit(EBeat::Click,S.Pilot,.54f);}
        if(N>=88&&N<162)Input.Right=-.29f;
        if(N==149)S.Engine.Prime=true;
        if(N==162){OceanLog::Bank(S,Id==1?1:-1);S.Hidden=true;}
        if(N>=162&&N<244){
            Input.Right=(Id==1?-.32f:.31f);
            if(N==207)S.Engine.Prime=false;
        }
        if(N==244){S.Gallery=1;OceanLog::Inspect(S);S.Hidden=false;S.Emit(EBeat::Click,S.Pilot,.4f);}
        if(N>=244&&N<334){
            Input.Right=-.79f;
            if(N==292)S.Hidden=true;
        }
        if(N==334){S.Hidden=false;Enter(EWatch::Sortie);}
        if(S.Page==EWatch::Battle){
            const float T=S.Elapsed;
            Input=S.Autopilot(true);
            // Close to fighting distance, then expose the pilot's instruments.
            if(Id==0){
                if(T<3.37f){
                    Input=FOrder();Input.Want=1;Input.Forward=1;Input.Right=-.194f;
                    Input.Dash=(T>.641f&&T<.677f);
                }else if(T<6.69f){
                    Input.Want=1;Input.Charge=false;Input.Line=(T<4.34f)||(T>5.07f&&T<5.83f);
                    Input.Forward=S.Range()>57?1.f:.06f;
                }else if(T<10.71f){
                    Input.Want=0;Input.Line=true;Input.Anchor=T>8.24f;
                }
            }else if(Id==1){
                if(T<5.27f){
                    Input.Want=0;Input.Line=T>.49f;Input.Anchor=T>1.36f;Input.Forward=S.Range()>71?.71f:0.f;
                }
                if(T>6.71f&&T<6.745f)Fleet.Cycle(S);
            }else if(T>5.83f && T<5.865f)Fleet.Cycle(S);
            const int32 Cam=Id==2?(T<2.86?3:T<6?0:T<9.4?1:T<12.64?2:3):
                             Id==1?(T<2.79?2:T<6?1:T<9.71?0:3):
                                    (T<2.6?2:T<6.79?0:T<10.16?1:2);
            if(S.CameraMode!=Cam){S.CameraMode=Cam;S.Emit(EBeat::Click,S.Pilot,.47f);}
            S.Hidden=T>11.62 && !(Id==2&&T>12.68);
        }
    }
    if(Frame%30==0)UE_LOG(LogTemp,Display,TEXT("TIDE presentation f=%d mech=%d page=%d drive=%d bank=%d rpm=%.1f phase=%.1f cam=%d tool=%d range=%.1f hp=%.1f hull=%.1f foe=%.1f hits=%d swords=%d shots=%d"),
        Frame,S.FrameId,int32(S.Page),S.EngineView,S.Engine.Bank,S.Engine.RPM[0],S.Engine.Phase[0],S.CameraMode,S.Left,S.Range(),S.Health,S.Shell,S.Boss,S.Hits,S.Physics.SwordHits,S.Physics.RailHits);
    if(QA==TEXT("drivefilm")||Frame%15==11)Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}
