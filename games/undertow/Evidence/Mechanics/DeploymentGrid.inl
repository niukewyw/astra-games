// Opening poses that the player can actually reach. No placement, velocity,
// timer, shortcut to a target, or safety flag is supplied by this runner.
// Camera and UI drawing are absent from the portable build.
#include <fstream>
#include <iomanip>
#include <memory>
#include "GripWitness.inl"

namespace OpenWater
{
    using namespace Carapace::Pressure;
    constexpr float Step=1.f/120.f;
    struct Frame {
        FBody B[7];
        bool Read(FSounding& S,FTactical& T){
            for(int I=0;I<7;++I)B[I]=FBody{};
            if(T.Engaged!=(S.Formation>0)||T.Friends!=(S.Formation==2?2:0))return false;
            for(int I=0;I<3;++I){
                if(I==S.FrameId||T.Friends){
                    auto& A=T.Pilot(S,I);
                    if(I!=A.FrameId||A.Region!=S.Region||!A.Physics.Ready)return false;
                    B[I].Driver(A);
                }
                if(I==S.BeastId||T.Engaged){
                    auto& A=T.Contact(S,I);
                    if(I!=A.BeastId||A.Region!=S.Region||A.Physics.Animal.Variant!=I||!A.Physics.Animal.Bind)return false;
                    B[I+3].Creature(A);
                }
            }
            B[6].Ferry(S);
            return true;
        }
        double Changed(const Frame& Other)const{
            double Error=0.;
            for(int J=0;J<7;++J){
                if(B[J].Count!=Other.B[J].Count)return 1.e4;
                for(int I=0;I<B[J].Count;++I){
                    const auto& A=B[J].Member[I];const auto& C=Other.B[J].Member[I];
                    if(A.Id!=C.Id||A.Surface!=C.Surface)return 1.e4;
                    Error=std::max(Error,(A.Pose.GetLocation()-C.Pose.GetLocation()).Size());
                    Error=std::max(Error,A.Pose.GetRotation().AngularDistance(C.Pose.GetRotation()));
                }
            }
            return Error;
        }
    };
    struct Report{
        std::ofstream Rows;
        int Runs=0,Phases=0,Draws=0,Invalid=0,Ends=0,Inside=0,BankClips=0,Self=0,Faults=0;
        int Switches=0,Rejected=0,Combinations=0,Zero=0,Pairs=0,Toe=0,Shore=0;
        double Min=1.e9,MaxTransfer=0.,StepMax=0.;
        explicit Report(const std::string& Out):Rows(Out){
            Rows<<std::setprecision(12)<<"region,machine,beast,formation,case,phase,quarter,selected,manual,clock,actors,parts,triangles,bodyPairs,shoreTests,selfChecks,collision,bankClip,armClip,first,second,partA,partB,pointX,pointY,pointZ,nearPilot,nearShip,playerX,playerY,beastX,beastY,stepMax,swapError,keelRoom,seated,elapsed\n";
        }
    };
    struct Route {
        int Region,Machine,Beast,Kind;
        FSounding S;
        FTactical T;
        FReservoir Water;
        FBerth Bank;
        Report& Log;
        Frame Pre,Post,Sub;
        int Travel=0;
        const char* Flow="orders";
        Route(Report& Out,int R,int M,int K,int F):Region(R),Machine(M),Beast(K),Kind(F),Log(Out){
            S.Region=R;S.Formation=F;S.FrameId=M;S.BeastId=K;
            S.Reset(EWatch::Title);
            Bank.Load(R);
        }
        bool Invalid(const char* Stage,const char* Reason){
            printf("INVALID R%d M%d K%d group%d %s %s %s\n",Region,Machine+1,Beast+1,Kind,Flow,Stage,Reason);
            ++Log.Faults;return false;
        }
        void Update(float Dt,const FOrder& Input=FOrder()){
            Water.Bind(S,&T);
            T.Update(S,Dt,Input);
            S.Cues.Reset();
        }
        void Enter(EWatch Page){
            // Matches ATideMode::Enter, including restoration of Opening on retry.
            if(Page==EWatch::Sortie||Page==EWatch::Title){T.Leave(S);S.Reset(Page);}
            else S.Change(Page);
            S.Emit(EBeat::Click,S.Pilot,.68f);
        }
        void Show(const Frame& F,const char* Phase,int Quarter,double Change=0.,double Peak=0.){
            FTouch Hit,First;
            int Actors=0,Parts=0,Pairs=0,Clips=0,Shore=0,Self=0,PairA=-1,PairB=-1,Limbs=0;
            long long Faces=0;
            double Range=1.e9,Ship=1.e9,Bottom=1.e9;
            auto Remember=[&](int A,int B){
                if(PairA<0){PairA=A;PairB=B;First=Hit;}
            };
            for(int I=0;I<7;++I)if(F.B[I].Count){
                const auto& A=F.B[I];
                ++Actors;Parts+=A.Count;
                for(int L=0;L<A.Count;++L)Faces+=A.Member[L].Surface->Faces.Num();
                for(int J=I+1;J<7;++J)if(F.B[J].Count){
                    const auto& B=F.B[J];
                    ++Pairs;
                    const double Gap=(A.Member[0].Pose.GetLocation()-B.Member[0].Pose.GetLocation()).Size2D();
                    if(I<3&&J>=3&&J<6)Range=std::min(Range,Gap);
                    if(J==6)Ship=std::min(Ship,Gap);
                    if(Intersects(A,B,FVector::ZeroVector,Hit)){
                        ++Clips;Remember(I,J);
                    }
                }
                // Deliberately use the actual shore and pylon triangles for
                // pilots and ferry too. FBerth::Near is monster-specific.
                if(Intersects(A,Bank.Skin,FVector::ZeroVector,Hit)){
                    ++Shore;Remember(I,7);
                }
                if(I<3){
                    ClampStudy::Clearance Arm;Arm.Setup(I);Arm.Test(A,0,Quarter);
                    ++Limbs;Self+=Arm.Counts[0]+Arm.Counts[1];
                    if(Arm.First>=0){Hit.First=Arm.First;Hit.Second=Arm.Which;Remember(I,I);}
                }
                if(I>=3&&I<6&&(Quarter==0||Quarter==4))
                    Bottom=std::min(Bottom,Carapace::KeelRoom(A.State->Physics.Animal,.15));
            }
            const int Wanted=Kind==0?3:Kind==1?5:7;
            const bool CountOK=Actors==Wanted&&Pairs==Wanted*(Wanted-1)/2&&Range<1.e8&&Ship<1.e8&&Faces>0;
            ++Log.Draws;Log.Pairs+=Pairs;Log.Shore+=Actors;Log.Min=std::min(Log.Min,Range);
            if(Quarter==0)++Log.Zero;
            if(Quarter==0||Quarter==4)Log.Ends+=Clips;else Log.Inside+=Clips;
            Log.BankClips+=Shore;Log.Self+=Self;Log.Toe+=Bottom<-.002;
            if(!CountOK||Clips||Shore||Self||Bottom<-.002){
                if(++Log.Invalid<=18)printf("HIT %s %s R%d M%d K%d group%d q%d mesh%d bank%d arm%d ids%d/%d links%d/%d bottom%.6f count%d\n",
                    Flow,Phase,Region,Machine+1,Beast+1,Kind,Quarter,Clips,Shore,Self,PairA,PairB,First.First,First.Second,Bottom,CountOK);
            }
            const FVector At=PairA>=0?First.Hit.At:FVector::ZeroVector;
            const auto Origin=F.B[S.FrameId].Member[0].Pose.GetLocation();
            const auto Mark=F.B[S.BeastId+3].Member[0].Pose.GetLocation();
            Log.Rows<<Region<<','<<Machine<<','<<Beast<<','<<Kind<<','<<Flow<<','<<Phase<<','<<Quarter<<','<<S.BeastId<<','<<T.Manual<<','<<S.Clock<<','
                <<Actors<<','<<Parts<<','<<Faces<<','<<Pairs<<','<<Actors<<','<<Limbs<<','<<Clips<<','<<Shore<<','<<Self<<','<<PairA<<','<<PairB<<','<<First.First<<','<<First.Second<<','
                <<At.X<<','<<At.Y<<','<<At.Z<<','<<Range<<','<<Ship<<','<<Origin.X<<','<<Origin.Y<<','<<Mark.X<<','<<Mark.Y<<','<<Peak<<','<<Change<<','
                <<(Bottom<1.e8?Bottom:0.)<<','<<S.Physics.Seated<<','<<S.Elapsed<<'\n';
        }
        bool Begin(bool Skip){
            Enter(EWatch::Sortie);
            if(S.FrameId!=Machine||S.BeastId!=Beast||S.Region!=Region||S.Formation!=Kind)return Invalid("begin","selection");
            ++Log.Runs;
            const float Dt=Travel?1.f/30.f:1.f/60.f;
            Update(Dt);
            if(S.Page!=EWatch::Sortie||!Pre.Read(S,T))return Invalid("begin","roster");
            Show(Pre,"sortie",0);
            int Frames=1;
            while(S.Page==EWatch::Sortie&&Frames++<350){
                if(Skip&&S.PageTime>.25f){Enter(EWatch::Battle);break;}
                Update(Dt);
            }
            if(S.Page!=EWatch::Battle||S.Elapsed!=0||S.BeastId!=Beast)return Invalid("begin","no battle");
            return true;
        }
        bool First(const char* Phase,bool Switch,const FOrder& Input=FOrder()){
            if(!Pre.Read(S,T))return Invalid(Phase,"missing before");
            double Shift=0.;
            if(Switch){
                const int Previous=S.BeastId;
                const bool Accepted=T.Cycle(S);
                if(!Kind){
                    if(Accepted||S.BeastId!=Previous)return Invalid(Phase,"solo cycle");
                    ++Log.Rejected;
                }else{
                    if(!Accepted||S.BeastId!=(Previous+1)%3)return Invalid(Phase,"cycle");
                    ++Log.Switches;
                }
                if(!Post.Read(S,T))return Invalid(Phase,"missing after swap");
                Shift=Pre.Changed(Post);
                Log.MaxTransfer=std::max(Log.MaxTransfer,Shift);
                if(Shift>1.e-5)return Invalid(Phase,"pose changed at lock swap");
                Pre=Post;
            }
            ++Log.Phases;
            Show(Pre,Phase,0,Shift);
            const float Before=S.Elapsed;
            Update(Step,Input);
            if(!Post.Read(S,T)||S.Page!=EWatch::Battle||!(S.Elapsed>Before))return Invalid(Phase,"no physical step");
            double Peak=0.;
            for(int I=0;I<7;++I)if(Post.B[I].Count){
                if(!Pre.B[I].Count)return Invalid(Phase,"spurious actor");
                Peak=std::max(Peak,(Post.B[I].Member[0].Pose.GetLocation()-Pre.B[I].Member[0].Pose.GetLocation()).Size());
            }
            Log.StepMax=std::max(Log.StepMax,Peak);
            for(int Q=1;Q<4;++Q){
                for(int I=0;I<7;++I)ClampStudy::Mix(Sub.B[I],Pre.B[I],Post.B[I],.25*Q);
                Show(Sub,Phase,Q,Shift,Peak);
            }
            Show(Post,Phase,4,Shift,Peak);
            if(!S.Physics.Seated)return Invalid(Phase,"unrecorded pose");
            return true;
        }
        bool Orders(){
            // Standard orders menu, let the entire deployment play.
            for(int I=0;I<30;++I)Update(1.f/60.f);
            if(!Begin(false)||!First("arrival",false))return false;
            if(!First("cycle1",true))return false;
            if(Kind){
                for(int J=0;J<50&&T.Shift>.11f;++J)Update(Step);
                if(!First("cycle2",true))return false;
            }
            // Pause and re-enter while focused away from Opening. Skip as soon
            // as ATideMode::ReadInput accepts the normal menu action.
            Enter(EWatch::Paused);Update(1.f/60.f);
            Flow="retry";
            FOrder Drive;Drive.Forward=1.f;Drive.Sprint=true;Drive.Dash=true;
            if(!Begin(true)||!First("arrival",false,Drive))return false;
            if(!First("cycle1",true))return false;
            return true;
        }
        bool Reel(){
            // ATideMode::Rehearse up to launch, 30 Hz. The first battle draw
            // contains four 120 Hz steps. Inspect every one, with Want only
            // on the first, as FSounding::Update consumes it once.
            Travel=1;Flow="rehearse";
            for(int FrameNo=1;FrameNo<229;++FrameNo){
                FOrder O;
                if(FrameNo==62){S.Cursor=1;S.Emit(EBeat::Click,S.Pilot);}
                if(FrameNo==78)Enter(EWatch::Hangar);
                if(S.GalleryOpen()){
                    O.Right=FrameNo<175?-.69f:.88f;
                    if(FrameNo>102&&FrameNo<107)O.Scroll=1;
                    if(FrameNo==119)O.Want=1;
                    if(FrameNo==166)O.Want=2;
                    if(FrameNo>191&&FrameNo<196)O.Scroll=-1;
                    if(FrameNo==211)Enter(EWatch::Title);
                }
                Update(1.f/30.f,O);
            }
            if(!Begin(false))return false;
            FOrder O;O.Want=2;O.Forward=.09f;
            if(!First("arrival",false,O))return false;
            O.Want=-1;
            return First("second",false,O)&&First("third",false,O)&&First("fourth",false,O);
        }
    };
}
int main(int argc,char** argv){
    const std::string Mode=argc>1?argv[1]:"openings";
    if(Mode.rfind("open",0)!=0)return SharedDiagnosticsMain(argc,argv);
    for(int J=0;J<3;J++)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    OpenWater::Report Log(std::string(argv[2])+"/"+Mode+".csv");
    if(!Log.Rows)return 2;
    const bool Reel=Mode=="openrehearsal";
    const bool Quick=Mode=="openquick";
    for(int R=0;R<3;++R)for(int M=0;M<3;++M)for(int K=0;K<3;++K)for(int F=0;F<3;++F){
        if(Quick&&(R!=M||M!=K))continue;
        auto Case=std::make_unique<OpenWater::Route>(Log,R,M,K,F);
        const bool Complete=Reel?Case->Reel():Case->Orders();
        Log.Combinations+=Complete;
        if(F==2){
            Log.Rows.flush();
            printf("GRID R%d M%d K%d complete%d runs%d phases%d samples%d errors%d\n",R,M+1,K+1,
                Log.Combinations,Log.Runs,Log.Phases,Log.Draws,Log.Faults+Log.Invalid);
            fflush(stdout);
        }
    }
    const int Blocks=Quick?3:27;
    const bool OK=Log.Combinations==3*Blocks&&Log.Runs==Blocks*(Reel?3:6)&&Log.Phases==Blocks*(Reel?12:14)&&
        Log.Switches==Blocks*(Reel?0:6)&&Log.Rejected==Blocks*(Reel?0:2)&&
        Log.Draws==Log.Runs+5*Log.Phases&&!Log.Faults&&!Log.Invalid;
    printf("%s %s combinations%d runs%d poses0=%d firstSteps%d samples%d bodyPairs%d shoreTests%d switches%d soloReject%d end%d mid%d bank%d arm%d floor%d errors%d minRange%.5f maxSwap%.9f maxStep%.5f\n",
        OK?"OK":"FAIL",Mode.c_str(),Log.Combinations,Log.Runs,Log.Zero,Log.Phases,Log.Draws,Log.Pairs,Log.Shore,Log.Switches,Log.Rejected,
        Log.Ends,Log.Inside,Log.BankClips,Log.Self,Log.Toe,Log.Faults,Log.Min,Log.MaxTransfer,Log.StepMax);
    return OK?0:1;
}
