#pragma once
#include "Sounding.h"

// Dispatch one set of metre-space poses to the visual components and to the
// fixed-step collision graph. Visibility gates include each telescoping sleeve.
namespace PoseHands
{
    template<typename TGraph> static void Fingers(const TGraph& Parts,int32 I,double Open)
    {
        const double Sign=I?1.:-1.;
        Parts.Pose(I?"KnuckleS":"KnuckleP",FRotator(0,0,-Sign*Open*32.));
        Parts.Pose(I?"CurlS":"CurlP",FRotator(0,0,-Sign*Open*49.));
        Parts.Pose(I?"ThumbS":"ThumbP",FRotator(26.*Open,0,-Sign*Open*9.));
    }

    inline FName Cassette(int32 Slot)
    {
        static const FName Names[8]={"Coil0","Coil1","Coil2","Coil3","Coil4","Breech","Rails","RailB"};
        return Names[Slot];
    }

    // Normal commands and firing timers continue while a blocked sleeve
    // is seated. On release spend their accumulated travel at a bounded
    // rate relative to the actual parent, never in absolute world space.
    // Limits are per 1/120 s physics tick.
    inline constexpr double CoilStep=4.5,ServoStep=.66;
    inline double SlideStep(int32 Frame){return Frame==0?.135:.067;}
    inline FTransform LocalStop(const FDynamics& P,uint8 Key,bool Rack)
    {
        const auto& Old=P.LastDisplay[(Key&127u)-1];
        const auto& From=P.LastDisplay[Rack?P.ToolFrame:P.PitchFrame];
        return FTransform((From.GetRotation().Inverse()*Old.GetRotation()).GetNormalized(),
            From.InverseTransformPosition(Old.GetLocation()));
    }

    // Once the previous step is known, a render or repeated speculative
    // collision query cannot count as another actuator tick.
    template<typename TGraph> void Follow(const TGraph& Parts,const FSounding& S,
        FName Name,uint8 Key,FRotator Command,int32 Rack=-1,double Lift=0.)
    {
        if(Key){
            const auto& P=S.Physics;
            const auto Local=LocalStop(P,Key,Rack>=0);
            if(!(Key&128u)){
                const auto& To=Rack>=0?P.Machine.Elbow[0]:P.Machine.Chest;
                Parts.Apply(Name,FTransform((To.GetRotation()*Local.GetRotation()).GetNormalized(),
                    To.TransformPosition(Local.GetLocation())));
                return;
            }
            const auto Last=Local.GetRotation().Rotator();
            auto Turn=[](double From,double To,double Limit){
                return From+FMath::Clamp(FRotator::NormalizeAxis(To-From),-Limit,Limit);
            };
            if(Rack>=0){
                const double Z=Local.GetLocation().Z-P.RackZero[Rack];
                const double Rate=SlideStep(S.FrameId);
                Lift=FMath::Clamp(Lift,Z-Rate,Z+Rate);
                Command.Yaw=Turn(Last.Yaw,Command.Yaw,CoilStep);
            }else{
                Command.Pitch=Turn(Last.Pitch,Command.Pitch,ServoStep);
                Command.Roll=Turn(Last.Roll,Command.Roll,ServoStep);
            }
        }
        Parts.Pose(Name,Command,FVector(0.,0.,Lift));
    }

    template<typename TGraph> void Left(const TGraph& Parts,const FSounding& S)
    {
        const bool Blade=S.Left==1,Cannon=S.Left==2;
        const FCarriage Track(S);
        auto Visible=[&](FName Name,bool Value){
            if(auto* Object=Parts.Get(Name))Object->SetVisibility(Value);
        };
        // The cable head is a separate moving mesh. The four palm sections are
        // parented to the elbow throughout deployment and never placed on the rope.
        // Same absolute offset for the title, gallery and every combat actor.
        // Talon is a child of ToolP. Pose writes from the rest bind exactly once.
        if(S.Physics.Ready&&!S.GalleryOpen())Parts.Apply("Talon",S.Physics.Machine.LeftHand);
        else Parts.Pose("Talon",FRotator::ZeroRotator,Track.PalmShift);
        // The palm returns through the receiver after the barrel clears it.
        const bool Hand=!Cannon||(Track.A<=.02&&S.Physics.Motion.Recovering()&&!S.Physics.PalmInterlock);
        Visible("Talon",Hand);
        Visible("KnuckleP",Hand);
        Visible("CurlP",Hand);
        Visible("ThumbP",Hand);
        // A downed pilot still has a physical carriage. It stays in the
        // continuous sweep while the unloaded saddle folds and feeds.
        const bool Rigging=!Blade&&!Cannon&&(S.Physics.Line.Live||S.Health>0.f);
        Visible("Bolt",Rigging);
        Visible("Winch",Rigging);
        Visible("Fairlead",Rigging);
        Parts.Pose("Fairlead",Track.SaddleAngle(),Track.FairleadSlide());
        Visible("Blade",Blade&&Track.A>.03);
        Visible("BladeB",Blade&&Track.B>.025);
        Visible("BladeC",Blade&&Track.C>.021);
        Visible("Breech",Cannon&&Track.A>.02);
        Visible("Rails",Cannon&&Track.A>.28);
        const bool LongGun=Cannon&&S.FrameId==2;
        Visible("RailB",LongGun&&Track.A>.28);
        Visible("RailC",LongGun&&Track.A>.28);
        Visible("Muzzle",Cannon&&Track.C>.02);
        const auto& Rack=S.Physics.SeatedRack;
        for(int32 I=0;I<5;I++){
            const double In=FMath::SmoothStep(.19+.079*I,.49+.097*I,double(S.Extension));
            Visible(Cassette(I),Cannon&&In>.03);
            if(Cannon){
                // One cassette, fixed pitch. The short springs compress
                // together when a close target drives the tube back. The
                // long ceramic cells remain rigid over a deeper slide.
                const double Lift=FMath::Min(Track.Rails()+(1.-Track.B)*.72,9.16);
                const double Heel=Track.End()-(LongGun?12.66:S.FrameId==1?2.47:2.83);
                const double Travel=FMath::Min(16.,FMath::Max(Lift,Heel));
                const double Spring=FMath::Clamp(Travel-9.16,.0,S.FrameId==1?4.50:4.48);
                const double Offset=LongGun?Travel-.166*I:Travel-Spring*(1.-I*.25);
                Follow(Parts,S,Cassette(I),Rack[I],FRotator(0,S.Secondary*140+S.Afterglow*342,0),I,Offset);
            }
        }
        if(Blade){
            Parts.Pose("Blade",FRotator::ZeroRotator,FVector(0,0,Track.First()));
            Parts.Pose("BladeB",FRotator::ZeroRotator,FVector(0,0,Track.Second()));
            Parts.Pose("BladeC",FRotator::ZeroRotator,FVector(0,0,Track.Third()));
        }
        if(Cannon){
            Follow(Parts,S,Cassette(5),Rack[5],FRotator::ZeroRotator,5,Track.Breech());
            Follow(Parts,S,Cassette(6),Rack[6],FRotator::ZeroRotator,6,Track.Rails());
            if(LongGun){
                Follow(Parts,S,Cassette(7),Rack[7],FRotator::ZeroRotator,7,Track.RailB());
                Parts.Pose("RailC",FRotator::ZeroRotator,FVector(0,0,Track.RailC()));
            }
            Parts.Pose("Muzzle",FRotator::ZeroRotator,FVector(0,0,Track.End()));
        }
    }

    // The armoured waist is carried by the common transverse hip shaft.
    // Follow the paired thighs when folding into a fall. Do not move either
    // hip pin, the lumbar link, the knee centres, or any planted contact.
    inline void Girdle(const FMachine& M,FTransform& Belt,FTransform (&Thigh)[2])
    {
        double Fold[2];
        for(int32 I=0;I<2;I++){
            const auto Up=Belt.GetRotation().UnrotateVector(Thigh[I].GetRotation().RotateVector(FVector::UpVector));
            Fold[I]=FMath::RadiansToDegrees(FMath::Atan2(-Up.X,Up.Z));
        }
        const double Wide=FMath::Sqrt((Fold[0]-Fold[1])*(Fold[0]-Fold[1])+2.25);
        const double Mean=.5*(Fold[0]+Fold[1]);
        const double Arc=Mean+.10*Wide-6.5;
        const double HeelBack=FMath::SmoothStep(16.,29.,.5*Wide-Mean);
        const double Tilt=FMath::SmoothStep(20.,38.,Mean)*(1.-FMath::SmoothStep(54.,78.,Mean));
        const double Lead=Mean+.5*Wide;
        const double Split=FMath::SmoothStep(17.,31.,Wide)*FMath::SmoothStep(14.,20.,Lead)*(1.-FMath::SmoothStep(32.,56.,Lead));
        const double Balance=.5*(Arc+FMath::Sqrt(Arc*Arc+4.))+Tilt*4.2*(1.-FMath::SmoothStep(15.,26.,Wide))-HeelBack*6.3;
        const double ReachBack=FMath::SmoothStep(12.,24.,.5*Wide-Mean)*(1.-FMath::SmoothStep(14.,22.,Lead));
        const double Tuck=FMath::SmoothStep(33.,41.,Mean)*(1.-FMath::SmoothStep(46.,57.,Mean));
        const double Nod=FMath::Lerp(Balance,Lead-15.,Split)+1.4*Tuck-6.2*ReachBack-.58*FMath::SmoothStep(88.,104.,Mean);
        Belt=FTransform((Belt.GetRotation()*FRotator(Nod,0.,0.).Quaternion()).GetNormalized(),Belt.GetLocation());
        for(int32 I=0;I<2;I++){
            const auto Pin=Thigh[I].GetLocation();
            const FVector Axis=(M.Tibia[I].GetLocation()-Pin).GetSafeNormal();
            const double Relief=FMath::SmoothStep(3.,22.,Fold[I])*21.+FMath::SmoothStep(28.,73.,Fold[I])*6.+FMath::SmoothStep(4.,18.,-Fold[I])*18.;
            const auto Spin=FQuat(Axis,(I?-1.:1.)*FMath::DegreesToRadians(Relief));
            Thigh[I]=FTransform((Spin*Thigh[I].GetRotation()).GetNormalized(),Pin);
        }
    }

    template<typename TGraph> void Rig(const TGraph& Parts,const FSounding& S)
    {
        if(!S.Physics.Ready)return;
        const auto& M=S.Physics.Machine;
        Parts.Place(S.Pilot+FVector(0,0,FTideFrame::Floor),FRotator(0,S.Heading,0));
        auto Belt=M.Spine;
        FTransform Thigh[2]={M.Femur[0],M.Femur[1]};
        if(S.FrameId==0)Girdle(M,Belt,Thigh);
        Parts.Apply("Pelvis",Belt);
        Parts.Apply("Hull",M.Chest);
        Parts.Apply("Head",M.Head);
        for(int32 I=0;I<2;I++){
            Parts.Apply(I?"HipS":"HipP",Thigh[I]);
            Parts.Apply(I?"LegS":"LegP",M.Tibia[I]);
            Parts.Apply(I?"FootS":"FootP",M.Ankle[I]);
            Parts.Apply(I?"ArmS":"ArmP",M.Shoulder[I]);
            Parts.Apply(I?"ToolS":"ToolP",M.Elbow[I]);
        }
        Parts.Apply("Press",M.Tool);
        Parts.Apply("Talon",M.LeftHand);
        for(int32 I=0;I<2;I++)PoseHands::Fingers(Parts,I,M.Fingers[I]);
        const auto& Cable=S.Physics.Line;
        const FCarriage Saddle(S);
        Parts.Pose("Winch",Saddle.DrumAngle(Cable.PaidOut),Saddle.DrumSlide());
        Left(Parts,S);
        // Each independent actor owns its bolt, including when the active target
        // changes. The player's woven line is rendered in Hawsers.
        // During retrieval the cable end can reach the mouth before the
        // rigid hook has aligned. Draw the accepted shoe until hand-off.
        if(S.Left==0&&Cable.UsesFitting(M.Socket)){
            Parts.Apply("Bolt",Cable.HeadPose(M.Socket));
        }else if(!Cable.Live&&S.Physics.WaitingAtGuide&&S.Left==0){
            const auto& Pin=S.Physics.GuideApproach;
            const auto& Arm=M.Elbow[0];
            Parts.Apply("Bolt",FTransform((Arm.GetRotation()*Pin.GetRotation()).GetNormalized(),
                Arm.TransformPosition(Pin.GetLocation())));
        }else Parts.Pose("Bolt",Saddle.SaddleAngle(),Saddle.DartSlide());
    }

    // The heavy frame's shroud and turbine ride on a bearing attached
    // to the chest. The bearing follows the upper arm even though it is
    // not its child. Share this driver with the shoulder stop search.
    inline FName Outlet(int32 Bank,int32 Index)
    {
        static const FName Flaps[2][5]={{"FlapP0","FlapP1","FlapP2","FlapP3","FlapP4"},{"FlapS0","FlapS1","FlapS2","FlapS3","FlapS4"}};
        return Flaps[Bank][Index];
    }

    inline float BearingPitch(const FDynamics& Body,int32 Slot,float Demand)
    {
        const auto Link=Body.SeatedPitch[Slot];
        if(!Link)return Demand;
        // Recover pitch in the previous hull frame. Unwrapped atan2 also
        // handles a lifted cowling beyond the vertical.
        const auto* Old=Body.LastDisplay;
        const auto Bow=Old[Link-1].GetRotation().RotateVector(FVector::ForwardVector);
        const auto Axis=Old[Body.PitchFrame].GetRotation().UnrotateVector(Bow);
        return float(FMath::RadiansToDegrees(FMath::Atan2(Axis.Z,Axis.X)));
    }

    inline FRotator Shroud(const FSounding& S,const FDuctDrive& Controller,int32 I,const FQuat& Relative)
    {
        const float Sign=I?-1.f:1.f;
        const FVector Down=Relative.RotateVector(-FVector::UpVector);
        const float Carry=FMath::RadiansToDegrees(float(FMath::Atan2(Down.X,-Down.Z)));
        // The open-hand roll on the port side carries the drive
        // closer to the rim. Start the relief before taking load.
        const float Reach=I?0.f:S.Physics.Motion.GrabReach;
        const float Clearance=FMath::SmoothStep(46.f,76.f,Carry);
        const float Splay=I?float(Down.Y):-float(Down.Y);
        const float Lean=FMath::SmoothStep(.1f,.41f,Splay)*Clearance;
        const float Margin=I?8.6f+10.1f*FMath::SmoothStep(.20f,.39f,Splay):15.1f-8.f*Reach;
        // Above the shroud tangent the hammer turns broadside. At
        // 109 degrees, the rotor's swept blades need another
        // 18 degrees of relief relative to the old stop.
        // On a wide port throw take up the cowl lift before the arm crosses
        // vertical. Bank the rim only after it clears the helmet. Use the shaft
        // component for that last travel so it can pass the yaw singularity.
        const float Open=FMath::SmoothStep(.76f,.96f,Reach)*FMath::SmoothStep(.40f,.89f,Splay);
        const float Demand=Carry+13.f*Open*Clearance;
        const float HighArc=I?0.f:20.5f*FMath::SmoothStep(82.f,108.f,Demand);
        // A folded port hammer already crosses the rim before its
        // shoulder reaches the normal lift. Prepare the bearing before
        // the broadside, while leaving the high-arc and grab stops intact.
        const float Fold=!I&&S.Left==1?FMath::SmoothStep(.24f,.53f,Splay)*FMath::SmoothStep(41.f,64.f,Carry)*
            (1.f-FMath::SmoothStep(82.f,101.f,Carry)):0.f;
        const float Lift=Controller.ShoulderLift(Demand)+Clearance*(Margin+4.7f*Lean)+HighArc+10.5f*Fold;
        const float Angle=I?Lift:BearingPitch(S.Physics,10,Lift);
        const float Bank=Open*FMath::SmoothStep(-.08f,.15f,float(Down.Z))*FMath::SmoothStep(73.f,89.f,Angle);
        return FRotator(Angle,0,Sign*12.f*Lean+16.8f*Bank);
    }
    struct FCuff
    {
        FRotator Angles;
        FVector Offset;
    };

    inline FCuff CarryCuff(int32 Mark,int32 I,const FQuat& Relative)
    {
        const double Inboard=I?-1.:1.;
        const auto Axis=Relative.RotateVector(FVector::UpVector);
        const double Carry=FMath::RadiansToDegrees(FMath::Atan2(-Axis.X,Axis.Z));
        const double Spread=Inboard*FMath::RadiansToDegrees(FMath::Atan2(Axis.Y,FMath::Sqrt(Axis.X*Axis.X+Axis.Z*Axis.Z)));
        const double High=FMath::SmoothStep(28.,62.,Spread);
        const double Turn=FMath::SmoothStep(.0,40.,FMath::Abs(Carry));
        const double Swing=FMath::SmoothStep(.0,28.,Spread);
        const double Bank=Mark==0?Spread*(.85-.31*High):Spread*(.82-.14*High);
        const double Pitch=Carry*(Mark==0?.83:.72);
        const double Wind=Relative.RotateVector(FVector::ForwardVector).Y;
        const double Angle=FMath::SmoothStep(0.,10.,FMath::Sqrt(Carry*Carry+Spread*Spread+Wind*Wind*2116.));
        const double Slide=Mark==0?1.61*Swing+.41*High:1.48*Turn+1.86*Swing+1.68*High-.54*High*Turn+1.07*Angle;
        const double Setback=Mark==0?-1.32*FMath::Max(FMath::SmoothStep(32.,44.,Spread),FMath::SmoothStep(26.,41.,Carry)*(1.-FMath::SmoothStep(.0,11.,Spread))):0.;
        const double Lift=(Mark==0?3.05:3.28)*High;
        if(Mark==0&&Spread>39.){
            // The upper arm can point along the shoulder axle during a
            // throw. Stow the cheek plate inboard before its projected
            // swing changes sign. Both output pins ride the same track.
            const double Fold=FMath::SmoothStep(39.,72.,Spread);
            return {FRotator(Pitch*(1.-Fold),0.,Inboard*Bank),
                    FVector(Setback,-Inboard*(Slide-3.4*Fold),Lift+1.05*Fold)};
        }
        if(Mark==2&&!I){
            // When the long port arm swings level, its XZ projection
            // collapses through zero. Seat the cap on its cross pin before
            // that point instead of carrying wrapped azimuth into pitch.
            const double Cross=FMath::SmoothStep(24.,62.,Spread);
            const double Inset=Slide+Cross*((1.-Turn)*(1.48-.54*High)-4.);
            // Unseat along the rounded lip to clear the nacelle at mid travel.
            const double Arc=4.*Cross*(1.-Cross);
            // Keep the pin above its duct. As the elbow clears the
            // brow the cap folds under the shoulder arch, behind its cuff.
            const double Lead=(.70*FMath::Max(0.,-Axis.X)-Axis.Z)*(.45+.84*Axis.Y);
            const double Over=FMath::SmoothStep(.12,.61,Lead);
            if(Cross<=0.&&Over<=0.)return {FRotator(Pitch,0.,Bank),FVector(Setback,-Slide,Lift)};
            const double Elevation=FMath::Lerp(Pitch*(1.-Cross)-6.*Arc,60.,Over);
            const double Incline=FMath::Lerp(Bank+25.*Cross,70.,Over);
            const auto SlidePath=FMath::Lerp(FVector(1.58*Arc,-Inset,Lift),FVector(0.,1.,-.7),Over)
                +FVector(1.15,-.15,-.6)*(4.*Over*(1.-Over));
            return {FRotator(Elevation,0.,Incline),SlidePath};
        }
        return {FRotator(Pitch,0,Inboard*Bank),FVector(Setback,-Inboard*Slide,Lift)};
    }

    template<typename TGraph> void Drive(const TGraph& Model,const FSounding& S,const FDuctDrive& Controller)
    {
        const bool Static=(S.GalleryOpen()&&!S.Anim)&&!S.EngineView;
        const float Power=Static?.61f:Controller.Pressure;
        for(int32 I=0;I<2;++I){
            const float Sign=I?-1.f:1.f;
            if(S.FrameId!=1){
                if(const auto* Arm=Model.Get(I?"ArmS":"ArmP")){
                    const auto Cuff=CarryCuff(S.FrameId,I,Arm->GetRelativeTransform().GetRotation());
                    Model.Pose(I?"CapS":"CapP",Cuff.Angles,Cuff.Offset);
                }
            }
            Model.Pose(I?"RotorS":"RotorP",FRotator(0,0,Static?0.f:Controller.Phase[I]*Sign));
            if(S.FrameId==0){
                Model.Pose(I?"AuxS":"AuxP",FRotator(0,0,Static?0.f:-Controller.Secondary[I]*Sign));
                for(int32 J=0;J<5;J++){
                    const float Angle=FMath::Lerp(-36.f,-3.f,FMath::Clamp(Power*1.19f+.081f-.026f*J,0.f,1.f));
                    // Nozzles are aft-facing. This is a deck-relative angle,
                    // so negative pitch must point the exhaust down towards water.
                    Model.Pose(Outlet(I,J),FRotator(BearingPitch(S.Physics,I*5+J,-Angle),0,0));
                }
            }
            if(S.FrameId==1){
                // Raise each shroud out of the corresponding upper arm sweep. Derive
                // forward swing from the physical upper arm even past Euler gimbal lock.
                const auto* Arm=Model.Get(I?"ArmS":"ArmP");
                if(Arm){
                    const auto Relative=Arm->GetRelativeTransform().GetRotation();
                    const auto Angle=Shroud(S,Controller,I,Relative);
                    FVector Slide=FVector::ZeroVector;
                    // The port compressor and its fan share one short guide
                    // through an outside throw. Release it before the wrist
                    // returns to the ordinary free-arm controller.
                    if(!I&&S.Physics.Motion.ThrowTime>0.f){
                        const auto Down=Relative.RotateVector(-FVector::UpVector);
                        const float Cast=1.f-S.Physics.Motion.ThrowTime/.73f;
                        const float Travel=FMath::SmoothStep(.008f,.162f,Cast)*(1.f-FMath::SmoothStep(.49f,.69f,Cast))*
                            FMath::SmoothStep(.62f,.97f,S.Physics.Motion.GrabReach)*
                            FMath::SmoothStep(.27f,.68f,-float(Down.Y))*FMath::SmoothStep(-.49f,.10f,float(Down.Z));
                        if(Travel>0.f)Slide=Angle.Quaternion().RotateVector(FVector(.64,0.,.58)*Travel);
                    }
                    Model.Pose(I?"CapS":"CapP",Angle,Slide);
                }
            }else if(S.FrameId==2){
                const float Cant=Static?0.f:Controller.Trim*Sign;
                const auto& Pins=S.Physics.SeatedPitch;
                const FName Gimbal=I?"GimbalS":"GimbalP",Vane=I?"VaneS":"VaneP";
                Follow(Model,S,Gimbal,Pins[I+2],FRotator(Static?15.f:-FMath::Clamp(Controller.Nozzle+Cant*9,-20.f,1.f),0,0));
                Follow(Model,S,Vane,Pins[I],FRotator(Static?0.f:Power*9.f,0,Static?0.f:Sign*(4.f*Power+Cant*17.f)));
            }
        }
    }
}
