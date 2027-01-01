// Offline path survey. Candidate rotations preserve the shoulder pin and
// the exact contact point of the striking face. No production state is written.
#define main RunContactMain
#include "RunContact.inl"
#undef main
namespace HammerPlan{
using namespace RunContact;
void Adjust(FMachine& M,double Angle){
    auto& A=M.Shoulder[0];
    auto& B=M.Elbow[0];
    const FVector Pivot=A.GetLocation();
    const FVector Axis=(M.HammerFace-Pivot).GetSafeNormal();
    const FQuat Q(Axis,Angle*Rad);
    A=FTransform(Q*A.GetRotation(),Pivot);
    B=FTransform(Q*B.GetRotation(),Pivot+Q.RotateVector(B.GetLocation()-Pivot));
    M.LeftHand=FTransform(Q*M.LeftHand.GetRotation(),Pivot+Q.RotateVector(M.LeftHand.GetLocation()-Pivot));
    M.Palm=Pivot+Q.RotateVector(M.Palm-Pivot);
    M.HammerAxis=Q.RotateVector(M.HammerAxis);
}
void Unwind(FMachine& M,double Turn){
    auto& B=M.Elbow[0];
    const FVector Axis=(M.HammerFace-B.GetLocation()).GetSafeNormal();
    FQuat Q(Axis,Turn*Rad);
    B=FTransform(Q*B.GetRotation(),B.GetLocation());
    M.HammerAxis=Q.RotateVector(M.HammerAxis);
}
void ChestTurn(FMachine& M,double Angle,bool Reach=false){
    const auto Anchor=M.Chest.GetLocation();
    const FQuat Q(((Reach?M.Elbow[0]:M.Shoulder[0]).GetLocation()-Anchor).GetSafeNormal(),Angle*Rad);
    auto Pivot=[&](FVector P){return Anchor+Q.RotateVector(P-Anchor);};
    for(auto* Joint:{&M.Chest,&M.Head,&M.Shoulder[1],&M.Elbow[1],&M.Tool})*Joint=FTransform((Q*Joint->GetRotation()).GetNormalized(),Pivot(Joint->GetLocation()));
    M.Knuckles=Pivot(M.Knuckles);
    if(Reach)M.Shoulder[0]=FTransform((Q*M.Shoulder[0].GetRotation()).GetNormalized(),Pivot(M.Shoulder[0].GetLocation()));
}
int ChestSurvey(bool Moving,bool Reach){
    Grid G;G.Prepare(1);
    FSounding S;Set(S,1,0,Moving?133.9:58.,1,ELeviathan::Recover,16.f);
    for(int K=0;K<(Moving?350:236);++K){
        FOrder O;
        if(Moving){O.Line=K>=134&&K<201;O.Dash=!K;O.Forward=K<270;O.Sprint=K<270;}
        else O.Line=K<117;
        Beat(S,O);
        if(K%3||K<(Moving?174:82))continue;
        auto& M=S.Physics.Machine;
        const auto Before=M;
        printf("%d t%.3f ",K,1.-S.Sweep/1.01);
        for(int Angle=-80;Angle<=80;Angle+=5){
            ChestTurn(M,Angle,Reach);
            G.Self(S,K);
            int Mask=0;
            for(auto& [Key,Hit]:G.Contact){
                if(Key.find("Head")!=std::string::npos||Key.find("Hull")!=std::string::npos)Mask|=1;
                else if(Key.find("RotorP")!=std::string::npos||Key.find("CapP")!=std::string::npos)Mask|=2;
                else Mask|=4;
            }
            printf("%c",Mask?char('0'+Mask):'.');G.Contact.clear();M=Before;
        }
        printf("\n");fflush(stdout);
    }
    return 0;
}
int Combo(){
    Grid G;G.Prepare(1);
    FSounding S;Set(S,1,0,58.,1,ELeviathan::Recover,16.f);
    for(int K=0;K<218;++K){
        FOrder O;O.Line=K<117;Beat(S,O);
        if(K!=100&&K!=130&&K!=143&&K!=148&&K!=151&&K!=155&&K!=159&&K!=175&&K!=183)continue;
        auto& M=S.Physics.Machine;
        const auto Before=M;
        double Best=1e9,Ignore=1e9;
        for(int Spin=-20;Spin<=40;Spin+=5)
        for(int Chest=-40;Chest<=50;Chest+=5)
        for(int Angle=-35;Angle<=35;Angle+=5){
            const double Cost=Angle*Angle+.4*Chest*Chest+Spin*Spin;
            if(Cost>=Best&&Cost>=Ignore)continue;
            Adjust(M,Angle);Unwind(M,Spin);ChestTurn(M,Chest);
            const double Down=-M.HammerAxis.Z;
            if(Down>.725){
                G.Self(S,K);
                int Mask=0;
                for(auto& [Key,Hit]:G.Contact){
                    if(Key.find("RotorP")!=std::string::npos||Key.find("CapP")!=std::string::npos)Mask|=2;
                    else Mask|=1;
                }
                if((Cost<Best&&!Mask)||(Cost<Ignore&&!(Mask&1))){
                    if(!Mask)Best=Cost;
                    if(!(Mask&1)&&Cost<Ignore)Ignore=Cost;
                    printf("t%d a%d c%d s%d down%.2f mask%d cost%.0f\n",K,Angle,Chest,Spin,Down,Mask,Cost);
                }
                G.Contact.clear();
            }
            M=Before;
        }
        printf("END t%d cost%.0f partial%.0f\n",K,Best,Ignore);fflush(stdout);
    }
    return 0;
}
int Orbit(){
    Grid G;G.Prepare(1);
    FSounding S;Set(S,1,0,58.,1,ELeviathan::Recover,16.f);
    for(int K=0;K<220;++K){
        FOrder O;O.Line=K<117;Beat(S,O);
        if(K%7||K<126||K>209)continue;
        auto& M=S.Physics.Machine;
        const auto Before=M;
        printf("%d t%.3f ",K,1.-S.Sweep/1.01);
        int Count=0;
        for(int Angle=-45;Angle<=45;Angle+=15){
            for(int Spin=-96;Spin<=96;Spin+=8){
                Adjust(M,Angle);Unwind(M,Spin);
                G.Self(S,K);
                int Mask=0;
                for(auto& [Key,Hit]:G.Contact){
                    if(Key.find("Head")!=std::string::npos||Key.find("Hull")!=std::string::npos)Mask|=1;
                    else if(Key.find("Rotor")!=std::string::npos)Mask|=2;
                    else Mask|=4;
                }
                if(!Mask){++Count;printf(" %d/%d/%.2f",Angle,Spin,-M.HammerAxis.Z);}
                G.Contact.clear();M=Before;
            }
        }
        printf(" count%d\n",Count);fflush(stdout);
    }
    return 0;
}
int Scan(bool Moving){
    Grid G;G.Prepare(1);
    FSounding S;Set(S,1,0,Moving?133.9:58.,1,ELeviathan::Recover,16.f);
    for(int K=0;K<(Moving?345:226);++K){
        FOrder O;
        if(Moving){O.Line=K>=134&&K<201;O.Dash=!K;O.Forward=K<270;O.Sprint=K<270;}
        else O.Line=K<117;
        Beat(S,O);
        if(K%4||K<(Moving?174:82))continue;
        const auto Before=S.Physics.Machine;
        auto& M=S.Physics.Machine;
        printf("%d t%.2f arm%.1f touch%.2f wind%.2f ",K,1.-S.Sweep/1.01,std::asin(M.UpperLocal[0].RotateVector(FVector::DownVector).Y)/Rad,-M.HammerAxis.Z,S.Physics.Machine.CrestClearance);
        for(int Angle=-80;Angle<=80;Angle+=5){
            Adjust(M,Angle);
            G.Self(S,K);
            int Mask=0;
            for(auto& [Key,Hit]:G.Contact){
                if(Key.find("Head")!=std::string::npos||Key.find("Hull")!=std::string::npos)Mask|=1;
                else if(Key.find("Rotor")!=std::string::npos)Mask|=2;
                else Mask|=4;
            }
            printf("%c",Mask?char('0'+Mask):(-M.HammerAxis.Z>.7?'X':'.'));
            G.Contact.clear();M=Before;
        }
        printf("\n");fflush(stdout);
    }
    return 0;
}
}
int main(int argc,char** argv){
    for(int I=0;I<3;I++)if(!Carapace::Prepare(I))return 2;
    const std::string Mode=argc>1?argv[1]:"scan";
    if(Mode=="chest"||Mode=="chestrun"||Mode=="pole"||Mode=="polerun")return HammerPlan::ChestSurvey(Mode=="chestrun"||Mode=="polerun",Mode=="pole"||Mode=="polerun");
    if(Mode=="combo")return HammerPlan::Combo();
    if(Mode=="orbit")return HammerPlan::Orbit();
    if(Mode=="scan"||Mode=="scanrun")return HammerPlan::Scan(Mode=="scanrun");
    return RunContactMain(argc,argv);
}
