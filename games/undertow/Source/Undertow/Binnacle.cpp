#include "TideStage.h"
#include "Tactical.h"
#include "Components/SceneCaptureComponent2D.h"

FBoneSet& FTideStage::BridgeModel(int32 Id)
{
    check(Id>=0&&Id<3);
    auto& Kit=Wheelhouses[Id];
    if(!Kit.Frame){
        auto Parts=Read(Id==0?TEXT("helm1"):Id==1?TEXT("helm2"):TEXT("helm3"));
        Kit=Install(Parts,NAME_None,Alloy(),false);
        Kit.Hide(true);
        if(Reflection)for(auto& Node:Kit.Links)Reflection->HideComponent(Node.Value);
        if(!Kit.Get("Cabin")||!Kit.Get("Sweep")||!Kit.Get("Echo")||!Kit.Get(Id==2?"BarP0":"DialP"))
            UE_LOG(LogTemp,Error,TEXT("TIDE missing bridge M0%d"),Id+1);
    }
    return Kit;
}
void FTideStage::Instruments(const FSounding& S)
{
    const auto& D=S.Engine;
    if(S.FrameId<2){
        const double DialSpan=S.FrameId==0?90.:70.;
        Cabin.Pose("DialP",FRotator(0,0,-133.+266.*D.RPM[0]/DialSpan));
        Cabin.Pose("DialS",FRotator(0,0,-133.+266.*D.RPM[1]/DialSpan));
        if(S.FrameId==1){
            // The three quadrant handles move under thrust demand, independently
            // of the governor needles' lag. Pivot points are at the console.
            Cabin.Pose("Lever0",FRotator(-14.f+35.f*(D.Pressure+D.Trim),0,0));
            Cabin.Pose("Lever1",FRotator(-14.f+24.f*D.Fraction+S.Dash*24.f,0,0));
            Cabin.Pose("Lever2",FRotator(-14.f+35.f*(D.Pressure-D.Trim),0,0));
        }
    }else{
        static const TArray<FName> Banks=[](){
            TArray<FName> Names;
            for(int Side=0;Side<2;Side++)for(int N=0;N<24;N++){
                Names.Add(FName(*FString::Printf(TEXT("Bar%s%d"),Side?TEXT("S"):TEXT("P"),N)));
            }
            return Names;
        }();
        for(int Side=0;Side<2;Side++){
            const int Mark=FMath::RoundToInt(D.RPM[Side]*24.f/FDuctDrive::Redline(S.FrameId));
            for(int N=0;N<24;N++)if(auto* Lamp=Cabin.Get(Banks[24*Side+N]))Lamp->SetVisibility(N<Mark);
        }
    }
    Cabin.Pose("Sweep",FRotator(0,0,FMath::Fmod(S.Clock*137.f,360.f)));
    auto Marker=[&](FName Id,FVector At,bool LiveMarker){
        if(auto* Fine=Cabin.Get(Id)){
            Fine->SetVisibility(LiveMarker);
            if(!LiveMarker)return;
            const FVector Dir=(At-S.Pilot).GetClampedToMaxSize2D(316.);
            const FVector Offset(0.,Dir|S.Broadside(),Dir|S.Forward());
            Cabin.Pose(Id,FRotator::ZeroRotator,Offset*(S.FrameId==1?.000272:.000321));
        }
    };
    Marker("Echo",S.Foe,S.Boss>0);
    Marker("Rescue",S.Boat,!S.Saved&&S.Shell>0);
    for(int I=0;I<2;I++){
        const bool Trio=Fleet&&Fleet->Engaged;
        const bool Formation=Trio&&Fleet->Friends>I;
        Marker(I?"Friend1":"Friend0",Formation?Fleet->Escorts[I].Pilot:FVector::ZeroVector,Formation&&Fleet->Escorts[I].Health>0);
        Marker(I?"Mark1":"Mark0",Trio?Fleet->Tracks[I].Foe:FVector::ZeroVector,Trio&&Fleet->Tracks[I].Boss>0);
    }
}
