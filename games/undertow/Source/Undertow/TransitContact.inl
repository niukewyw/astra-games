// Rigid-part travel between 120 Hz poses, after endpoint response.
    int32 GripOwner(const Pressure::FBody* Bodies,int32 Count,int32 Pilot);
    namespace Transit
    {
        using namespace Pressure;
        #include "SurfaceArc.inl"
        static bool WasVisible(const FBody& Body,int32 Id)
        {
            if(Body.Form==EForm::Animal)return Body.Before&&Body.Before->Bind==Body.State->Physics.Animal.Bind;
            return Body.Form==EForm::Boat||(Body.State->Physics.VisiblePrevious&(uint64(1)<<Id))!=0;
        }
        static FTransform Before(const FBody& Body,int32 Id)
        {
            if(Body.Form==EForm::Boat)return Body.State->Physics.PreviousHull;
            if(Body.Form==EForm::Animal)return Body.Before->Link[Id];
            return Body.State->Physics.LastDisplay[Id];
        }
        struct FArc
        {
            Passage::FStroke Segment[FAbyssBind::Capacity];
            int32 Count=0;
            FBounds Bound;
            void Trace(const FBody& End)
            {
                Count=0;
                for(int32 K=0;K<End.Count;++K){
                    const auto& Part=End.Member[K];
                    if(!WasVisible(End,Part.Id))continue;
                    auto& St=Segment[Count];
                    St.Init(Part.Surface,Part.Id,Before(End,Part.Id),OffsetPose(Part.Pose,End.Shift));
                    if(Count==0)Bound=St.Bound;
                    else{
                        Bound.Low=Bound.Low.ComponentMin(St.Bound.Low);
                        Bound.High=Bound.High.ComponentMax(St.Bound.High);
                    }
                    ++Count;
                }
            }
            bool Crosses(const FArc& To,FVector Extra,FTouch& Touch,Passage::FStops* Stops=nullptr) const
            {
                if(!Count||!To.Count)return false;
                const FBounds Sweep{Bound.Low.ComponentMin(Bound.Low+Extra),Bound.High.ComponentMax(Bound.High+Extra)};
                if(!Sweep.Overlaps(To.Bound,FVector::ZeroVector))return false;
                for(int32 I=0;I<Count;++I){
                    const auto& L=Segment[I];
                    const auto Box=L.EnvelopeShift(Extra);
                    if(!Box.Overlaps(To.Bound,FVector::ZeroVector))continue;
                    for(int32 J=0;J<To.Count;++J){
                        const auto& R=To.Segment[J];
                        if(!Box.Overlaps(R.Bound,FVector::ZeroVector))continue;
                        if(!Passage::Visit(L,R,Extra,Touch.Hit,Stops))continue;
                        Touch.First=L.Id;Touch.Second=R.Id;
                        Touch.Row=I;Touch.Col=J;
                        return true;
                    }
                }
                return false;
            }
        };
        static bool Near(const FBody& A,const FBody& B)
        {
            return A.State->Physics.Seated&&B.State->Physics.Seated&&A.Count&&B.Count;
        }
        // A final IK or buoyancy adjustment must stay clear over its path.
        static bool Room(const FBody& A,const FBody& B,FTouch* Witness=nullptr)
        {
            if(!Near(A,B))return true;
            FArc L,R;L.Trace(A);R.Trace(B);
            FTouch Test;
            return !L.Crosses(R,FVector::ZeroVector,Witness?*Witness:Test);
        }
        // Repeated retries on a narrow notch can hold an entire character
        // still. Unload along the local contact, retaining the tangent of
        // its requested velocity where the surrounding bodies allow it.
        static void Unload(FBody* Actors,int32 Count,int32 I,int32 J,float Dt,const FTouch& Touch,FBerth& Bank)
        {
            auto& A=Actors[I];
            auto& B=Actors[J];
            const double Speed=A.Form==EForm::Boat?4.:A.Form==EForm::Animal?14.:A.State->Fastened?1.6:8.;
            const FVector Out=(A.Centre()-B.Centre()).GetSafeNormal2D(1.e-8,FVector::RightVector);
            const FVector V=A.Velocity();
            const FVector Glide=(V-Out*(V|Out)).GetClampedToMaxSize2D(Speed);
            auto N=Touch.Hit.Normal.GetSafeNormal2D(1.e-8,Out);
            if((N|Out)<0.)N=-N;
            auto Try=[&](FVector Axis){
                const auto Step=Axis*(Speed*Dt);
                if(!Bank.Allows(A,Step))return false;
                const auto Prev=A.Shift;
                A.Shift+=Step;
                FTouch Other;
                bool Fits=true;
                for(int32 H=0;H<Count&&Fits;++H)if(H!=I){
                    const auto& C=Actors[H];
                    Fits=!Intersects(A,C,FVector::ZeroVector,Other)&&Room(A,C);
                }
                A.Shift=Prev;
                if(Fits)A.Move(Step,FVector::ZeroVector,Touch.Hit.At);
                return Fits;
            };
            // An upper rail can hook a submerged jaw. A succession of valid
            // short sideways steps then presses the crest back into the rail.
            // Let the swimmer rise around the obstruction before trying the
            // ordinary level exits. Try checks the full arc to every neighbour.
            const bool OnFinger=A.Form==EForm::Animal&&A.State->BeastId==1&&
                B.Form==EForm::Pilot&&(B.State->FrameId==1||
                    (B.State->FrameId==0&&A.State->Physics.InAir));
            // Two hooked forelimbs can suspend the falling body on the
            // other animal. Keep their material contact as a support,
            // with the same swept exit as a pilot's loaded tool.
            const bool OnHook=A.Form==EForm::Animal&&B.Form==EForm::Animal&&
                A.State->Physics.InAir&&A.State->Physics.Animal.Bind&&B.State->Physics.Animal.Bind&&
                A.State->Physics.Animal.Bind->Role[I<J?Touch.First:Touch.Second]==EAbyssPart::Hook&&
                B.State->Physics.Animal.Bind->Role[I<J?Touch.Second:Touch.First]==EAbyssPart::Hook;
            if(A.Form==EForm::Animal&&A.Before&&
               (OnHook||OnFinger||(A.State->BeastId==0&&
               (B.Form==EForm::Boat||(B.Form==EForm::Pilot&&B.State->FrameId==2))))){
                auto& Actor=*A.State;
                auto& D=Actor.Physics;
                // Unload may be called in reverse order. Keep the part ids
                // paired with the original contact, including in a crowd.
                const auto Role=D.Animal.Bind->Role[I<J?Touch.First:Touch.Second];
                const bool Ship=B.Form==EForm::Boat;
                static const FName Breech("Breech");
                const auto& Driver=B.State->Physics;
                // The controller has already proposed a downward ballistic
                // stroke. If the tool catches the crest, keep that much
                // descent on the retreat without advancing the jammed jaw.
                if(!Ship&&A.Requested&&Dt>0.f&&D.InAir&&D.Depth>0.f&&
                   D.PassageLoad[1]>.014f&&Actor.Boss>0.f&&
                   (OnHook||(OnFinger?Role==EAbyssPart::Maw:Role==EAbyssPart::Head))&&
                   !D.PinnedParts()&&!D.Hoisted()&&
                   (OnHook?(!Driver.PinnedParts()&&!Driver.Hoisted()):
                   (!Driver.Line.Live&&Driver.Motion.HeldPart<0&&!Driver.Motion.Throwing&&
                    Driver.Motion.ThrowTime<=0.f&&Driver.Motion.GrabWindow<=0.f))){
                    bool Loaded=OnHook;
                    if(!OnHook){
                        const auto& Hand=Armour[B.State->FrameId]->Bones.Id[I<J?Touch.Second:Touch.First];
                        static const FName ToolP("ToolP"),ToolS("ToolS"),CurlS("CurlS");
                        // Both right gauntlets have a projecting lower lip.
                        // Use the actual supporting digit for the fitted shell.
                        static const FName ThumbS("ThumbS");
                        Loaded=OnFinger?Hand==(B.State->FrameId==0?ThumbS:CurlS):(Hand==ToolP||Hand==ToolS);
                    }
                    const double Drop=FMath::Clamp(double(D.Depth)-A.Requested->Altitude,0.,Speed*Dt);
                    // A level step can lose at most 2.034 times its length
                    // to the sloping bed. Account for the descent as well.
                    const double Margin=2.034*Speed*Dt+Drop+.04;
                    if(Loaded&&Drop>1.e-6&&
                       Carapace::KeelRoom(*A.Before,Margin+.04)>=Margin){
                        const auto Fall=FVector::UpVector*(-Drop/(Speed*Dt));
                        const auto Retreat=(Out+Glide*(.73/Speed)).GetSafeNormal2D();
                        if(Try(Retreat+Fall)||Try(N+Fall)){
                            D.Animal.Anchor.Z=Actor.Foe.Z=0.;
                            D.Depth-=float(Drop);D.Animal.Altitude=D.Depth;
                            D.VerticalSpeed=float(-Drop/Dt-4.903325*Dt);
                            D.Animal.RefreshExposure(Actor);
                            return;
                        }
                        // The crest can be supported on a lip. Accommodate
                        // gravity by flexing over the line of support rather
                        // than carrying a trapped animal in the air.
                        const auto Pivot=Touch.Hit.At;
                        const auto Centre=D.Animal.Link[0].GetLocation();
                        const auto Beam=Centre-Pivot;
                        const double Span=Beam.Size2D();
                        // Bound the full rotating envelope, including linear
                        // pivot travel, before attempting the supported roll.
                        const auto Half=(A.Box.High-A.Box.Low)*.5;
                        const double Radius=Half.Size()+(A.Box.Low+Half-Pivot).Size();
                        const double Reserve=Radius*.14*Dt*2.4+.04;
                        if(Span>((OnFinger||OnHook)?12.:22.)&&Carapace::KeelRoom(*A.Before,Reserve+.05)>=Reserve){
                            const auto Axis=(FVector::UpVector^Beam).GetSafeNormal();
                            const auto& Surface=*Hulls(D.Animal.Variant);
                            const double Angle=FMath::Min(.14*Dt,Drop/Span);
                            FVector Block=Pivot,Face=FVector::ZeroVector;
                            const auto RollOver=[&](const FVector& Hinge,double Amount){
                                const FQuat Spin(Hinge,Amount);
                                const auto MovePoint=[&](FVector Where){return Pivot+Spin.RotateVector(Where-Pivot);};
                                auto Pose=D.Animal;
                                const auto Delta=MovePoint(Centre)-Centre;
                                const FVector Planar(Delta.X,Delta.Y,0.);
                                FBody Check;Check.Form=EForm::Animal;Check.Before=A.Before;Check.State=&Actor;
                                for(int32 K=0;K<Pose.Num;++K){
                                    auto& Link=Pose.Link[K];
                                    Link=FTransform((Spin*Link.GetRotation()).GetNormalized(),MovePoint(Link.GetLocation()));
                                    Pose.Landmark[K]=MovePoint(Pose.Landmark[K]);
                                    Check.Add(Surface.Link[K],Link,K);
                                }
                                if(Carapace::KeelRoom(Pose,.25)<.10||!Bank.Allows(Check,FVector::ZeroVector))return false;
                                for(int32 H=0;H<Count;++H)if(H!=I){
                                    FTouch Obstacle;
                                    if(Intersects(Check,Actors[H],FVector::ZeroVector,Obstacle)||
                                       !Room(Check,Actors[H],&Obstacle)){
                                        Block=Obstacle.Hit.At;Face=Obstacle.Hit.Normal;
                                        return false;
                                    }
                                }
                                for(auto& F:Pose.Feet){
                                    F.Pin=MovePoint(F.Pin);F.From=MovePoint(F.From);F.Last=MovePoint(F.Last);
                                }
                                Pose.SurfacePoint=MovePoint(Pose.SurfacePoint);
                                Pose.Crown=MovePoint(Pose.Crown);
                                Pose.Anchor+=Planar;Actor.Foe+=Planar;
                                D.AnimalCorrection+=Delta;
                                MoveWater(D.BeastWater,Delta);
                                D.Depth+=float(Delta.Z);Pose.Altitude=D.Depth;
                                D.VerticalSpeed=float(Delta.Z/Dt-4.903325*Dt);
                                D.Animal=Pose;
                                D.Animal.RefreshExposure(Actor);
                                A.Count=0;A.Shift=FVector::ZeroVector;A.Creature(Actor);++A.Generation;
                                return true;
                            };
                            if(RollOver(Axis,Angle)||RollOver(Axis,Angle*.35))return;
                            // Keep the hub under the jaw fixed. Each further
                            // contact removes the rotation which pushes the
                            // bearing through its seat, leaving the tangent free.
                            if(OnFinger&&B.State->FrameId==0){
                                FVector Free=Axis,First=FVector::ZeroVector;
                                for(int32 Pass=0;Pass<2;++Pass){
                                    auto Lock=(Block-Pivot)^Face;
                                    Lock-=First*(Lock|First);
                                    if(Lock.SizeSquared()<1.e-6)break;
                                    First=Lock.GetSafeNormal();
                                    // Turn slightly out of the contact instead of
                                    // loading a neighbouring tooth on the same edge.
                                    Free-=First*((Free|First)*1.15);
                                    const auto Hinge=Free.GetSafeNormal();
                                    const double Arm=(Hinge^Beam).Z;
                                    if(Arm>=-1.8)break;
                                    const double Tilt=FMath::Min(-Drop/Arm,.14*Dt);
                                    if(RollOver(Hinge,Tilt)||RollOver(Hinge,Tilt*.35))return;
                                }
                            }
                        }
                    }
                }
                const bool Snag=Ship?(Role==EAbyssPart::Head||Role==EAbyssPart::Maw):
                    !OnHook&&
                    Role==EAbyssPart::Head&&!Driver.Line.Live&&Driver.Motion.HeldPart<0&&
                    !Driver.Motion.Throwing&&Driver.Motion.ThrowTime<=0.f&&Driver.Motion.GrabWindow<=0.f&&
                    Armour[B.State->FrameId]->Bones.Id[I<J?Touch.Second:Touch.First]==Breech;
                if(!OnFinger&&Snag&&D.Depth< -1.f&&!D.InAir&&D.PassageLoad[1]>.014f&&Actor.Boss>0.f&&
                   !D.PinnedParts()&&!D.Hoisted()&&Carapace::KeelRoom(*A.Before,.40)>=.32){
                    const auto Upward=FVector::UpVector;
                    const auto Along=Upward^Out;
                    const auto LiftOff=[&](FVector Direction){
                        const auto Rise=Direction.GetSafeNormal()*10.5;
                        const auto Step=Rise*Dt;
                        if(D.Depth+Step.Z>9.||D.Depth+Step.Z< -88.)return false;
                        auto Probe=D.Animal;
                        for(int32 T=0;T<Probe.Num;++T)Probe.Link[T]=OffsetPose(Probe.Link[T],Step);
                        if(Carapace::KeelRoom(Probe,.40)<.32||!Try(Rise/Speed))return false;
                        Actor.Foe.Z=D.Animal.Anchor.Z=0.;
                        D.Depth+=float(Step.Z);D.Animal.Altitude=D.Depth;
                        D.VerticalSpeed=FMath::Lerp(D.VerticalSpeed,float(Rise.Z),.54f);
                        D.Animal.RefreshExposure(Actor);
                        return true;
                    };
                    // The crest can carry the breech sideways below the
                    // barrel. Try straight relief before resuming level motion.
                    if(!Ship){
                        if(LiftOff(Upward))return;
                    }else{
                        if(LiftOff(Out+Upward*.34)||LiftOff(Upward))return;
                        for(const auto Bias:{N,-N,Along,-Along,-Out})
                            if(LiftOff(Upward+Bias*.68))return;
                    }
                }
            }
            if(Try((Out+Glide*(.73/Speed)).GetSafeNormal2D())||Try(N))return;
            const double Side=(Out^V).Z<0.?-1.:1.;
            for(double Angle:{44.,-44.,79.,-79.,108.,-108.,144.,-144.,180.})
                if(Try(Out.RotateAngleAxis(Angle*Side,FVector::UpVector)))return;
            // Horns and narrow shin guards can form a notch with no usable
            // horizontal exit. A swimming body can yield above or below
            // the snag. Recheck the seabed, shore, and the full travel
            // path against every neighbour before changing its buoyancy.
            auto& S=*A.State;auto& P=S.Physics;
            if(A.Form!=EForm::Animal||P.InAir||S.Move==ELeviathan::Sunk||!A.Before||P.PassageLoad[int32(A.Form)]<.014f)return;
            const auto Adjust=[&](FVector Axis,double Rate){
                const auto Step=Axis*(Rate*Dt);
                if(P.Depth+Step.Z>9.||P.Depth+Step.Z< -88.)return false;
                if(!Bank.Allows(A,Step))return false;
                if(Step.Z<0.){
                    auto Shape=P.Animal;
                    for(int32 K=0;K<Shape.Num;++K)Shape.Link[K]=OffsetPose(Shape.Link[K],Step);
                    if(Carapace::KeelRoom(Shape,.18)<.015)return false;
                }
                if(!Try(Axis*(Rate/Speed)))return false;
                S.Foe.Z=P.Animal.Anchor.Z=0.;
                P.Depth+=float(Step.Z); P.Animal.Altitude=P.Depth;
                P.VerticalSpeed=FMath::Lerp(P.VerticalSpeed,float(Step.Z/Dt),.54f);
                P.Animal.RefreshExposure(S);
                return true;
            };
            const auto Up=FVector::UpVector;
            for(double Rate:{8.,2.}){
                for(double Sign:{-1.,1.}){
                    const auto Upward=Up*Sign;
                    if(Adjust(Upward,Rate))return;
                    for(const auto Direction:{Out,N,-N,-Out})
                        if(Adjust((Upward+Direction*.68).GetSafeNormal(),Rate))return;
                }
            }
        }
        // A hooked blade sometimes has no translational path out of a
        // crown. Move the unladen bearing instead of locking two complete
        // bodies until the end of the attack. The first clear arc wins.
        static void FreeSleeve(FBody* Actors,int32 Count,int32 I,int32 J,float Dt,const FTouch& Touch)
        {
            auto& A=Actors[I];
            if(A.Form!=EForm::Pilot||Actors[J].Form!=EForm::Animal)return;
            auto& S=*A.State;auto& P=S.Physics;
            if(S.Left!=1||P.Line.Live||P.Motion.HeldPart>=0||P.PassageLoad[0]<.014f)return;
            const auto& Bind=Armour[S.FrameId]->Bones;
            if(Bind.Side[Touch.First]>=-1)return;
            const auto Old=P.Machine;
            const FVector Pivot=Old.Shoulder[0].GetLocation(),Hinge=Old.Elbow[0].GetLocation();
            const FVector Arm=(Hinge-Pivot).GetSafeNormal();
            const FVector Shaft=(Touch.Hit.At-Hinge).GetSafeNormal();
            const FVector Withdrawal=(Old.CutRoot-Old.CutTip).GetSafeNormal();
            const FVector Away=(A.Centre()-Actors[J].Centre()).GetSafeNormal2D();
            auto Move=[&](FVector Axis,double Amount,bool Shoulder){
                if(Axis.IsNearlyZero())return false;
                const auto Q=FQuat(Axis,Amount);
                FBearing Relief{0,Pivot,Hinge,Shoulder?Q:FQuat::Identity,Shoulder?FQuat::Identity:Q};
                Relief.Apply(S);
                const auto& M=P.Machine;
                if(M.CutTip.Z<FTideFrame::Floor+.03||
                        (S.FrameId==1&&M.HammerFace.Z<FTideFrame::Floor+.03)||
                        (S.FrameId==2&&M.CutMate.Z<FTideFrame::Floor+.03)){
                    P.Machine=Old;return false;
                }
                FBody Trial;Trial.Driver(S);
                FTouch Hit;
                for(int32 H=0;H<Count;++H){
                    if(I==H)continue;
                    const auto& Other=Actors[H];
                    if(Intersects(Trial,Other,FVector::ZeroVector,Hit)||!Room(Trial,Other)){
                        P.Machine=Old;return false;
                    }
                }
                static const FName Helmet("Head"),Chest("Hull"),Pelvis("Pelvis");
                for(int32 L=0;L<Trial.Count;++L){
                    const auto& Tool=Trial.Member[L];
                    if(Bind.Side[Tool.Id]>=-1)continue;
                    for(int32 K=0;K<Trial.Count;++K){
                        const auto& Guard=Trial.Member[K];
                        const auto& Id=Bind.Id[Guard.Id];
                        if(Bind.Side[Guard.Id]<=0&&Id!=Helmet&&Id!=Chest&&Id!=Pelvis)continue;
                        if(!Tool.Box.Overlaps(Guard.Box,FVector::ZeroVector))continue;
                        if(Pairs::Cross(*Tool.Surface,Tool.Pose,*Guard.Surface,Guard.Pose,Tool.Id,Hit.Hit)){
                            P.Machine=Old;return false;
                        }
                    }
                }
                A.Count=0;A.Shift=FVector::ZeroVector;A.Driver(S);
                return true;
            };
            for(auto Dir:{Withdrawal,Away,Touch.Hit.Normal,FVector::UpVector,-FVector::UpVector,-Touch.Hit.Normal}){
                const FVector Tilt=(Shaft^Dir).GetSafeNormal();
                const FVector Draw=(Arm^Dir).GetSafeNormal();
                if(Move(Draw,Dt*1.37,true)||Move(Tilt,Dt*.94,false))return;
            }
        }
        // The two forearms can bracket the short crest, with the tool on
        // one side and the breech on the other. Take load off the trapped
        // bearing only after restoring a safe pair of poses.
        static void UnseatRim(FBody* Actors,int32 Count,int32 I,int32 J,float Dt,const FTouch& Touch,FBerth& Bank)
        {
            auto& A=Actors[I];auto& S=*A.State;auto& P=S.Physics;
            // The long right knuckle of the sword frame can catch under a
            // mandible or mouth feeler while its blade braces the opposite arm.
            const bool Cuff=S.FrameId==0&&S.Left==1;
            // A closed right press can wedge under a paw while the
            // left winch is stowed. Do not disturb a live tow or a grip.
            const bool Palm=S.FrameId==1&&S.Left==0&&!P.Motion.Recovering()&&P.Motion.Down<=.43f;
            if((!Palm&&((!Cuff&&S.FrameId!=2)||S.Left==0))||P.Line.Live||
                P.Motion.HeldPart>=0||P.Motion.ThrowTime>0.f||P.Motion.Throwing||
                P.Motion.GrabWindow>0.f||P.Motion.GrabReach>.02f||
                P.PassageLoad[0]<.032f||!S.Playing()||S.Health<=0.f)return;
            if(Actors[J].Form==EForm::Animal){
                const auto* Anatomy=Actors[J].State->Physics.Animal.Bind;
                if(!Anatomy)return;
                const auto Against=Anatomy->Role[Touch.Second];
                // A long muzzle can catch the shoulder of the swimmer under
                // the other arm while the near boot is blocked by the fluke.
                static const FName MuzzleEnd("Muzzle");
                const bool LoadedMuzzle=S.FrameId==2&&S.Left==2&&P.PassageLoad[0]>.052f&&Against==EAbyssPart::Body&&
                    Actors[J].State->Physics.Animal.Variant==0&&Armour[2]->Bones.Id[Touch.First]==MuzzleEnd;
                if(Palm){
                    if(Against!=EAbyssPart::Paw||Armour[S.FrameId]->Bones.Id[Touch.First]!=FName("Press"))return;
                }else if(!LoadedMuzzle&&(Cuff?(Against!=EAbyssPart::Maw&&Against!=EAbyssPart::Palp):Against!=EAbyssPart::Head))return;
            }else if(Cuff||Palm||Actors[J].Form!=EForm::Boat)return;
            const auto& Bind=Armour[S.FrameId]->Bones;
            const int32 Role=Bind.Side[Touch.First];
            if(FMath::Abs(Role)<2||(Role<0&&S.Left!=2))return;
            // A late brush on the thumb has little leverage on the whole
            // forearm. Let it pass unless the pressure lasts at least 50 ms.
            static const FName Thumb("ThumbS");
            if(Cuff&&Bind.Id[Touch.First]==Thumb&&Touch.Hit.When>.5&&P.PassageLoad[0]<.05f)return;
            const int32 Side=Role>0,Sign=Side?1:-1;
            const auto Old=P.Machine;
            const auto Delay=P.BoreHold;
            const auto Pivot=Old.Shoulder[Side].GetLocation(),Hinge=Old.Elbow[Side].GetLocation();
            const auto Arm=(Hinge-Pivot).GetSafeNormal();
            const auto Lever=(Touch.Hit.At-Hinge).GetSafeNormal();
            const auto Away=(A.Centre()-Actors[J].Centre()).GetSafeNormal2D();
            const auto Out=Old.Chest.GetRotation().RotateVector(FVector::RightVector)*double(Sign);
            const auto Fits=[&](const FBody& Trial){
                FTouch Hit;
                if(!Bank.Allows(Trial,FVector::ZeroVector))return false;
                for(int32 H=0;H<Count;++H)if(H!=I&&
                    (Intersects(Trial,Actors[H],FVector::ZeroVector,Hit)||!Room(Trial,Actors[H])))return false;
                FArc Path;Path.Trace(Trial);
                for(int32 U=0;U<Path.Count;++U){
                    const auto& Tool=Path.Segment[U];
                    if(Bind.Side[Tool.Id]*Sign<2)continue;
                    if(Tool.Bound.Low.Z<FTideFrame::Floor+.005)return false;
                    for(int32 V=0;V<Path.Count;++V){
                        const auto& Guard=Path.Segment[V];
                        if(Bind.Side[Guard.Id]*Sign>0||!Tool.Bound.Overlaps(Guard.Bound,FVector::ZeroVector))continue;
                        if(Passage::Visit(Tool,Guard,FVector::ZeroVector,Hit.Hit))return false;
                    }
                }
                return true;
            };
            if(Palm){
                // A paw can close over both sides of the press. Let the
                // shoulder advance on the accepted elbow radius. Neither
                // the trapped forearm nor the press may move through the paw.
                if(!A.Shift.IsNearlyZero()||P.WaitingAtGuide||Dt<=0.f)return;
                const auto Radius=Hinge-Pivot;
                const auto Step=A.Request.GetClampedToMaxSize2D(Dt*(S.Fastened?1.6:8.));
                const auto Offered=Radius-FVector(Step.X,Step.Y,0.);
                if(Offered.SizeSquared2D()<.0001||Radius.SizeSquared2D()<.0001)return;
                auto Aim=Offered.GetSafeNormal2D()*Radius.Size2D();
                Aim.Z=Radius.Z;
                const auto Drift=Radius-Aim;
                if(Drift.SizeSquared()<1.e-10||Drift.Size()>Dt*(S.Fastened?1.601:8.01))return;
                const auto Bend=FQuat::FindBetweenNormals(Radius.GetSafeNormal(),Aim.GetSafeNormal());
                if(Bend.AngularDistance(FQuat::Identity)>Dt*1.35)return;
                auto Accepted=Old;
                ShiftMachine(Accepted,Drift);
                auto& Upper=Accepted.Shoulder[1];
                Upper=FTransform((Bend*Upper.GetRotation()).GetNormalized(),Pivot+Drift);
                Accepted.UpperLocal[1]=(Accepted.Chest.GetRotation().Inverse()*Upper.GetRotation()).GetNormalized();
                Accepted.UpperRate[1]*=.39;
                Accepted.Elbow[1]=Old.Elbow[1];
                Accepted.Tool=Old.Tool;
                Accepted.Knuckles=Old.Knuckles;
                const auto Start=S.Pilot;
                S.Pilot=Start+Drift;
                P.Machine=Accepted;
                FBody Trial;Trial.Driver(S);
                S.Pilot=Start;
                P.Machine=Old;
                if(!Fits(Trial))return;
                TranslatePilot(S,Drift);
                P.Machine=Accepted;
                P.Motion.FootProjection=P.PilotCorrection;
                A.Count=0;A.Shift=FVector::ZeroVector;A.Driver(S);
                return;
            }
            const auto Move=[&](FVector Axis,double Rate,bool Shoulder){
                if(Axis.IsNearlyZero())return false;
                const FQuat Tilt(Axis,Dt*Rate);
                FBearing Step{Side,Pivot,Hinge,Shoulder?Tilt:FQuat::Identity,Shoulder?FQuat::Identity:Tilt};
                Step.Apply(S);
                FBody Trial;Trial.Driver(S);
                P.Machine=Old;P.BoreHold=Delay;
                if(!Fits(Trial))return false;
                Step.Apply(S);
                A.Count=0;A.Shift=FVector::ZeroVector;A.Driver(S);
                return true;
            };
            // The muzzle has considerably more leverage than the arm. On a
            // ferry lip, raise the entire arm clear before tipping the rail.
            if(Actors[J].Form==EForm::Boat){
                for(const auto Dir:{FVector::UpVector,Out,Away}) {
                    if(Move((Arm^Dir).GetSafeNormal(),1.1,true)||Move((Lever^Dir).GetSafeNormal(),.7,false))return;
                }
                return;
            }
            for(auto Dir:{Out,Away,Touch.Hit.Normal,-Touch.Hit.Normal,FVector::UpVector,-FVector::UpVector}){
                if(Move((Arm^Dir).GetSafeNormal(),1.35,true)||Move((Lever^Dir).GetSafeNormal(),1.75,false))return;
            }
        }
        // A thin blade may have fully crossed a plate between two
        // pairwise-clear states. Stop only the involved articulated chain.
        // Include an additional actor only if it blocks that rollback.
        static bool Backstop(FBody* Actors,int32 Count,int32 I,int32 J,float Dt,const FTouch& Touch,FBerth& Bank,bool Together=false)
        {
            auto Stage=MakeUnique<FIsland>();
            auto Build=[](FBody& Out,FSounding& S,EForm Form){
                Out.Count=0;Out.Shift=FVector::ZeroVector;
                switch(Form){
                    case EForm::Pilot:Out.Driver(S);break;
                    case EForm::Animal:Out.Creature(S);break;
                    case EForm::Boat:Out.Ferry(S);break;
                }
            };
            // A different part may block the return than the one which
            // struck first. Accumulate only joints witnessed by joint rollback.
            // 11 hull contacts, two main and two auxiliary spindles,
            // and eight independently moving gun parts per pilot.
            uint8 Pins[7][23]{};
            auto Pin=[&](int32 Id,int32 Link,bool FirstHit=false){
                const auto& Actor=Actors[Id];
                if(Actor.Form!=EForm::Pilot||Link<0||!WasVisible(Actor,Link))return false;
                const auto& Pilot=*Actor.State;
                const auto& Map=Armour[Pilot.FrameId]->Bones;
                const auto Name=Map.Id[Link];
                int32 Slot=-1;
                if(Name==FName("RotorP")||Name==FName("RotorS")){
                    const int32 Side=Name==FName("RotorP")?0:1;
                    Slot=11+Side;
                    // A blade can touch solely because its supporting bearing
                    // tilted. Only if that same rotor blocks the retry, or has
                    // no spin of its own this step, test its moving parent.
                    if(Pins[Id][Slot]||Pilot.Engine.Phase[Side]==Pilot.Physics.ShroudPhase[Side]){
                        if(Pilot.FrameId==2)Slot=2+Side;
                        else if(Pilot.FrameId==1&&!Side)Slot=10;
                        else return false;
                        Link=Map.Parent[Link];
                        if(Link<0||!WasVisible(Actor,Link))return false;
                    }
                }else if(Name==FName("AuxP"))Slot=13;
                else if(Name==FName("AuxS"))Slot=14;
                else if(Pilot.FrameId==2){
                    if(Name==FName("VaneP"))Slot=0;
                    else if(Name==FName("VaneS"))Slot=1;
                    else if(Name==FName("GimbalP"))Slot=2;
                    else if(Name==FName("GimbalS"))Slot=3;
                }
                if(!FirstHit&&Slot<0){
                    if(Pilot.FrameId==1&&Name==FName("CapP"))Slot=10;
                    else if(Pilot.FrameId==0){
                        for(int32 K=0;K<10;++K)if(Name==PoseHands::Outlet(K/5,K%5))Slot=K;
                    }
                    if(Slot<0)for(int32 K=0;K<8;++K)if(Name==PoseHands::Cassette(K))Slot=K+15;
                }
                if(Slot<0||Pins[Id][Slot])return false;
                if(Slot<11||Slot>=15){
                    const int32 Frame=Map.Find(Slot<11?"Hull":"ToolP");
                    if(Frame<0||Map.Parent[Link]!=Frame||!WasVisible(Actor,Frame))return false;
                }
                Pins[Id][Slot]=uint8(Link+1);
                return true;
            };
            Pin(I,Touch.First,true);
            Pin(J,Touch.Second,true);
            auto RestoreAt=[&](FBody& Body,FSounding& State,int32 Id){
                if(!Restore(Body,State,true))return false;
                if(Body.Form==EForm::Pilot){
                    auto& Drive=State.Physics;
                    const auto& Map=Armour[State.FrameId]->Bones;
                    for(int32 K=0;K<11;++K)if(Pins[Id][K]){
                        Drive.SeatedPitch[K]=Pins[Id][K];
                        Drive.PitchFrame=uint8(Map.Find("Hull"));
                        Drive.FollowNozzles=State.FrameId==2;
                    }
                    for(int32 K=0;K<8;++K)if(Pins[Id][K+15]){
                        Drive.SeatedRack[K]=Pins[Id][K+15];
                        Drive.ToolFrame=uint8(Map.Find("ToolP"));
                        Drive.RackZero[K]=float(Map.Local[Drive.SeatedRack[K]-1].Z);
                    }
                    for(int32 K=0;K<2;++K){
                        if(Pins[Id][K+11]){
                            State.Engine.Phase[K]=Drive.ShroudPhase[K];
                            State.Engine.RPM[K]*=.74f;
                        }
                        if(Pins[Id][K+13])State.Engine.Secondary[K]=Drive.AuxiliaryPhase[K];
                    }
                }
                return true;
            };
            uint32 Ready=0,Unavailable=0;
            auto Load=[&](int32 Id){
                const uint32 Bit=1u<<Id;
                if(Ready&Bit)return true;
                if(Unavailable&Bit)return false;
                Unavailable|=Bit;
                auto& A=Actors[Id];
                auto& B=Stage->Safe[Id];
                auto& Copy=Stage->Trial;
                Copy=*A.State;
                if(!RestoreAt(A,Copy,Id))return false;
                Build(B,Copy,A.Form);
                if(!Bank.Allows(B,FVector::ZeroVector))return false;
                B.State=A.State;B.Before=A.Before;
                Ready|=Bit;
                return true;
            };
            const uint32 First=1u<<I,Second=1u<<J;
            bool NewPin=false;
            int32 Snared=-1,Blocker=-1;
            FTouch Contact;
            auto Check=[&](uint32& Mask,bool Join){
                // Returning a swimmer to the previous pose changes every
                // anchor on its skin. Keep all loaded palms on that swimmer
                // in this island, even when the palms never touch one another.
                if(Together&&Join){
                    for(int32 H=0;H<Count&&Actors[H].Form==EForm::Pilot;++H){
                        if(Actors[H].State->Physics.Motion.GripTime<=0.f)continue;
                        if(GripOwner(Actors,Count,H)==J)Mask|=1u<<H;
                    }
                }
                FArc L,R;
                uint32 Tested=0;
                while(Mask!=Tested){
                    for(int32 Id=0;Id<Count;++Id){
                        const uint32 Bit=1u<<Id;
                        if(!(Mask&Bit)||(Tested&Bit))continue;
                        if(!Load(Id))return false;
                        auto& A=Stage->Safe[Id];
                        L.Trace(A);
                        for(int32 K=0;K<Count;++K){
                            const uint32 Partner=1u<<K;
                            if(K==Id||(Partner&Tested))continue;
                            const bool Was=!!(Partner&Mask);
                            if(Was&&!Load(K))return false;
                            const auto& B=Was?Stage->Safe[K]:Actors[K];
                            if(!Near(A,B))continue;
                            FTouch T;
                            bool Bad=Intersects(A,B,FVector::ZeroVector,T);
                            if(!Bad){
                                R.Trace(B);
                                Bad=L.Crosses(R,FVector::ZeroVector,T);
                            }
                            if(!Bad)continue;
                            if(Was||!Join){
                                if(Was&&Join)NewPin=Pin(Id,T.First)||Pin(K,T.Second);
                                return false;
                            }
                            // A hull backed into a third party can trap its
                            // spar as well. Keep the witness of this pass only.
                            if(A.Form==EForm::Boat&&B.Form==EForm::Pilot&&B.State->FrameId==2){
                                Snared=K;Blocker=Id;
                                Contact.First=T.Second;Contact.Second=T.First;
                                Contact.Hit=T.Hit;
                                Contact.Hit.Normal=-Contact.Hit.Normal;
                            }
                            Mask|=Partner;
                            --K;
                        }
                        Tested|=Bit;
                    }
                }
                return true;
            };
            const bool PairGrip=GripOwner(Actors,Count,I)==J;
            const bool Reaching=Actors[I].Form==EForm::Pilot&&Actors[I].State->Physics.Motion.GrabWindow>0.f;
            for(uint32 Mask:{First,Second,First|Second}){
                if(Reaching&&Mask==First)continue;
                if(PairGrip&&Mask!=(First|Second))continue;
                const bool Joined=Mask==(First|Second);
                bool Accepted=false;
                do{
                    // Never reuse surfaces built with an earlier pin set.
                    // A retry consumes a previously free bearing, so this loop
                    // is bounded by the number of independent moving joints.
                    NewPin=false;
                    Snared=-1;
                    Accepted=Check(Mask,Joined);
                    if(!Accepted&&NewPin){
                        Ready=Unavailable=0;
                        Mask=First|Second;
                    }
                }while(!Accepted&&NewPin);
                if(!Accepted)continue;
                for(int32 Id=0;Id<Count;++Id){
                    if(!(Mask&(1u<<Id)))continue;
                    auto& A=Actors[Id];
                    auto& P=A.State->Physics;
                    RestoreAt(A,*A.State,Id);
                    A.Rewound=true;A.Snagged=true;
                    if(A.Form==EForm::Animal&&(Id==I||Id==J))
                        A.SnagChain|=uint64(1)<<(Id==I?Touch.First:Touch.Second);
                    if(A.Form==EForm::Pilot)P.Motion.FootProjection=P.PilotCorrection;
                    Build(A,*A.State,A.Form);
                    ++A.Generation;
                }
                // A trapped shin or the free arm can jam a held pair even
                // when the wrist stayed on its patch. Unload the pilot on a
                // verified arc. PalmSeat::Refit takes up that small displacement.
                bool StepAside=!PairGrip;
                if(PairGrip&&Mask==(First|Second)){
                    const auto& Driver=*Actors[I].State;
                    const auto& Grip=Driver.Physics.Motion;
                    StepAside=!Together&&Touch.Second!=Grip.HeldPart&&!Grip.Throwing&&Grip.ThrowTime<=0.f&&
                        Armour[Driver.FrameId]->Bones.Side[Touch.First]>=0;
                }
                if(StepAside&&(Mask&First))Unload(Actors,Count,I,J,Dt,Touch,Bank);
                if(!PairGrip&&(Mask&Second))Unload(Actors,Count,J,I,Dt,Touch,Bank);
                if(!PairGrip&&(Mask&First))FreeSleeve(Actors,Count,I,J,Dt,Touch);
                if(!PairGrip&&(Mask&First)&&Actors[I].Form==EForm::Pilot)
                    UnseatRim(Actors,Count,I,J,Dt,Touch,Bank);
                if(Snared>=0)UnseatRim(Actors,Count,Snared,Blocker,Dt,Contact,Bank);
                // Returning the whole island to its previous pose also arrests
                // a ferry caught indirectly by a pilot and a swimmer. Preserve
                // the common planar momentum when the intact island can slide.
                // Equal offsets keep every internal gap, throughout the arc.
                const auto& Vessel=Actors[Count-1];
                // A load on the palm itself can jam both bodies before
                // the wrist refit. Carry the mass-weighted drift here as well.
                const auto MoveTogether=[&](uint32 Group,FVector Drift){
                    if(Drift.SizeSquared2D()<1.e-10)return false;
                    for(int32 H=0;H<Count;++H)if(Group&(1u<<H)){
                        auto& Body=Actors[H];
                        if(!Bank.Allows(Body,Drift))return false;
                        const auto Prev=Body.Shift;
                        Body.Shift+=Drift;
                        bool Clear=true;
                        for(int32 K=0;K<Count&&Clear;++K)if(!(Group&(1u<<K))){
                            FTouch Block;
                            Clear=!Intersects(Body,Actors[K],FVector::ZeroVector,Block)&&Room(Body,Actors[K]);
                        }
                        Body.Shift=Prev;
                        if(!Clear)return false;
                    }
                    for(int32 H=0;H<Count;++H)if(Group&(1u<<H))
                        Actors[H].Move(Drift,FVector::ZeroVector,Touch.Hit.At);
                    return true;
                };
                const auto Momentum=[&](uint32 Group){
                    FVector Total=FVector::ZeroVector;
                    double Mass=0.;
                    for(int32 H=0;H<Count;++H)if(Group&(1u<<H)){
                        const double Weight=Actors[H].Mass();
                        Mass+=Weight;
                        Total+=Actors[H].Request*Weight;
                    }
                    return Total/Mass;
                };
                // A pilot can hit the hull with the free hand while the
                // other one is carrying a crest. The ferry already has its
                // own way off the pressure point. Take the two joined masses
                // along the plating, checking their arcs against that moving
                // hull and every bystander without adding a second ship push.
                const int32 Gripped=GripOwner(Actors,Count,I);
                if(Actors[J].Form==EForm::Boat&&Gripped>=0&&(Mask&First)&&(Mask&(1u<<Gripped))){
                    const uint32 Group=First|(1u<<Gripped);
                    const auto JointStep=Momentum(Group);
                    const auto Out=(Actors[I].Centre()-Vessel.Centre()).GetSafeNormal2D();
                    const auto Along=JointStep-Out*(Out|JointStep);
                    for(const auto& Offset:{JointStep,Along,Along+Out*(Dt*7.2),-Along,Out*(Dt*3.6)})
                        if(MoveTogether(Group,Offset.GetClampedToMaxSize2D(Dt*10.)))return true;
                }
                // A tail can catch the next creature mid-throw. Carry its
                // accepted mass with the grip, preserving relative contacts.
                // A ship that has already yielded keeps its own motion.
                // A third arm can pin the swimmer against a loaded palm.
                // Preserve the accepted coupled stroke when the bracing
                // pilot and both material anchors were restored together.
                bool GripInGroup=false;
                if(!PairGrip&&Joined&&Mask!=(First|Second)){
                    for(int32 H=0;H<Count&&Actors[H].Form==EForm::Pilot;++H){
                        if(!(Mask&(1u<<H)))continue;
                        const int32 K=GripOwner(Actors,Count,H);
                        if(K>=0&&(Mask&(1u<<K)))GripInGroup=true;
                    }
                }
                const bool Paired=((PairGrip&&!StepAside)||GripInGroup)&&(!(Mask&(1u<<(Count-1)))||Vessel.Shift.IsNearlyZero());
                if(Paired||(Vessel.Form==EForm::Boat&&(Mask&(1u<<(Count-1)))&&Vessel.Shift.IsNearlyZero())){
                    auto Common=Momentum(Mask).GetClampedToMaxSize2D(Dt*12.);
                    for(int32 Attempt=0;Attempt<4&&Common.SizeSquared2D()>1.e-10;++Attempt){
                        if(MoveTogether(Mask,Common))break;
                        Common*=.5;
                    }
                }
                return true;
            }
            return false;
        }
        struct FSchedule
        {
            FArc Pending[7];
            int32 Updated[7]={};
            int32 Tested[7][7]={};
            FArc& Get(const FBody& A,int32 Id)
            {
                if(Updated[Id]!=A.Generation){
                    Pending[Id].Trace(A); Updated[Id]=A.Generation;
                }
                return Pending[Id];
            }
        };
        // A shoulder housing or gauntlet can sit under the horn or jaw.
        // Turn the last neck bearing when whole-body motion would compress
        // the next creature against the pilot. Keep the jaw's own bite axis.
        static bool FacialClearance(FBody* Actors,int32 Count,int32 I,int32 J,float Dt,const FTouch& Touch,
            FArc& One,FArc& Two,FBerth& Bank,FSchedule& Cache,bool Recede=false)
        {
            auto& A=Actors[I];auto& B=Actors[J];
            if(Dt<=0.f||A.Form!=EForm::Pilot||B.Form!=EForm::Animal||!B.Before)return false;
            auto& S=*B.State;auto& Dynamics=S.Physics;auto& Animal=Dynamics.Animal;
            if(!Animal.Bind||Animal.Bind!=B.Before->Bind||S.Boss<=0.f||Dynamics.Depth< -4.f||
               S.Move==ELeviathan::Bite||S.Move==ELeviathan::Rake||S.Move==ELeviathan::Rush||
               S.Move==ELeviathan::Breach||S.Move==ELeviathan::Sunk||Dynamics.PassageLoad[1]<.006f)return false;
            const auto& Bind=*Animal.Bind;
            const int32 Part=Touch.Second;
            if(!Recede&&(A.State->FrameId!=1||B.Arrested))return false;
            const bool Rim=Recede&&Animal.Variant==0&&(A.State->FrameId==1||A.State->FrameId==2);
            if((Animal.Variant!=1&&!Rim)||Bind.Role[Part]!=EAbyssPart::Head)return false;
            const auto& Source=One.Segment[Touch.Row];
            const auto& Target=Two.Segment[Touch.Col];
            const auto SourcePoint=Source.Pose(Touch.Hit.When).InverseTransformPosition(Touch.Hit.At);
            const auto TargetPoint=Target.Pose(Touch.Hit.When).InverseTransformPosition(Touch.Hit.At);
            const auto Drive=Source.End.TransformPosition(SourcePoint)-Source.Start.TransformPosition(SourcePoint);
            const auto Yield=Drive-Target.End.TransformPosition(TargetPoint)+Target.Start.TransformPosition(TargetPoint);
            const auto Normal=Touch.Hit.Normal.GetSafeNormal(1.e-9,Yield.GetSafeNormal());
            const auto Face=(Yield|Normal)<0.?-Normal:Normal;
            const auto& Shell=*Hulls(Animal.Variant);
            for(int32 Joint=Part;Joint>0;Joint=Bind.Parent[Joint]){
                if(Joint!=Part&&(Bind.Role[Joint]!=EAbyssPart::Neck||Joint!=Bind.Parent[Part]))break;
                const auto Parent=Bind.Parent[Joint];
                const auto Centre=Animal.Link[Joint].GetLocation();
                const auto Reach=Touch.Hit.At-Centre;
                if(Reach.SizeSquared()<2.)continue;
                uint64 Branch=uint64(1)<<Joint;
                for(int32 K=Joint+1;K<Animal.Num;++K)
                    if(Branch&(uint64(1)<<Bind.Parent[K]))Branch|=uint64(1)<<K;
                if((B.Stopped|Dynamics.PinnedParts())&Branch)return false;
                const auto Stock=Animal.Link[Joint].GetRotation();
                const auto Last=B.Before->Link[Joint].GetRotation();
                const auto Local=Animal.Link[Parent].GetRotation().Inverse();
                const auto Prior=B.Before->Link[Parent].GetRotation().Inverse()*Last;
                const double Swing=FMath::DegreesToRadians(Rim?(Joint==Part?22.:17.):(Joint==Part?29.:24.));
                const bool Chest=Rim&&A.State->Left==2&&
                    Armour[A.State->FrameId]->Bones.Id[Touch.First]==FName("Hull");
                // The horn can slide across a flat chest. Keep corrections
                // smaller than those needed to clear a trapped intake lip.
                const double Rate=Dt*(Rim?(Joint==Part?2.85:2.20):(Joint==Part?3.8:2.55))*(Chest?.75:1.);
                const auto Try=[&](FVector Towards){
                    const auto Axis=(Reach^Towards).GetSafeNormal();
                    if(Axis.IsNearlyZero())return false;
                    const double Arm=FMath::Max(.4,((Axis^Reach)|Towards.GetSafeNormal()));
                    const double Angle=FMath::Clamp((.025+1.18*FMath::Abs(Yield|Towards.GetSafeNormal()))/Arm,.16*Rate,Rate);
                    auto Proposed=(FQuat(Axis,Angle)*Stock).GetNormalized();
                    const double Demand=Last.AngularDistance(Proposed);
                    if(Demand>Rate)Proposed=FQuat::Slerp(Last,Proposed,Rate/Demand).GetNormalized();
                    if(Prior.AngularDistance(Local*Proposed)>Rate*1.25||(Local*Proposed).AngularDistance(FQuat::Identity)>Swing)return false;
                    const auto Delta=(Proposed*Stock.Inverse()).GetNormalized();
                    auto Candidate=Animal;
                    FBody Altered;Altered.State=&S;Altered.Form=EForm::Animal;Altered.Before=B.Before;
                    for(int32 K=Joint;K<Animal.Num;++K)if(Branch&(uint64(1)<<K)){
                        const auto& T=Animal.Link[K];
                        auto& New=Candidate.Link[K];
                        New=FTransform((Delta*T.GetRotation()).GetNormalized(),Centre+Delta.RotateVector(T.GetLocation()-Centre));
                        const auto Previous=B.Before->Link[K].GetRotation();
                        if(Previous.AngularDistance(New.GetRotation())>Dt*5.8)return false;
                        Altered.Add(Shell.Link[K],New,K);
                    }
                    FTouch H;
                    if(Intersects(A,Altered,FVector::ZeroVector,H))return false;
                    FArc Path;Path.Trace(Altered);
                    if(Path.Crosses(One,FVector::ZeroVector,H))return false;
                    if(Path.Bound.Low.Z<FTideFrame::Floor+.002)return false;
                    if(!ClearFold(Candidate,Branch,false))return false;
                    // The endpoints and travel arcs must clear all neighbouring
                    // links, including the adjacent portions of the same neck.
                    for(int32 P=0;P<Path.Count;++P){
                        const auto& L=Path.Segment[P];const auto Joined=JoinedAtRest(Animal.Variant,L.Id);
                        for(int32 K=0;K<Two.Count;++K){
                            auto R=&Two.Segment[K];
                            const auto Bit=uint64(1)<<R->Id;
                            if((Joined&Bit)||L.Id==R->Id)continue;
                            if(Branch&Bit){
                                if(R->Id>L.Id)continue;
                                for(int32 V=0;V<P;++V)if(Path.Segment[V].Id==R->Id){R=&Path.Segment[V];break;}
                            }
                            if(L.Bound.Overlaps(R->Bound,FVector::ZeroVector)&&
                               Passage::Visit(L,*R,FVector::ZeroVector,H.Hit))return false;
                        }
                    }
                    if(Bank.Against(Altered,FVector::ZeroVector,H))return false;
                    if(FBerth::Near(Altered,FVector::ZeroVector)){
                        for(int32 K=0;K<Bank.Skin.Count;++K){
                            const auto& Land=Bank.Skin.Member[K];
                            if(!Path.Bound.Overlaps(Land.Box,FVector::ZeroVector))continue;
                            Passage::FStroke Wall;Wall.Init(Land.Surface,Land.Id,Land.Pose,Land.Pose);
                            for(int32 P=0;P<Path.Count;++P)if(Passage::Visit(Path.Segment[P],Wall,FVector::ZeroVector,H.Hit))return false;
                        }
                    }
                    for(int32 K=0;K<Count;++K)if(K!=I&&K!=J){
                        const auto& Peer=Actors[K];
                        if(Intersects(Altered,Peer,FVector::ZeroVector,H)||Path.Crosses(Cache.Get(Peer,K),FVector::ZeroVector,H))return false;
                    }
                    for(int32 K=Joint;K<Animal.Num;++K)if(Branch&(uint64(1)<<K)){
                        Animal.Link[K]=Candidate.Link[K];Animal.Landmark[K]=Animal.Point(K,Bind.Tip[K]);
                    }
                    Animal.Angular[Joint]*=.45;
                    Animal.RefreshExposure(S);B.Count=0;B.Shift=FVector::ZeroVector;B.Creature(S);++B.Generation;
                    ++Dynamics.ContactSteps;
                    return true;
                };
                if(Try(Face)||Try(Yield)||Try(-Face))return true;
                if(Recede){
                    const auto Away=(B.Centre()-A.Centre()).GetSafeNormal();
                    for(const auto& Way:{Away,-Away,FVector::UpVector,FVector::DownVector})
                        if(Try(Way))return true;
                }
            }
            return false;
        }
        static bool InspectPair(FBody* Actors,int32 Count,int32 I,int32 J,float Dt,FArc& One,FArc& Two,FBerth& Bank,FSchedule& Cache,bool Crowded)
        {
            auto& A=Actors[I];auto& B=Actors[J];
            FTouch Touch;
            Passage::FStops Stops;
            if(!One.Crosses(Two,FVector::ZeroVector,Touch,&Stops))return false;
            const double Time=Touch.Hit.When;
            if(A.Form==EForm::Animal&&B.Form==EForm::Boat&&A.State->Physics.InAir&&
                    A.State->Physics.Animal.Variant==1){
                auto Allowed=[&](const FBody& Moved){
                    FTouch Obstacle;
                    if(Bank.Against(Moved,FVector::ZeroVector,Obstacle))return false;
                    for(int32 H=0;H<Count;++H){
                        if(H==I)continue;
                        if(Intersects(Moved,Actors[H],FVector::ZeroVector,Obstacle)||!Room(Moved,Actors[H]))return false;
                    }
                    return true;
                };
                // Track both material points to the actual ends of the arc.
                // The ferry can roll under a claw even while its centre rests.
                const auto& Limb=One.Segment[Touch.Row];
                const auto& Rail=Two.Segment[Touch.Col];
                const auto Point=Limb.Pose(Time).InverseTransformPosition(Touch.Hit.At);
                const auto Mark=Rail.Pose(Time).InverseTransformPosition(Touch.Hit.At);
                const auto EndPoint=Limb.End.TransformPosition(Point);
                const auto ReturnStroke=Limb.Start.TransformPosition(Point)-EndPoint+
                    Rail.End.TransformPosition(Mark)-Rail.Start.TransformPosition(Mark);
                if(FreeHinge(A,B,Touch.First,Touch.Hit.At,Dt,Allowed,ReturnStroke,
                    Touch.Hit.Normal.GetSafeNormal()))return true;
            }
            auto& P=A.State->Physics;
            const double Share=JointShare(A,B,Touch.First);
            double Mass=Share;
            const auto Radial=(A.Centre()-B.Centre()).GetSafeNormal2D(1.e-8,FVector::RightVector);
            const auto& First=One.Segment[Touch.Row];
            const auto& Second=Two.Segment[Touch.Col];
            const auto Left=First.Pose(Time),Right=Second.Pose(Time);
            const auto StartA=First.Start.TransformPosition(Left.InverseTransformPosition(Touch.Hit.At));
            const auto StartB=Second.Start.TransformPosition(Right.InverseTransformPosition(Touch.Hit.At));
            const FVector Entry=(StartA-StartB)/FMath::Max(Time,1.e-8);
            const auto Travel=Entry.GetSafeNormal2D();
            auto Normal=Touch.Hit.Normal.GetSafeNormal2D();
            if((Normal|(Travel+Radial*.2))<0.)Normal=-Normal;
            // Reject a shift on the known obstructing link before testing
            // the whole moving skin. The shortcut never grants clearance.
            FBody L,R;
            L.Form=A.Form;L.Memo=A.Memo;L.Add(*First.Skin,Left,First.Id);
            R.Form=B.Form;R.Memo=B.Memo;R.Add(*Second.Skin,Right,Second.Id);
            FTouch TestPoint=Touch;TestPoint.Row=TestPoint.Col=0;
            const FContactPair Local{L,R,TestPoint,false};
            // A correction that clears one edge can undo a neighbour's
            // sweep even when all three final poses are disjoint. On a
            // revisit, lock the other paths as well as their endpoints.
            const auto Fits=[&](FVector End,double Fraction){
                const FVector Planar(End.X,End.Y,0.);
                const FVector StepA=Planar*Fraction,StepB=StepA-End;
                if(B.Form==EForm::Boat){
                    const auto Step=B.Centre()-B.State->Physics.PreviousHull.GetLocation()+StepB;
                    const double Budget=FerryTravel(B,Dt);
                    if(Step.SizeSquared2D()>Budget*Budget+1.e-10)return false;
                }
                if(!Bank.Allows(A,StepA)||!Bank.Allows(B,StepB))return false;
                FTouch Test;
                for(int32 H=0;H<Count;++H){
                    if(H==I||H==J)continue;
                    const auto& Other=Actors[H];
                    if(Intersects(A,Other,StepA,Test)||Intersects(B,Other,StepB,Test))return false;
                    if(!Crowded||!Near(A,Other))continue;
                    const auto& Third=Cache.Get(Other,H);
                    if(One.Crosses(Third,StepA,Test)||Two.Crosses(Third,StepB,Test))return false;
                }
                Mass=Fraction;
                return true;
            };
            const auto Safe=[&](FVector End){
                if(Stops.Reject(End)||Local.Overlap(End*Time))return false;
                FTouch Test;
                if(Intersects(A,B,End,Test)||One.Crosses(Two,End,Test,&Stops))return false;
                if(Fits(End,Share))return true;
                // The same relative translation can be shared differently
                // when a pilot is pinned between two hulls. Keep both
                // original budgets, including the vessel's travel limit.
                return Crowded&&(Fits(End,Share*.5)||Fits(End,(1.+Share)*.5)||Fits(End,0.)||Fits(End,1.));
            };
            const bool Carry=P.Motion.HeldPart>=0||B.State->Physics.Motion.HeldPart>=0;
            auto LimitJoint=[&](){
                if(A.Form!=EForm::Pilot||Carry)return false;
                const auto& Rig=Armour[A.State->FrameId]->Bones;
                if(!Rig.Side[Touch.First])return false;
                const auto Accept=[&](const FBody& Member,FVector Motion){
                    if(!Motion.IsNearlyZero())return false;
                    FTouch Block;
                    for(int32 H=0;H<Count;++H)if(H!=I&&H!=J&&Intersects(Member,Actors[H],FVector::ZeroVector,Block))return false;
                    FArc Changed;Changed.Trace(Member);
                    if(Changed.Crosses(Two,FVector::ZeroVector,Block))return false;
                    if(Crowded)for(int32 H=0;H<Count;++H){
                        if(H==I||H==J||!Near(Member,Actors[H]))continue;
                        if(Changed.Crosses(Cache.Get(Actors[H],H),FVector::ZeroVector,Block))return false;
                    }
                    return true;
                };
                A.Constrained=0;
                if(!BrakeArm(A,B,Touch,Dt,Accept))return false;
                ++P.Arrests;return true;
            };
            const double Cap=Dt*65.;
            FVector End=FVector::ZeroVector;
            for(double D:{.006,.018,.042,.092,.154,.25,.36,.51}){
                if(D>Cap)break;
                if(D==.154&&LimitJoint())return true;
                for(FVector N:{Radial,Normal,Travel,(Radial+Normal).GetSafeNormal2D(),-Normal,-Travel}){
                    if(!N.IsNearlyZero()&&Safe(N*D)){End=N*D;break;}
                }
                if(!End.IsNearlyZero())break;
            }
            if(End.IsNearlyZero()){
                for(double Angle:{43.,-43.,91.,-91.,119.,-119.,164.,-164.}){
                    auto N=Radial.RotateAngleAxis(Angle,FVector::UpVector);
                    if(Safe(N*Cap)){End=N*Cap;break;}
                }
            }
            // Find a small correction so a grazing hand does not send
            // the whole character farther than necessary.
            if(!End.IsNearlyZero()&&End.SizeSquared()>.008*.008){
                double Lo=0.,Hi=1.;
                for(int32 N=0;N<4&&End.Size()*(Hi-Lo)>.003;++N){
                    const double Alpha=(Lo+Hi)*.5;
                    if(Safe(End*Alpha))Hi=Alpha;
                    else Lo=Alpha;
                }
                End*=Hi;
            }
            // A glancing contact under the lip of a horn or jaw may have
            // no planar clearance. In water the swimmer can use its heave
            // instead of blocking both entire rigs for the recovery.
            if(End.IsNearlyZero()&&!Carry&&B.Form==EForm::Animal&&B.State->Physics.PassageLoad[int32(B.Form)]>.014f){
                auto& S=*B.State;auto& D=S.Physics;
                if(!D.InAir&&S.Move!=ELeviathan::Sunk&&B.Before){
                    const auto Vertical=[&](FVector Delta){
                        if(!Safe(Delta))return false;
                        const auto Dive=FVector(0.,0.,-Delta.Z);
                        const auto Planar=Delta+Dive;
                        const auto Stroke=Dive-Planar*(1.-Mass);
                        if(D.Depth+Stroke.Z>9.||D.Depth+Stroke.Z< -88.)return false;
                        if(Stroke.Z<0.){
                            auto K=D.Animal;
                            for(int32 Lnk=0;Lnk<K.Num;++Lnk)K.Link[Lnk]=OffsetPose(K.Link[Lnk],Stroke);
                            if(Carapace::KeelRoom(K,.07)<.008)return false;
                        }
                        A.Move(Planar*Mass,FVector::ZeroVector,Touch.Hit.At);
                        B.Move(Stroke,FVector::ZeroVector,Touch.Hit.At);
                        S.Foe.Z=D.Animal.Anchor.Z=0.;
                        D.Depth+=float(Stroke.Z);D.Animal.Altitude=D.Depth;
                        D.VerticalSpeed=FMath::Lerp(D.VerticalSpeed,float(Stroke.Z/Dt),.42f);
                        D.Animal.RefreshExposure(S);
                        ++P.ContactSteps;
                        return true;
                    };
                    const auto Lift=FVector::UpVector*(Entry.Z<0.?-1.:1.);
                    for(double Z:{.018,.046,.08,.14}){
                        if(Z>Dt*18.)break;
                        for(auto Bias:{FVector::ZeroVector,Radial,Normal,-Normal}){
                            if(Vertical((Lift+Bias)*Z)||Vertical((Bias-Lift)*Z))return true;
                        }
                    }
                }
            }
            if(End.IsNearlyZero()&&FacialClearance(Actors,Count,I,J,Dt,Touch,One,Two,Bank,Cache))return true;
            if(End.IsNearlyZero()){
                if(!Backstop(Actors,Count,I,J,Dt,Touch,Bank))return false;
                // A gauntlet under the crest can lock the last safe jaw pose.
                // Test from that safe pose only after repeated loaded stops.
                if(!Carry&&A.Form==EForm::Pilot&&B.Form==EForm::Animal&&A.Rewound&&
                   P.PassageLoad[0]>.052f&&!P.Line.Live&&B.State->Physics.PinnedParts()==0&&A.State->Playing()){
                    const auto& Anatomy=Armour[A.State->FrameId]->Bones;
                    const auto& Other=B.State->Physics.Animal;
                    const bool Jaw=A.State->FrameId==0&&Anatomy.Side[Touch.First]==0&&Other.Variant==1&&A.Shift.IsNearlyZero();
                    // A tooth can catch either shoulder plate as it slides over
                    // the crest. Unseat the passive neck after both have stopped.
                    static const FName LeftCap("CapP"),RightCap("CapS");
                    const bool Rim=A.State->FrameId==1&&Other.Variant==0&&P.Motion.GrabReach<.05f&&
                        (Anatomy.Id[Touch.First]==LeftCap||Anatomy.Id[Touch.First]==RightCap||
                         (A.State->Left==2&&Anatomy.Id[Touch.First]==FName("Hull")));
                    // If the crest wedges under a planted greave, the passive
                    // neck can slip clear without lifting the supporting boot.
                    static const FName LeftShin("LegP"),RightShin("LegS");
                    const bool Shin=A.State->FrameId==2&&Other.Variant==0&&P.Motion.GrabReach<.04f&&
                        (B.State->Move==ELeviathan::Exposed||(B.State->Move==ELeviathan::Plunge&&A.State->Left==2))&&
                        (Anatomy.Id[Touch.First]==LeftShin||Anatomy.Id[Touch.First]==RightShin);
                    if(!Jaw&&!Rim&&!Shin)return true;
                    auto& LeftPath=Cache.Get(A,I);auto& RightPath=Cache.Get(B,J);
                    FTouch LastTouch=Touch;
                    for(int32 U=0;U<LeftPath.Count;++U)if(LeftPath.Segment[U].Id==Touch.First){
                        for(int32 V=0;V<RightPath.Count;++V)if(RightPath.Segment[V].Id==Touch.Second){
                            LastTouch.Row=U;LastTouch.Col=V;
                            FacialClearance(Actors,Count,I,J,Dt,LastTouch,LeftPath,RightPath,Bank,Cache,true);
                            break;
                        }
                        break;
                    }
                }
                return true;
            }
            A.Move(End*Mass,FVector::ZeroVector,Touch.Hit.At);
            B.Move(-End*(1.-Mass),FVector::ZeroVector,Touch.Hit.At);
            ++P.ContactSteps;
            return true;
        }
        static void Inspect(FBody* Actors,int32 Count,float Dt,FBerth& Bank)
        {
            TIDE_METER(TransitPath);
            if(Dt<=0.f||Count<2)return;
            auto Schedule=MakeUnique<FSchedule>();
            for(int32 Pass=0;Pass<8;++Pass){
                bool Changed=false;
                for(int32 I=0;I<Count-1;++I)for(int32 J=I+1;J<Count;++J){
                    auto& A=Actors[I]; auto& B=Actors[J];
                    auto& Cache=*Schedule;
                    if(Cache.Tested[I][J]==A.Generation&&Cache.Tested[J][I]==B.Generation)continue;
                    Cache.Tested[I][J]=A.Generation;Cache.Tested[J][I]=B.Generation;
                    if(!Near(A,B))continue;
                    auto& One=Cache.Get(A,I);
                    auto& Two=Cache.Get(B,J);
                    Changed|=InspectPair(Actors,Count,I,J,Dt,One,Two,Bank,Cache,Pass>0&&Count>2);
                }
                if(!Changed)break;
            }
            for(int32 I=0;I<Count;++I){
                const auto& A=Actors[I];
                auto& Load=A.State->Physics.PassageLoad[int32(A.Form)];
                Load=FMath::Clamp(Load+(A.Snagged?Dt:-Dt*.8f),0.f,.18f);
            }
        }
        // Planar contact may rewind the vessel with a blocked wrist, even
        // if the previous island was able to slide. Restore free buoyancy
        // only where the complete ferry remains clear along the accepted arc.
        struct FBuoyantStep
        {
            FVector Position,Rate;
            float Yaw;
        };
        static void RecoverFerry(FBody* Bodies,int32 Count,const FBuoyantStep& Proposed)
        {
            auto& Hull=Bodies[Count-1];
            auto& S=*Hull.State;
            auto& P=S.Physics;
            if(!Hull.Rewound||S.Page!=EWatch::Battle||S.Shell<=0||!P.Seated)return;
            // Isolated contact can absorb a pair of 120 Hz oscillation
            // samples. Release a sustained clamp without chasing noise.
            constexpr int32 Id=int32(EForm::Boat);
            if(FMath::Max(P.PressureTime[Id],P.PassageLoad[Id])<.024f)return;
            const auto Try=[&](int32 Mask){
                const float Pitch=(Mask&1)?float(Proposed.Position.X):P.Pitch;
                const float Roll=(Mask&2)?float(Proposed.Position.Y):P.Roll;
                const float Level=(Mask&4)?float(Proposed.Position.Z):P.Heave;
                const float Heading=(Mask&8)?Proposed.Yaw:P.HullYaw;
                if(Pitch==P.Pitch&&Roll==P.Roll&&Level==P.Heave&&Heading==P.HullYaw)return false;
                FBody Test;
                Test.Form=EForm::Boat;
                Test.State=Hull.State;
                Test.Add(*Hull.Member[0].Surface,FTransform(FRotator(Pitch,Heading,Roll),{S.Boat.X,S.Boat.Y,Level}),0);
                for(int32 K=0;K<Count-1;++K){
                    FTouch Touch;
                    const auto& Other=Bodies[K];
                    if(Intersects(Other,Test,FVector::ZeroVector,Touch)||!Room(Other,Test))return false;
                }
                P.Pitch=Pitch;P.Roll=Roll;P.Heave=Level;P.HullYaw=Heading;
                P.Buoy.Pos={Pitch,Roll,Level};
                if(Mask&1)P.Buoy.Rate.X=Proposed.Rate.X;
                if(Mask&2)P.Buoy.Rate.Y=Proposed.Rate.Y;
                if(Mask&4)P.Buoy.Rate.Z=Proposed.Rate.Z;
                Hull.Count=0;Hull.Shift=FVector::ZeroVector;Hull.Ferry(S);
                ++Hull.Generation;
                return true;
            };
            // Keep the spring requests intact unless they move into the
            // obstruction. Never exchange a rudder slew for vertical energy.
            // Mask bits correspond to pitch, roll, heave, yaw respectively.
            for(int32 Mask:{15,7,4,3,8,1,2})if(Try(Mask))return;
        }
        // A clipped step must not advance again when the exact same state
        // is drawn. Keep the accepted pose as an ordinary stop while it is
        // on the limiter. The next RememberArms starts its next release step.
        static void FinishRelease(const FBody& Pilot)
        {
            auto& P=Pilot.State->Physics;
            auto Finish=[&](uint8& Key,bool Rack){
                if(!(Key&128u))return;
                const auto Last=PoseHands::LocalStop(P,Key,Rack);
                const int32 Id=int32(Key&127u)-1;
                Key=0;
                for(int32 M=0;M<Pilot.Count;++M){
                    const auto& Joint=Pilot.Member[M];
                    if(Joint.Id!=Id)continue;
                    const auto& Base=Rack?P.Machine.Elbow[0]:P.Machine.Chest;
                    const auto Rel=(Base.GetRotation().Inverse()*Joint.Pose.GetRotation()).GetNormalized().Rotator();
                    const auto Prev=Last.GetRotation().Rotator();
                    bool Limited;
                    if(Rack){
                        const auto Z=Base.InverseTransformPosition(Joint.Pose.GetLocation()+Pilot.Shift).Z;
                        Limited=FMath::Abs(Z-Last.GetLocation().Z)>=PoseHands::SlideStep(Pilot.State->FrameId)-.00001
                            || FMath::Abs(FRotator::NormalizeAxis(Rel.Yaw-Prev.Yaw))>=PoseHands::CoilStep-.00001;
                    }else{
                        Limited=FMath::Abs(Rel.Pitch-Prev.Pitch)>=PoseHands::ServoStep-.00001
                            || FMath::Abs(Rel.Roll-Prev.Roll)>=PoseHands::ServoStep-.00001;
                    }
                    if(Limited)Key=uint8(Id+1);
                    break;
                }
            };
            if(P.FollowNozzles)for(int32 K=0;K<4;++K)Finish(P.SeatedPitch[K],false);
            for(auto& Key:P.SeatedRack)Finish(Key,true);
        }
        static void Remember(FBody* Actors,int32 Count)
        {
            for(int32 I=0;I<Count;++I){
                auto& A=Actors[I];
                if(A.Form!=EForm::Pilot)continue;
                FinishRelease(A);
                auto& P=A.State->Physics;P.VisiblePrevious=0;
                // AdvanceDart can reel in the last slack before the arm
                // solver starts. Preserve the actual displayed drum angle.
                P.StartDrum=P.Line.PaidOut;
                // A returning hook rejoins this rig on its very last
                // substep. Its launch pose may be metres away from rest.
                if(P.Line.Live&&P.Line.Shoe.Set&&A.State->Left==0){
                    static const FName Dart("Bolt");
                    const int32 Id=Armour[A.State->FrameId]->Bones.Find(Dart);
                    if(Id>=0){
                        P.LastDisplay[Id]=P.Line.Shoe.Pose;
                        P.VisiblePrevious|=uint64(1)<<Id;
                    }
                }
                for(int32 K=0;K<2;++K){
                    P.ShroudPhase[K]=A.State->Engine.Phase[K];
                    P.AuxiliaryPhase[K]=A.State->Engine.Secondary[K];
                }
                for(int32 M=0;M<A.Count;++M){
                    auto& Link=A.Member[M];
                    // The launch substep contained a conservative closed
                    // saddle. Keep the released pose recorded just above.
                    if(P.VisiblePrevious&(uint64(1)<<Link.Id))continue;
                    P.LastDisplay[Link.Id]=OffsetPose(Link.Pose,A.Shift);
                    P.VisiblePrevious|=uint64(1)<<Link.Id;
                }
            }
        }
    }
