// Portable setup study. Compare a lateral shot through the whole gate
// with an unlocked swing into the front apron. Always reject a spawn
// which needs any placement correction before the first movement.
static bool Work(int Id,double X,double Y,double Goal,bool Lock,double GoalY,bool Display){
    using namespace ActionTrials;
    FSounding S;S.Region=Id;
    Setup(S,Id,0,116.,1);
    S.Pilot={X,Y,0.}; S.Locked=Lock;
    S.Foe={Goal,GoalY,0.};S.Heading=float((S.Foe-S.Pilot).Rotation().Yaw);S.FoeYaw=180.f+S.Heading;
    const auto Start=S.Foe;
    auto& P=S.Physics;
    P=FDynamics{};P.Initialize(S);
    if(FVector::Dist2D(S.Foe,Start)>1.e-5)return false;
    int Gate=0,Blocked=0;
    double Reach=1.,Kick=0.,MinTip=1.e9,EventZ=-1.e9;
    for(int I=0;I<376;++I){
        FOrder O;O.Line=I<117;
        const auto Before=S.Pilot;
        Step(S,O);
        Kick=std::max(Kick,(S.Pilot-Before).Size2D());
        if(P.BladeBlocked){++Blocked;Reach=std::min(Reach,double(S.Extension));S.Cut=false;}
        for(const auto& C:S.Cues)if(C.Kind==EBeat::Crash&&C.Surface==ContactSurface::Gate){
            ++Gate; EventZ=C.At.Z;
        }
        // A landmark height is explanatory only. Real Cues are required
        // because a bent edge or a hammer face can strike before its tip.
        if(S.Sweep>0.f&&!P.BladeBlocked){
            auto Tip=[&](const FVector& At){
                if(At.X>=-278.&&At.X<=-228.&&At.Y>=143.&&At.Y<=194.)MinTip=std::min(MinTip,double(At.Z));
            };
            Tip(P.Machine.CutTip);
            if(Id==2)Tip(P.Machine.CutMate);
        }
    }
    const bool Pass=Blocked>35&&Gate==1&&P.SwordHits==0&&S.Hits==0&&S.Slashes==1&&S.Sweep==0.f&&
        !P.BladeBlocked&&S.Extension>.99f&&Reach<.35&&S.Boss==S.BossMax&&Kick<.81;
    if(Pass||Display)printf("%s M%d X%.0f Y%.0f T%.0f Y%.0f lock%d travel%.2f gate%d blocked%d reach%.2f eventZ%.2f lowTip%.2f\n",
        Pass?"OK":"MISS",Id+1,X,Y,Goal,GoalY,int(Lock),Kick,Gate,Blocked,Reach,Gate?EventZ:-1.,MinTip<1.e8?MinTip:-1.);
    return Pass;
}
int main(int argc,char** argv)
{
    for(int J=0;J<3;J++)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    if(argc>1&&std::string(argv[1])=="scan"){
        int Measured=0,Accepted=0;
        for(double Goal:{-186.,-174.,-165.,-146.})
            for(int Y:{142,157,174,182})
                for(int X:{-340,-334,-328,-322,-316,-310,-305})
                    for(int End:{126,140,154,170,176}){
                        ++Measured;
                        Accepted+=Work(2,X,Y,Goal,true,End,false);
                    }
        printf("Tracking study attempts%d arrests%d\n",Measured,Accepted);
        return Accepted?0:1;
    }
    int Failed=0;
    for(int Id=0;Id<3;Id++)Failed+=!Work(Id,-329.,164.,-165.,Id!=2,164.,true);
    puts("Secondary control: locked M03 on the same sight line");
    Work(2,-329.,164.,-165.,true,164.,true);
    return Failed?1:0;
}
