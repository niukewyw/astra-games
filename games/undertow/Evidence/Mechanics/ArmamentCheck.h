// Geometry-only verification against the same rendered parts as the combat arm.
// The tool-to-sleeve seat and the winch/fairlead hardware are intentional joints.
// These checks look for unintended crossings of unrelated parts and the bed.
#pragma once
namespace SweepFit
{
struct FEnvelopeProbe
{
    const FTree& Mesh;
    const FVector Vertical;
    double Low=1.e8;
    void Descend(int Start)
    {
        const auto& Box=Mesh.Tree[Start];
        const FVector H=Box.Half;
        const double Z=(Box.Mid|Vertical)-std::abs(H.X*Vertical.X)-std::abs(H.Y*Vertical.Y)-std::abs(H.Z*Vertical.Z);
        if(Z>=Low)return;
        if(Box.Count){
            for(int F=Box.Begin;F<Box.Begin+Box.Count;++F)for(auto Point:Mesh.Faces[F].V)
                Low=std::min(Low,Point|Vertical);
            return;
        }
        int A=Start+1,B=Box.Right;
        if((Mesh.Tree[A].Mid|Vertical)>(Mesh.Tree[B].Mid|Vertical))std::swap(A,B);
        Descend(A);Descend(B);
    }
};

int Receiver(int Frame)
{
    FBoneSet Rig;
    if(!Rig.Load(*FString::Printf("m%02d",Frame+1))||!Rig.Get("Fairlead"))return 2;
    std::map<FName,FTree> Mesh;
    for(FName Key:{"Breech","ArmP","Rails","Muzzle","LegP","Coil0"})Mesh[Key].Read(Rig.Get(Key));
    for(int Mode=0;Mode<4;++Mode){
        FSounding S;
        TrialLab::Set(S,Frame,Frame,Mode>=2?57.:156.,2);
        for(int K=0;K<302;++K){
            FOrder O;
            O.Line=Mode<=2&&K>=(Mode==2?74:0)&&K<(Mode==2?185:Mode==1?137:193);
            if(Mode==1){O.Right=-1.f;O.Dash=K==12;}
            if(Mode==2)O.Crouch=K<202;
            if(Mode==3){O.Anchor=K<181;O.Punch=K==25||K==187;}
            TrialLab::Beat(S,O);FArticulation::Rig(Rig,S);
            if(K%7||K<21)continue;
            const auto& P=S.Physics;
            const auto& M=P.Machine;
            const auto A=M.Elbow[0];
            const auto Dir=A.InverseTransformPosition(M.Shoulder[0].GetLocation()).GetSafeNormal();
            FString Hits;
            for(FName Moving:{"Breech","Rails","Coil0","Muzzle"}){
                const auto Tool=Rig.World(Rig.Get(Moving));
                for(FName Body:{"ArmP","LegP"}){
                    auto Shell=Rig.World(Rig.Get(Body));
                    FPair Hit(Mesh[Moving],Mesh[Body],Tool,Shell,false);
                    Hit.Test(0,0);
                    if(!Hit.Hits)continue;
                    int J=1;
                    for(;J<40;J++){
                        const FTransform Shift(Tool.GetRotation(),Tool.GetLocation()+A.TransformVectorNoScale(FVector(0,0,-.25*J)));
                        FPair Adjust(Mesh[Moving],Mesh[Body],Shift,Shell,false);
                        Adjust.Test(0,0);if(!Adjust.Hits)break;
                    }
                    Hits+=FString::Printf(" %s/%s:%.2f",Moving.c_str(),Body.c_str(),J*.25);
                }
            }
            if(Hits.size()||K==126||K==210){
                auto X=FCarriage(S);
                printf("M%d mode%d tick%03d local %.2f,%.2f,%.2f slide%.2f/%.2f/%.2f recoil%.2f stop%.2f sight%.2f %.2f%s\n",
                    Frame+1,Mode,K,Dir.X,Dir.Y,Dir.Z,X.Breech(),X.Rails(),X.End(),X.Recoil,P.RailBack,P.Trigger,M.AimCosine,Hits.c_str());
            }
        }
    }
    return 0;
}
int Cassette(int Frame)
{
    FBoneSet Rig;
    if(!Rig.Load(*FString::Printf("m%02d",Frame+1))||!Rig.Get("Fairlead"))return 2;
    std::map<FName,FTree> Mesh;
    for(FName Key:{"Fairlead","Winch","Talon","ToolP","Bolt","ArmP","Breech"})Mesh[Key].Read(Rig.Get(Key));
    for(FName Key:{"Winch","Fairlead","Bolt"}){
        bool Done=false;
        const int Count=Key=="Winch"?24:1;
        for(int Amount=0;Amount<=64&&!Done;++Amount){
            int Crash=0,Brace=0;
            FVector RangeLo(1.e8),RangeHi(-1.e8);
            for(int Pose=0;Pose<Count;Pose++){
                Rig.Pose(Key,FRotator(Pose*360./Count,0.,0.),{0.,-.125*Amount,0.});
                const auto World=Rig.World(Rig.Get(Key));
                FPair Against(Mesh[Key],Mesh["Talon"],World,Rig.World(Rig.Get("Talon")),false);
                Against.Range=Amount==0;
                Against.Test(0,0);
                if(Against.Hits){
                    ++Crash;
                    RangeLo=RangeLo.ComponentMin(Against.Min);RangeHi=RangeHi.ComponentMax(Against.Max);
                }
                if(!Pose){
                    FPair Seat(Mesh[Key],Mesh["ToolP"],World,Rig.World(Rig.Get("ToolP")),false);
                    Seat.Test(0,0);
                    Brace+=Seat.Hits>0;
                }
            }
            if(!Amount&&Crash)printf("M%d %s base %d/%d hit local X %.3f..%.3f Y %.3f..%.3f Z %.3f..%.3f\n",
                Frame+1,Key.c_str(),Crash,Count,RangeLo.X,RangeHi.X,RangeLo.Y,RangeHi.Y,RangeLo.Z,RangeHi.Z);
            if(!Crash){
                printf("M%d %s first clear Y shift %+.3f m support %d\n",Frame+1,Key.c_str(),-.125*Amount,Brace);
                Done=true;
            }
        }
        Rig.Pose(Key,FRotator::ZeroRotator);
    }
    for(FName Key:{"ThumbP","KnuckleP","CurlP"})Mesh[Key].Read(Rig.Get(Key));
    for(FName Key:{"Fairlead","Winch","Bolt"}){
        for(FName Part:{"ThumbP","KnuckleP","CurlP"}){
            double Min=2.,Max=-1.;
            for(int K=0;K<=200;K++){
                PoseHands::Fingers(Rig,0,float(K*.005));
                FPair Hit(Mesh[Key],Mesh[Part],Rig.World(Rig.Get(Key)),Rig.World(Rig.Get(Part)),false);
                Hit.Test(0,0);
                if(Hit.Hits){Min=std::min(Min,K*.005);Max=std::max(Max,K*.005);}
            }
            if(Max>=0.)printf("M%d hand %s/%s contact %.3f..%.3f\n",Frame+1,Key.c_str(),Part.c_str(),Min,Max);
        }
    }
    PoseHands::Fingers(Rig,0,0.f);
    const double Diameter=Frame==0?3.17:Frame==1?4.21:2.81;
    const FTransform Outer=Rig.World(Rig.Get("ToolP"));
    for(int N=0;N<=40;++N){
        const double Offset=N*.125;
        double Worst=0.;
        for(int Step=0;Step<6;++Step){
            Rig.Pose("Winch",FRotator(Step*60.,0.,0.),{0.,-Offset,0.});
            FPair Fit(Mesh["Winch"],Mesh["ToolP"],Rig.World(Rig.Get("Winch")),Outer,false);
            Fit.Range=true;Fit.Test(0,0);
            Worst=std::max(Worst,Fit.Leg);
        }
        std::printf("M%d wheel Y %+.3f outer contact reach %.3f vs flange radius %.3f\n",Frame+1,-Offset,Worst,Diameter);
        if(Worst<.001)break;
    }
    Rig.Pose("Winch",FRotator::ZeroRotator);
    for(int Mode=0;Mode<6;++Mode){
        FSounding S;TrialLab::Set(S,Frame,Frame,156.,2);
        if(Mode>=3){
            S.Reset(Mode==5?EWatch::Title:EWatch::Hangar);
            S.Left=S.Requested=2;S.Anim=Mode==4;
        }
        int Limit=41,MaxK=0,Blocked=0;
        for(int K=0;K<360;K++){
            if(Mode<3){
                FOrder O;
                if(Mode==0&&(K==24||K==68||K==112))S.Receive(26.f);
                if(Mode==1){if(K==45)O.Want=0;if(K==176)O.Want=2;}
                if(Mode==2){O.Anchor=K<166;O.Punch=K==32;}
                TrialLab::Beat(S,O);FArticulation::Rig(Rig,S);
            }else{
                S.Extension=K<=100?K*.01f:1.f;S.Clock=K*.054f;
                YardPose::Resting(Rig,S,Mode==5);FArticulation::Left(Rig,S);
            }
            if(!Rig.Get("Breech")->Visible)continue;
            // At a given pose, find the first slide position on the path
            // from extended to stowed that crosses the upper arm.
            const int End=std::min(Limit,int(std::ceil(FCarriage(S).Breech()*4.)));
            for(int Q=0;Q<=End;Q++){
                Rig.Pose("Breech",FRotator::ZeroRotator,{0,0,.25*Q});
                FPair Pair(Mesh["Breech"],Mesh["ArmP"],Rig.World(Rig.Get("Breech")),Rig.World(Rig.Get("ArmP")),false);
                Pair.Test(0,0);
                if(Pair.Hits){
                    ++Blocked;
                    if(Q<Limit){Limit=Q;MaxK=K;}
                    break;
                }
            }
        }
        printf("M%d chamber %d free slide %.2f m tightest step %d crossed %d\n",Frame+1,Mode,.25*(Limit-1),MaxK,Blocked);
    }
    return 0;
}
int Armament(int Frame,bool CrestOnly=false)
{
    FBoneSet Rig;
    if(!Rig.Load(*FString::Printf("m%02d",Frame+1)))return 2;
    if(!Rig.Get("Fairlead")){
        std::printf("M%d unavailable: legacy cassette. Waiting for the nine-tool export.\n",Frame+1);
        return 2;
    }
    std::map<FName,FTree> Mesh;
    std::vector<FDiagnosticPart*> Tools,Targets;
    auto Add=[&](const FName& Key,std::vector<FDiagnosticPart*>& Items){
        if(auto* Part=Rig.Get(Key)){
            Mesh[Key].Read(Part);
            Items.push_back(Part);
        }
    };
    for(const FName Key:{"Fairlead","Winch","Bolt","Breech","Rails","RailB","RailC","Muzzle","Coil0","Coil1","Coil2","Coil3","Coil4","Blade","BladeB","BladeC"})
        Add(Key,Tools);
    for(const FName Key:{"Talon","KnuckleP","CurlP","ThumbP","CapP","ArmP","RotorP","VaneP","Hull","Head","Pelvis",
        "HipP","LegP","FootP","HipS","LegS","FootS","ArmS","ToolS","Press","KnuckleS","ThumbS","CurlS"})
        Add(Key,Targets);
    int Fail=0,Total=0;
    for(int Slot=0;Slot<3;++Slot)for(int Scene=0;Scene<11;++Scene){
        if(CrestOnly&&Slot!=1)continue;
        const bool Gallery=!CrestOnly&&Scene>=8;
        FSounding S;
        if(CrestOnly)TrialLab::Set(S,Frame,0,42.+4.*Scene,Slot);
        else TrialLab::Set(S,Frame,Frame,Scene==3?57.:Scene==2?74.:Scene==7?52.:156.,Slot);
        if(Gallery){
            S.Reset(Scene==10?EWatch::Title:EWatch::Hangar);
            S.Left=S.Requested=Slot;S.Anim=Scene==9;
        }
        std::map<FName,std::array<int,3>> Result;
        auto Finding=[&](const FName& Id,int K){
            auto& Loss=Result[Id];
            if(!Loss[0])Loss[1]=K;
            ++Loss[0];Loss[2]=K;++Fail;
        };
        double Lowest=1.e6;
        FName At="none";
        int Index=0,Steps=0,Motion=0,SeatContact=0;
        const int Limit=Gallery?173:Scene==5?420:302;
        for(int K=0;K<Limit;++K){
            if(Gallery){
                S.Extension=K<=100?K*.01f:1.f;
                S.Clock=K*.054f;
                YardPose::Resting(Rig,S,Scene==10);FArticulation::Left(Rig,S);
            }else{
                FOrder O;
                if(Scene==0)O.Line=K<193;
                if(Scene==1||Scene==2){O.Right=Scene==1?1.f:-1.f;O.Line=K<137;O.Dash=K==12;}
                if(Scene==3){O.Crouch=K<202;O.Line=K>=74&&K<185;}
                if(Scene==4){O.Anchor=K<181;O.Punch=K==25||K==187;}
                if(Scene==5&&(K==24||K==68||K==112))S.Receive(26.f);
                if(Scene==6){if(K==45)O.Want=(Slot+1)%3;if(K==176)O.Want=Slot;}
                if(Scene==7){O.Charge=K<112;O.Forward=K<105?1.f:0.f;}
                if(CrestOnly){O=FOrder{};O.Line=K<117;}
                TrialLab::Beat(S,O);
                FArticulation::Rig(Rig,S);
            }
            S.Engine.Apply(Rig,S);
            ++Total;++Steps;
            const double Floor=Gallery&&Scene!=10?0.:FTideFrame::Floor;
            const auto World=[&](FDiagnosticPart* Part){return Rig.World(Part);};
            for(auto* A:Tools){
                if(!A->Visible)continue;
                const auto Pose=World(A);
                const auto& Source=Mesh[A->Id];
                FEnvelopeProbe Probe{Source,Pose.GetRotation().UnrotateVector(FVector::UpVector)};
                Probe.Descend(0);
                const double Gap=Probe.Low+Pose.GetLocation().Z-Floor;
                if(Gap<Lowest){At=A->Id;Lowest=Gap;Index=K;}
                if(Gap<-.03)Finding(A->Id+"/floor",K);
                ++Motion;
                for(auto* B:Targets){
                    if(!B->Visible)continue;
                    FPair Hit(Source,Mesh[B->Id],Pose,World(B),false);
                    Hit.Test(0,0);
                    if(!Hit.Hits)continue;
                    // The welded support and the cuff never move relative
                    // to each other. Count their fit separately from moving
                    // geometry, in particular the rotating winch flange.
                    if(A->Id=="Fairlead"&&B->Id=="Talon"){++SeatContact;continue;}
                    Finding(A->Id+"/"+B->Id,K);
                }
            }
        }
        if(CrestOnly)printf("range %d ",42+4*Scene);
        printf("M%d slot%d %-9s steps %d tools %d lower %s %.3f@%d",Frame+1,Slot+1,
          CrestOnly?"maul":std::array<const char*,11>{"active","strafeR","strafeL","kneel","guard","fall","swap","clinch","display","breathing","title"}[Scene],
          Steps,Motion,At.c_str(),Lowest,Index);
        if(SeatContact)printf(" fixedSeat %d",SeatContact);
        for(const auto& [N,R]:Result)printf(" %s=%d[%d..%d]",N.c_str(),R[0],R[1],R[2]);
        std::puts("");
        if(!Motion)++Fail;
    }
    std::printf("M%d steps %d crossings %d\n",Frame+1,Total,Fail);
    return Fail?1:0;
}
}
