#include "Sounding.h"
#include <cmath>

namespace OceanState
{
    // The quay runs for 920 m. Both ends of the shipping lane remain open.
    // Use the face of the fenders and the rectangular gate aprons, not the
    // larger navigation exclusion circles used to steer the combatants.
    static double ShoreDistance(const FVector& P,FVector* Inward=nullptr)
    {
        const double Y=FMath::Abs(P.Y);
        const double X=P.X+253.;
        const double XGap=X-FMath::Clamp(X,-24.85,24.85);
        const double YGap=Y-FMath::Clamp(Y,143.8,196.2);
        const double Apron=FMath::Sqrt(XGap*XGap+YGap*YGap);
        const double Bank=215.36-Y;
        if(Inward){
            const double Sign=P.Y>=0.?1.:-1.;
            *Inward=Apron<Bank&&Apron>.0001?
                FVector(XGap,Sign*YGap,0.)/Apron:FVector(0.,-Sign,0.);
        }
        return FMath::Min(Bank,Apron);
    }
    FVector BankSteer(const FSounding& S,FVector Correction)
    {
        // Removing only the outward component keeps a convoy free to
        // slide along a quay. Actual thrust, hull contacts and knockback
        // remain in control of translation and are never reflected here.
        FVector Inland;
        const double Space=ShoreDistance(S.Foe,&Inland);
        const double Toward=Correction|Inland;
        if(Toward>=0.||Space>145.)return Correction;
        const double Inertia=FMath::Clamp(-(S.FoeV|Inland)*.55,0.,26.);
        const double Radius=S.BeastId==1?93.:S.BeastId==0?81.:62.;
        const double Open=FMath::SmoothStep(Radius,Radius+23.,Space-Inertia);
        return Correction-Inland*((1.-Open)*Toward);
    }
    FVector SurfaceCourse(const FSounding& S,FVector V,float Response)
    {
        using E=ELeviathan;
        const auto& Physics=S.Physics;
        const bool Seeking=S.Move==E::Trace||S.Move==E::Hunt||S.Move==E::Recover||S.Move==E::Scatter;
        // A planted jaw or song still leaves a live tail behind it. Let
        // the body turn away from the bank without gliding along the wall
        // for free during these attacks. Cargo rushes retain their charge.
        const bool Adrift=S.Move==E::Exposed;
        const bool Braced=Adrift||S.Move==E::Ring||S.Move==E::Rake||S.Move==E::Bite;
        if(S.Linked||(!Seeking&&!Braced&&S.Move!=E::Stalk))return V;
        if(Seeking&&!S.Cargo){
            // Follow the exposed side of the moving catamaran. Only the
            // existing Hull() integrates it. Use a short lookahead here.
            const FVector Axis=FRotator(0.,Physics.HullYaw,0.).Vector();
            const FVector Centre=S.Boat+(Physics.ShipV+Axis*(S.Saved?5.2:S.Opt.Level?3.42:4.22))*.34;
            const FVector Near=FMath::ClosestPointOnSegment(S.Foe,Centre-Axis*20.,Centre+Axis*21.);
            const FVector Away=(S.Foe-Near).GetSafeNormal2D(1.e-7,FVector::RightVector);
            const double Gap=FVector::Dist2D(S.Foe,Near);
            const double Closing=FMath::Max(0.,-(S.FoeV|Away));
            const double HullRoom=S.BeastId==1?44.:S.BeastId==2?42.:39.;
            const double Urgency=1.-FMath::SmoothStep(HullRoom-5.,HullRoom+8.,Gap-.42*Closing);
            if(Urgency>0.){
                const FVector Along=FVector::UpVector^Away;
                const double Cross=V|Along;
                const double Pace=FMath::Max(V.Size2D(),7.);
                const double Turn=FMath::Max(0.,HullRoom-Gap);
                const double Shift=FMath::Min(17.,Turn*1.7+Closing*.46);
                const double Normal=FMath::Max(V|Away,Shift);
                const auto Arc=Along*(Cross<0.?-Pace:Pace)+Away*Normal;
                V=FMath::Lerp(V,Arc.GetClampedToMaxSize2D(FMath::Max(10.,Pace)),Urgency);
            }
        }
        // Do not steer around the ship at the cost of burying the tail
        // in a quay. Project each currently posed link onto the bank normal
        // and bound its next turn plus the drift of the velocity response.
        if(Physics.Animal.Bind){
            const auto& A=Physics.Animal;
            FVector Inward;
            const double Space=ShoreDistance(S.Foe,&Inward);
            if(Space<106.){
                const bool Swing=S.Move==ELeviathan::Scatter||S.Move==ELeviathan::Stalk;
                const bool TurnForBoat=S.Move==E::Stalk||(S.Move==E::Scatter&&!S.Saved&&S.Pattern%4==1);
                const double NextHeading=((TurnForBoat?S.Boat:S.Pilot)-S.Foe).Rotation().Yaw;
                const double Bearing=FMath::Clamp(FMath::FindDeltaAngleDegrees(double(S.FoeYaw),NextHeading),-38.,38.);
                const auto Back=Inward.RotateAngleAxis(-Bearing,FVector::UpVector);
                const auto Stationary=Back.RotateAngleAxis(-double(S.FoeYaw),FVector::UpVector);
                double Sweep=0.;
                for(int32 J=1;J<A.Num;++J){
                    const auto& T=A.Link[J];
                    const FVector Local=T.GetRotation().UnrotateVector(Inward);
                    const auto& Extent=A.Bind->HalfSize[J];
                    const double Depth=FMath::Abs(Local.X)*Extent.X+FMath::Abs(Local.Y)*Extent.Y+FMath::Abs(Local.Z)*Extent.Z;
                    const auto Role=A.Bind->Role[J];
                    const bool Trailing=Role==EAbyssPart::Tail||Role==EAbyssPart::Fluke;
                    const FVector Arm=S.Foe-A.Centre(J);
                    // Remaining bend during the response interval. The
                    // articulated swimmer carries more lateral travel than
                    // the short armored tail, and none is added to feet.
                    const double Flex=Trailing?FMath::Min(20.,Arm.Size2D()*(S.BeastId==1?.21:.078)):0.;
                    const double Reach=Depth+(Arm|Inward)+Flex;
                    Sweep=FMath::Max(Sweep,Reach);
                    if(Trailing){
                        const auto Centre=A.Bind->Rest[J]+A.Bind->Centre[J];
                        const double Width=FMath::Abs(Stationary.X)*Extent.X+FMath::Abs(Stationary.Y)*Extent.Y;
                        Sweep=FMath::Max(Sweep,Width-(Centre|Stationary)+FMath::Min(11.,Centre.Size2D()*.14));
                    }
                    if(Swing||Trailing){
                        const auto B=T.GetRotation().UnrotateVector(Back);
                        const double Span=FMath::Abs(B.X)*Extent.X+FMath::Abs(B.Y)*Extent.Y+FMath::Abs(B.Z)*Extent.Z;
                        Sweep=FMath::Max(Sweep,Span+(Arm|Back)+Flex);
                    }
                }
                const double Limit=Space-Sweep;
                const double Closing=FMath::Max(0.,-(S.FoeV|Inward));
                const double Margin=Limit-Closing/FMath::Max(1.,double(Response));
                const double Weight=1.-FMath::SmoothStep(Swing?15.:4.,Swing?28.:15.,Margin);
                const double Required=Adrift?Closing*3.5:FMath::Clamp(((Swing?17.:7.)-Margin)*1.5,0.,20.);
                if(Weight>0.&&((V|Inward)<Required)){
                    const FVector Side=FVector::UpVector^Inward;
                    const double Span=V|Side;
                    const double Tempo=V.Size2D();
                    const double Speed=Braced?FMath::Abs(Span):FMath::Max(FMath::Abs(Span),Tempo*.83);
                    const auto Tangent=Side*(Span<0.?-Speed:Speed);
                    V=FMath::Lerp(V,Tangent+Inward*Required,Weight);
                }
            }
        }
        return V;
    }
    static double ChartDepth(double Distance)
    {
        return FMath::Lerp(10.3,116.,FMath::SmoothStep(6.,84.,Distance));
    }
    double WaterDepth(FVector At)
    {
        return ChartDepth(ShoreDistance(At));
    }

    // Radius of a *turn*, not the bounding radius of the mesh. Sweep every
    // wet UTH vertex and add the slope run needed to leave 5 m of keel water.
    // K01's long tail, K02's travelling coil and K03's feet set the maxima.
    static double SwimBeam(int32 Kind)
    {
        constexpr double Beam[]={137.5,142.5,119.};
        return Beam[FMath::Clamp(Kind,0,2)];
    }
    static bool SafeLeg(FVector A,FVector B,double Beam)
    {
        // A straight segment's minimum distance to a bank is at an endpoint.
        // Both accepted centres are south of the north apron and north of
        // its mirror. Test the four inner corners against the full segment
        // as well, including a grazing line tangent to a rounded corner.
        if(ShoreDistance(A)<Beam||ShoreDistance(B)<Beam)return false;
        if(FMath::Min(A.X,B.X)>-228.15+Beam)return true;
        A.Z=B.Z=0.;
        for(double X:{-277.85,-228.15})for(double Y:{-143.8,143.8}){
            const FVector Corner(X,Y,0.);
            const FVector Near=FMath::ClosestPointOnSegment(Corner,A,B);
            if((Corner-Near).SizeSquared2D()<Beam*Beam)return false;
        }
        return true;
    }
    bool CanPlunge(const FSounding& S,FVector Target)
    {
        // Still surfacing after an interrupted stroke. A new ambush would
        // drive the swimmer straight down again before a visible recovery.
        if(S.Bouts>0&&S.Physics.Depth< -1.5f&&S.Physics.VerticalSpeed>.5f)return false;
        const double Beam=SwimBeam(S.BeastId);
        if(!SafeLeg(S.Foe,Target,Beam))return false;
        // A sideways entry cannot turn on the spot. Reserve both the path to
        // a full stop and the path back to the mark, then test the curved
        // approach while the old heading still contributes. Using no drag
        // is conservative. Only evaluated once when committing to a dive.
        if(S.FoeV.SizeSquared2D()<.01)return true;
        FVector P=S.Foe,V=S.FoeV;
        constexpr double Brake=51.;
        const FVector Stop=P+V*(V.Size2D()/(2.*Brake));
        if(!SafeLeg(P,Stop,Beam)||!SafeLeg(Stop,Target,Beam))return false;
        constexpr double Step=1./30.;
        for(int32 J=0;J<90;++J){
            const FVector Delta=Target-P;
            const double R=Delta.Size2D();
            if(R<.10)break;
            const double Speed=FMath::Min(49.,FMath::Min(FMath::Sqrt(70.*R),3.8*R));
            V+=(Delta.GetSafeNormal2D()*Speed-V).GetClampedToMaxSize2D(Brake*Step);
            const FVector Next=P+V*Step;
            if(!SafeLeg(P,Next,Beam))return false;
            P=Next;
        }
        return SafeLeg(P,Target,Beam);
    }
    // Local steering only. The ambush point, foe momentum and the single
    // ferry spring stay owned by the usual simulation. No second integration.
    FVector DiveCourse(const FSounding& S,FVector Desired,bool Rising)
    {
        const auto& P=S.Physics;
        const double Depth=-double(P.Depth);
        const double Exit=Rising?1.-FMath::SmoothStep(.40,.61,double(S.MoveRatio())):
            1.-FMath::SmoothStep(10.,44.,Depth);
        const double Beam=SwimBeam(S.BeastId);
        const double Jaw=S.BeastId==0?74.:S.BeastId==1?76.:72.;
        // The target is allowed to close after the breaching cue. A ferry
        // remains an obstacle along its whole length, also during the rise.
        const FVector Axis=FRotator(0.,P.HullYaw,0.).Vector();
        const FVector Mid=S.Boat+(P.ShipV*.32).GetClampedToMaxSize2D(6.);
        const FVector Keel=FMath::ClosestPointOnSegment(S.Foe,Mid-Axis*20.,Mid+Axis*21.);
        FVector Escape=FVector::ZeroVector;
        double Weight=0.;
        const auto Avoid=[&](FVector Body,double Radius,double Demand){
            const FVector D=S.Foe-Body;
            const double Gap=D.Size2D();
            if(Gap>=Radius||Demand<=0.)return;
            const double Risk=Demand*(1.-FMath::SmoothStep(Radius-10.,Radius,Gap));
            const FVector Away=D.GetSafeNormal2D(1.e-7,FVector::UpVector^Axis);
            Escape+=Away*(Risk*(1.+FMath::Clamp((Radius-Gap)/20.,0.,1.)));
            Weight=FMath::Max(Weight,Risk);
        };
        Avoid(S.Pilot,Rising?Jaw-2.:Jaw,Exit);
        // Only the intended target should meet the committed strike. An
        // unrelated rig can still pin a shoulder until the body is clear.
        const double Escort=Rising?1.-FMath::SmoothStep(-4.,3.4,double(P.Depth)):Exit;
        for(int32 J=0;J<P.CrossingCount;++J)Avoid(P.CrossingPilots[J],Jaw+12.,Escort);
        // At 31 m/s an animal under the keel needs roughly two seconds
        // to clear the pontoons. Start the turn while it still has overhead
        // clearance. Mid and Keel are recomputed from the live ferry.
        const double Remaining=Rising?0.:double(S.MoveSpan)-S.MoveTime;
        const double Ascent=1.-FMath::SmoothStep(1.4,2.4,Remaining);
        Avoid(Keel,Jaw+9.,FMath::Max(Ascent,1.-FMath::SmoothStep(29.,56.,Depth)));
        if(Weight>0.){
            // In opposing pressure turn out along the beam. Preserve the
            // current choice of side when its two ends are equally open.
            if(Escape.SizeSquared2D()<.16*Weight*Weight){
                Escape=FVector::UpVector^(S.Foe-S.Pilot);
                if((Escape|(Desired+S.FoeV))<0.)Escape=-Escape;
            }
            const FVector Away=Escape.GetSafeNormal2D(1.e-7,Axis);
            Desired=FMath::Lerp(Desired,Away*31.,Weight);
        }
        // Do not spend the stopping room of a diving turn behind a pilot.
        // The braking envelope is convex along a bank but not at a gate
        // corner. Test the predicted segment against both apron corners.
        constexpr double Brake=51.;
        const FVector Coast=S.Foe+Desired*(.13+Desired.Size2D()/Brake);
        if(!SafeLeg(S.Foe,Coast,Beam)){
            FVector Inland;
            const double Space=ShoreDistance(S.Foe,&Inland)-Beam;
            // At the K02 gate only 2.6 m separate the safe corridors.
            // Turning across the centre can put the other bank ahead.
            FVector Ahead;
            ShoreDistance(Coast,&Ahead);
            if((Desired|Inland)>0.&&(Desired|Ahead)<0.)Inland=Ahead;
            const double Reserve=FMath::Max(0.,Space-1.55);
            const double Limit=FMath::Sqrt(Brake*Reserve);
            const double Approach=S.FoeV|Inland;
            const double Pull=FMath::Clamp(-Space*3.,0.,24.)-Limit;
            const FVector Along=FVector::UpVector^Inland;
            double Side=Desired|Along;
            if(Weight>.25&&FMath::Abs(Side)<19.)Side=((Along|S.FoeV)<0.?-21.:21.);
            // Give the braking component priority over the sidestep.
            // Both share the existing single 51 m/s² acceleration budget.
            if(Approach< -Limit){
                const double Carry=S.FoeV|Along;
                Side=Carry+FMath::Clamp(Side-Carry,Approach+Limit,-Approach-Limit);
            }
            Desired=Inland*FMath::Max(Pull,(Desired|Inland))+Along*Side;
        }
        return Desired;
    }
    double SwimClearance(int32 Kind,FVector At,FVector& Inward)
    {
        return ShoreDistance(At,&Inward)-SwimBeam(Kind);
    }

    struct FBand {float Kx,Ky,H,Phase,Omega,Secondary;};
    static constexpr FBand Spectrum[]={
#include "SeaSpectrum.inl"
    };
    // Twelve directional components. Keep phase and crest sharpening identical
    // to the material in both passes. The shorter capillaries affect BRDF only.
    double SeaWind(float T){return 21.63+1.76*FMath::Sin(T*.148)+.64*FMath::Sin(T*.412);}
    float WaveScale(const FSounding& S)
    {
        const float Region=S.Region==1?.663f:S.Region==2?.837f:1.014f;
        return (S.Opt.Level==0?.78f:S.Opt.Level==2?1.238f:1.0f)*Region*
          (1.f+.046f*float(FMath::Sin(.1476*S.Clock)));
    }
    float SignificantHeight(const FSounding& S)
    {
        float V=0;
        for(const auto& W:Spectrum)V+=.5f*W.H*W.H*(1.f+W.Secondary*W.Secondary);
        return 4.f*FMath::Sqrt(V)*WaveScale(S);
    }
    double Height(const FSounding& S,FVector At,bool Detailed)
    {
        float Elevation=0;
        const float X=float(At.X),Y=float(At.Y);
        for(const auto& W:Spectrum){
            const float A=W.Kx*X+W.Ky*Y+(S.Clock*W.Omega+W.Phase);
            const float Crest=std::sin(A);
            Elevation+=W.H*(Crest+W.Secondary*(2.f*Crest*Crest-1.f));
        }
        double H=Elevation*WaveScale(S);
        if(S.Water.Displaced){
            const double Wake=S.Water.Displaced(S.Water.Context,At).Z;
            H+=Detailed?Wake:FMath::Clamp(Wake,-1.65,1.65);
        }
        return H;
    }
    FVector Current(const FSounding& S,FVector At)
    {
        // Signed orbital velocity for positive temporal phase. It fades
        // rapidly below the surface for short waves. No flow below the bed.
        // The rig's support plane is not a lid on circulation in the
        // channel. Only evaluate the chart near or below the highest bed.
        const double Above=At.Z< -7.6?At.Z+WaterDepth(At):2.7;
        if(Above<=0.)return FVector::ZeroVector;
        FVector Flow=FVector::ZeroVector;
        const float X=float(At.X),Y=float(At.Y);
        const float Z=FMath::Min(0.f,float(At.Z));
        for(const auto& W:Spectrum){
            const float A=W.Kx*X+W.Ky*Y+(S.Clock*W.Omega+W.Phase);
            const float K=std::sqrt(W.Kx*W.Kx+W.Ky*W.Ky);
            const float Power=W.H*W.Omega*std::exp(K*Z);
            const float Horizontal=-Power*std::sin(A)/K;
            Flow+=FVector(W.Kx*Horizontal,W.Ky*Horizontal,Power*std::cos(A));
        }
        Flow*=WaveScale(S);
        if(S.Water.Velocity)Flow+=S.Water.Velocity(S.Water.Context,At)*std::exp(.21f*Z);
        if(Above<2.7){
            Flow.Z*=FMath::SmoothStep(0.,2.7,Above);
            Flow*=FMath::SmoothStep(0.,.6,Above);
        }
        return Flow;
    }
}
