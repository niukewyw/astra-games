#pragma once

// World-space metres and seconds. Bow, transom and outer flare are separate
// samples for each pontoon. Port/starboard normals follow the frame even
// when a ram drives the boat stern-first or the ambient current overtakes it.
namespace UndertowWake
{
    struct FFlow
    {
        FVector Water=FVector::ZeroVector;
        FVector Through=FVector::ZeroVector;
        FVector Ahead=FVector::ForwardVector;
        FVector Out=FVector::RightVector;
        double Along=0.,Cross=0.,Drive=0.,Slap=0.,Level=0.;

        void Sample(FVector Course,int32 Index,FVector Velocity,FVector Current,double Surface)
        {
            Ahead=Course.GetSafeNormal2D(1.e-8,FVector::ForwardVector);
            Out=(FVector::UpVector^Ahead)*(Index%2?1.:-1.);
            Water=Current;
            Through=Velocity-Water;
            Level=Surface;
            Along=Through|Ahead;
            Cross=Through|Out;
            const double Leading=FMath::Max(0.,Cross);
            const double Positive=FMath::Max(0.,Along);
            Slap=FMath::Clamp(-Through.Z,0.,5.1);
            if(Index<2)Drive=FMath::Sqrt(Positive*Positive+.52*Leading*Leading);
            else if(Index<4)Drive=FMath::Sqrt(Along*Along+.34*Leading*Leading);
            else Drive=FMath::Sqrt(.17*Along*Along+Leading*Leading);
        }

        double Wash(double Draft,double Radius)const
        {
            // Fade both dry transoms and fully drowned jets. Falling
            // through the surface is handled by the separate entry pulse.
            return Drive*(1.-FMath::SmoothStep(.16,1.08,FMath::Abs(Draft)/Radius));
        }

        FVector Direction()const
        {
            return Through.GetSafeNormal2D(1.e-8,Ahead);
        }
        FVector Wake()const
        {
            // Shed water stays outside the float, including when broadside.
            const FVector D=Direction();
            return (-D+Out*(.16+FMath::Max(0.,D|Out))).GetSafeNormal2D(1.e-8,Out);
        }
    };

    // Sparks belong to the instant of contact. A longer-lived plume must
    // follow a triangle on the *resolved* hull as it rolls and recedes.
    // All query positions, including the transform translation, are metres.
    inline bool Attach(int32 Region,const FTransform& Hull,FVector Hit,FVector Normal,FVector& LocalPoint)
    {
        LocalPoint=Hull.InverseTransformPosition(Hit);
        constexpr double Reach=3.24;
        double Best=Reach*Reach;
        bool Found=false;
        const auto Test=[&](FVector Axis){
            if(Axis.SizeSquared()<.5||Best<1.e-8)return;
            for(int32 Sign:{-1,1}){
                FBlow Probe;
                if(!Carapace::SweepFerry(Region,Hull,Hit,Hit+Axis*(Reach*Sign),0.,Probe))continue;
                const double Distance=FVector::DistSquared(Probe.At,Hit);
                if(Distance>=Best)continue;
                Best=Distance;
                LocalPoint=Hull.InverseTransformPosition(Probe.At);
                Found=true;
            }
        };
        Test(Normal.GetSafeNormal());
        // Oblique contact and rotation sometimes move a rail out of the
        // incoming ray. The closest return among the hull axes wins.
        const auto Q=Hull.GetRotation();
        Test(Q.RotateVector(FVector::UpVector));
        Test(Q.RotateVector(FVector::RightVector));
        Test(Q.RotateVector(FVector::ForwardVector));
        return Found;
    }

    inline FVector Local(int32 Index)
    {
        const double Sign=Index%2?1.:-1.;
        if(Index<2)return FVector(28.33,Sign*8.22,.22);
        if(Index<4)return FVector(-28.84,Sign*8.22,-.47);
        return FVector(17.64,Sign*10.89,.41);
    }
}
