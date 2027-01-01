// Compiled through standalone.ps1. Same 120 Hz inputs as Tools/contact/Contacts.cpp::routes(inspect).
// A wingman's copied contact is never the truth source for these measurements.
#include "GripWitness.inl"
#include "EscortWitness.inl"
#include <memory>
namespace WingGrip
{
    using namespace Carapace::Pressure;
    struct Watch {
        int Starts=0,Ticks=0,Wrong=0,Stale=0,Cross=0,Throws=0,Cuts=0,Pulses=0,Swaps=0,Over=0;
        int First=-1,Last=-1,Part=-1,Target=-1;
        double Anchor=0.,Copy=0.,Speed=0.,Load=0.,Total=0.;
        void Measure(FTactical& T,FSounding& S,FSounding& A,int J,bool Trace){
            auto& P=A.Physics;
            auto& M=P.Motion;
            const int Intended=T.Engage[A.FrameId];
            auto& E=T.Contact(S,Intended);
            if(M.HeldPart<0){
                if(Part>=0){
                    ++Cuts;
                    if(Trace)printf("DROP t%d M%d K%d prev%d throws%d demand%.4f lost%.2f health%.1f hp%.1f stun%.3f delay%.3f\n",
                        J,A.FrameId+1,Target+1,Part,M.Throws,P.GripDemand.Size(),A.Hurt,A.Health,E.Boss,A.Stun,M.GrabDelay);
                    if(!P.GripDemand.IsNearlyZero()||M.ImpactArmed||
                        (M.Throws>Throws&&(!M.Throwing||M.ThrowTime<=0.f||M.GrabDelay<=0.f)))++Stale;
                    Part=Target=-1;
                    Throws=M.Throws;
                }
                return;
            }
            if(Part<0){++Starts;if(First<0)First=J;}
            else if(Part!=M.HeldPart||Target!=Intended)++Swaps;
            Part=M.HeldPart;Target=Intended;
            ++Ticks;Last=J;
            if(A.BeastId!=Intended||P.Animal.Bind!=E.Physics.Animal.Bind||Part>=E.Physics.Animal.Num){++Wrong;return;}
            const FVector Handle=P.Machine.LeftHand.TransformPosition(M.HandContact);
            const FVector Live=E.Physics.Animal.Point(Part,M.Grip);
            const FVector Cache=P.Animal.Point(Part,M.Grip);
            const double Delta=(Live-Handle).Size(),Drift=(Live-Cache).Size(),Force=(A.FoeV-E.FoeV).Size();
            Total+=Delta;
            Anchor=std::max(Anchor,Delta);
            Copy=std::max(Copy,Drift);
            Speed=std::max(Speed,Force);
            Load=std::max(Load,P.GripDemand.Size());
            FBody Carrier,Animal; Carrier.Driver(A);Animal.Creature(E);
            FTouch Hit;
            if(Intersects(Carrier,Animal,FVector::ZeroVector,Hit))++Cross;
            if(P.GripDemand.Size()>1.e-6)++Pulses;
            if(Delta>3.75)++Over;
            if(Trace)printf("t%d M%d K%d owns%d part%d anchor%.5f copy%.5f vdiff%.4f hand%.5f load%.4f press%d shift%.4f beast%.4f throw%.4f wind%.4f\n",
                J,A.FrameId+1,Target+1,int(&A==&E),Part,Delta,Drift,Force,(Handle-Cache).Size(),P.GripDemand.Size(),P.ContactSteps,
                P.PilotCorrection.Size(),E.Physics.AnimalCorrection.Size(),M.ThrowTime,M.GripTime);
        }
    };
    // Restore an actual captured frame, then perturb only the authoritative
    // track as a late pressure projection would. Never move a test hand or
    // preset a HeldPart. A lock change exercises storage movement as well.
    int Challenge(FSounding& Live,FTactical& Captured,bool ClearArc=false){
        // The fixed 0/15/30 degree probe below remains available. A second
        // probe preflights a legal 30 degree sector against the starting
        // geometry, never against the result of Refit. Test the same sector
        // after a storage swap. All six projections must pass.
        int SweepStart=0;
        if(ClearArc){
            auto& Carrier=Captured.Pilot(Live,1);
            const int K=Captured.Engage[1];
            auto& E=Captured.Contact(Live,K);
            const FVector Forward=(E.Foe-Carrier.Pilot).GetSafeNormal2D();
            FBody B[7];
            for(int I=0;I<3;++I){B[I].Driver(Captured.Pilot(Live,I));B[I+3].Creature(Captured.Contact(Live,I));}
            B[6].Ferry(Live);
            const int Id=K+3;
            int Samples=0;
            auto CanShift=[&](int Angle){
                ++Samples;
                const auto Direction=Forward.RotateAngleAxis(Angle,FVector::UpVector);
                for(int I=0;I<7;++I)if(I!=Id)for(int Q=1;Q<=4;Q++){
                    FTouch Hit;
                    if(Intersects(B[I],B[Id],-Direction*(.06*Q),Hit))return false;
                }
                return true;
            };
            bool Found=false;
            for(int I=0;I<24;++I){
                const int Yaw=((I+1)/2)*(I%2?15:-15);
                if(!CanShift(Yaw)||!CanShift(Yaw+15)||!CanShift(Yaw+30))continue;
                SweepStart=Yaw;Found=true;break;
            }
            printf("FREE_SECTOR first%d span30 radius.24 candidates%d found%d\n",SweepStart,Samples,Found);
            if(!Found)return 1;
        }
        int Failure=0,Accepted=0,Skipped=0;
        for(int Case=0;Case<10;++Case){
            FSounding S=Live;
            FTactical T=Captured;
            auto& A=T.Pilot(S,1);auto& P=A.Physics;auto& M=P.Motion;
            const int K=T.Engage[1];
            if(M.HeldPart<0||M.HeldPart>=P.Animal.Num||!P.GripDemand.Size()){puts("NO_CAPTURE at challenge");return 1;}
            const bool Switch=Case>=3&&Case<=6;
            if(Switch&&S.BeastId!=K)S.SwapOpponent(T.Contact(S,K));
            auto& E=T.Contact(S,K);
            const auto Load=P.GripDemand;
            const int Index=M.HeldPart;
            const auto Pin=M.Grip,Socket=M.HandContact;
            const auto TruePin=[&](){return E.Physics.Animal.Point(Index,Pin);};
            const auto Palm=[&](){return P.Machine.LeftHand.TransformPosition(Socket);};
            if(Case>=8){
                FSounding Impact=A;
                Impact.CopyOpponentFrom(T.Contact(S,Case==8?K:(K+1)%3));
                Impact.Cues.Reset();Impact.TacticalSlice=true;
                Impact.Receive(9.f);
                FormationSim::CopyReaction(A,Impact);
                const bool Released=M.HeldPart<0&&P.GripDemand.IsNearlyZero()&&!M.ImpactArmed&&!M.Throwing&&M.ThrowTime==0.f&&
                    P.Motion.GrabDelay>0.f&&A.Stun>0.f&&A.BeastId==K&&A.Health==Impact.Health;
                printf("%s impact%d attacker%d held%d demand%.5f result%.5f delay%.4f throw%.4f\n",
                    Released?"OK":"FAIL",Case,Impact.BeastId+1,M.HeldPart,P.GripDemand.Size(),Impact.Physics.GripDemand.Size(),M.GrabDelay,M.ThrowTime);
                Failure+=!Released;continue;
            }
            const FVector Out=(E.Foe-A.Pilot).GetSafeNormal2D();
            const FVector Offset=Out.RotateAngleAxis(SweepStart+(Case%3==0?15.:Case%3==1?0.:30.),FVector::UpVector)*.24;
            Carapace::TranslateAnimal(E,Offset);
            E.FoeV+=Out*.48;
            if(Case==6)E.Boss=0.f;
            if(Case==7)E.Attack(ELeviathan::Sunk,5.6f);
            FBody Bodies[7];
            for(int I=0;I<3;I++){Bodies[I].Driver(T.Pilot(S,I));Bodies[I+3].Creature(T.Contact(S,I));}
            Bodies[6].Ferry(S);
            const auto Before=E.Foe,Vel=E.FoeV;
            const double Original=(TruePin()-Palm()).Size();
            FTouch Hit;
            const auto Clear=[&](){
                for(int I=0;I<7;++I)if(I!=1&&Intersects(Bodies[1],Bodies[I],FVector::ZeroVector,Hit))return false;
                return true;
            };
            if(Case<6&&!Clear()){printf("BLOCKED fixture%d initial actor contact\n",Case);++Skipped;continue;}
            // The live track may have been swapped with the leader. A
            // duplicate shape must never masquerade as the unique target.
            const int Owner=Carapace::GripOwner(Bodies,7,1);
            FBody Test[3]={Bodies[1],Bodies[K+3],Bodies[K+3]};
            const bool Identity=Owner==K+3&&Carapace::GripOwner(Test,3,0)<0&&
                Carapace::GripOwner(Test,1,0)<0&&Carapace::GripOwner(Bodies,7,Owner)<0;
            Carapace::PalmSeat::Refit(Bodies,7);
            const double Drift=(TruePin()-P.Animal.Point(Index,Pin)).Size();
            const double After=(TruePin()-Palm()).Size();
            const bool Preserved=(Before-E.Foe).IsNearlyZero()&&(Vel-E.FoeV).IsNearlyZero();
            const bool Pass=Identity&&Preserved&&Drift<1.e-6&&(Vel-A.FoeV).IsNearlyZero()&&
                (Case>=6?(M.HeldPart<0&&!M.ImpactArmed&&!M.Throwing&&M.ThrowTime==0.f&&P.GripDemand.IsNearlyZero()):
                (M.HeldPart==Index&&(M.Grip-Pin).IsNearlyZero()&&(M.HandContact-Socket).IsNearlyZero()&&
                (P.GripDemand-Load).IsNearlyZero()&&Original>.23&&After<.036&&Clear()));
            printf("%s press%d switched%d storage%d part%d actual%.4f fit%.4f copy%.4f vdiff%.5f demand%.5f unchanged%d\n",
                Pass?"OK":"FAIL",Case,Switch,int(&S==&E),M.HeldPart,Original,After,Drift,(Vel-A.FoeV).Size(),P.GripDemand.Size(),Preserved);
            Failure+=!Pass;
            if(Case<6&&Pass)++Accepted;
        }
        printf("Pressure accepted%d skipped%d failure%d\n",Accepted,Skipped,Failure);
        return Failure||Accepted!=6||Skipped?1:0;
    }
    // One pilot, three targets. Compare one vertical step of each unrelated
    // swimmer with and without an armed hand on the current contact.
    int Lift(int Machine,int Beast){
        FTactical Fleet;FSounding Leader;
        Leader.Region=Machine;Leader.Formation=1;
        ActionTrials::Setup(Leader,Machine,Beast,50.,0);Fleet.Begin(Leader);
        FReservoir Ocean;Ocean.Bind(Leader,&Fleet);
        int Held=0,Armed=0,Opponents=0,Errors=0;double Drift=0.,Speed=0.;
        for(int J=0;J<217;++J){
            FOrder Input;Input.Grab=J==2||J==83;
            Fleet.Update(Leader,ActionTrials::Tick,Input);
            const auto& P=Leader.Physics;
            const int Part=P.Motion.HeldPart;
            if(Part<0)continue;
            ++Held;
            if(!P.Motion.ImpactArmed)continue;
            ++Armed;
            for(int K=0;K<3;++K){
                FSounding Guest=Leader; Guest.CopyOpponentFrom(Fleet.Contact(Leader,K));
                FormationSim::SetCrossings(Fleet,Leader,Guest,Leader);
                const bool Target=K==Leader.BeastId;
                const auto Mask=Target?uint64(1)<<Part:0;
                if(Guest.Physics.PinnedParts()!=Mask||Guest.Physics.Hoisted()!=Target)++Errors;
                if(Target)continue;
                ++Opponents;
                FSounding Reference=Guest;
                Reference.Physics.ReleaseGrip();
                Guest.Physics.VerticalMotion(Guest,ActionTrials::Tick);
                Reference.Physics.VerticalMotion(Reference,ActionTrials::Tick);
                Drift=std::max(Drift,std::abs(double(Guest.Physics.Depth-Reference.Physics.Depth)));
                Speed=std::max(Speed,std::abs(double(Guest.Physics.VerticalSpeed-Reference.Physics.VerticalSpeed)));
            }
        }
        const auto& M=Leader.Physics.Motion;
        const bool Pass=M.Grabs==1&&M.Throws==1&&Held>10&&Armed>0&&Opponents==2*Armed&&
            Drift<1.e-6&&Speed<1.e-6&&!Errors&&M.HeldPart<0;
        printf("%s single M%d K%d held%d lifting%d offTargets%d error%d depth%.6f speed%.6f grabs%d throws%d\n",
            Pass?"OK":"FAIL",Machine+1,Beast+1,Held,Armed,Opponents,Errors,Drift,Speed,M.Grabs,M.Throws);
        return !Pass;
    }
    // Make the escort close on an exposed swimmer in open water. Both
    // start outside the leader's reach. Acquisition, load and release are
    // the escort's own decisions. The test never writes a pin or grip timer.
    int Relay(double Distance,int Strategy=-1){
        FSounding S;FTactical Fleet;
        S.Formation=2;S.Region=0;
        ActionTrials::Setup(S,0,0,167.,1);
        Fleet.Begin(S);
        auto& E=Fleet.Contact(S,1);
        auto& A=Fleet.Pilot(S,1);
        E.Foe=FVector(92.,-98.,0.);
        E.Pilot=E.Foe-FVector(Distance,0.,0.);
        E.FoeYaw=180.f;E.Attack(ELeviathan::Exposed,2.45f);
        E.Physics=FDynamics();E.Physics.Initialize(E);
        A.CopyOpponentFrom(E);
        A.Pilot=E.Pilot;A.Heading=0.f;
        A.Physics=FDynamics();A.Physics.Initialize(A);
        FReservoir Ocean;Ocean.Bind(S,&Fleet);
        FSounding* Crew[3]={&S,&A,&Fleet.Pilot(S,2)};
        FSounding* Animals[3]={&S,&E,&Fleet.Contact(S,2)};
        if(!Carapace::PrimePassage(S,Crew,3,Animals,3)){printf("BAD_START relay%.1f\n",Distance);return 1;}
        int Tested=0,Fault=0;
        Watch Stats;
        ClampStudy::Pin Pad,Skin;
        ClampStudy::Clearance Internal;
        Internal.Setup(A.FrameId);
        FBody Carrier[2],Animal[2],Arm,Body;
        Carrier[0].Driver(A);
        Animal[0].Creature(E);
        int ContactSamples=0,Overlap=0,Transfers=0,Grabbed=-1,Release=-1,Clear=-1,Joint=-1;
        double Peak=0.,Interior=0.,ThrowPoint=0.,ReleaseDistance=0.,FinalDelta=0.,PeakBearing=0.;
        FVector Local=FVector::ZeroVector,Socket=FVector::ZeroVector;
        for(int J=0;J<140;++J){
            const auto& M=A.Physics.Motion;
            const bool Holding=M.HeldPart>=0;
            S.Cues.Reset();
            // Change focus before acquisition, or while the same load is
            // supported. Contact storage must move without moving the pin.
            if((Strategy==1&&J==4)||(Strategy==2&&Stats.Ticks==8)||
                (Strategy==3&&(J==2||Stats.Ticks==17))){
                const auto* Old=&Fleet.Contact(S,1);
                const auto BeforePoint=Holding?Old->Physics.Animal.Point(Joint,Local):Old->Foe;
                if(!Fleet.Cycle(S))++Fault;
                const auto* Live=&Fleet.Contact(S,1);
                const auto AfterPoint=Holding?Live->Physics.Animal.Point(Joint,Local):Live->Foe;
                if(Live==Old||(AfterPoint-BeforePoint).Size()>1.e-7)++Fault;
                ++Transfers;
            }
            Fleet.Update(S,1.f/120.f,FOrder());
            Stats.Measure(Fleet,S,A,J,false);
            if(Strategy>=0){
                auto& Live=Fleet.Contact(S,1);
                auto& Old=Carrier[J&1];auto& Last=Animal[J&1];
                auto& Now=Carrier[1-(J&1)];auto& Target=Animal[1-(J&1)];
                Now={};Target={};Now.Driver(A);Target.Creature(Live);
                const bool Held=M.HeldPart>=0;
                if(Held){
                    if(!Holding){
                        Joint=M.HeldPart;Local=M.Grip;Socket=M.HandContact;
                        Grabbed=J;
                        Pad=ClampStudy::NearestHand(Now,A.Physics.Machine.LeftHand.TransformPosition(Socket));
                        ClampStudy::Search(Skin,Carapace::Hulls(1)->Link[Joint],Joint,Local);
                        if(Pad.Link<0||Skin.Link<0||Skin.Error()>1.e-5)++Fault;
                    }
                    if(A.BeastId!=1||Joint!=M.HeldPart||(M.Grip-Local).Size()>1.e-7||(M.HandContact-Socket).Size()>1.e-7)++Fault;
                    Peak=std::max(Peak,(ClampStudy::Locate(Now,Pad)-ClampStudy::Locate(Target,Skin)).Size());
                    PeakBearing=std::max(PeakBearing,ActionTrials::PinDrift(A));
                }
                if(Holding&&!Held){
                    const auto& Event=A.Physics.LastDamage;
                    if(Event.Surface!=Joint||(Event.Local-Local).Size()>1.e-7||!M.Throws)++Fault;
                    ThrowPoint=std::max((Event.At-M.ReleasePoint).Size(),(Event.At-A.LastStrike).Size());
                    FinalDelta=(Event.At-Live.Physics.Animal.Point(Joint,Local)).Size();
                    ReleaseDistance=(ClampStudy::Locate(Now,Pad)-ClampStudy::Locate(Target,Skin)).Size();
                    Release=J;
                }
                if(Release>=0&&Clear<0&&(ClampStudy::Locate(Now,Pad)-ClampStudy::Locate(Target,Skin)).Size()>.04)Clear=J;
                FTouch Hit;
                for(int Q=1;Q<=4;++Q){
                    if(Q<4){ClampStudy::Mix(Arm,Old,Now,.25*Q);ClampStudy::Mix(Body,Last,Target,.25*Q);}
                    const auto& Hand=Q<4?Arm:Now;const auto& Foe=Q<4?Body:Target;
                    if(Intersects(Hand,Foe,FVector::ZeroVector,Hit))++Overlap;
                    Internal.Test(Hand,J,Q%4);
                    ++ContactSamples;
                    if(Q<4&&Holding&&Held)Interior=std::max(Interior,(ClampStudy::Locate(Hand,Pad)-ClampStudy::Locate(Foe,Skin)).Size());
                }
                continue;
            }
            if(!Tested&&M.HeldPart>=0&&M.ImpactArmed&&M.GripTime>=.12f&&A.Physics.GripDemand.Size()>1.e-5){
                printf("RELAY range%.1f at%d K%d pin%d load%.6f\n",Distance,J,A.BeastId+1,M.HeldPart,A.Physics.GripDemand.Size());
                ++Tested;
                Fault+=Challenge(S,Fleet,Strategy==-2);
            }
        }
        if(Strategy>=0){
            const int Wanted=Strategy==0?0:Strategy==3?2:1;
            const bool Pass=Stats.Starts==1&&Stats.Ticks>=20&&Stats.Pulses>=12&&!Stats.Wrong&&!Stats.Cross&&Stats.Throws==1&&
                !Stats.Swaps&&!Stats.Stale&&Stats.Copy<1.e-5&&Stats.Speed<1.e-5&&Stats.Anchor<.04&&Peak<.04&&Interior<.04&&
                !Fault&&Transfers==Wanted&&PeakBearing<.0001&&ThrowPoint<1.e-6&&FinalDelta<.04&&ReleaseDistance<.04&&Release>Grabbed&&Clear>=Release&&
                Clear<=Release+6&&!Overlap&&!Internal.Counts[0]&&!Internal.Counts[1]&&ContactSamples==560;
            printf("%s seam%.1f policy%d swaps%d held%d at%d supply%d released%d clear%d fit%.6f skin%.6f mid%.6f mark%.6f world%.6f gap%.6f pin%.6f crosses%d self%d tests%d copy%.6f speed%.6f faults%d\n",
                Pass?"OK":"FAIL",Distance,Strategy,Transfers,Stats.Ticks,Grabbed,Stats.Pulses,Release,Clear,Stats.Anchor,Peak,Interior,
                ThrowPoint,FinalDelta,ReleaseDistance,PeakBearing,Overlap,Internal.Counts[0]+Internal.Counts[1],ContactSamples,Stats.Copy,Stats.Speed,Fault);
            return !Pass;
        }
        const bool OK=Tested&&!Fault&&Stats.Ticks>=20&&Stats.Pulses>=12&&!Stats.Wrong&&!Stats.Cross&&Stats.Throws>0&&
            !Stats.Swaps&&!Stats.Stale&&Stats.Copy<1.e-5&&Stats.Speed<1.e-5&&Stats.Anchor<.04;
        printf("%s relay%.1f frames%d press%d throw%d errors%d anchor%.6f copy%.6f speed%.6f\n",OK?"OK":"FAIL",Distance,Stats.Ticks,
               Stats.Pulses,Stats.Throws,Fault,Stats.Anchor,Stats.Copy,Stats.Speed);
        return !OK;
    }
    int Course(int Id,int Beast,int Steps,bool Trace,bool Project=false,bool AtLoad=false,float MinimumTime=0.f,bool ClearArc=false,Voyage* Track=nullptr){
        FTactical Group;FSounding S;
        S.Formation=2;S.Region=Id;S.FrameId=Id;S.BeastId=Beast;
        S.Reset(EWatch::Battle);Group.Begin(S);
        FReservoir Ocean;Ocean.Bind(S,&Group);
        Watch Log[2];int Errors=0,Observed=0,Pairs=0,Carried=0,Leak=0,Stale=0;
        if(Track)Track->Begin(S,Group);
        for(int J=0;J<Steps;++J){
            auto Input=S.Autopilot(true);
            if(J%690==530)Group.Cycle(S);
            Group.Update(S,1.f/120,Input);
            if(Track)Track->Step(S,Group,J);
            if(Project&&J==2047)return Challenge(S,Group);
            // Keep the original replay above. This independent check samples
            // the first tick that transfers real load, even when tactics have
            // changed the timing or the monster the escort chooses to catch.
            if(AtLoad){
                auto& A=Group.Pilot(S,1);
                if(A.Physics.Motion.HeldPart>=0&&A.Physics.Motion.GripTime>=MinimumTime&&A.Physics.GripDemand.Size()>1.e-6){
                    printf("LOAD run2%d%d t%d owner%d focus%d part%d load%.6f\n",Id,Beast,J,
                        Group.Engage[1],S.BeastId,A.Physics.Motion.HeldPart,A.Physics.GripDemand.Size());
                    return Challenge(S,Group,ClearArc);
                }
            }
            // Reconstruct every guest/target pair only while a real grab is
            // live. No damage, impulse or animation is applied in this replay.
            uint64 Expected[3]={};bool Lift[3]={};bool Held=false;
            for(int I=0;I<3;++I){
                auto& Pilot=Group.Pilot(S,I);
                const auto& P=Pilot.Physics;
                const int Part=P.Motion.HeldPart;
                const int Target=I==S.FrameId?S.BeastId:Group.Engage[I];
                if(P.TeamGrip.Lifting||!P.TeamGrip.SameTarget||P.TeamGrip.Part[0]!=FSwimmer::Count||
                   P.TeamGrip.Part[1]!=FSwimmer::Count)++Stale;
                if(Part<0||Part>=FSwimmer::Count||Pilot.Health<=0.)continue;
                Held=true;
                Expected[Target]|=uint64(1)<<Part;
                if(P.Motion.ImpactArmed)Lift[Target]=true;
            }
            if(Held)for(int I=0;I<3;++I){
                auto& Victim=Group.Pilot(S,I);
                for(int K=0;K<3;++K){
                    FSounding Guest=Victim;
                    Guest.CopyOpponentFrom(Group.Contact(S,K));
                    FormationSim::SetCrossings(Group,S,Guest,Victim);
                    ++Pairs;
                    Carried+=Lift[K];
                    if(Guest.Physics.PinnedParts()!=Expected[K]||Guest.Physics.Hoisted()!=Lift[K])++Leak;
                }
            }
            for(int I=0;I<2;++I)Log[I].Measure(Group,S,Group.Escorts[I],J,Trace);
        }
        if(AtLoad){printf("NO_CAPTURE run2%d%d in %d samples\n",Id,Beast,Steps);return 2;}
        for(int I=0;I<2;I++){
            const auto& L=Log[I];Observed+=L.Ticks;
            const bool Replay=!Trace||Group.Escorts[I].FrameId!=1||
                (L.Ticks>0&&L.Pulses>0&&L.Cuts>0&&L.Throws>0);
            const bool Pass=Replay&&!L.Wrong&&!L.Swaps&&!L.Stale&&!L.Cross&&!L.Over&&
                L.Copy<1.e-5&&L.Speed<1.e-5&&L.Anchor<.35;
            printf("%s run2%d%d M%d starts%d holds%d t%d..%d force%d load%.4f release%d throws%d wrong%d switch%d stale%d crosses%d over%d max%.5f mean%.5f copy%.5f vdiff%.5f\n",
                Pass?"OK":"FAIL",Id,Beast,Group.Escorts[I].FrameId+1,L.Starts,L.Ticks,L.First,L.Last,L.Pulses,L.Load,L.Cuts,L.Throws,L.Wrong,L.Swaps,
                L.Stale,L.Cross,L.Over,L.Anchor,L.Total/double(std::max(1,L.Ticks)),L.Copy,L.Speed);
            Errors+=!Pass;
        }
        if(Pairs||Leak||Stale)printf("PINS 2%d%d pairs%d lifts%d wrong%d stale%d\n",Id,Beast,Pairs,Carried,Leak,Stale);
        Errors+=Leak+Stale;
        if(Track)Errors+=Track->Result();
        if(Trace&&!Observed){puts("NO_WAKE run222 has no wing capture in this revision");return 2;}
        return Errors;
    }
}
int main(int argc,char** argv)
{
    const std::string Scenario=argc>1?argv[1]:"wing222";
    if(Scenario.rfind("wing",0)!=0)return SharedDiagnosticsMain(argc,argv);
    for(int J=0;J<3;J++)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    if(Scenario=="wingload")return WingGrip::Course(2,2,2340,false,true);
    if(Scenario=="wing222load")return WingGrip::Course(2,2,4200,false,false,true,.20f);
    if(Scenario=="wingseam"){
        int Errors=0;
        for(int Strategy=0;Strategy<4;Strategy++)for(double Distance:{54.,58.,62.})Errors+=WingGrip::Relay(Distance,Strategy);
        printf("Seams 12 failure%d\n",Errors);
        return Errors?1:0;
    }
    if(Scenario=="wingpressure"){
        int Errors=WingGrip::Course(2,2,4200,false,false,true,.20f,true);
        for(double Distance:{54.,58.,62.})Errors+=WingGrip::Relay(Distance,-2);
        printf("LOAD SUITE 4 scenes errors%d\n",Errors);
        return Errors?1:0;
    }
    if(Scenario=="wingrelay"){
        int Errors=0;
        for(double Distance:{54.,58.,62.})Errors+=WingGrip::Relay(Distance);
        return Errors?1:0;
    }
    if(Scenario=="wingactual"){
        const auto West=WingGrip::Course(0,1,4200,false,false,true);
        const auto East=WingGrip::Course(2,2,4200,false,false,true);
        return West||East?1:0;
    }
    if(Scenario=="wing222")return WingGrip::Course(2,2,2340,true);
    if(Scenario=="wingvoyage"){
        auto Sample=std::make_unique<WingGrip::Voyage>();
        return WingGrip::Course(2,2,4800,true,false,false,0.f,false,Sample.get());
    }
    int Fail=0;
    if(Scenario=="winglift"){
        for(int M=0;M<3;M++)for(int B=0;B<3;B++)Fail+=WingGrip::Lift(M,B);
        return Fail?1:0;
    }
    for(int M=0;M<3;M++)for(int B=0;B<3;B++)Fail+=WingGrip::Course(M,B,4200,M==2&&B==2);
    return Fail?1:0;
}
