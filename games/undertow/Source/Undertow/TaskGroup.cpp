#include "Tactical.h"
#include "TideStage.h"
#include "HarbourFX.h"
#include "Materials/MaterialInstanceDynamic.h"

void FTactical::Draw(FTideStage& Stage,const FSounding& S)
{


    if(!Engaged){
        if(!Drawing)return;
        Drawing=false;
        for(int I=0;I<3;I++){
            if(I!=S.FrameId)Stage.Machines[I].Hide(true);
            if(I!=S.BeastId)Stage.Fauna[I].Hide(true);
        }
        for(int I=0;I<2;I++){
            if(Stage.Tows[I])Stage.Tows[I]->SetVisibility(false);
        }
        return;
    }
    if(!Drawing){
        UE_LOG(LogTemp,Display,TEXT("TIDE deployed squad %dv3 M%02d K%02d sector %d"),Friends+1,S.FrameId+1,Opening+1,S.Region);
    }
    Drawing=true;
    for(int I=0;I<2;I++){
        auto& E=Tracks[I];
        auto& Body=Stage.BeastModel(E.BeastId);
        const bool Dissolved=E.Boss<=0&&E.MoveTime>4.7f;
        Body.Hide(Dissolved);
        FArticulation::Beast(Body,E.Physics.Animal);
        Body.Surface->SetVectorParameterValue("Impact",FLinearColor(S.Hidden?0.f:E.LastHit*.34f,0.f,FMath::Max(E.LastHit,FMath::Square(E.Windup())),0.f));
        if(I>=Friends){
            if(Stage.Tows[I])Stage.Tows[I]->SetVisibility(false);
            for(int J=0;J<3;J++)if(J!=S.FrameId)Stage.Machines[J].Hide(true);
            continue;
        }
        auto& A=Escorts[I];
        auto& Machine=Stage.FrameModel(A.FrameId);
        Machine.Hide(false);
        FArticulation::Rig(Machine,A);
        A.Engine.Apply(Machine,A);
        if(Stage.Feedback&&S.Delta>0.f&&A.Health>0.f)A.Engine.Eject(Machine,A,*Stage.Feedback,S.Delta);
        Machine.Surface->SetVectorParameterValue("Impact",FLinearColor(S.Hidden?0.f:A.Hurt*.16f,A.Charge+A.Shock+A.Secondary*.36f,0,0));
        // Reuse the player's full length, arc-trimmed braided cable for the wing.
        if(!Stage.Tows[I])Stage.Tows[I]=Stage.Part(nullptr,Stage.Pelagic,true);
        float Saved=Stage.LineOut;
        Swap(Stage.Cable,Stage.Tows[I]);Swap(Stage.Rig,Machine);
        Stage.Hawsers(A);
        Swap(Stage.Cable,Stage.Tows[I]);Swap(Stage.Rig,Machine);
        Stage.LineOut=Saved;
    }
}
