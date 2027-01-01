#include "TideStage.h"
#include "TideManifest.h"
#include "PoseControls.h"
#include "HarbourFX.h"
#include "Tactical.h"
#include "Components/ExponentialHeightFogComponent.h"
#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Camera/PlayerCameraManager.h"
#include "GameFramework/PlayerController.h"
#include "Components/DirectionalLightComponent.h"
#include "Components/PointLightComponent.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Engine/World.h"

#include "TideFraming.inl"

namespace PoseMath
{
    static constexpr double SeaFloor=-10.3;
    bool Cover(const FSounding& S){return S.Page==EWatch::Title || (S.Page==EWatch::Options && S.Back==EWatch::Title);}
    float Ramp(double A,double B,double X){return float(FMath::SmoothStep(A,B,X));}
    float Animate(float Old,float Next,float Delta,float Speed){return FMath::FInterpTo(Old,Next,Delta,Speed);}
}
namespace PoseHands { /* Also shared with the deck collision graph. */ }

void FArticulation::Rig(const FBoneSet& Parts,const FSounding& S)
{
    PoseHands::Rig(Parts,S);
}

void FArticulation::Beast(const FBoneSet& Parts,const FSwimmer& Body)
{
    if(!Body.Bind||Body.Num<=0)return;
    Parts.Place(Body.Link[0].GetLocation(),FRotator::ZeroRotator);
    for(int32 I=0;I<Body.Num;I++)Parts.Apply(Body.Id[I],Body.Link[I]);
}

namespace YardPose
{
    // A wider stance changes the hip height. Solve the two fixed-length
    // links against a planted, toed-out sole instead of translating the feet
    // independently. All lengths and pivots come from the selected rig.
    static void Plant(const FBoneSet& Parts,const FSounding& S,int32 Index)
    {
        const bool Port=Index==0;
        const FName Hip=Port?"HipP":"HipS",Shin=Port?"LegP":"LegS",Foot=Port?"FootP":"FootS";
        const double Side=Port?-1.:1.;
        const bool Heavy=S.FrameId==1,Swift=S.FrameId==2;
        const double Lead=Heavy?2.55:Swift?4.4:4.1;
        const double Outboard=Heavy?1.64:Swift?3.57:2.84;
        const double Splay=Heavy?8.5:Port?15.5:8.;
        const auto Toe=FRotator(0.,Splay*Side,0.).Quaternion();
        const auto H=Parts.Point(Hip);
        const auto U=Parts.BindAt(Shin),L=Parts.BindAt(Foot);
        const auto Goal=Parts.BindAt("Pelvis")+Parts.BindAt(Hip)+U+L+
            FVector(Lead*Side,Outboard*Side,0.);
        const auto Down=Goal-H;
        const auto Axis=Down.GetSafeNormal();
        const double Cut=.5*(Down.SizeSquared()+U.SizeSquared()-L.SizeSquared())/FMath::Max(1.e-6,Down.Size());
        const double Reach=FMath::Sqrt(FMath::Max(0.,U.SizeSquared()-Cut*Cut));
        const auto Guide=Toe.RotateVector(FVector(1.,.055*Side,0.));
        const auto Pole=(Guide-Axis*(Axis|Guide)).GetSafeNormal();
        const auto Knee=H+Axis*Cut+Pole*Reach;
        const auto Face=[&](FVector From,FVector To){
            return (FQuat::FindBetweenNormals(Toe.RotateVector(From).GetSafeNormal(),To.GetSafeNormal())*Toe).GetNormalized();
        };
        const auto Upper=Face(U,Knee-H),Lower=Face(L,Goal-Knee);
        const auto Seat=Parts.Get("Pelvis")->GetRelativeTransform().GetRotation();
        Parts.Pose(Hip,(Seat.Inverse()*Upper).Rotator());
        Parts.Pose(Shin,(Upper.Inverse()*Lower).Rotator());
        Parts.Pose(Foot,(Lower.Inverse()*Toe).Rotator());
    }

    static void Resting(const FBoneSet& Rig,const FSounding& S,bool Board)
    {
        const bool Museum=S.GalleryOpen();
        const bool Moving=Board||S.Anim;
        const float Breathe=Moving?FMath::Sin(S.Clock*1.51f):0.f;
        const float Inspect=Moving?.36f+.16f*FMath::Sin(S.Clock*.82f):0.f;
        const float Clearance=S.Left==1?(S.FrameId==0?23.f:S.FrameId==1?41.f:6.f):(S.FrameId==2?22.f:S.FrameId==1?41.f:9.f);
        const float Angle=S.Left==0?7.f:(Museum?Clearance:FMath::Max(29.f,Clearance))*S.Extension;
        Rig.Place(Board?FVector(-62,8,FTideFrame::Floor):FVector::ZeroVector,FRotator(0,Board?11.:0.,0));
        const double Settle=Museum?(S.FrameId==1?.75:S.FrameId==2?1.08:1.17):0.;
        const double Twist=Museum?(S.FrameId==1?-2.6:S.FrameId==2?-6.5:-5.):0.;
        const double Shift=Museum?(S.FrameId==1?.23:.58):0.;
        Rig.Pose("Pelvis",FRotator(0.,Twist,0.),FVector(0.,Shift,-Settle));
        Rig.Pose("Hull",FRotator(.54*Breathe,17.*Inspect-1.46*Twist,Museum?-.8:0.));
        Rig.Pose("Head",FRotator(-2.*Inspect+(Museum?-2.1:0.),-29.*Inspect-Twist,-.52*Breathe));
        for(int32 I=0;I<2;I++){
            if(Museum)Plant(Rig,S,I);
            else{
                Rig.Pose(I?"HipS":"HipP",FRotator::ZeroRotator);
                Rig.Pose(I?"LegS":"LegP",FRotator::ZeroRotator);
                Rig.Pose(I?"FootS":"FootP",FRotator::ZeroRotator);
            }
            PoseHands::Fingers(Rig,I,Inspect*.66);
        }
        const double Lift=Museum&&S.Left?(S.FrameId==1?2.:4.)*S.Extension:0.;
        Rig.Pose("ArmP",FRotator(Angle*.34+4.*Inspect,-2.,Museum?8.:5.));
        Rig.Pose("ToolP",FRotator(Angle*.66+12.*Inspect+Lift,-2.,0));
        Rig.Pose("ArmS",FRotator(Museum?-3.:2.,Museum?4.:0.,Museum?-6.:-3.));
        Rig.Pose("ToolS",FRotator((Museum?21.:12.)+39.*Inspect,Museum?-4.:0.,Museum?2.:0.));
        Rig.Pose("Winch",FRotator::ZeroRotator);
        Rig.Pose("Talon",FRotator::ZeroRotator);
        Rig.Pose("Press",FRotator::ZeroRotator);
        const FCarriage Saddle(S);
        Rig.Pose("Bolt",Saddle.SaddleAngle(),Saddle.DartSlide());
    }

    // Exhibition poses articulate only the mobile soft tissue and limbs. Feet
    // stay on their authored plane and the spiral shell never spins on its own.
    static void Breathing(const FBoneSet& Ray,const FSounding& S)
    {
        const auto& Spec=FAbyssProfile::For(S.BeastId);
        const double T=S.Clock;
        const double Wave=FMath::Sin(T*(S.BeastId==1?1.47:S.BeastId==2?1.08:1.24));
        const double Survey=FMath::Sin(T*.67);
        const double Sigh=.5+.32*Wave+.12*FMath::Sin(T*.39+.7);
        Ray.Pose("Maw",FRotator(FMath::Lerp(double(Spec.JawOpen),double(Spec.JawClose),Sigh),0.,0.));
        if(S.BeastId==2){
            Ray.Pose("Head",FRotator(.96*Wave,1.36*Survey,.23*Survey));
            for(int32 I=0;I<2;I++){
                const double Side=I?1.:-1.;
                const double Feel=FMath::Sin(2.47*T+.77*Side);
                Ray.Pose(I?"PalpS":"PalpP",FRotator(5.2*Feel,Side*2.9*Wave,-Side*3.8*Survey));
                Ray.Pose(I?"WristS":"WristP",FRotator(.72*Wave,Side*.95*Survey,0.));
                const FVector Axis=I?FVector(.68,.51,.51):FVector(-.24,-.92,.30);
                const double Gap=-(I?3.9:2.8)*(1.+FMath::Sin(T*.87+1.61*Side));
                Ray.Pose(I?"HookS":"HookP",FQuat(Axis.GetSafeNormal(),FMath::DegreesToRadians(Gap)).Rotator());
            }
            return;
        }
        const bool Eel=S.BeastId==1;
        Ray.Pose("Tongue",FRotator(1.4-2.8*Sigh,1.07*Survey,0.));
        if(Eel){
            Ray.Pose("NeckA",FRotator(1.7*Wave,2.4*Survey,.72*Wave));
            Ray.Pose("NeckB",FRotator(1.31*FMath::Sin(T*1.47-.49),2.27*FMath::Sin(T*.67-.57),-.86*Wave));
            Ray.Pose("NeckC",FRotator(.88*FMath::Sin(T*1.47-1.01),1.67*FMath::Sin(T*.67-1.15),-.82*Survey));
            for(int32 I=0;I<2;I++){
                const double Side=I?1.:-1.;
                const double Flare=.5+.42*FMath::Sin(T*1.47-.43+.21*Side);
                Ray.Pose(I?"FinS":"FinP",FRotator(1.85*Wave,-Side*4.2*Flare,Side*(2.-6.9*Flare)));
                Ray.Pose(I?"FanS":"FanP",FRotator(-1.11*Survey,-Side*3.3*Flare,Side*(4.4-8.7*Flare)));
                Ray.Pose(I?"ForeS":"ForeP",FRotator(2.3*Wave,Side*1.6*Survey,-Side*(4.7+1.1*Wave)));
                Ray.Pose(I?"WristS":"WristP",FRotator(-1.94*Wave,-Side*.93*Survey,0.));
            }
        }else Ray.Pose("Neck",FRotator(1.79*Wave,2.82*Survey,1.02*Survey));
        Ray.Pose("Head",FRotator(-1.23*Wave,1.23*FMath::Sin(T*.93-.37),-.5*Survey));
        static const FName Segments[]={"TailA","TailB","TailC","TailD","TailE","TailF","TailG","Fluke"};
        for(int32 I=0;I<(Eel?8:4);I++){
            const double Phase=T*(Eel?.97:.74)-I*.78;
            // The load-bearing coils yaw against the plinth. Roll is free
            // only in the four elevated joints of the long fluke.
            const double Twist=Eel&&I>=4?.86*FMath::Cos(Phase):0.;
            Ray.Pose(Segments[I],FRotator(0.,(Eel?2.71:4.23)*FMath::Sin(Phase),Twist));
        }
    }
}

void FTideStage::PoseRig(const FSounding& S,float Step)
{
    using namespace PoseMath;
    if(!Step&&Live&&S.Page==EWatch::Paused)return;
    const bool Museum=S.GalleryOpen(),Board=Cover(S);
    const bool Display=Board||Museum||!S.Physics.Ready;
    Speed=Animate(Speed,Display?0.f:FMath::Min(1.f,float(S.PilotV.Size2D())/18.f),Step,6.4f);
    if(Display){
        YardPose::Resting(Rig,S,Board);
        PoseLeft(S);
    }else FArticulation::Rig(Rig,S);
    Rig.Surface->SetVectorParameterValue("Impact",FLinearColor(S.Hidden?0.f:S.Hurt*.16f,S.Charge+S.Shock+S.Secondary*.36f,0,0));
    Rig.Hide(Museum&&S.Gallery!=0);
    if(S.Left==2){
        DashLight->SetWorldLocation(Rig.Point("Muzzle",FVector(0,0,-8.))*100.);
        DashLight->SetIntensity(float((S.Secondary*1706.+FCarriage(S).Recoil*4610.)*S.Extension));
    }else{
        DashLight->SetWorldLocation(Rig.Point("Press",S.Frame().Pad)*100.);
        DashLight->SetIntensity(980.f*(S.Charge+S.Shock));
    }
    WorkLamp->SetWorldLocation(Rig.Point("Head",FVector(30,-14,8))*100.);
    WorkLamp->SetIntensity(Board?1300.f:Museum?980.f:460.f);
}
void FTideStage::PoseBeast(const FSounding& S,float Step)
{
    using namespace PoseMath;
    const bool Museum=S.GalleryOpen(), Board=Cover(S);
    const bool Still=Museum&&!S.Anim;
    Depth=Animate(Depth,Museum||Board?0:S.Depth(),Step,S.Move==ELeviathan::Breach?24:5.4f);
    if(S.Physics.Ready&&!Board&&!Museum){
        FArticulation::Beast(Ray,S.Physics.Animal);
    }else{
        Ray.Place(Museum?FVector::ZeroVector:FVector(165,-95,-16),FRotator(0.,Board?161.:0.,0));
        for(const auto& Bone:Ray.Links)Ray.Pose(Bone.Key,FRotator::ZeroRotator);
        if(!Still)YardPose::Breathing(Ray,S);
        if(Museum&&S.BeastId==1){
            // Slight counter-turn lets the coiled tail and both gill fans
            // read together. Keep the lower load-bearing links planted.
            for(const FName Link:{FName("NeckC"),FName("Head")}){
                if(auto* Joint=Ray.Get(Link)){
                    auto Facing=Joint->GetRelativeRotation();
                    Facing.Yaw-=Link=="Head"?7.:9.;
                    Ray.Pose(Link,Facing);
                }
            }
            if(auto* Lobe=Ray.Get("Fluke")){
                auto Show=Lobe->GetRelativeRotation();
                Show.Yaw-=28.;
                Ray.Pose("Fluke",Show);
            }
        }
    }
    const float V=Still?.12f:FMath::Max(S.LastHit,S.Windup()*S.Windup());
    Ray.Surface->SetVectorParameterValue("Impact",FLinearColor(S.Hidden?0.f:S.LastHit*.34f,0,V+(S.Phase-1)*.21f,0));
    Ray.Hide(Museum&&S.Gallery!=1);
    Gill->SetWorldLocation(Ray.Point("Head",FVector(5,0,2))*100.);
    Gill->SetIntensity((Museum&&S.Gallery!=1)?0.f:156.f+1978.f*V);
}
void FTideStage::PositionEye(const FSounding& S,float Step)
{
    using namespace PoseMath;
    bool Cockpit=S.CameraMode==1 && !S.GalleryOpen() && !Cover(S) && S.Page!=EWatch::Sortie;
    const float T=S.Clock;
    FSeaProjection V;
    auto LookAt=[&](FVector A,FVector B,float FOV){
        V.At=A;V.Angles=(B-A).Rotation();V.FOV=FOV;
    };
    float Damp=.038f*S.Opt.Shake;
    if(Cover(S)){
        const float Arc=32+5.3*FMath::Sin(.21*T);
        FVector P=Rig.Point("Hull");
        const bool Creature=Preparation&&ThreatView;
        if(Creature)P=Ray.Point("Body")+FVector(0,0,S.BeastId==1?9:6);
        else P.Z=Preparation?(S.FrameId==2?33.:28.):(S.FrameId==1?39.7:44.1);
        const float Span=Preparation?(Creature?153.f:159.f):S.FrameId==1?121.f:92.f;
        FVector At=P+FRotator(Preparation?2.:-4.,(Creature?167.:8.)+Arc,0).Vector()*Span;
        FRotator To=(P-At).Rotation();
        To.Yaw-=Preparation?14.9:S.FrameId==1?10.7:11.7;
        V={At,To,Preparation?55.f:56.4f};
        if(Preparation)TideFraming::Compose(*this,V,S,true);
    }else if(S.GalleryOpen()){
        auto Target=FVector(S.Gallery==0?0:S.BeastId==1?-16:S.BeastId==0?-8:4,0,S.Height);
        if(S.Gallery==0 && S.Zoom<57.f && S.Height>47.f && FMath::Abs(S.Orbit)<68.f)Target.X=-6.5;
        if(S.EngineView){
            Target=.5*(Rig.Point("RotorP")+Rig.Point("RotorS"));
            if(S.FrameId==0)Target=.5*Target+.25*(Rig.Point("AuxP")+Rig.Point("AuxS"));
            if(S.FrameId==1)Target.Z-=3.67;
            if(S.Engine.Bank!=0){
                Target=Rig.Point(S.Engine.Bank<0?"RotorP":"RotorS");
                if(S.FrameId==0)Target=.5*(Target+Rig.Point(S.Engine.Bank<0?"AuxP":"AuxS"));
            }
            Target.Z+=S.Height-(S.FrameId==1?56.7f:60.f);
        }
        V.At=Target+FRotator(S.Elevation,S.Orbit-180.,0).Vector()*S.Zoom;
        V.Angles=(Target-V.At).Rotation();
        V.FOV=S.EngineView?(S.Engine.Bank==0?58.f:S.FrameId==1?57.f:S.FrameId==0?49.f:34.f):
            (S.Gallery==0?34.f:40.f);
        if(!S.EngineView)TideFraming::Compose(*this,V,S,false);
    }else if(S.Page==EWatch::Sortie){
        const float P=Ramp(0,1,S.PageTime/4.6f);
        FVector At=FMath::Lerp(S.Boat+FVector(48,-61,9),S.Pilot+FVector(-104,38,56),P);
        FVector Target=FMath::Lerp(S.Boat+FVector(0,0,12),S.Foe+FVector(0,0,15),P);
        LookAt(At,Target,71.f);
    }else if((S.Page==EWatch::Victory||S.Page==EWatch::Loss) && S.PageTime>1.12f){
        float P=Ramp(1.12f,4.2f,S.PageTime);
        Cockpit=false;
        const float Bearing=FMath::Lerp(S.CameraMode==2?142.f:218.f,36.f+5.f*FMath::Min(S.PageTime,12.f),P);
        const float HeightTarget=S.Page==EWatch::Loss&&S.Health<=0?17.f:S.FrameId==1?27.f:32.f;
        FVector Target=S.Pilot+FVector(0,0,FMath::Lerp(36.f,HeightTarget,P));
        const FVector At=Target+FRotator(FMath::Lerp(11.f,-3.f,P),S.Heading+Bearing,0).Vector()*FMath::Lerp(116.,161.,P);
        FRotator Toward=(Target-At).Rotation();
        Toward.Yaw-=P*14.f;
        V={At,Toward,FMath::Lerp(74.f,55.f,P)};
    }else if(S.CameraMode==3){
        // A high chase view for reading a moving front, facing seaward. Keep
        // world north steady, including across a lock change and on a kill.
        FBox Active(ForceInit);
        auto Include=[&](FVector Where){
            Where.Z=16.; Active+=Where;
        };
        Include(S.Pilot);Include(S.Foe);
        if(Fleet&&Fleet->Engaged){
            for(const auto& E:Fleet->Tracks)if(E.Boss>0)Include(E.Foe);
            for(int J=0;J<Fleet->Friends;J++)if(Fleet->Escorts[J].Health>0)Include(Fleet->Escorts[J].Pilot);
        }
        if(!S.Saved&&FVector::Dist2D(S.Boat,S.Pilot)<198.)Include(S.Boat);
        FVector Next=Active.GetCenter();Next.Z=21.;
        const auto Size=Active.GetExtent();
        const float Reach=FMath::Clamp(float(FMath::Max(156.+1.76*Size.X,148.+1.55*Size.Y)),232.f,535.f);
        if(ChartExtent<=0){TacticalCenter=Next;ChartExtent=Reach;}
        ChartExtent=FMath::FInterpTo(ChartExtent,Reach,Step,2.43f);
        TacticalCenter=FMath::VInterpTo(TacticalCenter,Next,Step,2.73f);
        LookAt(TacticalCenter+FVector(-.723,-.07,.735)*ChartExtent,TacticalCenter,77.f);
    }else if(S.CameraMode==4){
        V=FollowLaunch(S,Step);
    }else if(Cockpit){
        const auto Loc=Rig.Point("Head",BridgeOffset(S.FrameId));
        const float Dive=1.f-Ramp(32.,96.,S.Range());
        FVector FocusAt=FMath::Lerp(S.Physics.Animal.Target(false),S.Physics.Animal.Target(true),.59);
        if(S.Underwater())FocusAt=FMath::Lerp(S.Foe,S.SoundingPoint,.32);
        FocusAt.Z=FMath::Clamp(FocusAt.Z,1.,49.);
        const double RiseTo=FMath::Atan2(FocusAt.Z-Loc.Z,FMath::Max(20.,FVector::Dist2D(FocusAt,Loc)))*180./PI;
        const float Desired=S.Locked?FMath::Clamp(float(RiseTo)-1.37f,-51.f,18.f):S.Pitch;
        BridgePitch=InCab&&S.Locked?FMath::FInterpTo(BridgePitch,Desired,Step,6.82f):Desired;
        V={Loc,FRotator(BridgePitch,S.Heading,-S.RigLean*1.4),93.f+4.f*Dive};
    }else{
        ChartExtent=0.f;
        const float Span=FMath::Clamp((S.Range()-51.f)/183.f,0.f,1.f);
        const float A=FMath::Clamp(S.Range()/119.f,.15f,1.f);
        float Shoulder=S.CameraMode==2?1:-1;
        const float Clinch=1.f-Ramp(48.,107.,S.Range());
        float SideOffset=Shoulder*(FMath::Lerp(91.f,65.f,Span)+10.f*Clinch);
        if(S.FrameId==1)SideOffset+=Shoulder*7.f;
        const bool Group=S.Formation>0;
        float Distance=FMath::Lerp(65.f,108.f,Span)+(Group?19.f:0.f)+(S.FrameId==1?13.f:0.f);
        Distance-=23.f*Clinch;
        const float Lift=Group?6.8f:-4.4f;
        const float Lower=FMath::Lerp(16.7f,6.2f,Clinch);
        FVector Center=S.Pilot+FVector(0,0,49.+6.*(1-A)+Lift-Lower);
        FVector Loc=Center-S.Forward()*Distance+S.Broadside()*SideOffset;
        Loc.Y=FMath::Clamp(Loc.Y,-203.,203.);
        for(int32 Side:{-1,1}){
            const double Radius=FVector::Dist2D(Loc,FVector(-254,Side*169.,0.));
            if(Radius<91.)Loc.Y=FMath::Lerp(Side*117.,Loc.Y,FMath::SmoothStep(43.,91.,Radius));
        }
        FVector Target=S.Pilot+S.Forward()*FMath::Clamp(S.Range(),51.f,220.f);
        FRotator R(0,(Target-Loc).Rotation().Yaw,0);
        float ToPlayer=float((S.Pilot-Loc).Rotation().Yaw);
        R.Yaw=ToPlayer+FMath::FindDeltaAngleDegrees(ToPlayer,float(R.Yaw))*.577f;
        R.Pitch=S.Pitch-(1-A)*1.3f-1.25f-(Group?3.7f:0.f)+FMath::Lerp(7.8f,5.1f,Clinch);
        R.Roll=-S.RigLean*1.32;
        V={Loc,R,(Group?80.f:74.f)+S.Dash*7.f-S.Charge*3.1f-S.Flash*.81f};
    }
    if(!Cover(S)&&!S.GalleryOpen()){
        const auto Seat=S.Physics.Seat.Pos;
        const auto Factor=FMath::Clamp(Damp*3.1f,0.f,1.25f)*(Cockpit?1.:.63);
        V.Angles.Pitch+=Seat.X*Factor*1.6;
        V.Angles.Roll+=Seat.Y*Factor*1.9;
        V.At.Z+=Seat.Z*Factor*(Cockpit?.55:8.8);
        float Amp=Damp*(S.Jolt+S.Shake*1.41f);
        V.Angles.Pitch+=Amp*(1.41*FMath::Sin(T*35.)+.86*FMath::Cos(T*52.33));
        V.Angles.Yaw+=Amp*.78f*FMath::Sin(T*41.+1);
        V.Angles.Roll+=Amp*.86f*FMath::Sin(T*38.+1);
    }
    if(S.CameraMode!=3)ChartExtent=0.f;
    if(S.CameraMode!=4||S.Page!=EWatch::Battle)OnLaunch=false;
    if(S.CameraMode==4&&OnLaunch)V.At.Z=FMath::Max(V.At.Z,OceanState::Height(S,V.At,true)+2.09);
    if(SafetyView(S,V,Step)&&Controller&&Controller->PlayerCameraManager)
        Controller->PlayerCameraManager->SetGameCameraCutThisFrame();
    if(Survey>0){
        const FVector P=Boat.Point("Ferry");
        Cockpit=false;
        switch(Survey){
            case 1:LookAt({0.,-14.,12.},{70.,204.,39.},76);break;
            case 2:LookAt({-160.,29.,21.},{-253.,170.,42.},40);break;
            case 3:LookAt({-14.,83.,18.},{38.,246.,36.},43);break;
            case 4:LookAt({-56.,172.,9.},{-64.,218.,8.},54);break;
            case 5:LookAt({-28.,220.,29.},{-12.,294.,19.},65);break;
            case 6:LookAt({367.,128.,15.},{486.,221.,54.},58);break;
            case 7:LookAt(P+FVector(-74,39,18),P+FVector(0,0,10),43);break;
            case 8:LookAt(P+FVector(59,27,16),P+FVector(16,0,9),44);break;
            case 9:LookAt({107.,34.,62.},{176.,390.,90.},53);break;
            default:LookAt({302.,-8.,37.},{2111.,115.,46.},66);break;
        }
    }
    if(SeaView){
        Cockpit=false;
        FVector P=Boat.Point("Ferry");P.Z=S.Physics.Heave;
        auto Afloat=[&](FVector Point,double Height) {
            Point.Z=OceanState::Height(S,Point)+Height;
            return Point;
        };
        switch(SeaView){
            case 17:{
                const auto& Mach=S.Physics.Machine;
                const auto Axis=Mach.Bore.GetSafeNormal();
                const double Recover=FMath::SmoothStep(2.71,3.6,double(S.Elapsed));
                const FVector Guide=Rig.Point(TEXT("Fairlead"));
                const FVector Gun=Guide+Axis*4.4;
                const auto Lever=HighContactView?FVector(-6.,-21.,15.):FVector(11.-15.*Recover,-23.,4.7-4.*Recover);
                LookAt(Gun+Lever,Gun,50.f);
                break;
            }
            case 18:{
                const auto& Line=S.Physics.Line;
                const FVector Brow[]={FVector(-46.,-3.8,30.3),FVector(-26.,-3.4,40.5),FVector(-39.,-3.1,27.)};
                const FVector Start=S.Foe+Brow[S.FrameId];
                const double Blend=Line.Link>=0?FMath::SmoothStep(1.045,1.41,double(S.Elapsed)):0.;
                const FVector Grip=FMath::Lerp(Start,Line.Hook,Blend)-FVector(3.1,0.,0.);
                const double Slide=FMath::SmoothStep(.81,1.6,double(S.Elapsed));
                const auto Rail=HighContactView?FVector(-22.,-14.,17.):
                    FVector(-12.+4.3*Slide,-27.-1.8*Slide,2.1+2.4*Slide);
                LookAt(Grip+Rail,Grip,49.f);
                break;
            }
            case 19:{
                const auto Pair=(S.Pilot+S.Foe)*.5;
                const double Pan=FMath::SmoothStep(1.6,2.75,double(S.Elapsed));
                const auto Offset=HighContactView?FVector(-15.,-84.,174.):FVector(-31.+44.*Pan,-170.,35.-13.*Pan);
                LookAt(Pair+Offset,Pair+FVector(-5.,0.,31.),72.f);
                break;
            }
            case 16:{
                const FVector RailAim(-25.56,6.33,10.26);
                const auto Offset=HighContactView?FVector(-26.32,2.57,10.15):FVector(-25.21,2.03,11.42);
                LookAt(Boat.Point(TEXT("Ferry"),Offset),Boat.Point(TEXT("Ferry"),RailAim),52.f);
                break;
            }
            case 15:{
                const FVector Side[]={FVector(-16.9575,55.8383,97.9512),FVector(-2.6106,59.6825,118.7744),FVector(34.5664,69.6440,152.2318)};
                const FVector Drift=FMath::SmoothStep(1.72,4.,double(S.Elapsed))*(P-FVector(122.,92.,0.));
                const auto EyePoint=HighContactView?FVector(83.8498,72.2834,172.1582):Side[S.Region];
                LookAt(EyePoint+Drift,FVector(118.,92.,14.)+Drift,84.f);
                break;
            }
            case 1:LookAt(Afloat(P+FVector(-73,-32,0),2.5),P+FVector(0,0,7),50);break;
            case 2:LookAt(Afloat(P+FVector(-51,-16,0),4.4),P+FVector(-19,0,2.5),56);break;
            case 3:LookAt(Afloat(S.Pilot+FVector(47,31,0),13),S.Pilot+FVector(0,0,2),53);break;
            case 4:LookAt(S.Pilot+FVector(20,-178,36),S.Pilot+FVector(32,0,29),54);break;
            case 5:LookAt(Afloat(S.Pilot+FVector(38,-111,0),3.3),S.Pilot+FVector(32,0,27),74);break;
            case 6:LookAt(Afloat(S.Foe+FVector(80,-50,0),8.8),S.Foe+FVector(248,8,-6),71);break;
            case 7:{
                const double Cut=FMath::SmoothStep(.47,2.27,double(S.Elapsed));
                const double Land=FMath::SmoothStep(2.35,3.86,double(S.Elapsed));
                const double Gain=Cut-.38*Land;
                LookAt(Afloat(S.Pilot+FVector(64.+Gain*7.,-131.+Gain*40.,6.),6.3+6.9*Gain),
                       S.Pilot+FVector(21.+Gain*16.,-8.,31.-19.*Gain),float(75.-20.*Gain));break;
            }
            case 8:LookAt(Afloat({137.-S.Elapsed*3.8,-133.,0},11.8),S.Foe*.46+FVector(8,0,27),70);break;
            case 11:{
                // Keep the horizon independent of the colliding shoulders.
                const double Fall=FMath::SmoothStep(1.2,2.4,double(S.Elapsed))-
                    FMath::SmoothStep(2.6,3.8,double(S.Elapsed));
                const double Sweep=FMath::SmoothStep(.5,7.6,double(S.Elapsed));
                const FVector Centre=.61*S.Pilot+.39*S.Foe;
                const double Back=FMath::Clamp(113.+S.Range()*.47,145.,192.);
                // The horn projects over the left wrist in a low tracking
                // shot. Ease out to the beam as the pilot steps round it.
                const auto Offset=S.FrameId==0?
                    FVector(-24.+125.*Sweep,-Back+16.*Sweep,55.-22.*Sweep):
                    FVector(-80.+97.*Sweep,-Back,37.-24.*Sweep);
                LookAt(Centre+Offset,Centre+FVector(0.,0.,S.FrameId==2?32.-8.*Fall:30.-8.*Fall),67.f);
                break;
            }
            case 12:{
                const double Sweep=FMath::SmoothStep(0.,4.4,double(S.Elapsed));
                const FVector Aim=.55*S.Pilot+.45*S.Foe;
                const double Lift=S.FrameId==1?FMath::SmoothStep(.38,1.07,double(S.Elapsed))*
                       (1.-FMath::SmoothStep(1.66,2.34,double(S.Elapsed))):0.;
                // Keep the extended hook and the shroud clear of the top
                // of frame as the head travels through the lift.
                const double Crown=S.FrameId==2?FMath::SmoothStep(.37,.94,double(S.Elapsed))*
                       (1.-FMath::SmoothStep(1.96,2.63,double(S.Elapsed))):0.;
                LookAt(Aim+FVector(106.-135.*Sweep,-139.-6.*Sweep-21.*Lift-19.*Crown,16.+18.*Sweep),
                       Aim+FVector(0.,0.,32.+9.*Lift+5.*Crown),69.f);
                break;
            }
            case 13:{
                const double Course=FMath::SmoothStep(.12,4.6,double(S.Elapsed));
                const FVector Aim=P*.51+S.Pilot*.49;
                LookAt(Aim+FVector(149.-19.*Course,13.+67.*Course,29.-11.*Course),
                       Aim+FVector(0.,0.,S.FrameId==2?31.:27.),69.f);
                break;
            }
            case 14:{
                const double Course=FMath::SmoothStep(.1,4.9,double(S.Elapsed));
                const FVector Track=S.Region==0?FVector(-66.,-139.,0.):S.Region==1?FVector(152.,-61.,0.):FVector(-78.,-135.,0.);
                const FVector Aim=P*.68+S.Foe*.32;
                LookAt(Aim+Track.RotateAngleAxis(-8.+17.*Course,FVector::UpVector)+FVector(0.,0.,27.-18.*Course),
                       Aim+FVector(0.,0.,S.Region==1?29.:21.),66.f);
                break;
            }
            case 10:{
                const double Run=FMath::SmoothStep(1.4,5.8,double(S.Elapsed));
                const double Second=FMath::SmoothStep(7.5,12.4,double(S.Elapsed));
                const FVector Side=FVector(62.-143.*Run+162.*Second,-141.+8.*Run-17.*Second,0.);
                LookAt(Afloat(S.Pilot+Side,11.4+7.8*Run),S.Pilot+FVector(8.+6.*Second,0.,S.FrameId==2?32.:27.),float(67.+3.*Second));
                break;
            }
            case 9:{
                const FVector Offset=S.Region==0?FVector(-38.,-138.,0.):S.Region==1?FVector(-135.,0.,0.):FVector(-78.,-117.,0.);
                LookAt(Afloat(P+Offset.RotateAngleAxis(1.4*S.Elapsed,FVector::UpVector),8.3),.32*S.Foe+.68*P+FVector(0,0,20.),71);break;
            }
        }
    }
    if(HighContactView&&SeaView>=11&&SeaView<=14){
        const auto P=Boat.Point("Ferry");
        const FVector Pair=SeaView<=12?(S.Pilot+S.Foe)*.5:SeaView==13?(S.Pilot+P)*.5:(S.Foe+P)*.5;
        const auto Altitude=SeaView==11?196.+S.Range()*.24:SeaView==13?193.:224.;
        const auto Shift=SeaView==13?FVector(49.,-12.,0.):FVector(-14.,-58.,0.);
        LookAt(Pair+Shift+FVector(0.,0.,Altitude),Pair+FVector(0.,0.,21.),68.f);
    }
    if(SeaView>=11&&SeaView<=14&&S.Elapsed>.045f&&Step>0.f){
        const double Respond=1.-FMath::Exp(-8.2*Step);
        V.At=FMath::Lerp(Lens.At,V.At,Respond);
        V.Angles=FQuat::Slerp(Lens.Angles.Quaternion(),V.Angles.Quaternion(),Respond).Rotator();
    }
    Lens=V;
    Eye->SetActorLocationAndRotation(V.At*100.,V.Angles);
    Eye->GetCameraComponent()->SetFieldOfView(V.FOV);
    Eye->GetCameraComponent()->PostProcessSettings.VignetteIntensity=.31f+.18f*S.Hurt;
    Sky->SetWorldLocation(V.At*100.);
    Cabin.Hide(!Cockpit);
    FrontGlass->SetVisibility(Cockpit);
    // Mask the exterior helmet on this player's camera only. The water
    // capture and all of the other operators still need the complete mech.
    UPrimitiveComponent* Wanted=Cockpit?Rig.Get("Head"):nullptr;
    if(Controller&&InteriorMask.Get()!=Wanted){
        if(InteriorMask.IsValid())Controller->HiddenPrimitiveComponents.Remove(InteriorMask);
        InteriorMask=Wanted;
        if(Wanted)Controller->HiddenPrimitiveComponents.AddUnique(InteriorMask);
    }
    InCab=Cockpit;
    if(Cockpit){
        auto CockpitAttitude=V.Angles;
        CockpitAttitude.Pitch-=S.Physics.Seat.Pos.X*Damp*1.2;
        CockpitAttitude.Yaw+=S.Physics.Seat.Pos.Y*Damp*1.4;
        CockpitAttitude.Roll+=S.RigLean*.64+(S.Shake+S.Jolt)*FMath::Sin(T*27.)*.56*Damp;
        Cabin.Place(V.At,CockpitAttitude);
        Instruments(S);
        FrontGlass->SetWorldLocationAndRotation(V.At*100.,V.Angles);
        Binacle->SetWorldLocation((V.At+V.Angles.Vector()*.6+FVector(0,0,.46))*100.);
    }
    Binacle->SetIntensity(Cockpit?(S.FrameId==0?1.06f:S.FrameId==1?1.42f:.68f):0);
    if(Cockpit)Binacle->SetLightColor(S.FrameId==0?FLinearColor(1,.71f,.49f):S.FrameId==1?FLinearColor(.89f,.884f,.95f):FLinearColor(.66f,.871f,1));
}
void FTideStage::Refresh(FSounding& S,float Step)
{
    using namespace PoseMath;
    if(!Live)return;
    SelectRegion(S.Region);
    SelectModels(S.FrameId,S.BeastId);
    PoseRig(S,Step);
    if(Cover(S)||S.GalleryOpen()||S.Page==EWatch::Sortie)S.Engine.Advance(S,Step);
    S.Engine.Apply(Rig,S);
    PoseBeast(S,Step);
    PoseYard(S,Step);
    const bool Museum=S.GalleryOpen();
    const bool Menu=Cover(S);
    if(Menu && Preparation){
        Rig.Hide(ThreatView);
        Ray.Hide(!ThreatView);
        if(ThreatView)Ray.Place(FVector(24,-24,5),FRotator(0,161,0));
        else Rig.Place(FVector(-62,8,-4),FRotator(0,11,0));
    }
    PositionEye(S,Step);
    Hawsers(S);
    const bool Polar=!Museum&&S.Region==1, Ember=!Museum&&S.Region==2;
    FLinearColor Sector(Polar?1.f:0.f,Ember?1.f:0.f,0.f,0.f);
    float Light=Museum?0:S.Lightning*(Menu?.29f:.65f)*(Polar?.25f:Ember?.46f:1.f);
    Dome->SetVectorParameterValue("Sector",Sector);
    Sea->SetVectorParameterValue("Sector",Sector);
    for(auto* A:Alloys) A->SetVectorParameterValue("Sector",Sector);
    float Clock=S.Clock;
    FLinearColor State(Clock,Light,Museum?-1:OceanState::WaveScale(S),Museum&&S.Clay?1:0);
    for(auto* M:Alloys)M->SetVectorParameterValue("Tide",State);
    auto SkyState=State;
    SkyState.G=Menu?FMath::Max(.48f+.16f*FMath::Cos(S.Clock*3.18f),S.Lightning):S.Lightning;
    SkyState.B=Menu?4.f:State.B;
    Dome->SetVectorParameterValue("Tide",SkyState);
    Windshield->SetVectorParameterValue("Tide",State);
    Windshield->SetVectorParameterValue("Sector",Sector);
    CastChecked<UMaterialInstanceDynamic>(Mist)->SetVectorParameterValue("Tide",State);
    Sea->SetVectorParameterValue("Tide",State);
    if(!Museum)TransferWater(S);
    Sky->SetVisibility(true);
    Ocean->SetVisibility(!Museum);
    if(Museum!=Showcase){
        Showcase=Museum;Fog->SetVisibility(!Museum);
        Plinth->SetVisibility(Museum);
    }
    if(Museum){
        Plinth->SetWorldLocation(FVector(0.,0.,S.Gallery==0?-.8:-1800.8));
        TideFraming::RestingShadow(*this,S);
    }
    float KeyLevel=Menu?1.77f:2.24f, RimLevel=Menu?1.41f:2.17f;
    auto KeyTone=FLinearColor(.762f,.839f,1.f), EdgeTone=FLinearColor(1.f,.621f,.445f);
    FRotator Sun(-41.,51.,0.),Side(-19.,-155.,0.);
    auto MistTone=FLinearColor(.053f,.092f,.149f);
    float MistDensity=.038f;
    if(Museum) {
        KeyLevel=3.43f;
        RimLevel=1.61f;
        KeyTone=FLinearColor(1.f,.951f,.911f);
        EdgeTone=FLinearColor(.799f,.866f,1.f);
        Sun=FRotator(-51.,-140.,0.);
        Side=FRotator(-21.,27.,0.);
        if(S.Gallery==1){
            Sun=FRotator(-41.,S.BeastId==2?-148.:-194.,0.);
            Side=FRotator(-26.,74.,0.);
            KeyLevel=S.BeastId==2?3.14f:3.26f;RimLevel=2.12f;
            KeyTone=FLinearColor(1.f,.947f,.883f);
            EdgeTone=FLinearColor(.794f,.882f,1.f);
        }
    }else if(Polar){
        KeyLevel=4.24f;
        RimLevel=2.89f;
        KeyTone=FLinearColor(1.f,.953f,.885f);
        EdgeTone=FLinearColor(.53f,.791f,1.f);
        Sun=FRotator(-28.,122.,0.);
        Side=FRotator(-42.,-51.,0.);
        MistTone=FLinearColor(.391f,.576f,.671f);
        MistDensity=.025f;
    }else if(Ember){
        KeyLevel=4.86f;
        RimLevel=2.18f;
        KeyTone=FLinearColor(1.f,.686f,.426f);
        EdgeTone=FLinearColor(.68f,.792f,1.f);
        Sun=FRotator(-18.,-161.,0.);
        Side=FRotator(-43.,43.,0.);
        MistTone=FLinearColor(.284f,.213f,.191f);
        MistDensity=.031f;
    }
    // The inspection sweep and the sky use the same linear radiance. Keep
    // atmospheric scattering off even if an inspector rebuilds the fog proxy.
    Fog->SetFogDensity(Museum?0.f:MistDensity);
    Fog->SetFogInscatteringColor(MistTone);
    Key->SetIntensity(KeyLevel+Light*3.61f);
    Rim->SetIntensity(RimLevel+Light*3.22f);
    Key->SetLightColor(KeyTone);
    Rim->SetLightColor(EdgeTone);
    Key->SetWorldRotation(Sun);
    Rim->SetWorldRotation(Side);
    Zap->SetWorldLocation(S.LastStrike*100.);
    Zap->SetIntensity(S.Flash*16405.f);
    if(Feedback)S.Engine.Eject(Rig,S,*Feedback,Step);
    Effects(S,Step);
}

void FTideStage::PoseLeft(const FSounding& S)
{
    FArticulation::Left(Rig,S);
}

void FArticulation::Left(const FBoneSet& Parts,const FSounding& S)
{
    PoseHands::Left(Parts,S);
}
