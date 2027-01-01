#include "Sounding.h"

void FSounding::Select(int32 Which)
{
    if(Which<0 || Which>2 || Which==Requested)return;
    Requested=Which;Physics.Fire=false;
    if(Linked)DropLine(.48f);
    Drawn=false;Secondary=0;Released=true;
    ChangeTime=1.7f;
    Emit(EBeat::Shift,Pilot,.84f);
}
void FSounding::Transpose(float Dt)
{
    auto Dec=[Dt](float& X){X=FMath::Max(0.f,X-Dt);};
    auto& M=Physics.Motion;
    // FireControl is downstream of the mechanical solve. On a delayed
    // discharge the second tube is still recoiling from the first one.
    // Start its new pulse at the last physical position, not at zero.
    if(Afterglow>M.LastGlow)M.BufferStart=M.BufferSlide;
    Dec(Coils);Dec(SwapDelay);Dec(Afterglow);Dec(ChangeTime);
    M.LastGlow=Afterglow;
    const double SlidePhase=1.-FMath::Clamp(double(Afterglow)/.34,0.,1.);
    M.BufferSlide=FMath::Lerp(M.BufferStart,1.,FMath::SmoothStep(0.,.18,SlidePhase))*
        (1.-FMath::SmoothStep(.19,1.,SlidePhase));
    if(Left==1&&Physics.BladeBlocked&&Sweep>.09f){
        // Yield at the telescopic stages after the first hard stop, keeping
        // the original recovery timer even if the pilot changes targets.
        Extension=FMath::Max(0.f,Extension-Dt*4.8f);
        return;
    }
    if(Sweep>.107f||Afterglow>.083f||(Left==0&&Physics.Line.Live))return;
    // Retract a long tool before the chassis goes over. Its selected slot stays
    // intact, so the same implement returns after the support hand pushes off.
    if(Physics.Motion.Recovering()||Health<=0.f){
        // The emergency circuit folds the long blade promptly. Only after
        // the guard is inside its sleeve can the lateral ram return the fist.
        // Integrate both portions of a step crossing that mechanical stop.
        if(Left!=0){
            constexpr float Fast=5.42f;
            const float Fold=Left==1?FMath::Min(Dt,FMath::Max(0.f,Extension-.30f)/Fast):Dt;
            Extension=FMath::Max(0.f,Extension-Fast*Fold-1.8f*(Dt-Fold));
        }
        return;
    }
    if(Requested!=Left){
        Extension=FMath::Max(0.f,Extension-Dt*(Left==0?6.18f:2.97f));
        if(Extension<=0.f){Left=Requested;SwapDelay=.054f;}
    }else if(!SwapDelay && Extension<1.f){
        Extension=FMath::Min(1.f,Extension+Dt*(Left==0?5.54f:2.24f));
        if(Extension>=1){Emit(EBeat::Lock,Pilot,.73f);Jolt=.168f;}
    }
}
void FSounding::Weapons(float Dt,const FOrder& Order)
{
    if(Order.Want>=0)Select(Order.Want);
    Transpose(Dt);
    if(Sweep>0){
        const float Authority=1.f/(1.f+1.23f*Physics.MechWater.EdgeLoad);
        Sweep=FMath::Max(0.f,Sweep-Dt*(Physics.BladeResist>0?.22f:Authority));
    }
    if(Sweep<=0.f){Physics.BladeBlocked=false;Physics.BladeStop=0.f;}
    if(Physics.Fire||Left==0||Switching()||Sweep>0||Stun>0 || (Left==2 && (Cool>0||Coils>0||Physics.InFlight())))return;
    if(!Order.Line)LeftLock=false;
    if((Order.Line||Order.Harpoon)&&!LeftLock){
        if(Secondary==0)Emit(Left==2?EBeat::Precharge:EBeat::Servo,Pilot,.74f);
        const float WindRate=Left==1?(FrameId==0?1.41f:FrameId==1?1.16f:1.92f):
                                   (FrameId==0?1.32f:FrameId==1?.973f:.81f);
        Secondary=FMath::Min(1.f,Secondary+Dt*WindRate);
        Drawn=true;
    }
    if(Drawn && (!Order.Line || Secondary>=1.f)){
        Force=Secondary;
        Drawn=false;Secondary=0;LeftLock=Order.Line;
        if(Left==2){
            Physics.Fire=true;Physics.ShotPower=Force;
        }else{
            Sweep=1.01f;Cut=false;Physics.BladeBlocked=false;Slashes++;
            Emit(EBeat::Swipe,Pilot,.88f+Force*.38f);
            if(!Fastened && Range()<132.f)Impulse+=Forward()*(12.+23.*Force);
        }
    }
}
void FSounding::ContactDamage(bool Cannon,float Strength,const FBlow& Hit,int32 Tube,float Attenuation)
{
    float Dmg=Cannon?19.f+66.f*Strength:27.f+62.f*Strength;
    float Break=Cannon?16.f+21.f*Strength:9.f+18.f*Strength;
    if(Move==ELeviathan::Exposed)Dmg*=Cannon?1.35f:1.87f;
    if(Counter>0 && !Cannon){Dmg*=1.43f;Counter=0;}
    if(Cannon && Cargo && Strength>.71f)Break+=63.f;
    if(!Cannon && Move==ELeviathan::Rake && Windup()>.58f)Break=102;
    LastStrike=Hit.At;
    // Register once per animal per trigger. Separate hits still carry the
    // correct damage, pressure, impulse and every tube's own contact normal.
    const uint8 Bit=uint8(1u<<BeastId);
    if(!Cannon||!(Physics.Struck&Bit)){
        Hits++;Chain++;ChainBest=FMath::Max(ChainBest,Chain);ComboTime=4.1f;
        Capacitor=FMath::Min(100.f,Capacitor+(Cannon?11.f:12.f)+Strength*6.f);
        if(Cannon)Physics.Struck|=Bit;
    }
    Slow=Cannon?.065f:.088f+Strength*.075f;
    Jolt=Flash=LastHit=1.f;Shake=Cannon?.56f:.81f;
    Physics.LastDamage=Hit;
    EmitImpact(EBeat::Crash,Hit,Cannon?1.15f:.81f+Strength*.32f,Cannon?2:1,Tube);
    Ripple(LastStrike,1.2f);
    if(Chain>=3 && Move!=ELeviathan::Exposed)Say(ESignal::Combo,1.12f);
    DamageFoe(Dmg*Attenuation,Break*Attenuation);
}
