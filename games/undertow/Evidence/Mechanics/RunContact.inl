// -Runner entry. A full-resolution CPU-only test of the render mesh at each actuator.
namespace RunContact
{
    using namespace TrialLab;
    using namespace SweepFit;
    struct Bench {
        FBoneSet Rig;
        std::map<FName,FTree> Trees;
        int Count=0;
        void Load(int Frame){
            if(!Rig.Load(*FString::Printf("m%02d",Frame+1)))throw std::runtime_error("missing rig");
        }
        void Solve(const FSounding& S){
            FArticulation::Rig(Rig,S);S.Engine.Apply(Rig,S);++Count;
        }
        bool Cross(FName A,FName B,bool Detail=false){
            auto* L=Rig.Get(A);auto* R=Rig.Get(B);
            if(!L||!R||!L->Visible||!R->Visible)return false;
            Trees[A].Read(L);Trees[B].Read(R);
            FPair P(Trees[A],Trees[B],Rig.World(L),Rig.World(R),false);
            P.Range=Detail;
            P.Test(0,0);
            if(P.Hits&&Detail)printf(" %s/%s edges %d firstLocal span %.2f %.2f %.2f centre %.2f %.2f %.2f\n",A.c_str(),B.c_str(),P.Hits,
                P.Max.X-P.Min.X,P.Max.Y-P.Min.Y,P.Max.Z-P.Min.Z,.5*(P.Max.X+P.Min.X),.5*(P.Max.Y+P.Min.Y),.5*(P.Max.Z+P.Min.Z));
            return P.Hits>0;
        }
    };
    // Build runtime-compatible trees from the render geometry. Pairs::Cross
    // uses the same segment-triangle predicate as ferry and monster contact.
    struct Shape {
        FDiagnosticPart* Part=nullptr;
        Carapace::FShell Shell;
        FTransform Pose;
        void Prepare(FDiagnosticPart* Mesh){
            Part=Mesh;
            FTree Source;Source.Read(Part);
            auto Point=[](FVector P){return FVector3f{float(P.X),float(P.Y),float(P.Z)};};
            for(auto& Box:Source.Tree)Shell.Tree.push_back({Point(Box.Mid-Box.Half),Point(Box.Mid+Box.Half),
                uint32(Box.Count?Box.Begin:Box.Right),uint32(Box.Count)});
            for(auto& Tri:Source.Faces){
                auto M=uint32(Shell.Positions.size());
                for(auto& V:Tri.V)Shell.Positions.push_back(Point(V));
                Shell.Faces.push_back({M,M+1,M+2});
            }
        }
    };
    struct Clash{
        int Hits=0,First=-1,Last=-1;
        FVector Point;
    };
    struct Grid{
        Bench B;
        std::map<FName,Shape> Hull;
        std::vector<std::pair<Shape*,Shape*>> Queries;
        std::map<FName,Clash> Contact;
        bool Explain=false;
        void ExplainClash(const FSounding& S,int K,const Shape& A,const Shape& B,FBlow& Where){
            if(!Explain)return;
            const auto& P=S.Physics;const auto& R=P.Machine;
            const auto Palm=R.Chest.InverseTransformPosition(R.Palm);
            const auto Fore=R.Chest.InverseTransformPosition(R.Elbow[0].GetLocation());
            const auto Punch=R.Chest.InverseTransformPosition(R.Knuckles);
            const auto Knee=R.Spine.InverseTransformPosition(R.Tibia[0].GetLocation());
            const auto Axis=R.UpperLocal[0].RotateVector(FVector::DownVector);
            const auto Space=A.Pose.InverseTransformPosition(Where.At);
            const auto In=B.Pose.InverseTransformPosition(Where.At);
            printf("%03d %s/%s yaw%.1f u%.1f carried%.1f grip%.2f down%.2f phase%.2f knee%.1f,%.1f,%.1f elbow%.1f,%.1f,%.1f palm%.1f,%.1f,%.1f hit%.1f,%.1f,%.1f arm%.1f roll%.1f local%.1f,%.1f,%.1f v%.1f,%.1f,%.1f\n",K,A.Part->Id.c_str(),B.Part->Id.c_str(),S.Heading,S.PilotV.Size(),S.Extension,P.Motion.GrabReach,P.Motion.Down,S.Sweep,Knee.X,Knee.Y,Knee.Z,Fore.X,Fore.Y,Fore.Z,Palm.X,Palm.Y,Palm.Z,Punch.X,Punch.Y,Punch.Z,std::atan2(Axis.X,-Axis.Z)/Rad,std::asin(Axis.Y)/Rad,Space.X,Space.Y,Space.Z,In.X,In.Y,In.Z);
        }
        Shape* Find(FName Name){
            auto* Piece=B.Rig.Get(Name);
            if(!Piece||Piece->Indices.empty())return nullptr;
            auto& Shape=Hull[Name];if(!Shape.Part)Shape.Prepare(Piece);return &Shape;
        }
        void Test(FName A,FName C){
            auto* L=Find(A);auto* R=Find(C);
            if(L&&R)Queries.emplace_back(L,R);
        }
        void Prepare(int Frame){
            B.Load(Frame);
            std::vector<FName> Limb[2],Leg;
            for(int I=0;I<2;++I){
                const FName S=I?"S":"P";
                for(FName A:{"Hip","Leg","Foot"})Leg.push_back(A+S);
                for(FName A:{"Tool","Curl","Knuckle","Thumb"})Limb[I].push_back(A+S);
                Limb[I].push_back(I?"Press":"Talon");
                Test("Arm"+S,"Rotor"+S); Test("Arm"+S,"Vane"+S);Test("Arm"+S,"Gimbal"+S);
                Test("Head","Rotor"+S);Test("Head","Cap"+S);
            }
            for(int I=0;I<2;++I){
                const FName S=I?"S":"P";
                for(auto A:Limb[I]){
                    for(auto Key:Leg)Test(A,Key);
                    for(auto T:{"Hull","Head","Pelvis"})Test(A,T);
                    for(FName T:{"Cap","Rotor","Gimbal","Vane"})Test(A,T+S);
                    Test(A,I?"ArmP":"ArmS");
                }
            }
            for(auto A:Limb[0])for(auto C:Limb[1])Test(A,C);
            for(FName A:{"LegP","FootP","HipP"})for(FName C:{"LegS","FootS","HipS"})Test(A,C);
            for(FName A:{"Bolt","Fairlead","Winch","Blade","BladeB","BladeC","Breech","Rails","RailB","RailC","Muzzle","Coil0","Coil1","Coil2","Coil3","Coil4"}){
                for(auto C:Leg)Test(A,C);
                for(auto C:Limb[0])if(C!="ToolP"&&(A!="Fairlead"||C!="Talon"))Test(A,C);
                for(auto C:Limb[1])Test(A,C);
                for(auto T:{"Head","ArmP","ArmS","Hull","CapP","Pelvis","RotorP","VaneP"})Test(A,T);
            }
        }
        void Hit(FName Label,int K,FBlow& Point){
            auto& R=Contact[Label];
            if(!R.Hits){R.First=K;R.Point=Point.At;}
            R.Last=K;R.Hits++;
        }
        void Self(const FSounding& S,int K){
            B.Solve(S);
            for(auto& [_,A]:Hull)if(A.Part->Visible)A.Pose=B.Rig.World(A.Part);
            FBlow HitAt;
            for(auto [Left,Right]:Queries){
                auto& A=*Left;auto& C=*Right;
                if(!A.Part->Visible||!C.Part->Visible)continue;
                if(Carapace::Pairs::Cross(A.Shell,A.Pose,C.Shell,C.Pose,0,HitAt)){
                    ExplainClash(S,K,A,C,HitAt);
                    Hit(A.Part->Id+"/"+C.Part->Id,K,HitAt);
                }
            }
        }
        void Edge(const FSounding& S,int K,int Side){
            B.Solve(S);
            const auto& D=Carapace::Harbour(S.Region);
            FBlow HitAt;
            FTransform Dock(FRotator(0.,Side>0?0.:180.,0.),{0.,218.*Side,0.});
            FTransform World(FQuat::Identity,FVector::ZeroVector);
            for(auto& [Name,A]:Hull){
                if(!A.Part->Visible)continue;
                A.Pose=B.Rig.World(A.Part);
                if(Carapace::Pairs::Cross(A.Shell,A.Pose,D.Gate,World,0,HitAt)){
                    if(Name=="BladeC"&&Explain){
                        const auto& M=S.Physics.Machine;
                        auto X=M.Elbow[0].InverseTransformPosition(HitAt.At);
                        const FCarriage Track(S);
                        X.Z-=Track.Third();
                        const auto R=X-FVector(4.+1.02*FMath::Max(0.,-X.Z-32.)/12.,-5.,X.Z);
                        printf("gate sample t%d u%.4f z%.3f chord%.3f split%.3f shift%.2f/%.2f live%.2f angle%.2f\n",K,S.Extension,X.Z,R|FTideFrame::BladeAxis(),R|FTideFrame::BladeNormal(),Track.EdgeReturn,Track.C*Track.BladeStroke,Track.Third(),M.Elbow[0].TransformVectorNoScale(FVector::DownVector).Z);
                    }
                    Hit(Name+"/gate",K,HitAt);
                }
                if(Carapace::Pairs::Cross(A.Shell,A.Pose,D.Shore,S.Region?World:Dock,0,HitAt))Hit(Name+"/dock",K,HitAt);
            }
        }
        int Report(int Frame,int Tool,int Scene){
            if(Contact.empty())return 0;
            for(auto& [Name,R]:Contact)printf("M%d w%d s%02d %s count%d %d..%d first(%.2f,%.2f,%.2f)\n",Frame+1,Tool,Scene,Name.c_str(),R.Hits,R.First,R.Last,R.Point.X,R.Point.Y,R.Point.Z);
            int Result=int(Contact.size());Contact.clear();return Result;
        }
    };
    int Bend(int Frame,bool Detail){
        Grid G;G.Prepare(Frame);G.Explain=Detail;
        int Fail=0,Frames=0,Fast=0,Lines=0;
        double Speed=0.;
        for(int Kit=0;Kit<3;Kit++)for(int Target=0;Target<3;Target++)for(int Side:{-1,1})for(int Aim=0;Aim<2;Aim++){
            FSounding S;
            Set(S,Frame,Target,Aim?203.:128.,Kit,ELeviathan::Recover,22.f);
            S.Locked=Aim==0;
            const double Rate=.05+.044*S.Opt.Sensitivity;
            int Count=0;
            double Angular[4]{},TipRate=0.,LiveRate=0.,FistRate=0.,BodySpeed=0.;
            int When[4]{},TipAt=0,FistAt=0;
            for(int K=0;K<428&&S.Playing();++K){
                FOrder O;
                O.Sprint=K<319;
                O.Dash=K==0;
                O.Forward=K<186?.81f:K<272?.5f:K<326?-.63f:0.f;
                O.Right=K<107?Side*.58f:K<217?-Side*.82f:K<319?Side*.55f:0.f;
                O.Line=K>=105&&K<(Kit==0?235:Kit==1?180:197);
                O.Punch=K==306;
                O.Crouch=K>=337&&K<405;
                if(Aim&&K>=92&&K<241){
                    O.LookX=float(Side*75./(149.*Rate));
                    O.LookY=float((K<165?13.:-19.)/(74.*Rate));
                }
                const auto Old=S.Physics.Machine;
                const auto Anchor=S.Pilot;
                Beat(S,O);
                const auto& Current=S.Physics.Machine;
                for(int N=0;N<4;++N){
                    const int SideIndex=N%2;
                    const FQuat First=N<2?Old.UpperLocal[SideIndex]:Old.LowerLocal[SideIndex];
                    const FQuat Last=N<2?Current.UpperLocal[SideIndex]:Current.LowerLocal[SideIndex];
                    const auto RateHere=First.AngularDistance(Last)*120.;
                    if(RateHere>Angular[N]){Angular[N]=RateHere;When[N]=K;}
                }
                if(Kit==1&&S.Extension>.95f){
                    const auto TipSpeed=(Current.CutTip-Old.CutTip).Size()*120.;
                    if(TipSpeed>TipRate){TipRate=TipSpeed;TipAt=K;}
                    if(Current.SlicePass>0)LiveRate=std::max(LiveRate,TipSpeed);
                }
                const auto FistNow=(Current.Knuckles-Old.Knuckles).Size()*120.;
                if(FistNow>FistRate){FistRate=FistNow;FistAt=K;}
                BodySpeed=std::max(BodySpeed,(S.Pilot-Anchor).Size()*120.);
                ++Count;++Frames;
                G.Self(S,K);
                if(Detail&&((Aim&&Target==0&&Kit==0&&K>310&&K<345)||(!Aim&&Target==1&&Kit==2&&K>=201&&K<220)||(!Aim&&Kit==1&&K>=300&&K<=385))){
                    const auto& P=S.Physics;const auto& M=P.Machine;
                    const auto L=M.Chest.InverseTransformPosition(M.Palm);
                    const auto R=M.Spine.InverseTransformPosition(M.Knuckles);
                    const auto RE=M.Spine.InverseTransformPosition(M.Elbow[1].GetLocation());
                    const auto T=M.Chest.InverseTransformPosition(M.CutTip);
                    const auto Track=FCarriage(S);
                    printf("lever m%dw%ds%d t%d run%.2f wind%.2f slash%.2f r%d b%d p%d hp%.1f buffer%.2f back%.2f kick%.2f palm(%.1f %.1f %.1f) ram(%.1f %.1f %.1f) elbow(%.1f %.1f %.1f) tip(%.1f %.1f %.1f)\n",
                        Frame+1,Kit,60+Target*4+(Side>0?2:0)+Aim,K,P.Motion.Run,S.PunchCycle(),S.Sweep,P.ArmStops,P.BodyStops,P.Motion.HeldPart,S.Health,Track.Buffer,P.RailBack,Track.Recoil,L.X,L.Y,L.Z,R.X,R.Y,R.Z,RE.X,RE.Y,RE.Z,T.X,T.Y,T.Z);
                }
                Speed=std::max(Speed,S.PilotV.Size2D());
                if(S.Physics.Motion.Run>.4f){++Fast;Lines+=int(O.Line);}
            }
            printf("motion m%dw%ds%d upper%.2f@%d %.2f@%d lower%.2f@%d %.2f@%d tip%.2f@%d live%.2f fist%.2f@%d speed%.2f\n",
                Frame+1,Kit,60+Target*4+(Side>0?2:0)+Aim,Angular[0],When[0],Angular[1],When[1],Angular[2],When[2],Angular[3],When[3],TipRate,TipAt,LiveRate,FistRate,FistAt,BodySpeed);
            Fail+=G.Report(Frame,Kit,60+Target*4+(Side>0?2:0)+Aim);
            Fail+=int(Count!=428);
        }
        const bool Good=!Fail&&Frames==15408&&Fast>0&&Lines>0;
        printf("%s M%d moving switches frames%d run%d armed%d peak%.2f failures%d\n",Good?"OK":"FAIL",Frame+1,Frames,Fast,Lines,Speed,Fail);
        return int(!Good);
    }
    int BodyGrid(int Frame,int Inc,bool Scenery,bool Detail=false,int Coast=-1){
        Grid G;G.Prepare(Frame);G.Explain=Detail;
        int Fail=0;
        for(int Tool=0;Tool<3;Tool++)for(int Scene=0;Scene<(Scenery?6:10);Scene++){
            FSounding S;
            const bool Attack=Scene>=5&&Scene<=8;
            const int Beast=Scene<7?0:Scene-6;
            const double Reach=Tool==0?133.:Tool==1?94.:165.;
            if(Scenery)S.Region=Scene/2;
            Set(S,Frame,Attack&&Scene!=9?Beast:1,Attack?Reach+FRunningGear::For(Frame).Cruise*1.5:225.,Tool,ELeviathan::Recover,18.f);
            if(!Attack||Scenery){
                S.Pilot=Scenery?FVector(Scene%2?-253.:0.,(Scene%2?58.:128.)*Coast,0.):FVector(-100.,-55.,0.);
                S.Heading=Scenery?90.f*Coast:0.f;S.Pitch=Scenery?-12.f:0.f;S.Locked=false;
                S.Foe=FVector(250.,-135.,0.);S.FoeYaw=180.f;S.Physics=FDynamics{};S.Physics.Initialize(S);
            }
            int End=Scene==4?662:Scene==0?638:432;
            if(Scenery)End=492;
            int Hits=0;double Closest=0.;
            for(int K=0;K<End;++K){
                FOrder O;O.Dash=!K;O.Sprint=true;O.Forward=1.f;
                if(Scenery){O.Line=(K>=213&&K<329);O.Punch=K==134||K==406;}
                else if(Scene==0){
                    O.Forward=K<195?1.f:K>=408&&K<540?-1.f:0.f;
                    O.Right=K>=195&&K<408?(K<304?1.f:-1.f):0.f;
                }else if(Scene==1){
                    if(K>=93&&K<252)O.LookX=138.f/(159*(.05f+.044f*S.Opt.Sensitivity));
                    if(K>=266)O.Forward=-1.f;
                }else if(Scene==2){
                    O.Anchor=K>=187&&K<266;O.Punch=K==215;O.Crouch=K>=305;
                }else if(Scene==3){
                    if(K==115)O.Want=(Tool+1)%3;
                    if(K==244)O.Want=(Tool+2)%3;
                }else if(Scene==4){
                    if(K==161||K==201||K==246)S.Receive(26.f);
                    if(K==308)O.Dash=true;
                }else if(Scene==5){O.Punch=K==154||K==250;O.Forward=K<270?1.f:0.f;}
                else if(Scene==9){O.Crouch=K>34;O.Forward=K<56?1.f:0.f;O.Line=K>=143&&K<263;}
                else{O.Line=K>=134&&K<(Tool==1?201:Tool==2?214:308);O.Forward=K<270?1.f:0.f;}
                Beat(S,O);
                Closest=std::max(Closest,std::abs(S.Pilot.Y));
                for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Crash&&(Cue.Surface==ContactSurface::Shore||Cue.Surface==ContactSurface::Gate))Hits++;
                if(K%Inc)continue;
                if(Scenery)G.Edge(S,K,Coast);
                else G.Self(S,K);
            }
            if(Scenery)printf("M%d w%d s%d maxY %.2f impacts %d\n",Frame+1,Tool,Scene,Closest,Hits);
            Fail+=G.Report(Frame,Tool,Scene);
            fflush(stdout);
        }
        printf("M%d %s poses %d pair-cases %d\n",Frame+1,Scenery?"shore":"self",G.B.Count,Fail);
        return Fail>0;
    }
    int Mount(int Frame,bool Full,bool Verbose=false){
        Grid G;G.Prepare(Frame);
        int Fail=0;
        for(int Mode=0;Mode<(Full?5:2);++Mode){
            for(int J=0;J<(Mode<2?1:3);++J){
                FSounding S;Set(S,Frame,J,Mode<2?174.:50.,0);
                auto& P=S.Physics;
                int Missing=0,First=0,Worst=0;
                double Travel=0.,Error=0.,Twist=0.,Rate=0.,Turn=0.;
                for(int K=0;K<(Mode<2?218:271);++K){
                    const auto Last=P.Machine;
                    FOrder O;
                    O.Anchor=Mode==0&&K>=20&&K<145;
                    O.Grab=Mode>0&&(K==2||(Mode==2&&K==83));
                    O.Forward=Mode==3&&K>71&&K<208?-1.f:0.f;
                    O.Right=Mode==4&&K>71&&K<208?1.f:0.f;
                    Beat(S,O);G.Self(S,K);
                    if(Verbose&&Frame==2&&Mode==4&&J==2&&K>=154&&K<250&&K%4==0){
                        auto& Mesh=G.Hull["HipP"];auto& Bracer=G.Hull["ToolP"];
                        auto Keep=P.Machine;
                        FBlow At;
                        const auto& M=P.Motion;
                        double Positive=99.,Negative=-99.,Right=99.,Left=-99.;
                        for(int D:{1,-1})for(int T=0;T<=49;T+=2){
                            P.Machine=Keep;
                            TideGrip::Swivel(P.Machine,S,T*D);
                            if(Carapace::Pairs::Cross(Mesh.Shell,Mesh.Pose,Bracer.Shell,P.Machine.Elbow[0],0,At))continue;
                            if(D>0&&Positive==99.)Positive=T;
                            if(D<0&&Negative==-99.)Negative=-T;
                            using namespace Carapace::Pressure;
                            FBody H,B;H.Driver(S);B.Creature(S);FTouch Check;
                            if(!Intersects(H,B,FVector::ZeroVector,Check)){
                                if(D>0)Right=T;else Left=-T;break;
                            }
                        }
                        P.Machine=Keep;
                        auto Delta=Keep.Spine.InverseTransformPosition(Keep.Elbow[0].GetLocation());
                        printf("CROSS %03d grip%.2f bias%.1f roll%.1f side%.2f loc%.1f,%.1f,%.1f hip%.0f/%.0f safe%.0f/%.0f\n",K,M.GripTime,M.GripTrim,M.GripRoll,M.SideCut,Delta.X,Delta.Y,Delta.Z,Positive,Negative,Right,Left);
                    }
                    const auto& R=P.Machine;
                    FBlow At;
                    auto& Arm=G.Hull["ToolP"];auto& Hand=G.Hull["Talon"];
                    if(!Carapace::Pairs::Cross(Arm.Shell,Arm.Pose,Hand.Shell,Hand.Pose,0,At)){
                        if(!Missing)First=K;
                        Missing++;
                    }
                    Twist=std::max(Twist,R.LeftHand.GetRotation().AngularDistance(R.Elbow[0].GetRotation())/Rad);
                    Travel=std::max(Travel,FCarriage(S).Stow());
                    Error=std::max(Error,ActionTrials::PinDrift(S));
                    const auto Speed=std::max(R.Elbow[0].GetRotation().AngularDistance(Last.Elbow[0].GetRotation()),R.Shoulder[0].GetRotation().AngularDistance(Last.Shoulder[0].GetRotation()))/Tick;
                    if(Speed>Rate){Rate=Speed;Worst=K;}
                    if(Verbose&&Mode>=2&&(Speed>10.1||(Frame==0&&Mode==2&&J==0&&K>=109&&K<=119))){
                        const auto& M=P.Motion;
                        const auto Arm=R.Shoulder[0];const auto Sleeve=R.Elbow[0];
                        const auto Roll=R.LeftHand.GetRotation().AngularDistance(Last.LeftHand.GetRotation())/Tick;
                        const auto A=Arm.GetRotation().AngularDistance(Last.Shoulder[0].GetRotation())/Tick;
                        const auto B=Sleeve.GetRotation().AngularDistance(Last.Elbow[0].GetRotation())/Tick;
                        const double Gap=M.HeldPart<0?0.:(R.LeftHand.TransformPosition(M.HandContact)-P.Animal.Point(M.HeldPart,M.Grip)).Size();
                        printf("RATE m%dk%d mode%d t%d grip%d gap%.3f arm%.2f tool%.2f hand%.2f trim%.1f roll%.1f corr%.2f span%.2f\n",Frame+1,J+1,Mode,K,M.HeldPart,Gap,A,B,Roll,M.GripTrim,M.GripRoll,(P.PilotCorrection-P.AnimalCorrection).Size(),(Arm.GetLocation()-R.LeftHand.GetLocation()).Size());
                    }
                    Turn=std::max(Turn,R.Chest.GetRotation().AngularDistance(Last.Chest.GetRotation())/Tick);
                }
                printf("M%d K%d mode%d stow%.1f drift%.4f miss%d@%d bend%.2f peak%.2f@%d chest%.2f\n",Frame+1,J+1,Mode,Travel,Error,Missing,First,Twist,Rate,Worst,Turn);
                Fail+=G.Report(Frame,0,10*Mode+J);
                Fail+=Missing||Error>.0001;
                fflush(stdout);
            }
        }
        return Fail>0;
    }
    int Crest(bool Detail){
        Grid G;G.Prepare(1);G.Explain=Detail;
        int Fail=0;
        for(int D:{46,54,58,62,73,87,99,108,126,142}){
            FSounding S;Set(S,1,0,D,1);
            double Face=0,Lever=0,Down=0;
            int When=0;
            for(int K=0;K<280;++K){
                FOrder O;O.Line=K<117;Beat(S,O);
                if(K%3==0)G.Self(S,K);
                if(S.Hits&&!When){
                    Lever=S.Physics.LastDamage.Lever;
                    Down=-S.Physics.Machine.HammerAxis.Z;
                    const auto Local=S.Physics.Machine.Elbow[0].InverseTransformPosition(S.Physics.LastDamage.At);
                    Face=-((Local-FTideMelee::HammerOffset())|FTideFrame::BladeAxis());
                    When=K;
                }
            }
            printf("reach%d tick%d face%.2f lever%.2f down%.2f damage%.1f\n",D,When,Face,Lever,Down,S.BossMax-S.Boss);
            Fail+=G.Report(1,1,D);fflush(stdout);
        }
        return Fail>0;
    }
    // Stress the two arms together during real movement. Test continuity from
    // the actual four exported sleeve intervals rather than just pivot travel.
    int Hardware(int Frame,bool Verbose){
        Grid G;G.Prepare(Frame);G.Explain=Verbose;
        int Fail=0;
        for(int Scene=0;Scene<15;++Scene){
            const int Kind=Scene/3,Beast=Scene%3;
            const bool Fire=Kind<=2;
            const double Range=Kind==0?168.:Kind==1?78.:Kind==2?202.:Kind==3?57.:86.+FRunningGear::For(Frame).Cruise*1.5;
            FSounding S;ActionTrials::Setup(S,Frame,Beast,Range,Fire?2:0);
            auto& P=S.Physics;
            double MaxGap=-99.,Speed=0.,Reach=0.,Slip=0.,Error=0.,Slide=0.,Velocity=0.,KneeRate=0.;
            double SettledPress=0.,SettledBoot=0.,SettledMuzzle=0.;
            int BootAt=0,PressAt=0,BarrelAt=0;
            int Checked=0,Fired=0,Start=0,Hit=-1,Blocked=0,SlipFrame=0,PeakAt=0;
            std::string Joint;
            for(int I=0;I<372;++I){
                FOrder O;
                if(Kind==0){
                    O.Line=I<103;
                }else if(Kind==1){
                    O.Crouch=I<153;O.Line=I>=18&&I<107;
                    O.Anchor=I>=178&&I<206;
                    O.Right=I>=222&&I<280?-1.f:0.f;O.Dash=I==222;
                }else if(Kind==2){
                    O.Dash=I==0;O.Forward=I<278?1.f:0.f;O.Sprint=true;
                    O.Line=I>=134&&I<214;O.Punch=I==242;O.Want=I==284?0:-1;
                }else if(Kind==3){
                    O.Charge=I<107;
                }else{
                    O.Dash=!I||(Hit>0&&I==Hit+5);
                    O.Forward=Hit<0?1.f:0.f;O.Sprint=Hit<0;O.Punch=I==154;
                    O.Right=Hit>0&&I<Hit+100?1.f:0.f;
                }
                const FMachine Old=P.Machine;
                const bool Down[]={P.Feet[0].Down(),P.Feet[1].Down()};
                ActionTrials::Step(S,O);
                G.Self(S,I);
                const auto& M=P.Machine;
                if(Verbose&&Frame==1&&((Scene==7&&I>=278&&I<=336)||(Scene==10&&I>=120&&I<220))&&!(I%3)){
                    const int Arm=Scene==7?0:1;
                    const auto H=M.Chest.GetRotation().Inverse();
                    const auto U=H.RotateVector(M.Shoulder[Arm].TransformVectorNoScale(FVector::DownVector));
                    const auto L=H.RotateVector(M.Elbow[Arm].TransformVectorNoScale(FVector::DownVector));
                    const auto F=M.Spine.InverseTransformPosition(M.Knuckles);
                    auto Point=[](FVector V){return std::atan2(V.X,-V.Z)/Rad;};
                    printf("STATE scene%d t%d step%d recoil%.2f trigger%.2f shot%.2f gun%d aim%.2f U%.1f/%.1f L%.1f/%.1f fist%.1f,%.1f,%.1f\n",Scene,I,P.ContactSteps,S.Recoil,P.Trigger,FCarriage(S).Recoil,S.Left,S.Extension,Point(U),std::asin(U.Y)/Rad,Point(L),std::asin(L.Y)/Rad,F.X,F.Y,F.Z);
                }
                const double Pin=ActionTrials::PinDrift(S);
                if(Pin>Error){Error=Pin;PeakAt=I;}
                if(P.Obstructed)++Blocked;
                if(S.Hits&&Hit<0)Hit=I;
                const double PalmSpeed=(M.Knuckles-Old.Knuckles).Size()/Tick;
                Speed=std::max(Speed,PalmSpeed);
                if(I>0&&PalmSpeed>SettledPress){SettledPress=PalmSpeed;PressAt=I;}
                for(int L=0;L<2;++L){
                    const double Rate=Old.Tibia[L].GetRotation().AngularDistance(M.Tibia[L].GetRotation())/Tick;
                    KneeRate=std::max(KneeRate,Rate);
                    if(!P.Feet[L].Down()||!Down[L])continue;
                    const double Skid=(Old.Ankle[L].GetLocation()-M.Ankle[L].GetLocation()).Size();
                    if(Skid>Slip){Slip=Skid;SlipFrame=I;}
                    if(I>0&&Skid>SettledBoot){SettledBoot=Skid;BootAt=I;}
                }
                for(auto& C:S.Cues)if(C.Kind==EBeat::Discharge){
                    Fired++;Start=I;Slide=std::max(Slide,(C.At-M.Port(Frame,C.Tube)).Size());
                }
                if(S.Left!=2)continue;
                auto& End=G.Hull.at("Muzzle");
                if(!End.Part->Visible)continue;
                ++Checked;
                const double BarrelSpeed=(M.Muzzle-Old.Muzzle).Size()/Tick;
                Velocity=std::max(Velocity,BarrelSpeed);
                if(I>0&&BarrelSpeed>SettledMuzzle){SettledMuzzle=BarrelSpeed;BarrelAt=I;}
                Reach=std::max(Reach,(End.Pose.TransformPosition(FVector(0,0,-8.))-M.Muzzle).Size());
                Shape* Last=nullptr;
                for(auto Name:{"Breech","Rails","RailB","RailC","Muzzle"}){
                    auto It=G.Hull.find(Name);
                    if(It==G.Hull.end()||!It->second.Part->Visible)continue;
                    auto& A=It->second;
                    if(Last){
                        const FVector Out=Last->Pose.TransformPosition(FVector(0,0,Last->Shell.Tree[0].Lo.Z));
                        const FVector In=A.Pose.TransformPosition(FVector(0,0,A.Shell.Tree[0].Hi.Z));
                        const double Gap=(In-Out)|M.Bore;
                        if(Gap>MaxGap){MaxGap=Gap;Joint=std::string(Last->Part->Id)+"/"+Name;}
                    }
                    Last=&A;
                }
            }
            Fail+=G.Report(Frame,2,Scene);
            bool Problem=Error>.0001||Slide>.0001||Reach>.0001||MaxGap>.001||
                (Kind==0&&Fired!=FMachine::Ports(Frame))||(Fire&&Checked<1);
            printf("%s M%d case%02d K%d shots%d@%d checked%d blocked%d hit%d gap%.4f %s muzzle%.6f bore%.6f pin%.6f@%d press%.1f barrel%.1f knee%.2f slide%.4f@%d\n",
                Problem?"FAIL":"TEST",Frame+1,Scene,Beast+1,Fired,Start,Checked,Blocked,Hit,MaxGap,Joint.c_str(),Reach,Slide,Error,PeakAt,Speed,Velocity,KneeRate,Slip,SlipFrame);
            printf("M%d case%02d t1+ press%.2f@%d barrel%.2f@%d slide%.4f@%d\n",
                Frame+1,Scene,SettledPress,PressAt,SettledMuzzle,BarrelAt,SettledBoot,BootAt);
            Fail+=Problem;fflush(stdout);
        }
        printf("M%d hardware poses %d problems %d\n",Frame+1,G.B.Count,Fail);
        return Fail>0;
    }
    int Pelvis(){
        Grid G;G.Prepare(1);
        auto& A=G.Hull["HipP"];auto& C=G.Hull["HipS"];
        int Fail=0;
        for(int Start:{0,1,2,3}){
            FSounding S;Set(S,1,1,225.,1);S.Physics.Next=Start%2;
            S.Pilot={-100.,-55.,0.};S.Heading=0;S.Locked=false;
            S.Foe={250.,-135.,0.};S.FoeYaw=180.f;S.Physics.Initialize(S);
            int Count[17]={};double Max=0.;
            for(int K=0;K<650;K++){
                FOrder O;O.Dash=!K&&Start<2;O.Sprint=O.Forward=Start<2;
                if(K==161||K==201||K==246)S.Receive(26.f);
                if(K==308)O.Dash=true;
                Beat(S,O);
                const auto& M=S.Physics.Machine;
                const double Phase=S.Physics.Motion.Down;
                if(Phase<.05)continue;
                for(int I=0;I<17;I++){
                    const double Angle=(I-8)*5.*Rad*FMath::SmoothStep(.15,.64,Phase);
                    const auto Pose=[&](int N){
                        const auto& T=M.Femur[N];
                        const FVector Axis=(M.Tibia[N].GetLocation()-T.GetLocation()).GetSafeNormal();
                        return FTransform(FQuat(Axis,N?-Angle:Angle)*T.GetRotation(),T.GetLocation());
                    };
                    FBlow Point;
                    if(Carapace::Pairs::Cross(A.Shell,Pose(0),C.Shell,Pose(1),0,Point)){
                        ++Count[I];if(I==8)Max=std::max(Max,Phase);
                    }
                }
            }
            printf("s%d down%.2f",Start,Max);for(int I=0;I<17;++I)printf(" %d",Count[I]);printf("\n");
            Fail+=Count[8];
        }
        return Fail>0;
    }
    int MaulDucts(){
        Bench Test;Test.Load(1);
        for(int Creature=0;Creature<3;++Creature){
            FSounding S;
            Set(S,1,Creature,94.+FRunningGear::For(1).Cruise*1.5,1,ELeviathan::Recover,18.f);
            for(int K=0;K<356;++K){
                FOrder O;O.Dash=!K;O.Sprint=true;O.Forward=K<270?1.f:0.f;O.Line=K>=134&&K<201;
                Beat(S,O);Test.Solve(S);
                if(!Test.Cross("ArmP","RotorP")&&!Test.Cross("ToolP","CapP"))continue;
                const auto& Hinge=Test.Rig.Get("CapP")->Relative;
                const auto Lift=Hinge.GetRotation().Rotator();
                const auto Axis=Test.Rig.Get("ArmP")->Relative.TransformVectorNoScale(FVector::DownVector);
                const double Carry=std::atan2(Axis.X,-Axis.Z)/Rad,Roll=std::asin(Axis.Y)/Rad;
                printf("M02 K%d t%d swing%.3f carry%.2f roll%.2f shroud%.2f:%.2f",Creature+1,K,S.Sweep,Carry,Roll,Lift.Pitch,Lift.Roll);
                for(int Twist:{-12,-10,-5,0,5,10,15}){
                    int Min=99;
                    for(int Add=0;Add<=30;Add++){
                        Test.Rig.Pose("CapP",FRotator(Lift.Pitch+Add,0.,Lift.Roll+Twist));
                        if(Test.Cross("ArmP","RotorP")||Test.Cross("ToolP","CapP")||Test.Cross("ToolP","RotorP"))continue;
                        if(Test.Cross("Head","RotorP")||Test.Cross("Head","CapP"))continue;
                        Min=Add;break;
                    }
                    printf(" %02d",Min);
                }
                printf("\n");
            }
        }
        return 0;
    }
    int Shoulder(bool Study,bool Curve=false){
        Bench B;B.Load(1);
        FSounding S;Set(S,1,1,50.,0);
        int Steps=0;
        for(int K=0;K<240;++K){
            FOrder O;O.Grab=K==2||K==83;Beat(S,O);
            B.Solve(S);
            const auto& Arm=B.Rig.Get("ArmP")->Relative;
            const auto Axis=Arm.TransformVectorNoScale(FVector::DownVector);
            const auto Aim=B.Rig.Get("ToolP")->Relative.TransformVectorNoScale(FVector::DownVector);
            const double Carry=std::atan2(Axis.X,-Axis.Z)/Rad;
            const double Roll=std::asin(Axis.Y)/Rad;
            const auto Tilt=B.Rig.Get("CapP")->Relative.TransformVectorNoScale(FVector::DownVector);
            const double Native=std::atan2(Tilt.X,-Tilt.Z)/Rad;
            const bool ArmHit=B.Cross("ArmP","RotorP"),ToolHit=B.Cross("ToolP","CapP");
            const double Elbow=std::acos(std::clamp(-Aim.Z,-1.,1.))/Rad;
            if(ArmHit||ToolHit)++Steps;
            if(Curve&&K%6==0&&K>=24&&K<=150){
                printf("t%03d roll%5.1f pitch%5.1f hood%5.1f",K,Roll,Carry,Native);
                for(double Twist:{-45.,-30.,-20.,-10.,0.,5.,10.,15.,20.,30.,45.,55.}){
                    int Min=99;
                    for(int Add=0;Add<=40;Add+=5){
                        B.Rig.Pose("CapP",FRotator(Native+Add,0,Twist));
                        if(B.Cross("ArmP","RotorP")||B.Cross("ToolP","CapP")||B.Cross("ToolP","RotorP"))continue;
                        if(B.Cross("Head","RotorP")||B.Cross("Head","CapP"))continue;
                        Min=Add;
                        break;
                    }
                    printf(" %02d",Min);
                }
                printf("\n");
            }
            if(Study&&K%4==0&&K<180){
                printf("t%03d held%2d roll%5.1f pitch%5.1f elbow%5.1f lift%4.1f arm%d tool%d",K,S.Physics.Motion.HeldPart,Roll,Carry,Elbow,Native,ArmHit,ToolHit);
                for(double Add:{-20.,-10.,0.,5.,10.,15.,20.,30.,40.,50.,65.}){
                    B.Rig.Pose("CapP",FRotator(Native+Add,0,0));
                    const int Mask=B.Cross("ArmP","RotorP")+2*B.Cross("ToolP","CapP")+4*B.Cross("ToolP","RotorP");
                    printf(" %d",Mask);
                }
                printf("\n");
            }
        }
        printf("grip clips %d/%d\n",Steps,B.Count);return Steps>0;
    }
    int Bolt(){
        Bench B;B.Load(2);
        FSounding S;Set(S,2,2,57.,0);
        int Steps=0;
        for(int K=0;K<302;++K){
            FOrder O;O.Crouch=K<202;O.Line=K>=74&&K<185;Beat(S,O);B.Solve(S);
            const auto& A=S.Physics;
            const auto& L=A.Line;
            const auto& E=A.Machine.Elbow[0];
            const auto Local=E.InverseTransformPosition(B.Rig.Point("Bolt"));
            const auto Axis=B.Rig.World(B.Rig.Get("Bolt")).TransformVectorNoScale(FVector::DownVector);
            const auto Relative=E.GetRotation().UnrotateVector(Axis);
            const bool Touch=B.Cross("Bolt","CurlP",true)||B.Cross("Bolt","KnuckleP",true)||B.Cross("Bolt","ThumbP",true)||B.Cross("Bolt","Talon",true);
            Steps+=Touch;
            if(Touch||K>=149&&K<=160)printf("t%03d attached%d live%d return%.2f hook d%.2f bolt %.2f %.2f %.2f dir %.2f %.2f %.2f hit%d\n",
                K,S.Linked,L.Live,L.Return,(L.Hook-A.Machine.Socket).Size(),Local.X,Local.Y,Local.Z,Relative.X,Relative.Y,Relative.Z,Touch);
        }
        printf("bolt clips %d/%d\n",Steps,B.Count);return Steps>0;
    }
}
int GateWitness(){
    for(int J=0;J<3;++J)if(!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    int Failed=0;
    for(int Id=0;Id<3;++Id){
        FSounding S;S.Region=Id;
        ActionTrials::Setup(S,Id,0,116.,1);
        S.Pilot={-253.,94.,0.};S.Heading=90.f;S.Foe={-253.,210.,0.};S.FoeYaw=-90.f;
        auto& P=S.Physics;
        P=FDynamics{};P.Initialize(S);
        RunContact::Grid Rig;Rig.Prepare(Id);Rig.Explain=true;
        int Blocked=0,Gate=0;
        double Reach=1.;
        for(int I=0;I<376;++I){
            FOrder O;O.Line=I<117;
            const bool Wait=P.BladeBlocked;
            int Hits=P.SwordHits,Shore=P.WallHits;
            ActionTrials::Step(S,O);
            Rig.Edge(S,I,1);
            const auto& Animal=P.Animal;
            const auto& Shell=*Carapace::Hulls(Animal.Variant);
            const FTransform World(FQuat::Identity,FVector::ZeroVector);
            if(I%8==0||(Hits!=P.SwordHits)){
                FBlow Point;
                for(int L=0;L<Animal.Num;++L)
                    if(Carapace::Pairs::Cross(Shell.Link[L],Animal.Link[L],Carapace::Harbour(Id).Gate,World,L,Point)){
                        printf("M%d t%d obstruction %s gate(%.3f,%.3f,%.3f)\n",Id+1,I,Animal.Bind->Id[L],Point.At.X,Point.At.Y,Point.At.Z);
                        break;
                    }
            }
            if(P.BladeBlocked){++Blocked;Reach=std::min(Reach,double(S.Extension));S.Cut=false;}
            const auto& M=P.Machine;
            const auto& At=P.LastContact.At;
            if(Wait!=P.BladeBlocked||Hits!=P.SwordHits||Shore!=P.WallHits||I%8==0&&S.Sweep>0.){
                printf("M%d t%d block%d extend%.3f swing%.3f charged%.3f phase%d pos(%.1f,%.1f) enemy(%.1f,%.1f) hand(%.1f,%.1f,%.1f) pole(%.1f,%.1f,%.1f) at(%.1f,%.1f,%.1f) hits%d shore%d hp%.1f\n",Id+1,I,int(P.BladeBlocked),S.Extension,S.Sweep,S.Force,int(M.SlicePass),S.Pilot.X,S.Pilot.Y,S.Foe.X,S.Foe.Y,M.CutRoot.X,M.CutRoot.Y,M.CutRoot.Z,M.CutTip.X,M.CutTip.Y,M.CutTip.Z,At.X,At.Y,At.Z,P.SwordHits,P.WallHits,S.Boss);
            }
            for(const auto& E:S.Cues){
                if(E.Kind==EBeat::Crash&&E.Surface==ContactSurface::Gate)++Gate;
                if(E.Surface>0)printf("M%d t%d cue%d site%d (%.1f,%.1f,%.1f)\n",Id+1,I,int(E.Kind),E.Surface,E.At.X,E.At.Y,E.At.Z);
            }
        }
        const int Cross=Rig.Report(Id,1,50);
        const bool Good=!Cross&&Blocked>35&&Gate==1&&P.SwordHits==0&&S.Hits==0&&S.Slashes==1&&S.Sweep==0.f&&!P.BladeBlocked&&S.Extension>.99f&&Reach<.35&&S.Boss==S.BossMax;
        printf("%s M%d gate%d hits%d sword%d slices%d swipe%.3f block%d final%d reach%.3f ext%.3f hp%.2f\n",Good?"OK":"FAIL",Id+1,Gate,S.Hits,P.SwordHits,S.Slashes,S.Sweep,Blocked,int(P.BladeBlocked),Reach,S.Extension,S.BossMax-S.Boss);
        Failed+=!Good;
    }
    return Failed!=0;
}
int main(int argc,char** argv){
    for(int i=0;i<3;++i)if(!Carapace::Prepare(i))return 2;
    const std::string Mode=argc>1?argv[1]:"shoulder";
    if(Mode=="shoulder"||Mode=="shoulderstudy")return RunContact::Shoulder(Mode=="shoulderstudy");
    if(Mode=="crestjury"||Mode=="crestdetail")return RunContact::Crest(Mode=="crestdetail");
    if(Mode=="gatefit")return GateWitness();
    if(Mode=="fullbend"||Mode=="fulltrace"){
        int Fail=0;
        for(int I=0;I<3;++I)Fail+=RunContact::Bend(I,Mode=="fulltrace");
        return Fail?1:0;
    }
    if(Mode=="maulset"){
        for(int J=0;J<3;++J)if(!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
        int Fail=0;
        auto Check=[&](bool Pass,const char* What,const FString& Info){printf("%s %s  %s\n",Pass?"PASS":"FAIL",What,*Info);Fail+=!Pass;};
        ActionTrials::ImpactTransfer(Check);
        ActionTrials::HammerReach(Check);
        ActionTrials::OtherHammerTarget(Check);
        ActionTrials::BlockedBlade(1,Check);
        for(int J=0;J<3;J++)ActionTrials::CuttingPaths(1,J,Check);
        const int Self=RunContact::BodyGrid(1,1,false);
        return (Fail||Self)?1:0;
    }
    if(Mode=="maulducts")return RunContact::MaulDucts();
    if(Mode=="balance"){
        for(int I=0;I<3;I++)if(!Carapace::PrepareMachine(I)||!Carapace::PrepareHarbour(I))return 2;
        int Fail=0;
        auto Check=[&](bool Pass,const char* What,const FString& Info){printf("%s %s  %s\n",Pass?"PASS":"FAIL",What,*Info);Fail+=!Pass;};
        ActionTrials::ImpactTransfer(Check);
        for(int Frame=0;Frame<3;++Frame){
            int Count=0;
            for(int Turn=0;Turn<16;++Turn)for(int Sign:{-1,1}){
                FSounding S;ActionTrials::Setup(S,Frame,0,208.,0);
                S.Heading=Turn*22.5f;
                S.Foe=S.Pilot+S.Forward()*208.;
                S.Physics.Initialize(S);
                const FVector Front=S.Forward(),Right=FVector::UpVector^Front;
                for(const double Lateral:{.5,-.02,-.04,0.,.04}){
                    auto& P=S.Physics;
                    P.LastContact.Surface=0;
                    P.LastContact.At=S.Pilot+Front*11.+Right*(Lateral*Sign);
                    S.Receive(3.f);
                    const int Expected=(Lateral==-.04||Lateral==0.)?-Sign:Sign;
                    if(P.Motion.HitSide==(Expected>0?1:0)&&P.Motion.ImpactSide==Expected)Count++;
                }
            }
            Check(Count==160,"Midsill carry and 4 cm reversal",FString::Printf("M%d %d/160",Frame+1,Count));
        }
        return Fail?1:0;
    }
    if(Mode=="hips")return RunContact::Pelvis();
    if(Mode=="curve")return RunContact::Shoulder(false,true);
    for(int I=0;I<3;++I){
        const auto D=std::to_string(I+1);
        if(Mode=="mount"+D||Mode=="stow"+D)return RunContact::Mount(I,Mode=="mount"+D);
        if(Mode=="hardware"+D||Mode=="hwdetail"+D)return RunContact::Hardware(I,Mode=="hwdetail"+D);
        if(Mode=="bend"+D||Mode=="benddetail"+D)return RunContact::Bend(I,Mode=="benddetail"+D);
        if(Mode=="north"+D)return RunContact::BodyGrid(I,1,true,false,1);
        if(Mode=="wrist"+D)return RunContact::Mount(I,true,true);
        if(Mode=="detail"+D)return RunContact::BodyGrid(I,7,false,true);
        if(Mode=="detailfull"+D)return RunContact::BodyGrid(I,1,false,true);
        if(Mode=="self"+D||Mode=="exact"+D)return RunContact::BodyGrid(I,Mode=="self"+D?7:1,false);
        if(Mode=="pier"+D||Mode=="coast"+D)return RunContact::BodyGrid(I,Mode=="pier"+D?6:1,true);
    }
    if(Mode=="bolt")return RunContact::Bolt();
    return SharedDiagnosticsMain(argc,argv);
}
