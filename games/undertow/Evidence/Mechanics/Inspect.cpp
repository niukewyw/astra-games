// Standalone experiment runner. Engine entry points are not loaded.
#include <chrono>
namespace TrialLab{
constexpr float Tick=1.f/120.f;
static int Num=3;
void Set(FSounding& S,int Frame,int Beast,double Distance,int Tool,ELeviathan Attack=ELeviathan::Recover,float Span=12.f){
    S.FrameId=Frame;S.BeastId=Beast;S.Reset(EWatch::Battle);
    S.Pilot={0.,0.,0.};
    S.Foe={Distance,0.,0.};S.Left=S.Requested=Tool;
    S.Attack(Attack,Span);S.Physics.Initialize(S);
}
void Beat(FSounding& S,FOrder O={}){
    S.Cues.Reset();S.Update(Tick,O);
}
int HammerBay(){
    for(int Range:{94}){
        FSounding S;S.Region=1;
        Set(S,1,0,116.,1);
        auto& P=S.Physics;
        S.Pilot={-253.,double(Range),0.};S.Heading=90.f;S.Foe={-253.,210.,0.};S.FoeYaw=-90.f;
        P=FDynamics{};P.Initialize(S);
        for(int I=0;I<290;++I){
            FOrder O;O.Line=I<117;
            Beat(S,O);
            const auto& N=P.Machine;
            if(P.BladeBlocked)S.Cut=false;
            if(I<70||(I%5&&S.Cues.empty()))continue;
            const auto Root=N.Elbow[0].GetLocation(),Head=N.HammerFace;
            FBlow Shaft,Back,Eye,Grip;
            P.Structures(S,Root,N.CutTip,1.2,Shaft);
            P.Structures(S,S.Pilot+FVector(0,0,10),Head,.2,Back);
            P.Structures(S,N.Head.GetLocation(),Head,.2,Eye);
            P.Structures(S,N.Shoulder[0].GetLocation(),Root,4.9,Grip);
            std::printf("%3d e=%.2f s=%.3f rig %.1f/%.1f/%.1f foe %.1f/%.1f elbow %.1f/%.1f/%.1f face %.1f/%.1f/%.1f shaft %.2f back %.2f eye %.2f grip %.2f hp%d gate%d\n",
                    I,S.Extension,S.Sweep,S.Pilot.X,S.Pilot.Y,S.Heading,S.Foe.X,S.Foe.Y,Root.X,Root.Y,Root.Z,Head.X,Head.Y,Head.Z,Shaft.When,Back.When,Eye.When,Grip.When,P.SwordHits,P.WallHits);
        }
    }
    return 0;
}
int Cleave(){
    for(int Frame=0;Frame<3;++Frame)for(int Beast=-1;Beast<Num;++Beast){
        for(int Range:{46,52,58,62,66,70,74,78,82,86,92,102,116,190}){
            const bool Gate=Beast<0;
            if(Gate&&Range!=116)continue;
            FSounding S;S.Region=Gate?Frame:0;
            Set(S,Frame,Gate?0:Beast,Range,1);
            auto& P=S.Physics;
            if(Gate){
                S.Pilot={-253.,94.,0.};S.Heading=90.f;S.Foe={-253.,210.,0.};S.FoeYaw=-90.f;
                P=FDynamics{};P.Initialize(S);
            }
            std::printf("M%dK%d %3d",Frame+1,Beast+1,Range);
            int Mask=0,Count=0,Wall=0;
            double Low=300.,High=-999.,Floor=300.,Vy0=0.,Vy1=0.,Vz=0.,Peak=0.,Rise=0.,DStart=-1.;
            for(int I=0;I<376;++I){
                FOrder O;O.Line=I<117;
                const auto R=P.Machine;const double HT=S.Boss;
                Beat(S,O);
                const auto& N=P.Machine;
                if(Gate&&P.BladeBlocked)S.Cut=false;
                const auto Spot=[](const FMachine& X,int F){return F==1?X.HammerFace:X.CutTip;};
                const auto Old=Spot(R,Frame),At=Spot(N,Frame);
                if(S.Extension>.994&&Frame){
                    const auto Local=FTideMelee::Lowest(Frame,N.Elbow[0].GetRotation(),FCarriage(S));
                    Floor=std::min(Floor,N.Elbow[0].TransformPosition(Local).Z-S.Frame().Floor);
                }
                if(N.SlicePass&&!P.BladeBlocked){
                    High=std::max(High,At.Z);Low=std::min(Low,At.Z);
                    const auto Vel=(At-Old)/Tick;
                    Vz=std::min(Vz,Vel.Z);
                    if(N.SlicePass==1)Vy0=std::max(Vy0,Vel.Y);
                    if(N.SlicePass==2)Vy1=std::min(Vy1,Vel.Y);
                    Peak=std::max(Peak,N.Elbow[0].GetRotation().AngularDistance(R.Elbow[0].GetRotation())/Tick);
                }
                for(const auto& E:S.Cues)if(E.Kind==EBeat::Crash){
                    if(E.Surface>=0){
                        Mask|=1<<N.SlicePass;++Count;
                        if(DStart<0.)DStart=S.Clock;else Rise=S.Clock-DStart;
                    }else Wall++;
                    std::printf(" [%d p%d t%.2f s%d %.1f@%.1f/%.1f/%.1f v%.2f/%.2f/%.2f]",I,N.SlicePass,N.SlicePhase,E.Surface,HT-S.Boss,E.At.X,E.At.Y,E.At.Z,E.Direction.X,E.Direction.Y,E.Direction.Z);
                }
            }
            std::printf(" h%d/%d c%d m%d w%d s%d f%.3f e%.1f hp%.2f z%.1f y%.1f/%.1f v%.1f omega%.2f dt%.3f\n",
                S.Hits,P.SwordHits,Count,Mask,Wall,S.Slashes,Floor,S.Extension,S.BossMax-S.Boss,High-Low,Vy0,Vy1,Vz,Peak,Rise);
        }
    }
    return 0;
}
int Calibrate(){
    for(int i=0;i<3;++i)for(int j=0;j<Num;++j){
        for(int Mode:{0,1,2,3,4}){
            std::printf("M%02d K%02d %-6s",i+1,j+1,Mode==0?"grip":Mode==1?"punch":Mode==2?"blade":Mode==3?"rail":"bolt");
            for(int Distance:{42,46,50,54,57,60,64,68,75,90,125,154,180}){
                if(Mode<3&&Distance>90)continue;
                FSounding Run;Set(Run,i,j,Distance,Mode==2?1:Mode==3?2:0);
                auto& P=Run.Physics;auto& M=P.Motion;
                int Peak=0,Lock=-1;double Cos=-2,Separation=0;
                for(int k=0;k<250;k++){
                    FOrder O;
                    O.Grab=Mode==0&&(k==2||k==83);
                    O.Charge=Mode==1&&k<107;
                    O.Line=(Mode==2||Mode==3)?k<101:Mode==4&&k<174;
                    Beat(Run,O);
                    if(Mode==0&&M.HeldPart>=0&&!M.ThrowTime){
                        Peak++;Lock=M.HeldPart;
                        Separation=std::max(Separation,(P.Animal.Point(Lock,M.Grip)-P.Machine.Palm).Size());
                    }else if(Mode==4&&Run.Linked&&P.Line.Link>=0){
                        Peak++;Lock=P.Line.Link;
                    }
                    for(auto& E:Run.Cues)if(E.Kind==EBeat::Discharge||E.Kind==EBeat::Launch)Cos=P.Machine.AimCosine;
                }
                if(Mode==0)std::printf(" %02d:%d/%d(%.1f)",Distance,M.Grabs,M.Throws,Separation);
                else if(Mode==4)std::printf(" %02d:%d@%.3f",Distance,Peak,Cos);
                else if(Mode==3)std::printf(" %02d:%d@%.3f",Distance,Run.Hits,Cos);
                else std::printf(" %02d:%d",Distance,Run.Hits);
            }
            std::puts("");
        }
    }
    return 0;
}
int Pressure(){
    for(int i=0;i<3;i++)for(int j=0;j<Num;j++)for(auto Att:{ELeviathan::Bite,ELeviathan::Rake,ELeviathan::Breach,ELeviathan::Ring}){
        std::printf("M%d K%d %-6s",i+1,j+1,Att==ELeviathan::Bite?"bite":Att==ELeviathan::Rake?"rake":Att==ELeviathan::Breach?"breach":"ring");
        for(int Range:{42,48,54,60,66,72,78,84,93}){
            FSounding Run;Set(Run,i,j,Range,0,Att,Att==ELeviathan::Breach?3.13f:Att==ELeviathan::Rake?1.84f:1.57f);
            double First=0;
            if(Att==ELeviathan::Breach)Run.Physics.Depth=-39.;
            while(Run.Move==Att&&Run.Elapsed<5){
                Beat(Run);
                if(Run.Hurt>0&&!First)First=Run.Elapsed;
            }
            std::printf(" %d:%d@%.2f",Range,int(100-Run.Health),First);
        }
        std::puts("");
    }
    return 0;
}
int Walk(){
    for(int i=0;i<3;i++)for(int kind=0;kind<5;kind++){
        FSounding Run;Set(Run,i,0,280,1);Run.Locked=false;
        auto& P=Run.Physics;
        double Ankle=0,Slip=0,PeakKnee=80,WorstYaw=0,StepLength=0,SupportWidth=100;
        double Low=90,Sole=0,FootError=0,Shoulder=0,Speed=0;
        int Support=0;
        const auto& Spec=Run.Frame();
        for(int k=0;k<780;k++){
            FOrder O;
            if(kind==0)O.Forward=1;
            if(kind==1)O.Right=k<180?1:k<380?-1:0;
            if(kind==2){O.Crouch=k<430;O.Forward=k>330&&k<620;}
            if(kind==3){O.LookX=k>180&&k<309?-2.64f:2.64f;O.Forward=k<390?1:0;}
            if(kind==4){O.Dash=k==40||k==420;O.Forward=k<240?1.f:0.f;}
            auto Old=P;Beat(Run,O);
            auto& R=P.Machine;
            for(int h=0;h<2;h++){
                const FVector An=R.Ankle[h].GetLocation();
                if(P.Feet[h].Down()&&Old.Feet[h].Down()){
                    Slip=std::max(Slip,(An-Old.Machine.Ankle[h].GetLocation()).Size2D());
                    Ankle=std::max(Ankle,std::abs(An.Z-Spec.FootZ()));
                    Support++;
                }
                Shoulder=std::max(Shoulder,R.Shoulder[h].GetRotation().AngularDistance(Old.Machine.Shoulder[h].GetRotation())/Tick);
                FootError=std::max(FootError,(An-P.Feet[h].At).Size());
                WorstYaw=std::max(WorstYaw,std::abs(double(FMath::FindDeltaAngleDegrees(P.Feet[h].Yaw,P.Motion.HipYaw))));
                PeakKnee=std::min(PeakKnee,R.Tibia[h].GetLocation().Z-FTideFrame::Floor);
            }
            SupportWidth=std::min(SupportWidth,(R.Ankle[1].GetLocation()-R.Ankle[0].GetLocation()).Size2D());
            StepLength=std::max(StepLength,(R.Ankle[1].GetLocation()-R.Ankle[0].GetLocation()).Size2D());
            Speed=std::max(Speed,Run.PilotV.Size2D());
            Low=std::min(Low,R.Spine.GetLocation().Z-FTideFrame::Floor);
            Sole=std::max(Sole,FTideFrame::Floor-R.CutTip.Z);
        }
        std::printf("M%d %s speed %.1f foot %.4f slip %.4f locked %d step %d knee %.2f hip %.2f stance %.1f..%.1f toe %.1f yaw %.1f buried %.1f shoulder %.1f\n",
            i+1,kind==0?"walk":kind==1?"side":kind==2?"knee":kind==3?"turn":"dash",Speed,Ankle,Slip,Support,Run.StepIndex,PeakKnee,Low,SupportWidth,StepLength,FootError,WorstYaw,Sole,Shoulder);
    }
    return 0;
}
int Dodge(){
    for(int j=0;j<Num;j++)for(int pat=0;pat<2;pat++)for(auto Att:{ELeviathan::Bite,ELeviathan::Rake}){
        const auto& Spec=FAbyssProfile::For(j);
        for(int Dist:{52,60}){
            std::printf("K%d %s p%d d%d",j+1,Att==ELeviathan::Bite?"bite":"rake",pat,Dist);
            for(int Kind:{0,-1,1,-2,2,3,4,5,6}){
                FSounding S;Set(S,0,j,Dist,0,Att,Att==ELeviathan::Bite?Spec.Windup:Spec.Swipe);
                S.Pattern=pat;
                double Before=0,First=-1;bool Evaded=false;FString Part="clear";
                while(S.Move==Att&&S.Elapsed<4){
                    FOrder O;
                    const double T=S.MoveRatio();
                    if(Kind&&Kind<=3&&!Evaded&&T>=(std::abs(Kind)==2?.67:.53)){
                        O.Dash=true;
                        if(Kind==3)O.Forward=-1;
                        else O.Right=Kind>0.f?1.f:-1.f;
                        Evaded=true;
                    }
                    if(Kind==4)O.Anchor=T>.73;
                    if(Kind==5)O.Anchor=T>.26;
                    if(Kind==6)O.Crouch=T>.10;
                    Beat(S,O);
                    if(S.ImpactDone&&First<0){
                        First=S.Elapsed;
                        auto& P=S.Physics;
                        if(P.LastContact.Hit())Part=FString(P.Animal.Id[P.LastContact.Surface]);
                    }
                }
                if(!Kind)std::printf(" %s%.2f",*Part,First);
                else std::printf(" %d:%s",Kind,S.Parries?"parry":S.Health>=100?"ok":S.Health>95?"guard":*Part);
            }
            std::puts("");
        }
    }
    return 0;
}
int Plant(){
    for(int j=0;j<Num;j++)for(int Test:{0,1,2,3}){
        FSounding S;Set(S,0,j,150,0,ELeviathan::Recover,10.f);
        auto& P=S.Physics;auto& A=P.Animal;
        double Error=0,PeakAngular=0,PeakToe=0,Surface=0,PeakBelow=0;int Worst=0,Feet=0,Locks=0,Ground=0;
        for(int k=0;k<400;k++){
            const auto Old=A;
            S.FoeV=Test==1?FVector(-15,0,0):Test==2?FVector(-21,0,0):FVector::ZeroVector;
            if(Test==3)S.FoeYaw+=.52f;
            S.Foe+=S.FoeV*Tick;S.Clock+=Tick;
            A.FollowPose(S,Tick);
            int foot=0;
            if(k<30)continue;
            for(int n=1;n<A.Num;n++){
                const auto i=A.Link[n].GetRotation().AngularDistance(Old.Link[n].GetRotation())/Tick;
                if(i>PeakAngular){PeakAngular=i;Worst=n;}
                const auto par=A.Bind->Parent[n];
                Error=std::max(Error,(A.Link[par].TransformPosition(A.Bind->Local[n])-A.Link[n].GetLocation()).Size());
                const auto role=A.Bind->Role[n];
                const bool bearing=j==2?role==EAbyssPart::Toe:role==EAbyssPart::Paw||role==EAbyssPart::Heel;
                if(!bearing||j==1)continue;
                const auto toe=A.Landmark[n];
                PeakBelow=std::max(PeakBelow,FTideFrame::Floor-toe.Z);
                if(A.Feet[foot].Bearing&&Old.Feet[foot].Bearing){
                    PeakToe=std::max(PeakToe,(toe-Old.Landmark[n]).Size2D()/Tick);
                    Surface=std::max(Surface,std::abs(FTideFrame::Floor-toe.Z));
                    if(std::abs(FTideFrame::Floor-toe.Z)<.14)Ground++;
                    Locks++;
                }
                foot++;
            }
            Feet=foot;
        }
        std::printf("K%d gait%d feet%d pins %.6f peak %.2f rad/s %s tip %.1fm/s floor %.2fm buried %.2fm real %d/%d\n",j+1,Test,Feet,Error,PeakAngular,A.Id[Worst].c_str(),PeakToe,Surface,PeakBelow,Ground,Locks);
    }
    return 0;
}
int Low(){
    for(int i=0;i<3;i++)for(int Which:{0,1,2,3}){
        FSounding S;Set(S,i,0,218,Which%3);
        auto& P=S.Physics;auto& M=P.Motion;auto& R=P.Machine;
        double Down=0,Rise=0,Hip=90,Chest=90,Head=90,Knee=90,Hand=90,Edge=90,MaxSpeed=0,Step=0,Rest=0;int frame=-1;
        for(int k=0;k<540;k++){
            if(k==18||k==62||k==106)S.Receive(Which==3?41.f:26.f,false);
            FOrder O;
            O.Dash=Which==1&&k==165;
            O.Anchor=Which==2&&k>148;
            auto Old=R;Beat(S,O);
            Down=std::max(Down,double(M.Down));Rise=std::max(Rise,double(M.Rise));
            if(Down>.8&&!M.Recovering()&&Rest==0)Rest=S.Clock;
            Hip=std::min(Hip,R.Spine.GetLocation().Z-FTideFrame::Floor);
            Chest=std::min(Chest,R.Chest.GetLocation().Z-FTideFrame::Floor);
            Head=std::min(Head,R.Head.GetLocation().Z-FTideFrame::Floor);
            for(int h=0;h<2;h++){
                Knee=std::min(Knee,R.Tibia[h].GetLocation().Z-FTideFrame::Floor);
                Step=std::max(Step,(R.Ankle[h].GetLocation()-Old.Ankle[h].GetLocation()).Size()/Tick);
                MaxSpeed=std::max(MaxSpeed,R.Elbow[h].GetRotation().AngularDistance(Old.Elbow[h].GetRotation())/Tick);
            }
            Hand=std::min(Hand,std::min(R.Knuckles.Z,R.Palm.Z)-FTideFrame::Floor);
            const auto E=(S.Left==2?R.Muzzle:S.Left==1?R.CutTip:R.Socket).Z-FTideFrame::Floor;
            if(E<Edge){Edge=E;frame=k;}
        }
        std::printf("M%d %s hp %.1f fall %d %.2f rise %.2f at %.2f low hip/abd/head/knee/hand %.1f/%.1f/%.1f/%.1f/%.1f edge%.1f step%.1f arm %.1f frame%d\n",i+1,Which==0?"rest":Which==1?"dash":Which==2?"brace":"death",S.Health,M.Falls,Down,Rise,Rest,Hip,Chest,Head,Knee,Hand,Edge,Step,MaxSpeed,frame);
    }
    return 0;
}
int Evasion(){
    for(int j=0;j<Num;j++)for(auto a:{ELeviathan::Bite,ELeviathan::Rake}){
        const auto& B=FAbyssProfile::For(j);
        for(int Start:{40,48,53,58,64}){
            std::printf("K%d %s t%.2f",j+1,a==ELeviathan::Bite?"bite":"rake",Start*.01);
            for(int Dir:{-1,1}){
                FSounding S;Set(S,0,j,57,0,a,a==ELeviathan::Bite?B.Windup:B.Swipe);
                FOrder O;bool Go=false;
                while(S.Move==a&&!S.ImpactDone&&S.Elapsed<4){
                    O=FOrder();
                    if(!Go&&S.MoveRatio()>=Start*.01){O.Dash=Go=true;O.Right=float(Dir);}
                    Beat(S,O);
                }
                auto Hit=S.Physics.LastContact;auto P=Hit.Local;
                std::printf(" %d:%.1f %s %.1f,%.1f,%.1f",Dir,S.Pilot.Y,Hit.Hit()?S.Physics.Animal.Id[Hit.Surface].c_str():"ok",P.X,P.Y,P.Z);
            }
            std::puts("");
        }
    }
    return 0;
}
int Skate(){
    for(int Frame=0;Frame<3;Frame++){
        FSounding S;Set(S,Frame,0,257,1);S.Locked=false;
        auto& P=S.Physics;
        for(int I=0;I<815;I++){
            FOrder O;O.Crouch=I<230;O.Right=I<258?0.f:I<420?1.f:I<570?-1.f:0.f;
            O.Dash=I==320;O.LookX=I>=594&&I<778?2.1f:0.f;
            auto Prev=P;Beat(S,O);
            for(int J=0;J<2;J++){
                const auto& A=Prev.Feet[J];const auto& B=P.Feet[J];const auto& Alt=P.Feet[1-J];
                const double Error=(P.Machine.Ankle[J].GetLocation()-Prev.Machine.Ankle[J].GetLocation()).Size();
                if(A.Down()&&B.Down()&&Error>.03)std::printf("%03d M%d %d slip %.3f drift %.3f side %.2f other %.2f/%.2f lock %.2f from %.2f to %.2f diff %.2f yaw %.1f v %.1f\n",
                    I,Frame+1,J,Error,(A.Lock-B.Lock).Size(),B.At.Y-S.Pilot.Y,Alt.Clock,Alt.Duration,Alt.At.Y-S.Pilot.Y,Alt.From.Y-S.Pilot.Y,Alt.Goal.Y-S.Pilot.Y,
                    (B.At-Alt.At).Size2D(),P.Motion.HipYaw,S.PilotV.Size2D());
            }
        }
    }
    return 0;
}
int Bounds(){
    int Failures=0;
    for(int i=0;i<3;i++){
        FBoneSet Rig;
        if(!Rig.Load(*FString::Printf("m%02d",i+1)))return 2;
        for(int kind=0;kind<9;kind++){
            FSounding S;Set(S,i,i,kind==6?50.:216.,kind==4?2:kind==1||kind==2||kind==3||kind==7?1:0);
            std::map<std::string,std::pair<double,int>> worst;
            double Grip=0.;
            const char* Label[]={"walk","low","death","fall","gun","guard","grip","slice","punch"};
            const int Span[]={305,325,241,422,200,214,202,257,332};
            for(int k=0;k<Span[kind];k++){
                FOrder O;
                if(kind==0){O.Forward=1;O.Right=k>142?.71f:0.f;O.Dash=k==187;}
                if(kind==1)O.Crouch=k<232;
                if(kind==2&&k==48)S.Receive(121.f);
                if(kind==3&&(k==18||k==62||k==106))S.Receive(26.f);
                if(kind==4||kind==7)O.Line=k<107;
                if(kind==5)O.Anchor=k<165;
                if(kind==6)O.Grab=k==2||k==83;
                if(kind==8)O.Charge=k<105||(k>=209&&k<290);
                Beat(S,O);if(k%6)continue;
                FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
                for(const auto* Part:Rig.Order){
                    if(!Part->Visible)continue;
                    const auto X=Rig.World(Rig.Get(Part->Id));
                    if(X.GetLocation().Z>26.&&Part->Id!="BladeC")continue;
                    const FVector Up=X.GetRotation().UnrotateVector(FVector::UpVector);
                    double Z=0.;
                    for(auto v:Part->Vertices)Z=std::min(Z,v.X*Up.X+v.Y*Up.Y+v.Z*Up.Z);
                    Z+=X.GetLocation().Z-FTideFrame::Floor;
                    if(Z<-.03&&Z<worst[Part->Id].first)worst[Part->Id]=std::make_pair(Z,k);
                }
                auto& P=S.Physics;const auto& M=P.Motion;
                if(M.HeldPart>=0){
                    const double Gap=(P.Machine.LeftHand.TransformPosition(M.HandContact)-P.Animal.Point(M.HeldPart,M.Grip)).Size();
                    Grip=std::max(Grip,Gap);
                }
            }
            if(!worst.empty())++Failures;
            std::printf("M%d %-6s",i+1,Label[kind]);
            for(const auto& [part,z]:worst)std::printf(" %s %.2f@%d",part.c_str(),z.first,z.second);
            if(kind==6)std::printf(" grip drift %.2f",Grip);
            std::puts("");
        }
    }
    return Failures?1:0;
}
int Piers(){
    for(int i:{0,1,2}){
        for(int side:{-1,1}){
            for(int x:{-253,-193,0,285}){
                std::printf("R%d S%+d x%4d ",i,side,x);
                for(double z:{5.,10.,13.,18.,24.,30.,40.,52.,60.,68.,81.,97.}){
                    FBlow H;
                    bool ok=Carapace::SweepHarbour(i,{double(x),side*110.,z},{double(x),side*275.,z},0.,H);
                    if(ok)std::printf("%.0f%s%.1f ",z,H.Surface==ContactSurface::Shore?"s":"g",H.At.Y);
                    else std::printf("%.0f- ",z);
                }
                std::puts("");
            }
        }
        FSounding S;S.Region=i;
        S.Boat=FVector(0,0,0);
        std::printf("R%d Ferry",i);
        for(double z:{2.,6.,12.,15.,19.,23.,29.}){
            FBlow H;
            S.Physics.Structures(S,{0.,-65.,z},{0.,65.,z},0.,H);
            std::printf(" z%.0f %.2f",z,H.At.Y);
        }
        std::puts("");
    }
    return 0;
}
int Pull(){
    for(int i=0;i<3;i++)for(int j=0;j<3;j++)for(int kind=0;kind<4;kind++){
        FSounding S; Set(S,i,j,50.,0);
        const auto& P=S.Physics;const auto& M=P.Motion;
        double Peak=0.,Max=0.,Slide=0.,Pulled=0.,Side=0.,Drop=100.,Lift=0.,Rate=0.,Plate=0.;
        int first=-1,held=0,end=0;
        for(int k=0;k<268;k++){
            FOrder O; O.Grab=k==2||(kind==3&&k==131);
            if(k>71&&k<208){O.Forward=kind==1?-1.f:0.f;O.Right=kind==2?1.f:0.f;}
            FVector Before=P.Machine.Palm;
            Beat(S,O);
            if(M.HeldPart>=0){
                if(first<0){first=k;Drop=P.Depth;}
                ++held;end=k;
                const FVector Contact=P.Animal.Point(M.HeldPart,M.Grip);
                const double Gap=(P.Machine.LeftHand.TransformPosition(M.HandContact)-Contact).Size();
                Max=std::max(Max,Gap);
                if(!M.Throwing)Peak=std::max(Peak,Gap);
                Slide=std::max(Slide,S.Pilot.Size2D());
                Pulled=std::max(Pulled,50.-S.Foe.X);
                Side=std::max(Side,S.Foe.Y);
                Lift=std::max(Lift,P.Depth-Drop);
                Rate=std::max(Rate,120.*(P.Machine.Palm-Before).Size());
                Plate=std::max(Plate,(double)M.HandSpring);
            }
        }
        std::printf("M%d K%d %-7s grab %3d held %3d gap %.3f/%.3f by %3d pilot %.2f tug %.2f side %.2f lift %.2f rate %.1f stress %.1f\n",
            i+1,j+1,kind==0?"still":kind==1?"back":kind==2?"side":"release",first,held,Peak,Max,end,Slide,Pulled,Side,Lift,Rate,Plate);
    }
    return 0;
}
int Clasp(){
    for(int i=0;i<3;i++)for(int j=0;j<3;j++){
        FSounding S; Set(S,i,j,50.,0);
        const auto& P=S.Physics;const auto& M=P.Motion;
        double Peak=0.,Max=0.,Min=0.,Dist=0.,Z=0.;int At=-1;FVector L;
        for(int k=0;k<268;k++){
            FOrder O; O.Grab=k==2; O.Forward=k>71&&k<208?-1.f:0.f;
            Beat(S,O);
            if(M.HeldPart>=0){
                const FVector Contact=P.Animal.Point(M.HeldPart,M.Grip);
                const auto& Machine=P.Machine;
                const FVector Error=Machine.LeftHand.TransformPosition(M.HandContact)-Contact;
                const auto& Spec=S.Frame();
                const double A=(Spec.Elbow-Spec.Arm).Size(),B=(FTideFrame::Side(Spec.Wrist-Spec.Elbow,0)+M.HandContact).Size();
                const double Len=(Machine.Shoulder[0].GetLocation()-Contact).Size();
                if(At<0||Error.Size()>Peak){
                    At=k;Peak=Error.Size();Max=A+B;Min=std::abs(A-B);Dist=Len;Z=Contact.Z;L=Error;
                }
            }
        }
        std::printf("M%d K%d gap %.3f tick %d reach %.3f..%.3f actual %.3f z %.3f err %.2f %.2f %.2f\n",i+1,j+1,Peak,At,Min,Max,Dist,Z,L.X,L.Y,L.Z);
    }
    return 0;
}
int Angles(){
    for(int Frame=0;Frame<3;Frame++){
        FBoneSet Rig;
        if(!Rig.Load(*FString::Printf("m%02d",Frame+1)))return 2;
        for(int Scene=0;Scene<6;Scene++){
            FSounding S;
            const int Tool=Scene==0?1:0;
            Set(S,Frame,Frame,Scene==3?50.:214.,Tool);
            const char* Tag[]={"blade","loss","guard","capture","dash","charge"};
            for(int k=0;k<=198;k++){
                FOrder O;
                if(Scene==0)O.Line=k<107;
                if(Scene==1&&k==76)S.Receive(121.f);
                if(Scene==2)O.Anchor=k<172;
                if(Scene==3)O.Grab=k==2||k==83;
                if(Scene==4){O.Right=1.f;O.Dash=k==120;}
                if(Scene==5)O.Charge=k<120;
                Beat(S,O);
                if(k%15)continue;
                FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
                for(FName Side:{"P","S"}){
                    const auto Hull=Rig.World(Rig.Get("Hull"));
                    const auto Rot=(Hull.GetRotation().Inverse()*Rig.World(Rig.Get("Arm"+Side)).GetRotation()).GetNormalized();
                    const auto Goal=Rot.RotateVector(FVector::DownVector);
                    const auto Arm=Hull.InverseTransformPosition(Rig.Point("Arm"+Side));
                    const auto Tool=Hull.InverseTransformPosition(Rig.Point("Tool"+Side))-Arm;
                    const auto Hand=Hull.InverseTransformPosition(Rig.Point(Side=="P"?"Talon":"Press"))-Arm;
                    const double Carry=std::atan2(Goal.X,-Goal.Z)/Rad;
                    const auto Look=std::asin(Goal.Y)/Rad;
                    std::printf("M%d %-7s %3d %s pitch %6.1f roll %6.1f lift %5.1f elbow %5.1f %5.1f %5.1f hand %5.1f %5.1f %5.1f\n",
                        Frame+1,Tag[Scene],k,Side.c_str(),Carry,Look,FDuctDrive::ShoulderLift(float(Carry)),
                        Tool.X,Tool.Y,Tool.Z,Hand.X,Hand.Y,Hand.Z);
                }
            }
        }
    }
    return 0;
}
int GateSwing(){
    for(int region=0;region<3;region++)for(int frame=0;frame<3;frame++){
        for(int style=0;style<3;style++){
            std::printf("R%d M%d %s",region,frame+1,style==0?"blade":style==1?"punch":"rail");
            for(int range=70;range<=122;range+=4){
                FSounding S;S.Region=region;
                Set(S,frame,0,100.,style==0?1:style==1?0:2);
                S.Pilot={-253.,double(range),0.};S.Heading=90.; S.Foe={-253.,210.,0};S.FoeYaw=-90.f;
                auto& P=S.Physics;
                P=FDynamics();P.Initialize(S);
                int tick=-1,count=0,bumped=0;double z=-200,y=0;
                for(int k=0;k<316;k++){
                    FOrder O;
                    if(style==1)O.Charge=k<117;
                    else O.Line=k<117;
                    Beat(S,O);
                    if(P.BladeBlocked&&k%2)S.Cut=false;
                    for(auto& E:S.Cues)if(E.Kind==EBeat::Crash&&E.Surface==ContactSurface::Gate){
                        if(tick<0)tick=k;
                        count++;z=E.At.Z;y=E.At.Y;
                    }
                    if(P.Crush>.84f)bumped++;
                }
                if(tick>=0||S.Hits)std::printf(" %d=%d:%d:%d:%.1f:%d:%d",range,tick,count,P.WallHits,z,bumped,S.Hits);
            }
            std::puts("");
        }
    }
    return 0;
}
int Crossfire(){
    for(int M=0;M<3;++M){
        for(int X:{-24,-18,-9,0,7})for(float Pitch:{-13.f,-19.f,-25.f,-31.f,-38.f}){
            FSounding S;
            Set(S,M,0,184.,2);
            S.Locked=false;S.Pitch=Pitch;S.Heading=90.f;
            S.Pilot=FVector(-253.+X,40.,0.);
            S.Foe=FVector(-253.,204.,0.);S.FoeYaw=-90.f;
            S.Physics.Initialize(S);
            int Gate=0,Clicks=0,Sea=0,Fired=0;
            double Near=1.e6,Far=-1.e6;
            for(int k=0;k<245;k++){
                FOrder O;O.Line=k<103;
                Beat(S,O);
                for(const auto& C:S.Cues){
                    if(C.Kind==EBeat::Crash&&C.Surface==ContactSurface::Gate){Gate++;Near=std::min(Near,C.At.Y);Far=std::max(Far,C.At.Y);}
                    if(C.Kind==EBeat::Splash&&C.Surface==ContactSurface::Water)Sea++;
                    if(C.Kind==EBeat::Click)Clicks++;
                    if(C.Kind==EBeat::Discharge)Fired++;
                }
            }
            printf("M%d x%d pitch%.0f fire%d hits%d/%d gate%d y%.2f..%.2f sea%d click%d\n",M+1,X,Pitch,Fired,S.Hits,S.Physics.RailHits,Gate,Near,Far,Sea,Clicks);
        }
    }
    return 0;
}
int Salvo(){
    for(int M=0;M<3;++M)for(int Case=0;Case<10;Case++){
        FSounding S;Set(S,M,0,Case<5?42.+3.*Case:186.,2);
        if(Case==5||Case==6){
            S.Pilot=FVector(-253.,Case==5?2.:48.,0.);
            S.Foe=FVector(-253.,190.,0.);S.Heading=90.f;S.FoeYaw=-90.f;
        }
        if(Case==7){S.Locked=false;S.Pitch=-49.f;S.Heading=178.;}
        if(Case==8){S.Locked=false;S.Pitch=0.f;S.Heading=178.;}
        S.Physics.Initialize(S);
        int Gate=0,Clicks=0,Sea=0;double Trim=0.,MaxGap=0.;
        printf("M%d #%d",M+1,Case);
        for(int k=0;k<285;k++){
            FOrder O;O.Line=k<103;
            if(Case==9)O.Right=k>=90&&k<151?.57f:0.f;
            Beat(S,O);
            auto& P=S.Physics;
            Trim=std::max(Trim,double(P.RailBack));
            for(const auto& C:S.Cues){
                if(C.Kind==EBeat::Crash&&C.Surface==ContactSurface::Gate)Gate++;
                if(C.Kind==EBeat::Splash&&C.Surface==ContactSurface::Water)Sea++;
                if(C.Kind==EBeat::Click)Clicks++;
                if(C.Kind==EBeat::Discharge){
                    FVector A=P.Machine.Port(M,C.Tube);
                    MaxGap=std::max(MaxGap,(A-C.At).Size());
                    printf(" [%d:%d %.3f %.1f/%.1f/%.1f cos%.6f]",C.Tube,k,S.Elapsed,C.At.X,C.At.Y,C.At.Z,C.Direction|P.Machine.Bore);
                }
            }
        }
        printf(" trim%.2f fire%d hits%d/%d dam%.2f gate%d sea%d/%d click%d gap%.6f\n",Trim,S.Salvos,S.Hits,S.Physics.RailHits,S.Boss,Gate,Sea,S.Physics.WaterHits,Clicks,MaxGap);
    }
    return 0;
}
int Springs(){
    for(int Id=0;Id<3;++Id)for(int Scene=0;Scene<5;++Scene){
        FSounding S;Set(S,Id,Id,217.,0);
        for(int k=0;k<415;++k){
            FOrder O;
            O.Crouch=(Scene==0&&k<214)||(Scene==4&&k<197);
            if(Scene==1&&(k==20||k==60||k==107))S.Receive(26.f);
            if((Scene==2&&k==76)||(Scene==4&&k==197))S.Receive(121.f);
            if(Scene==3){O.Right=1.f;O.Dash=k==120;}
            auto& B=S.Physics.Machine;
            const auto Old=B;
            Beat(S,O);
            auto& M=S.Physics.Motion;
            const double Shin=Old.Tibia[1].GetRotation().AngularDistance(B.Tibia[1].GetRotation())/Tick;
            const double Arm=Old.Elbow[0].GetRotation().AngularDistance(B.Elbow[0].GetRotation())/Tick;
            const auto A=S.Physics.Feet[1].At;
            auto T=B.Tibia[1].GetLocation();
            const auto Joint=B.Elbow[0].GetLocation().Z-FTideFrame::Floor;
            if(Shin>14.||Arm>14.||(Id==2&&Scene==0&&k>164&&k<=180)||(Id==0&&Scene==1&&k>=118&&k<=135)){
                printf("M%d #%d %03d low%.3f trip%.3f tib%5.1f leg support%5.2f foot %.2f/%.2f/%.2f knee %.2f/%.2f/%.2f arm%5.1f L %.2f R %.2f joint %.2f\n",Id+1,Scene,k,M.Kneel,M.Down,Shin,B.KneePlane,A.X,A.Y,A.Z,T.X,T.Y,T.Z,Arm,B.WristPlane[0],B.WristPlane[1],Joint);
            }
        }
    }
    return 0;
}
int Tempo(){
    for(int Frame=0;Frame<3;Frame++){
        const char* Names[]={"hip","chest","armP","toolP","armS","toolS","femP","tibiaP","femS","tibiaS"};
        const char* Scenes[]={"stride","kneel","brace","clinch","knock","lowpower","turn","fall","sword","cannon","cross","dash"};
        for(int Scene=0;Scene<12;Scene++){
            FSounding S;
            Set(S,Frame,Frame,Scene==3?50.:217.,Scene==8?1:Scene==9?2:0);
            if(Scene==6)S.Locked=false;
            const auto& R=S.Physics.Machine;
            double Rate[10]{},Displacement=0,PeakElev=0,PeakDrift=0;int At[10]{},TickZ=0,TickSlip=0;
            int Count=0,Skids=0;
            for(int i=0;i<430;i++){
                FOrder O;
                if(Scene==0){O.Forward=i<340?1.f:0.f;O.Right=i>=140&&i<230?1.f:0.f;}
                if(Scene==1||Scene==5)O.Crouch=i<214;
                if(Scene==2)O.Anchor=i>45&&i<142;
                if(Scene==3)O.Grab=i==2||i==83;
                if(Scene==4&&(i==20||i==60||i==107))S.Receive(26.f);
                if(Scene==5)O.Charge=i<108;
                if(Scene==6){O.LookX=i<175?4.1f:i<275?-5.2f:0.f;O.Forward=i<284?1.f:0.f;}
                if(Scene==7&&i==76)S.Receive(121.f);
                if(Scene==8||Scene==9)O.Line=i<107;
                if(Scene==10)O.Right=i<126?1.f:i<311?-1.f:0.f;
                if(Scene==11){O.Right=1;O.Dash=i==120;}
                const auto Prior=R;
                bool Down[2]={S.Physics.Feet[0].Down(),S.Physics.Feet[1].Down()};
                Beat(S,O);
                auto Read=[&](const FMachine& M){
                    return std::array<FTransform,10>{M.Spine,M.Chest,M.Shoulder[0],M.Elbow[0],M.Shoulder[1],M.Elbow[1],M.Femur[0],M.Tibia[0],M.Femur[1],M.Tibia[1]};
                };
                const auto A=Read(Prior),B=Read(R);
                for(int j=0;j<10;j++){
                    const double V=A[j].GetRotation().AngularDistance(B[j].GetRotation())*120.;
                    if(V>Rate[j]){Rate[j]=V;At[j]=i;}
                }
                const double Speed=std::abs(R.Spine.GetLocation().Z-Prior.Spine.GetLocation().Z)*120.;
                if(Speed>PeakElev){PeakElev=Speed;TickZ=i;}
                for(int j=0;j<2;j++)if(Down[j]&&S.Physics.Feet[j].Down()){
                    double Shift=(R.Ankle[j].GetLocation()-Prior.Ankle[j].GetLocation()).Size();
                    Count++;if(Shift>.01)Skids++;
                    if(Shift>PeakDrift){PeakDrift=Shift;TickSlip=i;}
                }
            }
            std::printf("M%d %-8s rise %.1f/%d slip %.3f/%d %d/%d",Frame+1,Scenes[Scene],PeakElev,TickZ,PeakDrift,TickSlip,Skids,Count);
            for(int j=0;j<10;j++)if(Rate[j]>7.)std::printf(" %s %.2f/%d",Names[j],Rate[j],At[j]);
            std::puts("");
        }
    }
    return 0;
}
int Transit(){
    for(int Scene=0;Scene<3;Scene++){
        const int Frame=Scene==0?1:2;
        FSounding S;Set(S,Frame,Frame,Scene==1?50.:214.,0);
        const auto& P=S.Physics;const auto& M=P.Motion;
        const auto& R=P.Machine;
        for(int k=0;k<368;k++){
            FOrder O;
            if(Scene==0&&(k==20||k==60||k==107))S.Receive(26.f);
            if(Scene==1)O.Grab=k==2||k==83;
            if(Scene==2){O.Right=1;O.Dash=k==120;}
            const auto Prior=R;
            Beat(S,O);
            if((Scene==0&&(k<276||k%3))||(Scene==1&&(k>60||k%2))||(Scene==2&&(k<177||k>229)))continue;
            auto At=[&](FVector U){auto L=R.Tibia[0].InverseTransformPosition(U);std::printf(" %5.1f/%5.1f/%5.1f",L.X,L.Y,L.Z);};
            std::printf("M%d %03d down %.2f rise %.2f hold %.2f @%d spring %.2f",Frame+1,k,M.Down,M.Rise,M.GrabReach,M.HeldPart,R.GripSink);
            At(R.Elbow[0].GetLocation());At(R.Palm);At(R.LeftHand.GetLocation());
            if(Scene==2){
                auto AtFoot=[&](const FStrider& F){
                    std::printf("(%5.2f %5.2f %5.2f %5.2f)",F.At.X-S.Pilot.X,F.At.Y-S.Pilot.Y,F.At.Z,F.Clock/F.Duration);
                };
                std::printf(" %5.2f %6.1f ",R.Spine.GetLocation().Z,(R.Spine.GetLocation().Z-Prior.Spine.GetLocation().Z)*120.);
                AtFoot(P.Feet[0]);AtFoot(P.Feet[1]);
            }
            std::puts("");
        }
    }
    return 0;
}
// Re-evaluate the same time slices independently with a fresh damage bit,
// as if one additional unsampled opponent had entered the sweep. Trial data
// is produced by the regular 120 Hz input loop and never fed back into play.
int Bench(){
    struct Sample{FSounding State;FMachine Old;FSwimmer Prior;int Tick;};
    using Timer=std::chrono::steady_clock;
    for(int Kind=0;Kind<2;Kind++)for(int Distance:{54,80,121}){
        std::vector<Sample> Batch;
        for(int Frame=0;Frame<3;Frame++)for(int Beast=0;Beast<3;Beast++){
            FSounding S;Set(S,Frame,Beast,double(Distance),Kind==0?1:0);
            for(int k=0;k<240;k++){
                FOrder O;O.Line=!Kind&&k<101;O.Charge=Kind&&k<107;
                const FMachine Last=S.Physics.Machine;
                const FSwimmer Before=S.Physics.Animal;
                Beat(S,O);
                if(Kind?S.Recoil>0&&S.PunchCycle()>.09f&&S.PunchCycle()<.579f:S.Sweep>.265f&&S.Sweep<.863f){
                    Batch.push_back({S,Last,Before,k});
                    auto& V=Batch.back().State;
                    V.Cut=V.Slammed=false;V.Physics.Splashed=V.Physics.HammerWet=true;
                    V.Cues.Reset();
                }
            }
        }
        // Timings include the copy used by tactical contact replay. Print
        // first-hit identity and coordinates on the untimed primary pass.
        std::vector<double> Times;
        int Confirm=-1;double Check=0;
        for(int Repeat=0;Repeat<10;Repeat++){
            const auto Start=Timer::now();
            int Strikes=0;double Sum=0.;
            for(auto& X:Batch){
                FSounding R=X.State;
                R.Physics.Strike(R,Tick,X.Old,X.Prior);
                const int Change=R.Physics.SwordHits-X.State.Physics.SwordHits+R.Physics.HammerHits-X.State.Physics.HammerHits;
                if(!Change)continue;
                Strikes+=Change;
                auto Impact=R.LastStrike;
                Sum+=Impact.X+Impact.Y*2.+Impact.Z*4.+(R.FrameId*3.+R.BeastId)*8.+X.Tick*16.;
                if(Repeat==0)std::printf("surface %s %3d M%d K%d %3d %+.9f %+.9f %+.9f\n",Kind?"ram":"blade",Distance,R.FrameId+1,R.BeastId+1,X.Tick,Impact.X,Impact.Y,Impact.Z);
            }
            auto Span=std::chrono::duration<double,std::micro>(Timer::now()-Start).count();
            if(!Repeat){Confirm=Strikes;Check=Sum;}
            else{
                if(Strikes!=Confirm||Check!=Sum){std::fprintf(stderr,"Non-repeatable contact replay\n");return 3;}
                Times.push_back(Span/Batch.size());
            }
        }
        std::sort(Times.begin(),Times.end());
        std::printf("BENCH %-5s distance %3d count %d contacts %d measure %.9f us min %.3f median %.3f max %.3f\n",Kind?"ram":"blade",Distance,int(Batch.size()),Confirm,Check,Times.front(),Times[4],Times.back());
    }
    return 0;
}
int Drops(){
    for(int Frame=0;Frame<3;Frame++)for(int Setting=0;Setting<7;Setting++){
        FSounding S;S.Clock=Setting==3?1.37f:Setting==4?7.36f:0.f;
        for(int Run=0;Run<3;Run++){
            Set(S,Frame,0,252.,Run==0?1:2);
            if(Setting==1)S.Physics.Next=1;
            if(Setting==2)S.Foe.Y-=.003;
            double Low=1.e5,High=0.,Peak=0;int kmax=0,J=0,imax=0;
            for(int k=0;k<520;k++){
                if(k==18||k==62||k==106){
                    S.Receive(Run==2?41.f:26.f);
                    if(Setting==5)S.Impulse.X+=.04;
                    if(Setting==6)S.Impulse.X-=.04;
                }
                const auto& P=S.Physics;
                const auto& R=P.Machine;
                FMachine Old=R;FOrder O;O.Dash=Run==1&&k==165;Beat(S,O);
                const auto Rise=std::abs(Old.Spine.GetLocation().Z-R.Spine.GetLocation().Z)*120.;
                High=std::max(High,Rise);
                if(S.Extension>.02f)Low=std::min(Low,(S.Left==2?R.Muzzle:R.CutTip).Z-FTideFrame::Floor);
                for(int i=0;i<2;i++)for(int j=0;j<2;j++){
                    const auto& B=j?Old.Tibia[i]:Old.Femur[i];
                    const auto& A=j?R.Tibia[i]:R.Femur[i];
                    const auto Rate=120.*B.GetRotation().AngularDistance(A.GetRotation());
                    const auto F=P.Feet[i];
                    if(Rate>Peak){Peak=Rate;kmax=k;J=2*i+j;}
                    if(Setting==0&&!j&&(Rate>5||Rise>50||k==63||k==108)){
                        const double Span=FVector::Distance(R.Femur[i].GetLocation(),R.Ankle[i].GetLocation());
                        std::printf("sample M%d #%d t%3d %s %5.2f lift %6.1f span %.3f step %.2f foot %+6.2f %+6.2f %+6.2f down %.2f\n",Frame+1,Run,k,i?"S":"P",Rate,Rise,Span,F.Clock/F.Duration,F.At.X-S.Pilot.X,F.At.Y-S.Pilot.Y,F.At.Z,P.Motion.Down);
                    }
                }
            }
            std::printf("result M%d @%d #%d %s %3d %.3f lift %.2f clearance %.3f\n",Frame+1,Setting,Run,J==0?"FemurP":J==1?"TibiaP":J==2?"FemurS":"TibiaS",kmax,Peak,High,Low);
        }
    }
    return 0;
}
int Display(){
    auto MinZ=[](const FBoneSet& Rig,FDiagnosticPart* Part){
        const FTransform T=Rig.World(Part);
        const FVector Upright=T.GetRotation().UnrotateVector(FVector::UpVector);
        double Bottom=1.e9;
        for(auto V:Part->Vertices)Bottom=std::min(Bottom,V.X*Upright.X+V.Y*Upright.Y+V.Z*Upright.Z);
        return Bottom+T.GetLocation().Z;
    };
    int Failed=0;
    for(int Frame=0;Frame<3;Frame++){
        FBoneSet Rig,Ray;
        if(!Rig.Load(*FString::Printf("m%02d",Frame+1))||!Ray.Load(*FString::Printf("k%02d",Frame+1)))return 2;
        for(int Scene=0;Scene<3;Scene++)for(int Tool=0;Tool<3;Tool++){
            const bool Board=Scene==2;
            FSounding S;S.FrameId=Frame;S.BeastId=Frame;S.Reset(Board?EWatch::Title:EWatch::Hangar);
            S.Left=S.Requested=Tool;S.Anim=Scene==1;
            double Low=1.e9,At=0.;int Count=0;
            std::string Which;
            for(int t=0;t<(Scene?100:1);t++){
                S.Clock=float(t*.162);
                const int Stop=t%10?1:21;
                for(int j=0;j<Stop;j++){
                    S.Extension=1.f-j*.05f;
                    YardPose::Resting(Rig,S,Board);FArticulation::Left(Rig,S);S.Engine.Apply(Rig,S);
                    ++Count;
                    for(auto* Part:Rig.Order){
                        const auto& N=Part->Id;
                        if(!Part->Visible||!N.starts_with("Blade")&&N!="Breech"&&N!="Rails"&&N!="Muzzle"&&N!="Talon"&&N!="CurlP"&&N!="Press"&&N!="ThumbP"&&N!="KnuckleP"&&N!="Bolt"&&!N.starts_with("Coil"))continue;
                        const double Floor=MinZ(Rig,Part)-(Board?FTideFrame::Floor:0.);
                        if(Floor<Low){Low=Floor;At=S.Extension;Which=N;}
                    }
                }
            }
            const auto Pass=Low>=-.01;
            Failed+=!Pass;
            std::printf("%s M%02d %s tool %d samples %d low %+.3f %s load %.2f\n",Pass?"PASS":"FAIL",Frame+1,Board?"title":Scene==0?"still":"move",Tool,Count,Low,Which.c_str(),At);
        }
        FSounding S;S.FrameId=Frame;S.BeastId=Frame;S.Reset(EWatch::Hangar);S.Gallery=1;S.Anim=true;
        const auto& Spec=FAbyssProfile::For(Frame);
        std::map<FName,double> Low;
        double Min=1.e9,Max=-1.e9,Feet=0.;
        for(auto* Link:Ray.Order)Low[Link->Id]=MinZ(Ray,Link);
        std::map<FName,double> Below;
        for(int t=0;t<125;t++){
            S.Clock=float(t*.118);YardPose::Breathing(Ray,S);
            const auto Angle=Ray.Get("Maw")->Relative.GetRotation().Rotator().Pitch;
            Min=std::min(Min,Angle);Max=std::max(Max,Angle);
            for(auto* Link:Ray.Order){
                const auto& N=Link->Id;
                if(N.starts_with("Toe")||N.starts_with("Heel")||Frame==0&&N.starts_with("Paw")){
                    Feet=std::max(Feet,(Ray.Point(N)-Link->Pivot).Size());
                }
                if(Low[N]>-12.)continue;
                const double Z=MinZ(Ray,Link);
                if(Z<std::min(-18.,Low[N])-.005)Below[N]=std::min(Below[N],Z);
            }
        }
        bool Pass=Min>=Spec.JawOpen-.001&&Max<=Spec.JawClose+.001&&Max-Min>.45&&Feet<1.e-4&&Below.empty();
        Failed+=!Pass;
        std::printf("%s K%02d jaw %+.3f..%+.3f feet %.6f",Pass?"PASS":"FAIL",Frame+1,Min,Max,Feet);
        for(auto& [N,D]:Below)std::printf(" %s %.3f",N.c_str(),D);
        std::puts("");
    }
    std::printf("Display %d failures\n",Failed);
    return Failed?1:0;
}
int Deck(){
    int Failures=0;
    for(int M=0;M<3;M++){
        FBoneSet Rig;
        if(!Rig.Load(*FString::Printf("m%02d",M+1)))return 2;
        for(int Trial=0;Trial<4;Trial++)for(int Lead=0;Lead<2;Lead++)for(int Side:{-1,1}){
            FSounding S;Set(S,M,0,252.,1);S.Physics.Next=Lead;
            struct Find{double D=1.e6;int At=0;FVector Local,Knee,Foot,Normal;};
            std::map<FName,Find> Worst;
            int Neg=0;
            for(int k=0;k<421;k++){
                if((Trial==0&&k==48)||(Trial==3&&k==181)||((Trial==1||Trial==2)&&(k==18||k==62||k==106))){
                    S.Physics.LastContact.Surface=0;
                    S.Physics.LastContact.At=S.Pilot+FVector(10.,Side*5.,0.);
                    S.Receive(Trial==0||Trial==3?121.f:26.f);
                }
                FOrder O;O.Dash=Trial==2&&k==165;O.Crouch=Trial==3&&k<181;
                Beat(S,O);FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
                for(auto Part:Rig.Order){
                    if(!Part->Visible)continue;
                    const auto& N=Part->Id;
                    const auto T=Rig.World(Part);
                    if(T.GetLocation().Z>19.&&N!="BladeC"&&N!="LegP"&&N!="LegS")continue;
                    const auto Normal=T.GetRotation().UnrotateVector(FVector::UpVector);
                    auto& W=Worst[N];
                    const double H=T.GetLocation().Z-FTideFrame::Floor;
                    double Min=1.e7;
                    FVector At;
                    for(auto U:Part->Vertices){
                        double Z=Normal.X*U.X+Normal.Y*U.Y+Normal.Z*U.Z;
                        if(Z<Min){Min=Z;At=FVector(U);}
                    }
                    Min+=H;
                    if(Min<-.03)Neg++;
                    if(Min<W.D){
                        W.D=Min;W.Local=At;W.At=k;
                        const int I=N.ends_with("S")?1:0;
                        W.Knee=S.Physics.Machine.Tibia[I].GetLocation()-S.Pilot;
                        W.Foot=S.Physics.Machine.Ankle[I].GetLocation()-S.Pilot;
                        W.Normal=Normal;
                    }
                }
            }
            Failures+=Neg;
            std::printf("M%d #%d lead %d side %+d pairs %d",M+1,Trial,Lead,Side,Neg);
            for(auto& [N,F]:Worst)if(F.D<-.03||N.starts_with("Leg")&&F.D<.15){
                std::printf(" %s %+.3f@%03d local %.2f/%.2f/%.2f knee %.2f/%.2f/%.2f sole %.2f/%.2f/%.2f up %.3f/%.3f/%.3f",
                    N.c_str(),F.D,F.At,F.Local.X,F.Local.Y,F.Local.Z,F.Knee.X,F.Knee.Y,F.Knee.Z,F.Foot.X,F.Foot.Y,F.Foot.Z,F.Normal.X,F.Normal.Y,F.Normal.Z);
            }
            std::puts("");
        }
    }
    return Failures?1:0;
}
// Absolute clearance under every rendered contact surface at rest. Keep
// body shell, palm, heel and knee readings separate: a planted toe cannot
// serve as evidence of a braced hand or of a load-bearing rear knee.
int Settle(){
    int Fail=0;
    for(int M=0;M<3;M++){
        FBoneSet Rig;
        if(!Rig.Load(*FString::Printf("m%02d",M+1)))return 2;
        for(int Case=0;Case<4;Case++)for(int Side:{-1,1}){
            FSounding S;Set(S,M,0,252.,0);S.Physics.Next=Side>0?1:0;
            for(int k=0;k<425;k++){
                if((Case==2&&k==72)||(Case==3&&k==197)){
                    S.Physics.LastContact.Surface=0;
                    S.Physics.LastContact.At=S.Pilot+FVector(10.,Side*5.,0.);
                    S.Receive(121.f);
                }
                FOrder O;O.Crouch=Case==1||(Case==3&&k<197);
                Beat(S,O);
                if(k!=231&&k!=424)continue;
                FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);
                printf("M%d %s%+d k%d kneel %.3f fall %.3f",M+1,std::array<const char*,4>{"rest","kneel","loss","seated"}[Case],Side,k,S.Physics.Motion.Kneel,S.Physics.Motion.Down);
                double Minimum=1.e6;
                for(auto Group:std::array<const char*,16>{"FootP","FootS","HipP","LegP","HipS","LegS","Pelvis","Hull","ArmP","ArmS","Talon","Press","Head","CapP","CapS","Accessory"}){
                    const bool Left=!strcmp(Group,"Talon"),Right=!strcmp(Group,"Press");
                    double Height=1.e6;FVector At;
                    auto Test=[&](const char* Name){
                        auto* Part=Rig.Get(Name);
                        if(!Part||!Part->Visible)return;
                        auto T=Rig.World(Part);
                        const auto Up=T.GetRotation().UnrotateVector(FVector::UpVector);
                        const auto Z=T.GetLocation().Z-FTideFrame::Floor;
                        for(auto P:Part->Vertices){
                            const double H=Up.X*P.X+Up.Y*P.Y+Up.Z*P.Z+Z;
                            if(H>=Height)continue;
                            Height=H;At=T.TransformPosition(FVector(P))-S.Pilot;
                        }
                    };
                    if(!strcmp(Group,"Accessory")){
                        for(auto* Piece:Rig.Order){
                            auto N=Piece->Id;
                            if(N.starts_with("Rotor")||N.starts_with("Vane")||N.starts_with("Gimbal")||N.starts_with("Flap")||N.starts_with("Aux"))Test(N.c_str());
                        }
                    }else Test(Group);
                    if(Left||Right){
                        Test(Left?"KnuckleP":"KnuckleS");Test(Left?"CurlP":"CurlS");
                        Test(Left?"ThumbP":"ThumbS");Test(Left?"ToolP":"ToolS");
                    }
                    Minimum=std::min(Minimum,Height);
                    printf(" %s %.3f",Group,Height);
                    if(Left||Right){
                        auto Bone=Rig.World(Rig.Get(Left?"ToolP":"ToolS"));
                        auto Point=Bone.InverseTransformPosition(At+S.Pilot);
                        auto Normal=Bone.GetRotation().UnrotateVector(FVector::UpVector);
                        printf("(%.1f/%.1f z%.2f @%.3f/%.3f/%.3f up%.3f/%.3f/%.3f)",At.X,At.Y,Bone.GetLocation().Z-FTideFrame::Floor,
                            Point.X,Point.Y,Point.Z,Normal.X,Normal.Y,Normal.Z);
                    }
                    if(!strcmp(Group,"Hull")||!strcmp(Group,"LegS")||!strcmp(Group,"HipS")){
                        auto Bone=Rig.World(Rig.Get(Group));
                        auto Point=Bone.InverseTransformPosition(At+S.Pilot);
                        auto Normal=Bone.GetRotation().UnrotateVector(FVector::UpVector);
                        printf("(@%.3f/%.3f/%.3f up%.3f/%.3f/%.3f)",Point.X,Point.Y,Point.Z,Normal.X,Normal.Y,Normal.Z);
                    }
                }
                puts("");
                if(Minimum<-.03)Fail++;
            }
        }
    }
    printf("resting pose below floor %d\n",Fail);
    return Fail?1:0;
}
int Bottom(){
    int Comparisons=0,Rejected=0,Errors=0;double Peak=0.;
    for(int B=0;B<3;B++){
        FBoneSet Rig;
        if(!Rig.Load(*FString::Printf("k%02d",B+1)))return 2;
        using E=ELeviathan;
        const auto& Spec=FAbyssProfile::For(B);
        for(int Side:{0,1})for(auto V:{E::Recover,E::Bite,E::Rake,E::Exposed,E::Hunt,E::Ring}){
            if(Side&&V!=E::Rake)continue;
            FSounding S;const auto Span=V==E::Bite?Spec.Windup:V==E::Rake?Spec.Swipe:V==E::Exposed?Spec.Exposed:V==E::Ring?Spec.Howl:4.f;
            Set(S,0,B,V==E::Hunt?196.:55.,0,V,Span);
            auto& A=S.Physics.Animal;S.Pattern=Side;A.Solve(S);
            struct Limit{double Low=1.e6;int At=0;};
            std::map<FName,Limit> Worst;
            double Angular=0.;FName Which;
            int Samples=0;
            for(int i=0;i<int(Span*120)-2&&S.Move==V;i++){
                if(i){
                    auto Prior=A;
                    Beat(S);
                    for(int j=0;j<A.Num;j++){
                        const double Rate=120.*A.Link[j].GetRotation().AngularDistance(Prior.Link[j].GetRotation());
                        if(Rate>Angular){Angular=Rate;Which=A.Id[j];}
                    }
                }
                if(S.Move!=V||S.Physics.Depth<-.1)continue;
                FArticulation::Beast(Rig,A);
                Samples++;
                for(auto* Part:Rig.Order){
                    const auto& N=Part->Id;

                    auto T=Rig.World(Part);auto U=T.GetRotation().UnrotateVector(FVector::UpVector);
                    double Low=1.e6;
                    for(const auto& P:Part->Vertices)Low=std::min(Low,P.X*U.X+P.Y*U.Y+P.Z*U.Z);
                    Low+=T.GetLocation().Z;
                    // UTM display vertices and UTH contact vertices are distinct assets.
                    // Require a positive within 1 mm of the drawn minimum, and none below it.
                    FVector Actual;
                    int Bone=A.Find(N);
                    if(Bone<0||!Carapace::Below(A,Bone,Low+.001,Actual))++Errors;
                    else Peak=std::max(Peak,std::abs(Low-Actual.Z));
                    if(Bone>=0&&!Carapace::Below(A,Bone,Low-.001,Actual))++Rejected;
                    ++Comparisons;
                    Low-=FTideFrame::Floor;
                    if(Low<-.03){
                        ++Errors;
                        auto& L=Worst[N];if(Low<L.Low){L.Low=Low;L.At=i;}
                    }
                }
            }
            std::printf("K%d %-8s %d frames %d rad %.2f@%s",B+1,V==E::Bite?"bite":V==E::Rake?"rake":V==E::Recover?"recover":V==E::Exposed?"tired":V==E::Ring?"ring":"hunt",Side,Samples,Angular,Which.c_str());
            for(const auto& [N,L]:Worst)std::printf(" %s %.2f@%d",N.c_str(),L.Low,L.At);
            std::puts("");
            if(Samples<=80)++Errors;
        }
    }
    std::printf("bottom checks %d negative %d error %.8f failures %d\n",Comparisons,Rejected,Peak,Errors);
    return Errors||Peak>.001||Rejected!=Comparisons||Comparisons<100000?1:0;
}
int Shores(){
    int Misses=0;
    using L=EAbyssPart;using E=ELeviathan;
    for(int B=0;B<3;B++)for(int Side:{0,1})for(auto V:{E::Recover,E::Bite,E::Rake,E::Hunt,E::Exposed,E::Ring}){
        if(Side&&V!=E::Rake)continue;
        const auto& Spec=FAbyssProfile::For(B);
        const auto Span=V==E::Bite?Spec.Windup:V==E::Rake?Spec.Swipe:V==E::Exposed?Spec.Exposed:V==E::Ring?Spec.Howl:4.f;
        FSounding S;Set(S,0,B,V==E::Hunt?196.:55.,0,V,Span);
        auto& A=S.Physics.Animal;S.Pattern=Side;A.Solve(S);
        auto& Bind=*A.Bind;
        int Fail=0;double Min=0,Peak=0,Total=0;
        FName Worst;
        for(int K=0;K<int(Span*120)-2&&S.Move==V;K++){
            auto Prev=A;
            if(K)Beat(S);
            if(S.Move!=V||S.Physics.Depth<-.1)continue;
            auto Rate=[&](int J){return A.Link[J].GetRotation().AngularDistance(Prev.Link[J].GetRotation())*120.;};
            for(int I=0;I<A.Num;I++){
                FVector Low;auto Name=Bind.Id[I];double R=Rate(I);
                if(R>Peak){Peak=R;Worst=Name;}
                if(!Carapace::Below(A,I,FTideFrame::Floor-.030,Low))continue;
                const auto& P=A.Link[I];double Z=Low.Z-FTideFrame::Floor;
                int Mid=Bind.Parent[I],Root=Mid>0?Bind.Parent[Mid]:0;
                if(Mid<0)Mid=0;
                if(Z<Min){
                    Min=Z;
                    auto H=A.Link[Root].GetLocation(),W=A.Link[Mid].GetLocation();
                    auto P0=P.GetLocation(),Old=Prev.Link[Root].GetLocation();
                    double Length=Bind.Local[I].Size()+Bind.Local[Mid].Size();
                    printf("K%d s%d move %d k%03d %-7s z%.3f root %.3f/%.3f@%.2f mid %.3f end %.3f dist %.2f/%.2f rates %.1f %.1f %.1f depth %.3f\n",
                        B+1,Side,int(V),K,Name.c_str(),Z,H.Z,Old.Z,(Old.Z-H.Z)*120.,W.Z,P0.Z,FVector::Distance(H,P0),Length,Rate(Root),Rate(Mid),Rate(I),S.Physics.Depth);
                }
                Fail++;Total+=Z;
            }
        }
        Misses+=Fail;
        printf("K%d s%d move %d count %03d min %.3f sum %.3f peak %.3f %s\n",B+1,Side,int(V),Fail,Min,Total,Peak,Worst.c_str());
    }
    return Misses?1:0;
}
int Seaway(){
    struct Reading {
        int Count=0,K=0,T=0,Id=-1;
        double Peak=0,Depth=0,Step=0,Move=0;
        void Scan(double V,int Frame,int Bone,const FSounding& S){
            Count++;
            if(V>Peak){Peak=V;K=Frame;T=int(S.Move);Depth=S.Physics.Depth;Move=S.MoveRatio();Step=S.Delta;Id=Bone;}
        }
        void Report(const FSwimmer& A,const char* Name) const{
            const char* Joint=Id<0?"n/a":A.Id[Id].c_str();
            printf("  %-7s %5d peak %8.3f %-8s k%05d move%02d %.3f depth%+.3f dt %.5f\n",Name,Count,Peak,Joint,K,T,Move,Depth,Step);
        }
    };
    int Errors=0;
    for(int B=0;B<3;B++)for(int M=0;M<3;M++)for(int Style:{0,1}){
        FSounding S;S.FrameId=M;S.BeastId=B;S.Reset(EWatch::Battle);
        auto& A=S.Physics.Animal;
        Reading Broad,Rear,Claw,Angular,Linear,Sector,Binding;
        int Checked=0,Held=0;
        for(int K=0;K<120*133&&S.Playing();K++){
            auto Prev=A;Beat(S,S.Autopilot(Style));
            if(S.Delta<=1.e-6)continue;
            bool Bed=S.Physics.Depth>=0&&S.Move!=ELeviathan::Breach&&S.Move!=ELeviathan::Plunge&&S.Move!=ELeviathan::Sunk&&
                     !S.Physics.InAir&&!S.Physics.Motion.ThrowTime&&!S.Physics.Tumble;
            if(Bed)Checked++;
            if(S.Physics.Motion.HeldPart>=0)Held++;
            for(int I=0;I<A.Num;I++){
                const auto Role=A.Bind->Role[I];
                const auto& N=A.Id[I];const int Parent=A.Bind->Parent[I];
                const double Rate=A.Link[I].GetRotation().AngularDistance(Prev.Link[I].GetRotation())/S.Delta;
                const double Speed=FVector::Distance(A.Landmark[I],Prev.Landmark[I])/S.Delta;
                Angular.Scan(Rate,K,I,S);
                Linear.Scan(Speed,K,I,S);
                if(Parent>=0){
                    const auto L=A.Link[Parent].GetRotation().Inverse()*A.Link[I].GetRotation();
                    const auto L0=Prev.Link[Parent].GetRotation().Inverse()*Prev.Link[I].GetRotation();
                    Sector.Scan(L.AngularDistance(L0)/S.Delta,K,I,S);
                    Binding.Scan(FVector::Distance(A.Link[I].GetLocation(),A.Point(Parent,A.Bind->Local[I])),K,I,S);
                }
                if(!Bed)continue;
                FVector P;
                if(!Carapace::Below(A,I,FTideFrame::Floor-.03,P))continue;
                auto& R=(Role==EAbyssPart::Toe||Role==EAbyssPart::Heel)?Rear:(Role==EAbyssPart::Hook||Role==EAbyssPart::Paw)?Claw:Broad;
                R.Scan(FTideFrame::Floor-P.Z,K,I,S);
            }
        }
        printf("M%d K%d style%d checked %d held %d\n",M+1,B+1,Style,Checked,Held);
        Broad.Report(A,"other");Rear.Report(A,"toe");Claw.Report(A,"claw");
        Angular.Report(A,"rad/s");Linear.Report(A,"m/s");Sector.Report(A,"local");Binding.Report(A,"gap");
        if(Checked<120||Binding.Peak>.0001||!std::isfinite(Angular.Peak)||!std::isfinite(Linear.Peak)||
           Broad.Count||Rear.Count||Claw.Count)Errors++;
    }
    return Errors?1:0;
}
int Edges(){
    int Errors=0;
    for(int M=0;M<3;M++){
        FBoneSet Graph;
        if(!Graph.Load(*FString::Printf("m%02d",M+1)))return 2;
        const auto& C=FTideFrame::For(M);
        FVector Axis=C.BladeAxis();
        FVector Normal=FVector::UpVector^Axis;
        for(int J=0;J<3;J++){
            const char* Name=J==0?"Blade":J==1?"BladeB":"BladeC";
            auto* Part=Graph.Get(Name);
            if(!Part)return 2;
            const double Span=J==0?10.55:J==1?10.49:C.LastBlade-32.;
            for(double Fraction:{.12,.57,.91,.99}){
                const double D=Span*Fraction;
                double Offset,Half;
                C.BladeSection(J*10.+D,Offset,Half);
                const FVector Spine(Offset,0.,-D);
                double L=1.e8,H=-1.e8,T=0.;
                auto Read=[&](const FVector& P,const FVector& Q){
                    if((P.Z-Spine.Z)*(Q.Z-Spine.Z)>0||std::abs(P.Z-Q.Z)<.000001)return;
                    FVector X=P+(Q-P)*((Spine.Z-P.Z)/(Q.Z-P.Z))-Spine;
                    L=std::min(L,X|Axis);
                    H=std::max(H,X|Axis);
                    T=std::max(T,std::abs(X|Normal));
                };
                for(size_t K=0;K<Part->Indices.size();K+=3)for(int Side=0;Side<3;Side++){
                    auto At=[&](int V){return FVector(Part->Vertices[Part->Indices[K+V%3]]);};
                    Read(At(Side),At(Side+1));
                }
                const double Error=std::max(std::abs(L+Half),std::abs(H-Half));
                const bool Good=Error<.075&&T<=.25*Half+.162;
                printf("M%d %s t%.2f %.4f/%.4f expected +/-%.4f half-depth %.4f difference %.4f %s\n",M+1,Name,Fraction,L,H,Half,T,Error,Good?"ok":"FAIL");
                if(!Good)Errors++;
            }
        }
        for(const char* Limb:{"FootP","FootS","KnuckleS","CurlS","ThumbS","KnuckleP","CurlP","ThumbP","Press","Talon"}){
            auto* Part=Graph.Get(Limb);
            if(!Part)return 2;
            FVector Origin=Part->Pivot;
            if(Limb[0]!='F')Origin=Graph.Get((Part->Id.ends_with("P")||Part->Id=="Talon")?"Talon":"Press")->Pivot;
            FVector Lo(1.e8),Hi(-1.e8);
            for(auto P:Part->Vertices){
                const FVector X=Part->Pivot+FVector(P)-Origin;
                Lo=Lo.ComponentMin(X);Hi=Hi.ComponentMax(X);
            }
            printf("M%d %-10s X%+.3f..%+.3f Y%+.3f..%+.3f Z%+.3f..%+.3f\n",M+1,Limb,Lo.X,Hi.X,Lo.Y,Hi.Y,Lo.Z,Hi.Z);
        }
    }
    printf("blade checks 36 failures %d\n",Errors);
    return Errors?1:0;
}
int Simulate(){
    for(int j=0;j<Num;j++)for(int i=0;i<3;i++)for(int Mode:{0,1}){
        FSounding Run;Run.FrameId=i;Run.BeastId=j;Run.Reset(EWatch::Battle);
        double First=0;int EnemyHits=0;
        for(int k=0;k<120*164&&Run.Playing();k++){
            auto O=Run.Autopilot(Mode==1);auto H=Run.Health;
            Beat(Run,O);if(Run.Health<H){EnemyHits++;if(!First)First=Run.Elapsed;}
        }
        std::printf("M%d K%d auto%d %s %.1fs hp %.1f hull %.1f foe %.1f first %.1f nHit %d knee %d counter %d landed %d/%d/%d\n",
            i+1,j+1,Mode,Run.Page==EWatch::Loss?"loss":Run.Page==EWatch::Victory?"win":"playing",Run.Elapsed,
            Run.Health,Run.Shell,Run.Boss,First,EnemyHits,Run.Physics.Motion.Falls,Run.Parries,Run.Physics.HammerHits,Run.Physics.SwordHits,Run.Physics.RailHits);
    }
    return 0;
}
}

// Distal interpenetration census, excluding the intentional socket overlap.
namespace Hinge{
struct FReport {int pairs=0;double reach=0,offset=0;};
FReport Check(int Beast,const char* Child,FVector Axis,double Angle,double Threshold){
    const auto& Data=*Carapace::Hulls(Beast);
    const auto& B=Data.Bones;int32 I=B.Find(Child),Parent=B.Parent[I];
    const auto& Mobile=Data.Link[I];
    const auto& Fixed=Data.Link[Parent];
    const auto Q=FQuat(Axis.GetSafeNormal(),Angle*Rad);
    const auto Delta=B.Rest[I]-B.Rest[Parent];
    FReport Report;
    for(auto& T:Mobile.Faces){
        FVector M[3]={FVector(Mobile.Positions[T.A]),FVector(Mobile.Positions[T.B]),FVector(Mobile.Positions[T.C])};
        for(auto& v:M)v=Delta+Q.RotateVector(v);
        const auto Lo=M[0].ComponentMin(M[1]).ComponentMin(M[2]);
        const auto Hi=M[0].ComponentMax(M[1]).ComponentMax(M[2]);
        const bool Claw=FString(Child).StartsWith("Hook");
        uint32 Stack[48]={0},N=1;
        while(N>0){
            const uint32 Index=Stack[--N];
            const auto& Box=Fixed.Tree[Index];
            if(Box.Hi.X<Lo.X||Box.Lo.X>Hi.X||Box.Hi.Y<Lo.Y||Box.Lo.Y>Hi.Y||Box.Hi.Z<Lo.Z||Box.Lo.Z>Hi.Z)continue;
            if(!Box.Count){Stack[N++]=Box.Right;Stack[N++]=Index+1;continue;}
            for(uint32 J=Box.Right;J<Box.Right+Box.Count;J++){
                const auto& G=Fixed.Faces[J];
                const FVector A[3]={FVector(Fixed.Positions[G.A]),FVector(Fixed.Positions[G.B]),FVector(Fixed.Positions[G.C])};
                for(int K=0;K<6;K++){
                    const FVector* U=K<3?M:A;const FVector* V=K<3?A:M;
                    const FVector X=U[K%3],D=U[(K+1)%3]-X;
                    double Max=1.00001;
                    if(!Carapace::Intersect(X,D,V[0],V[1],V[2],Max))continue;
                    const FVector Point=X+D*Max-Delta;
                    const double Dist=Claw?Point.Size():Point.X;
                    if(Dist>=Threshold)Report.pairs++;
                    Report.reach=std::max(Report.reach,Dist);
                    Report.offset=std::max(Report.offset,std::abs(Point.Y));
                    break;
                }
            }
        }
    }
    return Report;
}
int Articulation(){
    for(int J=0;J<TrialLab::Num;J++){
        for(const char* Child:{"Maw","HookS","HookP"}){
            bool Claw=FString(Child).StartsWith("Hook");
            if(Claw&&J!=2)continue;
            const FVector Axis=Claw?(Child[4]=='S'?FVector(.68,.51,.51):FVector(-.24,-.92,.30)):FVector(0,-1,0);
            auto start=Claw?-10:-2,end=Claw?6:J==0?18:J==1?11:8;
            const double Cut=Claw?6.:J==0?5.:J==1?6.:4.;
            std::printf("K%d %s cutoff %.1f\n",J+1,Child,Cut);
            for(int K=start;K<=end;K+=K<0?2:1){
                auto R=Check(J,Child,Axis,K,Cut);
                std::printf("%+d°:%d@%.2f ",K,R.pairs,R.reach);
            }
            std::puts("");
        }
    }
    return 0;
}
}

#include "Projection.h"
#include "Interference.h"
#include "ArmamentCheck.h"
#include "AbyssReplay.h"
#include "StrokeProof.h"
#include "SurfCheck.h"
#include "FerryProof.inl"
#include "SurfaceAudit.inl"
#include "BathymetryAudit.inl"
#include "RunAudit.inl"
int main(int argc,char** argv){
    for(int i=0;i<TrialLab::Num;i++)if(!Carapace::Prepare(i))return 2;
    const FString Mode=argc>1?argv[1]:"suite";
    for(int i=0;i<TrialLab::Num;i++)if(Mode==FString::Printf("frame%02d",i+1))return Plate::Run(i,argc>2?argv[2]:"Local/MechanicsCheck");
    for(int i=0;i<TrialLab::Num;i++)if(Mode==FString::Printf("beast%02d",i+1))return Plate::Swimmer(i,argc>2?argv[2]:"Local/MechanicsCheck");
    if(Mode=="runarms"||Mode=="runsweep")return RunAudit::Battle(Mode=="runsweep");
    if(Mode=="runprofile"||Mode=="runtrace")return RunAudit::Suite(Mode=="runtrace");
    if(Mode=="abyssposes")return TrialLab::DumpAbyss(argc>2?argv[2]:"Local/MechanicsCheck");
    if(Mode=="hydro"||Mode=="hydrodetail")return TrialLab::WaterStats(Mode=="hydrodetail");
    if(Mode=="bearing")return TrialLab::GroundTruth();
    if(Mode=="gripsweep")return TrialLab::GripSweep();
    if(Mode=="scalecontacts")return TrialLab::ScaleContacts();
    if(Mode=="rebound")return FerryProof::SecondaryRebound();
    if(Mode=="bedrest"||Mode=="bedrestdetail")return BathymetryAudit::Keel(Mode=="bedrestdetail");
    if(Mode=="bedtangent")return BathymetryAudit::Tangents();
    if(Mode=="bededge")return BathymetryAudit::Edge();
    if(Mode=="envelope")return BathymetryAudit::Envelope();
    if(Mode=="gridcrest")return SurfaceAudit::Check();
    if(Mode=="hullpush")return FerryProof::Press();
    if(Mode=="draft")return FerryProof::Draft();
    if(Mode=="gridfleet")return FerryProof::Convoy(true,true);
    if(Mode=="flotilla"||Mode=="flotilladetail")return FerryProof::Convoy(Mode=="flotilladetail");
    if(Mode=="ferry"||Mode=="ferrydetail")return FerryProof::Ram(Mode=="ferrydetail");
    if(Mode=="crest")return SurfCheck::CrestSweep();
    if(Mode=="wetfall")return SurfCheck::GravityDrop();
    if(Mode=="dive"||Mode=="divedetail")return SurfCheck::Dive(Mode=="divedetail");
    if(Mode=="tripod"||Mode=="tripoddetail")return SurfCheck::Tripod(Mode=="tripoddetail");
    if(Mode=="pairhammer")return StrokeProof::SecondaryContact();
    if(Mode=="waterstrike")return StrokeProof::WaterStance();
    if(Mode=="stroke"||Mode=="strokedetail")return StrokeProof::Inspect(Mode=="strokedetail");
    if(Mode=="maulface")return TrialLab::FaceCheck();
    if(Mode=="maulrange")return SweepFit::Armament(1,true);
    if(Mode=="clear")return SweepFit::Clear();
    if(Mode=="offsets")return SweepFit::Clear(true);
    if(Mode=="support")return SweepFit::Support();
    if(Mode=="cuff")return SweepFit::Cuff();
    if(Mode=="hilt")return SweepFit::Hilt();
    if(Mode=="swordfit")return SweepFit::Sword();
    if(Mode=="recv1"||Mode=="recv2"||Mode=="recv3")return SweepFit::Receiver(Mode[4]-'1');
    if(Mode=="cass1"||Mode=="cass2"||Mode=="cass3")return SweepFit::Cassette(Mode[4]-'1');
    if(Mode=="arms1"||Mode=="arms2"||Mode=="arms3")return SweepFit::Armament(Mode[4]-'1');
    if(Mode=="fit")return SweepFit::Run();
    if(Mode=="fitlower")return SweepFit::Run(-1,false,true,true);
    if(Mode=="fitfree")return SweepFit::Run(-1,false,true);
    if(Mode=="hammerfit")return SweepFit::HammerReach();
    if(Mode=="rotor")return SweepFit::Rotor();
    if(Mode=="quick")return SweepFit::Run(1,true);
    if(Mode=="fit1"||Mode=="fit2"||Mode=="fit3")return SweepFit::Run(Mode[3]-'1');
    if(Mode=="jaws")return Hinge::Articulation();
    if(Mode=="hammerbay")return TrialLab::HammerBay();
    if(Mode=="cleave")return TrialLab::Cleave();
    if(Mode=="hits")return TrialLab::Calibrate();
    if(Mode=="walk")return TrialLab::Walk();
    if(Mode=="pressure")return TrialLab::Pressure();
    if(Mode=="dodge")return TrialLab::Dodge();
    if(Mode=="plant")return TrialLab::Plant();
    if(Mode=="low")return TrialLab::Low();
    if(Mode=="evasion")return TrialLab::Evasion();
    if(Mode=="skate")return TrialLab::Skate();
    if(Mode=="bounds")return TrialLab::Bounds();
    if(Mode=="piers")return TrialLab::Piers();
    if(Mode=="pull")return TrialLab::Pull();
    if(Mode=="clasp")return TrialLab::Clasp();
    if(Mode=="angles")return TrialLab::Angles();
    if(Mode=="gateswing")return TrialLab::GateSwing();
    if(Mode=="tempo")return TrialLab::Tempo();
    if(Mode=="springs")return TrialLab::Springs();
    if(Mode=="salvo")return TrialLab::Salvo();
    if(Mode=="crossfire")return TrialLab::Crossfire();
    if(Mode=="transit")return TrialLab::Transit();
    if(Mode=="bench")return TrialLab::Bench();
    if(Mode=="drops")return TrialLab::Drops();
    if(Mode=="display")return TrialLab::Display();
    if(Mode=="deck")return TrialLab::Deck();
    if(Mode=="settle")return TrialLab::Settle();
    if(Mode=="bottom")return TrialLab::Bottom();
    if(Mode=="shores")return TrialLab::Shores();
    if(Mode=="seaway")return TrialLab::Seaway();
    if(Mode=="edges")return TrialLab::Edges();
    if(Mode=="ai")return TrialLab::Simulate();
    if(Mode!="suite"){std::fprintf(stderr,"Unknown scenario: %s\n",*Mode);return 2;}
    const FString Output="Evidence/Mechanics/Portable";
    return RunSeaTrials(Output)?0:1;
}
