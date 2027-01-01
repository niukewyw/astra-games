#include "Sounding.h"

// Continuous projectile motion in metres. Friendly actors also use this code.
// A multi-actor fight defers the sweep until ALL the hulls have moved, so
// switching the reticle never moves a shot or gives a farther hull priority.
namespace MarineBallistics
{
    static double Casing(int32 Frame){return Frame==0?1.46:Frame==1?2.469:1.39;}
    static double Radius(int32 Frame){return Frame==0?.205:Frame==1?.842:0.;}
    static double Life(int32 Frame){return Frame==0?.833:Frame==1?3.44:.53;}
    static double LaunchGap(int32 Frame){return Frame==1?.14:0.;}
    static void TraceSleeve(const FSounding& S,int32 Tube,FBlow& Contact,bool Retracted=false)
    {
        const FDynamics& P=S.Physics;
        const auto& Arm=P.Machine.Elbow[0];
        const FVector Offset(0.,FMachine::Channel(S.FrameId,Tube),0.);
        const FVector A=Arm.TransformPosition(FVector(4,-1,-10.)+Offset);
        const FVector B=Retracted?P.Machine.Port(S.FrameId,Tube):Arm.TransformPosition(S.Frame().Rail()+Offset);
        const double R=Casing(S.FrameId);
        P.Structures(S,A,B,R,Contact);
        if(S.Range()<124.f)Carapace::Sweep(P.Animal,P.Animal,A,B,R,Contact);
    }
    static float Energy(const FFlight& Round,int32 Frame)
    {
        const float Range=float(FVector::Dist(Round.At,Round.Origin));
        if(Frame==0)return .476f-.277f*FMath::SmoothStep(45.f,214.f,Range);
        return Frame==1?.631f:1.f;
    }

    // Resolve pressure from the burst centre to the actual visible hide,
    // without penetrating a quay wall, gate or the evacuation ferry.
    static bool PressureContact(const FSounding& Source,const FSounding& E,const FVector& At,
                                double Reach,FBlow& Result)
    {
        if(FVector::Dist2D(At,E.Foe)>Reach+112.)return false;
        const auto& Body=E.Physics.Animal;
        double Best=Reach;
        for(FVector Aim:{Body.Target(false),Body.Target(true),Body.ReachTarget(),E.Foe+FVector(0,0,7.+E.Physics.Depth)}){
            FVector Ray=(Aim-At).GetSafeNormal();
            if(Ray.IsNearlyZero())continue;
            const auto Last=At+Ray*(Best+.003);
            FBlow Hit;
            Source.Physics.Structures(Source,At,Last,0.,Hit);
            if(Carapace::Sweep(Body,Body,At,Last,0.,Hit)&&Hit.Hit()){
                const double R=FVector::Distance(At,Hit.At);
                if(R<Best){Best=R;Result=Hit;}
            }
        }
        return Result.Hit();
    }
}
void FDynamics::TrackBore(const FSounding& S,float Dt)
{
    double Travel=0.;
    BoreHold=FMath::Max(0.f,BoreHold-Dt);
    Obstructed=BoreHold>0.f;
    if(S.Left==2&&(Trigger>.21f||Fire||InFlight()||S.Afterglow>0.f||BoreHold>0.f)){
        const int32 Count=FMachine::Ports(S.FrameId);
        const auto& Arm=Machine.Elbow[0];
        for(int32 I=0;I<Count;I++){
            FBlow Hit;
            MarineBallistics::TraceSleeve(S,I,Hit);
            if(Hit.When<=1.){
                const FVector Tip=Arm.TransformPosition(S.Frame().Rail()+FVector(0.,FMachine::Channel(S.FrameId,I),0.));
                Travel=FMath::Max(Travel,FVector::Distance(Hit.At,Tip)+3.89);
            }
        }
        const double Limit=S.Frame().MaxSetback();
        // Close the slide completely once external contact on any rail
        // trips its interlock, including contact off the centreline.
        if(BoreHold>0.f)Travel=Limit;
        Obstructed=Obstructed||Travel>Limit+.17||Travel>RailBack+.79;
        Travel=FMath::Min(Travel,Limit);
    }
    if(!Fire&&S.Afterglow>0)Travel=RailBack;
    RailBack=FMath::FInterpConstantTo(RailBack,float(Travel),Dt,Travel>RailBack?82.f:36.f);
}
void FDynamics::ReleaseRound(FSounding& S,int32 Tube)
{
    FFlight& R=Round(Tube);
    const int Id=S.FrameId;
    R.Origin=R.At=Machine.Port(Id,Tube);
    // The outer ports converge near the tool and separate in a tight fan.
    // The double mortars lead the second shot with the current arm pose.
    const double W=FMachine::Channel(Id,Tube);
    const double Fan=Id==0?(.079-.035*R.Strength)*(W/3.09):Id==1?-.0063*W:0.;
    const FVector Axis=(Machine.Bore+Machine.Elbow[0].TransformVectorNoScale({0,Fan,0})).GetSafeNormal();
    R.Velocity=Axis*ExitSpeed(Id,R.Strength);
    R.Flying=true;R.Wet=false;R.Elapsed=R.Submerged=R.Delay=0;
    const float Kick=Id==0?.376f:Id==1?.77f:1.f;
    S.Emit(EBeat::Discharge,R.Origin,Id==0?.647f:Id==1?1.04f:1.21f,FVector::ZeroVector,Axis,-1,2,Tube);
    S.Impulse-=Axis.GetSafeNormal2D()*(S.Fastened?1.7:4.+12.*R.Strength)*Kick;
    Seat.Rate+=FVector(16.,-5.+W*2.16,-.7)*((R.Strength+.37)*Kick);
    Carrier.Rate.X+=21.*R.Strength*Kick;
    if(!Tube)S.BeamEnd=R.Origin;
    S.Afterglow=.34f;
    S.Jolt=Id==0?.641f:Id==1?.791f:.71f;
}

void FDynamics::FireControl(FSounding& S,float Dt,const FSwimmer& Before)
{
    using namespace MarineBallistics;
    const int Id=S.FrameId,Count=FMachine::Ports(Id);
    FireWait=Fire?FireWait+Dt:0.f;
    // A delayed chamber is still physically on the arm. A hit, collapse
    // or a wall crossing the muzzle can interrupt the second release.
    for(int I=1;I<Count;I++){
        auto& R=Round(I);
        if(R.Delay<=0.f)continue;
        R.Delay=FMath::Max(0.f,R.Delay-Dt);
        if(R.Delay>0.f)continue;
        FBlow Hit;
        TraceSleeve(S,I,Hit,true);
        if(S.Left!=2||S.Extension<.99f||S.Stun>0.f||Hit.When<=1.||Motion.Recovering()){
            S.Emit(EBeat::Click,Machine.Port(Id,I),.61f,FVector::ZeroVector,Machine.Bore,-1,2,I);
            continue;
        }
        ReleaseRound(S,I);
    }
    if(Fire&&Trigger>.999f&&!Obstructed){
        FBlow Blocker;
        for(int I=0;I<Count;I++)TraceSleeve(S,I,Blocker,true);
        Obstructed=Blocker.When<=1.;
    }
    if(Fire&&Obstructed&&((Trigger>.999f&&FireWait>.57f)||BoreHold>.03f)){
        Fire=false;FireWait=0;
        S.Emit(EBeat::Click,Machine.Muzzle,.63f);S.Say(ESignal::Miss,.91f);
    }
    if(Fire&&Trigger>.999f&&S.Left==2&&!S.Switching()&&!Obstructed&&!InFlight()&&
        (Machine.AimCosine>.99965||FireWait>.5f)){
        Fire=false;FireWait=0;Struck=0;
        for(int I=0;I<Count;I++){
            FFlight& R=Round(I);
            R=FFlight();
            R.Strength=ShotPower;
            R.Delay=I*float(LaunchGap(Id));
            if(R.Delay==0)ReleaseRound(S,I);
        }
        S.Coils=Id==0?.991f:Id==1?1.541f:1.32f;
        S.Salvos++;
        const float Spent=Id==0?24+18.f*ShotPower:Id==1?31+22.f*ShotPower:38+23.f*ShotPower;
        S.Heat=FMath::Min(100.f,S.Heat+Spent);
        if(S.Heat>=100){S.Cool=2.87f;S.Say(ESignal::Overheat,1.86f);}
    }
    if(!GroupFire&&InFlight())Fly(S,Dt,&Before);
}

int32 FDynamics::Fly(FSounding& S,float Dt,const FSwimmer* Before,FSounding** Participants)
{
    using namespace MarineBallistics;
    int32 Across=0;
    const int Id=S.FrameId;
    const int Num=Participants?3:1;
    auto Victim=[&](int I)->FSounding&{return Participants?*Participants[I]:S;};
    // Apply another contact's reaction without swapping away our cable,
    // grip, stance, controls or committed second shot.
    auto Transfer=[&](int Index,const FBlow& Hit,const FFlight& R,int I,float Scale){
        auto& E=Victim(Index);
        if(E.Boss<=0.f||S.Page!=EWatch::Battle)return;
        const float Force=Scale*(4.f+R.Strength*8.f);
        auto Resolve=[&](){
            S.ContactDamage(true,R.Strength,Hit,I,Scale);
            S.FoeV+=Hit.Direction.GetSafeNormal2D()*Force;
            BodyRate.Y+=Hit.Normal.Y*4.*Scale;
            if(Id==1)VerticalSpeed+=FMath::Max(0.f,float(Hit.Direction.Z))*Force*.29f;
        };
        if(&E==&S)Resolve();
        else{
            FSounding Store;
            Store.CopyOpponentFrom(S);
            S.CopyOpponentFrom(E);
            Resolve();
            E.CopyOpponentFrom(S);
            S.CopyOpponentFrom(Store);
            ++Across;
        }
        ++RailHits;
    };
    for(int I=0;I<3;I++){
        FFlight& R=Round(I);
        if(!R.Flying)continue;
        const FVector From=R.At;
        if(R.Wet){
            R.Velocity*=FMath::Exp(-double(Dt)*6.27);
            R.Submerged+=Dt;
        }
        R.Velocity.Z-=9.81*Dt;
        R.At+=R.Velocity*Dt;
        R.Elapsed+=Dt;
        const double A=From.Z-OceanState::Height(S,From),B=R.At.Z-OceanState::Height(S,R.At);
        const double Splash=R.Wet?2.:A<-.35?0.:B<0&&A>B?FMath::Clamp(A/(A-B),0.,1.):2.;
        FBlow Hit;
        Structures(S,From,R.At,Radius(Id),Hit);
        int Direct=-1;
        for(int K=0;K<Num;K++){
            auto& E=Victim(K);
            if(E.Boss<=0.f)continue;
            if(Carapace::Sweep(Before[K],E.Physics.Animal,From,R.At,Radius(Id),Hit))Direct=K;
        }
        bool Burst=false;
        if(Hit.When<=1.&&Hit.When<=Splash){
            R.At=Hit.At;R.Flying=false;
            if(Hit.Obstacle())Deflect(S,Hit,.93f+.34f*R.Strength,2,I);
            else if(Hit.Hit()&&Direct>=0)Burst=Id==1;
        }else if(Splash<=1.){
            R.At=FMath::Lerp(From,R.At,Splash);
            Direct=-1;
            S.Ripple(R.At,Id==1?.96f:Id==0?.66f:1.54f);
            S.Emit(EBeat::Splash,R.At,Id==1?1.12f:Id==0?.71f:1.26f,FVector::UpVector,R.Velocity.GetSafeNormal(),ContactSurface::Water,2,I);
            ++WaterHits;
            if(Id==1){
                R.Wet=true;R.Velocity*=.421;
                R.Velocity.Z=FMath::Min(R.Velocity.Z,-21.4);
            }else R.Flying=false;
        }else if(R.Wet&&R.Submerged>=.208f){
            Direct=-1;
            Burst=true;R.Flying=false;
        }else if(R.Elapsed>Life(Id)||FMath::Abs(R.At.Y)>317.||FMath::Abs(R.At.X)>678.){
            R.Flying=false;
        }
        if(!I)S.BeamEnd=R.At;
        const FFlight Snapshot=R;
        if(Burst){
            ++Bursts;
            const FVector N=Direct>=0?Hit.Normal:FVector::UpVector;
            S.Emit(EBeat::Implode,Snapshot.At,.97f+Snapshot.Strength*.53f,N,
                   Snapshot.Velocity.GetSafeNormal(),Direct>=0?Hit.Surface:ContactSurface::Water,2,I);
            if(Direct>=0)S.Cues.Last().Creature=Victim(Direct).BeastId;
            if(Snapshot.Wet||Snapshot.At.Z<=6.)S.Ripple(Snapshot.At,1.76f);
        }
        if(Direct>=0&&Hit.Hit()&&!Snapshot.Flying){
            Transfer(Direct,Hit,Snapshot,I,Energy(Snapshot,Id));
        }
        if(Burst&&S.Page==EWatch::Battle){
            const double Reach=(Snapshot.Wet?29.8:16.7)+Snapshot.Strength*9.7;
            for(int K=0;K<Num;K++){
                if(K==Direct||Victim(K).Boss<=0.f)continue;
                FBlow Wave;
                if(PressureContact(S,Victim(K),Snapshot.At,Reach,Wave)){
                    const double D=FVector::Distance(Snapshot.At,Wave.At);
                    const float Power=float((Snapshot.Wet?.62:.44)*(1.-FMath::SmoothStep(.13,1.,D/Reach)));
                    if(Power>.052f)Transfer(K,Wave,Snapshot,I,Power);
                }
            }
        }
        if(S.Page==EWatch::Battle&&!Struck&&!InFlight())S.Say(ESignal::Miss,.83f);
    }
    return Across;
}
