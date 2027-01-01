#pragma once
namespace SurfCheck {
using L=ELeviathan;
using Part=EAbyssPart;
constexpr auto Tick=TrialLab::Tick;
static double Peak(const FSwimmer& A,int Bone,FVector& Tip){
    // Inverting Z in the entire BVH query gives the exact highest exported
    // vertex of this part. Avoid reliance on a box or authored dorsal point.
    FSwimmer Flip=A;
    const FQuat Tilt(FVector::ForwardVector,PI);
    const auto& P=A.Link[Bone];
    Flip.Link[Bone]=FTransform(Tilt*P.GetRotation(),Tilt.RotateVector(P.GetLocation()));
    if(!Carapace::Below(Flip,Bone,200.,Tip))return -300.;
    Tip=Tilt.UnrotateVector(Tip);
    return Tip.Z;
}
int Dive(bool Verbose){
    for(int Id=0;Id<3;++Id)for(int Range:{58,182}){
        FSounding S;
        S.Region=Id;
        TrialLab::Set(S,Id,Id,Range,0,L::Plunge,1.3f);
        const auto& P=S.Physics;
        const auto& A=P.Animal;
        const auto& H=P.BeastWater;
        double Submerged=0.,Dry=0.,Top=200.,Under=-200.,Rate=0.,Accel=0.,MaxV=0.,DeltaV=0.,PeakH=0.;
        double Highest=-200.,Deep=0.,Low=99.,Stroke=0.,Landing=0.,Entry=0.,PriorV=0.;
        int T=0,Open=0,Hidden=0,Air=0,Reentered=0,Splash=0,Launch=0;
        std::string HighestBone="none";
        for(int I=0;I<1800;++I){
            const auto State=S.Move;
            const auto Ratio=S.MoveRatio();
            const bool Airborne=P.InAir;
            const double Previous=H.Displaced;
            const FVector Was=A.Link[0].GetLocation();
            TrialLab::Beat(S);
            if(I>100&&State==L::Recover&&S.Move!=L::Recover&&Reentered>0)break;
            if(S.Move==L::Breach&&State!=S.Move)Launch=I;
            ++T;
            const auto Current=A.Link[0].GetLocation();
            const auto V=(Current-Was)/double(S.Delta);
            const double D=V.Z-PriorV;
            Rate=std::max(Rate,V.Size());Accel=std::max(Accel,std::abs(D/S.Delta));
            DeltaV=std::max(DeltaV,std::abs(D));PriorV=V.Z;
            MaxV=std::max(MaxV,std::abs(V.Z));
            PeakH=std::max(PeakH,double(P.Depth)); Deep=std::min(Deep,double(P.Depth));
            Low=std::min(Low,Current.Z);
            if(P.InAir)++Air;
            if(Airborne&&!P.InAir){++Reentered;Landing=H.Displaced/H.CapacityM3;}
            if(!Airborne&&P.InAir)Entry=H.Displaced/H.CapacityM3;
            for(const auto& E:S.Cues)if(E.Kind==EBeat::Splash)++Splash;
            const auto Fraction=H.Displaced/H.CapacityM3;
            Submerged=std::max(Submerged,Fraction);
            if(P.InAir)Dry=std::max(Dry,1.-Fraction);
            Stroke=std::max(Stroke,std::abs((H.Displaced-Previous)/S.Delta));
            if(I%6)continue;
            double Crown=-500.;
            std::string Bone;
            for(int J=0;J<A.Num;++J){
                FVector Tip;Peak(A,J,Tip);
                const auto Z=Tip.Z-OceanState::Height(S,Tip,false);
                if(Z>Crown){Bone=A.Id[J];Crown=Z;}
            }
            if(Top>Crown){HighestBone=Bone;Top=Crown;}
            Highest=std::max(Highest,Crown);
            if(S.Underwater()){++Hidden;Open+=Crown>0.;Under=std::max(Under,Crown);}
            if(Verbose)std::printf("surf K%d range%d tick%d state%d %.3f depth%.3f root%.3f v%.3f delta%.3f air%d seal%d crest%.3f sub%.4f %s\n",Id+1,Range,I,
                int(S.Move),Ratio,P.Depth,Current.Z,V.Z,D,int(P.InAir),int(S.Underwater()),Crown,Fraction,Bone.c_str());
        }
        std::printf("K%d r%d ticks%d launch%d root%.2f depth%.1f..%.1f wet%.4f dry%.4f apex%.1f top%.2f %s visible%d/%d under%.2f air%d entryExit%.3f/%.3f land%d splash%d speed%.2f vert%.2f jump%.2f\n",
            Id+1,Range,T,Launch,Low,Deep,PeakH,Submerged,Dry,Highest,Top,HighestBone.c_str(),Open,Hidden,Under,Air,Entry,Landing,Reentered,Splash,Rate,MaxV,DeltaV);
    }
    return 0;
}
// Independent of the exposure flag: enumerate every visible high point on
// the collision hierarchies and resolve it against the prevailing local water.
int CrestSweep(){
    for(int B=0;B<3;++B)for(int Field=0;Field<3;++Field){
        double EntryLag=0.,Warning=0.,Lowest=100.,High=-100.,Jerk=0.,Rate=0.,MaxError=0.,PeakLag=0.;
        int False=0,Seals=0,FalseHits=0,Hits=0,Transitions=0,Expected=0,Broke=0,Touch=0;
        for(int Start:{58,182})for(int Phase=0;Phase<4;Phase++){
            FSounding S;S.Region=(B+Phase)%3;S.Opt.Level=Phase%3;S.Clock=Phase*2.48f;
            TrialLab::Set(S,B,B,Start,0,L::Plunge,1.3f);
            if(Field==1)S.Water.Displaced=[](const void*,FVector P){return FVector(0.,0.,1.6*std::sin(P.X*.09+P.Y*.04));};
            if(Field==2)S.Water.Displaced=[](const void*,FVector P){return FVector(0.,0.,-2.82);};
            const auto& D=S.Physics;const auto& A=D.Animal;
            bool Land=false;double MaxDepth=-99.,HighSpeed=0.;++Expected;double StartLag=-1.,ExitLag=-1.,Prior=0.,Now=0.,Min=100.,Last=0.;bool Before=false,Fell=false;
            for(int K=0;K<1580;++K){
                const auto Old=A;
                const bool Airborne=D.InAir;
                TrialLab::Beat(S);Now+=S.Delta;
                if(S.Delta<=0)break;
                const double V=(A.Link[0].GetLocation().Z-Old.Link[0].GetLocation().Z)/S.Delta;
                Jerk=std::max(Jerk,std::abs(V-Prior));Prior=V;Rate=std::max(Rate,std::abs(V));
                for(const auto& C:S.Cues)if(C.Kind==EBeat::Splash&&C.Surface==ContactSurface::Water&&std::abs(C.Size-1.74f)<1.e-5)Broke++;
                if(Airborne&&!D.InAir){Touch++;Land=true;break;}
                MaxDepth=std::max(MaxDepth,double(D.Depth));HighSpeed=std::max(HighSpeed,double(D.VerticalSpeed));
                if(D.Depth>=-22.)continue;
                // Old rotated geometry support test, independent of the new
                // upper-bound traversal and its shared maximum threshold.
                double Clear=-1.e6,Top=-1.e6;FVector At{};
                for(int I=0;I<A.Num;I++){
                    const auto Half=A.Bind->HalfSize[I];
                    if(A.Centre(I).Z+Half.Size()<A.Crown.Z-14.)continue;
                    FVector Q;
                    const double Z=Peak(A,I,Q);
                    Top=std::max(Top,Z);
                    const double Oppose=Q.Z-OceanState::Height(S,Q,true);
                    if(Oppose>Clear){Clear=Oppose;At=Q;}
                }
                Min=std::min(Min,Clear);
                MaxError=std::max(MaxError,std::abs(A.Crown.Z-Top));
                const bool Covered=S.Underwater();
                if(Covered){++Seals;False+=int(Clear>0.);High=std::max(High,Clear);}
                if(!Covered&&Clear<0.)Last+=S.Delta;else Last=0.;
                PeakLag=std::max(PeakLag,Last);
                if(Clear>=0.)StartLag=-1.;
                if(Clear<0.&&StartLag<0.)StartLag=Now;
                if(Covered&&!Before&&StartLag>=0.){EntryLag=std::max(EntryLag,Now-StartLag);Fell=true;StartLag=-1.;}
                if(!Covered&&Before){ExitLag=Now;++Transitions;}
                if(Clear>=0.&&ExitLag>0.){Warning=std::max(Warning,Now-ExitLag);ExitLag=-1.;}
                if(Clear>.24&&Clear<9.&&K%5==0){
                    FBlow Strike;
                    Carapace::Sweep(A,A,At+FVector::UpVector*2.,At-FVector::UpVector*2.,.24,Strike);
                    ++Hits;
                    if(!Strike.Hit()||Covered)++FalseHits;
                }
                Before=Covered;
            }
            if(!Land)std::printf("Late K%d mode%d range%d p%d top%.3f up%.3f ended %d state %d depth%.3f f%.2f\n",B+1,Field,Start,Phase,MaxDepth,HighSpeed,int(S.Page),int(S.Move),D.Depth,S.Range());
            if(!Fell)++False;
            Lowest=std::min(Lowest,Min);
        }
        std::printf("Crest K%d mode%d tests%d transition%d break%d land%d dryLock%d/%d denied%d/%d entry%.3f early%.3f maxDelay%.3f worst%.3f deep%.3f dz%.3f zrate%.2f jitter%.2f\n",
            B+1,Field,Expected,Transitions,Broke,Touch,False,Seals,FalseHits,Hits,EntryLag,Warning,PeakLag,High,Lowest,MaxError,Rate,Jerk);
    }
    return 0;
}
int GravityDrop(){
    for(int Id=0;Id<3;Id++)for(int Mode=0;Mode<3;++Mode){
        FSounding S;S.Region=Id;TrialLab::Set(S,Id,0,252.,1);
        const auto& P=S.Physics;const auto& M=P.Motion;const auto& H=P.MechWater;
        int Stage=0,Stages[5]{},Both=0,Braced=0;
        double Hand=0.,Peak=0.,Low=0.,Loss=0.,First=0.,Stand=0.,End=0.,Bal=0.,MaxIn=0.,MaxOut=0.,Tool=0.,Debris=0.;
        double Vol[5]{},Wet[5]{};
        for(int K=0;K<575;++K){
            if(K==18||K==62||K==106)S.Receive(26.f);
            FOrder O;O.Dash=Mode==1&&K==165;O.Anchor=Mode==2&&K>=143&&K<=280;
            const double Prev=H.Displaced;
            TrialLab::Beat(S,O);
            if(Stage==0&&M.Down>.05f)Stage=1;
            if(Stage==1&&M.Down>.96f)Stage=2;
            if(Stage==2&&M.Rise>.25f)Stage=3;
            if(Stage==3&&!M.Recovering()){Stage=4;Stand=K*Tick;}
            const double Hands=.5*(H.WetPart(6)+H.WetPart(7));
            const double Arm=.5*(H.ArmLoad[0]+H.ArmLoad[1]);
            const double F=H.Sample[6].Flux+H.Sample[7].Flux;
            double Flux=0.;for(int I=0;I<H.Count;++I)Flux+=H.Sample[I].Flux;
            Bal=std::max(Bal,std::abs(H.Displaced-Prev-Flux*S.Delta));
            ++Stages[Stage];Vol[Stage]+=H.Displaced;Wet[Stage]+=Hands;
            if(Mode==0&&Id==1&&K%14==0&&Stage>=1&&Stage<4)
                std::printf("Check M%d k%03d stage%d fall%.3f rise%.3f gaps%.3f/%.3f wet%.3f/%.3f rig%.3f load%.3f\n",Id+1,K,Stage,M.Down,M.Rise,P.Machine.WristPlane[0],P.Machine.WristPlane[1],H.WetPart(6),H.WetPart(7),S.Extension,Arm);
            if(Stage==2){
                const bool Bearing=P.Machine.WristPlane[0]<.09&&P.Machine.WristPlane[1]<.09;
                if(Bearing)++Braced;
                if(Bearing&&Hands>.85)++Both;
                Hand=std::max(Hand,Arm);
            }
            if(Stage<=2)MaxIn=std::max(MaxIn,F);else MaxOut=std::min(MaxOut,F);
            if(K==5)First=H.Displaced;
            Peak=std::max(Peak,H.Displaced);Loss+=S.Delta*H.DissipatedKW;Tool=std::max(Tool,double(H.EdgeLoad));
            End=Arm;
        }
        std::printf("Fall M%d mode%d stages%d/%d/%d/%d/%d braced%d bothPalms85pct%d time%.2f load%.3f rest%.4f flux%.1f/%.1f base%.1f peak%.1f end%.1f work%.1f error%.6f edge%.3f\n",
            Id+1,Mode,Stages[0],Stages[1],Stages[2],Stages[3],Stages[4],Braced,Both,Stand,Hand,End,MaxIn,MaxOut,First,Peak,H.Displaced,Loss,Bal,Tool);
    }
    return 0;
}
int Tripod(bool Verbose){
    for(int Mode=0;Mode<6;Mode++){
        const int Id=2;
        const auto& D=FAbyssProfile::For(Id);
        const auto Action=Mode==0?L::Recover:Mode==1?L::Bite:Mode<=3?L::Rake:Mode==4?L::Ring:L::Hunt;
        const float Span=Action==L::Bite?D.Windup:Action==L::Rake?D.Swipe:Action==L::Ring?D.Howl:3.f;
        FSounding S;
        S.Pattern=Mode%2;
        TrialLab::Set(S,0,Id,Mode==5?155.:62.,0,Action,Span);
        S.Pattern=Mode==3;
        const auto& A=S.Physics.Animal;
        double First=0.,Second=0.,Third=0.,Loaded=0.,Lowest=20.,Apex=0.,ToeSpeed=0.;
        int Float=0,T=0,Idle=0,Carry=0;
        for(int I=0;I<660&&S.Move==Action;++I){
            const auto Prev=A;
            TrialLab::Beat(S);
            double Gap[6];int Count=0;
            for(int J=0;J<A.Num;++J){
                if(A.Bind->Role[J]!=Part::Toe)continue;
                FVector Q;
                if(!Carapace::Below(A,J,100.,Q))return 2;
                const auto H=Q.Z-FTideFrame::Floor;
                if(A.Feet[Count].Bearing){Loaded=std::max(Loaded,H);if(H>.15)++Carry;}
                Gap[Count++]=H;
                ToeSpeed=std::max(ToeSpeed,(A.Link[J].GetLocation()-Prev.Link[J].GetLocation()).Size()/S.Delta);
            }
            if(Count!=6)return 3;
            if(Verbose)std::printf("tripod m%d t%03d w%.3f rise%.2f n%.3f %.3f %.3f %.3f %.3f %.3f b%d%d%d%d%d%d\n",
                Mode,I,S.MoveRatio(),A.SpinalRise,Gap[0],Gap[1],Gap[2],Gap[3],Gap[4],Gap[5],
                A.Feet[0].Bearing,A.Feet[1].Bearing,A.Feet[2].Bearing,A.Feet[3].Bearing,A.Feet[4].Bearing,A.Feet[5].Bearing);
            std::sort(Gap,Gap+6);
            Lowest=std::min(Lowest,Gap[0]);First=std::max(First,Gap[0]);Second=std::max(Second,Gap[1]);Third=std::max(Third,Gap[2]);
            if(A.SpinalRise>1.)Apex=std::max(Apex,Gap[2]);
            Idle+=Gap[0]>.15;Float+=Gap[2]>.15;++T;
        }
        std::printf("K3 m%d ticks%d feet%.3f/%.3f/%.3f min%.3f loose%d tripodFail%d loaded%.3f @%d raised%.3f toeSpeed%.1f\n",
            Mode,T,First,Second,Third,Lowest,Idle,Float,Loaded,Carry,Apex,ToeSpeed);
    }
    return 0;
}
}
