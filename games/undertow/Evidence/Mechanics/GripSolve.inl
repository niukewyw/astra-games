// Exact 120 Hz hand / creature witness audit, CPU only. The inverse correction
// is used only for an auxiliary query. Both meshes remain at their actual pose.
namespace GripSolve{
using namespace TrialLab;
using namespace Carapace::Pressure;
void GapStudy(FSounding& S,int K,double Gap){
    auto& P=S.Physics;
    auto& R=P.Machine;
    auto& M=P.Motion;
    const auto Before=R;
    TideGrip::Align(S);
    const auto Base=R;
    const auto Goal=P.Animal.Point(M.HeldPart,M.Grip);
    const double After=(Goal-R.LeftHand.TransformPosition(M.HandContact)).Size();
    const double Span=(R.LeftHand.GetLocation()-R.Shoulder[0].GetLocation()).Size();
    const double Reach=Span-(S.Frame().Elbow-S.Frame().Arm).Size()-(S.Frame().Wrist-S.Frame().Elbow).Size();
    FBody B;B.Creature(S);
    int32 Best=99;
    std::string Body,Target;
    for(int Deg:{0,-5,5,-15,15,-30,30,-45,45,-60,60}){
        R=Base;
        TideGrip::Swivel(R,S,Deg);
        FBody Check;Check.Driver(S);FTouch T;
        if(!Intersects(Check,B,FVector::ZeroVector,T)){Best=Deg;break;}
        if(!Deg){Body=Carapace::Armour[S.FrameId]->Bones.Id[T.First];Target=P.Animal.Bind->Id[T.Second];}
    }
    int Axial=99,Turn=99;
    if(Best==99)for(int Bias:{0,-4,4,-8,8,-12,12}){
        R=Base;
        TideGrip::Swivel(R,S,Bias);
        const auto Joint=R.Elbow[0].GetLocation();
        const auto Sleeve=R.Elbow[0].GetRotation();
        const auto Hinge=(R.LeftHand.GetLocation()-Joint).GetSafeNormal();
        for(int Twist:{3,-3,6,-6,9,-9,12,-12,16,-16,24,-24,36,-36}){
            R.Elbow[0]=FTransform((FQuat(Hinge,double(Twist)*3.14159265/180.)*Sleeve).GetNormalized(),Joint);
            FBody Check;Check.Driver(S);FTouch T;
            if(!Intersects(Check,B,FVector::ZeroVector,T)){
                Axial=Twist;Turn=Bias;break;
            }
        }
        if(Axial!=99)break;
    }
    printf("M%dK%d k%03d hold%.2f gap%.3f aligned%.3f excess%.2f %s/%s free%d axial%d turn%d trim%.1f roll%.1f\n",S.FrameId+1,S.BeastId+1,K,M.GripTime,Gap,After,Reach,Body.c_str(),Target.c_str(),Best,Axial,Turn,M.GripTrim,M.GripRoll);
    R=Before;
}
// Match the carrier, clock, result recovery and reset sequence in SeaTrials::Weapons.
void Prime(FSounding& S,int Frame,int Beast){
    ActionTrials::Setup(S,Frame,Beast,150.,0);
    int Captured=0;
    for(int I=0;I<270;++I){
        FOrder O;O.Line=true;ActionTrials::Step(S,O);
        if(S.Linked&&S.Physics.Line.Live&&S.Physics.Line.Link>=0&&++Captured==20)break;
    }
    S.Change(EWatch::Victory);
    for(int I=0;I<360;++I)ActionTrials::Step(S);
    ActionTrials::Setup(S,Frame,Beast,168.,2);
    for(int I=0;I<310;++I){
        FOrder O;O.Line=I<103;ActionTrials::Step(S,O);
    }
}
int Probe(bool Trace,int First,int Last,int StartMode=0,int EndMode=3,bool Survey=false,int History=0){
    int Failed=0;
    for(int I=0;I<3;I++){
        if(!Carapace::Prepare(I)||!Carapace::PrepareMachine(I))return 2;
    }
    for(int Pair=First;Pair<=Last;++Pair)for(int Direction=StartMode;Direction<EndMode;++Direction){
        int Frame=Pair/3,Beast=Pair%3;
        FSounding S;
        if(History){if(History==1)Prime(S,Frame,Beast);ActionTrials::Setup(S,Frame,Beast,50.,0);}
        else Set(S,Frame,Beast,50.,0);
        auto& P=S.Physics;auto& M=P.Motion;
        double Separated=0.,Peak=0.,Outside=0.,Load=0.,Retreat=0.,Crossing=0.,Speed=0.,Reach=0.;
        int Captured=0,Held=0,Overlaps=0,Clash=0,LastContact=-1;
        for(int K=0;K<(Direction==0?217:268);++K){
            FOrder O;O.Grab=K==2||(!Direction&&K==83);
            if(K>71&&K<208){
                if(Direction==1)O.Forward=-1.f;
                if(Direction==2)O.Right=1.f;
            }
            if(History)ActionTrials::Step(S,O);else Beat(S,O);
            auto& Hand=P.Machine;
            auto& Animal=P.Animal;
            double Gap=0.,Offset=0.;
            const auto Shift=P.AnimalCorrection-P.PilotCorrection;
            const auto& F=S.Frame();
            if(M.HeldPart>=0){
                const auto Grip=Animal.Point(M.HeldPart,M.Grip);
                Gap=(Hand.LeftHand.TransformPosition(M.HandContact)-Grip).Size();
                Offset=(Hand.Palm-Grip).Size();
                Peak=std::max(Peak,Gap);
                if(!M.Throwing){Outside=std::max(Outside,Offset);Held++;}
                Load=std::max(Load,double(M.HandSpring));Retreat=std::max(Retreat,50.-S.Foe.X);
                Crossing=std::max(Crossing,S.Foe.Y);
                if(!Captured)Captured=K;
                const double Extended=(F.Elbow-F.Arm).Size()+(FTideFrame::Side(F.Wrist-F.Elbow,0)+FCarriage(S).PalmShift+M.HandContact).Size();
                Reach=std::max(Reach,(Grip-Hand.Shoulder[0].GetLocation()).Size()-Extended);
            }
            if(Survey&&Gap>.157)GapStudy(S,K,Gap);
            if(M.Throws)Speed=std::max(Speed,S.FoeV.Size2D());
            Separated=std::max(Separated,Shift.Size());
            if(!Shift.IsNearlyZero())Clash++;
            if(K>139&&M.HeldPart<0&&!Trace)continue;
            if(Survey)continue;
            FBody A,B;A.Driver(S);B.Creature(S);
            FTouch Result;
            bool Overlap=Intersects(A,B,FVector::ZeroVector,Result);
            if(Overlap)Overlaps++;
            if(Trace&&(K<=111||M.HeldPart>=0||Overlap)){
                bool Hit=Overlap||(!Shift.IsNearlyZero()&&Intersects(A,B,Shift,Result));
                const auto Body=Hit?Carapace::Armour[Frame]->Bones.Id[Result.First]:"-";
                const auto Target=Hit?Animal.Bind->Id[Result.Second]:"-";
                const int Contact=Hit?Result.First:-1;
                if(K%8==0||Shift.Size()>.3||Contact!=LastContact||K==Captured){
                    const auto T=Hand.Palm-S.Pilot;
                    const auto Pos=Hit?Result.Hit.At-Hand.Palm:FVector::ZeroVector;
                    printf("M%d K%d d%d i%d r%.1f p%.2f,%.2f,%.2f a%.2f@%d gap%.3f off%.2f corr%.3f %s/%s offset%.1f,%.1f,%.1f overlap%d\n",Frame+1,Beast+1,Direction,K,S.Range(),T.X,T.Y,T.Z,M.GrabReach,M.HeldPart,Gap,Offset,Shift.Size(),Body.c_str(),Target.c_str(),Pos.X,Pos.Y,Pos.Z,int(Overlap));
                }
                LastContact=Contact;
            }
        }
        bool Good=Held>10&&M.Grabs==1&&Outside<6.&&Peak<(Direction?.25:.5)&&
            (Direction?(Load>.5&&M.HeldPart>=0&&(Direction==2?Crossing>5.:Retreat>1.25)):M.Throws==1&&S.Hits==1&&Speed>21.)&&!Overlaps;
        printf("%s M%dK%d d%d capture%d hold%d grab%d throw%d speed%.1f gap%.3f off%.2f load%.2f tow%.2f side%.2f overreach%.2f contacts%d step%.3f overlaps%d\n",Good?"OK":"FAIL",Frame+1,Beast+1,Direction,Captured,Held,M.Grabs,M.Throws,Speed,Peak,Outside,Load,Retreat,Crossing,Reach,Clash,Separated,Overlaps);
        Failed+=!Good;fflush(stdout);
    }
    return Failed?1:0;
}
}
int main(int argc,char** argv){
    std::string Mode=argc>1?argv[1]:"gripcase";
    if(Mode=="grippath")return GripSolve::Probe(false,0,8,1,3,false,2);
    if(Mode.rfind("gripstep",0)==0&&Mode.size()>=10)return GripSolve::Probe(false,Mode[8]-'0',Mode[8]-'0',Mode[9]-'0',Mode[9]-'0'+1,true,2);
    if(Mode=="gripstory")return GripSolve::Probe(false,0,8,0,1,false,true);
    if(Mode.rfind("gripold",0)==0&&Mode.size()>=8)return GripSolve::Probe(false,Mode[7]-'0',Mode[7]-'0',0,1,true,true);
    if(Mode.rfind("gripfail",0)==0&&Mode.size()>=10)return GripSolve::Probe(false,Mode[8]-'0',Mode[8]-'0',Mode[9]-'0',Mode[9]-'0'+1,true);
    if(Mode=="gripcase"||Mode=="grippair")return GripSolve::Probe(false,0,8,0,Mode=="grippair"?1:3);
    if(Mode=="gripview")return GripSolve::Probe(true,0,8,0,1);
    if(Mode.rfind("gripx",0)==0&&Mode.size()>=7)return GripSolve::Probe(true,Mode[5]-'0',Mode[5]-'0',Mode[6]-'0',Mode[6]-'0'+1);
    return SharedDiagnosticsMain(argc,argv);
}
