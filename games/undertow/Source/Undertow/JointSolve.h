#pragma once
#include "CoreMinimal.h"

// Shared analytical chain solver. All pivots are expressed in the parent frame.
// A reach request changes the angle of the links, never their length or scale.
namespace TideIK
{
    inline double Ramp(double Lo,double Hi,double Time){return FMath::SmoothStep(Lo,Hi,Time);}
    inline double Window(double A,double B,double C,double D,double Time)
    {
        return Ramp(A,B,Time)*(1.-Ramp(C,D,Time));
    }
    inline FQuat Align(FVector From,FVector To)
    {
        return FQuat::FindBetweenNormals(From.GetSafeNormal(1.e-10,FVector::DownVector),
            To.GetSafeNormal(1.e-10,FVector::DownVector)).GetNormalized();
    }
    inline FTransform Mount(const FTransform& Parent,FVector Offset,FRotator Rotation)
    {
        return FTransform((Parent.GetRotation()*Rotation.Quaternion()).GetNormalized(),Parent.TransformPosition(Offset));
    }
    inline void Limb(FQuat Basis,FVector Root,FVector Target,FVector Upper,FVector Lower,FVector Pole,
        FTransform& First,FTransform& Second)
    {
        const double A=Upper.Size(),B=Lower.Size();
        const FVector Delta=Target-Root;
        const FVector Direction=Delta.GetSafeNormal(1.e-8,FVector::DownVector);
        const double D=FMath::Clamp(Delta.Size(),FMath::Abs(A-B)+.012,A+B-.014);
        const double X=(A*A-B*B+D*D)/(2.*D);
        const double Y=FMath::Sqrt(FMath::Max(0.,A*A-X*X));
        FVector Bend=Pole-Direction*(Direction|Pole);
        if(!Bend.Normalize(1.e-10)){
            const FVector Aux=FMath::Abs(Direction.Z)>.8?FVector::ForwardVector:FVector::UpVector;
            Bend=(Direction^Aux).GetSafeNormal();
        }
        const FVector Hinge=Direction*X+Bend*Y;
        const FQuat Q=(Align(Basis.RotateVector(Upper),Hinge)*Basis).GetNormalized();
        const FQuat R=(Align(Basis.RotateVector(Lower),Direction*D-Hinge)*Basis).GetNormalized();
        First=FTransform(Q,Root);
        Second=FTransform(R,First.TransformPosition(Upper));
    }
    // A damped rigid actuator in local coordinates. q and -q mean the same orientation.
    inline FQuat Actuate(FQuat Present,FQuat Goal,FVector& Speed,double Dt,double Stiffness,double Damping,double Limit)
    {
        FQuat Error=Goal*Present.Inverse();
        if(Error.W<0)Error=Error*(-1.);
        const FVector Axis(Error.X,Error.Y,Error.Z);
        const double Magnitude=2.*FMath::Atan2(Axis.Size(),FMath::Max(0.,Error.W));
        const FVector Arc=Axis.GetSafeNormal(1.e-14)*Magnitude;
        Speed=(Speed+Arc*(Dt*Stiffness*Stiffness))/(1.+Dt*2.*Damping*Stiffness+Dt*Dt*Stiffness*Stiffness);
        Speed=Speed.GetClampedToMaxSize(Limit);
        const FQuat Step(Speed.GetSafeNormal(1.e-14,FVector::UpVector),Speed.Size()*Dt);
        return (Step*Present).GetNormalized();
    }
}
