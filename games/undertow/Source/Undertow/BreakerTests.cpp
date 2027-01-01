#include "TideMode.h"
#include "TideStage.h"
#include "Reservoir.h"
#include "HAL/PlatformMisc.h"
#include "HAL/PlatformTime.h"

// Reproducible fixtures with live contact, ballistic and fluid integration.
// Sent only to the quality assurance harness, not played as mission footage.
//  Nine sections: cut a crest, dive/breach, strike a passenger hull at three
// bearings. No direct health, heave, force, depth or water writes.
void ATideMode::BreakerTests()
{
    const bool Perf=QA==TEXT("surfcost"),Full=QA==TEXT("washfilm");
    const int Timeline=Full?(Frame+1)/2:Frame;
    if(Timeline<=30)return;
    if(Perf){
        constexpr int Period=405;
        const int Pass=(Frame-31)/Period,K=(Frame-31)%Period;
        if(Pass>=3){FPlatformMisc::RequestExit(false);return;}
        if(K==0){
            Fleet.Leave(S);
            S.Region=S.FrameId=S.BeastId=S.Formation=Pass;
            S.Reset(EWatch::Battle);
        }
        Input=S.Autopilot(true);
        S.CameraMode=K<163?0:K<298?4:1;
        if(K>=90){
            static double Last=0.;
            static TArray<double> Timings;
            const double Now=FPlatformTime::Seconds();
            if(K==90){Timings.Reset();}
            else Timings.Add((Now-Last)*1000.);
            Last=Now;
            if(K==Period-1){
                double Sum=0.;for(auto X:Timings)Sum+=X;
                Timings.Sort();
                UE_LOG(LogTemp,Display,TEXT("TIDE surf cpu wall formation=%d n=%d frame ms median=%.3f p95=%.3f p99=%.3f max=%.3f mean=%.3f fps=%.1f"),
                    Pass,Timings.Num(),Timings[Timings.Num()/2],Timings[Timings.Num()*95/100],Timings[Timings.Num()*99/100],Timings.Last(),Sum/Timings.Num(),1000.*Timings.Num()/Sum);
            }
        }
        return;
    }
    constexpr int Episode=555;
    if(Timeline>30+3*Episode){
        if(Timeline>32+3*Episode)FPlatformMisc::RequestExit(false);
        return;
    }
    const int I=(Timeline-31)/Episode,N=(Timeline-31)%Episode;
    const bool Edge=N<125,Plunge=!Edge&&N<395;
    const int J=Edge?N:Plunge?N-125:N-395;
    const int View=Edge?7:Plunge?8:9;
    if(J==0&&(!Full||Frame%2)){
        Fleet.Leave(S);
        S.Formation=0;S.Region=S.FrameId=S.BeastId=I;
        S.Reset(EWatch::Battle);
        S.Clock=3.9f;S.Left=S.Requested=1;
        S.Pilot=FVector::ZeroVector;S.Foe=FVector(161.,0.,0.);
        S.CameraMode=4;
        if(Edge){
            S.Attack(ELeviathan::Recover,12.f);
            S.Locked=false;S.Pitch=-41.f;
        }else if(Plunge){
            S.Foe=FVector(145.,0.,0.);
            S.Attack(ELeviathan::Plunge,1.8f);
        }else{
            S.Pilot=FVector(-125.,-85.,0.);
            // Keep K02's 102 m broadside and 90-degree bearing; the eastern
            // start would put TailB through the ice before the first step.
            if(I==1)S.Boat=FVector(-168.,22.,0.);
            const double Angle=I==0?180.:I==1?90.:315.;
            S.Foe=S.Boat+FRotator(0,Angle,0).Vector()*102.;
            S.FoeYaw=FRotator::NormalizeAxis(Angle+180.);
            S.Attack(ELeviathan::Rush,5.9f);
        }
        S.Physics.Initialize(S);
        Stage->OnLaunch=false;
        UE_LOG(LogTemp,Display,TEXT("TIDE wet shot f=%d id=%d case=%d"),Frame,I,View);
    }
    if(Edge){
        Input.Line=J>=23&&J<53;
        Input.Crouch=I==1;
    }
    S.Hidden=true;
    Stage->SeaView=View;
    const auto& G=S.Physics;
    const auto End=I==1?G.Machine.HammerFace:G.Machine.CutTip;
    if(J%3==1&&(!Full||Frame%2)){
        UE_LOG(LogTemp,Display,TEXT("TIDE wet f=%d id=%d case=%d j=%d t=%.3f clock=%.3f z=%.2f air=%d sub=%d edge=%.3f load=%.3f tide=%.3f heave=%.3f pitch=%.3f roll=%.3f hull=%.1f"),
            Frame,I,View,J,S.Elapsed,S.Clock,G.Depth,int32(G.InAir),int32(S.Underwater()),G.MechWater.EdgeWet,G.MechWater.EdgeLoad,
            End.Z-OceanState::Height(S,End),G.Heave,G.Pitch,G.Roll,S.Shell);
    }
    if(Full||J%6==1||(Edge&&J>=54&&J<70)||(!Edge&&!Plunge&&J>=25&&J<=44))Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}
