#include "Reservoir.h"
#include "Tactical.h"
#include "TideStage.h"
#include "Engine/Texture2D.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "RHI.h"
#include "HAL/PlatformTime.h"

// 2-D finite-difference surface response to disturbances. The far-field
// wave spectrum is analytic and therefore does not tile at the grid seam.
// Eta and Rate represent displacement and vertical velocity residuals.
// c=sqrt(g*d) and the solver step give c*dt/dx=0.168 < 1/sqrt(2).
FReservoir::FReservoir()
{
    Eta.SetNumZeroed(Count);Rate.SetNumZeroed(Count);Air.SetNumZeroed(Count);
    Loss.SetNumUninitialized(Count);Lateral.SetNumZeroed(Count);
    for(int32 Y=0;Y<H;Y++)for(int32 X=0;X<W;X++){
        const auto I=Y*W+X;
        const int32 Border=FMath::Min(FMath::Min(X,W-1-X),FMath::Min(Y,H-1-Y));
        const float Sponge=1.f-FMath::SmoothStep(0.f,23.f,float(Border));
        const float SeaY=FMath::Abs(South+Y*Dx);
        const float Wall=FMath::SmoothStep(209.f,218.f,SeaY);
        Loss[I]=FMath::Exp(-(.503f+9.2f*Sponge+3.8f*Wall)/Hz);
    }
}
void FReservoir::Clear()
{
    for(auto& P:Source)P=FProbe{};
    for(auto* Field:{&Eta,&Rate,&Air,&Lateral})FMemory::Memzero(Field->GetData(),Count*sizeof(float));
    for(float& Amount:Drenched)Amount=0.f;
    LastTick=-1;Tick=Stamps=Waves=0;Peak=Debt=0;Cost=0;
}
void FReservoir::Bind(FSounding& Leader,FTactical* Group)
{
    Fleet=Group;
    if(Leader.Water.Context!=this){
        Clear();
        auto& Q=Leader.Water;
        Q.Context=this;Q.Producer=this;
        Q.Displaced=[](const void* State,FVector A){return static_cast<const FReservoir*>(State)->At(A,false);};
        Q.Velocity=[](const void* State,FVector A){return static_cast<const FReservoir*>(State)->At(A,true);};
        Q.Advance=[](void* State,FSounding& S,float Dt){static_cast<FReservoir*>(State)->Advance(S,Dt);};
    }
    if(Fleet&&Fleet->Engaged){
        for(auto& A:Fleet->Tracks)A.Water=Leader.Water;
        for(auto& A:Fleet->Escorts)A.Water=Leader.Water;
    }
}
FVector FReservoir::At(FVector Location,bool Speed) const
{
    const float X=(float(Location.X)-Left)/Dx,Y=(float(Location.Y)-South)/Dx;
    if(X<1||Y<1||X>=W-2||Y>=H-2)return FVector::ZeroVector;
    const int32 J=int32(X)+int32(Y)*W;
    const float U=X-int32(X),V=Y-int32(Y);
    auto Read=[&](const float* A,int32 I){
        return FMath::Lerp(FMath::Lerp(A[I],A[I+1],U),FMath::Lerp(A[I+W],A[I+W+1],U),V);
    };
    const float* A=Eta.GetData();
    if(!Speed)return FVector(0,0,Read(A,J));
    const float C=-4.08f/(2*Dx);
    return FVector(C*(Read(A,J+1)-Read(A,J-1)),C*(Read(A,J+W)-Read(A,J-W)),Read(Rate.GetData(),J));
}

void FReservoir::Displace(FVector AtWorld,double Radius,float Kick)
{
    const float X=(float(AtWorld.X)-Left)/Dx,Y=(float(AtWorld.Y)-South)/Dx;
    const float Inv=Dx/float(Radius);
    if(X<0||X>=W||Y<0||Y>=H)return;
    const int32 R=FMath::CeilToInt(1.21f/Inv);
    for(int32 J=FMath::Max(1,int32(Y)-R);J<=FMath::Min(H-2,int32(Y)+R);J++){
        for(int32 I=FMath::Max(1,int32(X)-R);I<=FMath::Min(W-2,int32(X)+R);I++){
            const float D=(FMath::Square(I-X)+FMath::Square(J-Y))*Inv*Inv;
            if(D>=1)continue;
            const float T=1.f-D;
            // A zero-mean cavity with a displaced lip: integral over a disc
            // of (4r^2-1)(1-r^2)^2 is zero, so a hit cannot fill the bay.
            const int K=I+W*J;
            const float Momentum=(4*D-1.f)*T*T*Kick;
            Rate[K]=FMath::Clamp(Rate[K]+Momentum,-9.2f,9.2f);
            Air[K]=FMath::Min(1.f,Air[K]+FMath::Abs(Kick)*.184f*T*T);
        }
    }
    ++Waves;
}

void FReservoir::Swept(int32 Id,FVector Position,double Radius,double Depth,float Scale)
{
    FProbe& Probe=Source[Id];
    const FVector Delta=Position-Probe.Last;
    const bool Was=Probe.Live&&Delta.SizeSquared()<FMath::Square(10.);
    Probe.Last=Position;
    Probe.Live=true;
    if(!Was||Scale<=0.f||Depth<=0)return;
    const float X=(float(Position.X)-Left)/Dx,Y=(float(Position.Y)-South)/Dx;
    if(X<0||X>=W||Y<0||Y>=H)return;
    const float Speed=FMath::Min(1.8f,float(Delta.Size2D()*Hz/19.));
    const float Up=FMath::Clamp(float(Delta.Z*Hz/16.),-1.4f,1.4f);
    const float Wet=FMath::Clamp(float(Depth/Radius),.0f,1.f);
    const float Magnitude=Scale*Wet;
    const float Load=(Speed+FMath::Abs(Up)*.64f)*Magnitude;
    if(Load<.012f)return;
    const FVector D=Delta.GetSafeNormal2D();
    const float Inv=Dx/float(Radius);
    const int32 R=FMath::CeilToInt(1.81f/Inv);
    const float Fx=float(D.X),Fy=float(D.Y);
    for(int32 J=FMath::Max(1,int32(Y)-R);J<=FMath::Min(H-2,int32(Y)+R);J++){
        for(int32 I=FMath::Max(1,int32(X)-R);I<=FMath::Min(W-2,int32(X)+R);I++){
            const float U=(I-X)*Inv,V=(J-Y)*Inv;
            const float L2=U*U+V*V;
            if(L2>3.24f)continue;
            const int32 K=I+W*J;
            const float Lift=(U*Fx+V*Fy)*Speed;
            const float R2=FMath::Max(0.f,1.f-L2/3.24f);
            const float Shape=R2*R2*R2;
            // A bow piles water ahead, its wake removes the same volume.
            const float Momentum=(Lift*1.38f+Up*(1.f-1.54321f*L2))*.54f*Shape*Magnitude;
            Rate[K]=FMath::Clamp(Rate[K]+Momentum,-8.33f,8.33f);
            const float Vorticity=Shape*(.032f+.053f*FMath::Abs(Lift)+.031f*L2)*Load;
            Air[K]=FMath::Min(1.f,Air[K]+Vorticity);
        }
    }
    ++Stamps;
}

void FReservoir::Machine(const FSounding& A)
{
    if(!A.Physics.Ready)return;
    const auto& M=A.Physics.Machine;
    const int Base=A.FrameId*8;
    const double Size=A.FrameId==1?1.178:A.FrameId==2?.832:1.;
    auto Touch=[&](int N,const FVector& At,double R,float Gain){
        if(At.Z>R+6.||At.Z< -R-11.){Source[Base+N].Live=false;return;}
        const float H0=float(OceanState::Height(A,At));
        Swept(Base+N,At,R,H0-At.Z+R,Gain);
    };
    for(int I=0;I<2;I++){
        // Track actual planted anchors and the cross-section at the local
        // waterline. Foot motion can lead the root by a whole stride.
        FVector F=M.Ankle[I].GetLocation(),K=M.Tibia[I].GetLocation();
        const double Blend=FMath::Clamp((-F.Z)/(FMath::Max(K.Z-F.Z,.001)),0.,1.);
        Touch(I,FMath::Lerp(F,K,Blend),6.93*Size,1.f);
        Touch(I+2,I?M.Knuckles:M.Palm,5.31*Size,.83f);
    }
    if(A.Left==1)Touch(4,A.FrameId==1?M.HammerFace:M.CutTip,A.FrameId==1?4.05:2.82,.83f);
    else Source[Base+4].Live=false;
    if(A.Left==2)Touch(5,M.Muzzle,4.24,.64f);
    else Source[Base+5].Live=false;
    Touch(6,M.Chest.GetLocation(),11.7*Size,1.4f);
}
void FReservoir::Animal(const FSounding& A)
{
    const auto& Body=A.Physics.Animal;
    if(!Body.Bind||Body.Num<=0)return;
    const int Base=24+A.BeastId*8;
    int Index=0;
    auto Touch=[&](int I,double R,float Gain){
        if(I<0||I>=Body.Num||Index>=8)return;
        const FVector P=Body.Centre(I);
        const int Slot=Base+Index++;
        const double H0=P.Z>R+5.?0.:OceanState::Height(A,P);
        const float W=1.f-float(FMath::SmoothStep(R*.76,R+5.,FMath::Abs(P.Z-H0)));
        Swept(Slot,P,R,H0-P.Z+R,Gain*W);
    };
    Touch(0,A.BeastId==2?19.:15.,.64f);
    Touch(Body.Bind->Head,9.27,1.07f);
    int LastTail=-1;
    for(int I=0;I<Body.Num;I++)if(Body.Bind->Role[I]==EAbyssPart::Tail||Body.Bind->Role[I]==EAbyssPart::Fluke)LastTail=I;
    Touch(LastTail,6.81,.97f);
    for(int I=0;I<Body.Num&&Index<8;I++){
        auto Type=Body.Bind->Role[I];
        if(Type==EAbyssPart::Paw||Type==EAbyssPart::Hock||Type==EAbyssPart::Heel||
           Type==EAbyssPart::Shin||Type==EAbyssPart::Hook)Touch(I,6.53,.77f);
    }
}
void FReservoir::Hull(const FSounding& A)
{
    const auto& Hinge=A.Physics;
    const FRotator Facing(Hinge.Pitch,Hinge.HullYaw,Hinge.Roll);
    const FVector Pos(A.Boat.X,A.Boat.Y,Hinge.Heave);
    const float Float=A.Shell>0.f?1.f:.23f;
    // Two fine wave-piercing bows, not a single lump of displaced water
    // down the middle of the open tunnel. Sample local waves and trim.
    for(int Side=0;Side<2;Side++){
        const double Beam=Side?8.22:-8.22;
        for(int Strip=0;Strip<3;Strip++){
            const double X=Strip==0?27.54:Strip==1?16.25:-25.06;
            const FVector P=Pos+Facing.RotateVector(FVector(X,Beam,0));
            const double Radius=Strip==0?5.84:Strip==1?4.76:6.12;
            const double Load=FMath::Clamp((3.+OceanState::Height(A,P)-P.Z)/4.,0.,1.);
            Swept(48+3*Side+Strip,P,Radius,Load*Radius,(Strip==0?1.89f:Strip==1?.86f:1.39f)*Float);
        }
    }
}
void FReservoir::Advance(FSounding& S,float Dt)
{
    if(S.Page==EWatch::Hangar||S.Page==EWatch::Options||S.Page==EWatch::Paused||S.Page==EWatch::Title)return;
    const double Start=FPlatformTime::Seconds();
    for(const auto& Ripple:S.Ripples){
        if(Ripple.Age>.00001f||Ripple.Power<.035f)continue;
        // Large explosions should spread further, not launch a higher,
        // perfectly round wall. Width grows with the displaced volume.
        Displace(Ripple.At,4.12+3.36*FMath::Sqrt(Ripple.Power),FMath::Min(7.38f,Ripple.Power*3.34f));
    }
    Debt+=Dt*Hz;
    while(Debt>=1.f-1.e-5f){
        Debt-=1.f;
        Machine(S);Animal(S);Hull(S);
        if(Fleet&&Fleet->Engaged){
            for(const auto& E:Fleet->Tracks)Animal(E);
            for(int I=0;I<Fleet->Friends;I++)Machine(Fleet->Escorts[I]);
        }
        Solve();
        // Pose updates ran before the new 30 Hz surface. A receding crest
        // can reveal the tooth this very frame, with no new rigid-body step.
        S.Physics.Animal.RefreshExposure(S);
        if(Fleet&&Fleet->Engaged)
            for(auto& E:Fleet->Tracks)E.Physics.Animal.RefreshExposure(E);
    }
    Cost+=FPlatformTime::Seconds()-Start;
}
void FReservoir::Solve()
{
    auto* A=Eta.GetData();auto* V=Rate.GetData();
    auto* B=Lateral.GetData();auto* F=Air.GetData();
    const float* Fade=Loss.GetData();
    constexpr float K=9.80665f*10.3f/(Dx*Dx*Hz);
    constexpr float Span=1.f/Hz;
    // Locally reflecting harbour walls, open along the shipping channel.
    // Shallow water pressure exchange is synchronous at each grid boundary.
    for(int Y=1;Y<H-1;Y++){
        const float Bank=South+Y*Dx;
        const int Prev=Bank<=-218.f?0:-W;
        const int Next=Bank>=218.f?0:W;
        for(int J=1+Y*W;J<W-1+Y*W;J++){
            const float Lap=A[J-1]+A[J+1]+A[J+Prev]+A[J+Next]-4*A[J];
            const float Visc=V[J-1]+V[J+1]+V[J+Prev]+V[J+Next]-4*V[J];
            B[J]=((V[J]+K*Lap)+.035f*Visc)*Fade[J];
        }
    }
    for(int J=W;J<Count-W;J++){
        if((J%W)==0||(J%W)==W-1)continue;
        float Level=A[J]+B[J]*Span;
        if(FMath::Abs(Level)>2.82f){
            Level=FMath::Clamp(Level,-2.82f,2.82f);
            B[J]*=.62f;
        }
        // Wind carries the foam toward -X; entrained air dissipates over
        // several seconds and the old trail stays behind as the hull turns.
        const float Bubbles=FMath::Lerp(F[J],F[J+1],.027f);
        F[J]=FMath::Clamp(Bubbles*.978f+FMath::Max(0.f,FMath::Abs(B[J])-2.37f)*.026f,0.f,1.f);
        A[J]=Level;V[J]=B[J];
        Peak=FMath::Max(Peak,FMath::Abs(Level));
    }
    Tick++;
}

void FReservoir::Upload(UMaterialInstanceDynamic* Mat)
{
    if(!WaterMap){
        WaterMap=UTexture2D::CreateTransient(W,H,PF_FloatRGBA);
        WaterMap->AddressX=WaterMap->AddressY=TA_Clamp;
        WaterMap->Filter=TF_Bilinear;
        WaterMap->SRGB=false;
        WaterMap->NeverStream=true;
        WaterMap->UpdateResource();
        Mat->SetTextureParameterValue(TEXT("Basin"),WaterMap);
        Mat->SetVectorParameterValue(TEXT("BasinUV"),FLinearColor((.5f-Left/Dx)/W,(.5f-South/Dx)/H,1.f/(W*Dx),1.f/(H*Dx)));
        LastTick=-1;
    }
    if(LastTick==Tick)return;
    LastTick=Tick;
    const float* Height=Eta.GetData();
    const float* Foam=Air.GetData();
    FFloat16Color* Cells=new FFloat16Color[Count]();
    for(int32 I=0;I<Count;I++){
        if(I<W||I>=Count-W||(I%W)==0||(I%W)==W-1){
            Cells[I]=FFloat16Color(FLinearColor(0,0,0,0));
        }else{
            Cells[I]=FFloat16Color(FLinearColor(Height[I],(Height[I+1]-Height[I-1])*(.5f/Dx),
                  (Height[I+W]-Height[I-W])*(.5f/Dx),Foam[I]));
        }
    }
    WaterMap->UpdateTextureRegions(0,1,new FUpdateTextureRegion2D(0,0,0,0,W,H),
          sizeof(FFloat16Color)*W,sizeof(FFloat16Color),reinterpret_cast<uint8*>(Cells),
          [](uint8* Bytes,const FUpdateTextureRegion2D* Regions){
              delete[] reinterpret_cast<FFloat16Color*>(Bytes);
              delete Regions;
          });
}
void FReservoir::Coat(UMaterialInstanceDynamic* Mat,int32 Body,float Wet,float Step)
{
    if(!Mat||!WaterMap)return;
    if(Bound[Body]!=Mat){
        Mat->SetTextureParameterValue(TEXT("Basin"),WaterMap);
        Mat->SetVectorParameterValue(TEXT("BasinUV"),FLinearColor((.5f-Left/Dx)/W,(.5f-South/Dx)/H,1.f/(W*Dx),1.f/(H*Dx)));
        Bound[Body]=Mat;
    }
    const float Persistence=Body==6?.81f:Body>=3?.29f:.42f;
    auto& Coverage=Drenched[Body];
    Coverage=FMath::Max(Wet,Coverage*FMath::Exp(-Step*Persistence));
    Mat->SetVectorParameterValue(TEXT("Wash"),FLinearColor(1.f,Coverage,Body==6?3.f:Body>=3?2.f:1.f,0.f));
}
void FTideStage::PreparePool(FSounding& S)
{
    if(!Pool)Pool=MakeShared<FReservoir>();
    Pool->Bind(S,Fleet);
}
void FTideStage::TransferWater(FSounding& S)
{
    if(!Pool)PreparePool(S);
    Pool->Upload(Sea);
    auto WetMachine=[&](const FSounding& P){
        const auto& H=P.Physics.MechWater;
        const float Wet=H.Count>1?FMath::Clamp(float(1.64*H.Sample[0].Wet+.29*H.Sample[1].Wet),0.f,1.f):0.f;
        Pool->Coat(Machines[P.FrameId].Surface,P.FrameId,Wet,S.Delta);
    };
    auto WetCreature=[&](const FSounding& E){
        const float Wet=FMath::SmoothStep(5.f,42.f,-E.Physics.Depth);
        Pool->Coat(Fauna[E.BeastId].Surface,3+E.BeastId,Wet,S.Delta);
    };
    WetMachine(S);WetCreature(S);
    if(Fleet&&Fleet->Engaged){
        for(const auto& E:Fleet->Tracks)WetCreature(E);
        for(int J=0;J<Fleet->Friends;J++)WetMachine(Fleet->Escorts[J]);
    }
    Pool->Coat(Boat.Surface,6,.31f*S.VesselHit,S.Delta);
}
