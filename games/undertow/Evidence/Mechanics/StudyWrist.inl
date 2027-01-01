// CPU-only tuning of reach height and elbow bend, using a fixed standalone snapshot.
#define main GripSurveyMain
#include "GripSolve.inl"
#undef main
namespace Survey{
using namespace TrialLab;
static void Evaluate(int Frame,int Mode,int Finish){
    FSounding S;Set(S,Frame,0,50.,0);
    auto& P=S.Physics;auto& M=P.Motion;
    double Gap=0.,Step=0.,Speed=0.,Pitch=0.,Retreat=0.,Cross=0.,Tension=0.,Clearance=0.;
    int Seen=0;
    for(int K=0;K<Finish;K++){
        FOrder O;O.Grab=K==2||(Mode==0&&K==83);
        if(K>71&&K<208){
            if(Mode==1)O.Forward=-1.f;else if(Mode==2)O.Right=1.f;
        }
        auto Prior=P.Machine;
        Beat(S,O);
        auto& R=P.Machine;
        if(K>15&&K<79)Step=std::max(Step,(P.PilotCorrection-P.AnimalCorrection).Size());
        if(M.HeldPart>=0){
            const double A=(R.LeftHand.TransformPosition(M.HandContact)-P.Animal.Point(M.HeldPart,M.Grip)).Size();
            Gap=std::max(Gap,A);
            Speed=std::max(Speed,Prior.Elbow[0].GetRotation().AngularDistance(R.Elbow[0].GetRotation())/Tick);
            Pitch=std::max(Pitch,R.LeftHand.GetRotation().AngularDistance(R.Elbow[0].GetRotation())*57.3);
            Tension=std::max(Tension,double(M.HandSpring));
            Retreat=std::max(Retreat,50.-S.Foe.X);Cross=std::max(Cross,S.Foe.Y);
            if(!Seen)Seen=K;
        }
        if(K==78&&(!Seen||Gap>.49))break;
        if(Seen>0&&Gap>1.)break;
    }
    printf("M%d d%d pitch%.1f lateral%.1f flex%.1f reach%.2f clear%.1f at%d gap%.3f step%.3f rate%.1f bend%.1f pull%.2f side%.2f stress%.2f\n",Frame+1,Mode,HeadLift,HeadSide,Flex,Reach,Clear,Seen,Gap,Step,Speed,Pitch,Retreat,Cross,Tension);fflush(stdout);
}
}
int main(int argc,char** argv){
    using namespace Survey;
    const std::string Mode=argc>1?argv[1]:"study3";
    int Frame=Mode=="slide"?0:Mode=="brace"?1:Mode.back()-'1';
    Carapace::Prepare(0);Carapace::PrepareMachine(Frame);
    if(Mode=="brace"){
        for(double Load:{-2.,-1.,-.5,0.,.5,1.,1.5,2.,3.,5.,7.}){
            LoadSplay=Load;
            printf("Bracing %.2fm\n",Load);fflush(stdout);
            GripSolve::Probe(false,3,3,1,3,false,2);
        }
        return 0;
    }
    if(Mode=="slide"){
        for(double Add:{0.,.28,.54,.82,1.06,1.31}){
            Reach=Add;
            printf("Extension %.2fm\n",1.87+Reach);fflush(stdout);
            GripSolve::Probe(false,2,2,0,1,false,true);
            GripSolve::Probe(false,2,2,0,3);
            GripSolve::Probe(false,0,0,0,1);
        }
        return 0;
    }
    Flex=2.42;Reach=0.;Clear=9.;
    if(Mode.rfind("study",0)==0){
        for(double H:{0.,6.,14.,-5.})for(double T:{0.,-6.,6.}){HeadLift=H;HeadSide=T;Evaluate(Frame,0,85);}
    }
    if(Mode.rfind("flex",0)==0){
        for(double V:{.04,.23,.56,.76,1.})for(double H:{0.,6.}){Reach=V;HeadLift=H;Evaluate(Frame,0,85);}
    }
    return 0;
}
