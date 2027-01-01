#include "Sounding.h"
#include "WakeReading.inl"
namespace Tactics
{
    float DeltaAngle(float From,float To){return FMath::FindDeltaAngleDegrees(From,To);}
    float Turn(float From,float To,float Rate,float Dt)
    {
        return FRotator::NormalizeAxis(From+FMath::Clamp(DeltaAngle(From,To),-Rate*Dt,Rate*Dt));
    }
    float Toward(FVector A,FVector B){return (B-A).Rotation().Yaw;}
    FVector Dir(FVector A,FVector B){return (B-A).GetSafeNormal2D();}
    void Fade(float& X,float Dt){X=FMath::Max(0.f,X-Dt);}
    void Cap(FVector& Pos)
    {
        Pos.X=FMath::Clamp(Pos.X,-292.,423.);
        Pos.Y=FMath::Clamp(Pos.Y,-176.,176.);
        for(int32 Side:{-1,1})
        {
            FVector D=Pos-FVector(-252,Side*168.,0.);
            if(D.SizeSquared2D()<65.*65.)Pos=FVector(-252,Side*168.,0.)+65.*D.GetSafeNormal2D(.0001,FVector::ForwardVector);
        }
    }
    float Ease(float X){return FMath::SmoothStep(0.f,1.f,X);}
}
void FSounding::Reset(EWatch To)
{
    const auto Before=Opt;
    const int32 ChosenFrame=FrameId,ChosenBeast=BeastId,ChosenRegion=Region,ChosenFormation=Formation;
    const bool Support=FleetSupport;
    const float At=Clock;
    *this=FSounding();
    Opt=Before;
    FrameId=FMath::Clamp(ChosenFrame,0,2);
    BeastId=FMath::Clamp(ChosenBeast,0,2);
    Formation=FMath::Clamp(ChosenFormation,0,2);
    Region=ChosenRegion;FleetSupport=Support;
    Left=Requested=Frame().DefaultTool;
    Clock=At;
    Locked=Opt.Assist;
    Boss=BossMax=Opt.Level==0?1370.f:Opt.Level==2?3780.f:2510.f;
    Change(To);
    Thunder=To==EWatch::Title?1.74f:6.93f;
    if(To==EWatch::Battle||To==EWatch::Sortie){
        Attack(ELeviathan::Trace,2.12f);
        Physics.Initialize(*this);
        Emit(EBeat::Boot,Pilot,1.1f);
    }
}
void FSounding::Change(EWatch To)
{
    LastPage=Page;Page=To;PageTime=0;Cursor=0;Hidden=false;
    if(Page==EWatch::Victory||Page==EWatch::Loss){
        Pending=FOrder();
        if(Linked||Physics.Throw)DropLine(0.f);
        Physics.Throw=Physics.Fire=false;
        for(int I=0;I<3;++I)Physics.Round(I)=FFlight();
        Physics.ReleaseGrip();
        Fastened=Drawn=false;
    }
    if(Page==EWatch::Hangar){
        Orbit=149;Elevation=5.2f;Zoom=113;Height=34;Gallery=0;Clay=false;Anim=false;
    }
    if(Page==EWatch::Options){Back=LastPage;}
}
void FSounding::Say(ESignal Signal,float Seconds){Message=Signal;SignalTime=Seconds;}
void FSounding::Ripple(FVector At,float Power)
{
    Ripples[WaveIndex]={At,0.f,Power};
    WaveIndex=(WaveIndex+1)%4;
}
float FSounding::ThreatRadius() const
{
    switch(Move){
    case ELeviathan::Bite:return Beast().BiteRange;
    case ELeviathan::Rake:return Beast().ClawRange;
    case ELeviathan::Breach:return BeastId==1?47.f:55.f;
    case ELeviathan::Ring:return Beast().SongRange;
    default:return 0;
    }
}
float FSounding::Windup() const
{
    if(Move==ELeviathan::Bite||Move==ELeviathan::Rake||Move==ELeviathan::Breach||Move==ELeviathan::Ring||Move==ELeviathan::Stalk)return MoveRatio();
    if(Move==ELeviathan::Rush)return 1;
    return 0;
}
float FSounding::PitchForFoe() const
{
    return FMath::RadiansToDegrees(FMath::Atan2(12.f-(CameraMode==1?47.f:51.f),Range()+(CameraMode==1?0.f:95.f)));
}
float FSounding::Depth() const
{
    const float T=MoveRatio();
    if(Page==EWatch::Hangar)return 0;
    if(Move==ELeviathan::Plunge)return -39.f*Tactics::Ease(T*1.76f);
    if(Move==ELeviathan::Breach)return -39.f+55.f*Tactics::Ease((T-.037f)/.695f);
    if(Move==ELeviathan::Sunk)return -46*Tactics::Ease(T);
    if(Move==ELeviathan::Bite)return 9*Tactics::Ease(T);
    if(Move==ELeviathan::Ring)return 17*Tactics::Ease(T);
    if(Move==ELeviathan::Stalk)return -3-6*T;
    if(Move==ELeviathan::Rush)return -8;
    if(Move==ELeviathan::Exposed)return 6;
    return 0;
}
float FSounding::PunchCycle() const
{
    return Recoil>0 ? FMath::Clamp(1-Recoil/Physics.Motion.AttackTime,0.f,1.f) : 0.f;
}
void FSounding::Update(float Dt,const FOrder& Input,void* Context,FSubstep GroupStep)
{
    if(Page!=EWatch::Battle){
        Owed=0.;Pending=FOrder();
        const bool Result=Page==EWatch::Victory||Page==EWatch::Loss;
        Integrate(Dt,Input);
        if(!Result&&Water.Advance&&Delta>0.f)Water.Advance(Water.Producer,*this,Delta);
        return;
    }
    // Fixed time base for controls, colliders and springs. A tap must survive a render
    // frame shorter than one simulation tick, even on displays above 120 Hz.
    constexpr double Tick=1./120.;
    Owed+=FMath::Clamp(double(Dt),0.,.133333333);
    Pending.Forward=Input.Forward;Pending.Right=Input.Right;Pending.Sprint=Input.Sprint;
    Pending.LookX+=Input.LookX;Pending.LookY+=Input.LookY;
    Pending.Charge=Input.Charge;Pending.Anchor=Input.Anchor;Pending.Line=Input.Line;Pending.Crouch=Input.Crouch;Pending.Grab|=Input.Grab;
    Pending.Shock|=Input.Shock;Pending.Dash|=Input.Dash;
    Pending.Punch|=Input.Punch;Pending.Harpoon|=Input.Harpoon;
    if(Input.Want>=0)Pending.Want=Input.Want;
    const int32 N=FMath::FloorToInt((Owed+1.e-6)/Tick);
    if(!N){Delta=0;return;}
    if(!GroupStep&&!Physics.Seated&&Physics.Ready)Carapace::PrimePassage(*this);
    FOrder Order=Pending;
    Order.LookX/=N;Order.LookY/=N;
    Pending=FOrder();
    float Span=0;
    for(int I=0;I<N&&Page==EWatch::Battle;I++){
        Owed-=Tick;
        if(GroupStep)GroupStep(Context,*this,float(Tick),Order);
        else Integrate(float(Tick),Order);
        if(Water.Advance&&Delta>0.f)Water.Advance(Water.Producer,*this,Delta);
        Span+=Delta;
        Order.Dash=Order.Shock=Order.Punch=Order.Harpoon=Order.Grab=false;Order.Want=-1;
    }
    Delta=Span;
}
void FSounding::Integrate(float Dt,const FOrder& Input)
{
    using namespace Tactics;
    Dt=FMath::Clamp(Dt,0.f,.0833333f);
    PageTime+=Dt;
    const bool Paused=Page==EWatch::Paused || (Page==EWatch::Options && Back==EWatch::Paused);
    if(Paused){Delta=0;return;}
    Clock+=Dt;
    Fade(Slow,Dt);
    Delta=Dt*(Slow>0?.24f:1.f);
    Lightning=FMath::Max(0.f,Lightning-Dt*2.9f);
    if((Thunder-=Dt)<0.f){
        Lightning=1.f;Thunder=Rng.FRandRange(11.f,19.f);
        if(Playing())Emit(EBeat::Splash,Pilot,.41f);
    }
    if(Thunder>0 && Lightning>.34f&&Lightning<.43f)Lightning=.16f;
    for(auto& W:Ripples)W.Age+=Delta;
    Fade(Jolt,Dt*2.5f);Fade(Hurt,Dt*1.8f);Fade(VesselHit,Dt*1.14f);
    Fade(Flash,Dt*4.9f);Fade(Shake,Dt*2.8f);Fade(SignalTime,Dt);Fade(LastHit,Dt*1.65f);
    if(Page==EWatch::Hangar){
        if(Input.Want>=0 && Gallery==0)Select(Input.Want);
        Transpose(Dt);
        Orbit=FRotator::NormalizeAxis(Orbit+Input.LookX*.28f+Input.Right*Dt*44.f+(Anim&&!EngineView?5.f*Dt:0.f));
        Elevation=FMath::Clamp(Elevation+Input.LookY*.18f,-36.f,67.f);
        Zoom=FMath::Clamp(Zoom-Input.Scroll*8.f,20.f,Gallery==0?177.f:252.f);
        Height=FMath::Clamp(Height+Input.Forward*Dt*24.f,Gallery==0?4.f:-18.f,Gallery==0?68.f:26.f);
        return;
    }
    if(Page==EWatch::Title||Page==EWatch::Options)return;
    if(Page==EWatch::Sortie){
        if(PageTime>4.6f)Change(EWatch::Battle);
        return;
    }
    if(Page==EWatch::Victory||Page==EWatch::Loss){
        // A formation samples every creature together in FTactical::Settle.
        if(TacticalSlice)return;
        float Tail=Delta;
        while(Tail>.00001f){
            const float H=FMath::Min(Tail,1.f/120.f);
            const FSwimmer Before=Physics.Animal;
            Physics.SettleFinal(*this,H);
            Carapace::Constrain(*this,H,nullptr,0,nullptr,0,&Before);
            if(Water.Advance)Water.Advance(Water.Producer,*this,H);
            Tail-=H;
        }
        return;
    }
    if(Page!=EWatch::Battle)return;
    ApplyLook(Dt,Input);
    float Remaining=Delta;
    FOrder Order=Input;
    while(Remaining>0.00001f&&Page==EWatch::Battle)
    {
        const float D=FMath::Min(1.f/120.f,Remaining);Remaining-=D;
        Elapsed+=D;
        Physics.Hull(*this,D);
        WakeMemory.Watch(*this,D);
        Act(D,Order);
        if(Page==EWatch::Battle)Think(D);
        if(Page==EWatch::Battle)Physics.Step(*this,D);
        Order.Dash=Order.Shock=Order.Punch=Order.Harpoon=Order.Grab=false;
    }
}
void FSounding::ApplyLook(float Dt,const FOrder& Input)
{
    if(!Locked){
        Heading=FRotator::NormalizeAxis(Heading+Input.LookX*(.05f+.044f*Opt.Sensitivity));
        Pitch=FMath::Clamp(Pitch+Input.LookY*(.04f+.031f*Opt.Sensitivity)*(Opt.Invert?-1:1),-41.f,21.f);
    }else{
        Aim=FMath::Clamp(Aim+Input.LookX*.136f,-28.f,28.f);
        Aim=FMath::FInterpTo(Aim,0.f,Dt,1.92f);
        Pitch=FMath::Clamp(Pitch+Input.LookY*.17f*(Opt.Invert?-1:1),-39.f,12.f);
    }
}

void FSounding::Act(float D,const FOrder& Input)
{
    FOrder Order=Input;
    using namespace Tactics;
    Engine.Advance(*this,D);
    const float Power=Engine.ThrustFactor();
    Fade(Reload,D);Fade(SprintDelay,D);Fade(Dash,D);Fade(Shock,D);
    Fade(Physics.HammerResist,D);Fade(Physics.BladeResist,D);
    Fade(Recoil,Physics.HammerResist>0?D*.27f:D);
    Fade(Cool,D);Fade(Bonus,D);Fade(ComboTime,D);Fade(Stun,D);Fade(Block,D);Fade(Counter,D);
    Physics.Command(*this,Order,D);
    if(!ComboTime)Chain=0;
    float Dist=Range();
    if(Locked){
        const FVector Target=Underwater()?FMath::Lerp(Foe,SoundingPoint,.39):Foe;
        float To=Toward(Pilot,Target)+Aim;
        Heading=Turn(Heading,To,FMath::Min(float(Frame().Turn),6.6f*FMath::Abs(DeltaAngle(Heading,To))+4.f),D);
        Pitch=FMath::FInterpTo(Pitch,PitchForFoe()+(CameraMode==1?4.8f:2.9f),D,1.95f);
    }
    bool Bracing=Order.Anchor && Dash<=0 && Stun<=0 && Drive>1;
    if(Bracing){
        if(!Fastened){
            Block=.35f;
            Emit(EBeat::Brace,Pilot);
            Ripple(Pilot,.57f);
        }
        Brace=FMath::Min(1.f,Brace+D*5.4f);
    }else Brace=FMath::Max(0.f,Brace-D*4.1f);
    Fastened=Bracing;
    if(Brace>.58f && Block<=.01f)Drive=FMath::Max(.0f,Drive-D*1.8f);
    FVector Choice=Forward()*Order.Forward+Broadside()*Order.Right;
    Choice=Choice.GetClampedToMaxSize(1.);
    if(Order.Dash && !Dash && !SprintDelay && Stun<=0 && Drive>=26)
    {
        DashVec=Choice.SizeSquared2D()>.04?Choice.GetSafeNormal2D():Broadside();
        Dash=.72f;SprintDelay=1.21f;Drive-=26;
        Emit(EBeat::Servo,Pilot,1.07f);Ripple(Pilot,1.3f);Jolt=.46f;
    }
    Physics.Propel(*this,Choice,Power,D);
    Pilot+=D*(PilotV+Impulse);
    Impulse=FMath::VInterpTo(Impulse,FVector::ZeroVector,D,Bracing?7.1f:3.31f);
    Travel+=float(PilotV.Size2D())*D;
    RigTilt=FMath::FInterpTo(RigTilt,float(PilotV|Forward())/20.f,D,4.f);
    RigLean=FMath::FInterpTo(RigLean,float(PilotV|Broadside())/20.f,D,5.f);
    Heat=FMath::Max(0.f,Heat-D*(Linked?0:Cool>0?32.f:Left==2?13.f:20.f));
    Weapons(D,Order);
    if(Page!=EWatch::Battle)return;
    if(!Switching() && Left==0 && (Order.Line||Order.Harpoon) && !Linked && !Physics.Line.Live && Reload<=0 && Cool<=0 && Stun<=0 && Released)
    {
        Released=false;
        const float Off=FMath::Abs(DeltaAngle(Heading,Toward(Pilot,Foe)));
        const float Reach=FrameId==0?183.f:FrameId==1?175.f:207.f;
        if(Dist<=Reach && Off<=45.f && !Underwater()){
            Linked=true;CatchTime=1;Latch=0;Shots++;
            Physics.Throw=true;Jolt=.35f;
        }else{
            Say(Dist>Reach?ESignal::Far:ESignal::Miss);
            Reload=.37f;Emit(EBeat::Click,Pilot,.48f);
        }
    }
    if(!Order.Line)Released=true;
    if(Linked&&(!Order.Line||Dist>244||Underwater()||Stun>.38f))DropLine(.93f);
    if(!Order.Charge)ChargedOut=false;
    if((Order.Charge||Order.Punch)&&!Recoil&&!Stun&&!ChargedOut&&Sweep<.38f)
    {
        if(Charge==0)Emit(EBeat::Servo,Pilot,.65f);
        Charge=FMath::Min(1.f,Charge+D*.79f);
    }
    if((!Order.Charge || Charge>=1.f) && Charge>0 && Stun<=0){
        StoredCharge=Charge;Charge=0;Slammed=false;ChargedOut=Order.Charge;
        auto& M=Physics.Motion;
        M.ComboStep=M.ComboTime>0?M.ComboStep%3+1:1;
        M.AttackTime=float(Frame().PressTime)*(.71f+.29f*StoredCharge+(M.ComboStep==3?.11f:0.f));
        M.ComboTime=M.AttackTime+.72f;
        M.CounterStroke=Counter>0?1.f:0.f;
        Recoil=M.AttackTime;Physics.HammerWet=false;
        Emit(EBeat::Strike,Pilot,.67f+StoredCharge*.35f);
        if(Range()<89.f&&!Bracing)Impulse+=Forward()*(8.+22.*StoredCharge);
    }
    if(Order.Shock&&Capacitor>=99.99f && !Shock && !Stun){
        Capacitor=0;Shock=1.38f;Drive=100;Heat=0;Cool=0;Reload=0;
        Ripple(Pilot,2.47f);Emit(EBeat::Pulse,Pilot);Physics.PulseHit=false;Say(ESignal::Pulse,1.6f);
    }
}
void FSounding::DropLine(float Delay)
{
    if(Linked && CatchTime<=0)Emit(EBeat::Snapped,Physics.Line.Live?Physics.Line.Hook:Pilot,.62f);
    Physics.PulsePhase=0.f;
    Linked=false;Physics.Throw=false;Latch=CatchTime=0;Reload=Delay;
}
void FSounding::ImpactAt(const FBlow& Blow)
{
    LastStrike=Blow.At;
    Physics.LastDamage=Blow;
    Impact(false);
}
void FSounding::Impact(bool Pulse)
{
    using namespace Tactics;
    {
        float Hit=Pulse?115.f:(32.f+StoredCharge*72.f);
        if(Move==ELeviathan::Exposed)Hit*=1.52f;
        if(Counter>0 && !Pulse){Hit*=1.34f;Counter=0;}
        if(!Pulse && Linked && Latch>0)Hit*=1.13f;
        Bonus=StoredCharge;
        if(Pulse)LastStrike=Foe+Dir(Foe,Pilot)*26.+FVector(0,0,FMath::Max(6.f,Depth()+14.f));
        Hits++;Chain++;ChainBest=FMath::Max(ChainBest,Chain);ComboTime=3.9f;
        if(!Pulse)Capacitor=FMath::Min(100.f,Capacitor+9.f+StoredCharge*7.f);
        DamageFoe(Hit,Pulse?120:14+StoredCharge*25.f);
        Slow=Pulse?.215f:.083f+.081f*StoredCharge;
        Jolt=Shake=Flash=LastHit=1.f;
        if(Pulse)Emit(EBeat::Crash,LastStrike,1.9f);
        else EmitImpact(EBeat::Crash,Physics.LastDamage,.81f+StoredCharge*.48f);
        Ripple(LastStrike,1.46f);
        if(Chain>=3 && !Pulse && Move!=ELeviathan::Exposed)Say(ESignal::Combo,.91f);
        if(Move!=ELeviathan::Rush&&!Pulse)FoeV+=Dir(Pilot,Foe)*(9.+20.*StoredCharge);
    }
}
void FSounding::DamageFoe(float Amount,float Trauma)
{
    if(Boss<=0)return;
    Damage=FMath::RoundToInt(Amount);
    Boss=FMath::Max(0.f,Boss-Damage);
    Strain+=Trauma;
    if(Boss<=0&&!TacticalSlice)
    {
        Goal=true;DropLine(0);
        Attack(ELeviathan::Sunk,5.6f);
        Emit(EBeat::Dying,Foe,1.18f);
        Ripple(Foe,2.2f);
        Score=FMath::RoundToInt((1500 + Health*14 + Shell*25 + Parries*180 + ChainBest*90 + FMath::Max(0.f,200-Elapsed)*12)*(Opt.Level==2?1.35f:Opt.Level==0?.77f:1.f));
        FreshRecord=Score>Opt.Best;Opt.Best=FMath::Max(Score,Opt.Best);Opt.Survived++;
        Change(EWatch::Victory);
    }
}
void FSounding::Receive(float Amount,bool OnBoat)
{
    if(Page!=EWatch::Battle)return;
    Amount*=Opt.Level==0?.58f:Opt.Level==2?1.34f:1.f;
    if(OnBoat){
        if(Saved)return;
        Shell=FMath::Max(0.f,Shell-Amount);
        const FVector Collision=Physics.LastContact.Hit()?Physics.LastContact.At:Boat+FVector(0,0,6);
        VesselHit=1;Say(ESignal::Alarm,2.f);
        Emit(EBeat::Crash,Collision,1.37f,Physics.LastContact.Normal,Physics.LastContact.Direction,ContactSurface::Ferry);
        Ripple(Collision,1.63f);HitBoat=true;
    }else{
        if(Fastened && Block>0){
            Physics.Rebound(*this,Amount,true);
            Strain=112;Capacitor=FMath::Min(100.f,Capacitor+32);
            Counter=2.72f;Parries++;Shake=.69f;Slow=.21f;Drive=100;
            Say(ESignal::Backlash,1.61f);Emit(EBeat::Brace,Pilot,1.38f);Ripple(Pilot,1.78f);
            return;
        }
        Physics.Rebound(*this,Amount,false);
        float Shield=Fastened?.17f:1.f;
        if(Fastened){
            Drive=FMath::Max(0.f,Drive-16.f);Say(ESignal::Guard,.86f);
            Strain+=19.f;Capacitor=FMath::Min(100.f,Capacitor+12);
        }else{
            Chain=0;Stun=.47f;Charge=Secondary=0;Drawn=false;DropLine(.78f);
        }
        Impulse+=Tactics::Dir(Foe,Pilot)*(Shield*46.);
        Health=FMath::Max(0.f,Health-Amount*Shield);
        Hurt=1*Shield;Shake=FMath::Max(.46f,Shield);
        if(Move==ELeviathan::Ring)Emit(EBeat::Hurt,Pilot,1.f);
        else EmitImpact(EBeat::Hurt,Physics.LastContact,1.f);
        Ripple(Pilot,1.38f);
    }
    if((Health<=0||Shell<=0)&&!TacticalSlice){
        DropLine(0);Change(EWatch::Loss);Emit(EBeat::Dying,Health<=0?Pilot:Boat,.68f);
    }
}

void FSounding::Attack(ELeviathan Next,float Duration)
{
    using namespace Tactics;
    const auto PreviousMove=Move;
    Move=Next;MoveTime=0;MoveSpan=Duration;ImpactDone=false;
    Cargo=Move==ELeviathan::Stalk || Move==ELeviathan::Rush;
    Mark=Cargo?Boat:Pilot;
    AttackVec=Dir(Foe,Mark);
    WakeMemory.Start(*this,PreviousMove);
    if(Move==ELeviathan::Plunge){
        // Commit to a reachable ambush point. The player can leave it during the telegraph.
        FVector N=(Foe-Pilot).GetSafeNormal2D(1.e-6,Forward());
        auto Side=N.RotateAngleAxis((Pattern&1)?-34.:38.,FVector::UpVector);
        // Allow the leading claws and jaw to clear the feet on the ascent.
        // The committed lunge covers the remaining distance after surfacing.
        const double Runway=BeastId==0?66.:BeastId==1?70.:69.;
        SoundingPoint=Pilot+Side*Runway+(PilotV*1.6).GetClampedToMaxSize2D(23.);
        Cap(SoundingPoint);
        if(!OceanState::CanPlunge(*this,SoundingPoint)){
            // The current course and tow stay live. A failed ambush becomes
            // one finite surface pursuit, never a Dive cue or a Hunt restart.
            // Consume a compulsory dive beat so a close target can be swiped.
            if(Pattern%5==3)++Pattern;
            SoundingPoint=Foe;
            Move=ELeviathan::Trace;
            MoveSpan=FMath::Clamp(Range()/65.f,1.18f,2.84f);
            Ripple(Foe,.48f);
            return;
        }
        const auto RangeToMark=FVector::Dist2D(Foe,SoundingPoint);
        MoveSpan=FMath::Max(1.87f,float(RangeToMark/43.+.76));
        Mark=SoundingPoint;
        DropLine(.57f);
        Emit(EBeat::Dive,Foe);Ripple(Foe,1.32f);
    }else if(Move==ELeviathan::Breach){
        Mark=Foe;
        SoundingPoint=Foe;
        AttackVec=Dir(Foe,Pilot);
        Ripple(Foe,1.57f);
        Say(ESignal::Wake,1.45f);
    }else if(Move==ELeviathan::Bite||Move==ELeviathan::Rake||Move==ELeviathan::Ring){
        Emit(EBeat::Roar,Foe,.86f);
        if(Move==ELeviathan::Ring)Say(ESignal::Surge,1.24f);
    }else if(Move==ELeviathan::Exposed){
        Strain=0;FoeV*=.31;
        if(!Counter)Say(ESignal::Exposed,2.1f);
        Emit(EBeat::Flesh,Foe,.85f);
        Ripple(Foe,1.38f);
        ++Bouts;
    }else if(Move==ELeviathan::Stalk){
        Say(ESignal::Pursuit,2.21f);
        Emit(EBeat::Roar,Foe,1.23f);
        HitBoat=false;
    }else if(Move==ELeviathan::Rush){
        Emit(EBeat::Dive,Foe);Ripple(Foe,1.84f);
    }else if(Move==ELeviathan::Scatter){
        AttackVec=Dir(Pilot,Foe)+Broadside()*(Pattern%2==0?-.79:.79);
        AttackVec.Normalize();
    }
}
void FSounding::Think(float Dt)
{
    using namespace Tactics;
    MoveTime+=Dt;
    Fade(Alarm,Dt);
    const float T=MoveRatio();
    const float Rate=(Phase==1?1.0f:Phase==2?1.13f:1.26f)*(Opt.Level==2?1.1f:Opt.Level==0?.87f:1.f);
    if(Move!=ELeviathan::Exposed && Strain>=100.f){
        Attack(ELeviathan::Exposed,Beast().Exposed/Rate);
        return;
    }
    if(Move==ELeviathan::Exposed)Strain=0;
    else if(!Linked && LastHit==0)Strain=FMath::Max(0.f,Strain-Dt*3.66f);
    const int32 NewPhase=Boss/BossMax>.63f?1:Boss/BossMax>.29f?2:3;
    if(NewPhase>Phase && !Underwater() && Move!=ELeviathan::Plunge && Move!=ELeviathan::Breach && Move!=ELeviathan::Exposed){
        Phase=NewPhase;Alarm=3.4f;
        Lightning=1;
        Emit(EBeat::Advance,Foe);
        Say(ESignal::Break,1.92f);
        Attack(ELeviathan::Plunge,1.28f);
        ++Attacks;
        return;
    }
    const float D=Range();
    const float ToShip=FVector::Dist2D(Foe,Boat);
    const auto& Profile=Beast();
    auto Glide=[&](FVector V,float R=2.4f){
        V=OceanState::SurfaceCourse(*this,V,R);
        FoeV=FMath::VInterpTo(FoeV,V,Dt,R);
    };
    const float Pull=Linked&&Latch>0 ? FMath::Clamp(1.f-Physics.Line.Load*(Fastened?.77f:.29f),.18f,1.f):1.f;
    const FVector TowardsPilot=Dir(Foe,Pilot);
    const FVector TowardsBoat=Dir(Foe,Boat);
    // Back the jaw and extended arms clear of the convoy before swinging
    // the tail round. A crab pivots sooner than a long-finned swimmer.
    const double TurnRoom=BeastId==0?109.:BeastId==1?123.:98.;
    const bool BackOut=HitBoat&&ToShip<TurnRoom&&
        (Move==ELeviathan::Recover||Move==ELeviathan::Scatter);
    // On a rejected dive there is no room under the gate sill. Let the
    // head and the outer claw finish turning before driving into the pilot.
    // Read last step's posed landmarks so a slow trailing limb counts too.
    FVector Offshore=FVector::ZeroVector;
    const double Shoal=(Move==ELeviathan::Trace||Move==ELeviathan::Hunt)?
        1.-FMath::SmoothStep(-11.,12.,OceanState::SwimClearance(BeastId,Foe,Offshore)):0.;
    // Probe the chart at the outside of the sweep, before the body hits
    // the sill. The crusher reaches 59.3 m from its root in the bind pose.
    // On the other rigs reserve the loaded forefoot or the coiling flank.
    const double Reach=BeastId==2?60.:57.;
    const double Edge=Shoal>0.?1.-FMath::SmoothStep(11.4,25.,OceanState::WaterDepth(Foe-Offshore*Reach)):0.;
    double Coast=0.,Reserve=0.;
    float EaseYaw=1.f;
    if(Move==ELeviathan::Trace&&Shoal>0.&&Physics.Animal.Bind&&Physics.Animal.Bind->Head>=0){
        const auto& A=Physics.Animal;
        const FVector Brow=A.Landmark[A.Bind->Head]-Foe;
        double Outboard=Brow.Size2D();
        for(int32 I=1;I<A.Num;++I){
            const auto Role=A.Bind->Role[I];
            if(Role==EAbyssPart::Paw||Role==EAbyssPart::Hook)Outboard=FMath::Max(Outboard,FVector::Dist2D(A.Landmark[I],Foe));
        }
        const double TurnEnvelope=Outboard+Frame().Wrist.Y+FMath::Abs(Frame().Fairlead.Y);
        const double Error=FMath::Abs(DeltaAngle(Brow.Rotation().Yaw,Toward(Foe,Pilot)));
        const double Near=1.-FMath::SmoothStep(TurnEnvelope+1.,TurnEnvelope+14.,double(D));
        Coast=Near*Shoal*FMath::SmoothStep(5.,31.,Error);
        Reserve=Coast*FMath::SmoothStep(-5.,13.,TurnEnvelope-double(D));
        const float Spool=float(.45+.55*FMath::SmoothStep(0.,.25,double(MoveTime)));
        EaseYaw=(1.f-float(Coast)*(1.f-Spool))*(1.f-.65f*float(Reserve))*(1.f-.94f*float(Edge));
    }
    if(Move==ELeviathan::Hunt||Move==ELeviathan::Trace||(Move==ELeviathan::Recover&&!BackOut)||Move==ELeviathan::Stalk){
        FoeYaw=Turn(FoeYaw,Toward(Foe,Cargo?Boat:Pilot)+float(WakeMemory.Nose),Profile.Turn*Rate*EaseYaw,Dt);
    }
    switch(Move)
    {
    case ELeviathan::Trace:
        // Ease from 17 m/s ahead to a 7 m/s backstroke. Reserve another
        // 15 m/s while the swept radii overlap. Both fade once aligned.
        Glide(TowardsPilot*(17.-24.*Coast-15.*Reserve)+Offshore*(5.*Coast+25.*Edge),float(2.4+1.8*Coast+1.5*Edge));
        if(T>=1)Attack(ELeviathan::Hunt,4.68f);
        break;
    case ELeviathan::Hunt:
    {
        // Commit after coming within physical striking range. The operator can
        // then step outside the swing. The neck, jaw and pincers must still
        // touch a real machine volume before the attack applies damage.
        const bool Sing=(Phase>=2&&Pattern%3==2)||(BeastId==1&&Pattern%5==0);
        const bool Pincer=BeastId==2?(Pattern%3!=2||WakeMemory.WideStance()):Pattern%3!=0;
        const float Limit=Sing?Profile.SongRange*.67f:Pincer?Profile.ClawRange:Profile.BiteRange;
        const float Closing=FMath::Clamp((D-Profile.Stop)*1.35f,0.f,Profile.Hunt*Rate);
        const float Circle=BeastId==2?8.2f:BeastId==1?6.1f:3.1f;
        const FVector Right=FVector::UpVector^TowardsPilot;
        // Carry the interrupted stroke along the wall, tapering the
        // tangent for a head-on approach. Cap the combined velocity so
        // taking the longer route around a corner gives no speed boost.
        const double Entering=FMath::Clamp(-(Offshore|TowardsPilot),0.,1.);
        const FVector Tangent=TowardsPilot+Offshore*Entering;
        const FVector Slide=Tangent*(Entering*Edge*FMath::Min(18.,double(Closing*Pull))/FMath::Max(.46,Tangent.Size2D()));
        const FVector DirectPace=TowardsPilot*(Closing*Pull)+Right*(D>94?Circle:Circle*.52f)*(Pattern%2==0?-1.:1.);
        const FVector Pace=WakeMemory.Hunt(*this,DirectPace,TowardsPilot,Right,Limit,Dt);
        const double SpeedLimit=FMath::Max(double(Profile.Hunt*Rate),DirectPace.Size2D());
        Glide((Pace+Offshore*(24.*Edge)+Slide).GetClampedToMaxSize2D(SpeedLimit));
        // A shallow-water lunge needs a short settled approach. When
        // actual hulls already touch, waiting on centre distance can drive
        // a broad chassis backwards indefinitely. Only use an identified
        // duel contact, as formation contacts may belong to a different foe.
        const float Commit=D+float(Shoal)*FMath::Clamp(float((FoeV-PilotV)|TowardsPilot)*.06f,0.f,2.f);
        const bool Pressed=!Formation&&!TacticalSlice&&Physics.AnimalPart>=0&&Physics.Slip>0.f&&D<Limit+8.f;
        if(!Saved && Pattern%4==1 && MoveTime>.37f){
            Attack(ELeviathan::Stalk,(BeastId==1?2.61f:2.74f)/Rate);
        }else if(((Commit<Limit+WakeMemory.Cushion()||Pressed)&&MoveTime>.18f&&(!WakeMemory.Check()||Pressed))||T>=1.f){
            if(D>Limit+8.f || (Pattern%5==3&&Phase>=2))Attack(ELeviathan::Plunge,1.18f);
            else if(Sing)Attack(ELeviathan::Ring,Profile.Howl/Rate);
            else if(!Pincer)Attack(ELeviathan::Bite,Profile.Windup/Rate);
            else Attack(ELeviathan::Rake,Profile.Swipe/Rate);
        }
        break;
    }
    case ELeviathan::Bite:
    case ELeviathan::Rake:
    case ELeviathan::Ring:
    case ELeviathan::Breach:
    {
        const bool Rising=Move==ELeviathan::Breach;
        const bool Ram=Move==ELeviathan::Bite;
        const bool Ring=Move==ELeviathan::Ring;
        const float AimEnd=BeastId==1?.49f:BeastId==2?.42f:.47f;
        if(!Rising&&T<AimEnd&&WakeMemory.Locked){
            // The wind-up can align the shoulders with the chosen lane.
            // The pilot can now abandon it, even if the claw has not moved.
            FoeYaw=Turn(FoeYaw,AttackVec.Rotation().Yaw,96.f*Rate,Dt);
        }else if(!Rising && T<AimEnd){
            AttackVec=TowardsPilot;Mark=Pilot;
            FoeYaw=Turn(FoeYaw,Toward(Foe,Pilot),96.f*Rate,Dt);
        }
        if(!Rising){
            const float Push=BeastId==1?.55f:BeastId==2?.50f:.54f;
            const float Burst=FMath::SmoothStep(Push,Push+.085f,T)*(1.f-FMath::SmoothStep(.862f,.985f,T));
            const float Stance=Ram?1.f:BeastId==2?.95f:.83f;
            const float Velocity=Ring?0.f:ImpactDone?-6.f:(T<AimEnd?-4.6f:Burst*Stance*Profile.Approach*Rate*Pull);
            Glide(AttackVec*Velocity,Ring?3.1f:6.1f);
        }
        if(Rising){
            if(T<.38f)FoeYaw=Turn(FoeYaw,Toward(Foe,Pilot),86.f,Dt);
            const FVector Thrust=!ImpactDone&&T>.53f&&T<.85f ? AttackVec*(BeastId==1?17.5:11.6) : FVector::ZeroVector;
            const FVector Course=OceanState::DiveCourse(*this,Thrust,true);
            FoeV+=((Course-FoeV)*FMath::Min(1.,3.8*Dt)).GetClampedToMaxSize2D(51.*Dt);
        }
        if(T>=1)
        {
            if(Ring&&D<ThreatRadius()){
                const float Wave=FMath::Lerp(1.f,.68f,FMath::SmoothStep(.68f,1.f,D/ThreatRadius()));
                Receive(18.f*Wave*(1.f+.09f*(Phase-1)));
            }
            if(Ring)Emit(EBeat::Ring,Foe,1.23f);
            else Emit(EBeat::Splash,Foe+AttackVec*29,1.44f);
            Ripple(Foe+AttackVec*19.,Ring?2.26f:1.48f);
            Attacks++;Pattern++;
            Attack(ELeviathan::Recover,(Ram?1.36f:1.89f)/Rate);
        }
        break;
    }
    case ELeviathan::Plunge:
    {
        const FVector DeltaP=SoundingPoint-Foe;
        const double Speed=FMath::Min(49.,FMath::Sqrt(2.*35.*DeltaP.Size2D()));
        FVector Desired=DeltaP.GetSafeNormal2D()*FMath::Min(Speed,DeltaP.Size2D()*3.8);
        Desired=OceanState::DiveCourse(*this,Desired,false);
        FoeV+=(Desired-FoeV).GetClampedToMaxSize2D(51.*Dt);
        const float Facing=DeltaP.Size2D()>56.&&T<.64f ? Toward(Foe,SoundingPoint):Toward(Foe,Pilot);
        FoeYaw=Turn(FoeYaw,Facing,94.f,Dt);
        if(T>=1)Attack(ELeviathan::Breach,FMath::Max(2.93f,Profile.Breach/Rate));
        break;
    }
    case ELeviathan::Stalk:
        Mark=Boat;
        Glide(TowardsBoat*11.);
        if(T>=1)Attack(ELeviathan::Rush,5.9f);
        break;
    case ELeviathan::Rush:
        Mark=Boat;
        FoeYaw=Turn(FoeYaw,Toward(Foe,Boat),134.f,Dt);
        Glide(TowardsBoat*(57.*Rate*Pull),4.3f);
        if(ToShip<18.f||T>=1){
            Pattern++;Attacks++;
            Attack(ELeviathan::Recover,1.54f/Rate);
        }
        break;
    case ELeviathan::Recover:
        if(Physics.Tumble>0)FoeV*=FMath::Exp(-Dt*.91);
        else if(BackOut)Glide(-TowardsBoat*(Profile.Escape*.64),3.4f);
        else Glide(-TowardsPilot*5.,3.f);
        if(T>=1){
            if(Pattern%2==1)Attack(ELeviathan::Scatter,1.53f);
            else Attack(ELeviathan::Hunt,3.1f/Rate);
        }
        break;
    case ELeviathan::Scatter:
        if(BackOut)Glide(-TowardsBoat*(Profile.Escape*.76*Pull),4.f);
        else{
            Glide(AttackVec*(Profile.Escape*Pull),4.f);
            // Back out while the forelimbs are in reach. Turning the full
            // tail through a defender at point blank would catch the flukes
            // between its feet. Bank onto the exit course in clear water.
            const double Radius=BeastId==1?126.:BeastId==0?100.:89.;
            const double Room=FMath::Min(double(D),double(ToShip)+13.);
            const double Bank=FMath::SmoothStep(.79*Radius,1.19*Radius,Room);
            const FVector Facing=(AttackVec*Bank+TowardsPilot*(1.-Bank)).GetSafeNormal2D();
            FoeYaw=Turn(FoeYaw,Facing.Rotation().Yaw,float(24.+Bank*(BeastId==1?44.:65.)),Dt);
        }
        if(T>=1)Attack(ELeviathan::Hunt,3.84f/Rate);
        break;
    case ELeviathan::Exposed:
        Glide(FVector::ZeroVector,2.f);
        if(T>=1){
            if(Counter<=0 && !Saved && Bouts%2==1)Pattern=1;
            else Pattern++;
            Attack(ELeviathan::Scatter,1.75f/Rate);
        }
        break;
    default:break;
    }
    // A hard impact may carry the centre outside the navigation lane.
    // Recover through the thrust budget without snapping back to a chart
    // boundary or crossing the raised lip of a quay in a single step.
    const auto BeforeCap=Foe;
    Foe+=Dt*FoeV;
    Cap(Foe);
    const auto Arrival=Foe-BeforeCap;
    const double Rejoin=Dt*(FoeV.Size2D()+22.);
    if(Dt>0.f&&Arrival.SizeSquared2D()>Rejoin*Rejoin)Foe=BeforeCap+Arrival.GetClampedToMaxSize2D(Rejoin);
}
FOrder FSounding::Autopilot(bool Aggressive) const
{
    FOrder O;
    if(!Aggressive || Page!=EWatch::Battle)return O;
    float D=Range();
    bool Rush=Cargo;
    O.Forward=D>64.f?1.f:D<43.f?-.32f:0.f;
    O.Right=Move==ELeviathan::Rake?.28f:0.f;
    O.Dash=!SprintDelay && D>177 && Windup()==0;
    O.Anchor=(Windup()>.67f || Rush || (D>75 && D<160 && Linked));
    if(Windup()>.42f&&Windup()<.67f&&!Rush)O.Anchor=false;
    O.Line=!Underwater()&&D<180.f && (Rush || D>67 || (Linked&&Heat<62.f)) && Heat<91.f && (Released||Linked);
    O.Shock=Capacitor>=99.9f && D<135.f;
    O.Charge=Recoil==0 && D<98.f && !Underwater() && !ChargedOut && Charge<.92f;
    return O;
}
