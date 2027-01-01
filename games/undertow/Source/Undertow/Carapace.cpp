#include "Dynamics.h"
#include "Sounding.h"
#include "PoseControls.h"
#include "Misc/FileHelper.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"
#include "Misc/Paths.h"
#include "Serialization/MemoryReader.h"
#include "HAL/FileManager.h"
#include <cstring>

namespace Carapace
{
    // Optional, per-physics-step timings for the editor replay. No changes
    // to the simulation time base, masks or contact tolerances.
#if WITH_EDITOR
    struct FContactClock
    {
        enum ESection {Joint,TransitPath,ArmLoad,Rigging,Restore,Seat,Across,Route,FreeLine,ClipEdge,Lead,GroundTruth,EndTest,Max};
        int32 Calls[Max]{};
        double Cost[Max]{};
        int32 Tested=0;
        FString Lines;
        const FSounding& State;
        double Start=0.;
        static FContactClock*& Current()
        {
            static thread_local FContactClock* Meter=nullptr;
            return Meter;
        }
        FContactClock(const FSounding& S):State(S)
        {
            static const bool Enabled=FParse::Param(FCommandLine::Get(),TEXT("ContactClock"));
            if(Enabled){Start=FPlatformTime::Seconds();Current()=this;}
        }
        ~FContactClock()
        {
            if(!Start)return;
            Current()=nullptr;
            const double Ms=(FPlatformTime::Seconds()-Start)*1000.;
            if(Ms<21.)return;
            static const TCHAR* const Keys[Max]={TEXT("joint"),TEXT("transit"),TEXT("release"),TEXT("rig"),TEXT("recover"),TEXT("seat"),TEXT("arc"),TEXT("route"),TEXT("line"),TEXT("edge"),TEXT("lead"),TEXT("sweep"),TEXT("cross")};
            FString Detail;
            for(int32 I=0;I<Max;++I)if(Calls[I])
                Detail+=FString::Printf(TEXT(" %s=%d/%.2f"),Keys[I],Calls[I],Cost[I]*1000.);
            UE_LOG(LogTemp,Display,TEXT("TIDE budget t=%.5f step=%.3f fits=%d%s"),State.Elapsed,Ms,Tested,*(Detail+Lines));
        }
        struct FMeasure
        {
            FContactClock* Meter;
            ESection Block;
            double At;
            explicit FMeasure(ESection Area):Meter(Current()),Block(Area),At(Meter?FPlatformTime::Seconds():0.){}
            ~FMeasure(){
                if(!Meter)return;
                ++Meter->Calls[Block];
                Meter->Cost[Block]+=FPlatformTime::Seconds()-At;
            }
        };
    };
    #define TIDE_METER(Area) FContactClock::FMeasure Measure##Area(FContactClock::Area)
#else
    #define TIDE_METER(Area)
#endif
    struct FNode
    {
        FVector3f Lo,Hi;
        uint32 Right,Count;
    };
    struct FTriangle {uint32 A,B,C;};
    struct FShell
    {
        TArray<FVector3f> Positions;
        TArray<FTriangle> Faces;
        TArray<FNode> Tree;


        // A diagonal strut or rail has a box much wider than the actual metal.
        // Enclose a contiguous subtree in an infinite circular cylinder through
        // two of its vertices. All faces, not just the endpoints, are inside
        // by convexity. Invalid or short spans always use the original tests.
        struct FRod
        {
            uint32 Start,Finish;
            float Radius;
        };
        TArray<unsigned short> Lookup;
        TArray<FRod> Rods;
        void Section(uint32 Index,uint32 First,uint32 Limit)
        {
            if(Limit-First>160||Rods.Num()>=65534)return;
            const FNode& Box=Tree[Index];
            const double Span=(FVector(Box.Hi)-FVector(Box.Lo)).SizeSquared();
            if(Span<16.||Span>1.e6)return;
            uint32 I=0,J=0;
            double Reach=.36*Span;
            for(uint32 T=First;T<Limit;++T){
                const auto& V=Faces[T];
                const auto Test=[&](uint32 A,uint32 B){
                    const double D=(FVector(Positions[A])-FVector(Positions[B])).SizeSquared();
                    if(D>Reach){I=A;J=B;Reach=D;}
                };
                Test(V.A,V.B);Test(V.B,V.C);Test(V.C,V.A);
            }
            if(I==J)return;
            const FVector Origin(Positions[I]);
            const FVector Axis=FVector(Positions[J])-Origin;
            double Far=0.;
            const auto Extend=[&](uint32 K){
                Far=FMath::Max(Far,((FVector(Positions[K])-Origin)^Axis).SizeSquared());
            };
            for(uint32 T=First;T<Limit;++T){
                const auto& V=Faces[T];Extend(V.A);Extend(V.B);Extend(V.C);
                if(Far>Reach*Reach*.0625)return;
            }
            if(Lookup.IsEmpty()){
                Lookup.SetNumUninitialized(Tree.Num());
                for(auto& Ref:Lookup)Ref=0;
            }
            Rods.Add(FRod{I,J,float(FMath::Sqrt(Far/Reach)*1.00001+1.e-5)});
            Lookup[Index]=static_cast<unsigned short>(Rods.Num());
        }

        // Verify preorder, depth and disjoint leaves up front. A bad payload must
        // fail loading, never lose a limb halfway through a contact query.
        bool ValidBranch(uint32& Next,uint32& Covered,int32 Depth)
        {
            if(Depth>44 || Next>=uint32(Tree.Num()))return false;
            const uint32 Index=Next,First=Covered;
            const FNode& N=Tree[Next++];
            if(N.Lo.ContainsNaN()||N.Hi.ContainsNaN()||N.Lo.X>N.Hi.X||N.Lo.Y>N.Hi.Y||N.Lo.Z>N.Hi.Z)return false;
            if(!N.Count){
                if(N.Right<=Next||N.Right>=uint32(Tree.Num()))return false;
                if(!ValidBranch(Next,Covered,Depth+1)||Next!=N.Right||!ValidBranch(Next,Covered,Depth+1))return false;
                Section(Index,First,Covered);return true;
            }
            if(N.Right!=Covered||N.Count>uint32(Faces.Num())-Covered)return false;
            Covered+=N.Count;
            Section(Index,First,Covered);
            return true;
        }
        bool Read(FArchive& Reader)
        {
            static_assert(sizeof(FNode)==32 && sizeof(FTriangle)==12 && sizeof(FVector3f)==12);
            uint32 V=0,T=0,K=0;
            Reader<<V<<T<<K;
            if(Reader.IsError()||!V||!T||!K||V>1000000||T>1000000||K>400000)return false;
            if(Reader.TotalSize()-Reader.Tell()<int64(V)*12+int64(T)*12+int64(K)*32)return false;
            Positions.SetNumUninitialized(V);
            Faces.SetNumUninitialized(T);
            Tree.SetNumUninitialized(K);
            Reader.Serialize(Positions.GetData(),V*sizeof(FVector3f));
            Reader.Serialize(Faces.GetData(),T*sizeof(FTriangle));
            Reader.Serialize(Tree.GetData(),K*sizeof(FNode));
            if(Reader.IsError())return false;
            for(const auto& Pos:Positions)if(Pos.ContainsNaN())return false;
            for(const auto& Tri:Faces)if(Tri.A>=V||Tri.B>=V||Tri.C>=V)return false;
            Lookup.Reset();Rods.Reset();
            uint32 Next=0,Covered=0;
            return ValidBranch(Next,Covered,0)&&Next==K&&Covered==T;
        }
        FVector Extreme(FVector Axis)const
        {
            FVector Best(Positions[0]);
            for(const auto& P:Positions)if((FVector(P)|Axis)>(Best|Axis))Best=FVector(P);
            return Best;
        }
    };
    struct FExterior
    {
        FShell Link[FSwimmer::Count];
        FAbyssBind Bones;
        int32 Total=0;
        bool ReadBind(const FString& File,bool Machine)
        {
            // Seek over visual vertices. The render asset is the authoritative
            // rest hierarchy. No independent second copy of the art pivots.
            TUniquePtr<FArchive> R(IFileManager::Get().CreateFileReader(*File));
            if(!R||R->TotalSize()<8)return false;
            uint32 Magic=0,N=0;
            (*R)<<Magic<<N;
            if(Magic!=0x334d5455||!N||N>FSwimmer::Count)return false;
            for(uint32 I=0;I<N;I++){
                ANSICHAR Name[24]={},Parent[24]={};
                FVector3f Pivot;
                uint32 V=0,T=0;
                if(R->TotalSize()-R->Tell()<68)return false;
                R->Serialize(Name,24);R->Serialize(Parent,24);
                R->Serialize(&Pivot,12);
                (*R)<<V<<T;
                if(R->IsError()||!Name[0]||Name[23]||Parent[23]||Pivot.ContainsNaN()||V>5000000||T>15000000)return false;
                const FName ID(ANSI_TO_TCHAR(Name));
                const int32 P=Bones.Find(FName(ANSI_TO_TCHAR(Parent)));
                if(Bones.Find(ID)>=0||(I==0?(ID!=FName(Machine?"Pelvis":"Body")||Parent[0]!=0):P<0))return false;
                Bones.Id[I]=ID;
                if(!Machine)Bones.Classify(I,FString(ANSI_TO_TCHAR(Name)));
                else{
                    // Signed chain depth, starting with each shoulder.
                    Bones.Side[I]=ID==FName("ArmP")?-1:ID==FName("ArmS")?1:
                        P<0||!Bones.Side[P]?0:Bones.Side[P]+(Bones.Side[P]>0?1:-1);
                }
                Bones.Parent[I]=P;
                Bones.Rest[I]=FVector(Pivot);
                Bones.Local[I]=P<0?FVector(Pivot):FVector(Pivot)-Bones.Rest[P];
                Bones.Num++;
                const int64 End=R->Tell()+int64(V)*48+int64(T)*4;
                if(End>R->TotalSize())return false;
                R->Seek(End);
            }
            return R->Tell()==R->TotalSize() && (Machine?(Bones.Find(FName("Head"))>=0 && Bones.Find(FName("Hull"))>=0):(Bones.Head>=0 && Bones.Mouth>=0));
        }
        bool Load(int32 Variant,bool Machine=false)
        {
            const FString Stem=Machine?FString::Printf(TEXT("m%02d"),Variant+1):FString::Printf(TEXT("k%02d"),Variant+1);
            const FString Path=FPaths::ProjectContentDir()/TEXT("Payload")/Stem;
            if(!ReadBind(Path+TEXT(".utm"),Machine))return false;
            TArray<uint8> Source;
            if(!FFileHelper::LoadFileToArray(Source,*(Path+TEXT(".uth")))||Source.Num()<8)return false;
            FMemoryReader Reader(Source);
            uint32 Magic=0,N=0;
            Reader<<Magic<<N;
            if(Magic!=0x31485455||N!=uint32(Bones.Num))return false;
            for(uint32 I=0;I<N;I++){
                ANSICHAR Name[24]={};
                if(Reader.TotalSize()-Reader.Tell()<36)return false;
                Reader.Serialize(Name,24);
                if(Reader.IsError()||!Name[0]||Name[23])return false;
                const int32 Index=Bones.Find(FName(ANSI_TO_TCHAR(Name)));
                if(Index<0||!Link[Index].Tree.IsEmpty())return false;
                auto& Shell=Link[Index];
                if(!Shell.Read(Reader))return false;
                const auto& Root=Shell.Tree[0];
                Bones.Centre[Index]=(FVector(Root.Lo)+FVector(Root.Hi))*.5;
                Bones.HalfSize[Index]=(FVector(Root.Hi)-FVector(Root.Lo))*.5;
                if(Machine){Total+=Shell.Faces.Num();continue;}
                const FString Label=ANSI_TO_TCHAR(Name);
                FVector Axis=FVector::DownVector;
                if(Label==TEXT("Head")||Label==TEXT("Maw"))Axis=FVector::ForwardVector;
                else if(Label.StartsWith(TEXT("Tail")))Axis=Bones.Local[Index].GetSafeNormal();
                else if(Label.StartsWith(TEXT("Fin")))Axis=FVector(0,Bones.Rest[Index].Y<0?-1.:1.,0);
                Bones.Tip[Index]=Shell.Extreme(Axis);
                // Locate skin nearest to ten staggered sites on the flanks.
                // Store the vertex, not the point on the bounding ellipsoid.
                // No vertex scans are needed in the presentation update.
                const auto Role=Bones.Role[Index];
                if(Role==EAbyssPart::Body||Role==EAbyssPart::Head||Role==EAbyssPart::Neck||
                   Role==EAbyssPart::Shell||Role==EAbyssPart::Fore||Role==EAbyssPart::Tail||Role==EAbyssPart::Fluke){
                    const FVector Scale=Bones.HalfSize[Index].ComponentMax(FVector(.05));
                    const FVector Mid=Bones.Centre[Index];
                    double Error[FAbyssBind::GutterCount];
                    for(double& E:Error)E=DBL_MAX;
                    const int32 Step=FMath::Max(1,Shell.Positions.Num()/5000);
                    for(int32 Row=0;Row<Shell.Positions.Num();Row+=Step){
                        const FVector Point(Shell.Positions[Row]);
                        const FVector Q=(Point-Mid)/Scale;
                        for(int32 K=0;K<FAbyssBind::GutterCount;++K){
                            const double Side=K%2?1.:-1.;
                            const FVector Target(-.7+.35*(K/2),Side,(K%4<2?.32:-.28)+Side*.087);
                            const double Dist=FVector::DistSquared(Q,Target);
                            if(Dist<Error[K]){
                                Bones.Gutter[Index][K]=Point;
                                Error[K]=Dist;
                            }
                        }
                    }
                }
                Total+=Shell.Faces.Num();
            }
            return Reader.Tell()==Reader.TotalSize();
        }
    };
    static TUniquePtr<FExterior>& Hulls(int32 Variant)
    {
        static TUniquePtr<FExterior> Data[3];
        return Data[FMath::Clamp(Variant,0,2)];
    }
    bool Prepare(int32 BeastId)
    {
        if(BeastId<0||BeastId>2)return false;
        auto& Slot=Hulls(BeastId);
        if(Slot)return true;
        auto Trial=MakeUnique<FExterior>();
        if(!Trial->Load(BeastId)){
            UE_LOG(LogTemp,Error,TEXT("TIDE cannot bind k%02d contact geometry to its mesh"),BeastId+1);
            return false;
        }
        Slot=MoveTemp(Trial);
        UE_LOG(LogTemp,Display,TEXT("TIDE k%02d contact surface %d triangles on %d moving parts"),BeastId+1,Slot->Total,Slot->Bones.Num);
        return true;
    }
    const FAbyssBind* Skeleton(int32 BeastId)
    {
        return Prepare(BeastId)?&Hulls(BeastId)->Bones:nullptr;
    }
    int32 TriangleCount(int32 BeastId)
    {
        const auto& H=Hulls(BeastId);
        return H?H->Total:0;
    }
    static bool Extremum(const FSwimmer& Creature,int32 Bone,double Height,FVector& Point,double Sign)
    {
        const auto& H=Hulls(Creature.Variant);
        if(!H||Bone<0||Bone>=Creature.Num||Creature.Bind!=&H->Bones)return false;
        const FShell& S=H->Link[Bone];
        const FTransform& Pose=Creature.Link[Bone];
        const FVector Up=Pose.GetRotation().UnrotateVector(FVector::UpVector)*Sign;
        // Project the low corner of each BVH node onto world Z. Every linear
        // triangle reaches its minimum at one of its vertices, even on the lip
        // of a tilted claw. Reject above-water branches before touching faces.
        double Lowest=(Height-Pose.GetLocation().Z)*Sign;
        int32 Best=-1;
        auto Accept=[&](uint32 I){
            const FVector3f& P=S.Positions[I];
            const double Z=Up.X*P.X+Up.Y*P.Y+Up.Z*P.Z;
            if(Z<Lowest){Lowest=Z;Best=int32(I);}
        };
        uint32 Stack[48]={0};
        int32 Pending=1;
        while(Pending){
            const uint32 At=Stack[--Pending];
            const auto& N=S.Tree[At];
            const double Bottom=Up.X*(Up.X<0.?N.Hi.X:N.Lo.X)+Up.Y*(Up.Y<0.?N.Hi.Y:N.Lo.Y)+Up.Z*(Up.Z<0.?N.Hi.Z:N.Lo.Z);
            if(Bottom>=Lowest)continue;
            if(!N.Count){
                checkSlow(Pending<=46);
                Stack[Pending++]=N.Right;
                Stack[Pending++]=At+1;
            }else for(uint32 J=N.Right;J<N.Right+N.Count;++J){
                const auto& T=S.Faces[J];
                Accept(T.A);Accept(T.B);Accept(T.C);
            }
        }
        if(Best<0)return false;
        Point=Pose.TransformPosition(FVector(S.Positions[Best]));
        return true;
    }
    bool Below(const FSwimmer& Creature,int32 Bone,double Height,FVector& Point)
    {
        return Extremum(Creature,Bone,Height,Point,1.);
    }
    bool Above(const FSwimmer& Creature,int32 Bone,double Height,FVector& Point)
    {
        return Extremum(Creature,Bone,Height,Point,-1.);
    }
    // Only queried while the upper crest lies in the narrow band between a
    // trough and a local wave. The ship grid uses a two metre bilinear cell.
    // For the spectrum, sum A*k^2*(1+4q) = .44414; interpolation over 2 m
    // therefore differs by at most .223*scale m. Refine the uncertain band
    // against the actual water, including the displaced field. No per-render
    // vertex queries and no history shared between adjacent animals.
    struct FWaterline
    {
        struct FCell{int32 X=0,Y=0;float Height=0.;bool Valid=false;};
        FCell Cells[256];
        // Incident triangles repeatedly visit the same vertex. Store the
        // actual key, not a hashed 'already submerged' flag: an eviction
        // merely does the work again. UTH limits each link to 1M vertices.
        uint32 Seen[512]{};
        bool Repeated(uint32 Link,uint32 Vertex)
        {
            const uint32 Key=((Link+1u)<<20)|Vertex;
            uint32& Last=Seen[Vertex&511u];
            if(Last==Key)return true;
            Last=Key;
            return false;
        }
        const FSounding& Sea;
        const double Low,Error;
        explicit FWaterline(const FSounding& State,double Limit)
            :Sea(State),Low(Limit),Error(.225*OceanState::WaveScale(State)+.002){}
        double Value(int32 X,int32 Y)
        {
            FCell& Cell=Cells[(X&15)+16*(Y&15)];
            if(!Cell.Valid||Cell.X!=X||Cell.Y!=Y){
                Cell.X=X;Cell.Y=Y;Cell.Valid=true;
                Cell.Height=float(OceanState::Height(Sea,FVector(2.*X,2.*Y,0.),true));
            }
            return Cell.Height;
        }
        bool Open(const FVector& At,double Guard=.012)
        {
            if(At.Z<Low-Guard)return false;
            const double X=.5*At.X,Y=.5*At.Y;
            const int32 I=FMath::FloorToInt(X),J=FMath::FloorToInt(Y);
            const double A=FMath::Lerp(Value(I,J),Value(I+1,J),X-I);
            const double B=FMath::Lerp(Value(I,J+1),Value(I+1,J+1),X-I);
            const double Gap=At.Z+Guard-FMath::Lerp(A,B,Y-J);
            if(Gap< -Error)return false;
            if(Gap>Error)return true;
            return At.Z+Guard>=OceanState::Height(Sea,At,true);
        }
    };

    bool AtWaterline(const FSounding& S,const FSwimmer& Creature,double Low,FVector& Witness)
    {
        const auto& H=Hulls(Creature.Variant);
        if(!H||Creature.Bind!=&H->Bones)return true;
        FWaterline Grid(S,Low);
        for(int32 I=0;I<Creature.Num;++I){
            const FShell& Link=H->Link[I];
            const FTransform& Pose=Creature.Link[I];
            const FVector Up=Pose.GetRotation().UnrotateVector(FVector::UpVector);
            const double Gate=Low-Pose.GetLocation().Z;
            uint32 Stack[48]={0};
            int32 Pending=1;
            while(Pending){
                const uint32 Index=Stack[--Pending];
                const auto& N=Link.Tree[Index];
                const double High=Up.X*(Up.X>0.?N.Hi.X:N.Lo.X)+Up.Y*(Up.Y>0.?N.Hi.Y:N.Lo.Y)+Up.Z*(Up.Z>0.?N.Hi.Z:N.Lo.Z);
                if(High<Gate)continue;
                if(!N.Count){
                    checkSlow(Pending<=46);
                    Stack[Pending++]=N.Right;
                    Stack[Pending++]=Index+1;
                    continue;
                }
                for(uint32 J=N.Right;J<N.Right+N.Count;++J){
                    const auto& Face=Link.Faces[J];
                    for(uint32 K:{Face.A,Face.B,Face.C}){
                        const auto& Local=Link.Positions[K];
                        if(Up.X*Local.X+Up.Y*Local.Y+Up.Z*Local.Z<Gate||Grid.Repeated(uint32(I),K))continue;
                        const auto Q=Pose.TransformPosition(FVector(Local));
                        if(Grid.Open(Q)){Witness=Q;return true;}
                    }
                }
            }
        }
        return false;
    }

    // Möller–Trumbore for the rail slug. Normal direction is resolved against relative travel.
    static bool Intersect(const FVector& Start,const FVector& D,const FVector& A,const FVector& B,const FVector& C,double& Hit)
    {
        const FVector X=B-A,Y=C-A,P=D^Y;
        double Det=X|P;
        if(FMath::Abs(Det)<1.e-12)return false;
        const FVector T=Start-A;
        const double U=(T|P)/Det;
        // At an authored edge a world -> local round trip can push every
        // adjacent face a few ulps outside. Keep the tolerance in *barycentric*
        // space (under 0.01 micrometre on a 100 m edge), not a projectile radius.
        constexpr double EdgeError=8.e-11;
        if(U< -EdgeError||U>1.+EdgeError)return false;
        const FVector Q=T^X;
        const double V=(Q|D)/Det;
        if(V< -EdgeError||U+V>1.+EdgeError)return false;
        const double R=(Q|Y)/Det;
        if(R<0||R>1||R>=Hit)return false;
        Hit=R;return true;
    }
    // Metre-space meshes include fine chamfers well below the usual
    // normalisation tolerance. Work in face coordinates up to the last
    // division. A collapsed face still has its three material edges.
    FVector OnFacet(FVector Point,FVector A,FVector B,FVector C)
    {
        const auto AB=B-A,AC=C-A,AP=Point-A;
        const double U=AB|AP,V=AC|AP;
        if(U<=0.&&V<=0.)return A;
        const auto BP=Point-B;
        const double X=AB|BP,Y=AC|BP;
        if(X>=0.&&Y<=X)return B;
        const double CEdge=U*Y-X*V;
        if(CEdge<=0.&&U>=0.&&X<=0.&&U>X)return A+AB*(U/(U-X));
        const auto CP=Point-C;
        const double P=AB|CP,Q=AC|CP;
        if(Q>=0.&&P<=Q)return C;
        const double BEdge=P*V-U*Q;
        if(BEdge<=0.&&V>=0.&&Q<=0.&&V>Q)return A+AC*(V/(V-Q));
        const double AEdge=X*Q-P*Y;
        const double FromB=Y-X,FromC=P-Q;
        if(AEdge<=0.&&FromB>=0.&&FromC>=0.&&FromB+FromC>0.)return B+(C-B)*(FromB/(FromB+FromC));
        const double Sum=AEdge+BEdge+CEdge;
        if(Sum>0.&&AEdge>=0.&&BEdge>=0.&&CEdge>=0.)return A+(AB*BEdge+AC*CEdge)/Sum;
        const auto OnEdge=[&](const FVector& First,const FVector& Last){
            const auto Edge=Last-First;
            const auto Den=Edge.SizeSquared();
            return Den>0.?First+Edge*FMath::Clamp(((Point-First)|Edge)/Den,0.,1.):First;
        };
        auto Best=OnEdge(A,B);
        for(const FVector& Site:{OnEdge(B,C),OnEdge(C,A)})
            if((Site-Point).SizeSquared()<(Best-Point).SizeSquared())Best=Site;
        return Best;
    }
    // The broad and narrow phases must agree at a grazing sphere contact.
    constexpr double SphereSkin=.0002;
    static bool SphereTest(FVector Start,FVector D,const FVector& A,const FVector& B,const FVector& C,double Radius,double& Max,FVector& Surface)
    {
        // Conservative advancement using the support plane of the convex triangle.
        // Each step stops before the first possible contact, including glancing edge hits.
        double R=0;
        for(int I=0;I<12 && R<Max && R<=1.;I++){
            FVector Center=Start+D*R;
            Surface=OnFacet(Center,A,B,C);
            FVector N=Center-Surface;
            double Squared=N.SizeSquared();
            if(Squared<=(Radius+SphereSkin)*(Radius+SphereSkin)){Max=R;return true;}
            double Div=-(D|N);
            if(Div<1.e-11)return false;
            const double Length=FMath::Sqrt(Squared);
            const double Next=R+(Squared-Radius*Length)/Div;
            // The hard sphere can arrive just after the interval, while
            // the endpoint is already on the contact skin. A subsequent
            // stationary query would then start inside an accepted pose.
            // Skip the endpoint only when the supporting plane also
            // separates the whole skin at the end of this step.
            R=Next>1.&&Max>1.&&R<1.&&(Next-1.)*Div<=SphereSkin*Length?1.:Next;
        }
        return false;
    }
    // Both character and environmental rays use the same relative-motion,
    // rounded-edge and nearest-hit rules. Static bodies use identical poses.
    template<bool BlockOnly=false>
    static void SweepRigid(const FShell& S,const FTransform& Prior,const FTransform& Pose,
        int32 Bone,const FVector& A,const FVector& B,double Radius,FBlow& Result,const FAbyssBind* Bite=nullptr)
    {
        const FVector Local=Prior.InverseTransformPosition(A);
        const FVector End=Pose.InverseTransformPosition(B);
        const FVector Delta=End-Local;
        const double Pad=Radius>0.?Radius+SphereSkin:1.e-8;
        const double LengthSquared=Delta.SizeSquared();
        const double InverseLength=LengthSquared>1.e-18?1./LengthSquared:0.;
        const double Rounded=Pad+1.e-7;
        const FVector Lo=Local.ComponentMin(End)-FVector(Pad),Hi=Local.ComponentMax(End)+FVector(Pad);
        const FVector Inv(Delta.X==0.?0.:1./Delta.X,Delta.Y==0.?0.:1./Delta.Y,Delta.Z==0.?0.:1./Delta.Z);
        uint32 Stack[48]={0};int32 Pointer=1;
        while(Pointer && Result.When>0.){
            const uint32 Branch=Stack[--Pointer];
            const FNode& Box=S.Tree[Branch];
            if(Box.Hi.X<Lo.X||Box.Lo.X>Hi.X||Box.Hi.Y<Lo.Y||Box.Lo.Y>Hi.Y||Box.Hi.Z<Lo.Z||Box.Lo.Z>Hi.Z)continue;
            // Parallel slabs were accepted by the swept AABB above. Non-moving
            // axes must not clamp the exit time to zero on an exact box face.
            double Entry=0.,Exit=Result.When;
            for(int Axis=0;Axis<3;Axis++){
                if(Inv[Axis]==0.)continue;
                const double X=(Box.Lo[Axis]-Pad-Local[Axis])*Inv[Axis];
                const double Y=(Box.Hi[Axis]+Pad-Local[Axis])*Inv[Axis];
                Entry=FMath::Max(Entry,FMath::Min(X,Y));
                Exit=FMath::Min(Exit,FMath::Max(X,Y));
            }
            if(Entry>Exit)continue;
            // Clipping a thick segment against the enlarged slabs leaves
            // empty corners. Over the surviving interval, even the nearest
            // corner of the centre-line envelope must be in reach.
            if(Radius>0.){
                const FVector L=Local+Delta*Entry,R=Local+Delta*Exit;
                const FVector Below=FVector(Box.Lo)-L.ComponentMax(R);
                const FVector Above=L.ComponentMin(R)-FVector(Box.Hi);
                if(Below.ComponentMax(Above).ComponentMax(FVector::ZeroVector).SizeSquared()>Rounded*Rounded)continue;
            }
            if(!Box.Count){
                checkSlow(Pointer<=46);
                Stack[Pointer++]=Box.Right;Stack[Pointer++]=Branch+1;
                continue;
            }
            for(uint32 Index=Box.Right;Index<Box.Right+Box.Count;Index++){
                auto& P=S.Faces[Index];
                const FVector U(S.Positions[P.A]),V(S.Positions[P.B]),W(S.Positions[P.C]);
                FVector Hit;
                double When=Result.When;
                if(Radius>0){
                    // Try one separating direction, from the face centroid
                    // to the closest point of the queried segment. The proof
                    // uses all three vertices and the entire time interval.
                    // Degenerate directions leave the original test in charge.
                    const FVector Offset=Local-(U+V+W)*(1./3.);
                    const FVector Axis=Offset+Delta*FMath::Clamp(-(Offset|Delta)*InverseLength,0.,FMath::Min(1.,When));
                    const double Nearest=FMath::Min(Axis|(Local-U),FMath::Min(Axis|(Local-V),Axis|(Local-W)));
                    const double Gap=Nearest+FMath::Min(0.,(Axis|Delta)*When);
                    if(Gap>0.&&Gap*Gap>Rounded*Rounded*Axis.SizeSquared())continue;
                    if(!SphereTest(Local,Delta,U,V,W,Radius,When,Hit))continue;
                }else{
                    if(!Intersect(Local,Delta,U,V,W,When))continue;
                    Hit=Local+Delta*When;
                }
                // K01's spreading horn blades and its teeth share a rigid
                // mesh. A lateral horn glance is not an occluding jaw.
                // Weapon sweeps still see the full, unmodified mesh.
                if(Bite){
                    // A wide crest extends around the cheek. The crushing
                    // envelope is opposed by the real lower dental arch.
                    // The upper plate still participates in a charge.
                    const double Size=Bite->Morphology();
                    const bool Wide=Size>1.01&&Bite->Mouth>=0;
                    const double Width=Wide?Bite->HalfSize[Bite->Mouth].Y:11.8;
                    const double Roof=Wide?Bite->Rest[Bite->Mouth].Z-Bite->Rest[Bite->Head].Z+
                        Bite->Centre[Bite->Mouth].Z+Bite->HalfSize[Bite->Mouth].Z:11.4;
                    if(FMath::Abs(Hit.Y)>Width||Hit.X<7.1*Size||Hit.Z>Roof)continue;
                }

                // A narrow bevel can be a perfectly valid triangle whose area
                // is below FVector's *length* tolerance. Only a genuinely
                // collapsed facet needs its rounded-edge separation normal.
                FVector Normal=((V-U)^(W-U)).GetSafeNormal(1.e-24);
                if(Normal.SizeSquared()<.5)
                    Normal=(Local+Delta*When-Hit).GetSafeNormal(1.e-20,-Delta.GetSafeNormal());
                if(Normal.SizeSquared()<.5)continue;
                Result.When=When;
                Result.Local=Hit;
                Result.Surface=Bone;
                if((Normal|Delta)>0)Normal=-Normal;
                Result.Normal=Pose.TransformVectorNoScale(Normal);
                Result.Direction=Pose.TransformVectorNoScale(Delta).GetSafeNormal();
                Result.At=FMath::Lerp(Prior.TransformPosition(Hit),Pose.TransformPosition(Hit),Result.When);
                // Only the cable occlusion card asks if any triangle blocks
                // this segment. The default query still returns the nearest.
                if constexpr(BlockOnly){if(Result.When<=1.)return;}
            }
        }
    }

    uint64 Candidates(const FSwimmer& Old,const FSwimmer& Next,const FVector& Root0,const FVector& End0,
        const FVector& Root1,const FVector& End1,double Padding)
    {
        if(!Next.Bind||Next.Bind!=Old.Bind||Padding<0.)return 0;
        const FExterior& Data=*Hulls(Next.Variant);
        uint64 Mask=0;
        for(int32 I=0;I<Next.Num;I++){
            // SweepRigid works in the moving bone's frame. World-space boxes
            // would be unsafe for an arm rotating while a blade crosses it.
            // After these four transforms, every row between the two ends
            // stays in their convex hull, expanded by the radius and bevel.
            const FVector A=Old.Link[I].InverseTransformPosition(Root0);
            const FVector B=Old.Link[I].InverseTransformPosition(End0);
            const FVector C=Next.Link[I].InverseTransformPosition(Root1);
            const FVector D=Next.Link[I].InverseTransformPosition(End1);
            const FVector Low=A.ComponentMin(B).ComponentMin(C.ComponentMin(D))-FVector(Padding);
            const FVector High=A.ComponentMax(B).ComponentMax(C.ComponentMax(D))+FVector(Padding);
            const FNode& Bound=Data.Link[I].Tree[0];
            if(Bound.Hi.X<Low.X||Bound.Lo.X>High.X||Bound.Hi.Y<Low.Y||Bound.Lo.Y>High.Y||
                Bound.Hi.Z<Low.Z||Bound.Lo.Z>High.Z)continue;
            Mask|=uint64(1)<<I;
        }
        return Mask;
    }

    bool Sweep(const FSwimmer& Old,const FSwimmer& Next,const FVector& A,const FVector& B,double Radius,FBlow& Result,uint64 ActiveParts,bool Bite)
    {
        if(!Next.Bind || Next.Bind!=Old.Bind || Radius<0)return false;
        const FExterior& Data=*Hulls(Next.Variant);
        const double Limit=Result.When;
        for(int Bone=0;ActiveParts&&Bone<Next.Num&&Result.When>0.;++Bone,ActiveParts>>=1){
            if(!(ActiveParts&1))continue;
            SweepRigid(Data.Link[Bone],Old.Link[Bone],Next.Link[Bone],Bone,A,B,Radius,Result,
                Bite&&Next.Variant==0&&Bone==Next.Bind->Head?Next.Bind:nullptr);
        }
        return Result.When<Limit;
    }

    struct FHarbourMesh
    {
        FShell Shore,Gate,Ferry;
        bool Bound=false;
        bool Load(int32 Region)
        {
            FString Path=FPaths::ProjectContentDir()/TEXT("Payload")/FString::Printf(TEXT("shore%d.uth"),Region);
#if WITH_EDITOR
            // Replay the archived index only in the editor's close-up
            // regression scene. Neither a normal match nor a packaged
            // binary has an override for the ship or the terrain.
            const auto Args=FCommandLine::Get();
            FString Scene;
            if(FParse::Param(Args,TEXT("TrimPrior"))&&FParse::Value(Args,TEXT("TideQA="),Scene)&&
                (Scene==TEXT("trimproof")||Scene==TEXT("trimfilm"))){
                Path=FPaths::ProjectDir()/TEXT("Local/HarbourStages/Legacy/Content/Payload")/FString::Printf(TEXT("shore%d.uth"),Region);
                UE_LOG(LogTemp,Display,TEXT("TIDE archive ferry zone=%d"),Region);
            }
#endif
            TUniquePtr<FArchive> R(IFileManager::Get().CreateFileReader(*Path));
            if(!R||R->TotalSize()<8)return false;
            uint32 Magic=0,N=0;
            (*R)<<Magic<<N;
            if(Magic!=0x31485455||N!=3)return false;
            auto Layer=[&](FShell& Shell,const TCHAR* Label){
                ANSICHAR Key[24]={};
                if(R->Tell()+36>R->TotalSize())return false;
                R->Serialize(Key,24);
                if(R->IsError()||!Key[0]||Key[23]||FString(ANSI_TO_TCHAR(Key))!=Label)return false;
                return Shell.Read(*R);
            };
            return Layer(Shore,TEXT("Shore"))&&Layer(Gate,TEXT("Gate"))&&Layer(Ferry,TEXT("Ferry"))
                &&R->Tell()==R->TotalSize();
        }
    };
    static const FHarbourMesh& Harbour(int32 Region)
    {
        // Accessed and warmed by the same game thread as the creature shells.
        static TUniquePtr<FHarbourMesh> Storage[3];
        auto& Entry=Storage[FMath::Clamp(Region,0,2)];
        if(!Entry){
            Entry=MakeUnique<FHarbourMesh>();
            Entry->Bound=Entry->Load(Region);
            if(!Entry->Bound){
                UE_LOG(LogTemp,Error,TEXT("TIDE cannot bind harbour collisions for region %d"),Region);
            }
        }
        return *Entry;
    }
    bool PrepareHarbour(int32 Region)
    {
        return Region>=0&&Region<=2&&Harbour(Region).Bound;
    }
    namespace Pairs
    {
        // Transform all boxes in A into B's coordinates, without building
        // or mutating world-space BVHs when a different opponent takes over.
        struct FSpace
        {
            FVector Origin,X,Y,Z,AX,AY,AZ;
            static FVector Abs(FVector V){return {FMath::Abs(V.X),FMath::Abs(V.Y),FMath::Abs(V.Z)};}
            FSpace(const FTransform& A,const FTransform& B)
            {
                Origin=B.InverseTransformPosition(A.GetLocation());
                const FQuat Q=B.GetRotation().Inverse()*A.GetRotation();
                X=Q.RotateVector(FVector::ForwardVector);
                Y=Q.RotateVector(FVector::RightVector);
                Z=Q.RotateVector(FVector::UpVector);
                AX=Abs(X);AY=Abs(Y);AZ=Abs(Z);
            }
            FORCEINLINE FVector Place(FVector P)const{return Origin+X*P.X+Y*P.Y+Z*P.Z;}
            FORCEINLINE bool Separated(const FNode& A,const FNode& B,double& First,double& Second)const
            {
                const FVector U(A.Lo),V(B.Lo);
                const FVector P=(FVector(A.Hi)-U)*.5,Q=(FVector(B.Hi)-V)*.5;
                const FVector D=Place(U+P)-(V+Q);
                const FVector Limit=Q+AX*P.X+AY*P.Y+AZ*P.Z;
                if(FMath::Abs(D.X)>Limit.X||FMath::Abs(D.Y)>Limit.Y||FMath::Abs(D.Z)>Limit.Z)return true;
                if(FMath::Abs(D|X)>P.X+(AX|Q)||FMath::Abs(D|Y)>P.Y+(AY|Q)||FMath::Abs(D|Z)>P.Z+(AZ|Q))return true;
                First=P.SizeSquared();Second=Q.SizeSquared();
                return false;
            }
        };
        struct FFacet
        {
            FVector A,B,C;
            FVector Lo,Hi;
            FFacet(FVector V0,FVector V1,FVector V2):A(V0),B(V1),C(V2),
                Lo(A.ComponentMin(B).ComponentMin(C)),Hi(A.ComponentMax(B).ComponentMax(C)){}
            bool Touches(const FFacet& Other)const
            {
                return Hi.X>=Other.Lo.X&&Lo.X<=Other.Hi.X&&Hi.Y>=Other.Lo.Y&&Lo.Y<=Other.Hi.Y&&
                       Hi.Z>=Other.Lo.Z&&Lo.Z<=Other.Hi.Z;
            }
            bool Cuts(const FFacet& Other,FVector& At)const
            {
                auto Edge=[&](const FVector& V,const FVector& W){
                    double T=1.+1.e-9;
                    if(!Intersect(V,W-V,Other.A,Other.B,Other.C,T))return false;
                    At=V+(W-V)*T;
                    return true;
                };
                return Edge(A,B)||Edge(B,C)||Edge(C,A);
            }
        };

        FORCEINLINE FVector LongEdge(const FFacet& F)
        {
            const FVector U=F.B-F.A,V=F.C-F.A;
            return U.SizeSquared()>V.SizeSquared()?U:V;
        }
        // No normalisation needed. On a separating direction perpendicular
        // to both long edges all points inside the cylinder project within
        // the stated radius. Include both sweep endpoints and curvature.
        static FORCEINLINE bool Across(const FShell& Mesh,uint32 Index,FVector Edge,const FFacet& L,const FFacet* R=nullptr,double Pad=0.)
        {
            if(Mesh.Lookup.IsEmpty()||!Mesh.Lookup[Index])return false;
            const auto& Rod=Mesh.Rods[Mesh.Lookup[Index]-1];
            const FVector O(Mesh.Positions[Rod.Start]);
            const FVector Along=FVector(Mesh.Positions[Rod.Finish])-O;
            const FVector N=Along^Edge;
            const double Square=N.SizeSquared();
            if(!(Square>1.e-10*Along.SizeSquared()*Edge.SizeSquared()))return false;
            const double Radius=double(Rod.Radius)+Pad;
            const double Gap=Square*Radius*Radius;
            const double X=N|(L.A-O),Y=N|(L.B-O),Z=N|(L.C-O);
            if(!(X*X>Gap&&X*Y>0.&&X*Z>0.&&Y*Y>Gap&&Z*Z>Gap))return false;
            if(!R)return true;
            const double U=N|(R->A-O),V=N|(R->B-O),W=N|(R->C-O);
            return X*U>0.&&X*V>0.&&X*W>0.&&U*U>Gap&&V*V>Gap&&W*W>Gap;
        }

        struct FDirection
        {
            FVector Axis,Abs;
            double Lo,Hi;
            void Project(const FFacet& Face,FVector P)
            {
                Axis=P;Abs=FSpace::Abs(P);
                const double A=P|Face.A,B=P|Face.B,C=P|Face.C;
                Lo=FMath::Min(A,FMath::Min(B,C));Hi=FMath::Max(A,FMath::Max(B,C));
            }
            bool Clear(FVector Mid,FVector Size)const
            {
                const double Centre=Mid|Axis,Span=Size|Abs;
                return Centre+Span<Lo||Centre-Span>Hi;
            }
        };
        // Large deck triangles may extend across many thousands of small skin
        // triangles. Split the box pair into individual deck triangle queries
        // as soon as possible. Test all 13 separating axes, not just the AABBs.
        static bool ClipOverlapping(const FShell& A,uint32 Root,const FFacet& Face,FVector& Witness)
        {
            const FNode& Bounds=A.Tree[Root];
            const FVector Rail=LongEdge(Face);
            if(Across(A,Root,Rail,Face))return false;
            FDirection Plane[10];
            Plane[0].Project(Face,(Face.B-Face.A)^(Face.C-Face.A));
            const FVector Size=(FVector(Bounds.Hi)-FVector(Bounds.Lo))*.5;
            if(Plane[0].Axis.SizeSquared()<1.e-24||Plane[0].Clear(FVector(Bounds.Lo)+Size,Size))return false;
            int32 Axis=1;
            for(const FVector Edge:{Face.B-Face.A,Face.C-Face.B,Face.A-Face.C}){
                Plane[Axis++].Project(Face,{0.,Edge.Z,-Edge.Y});
                Plane[Axis++].Project(Face,{-Edge.Z,0.,Edge.X});
                Plane[Axis++].Project(Face,{Edge.Y,-Edge.X,0.});
            }
            uint32 Stack[48];Stack[0]=Root;int32 Pending=1;
            while(Pending){
                const uint32 Index=Stack[--Pending];
                const FNode& Node=A.Tree[Index];
                if(Node.Hi.X<Face.Lo.X||Node.Lo.X>Face.Hi.X||Node.Hi.Y<Face.Lo.Y||
                   Node.Lo.Y>Face.Hi.Y||Node.Hi.Z<Face.Lo.Z||Node.Lo.Z>Face.Hi.Z)continue;
                const FVector Half=(FVector(Node.Hi)-FVector(Node.Lo))*.5;
                const FVector Mid=FVector(Node.Lo)+Half;
                if(Index!=Root&&Across(A,Index,Rail,Face))continue;
                int32 Test=0;
                while(Test<10&&!Plane[Test].Clear(Mid,Half))++Test;
                if(Test<10)continue;
                if(!Node.Count){
                    checkSlow(Pending<=46);
                    Stack[Pending++]=Node.Right;Stack[Pending++]=Index+1;
                    continue;
                }
                for(uint32 I=Node.Right;I<Node.Right+Node.Count;++I){
                    const auto& T=A.Faces[I];
                    // Compare scalar extrema before widening all three vertices.
                    // Converting the selected float to double is exact.
                    const auto& U=A.Positions[T.A];const auto& V=A.Positions[T.B];const auto& W=A.Positions[T.C];
                    const auto Outside=[](float L,float M,float N,double Low,double High){
                        return FMath::Min(L,FMath::Min(M,N))>High||FMath::Max(L,FMath::Max(M,N))<Low;
                    };
                    if(Outside(U.X,V.X,W.X,Face.Lo.X,Face.Hi.X)||Outside(U.Y,V.Y,W.Y,Face.Lo.Y,Face.Hi.Y)||
                       Outside(U.Z,V.Z,W.Z,Face.Lo.Z,Face.Hi.Z))continue;
                    const FFacet F{FVector(U),FVector(V),FVector(W)};
                    const double P=Plane[0].Axis|F.A,Q=Plane[0].Axis|F.B,R=Plane[0].Axis|F.C;
                    if(FMath::Min(P,FMath::Min(Q,R))>Plane[0].Hi||FMath::Max(P,FMath::Max(Q,R))<Plane[0].Lo)continue;
                    const FVector Normal=(F.B-F.A)^(F.C-F.A);
                    if(Normal.SizeSquared()<1.e-24)continue;
                    // Both face planes must be crossed. Use an extra 0.1 micron
                    // per component here for the edge tolerance in Intersect.
                    // Uncertain cases still run all six segment tests.
                    const double LowDot=Normal|(Face.A-F.A);
                    const double HighDot=Normal|(Face.B-F.A);
                    const double End=Normal|(Face.C-F.A);
                    const double Tol=(FMath::Abs(Normal.X)+FMath::Abs(Normal.Y)+FMath::Abs(Normal.Z))*1.e-7+1.e-13;
                    if(FMath::Min(LowDot,FMath::Min(HighDot,End))>Tol||FMath::Max(LowDot,FMath::Max(HighDot,End))< -Tol)continue;
                    if(F.Cuts(Face,Witness)||Face.Cuts(F,Witness))return true;
                }
            }
            return false;
        }
        static FORCEINLINE bool Against(const FShell& A,uint32 Root,const FFacet& Face,FVector& Witness)
        {
            const FNode& Bounds=A.Tree[Root];
            if(Bounds.Hi.X<Face.Lo.X||Bounds.Lo.X>Face.Hi.X||Bounds.Hi.Y<Face.Lo.Y||Bounds.Lo.Y>Face.Hi.Y||
               Bounds.Hi.Z<Face.Lo.Z||Bounds.Lo.Z>Face.Hi.Z)return false;
            return ClipOverlapping(A,Root,Face,Witness);
        }
        static bool Cross(const FShell& A,const FTransform& PoseA,const FShell& B,const FTransform& PoseB,int32 Link,FBlow& Hit)
        {
            TIDE_METER(EndTest);
            const FSpace Relative(PoseB,PoseA),Reverse(PoseA,PoseB);
            struct FPair{uint32 First,Second;};
            // ValidBranch caps each depth at 44. Split one tree at a time;
            // a depth-first traversal cannot have more than 89 pending pairs.
            FPair Stack[92];Stack[0]={0,0};
            int32 Pending=1;
            while(Pending){
                const FPair Branch=Stack[--Pending];
                const FNode& First=A.Tree[Branch.First];
                const FNode& Second=B.Tree[Branch.Second];
                double SizeA,SizeB;
                if(Relative.Separated(Second,First,SizeB,SizeA))continue;
                // A leaf can be one long bevel or sparsely triangulated
                // hydraulic cylinder next to a dense fan. Descending the
                // entire finer tree against its box produces thousands of
                // false positives. Clip the actual face against the tree.
                if(First.Count&&!Second.Count&&SizeA>SizeB*.74){
                    bool Possible=false;
                    for(uint32 I=First.Right;I<First.Right+First.Count;++I){
                        const auto& T=A.Faces[I];
                        const FFacet Face(Reverse.Place(FVector(A.Positions[T.A])),Reverse.Place(FVector(A.Positions[T.B])),
                            Reverse.Place(FVector(A.Positions[T.C])));
                        FVector Witness;
                        if(Against(B,Branch.Second,Face,Witness)){Possible=true;break;}
                    }
                    // Preserve the canonical pair order and painted surface
                    // normal when selecting the first actual witness.
                    if(!Possible)continue;
                }
                if(!Second.Count){
                    checkSlow(Pending<=90);
                    if(!First.Count&&SizeA>=SizeB){
                        Stack[Pending++]={First.Right,Branch.Second};
                        Stack[Pending++]={Branch.First+1,Branch.Second};
                    }else{
                        Stack[Pending++]={Branch.First,Second.Right};
                        Stack[Pending++]={Branch.First,Branch.Second+1};
                    }
                    continue;
                }
                for(uint32 J=Second.Right;J<Second.Right+Second.Count;++J){
                    const auto& TB=B.Faces[J];
                    const FFacet Face(Relative.Place(FVector(B.Positions[TB.A])),Relative.Place(FVector(B.Positions[TB.B])),
                                      Relative.Place(FVector(B.Positions[TB.C])));
                    FVector Witness;
                    if(!Against(A,Branch.First,Face,Witness))continue;
                    Hit.Surface=Link;
                    Hit.At=PoseA.TransformPosition(Witness);
                    Hit.Local=Witness;
                    const FVector N=((Face.B-Face.A)^(Face.C-Face.A)).GetSafeNormal(1.e-24);
                    Hit.Normal=PoseA.TransformVectorNoScale(N);
                    Hit.When=1.;
                    return true;
                }
            }
            return false;
        }
    }
    namespace Grounding
    {
        // In a world box the least depth occurs nearest the wall or one
        // of the gate aprons. Combining that value with the lowest z also
        // bounds tilted triangles spanning two different chart depths.
        static double LowWater(FVector Lo,FVector Hi)
        {
            const double Outer=FMath::Max(Hi.Y,-Lo.Y);
            const double X=FMath::Clamp(-253.,Lo.X,Hi.X);
            const double Bank=OceanState::WaterDepth({X,Outer,0.});
            if(Outer<=196.2||Bank<=10.3)return Bank;
            const double Inner=FMath::Max(0.,FMath::Max(Lo.Y,-Hi.Y));
            return FMath::Min(Bank,OceanState::WaterDepth({X,FMath::Max(170.,Inner),0.}));
        }
        static void Triangle(FVector A,FVector B,FVector C,double& Best,int32 Depth=0)
        {
            const FVector Lo=A.ComponentMin(B).ComponentMin(C);
            const FVector Hi=A.ComponentMax(B).ComponentMax(C);
            const double Box=Lo.Z+LowWater(Lo,Hi);
            if(Box>=Best)return;
            const double Closest=FMath::Min(A.Z+OceanState::WaterDepth(A),
                FMath::Min(B.Z+OceanState::WaterDepth(B),C.Z+OceanState::WaterDepth(C)));
            // The chart's upper curvature is at most 6*105.7/78^2 in any
            // direction, also on the convex gate corners. A triangle's
            // weighted variance is at most its longest XY edge squared / 3.
            // This supplies a second, much tighter bound for sloped faces.
            const double AB=(A-B).SizeSquared2D(),AC=(A-C).SizeSquared2D(),BC=(B-C).SizeSquared2D();
            const double Span=FMath::Max(AB,FMath::Max(AC,BC));
            const double Limit=FMath::Max(Box,Closest-.0175*Span);
            if(Limit>=Best)return;
            if(Closest-Limit<.035||Depth>=8){Best=Limit;return;}
            Best=FMath::Min(Best,Closest);
            if(AC>AB&&AC>=BC){const FVector Temp=B;B=C;C=Temp;}
            else if(BC>AB){const FVector Temp=A;A=C;C=Temp;}
            const FVector M=(A+B)*.5;
            Triangle(A,M,C,Best,Depth+1);
            Triangle(M,B,C,Best,Depth+1);
        }
    }
    double KeelRoom(const FSwimmer& Creature,double Band)
    {
        if(!Creature.Bind)return Band;
        const auto& Mesh=*Hulls(Creature.Variant);
        const FTransform World(FQuat::Identity,FVector::ZeroVector);
        for(int32 I=0;I<Creature.Num;++I){
            const auto& M=Mesh.Link[I];
            const Pairs::FSpace T(Creature.Link[I],World);
            uint32 Stack[48]={0},Top=1;
            while(Top){
                const uint32 Index=Stack[--Top];
                const auto& Box=M.Tree[Index];
                const FVector Lo(Box.Lo),Hi(Box.Hi);
                const FVector Centre=T.Place((Lo+Hi)*.5);
                const FVector Half=(Hi-Lo)*.5;
                const FVector Extent=T.AX*Half.X+T.AY*Half.Y+T.AZ*Half.Z;
                if(Centre.Z-Extent.Z+10.3>=Band)continue;
                const double Water=Grounding::LowWater(Centre-Extent,Centre+Extent);
                if(Centre.Z-Extent.Z+Water>=Band)continue;
                if(!Index&&Water>=116.){
                    FVector Point;
                    if(Below(Creature,I,Band-Water,Point))Band=Point.Z+Water;
                    break;
                }
                if(!Box.Count){
                    checkSlow(Top<=46);
                    Stack[Top++]=Box.Right;Stack[Top++]=Index+1;
                    continue;
                }
                for(uint32 J=Box.Right;J<Box.Right+Box.Count;++J){
                    const auto& Face=M.Faces[J];
                    Grounding::Triangle(T.Place(FVector(M.Positions[Face.A])),T.Place(FVector(M.Positions[Face.B])),
                        T.Place(FVector(M.Positions[Face.C])),Band);
                }
            }
        }
        return Band;
    }

    bool FerryImpact(int32 Region,const FTransform& Hull,const FSwimmer& Creature,FBlow& Result)
    {
        if(!Creature.Bind||!PrepareHarbour(Region))return false;
        const FShell& Ferry=Harbour(Region).Ferry;
        const FExterior& Mesh=*Hulls(Creature.Variant);
        for(int32 I=0;I<Creature.Num;++I)
            if(Pairs::Cross(Mesh.Link[I],Creature.Link[I],Ferry,Hull,I,Result))return true;
        return false;
    }
    bool JointContact(const FSwimmer& Creature,int32 First,int32 Second,FBlow& Result)
    {
        if(!Creature.Bind||First<0||First>=Creature.Num||Second<0||Second>=Creature.Num||First==Second)return false;
        const FExterior& Mesh=*Hulls(Creature.Variant);
        return Pairs::Cross(Mesh.Link[First],Creature.Link[First],Mesh.Link[Second],Creature.Link[Second],First,Result);
    }
    bool SweepHarbour(int32 Region,const FVector& A,const FVector& B,double Radius,FBlow& Result)
    {
        if(Radius<0.||Result.When<=0.||!PrepareHarbour(Region))return false;
        const double Edge=FMath::Max(FMath::Abs(A.Y),FMath::Abs(B.Y))+Radius;
        if(Edge<ShoreEdge)return false;
        const FHarbourMesh& D=Harbour(Region);
        const double Limit=Result.When;
        const FTransform World(FQuat::Identity,FVector::ZeroVector);
        SweepRigid(D.Gate,World,World,ContactSurface::Gate,A,B,Radius,Result);
        if(Region!=0){
            SweepRigid(D.Shore,World,World,ContactSurface::Shore,A,B,Radius,Result);
        }else if(Edge>=215.){
            // The shipyard duplicates a 184 m model at five stations on each
            // shore and faces it outwards on the opposite bank. Keep rail gaps.
            const double MinX=FMath::Min(A.X,B.X)-Radius,MaxX=FMath::Max(A.X,B.X)+Radius;
            for(int32 Side:{-1,1}){
                if(FMath::Max(A.Y*Side,B.Y*Side)+Radius<215.)continue;
                const FQuat Facing=Side<0?FRotator(0,180,0).Quaternion():FQuat::Identity;
                for(int32 I=-2;I<=2;++I){
                    const double X=184.*I;
                    if(MinX>X+92.||MaxX<X-92.)continue;
                    const FTransform Dock(Facing,FVector(X,218.*Side,0));
                    SweepRigid(D.Shore,Dock,Dock,ContactSurface::Shore,A,B,Radius,Result);
                }
            }
        }
        return Result.When<Limit;
    }

    bool SweepFerry(int32 Region,const FTransform& Hull,const FVector& A,const FVector& B,double Radius,FBlow& Result)
    {
        if(Radius<0.||Result.When<=0.||!PrepareHarbour(Region))return false;
        const double Limit=Result.When;
        const FHarbourMesh& D=Harbour(Region);
        SweepRigid(D.Ferry,Hull,Hull,ContactSurface::Ferry,A,B,Radius,Result);
        return Result.When<Limit;
    }
}
#include "HullContact.inl"
#include "ContactVision.inl"
#include "CameraClearance.inl"
#undef TIDE_METER
