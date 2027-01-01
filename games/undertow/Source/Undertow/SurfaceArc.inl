// Continuous narrow phase for rigid skin sections. Put each moving
// triangle into its neighbour's local frame. Bounds enclose the whole
// rotation arc and translation, including the time between samples.
// Compiled in Carapace::Transit for the game and the independent rig.
namespace Passage
{
    using Pairs::FFacet;
    using Pairs::FSpace;
    using Pressure::FBounds;
    struct FStroke
    {
        const FShell* Skin;
        FTransform Start,End;
        FBounds Bound;
        double Angle,Radius;
        int32 Id;
        static void CentreSize(const FNode& Box,FVector& C,FVector& Extent)
        {
            const FVector Lo(Box.Lo);
            Extent=(FVector(Box.Hi)-Lo)*.5;
            C=Lo+Extent;
        }
        static FBounds Envelope(const FNode& Box,const FTransform& Pose)
        {
            FVector Centre,Size;
            CentreSize(Box,Centre,Size);
            const FVector P=Pose.TransformPosition(Centre);
            const FVector R=FSpace::Abs(Pose.TransformVectorNoScale({Size.X,0.,0.}))+
                            FSpace::Abs(Pose.TransformVectorNoScale({0.,Size.Y,0.}))+
                            FSpace::Abs(Pose.TransformVectorNoScale({0.,0.,Size.Z}));
            return {P-R,P+R};
        }
        void Init(const FShell* Mesh,int32 K,const FTransform& A,const FTransform& B)
        {
            Skin=Mesh;Id=K;Start=A;End=B;
            const auto& Root=Skin->Tree[0];
            Angle=A.GetRotation().AngularDistance(B.GetRotation());
            Radius=FSpace::Abs(FVector(Root.Lo)).ComponentMax(FSpace::Abs(FVector(Root.Hi))).Size();
            const double Gap=.135*Radius*Angle*Angle+1.e-8;
            const auto L=Envelope(Root,A),R=Envelope(Root,B);
            const FVector Rim(Gap,Gap,Gap);
            Bound={L.Low.ComponentMin(R.Low)-Rim,L.High.ComponentMax(R.High)+Rim};
        }
        FTransform Pose(double U) const
        {
            const FQuat Q=FQuat::Slerp(Start.GetRotation(),End.GetRotation(),U).GetNormalized();
            return FTransform(Q,FMath::Lerp(Start.GetLocation(),End.GetLocation(),U));
        }
        FBounds EnvelopeShift(FVector D) const
        {
            return {Bound.Low.ComponentMin(Bound.Low+D),Bound.High.ComponentMax(Bound.High+D)};
        }
    };
    struct FWindow
    {
        double Low=0.,High=1.;
        // Separation in one direction is the minimum of linear functions
        // plus a curvature bound. A surviving interval must satisfy both
        // projected inequalities. Never prune using only the entry time.
        bool Restrict(double A,double B)
        {
            if(A>0.){
                if(B>0.)return false;
                Low=FMath::Max(Low,A/(A-B));
            }else if(B>0.)High=FMath::Min(High,A/(A-B));
            return High>=Low;
        }
        bool Project(FVector Axis,const FFacet& Target,const FFacet& In,const FFacet& Out,double Pad)
        {
            const auto MinDot=[Axis](const FFacet& T){return FMath::Min(Axis|T.A,FMath::Min(Axis|T.B,Axis|T.C));};
            const auto MaxDot=[Axis](const FFacet& T){return FMath::Max(Axis|T.A,FMath::Max(Axis|T.B,Axis|T.C));};
            // The L1 norm is a cheap upper bound for the support of a ball.
            const double Tolerance=Pad*(FMath::Abs(Axis.X)+FMath::Abs(Axis.Y)+FMath::Abs(Axis.Z));
            const double Lower=MinDot(Target)-Tolerance,Upper=MaxDot(Target)+Tolerance;
            return Restrict(MinDot(In)-Upper,MinDot(Out)-Upper)&&Restrict(Lower-MaxDot(In),Lower-MaxDot(Out));
        }
        bool Exposed(const FFacet& Target,const FFacet& In,const FFacet& Out,double Pad)
        {
            const FVector P=Target.B-Target.A,Q=Target.C-Target.A;
            const FVector X=In.B-In.A,Y=In.C-In.A;
            const FVector N=P^Q,M=X^Y;
            if(!Project(N,Target,In,Out,Pad)||!Project(M,Target,In,Out,Pad))return false;
            for(const auto U:{P,Q,P-Q}){
                for(const auto V:{X,Y,X-Y})if(!Project(U^V,Target,In,Out,Pad))return false;
            }
            // Edge normals also separate coplanar triangles.
            for(const auto U:{P,Q,P-Q})if(!Project(U^N,Target,In,Out,Pad))return false;
            for(const auto V:{X,Y,X-Y})if(!Project(V^M,Target,In,Out,Pad))return false;
            return true;
        }
    };
    static FORCEINLINE FFacet Face(const FShell& Surface,const FTriangle& T)
    {
        return {FVector(Surface.Positions[T.A]),FVector(Surface.Positions[T.B]),FVector(Surface.Positions[T.C])};
    }
    static FORCEINLINE FFacet Shifted(const FSpace& Frame,const FFacet& F)
    {
        return {Frame.Place(F.A),Frame.Place(F.B),Frame.Place(F.C)};
    }
    struct FInterval
    {
        const FStroke& Fixed;
        const FStroke& Mobile;
        const FTransform FixedEnd,MobileEnd;
        FSpace In,Out;
        double Pad,Curvature,StartTime=0.,EndTime=1.;
        FInterval(const FStroke& A,const FStroke& B,FVector Delta):
            Fixed(A),Mobile(B),FixedEnd(OffsetPose(A.End,Delta)),MobileEnd(B.End),
            In(B.Start,A.Start),Out(MobileEnd,FixedEnd)
        {
            // If x(t) = inv(Ra) (Tb-Ta + Rb p), a bound on |x''| is
            // a²|Tb-Ta| + 2a|Vb-Va| + (a+b)²|p|. Linear interpolation is
            // within this bound times dt²/8. Include headroom for UE's
            // normalized linear blend on small quaternion arcs.
            const FVector D0=B.Start.GetLocation()-A.Start.GetLocation();
            const FVector D1=B.End.GetLocation()-FixedEnd.GetLocation();
            // At an intersection the moving point must be within the
            // radius of A. Its displacement from there over the rest of the
            // step is bounded by relative translation and the arc length on
            // B. For a turning winch this is much tighter than orbiting the
            // entire envelope of a ferry around the drum.
            const double Speed=(D1-D0).Size()+B.Angle*B.Radius;
            const double Reach=FMath::Min(FMath::Max(D0.Size(),D1.Size())+B.Radius,A.Radius+Speed);
            Pad=Curvature=.135*(A.Angle*A.Angle*Reach+2.*A.Angle*Speed+B.Angle*B.Angle*B.Radius);
        }
        FTransform Anchor(double U) const
        {
            return OffsetPose(Fixed.Pose(U),(FixedEnd.GetLocation()-Fixed.End.GetLocation())*U);
        }
        FSpace At(double U) const{return FSpace(Mobile.Pose(U),Anchor(U));}
        void Portion(double U,double V,const FTransform& Here,const FTransform& There)
        {
            StartTime=U;EndTime=V;
            if(U>0.)In=Out;
            const FVector Offset=FixedEnd.GetLocation()-Fixed.End.GetLocation();
            Out=FSpace(There,OffsetPose(Here,Offset*V));
            Pad=Curvature*(V-U)*(V-U);
        }
        // A box in B moves entirely inside the inflated hull of its two
        // oriented endpoint boxes in A. This is also tested in reverse.
        FORCEINLINE bool Separate(FVector C,FVector H,FVector Other,FVector Half)const
        {
            const FVector E0=In.Place(Other)-C,E1=Out.Place(Other)-C;
            const FVector Span=H+FVector(Pad+1.e-8,Pad+1.e-8,Pad+1.e-8);
            const FVector R0=Span+In.AX*Half.X+In.AY*Half.Y+In.AZ*Half.Z;
            const FVector R1=Span+Out.AX*Half.X+Out.AY*Half.Y+Out.AZ*Half.Z;
            return (E0.X>R0.X&&E1.X>R1.X)||(E0.X< -R0.X&&E1.X< -R1.X)||
                   (E0.Y>R0.Y&&E1.Y>R1.Y)||(E0.Y< -R0.Y&&E1.Y< -R1.Y)||
                   (E0.Z>R0.Z&&E1.Z>R1.Z)||(E0.Z< -R0.Z&&E1.Z< -R1.Z);
        }
        // A grazing feature can stay inside the projection pad over the
        // entire step without ever cutting an edge. Keep the exact solver
        // unless every one of its six edge tests provably misses throughout.
        static double SmallRate(const FStroke& Arc)
        {
            const auto A=Arc.Start.GetRotation(),B=Arc.End.GetRotation();
            const double U=A.X*A.X+A.Y*A.Y+A.Z*A.Z+A.W*A.W;
            const double V=B.X*B.X+B.Y*B.Y+B.Z*B.Z+B.W*B.W;
            if(FMath::Abs(U-1.)>1.e-14||FMath::Abs(V-1.)>1.e-14)return 1.;
            // A tiny turn can round to zero in acos(dot). Below .0011 rad
            // 2.01 times the short quaternion chord bounds the angular rate
            // for both slerp and normalised linear interpolation.
            const double Sign=A.X*B.X+A.Y*B.Y+A.Z*B.Z+A.W*B.W<0.?-1.:1.;
            const double X=A.X-Sign*B.X,Y=A.Y-Sign*B.Y,Z=A.Z-Sign*B.Z,W=A.W-Sign*B.W;
            return 2.01*FMath::Sqrt(X*X+Y*Y+Z*Z+W*W);
        }
        static bool CanCut(const FFacet& Face,const FFacet& Other,double Radius,double Differential)
        {
            const FVector X=Other.B-Other.A,Y=Other.C-Other.A;
            const double Width=FMath::Max(X.SizeSquared(),Y.SizeSquared());
            const FVector Axis=X^Y;
            const double Axial=Radius*Axis.Size();
            const double Tilt=Differential*(X.Size()+Y.Size()+Differential);
            const auto Possible=[&](FVector Start,FVector End){
                const FVector D=End-Start,T=Start-Other.A,P=D^Y,Q=T^X;
                // One triangle moves. In each scalar triple product the
                // three factors change by at most 2r, 2r and r in some order.
                // Expand their determinant one argument at a time. Include
                // subtraction, division and the original barycentric slack.
                const double MaxLen=FMath::Sqrt(FMath::Max(Width,FMath::Max(D.SizeSquared(),T.SizeSquared())))+2.*Radius;
                // R lies in [0,1] only when the two endpoints straddle
                // the target plane. A common translation does not rotate
                // its edges. Bound their angular and arithmetic error
                // separately, without dividing by a near-zero determinant.
                const double Roundoff=1.e-13*MaxLen*MaxLen*MaxLen;
                const double Gap=Axial+Tilt*(FMath::Max(T.Size(),(End-Other.A).Size())+Radius)+Roundoff;
                const double From=Axis|T,To=Axis|(End-Other.A);
                if((From>Gap&&To>Gap)||(From< -Gap&&To< -Gap))return false;
                const double Error=5.*Radius*MaxLen*MaxLen+Roundoff;
                const double Det=X|P,Size=FMath::Abs(Det),Sign=Det<0.?-1.:1.;
                if(Size<=Error)return true;
                const double R=(Q|Y)*Sign;
                if(R< -Error||R>Size+2.*Error)return false;
                const double U=(T|P)*Sign,V=(Q|D)*Sign;
                const double Margin=3.*Error+8.1e-11*(Size+Error);
                return U>=-Margin&&U<=Size+Margin&&V>=-Margin&&U+V<=Size+Margin;
            };
            return Possible(Face.A,Face.B)||Possible(Face.B,Face.C)||Possible(Face.C,Face.A);
        }
        bool Meet(const FFacet& A,const FFacet& B,const FFacet& L,const FFacet& R,
                  double Lo,double Hi,FBlow& Hit,int32 Depth=0)const
        {
            FWindow Time;
            const double Span=Hi-Lo;
            if(!Time.Exposed(A,L,R,Curvature*Span*Span+1.e-9))return false;
            const double Low=Lo+Span*Time.Low,High=Lo+Span*Time.High;
            const double T=.5*(Low+High);
            const FFacet M=Shifted(At(T),B);
            FVector W;
            if(A.Touches(M)&&(A.Cuts(M,W)||M.Cuts(A,W))){
                const auto Pose=Anchor(T);
                Hit.When=T;
                Hit.At=Pose.TransformPosition(W);
                Hit.Local=W;
                Hit.Normal=Pose.TransformVectorNoScale(((M.B-M.A)^(M.C-M.A)).GetSafeNormal(1.e-24));
                return true;
            }
            if(Depth>=18||High-Low<1.e-7)return false;
            if(Depth>=3&&Fixed.Angle<.001&&Mobile.Angle<.001){
                const double Alpha=SmallRate(Fixed),Beta=SmallRate(Mobile);
                if(Alpha<.0011&&Beta<.0011){
                    // x(t) = inv(Ra) * (D(t) + Rb*p). Bound displacement
                    // about the midpoint on the surviving time interval.
                    const auto D0=Mobile.Start.GetLocation()-Fixed.Start.GetLocation();
                    const auto D1=MobileEnd.GetLocation()-FixedEnd.GetLocation();
                    const double Travel=(D1-D0).Size()+Alpha*FMath::Max(D0.Size(),D1.Size());
                    const double Scale=FMath::Max(FMath::Max(Fixed.Start.GetLocation().Size(),FixedEnd.GetLocation().Size()),
                                                  FMath::Max(Mobile.Start.GetLocation().Size(),MobileEnd.GetLocation().Size()));
                    const double Wave=Alpha+Beta,HalfSpan=.5*(High-Low);
                    const double Radius=(Travel+Wave*Mobile.Radius)*HalfSpan+
                                       2.e-13*(1.+Scale+Fixed.Radius+Mobile.Radius);
                    // Local edges rotate, but translation cancels.
                    const double Length=FMath::Max((M.B-M.A).Size(),(M.C-M.A).Size());
                    const double Differential=Wave*Length*HalfSpan+2.e-13*(1.+Mobile.Radius+M.A.Size());
                    if(!CanCut(A,M,Radius,Differential)&&!CanCut(M,A,Radius,0.))return false;
                }
            }
            // Subdivide only the time interval still capable of crossing.
            // The midpoint is re-evaluated on the actual rigid rotation.
            const auto Left=Time.Low>0.?Shifted(At(Low),B):L;
            if(Meet(A,B,Left,M,Low,T,Hit,Depth+1))return true;
            const auto Right=Time.High<1.?Shifted(At(High),B):R;
            return Meet(A,B,M,Right,T,High,Hit,Depth+1);
        }
    };
    struct FSlab
    {
        FVector Axis,Extent;
        double Low,High;
        FORCEINLINE void Project(FVector D,const FFacet& L,const FFacet& R,double Pad)
        {
            Axis=D;Extent=FSpace::Abs(Axis);
            const double Tol=(Extent.X+Extent.Y+Extent.Z)*Pad;
            const double A=L.A|D,B=L.B|D,C=L.C|D,U=R.A|D,V=R.B|D,W=R.C|D;
            Low=FMath::Min(FMath::Min(A,B),FMath::Min(FMath::Min(C,U),FMath::Min(V,W)))-Tol;
            High=FMath::Max(FMath::Max(A,B),FMath::Max(FMath::Max(C,U),FMath::Max(V,W)))+Tol;
        }
        FORCEINLINE bool Away(FVector C,FVector H)const
        {
            const double V=Axis|C,S=Extent|H;
            return V+S<Low||V-S>High;
        }
    };
    static FORCEINLINE bool OutsideSweep(const FNode& N,const FVector& Lo,const FVector& Hi)
    {
        return N.Hi.X<Lo.X||N.Lo.X>Hi.X||N.Hi.Y<Lo.Y||N.Lo.Y>Hi.Y||N.Hi.Z<Lo.Z||N.Lo.Z>Hi.Z;
    }
    // Enter the full clipping routine only after the cheap bounds test.
    // Keep the plane and triangle order identical on every surviving path.
    static bool ClipSurface(const FInterval& Motion,uint32 Root,const FFacet& B,FBlow& Hit,
                            const FFacet& L,const FFacet& R,const FVector& Lo,const FVector& Hi,double Pad)
    {
        const auto& Mesh=*Motion.Fixed.Skin;
        const auto& Box=Mesh.Tree[Root];

        const FVector Rail=Pairs::LongEdge(L);
        if(Pairs::Across(Mesh,Root,Rail,L,&R,Pad))return false;
        FSlab Planes[10];
        const FVector Normal=(L.B-L.A)^(L.C-L.A);
        if(Normal.SizeSquared()<1.e-24)return false;
        Planes[0].Project(Normal,L,R,Pad);
        FVector C,H;
        FStroke::CentreSize(Box,C,H);
        if(Planes[0].Away(C,H))return false;
        int32 Used=1;
        for(const auto Edge:{L.B-L.A,L.C-L.A,L.C-L.B}){
            Planes[Used++].Project({0.,Edge.Z,-Edge.Y},L,R,Pad);
            Planes[Used++].Project({-Edge.Z,0.,Edge.X},L,R,Pad);
            Planes[Used++].Project({Edge.Y,-Edge.X,0.},L,R,Pad);
        }
        uint32 Stack[48];Stack[0]=Root;
        int32 Pending=1;
        while(Pending){
            const uint32 Index=Stack[--Pending];
            const auto& Node=Mesh.Tree[Index];
            if(OutsideSweep(Node,Lo,Hi)||(Index!=Root&&Pairs::Across(Mesh,Index,Rail,L,&R,Pad)))continue;
            FStroke::CentreSize(Node,C,H);
            int32 K=0;
            while(K<Used&&!Planes[K].Away(C,H))++K;
            if(K<Used)continue;
            if(!Node.Count){
                checkSlow(Pending<=46);
                Stack[Pending++]=Node.Right;
                Stack[Pending++]=Index+1;
                continue;
            }
            for(uint32 N=Node.Right;N<Node.Right+Node.Count;++N){
                const auto A=Face(Mesh,Mesh.Faces[N]);
                if(A.Hi.X<Lo.X||A.Lo.X>Hi.X||A.Hi.Y<Lo.Y||A.Lo.Y>Hi.Y||A.Hi.Z<Lo.Z||A.Lo.Z>Hi.Z)continue;
                const double X=A.A|Normal,Y=A.B|Normal,Z=A.C|Normal;
                if(FMath::Min(X,FMath::Min(Y,Z))>Planes[0].High||FMath::Max(X,FMath::Max(Y,Z))<Planes[0].Low)continue;
                if(((A.B-A.A)^(A.C-A.A)).SizeSquared()<1.e-24)continue;
                if(Motion.Meet(A,B,L,R,Motion.StartTime,Motion.EndTime,Hit))return true;
            }
        }
        return false;
    }
    static FORCEINLINE bool AgainstTree(const FInterval& Motion,uint32 Root,const FFacet& B,FBlow& Hit)
    {
        const auto& Mesh=*Motion.Fixed.Skin;
        const auto L=Shifted(Motion.In,B),R=Shifted(Motion.Out,B);
        const double Pad=Motion.Pad+1.e-8;
        const FVector Extra(Pad,Pad,Pad);
        const FVector Lo=L.Lo.ComponentMin(R.Lo)-Extra,Hi=L.Hi.ComponentMax(R.Hi)+Extra;
        const auto& Box=Mesh.Tree[Root];
        if(OutsideSweep(Box,Lo,Hi))return false;
        return ClipSurface(Motion,Root,B,Hit,L,R,Lo,Hi,Pad);
    }
    // Only reject a retry after a fresh time-of-impact query against
    // an actual obstructing triangle. If the witness has moved clear,
    // the full two-tree traversal is still required before acceptance.
    struct FStop
    {
        const FStroke* Fixed;
        const FStroke* Moving;
        uint32 Index;
        bool Reverse;
        double Time;
        bool Reject(FVector Extra) const
        {
            FInterval Travel(*Fixed,*Moving,Reverse?-Extra:Extra);
            if(Travel.Pad>.014){
                // A short neighbourhood bounds rotor queries. Restricting
                // an early-out to this window cannot grant clearance.
                const double Half=.5*FMath::Sqrt(.014/Travel.Pad);
                const double L=FMath::Max(0.,Time-Half),R=FMath::Min(1.,Time+Half);
                Travel.In=Travel.At(L);
                Travel.Out=Travel.At(R);
                Travel.StartTime=L;Travel.EndTime=R;
                Travel.Pad=Travel.Curvature*(R-L)*(R-L);
            }
            FBlow Witness;
            return AgainstTree(Travel,0,Face(*Moving->Skin,Moving->Skin->Faces[Index]),Witness);
        }
    };
    struct FStops
    {
        FStop Stop[8];
        uint32 NodeL=0,NodeR=0;
        int32 Count=0;
        void Note(const FInterval& Arc,uint32 Index,bool Reverse,double Time,uint32 L,uint32 R)
        {
            NodeL=L;NodeR=R;
            Stop[(Count++)&7]={&Arc.Fixed,&Arc.Mobile,Index,Reverse,Time};
        }
        bool Reject(FVector Extra) const
        {
            for(int32 J=1;J<=FMath::Min(Count,8);++J)
                if(Stop[(Count-J)&7].Reject(Extra))return true;
            return false;
        }
    };
    static bool Traverse(const FInterval& Forward,const FInterval& Reverse,FVector Step,FBlow& Hit,FStops* Stops)
    {
        const auto& A=Forward.Fixed;
        const auto& B=Forward.Mobile;
        struct FBranch{uint32 L,R;};
        FBranch Stack[92];Stack[0]={0,0};
        int32 Pending=1;
        while(Pending){
            const auto Id=Stack[--Pending];
            const auto& L=A.Skin->Tree[Id.L];
            const auto& R=B.Skin->Tree[Id.R];
            FVector P,H,Q,K;
            FStroke::CentreSize(L,P,H);
            FStroke::CentreSize(R,Q,K);
            if(Forward.Separate(P,H,Q,K)||Reverse.Separate(Q,K,P,H))continue;
            const bool LeftLarge=H.SizeSquared()>K.SizeSquared();
            if(L.Count&&LeftLarge){
                for(uint32 J=L.Right;J<L.Right+L.Count;++J){
                    if(AgainstTree(Reverse,Id.R,Face(*A.Skin,A.Skin->Faces[J]),Hit)){
                        if(Stops)Stops->Note(Reverse,J,true,Hit.When,Id.L,Id.R);
                        Hit.At+=Step*Hit.When;
                        Hit.Local=Forward.Anchor(Hit.When).InverseTransformPosition(Hit.At);
                        Hit.Normal=-Hit.Normal;
                        Hit.Surface=A.Id;
                        return true;
                    }
                }
            }else if(R.Count){
                for(uint32 J=R.Right;J<R.Right+R.Count;++J){
                    if(AgainstTree(Forward,Id.L,Face(*B.Skin,B.Skin->Faces[J]),Hit)){
                        if(Stops)Stops->Note(Forward,J,false,Hit.When,Id.L,Id.R);
                        Hit.Surface=A.Id;
                        return true;
                    }
                }
            }else{
                checkSlow(Pending<=90);
                if(!L.Count&&LeftLarge){
                    Stack[Pending++]={L.Right,Id.R};Stack[Pending++]={Id.L+1,Id.R};
                }else{
                    Stack[Pending++]={Id.L,R.Right};Stack[Pending++]={Id.L,Id.R+1};
                }
            }
        }
        return false;
    }
    static bool Visit(const FStroke& A,const FStroke& B,FVector Step,FBlow& Hit,FStops* Stops=nullptr)
    {
            TIDE_METER(GroundTruth);
        FInterval Forward(A,B,Step),Reverse(B,A,-Step);
        const double Spread=FMath::Max(Forward.Pad,Reverse.Pad);
        if(Spread<=.014)return Traverse(Forward,Reverse,Step,Hit,Stops);
        // The winch and power rotors can turn through a large angle in
        // one step. Shorter chords tighten their bounds quadratically.
        // Each span is still searched over the whole time interval.
        const int32 Div=FMath::Min(192,FMath::CeilToInt(FMath::Sqrt(Spread/.014)));
        for(int32 Part=0;Part<Div;++Part){
            const double U=double(Part)/Div,V=double(Part+1)/Div;
            // Each unshifted endpoint is common to both coordinate systems.
            const auto L=A.Pose(V),R=B.Pose(V);
            Forward.Portion(U,V,L,R);
            Reverse.Portion(U,V,R,L);
            if(Traverse(Forward,Reverse,Step,Hit,Stops))return true;
        }
        return false;
    }
    // During reel negotiation the same bolt arc may recur on many
    // different attempts. Only the pure, zero-shift test is reusable.
    // Store no FStroke pointers. The mesh storage is immutable for this
    // solve, and the scope disappears before the next physics tick.
    struct FTrialPaths
    {
        struct FKey
        {
            double Data[44];
            template<typename T>
            static FVector Scale(const T& Pose)
            {
                if constexpr(requires {Pose.GetScale3D();})return Pose.GetScale3D();
                else return FVector(1.);
            }
            void Set(const FStroke& A,const FStroke& B)
            {
                const auto Write=[](double* Out,const FTransform& Pose){
                    const FVector V=Pose.GetLocation(),S=Scale(Pose);
                    const FQuat Q=Pose.GetRotation();
                    Out[0]=V.X;Out[1]=V.Y;Out[2]=V.Z;
                    Out[3]=Q.X;Out[4]=Q.Y;Out[5]=Q.Z;Out[6]=Q.W;
                    Out[7]=S.X;Out[8]=S.Y;Out[9]=S.Z;
                };
                Write(Data,A.Start);Write(Data+10,A.End);Write(Data+20,B.Start);Write(Data+30,B.End);
                Data[40]=A.Radius;Data[41]=B.Radius;Data[42]=A.Angle;Data[43]=B.Angle;
            }
            uint32 Index(int32 First,int32 Second)const
            {
                // This is only the index. Reuse requires exact equality
                // of all scalar inputs and both surface identities.
                uint64 H=uint32(First*151+Second);
                for(int32 I:{0,1,2,3,4,5,10,11,12,13,14,15,20,21,22,23,24,25,30,31,32,33,34,35}){
                    uint64 U;
                    std::memcpy(&U,Data+I,sizeof(U));
                    H=(H^U)*0x9e3779b97f4a7c15ULL;
                }
                H^=H>>29;H*=0xff51afd7ed558ccdULL;H^=H>>33;
                return uint32(H)&1023;
            }
        };
        struct FSlot
        {
            const FShell* Left;
            const FShell* Right;
            int32 First,Second;
            FKey Key;
            bool Found;
            double When;
            double At[3],Normal[3],Local[3];
            static void Put(double* D,const FVector& P){D[0]=P.X;D[1]=P.Y;D[2]=P.Z;}
            static FVector Get(const double* D){return FVector(D[0],D[1],D[2]);}
        };
        struct FPage{uint64 Used[16]{};FSlot Slots[1024];FPage(){}};
        TUniquePtr<FPage> Page;
        int32 Requests=0;
        FTrialPaths* Previous;
        // Only binary-search proposals need a yes/no answer. A past hit
        // selects a branch to re-test, never a radius or an assumed hit.
        struct FWitness
        {
            const FShell* Left=nullptr;
            const FShell* Right=nullptr;
            uint32 NodeL=0,NodeR=0,Triangle=0;
            double Time=0.;
            bool ReverseHit=false;

            bool Reject(const FStroke& A,const FStroke& B)const
            {
                if(Left!=A.Skin||Right!=B.Skin)return false;
                FInterval Forward(A,B,FVector::ZeroVector),Reverse(B,A,-FVector::ZeroVector);
                const double Spread=FMath::Max(Forward.Pad,Reverse.Pad);
                if(Spread>.014){
                    // Recreate the same interval, including the left edge
                    // inherited from the preceding Portion() call.
                    const int32 Div=FMath::Min(192,FMath::CeilToInt(FMath::Sqrt(Spread/.014)));
                    const int32 N=FMath::Clamp(int32(Time*Div),0,Div-1);
                    const auto Slice=[&](int32 I){
                        const double U=double(I)/Div,V=double(I+1)/Div;
                        const auto L=A.Pose(V),R=B.Pose(V);
                        Forward.Portion(U,V,L,R);Reverse.Portion(U,V,R,L);
                    };
                    if(N>0)Slice(N-1);
                    Slice(N);
                }
                // Reproduce Traverse's exact ancestor tests and split order.
                // BVH nodes are stored pre-order. The larger child index is
                // the first node of the right subtree. The surfaces are
                // immutable for this resolve.
                uint32 I=0,J=0;
                for(;;){
                    const auto& L=Left->Tree[I];
                    const auto& R=Right->Tree[J];
                    FVector P,H,Q,K;
                    FStroke::CentreSize(L,P,H);FStroke::CentreSize(R,Q,K);
                    if(Forward.Separate(P,H,Q,K)||Reverse.Separate(Q,K,P,H))return false;
                    const bool Larger=H.SizeSquared()>K.SizeSquared();
                    const bool Rev=L.Count&&Larger;
                    if(Rev||R.Count){
                        if(I!=NodeL||J!=NodeR||Rev!=ReverseHit)return false;
                        FBlow Actual;
                        if(Rev)return AgainstTree(Reverse,J,Face(*Left,Left->Faces[Triangle]),Actual);
                        return AgainstTree(Forward,I,Face(*Right,Right->Faces[Triangle]),Actual);
                    }
                    if(!L.Count&&Larger){
                        if(I>=NodeL)return false;
                        I=NodeL>=L.Right?L.Right:I+1;
                    }else{
                        if(J>=NodeR)return false;
                        J=NodeR>=R.Right?R.Right:J+1;
                    }
                }
            }
        };
        FWitness Last;

        static bool Reject(const FStroke& A,const FStroke& B)
        {
            auto* Run=Current();
            return Run&&Run->Last.Reject(A,B);
        }
        static FTrialPaths*& Current(){
            static thread_local FTrialPaths* Active=nullptr;
            return Active;
        }
        FTrialPaths():Previous(Current()){Current()=this;}
        ~FTrialPaths(){Current()=Previous;}
        static bool Test(const FStroke& A,const FStroke& B,FBlow& Hit)
        {
            auto* Run=Current();
            if(!Run||++Run->Requests<=12)return Visit(A,B,FVector::ZeroVector,Hit);
            if(!Run->Page)Run->Page=MakeUnique<FPage>();
            FKey K;
            K.Set(A,B);
            const uint32 J=K.Index(A.Id,B.Id);
            auto& E=Run->Page->Slots[J];
            auto& Word=Run->Page->Used[J>>6];
            const uint64 Bit=uint64(1)<<(J&63);
            if((Word&Bit)&&E.Left==A.Skin&&E.Right==B.Skin&&E.First==A.Id&&E.Second==B.Id&&
               std::memcmp(E.Key.Data,K.Data,sizeof(K.Data))==0){
                if(E.Found){
                    Hit.At=FSlot::Get(E.At);Hit.Normal=FSlot::Get(E.Normal);Hit.Local=FSlot::Get(E.Local);
                    Hit.Surface=A.Id;Hit.When=E.When;
                }
                return E.Found;
            }
            FStops Witness;
            const bool Found=Visit(A,B,FVector::ZeroVector,Hit,&Witness);
            if(Found&&Witness.Count){
                const auto& W=Witness.Stop[0];
                Run->Last={A.Skin,B.Skin,Witness.NodeL,Witness.NodeR,W.Index,Hit.When,W.Reverse};
            }
            // A retry often has to cross the same expensive obstruction.
            // Do not evict its witness for an unrelated clear path.
            if(Found||!(Word&Bit)||!E.Found){
                Word|=Bit;
                E.Left=A.Skin;E.Right=B.Skin;E.First=A.Id;E.Second=B.Id;E.Key=K;
                E.Found=Found;
                if(Found){
                    FSlot::Put(E.At,Hit.At);FSlot::Put(E.Normal,Hit.Normal);FSlot::Put(E.Local,Hit.Local);
                    E.When=Hit.When;
                }
            }
            return Found;
        }
    };
    // A contact narrower than 1/32 of one step. Each test also performs a
    // static skin query at the reported time. This makes a broad-phase-only
    // hit or a forgotten start pose fail independently of the gameplay reel.
    bool CheckStroke(int32 Example,double& At,double& Error)
    {
        const bool Wheel=Example==1||Example==3;
        const bool Miss=Example==3;
        const bool Reverse=Example==4;
        const bool Translate=Example==2;
        const float Radius=Wheel?41.f:0.f;
        FShell Wall,Fin;
        auto Mesh=[](FShell& S,FVector3f A,FVector3f B,FVector3f C,FVector3f Lo,FVector3f Hi){
            S.Positions.Add(A);S.Positions.Add(B);S.Positions.Add(C);
            S.Faces.Add(FTriangle{0,1,2});S.Tree.Add(FNode{Lo,Hi,0,1});
        };
        Mesh(Wall,{Radius-.25f,0.f,-.25f},{Radius+.25f,0.f,-.25f},{Radius,0.f,.25f},
            {Radius-.25f,0.f,-.25f},{Radius+.25f,0.f,.25f});
        Mesh(Fin,{Radius-.08f,-.001f,0.f},{Radius+.08f,-.001f,0.f},{Radius,.001f,0.f},
            {Radius-.08f,-.001f,0.f},{Radius+.08f,.001f,0.f});
        const FVector X(137.,-87.,14.),Y=X+FVector(.19,-.23,.047);
        const auto Make=[&](FVector P,double U){
            if(!Wheel)return FTransform(FQuat::Identity,P+FVector(0.,-.17+U*(Translate?.54:2.515),0.));
            return FTransform(FQuat(FVector::UpVector,-.221+U*1.358),P+FVector(0.,0.,Miss?.26:0.));
        };
        FStroke A,B;
        A.Init(&Wall,0,FTransform(FQuat::Identity,X),FTransform(FQuat::Identity,Y));
        B.Init(&Fin,1,Make(X,0.),Make(Y,1.));
        const FVector Step=Translate?FVector(0.,-1.975,0.):FVector::ZeroVector;
        auto Overlap=[&](double U){
            FBlow Sample;
            return Pairs::Cross(Wall,OffsetPose(A.Pose(U),Step*U),Fin,B.Pose(U),0,Sample);
        };
        FBlow Contact;
        const bool Found=Reverse?Visit(B,A,-Step,Contact):Visit(A,B,Step,Contact);
        At=Found?Contact.When:-1.;
        Error=Found?FMath::Abs(At-(Wheel?.221/1.358:.17/2.515)):0.;
        for(int32 I=0;I<=32;++I)if(Overlap(double(I)/32.))return false;
        return Miss?!Found:Found&&At>0.&&At<1.&&Error<.00041&&Overlap(At);
    }
}
