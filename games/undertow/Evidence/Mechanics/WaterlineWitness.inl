static void WaterlineWitness(int32 Id,double Distance,double Phase){
        using namespace ActionTrials;
        if(!Carapace::Skeleton(Id)||Carapace::Skeleton(Id)->Morphology()<1.01)return;
        FSounding S;S.Region=1;S.Opt.Level=0;S.Clock=float(Phase);
        Setup(S,2,Id,Distance,2,ELeviathan::Plunge,1.3f);
        auto& P=S.Physics;
        auto& A=P.Animal;
        for(int32 I=0;I<450;++I){
            Step(S);
            if(I%10==0||P.Depth< -22.f&&A.Crown.Z<3.)printf("K%d t%d depth%.3f a%d covered%d c(%.3f,%.3f,%.3f) spot(%.3f,%.3f,%.3f) water%.4f\n",Id+1,I,P.Depth,int(S.Move),int(A.Covered),A.Crown.X,A.Crown.Y,A.Crown.Z,A.SurfacePoint.X,A.SurfacePoint.Y,A.SurfacePoint.Z,OceanState::Height(S,A.SurfacePoint,true));
            if(P.Depth< -22.f&&A.Crown.Z<.18)break;
        }
        // Keep the exact actor pose. Find a real vertex that leaves the
        // surface when a 30 Hz water update lowers the local level by 12 cm.
        double Level=0.;
        S.Water.Context=&Level;
        S.Water.Displaced=[](const void* Context,FVector){return FVector(0.,0.,*static_cast<const double*>(Context));};
        auto Visible=[&](double H){
            Level=H;A.RefreshExposure(S);
            const auto W=A.SurfacePoint;
            printf("  level% .6f -> visible%d W(%7.4f,%7.4f,%7.4f) clear%.5f crown%.5f\n",H,int(!S.Underwater()),W.X,W.Y,W.Z,W.Z-OceanState::Height(S,W,true),A.Crown.Z-OceanState::Height(S,A.Crown,true));
            return !S.Underwater();
        };
        double Low=-2.82,High=2.82;
        const bool Initial=Visible(Low)&&!Visible(High);
        for(int32 I=0;I<15;++I){
            const double Middle=(Low+High)*.5;
            if(Visible(Middle))Low=Middle;else High=Middle;
        }
        Visible(Low);
        const FVector Spot=A.SurfacePoint;
        const bool Submerged=!Visible(Low+.05);
        const bool Exposed=Visible(Low-.07);
        const double Clear=Spot.Z-OceanState::Height(S,Spot,true);
        const float HP=S.Boss;
        auto& R=P.Shot;
        R=FFlight{};R.Flying=true;R.Strength=.5f;
        R.Origin=R.At=Spot+FVector::UpVector*3.84;
        R.Velocity=FVector(0.,0.,-921.5);
        P.Fly(S,Tick,&A);
        printf("K%d dist%.1f phase%.3f at(%.4f,%.4f,%.4f) first%d threshold %.5f covered%d exposed%d clear%.5f hits%d wet%d damage%.3f\n",Id+1,Distance,Phase,Spot.X,Spot.Y,Spot.Z,int(Initial),Low,int(Submerged),int(Exposed),Clear,P.RailHits,P.WaterHits,HP-S.Boss);
}

static int ConvoyLane(int Id,int Site)
{
    using namespace ActionTrials;
    using namespace Carapace::Pressure;
    FSounding S;S.Region=1;S.Opt.Level=0;
    Setup(S,2,Id,58.,2);
    S.Pilot=FVector(44.,Site==2?27.:0.,0.);
    S.Foe=S.Pilot+FVector(Site?86.:58.,0.,0.);
    S.Boat=Site?FVector(116.,92.,0.):FVector(302.,92.,0.);
    S.Physics.Initialize(S);S.Attack(ELeviathan::Plunge,1.3f);
    auto& P=S.Physics;const auto& A=P.Animal;
    double Lowest=0.,Span=999.,Rise=999.,MinBottom=999.,Closest=999.,Peak=0.,Coast=999.;
    int Concealed=0,Gap=0,Hull=0,Intersect=0,Fall=0,Launch=0,Rear=0,FalseOccluded=0;
    for(int K=0;K<1000;++K){
        const auto Old=S.Foe;int32 Last=P.BodyStops;
        bool Before=P.InAir;Step(S);
        if(Before&&!P.InAir){Fall++;break;}
        if(!Before&&P.InAir)Launch++;
        if(!S.Playing())break;
        if(S.Move!=ELeviathan::Plunge&&S.Move!=ELeviathan::Breach)continue;
        const double Tide=A.Crown.Z-OceanState::Height(S,A.Crown,true);
        FalseOccluded+=int(S.Underwater()&&Tide>.0001);
        Peak=std::max(Peak,(Old-S.Foe).Size2D());
        if(P.Depth< -22.){
            FVector Inward;
            const double Credit=OceanState::SwimClearance(Id,S.Foe,Inward);
            Coast=std::min(Coast,Credit);
            MinBottom=std::min(MinBottom,Carapace::KeelRoom(A,2.));
        }
        const auto Axis=FRotator(0.,P.HullYaw,0.).Vector();
        const double Dist=FVector::Dist2D(S.Foe,FMath::ClosestPointOnSegment(S.Foe,S.Boat-Axis*20.,S.Boat+Axis*21.));
        Closest=std::min(Closest,Dist);
        if(S.Move==ELeviathan::Breach){Rise=std::min(Rise,Dist);}
        if(Last<P.BodyStops){++Gap;if(K<200)Rear++;}
        if(K%4==0){
            FBody Boat,Animal,Hero;Boat.Ferry(S);Animal.Creature(S);Hero.Driver(S);
            FTouch T;
            Hull+=int(Intersects(Animal,Boat,FVector::ZeroVector,T));
            Intersect+=int(Intersects(Hero,Animal,FVector::ZeroVector,T));
        }
        Lowest=std::min(Lowest,double(P.Depth));
        Concealed+=int(S.Underwater());
    }
    const bool OK=Launch==1&&Fall==1&&Lowest< -52.&&Concealed>60&&!FalseOccluded&&!Intersect&&!Hull&&Coast>-.1&&MinBottom>=-.001;
    printf("%s convex K%d mode%d deep%.3f hidden%d arrest%d/%d boatD%.3f rise%.3f step%.3f coast%.2f gap%.2f overlap%d/%d air%d/%d false%d\n",
        OK?"OK":"FAIL",Id+1,Site,Lowest,Concealed,Gap,Rear,Closest,Rise,Peak,Coast,MinBottom,Intersect,Hull,Launch,Fall,FalseOccluded);
    return OK?0:1;
}
// Actual 3-on-3 branches, main vessel, both faces of the gate and the
// ten repeated dry-dock walls. Counts refer to complete simulation ticks.
static int FleetWater(int Site,bool Recovery=false){
    using namespace Carapace;
    using namespace Carapace::Pressure;
    FSounding S;S.Formation=2;S.Region=Site%3;S.Opt.Level=0;
    const int Frame=(Site+2)%3,Kind=Site%3;
    ActionTrials::Setup(S,Frame,Kind,108.,2);
    S.Pilot={27.,Site<3?-10.:6.,0.};S.Foe=S.Pilot+FVector(104.,0.,0.);
    S.Physics.Initialize(S);
    FTactical Group;Group.Begin(S);
    if(Site>=3){
        auto& P=Group.Escorts[1];P.Pilot={18.,55.,0.};P.Heading=0.f;
        P.Physics=FDynamics{};P.Physics.Initialize(P);
        auto& Guest=Group.Tracks[0];
        Guest.Foe={280.,-58.,0.};Guest.Pilot=Group.Escorts[0].Pilot;
        Guest.Physics=FDynamics{};Guest.Physics.Initialize(Guest);
    }
    if(Site>=6){
        S.Pattern=Site<9?0:1;
        const double R=Kind==0?66.:Kind==1?70.:69.,Offset=Site<9?38.:-34.;
        const double Angle=Offset*3.141592653589793/180.;
        const double Az=std::atan2(R*std::sin(Angle),124.-R*std::cos(Angle));
        const FVector Along(std::cos(Az),std::sin(Az),0.);
        S.Foe={-248.,0.,0.};S.Pilot=S.Foe+Along*124.;
        S.FoeYaw=float(Az*180./3.141592653589793);S.Heading=FRotator::NormalizeAxis(S.FoeYaw+180.f);
        S.Boat=FVector(-63.,92.,0.);
        S.Physics=FDynamics{};S.Physics.Initialize(S);
        for(int J=0;J<2;++J){
            auto& Escort=Group.Escorts[J];
            Escort.Pilot=FVector(-221.,J?78.:-78.,0.);Escort.Heading=0.f;
            Escort.Physics=FDynamics{};Escort.Physics.Initialize(Escort);
        }
    }
    S.Attack(ELeviathan::Plunge,1.3f);
    FormationSim::ReserveDive(Group,S,S,S);
    int Frames=0,Hidden=0,Overlap=0,Static=0,Returns=0,Lost=0,Cycles=0,Air=0;
    int LastStops=0;float LastHP=Group.Contact(S,Kind).Boss;
    double Bottom=1.e6,Ship=1.e6,Near=1.e6,Offset=1.e6,Peak=0.,Depth=0.;
    std::map<std::string,int> Counts;
    auto Report=[&](std::string Pair,int T,FVector At){
        int& N=Counts[Pair];
        if(++N==1)printf("site%d tick%d %s at %.2f,%.2f,%.2f\n",Site,T,Pair.c_str(),At.X,At.Y,At.Z);
    };
    const auto& Scene=Harbour(S.Region);
    FBody Fort;const FTransform Identity(FQuat::Identity,FVector::ZeroVector);
    Fort.Add(Scene.Gate,Identity,0);
    if(S.Region)Fort.Add(Scene.Shore,Identity,1);
    else for(int Bank:{-1,1})for(int I=-2;I<=2;I++)
        Fort.Add(Scene.Shore,FTransform(FRotator(0.,Bank>0?0.:180.,0.),{I*184.,Bank*218.,0.}),1);
    int Interrupted=0,CameUp=0,Recovered=0,HoldTicks=0,MaxHold=0,FirstHold=-1,LostHold=0;
    int FirstReturn=-1,RecoveredAt=-1,StrainAt=-1,Deadline=Recovery?2880:1440;
    bool OffBalance=false;
    for(int T=0;T<Deadline&&S.Playing();++T){
        const auto& Previous=Group.Contact(S,Kind);
        const auto PhaseBefore=Previous.Move;
        const float DepthBefore=Previous.Physics.Depth;
        const int Arrests=Previous.Physics.BodyStops;
        const float Load=Previous.Strain;
        const auto Before=Group.Contact(S,Kind).Foe;
        if(Site>=3&&(T==84||T==272))Cycles+=int(Group.Cycle(S,true));
        const bool Flew=Group.Contact(S,Kind).Physics.InAir;
        Group.Update(S,ActionTrials::Tick,FOrder{});
        auto& Target=Group.Contact(S,Kind);auto& P=Target.Physics;
        const auto& A=P.Animal;
        ++Frames;
        if(Recovery){
            using E=ELeviathan;
            const bool Dipped=PhaseBefore==E::Breach||PhaseBefore==E::Plunge;
            if(Dipped&&Target.Move==E::Exposed&&DepthBefore<-3.&&Load>=100.){
                ++Interrupted;
                OffBalance=true;
                if(StrainAt<0)StrainAt=T;
                printf("interrupt site%d tick%d from%d hp%.1f strain%.2f depth%.2f vertical%.2f\n",Site,T,int(PhaseBefore),Target.Boss,Load,P.Depth,P.VerticalSpeed);
            }
            if(OffBalance&&P.Depth>=0.&&!Target.Underwater()&&Target.Boss>0.f){
                ++CameUp;
                printf("surfaced site%d tick%d event%d hp%.1f depth%.3f vertical%.3f\n",Site,T,CameUp,Target.Boss,P.Depth,P.VerticalSpeed);
                if(FirstReturn<0)FirstReturn=T;
                OffBalance=false;
            }
            if(Interrupted&&Recovered<Interrupted&&Target.Move!=E::Exposed&&Target.Boss>0.f){
                if(RecoveredAt<0)RecoveredAt=T;
                ++Recovered;
                printf("recover site%d tick%d phase%d hp%.1f depth%.2f wet%d\n",Site,T,int(Target.Move),Target.Boss,P.Depth,int(Target.Underwater()));
            }
            const bool Pinned=Target.Move==E::Exposed&&P.Depth<-8.&&P.Depth<DepthBefore+.001&&P.BodyStops>Arrests;
            HoldTicks=Pinned?HoldTicks+1:0;
            if(HoldTicks>MaxHold){MaxHold=HoldTicks;FirstHold=T-HoldTicks+1;}
            if(Pinned&&HoldTicks==24)++LostHold;
        }
        Peak=std::max(Peak,(Before-Target.Foe).Size2D());
        Depth=std::min(Depth,double(P.Depth));
        if(T%120==0)printf("track%d k%d tick%d op%d time%.2f h%.2f v%.2f air%d arrests%d anchor(%.1f,%.1f) boat(%.1f,%.1f)\n",
            Site,Kind+1,T,int(Target.Move),Target.MoveTime,P.Depth,P.VerticalSpeed,int(P.InAir),P.BodyStops,Target.Foe.X,Target.Foe.Y,S.Boat.X,S.Boat.Y);
        if(Site>=3&&((T%20==0&&T<644)||P.BodyStops>LastStops||LastHP!=Target.Boss)){
            printf("proximity%d tick%d phase%d (%.1f,%.1f,%.1f) stop%d hp%.2f strain%.1f",Site,T,int(Target.Move),Target.Foe.X,Target.Foe.Y,P.Depth,P.BodyStops,Target.Boss,Target.Strain);
            for(int I=0;I<3;I++){
                auto& M=Group.Pilot(S,I);
                auto& B=Group.Contact(S,I);
                printf(" M%d %.1f,%.1f = %.2f K%d %.1f,%.1f = %.2f",I+1,M.Pilot.X,M.Pilot.Y,FVector::Dist2D(Target.Foe,M.Pilot),I+1,B.Foe.X,B.Foe.Y,FVector::Dist2D(Target.Foe,B.Foe));
            }
            printf("\n");
        }
        LastHP=Target.Boss;LastStops=P.BodyStops;
        if(P.InAir)++Air;
        if(Flew&&!P.InAir)++Returns;
        if(Target.Underwater()){
            ++Hidden;
            Lost+=int(A.Crown.Z>OceanState::Height(Target,A.Crown,true)+.0001);
        }
        if(P.Depth< -22.){
            FVector Inward;
            Bottom=std::min(Bottom,Carapace::KeelRoom(A,2.));
            Offset=std::min(Offset,OceanState::SwimClearance(Kind,Target.Foe,Inward));
        }
        FBody Bodies[7];
        for(int I=0;I<3;I++){
            auto& Machine=Group.Pilot(S,I);
            Bodies[I].Driver(Machine);
            Bodies[I+3].Creature(Group.Contact(S,I));
            Near=std::min(Near,FVector::Dist2D(Target.Foe,Machine.Pilot));
        }
        Bodies[6].Ferry(S);
        Ship=std::min(Ship,FVector::Dist2D(Target.Foe,S.Boat));
        const auto Id=[&](int Body,int Member)->std::string{
            if(Body==6)return "Ferry";
            if(Body<3)return std::string("M")+std::to_string(1+Body)+"."+Armour[Body]->Bones.Id[Member];
            return std::string("K")+std::to_string(Body-2)+"."+Hulls(Body-3)->Bones.Id[Member];
        };
        for(int I=0;I<7;++I){
            FTouch Touch;
            for(int J=I+1;J<7;++J){
                if(!Intersects(Bodies[I],Bodies[J],FVector::ZeroVector,Touch))continue;
                ++Overlap;Report(Id(I,Touch.First)+"/"+Id(J,Touch.Second),T,Touch.Hit.At);
            }
            if(Intersects(Bodies[I],Fort,FVector::ZeroVector,Touch)){
                ++Static;Report(Id(I,Touch.First)+(Touch.Second?"/Shore":"/Gate"),T,Touch.Hit.At);
            }
        }
    }
    for(auto& It:Counts)printf("site%d pair %s ticks%d\n",Site,It.first.c_str(),It.second);
    if(Recovery){
        const bool Good=Frames>=1440&&Bottom>=-.001&&Hidden>=60&&Interrupted&&CameUp==Interrupted&&Recovered==Interrupted&&FirstReturn>StrainAt&&RecoveredAt>StrainAt&&!Overlap&&!Static&&!Lost&&!LostHold&&Cycles==2;
        printf("%s interrupted site%d ticks%d breaks%d resurfaces%d recovers%d maxhold%d tick%d hit%d surface%d resume%d hidden%d swaps%d min%.2f pairs%d static%d stale%d\n",Good?"OK":"FAIL",Site,Frames,Interrupted,CameUp,Recovered,MaxHold,FirstHold,StrainAt,FirstReturn,RecoveredAt,Hidden,Cycles,Bottom,Overlap,Static,Lost);
        fflush(stdout);
        return int(!Good);
    }
    bool Good=Frames==1440&&Bottom>=-.001&&Hidden>=60&&Air>70&&Returns==1&&!Overlap&&!Static&&!Lost&&Cycles==(Site>=3?2:0);
    printf("%s fleet site%d frames%d hidden%d sky%d land%d swaps%d min%.2f margin%.2f minship%.2f pilot%.2f depth%.2f peak%.3f pairs%d static%d stale%d\n",Good?"OK":"FAIL",Site,Frames,Hidden,Air,Returns,Cycles,Bottom,Offset,Ship,Near,Depth,Peak,Overlap,Static,Lost);
    fflush(stdout);
    return int(!Good);
}
static int FerryPass(int Id,int Index,bool Verbose,bool Field=false)
{
    using namespace Carapace;
    using namespace Carapace::Pressure;
    FSounding S;FTactical Formation;FReservoir Water;
    S.Formation=0;S.Region=Id;S.FrameId=S.BeastId=Id;
    S.Reset(EWatch::Battle);S.Clock=3.9f;S.Hidden=true;S.CameraMode=4;
    S.Locked=false;S.Left=S.Requested=0;
    S.Pilot={-125.,-85.,0.};S.Foe={322.,-137.,0.};S.Heading=0.f;S.Attack(ELeviathan::Recover,24.f);
    const double Angle=Index*30.;
    S.Pilot=S.Boat+FVector(-26.,0.,0.)-FRotator(0.,Angle,0.).Vector()*70.;
    S.Foe=S.Pilot+FRotator(0.,Angle-38.,0.).Vector()*207.;
    if(Field){
        // Independent series. The original radiating fixture is preserved as
        // crestall, including the headings that spawn beyond the breakwater.
        S.Pilot.Y=FMath::Clamp(S.Pilot.Y,-145.,145.);
        S.Foe.Y=FMath::Clamp(S.Foe.Y,-120.,120.);
    }
    S.FoeYaw=FRotator::NormalizeAxis(float(Angle+142.));S.Pattern=0;
    S.Attack(ELeviathan::Plunge,1.2f);S.Physics.Initialize(S);Water.Bind(S,&Formation);
    auto& P=S.Physics;auto& A=P.Animal;
    FTransform Prior[64];
    FBody Wall;const auto& Port=Harbour(Id);const FTransform World(FQuat::Identity,FVector::ZeroVector);
    Wall.Add(Port.Gate,World,0);
    if(Id)Wall.Add(Port.Shore,World,1);
    else for(int Bank:{-1,1})for(int I=-2;I<=2;I++)
        Wall.Add(Port.Shore,FTransform(FRotator(0.,Bank>0?0.:180.,0.),{I*184.,Bank*218.,0.}),1);
    int Held=0,Worst=0,Start=0,Step=0,Crush=0,Static=0,Press=0,Resets=0;
    double Deep=0.,Peak=0.,Space=999.;
    int HeldRise=0,WorstRise=0,FirstRise=0;
    const int Began=int(S.Move);
    for(int T=1;T<=2520&&S.Page==EWatch::Battle;++T){
        const int Stops=P.BodyStops;const auto Before=S.Foe;
        const double PriorDepth=P.Depth;
        S.Cues.Reset();Formation.Update(S,ActionTrials::Tick,FOrder{});
        const auto& Origin=A.Link[0];
        double Local=0.;
        for(int I=0;I<A.Num;++I){
            const auto& Now=A.Link[I];
            const FTransform Joint((Origin.GetRotation().Inverse()*Now.GetRotation()).GetNormalized(),
                Origin.InverseTransformPosition(Now.GetLocation()));
            if(T>1)Local=std::max(Local,(Prior[I].GetLocation()-Joint.GetLocation()).Size()+3.*Prior[I].GetRotation().AngularDistance(Joint.GetRotation()));
            Prior[I]=Joint;
        }
        Held=T>1&&Local<1.e-5?Held+1:0;
        if(Held>Worst){Worst=Held;Start=T-Held+1;}
        if(P.BodyStops>Stops)++Resets;
        // ReleaseLinks can keep bone rotation alive during a hold. Check
        // actual ascent as well, independently of individual joint motion.
        const bool Rise=S.Move==ELeviathan::Breach&&P.Depth<-15.&&P.BodyStops>Stops;
        HeldRise=Rise&&P.Depth<PriorDepth+.001?HeldRise+1:0;
        if(HeldRise>WorstRise){WorstRise=HeldRise;FirstRise=T-HeldRise+1;}
        if(Verbose&&(T%30==0||Held==1||Held==8||Held==32)){
            printf("wake K%d %d t%d op%d bearing%.1f local%.6f z%.2f S(%.1f,%.1f) K(%.1f,%.1f) v%.2f,%.2f dist%.1f span%.1f shift%.2f h%d r%d\n",Id+1,Index,T,int(S.Move),S.FoeYaw,Local,P.Depth,S.Boat.X,S.Boat.Y,S.Foe.X,S.Foe.Y,S.FoeV.X,S.FoeV.Y,FVector::Dist2D(S.Foe,S.Boat),S.Range(),P.AnimalCorrection.Size(),Held,P.BodyStops);
        }
        Deep=std::min(Deep,double(P.Depth));Peak=std::max(Peak,(S.Foe-Before).Size2D());
        Space=std::min(Space,FVector::Dist2D(S.Foe,S.Boat));
        FBody Ferry,Beast,Actor;Ferry.Ferry(S);Beast.Creature(S);Actor.Driver(S);
        FTouch Touch;
        if(Intersects(Beast,Ferry,FVector::ZeroVector,Touch))++Crush;
        if(Intersects(Actor,Beast,FVector::ZeroVector,Touch))++Press;
        if(Intersects(Beast,Wall,FVector::ZeroVector,Touch)){
            if(!Static)printf("shore K%d %d tick%d bone%s xyz%.1f,%.1f,%.1f action%d ratio%.2f yaw%.1f pos(%.1f %.1f) depth%.2f speed(%.1f %.1f)\n",Id+1,Index,T,A.Bind->Id[Touch.First].c_str(),Touch.Hit.At.X,Touch.Hit.At.Y,Touch.Hit.At.Z,int(S.Move),S.MoveRatio(),S.FoeYaw,S.Foe.X,S.Foe.Y,P.Depth,S.FoeV.X,S.FoeV.Y);
            ++Static;
        }
        Step=T;
    }
    const bool OK=!Static&&!Press&&!Crush&&Worst<24&&WorstRise<24&&Step==2520;
    printf("%s wake K%d dive%d initial%d ticks%d frozen%d from%d arrests%d hull%d machine%d static%d space%.2f deep%.2f step%.3f waterhold%d since%d\n",
        OK?"OK":"FAIL",Id+1,Index,Began,Step,Worst,Start,Resets,Crush,Press,Static,Space,Deep,Peak,WorstRise,FirstRise);
    fflush(stdout);
    return !OK;
}
// Standard controller + Tactical. Mirrors the 27 opening cells used by the
// intention study but keeps just the six pressure runs for rapid iteration.
// Carry a known tangential velocity onto both quays and the gate aprons.
// Search for first triangle contact, then advance the solver with the same
// 120 Hz time step as play. Test glancing, separating and normal approaches.
static int BankProjection()
{
    using namespace ActionTrials;
    using namespace Carapace;
    using namespace Carapace::Pressure;
    int Fail=0;
    for(int Kind=0;Kind<3;Kind++){
        int Samples=0,Touch=0,Escaped=0;
        double Lost=0.,Return=0.,Step=0.,Push=0.;
        for(int Site=0;Site<3;Site++)for(int Side:{-1,1})for(int Gate=0;Gate<2;Gate++){
            FSounding S;S.Region=Site;
            Setup(S,Kind,Kind,138.,1);
            S.Foe=FVector(Gate?-253.:138.,0.,0.);
            const FVector Inland(0.,-Side,0.);
            for(int Gap=1;Gap<=151;Gap+=3)for(double Forward:{-47.,0.,28.})for(double Cross:{-83.,0.,42.}){
                S.Foe.Y=Side*((Gate?143.8:215.36)-Gap);
                if(S.Foe.Y*Side<1.)continue;
                S.FoeV=FVector(26.,0.,0.)+Forward*Inland;
                const auto Input=FVector(-12.,0.,0.)+Cross*Inland;
                const auto V=OceanState::BankSteer(S,Input);
                const auto Exit=V|Inland;
                Lost=std::max(Lost,std::abs(V.X-Input.X));
                Return=std::max(Return,std::max(Exit-std::max(0.,Cross),std::min(0.,Cross)-Exit));
                if(Cross>=0.||Gap>143)Return=std::max(Return,(V-Input).Size());
                ++Samples;
            }
            for(double Line:{-88.,0.,40.,138.})for(int Aim:{0,1,2}){
                if(Gate&&Line!=0.)continue;
                if(Line==138.&&Site==2&&Side<0)continue; // unobstructed caldera cove at x=80..160
                S.Foe=FVector(Gate?-253.:Line,Side*(Gate?35.:108.),0.);
                S.FoeYaw=float(Side*(Aim==0?90:Aim==1?-90:0));
                S.Physics.Animal.Solve(S);
                FBody Trial; Trial.Creature(S);
                FBerth Bank;
                FTouch T;
                int J=0;
                for(;J<=1520;J++)if(Bank.Against(Trial,-Inland*(J*.105),T))break;
                if(J>1520||J==0){printf("FAIL no shore witness r%d k%d plane%d bank%d angle%d x%.1f j%d\n",Site,Kind,Gate,Side,Aim,Line,J);Fail++;continue;}
                if(J>1100)printf("Recess r%d k%d plane%d bank%d angle%d x%.1f j%d y%.2f\n",Site,Kind,Gate,Side,Aim,Line,J,T.Hit.At.Y);
                ++Touch;
                TranslateAnimal(S,-Inland*(J*.105));
                S.FoeV=FVector(18.,0.,0.)-Inland*12.;
                const auto Old=S.Foe;
                FBody Body;Body.Creature(S);
                for(int H=0;H<4&&Bank.Resolve(Body,Tick);H++){}
                if(!Bank.Against(Body,FVector::ZeroVector,T)&&KeelRoom(S.Physics.Animal,.1)>=-.00001)Escaped++;
                Step=std::max(Step,(S.Foe-Old).Size2D());
                Push=std::max(Push,std::abs(S.FoeV|Inland));
                Lost=std::max(Lost,std::abs(S.FoeV.X-18.));
            }
        }
        const bool OK=Samples==5346&&Touch==87&&Escaped==Touch&&Step<.22&&Lost<1.e-6&&Return<1.e-6&&Push<1.e-6;
        printf("%s bearing K%d requests%d skin%d free%d horizontal%.5f drift%.9f reflected%.9f residual%.9f\n",OK?"OK":"FAIL",Kind+1,Samples,Touch,Escaped,Step,Lost,Return,Push);
        Fail+=!OK;
    }
    return Fail?1:0;
}
// Mirror the published fixture origins and the clear alternatives here.
// The original deliberately obstructed layouts stay in the physics trials.
static int OriginalEdges(){
    using namespace ActionTrials;
    using namespace Carapace;
    using namespace Carapace::Pressure;
    int Fail=0;
    for(int Candidate:{0,1})for(int Mode=0;Mode<12;Mode++){
        FSounding S;
        if(Mode==0){
            S.Region=1;
            Setup(S,0,1,120.,0);
            S.Opt.Level=1;
            S.Pilot={-125.,-85.,0.};
            if(Candidate)S.Boat={-168.,22.,0.};
            S.Foe=S.Boat+FVector(0.,102.,0.);
            S.FoeYaw=-90.f;
            S.Attack(ELeviathan::Rush,5.9f);
        }else if(Mode<=3){
            Setup(S,Mode-1,0,186.,2);
            S.Locked=false;S.Pitch=-19.f;S.Heading=Candidate?0.f:90.f;
            S.Pilot=Candidate?FVector(-344.,164.,0.):FVector(-253.,40.,0.);
            S.Foe=Candidate?FVector(-154.,164.,0.):FVector(-253.,204.,0.);
            S.FoeYaw=Candidate?180.f:-90.f;
        }else if(Mode<=5){
            Setup(S,2,2,87.,0);
            double Side=Mode==4?-1.:1.;
            S.Foe={-253.,Side*(Candidate?88.:94.),0.};
            S.Pilot=S.Foe+FVector(77.,0.,0.);
            S.FoeYaw=float(Side*90.);
            S.FoeV=FVector(4.,-Side*7.,0.);
        }else if(Mode<=8){
            S.Region=Mode-6;
            Setup(S,0,0,63.,2);
            S.Foe=Candidate?FVector(-176.,161.,0.):FVector(-253.,190.,0.);
            S.FoeYaw=Candidate?180.f:-90.f;
        }else{
            S.Region=Mode-9;
            Setup(S,S.Region,0,116.,1);
            S.Locked=!Candidate||S.Region!=2;
            S.Pilot=Candidate?FVector(-329.,164.,0.):FVector(-253.,94.,0.);
            S.Heading=Candidate?0.f:90.f;
            S.Foe=Candidate?FVector(-165.,164.,0.):FVector(-253.,210.,0.);
            S.FoeYaw=Candidate?180.f:-90.f;
        }
        const FVector Start=S.Foe;
        S.Physics.Animal.Solve(S);S.Physics.Machine.Solve(S);
        FBerth Quay;Quay.Load(S.Region);
        FBody Other,Driver,Target;
        FTouch At,Deep;
        Other.Creature(S);
        Driver.Driver(S);Target.Ferry(S);
        const bool Over=Intersects(Other,Quay.Skin,FVector::ZeroVector,At);
        const bool Pilot=Intersects(Driver,Quay.Skin,FVector::ZeroVector,Deep);
        const bool Joint=Intersects(Driver,Other,FVector::ZeroVector,Deep);
        const bool Deck=Intersects(Other,Target,FVector::ZeroVector,Deep);
        const double Low=Carapace::KeelRoom(S.Physics.Animal,1.);
        const char* Name=Over?S.Physics.Animal.Bind->Id[At.First].c_str():"none";
        S.Physics.Initialize(S);
        const double Initial=FVector::Dist2D(S.Foe,Start);
        double Max=0.,Slide=0.,First=0.;
        int Still=0,FirstClean=-1,LastWet=-1;
        for(int T=1;T<=120;T++){
            const auto Prior=S.Foe;
            Step(S);
            if(T==1)First=(Prior-S.Foe).Size2D();else Max=std::max(Max,(Prior-S.Foe).Size2D());
            FBody Check;Check.Creature(S);
            const bool Wet=Intersects(Check,Quay.Skin,FVector::ZeroVector,Deep);
            if(Wet){Still++;LastWet=T;}else if(FirstClean<0)FirstClean=T;
            Slide=std::max(Slide,std::abs(S.Foe.Y));
        }
        bool Ok=!Still&&Slide<=215.36&&Max<1.5&&First<1.5;
        if(!Candidate)Ok=Ok&&Over&&Initial>.01;
        if(Candidate)Ok=Ok&&!Over&&!Pilot&&!Joint&&!Deck&&Low>-.00001&&Initial<1.e-8;
        printf("%s initial%d sample%d src %.2f %.2f plane%d link%s keel%.3f pilot%d joint%d deck%d set%.2f first%.3f max%.3f y%.2f firstclear%d lastwet%d count%d\n",
            Ok?"OK":"FAIL",Candidate,Mode,Start.X,Start.Y,Over?At.Second:-1,Name,Low,int(Pilot),int(Joint),int(Deck),Initial,First,Max,Slide,FirstClean,LastWet,Still);
        Fail+=!Ok;
    }
    return Fail?1:0;
}
// Headless replay of all nine BreakerTests layout initializers. Measure
// the uncorrected authored pose as well as the first visible physical step.
// Keep the alternate cross-channel bearing as an independent check.
static int BreakerLayout(){
    using namespace Carapace;
    using namespace Carapace::Pressure;
    int Fail=0;
    for(int Case=0;Case<11;Case++){
        const int I=Case<9?Case/3:1;
        const int View=Case<9?Case%3:2;
        FSounding S;
        S.Formation=0;S.Region=S.FrameId=S.BeastId=I;
        S.Reset(EWatch::Battle);
        S.Clock=3.9f;S.Left=S.Requested=1;
        S.Pilot=FVector::ZeroVector;S.Foe=FVector(161.,0.,0.);
        S.CameraMode=4;
        if(View==0){
            S.Attack(ELeviathan::Recover,12.f);
            S.Locked=false;S.Pitch=-41.f;
        }else if(View==1){
            S.Foe=FVector(145.,0.,0.);
            S.Attack(ELeviathan::Plunge,1.8f);
        }else{
            S.Pilot=FVector(-125.,-85.,0.);
            if(Case==5)S.Boat=FVector(-168.,22.,0.);
            const double Angle=I==0?180.:I==1?Case==10?270.:90.:315.;
            S.Foe=S.Boat+FRotator(0,Angle,0).Vector()*102.;
            S.FoeYaw=FRotator::NormalizeAxis(Angle+180.);
            S.Attack(ELeviathan::Rush,5.9f);
        }
        auto& P=S.Physics;
        const FVector Requested=S.Foe;
        P.Machine.Solve(S);P.Animal.Solve(S);
        FBerth Quay;Quay.Load(S.Region);
        auto Overlaps=[&](int& Moving,int& Ground){
            FBody Body[3];
            Body[0].Driver(S);Body[1].Creature(S);Body[2].Ferry(S);
            FTouch H;
            for(int J=0;J<3;J++){
                if(Intersects(Body[J],Quay.Skin,FVector::ZeroVector,H))Ground|=1<<J;
                for(int K=J+1;K<3;K++)if(Intersects(Body[J],Body[K],FVector::ZeroVector,H))
                    Moving|=1<<(J+K-1);
            }
        };
        int RawPairs=0,RawShore=0,Final=0,Shore=0,Collide=0;
        Overlaps(RawPairs,RawShore);
        const double InitialRoom=KeelRoom(P.Animal,1.);
        P.Initialize(S);
        const double Fit=(S.Foe-Requested).Size();
        const double Initial=S.Shell;
        const int Ticks=View==0?500:View==1?1080:640;
        double Max=0.,Low=1.;
        int First=-1;
        for(int T=0;T<Ticks;T++){
            FOrder O;
            if(View==0){O.Line=T/4>=23&&T/4<53;O.Crouch=I==1;}
            const auto Before=S.Foe;
            ActionTrials::Step(S,O);
            Overlaps(Final,Shore);
            Low=std::min(Low,KeelRoom(P.Animal,1.));
            Max=std::max(Max,(S.Foe-Before).Size2D());
            for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Crash&&Cue.Surface==ContactSurface::Ferry){
                if(First<0)First=T;Collide++;
            }
        }
        const bool GoodOrigin=Case==9?RawShore==2&&Fit>.05:RawShore==0&&Fit<1.e-5;
        const bool Good=GoodOrigin&&!RawPairs&&InitialRoom>=-.001&&!Final&&!Shore&&Low>=-.001&&Max<1.5&&
            (View!=2||(Collide==1&&S.Shell==Initial-35.));
        printf("%s level%d view%d %s loc(%.1f %.1f) raw%d quay%d bed%.3f set%.3f n%d max%.3f pairs%d land%d low%.6f impact%d first%d loss%.0f\n",
            Good?"OK":"FAIL",I,View+7,Case==9?"legacy":Case==10?"port":"stage",Requested.X,Requested.Y,
            RawPairs,RawShore,InitialRoom,Fit,Ticks,Max,Final,Shore,Low,Collide,First,Initial-S.Shell);
        Fail+=!Good;
    }
    return Fail?1:0;
}
static int ShoreRun(int Set,int Env,int Lead,bool Verbose,int Horizon=2160)
{
    using namespace Carapace;
    using namespace Carapace::Pressure;
    FSounding S;S.Formation=Set;S.Region=Env;S.FrameId=(Env+Lead)%3;S.BeastId=Lead;
    S.Reset(EWatch::Battle);
    FTactical Crew;if(Set)Crew.Begin(S);
    const int Count=Set?3:1;
    auto Actor=[&](int N)->FSounding&{return Set?Crew.Contact(S,N):S;};
    for(int J=0;J<Count;J++)Actor(J).WakeMemory.Enabled=true;
    const auto& Port=Harbour(S.Region);
    const FTransform Identity(FQuat::Identity,FVector::ZeroVector);
    FBody Shore;Shore.Add(Port.Gate,Identity,0);
    if(Env)Shore.Add(Port.Shore,Identity,1);
    else for(int Bank:{-1,1})for(int J=-2;J<=2;J++)
        Shore.Add(Port.Shore,FTransform(FRotator(0.,Bank>0?0.:180.,0.),{J*184.,Bank*218.,0.}),1);
    double Low=1.,Peak=0.;
    int Foul=0,Below=0,Ticks=0,Members=0;
    int Last[3]{};
    for(int T=1;T<=Horizon&&S.Playing();T++){
        S.Cues.Reset();
        if(Set&&(T==354||T==1095||T==1850))Crew.Cycle(S);
        FVector Before[3];
        for(int J=0;J<Count;J++)Before[J]=Actor(J).Foe;
        FOrder O=S.Autopilot(true);
        if(!Set&&T>=160&&T<=592){O=FOrder();O.Right=Env==0?.71f:Env==1?-.71f:0.f;O.Anchor=Env==2;}
        if(Set)Crew.Update(S,ActionTrials::Tick,O);
        else S.Update(ActionTrials::Tick,O);
        Ticks++;
        for(int J=0;J<Count;++J){
            auto& A=Actor(J);auto& P=A.Physics;auto& M=P.Animal;
            auto Point=A.Foe;
            auto Step=(Before[J]-Point).Size2D();
            Peak=std::max(Peak,Step);
            Members++;
            const double Room=KeelRoom(M,1.);
            Low=std::min(Low,Room);
            FBody Current; Current.Creature(A);
            FTouch Touch;
            bool Wet=Intersects(Current,Shore,FVector::ZeroVector,Touch);
            bool Bed=Room<-.001;
            Below+=Bed;Foul+=Wet;
            const bool First=(Wet||Bed)&&(!Last[J]||T>Last[J]+1);
            if(First||(Verbose&&T%30==0&&J<=1&&std::abs(Point.Y)>90.)){
                const char* Label=Wet?M.Bind->Id[Touch.First].c_str():"none";
                printf("%s G%dR%dI%d K%d t%d %s keel%.3f op%d phase%.2f hp%.0f tow%d grounded%d yaw%.1f point(%.1f %.1f %.1f) v(%.1f %.1f) target(%.1f %.1f) step%.2f correction%.2f pin%d\n",
                    First?"clash":"course",Set,Env,Lead,J,T,Label,Room,int(A.Move),A.MoveRatio(),A.Boss,int(A.Linked),int(P.InAir),A.FoeYaw,Point.X,Point.Y,P.Depth,A.FoeV.X,A.FoeV.Y,A.Pilot.X,A.Pilot.Y,Step,P.AnimalCorrection.Size(),P.BodyStops);
            }
            if(Wet||Bed)Last[J]=T;
        }
    }
    const bool OK=Ticks>0&&!Foul&&!Below;
    printf("%s bank G%dR%dI%d steps%d links%d edge%d bed%d bottom%.5f step%.3f\n",OK?"OK":"FAIL",Set,Env,Lead,Ticks,Members,Foul,Below,Low,Peak);
    fflush(stdout);
    return !OK;
}
int main(int argc,char** argv){
    if(argc<2||std::string(argv[1]).find("crest")!=0)return SharedDiagnosticsMain(argc,argv);
    for(int J=0;J<3;++J)if(!Carapace::Prepare(J)||!Carapace::PrepareMachine(J)||!Carapace::PrepareHarbour(J))return 2;
    if(std::string(argv[1])=="crestfixture")return OriginalEdges();
    if(std::string(argv[1])=="creststages")return BreakerLayout();
    if(std::string(argv[1])=="crestprojection")return BankProjection();
    if(std::string(argv[1])=="crestland"){
        SurfaceAudit::FRun Run;
        Run.Stress=true;
        FSounding S;S.Opt.Level=2;S.Region=2;S.Clock=2*1.359;
        TrialLab::Set(S,2,0,58,2,ELeviathan::Plunge,1.3f);
        Run.Water.Bind(S,nullptr);
        S.Water.Producer=&Run;S.Water.Advance=SurfaceAudit::FRun::Follow;
        bool Air=false;int Last=-1;
        for(int T=1;T<=2100;++T){
            TrialLab::Beat(S);
            auto& P=S.Physics;
            int Id=int(S.Move);
            if(Last!=Id||Air!=P.InAir||T%30==0||T==1670)
                printf("phase t%d op%d %.3f xyz(%.2f %.2f %.2f) v(%.2f %.2f %.2f) sky%d surfaced%d ready%d pin%d arrest%d shift(%.3f %.3f %.3f) keel%.3f hp%.2f\n",
                    T,Id,S.MoveRatio(),S.Foe.X,S.Foe.Y,P.Depth,S.FoeV.X,S.FoeV.Y,P.VerticalSpeed,int(P.InAir),int(P.Animal.Surfaced),int(S.Playing()),P.BodyStops,P.Arrests,P.AnimalCorrection.X,P.AnimalCorrection.Y,P.AnimalCorrection.Z,Carapace::KeelRoom(P.Animal,8.),S.Boss);
            if(Air&&!P.InAir)return T<=1670?0:1;
            Air=P.InAir;Last=Id;
        }
        return 1;
    }
    if(std::string(argv[1])=="crestquay"){
        int Fail=0;
        for(int F:{1,2})for(int E=0;E<3;E++)for(int N:{1,2}){
            if((F==1&&N==1&&E>0)||(F==2&&N==1)||(F==2&&E==0&&N==2))Fail+=ShoreRun(F,E,N,true);
        }
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestpin"){
        int Fail=0;
        for(int E=0;E<3;E++)Fail+=ShoreRun(2,E,1,true,5040);
        Fail+=ShoreRun(2,2,2,true,5040);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestlong"){
        int Fail=0;
        for(int F=0;F<3;F++)for(int E=0;E<3;E++)for(int N=0;N<3;N++)Fail+=ShoreRun(F,E,N,false,5040);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestarena"){
        int Fail=0;
        for(int F=0;F<3;F++)for(int E=0;E<3;E++)for(int N=0;N<3;N++)Fail+=ShoreRun(F,E,N,false);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestgate"){
        int Fail=0;
        auto Check=[&](bool Pass,const char* What,const FString& Info){printf("%s %s  %s\n",Pass?"PASS":"FAIL",What,*Info);Fail+=!Pass;};
        for(int J=0;J<3;J++){
            ActionTrials::TwinHull(J,Check);ActionTrials::Harbour(J,Check);
            ActionTrials::BlockedBlade(J,Check);ActionTrials::FireLanes(J,Check);
        }
        return Fail?1:0;
    }
    if(std::string(argv[1])=="creststrike"){
        int Fail=0;
        auto Check=[&](bool Pass,const char* What,const FString& Info){printf("%s %s  %s\n",Pass?"PASS":"FAIL",What,*Info);Fail+=!Pass;};
        ActionTrials::ImpactTransfer(Check);
        ActionTrials::HammerReach(Check);
        ActionTrials::OtherHammerTarget(Check);
        ActionTrials::BlockedBlade(1,Check);
        for(int J=0;J<3;J++)ActionTrials::CuttingPaths(1,J,Check);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestferry")return FerryPass(1,7,true);
    if(std::string(argv[1])=="crestcaldera"){
        int Fail=0;
        for(int J:{0,8,9,10})Fail+=FerryPass(2,J,true);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestdock"){
        int Fail=FerryPass(0,6,true,true);
        for(int J:{5,6,9})Fail+=FerryPass(1,J,true,true);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestfield"){
        int Fail=0;
        for(int R=0;R<3;R++)for(int J=0;J<12;J++)Fail+=FerryPass(R,J,false,true);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestall"){
        int Fail=0;
        for(int R=0;R<3;R++)for(int J=0;J<12;J++)Fail+=FerryPass(R,J,false);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestbreak"){
        int Fail=FleetWater(8,true);
        Fail+=FleetWater(11,true);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestcross")return FleetWater(5);
    if(std::string(argv[1])=="crestwest"){
        int Fail=0;
        for(int Site=6;Site<12;++Site)Fail+=FleetWater(Site);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestfleet"){
        int Fail=0;
        for(int Site=0;Site<6;++Site)Fail+=FleetWater(Site);
        return Fail?1:0;
    }
    if(std::string(argv[1])=="crestships"){
        int Fail=0;
        auto Check=[&](bool Pass,const char* What,const FString& Info){printf("%s %s  %s\n",Pass?"PASS":"FAIL",What,*Info);Fail+=!Pass;};
        for(int J=0;J<3;++J){
            ActionTrials::DiveRightOfWay(J,Check);
            ActionTrials::CrestTest(J,Check);ActionTrials::FallingTrough(J,Check);
            for(int Site=0;Site<3;++Site)Fail+=ConvoyLane(J,Site);
        }
        return Fail?1:0;
    }
    for(int J=0;J<3;++J)WaterlineWitness(J,58.,2.48*J);
    return 0;
}
