#include "Sounding.h"
#include "JointSolve.h"

namespace Carapace
{
    bool CapturePalm(FSounding& S,const FMachine& Previous,const FSwimmer& Before,FBlow& Contact);
}

namespace LoadResponse
{
    static void Fade(float& Value,float Amount){Value=FMath::Max(0.f,Value-Amount);}

    // A valve has finite flow and cannot reverse a loaded piston in a single
    // tick. Integrate travel with a damped spring and separate acceleration
    // and stroke-speed limits. End stops arrest residual energy at each end.
    static void Piston(float& Position,float& Velocity,float Goal,float Dt,float Frequency,float Speed,float Acceleration)
    {
        const float K=Frequency*Frequency;
        const float Request=(Velocity+Dt*K*(Goal-Position))/(1.f+Dt*(1.85f*Frequency+K*Dt));
        const float Prior=Velocity;
        Velocity+=FMath::Clamp(Request-Velocity,-Acceleration*Dt,Acceleration*Dt);
        Velocity=FMath::Clamp(Velocity,-Speed,Speed);
        Position+=Dt*(Velocity+Prior)*.5f;
        if(Position<=0.f||Position>=1.f){
            Position=FMath::Clamp(Position,0.f,1.f);
            Velocity=0.f;
        }
    }

    // Time spent in the approach and recovery is real simulation time. Neither
    // firing nor changing targets carries an old input through a knockdown.
    static void Recover(FSounding& S,FOrder& Order,float Dt,bool Fallen)
    {
        auto& M=S.Physics.Motion;
        const bool Assist=Order.Anchor||Order.Dash;
        if(Order.Dash&&M.DownTime>0&&S.Drive>=12.f){
            S.Drive-=12.f;
            M.RiseTime=.58f;
        }
        const float Rate=M.RiseTime>0?2.43f:Assist?1.62f:1.f;
        Fade(M.RiseTime,Dt);
        if(!Fallen)Fade(M.DownTime,Dt*(M.Down>.65f?Rate:1.f));
        const float Rise=Fallen?0.f:FMath::Clamp(1.f-M.DownTime/.83f,0.f,1.f);
        const float Sink=Fallen?1.f:1.f-FMath::SmoothStep(.031f,.877f,Rise);
        const float Servo=float(S.Frame().Servo);
        Piston(M.Down,M.FallRate,Sink,Dt,10.8f+.85f*Rate,
            (Sink>M.Down?1.92f:2.06f)+.14f*Rate,11.2f+1.35f*Servo);
        M.Rise=FMath::FInterpTo(M.Rise,float(TideIK::Window(.08,.44,.63,1.,Rise)),Dt,14.f);
        if(!M.Recovering()&&!Fallen)return;
        Order=FOrder();
        S.Charge=S.Secondary=S.Sweep=S.Recoil=S.Dash=0.f;
        S.Drawn=false;
        S.Physics.Fire=false;
        S.PilotV*=FMath::Exp(-Dt*4.);
    }
}

void FDynamics::ReleaseGrip(float Lockout)
{
    Motion.HeldPart=-1;
    PendingPalm=FBlow{};ClosingTime=0.f;
    Motion.GripTime=Motion.GrabWindow=0;
    Motion.Grip=FVector::ZeroVector;
    Motion.HoldSpan=FVector::ZeroVector;
    Motion.HandSpring=0.f;
    GripDemand=FVector::ZeroVector;
    Motion.GrabDelay=FMath::Max(Motion.GrabDelay,Lockout);
    Motion.GrabRequested=false;
    Motion.ImpactArmed=false;
}

void FDynamics::Command(FSounding& S,FOrder& Order,float Dt)
{
    using namespace LoadResponse;
    auto& M=Motion;
    Fade(M.GrabDelay,Dt);Fade(M.ThrowTime,Dt);Fade(M.ComboTime,Dt);Fade(M.PunchBuffer,Dt);
    Fade(M.CounterStroke,Dt*1.94f);
    Fade(M.Flinch,Dt*2.6f);Fade(M.Rebound,Dt*4.56f);
    Fade(M.Start,Dt*4.f);Fade(M.Brake,Dt*3.7f);
    M.FlinchAge+=Dt;
    if(M.FlinchAge>2.1f)M.Stability=FMath::Min(1.f,M.Stability+Dt*.054f);
    if(!M.ComboTime&&!S.Recoil)M.ComboStep=0;
    if(!M.ThrowTime)M.Throwing=false;
    Recover(S,Order,Dt,false);

    const float Lateral=float(S.PilotV|S.Broadside());
    const float Ahead=float(S.PilotV|S.Forward());
    const float Speed=float(S.PilotV.Size2D());
    const float Amount=FMath::Min(1.f,FMath::Sqrt(Order.Right*Order.Right+Order.Forward*Order.Forward));
    const float Approach=Lateral*Order.Right+Ahead*Order.Forward;
    if(Amount>.35f&&Speed<1.2f)M.Start=1.f;
    if(Speed>7.1f&&Approach<Speed*.32f)M.Brake=FMath::Clamp(Speed/19.f,0.f,1.f);
    M.StepLoad=FMath::FInterpTo(M.StepLoad,M.Start,Dt,12.6f);
    M.SideCut=FMath::FInterpTo(M.SideCut,Order.Right*(1.f-FMath::Abs(Order.Forward)*.5f),Dt,6.1f);
    const bool Low=Order.Crouch&&S.Dash<=0&&!Order.Dash&&!M.Recovering()&&S.Stun<=0;
    M.LowTime=Low&&Amount<.11f&&Speed<2.8f?M.LowTime+Dt:0.f;
    const float Knee=Low&&!M.Grappling()?FMath::SmoothStep(.54f,1.25f,M.LowTime):0.f;
    const float Servo=float(S.Frame().Servo);
    Piston(M.Kneel,M.KneelRate,Knee,Dt,13.7f*Servo,2.f,12.f);
    Piston(M.Crouch,M.CrouchRate,Low?1.f:0.f,Dt,15.6f*Servo,3.16f,22.f);

    if(M.HeldPart>=0&&(S.Stun>0||S.Underwater()||S.Left!=0||S.Requested!=0||Order.Want>0||M.Recovering())){
        ReleaseGrip(.61f);
        M.ThrowTime=0;M.Throwing=false;
    }
    if(M.HeldPart>=0&&!M.ThrowTime&&(Order.Grab||Order.Punch||Order.Charge)){
        if(M.HeldPart<Animal.Num){
            M.ThrowTime=.73f;M.Throwing=true;M.ImpactArmed=true;
            M.ReleasePoint=Animal.Point(M.HeldPart,M.Grip);
            const FVector Side=S.Broadside()*FMath::Clamp(double(Order.Right)*1.16+.28,-1.,1.);
            M.ThrowDirection=(S.Forward()+Side).GetSafeNormal2D();
            S.Emit(EBeat::Servo,Machine.Palm,1.07f);
        }else ReleaseGrip(.6f);
    }else if(Order.Grab&&!M.Grappling()&&!M.GrabRequested&&!M.GrabDelay&&
        S.Recoil<.3f&&S.Sweep<.25f&&!S.Stun&&!S.Dash&&!M.Recovering()){
        if(S.Linked)S.DropLine(.24f);
        if(S.Left!=0||S.Requested!=0)S.Select(0);
        M.GrabRequested=true;M.GrabDelay=.19f;
        S.Charge=S.Secondary=0;S.Drawn=false;
    }
    if(M.GrabRequested){
        if(Order.Want>0||S.Requested!=0||S.Stun>0||M.Recovering())ReleaseGrip(.2f);
        else if(!S.Switching()&&!Line.Live&&!S.Linked&&S.Recoil<=0&&S.Sweep<=0){
            M.GrabRequested=false;M.GrabWindow=.64f;
            S.Emit(EBeat::Servo,Machine.Palm,.68f);
        }
    }
    // A weapon request also cancels fingers which are still closing.
    // A catch here would otherwise survive into the first recoil-slide pose.
    if(M.GrabWindow>0&&(S.Left!=0||S.Requested!=0||Order.Want>0))ReleaseGrip(.2f);
    if(M.GrabWindow>0){
        Fade(M.GrabWindow,Dt);
        if(M.GrabWindow<=0){
            M.GrabDelay=.34f;S.Say(ESignal::Miss,.71f);
        }
    }
    const bool Holding=M.Grappling()||M.GrabRequested;
    const bool Pull=M.GrabWindow>0||M.HeldPart>=0||M.ThrowTime>.14f;
    M.GrabReach=FMath::FInterpTo(M.GrabReach,Pull?1.f:0.f,Dt,Pull?12.3f:7.31f);
    if(Holding){
        Order.Line=Order.Harpoon=Order.Charge=Order.Punch=Order.Dash=false;
        S.Charge=0;M.PunchBuffer=0;
    }
    const bool Running=Order.Sprint&&Amount>.20f&&!Order.Anchor&&!Order.Crouch&&!Holding&&
        !M.Recovering()&&S.Stun<=0&&M.Down<.08f&&M.Kneel<.25f;
    // A held guard or crouch can catch a committed running dash. During
    // the initial launch ordinary taps still get their full impulse.
    if(M.RunHold>=.19999f&&!Running)S.Dash=0.f;
    M.RunHold=Running?FMath::Min(600.f,M.RunHold+Dt):0.f;
    M.Run=FMath::FInterpConstantTo(M.Run,M.RunHold>=.19999f?1.f:0.f,Dt,
        Running?3.46f*Servo:5.1f*Servo);
    if(M.Recovering()||S.Stun>0||S.Dash>0){M.PunchBuffer=0;return;}
    // Retain one press arriving during the last part of a return stroke.
    if(Order.Punch&&S.Recoil>0&&S.Recoil<.249f)M.PunchBuffer=.261f;
    if(!S.Recoil&&M.PunchBuffer>0){Order.Punch=true;M.PunchBuffer=0;}
}

// A dash is an edge-triggered burst. A sustained command takes over only
// after the loaded foot has accepted weight, so a short tap keeps exactly
// the same clearance and cooldown as before.
void FDynamics::Propel(FSounding& S,FVector Choice,float Power,float Dt)
{
    auto& M=Motion;
    const auto& Spec=S.Frame();
    const auto& Gear=FRunningGear::For(S.FrameId);
    const float Run=FMath::SmoothStep(0.f,1.f,M.Run);
    const bool Intent=M.RunHold>=.19999f;
    const float Amount=float(Choice.Size2D());
    const FVector Heading=Choice.GetSafeNormal2D();
    const float Forward=float(Heading|S.Forward());
    const float Lateral=float(Heading|S.Broadside());
    const float Directional=1.f-(1.f-Gear.SideRatio)*Lateral*Lateral-
        (1.f-Gear.ReverseRatio)*FMath::Square(FMath::Min(0.f,Forward));
    const float Speed=float(S.PilotV.Size2D());
    const float Alignment=float(S.PilotV.GetSafeNormal2D()|Heading);
    // A direction reversal first loads the planted leg. The residual brake
    // stays live after key-up long enough to turn the hull into the new step.
    const bool Arrest=(S.Dash<=0||!Intent)&&(M.Run>0.f||M.RunBrake>.12f)&&Speed>2.f&&
        (!Intent||Alignment<.48f||Speed>Gear.Cruise*Amount*Directional+4.f);
    const float Press=Arrest?FMath::Clamp((Speed-2.f)/(Gear.Cruise*.49f),0.f,1.f):0.f;
    M.RunBrake=FMath::FInterpConstantTo(M.RunBrake,Press,Dt,Press>M.RunBrake?8.2f:3.6f);
    const float Reserve=FMath::SmoothStep(4.f,28.f,S.Drive);
    // The power plant can sustain walking. Full song costs accumulator charge,
    // then settles continuously to a slower run; the guard circuit keeps a reserve.
    if(!S.Dash&&!S.Fastened){
        if(Intent){
            const float Demand=Gear.Energy*Run*Amount*Reserve*FMath::Clamp(Speed/Gear.Cruise,0.f,1.f);
            S.Drive=FMath::Max(0.f,S.Drive-Dt*Demand);
        }else if(S.SprintDelay<=.49f)S.Drive=FMath::Min(100.f,S.Drive+Dt*(S.Opt.Level==2?11.f:15.5f));
    }
    const float Low=(1.f-.51f*M.Crouch)*(1.f-.42f*M.Kneel);
    const float Drag=M.HeldPart>=0?.84f:M.Throwing?.46f:1.f;
    const float Walk=float(Spec.Advance);
    const float Gain=Run*(.26f+.74f*Reserve);
    const float TopSpeed=(Walk+Gain*(Gear.Cruise*Directional-Walk))*Power*Low*Drag*(1.f-S.Brace*.94f)*(S.Stun>0?.16f:1.f);
    const FVector Target=Choice*TopSpeed;
    // Keep the tap's launch curve intact, even while a hold is recognized.
    if(S.Dash>.39f&&Intent)
        S.PilotV=FMath::VInterpTo(S.PilotV,Choice*(Walk*Power*Low*Drag),Dt,3.61f);
    else if((Run>0.f||M.RunBrake>0.f)&&!M.Recovering()){
        // Limit the magnitude of the traction vector, not each horizontal
        // component. Diagonal cuts cannot buy a second set of actuators.
        const float Rate=Arrest?Gear.ArrestRate:Gear.AdvanceRate;
        const double Blend=FMath::Min(1.,double(Dt)*(Arrest?10.:7.5)*Spec.Servo);
        S.PilotV+=((Target-S.PilotV)*Blend).GetClampedToMaxSize2D(Rate*Dt);
    }else S.PilotV=FMath::VInterpTo(S.PilotV,Target,Dt,S.Fastened?6.4f:3.61f);
    if(S.Dash>0){
        const double T=FMath::Clamp(1.-double(S.Dash)/.72,0.,1.);
        const double Thrust=FMath::SmoothStep(0.,.13,T)*(1.-FMath::SmoothStep(.61,1.,T));
        const double Lift=1.+.28*FMath::SmoothStep(.04,.26,T)*(1.-FMath::SmoothStep(.42,.66,T));
        const FVector Boost=S.DashVec*((17.+(Spec.Burst*Lift-17.)*Thrust)*Power);
        const double HandOver=double(Run)*FMath::SmoothStep(.445,.93,T);
        S.PilotV=FMath::VInterpTo(S.PilotV,FMath::Lerp(Boost,Target,HandOver),Dt,float(16.4*Spec.Servo));
    }
    const FVector Travel=S.PilotV.GetClampedToMaxSize2D(Gear.Cruise)/Gear.Cruise;
    const float Weight=Run*(1.f-.69f*M.RunBrake)*(1.f-M.Down);
    const float Response=float(8.4*Spec.Servo);
    M.RunLean=FMath::FInterpTo(M.RunLean,float(Travel|S.Forward())*Weight,Dt,Response);
    M.RunBank=FMath::FInterpTo(M.RunBank,float(Travel|S.Broadside())*Weight,Dt,Response);
}

void FDynamics::Rebound(FSounding& S,float Amount,bool Deflected)
{
    auto& M=Motion;
    FVector Away=S.Foe-S.Pilot;
    if(LastContact.Hit()&&S.Move!=ELeviathan::Ring)Away=LastContact.At-S.Pilot;
    // Side selection has a narrow neutral zone (0.5% of the hip span).
    // Hold the loaded damper through tracking jitter. The physical torque
    // below still uses the exact lever and incoming vector at the contact.
    const double SideLoad=Away|(FVector::UpVector^S.Forward());
    const double CentreBand=S.Frame().Hip.Y*.005;
    if(FMath::Abs(SideLoad)>CentreBand)M.ImpactSide=SideLoad>0.?1.f:-1.f;
    M.HitSide=M.ImpactSide>0.f?1:0;
    const float Mass=float(S.Frame().Mass/3260.);
    const float Load=FMath::Clamp(Amount/(25.f*FMath::Sqrt(Mass)),.14f,1.44f);
    M.Flinch=Deflected?.16f:S.Fastened?.24f:Load;
    M.FlinchAge=0;
    // The palm and cockpit take the initial beat immediately. Excite a
    // separate hydraulic circuit at the contact lever, which keeps ringing
    // after a release or target change. Body angles themselves never jump.
    const bool SurfaceHit=LastContact.Hit()&&S.Move!=ELeviathan::Ring;
    const FVector Arm=SurfaceHit?LastContact.At-Machine.Spine.GetLocation():FVector::ZeroVector;
    const FVector Incoming=SurfaceHit?LastContact.Direction.GetSafeNormal():-Away.GetSafeNormal();
    const double Leverage=FMath::Clamp((Arm^Incoming).Z/28.,-1.,1.);
    const double Pulse=M.Flinch*23.*FMath::Clamp(.94+Arm.Z*.009,.72,1.26);
    const FVector DamperAxis(1.,M.ImpactSide*.72-(Incoming|S.Broadside())*.28,Leverage);
    Damper.Rate=(Damper.Rate+DamperAxis*Pulse).GetClampedToMaxSize(43.);
    Carrier.Rate.X+=M.Flinch*37.;
    Carrier.Rate.Y+=M.Flinch*M.ImpactSide*51.;
    Seat.Rate.Y+=M.Flinch*M.ImpactSide*7.;
    if(Deflected){
        M.Stability=FMath::Min(1.f,M.Stability+.37f);
        ++M.Reversals;
        return;
    }
    if(S.Fastened)return;
    ReleaseGrip(.53f);M.ThrowTime=0.f;M.Throwing=false;
    Fire=false;M.PunchBuffer=0;
    M.Stability=FMath::Max(0.f,M.Stability-Load*.51f);
    const bool HardHit=(S.Move==ELeviathan::Breach||S.Move==ELeviathan::Rush)&&S.Drive<28.f;
    if(!M.Recovering()&&(HardHit||M.Stability<.13f||S.Health<=Amount)){
        M.DownTime=M.FallSpan=1.69f+.31f*FMath::Clamp(Mass,.62f,1.67f);
        M.Stability=.74f;M.Falls++;M.LowTime=M.ComboTime=0.f;
        M.RiseTime=0;M.ComboStep=0;
        M.Run=M.RunHold=M.RunBrake=0.f;
        S.Recoil=S.Sweep=S.Charge=S.Secondary=S.Dash=0;
        S.Drawn=false;S.Slammed=true;S.Cut=true;
        S.Emit(EBeat::Servo,Machine.Spine.GetLocation(),1.28f);
    }
}

void FDynamics::HandleGrip(FSounding& S,float Dt,const FMachine& Last,const FSwimmer& Before)
{
    auto& M=Motion;
    if(M.HeldPart<0){
        if(M.GrabWindow<=0||M.GrabReach<.23f||S.Left!=0||S.Requested!=0||S.Underwater()||S.Range()>83.f)return;
        FBlow Hit;
        const double Width=S.FrameId==1?1.72:S.FrameId==2?1.16:1.31;
        for(double X:{-1.,0.,1.}){
            const FVector Local=S.Frame().Pad+FVector(Width*X,-.71,-.38);
            const FVector Start=Last.LeftHand.TransformPosition(Local);
            const FVector End=Machine.LeftHand.TransformPosition(Local);
            Structures(S,Start,End,Width,Hit);
            // The actual moving hand is tested against the live mesh below.
        }
        if(Hit.Obstacle()){
            ReleaseGrip(.48f);
            Deflect(S,Hit,.58f);
            S.Say(ESignal::Miss,.69f);return;
        }
        const float Remaining=M.GrabWindow;
        if(!Carapace::CapturePalm(S,Last,Before,Hit))return;
        ClosingTime=Remaining;
        // Reserve the local anchors. Other pilots and running cables still
        // have to clear this closure before a catch can consume the stroke.
        PendingPalm=Hit;
        // Track the capture in world axes. If the pilot sidesteps while
        // keeping lock, the desired offset must not yaw with the camera.
        M.HoldSpan=S.Foe-S.Pilot;
        M.HoldSpan.Z=0.;
        return;
    }
    if(M.HeldPart>=Animal.Num||S.Move==ELeviathan::Sunk||S.Underwater()||S.Stun>0){
        ReleaseGrip(.64f);M.ThrowTime=0.f;M.Throwing=false;
        return;
    }
    M.GripTime+=Dt;
    const FVector Point=Animal.Point(M.HeldPart,M.Grip);
    const FVector Coupling=Machine.LeftHand.TransformPosition(M.HandContact);
    const FVector Offset=Point-Coupling;
    const double Gap=Offset.Size();
    const bool Fling=M.ImpactArmed&&M.ThrowTime>0;
    if(!Fling&&(Gap>3.75||M.GripTime>2.68||S.Drive<2.f)){
        S.Emit(EBeat::Snapped,Point,.62f);
        ReleaseGrip(.64f);return;
    }
    // Only a committed throw may open early. After 50 ms of loading,
    // a shoulder ring running above 4.5 rad/s cannot keep chasing the
    // captured triangle beyond full extension. Use this step while the
    // palm is still touching it. Preserve unarmed holds and the normal
    // release if the arm is retracting.
    bool OutOfStroke=false;
    if(Fling&&M.ThrowTime<.68f&&Gap<.05&&Before.Bind==Animal.Bind&&Last.Primed){
        const auto& F=S.Frame();
        const FVector Wrist=FTideFrame::Side(F.Wrist-F.Elbow,0)+FCarriage(S).PalmShift;
        const double Reach=(F.Elbow-F.Arm).Size()+Wrist.Size();
        const FVector Arm=Machine.LeftHand.GetLocation()-Machine.Shoulder[0].GetLocation();
        const FVector OldArm=Last.LeftHand.GetLocation()-Last.Shoulder[0].GetLocation();
        const FVector Load=Machine.Shoulder[0].GetLocation()-Machine.Chest.GetLocation();
        const FVector OldLoad=Last.Shoulder[0].GetLocation()-Last.Chest.GetLocation();
        const double ShoulderStroke=Load.Size()*4.5*Dt;
        // Predict the relative wrist when the shoulder actuator can no
        // longer supply the twist that the last IK solve requested.
        const FVector Bearing=Load-OldLoad;
        const FVector Travel=Arm-OldArm+Bearing-Bearing.GetClampedToMaxSize(ShoulderStroke);
        OutOfStroke=Bearing.SizeSquared()>ShoulderStroke*ShoulderStroke&&
                    (Travel|Arm)>0.&&(Arm+Travel).SizeSquared()>Reach*Reach;
        // At the inner or outer toggle point even a small translation of
        // the wrist can demand a half turn in a single stroke. Open a loaded
        // throw on the last supported pose while the palm is still seated.
        const auto Ring=Last.Elbow[0].GetRotation().AngularDistance(Machine.Elbow[0].GetRotation());
        // Include a reaction stroke and a braking stroke when testing
        // the reserve. Releasing at the toggle itself is one step late.
        const double Predicted=(Arm+Travel*2.).Size();
        const bool Tight=Predicted>=Reach-.12||
            Predicted<=FMath::Abs((F.Elbow-F.Arm).Size()-Wrist.Size())+.12;
        if(Ring>20.*Dt&&Tight)OutOfStroke=true;
    }
    if(Fling&&(M.ThrowTime<=.446f||Gap>2.16||OutOfStroke)){
        M.ReleasePoint=Point;
        const double Momentum=FMath::Clamp(.74+S.Frame().Mass/12430.,.91,1.21);
        const double Speed=FMath::Clamp((Machine.Palm-Last.Palm).Size()/Dt,30.,112.);
        S.FoeV+=M.ThrowDirection*(Momentum*(26.+Speed*.24));
        S.Impulse-=M.ThrowDirection*(S.Fastened?2.7:7.4);
        S.Drive=FMath::Max(0.f,S.Drive-16.f);
        Tumble=1.f;
        TumbleSide=(M.ThrowDirection|S.Broadside())>0.?-1.f:1.f;
        BodyRate.Y+=TumbleSide*12.;
        VerticalSpeed=FMath::Max(10.7f,VerticalSpeed);
        if(Depth>=3.4f)InAir=true;
        S.Attack(ELeviathan::Recover,1.36f);
        S.LastStrike=Point;
        LastDamage.At=Point;LastDamage.Surface=M.HeldPart;LastDamage.Local=M.Grip;
        LastDamage.Direction=M.ThrowDirection;LastDamage.Normal=-M.ThrowDirection;LastDamage.When=0.;
        ++M.Throws;++S.Hits;++S.Chain;
        S.ChainBest=FMath::Max(S.ChainBest,S.Chain);S.ComboTime=4.1f;
        S.Slow=.073f;S.Flash=S.LastHit=1.f;S.Shake=.79f;
        S.EmitImpact(EBeat::Crash,LastDamage,1.23f);
        S.Ripple(Point,1.38f);
        ReleaseGrip(.96f);
        S.DamageFoe(float((34.+.49*Speed)*Momentum),49.f);
        return;
    }
    // IK closes the fingers over the original triangle. Drive the chassis
    // coupling independently of the solved hand. Using only the IK residual
    // produces no drag at all before the elbow reaches its mechanical stop.
    const double Sweep=Fling?TideIK::Ramp(0.,.27,.73-M.ThrowTime):0.;
    const double Retract=(S.Fastened?6.1:4.7)*TideIK::Ramp(.05,.71,M.GripTime);
    const FVector Pull=M.HoldSpan.GetSafeNormal2D()*Retract;
    FVector Yield=S.Foe-S.Pilot-M.HoldSpan+Pull+Offset*.61;
    Yield+=S.Broadside()*(Sweep*3.1);
    Yield.Z=0.;
    FVector Relative=S.FoeV-S.PilotV-S.Impulse;
    Relative.Z=0.;
    const double Rating=(S.Fastened?412000.:356000.)*(.79+.21*S.Frame().Mass/3260.);
    const FVector Force=((Yield*74200.+Relative*73700.)*TideIK::Ramp(.0,.09,M.GripTime)).GetClampedToMaxSize(Rating);
    const FVector Effort=Force/Rating;
    const double Twist=FMath::Clamp(((Coupling-Machine.Spine.GetLocation())^Effort).Z/26.,-1.,1.);
    GripDemand=FVector(Effort.Size(),Effort|S.Broadside(),Twist);
    const FVector Action=Force*Dt;
    const double Support=S.Fastened?12.1:7.4;
    S.FoeV-=Action/S.Beast().Mass;
    S.Impulse+=Action/(S.Frame().Mass*Support);
    M.HandSpring=FMath::FInterpTo(M.HandSpring,float(Force.Size()/Rating),Dt,12.f);
    S.Drive=FMath::Max(0.f,S.Drive-Dt*(4.2f+M.HandSpring*9.7f));
    if(S.Move!=ELeviathan::Exposed)S.Strain+=Dt*M.HandSpring*23.f;
}

void FDynamics::Settle(FSounding& S,float Dt)
{
    if(!Ready||Dt<=0)return;
    RememberArms();
    AdvanceDart(S,Dt);
    using namespace LoadResponse;
    ReleaseGrip();
    Motion.ThrowTime=0;Motion.Throwing=false;Motion.GrabReach=FMath::FInterpTo(Motion.GrabReach,0.f,Dt,5.2f);
    FOrder None;
    Recover(S,None,Dt,S.Health<=0);
    Piston(Motion.Kneel,Motion.KneelRate,0.f,Dt,9.f,2.f,12.f);
    Piston(Motion.Crouch,Motion.CrouchRate,0.f,Dt,11.f,3.f,19.f);
    Fade(Motion.Flinch,Dt*2.5f);Fade(Motion.StepLoad,Dt*4.f);Fade(Motion.Brake,Dt*4.f);
    Fade(Motion.CounterStroke,Dt*2.f);Fade(Motion.Rebound,Dt*4.f);
    Motion.SideCut=FMath::FInterpTo(Motion.SideCut,0.f,Dt,5.f);
    Motion.RunHold=0.f;Fade(Motion.Run,Dt*4.6f);Fade(Motion.RunBrake,Dt*5.f);
    Motion.RunLean=FMath::FInterpTo(Motion.RunLean,0.f,Dt,9.f);
    Motion.RunBank=FMath::FInterpTo(Motion.RunBank,0.f,Dt,9.f);
    Fade(S.Brace,3.f*Dt);Fade(S.Recoil,Dt);Fade(S.Dash,Dt);
    Fade(S.Charge,1.8f*Dt);Fade(S.Secondary,2.1f*Dt);Fade(S.Sweep,Dt);Fade(S.Shock,Dt);
    S.PilotV*=FMath::Exp(-Dt*4.2);S.Impulse*=FMath::Exp(-Dt*5.);
    Trigger=FMath::FInterpConstantTo(Trigger,0.f,Dt,2.1f);
    Haul=FMath::FInterpConstantTo(Haul,Line.Live?1.f:0.f,Dt,3.2f);
    if(Line.Live)Grapnel(S,Dt,Animal);
    S.Transpose(Dt);
    S.Engine.Advance(S,Dt);
    S.MoveTime+=Dt;
    if(S.Page==EWatch::Loss&&S.Move!=ELeviathan::Sunk&&S.Move!=ELeviathan::Recover)
        S.Attack(ELeviathan::Recover,2.1f);
    S.FoeV*=FMath::Exp(-Dt*2.1);S.Foe+=S.FoeV*Dt;
    VerticalMotion(S,Dt);
    BodyRate*=FMath::Exp(-Dt*3.5);
    Animal.FollowPose(S,Dt);
    TrackBore(S,Dt);
    FeetOnDeck(S,Dt);
    Machine.Solve(S,Dt);
    MechWater.Rig(S,Machine,Dt);
    BeastWater.Beast(S,Animal,Dt);
}
