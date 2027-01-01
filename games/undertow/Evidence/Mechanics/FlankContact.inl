// Accepted-step kinematics for an unloaded running wrist at a moving hull.
// Replays the Flank0 driving course without hooking live gameplay callbacks.
namespace WristReview
{
    using namespace Carapace;
    using namespace Carapace::Pressure;
    constexpr double Hz=120.;
    struct Arm {
        FTransform Previous[FAbyssBind::Capacity];
        FTransform Chest,Shoulder,Fore,Ship;
        FVector Pilot;
        double Peak=0.,WorstVel=0.,MaxShift=0.,MaxEdge=0.,Curl=0.,ContactArm=0.,ContactBase=0.;
        int Presses=0;
        int At=0,Part=-1,Deck=0,Skipped=0;
        void Inspect(FSounding& S,int Frame,bool Verbose){
            const auto& P=S.Physics;
            const auto& M=P.Machine;
            auto& B=Armour[S.FrameId]->Bones;
            FBody Driver,Hull;
            Driver.Driver(S);Hull.Ferry(S);
            FTouch Hit;
            Deck+=Intersects(Driver,Hull,FVector::ZeroVector,Hit);
            const FTransform ShipPose=FerryProof::Vessel(S);
            const double Distance=FVector::Dist2D(S.Pilot,S.Boat);
            const double ShoulderRate=Frame?Shoulder.GetRotation().AngularDistance(M.Shoulder[0].GetRotation())*Hz:0.;
            const double ForeRate=Frame?Fore.GetRotation().AngularDistance(M.Elbow[0].GetRotation())*Hz:0.;
            const double PilotSpeed=Frame?(S.Pilot-Pilot).Size2D()*Hz:0.;
            double Max=0.,Local=0.;
            int Worst=-1;
            for(int I=0;I<Driver.Count;I++){
                const auto& Q=Driver.Member[I];
                const int J=Q.Id;
                if(B.Side[J]>=-1)continue;
                auto& Last=Previous[J];
                if(Frame&&Distance<69.){
                    const FVector Centre=(FVector(Q.Surface->Tree[0].Lo)+FVector(Q.Surface->Tree[0].Hi))*.5;
                    const FVector Point=Q.Pose.TransformPosition(Centre),Old=Last.TransformPosition(Centre);
                    const FVector ForeLocal=M.Elbow[0].InverseTransformPosition(Point);
                    const auto V=(Point-Old)*Hz;
                    const auto Motion=(M.Chest.TransformPosition(Chest.InverseTransformPosition(Old))-Old)*Hz;
                    const double Speed=V.Size();
                    const double Relative=(V-Motion).Size();
                    if(Speed>Max){Max=Speed;Local=Relative;Worst=J;}
                    if(P.ContactSteps&&B.Id[J]=="CurlP"){
                        Curl=std::max(Curl,Speed);
                        ContactBase=std::max(ContactBase,PilotSpeed);
                        ContactArm=std::max(ContactArm,ForeRate);
                        ++Presses;
                    }
                    if(Frame>=118&&Frame<=145&&Verbose&&B.Id[J]=="CurlP"){
                        const FVector StepWorld=Point-Old;
                        const auto OldSocket=Shoulder.GetLocation(),Socket=M.Shoulder[0].GetLocation();
                        const FVector Root=Socket-OldSocket;
                        const FVector ArmSpan=M.Elbow[0].GetLocation()-Fore.GetLocation()-Root;
                        const FVector HandTurn=M.Elbow[0].TransformVectorNoScale(ForeLocal)-Fore.TransformVectorNoScale(ForeLocal);
                        const FVector Grip=StepWorld-Root-ArmSpan-HandTurn;
                        const FVector ShipStep=ShipPose.TransformPosition(Ship.InverseTransformPosition(Old))-Old;
                        const double Walk=(StepWorld-ShipStep).Size()*Hz;
                        printf("tick%d speed%.2f local%.2f ship%.2f shoulder%.2f sleeve%.2f fromBase%.2f reach%.2f turn%.2f finger%.2f contact%d displacement%.2f yaw%.2f active%.1f\n",
                            Frame,Speed,Relative,Walk,ShoulderRate,ForeRate,Root.Size()*Hz,ArmSpan.Size()*Hz,HandTurn.Size()*Hz,
                            Grip.Size()*Hz,P.ContactSteps,P.PilotCorrection.Size(),S.Heading,M.Fingers[0]);
                    }
                }
                Last=Q.Pose;
            }
            if(Frame&&Worst>=0){
                if(Max>Peak){Peak=Max;At=Frame;Part=Worst;}
                WorstVel=std::max(WorstVel,Local);
                MaxEdge=std::max(MaxEdge,ForeRate);
                MaxShift=std::max(MaxShift,PilotSpeed);
                if(Max>115.)Skipped++;
            }
            Chest=M.Chest;Shoulder=M.Shoulder[0];Fore=M.Elbow[0];Ship=ShipPose;Pilot=S.Pilot;
        }
    };
    int Sample(int Site,int Frame,bool Verbose,double Lever=14.,int LowerAt=0,bool Rated=false){
        FSounding S; FTactical Fleet; FReservoir Pool;
        S.Formation=0;S.Region=Site;S.FrameId=S.BeastId=Frame;
        S.Reset(EWatch::Battle);S.Clock=3.9f;S.Hidden=true;S.CameraMode=4;S.Locked=false;S.Left=S.Requested=0;
        S.Pilot=FVector(-125.,-85.,0.);S.Foe=FVector(322.,-137.,0.);
        S.Heading=0.f;S.Attack(ELeviathan::Recover,24.f);
        S.Pilot=S.Boat+FVector(Lever,-49.,0.);
        S.Heading=Lever==14.?104.f:90.f;S.Physics.Initialize(S);
        Pool.Bind(S,&Fleet);
        Arm Scan;
        Scan.Inspect(S,0,Verbose);
        for(int T=1;T<=840&&S.Page==EWatch::Battle;T++){
            S.Cues.Reset();FOrder O;
            if(T<=720){
                O.Forward=1.f;O.Sprint=T<520;
                O.Crouch=LowerAt>0&&T>=LowerAt&&T<465;
                const auto Aim=S.Boat+FRotator(0.,S.Physics.HullYaw,0.).Vector()*Lever;
                const auto Turn=FRotator::NormalizeAxis(float((Aim-S.Pilot).Rotation().Yaw-S.Heading));
                O.LookX=float(FMath::Clamp(double(Turn),-.67,.67)/(.05+.044*S.Opt.Sensitivity));
            }
            Fleet.Update(S,ActionTrials::Tick,O);
            Scan.Inspect(S,T,Verbose);
        }
        // Angular and centroid deltas are measured on accepted steps, separately
        // from material-point speed at the exact first contact.
        const bool Stable=!Rated||(Scan.ContactArm<4.5&&Scan.Curl<105.);
        const bool Pass=Scan.Deck==0&&Scan.Presses>0&&Stable;
        printf("%s flank R%d M%d arm%.1f lower%d peak%.2f at%d part%d local%.2f speed%.2f rate%.2f above115=%d crossings%d touch%d curl%.2f wrist%.3f base%.2f\n",
            Pass?"OK":"FAIL",Site,Frame+1,Lever,LowerAt,Scan.Peak,Scan.At,Scan.Part,Scan.WorstVel,Scan.MaxShift,Scan.MaxEdge,Scan.Skipped,Scan.Deck,
            Scan.Presses,Scan.Curl,Scan.ContactArm,Scan.ContactBase);
        fflush(stdout);return !Pass;
    }
}
int main(int argc,char** argv)
{
    for(int J=0;J<3;J++)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    int Fail=0;
    if(argc>1&&std::string(argv[1])=="wristlow"){
        for(int T:{1,65,85,110,138,190,285})for(double L:{-14.,0.,14.})
            Fail+=WristReview::Sample(0,2,false,L,T);
    }else if(argc>1&&std::string(argv[1])=="wristproof"){
        for(int R=0;R<3;R++)for(int M:{1,0,2}){
            // M03's forearm clears the raised deck on the original run.
            // Keep that negative control in flank0 and test a real low step here.
            Fail+=WristReview::Sample(R,M,!R&&M==1,14.,M==2?190:0,true);
        }
    }else if(argc>1&&std::string(argv[1])=="angles"){
        for(double L:{-14.,-7.,0.,7.,14.})for(int M:{1,0,2})Fail+=WristReview::Sample(0,M,false,L);
    }else for(int Site=0;Site<3;Site++)for(int Frame:{1,0,2})Fail+=WristReview::Sample(Site,Frame,Site==0&&Frame==1);
    return Fail?1:0;
}
