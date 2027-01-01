// Only unzoomed inspection and preflight use these bounds. The player can
// still move the camera inside a shoulder or pan down to a knee deliberately.
namespace TideFraming
{
    using FCloud=TArray<FVector>;
    using FReserve=TMap<UProceduralMeshComponent*,FCloud>;

    static const FCloud& Support(FReserve& Cache,UProceduralMeshComponent* Part)
    {
        if(auto* Points=Cache.Find(Part))return *Points;
        auto& Points=Cache.Add(Part);
        const auto* Source=Part->GetProcMeshSection(0);
        if(!Source||Source->ProcVertexBuffer.IsEmpty())return Points;
        // Occupied cells preserve bent horns and long thin blades. A single
        // box for an angled part leaves a great deal of empty space in shot.
        constexpr int32 N=5;
        const auto Lo=Source->SectionLocalBox.Min;
        const auto Ext=Source->SectionLocalBox.GetSize().ComponentMax(FVector(.00001));
        const FVector Rate(N/Ext.X,N/Ext.Y,N/Ext.Z);
        FBox Boxes[N*N*N];
        for(auto& Box:Boxes)Box.Init();
        for(const auto& V:Source->ProcVertexBuffer){
            const FVector Cell=(V.Position-Lo)*Rate;
            const auto Index=[](double X){return FMath::Clamp(int32(X),0,N-1);};
            Boxes[Index(Cell.X)+N*Index(Cell.Y)+N*N*Index(Cell.Z)]+=V.Position;
        }
        for(const auto& Cell:Boxes)if(Cell.IsValid){
            for(int I=0;I<8;++I)Points.Add(FVector(I&1?Cell.Max.X:Cell.Min.X,
                I&2?Cell.Max.Y:Cell.Min.Y,I&4?Cell.Max.Z:Cell.Min.Z));
        }
        return Points;
    }

    // Derive the footprint from the contact end of the actual mesh. Narrow
    // ivory talons need a different penumbra from the broad plated feet.
    // The stored patch lives in bone space and follows each moving coil.
    static void RestingShadow(FTideStage& Stage,const FSounding& S)
    {
        static const FName Names[8]={"Seat0","Seat1","Seat2","Seat3","Seat4","Seat5","Seat6","Seat7"};
        static const FName Supports[4][8]={
            {"FootP","FootS"},
            {"PawP","PawS","HeelP","HeelS","TailC","TailD"},
            {"Body","TailA","TailB","TailC","TailD","TailE","HookP","HookS"},
            {"Toe1P","Toe1S","Toe2P","Toe2S","Toe3P","Toe3S"}
        };
        const int Row=S.Gallery==0?0:1+S.BeastId;
        const auto& Model=S.Gallery==0?Stage.Rig:Stage.Ray;
        const double Plane=Stage.Plinth->GetComponentLocation().Z;
        for(int J=0;J<8;++J){
            FLinearColor Input(0.f,0.f,0.f,0.f);
            const auto Id=Supports[Row][J];
            if(auto* Part=Id.IsNone()?nullptr:Model.Get(Id)){
                auto& Pad=Stage.SeatCache.FindOrAdd(Part,FVector4(0.,0.,0.,0.));
                if(Pad.W<=0.){
                    const auto* Skin=Part->GetProcMeshSection(0);
                    if(!Skin||!Skin->ProcVertexBuffer.Num())continue;
                    const double Min=Skin->SectionLocalBox.Min.Z;
                    FBox Sole(ForceInit);
                    for(const auto& V:Skin->ProcVertexBuffer)
                        if(V.Position.Z<=Min+135.)Sole+=V.Position;
                    auto Point=Sole.GetCenter();Point.Z=Min;
                    const auto Radius=Sole.GetExtent();
                    const double Width=FMath::Sqrt(Radius.X*Radius.Y)*.01;
                    Pad=FVector4(Point,FMath::Clamp(Width+1.28,1.96,14.8));
                }
                const auto P=Part->GetComponentTransform().TransformPosition(FVector(Pad.X,Pad.Y,Pad.Z));
                const double Feather=1.-FMath::SmoothStep(180.,488.,P.Z-Plane);
                Input=FLinearColor(float(P.X*.01),float(P.Y*.01),float(Pad.W*Feather),0.f);
            }
            Stage.Berth->SetVectorParameterValue(Names[J],Input);
        }
    }

    // Solve the four inequalities of the intended *part* of the picture.
    // Moving the camera, rather than the subject, keeps shadows, machinery,
    // custom colour and clay on precisely the same world transforms.
    static void Compose(FTideStage& Stage,FSeaProjection& V,const FSounding& S,bool Fitting)
    {
        const bool Creature=Fitting?Stage.ThreatView:S.Gallery!=0;
        const auto& Model=Creature?Stage.Ray:Stage.Rig;
        const auto Rotation=V.Angles.Quaternion();
        const auto Look=Rotation.GetAxisX(),Side=Rotation.GetAxisY(),Up=Rotation.GetAxisZ();
        int32 W=1600,H=900;
        if(Stage.Controller)Stage.Controller->GetViewportSize(W,H);
        const double Portrait=W>0&&H>0?FMath::Max(1.,(16.*H)/(9.*W)):1.;
        const double Lens=800.*Portrait/FMath::Tan(FMath::DegreesToRadians(.5*V.FOV));
        const double L=((Fitting?706.:349.)-800.)/Lens,R=((Fitting?1550.:1180.)-800.)/Lens;
        const double B=(450.-(Fitting?741.:790.))/Lens,T=(450.-(Fitting?45.:33.))/Lens;
        double Left=-1.e9,Right=1.e9,Bottom=-1.e9,Top=1.e9,Nearest=1.e9;
        for(const auto& Link:Model.Links){
            auto* Part=Link.Value;
            if(!Part||!Part->IsVisible()||Part->bHiddenInGame)continue;
            const auto World=Part->GetComponentTransform();
            const FVector Delta=World.GetTranslation()*.01;
            const auto PartToView=[&](FVector Axis){
                return World.InverseTransformVectorNoScale(Axis)*World.GetScale3D()*.01;
            };
            const auto X=PartToView(Look),Y=PartToView(Side),Z=PartToView(Up);
            const double X0=Delta|Look,Y0=Delta|Side,Z0=Delta|Up;
            for(const auto& P:Support(Stage.Exhibit,Part)){
                const double D=X0+(P|X),A=Y0+(P|Y),K=Z0+(P|Z);
                Nearest=FMath::Min(Nearest,D);
                Left=FMath::Max(Left,L*D-A);
                Right=FMath::Min(Right,R*D-A);
                Bottom=FMath::Max(Bottom,B*D-K);
                Top=FMath::Min(Top,T*D-K);
            }
        }
        if(Nearest>1.e8)return;
        const double Dolly=FMath::Max(FMath::Max((Left-Right)/(R-L),(Bottom-Top)/(T-B)),6.-Nearest);
        const double Pan=.5*(Left+Right+(L+R)*Dolly);
        const double Rise=.5*(Bottom+Top+(B+T)*Dolly);
        const auto Anchor=-Look*Dolly-Side*Pan-Up*Rise;
        if(Fitting){V.At=Anchor;return;}
        const double Adjust=S.Height-OceanLog::Stand(S);
        // An explicit zoom retains the player's point of interest. Stop the
        // lens just outside the nearest extremity, including an open hand.
        const double Pull=FMath::Min(Dolly+Nearest-1.6,
            (OceanLog::Distance(S)-S.Zoom)*FMath::Max(.8,(Dolly+Nearest)/128.));
        V.At=Anchor+Look*Pull+FVector::UpVector*Adjust;
    }
}
