// Viewport QA only. Query the scene components that Unreal will draw,
// including parent attachment, visibility, tool travel and crew instances.
// The collider solver cannot mask a mismatch by reporting its own contacts.
#include "TideStage.h"
#include "Tactical.h"

// Validate the rendered player lens after the chassis, wingmen, hull,
// cockpit and all creatures have committed their transforms. World metres.
struct FTideEyeSample
{
    using FShell=Carapace::FShell;
    static constexpr int32 Slots=FAbyssBind::Capacity;
    struct FSeen
    {
        const FShell* Shape=nullptr;
        FTransform Pose;
        int32 Index=-10;
    };
    FSeen History[6*Slots+3];
    int32 Last=-10,Mode=-1,Area=-1;
    FVector At=FVector::ZeroVector;
    FQuat Facing=FQuat::Identity;
    double Elapsed=-1.;
    TSharedPtr<struct FHarbourRunWitness> HarbourRun;
    struct FReading
    {
        int32 Frame=-1,Fresh=0,Near=0,Glass=0,Transit=0;
        int32 Missing=0,Poses=0,Pairs=0,Crossed=0,Boat=0;
        double Step=0.,Turn=0.;
        bool Closing=false,BadPose=false;
    } Proof;

    void Inspect(const FTideStage& Stage,const FSounding& State,const Carapace::Pressure::FBody* Skins,int32 Barge,int32 Index)
    {
        const bool Ending=HarbourRun.IsValid()&&(State.Page==EWatch::Victory||State.Page==EWatch::Loss)&&State.PageTime>1.12f;
        const bool Same=Proof.Closing==Ending&&Index==Last+1&&Area==State.Region&&Mode==State.CameraMode&&Elapsed<=State.Elapsed;
        const auto Here=Stage.Lens.At;
        const auto Orientation=Stage.Lens.Angles.Quaternion();
        const double Step=Same?(Here-At).Size():0.;
        const double Turn=Same?FMath::RadiansToDegrees(Orientation.AngularDistance(Facing)):0.;
        int32 Window=0,Near=0,Travel=0,Shapes=0,Ignored=0;
        const double Width=.06*FMath::Tan(FMath::DegreesToRadians(double(Stage.Lens.FOV)*.5));
        auto Observe=[&](const FShell& Skin,const FTransform& Pose,int32 Key){
            ++Shapes;
            FSeen& Previous=History[Key];
            const bool Continuous=Same&&Previous.Index+1==Index&&Previous.Shape==&Skin;
            const auto& Old=Continuous?Previous.Pose:Pose;
            if(Continuous){
                FBlow Hit;
                Carapace::SweepRigid(Skin,Old,Pose,0,At,Here,.004,Hit);
                if(Hit.When<=1.)++Travel;
            }
            Previous.Index=Index;Previous.Pose=Pose;Previous.Shape=&Skin;
            const auto Local=Pose.InverseTransformPosition(Here);
            const auto& Root=Skin.Tree[0];
            const double Dist=(Local-Local.ComponentMax(FVector(Root.Lo)).ComponentMin(FVector(Root.Hi))).SizeSquared();
            if(Dist>(Stage.InCab?10.:.21))return;
            auto Panel=[&](double Depth,double Half,double Height,bool WithEdges){
                const auto U=Pose.InverseTransformVectorNoScale(Orientation.GetRightVector())*Half;
                const auto V=Pose.InverseTransformVectorNoScale(Orientation.GetUpVector())*Height;
                const auto Mid=Local+Pose.InverseTransformVectorNoScale(Orientation.GetForwardVector())*Depth;
                const auto A=Mid-U-V,B=Mid+U-V,C=Mid+U+V,D=Mid-U+V;
                auto Slice=[&](FVector X,FVector Y,FVector Z){
                    FVector Point;
                    return Carapace::Pairs::Against(Skin,0,Carapace::Pairs::FFacet(X,Y,Z),Point);
                };
                return Slice(A,B,C)||Slice(C,D,A)||(WithEdges&&(Slice(A,B,Local)||Slice(B,C,Local)||Slice(C,D,Local)||Slice(D,A,Local)));
            };
            // Cover both 16:9 and the taller 4:3 near plane, then the
            // actual full windscreen defined by FTideStage::Build.
            if(Panel(.06,Width,.75*Width,true))++Near;
            if(Stage.InCab&&Panel(1.69,2.1,1.144,true))++Window;
        };
        for(int32 I=0;I<=Barge;++I){
            const auto& Body=Skins[I];
            using E=Carapace::Pressure::EForm;
            const int32 Group=I==Barge?6:Body.Form==E::Pilot?Body.State->FrameId:3+Body.State->BeastId;
            for(int32 J=0;J<Body.Count;++J){
                const auto& P=Body.Member[J];
                if(!I&&Stage.InCab&&Stage.InteriorMask.IsValid()&&
                   Stage.InteriorMask.Get()==Stage.Rig.Get(Carapace::Armour[State.FrameId]->Bones.Id[P.Id])){
                    ++Ignored;continue;
                }
                Observe(*P.Surface,P.Pose,Group*Slots+P.Id);
            }
        }
        // A clear lens can still be pointed straight into our own armour.
        // Cast through 45 points inside the visible window, and retain the
        // actual first surface even when it belongs to another combatant.
        int32 Self=0,Centre=0,Upper=0,Outside=0,Link=-1;
        if(Stage.InCab){
            const double Tangent=Width/.06;
            for(int32 J=-2;J<=2;++J)for(int32 I=-4;I<=4;++I){
                FVector End=Here+Orientation.RotateVector(FVector(72.,72.*Tangent*.167*I,72.*Tangent*.138*J));
                int32 Found=-1,Part=-1;
                FBlow Contact;
                const auto Lo=Here.ComponentMin(End),Hi=Here.ComponentMax(End);
                for(int32 A=0;A<=Barge;++A){
                    const auto& Body=Skins[A];
                    for(int32 K=0;K<Body.Count;++K){
                        const auto& M=Body.Member[K];
                        if(!A&&Stage.InteriorMask.Get()==Stage.Rig.Get(Carapace::Armour[State.FrameId]->Bones.Id[M.Id]))continue;
                        const auto& Box=M.Box;
                        if(Lo.X>Box.High.X||Lo.Y>Box.High.Y||Lo.Z>Box.High.Z||
                           Hi.X<Box.Low.X||Hi.Y<Box.Low.Y||Hi.Z<Box.Low.Z)continue;
                        const double Before=Contact.When;
                        Carapace::SweepRigid(*M.Surface,M.Pose,M.Pose,0,Here,End,0.,Contact);
                        if(Contact.When<Before&&Contact.When<=1.){Found=A;Part=M.Id;}
                    }
                }
                if(Found==0){
                    ++Self;
                    if(J>0)++Upper;
                    if(FMath::Abs(I)<2&&J==0)++Centre;
                }
                if(Found>0)++Outside;
                if(I==0&&J==0&&Found==0)Link=Part;
            }
        }
        const FTransform Fixed=FTransform::Identity;
        auto& Port=Carapace::Harbour(State.Region);
        Observe(Port.Gate,Fixed,6*Slots+1);
        if(State.Region)Observe(Port.Shore,Fixed,6*Slots+2);
        UE_LOG(LogTemp,Display,TEXT("TIDE lens f=%d zone=%d formation=%d mode=%d side=%d t=%.5f next=%d near=%d window=%d travel=%d masks=%d shapes=%d step=%.4f turn=%.5f world=%.3f,%.3f,%.3f water=%.3f down=%.5f self=%d centre=%d upper=%d outside=%d link=%d"),
               Index,State.Region,State.Formation,State.CameraMode,State.Selected,State.Elapsed,int32(!Same),Near,Window,Travel,Ignored,Shapes,Step,Turn,Here.X,Here.Y,Here.Z,
               Here.Z-OceanState::Height(State,Here,true),State.Physics.Motion.Down,Self,Centre,Upper,Outside,Link);
        if(HarbourRun){
            Proof.Closing=Ending;Proof.Fresh=int32(!Same);Proof.Near=Near;
            Proof.Glass=Window;Proof.Transit=Travel;Proof.Step=Step;Proof.Turn=Turn;
        }
        Mode=State.CameraMode;Last=Index;Area=State.Region;Elapsed=State.Elapsed;At=Here;Facing=Orientation;
    }
};

// Build a transient binary hierarchy over the actual cable triangles, keeping
// their strip order. Its lifetime is a single inspection of the drawn frame.
namespace CableView
{
    using namespace Carapace;
    static int32 Branch(FShell& Mesh,int32 At,int32 Count)
    {
        const int32 Slot=Mesh.Tree.AddDefaulted();
        FNode Record{};
        if(Count<=24){
            const auto& P=Mesh.Positions;
            Record.Lo=Record.Hi=P[Mesh.Faces[At].A];
            Record.Right=At;Record.Count=Count;
            for(int32 I=At;I<At+Count;++I){
                const auto& T=Mesh.Faces[I];
                for(const auto K:{T.A,T.B,T.C}){
                    Record.Lo=Record.Lo.ComponentMin(P[K]);
                    Record.Hi=Record.Hi.ComponentMax(P[K]);
                }
            }
        }else{
            const int32 N=Count/2;
            const int32 A=Branch(Mesh,At,N);
            const int32 B=Branch(Mesh,At+N,Count-N);
            Record.Right=B;
            Record.Lo=Mesh.Tree[A].Lo.ComponentMin(Mesh.Tree[B].Lo);
            Record.Hi=Mesh.Tree[A].Hi.ComponentMax(Mesh.Tree[B].Hi);
        }
        Mesh.Tree[Slot]=Record;
        return Slot;
    }
    static bool Read(FShell& Mesh,UProceduralMeshComponent& Screen)
    {
        const auto* Piece=Screen.GetProcMeshSection(0);
        if(!Piece||!Piece->bSectionVisible)return false;
        const auto& Points=Piece->ProcVertexBuffer;
        const auto& Indices=Piece->ProcIndexBuffer;
        if(!Points.Num()||!Indices.Num()||Indices.Num()%3)return false;
        const auto& Drawn=Screen.GetComponentTransform();
        Mesh.Positions.Reserve(Points.Num());
        for(const auto& V:Points){
            const auto P=Drawn.TransformPosition(V.Position)*.01;
            if(P.ContainsNaN())return false;
            Mesh.Positions.Add(FVector3f(P));
        }
        Mesh.Faces.Reserve(Indices.Num()/3);
        const uint32 Limit=Points.Num();
        for(int32 I=0;I<Indices.Num();I+=3){
            const auto A=Indices[I],B=Indices[I+1],C=Indices[I+2];
            if(A>=Limit||B>=Limit||C>=Limit)return false;
            Mesh.Faces.Add(FTriangle{A,B,C});
        }
        Mesh.Tree.Reserve(1+Mesh.Faces.Num()/6);
        Branch(Mesh,0,Mesh.Faces.Num());
        return true;
    }
}

void FTideStage::AuditHulls(FSounding& S,FTactical& Group,int32 Sample)const
{
    using namespace Carapace;
    using namespace Carapace::Pressure;
    FBody Visible[7];
    const int32 Drivers=Group.Engaged?1+Group.Friends:1;
    const int32 Creatures=Group.Engaged?3:1;
    const int32 Barge=Drivers+Creatures;
    double Error=0.,Turn=0.;
    int32 Missing=0,Surfaces=0,Hidden=0;
    auto Register=[&](int32 Index,const FBody& Physics,const FBoneSet& Skin,const FName* Labels){
        auto& Actual=Visible[Index];
        Actual.Form=Physics.Form;Actual.State=Physics.State;
        if(!Skin.Frame||!Physics.Count){++Missing;return;}
        if(Skin.Frame->bHiddenInGame){
            if(Physics.Form!=EForm::Animal||Physics.State->Boss>0)++Missing;
            else ++Hidden;
            return;
        }
        uint64 Used=0;
        for(int32 L=0;L<Physics.Count;++L){
            const auto& Member=Physics.Member[L];
            const USceneComponent* Part=Labels?static_cast<const USceneComponent*>(Skin.Get(Labels[Member.Id])):Skin.Frame;
            if(!Part||!Part->IsVisible()||Part->bHiddenInGame){++Missing;continue;}
            const auto& W=Part->GetComponentTransform();
            if(!W.GetScale3D().Equals(FVector::OneVector,1.e-5))++Missing;
            const FTransform T(W.GetRotation(),W.GetLocation()*.01);
            const double Residual=FVector::Distance(T.GetLocation(),Member.Pose.GetLocation());
            const double Angle=T.GetRotation().AngularDistance(Member.Pose.GetRotation());
            if(Residual>.001||Angle>.0001){
                UE_LOG(LogTemp,Display,TEXT("TIDE alignment f=%d slot=%d id=%d error=%.7f angle=%.7f"),
                    Sample,Index,Member.Id,Residual,Angle);
            }
            Error=FMath::Max(Error,Residual);Turn=FMath::Max(Turn,Angle);
            Actual.Add(*Member.Surface,T,Member.Id);
            ++Surfaces;Used|=uint64(1)<<Member.Id;
        }
        if(Physics.Form==EForm::Pilot){
            const auto& Bones=Armour[Physics.State->FrameId]->Bones;
            for(int32 I=0;I<Bones.Num;++I){
                if(Used&(uint64(1)<<I))continue;
                const auto* Component=Skin.Get(Bones.Id[I]);
                if(Component&&Component->IsVisible()&&!Component->bHiddenInGame)++Missing;
            }
        }
    };
    auto Pilot=[&](int32 Index,FSounding& State,const FBoneSet& Skin){
        if(!Carapace::PrepareMachine(State.FrameId)){++Missing;return;}
        FBody Model;Model.Driver(State,true);
        Register(Index,Model,Skin,Armour[State.FrameId]->Bones.Id);
    };
    auto Monster=[&](int32 Index,FSounding& State,const FBoneSet& Skin){
        if(!State.Physics.Animal.Bind){++Missing;return;}
        FBody Model;Model.Creature(State);
        Register(Index,Model,Skin,State.Physics.Animal.Id);
    };
    Pilot(0,S,Rig);
    Monster(Drivers,S,Ray);
    for(int32 I=1;I<Drivers;++I){
        auto& Guest=Group.Escorts[I-1];
        Pilot(I,Guest,Machines[Guest.FrameId]);
    }
    for(int32 I=1;I<Creatures;++I){
        auto& Guest=Group.Tracks[I-1];
        Monster(Drivers+I,Guest,Fauna[Guest.BeastId]);
    }
#if WITH_EDITOR
    if(SeaView==16){
        // Independently probe the visible railings, irrespective of which
        // ship index is advancing the physics in the A/B capture.
        static FShell Trim;
        if(!Trim.Tree.Num()){
            const FString Source=FPaths::ProjectDir()/TEXT("Local/Contact/Passenger.uth");
            TUniquePtr<FArchive> Input(IFileManager::Get().CreateFileReader(*Source));
            if(!Input){UE_LOG(LogTemp,Error,TEXT("TIDE missing fitting probe"));return;}
            ANSICHAR PartName[24]={};
            Input->Serialize(PartName,24);
            if(Input->IsError()||PartName[23]||FString(ANSI_TO_TCHAR(PartName))!=TEXT("Passenger")||!Trim.Read(*Input)){
                UE_LOG(LogTemp,Error,TEXT("TIDE invalid fitting probe"));return;
            }
        }
        auto* Skin=Passenger.Get(TEXT("Passenger"));
        if(!Skin||!Skin->GetProcMeshSection(0)||Skin->GetProcMeshSection(0)->ProcIndexBuffer.Num()!=Trim.Faces.Num()*3){
            UE_LOG(LogTemp,Error,TEXT("TIDE missing rail mesh"));return;
        }
        const auto& W=Skin->GetComponentTransform();
        const FTransform LocalBoat(W.GetRotation(),W.GetLocation()*.01);
        FBody Parts;Parts.Form=EForm::Boat;Parts.State=&S;
        Parts.Add(Trim,LocalBoat,0);
        FTouch SampleHit;
        const bool Cuts=Intersects(Visible[0],Parts,FVector::ZeroVector,SampleHit);
        const auto Point=Cuts?LocalBoat.InverseTransformPosition(SampleHit.Hit.At):FVector::ZeroVector;
        UE_LOG(LogTemp,Display,TEXT("TIDE trim f=%d zone=%d area=%d t=%.6f cross=%d x=%.5f y=%.5f z=%.5f missing=%d"),
            Sample,S.Region,Harbour(S.Region).Ferry.Faces.Num(),S.Elapsed,int32(Cuts),Point.X,Point.Y,Point.Z,Missing);
        // The prior version deliberately has no fitting in the solver.
        // Report that mismatch in the record instead of accepting it.
        if(FParse::Param(FCommandLine::Get(),TEXT("TrimPrior")))return;
    }
#endif
    FBody FerrySkin;FerrySkin.Ferry(S);
    Register(Barge,FerrySkin,Boat,nullptr);
    // The single indexed hull covers three separate visible components.
    // Checking just the common root would miss a newly attached fitting
    // with a different transform or an old index without the deck details.
    int32 BoatFaces=0;
    auto VesselPart=[&](const FBoneSet& Set,FName Name){
        auto* Detail=Set.Get(Name);
        if(!Detail||!Set.Frame||Set.Frame->bHiddenInGame||!Detail->IsVisible()||Detail->bHiddenInGame){++Missing;return;}
        const auto& Component=Detail->GetComponentTransform();
        const auto& Pose=FerrySkin.Member[0].Pose;
        const double Distance=FVector::Distance(Component.GetLocation()*.01,Pose.GetLocation());
        const double Angle=Component.GetRotation().AngularDistance(Pose.GetRotation());
        if(!Component.GetScale3D().Equals(FVector::OneVector,1.e-5)||Distance>.001||Angle>.0001)++Missing;
        Error=FMath::Max(Error,Distance);Turn=FMath::Max(Turn,Angle);
        const auto* Geometry=Detail->GetProcMeshSection(0);
        if(!Geometry||!Geometry->bSectionVisible){++Missing;return;}
        BoatFaces+=Geometry->ProcIndexBuffer.Num()/3;
    };
    VesselPart(Boat,TEXT("Ferry"));VesselPart(Boat,TEXT("Saloon"));VesselPart(Passenger,TEXT("Passenger"));
    if(FerrySkin.Count!=1||BoatFaces!=FerrySkin.Member[0].Surface->Faces.Num()){
        ++Missing;
        UE_LOG(LogTemp,Error,TEXT("TIDE incomplete ferry surface frame=%d displayed=%d"),Sample,BoatFaces);
    }
    FShell Ropes[3];
    for(int32 I=0;I<Drivers;++I){
        const auto& PilotState=I?Group.Escorts[I-1]:S;
        const auto& P=PilotState.Physics;
        const auto& L=P.Line;
        auto* Wire=I?Tows[I-1]:Cable;
        const bool Shown=Wire&&Wire->IsVisible()&&!Wire->bHiddenInGame;
        const bool InUse=L.Live&&PilotState.Left==0;
        const bool Expected=InUse&&L.WireSpan(P.Machine.Socket)>=(L.Shoe.Set?.15:1.35);
        if(Shown!=Expected)++Missing;
        if(!Shown&&!InUse)continue;
        auto& Mesh=Ropes[I];
        int32 Tested=0,Hits=0;
        if(Shown){
            if(!CableView::Read(Mesh,*Wire))++Missing;
            else{
                FBody Cord;Cord.Form=EForm::Pilot;Cord.State=Visible[I].State;
                Cord.Add(Mesh,FTransform::Identity,0);
                for(int32 K=0;K<=Barge;++K){
                    if(I==K||!Visible[K].Count)continue;
                    ++Tested;
                    FTouch Contact;
                    if(!Intersects(Cord,Visible[K],FVector::ZeroVector,Contact))continue;
                    ++Hits;
                    UE_LOG(LogTemp,Display,TEXT("TIDE wire contact f=%d slot=%d actor=%d part=%d point=%.4f,%.4f,%.4f"),
                        Sample,I,K,Contact.Second,Contact.Hit.At.X,Contact.Hit.At.Y,Contact.Hit.At.Z);
                }
            }
        }
        UE_LOG(LogTemp,Display,TEXT("TIDE wire f=%d slot=%d active=%d drawn=%d expected=%d faces=%d tested=%d cuts=%d span=%.5f span0=%.5f bend=%.5f"),
            Sample,I,int32(InUse),int32(Shown),int32(Expected),Mesh.Faces.Num(),Tested,Hits,L.WireSpan(P.Machine.Socket),
            FVector::Distance(P.Machine.Socket,L.Hook),L.Shoe.Bend.Size());
    }
    if(ReviewEye&&!Missing){
        if(!TestedEye)TestedEye=MakeShared<FTideEyeSample>();
        TestedEye->Inspect(*this,S,Visible,Barge,Sample);
    }
    int32 Crossings[5]{},PairsSeen=0;
    for(int32 A=0;A<Barge;++A)for(int32 B=A+1;B<=Barge;++B){
        if(!Visible[A].Count||!Visible[B].Count)continue;
        ++PairsSeen;
        FTouch Touch;
        if(!Intersects(Visible[A],Visible[B],FVector::ZeroVector,Touch))continue;
        const int32 Kind=A<Drivers?(B<Drivers?3:B==Barge?1:0):B==Barge?2:4;
        ++Crossings[Kind];
        UE_LOG(LogTemp,Display,TEXT("TIDE visible intersection f=%d actors=%d,%d joints=%d,%d point=%.4f,%.4f,%.4f"),
            Sample,A,B,Touch.First,Touch.Second,Touch.Hit.At.X,Touch.Hit.At.Y,Touch.Hit.At.Z);
    }
    if(TestedEye&&TestedEye->HarbourRun){
        auto& Proof=TestedEye->Proof;
        Proof.Frame=Sample;Proof.Missing=Missing;Proof.Poses=Surfaces;
        Proof.Pairs=PairsSeen;Proof.Boat=BoatFaces;Proof.BadPose=Error>=.001||Turn>=.0001;
        Proof.Crossed=Crossings[0]+Crossings[1]+Crossings[2]+Crossings[3]+Crossings[4];
    }
    UE_LOG(LogTemp,Display,TEXT("TIDE visible f=%d poses=%d pairs=%d absent=%d hidden=%d error=%.8f angle=%.8f MK=%d MB=%d KB=%d MM=%d KK=%d ship_faces=%d"),
        Sample,Surfaces,PairsSeen,Missing,Hidden,Error,Turn,Crossings[0],Crossings[1],Crossings[2],Crossings[3],Crossings[4],BoatFaces);
}

#include "HarbourWitness.inl"
