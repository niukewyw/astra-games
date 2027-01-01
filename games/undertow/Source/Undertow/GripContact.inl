// Included in namespace Carapace immediately after the pressure graph.
// Only a moving finger, thumb or the palm can acquire a joint. A winch,
// a cable nose and the whole forearm are still solid in the general solve.
namespace FootSeat
{
    // Upper-body contact can translate a whole pilot in the pressure graph.
    // Re-seat a loaded boot only within the static friction and angular
    // travel budget. A hard shove or an overextended knee still skids.
    static void Settle(Pressure::FBody* Bodies,int32 Count)
    {
        for(int32 I=0;I<Count;++I){
            auto& Carrier=Bodies[I];
            if(Carrier.Form!=Pressure::EForm::Pilot)continue;
            auto& S=*Carrier.State;
            auto& P=S.Physics;
            // A yielding shoulder may have rebuilt the broad-phase body
            // after a push. Consume each root projection once even then.
            const FVector D=P.PilotCorrection-P.Motion.FootProjection;
            P.Motion.FootProjection=P.PilotCorrection;
            if(D.SizeSquared()<1.e-10||D.SizeSquared()>.66*.66||S.Stun>0.f||
               P.Motion.Kneel>.08f||P.Motion.Recovering())continue;
            // A runner meeting a heavy target first spends forward momentum.
            // Count only the residual velocity that can drive the planted
            // boot backwards. Side blows and hits at rest get no allowance.
            if(S.Impulse.SizeSquared2D()>24.*24.){
                const double Approach=S.PilotV|S.Impulse.GetSafeNormal2D();
                if(S.Impulse.Size2D()+FMath::Min(0.,Approach)>24.)continue;
            }
            const auto& Skin=*Armour[S.FrameId];
            const FMachine Old=P.Machine;
            auto& R=P.Machine;
            Pressure::FBody Moved;
            Moved.State=&S;Moved.Form=Pressure::EForm::Pilot;
            bool Seated[2]={};
            for(int32 L=0;L<2;++L){
                if(!P.Feet[L].Down())continue;
                const FVector Pin=R.Ankle[L].GetLocation()-D;
                if(!TideSupport::Plant(R,S,L,Pin))continue;
                Seated[L]=true;
                auto Add=[&](FName Part,const FTransform& Pose){
                    const auto Id=Skin.Bones.Find(Part);
                    if(Id>=0)Moved.Add(Skin.Link[Id],Pose,Id);
                };
                Add(L?"HipS":"HipP",R.Femur[L]);Add(L?"LegS":"LegP",R.Tibia[L]);
                Add(L?"FootS":"FootP",R.Ankle[L]);
            }
            if(!Moved.Count)continue;
            // If one sole is loaded and the other knee was just stopped,
            // repeated pressure projections can feed one boot through the
            // other. Allow the rigid skid instead of reseating across a shin.
            if(Seated[0]!=Seated[1]&&P.Seated&&P.PassageLoad[0]>.022f){
                Transit::Passage::FStroke Paths[2][3];
                int32 Steps[2]={};
                for(int32 L=0;L<2;++L){
                    auto Link=[&](FName Part,const FTransform& Pose){
                        const int32 Key=Skin.Bones.Find(Part);
                        if(Key<0||!(P.VisiblePrevious&(uint64(1)<<Key)))return;
                        Paths[L][Steps[L]++].Init(&Skin.Link[Key],Key,P.LastDisplay[Key],Pose);
                    };
                    Link(L?"HipS":"HipP",R.Femur[L]);Link(L?"LegS":"LegP",R.Tibia[L]);
                    Link(L?"FootS":"FootP",R.Ankle[L]);
                }
                bool Trapped=false;
                for(int32 U=0;U<Steps[0]&&!Trapped;++U)for(int32 V=0;V<Steps[1];++V){
                    const auto& Port=Paths[0][U];const auto& Star=Paths[1][V];
                    if(!Port.Bound.Overlaps(Star.Bound,FVector::ZeroVector))continue;
                    FBlow Rub;
                    if(Transit::Passage::Visit(Port,Star,FVector::ZeroVector,Rub)){Trapped=true;break;}
                }
                if(Trapped){R=Old;continue;}
            }
            // The first frame's armoured belt also follows the angle
            // between both thighs. A foot adjustment on either side can
            // move the other hip or rotate the belt into a neighbouring fin.
            if(S.FrameId==0){
                Moved.Count=0;Moved.Driver(S);
            }
            bool Clear=true;
            for(int32 J=0;Clear&&J<Count;++J)if(I!=J){
                Pressure::FTouch Result;
                Clear=!Pressure::Intersects(Moved,Bodies[J],FVector::ZeroVector,Result)&&Transit::Room(Moved,Bodies[J]);
            }
            if(!Clear){R=Old;continue;}
            for(int32 L=0;L<2;++L)if(Seated[L]){
                auto& F=P.Feet[L];
                F.Lock-=D;F.At-=D;F.Goal-=D;F.From-=D;
            }
            Carrier.Shift=FVector::ZeroVector;
            Carrier.Count=0;
            Carrier.Driver(S);
        }
    }
}

// An escort works on a per-tick copy. The pressure graph, however,
// contains each live creature once. Target numbers survive a lock cycle
// even when its FSounding storage moves between the leader and a track.
int32 GripOwner(const Pressure::FBody* Bodies,int32 Count,int32 Pilot)
{
    if(!Bodies||Pilot<0||Pilot>=Count||Bodies[Pilot].Form!=Pressure::EForm::Pilot)return -1;
    const auto* S=Bodies[Pilot].State;
    if(!S)return -1;
    const auto& P=S->Physics;
    const int32 Part=P.Motion.HeldPart;
    if(Part<0||Part>=P.Animal.Num||!P.Animal.Bind)return -1;
    int32 Owner=-1;
    bool Multiple=false;
    for(int32 J=0;J<Count;++J){
        if(Bodies[J].Form!=Pressure::EForm::Animal)continue;
        const auto* State=Bodies[J].State;
        if(!State||State->BeastId!=S->BeastId)continue;
        const auto& Live=State->Physics.Animal;
        if(Live.Bind!=P.Animal.Bind||Part>=Live.Num)continue;
        if(State==S)return J;
        if(Owner>=0)Multiple=true;
        Owner=J;
    }
    return Multiple?-1:Owner;
}

namespace PalmSeat
{
    // A few centimetres of obstruction are enough to put a straight arm
    // beyond its stops. Transfer that error through the loaded shoulder ring,
    // around the torso bearing, before trying a different elbow orbit.
    static void SeatShoulder(FSounding& S,FVector Anchor,double Yield=0.)
    {
        auto& P=S.Physics;
        const auto& M=P.Motion;
        auto& R=P.Machine;
        const FVector Origin=R.Chest.GetLocation(),Pivot=R.Shoulder[0].GetLocation();
        const FQuat Wrist=(P.Animal.Link[M.HeldPart].GetRotation()*M.CapturedWrist).GetNormalized();
        const FVector Path=Anchor-Wrist.RotateVector(M.HandContact)-Pivot;
        const double Span=(S.Frame().Elbow-S.Frame().Arm).Size()+
            (FTideFrame::Side(S.Frame().Wrist-S.Frame().Elbow,0)+FCarriage(S).PalmShift).Size();
        const double Slack=Yield>0.?FMath::Min(Yield,Span-Path.Size()-.045):Path.Size()-Span+.26;
        if(Slack<=0.)return;
        const FVector Dir=Yield>0.?(P.PilotCorrection-P.AnimalCorrection).GetSafeNormal(
            1.e-8,(S.Pilot-S.Foe).GetSafeNormal2D()):Path.GetSafeNormal();
        const FVector Axis=(Pivot-Origin)^Dir;
        const double Arm=Axis.Size();
        if(Arm<.001)return;
        const FQuat Shift(Axis/Arm,FMath::Min(.024,Slack/Arm));
        auto Carry=[&](FTransform& T){
            T=FTransform((Shift*T.GetRotation()).GetNormalized(),Origin+Shift.RotateVector(T.GetLocation()-Origin));
        };
        Carry(R.Chest);Carry(R.Head);Carry(R.Shoulder[0]);Carry(R.Shoulder[1]);Carry(R.Elbow[1]);Carry(R.Tool);
        R.Knuckles=R.Tool.TransformPosition(S.Frame().Pad);
        R.ChestLocal=(R.Spine.GetRotation().Inverse()*R.Chest.GetRotation()).GetNormalized();
    }
    // Pressure moves the two actors after the IK pass. Follow the new
    // attachment only when the full display mesh still clears every other
    // body. The reverted state is always the last verified rigid solution.
    static void Refit(Pressure::FBody* Bodies,int32 Count)
    {
        FootSeat::Settle(Bodies,Count);
        for(int32 I=0;I<Count;++I){
            auto& Carrier=Bodies[I];
            if(Carrier.Form!=Pressure::EForm::Pilot)continue;
            auto& S=*Carrier.State;
            auto& P=S.Physics;
            const auto& G=P.Motion;
            if(G.HeldPart<0)continue;
            const int32 Owner=GripOwner(Bodies,Count,I);
            // HandleGrip already sent its impulse through Escort. Refresh
            // the attachment from the accepted pose, never replay the load.
            if(Owner>=0&&Bodies[Owner].State!=&S)S.CopyOpponentFrom(*Bodies[Owner].State);
            if(Owner<0||S.Health<=0.f||S.Boss<=0.f||S.Move==ELeviathan::Sunk||S.Underwater()){
                P.ReleaseGrip(.64f);
                P.Motion.ThrowTime=0.f;
                P.Motion.Throwing=false;
                continue;
            }
            const FVector Anchor=P.Animal.Point(G.HeldPart,G.Grip);
            const auto Before=P.Machine;
            const double Initial=(Before.LeftHand.TransformPosition(G.HandContact)-Anchor).Size();
            if(Initial<.005)continue;
            if(Initial>.10)SeatShoulder(S,Anchor);
            TideGrip::Align(S);
            const FMachine Neutral=P.Machine;
            if((Neutral.LeftHand.TransformPosition(G.HandContact)-Anchor).Size()+.001>=Initial){
                P.Machine=Before;continue;
            }
            bool Valid=false;
            // Do not translate two whole actors just because a wrist shroud
            // projects beyond the knuckles. First try a small elbow relief.
            struct FRelief{float Swing,Turn;};
            static constexpr FRelief Relief[]={{0,0},{4.5f,0},{-4.5f,0},
                {0,3},{0,-3},{4,-3},{-4,3},{4,3},{-4,-3},{0,6},{0,-6},
                {-6,0},{-6,-2},{-6,2},{-6,-4},{-6,4},{6,0},{6,-2},{6,2},{6,-4},{6,4}};
            auto Free=[&](FRelief Bias,const FMachine& Base,bool Apply){
                if(FMath::Abs(G.GripTrim+Bias.Swing)>36.1f||FMath::Abs(G.GripRoll+Bias.Turn)>24.1f)return false;
                P.Machine=Base;
                if(Bias.Swing!=0.f||Bias.Turn!=0.f)TideGrip::Swivel(P.Machine,S,Bias.Swing,Bias.Turn);
                if(Apply&&(Bias.Swing!=0.f||Bias.Turn!=0.f)&&P.StartMachine.Primed){
                    // Respect the accepted joint pose across the entire 120 Hz step.
                    const double Limit=FMath::DegreesToRadians(6.);
                    if(P.StartMachine.Elbow[0].GetRotation().AngularDistance(P.Machine.Elbow[0].GetRotation())>Limit||
                       P.StartMachine.Shoulder[0].GetRotation().AngularDistance(P.Machine.Shoulder[0].GetRotation())>Limit)return false;
                }
                Pressure::FBody Candidate;
                Candidate.Driver(S);
                for(int32 J=0;J<Count;++J)if(I!=J){
                    Pressure::FTouch Result;
                    if(Pressure::Intersects(Candidate,Bodies[J],FVector::ZeroVector,Result)||!Transit::Room(Candidate,Bodies[J]))return false;
                }
                if(Apply){
                    P.Motion.GripTrim+=Bias.Swing;P.Motion.GripRoll+=Bias.Turn;
                    Carrier=Candidate;
                }
                return true;
            };
            for(auto Bias:Relief){
                if(Free(Bias,Neutral,true)){Valid=true;break;}
            }
            // When the shoulder housing rests on a brow, wrist rotation
            // alone cannot relieve contact. Use only the available elbow
            // reserve to let the torso yield along the pressure direction.
            if(!Valid&&Initial>.10&&G.GripTime>.1f){
                P.Machine=Before;
                SeatShoulder(S,Anchor,Initial+.19);
                TideGrip::Align(S);
                const FMachine Flex=P.Machine;
                if((Flex.LeftHand.TransformPosition(G.HandContact)-Anchor).Size()+.001<Initial)
                    Valid=Free({0.f,0.f},Flex,true);
            }
            if(!Valid&&Initial>.10&&G.GripTime>.075f){
                // A bowed shell can require more than one tick of clearance.
                // Test the direction first and move only the allowed fraction
                // this tick, keeping the previous wrist pin under tension.
                static constexpr FRelief Look[]={{-15,0},{15,0},{0,14},{0,-14},
                    {-28,0},{28,0},{0,24},{0,-24}};
                for(auto Bias:Look){
                    if(!Free(Bias,Neutral,false))continue;
                    const FRelief Part={FMath::Clamp(Bias.Swing,-4.f,4.f),FMath::Clamp(Bias.Turn,-3.f,3.f)};
                    if(Free(Part,Before,true)){Valid=true;break;}
                }
            }
            if(!Valid&&Initial>.022){
                // A loaded shoulder can put the torso against the brow;
                // a closed knuckle can wedge against a jaw. Retry with
                // the torso at rest, then rock the wrist about the same
                // material point. Never advance either actor or move a pin.
                const FQuat Rest=G.CapturedWrist;
                const FQuat Bone=P.Animal.Link[G.HeldPart].GetRotation();
                const FVector Pin=Before.LeftHand.TransformPosition(G.HandContact);
                const FVector Axis=((Anchor-Pin)^(Before.LeftHand.GetLocation()-Anchor)).GetSafeNormal(1.e-9,FVector::UpVector);
                const double Limit=FMath::DegreesToRadians(6.);
                const auto& Start=P.StartMachine.Primed?P.StartMachine:Before;
                for(double Angle:{0.,1.6,-1.6}){
                    if(Angle==0.&&Initial<=.10)continue; // already tried Neutral
                    const FQuat Roll(Axis,FMath::DegreesToRadians(Angle));
                    P.Motion.CapturedWrist=Angle==0.?Rest:(Bone.Inverse()*Roll*Bone*Rest).GetNormalized();
                    P.Machine=Before;
                    TideGrip::Align(S);
                    const auto& Hand=P.Machine.LeftHand;
                    if((Hand.TransformPosition(G.HandContact)-Anchor).Size()>.011||
                       Start.LeftHand.GetRotation().AngularDistance(Hand.GetRotation())>Limit||
                       Start.Elbow[0].GetRotation().AngularDistance(P.Machine.Elbow[0].GetRotation())>Limit||
                       Start.Shoulder[0].GetRotation().AngularDistance(P.Machine.Shoulder[0].GetRotation())>Limit)continue;
                    const FMachine Trial=P.Machine;
                    if(Free({0.f,0.f},Trial,true)){Valid=true;break;}
                }
                if(!Valid)P.Motion.CapturedWrist=Rest;
            }
            if(!Valid)P.Machine=Before;
        }
    }
    // If a shoulder or a neighbour forced the wrist away from an
    // established grip, preserve its last material contact. A common
    // shift can retain momentum without opening the two surfaces.
    constexpr double SeatBand=.016;
    constexpr double StoredBand=SeatBand+.00001;
    static void KeepContact(Pressure::FBody* Bodies,int32 Count,float Dt,Pressure::FBerth& Bank)
    {
        using namespace Pressure;
        for(int32 I=0;I<Count;++I){
            auto& Carrier=Bodies[I];
            if(Carrier.Form!=EForm::Pilot)continue;
            auto& S=*Carrier.State;auto& P=S.Physics;
            const auto& G=P.Motion;
            if(G.HeldPart<0||G.GripTime<=0.f||!P.StartMachine.Primed)continue;
            const int32 Owner=GripOwner(Bodies,Count,I);
            if(Owner<0)continue;
            auto& Other=Bodies[Owner];
            const auto& Target=Other.State->Physics.Animal;
            if(!Other.Before||Other.Before->Bind!=Target.Bind||G.HeldPart>=Other.Before->Num)continue;
            const auto Gap=[](const FMachine& R,const FSwimmer& K,const auto& M){
                return FVector::Distance(R.LeftHand.TransformPosition(M.HandContact),K.Point(M.HeldPart,M.Grip));
            };
            const double Error=Gap(P.Machine,Target,G);
            // A palm can still close perfectly after the contact solver
            // has projected both roots far beyond their travel. Return the
            // pair to the same loaded stroke before the next pull.
            const double Budget=FMath::Max(.46,110.*Dt);
            const bool Overtravel=P.PilotCorrection.SizeSquared2D()>Budget*Budget||
                Other.State->Physics.AnimalCorrection.SizeSquared2D()>Budget*Budget;
            // Every contact that we accept now has to remain eligible for
            // recovery next step. Include a small reserve for rounding a
            // point through the previous rig and its moving local frame.
            if((Error<=SeatBand&&!Overtravel)||Gap(P.StartMachine,*Other.Before,G)>StoredBand)continue;
            static const FName Hand("Talon");
            FTouch Limit;
            Limit.First=Armour[S.FrameId]->Bones.Find(Hand);
            if(Limit.First<0)continue;
            Limit.Second=G.HeldPart;
            Limit.Hit.At=Target.Point(G.HeldPart,G.Grip);
            if(!Transit::Backstop(Bodies,Count,I,Owner,Dt,Limit,Bank,true))continue;
            if(Other.State!=&S)S.CopyOpponentFrom(*Other.State);
        }
    }
    // Another pilot's line or a second grip may have moved a common load.
    // Check the final committed poses before allowing any more traction.
    static void CheckPins(Pressure::FBody* Bodies,int32 Count,int32 Drivers)
    {
        for(int32 I=0;I<Drivers;++I){
            auto& S=*Bodies[I].State;
            auto& P=S.Physics;
            auto& G=P.Motion;
            if(G.HeldPart<0)continue;
            const int32 Owner=GripOwner(Bodies,Count,I);
            const auto Hand=P.Machine.LeftHand.TransformPosition(G.HandContact);
            if(Owner>=0){
                const auto& Target=Bodies[Owner].State->Physics.Animal;
                const auto Pin=Target.Point(G.HeldPart,G.Grip);
                if((Hand-Pin).SizeSquared()<=StoredBand*StoredBand){
                    if(P.PendingPalm.Hit()){
                        const auto Touch=P.PendingPalm;
                        P.PendingPalm=FBlow{};P.ClosingTime=0.f;
                        ++G.Grabs;
                        // Followers have already forwarded their local cues.
                        // Emit at the final material pin on the leader's track.
                        Bodies[0].State->Cues.Add({EBeat::Catch,Pin,.77f*(I?.68f:1.f),
                            Touch.Normal,Touch.Direction,Touch.Surface,S.FrameId,S.BeastId,0,0});
                        S.Say(ESignal::Gripped);
                        S.Jolt=.31f;P.Seat.Rate.X-=4.7;
                    }
                    continue;
                }
            }
            if(P.PendingPalm.Hit()&&G.GripTime<=0.f){
                P.ContinueReach();
                continue;
            }
            // No valid seated pose exists. Release the loaded cylinder
            // without scoring a throw or applying an impulse through air.
            ++G.LostPins;
            P.ReleaseGrip(.64f);
            G.ThrowTime=0.f;G.Throwing=false;
            if(S.Message==ESignal::Gripped)S.SignalTime=0.f;
            S.Emit(EBeat::Snapped,Hand,.52f);
        }
    }
    static bool Touch(FSounding& S,const Pressure::FBody& Target,Pressure::FTouch& Result)
    {
        const FExterior& Model=*Armour[S.FrameId];
        Pressure::FGraph Bones(Model.Bones);
        const auto& Hand=S.Physics.Machine;
        Bones.Place(FVector::ZeroVector,FRotator::ZeroRotator);
        // World space is exact below the wrist. The ancestors are not used.
        Bones.Apply("Talon",Hand.LeftHand);
        PoseHands::Fingers(Bones,0,Hand.Fingers[0]);
        Pressure::FBody Pad;
        Pad.Form=Pressure::EForm::Pilot;
        Pad.State=&S;
        static const FName Names[]={"Talon","KnuckleP","CurlP","ThumbP"};
        for(FName Name:Names){
            const int32 Id=Model.Bones.Find(Name);
            if(Id>=0)Pad.Add(Model.Link[Id],Bones.World(Id),Id);
        }
        return Pad.Count&&Pressure::Intersects(Pad,Target,FVector::ZeroVector,Result);
    }
}
// Finger pads are swept continuously. A glancing hook can instead meet the
// side of the fist before any of the four pad paths reach the opponent.
// Check the deployed digit surfaces and require an active closing stroke,
// so pushing a stationary wrist into the hull cannot score a punch.
bool PressContact(FSounding& S,const FMachine& Last,const FSwimmer& Before,float Dt,FBlow& Hit)
{
    const auto& Hand=S.Physics.Machine;
    const auto& Animal=S.Physics.Animal;
    if(!Animal.Bind||Dt<=0||Hit.Hit()||Hit.Obstacle()||!PrepareMachine(S.FrameId))return false;
    const FVector Effort=(Hand.Knuckles-Last.Knuckles)-(S.PilotV+S.Impulse)*Dt;
    if(Effort.SizeSquared()<FMath::Square(7.*Dt))return false;
    if((Effort|(S.Foe-S.Pilot).GetSafeNormal())<-Dt*1.5)return false;
    const auto& Mesh=*Armour[S.FrameId];
    Pressure::FGraph Bones(Mesh.Bones);
    Bones.Place(FVector::ZeroVector,FRotator::ZeroRotator);
    Bones.Apply("Press",Hand.Tool);
    PoseHands::Fingers(Bones,1,Hand.Fingers[1]);
    Pressure::FBody Punch,Target;
    Punch.Form=Pressure::EForm::Pilot;Punch.State=&S;
    static const FName Names[]={"KnuckleS","CurlS","ThumbS","Press"};
    for(FName Name:Names){
        const int32 Id=Mesh.Bones.Find(Name);
        if(Id>=0)Punch.Add(Mesh.Link[Id],Bones.World(Id),Id);
    }
    if(!Punch.Count)return false;
    Target.Creature(S);
    Pressure::FTouch Touch;
    if(!Pressure::Intersects(Punch,Target,FVector::ZeroVector,Touch))return false;
    const FVector Local=Hand.Tool.InverseTransformPosition(Touch.Hit.At);
    if(Local.Z>0.)return false;
    const FVector Pin=Animal.Link[Touch.Second].InverseTransformPosition(Touch.Hit.At);
    const FVector Flight=Touch.Hit.At-Last.Tool.TransformPosition(Local);
    const FVector Delta=Flight-(Touch.Hit.At-Before.Link[Touch.Second].TransformPosition(Pin));
    if((Delta|Effort.GetSafeNormal())<3.*Dt)return false;
    Hit=Touch.Hit;
    Hit.Surface=Touch.Second;
    Hit.Local=Pin;
    Hit.Direction=Flight.GetSafeNormal(1.e-9,Effort.GetSafeNormal());
    if((Hit.Normal|Hit.Direction)>0.)Hit.Normal=-Hit.Normal;
    return true;
}

bool CapturePalm(FSounding& S,const FMachine& Previous,const FSwimmer& Before,FBlow& Contact)
{
    if(!S.Physics.Animal.Bind||!PrepareMachine(S.FrameId))return false;
    auto& M=S.Physics.Machine;
    Pressure::FBody Beast;
    Beast.Creature(S);
    Pressure::FTouch First;
    if(!PalmSeat::Touch(S,Beast,First))return false;
    const FMachine Current=M;
    const auto& Part=S.Physics.Animal.Link[First.Second];
    const auto& Old=Before.Link[First.Second];
    const FVector LastPin=Part.TransformPosition(Old.InverseTransformPosition(Previous.LeftHand.GetLocation()));
    const FQuat Relative=(Part.GetRotation()*Old.GetRotation().Inverse()*Previous.LeftHand.GetRotation()).GetNormalized();
    auto PlaceAt=[&](double Phase){
        const FQuat Wrist=FQuat::Slerp(Relative,Current.LeftHand.GetRotation(),Phase).GetNormalized();
        M.Fingers[0]=float(FMath::Lerp(double(Previous.Fingers[0]),double(Current.Fingers[0]),Phase));
        M.LeftHand=FTransform(Wrist,FMath::Lerp(LastPin,Current.LeftHand.GetLocation(),Phase));
        M.Palm=M.LeftHand.TransformPosition(S.Frame().Pad);
    };
    double Low=0.,High=1.;
    for(int32 K=0;K<7;++K){
        const double Mid=.5*(Low+High);
        PlaceAt(Mid);
        Pressure::FTouch Probe;
        if(PalmSeat::Touch(S,Beast,Probe)){
            First=Probe;High=Mid;
        }else Low=Mid;
    }
    PlaceAt(Low);
    if(FVector::Distance(M.Palm,First.Hit.At)>5.84){
        M=Current;
        return false;
    }
    Contact=First.Hit;
    Contact.Surface=First.Second;
    Contact.Local=S.Physics.Animal.Link[First.Second].InverseTransformPosition(Contact.At);
    Contact.Direction=(Current.Palm-Previous.Palm).GetSafeNormal();
    Contact.When=High;
    M.UpperRate[0]*=.19;
    M.LowerRate[0]*=.19;
    // The skin on a moving thumb can touch while the housing would still
    // cross a horn after IK. Trial the exact fitted arm before committing.
    // A blocked reach stays open and can catch a later patch of real skin.
    auto& Grip=S.Physics.Motion;
    const auto Pending=Grip;
    const auto& Bone=S.Physics.Animal.Link[Contact.Surface];
    Grip.GripTrim=Grip.GripRoll=0.f;Grip.GripSpread=M.Fingers[0];
    Grip.CapturedWrist=(Bone.GetRotation().Inverse()*M.LeftHand.GetRotation()).GetNormalized();
    Grip.HeldPart=Contact.Surface;Grip.Grip=Contact.Local;Grip.GrabWindow=0.f;
    Grip.HandContact=M.LeftHand.InverseTransformPosition(Bone.TransformPosition(Contact.Local));
    Grip.GripTime=0.f;
    TideGrip::Align(S);
    // A docked dart can be the leading point while the fingers extend.
    // Check the actual carriage in the fitted pose before accepting the
    // palm. Otherwise the receiver can force the hand off the new pin on
    // the very same simulation step, leaving an empty grip under load.
    Pressure::FBody Cuff;
    Cuff.Driver(S);
    Beast.Before=&Before;
    Pressure::FTouch Touch;
    const auto Error=FVector::Distance(M.LeftHand.TransformPosition(Grip.HandContact),Bone.TransformPosition(Contact.Local));
    if(Error>.012||Pressure::Intersects(Cuff,Beast,FVector::ZeroVector,Touch)||
       !Transit::Room(Cuff,Beast)){
        Grip=Pending;M=Current;
        return false;
    }
    return true;
}
