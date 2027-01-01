// Standalone geometry measurements only. The brute-distance check is deliberately independent of the run-time BVHs.
#ifdef _WIN32
extern "C" __declspec(dllimport) void* __stdcall GetCurrentThread();
extern "C" __declspec(dllimport) int __stdcall QueryThreadCycleTime(void*,unsigned long long*);
#pragma comment(lib,"kernel32.lib")
#endif
namespace FerryProof
{
    static unsigned long long ThreadCycles()
    {
        unsigned long long Cycles=0;
#ifdef _WIN32
        QueryThreadCycleTime(GetCurrentThread(),&Cycles);
#endif
        return Cycles;
    }
    using Clock=std::chrono::steady_clock;
    double Gap(const Carapace::FShell& Part,FVector Point)
    {
        double D=1.e12;
        for(const auto& T:Part.Faces){
            const FVector A(Part.Positions[T.A]),B(Part.Positions[T.B]),C(Part.Positions[T.C]);
            if(((B-A)^(C-A)).SizeSquared()<1.e-20)continue;
            D=FMath::Min(D,(Point-FMath::ClosestPointOnTriangleToPoint(Point,A,B,C)).SizeSquared());
        }
        return std::sqrt(D);
    }
    FTransform Vessel(const FSounding& S)
    {
        return FTransform(FRotator(S.Physics.Pitch,S.Physics.HullYaw,S.Physics.Roll),{S.Boat.X,S.Boat.Y,S.Physics.Heave});
    }
    struct FWaveTest
    {
        FSounding* Match;
        double Differential;
        int Samples=0;
        double Dist=0.;
        static FVector Lift(const void* Pointer,FVector At)
        {
            auto& Data=*const_cast<FWaveTest*>(static_cast<const FWaveTest*>(Pointer));
            const FSounding& S=*Data.Match;
            const FVector Local=Vessel(S).InverseTransformPosition(At);
            Data.Dist=FMath::Max(Data.Dist,FMath::Abs(FMath::Abs(Local.Y)-8.22));
            ++Data.Samples;
            return FVector(0.,0.,Data.Differential*(Local.Y>0.?1.:-1.));
        }
    };
    int Draft()
    {
        int Error=0;
        for(int World=0;World<3;++World)for(int Level=0;Level<3;++Level){
            FSounding S;S.Region=World;S.Opt.Level=Level;
            TrialLab::Set(S,0,0,148.,0);
            FWaveTest Data{&S,0.};
            S.Water.Context=&Data;S.Water.Displaced=&FWaveTest::Lift;
            auto& H=S.Physics;
            double Lowest=100.,Highest=-100.,Margin=100.,Peak=0.,Roll=0.,Pitch=0.,A=0.,Slip=0.;
            int Dry=0,Wash=0,Total=0;
            for(int Tick=0;Tick<14400;++Tick){
                S.Clock+=TrialLab::Tick;S.Elapsed+=TrialLab::Tick;
                const auto Old=Vessel(S);
                const int Before=Data.Samples;
                H.Hull(S,TrialLab::Tick);
                if(Data.Samples-Before!=10||FVector::Distance(Old.GetLocation(),H.PreviousHull.GetLocation())>1.e-7)++Error;
                auto Pose=Vessel(S);
                for(int Side:{-1,1})for(int X:{-24,-12,0,12,24}){
                    const FVector W(double(X),8.22*Side,0.);
                    const FVector Keel=Pose.TransformPosition(W-FVector(0.,0.,3.));
                    const FVector Path=Pose.TransformPosition(W+FVector(0.,0.,4.11));
                    const double D=OceanState::Height(S,Keel,false)-Keel.Z;
                    const double F=Path.Z-OceanState::Height(S,Path,false);
                    ++Total;A+=D;Dry+=D<=0.;Wash+=F<=0.;
                    Lowest=FMath::Min(Lowest,D);Highest=FMath::Max(Highest,D);
                    Margin=FMath::Min(Margin,F);
                }
                const double V=FVector::Dist2D(Pose.GetLocation(),Old.GetLocation())/TrialLab::Tick;
                Slip=FMath::Max(Slip,V);
                Peak=FMath::Max(Peak,FMath::Abs(double(H.Heave)));
                Roll=FMath::Max(Roll,FMath::Abs(double(H.Roll)));
                Pitch=FMath::Max(Pitch,FMath::Abs(double(H.Pitch)));
            }
            const double DraftMean=A/Total;
            std::printf("draft region%d level%d points%d min/mean/max%.3f/%.3f/%.3f dry%d reserve%.3f wash%d hull(M/P/R)%.3f/%.3f/%.3f peakSpeed%.3f sampleYError%.7f\n",
                World,Level,Total,Lowest,DraftMean,Highest,Dry,Margin,Wash,Peak,Pitch,Roll,Slip,Data.Dist);
            if(!S.Saved||FMath::Abs(DraftMean-3.)>.15||Data.Dist>1.e-5||Dry||Wash||Roll>24.||Slip>12.)++Error;
        }
        FSounding Left,Right;
        FWaveTest Port{&Left,-.5},Star{&Right,.5};
        for(auto* P:{&Port,&Star}){
            TrialLab::Set(*P->Match,0,0,148.,0);
            P->Match->Water.Context=P;P->Match->Water.Displaced=&FWaveTest::Lift;
        }
        for(int Tick=0;Tick<540;++Tick)for(auto* S:{&Left,&Right}){
            S->Clock+=TrialLab::Tick;S->Elapsed+=TrialLab::Tick;S->Physics.Hull(*S,TrialLab::Tick);
        }
        const double Target=2.*FMath::RadiansToDegrees(FMath::Atan(.50/8.22));
        const double Delta=Left.Physics.Roll-Right.Physics.Roll;
        if(FMath::Abs(Delta-Target)>.20)++Error;
        std::printf("Opposite 0.5m float perturbation expected differential %.3f actual %.3f deg, errors %d\n",Target,Delta,Error);
        return Error?1:0;
    }
    int Press()
    {
        int Count=0,Errors=0,Cues=0;
        double PeakGap=0.,PeakPitch=0.,PeakKick=0.,MinRoll=1000.;
        for(int Region=0;Region<3;++Region)for(int Angle:{0,52,110,180,217,291})
        for(int Side:{-1,1})for(int Mode:{-1,0,1}){
            FSounding S;S.Region=Region;
            TrialLab::Set(S,0,1,228.,0);
            auto& P=S.Physics;
            S.Boat={40.,16.,0.};P.HullYaw=float(Angle);
            P.Roll=Mode*12.f;P.Pitch=Mode*5.f;P.Heave=Mode*.86f;
            const auto Pose=Vessel(S);
            const FVector Lateral=FRotator(0,Angle+90,0).Vector()*Side;
            S.Pilot=S.Boat+Lateral*26.98;S.PilotV=-Lateral*31.;
            P.Initialize(S);
            const float Old=S.Shell;
            S.Cues.Reset();
            P.ContactMotion(S,TrialLab::Tick);
            P.ContactMotion(S,TrialLab::Tick);
            int Tick=0;
            for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Crash&&Cue.Surface==ContactSurface::Ferry){
                ++Tick;
                PeakGap=FMath::Max(PeakGap,Gap(Carapace::Harbour(Region).Ferry,Pose.InverseTransformPosition(Cue.At)));
            }
            if(Tick!=1||Old!=S.Shell||P.ShipImpulse*Side>=0.||FMath::Abs(P.ShipV.Size()-9.61)>.05||
               FVector::Dist2D(S.Boat,S.Pilot)<26.99)++Errors;
            PeakKick=FMath::Max(PeakKick,P.ShipV.Size());
            MinRoll=FMath::Min(MinRoll,FMath::Abs(double(P.ShipImpulse)));
            Cues+=Tick;
            P.ShipImpulse=0;P.Buoy.Rate=FVector::ZeroVector;
            const FVector Bow=Pose.TransformPosition({20.,Side*8.22,0.});
            P.PushHull(S,Bow,Pose.TransformVectorNoScale({0.,0.,-4.}));
            if(P.Buoy.Rate.X>=0.||P.Buoy.Rate.Z>=0.||P.ShipImpulse*Side<=0.)++Errors;
            PeakPitch=FMath::Max(PeakPitch,FMath::Abs(P.Buoy.Rate.X));
            P.ShipImpulse=Side*52.f;
            FBlow Contact;
            Contact.Direction=Pose.TransformVectorNoScale({0.,double(Side),0.});
            Contact.At=Pose.TransformPosition({3.,-Side*10.8,6.});
            Contact.Surface=ContactSurface::Ferry;
            P.Deflect(S,Contact,.61f,2,0);
            if(Side*P.ShipImpulse<52.f||S.Shell!=Old)++Errors;
            ++Count;
        }
        if(PeakGap>.001)++Errors;
        std::printf("side press cases%d cue%d maxSurfaceError=%.8fm maxDV%.3f minRollMoment%.3f pitchImpulse%.3f errors%d\n",
            Count,Cues,PeakGap,PeakKick,MinRoll,PeakPitch,Errors);
        return Errors?1:0;
    }
    int SecondaryRebound()
    {
        int Errors=0;
        for(int Frame=0;Frame<3;++Frame)for(int Brace=0;Brace<2;++Brace){
            FSounding S;
            S.FrameId=Frame;S.BeastId=2;S.Formation=1;S.Reset(EWatch::Battle);
            FTactical Group;Group.Begin(S);
            S.Pilot=FVector::ZeroVector;S.Foe=FVector(-206.,88.,0.);
            S.Physics.Initialize(S);
            auto& E=Group.Contact(S,0);
            E.Pilot=S.Pilot;E.Foe={60.,0.,0.};E.FoeYaw=180.f;E.FoeV=FVector::ZeroVector;
            E.Attack(ELeviathan::Bite,E.Beast().Windup);E.Physics.Initialize(E);
            const int Prev=S.Parries;const float HP=S.Health;
            int Trigger=0;double Pulse=0.,Reference=0.,Error=0.;
            for(int Step=0;Step<350;++Step){
                S.Fastened=Brace;S.Block=Brace?.24f:0.f;
                FSounding Direct=S;
                Direct.CopyOpponentFrom(E);
                FormationSim::Ferry(S,Direct);
                Direct.IntegrateEnemy(TrialLab::Tick);
                Group.Hunt(S,E,TrialLab::Tick);
                if(S.Parries>Prev||S.Health<HP){
                    Trigger=Step;
                    Pulse=S.Physics.Damper.Rate.Size();
                    Reference=Direct.Physics.Damper.Rate.Size();
                    Error=FVector::Distance(Direct.Physics.Damper.Rate,S.Physics.Damper.Rate);
                    break;
                }
            }
            const bool Changed=Trigger&&Reference>.01&&Error<.0001&&(Brace?S.Parries==Prev+1:S.Health<HP);
            Errors+=!Changed;
            std::printf("M%d brace%d off-focus K1 tick%d hp%.2f parry%d pulse%.5f expected%.5f error%.6f result%d\n",
                 Frame+1,Brace,Trigger,S.Health,S.Parries,Pulse,Reference,Error,Changed);
        }
        return Errors?1:0;
    }
    int Convoy(bool Details,bool Grid=false)
    {
        int Errors=0;
        double MaxCost=0.,PeakHeave=0.,PeakRoll=0.,Kick=0.;
        for(int Trial=0;Trial<6;++Trial)for(int Region=0;Region<3;++Region)for(int Mode=1;Mode<=2;++Mode){
            FSounding S;
            S.FrameId=Region;S.BeastId=Region;S.Region=Region;S.Formation=Mode;S.Opt.Level=Trial==0?0:1;
            S.Reset(EWatch::Battle);
            FTactical Group;Group.Begin(S);
            FReservoir Pool;
            if(Grid)Pool.Bind(S,&Group);
            if(Trial==0){
                for(int I=0;I<3;++I){
                    const double Angle=30.+I*120.;
                    auto& E=Group.Contact(S,I);
                    E.Foe=S.Boat+FRotator(0,Angle,0).Vector()*(I==1?90.:112.);
                    E.FoeYaw=FRotator::NormalizeAxis(float(Angle+180.));
                    E.Attack(ELeviathan::Rush,5.9f);
                    E.Physics.Initialize(E);
                }
                for(int I=0;I<=Group.Friends;++I){
                    auto& P=I==0?S:Group.Escorts[I-1];
                    P.Pilot=FVector(-302.,double(I-1)*83.,0.);
                    P.Heading=(P.Foe-P.Pilot).Rotation().Yaw;
                    P.Physics.Initialize(P);
                }
            }else if(Trial==1||Trial>=3){
                // Trials 4/5 keep the original shallow wing starts to check
                // the veto. For 1/3 translate each entire flank engagement
                // into the channel, keeping relative headings and range.
                if(Trial<4)for(int I=0;I<2;++I){
                    const FVector Delta=I?FVector(-5.,-83.,0.):FVector(-96.,80.,0.);
                    auto& E=Group.Tracks[I];
                    E.Foe+=Delta;E.Pilot+=Delta;E.Physics.Initialize(E);
                    if(I<Group.Friends){
                        auto& P=Group.Escorts[I];
                        P.Foe+=Delta;P.Pilot+=Delta;P.Physics.Initialize(P);
                    }
                }
                for(int I=0;I<3;++I){
                    auto& E=Group.Contact(S,I);
                    const auto V=E.FoeV,X=E.Foe;
                    E.Cues.Reset();
                    E.Attack(ELeviathan::Plunge,1.56f);
                    const bool Swim=Trial<4||I==Region;
                    int Calls=0;
                    for(const auto& C:E.Cues)Calls+=int(C.Kind==EBeat::Dive);
                    if(E.Move!=(Swim?ELeviathan::Plunge:ELeviathan::Trace)||Calls!=int(Swim)||
                       !E.Foe.Equals(X)||!E.FoeV.Equals(V))++Errors;
                }
                // Same committed emergence points, but the escort starts
                // astern of the convoy, too far to brace the leader's attack.
                if(Trial==3||Trial==5)for(int I=0;I<Group.Friends;++I){
                    auto& P=Group.Escorts[I];
                    P.Pilot={-302.,double(I*2-1)*142.,0.};P.Physics.Initialize(P);
                }
            }
            int Boats=0,Cues=0,Swaps=0;
            int Phases[3]={-1,-1,-1};
            bool Immersed[3]{},Air[3]{},Flying[3]{},Thrown[3]{},Countered[3]{};
            int LastParry=0,ParryFrame=-800;
            std::vector<double> Times,Cycles;
            double Peak=0.,CyclesAtPeak=0.,PoolAtPeak=0.,PeakCycles=0.,TimeAtCost=0.;
            int PeakTick=0,CostTick=0;
            const float H0=S.Shell;
            double Roll=0.,Heave=0.,Wet[3]{};
            const int Steps=Trial==0?450:Trial==2?2100:1580;
            for(int Tick=0;Tick<Steps&&S.Page==EWatch::Battle;++Tick){
                if((Tick==58||Tick==155||Tick==642||Tick==983)&&Group.Cycle(S))++Swaps;
                const double Previous=S.Shell;
                const FOrder O=Trial==2?S.Autopilot(true):FOrder{};
                S.Cues.Reset();
                const double PriorSolve=Pool.Cost;
                const auto Counter=ThreadCycles();
                const auto Begin=Clock::now();
                Group.Update(S,TrialLab::Tick,O);
                const double Cost=std::chrono::duration<double,std::milli>(Clock::now()-Begin).count();
                const double Work=double(ThreadCycles()-Counter)/1.e6;
                Times.push_back(Cost);Cycles.push_back(Work);MaxCost=FMath::Max(MaxCost,Cost);
                if(Cost>Peak){Peak=Cost;CyclesAtPeak=Work;PoolAtPeak=(Pool.Cost-PriorSolve)*1000.;PeakTick=Tick;}
                if(Work>PeakCycles){PeakCycles=Work;TimeAtCost=Cost;CostTick=Tick;}
                int ThisFrame=0;
                for(const auto& C:S.Cues)if(C.Kind==EBeat::Crash&&C.Surface==ContactSurface::Ferry&&C.Weapon<0)++ThisFrame;
                if(S.Shell<Previous){
                    Boats+=int(std::round((Previous-S.Shell)/(Trial==0?20.3:35.)));
                    Cues+=ThisFrame;
                }
                if(S.Physics.PreviousHull.GetLocation().Size()<.01||!std::isfinite(S.Physics.Roll))++Errors;
                Roll=FMath::Max(Roll,FMath::Abs(double(S.Physics.Roll)));
                Heave=FMath::Max(Heave,FMath::Abs(double(S.Physics.Heave)));
                Kick=FMath::Max(Kick,S.Physics.ShipV.Size());
                const int Count=S.Parries+Group.Escorts[0].Parries+Group.Escorts[1].Parries;
                if(Count!=LastParry){ParryFrame=Tick;LastParry=Count;}
                for(int I=0;I<3;++I){
                    const auto& E=Group.Contact(S,I);
                    if(Details&&Trial==1&&Mode==2&&(I==0||Phases[I]==int(ELeviathan::Breach))&&Phases[I]!=int(E.Move))
                        std::printf("R%d K%d tick %d turn %d->%d z%.3f vz%.3f HP%.3f stun%.3f air%d crest%d lock%d wing%d/%d parries%d dT%d\n",
                           Region,I+1,Tick,Phases[I],int(E.Move),E.Physics.Depth,E.Physics.VerticalSpeed,E.Boss,E.Strain,E.Physics.InAir,E.Physics.Animal.Surfaced,
                           S.BeastId,Group.Escorts[0].BeastId,Group.Escorts[1].BeastId,Count,Tick-ParryFrame);
                    if(Phases[I]==int(ELeviathan::Breach)&&E.Move==ELeviathan::Exposed&&!E.Underwater()&&
                       E.Physics.VerticalSpeed>0.&&!Air[I]&&!E.Physics.InAir&&Tick-ParryFrame<=1&&E.Physics.Animal.Surfaced)
                        Countered[I]=true;
                    Phases[I]=int(E.Move);
                    if(Trial>=4&&I!=Region&&Tick<218&&(E.Underwater()||E.Physics.Depth< -13.||E.Move==ELeviathan::Plunge))++Errors;
                    if(E.Underwater())Immersed[I]=true;
                    if(Details&&Trial==1&&Mode==2&&E.Physics.InAir&&!Flying[I])
                        std::printf("R%d K%d FIRST AIR tick%d attack%d z%.3f vy%.3f tumble%.4f\n",Region,I+1,Tick,
                            int(E.Move),E.Physics.Depth,E.Physics.VerticalSpeed,E.Physics.Tumble);
                    if(E.Physics.InAir&&!Flying[I]){
                        if(E.Physics.Tumble>0.f)Thrown[I]=true;
                        else Air[I]=true;
                    }
                    Flying[I]=E.Physics.InAir;
                    if(E.Physics.Animal.Variant!=I||E.BeastId!=I)++Errors;
                    if(E.Physics.Animal.Covered&&E.Physics.Animal.Crown.Z>9.)++Errors;
                    Wet[I]=FMath::Max(Wet[I],double(E.Physics.BeastWater.Displaced));
                    if(E.Physics.BeastWater.Displaced<0.)++Errors;
                }
            }
            PeakRoll=FMath::Max(PeakRoll,Roll);PeakHeave=FMath::Max(PeakHeave,Heave);
            std::sort(Times.begin(),Times.end());
            std::sort(Cycles.begin(),Cycles.end());
            auto P=[&](double F){return Times[size_t(F*(Times.size()-1))];};
            std::printf("Mode%d R%d %dv3 frames%zu swaps%d ferry%d cues%d hullLoss%.2f roll%.2f heave%.2f covered%d%d%d air%d%d%d blocked%d%d%d thrown%d%d%d peakWet%.1f/%.1f/%.1f elapsedMs=%.4f/%.4f/%.4f/%.4f\n",
               Trial,Region,Mode==1?1:3,Times.size(),Swaps,Boats,Cues,H0-S.Shell,Roll,Heave,
               Immersed[0],Immersed[1],Immersed[2],Air[0],Air[1],Air[2],Countered[0],Countered[1],Countered[2],Thrown[0],Thrown[1],Thrown[2],Wet[0],Wet[1],Wet[2],P(.5),P(.95),P(.99),P(1.));
            std::printf("  timing R%d mode%d %dv3 elapsedPeak tick%d %.4fms water%.4f %.4fMcy threadPeak tick%d %.4fms %.4fMcy p99cycles%.4fMcy\n",
                Region,Trial,Mode==1?1:3,PeakTick,Peak,PoolAtPeak,CyclesAtPeak,CostTick,TimeAtCost,PeakCycles,Cycles[size_t(.99*(Cycles.size()-1))]);
            if(Grid){
                std::printf("  grid R%d mode%d %dv3 solverCalls%d elapsedMsPerSolve%.4f peak%.4f stamps%d explosions%d\n",
                  Region,Trial,Mode==1?1:3,Pool.Tick,Pool.Cost*1000./FMath::Max(1,Pool.Tick),Pool.Peak,Pool.Stamps,Pool.Waves);
                if(!Pool.Tick||Pool.Peak>2.821||Pool.Peak<.01||!Pool.Stamps)++Errors;
            }
            if(!Swaps||Roll>26.||Heave>8.)++Errors;
            if(Trial==0&&(Boats!=3||Cues!=3||FMath::Abs(double(H0-S.Shell)-60.9)>.01))++Errors;
            if(Trial>=4&&(!Immersed[Region]||!Air[Region]))++Errors;
            if(Trial==1||Trial==3)for(int I=0;I<3;++I){
                // The normal formation has four real interceptions. K02
                // can then be thrown by the braced escort; a throw is not
                // a successful breach even though both use ballistic flight.
                const bool Stopped=Trial==1&&Mode==2&&((Region>0&&I==0)||(Region!=1&&I==1));
                if(!Immersed[I]||Air[I]==Stopped||Countered[I]!=Stopped||(Stopped&&I==1&&!Thrown[I]))++Errors;
            }
        }
        std::printf("Convoy 36 cases peakMs%.4f peakRoll%.2f peakHeave%.3f peakV%.3f errors%d\n",MaxCost,PeakRoll,PeakHeave,Kick,Errors);
        return Errors?1:0;
    }
    int Ram(bool Detail)
    {
        for(int Region=0;Region<3;++Region)if(!Carapace::PrepareHarbour(Region))return 2;
        int Num=0,Miss=0,Near=0,Crashes=0,Doubles=0;
        double Worst=0.,Mean=0.,Min=100.,Hard=0.,Peak=0.,Total=0.,Roll=0.,Force=0.,Impulse=0.;
        std::vector<double> Times;
        for(int Creature=0;Creature<3;++Creature)for(int Angle=0;Angle<360;Angle+=15){
            FSounding S;S.Region=Angle/15%3;
            TrialLab::Set(S,0,Creature,120.,0);
            S.Opt.Level=1;
            S.Pilot=FVector(-125.,-85.,0.);
            S.Foe=S.Boat+FRotator(0,Angle,0).Vector()*102.;
            S.FoeYaw=FRotator::NormalizeAxis(Angle+180.);
            S.Attack(ELeviathan::Rush,5.9f);
            S.Physics.Initialize(S);
            const double H0=S.Shell;
            int T=0,HitTick=0,Events=0;
            double DX=0.,DA=0.,Dp=0.,PeakMs=0.;FVector Body(0.);
            while(T<710&&(HitTick?T-HitTick<132:S.Move==ELeviathan::Rush)){
                ++T;
                const auto Start=Clock::now();
                TrialLab::Beat(S);
                const double Ms=std::chrono::duration<double,std::milli>(Clock::now()-Start).count();
                if(!HitTick){Times.push_back(Ms);PeakMs=FMath::Max(PeakMs,Ms);}
                for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Crash&&Cue.Surface==ContactSurface::Ferry)++Events;
                if(S.Shell!=H0&&!HitTick){
                    HitTick=T;
                    Hard=FMath::Max(Hard,Ms);Total+=Ms;
                    const FBlow& Touch=S.Physics.LastContact;
                    Body=Vessel(S).InverseTransformPosition(Touch.At);
                    if(!Touch.Hit()){++Miss;break;}
                    DX=Gap(Carapace::Harbour(S.Region).Ferry,Body);
                    DA=Gap(Carapace::Hulls(Creature)->Link[Touch.Surface],S.Physics.Animal.Link[Touch.Surface].InverseTransformPosition(Touch.At));
                    Mean+=DX;
                    Min=FMath::Min(Min,DX);
                    Worst=FMath::Max(Worst,DX);
                    if(DX<.002&&DA<.002)++Near;
                    Dp=S.Physics.ShipV.Size2D();Force=FMath::Max(Force,Dp);
                    Impulse=FMath::Max(Impulse,FMath::Abs(double(S.Physics.ShipImpulse)));
                }
                Roll=FMath::Max(Roll,FMath::Abs(double(S.Physics.Roll)));
            }
            ++Num;
            if(!HitTick||S.Shell!=H0-35)++Miss;
            Crashes+=Events;Doubles+=Events>1;
            Peak=FMath::Max(Peak,PeakMs);
            if(Detail||!HitTick||S.Shell!=H0-35||Events!=1||DX>.002||DA>.002)
                std::printf("K%d angle%3d t%3d damage%.1f cue%d at(%6.2f,%6.2f,%5.2f) boatGap%.5f animalGap%.5f shipDV%.2f peakMs%.3f\n",
                  Creature+1,Angle,HitTick,H0-S.Shell,Events,Body.X,Body.Y,Body.Z,DX,DA,Dp,PeakMs);
        }
        std::sort(Times.begin(),Times.end());
        auto P=[&](double F){return Times[size_t(F*(Times.size()-1))];};
        std::printf("Ferry contacts %d/%d damageMismatch%d cues%d duplicate%d gapMinMeanMax=%.5f/%.5f/%.5fm peakRoll=%.3fdeg largestDV=%.3fm/s rollImpulse=%.3fdeg/s\n",Near,Num,Miss,Crashes,Doubles,Min,Mean/Num,Worst,Roll,Force,Impulse);
        std::printf("Standalone single-body update elapsed ms n=%zu p50/95/99/max %.4f/%.4f/%.4f/%.4f contactFramesMeanMax %.4f/%.4f\n",Times.size(),P(.5),P(.95),P(.99),Peak,Total/Num,Hard);
        return (Near==Num&&!Miss&&Crashes==Num&&!Doubles)?0:1;
    }
}
