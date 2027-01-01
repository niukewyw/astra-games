// Included at the end of Carapace.cpp. One owner for verified mesh trees,
// part hierarchies, and the narrow phase. All poses are in world metres.
namespace Carapace
{
    static TUniquePtr<FExterior> Armour[3];
    bool PrepareMachine(int32 FrameId)
    {
        if(FrameId<0||FrameId>2)return false;
        if(Armour[FrameId])return true;
        auto Trial=MakeUnique<FExterior>();
        if(!Trial->Load(FrameId,true)){
            UE_LOG(LogTemp,Error,TEXT("TIDE cannot bind m%02d collision surface to its render hierarchy"),FrameId+1);
            return false;
        }
        UE_LOG(LogTemp,Display,TEXT("TIDE m%02d collision surface %d triangles on %d moving parts"),FrameId+1,Trial->Total,Trial->Bones.Num);
        Armour[FrameId]=MoveTemp(Trial);
        return true;
    }
    static FTransform OffsetPose(const FTransform& Pose,FVector D)
    {
        return FTransform(Pose.GetRotation(),Pose.GetLocation()+D);
    }
    static void MoveWater(FWaterLoad& Load,FVector D)
    {
        for(int32 I=0;I<Load.Count;++I)Load.Sample[I].At+=D;
    }
    static void ShiftMachine(FMachine& M,FVector Delta)
    {
        for(FTransform* B:{&M.Spine,&M.Chest,&M.Head,&M.Tool,&M.LeftHand})
            *B=OffsetPose(*B,Delta);
        for(int32 I=0;I<2;++I)
            for(FTransform* B:{&M.Femur[I],&M.Tibia[I],&M.Ankle[I],&M.Shoulder[I],&M.Elbow[I]})
                *B=OffsetPose(*B,Delta);
        for(FVector* T:{&M.Knuckles,&M.Palm,&M.CutRoot,&M.CutTip,&M.CutMateBase,&M.CutMate,&M.HammerFace,&M.Muzzle,&M.Socket})
            *T+=Delta;
    }
    void TranslatePilot(FSounding& S,FVector Delta)
    {
        if(Delta.IsNearlyZero(1.e-10))return;
        FDynamics& P=S.Physics;
        FMachine& M=P.Machine;
        S.Pilot+=Delta;
        P.PilotCorrection+=Delta;
        P.PreviousPilot+=Delta;
        for(FStrider& F:P.Feet){
            F.Lock+=Delta;F.At+=Delta;F.Goal+=Delta;F.From+=Delta;
        }
        ShiftMachine(M,Delta);
        if(P.Line.Live)P.Line.Node[0]=M.Socket;
        MoveWater(P.MechWater,Delta);
    }
    void TranslateAnimal(FSounding& S,FVector Delta)
    {
        if(Delta.IsNearlyZero(1.e-10))return;
        FDynamics& P=S.Physics;
        S.Foe+=Delta;
        P.AnimalCorrection+=Delta;
        auto& A=P.Animal;
        for(int32 I=0;I<A.Num;++I){
            A.Link[I]=OffsetPose(A.Link[I],Delta);
            A.Landmark[I]+=Delta;
        }
        for(auto& F:A.Feet){
            F.Pin+=Delta;F.From+=Delta;F.Last+=Delta;
        }
        A.Anchor+=Delta;
        A.Crown+=Delta;
        A.SurfacePoint+=Delta;
        MoveWater(P.BeastWater,Delta);
    }
    namespace Pressure
    {
        // Mirrors the visible actor without any UObjects, material evaluation,
        // scale conversion or duplicated kinematics. PoseHands operates on both.
        struct FPart
        {
            FTransform Relative;
            bool Visible=true;
            void SetVisibility(bool Show){Visible=Show;}
            const FTransform& GetRelativeTransform()const{return Relative;}
        };
        struct FGraph
        {
            const FAbyssBind& Bind;
            mutable FPart Parts[FAbyssBind::Capacity];
            mutable FTransform Root;
            explicit FGraph(const FAbyssBind& Bones):Bind(Bones){
                for(int32 I=0;I<Bind.Num;++I)Parts[I].Relative=FTransform(FQuat::Identity,Bind.Local[I]);
            }
            FTransform World(int32 Id)const
            {
                if(Id<0)return Root;
                const auto Parent=World(Bind.Parent[Id]);
                const auto& P=Parts[Id].Relative;
                return FTransform((Parent.GetRotation()*P.GetRotation()).GetNormalized(),Parent.TransformPosition(P.GetLocation()));
            }
            FPart* Get(FName Id)const
            {
                const int32 Index=Bind.Find(Id);
                return Index<0?nullptr:&Parts[Index];
            }
            void Place(FVector Point,FRotator Rot)const{Root=FTransform(Rot,Point);}
            void Pose(FName Id,FRotator R,FVector D=FVector::ZeroVector)const
            {
                const int32 I=Bind.Find(Id);
                if(I>=0)Parts[I].Relative=FTransform(R,Bind.Local[I]+D);
            }
            void Apply(FName Id,const FTransform& ToWorld)const
            {
                const int32 I=Bind.Find(Id);
                if(I<0)return;
                const FTransform Parent=World(Bind.Parent[I]);
                Parts[I].Relative=FTransform((Parent.GetRotation().Inverse()*ToWorld.GetRotation()).GetNormalized(),
                        Parent.InverseTransformPosition(ToWorld.GetLocation()));
            }
        };
        struct FBounds
        {
            FVector Low,High;
            bool Overlaps(const FBounds& Other,const FVector& D)const
            {
                return High.X+D.X>=Other.Low.X&&Low.X+D.X<=Other.High.X&&High.Y+D.Y>=Other.Low.Y&&
                       Low.Y+D.Y<=Other.High.Y&&High.Z+D.Z>=Other.Low.Z&&Low.Z+D.Z<=Other.High.Z;
            }
        };
        struct FMember
        {
            const FShell* Surface;
            FTransform Pose;
            FBounds Box;
            int32 Id;
        };
        // Different trial bearings, rollback masks and the three sub-tick
        // queries regularly revisit a pair of unmoved links. Reuse a result
        // only inside this solver invocation and only for identical rigid
        // poses. The hash selects a slot, it never decides a collision.
        struct FPairMemo
        {
            struct FEntry
            {
                const FShell* Left=nullptr;
                const FShell* Right;
                FVector V,W,Here,Normal,Local;
                FQuat A,B;
                bool Blocked;
                static bool Same(const FVector& U,const FVector& T){
                    return U.X==T.X&&U.Y==T.Y&&U.Z==T.Z;
                }
                static bool Same(const FQuat& U,const FQuat& T){
                    return U.X==T.X&&U.Y==T.Y&&U.Z==T.Z&&U.W==T.W;
                }
            };
            struct FTable{FEntry Slot[512];FTable(){}};
            TUniquePtr<FTable> Table;
            bool Query(const FShell& A,const FTransform& L,const FShell& B,const FTransform& R,int32 Id,FBlow& Hit)
            {
                if(!Table)Table=MakeUnique<FTable>();
                const FVector V=L.GetLocation(),W=R.GetLocation();
                const auto Key=uint32(reinterpret_cast<uint64>(&A)>>4)*3137u+uint32(reinterpret_cast<uint64>(&B)>>4);
                const double Place=V.X*913.+V.Y*1277.+V.Z*673.+W.X*991.+W.Y*337.+W.Z*809.;
                const uint32 Cell=(Key+uint32(int32(Place)))*2654435769u;
                auto& E=Table->Slot[Cell>>23];
                // Bodies contain rigid metre-space transforms with unit scale.
                if(E.Left==&A&&E.Right==&B&&FEntry::Same(E.V,V)&&FEntry::Same(E.W,W)&&
                      FEntry::Same(E.A,L.GetRotation())&&FEntry::Same(E.B,R.GetRotation())){
                    if(E.Blocked){
                        Hit.Surface=Id;Hit.When=1.;Hit.At=E.Here;
                        Hit.Normal=E.Normal;Hit.Local=E.Local;
                    }
                    return E.Blocked;
                }
                E.Left=&A;E.Right=&B;E.V=V;E.W=W;
                E.A=L.GetRotation();E.B=R.GetRotation();
                E.Blocked=Pairs::Cross(A,L,B,R,Id,Hit);
                if(E.Blocked){E.Here=Hit.At;E.Normal=Hit.Normal;E.Local=Hit.Local;}
                return E.Blocked;
            }
        };
        enum class EForm:uint8{Pilot,Animal,Boat};
        struct FBody
        {
            FSounding* State=nullptr;
            EForm Form=EForm::Pilot;
            int32 Generation=1;
            int32 Count=0;
            uint8 Constrained=0;
            uint64 Stopped=0;
            bool Arrested=false,Returns=false,SeatTried=false,Rewound=false;
            bool Snagged=false;
            uint8 RestContact=0;
            // One substep only. A trapped tail and a hooked claw must not
            // spend their escape strokes pushing both bodies down together.
            uint8 HookLoad=0;
            uint64 SnagChain=0;
            FPairMemo* Memo=nullptr;
            bool Cross(const FBody& Other,const FShell& A,const FTransform& L,const FShell& B,const FTransform& R,int32 Id,FBlow& Hit)const
            {
                auto* Cells=Memo?Memo:Other.Memo;
                return Cells?Cells->Query(A,L,B,R,Id,Hit):Pairs::Cross(A,L,B,R,Id,Hit);
            }
            FVector Separate=FVector::ZeroVector,TouchPoint=FVector::ZeroVector,Request=FVector::ZeroVector;
            const FSwimmer* Before=nullptr;
            const FSwimmer* Requested=nullptr;
            FMember Member[FAbyssBind::Capacity];
            FBounds Box;
            FVector Shift=FVector::ZeroVector;
            void Add(const FShell& Skin,FTransform At,int32 Index)
            {
                const auto& Bound=Skin.Tree[0];
                const FVector Half=(FVector(Bound.Hi)-FVector(Bound.Lo))*.5;
                const FVector Centre=At.TransformPosition(FVector(Bound.Lo)+Half);
                using Pairs::FSpace;
                const FVector Radius=FSpace::Abs(At.TransformVectorNoScale({Half.X,0.,0.}))+
                    FSpace::Abs(At.TransformVectorNoScale({0.,Half.Y,0.}))+FSpace::Abs(At.TransformVectorNoScale({0.,0.,Half.Z}));
                const FBounds Part{Centre-Radius,Centre+Radius};
                if(!Count)Box=Part;
                else {Box.Low=Box.Low.ComponentMin(Part.Low);Box.High=Box.High.ComponentMax(Part.High);}
                Member[Count++]={&Skin,At,Part,Index};
            }
            void Driver(FSounding& S,bool IncludeLiveBolt=false)
            {
                Form=EForm::Pilot;State=&S;++Generation;
                const FExterior& Mesh=*Armour[S.FrameId];
                FGraph G(Mesh.Bones);
                PoseHands::Rig(G,S);
                PoseHands::Drive(G,S,S.Engine);
                static const FName Bolt("Bolt");
                for(int32 I=0;I<Mesh.Bones.Num;++I){
                    if(!G.Parts[I].Visible)continue;
                    if(!IncludeLiveBolt&&S.Physics.Line.Live&&Mesh.Bones.Id[I]==Bolt){
                        // Until the first release is accepted the full width
                        // of the dart still occupies its launch saddle. The
                        // cable solver may pay it out from that safe pose.
                        if(S.Physics.Line.Shoe.Set)continue;
                        G.Pose(Bolt,FRotator::ZeroRotator);
                    }
                    Add(Mesh.Link[I],G.World(I),I);
                }
            }
            void Creature(FSounding& S)
            {
                Form=EForm::Animal;State=&S;
                const auto& Animal=S.Physics.Animal;
                const auto& Mesh=*Hulls(Animal.Variant);
                for(int32 I=0;I<Animal.Num;++I)Add(Mesh.Link[I],Animal.Link[I],I);
            }
            void Ferry(FSounding& S)
            {
                Form=EForm::Boat;State=&S;
                const FDynamics& P=S.Physics;
                Add(Harbour(S.Region).Ferry,FTransform(FRotator(P.Pitch,P.HullYaw,P.Roll),{S.Boat.X,S.Boat.Y,P.Heave}),0);
            }
            double Mass()const
            {
                if(Form==EForm::Boat)return 2250.;
                if(Form==EForm::Pilot)return State->Frame().Mass*(State->Fastened?7.:1.);
                return State->Beast().Mass;
            }
            FVector Centre()const
            {
                return Form==EForm::Pilot?State->Pilot:Form==EForm::Animal?State->Foe:State->Boat;
            }
            FVector Velocity()const
            {
                return Form==EForm::Pilot?State->PilotV+State->Impulse:Form==EForm::Animal?State->FoeV:State->Physics.ShipV;
            }
            void Move(FVector Correction,FVector Speed,FVector Witness)
            {
                auto& S=*State;
                Shift+=Correction;++Generation;
                switch(Form){
                    case EForm::Pilot:
                        TranslatePilot(S,Correction);
                        S.Impulse+=Speed;
                        break;
                    case EForm::Animal:
                        TranslateAnimal(S,Correction);
                        S.FoeV+=Speed;
                        break;
                    case EForm::Boat:
                        // The ram already imparted its measured impulse.
                        // Keep the positional stop without counting it twice.
                        if(S.VesselHit<.999f)S.Physics.PushHull(S,Witness,Speed);
                        S.Boat+=Correction;
                        S.Physics.Wake+=Correction;
                        S.Physics.BoatCorrection+=Correction;
                        break;
                }
            }
        };

        struct FTouch
        {
            int32 First=0,Second=0;
            int32 Row=0,Col=0;
            FBlow Hit;
        };
        static bool Intersects(const FBody& A,const FBody& B,FVector Step,FTouch& Result)
        {
            const FVector D=A.Shift+Step-B.Shift;
            if(!A.Count||!B.Count||!A.Box.Overlaps(B.Box,D))return false;
            for(int32 I=0;I<A.Count;++I){
                const FMember& P=A.Member[I];
                if(!P.Box.Overlaps(B.Box,D))continue;
                const auto Pose=OffsetPose(P.Pose,D);
                for(int32 J=0;J<B.Count;++J){
                    const FMember& Q=B.Member[J];
                    if(!P.Box.Overlaps(Q.Box,D))continue;
                    if(A.Form==EForm::Pilot&&B.Form==EForm::Animal){
                        // The machine carries very long, narrow hydraulic fins.
                        // Query these triangles against the compact skin nodes.
                        if(!A.Cross(B,*Q.Surface,Q.Pose,*P.Surface,Pose,P.Id,Result.Hit))continue;
                        Result.Hit.Local=Pose.InverseTransformPosition(Result.Hit.At);
                    }else if(!A.Cross(B,*P.Surface,Pose,*Q.Surface,Q.Pose,P.Id,Result.Hit))continue;
                    Result.First=P.Id;Result.Second=Q.Id;
                    Result.Row=I;Result.Col=J;
                    Result.Hit.At+=B.Shift;
                    return true;
                }
            }
            return false;
        }
        static bool PalmPassage(const FBody& Parts,const FBody& Other);
        // A tool may have no previous sweep on the first tick of a
        // change. Keep the old sleeve folded until all new fittings can
        // occupy the receiving bay without displacing a neighbour.
        static void Handoff(FBody* Actors,int32 Count)
        {
            for(int32 I=0;I<Count;++I){
                auto& A=Actors[I];
                if(A.Form!=EForm::Pilot)continue;
                auto& S=*A.State;auto& P=S.Physics;
                P.RackBlocked=false;
                if(!P.Seated||P.LastSlide.Tool<0||P.Line.Live)continue;
                const bool Exchange=P.LastSlide.Tool!=S.Left&&S.Left==S.Requested&&
                    S.Extension<=0.f&&S.SwapDelay>0.f;
                // The knockdown and the last tick of a weapon exchange can
                // coincide. Retrying the cannon must not redeploy the same
                // obstructed fingers through a second entry condition.
                const bool Support=P.LastSlide.Tool==2&&P.Motion.Recovering()&&
                    (Exchange||(S.Left==2&&FCarriage(S).A<=.02));
                if(!Exchange&&!Support)continue;
                bool Opening=false;
                if(Support){
                    const int32 Palm=Armour[S.FrameId]->Bones.Find(FName("Talon"));
                    Opening=Palm>=0&&!(P.VisiblePrevious&(uint64(1)<<Palm));
                }
                if(!Exchange&&!Opening)continue;
                FBody NewParts;NewParts.State=A.State;NewParts.Form=A.Form;
                for(int32 K=0;K<A.Count;++K){
                    const auto& Part=A.Member[K];
                    if(!(P.VisiblePrevious&(uint64(1)<<Part.Id)))
                        NewParts.Add(*Part.Surface,Part.Pose,Part.Id);
                }
                if(!NewParts.Count)continue;
                for(int32 J=0;J<Count;++J)if(J!=I){
                    FTouch Hit;
                    if(!Intersects(NewParts,Actors[J],FVector::ZeroVector,Hit)&&
                       (!Opening||PalmPassage(NewParts,Actors[J])))continue;
                    if(Exchange){
                        S.Left=P.LastSlide.Tool;
                        S.SwapDelay=0.f;
                        P.DartLimit=S.Left==0?P.LastSlide.Dart:-1.f;
                    }
                    P.RackBlocked=true;
                    P.PalmInterlock=Opening;
                    A.Count=0;A.Driver(S);
                    break;
                }
            }
        }
        // A triangle contact has no meaningful penetration depth by itself.
        // Bracket the first clear configuration, then verify the entire skin
        // there. A grazing fin can clear sideways well before the body axis.
        // During an angular search, veto a pose on an actually intersecting
        // surface before starting the canonical whole-body clearance pass.
        // No cached answer grants clearance. No contact fields are changed.
        struct FBarrier
        {
            int32 Face[4]={-1,-1,-1,-1};
            FVector Last=FVector::ZeroVector;
            int32 Next=0;
            bool PendingPoint=false;
            static int32 Find(const FShell& Mesh,FVector Location)
            {
                constexpr double Eps=1.e-6;
                uint32 Stack[48]={0};
                int32 Pending=1;
                while(Pending){
                    const uint32 I=Stack[--Pending];
                    const auto& N=Mesh.Tree[I];
                    if(N.Lo.X>Location.X+Eps||N.Lo.Y>Location.Y+Eps||N.Lo.Z>Location.Z+Eps||
                       N.Hi.X<Location.X-Eps||N.Hi.Y<Location.Y-Eps||N.Hi.Z<Location.Z-Eps)continue;
                    if(!N.Count){
                        checkSlow(Pending<=46);
                        Stack[Pending++]=N.Right;
                        Stack[Pending++]=I+1;
                        continue;
                    }
                    for(uint32 J=N.Right;J<N.Right+N.Count;++J){
                        const auto& Tri=Mesh.Faces[J];
                        const FVector P(Mesh.Positions[Tri.A]),Q(Mesh.Positions[Tri.B]),R(Mesh.Positions[Tri.C]);
                        if(((Q-P)^(R-P)).SizeSquared()<1.e-24)continue;
                        const auto Nearest=OnFacet(Location,P,Q,R);
                        if((Location-Nearest).SizeSquared()<=Eps*Eps)return int32(J);
                    }
                }
                return -1;
            }
            void Note(FVector At)
            {
                Last=At;
                PendingPoint=true;
            }
            bool Blocks(const FShell& Left,const FTransform& L,const FShell& Right,const FTransform& R,FVector Seed)
            {
                if(PendingPoint||!Next){
                    const int32 Recent=Find(Right,PendingPoint?Last:Seed);
                    PendingPoint=false;
                    if(Recent>=0){
                        const int32 N=FMath::Min(Next,4);
                        bool Has=false;
                        for(int32 I=0;I<N;++I)if(Face[I]==Recent){Has=true;break;}
                        if(!Has)Face[(Next++)&3]=Recent;
                    }
                }
                const Pairs::FSpace ToLeft(R,L);
                for(int32 T=1;T<=FMath::Min(Next,4);++T){
                    const auto& Tri=Right.Faces[Face[(Next-T)&3]];
                    const Pairs::FFacet Test(ToLeft.Place(FVector(Right.Positions[Tri.A])),
                                             ToLeft.Place(FVector(Right.Positions[Tri.B])),
                                             ToLeft.Place(FVector(Right.Positions[Tri.C])));
                    FVector Witness;
                    if(Pairs::Against(Left,0,Test,Witness))return true;
                }
                return false;
            }
        };
        struct FContactPair
        {
            const FBody& A;
            const FBody& B;
            const FTouch& Touch;
            bool Whole=false;
            mutable FBarrier Barrier;
            bool Blocked(FVector Step)const
            {
                const FMember& P=A.Member[Touch.Row];
                const FMember& Q=B.Member[Touch.Col];
                const FVector D=A.Shift+Step-B.Shift;
                if(!P.Box.Overlaps(Q.Box,D))return false;
                const auto Pose=OffsetPose(P.Pose,D);
                FBlow Point;
                if(A.Form==EForm::Pilot&&B.Form==EForm::Animal){
                    if(Barrier.Blocks(*Q.Surface,Q.Pose,*P.Surface,Pose,Touch.Hit.Local))return true;
                    if(!A.Cross(B,*Q.Surface,Q.Pose,*P.Surface,Pose,Q.Id,Point))return false;
                    Barrier.Note(Pose.InverseTransformPosition(Point.At));
                    return true;
                }
                const auto Local=Q.Pose.InverseTransformPosition(Touch.Hit.At-B.Shift);
                if(Barrier.Blocks(*P.Surface,Pose,*Q.Surface,Q.Pose,Local))return true;
                if(!A.Cross(B,*P.Surface,Pose,*Q.Surface,Q.Pose,P.Id,Point))return false;
                Barrier.Note(Q.Pose.InverseTransformPosition(Point.At));
                return true;
            }
            bool Overlap(FVector Step)const
            {
                if(Blocked(Step))return true;
                if(!Whole)return false;
                FTouch Touching;
                return Intersects(A,B,Step,Touching);
            }
        };
        // A displaced root can meet the same obstruction in several directions.
        // This shortcut is for boolean vetoes only. Accepted shifts still test
        // all links, and the authoritative witness keeps canonical pair order.
        struct FObstruction
        {
            FTouch Last;
            const FShell* Left=nullptr;
            const FShell* Right=nullptr;
            FBarrier Barrier;
            bool Blocks(const FBody& A,const FBody& B,FVector Step)
            {
                if(Left&&Last.Row<A.Count&&Last.Col<B.Count&&
                    Left==A.Member[Last.Row].Surface&&Right==B.Member[Last.Col].Surface){
                    FContactPair Pair{A,B,Last,false,Barrier};
                    const bool Stopped=Pair.Blocked(Step);
                    Barrier=Pair.Barrier;
                    if(Stopped)return true;
                }
                FTouch Hit;
                if(!Intersects(A,B,Step,Hit))return false;
                Last=Hit;
                Left=A.Member[Hit.Row].Surface;
                Right=B.Member[Hit.Col].Surface;
                Barrier=FBarrier{};
                return true;
            }
        };
        static double Escape(const FContactPair& Pair,FVector N,double MaxStep)
        {
            double Low=0.,High=.075;
            for(;;){
                High=FMath::Min(High,MaxStep);
                if(!Pair.Overlap(N*High))break;
                if(High>=MaxStep)return DBL_MAX;
                Low=High;High*=2.;
            }
            for(int32 I=0;I<3&&High-Low>.016;++I){
                const double Probe=(Low+High)*.5;
                if(Pair.Overlap(N*Probe))Low=Probe;
                else High=Probe;
            }
            return High;
        }

        // Try to yield at a pitch/roll bearing first. A lever moving several
        // metres at the tip must not translate both entire bodies by the same
        // amount. The pivot is fixed and no member changes length or scale.
        struct FBearing
        {
            int32 Side;
            FVector Pivot,Elbow;
            FQuat ShoulderQ,ElbowQ;
            FVector Hinge()const{return Pivot+ShoulderQ.RotateVector(Elbow-Pivot);}
            FVector Point(FVector P)const{return Hinge()+ElbowQ.RotateVector(P-Elbow);}
            FTransform Pose(const FTransform& T,bool Upper)const
            {
                return Upper?FTransform((ShoulderQ*T.GetRotation()).GetNormalized(),Pivot):
                    FTransform((ElbowQ*T.GetRotation()).GetNormalized(),Point(T.GetLocation()));
            }
            FBearing Fraction(double X)const
            {
                return {Side,Pivot,Elbow,FQuat::Slerp(FQuat::Identity,ShoulderQ,X).GetNormalized(),
                    FQuat::Slerp(FQuat::Identity,ElbowQ,X).GetNormalized()};
            }
            void Apply(FSounding& S)const
            {
                auto& P=S.Physics;
                auto& M=P.Machine;
                const auto Relative=M.Chest.GetRotation().Inverse();
                auto& Upper=M.Shoulder[Side];auto& Lower=M.Elbow[Side];
                Upper=Pose(Upper,true);Lower=Pose(Lower,false);
                M.UpperLocal[Side]=(Relative*Upper.GetRotation()).GetNormalized();
                M.LowerLocal[Side]=(Relative*Lower.GetRotation()).GetNormalized();
                M.UpperRate[Side]*=.39;
                M.LowerRate[Side]*=.26;
                if(Side==0){
                    M.LeftHand=Pose(M.LeftHand,false);
                    for(FVector* Site:{&M.CutRoot,&M.CutTip,&M.CutMateBase,&M.CutMate,&M.HammerFace,&M.Palm,&M.Muzzle,&M.Socket})
                        *Site=Point(*Site);
                    M.HammerAxis=ElbowQ.RotateVector(M.HammerAxis);
                    M.Bore=ElbowQ.RotateVector(M.Bore);
                    if(P.Line.Live)P.Line.Node[0]=M.Socket;
                    if(S.Left==2){P.BoreHold=.21f;M.AimCosine=-1.;}
                }else{
                    M.Tool=Pose(M.Tool,false);
                    M.Knuckles=Point(M.Knuckles);
                }
            }
        };
        template<class TArc>
        static bool BrakeArm(FBody& A,const FBody& B,const FTouch& First,float Dt,TArc Validate)
        {
            if(A.Form!=EForm::Pilot)return false;
            auto& S=*A.State;
            auto& P=S.Physics;
            const auto& Bind=Armour[S.FrameId]->Bones;
            const int32 Role=Bind.Side[First.First];
            if(!Role||P.Motion.Down>.43f||P.Motion.Recovering())return false;
            const int32 Side=Role<0?0:1;
            if(!Side&&(P.Motion.GrabReach>.01f||P.Motion.GrabWindow>0.f||P.Motion.HeldPart>=0||P.Motion.ThrowTime>0.f))return false;
            if(A.Constrained&(1<<Side))return false;
            if(!Side&&S.Left==2&&P.Trigger>.08f)P.BoreHold=.36f;
            A.Constrained|=uint8(1<<Side);
            const auto& M=P.Machine;
            const auto& Upper=M.Shoulder[Side];const auto& Fore=M.Elbow[Side];
            const FVector Hinge=Fore.GetLocation(),Pivot=Upper.GetLocation();
            const FQuat PrevA=(P.StartUpper[Side]*Upper.GetRotation().Inverse()).GetNormalized();
            const FQuat PrevB=(P.StartLower[Side]*Fore.GetRotation().Inverse()).GetNormalized();
            const FBearing Rest{Side,Pivot,Hinge,PrevA,PrevB};
            const int32 Sign=Side?1:-1;
            const bool Shoulder=Role==Sign;
            // Only test the affected chain while looking for its stop.
            FObstruction Sleeve;
            auto Clear=[&](const FBearing& Trial,FVector Motion=FVector::ZeroVector){
                if(!Side&&S.Left==1&&S.Extension>.94f){
                    if(Trial.Point(M.CutTip).Z<FTideFrame::Floor+.025)return false;
                    if(S.FrameId==2&&Trial.Point(M.CutMate).Z<FTideFrame::Floor+.025)return false;
                    if(S.FrameId==1&&Trial.Point(M.HammerFace).Z<FTideFrame::Floor+.025)return false;
                }
                FBody Test;
                for(int32 I=0;I<A.Count;++I){
                    const auto& Part=A.Member[I];
                    if(Bind.Side[Part.Id]*Sign<=0)continue;
                    const auto Pose=Trial.Pose(OffsetPose(Part.Pose,A.Shift),Bind.Side[Part.Id]==Sign);
                    Test.Add(*Part.Surface,Pose,Part.Id);
                }
                FTouch Ignored;
                // The bearing carries two meshes on a separate chest branch.
                // Re-evaluate it for the trial shoulder angle, including the
                // rotor's current phase. A clear wrist need not clear the rim.
                if(Trial.ShoulderQ.AngularDistance(FQuat::Identity)>1.e-8){
                    static const FName PortCap("CapP"),StarboardCap("CapS");
                    const int32 Cap=Bind.Find(Side?StarboardCap:PortCap);
                    for(int32 K=0;K<A.Count;++K)if(A.Member[K].Id==Cap){
                        const auto& Base=A.Member[K].Pose;
                        const auto Chest=M.Chest.GetRotation();
                        const auto Local=(Chest.Inverse()*Trial.ShoulderQ*Upper.GetRotation()).GetNormalized();
                        const auto Actuator=S.FrameId==1?
                            PoseHands::FCuff{PoseHands::Shroud(S,S.Engine,Side,Local),FVector::ZeroVector}:
                            PoseHands::CarryCuff(S.FrameId,Side,Local);
                        const auto Target=Chest*Actuator.Angles.Quaternion();
                        const FVector Seat=S.FrameId==1?Base.GetLocation():Upper.GetLocation()+Chest.RotateVector(Actuator.Offset);
                        const auto Delta=(Target*Base.GetRotation().Inverse()).GetNormalized();
                        const auto PivotAt=Base.GetLocation();
                        for(int32 J=K;J<A.Count;++J){
                            const auto& Part=A.Member[J];
                            if(Part.Id!=Cap&&Bind.Parent[Part.Id]!=Cap)continue;
                            const auto Turn=(Delta*Part.Pose.GetRotation()).GetNormalized();
                            const FVector Point=Seat+A.Shift+Delta.RotateVector(Part.Pose.GetLocation()-PivotAt);
                            Test.Add(*Part.Surface,FTransform(Turn,Point),Part.Id);
                        }
                        break;
                    }
                }
                Test.State=A.State; Test.Form=A.Form;
                if(Sleeve.Blocks(Test,B,Motion)||!Validate(Test,Motion))return false;
                if(!Side&&S.FrameId==1&&S.Left==1){
                    // Stopping the hammer on a crest changes its path past
                    // the compressor. The cuff follows the upper arm while
                    // the hand follows the elbow. Test those two final poses.
                    static const FName Collar("CapP");
                    const int32 Rim=Bind.Find(Collar);
                    const FMember* RimPart=nullptr;
                    for(int32 K=0;K<Test.Count;++K)if(Test.Member[K].Id==Rim){RimPart=&Test.Member[K];break;}
                    FTransform Fixed;
                    if(RimPart)Fixed=RimPart->Pose;
                    else for(int32 K=0;K<A.Count;++K)if(A.Member[K].Id==Rim){
                        RimPart=&A.Member[K];Fixed=OffsetPose(RimPart->Pose,A.Shift);break;
                    }
                    if(RimPart)for(int32 K=0;K<Test.Count;++K){
                        const auto& Moved=Test.Member[K];
                        if(Bind.Side[Moved.Id]>-2)continue;
                        if(Pairs::Cross(*Moved.Surface,Moved.Pose,*RimPart->Surface,Fixed,Moved.Id,Ignored.Hit))return false;
                    }
                }
                // An externally free stop can fold the tool through the
                // pilot's own chest or opposite arm. Exclude the bolted
                // shoulder socket. Work in the unshifted frame of A.
                static const FName Helmet(TEXT("Head")),Plate(TEXT("Hull")),Hips(TEXT("Pelvis"));
                for(int32 I=0;I<Test.Count;++I){
                    const FMember& Moving=Test.Member[I];
                    if(Bind.Side[Moving.Id]*Sign<2)continue;
                    const auto Pose=OffsetPose(Moving.Pose,-A.Shift);
                    for(int32 J=0;J<A.Count;++J){
                        const FMember& Station=A.Member[J];
                        if(!Moving.Box.Overlaps(Station.Box,-A.Shift))continue;
                        const int32 Other=Bind.Side[Station.Id]*Sign;
                        if(Other>0)continue;
                        const auto& Name=Bind.Id[Station.Id];
                        if(!Other&&Name!=Helmet&&Name!=Plate&&Name!=Hips)continue;
                        if(Pairs::Cross(*Moving.Surface,Pose,*Station.Surface,Station.Pose,Moving.Id,Ignored.Hit))return false;
                    }
                }
                return true;
            };
            // A trailing hand can slide past the rail while the operator is
            // running. Only its idle servo gives here. A punch, grapple,
            // winch under load or raised guard keeps its own action response.
            const bool IdleHand=Side==0 ? S.Left==0&&!P.Line.Live :
                S.Shock<=0.f&&P.Motion.ThrowTime<=0.f&&P.Motion.HeldPart<0;
            const bool Passive=B.Form==EForm::Boat&&IdleHand&&
                !S.Switching()&&S.CatchTime<=0.f&&S.Sweep<=0.f&&S.Dash<=0.f&&
                S.Charge<=0.f&&S.Recoil<=0.f&&S.Brace<.01f&&S.Block<.05f&&P.Motion.Down<.01f;
            auto Buffer=[&](FBearing Trial){
                if(Passive){
                    // A resting palm brushes a ferry under little load.
                    // Limit rotation relative to the accepted orientation,
                    // even when the trial torques oppose the running swing.
                    const double Angle=FMath::Max(Trial.ShoulderQ.AngularDistance(PrevA),
                        Trial.ElbowQ.AngularDistance(PrevB));
                    const double Allow=Dt*S.Frame().Servo*2.65;
                    if(Angle>Allow){
                        Trial.ShoulderQ=FQuat::Slerp(PrevA,Trial.ShoulderQ,Allow/Angle).GetNormalized();
                        Trial.ElbowQ=FQuat::Slerp(PrevB,Trial.ElbowQ,Allow/Angle).GetNormalized();
                    }
                }
                return Trial;
            };
            auto Commit=[&](const FBearing& Candidate){
                double Low=0.,High=1.;
                for(int32 I=0;I<5;++I){
                    const double Mix=.5*(Low+High);
                    if(Clear(Buffer(Candidate.Fraction(Mix))))High=Mix;else Low=Mix;
                }
                Buffer(Candidate.Fraction(High)).Apply(S);
                A.Count=0;A.Shift=FVector::ZeroVector;
                A.Driver(S);
                ++P.ContactSteps;
                return true;
            };
            // A thrown animal can land astride the forward knuckle. Do
            // not park the arm in the tooth gap on first contact. Use the
            // last lawful elbow and take the hanging load towards the pilot.
            const bool Falling=S.FrameId==2&&B.Form==EForm::Animal&&B.State->Physics.InAir&&
                B.State->Physics.Animal.Variant==1&&B.State->Move==ELeviathan::Exposed&&B.State->Physics.Depth>3.;
            // A hanging arm can ride along the side of the animal. Yield a
            // forward load, or an incoming side sweep against the forearm.
            const bool Loaded=S.FrameId==0&&B.Form==EForm::Animal&&B.State->Physics.Animal.Variant==0&&
                Role==2&&(B.State->Move==ELeviathan::Rake||B.State->Move==ELeviathan::Exposed||
                    M.Chest.GetRotation().UnrotateVector(Upper.GetRotation().RotateVector(-FVector::UpVector)).X>.68)&&
                (FMath::Max(P.PassageLoad[0],P.PressureTime[0])>.007f||
                    (B.State->Move==ELeviathan::Hunt&&P.Motion.GrabReach<.04f&&S.Brace<.06f&&S.Shock<=0.f));
            if(Side&&(Falling||Loaded)&&!P.Line.Live&&P.Motion.HeldPart<0&&P.Motion.ThrowTime<=0.f){
                const auto HitBone=B.State->Physics.Animal.Bind->Role[First.Second];
                if(HitBone==EAbyssPart::Head||HitBone==EAbyssPart::Maw){
                    const FVector Back=(A.Centre()-B.Centre()).GetSafeNormal2D();
                    const FVector Out=M.Chest.GetRotation().RotateVector(FVector::RightVector);
                    const FVector Radius=First.Hit.At-Rest.Hinge();
                    const auto Axis=(Radius^(Back+.45*Out)).GetSafeNormal();
                    if(!Axis.IsNearlyZero()){
                        const auto Roll=FQuat(Axis,Dt*2.3);
                        const FBearing Step{Side,Pivot,Hinge,PrevA,(Roll*PrevB).GetNormalized()};
                        if(Clear(Step)){
                            Step.Apply(S);
                            A.Count=0;A.Shift=FVector::ZeroVector;
                            A.Driver(S);++P.ContactSteps;
                            return true;
                        }
                    }
                }
            }
            if(Clear(Rest))return Commit(Rest);
            const FVector At=First.Hit.At;
            const FVector Reach=At-(Shoulder?Pivot:Hinge);
            const FVector StaticArm=Shoulder?Pivot+PrevA.RotateVector(At-Pivot):Rest.Point(At);
            const FVector Approach=StaticArm-At;
            const FVector Radial=(A.Centre()-B.Centre()).GetSafeNormal2D();
            const double Limit=FMath::Min(.09,Dt*(Side?7.7:8.2)*S.Frame().Servo);
            const double Rate=PrevB.AngularDistance(FQuat::Identity);
            auto Direct=[&](FVector Away,double Angle){
                const FVector Axis=(Reach^Away).GetSafeNormal();
                if(Axis.IsNearlyZero())return false;
                const FQuat Turn(Axis,Angle);
                const FBearing Trial=Buffer({Side,Pivot,Hinge,Shoulder?Turn:FQuat::Identity,Turn});
                if(!Clear(Trial))return false;
                return Commit(Trial);
            };
            if(Approach.SizeSquared()>.0001&&Direct(Approach,FMath::Min(Limit*1.42,FMath::Max(Limit*.33,Rate*1.4))))return true;
            if(Direct(Radial,Limit))return true;
            FVector Direction=First.Hit.Normal;
            if((Direction|(Approach+Radial*.37))<0.)Direction=-Direction;
            if(Direct(Direction,Limit))return true;
            // The long right gauntlet can hook a feeler if the shoulder
            // is trapped. Only turn a hand that is outboard of the elbow
            // while leaving the previous upper-arm angle intact.
            if(S.FrameId==0&&Side&&!Shoulder&&B.Form==EForm::Animal&&B.State->Physics.Animal.Variant==2&&
               B.State->Physics.Animal.Bind->Role[First.Second]==EAbyssPart::Palp&&
               ((Rest.Point(M.Knuckles)-Rest.Hinge())|M.Spine.GetRotation().RotateVector(FVector::RightVector))>0.){
                const auto Pin=Rest.Hinge();
                const auto ReachRest=At-Pin;
                const auto Stroke=FMath::Min(.038,4.1*Dt);
                for(auto Force:{Direction,Radial,-Direction}){
                    const auto Axis=(ReachRest^Force).GetSafeNormal();
                    if(Axis.IsNearlyZero())continue;
                    const auto Turn=(FQuat(Axis,Stroke)*PrevB).GetNormalized();
                    const FBearing Roll{Side,Pivot,Hinge,PrevA,Turn};
                    if(!Clear(Roll))continue;
                    Roll.Apply(S);
                    A.Count=0;A.Shift=FVector::ZeroVector;
                    A.Driver(S);++P.ContactSteps;
                    return true;
                }
            }
            // When a snout is resting on the right gauntlet, the frame
            // has one more degree of freedom. Rotate around the forearm
            // and elbow from the last seated stop instead of steering
            // both bearings from an already blocked extension.
            if(S.FrameId==1&&Side&&B.Form==EForm::Animal&&B.State->Physics.Animal.Variant==1&&
               (P.PressureTime[0]>.014f||S.Recoil>0.f)){
                const auto RoleHit=B.State->Physics.Animal.Bind->Role[First.Second];
                if(RoleHit==EAbyssPart::Maw||RoleHit==EAbyssPart::Head){
                    const auto N=At-Rest.Hinge();
                    const double RateStop=FMath::Min(.033,3.6*Dt);
                    for(const auto& Force:{Direction,Radial,FVector::DownVector,-Direction}){
                        const auto Axis=(N^Force).GetSafeNormal();
                        if(Axis.IsNearlyZero())continue;
                        const auto T=FQuat(Axis,RateStop);
                        for(bool Whole:{false,true}){
                            const FBearing Roll{Side,Pivot,Hinge,Whole?T*PrevA:PrevA,T*PrevB};
                            if(!Clear(Roll))continue;
                            Roll.Apply(S);
                            A.Count=0;A.Shift=FVector::ZeroVector;
                            A.Driver(S);++P.ContactSteps;
                            return true;
                        }
                    }
                }
            }
            // A jaw advancing against an already arrested arm can overlap
            // even its previous angle. Remove the angular component and
            // let the remaining closing motion go into the stance.
            if(Rate>.003&&(Clear(Rest,Radial*.27)||Clear(Rest,Radial*.75)||
                    Clear(Rest,Direction.GetSafeNormal2D()*.48))){
                Rest.Apply(S);
                A.Count=0;A.Shift=FVector::ZeroVector;
                A.Driver(S);
                ++P.ContactSteps;
                return true;
            }
            return false;
        }
        // Neighbouring shell plates may already be joined in the bind pose.
        // Cache those seams from the actual hulls. A displaced branch must
        // not gain a new crossing with an originally separate surface.
        struct FFoldSeams
        {
            uint64 Joined[FSwimmer::Count]{};
            explicit FFoldSeams(const FExterior& Geometry)
            {
                const auto& Bones=Geometry.Bones;
                for(int32 I=0;I<Bones.Num;++I){
                    const FTransform Left(FQuat::Identity,Bones.Rest[I]);
                    for(int32 J=0;J<I;++J){
                        const FTransform Right(FQuat::Identity,Bones.Rest[J]);
                        FBlow Hit;
                        if(!Pairs::Cross(Geometry.Link[I],Left,Geometry.Link[J],Right,I,Hit))continue;
                        Joined[I]|=uint64(1)<<J;
                        Joined[J]|=uint64(1)<<I;
                    }
                }
            }
        };
        static const FFoldSeams& FoldSeams(int32 Kind)
        {
            if(Kind==0){static const FFoldSeams First(*Hulls(0));return First;}
            if(Kind==1){static const FFoldSeams Second(*Hulls(1));return Second;}
            static const FFoldSeams Third(*Hulls(2));return Third;
        }
        uint64 JoinedAtRest(int32 Kind,int32 Part)
        {
            if(Kind<0||Kind>2||Part<0||Part>=FSwimmer::Count)return 0;
            return FoldSeams(Kind).Joined[Part];
        }
        // Support of an actual UTH shell in bind-local coordinates.
        // Queried at preparation only. The BVH prunes vertices that cannot
        // improve the current bound, including densely carved head plates.
        double LocalSupport(int32 Kind,int32 Part,FVector Direction)
        {
            const auto& Skin=Hulls(Kind)->Link[Part];
            const auto Bound=[&](uint32 I){
                const auto& N=Skin.Tree[I];
                return Direction.X*(Direction.X>=0.?N.Hi.X:N.Lo.X)+
                       Direction.Y*(Direction.Y>=0.?N.Hi.Y:N.Lo.Y)+
                       Direction.Z*(Direction.Z>=0.?N.Hi.Z:N.Lo.Z);
            };
            uint32 Stack[48]={0};
            int32 Pending=1;
            double Reach=FVector(Skin.Positions[0])|Direction;
            while(Pending){
                const uint32 I=Stack[--Pending];
                if(Bound(I)<=Reach)continue;
                const auto& Node=Skin.Tree[I];
                if(!Node.Count){
                    const bool Left=Bound(I+1)>Bound(Node.Right);
                    Stack[Pending++]=Left?Node.Right:I+1;
                    Stack[Pending++]=Left?I+1:Node.Right;
                    continue;
                }
                for(uint32 T=Node.Right;T<Node.Right+Node.Count;++T){
                    const auto& F=Skin.Faces[T];
                    for(const uint32 V:{F.A,F.B,F.C})
                        Reach=FMath::Max(Reach,FVector(Skin.Positions[V])|Direction);
                }
            }
            return Reach;
        }
        bool ClearFold(const FSwimmer& Pose,uint64 Changed,bool Rigid,int32* Obstructed)
        {
            if(!Pose.Bind||Pose.Variant<0||Pose.Variant>2)return false;
            if(!Changed)return true;
            const auto& Seams=FoldSeams(Pose.Variant);
            const auto& Skin=*Hulls(Pose.Variant);
            FBody Bounds;
            for(int32 I=0;I<Pose.Num;++I)Bounds.Add(Skin.Link[I],Pose.Link[I],I);
            for(int32 I=Pose.Num-1;I>=0;--I){
                if(!(Changed&(uint64(1)<<I)))continue;
                const uint64 Skip=Seams.Joined[I]|(Rigid?Changed:0);
                for(int32 J=0;J<Pose.Num;++J){
                    const uint64 Bit=uint64(1)<<J;
                    if(I==J||(Skip&Bit)||(J>I&&(Changed&Bit)))continue;
                    if(!Bounds.Member[I].Box.Overlaps(Bounds.Member[J].Box,FVector::ZeroVector))continue;
                    FBlow Hit;
                    if(!JointContact(Pose,I,J,Hit))continue;
                    if(Obstructed)*Obstructed=I;
                    return false;
                }
            }
            return true;
        }
        // When a long extremity sweeps across an obstacle, find the angular
        // stop on the branch that carried the contact. In particular, a
        // lateral fluke strike should not drag the entire convoy sideways.
        // Only rotate about world up. This preserves planted heights and the
        // clearance already established for each tip above the sea floor.
        static bool YieldBranch(FBody& A,const FBody& Other,int32 Part,FVector At,float Dt)
        {
            if(A.Arrested||A.Form!=EForm::Animal||!A.Before)return false;
            auto& S=*A.State;
            auto& K=S.Physics.Animal;
            const auto& Old=*A.Before;
            if(K.Bind!=Old.Bind||Part<=0||K.Num!=Old.Num||Dt<=0.)return false;
            const auto& B=*K.Bind;
            using E=EAbyssPart;
            const auto Role=B.Role[Part];
            const bool Tail=Role==E::Tail||Role==E::Fluke;
            const bool Fin=Role==E::Fan||Role==E::Fin;
            const bool Loose=K.Variant==1&&(Role==E::Paw||Role==E::Wrist||Role==E::Hook||Role==E::Thumb||Role==E::Fore);
            if(!Tail&&!Fin&&!Loose)return false;
            if(S.Physics.Motion.HeldPart>=0)return false;
            // Select the nearest useful hinge, not the end of the tail.
            int32 Root=Part;
            while(Root>0){
                const int32 Parent=B.Parent[Root];
                if(Parent<=0||(At-K.Link[Root].GetLocation()).Size2D()>=22.)break;
                if(Tail?B.Role[Parent]!=E::Tail:!Loose||B.Role[Root]==E::Fore)break;
                Root=Parent;
            }
            if(Root<=0||(A.Stopped&(uint64(1)<<Root)))return false;
            // The impulse was just measured on this branch. Preserve its
            // local strike point through this one positional solve only.
            // Another limb on the same hull remains free to yield.
            if(Other.Form==EForm::Boat&&S.VesselHit>=.999f&&S.HitBoat){
                const int32 Striker=S.Physics.LastContact.Surface;
                if(Striker>0&&Striker<K.Num){
                    for(int32 I=Striker;I>0;I=B.Parent[I])if(I==Root)return false;
                }
            }
            const FVector Pivot=K.Link[Root].GetLocation(),Arm=At-Pivot;
            const double R=Arm.Size2D();
            if(R<4.)return false;
            const auto OldPoint=Old.Link[Part].TransformPosition(K.Link[Part].InverseTransformPosition(At));
            const FVector Tangent=(FVector::UpVector^Arm).GetSafeNormal2D();
            const double Travel=(OldPoint-At+Other.Velocity()*Dt)|Tangent;
            if(FMath::Abs(Travel)<.012)return false;
            const double Angle=FMath::Clamp(Travel/R*1.35,-5.1*Dt,5.1*Dt);
            const int32 Parent=B.Parent[Root];
            const auto Relative=K.Link[Parent].GetRotation().Inverse();
            const auto Hinge=(Relative*K.Link[Root].GetRotation()).GetNormalized();
            const auto TestQ=(Relative*FQuat(FVector::UpVector,Angle)*K.Link[Root].GetRotation()).GetNormalized();
            const double Limit=FMath::DegreesToRadians(Tail?28.:Fin?24.:48.);
            if(TestQ.AngularDistance(FQuat::Identity)>FMath::Max(Limit,Hinge.AngularDistance(FQuat::Identity)+.0001))return false;
            uint64 Chain=uint64(1)<<Root;
            for(int32 I=Root+1;I<K.Num;++I)if(Chain&(uint64(1)<<B.Parent[I]))Chain|=uint64(1)<<I;
            A.Stopped|=Chain;
            auto Rotate=[&](FQuat Q,int32 I){
                const auto& T=K.Link[I];
                return FTransform((Q*T.GetRotation()).GetNormalized(),Pivot+Q.RotateVector(T.GetLocation()-Pivot));
            };
            auto Clear=[&](double Portion){
                const FQuat Turn(FVector::UpVector,Angle*Portion);
                FBody Test;
                Test.Form=EForm::Animal;Test.State=&S;
                for(int32 I=Root;I<K.Num;++I)if(Chain&(uint64(1)<<I))Test.Add(*A.Member[I].Surface,Rotate(Turn,I),I);
                FTouch Ignore;
                return !Intersects(Test,Other,FVector::ZeroVector,Ignore);
            };
            if(!Clear(1.))return false;
            double Low=0.,High=1.;
            for(int32 Iter=0;Iter<3;++Iter){
                const double Fraction=(Low+High)*.5;
                if(Clear(Fraction))High=Fraction;else Low=Fraction;
            }
            const FQuat Turn(FVector::UpVector,Angle*High);
            FSwimmer Proposed=K;
            for(int32 I=Root;I<K.Num;++I)if(Chain&(uint64(1)<<I))Proposed.Link[I]=Rotate(Turn,I);
            if(!ClearFold(Proposed,Chain,true))return false;
            K.Angular[Root]*=.23;
            for(int32 I=Root;I<K.Num;++I){
                if(!(Chain&(uint64(1)<<I)))continue;
                K.Link[I]=Proposed.Link[I];
                K.Landmark[I]=K.Point(I,B.Tip[I]);
            }
            K.RefreshExposure(S);
            A.Count=0;A.Shift=FVector::ZeroVector;A.Creature(S);++A.Generation;
            ++S.Physics.ContactSteps;
            return true;
        }
        // A swimmer can land a toe on the other side of a claw. Give
        // the hinged chain first refusal before pushing the two torsos.
        // Search in 3D because neither side of the XY tangent may be free.
        template<class Permit>
        static bool FreeHinge(FBody& A,const FBody& Other,int32 Part,FVector At,float Dt,Permit&& Allowed,
            FVector ReturnStroke=FVector::ZeroVector,FVector Facet=FVector::ZeroVector)
        {
            if(A.Form!=EForm::Animal||Part<=0||A.Arrested||!A.Before||Dt<=0)return false;
            auto& S=*A.State;auto& P=S.Physics;auto& K=P.Animal;
            if(!K.Bind||K.Bind!=A.Before->Bind||P.Depth<-20.f||S.Move==ELeviathan::Sunk)return false;
            const bool Rail=Other.Form==EForm::Boat;
            if(Rail){
                // A descending hook can touch a second rail as it clears the
                // first. Fold off this impact before braking the entire body.
                const bool Falling=S.Move==ELeviathan::Recover&&P.VerticalSpeed<0.f;
                if(!P.InAir||P.Depth<0.f||P.PinnedParts()||S.Boss<=0.f||Other.State->Shell<=0.f||
                   K.Variant!=1||K.Bind->Role[Part]!=EAbyssPart::Hook||
                   (!Falling&&FMath::Max(P.PressureTime[1],P.PassageLoad[1])<.06f))return false;
            }else if(Other.Form!=EForm::Animal||P.PressureTime[1]<.013f||P.Motion.HeldPart>=0)return false;
            using E=EAbyssPart;
            const auto& B=*K.Bind;
            const auto Role=B.Role[Part];
            const bool Foot=Role==E::Toe||Role==E::Heel||Role==E::Paw;
            const bool Tail=Role==E::Tail||Role==E::Fluke;
            if(!Foot&&!Tail&&Role!=E::Hook&&Role!=E::Thumb&&Role!=E::Wrist)return false;
            int32 Root=Part;
            const int32 Mid=B.Parent[Part];
            if(Mid<=0)return false;
            if(Foot||Role==E::Hook||Role==E::Thumb||(K.Link[Part].GetLocation()-At).SizeSquared()<75.)Root=Mid;
            // A free terminal hook can fold off a rail without levering the
            // whole shoulder, flipping the torso or moving the ferry.
            if(Rail||(Tail&&B.Role[Root]!=E::Tail))Root=Part;
            const int32 Parent=B.Parent[Root];
            if(Parent<0)return false;
            const auto& Initial=*A.Before;
            const auto Base=K.Link[Root].GetLocation();
            const FVector Reach=At-Base;
            const double Radius=Reach.Size();
            if(Radius<2.)return false;
            uint64 Chain=uint64(1)<<Root;
            for(int32 I=Root+1;I<K.Num;++I)if(Chain&(uint64(1)<<B.Parent[I]))Chain|=uint64(1)<<I;
            // A step can flex by at most one actuator budget per slice.
            const auto OldPoint=Initial.Link[Part].TransformPosition(K.Link[Part].InverseTransformPosition(At));
            const auto Approach=OldPoint-At+Other.Velocity()*Dt;
            const auto Out=(S.Foe-Other.Centre()).GetSafeNormal2D();
            const auto Up=FVector::UpVector;
            const auto Side=Up^Out;
            const auto Local=K.Link[Parent].GetRotation().Inverse();
            const auto Limit=FMath::Max((Local*K.Link[Root].GetRotation()).AngularDistance(FQuat::Identity)+.0001,
                FMath::DegreesToRadians(Tail?30.:Foot?44.:56.));
            const double Rate=Foot?4.8:Tail?3.1:4.1;
            const double Span=Dt*Rate;
            const double Step=FMath::Clamp(Approach.Size()/Radius*1.25,Span*.58,Span);
            const auto& Shell=*Hulls(K.Variant);
            const bool Grounded=P.Depth>=-4.8f;
            FSwimmer Candidate=K;
            const auto Try=[&](FVector Target){
                const auto Axis=(Reach^Target).GetSafeNormal();
                if(Axis.IsNearlyZero())return false;
                const FQuat Delta(Axis,Step);
                auto Q=(Delta*K.Link[Root].GetRotation()).GetNormalized();
                const auto Before=Initial.Link[Root].GetRotation();
                const double Error=Before.AngularDistance(Q);
                if(Error>Span)Q=FQuat::Slerp(Before,Q,Span/Error).GetNormalized();
                if((Local*Q).AngularDistance(FQuat::Identity)>Limit)return false;
                const auto Turn=(Q*K.Link[Root].GetRotation().Inverse()).GetNormalized();
                FBody Test;Test.State=&S;Test.Form=EForm::Animal;
                for(int32 I=Root;I<K.Num;++I){
                    if(!(Chain&(uint64(1)<<I)))continue;
                    const auto& T=K.Link[I];
                    auto& Pose=Candidate.Link[I];
                    Pose=FTransform((Turn*T.GetRotation()).GetNormalized(),Base+Turn.RotateVector(T.GetLocation()-Base));
                    FVector Contact;
                    if(Grounded&&Carapace::Below(Candidate,I,FTideFrame::Floor-.001,Contact))return false;
                    Test.Add(Shell.Link[I],Pose,I);
                }
                FTouch Hit;
                if(Intersects(Test,Other,FVector::ZeroVector,Hit))return false;
                if(!Grounded&&Carapace::KeelRoom(Candidate,.05)<-.001)return false;
                if(Rail){
                    const auto OldLocal=Initial.Link[Parent].GetRotation().Inverse()*Before;
                    if(OldLocal.AngularDistance(Local*Q)>Dt*5.25||
                       (Local*Q).AngularDistance(FQuat::Identity)>FMath::DegreesToRadians(36.))return false;
                    Test.Before=A.Before;
                    if(!Allowed(Test))return false;
                }
                if(!ClearFold(Candidate,Chain,true))return false;
                if(Foot&&K.Variant!=1){
                    int32 Id=0;
                    for(int32 I=1;I<K.Num&&Id<6;++I){
                        const auto R=B.Role[I];
                        if(K.Variant==2?R!=E::Toe:R!=E::Paw&&R!=E::Heel)continue;
                        if(B.Parent[I]<=0||B.Parent[B.Parent[I]]<=0)continue;
                        if(I==Part){
                            auto& F=K.Feet[Id];
                            F.Pin=Base+Turn.RotateVector(F.Pin-Base);F.From=F.Pin;
                            F.Bearing=false;
                            break;
                        }
                        ++Id;
                    }
                }
                for(int32 I=Root;I<K.Num;++I)if(Chain&(uint64(1)<<I)){
                    K.Link[I]=Candidate.Link[I];K.Landmark[I]=K.Point(I,B.Tip[I]);
                }
                K.Angular[Root]*=.27;
                K.RefreshExposure(S);
                A.Count=0;A.Shift=FVector::ZeroVector;A.Creature(S);++A.Generation;
                ++P.ContactSteps;
                return true;
            };
            if(Rail){
                // A rail normal guides the search only. Acceptance uses the
                // actual surfaces swept from the last displayed pose.
                const auto Along=Other.Member[0].Pose.TransformVectorNoScale(FVector(1.,0.,0.)).GetSafeNormal2D();
                const auto Near=FMath::ClosestPointOnSegment(At,Other.Centre()-Along*22.,Other.Centre()+Along*22.);
                const auto Away=(At-Near).GetSafeNormal2D(1.e-8,Out);
                const auto Inward=ReturnStroke.GetSafeNormal(1.e-8,Away);
                const auto Face=(Inward|Facet)<0.?-Facet:Facet;
                return Try(ReturnStroke)||Try(Away+Face)||Try(Away)||Try(Up);
            }
            return Try(Approach)||Try(Out+Up*.64)||Try(Up)||Try(Side+Up*.37)||
                   Try(Up*.37-Side)||Try(Out-Up*.72);
        }
        static bool Unhook(FBody& A,const FBody& Other,int32 Part,FVector At,float Dt)
        {
            return Other.Form==EForm::Animal&&FreeHinge(A,Other,Part,At,Dt,[](const FBody&){return true;});
        }
        // The previous physics slice has a known admissible pose. In a
        // multi-point jam (for example a blade inside a bent elbow), stop
        // the angular drive instead of searching for the far side of the arm.
        // Rigid translation is still solved for both bodies by their masses.
        static bool StopArticulation(FBody& A)
        {
            if(A.Arrested||A.Form==EForm::Boat)return false;
            auto& S=*A.State;
            auto& P=S.Physics;
            if(P.Motion.HeldPart>=0||P.Motion.GrabWindow>0.f||P.Motion.GrabReach>.01f||P.Motion.ThrowTime>0.f)return false;
            if(A.Form==EForm::Animal){
                if(!A.Before||A.Before->Bind!=P.Animal.Bind)return false;
                const auto& Prev=*A.Before;
                auto D=S.Foe-Prev.Anchor;
                const bool Launch=P.InAir||FMath::Abs(P.VerticalSpeed)>2.1f||S.Move==ELeviathan::Breach;
                if(Launch&&FMath::Abs(P.Depth-Prev.Altitude)>.015f)D.Z=P.Depth-Prev.Altitude;
                else P.Depth=Prev.Altitude;
                if(D.SizeSquared()>36.)return false;
                auto& K=P.Animal;
                // Retain a pending surfacing cue, even if the final few
                // centimetres of the ascent were stopped by the hull.
                const bool Up=K.Surfaced;
                const double Phase=K.Swim;
                K=Prev;K.Anchor=S.Foe;K.Surfaced=Up;K.Swim=Phase;
                for(int32 I=0;I<K.Num;++I){
                    K.Link[I]=OffsetPose(K.Link[I],D);K.Landmark[I]+=D;
                    K.Angular[I]*=.37;
                }
                for(auto& F:K.Feet){F.Pin+=D;F.From+=D;F.Last+=D;}
                K.SurfacePoint+=D;K.Crown+=D;
                K.Altitude=P.Depth;
                ++P.BodyStops;
                K.RefreshExposure(S);
                A.Count=0;A.Shift=FVector::ZeroVector;A.Creature(S);++A.Generation;
            }else{
                const auto D=S.Pilot-P.StartPilot;
                if(!P.StartMachine.Primed||D.SizeSquared()>36.)return false;
                auto& M=P.Machine;
                const auto Current=M;
                // A chest may keep falling after a hand has seated. Do not
                // substitute a rigidly translated pose below its finger plane.
                if(S.FrameId==1&&P.Motion.Down>.55f){
                    const double TravelDown=P.StartMachine.Chest.GetLocation().Z-M.Chest.GetLocation().Z;
                    if(TravelDown>0.&&FMath::Min(P.StartMachine.WristPlane[0],P.StartMachine.WristPlane[1])<TravelDown+.004)
                        return false;
                }
                M=P.StartMachine;M.SlicePass=Current.SlicePass;M.SlicePhase=Current.SlicePhase;
                ShiftMachine(M,Current.Chest.GetLocation()-M.Chest.GetLocation());
                M.Spine=Current.Spine;
                M.ChestLocal=(M.Spine.GetRotation().Inverse()*M.Chest.GetRotation()).GetNormalized();
                for(int32 I=0;I<2;++I){
                    M.Femur[I]=Current.Femur[I];M.Tibia[I]=Current.Tibia[I];M.Ankle[I]=Current.Ankle[I];
                }
                M.ChestRate*=.37;M.NeckRate*=.4;
                for(int32 I=0;I<2;++I){M.UpperRate[I]*=.33;M.LowerRate[I]*=.26;}
                if(S.Left==2){P.BoreHold=.14f;M.AimCosine=-1.;}
                if(P.Line.Live)P.Line.Node[0]=M.Socket;
                A.Constrained=3;++P.ArmStops;
                A.Count=0;A.Shift=FVector::ZeroVector;A.Driver(S);
            }
            A.Arrested=true;
            ++P.ContactSteps;
            return true;
        }
        // If both sides touch at once a tiny move that releases one tooth can
        // trap the other. Clip only the relative displacement of this pair.
        // The two roots still carry their common centre-of-mass motion.
        static bool CheckStep(FBody& A,FBody& B,FTouch& Contact,float Dt)
        {
            if((A.Returns&&B.Returns)||(!A.Arrested&&!B.Arrested))return false;
            const auto Travel=[](FBody& C){
                const auto& P=C.State->Physics;
                const FVector Origin=C.Form==EForm::Boat?P.PreviousHull.GetLocation():
                    C.Form==EForm::Animal?(C.Before?C.Before->Anchor:C.Centre()):P.StartPilot;
                auto D=Origin-C.Centre();D.Z=0.;return D;
            };
            const FVector D=Travel(A)-Travel(B);
            if(D.SizeSquared()>7.84)return false;
            FTouch Ignore;
            bool Fit=!Intersects(A,B,D,Ignore);
            if(!Fit){
                // If the leg was stopped during a swing, preserve the stance
                // and arrest the swing as well. Never change a grip target.
                auto StepBack=[](FBody& Body){
                    if(!Body.Arrested||Body.Form!=EForm::Pilot)return;
                    auto& S=*Body.State;auto& P=S.Physics;
                    auto& M=P.Machine;
                    const auto Pass=M.SlicePass;
                    const auto Phase=M.SlicePhase;
                    M=P.StartMachine;P.StallHips();
                    M.SlicePhase=Phase;M.SlicePass=Pass;
                    const FVector U=S.Pilot-P.StartPilot;
                    ShiftMachine(M,U);
                    for(int32 L=0;L<2;++L){
                        auto& F=P.Feet[L];
                        F=P.StartFeet[L];F.At+=U;F.Goal+=U;F.From+=U;F.Lock+=U;
                    }
                    if(P.Line.Live)P.Line.Node[0]=M.Socket;
                    Body.Count=0;Body.Shift=FVector::ZeroVector;Body.Driver(S);
                };
                StepBack(A);StepBack(B);
                Fit=!Intersects(A,B,D,Ignore);
            }
            if(!Fit){
                // The last safe roots may still appear crossed when a lunging
                // swimmer has risen through a different body this slice.
                // Resolve vertical motion at that contact, never by a huge
                // shove along the horizontal centre line.
                const auto Heave=[](FBody& Body){
                    if(!Body.Arrested||Body.Form!=EForm::Animal||!Body.Before)return;
                    auto& S=*Body.State;auto& P=S.Physics;auto& K=P.Animal;
                    const float Altitude=Body.Before->Altitude;
                    const double Delta=Altitude-P.Depth;
                    if(FMath::Abs(Delta)<1.e-5||FMath::Abs(Delta)>2.)return;
                    const FVector Lift(0.,0.,Delta);
                    for(int32 I=0;I<K.Num;++I){
                        K.Link[I]=OffsetPose(K.Link[I],Lift);K.Landmark[I]+=Lift;
                    }
                    for(auto& F:K.Feet){F.Pin+=Lift;F.From+=Lift;F.Last+=Lift;}
                    K.SurfacePoint+=Lift;K.Crown+=Lift;
                    P.Depth=K.Altitude=Altitude;
                    P.VerticalSpeed*=.49f;
                    K.RefreshExposure(S);
                    Body.Count=0;Body.Shift=FVector::ZeroVector;Body.Creature(S);++Body.Generation;
                };
                Heave(A);Heave(B);
                Fit=!Intersects(A,B,D,Ignore);
            }
            A.Returns=B.Returns=true;
            if(!Fit){++A.Generation;return true;}
            FObstruction Blocker;
            double Low=0.,High=1.;
            for(int32 I=0;I<4;++I){
                const double Portion=.5*(Low+High);
                if(Blocker.Blocks(A,B,D*Portion))Low=Portion;
                else High=Portion;
            }
            const double Weight=B.Mass()/(A.Mass()+B.Mass());
            const FVector Axis=D.GetSafeNormal2D();
            const double Closing=FMath::Clamp(-((A.Velocity()-B.Velocity())|Axis),0.,55.);
            const FVector ReturnVelocity=Axis*(Closing+.24*FMath::Min(16.,D.Size2D()/FMath::Max(.001,double(Dt))));
            A.Move(D*(High*Weight),ReturnVelocity*Weight,Contact.Hit.At);
            B.Move(D*(-High*(1.-Weight)),ReturnVelocity*(Weight-1.),Contact.Hit.At);
            return true;
        }
        // When the socket brushes a floating obstacle, the carriage can
        // retreat along its guide before the torso is forced to move.
        static bool SeatDart(FBody& A,const FBody& B,int32 Id,float Dt)
        {
            if(A.Form!=EForm::Pilot||A.SeatTried)return false;
            auto& S=*A.State;auto& P=S.Physics;
            if(S.Left!=0||P.Line.Live||P.WaitingAtGuide||P.Motion.HeldPart>=0)return false;
            const auto& Mesh=*Armour[S.FrameId];
            static const FName Bolt("Bolt"),Fairlead("Fairlead");
            if(Mesh.Bones.Id[Id]!=Bolt&&Mesh.Bones.Id[Id]!=Fairlead)return false;
            A.SeatTried=true;
            const float Setting=P.DartLimit;
            const float Old=float(FCarriage(S).SafetyTravel);
            float High=S.FrameId==0?10.2f:S.FrameId==1?10.7f:8.4f;
            // A contact may compress the slide, never teleport the guide
            // to its end stop. Transfer any excess travel to the shoulder.
            if(P.Seated&&P.LastSlide.Tool==0)
                High=FMath::Min(High,FMath::Max(Old,P.LastSlide.Dart+Dt*70.f));
            // With no travel left, arrest the bearing or the heavy
            // body itself. A loaded claw stays visible at the stop.
            if(High-Old<.006f)return false;
            auto Clear=[&](float Value){
                P.DartLimit=Value;
                FGraph G(Mesh.Bones);
                PoseHands::Rig(G,S);
                FBody Test;
                for(FName Name:{Bolt,Fairlead,FName("Winch")}){
                    const int32 I=Mesh.Bones.Find(Name);
                    if(I>=0&&G.Parts[I].Visible)Test.Add(Mesh.Link[I],G.World(I),I);
                }
                FTouch Touch;
                return !Intersects(Test,B,FVector::ZeroVector,Touch);
            };
            if(!Clear(High)){P.DartLimit=Setting;return false;}
            float Low=Old;
            for(int32 I=0;I<6;++I){
                const float Mid=.5f*(Low+High);
                if(Clear(Mid))High=Mid;else Low=Mid;
            }
            P.DartLimit=High;
            A.Shift=FVector::ZeroVector;A.Count=0;A.Driver(S);
            ++P.ContactSteps;
            return true;
        }
        // The solver still separates both meshes by the full distance.
        // Split that displacement and its impulse by the same effective
        // inertia. A non-ramming appendage transfers one loaded branch, not
        // the entire animal. Keep the original mass for the trunk, head,
        // unknown shapes and the full duration of a direct ferry ram.
        static double JointShare(const FBody& A,const FBody& B,int32 Part)
        {
            double Active=A.Mass();
            // Passing a ferry with a loose wrist transfers a fraction of
            // the rig's inertia. Measured on all three hulls. Keep full
            // loading during attacks, holds, bracing, dashes and falls.
            if(A.Form==EForm::Pilot&&B.Form==EForm::Boat&&Part>=0){
                const auto& Driver=*A.State;
                const auto& Bones=Armour[Driver.FrameId]->Bones;
                const auto& Motion=Driver.Physics.Motion;
                if(Part<Bones.Num&&Bones.Side[Part]&&Driver.Recoil<=0.f&&Driver.Sweep<=0.f&&
                   !Driver.Fastened&&Driver.Brace<=0.f&&Driver.Dash<=0.f&&!Driver.Linked&&
                   !Driver.Physics.Throw&&!Driver.Physics.Line.Live&&Motion.Down<.05f&&Motion.GrabReach<.01f&&
                   Motion.HeldPart<0&&Motion.ThrowTime<=0.f&&Motion.GrabWindow<=0.f){
                    const auto Name=Bones.Id[Part];
                    static const FName DistalP("CurlP"),DistalS("CurlS"),DigitP("ThumbP"),DigitS("ThumbS");
                    static const FName ProximalP("KnuckleP"),ProximalS("KnuckleS");
                    static const FName PalmP("Talon"),PalmS("Press");
                    if(Name==DistalP||Name==DistalS||Name==DigitP||Name==DigitS||
                       Name==ProximalP||Name==ProximalS||Name==PalmP||Name==PalmS)Active*=.235;
                }
            }
            if(A.Form==EForm::Animal && B.Form==EForm::Boat &&
               A.State->Move!=ELeviathan::Rush && B.State->VesselHit<.05f){
                const auto& Animal=A.State->Physics.Animal;
                if(Animal.Bind && Part>=0 && Part<Animal.Num){
                    using E=EAbyssPart;
                    switch(Animal.Bind->Role[Part]){
                    case E::Other:case E::Body:case E::Neck:case E::Head:
                    case E::Maw:case E::Shell:break;
                    default:Active*=.33;break;
                    }
                }
            }
            // Flood cancels hull propulsion and free drift. Let the living
            // contact take the relative correction as the wreck settles,
            // so a recovering claw cannot keep dragging a fully flooded hull.
            if(B.Form==EForm::Boat&&B.State->Shell<=0&&B.State->Page==EWatch::Loss)
                Active*=1.-FMath::SmoothStep(.64,1.,B.State->Physics.FloodTime*.23);
            return B.Mass()/(Active+B.Mass());
        }
        static bool Joint(FBody& A,FBody& B,float Dt,int32 Pass)
        {
            TIDE_METER(Joint);
            FTouch Result;
            if(!Intersects(A,B,FVector::ZeroVector,Result))return false;
            if(B.Form==EForm::Boat){
                const int32 Source=A.Form==EForm::Pilot?A.State->FrameId:3+A.State->BeastId;
                B.State->Physics.FerryLoadMask|=uint8(1u<<Source);
            }
            const FVector Separating=(A.Centre()-B.Centre()).GetSafeNormal2D();
            A.TouchPoint=B.TouchPoint=Result.Hit.At;
            A.Separate+=Separating;B.Separate-=Separating;
            if(A.Form==EForm::Animal&&B.Form==EForm::Animal&&A.State->Boss>0.f&&B.State->Boss>0.f){
                const auto L=A.State->Physics.Animal.Bind->Role[Result.First];
                const auto R=B.State->Physics.Animal.Bind->Role[Result.Second];
                using E=EAbyssPart;
                auto Tail=[](E V){return V==E::Tail||V==E::Fluke;};
                auto Claw=[](const FBody& Actor,E V){
                    return V==E::Hook||V==E::Thumb||(V==E::Paw&&Actor.State->Physics.Animal.Variant==2);
                };
                if(Tail(L)&&Claw(B,R)){A.HookLoad|=1;B.HookLoad|=2;}
                if(Tail(R)&&Claw(A,L)){B.HookLoad|=1;A.HookLoad|=2;}
            }
            if(A.Form==EForm::Animal&&B.Form==EForm::Animal&&A.State->Boss<=0.f&&B.State->Boss<=0.f){
                A.RestContact|=uint8(1u<<B.State->BeastId);
                B.RestContact|=uint8(1u<<A.State->BeastId);
            }
            if(SeatDart(A,B,Result.First,Dt)||SeatDart(B,A,Result.Second,Dt))return true;
            // The flexible fin loads at the outboard shoulder first. Feed
            // that moment back to the next damped stroke; do not relocate
            // the surface in the current collision pass.
            if(!Pass&&Dt>0.f&&A.Form==EForm::Pilot&&B.Form==EForm::Animal&&A.State->FrameId==2&&
               FMath::Abs(Armour[A.State->FrameId]->Bones.Side[Result.First])==1){
                auto& Skin=B.State->Physics.Animal;
                const int32 FinIndex=Result.Second;
                if(Skin.Variant==1&&Skin.Bind&&Skin.Bind->Role[FinIndex]==EAbyssPart::Fluke&&
                   !B.State->Physics.PinnedParts()&&!A.State->Physics.Line.Live&&B.State->Boss>0.f&&
                   A.State->Physics.Motion.GrabReach<.04f&&A.State->Playing()){
                    const auto Parent=Skin.Bind->Parent[FinIndex];
                    const auto Reach=Result.Hit.At-Skin.Link[FinIndex].GetLocation();
                    const auto Dir=(Result.Hit.At-A.Centre()).GetSafeNormal2D();
                    const auto Torque=Reach^Dir;
                    const auto Axis=Skin.Link[Parent].GetRotation().Inverse().RotateVector(Torque.GetSafeNormal());
                    const auto Approach=A.Velocity()-B.Velocity();
                    // Active recoil of a living fin: request at least .42 rad/s
                    // before damping if both trunks are still in contact.
                    const auto Demand=FMath::Clamp((Approach|Dir)/FMath::Max(Torque.Size(),6.),.42,1.55);
                    auto& Drive=Skin.Angular[FinIndex];
                    Drive=(Drive+Axis*FMath::Max(Demand-(Axis|Drive),0.)).GetClampedToMaxSize(1.78);
                }
            }
            if(BrakeArm(A,B,Result,Dt,[](const FBody&,FVector){return true;}))return true;
            if(YieldBranch(A,B,Result.First,Result.Hit.At,Dt)||YieldBranch(B,A,Result.Second,Result.Hit.At,Dt))return true;
            if(!Pass&&(Unhook(A,B,Result.First,Result.Hit.At,Dt)||Unhook(B,A,Result.Second,Result.Hit.At,Dt)))return true;
            FVector Centre=B.Centre();
            if(B.Form==EForm::Boat){
                const FVector Axis=FRotator(0,B.State->Physics.HullYaw,0).Vector();
                Centre=FMath::ClosestPointOnSegment(A.Centre(),Centre-Axis*20.,Centre+Axis*21.);
            }
            const FVector Radial=(A.Centre()-Centre).GetSafeNormal2D(1.e-8,FVector::RightVector);
            FVector N=Radial;
            const FContactPair Pair{A,B,Result,Pass>=3};
            double Amount=Escape(Pair,Radial,Pass<20?1.26:255.);
            const FVector Relative=A.Velocity()-B.Velocity();

            if(Pass<20&&Amount>.31){
                const auto Prefer=[&](FVector Normal){
                    if((Normal|Radial)<.15||(Normal|N)>.975)return;
                    const double Other=Escape(Pair,Normal,FMath::Min(Amount*.85,1.41));
                    if(Other<Amount){N=Normal;Amount=Other;}
                };
                FVector Dir=Result.Hit.Normal.GetSafeNormal2D();
                if((Dir|Radial)<0.)Dir=-Dir;
                Prefer((Dir+Radial*.26).GetSafeNormal2D());
                Prefer((-Relative).GetSafeNormal2D());
                if(Amount>.7){
                    Prefer(Radial.RotateAngleAxis(58.,FVector::UpVector));
                    Prefer(Radial.RotateAngleAxis(-58.,FVector::UpVector));
                }
            }
            // The radial axis can trap a hook between two legs. Search
            // along the tangent and the direction the hook entered before
            // allowing any displacement larger than a single step.
            if(Pass<20&&Amount>.57){
                auto Along=[&](FVector Axis,double Stop){
                    const double Limit=FMath::Min(Stop,Amount*.92);
                    if(Limit<.022||(Axis|N)>.985)return;
                    if(Pair.Overlap(Axis*Limit))return;
                    const double Other=Escape(Pair,Axis,Limit);
                    if(Other<Amount){N=Axis;Amount=Other;}
                };
                const FVector Tangent=FVector::UpVector^Radial;
                Along(Tangent,1.27);Along(-Tangent,1.27);
                const FVector Axis=Result.Hit.Normal.GetSafeNormal2D();
                if(!Axis.IsNearlyZero()){Along(Axis,.81);Along(-Axis,.81);}
                if(Amount>.56){
                    for(double Angle:{28.,-28.,77.,-77.,109.,-109.,137.,-137.,180.})
                        Along(Radial.RotateAngleAxis(Angle,FVector::UpVector),FMath::Abs(Angle)>95?.96:1.74);
                }
            }
            if(Pass<12&&A.State->Physics.Seated&&B.State->Physics.Seated&&(Amount>Dt*69.+.26||Pass==4)){
                const bool First=StopArticulation(A);
                const bool Second=StopArticulation(B);
                if(First||Second){
                    const double Ratio=JointShare(A,B,Result.First);
                    const FVector Push=Radial*FMath::Clamp(15.1-(Relative|Radial),0.,52.);
                    A.Move(FVector::ZeroVector,Push*Ratio,Result.Hit.At);
                    B.Move(FVector::ZeroVector,-Push*(1.-Ratio),Result.Hit.At);
                    return true;
                }
                if(CheckStep(A,B,Result,Dt))return true;
            }
            if(Amount>255.){
                for(double Angle:{0.,45.,-45.,90.,-90.,135.,-135.,180.}){
                    const auto Axis=Radial.RotateAngleAxis(Angle,FVector::UpVector);
                    const auto Other=Escape(Pair,Axis,FMath::Min(Amount*.92,5.4));
                    if(Other<Amount){N=Axis;Amount=Other;}
                }
                if(Amount>255.){N=Radial;Amount=Escape(Pair,Radial,255.);}
                if(Amount>255.)return false;
            }
            if(A.Form==EForm::Pilot&&B.Form==EForm::Animal&&Amount>A.State->Physics.Slip){
                A.State->Physics.MachinePart=Result.First;
                A.State->Physics.AnimalPart=Result.Second;
                A.State->Physics.Slip=float(Amount);
            }
            const double Share=JointShare(A,B,Result.First);
            const double Inward=FMath::Clamp(-(Relative|N),0.,72.);
            // Coupled contacts need a small clearance beyond the last
            // triangle. The fresh broad phase below catches adjacent plates.
            const FVector Correction=N*(Amount+FMath::Min(.082,(Pass?.015:.003)+Amount*(Pass?.32:.018)));
            // Angular movement can be closing even when the two centres
            // are stationary. Absorb a fraction of that closing speed in
            // the dampers so the next step does not drive the same contact.
            const bool Loaded=A.State->Physics.Motion.HeldPart>=0||A.State->Physics.Motion.GrabWindow>0.f||A.State->Physics.Motion.GrabReach>.01f;
            const double Bias=Loaded?.014:.21;
            const double Target=FMath::Min(Loaded?.72:8.5,Amount*Bias/FMath::Max(.001,double(Dt)));
            const FVector Push=N*(Inward*1.02+FMath::Max(0.,Target-FMath::Max(0.,Relative|N)));
            A.Move(Correction*Share,Push*Share,Result.Hit.At);
            B.Move(-Correction*(1.-Share),-Push*(1.-Share),Result.Hit.At);
            ++A.State->Physics.ContactSteps;
            return true;
        }
        // Friction contacts are non-convex. A jaw caught behind an elbow
        // can have a much shorter path back in time than in *any* spatial
        // direction. Reject a runaway projection before presentation. Recheck
        // against unaffected neighbours and expand to them only when needed.
        // The visible weapon slide, vertical motion and foot anchors are part
        // of this transaction, not merely the three root transforms.
        static bool Restore(FBody& Actor,FSounding& S,bool Temporal=false)
        {
            auto& P=S.Physics;
            if(!P.Seated)return false;
            switch(Actor.Form){
            case EForm::Pilot:{
                // A reaching hand has no partner until capture. Its full rig
                // can yield to pressure while the input window stays open.
                if(!P.StartMachine.Primed||(!Temporal&&P.Motion.HeldPart>=0))return false;
                const FVector Shift=P.StartPilot-S.Pilot;
                S.Pilot=P.PreviousPilot=P.StartPilot;
                P.PilotCorrection+=Shift;
                MoveWater(P.MechWater,Shift);
                const auto Slash=P.Machine.SlicePass;
                const auto Phase=P.Machine.SlicePhase;
                P.Machine=P.StartMachine;P.StallHips();
                P.Machine.SlicePass=Slash;P.Machine.SlicePhase=Phase;
                P.Machine.ChestRate*=.6;
                for(int32 I=0;I<2;++I){
                    P.Feet[I]=P.StartFeet[I];
                    P.Machine.UpperRate[I]*=.45;
                    P.Machine.LowerRate[I]*=.31;
                }
                if(P.Line.Live)P.Line.Node[0]=P.Machine.Socket;
                // During launch and docking the receiver, guide and
                // winding drum form one bearing. Rewinding just the arm
                // leaves the drum advancing into the very same obstacle.
                // The drum can still turn after the tip is seated as the last
                // slack is taken up. Preserve its displayed angle regardless
                // of which other limb first triggered the rollback.
                if(!S.Left&&P.LastSlide.Tool==0)P.Line.PaidOut=P.StartDrum;
                // A retraction may be clear in the proposed wrist pose yet
                // occupy the other body when the arm itself is arrested.
                // Reject its handoff together with that step. The operator's
                // requested slot remains queued for the next free bearing.
                if(Temporal&&!P.Line.Live&&P.LastSlide.Tool>=0&&P.LastSlide.Tool!=S.Left){
                    S.Left=P.LastSlide.Tool;
                    S.SwapDelay=0.f;
                    P.RackBlocked=true;
                    P.DartLimit=S.Left==0?P.LastSlide.Dart:-1.f;
                }
                if(P.LastSlide.Tool==S.Left){
                    S.Extension=P.LastSlide.Stroke;
                    P.Motion.EdgeReturn=P.LastSlide.Edge;
                    P.Motion.BufferSlide=P.LastSlide.Recoil;
                    P.RailBack=P.LastSlide.Travel;
                    if(!S.Left&&!P.Line.Live){
                        P.DartLimit=P.LastSlide.Dart;
                        P.WaitingAtGuide=!P.LastSlide.Received;
                    }
                }
                if(S.Left==2){P.BoreHold=.17f;P.Machine.AimCosine=-1.;}
                break;
            }
            case EForm::Animal:{
                if(!Actor.Before||Actor.Before->Bind!=P.Animal.Bind||(!Temporal&&P.Motion.HeldPart>=0))return false;
                const FVector Shift=Actor.Before->Anchor-S.Foe;
                P.AnimalCorrection+=Shift;
                MoveWater(P.BeastWater,Shift);
                P.Animal=*Actor.Before;
                S.Foe=P.Animal.Anchor;
                P.Depth=P.Animal.Altitude;
                P.VerticalSpeed*=.57f;
                for(int32 I=0;I<P.Animal.Num;++I)P.Animal.Angular[I]*=.44;
                P.Animal.RefreshExposure(S);
                break;
            }
            case EForm::Boat:{
                const auto Centre=P.PreviousHull.GetLocation();
                const FVector Shift=FVector(Centre.X,Centre.Y,0.)-S.Boat;
                S.Boat+=Shift;P.Wake+=Shift;P.BoatCorrection+=Shift;
                const auto R=P.PreviousHull.GetRotation().Rotator();
                // A rejected normal displacement cannot store velocity for
                // replay on the next clear tick. Conserve the tangent.
                const FVector Bound=Actor.Shift.GetSafeNormal2D(1.e-8,Actor.Separate.GetSafeNormal2D());
                const double Blocked=P.ShipV|Bound;
                if((Shift|Bound)*Blocked<0.)
                    P.ShipV+=Bound*(FMath::Clamp(Blocked,-18.,18.)-Blocked);
                // Keep the wave response for a free heel recovery. Only a
                // witnessed block can absorb pitch and vertical motion.
                if(Bound.SizeSquared2D()>0.){
                    if(FRotator::NormalizeAxis(P.Pitch-R.Pitch)*P.Buoy.Rate.X>0.)P.Buoy.Rate.X=0.;
                    if((P.Heave-Centre.Z)*P.Buoy.Rate.Z>0.)P.Buoy.Rate.Z=0.;
                }
                // Preserve a pending kick from PushHull for the next step.
                const double RejectedRoll=FRotator::NormalizeAxis(P.Roll-R.Roll);
                if(RejectedRoll*P.Buoy.Rate.Y>0.)P.Buoy.Rate.Y=0.;
                P.Heave=Centre.Z;P.Pitch=R.Pitch;P.Roll=R.Roll;
                P.HullYaw+=float(FRotator::NormalizeAxis(R.Yaw-P.HullYaw));
                P.Buoy.Pos={P.Pitch,P.Roll,P.Heave};
                break;
            }}
            ++P.Arrests;
            return true;
        }
        // Berths are part of the same contact island as a pressure hull.
        // Build the static triangle sets only for a swim close to a bank.
        struct FBerth
        {
            FBody Skin;
            void Load(int32 Region)
            {
                if(Skin.Count)return;
                const auto& Port=Harbour(Region);
                const FTransform At(FQuat::Identity,FVector::ZeroVector);
                Skin.Add(Port.Gate,At,0);
                if(Region)Skin.Add(Port.Shore,At,1);
                else for(int32 Bank:{-1,1})for(int32 I=-2;I<=2;++I){
                    const FTransform Dock(FRotator(0.,Bank>0?0.:180.,0.),{I*184.,Bank*218.,0.});
                    Skin.Add(Port.Shore,Dock,1);
                }
            }
            static double ArcLift(const FBody& A,double Film);
            static bool Near(const FBody& A,FVector Step)
            {
                if(A.Form!=EForm::Animal)return false;
                const auto D=A.Shift+Step;
                const auto Lo=A.Box.Low+D;
                const auto Hi=A.Box.High+D;
                const double Edge=FMath::Max(-Lo.Y,Hi.Y);
                if(Edge>104.||(Edge>49.&&Lo.X< -142.&&Hi.X> -364.))return true;
                // A swimmer pinned under a second body may reach the channel
                // bed well away from a bank. Cull only after a chart test.
                const double Film=A.State->Boss>0.f&&A.State->Physics.Depth< -88.f?.008:0.;
                return Lo.Z< -10.3&&Lo.Z+Grounding::LowWater(Lo,Hi)<Film;
            }
            bool Against(const FBody& A,FVector Step,FTouch& Hit)
            {
                if(!Near(A,Step))return false;
                Load(A.State->Region);
                return Intersects(A,Skin,Step,Hit);
            }
            bool Allows(const FBody& A,FVector Step)
            {
                if(!Near(A,Step))return true;
                FTouch Hit;
                if(Against(A,Step,Hit)||Against(A,Step*.5,Hit))return false;
                auto Sample=A.State->Physics.Animal;
                for(int32 J=0;J<Sample.Num;++J)Sample.Link[J]=OffsetPose(Sample.Link[J],Step);
                return Carapace::KeelRoom(Sample,.02)>=-.00001;
            }
            bool Resolve(FBody& A,float Dt)
            {
                if(!Near(A,FVector::ZeroVector))return false;
                auto& S=*A.State;
                auto& P=S.Physics;
                bool Changed=false;
                FTouch Hit;
                if(Against(A,FVector::ZeroVector,Hit)){
                    FVector Out;
                    OceanState::SwimClearance(S.BeastId,S.Foe,Out);
                    const FContactPair Pair{A,Skin,Hit,true};
                    double Distance=Escape(Pair,Out,3.);
                    if(Distance>.24){
                        const FVector Face=Hit.Hit.Normal.GetSafeNormal2D();
                        const auto Direct=(Face|Out)<0.?-Face:Face;
                        if((Direct|Out)>.34&&(Direct|Out)<.992){
                            const double Gap=Escape(Pair,Direct,FMath::Min(Distance,.96));
                            if(Gap<Distance){Out=Direct;Distance=Gap;}
                        }
                    }
                    if(Distance>Dt*93.+.04&&StopArticulation(A)){
                        // A heavy forefoot can hit the pier before any other
                        // body touches it. Retain the shore's normal for the
                        // loaded retreat, even when the limb itself stopped.
                        A.Separate=Out;
                        A.TouchPoint=Hit.Hit.At;
                        return true;
                    }
                    if(Distance>3.)Distance=Escape(Pair,Out,106.);
                    if(Distance<=106.){
                        const double Approach=FMath::Min(0.,S.FoeV|Out);
                        A.Move(Out*Distance,-Out*Approach,Hit.Hit.At);
                        Changed=true;
                    }
                }
                // A lateral shove can raise the bottom under an ankle even
                // when the preceding depth solve had metres of clearance.
                // The tip of a rotating claw bows below the straight chord
                // between two supported endpoints. Keep the same deep-lane
                // film as the escape step while a live body is overdriven.
                const double Film=S.Boss>0.f&&P.Depth< -88.f?.008:0.;
                const double Lift=ArcLift(A,Film);
                if(Lift>.000002){
                    A.Move(FVector::UpVector*Lift,FVector::ZeroVector,A.TouchPoint);
                    S.Foe.Z=P.Animal.Anchor.Z=0.;
                    P.Depth+=float(Lift);P.Animal.Altitude=P.Depth;
                    const double V=P.VerticalSpeed;
                    if(Dt>0.f)P.VerticalSpeed=float(FMath::Clamp(V+Lift/Dt,0.,FMath::Max(0.,V)+54.*Dt));
                    P.Animal.RefreshExposure(S);
                    Changed=true;
                }
                return Changed;
            }
        };
        // If an articulated step has reached a hard stop the next force
        // must not be spent replaying the same blocked movement. Preserve
        // tangential drift, then try unloading the contact along the surface.
        // Each new placement is tested against *all* live neighbours, not
        // just the obstacle that supplied the witness.
        static void SlipAlong(FBody* Live,int32 Count,float Dt,FBerth& Bank)
        {
            if(Dt<=0.f)return;
            for(int32 I=Count-1;I>=0;--I){
                auto& A=Live[I];
                const int32 Id=int32(A.Form);
                auto& S=*A.State;
                auto& P=S.Physics;
                auto& Jam=P.PressureTime[Id];
                const bool Vessel=A.Form==EForm::Boat;
                const bool Pilot=A.Form==EForm::Pilot;
                const bool Brace=Pilot&&S.Fastened;
                if(!A.Arrested&&!A.Rewound){
                    Jam=FMath::Max(0.f,Jam-Dt*2.4f);
                    continue;
                }
                Jam=FMath::Min(.74f,Jam+Dt);
                if((!A.Rewound&&Jam<.024f)||P.Motion.HeldPart>=0)continue;
                const FVector V=A.Velocity();
                const FVector Out=A.Separate.GetSafeNormal2D(1.e-8,(A.Centre()-A.TouchPoint).GetSafeNormal2D());
                if(Out.IsNearlyZero())continue;
                // A settling pair cannot produce a second thrust. The
                // original separation and the sweep remain authoritative.
                if(A.RestContact&&A.Form==EForm::Animal&&S.Move==ELeviathan::Sunk&&
                   (Live[0].State->Page==EWatch::Victory||Live[0].State->Page==EWatch::Loss)){
                    S.FoeV*=FMath::Exp(-Dt*36.f);
                    continue;
                }
                const auto Push=FMath::SmoothStep(.012,.22,double(Jam));
                FObstruction Obstacle[7];
                // A surfacing skull can be trapped under a wrist or a chin.
                // Give way vertically before sliding out along the hull.
                // Keep the retreat in the water column, including every
                // link of the tail and all of the neighbouring hulls.
                if(A.Form==EForm::Animal&&Jam>.032f&&P.Depth<-6.f&&P.VerticalSpeed>-4.f&&
                        !P.InAir&&S.Move!=ELeviathan::Sunk&&A.Before){
                    const double Sink=Dt*(4.4+7.9*Push);
                    auto& K=P.Animal;
                    auto Dip=[&](FVector Step){
                        for(int32 J=0;J<Count;++J){
                            if(I==J)continue;
                            if(Obstacle[J].Blocks(A,Live[J],Step)||Obstacle[J].Blocks(A,Live[J],Step*.5))return false;
                        }
                        if(!Bank.Allows(A,Step))return false;
                        auto Sample=K;
                        for(int32 J=0;J<Sample.Num;++J)Sample.Link[J]=OffsetPose(Sample.Link[J],Step);
                        if(Carapace::KeelRoom(Sample,.19)<.035)return false;
                        A.Move(Step,FVector::ZeroVector,A.TouchPoint);
                        S.Foe.Z=K.Anchor.Z=0.;
                        P.Depth+=float(Step.Z);K.Altitude=P.Depth;
                        const auto Rate=float(Step.Z/Dt);
                        P.VerticalSpeed=Step.Z>0.?FMath::Max(P.VerticalSpeed,Rate):FMath::Min(P.VerticalSpeed,Rate);
                        K.RefreshExposure(S);
                        return true;
                    };
                    // The tail passes over the claw. A creature holding both
                    // roles must slide instead. A hook already below the
                    // deepest dive target has no further downward stroke.
                    const bool Free=!A.HookLoad||(!P.PinnedParts()&&
                        (A.HookLoad==1||(A.HookLoad==2&&P.Depth>-71.f)));
                    if(Free){
                        const auto Normal=A.HookLoad==1?FVector::UpVector:-FVector::UpVector;
                        if(Dip((Out*.69+Normal)*Sink)||Dip(Normal*Sink)||
                            Dip((-Out*.47+Normal)*Sink))continue;
                    }
                }
                // Before the fingers close, a loaded sleeve still has the
                // travel of the running gear. Let the feet retreat as the
                // housing loads up, never through another body or a berth.
                const bool Reach=Pilot&&P.Motion.GrabWindow>0.f&&A.Rewound;
                const double Speed=Vessel?3.7+4.1*Push:Brace?1.2+1.8*Push:
                    Reach?double(FRunningGear::For(S.FrameId).Cruise):Pilot?7.4+5.9*Push:13.8+10.*Push;
                const FVector Glide=V-Out*(V|Out);
                const FVector Guide=Out+Glide.GetClampedToMaxSize2D(Speed)*(.63/Speed);
                const auto Test=[&](FVector Axis)->bool{
                    const FVector Step=Axis*(Speed*Dt);
                    for(int32 J=0;J<Count;++J){
                        if(I==J)continue;
                        if(Obstacle[J].Blocks(A,Live[J],Step)||Obstacle[J].Blocks(A,Live[J],Step*.5))return false;
                    }
                    if(!Bank.Allows(A,Step))return false;
                    // Hydraulic and fin actuation are spent against the
                    // resistance. Do not inject a second ram into a ship.
                    const double Gain=FMath::Clamp(Speed-(Axis|V),0.,Vessel?1.7:6.);
                    A.Move(Step,Vessel?FVector::ZeroVector:Axis*Gain,A.TouchPoint);
                    if(Vessel){
                        P.ShipV-=Axis*FMath::Min(0.,P.ShipV|Axis);
                        P.ShipV+=Axis*(Gain*.37);
                    }
                    return true;
                };
                if(Test(Guide.GetSafeNormal2D()))continue;
                const double Side=((Out^V).Z>=0.)?1.:-1.;
                for(double Angle:{37.,-37.,71.,-71.,97.,-97.,120.,-120.,152.,-152.,180.}){
                    if(Test(Out.RotateAngleAxis(Angle*Side,FVector::UpVector)))break;
                }
            }
        }
        // One blocked segment does not immobilise the rest of the creature.
        // Rebase the actuator commands on the accepted root, retaining the
        // loaded branches. Any new obstruction locks only its ancestors.
        template<typename Verify>
        static void ReleaseLinks(FBody* Live,int32 Count,float Dt,FBerth& Bank,bool InPassage,Verify&& Check)
        {
            TIDE_METER(ArmLoad);
            for(int32 I=0;I<Count;++I){
                auto& A=Live[I];
                if(A.Form!=EForm::Animal||!A.Requested||(!A.Arrested&&!A.Rewound))continue;
                if(InPassage&&(!A.Snagged||A.State->Physics.PassageLoad[int32(EForm::Animal)]<.048f))continue;
                auto& S=*A.State;auto& P=S.Physics;auto& K=P.Animal;
                const auto& Goal=*A.Requested;
                if(!K.Bind||Goal.Bind!=K.Bind||P.Motion.HeldPart>=0)continue;
                const auto& B=*K.Bind;
                using E=EAbyssPart;
                const bool Standing=K.Variant!=1&&P.Depth>-13.f;
                uint64 Held=1;
                const auto Mark=[&](int32 J){
                    for(int32 L=J;L>0;L=B.Parent[L])Held|=uint64(1)<<L;
                };
                if(InPassage){
                    for(int32 J=1;J<K.Num;++J)if(A.SnagChain&(uint64(1)<<J))Mark(J);
                }
                if(Standing){
                    for(int32 J=1;J<K.Num;++J){
                        const auto Kind=B.Role[J];
                        if(Kind==E::Heel||Kind==E::Toe||(K.Variant==0&&Kind==E::Paw))Mark(J);
                    }
                }
                K.Swim=Goal.Swim;
                FSwimmer Try=K;
                const auto& Exterior=*Hulls(K.Variant);
                for(int32 N=0;N<6;++N){
                    FBody Free;Free.State=&S;Free.Form=EForm::Animal;Free.Before=A.Before;
                    bool Retry=false;
                    for(int32 J=1;J<K.Num;++J){
                        const auto Bit=uint64(1)<<J;
                        if(Held&Bit){Try.Link[J]=K.Link[J];Try.Angular[J]=K.Angular[J];Try.Landmark[J]=K.Landmark[J];continue;}
                        const int32 Parent=B.Parent[J];
                        const auto Delta=Try.Link[Parent].GetRotation()*Goal.Link[Parent].GetRotation().Inverse();
                        const auto Local=(Delta*Goal.Link[J].GetRotation()).GetNormalized();
                        const auto Now=K.Link[J].GetRotation();
                        const auto Distance=Now.AngularDistance(Local);
                        const double Limit=Dt*(B.Role[J]==E::Tail?3.1:4.2);
                        const auto Q=Distance>Limit?FQuat::Slerp(Now,Local,Limit/Distance).GetNormalized():Local;
                        Try.Link[J]=FTransform(Q,Try.Link[Parent].TransformPosition(B.Local[J]));
                        Try.Angular[J]=Goal.Angular[J];
                        Try.Landmark[J]=Try.Point(J,B.Tip[J]);
                        if(Standing&&(B.Role[J]==E::Paw||B.Role[J]==E::Hook||B.Role[J]==E::Thumb)){
                            FVector Foot;
                            if(Carapace::Below(Try,J,FTideFrame::Floor-.0005,Foot)){Mark(J);Retry=true;break;}
                        }
                        Free.Add(Exterior.Link[J],Try.Link[J],J);
                    }
                    if(Retry)continue;
                    if(!Free.Count)break;
                    for(int32 J=0;J<Count;++J){
                        if(I==J)continue;
                        FTouch Hit;
                        if(Intersects(Free,Live[J],FVector::ZeroVector,Hit)||!Check(Free,Live[J],Hit)){
                            Mark(Hit.First);Retry=true;break;
                        }
                    }
                    if(Retry)continue;
                    FTouch Ground;
                    if(Bank.Against(Free,FVector::ZeroVector,Ground)){
                        Mark(Ground.First);continue;
                    }
                    if(FBerth::Near(A,FVector::ZeroVector)&&Carapace::KeelRoom(Try,.02)<-.00001)break;
                    int32 Blocked=-1;
                    if(!ClearFold(Try,~Held,false,&Blocked)){
                        if(Blocked<=0)break;
                        Mark(Blocked);
                        continue;
                    }
                    if(P.Depth< -22.f){
                        if(Carapace::KeelRoom(Try,.05)<-.002)break;
                        FVector Top=Try.Link[0].GetLocation();
                        for(int32 J=0;J<Try.Num;++J){
                            FVector High;
                            if(Carapace::Above(Try,J,Top.Z,High))Top=High;
                        }
                        Try.Crown=Top;
                        Try.RefreshExposure(S);
                    }
                    K=Try;
                    A.Count=0;A.Shift=FVector::ZeroVector;
                    A.Creature(S);++A.Generation;
                    break;
                }
            }
        }
        // At the end of a fight a rolled shell can sit on a submerged arm.
        // Settle only on an admitted contact pose. A brush at the same depth
        // or two freely descending bodies do not establish a support.
        static void RestWrecks(FBody* Bodies,int32 Count,float Dt)
        {
            uint8 Held[3]{};
            const auto Ready=[&](const FBody& B){
                if(B.Form!=EForm::Animal||!B.Before)return false;
                const auto& E=*B.State;
                const auto& P=E.Physics;
                const auto& K=P.Animal;
                const auto& Old=*B.Before;
                if(E.Boss>0.f||E.Move!=ELeviathan::Sunk||E.MoveTime<E.MoveSpan||P.InAir||
                   !P.Seated||P.Depth>-4.f||K.Bind!=Old.Bind||P.PinnedParts())return false;
                if(Old.RestWith)return K.RestWith&&P.AnimalCorrection.SizeSquared()<1.e-10&&E.FoeV.SizeSquared()<1.e-6;
                if(!B.RestContact||P.PressureTime[int32(EForm::Animal)]<.09f)return false;
                // Compare the two accepted poses, including the extremities.
                if((K.Link[0].GetLocation()-Old.Link[0].GetLocation()).Size()>Dt*.45)return false;
                for(int32 I=0;I<K.Num;++I){
                    if((K.Link[I].GetLocation()-Old.Link[I].GetLocation()).Size()>Dt*1.1||
                       K.Link[I].GetRotation().AngularDistance(Old.Link[I].GetRotation())>Dt*.14)return false;
                }
                return true;
            };
            for(int32 I=0;I<Count;++I){
                const auto& A=Bodies[I];if(!Ready(A))continue;
                for(int32 J=I+1;J<Count;++J){
                    const auto& B=Bodies[J];if(!Ready(B))continue;
                    const int32 L=A.State->BeastId,R=B.State->BeastId;
                    const bool Pair=(A.Before->RestWith&(1u<<R))&&(B.Before->RestWith&(1u<<L));
                    if(!Pair&&(!(A.RestContact&(1u<<R))||!(B.RestContact&(1u<<L))))continue;
                    const float Age=A.State->MoveTime;
                    if(!Pair||int32(Age*2.f)!=int32((Age-Dt)*2.f)){
                        const bool Above=A.State->Physics.Depth>B.State->Physics.Depth;
                        const auto& Lower=Above?B:A;
                        const auto& Upper=Above?A:B;
                        const auto& Base=Lower.State->Physics;
                        if(Base.Depth>Lower.State->Depth()&&KeelRoom(Base.Animal,.35)>.32)continue;
                        // Gravity-only test on the actual skins. Neither pose
                        // is modified by this two-centimetre support probe.
                        FTouch Contact;
                        if(Intersects(Upper,Lower,FVector::ZeroVector,Contact)||
                           !Intersects(Upper,Lower,-FVector::UpVector*.02,Contact))continue;
                    }
                    Held[L]|=uint8(1u<<R);Held[R]|=uint8(1u<<L);
                }
            }
            for(int32 I=0;I<Count;++I){
                if(Bodies[I].Form!=EForm::Animal)continue;
                auto& E=*Bodies[I].State;auto& P=E.Physics;auto& K=P.Animal;
                if(!K.RestWith&&Held[E.BeastId]){
                    E.FoeV=FVector::ZeroVector;P.VerticalSpeed=0.f;K.Altitude=P.Depth;
                    for(int32 J=0;J<K.Num;++J)K.Angular[J]=FVector::ZeroVector;
                }
                K.RestWith=Held[E.BeastId];
            }
        }
        struct FIsland
        {
            FBody Safe[7];
            FSounding Trial;
        };
        // The motor request, endpoint projection and intermediate sweep
        // consume a single travel budget. Preserve any faster free transit.
        static double FerryTravel(const FBody& Boat,float Dt)
        {
            return FMath::Max(Boat.Request.Size2D(),double(Dt)*36.);
        }
        static void LimitProjection(FBody* Live,int32 Count,float Dt,FBerth& Bank)
        {
            uint32 Mask=0;
            for(int32 I=0;I<Count;++I){
                const auto& Actor=Live[I];
                auto& P=Actor.State->Physics;
                if(!P.Seated)continue;
                const auto Delta=Actor.Form==EForm::Pilot?P.PilotCorrection:
                    Actor.Form==EForm::Animal?P.AnimalCorrection:P.BoatCorrection;
                if(Actor.Form==EForm::Boat){
                    const auto Step=Actor.Centre()-P.PreviousHull.GetLocation();
                    const double Budget=FerryTravel(Actor,Dt);
                    if(Step.SizeSquared2D()>Budget*Budget+1.e-10)Mask|=1u<<I;
                }
                const double Max=FMath::Max(.46,double(Dt)*(Actor.Form==EForm::Boat?51.:110.));
                if(Delta.SizeSquared2D()>Max*Max)Mask|=1u<<I;
            }
            if(!Mask)return;
            auto Stage=MakeUnique<FIsland>();
            uint32 Built=0;
            while(Built!=Mask){
                for(int32 I=0;I<Count;++I){
                    const uint32 Bit=1u<<I;
                    if(!(Mask&Bit)||(Built&Bit))continue;
                    auto& Body=Live[I];auto& Copy=Stage->Trial;
                    Copy=*Body.State;
                    if(!Restore(Body,Copy))return;
                    auto& Prior=Stage->Safe[I];
                    switch(Body.Form){
                        case EForm::Pilot:Prior.Driver(Copy);break;
                        case EForm::Animal:Prior.Creature(Copy);break;
                        case EForm::Boat:Prior.Ferry(Copy);break;
                    }
                    Built|=Bit;
                }
                for(int32 I=0;I<Count;++I){
                    if(!(Built&(1u<<I)))continue;
                    for(int32 J=0;J<Count;++J){
                        if(I==J)continue;
                        const bool Previous=(Built&(1u<<J))!=0;
                        if(Previous&&J<I)continue;
                        const auto& Other=Previous?Stage->Safe[J]:Live[J];
                        FTouch Test;
                        if(!Intersects(Stage->Safe[I],Other,FVector::ZeroVector,Test))continue;
                        if(Previous)return;
                        Mask|=1u<<J;
                    }
                }
            }
            for(int32 I=0;I<Count;++I){
                if(!(Mask&(1u<<I)))continue;
                auto& Body=Live[I];
                auto& S=*Body.State;
                Restore(Body,S);
                Body.Rewound=true;
                Body.Count=0;Body.Shift=FVector::ZeroVector;
                switch(Body.Form){
                    case EForm::Pilot:Body.Driver(S);break;
                    case EForm::Animal:Body.Creature(S);break;
                    case EForm::Boat:Body.Ferry(S);break;
                }
                ++Body.Generation;
            }
            // A boat and swimmer locked together still share momentum. Move
            // their common centre along the admissible part of its course.
            // Pure translation preserves every internal clearance exactly.
            FVector Drift=FVector::ZeroVector;
            double Total=0.;
            int32 Loaded=0;
            for(int32 I=0;I<Count;++I)if(Mask&(1u<<I)){
                const auto& Body=Live[I];
                const double Mass=Body.Mass();
                Drift+=Body.Request*Mass;Total+=Mass;++Loaded;
            }
            if(Loaded<2||Total<=0.)return;
            Drift=Drift/Total;
            Drift=Drift.GetClampedToMaxSize2D(Dt*18.);
            if(Drift.SizeSquared2D()<1.e-10)return;
            const bool PressedBoat=Live[Count-1].Form==EForm::Boat&&(Mask&(1u<<(Count-1)));
            const auto Course=Drift;
            for(int32 Attempt=0;Attempt<(PressedBoat?10:4);++Attempt){
                // Repeated shortening cannot clear a wall that is flush with
                // the hull. Retain the projection of the common velocity on
                // alternate tangents, never reverse it or add energy.
                if(Attempt>=4){
                    const double Angle=Attempt<6?43.:Attempt<8?65.:81.;
                    const auto Axis=Course.GetSafeNormal2D().RotateAngleAxis(Attempt%2?Angle:-Angle,FVector::UpVector);
                    Drift=Axis*(Axis|Course);
                }
                bool Clear=true;
                for(int32 I=0;I<Count&&Clear;++I)if(Mask&(1u<<I)){
                    if(!Bank.Allows(Live[I],Drift)){Clear=false;break;}
                    for(int32 J=0;J<Count;++J)if(!(Mask&(1u<<J))){
                        FTouch Check;
                        if(Intersects(Live[I],Live[J],Drift,Check)||Intersects(Live[I],Live[J],Drift*.5,Check)){
                            Clear=false;break;
                        }
                    }
                }
                if(Clear){
                    for(int32 I=0;I<Count;++I)if(Mask&(1u<<I))
                        Live[I].Move(Drift,FVector::ZeroVector,Live[I].TouchPoint);
                    break;
                }
                Drift*=.5;
            }
        }
    }
    #include "TransitContact.inl"
    namespace Pressure
    {
        // The support hand hasn't left its sleeve yet. Check the proposed
        // deployment from the previous elbow, not from the obsolete pose
        // cached the last time its fingers were visible.
        static bool PalmPassage(const FBody& Parts,const FBody& Other)
        {
            const auto& S=*Parts.State;
            const auto& Start=S.Physics.StartMachine;
            if(!Start.Primed||!Other.State->Physics.Seated)return true;
            const auto& Bones=Armour[S.FrameId]->Bones;
            FGraph Prior(Bones);
            Prior.Apply("Talon",Start.LeftHand);
            PoseHands::Fingers(Prior,0,Start.Fingers[0]);
            Transit::FArc Target;
            Target.Trace(Other);
            if(!Target.Count)return true;
            for(int32 I=0;I<Parts.Count;++I){
                const auto& Piece=Parts.Member[I];
                // During a switch the new set may include the cable saddle.
                // Only palm members have a valid stowed hand transform.
                const auto Name=Bones.Id[Piece.Id];
                if(Name!=FName("Talon")&&Name!=FName("KnuckleP")&&Name!=FName("CurlP")&&Name!=FName("ThumbP"))continue;
                Transit::Passage::FStroke Link;
                Link.Init(Piece.Surface,Piece.Id,Prior.World(Piece.Id),Piece.Pose);
                if(!Link.Bound.Overlaps(Target.Bound,FVector::ZeroVector))continue;
                for(int32 J=0;J<Target.Count;++J){
                    const auto& Against=Target.Segment[J];
                    if(!Link.Bound.Overlaps(Against.Bound,FVector::ZeroVector))continue;
                    FBlow Hit;
                    if(Pairs::Cross(*Link.Skin,Link.Start,*Against.Skin,Against.Start,Link.Id,Hit)||
                       Transit::Passage::Visit(Link,Against,FVector::ZeroVector,Hit))return false;
                }
            }
            return true;
        }
    }
    #include "GripContact.inl"
    int32 BerthContact(FSounding& S)
    {
        if(!S.Physics.Animal.Bind||!PrepareHarbour(S.Region))return -1;
        Pressure::FBody Actor;
        Actor.Creature(S);
        Pressure::FBerth Bank;
        Pressure::FTouch Hit;
        return Bank.Against(Actor,FVector::ZeroVector,Hit)?Hit.First:-1;
    }
    // Protect a moving toe between two accepted poses. This is a world
    // height reserve on the current vertical solve, not a change to the chart.
    double Pressure::FBerth::ArcLift(const FBody& A,double Film)
    {
        const auto& K=A.State->Physics.Animal;
        const auto* Old=A.Before;
        if(!Old||Old->Bind!=K.Bind||K.Num!=Old->Num||A.State->Boss<=0.f)
            return Film-KeelRoom(K,Film);
        using Transit::Passage::FStroke;
        const auto& Skin=*Hulls(K.Variant);
        double Curve=0.;
        for(int32 I=0;I<K.Num;++I){
            FStroke Leg;
            Leg.Init(&Skin.Link[I],I,Old->Link[I],K.Link[I]);
            const auto& B=Leg.Bound;
            if(B.Low.Z> -10.3)continue;
            const double Water=Grounding::LowWater(B.Low,B.High);
            if(B.Low.Z+Water>=0.)continue;
            // For z+depth(x,y) on each bank or rounded apron, the gradient
            // norm is <2.27. Both the radial and transverse second derivatives
            // of the chart are <=6*105.7/(78*78). A lower envelope preserves
            // the same bound even where the two banks meet.
            const double Spin=Leg.Radius*Leg.Angle;
            const double XY=(Leg.Start.GetLocation()-Leg.End.GetLocation()).Size2D()+Spin;
            const double Bow=Spin*Leg.Angle;
            const double Bend=Water>=116.?Bow:2.27*Bow+.105*XY*XY;
            Curve=FMath::Max(Curve,.54*Bend);
        }
        const double EndRoom=KeelRoom(K,FMath::Max(Film,Curve));
        double Lift=FMath::Max(0.,Film-EndRoom);
        if(Curve<=.000002||EndRoom+Lift>=Curve)return Lift;
        const double StartRoom=KeelRoom(*Old,Curve);
        if(StartRoom>=Curve)return Lift;
        // For gaps a and b and path bound c the lower envelope of the gap
        // is lerp(a,b,u)-c*u*(1-u). Nonnegative gaps suffice throughout
        // when sqrt(a)+sqrt(b)>=sqrt(c). A final lift contributes t*Lift
        // at the material point at fraction t. Subdivide to trim overshoot.
        const auto Demand=[](double Room,double C){
            if(Room>=C)return 0.;
            const double D=FMath::Sqrt(C)-FMath::Sqrt(FMath::Max(0.,Room));
            return D*D;
        };
        if(Demand(StartRoom,Curve)<=EndRoom+Lift)return Lift;
        const int32 Segments=2;
        const double Step=1./double(Segments);
        const double Q=Step*Step*Curve;
        double Prior=StartRoom;
        auto Sample=K;
        for(int32 J=1;J<=Segments;++J){
            const double T=Step*J;
            double Gap=EndRoom;
            if(J<Segments){
                for(int32 I=0;I<K.Num;++I){
                    const auto& U=Old->Link[I];
                    const auto& V=K.Link[I];
                    const auto R=FQuat::Slerp(U.GetRotation(),V.GetRotation(),T).GetNormalized();
                    Sample.Link[I]=FTransform(R,FMath::Lerp(U.GetLocation(),V.GetLocation(),T));
                }
                Gap=KeelRoom(Sample,Q);
            }
            const double Need=Demand(Prior+(T-Step)*Lift,Q);
            Lift=FMath::Max(Lift,(Need-Gap)/T);
            Prior=Gap;
        }
        return Lift;
    }
    // The landmarks still describe the last accepted pose until Guard exits.
    // Rotation and local tip recover the old pivot even after an external push.
    bool JointPassage(const FSwimmer& Creature,const FQuat* Before,int32 First,int32 Second,FBlow& Contact)
    {
        const auto& Hull=*Hulls(Creature.Variant);
        using Transit::Passage::FStroke;
        auto Fill=[&](FStroke& Part,int32 I){
            const FQuat& Rotation=Before[I];
            const FVector Pivot=Creature.Landmark[I]-Rotation.RotateVector(Creature.Bind->Tip[I]);
            Part.Init(&Hull.Link[I],I,FTransform(Rotation,Pivot),Creature.Link[I]);
        };
        FStroke A,B;Fill(A,First);Fill(B,Second);
        if(!A.Bound.Overlaps(B.Bound,FVector::ZeroVector))return false;
        return Transit::Passage::Visit(A,B,FVector::ZeroVector,Contact);
    }
    // Validate external placements before the first frame. A deeply
    // interpenetrating placement cannot be resolved as a high-speed hit.
    // Seek the closest clear starting point on the water side, including
    // any neighbouring hulls. This is never called during motion.
    bool FitBerth(FSounding& S)
    {
        using namespace Pressure;
        auto& P=S.Physics;
        if(!P.Animal.Bind||!PrepareHarbour(S.Region)||!PrepareMachine(S.FrameId))return false;
        FBody Actor;
        Actor.Creature(S);
        FBerth Bank;
        FTouch Hit;
        if(!Bank.Against(Actor,FVector::ZeroVector,Hit))return false;
        FBody Pilot,Ferry;
        Pilot.Driver(S);Ferry.Ferry(S);
        const auto Legal=[&](FVector Shift){
            const FVector Start=S.Foe+Shift;
            if(FMath::Abs(Start.Y)>176.||Start.X< -292.||Start.X>423.)return false;
            if(FVector::Dist2D({-252.,Start.Y<0.?-168.:168.,0.},Start)<65.)return false;
            if(Bank.Against(Actor,Shift,Hit)||Intersects(Actor,Pilot,Shift,Hit)||Intersects(Actor,Ferry,Shift,Hit))return false;
            auto Sample=P.Animal;
            for(int32 I=0;I<Sample.Num;++I)Sample.Link[I]=OffsetPose(Sample.Link[I],Shift);
            return KeelRoom(Sample,0.)>=-.00001;
        };
        const FVector Out(0.,S.Foe.Y>0.?-1.:1.,0.);
        double Best=181.;
        FVector Offset=FVector::ZeroVector;
        for(double Angle:{0.,30.,-30.,60.,-60.,79.,-79.,90.,-90.}){
            const FVector Axis=Out.RotateAngleAxis(Angle,FVector::UpVector);
            double Low=0.;
            for(double High=1.;High<=Best;High=FMath::Min(Best,High+6.)){
                if(Legal(Axis*High)){
                    for(int32 J=0;J<6;++J){
                        const double Mid=(High+Low)*.5;
                        if(Legal(Axis*Mid))High=Mid;else Low=Mid;
                    }
                    if(High<Best){Best=High;Offset=Axis*Best;}
                    break;
                }
                if(High>=Best)break;
                Low=High;
            }
        }
        if(Best>=181.)return false;
        const FVector Prior=P.AnimalCorrection;
        TranslateAnimal(S,Offset);
        P.AnimalCorrection=Prior;
        P.Animal.RefreshExposure(S);
        return true;
    }
    // The leading claw / jaw can reach the plating, shield, or held tool
    // without entering one of the broad swept body probes. Test the powered
    // links in their own moving frame and retain the actual point of impact.
    bool Incoming(const FSounding& S,const FSwimmer& Before,uint64 Live,FBlow& Result)
    {
        const auto& K=S.Physics.Animal;
        if(!Live||!K.Bind||!PrepareMachine(S.FrameId))return false;
        const auto& Mesh=*Armour[S.FrameId];
        const auto& Scales=*Hulls(K.Variant);
        Pressure::FGraph Driver(Mesh.Bones);
        PoseHands::Rig(Driver,S);
        PoseHands::Drive(Driver,S,S.Engine);
        static const FName Bolt("Bolt");
        for(int32 I=0;I<Mesh.Bones.Num;++I){
            if(!Driver.Parts[I].Visible||(S.Physics.Line.Live&&Mesh.Bones.Id[I]==Bolt))continue;
            const FTransform Pose=Driver.World(I);
            for(int32 J=0;J<K.Num;++J){
                if(!(Live&(uint64(1)<<J)))continue;
                if(!Pairs::Cross(Scales.Link[J],K.Link[J],Mesh.Link[I],Pose,J,Result))continue;
                FVector From=Result.At-Before.Link[J].TransformPosition(Result.Local);
                Result.Direction=-From.GetSafeNormal(1.e-8,(S.Pilot-S.Foe).GetSafeNormal());
                if((Result.Normal|Result.Direction)>0.)Result.Normal=-Result.Normal;
                return true;
            }
        }
        return false;
    }
    #include "TetherContact.inl"
    static void SaveSlides(FSounding** Team,int32 Drivers)
    {
        for(int32 I=0;I<Drivers;++I){
            auto& Pilot=*Team[I];auto& P=Pilot.Physics;
            const FCarriage Guide(Pilot);
            // The accepted outlet moves with the stopped elbow, including
            // any buffer travel committed after this step's discharge.
            if(Pilot.Left==2)P.Machine.Muzzle=P.Machine.Elbow[0].TransformPosition(
                Pilot.Frame().Rail()+FVector::UpVector*Guide.End());
            P.DartStowed=Pilot.Left==0&&!P.Line.Live&&Guide.StrokeFraction()>=.999;
            // Preserve the head relative to its own arm. If a cheek
            // slides across the mouth, an island rollback must reproduce
            // the actual last fitting, including its small angular offset.
            const bool Approaching=!Pilot.Left&&P.Line.Live&&P.Line.Shoe.Set;
            if(Approaching){
                const auto& Pin=P.Line.Shoe.Pose;
                const auto& Arm=P.Machine.Elbow[0];
                P.GuideApproach=FTransform((Arm.GetRotation().Inverse()*Pin.GetRotation()).GetNormalized(),
                    Arm.InverseTransformPosition(Pin.GetLocation()));
            }
            P.LastSlide={Pilot.Left,Pilot.Extension,float(P.Motion.EdgeReturn),float(P.Motion.BufferSlide),P.RailBack,
                float(Guide.SafetyTravel),!Approaching&&!P.WaitingAtGuide};
        }
    }
    // A clearance check must have a beginning as well as an end on the
    // very first tick. Do this after all hulls have reached their spawn
    // positions. Never accept an overlapping spawn as a rollback target.
    bool PrimePassage(FSounding& S,FSounding** Team,int32 Drivers,FSounding** Foes,int32 Swimmers)
    {
        using namespace Pressure;
        S.Physics.FerryLoadMask=0;
        FSounding* Leader=&S;
        if(!Team){Team=&Leader;Drivers=1;}
        if(!Foes){Foes=&Leader;Swimmers=1;}
        if(Drivers<1||Drivers>3||Swimmers<1||Swimmers>3||!PrepareHarbour(S.Region))return false;
        FBody Bodies[7];
        int32 Count=0;
        for(int32 I=0;I<Drivers;++I){
            auto& Pilot=*Team[I];
            if(!Pilot.Physics.Ready||!PrepareMachine(Pilot.FrameId))return false;
            Bodies[Count++].Driver(Pilot);
        }
        FBerth Bank;
        FTouch Hit;
        for(int32 I=0;I<Swimmers;++I){
            auto& Actor=*Foes[I];
            if(!Actor.Physics.Animal.Bind)return false;
            auto& Animal=Bodies[Count++];
            Animal.Creature(Actor);
            if(Bank.Against(Animal,FVector::ZeroVector,Hit))return false;
        }
        Bodies[Count++].Ferry(S);
        for(int32 I=0;I<Count-1;++I)for(int32 J=I+1;J<Count;++J){
            if(Intersects(Bodies[I],Bodies[J],FVector::ZeroVector,Hit))return false;
        }
        Transit::Remember(Bodies,Count);
        Rigging::Resolve(Team,Drivers,Foes,Swimmers,S);
        SaveSlides(Team,Drivers);
        for(int32 I=0;I<Count;++I)Bodies[I].State->Physics.Seated=true;
        return true;
    }
    void Constrain(FSounding& S,float Dt,FSounding** Team,int32 Drivers,FSounding** Foes,int32 Swimmers,const FSwimmer* Before)
    {
        using namespace Pressure;
#if WITH_EDITOR
        FContactClock CycleTimer(S);
#endif
        S.Physics.FerryLoadMask=0;
        FSounding* Leader=&S;
        if(!Team){Team=&Leader;Drivers=1;}
        if(!Foes){Foes=&Leader;Swimmers=1;}
        if(!PrepareHarbour(S.Region))return;
        FBody Bodies[7];
        FSwimmer Targets[3];
        FPairMemo Memo;
        for(auto& Member:Bodies)Member.Memo=&Memo;
        int32 Count=0;
        for(int32 I=0;I<Drivers;++I){
            auto& Pilot=*Team[I];
            // Pose the requested stroke afresh. Handoff tests all receiving
            // surfaces before the rest of the graph sees the proposed move.
            Pilot.Physics.PalmInterlock=false;
            if(Pilot.Physics.Ready&&PrepareMachine(Pilot.FrameId))Bodies[Count++].Driver(Pilot);
        }
        for(int32 I=0;I<Swimmers;++I){
            auto& Actor=*Foes[I];
            if(Actor.Physics.Animal.Bind&&Actor.Physics.Depth>-138.){
                Bodies[Count].Before=Before?&Before[I]:nullptr;
                Targets[I]=Actor.Physics.Animal;
                Bodies[Count].Requested=&Targets[I];
                Bodies[Count++].Creature(Actor);
            }
        }
        // A solo ram can change Page within its last battle tick. Let
        // that contact finish first, as in a formation.
        const bool Wreck=S.Page==EWatch::Loss&&S.PageTime>0.f&&S.Shell<=0&&Dt>0.f;
        if(Wreck)S.Physics.Flood(S,Dt);
        Bodies[Count++].Ferry(S);
        Handoff(Bodies,Count);
        const auto& Ship=S.Physics;
        const Transit::FBuoyantStep Proposed{{Ship.Pitch,Ship.Roll,Ship.Heave},Ship.Buoy.Rate,Ship.HullYaw};
        for(int32 I=0;I<Count;++I){
            auto& Body=Bodies[I];
            const auto& P=Body.State->Physics;
            const auto Previous=Body.Form==EForm::Pilot?P.StartPilot:
                Body.Form==EForm::Animal?(Body.Before?Body.Before->Anchor:Body.Centre()):P.PreviousHull.GetLocation();
            Body.Request=Body.Centre()-Previous;
            Body.Request.Z=0.;
        }
        // Only re-test an edge when one of its endpoints has changed.
        // Moving a third actor invalidates all the affected edges again.
        FBerth Bank;
        int32 OnBank[7]{};
        int32 Checked[7][7]{};
        for(int32 Pass=0;Pass<24;++Pass){
            bool Moved=false;
            for(int32 I=0;I<Count-1;++I)for(int32 J=I+1;J<Count;++J){
                auto& A=Bodies[I];auto& B=Bodies[J];
                if(Checked[I][J]==A.Generation&&Checked[J][I]==B.Generation)continue;
                Checked[I][J]=A.Generation;Checked[J][I]=B.Generation;
                Moved|=Joint(A,B,Dt,Pass);
            }
            for(int32 I=0;I<Count;++I){
                auto& Body=Bodies[I];
                if(Body.Form!=EForm::Animal||OnBank[I]==Body.Generation)continue;
                OnBank[I]=Body.Generation;
                Moved|=Bank.Resolve(Body,Dt);
            }
            if(!Moved)break;
        }
        LimitProjection(Bodies,Count,Dt,Bank);
        SlipAlong(Bodies,Count,Dt,Bank);
        for(int32 I=0;I<Drivers;++I){
            const int32 Target=GripOwner(Bodies,Count,I);
            if(Target>=0)Bodies[Target].Requested=nullptr;
        }
        ReleaseLinks(Bodies,Count,Dt,Bank,false,[](const FBody&,const FBody&,FTouch&){return true;});
        Transit::Inspect(Bodies,Count,Dt,Bank);
        // Interpolation may have arrested a different limb since the
        // endpoint solve. Keep its chain loaded but let the remaining
        // swimmers' joints breathe inside the certified travel envelope.
        ReleaseLinks(Bodies,Count,Dt,Bank,true,[](const FBody& A,const FBody& B,FTouch& Hit){
            return Transit::Room(A,B,&Hit);
        });
        PalmSeat::Refit(Bodies,Count);
        PalmSeat::KeepContact(Bodies,Count,Dt,Bank);
        Transit::RecoverFerry(Bodies,Count,Proposed);
        // Propulsion has ended. Only carry movement accepted from live
        // contacts into the next step, without replaying a prior impulse.
        if(Dt>1.e-6f&&S.Shell>0.f&&S.PageTime>0.f&&(S.Page==EWatch::Victory||S.Page==EWatch::Loss)){
            auto& P=S.Physics;
            const auto Move=S.Boat-P.PreviousHull.GetLocation();
            P.ShipV=FVector(Move.X,Move.Y,0.)/Dt;
            P.ShipImpulse=0.f;
        }
        if(Swimmers>1&&Dt>0.f&&(S.Page==EWatch::Victory||S.Page==EWatch::Loss))
            RestWrecks(Bodies,Count,Dt);
        if(Wreck&&!Bodies[Count-1].Rewound)S.Physics.FloodTime+=Dt;
        Rigging::Resolve(Team,Drivers,Foes,Swimmers,S,Before,Dt,Bodies,&Bank);
        PalmSeat::CheckPins(Bodies,Count,Drivers);
        Transit::Remember(Bodies,Count);
        SaveSlides(Team,Drivers);
        for(int32 I=0;I<Count;++I)Bodies[I].State->Physics.Seated=true;
    }
}
