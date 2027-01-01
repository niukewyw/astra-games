// A world matrix is row-major 3x4, absolute metres. Multiply local [X,Y,Z,1].
// Every matrix uses the pose handed to the renderer, including foot planting.
namespace TrialLab
{
int DumpAbyss(const char* Folder)
{
    std::ofstream Csv(std::string(Folder)+"/AbyssPose.csv");
    if(!Csv)return 4;
    Csv.precision(10);
    Csv<<"beast,move,tick,ratio,depth,part,seaAtPivot,m00,m01,m02,m03,m10,m11,m12,m13,m20,m21,m22,m23\n";
    int Rows=0;
    using L=ELeviathan;
    for(int B=0;B<3;B++){
        const auto& D=FAbyssProfile::For(B);
        struct Cue{L Act;const char* Label;float Span;int Side;};
        const Cue Events[]={{L::Recover,"rest",2.4f,0},{L::Hunt,"stride",2.4f,0},{L::Bite,"bite",D.Windup,0},
            {L::Rake,"rakeS",D.Swipe,0},{L::Rake,"rakeP",D.Swipe,1},{L::Ring,"ring",D.Howl,0},
            {L::Plunge,"dive",1.6f,0},{L::Breach,"breach",D.Breach,0},{L::Exposed,"stunned",D.Exposed,0},
            {L::Sunk,"sunk",3.1f,0}};
        for(auto Act:Events){
            FSounding S;Set(S,0,B,Act.Act==L::Hunt?136.:62.,0,Act.Act,Act.Span);S.Pattern=Act.Side;
            auto& P=S.Physics;
            if(Act.Act==L::Breach){P.Depth=-33.f;P.Animal.Solve(S);}
            for(int K=0;K<=480&&S.Move==Act.Act;K++){
                if(K%6==0){
                    const auto& A=P.Animal;
                    for(int I=0;I<A.Num;I++){
                        const auto& T=A.Link[I];
                        const auto X=T.TransformVectorNoScale({1,0,0}),Y=T.TransformVectorNoScale({0,1,0}),Z=T.TransformVectorNoScale({0,0,1}),R=T.GetLocation();
                        Csv<<"K0"<<B+1<<','<<Act.Label<<','<<K<<','<<S.MoveRatio()<<','<<P.Depth<<','<<A.Id[I]<<','<<OceanState::Height(S,R,false)
                           <<','<<X.X<<','<<Y.X<<','<<Z.X<<','<<R.X<<','<<X.Y<<','<<Y.Y<<','<<Z.Y<<','<<R.Y<<','<<X.Z<<','<<Y.Z<<','<<Z.Z<<','<<R.Z<<"\n";
                        ++Rows;
                    }
                }
                Beat(S);
            }
        }
    }
    std::printf("world transform rows: %d\n",Rows);
    return Csv?0:7;
}
int FaceCheck(){
    int Failed=0;
    for(int Range:{46,50,54,58,62,66,70,74,78,82,86,92,100,106}){
        FSounding S;Set(S,1,0,Range,1);
        double Leverage=0.,Hi=0.,Lo=100.,Direction=0.,Axis=0.,Hit=0.,Depth=0.,Peak=0.,Wrist=0.;
        int Fouls=0,First=-1;
        for(int I=0;I<340;++I){
            FOrder O;O.Line=I<117;
            const auto Old=S.Physics.Machine;const auto Prev=S.Physics.Animal;
            Beat(S,O);
            const auto& M=S.Physics.Machine;
            Peak=std::max(Peak,M.Elbow[0].GetRotation().AngularDistance(Old.Elbow[0].GetRotation())/Tick);
            Wrist=std::max(Wrist,M.Chest.GetRotation().AngularDistance(Old.Chest.GetRotation())/Tick);
            if(S.Extension>.999&&I<121){
                FBlow H;FTideMelee::Trace(S,Old,Prev,false,~uint64(0),H);
                if(H.Hit()&&First<0)First=I;
                Fouls+=H.Hit();
            }
            if(M.SlicePass){Hi=std::max(Hi,M.HammerFace.Z);Lo=std::min(Lo,M.HammerFace.Z);}
            for(const auto& E:S.Cues)if(E.Kind==EBeat::Crash&&E.Surface>=0){
                const auto L=M.Elbow[0].InverseTransformPosition(E.At);
                Direction=-E.Direction.Z;Axis=-M.HammerAxis.Z;Leverage=S.Physics.LastDamage.Lever;
                Hit=-L.Z;Depth=-((L-FTideMelee::HammerOffset())|FTideFrame::BladeAxis());
            }
        }
        std::printf("D %d down %.3f face %.3f hit %.2f depth %.2f drop %.1f omega %.2f trunk %.2f early %d first %d lever %.2f damage %.1f\n",
            Range,Direction,Axis,Hit,Depth,Hi-Lo,Peak,Wrist,Fouls,First,Leverage,S.BossMax-S.Boss);
        if(Range>=54&&Range<=62&&(Hit<36.6||Depth<3.5||Direction<.7||Axis<.7||Fouls||Hi-Lo<45.))++Failed;
    }
    return Failed?1:0;
}
int WaterStats(bool Details=false){
    std::printf("state bytes %zu actor water bytes %zu\n",sizeof(FSounding),sizeof(FWaterLoad));
    for(int Id=0;Id<3;Id++)for(int Phase=0;Phase<=6;++Phase){
        FSounding S;
        const bool Lower=Phase>=3;
        const auto Act=Phase==3?ELeviathan::Bite:Phase==4?ELeviathan::Rake:Phase==5?ELeviathan::Ring:
             Phase==6?ELeviathan::Plunge:ELeviathan::Recover;
        const float Span=Phase==3?FAbyssProfile::For(Id).Windup:Phase==4?FAbyssProfile::For(Id).Swipe:
              Phase==5?FAbyssProfile::For(Id).Howl:Phase==6?1.3f:7.f;
        Set(S,Id,Id,Phase<=2?164.:61.,1,Act,Span);
        double Volume=0.,Wet=0.,Force=0.,Energy=0.,Enter=0.,Exit=0.,Peak=0.,Rate=0.,Tilt=0.,Impact=0.,Arm=0.,Foot=0.,Slosh=0.,Prior=0.,Distance=0.;
        int P0=-1,P1=-1;
        const auto& R=Lower?S.Physics.BeastWater:S.Physics.MechWater;
        int TickCount=0;
        for(int J=0;J<520;J++){
            FOrder O;
            if(Phase==0)O.Dash=J==5;
            if(Phase==1)O.Line=J<171;
            if(Phase==2&&(J==20||J==63||J==107))S.Receive(26.f);
            Prior=R.Displaced;
            Beat(S,O);
            ++TickCount;
            Volume=std::max(Volume,R.Displaced);
            Wet=std::max(Wet,R.Displaced/std::max(1.e-9,R.CapacityM3));
            Force=std::max(Force,R.DragKN.Size());
            Energy+=R.DissipatedKW*Tick;
            Tilt=std::max(Tilt,R.Attitude.Size());
            Arm=std::max(Arm,double(std::max(R.ArmLoad[0],R.ArmLoad[1])));
            Foot=std::max(Foot,double(std::max(R.FootLoad[0],R.FootLoad[1])));
            Distance=std::max(Distance,S.Pilot.Size2D());
            double Flow=0.;
            for(int I=0;I<R.Count;++I){
                const auto& P=R.Sample[I];Flow+=P.Flux;
                const double V=P.Relative.Size();
                if(P.Flux>Enter){Enter=P.Flux;P0=P.Part;}
                Exit=std::min(Exit,double(P.Flux));
                if(P.Wet>.001&&V>Rate){
                    Rate=V;P1=P.Part;
                    if(Details&&V>90.)std::printf("Peak %c%d scene %d step %d part %d v %.1f %.1f %.1f wet %.2f depth %.1f\n",
                        Lower?'K':'M',Id+1,Phase,J,P.Part,P.Relative.X,P.Relative.Y,P.Relative.Z,P.Wet,S.Physics.Depth);
                }
                Peak=std::max(Peak,V);
                if(!std::isfinite(V)||P.Wet<0.||P.Wet>1.)return 1;
            }
            Slosh=std::max(Slosh,std::abs(R.Displaced-Prior-Flow*Tick));
        }
        std::printf("%c%d %-7s n%02d vol %.1f %.3f flow %.1f(%d)..%.1f speed %.1f(%d)/%.1f drag %.0f E %.0f tilt %.3f arm %.3f foot %.3f carry %.2f balance %.6f\n",
            Lower?'K':'M',Id+1,std::array<const char*,7>{"dash","swing","fall","bite","rake","ring","plunge"}[Phase],
            R.Count,Volume,Wet,Enter,P0,Exit,Rate,P1,Peak,Force,Energy,Tilt,Arm,Foot,Distance,Slosh);
    }
    return 0;
}
int GroundTruth(){
    using L=ELeviathan;
    for(int B=0;B<3;++B)for(const auto Action:{L::Bite,L::Rake,L::Ring,L::Exposed,L::Recover,L::Hunt}){
        FSounding S;
        const auto& D=FAbyssProfile::For(B);
        const float Span=Action==L::Bite?D.Windup:Action==L::Rake?D.Swipe:Action==L::Ring?D.Howl:Action==L::Exposed?D.Exposed:2.9f;
        Set(S,0,B,Action==L::Hunt?148.:62.,0,Action,Span);
        double Gap=-200.,Inside=1.e6,High=0.,Fold=0.,Motion=0.,Bed=0.;
        std::string At,Low;
        int T=0,N=0,Open=0;
        const auto& A=S.Physics.Animal;
        for(int I=0;S.Move==Action&&I<540;++I){
            double Min=1.e6;std::string Bearing;
            for(int J=0;J<A.Num;++J){
                FVector Tip;
                const auto Role=A.Bind->Role[J];
                const bool Support=B==0?(Role==EAbyssPart::Paw||Role==EAbyssPart::Heel):B==1?
                    (Role==EAbyssPart::Body||Role==EAbyssPart::Tail):Role==EAbyssPart::Toe;
                if(!Carapace::Below(A,J,Support?FTideFrame::Floor+28.:FTideFrame::Floor,Tip))continue;
                const auto Z=Tip.Z-FTideFrame::Floor;
                if(Inside>Z){Inside=Z;Low=A.Id[J];}
                if(Support&&Min>Z){Min=Z;Bearing=A.Id[J];}
            }
            if(Gap<Min){Gap=Min;At=Bearing;T=I;}
            Open+=Min>.15;
            ++N;
            High=std::max(High,double(S.Physics.Depth));Fold=std::max(Fold,A.SpinalRise);
            auto Last=A.Link[0].GetLocation();
            Beat(S);
            Motion=std::max(Motion,std::abs((A.Link[0].GetLocation()-Last).Z)/Tick);
        }
        std::printf("K%d %-8s gap %6.2f %8s @%3d %3d/%3d min %6.2f %-8s request %5.2f lift %5.2f root %5.2f m/s\n",B+1,
            Action==L::Bite?"bite":Action==L::Rake?"rake":Action==L::Ring?"ring":Action==L::Exposed?"down":Action==L::Hunt?"hunt":"rest",
            Gap,At.c_str(),T,Open,N,Inside,Low.c_str(),High,Fold,Motion);
    }
    return 0;
}
int GripSweep()
{
    for(int Frame=0;Frame<3;Frame++)for(int Beast=0;Beast<3;Beast++){
        int Hits=0,Throws=0;
        std::printf("M%dK%d",Frame+1,Beast+1);
        for(int T=0;T<16;T++){
            FSounding S;S.Clock=T*.67f;
            Set(S,Frame,Beast,50.,0);
            int First=-1;
            for(int K=0;K<195;K++){
                FOrder O;O.Grab=K==2||K==83;
                Beat(S,O);
                auto& M=S.Physics.Motion;
                if(M.HeldPart>=0&&First<0)First=K;
            }
            std::printf(" %d",First);
            Hits+=First>=0;Throws+=S.Physics.Motion.Throws;
        }
        std::printf(" taken=%d thrown=%d\n",Hits,Throws);
    }
    return 0;
}
int ScaleContacts()
{
    for(int Test=0;Test<5;++Test){
        const int B=Test==0||Test==1||Test==4?0:1;
        const int F=Test==0||Test==1?0:Test==2||Test==4?1:2;
        const bool Dodge=Test<2,Grab=Test==2;
        FSounding S;Set(S,F,B,Dodge?60.:Grab?50.:58.,Dodge||Grab?0:1,Dodge?ELeviathan::Bite:ELeviathan::Recover,Dodge?1.57f:12.f);
        auto& P=S.Physics;auto& M=P.Motion;
        bool Early=false;
        std::printf("test %d M%d K%d root %.3f\n",Test,F+1,B+1,P.Animal.Bind->Rest[0].Z);
        for(int K=0;K<303;K++){
            FOrder O;
            if(Dodge){if(!Early&&S.MoveRatio()>=(Test?.67f:.53f)){O.Right=1.f;O.Dash=Early=true;}}
            else if(Grab)O.Grab=K==2||K==83;
            else O.Line=K<117;
            Beat(S,O);
            if(Dodge&&(S.Hurt>0||S.Move!=ELeviathan::Bite)){
                auto W=P.LastContact;
                std::printf("K %d step %.2f x/y %.2f/%.2f foe %.2f hit %d xyz %.2f %.2f %.2f local %.2f %.2f %.2f\n",K,S.Elapsed,S.Pilot.X,S.Pilot.Y,S.Foe.X,W.Surface,W.At.X,W.At.Y,W.At.Z,W.Local.X,W.Local.Y,W.Local.Z);
                break;
            }
            if(Grab&&K%5==0&&M.GrabWindow>0){
                const auto L=P.Machine.Palm,J=P.Animal.ReachTarget();
                const auto G=P.Animal.Link[P.Animal.Bind->Head].InverseTransformPosition(L);
                FBlow H;
                Carapace::Sweep(P.Animal,P.Animal,L,J,.07,H);
                std::printf("K %d t %.2f palm %.1f %.1f %.1f goal %.1f %.1f %.1f hit %d gap %.2f local %.1f %.1f %.1f\n",K,M.GrabReach,L.X,L.Y,L.Z,J.X,J.Y,J.Z,H.Surface,H.Hit()?FVector::Distance(L,H.At):-1.,G.X,G.Y,G.Z);
            }
            if(Test==4&&K>96&&K<176&&K%4==0){
                const auto& N=P.Machine;
                const auto A=N.Shoulder[0].GetLocation(),B=N.Elbow[0].GetLocation(),C=N.HammerFace;
                std::printf("s %d pilot %.2f sh %.1f %.1f %.1f el %.1f %.1f %.1f bl %.1f %.1f %.1f\n",K,S.Pilot.X,A.X,A.Y,A.Z,B.X,B.Y,B.Z,C.X,C.Y,C.Z);
            }
            for(auto& C:S.Cues)if(C.Kind==EBeat::Crash){
                const auto Local=P.Machine.Elbow[0].InverseTransformPosition(C.At);
                std::printf("  Local %.2f %.2f %.2f\n",Local.X,Local.Y,Local.Z);
                std::printf("K %d t %.3f pass %d side %.2f down %.2f bone %d w%d n%.6f d%.6f dmg %.1f xyz %.1f %.1f %.1f\n",K,P.Machine.SlicePhase,P.Machine.SlicePass,C.Direction|S.Broadside(),-C.Direction.Z,C.Surface,C.Weapon,C.Normal.SizeSquared(),C.Direction.SizeSquared(),S.BossMax-S.Boss,C.At.X,C.At.Y,C.At.Z);
            }
        }
    }
    return 0;
}
}
