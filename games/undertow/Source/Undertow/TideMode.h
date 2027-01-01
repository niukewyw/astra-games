#pragma once
#include "CoreMinimal.h"
#include "GameFramework/GameModeBase.h"
#include "Sounding.h"
#include "Tactical.h"
#include "TideMode.generated.h"

struct FTideStage;
struct FTideAudio;
struct FTideCommands;
UCLASS()
class UNDERTOW_API ATideMode : public AGameModeBase
{
    GENERATED_BODY()
public:
    ATideMode();
    virtual void BeginPlay() override;
    virtual void EndPlay(const EEndPlayReason::Type Reason) override;
    virtual void Tick(float DeltaSeconds) override;
    FSounding S;
    FTactical Fleet;
    FTideStage* Stage=nullptr;
    FTideAudio* Sound=nullptr;
    APlayerController* PC=nullptr;
    FOrder Input;
    FString QA,QAPath;
    int32 Frame=0,NextShot=0;
    float RealClock=0, DrawCost=0, DeltaAverage=.016f;
    bool Fitting=false;
    bool Preview=false,ExitArmed=false,Dirty=false,InControl=false;
    bool Pointer=false,MovePointer=false;
    bool UsingPad=false,StickActive=false;
    float MX=-1,MY=-1;
    int32 Hover=-1,ManualPage=0,StickX=0,StickY=0,Captured=-1;
    bool Dragging=false,Adjusting=false,HideBeforePause=false;
    void TestControls();
    void SyncPointer(const FTideCommands& Device);
    int32 MenuCount() const;
    void ReadInput(const FTideCommands& Device);
    void PageInput(const FTideCommands& Device);
    void Enter(EWatch Page);
    void Preferences(bool Write);
    void Assess(float DeltaSeconds);
    void TankTests();
    void BreakerTests();
    void RunTrials();
    void ContactTrials();
    void LineTrials();
    void LogLineTrial() const;
    bool LineTape() const{return QA==TEXT("lineproof")||QA==TEXT("linefilm");}
    bool PileTape() const{return QA==TEXT("pileproof")||QA==TEXT("pilefilm");}
    void PileStart();
    void PileLog();
    bool TrimTape() const{return QA==TEXT("trimproof")||QA==TEXT("trimfilm");}
    void TrimTrials();
    bool LensTape() const{return QA==TEXT("helmproof")||QA==TEXT("helmfilm");}
    void LensTrials();
    bool ContactTape() const{return QA==TEXT("contact")||QA==TEXT("contactproof")||QA==TEXT("contactfilm");}
    bool FullSpeed() const{return LineTape()||LensTape()||TrimTape()||PileTape()||QA==TEXT("contactfilm")||QA==TEXT("contactproof")||QA==TEXT("washfilm")||QA==TEXT("stridefilm");}
    bool WetTrial() const{return QA==TEXT("wash")||QA==TEXT("washfilm")||QA==TEXT("surfcost");}
    bool Tank() const{return QA==TEXT("outfit")||QA==TEXT("outfilm")||QA==TEXT("rolltest")||QA==TEXT("rollfilm")||QA==TEXT("sealevel")||QA==TEXT("waterlook");}
    bool Screening() const{return LineTape()||LensTape()||TrimTape()||PileTape()||ContactTape()||WetTrial()||Tank()||QA==TEXT("stride")||QA==TEXT("stridefilm")||QA==TEXT("demotape")||QA==TEXT("rehearse")||QA==TEXT("drivefilm")||QA==TEXT("driveproof")||QA==TEXT("bench");}
    void SeaRoom();
    void PlantTests();
    void Rehearse();
    int32 DemoEnd=0;
    void Snapshot(const FString& Label);
};
