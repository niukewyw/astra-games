#include "TideStage.h"
#include "Tactical.h"

// Camera carried at the wheelhouse height of a small escort. Choose an
// unobstructed tracking arc around the machine. Do not change the pilot,
// aim, physics, or the scale of the world to fit it into the frame.
FSeaProjection FTideStage::FollowLaunch(const FSounding& S,float Step)
{
    const float Range=S.Range();
    const float Long=FMath::SmoothStep(63.f,223.f,Range);
    const FVector Bow=S.Forward();
    const FVector Beam=S.Broadside()*(S.Selected==2?-1.:1.);
    const FVector PilotMark=S.Pilot+FVector(0.,0.,S.FrameId==2?33.:29.);
    const double Span=118.6+Long*37.8+(S.FrameId==2?11.:0.)+(S.Formation?10.:0.);
    // Treat *occlusion* differently from the lens physically striking a wall.
    // A passing mast can briefly mask a creature. It must never teleport the
    // camera to the opposite bow. The soft zone starts more than a boat length
    // before contact, on both sides of the current camera ray.
    const FVector HullAxis=FRotator(0,S.Physics.HullYaw,0).Vector();
    const bool Afloat=S.Shell>0.f;
    auto HullRange=[&](const FVector& E){
        const double T=FMath::Clamp(FVector::DotProduct(E-S.Boat,HullAxis),-21.,21.);
        return FVector::Dist2D(E,S.Boat+T*HullAxis);
    };
    auto Safe=[&](const FVector& E){
        if(FMath::Abs(E.Y)>212.)return false;
        if(Fleet&&Fleet->Engaged){
            for(auto& Enemy:Fleet->Tracks)
                if(Enemy.Boss>0&&FVector::DistSquared2D(E,Enemy.Foe)<FMath::Square(37.))return false;
            for(int J=0;J<Fleet->Friends;J++)
                if(Fleet->Escorts[J].Health>0&&FVector::DistSquared2D(E,Fleet->Escorts[J].Pilot)<FMath::Square(21.))return false;
        }
        if(FVector::DistSquared2D(E,S.Foe)<FMath::Square(41.))return false;
        if(Afloat&&HullRange(E)<16.)return false;
        FBlow Block;
        return !S.Physics.Structures(S,PilotMark,E,1.7,Block);
    };
    auto Encroach=[](double Gap,double Width) {
        return FMath::Square(FMath::Max(0.,Width-Gap));
    };
    auto Occlusion=[&](const FVector& E){
        double Cost=.15*Encroach(212.-FMath::Abs(E.Y),32.)+
                    .12*Encroach(FVector::Dist2D(E,S.Foe),81.);
        if(Afloat){
            Cost+=.094*Encroach(HullRange(E),59.);
            double Mask=0.;
            for(int I=-1;I<=1;++I){
                const FVector Station=S.Boat+HullAxis*(I*21.);
                auto Ray=[&](const FVector& End){
                    const FVector Foot=FMath::ClosestPointOnSegment(Station,E,End);
                    return .099*Encroach(FVector::Dist2D(Station,Foot),38.)*(1.-FMath::SmoothStep(11.,23.,Foot.Z));
                };
                Mask=FMath::Max(Mask,Ray(PilotMark)+Ray(S.Foe+FVector(0,0,24)));
            }
            Cost+=Mask;
        }
        if(Fleet&&Fleet->Engaged){
            for(auto& Enemy:Fleet->Tracks)
                if(Enemy.Boss>0)Cost+=.125*Encroach(FVector::Dist2D(E,Enemy.Foe),74.);
            for(int J=0;J<Fleet->Friends;J++)
                if(Fleet->Escorts[J].Health>0)Cost+=.12*Encroach(FVector::Dist2D(E,Fleet->Escorts[J].Pilot),55.);
        }
        return Cost;
    };
    FVector Best=PilotMark-Bow*Span;
    double Score=1.e15;
    for(int I=0;I<31;++I){
        const double Dist=(I+1)/2*9.*(I%2?1.:-1.);
        const double Az=FMath::DegreesToRadians(-16.3+Long*22.+Dist);
        FVector P=S.Pilot+(Beam*FMath::Cos(Az)-Bow*FMath::Sin(Az))*Span;
        P.Z=3.9;
        const double Cost=FMath::Abs(Dist)+(Dist<0.?4.:0.)+
            (OnLaunch?.155*FVector::Dist2D(P,LaunchEye):0.);
        if(Cost>=Score)continue;
        const double Total=Cost+Occlusion(P);
        if(Total>=Score||!Safe(P))continue;
        Best=P;Score=Total;
        if(Total<5.)break;
    }
    if(Score>1.e14){
        Best.Y=FMath::Clamp(Best.Y,-201.,201.);
        Best.Z=34.;
    }else Best.Z=3.9+OceanState::Height(S,Best,true)*.74;
    // Track on an arc rather than a chord through the pilot. Keep a modest
    // slew rate even when crossing between the port and starboard limits.
    if(OnLaunch&&Step>0.f){
        const FVector R=LaunchEye-S.Pilot;
        const double D=FMath::FindDeltaAngleDegrees(R.Rotation().Yaw,(Best-S.Pilot).Rotation().Yaw);
        const double MaxAngle=double(Step)*43.;
        const double Turn=FMath::Clamp(D*(1.-FMath::Exp(-6.5*Step)),-MaxAngle,MaxAngle);
        const double Rad=FMath::FInterpTo(R.Size2D(),FVector::Dist2D(Best,S.Pilot),double(Step),5.8);
        FVector Ahead=S.Pilot+R.GetSafeNormal2D().RotateAngleAxis(Turn,FVector::UpVector)*Rad;
        Ahead.Z=FMath::FInterpTo(double(LaunchEye.Z),Best.Z,double(Step),2.38);
        // The final swept boom can steer along a moving hull. Jumping
        // directly to the distant candidate can cross the whole ferry.
        Best=Ahead;
    }
    // Movement is logged from the final lens position in SafetyView.
    const double Tide=OceanState::Height(S,Best,true);
    Best.Z=FMath::Max(Best.Z,Tide+2.56);
    LaunchEye=Best;OnLaunch=true;
    const FVector Foe=S.Pilot+Bow*FMath::Clamp(Range,41.f,204.f);
    FRotator Sight=(PilotMark-Best).Rotation();
    Sight.Yaw+=FMath::FindDeltaAngleDegrees(Sight.Yaw,(Foe-Best).Rotation().Yaw)*.544;
    Sight.Pitch-=Long*1.06;
    if(!S.Locked)Sight.Pitch+=FMath::Clamp((S.Pitch+12.f)*.44f,-12.f,11.f);
    Sight.Roll=-.17*S.RigLean+.365*FMath::Sin(1.74*S.Clock);
    return {Best,Sight,69.f+Long*9.5f+S.Dash*2.3f};
}
