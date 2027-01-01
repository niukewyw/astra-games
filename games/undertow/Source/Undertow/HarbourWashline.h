#pragma once

// Pure visual geometry in world metres. The transient patches use elapsed
// time, so switching camera or rendering twice never advances a simulation.
namespace UndertowWake
{
    inline double FilmFade(double Depth)
    {
        return 1.-FMath::SmoothStep(312.,495.,Depth);
    }

    struct FFrothSection
    {
        FVector Rail,HalfWidth;
        double Density=0.,Height=0.;
    };

    struct FFrothPatch
    {
        FVector Centre,Axis,Side;
        double Radius,Width,Arc,Elapsed,Age,Seed,Skew,Shift;

        FFrothPatch(FVector Source,FVector Direction,FVector DriftVelocity,double Size,double Spread,
                    double Span,double Speed,double Seconds,double Fraction,double Key)
            :Axis(Direction),Side(FVector::UpVector^Direction),Elapsed(Seconds),Age(Fraction),Seed(Key)
        {
            Radius=Size+Speed*(1.-FMath::Exp(-.74*Elapsed))/.74;
            Width=FMath::Min(Spread*(.54+1.06*Age),Radius*.67);
            // Tracks left in the water elongate across the local flow.
            // Avoid pinching a wide young patch through its own centre.
            const double Phase=FMath::Cos(Seed*1.79);
            Arc=Span*(.83+.12*Phase);
            Skew=.135*FMath::Sin(Seed-.17*Elapsed);
            Shift=Seed+.62*Elapsed;
            Centre=Source+Direction*(.19*Speed*Elapsed)+DriftVelocity*Elapsed;
        }

        FFrothSection Sample(double U)const
        {
            const double T=(U-.5)*Arc;
            const double X=FMath::Cos(T);
            const double Y=FMath::Sin(T);
            const double Lobe=FMath::Cos(4.8*T+Shift);
            const double Fold=FMath::Sin(8.7*T-.76*Shift);
            const double Edge=FMath::SmoothStep(0.,.154,FMath::Min(U,1.-U));
            // A low, broken web remains behind the moving ridge. Keep
            // azimuth monotone even in the narrowest strip.
            const FVector Ray=Axis*(.79*X+Skew*Y)+Side*(1.13*Y);
            const double R=Radius*(1.+.105*Lobe+.054*Fold);
            const double W=Width*(.85+.17*Lobe-.12*Fold);
            const double Veil=.10+.90*FMath::SmoothStep(-.53,.41,.63*Lobe-.48*Fold+.12-.35*Age);
            FFrothSection Out;
            Out.Rail=Centre+Ray*R;
            Out.HalfWidth=Ray*W;
            Out.Density=Edge*Veil;
            Out.Height=(.082+.083*(1.-Age))*(.7+.3*Veil);
            return Out;
        }
    };

    struct FBank
    {
        FVector Point=FVector::ZeroVector;
        double Wet=0.,Residual=0.;
    };

    // Test a horizontal line on the *accepted* hull at the actual local sea
    // height. Both ends lie in one transverse station, even at pitch or roll.
    // A gap below a raised pontoon must not throw spray across the tunnel.
    inline FBank SideAt(const FSounding& S,const FTransform& Hull,double X,double Sign)
    {
        const FVector Up=Hull.GetRotation().RotateVector(FVector::UpVector);
        const FVector Outer=Hull.TransformPosition({X,Sign*14.1,0.});
        const FVector Inner=Hull.TransformPosition({X,Sign*6.1,0.});
        FBank Edge;
        if(Up.Z<.48)return Edge;
        double Surface=OceanState::Height(S,Hull.TransformPosition({X,Sign*10.67,0.}));
        for(int32 Pass=0;Pass<3;++Pass){
            const FVector A=Outer+Up*((Surface-Outer.Z)/Up.Z);
            const FVector B=Inner+Up*((Surface-Inner.Z)/Up.Z);
            FBlow Touch;
            if(!Carapace::SweepFerry(S.Region,Hull,A,B,0.,Touch))return Edge;
            const FVector LocalHit=Hull.InverseTransformPosition(Touch.At);
            if(Sign*LocalHit.Y<7.93 || Sign*LocalHit.Y>11.68)return Edge;
            Surface=OceanState::Height(S,Touch.At);
            Edge.Residual=FMath::Abs(Touch.At.Z-Surface);
            if(Edge.Residual>.125)continue;
            Edge.Point=Touch.At;
            Edge.Wet=FMath::SmoothStep(-3.01,-1.95,LocalHit.Z)*(1.-FMath::SmoothStep(2.67,4.38,LocalHit.Z));
            return Edge;
        }
        return Edge;
    }

    // The measured point belongs to impact time, the rendered hull to
    // the end of the frame. Small relative shifts near the centreline
    // must not flip the whole bow fan. Share the same finite jet budget.
    struct FTransferPair
    {
        double Sign=1.,Primary=.5;
        int32 Limit=0,Count=0;
        FTransferPair(double Y,int32 Quality)
        {
            const double Bias=FMath::SmoothStep(.21,5.64,FMath::Abs(Y));
            Sign=Y>.21?1.:-1.;
            Primary=.5+.5*Bias;
            Limit=Quality==0?12:Quality==1?18:24;
            Count=FMath::RoundToInt32(Primary*Limit);
        }
        double Share(bool Near)const{return Near?Primary:1.-Primary;}
        int32 Lanes(bool Near)const{return Near?Count:Limit-Count;}
    };

    struct FSlap
    {
        double X=0.,Time=-10.,Load=0.;
        double Share=1.;
        double Age(double Clock)const{return Clock-Time-(1.-Share)*.095;}
        double Envelope(double Seconds)const
        {
            return Load*FMath::SmoothStep(0.,.154,Seconds)*(1.-FMath::SmoothStep(.17,1.17,Seconds));
        }
        // The directly struck side traps water between the bodies.
        // The far side only piles water when it really bears on it.
        double Pressure(double Seconds,double Across,double Down)const
        {
            const double Head=FMath::SmoothStep(.54,9.1,FMath::Max(0.,Across)+.85*FMath::Max(0.,Down));
            return Envelope(Seconds)*FMath::Lerp(.71*Head,.59+.41*Head,Share);
        }
    };
}
