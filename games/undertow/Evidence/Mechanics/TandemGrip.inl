// An open-water convergence. Both pilots approach one stunned opponent
// through normal commands. No preset pins, joint poses or target velocities.
#include "GripWitness.inl"
#include <array>
namespace Tandem
{
    using namespace Carapace::Pressure;
    struct Bearing {
        ClampStudy::Pin Palm,Surface;
        int Last=-1,Under=0,Released=-1,Open=-1;
        double Gap=0.,Step=0.;
        void Mark(const FBody& Front,const FBody& Target,int Tick,bool Joined){
            const auto& P=Front.State->Physics;
            const auto& M=P.Motion;
            if(!Joined){
                if(Last==Tick-1&&Last>=0)Released=Tick;
                if(Released>=0&&Open<0&&Tick-Released<18&&
                    (ClampStudy::Locate(Front,Palm)-ClampStudy::Locate(Target,Surface)).Size()>.04)Open=Tick;
                return;
            }
            if(!Under||Tick!=Last+1){
                Palm=ClampStudy::NearestHand(Front,P.Machine.LeftHand.TransformPosition(M.HandContact));
                Surface={};
                for(int I=0;I<Target.Count;I++)if(Target.Member[I].Id==M.HeldPart)
                    ClampStudy::Search(Surface,*Target.Member[I].Surface,M.HeldPart,M.Grip);
            }
            Last=Tick;
            ++Under;
            Gap=std::max(Gap,(ClampStudy::Locate(Front,Palm)-ClampStudy::Locate(Target,Surface)).Size());
        }
        void Probe(const FBody& A,const FBody& B,int J){
            if(Under>1&&Last==J)Step=std::max(Step,(ClampStudy::Locate(A,Palm)-ClampStudy::Locate(B,Surface)).Size());
        }
    };
    static int Scene(int K,int Heading,int Range,int Verbose=0,bool Legal=false,bool Seed=false){
        FSounding S;FTactical Group;
        S.Formation=2;S.Region=K;
        constexpr double Start[3]={58.,50.,63.};
        ActionTrials::Setup(S,0,K,Legal?Start[K]:50.,0,ELeviathan::Exposed,2.95f);
        Group.Begin(S);
        auto& A=Group.Pilot(S,1);
        A.CopyOpponentFrom(S);
        A.Pilot=S.Foe-FRotator(0,Heading,0).Vector()*Range;
        A.Heading=float(Heading);A.Left=A.Requested=0;
        A.Physics=FDynamics();A.Physics.Initialize(A);
        Group.Engage[1]=K;Group.Decide[1]=1.8f;
        FReservoir Ocean;Ocean.Bind(S,&Group);
        int Both=0,Checks=0,Errors=0,Penetrations=0,Contacts=0,Armed=0,At=-1,Last=-1;
        double Peak=0.,PeakYaw=0.,Creep=0.;
        FBody B[7];
        std::vector<FBody> Prev(7),Quarter(7);
        Bearing Witness[2];
        int Between=0,Sampled=0;
        auto Bodies=[&](){
            for(int I=0;I<3;I++){
                B[I]=FBody{};B[I].Driver(Group.Pilot(S,I));
                B[3+I]=FBody{};B[3+I].Creature(Group.Contact(S,I));
            }
            B[6]=FBody{};B[6].Ferry(S);
            int Count=0;
            FTouch Hit;
            for(int I=0;I<6;I++)for(int J=I+1;J<7;J++)if(Intersects(B[I],B[J],FVector::ZeroVector,Hit))++Count;
            return Count;
        };
        if(Bodies())return -1;
        if(Seed){
            Carapace::Transit::Remember(B,7);
            for(auto& Actor:B)Actor.State->Physics.Seated=true;
        }
        for(int J=0;J<194;J++){
            const auto OldA=A.Physics.Machine.LeftHand,OldS=S.Physics.Machine.LeftHand;
            std::copy_n(B,7,Prev.begin());
            FOrder O;O.Grab=J==2||J==105;
            S.Cues.Reset();Group.Update(S,1.f/120,O);
            Penetrations+=Bodies();
            const auto& G=S.Physics.Motion;const auto& H=A.Physics.Motion;
            const bool Joined=G.HeldPart>=0&&H.HeldPart>=0&&A.BeastId==K&&S.BeastId==K;
            bool Prior[2]{};
            for(int I=0;I<2;I++){
                Prior[I]=Witness[I].Last>=0&&Witness[I].Last==J-1;
                Witness[I].Mark(B[I],B[3+K],J,Joined);
            }
            for(int Q=1;Q<=3;Q++){
                for(int I=0;I<7;I++)ClampStudy::Mix(Quarter[I],Prev[I],B[I],Q*.25);
                for(int I=0;I<2;I++)if(Prior[I]&&Joined)Witness[I].Probe(Quarter[I],Quarter[3+K],J);
                FTouch Crossing;
                for(int I=0;I<6;I++)for(int L=I+1;L<7;L++){
                    ++Sampled;
                    if(Intersects(Quarter[I],Quarter[L],FVector::ZeroVector,Crossing)){
                        ++Between;
                        printf("CROSS k%d yaw%d dist%d step%d q%d actor%d part%d actor%d part%d point %.5f %.5f %.5f\n",
                            K+1,Heading,Range,J,Q,I,Crossing.First,L,Crossing.Second,Crossing.Hit.At.X,Crossing.Hit.At.Y,Crossing.Hit.At.Z);
                    }
                }
            }
            if(!Joined)continue;
            if(!Both)At=J;
            ++Both;Last=J;
            if(Carapace::GripOwner(B,7,0)!=K+3||Carapace::GripOwner(B,7,1)!=K+3)++Errors;
            if(G.ImpactArmed||H.ImpactArmed)++Armed;
            if(A.Physics.ContactSteps||S.Physics.ContactSteps)++Contacts;
            const uint64 Pins=(uint64(1)<<G.HeldPart)|(uint64(1)<<H.HeldPart);
            for(int I=0;I<3;I++){
                auto& Pilot=Group.Pilot(S,I);
                FSounding Guest=Pilot;Guest.CopyOpponentFrom(S);
                FormationSim::SetCrossings(Group,S,Guest,Pilot);
                if(Guest.Physics.PinnedParts()!=Pins||Guest.Physics.Hoisted()!=(G.ImpactArmed||H.ImpactArmed))++Errors;
                ++Checks;
            }
            for(auto* Pilot:{&A,&S}){
                const auto& P=Pilot->Physics;const auto& M=P.Motion;
                const auto Real=S.Physics.Animal.Point(M.HeldPart,M.Grip);
                const auto Hand=P.Machine.LeftHand.TransformPosition(M.HandContact);
                const auto Distance=(Hand-Real).Size();
                Creep=std::max(Creep,(P.Animal.Point(M.HeldPart,M.Grip)-Real).Size());
                const auto Move=(&A==Pilot?OldA:OldS).GetRotation().AngularDistance(P.Machine.LeftHand.GetRotation())*120.;
                Peak=std::max(Peak,Distance);PeakYaw=std::max(PeakYaw,Move);
                if(Verbose>1){
                    const auto& F=Pilot->Frame();
                    const auto Span=(F.Arm-F.Elbow).Size()+(FTideFrame::Side(F.Wrist-F.Elbow,0)+FCarriage(*Pilot).PalmShift).Size();
                    const auto Target=Real-P.Machine.LeftHand.GetRotation().RotateVector(M.HandContact);
                    const auto Margin=Span-(P.Machine.Shoulder[0].GetLocation()-Target).Size();
                    printf("step%d M%d part%d drift%.4f angle%.3f reach%.3f margin%.3f push%.4f kpush%.4f trim%.2f roll%.2f effort%.3f\n",
                        J,Pilot->FrameId+1,M.HeldPart,Distance,Move,M.GrabReach,Margin,P.PilotCorrection.Size(),P.AnimalCorrection.Size(),M.GripTrim,M.GripRoll,P.GripDemand.Size());
                }
            }
        }
        const auto& G=S.Physics.Motion;const auto& H=A.Physics.Motion;
        const auto Skin=std::max(Witness[0].Gap,Witness[1].Gap),Mid=std::max(Witness[0].Step,Witness[1].Step);
        const bool Clear=!Errors&&!Penetrations&&!Between&&Creep<1.e-6&&Peak<.5&&Skin<.04&&Mid<.04;
        if(Both||Verbose||!Clear)printf("MATERIAL samples%d midHits%d fixed%.6f mid%.6f\n",Sampled,Between,Skin,Mid);
        if(Both||Verbose||!Clear)printf("%s K%d yaw%d dist%d dual%d t%d..%d loaded%d checks%d pressure%d wrong%d penetration%d creep%.4f peak%.4f turn%.3f grabs%d/%d throws%d/%d hp%.2f\n",
            Clear&&Both?"OK":!Clear?"FAIL":"MISS",K+1,Heading,Range,Both,At,Last,Armed,Checks,Contacts,Errors,Penetrations,Creep,Peak,PeakYaw,G.Grabs,H.Grabs,G.Throws,H.Throws,S.Boss);
        return !Clear?-2:(Both>=10&&Armed>0?1:0);
    }
}
int main(int argc,char** argv)
{
    for(int J=0;J<3;J++)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    const std::string Mode=argc>1?argv[1]:"tandem";
    if(Mode=="tandemtrace"||Mode=="tandemseeded"){
        int Errors=0;
        for(auto Request:{std::array<int,3>{1,-135,50},{1,-112,58},{1,67,58},{2,-90,54},{2,90,58}}){
            printf("CASE K%d yaw%d dist%d\n",Request[0]+1,Request[1],Request[2]);
            const auto Result=Tandem::Scene(Request[0],Request[1],Request[2],2,true,Mode=="tandemseeded");
            if(Result!=1)++Errors;
        }
        return Errors?1:0;
    }
    int Rejected=0,Fault=0,Open=0,Both=0;
    for(int K=0;K<3;K++)for(int R:{46,50,54,58})for(int Y:{-135,-112,-90,-67,-55,55,67,90,112,135}){
        const int Code=Tandem::Scene(K,Y,R,0,Mode=="tandemopen");
        if(Code==-1)++Rejected;else ++Open;
        if(Code==-2)++Fault;
        if(Code==1)++Both;
        fflush(stdout);
    }
    printf("DUAL open%d overlap%d simultaneous%d failure%d\n",Open,Rejected,Both,Fault);
    return !Both||Fault?1:0;
}
