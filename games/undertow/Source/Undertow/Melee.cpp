#include "Sounding.h"

// Coordinates are metres in the ToolP rest frame. The same stations define
// the authored skins, floor supports, and the continuous inter-step probes.
namespace TideEdges
{
    struct FSection
    {
        double Along,Curve,Width,Depth;
    };
    static constexpr FSection Crescent[]={
        {.01,0.,2.44,.752},{3.,-.531,2.83,.79},{6.85,-1.019,2.63,.72},{10.51,-1.327,2.281,.661},
        {10.,-1.3,2.148,.59},{14.31,-1.663,2.161,.569},{17.7,-1.79,2.,.54},{20.49,-1.682,1.78,.509},
        {20.,-1.7,1.664,.478},{22.96,-1.581,1.517,.461},{26.,-.9,1.292,.383},{27.53,-.21,1.137,.282},
        {29.,.8,.851,.247},{30.6,2.33,.461,.16},{32.,4.,.038,.024}
    };
    static FVector Midpoint(double Along,double Curve)
    {
        return FVector(4.+1.02*FMath::Max(0.,Along-20.)/12.,-5.,-12.-Along)+FTideFrame::BladeAxis()*Curve;
    }
}

FVector FTideMelee::Lowest(int32 Frame,const FQuat& Sleeve,const FCarriage& Track)
{
    const FVector Chord=FTideFrame::BladeAxis();
    const FVector Normal=FTideFrame::BladeNormal();
    const FVector Up=FVector::UpVector;
    const FVector Vertical=Sleeve.UnrotateVector(Up);
    const FVector Edge=(Chord|Vertical)>0?-Chord:Chord;
    const FVector Outside=(Normal|Vertical)>0?-Normal:Normal;
    if(Frame==1){
        const FVector End=Vertical.Z>0?-Up:Up;
        const FVector Main=Edge*5.69+Outside*2.71+End*3.64;
        const FVector Face=Edge*6.25+Outside*2.335+End*2.985;
        return HammerOffset()+Up*Track.Third()+((Main|Vertical)<(Face|Vertical)?Main:Face);
    }
    FVector Low=FTideFrame::Blade()+Up*Track.First();
    int32 Joint=0;
    for(const auto& Row:TideEdges::Crescent){
        const double Travel=Joint<4?Track.First():Joint<8?Track.Second():Track.Third();
        const FVector P=TideEdges::Midpoint(Row.Along,Row.Curve)+Up*Travel+
            Edge*Row.Width+Outside*(Gap(Row.Along)+Row.Depth);
        if(((P-Low)|Vertical)<0.)Low=P;
        ++Joint;
    }
    return Low;
}

float FTideMelee::ImpactScale(const FSounding& Owner,const FBlow& Hit,int32 Stroke)
{
    const float Full=DamageScale(Owner.FrameId,Stroke);
    if(Owner.FrameId!=1)return Full;
    // A strike on the short haft still checks an opponent at point-blank
    // range. Build torque smoothly through the handle. From the shoulders
    // of the impact mass to its outer end (36.72 .. 44 m), both faces
    // have the same rated impulse. Do not use target centre or lock range.
    return Full*float(.54+.46*FMath::SmoothStep(12.,36.72,Hit.Lever));
}

void FTideMelee::Trace(const FSounding& Owner,const FMachine& Previous,const FSwimmer& Before,
    bool Solid,uint64 Links,FBlow& Hit)
{
    const auto& Solver=Owner.Physics;
    const auto& Last=Previous.Elbow[0];
    const auto& Elbow=Solver.Machine.Elbow[0];
    const FVector Chord=FTideFrame::BladeAxis();
    const FVector Normal=FTideFrame::BladeNormal();
    const auto Sample=[&](const FVector& Local,double Radius){
        const FVector A=Last.TransformPosition(Local),B=Elbow.TransformPosition(Local);
        if(Solid)Solver.Structures(Owner,A,B,Radius,Hit);
        if(Links)Carapace::Sweep(Before,Solver.Animal,A,B,Radius,Hit,Links);
    };
    if(Owner.FrameId==1){
        const double PreviousTime=Hit.When;
        // Sweep both sacrificial faces, the shoulders of the impact mass
        // and the stave. A single end-centre ray misses a tangential blow.
        for(int32 I=-6;I<=6&&Hit.When>0.;++I){
            const bool Cap=FMath::Abs(I)==6;
            const bool Rim=FMath::Abs(I)>=4;
            const double Step=Cap?5.46/6.:.91;
            const double Radius=Cap?.79:.93;
            const double HalfN=(Cap?2.335:Rim?2.71:2.493)-Radius;
            const double HalfZ=(Cap?2.985:Rim?3.64:3.02)-Radius;
            for(int32 Y=-1;Y<=1&&Hit.When>0.;++Y)
                for(int32 Z=-2;Z<=2&&Hit.When>0.;++Z){
                    if(!Y&&FMath::Abs(Z)<2&&!Cap)continue;
                    const FVector Spot=HammerOffset()+Chord*(I*Step)+Normal*(Y*HalfN)+FVector(0,0,Z*HalfZ*.5);
                    Sample(Spot,Radius);
                }
        }
        for(int32 I=0;I<25&&Hit.When>0.;++I){
            const double Along=1.03*I;
            Sample(FVector(4.+1.02*FMath::Max(0.,Along-20.)/8.43,-5.,-12.-Along),
                Along<10.7?1.37:Along<20.53?1.09:.983);
        }
        if(Hit.Hit()&&Hit.When<PreviousTime){
            const FQuat Basis=FQuat::Slerp(Last.GetRotation(),Elbow.GetRotation(),Hit.When);
            const FVector Pivot=FMath::Lerp(Last.GetLocation(),Elbow.GetLocation(),Hit.When);
            Hit.Lever=(Pivot-Hit.At)|Basis.RotateVector(FVector::UpVector);
        }
        return;
    }
    // Separate tracks on each blade preserve the central slot. Resolve all
    // probes to one earliest contact, including moving body-part transforms.
    for(int32 I=0;I<14&&Hit.When>0.;++I){
        const auto& A=TideEdges::Crescent[I];const auto& B=TideEdges::Crescent[I+1];
        if(B.Along<A.Along)continue; // overlapping slides meet at the seam
        const int32 Rows=FMath::CeilToInt(FMath::Sqrt(FMath::Square(B.Along-A.Along)+FMath::Square(B.Curve-A.Curve))/.60);
        for(int32 J=0;J<=Rows&&Hit.When>0.;++J){
            const double Phase=double(J)/Rows;
            const FVector Centre=TideEdges::Midpoint(FMath::Lerp(A.Along,B.Along,Phase),FMath::Lerp(A.Curve,B.Curve,Phase));
            const FVector ForkSeparation=Normal*FMath::Lerp(Gap(A.Along),Gap(B.Along),Phase);
            const double Width=FMath::Lerp(A.Width,B.Width,Phase);
            const double Depth=FMath::Lerp(A.Depth,B.Depth,Phase);
            const int32 Side=FMath::CeilToInt(FMath::Max(0.,Width-.34)/.71);
            const double Step=Side?(Width-.34)/Side:0.;
            for(int32 K=-Side;K<=Side&&Hit.When>0.;++K){
                const double Radius=FMath::Abs(K)==Side?.34:FMath::Max(.42,Depth*(K>0?.77:1.));
                const FVector Slice=Centre+Chord*(Step*K);
                Sample(Slice+ForkSeparation,Radius);
                if(Hit.When>0.)Sample(Slice-ForkSeparation,Radius);
            }
        }
    }
}
