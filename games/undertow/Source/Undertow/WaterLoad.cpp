#include "WaterLoad.h"
#include "Sounding.h"

namespace TideWater
{
    struct FEnvelope
    {
        FVector Offset,Half;
    };

    // Local metres, measured on the V5 exported bodies. Bounds are rounded
    // to 0.1 m; outer guards, fingers and the head are not flooded twice.
    // Port offsets are reflected only for the corresponding symmetric part.
    struct FSections { FEnvelope Chest,Pelvis,Arm,ForeP,ForeS,PalmP,PalmS,Shin,Foot; };
    static const FSections Frames[]={
        {{{-.8,0,9.8},{13.2,16.8,12.8}},{{.3,0,.4},{6.8,9.8,5.4}},
         {{-1.3,-1.4,-5},{5.8,6.5,9.3}},{{1.5,-1.4,-4.2},{6.3,5.3,7.1}},{{1.5,1.4,-3.2},{6.3,5.3,6.1}},
         {{.3,-.4,-.9},{4.2,3.8,2.8}},{{.3,.5,.1},{4.2,3.7,3.8}},
         {{-2.5,-.8,-8.6},{8.2,6.2,11.7}},{{1.4,0,-1.1},{8.3,5.8,4.9}}},
        {{{.6,0,9.3},{16.3,19.8,11.4}},{{.7,0,-1.2},{7.2,10.5,7.}},
         {{-2.2,-1.6,-5.2},{7.3,7.2,10.1}},{{1.4,-1.9,-4.},{6.5,6.2,7.3}},{{1.4,1.9,-4.},{6.5,6.2,7.2}},
         {{.4,-1.,-1.7},{6.4,5.7,4.5}},{{.4,1.,-1.1},{6.4,5.6,5.}},
         {{-2.9,-1.6,-6.3},{9.,7.9,10.1}},{{1.9,0,-1.},{9.8,8.1,4.}}},
        {{{-.3,0,8.6},{12.3,14.9,13.}},{{0,0,-.5},{6.5,8.5,5.2}},
         {{-1.4,-1.9,-5.8},{5.7,6.,9.4}},{{1.2,-1.4,-4.8},{5.8,4.6,7.1}},{{1.5,1.8,-4.8},{6.1,5.,7.3}},
         {{.1,-.2,-.7},{3.2,2.9,2.1}},{{.1,.4,.6},{3.2,2.8,3.3}},
         {{-.9,-2.,-7.5},{7.,5.7,13.4}},{{1.8,0,-1.4},{8.2,5.2,3.6}}}
    };

    constexpr double SeaDensity=1.025; // tonnes / cubic metre
    struct FVolume
    {
        const FTransform* Pose;
        FVector Offset,Half;
        double Weight,Cd;
        int32 Id;
    };

    struct FCollection
    {
        FVolume Parts[FWaterLoad::Capacity];
        int32 N=0;
        double TotalWeight=0.;
        void Add(int32 Id,const FTransform& Pose,const FEnvelope& Bounds,double Packing,double Cd,bool Mirror=false)
        {
            check(N<FWaterLoad::Capacity);
            auto& Part=Parts[N++];
            Part.Id=Id;Part.Pose=&Pose;Part.Cd=Cd;
            Part.Offset=Bounds.Offset;Part.Half=Bounds.Half;
            if(Mirror)Part.Offset.Y=-Part.Offset.Y;
            const auto R=Bounds.Half;
            Part.Weight=R.X*R.Y*R.Z*Packing;
            TotalWeight+=Part.Weight;
        }
    };

    // Integrate the submerged slice of each oriented ellipsoid. The horizontal
    // cut is projected onto the unit sphere, giving the exact fraction and
    // centroid under a locally flat patch of the simulated sea. A single wave
    // and one wetted-current query per region, never per rendered vertex.
    static void Measure(FWaterLoad& H,const FSounding& S,const FCollection& Group,
        int32 Shape,FVector Pivot,float Yaw,double Mass,double FullVolume,double Dt,bool Rig)
    {
        const bool Begin=Dt<=0.||Dt>.05||H.Shape!=Shape||H.Count!=Group.N;
        H.Shape=Shape;H.Count=Group.N;
        H.DragKN=H.MomentKNm=FVector::ZeroVector;
        H.DissipatedKW=H.Displaced=0.;
        H.CapacityM3=FullVolume;
        double Arm[2]{},Foot[2]{};
        const double Weight=Mass*9.80665;
        for(int32 I=0;I<H.Count;++I){
            const auto& V=Group.Parts[I];
            const auto& T=*V.Pose;
            const auto& R=V.Half;
            auto& P=H.Sample[I];
            const FVector LocalUp=T.InverseTransformVectorNoScale(FVector::UpVector);
            const FVector Scaled(LocalUp.X*R.X,LocalUp.Y*R.Y,LocalUp.Z*R.Z);
            const double Radius=FMath::Max(.001,Scaled.Size());
            const FVector At=T.TransformPosition(V.Offset);
            const double Sea=OceanState::Height(S,At,false);
            const double Ht=Sea-At.Z;
            const double Wet=FWaterLoad::Fraction(Ht,Radius);
            const double Volume=FullVolume*V.Weight/Group.TotalWeight;
            const double Displaced=Volume*Wet;
            const FVector Travel=At-P.At;
            const FQuat Prior=P.PriorFrame;
            const bool Continuous=!Begin&&P.Part==V.Id&&Travel.SizeSquared()<FMath::Square(480.*Dt+.075)&&
                FMath::Abs(Prior|T.GetRotation())>.985;
            P.PriorFrame=T.GetRotation();
            P.Part=V.Id;
            P.At=At;P.Radius=float(Radius);P.Surface=float(Sea);P.Wet=float(Wet);
            P.Flux=Continuous?float((Displaced-P.Displaced)/Dt):0.f;
            P.Displaced=float(Displaced);
            H.Displaced+=Displaced;
            P.Relative=Continuous?Travel/Dt:FVector::ZeroVector;
            if(Wet<=0.||!Continuous)continue;
            const double U=FMath::Clamp(.5+.5*Ht/Radius,0.,1.);
            const double Z=-3.*FMath::Square(1.-U)/(3.-2.*U);
            const FVector LocalCentre=FVector(Scaled.X*R.X,Scaled.Y*R.Y,Scaled.Z*R.Z)*(Z/Radius);
            const FVector Centre=At+T.TransformVectorNoScale(LocalCentre);
            // Compare the same material point, not consecutive centroids:
            // a rising wave alone must not give a stationary limb a velocity.
            P.Relative+=(T.TransformVectorNoScale(LocalCentre)-Prior.RotateVector(LocalCentre))/Dt;
            P.Relative-=OceanState::Current(S,Centre);
            H.MomentKNm+=(Centre-Pivot)^(FVector::UpVector*(Displaced*SeaDensity*9.80665));
            const double Speed=P.Relative.Size();
            if(Speed<.001)continue;
            // Exact silhouette of an ellipsoid in the flow direction. Reduce
            // frontal area for perforated armour and shared trailing wakes.
            const FVector Along=T.InverseTransformVectorNoScale(P.Relative/Speed);
            const double Area=PI*FVector(Along.X*R.Y*R.Z,Along.Y*R.X*R.Z,Along.Z*R.X*R.Y).Size();
            const double Pressure=.5*SeaDensity*Area*V.Cd*Wet;
            const FVector Drag=P.Relative*(-Pressure*Speed);
            H.DragKN+=Drag;
            H.MomentKNm+=(Centre-Pivot)^Drag;
            H.DissipatedKW-=Drag|P.Relative;
            if(Rig){
                const double Effort=Drag.Size()/Weight;
                if(I>=2&&I<8)Arm[I&1]+=.22*Wet+.48*Effort;
                if(I>=8)Foot[I&1]+=.20*Wet+.35*Effort;
            }
        }

        // The active stabilisers reject sustained forcing; only the residual
        // reaches the torso. Project the resisting torque into UE pitch/roll.
        H.LiftKN=H.Displaced*SeaDensity*9.80665;
        const double Response=Begin?1.:1.-FMath::Exp(-10.*Dt);
        const auto Basis=FRotator(0,Yaw,0).Quaternion();
        const auto Torque=Basis.UnrotateVector(H.MomentKNm)/(Weight*(Rig?18.:23.));
        const double Bias=Rig?1.12:1.64;
        const FVector Target(-Bias*Torque.Y/(1.+FMath::Abs(Torque.Y)),
            -Bias*Torque.X/(1.+FMath::Abs(Torque.X)),.52*Torque.Z/(1.+FMath::Abs(Torque.Z)));
        H.Attitude+=(Target-H.Attitude)*Response;
        for(int32 I=0;I<2;++I){
            H.ArmLoad[I]+=float((Arm[I]/(1.+Arm[I])-H.ArmLoad[I])*Response);
            H.FootLoad[I]+=float((Foot[I]/(1.+Foot[I])-H.FootLoad[I])*Response);
        }
    }
}

double FWaterLoad::Fraction(double SurfaceMinusCentre,double Radius)
{
    if(Radius<=1.e-6)return SurfaceMinusCentre>=0.?1.:0.;
    const double H=FMath::Clamp(.5+.5*(SurfaceMinusCentre/Radius),0.,1.);
    return H*H*(3.-2.*H);
}

double FWaterLoad::WetPart(int32 Part)const
{
    for(int32 I=0;I<Count;++I)if(Sample[I].Part==Part)return Sample[I].Wet;
    return 0.;
}

double FWaterLoad::Resist(FVector& Velocity,double Mass,double Dt,bool Powered)const
{
    const double Speed=Velocity.Size2D();
    if(Speed<.001||Mass<.001||Dt<=0.)return 0.;
    const FVector Axis=Velocity.GetSafeNormal2D();
    // Do not turn limb propulsion into passive travel. Transfer the component
    // opposing whole-body motion. Servo relief bounds the additional load,
    // then the last step is limited by the available linear momentum.
    const double Opposition=FMath::Max(0.,-(DragKN|Axis))/Mass;
    const double Load=Opposition*(Powered?.11:.17);
    const double Authority=Powered?6.5:7.8;
    const double Lost=FMath::Min(Speed,Dt*Load/(1.+Load/Authority));
    Velocity-=Axis*Lost;
    return Lost;
}

void FWaterLoad::Rig(const FSounding& S,const FMachine& Body,double Dt)
{
    using namespace TideWater;
    FCollection Group;
    const auto& F=Frames[FMath::Clamp(S.FrameId,0,2)];
    Group.Add(0,Body.Chest,F.Chest,.75,.72);
    Group.Add(1,Body.Spine,F.Pelvis,.92,.79);
    for(int32 I=0;I<2;++I)Group.Add(2+I,Body.Shoulder[I],F.Arm,.8,.76,I!=0);
    Group.Add(4,Body.Elbow[0],F.ForeP,.9,.88);
    Group.Add(5,Body.Elbow[1],F.ForeS,.9,.88);
    Group.Add(6,Body.LeftHand,F.PalmP,.8,.83);
    Group.Add(7,Body.Tool,F.PalmS,.8,.83);
    for(int32 I=0;I<2;++I)Group.Add(8+I,Body.Tibia[I],F.Shin,.71,.68,I!=0);
    for(int32 I=0;I<2;++I)Group.Add(10+I,Body.Ankle[I],F.Foot,.96,.96,I!=0);
    const double Mass=S.Frame().Mass;
    // Flooded machinery stays negatively buoyant, even when fully down.
    const double FractionSealed=S.FrameId==1?.63:S.FrameId==2?.83:.73;
    Measure(*this,S,Group,S.FrameId,Body.Spine.GetLocation(),S.Heading,Mass,Mass*FractionSealed/SeaDensity,Dt,true);
}

// Strip integration over the deployed edge. Account for broadside and
// edge-on flow separately; the same hand path presents a very different
// area when the pilot has rolled the wrist. These are flooded implements,
// not sealed tanks, so they add drag but no fictitious hull displacement.
void FWaterLoad::Edge(const FSounding& S,const FMachine& Before,const FMachine& Body,double Dt)
{
    EdgeDragKN=EdgeTorqueKNm=FVector::ZeroVector;
    EdgeWet=EdgeKW=0.;
    if(Dt<=0.||Dt>.05||S.Left!=1||S.Extension<.994f||!Before.Primed){
        EdgeLoad=0.f;
        return;
    }
    const auto& Current=Body.Elbow[0];
    const auto& Prior=Before.Elbow[0];
    const FVector Pivot=Current.GetLocation();
    if((Pivot-Prior.GetLocation()).SizeSquared()>FMath::Square(480.*Dt+.075)){
        EdgeLoad=0.f;
        return;
    }
    const FVector Axis=FTideFrame::BladeAxis();
    const FVector Normal=FTideFrame::BladeNormal();
    const FVector Vertical=FVector::UpVector;
    const FVector Width=Current.TransformVectorNoScale(Axis);
    const FVector Flat=Current.TransformVectorNoScale(Normal);
    const FVector Up=Current.TransformVectorNoScale(Vertical);
    double AreaSum=0.,WetSum=0.;
    auto Strip=[&](FVector Local,double W,double N,double R){
        // W,N,R are half extents along the chord, section normal and haft.
        const FVector At=Current.TransformPosition(Local);
        const double Radius=FMath::Abs(Width.Z)*W+FMath::Abs(Flat.Z)*N+FMath::Abs(Up.Z)*R;
        AreaSum+=4.*W*R;
        if(At.Z-Radius>16.)return;
        const double Height=OceanState::Height(S,At,false);
        const double Wet=Fraction(Height-At.Z,Radius);
        if(Wet<=0.)return;
        WetSum+=Wet*4.*W*R;
        const FVector V=(At-Prior.TransformPosition(Local))/Dt-OceanState::Current(S,At);
        const double Speed=V.Size();
        if(Speed<.001)return;
        // V projected onto each face includes one factor of speed already.
        const double Projected=4.*(FMath::Abs(V|Flat)*W*R+FMath::Abs(V|Width)*N*R+FMath::Abs(V|Up)*W*N);
        const FVector Drag=V*(-.5*TideWater::SeaDensity*.71*Wet*Projected);
        EdgeDragKN+=Drag;
        EdgeTorqueKNm+=(At-Pivot)^Drag;
        EdgeKW-=Drag|V;
    };
    if(S.FrameId==1){
        Strip(FVector(4.,-5.,-19.),1.43,1.2,7.);
        Strip(FVector(4.4,-5.,-31.36),1.09,.95,5.36);
        for(int32 I=-1;I<=1;++I)
            Strip(FTideMelee::HammerOffset()+Axis*(I*4.12),2.06,I?2.45:2.49,I?3.36:3.02);
    }else if(S.FrameId==2){
        struct FBand{double D,Curve,W,N,Span;};
        static constexpr FBand Bands[]={{5.,-.8,2.37,.65,5.},{15.,-1.71,2.11,.56,5.},
            {23.,-1.56,1.49,.42,3.},{27.5,-.23,1.04,.3,1.5},{30.5,2.21,.49,.16,1.5}};
        for(const auto& B:Bands){
            const FVector Centre=FVector(4.+1.02*FMath::Max(0.,B.D-20.)/12.,-5.,-12.-B.D)+Axis*B.Curve;
            const FVector Out=FTideMelee::Fork(B.D);
            Strip(Centre-Out,B.W,B.N,B.Span);
            Strip(Centre+Out,B.W,B.N,B.Span);
        }
    }else{
        const auto& Frame=S.Frame();
        for(int32 I=0;I<7;++I){
            const double Span=(Frame.LastBlade-12.)/7.,Along=(I+.5)*Span;
            double Offset=0.,Half=0.;
            Frame.BladeSection(Along,Offset,Half);
            Strip(FVector(4.+Offset,-5.,-12.-Along),Half,.52-.32*Along/(Frame.LastBlade-12.),Span*.5);
        }
    }
    EdgeWet=WetSum/FMath::Max(AreaSum,.01);
    DragKN+=EdgeDragKN;
    const FVector Reaction=EdgeTorqueKNm+((Pivot-Body.Spine.GetLocation())^EdgeDragKN);
    MomentKNm+=Reaction;
    // Feed the residual pressure back through the carrier, including
    // asymmetric roll. The ordinary body filter also decays this term.
    const FVector Trim=FRotator(0,S.Heading,0).Quaternion().UnrotateVector(Reaction)/(S.Frame().Mass*9.80665*21.);
    Attitude+=FVector(-.88*Trim.Y/(1.+FMath::Abs(Trim.Y)),-.77*Trim.X/(1.+FMath::Abs(Trim.X)),
            .58*Trim.Z/(1.+FMath::Abs(Trim.Z)))*(1.-FMath::Exp(-10.*Dt));
    DissipatedKW+=EdgeKW;
    // Only the component resisting the hinge motion can slow the stroke.
    // A following wave must never supply an automatic extra attack.
    FQuat Spin=Current.GetRotation()*Prior.GetRotation().Inverse();
    if(Spin.W<0.)Spin=Spin*(-1.);
    const FVector Direction=FVector(Spin.X,Spin.Y,Spin.Z).GetSafeNormal();
    const double Torque=FMath::Max(0.,-(EdgeTorqueKNm|Direction));
    const double Load=Torque/(S.Frame().Mass*9.80665*21.);
    const double Target=Load/(1.+Load);
    EdgeLoad+=float((Target-EdgeLoad)*(1.-FMath::Exp(-Dt*(Target>EdgeLoad?28.:12.))));
}

void FWaterLoad::Beast(const FSounding& S,const FSwimmer& Body,double Dt)
{
    using namespace TideWater;
    using Bone=EAbyssPart;
    if(!Body.Bind||!Body.Num){*this=FWaterLoad{};return;}
    FCollection Group;
    for(int32 I=0;I<Body.Num;++I){
        const auto Role=Body.Bind->Role[I];
        double Pack=.88,Resistance=.69;
        switch(Role){
        case Bone::Body:break;
        case Bone::Head:Pack=.49;Resistance=.49;break;
        case Bone::Shell:Pack=.35;Resistance=.64;break;
        case Bone::Fore:if(Body.Variant!=0)continue;break;
        case Bone::Neck:case Bone::Wrist:Pack=.55;Resistance=.53;break;
        case Bone::Hook:if(Body.Variant!=2)continue;Pack=.39;Resistance=.45;break;
        case Bone::Toe:case Bone::Heel:case Bone::Hock:case Bone::Paw:break;
        case Bone::Fluke:case Bone::Tail:Pack=.43;Resistance=.40;break;
        default:continue;
        }
        const FEnvelope ShapeBounds{Body.Bind->Centre[I],Body.Bind->HalfSize[I]};
        Group.Add(I,Body.Link[I],ShapeBounds,Pack,Resistance);
    }
    const double Mass=S.Beast().Mass;
    // Use the actor's ballast, not the inflated AABB of a crest or fan.
    const double Buoyancy=Body.Variant==1?1.018:Body.Variant==2?.945:.99;
    Measure(*this,S,Group,3+Body.Variant,Body.Link[0].GetLocation(),S.FoeYaw,Mass,Mass*Buoyancy/SeaDensity,Dt,false);
}
