#include "TideRegion.h"
#include "Dynamics.h"

namespace RegionMotion
{
    using namespace UndertowFX;
    constexpr double Gravity=9.80665;
    // Broad test in the current rigid frame. The narrow test uses triangles
    // from the same section the renderer sees, including under rotor motion.
    bool SweepSurface(UProceduralMeshComponent* Mesh,FVector A,FVector B,double Radius,FVector& Point,FVector* OutNormal)
    {
        if(!Mesh)return false;
        const auto* Part=Mesh->GetProcMeshSection(0);
        if(!Part || !Part->ProcIndexBuffer.Num())return false;
        const FTransform& Frame=Mesh->GetComponentTransform();
        const FVector P=Frame.InverseTransformPosition(100.*A);
        const FVector Q=Frame.InverseTransformPosition(100.*B);
        const FVector D=Q-P;
        const double R=Radius*100.;
        const FBox Box=Part->SectionLocalBox.ExpandBy(R);
        double Lo=0.,Hi=1.;
        for(int32 I=0;I<3;++I){
            if(FMath::Abs(D[I])<1.e-8){
                if(P[I]<Box.Min[I] || P[I]>Box.Max[I])return false;
            }else{
                const double U=(Box.Min[I]-P[I])/D[I],V=(Box.Max[I]-P[I])/D[I];
                Lo=FMath::Max(Lo,FMath::Min(U,V));Hi=FMath::Min(Hi,FMath::Max(U,V));
                if(Lo>Hi)return false;
            }
        }
        const auto& V=Part->ProcVertexBuffer;
        const auto& J=Part->ProcIndexBuffer;
        const FVector Min=P.ComponentMin(Q)-FVector(R),Max=P.ComponentMax(Q)+FVector(R);
        const double Den=FMath::Max(1.e-9,D.SizeSquared());
        double Best=2.;
        FVector Candidate=FVector::ZeroVector,Normal=FVector::ZeroVector;
        for(int32 I=0;I+2<J.Num();I+=3){
            const FVector X=V[J[I]].Position,Y=V[J[I+1]].Position,Z=V[J[I+2]].Position;
            bool Rejected=false;
            for(int32 Axis=0;Axis<3;++Axis){
                if(FMath::Min3(X[Axis],Y[Axis],Z[Axis])>Max[Axis] || FMath::Max3(X[Axis],Y[Axis],Z[Axis])<Min[Axis]){
                    Rejected=true;break;
                }
            }
            if(Rejected)continue;
            const FVector N=(Y-X)^(Z-X);
            if(N.SizeSquared()<1.e-14)continue;
            auto Try=[&](FVector U,FVector Nearest){
                if(FVector::DistSquared(U,Nearest)>R*R)return;
                const double T=FMath::Clamp(((U-P)|D)/Den,0.,1.);
                if(T<Best){Best=T;Candidate=Nearest;Normal=(N|D)>0.?-N:N;}
            };
            const double W=N|D;
            const double T=FMath::Abs(W)>1.e-7?FMath::Clamp((N|(X-P))/W,0.,1.):0.;
            const FVector Centre=P+D*T;
            Try(Centre,Carapace::OnFacet(Centre,X,Y,Z));
            if(Best<=Lo+.0001)break;
            auto Edge=[&](FVector U,FVector V0){
                FVector OnSweep,OnEdge;
                FMath::SegmentDistToSegmentSafe(P,Q,U,V0,OnSweep,OnEdge);
                Try(OnSweep,OnEdge);
            };
            Edge(X,Y);Edge(Y,Z);Edge(Z,X);
        }
        if(Best>1.)return false;
        Point=Frame.TransformPosition(Candidate)*.01;
        if(OutNormal)*OutNormal=Frame.TransformVectorNoScale(Normal).GetSafeNormal();
        return true;
    }
    double Dist(FVector A,FVector B,FVector C)
    {
        return FVector::Distance(C,FMath::ClosestPointOnSegment(C,A,B));
    }
    void Spring(double& X,double& V,double K,double Damping,double H,double Goal)
    {
        V=(V+(Goal-X)*(K*K*H))/(1.+2.*Damping*K*H+K*K*H*H);
        X+=V*H;
    }
    void Shards(FHarbourFX& FX,FRandomStream& R,FVector At,FVector Direction,bool Ice,int32 N,double Size)
    {
        if(!FX.Enabled)return;
        for(int32 I=0;I<N;++I){
            const FVector V=Direction*(R.FRandRange(1.4f,8.f)*Size)+
                FVector(R.FRandRange(-7.f,7.f),R.FRandRange(-7.f,7.f),R.FRandRange(2.f,12.f))*Size;
            const FLinearColor C=Ice?FLinearColor(.38f,.72f,.87f,1.f):FLinearColor(.112f,.094f,.087f,1.f);
            FX.Grain(Ice?EGrain::Glass:EGrain::Stone,At,V,R.FRandRange(.13f,.56f)*Size,
                R.FRandRange(1.29f,4.f),.14,0.,C);
        }
    }
}

void FTideRegion::Crack(FHarbourFX& FX,const FSounding& S,FFloe& Floe,FVector At,FVector V,double Energy,bool Projectile)
{
    using namespace RegionMotion;
    if(Floe.Wait>0.)return;
    ++Strikes;++FX.Stats.Struck;
    Floe.Wait=.37;
    const double Force=FMath::Clamp(Energy*7.6/Floe.Radius,.32,22.);
    const FVector Push=V.GetSafeNormal2D(1.e-7,FVector::ForwardVector);
    Floe.Velocity=(Floe.Velocity+Push*Force*.54).GetClampedToMaxSize(7.41);
    Floe.LiftRate=FMath::Clamp(Floe.LiftRate+FMath::Min(2.,Force*.2)+V.Z*Force*.34,-6.,6.);
    Floe.SpinRate+=FMath::Clamp(((At-Floe.Centre)^Push).Z*Force*.0016,-.32,.32);
    Floe.Wear+=Projectile?1.17:FMath::Square(Force*.077);
    const bool BreakNow=!Floe.Cleaved && Floe.Wear>=1.;
    if(BreakNow){
        Floe.Cleaved=true;Floe.Age=0.;++Splits;
        UE_LOG(LogTemp,Verbose,TEXT("REGION ice seam x=%.1f y=%.1f energy=%.2f"),At.X,At.Y,Energy);
    }
    const double Size=FMath::Clamp(.27+Force*.058,.4,1.37);
    Shards(FX,Random,At,-Push,true,BreakNow?23:8,Size);
    FX.Spout(S,At,-Push,Size,BreakNow?3.37:1.61,3.04);
    if(BreakNow)FX.Foam(Floe.Centre,Push,2.21,6.12,3.78,1.63,2.72,.94);
}

void FTideRegion::Trip(FHarbourFX& FX,FRunner& Drive,FVector At,FVector V,double Energy,bool Projectile,bool Reported)
{
    using namespace UndertowFX;
    if(Drive.Wait>0.)return;
    ++Strikes;++FX.Stats.Struck;
    Drive.Wait=.39;
    const double Lever=FMath::Clamp(((At-Drive.Axis)^V).Y/23.4,-1.,1.);
    Drive.Speed=FMath::Clamp(Drive.Speed+Lever*.007*Energy,-.24,.24);
    Drive.BendRate=FMath::Min(2.1,Drive.BendRate+.053*Energy);
    Drive.Wear+=Projectile?1.12:FMath::Square(Energy*.065);
    const bool BreakNow=!Drive.Tripped && Drive.Wear>=1.;
    if(BreakNow){
        Drive.Tripped=true;Drive.Release=5.31;Drive.NextJet=0.;++Trips;
        Drive.BendRate=1.47;
        UE_LOG(LogTemp,Verbose,TEXT("REGION guard x=%.1f released at load=%.2f"),Drive.Vent.X,Drive.Wear);
        FX.Hit(Drive.Vent,FVector(0,-1.,0.),FVector(0,-1.,.3),1.22,EStock::Machinery,false);
    }
    if(!Reported)FX.Hit(At,FVector(0,-1.,0.),V,FMath::Clamp(Energy*.068,.23,1.47),EStock::Steel,Projectile);
}

void FTideRegion::Fracture(FHarbourFX& FX,FScarp& Rock,FVector At,FVector V,double Energy,bool Projectile,bool Reported)
{
    if(Rock.Detached || Rock.Wait>0.)return;
    ++Strikes;++FX.Stats.Struck;
    Rock.Wait=.41;
    Rock.Wear+=Projectile?1.15:FMath::Square(Energy*.069);
    const FVector Fall=FVector(.52*V.X,1.,0.).GetSafeNormal();
    if(Rock.Wear>=1.){
        Rock.Detached=true;++Falls;
        Rock.Axis=(FVector::UpVector^Fall).GetSafeNormal();
        Rock.Rate=FMath::Clamp(.13+Energy*.045,.37,1.33);
    }
    RegionMotion::Shards(FX,Random,At,Fall,false,Rock.Detached?18:6,FMath::Clamp(.33+Energy*.036,.51,1.24));
    if(!Reported)FX.Hit(At,FVector::RightVector,V,FMath::Clamp(.063*Energy,.25,1.26),UndertowFX::EStock::Stone,Projectile);
}

// S.Cues merges every combatant. A hit is local to its world contact, not
// the primary pilot's ray. Only a small tolerance around that point is allowed
// for different tessellations of the ray mesh and the displayed assembly.
// Emit the primary flash once in Events and only add secondary failure here.
void FTideRegion::CueImpulse(FHarbourFX& FX,const FSounding& S,const FCue& Cue)
{
    if(!Active || !Shown || !S.Playing() || Cue.Size<=0. || Cue.At.ContainsNaN())return;
    const bool Water=Cue.Kind==EBeat::Splash && Cue.Surface==ContactSurface::Water;
    if(Cue.Kind!=EBeat::Crash && !Water)return;
    const FVector Dir=Cue.Direction.GetSafeNormal(1.e-7,-Cue.Normal.GetSafeNormal());
    if(Dir.IsNearlyZero() || Dir.ContainsNaN())return;
    if(Cue.Surface==ContactSurface::Gate){
        for(auto& Gate:Gates){
            if(Gate.Hold>0. || FVector::DistSquared2D(Gate.Foot,Cue.At)>63.*63.)continue;
            Gate.Rate+=Dir.GetSafeNormal2D(1.e-7,FVector::RightVector)*FMath::Min(1.43,3.24*double(Cue.Size));
            Gate.Hold=.26;++Strikes;
        }
        return;
    }
    if(Cue.Surface!=ContactSurface::Shore && !Water)return;
    const double Energy=FMath::Clamp(double(Cue.Size)*(Water?13.6:19.),.1,21.);
    const double Radius=FMath::Clamp(.08+double(Cue.Size)*.32,.11,.64);
    Sweep(FX,S,Cue.At-.15*Dir,Cue.At+.15*Dir,Radius,Energy,false,true);
}

void FTideRegion::Sweep(FHarbourFX& FX,const FSounding& S,FVector A,FVector B,double Radius,double Energy,bool Projectile,bool Reported)
{
    using namespace RegionMotion;
    if(!Shown || !Active || A.ContainsNaN() || B.ContainsNaN() || FVector::DistSquared(A,B)<1.e-10)return;
    const FVector Unit=(B-A).GetSafeNormal();
    FVector P;
    const double Low=FMath::Min(A.Z,B.Z)-Radius,High=FMath::Max(A.Z,B.Z)+Radius;
    if(Active==1){
        if(Hoist && HoistHold<=0. && High>52. && Low<148. && Dist(A,B,Pin+Hanging.Axis*59.)<Radius+69.){
            if(SweepSurface(Hoist,A,B,Radius,P)){
                const double Arm=FMath::Clamp((Pin.Z-P.Z)/Hanging.Span,.11,1.);
                Impulse+=Unit*FMath::Min(6.3,Energy*.51*Arm);
                if(!Reported)FX.Hit(P,-Unit,Unit,FMath::Min(.96,.067*Energy),UndertowFX::EStock::Cable,Projectile);
                HoistHold=.38;++Strikes;++FX.Stats.Struck;
            }
        }
        if(Low>8. || High< -8.)return;
        for(auto& Piece:Floes){
            if(Piece.Wait>0. || Dist(A,B,Piece.Centre+Piece.Offset)>Radius+Piece.Radius*1.52+Piece.Gap+4.1)continue;
            if(SweepSurface(Piece.L,A,B,Radius,P) || SweepSurface(Piece.R,A,B,Radius,P))
                Crack(FX,S,Piece,P,Unit,Energy,Projectile);
        }
    }else if(Low<=46. && High>=-8.){
        if(FMath::Max(A.Y,B.Y)+Radius>216.){
            for(auto& R:Runners){
                if(R.Wait>0. || Dist(A,B,R.Axis)>Radius+48.)continue;
                if(SweepSurface(R.Guard,A,B,Radius,P) || SweepSurface(R.Body,A,B,Radius,P))
                    Trip(FX,R,P,Unit,Energy,Projectile,Reported);
            }
        }
        if(FMath::Min(A.Y,B.Y)-Radius<-197.){
            for(auto& Rock:Scarps){
                if(Rock.Wait>0. || Rock.Detached || Dist(A,B,Rock.Mask)>Radius+Rock.Radius*2.36)continue;
                if(SweepSurface(Rock.Body,A,B,Radius,P))Fracture(FX,Rock,P,Unit,Energy,Projectile,Reported);
            }
        }
    }
}

void FTideRegion::Wave(const UndertowFX::FPressure& Front,double From)
{
    if(Active!=1 || !Shown)return;
    if(!Front.Wake && Hoist && HoistHold<=0.){
        const FVector Arm=Pin+Hanging.Axis*Hanging.Span-Front.Source;
        const double R=Arm.Size();
        if(R>From && R<=Front.Arrived){
            const double F=Front.Push*(1.-FMath::SmoothStep(.13,1.,R/Front.Range))/(1.+FMath::Square(R/42.));
            Impulse+=Arm.GetSafeNormal()*FMath::Min(4.6,.57*F);
        }
        return;
    }
    if(!Front.Wake)return;
    for(auto& Piece:Floes){
        const FVector Arm=Piece.Centre-Front.Source;
        const double R=Arm.Size2D();
        if(R<=From || R>Front.Arrived)continue;
        const double F=Front.Push*(1.-FMath::SmoothStep(.14,1.,R/Front.Range))/(1.+FMath::Square(R/27.));
        Piece.Velocity+=Arm.GetSafeNormal2D()*FMath::Min(1.74,.23*F);
        Piece.LiftRate=FMath::Min(4.13,Piece.LiftRate+F*.56);
    }
}

void FTideRegion::Tick(FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace RegionMotion;
    if(!Active || !Shown || !Stage.Feedback.IsValid())return;
    FHarbourFX& FX=*Stage.Feedback;
    const double T=FX.Now;
    Sample=T;
    if(Dt<=0.){Atmosphere(Stage,S,0.);return;}
    const double H=FMath::Min(Dt,.13);
    for(auto& Gate:Gates){
        Gate.Hold=FMath::Max(0.,Gate.Hold-H);
        if(Gate.Response.SizeSquared()+Gate.Rate.SizeSquared()>1.e-9){
            Gate.Rate=(Gate.Rate-Gate.Response*(27.*27.*H))/(1.+2.*.28*27.*H+27.*27.*H*H);
            Gate.Response=(Gate.Response+Gate.Rate*H).GetClampedToMaxSize(.059);
            Gate.Body->SetRelativeLocation((Gate.Foot+Gate.Response)*100.);
        }
    }
    if(Active==1){
        HoistHold=FMath::Max(0.,HoistHold-H);
        if(Hoist){
            // Wind force is proportional to frontal area. The long-span
            // block retains its momentum between impacts.
            const double Gust=.8+.29*FMath::Sin(.37*T)+.17*FMath::Cos(T*1.07);
            Hanging.Swing(H,FX.Air*(2.83*Gust),Impulse.GetClampedToMaxSize(7.4));
            Impulse=FVector::ZeroVector;
            Hoist->SetRelativeRotation(FQuat::FindBetweenNormals(FVector::DownVector,Hanging.Axis));
        }
        for(int32 J=0;J<Drifts.Num();++J){
            FVector P=DriftCentres[J];
            P.Z=FMath::Clamp(.43*OceanState::Height(S,P,false),-.96,.96);
            P.X+=.43*FMath::Sin(.42*T+J*1.97);
            const double Tilt=.26*FMath::Cos(.91*T+J);
            Drifts[J]->SetRelativeLocationAndRotation(P*100.,FRotator(Tilt,.14*FMath::Sin(T*.21+J),-.54*Tilt));
        }
        for(auto& F:Floes){
            F.Wait=FMath::Max(0.,F.Wait-H);
            F.Velocity*=FMath::Exp(-.79*H);
            F.Offset=(F.Offset+F.Velocity*H).GetClampedToMaxSize(11.);
            Spring(F.Lift,F.LiftRate,3.83,.29,H,0.);
            F.Spin+=F.SpinRate*H;
            F.SpinRate*=FMath::Exp(-.81*H);
            if(F.Cleaved){F.Age+=H;F.Gap=.64*F.Radius*(1.-FMath::Exp(-.97*F.Age));}
            const FVector C=F.Centre+F.Offset;
            const double Z=OceanState::Height(S,C,false);
            for(int32 Side:{-1,1}){
                auto* Piece=Side<0?F.L:F.R;
                const FQuat Spin(FVector::UpVector,F.Spin+Side*F.Gap*.041);
                FVector P=C+Spin.RotateVector(F.Axis*((F.Half+F.Gap)*Side));
                P.Z=.64*Z+.36*OceanState::Height(S,P,false)+F.Lift;
                const FVector SampleAt=F.Cleaved?P:C;
                const double X=OceanState::Height(S,SampleAt+FVector(4.,0.,0.),false)-OceanState::Height(S,SampleAt-FVector(4.,0.,0.),false);
                const double Y=OceanState::Height(S,SampleAt+FVector(0.,4.,0.),false)-OceanState::Height(S,SampleAt-FVector(0.,4.,0.),false);
                const FQuat Tilt=FQuat::FindBetweenNormals(FVector::UpVector,FVector(-X,-Y,8.).GetSafeNormal());
                if(!F.Cleaved){
                    P=C+Tilt.RotateVector(Spin.RotateVector(F.Axis*(F.Half*Side)));
                    P.Z+=Z+F.Lift;
                }
                Piece->SetRelativeLocationAndRotation(P*100.,Tilt*Spin);
            }
        }
    }else{
        for(int32 I=0;I<Runners.Num();++I){
            auto& R=Runners[I];
            R.Wait=FMath::Max(0.,R.Wait-H);
            const double Load=FMath::Clamp(OceanState::Height(S,R.Axis-FVector(0.,32.,0.),false)*.018,-.037,.037);
            const double Idle=(I%2?-1.:1.)*(.102+.024*FMath::Sin(.21*T+I*1.41)+Load);
            R.Speed+=(Idle*(R.Tripped?0.:1.)-R.Speed)*(1.-FMath::Exp(-H*(R.Tripped?.62:.93)));
            R.Phase=FMath::Fmod(R.Phase+R.Speed*H,6.283185307179586);
            R.Body->SetRelativeRotation(FQuat(FVector::RightVector,R.Phase));
            Spring(R.Deflection,R.BendRate,R.Tripped?5.84:12.,R.Tripped?.56:.31,H,R.Tripped?1.18:0.);
            if(R.Guard)R.Guard->SetRelativeRotation(FQuat(FVector::ForwardVector,FMath::Clamp(R.Deflection,-.14,1.37)));
            if(R.Release>0.){
                R.Release-=H;R.NextJet-=H;
                if(R.NextJet<=0.){
                    const double Pressure=FMath::Clamp(R.Release/3.4,.09,1.);
                    const FVector Jet(Random.FRandRange(-1.7f,1.7f),-21.*Pressure,-3.14*Pressure);
                    FX.Puff(R.Vent,Jet,1.67,.54*Pressure);
                    FX.Grain(EGrain::Drop,R.Vent,Jet,.17,1.76,.31,.0,FLinearColor(.48f,.73f,.87f,.86f));
                    R.NextJet+=.046+(1.-Pressure)*.082;
                }
            }
        }
        for(auto& Cap:Scarps){
            Cap.Wait=FMath::Max(0.,Cap.Wait-H);
            if(!Cap.Detached || Cap.Age>=4.5)continue;
            Cap.Age+=H;
            Cap.Rate+=H*(Gravity*FMath::Sin(Cap.Angle+.16)/FMath::Max(1.34,Cap.Radius)-.42*Cap.Rate);
            Cap.Angle=FMath::Min(2.46,Cap.Angle+H*Cap.Rate);
            const double Free=FMath::Max(0.,Cap.Age-.46);
            Cap.Drift.Z=-.5*Gravity*Free*Free;
            Cap.Drift.Y=FMath::Min(15.,7.*Free);
            const FQuat Spin(Cap.Axis,Cap.Angle);
            const FVector Loc=Cap.Root+Cap.Drift;
            Cap.Body->SetRelativeLocationAndRotation(Loc*100.,Spin);
            const FVector Mass=Loc+Spin.RotateVector(Cap.Mask-Cap.Root);
            if(!Cap.Splashed && Mass.Z<=OceanState::Height(S,Mass,false)+.54*Cap.Radius){
                Cap.Splashed=true;
                const FVector Strike=Mass+FVector(0.,3.,0.);
                FX.Spout(S,Strike,FVector::RightVector,1.16,4.12,4.21);
                FX.Foam(Strike,FVector::RightVector,5.47,7.22,3.61,3.34,3.11,.86);
            }
        }
    }
    Atmosphere(Stage,S,H);
    if(FX.Verbose && T>=LastReport){
        LastReport=T+2.;
        UE_LOG(LogTemp,Display,TEXT("REGION motion id=%d t=%.2f hard=%d splits=%d trips=%d falling=%d swing=%.4f speed=%.4f spray=%d"),
            Active,T,Strikes,Splits,Trips,Falls,Hanging.Axis.X,Runners.IsEmpty()?0.:Runners[0].Speed,FX.Grains.Num());
    }
}
