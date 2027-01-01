#pragma once
#include "CoreMinimal.h"
#include "UObject/StrongObjectPtr.h"
#include "Components/AudioComponent.h"
#include "Sound/SoundWaveProcedural.h"
#include "Sounding.h"

struct FTideAudio
{
    static constexpr int32 Rate=48000;
    struct FClip
    {
        int32 Offset=0,Frames=0;
    };
    struct FVoice
    {
        FName Name;
        FClip Clip;
        double Position=0;
        float Speed=1,Gain=1,Pan=0,LP=1,Low[2]={},Fade=1;
        int32 Delay=0;
        bool UI=false,Stolen=false;
    };
    struct FBed
    {
        FClip Clip;
        int32 Position=0;
        float Gain=0;
    };
    TStrongObjectPtr<USoundWaveProcedural> Stream;
    TStrongObjectPtr<UAudioComponent> Device;
    TMap<FName,FClip> Clips;
    TArray<FVoice> Voices;
    TArray<uint8> Data;
    TArray<float> Accum,Direct;
    TArray<int16> Output;
    TUniquePtr<FArchive> Writer;
    FBed Gale,Cab,Cover,Battle,Loss,Relief;
    struct FAirflow
    {
        double Vanes=0., Gear=0., Stator=0.;
        float RPM=0,Volume=0,Air=0,Low=0,High=0,Oil=0,Last=0,Resonance=0;
        float Bass=0,Shell=0,Release=0;
        uint32 Random=0;
    };
    FAirflow Spools[2];
    int MotorId=-1;
    float DetailPan=0;
    void Fans(int32 Frames,const FSounding& S,bool Cockpit,bool Paused);
    FRandomStream Dice{2608};
    FName Playback;
    int64 Written=0,Cursor=0;
    int32 Spawned=0,Missed=0;
    float Music=0,Fx=0,Muffle=0,Impact=0,Lightning=0,Repeat=0,SeaLow[2]={},HP[2]={};
    float Peak=0,WarnTime=0;
    bool HadLine=false,Triggered=false;
    bool Start(UWorld* World,const FString& Capture);
    void Mix(int32 Frames,const FSounding& S,bool Cockpit);
    void Update(const FSounding& S,FVector Eye,FVector Side,bool Cockpit,int32 Samples=0);
    void End();
};
