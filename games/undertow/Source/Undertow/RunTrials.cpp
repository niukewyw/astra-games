#include "TideMode.h"
#include "TideStage.h"
#include "ContactReel.inl"
#include "Reservoir.h"
#include "PileReel.inl"
#include "HAL/PlatformMisc.h"

// Keep the input edges integral on both the 30 Hz review and 60 Hz film.
// The hull, steering, foot plants, brakes and weapon animation are live.
void ATideMode::RunTrials()
{
    const bool Full=QA==TEXT("stridefilm");
    const int Hz=Full?60:30;
    const int Period=136*Hz/10;
    const int Count=Frame-Hz-1;
    if(Count<0)return;
    const int Index=Count/Period;
    if(Index>=3){if(Count>3*Period+3)FPlatformMisc::RequestExit(false);return;}
    const int J=Count%Period;
    if(!J){
        Fleet.Leave(S);
        S.Region=S.FrameId=S.BeastId=Index;
        S.Formation=0;S.Reset(EWatch::Battle);
        S.Clock=3.9f;
        S.Left=S.Requested=1;
        S.Pilot={-222.,-56.,0.};S.Foe={352.,103.,0.};
        S.Heading=0;S.Locked=false;S.Pitch=-12.;
        S.Attack(ELeviathan::Recover,21.f);
        S.Physics.Initialize(S);
        S.Hidden=true;
        S.CameraMode=0;Stage->SeaView=10;Stage->OnLaunch=false;
        UE_LOG(LogTemp,Display,TEXT("TIDE stride start f=%d id=%d hz=%d"),Frame,Index,Hz);
    }
    auto In=[&](int A,int B){return J>=A*Hz/10&&J<B*Hz/10;};
    if(In(8,65)||In(86,124))Input.Forward=1.f;
    if(In(47,65))Input.Right=1.f;
    if(In(65,75))Input.Forward=-1.f;
    Input.Sprint=In(20,65)||In(86,124);
    Input.Line=In(106,113);
    auto& P=S.Physics;auto& G=P.Motion;
    if(J%(Hz/10)==0){
        UE_LOG(LogTemp,Display,TEXT("TIDE stride f=%d id=%d j=%d t=%.4f run=%.4f brake=%.4f lean=%.4f bank=%.4f strides=%d step=%d speed=%.4f d0=%.5f d1=%.5f dash=%.4f engine=%.4f attack=%.4f down=%.4f"),
            Frame,Index,J,S.Elapsed,G.Run,G.RunBrake,G.RunLean,G.RunBank,G.Strides,S.StepIndex,
            S.PilotV.Size2D(),P.MechWater.FootLoad[0],P.MechWater.FootLoad[1],S.Dash,S.Engine.Fraction,
            FMath::Max(S.Sweep,S.Secondary),G.Down);
    }
    if(Full||J%10==0)Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}

void ATideMode::ContactTrials()
{
    using namespace TideWitness;
    const bool Full=FullSpeed();
    const int32 Rate=Full?60:30;
    const int32 Count=Frame-Rate-1;
    if(Count<0)return;
    const int32 Period=Total*Rate/10;
    const int32 Section=Count/Period;
    if(Section>=3){
        if(Count>3*Period+3)FPlatformMisc::RequestExit(false);
        return;
    }
    int32 J=Count%Period,Cut=0;
    while(Cut<3&&J>=Duration[Cut]*Rate/10){J-=Duration[Cut]*Rate/10;++Cut;}
    if(!J){
        Fleet.Leave(S);
        TideWitness::Start(S,Section,Cut);
        Stage->SeaView=11+Cut;
        Stage->OnLaunch=false;
    }
    Input=TideWitness::Drive(Cut,J,Rate,Section,&S);
    if(J%(Rate/10)==0){
        const auto& P=S.Physics;
        const auto& M=P.Motion;
        UE_LOG(LogTemp,Display,TEXT("TIDE contact f=%d zone=%d shot=%d j=%d t=%.4f pilot=%.3f,%.3f foe=%.3f,%.3f speed=%.3f run=%.3f down=%.4f rise=%.4f falls=%d strikes=%d health=%.1f damage=%.1f hull=%.1f load=%d dx=%.5f,%.5f,%.5f"),
            Frame,Section,Cut,J,S.Elapsed,S.Pilot.X,S.Pilot.Y,S.Foe.X,S.Foe.Y,S.PilotV.Size2D(),M.Run,M.Down,M.Rise,M.Falls,
            S.Hits,S.Health,S.BossMax-S.Boss,S.Shell,P.ContactSteps,P.PilotCorrection.Size(),P.AnimalCorrection.Size(),P.BoatCorrection.Size());
    }
    // Keep dense pairs around the submerged hit and the rail mist in
    // the low-volume review too. Useful when an emitter lives < 0.2 s.
    const bool Spray=QA==TEXT("contactproof")&&((Frame>=1465&&Frame<=1489)||(Frame>=2455&&Frame<=2503));
    if(QA==TEXT("contactfilm")||J%(Rate/5)==0||Spray)
        Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}

// One displayed pose per physical step. The review is deliberately at
// half-speed, so even a single step of simultaneous pressure is visible.
// No post-solve transforms or changes to the solver are made for filming.
namespace PileWatch
{
    constexpr int32 FirstFrame=61;
    constexpr int32 Sequence=480;
    constexpr int32 Frames=3*Sequence;
}
void ATideMode::PileStart()
{
    const int32 Time=Frame-PileWatch::FirstFrame;
    if(Time<0)return;
    if(Time>=PileWatch::Frames){
        if(Time>=PileWatch::Frames+4)FPlatformMisc::RequestExit(false);
        return;
    }
    const int32 MapIndex=Time/PileWatch::Sequence;
    const int32 Phase=Time%PileWatch::Sequence;
    if(!Phase){
        Fleet.Leave(S);
        S=MoveTemp(*MakeUnique<FSounding>());
        Fleet=MoveTemp(*MakeUnique<FTactical>());
        if(!Stage->Pool)Stage->PreparePool(S);
        const int32 Id=FerryPinch::RunId(MapIndex,MapIndex+1);
        FerryPinch::Begin(S,Fleet,*Stage->Pool,MapIndex,Id);
        Stage->SeaView=15;
        Stage->OnLaunch=false;
        UE_LOG(LogTemp,Display,TEXT("TIDE pile start f=%d zone=%d id=%d"),Frame,MapIndex,Id);
    }
    Input=FerryPinch::Order(S,Phase+1);
    if(QA==TEXT("pilefilm")||Phase%18==0||(Phase>=136&&Phase<=150))
        Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}
void ATideMode::PileLog()
{
    const int32 Time=Frame-PileWatch::FirstFrame;
    if(Time<0||Time>=PileWatch::Frames)return;
    const int32 Phase=Time%PileWatch::Sequence;
    const auto& P=S.Physics;
    UE_LOG(LogTemp,Display,TEXT("TIDE pile f=%d zone=%d tick=%d mask=%d t=%.6f centre=%.6f,%.6f,%.6f tilt=%.6f,%.6f,%.6f pilot=%.5f,%.5f main=%.5f,%.5f side=%.5f,%.5f hull=%.3f"),
        Frame,S.Region,Phase+1,int32(P.FerryLoadMask),S.Elapsed,S.Boat.X,S.Boat.Y,P.Heave,P.Pitch,P.HullYaw,P.Roll,
        S.Pilot.X,S.Pilot.Y,S.Foe.X,S.Foe.Y,Fleet.Tracks[0].Foe.X,Fleet.Tracks[0].Foe.Y,S.Shell);
}

// Close view of the outboard stair rail. Same start and live controller as
// the wide shot. We sample every physics step, not just the end of a frame.
void ATideMode::TrimTrials()
{
    constexpr int32 Length=12*TideWitness::Duration[2];
    const int32 Count=Frame-61;
    if(Count<0)return;
    if(Count>=2*Length){
        if(Count>=2*Length+4)FPlatformMisc::RequestExit(false);
        return;
    }
    const int32 Area=(Count/Length)*2;
    const int32 J=Count%Length;
    if(!J){
        Fleet.Leave(S);
        S=MoveTemp(*MakeUnique<FSounding>());
        TideWitness::Start(S,Area,2);
        Stage->SeaView=16;
        Stage->OnLaunch=false;
    }
    Input=TideWitness::Drive(2,J,120,Area,&S);
    const int32 Phase=J-(Area==0?348:96);
    if(Phase<0||Phase>=192)return;
    if(QA==TEXT("trimfilm")||Phase%8==0||(Area==0?(J>=451&&J<=474):(J>=172&&J<=207)))
        Snapshot(FString::Printf(TEXT("Frame%05d"),Phase+1+(Area?192:0)));
}

// Exercise the player cameras, including intentional mode cuts, without
// introducing any custom lens transform or hiding battle participants.
void ATideMode::LensTrials()
{
    constexpr int32 Section=1200;
    constexpr int32 Solo=468;
    const int32 Age=Frame-61;
    if(Age<0)return;
    if(Age>=3*Section){
        if(Age>=3*Section+4)FPlatformMisc::RequestExit(false);
        return;
    }
    const int32 Zone=Age/Section;
    const int32 J=Age%Section;
    if(!J||J==Solo){
        Fleet.Leave(S);
        S=MoveTemp(*MakeUnique<FSounding>());
        Fleet=MoveTemp(*MakeUnique<FTactical>());
        if(!J){
            TideWitness::Start(S,Zone,0);
            S.CameraMode=1;
        }else{
            S.Region=S.FrameId=S.BeastId=Zone;
            S.Formation=2;S.Reset(EWatch::Battle);
            Fleet.Begin(S);
            S.CameraMode=4;
        }
        Stage->OnLaunch=false;
        Stage->SeaView=0;
        S.Selected=0;
        S.Hidden=true;
    }
    if(J<Solo){
        Input=TideWitness::Drive(0,J,60,Zone,&S);
        if(J==299)S.CameraMode=0;
        if(J==391){S.Selected=2;S.CameraMode=2;}
    }else{
        const int32 K=J-Solo;
        Input=S.Autopilot(true);
        if(K==105||K==244){
            S.Selected=S.Selected==0?2:0;
            Stage->OnLaunch=false;
        }
        if(K==265||K==610)Fleet.Cycle(S);
        if(K==322)S.CameraMode=0;
        if(K==417)S.CameraMode=3;
        if(K==486)S.CameraMode=1;
        if(K==586)S.CameraMode=2;
        if(K==653)S.CameraMode=4;
    }
    if(QA==TEXT("helmfilm")||J%12==0||J==299||J==391||J==573||J==712)
        Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}

// Three unbroken controller takes at the physics rate. Only the lens cuts.
// Keep the exact input timeline in high-angle and close camera passes.
void ATideMode::LineTrials()
{
    constexpr int32 Frames=432;
    const int32 Time=Frame-61;
    if(Time<0)return;
    if(Time>=Frames*3){
        if(Time>=Frames*3+4)FPlatformMisc::RequestExit(false);
        return;
    }
    const int32 Id=Time/Frames;
    const int32 J=Time%Frames;
    if(!J){
        Fleet.Leave(S);
        S=MoveTemp(*MakeUnique<FSounding>());
        Fleet=MoveTemp(*MakeUnique<FTactical>());
        S.Region=S.FrameId=S.BeastId=Id;
        S.Formation=0;
        S.Reset(EWatch::Battle);
        S.Pilot=FVector::ZeroVector;
        S.Foe=FVector(150.,0.,0.);
        S.Left=S.Requested=0;
        S.Clock=3.9f;S.Hidden=true;S.CameraMode=0;
        S.Attack(ELeviathan::Recover,12.f);
        S.Physics.Initialize(S);
        Stage->OnLaunch=false;
    }
    Input.Line=J>=60&&J<352;
    Input.Anchor=Id==1&&J>=134&&J<352;
    Stage->SeaView=J<96||J>=330?17:J<192?18:19;
    if(QA==TEXT("linefilm")||J%6==0||(J>=80&&J<136)||(J>=344&&J<390))
        Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}

void ATideMode::LogLineTrial()const
{
    const int32 J=Frame-61;
    if(J<0||J>=432*3)return;
    const auto& L=S.Physics.Line;
    const auto& M=S.Physics.Machine;
    const auto& C=L.Shoe;
    const auto Front=C.Set?C.Pose.TransformPosition({0.,0.,-1.2}):M.Socket;
    const auto Tail=C.Set?C.Eye:M.Socket;
    const double Error=S.Linked&&L.Link>=0?FVector::Distance(L.Hook,S.Physics.Animal.Point(L.Link,L.Grip)):0.;
    int32 Mask=0;
    for(const auto& Cue:S.Cues){
        if(Cue.Kind==EBeat::Launch)Mask|=1;
        if(Cue.Kind==EBeat::Catch)Mask|=2;
        if(Cue.Kind==EBeat::Conduction)Mask|=4;
        if(Cue.Kind==EBeat::Snapped)Mask|=8;
    }
    UE_LOG(LogTemp,Display,TEXT("TIDE launchline f=%d mech=%d tick=%d cam=%d live=%d link=%d joint=%d cue=%d load=%.6f error=%.8f grip=%.5f,%.5f,%.5f nose=%.5f,%.5f,%.5f eye=%.5f,%.5f,%.5f"),
        Frame,S.FrameId,J%432,Stage->SeaView,int32(L.Live),int32(S.Linked),L.Link,Mask,L.Load,Error,
        L.Hook.X,L.Hook.Y,L.Hook.Z,Front.X,Front.Y,Front.Z,Tail.X,Tail.Y,Tail.Z);
}
