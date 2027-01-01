// Offline checks consume the shipped UTH vertices in the live articulated pose.
// No collision proxy used by the swim planner is reused as a ground truth.
namespace BathymetryAudit
{
    // Horizontal distance to the shallows required for a given draught.
    double RequiredRun(double Z)
    {
        if(Z<=10.3)return 0.;
        if(Z>116.)return 1.e6;
        double L=6.,R=84.;
        for(int K=0;K<16;++K){
            const double X=(L+R)*.5;
            if(OceanState::WaterDepth({166.,215.36-X,0.})<Z)L=X;else R=X;
        }
        return R;
    }
    struct FEnvelope
    {
        double Bottom=0.,Keel=0.,Reach=0.,Run=0.,MinGap=1.e8;
        int Slot=-1,Count=0;
        void Capture(const FSounding& S)
        {
            const auto& D=S.Physics;
            const auto& A=D.Animal;
            const auto& Mesh=*Carapace::Hulls(A.Variant);
            for(int I=0;I<A.Num;++I){
                const auto& Pose=A.Link[I];
                for(const auto& P:Mesh.Link[I].Positions){
                    const FVector Q=Pose.TransformPosition(FVector(P));
                    const double R=FVector::Dist2D(Q,S.Foe);
                    Reach=FMath::Max(Reach,R);
                    Bottom=FMath::Max(Bottom,-Q.Z);
                    Keel=FMath::Max(Keel,D.Depth-Q.Z);
                    MinGap=FMath::Min(MinGap,Q.Z+OceanState::WaterDepth(Q));
                    const double Need=Run-R;
                    if(Need<0.||(Need<=84.&&OceanState::WaterDepth({166.,215.36-Need,0.})<5.-Q.Z)){
                        Run=R+RequiredRun(5.-Q.Z);
                        Slot=I;
                    }
                }
            }
            ++Count;
        }
    };
    struct FBedCertificate
    {
        long long Poses=0,Leaves=0,Triangles=0;
        double Lower=1.e8,Upper=1.e8;
        int Slot=-1;
        // Independent double-precision survey. The lowest z in a box plus
        // its shallowest depth bounds every point of every triangle it holds.
        static double Bound(FVector L,FVector H)
        {
            const double Y=std::max(H.Y,-L.Y);
            const double DX=std::max({0.,L.X+228.15,-277.85-H.X});
            const double DY=std::max({0.,143.8-Y,L.Y-196.2,-196.2-H.Y});
            const double Edge=std::min(215.36-Y,std::sqrt(DX*DX+DY*DY));
            const double T=std::clamp((Edge-6.)/78.,0.,1.);
            return L.Z+10.3+105.7*T*T*(3.-2.*T);
        }
        void Face(FVector A,FVector B,FVector C,int I,int Level=0)
        {
            const double Floor=Bound(A.ComponentMin(B).ComponentMin(C),A.ComponentMax(B).ComponentMax(C));
            if(Floor>=Upper)return;
            Upper=std::min({Upper,A.Z+OceanState::WaterDepth(A),B.Z+OceanState::WaterDepth(B),C.Z+OceanState::WaterDepth(C)});
            const bool Straddles=Floor<0.&&Upper>=0.;
            if((Straddles||Floor<Upper-.06)&&Level<(Straddles?12:6)&&Floor<Lower){
                const FVector AB=(A+B)*.5,AC=(A+C)*.5,BC=(B+C)*.5;
                Face(A,AB,AC,I,Level+1);Face(B,AB,BC,I,Level+1);Face(C,AC,BC,I,Level+1);Face(AB,AC,BC,I,Level+1);
                return;
            }
            if(Floor<Lower){Lower=Floor;Slot=I;}
        }
        void Check(const FSounding& S)
        {
            const auto& A=S.Physics.Animal;
            const auto& Mesh=*Carapace::Hulls(A.Variant);
            ++Poses;
            for(int I=0;I<A.Num;++I){
                const auto& M=Mesh.Link[I];
                const auto& T=A.Link[I];
                auto Axis=[&](FVector V){
                    const auto U=T.GetRotation().RotateVector(V);
                    return FVector(std::abs(U.X),std::abs(U.Y),std::abs(U.Z));
                };
                const auto X=Axis({1,0,0}),Y=Axis({0,1,0}),Z=Axis({0,0,1});
                uint32 Stack[48]{},N=1;
                while(N){
                    const uint32 At=Stack[--N];
                    const auto& Node=M.Tree[At];
                    const FVector L(Node.Lo),H(Node.Hi);
                    const auto Centre=T.TransformPosition(.5*(H+L));
                    const auto Half=.5*(H-L);
                    const auto Extent=X*Half.X+Y*Half.Y+Z*Half.Z;
                    if(Bound(Centre-Extent,Centre+Extent)>=Upper)continue;
                    if(!Node.Count){Stack[N++]=Node.Right;Stack[N++]=At+1;continue;}
                    ++Leaves;
                    auto Map=[&](int J){return T.TransformPosition(FVector(M.Positions[J]));};
                    for(uint32 J=Node.Right;J<Node.Right+Node.Count;++J){
                        ++Triangles;
                        const auto& Tri=M.Faces[J];
                        Face(Map(Tri.A),Map(Tri.B),Map(Tri.C),I);
                    }
                }
            }
        }
    };
    // Put both ends of a long passage on the admitted limit. Mirroring
    // direction and switching dive side exercises both quay and both aprons.
    void Place(FSounding& S,int Creature,int Side,bool Gate,double Lane,int Angle)
    {
        const double X=Gate?-294.:13.;
        const double Y=Lane*Side;
        S.Foe={Gate?184.:343.,Y,0.};
        S.FoeYaw=float(Angle);
        S.Pattern=Side>0?1:0;
        double A=-62.,B=62.;
        for(int N=0;N<36;++N){
            const double Shift=(A+B)*.5;
            S.Pilot={X,Y+Shift,0.};
            const FVector Direction=(S.Foe-S.Pilot).GetSafeNormal2D().RotateAngleAxis(Side>0?-34.:38.,{0.,0.,1.});
            if(S.Pilot.Y+Direction.Y*(Creature==1?43.:48.)<Y)A=Shift;else B=Shift;
        }
        S.Physics.Initialize(S);
        S.Attack(ELeviathan::Plunge,1.3f);
    }
    int Edge()
    {
        int Misses=0,Starts=0,Shots=0;
        long long Steps=0;
        constexpr double Margin=.40;
        for(int K=0;K<3;++K)for(int Test=0;Test<4;++Test){
            const bool Gate=Test&1,Kick=Test>=2;
            FBedCertificate Bed;
            double Roll=0.,Drift=0.,Jump=0.;
            int Blocked=0,False=0,Stranded=0,Launched=0,Wrong=0;
            for(int Sign:{-1,1})for(int Cycle=0;Cycle<4;++Cycle){
                FSounding S;
                S.Region=(Cycle+K)%3;S.Opt.Level=Cycle%3;S.Clock=Cycle*3.17f;
                TrialLab::Set(S,K,K,103.,1);
                const double Beam=K==0?137.5:K==1?142.5:119.;
                const double Limit=(Gate?143.8:215.36)-Beam;
                Place(S,K,Sign,Gate,Limit+Margin,Cycle*90);
                Wrong+=int(S.Move!=ELeviathan::Trace);
                Place(S,K,Sign,Gate,Limit-Margin,Cycle*90);
                if(S.Move!=ELeviathan::Plunge){++Blocked;continue;}
                ++Starts;
                bool Immersed=false,Impulse=false;
                const auto& P=S.Physics;
                for(int I=0;I<2350&&S.Playing();++I){
                    if(Kick&&!Impulse&&S.Move==ELeviathan::Plunge&&S.MoveRatio()>(Gate?.89:.64)){
                        S.FoeV.Y+=Sign*(18.+Cycle*7.);
                        Impulse=true;++Shots;
                    }
                    const double Old=P.VerticalSpeed;
                    TrialLab::Beat(S);
                    Bed.Check(S);
                    Jump=std::max(Jump,std::abs(P.VerticalSpeed-Old));
                    Drift=std::max(Drift,std::abs(S.Foe.Y)-Limit);
                    Roll=std::max(Roll,-double(P.Depth));
                    if(S.Underwater())Immersed=true;
                    if(P.InAir){++Launched;break;}
                }
                if(!Immersed)++False;
                if(Kick&&!Impulse)++Stranded;
            }
            const bool Ok=Bed.Lower>=5.&&Jump<1.5&&Launched==8&&!Wrong&&!Blocked&&!False&&!Stranded;
            std::printf("K%d gate%d impulse%d poses%lld checkedLeaves%lld testedFaces%lld bedGap[%.4f,%.4f] part%d limitCross%.3f depth%.3f deltaV%.4f vetoErr%d denied%d dry%d noImpulse%d launches%d %s\n",
                K+1,int(Gate),int(Kick),Bed.Poses,Bed.Leaves,Bed.Triangles,Bed.Lower,Bed.Upper,Bed.Slot,Drift,Roll,Jump,Wrong,Blocked,False,Stranded,Launched,Ok?"PASS":"FAIL");
            Steps+=Bed.Poses;
            Misses+=!Ok;
        }
        std::printf("Edge sweep starts%d counterexamples%d impulses%d 120HzPoses%lld failures%d\n",Starts,96,Shots,Steps,Misses);
        return Misses?1:0;
    }

    int Tangents()
    {
        int Bad=0;
        for(int K=0;K<3;++K)for(int Trial=0;Trial<2;++Trial){
            FBedCertificate Bed;
            const double Width=K==0?137.5:K==1?142.5:119.;
            const double Span=K==1?43.:48.;
            int Cases=0,Rejected=0,Complete=0,Tight=0;
            double Depth=0.,DeltaV=0.;
            for(int Side:{-1,1})for(int Angle=0;Angle<24;++Angle)for(int Cycle=0;Cycle<4;++Cycle){
                const double Range=Cycle<2?48.:96.;
                const double Twist=Cycle%2?-34.:38.;
                const auto N=FRotator(0.,Angle*15.,0.).Vector();
                const auto Offset=N.RotateAngleAxis(Twist,{0.,0.,1.})*Span-N*Range;
                const double Outer=215.36-Width-.12;
                const double Y=Side*Outer-Side*std::max(0.,Side*Offset.Y);
                if(std::abs(Y)>Outer+.001||std::abs(Y+Offset.Y)>Outer+.001)continue;
                FSounding S;
                S.Region=(Angle+K)%3;S.Opt.Level=Cycle%3;S.Clock=Angle*.4155f+Cycle*.39f;
                TrialLab::Set(S,K,K,111.,1);
                S.Foe={260.,Y,0.};S.FoeYaw=Angle*15.f-180.f;
                S.Pattern=Cycle%2;S.Pilot=S.Foe-N*Range;
                S.Physics.Initialize(S);
                S.Attack(ELeviathan::Plunge,1.4f);
                if(S.Move!=ELeviathan::Plunge){++Rejected;continue;}
                ++Cases;
                bool Force=false,Under=false;
                for(int I=0;I<1600&&S.Playing();++I){
                    if(Trial&&!Force&&S.Move==ELeviathan::Plunge&&S.MoveRatio()>.79){
                        S.FoeV.Y+=Side*35.;Force=true;
                    }
                    const double Old=S.Physics.VerticalSpeed;
                    TrialLab::Beat(S);
                    const double Gap=Bed.Lower;
                    Bed.Check(S);
                    if(Bed.Lower<Gap-.2&&Bed.Lower<4.)
                        std::printf("  contact K%d impulse%d angle%d side%d cycle%d tick%d y%.2f depth%.3f part%d gap%.3f\n",
                             K+1,Trial,Angle*15,Side,Cycle,I,S.Foe.Y,S.Physics.Depth,Bed.Slot,Bed.Lower);
                    DeltaV=std::max(DeltaV,std::abs(S.Physics.VerticalSpeed-Old));
                    Depth=std::max(Depth,-double(S.Physics.Depth));
                    Under|=S.Underwater();
                    if(S.Physics.InAir){
                        Complete+=(!Trial||Force);
                        Tight+=!Under;
                        break;
                    }
                }
            }
            const bool Pass=Cases==192&&!Rejected&&Complete==Cases&&!Tight&&Bed.Lower>=5.&&DeltaV<1.5;
            std::printf("Tangent K%d impulse%d starts%d refused%d apex%d partial%d poses%lld bedGap[%.4f,%.4f] part%d depth%.3f deltaV%.5f %s\n",
                K+1,Trial,Cases,Rejected,Complete,Tight,Bed.Poses,Bed.Lower,Bed.Upper,Bed.Slot,Depth,DeltaV,Pass?"PASS":"FAIL");
            Bad+=!Pass;
        }
        return Bad;
    }

    int Keel(bool Details)
    {
        int Errors=0;
        std::vector<double> Costs;
        for(int K=0;K<3;++K)for(int Site=0;Site<4;++Site){
            FBedCertificate Rest;
            int Wins=0,Hits=0;
            double Deep=0.,Shallow=1.e8,Highest=-1.e8,Lowest=1.e8,Shake=0.,Pulse=0.;
            int PeakT=-1,PeakD=-1;double V0=0.,V1=0.,DepthAt=0.;
            for(int D=0;D<8;++D){
                FSounding S;
                S.Region=D%3;S.Clock=D*.404f;
                TrialLab::Set(S,K,K,170.,1);
                S.FoeYaw=float(D*45);
                S.Foe=Site==1?FVector(211.,159.,0.):Site==2?FVector(-253.,-93.,0.):Site==3?FVector(110.,-120.,0.):FVector(137.,0.,0.);
                S.Physics.Initialize(S);
                S.DamageFoe(4096.f,0.f);
                auto& P=S.Physics;
                Wins+=S.Page==EWatch::Victory&&S.Move==ELeviathan::Sunk;
                const auto First=P.Animal.Link[0].GetLocation();
                double Last=First.Z,Pace=0.;
                for(int I=0;I<1020;++I){
                    const auto Begin=std::chrono::steady_clock::now();
                    TrialLab::Beat(S);
                    Costs.push_back(std::chrono::duration<double,std::milli>(std::chrono::steady_clock::now()-Begin).count());
                    Rest.Check(S);
                    double Z=P.Animal.Link[0].GetLocation().Z;
                    const double Now=(Z-Last)/TrialLab::Tick;
                    if(Details&&K==2&&Site==2&&D==7&&I<61&&I>=8){
                        std::printf(" trace t%d z%.4f depth%.5f vz%.5f speed%.4f bearing%.5f room%.4f\n",I,Z,P.Depth,P.VerticalSpeed,Now,P.Animal.Feet[0].Plant,Carapace::KeelRoom(P.Animal,3.));
                    }
                    if(std::abs(Now-Pace)>Shake){PeakT=I;PeakD=D;V0=Pace;V1=Now;DepthAt=P.Depth;}
                    Shake=std::max(Shake,std::abs(Now-Pace));
                    Pulse=std::max(Pulse,std::abs(Now));
                    Last=Z;Pace=Now;
                }
                FBedCertificate Final;
                Final.Check(S);
                Deep=std::max(Deep,-double(P.Depth));
                Shallow=std::min(Shallow,-double(P.Depth));
                Lowest=std::min(Lowest,Final.Lower);Highest=std::max(Highest,Final.Upper);
                Hits+=Final.Lower>=-.0005;
            }
            std::printf("  peak K%d site%d angle%d frame%d V %.3f..%.3f depth%.3f\n",K+1,Site,PeakD*45,PeakT,V0,V1,DepthAt);
            const bool Ok=Rest.Lower>=-.0005&&Wins==8&&Hits==8&&Shake<3.&&Pulse<28.;
            Errors+=!Ok;
            std::printf("Rest K%d site%d wins%d out%d poses%lld worst[%.9f,%.9f] part%d last%.3f..%.3f depth%.3f..%.3f speed%.3f change%.3f %s\n",
                K+1,Site,Wins,Hits,Rest.Poses,Rest.Lower,Rest.Upper,Rest.Slot,Lowest,Highest,Shallow,Deep,Pulse,Shake,Ok?"PASS":"FAIL");
        }
        std::sort(Costs.begin(),Costs.end());
        std::printf("Defeat single body 120Hz no rendering n%zu p50/p95/p99/peak %.5f/%.5f/%.5f/%.5fms errors%d\n",
            Costs.size(),Costs[Costs.size()/2],Costs[size_t(.95*Costs.size())],Costs[size_t(.99*Costs.size())],Costs.back(),Errors);
        return Errors?1:0;
    }

    int Envelope()
    {
        int Errors=0;
        for(int Creature=0;Creature<3;++Creature)for(int Distance:{58,182,370}){
            FSounding S;
            S.Region=(Creature+Distance)%3;
            S.Opt.Level=Distance==58?0:2;
            S.Clock=Distance*.21f;
            TrialLab::Set(S,2,Creature,Distance,2,ELeviathan::Plunge,1.3f);
            FEnvelope Passage[3];
            for(int I=0;I<2100&&S.Playing();++I){
                TrialLab::Beat(S);
                if(S.Physics.InAir)break;
                if(S.Move!=ELeviathan::Plunge&&S.Move!=ELeviathan::Breach)break;
                if(I%5)continue;
                const int Stage=S.Move==ELeviathan::Breach?2:S.MoveRatio()<.48f?0:1;
                Passage[Stage].Capture(S);
            }
            for(int I=0;I<3;++I){
                const auto& E=Passage[I];
                if(E.Count==0||E.MinGap<5.)++Errors;
                std::printf("K%d range%d stage%d poses%d draught%.3f belowPivot%.3f radius%.3f wetBeam%.3f bone%d gap%.3f\n",Creature+1,Distance,I,E.Count,E.Bottom,E.Keel,E.Reach,E.Run,E.Slot,E.MinGap);
            }
        }
        return Errors?1:0;
    }
}
