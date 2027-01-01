// Included after the physical triangle reader in Carapace.cpp. One route
// per player viewport. No actor, aim constraint or ocean state is modified.
struct FTideCameraRoute
{
    using FSkin=Carapace::FShell;
    static constexpr int32 Slots=FAbyssBind::Capacity;
    static constexpr int32 Limit=6*Slots+1;
    struct FRecord {
        FTransform Previous;
        const FSkin* Shape=nullptr;
        uint32 Seen=0;
    };
    struct FBarrier {
        const FSkin* Shape;
        FTransform Was,Now;
    };
    FRecord Trace[Limit];
    FBarrier Close[Limit];
    int32 Count=0,Mode=-1,Region=-1,Frame=-1;
    uint32 Sequence=0;
    float Elapsed=0.f;
    FSeaProjection Last;
    FVector Origin,Goal;
    FVector Bias;
    double Weight=0.,Span=0.,Seconds=0.,Floor=0.,AtRise=0.,Slew=0.;
    bool Fresh=false;

    // The cockpit belongs behind the physical faceplate. The local head
    // mesh is masked only for the seated operator in TideMotion.
    static FVector BridgeOffset(int32 Id){
        if(Id==0)return {1.25,0.,4.9};
        if(Id==1)return {.15,0.,6.71};
        return {1.91,0.,4.3};
    }

    void Record(int32 Key,const FSkin& Shape,const FTransform& Now)
    {
        if(!Shape.Tree.Num())return;
        auto& R=Trace[Key];
        const FTransform Was=!Fresh&&R.Seen+1==Sequence&&R.Shape==&Shape?R.Previous:Now;
        R.Seen=Sequence;R.Previous=Now;R.Shape=&Shape;
        // Distance to the oriented bounds is used to steer. Only a sweep
        // against actual triangles can force a rigid contact correction.
        const FVector Here=Now.InverseTransformPosition(Goal);
        const auto& Bounds=Shape.Tree[0];
        const auto Lo=FVector(Bounds.Lo),Hi=FVector(Bounds.Hi);
        const FVector Nearest=Here.ComponentMax(Lo).ComponentMin(Hi);
        const double Dist2=(Here-Nearest).SizeSquared();
        if(Mode!=4&&Dist2<70.*70.){
            // Start a boom lift before the lens can enter an assembly (a
            // fan cowl and its rotor may close from opposite directions).
            const FVector Up=Now.InverseTransformVectorNoScale(FVector::UpVector);
            const FVector Crown(Up.X>0.?Hi.X:Lo.X,Up.Y>0.?Hi.Y:Lo.Y,Up.Z>0.?Hi.Z:Lo.Z);
            const double Top=Now.GetLocation().Z+(Crown|Up);
            const double Gap=FVector::Dist2D(Goal,Now.TransformPosition(Nearest));
            const double Lift=FMath::SmoothStep(0.,1.,(57.-Gap)/44.);
            Floor=FMath::Max(Floor,AtRise+(Top+9.-AtRise)*Lift);
        }
        if(Dist2>Span*Span)return;
        Close[Count++]={&Shape,Was,Now};
        if(Fresh||Mode!=4||Dist2>22.*22.)return;
        const FVector Old=Was.InverseTransformPosition(Origin);
        const FVector Predicted=Here+((Here-Old)*(.076/Seconds)).GetClampedToMaxSize(9.);
        FVector Away=Predicted-Predicted.ComponentMax(Lo).ComponentMin(Hi);
        if(Away.IsNearlyZero(.0001)){
            const FVector Edge=Old-Old.ComponentMax(Lo).ComponentMin(Hi);
            Away=Edge.GetSafeNormal(1.e-8,(Old-(Lo+Hi)*.5).GetSafeNormal(1.e-8,FVector::UpVector))*.001;
        }
        const double Dist=Away.Size();
        const double Priority=1.-FMath::SmoothStep(0.,13.,Dist);
        if(Priority<=Weight)return;
        auto Normal=Now.TransformVectorNoScale(Away/Dist);
        if(Normal.Z<-.25)Normal=Normal.GetSafeNormal2D(1.e-8,FVector::UpVector);
        const FVector SurfaceMotion=Now.TransformPosition(Nearest)-Was.TransformPosition(Nearest);
        const double Approach=FMath::Clamp((SurfaceMotion-(Goal-Origin))|Normal,0.,Seconds*123.);
        Bias=Normal*(Priority*(Seconds*71.+Approach));
        Weight=Priority;
    }
    void FrameBody(const FSounding& Play)
    {
        using namespace Carapace;
        if(!Armour[Play.FrameId])return;
        const auto& Data=*Armour[Play.FrameId];
        // The last accepted contact pose is in world metres. Visit the
        // committed joints once. On a fresh reset there may be no pose yet.
        const auto& Hull=Play.Physics;
        if(Hull.VisiblePrevious){
            for(int32 I=0;I<Data.Bones.Num;++I)
                if(Hull.VisiblePrevious&(uint64(1)<<I))Record(Play.FrameId*Slots+I,Data.Link[I],Hull.LastDisplay[I]);
            return;
        }
        Pressure::FGraph Pose(Data.Bones);
        PoseHands::Rig(Pose,Play);
        PoseHands::Drive(Pose,Play,Play.Engine);
        static const FName Dart(TEXT("Bolt"));
        for(int32 I=0;I<Data.Bones.Num;++I){
            if(!Pose.Parts[I].Visible||(Play.Physics.Line.Live&&Data.Bones.Id[I]==Dart))continue;
            Record(Play.FrameId*Slots+I,Data.Link[I],Pose.World(I));
        }
    }
    void Animal(const FSounding& Play)
    {
        const auto& Body=Play.Physics.Animal;
        if(!Body.Bind||Body.Num<=0)return;
        const auto& Mesh=*Carapace::Hulls(Body.Variant);
        for(int32 I=0;I<Body.Num;++I)
            Record((3+Body.Variant)*Slots+I,Mesh.Link[I],Body.Link[I]);
    }
    void AllowShoulder(const FSounding& Play,const FVector& Centre,double Crown,double Width)
    {
        // A broad shoulder or raised fin can cover the operator while the
        // boom itself is still outside the obstacle's footprint.
        const auto Along=(Play.Pilot-Goal).GetSafeNormal2D();
        const double Range=FVector::Dist2D(Goal,Play.Pilot);
        if(Range<35.)return;
        const double Offset=(Centre-Goal)|Along;
        const double AlongRay=Offset/Range;
        if(AlongRay<-.2||AlongRay>.96)return;
        const double Side=FVector::Dist2D(Goal+Along*Offset,Centre);
        const double Weighting=(1.-FMath::SmoothStep(Width,Width+35.,Side))*
            FMath::SmoothStep(-.2,.1,AlongRay)*(1.-FMath::SmoothStep(.76,.96,AlongRay));
        if(Weighting<=0.)return;
        const double Top=(Crown-37.*AlongRay)/FMath::Max(.15,1.-AlongRay);
        Floor=FMath::Max(Floor,AtRise+Weighting*(FMath::Min(90.,Top)-AtRise));
    }
    void AllowFin(const FSounding& Play,const FSwimmer& Other)
    {
        if(!Other.Bind)return;
        for(int32 I=0;I<Other.Num;++I){
            const auto& R=Other.Link[I];
            const auto& Half=Other.Bind->HalfSize[I];
            const double Width=FMath::Max(Half.X,Half.Y);
            if(Width<6.)continue;
            const auto Up=R.InverseTransformVectorNoScale(FVector::UpVector);
            const auto Centre=Other.Centre(I);
            const double Top=Centre.Z+FMath::Abs(Up.X)*Half.X+FMath::Abs(Up.Y)*Half.Y+FMath::Abs(Up.Z)*Half.Z;
            if(Top>43.)AllowShoulder(Play,Centre,Top+8.,FMath::Min(24.,Width));
        }
    }
    void Scene(const FSounding& Play,const FTactical* Fleet)
    {
        ++Sequence;
        Floor=AtRise;
        Weight=0.;Bias=FVector::ZeroVector;Count=0;
        Span=Fresh?200.:FMath::Max(27.,(Origin-Goal).Size()+23.);
        FrameBody(Play);
        Animal(Play);
        if(Fleet&&Fleet->Engaged){
            for(const auto& Other:Fleet->Tracks){
                Animal(Other);
                if(Mode!=4)AllowFin(Play,Other.Physics.Animal);
            }
            for(int32 I=0;I<Fleet->Friends;++I){
                FrameBody(Fleet->Escorts[I]);
                const auto& Ally=Fleet->Escorts[I];
                const double Crown=Ally.Physics.Machine.Head.GetLocation().Z+(Ally.FrameId==1?23.:14.);
                if(Mode!=4)AllowShoulder(Play,Ally.Pilot,Crown,28.);
            }
        }
        if(Play.Shell>0){
            const auto& P=Play.Physics;
            const FTransform Hull(FRotator(P.Pitch,P.HullYaw,P.Roll),{Play.Boat.X,Play.Boat.Y,P.Heave});
            Record(Limit-1,Carapace::Harbour(Play.Region).Ferry,Hull);
        }
    }
    // Local moving-surface sweep. Resolve against the end pose, so the lens
    // rides the surface instead of stepping into a vessel crossing behind it.
    bool Slide(const FSkin& Shape,const FTransform& Was,const FTransform& Now,FVector& To,int32 Pass) const
    {
        // The last pass retains 32 cm for the 6 cm near pyramid.
        const double Radius=Pass==0?1.05:Pass==1?.84:Pass==2?.57:.32;
        FBlow Hit;
        Carapace::SweepRigid(Shape,Was,Now,0,Origin,To,Radius,Hit);
        if(Hit.When>1.)return false;
        const auto A=Was.InverseTransformPosition(Origin);
        const auto B=Now.InverseTransformPosition(To);
        if(Pass==3||Fresh){
            // Shorten to the last clear point when caught in a corner.
            To=Now.TransformPosition(FMath::Lerp(A,B,FMath::Max(0.,Hit.When-.0006)));
            return true;
        }
        const auto Normal=(FMath::Lerp(A,B,Hit.When)-Hit.Local).GetSafeNormal(1.e-10,(A-B).GetSafeNormal());
        const double Push=Radius+.062-((B-Hit.Local)|Normal);
        if(Push<=0.)return false;
        To+=Now.TransformVectorNoScale(Normal*Push);
        return true;
    }
    FVector Shelter(const FSounding& Play,FVector To) const
    {
        if(Play.Shell<=0)return To;
        const FVector Along=FRotator(0.,Play.Physics.HullYaw,0.).Vector();
        // Shorten the boom before it would pass behind the broadside.
        // Stay on the water and keep the operator in view.
        const FVector Axis=(To-Play.Pilot).GetSafeNormal2D();
        const FVector GapToVessel=Play.Boat-Play.Pilot;
        const double Ahead=GapToVessel|Axis;
        const double Side=(GapToVessel-Axis*Ahead).Size2D();
        const double Distance=FVector::Dist2D(To,Play.Pilot);
        const double Ratio=(1.-FMath::SmoothStep(37.,96.,Side))*FMath::SmoothStep(58.,91.,Ahead);
        const double Stop=FMath::Lerp(177.,FMath::Max(72.,Ahead-45.),Ratio);
        if(Distance>Stop&&Ratio>0.){
            const double Pull=Distance-Stop;
            To-=Axis*(Fresh?Pull:FMath::Min(Pull,Seconds*174.));
        }
        const FVector Foot=Play.Boat+Along*FMath::Clamp((To-Play.Boat)|Along,-23.,23.);
        const FVector Lateral=(To-Foot).GetSafeNormal2D(1.e-7,FVector::UpVector);
        const double Gap=FVector::Dist2D(To,Foot);
        return To+Lateral*FMath::Max(0.,21.-Gap);
    }
    FVector Guide(const FSounding& Play) const
    {
        const bool Water=Mode==4;
        const double Travel=FMath::Max(Seconds*(Mode==Finale?218.:188.),.1);
        auto To=Fresh?Goal:Origin+(Goal+Bias-Origin).GetClampedToMaxSize(Travel);
        if(!Water){
            To.Z=Fresh?Floor:Origin.Z+FMath::Clamp(Floor-Origin.Z,-47.*Seconds,118.*Seconds);
            if(!Fresh){
                const auto Reach=To-Origin;
                const double Lateral=FMath::Sqrt(FMath::Max(0.,Travel*Travel-Reach.Z*Reach.Z));
                To=Origin+Reach.GetSafeNormal2D()*FMath::Min(Lateral,Reach.Size2D())+FVector(0.,0.,Reach.Z);
            }
        }
        const auto& Port=Carapace::Harbour(Play.Region);
        const FTransform Fixed(FQuat::Identity,FVector::ZeroVector);
        for(int32 Pass=0;Pass<4;++Pass){
            const auto Input=To;
            To.Y=FMath::Clamp(To.Y,-207.,207.);
            if(Water)To.Z=FMath::Max(To.Z,OceanState::Height(Play,To,true)+2.13);
            if(Port.Bound&&FMath::Abs(To.X+253.)<57.&&FMath::Abs(To.Y)>105.)
                Slide(Port.Gate,Fixed,Fixed,To,Pass);
            if(Port.Bound&&FMath::Abs(To.Y)>135.&&Play.Region)Slide(Port.Shore,Fixed,Fixed,To,Pass);
            for(int32 I=0;I<Count;++I)Slide(*Close[I].Shape,Close[I].Was,Close[I].Now,To,Pass);
            if((Input-To).SizeSquared()<.00001){
                // A tangential release from a valve lip can conceal a
                // second face behind it. Always finish the closing move
                // with the tighter sweep along the accepted chord.
                if(Mode!=Finale||Pass>=2)break;
                Pass=2;
            }
        }
        return To;
    }

    // Probe the shot between the camera and the operator as well as the
    // camera position itself. An unobstructed point on the far side of a
    // shell still leaves the operator hidden. All dimensions are metres.
    double ClearArc(const FSounding& Play,const FTactical* Fleet,FVector From,double Radius,double Wanted) const
    {
        struct FObstacle {FVector Delta;double Width,Height;};
        FObstacle Obstacles[3*Slots+14];
        int32 N=0;
        auto Include=[&](FVector Centre,double Extent,double Height){
            const auto Relative=Centre-Play.Pilot;
            if(Relative.SizeSquared2D()>FMath::Square(Radius+Extent+18.))return;
            if(Centre.Z+Height<0.||Centre.Z-Height>41.)return;
            Obstacles[N++]={Relative,Extent,Height};
        };
        auto Creature=[&](const FSounding& Other){
            const auto& Beast=Other.Physics.Animal;
            if(!Beast.Bind||Other.Boss<=0)return;
            for(int32 I=0;I<Beast.Num;++I){
                const auto& Half=Beast.Bind->HalfSize[I];
                const double Width=FMath::Max(Half.X,Half.Y);
                if(Width<5.)continue;
                Include(Beast.Centre(I)+Other.FoeV*.18,
                    FMath::Clamp(Width*.77+2.,5.,33.),FMath::Max(Half.Z,Width*.53));
            }
        };
        Creature(Play);
        if(Fleet&&Fleet->Engaged){
            for(const auto& Other:Fleet->Tracks)Creature(Other);
            for(int32 I=0;I<Fleet->Friends;++I){
                const auto& Ally=Fleet->Escorts[I];
                Include(Ally.Pilot+Ally.PilotV*.2+FVector(0.,0.,26.),19.,30.);
            }
        }
        if(Play.Shell>0){
            const auto Along=FRotator(0.,Play.Physics.HullYaw,0.).Vector();
            for(int32 I=-1;I<=1;++I)
                Include(Play.Boat+Along*(I*20.)+FVector(0.,0.,9.),16.,15.);
        }
        if(!N||Radius<24.)return Wanted;
        auto Cost=[&](double Angle){
            const auto Direction=From.RotateAngleAxis(Angle,FVector::UpVector);
            const auto Perp=FVector::UpVector^Direction;
            double Worst=0.,Sum=0.;
            for(int32 I=0;I<N;++I){
                const auto& Ob=Obstacles[I];
                const double T=Ob.Delta|Direction;
                if(T<12.||T>Radius+Ob.Width)continue;
                const double H=31.-28.*FMath::Min(1.,T/Radius);
                if(FMath::Abs(H-Ob.Delta.Z)>Ob.Height+6.)continue;
                const double Gap=FMath::Abs(Ob.Delta|Perp);
                const double Soft=Ob.Width+16.;
                if(Gap>=Soft)continue;
                const double Side=1.-Gap/Soft;
                const double Threat=Side*FMath::Clamp((Radius+Ob.Width-T)/Ob.Width,0.,1.);
                Worst=FMath::Max(Worst,Threat);
                Sum+=Threat;
            }
            const auto End=Play.Pilot+Direction*Radius;
            const double Rim=FMath::SmoothStep(185.,227.,FMath::Abs(End.Y));
            const double Post=(1.-FMath::SmoothStep(25.,62.,FMath::Abs(End.X+253.)))*
                FMath::SmoothStep(109.,148.,FMath::Abs(End.Y));
            return 3.2*Worst+.36*Sum+Rim+Post;
        };
        double Best=Cost(Wanted);
        if(Best<.15)return Wanted;
        double GoalAngle=Wanted;
        const double Hold=Cost(0.)+.05;
        if(Hold<Best){Best=Hold;GoalAngle=0.;}
        for(int32 I=1;I<=9;++I)for(int32 Sign:{-1,1}){
            const double Offset=Sign*8.*I;
            const double TurnPenalty=FMath::Abs(Offset)*.019+(Offset*Wanted<0.?.07:0.)+(Offset*Slew<0.?.055:0.);
            if(TurnPenalty>=Best)continue;
            const double Value=Cost(Offset)+TurnPenalty;
            if(Value<Best-.06){Best=Value;GoalAngle=Offset;}
        }
        if(GoalAngle==Wanted)return Wanted;
        return Seconds*FMath::Clamp(GoalAngle*2.9,-55.,55.);
    }

    // Pitch of the spring-mounted periscope. Its centre never leaves the
    // original mounting in the head. The actual breastplate can be much
    // steeper than the stabilised neck on a fall, especially on M02.
    double ScopePitch=0.,ScopeRate=0.,ScopeGoal=0.;
    bool ScopeFree=true;
    void Sight(const FSounding& Play,FSeaProjection& View,float Step,bool Cut)
    {
        if(!Cut&&Step<=0.f){View.Angles.Pitch=ScopePitch;return;}
        const auto& Deck=Play.Physics.Machine.Chest;
        const auto Normal=Deck.TransformVectorNoScale(FVector::UpVector);
        const auto Bow=FRotator(0.,Play.Heading,0.).Vector();
        const double Grade=FMath::Atan2(-(Normal|Bow),FMath::Max(.08,Normal.Z))*180./PI;
        // Angular room above each machine's own forward coaming, measured
        // from the occupied seat. It narrows when M02 folds its neck down.
        const double Room=Play.FrameId==0?38.:Play.FrameId==1?
            14.-4.5*FMath::SmoothStep(12.,55.,Grade):48.;
        double Edge=Grade-Room;
        if(Play.FrameId==0){
            // Reserve the top of the visor as the leg controls fold.
            // A pinned chest can resume moving faster than the head servo.
            // The live chest slope still caps the preview when held down.
            const double Fold=FMath::SmoothStep(0.,.90,double(Play.Physics.Motion.Down));
            const double Ahead=FMath::Min(Grade-5.,-36.+74.*Fold);
            Edge=FMath::Max(Edge,FMath::Min(Grade-Room+34.*Fold,Ahead));
        }
        const double Request=View.Angles.Pitch;
        const double Shoulder=FMath::Max(0.,7.-FMath::Abs(Edge-Request));
        const double Target=FMath::Min(74.,FMath::Max(Edge,Request)+Shoulder*Shoulder/28.);
        const bool Free=Target<=Request+.001;
        if(Cut||(ScopeFree&&Free)){
            ScopePitch=Target;ScopeRate=0.;
        }else{
            // A little lead on the loaded axis prevents the sill overtaking
            // the gaze. Brake on recovery rather than snapping down at lock.
            const double Dt=FMath::Clamp(double(Step),.00001,.05);
            const double Predict=FMath::Clamp(.09*(Target-ScopeGoal)/Dt,-8.,15.);
            const double Error=Target+Predict-ScopePitch;
            constexpr double Acceleration=1130.;
            const double Stopping=FMath::Sqrt(2.*Acceleration*FMath::Abs(Error));
            const double Speed=FMath::Clamp(Error*16.,-FMath::Min(133.,Stopping),FMath::Min(152.,Stopping));
            ScopeRate+=FMath::Clamp(Speed-ScopeRate,-Acceleration*Dt,Acceleration*Dt);
            ScopePitch=FMath::Clamp(ScopePitch+ScopeRate*Dt,-55.,78.);
        }
        ScopeGoal=Target;
        ScopeFree=Free&&FMath::Abs(ScopePitch-Request)<.24&&FMath::Abs(ScopeRate)<18.;
        View.Angles.Pitch=ScopePitch;
    }

    static constexpr int32 Finale=5;
    void Track(const FSounding& Play,const FTactical* Fleet,FSeaProjection& View,float Dt,int32 Next)
    {
        Fresh=Mode!=Next||Frame!=Play.FrameId||Region!=Play.Region||Play.Elapsed<Elapsed-.0001;
        Frame=Play.FrameId;Mode=Next;Region=Play.Region;Elapsed=Play.Elapsed;
        if(!Fresh&&Dt<=0.f){View=Last;return;}
        Seconds=FMath::Clamp(double(Dt),1.e-5,1./24.);
        const bool Water=Mode==4;
        const auto Aim=View.At;
        Goal=Aim;
        Origin=Fresh?FVector(Goal.X,Goal.Y,196.):Last.At;
        if(Fresh)Slew=0.;
        if(!Fresh){
            // Orbit the operator along an arc. A change of target also
            // respects the angular and translation budgets.
            const auto Was=Origin-Play.Pilot;
            const auto Desired=Goal-Play.Pilot;
            const double LimitYaw=(Water?55.:117.)*Seconds;
            const double Yaw=FMath::Clamp(FMath::FindDeltaAngleDegrees(Was.Rotation().Yaw,
                Desired.Rotation().Yaw),-LimitYaw,LimitYaw);
            const double Radius=Was.Size2D()+FMath::Clamp(Desired.Size2D()-Was.Size2D(),-121.*Seconds,121.*Seconds);
            const auto Direction=Was.GetSafeNormal2D(1.e-8,-Play.Forward());
            const double Take=Water?ClearArc(Play,Fleet,Direction,Radius,Yaw):Yaw;
            if(Water)Slew+=FMath::Clamp(Take/Seconds-Slew,-229.*Seconds,229.*Seconds);
            const auto Radial=Direction.RotateAngleAxis(Water?Slew*Seconds:Yaw,FVector::UpVector);
            Goal=Play.Pilot+Radial*Radius;
            Goal.Z=Origin.Z+FMath::Clamp(Aim.Z-Origin.Z,-86.*Seconds,86.*Seconds);
        }
        // Steer around the abutment on approach to the flood gate.
        if(Water){
            const double Bound=FMath::Lerp(135.,206.,FMath::SmoothStep(30.,93.,FMath::Abs(Goal.X+253.)));
            Goal.Y=FMath::Clamp(Goal.Y,-Bound,Bound);
            Goal=Shelter(Play,Goal);
        }
        AtRise=Aim.Z;
        Scene(Play,Fleet);
        if(Next==Finale){
            // The lip of the service lock is 12.34 m above datum. Lift
            // smoothly into clearance before grazing the diverging rails,
            // then rejoin the authored orbit once past the abutment.
            const double Gate=1.-FMath::SmoothStep(33.,70.,FMath::Abs(Goal.X+253.));
            const double Apron=FMath::SmoothStep(112.,149.,FMath::Abs(Goal.Y));
            Floor=FMath::Max(Aim.Z,15.5*Gate*Apron);
        }
        View.At=Guide(Play);
        if((View.At-Aim).SizeSquared()>.00001){
            // Preserve the subject offset while the boom is displaced.
            // The closing shot's pitch already tracks its moving focus.
            // Preserve the authored yaw bias when lifted clear of shore.
            FVector Mark=Play.Pilot+FVector(0.,0.,Water?30.:35.);
            if(Next==Finale)Mark.Z=Aim.Z+FVector::Dist2D(Aim,Play.Pilot)*FMath::Tan(FMath::DegreesToRadians(View.Angles.Pitch));
            const auto Delta=(Mark-View.At).Rotation();
            const auto Nominal=(Mark-Aim).Rotation();
            View.Angles.Yaw+=FMath::FindDeltaAngleDegrees(Nominal.Yaw,Delta.Yaw);
            View.Angles.Pitch+=Delta.Pitch-Nominal.Pitch;
        }
        if(Water){
            const double Mid=(Play.Pilot-View.At).Rotation().Yaw;
            const double Shoulder=View.FOV*.38;
            const double ToOther=FMath::FindDeltaAngleDegrees(Mid,View.Angles.Yaw);
            View.Angles.Yaw=Mid+FMath::Clamp(ToOther,-Shoulder,Shoulder);
        }
        if(!Fresh){
            const FQuat Was=Last.Angles.Quaternion();
            const FQuat Wanted=View.Angles.Quaternion();
            const double Turn=Was.AngularDistance(Wanted);
            const double Budget=FMath::DegreesToRadians(Water?109.:162.)*Seconds;
            if(Turn>Budget)View.Angles=FQuat::Slerp(Was,Wanted,Budget/Turn).GetNormalized().Rotator();
        }
        Last=View;
    }
};

FVector FTideStage::BridgeOffset(int32 Id)
{
    return FTideCameraRoute::BridgeOffset(Id);
}

bool FTideStage::SafetyView(const FSounding& Play,FSeaProjection& View,float Step)
{
    // Scripted shots supply their own transform. Do not carry a previous
    // player boom across a cinematic, scene reset, map, or cockpit cut.
    // Options opened over a paused fight have Delta == 0. Keep the
    // last resolved eye, including the bridge tilt and escort launch.
    const bool Held=Play.Page==EWatch::Paused||(Play.Page==EWatch::Options&&Play.Back==EWatch::Paused);
    const bool Result=Play.Page==EWatch::Victory||Play.Page==EWatch::Loss;
    if(Survey||SeaView||(Play.Page!=EWatch::Battle&&!Held&&!Result)){
        if(CameraRoute)CameraRoute->Mode=-1;
        return false;
    }
    if(!CameraRoute)CameraRoute=MakeShared<FTideCameraRoute>();
    auto& Route=*CameraRoute;
    // Keep the active view through the initial impact. The authored
    // closing move begins with a cut, then uses the same moving hulls.
    const bool Closing=Result&&Play.PageTime>1.12f;
    const int32 Next=Closing?FTideCameraRoute::Finale:Play.CameraMode;
    if(Next==1||Next==3){
        const bool Changed=Route.Mode!=Next||Route.Frame!=Play.FrameId||
            Route.Region!=Play.Region||Play.Elapsed<Route.Elapsed-.0001;
        if(Next==1)Route.Sight(Play,View,Step,Changed);
        Route.Mode=Next;Route.Frame=Play.FrameId;Route.Region=Play.Region;Route.Elapsed=Play.Elapsed;
        return Changed;
    }
    Route.Track(Play,Fleet,View,Step,Next);
    if(Next==4){
        if(!Route.Fresh&&FVector::Dist2D(Route.Origin,View.At)>9.)
            UE_LOG(LogTemp,Display,TEXT("TIDE launch clearance t=%.3f step=%.4f travel=%.2f"),
                Play.Elapsed,Step,FVector::Dist2D(Route.Origin,View.At));
        LaunchEye=View.At;
    }
    return Route.Fresh;
}
