#include "Sounding.h"

FVector FSteelLine::HeadAxis(FVector Socket) const
{
    // A loose final segment can double back every step as the machine
    // closes on a latched point. The rigid shank is still in the guide at
    // short range. Follow the line only after it clears the hand; reject
    // a tangent folded back across the shank rather than flipping the bolt.
    const FVector Span=Hook-Socket;
    const FVector Guide=Span.GetSafeNormal(1.e-8,HookV.GetSafeNormal(1.e-8,FVector::DownVector));
    const FVector Tangent=(Hook-Node[Links-1]).GetSafeNormal(1.e-8,Guide);
    const double Freedom=FMath::SmoothStep(7.,16.,Span.Size())*FMath::SmoothStep(.04,.56,Guide|Tangent);
    return FMath::Lerp(Guide,Tangent,Freedom).GetSafeNormal(1.e-8,Guide);
}

void FSteelLine::Reset(const FVector& Socket)
{
    for(int I=0;I<=Links;I++)Node[I]=Old[I]=Socket;
    Hook=Socket;
    Speed=Sent=Overload=Load=Length=Return=0;
    Live=true;Slipping=false;Link=-1;Shoe=FShoe{};
}
void FSteelLine::Integrate(const FVector& Socket,float Dt)
{
    DriveDrum(Dt);
    // Project inextensible segments after the elastic winch drum has paid out.
    const FVector Span=Hook-Socket;
    const double Straight=Span.Size();
    const double Rest=FMath::Max(double(Length),Straight)/Links;
    const FVector Drift(.7,-1.25,-9.81);
    const double Drag=FMath::Exp(-.63*Dt);
    FVector Prev0=Node[0],Prev1=Node[Links];
    const double Earlier=FVector::Distance(Prev0,Prev1);
    const double Scale=FMath::Clamp(Straight/FMath::Max(.1,Earlier),.05,1.1);
    for(int I=1;I<Links;I++){
        double Alpha=double(I)/Links;
        const FVector Was=Node[I];
        FVector Carry=FMath::Lerp(Socket-Prev0,Hook-Prev1,Alpha);
        FVector Free=Was+(Was-Old[I])*Drag+Drift*Dt*Dt;
        if(Earlier<6. || Straight<5.){
            Node[I]=FMath::Lerp(Socket,Hook,Alpha);
            Old[I]=Node[I]-Carry;
        }else{
            FVector Goal=FMath::Lerp(Socket,Hook,Alpha);
            double Slack=FMath::Max(.1,double(Length)-Straight);
            FVector Sag=Free-Goal;
            Sag=Sag.GetClampedToMaxSize(FMath::Sqrt(Slack*Straight*.78)+.17);
            Node[I]=Goal+Sag*Scale;
            Old[I]=Was;
        }
    }
    Node[0]=Socket;Node[Links]=Hook;
    for(int Pass=0;Pass<12;Pass++){
        for(int J=0;J<Links;J++){
            int I=Pass&1?Links-1-J:J;
            const FVector V=Node[I+1]-Node[I];
            const double Dist=V.Size();
            if(Dist<.00001)continue;
            const FVector D=V*((Dist-Rest)/Dist);
            if(I)Node[I]+=D*(I+1==Links?1.:.5);
            if(I+1<Links)Node[I+1]-=D*(I?1.:.5);
        }
    }
}
void FDynamics::AdvanceDart(const FSounding& S,float Dt)
{
    // A cable head docks at the rear stop, then feeds out along its
    // own guide. Delay the launch until the head clears the receiver.
    if(!Line.Live)Line.DriveDrum(Dt);
    const float Previous=Seated&&LastSlide.Tool==0?LastSlide.Dart:DartLimit;
    DartLimit=-1.f;DartStowed=false;WaitingAtGuide=false;
    if(S.Left!=0||Line.Live)return;
    // Switch into the empty guide at its short stop. Feed the launcher
    // outward under the same stroke limit as a braced palm.
    if(Seated&&LastSlide.Tool>0&&S.SwapDelay>0.f){
        DartLimit=S.FrameId==0?10.2f:S.FrameId==1?10.7f:8.4f;
        return;
    }
    if(Previous<0.f)return;
    const float Natural=float(FCarriage(S).SafetyTravel);
    // Keep the reel on the wrist throughout a knockdown. Cam it back
    // to the short stop on its existing feed, under the same swept
    // contacts as a braced palm. Feed out only on accepted travel.
    float Goal=Seated&&Motion.Recovering()?
        (S.FrameId==0?10.2f:S.FrameId==1?10.7f:8.4f):Natural;
    // Retract an unloaded head before its barbs pass under the deck lip.
    // Use the actual swept receiver against the rolling ferry. A ship
    // behind the hand or on the other side of a clear channel does not
    // interfere. The live cable continues to use its own contact solver.
    if(Machine.Primed&&!S.Saved&&S.Shell>0.f&&FVector::Dist2D(Machine.Socket,S.Boat)<58.){
        const float Stop=S.FrameId==0?10.2f:S.FrameId==1?10.7f:8.4f;
        const FVector Up=Machine.Elbow[0].TransformVectorNoScale(FVector::UpVector);
        const auto Drift=(Machine.Socket-StartMachine.Socket-ShipV*Dt).GetClampedToMaxSize(.61);
        const FVector A=Machine.Socket+Up*Stop,B=Machine.Socket-Up*1.8+Drift*9.;
        const FTransform Boat(FRotator(Pitch,HullYaw,Roll),{S.Boat.X,S.Boat.Y,Heave});
        FBlow HullTouch;
        if(Carapace::SweepFerry(S.Region,Boat,A,B,S.FrameId==1?3.67:2.09,HullTouch))
            Goal=Stop;
    }
    const float Feed=Previous-Dt*63.f;
    if(Feed>Goal+.001f)DartLimit=Feed;
    else if(Goal>Previous+Dt*75.f)DartLimit=Previous+Dt*75.f;
    // A launch can time out later in this step. Retain this mechanical
    // stop when DropLine releases the trigger with the guard still raised.
    else if(Goal>Natural||S.Linked)DartLimit=Goal;
}
void FDynamics::LatchGrapnel(FSounding& S,int32 Part,const FVector& Local,const FVector& Normal,const FVector& Along)
{
    Line.Link=Part;Line.Grip=Local;
    Line.Hook=Animal.Point(Part,Local);
    Line.Length=FVector::Distance(Machine.Socket,Line.Hook)+.64;
    Line.Speed=0;S.CatchTime=0;
    S.Emit(EBeat::Catch,Line.Hook,1.f,Normal,Along,Line.Link);
    S.Say(ESignal::Gripped);S.Jolt=.44f;
    Seat.Rate.X-=6.7;
    if(Line.Hook.Z<=3.)S.Ripple(Line.Hook,.56f);
}
void FDynamics::Grapnel(FSounding& S,float Dt,const FSwimmer& Before)
{
    const FVector Socket=Machine.Socket;
    const bool Zip=S.FrameId==0,Tug=S.FrameId==1,Arc=S.FrameId==2;
    const float Speed=float(TetherSpeed(S.FrameId));
    const float Reach=Zip?190.f:Tug?186.f:219.f;
    if(!S.Linked||Line.Link<0||!Arc)PulsePhase=0.f;
    if(Throw&&S.Linked){
        ThrowWait+=Dt;
        // Pay out only when the actual outlet has come around. A fast target
        // can still leave this straight trajectory after the trigger is pulled.
        // The receiver must have accepted the forward stop, not just
        // requested it. A blocked dart can still be partway through its
        // return travel when the next launch is armed.
        const bool Gated=DartLimit>.01f||(Seated&&LastSlide.Tool==0&&(!LastSlide.Received||LastSlide.Dart>.01f));
        if(Gated&&ThrowWait>.46f){
            // A launch that has not left its guide carries no live line.
            // Release the aiming servo if the muzzle cannot be cleared.
            S.DropLine(.29f);ThrowWait=0.f;
            S.Emit(EBeat::Click,Socket,.44f);
            return;
        }
        if(Gated||Haul<.999f||(Machine.AimCosine<.9993&&ThrowWait<.47f))return;
        Throw=false;ThrowWait=0;
        Line.Reset(Socket);
        Line.HookV=Machine.Bore*Speed;
        S.CatchTime=1.f;
        S.Emit(EBeat::Launch,Socket,1.f,FVector::ZeroVector,Machine.Bore);
        Seat.Rate.X+=Tug?10.9:Zip?6.81:3.97;
    }else ThrowWait=0;
    if(!Line.Live)return;
    if(!S.Linked){
        // The two jaws have a finite opening. Start release at the current
        // fitting, not at the animal's pressure point inside this opening.
        if(Line.Shoe.Set&&Line.Shoe.ClampPart>=0)Line.Hook=Line.Shoe.Pose.TransformPosition({0.,0.,-1.2});
        Line.Link=-1;
        const FVector ToSocket=Socket-Line.Hook;
        const double Gap=ToSocket.Size();
        const bool Align=Line.Shoe.Set&&Line.Shoe.ClampPart<0&&Line.Shoe.Span>.15&&
            Line.Shoe.Pose.GetRotation().AngularDistance(Machine.Elbow[0].GetRotation())>.154;
        if(Line.Shoe.Docked||(Gap<=FMath::Max(.36,288.*double(Dt))&&!Align)||S.Left!=0){
            Line.Reset(Socket);Line.Live=false;
            // The returning hook reaches the mouth of the fairlead. The
            // launcher is already unwound, so its guide starts at the
            // same physical position as the live cable in the last step.
            DartLimit=0.f;
            return;
        }
        Line.Hook+=ToSocket.GetSafeNormal()*FMath::Min(FMath::Max(0.,Gap-.08),double(Dt)*288.);
        Line.Speed=-288.f;Line.Load=0;
        Line.Length=FVector::Distance(Line.Hook,Socket)*1.027;
        if(Line.Shoe.Set){
            // On a forced release a physical bend can outlast the hook
            // request. Retain its stock until the fitting catches up.
            const double Required=Line.SeatedRun()-288.*Dt;
            if(Required>Line.Length+9.)Line.Slipping=true;
            if(Line.Slipping){
                const double Demand=FMath::Max(double(Line.Length),Required);
                Line.Length=FMath::FInterpConstantTo(Line.PaidOut,float(Demand),Dt,410.f);
            }
        }
        Line.Integrate(Socket,Dt);return;
    }
    if(Line.Link<0){
        FVector Previous=Line.Hook;
        Line.HookV.Z-=9.81*Dt;
        Line.Hook+=Line.HookV*Dt;
        Line.Sent+=Dt*Speed;
        Line.Length=FVector::Distance(Socket,Line.Hook)*1.016;
        Line.Speed=Speed;
        FBlow Hit;
        const double Radius=Zip?.394:Tug?1.696:.584;
        Structures(S,Previous,Line.Hook,Radius,Hit);
        if(!S.Underwater())Carapace::Sweep(Before,Animal,Previous,Line.Hook,Radius,Hit);
        if(Hit.Obstacle()){
            Line.Hook=Hit.At;
            Line.HookV=FVector::ZeroVector;
            Deflect(S,Hit,.62f,0);
            S.DropLine(.76f);S.Say(ESignal::Miss,.82f);
        }else if(Hit.Hit()){
            LatchGrapnel(S,Hit.Surface,Hit.Local,Hit.Normal,Hit.Direction);
        }else if(Line.Sent>Reach||Line.Hook.Z<-16.){
            S.DropLine(.95f);S.Say(ESignal::Miss,.85f);
            if(Line.Hook.Z<=1.){S.Ripple(Line.Hook,.7f);S.Emit(EBeat::Splash,Line.Hook,.57f,FVector::UpVector,Line.HookV.GetSafeNormal(),ContactSurface::Water,0);}
        }else S.CatchTime=FMath::Max(.001f,(Reach-Line.Sent)/Speed);
    }else{
        S.Latch+=Dt;
        Line.Hook=Animal.Point(Line.Link,Line.Grip);
        const FVector D=Line.Hook-Socket;
        const FVector Axis=D.GetSafeNormal();
        const double Span=D.Size();
        if(Line.Load>.08f||Span>Line.Length-.23){
            // A taut rope cannot pull through a gate after either actor turns.
            FBlow Blocker;
            if(Structures(S,Socket,Line.Hook,.11,Blocker)){
                // Break the load here. The free hook must still travel the
                // distance back along the line at the winch's take-up rate.
                Line.Link=-1;Line.Load=0.f;
                S.DropLine(1.04f);S.Say(ESignal::Miss,.77f);
                Line.Integrate(Socket,Dt);
                return;
            }
        }
        // An unsecured M01 loads the drum rapidly to close with the foe.
        // M02 locks its two-part falls into the bed when braced. M03 feeds
        // just enough line to maintain electrical contact under tension.
        const float Ratio=Zip?(S.Fastened?.772f:1.78f):Tug?(S.Fastened?1.28f:.611f):.408f;
        const float ReelRate=float(S.Frame().Reel)*Ratio;
        Line.Speed=FMath::FInterpTo(Line.Speed,-ReelRate*FMath::Clamp((S.Range()-42.f)/9.f,0.f,1.f),Dt,5.2f);
        const double Stock=Line.Length;
        Line.Length=FMath::Max(9.f,Line.Length+Line.Speed*Dt);
        const double Extension=FMath::Max(0.,Span-Line.Length);
        const double Separating=(S.FoeV-S.PilotV-S.Impulse)|Axis;
        // kN/t is acceleration in m/s2. The drum slips at a rated working load.
        const double Rated=Zip?238000.:Tug?284000.:112000.;
        // The travelling fitting may be held outside the straight line
        // of pull. Only hard bearings store strain; slack does not.
        const double Run=Line.Shoe.Set?Line.SeatedRun():Span;
        const double Demand=FMath::Max(0.,Run-Line.Length);
        const double Damping=(Separating-Line.Speed)*3020.;
        const double Elastic=FMath::Max(9.,(Rated-FMath::Max(0.,Damping))/16700.);
        // Hold the bearing under load until the original 9 m
        // yielding spring travels back inside its normal stroke.
        Line.Slipping=Demand>(Line.Slipping?9.:FMath::Max(9.,Rated/16700.));
        const bool Backdrive=Line.Slipping&&Demand>Elastic;
        const double Strain=Line.Slipping?FMath::Max(Extension,Demand):Extension;
        const double kN=Strain>0?FMath::Clamp(Strain*16700.+Damping,0.,Rated):0.;
        Line.Load=FMath::FInterpTo(Line.Load,float(kN/(Tug?203000.:Arc?84300.:161000.)),Dt,13.5f);
        if(Backdrive){
            // Uncouple powered take-up before the shaft pays out under
            // the load. Keep the rate finite even on a sudden new bend.
            const double Available=FMath::Max(Stock,double(Line.Length))+410.*Dt;
            Line.Length=float(FMath::Min(Run-Elastic,Available));
        }else if(Extension>9)Line.Length+=FMath::Min(double(Dt)*26.,Extension-9.);
        const FVector Along(Axis.X,Axis.Y,0);
        const FVector Impulse=Along*kN*Dt;
        S.FoeV-=Impulse/S.Beast().Mass;
        S.Impulse+=Impulse/(S.Frame().Mass*(S.Fastened?10.52:1.));
        BodyRate.Y=FMath::Clamp(BodyRate.Y+((Line.Hook-S.Foe)^(-Impulse)).Z*.000017,-14.,14.);
        if(Zip&&!S.Fastened&&S.Range()>48.f&&S.Drive>1.f){
            // The bow compressor fires into the real direction of the pull.
            // Its momentum comes from the power reserve, not the cable.
            const float Burst=FMath::SmoothStep(0.f,.18f,S.Latch)*(1.f-FMath::SmoothStep(.54f,1.41f,S.Latch));
            const float Assist=FMath::Min(1.f,Line.Load*1.41f)*Burst;
            S.Impulse+=Along*(Dt*Assist*66.);
            S.Drive=FMath::Max(0.f,S.Drive-13.f*Assist*Dt);
        }
        if(Arc){
            PulsePhase+=Dt/.52f;
            if(PulsePhase>=1.f){
                PulsePhase-=1.f;
                const float Load=FMath::Clamp(Line.Load,.21f,1.1f);
                ++Conductions;
                S.LastStrike=Line.Hook;
                S.Emit(EBeat::Conduction,Line.Hook,.65f+Load*.43f,-Axis,Axis,Line.Link,0);
                S.Capacitor=FMath::Min(100.f,S.Capacitor+4.8f*Load);
                S.Heat=FMath::Min(100.f,S.Heat+5.7f+Load*2.1f);
                S.FoeV*=.849;
                S.DamageFoe(6.f+Load*9.6f,(S.Cargo||S.Move==ELeviathan::Rake?24.f:11.f)+8.f*Load);
                S.LastHit=.47f;
                if(S.Boss<=0.f){S.DropLine(.61f);return;}
            }
        }
        if(S.Fastened)S.Drive=FMath::Max(.0f,S.Drive-Dt*Line.Load*5.2f);
        S.Heat=FMath::Min(100.f,S.Heat+Dt*(7.3f+Line.Load*(S.Fastened?13.5f:19.4f)));
        if(S.Move!=ELeviathan::Exposed){
            const bool Rush=S.Cargo||S.Move==ELeviathan::Rake;
            const float Force=(Rush?(S.Fastened?66.1f:19.5f):(S.Fastened?12.3f:5.4f))*(Tug?1.24f:Zip?1.f:.38f);
            S.Strain+=Dt*Force*Line.Load;
        }
        Line.Overload=FMath::Clamp(Line.Overload+Dt*(Line.Load>1.365?1.f:-2.1f),0.f,.71f);
        // A taut line bent over a rigid edge puts the resultant of
        // both legs onto its support. The side-load limiter on the
        // powered drum trips before it can drag a wingman into a fight.
        double SideLoad=0.;
        if(Line.Shoe.Set&&Line.Shoe.Crew&&Line.Shoe.Span>14.&&Line.Shoe.Bend.SizeSquared()>.16){
            const auto& B=Line.Shoe;
            const auto Knee=FMath::Lerp(B.In,B.Out,double(B.Guide-1)/(FSteelLine::Links-2))+B.Bend;
            const auto BeforeLeg=(Knee-B.In-B.Rim).GetSafeNormal();
            const auto AfterLeg=(B.Out-Knee).GetSafeNormal();
            SideLoad=(BeforeLeg-AfterLeg).Size()*Line.Load;
        }
        if(SideLoad>0.07&&Line.Load>.8f&&Tug){
            S.DropLine(.91f);Seat.Rate.X+=3.;
        }else if(S.Heat>=100.f){
            S.Cool=2.52f;S.DropLine(2.55f);S.Say(ESignal::Overheat,1.78f);
        }else if(Line.Overload>.63f||Span>(Arc?238.:220.)||
                 (Line.Slipping&&Line.Length>(Arc?238.f:220.f))){
            S.DropLine(1.41f);S.Say(ESignal::Far);Seat.Rate.X+=12.;
        }else if(S.Latch>1.4f && !S.Fastened && S.Move==ELeviathan::Rush)S.Say(ESignal::Reel,.36f);
    }
    Line.Integrate(Socket,Dt);
}
