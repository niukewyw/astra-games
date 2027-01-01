#include "HarbourFX.h"
#include "HarbourFleet.h"
#include "HarbourCable.h"
#include "HarbourWash.h"
#include "HarbourSpill.h"

// Keep a sheen where the body first leaves the sea. High over the crest,
// coherent water breaks into separate drops. Never join a new outflow to
// an old disconnected strand merely because both live in one ring buffer.
namespace RunoffFilm
{
    inline bool Joined(const FVector& Tail,const FVector& Head,double AgeGap,double Width)
    {
        const double Open=FMath::SmoothStep(.073,.119,AgeGap);
        const double Reach=(2.25+3.2*Width)*(1.-.49*Open);
        return FVector::DistSquared(Tail,Head)<=Reach*Reach;
    }
    inline double Coherence(double Gap,double Width)
    {
        return 1.-.76*FMath::SmoothStep(4.9+4.7*Width,15.1+6.2*Width,Gap);
    }
}

namespace SurfaceFX
{
    using namespace UndertowFX;
    constexpr double Gravity=9.80665;
    const FVector Vertical(0,0,1);
    FVector Radial(double A){return FVector(FMath::Cos(A),FMath::Sin(A),0.);}
    double Sat(double X){return FMath::Clamp(X,0.,1.);}
    FColor Tint(double R,double G,double B,double A)
    {
        return FLinearColor(float(R),float(G),float(B),float(A)).ToFColor(false);
    }
    void Begin(FProcMeshSection& Section,int32 Verts,int32 Indices)
    {
        Section.ProcVertexBuffer.Reset(Verts);
        Section.ProcIndexBuffer.Reset(Indices);
        Section.SectionLocalBox.Init();
        Section.bEnableCollision=false;
    }
    void Push(UProceduralMeshComponent* Mesh,const FProcMeshSection& Section)
    {
        const bool Any=Section.ProcIndexBuffer.Num()!=0;
        if(Any)Mesh->SetProcMeshSection(0,Section);
        Mesh->SetVisibility(Any);
    }
    FORCEINLINE void Vertex(FProcMeshSection& M,FVector P,FColor Color,double U,double V,
                            double Phase,double Mode,double Age=0.,double Shade=1.)
    {
        FProcMeshVertex& X=M.ProcVertexBuffer.AddDefaulted_GetRef();
        X.Position=P*100.;
        X.Color=Color;
        X.UV0={U,V};
        X.UV1={Phase,Mode};
        X.UV2={Age,Shade};
        M.SectionLocalBox+=X.Position;
    }
    FORCEINLINE void Pair(FProcMeshSection& M,uint32 Prev,uint32 Next)
    {
        M.ProcIndexBuffer.Append({Prev,Prev+1,Next,Next,Prev+1,Next+1});
    }
    void Quad(FProcMeshSection& M,FVector P,FVector X,FVector Y,FColor Color,double Seed,double Mode,double Age=0.,double Shade=1.)
    {
        const uint32 J=M.ProcVertexBuffer.Num();
        Vertex(M,P-X-Y,Color,0,0,Seed,Mode,Age,Shade);
        Vertex(M,P+X-Y,Color,1,0,Seed,Mode,Age,Shade);
        Vertex(M,P-X+Y,Color,0,1,Seed,Mode,Age,Shade);
        Vertex(M,P+X+Y,Color,1,1,Seed,Mode,Age,Shade);
        Pair(M,J,J+2);
    }
    struct FView
    {
        FVector Origin,Axis,Right,Up;
        double X,Y;
        FVector Body,Froth;
        explicit FView(const FSeaProjection& Lens,int32 Region)
        {
            // Vertex values are in the spray material's pre-square range.
            // In the dark port most forward light comes from the sky. Daylit
            // ice is cool and diffuse, sunset reflects warm above slate water.
            if(Region==1){Body={.356,.488,.557};Froth={.89,.932,.968};}
            else if(Region==2){Body={.335,.354,.397};Froth={.952,.829,.714};}
            else{Body={.211,.286,.383};Froth={.727,.784,.854};}
            Origin=Lens.At;
            Axis=Lens.Angles.Vector();
            Right=Lens.Angles.RotateVector(FVector::RightVector);
            Up=Lens.Angles.RotateVector(FVector::UpVector);
            X=FMath::Tan(FMath::DegreesToRadians(.5*Lens.FOV))*1.16;
            Y=FMath::Max(.76,X*.86);
        }
        double Depth(FVector P) const {return (P-Origin)|Axis;}
        FColor Spray(double Density,double Coverage,double Bright=1.) const
        {
            const FVector Hue=FMath::Lerp(Body,Froth,Sat(Density))*Bright;
            return Tint(Hue.X,Hue.Y,Hue.Z,Coverage);
        }
        bool Visible(FVector P,double Radius) const
        {
            const FVector D=P-Origin;
            const double Z=D|Axis;
            return Z+Radius>.86 && Z-Radius<510. && FMath::Abs(D|Right)<X*Z+Radius*1.63 && FMath::Abs(D|Up)<Y*Z+Radius*1.55;
        }
        FVector Across(FVector P,FVector Motion) const
        {
            return ((P-Origin)^Motion).GetSafeNormal(1.e-6,Right);
        }
    };
    bool OverSea(FVector Point)
    {
        if(FMath::Abs(Point.Y)>216.49 && FMath::Abs(Point.X)<460.)return false;
        return FMath::Abs(Point.X+253.)>23.8 || FMath::Abs(Point.Y)<145. || FMath::Abs(Point.Y)>202.;
    }
    // A moving solid continually diverts the first decimetres of water.
    // This low, asymmetric roll stays at the actual waterline while films
    // and droplets released by Probe continue on independent world arcs.
    struct FContactRoll
    {
        FProcMeshSection& Mesh;
        const FView& Eye;
        uint32 Prev=0;
        bool CanJoin=false;
        const FSounding& Water;
        FContactRoll(FProcMeshSection& Section,const FView& Lens,const FSounding& Sea)
            :Mesh(Section),Eye(Lens),Water(Sea){}
        void Station(FVector Foot,FVector Run,double Rise,double Teeth,double Along,double Alpha,double Seed)
        {
            const double Radius=Run.Size();
            const double Distance=Eye.Depth(Foot);
            if(Distance<.65+Radius || !OverSea(Foot)){
                CanJoin=false;return;
            }
            const double Near=FMath::SmoothStep(Radius+.85,Radius+3.43,Distance)*UndertowWake::FilmFade(Distance);
            const uint32 First=Mesh.ProcVertexBuffer.Num();
            // Cross-section from the drowned contact edge over a folded
            // shoulder into a detached foamy skirt. The last row sinks.
            constexpr double Out[]={-.047,.042,.219,.467,.731,1.};
            constexpr double Up[]={-.086,.31,.92,.77,.27,-.061};
            constexpr double Cover[]={.0,.39,.71,.58,.41,.0};
            const FVector Offset=Run*(.85+.15*Teeth);
            const double Middle=OceanState::Height(Water,Foot+Offset*.47);
            const double Outside=OceanState::Height(Water,Foot+Offset);
            for(int32 J=0;J<6;++J){
                const double V=J*.2;
                FVector P=Foot+Offset*Out[J];
                P.Z=Out[J]<.47?FMath::Lerp(Foot.Z,Middle,Out[J]/.47):
                    FMath::Lerp(Middle,Outside,(Out[J]-.47)/.53);
                P.Z+=Up[J]*Rise*(.83+.17*Teeth)-(J==0?.12:J==5?.088:.0);
                const double Veil=Cover[J]*Alpha*Near;
                const FColor Hue=Eye.Spray(.57+.27*Up[J]+.17*Teeth,Veil,1.+.038*Teeth);
                Vertex(Mesh,P,Hue,Along,V,Seed,3.,.14+.29*V);
                if(J && CanJoin)Pair(Mesh,Prev+J-1,First+J-1);
            }
            Prev=First;CanJoin=true;
        }
    };
    void StemRoll(FHarbourFX& FX,const FTideStage& Stage,const FSounding& S,const FView& Eye)
    {
        if(!Stage.Boat.Frame || !FX.Valid || S.Shell<=0.f || FX.BowFlow.Num()<4)return;
        const auto& Hull=Stage.Boat.Frame->GetComponentTransform();
        const FVector Centre=Hull.GetTranslation()*.01;
        if(!Eye.Visible(Centre,36.))return;
        const FVector Axis=Hull.GetRotation().GetForwardVector().GetSafeNormal2D();
        const FVector Beam=FVector::UpVector^Axis;
        // Sections sampled from the two hulls of yard.utm, in metres
        // relative to the boat placement pivot. +X bow, centres at +/-8.22.
        // Never lay a sheet across the tunnel or attach foam to dry freeboard.
        struct FWaterPlane {double X,Half,Flare,Slip;};
        constexpr FWaterPlane Stations[]={
            {29.598,.00,.00,1.},{29.424,.26,.04,.91},{29.192,.59,.071,.75},
            {28.817,1.08,.082,.55},{28.20,1.33,.088,.36},{27.02,1.68,.091,.29},
            {25.02,2.1,.098,.19},{23.02,2.31,.1,.141},{20.04,2.51,.11,.082},
            {16.01,2.61,.106,.04},{11.95,2.65,.11,.01}};
        for(int32 HullId=0;HullId<2;++HullId){
            const double Sign=HullId?1.:-1.;
            const auto& Flow=FX.FerryWater[HullId];
            const double Ahead=FMath::Clamp(Flow.Along,.0,12.);
            const double Slap=Flow.Slap;
            const double Load=FMath::SmoothStep(.32,3.05,Ahead+.54*Slap+.22*FMath::Max(0.,Flow.Cross));
            const FVector Start=Centre+Axis*25.+Beam*(Sign*8.22);
            if(Load<.04 || !Eye.Visible(Start,17.))continue;
            const double FilmTime=FX.BowFlow[2+HullId];
            for(int32 Lane=0;Lane<2;++Lane){
                const double Side=Lane?-Sign:Sign;
                const double Seed=3.39+HullId*11.04+Lane*1.67;
                FContactRoll Strip(FX.Film,Eye,S);
                for(const auto& St:Stations){
                    FVector At=Hull.TransformPosition(FVector(St.X,Sign*8.22+Side*St.Half,.0)*100.)*.01;
                    const double Sea=OceanState::Height(S,At);
                    const double Draft=Sea-At.Z;
                    const double Wet=FMath::SmoothStep(-2.39,-.47,Draft)*(1.-FMath::SmoothStep(2.76,5.1,Draft));
                    At+=Beam*(Side*St.Flare*FMath::Clamp(Draft,-1.77,2.12));
                    At.Z=Sea;
                    const double Arc=29.6-St.X;
                    const double Delay=FilmTime-.274*Arc;
                    const double Teeth=.48+.29*FMath::Cos(Delay*4.13+Seed)+.22*FMath::Cos(Delay*9.29-Seed);
                    const double Approach=FMath::Clamp(Ahead*St.Slip+FMath::Max(.0,(Flow.Through|Beam)*Side)*.094,.0,8.5);
                    const double Head=Approach*Approach/(2.*Gravity);
                    const double Runup=FMath::Clamp(.071+.31*Head+.23*Slap+.044*Ahead,.045,1.38);
                    const double Rise=Wet*Load*Runup*(.7+.52*Teeth)*(Lane?.83:1.);
                    const FVector Out=(Beam*Side+Axis*(St.Slip*1.23-.26)).GetSafeNormal();
                    const double Tail=1.-FMath::SmoothStep(5.4,17.43,Arc);
                    const double Width=(.35+.17*Ahead+.87*Rise)*(1.+.88*FMath::SmoothStep(.2,7.2,Arc))*(Lane?.68:1.);
                    Strip.Station(At,Out*Width,Rise,Teeth,.34*Arc-FilmTime,Load*Wet*Tail*(.71+.29*Teeth),Seed);
                }
                ++FX.Stats.BowRoll;
            }
        }
    }

    // Brief outward pressure along the wet side of the accepted hull. The
    // instantaneous splash has already separated. This low roll is attached
    // only while the pontoon is still cutting the free surface.
    void BankRoll(FHarbourFX& FX,const FTideStage& Stage,const FSounding& S,const FView& Eye)
    {
        if(!Stage.Boat.Frame || !FX.Valid)return;
        const auto& Hull=Stage.Boat.Frame->GetComponentTransform();
        if(!Eye.Visible(Hull.GetLocation()*.01,36.))return;
        const FVector Fore=Hull.GetRotation().GetForwardVector().GetSafeNormal2D();
        for(int32 I=0;I<2;++I){
            const auto& Pulse=FX.FerrySide[I];
            const double Age=Pulse.Age(FX.Now);
            if(Pulse.Envelope(Age)<.015)continue;
            const double Sign=I?1.:-1.;
            const FVector Out=(FVector::UpVector^Fore)*Sign;
            const double Blend=FMath::SmoothStep(-23.,17.,Pulse.X);
            const auto& Aft=FX.FerryWater[2+I];
            const auto& Side=FX.FerryWater[4+I];
            const auto& Bow=FX.FerryWater[I];
            const FVector Relative=FMath::Lerp(FMath::Lerp(Aft.Through,Side.Through,Blend),Bow.Through,
                FMath::SmoothStep(17.,28.3,Pulse.X));
            const double Force=Pulse.Pressure(Age,Relative|Out,-Relative.Z);
            if(Force<.015)continue;
            const double Axial=FMath::Clamp(Relative|Fore,-14.,14.);
            const double AxisX=Pulse.X-Age*Axial*.27;
            const double Span=4.1+Age*9.92;
            const double Seed=Sign*8.7+Pulse.Time*.451;
            const double Low=FMath::Max(-28.86,AxisX-Span);
            const double High=FMath::Min(29.49,AxisX+Span);
            const int32 Samples=FX.Quality==0?6:10;
            FContactRoll Strip(FX.Film,Eye,S);
            for(int32 K=0;K<=Samples;++K){
                const double U=double(K)/Samples;
                const double X=FMath::Lerp(Low,High,U);
                const double D=(X-AxisX)/Span;
                const double End=FMath::SmoothStep(.0,.17,FMath::Min(U,1.-U));
                const double Taper=FMath::SmoothStep(19.5,30.,X);
                const double Half=2.64-.97*Taper-1.66*FMath::SmoothStep(27.,29.6,X);
                FVector Point=Hull.TransformPosition(FVector(X,(8.22+Half)*Sign,.0)*100.)*.01;
                const double Z=OceanState::Height(S,Point);
                const double Draft=Z-Point.Z;
                const double Wet=FMath::SmoothStep(-2.83,-1.42,Draft)*(1.-FMath::SmoothStep(2.63,4.01,Draft));
                Point+=Out*(.087*FMath::Clamp(Draft,-2.,2.));
                Point.Z=Z;
                const double Tooth=.51+.27*FMath::Sin(.93*X+Seed-Age*6.12)+.19*FMath::Cos(1.26*X-Seed+Age*3.71);
                const double Crest=Force*Wet*End*FMath::Max(.0,1.-D*D);
                const FVector Slip=(Out+Fore*(.79*Taper+D*.36-.037*Axial)).GetSafeNormal();
                const double Rise=FMath::Min(1.18,Crest*(.63+.49*Tooth));
                Strip.Station(Point,Slip*(.52+2.26*Rise+Age*.74),Rise,Tooth,.28*X-Age*1.93,
                              .72*Crest*(.71+.24*Tooth),Seed);
            }
        }
    }
    void ShinRoll(FHarbourFX& FX,const FSounding& Sea,const FSounding& Crew,const FView& Eye)
    {
        const auto& Rig=Crew.Physics.Machine;
        const auto& Hydro=Crew.Physics.MechWater;
        const int32 Id=Crew.FrameId;
        if(Id<0 || Id>=3 || Hydro.Count<10)return;
        // The submerged part and its speed are given by the solver. Centre
        // and footprint follow the actual shin angle, with two independently
        // moving flanks and a completely open aft side.
        for(int32 Side=0;Side<2;++Side){
            const auto& Load=Hydro.Sample[8+Side];
            if(Load.Part!=8+Side || Load.Wet<.002f || Load.Wet>.993f)continue;
            const FVector A=Rig.Ankle[Side].GetLocation(),B=Rig.Tibia[Side].GetLocation();
            const auto& Rot=Rig.Tibia[Side].GetRotation();
            const FVector Axis=Rot.GetForwardVector().GetSafeNormal2D(1.e-5,Crew.Forward());
            const FVector Beam=Vertical^Axis;
            const double Speed=Load.Relative.Size2D();
            const double Wetting=FMath::Clamp(double(Load.Flux)/625.,.0,1.35);
            const double Busy=FMath::SmoothStep(.82,5.26,Speed+Wetting*2.1);
            if(Busy<.043 || !Eye.Visible(Load.At,27.))continue;
            const double Lift=FMath::Clamp(Load.Surface-A.Z,-3.,24.);
            const FVector Centre=FMath::Lerp(A,B,FMath::Clamp(Lift/FMath::Max(3.,B.Z-A.Z),.0,1.));
            const double Flux=FMath::Abs(double(Load.Flux));
            const double Taper=FMath::Clamp(.88-.31*double(Load.Wet),.53,.88);
            const FVector Origin=Centre+(Load.At-FMath::Lerp(A,B,.58))*FVector(.57,.57,.0);
            const double Length=(Id==1?9.:Id==2?7.:8.2)*Taper;
            const double Width=(Id==1?7.9:Id==2?5.7:6.2)*Taper;
            const FVector Hero=Load.Relative.GetSafeNormal2D(1.e-5,Axis);
            const FVector Across=Vertical^Hero;
            const double Seed=7.14+Id*6.44+Side*2.65;
            const int32 TrackIndex=FirstTool+Id*ToolStride+1+4*Side;
            const double Slide=FX.Tracks.IsValidIndex(TrackIndex)?FX.Tracks[TrackIndex].Travelled:0.;
            const double Phase=FX.Now*1.59+.15*Slide;
            // A close shin can fill half of the screen. At 21 stations the
            // former 18-radian ripple alternated at the grid's Nyquist limit,
            // producing triangular foam crests in the ice channel.
            const double NearFade=1.-FMath::SmoothStep(58.,185.,Eye.Depth(Origin));
            const int32 Count=FX.Quality==0?17:FX.Quality==1?28:46;
            const double Ridge=FX.Quality==0?0.:FX.Quality==1?.061*NearFade:.121*NearFade;
            const double Drive=FMath::Clamp(.083*Speed+Flux/(Flux+518.)*.73,.0,1.54);
            const auto& Foot=FX.Running[Id];
            const bool Running=FX.StrideFX && FX.Now==Foot.Stamp && !Foot.Recovery;
            const double Brace=Running?Foot.Plant[Side]:0.;
            const double Surge=Running?FMath::Clamp(.78*Foot.Load+.53*Foot.Check+.41*Brace,.0,1.37):0.;
            const double Sheet=Surge*FMath::SmoothStep(5.,32.,Speed+Wetting*5.6);
            FContactRoll Strip(FX.Film,Eye,Sea);
            for(int32 I=0;I<=Count;++I){
                const double U=double(I)/Count;
                const double Angle=(U-.5)*3.69;
                const FVector Heading=Hero*FMath::Cos(Angle)+Across*FMath::Sin(Angle);
                const double X=Heading|Axis,Y=Heading|Beam;
                const double Support=1./FMath::Sqrt(FMath::Square(X/Length)+FMath::Square(Y/Width));
                const double Teeth=.49+.293*FMath::Cos(Angle*5.21+Phase+Seed)+
                    Ridge*FMath::Sin(Angle*12.27-Phase*1.73+Seed*.31);
                FVector At=Origin+Heading*(Support*.91);
                const double Height=OceanState::Height(Sea,At);
                const double Wet=FMath::SmoothStep(-1.4,1.84,Height-A.Z)*(1.-FMath::SmoothStep(-2.,2.2,Height-B.Z));
                At.Z=Height;
                const double Ends=FMath::SmoothStep(.0,.23,FMath::Min(U,1.-U));
                // A running leg piles up the leading quadrant first. The
                // front splits around the shin and sheds into the lee.
                const double Front=FMath::Max(.0,Heading|Hero);
                const double Shoulder=Sheet*(.31+.69*FMath::Sqrt(Front));
                const double Head=Shoulder*(Id==1?1.99:Id==2?1.19:1.61);
                const double Rise=(.13+.91*Drive+Head)*(.73+.54*Teeth)*Ends*Wet*Busy;
                const FVector Sweep=(Heading-Hero*((.26+.26*Shoulder)*FMath::Abs(Y))).GetSafeNormal();
                Strip.Station(At,Sweep*(1.23+2.6*Drive+Shoulder*(Id==1?3.38:2.28)),Rise,Teeth,U*7.34+Phase*.23,
                             Ends*Wet*Busy*(.74+.26*Teeth+.16*Shoulder),Seed);
            }
            ++FX.Stats.ShinRoll;
        }
    }
    void HammerRoll(FHarbourFX& FX,const FSounding& Sea,const FView& Eye)
    {
        const auto& H=FX.TowHammer;
        if(!FX.StrideFX || H.Stamp!=FX.Now || !H.Roll || !Eye.Visible(H.Centre,12.))return;
        const double Height=FMath::Clamp(H.Rise*1.67,.0,1.47);
        const double Weight=FMath::SmoothStep(.01,.47,H.Rise);
        const double Advance=.83+1.32*Weight;
        const FVector Across=Vertical^H.Axis;
        const int32 Count=FX.Quality==2?17:11;
        FContactRoll Roll(FX.Film,Eye,Sea);
        for(int32 I=0;I<=Count;++I){
            const double T=double(I)/Count;
            const double Angle=(T-.5)*3.71;
            const double Sine=FMath::Sin(Angle),Cosine=FMath::Cos(Angle);
            const double Tooth=.59+.19*FMath::Sin(T*11.8+FX.Now*7.3)+.14*FMath::Cos(T*20.1-FX.Now*5.91);
            const double Edge=FMath::SmoothStep(.0,.25,FMath::Min(T,1.-T));
            FVector P=H.Centre+Across*(H.Width*Sine)+H.Axis*(Advance*Cosine);
            P.Z=OceanState::Height(Sea,P);
            const FVector Push=(H.Axis*(Cosine-.18)+Across*Sine).GetSafeNormal(1.e-6,H.Axis);
            Roll.Station(P,Push*(1.51+1.74*Weight),Height*Edge*(.75+.41*Tooth),
                Tooth,T*4.1+.83*FX.Now,Edge*Weight*(.55+.23*Tooth),1.31);
        }
    }
    // The denser, slower foot of an ejected lobe runs out along the skin
    // of the sea. The lip always follows the local wave trough and falls
    // back long before the highest droplets. Independent pressure notches
    // leave open water between lobes, rather than a circular shock decal.
    void SpillFoot(FHarbourFX& FX,const FSounding& S,const FView& Eye,const UndertowFX::FJet& G,double Time)
    {
        const bool Weapon=G.Mode==ETransfer::Cleave || G.Mode==ETransfer::Pile;
        const double Scale=FMath::Clamp(G.Weight,.48,1.47);
        const bool Running=G.Mode==ETransfer::Stride;
        const double Life=(Running?.78:Weapon?1.24:1.65)+.51*Scale+.08*G.Curl;
        if(Time>=Life || Time<.017 || (FX.Quality==0 && G.Seed>24.))return;
        const double Age=Time/Life;
        const double Fade=FMath::SmoothStep(.0,.16,Age)*(1.-FMath::SmoothStep(.34,1.,Age));
        const FVector Flow=G.Velocity.GetSafeNormal2D(1.e-6,FVector::ForwardVector);
        const FVector Side=Vertical^Flow;
        const double Energy=FMath::Clamp(.041*G.Velocity.Z+.018*G.Velocity.Size2D(),.31,1.43);
        const double Speed=FMath::Clamp(G.Velocity.Size2D()*.56,4.3,13.6);
        const double Run=Speed*Time*(.91-.21*Age);
        const FVector Place=G.Origin+Flow*Run+G.Wind*(Time*.31);
        const double Width=G.Radius*(1.16+.89*Age)+.19*Run;
        if(!Eye.Visible(Place,Width+4.) || !OverSea(Place))return;
        // The displacement field already carries the bulk of the wave.
        // Keep a low, rounded and irregular aerated lip on its upper face.
        // Sample the envelope above its highest spatial frequency: with four
        // samples the ribs used to alias into identical triangular teeth.
        const int32 N=Running?(FX.Quality==0?5:8):FX.Quality==0?7:FX.Quality>1?11:9;
        const double Scatter=.5+.5*FMath::Cos(5.173*G.Seed);
        const double Crown=(Running?.80:Weapon?.72:.47)*(.62+.38*Scatter);
        const double Veil=Running?.481:Weapon?.474:G.Mode==ETransfer::Ram?.418:.307;
        const double ArcWidth=Width*(1.27+.24*Scatter);
        const double Shoulder=G.Curl*.23+.17*FMath::Sin(G.Seed*2.73);
        FContactRoll Roll(FX.Film,Eye,S);
        for(int32 I=0;I<=N;++I){
            const double U=double(I)/N,Slope=2.*U-1.;
            const double Shift=Slope+Shoulder*(1.-Slope*Slope);
            const double Arch=FMath::Max(.0,1.-Shift*Shift);
            const double Edge=Arch*Arch;
            const double Seed=G.Seed+Slope*2.17-Age*3.52;
            const double Tooth=.5+.196*FMath::Sin(Seed)+.121*FMath::Sin(Seed*1.76);
            const double Cap=(1.05+.7*Energy+.54*G.Radius)*Energy*Fade*Crown;
            const double Height=Edge*Cap*(.69+.49*Tooth);
            const double Offset=Slope*(.38*G.Curl-.59*Slope)+.26*Tooth;
            FVector Foot=Place+Side*(ArcWidth*Slope)+Flow*(Width*Offset);
            Foot.Z=OceanState::Height(S,Foot);
            const FVector Lip=(Flow+Side*(Slope*.39+G.Curl*.13)).GetSafeNormal();
            const double Air=Veil*Edge*Fade*(.68+.36*Tooth);
            Roll.Station(Foot,Lip*(1.12+.85*G.Radius+Height*.82),Height,Tooth,
                (2.63+.54*Scatter)*U-Age*1.23,Air,G.Seed);
            FX.Stats.FootRise=FMath::Max(FX.Stats.FootRise,Height);
        }
        ++FX.Stats.FootDraw;
    }
    // A finite release drives each folded ribbon. Rear filaments leave the
    // water later and slower. The front follows the same arc used for drops,
    // collapse and return mist, even after the emitter has left the scene.
    void DrawSpill(FHarbourFX& FX,const FSounding& S,const FView& Eye,const UndertowFX::FJet& G)
    {
        const double Time=FX.Now-G.Born-G.Delay;
        if(Time<=0. || G.Returned || Time>G.Life)return;
        SpillFoot(FX,S,Eye,G,Time);
        const FVector Head=UndertowSpill::Along(G,Time);
        const double Depth=Eye.Depth(Head);
        const double Bound=(G.Tail+.22)*G.Velocity.Size()+G.Radius*3.12;
        if(!Eye.Visible(Head,Bound) || !OverSea(Head))return;
        const double Crest=FMath::SmoothStep(.0,.17,Time);
        const double Split=FMath::SmoothStep(.31,1.48,Time);
        const double Age=Sat(Time/G.Life);
        const double Far=FMath::SmoothStep(42.,177.,Depth);
        const double Tail=FMath::Min(Time,G.Tail+.123*Split);
        const double Rate=FMath::SmoothStep(.018,.11,Time)*(1.-FMath::SmoothStep(.64,.98,Age))*UndertowWake::FilmFade(Depth);
        if(Rate<.004)return;
        // Decreasing cohesion, not a flat opaque wave. Roll across the short
        // axis and drop opacity sharply at both outer edges of the cross section.
        auto& M=FX.Film;
        const int32 Count=G.Mode==ETransfer::Stride?(FX.Quality==0?5:8):
            FX.Quality==0?6:FX.Quality==1?9:11;
        const FVector Root=UndertowSpill::Along(G,Time-Tail);
        const double Floor=OceanState::Height(S,Root);
        const double End=OceanState::Height(S,Head);
        const double Bias=G.Seed*.17+G.Curl;
        const double Bright=.94+.094*Far;
        const double Unravel=FMath::SmoothStep(.52+.13*G.Curl,1.71+.23*G.Curl,Time);
        bool Connect=false;
        uint32 Prev=0;
        for(int32 I=0;I<=Count;++I){
            const double U=double(I)/Count,Back=1.-U;
            const double Arc=Time-Back*Tail;
            const double Whip=FMath::Sin(13.27*U+Bias);
            const double Rim=FMath::Cos(22.13*U-G.Seed);
            const double Shoulder=FMath::Sin(PI*U);
            const UndertowWash::FArcTime Step(Arc,G.Drag);
            const FVector Speed=G.Velocity*(1.-.29*Back)+G.Slip*(Back*(G.Curl*1.32+.61*Whip));
            const FVector Base=G.Origin+G.Slip*(G.Radius*G.Curl*Back*.39);
            const FVector Pos=UndertowWash::Position(Base,Speed,G.Wind,Step);
            const FVector Axis=UndertowWash::Tangent(Speed,G.Wind,Step).GetSafeNormal(1.e-6,Vertical);
            const FVector Roll=(Axis^G.Slip).GetSafeNormal(1.e-6,Vertical);
            const double Elev=Pos.Z-FMath::Lerp(Floor,End,U);
            const double D=Eye.Depth(Pos);
            if(Elev<-.41 || D<G.Radius+.47 || !OverSea(Pos)){Connect=false;continue;}
            const double Contact=FMath::SmoothStep(-.22,.43,Elev);
            const double Near=FMath::SmoothStep(G.Radius+.69,G.Radius*1.76+2.49,D);
            const double Width=G.Radius*(.18+.91*Shoulder)*(.93+.19*Whip+.11*Rim)
                *(.71+.29*Crest)*(.97+.21*Split);
            const double Knot=FMath::SmoothStep(-.13,.68,.61*Whip+.39*Rim);
            const double Weave=FMath::Lerp(1.,.118+.47*Knot,Unravel);
            const double Density=Rate*Contact*Near*Shoulder*(.68+.23*Far)*(.89+.13*Rim)*Weave;
            const double Bend=G.Curl*(U-.24)+.33*Whip;
            const double Fold=.24*G.Curl+.14*Rim;
            const uint32 First=M.ProcVertexBuffer.Num();
            for(int32 J=0;J<=4;++J){
                const double V=.25*J,X=2.*V-1.;
                const double Mass=1.-X*X;
                const FVector P=Pos+G.Slip*(Width*X)+Roll*(Width*(Mass*Fold+X*Bend));
                const double Cover=Density*Mass*(1.-.43*Split);
                const double Light=.74+.17*U+.14*Shoulder-.15*X*Fold+.06*Whip;
                const FColor Tone=Eye.Spray(Light,Cover,Bright);
                Vertex(M,P,Tone,U*(1.83+.83*Split)+Bias,V,G.Seed,3.,.09+.72*Age,.91+.14*U);
                if(J && Connect)Pair(M,Prev+J-1,First+J-1);
            }
            Prev=First;
            Connect=true;
        }
        // A handful of short, ballistic streaks retain their angular width
        // at combat range. Each has a distinct launch time and landing point.
        const int32 Filaments=FX.Quality==0?3:7;
        for(int32 I=0;I<Filaments;++I){
            const double Seed=G.Seed+2.399963*I;
            const double Offset=FMath::Sin(Seed);
            const double Phase=.5+.5*FMath::Cos(Seed*4.13);
            const double Arc=Time-Phase*G.Tail*.78;
            if(Arc<.017)continue;
            const UndertowWash::FArcTime Step(Arc,G.Drag+.074*Phase);
            const FVector Speed=G.Velocity*(1.08-.26*Phase)+G.Slip*(Offset*1.79);
            const FVector P=UndertowWash::Position(G.Origin+G.Slip*(Offset*.53*G.Radius),Speed,G.Wind,Step);
            const double D=Eye.Depth(P);
            if(D<1.62 || P.Z<End-.62 || !OverSea(P))continue;
            const double H=P.Z-OceanState::Height(S,P);
            if(H<.04)continue;
            const FVector V=UndertowWash::Tangent(Speed,G.Wind,Step);
            const FVector Axis=V.GetSafeNormal(1.e-6,Vertical);
            // An expanding handful of drops at different distances replaces
            // long, identical dash silhouettes when the arc turns downward.
            const double R=FMath::Min(.00116*D,FMath::Clamp(.047*G.Radius+.024*Phase+D*.00024,.047,.179));
            const double Span=FMath::Min(D*.00383,R*.83+V.Size()*(.0053+.0061*Phase));
            const double Alpha=Rate*(.47+.28*Far)*FMath::SmoothStep(1.68,5.71,D)*FMath::SmoothStep(.0,.34,H);
            const FVector Across=Eye.Across(P,Axis);
            Quad(FX.Fume,P,Across*R,Axis*FMath::Min(H+.024,Span),Eye.Spray(.95,Alpha,Bright),Seed,1.,Age);
            if(FX.Quality>0 && Split>.02 && R/D>.00043 && H>.47){
                const double Near=FMath::SmoothStep(.00038,.00112,R/D);
                const int32 CountDrops=FX.Quality==2?3:1;
                for(int32 J=0;J<CountDrops;++J){
                    const double Phi=Seed+J*2.4;
                    const double Lateral=FMath::Sin(Phi);
                    const double Shift=FMath::Cos(2.8*Phi);
                    const FVector At=P+G.Slip*(Split*Lateral*(.29+.29*Phase))-
                        Axis*(Split*(.47+.39*Shift))+Vertical*(Split*.27*Lateral);
                    if(At.Z<P.Z-H+.08 || Eye.Depth(At)<.91)continue;
                    const double Width=R*(.56+.21*Shift);
                    const double Length=FMath::Min(At.Z-P.Z+H,Span*(.48+.19*Lateral));
                    const double Cover=Alpha*Near*(.52+.19*Phase)*Split;
                    Quad(FX.Fume,At,Across*Width,Axis*Length,Eye.Spray(.86,Cover,Bright),Phi,1.,Age);
                }
            }
        }
        ++FX.Stats.JetDraw;
    }
    void Curtain(FHarbourFX& FX,const FSounding& S,const FView& Eye,const FBreaker& B)
    {
        using namespace UndertowWash;
        const double T=FMath::Max(.016,B.Age),Age=Sat(T/B.Life);
        const FArcTime Flight(T,Resistance(B.Wash));
        const double Drift=B.Speed*Flight.Travel;
        const double Size=B.Radius+Drift;
        const FVector Motion=B.Carry*Flight.Travel;
        const FVector Advection=FX.Air*.22;
        if(!Eye.Visible(B.Origin+Motion*.65,Size+B.Rise*T+6.))return;
        const double Depth=FMath::Max(1.,Eye.Depth(B.Origin));
        const double Detail=FMath::Clamp((.71+.18*FX.Quality)*111./Depth,.41,1.24);
        const int32 Columns=FMath::Clamp(FMath::RoundToInt32((7.+B.Span*(2.1+Size*.17))*Detail),6,FX.Quality==0?18:36);
        const int32 Rows=Detail>.85?8:Detail>.57?6:4;
        const double Fade=(1.-FMath::SmoothStep(.47,1.,Age))*FMath::SmoothStep(.0,.098,T)*UndertowWake::FilmFade(Depth);
        const bool Hollow=B.Wash==EWash::Cavitate || B.Wash==EWash::Pressure;
        const bool Slide=B.Wash==EWash::Slide || B.Wash==EWash::Bow;
        // Normalized section from the trough, through the incurved root,
        // over the breaking crest, then back under its lip.
        constexpr double Out[]={.0,.173,.244,.317,.46,.665,.881,1.012,.971};
        constexpr double Up[]={-.021,.086,.298,.553,.798,.955,1.,.932,.748};
        // Arc length per column bounds the projected size of a single
        // triangle. Veil it as the lens crosses before the near clip plane.
        const double Pitch=B.Span*FMath::Max(2.8,Size)/Columns;
        const double SafeDepth=FMath::Clamp(2.22+1.13*Pitch,2.32,6.71);
        const double TextureWidth=FMath::Max(1.,B.Span*FMath::Max(2.8,Size)*.294);
        bool Facing[2][9]{};
        const double Transmission=(Hollow?.58:Slide?.46:.51)*
            (.63+.37*FMath::SmoothStep(.09,1.,B.Strength));
        auto& M=FX.Film;
        const uint32 Base=M.ProcVertexBuffer.Num();
        for(int32 I=0;I<=Columns;++I){
            const double U=double(I)/Columns;
            const FShear L(B,U);
            const FVector Rim=Position(B.Origin+L.Launch,L.Velocity(B),Advection,Flight);
            FVector Toe=B.Origin+L.Launch+L.Radial*(Drift*(Hollow?.121:Slide?.294:.207))+Motion*.49;
            Toe.Z=OceanState::Height(S,Toe);
            const bool Water=OverSea(Toe);
            const double ToeBite=FMath::Clamp((Hollow?.38:.22)*Drift,.13,1.19);
            const double H=FMath::Max(.0,Rim.Z-Toe.Z*.37-B.Origin.Z*.63);
            const double Limit=L.Strength*Fade*FMath::SmoothStep(.031,.55,H);
            const double WaveAngle=FMath::Abs((Eye.Origin-Toe).GetSafeNormal()|L.Radial);
            const double Beacon=1.-.099*L.Radial.Y+.11*FMath::Square(1.-WaveAngle);
            const FVector Advance=(Rim-Toe)*FVector(1.,1.,0.);
            const double Shred=.68+.26*L.Tooth+.14*L.Lobe;
            const double Split=FMath::SmoothStep(.14,.57,Age)*(1.-.54*L.Tooth);
            const int32 Strip=I%2;
            FX.Stats.Height=FMath::Max(FX.Stats.Height,H);
            for(int32 J=0;J<=Rows;++J){
                constexpr int32 Medium[]={0,2,3,5,6,7,8};
                const int32 K=Rows==6?Medium[J]:J*8/Rows;
                const double V=K*.125;
                const double Peeling=FMath::SmoothStep(.42,1.,V);
                const double Curl=FMath::SmoothStep(.04,.32,Age)*(Slide?.81:1.);
                const double Width=FMath::Lerp(V*.77,Out[K],Curl)*B.Spread;
                // Curl lower downwind on a sliding shear front. The final two
                // rows return under the rim, so it has thickness from below.
                FVector At=Toe+Advance*Width+L.Cross*((.2+.13*B.Radius)*L.Lobe*Peeling);
                At.Z=Toe.Z+H*FMath::Lerp(V*.92,Up[K],Curl)-
                    ToeBite*(1.-FMath::SmoothStep(.0,.22,V))-
                    (K>6?H*(V-.75)*(.48-.25*L.Tooth)*Curl:0.);
                const double HollowShade=FMath::Square(FMath::Sin(V*UE_PI));
                const double Range=Eye.Depth(At);
                Facing[Strip][J]=Range>.48;
                const double Near=FMath::SmoothStep(.78,SafeDepth,Range);
                const double Grain=.76+.16*L.Lobe+.08*L.Tooth;
                const double Coherence=1.-Split*Peeling*.77;
                const double LaceEdge=FMath::SmoothStep(.18,.64,V)*(1.-FMath::SmoothStep(.63,.84,V));
                const double Film=Transmission*(1.-.21*HollowShade)*Grain*Coherence*(1.+.17*LaceEdge);
                const double Coverage=Water && OverSea(At)?Limit*Near*Film:0.;
                const double Density=Sat(.19+.52*Peeling+.15*L.Tooth+.06*V+.071*Shred);
                const double Shadow=Beacon*(.92-.17*HollowShade+.138*Peeling)*(K==8?.68:1.);
                if(Range<SafeDepth)++FX.Stats.ThroughLens;
                FX.Stats.Aperture=FMath::Max(FX.Stats.Aperture,Coverage);
                const FColor Tone=Eye.Spray(Density,Coverage);
                Vertex(M,At,Tone,U*TextureWidth,V,B.Seed,2.,Age,Shadow);
                if(I && J && Facing[Strip][J] && Facing[Strip][J-1] && Facing[1-Strip][J] && Facing[1-Strip][J-1]){
                    const uint32 Index=Base+I*(Rows+1)+J;
                    Pair(M,Index-Rows-2,Index-1);
                }
            }
        }
        ++FX.Stats.Sheets;
    }

    // Points are recorded at each wet edge in world coordinates. The edge can
    // turn or climb away while its previously released water continues to fall.
    void Drainage(FHarbourFX& FX,const FView& Eye,const FSounding& S)
    {
        using namespace UndertowWash;
        auto& M=FX.Film;
        int32 WaterLines=0;
        const int32 Budget=FX.Quality==0?10:FX.Quality==1?24:38;
        for(int32 Index=0;Index<FX.Tracks.Num() && WaterLines<Budget;++Index){
            const FTrack& T=FX.Tracks[Index];
            const auto& History=T.History;
            if(!T.Seen || History.Num()<2 || T.Width<.08 || FX.Now-History.Last().Born>.154)continue;
            const FVector Anchor=History.Last().Point;
            if(!Eye.Visible(Anchor,12.) || T.Width/FMath::Max(.1,Eye.Depth(Anchor))<.0011)continue;
            const double Seed=Index*7.83;
            const FVector Wide=Radial(Seed);
            const FVector Lateral=Vertical^Wide;
            const bool Pairing=T.Width>.41 && FX.Quality>0;
            for(int32 K=0;K<(Pairing?2:1);++K){
                const double Side=Pairing?(K?-.87:.87):0.;
                const FVector Axis=K==0?Wide:Lateral;
                bool Started=false;
                uint32 Prev=0;
                FVector PreviousPoint=FVector::ZeroVector;
                double PreviousTime=0.;
                const int32 Current=T.Source.Born-History.Last().Born>.0001?History.Num():History.Num()-1;
                for(int32 J=Current;J>=0;--J){
                    const auto& H=J==History.Num()?T.Source:History[J];
                    const double Delay=FX.Now-H.Born;
                    if(Delay>.41)break;
                    const double Age=Sat(Delay/.407);
                    const FArcTime Elapsed(Delay,.32);
                    const double Curl=FMath::Sin(Seed+4.4*H.Born);
                    FVector Center=Position(H.Point,H.Velocity,FX.Air*.22,Elapsed);
                    Center+=Wide*(T.Width*Side)+Lateral*(Curl*T.Width*(.27+Age));
                    const double Sea=Center.Z<5.?OceanState::Height(S,Center):0.;
                    if(Center.Z<Sea-.13)break;
                    const double Coherent=RunoffFilm::Coherence(Center.Z-Sea,T.Width);
                    const double Size=T.Width*(.82+.23*Curl)*(1.-.73*Age)*(K?.59:.83)*FMath::Sqrt(Coherent);
                    const double Dye=FMath::SmoothStep(.0,.52,Center.Z-Sea)*(1.-Age)*Coherent;
                    const double Range=Eye.Depth(Center);
                    if(Range<Size+.56){Started=false;continue;}
                    const double Alpha=.49*Dye*(J==0?.11:1.)*FMath::SmoothStep(Size+.56,Size+3.7,Range);
                    const FColor Color=Eye.Spray(.69,Alpha);
                    const uint32 First=M.ProcVertexBuffer.Num();
                    const FVector Normal=Vertical^Axis;
                    Vertex(M,Center-Axis*Size,Color,0.,Age,Seed,7.,Age,.74);
                    Vertex(M,Center+Normal*(.45*Size),Color,.52,Age,Seed,7.,Age,.94);
                    Vertex(M,Center+Axis*Size,Color,1.,Age,Seed,7.,Age,.82);
                    if(Started){
                        if(RunoffFilm::Joined(PreviousPoint,Center,PreviousTime-H.Born,T.Width)){
                            Pair(M,Prev,First);Pair(M,Prev+1,First+1);
                        }else ++FX.Stats.FilmGaps;
                    }
                    PreviousPoint=Center;
                    PreviousTime=H.Born;
                    Started=true;Prev=First;
                }
                ++WaterLines;
            }
        }
    }
    void Lace(FProcMeshSection& M,const FSounding& S,const FView& Eye,const FChurn& W,int32 Quality)
    {
        const double T=W.Age;
        const double Age=Sat(T/W.Life);
        const double R=W.Radius+W.Speed*(1.-FMath::Exp(-.74*T))/.74;
        const double Width=W.Width*(.54+1.06*Age);
        const double Fade=W.Opacity*(1.-FMath::SmoothStep(.12,1.,Age))*UndertowWake::FilmFade(Eye.Depth(W.Origin));
        if(Fade<.003)return;
        const double TextureWidth=FMath::Max(.73,W.Span*(R+.7)*.113);
        // Keep the detail of a moving patch fixed over its lifetime. The old
        // distance-dependent station count reshuffled translucent rivulets
        // each time the eye moved across an LOD threshold.
        const int32 N=FMath::Clamp(FMath::RoundToInt32(5.+W.Span*(2.42+.049*(W.Radius+W.Speed))),6,Quality==0?12:21);
        if(W.Turbulent){
            const UndertowWake::FFrothPatch Break(W.Origin,W.Axis,W.Drift,W.Radius,W.Width,W.Span,W.Speed,T,Age,W.Seed);
            if(!Eye.Visible(Break.Centre,1.43*(R+Width)+2.))return;
            const uint32 Start=M.ProcVertexBuffer.Num();
            for(int32 I=0;I<=N;++I){
                const double U=double(I)/N;
                const auto Bank=Break.Sample(U);
                for(int32 J=0;J<3;++J){
                    const double V=.5*J;
                    FVector At=Bank.Rail+Bank.HalfWidth*(2.*V-1.);
                    At.Z=OceanState::Height(S,At)+(J==1?Bank.Height:.009);
                    const double Near=FMath::SmoothStep(1.1,4.42,Eye.Depth(At));
                    const double Cover=OverSea(At)?Bank.Density*Fade*Near*(J==1?.768:.039):0.;
                    Vertex(M,At,Eye.Spray(.67+.15*V,Cover),U*TextureWidth,V,W.Seed,3.,Age);
                    if(I && J){
                        const uint32 Index=Start+3*I+J;
                        Pair(M,Index-4,Index-1);
                    }
                }
            }
            return;
        }
        if(!Eye.Visible(W.Origin,R+Width+2.))return;
        const double Heading=FMath::Atan2(W.Axis.Y,W.Axis.X);
        const uint32 Base=M.ProcVertexBuffer.Num();
        for(int32 I=0;I<=N;++I){
            const double U=double(I)/N;
            const double A=Heading+(U-.5)*W.Span;
            const FVector D=Radial(A);
            const double Edge=FMath::SmoothStep(0.,.167,FMath::Min(U,1.-U));
            const double Offset=.19*FMath::Cos(A*4.26+W.Seed)+.11*FMath::Sin(A*11.-W.Seed*.31);
            for(int32 J=0;J<3;++J){
                const double V=J*.5;
                FVector At=W.Origin+D*(R+Width*(V*1.87-.98+Offset)) + W.Axis*(.21*W.Speed*T);
                const double Elevation=OceanState::Height(S,At);
                At.Z=Elevation+(J==1?.19+.15*FMath::Exp(-Age*4.):.017);
                const double A0=OverSea(At)?Edge*Fade*(J==1?1.:.08):0.;
                const double Near=FMath::SmoothStep(.92,4.19,Eye.Depth(At));
                Vertex(M,At,Eye.Spray(.71+.16*V,A0*.82*Near),U*TextureWidth,V,W.Seed,3.,Age);
                if(I && J){
                    const uint32 Index=Base+3*I+J;
                    Pair(M,Index-4,Index-1);
                }
            }
        }
    }
    void Facet(FProcMeshSection& Mesh,FVector Center,FVector A,FVector B,FVector C,FColor Color,double Metal,double Rough,double Heat)
    {
        FVector N=((B-A)^(C-A)).GetSafeNormal(1.e-8,Vertical);
        if((N|(A-Center))<0.){Swap(A,B);N=-N;}
        const FVector U=(B-A).GetSafeNormal(1.e-8,FVector::ForwardVector);
        const uint32 Offset=Mesh.ProcVertexBuffer.Num();
        for(FVector P:{A,C,B}){
            auto& Vertex0=Mesh.ProcVertexBuffer.AddDefaulted_GetRef();
            Vertex0.Position=P*100.;
            Vertex0.Color=Color;
            Vertex0.Normal=N;
            Vertex0.Tangent=FProcMeshTangent(U,false);
            Vertex0.UV0={Metal,Rough};Vertex0.UV1={Heat,0.};
            const FVector Local=P-Center;
            Vertex0.UV2={Local.X,Local.Y};Vertex0.UV3={Local.Z,.84};
            Mesh.SectionLocalBox+=Vertex0.Position;
        }
        Mesh.ProcIndexBuffer.Append({Offset,Offset+1,Offset+2});
    }
    void Spall(FProcMeshSection& Mesh,const FGrain& G)
    {
        const double Age=G.Time/G.Life;
        const double Size=G.Radius*(1.-FMath::SmoothStep(.83,1.,Age));
        const FQuat R=FQuat(G.Spin.GetSafeNormal(1.e-8,Vertical),G.Time*G.Spin.Size()+G.Seed)*FQuat(Vertical,G.Seed*4.);
        const FVector P=G.P;
        const bool Glass=G.Kind==EGrain::Glass;
        const bool Metal=G.Kind==EGrain::Metal;
        const bool Shell=G.Kind==EGrain::Scale;
        const double Width=Metal?.51:Glass?.7:1.;
        const double Thickness=Glass?.12:Metal?.28:Shell?.36:.83;
        const FVector U=R.GetForwardVector()*Size;
        const FVector V=R.GetRightVector()*Size*Width;
        const FVector W=R.GetUpVector()*Size*Thickness;
        const FVector Top=P+W*.73-U*.26,Bottom=P-W;
        const FVector Rim[4]={P-U*1.27-V*.24,P+V*.79-U*.24,P+U*(Metal?1.8:1.07)+V*.27,P-V*.88+U*.17};
        const double Heat=G.Heat*FMath::Exp(-G.Time*4.8);
        const FColor Color=G.Tint.ToFColor(false);
        const FColor Edge=Metal?FColor(178,165,141):Glass?FColor(179,198,209):Shell?FColor(119,102,75):FColor(89,86,82);
        for(int32 I=0;I<4;++I){
            const int32 J=(I+1)&3;
            Facet(Mesh,P,Top,Rim[I],Rim[J],I==1?Edge:Color,Metal?.84:.12,Glass?.14:.37,Heat*.13);
            Facet(Mesh,P,Bottom,Rim[J],Rim[I],I==3?Edge:Color,Metal?.76:.08,Glass?.1:.43,Heat);
        }
    }
}

void FTideStage::Hawsers(const FSounding& S)
{
    auto* Bolt=Rig.Get(TEXT("Bolt"));
    const FSteelLine& Line=S.Physics.Line;
    const FVector Begin=S.Physics.Machine.Socket;
    const FVector End=Line.Hook;
    const double Span=FVector::Distance(Begin,End);
    const bool Cover=S.Page==EWatch::Title || (S.Page==EWatch::Options && S.Back==EWatch::Title);
    // The mechanical rig already placed the accepted head. Hiding
    // the visible strand must not move a jaw still waiting at the guide.
    if(!S.Physics.Ready||!Line.UsesFitting(Begin)||S.Left!=0||S.GalleryOpen()||Cover){
        Cable->SetVisibility(false);
        LineOut=0;
        return;
    }

    const auto Head=Line.HeadPose(Begin);
    const double Nose=Bolt?FMath::Min(1.2,Span*.5):0.;
    if(Line.WireSpan(Begin)<(Line.Shoe.Set?.15:1.35)){Cable->SetVisibility(false);LineOut=0;return;}

    const TideRigging::FSweep Path(Line,Begin,Nose);
    if(Path.Length<.15){Cable->SetVisibility(false);LineOut=0;return;}
    LineOut=float(Path.Length);
    FProcMeshSection Section;
    Section.bEnableCollision=false;
    const int32 Quality=S.Opt.Quality;
    if(S.FrameId==2)TideRigging::PulseChain(Section,Path,S.Physics.PulsePhase,
        S.Physics.PulsePhase>0.f && (!Feedback.IsValid() || Feedback->Enabled),Quality);
    else TideRigging::Lay(Section,Path,FMath::Clamp(double(Line.Load),0.,1.2),S.FrameId==1,Quality);
    SurfaceFX::Push(Cable,Section);
    if(Feedback.IsValid() && Feedback->Verbose){
        const FVector Expected=Head.TransformPosition(FVector::DownVector*Nose);
        const FVector Dart=Bolt?Bolt->GetComponentLocation()*.01+Bolt->GetComponentQuat().RotateVector(FVector::DownVector)*Nose:Expected;
        UE_LOG(LogTemp,Display,TEXT("ARM_FX rig frame=%d t=%.5f length=%.4f span=%.4f mm=%.4f vertices=%d faces=%d anchor=%d phase=%.4f linked=%d slide=%.5f eye=%.5f exposed=%.5f"),
            S.FrameId,Feedback->Now,Path.Length,Span,FVector::Distance(Dart,Expected)*1000.,
            Section.ProcVertexBuffer.Num(),Section.ProcIndexBuffer.Num()/3,int32(Bolt!=nullptr),S.Physics.PulsePhase,int32(S.Linked),
            Line.Shoe.Slide,FVector::Distance(Path.P[TideRigging::Pieces],Line.Shoe.Eye),Line.WireSpan(Begin));
    }
}

namespace SurfaceFX
{
    void Particle(FHarbourFX& FX,const FView& Eye,const FGrain& G)
    {
        const FVector P=G.P;
        const double Z=Eye.Depth(P);
        if(Z<.88 || !Eye.Visible(P,4.*G.Radius+1.33))return;
        const double Age=Sat(G.Time/G.Life);
        const double Fade=(1.-FMath::SmoothStep(.52,1.,Age))*FMath::SmoothStep(1.,4.8,Z);
        FLinearColor Tint0=G.Tint;
        Tint0.A*=float(Fade);
        switch(G.Kind){
        case EGrain::Drop:
        {
            // A simulated drop represents the volume budget for a packet
            // of water. At close range a single opaque grain the size of
            // that envelope reads as flying rock. Separate its strands over
            // measured time, with small fragments lagging in air.
            const double Speed=G.V.Size();
            const double Width=G.Radius*(1.-.34*Age);
            const double Angular=Width/Z;
            if(Angular<.000224 || Fade<.012)break;
            const FVector Axis=G.V.GetSafeNormal(1.e-8,-Vertical);
            const FVector Across=Eye.Across(P,Axis);
            const FVector Wide=(Axis^Vertical).GetSafeNormal(1.e-6,FVector::ForwardVector);
            const FVector Deep=Axis^Wide;
            const double Shear=FMath::SmoothStep(.0,.31,G.Time);
            const double Fine=FMath::SmoothStep(.00071,.0032,Angular);
            const double Radius=Width*FMath::Lerp(.814,.347,Fine);
            const double Span=FMath::Min(Z*.009,FMath::Clamp(Radius*.93+Speed*.0049,.021,.321));
            const double Twinkle=FMath::Cos(G.Seed+G.Time*7.);
            const double Glint=.91+.14*Twinkle+.08*FMath::Abs(Axis.Y);
            if(Radius/Z<.000831 || FX.Quality==0){
                const FColor Color=Eye.Spray(.93,Tint0.A*.73,Glint);
                Quad(FX.Fume,P,Across*Radius,Axis*Span,Color,G.Seed,1.,Age,Glint);
                break;
            }

            auto& M=FX.Fume;
            const FVector Sight=(Eye.Origin-P).GetSafeNormal();
            const FVector Lit=(Sight+FVector(.39,-.34,.85)).GetSafeNormal();
            const uint32 Rear=M.ProcVertexBuffer.Num();
            const FColor Aqua=Eye.Spray(.38,Tint0.A*.19);
            const double Core=FMath::Min(Radius,Z*.00223);
            const FVector Tail=P-Axis*(1.38*Span)+Wide*(Twinkle*Core*.21);
            Vertex(M,Tail,Aqua,.5,.0,G.Seed,1.,Age,.64);
            Vertex(M,P+Axis*(.82*Span),Aqua,.5,1.,G.Seed,1.,Age,.88);
            const uint32 Nose=Rear+1;
            constexpr int32 Sides=7;
            for(int32 K=0;K<Sides;++K){
                const double Angle=G.Seed+K*(UE_TWO_PI/Sides);
                const FVector N=Wide*FMath::Cos(Angle)+Deep*FMath::Sin(Angle);
                const double Edge=1.-FMath::Abs(N|Sight);
                const double Spark=FMath::Square(FMath::Square(FMath::Max(.0,N|Lit)));
                const double Wet=.71+.31*Edge+.19*N.Z+.32*Spark;
                const double R=Core*(.97+.117*FMath::Cos(G.Seed+K*.77));
                const FColor C=Eye.Spray(.58+.31*Edge+.34*Spark,Tint0.A*(.23+.15*Edge+.24*Spark),Wet);
                Vertex(M,P+N*R+Axis*.19*Span,C,.5+.36*(N|Across),.64,G.Seed,1.,Age,Wet);
                const uint32 A=Rear+2+K,B=Rear+2+(K+1)%Sides;
                M.ProcIndexBuffer.Append({Rear,A,B,Nose,B,A});
            }
            // Only optically resolved packets get satellites. Their relative
            // drift uses the world-space wind and loss of forward velocity.
            const int32 Satellites=Angular>.00157 && M.ProcVertexBuffer.Num()<21500?
                (Angular>.0046 && FX.Quality>1?4:2):0;
            const FVector Slip=(FX.Air*.41-G.V).GetClampedToMaxSize(24.)*(.031*Shear);
            for(int32 J=0;J<Satellites;++J){
                const double Phase=G.Seed*2.38+2.39996323*J;
                const double Scale=FMath::Frac(.73*G.Seed+.618033989*J);
                const FVector Delta=Wide*FMath::Cos(Phase)+Deep*FMath::Sin(Phase);
                const FVector Rest=Delta*(Width*(.51+Scale*.64)*(.39+1.64*Shear));
                const FVector Position=P+Rest+Slip*(.36+.73*Scale);
                const double R=FMath::Min(Z*.00097,Width*(.077+.169*Scale));
                if(R/Z<.000168 || Eye.Depth(Position)<.76)continue;
                const double Half=FMath::Min(Z*.0047,R+Span*(.137+.247*Scale));
                const FVector Flow=(Axis+Delta*(.12+.16*Scale)).GetSafeNormal(1.e-7,Axis);
                const double Veil=Tint0.A*(.41+.28*Scale)*FMath::SmoothStep(.016,.147,G.Time);
                Quad(M,Position,Eye.Across(Position,Flow)*R,Flow*Half,Eye.Spray(.91,Veil,Glint+.13*Scale),Phase,1.,Age,Glint);
            }
            break;
        }
        case EGrain::Brine:
        {
            // Sea spray entrains air but settles through it. Resolve the
            // wisps along the shear rather than as round steam clouds.
            const double Radius=G.Radius*(.71+1.84*Age);
            if(Z<Radius*1.32)break;
            const FVector Drift=(G.V*.77+FX.Air*.18-Vertical*Age*2.27).GetSafeNormal(1.e-6,-Vertical);
            const FVector Across=Eye.Across(P,Drift);
            const FVector Flow=(Across^(P-Eye.Origin)).GetSafeNormal(1.e-6,-Vertical);
            const double Soft=FMath::SmoothStep(1.34,4.88,Z/Radius);
            const double A=Tint0.A*Soft*FMath::SmoothStep(.0,.112,Age)*(1.-Age*.47);
            const double Sign=FMath::Cos(G.Seed*2.);
            const double Span=Radius*(1.22+1.07*Age);
            Quad(FX.Fume,P,Across*(Radius*.83),Flow*Span,Eye.Spray(.87,A*.86),G.Seed,.0,Age,.84);
            if(FX.Quality>0 && Radius/Z>.0031){
                const FVector Raised=P+Across*(Sign*.62*Radius)-Flow*(Span*.51);
                Quad(FX.Fume,Raised,Across*(Radius*.46),Flow*(Span*.86)+Across*(Sign*.37*Radius),
                    Eye.Spray(.96,A*.61),G.Seed+7.14,.0,Age,.87);
            }
            ++FX.Stats.BrineDraw;
            break;
        }
        case EGrain::Vapour:
        case EGrain::Exhaust:
        {
            const double Height=G.Radius*(1.+2.6*Age);
            if(Z<Height*.89)return;
            const FVector Above=(Vertical+G.V.GetSafeNormal()*.49).GetSafeNormal();
            const FVector Right=Eye.Across(P,Above);
            const FVector Up=(Right^(P-Eye.Origin)).GetSafeNormal(1.e-8,Vertical);
            const double Roll=.24*FMath::Cos(G.Seed)+.57*Age;
            const FVector X=Right*FMath::Cos(Roll)+Up*FMath::Sin(Roll);
            const FVector Y=Up*FMath::Cos(Roll)-Right*FMath::Sin(Roll);
            const double SoftNear=FMath::SmoothStep(.91,3.47,Z/Height);
            Tint0.A*=float(FMath::SmoothStep(0.,.127,Age)*(1.-Age*.74)*SoftNear*(G.Kind==EGrain::Vapour?.87:1.));
            const FColor Colour=G.Kind==EGrain::Exhaust?Tint0.ToFColor(false):Eye.Spray(.96,Tint0.A,1.09);
            Quad(FX.Fume,P,X*(Height*1.14),Y*(Height*1.31),Colour,G.Seed,0.,Age,.86);
            break;
        }
        case EGrain::Arc:
        case EGrain::Ember:
        {
            if(G.Radius>.64){
                const double H=G.Radius*(1.-Age*.79);
                Quad(FX.Hot,P,Eye.Right*H,Eye.Up*H,Tint0.ToFColor(false),G.Heat*(1.-Age),0.);
                break;
            }
            const double Exposure=FMath::Min(G.Time+.004,.021);
            const double W=FMath::Max(Z*.00047,G.Radius*(1.-Age*.48));
            const FVector Tangent=G.V.GetSafeNormal(1.e-7,Vertical);
            const FVector Side=Eye.Across(P,Tangent);
            const FVector Span=Tangent*FMath::Min(1.43,G.V.Size()*Exposure*.5+W*1.1);
            const bool Ember=G.Kind==EGrain::Ember;
            if(Ember){
                Tint0.G*=float(1.-.53*Age);Tint0.B*=float(1.-.87*Age);
            }
            const double Heat=G.Heat*FMath::Square(1.-Age);
            Quad(FX.Hot,P-Span*.64,Side*W,Span,Tint0.ToFColor(false),Heat,1.);
            if(G.Radius>.1 && Age<.47){
                Tint0.A*=.19f;
                Quad(FX.Hot,P-Span*.68,Side*W*2.4,Span*1.24,Tint0.ToFColor(false),Heat*.54,0.);
            }
            break;
        }
        default:Spall(FX.Flake,G);break;
        }
    }

    // Air condenses on the wet bevel. Interpolate the outside bends of both
    // edges individually, leaving the gap between the sickles entirely empty.
    void Blade(FHarbourFX& FX,const FView& Eye,const FToolSpray& Source)
    {
        if(Source.Trail.Num()<2)return;
        const bool Twin=Source.Trail.Last().Double;
        const int32 Steps=Twin?5:3;
        for(int32 Lane=0;Lane<=(Twin?1:0);++Lane){
            uint32 Previous=0;
            double PreviousTime=-100.;
            for(const UndertowFX::FEdge& F:Source.Trail){
                const FVector Root=Lane?F.MateRoot:F.Root,Turn=Lane?F.MateTurn:F.Turn,Tip=Lane?F.Mate:F.Tip;
                const double Age=Sat((FX.Now-F.Born)/(Twin?.096:.124));
                if(Age>=1. || !Eye.Visible(Tip,22.))continue;
                const double Life=FMath::Square(1.-Age);
                const FVector Downwind=FX.Air*(Age*Age*.013);
                const double Fade=FMath::SmoothStep(.5,14.,Eye.Depth(Tip));
                const uint32 Start=FX.Film.ProcVertexBuffer.Num();
                for(int32 I=0;I<=Steps;++I){
                    const double U=double(I)/Steps;
                    const double T=1.-(1.-U)*(Twin?.81:1.)*(1.-Age*.77);
                    // Quadratic through the contact point at 27/42 of the span.
                    constexpr double K=27./42.;
                    const FVector Bow=Turn-FMath::Lerp(Root,Tip,K);
                    const FVector P=FMath::Lerp(Root,Tip,T)+Bow*(T*(1.-T)/(K*(1.-K)))+Downwind;
                    const double Alpha=U*Life*Fade*(Twin?.236:.194);
                    const FColor Color=Twin?Tint(.57,.76,.84,Alpha):Tint(.74,.79,.81,Alpha);
                    Vertex(FX.Film,P,Color,U,Age,.31+Lane*4.7,4.,Age);
                    if(I && F.Born-PreviousTime<.062)Pair(FX.Film,Previous+I-1,Start+I-1);
                }
                Previous=Start;PreviousTime=F.Born;
            }
        }
    }

    // Solid ordnance in the existing metallic debris section. Tapered case,
    // two crimp rings and a recessed tracer rotate with the measured tangent.
    void ShellCase(FProcMeshSection& Mesh,const FFlight& Shot,const FVector& Axis,bool Heavy)
    {
        const double Radius=Heavy?.842:.205;
        const double Length=Heavy?3.74:1.53;
        const FVector Center=Shot.At-Axis*(Length*.49);
        const FVector U=(Axis^Vertical).GetSafeNormal(1.e-6,FVector::ForwardVector);
        const FVector V=Axis^U;
        const int32 Sides=Heavy?12:7;
        constexpr double Stations[]={.0,.094,.224,.274,.754,.819,.92,.977,1.};
        constexpr double Dims[]={.18,.72,.97,1.,1.,.96,.83,.79,.55};
        FVector OldA=FVector::ZeroVector,OldB=FVector::ZeroVector;
        for(int32 Side=0;Side<Sides;++Side){
            const double A=UE_TWO_PI*Side/Sides+Shot.Elapsed*3.14,B=A+UE_TWO_PI/Sides;
            const FVector RayA=U*FMath::Cos(A)+V*FMath::Sin(A);
            const FVector RayB=U*FMath::Cos(B)+V*FMath::Sin(B);
            for(int32 J=0;J<int32(UE_ARRAY_COUNT(Stations));++J){
                const FVector Mid=Shot.At-Axis*(Length*Stations[J]);
                const FVector P=Mid+RayA*(Radius*Dims[J]),Q=Mid+RayB*(Radius*Dims[J]);
                const bool Copper=J==3 || J==5;
                const FColor Polished=Heavy?FColor(151,155,144):FColor(184,183,167);
                const FColor Skin=Copper?FColor(170,96,36):J<3?Polished:FColor(54,65,69);
                if(!J)Facet(Mesh,Center,Mid,P,Q,Polished,.84,.36,0.);
                else{
                    Facet(Mesh,Center,OldA,P,Q,Skin,.78,Copper?.3:.49,0.);
                    Facet(Mesh,Center,OldA,Q,OldB,Skin,.78,Copper?.3:.49,0.);
                }
                if(J==int32(UE_ARRAY_COUNT(Stations))-1)Facet(Mesh,Center,Mid,Q,P,FColor(225,136,52),.55,.53,Heavy?1.76:1.43);
                OldA=P;OldB=Q;
            }
        }
    }

    void Ignition(FProcMeshSection& Mesh,const FView& Eye,const FFlightTrace& Path,int32 Id,int32 Tube,double Age,double Travel)
    {
        if(Age<0. || Age>=1. || Travel<.28 || !Eye.Visible(Path.Base,14.))return;
        const bool Heavy=Id==1,Arc=Id==2;
        const FVector Along=Path.Axis;
        const FVector U=(Along^Vertical).GetSafeNormal(1.e-6,FVector::ForwardVector);
        const FVector V=Along^U;
        const FVector Origin=Path.Base;
        const double Life=FMath::Square(1.-Age);
        const double Width=(Heavy?1.66:Arc?.84:.58)*(.82+.49*Age);
        const double Reach=FMath::Min(Travel,(Heavy?8.19:Arc?12.11:4.23)*(1.-Age*.42));
        const FColor Core=Heavy?Tint(1.,.72,.35,.89*Life):Arc?Tint(.68,.79,1.,.93*Life):Tint(.64,.89,.98,.81*Life);
        const FVector Main=Along*(.5*Reach);
        Quad(Mesh,Origin+Main,Eye.Across(Origin,Along)*Width*.53,Main,Core,Heavy?6.:7.7,1.);
        const int32 Count=Heavy?7:Arc?2:4;
        for(int32 I=0;I<Count;++I){
            const double Angle=I*(UE_TWO_PI/Count)+Tube*1.391+Age*.31;
            const FVector RadialAxis=U*FMath::Cos(Angle)+V*FMath::Sin(Angle);
            const FVector Rim=Origin+RadialAxis*(Width*.32);
            const FVector Plume=Main*(.49+.27*FMath::Sin(7.988*I+Tube+Age*3.))+RadialAxis*(Width*.43);
            const FColor RimTint=Heavy?Tint(.97,.39,.11,.61*Life):Arc?Tint(.41,.46,.97,.65*Life):Tint(.22,.71,.93,.68*Life);
            Quad(Mesh,Rim+Plume,Eye.Across(Rim,Plume)*(Width*.25),Plume,RimTint,3.75,1.);
        }
    }

    void Filament(FHarbourFX& FX,const FView& Eye,const FFlightTrace& Path,int32 Id,int32 Tube)
    {
        if(Path.Points.Num()<2)return;
        const bool Heavy=Id==1,Arc=Id==2;
        const double Life=Heavy?.38:Arc?.316:.194;
        const double Finish=FX.Now-Path.Points.Last().Born;
        if(Finish>Life)return;
        double Along=0.;
        uint32 Previous=0;
        bool Started=false;
        for(int32 I=0;I<Path.Points.Num();++I){
            const auto& Mark=Path.Points[I];
            if(I)Along+=FVector::Distance(Mark.Position,Path.Points[I-1].Position);
            const double Time=FMath::Max(0.,FX.Now-Mark.Born);
            const double Age=Sat(Time/Life);
            if(Age>=1. && I+1<Path.Points.Num() && FX.Now-Path.Points[I+1].Born>Life)continue;
            const FVector Prev=I?Path.Points[I-1].Position:Mark.Position;
            const FVector Next=I+1<Path.Points.Num()?Path.Points[I+1].Position:Mark.Position;
            // Air only acts on condensation already shed by the projectile.
            // Pin the termination to the measured surface to avoid wall bleed.
            const FVector Drift=I+1==Path.Points.Num()?FVector::ZeroVector:FX.Air*(Time*Time*.25);
            const FVector P=Mark.Position+Drift;
            const FVector Across=Eye.Across(P,Next-Prev);
            const double Radius=(Heavy?.73:Arc?.27:.14)+Age*(Heavy?1.23:Arc?.67:.47);
            const double Opacity=(Heavy?.282:Arc?.437:.246)*(1.-Age)*(1.-.62*Age);
            const FColor Tint0=Heavy?Tint(.61,.53,.42,Opacity):Arc?Tint(.46,.7,.91,Opacity):Tint(.58,.76,.81,Opacity);
            const uint32 Start=FX.Fume.ProcVertexBuffer.Num();
            Vertex(FX.Fume,P-Across*Radius,Tint0,Along*.111,0.,2.14+Tube*.39,5.,Age);
            Vertex(FX.Fume,P+Across*Radius,Tint0,Along*.111,1.,2.14+Tube*.39,5.,Age);
            if(Started)Pair(FX.Fume,Previous,Start);
            Previous=Start;Started=true;
        }
    }

    void Discharge(FHarbourFX& FX,const FView& Eye,const FSounding& S)
    {
        const FMachine& M=S.Physics.Machine;
        const int32 Id=S.FrameId;
        if(Id==2 && S.Left==2 && S.Secondary>.06f && !S.Switching()){
            const FVector N=M.Bore.GetSafeNormal(1.e-8,S.Forward());
            const FVector U=FVector::VectorPlaneProject(M.Elbow[0].GetRotation().GetRightVector(),N).GetSafeNormal(1.e-6,S.Broadside());
            const FVector V=N^U;
            const double Charge=Sat(S.Secondary);
            const FColor Ion=Tint(.42,.73,.84,.29+.52*Charge);
            // Little corona discharges sit on the rail faces, not a screen-space halo.
            for(int32 Side:{-1,1}){
                const FVector Face=M.Muzzle+U*(1.17*Side);
                const double Ease=FMath::Frac(FX.Now*2.01+(Side+1.)*.193);
                const FVector Along=N*(.83+Charge*.57);
                const FVector Runner=Face-Along*(1.15+5.9*(1.-Ease));
                Quad(FX.Hot,Runner,V*.13,Along,Ion,2.78*Charge,1.);
                if(Charge>.36){
                    const double Scale=.42*(.8+.2*FMath::Cos(FX.Now*33.));
                    Quad(FX.Hot,Face,Eye.Right*Scale,Eye.Up*Scale,Ion,3.9*Charge,0.);
                }
            }
            if(Charge>.64){
                const double Tick=FMath::FloorToDouble(FX.Now*23.);
                FVector Prev=M.Muzzle-U*1.14;
                for(int32 I=1;I<=8;++I){
                    const double T=double(I)/8;
                    const double Bow=FMath::Sin(T*UE_PI);
                    const FVector P=M.Muzzle+U*(2.28*T-1.14)+(V*FMath::Sin(Tick*1.49+I*15.)*.24+N*.37)*Bow;
                    const FVector D=(P-Prev)*.5;
                    Quad(FX.Hot,Prev+D,Eye.Across(Prev,D)*.047,D*1.17,Ion,Charge*3.2,2.);
                    Prev=P;
                }
            }
        }
        const bool Arc=Id==2,Heavy=Id==1;
        for(int32 Tube=0;Tube<FMachine::Ports(Id);++Tube){
            const FFlight& Shot=S.Physics.Round(Tube);
            const FFlightTrace& Path=FX.Tools[Id].Shot[Tube];
            const FVector Mouth=M.Port(Id,Tube);
            if(!Arc && S.Left==2 && S.Secondary>.06f && !S.Switching() && Eye.Visible(Mouth,3.)){
                const double Charge=Sat(S.Secondary);
                const FVector Rib=M.Elbow[0].TransformVectorNoScale(FVector::RightVector);
                const FVector Side=M.Bore^Rib;
                // Instrument lamps are offset from the open bore, one per tube.
                for(int32 Sign:{-1,1}){
                    const FVector Foot=Mouth+Side*((Heavy?1.36:.69)*Sign)-M.Bore*.38;
                    const FVector Strip=M.Bore*((Heavy?.37:.24)*Charge);
                    const FColor Lamp=Heavy?Tint(.97,.51,.21,.81):Tint(.24,.76,.85,.72);
                    Quad(FX.Hot,Foot-Strip,Rib*(Heavy?.11:.08),Strip,Lamp,2.17*Charge,2.);
                }
            }
            if(Shot.Delay>0.)continue;
            const double Travel=FVector::Distance(Path.Base,Shot.At);
            Ignition(FX.Hot,Eye,Path,Id,Tube,(FX.Now-Path.Fired)/(Arc?.061:Heavy?.113:.074),Travel);
            Filament(FX,Eye,Path,Id,Tube);
            if(FX.Verbose && Path.Points.Num()>1 && (Shot.Flying || FX.Now-Path.Points.Last().Born<.012)){
                UE_LOG(LogTemp,Display,TEXT("ARM_FX trace frame=%d tube=%d t=%.5f span=%.4f samples=%d wet=%d active=%d tailMM=%.5f"),
                    Id,Tube,FX.Now,Travel,Path.Points.Num(),int32(Shot.Wet || Path.Submerged),int32(Shot.Flying),
                    FVector::Distance(Shot.At,Path.Points.Last().Position)*1000.);
            }
            if(!Shot.Flying || Shot.Wet || Path.Submerged || Travel<.24 || !Eye.Visible(Shot.At,26.))continue;
            const FVector Dir=Shot.Velocity.GetSafeNormal(1.e-6,Path.Axis);
            const FVector Side=Eye.Across(Shot.At,Dir);
            if(!Arc && Eye.Visible(Shot.At,4.))ShellCase(FX.Flake,Shot,Dir,Heavy);
            const double BodyLength=Arc?0.:Heavy?3.74:1.53;
            if(Travel<=BodyLength+.16)continue;
            const FVector Streak=Dir*FMath::Min(Arc?11.4:Heavy?2.69:3.58,(Travel-BodyLength)*.5);
            const FVector Start=Shot.At-Dir*BodyLength-Streak;
            if(Arc){
                Quad(FX.Hot,Start,Side*.179,Streak,Tint(.76,.89,1.,.91),8.32,1.);
                Quad(FX.Hot,Start,Side*.476,Streak,Tint(.31,.47,.93,.48),3.71,1.);
            }else if(Heavy){
                Quad(FX.Hot,Start,Side*.36,Streak,Tint(.94,.41,.09,.72),3.11,1.);
            }else{
                Quad(FX.Hot,Start,Side*.187,Streak,Tint(.48,.85,.97,.93),4.7,1.);
            }
        }
    }

    void Pressure(FHarbourFX& FX,const FSounding& WorldState,const FSounding& S,const FView& Eye,bool Pulse)
    {
        if(!Pulse&&WorldState.Hidden)return; // The orange range cue follows the tactical display.
        const bool Breach=S.Move==ELeviathan::Breach;
        if(Pulse?S.Shock<=.001f:(!Breach && S.Move!=ELeviathan::Ring))return;
        const double Age=Pulse?Sat(1.-S.Shock/1.38):double(S.MoveRatio());
        const FVector Origin=Pulse?S.Pilot:Breach?S.Mark:S.Foe;
        const double Radius=Pulse?16.+146.*Age:S.ThreatRadius();
        if(Radius<1.)return;
        const double Density=Pulse?1.-Age*.76:.34+.57*Age;
        const int32 Count=FMath::Clamp(FMath::RoundToInt32(Radius*.34),13,51);
        const double Width=Pulse?4.7-2.24*Age:1.34+.32*Age;
        const double Span=UE_TWO_PI/Count;
        for(int32 I=0;I<Count;++I){
            const double Theta=Span*I;
            if(!Eye.Visible(Origin+Radial(Theta)*Radius,Span*Radius+Width+5.))continue;
            const double Seed=FMath::Sin(Theta*9.+FX.Now*1.32);
            const double ArcLength=.45+.22*Seed;
            const uint32 First=FX.Film.ProcVertexBuffer.Num();
            for(int32 J=0;J<=7;++J){
                const double T=double(J)/7;
                const double A=Theta+(T-.5)*Span*(1.12+.08*Seed);
                const FVector Rad=Radial(A);
                const double Surge=FMath::Cos(A*34.+FX.Now*4.4)*.27+FMath::Sin(A*17.27+FX.Now)*.14;
                const double Crest=Pulse?(1.78+Surge)*Density:.2+.17*Surge;
                const FVector Base=Origin+Rad*(Radius+Surge);
                const double Shade=OverSea(Base)?Density*(.67+.24*Seed):0.;
                for(int32 K=0;K<3;++K){
                    const double X=(K-1)*Width*.72;
                    FVector P=Base+Rad*X;
                    P.Z=OceanState::Height(WorldState,P)+(K==1?Crest+.25:.06);
                    const double Alpha=Shade*(K==1?.88:.17);
                    const FColor C=Pulse?Tint(.61,.81,.87,Alpha):Tint(.88,.52,.31,Alpha);
                    Vertex(FX.Film,P,C,T*3.3,K*.5,I*.81,3.,.34);
                    if(J && K){
                        const uint32 Index=First+J*3+K;
                        Pair(FX.Film,Index-4,Index-1);
                    }
                }
                if(J!=3 || Shade<=.0)continue;
                FVector P=Base;
                P.Z=OceanState::Height(WorldState,P)+Crest+.31;
                const FColor Accent=Pulse?Tint(.34,.67,.8,Shade*.43):Tint(1.,.45,.19,Shade*.83);
                Quad(FX.Hot,P,Rad*(Pulse?.36:.58),(Vertical^Rad)*(Span*Radius*ArcLength),Accent,Pulse?.62:1.76,0.);
            }
        }
    }
}

namespace SurfaceFX
{
    double Wrap(double V,double Center,double Range)
    {
        return V-FMath::FloorToDouble((V-Center)/Range+.5)*Range;
    }
    void Weather(FHarbourFX& FX,const FView& Eye,const FSounding& S)
    {
        const bool Snow=S.Region==1,Ash=S.Region==2;
        const int32 Budget=FX.Quality==0?1340:FX.Quality==1?2770:4360;
        const int32 N=Ash?Budget/6:Snow?Budget*3/5:Budget;
        // A field translated by wind in world space. Recycle only at the
        // remote boundaries. Tilting the cockpit cannot tilt the rain.
        const double Sink=Ash?1.46:Snow?4.72:32.7;
        const FVector Fall=FX.Air*.43-FVector(0,0,Sink);
        const FVector Axis=Fall.GetSafeNormal();
        const FVector Center=Eye.Origin+Eye.Axis*54.;
        const double Scale=S.Opt.Level==2?1.21:S.Opt.Level==0?.81:1.;
        const double Time=FX.Now;
        while(FX.Rain.Num()<N){
            const double X=FX.SkyRNG.FRandRange(-119.f,119.f);
            const double Y=FX.SkyRNG.FRandRange(-119.f,119.f);
            const double Z=FX.SkyRNG.FRandRange(-91.f,91.f);
            FX.Rain.Add(FVector(X,Y,Z));
        }
        for(int32 I=0;I<N;++I){
            const double Weight=.68+.54*FMath::Frac(.618033989*I);
            const FVector Drop=FX.Rain[I]+FX.WindOffset*Weight-FVector(0,0,Sink*Time*Weight);
            const FVector P(Wrap(Drop.X,Center.X,238.),Wrap(Drop.Y,Center.Y,238.),Wrap(Drop.Z,Center.Z,182.));
            if(P.Z<-.21 || !Eye.Visible(P,1.7))continue;
            const double Distance=Eye.Depth(P);
            if(Distance<5.1 || Distance>165.)continue;
            const FVector Across=Eye.Across(P,Axis);
            const double Width=FMath::Clamp(.00048*Distance,.013,.082);
            const double Exposure=.53+.37*Weight;
            const double Contrast=(1.-FMath::SmoothStep(84.,165.,Distance))*FMath::SmoothStep(4.,16.,Distance);
            if(Snow || Ash){
                // Snow is carried in short horizontal gusts. Downwind ash
                // settles more slowly and tumbles broadside to the current.
                const double Twist=Time*(.74+Weight)+double(I)*2.345;
                const double Curl=FMath::Sin(Twist);
                const FVector Where=P+FVector(.55*Curl,1.28*FMath::Cos(.71*Twist),.87*Curl);
                const double Fade=Contrast*Weight*(.79+.19*Curl);
                const double Span=FMath::Clamp(.00076*Distance,.026,.12);
                if(Snow){
                    const FColor Ice=Tint(.81,.87,.93,.57*Fade);
                    Quad(FX.Fume,Where,Across*Span,Axis*(Span*2.87+.047)*Exposure,Ice,Weight,6.);
                }else{
                    const FColor Dust=Tint(.24,.207,.189,.55*Fade);
                    Quad(FX.Fume,Where,Across*(Span*1.27),Axis*(Span*1.67),Dust,Weight,1.);
                }
                continue;
            }
            const FColor Hue=Tint(.64,.72,.79,.25*Contrast*Scale*Weight);
            Quad(FX.Fume,P,Across*Width,Axis*(Weight*Exposure),Hue,Weight,6.);
        }
    }
}

void FHarbourFX::Draw(FTideStage& Stage,const FSounding& S)
{
    using namespace SurfaceFX;
    const FView Eye(Stage.Lens,S.Region);
    Begin(Film,3072,11600);
    Begin(Fume,5248,8320);
    Begin(Hot,1536,2304);
    Begin(Flake,1200,1200);
    for(const auto& W:Wakes)Lace(Film,S,Eye,W,Quality);
    const FHarbourActors Actors(Stage,S);
    StemRoll(*this,Stage,S,Eye);
    BankRoll(*this,Stage,S,Eye);
    HammerRoll(*this,S,Eye);
    for(const auto* Unit:Actors.Operators){
        if(Unit && Unit->Physics.Ready && Unit->Health>0.f)ShinRoll(*this,S,*Unit,Eye);
    }
    for(const auto* Body:Actors.Creatures){
        if(Body && !FHarbourActors::Submerged(*Body))Pressure(*this,S,*Body,Eye,false);
    }
    for(const auto* Unit:Actors.Operators){
        if(Unit && Unit->Health>0.f)Pressure(*this,S,*Unit,Eye,true);
    }
    for(const auto& B:Breakers)Curtain(*this,S,Eye,B);
    for(const auto& J:Jets)DrawSpill(*this,S,Eye,J);
    Drainage(*this,Eye,S);
    for(const auto* Unit:Actors.Operators){
        if(Unit && Unit->Health>0.f)Blade(*this,Eye,Tools[Unit->FrameId]);
    }
    for(const auto& G:Grains)Particle(*this,Eye,G);
    for(const auto* Unit:Actors.Operators){
        if(Unit && Unit->Physics.Ready && Unit->Health>0.f)Discharge(*this,Eye,*Unit);
    }
    Weather(*this,Eye,S);
    Push(Stage.Wake,Film);
    Push(Stage.Spray,Fume);
    Push(Stage.Sparks,Hot);
    Push(Debris,Flake);
}

void FTideStage::Effects(const FSounding& S,float Step)
{
    if(!Feedback.IsValid())return;
    Time+=Step;
    Feedback->Step(*this,S,Step);
}
