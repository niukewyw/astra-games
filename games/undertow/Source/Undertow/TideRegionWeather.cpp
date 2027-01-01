#include "TideRegion.h"
#include "Components/PointLightComponent.h"

namespace RegionWeather
{
    double Fract(double T){return T-FMath::FloorToDouble(T);}
    void Clear(FProcMeshSection& Data,int32 Vertices)
    {
        Data.ProcVertexBuffer.Reset(Vertices);
        Data.ProcIndexBuffer.Reset(3*Vertices);
        Data.SectionLocalBox.Init();
        Data.bEnableCollision=false;
    }
    // Curved puffs are evaluated in three dimensions along separate plume
    // streamlines. They share the sea mist material, but have independent
    // culling, lifetime and tessellation for kilometre-scale backgrounds.
    void Billow(FProcMeshSection& Mesh,FVector Core,FVector Side,FVector Up,
                FVector Normal,double Curve,FLinearColor Tint,double Seed,double Age,int32 Tiles=3)
    {
        const uint32 Base=Mesh.ProcVertexBuffer.Num(),Row=Tiles+1;
        const FColor C=Tint.ToFColor(false);
        for(int32 V=0;V<=Tiles;++V){
            const double T=double(V)/Tiles,Y=2.*T-1.;
            for(int32 U=0;U<=Tiles;++U){
                const double S=double(U)/Tiles,X=2.*S-1.;
                const uint32 K=Base+V*Row+U;
                auto& P=Mesh.ProcVertexBuffer.AddDefaulted_GetRef();
                P.Position=100.*(Core+Side*X+Up*Y+Normal*(Curve*(1.-X*X-Y*Y)));
                P.Normal=Normal;
                P.Color=C;
                P.UV0=FVector2D(S,T);P.UV1=FVector2D(Seed,0.);P.UV2=FVector2D(Age,1.);
                Mesh.SectionLocalBox+=P.Position;
                if(U && V){
                    Mesh.ProcIndexBuffer.Append({K-Row-1,K-Row,K-1,K-1,K-Row,K});
                }
            }
        }
    }
    void Plume(FProcMeshSection& Data,FVector At,FVector Eye,double radius,double width,FLinearColor C,double Seed,double State)
    {
        const FVector To=(Eye-At).GetSafeNormal(1.e-6,-FVector::ForwardVector);
        const FVector Side=(To^FVector::UpVector).GetSafeNormal(1.e-6,FVector::RightVector);
        const FVector Lift=(Side^To).GetSafeNormal(1.e-7,FVector::UpVector);
        const double Twist=.47*FMath::Sin(Seed*3.374+State*3.43);
        const FVector Across=Side*FMath::Cos(Twist)+Lift*FMath::Sin(Twist);
        const FVector Vertical=Lift*FMath::Cos(Twist)-Side*FMath::Sin(Twist);
        Billow(Data,At,Across*width,Vertical*radius,To,radius*.27,C,Seed,State);
    }
    void Coal(FProcMeshSection& Mesh,FVector At,FVector Eye,FVector Velocity,double Radius,double Length,
              double Value,double Opacity,double G)
    {
        const FVector N=(Eye-At).GetSafeNormal(1.e-6,-FVector::ForwardVector);
        const FVector Side=(N^Velocity).GetSafeNormal(1.e-6,FVector::RightVector);
        const FVector Alt=(Side^N).GetSafeNormal(1.e-6,FVector::UpVector);
        Billow(Mesh,At,Side*Radius,Alt*Length,N,0.,
            FLinearColor(1.f,float(G),.075f,float(Opacity)),Value,0.,1);
    }
}

void FTideRegion::Atmosphere(FTideStage& Stage,const FSounding& S,double Dt)
{
    using namespace RegionWeather;
    FHarbourFX& FX=*Stage.Feedback;
    FBank& Bank=Banks[Active];
    if(!FX.Enabled){
        if(Bank.Ash)Bank.Ash->SetVisibility(false);
        if(Bank.Fire)Bank.Fire->SetVisibility(false);
        LastDraw=-1.;
        return;
    }
    const double T=FX.Now;
    const int32 Detail=FX.Quality;
    const FVector Eye=Stage.Lens.At;
    if(Active==1){
        if(Dt<=0. || T<NextBoil)return;
        NextBoil=T+Random.FRandRange(.17f,.47f);
        // Mist at the chilled drain bends on the inhabited quay, with a
        // separate lee breaker when wave crests reach grounded ice.
        const int32 I=Random.RandRange(0,3);
        const FVector Drain(-344.8+144.*I,235.9,37.98);
        if(FVector::DistSquared(Drain,Eye)<336.*336.){
            FX.Puff(Drain,FVector(-.6,-3.7,1.11),1.47,.184);
        }
        if(!Drifts.IsEmpty()){
            const int32 K=Random.RandRange(0,Drifts.Num()-1);
            FVector Edge=Drifts[K]->GetComponentLocation()*.01;
            Edge.X+=Random.FRandRange(-12.f,12.f);
            const double Height=OceanState::Height(S,Edge,false);
            if(Height>.21 && FVector::DistSquared(Edge,Eye)<312.*312.){
                Edge.Z=Height;
                FX.Foam(Edge,FVector(0.,Edge.Y<0.?1.:-1.,0.),2.71,5.67,1.6,1.13,2.54,.52);
            }
        }
        return;
    }
    if(!Bank.Ash || !Bank.Fire)return;
    if(Dt>0. && T>=NextSpray && !Runners.IsEmpty()){
        NextSpray=T+Random.FRandRange(.13f,.26f);
        const int32 I=Random.RandRange(0,Runners.Num()-1);
        const FRunner& Drive=Runners[I];
        FVector FoamAt=Drive.Axis+FVector(Drive.Speed<0.?16.:-16.,-20.3,-17.);
        FoamAt.Z=OceanState::Height(S,FoamAt,false);
        if(FMath::Abs(Drive.Speed)>.047 && FVector::DistSquared(Eye,FoamAt)<303.*303.){
            FX.Foam(FoamAt,-FVector::RightVector,2.42,5.21,2.14,1.48,2.7,.61);
            if(Detail>0 && FoamAt.Z>.37)FX.Spout(S,FoamAt,-FVector::RightVector,.31,1.61,1.71);
        }
    }
    if(Dt>0. && T>=NextBoil){
        NextBoil=T+Random.FRandRange(.28f,.6f);
        const FVector Flue(Random.FRand()>.5f?118.:152.,362.,146.47);
        if(FVector::DistSquared(Flue,Eye)<441.*441.)FX.Puff(Flue,FVector(-3.62,4.,17.),5.17,.33,true);
    }
    if(LastDraw>=0. && T-LastDraw<(Detail==2?.039:Detail==1?.057:.083))return;
    LastDraw=T;
    const double Hearth=.69+.17*FMath::Cos(T*3.84)+.11*FMath::Sin(T*6.73);
    const double Burst=FMath::Pow(FMath::Max(0.,FMath::Cos(T*.621-.47)),6.);
    if(Bank.Mouth)Bank.Mouth->SetIntensity(float(215000.*(Hearth+.64*Burst)));
    if(Bank.Shore)Bank.Shore->SetIntensity(float(41700.*(.75+.21*FMath::Cos(T*2.47)+.09*FMath::Sin(T*4.93))));
    // Distant smoke is bound to the crater and curves into the prevailing wind.
    // The stream exists before the first title frame. Its cycle is continuous.
    const FVector Rim(1302.,-455.,457.);
    const FVector Drift=(-FVector::ForwardVector*.47+FVector::RightVector*.885).GetSafeNormal();
    const int32 Count=18+Detail*9;
    Clear(AshVolume,16*(Count+14));
    for(int32 I=Count-1;I>=0;--I){
        const double Phase=I*2.399963;
        const double Age=Fract(T*(.053+.0035*(I%3))+double(I)/Count);
        const double Rad=28.+Age*107.;
        const double Up=18.+Age*(462.-231.*Age);
        const double Run=Age*Age*(426.+32.*FMath::Sin(Phase))+Age*54.;
        const FVector Swirl(FMath::Cos(Phase+Age*5.4),FMath::Sin(Phase+Age*6.7),.54*FMath::Cos(Phase+Age*4.));
        const FVector At=Rim+FVector::UpVector*Up+Drift*Run+Swirl*(Rad*.56);
        const double Edge=FMath::SmoothStep(.0,.081,Age)*(1.-FMath::SmoothStep(.67,.999,Age));
        const double Ash=.156+.206*Age+.037*FMath::Cos(Phase);
        const double Firelight=FMath::Max(0.,.391-2.4*Age)*(.61+Hearth*.43);
        const FLinearColor Tint(float(Ash+Firelight),float(Ash*.85+Firelight*.3),float(Ash*.81+.016),float(.74*Edge));
        Plume(AshVolume,At,Eye,Rad,Rad*1.27,Tint,8.71+I*1.34,Age);
    }
    for(int32 I=0;I<8+Detail*3;++I){
        const double A=Fract(T*.165+I*.37813);
        const double Fade=FMath::Sin(3.14159265*A);
        const FVector At=FVector(787.,-244.,4.)+FVector(16.*FMath::Cos(I*3.22)-33.*A,
            28.*FMath::Sin(I*2.71)+32.*A*A,48.*A);
        Plume(AshVolume,At,Eye,17.+19.*A,22.+22.*A,FLinearColor(.74f,.59f,.54f,float(.44*Fade)),I*3.12,A);
    }
    Clear(Clinkers,4*(33+Detail*17));
    // Dross follows individual parabolas. Idle sparks and pressure-driven
    // fountains have independent speed, drag and cycle lengths.
    for(int32 I=0;I<29+Detail*17;++I){
        const double Seed=I*2.399963;
        const double Rate=.41+.042*(I%7);
        const double F=Fract(T*Rate+I*.58251);
        const double E=1.-F;
        const double Launch=22.+(1.+FMath::Sin(Seed))*9.4+12.*Burst;
        const FVector V(-10.+17.*FMath::Cos(Seed),16.*FMath::Sin(Seed),Launch);
        const double Life=F*(2.*Launch/9.80665);
        const FVector At=Rim+FVector(-11.,0.,-9.)+V*Life-FVector::UpVector*(4.903325*Life*Life);
        const FVector Flight=V-FVector::UpVector*(9.80665*Life);
        const double Size=1.04+1.37*E+1.93*Burst;
        Coal(Clinkers,At,Eye,Flight,Size,Size+Flight.Size()*.092,2.31+4.71*E,FMath::Sin(F*3.14159265),.38+.32*E);
    }
    Coal(Clinkers,Rim+FVector(-29.,0.,27.),Eye,FVector::UpVector,91.,82.,2.71+4.31*Hearth,.63,.39);
    Coal(Clinkers,Rim+FVector(-35.,0.,17.),Eye,FVector::UpVector,47.,35.+47.*Burst,8.39,.93,.64);
    Bank.Ash->SetProcMeshSection(0,AshVolume);Bank.Ash->SetVisibility(true);
    Bank.Fire->SetProcMeshSection(0,Clinkers);Bank.Fire->SetVisibility(true);
}
