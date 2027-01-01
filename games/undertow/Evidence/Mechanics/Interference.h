// Offline, triangle-level self-intersection pass over the same UTM3 render parts.
// This is a contact finder, not an inside/outside test. Coincident coplanar faces
// and parts fully engulfed by a closed volume need a separate visual review.
#pragma once
namespace SweepFit {
struct FBox {
    FVector Mid,Half;
    int Begin=0,Count=0,Right=0;
};
struct FFace {
    FVector V[3],Center;
};
struct FTree {
    std::vector<FBox> Tree;
    std::vector<FFace> Faces;
    int Build(int Begin,int Count){
        int Index=int(Tree.size());
        Tree.push_back({});
        FVector Lo(1.e6),Hi(-1.e6);
        for(int i=Begin;i<Begin+Count;i++)for(auto V:Faces[i].V){
            Lo=Lo.ComponentMin(V);Hi=Hi.ComponentMax(V);
        }
        FBox Box;
        Box.Mid=(Lo+Hi)*.5;Box.Half=(Hi-Lo)*.5;
        if(Count<=6){
            Box.Begin=Begin;Box.Count=Count;
        }else{
            auto Half=Box.Half;
            int Axis=Half.X>Half.Y?0:1;if(Half.Z>Half[Axis])Axis=2;
            const int Split=Count/2;
            std::nth_element(Faces.begin()+Begin,Faces.begin()+Begin+Split,Faces.begin()+Begin+Count,
                [&](auto& A,auto& B){return A.Center[Axis]<B.Center[Axis];});
            Build(Begin,Split);
            Box.Right=Build(Begin+Split,Count-Split);
        }
        Tree[Index]=Box;return Index;
    }
    void Read(const FDiagnosticPart* Part){
        if(!Tree.empty())return;
        Faces.resize(Part->Indices.size()/3);
        for(int i=0;i<(int)Faces.size();i++){
            auto& F=Faces[i];
            for(int j=0;j<3;j++)F.V[j]=FVector(Part->Vertices[Part->Indices[3*i+j]]);
            F.Center=(F.V[0]+F.V[1]+F.V[2])/3.;
        }
        Build(0,(int)Faces.size());
    }
};
struct FPair {
    const FTree& A; const FTree& B;
    FQuat Q; FVector Delta,X,Y,Z;
    FVector First;
    int Hits=0;
    double Dist=0.,Leg=0.;
    bool Shoulder=false,Range=false;
    FVector Min=FVector(1.e6),Max=FVector(-1.e6);
    FPair(const FTree& A_,const FTree& B_,FTransform PA,FTransform PB,bool Cap):A(A_),B(B_),Shoulder(Cap){
        Q=(PB.GetRotation().Inverse()*PA.GetRotation()).GetNormalized();
        Delta=PB.InverseTransformPosition(PA.GetLocation());
        auto Ext=[](FVector E){return FVector(std::abs(E.X),std::abs(E.Y),std::abs(E.Z));};
        X=Ext(Q.RotateVector({1,0,0}));Y=Ext(Q.RotateVector({0,1,0}));Z=Ext(Q.RotateVector({0,0,1}));
    }
    void Test(int L,int R){
        if(Hits>=4&&!Range)return;
        const auto& ABox=A.Tree[L]; const auto& BBox=B.Tree[R];
        if(Shoulder){
            const auto C=BBox.Mid,H=BBox.Half;
            const FVector Far(std::abs(C.X)+H.X,std::abs(C.Y)+H.Y,std::abs(C.Z)+H.Z);
            if(Far.SizeSquared()<=64.)return;
        }
        auto Offset=Delta+Q.RotateVector(ABox.Mid)-BBox.Mid;
        auto H=ABox.Half;
        auto D=BBox.Half+X*H.X+Y*H.Y+Z*H.Z;
        if(std::abs(Offset.X)>D.X||std::abs(Offset.Y)>D.Y||std::abs(Offset.Z)>D.Z)return;
        if(!ABox.Count&&(BBox.Count||H.SizeSquared()>BBox.Half.SizeSquared())){
            Test(L+1,R);Test(ABox.Right,R);return;
        }
        if(!BBox.Count){Test(L,R+1);Test(L,BBox.Right);return;}
        for(int i=ABox.Begin;i<ABox.Begin+ABox.Count;i++){
            FVector M[3];
            for(int j=0;j<3;j++)M[j]=Delta+Q.RotateVector(A.Faces[i].V[j]);
            for(int j=BBox.Begin;j<BBox.Begin+BBox.Count;j++){
                const auto* Fixed=B.Faces[j].V;
                for(int k=0;k<6;k++){
                    const FVector* U=k<3?M:Fixed; const FVector* V=k<3?Fixed:M;
                    const auto C=U[k%3],Line=U[(k+1)%3]-C;
                    double Length=1.;
                    if(!Carapace::Intersect(C,Line,V[0],V[1],V[2],Length))continue;
                    const auto Hit=C+Line*Length;
                    // Ignore the native spherical trunnion in the shoulder cap.
                    if(Shoulder&&Hit.SizeSquared()<=64.)continue;
                    if(!Hits)First=Hit;
                    if(Range){
                        FVector Local=Q.UnrotateVector(Hit-Delta);
                        Leg=std::max(Leg,std::sqrt(Local.X*Local.X+Local.Z*Local.Z));
                        Min=Min.ComponentMin(Local);Max=Max.ComponentMax(Local);
                    }else if(Hits>=4)return;
                    Dist=std::max(Dist,Hit.Size());++Hits;break;
                }
            }
        }
    }
};

int Hilt(){
    for(int M=0;M<3;M++){
        FBoneSet Rig;if(!Rig.Load(*FString::Printf("m%02d",M+1)))return 2;
        std::map<FName,FTree> Mesh;
        for(FName A:{"Blade","BladeB","BladeC","Talon","KnuckleP","CurlP","ThumbP","ArmP","ToolP"})Mesh[A].Read(Rig.Get(A));
        FSounding S;TrialLab::Set(S,M,M,214.,1);
        for(int K=0;K<19;K++)TrialLab::Beat(S,{});
        FArticulation::Rig(Rig,S);
        auto* B=Rig.Get("Blade"),*T=Rig.Get("Talon"),*U=Rig.Get("ArmP");
        std::printf("M%d palm origin %s at %.3f %.3f %.3f\n",M+1,T->Parent->Id.c_str(),T->Bind.X,T->Bind.Y,T->Bind.Z);
        for(double Fold:{0.,-10.,-20.,-30.,-40.,-50.,-60.,-75.,-90.}){
            Rig.Pose("Talon",FRotator(0,0,Fold));
            std::printf("  roll %4.0f",Fold);
            for(FName Name:{"Talon","KnuckleP","CurlP","ThumbP"}){
                auto* Part=Rig.Get(Name);
                FPair P(Mesh["Blade"],Mesh[Name],Rig.World(B),Rig.World(Part),false);
                P.Range=true;P.Test(0,0);
                if(P.Hits)std::printf(" %s %d z%+.2f..%+.2f",Name.c_str(),P.Hits,P.Min.Z,P.Max.Z);
            }
            std::puts("");
        }
        for(double Slide:{9.42,9.,8.5,8.,7.5,7.,6.5,6.,5.5,5.,4.5,4.,3.,2.,1.,0.}){
            Rig.Pose("Blade",FRotator::ZeroRotator,FVector(0,0,Slide));
            FPair P(Mesh["Blade"],Mesh["ArmP"],Rig.World(B),Rig.World(U),false);
            P.Range=true;P.Test(0,0);
            if(P.Hits)std::printf("  carrier %.2f  y%+.3f..%+.3f z%+.3f..%+.3f\n",Slide,P.Min.Y,P.Max.Y,P.Min.Z,P.Max.Z);
        }
    }
    return 0;
}
int Clear(bool Explore=false){
    // Record the actual colliding pair and compare small local X corrections.
    // This only moves the diagnostic rig; the simulation is always unmodified.
    int Failures=0;
    for(int Case=0;Case<4;Case++){
        const int Frame=Case<2?1:2;
        const char* Moving=Case==0?"Talon":Case==1?"ThumbS":"ToolS";
        const char* Against=Case==0?"LegP":Case==1?"LegS":"CapS";
        FBoneSet Rig;if(!Rig.Load(*FString::Printf("m%02d",Frame+1)))return 2;
        FTree A,B;A.Read(Rig.Get(Moving));B.Read(Rig.Get(Against));
        FSounding S;TrialLab::Set(S,Frame,Frame,Case==1?50.:214.,0);
        int Count=0;
        for(int k=0;k<(Case==2?357:230);k++){
            FOrder O;
            if(Case==0){O.Right=1.f;O.Dash=k==120;}
            if(Case==1)O.Grab=k==2||k==83;
            if(Case==2&&(k==20||k==60||k==107))S.Receive(26.f);
            if(Case==3&&k==76)S.Receive(121.f);
            TrialLab::Beat(S,O);
            FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
            auto Hit=[&](){
                FPair P(A,B,Rig.World(Rig.Get(Moving)),Rig.World(Rig.Get(Against)),false);
                P.Test(0,0);return P.Hits>0;
            };
            if(!Hit())continue;
            Count++;
            if(Count>1&&Count%(Explore?5:15))continue;
            auto& M=S.Physics.Motion;
            printf("M%d %s/%s k%d fall %.3f throw %.3f dash %.3f recovery %.3f",Frame+1,Moving,Against,k,M.Down,M.ThrowTime,S.Dash,M.Rise);
            for(const char* Link:{Case?"ArmS":"ArmP",Case?"ToolS":"ToolP"}){
                auto *Part=Rig.Get(Link);
                auto X=Part->Relative;
                const auto Axis=X.GetRotation().RotateVector(FVector::DownVector);
                printf(" %s %.1f/%.1f",Link,std::atan2(Axis.X,-Axis.Z)/Rad,std::asin(Axis.Y)/Rad);
                if(Explore)for(double Sign:{1.,-1.}){
                    double Found=0.;
                    for(double D=1.;D<25.;D+=1.){
                        const FQuat Twist(FVector::ForwardVector,Sign*D*Rad);
                        Part->Relative=FTransform((Twist*X.GetRotation()).GetNormalized(),X.GetLocation());
                        if(!Hit()){Found=Sign*D;break;}
                    }
                    printf(" %+g",Found);
                }
                Part->Relative=X;
            }
            puts("");
        }
        printf("M%d %s/%s collisions %d\n",Frame+1,Moving,Against,Count);
        Failures+=Count;
    }
    return Failures?1:0;
}
// Repeat the deck fixture with both forearms against their shoulder
// fairings. These parts do not share a bearing, so no centre is excluded.
int Support(){
    int Failures=0;
    for(int M=0;M<3;M++){
        FBoneSet Rig;if(!Rig.Load(*FString::Printf("m%02d",M+1)))return 2;
        FTree Shell[2],Sleeve[2];
        for(int I=0;I<2;I++){
            Shell[I].Read(Rig.Get(I?"CapS":"CapP"));
            Sleeve[I].Read(Rig.Get(I?"ToolS":"ToolP"));
        }
        for(int Case=0;Case<4;Case++)for(int Side:{-1,1})for(int Tool=0;Tool<3;Tool++){
            FSounding S;TrialLab::Set(S,M,0,252.,Tool);
            int Hits[2]={0},First[2]={-1,-1},Last[2]={-1,-1};
            double Forward=0.,Lateral=0.,Peak=0.,Drop=0.;
            for(int k=0;k<340;k++){
                if((Case==0&&k==48)||(Case==3&&k==181)||((Case==1||Case==2)&&(k==18||k==62||k==106))){
                    S.Physics.LastContact.Surface=0;
                    S.Physics.LastContact.At=S.Pilot+FVector(10.,Side*5.,0.);
                    S.Receive(Case==0||Case==3?121.f:26.f);
                }
                const auto& Body=S.Physics.Machine;
                const auto LastPalm=Body.Elbow[0].InverseTransformPosition(Body.LeftHand.GetLocation());
                FOrder O;O.Dash=Case==2&&k==165;O.Crouch=Case==3&&k<181;
                TrialLab::Beat(S,O);
                const auto Palm=Body.Elbow[0].InverseTransformPosition(Body.LeftHand.GetLocation());
                Peak=std::max(Peak,(Palm-LastPalm).Size()/TrialLab::Tick);
                Drop=std::max(Drop,double(S.Physics.Motion.Down));
                FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
                for(int I=0;I<2;I++){
                    FPair P(Sleeve[I],Shell[I],Rig.World(Rig.Get(I?"ToolS":"ToolP")),Rig.World(Rig.Get(I?"CapS":"CapP")),false);
                    P.Test(0,0);
                    if(!P.Hits)continue;
                    if(!Hits[I]){First[I]=k;Forward=P.First.X;Lateral=P.First.Y;}
                    Last[I]=k;Hits[I]++;
                }
            }
            printf("M%d #%d side %+d tool %d palm %5.1f m/s fall %.3f cap P %d[%d..%d] S %d[%d..%d] contact %.1f/%.1f\n",M+1,Case,Side,Tool,Peak,Drop,Hits[0],First[0],Last[0],Hits[1],First[1],Last[1],Forward,Lateral);
            Failures+=Hits[0]+Hits[1]+(Drop<.8?1:0);
        }
    }
    printf("Support failures %d\n",Failures);
    return Failures?1:0;
}
int Cuff(){
    int Failures=0;
    const FVector Face(.8090169943749475,.5877852522924731,0.);
    for(int M=0;M<3;M++){
        FBoneSet Rig;if(!Rig.Load(*FString::Printf("m%02d",M+1)))return 2;
        std::map<FName,FTree> Mesh;
        for(FName A:{"Blade","BladeB","BladeC","ToolP","Talon","KnuckleP","CurlP","ThumbP"}){
            Mesh[A].Read(Rig.Get(A));
        }
        FSounding S;TrialLab::Set(S,M,M,214.,1);
        for(int K=0;K<19;K++)TrialLab::Beat(S,{});
        FArticulation::Rig(Rig,S);
        auto* T=Rig.Get("Talon");
        const auto Grip=T->Relative;
        const auto Chosen=FCarriage(S).PalmShift;
        double Minimum=-1.;
        bool Matched=false;
        for(int J=0;J<=48;J++){
            const double D=J*.25;
            T->Relative=FTransform(Grip.GetRotation(),T->Bind+Face*D);
            FPair Seat(Mesh["Talon"],Mesh["ToolP"],Rig.World(T),Rig.World(Rig.Get("ToolP")),false);
            Seat.Test(0,0);
            printf("M%d stroke %5.2f mount %d",M+1,D,Seat.Hits>0);
            bool Caught=false;
            for(FName Name:{"Talon","KnuckleP","CurlP","ThumbP"}){
                FPair P(Mesh["Blade"],Mesh[Name],Rig.World(Rig.Get("Blade")),Rig.World(Rig.Get(Name)),false);
                P.Test(0,0);
                if(P.Hits){printf(" %s",Name.c_str());Caught=true;}
            }
            if(!Caught)printf(" clear");
            if(!Caught&&Seat.Hits&&Minimum<0.)Minimum=D;
            if((Face*D-Chosen).Size()<1.e-4){
                printf(" active");Matched=true;
                if(Caught||!Seat.Hits||(Grip.GetLocation()-T->Bind-Chosen).Size()>1.e-4)Failures++;
            }
            puts("");
        }
        if(!Matched||Minimum<0.)Failures++;
        printf("M%d cuff minimum %.2f m, actual %.2f m %s\n",M+1,Minimum,Chosen.Size(),Failures?"FAIL":"PASS");
    }
    return Failures?1:0;
}
int Sword(){
    int Fail=0;
    for(int M=0;M<3;M++){
        FBoneSet Rig;if(!Rig.Load(*FString::Printf("m%02d",M+1)))return 2;
        std::map<FName,FTree> Mesh;
        std::vector<std::pair<FName,FName>> Q;
        for(FName A:{"Blade","BladeB","BladeC"}){
            for(FName B:{"ToolS","ArmP","ArmS","RotorP","CapP","VaneP","Press","ThumbS","KnuckleS","CurlS",
                         "Head","Hull","Pelvis","HipP","HipS","LegP","LegS","FootP","FootS","Talon","KnuckleP","CurlP","ThumbP"}){
                if(Rig.Get(B)){Q.emplace_back(A,B);Mesh[B].Read(Rig.Get(B));}
            }
            Mesh[A].Read(Rig.Get(A));
        }
        for(FName A:{"Talon","KnuckleP","CurlP","ThumbP"}){
            for(FName B:{"ToolS","ArmP","ArmS","RotorP","CapP","VaneP","Press","ThumbS","KnuckleS","CurlS",
                         "Head","Hull","Pelvis","HipP","HipS","LegP","LegS","FootP","FootS"}){
                if(Rig.Get(B))Q.emplace_back(A,B);
            }
        }
        Mesh["ToolP"].Read(Rig.Get("ToolP"));
        for(int Mode=0;Mode<9;Mode++){
            FSounding S;TrialLab::Set(S,M,M,Mode==0?214.:Mode==5?55.:73.,Mode==4?0:1);
            if(Mode>=6){
                S.Reset(Mode==8?EWatch::Title:EWatch::Hangar);
                S.Left=S.Requested=1;S.Anim=Mode==7;
            }
            int Samples=0,Detached=0;
            std::map<FName,std::array<int,3>> Result;
            for(int K=0;K<245;K++){
                FOrder O;
                if(Mode==0||Mode==1||Mode==5)O.Line=K<107;
                if(Mode==2)O.Anchor=K<145;
                if(Mode==3){O.Crouch=K<172;O.Punch=K==40||K==141;}
                if(Mode==4){if(K==7)O.Want=1;if(K==159)O.Want=2;}
                if(Mode==5){O.Right=K<90?1.f:-1.f;O.Dash=K==12;}
                if(Mode>=6){
                    S.Extension=K<=100?K*.01f:1.f;
                    S.Clock=K*.054f;
                    YardPose::Resting(Rig,S,Mode==8);FArticulation::Left(Rig,S);
                }else{TrialLab::Beat(S,O);FArticulation::Rig(Rig,S);}
                S.Engine.Apply(Rig,S);
                if(S.Left!=1||!Rig.Get("Talon")->Visible)continue;
                Samples++;
                auto* T=Rig.Get("Talon");
                if(!T->Relative.GetLocation().Equals(T->Bind+FCarriage(S).PalmShift,1.e-5))++Detached;
                if(Mode<6&&!Rig.World(T).GetLocation().Equals(S.Physics.Machine.LeftHand.GetLocation(),1.e-4))++Detached;
                if(K==0||Mode==4||(Mode==6&&K<=100)){
                    FPair Seat(Mesh["Talon"],Mesh["ToolP"],Rig.World(T),Rig.World(Rig.Get("ToolP")),false);
                    Seat.Test(0,0);
                    if(!Seat.Hits)++Detached;
                }
                for(const auto& [A,B]:Q){
                    auto *L=Rig.Get(A),*R=Rig.Get(B);if(!L->Visible||!R->Visible)continue;
                    FPair P(Mesh[A],Mesh[B],Rig.World(L),Rig.World(R),false);P.Test(0,0);
                    if(!P.Hits)continue;
                    auto& Hit=Result[A+"/"+B];
                    if(!Hit[0])Hit[1]=K;Hit[0]++;Hit[2]=K;
                    ++Fail;
                }
            }
            printf("M%d %-10s samples %3d detached %d",M+1,std::array<const char*,9>{"draw","strike","block","crouch","switch","rush","still","exhibit","cover"}[Mode],Samples,Detached);
            Fail+=Detached;
            for(const auto& [N,H]:Result)printf(" %s=%d[%d..%d]",N.c_str(),H[0],H[1],H[2]);
            puts("");
            if(!Samples)Fail++;
        }
    }
    printf("free blade checks failures %d\n",Fail);
    return Fail?1:0;
}
int HammerReach(){
    FBoneSet Rig;if(!Rig.Load("m02"))return 2;
    std::map<FName,FTree> Skin;
    for(FName Key:{"CapP","RotorP","Talon","ThumbP","Hull","Head"})Skin[Key].Read(Rig.Get(Key));
    int Clashes=0;
    for(int Mode:{0,1,2,3,4}){
        FSounding S;TrialLab::Set(S,1,1,Mode==0?214.:Mode==2?73.:55.,1);
        std::map<int,int> Costs;
        for(int K=0;K<229;K++){
            FOrder O;O.Line=K<107;
            if(Mode==1||Mode==3){O.Right=(K<90?1.f:-1.f)*(Mode==1?1.f:-1.f);O.Dash=K==12;}
            if(Mode==4)O.Crouch=K<160;
            TrialLab::Beat(S,O);
            if(K<64||K%3)continue;
            FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
            const auto& M=S.Physics.Machine;
            const FTransform P=Rig.World(Rig.Get("Talon"));
            const auto Local=M.Chest.InverseTransformPosition(P.GetLocation());
            const auto Pivot=M.Elbow[0].GetLocation();
            const auto Trunnion=M.Chest.InverseTransformPosition(Pivot);
            // Evaluate yaw, axial clocking and pitch about the true elbow.
            int Bin=0;
            for(int D:{0,-9,-18,-27,9,18,27}){
                for(int Direction=0;Direction<3;Direction++){
                    if(!D&&Direction)continue;
                    ++Bin;
                    const auto R=Direction==0?FRotator(0,D,0).Quaternion():
                        M.Elbow[0].GetRotation()*FRotator(Direction==1?D:0,Direction==2?D:0,0).Quaternion()*M.Elbow[0].GetRotation().Inverse();
                    bool Found=false;
                    for(FName Moving:{"Talon","ThumbP"}){
                        const auto Part=Rig.World(Rig.Get(Moving));
                        const FTransform Tool(R*Part.GetRotation(),Pivot+R.RotateVector(Part.GetLocation()-Pivot));
                        for(FName B:{"CapP","Hull","Head","RotorP"}){
                            FPair Pair(Skin[Moving],Skin[B],Tool,Rig.World(Rig.Get(B)),false);
                            Pair.Test(0,0);if(!Pair.Hits)continue;
                            if(!D){
                                ++Clashes;
                                std::printf("#%d %d %-6s/%-6s phase%.2f wrist %.2f/%.2f/%.2f elbow %.2f/%.2f/%.2f contact %.2f/%.2f/%.2f\n",Mode,K,Moving.c_str(),B.c_str(),M.SlicePhase,Local.X,Local.Y,Local.Z,Trunnion.X,Trunnion.Y,Trunnion.Z,Pair.First.X,Pair.First.Y,Pair.First.Z);
                            }
                            Found=true;break;
                        }
                        if(Found)break;
                    }
                    Costs[Bin]+=Found?1:0;
                }
            }
        }
        printf("mode %d counts actual / -9 -18 -27 +9 +18 +27 each (yaw, pitch, roll)",Mode);
        for(auto [Bin,Count]:Costs)printf("%c%d",Bin%3==2?'|':' ',Count);
        std::puts("");
    }
    return Clashes?1:0;
}
int Rotor(){
    int Failures=0;
    FBoneSet Rig;
    if(!Rig.Load("m02"))return 2;
    FTree Arm,Cap,Wheel;
    Arm.Read(Rig.Get("ArmP"));Cap.Read(Rig.Get("CapP"));Wheel.Read(Rig.Get("RotorP"));
    FSounding S;TrialLab::Set(S,1,1,214.,1);
    for(int k=0;k<=150;k++){
        FOrder O;O.Line=k<107;
        TrialLab::Beat(S,O);
        if(k<36||k%6)continue;
        FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
        const auto Axis=Rig.Get("ArmP")->Relative.TransformVectorNoScale(FVector::DownVector);
        const double Carry=std::atan2(Axis.X,-Axis.Z)/Rad;
        const double Roll=std::asin(Axis.Y)/Rad;
        const double Native=FDuctDrive::ShoulderLift(float(Carry));
        std::printf("frame %03d pitch %5.1f roll %5.1f hood %4.1f",k,Carry,Roll,Native);
        for(int Delta:{0,4,8,12,16,20}){
            Rig.Pose("CapP",FRotator(Native+Delta,0,0));
            FPair P(Arm,Wheel,Rig.World(Rig.Get("ArmP")),Rig.World(Rig.Get("RotorP")),false);
            FPair C(Arm,Cap,Rig.World(Rig.Get("ArmP")),Rig.World(Rig.Get("CapP")),true);
            P.Test(0,0);C.Test(0,0);
            if(Delta==0&&(P.Hits||C.Hits))++Failures;
            std::printf("  +%d %d/%d",Delta,P.Hits>0,C.Hits>0);
        }
        std::puts("");
    }
    return Failures?1:0;
}

int Run(int OnlyFrame=-1,bool Quick=false,bool ExcludePivot=false,bool Lower=false){
    const auto File=Lower?"Evidence/Mechanics/Portable/lower.csv":ExcludePivot?"Evidence/Mechanics/Portable/free-links.csv":OnlyFrame<0?"Evidence/Mechanics/Portable/interference.csv":
        FString::Printf("Evidence/Mechanics/Portable/interference%d.csv",OnlyFrame+1);
    int Failures=0;
    std::ofstream Out(File);
    if(!Out)return 2;
    Out<<"frame,action,tick,moving,other,edgePairsCapped,reach,x,y,z\n";
    for(int Frame=0;Frame<3;Frame++){
        if(OnlyFrame>=0&&Frame!=OnlyFrame)continue;
        FBoneSet Rig;
        if(!Rig.Load(*FString::Printf("m%02d",Frame+1)))return 2;
        std::map<FName,FTree> Mesh;
        std::vector<std::pair<FName,FName>> Query;
        auto Add=[&](FName A,FName B){if(Rig.Get(A)&&Rig.Get(B))Query.emplace_back(A,B);};
        for(const FName I:{"P","S"}){
            for(FName A:{"Arm","Tool"}){
                Add(A+I,"Cap"+I);Add(A+I,"Rotor"+I);Add(A+I,"Vane"+I);
            }
            for(FName A:{FName("Tool")+I,I=="P"?FName("Talon"):FName("Press"),FName("Curl")+I,FName("Thumb")+I}){
                for(FName B:std::array<FName,5>{"Hull","Head","Pelvis","Hip"+I,"Leg"+I})Add(A,B);
                if(I=="P")for(FName B:{"ToolS","Press","CurlS"})Add(A,B);
            }
        }
        for(FName A:{"Blade","BladeB","BladeC","Breech","Rails","Muzzle"}){
            for(FName B:{"Head","Hull","HipP","LegP","HipS","LegS","ToolS","Press","CurlS"})Add(A,B);
        }
        for(auto& [A,B]:Query){Mesh[A].Read(Rig.Get(A));Mesh[B].Read(Rig.Get(B));}
        const char* Label[]={"rest","stride","low","slip","brace","combo","power","slice","rail","clinch","knock","loss","holdblade","holdcannon","line","cross"};
        int Counts=0,Steps=0;
        for(int Scene=0;Scene<16;Scene++){
            FSounding S;
            const int Tool=Scene==8||Scene==13?2:Scene==7||Scene==12?1:0;
            TrialLab::Set(S,Frame,Frame,Scene==9?50.:Scene==14?147.:214.,Tool);
            const int Limit=Scene==0?1:Scene==5?380:Scene==10?357:230;
            std::map<FName,int> Hits;
            if(Lower&&Scene!=9&&Scene!=10)continue;
            if(Quick&&(Scene==1||Scene==2||Scene==6||Scene==10||Scene==12||Scene==13||Scene==14||Scene==15))continue;
            for(int k=0;k<Limit;k++){
                FOrder O;
                if(Scene==1||Scene==15){O.Forward=Scene==1?1.f:0.f;O.Right=Scene==15?(k<113?1.f:-1.f):0.f;}
                if(Scene==2)O.Crouch=true;
                if(Scene==3){O.Right=1.f;O.Dash=k==120;}
                if(Scene==4||Scene==12||Scene==13)O.Anchor=k<170;
                if(Scene==5)O.Punch=k==12||k==108||k==216;
                if(Scene==6)O.Charge=k<103;
                if(Scene==7||Scene==8||Scene==14)O.Line=k<107;
                if(Scene==9)O.Grab=k==2||k==83;
                if(Scene==10&&(k==20||k==60||k==107))S.Receive(26.f);
                if(Scene==11&&k==76)S.Receive(121.f);
                TrialLab::Beat(S,O);
                if((!Lower&&k%15)||(Quick&&(k<45||k>180)))continue;
                FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);++Steps;
                for(auto& [A,B]:Query){
                    if(Lower&&B.rfind("Hip",0)&&B.rfind("Leg",0)&&B!="Pelvis")continue;
                    if((ExcludePivot||(Quick&&Frame!=1))&&A.rfind("Arm",0)==0&&B.rfind("Cap",0)==0)continue;
                    const auto L=Rig.Get(A),R=Rig.Get(B);
                    if(!L->Visible||!R->Visible)continue;
                    FPair P(Mesh[A],Mesh[B],Rig.World(L),Rig.World(R),A.rfind("Arm",0)==0&&B.rfind("Cap",0)==0);
                    P.Test(0,0);
                    if(P.Hits){
                        Out<<Frame+1<<","<<Label[Scene]<<","<<k<<","<<A<<","<<B<<","<<P.Hits<<","<<P.Dist<<","<<P.First.X<<","<<P.First.Y<<","<<P.First.Z<<"\n";
                        Hits[A+"/"+B]++;++Counts;
                    }
                }
            }
            std::printf("M%d %-10s",Frame+1,Label[Scene]);
            for(const auto& [key,t]:Hits)std::printf(" %s:%d",key.c_str(),t);
            std::puts("");
        }
        std::printf("M%d poses %d contacts %d\n",Frame+1,Steps,Counts);
        if(!Steps||(ExcludePivot&&Counts))++Failures;
    }
    return Failures?1:0;
}
}
