#pragma once
#include "Sounding.h"

struct FTideStage;

// The player's state always contains the current contact. Tracks store the two
// *other* creatures. A switch exchanges the creature, never a pilot, a salvo,
// a rotor, a score, or the convoy. ID-indexed arrays survive every exchange.
struct FTactical
{
    FSounding Tracks[2],Escorts[2];
    int32 Opening=0,Count=0,Friends=0,Sunk=0,Manual=0,Automatic=0,SideHits=0,AssistHits=0;
    int32 Intercept[3]{},Engage[3]{};
    float LastSeen[3]{},Decide[3]{},ExposedFor[3]{},Shift=0;
    uint8 Slash[3]{},Surge[3]{};
    bool Engaged=false,Drawing=false;
    void Begin(FSounding& Leader);
    void Leave(FSounding& Leader);
    void Update(FSounding& Leader,float Dt,const FOrder& Order);
    bool Cycle(FSounding& Leader,bool Auto=false);
    void Draw(FTideStage& Stage,const FSounding& Leader);
    FSounding& Contact(FSounding& S,int32 Id);
    FSounding& Pilot(FSounding& S,int32 Id);
    const FSounding& Contact(const FSounding& S,int32 Id) const;
    int32 Surviving()const{return Count-Sunk;}
    void Step(FSounding& S,float Dt,const FOrder& Order);
    void Hunt(FSounding& S,FSounding& Beast,float Dt);
    void Escort(FSounding& S,FSounding& Wing,float Dt,const FSwimmer* Before);
    void Separation(FSounding& S,float Dt,const FSwimmer* Before=nullptr);
    void Elimination(FSounding& S);
    void InterceptOthers(FSounding& S,FSounding& Operator,const FMachine& Old,
                         const FSwimmer* Before,float Dt,bool Slammed);
    void Sink(FSounding& Beast,float Dt);
    void Settle(FSounding& S,float Dt);
    void Relay(FSounding& S,FSounding& Guest,float Scale);
};
bool RunFlotillaTrials(const FString& Path);
