#pragma once
#include "HarbourFX.h"

namespace UndertowWash
{
    using namespace UndertowFX;
    // Linear-relative drag. Integrated analytically for the complete arc,
    // including the downward branch. Dimensions remain metres and seconds.
    struct FArcTime
    {
        double Travel,Fall,Wind,Rate;
        FArcTime(double Seconds,double Drag)
        {
            Rate=FMath::Exp(-Drag*Seconds);
            Travel=(1.-Rate)/Drag;
            Wind=Seconds-Travel;
            Fall=9.80665*Wind/Drag;
        }
    };
    inline double Resistance(EWash Wash)
    {
        return Wash==EWash::Drain?.48:Wash==EWash::Pressure?.19:Wash==EWash::Slide?.29:.258;
    }

    struct FShear
    {
        FVector Radial,Cross,Launch;
        double Lobe,Tooth,Strength;
        FShear(const FBreaker& B,double Fraction)
        {
            // A coherent, seeded front is shared by the surface roll and by the
            // detached water. Angles are offsets from the same source direction.
            const double H=(Fraction-.5)*B.Span;
            const double Phase=H+B.Seed;
            const double Broad=FMath::Sin(Phase*3.18);
            const double Swell=FMath::Cos(Phase*6.67-B.Seed);
            const double Ripple=FMath::Sin(Phase*11.12+B.Seed);
            Lobe=.51*Broad+.33*Swell+.16*Ripple;
            Tooth=FMath::Square(FMath::Max(0.,FMath::Cos(Phase*15.2+B.Seed)));
            const double Angle=H+.039*Lobe;
            const double X=FMath::Cos(Angle),Y=FMath::Sin(Angle);
            Radial={X*B.Axis.X-Y*B.Axis.Y,X*B.Axis.Y+Y*B.Axis.X,0.};
            Cross={-Radial.Y,Radial.X,0.};
            Launch=Radial*(B.Radius*(.983+.093*Lobe));
            Strength=FMath::SmoothStep(.0,.19,FMath::Min(Fraction,1.-Fraction));
        }
        FVector Velocity(const FBreaker& B) const
        {
            const double Along=B.Speed*(.88+.24*Lobe+.14*Tooth)*(.78+.22*Strength);
            // Detached drops carry the thin fast peaks. The coherent root
            // travels at a lower speed, smooth across adjacent samples.
            const double Up=B.Rise*(.826+.238*Lobe+.084*Tooth)*(.44+.56*Strength);
            return B.Carry+Radial*Along+Cross*(.111*B.Speed*Lobe)+FVector(0.,0.,Up);
        }
    };
    // Transition to motion in air once a ligament loses contact with the
    // crest. The first derivative of the same trajectory seeds the droplets.
    inline FVector Tangent(FVector Initial,FVector Air,const FArcTime& Time)
    {
        return Initial*Time.Rate+Air*(1.-Time.Rate)-FVector(0.,0.,9.80665*Time.Travel);
    }
    inline FVector Position(FVector Origin,FVector Initial,FVector Air,const FArcTime& Time)
    {
        return Origin+Initial*Time.Travel+Air*Time.Wind-FVector(0.,0.,Time.Fall);
    }
}
