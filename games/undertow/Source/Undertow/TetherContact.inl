// Included inside Carapace. Resolve live equipment after the heavy hulls.
// A grapple has no authority to shove the ship or an unrelated combatant.
namespace Rigging
{
    using namespace Pressure;
    // Trial poses change within a recovery pass. Reuse only a yes/no sweep
    // on the very same shell with bit-identical local endpoints and radius.
    // Nearest contact points and normals still use the original full query.
    struct FLeadCards
    {
        static constexpr uint32 Capacity=8192;
        struct FCard {const FShell* Mesh;uint64 Values[7];};
        FCard Entry[Capacity];
        uint64 Present[Capacity/64]{},Blocked[Capacity/64]{};
        // Leave the data pages untouched until an entry is populated.
        FLeadCards(){}
        bool Test(const FMember& Part,const FVector& A,const FVector& B,double Width)
        {
            const auto P=Part.Pose.InverseTransformPosition(A);
            const auto Q=Part.Pose.InverseTransformPosition(B);
            const double Values[7]={P.X,P.Y,P.Z,Q.X,Q.Y,Q.Z,Width};
            uint64 Code[7];
            std::memcpy(Code,Values,sizeof(Code));
            uint64 Hash=uint64(Part.Id)+1;
            for(uint64 Word:Code)Hash=(Hash^Word)*1099511628211ULL;
            Hash^=Hash>>29;Hash*=0xff51afd7ed558ccdULL;Hash^=Hash>>33;
            const uint32 N=uint32(Hash)&(Capacity-1);
            const uint32 Page=N>>6;
            const uint64 Mask=uint64(1)<<(N&63);
            auto& Slot=Entry[N];
            if((Present[Page]&Mask)&&Slot.Mesh==Part.Surface&&
               std::memcmp(Slot.Values,Code,sizeof(Code))==0)return (Blocked[Page]&Mask)!=0;
            FBlow Touch;
            const double Limit=Touch.When;
            SweepRigid<true>(*Part.Surface,Part.Pose,Part.Pose,Part.Id,A,B,Width,Touch);
            Slot.Mesh=Part.Surface;
            std::memcpy(Slot.Values,Code,sizeof(Code));
            Present[Page]|=Mask;
            if(Touch.When<Limit){Blocked[Page]|=Mask;return true;}
            Blocked[Page]&=~Mask;
            return false;
        }
    };
    struct FDeck
    {
        FBody Bodies[7];
        int32 Count=0;
        uint64 Palm[3]{};
        int32 Refused=-1,Obstruction=-1;
        bool Exhaust=false,Unloading=false;
        bool LoadedByCrew[3]{};
        mutable TUniquePtr<FLeadCards> LeadCards;
        mutable int32 LeadCalls=0;
        int32 Lead(int32 Owner,FVector A,FVector B,double Width,FBlow& First,bool Any=false)const
        {
            TIDE_METER(Lead);
            const FVector Pad(Width+1.e-6);
            const FBounds Box{A.ComponentMin(B)-Pad,A.ComponentMax(B)+Pad};
            int32 Hit=-1;
            for(int32 I=0;I<Count;++I){
                const auto& Body=Bodies[I];
                if(!Body.Box.Overlaps(Box,FVector::ZeroVector))continue;
                const auto Limit=First.When;
                for(int32 K=0;K<Body.Count;++K){
                    const auto& Member=Body.Member[K];
                    if(I==Owner&&!(Palm[I]&(uint64(1)<<Member.Id)))continue;
                    if(!Member.Box.Overlaps(Box,FVector::ZeroVector))continue;
                    if(Any){
                        if(!LeadCards&&++LeadCalls==192)LeadCards=MakeUnique<FLeadCards>();
                        if(LeadCards){
                            if(LeadCards->Test(Member,A,B,Width))return I;
                            continue;
                        }
                    }
                    SweepRigid(*Member.Surface,Member.Pose,Member.Pose,Member.Id,A,B,Width,First);
                    if(Any&&First.When<Limit)return I;
                }
                if(First.When<Limit)Hit=I;
            }
            return Hit;
        }
        bool Bight(int32 Owner,FSteelLine& Line,const FVector& At,double Width)const
        {
            FVector Previous=Line.Exposed(0,At);
            for(int32 I=1;I<=FSteelLine::Links;++I){
                const FVector P=Line.Exposed(I,At);
                FBlow Impact;
                if(Lead(Owner,Previous,P,Width,Impact,true)>=0)return false;
                Previous=P;
            }
            return true;
        }

        // A fixed straight sleeve seats inside the fairlead. Only the first
        // segment is captive. Check the free side against the actual fitting,
        // including any secondary contact with its case after a reverse bend.
        static bool RimHit(const FMember& Part,int32 Rig,FVector A,FVector B,double Paid,double Span,double Width)
        {
            const auto D=B-A;
            const double Length=FMath::Max(1.e-9,D.Size());
            double Start=0.;
            const auto Stroke=[&](double End,double Radius){
                if(End<=Start)return false;
                const auto L=A+D*Start,R=A+D*End;
                Start=End;
                const FVector Pad(Radius+1.e-6);
                const FBounds Area{L.ComponentMin(R)-Pad,L.ComponentMax(R)+Pad};
                if(!Area.Overlaps(Part.Box,FVector::ZeroVector))return false;
                FBlow Touch;
                SweepRigid(*Part.Surface,Part.Pose,Part.Pose,Part.Id,L,R,Radius,Touch);
                return Touch.When<=1.;
            };
            // These conservative shells are just for the authored outlet.
            // All other contacts still use the complete cable envelope.
            if(Rig==1&&Span<1.95)return Stroke(1.,.323);
            if(Rig==1){
                // On shorter strokes the ferrule ends at .305 of the run.
                const double Joint=FMath::Min(.87,.305*Span);
                Paid+=.87-Joint;
                // A .388 m common ferrule, then the flare over 2.34 m.
                for(double Edge:{.87,1.2,1.6,2.,2.4,2.67}){
                    if(Edge>Paid&&Stroke(FMath::Min(1.,(Edge-Paid)/Length),.407+.184*(Edge-.87)))return true;
                }
            }else if(Rig==2){
                if(Span<3.518)return Stroke(1.,.31);
                // The first link is behind at least .79 m of narrow leader.
                if(Stroke(FMath::Min(1.,(.94-Paid)/Length),.32)||
                   Stroke(FMath::Min(1.,(1.18-Paid)/Length),.62)||
                   Stroke(FMath::Min(1.,(1.39-Paid)/Length),.74))return true;
            }
            return Stroke(1.,Width);
        }

        bool Route(int32 Owner,FSteelLine& Line,const FSteelLine::FShoe& Prior,const FVector& Socket,double Width,bool RestoreBoth=false)const
        {
            TIDE_METER(Route);
            auto& Shoe=Line.Shoe;
            Shoe.Rim=FVector::ZeroVector;
            Shoe.Bearing=2;
            // The tail of the bolt remains a rigid sleeve even if the tooth
            // turns past the line. Pay over its outer lip on side retrieval.
            const auto& Body=Bodies[Owner];
            const int32 Rig=Body.State->FrameId;
            if(Shoe.Span>1.95){
                const auto EyeAxis=Shoe.Pose.TransformVectorNoScale(FVector::UpVector);
                const double Heel=Rig==2?1.17:.96;
                const double ClearTail=FMath::Min(Heel,(Shoe.Span-1.95)*.75);
                if(FVector::Distance(Shoe.Out,Shoe.Eye)<ClearTail)Shoe.Out=Shoe.Eye+EyeAxis*ClearTail;
            }
            // Keep the first pass mouth and eye as candidate endpoints.
            // The recovery validates both fixed legs again below.
            if(!RestoreBoth&&!FreeLine(Owner,Line,Prior,Socket,Width))return false;
            if(Shoe.Span<.15)return true;
            static const FName Sleeve("Fairlead");
            const int32 At=Armour[Rig]->Bones.Find(Sleeve);
            const FMember* Part=nullptr;
            for(int32 I=0;I<Body.Count;++I)if(Body.Member[I].Id==At){Part=&Body.Member[I];break;}
            if(!Part)return !RestoreBoth;
            if(RestoreBoth){
                FBlow Tail;
                if(Lead(Owner,Shoe.Out,Shoe.Eye,Width,Tail,true)>=0)return false;
            }
            const auto LeadIn=Shoe.In-Shoe.Root;
            const auto Bore=LeadIn.GetSafeNormal(1.e-9,Part->Pose.TransformVectorNoScale(FVector::DownVector));
            constexpr int32 N=FSteelLine::Links;
            // A still-live bolt is absent from the pilot envelope once
            // it leaves the slide. Test the pose we are actually seating.
            static const FName Dart("Bolt");
            const int32 Index=Armour[Rig]->Bones.Find(Dart);
            if(Index<0)return false;
            const auto& Skin=Armour[Rig]->Link[Index];
            const auto& Box=Skin.Tree[0];
            const FVector Half=(FVector(Box.Hi)-FVector(Box.Lo))*.5;
            const FVector Center=Shoe.Pose.TransformPosition(FVector(Box.Lo)+Half);
            const FVector Bound(Half.Size());
            const FMember Jaw{&Skin,Shoe.Pose,{Center-Bound,Center+Bound},Index};
            const auto Aft=Shoe.Pose.TransformVectorNoScale(FVector::UpVector);
            const auto WireLength=[&](){
                if(Shoe.Span>=3.518||Rig==0)return Shoe.Span;
                double Sum=0.;
                auto Last=Shoe.Root;
                for(int32 J=1;J<=N;++J){
                    auto To=Line.Exposed(J,Socket);
                    Sum+=FVector::Distance(Last,To);Last=To;
                }
                return Sum;
            };
            auto Fits=[&](){
                const double Arc=WireLength();
                auto Prev=Shoe.In;
                double Travel=FVector::Distance(Shoe.Root,Prev);
                for(int32 I=2;I<=N;++I){
                    const auto Next=Line.Exposed(I,Socket);
                    if(RimHit(*Part,Rig,Prev,Next,Travel,Arc,Width))return false;
                    if(Travel<2.67)Travel+=FVector::Distance(Prev,Next);
                    Prev=Next;
                }
                // The attachment itself occupies the last .18m of the
                // tail socket. All free runs beyond the collar must clear it.
                if(Shoe.Span<=1.95)return true;
                Prev=Shoe.Out;
                Travel=FVector::Distance(Shoe.Eye,Prev);
                for(int32 I=N-2;I>=0;--I){
                    const auto Next=Line.Exposed(I,Socket);
                    if(FMath::Min((Prev-Shoe.Eye)|Aft,(Next-Shoe.Eye)|Aft)<=Width+.181){
                        // The first link on the tail side starts at the
                        // eye, while the last .79 m of the other end are bare.
                        const int32 Profile=Rig==2&&Arc>=3.518?0:Rig;
                        if(RimHit(Jaw,Profile,Prev,Next,Travel,Arc,Width))return false;
                    }
                    if(Travel<2.67)Travel+=FVector::Distance(Prev,Next);
                    Prev=Next;
                }
                return true;
            };
            // A straight run can be inside the guide at low payout.
            // Test only the emerging side against the lip in that case.
            if(Shoe.Bend.IsNearlyZero()&&Prior.Rim.IsNearlyZero()&&
                ((Shoe.Eye-Shoe.Root).GetSafeNormal()|Bore)>.93&&
                ((Shoe.Root-Shoe.Eye).GetSafeNormal()|Aft)>.91)return true;
            const auto Excess=[&](const FSteelLine::FShoe& Form){
                const auto Knot=FMath::Lerp(Form.In,Form.Out,double(Form.Guide-1)/(N-2))+Form.Bend;
                return Form.Rim.Size()+FVector::Distance(Form.In+Form.Rim,Knot)+
                    FVector::Distance(Knot,Form.Out)-FVector::Distance(Form.In,Form.Out);
            };
            const double Available=(Prior.Set?Excess(Prior):.0)+3.25;
            const bool Folded=Excess(Shoe)>Available;
            const bool Clear=!RestoreBoth&&!Folded&&Fits();
            if(Clear&&Prior.Rim.IsNearlyZero())return true;

            // A short, angled first payout can nominally leave the eye
            // tangent inside the flange. Move only the bend to the lip.
            if(!RestoreBoth&&!Clear&&LeadIn.Size()<.54&&(Bore|(Shoe.Out-Shoe.Root))>.54){
                const auto Before=Shoe;
                Shoe.In=Shoe.Root+Bore*.54;
                Shoe.Bend=FVector::ZeroVector;
                Shoe.Slack=0.;
                if(Fits()&&Bight(Owner,Line,Socket,Width))return true;
                Shoe=Before;
            }

            // One support belongs to the hull. When that point pulls the
            // cable sideways, add a second one on the outside of the guide.
            // Both supports are real chain vertices, with fixed root and eye.
            const auto Original=Shoe;
            const bool Bent=Shoe.Bend.SizeSquared()>.001;
            const int32 Guide=Bent?FMath::Max(3,Shoe.Guide):N-2;
            const auto Target=Bent?FMath::Lerp(Shoe.In,Shoe.Out,double(Shoe.Guide-1)/(N-2))+Shoe.Bend:
                FMath::Lerp(Shoe.In,Shoe.Out,double(Guide-1)/(N-2));
            const auto Side=Target-Shoe.Root;
            const auto Radial=(Side-Bore*(Side|Bore)).GetSafeNormal(1.e-9,Part->Pose.TransformVectorNoScale(FVector::RightVector));
            Shoe.Guide=Guide;
            Shoe.Slack=0.;
            auto Test=[&](FVector Mouth,FVector Bridge,FVector Knot){
                const auto Tail=Shoe.Out-Knot;
                const auto Middle=Knot-Bridge;
                const double Added=FVector::Distance(Mouth,Bridge)+Middle.Size()+Tail.Size()-FVector::Distance(Mouth,Shoe.Out);
                if(Added>Available)return false;
                const auto Centre=Bridge-Mouth;
                if(Centre.SizeSquared()<.0001)return false;
                const auto Intermediate=Middle.GetSafeNormal();
                if((Centre.GetSafeNormal()|Intermediate)<-.77||(Tail.GetSafeNormal()|Intermediate)<-.77)return false;
                const double Run=FVector::Distance(Shoe.Root,Mouth);
                if(Shoe.Span>1.95&&(Tail.GetSafeNormal()|Aft)>.78)return false;
                const double Arc=Run+Centre.Size()+Middle.Size()+Tail.Size()+FVector::Distance(Shoe.Out,Shoe.Eye);
                if(RimHit(*Part,Rig,Mouth,Bridge,Run,Arc,Width)||
                   RimHit(*Part,Rig,Bridge,Knot,Run+Centre.Size(),Arc,Width))return false;
                FBlow A,B,C,D;
                if(Lead(Owner,Shoe.Root,Mouth,Width,A,true)>=0||Lead(Owner,Mouth,Bridge,Width,B,true)>=0||
                   Lead(Owner,Bridge,Knot,Width,C,true)>=0||Lead(Owner,Knot,Shoe.Out,Width,D,true)>=0)return false;
                Shoe.In=Mouth;
                Shoe.Rim=Centre;
                // Place each bearing on the closest material station.
                // A long first run must not consume only one chain link.
                const double Rate=(N-2)/FMath::Max(.01,Centre.Size()+Middle.Size()+Tail.Size());
                Shoe.Bearing=FMath::Clamp(1+int32(Centre.Size()*Rate+.5),2,N-3);
                Shoe.Guide=FMath::Clamp(N-1-int32(Tail.Size()*Rate+.5),Shoe.Bearing+1,N-2);
                Shoe.Bend=Knot-FMath::Lerp(Mouth,Shoe.Out,double(Shoe.Guide-1)/(N-2));
                return Fits();
            };
            const auto Last=Prior.Rim;
            // Fit the previous two material supports before permitting a
            // change of topology. A straight shortcut can be clear at the
            // end of this tick yet pass through a horn during the tick.
            if(RestoreBoth){
                const auto Left=Prior.In+Last;
                const auto Right=FMath::Lerp(Prior.In,Prior.Out,double(Prior.Guide-1)/(N-2))+Prior.Bend;
                const auto Tension=[](FVector A,FVector B,FVector C){
                    return ((A-B).GetSafeNormal()+(C-B).GetSafeNormal()).GetClampedToMaxSize(1.);
                };
                const auto PullL=Tension(Original.In,Left,Right);
                const auto PullR=Tension(Left,Right,Original.Out);
                // A very short last leg can turn back on the terminal while
                // the long first run is still bearing on a plate. Use one of
                // the existing trials to roll the last bend with the eye.
                // Retain 1/32 of local slip and keep the far contact fixed.
                const double ReturnLength=double(Box.Hi.Z)-.18+1.2;
                const bool Rolling=Rig==1&&Count>1&&Bodies[1].Form==EForm::Pilot&&!Body.State->Linked&&
                    Prior.ClampPart<0&&Prior.Span>3.*ReturnLength&&
                    Prior.Rim.SizeSquared()>ReturnLength*ReturnLength&&Prior.Bend.SizeSquared()>1.54&&
                    (Right-Prior.Out).SizeSquared()<6.25;
                for(double Ease:{.36,.12,.0}){
                    if(Rolling&&Ease==.36){
                        if(Test(Original.In,Left,Right+(Shoe.Out-Prior.Out)*(31./32.)))return true;
                        continue;
                    }
                    if(Test(Original.In,Left+PullL*Ease,Right+PullR*Ease))return true;
                }
                // A paid-out leg can ride the flank between the two
                // bearing points. Advance those points in the contacting
                // triangle's material frame to let the hull move.
                if(!Body.State->Linked&&Prior.Rim.SizeSquared()>36.){
                    FBlow Hit;
                    int32 Wall=Lead(Owner,Original.In,Left,Width,Hit);
                    const bool FaceRun=Wall>=0;
                    if(Wall<0)Wall=Lead(Owner,Left,Right,Width,Hit);
                    if(Wall<0)Wall=Lead(Owner,Right,Shoe.Out,Width,Hit);
                    if(Wall>=0&&Bodies[Wall].Form==EForm::Animal){
                        const auto& Hull=Bodies[Wall];
                        for(int32 K=0;K<Hull.Count;++K){
                            const auto& Plate=Hull.Member[K];
                            if(Plate.Id!=Hit.Surface||!Transit::WasVisible(Hull,Plate.Id))continue;
                            const auto Before=Transit::Before(Hull,Plate.Id);
                            const auto Ride=[&](FVector Point){
                                const auto Drift=Plate.Pose.TransformPosition(Before.InverseTransformPosition(Point));
                                return (Drift-Point).GetClampedToMaxSize(1.87);
                            };
                            const auto Step=Ride(Hit.At);
                            const auto Normal=Hit.Normal.GetSafeNormal();
                            const auto Face=(Step|Normal)<0.?-Normal:Normal;
                            if(Test(Original.In,Left+Ride(Left),Right+Ride(Right))||
                               Test(Original.In,Left+Step+Face*.12,Right+Step+Face*.12))return true;
                            // The bore and the plate may be moving in opposite
                            // directions. At fraction u along the bearing the
                            // resulting step is (1-u)*mouthStep + u*rimStep.
                            if(((Original.In-Prior.In).SizeSquared()>.25)&&FaceRun&&Hit.When>.14&&Hit.When<.94){
                                const double U=Hit.When;
                                const auto Basis=Original.In-Prior.In;
                                const auto Drift=(Step-Basis*(1.-U))/U;
                                const auto NormalStep=Normal*(Drift|Normal);
                                if(Test(Original.In,Left+NormalStep.GetClampedToMaxSize(2.4),Right)||
                                   Test(Original.In,Left+Drift.GetClampedToMaxSize(2.4),Right))return true;
                            }
                            break;
                        }
                    }
                }
                return false;
            }
            const auto Easing=FMath::Lerp(Original.In,Target,FMath::Min(1.,double(Prior.Bearing-1)/(Guide-1)));
            if(!Last.IsNearlyZero()){
                const auto Relative=Original.In+Last;
                const auto Travel=Easing-Relative;
                if(!Clear||Travel.SizeSquared()>.35*.35){
                    auto SlideTo=Target;
                    // As the terminal passes the penultimate bearing, the
                    // straight shortcut can clear the hull long before the
                    // last two spans have followed. Roll the support at the
                    // eye while taking up the first one at its normal rate.
                    if(Clear&&Rig==1&&Count>1&&Bodies[1].Form==EForm::Pilot&&!Body.State->Linked&&
                            Prior.ClampPart<0&&Last.SizeSquared()>144.&&Travel.SizeSquared()>6.25&&
                            Prior.Bearing==N-3&&Prior.Guide==N-2&&Prior.Bend.SizeSquared()>1.54){
                        const auto Held=FMath::Lerp(Prior.In,Prior.Out,double(Prior.Guide-1)/(N-2))+Prior.Bend;
                        if((Prior.Out-Held).SizeSquared()<Width*Width)
                            SlideTo=Held+(Shoe.Out-Prior.Out)*(31./32.);
                    }
                    if(Test(Original.In,Relative+Travel.GetClampedToMaxSize(.35),SlideTo))return true;
                }
            }
            if(Clear){Shoe=Original;return true;}
            const auto Root=Original.In;
            const auto Axis=(Shoe.Out-Root).GetSafeNormal(1.e-8,Bore);
            const auto Lift=Original.Bend.GetSafeNormal(1.e-8,Radial);
            if(!Prior.Rim.IsNearlyZero()){
                const auto Held=FMath::Lerp(Prior.In,Prior.Out,double(Prior.Guide-1)/(N-2))+Prior.Bend;
                for(double Pull:{.25,.62,.0}){
                    const auto Aim=FMath::Lerp(Root,Shoe.Out,double(Prior.Guide-1)/(N-2));
                    if(Test(Root,Root+Prior.Rim,Held+(Aim-Held).GetClampedToMaxSize(Pull)))return true;
                }
            }
            // A long bight may scrape the lip at the first change of
            // winding angle. Keep its old contact, pay just enough over the
            // collar and shorten gradually before trying a smaller loop.
            if(Prior.Set&&Prior.Bend.SizeSquared()>20.){
                const auto Near=FMath::Lerp(Root,Shoe.Out,double(Prior.Guide-1)/(N-2));
                const auto Seat=FMath::Lerp(Prior.In,Prior.Out,double(Prior.Guide-1)/(N-2))+Prior.Bend;
                const auto Edge=(Prior.Bend-Bore*(Bore|Prior.Bend)).GetSafeNormal(1.e-8,Radial);
                const auto Shift=Near+Prior.Bend-Seat;
                for(double Ease:{.48,1.19,2.24,.0}){
                    const auto Knot=Seat+Shift*.5+(Near-Seat).GetClampedToMaxSize(Ease);
                    for(double D:{.82,1.47,2.51}){
                        const auto Centre=Shoe.Root+Bore*1.66+Edge*D;
                        if(Test(Root,Centre,Knot))return true;
                    }
                }
            }
            // A second moving surface can graze either span of the previous
            // support. Find it on that span before trying to switch sides.
            if(Prior.Set&&Prior.Bend.SizeSquared()>.01){
                const auto Offset=Prior.Bend-Axis*(Axis|Prior.Bend);
                const auto Station=FMath::Lerp(Root,Shoe.Out,double(Prior.Guide-1)/(N-2));
                const auto OldPoint=Station+Offset;
                FBlow OnLeft,OnRight;
                const bool Left=Lead(Owner,Root,OldPoint,Width,OnLeft)>=0;
                const bool Right=Lead(Owner,OldPoint,Shoe.Out,Width,OnRight)>=0;
                if(Left||Right){
                    // If a flank splits the old bend, keep its original side
                    // and split the turn across the two adjacent surfaces.
                    // Unequal heights are intentional: on the return side
                    // the strand is already descending into the hook.
                    const auto Chord=Shoe.Out-Root;
                    const double Loft=Offset.Size();
                    const auto Away=Offset.GetSafeNormal(1.e-8,Lift);
                    if(Loft>1.&&Chord.SizeSquared()>256.){
                        const double F=double(Prior.Guide-1)/(N-2);
                        const double Near=FMath::Clamp(F,.12,.40);
                        const double Far=FMath::Clamp(F,.60,.88);
                        for(double Rise:{.52,1.58,2.46,3.4}){
                            const auto Bow=Away*(Loft+Rise);
                            for(double PartHeight:{.4,.65,1.}){
                                if(Test(Root,Root+Chord*Near+Bow,Root+Chord*Far+Bow*PartHeight))return true;
                                if(PartHeight<1.&&Test(Root,Root+Chord*Near+Bow*PartHeight,Root+Chord*Far+Bow))return true;
                            }
                        }
                    }
                    const auto Break=[&](const FVector& A,const FVector& B,const FBlow& Hit,double Reach){
                        const auto Along=(B-A).GetSafeNormal(1.e-8,Axis);
                        const auto Outside=(Hit.Normal-Along*(Along|Hit.Normal)).GetSafeNormal(1.e-8,Lift);
                        return FMath::Lerp(A,B,FMath::Clamp(Hit.When,.04,.96))+Outside*Reach;
                    };
                    for(double Reach:{.23,.63,1.21,2.1,3.05}){
                        const auto L=Left?Break(Root,OldPoint,OnLeft,Reach):OldPoint;
                        const auto R=Right?Break(OldPoint,Shoe.Out,OnRight,Reach):OldPoint;
                        if(Test(Root,L,R))return true;
                        if(Left&&!Right&&Test(Root,L,R+Lift*Reach))return true;
                        if(Right&&!Left&&Test(Root,L+Lift*Reach,R))return true;
                    }
                }
            }
            // Reuse the real plate contact, but clear the guide first.
            for(double Ahead:{1.52,1.86})for(double Angle:{.0,29.,-29.}){
                const auto Direction=Radial.RotateAngleAxis(Angle,Bore);
                if(Test(Root,Shoe.Root+Bore*Ahead+Direction*(1.72+Width),Target))return true;
            }
            // When a short lead is trapped, one contact can require a
            // huge lateral excursion. Two nearby contacts keep the wire
            // on this side of the obstacle within the live feed budget.
            const auto Strand=Shoe.Out-Root;
            const auto Support=Lift-Axis*(Lift|Axis);
            const auto Lateral=Support.GetSafeNormal(1.e-8,Radial);
            for(double Distance:{1.12,2.42,3.66,5.2,7.8}){
                const double Bias=FMath::Min(.26,Distance/FMath::Max(1.,Strand.Size()));
                for(double Swing:{.0,36.,-36.,90.,-90.,180.}){
                    const auto Drift=Lateral.RotateAngleAxis(Swing,Axis)*Distance;
                    const auto Corner=Root+Strand*Bias+Drift;
                    const auto Far=Shoe.Out-Strand*Bias+Drift;
                    if(Test(Root,Corner,Far))return true;
                }
            }
            Shoe=Original;
            return false;
        }

        // Check a bridge between two supported spans using equal fractions
        // of exposed length. A change of chain index is not a physical jump.
        bool ClearsEdge(int32 Owner,const FSteelLine::FShoe& Prior,const FSteelLine::FShoe& Next,double Width,bool Final=false,bool Swept=false)const
        {
            TIDE_METER(ClipEdge);
            if(!Prior.Set||Prior.Span<=.15||Next.Span<=.15)return true;
            // Follow the visible catenary, including slack and the sliding
            // sleeve. Match the same fraction of deployed length as it pays.
            static constexpr int32 Stations=4*FSteelLine::Links;
            const FVector Margin(Width+.0002);
            FBounds Limits{Prior.Root,Prior.Root};
            struct FRun{
                FVector Point[Stations+1];
                void Trace(const FSteelLine::FShoe& Foot,FBounds& Range){
                    constexpr int32 Num=FSteelLine::Links;
                    FVector At[Num+1];
                    double D[Num+1]{};
                    for(int32 K=0;K<=Num;++K){
                        At[K]=FSteelLine::Along(Foot,K);
                        Range.Low=Range.Low.ComponentMin(At[K]);
                        Range.High=Range.High.ComponentMax(At[K]);
                        if(K>0)D[K]=D[K-1]+FVector::Distance(At[K-1],At[K]);
                    }
                    int32 H=1;
                    for(int32 N=0;N<=Stations;++N){
                        const double S=D[Num]*N/Stations;
                        while(H<Num&&D[H]<S)++H;
                        Point[N]=FMath::Lerp(At[H-1],At[H],FMath::Clamp((S-D[H-1])/FMath::Max(1.e-7,D[H]-D[H-1]),0.,1.));
                    }
                }
            };
            FRun Past,Future;
            Past.Trace(Prior,Limits);Future.Trace(Next,Limits);
            FBounds Points[Stations+1];
            for(int32 N=0;N<=Stations;++N){
                const auto& A=Past.Point[N];const auto& B=Future.Point[N];
                // A disappearing support must not drag the bight across
                // the bay in one tick. Match the maximum hardware travel.
                if(Final&&(A-B).SizeSquared()>5.95*5.95)return false;
                Points[N]={A.ComponentMin(B),A.ComponentMax(B)};
            }
            if(Swept)return true;
            for(int32 B=0;B<Count;++B){
                const auto& Unit=Bodies[B];
                for(int32 J=0;J<Unit.Count;++J){
                    const auto& Section=Unit.Member[J];
                    if(B==Owner&&!(Palm[B]&(uint64(1)<<Section.Id)))continue;
                    if(!Transit::WasVisible(Unit,Section.Id))continue;
                    Transit::Passage::FStroke Arm;
                    Arm.Init(Section.Surface,Section.Id,Transit::Before(Unit,Section.Id),Section.Pose);
                    const FBounds Safety{Arm.Bound.Low-Margin,Arm.Bound.High+Margin};
                    if(!Limits.Overlaps(Safety,FVector::ZeroVector))continue;
                    for(int32 N=0;N<=Stations;++N){
                        if(!Points[N].Overlaps(Safety,FVector::ZeroVector))continue;
                        const auto& Start=Past.Point[N];const auto& End=Future.Point[N];
                        FBlow Crossing;
                        SweepRigid(*Arm.Skin,Arm.Start,Arm.End,Arm.Id,Start,End,Width,Crossing);
                        if(Crossing.When<=1.)return false;
                    }
                }
            }
            return true;
        }

        bool FreeLine(int32 Owner,FSteelLine& Line,const FSteelLine::FShoe& Prior,const FVector& Socket,double Width)const
        {
            TIDE_METER(FreeLine);
            auto& Shoe=Line.Shoe;
            Shoe.Bend=FVector::ZeroVector;
            if(Shoe.Span<.15)return true;
            FBlow Mouth,Heel;
            if(Lead(Owner,Shoe.Out,Shoe.Eye,Width,Heel,true)>=0)return false;
            if(Lead(Owner,Shoe.Root,Shoe.In,Width,Mouth)>=0){
                // When a hull skims the lead, pay around the lip instead of
                // insisting on a straight run through the moving obstacle.
                // The bore projects .41 m beyond the wire's fixed root.
                const auto Feed=Shoe.In-Shoe.Root;
                constexpr double Lip=.54;
                if(Feed.Size()*Mouth.When<=Lip)return false;
                Shoe.In=Shoe.Root+Feed.GetSafeNormal()*Lip;
                FBlow Rim;
                if(Lead(Owner,Shoe.Root,Shoe.In,Width,Rim,true)>=0)return false;
            }
            const FVector Root=Shoe.In,End=Shoe.Out;
            const FVector Axis=(End-Root).GetSafeNormal(1.e-12,FVector::UpVector);
            const auto Across=[&](FVector V){return (V-Axis*(Axis|V));};
            const auto Fit=[&](int32 Guide,FVector Offset){
                Shoe.Guide=Guide;Shoe.Bend=Offset;
                const auto Point=FMath::Lerp(Root,End,double(Guide-1)/(FSteelLine::Links-2))+Offset;
                FBlow A,B;
                Shoe.Slack=0.;
                return Lead(Owner,Root,Point,Width,A,true)<0&&Lead(Owner,Point,End,Width,B,true)<0&&
                    (!Prior.Rim.IsNearlyZero()||ClearsEdge(Owner,Prior,Shoe,Width));
            };
            // Ease the wire off the supporting edge once it clears the skin.
            const auto Old=Prior.Set?Across(Prior.Bend):FVector::ZeroVector;
            const double Previous=Old.Size();
            FBlow Stop;
            if(Previous>.055){
                auto Release=[&](FVector Proposal){
                    if(!Fit(Prior.Guide,Proposal))return false;
                    Shoe.Slack=0.;return true;
                };
                if(Release(Old*FMath::Max(0.,1.-.41/Previous)))return true;
                if(Previous>1.24){
                    // A withdrawing claw can block the former deflection
                    // even after the direct path is clear. Ease the bight
                    // sideways over its rim instead of flipping the line.
                    const auto Cross=(Axis^Old).GetSafeNormal();
                    for(double D:{.48,.92,1.54,2.1}){
                        const auto Closer=Old*FMath::Max(0.,1.-D/Previous);
                        if(Release(Closer+Cross*D)||Release(Closer-Cross*D)||Release(Closer))return true;
                    }
                }
            }
            if(Lead(Owner,Root,End,Width,Stop)<0){
                if(Previous>1.24&&Prior.Rim.IsNearlyZero()){
                    // Clear space on the direct chord does not guarantee
                    // that the bight can cross a rib to reach it. Keep
                    // the former winding side as the rib moves through.
                    const auto Contact=Old/Previous;
                    const auto AcrossEdge=(Axis^Contact).GetSafeNormal();
                    for(double Offset:{-.16,.0,.28,.62,1.16,1.62}){
                        const auto Stay=Old+Contact*Offset;
                        for(double Slide:{.0,.36,-.36,.82,-.82,1.37,-1.37}){
                            if(Fit(Prior.Guide,Stay+AcrossEdge*Slide)){
                                Shoe.Slack=0.;return true;
                            }
                        }
                    }
                }
                Shoe.Bend=FVector::ZeroVector;
                if(Shoe.Slack>0.&&!Bight(Owner,Line,Socket,Width)){
                    Shoe.Slack*=.40;
                    if(!Bight(Owner,Line,Socket,Width))Shoe.Slack=0.;
                }
            }else{
                Shoe.Slack=0.;
                const int32 Last=FSteelLine::Links;
                const int32 Knot=FMath::Clamp(1+int32(Stop.When*(Last-2)+.5),2,Last-2);
                const auto Side=Across(Stop.Normal).GetSafeNormal(1.e-8,
                    (Axis^FVector::UpVector).GetSafeNormal(1.e-8,FVector::RightVector));
                const auto Lift=(Axis^Side).GetSafeNormal();
                const auto Bias=Old.GetSafeNormal(1.e-8,Side);
                if(Previous>.055){
                    if(Fit(Prior.Guide,Old))return true;
                    // A moving contact may pass from one link to the
                    // next. Try sliding the bight before changing its side.
                    const int32 Move=Knot>Prior.Guide?1:-1;
                    const int32 Back=FMath::Clamp(Prior.Guide-Move,2,Last-2);
                    const int32 Forward=FMath::Clamp(Prior.Guide+Move,2,Last-2);
                    for(double D:{.17,.43,.97,1.84,2.74,3.64}){
                        for(int32 J:{Prior.Guide,Forward,Back})for(FVector Dir:{Side,Bias,Lift,-Lift,-Side})
                            if(Fit(J,Old+Dir*D))return true;
                    }
                }
                for(double D:{.14,.36,.74,1.36,2.43,4.26,6.8,10.5,15.5,22.,31.}){
                    for(FVector Dir:{Bias,Side,Lift,-Lift,-Side,(Side+Lift)*.707,(Side-Lift)*.707}){
                        if(Fit(Knot,Dir*D))return true;
                    }
                }
                Shoe.Bend=FVector::ZeroVector;
                return false;
            }
            return true;
        }
        void Seat(int32 Owner,FSounding& Pilot,float Dt)
        {
            TIDE_METER(Seat);
            auto& P=Pilot.Physics;
            auto& Line=P.Line;
            auto& Shoe=Line.Shoe;
            const auto Prior=Shoe;
            Shoe.Set=false;
            Shoe.Docked=false;
            Shoe.ClampPart=-1;
            if(!Line.Live||Pilot.Left!=0)return;
            const auto Socket=P.Machine.Socket;
            const auto& Gear=*Armour[Pilot.FrameId];
            // Crossing the chassis while punching can pin the exposed
            // steel on the other arm. Use every displayed link; only the
            // two mating surfaces have their own, tapered route checks.
            static const FName HawseEye("Bolt"),HawseBody("Fairlead");
            for(int32 K=0;K<Bodies[Owner].Count;++K){
                const int32 At=Bodies[Owner].Member[K].Id;
                if(At<0||At>=64)continue;
                const auto Part=Gear.Bones.Id[At];
                if(Part!=HawseEye&&Part!=HawseBody)Palm[Owner]|=uint64(1)<<At;
            }
            static const FName Name("Bolt");
            const int32 Dart=Gear.Bones.Find(Name);
            if(Dart<0)return;
            const auto& Shape=Gear.Link[Dart];
            static const FName Fairlead("Fairlead");
            const int32 Guide=Gear.Bones.Find(Fairlead);
            Shoe.Root=Socket;
            for(int32 K=0;K<Bodies[Owner].Count;++K){
                const auto& Member=Bodies[Owner].Member[K];
                if(Member.Id==Guide){Shoe.Root=Member.Pose.TransformPosition({0.,0.,-.24});break;}
            }
            int32 Target=-1;
            if(Pilot.Linked&&Line.Link>=0){
                for(int32 I=0;I<Count;++I){
                    const auto& B=Bodies[I];
                    if(B.Form==EForm::Animal&&B.State->BeastId==Pilot.BeastId&&Line.Link<B.Count){
                        Target=I;
                        // A constraint on the wrist, tail, or ship may have
                        // moved the anchor after the winch accepted its load.
                        const auto Anchor=B.Member[Line.Link].Pose.TransformPosition(Line.Grip);
                        Line.Hook=Line.Node[FSteelLine::Links]=Anchor;
                        break;
                    }
                }
            }
            const auto Delta=Line.Hook-Socket;
            // A moving guide can overtake the free end. Keep solving the
            // rigid head even when the nominal point is already at rest.
            const double Length=FMath::Max(.051,Delta.Size());
            const FVector Axis=Delta.GetSafeNormal(1.e-10,P.Machine.Bore.GetSafeNormal(1.e-10,FVector::DownVector));
            const auto Arm=P.Machine.Elbow[0].GetRotation();
            const FVector Bore=P.Machine.Bore.GetSafeNormal(1.e-8,Axis);
            const auto Rotation=(FQuat::FindBetweenNormals(Bore,Axis)*Arm).GetNormalized();
            const double Nose=1.2;
            const double Rear=double(Shape.Tree[0].Hi.Z)-.18+Nose;
            FTouch Touch;
            int32 Impact=-1;
            FBody Weight;
            Weight.State=&Pilot;
            Weight.Form=EForm::Pilot;
            const double Radius=Pilot.FrameId==1?.79:Pilot.FrameId==2?.96:.43;
            auto Place=[&](double Front){
                if(Front>=Rear)return FTransform(Rotation,Socket+Axis*(Front-Nose));
                // The shank rides in the fairlead until the eye clears it.
                const double Allow=FMath::SmoothStep(.0,Rear,Front);
                const auto Q=FQuat::Slerp(Arm,Rotation,Allow).GetNormalized();
                const auto Dir=Q.RotateVector(FVector::DownVector);
                return FTransform(Q,Socket+Dir*(Front-Nose));
            };
            // The tail and its receiving gland share an intentional seat.
            // Never exempt the wrist, knuckles, or the drum from a moving dart.
            auto InsideSocket=[&](const FTransform& Pose){
                const FVector Tip=Pose.TransformPosition({0.,0.,-Nose})-Socket;
                const double Along=Tip|Bore;
                return Along>=-.003 && (Tip-Bore*Along).SizeSquared()<.26*.26 &&
                    (Pose.TransformVectorNoScale(FVector::DownVector)|Bore)>.998;
            };
            auto SelfCut=[&](const FTransform& Pose){
                const auto& Body=Bodies[Owner];
                if(!Weight.Box.Overlaps(Body.Box,FVector::ZeroVector))return false;
                for(int32 K=0;K<Body.Count;++K){
                    const auto& Part=Body.Member[K];
                    if(Part.Id==Dart||!Weight.Box.Overlaps(Part.Box,FVector::ZeroVector))continue;
                    if(Part.Id==Guide&&InsideSocket(Pose))continue;
                    FBlow Own;
                    if(Pairs::Cross(Shape,Pose,*Part.Surface,Part.Pose,Part.Id,Own)){
                        Touch.Second=Part.Id;Touch.Col=K;Touch.Hit=Own;
                        return true;
                    }
                }
                return false;
            };
            auto Collides=[&](const FTransform& Pose){
                Weight.Count=0;
                Weight.Add(Shape,Pose,Dart);
                if(SelfCut(Pose)){Impact=Owner;return true;}
                for(int32 J=0;J<Count;++J)if(J!=Owner&&Intersects(Weight,Bodies[J],FVector::ZeroVector,Touch)){
                    Impact=J;return true;
                }
                return false;
            };
            auto Across=[&](const FTransform& Pose,bool Probe){
            TIDE_METER(Across);
                using namespace Transit::Passage;
                const bool FromGuide=!Prior.Set;
                if(!P.Seated|| (FromGuide&&!Transit::WasVisible(Bodies[Owner],Dart)))return false;
                FStroke L;
                L.Init(&Shape,Dart,FromGuide?Transit::Before(Bodies[Owner],Dart):Prior.Pose,Pose);
                for(int32 J=0;J<Count;++J){

                    const auto& Body=Bodies[J];
                    for(int32 K=0;K<Body.Count;++K){
                        const auto& Member=Body.Member[K];
                        if(J==Owner&&(Member.Id==Dart||(Member.Id==Guide&&InsideSocket(Pose))))continue;
                        if(!Transit::WasVisible(Body,Member.Id))continue;
                        FStroke R;
                        R.Init(Member.Surface,Member.Id,Transit::Before(Body,Member.Id),Member.Pose);
                        if(!L.Bound.Overlaps(R.Bound,FVector::ZeroVector))continue;
                        FBlow Path;
                        if(Probe&&FTrialPaths::Reject(L,R))return true;
                        if(FTrialPaths::Test(L,R,Path)){
                            Touch.Col=K;Touch.Second=Member.Id;Touch.Hit=Path;
                            const auto At=R.Pose(Path.When);
                            Touch.Hit.At=Member.Pose.TransformPosition(At.InverseTransformPosition(Path.At));
                            Impact=J;return true;
                        }
                    }
                }
                return false;
            };
            auto Barred=[&](const FTransform& Pose,bool Probe=false){return Collides(Pose)||Across(Pose,Probe);};
            auto Cuts=[&](double Front,bool Probe=false){return Barred(Place(Front),Probe);};
            // Once the teeth seat, an unimpeded head moves with the struck
            // plate. Re-aiming the jaws every tick can lever the rear of a
            // rigid hook through a second fin as its host turns.
            const bool Braced=Prior.Set&&Prior.Span>6.&&(Prior.Bend.SizeSquared()>=1.54||
                (Prior.Rim.SizeSquared()>=1.54&&(!Pilot.Linked||
                  (Count>1&&Bodies[1].Form==EForm::Pilot&&Prior.ClampId==Pilot.BeastId&&Prior.ClampPart>=0))));
            int32 Retried=0;
            auto Fit=[&](const FTransform& Pose){
#if WITH_EDITOR
                if(auto* Meter=FContactClock::Current())++Meter->Tested;
#endif
                ++Retried;
                Shoe.Set=true;
                Shoe.Pose=Pose;
                Shoe.Eye=Pose.TransformPosition({0.,0.,Rear-Nose});
                Shoe.Span=FVector::Distance(Shoe.Root,Shoe.Eye);
                const auto Strand=Shoe.Eye-Shoe.Root;
                const double Outward=Strand|Bore;
                // While the shank is parked, the attachment is inside the
                // gland. Only the wire outside the receiver pays overboard.
                if(Outward<=0.&&(Strand-Bore*Outward).SizeSquared()<.56*.56)Shoe.Span=0.;
                Shoe.Slide=Length-((Pose.TransformPosition({0.,0.,-Nose})-Socket)|Axis);
                constexpr int32 N=FSteelLine::Links;
                const double Step=.96;
                const FVector Shank=Pose.TransformVectorNoScale(FVector::DownVector);
                Shoe.In=Shoe.Root+Bore*FMath::Clamp(.28*Outward,FMath::Min(Shoe.Span*.08,.07),Step);
                Shoe.Out=Shoe.Eye-Shank*FMath::Clamp(.22*(Shank|Strand),FMath::Min(Shoe.Span*.08,.07),Step);
                const auto Travel=Shoe.Out-Shoe.In;
                const auto Course=Travel.GetSafeNormal(1.e-12,Axis);
                // Verlet nodes carry inertia, but pressure on a paying drum
                // can momentarily bunch them along its axis. Preserve only
                // their lateral deflection between the two rigid guides.
                for(int32 I=2;I<N-1;++I){
                    const double U=double(I-1)/(N-2);
                    const auto Lateral=[&](FVector V){return V-Course*(V|Course);};
                    const auto Offset=[&](int32 J){return Line.Node[J]-FMath::Lerp(Socket,Line.Hook,double(J)/N);};
                    const double Distance=FMath::Min(U,1.-U)*Travel.Size();
                    const auto Aim=Lateral((Offset(I-1)+Offset(I)*2.+Offset(I+1))*.25);
                    const auto Old=Prior.Set?Lateral(Prior.Sway[I]):FVector::ZeroVector;
                    const auto Change=(Aim-Old).GetClampedToMaxSize(1.15)*FMath::Min(1.,Dt*35.);
                    Shoe.Sway[I]=(Old+Change).GetClampedToMaxSize(.39*Distance);
                }
                // A loaded steel lay cannot sustain the alternating bends
                // of a mass-only chain. Diffuse local curvature symmetrically,
                // retaining the longer travelling waves on an unloaded span.
                for(int32 K=0;K<4;++K){
                    FVector Past=FVector::ZeroVector;
                    for(int32 I=2;I<N-1;++I){
                        const auto Here=Shoe.Sway[I];
                        Shoe.Sway[I]=(Past+Here*2.+Shoe.Sway[I+1])*.25;
                        Past=Here;
                    }
                }
                const double Tension=FMath::Max(FMath::SmoothStep(.045,.58,double(Line.Load)),
                    FMath::SmoothStep(.12,1.18,Length-double(Line.Length)));
                const double Free=FMath::Min(1.,Shoe.Span/Length)*(1.-.985*Tension);
                const double Previously=Prior.Set?Prior.Slack:Free;
                Shoe.Slack=FMath::Clamp(Free,FMath::Max(0.,Previously-9.6*Dt),FMath::Min(1.,Previously+3.6*Dt));
                // A short, folded return can still bear on both edges.
                // Above half a span of lateral deflection, seat those two
                // supports before asking the bend to straighten in one tick.
                const bool TightTurn=Prior.Span<2.*Rear&&!Prior.Rim.IsNearlyZero()&&
                    Prior.Bend.SizeSquared()+Prior.Rim.SizeSquared()>.25*Prior.Span*Prior.Span;
                // The outer bearing can remain loaded even after its
                // second deflection has straightened during take-up.
                if(Unloading&&Braced&&!Pilot.Linked&&Prior.ClampPart<0&&
                        (TightTurn||(Prior.Span<3.*Rear&&Prior.Bend.IsNearlyZero())||
                        (Pilot.FrameId==1&&Count>1&&Bodies[1].Form==EForm::Pilot&&Prior.LoadedTurn(Rear,Line.PaidOut)))){
                    const auto Fresh=Shoe;
                    if(Route(Owner,Line,Prior,Socket,Radius,true)&&
                            ClearsEdge(Owner,Prior,Shoe,Radius,true))return true;
                    Shoe=Fresh;
                }
                const bool Routed=Route(Owner,Line,Prior,Socket,Radius);
                if(Routed){
                    // Single, supported spans were tested while fitting their knot.
                    // Recheck a straightened span or a second moving support.
                    const bool Checked=Prior.Rim.IsNearlyZero()&&Shoe.Rim.IsNearlyZero()&&!Shoe.Bend.IsNearlyZero();
                    if(Shoe.Span<.15||ClearsEdge(Owner,Prior,Shoe,Radius,true,Checked))return true;
                    // A two-contact trial can also shift its supporting
                    // edge through the hull. Recover the original kinks
                    // before asking any of the neighbouring bodies to stop.
                    if(!Shoe.Rim.IsNearlyZero()&&(!Pilot.Linked||Prior.Bearing>2))return false;
                }
                return Prior.Set&&Prior.Span>3.*Rear&&Prior.Bend.SizeSquared()>.01&&(Prior.Rim.SizeSquared()>1.54||(Unloading&&!Pilot.Linked&&!Prior.Rim.IsNearlyZero()&&Prior.Bend.SizeSquared()>36.))&&
                    Route(Owner,Line,Prior,Socket,Radius,true)&&ClearsEdge(Owner,Prior,Shoe,Radius,true);
            };
            auto Clamp=[&](int32 Bone){
                const auto& Link=Bodies[Target].Member[Bone].Pose;
                Shoe.ClampPart=Bone;Shoe.ClampId=Pilot.BeastId;
                Shoe.Local=FTransform((Link.GetRotation().Inverse()*Shoe.Pose.GetRotation()).GetNormalized(),
                    Link.InverseTransformPosition(Shoe.Pose.GetLocation()));
            };
            // If the established span is pinched, work from its actual
            // obstruction before trying unrelated head poses. The ordinary
            // seating path remains available after the bodies have yielded.
            auto Trapped=[&](){
                if(Exhaust||!Prior.Set||Prior.Span<=6.||Prior.Bend.SizeSquared()<1.54)return false;
                const auto Knee=FMath::Lerp(Prior.In,Prior.Out,double(Prior.Guide-1)/(FSteelLine::Links-2))+Prior.Bend;
                auto From=Prior.Root;
                for(const auto& To:{Prior.In,Prior.In+Prior.Rim,Knee,Prior.Out,Prior.Eye}){
                    if((From-To).SizeSquared()<1.e-8)continue;
                    FBlow Hit;
                    const int32 Block=Lead(Owner,From,To,Radius,Hit);
                    From=To;
                    if(Block<0||Block==Owner)continue;
                    Obstruction=Block;Refused=Owner;return true;
                }
                // A closing shank can be pinched at the same instant as
                // the cable. Report its actual swept contact as well.
                if(!Pilot.Linked&&Prior.ClampPart<0&&Prior.Span<2.*Rear&&!Prior.Rim.IsNearlyZero()&&
                        Barred(Prior.Pose)&&Impact>=0&&Impact!=Owner){
                    Obstruction=Impact;Refused=Owner;return true;
                }
                return false;
            };
            // While paying back, translate along the last segment and feed
            // the shank into its guide before winding up the remaining slack.
            if(!Pilot.Linked&&Prior.Set){
                const auto Old=Prior.Pose.GetRotation();
                const auto Front=Prior.Pose.TransformPosition({0.,0.,-Nose});
                const auto LastAxis=Old.RotateVector(FVector::DownVector);
                const bool Lift=Prior.ClampPart>=0;
                const auto Elbow=FMath::Lerp(Prior.In,Prior.Out,double(Prior.Guide-1)/(FSteelLine::Links-2))+Prior.Bend;
                const auto LeadTo=Prior.Bend.Size()>.046?Elbow:Socket;
                const auto Pull=(LeadTo-Front).GetSafeNormal(1.e-8,-Axis);
                const double Pay=FMath::Min(FVector::Distance(Socket,Front),288.*double(Dt));
                const auto Aim=Place(Length).GetRotation();
                const auto Q=FQuat::Slerp(Old,Aim,FMath::Min(1.,.098/FMath::Max(.0001,Old.AngularDistance(Aim)))).GetNormalized();
                auto Back=[&](FVector Displacement,FQuat Turn){
                    if(Braced&&!Exhaust&&Retried>=(Unloading&&Prior.Rim.IsNearlyZero()&&Prior.Span<1.82*Rear?7:Unloading?4:2))return false;
                    const FTransform Goal(Turn,Front+Displacement+Turn.RotateVector(FVector::UpVector)*Nose);
                    if(Barred(Goal)||!Fit(Goal))return false;
                    Line.Link=-1;
                    Line.Hook=Line.Node[FSteelLine::Links]=Front+Displacement;
                    // Remember a valid approach on the accepted, loaded
                    // wrist. The next requested wrist may be pushed back
                    // by an entirely different surface before it is drawn.
                    Shoe.Docked=FVector::Distance(Socket,Line.Hook)<2.32&&Turn.AngularDistance(Arm)<.10;
                    Shoe.Slide=0.;
                    return true;
                };
                if(Braced&&!Exhaust&&Prior.Span>=3.*Rear){
                    // Tension acts at the eye, not at the point of the hook.
                    // The two can straddle a bend on the way around a spar.
                    const auto Run=Elbow-Prior.Out;
                    // Estimate the entering tangent over the collar length.
                    // Once the eye runs over the support the latter points
                    // backwards and reverses the previous winding command.
                    auto Tow=Run;
                    if(!Lift&&Prior.Rim.SizeSquared()>Rear*Rear&&Prior.Bend.SizeSquared()>1.54){
                        const auto Leading=Prior.In+Prior.Rim-Elbow;
                        const double Look=2.*Radius+.96;
                        Tow+=Leading.GetClampedToMaxSize(FMath::Max(0.,Look-Run.Size()));
                    }
                    const auto Inlet=Tow.GetSafeNormal(1.e-7,Pull);
                    const auto ToEye=(FQuat::FindBetweenNormals(LastAxis,-Inlet)*Old).GetNormalized();
                    const double Angle=Old.AngularDistance(ToEye);
                    const auto Drift=FQuat::Slerp(Old,ToEye,FMath::Min(1.,.079/FMath::Max(.0001,Angle))).GetNormalized();
                    const auto Arc=(Drift.RotateVector(FVector::DownVector)-LastAxis)*Rear;
                    // A second bearing can pull the eye across the tooth
                    // instead of out of the strike. Extract along the existing
                    // shank until the nose clears, then take up the free leg.
                    if(!Prior.Rim.IsNearlyZero()&&Angle>.15&&
                            Back((Arc-LastAxis*FMath::Min(Pay,Nose)).GetClampedToMaxSize(Pay),Drift))return;
                    const double Step=FMath::Min(Pay,FMath::Max(.24,Run.Size()*.41));
                    if(Back((Inlet*Step+Arc).GetClampedToMaxSize(Pay),Drift)||
                       Back(Inlet*FMath::Min(Step,.51),Old))return;
                    // On the last link of a tight bend, rolling the
                    // shank about its eye keeps the rope off the rear lip.
                    // Shortening that same leg first would cross the jaw.
                    if(Unloading&&!Lift&&Prior.Rim.SizeSquared()>1.54&&Prior.Bend.SizeSquared()>1.54&&
                            Run.SizeSquared()<Rear*Rear&&Angle>.15&&
                            Back(Arc.GetClampedToMaxSize(Pay),Drift))return;
                }
                const bool Crooked=!Lift&&Prior.Span>1.95&&Prior.Span<3.*Rear&&
                    Prior.Rim.SizeSquared()>1.54&&Prior.Bend.IsNearlyZero();
                if(Unloading&&!Exhaust&&(Braced||Crooked)){
                    const auto To=(Elbow-Prior.Out).GetSafeNormal(1.e-8,Pull);
                    if(Braced&&Back(To*FMath::Min(.23,Pay),Old))return;
                    if(!Lift&&Prior.Span>3.*Rear&&Prior.Rim.SizeSquared()>36.&&Prior.Bend.SizeSquared()>1.54&&
                            Impact>=0&&Impact!=Owner&&Bodies[Impact].Form==EForm::Animal&&
                            Touch.Col>=0&&Touch.Col<Bodies[Impact].Count){
                        const auto& Hull=Bodies[Impact];
                        const auto& Plate=Hull.Member[Touch.Col];
                        if(Transit::WasVisible(Hull,Plate.Id)){
                            const auto Before=Transit::Before(Hull,Plate.Id);
                            const auto Shift=Plate.Pose.TransformPosition(Before.InverseTransformPosition(Front))-Front;
                            auto Match=(Plate.Pose.GetRotation()*Before.GetRotation().Inverse()*Old).GetNormalized();
                            const double Offset=Match.AngularDistance(Old);
                            if(Offset>.098)Match=FQuat::Slerp(Old,Match,.098/Offset).GetNormalized();
                            const auto Escape=Touch.Hit.Normal.GetSafeNormal();
                            const auto Leave=(Escape|Shift)<0.?-Escape:Escape;
                            if(Back((Shift+To*.13+Leave*.12).GetClampedToMaxSize(Pay),Match)||
                               Back(Shift.GetClampedToMaxSize(Pay),Match))return;
                        }
                    }
                    // A crosswise heel can roll about its own bearing while
                    // both the straight pull and the socket are under load.
                    // Do this before accepting a stationary return stroke.
                    if(Crooked){
                        const auto ToLine=(FQuat::FindBetweenNormals(LastAxis,-To)*Old).GetNormalized();
                        const double Sweep=FMath::Min(.078,Pay/Rear);
                        const double Twist=Old.AngularDistance(ToLine);
                        if(Twist>.004){
                            const auto Turn=FQuat::Slerp(Old,ToLine,FMath::Min(1.,Sweep/Twist)).GetNormalized();
                            const auto Rock=(Turn.RotateVector(FVector::DownVector)-LastAxis)*Rear;
                            if(Back(Rock.GetClampedToMaxSize(Pay),Turn))return;
                        }
                    }
                    if(Braced&&!Lift&&Prior.Rim.IsNearlyZero()&&Prior.Span<3.*Rear){
                        const auto Roll=(FQuat::FindBetweenNormals(LastAxis,-To)*Old).GetNormalized();
                        const double R=Old.AngularDistance(Roll);
                        if(R>.014){
                            const auto Turn=FQuat::Slerp(Old,Roll,FMath::Min(1.,.066/R)).GetNormalized();
                            const auto Travel=(Turn.RotateVector(FVector::DownVector)-LastAxis)*Rear;
                            if(Back(Travel.GetClampedToMaxSize(Pay),Turn)||
                               Back((Travel-LastAxis*.32).GetClampedToMaxSize(Pay),Turn))return;
                        }
                    }
                    // At the wrist, walk a captive ferrule around the edge of
                    // the guide. A straight pull would force it into the drum.
                    if(Braced&&!Lift&&Prior.Rim.IsNearlyZero()&&Prior.Span<1.82*Rear){
                        const auto AcrossBore=(LastAxis^To).GetSafeNormal();
                        const auto Along=(To-LastAxis*(To|LastAxis)).GetSafeNormal();
                        for(auto Shift:{AcrossBore,-AcrossBore,-Along}){
                            auto Slip=(Shift+.33*Along+LastAxis*.13).GetSafeNormal()*FMath::Min(Pay,.37);
                            if(Back(Slip,Old))return;
                        }
                    }
                    if(Braced&&!Lift&&Prior.Rim.IsNearlyZero()&&Prior.Span>3.*Rear){
                        // The tooth may be under one plate when a second
                        // is still pressing on the paid out cable.
                        const auto Roll=(FQuat::FindBetweenNormals(LastAxis,-To)*Old).GetNormalized();
                        const double R=Old.AngularDistance(Roll);
                        if(R>.006){
                            const auto Tilt=FQuat::Slerp(Old,Roll,FMath::Min(1.,.069/R)).GetNormalized();
                            const auto Rise=(Tilt.RotateVector(FVector::DownVector)-LastAxis)*Rear;
                            if(Back((Rise-LastAxis*.37).GetClampedToMaxSize(Pay),Tilt)||
                               Back(-LastAxis*FMath::Min(Pay,.52),Old)||Back(Rise,Tilt))return;
                        }
                    }
                    // A crossing hand can close the gap around the whole
                    // shank. Slide out along a tangent to the other pilot's
                    // forearm before pulling in the last part of the bight.
                    if(Braced&&!Lift&&Prior.Span>3.*Rear&&!Prior.Rim.IsNearlyZero()&&
                            Impact>=0&&Impact!=Owner&&Bodies[Impact].Form==EForm::Pilot){
                        const auto Face=Touch.Hit.Normal.GetSafeNormal(1.e-9,LastAxis);
                        const auto Sweep=(LastAxis^To).GetSafeNormal(1.e-9,Face);
                        const auto Mouth=(To-LastAxis*(To|LastAxis)).GetSafeNormal(1.e-9,Face);
                        for(auto Side:{-LastAxis,Mouth,Sweep,-Sweep}){
                            if(Back((Side*.47+To*.21).GetClampedToMaxSize(Pay),Old))return;
                        }
                    }
                    // The straight withdrawal hit an actual plate. Project
                    // the pull along it and bias away from that face before
                    // accepting a stationary stroke. Back still checks both
                    // the tooth sweep and the cable at its full diameter.
                    if(Count>1&&Bodies[1].Form==EForm::Pilot&&Braced&&!Lift&&
                        Pilot.FrameId==1&&Prior.LoadedTurn(Rear,Line.PaidOut)&&Impact>=0&&Impact!=Owner&&
                        Bodies[Impact].Form==EForm::Animal){
                        const auto ContactFace=Touch.Hit.Normal.GetSafeNormal();
                        const auto AwayFromPlate=(ContactFace|To)<0.?ContactFace:-ContactFace;
                        const auto AlongPlate=(To-ContactFace*(To|ContactFace))*.45+AwayFromPlate*.085;
                        if(Back(AlongPlate.GetClampedToMaxSize(Pay),Old))return;
                    }
                    if(Braced&&Back(FVector::ZeroVector,Old))return;
                }
                // The tooth rotates around the eye. Moving the tooth first
                // sweeps the full shank through the loaded return strand.
                if(!Exhaust&&Braced&&Prior.Span<3.*Rear){
                    const double EyeSkew=Old.AngularDistance(Arm);
                    const bool WideEye=Prior.Span>=2.*Rear;
                    if(WideEye||EyeSkew>.048){
                        const auto AlignEye=FQuat::Slerp(Old,Arm,FMath::Min(1.,.081/FMath::Max(.0001,EyeSkew))).GetNormalized();
                        const auto EyeArc=(AlignEye.RotateVector(FVector::DownVector)-LastAxis)*Rear;
                        // Draw down the last free leg. Near the throat allow a
                        // small axial relief until the teeth clear the wrist.
                        const auto EyeFeed=WideEye?
                            (Elbow-Prior.Out).GetSafeNormal(1.e-9,Pull)*FMath::Min(Pay,.68):
                            LastAxis*FMath::Min(.20,EyeArc.Size()*.25);
                        if(Back((EyeArc+EyeFeed).GetClampedToMaxSize(Pay),AlignEye)||
                           Back(EyeArc.GetClampedToMaxSize(Pay),AlignEye))return;
                    }
                }
                // A blunt claw has to approach the throat from the water side.
                // Turn outside the knuckles before translating into the bearing.
                const auto Reach=Front-Socket;
                const double Ahead=Reach|Bore;
                const auto OffAxis=Reach-Bore*Ahead;
                const double Divergence=Old.AngularDistance(Arm);
                if(Reach.SizeSquared()<16.*Rear*Rear &&
                        (Ahead<.28*Rear || OffAxis.SizeSquared()>3.24 || Divergence>.15)){
                    const double Heel=FMath::Min(1.6*Rear,2.2+.94*OffAxis.Size()+Divergence*Rear);
                    const double Forward=FMath::Max(Heel,Ahead*.51);
                    const auto Turn=FQuat::Slerp(Old,Arm,FMath::Min(1.,.109/FMath::Max(.0001,Divergence))).GetNormalized();
                    // When wrist rotation overtakes the tip, the nav line to
                    // the mouth goes through the drum. Round the outside of
                    // the forearm, keeping the transverse component on the
                    // water side until both teeth clear the finger cage.
                    const auto Sleeve=-Arm.RotateVector(FVector::RightVector);
                    const auto Flank=Arm.RotateVector(FVector::ForwardVector);
                    const double RadiusOut=FMath::Max(8.3,Rear*1.28);
                    const double Outside=RadiusOut*(1.-FMath::SmoothStep(0.,Rear*.91,Ahead));
                    const auto LeadSide=Bore*Forward-Reach;
                    if(Ahead<Rear*.91&& (Ahead<0.||OffAxis.SizeSquared()>9.)){
                        const auto Best=(LeadSide+Sleeve*Outside).GetClampedToMaxSize(288.*double(Dt));
                        if(Back(Best,Turn))return;
                        const auto Lateral=OffAxis.GetSafeNormal(1.e-6,Sleeve);
                        for(FVector Normal:{Sleeve,Lateral,Flank,-Flank,(Sleeve+Flank)*.707,(Sleeve-Flank)*.707,-Sleeve}){
                            const auto Around=(Bore*FMath::Max(.012,.82-Ahead/Rear)+Normal*2.).GetSafeNormal()*Pay;
                            if(Back(Around,Turn)||Back(Around,Old))return;
                        }
                    }
                    if(Back(LeadSide.GetClampedToMaxSize(288.*double(Dt)),Turn))return;
                }
                if(Lift&&Back(-LastAxis*Pay,Old))return;
                if(Length<Rear*1.63){
                    const double Angle=Old.AngularDistance(Arm);
                    const double Advance=FMath::Min(1.,.112/FMath::Max(.0001,Angle));
                    const auto Align=FQuat::Slerp(Old,Arm,Advance).GetNormalized();
                    // A long shank needs room to turn into the gland. Slow
                    // the last windings while the wrist is still rotating.
                    const double Allow=FMath::Min(Rear*.72,1.42+1.68*Rear*FMath::Max(0.,Angle-.080));
                    const auto Slot=Socket+Bore*FMath::Max(Allow,Length);
                    if(Back((Slot-Front).GetClampedToMaxSize(288.*double(Dt)),Align))return;
                }
                if(Back(Pull*Pay,Q))return;
                if(Trapped())return;
                if(Braced&&!Exhaust&&Retried>=2){
                    // Later pull attempts can lose the real contact with the
                    // old, stationary tooth. Recover that contact so a local
                    // rollback does not freeze the entire flotilla.
                    if(Pilot.FrameId==1&&Count>1&&Bodies[1].Form==EForm::Pilot&&
                        Prior.ClampPart<0&&Prior.Rim.SizeSquared()>1.54&&
                        Barred(Prior.Pose)&&Impact>=0&&Impact!=Owner)Obstruction=Impact;
                    Refused=Owner;
                    return;
                }
                if(Back(Pull*Pay,Old)||Back(-LastAxis*Pay,Old))return;
                if(!Exhaust&&Prior.Span>.6&&Barred(Prior.Pose)&&Impact>=0&&Impact!=Owner){
                    const int32 Wall=Impact;
                    const auto& Other=Bodies[Wall];
                    if(Other.Form==EForm::Animal&&Touch.Col>=0&&Touch.Col<Other.Count){
                        const auto& Support=Other.Member[Touch.Col];
                        if(Transit::WasVisible(Other,Support.Id)){
                            // A returning tooth may be pinched by a moving fin.
                            // Start with the last legal seat in that fin's frame.
                            // No new latch: the drum is still taking up slack.
                            const auto PriorSkin=Transit::Before(Other,Support.Id);
                            const auto& NowSkin=Support.Pose;
                            const auto Carry=NowSkin.TransformPosition(PriorSkin.InverseTransformPosition(Front))-Front;
                            auto Follow=(NowSkin.GetRotation()*PriorSkin.GetRotation().Inverse()*Old).GetNormalized();
                            const double Tilt=Follow.AngularDistance(Old);
                            if(Tilt>.098)Follow=FQuat::Slerp(Old,Follow,.098/Tilt).GetNormalized();
                            const auto Face=Touch.Hit.Normal;
                            if(Back(Carry.GetClampedToMaxSize(Pay),Follow))return;
                            // A cheek can slide into a nearly seated tooth.
                            // Roll about its exposed eye rather than dragging
                            // the whole shank across the receiving collar.
                            if(!Lift&&Prior.Span>1.95&&Prior.Span<6.&&
                                    Prior.Bend.IsNearlyZero()&&Prior.Rim.IsNearlyZero()){
                                const auto MoveAway=(Face|Carry)>0.?Face:-Face;
                                const auto Side=MoveAway-LastAxis*(MoveAway|LastAxis);
                                const auto Ease=FMath::Min(FMath::Min(.106*Rear,Pay),Carry.Size()+.085);
                                const auto Normal=Side.GetSafeNormal();
                                const auto AxisOut=(LastAxis*Rear+Normal*Ease).GetSafeNormal();
                                const auto Tilted=(FQuat::FindBetweenNormals(LastAxis,AxisOut)*Old).GetNormalized();
                                const auto Arc=(AxisOut-LastAxis)*Rear;
                                if(!Arc.IsNearlyZero()&&(Back((Arc-LastAxis*.12).GetClampedToMaxSize(Pay),Tilted)||Back(Arc,Tilted)))return;
                            }
                        }
                    }
                    Obstruction=Wall;Refused=Owner;return;
                }
                if(Unloading&&!Exhaust&&!Lift&&Prior.Span>1.95&&Prior.Span<6.&&Prior.Bend.SizeSquared()>.01&&Prior.Rim.IsNearlyZero()){
                    const auto Radial=(Socket-Front-LastAxis*((Socket-Front)|LastAxis)).GetSafeNormal();
                    for(double Step:{.48,.21}){
                        auto T=(LastAxis*Rear+Radial*Step).GetSafeNormal();
                        const auto Ease=(FQuat::FindBetweenNormals(LastAxis,T)*Old).GetNormalized();
                        const auto Rock=(T-LastAxis)*Rear;
                        if(Back(Rock,Ease)||Back(Radial*Step,Old)||Back(-LastAxis*Step,Old))return;
                    }
                }
                // Within the length of the receiving gland there is no
                // free radius for a full circular search. The previous
                // shank can follow the guide at its previous payout, or
                // stop the loaded wrist before the next winding. Both
                // still have to clear the entire moving sleeve.
                if(!Exhaust&&Prior.Span>=.15&&Prior.Span<=1.95){
                    const auto Advance=Shoe.Root-Prior.Root;
                    const auto Feed=Advance+(Q.RotateVector(FVector::DownVector)-LastAxis)*Rear;
                    if(Back(Feed.GetClampedToMaxSize(Pay),Q)||
                       Back(Advance.GetClampedToMaxSize(Pay),Old)||
                       Back(FVector::ZeroVector,Old))return;
                    if(Barred(Prior.Pose)&&Impact>=0&&Impact!=Owner)Obstruction=Impact;
                    Refused=Owner;
                    return;
                }
                // Follow the tangent around a nearby turning fin. A local
                // detour never changes which animal is connected to a drum.
                const auto Out=(Pull^FVector::UpVector).GetSafeNormal(1.e-8,FVector::RightVector);
                const auto Up=(Out^Pull).GetSafeNormal();
                for(double W:{.32,.67,1.21,2.37,5.65}){
                    for(auto Dir:{Out,-Out,Up,-Up,(Up+Out)*.707,(Up-Out)*.707,(-Up+Out)*.707,(-Up-Out)*.707}){
                        const auto Step=(Pull+Dir*W).GetSafeNormal()*Pay;
                        if(Back(Step,Old))return;
                    }
                }
                if(Back(FVector::ZeroVector,Old))return;
                if(Braced&&!Exhaust){Refused=Owner;return;}
            }
            if(Target>=0&&Prior.Set&&Prior.ClampId==Pilot.BeastId&&Prior.ClampPart>=0&&Prior.ClampPart<Bodies[Target].Count){
                const auto& Link=Bodies[Target].Member[Prior.ClampPart].Pose;
                const auto Q=(Link.GetRotation()*Prior.Local.GetRotation()).GetNormalized();
                const auto Tip=Link.TransformPosition(Prior.Local.GetLocation());
                const FTransform Carry(Q,Tip);
                auto Retain=[&](){
                    Clamp(Prior.ClampPart);
                    // Stop powering the drum when the two hulls close.
                    // Neither the line nor the loaded teeth teleport to rest.
                    if(Length<=Rear+1.){
                        Pilot.DropLine(.76f);
                        Line.Hook=Line.Node[FSteelLine::Links]=Shoe.Pose.TransformPosition({0.,0.,-Nose});
                        Line.Link=-1;Line.Load=0.f;
                    }
                };
                // A plate turning past the line draws the heel into its skin.
                // Ease the heel towards the tension axis about the embedded
                // tooth, keeping that tooth on the original material point.
                const auto Pull=Place(Length).GetRotation();
                const double Incline=Q.AngularDistance(Pull);
                if(Incline>.46){
                    const double Amount=FMath::Min(.052*FMath::SmoothStep(.46,.86,Incline),Incline-.46);
                    const auto Pivot=Carry.TransformPosition({0.,0.,-Nose});
                    const auto Trimmed=FQuat::Slerp(Q,Pull,Amount/Incline).GetNormalized();
                    const FTransform Offered(Trimmed,Pivot+Trimmed.RotateVector(FVector::UpVector)*Nose);
                    if(!Barred(Offered)&&Fit(Offered)){Retain();return;}
                }
                if(!Barred(Carry)&&Fit(Carry)){Retain();return;}
                if(Trapped())return;
                if(Braced&&!Exhaust&&Retried>=1){Refused=Owner;Obstruction=Target;return;}
                // Keep a few millimetres of running clearance as two
                // neighbouring plates rotate around different bearings.
                for(double D:{.006,.022,.086,.25,.46,.78,1.1}){
                    const FTransform Lifted(Q,Tip+Q.RotateVector(FVector::UpVector)*D);
                    if(!Barred(Lifted)&&Fit(Lifted)){Retain();return;}
                }
            }
            // A rotating plate may pinch the back of a retained fitting even
            // while its teeth stay seated. Search about that same tooth before
            // solving a new intersection all the way back along the cable.
            if(Braced&&!Exhaust&&Retried){Refused=Owner;Obstruction=Target;return;}
            if(Prior.Set&&Target>=0&&Prior.ClampPart>=0&&Prior.ClampId==Pilot.BeastId){
                const auto Q=Prior.Pose.GetRotation();
                const auto Front=Prior.Pose.TransformPosition({0.,0.,-Nose});
                const auto Step=(Line.Hook-Front).GetClampedToMaxSize(1.35);
                const auto Goal=Place(Length).GetRotation();
                for(double Turn:{.075,.16,.0}){
                    const auto Shift=FQuat::Slerp(Q,Goal,FMath::Min(1.,Turn/FMath::Max(.0001,Q.AngularDistance(Goal)))).GetNormalized();
                    for(double Reach:{0.,.31,.85,1.52}){
                        const FTransform Proposed(Shift,Front+Step-Axis*Reach+Shift.RotateVector(FVector::UpVector)*Nose);
                        if(!Barred(Proposed)&&Fit(Proposed)){Clamp(Prior.ClampPart);return;}
                    }
                }
            }
            // The first full-width contact can occur before the centre of
            // the hook reaches the animal. Seat the rigid jaws at this surface,
            // never on an invisible point beyond it.
            double Stop=Length;
            double Upper=Length;
            bool InContact=Cuts(Upper);
            if(!InContact&&Target>=0){
                for(double Advance:{.23,.63,1.45}){
                    Upper=Length+Advance;
                    if(Cuts(Upper)){InContact=true;break;}
                }
            }
            if(InContact){
                double Lower=Upper;
                double Step=.32;
                for(int32 Attempt=0;Attempt<13;++Attempt){
                    Lower=FMath::Max(0.,Lower-Step);
                    if(!Cuts(Lower,true)||Lower<=0.)break;
                    Upper=Lower;
                    Step*=1.9;
                }
                if(Lower<Upper){
                    for(int32 K=0;K<17&&Upper-Lower>.00034;++K){
                        const double Mid=(Lower+Upper)*.5;
                        if(Cuts(Mid,true))Upper=Mid;
                        else Lower=Mid;
                    }
                    Cuts(Upper);
                }
                Stop=Lower;
                if(Lower>=.013&&Lower<Upper&&!Cuts(Lower-.013))Stop-=.013;
                Cuts(Upper);
            }
            const bool Clear=Fit(Place(Stop));
            // The gland is a hard end stop, not open space behind the reel.
            // When a closing surface blocks the original path, release load
            // at the last valid fitting, then continue to reel from there.
            const bool Fallback=Prior.Set&&(Stop<=.001||!Clear||
                FVector::Distance(Prior.Pose.TransformPosition({0.,0.,-Nose}),Shoe.Pose.TransformPosition({0.,0.,-Nose}))>4.15||
                Prior.Pose.GetRotation().AngularDistance(Shoe.Pose.GetRotation())>.174);
            if(Fallback){
                // All distant candidate heads use this fixed mouth. A
                // blocked lip needs room from the supporting hull before
                // trying to turn the head through another hundred angles.
                FBlow Rim;
                const auto TestRun=FMath::Min(.54,FVector::Distance(Shoe.In,Shoe.Root));
                const int32 Pinched=TestRun>1.e-5?Lead(Owner,Shoe.Root,Shoe.Root+Bore*TestRun,Radius,Rim):-1;
                if(Pinched>=0&&Pinched!=Owner){
                    Obstruction=Pinched;
                    if(!Exhaust&&Prior.Span>.6){
                        Refused=Owner;
                        return;
                    }
                }
                const auto Last=Prior.Pose;
                const auto Old=Last.GetRotation();
                const auto Start=Last.TransformPosition({0.,0.,-Nose});
                const auto Goal=Place(0.).GetRotation();
                const auto Move=(Socket-Start).GetClampedToMaxSize(288.*double(Dt));
                const auto Turn=FQuat::Slerp(Old,Goal,FMath::Min(1.,.12/FMath::Max(.001,Old.AngularDistance(Goal)))).GetNormalized();
                const auto Side=Old.RotateVector(FVector::RightVector);
                const auto Top=Old.RotateVector(FVector::ForwardVector);
                const auto Heel=Old.RotateVector(FVector::UpVector);
                // A tooth can clear both plates while the eye still traps
                // the rope. Keep the nearest feasible translation as a pivot.
                FVector PivotStep=FVector::ZeroVector;
                bool PivotSet=false;
                auto Try=[&](FVector Step,FQuat R){
                    const auto NewTip=Start+Step;
                    FTransform Proposed(R,NewTip+R.RotateVector(FVector::UpVector)*Nose);
                    if(Barred(Proposed))return false;
                    if(!Fit(Proposed)){
                        if(!PivotSet||Step.SizeSquared()<PivotStep.SizeSquared()){
                            PivotStep=Step;
                            PivotSet=true;
                        }
                        return false;
                    }
                    if(Pilot.Linked)Pilot.DropLine(.76f);
                    Line.Hook=Line.Node[FSteelLine::Links]=NewTip;
                    Line.Link=-1;Line.Load=0.f;
                    Shoe.Slide=0.;
                    return true;
                };
                if(Try(Move,Turn)||Try(Move,Old)||Try(FVector::ZeroVector,Old))return;
                if(!Exhaust&&Barred(Last)&&Impact>=0&&Impact!=Owner){
                    Obstruction=Impact;Refused=Owner;return;
                }
                if(!Exhaust&&Prior.Set&&Impact!=Owner&&Impact>=0){Refused=Owner;Obstruction=Impact;return;}
                // A sharply folded line under load may have a shallow
                // second contact. Once every supporting body has already
                // stopped, opening the clutch need not throw the head.
                // Fully revalidate the seated path before letting it go.
                const auto ReleaseHere=[&](){
                    if(FVector::Distance(Prior.Root,Shoe.Root)>=1.e-6)return false;
                    const auto Fresh=Shoe;
                    Shoe=Prior;
                    if(Prior.Span>=.15&&(!Bight(Owner,Line,Socket,Radius)||
                            !ClearsEdge(Owner,Prior,Shoe,Radius,true))){
                        Shoe=Fresh;
                        return false;
                    }
                    if(Pilot.Linked)Pilot.DropLine(.76f);
                    Line.Hook=Line.Node[FSteelLine::Links]=Start;
                    Line.Link=-1;Line.Load=0.f;
                    Shoe.Docked=false;Shoe.ClampPart=-1;
                    return true;
                };
                if(Exhaust&&Target>=0&&Prior.Span>3.*Rear&&Prior.Rim.SizeSquared()<=1.54&&
                        !Prior.Rim.IsNearlyZero()&&Prior.Bend.SizeSquared()>36.&&
                        !Barred(Last)&&ReleaseHere())return;
                for(double Distance:{.11,.44,1.23,2.38,3.54}){
                    for(FVector Dir:{Heel,-Heel,Top,-Top,Side,-Side,(Top+Side)*.707,(Top-Side)*.707,(-Top+Side)*.707,(-Top-Side)*.707}){
                        if(Try(Dir*Distance,Old)||Try(Dir*Distance,Turn))return;
                    }
                }
                // A passing plate can sweep much faster than the reel. Follow
                // its local contact point just far enough to escape pressure
                // while testing the complete path against the other plates.
                if(P.Seated&&Barred(Last)&&Impact>=0){
                    const auto& Obstacle=Bodies[Impact];
                    const auto& Bar=Obstacle.Member[Touch.Col];
                    if(Transit::WasVisible(Obstacle,Bar.Id)){
                        const auto& Here=Bar.Pose;
                        const auto There=Transit::Before(Obstacle,Bar.Id);
                        const auto Transfer=(Here.GetRotation()*There.GetRotation().Inverse()).GetNormalized();
                        const auto Carry=Here.TransformPosition(There.InverseTransformPosition(Start))-Start;
                        const auto Tip=Touch.Hit.At;
                        const auto SurfaceStep=Tip-There.TransformPosition(Here.InverseTransformPosition(Tip));
                        auto Orient=(Transfer*Old).GetNormalized();
                        const double Tilt=Old.AngularDistance(Orient);
                        if(Tilt>.173)Orient=FQuat::Slerp(Old,Orient,.173/Tilt).GetNormalized();
                        const auto SweepDir=(Carry+SurfaceStep).GetSafeNormal(1.e-9,Heel);
                        const auto Away=Touch.Hit.Normal.GetSafeNormal(1.e-8,SweepDir);
                        for(double Bias:{.0,.11,.46,1.03}){
                            for(const auto& Direction:{SweepDir,Away,-Away}){
                                const auto Extra=Direction*Bias;
                                const auto Next=(Carry+Extra).GetClampedToMaxSize(4.2);
                                if(Try(Next,Orient)||Try(Next,Old)||
                                    Try((SurfaceStep+Extra).GetClampedToMaxSize(4.2),Old))return;
                                if(Bias==0.)break;
                            }
                        }
                    }
                }
                // When a moving crossbar pins the heel, pivot about the
                // tooth before hauling. Work around the local shank, not
                // about the line of sight. Every trial must clear both the
                // swept head and the full external cable.
                const double WinchStep=FMath::Min(2.4,288.*double(Dt));
                for(double Deflection:{.04,.092,.158}){
                    for(double Ring:{.0,.65,.27,.97}){
                        for(int32 I=0;I<12;++I){
                            const auto Radial=Side.RotateAngleAxis(I*30.,Heel);
                            const auto Rolled=(FQuat(Heel^Radial,Deflection)*Old).GetNormalized();
                            if(Ring==0.){
                                if((PivotSet&&Try(PivotStep,Rolled))||Try(FVector::ZeroVector,Rolled))return;
                                continue;
                            }
                            for(double Feed:{.0,.42,-.42}){
                                const auto Step=Move/3.+(Radial+Heel*Feed)*(Ring*WinchStep);
                                if(Try(Step.GetClampedToMaxSize(WinchStep),Rolled))return;
                            }
                        }
                    }
                }
                // No legal return stroke. Hold a previously cleared
                // fitting only if its entire path is clear again and
                // the fixed end of the line has not moved.
                const bool Pinned=Barred(Last);
                if(Obstruction<0&&Pinned&&Impact!=Owner)Obstruction=Impact;
                if(Obstruction<0){
                    FBlow Edge;
                    const int32 PressureId=Lead(Owner,Shoe.Root,Prior.Eye,Radius,Edge);
                    if(PressureId>=0&&PressureId!=Owner)Obstruction=PressureId;
                }
                if(!Pinned&&ReleaseHere())return;
                Refused=Owner;
                return;
            }
            if(!Clear||(Stop<=.001&&Cuts(Stop))){
                // The launch still has its complete, pressure-tested
                // parked head. An obstructed launch never left its guide.
                if(!Prior.Set){
                    if(Pilot.Linked)Pilot.DropLine(.29f);
                    Line.Reset(Socket);Line.Live=false;P.DartLimit=0.f;
                    return;
                }
                Refused=Owner;
                return;
            }
            const bool Jaw=InContact&&Impact>=0&&Bodies[Impact].Form==EForm::Animal&&
                Bodies[Impact].State->BeastId==Pilot.BeastId&&Stop>Rear+1.;
            // A swept barb takes the load even when the narrow centreline
            // would have travelled straight through a gap between plates.
            if(Jaw&&Pilot.Linked&&Target<0&&!Pilot.Underwater()){
                const auto& Bone=Bodies[Impact].Member[Touch.Col];
                P.LatchGrapnel(Pilot,Bone.Id,Bone.Pose.InverseTransformPosition(Touch.Hit.At),-Axis,Axis);
                Line.Node[FSteelLine::Links]=Line.Hook;
                Target=Impact;
            }
            bool Jam=!Clear||Stop<=0.||(Target>=0&&Stop<Rear+1.)||(InContact&&!Jaw);
            if(Target>=0&&!Jam)Clamp(Jaw?Touch.Col:Line.Link);
            if(Jam||(!Pilot.Linked&&InContact)){
                if(Pilot.Linked){
                    Pilot.DropLine(.76f);
                    if(Target<0)Pilot.Say(ESignal::Miss,.77f);
                }
                Line.Link=-1;
                Line.Load=0.f;
                Line.Hook=Line.Node[FSteelLine::Links]=Socket+Axis*FMath::Max(.051,Stop);
                Shoe.Slack=0.;
                Shoe.Slide=0.;
            }
        }
        // Resolve every pilot exactly once on an accepted step. When two
        // lines are deployed we must be able to reject a later fitting
        // without committing a catch, a sound, or an extra reel step on
        // the first one. A single active drum needs only its line saved.
        // Multi-line steps are speculative. An accepted dart must participate
        // with its real swept shape in the next pilot's solve, otherwise two
        // individually legal shots can cross during a single physics step.
        struct FDrums
        {
            FSounding Pilot[3];
            FBody Original[3];
        };

        bool PairReady(int32 A,int32 B)const
        {
            using namespace Transit::Passage;
            static const FName Bolt("Bolt");
            const auto& First=Bodies[A];
            const auto& Second=Bodies[B];
            const auto Find=[](const FBody& Body)->const FMember*{
                const int32 Id=Armour[Body.State->FrameId]->Bones.Find(Bolt);
                for(int32 J=0;J<Body.Count;++J)if(Body.Member[J].Id==Id)return &Body.Member[J];
                return nullptr;
            };
            const auto* L=Find(First);
            const auto* R=Find(Second);
            if(!L||!R)return true;
            FBlow Hit;
            if(L->Box.Overlaps(R->Box,FVector::ZeroVector)&&
               Pairs::Cross(*L->Surface,L->Pose,*R->Surface,R->Pose,R->Id,Hit))return false;
            if(!Transit::WasVisible(First,L->Id)||!Transit::WasVisible(Second,R->Id))return true;
            FStroke P,Q;
            P.Init(L->Surface,L->Id,Transit::Before(First,L->Id),L->Pose);
            Q.Init(R->Surface,R->Id,Transit::Before(Second,R->Id),R->Pose);
            FBlow Travel;
            return !P.Bound.Overlaps(Q.Bound,FVector::ZeroVector)||!Visit(P,Q,FVector::ZeroVector,Travel);
        }

        bool Together(const int32* Slots,int32 N,float Dt)
        {
            // Keep the original order unless it is infeasible. An already
            // moving first dart may occupy the other dart's old position, so
            // the latter may never just be pinned at the previous transform.
            static constexpr int32 Orders[6][3]={
                {0,1,2},{1,0,2},{2,0,1},{0,2,1},{1,2,0},{2,1,0}
            };
            auto Work=MakeUnique<FDrums>();
            for(int32 I=0;I<N;++I)Work->Original[I]=Bodies[Slots[I]];
            for(int32 Order=0;Order<(N==2?2:6);++Order){
                Refused=-1;Obstruction=-1;
                for(int32 J=0;J<N;++J){
                    const int32 I=Orders[Order][J];
                    const int32 K=Slots[I];
                    auto& Copy=Work->Pilot[I];
                    Copy=*Work->Original[I].State;
                    Seat(K,Copy,Dt);
                    if(Refused>=0)break;
                    // Driver(true) includes either the accepted flying pose
                    // or the geometrically seated dart if launch was denied.
                    auto& Current=Bodies[K];
                    Current.Count=0;
                    Current.Driver(Copy,true);
                    for(int32 Prev=0;Prev<J;++Prev){
                        const int32 Other=Slots[Orders[Order][Prev]];
                        if(!PairReady(Other,K)){Refused=K;Obstruction=Other;break;}
                    }
                    if(Refused>=0)break;
                }
                if(Refused<0){
                    // The second dart also has to clear the first cable.
                    // Refit a displaced strand before reversing the order.
                    for(int32 J=0;J<N-1;++J){
                        const int32 I=Orders[Order][J];
                        auto& Copy=Work->Pilot[I];
                        auto& Cable=Copy.Physics.Line;
                        if(!Cable.Live||!Cable.Shoe.Set||Cable.Shoe.Span<.15)continue;
                        const auto Socket=Copy.Physics.Machine.Socket;
                        const double Width=Copy.FrameId==1?.79:Copy.FrameId==2?.96:.43;
                        if(!Bight(Slots[I],Cable,Socket,Width)){
                            const auto& Was=Work->Original[I].State->Physics.Line.Shoe;
                            if(!Route(Slots[I],Cable,Was,Socket,Width)){Refused=Slots[I];break;}
                        }
                    }
                }
                for(int32 I=0;I<N;++I)Bodies[Slots[I]]=Work->Original[I];
                if(Refused>=0)continue;
                for(int32 I=0;I<N;++I)*Bodies[Slots[I]].State=Work->Pilot[I];
                return true;
            }
            // Neither ordering has a valid continuous route. Keep both input
            // states untouched and let the common recovery move the bodies.
            return false;
        }
        bool Settle(int32 Drivers,float Dt)
        {
            Refused=-1;Obstruction=-1;
            int32 Slots[3],N=0;
            for(int32 I=0;I<Drivers;++I){
                const auto* S=Bodies[I].State;
                if(S&&S->Physics.Line.Live&&S->Left==0&&Bodies[I].Count)Slots[N++]=I;
            }
            if(!N)return true;
            if(N>1)return Together(Slots,N,Dt);
            const int32 Last=Slots[N-1];
            auto& Live=*Bodies[Last].State;
            const auto Keep=Live.Physics.Line;
            Seat(Last,Live,Dt);
            if(Refused>=0){
                Live.Physics.Line=Keep;
                return false;
            }
            return true;
        }
    };

    // Bodies already have approved endpoint and swept contacts. If a
    // closing plate took the last open path out of a fairlead, re-test
    // the affected poses together. This path is exceptional. It never
    // displaces a bystander to make space for a projectile.
    struct FRecovery
    {
        static constexpr int32 BendRelief=8,ShareTurn=9;
        static bool ShortBight(const FSounding& Pilot){
            const auto& Shoe=Pilot.Physics.Line.Shoe;
            if(Pilot.Linked||!Shoe.Set||Shoe.ClampPart>=0||Shoe.Span<=6.||
                    Shoe.Bend.SizeSquared()<=1.54||Shoe.Rim.IsNearlyZero())return false;
            // Same loaded nose-to-eye reach as Seat, measured on the bolt.
            const auto Nose=Shoe.Pose.TransformPosition({0.,0.,-1.2});
            return Shoe.Span<2.*FVector::Distance(Shoe.Eye,Nose);
        }
        FDeck Trial;
        FSounding States[7];
        int32 Secondary=-1;
        uint32 Needed=0;
        static void Build(FBody& A,FSounding& S)
        {
            A.Count=0;A.Shift=FVector::ZeroVector;
            switch(A.Form){
                case EForm::Pilot:A.Driver(S);break;
                case EForm::Animal:A.Creature(S);break;
                case EForm::Boat:A.Ferry(S);break;
            }
            ++A.Generation;
        }
        bool Try(FDeck& Input,FBody* Accepted,FBerth& Bank,int32 Drivers,float Dt,uint32 Mask,int32 Slide=0)
        {
            // Only the loaded wrist must remain at the last clear position.
            // A failed tangential step must still permit the original rollback.
            if(Drivers==1&&Input.Refused==0&&(Mask&1u)&&Input.Bodies[0].State&&
                    Slide>=0&&Slide<BendRelief){
                const auto& A=Input.Bodies[Input.Refused];
                const auto& P=A.State->Physics;
                const auto& Hold=P.Line.Shoe;
                // A slipping drum can remain folded against a second hull on
                // the return stroke. Preserve the elbow, guide and actual load.
                // Reuse the current trial and reserve a full rollback.
                if(Mask!=((1u<<Input.Count)-1)&&A.State->FrameId==1&&
                        A.Form==EForm::Pilot&&A.State->Health>0.f&&Dt>0.f&&
                        P.Motion.HeldPart<0&&P.Motion.GrabReach<=.01f&&P.Motion.GrabWindow<=0.f&&
                        P.Motion.ThrowTime<=0.f&&!P.Motion.Recovering()&&P.Motion.Down<=.43f&&
                        !A.State->Left&&P.LastSlide.Tool==0&&P.Line.Live&&Hold.Set&&P.Line.Slipping){
                    const bool Reel=!A.State->Linked&&Hold.ClampPart<0&&Hold.Span>.15&&
                        (Hold.Rim.SizeSquared()+Hold.Bend.SizeSquared()>.16||P.Line.PaidOut>Hold.Span+1.);
                    const bool Tug=Mask!=1u&&A.State->Linked&&Hold.ClampPart>=0&&P.Line.Load>=1.f&&
                        P.Line.PaidOut<Hold.Span&&Hold.Rim.IsNearlyZero()&&
                        Hold.Bend.SizeSquared()>.015625*Hold.Span*Hold.Span&&
                        Hold.Span>2.*FVector::Distance(Hold.Eye,Hold.Pose.TransformPosition({0.,0.,-1.2}));
                    if(Reel||Tug)return TryRigPose(Input,Accepted,Bank,Drivers,Dt,Mask,Slide,true);
                }
                if(A.State->FrameId==1&&A.Form==EForm::Pilot&&Dt>0.f&&A.State->Health>0.f&&
                        P.Motion.HeldPart<0&&P.Motion.GrabReach<=.01f&&P.Motion.GrabWindow<=0.f&&
                        P.Motion.ThrowTime<=0.f&&!P.Motion.Recovering()&&P.Motion.Down<=.43f&&
                        !A.State->Left&&P.LastSlide.Tool==0&&P.Line.Live&&Hold.Set&&
                        ((Hold.Bend.SizeSquared()>1.54&&(Hold.Rim.SizeSquared()>36.||(A.State->Linked&&Hold.Bend.SizeSquared()>36.))&&
                        Hold.Span>4.*FVector::Distance(Hold.Pose.TransformPosition({0.,0.,-1.2}),Hold.Eye)&&
                        (A.State->Linked?Hold.ClampPart>=0:P.Line.Slipping&&Hold.ClampPart<0))||
                        (!A.State->Linked&&Hold.ClampPart<0&&
                        Hold.Bearing>1&&Hold.Guide>FSteelLine::Links/2&&Hold.Bend.SizeSquared()<=1.54&&
                        Hold.Rim.SizeSquared()>1.54&&Hold.Rim.SizeSquared()<.0625*Hold.Span*Hold.Span&&
                        Hold.Span>6.&&Hold.Span<=2.*FVector::Distance(Hold.Pose.TransformPosition({0.,0.,-1.2}),Hold.Eye)))){
                    const int32 Other=Secondary;
                    if(TryRigPose(Input,Accepted,Bank,Drivers,Dt,Mask,Slide,true))return true;
                    Secondary=Other;
                }
            }
            // Hold just the loaded forearm and project the requested stride
            // around the elbow. Reuse the current trial instead of adding a
            // pose search. The final group restore remains available.
            if(Drivers>1&&Input.Refused>=0&&Input.Refused<Drivers&&(Mask&(1u<<Input.Refused))&&
                    Mask!=((1u<<Input.Count)-1)&&Slide>=0&&Slide<BendRelief){
                const auto& A=Input.Bodies[Input.Refused];
                if(A.State&&A.Form==EForm::Pilot&&A.State->FrameId==1&&A.State->Health>0.f&&Dt>0.f){
                    const auto& P=A.State->Physics;
                    const auto& Hold=P.Line.Shoe;
                    if(P.Motion.HeldPart<0&&P.Motion.GrabReach<=.01f&&P.Motion.GrabWindow<=0.f&&
                            P.Motion.ThrowTime<=0.f&&!P.Motion.Recovering()&&P.Motion.Down<=.43f&&
                            !A.State->Left&&P.LastSlide.Tool==0&&P.Line.Live&&Hold.Set&&
                            ((!A.State->Linked&&Hold.ClampPart<0&&
                               (Hold.LoadedTurn(FVector::Distance(Hold.Eye,Hold.Pose.TransformPosition({0.,0.,-1.2})),P.Line.PaidOut)||
                                (Hold.Rim.SizeSquared()>36.&&Hold.Rim.SizeSquared()>.25*Hold.Span*Hold.Span&&Hold.Span>6.)))||
                             (A.State->Linked&&Hold.ClampPart>=0&&Input.Obstruction>=Drivers&&
                              Mask==(1u<<Input.Refused)&&P.Line.Load>=1.f&&P.Line.PaidOut<Hold.Span&&
                              Hold.Span>4.*FVector::Distance(Hold.Eye,Hold.Pose.TransformPosition({0.,0.,-1.2}))&&
                              Hold.Rim.IsNearlyZero()&&Hold.Bend.SizeSquared()>1.54))){
                        return TryRigPose(Input,Accepted,Bank,Drivers,Dt,Mask,Slide,true);
                    }
                }
            }
            return TryRigPose(Input,Accepted,Bank,Drivers,Dt,Mask,Slide,false);
        }
        bool TryRigPose(FDeck& Input,FBody* Accepted,FBerth& Bank,int32 Drivers,float Dt,uint32 Mask,int32 Slide,bool Tread)
        {
            TIDE_METER(Restore);
            const int32 Count=Input.Count;
            Needed=Mask;
            Trial.Unloading=Mask!=0&&((Mask&(1u<<Input.Refused))||
                (Input.Obstruction>=0&&(Mask&(1u<<Input.Obstruction))));
            Trial.Count=Count;
            // A leader, its current opponent and the vessel can share
            // one state. Apply all their accepted changes to one copy.
            for(int32 I=0;I<Count;++I){
                auto& Live=Input.Bodies[I];
                if(!Live.State)return false;
                auto& A=Trial.Bodies[I];
                A=Live;
                int32 J=0;
                while(J<I&&Input.Bodies[J].State!=Live.State)++J;
                if(J==I)States[J]=*Live.State;
                A.State=&States[J];
                if(I<Drivers)Trial.Palm[I]=0;
            }
            // A second carrier can join a load from the far side. Include
            // every attached arm before restoring any of their shared poses.
            for(int32 Pass=0;Pass<Drivers;++Pass){
                const uint32 Initial=Mask;
                for(int32 I=0;I<Drivers;++I){
                    const int32 J=GripOwner(Input.Bodies,Count,I);
                    if(J<0)continue;
                    const uint32 Pair=(1u<<I)|(1u<<J);
                    if(Mask&Pair)Mask|=Pair;
                }
                if(Mask==Initial)break;
            }
            // A hand just touching this step has no previous pin. If the
            // approach itself must be rolled back, the closing stroke
            // cannot be committed. Only cancel it inside the trial copy.
            for(int32 I=0;I<Drivers;++I)if(Mask&(1u<<I)){
                auto& S=*Trial.Bodies[I].State;
                auto& P=S.Physics;
                if(P.Motion.HeldPart>=0&&P.Motion.GripTime<=0.f){
                    if(P.PendingPalm.Hit())P.ContinueReach();
                    else P.ReleaseGrip(.22f);
                }
            }
            for(int32 I=0;I<Count;++I)if(Mask&(1u<<I)){
                auto& A=Trial.Bodies[I];
                auto& P=A.State->Physics;
                if(Slide==ShareTurn&&I==Input.Refused){
                    // Let the legs finish the requested step while keeping the
                    // fairlead pointed at the accepted outlet. Preserve link
                    // lengths by applying the same world turn to both links.
                    const auto& M=P.Machine;
                    const auto& Previous=P.StartMachine;
                    if(!P.Seated||!M.Primed||!Previous.Primed)return false;
                    const auto& Upper=M.Shoulder[0];const auto& Lower=M.Elbow[0];
                    const auto Pivot=Upper.GetLocation();
                    const auto Hinge=Lower.GetLocation();
                    const auto LastA=(P.StartUpper[0]*Upper.GetRotation().Inverse()).GetNormalized();
                    const auto LastB=(P.StartLower[0]*Lower.GetRotation().Inverse()).GetNormalized();
                    const FBearing Neutral{0,Pivot,Hinge,LastA,LastB};
                    const auto Rest=Neutral.Point(M.Socket);
                    const auto Original=Previous.Socket;
                    const auto Lean=FQuat::FindBetweenNormals((Rest-Pivot).GetSafeNormal(),(Original-Pivot).GetSafeNormal());
                    const FBearing Eased{0,Pivot,Hinge,(Lean*LastA).GetNormalized(),(Lean*LastB).GetNormalized()};
                    if(Eased.ShoulderQ.AngularDistance(LastA)>.134||Eased.ElbowQ.AngularDistance(LastB)>.14)return false;
                    Eased.Apply(*A.State);
                    continue;
                }
                if(!Restore(A,*A.State,true))return false;
                if(Tread&&I==Input.Refused){
                    // The projected shoulder stays on a horizontal circle around
                    // the accepted elbow. Preserve the forearm exactly, so the
                    // fairlead and supported run do not acquire a false drift.
                    const auto& Driven=P.Machine;
                    const auto Hinge=Driven.Elbow[0].GetLocation();
                    const auto Pivot=Driven.Shoulder[0].GetLocation();
                    const auto Shaft=Hinge-Pivot;
                    const auto Request=Input.Bodies[I].State->Pilot-A.State->Pilot;
                    const auto Step=Request.GetClampedToMaxSize2D(16.*Dt);
                    const auto Projected=Shaft-FVector(Step.X,Step.Y,0.);
                    if(Projected.SizeSquared2D()<.0001||Shaft.SizeSquared2D()<.0001)return false;
                    const auto Arc=Projected.GetSafeNormal2D()*Shaft.Size2D();
                    const auto Delta=FVector(Shaft.X,Shaft.Y,0.)-Arc;
                    if(Delta.SizeSquared()<1.e-10||Delta.SizeSquared()>FMath::Square(17.*Dt))return false;
                    const auto Turn=FQuat::FindBetweenNormals(Shaft.GetSafeNormal(),(Shaft-Delta).GetSafeNormal());
                    const FBearing Aim{0,Pivot+Delta,Hinge+Delta,Turn,FQuat::Identity};
                    if(Turn.AngularDistance(FQuat::Identity)>.134||
                            FVector::Distance(Aim.Point(Driven.Socket+Delta),P.StartMachine.Socket)>.002)return false;
                    TranslatePilot(*A.State,Delta);
                    auto& Current=P.Machine;
                    const auto& Prior=P.StartMachine;
                    const auto Hip=Current.Chest.GetRotation().Inverse();
                    Current.Shoulder[0]=Aim.Pose(Current.Shoulder[0],true);
                    Current.UpperLocal[0]=(Hip*Current.Shoulder[0].GetRotation()).GetNormalized();
                    Current.UpperRate[0]*=.39;
                    Current.Elbow[0]=Prior.Elbow[0];
                    Current.LowerLocal[0]=(Hip*Current.Elbow[0].GetRotation()).GetNormalized();
                    Current.LeftHand=Prior.LeftHand;
                    Current.CutRoot=Prior.CutRoot;
                    Current.CutTip=Prior.CutTip;
                    Current.CutMateBase=Prior.CutMateBase;
                    Current.CutMate=Prior.CutMate;
                    Current.HammerAxis=Prior.HammerAxis;
                    Current.HammerFace=Prior.HammerFace;
                    Current.Palm=Prior.Palm;
                    Current.Muzzle=Prior.Muzzle;
                    Current.Socket=Prior.Socket;
                    Current.Bore=Prior.Bore;
                    P.Line.Node[0]=Current.Socket;
                    // Reuse only the motion already requested by the slip clutch.
                    // The rotating drum must clear both endpoint and swept queries.
                    const auto& Load=Input.Bodies[I].State->Physics.Line;
                    if(Drivers==1&&Load.Slipping&&Load.Live&&
                            ((!A.State->Linked&&Load.Shoe.ClampPart<0)||
                             (A.State->Linked&&Load.Shoe.ClampPart>=0&&Load.PaidOut>P.Line.PaidOut)))
                        P.Line.PaidOut=Load.PaidOut;
                }
                // A reeling eye can be trapped by a passing forearm. Follow
                // the wrist's accepted tangential travel and step outward on
                // its own footing. Keep full immobilisation as the last resort.
                if(Slide==BendRelief&&(I==Input.Refused||I==Secondary)&&Dt>0.f){
                    // Let the drum and the actual far contact recoil away
                    // from the bend. Leave the crossing tool at its last
                    // sound pose while testing the two loaded ends.
                    const auto& Guide=Input.Bodies[Input.Refused].State->Physics.Line.Shoe;
                    const auto Corner=FMath::Lerp(Guide.In,Guide.Out,double(Guide.Guide-1)/(FSteelLine::Links-2))+Guide.Bend;
                    if(A.Form==EForm::Pilot&&I==Input.Refused&&A.State->Health>0.f&&P.Motion.HeldPart<0)
                        TranslatePilot(*A.State,(A.State->Pilot-Corner).GetSafeNormal2D()*(Dt*9.));
                    if(A.Form==EForm::Animal&&A.State->Boss>0.f&&!P.PinnedParts()&&!P.Hoisted()){
                        for(int32 H=0;H<Drivers;++H)if(GripOwner(Trial.Bodies,Count,H)==I)return false;
                        TranslateAnimal(*A.State,(A.State->Foe-Corner).GetSafeNormal2D()*(Dt*9.));
                    }
                }
                if(Slide!=BendRelief&&Mask!=((1u<<Count)-1)&&I==Input.Obstruction&&I!=Input.Refused&&A.Form==EForm::Pilot&&Dt>0.f&&
                   !Input.Bodies[Input.Refused].State->Linked&&A.State->Health>0.f&&P.Motion.HeldPart<0&&!P.Line.Live){
                    const auto& Locked=Input.Bodies[Input.Refused].State->Physics.Line.Shoe;
                    if(Locked.Set){
                        const auto From=(A.State->Pilot-Locked.Pose.GetLocation()).GetSafeNormal2D();
                        const auto Wanted=Accepted[I].Request;
                        const FVector Move(Wanted.X,Wanted.Y,0.);
                        const auto Shear=(Move-From*(Move|From)).GetClampedToMaxSize2D(Dt*7.);
                        const auto Drift=Slide==4?-Shear*.5:From*(Dt*9.)+Shear;
                        TranslatePilot(*A.State,Drift);
                    }
                }
                if(A.Form==EForm::Pilot)P.Motion.FootProjection=P.PilotCorrection;
                // An advancing cheek can close the mouth over several
                // steps. Let it slide along the loaded sleeve. Restore
                // alone would leave the entire animal motionless until the
                // arm changed course. All of these poses remain tentative.
                if(Slide!=BendRelief&&(I==Input.Obstruction||(Slide>=5&&I==Secondary))&&
                   A.Form==EForm::Animal&&Slide&&A.State->Boss>0.f&&Dt>0.f&&
                   !P.PinnedParts()&&!P.Hoisted()){
                    for(int32 H=0;H<Drivers;++H)if(GripOwner(Trial.Bodies,Count,H)==I)return false;
                    const auto& Arm=Trial.Bodies[Input.Refused].State->Physics.Machine;
                    const auto Axis=(A.State->Foe-Arm.Socket).GetSafeNormal2D(1.e-8,Arm.Bore.GetSafeNormal2D());
                    const auto Move=Accepted[I].Request;
                    const auto Across=(Move-Axis*(Move|Axis)).GetClampedToMaxSize2D(Dt*11.);
                    auto Step=(Axis*(Dt*12.)+Across*.5).GetClampedToMaxSize2D(Dt*18.);
                    if(Slide>=5){
                        // Two loaded neighbours may hold opposite sides of a
                        // bend. Keep their common separation while clearing it.
                        const auto Pull=(Input.Bodies[Input.Obstruction].State->Foe-Arm.Socket).GetSafeNormal2D(1.e-8,Axis);
                        const auto Exit=(Pull+Arm.Bore.GetSafeNormal2D()).GetSafeNormal2D(1.e-8,Pull);
                        const auto Tangent=Exit^FVector::UpVector;
                        Step=(Slide==5?Exit:Slide==6?Tangent:-Tangent)*(Dt*2.);
                    }else if(Slide==4){
                        // If the requested tangent fed the shoulder into a
                        // bight, let the taut run recoil across that tangent.
                        // Retain the axial restraint of the tensioned cable.
                        Step=(-Across*.5).GetClampedToMaxSize2D(Dt*4.);
                    }else if(Slide>1){
                        // A hooked nose can be trapped laterally against
                        // the knuckles. Try its existing tangential motion,
                        // then ease out along the bisector of the opening.
                        const auto View=Arm.Bore.GetSafeNormal2D(1.e-8,Axis);
                        const auto Exit=(Axis+View).GetSafeNormal2D(1.e-8,Axis);
                        const auto Lateral=Exit^FVector::UpVector;
                        const auto Along=(Move|Lateral)<0.?-Lateral:Lateral;
                        Step=Slide==2?Along*(Dt*12.):Exit*(Dt*2.);
                        // A taut single bend loads the cheek along the drum-side
                        // leg. Test that same short slide after the tangent fails.
                        if(Slide==3&&Drivers==1&&Input.Refused==0){
                            const auto& Winch=*Input.Bodies[0].State;
                            const auto& Steel=Winch.Physics.Line;
                            const auto& Hold=Steel.Shoe;
                            if(Winch.FrameId==1&&Winch.Linked&&Steel.Slipping&&Steel.Load>=1.f&&
                                    Hold.Set&&Hold.ClampPart>=0&&Hold.Rim.IsNearlyZero()&&
                                    Hold.Bend.SizeSquared()>.015625*Hold.Span*Hold.Span&&
                                    Hold.Span>2.*FVector::Distance(Hold.Eye,Hold.Pose.TransformPosition({0.,0.,-1.2}))){
                                const auto Contact=FMath::Lerp(Hold.In,Hold.Out,
                                   double(Hold.Guide-1)/(FSteelLine::Links-2))+Hold.Bend;
                                Step=(Contact-Hold.In).GetSafeNormal2D(1.e-8,Axis)*(Dt*2.);
                            }
                        }
                    }
                    TranslateAnimal(*A.State,Step);
                }
            }
            for(int32 I=0;I<Count;++I)if(Mask&(1u<<I)){
                auto& A=Trial.Bodies[I];Build(A,*A.State);
                if(!Bank.Allows(A,FVector::ZeroVector))return false;
            }
            for(int32 I=0;I<Count;++I)for(int32 J=I+1;J<Count;++J){
                if(!(Mask&((1u<<I)|(1u<<J))))continue;
                const auto& A=Trial.Bodies[I];const auto& B=Trial.Bodies[J];
                FTouch Test;
                if(Intersects(A,B,FVector::ZeroVector,Test)||!Transit::Room(A,B)){
                    Needed=Mask|(1u<<I)|(1u<<J);
                    // The earlier bearing may actually hit the next hull
                    // before Settle can report it as a second wire contact.
                    // Only use an unmodified restore of the moving cheek.
                    // Restoring the crossing tool can touch the animal
                    // before line fitting runs. Keep this exact pair.
                    if(!Slide&&Input.Obstruction==I&&I<Drivers&&I!=Input.Refused&&
                            B.Form==EForm::Animal&&!(Mask&(1u<<J))&&
                            ShortBight(*Input.Bodies[Input.Refused].State))Secondary=J;
                    if(!Slide&&Input.Obstruction>=Drivers&&
                            A.Form==EForm::Animal&&B.Form==EForm::Animal){
                        const auto& Loading=Input.Bodies[Input.Refused].State->Physics.Line.Shoe;
                        const int32 Next=I==Input.Obstruction?J:J==Input.Obstruction?I:-1;
                        if(Next>=0&&!(Mask&(1u<<Next))&&Loading.Set&&
                                (Input.Bodies[Input.Refused].State->Physics.Line.Load>1.f||
                                    (!Input.Bodies[Input.Refused].State->Linked&&Loading.Bend.SizeSquared()>36.))&&
                                Loading.Bend.SizeSquared()>1.54&&Loading.Rim.SizeSquared()>36.)
                            Secondary=Next;
                    }
                    return false;
                }
            }
            if(!Trial.Settle(Drivers,Dt)){
                if(Trial.Obstruction>=0&&Trial.Obstruction<Count)Needed=Mask|(1u<<Trial.Obstruction);
                // One cheek may cover another. Keep the second real blocker
                // found after restoring the first, not an arbitrary bystander.
                if(!Trial.Exhaust&&Trial.Refused==Input.Refused&&Input.Obstruction>=0&&
                    (Mask&(1u<<Input.Obstruction))&&Trial.Obstruction>=0&&Trial.Obstruction<Count&&
                    Trial.Obstruction!=Input.Refused&&!(Mask&(1u<<Trial.Obstruction)))
                    Secondary=Trial.Obstruction;
                return false;
            }
            for(int32 I=0;I<Count;++I){
                auto& Live=Input.Bodies[I];
                if(Trial.Bodies[I].State==&States[I])*Live.State=States[I];
            }
            for(int32 I=0;I<Count;++I)if(Mask&(1u<<I)){
                auto& A=Accepted[I];
                A.Rewound=true;
                Build(A,*A.State);
            }
            for(int32 I=0;I<Drivers;++I){
                const int32 Target=GripOwner(Accepted,Count,I);
                if(Target>=0&&Accepted[I].State!=Accepted[Target].State)
                    Accepted[I].State->CopyOpponentFrom(*Accepted[Target].State);
            }
            return true;
        }
        bool Free(FDeck& Input,FBody* Accepted,FBerth& Bank,int32 Drivers,float Dt)
        {
            const uint32 Owner=1u<<Input.Refused;
            // A free head and a pinned span can report different contacts.
            // Recover a passing wrist on the actual supported run first,
            // before moving the operator or lifting a tooth from its host.
            const auto& Pilot=*Input.Bodies[Input.Refused].State;
            const auto& Rope=Pilot.Physics.Line;
            const auto& Shoe=Rope.Shoe;
            // A crossing arm can stay pinned against the second
            // bearing even after the main bend straightens. Restore only
            // the three touching bodies and slide along the eye/bore bisector.
            const int32 Held=Input.Obstruction;
            const bool Pinched=Held>=0&&Held<Drivers&&Held!=Input.Refused&&ShortBight(Pilot);
            const bool Bound=Pilot.Linked&&Shoe.Set&&!Shoe.Rim.IsNearlyZero()&&
                Held>=Drivers&&Held<Input.Count&&Input.Bodies[Held].Form==EForm::Animal;
            const uint32 Pair=Bound?Owner|(1u<<Held):0;
            uint32 Tested=Owner;
            const auto Ease=[&](int32 Other){
                if(!Bound||Other<0||Other>=Drivers||(Tested&(1u<<Other)))return false;
                Tested|=1u<<Other;
                return Try(Input,Accepted,Bank,Drivers,Dt,Pair|(1u<<Other),3);
            };
            if(Drivers>1&&Shoe.Set&&Shoe.Span>6.&&
                    (Shoe.Bend.SizeSquared()>1.54||Shoe.Rim.SizeSquared()>1.54)){
                const double Radius=Pilot.FrameId==1?.79:Pilot.FrameId==2?.96:.43;
                auto Start=Shoe.In;
                for(int32 I=2;I<FSteelLine::Links;++I){
                    const auto End=Rope.Exposed(I,Pilot.Physics.Machine.Socket);
                    FBlow Needle;
                    const int32 Other=Input.Lead(Input.Refused,Start,End,Radius,Needle);
                    if(Other>=0&&Other<Drivers&&Other!=Input.Refused){
                        Input.LoadedByCrew[Input.Refused]=true;
                        if(Try(Input,Accepted,Bank,Drivers,Dt,1u<<Other))return true;
                        if(Ease(Other))return true;
                        break;
                    }
                    Start=End;
                }
            }
            // A small offset near the wrist can be eased when the second
            // support lies on the far half of a free span. If the line or
            // the new arm fails its sweep, fall through to the full restore.
            if(Pilot.Health>0.f&&Pilot.Physics.Motion.HeldPart<0&&!Pilot.Left&&
                    Pilot.Physics.LastSlide.Tool==0&&Pilot.Physics.Line.Live&&Shoe.Set&&
                    !Pilot.Linked&&Shoe.ClampPart<0&&
                    Shoe.Span>2.*FVector::Distance(Shoe.Pose.TransformPosition({0.,0.,-1.2}),Shoe.Eye)&&Shoe.Rim.SizeSquared()>1.54&&
                    Shoe.Rim.SizeSquared()<.0625*Shoe.Span*Shoe.Span&&Shoe.Guide>FSteelLine::Links/2&&
                    Try(Input,Accepted,Bank,Drivers,Dt,Owner,ShareTurn))return true;
            if(Try(Input,Accepted,Bank,Drivers,Dt,Owner))return true;
            const uint32 RestoredContact=Needed;
            const int32 Zone=Input.Obstruction;
            if(Zone>=0&&Zone<Input.Count){
                const uint32 Hit=1u<<Zone;
                for(uint32 Mask:{Hit,Owner|Hit}){
                    if(Input.Bodies[Zone].Form==EForm::Animal){
                        const int32 Choices=(Mask&Owner)?3:1;
                        for(int32 Slide=1;Slide<=Choices;++Slide)
                            if(Try(Input,Accepted,Bank,Drivers,Dt,Mask,Slide))return true;
                    }
                    const bool Bight=Input.Bodies[Zone].Form==EForm::Animal&&
                        Pilot.Linked&&!Shoe.Rim.IsNearlyZero();
                    const bool Crossing=Zone<Drivers&&Zone!=Input.Refused&&!Pilot.Linked&&(Mask&Owner);
                    if(Shoe.Set&&Shoe.Span>6.&&(Bight||Crossing)&&
                            Try(Input,Accepted,Bank,Drivers,Dt,Mask,4))return true;
                    if(Crossing&&Pinched&&Try(Input,Accepted,Bank,Drivers,Dt,Mask,BendRelief))return true;
                    if(Ease(Secondary))return true;
                    if(Try(Input,Accepted,Bank,Drivers,Dt,Mask))return true;
                }
            }

            if(Secondary>=0&&Zone>=0&&Zone<Input.Count){
                const uint32 Pinch=(1u<<Zone)|(1u<<Secondary);
                for(uint32 Mask:{Pinch,Pinch|Owner}){
                    if(Pinched&&Secondary>=Drivers&&Input.Bodies[Secondary].Form==EForm::Animal&&
                            Try(Input,Accepted,Bank,Drivers,Dt,Mask,BendRelief))return true;
                    if((Pilot.Linked||(Shoe.Bend.SizeSquared()>36.&&Shoe.Rim.SizeSquared()>36.))&&
                            Shoe.Set&&Shoe.Span>6.&&Zone>=Drivers&&Secondary>=Drivers&&
                            (Mask&(1u<<Secondary))&&
                            Input.Bodies[Zone].Form==EForm::Animal&&Input.Bodies[Secondary].Form==EForm::Animal){
                        if(Try(Input,Accepted,Bank,Drivers,Dt,Mask,5))return true;
                        if((Mask&Owner)&&Shoe.Rim.SizeSquared()>36.&&Shoe.Bend.SizeSquared()>1.54&&
                                (Try(Input,Accepted,Bank,Drivers,Dt,Mask,6)||Try(Input,Accepted,Bank,Drivers,Dt,Mask,7)))return true;
                    }
                    if(Try(Input,Accepted,Bank,Drivers,Dt,Mask))return true;
                }
            }

            for(int32 Pass=0;Pass<2;++Pass)for(int32 I=0;I<Input.Count;++I){
                const uint32 Partner=1u<<I;
                if(Partner==Owner)continue;
                // Only when the accepted hand was blocked by a single
                // animal on the owner-only restore, preserve that body's
                // actual tangent before holding both against the guide.
                if(Pass&&Zone<0&&RestoredContact==(Owner|Partner)&&!Pilot.Linked&&Shoe.Set&&
                        Shoe.Span>6.&&Shoe.Bend.IsNearlyZero()&&Shoe.Rim.SizeSquared()>=1.54&&
                        Input.Bodies[I].Form==EForm::Animal){
                    Input.Obstruction=I;
                    const bool Eased=Try(Input,Accepted,Bank,Drivers,Dt,Owner|Partner,1);
                    Input.Obstruction=Zone;
                    if(Eased)return true;
                }
                if(Try(Input,Accepted,Bank,Drivers,Dt,Partner|(Pass?Owner:0u)))return true;
                if(!Pass&&(Needed&Pair)&&Ease(I))return true;
            }
            const uint32 All=(1u<<Input.Count)-1;
            // A third plate may pin both returning bodies. Expand the
            // affected set only through a measured surface or grip.
            uint32 Jammed=Owner;
            if(Zone>=0&&Zone<Input.Count)Jammed|=1u<<Zone;
            if(Secondary>=0&&Secondary<Input.Count)Jammed|=1u<<Secondary;
            const auto Yield=[&](uint32 Group){
                while(Group!=All){
                    if(Try(Input,Accepted,Bank,Drivers,Dt,Group))return true;
                    if((Group|Needed)==Group)break;
                    Group|=Needed;
                }
                return false;
            };
            if(Yield(Jammed))return true;
            if(Try(Input,Accepted,Bank,Drivers,Dt,All))return true;
            Trial.Exhaust=true;
            return Try(Input,Accepted,Bank,Drivers,Dt,All);
        }
    };
    static void Resolve(FSounding** Team,int32 Drivers,FSounding** Foes,int32 Swimmers,FSounding& World,
                        const FSwimmer* Before=nullptr,float Dt=0.f,FBody* Accepted=nullptr,FBerth* Bank=nullptr)
    {
            TIDE_METER(Rigging);
        bool Active=false;
        for(int32 J=0;J<Drivers;++J)Active|=Team[J]->Physics.Line.Live&&Team[J]->Left==0;
        if(!Active)return;
        Transit::Passage::FTrialPaths Replays;
#if WITH_EDITOR
        if(auto* Meter=FContactClock::Current()){
            for(int32 I=0;I<Drivers;++I)if(Team[I]->Physics.Line.Live){
                const auto& P=*Team[I];
                const auto& G=P.Physics.Line.Shoe;
                Meter->Lines+=FString::Printf(TEXT(" m%d=%d/%.3f/%.3f/%.3f"),P.FrameId,int32(P.Linked),G.Span,G.Bend.Size(),G.Rim.Size());
            }
        }
#endif
        FDeck Deck;
        for(int32 I=0;I<Drivers;++I){
            auto& Pilot=*Team[I];
            if(Pilot.Physics.Ready&&PrepareMachine(Pilot.FrameId))Deck.Bodies[I].Driver(Pilot);
        }
        Deck.Count=Drivers;
        for(int32 I=0;I<Swimmers;++I){
            auto& Foe=*Foes[I];
            if(Foe.Physics.Animal.Bind&&Foe.Physics.Depth>-138.){
                Deck.Bodies[Deck.Count].Before=Before?&Before[I]:nullptr;
                Deck.Bodies[Deck.Count++].Creature(Foe);
            }
        }
        Deck.Bodies[Deck.Count++].Ferry(World);
        if(!Deck.Settle(Drivers,Dt)){
            ++Team[Deck.Refused]->Physics.GuideArrests;
#if WITH_EDITOR
            if(FContactClock::Current()){
                const auto& Host=*Team[Deck.Refused];
                const auto& Cable=Host.Physics.Line;
                const auto& G=Cable.Shoe;
                if(Host.Physics.GuideArrests<=8||Host.Physics.GuideArrests%12==0)
                    UE_LOG(LogTemp,Display,TEXT("TIDE guide t=%.5f stall=%d owner=%d hit=%d linked=%d rung=%d line=%.4f span=%.4f free=%.4f bend=%.3f rim=%.3f"),
                        World.Elapsed,Host.Physics.GuideArrests,Deck.Refused,Deck.Obstruction,int32(Host.Linked),G.Guide,Cable.Length,G.Span,FVector::Distance(G.Pose.TransformPosition({0.,0.,-1.2}),Host.Physics.Machine.Socket),G.Bend.Size(),G.Rim.Size());
            }
#endif
            auto Recovery=MakeUnique<FRecovery>();
            if(!Accepted||!Bank||Dt<=0.f||!Recovery->Free(Deck,Accepted,*Bank,Drivers,Dt)){
                ++Team[Deck.Refused]->Physics.GuideFails;
                UE_LOG(LogTemp,Error,TEXT("TIDE unresolved active hook at slot %d"),Deck.Refused);
                return;
            }
            for(int32 I=0;I<Deck.Count;++I){
                auto& Changed=Deck.Bodies[I];
                FRecovery::Build(Changed,*Changed.State);
            }
        }
        for(int32 I=0;I<Drivers;++I){
            const auto& S=*Team[I];
            auto& Guide=Team[I]->Physics.Line.Shoe;
            Guide.Crew=false;
            if(Drivers<2||!S.Linked||S.FrameId!=1||!Guide.Set||Guide.Span<14.||Guide.Bend.SizeSquared()<.16)continue;
            // Detect whose hull actually holds a taut bend. A hot
            // fairlead on an unrelated line cannot trip this winch.
            FBlow Touch;
            const int32 Block=Deck.Lead(I,Guide.In,Guide.Out,.79,Touch);
            // The direct chord can already clear the hull while a flank
            // still bears on a third arm. Retain that actual support for
            // one load calculation, validated at the previous material bend.
            Guide.Crew=Deck.LoadedByCrew[I]||(Block>=0&&Block<Drivers&&Block!=I);
        }
    }
}
