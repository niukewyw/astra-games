// The standard gait and moving attack cases run from SeaTrials.cpp.
int RamSurvey(int Frame,bool Charge=false){
    using namespace TrialLab;
    for(int I=0;I<3;++I)if(!Carapace::Prepare(I)||!Carapace::PrepareMachine(I))return 2;
    for(int Range:{57,64,71,77,82,86,90,94,97}){
        if(Charge&&Range>57)continue;
        FSounding S;
        if(!Charge)Set(S,Frame,0,Range+FRunningGear::For(Frame).Cruise*1.5,0);
        else ActionTrials::Setup(S,Frame,0,Range,0,ELeviathan::Recover,6.f);
        auto& P=S.Physics;
        int Hit=0;
        double Peak=0.,Start=0.,RangeAt=0.,Gap=100.;
        for(int K=0;K<251;++K){
            FOrder O;O.Dash=!K;O.Sprint=true;O.Forward=1.f;O.Punch=K==154;
            if(Charge){O=FOrder{};O.Charge=K<107;ActionTrials::Step(S,O);}
            else Beat(S,O);
            if(K==(Charge?107:154))Start=S.Range();
            if(K<(Charge?107:154))continue;
            const auto Relative=P.Machine.Knuckles-S.Pilot;
            Peak=std::max(Peak,Relative.X);
            if(!Hit&&S.Hits){Hit=K;RangeAt=S.Range();}
            const auto Contact=P.Machine.Press({0.,0.,Frame==1?-9.78:-5.5});
            FBlow Probe;
            const bool Found=Carapace::Sweep(P.Animal,P.Animal,Contact,Contact+S.Forward()*24.,.12,Probe);
            if(Found&&!Hit&&S.PunchCycle()<.58f)Gap=std::min(Gap,Probe.When*24.);
            if((Range==(Charge?57:86))&&K<(Charge?187:224)&&(K%2==0||S.Hits==1&&K<Hit+2)){
                const auto Shift=P.AnimalCorrection-P.PilotCorrection;
                const auto Bone=P.Animal.ReachTarget()-S.Pilot;
                std::string Pair;
                if(Shift.Size()>.0001){
                    using namespace Carapace::Pressure;
                    FBody A,B;A.Driver(S);B.Creature(S);FTouch Touch;
                    if(Intersects(A,B,Shift,Touch)){
                        Pair=std::string(Carapace::Armour[Frame]->Bones.Id[Touch.First])+"/"+P.Animal.Bind->Id[Touch.Second];
                    }
                }
                printf("%d phase%.2f run%.2f range%.2f tip%.1f,%.1f,%.1f jaw%.1f,%.1f,%.1f gap%.2f shift%.2f hit%d %s\n",K,S.PunchCycle(),P.Motion.Run,S.Range(),Relative.X,Relative.Y,Relative.Z,Bone.X,Bone.Y,Bone.Z,Probe.When*24.,Shift.Size(),S.Hits,Pair.c_str());
            }
        }
        printf("M%d Range%d start%.2f peak%.1f minGap%.3f hit%d at%.1f\n",Frame+1,Range,Start,Peak,Gap,Hit,RangeAt);
        fflush(stdout);
    }
    return 0;
}
int SlipStudy(int Frame){
    using namespace TrialLab;
    for(int J=0;J<3;++J)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    int Problem=0;
    for(int Side:{-1,1}){
        const auto& Drive=FRunningGear::For(Frame);
        FSounding S;ActionTrials::Setup(S,Frame,0,86.+Drive.Cruise*1.5,0);
        int First=-1;
        auto& P=S.Physics;
        for(int I=0;I<410;++I){
            FOrder O;
            const bool Turn=First>0&&I>First+4;
            O.Forward=Turn?0.f:1.f;
            O.Sprint=!Turn;O.Punch=I==154;
            O.Right=(Turn&&I<First+75)?float(Side):0.f;
            O.Dash=I==0||(Turn&&I==First+5);
            const auto Previous=P.Machine;
            const bool Planted[]={P.Feet[0].Down(),P.Feet[1].Down()};
            ActionTrials::Step(S,O);
            if(First<0&&S.Hits>0)First=I;
            auto& R=P.Machine;
            for(int J=0;J<2;++J)if(Planted[J]&&P.Feet[J].Down()){
                const FVector Drift=R.Ankle[J].GetLocation()-Previous.Ankle[J].GetLocation();
                if(Drift.Size()<.0001)continue;
                const double Residue=(R.Ankle[J].GetLocation()-P.Feet[J].At).Size();
                ++Problem;
                auto Check=R;
                bool Reach=TideSupport::Plant(Check,S,J,Previous.Ankle[J].GetLocation());
                const double Span=(S.Frame().Knee-S.Frame().Hip).Size()+(S.Frame().Foot-S.Frame().Knee).Size();
                const double Spare=Span-(Previous.Ankle[J].GetLocation()-R.Femur[J].GetLocation()).Size();
                int Part=-1,Creature=-1;bool Touch=false;
                if(Reach){
                    using namespace Carapace::Pressure;
                    const auto Keep=R;
                    R=Check;
                    FBody Driver,Actor;Driver.Driver(S);Actor.Creature(S);FTouch Hit;
                    Touch=Intersects(Driver,Actor,FVector::ZeroVector,Hit);
                    if(Touch){Part=Hit.First;Creature=Hit.Second;}
                    R=Keep;
                }
                printf("M%d side%d t%d boot%d drift%.4f,%.4f,%.4f proj%.3f,%.3f F%.3f imp%.1f step%d residue%.4f reach%d spare%.4f hit%d on%d/%d\n",
                    Frame+1,Side,I,J,Drift.X,Drift.Y,Drift.Z,P.PilotCorrection.X,P.PilotCorrection.Y,P.Motion.FootProjection.Size(),S.Impulse.Size(),P.ContactSteps,Residue,int(Reach),Spare,int(Touch),Part,Creature);
            }
        }
    }
    printf("M%d slips %d\n",Frame+1,Problem);
    return Problem>0;
}
int main(int argc,char** argv){
    if(argc>1&&std::string(argv[1]).rfind("slip",0)==0)return SlipStudy(argv[1][4]-'1');
    if(argc>1&&std::string(argv[1]).rfind("charge",0)==0)return RamSurvey(argv[1][6]-'1',true);
    if(argc>1&&std::string(argv[1]).rfind("ram",0)==0)return RamSurvey(argv[1][3]-'1');
    if(argc<2||std::string(argv[1])!="stride")return SharedDiagnosticsMain(argc,argv);
    for(int J=0;J<3;++J)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    int Fail=0;
    auto Check=[&](bool Pass,const char* What,const FString& Info){printf("%s %s  %s\n",Pass?"PASS":"FAIL",What,*Info);Fail+=!Pass;};
    for(int I=0;I<3;++I){ActionTrials::Strides(I,Check);ActionTrials::RunAndStrike(I,Check);ActionTrials::SlipAfterContact(I,Check);}
    return Fail?1:0;
}
