// Offline, exhaustive UTH vertex and waterline-edge witnesses. No changes to
// the live actor, its active shot, the game clock or the reservoir equations.
namespace SurfaceAudit
{
    struct FResult
    {
        FVector At=FVector::ZeroVector;
        double High=-1.e8,Crown=-1.e8;
        void Vertex(const FSounding& S,FVector P)
        {
            const double Z=P.Z-OceanState::Height(S,P,true);
            if(Z>High){High=Z;At=P;}
        }
    };
    struct FRun
    {
        FReservoir Water;
        int Frames=0,Live=0,Recheck=0,Near=0;
        int FailBefore=0,FailAfter=0,Harm=0,Tiles=0,Hit=0,Shot=0,Splashes=0,Recovered=0;
        int DryDelay=0,WetDelay=0,MaxDry=0,MaxWet=0;
        double Miss=-1.e8,PriorMiss=-1.e8,Hiding=0.,Wave=0.,Guard=0.,Warning=0.;
        long long Vertices=0,Extra=0;
        bool Stress=false,Pulse=false,Up=false;
        FResult Scan(const FSounding& S,double Limit)
        {
            FResult R;
            const auto& A=S.Physics.Animal;
            const auto& Source=*Carapace::Hulls(A.Variant);
            for(int I=0;I<A.Num;++I){
                const auto& M=Source.Link[I];
                const FTransform& Pose=A.Link[I];
                const auto& Bound=M.Tree[0];
                const FVector Direction=Pose.GetRotation().UnrotateVector(FVector::UpVector);
                const double Offset=Pose.GetLocation().Z;
                const FVector Corner(Direction.X>=0.?Bound.Hi.X:Bound.Lo.X,Direction.Y>=0.?Bound.Hi.Y:Bound.Lo.Y,Direction.Z>=0.?Bound.Hi.Z:Bound.Lo.Z);
                if(Offset+(Corner|Direction)<Limit)continue;
                const double Cut=Limit-Offset;
                double Top=-1.e8;
                for(const auto& Q:M.Positions){
                    const FVector P(Q);
                    const double Z=Direction|P;
                    Top=FMath::Max(Top,Z);
                    if(Z<Cut)continue;
                    R.Vertex(S,Pose.TransformPosition(P));++Vertices;
                }
                R.Crown=FMath::Max(R.Crown,Top+Offset);
                if(Top<Cut||R.High>.35)continue;
                for(const auto& F:M.Faces){
                    const FVector X(M.Positions[F.A]),Y(M.Positions[F.B]),Z(M.Positions[F.C]);
                    const double L=Direction|X,N=Direction|Y,G=Direction|Z;
                    if(FMath::Max(L,FMath::Max(N,G))<Cut)continue;
                    if(L+N>Cut*2.){R.Vertex(S,Pose.TransformPosition((X+Y)*.5));++Extra;}
                    if(N+G>Cut*2.){R.Vertex(S,Pose.TransformPosition((Y+Z)*.5));++Extra;}
                    if(G+L>Cut*2.){R.Vertex(S,Pose.TransformPosition((Z+X)*.5));++Extra;}
                    if(G+L+N>Cut*3.){R.Vertex(S,Pose.TransformPosition((X+Y+Z)/3.));++Extra;}
                }
            }
            return R;
        }
        void Round(const FSounding& S,const FResult& R)
        {
            // Independent in-flight round just above an exposed part. Uses
            // production Fly, terrain occlusion, sea entry, BVH and damage.
            FSounding Replay=S;
            auto& P=Replay.Physics;
            int Initial=P.RailHits;
            const float HP=Replay.Boss;
            Replay.FrameId=2;Replay.Left=2;Replay.Page=EWatch::Battle;
            P.Struck=0;P.GroupFire=false;
            P.Wing[0]=P.Wing[1]=FFlight{};
            auto& Slug=P.Shot;Slug=FFlight{};
            Slug.Origin=Slug.At=R.At+FVector::UpVector*3.84;
            Slug.Velocity=FVector(0.,0.,-921.5);
            Slug.Flying=true;Slug.Strength=.5f;
            ++Shot;P.Fly(Replay,TrialLab::Tick,&S.Physics.Animal);
            if(P.RailHits==Initial+1&&!Slug.Flying&&HP>Replay.Boss)++Hit;
            else if(++Harm<4)std::printf("Shot miss K%d t%.4f gap%.4f body%d splash%d old%.2f new%.2f cen(%.2f %.2f %.2f)\n",
                S.BeastId+1,S.Elapsed,R.High,P.RailHits-Initial,P.WaterHits-S.Physics.WaterHits,HP,Replay.Boss,R.At.X,R.At.Y,R.At.Z);
        }
        void Advance(FSounding& S,float Dt)
        {
            ++Frames;
            const auto& D=S.Physics;
            const auto& A=D.Animal;
            const double Limit=-3.02*OceanState::WaveScale(S)-2.83;
            if(D.Depth>-22.f||A.Crown.Z>4.8){
                DryDelay=WetDelay=0;
                Water.Advance(S,Dt);
                return;
            }
            ++Live;
            if(A.Crown.Z<Limit){
                DryDelay=WetDelay=0;
                Water.Advance(S,Dt);
                return;
            }
            ++Near;
            if(Stress&&!Pulse&&A.Crown.Z<1.9&&D.VerticalSpeed<0.){
                Pulse=true;Water.Displace(A.Crown,8.44,7.3f);
            }
            const int OldTick=Water.Tick;
            const FResult Prior=Scan(S,Limit);
            if(S.Underwater()&&Prior.High>0.){
                ++FailBefore;PriorMiss=FMath::Max(PriorMiss,Prior.High);
            }
            Water.Advance(S,Dt);
            Recheck+=Water.Tick!=OldTick;
            const FResult Now=Water.Tick!=OldTick?Scan(S,Limit):Prior;
            if(Now.Crown>Limit)Guard=FMath::Max(Guard,FMath::Abs(Now.Crown-A.Crown.Z));
            if(Prior.High>Limit&&Now.High>Limit)Wave=FMath::Max(Wave,FMath::Abs(Now.High-Prior.High));
            if(S.Underwater()){
                Miss=FMath::Max(Miss,Now.High);
                if(Now.High>0.){
                    ++FailAfter;
                    if(FailAfter<3)std::printf("Masked K%d tick%d z%.3f wetTop%.4f exposure %.5f -> %.5f advanced%d.\n",
                       A.Variant+1,Frames,D.Depth,A.Crown.Z,Prior.High,Now.High,int(Water.Tick!=OldTick));
                }
            }else if(Now.High<0.)Hiding=FMath::Max(Hiding,-Now.High);
            if(Now.High>0.&&S.Underwater())++DryDelay;else DryDelay=0;
            if(Now.High<0.&&!S.Underwater())++WetDelay;else WetDelay=0;
            MaxDry=FMath::Max(MaxDry,DryDelay);MaxWet=FMath::Max(MaxWet,WetDelay);
            if(Now.High>.002&&Now.High<3.25)Round(S,Now);
        }
        static void Follow(void* Ptr,FSounding& S,float Dt){static_cast<FRun*>(Ptr)->Advance(S,Dt);}
    };
    int Check()
    {
        int Errors=0,Total=0,Hit=0,Shot=0,Old=0,New=0,Slow=0,Early=0,Peak=0;
        double Tail=0.,Worst=-10.,MaxRise=0.;
        long long Marks=0,More=0;
        for(int Creature=0;Creature<3;++Creature)for(int Region=0;Region<3;++Region)for(int Range:{58,182}){
            FRun Run;
            Run.Stress=Region==2;
            FSounding S;S.Opt.Level=2;S.Region=Region;S.Clock=Region*1.359;
            TrialLab::Set(S,2,Creature,Range,2,ELeviathan::Plunge,1.3f);
            Run.Water.Bind(S,nullptr);
            S.Water.Producer=&Run;S.Water.Advance=FRun::Follow;
            bool Air=false;
            for(int K=0;K<1670;++K){
                TrialLab::Beat(S);
                if(Air&&!S.Physics.InAir){++Run.Recovered;break;}
                Air=S.Physics.InAir;
                for(const auto& C:S.Cues)if(C.Kind==EBeat::Splash&&C.Surface==ContactSurface::Water&&FMath::Abs(C.Size-1.74f)<.00001)++Run.Splashes;
            }
            ++Total;Old+=Run.FailBefore;New+=Run.FailAfter;
            Hit+=Run.Hit;Shot+=Run.Shot;
            Slow=FMath::Max(Slow,Run.MaxDry);
            Early=FMath::Max(Early,Run.MaxWet);
            Peak=FMath::Max(Peak,Run.Harm);
            Tail=FMath::Max(Tail,Run.Hiding);Worst=FMath::Max(Worst,Run.Miss);MaxRise=FMath::Max(MaxRise,Run.Wave);
            Marks+=Run.Vertices;More+=Run.Extra;
            if(!Run.Recovered||Run.FailBefore||Run.FailAfter||Run.Guard>1.e-5||Run.Harm||Run.Splashes!=1||
                Run.Shot<4||Run.MaxDry||Run.MaxWet>1||Run.Hiding>.05)++Errors;
            std::printf("Crest K%d region%d start%d near%d solver%d exposedDenied%d/%d worstCovered%.5f guard%.6f lag%d/%d overWhenWet%.4f heightDelta%.4f rail%d/%d splashes%d land%d\n",
               Creature+1,Region,Range,Run.Near,Run.Recheck,Run.FailBefore,Run.FailAfter,Run.Miss,Run.Guard,Run.MaxDry,Run.MaxWet,Run.Hiding,Run.Wave,Run.Hit,Run.Shot,Run.Splashes,Run.Recovered);
        }
        std::printf("Water audit runs%d points%lld edgesAndCentroids%lld deniedBefore%d after%d visiblePeak%.5f falseLockTicks%d/%d guardDepth%.5fm maxGridShift%.5fm fired%d/%d maxMiss%d errors%d\n",
            Total,Marks,More,Old,New,Worst,Slow,Early,Tail,MaxRise,Hit,Shot,Peak,Errors);
        return Errors?1:0;
    }
}
