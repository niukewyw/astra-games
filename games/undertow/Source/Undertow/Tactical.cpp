#include "Tactical.h"

namespace FormationSim
{
    // Keep one authoritative ferry. Only the lead ticks Hull(). Impulses from a
    // second contact go into the same spring and damped yaw on the next tick.
    static void Ferry(const FSounding& L,FSounding& Guest)
    {
        Guest.Boat=L.Boat;Guest.Saved=L.Saved;Guest.Shell=L.Shell;
        Guest.Physics.HullYaw=L.Physics.HullYaw;
        Guest.Physics.Heave=L.Physics.Heave;
        Guest.Physics.Pitch=L.Physics.Pitch;
        Guest.Physics.Roll=L.Physics.Roll;
        Guest.Physics.Buoy=L.Physics.Buoy;
        Guest.Physics.PreviousHull=L.Physics.PreviousHull;
        Guest.Physics.ShipV=L.Physics.ShipV;
        Guest.Physics.ShipImpulse=L.Physics.ShipImpulse;
        Guest.VesselHit=L.VesselHit;Guest.Region=L.Region;
    }
    static void ReturnHull(FSounding& L,const FSounding& Guest)
    {
        L.Shell=Guest.Shell;
        L.VesselHit=Guest.VesselHit;
        L.Physics.Buoy.Rate=Guest.Physics.Buoy.Rate;
        L.Physics.ShipV=Guest.Physics.ShipV;
        L.Physics.ShipImpulse=Guest.Physics.ShipImpulse;
    }
    static void Advance(void* Context,FSounding& S,float Dt,const FOrder& Order)
    {
        static_cast<FTactical*>(Context)->Step(S,Dt,Order);
    }
    static void CopyReaction(FSounding& P,const FSounding& Result)
    {
        // Apply the impact without ageing this pilot twice, and leave their
        // existing target, projectile history and independent timers alone.
        P.Health=Result.Health;
        P.Impulse=Result.Impulse;
        P.Chain=Result.Chain;P.Parries=Result.Parries;
        P.Capacitor=Result.Capacitor;P.Drive=Result.Drive;
        P.Hurt=FMath::Max(P.Hurt,Result.Hurt);P.Shake=FMath::Max(P.Shake,Result.Shake);
        P.Slow=FMath::Max(P.Slow,Result.Slow);P.Counter=Result.Counter;
        P.Stun=Result.Stun;P.Dash=Result.Dash;P.Recoil=Result.Recoil;
        P.Charge=Result.Charge;P.Drawn=Result.Drawn;P.Secondary=Result.Secondary;
        P.Sweep=Result.Sweep;P.Cut=Result.Cut;P.Slammed=Result.Slammed;
        P.Physics.Motion=Result.Physics.Motion;P.Physics.Carrier=Result.Physics.Carrier;
        P.Physics.Damper=Result.Physics.Damper;
        // Rebound can release the jaw grip as well as interrupting a throw.
        // Remove its drive demand on the same tick as the copied motion.
        P.Physics.GripDemand=Result.Physics.GripDemand;
        P.Physics.Seat=Result.Physics.Seat;P.Physics.LastContact=Result.Physics.LastContact;
        P.Physics.Contact=Result.Physics.Contact;P.Physics.Fire=Result.Physics.Fire;
        if(P.Stun>.01f)P.DropLine(.78f);
        if(Result.SignalTime>0&&Result.Fastened)P.Say(Result.Message,Result.SignalTime);
    }
    static uint8 BladeBit(const FSounding& P,int I)
    {
        // Each crescent can cross a given creature just once on its pass.
        const int Offset=FTideMelee::Pass(P.FrameId,P.Sweep)==2?3:0;
        return uint8(1u<<(Offset+I));
    }
    // A guest is a copy of its intended victim. Supply the other pilots
    // explicitly for this one step. Even a disabled rig is a physical object.
    static void SetCrossings(const FTactical& Group,const FSounding& Leader,
        FSounding& Guest,const FSounding& Victim)
    {
        auto& P=Guest.Physics;
        P.CrossingCount=0;
        P.TeamGrip={};
        P.TeamGrip.SameTarget=Victim.BeastId==Guest.BeastId;
        for(int32 J=0;J<=Group.Friends&&P.CrossingCount<2;++J){
            const auto& Other=J?Group.Escorts[J-1]:Leader;
            if(&Other==&Victim||!Other.Physics.Ready)continue;
            const int32 Slot=P.CrossingCount++;
            P.CrossingPilots[Slot]=Other.Pilot;
            // A second pilot may have latched this creature even when
            // the current bite is aimed at another member of the squad.
            const auto& Grip=Other.Physics.Motion;
            if(Other.BeastId!=Guest.BeastId||Other.Health<=0.f||Guest.Boss<=0.f||
               Other.Physics.Animal.Bind!=P.Animal.Bind||Grip.HeldPart<0||Grip.HeldPart>=P.Animal.Num)continue;
            P.TeamGrip.Part[Slot]=uint8(Grip.HeldPart);
            if(Grip.ImpactArmed)P.TeamGrip.Lifting=true;
        }
    }
    // Reserve a visible surfacing lane when a dive begins. The point stays
    // fixed after the tell. Even a submerged fan may reach a second body
    // sixty metres above it, so depth alone cannot reserve that passage.
    static void ReserveDive(FTactical& Group,FSounding& Leader,FSounding& E,const FSounding& Pilot)
    {
        if(E.Move!=ELeviathan::Plunge||E.MoveTime>1.e-6f)return;
        const FVector Mark=E.SoundingPoint;
        const FVector Offset=Mark-Pilot.Pilot;
        if(Offset.SizeSquared2D()<4.)return;
        FVector BestPoint=Mark;
        double Best=DBL_MAX;
        for(double Degrees:{0.,23.,-23.,49.,-49.,73.,-73.,96.,-96.,121.,-121.,155.,-155.,180.}){
            const auto Goal=Pilot.Pilot+Offset.RotateAngleAxis(Degrees,FVector::UpVector);
            if(Degrees!=0.&&(Goal.X< -291.||Goal.X>420.||FMath::Abs(Goal.Y)>173.||!OceanState::CanPlunge(E,Goal)))continue;
            const double Run=FVector::Dist2D(Goal,E.Foe);
            const auto Lane=[&](FVector Site){return FVector::Dist2D(Site,FMath::ClosestPointOnSegment(Site,E.Foe,Goal));};
            const auto Shortfall=[](double Gap,double Limit){return FMath::Square(FMath::Max(0.,Limit-Gap));};
            const auto FerryAt=Leader.Boat+Leader.Physics.ShipV*2.;
            double Cost=FMath::Abs(Degrees)*.91+Run*.32+Shortfall(FVector::Dist2D(Goal,FerryAt),101.)*1.76;
            for(int32 J=0;J<3;++J){
                const auto& Other=Group.Contact(Leader,J);
                if(Other.BeastId==E.BeastId||Other.Boss<=0)continue;
                const bool Committed=Other.Move==ELeviathan::Plunge||Other.Move==ELeviathan::Breach;
                const FVector TheirGoal=Committed?Other.SoundingPoint:Other.Foe+(Other.FoeV*1.4).GetClampedToMaxSize2D(34.);
                const double Margin=Other.BeastId==1||E.BeastId==1?124.:107.;
                Cost+=Shortfall(FVector::Dist2D(Goal,TheirGoal),Margin)*(Committed?3.1:1.);
                Cost+=Shortfall(Lane(Other.Foe),Margin*.76)*.39;
                if(Committed)Cost+=Shortfall(Lane(TheirGoal),Margin*.83)*.84;
            }
            for(int32 J=0;J<=Group.Friends;++J){
                const auto& Other=J?Group.Escorts[J-1]:Leader;
                if(Other.FrameId!=Pilot.FrameId)Cost+=Shortfall(FVector::Dist2D(Goal,Other.Pilot),82.)*.93;
            }
            if(Cost<Best){Best=Cost;BestPoint=Goal;}
        }
        E.Mark=E.SoundingPoint=BestPoint;
        E.MoveSpan=FMath::Max(1.87f,float(FVector::Dist2D(BestPoint,E.Foe)/43.+.76));
    }
    // A swimming body needs a wider lane to pivot than to swim straight.
    // Predict drift before choosing the approach. Use acceleration here, so
    // the separation solver is only responsible for real physical contact.
    static void Routes(FTactical& Group,FSounding& Leader,float Dt)
    {
        FVector Steer[3]{FVector::ZeroVector,FVector::ZeroVector,FVector::ZeroVector};
        auto Load=[](const FSounding& E){
            if(E.Boss<=0.f||E.Move==ELeviathan::Exposed||E.Physics.Tumble>0.f)return 0.;
            if(E.Move==ELeviathan::Ring||E.Move==ELeviathan::Bite||E.Move==ELeviathan::Rake)return .16;
            if(E.Move==ELeviathan::Rush)return .29;
            return E.Linked?.41:1.;
        };
        for(int32 I=0;I<3;++I){
            const auto& E=Group.Contact(Leader,I);
            if(E.Boss<=0)continue;
            for(int32 J=I+1;J<3;++J){
                const auto& T=Group.Contact(Leader,J);
                if(T.Boss<=0)continue;
                const double Clear=1.-FMath::SmoothStep(57.,95.,FMath::Abs(E.Physics.Depth-T.Physics.Depth)+.0);
                if(Clear<=0.)continue;
                const FVector D=E.Foe-T.Foe;
                const FVector V=E.FoeV-T.FoeV;
                const FVector Side=D.GetSafeNormal2D(1.e-8,FVector::RightVector);
                const double Closing=FMath::Max(0.,-(Side|V));
                const bool Crossing=E.Move==ELeviathan::Plunge||T.Move==ELeviathan::Plunge||E.Move==ELeviathan::Breach||T.Move==ELeviathan::Breach;
                const double Space=(I==1||J==1?124.:111.)+FMath::Min(39.,Closing*.89)+(Crossing?9.:0.);
                const double Dist=D.Size2D();
                const double Over=1.-FMath::SmoothStep(Space-37.,Space+7.,Dist);
                if(Over<=0.)continue;
                const auto Course=(E.Foe+T.Foe)*.5-Leader.Pilot;
                const double Sign=((Course^D).Z>=0.)?1.:-1.;
                const FVector Tangent=(FVector::UpVector^Course).GetSafeNormal2D()*Sign;
                const FVector Split=(Side*.86+Tangent*.46).GetSafeNormal2D();
                const FVector Avoid=Split*((51.+.47*Closing+(Crossing?21.:0.))*Over*Clear);
                Steer[I]+=Avoid;
                Steer[J]-=Avoid;
            }
        }
        for(int32 I=0;I<3;++I){
            auto& E=Group.Contact(Leader,I);
            const double Response=Load(E);
            if(Response<=0.)continue;
            if(!E.Cargo&&E.Physics.Depth>-27.){
                const FVector ToBoat=Leader.Boat-E.Foe;
                const FVector Relative=E.FoeV-Leader.Physics.ShipV;
                const FVector Bearing=ToBoat.GetSafeNormal2D();
                const double Closing=FMath::Max(0.,Relative|Bearing);
                const double Weight=1.-FMath::SmoothStep(71.,109.+Closing*.53,ToBoat.Size2D());
                Steer[I]-=Bearing*((33.+Closing*.62)*Weight);
            }
            E.FoeV+=OceanState::BankSteer(E,Steer[I].GetClampedToMaxSize2D(87.))*(Dt*Response);
        }
    }
    static const double Radius[]={25.7,19.4,27.1};
}
const FSounding& FTactical::Contact(const FSounding& S,int32 Id)const
{
    if(S.BeastId==Id)return S;
    return Tracks[Tracks[0].BeastId==Id?0:1];
}
FSounding& FTactical::Contact(FSounding& S,int32 Id)
{
    if(S.BeastId==Id)return S;
    return Tracks[Tracks[0].BeastId==Id?0:1];
}
FSounding& FTactical::Pilot(FSounding& S,int32 Id)
{
    if(S.FrameId==Id||Friends==0)return S;
    return Escorts[Escorts[0].FrameId==Id?0:1];
}
void FTactical::Begin(FSounding& S)
{
    Opening=S.BeastId;Engaged=true;
    Friends=S.Formation==2?2:0;Count=3;Sunk=Manual=Automatic=SideHits=AssistHits=0;
    Shift=0;
    for(int I=0;I<3;I++){
        LastSeen[I]=Decide[I]=ExposedFor[I]=0;Slash[I]=Surge[I]=0;
        Intercept[(S.BeastId+I)%3]=Friends?(S.FrameId+I)%3:S.FrameId;
        Engage[(S.FrameId+I)%3]=(S.BeastId+I)%3;
    }
    S.Boss=S.BossMax=FMath::RoundToFloat(S.BossMax*(Friends?.875f:.397f));
    for(int I=0;I<2;++I){
        const int32 K=(Opening+1+I)%3;
        const int32 M=(S.FrameId+1+I)%3;
        FSounding& E=Tracks[I];
        E.Opt=S.Opt;E.BeastId=K;E.FrameId=M;
        E.Formation=S.Formation;E.Region=S.Region;E.FleetSupport=true;
        E.Clock=S.Clock;
        E.Reset(EWatch::Battle);
        E.Water=S.Water;
        E.Boss=E.BossMax=S.BossMax;
        // With no escort to face, the long fluke turns into the north
        // shelf. Give the trailing swimmer room before the first stroke.
        E.Foe=I?FVector(272,148,0):FVector(248,!Friends&&K==1?-136:-148,0);
        E.Pilot=I?FVector(43,118,0):FVector(12,-134,0);
        E.FoeYaw=FRotator::NormalizeAxis(((Friends?E.Pilot:S.Pilot)-E.Foe).Rotation().Yaw);
        E.Pattern=I?2:4;
        E.Attack(ELeviathan::Trace,I?3.54f:2.73f);
        E.Physics=FDynamics();
        E.Physics.Initialize(E);
        E.Cues.Reset();
        if(Friends){
            FSounding& A=Escorts[I];A=E;
            A.Opt.Assist=true;A.Locked=true;
            A.Heading=(E.Foe-A.Pilot).Rotation().Yaw;
            A.Physics=FDynamics();
            A.Physics.Initialize(A);
        }
    }
}
void FTactical::Leave(FSounding& S)
{
    if(Engaged)S.BeastId=Opening;
    Engaged=false;Count=Friends=0;Sunk=0;
}
bool FTactical::Cycle(FSounding& S,bool Auto)
{
    if(!Engaged||S.Page!=EWatch::Battle||(!Auto&&Shift>.11f))return false;
    int Next=-1;
    double Lowest=1.e8;
    for(int K=1;K<=2;K++){
        const int Id=(S.BeastId+K)%3;
        auto& E=Contact(S,Id);
        if(E.Boss<=0)continue;
        const double Score=Auto?FVector::Dist2D(S.Pilot,E.Foe)+(E.Cargo?-170.:0.)+(E.Underwater()?83.:0.):double(K);
        if(Score<Lowest){Lowest=Score;Next=Id;}
    }
    if(Next<0)return false;
    auto& T=Contact(S,Next);
    S.SwapOpponent(T);
    S.Locked=true;S.Aim=0;
    Shift=.32f;
    if(Auto)++Automatic;else ++Manual;
    S.Emit(EBeat::Lock,S.Pilot,.68f);
    // Pulse and blade hit masks follow the real body ID during a focus change.
    if(S.Shock>0)S.Physics.PulseHit=(Surge[S.FrameId]&(1u<<Next))!=0;
    if(S.Sweep>.265f)S.Cut=S.Physics.BladeBlocked||(Slash[S.FrameId]&FormationSim::BladeBit(S,Next))!=0;
    return true;
}
void FTactical::Relay(FSounding& S,FSounding& Guest,float Scale)
{
    for(const auto& C:Guest.Cues){
        if(C.Kind==EBeat::Click||C.Kind==EBeat::Lock||C.Kind==EBeat::Boot||
           C.Kind==EBeat::Shift||C.Kind==EBeat::Snapped)continue;
        auto Copy=C;Copy.Size*=Scale;S.Cues.Add(Copy);
    }
    Guest.Cues.Reset();
    for(auto& W:Guest.Ripples){
        if(W.Age==0.f&&W.Power>.69f)S.Ripple(W.At,W.Power*Scale);
        W.Age=10.f;
    }
}
void FTactical::Update(FSounding& S,float Dt,const FOrder& Order)
{
    if(S.Formation==0||S.Page==EWatch::Title||S.Page==EWatch::Hangar){
        if(Engaged)Leave(S);
        S.Update(Dt,Order);
        return;
    }
    if(!Engaged&&S.Playing())Begin(S);
    const auto Prior=S.Page;
    if(Engaged&&(Prior==EWatch::Loss||Prior==EWatch::Victory)){
        S.TacticalSlice=true;
        S.Update(Dt,Order);
        S.TacticalSlice=false;
        Settle(S,S.Delta);
    }else if(Engaged&&Prior==EWatch::Battle)S.Update(Dt,Order,this,FormationSim::Advance);
    else S.Update(Dt,Order);
    if(Engaged&&Prior==EWatch::Sortie)for(int I=0;I<Friends;I++)Escorts[I].Engine.Advance(Escorts[I],S.Delta);
}

void FTactical::Hunt(FSounding& S,FSounding& E,float Dt)
{
    using namespace FormationSim;
    if(E.Boss<=0){Sink(E,Dt);return;}
    const int K=E.BeastId;
    const bool Commit=E.Windup()>.28f||E.Move==ELeviathan::Plunge;
    auto& TargetId=Intercept[K];
    LastSeen[K]-=Dt;
    if(Pilot(S,TargetId).Health<=0||(!Commit&&LastSeen[K]<=0)){
        LastSeen[K]=1.8f;
        double Cost=1.e8;
        for(int J=0;J<=Friends;J++){
            const auto& P=J?Escorts[J-1]:S;
            if(P.Health<=0)continue;
            const double D=FVector::Dist2D(P.Pilot,E.Foe);
            // Retarget only between committed strikes, within reach.
            const double Window=Friends&&!E.Cargo?
                FMath::SmoothStep(1.4,3.7,double(ExposedFor[P.FrameId]))*
                (1.-FMath::SmoothStep(135.,280.,D)):0.;
            const double Score=D-(TargetId==P.FrameId?33.:0.)-
                (P.FrameId!=S.FrameId&&P.BeastId==K?27.:0.)-145.*Window;
            if(Score<Cost){Cost=Score;TargetId=P.FrameId;}
        }
    }
    auto& Victim=Pilot(S,TargetId);
    FSounding Attempt=Victim;
    Attempt.Cues.Reset();Attempt.Page=EWatch::Battle;
    Attempt.CopyOpponentFrom(E);
    Attempt.Linked=Victim.Linked&&Victim.BeastId==K;Attempt.Latch=Attempt.Linked?Victim.Latch:0;
    Ferry(S,Attempt);
    for(auto& Wave:Attempt.Ripples)Wave.Age=10.f;
    if(Attempt.Saved&&Attempt.Cargo)Attempt.Attack(ELeviathan::Scatter,1.85f);
    const bool Started=Attempt.ImpactDone;
    SetCrossings(*this,S,Attempt,Victim);
    Attempt.IntegrateEnemy(Dt);
    Attempt.Physics.CrossingCount=0;
    Attempt.Physics.TeamGrip={};
    ReserveDive(*this,S,Attempt,Victim);
    ReturnHull(S,Attempt);
    const bool Hit=Attempt.Health<Victim.Health||Attempt.Parries>Victim.Parries||
        (!Started&&Attempt.ImpactDone&&Attempt.Physics.LastContact.Hit());
    if(Hit)CopyReaction(Victim,Attempt);
    if(Attempt.Shell<E.Shell&&Attempt.VesselHit>0)S.Say(ESignal::Alarm,1.7f);
    // The trajectory is committed to one defender but others can interpose
    // their armour. Once a real contact is made the bite cannot hit twice.
    if(Friends&&!Attempt.ImpactDone&&Attempt.Windup()>.71f&&Attempt.Move!=ELeviathan::Ring){
        for(int I=0;I<=Friends;I++){
            auto& Other=I?Escorts[I-1]:S;
            if(&Other==&Victim||Other.Health<=0||FVector::Dist2D(Other.Pilot,E.Foe)>106.)continue;
            FSounding Block=Other;Block.CopyOpponentFrom(Attempt);
            Block.TacticalSlice=true;Block.Cues.Reset();Block.Page=EWatch::Battle;
            Ferry(S,Block);
            for(auto& W:Block.Ripples)W.Age=10.f;
            const bool BoatHit=Block.HitBoat;
            Block.HitBoat=true; // The ferry was checked above.
            Block.Physics.EnemyContact(Block,Dt,Other.Physics.Machine,E.Physics.Animal);
            Block.HitBoat=BoatHit;
            if(!Block.ImpactDone)continue;
            CopyReaction(Other,Block);Attempt.CopyOpponentFrom(Block);
            Relay(S,Block,I?.67f:1.f);
            break;
        }
    }
    E.CopyOpponentFrom(Attempt);
    E.Clock=S.Clock;E.Elapsed=S.Elapsed;E.Shell=S.Shell;E.Saved=S.Saved;
    if(Attempt.Lightning>S.Lightning)S.Lightning=Attempt.Lightning;
    Relay(S,Attempt,TargetId==S.FrameId?.91f:.69f);
}

void FTactical::Escort(FSounding& S,FSounding& A,float Dt,const FSwimmer* Before)
{
    using namespace FormationSim;
    if(A.Health<=0){
        A.Page=EWatch::Loss;A.Physics.Settle(A,Dt);
        Relay(S,A,.55f);
        return;
    }
    int& K=Engage[A.FrameId];
    auto& Timer=Decide[A.FrameId];Timer-=Dt;
    if(Contact(S,K).Boss<=0||(Timer<=0&&!A.Linked&&!A.Physics.InFlight()&&A.Recoil==0&&A.Sweep==0)){
        double Cost=1.e8;int Choice=-1;
        for(int I=0;I<3;I++){
            auto& E=Contact(S,I);
            if(E.Boss<=0)continue;
            const double D=FVector::Dist2D(A.Pilot,E.Foe);
            // Keep a wingman on the flanks, then converge when someone falls or
            // a creature starts a run on the convoy. Penalties are in metres.
            const double OtherTarget=Engage[Escorts[0].FrameId==A.FrameId?Escorts[1].FrameId:Escorts[0].FrameId];
            const double Cover=(I==S.BeastId?87.:I==OtherTarget?58.:0.);
            const double NewCost=D+Cover+(E.Underwater()?67.:0.)-(E.Cargo?132.:0.)-(K==I?35.:0.);
            if(NewCost<Cost){Cost=NewCost;Choice=I;}
        }
        if(Choice<0)return;
        Timer=1.44f+.2f*A.FrameId;
        if(K!=Choice){
            A.DropLine(.42f);A.Physics.ReleaseGrip();
            A.Physics.Line.Link=-1;A.Physics.Motion.Throwing=false;
            K=Choice;A.Physics.PulseHit=(Surge[A.FrameId]&(1u<<K))!=0;
        }
    }
    auto& E=Contact(S,K);
    A.CopyOpponentFrom(E);Ferry(S,A);
    const float Prev=E.Boss;
    FOrder O=A.Autopilot(true);
    const bool Defence=A.Cargo||A.Windup()>.59f;
    const float Range=A.Range();
    if(A.FrameId==0){
        if(Range<83.f&&A.Left==1&&!A.Switching()&&A.Recoil<=0&&!Defence&&A.Sweep<=0){
            O.Charge=false;O.Line=!A.LeftLock&&A.Secondary<.812f;
        }else if(Range>=83.f)O.Line=false;
    }else if(A.FrameId==1&&Range<64.f&&A.Move==ELeviathan::Exposed){
        O.Grab=A.Physics.Motion.HeldPart<0;
    }else if(A.FrameId==2){
        O.Forward=Range>117.f?1.f:Range<57.f&&!Defence?-.47f:0.f;
        O.Line=Range<277.f&&!A.Underwater()&&A.Heat<76.f&&!A.LeftLock&&A.Secondary<.943f;
        if(!Defence)O.Right=(A.Foe.Y>A.Pilot.Y?.19f:-.19f);
    }
    if(!A.Underwater()&&A.Cargo&&Range>92.f&&A.FrameId==0)O.Want=2;
    else if(!A.Cargo&&A.Left!=A.Frame().DefaultTool&&Range<88.f)O.Want=A.Frame().DefaultTool;
    const FMachine Old=A.Physics.Machine;
    const bool Spent=A.Slammed;
    A.Physics.GroupFire=true;
    // The leader can swap storage with a tracked swimmer. Before is
    // indexed by creature identity and remains valid for this tick only.
    const FSwimmer* GrabStart=Before&&A.BeastId==K&&K>=0&&K<Count?&Before[A.BeastId]:nullptr;
    A.IntegrateFollower(Dt,O,GrabStart);
    A.Physics.GroupFire=false;
    A.TacticalSlice=true;
    InterceptOthers(S,A,Old,Before,Dt,Spent);
    A.TacticalSlice=false;
    E.CopyOpponentFrom(A);
    if(E.Boss<Prev){AssistHits++;E.LastHit=1.f;}
    ReturnHull(S,A);
    Relay(S,A,.68f);
}
void FTactical::Separation(FSounding& S,float Dt,const FSwimmer* Before)
{
    FSounding* Team[3]={&S,&Escorts[0],&Escorts[1]};
    FSounding* Foes[3]={&Contact(S,0),&Contact(S,1),&Contact(S,2)};
    FVector PilotAt[3],FoeAt[3];
    for(int32 I=0;I<=Friends;++I)PilotAt[I]=Team[I]->Pilot;
    for(int32 I=0;I<3;++I)FoeAt[I]=Foes[I]->Foe;
    // Continuous velocity projection + bounded positional correction. With a
    // planted heel, most of the normal impulse goes to the swimmer.
    auto Pair=[Dt](FVector& A,FVector& B,FVector& VA,FVector& VB,double Width,double Part){
        const FVector Offset=A-B;
        const double Depth=Width-Offset.Size2D();
        if(Depth<=0.)return;
        const FVector Normal=Offset.GetSafeNormal2D(1.e-8,FVector::RightVector);
        const double Push=FMath::Min(Depth,Dt*42.);
        const double Approach=FMath::Min(0.,(VA-VB)|Normal);
        A+=Normal*(Push*Part);B-=Normal*(Push*(1.-Part));
        VA-=Normal*(Approach*Part*.79);
        VB+=Normal*(Approach*(1.-Part)*.79);
    };
    for(int I=0;I<3;I++){
        auto& A=Contact(S,I);
        if(A.Boss<=0)continue;
        const double Rise=FMath::SmoothStep(-34.,-5.,double(A.Physics.Depth));
        for(int J=I+1;J<3;J++){
            auto& B=Contact(S,J);
            if(B.Boss<=0)continue;
            const double Lift=FMath::SmoothStep(-34.,-5.,double(B.Physics.Depth));
            const double W=(FormationSim::Radius[I]+FormationSim::Radius[J])*FMath::Min(Rise,Lift);
            Pair(A.Foe,B.Foe,A.FoeV,B.FoeV,W,.5);
        }
        for(int J=0;J<=Friends;J++){
            auto& P=J?Escorts[J-1]:S;
            if(!J&&I==S.BeastId)continue;
            Pair(P.Pilot,A.Foe,P.Impulse,A.FoeV,42.*Rise,P.Fastened?.07:.37);
        }
    }
    for(int J=0;J<Friends;J++){
        auto& P=Escorts[J];
        Pair(S.Pilot,P.Pilot,S.Impulse,P.Impulse,33.,S.Fastened?.05:.31);
        if(J){
            auto& B=Escorts[0];
            Pair(P.Pilot,B.Pilot,P.Impulse,B.Impulse,33.,.5);
        }
        const FVector Axis=FRotator(0,S.Physics.HullYaw,0).Vector();
        FVector Base=FMath::ClosestPointOnSegment(P.Pilot,S.Boat+Axis*18.,S.Boat-Axis*16.);
        FVector V=S.Physics.ShipV;
        Pair(P.Pilot,Base,P.Impulse,V,28.,1.);
    }
    // Broad-phase steering corrected the roots after the individual rigs
    // had already been solved. Move the planted feet and hulls with them.
    for(int32 I=0;I<=Friends;++I){
        const FVector D=Team[I]->Pilot-PilotAt[I];
        Team[I]->Pilot=PilotAt[I];
        Carapace::TranslatePilot(*Team[I],D);
    }
    for(int32 I=0;I<3;++I){
        const FVector D=Foes[I]->Foe-FoeAt[I];
        Foes[I]->Foe=FoeAt[I];
        Carapace::TranslateAnimal(*Foes[I],D);
    }
    Carapace::Constrain(S,Dt,Team,1+Friends,Foes,3,Before);
}

void FTactical::InterceptOthers(FSounding& S,FSounding& P,const FMachine& Old,
                                const FSwimmer* Before,float Dt,bool Slammed)
{
    using namespace FormationSim;
    if(P.Physics.InFlight()){
        FSounding* Participants[3];
        for(int I=0;I<3;I++)Participants[I]=I==P.BeastId?&P:&Contact(S,I);
        const int32 Added=P.Physics.Fly(P,Dt,Before,Participants);
        if(P.FrameId==S.FrameId)SideHits+=Added;
        else AssistHits+=Added;
    }
    auto& BladeMask=Slash[P.FrameId];
    auto& PulseMask=Surge[P.FrameId];
    if(P.Sweep<=0||P.Sweep>.951f)BladeMask=0;
    else if(P.Cut)BladeMask|=BladeBit(P,P.BeastId);
    if(P.Shock<=0)PulseMask=0;
    else if(P.Physics.PulseHit)PulseMask|=uint8(1u<<P.BeastId);
    const bool Blade=P.Left==1&&!P.Physics.BladeBlocked&&FTideMelee::Pass(P.FrameId,P.Sweep)>0;
    const bool Hammer=P.Recoil>0.f&&!Slammed&&P.PunchCycle()>.09f&&P.PunchCycle()<=.579f&&!P.Slammed;
    for(int I=0;I<3;I++){
        auto& E=Contact(S,I);
        if(I==P.BeastId||E.Boss<=0)continue;
        const bool SlashNow=Blade&&!(BladeMask&BladeBit(P,I));
        const bool PulseNow=P.Shock>0&&!(PulseMask&(1u<<I));
        const bool PunchNow=Hammer&&!P.Slammed;
        if(!PulseNow&&!SlashNow&&!PunchNow)continue;
        const auto Distance=FVector::Dist2D(P.Pilot,E.Foe);
        if(Distance>(PulseNow?182.:137.))continue;
        // Replay the exact swept knuckles / edge against this creature only.
        // No progression of locomotion or load, and each hit is charged once.
        FSounding Replay=P;
        Replay.CopyOpponentFrom(E);Replay.TacticalSlice=true;Replay.Cues.Reset();
        Replay.Physics.PulseHit=!PulseNow;Replay.Cut=!SlashNow;Replay.Slammed=!PunchNow;
        Replay.Physics.Splashed=Replay.Physics.HammerWet=true;
        for(auto& Wave:Replay.Ripples)Wave.Age=10.f;
        Replay.Physics.Strike(Replay,Dt,Old,Before[I]);
        if(Replay.Boss>=E.Boss)continue;
        E.CopyOpponentFrom(Replay);
        // Preserve the contact on the struck track. The pilot still owns
        // its own impact, which can be at the very other end of the tool.
        E.Physics.LastDamage=Replay.Physics.LastDamage;
        if(Replay.Physics.SwordHits>P.Physics.SwordHits){
            BladeMask|=BladeBit(P,I);P.Physics.SwordHits=Replay.Physics.SwordHits;
            P.Physics.BladeResist=FMath::Max(P.Physics.BladeResist,Replay.Physics.BladeResist);
        }
        if(Replay.Physics.HammerHits>P.Physics.HammerHits){
            P.Slammed=true;P.Physics.HammerHits=Replay.Physics.HammerHits;
            P.Physics.HammerResist=Replay.Physics.HammerResist;
        }
        if(PulseNow&&Replay.Physics.PulseHit)PulseMask|=uint8(1u<<I);
        P.Physics.Carrier=Replay.Physics.Carrier;P.Physics.Seat=Replay.Physics.Seat;
        P.Hits=Replay.Hits;P.Chain=Replay.Chain;P.ChainBest=Replay.ChainBest;
        P.ComboTime=Replay.ComboTime;P.Capacitor=Replay.Capacitor;P.Impulse=Replay.Impulse;
        P.Damage=Replay.Damage;P.Shake=Replay.Shake;P.LastStrike=Replay.LastStrike;
        P.Flash=P.Jolt=1.f;P.Slow=FMath::Max(P.Slow,Replay.Slow);
        if(P.Message==ESignal::Miss)P.SignalTime=0;
        if(P.FrameId==S.FrameId)++SideHits;
        else ++AssistHits;
        Relay(S,Replay,P.FrameId==S.FrameId?.94f:.59f);
    }
}
void FTactical::Sink(FSounding& E,float Dt)
{
    E.Physics.AnimalCorrection=FVector::ZeroVector;
    E.MoveTime+=Dt;
    E.LastHit=FMath::Max(0.f,E.LastHit-1.9f*Dt);
    E.FoeV*=FMath::Exp(-Dt*2.6f);E.Foe+=E.FoeV*Dt;
    E.Physics.VerticalMotion(E,Dt);
    E.Physics.Animal.FollowPose(E,Dt);
}
void FTactical::Settle(FSounding& S,float Dt)
{
    if(Dt<=0)return;
    while(Dt>1.e-5f){
        const float H=FMath::Min(1.f/120.f,Dt);Dt-=H;
        // Capture the entire prior island before the leader starts its
        // recovery. The wreck can still be supporting a hostile appendage.
        FSwimmer Before[3];
        for(int I=0;I<3;I++)Before[I]=Contact(S,I).Physics.Animal;
        S.Physics.SettleFinal(S,H);
        for(auto& E:Tracks){
            E.Clock=S.Clock;
            if(E.Boss>0&&E.Move!=ELeviathan::Recover)E.Attack(ELeviathan::Recover,2.7f);
            Sink(E,H);
        }
        for(int I=0;I<Friends;I++){
            auto& A=Escorts[I];
            A.Page=A.Health<=0?EWatch::Loss:S.Page;A.Physics.SettleFinal(A,H);
            A.Cues.Reset();
        }
        FSounding* Team[3]={&S,&Escorts[0],&Escorts[1]};
        FSounding* Foes[3]={&Contact(S,0),&Contact(S,1),&Contact(S,2)};
        Carapace::Constrain(S,H,Team,1+Friends,Foes,3,Before);
        if(S.Water.Advance)S.Water.Advance(S.Water.Producer,S,H);
    }
}
void FTactical::Elimination(FSounding& S)
{
    for(int Id=0;Id<3;Id++){
        auto& E=Contact(S,Id);
        if(E.Boss>0||E.Move==ELeviathan::Sunk)continue;
        E.Attack(ELeviathan::Sunk,5.6f);
        S.Emit(EBeat::Dying,E.Foe,1.2f);
        S.Cues.Last().Creature=Id;
        S.Ripple(E.Foe,2.3f);
        ++Sunk;
    }
    if(S.Health<=0||S.Shell<=0){
        S.Change(EWatch::Loss);
        S.Emit(EBeat::Dying,S.Health<=0?S.Pilot:S.Boat,.7f);
        return;
    }
    if(Sunk==Count){
        S.Goal=true;
        S.Score=FMath::RoundToInt((3600.f+S.Health*14+S.Shell*25+S.Parries*180+S.ChainBest*90+
            FMath::Max(0.f,260.f-S.Elapsed)*11.f)*(S.Opt.Level==2?1.35f:S.Opt.Level==0?.77f:1.f));
        S.FreshRecord=S.Score>S.Opt.Best;
        S.Opt.Best=FMath::Max(S.Score,S.Opt.Best);S.Opt.Survived++;
        S.Change(EWatch::Victory);return;
    }
    if(S.Boss<=0)Cycle(S,true);
}
void FTactical::Step(FSounding& S,float Dt,const FOrder& Order)
{
    Shift=FMath::Max(0.f,Shift-Dt);
    if(!S.Physics.Seated||!Tracks[0].Physics.Seated||!Tracks[1].Physics.Seated||
          (Friends&&(!Escorts[0].Physics.Seated||!Escorts[1].Physics.Seated))){
        FSounding* Team[3]={&S,&Escorts[0],&Escorts[1]};
        FSounding* Foes[3]={&Contact(S,0),&Contact(S,1),&Contact(S,2)};
        Carapace::PrimePassage(S,Team,1+Friends,Foes,3);
    }
    FormationSim::Routes(*this,S,Dt);
    const FMachine Old=S.Physics.Machine;
    const bool Spent=S.Slammed;
    FSwimmer Before[3];
    for(int I=0;I<3;I++)Before[I]=Contact(S,I).Physics.Animal;
    S.TacticalSlice=true;
    S.Physics.GroupFire=true;
    FormationSim::SetCrossings(*this,S,S,S);
    S.Integrate(Dt,Order);
    S.Physics.CrossingCount=0;
    S.Physics.TeamGrip={};
    FormationSim::ReserveDive(*this,S,S,S);
    S.Physics.GroupFire=false;
    const float H=S.Delta;
    // A quiet, unguarded machine leaves a predictable silhouette.
    // Read the same visible motion on the leader and on each escort.
    // Bracing and putting an arm to work erase that opening quickly.
    if(Friends)for(int J=0;J<3;++J){
        const auto& P=Pilot(S,J);
        auto& Time=ExposedFor[J];
        const bool Alert=P.Fastened||P.Brace>.35f||P.Health<=0.f||
            P.Sweep>0.f||P.Recoil>0.f||P.Charge>.08f||P.Linked||
            P.Physics.Motion.Grappling()||P.Dash>0.f||P.Shock>0.f;
        const bool Still=(P.PilotV+P.Impulse).SizeSquared2D()<4.3*4.3;
        Time=FMath::Clamp(Time+H*(Alert?-5.f:Still?1.f:-2.5f),0.f,4.2f);
    }
    for(auto& E:Tracks)Hunt(S,E,H);
    InterceptOthers(S,S,Old,Before,H,Spent);
    for(int I=0;I<Friends;I++)Escort(S,Escorts[I],H,Before);
    Separation(S,H,Before);
    S.TacticalSlice=false;
    Elimination(S);
}
