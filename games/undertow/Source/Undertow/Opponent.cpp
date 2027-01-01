#include "Sounding.h"

namespace TideOpponent
{
    // Pack the same side for both operations. Keep weather, score and projectile
    // history with the pilot. A follower can sample this after its leader steps.
    template<typename T,typename F>
    static void Visit(FSounding& A,T& B,F Field)
    {
        Field(A.BeastId,B.BeastId);Field(A.Move,B.Move);Field(A.MoveTime,B.MoveTime);
        Field(A.MoveSpan,B.MoveSpan);Field(A.Foe,B.Foe);Field(A.FoeV,B.FoeV);
        Field(A.FoeYaw,B.FoeYaw);Field(A.AttackVec,B.AttackVec);Field(A.Mark,B.Mark);
        Field(A.SoundingPoint,B.SoundingPoint);Field(A.Boss,B.Boss);Field(A.BossMax,B.BossMax);
        Field(A.Strain,B.Strain);Field(A.Alarm,B.Alarm);Field(A.LastHit,B.LastHit);
        Field(A.WakeMemory,B.WakeMemory);
        Field(A.Phase,B.Phase);Field(A.Attacks,B.Attacks);Field(A.Pattern,B.Pattern);
        Field(A.Bouts,B.Bouts);Field(A.ImpactDone,B.ImpactDone);Field(A.Cargo,B.Cargo);
        Field(A.HitBoat,B.HitBoat);Field(A.Physics.Animal,B.Physics.Animal);
        Field(A.Physics.BeastWater,B.Physics.BeastWater);
        Field(A.Physics.PressureTime[1],B.Physics.PressureTime[1]);
        Field(A.Physics.AnimalCorrection,B.Physics.AnimalCorrection);
        Field(A.Physics.BodyRate,B.Physics.BodyRate);Field(A.Physics.Depth,B.Physics.Depth);
        Field(A.Physics.Tumble,B.Physics.Tumble);Field(A.Physics.TumbleSide,B.Physics.TumbleSide);
        Field(A.Physics.VerticalSpeed,B.Physics.VerticalSpeed);Field(A.Physics.InAir,B.Physics.InAir);
    }

    static void Detach(FSounding& S)
    {
        if(S.Linked||S.Physics.Throw)S.DropLine(.45f);
        auto& Line=S.Physics.Line;
        Line.Link=-1;
        Line.Load=Line.Overload=0;
        Line.Grip=FVector::ZeroVector;
        S.Physics.ReleaseGrip();
        S.Physics.Motion.ThrowTime=0;
        S.Physics.Motion.Throwing=false;
        S.Physics.LastContact=FBlow();
        // Keep the bolt's world position while it returns and the cannon round's
        // world velocity. Never carry the old attachment's local vertex index.
    }
}

void FSounding::SwapOpponent(FSounding& Other)
{
    if(this==&Other)return;
    TideOpponent::Detach(*this);
    TideOpponent::Detach(Other);
    TideOpponent::Visit(*this,Other,[](auto& A,auto& B){Swap(A,B);});
}

void FSounding::CopyOpponentFrom(const FSounding& Other)
{
    if(this==&Other)return;
    TideOpponent::Visit(*this,Other,[](auto& A,const auto& B){A=B;});
}

namespace TideOpponent
{
    static bool BeginSlice(FSounding& S,float Dt)
    {
        S.Delta=0.f;
        if(S.Page!=EWatch::Battle||Dt<=0.f||!S.Physics.Ready)return false;
        S.Delta=FMath::Min(Dt,.0833333f);
        S.Clock+=S.Delta;S.PageTime+=S.Delta;
        S.TacticalSlice=true;
        for(auto& Wave:S.Ripples)Wave.Age+=S.Delta;
        auto Fade=[&](float& Time,float Rate){Time=FMath::Max(0.f,Time-S.Delta*Rate);};
        Fade(S.SignalTime,1.f);Fade(S.Jolt,2.5f);Fade(S.Shake,2.8f);
        Fade(S.Flash,4.9f);Fade(S.Slow,1.f);Fade(S.Lightning,2.9f);
        return true;
    }
}

void FSounding::IntegrateFollower(float Dt,const FOrder& Input,const FSwimmer* GrabStart)
{
    if(!TideOpponent::BeginSlice(*this,Dt))return;
    Hurt=FMath::Max(0.f,Hurt-Delta*1.8f);
    ApplyLook(Delta,Input);
    FOrder Order=Input;
    float LeftTime=Delta;
    while(LeftTime>.00001f&&Health>0.f){
        const float StepSeconds=FMath::Min(1.f/120.f,LeftTime);
        LeftTime-=StepSeconds;Elapsed+=StepSeconds;
        Act(StepSeconds,Order);
        Physics.Step(*this,StepSeconds,true,GrabStart);
        GrabStart=nullptr;
        Order.Dash=Order.Shock=Order.Punch=Order.Harpoon=Order.Grab=false;
        Order.Want=-1;
    }
    TacticalSlice=false;
}

void FDynamics::StepEnemy(FSounding& S,float Dt)
{
    const FSwimmer Before=Animal;
    AnimalCorrection=FVector::ZeroVector;
    // The caller has supplied the selected pilot's current world-space
    // transforms. An untouched target is never simulated or displaced here.
    S.Think(Dt);
    BodyRate*=FMath::Exp(-Dt*3.5);
    VerticalMotion(S,Dt);
    SurfaceMotion(S,Dt);
    BeastWater.Beast(S,Animal,Dt);
    BeastWater.Resist(S.FoeV,S.Beast().Mass,Dt,false);
    if(S.Health>0.f&&!S.ImpactDone)EnemyContact(S,Dt,Machine,Before);
    else if(S.Move==ELeviathan::Rush&&!S.HitBoat)EnemyContact(S,Dt,Machine,Before);
}

void FSounding::IntegrateEnemy(float Dt)
{
    if(!TideOpponent::BeginSlice(*this,Dt))return;
    LastHit=FMath::Max(0.f,LastHit-Delta*1.65f);
    float LeftTime=Delta;
    while(LeftTime>.00001f&&Boss>0.f){
        const float StepSeconds=FMath::Min(1.f/120.f,LeftTime);
        LeftTime-=StepSeconds;Elapsed+=StepSeconds;
        Physics.StepEnemy(*this,StepSeconds);
    }
    TacticalSlice=false;
}
