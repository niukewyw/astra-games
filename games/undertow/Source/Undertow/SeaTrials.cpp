#include "Sounding.h"
#include "Tactical.h"
#include "Misc/FileHelper.h"
#include "HAL/FileManager.h"
#include "Misc/Paths.h"

namespace Carapace::Transit::Passage {bool CheckStroke(int32 Example,double& At,double& Error);}

namespace ActionTrials
{
    constexpr float Tick=1.f/120.f;

    static void Setup(FSounding& S,int32 Frame,int32 Beast,double Distance,int32 Tool,
        ELeviathan Move=ELeviathan::Recover,float Span=12.f)
    {
        S.FrameId=Frame;S.BeastId=Beast;S.Reset(EWatch::Battle);
        S.Pilot=FVector::ZeroVector;S.Foe=FVector(Distance,0.,0.);
        S.Left=S.Requested=Tool;
        S.Attack(Move,Span);
        S.Physics.Initialize(S);
    }
    static void Step(FSounding& S,FOrder Order=FOrder())
    {
        S.Cues.Reset();
        S.Update(Tick,Order);
    }
    static double PinDrift(const FSounding& S)
    {
        const auto& F=S.Frame();
        const auto& R=S.Physics.Machine;
        const FCarriage C(S);
        double D=0.;
        auto Pin=[&](const FTransform& Base,FVector Rest,FVector Actual){
            D=FMath::Max(D,FVector::Distance(Base.TransformPosition(Rest),Actual));
        };
        Pin(R.Spine,F.Hull-F.Pelvis,R.Chest.GetLocation());
        Pin(R.Chest,F.Head-F.Hull,R.Head.GetLocation());
        for(int32 I=0;I<2;I++){
            Pin(R.Spine,FTideFrame::Side(F.Hip-F.Pelvis,I),R.Femur[I].GetLocation());
            Pin(R.Femur[I],FTideFrame::Side(F.Knee-F.Hip,I),R.Tibia[I].GetLocation());
            Pin(R.Tibia[I],FTideFrame::Side(F.Foot-F.Knee,I),R.Ankle[I].GetLocation());
            Pin(R.Chest,FTideFrame::Side(F.Arm-F.Hull,I),R.Shoulder[I].GetLocation());
            Pin(R.Shoulder[I],FTideFrame::Side(F.Elbow-F.Arm,I),R.Elbow[I].GetLocation());
        }
        Pin(R.Elbow[0],FTideFrame::Side(F.Wrist-F.Elbow,0)+C.PalmShift,R.LeftHand.GetLocation());
        Pin(R.Elbow[0],F.Bolt(),R.Socket);
        const FVector Root=F.Blade()+FVector(0,0,C.First());
        const FVector Tip=F.BladeEnd()+FVector(0,0,C.Third());
        if(S.FrameId==2){
            const FVector Spacing=FTideFrame::BladeNormal()*1.35;
            const FVector Wide=FTideFrame::BladeNormal()*3.8;
            const FVector Camber=FTideFrame::BladeAxis()*4.;
            Pin(R.Elbow[0],Root+Spacing,R.CutRoot);Pin(R.Elbow[0],Root-Spacing,R.CutMateBase);
            Pin(R.Elbow[0],Tip+Camber+Wide,R.CutTip);Pin(R.Elbow[0],Tip+Camber-Wide,R.CutMate);
        }else{
            Pin(R.Elbow[0],Root,R.CutRoot);Pin(R.Elbow[0],Tip,R.CutTip);
            if(S.FrameId==1)Pin(R.Elbow[0],Tip+FVector(0,0,3.64)-FTideFrame::BladeAxis()*6.25,R.HammerFace);
        }
        Pin(R.Elbow[0],F.Rail()+FVector(0,0,C.End()),R.Muzzle);
        return D;
    }

    // Same player commands as the live controller. No root, stamina,
    // animation or hit-state overrides after placing the two actors.
    template<class Check>
    static void Strides(int32 Id,Check Test)
    {
        const auto& Gear=FRunningGear::For(Id);
        const auto Stage=[Id](FSounding& S){
            Setup(S,Id,0,228.,1,ELeviathan::Recover,50.f);
            S.Pilot=FVector(-100.,-44.,0.);S.Heading=0;S.Locked=false;
            S.Foe=FVector(250.,-116.,0.);S.FoeYaw=180.f;
            S.Physics=FDynamics{};S.Physics.Initialize(S);
        };
        FSounding S;Stage(S);
        const auto& P=S.Physics;
        const auto& M=P.Motion;
        FVector Release=FVector::ZeroVector;
        double Distance=0.,Sole=0.,Pins=0.,Speed=0.,Bank=0.,Burst=0.,Active=0.,Brake=0.,Lift=0.;
        int32 Air=0,Switch=0,Last=-1,Stop=0,Edges=0,Repeat=0,Start=0;
        double PreHandoff[23]{};
        for(int32 I=0;I<480;++I){
            const auto Old=P.Machine;
            const bool Down[]={P.Feet[0].Down(),P.Feet[1].Down()};
            FOrder O;O.Forward=I<360?1.f:0.f;O.Sprint=I<360;O.Dash=!I;
            if(I==360)Release=S.Pilot;
            Step(S,O);
            if(M.Run>0&&Start==0)Start=I+1;
            const auto& R=P.Machine;
            const double Now=S.PilotV.Size2D();
            if(I<23)PreHandoff[I]=Now;
            Burst=FMath::Max(Burst,Now);
            if(I>=240&&I<360)Speed+=Now/120.;
            if(I==359)Active=S.Drive;
            if(I>=360){
                Brake=FMath::Max(Brake,double(M.RunBrake));
                Distance=FMath::Max(Distance,FVector::Dist2D(Release,S.Pilot));
                if(Now>1.)Stop=I-359;
            }
            if(!P.Feet[0].Down()&&!P.Feet[1].Down())++Air;
            Pins=FMath::Max(Pins,PinDrift(S));
            for(int32 J=0;J<2;++J){
                const FVector Pin=R.Ankle[J].GetLocation();
                if(Down[J]&&P.Feet[J].Down())Sole=FMath::Max(Sole,FVector::Distance(Old.Ankle[J].GetLocation(),Pin));
                if(!Down[J]&&P.Feet[J].Down()&&I<360){
                    ++Edges;if(Last==J)++Repeat;Last=J;
                }
                if(I>168&&I<361)Lift=FMath::Max(Lift,Pin.Z-S.Frame().FootZ());
            }
        }
        Test(Burst>Gear.Cruise*1.6&&Start==24&&Speed>.94*Gear.Cruise&&Speed<1.1*Gear.Cruise&&
            Edges>=9&&!Repeat&&!Air&&Sole<.001&&Pins<.0001&&Lift>2.&&Active<72.&&Active>50.&&
            M.Run==0&&M.RunHold==0&&Brake>.5&&Stop<108&&Distance>.3&&Distance<10.&&S.PilotV.Size2D()<1.,
            TEXT("Sustained run follows one launch, alternates planted feet and brakes under inertia"),
            FString::Printf(TEXT("M%02d run tick %d peak %.1f cruise %.2f charge %.1f contacts %d repeat %d air %d lift %.2f slip %.5f drift %.5f brake %.2f stop %.3fs %.2fm"),
                Id+1,Start,Burst,Speed,Active,Edges,Repeat,Air,Lift,Sole,Pins,Brake,Stop*Tick,Distance));
        const FVector Final=S.Pilot;
        double Replay=0.;
        for(int32 Hz:{30,60,240}){
            FSounding Copy;Stage(Copy);
            for(int32 I=0;I<Hz*4;++I){
                FOrder O;O.Dash=!I;O.Forward=I<3*Hz?1.f:0.f;O.Sprint=I<3*Hz;
                Copy.Update(1.f/Hz,O);
            }
            Replay=FMath::Max(Replay,FVector::Dist2D(Final,Copy.Pilot));
        }
        FSounding Tap;Stage(Tap);
        double Launch=0.,ImpulseError=0.;
        for(int32 I=0;I<168;I++){
            FOrder O;O.Dash=!I;O.Forward=1.f;O.Sprint=I<23;
            Step(Tap,O);
            if(Tap.Physics.Motion.Run>0)++Switch;
            Launch=FMath::Max(Launch,Tap.PilotV.Size2D());
            if(I<23)ImpulseError=FMath::Max(ImpulseError,FMath::Abs(PreHandoff[I]-Tap.PilotV.Size2D()));
        }
        Test(!Switch&&ImpulseError<.0001&&Launch>1.55*Gear.Cruise&&Replay<.001&&Tap.PilotV.Size2D()<Gear.Cruise*.82,
             TEXT("Tap and hold share the initial impulse, 30/60/120/240 Hz keep the same path"),
             FString::Printf(TEXT("M%02d tap %.2f peak %.2f run ticks %d launch diff %.5f replay %.5fm"),Id+1,Launch,Burst,Switch,ImpulseError,Replay));
        FSounding Curve;Stage(Curve);
        auto& Q=Curve.Physics;
        double Across=0.,Back=0.,Drag=0.,Yaw=0.,Skid=0.,Clamp=0.;
        bool Planted=true;
        for(int32 I=0;I<665;++I){
            FOrder O;O.Dash=!I;O.Sprint=true;
            O.Forward=I<220?1.f:I>=449?-1.f:0.f;
            O.Right=I>=220&&I<449?1.f:0.f;
            if(I>=292&&I<400)O.LookX=95.f/(108*(.05f+.044f*Curve.Opt.Sensitivity));
            O.Anchor=I>=587;
            const auto Old=Q.Machine;
            const bool Down[]={Q.Feet[0].Down(),Q.Feet[1].Down()};
            Step(Curve,O);
            if(I>=254&&I<449)Across=FMath::Max(Across,Curve.PilotV|Curve.Broadside());
            if(I>=449&&I<587)Back=FMath::Max(Back,-(Curve.PilotV|Curve.Forward()));
            Bank=FMath::Max(Bank,FMath::Abs(double(Q.Motion.RunBank)));
            if(I>=220&&I<500)Drag=FMath::Max(Drag,double(Q.Motion.RunBrake));
            Yaw=FMath::Max(Yaw,FMath::Abs(double(FMath::FindDeltaAngleDegrees(Q.Motion.HipYaw,Curve.Heading))));
            if(I>587)Clamp=FMath::Max(Clamp,double(Curve.Brace));
            if(!Q.Feet[0].Down()&&!Q.Feet[1].Down())Planted=false;
            for(int32 J=0;J<2;++J)if(Down[J]&&Q.Feet[J].Down())
                Skid=FMath::Max(Skid,FVector::Distance(Old.Ankle[J].GetLocation(),Q.Machine.Ankle[J].GetLocation()));
        }
        Test(Across>Gear.Cruise*.6&&Back>Gear.Cruise*.59&&Bank>.38&&Yaw>5.&&Planted&&Skid<.001&&
             Drag>.38&&Clamp>.95&&Curve.Fastened&&!Q.Motion.Run&&!Q.Motion.RunHold,
             TEXT("Lateral plant, turning retreat and hard guard interrupt a loaded run"),
             FString::Printf(TEXT("M%02d lateral %.2f reverse %.2f lean %.2f yaw %.1f support %d slip %.5f brake %.2f brace %.2f"),
                 Id+1,Across,Back,Bank,Yaw,int32(Planted),Skid,Drag,Clamp));
        FSounding Stumble;Stage(Stumble);
        auto& D=Stumble.Physics;
        double StartSpeed=0.,After=0.,Down=0.,Error=0.,Carry=0.;
        int32 Held=0,Released=0;
        for(int32 I=0;I<713;I++){
            FOrder O;O.Dash=!I||I==308;O.Forward=1.f;O.Sprint=true;
            if(I==161||I==201||I==246)Stumble.Receive(26.f);
            if(D.Motion.Recovering())O.Punch=I==300;
            Step(Stumble,O);
            if(I==160)StartSpeed=Stumble.PilotV.Size2D();
            if(D.Motion.Recovering()){
                ++Held;
                Carry=FMath::Max(Carry,double(D.Motion.Run));
                if(Stumble.Recoil>0||Stumble.Sweep>0)++Released;
            }
            Down=FMath::Max(Down,double(D.Motion.Down));
            Error=FMath::Max(Error,PinDrift(Stumble));
            if(I>645)After=FMath::Max(After,Stumble.PilotV.Size2D());
        }
        Test(Down>.88&&D.Motion.Falls==1&&Held>77&&!Released&&Carry<.001&&Error<.0001&&
             StartSpeed>Gear.Cruise*.82&&After>Gear.Cruise*.8&&D.Motion.Run>.98f,
             TEXT("A staggered sprint loads the palms, blocks attacks, rises and resumes locomotion"),
             FString::Printf(TEXT("M%02d speed %.1f fall %.3f events %d held %d accidental %d run %.2f pins %.6f recovery %.2f"),
             Id+1,StartSpeed,Down,D.Motion.Falls,Held,Released,Carry,Error,After));
    }

    template<class Check>
    static void SlipAfterContact(int32 Id,Check Test)
    {
        const auto& Drive=FRunningGear::For(Id);
        for(int32 Side:{-1,1}){
            FSounding S;
            Setup(S,Id,0,86.+Drive.Cruise*1.5,0);
            int32 First=-1,Exit=-1,Stick=0,Launch=0;
            double MaxError=0.,Delta=0.,Lateral=0.,Slip=0.,Spent=0.;
            FVector Line=FVector::ZeroVector;
            FVector Start=FVector::ZeroVector;
            for(int32 I=0;I<410;++I){
                FOrder O;
                const bool Turn=First>0&&I>First+4;
                O.Forward=Turn?0.f:1.f;
                O.Sprint=!Turn;
                O.Punch=I==154;
                O.Right=(Turn&&I<First+75)?float(Side):0.f;
                O.Dash=I==0||(Turn&&I==First+5);
                const auto& P=S.Physics;
                const auto Previous=P.Machine;
                const bool Planted[]={P.Feet[0].Down(),P.Feet[1].Down()};
                const float Now=S.Drive;
                Step(S,O);
                if(First<0&&S.Hits>0)First=I;
                if(Turn&&O.Dash){
                    Line=S.Broadside()*Side;
                    Start=S.Pilot;
                    Spent=Now-S.Drive;
                }
                if(Turn&&S.Dash>0){
                    ++Launch;
                    if(Exit<0)Exit=I;
                    Delta=FMath::Max(Delta,(S.Pilot-Start)|Line);
                    Lateral=FMath::Max(Lateral,S.PilotV|Line);
                }
                if(!P.Feet[0].Down()&&!P.Feet[1].Down())++Stick;
                for(int32 Foot=0;Foot<2;++Foot)if(Planted[Foot]&&P.Feet[Foot].Down())
                    Slip=FMath::Max(Slip,FVector::Distance(Previous.Ankle[Foot].GetLocation(),P.Machine.Ankle[Foot].GetLocation()));
                MaxError=FMath::Max(MaxError,PinDrift(S));
            }
            Test(First>154&&Exit==First+5&&Launch>=70&&Spent>25.&&Spent<27.&&Delta>10.&&
                Lateral>Drive.Cruise&&S.Hits==1&&S.Physics.HammerHits==1&&S.Dash==0&&
                !S.Physics.Motion.Recovering()&&MaxError<.0001&&!Stick&&Slip<.001,
                TEXT("Running punch can cancel into a deliberate lateral escape without a second hit"),
                FString::Printf(TEXT("M%02d side %d contact %d evade %d ticks %d charge %.2f lateral %.2fm peak %.2f hits %d air %d slide %.5f pins %.6f"),
                    Id+1,Side,First,Exit,Launch,Spent,Delta,Lateral,S.Hits,Stick,Slip,MaxError));
        }
    }

    template<class Check>
    static void RunAndStrike(int32 Id,Check Test)
    {
        const FRunningGear& Drive=FRunningGear::For(Id);
        for(int32 Action=0;Action<4;++Action){
            // Fire from increasing stand-off. The heavy chassis reaches its
            // primary impact arc a little later, after the support step.
            const double Span=Action==0?86.:Action==1?100.:Action==2?166.:144.;
            FSounding S;Setup(S,Id,0,Span+Drive.Cruise*1.5,Action==3?0:Action);
            const auto& P=S.Physics;
            const float HP=S.Boss;
            double Error=0.,Advance=0.,Launch=0.,AtImpact=0.,AtRelease=0.,Phase=0.;
            int32 TickOfHit=0,Tubes=0,Mask=0,Attached=0;
            for(int32 I=0;I<339;I++){
                FOrder O;O.Dash=I==0;O.Sprint=true;O.Forward=I<270?1.f:0.f;
                if(!Action)O.Punch=I==154;
                else O.Line=I>=134&&I<(Action==1?201:Action==2?214:308);
                if(I==134)Advance=S.Pilot.X;
                Step(S,O);
                Error=FMath::Max(Error,PinDrift(S));
                for(const auto& C:S.Cues)if(C.Kind==EBeat::Discharge){
                    ++Tubes;Mask|=1<<C.Tube;
                    Launch=FMath::Max(Launch,FVector::Distance(C.At,P.Machine.Port(Id,C.Tube)));
                }
                if(I==(Action==0?154:Action==1?201:Action==2?214:134)){
                    AtRelease=S.PilotV.Size2D();Phase=P.Motion.Run;
                }
                if(S.Linked&&P.Line.Link>=0)++Attached;
                if(!TickOfHit&&(Action==3?Attached>0:S.Hits>0)){
                    TickOfHit=I;AtImpact=S.PilotV.Size2D();
                }
            }
            const bool Hit=Action==3?Attached>=16&&P.Line.Link<0:S.Hits>=1&&S.Boss<HP;
            const bool Volley=Action!=2||((Mask==(1<<(3-Id))-1)&&Tubes==3-Id&&S.Salvos==1&&Launch<.0001);
            Test(Hit&&Volley&&TickOfHit>134&&Advance>Drive.Cruise*.83&&AtRelease>.68*Drive.Cruise&&
                AtImpact>.55*Drive.Cruise&&Phase>.85&&Error<.0001,
                TEXT("Moving attack preserves the stride and reaches the animated opponent"),
                FString::Printf(TEXT("M%02d action %d moved %.1f release %.1f run %.2f contact %d speed %.1f hits %d links %d shots %d/%d pin %.6f muzzle %.6f"),
                    Id+1,Action,Advance,AtRelease,Phase,TickOfHit,AtImpact,S.Hits,Attached,Tubes,Mask,Error,Launch));
        }
    }

    template<class Check>
    static void Locomotion(int32 Id,Check Test)
    {
        FSounding S;
        S.FrameId=Id;S.BeastId=2;S.Region=1;S.Formation=2;S.FleetSupport=true;
        S.Reset(EWatch::Battle);
        Test(S.FrameId==Id&&S.BeastId==2&&S.Region==1&&S.Formation==2&&S.FleetSupport&&
            S.Left==(Id==0?1:Id==1?0:2)&&S.Requested==S.Left,TEXT("Reset retains scenario and deploys the frame's native tool"),
            FString::Printf(TEXT("M%02d slot %d"),Id+1,S.Left));
        Setup(S,Id,0,257.,1);S.Locked=false;
        const auto& P=S.Physics;
        double Height=100.,Slip=0.,Error=0.,Knee=100.,StepWidth=100.,Swing=0.,Yaw=0.;
        int32 Bearing=0;
        for(int32 I=0;I<815;I++){
            FOrder O;O.Crouch=I<230;O.Right=I<258?0.f:I<420?1.f:I<570?-1.f:0.f;
            O.Dash=I==320;O.LookX=I>=594&&I<778?2.1f:0.f;
            const FMachine Old=P.Machine;
            const bool Down[2]={P.Feet[0].Down(),P.Feet[1].Down()};
            Step(S,O);
            const auto& R=P.Machine;
            Error=FMath::Max(Error,PinDrift(S));
            if(I<230){
                Height=FMath::Min(Height,R.Spine.GetLocation().Z-FTideFrame::Floor);
                Knee=FMath::Min(Knee,R.Tibia[1].GetLocation().Z-FTideFrame::Floor);
            }
            StepWidth=FMath::Min(StepWidth,FVector::Dist2D(R.Ankle[0].GetLocation(),R.Ankle[1].GetLocation()));
            Yaw=FMath::Max(Yaw,FMath::Abs(double(FMath::FindDeltaAngleDegrees(P.Motion.HipYaw,S.Heading))));
            Swing=FMath::Max(Swing,double(S.PilotV.Size2D()));
            for(int32 J=0;J<2;J++)if(Down[J]&&P.Feet[J].Down()){
                const double Move=FVector::Distance(R.Ankle[J].GetLocation(),Old.Ankle[J].GetLocation());
                Slip=FMath::Max(Slip,Move);++Bearing;
            }
        }
        const double Width=Id==1?14.5:Id==2?10.3:11.3;
        Test(Bearing>670&&Slip<.03&&Height<S.Frame().Pelvis.Z*.63&&Knee<10.1&&Knee>1.5&&
            Error<.0001&&StepWidth>Width&&Yaw>8.&&Swing>S.Frame().Advance*1.7,
            TEXT("Kneel, crossing step, dash, yaw separation and planted foot"),
            FString::Printf(TEXT("M%02d support %d slip %.5f hip %.2f knee %.2f track %.2f yaw %.1f peak %.1f m/s pin %.7f"),
                Id+1,Bearing,Slip,Height,Knee,StepWidth,Yaw,Swing,Error));
        Setup(S,Id,0,242.,0);
        int32 Requested=0,Mask=0;double Open=0.,Close=1.;
        for(int32 I=0;I<400;I++){
            FOrder O;
            if(!I||(Requested<3&&S.Recoil>0.f&&S.Recoil<.18f&&P.Motion.ComboStep==Requested)){
                ++Requested;O.Punch=true;
            }
            Step(S,O);
            if(P.Motion.ComboStep>0)Mask|=1<<(P.Motion.ComboStep-1);
            if(S.Recoil>.1f&&S.PunchCycle()>.2f&&S.PunchCycle()<.52f)Close=FMath::Min(Close,double(P.Machine.Fingers[1]));
            Open=FMath::Max(Open,double(P.Machine.Fingers[1]));
        }
        Test(Requested==3&&Mask==7&&Close<.06&&Open>.12&&S.Hits==0,
            TEXT("Three actual button edges, buffered strikes and fist recovery"),
            FString::Printf(TEXT("M%02d presses %d combo mask %d hand %.3f..%.3f"),Id+1,Requested,Mask,Close,Open));
    }

    template<class Check>
    static void WristRail(int32 Id,Check Test)
    {
        FSounding S;
        Setup(S,Id,0,252.,0);
        const FVector Rest=FTideFrame::Side(S.Frame().Wrist-S.Frame().Elbow,0);
        const FVector Axis(.8090169943749475,.5877852522924731,0.);
        const double Full=Id==1?7.75:5.5;
        double Prior=0.,Error=0.,Fast=0.,Normal=0.;
        int32 Out=0,Back=0,Slots=0,Clear=0,Return=0;
        bool Interlocked=true;
        for(int32 K=0;K<680;K++){
            FOrder O;
            if(K==3||K==391)O.Want=1;
            if(K==110)O.Want=2;
            if(K==252)O.Want=0;
            if(K==520)S.Receive(121.f);
            Step(S,O);
            const auto& Body=S.Physics.Machine;
            const FVector Local=Body.Elbow[0].InverseTransformPosition(Body.LeftHand.GetLocation())-Rest;
            const double X=Local|Axis;
            Error=FMath::Max(Error,(Local-Axis*FMath::Clamp(X,0.,Full)).Size());
            Error=FMath::Max(Error,PinDrift(S));
            const double Speed=FMath::Abs(X-Prior)/Tick;
            if(K>=520)Fast=FMath::Max(Fast,Speed);else Normal=FMath::Max(Normal,Speed);
            if(X>Full-.001&&Prior<=Full-.001)++Out;
            if(X<.001&&Prior>=.001)++Back;
            if(!S.Switching())Slots|=1<<S.Left;
            const FCarriage C(S);
            if(S.Left==1&&C.A>.03){
                ++Clear;
                if(X<Full-.001)Interlocked=false;
            }
            if(S.Left!=1&&X>.001)Interlocked=false;
            if(K>=520&&!Return&&X<.001)Return=K-519;
            Prior=X;
        }
        Test(Slots==7&&Out==2&&Back==2&&Clear>80&&Interlocked&&Error<.0001&&
            S.Page==EWatch::Loss&&Return>=30&&Return<=39&&Fast>20.&&Fast<70.&&Normal<116.,
            TEXT("Two complete sword deployments, protected wrist rail and emergency fold"),
            FString::Printf(TEXT("M%02d slots %d out %d back %d guard %d drift %.7f m rail %.2f emergency %.2f m/s release %d"),
                Id+1,Slots,Out,Back,Clear,Error,Normal,Fast,Return));
    }

    template<class Check>
    static void Weapons(int32 Frame,int32 Beast,Check Test)
    {
        FSounding S;
        Setup(S,Frame,Beast,150.,0);
        auto& P=S.Physics;
        int32 Captured=0;double Bolt=-1.,Drift=0.,Spread=0.,Aim=-1.,Mount=0.;
        for(int32 I=0;I<270;I++){
            FOrder O;O.Line=true;Step(S,O);
            for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Launch){
                Bolt=Cue.Direction|P.Machine.Bore;
                Drift=FVector::Distance(Cue.At,P.Machine.Socket);
            }
            if(S.Linked&&P.Line.Live&&P.Line.Link>=0){
                ++Captured;
                Spread=FMath::Max(Spread,FVector::Distance(P.Machine.Palm,P.Line.Hook));
            }
            if(Captured>=20)break;
        }
        const auto Shoulder=P.Machine.Shoulder[0].GetRotation();
        const int32 Score=S.Score;
        S.Change(EWatch::Victory);
        for(int32 I=0;I<360;I++){
            Step(S);Mount=FMath::Max(Mount,PinDrift(S));
        }
        const double Reset=Shoulder.AngularDistance(P.Machine.Shoulder[0].GetRotation());
        const bool Rest=!S.Linked&&!P.Line.Live&&!P.Throw&&P.Haul<.001f&&Reset>.26&&Mount<.0001&&Score==S.Score;
        Test(Bolt>.99999&&Drift<.0001&&Captured>=20&&Spread>58.&&Rest,
            TEXT("Bolt leaves its socket, palm stays attached through result recovery"),
            FString::Printf(TEXT("M%02d K%02d cos %.6f drift %.7f captured %d separation %.1f recovery %.3f rad mount %.7f"),
                Frame+1,Beast+1,Bolt,Drift,Captured,Spread,Reset,Mount));
        Setup(S,Frame,Beast,168.,2);
        const int32 Tubes=FMachine::Ports(Frame);
        const float FullHealth=S.Boss;
        int32 Fired=0,Mask=0;
        double First=-1.,Last=-1.;
        bool Actual=true;
        Aim=1.;
        Drift=0.;
        for(int32 I=0;I<310;I++){
            FOrder O;O.Line=I<103;
            Step(S,O);
            for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Discharge){
                ++Fired;
                if(Cue.Tube<0||Cue.Tube>=Tubes||(Mask&(1<<Cue.Tube))){Actual=false;continue;}
                Mask|=1<<Cue.Tube;
                if(First<0.)First=S.Elapsed;
                Last=S.Elapsed;
                const auto& Ball=P.Round(Cue.Tube);
                const FVector Exit=P.Machine.Port(Frame,Cue.Tube);
                Drift=FMath::Max(Drift,FVector::Distance(Cue.At,Exit));
                Drift=FMath::Max(Drift,FVector::Distance(Ball.Origin,Exit));
                Aim=FMath::Min(Aim,Cue.Direction|Ball.Velocity.GetSafeNormal());
                if((Cue.Direction|P.Machine.Bore)<.99)Actual=false;
            }
        }
        const bool Timing=Frame==1?(Last-First>=.13999&&Last-First<=.14+Tick+.00001):Last-First<.0001;
        Test(Actual&&Timing&&S.Salvos==1&&Fired==Tubes&&Mask==(1<<Tubes)-1&&
            P.RailHits>=1&&P.RailHits<=Fired&&S.Hits==1&&S.Chain==1&&S.Boss<FullHealth&&Aim>.99999&&Drift<.0001&&!P.InFlight(),
            TEXT("Every round leaves its own muzzle, the salvo crosses an animated surface"),
            FString::Printf(TEXT("M%02d K%02d salvos %d tubes %d mask %d gap %.4f hit %d cos %.6f drift %.7f"),
                Frame+1,Beast+1,S.Salvos,Fired,Mask,Last-First,P.RailHits,Aim,Drift));
        Setup(S,Frame,Beast,50.,0);
        int32 Held=0;double Gap=0.,Speed=0.,AnchorError=0.;const float HP=S.Boss;
        for(int32 I=0;I<217;I++){
            FOrder O;O.Grab=I==2||I==83;
            Step(S,O);
            const auto& M=P.Motion;
            if(M.HeldPart>=0){
                AnchorError=FMath::Max(AnchorError,FVector::Distance(
                    P.Machine.LeftHand.TransformPosition(M.HandContact),P.Animal.Point(M.HeldPart,M.Grip)));
            }
            if(M.HeldPart>=0&&!M.Throwing){
                ++Held;
                const double Distance=FVector::Distance(P.Machine.Palm,P.Animal.Point(M.HeldPart,M.Grip));
                Gap=FMath::Max(Gap,Distance);
            }
            if(M.Throws>0)Speed=FMath::Max(Speed,S.FoeV.Size2D());
        }
        Test(P.Motion.Grabs==1&&P.Motion.Throws==1&&Held>10&&Gap<6.&&Speed>21.&&
            S.Hits==1&&P.LastDamage.Hit()&&P.Motion.HeldPart<0&&S.Boss<HP,
            TEXT("Hand capture and release transfer momentum once"),
            FString::Printf(TEXT("M%02d K%02d captured %d ticks %d throws %d gap %.2f speed %.1f damage %.0f"),
                Frame+1,Beast+1,P.Motion.Grabs,Held,P.Motion.Throws,Gap,Speed,HP-S.Boss));
        Test(AnchorError<.5&&Held>10,TEXT("Both sides retain the same local grip through the wind-up"),
            FString::Printf(TEXT("M%02d K%02d palm anchor drift %.5f m"),Frame+1,Beast+1,AnchorError));
    }
    template<class Check>
    static void Tow(int32 Frame,int32 Beast,Check Test)
    {
        double Retreat=0.,Crossing=0.,Drift=0.,Tension=0.;
        int32 Stops=0;
        for(int32 Direction=0;Direction<2;Direction++){
            FSounding S;Setup(S,Frame,Beast,50.,0);
            const auto& P=S.Physics;
            const auto& M=P.Motion;
            for(int32 I=0;I<268;++I){
                FOrder O;O.Grab=I==2;
                if(I>71&&I<208){
                    if(Direction)O.Right=1.f;
                    else O.Forward=-1.f;
                }
                Step(S,O);
                if(M.HeldPart<0)continue;
                Drift=FMath::Max(Drift,FVector::Distance(P.Machine.LeftHand.TransformPosition(M.HandContact),
                    P.Animal.Point(M.HeldPart,M.Grip)));
                Tension=FMath::Max(Tension,double(M.HandSpring));
                if(Direction)Crossing=FMath::Max(Crossing,S.Foe.Y);
                else Retreat=FMath::Max(Retreat,50.-S.Foe.X);
            }
            if(M.Grabs==1&&M.HeldPart>=0&&S.Boss==S.BossMax){
                S.Receive(12.f);
                if(M.HeldPart<0&&!M.HandSpring&&M.Throws==0&&S.Hits==0)++Stops;
            }
        }
        Test(Retreat>1.25&&Crossing>5.&&Drift<.25&&Tension>.5&&Stops==2,
            TEXT("Back-step and sidestep transfer force through the palm until hit"),
            FString::Printf(TEXT("M%02d K%02d towed %.2f m lateral %.2f m contact drift %.5f m load %.2f freed %d"),
                Frame+1,Beast+1,Retreat,Crossing,Drift,Tension,Stops));
    }

    template<class Check>
    static void Falls(int32 Frame,Check Test,int32 FirstFoot)
    {
        FSounding S;
        double Wake[2]={0.,0.};
        double Floor=100.,Mount=0.,Height=100.;
        double PeakLift=0.,PeakBend=0.;
        int32 Count=0;
        for(int32 Run=0;Run<3;Run++){
            Setup(S,Frame,0,252.,Run==0?1:2);
            S.Physics.Next=FirstFoot;
            double Low=0.,Lift=0.;
            const float Started=S.Clock;
            for(int32 I=0;I<520;I++){
                // Controlled unbraced damage tests the recovery actuator in
                // isolation. Other fixtures exercise actual moving jaws.
                if(I==18||I==62||I==106)S.Receive(Run==2?41.f:26.f);
                FOrder O;O.Dash=Run==1&&I==165;
                const FMachine Before=S.Physics.Machine;
                Step(S,O);
                const auto& M=S.Physics.Motion;const auto& R=S.Physics.Machine;
                PeakLift=FMath::Max(PeakLift,FMath::Abs(R.Spine.GetLocation().Z-Before.Spine.GetLocation().Z)/Tick);
                for(int32 Side=0;Side<2;Side++){
                    PeakBend=FMath::Max(PeakBend,Before.Femur[Side].GetRotation().AngularDistance(R.Femur[Side].GetRotation())/Tick);
                    PeakBend=FMath::Max(PeakBend,Before.Tibia[Side].GetRotation().AngularDistance(R.Tibia[Side].GetRotation())/Tick);
                }
                Low=FMath::Max(Low,double(M.Down));Lift=FMath::Max(Lift,double(M.Rise));
                Height=FMath::Min(Height,FMath::Min(R.Knuckles.Z,R.Palm.Z)-FTideFrame::Floor);
                Mount=FMath::Max(Mount,PinDrift(S));
                if(S.Extension>.02f)Floor=FMath::Min(Floor,(S.Left==2?R.Muzzle:R.CutTip).Z-FTideFrame::Floor);
                if(Run<2&&Low>.8&&Wake[Run]==0&&!M.Recovering())Wake[Run]=S.Clock-Started;
            }
            if(Run<2&&Low>.85&&Lift>.76&&S.Physics.Motion.Falls==1&&S.Extension>.99f&&S.Playing())Count++;
            if(Run==2&&S.Page==EWatch::Loss&&S.Physics.Motion.Down>.99&&S.Extension<.01f)Count++;
        }
        Test(Count==3&&Wake[1]>.4&&Wake[1]<Wake[0]-.14&&Floor>=0&&Height>1.4&&Mount<.0001,
            TEXT("Fall, assisted rise, loss follow-through and tool clearance"),
            FString::Printf(TEXT("M%02d lead %d cases %d stand %.2f assisted %.2f hand %.2f tool %.2f pin %.7f"),
                Frame+1,FirstFoot,Count,Wake[0],Wake[1],Height,Floor,Mount));
        Test(PeakLift>10.&&PeakLift<65.&&PeakBend>1.&&PeakBend<16.,
            TEXT("Hydraulic descent and recovery rate at 120 Hz"),
            FString::Printf(TEXT("M%02d lead %d vertical %.2f m/s thigh or shin %.2f rad/s"),Frame+1,FirstFoot,PeakLift,PeakBend));
    }

    template<class Check>
    static void GroundSupport(int32 Id,Check Test)
    {
        FSounding S;
        int32 Braced=0,Single=0,Standing=0;
        double HighestWrist=0.,HighestKnee=0.,KneeRate=0.,ArmRate=0.,Error=0.;
        for(int32 Run=0;Run<4;++Run){
            Setup(S,Id,0,252.,Run%3);
            S.Physics.Next=Run&1;
            const auto& Body=S.Physics.Machine;
            for(int32 K=0;K<435;++K){
                FOrder O;
                O.Crouch=Run==0?K<278:Run==3&&K<197;
                if((Run==2&&K==72)||(Run==3&&K==197)){
                    S.Physics.LastContact.Surface=0;
                    S.Physics.LastContact.At=S.Pilot+FVector(10.,Run==2?5.:-5.,0.);
                    S.Receive(121.f);
                }
                if(Run==1&&(K==18||K==62||K==106))S.Receive(26.f);
                const FMachine Before=Body;
                Step(S,O);
                const auto& M=S.Physics.Motion;
                for(int32 I=0;I<2;++I){
                    KneeRate=FMath::Max(KneeRate,Body.Tibia[I].GetRotation().AngularDistance(Before.Tibia[I].GetRotation())/Tick);
                    ArmRate=FMath::Max(ArmRate,Body.Elbow[I].GetRotation().AngularDistance(Before.Elbow[I].GetRotation())/Tick);
                }
                Error=FMath::Max(Error,PinDrift(S));
                if(Run==0&&K>=228&&K<278&&M.Kneel>.99f){
                    ++Single;
                    HighestKnee=FMath::Max(HighestKnee,FMath::Abs(Body.KneePlane));
                }
                if(Run>1&&K>=390&&M.Down>.99f&&S.Page==EWatch::Loss){
                    ++Braced;
                    for(double Height:Body.WristPlane)HighestWrist=FMath::Max(HighestWrist,FMath::Abs(Height));
                }
            }
            if(Run<2&&S.Playing()&&S.Physics.Motion.Kneel<.01f&&S.Physics.Motion.Down<.01f)++Standing;
        }
        Test(Single==50&&Braced==90&&Standing==2&&HighestKnee<.08&&HighestWrist<.08&&Error<.0001,
            TEXT("Loaded knee, two-point palm support and return to standing"),
            FString::Printf(TEXT("M%02d kneel %d rear %.4f m hands %d gap %.4f m standing %d pin %.7f"),
                Id+1,Single,HighestKnee,Braced,HighestWrist,Standing,Error));
        Test(KneeRate>1.&&KneeRate<16.&&ArmRate>1.&&ArmRate<16.,
            TEXT("Hydraulic hinge speed through loss from a planted knee"),
            FString::Printf(TEXT("M%02d knee %.3f wrist %.3f rad/s"),Id+1,KneeRate,ArmRate));
    }

    template<class Check>
    static void ImpactTransfer(Check Test)
    {
        int32 Correct=0,Expected=0;
        double Peak=0.;
        for(int32 Frame=0;Frame<3;Frame++)for(int32 Turn=0;Turn<8;Turn++){
            FSounding S;Setup(S,Frame,0,208.,0);
            S.Heading=Turn*45.f;
            const FVector Front=S.Forward(),Right=FVector::UpVector^Front;
            S.Foe=S.Pilot+Front*208.;
            S.Physics.Initialize(S);
            auto& P=S.Physics;
            for(int32 Sign:{-1,1,-1,1}){
                // A precise follow-up from straight ahead retains the last
                // lateral reaction instead of flipping the hip to the far side.
                for(int32 Centre=0;Centre<2;Centre++){
                    P.LastContact.Surface=0;
                    P.LastContact.At=S.Pilot+Front*11.+Right*(Centre?0.:Sign*4.);
                    S.Receive(4.f);
                    ++Expected;
                    if(P.Motion.ImpactSide==Sign&&P.Motion.HitSide==(Sign>0?1:0))++Correct;
                    const float Prev=P.Machine.LoadTransfer;
                    Step(S);
                    Peak=FMath::Max(Peak,double(FMath::Abs(P.Machine.LoadTransfer-Prev)/Tick));
                }
            }
        }
        Test(Correct==Expected&&Peak>0.&&Peak<22.1,TEXT("Side impact, centre-line follow-up and reversed load"),
            FString::Printf(TEXT("matched %d/%d peak %.3f m/s"),Correct,Expected,Peak));
    }

    template<class Check>
    static void DriveResponse(int32 Id,Check Test)
    {
        FSounding S,B;
        int32 Cases=0;
        double Peak=0.,Return=0.,Balance=0.,Load=0.,Release=0.,Out=0.,Catch=0.,Nozzle=0.;
        bool Retained=true,Stopped=true;
        for(int32 Side:{-1,1}){
            Setup(S,Id,0,151.,0);Setup(B,(Id+1)%3,1,173.,0);
            for(int32 I=0;I<90;I++)Step(S);
            auto& P=S.Physics;
            P.LastContact.Surface=0;
            P.LastContact.At=P.Machine.Chest.GetLocation()+S.Broadside()*(11.*Side);
            P.LastContact.Direction=-S.Forward();
            S.Receive(14.f);
            for(int32 I=0;I<9;I++)Step(S);
            const FVector Stroke=P.Damper.Pos,Speed=P.Damper.Rate;
            const float Trim=S.Engine.Trim,Left=S.Engine.RPM[0],Right=S.Engine.RPM[1];
            S.SwapOpponent(B);
            Retained&=P.Damper.Pos.Equals(Stroke)&&P.Damper.Rate.Equals(Speed)&&
                B.Physics.Damper.Pos.IsNearlyZero()&&S.Engine.Trim==Trim&&S.Engine.RPM[0]==Left&&
                S.Engine.RPM[1]==Right&&S.BeastId==1&&B.BeastId==0;
            double Max=0.,Reverse=0.,RPM=0.;
            for(int32 I=0;I<172;I++){
                Step(S);
                Max=FMath::Max(Max,P.Damper.Pos.Y*Side);
                Reverse=FMath::Max(Reverse,-P.Damper.Pos.Y*Side);
                RPM=FMath::Max(RPM,double((S.Engine.RPM[0]-S.Engine.RPM[1])*Side));
                Nozzle=FMath::Max(Nozzle,FMath::Abs(double(S.Engine.Nozzle)));
            }
            if(Max>.08&&Reverse>.005&&RPM>.08&&P.Damper.Pos.Size()<.001)++Cases;
            Peak=FMath::Max(Peak,Max);Return=FMath::Max(Return,Reverse);Balance=FMath::Max(Balance,RPM);
            const float Idle=S.Engine.RPM[0];
            S.Change(EWatch::Paused);Step(S);
            Stopped&=Idle==S.Engine.RPM[0];
            Setup(S,Id,0,172.,0);
            for(int32 I=0;I<110;I++){
                FOrder O;O.Right=float(Side);O.Dash=I==1;Step(S,O);
                Out=FMath::Max(Out,double(-P.HeelLoad*Side));
                Catch=FMath::Max(Catch,double(P.HeelLoad*Side));
                Stopped&=S.Engine.Nozzle>=-20.f&&S.Engine.Nozzle<=1.f;
            }
        }
        Test(Cases==2&&Retained&&Stopped&&Nozzle<=20.001&&Out>.53&&Catch>.53,
            TEXT("Lateral hydraulic return, loaded rotor and physical continuity across lock transfer"),
            FString::Printf(TEXT("M%02d cases %d shock %.4f return %.4f split %.3f RPM switch %d heel %.3f/%.3f"),
                Id+1,Cases,Peak,Return,Balance,int32(Retained),Out,Catch));
        Setup(S,Id,0,54.,0);Setup(B,0,2,173.,0);
        for(int32 I=0;I<126;I++){
            FOrder O;O.Grab=I==2;O.Right=I>48?.46f:0.f;Step(S,O);
            if(S.Physics.Motion.HeldPart>=0)Load=FMath::Max(Load,S.Physics.Hand.Pos.X);
        }
        const FVector Stored=S.Physics.Hand.Pos;
        S.SwapOpponent(B);
        const bool Clean=S.Physics.Motion.HeldPart<0&&S.Physics.GripDemand.IsNearlyZero()&&
            B.Physics.Hand.Pos.IsNearlyZero()&&S.Physics.Hand.Pos.Equals(Stored);
        Step(S);Release=S.Physics.Hand.Pos.X;
        for(int32 I=0;I<145;I++)Step(S);
        Test(Clean&&Load>.1&&Release>.05&&S.Physics.Hand.Pos.Size()<.001,
            TEXT("Releasing the captured surface does not teleport or transfer the hydraulic load"),
            FString::Printf(TEXT("M%02d peak %.4f after switch %.4f settled %.6f"),Id+1,Load,Release,S.Physics.Hand.Pos.Size()));
    }

    template<class Check>
    static void Defense(Check Test)
    {
        float HP[5]{};int32 Parries=0,Return=0;
        double Contact=0.,Slide=0.;
        for(int32 Mode=0;Mode<5;Mode++){
            FSounding S;Setup(S,0,0,60.,0,ELeviathan::Bite,1.57f);
            bool Started=false;
            for(int32 I=0;I<260&&S.Move==ELeviathan::Bite;I++){
                FOrder O;
                if(!Started&&(Mode==1||Mode==2)&&S.MoveRatio()>=(Mode==1?.53f:.67f)){
                    O.Right=1.f;O.Dash=Started=true;
                }
                O.Anchor=(Mode==3&&S.MoveRatio()>.73f)||(Mode==4&&S.MoveRatio()>.26f);
                Step(S,O);
                if(Mode==0&&S.Hurt>0&&Contact<=0.)Contact=S.Elapsed;
            }
            HP[Mode]=S.Health;
            if(Mode==1)Slide=FMath::Abs(S.Pilot.Y);
            if(Mode==3){
                Parries=S.Parries;
                FOrder O;O.Punch=true;Step(S,O);
                Return=S.Physics.Motion.CounterStroke>.5f&&S.Recoil>0.f;
            }
        }
        Test(HP[0]<90.f&&Contact>1.1&&Slide>23.&&HP[1]==100.f&&HP[2]<90.f&&
            HP[3]==100.f&&HP[4]>HP[0]&&HP[4]<100.f&&Parries==1&&Return,
            TEXT("Same bite, standing contact vs early and late sidestep vs two guard timings"),
            FString::Printf(TEXT("contact %.3fs sidestep %.2fm hp %.1f / %.1f / %.1f / %.1f / %.1f counter %d"),
                Contact,Slide,HP[0],HP[1],HP[2],HP[3],HP[4],Return));
        for(int32 Id=0;Id<3;Id++){
            FSounding S;Setup(S,0,Id,52.,0,ELeviathan::Rake,FAbyssProfile::For(Id).Swipe);
            while(S.Move==ELeviathan::Rake&&S.Elapsed<4.f&&!S.ImpactDone)Step(S);
            const auto& P=S.Physics;const auto& A=P.Animal;
            const int32 Index=P.LastContact.Surface;
            const bool Right=Index>0&&Index<A.Num&&A.Bind->Side[Index]>0;
            Test(S.Health<100.f&&Right&&S.Elapsed>1.15f,TEXT("Committed side rake contacts with the active limb"),
                FString::Printf(TEXT("K%02d part %d time %.3f damage %.1f"),Id+1,Index,S.Elapsed,100.f-S.Health));
        }
    }

    template<class Check>
    static void Exchange(Check Test)
    {
        FSounding A,B,C;Setup(A,0,0,54.,0);Setup(B,1,1,142.,2);Setup(C,2,2,181.,1);
        B.Attack(ELeviathan::Plunge,1.8f);
        for(int32 I=0;I<90;I++){
            FOrder O;O.Grab=I==2;Step(A,O);Step(B);Step(C);
        }
        const float Depth=B.Physics.Depth;
        const float Before=B.MoveTime;
        const FVector Head=B.Physics.Animal.Target(true);
        const int32 HadGrip=A.Physics.Motion.Grabs;
        A.Health=78.f;B.Health=59.f;
        C.CopyOpponentFrom(B);
        const bool Snapshot=C.FrameId==2&&C.Left==1&&C.BeastId==1&&C.MoveTime==Before&&
            C.Physics.Animal.Target(true).Equals(Head)&&C.Physics.Depth==Depth;
        A.SwapOpponent(B);
        const bool SwapOK=A.BeastId==1&&B.BeastId==0&&A.Physics.Animal.Target(true).Equals(Head)&&
            A.MoveTime==Before&&A.Physics.Depth==Depth&&A.FrameId==0&&B.FrameId==1&&A.Health==78.f&&B.Health==59.f&&
            A.Physics.Motion.HeldPart<0&&A.Physics.Line.Link<0&&HadGrip==1;
        Step(A);
        Test(Snapshot&&SwapOK&&C.MoveTime==Before&&A.MoveTime>Before&&C.Physics.Animal.Target(true).Equals(Head),
            TEXT("Multi-actor opponent snapshot, detach, swap and independent advance"),
            FString::Printf(TEXT("snapshot %d swap %d grabs %d depth %.2f"),int32(Snapshot),int32(SwapOK),HadGrip,Depth));
    }

    template<class Check>
    static void Gait(int32 Id,Check Test)
    {
        FSounding S;Setup(S,0,Id,186.,0);
        auto& A=S.Physics.Animal;
        int32 Checks=0,Contact=0;double Peak=0.,Error=0.,Shell=0.;
        for(int32 I=0;I<350;I++){
            const auto Prev=A;
            S.FoeV=I<90?FVector::ZeroVector:FVector(-15,0,0);
            S.Foe+=S.FoeV*Tick;S.Clock+=Tick;
            A.FollowPose(S,Tick);
            int32 Foot=0;
            for(int32 J=1;J<A.Num;J++){
                const auto Role=A.Bind->Role[J];
                const auto& Parent=A.Link[A.Bind->Parent[J]];
                const auto& Link=A.Link[J];
                const double Gap=FVector::Distance(Parent.TransformPosition(A.Bind->Local[J]),Link.GetLocation());
                Error=FMath::Max(Error,Gap);
                Peak=FMath::Max(Peak,Link.GetRotation().AngularDistance(Prev.Link[J].GetRotation())/Tick);
                if(Role==EAbyssPart::Shell)Shell=FMath::Max(Shell,Link.GetRotation().AngularDistance(Parent.GetRotation()));
                const bool Paw=Id==2?Role==EAbyssPart::Toe:Id==0&&(Role==EAbyssPart::Paw||Role==EAbyssPart::Heel);
                if(!Paw)continue;
                if(A.Feet[Foot].Bearing&&Prev.Feet[Foot].Bearing){
                    Checks++;
                    if(FMath::Abs(A.Landmark[J].Z-FTideFrame::Floor)<.14)Contact++;
                }
                ++Foot;
            }
        }
        const int32 Expected=Id==0?4:Id==1?0:6;
        const bool Good=Id==1?Checks==0:Checks>Expected*125&&Contact>Checks*.9;
        Test(Good&&Shell<.001&&Peak<5.67&&Error<.0001,TEXT("Continuous creature gait, feet on bed and fixed shell"),
            FString::Printf(TEXT("K%02d contact %d/%d rad/s %.3f shell %.6f pin %.7f"),Id+1,Contact,Checks,Peak,Shell,Error));
    }

    // Each exposed foot, jaw, tine and tail patch must stay above the support
    // plane during ordinary movement. Intentional dives and ship impact tosses
    // are separate scenarios. This also exercises the BVH with known positives.
    template<class Check>
    static void GroundPlane(int32 Id,Check Test)
    {
        using E=ELeviathan;
        const auto& Profile=FAbyssProfile::For(Id);
        int32 Cases=0,Frames=0,Overlaps=0,Closest=-1,Checked=0;
        double Low=0.,PinError=0.;
        for(int32 Side:{0,1})for(E Move:{E::Recover,E::Bite,E::Rake,E::Hunt,E::Exposed,E::Ring}){
            if(Side&&Move!=E::Rake)continue;
            const float Span=Move==E::Bite?Profile.Windup:Move==E::Rake?Profile.Swipe:
                Move==E::Exposed?Profile.Exposed:Move==E::Ring?Profile.Howl:4.f;
            FSounding S;
            Setup(S,0,Id,Move==E::Hunt?196.:55.,0,Move,Span);
            auto& A=S.Physics.Animal;
            S.Pattern=Side;
            A.Solve(S);
            int32 Samples=0;
            for(int32 Frame=0;Frame<int32(Span*120)-2&&S.Move==Move;Frame++){
                if(Frame)Step(S);
                if(S.Move!=Move||S.Physics.Depth<-.1f)continue;
                for(int32 I=0;I<A.Num;I++){
                    if(I){
                        const FVector Pin=A.Point(A.Bind->Parent[I],A.Bind->Local[I]);
                        PinError=FMath::Max(PinError,FVector::Distance(Pin,A.Link[I].GetLocation()));
                    }
                    FVector Ground;
                    if(Carapace::Below(A,I,FTideFrame::Floor-.03,Ground)){
                        const double Error=Ground.Z-FTideFrame::Floor;
                        ++Overlaps;
                        if(Error<Low){Low=Error;Closest=I;}
                    }
                    if(!Samples&&Carapace::Below(A,I,A.Landmark[I].Z+.01,Ground)&&Ground.Z<=A.Landmark[I].Z+.001)++Checked;
                }
                ++Samples;
            }
            if(Samples>80)++Cases;
            Frames+=Samples;
        }
        Test(Cases==7&&Frames>=1000&&Checked==7*Carapace::Skeleton(Id)->Num&&Overlaps==0&&PinError<.0001,
            TEXT("Seven full-rate motions retain creature pins and bed clearance"),
            FString::Printf(TEXT("K%02d cases %d frames %d signals %d overlaps %d min %.4f bone %d drift %.7f"),
                Id+1,Cases,Frames,Checked,Overlaps,Low,Closest,PinError));
    }

    template<class Check>
    static void BlockedBlade(int32 Id,Check Test)
    {
        FSounding S;S.Region=Id;
        Setup(S,Id,0,116.,1);
        // The double scythe can pass over the low sill when tracking
        // a high target. Hold the manual sight line for a direct wall hit.
        S.Pilot={-329.,164.,0.};
        S.Locked=Id!=2;S.Heading=0.f;S.Foe={-165.,164.,0.};S.FoeYaw=180.f;
        auto& P=S.Physics;
        P=FDynamics{};P.Initialize(S);
        int32 Blocked=0,Gate=0;
        double Reach=1.;
        for(int32 I=0;I<376;++I){
            FOrder O;O.Line=I<117;
            Step(S,O);
            if(P.BladeBlocked){
                ++Blocked;Reach=FMath::Min(Reach,double(S.Extension));
                // Re-open the target-local damage bit, as when switching to
                // a fresh enemy during a multi-target replay. The physical
                // obstruction is global to this blade until it is recovered.
                S.Cut=false;
            }
            for(const auto& E:S.Cues)if(E.Kind==EBeat::Crash&&E.Surface==ContactSurface::Gate)++Gate;
        }
        Test(Blocked>35&&Gate==1&&P.SwordHits==0&&S.Hits==0&&S.Slashes==1&&
            S.Sweep==0.f&&!P.BladeBlocked&&S.Extension>.99f&&Reach<.35&&S.Boss==S.BossMax,
            TEXT("Gate arrests the blade until recovery, even if the target damage bit is cleared"),
            FString::Printf(TEXT("region %d M%02d gate %d block %d minimum %.3f final %.3f"),
                Id,Id+1,Gate,Blocked,Reach,S.Extension));
    }

    template<class Check>
    static void IsolatedActors(Check Test)
    {
        FSounding S;
        Setup(S,1,2,168.,2);
        S.Boss=3.f;
        const float Before=S.MoveTime;
        const FVector Boat=S.Boat,Target=S.Physics.Animal.Target(true),Root=S.Foe;
        const int32 Score=S.Score,Won=S.Opt.Survived;
        for(int32 I=0;I<230;I++){
            FOrder O;O.Line=I<103;O.Right=I<41?.34f:0.f;
            S.Cues.Reset();S.IntegrateFollower(Tick,O);
        }
        Test(S.Boss==0.f&&S.Physics.RailHits==1&&S.MoveTime==Before&&S.Foe.Equals(Root)&&
            S.Physics.Animal.Target(true).Equals(Target)&&S.Boat.Equals(Boat)&&S.Score==Score&&
            S.Opt.Survived==Won&&S.Page==EWatch::Battle&&FMath::Abs(S.Pilot.Y)>.3&&
            FMath::Abs(S.Elapsed-230.f*Tick)<.0001f,
            TEXT("Wingman moves and defeats a target without advancing its mesh, the ferry or the result"),
            FString::Printf(TEXT("hp %.1f hits %d time %.5f move %.5f pilot %.2f"),S.Boss,
                S.Physics.RailHits,S.Elapsed,S.MoveTime,S.Pilot.Y));
        Setup(S,0,0,60.,0,ELeviathan::Bite,1.57f);
        const FVector Start=S.Pilot,View=S.Physics.Machine.Head.GetLocation(),Hull=S.Boat;
        int32 Contacts=0;
        for(int32 I=0;I<210;I++){
            const float HP=S.Health;
            S.Cues.Reset();S.IntegrateEnemy(Tick);
            if(S.Health<HP)++Contacts;
        }
        Test(Contacts==1&&S.Health<90.f&&S.Health>70.f&&S.Pilot.Equals(Start)&&S.Boat.Equals(Hull)&&
            S.Physics.Machine.Head.GetLocation().Equals(View)&&FMath::Abs(S.Elapsed-210.f*Tick)<.0001f&&
            S.Physics.LastContact.Hit()&&S.Page==EWatch::Battle,
            TEXT("An off-focus bite strikes once without advancing the target or ferry"),
            FString::Printf(TEXT("hp %.1f contacts %d time %.5f"),S.Health,Contacts,S.Elapsed));
        S.Change(EWatch::Paused);
        const float At=S.Elapsed;
        S.IntegrateEnemy(Tick);S.IntegrateFollower(Tick,FOrder{});
        Test(S.Elapsed==At&&S.Delta==0.f,TEXT("Both tactical slices stop in pause"),
            FString::Printf(TEXT("time %.5f delta %.5f"),S.Elapsed,S.Delta));
    }

    // The original stress setups put TailB against the ice bank, the
    // entire head inside the gate, or a planted claw through the jamb.
    // Preserve all of them, including the three synthetic occlusion rays.
    // Placement must finish before the first real 120 Hz step.
    template<class Check>
    static void BerthOrigins(Check Test)
    {
        int32 Count=0,Initial=0,Stable=0;
        double Distance=0.,Jump=0.;
        for(int32 Sample=0;Sample<12;++Sample){
            FSounding S;
            if(Sample==0){
                S.Region=1;
                Setup(S,0,1,120.,0);
                S.Opt.Level=1;
                S.Pilot={-125.,-85.,0.};
                S.Foe=S.Boat+FVector(0.,102.,0.);
                S.FoeYaw=-90.f;
                S.Attack(ELeviathan::Rush,5.9f);
            }else if(Sample<=3){
                Setup(S,Sample-1,0,186.,2);
                S.Locked=false;S.Pitch=-19.f;S.Heading=90.f;
                S.Pilot={-253.,40.,0.};S.Foe={-253.,204.,0.};S.FoeYaw=-90.f;
            }else if(Sample<=5){
                Setup(S,2,2,87.,0);
                const double Side=Sample==4?-1.:1.;
                S.Foe={-253.,Side*94.,0.};
                S.Pilot=S.Foe+FVector(77.,0.,0.);
                S.FoeYaw=float(Side*90.);
                S.FoeV=FVector(4.,-Side*7.,0.);
            }else if(Sample<=8){
                S.Region=Sample-6;
                Setup(S,0,0,63.,2);
                S.Foe={-253.,190.,0.};S.FoeYaw=-90.f;
            }else{
                S.Region=Sample-9;
                Setup(S,S.Region,0,116.,1);
                S.Pilot={-253.,94.,0.};S.Heading=90.f;
                S.Foe={-253.,210.,0.};S.FoeYaw=-90.f;
            }
            const auto Start=S.Foe;
            auto& P=S.Physics;
            P.Animal.Solve(S);
            Initial+=Carapace::BerthContact(S)>=0;
            P.Initialize(S);
            const double Offset=FVector::Dist2D(Start,S.Foe);
            Distance=FMath::Max(Offset,Distance);
            bool Clear=Offset>.001&&Carapace::BerthContact(S)<0&&Carapace::KeelRoom(P.Animal,.01)>=-.00001;
            const auto Once=S.Foe;
            P.Initialize(S);
            Clear&=FVector::Dist2D(S.Foe,Once)<1.e-5;
            for(int32 I=0;I<120;++I){
                const auto From=S.Foe;
                Step(S);
                Jump=FMath::Max(Jump,FVector::Dist2D(S.Foe,From));
                Clear&=Carapace::BerthContact(S)<0&&Carapace::KeelRoom(P.Animal,.01)>=-.00001;
            }
            Stable+=Clear;
            ++Count;
        }
        Test(Count==12&&Initial==Count&&Stable==Count&&Jump<1.5,
            TEXT("Invalid berth placements clear the real wall before play and stay clear for 120 steps"),
            FString::Printf(TEXT("initial %d/%d clear %d shift %.3f step %.3f"),Initial,Count,Stable,Distance,Jump));
    }

    template<class Check>
    static void GripPhases(Check Test)
    {
        // Three independent upper-jaw contacts. These starts put the sleeve
        // nearest the brow, load the short arm, or trap a thumb on the nose.
        // Distances are clear on the 24-phase grid audited in GripPressure.
        constexpr int32 Phase[]={7,12,1};
        constexpr double Range[]={58.,66.25,58.25};
        for(int32 Frame=0;Frame<3;++Frame){
            FSounding S;S.Clock=.49f*Phase[Frame];
            Setup(S,Frame,0,Range[Frame],0);
            const auto& P=S.Physics;
            const auto& G=P.Motion;
            int32 Link=-1,Held=0,Loaded=0,Released=-1,Open=-1,Still=0,Longest=0;
            FVector Patch=FVector::ZeroVector,Pad=FVector::ZeroVector;
            double Error=0.,Pins=0.,Separation=0.;
            bool Fixed=true;
            for(int32 I=0;I<200;++I){
                const auto Start=P.Machine.LeftHand.GetLocation();
                const auto Stops=P.Arrests;
                FOrder O;O.Grab=I==2||I==83;
                Step(S,O);
                const auto& Hand=P.Machine.LeftHand;
                if(G.HeldPart>=0){
                    if(Link<0){Link=G.HeldPart;Patch=G.Grip;Pad=G.HandContact;}
                    if(Link>=P.Animal.Num){Fixed=false;break;}
                    Fixed&=G.HeldPart==Link&&FVector::Distance(Patch,G.Grip)<1.e-6&&FVector::Distance(Pad,G.HandContact)<1.e-6;
                    ++Held;
                    if(G.ImpactArmed)++Loaded;
                    Still=P.Arrests>Stops&&FVector::Distance(Start,Hand.GetLocation())<1.e-6?Still+1:0;
                    Longest=FMath::Max(Longest,Still);
                    Pins=FMath::Max(Pins,PinDrift(S));
                    Error=FMath::Max(Error,FVector::Distance(Hand.TransformPosition(Pad),P.Animal.Point(Link,Patch)));
                }else if(Link>=0&&Link<P.Animal.Num&&Open<0){
                    if(Released<0)Released=I;
                    Separation=FVector::Distance(Hand.TransformPosition(Pad),P.Animal.Point(Link,Patch));
                    if(Separation>.04)Open=I;
                }
            }
            Test(Fixed&&G.Grabs==1&&G.Throws==1&&G.HeldPart<0&&Held>=60&&Loaded>=24&&
                Longest<12&&Pins<.0001&&Error<.04&&Released>83&&Open>=Released&&Open-Released<=6,
                TEXT("Loaded wrist follows one material point and opens on the throw"),
                FString::Printf(TEXT("M%02d K01 t %.2f range %.2f held %d loaded %d stopped %d drift %.6f pin %.7f release %d open %d gap %.4f"),
                    Frame+1,.49*Phase[Frame],Range[Frame],Held,Loaded,Longest,Error,Pins,Released,Open,Separation));
        }
    }

    template<class Check>
    static void IsolatedHoist(Check Test)
    {
        // Run a live 1v3 throw. A secondary hunter borrows the pilot state
        // to aim a bite, but may not inherit the lift on the first target.
        // Fork only the two counterfactual one-tick hunts, never the throw.
        auto Fork=MakeUnique<FTactical>();
        int32 Complete=0,Armed=0,Compared=0,Wrong=0;
        double Rise=0.,Rate=0.;
        for(int32 Frame=0;Frame<3;++Frame)for(int32 Beast=0;Beast<3;++Beast){
            FSounding S;S.Region=Frame;S.Formation=1;
            Setup(S,Frame,Beast,50.,0);
            auto Fleet=MakeUnique<FTactical>();
            Fleet->Begin(S);
            int32 Bearing=0,Loaded=0;
            for(int32 I=0;I<217;++I){
                FOrder O;O.Grab=I==2||I==83;
                S.Cues.Reset();
                Fleet->Update(S,Tick,O);
                const auto& P=S.Physics;
                const auto& Grip=P.Motion;
                if(Grip.HeldPart<0)continue;
                ++Bearing;
                if(!Grip.ImpactArmed)continue;
                ++Loaded;++Armed;
                if(Grip.HeldPart>=P.Animal.Num||!P.Hoisted()||
                   P.PinnedParts()!=(uint64(1)<<Grip.HeldPart))++Wrong;
                for(int32 K=0;K<3;++K)if(K!=S.BeastId){
                    auto Sample=[&](bool Release){
                        *Fork=*Fleet;
                        FSounding Pilot=S;
                        if(Release)Pilot.Physics.ReleaseGrip();
                        auto& Track=Fork->Contact(Pilot,K);
                        Fork->Hunt(Pilot,Track,Tick);
                        return FVector(Track.Physics.Depth,Track.Physics.VerticalSpeed,0.);
                    };
                    const FVector WithGrip=Sample(false);
                    const FVector D=WithGrip-Sample(true);
                    Rise=FMath::Max(Rise,FMath::Abs(D.X));
                    Rate=FMath::Max(Rate,FMath::Abs(D.Y));
                    ++Compared;
                }
            }
            const auto& Grip=S.Physics.Motion;
            if(Bearing>10&&Loaded>0&&Grip.Grabs==1&&Grip.Throws==1&&Grip.HeldPart<0&&
               S.Boss<S.BossMax&&!S.Physics.Hoisted())Complete|=1<<(Frame*3+Beast);
        }
        Test(Complete==511&&Compared==Armed*2&&Wrong==0&&Rise<.000001&&Rate<.000001,
            TEXT("A live 1v3 throw lifts only the held creature across all chassis and targets"),
            FString::Printf(TEXT("mask %d/511 armed %d unrelated %d wrong %d lift %.7f m rate %.7f m/s"),
                Complete,Armed,Compared,Wrong,Rise,Rate));
    }

    template<class Check>
    static void TwinHull(int32 Id,Check Test)
    {
        // Spread the three approaches over bow, broadside and stern quarter.
        // The broadside used to miss K02's entire rush at this bearing.
        FSounding S;S.Region=Id;
        Setup(S,0,Id,120.,0);
        S.Opt.Level=1;
        S.Pilot=FVector(-125.,-85.,0.);
        // The north approach needs the western reach of the route.
        // At Y=92 the long pumping tail starts inside the ice shelf.
        // Keep the 102 m broadside distance, bearing and incoming speed.
        if(Id==1)S.Boat=FVector(-168.,22.,0.);
        const float Angle=Id==0?180.f:Id==1?90.f:315.f;
        S.Foe=S.Boat+FRotator(0,Angle,0).Vector()*102.;
        S.FoeYaw=FRotator::NormalizeAxis(Angle+180.f);
        S.Attack(ELeviathan::Rush,5.9f);
        auto& P=S.Physics;P.Initialize(S);
        const float Start=S.Shell;
        int32 TickAt=-1,Crashes=0;
        double HullGap=1.e6,BoneGap=1.e6,Error=1.e6,Normal=1.,Impulse=0.,PeakRoll=0.;
        for(int32 I=0;I<710&&I<(TickAt<0?710:TickAt+124);++I){
            if(TickAt<0&&S.Move!=ELeviathan::Rush)break;
            Step(S);
            for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Crash&&Cue.Surface==ContactSurface::Ferry){
                ++Crashes;
                Error=FVector::Distance(Cue.At,P.LastContact.At);
            }
            PeakRoll=FMath::Max(PeakRoll,FMath::Abs(double(P.Roll)));
            if(TickAt>=0||S.Shell>=Start)continue;
            TickAt=I;
            const FBlow& Hit=P.LastContact;
            if(!Hit.Hit()||Hit.Surface>=P.Animal.Num)break;
            // The impact and its cue occur at the instant of the strike.
            // Reconstruct that instant before the post-impact correction,
            // then require physical separation on the final rendered pose.
            const FVector Position(S.Boat.X,S.Boat.Y,P.Heave);
            const FRotator Orientation(P.Pitch,P.HullYaw,P.Roll);
            const FTransform Hull(Orientation,Position-P.BoatCorrection);
            FBlow Face;
            if(Carapace::SweepFerry(Id,Hull,Hit.At+Hit.Normal*.04,Hit.At-Hit.Normal*.04,0.,Face))
                HullGap=FVector::Distance(Hit.At,Face.At);
            BoneGap=FVector::Distance(Hit.At,P.Animal.Link[Hit.Surface].TransformPosition(Hit.Local)-P.AnimalCorrection);
            if(Carapace::FerryImpact(Id,FTransform(Orientation,Position),P.Animal,Face))HullGap=1.e6;
            Normal=Hit.Direction|Hit.Normal;
            Impulse=P.ShipV.Size2D();
        }
        Test(TickAt>0&&Crashes==1&&Start-S.Shell==35.f&&HullGap<.002&&BoneGap<.0001&&Error<.0001&&
             Normal<=0.&&Impulse>.5&&Impulse<=17.001&&PeakRoll>.1&&PeakRoll<24.,
             TEXT("Rush intersects both real surfaces before one ferry damage and a rolling response"),
             FString::Printf(TEXT("K%02d tick %d hits %d gaps %.6f %.6f cue %.6f n.v %.3f dv %.2f roll %.2f"),
                 Id+1,TickAt,Crashes,HullGap,BoneGap,Error,Normal,Impulse,PeakRoll));

        // Trace along the open passage under the deck; then across both
        // inner hull walls, while all three ship rotations are active.
        const FTransform Tilted(FRotator(5.8,146.,-12.4),{17.,-30.,.72});
        bool Open=true;
        double Beam=0.;
        for(int32 Side:{-1,1}){
            FBlow Empty,Outer;
            const FVector A=Tilted.TransformPosition({-25.,3.*Side,.8});
            const FVector B=Tilted.TransformPosition({25.,3.*Side,.8});
            Open&=!Carapace::SweepFerry(Id,Tilted,A,B,.45,Empty);
            FBlow Inner;
            const FVector Mid=Tilted.GetLocation();
            const FVector End=Tilted.TransformPosition({0.,14.*Side,0.});
            const bool Port=Carapace::SweepFerry(Id,Tilted,Mid,End,0.,Inner);
            const bool Shell=Carapace::SweepFerry(Id,Tilted,End,Mid,0.,Outer);
            const double Clear=FVector::Distance(Mid,Inner.At),Breadth=FVector::Distance(Inner.At,Outer.At);
            Beam+=Breadth*.5;
            Open&=Port&&Shell&&Clear>5.4&&Clear<5.8&&Breadth>5.1&&Breadth<5.5;
        }
        Test(Open,TEXT("Moving catamaran floats keep a clear channel and solid inner walls"),
             FString::Printf(TEXT("region %d clear %d waterplane width %.3f"),Id,int32(Open),Beam));
    }

    template<class Check>
    static void Harbour(int32 Id,Check Test)
    {
        FSounding S;S.Region=Id;
        Setup(S,0,0,63.,2);
        const bool Bound=Carapace::PrepareHarbour(Id);
        Test(Bound,TEXT("Production harbour surface loaded"),FString::Printf(TEXT("region %d"),Id));
        if(!Bound)return;
        for(int32 Side:{-1,1}){
            const FVector Start(-253.,110.*Side,10.),End(-253.,205.*Side,10.);
            FBlow Gate,Above,Aperture,HighLift;
            const bool Low=Carapace::SweepHarbour(Id,Start,End,0.,Gate);
            const bool Air=!Carapace::SweepHarbour(Id,Start+FVector(0,0,87.),End+FVector(0,0,87.),0.,Above);
            const bool Tower=Carapace::SweepHarbour(Id,Start+FVector(0,0,20.),End+FVector(0,0,20.),0.,Aperture);
            const bool LiftClear=!Carapace::SweepHarbour(Id,{284.,16.,73.},{284.,149.,73.},1.,HighLift);
            Test(Low&&Gate.Surface==ContactSurface::Gate&&Gate.At.Y*Side>143.&&Gate.At.Y*Side<148.&&
                (Gate.Normal|Gate.Direction)<-.25&&Air&&Tower==(Id==0)&&LiftClear,
                TEXT("Gate blocks both banks, passes the crane and respects the actual arch opening"),
                FString::Printf(TEXT("region %d side %d y %.4f normal %.3f overhead %d tower %d crane %d"),
                    Id,Side,Gate.At.Y,Gate.Normal|Gate.Direction,int32(Air),int32(Tower),int32(LiftClear)));
        }
        FBlow Pole;
        const bool Bank=Carapace::SweepHarbour(Id,{-193.,196.,5.},{-193.,257.,5.},0.,Pole);
        Test(Bank&&Pole.Surface==ContactSurface::Shore&&Pole.At.Y>214.&&Pole.At.Y<222.,
            TEXT("Registered quay face intercepts the shot at its mesh"),FString::Printf(TEXT("region %d y %.4f"),Id,Pole.At.Y));

        const FVector Source(-305.,161.,10.);
        S.Foe=FVector(-176.,161.,0.);
        S.FoeYaw=180.f;
        auto& P=S.Physics;
        P.Initialize(S);
        const float HP=S.Boss;
        auto Count=[&](int32 Surface){
            int32 Hits=0;
            for(const auto& E:S.Cues)if(E.Kind==EBeat::Crash&&E.Surface==Surface&&(E.Normal|E.Direction)<-.15)++Hits;
            return Hits;
        };
        auto Round=[&](FVector At,FVector Aim){
            S.Cues.Reset();
            P.Shot=FFlight{};P.Shot.Flying=true;P.Shot.Strength=.9f;
            P.Shot.At=P.Shot.Origin=At;P.Shot.Velocity=Aim*986.;
            for(int32 I=0;I<75&&P.Shot.Flying;++I)P.FireControl(S,Tick,P.Animal);
        };
        FBlow Blocked;
        const bool Behind=Carapace::Sweep(P.Animal,P.Animal,Source,Source+FVector(104.,0.,0),0.,Blocked);
        Round(Source,FVector::ForwardVector);
        const int32 GateHits=Count(ContactSurface::Gate);
        const double EndX=P.Shot.At.X;
        S.Left=S.Requested=0;S.Cues.Reset();
        S.CatchTime=1.f;S.Linked=true;P.Machine.Socket=Source;
        P.Line.Reset(Source);P.Line.HookV=FVector(358.,0,0);
        for(int32 I=0;I<75&&S.Linked;++I)P.Grapnel(S,Tick,P.Animal);
        const int32 BoltHits=Count(ContactSurface::Gate);
        Test(Behind&&Blocked.At.X>EndX&&EndX< -273.&&GateHits==1&&BoltHits==1&&!S.Linked&&P.Line.Link<0&&
            P.RailHits==0&&P.WallHits==2&&S.Boss==HP&&S.Hits==0,
            TEXT("Rail and bolt strike the gate once each before a real hidden target"),
            FString::Printf(TEXT("region %d target %.2f rail %.2f crashes %d/%d damage %.1f"),
                Id,Blocked.At.X,EndX,GateHits,BoltHits,HP-S.Boss));
        S.Boat=FVector::ZeroVector;
        const float StartHull=S.Shell;
        const double Heave=P.Heave;
        Round(FVector(0,-50.,Heave+6.),FVector::RightVector);
        Test(Count(ContactSurface::Ferry)==1&&P.Shot.At.Y< -8.&&P.Shot.At.Y> -12.&&S.Shell==StartHull&&
            P.ShipV.Size()>.01&&S.Boss==HP,
            TEXT("A friendly ferry stops a projectile and receives an impulse without losing hull"),
            FString::Printf(TEXT("region %d beam %.3f impulse %.3f hull %.1f"),Id,P.Shot.At.Y,P.ShipV.Size(),S.Shell));
    }

    template<class Check>
    static void FireLanes(int32 Frame,Check Test)
    {
        const int32 Barrels=FMachine::Ports(Frame);
        for(int32 Trial=0;Trial<4;++Trial){
            const bool Gate=Trial==0,Wake=Trial==1,Near=Trial==2;
            FSounding S;
            Setup(S,Frame,0,Near?42.:186.,2);
            if(Gate){
                // Aim along the apron. The original point behind its north
                // face is narrower than a body between the gate and quay.
                S.Locked=false;S.Pitch=-19.f;S.Heading=0.f;
                S.Pilot=FVector(-344.,164.,0.);S.Foe=FVector(-154.,164.,0.);S.FoeYaw=180.f;
            }else if(Wake){
                S.Locked=false;S.Pitch=-49.f;S.Heading=178.f;
            }
            auto& P=S.Physics;P.Initialize(S);
            const float Initial=S.Boss;
            int32 Shots=0,Mask=0,Stopped=0,Waves=0,Clicks=0,Blocked=0;
            bool Separate=true;
            double Travel=0.,Drift=0.,Motion=0.;
            FVector Saved=FVector::ZeroVector;
            for(int32 K=0;K<315;++K){
                FOrder Order;Order.Line=K<103;
                if(Trial==3&&K>=90&&K<151)Order.Right=.57f;
                Step(S,Order);
                Travel=FMath::Max(Travel,double(P.RailBack));
                if(P.Obstructed)Blocked++;
                for(const auto& Cue:S.Cues){
                    if(Cue.Kind==EBeat::Discharge){
                        if(Cue.Tube<0||Cue.Tube>=Barrels||Mask&(1<<Cue.Tube)){Separate=false;continue;}
                        ++Shots;Mask|=1<<Cue.Tube;
                        const FVector Port=P.Machine.Port(Frame,Cue.Tube);
                        if(Cue.Tube==0&&Frame==1)Saved=P.Machine.Port(Frame,1);
                        if(Cue.Tube==1&&Frame==1)Motion=FVector::Distance(Saved,Port);
                        Drift=FMath::Max(Drift,FVector::Distance(Cue.At,Port));
                    }
                    if(Cue.Kind==EBeat::Crash&&Cue.Surface==ContactSurface::Gate){
                        if(Cue.At.Y<143.||Cue.At.Y>204.||(Cue.Normal|Cue.Direction)>=0.)Separate=false;
                        ++Stopped;
                    }
                    if(Cue.Kind==EBeat::Splash&&Cue.Surface==ContactSurface::Water)++Waves;
                    if(Cue.Kind==EBeat::Click)++Clicks;
                }
            }
            const bool Volley=Separate&&Shots==Barrels&&Mask==((1<<Barrels)-1)&&S.Salvos==1&&Drift<.0001&&!P.InFlight();
            const bool Clear=S.Boss==Initial&&!P.RailHits;
            const bool Pass=Gate?Volley&&Clear&&Stopped==Shots&&P.WallHits==Shots:
                Wake?Volley&&Clear&&!Stopped&&Waves==Shots&&P.WaterHits==Shots:
                Near?Clear&&Travel>8.&&FMath::Abs(Travel-S.Frame().MaxSetback())<.001&&
                    Blocked>=1&&Clicks==1&&Shots==0&&S.Salvos==0&&!P.InFlight():
                Volley&&P.RailHits>=1&&S.Boss<Initial&&(Frame!=1||Motion>.1);
            Test(Pass,Gate?TEXT("Intercept every barrel at the actual gate"):
                Wake?TEXT("Each projectile crosses the sea surface once"):
                Near?TEXT("Each obstructed barrel retracts and inhibits fire at minimum range"):
                TEXT("Firing from a moving platform follows the actual post-recoil muzzle"),
                FString::Printf(TEXT("M%02d launches %d mask %d gate %d water %d/%d click %d trim %.2f blocked %d drift %.6f m displacement %.3f"),
                    Frame+1,Shots,Mask,Stopped,Waves,P.WaterHits,Clicks,Travel,Blocked,Drift,Motion));
        }
    }

    template<class Check>
    static void CableLoad(int32 Frame,int32 Beast,Check Test)
    {
        FSounding S;
        Setup(S,Frame,Beast,150.,0);
        // Recovering prey swim away even without a tow. Run a simultaneous
        // loose-line control to measure how much movement the winch opposed.
        FSounding Free;
        Setup(Free,Frame,Beast,150.,0);
        const auto& P=S.Physics;
        const auto& L=P.Line;
        const float Full=S.Boss;
        int32 Launches=0,Secured=0,Pulses=0,Anchored=0;
        bool Live=true;
        double Reel=0.,Peak=0.,Speed=0.,Slip=0.,Gap=0.,Delay=0.,Prior=-1.;
        for(int32 K=0;K<460;++K){
            FOrder O;O.Line=K<292;O.Anchor=Frame==1&&K>=74&&K<292;
            Step(S,O);
            FOrder Control;Control.Anchor=O.Anchor;
            Step(Free,Control);
            for(const auto& C:S.Cues){
                if(C.Kind==EBeat::Launch){
                    ++Launches;
                    Speed=L.HookV.Size();
                    if(C.Weapon!=0||FVector::Distance(C.At,P.Machine.Socket)>.001)Live=false;
                }
                if(C.Kind!=EBeat::Conduction)continue;
                if(!S.Linked||!L.Live||L.Link<0||C.Surface!=L.Link||C.Weapon!=0)Live=false;
                if(Prior>=0.)Delay=FMath::Max(Delay,FMath::Abs(S.Elapsed-Prior-.52));
                Prior=S.Elapsed;
                ++Pulses;
                Gap=FMath::Max(Gap,FVector::Distance(C.At,L.Hook));
            }
            if(!S.Linked||!L.Live||L.Link<0)continue;
            ++Secured;
            if(S.Fastened)++Anchored;
            Peak=FMath::Max(Peak,double(L.Load));
            Reel=FMath::Max(Reel,-double(L.Speed));
            Slip=FMath::Max(Slip,FVector::Distance(L.Node[0],P.Machine.Socket));
            Slip=FMath::Max(Slip,FVector::Distance(L.Node[FSteelLine::Links],P.Animal.Point(L.Link,L.Grip)));
        }
        const bool Closed=!S.Linked&&!L.Live&&L.Load==0.f&&P.PulsePhase==0.f;
        const double Nominal=Frame==0?417.:Frame==1?303.:478.;
        const bool Circuit=Frame==2?Pulses>=2&&Pulses==P.Conductions&&Delay<.009&&Gap<.001&&S.Boss<Full:
            !Pulses&&!P.Conductions&&S.Boss==Full;
        const bool Rate=Frame==0?Reel>41.&&S.Pilot.X>5.:
            Frame==1?Reel>34.&&Anchored>72&&Free.Foe.X-S.Foe.X>4.&&FMath::Abs(S.Pilot.X)<2.5:Reel>7.&&Reel<10.;
        Test(Closed&&Rate&&Circuit&&Live&&Launches==1&&Secured>=120&&
             FMath::Abs(Speed-Nominal)<.13&&Peak>.04&&Slip<.001,
             TEXT("Cable launch, reel, conductor registration and complete return"),
             FString::Printf(TEXT("M%02d K%02d launch %.3f reel %.2f load %.3f anchor %d/%d pulses %d delay %.5f drift %.7f pilot %.2f target %.2f free %.2f closed %d"),
                Frame+1,Beast+1,Speed,Reel,Peak,Anchored,Secured,Pulses,Delay,Slip,S.Pilot.X,S.Foe.X,Free.Foe.X,Closed?1:0));
    }

    template<class Check>
    static void CuttingPaths(int32 Frame,int32 Beast,Check Test)
    {
        FSounding S;
        Setup(S,Frame,Beast,58.,1);
        auto& P=S.Physics;
        double Drop=0.,Highest=-100.,Low=100.,First=-1.,Gap=0.,PinError=0.,Speed=0.;
        double Out=0.,Back=0.,Down=0.,Face=0.;
        int32 Strikes=0,Mask=0;
        bool Legal=true;
        const float Original=S.Boss;
        for(int32 K=0;K<340;++K){
            const auto Before=P.Machine.Elbow[0].GetRotation();
            const float HP=S.Boss;
            FOrder O;O.Line=K<117;
            Step(S,O);
            const auto& Machine=P.Machine;
            const int32 Pass=Machine.SlicePass;
            if(Pass){
                PinError=FMath::Max(PinError,PinDrift(S));
                const auto Edge=Machine.Elbow[0].GetRotation();
                Speed=FMath::Max(Speed,Before.AngularDistance(Edge)/Tick);
                Highest=FMath::Max(Highest,Machine.HammerFace.Z);
                Drop=FMath::Max(Drop,Highest-Machine.HammerFace.Z);
                if(Frame){
                    const FVector Support=FTideMelee::Lowest(Frame,Edge,FCarriage(S));
                    Low=FMath::Min(Low,Machine.Elbow[0].TransformPosition(Support).Z-FTideFrame::Floor);
                }else Low=FMath::Min(Low,Machine.CutTip.Z-FTideFrame::Floor);
            }
            for(const auto& Cue:S.Cues){
                if(Cue.Kind!=EBeat::Crash||Cue.Surface<0)continue;
                ++Strikes;
                if(Cue.Weapon!=1||!Pass||Pass>2||(Mask&(1<<Pass))||Cue.Normal.SizeSquared()<.96||
                    Cue.Direction.SizeSquared()<.96||S.Boss>=HP||Cue.Surface>=P.Animal.Num){Legal=false;continue;}
                Mask|=1<<Pass;
                if(Strikes==1){
                    First=S.Clock;Out=Cue.Direction|S.Broadside();
                    Down=-Cue.Direction.Z;Face=-Machine.HammerAxis.Z;
                }else{Gap=S.Clock-First;Back=Cue.Direction|S.Broadside();}
            }
        }
        const bool Motion=Frame==0?Out>.45:Frame==1?Down>.70&&Face>.70&&Drop>45.:
            Out>.47&&Back<-.47&&Gap>.23&&Gap<.63;
        const int32 Count=Frame==2?2:1;
        const float Amount=Frame==2?103.f:Frame==1?110.f:89.f;
        Test(Legal&&S.Slashes==1&&Strikes==Count&&Mask==(Frame==2?6:2)&&P.SwordHits==Count&&
            S.Hits==Count&&Motion&&PinError<.0001&&Speed<14.&&Low>=0.&&Original-S.Boss==Amount,
            Frame==0?TEXT("Boarding sword takes a single cross-body cut"):
                Frame==1?TEXT("Maul descends face first and transfers one impact"):
                         TEXT("Separated hooks cut twice in opposing directions"),
            FString::Printf(TEXT("M%02d K%02d hits %d/%d mask %d out %.3f return %.3f gap %.3f down %.3f face %.3f drop %.2f clearance %.3f rad/s %.2f damage %.0f"),
                Frame+1,Beast+1,Strikes,P.SwordHits,Mask,Out,Back,Gap,Down,Face,Drop,Low,Speed,Original-S.Boss));
    }

    template<class Check>
    static void Unreachable(int32 Frame,Check Test)
    {
        FSounding S;
        Setup(S,Frame,1,190.,1);
        int32 Windows=0,BladeCues=0;
        const float Original=S.Boss;
        for(int32 K=0;K<330;++K){
            FOrder O;O.Line=K<117;
            Step(S,O);
            const int32 Pass=S.Physics.Machine.SlicePass;
            if(Pass)Windows|=1<<Pass;
            for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Crash&&Cue.Weapon==1)++BladeCues;
        }
        Test(S.Slashes==1&&Windows==(Frame==2?6:2)&&!S.Hits&&!S.Physics.SwordHits&&!BladeCues&&
            Original==S.Boss&&S.Sweep==0.f&&S.Extension>.99f,TEXT("A complete swing cannot damage an unreachable lock"),
            FString::Printf(TEXT("M%02d mask %d hits %d sounds %d"),Frame+1,Windows,S.Hits,BladeCues));
    }

    template<class Check>
    static void HammerReach(Check Test)
    {
        FSounding S;
        S.FrameId=1;
        FBlow Sample;
        double Prior=0.,LargestRise=0.;
        bool Smooth=true;
        for(int32 I=0;I<=136;++I){
            Sample.Lever=11.+.25*I;
            const double Scale=FTideMelee::ImpactScale(S,Sample,1);
            Smooth=Smooth&&Scale>=Prior&&Scale>=.6695&&Scale<=1.24001;
            if(I>0)LargestRise=FMath::Max(LargestRise,Scale-Prior);
            Prior=Scale;
        }
        Test(Smooth&&LargestRise<.009&&Prior>1.2399,TEXT("Continuous haft torque up to the first hammer shoulder"),
             FString::Printf(TEXT("M02 rise per 25cm %.5f full %.4f"),LargestRise,Prior));

        // A close, head-on start seats against the forelimbs before the
        // swing begins. Exercise the haft against a *side* of the crest as
        // well as preserving all five frontal starts and their full blows.
        struct FApproach{int32 Metres,Turn;};
        for(FApproach Stance:{FApproach{46,0},FApproach{50,0},FApproach{54,0},FApproach{58,0},FApproach{62,0},
                FApproach{46,85},FApproach{50,80},FApproach{58,70},FApproach{62,55}}){
            const int32 Range=Stance.Metres;
            // Reset intentionally preserves the live sea clock. Pin the
            // wave phase so only initial separation varies between trials.
            S.Clock=0.f;
            Setup(S,1,0,double(Range),1);
            if(Stance.Turn){
                S.FoeYaw=FRotator::NormalizeAxis(180.+Stance.Turn);
                S.Physics.Initialize(S);
            }
            if(!S.Physics.Animal.Bind||S.Physics.Animal.Bind->Morphology()<1.01)return;
            const auto& P=S.Physics;
            const auto& M=P.Machine;
            int32 Early=0,Contacts=0;
            double Lever=0.,Down=0.,Face=0.,Height=-90.,Drop=0.,Depth=0.;
            const float HP=S.Boss;
            for(int32 I=0;I<340;++I){
                const auto Old=M;const auto Before=P.Animal;
                FOrder Order;Order.Line=I<117;
                Step(S,Order);
                if(S.Extension>.999f&&I<121){
                    FBlow TestHit;
                    FTideMelee::Trace(S,Old,Before,false,~uint64(0),TestHit);
                    Early+=TestHit.Hit()?1:0;
                }
                if(M.SlicePass){
                    Height=FMath::Max(Height,M.HammerFace.Z);
                    Drop=FMath::Max(Drop,Height-M.HammerFace.Z);
                }
                for(const auto& E:S.Cues)if(E.Kind==EBeat::Crash&&E.Surface>=0&&E.Weapon==1){
                    ++Contacts;
                    Lever=P.LastDamage.Lever;Down=-E.Direction.Z;Face=-M.HammerAxis.Z;
                    Depth=-((M.Elbow[0].InverseTransformPosition(E.At)-FTideMelee::HammerOffset())|FTideFrame::BladeAxis());
                }
            }
            const int32 Amount=FMath::RoundToInt(89.f*FTideMelee::ImpactScale(S,P.LastDamage,1));
            const bool Short=Stance.Turn!=0;
            const bool Physical=Short?(Lever>=12.&&Lever<36.72&&Amount>=59&&Amount<110):
                (Lever>=36.72&&Lever<=44.1&&Amount==110&&Down>.70&&Face>.70&&Depth>3.5);
            Test(!Early&&Contacts==1&&S.Hits==1&&Drop>45.&&HP-S.Boss==Amount&&Physical,
                Short?TEXT("A close haft contact keeps the combo without full hammer damage"):
                    TEXT("The hammer clears the crest before the striking face makes contact"),
                FString::Printf(TEXT("M02 K01 start %dm turn %d wind-up %d hits %d reach %.2fm face %.2fm down %.2f drop %.1f damage %d"),
                    Range,Stance.Turn,Early,Contacts,Lever,Depth,Down,Drop,Amount));
        }
    }

    template<class Check>
    static void HydraulicCut(int32 Id,Check Test)
    {
        // Identical timing and stance in each pair. The operator pitches
        // down in free aim; no target, injected pressure, or fake water hit.
        double OpenSpeed=0.,OpenDuration=0.;
        for(int32 Variant=0;Variant<3;++Variant){
            FSounding S;S.Region=Id;
            Setup(S,Id,Id,161.,1);
            S.Locked=false;S.Pitch=Variant?-41.f:0.f;
            double Duration=0.,Floor=200.,Submerged=0.,Load=0.,Work=0.,Speed=0.,Rate=0.,Moment=0.,Pressure=0.;
            int32 Splashes=0,WetTicks=0;
            bool Safe=true;
            for(int32 I=0;I<455;++I){
                FOrder O;O.Crouch=Variant==2;O.Line=I>=94&&I<211;
                const auto Old=S.Physics.Machine;
                Step(S,O);
                const auto& H=S.Physics.MechWater;
                const auto& M=S.Physics.Machine;
                for(const auto& E:S.Cues)if(E.Kind==EBeat::Splash&&E.Weapon==1)++Splashes;
                if(M.SlicePhase<=0.)continue;
                Duration+=S.Delta;
                const FVector End=Id==1?M.HammerFace:M.CutTip;
                const FVector Prior=Id==1?Old.HammerFace:Old.CutTip;
                Speed=FMath::Max(Speed,(End-Prior).Size()/S.Delta);
                Rate=FMath::Max(Rate,M.Elbow[0].GetRotation().AngularDistance(Old.Elbow[0].GetRotation())/S.Delta);
                const auto& Pin=M.Elbow[0];
                const auto Low=Id==0?End:Pin.TransformPosition(FTideMelee::Lowest(Id,Pin.GetRotation(),FCarriage(S)));
                Floor=FMath::Min(Floor,Low.Z-FTideFrame::Floor);
                Submerged=FMath::Max(Submerged,H.EdgeWet);
                Load=FMath::Max(Load,double(H.EdgeLoad));
                Work+=H.EdgeKW*S.Delta;
                Moment=FMath::Max(Moment,H.EdgeTorqueKNm.Size());
                Pressure=FMath::Max(Pressure,H.EdgeDragKN.Size());
                if(H.EdgeWet>.001)++WetTicks;
                Safe=Safe&&H.EdgeKW>=0.&&H.EdgeWet>=0.&&H.EdgeWet<=1.&&H.EdgeLoad>=0.f&&H.EdgeLoad<=1.f&&
                    !H.EdgeTorqueKNm.ContainsNaN()&&PinDrift(S)<.0001;
            }
            if(!Variant){OpenDuration=Duration;OpenSpeed=Speed;}
            const bool Braked=Variant?Duration>OpenDuration+.04&&Splashes==1&&WetTicks>10&&Work>100.&&Moment>1000.&&
                Pressure>50.&&Load>.19&&Submerged>.01:OpenSpeed>80.&&OpenSpeed<360.;
            Test(Braked&&Safe&&Floor>=0.&&Duration<1.85&&S.Slashes==1&&!S.Hits&&S.Sweep==0.f&&
                 Rate<12.&&Speed<370.&&S.Physics.MechWater.EdgeLoad<.015f,
                 TEXT("Edge pressure and wrist reaction follow actual immersion"),
                 FString::Printf(TEXT("M%02d stroke %d speed %.1f duration %.3fs wet %d events %d pressure %.1fkN torque %.1fkNm load %.3f work %.1fkJ bed %.3f"),
                    Id+1,Variant,Speed,Duration,WetTicks,Splashes,Pressure,Moment,Load,Work,Floor));
        }
    }

    template<class Check>
    static void WaterRecovery(int32 Id,Check Test)
    {
        double Base=0.;
        for(int32 Mode=0;Mode<3;++Mode){
            FSounding S;S.Region=Id;
            Setup(S,Id,0,252.,1);
            const auto& P=S.Physics;const auto& M=P.Motion;const auto& H=P.MechWater;
            int32 Stages[5]{},Stage=0,Braced=0;
            double Initial=0.,In=0.,Out=0.,Load=0.,Peak=0.,Wake=0.,Drift=0.;
            bool Balance=true;
            for(int32 I=0;I<575;++I){
                if(I==18||I==62||I==106)S.Receive(26.f);
                FOrder O;O.Dash=Mode==1&&I==165;O.Anchor=Mode==2&&I>=143&&I<=280;
                const auto Was=H.Displaced;
                Step(S,O);
                if(Stage==0&&M.Down>.05f)Stage=1;
                if(Stage==1&&M.Down>.96f)Stage=2;
                if(Stage==2&&M.Rise>.25f)Stage=3;
                if(Stage==3&&!M.Recovering()){Stage=4;Wake=Tick*I;}
                ++Stages[Stage];
                if(I==5)Initial=H.Displaced;
                double Total=0.;
                for(int32 J=0;J<H.Count;++J)Total+=H.Sample[J].Flux;
                const double Flux=H.Sample[6].Flux+H.Sample[7].Flux;
                Drift=FMath::Max(Drift,FMath::Abs(H.Displaced-Was-Total*S.Delta));
                Balance=Balance&&H.DissipatedKW>=0.&&PinDrift(S)<.0001;
                if(Stage==2){
                    // The wide M02 hand has submerged fingers while the
                    // upper palm can still project through the surface.
                    const bool Bearing=FMath::Abs(P.Machine.WristPlane[0])<.09&&FMath::Abs(P.Machine.WristPlane[1])<.09;
                    if(Bearing&&H.WetPart(6)>.28&&H.WetPart(7)>.28)++Braced;
                    Load=FMath::Max(Load,.5*(H.ArmLoad[0]+H.ArmLoad[1]));
                }
                if(Stage<=2)In=FMath::Max(In,Flux);
                else Out=FMath::Min(Out,Flux);
                Peak=FMath::Max(Peak,H.Displaced);
            }
            if(!Mode)Base=Wake;
            Test(Stage==4&&Stages[1]>35&&Stages[2]>20&&Stages[3]>15&&Stages[4]>100&&
                 Braced>20&&In>100.&&Out< -100.&&Load>.15&&H.ArmLoad[0]<.01&&H.ArmLoad[1]<.01&&
                 Balance&&Drift<.001&&Peak>Initial+180.&&Wake>0.&&(!Mode||Wake<Base-.14)&&S.Playing()&&M.Falls==1,
                 TEXT("Hand immersion, two bearing palms, assisted push-off and unloaded recovery"),
                 FString::Printf(TEXT("M%02d assist %d fall/brace/push/steady %d/%d/%d/%d support %d flux %.1f/%.1f load %.3f displacement %.1f to %.1f drift %.6f stand %.3fs"),
                    Id+1,Mode,Stages[1],Stages[2],Stages[3],Stages[4],Braced,In,Out,Load,Initial,Peak,Drift,Wake));
        }
    }

    template<class Check>
    static void Channel(Check Test)
    {
        bool Chart=true;
        double Steep=0.,Low=1.e8,High=0.;
        for(int Side:{-1,1}){
            for(int I=0;I<=184;I++){
                const double X=-460.+5.*I;
                auto At=[&](double Y){return OceanState::WaterDepth({X,Side*Y,0.});};
                Chart&=FMath::Abs(At(0.)-116.)<1.e-6&&FMath::Abs(At(211.)-10.3)<1.e-6;
                double Last=At(0.);
                for(int J=1;J<=435;++J){
                    const double H=At(.5*J);
                    Steep=FMath::Max(Steep,FMath::Abs(H-Last)*2.);
                    Low=FMath::Min(Low,H);High=FMath::Max(High,H);
                    Chart&=H>=10.29999&&H<=116.00001;
                    if(J<=340)Chart&=H<=Last+.00001;
                    Last=H;
                }
            }
            Chart&=FMath::Abs(OceanState::WaterDepth({-253.,Side*139.,12.})-10.3)<1.e-6;
            Chart&=FMath::Abs(OceanState::WaterDepth({-253.,Side*98.8,-84.})-63.15)<1.e-6;
            Chart&=FMath::Abs(OceanState::WaterDepth({133.,Side*170.36,1.})-63.15)<1.e-6;
        }
        Test(Chart&&Steep<2.034&&Steep>2.03,TEXT("Cross sections of the 920 m channel, both gate aprons and both quays"),
             FString::Printf(TEXT("depth %.2f..%.2fm steepest surveyed gradient %.6f"),Low,High,Steep));
        FSounding S;
        double OldStep=0.,Deep=0.,Foot=0.,Dry=0.,Flow=0.;
        int32 Samples=0;
        for(int32 Region=0;Region<3;++Region)for(int32 I=0;I<12;++I){
            S.Region=Region;S.Clock=I*.87f;
            for(double Y:{0.,170.36,211.,-170.36,-211.}){
                auto At=[&](double Z){return OceanState::Current(S,{40.,Y,Z});};
                const double Bed=-OceanState::WaterDepth({40.,Y,0.});
                Dry=FMath::Max(Dry,FMath::Max(At(Bed).Size(),At(Bed-.1).Size()));
                Foot=FMath::Max(Foot,At(Bed+.001).Size());
                Flow=FMath::Max(Flow,At(-2.).Size());
                if(Bed< -15.){
                    const FVector Upper=At(-10.599),Lower=At(-10.601);
                    OldStep=FMath::Max(OldStep,(Upper-Lower).Size());
                    Deep+=At(-15.).Size();
                    ++Samples;
                }
            }
        }
        Test(Samples==108&&Dry==0.&&Foot<.0001&&Deep>4.&&Flow>1.&&OldStep<.002,
             TEXT("The local sea bed arrests current without a discontinuity at the rig support plane"),
             FString::Printf(TEXT("samples %d mean at -15m %.5f step %.7f 1mm above %.8f at or below %.8f"),
                Samples,Deep/Samples,OldStep,Foot,Dry));
    }

    template<class Check>
    static void SwimRoom(int32 Id,Check Test)
    {
        int32 Open=0,Bank=0,End=0,Curve=0,Inertia=0;
        for(int Side:{-1,1}){
            FSounding S;
            Setup(S,Id,Id,197.,0);
            auto Plan=[&](FVector From,FVector To,FVector Velocity=FVector::ZeroVector){
                S.Foe=From;S.FoeV=Velocity;
                return OceanState::CanPlunge(S,To);
            };
            Open+=int32(Plan({-292.,0.,0.},{420.,0.,0.}));
            Open+=int32(Plan({266.,Side*37.,0.},{98.,Side*37.,0.},{-24.,0.,0.}));
            Bank+=int32(!Plan({144.,Side*127.,0.},{230.,0.,0.}));
            Bank+=int32(!Plan({-253.,Side*93.,0.},{-110.,0.,0.}));
            End+=int32(!Plan({18.,0.,0.},{80.,Side*115.,0.}));
            End+=int32(!Plan({18.,0.,0.},{-218.,Side*80.,0.}));
            // Both ends and the water directly below the centre are deep.
            // Only the width of the turning tail or outer foot fouls the apron.
            const double Lane=Side*(Id==0?6.5:Id==1?1.5:24.9);
            const FVector A(-292.,Lane,0.),B(-100.,Lane+Side*18.,0.);
            Curve+=int32(Plan(A,A)&&Plan(B,B)&&!Plan(A,B)&&!Plan(B,A));
            const double Edge=Side*(Id==0?69.:Id==1?64.:87.);
            const FVector C(101.,Edge,0.),D(262.,Edge,0.);
            Inertia+=int32(Plan(C,D)&&Plan(C,D,{0.,-Side*38.,0.})&&!Plan(C,D,{0.,Side*38.,0.}));
        }
        Test(Open==4&&Bank==4&&End==4&&Curve==2&&Inertia==2,
             TEXT("Dive admission checks the turning envelope, both ends, corner sweep and stopping distance"),
             FString::Printf(TEXT("K%02d open %d shelf %d exit %d tangent %d velocity %d"),Id+1,Open,Bank,End,Curve,Inertia));

        {
            // A documented interruption left the swimmer climbing from
            // 24.65 m below the platform when its stun timer ran out.
            // Reproduce its speed and height without enemies or props
            // adding a second load during the laboratory stroke.
            FSounding S;
            Setup(S,Id,Id,173.,0);
            auto& P=S.Physics;
            const bool ClearCourse=OceanState::CanPlunge(S,{80.,6.,0.});
            S.Bouts=1;
            P.Depth=-24.65f;P.VerticalSpeed=18.91f;
            P.Animal.Solve(S);
            S.Cues.Reset();
            S.Attack(ELeviathan::Plunge,1.28f);
            bool Surface=S.Move==ELeviathan::Trace,Continuous=true;
            for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Dive)Surface=false;
            double Rate=0.,Peak=0.;
            int32 Frames=0;
            while(P.Depth<0.f&&Frames<260){
                const float Old=P.VerticalSpeed;
                const float From=P.Depth;
                Step(S);
                ++Frames;
                Rate=FMath::Max(Rate,FMath::Abs(double(P.VerticalSpeed-Old))/Tick);
                Peak=FMath::Max(Peak,FMath::Abs(double(P.Depth-From))/Tick);
                Continuous&=P.Depth>From&&!P.InAir&&S.Move!=ELeviathan::Plunge;
                for(const auto& Cue:S.Cues)if(Cue.Kind==EBeat::Dive)Surface=false;
            }
            const bool Live=OceanState::CanPlunge(S,S.Foe);
            Test(ClearCourse&&Surface&&Continuous&&Live&&Frames>120&&Frames<260&&P.Depth>=0.f&&
                 !S.Underwater()&&Rate<42.1&&Peak<19.1,
                TEXT("An interrupted deep stroke reaches the surface before another plunge"),
                FString::Printf(TEXT("K%02d safe %d trace %d rising %d readmit %d frames %d depth %.3f speed %.3f acc %.3f"),
                    Id+1,ClearCourse,Surface,Continuous,Live,Frames,P.Depth,Peak,Rate));
        }

        for(int Site=0;Site<2;++Site){
            int32 Passed=0,AttackCount=0,Hunts=0,Dives=0;
            double Jump=0.,MaxDepth=0.,Travel=0.,Closed=0.;
            for(int Side:{-1,1}){
                FSounding S;
                Setup(S,Id,Id,87.,0);
                // The near crusher claw protrudes 4.66 m through the jamb at
                // the original 94 m shoulder position. Keep the 77 m chase.
                S.Foe=Site?FVector(-253.,Side*(Id==2?88.:94.),0.):FVector(214.,Side*147.,0.);
                S.Pilot=S.Foe+FVector(Site?77.:-77.,0.,0.);
                S.FoeYaw=Side*90.f;
                S.FoeV=FVector(Site?4.:-4.,-Side*7.,0.);
                S.Physics.Initialize(S);
                S.Pattern=3;
                S.Phase=2;S.Boss=.55f*S.BossMax;
                S.Cues.Reset();
                const FVector Old=S.FoeV,Origin=S.Foe;
                const float Heading=S.FoeYaw;
                S.Attack(ELeviathan::Plunge,1.37f);
                if(S.Move==ELeviathan::Trace&&S.MoveSpan>1.f&&S.FoeV.Equals(Old)&&S.Foe.Equals(Origin)&&
                   S.FoeYaw==Heading&&S.Mark.Equals(S.Pilot)&&!S.Cargo)++Passed;
                for(const auto& C:S.Cues)Dives+=int32(C.Kind==EBeat::Dive);
                int32 Turns=0;
                for(int I=0;I<480&&S.Playing();++I){
                    const auto Prior=S.Move;
                    const FVector Start=S.Foe;
                    Step(S);
                    Jump=FMath::Max(Jump,FVector::Dist2D(S.Foe,Start));
                    MaxDepth=FMath::Max(MaxDepth,-double(S.Physics.Depth));
                    Travel+=FVector::Dist2D(S.Foe,Start);
                    Turns+=int32(FMath::Abs(FRotator::NormalizeAxis(S.FoeYaw-Heading))>12.);
                    if(S.Move!=Prior&&S.Move==ELeviathan::Hunt)++Hunts;
                    if(S.Underwater()||S.Move==ELeviathan::Plunge)++Dives;
                    for(const auto& C:S.Cues)Dives+=int32(C.Kind==EBeat::Dive);
                    if(S.Move==ELeviathan::Rake||S.Move==ELeviathan::Bite||S.Move==ELeviathan::Ring){
                        Closed+=77.-S.Range();
                        if(Turns>30)++AttackCount;
                        break;
                    }
                }
            }
            Test(Passed==2&&Hunts==2&&AttackCount==2&&!Dives&&Jump<.35&&Travel>20.&&Closed>19.&&MaxDepth<1.,
                 TEXT("An unsafe plunge turns into one surface pursuit followed by a genuine strike"),
                 FString::Printf(TEXT("K%02d gate %d continuous %d pursuit %d attacks %d dives %d maxStep %.3f depth %.3f closed %.2f"),
                    Id+1,Site,Passed,Hunts,AttackCount,Dives,Jump,MaxDepth,Closed));
        }
    }

    template<class Check>
    static void WreckDepth(int32 Id,Check Test)
    {
        if(!Carapace::Skeleton(Id)||Carapace::Skeleton(Id)->Morphology()<1.01)return;
        for(int Site=0;Site<3;++Site){
            FSounding S;
            S.Region=(Id+Site)%3;
            Setup(S,Id,Id,163.,1);
            S.Foe=Site==1?FVector(211.,159.,0.):Site==2?FVector(-253.,-93.,0.):FVector(137.,0.,0.);
            S.FoeYaw=Site==1?45.f:Site==2?315.f:135.f;
            S.Clock=Site==1?.404f:Site==2?2.828f:1.212f;
            S.Physics.Initialize(S);
            S.DamageFoe(S.BossMax+1.f,0.f);
            const auto& A=S.Physics.Animal;
            double Last=A.Link[0].GetLocation().Z,Speed=0.,MaxSpeed=0.,Jump=0.,Gap=1.e8,Drift=0.;
            int32 Poses=0;
            for(int32 I=0;I<1020&&S.Page==EWatch::Victory;++I){
                Step(S);
                const double Height=A.Link[0].GetLocation().Z;
                const double V=(Height-Last)/Tick;
                MaxSpeed=FMath::Max(MaxSpeed,FMath::Abs(V));
                Jump=FMath::Max(Jump,FMath::Abs(V-Speed));
                Speed=V;Last=Height;
                Gap=FMath::Min(Gap,Carapace::KeelRoom(A,1.));
                for(int32 J=1;J<A.Num;++J){
                    const FVector Pin=A.Link[A.Bind->Parent[J]].TransformPosition(A.Bind->Local[J]);
                    Drift=FMath::Max(Drift,FVector::Dist(Pin,A.Link[J].GetLocation()));
                }
                ++Poses;
            }
            const double FinalGap=Carapace::KeelRoom(A,32.);
            const bool Resting=Site?(FinalGap<1.&&S.Physics.Depth> -54.f&&!S.Underwater()):
                                    (S.Physics.Depth< -65.f&&S.Underwater());
            Test(Poses==1020&&S.Opt.Survived==1&&S.Move==ELeviathan::Sunk&&Resting&&Gap>=-.0005&&
                 MaxSpeed<28.&&Jump<3.&&Drift<.0001,
                 TEXT("A defeated creature grounds on the local bed without opening a joint or snapping upright"),
                 FString::Printf(TEXT("K%02d site %d poses %d gap %.4f final %.3f depth %.2f covered %d speed %.3f jump %.3f drift %.6f"),
                    Id+1,Site,Poses,Gap,FinalGap,S.Physics.Depth,int32(S.Underwater()),MaxSpeed,Jump,Drift));
        }
    }

    // Force an avoidance turn with the bank or apron directly behind
    // either neighbouring pilot. Integrate the real acceleration limit,
    // including inertia carried into the steering decision.
    template<class Check>
    static void DiveRightOfWay(int32 Id,Check Test)
    {
        FSounding S;
        S.BeastId=Id;
        S.Pilot=FVector(389.,0.,0.);S.Boat=FVector(315.,105.,0.);
        auto& P=S.Physics;
        double Margin=1.e6,Slide=1.e6,Acceleration=0.;
        int32 Turns=0;
        for(int32 Site:{0,1})for(int32 Side:{-1,1})for(int32 Pilot:{0,1}){
            FVector Inward;
            S.Foe=FVector(Site?-253.:108.,0.,0.);
            const double Corridor=OceanState::SwimClearance(Id,S.Foe,Inward);
            S.Foe.Y=Side*(Corridor-FMath::Min(5.4,Corridor*.58));
            const FVector Origin=S.Foe;
            S.FoeV=FVector(0.,Side*3.,0.);
            P.Depth=-6.f;P.CrossingCount=2;
            P.CrossingPilots[Pilot]=Origin+FVector(0.,-Side*42.,0.);
            P.CrossingPilots[1-Pilot]=Origin+FVector(140.,0.,0.);
            for(int32 StepId=0;StepId<130;++StepId){
                const FVector Prior=S.FoeV;
                const FVector Demand=OceanState::DiveCourse(S,FVector::ZeroVector,false);
                S.FoeV+=(Demand-S.FoeV).GetClampedToMaxSize2D(51.*Tick);
                S.Foe+=S.FoeV*Tick;
                Acceleration=FMath::Max(Acceleration,(S.FoeV-Prior).Size()/Tick);
                Margin=FMath::Min(Margin,OceanState::SwimClearance(Id,S.Foe,Inward));
            }
            const double Along=FMath::Abs(Origin.X-S.Foe.X);
            Slide=FMath::Min(Slide,Along);
            if(Along>4.&&FVector::Dist2D(P.CrossingPilots[Pilot],S.Foe)>42.)++Turns;
        }
        Test(Margin>=0.&&Turns==8&&Acceleration<51.001,
            TEXT("A dive clears either flank pilot without spending the shoal stopping margin"),
            FString::Printf(TEXT("K%02d turns %d/8 bank %.3fm lateral %.3fm acceleration %.3f"),Id+1,Turns,Margin,Slide,Acceleration));
        P.CrossingCount=0;P.Depth=-50.f;
        int32 Exits=0;
        double Miss=1.e6;
        S.Foe=FVector(80.,0.,0.);S.FoeV=FVector::ZeroVector;
        S.Move=ELeviathan::Breach;S.MoveTime=.16f;S.MoveSpan=2.93f;
        for(double Heading:{0.,156.})for(int32 Side:{-1,1}){
            P.HullYaw=float(Heading);
            const FVector Axis=FRotator(0.,Heading,0.).Vector();
            const FVector Beam=FVector::UpVector^Axis;
            S.Boat=S.Foe+Axis*16.+Beam*(Side*49.);
            P.ShipV=Axis*1.58;
            const FVector Before=S.Boat,V=P.ShipV;
            const FVector Route=OceanState::DiveCourse(S,FVector::ZeroVector,true);
            const double Speed=-Side*(Route|Beam);
            Miss=FMath::Min(Miss,Speed);
            Exits+=int32(Speed>14.&&Before.Equals(S.Boat)&&V.Equals(P.ShipV));
        }
        Test(Exits==4,TEXT("A rising swimmer turns out from the moving keel without advancing the ferry"),
            FString::Printf(TEXT("K%02d exits %d/4 minimum escape speed %.2f"),Id+1,Exits,Miss));
    }

    template<class Check>
    static void FallingTrough(int32 Id,Check Test)
    {
        if(!Carapace::Skeleton(Id)||Carapace::Skeleton(Id)->Morphology()<1.01)return;
        FSounding S;S.Region=1;S.Opt.Level=0;S.Clock=2.48f*Id;
        Setup(S,2,Id,58.,2,ELeviathan::Plunge,1.3f);
        auto& P=S.Physics;
        auto& A=P.Animal;
        bool Sampled=false;
        for(int32 I=0;I<450;++I){
            Step(S);
            if(P.Depth< -22.f&&A.Crown.Z<.18){Sampled=true;break;}
        }
        // Keep the exact actor pose. Find a real vertex that leaves the
        // surface when a 30 Hz water update lowers the local level by 12 cm.
        double Level=0.;
        S.Water.Context=&Level;
        S.Water.Displaced=[](const void* Context,FVector){return FVector(0.,0.,*static_cast<const double*>(Context));};
        auto Visible=[&](double H){
            Level=H;A.RefreshExposure(S);
            return !S.Underwater();
        };
        double Low=-2.82,High=2.82;
        const bool Initial=Visible(Low)&&!Visible(High);
        for(int32 I=0;I<15;++I){
            const double Middle=(Low+High)*.5;
            if(Visible(Middle))Low=Middle;else High=Middle;
        }
        Visible(Low);
        const FVector Spot=A.SurfacePoint;
        const bool Submerged=!Visible(Low+.05);
        const bool Exposed=Visible(Low-.07);
        const double Clear=Spot.Z-OceanState::Height(S,Spot,true);
        const float HP=S.Boss;
        // The same partially exposed creature can still be covered at
        // another ray. Keep the water field, clock, pose and round identical.
        FSounding Shield=S;
        auto& Sub=Shield.Physics;
        double WetDistance=0.;
        // A thin gill membrane may present just millimetres of top view.
        // Search concentric rings; no radius is added to the projectile.
        for(double Offset=.004;Offset<=12.;Offset*=1.48){
            for(int32 Spoke=0;Spoke<36;++Spoke){
                const FVector Q=Spot+FVector(Offset,0.,0.).RotateAngleAxis(10.*Spoke,FVector::UpVector);
                const double Water=OceanState::Height(S,Q,true);
                const FVector Top(Q.X,Q.Y,Water+3.84);
                FBlow TestPatch;
                if(!Carapace::Sweep(A,A,Top,Top-FVector::UpVector*7.64,0.,TestPatch))continue;
                const double Cover=Water-TestPatch.At.Z;
                if(Cover<.085||Cover>3.70)continue;
                WetDistance=Cover;
                auto& Wet=Sub.Shot;
                Wet=FFlight{};Wet.Flying=true;Wet.Strength=.5f;
                Wet.Origin=Wet.At=Top;Wet.Velocity=FVector(0.,0.,-921.5);
                Sub.Fly(Shield,Tick,&Sub.Animal);
                break;
            }
            if(WetDistance>0.)break;
        }
        Test(Sampled&&Exposed&&!Shield.Underwater()&&Clear>.05&&WetDistance>.08&&
             Sub.RailHits==0&&Sub.WaterHits==1&&Shield.Boss==HP,
            TEXT("A visible crest cannot expose another submerged triangle to a rail round"),
            FString::Printf(TEXT("K%02d depth %.2f open %.4f cover %.4f wet %d hit %d loss %.2f"),
                Id+1,P.Depth,Clear,WetDistance,Sub.WaterHits,Sub.RailHits,HP-Shield.Boss));
        auto& R=P.Shot;
        R=FFlight{};R.Flying=true;R.Strength=.5f;
        R.Origin=R.At=Spot+FVector::UpVector*3.84;
        R.Velocity=FVector(0.,0.,-921.5);
        P.Fly(S,Tick,&A);
        Test(Sampled&&Initial&&Low> -2.74&&High<2.76&&Submerged&&Exposed&&Clear>.05&&P.RailHits==1&&P.WaterHits==0&&S.Boss<HP,
            TEXT("An uncovered crest can take a zero-radius round on the same surface tick"),
            FString::Printf(TEXT("K%02d fall .12m vertex %.4fm hidden %d exposed %d rail %d splash %d loss %.2f"),
                Id+1,Clear,int32(Submerged),int32(Exposed),P.RailHits,P.WaterHits,HP-S.Boss));
    }

    template<class Check>
    static void CrestTest(int32 Id,Check Test)
    {
        if(!Carapace::Skeleton(Id)||Carapace::Skeleton(Id)->Morphology()<1.01)return;
        for(int32 Case=0;Case<2;++Case){
            FSounding S;S.Region=(Id+Case)%3;S.Opt.Level=Case?2:1;
            S.Clock=Case?4.96f:0.f;
            Setup(S,Id,Id,Case?182.:58.,0,ELeviathan::Plunge,1.3f);
            if(Case)S.Water.Displaced=[](const void*,FVector At){return FVector(0.,0.,1.6*FMath::Sin(.09*At.X+.04*At.Y));};
            const auto& P=S.Physics;
            const auto& A=P.Animal;
            double Deep=0.,MostWet=0.,Gravity=0.,Velocity=0.,Change=0.,Masked=-100.,Lag=0.,Longest=0.;
            int32 Hidden=0,Exposed=0,Denied=0,Up=0,Down=0,Free=0;
            for(int32 I=0;I<1600&&S.Playing();++I){
                const bool Air=P.InAir;
                const double Old=P.VerticalSpeed,Start=A.Link[0].GetLocation().Z;
                Step(S);
                if(S.Delta<=0.f)break;
                const double V=(A.Link[0].GetLocation().Z-Start)/S.Delta;
                Change=FMath::Max(Change,FMath::Abs(V-Velocity));Velocity=V;
                Deep=FMath::Min(Deep,double(P.Depth));
                MostWet=FMath::Max(MostWet,P.BeastWater.Displaced/P.BeastWater.CapacityM3);
                if(Air&&P.InAir){
                    ++Free;
                    Gravity=FMath::Max(Gravity,FMath::Abs((P.VerticalSpeed-Old)/S.Delta+9.80665));
                }
                if(Air&&!P.InAir){++Down;break;}
                for(const auto& E:S.Cues)if(E.Kind==EBeat::Splash&&E.Surface==ContactSurface::Water&&
                    FMath::Abs(E.Size-1.74f)<.0001f)++Up;
                if(P.Depth>=-22.f)continue;
                const double Open=A.Crown.Z-OceanState::Height(S,A.Crown,true);
                if(S.Underwater()){
                    ++Hidden;
                    Masked=FMath::Max(Masked,Open);
                }
                const double Edge=A.SurfacePoint.Z-OceanState::Height(S,A.SurfacePoint,true);
                Lag=!S.Underwater()&&Edge<-.02?Lag+S.Delta:0.;
                Longest=FMath::Max(Longest,Lag);
                if(I%5==0&&Open>.24&&Open<9.){
                    FBlow Contact;
                    const FVector Ray=FVector::UpVector*2.;
                    Carapace::Sweep(A,A,A.Crown+Ray,A.Crown-Ray,.24,Contact);
                    ++Exposed;
                    if(!Contact.Hit()||S.Underwater())++Denied;
                }
            }
            Test(Hidden>60&&Exposed>=2&&!Denied&&Masked<=0.&&Longest<.05&&Deep< -52.&&
                 MostWet>.995&&Up==1&&Down==1&&Change<5.&&Free>70&&Gravity<.003,
                 TEXT("A deep approach conceals the last crest, exposes a hittable surface, then lands once"),
                 FString::Printf(TEXT("K%02d case %d depth %.2f wet %.4f hidden %d worst %.3f visible %d rejects %d jump %.2f one-way %d/%d arc %d g-error %.6f"),
                    Id+1,Case,Deep,MostWet,Hidden,Masked,Exposed,Denied,Change,Up,Down,Free,Gravity));
        }
    }

    template<class Check>
    static void CrabSupports(Check Test)
    {
        if(!Carapace::Skeleton(2)||Carapace::Skeleton(2)->Morphology()<1.01)return;
        using L=ELeviathan;
        const auto& D=FAbyssProfile::For(2);
        for(int32 Mode=0;Mode<6;++Mode){
            const auto Action=Mode==0?L::Recover:Mode==1?L::Bite:Mode<=3?L::Rake:Mode==4?L::Ring:L::Hunt;
            const float Span=Action==L::Bite?D.Windup:Action==L::Rake?D.Swipe:Action==L::Ring?D.Howl:3.f;
            FSounding S;
            if(Action==L::Ring){
                // A transition test must enter the anchored song with the
                // real approach velocity. A stationary brace is tested below.
                Setup(S,0,2,112.,0,L::Hunt,4.68f);S.Pattern=2;S.Phase=2;
                for(int32 K=0;K<550&&S.Move==L::Hunt;++K)Step(S);
            }else{Setup(S,0,2,Mode==5?155.:62.,0,Action,Span);S.Pattern=Mode==3?1:0;}
            const auto& A=S.Physics.Animal;
            double Lowest=0.,Highest=0.,Loose=0.,Drift=0.;
            int32 Samples=0,Carried=0,Unweighted=0;
            for(int32 I=0;I<660&&S.Move==Action;++I){
                Step(S);
                int32 Feet=0,Bearing=0;
                double Near[3]={100.,100.,100.};
                for(int32 J=1;J<A.Num;++J)if(A.Bind->Role[J]==EAbyssPart::Toe){
                    FVector V;
                    if(!Carapace::Below(A,J,100.,V))continue;
                    const double Z=V.Z-FTideFrame::Floor;
                    ++Feet;
                    Lowest=FMath::Min(Lowest,Z);Loose=FMath::Max(Loose,Z);
                    Bearing+=Z<.05?1:0;
                    for(int32 K=2;K>=0;--K){
                        if(Near[K]<=Z)break;
                        if(K<2)Near[K+1]=Near[K];
                        Near[K]=Z;
                    }
                    const auto At=A.Link[A.Bind->Parent[J]].TransformPosition(A.Bind->Local[J]);
                    Drift=FMath::Max(Drift,(At-A.Link[J].GetLocation()).Size());
                }
                Highest=FMath::Max(Highest,Near[2]);
                if(Feet==6&&Bearing>=3)++Carried;
                if(Bearing<6)++Unweighted;
                ++Samples;
            }
            Test(Samples>110&&Carried==Samples&&Lowest>-.015&&Highest<.05&&Loose>.1&&Unweighted>10&&Drift<.0001,
                 TEXT("Each carapace transfer keeps a real tripod on the bed"),
                 FString::Printf(TEXT("K03 action %d support %d/%d third %.4f low %.4f high %.2f swing %d drift %.7f"),
                    Mode,Carried,Samples,Highest,Lowest,Loose,Unweighted,Drift));
        }
        FSounding Brace;
        Setup(Brace,0,2,62.,0,L::Ring,D.Howl);
        const auto& Fixed=Brace.Physics.Animal;
        const FVector Start=Brace.Foe;
        int32 Held=0,Frames=0;
        double Loading=0.,PitchStart=Fixed.Link[0].GetRotation().RotateVector(FVector::ForwardVector).Z;
        double Gap=0.,Slide=0.;
        for(;Frames<440&&Brace.Move==L::Ring;++Frames){
            Step(Brace);
            int32 Down=0;
            for(int32 K=1;K<Fixed.Num;++K)if(Fixed.Bind->Role[K]==EAbyssPart::Toe){
                FVector Witness;
                if(Carapace::Below(Fixed,K,100.,Witness)){
                    const double Lift=FMath::Abs(Witness.Z-FTideFrame::Floor);
                    Gap=FMath::Max(Gap,Lift);
                    if(Lift<.015)++Down;
                }
            }
            if(Down==6)++Held;
            Loading=FMath::Max(Loading,FMath::Abs(Fixed.Link[0].GetRotation().RotateVector(FVector::ForwardVector).Z-PitchStart));
            Slide=FMath::Max(Slide,FVector::Dist2D(Start,Brace.Foe));
        }
        Test(Frames>220&&Held==Frames&&Gap<.015&&Slide<.001&&Loading>.03,
             TEXT("Stationary shell resonance pitches against six grounded feet"),
             FString::Printf(TEXT("six %d/%d gap %.4f drift %.5f pitch change %.4f"),Held,Frames,Gap,Slide,Loading));
    }

    template<class Check>
    static void ReleasingDrive(int32 Id,Check Test)
    {
        FSounding S;
        Setup(S,Id,0,134.,0);
        auto& P=S.Physics;
        {
            const FVector Socket=P.Machine.Socket;
            FSteelLine Trial;
            Trial.Reset(Socket);
            const bool Empty=!Trial.UsesFitting(Socket);
            Trial.Shoe.Set=true;
            const FVector Accepted=Socket+P.Machine.Bore*1.5;
            Trial.Shoe.Pose=FTransform(FQuat::Identity,Accepted);
            const bool Aligned=Trial.UsesFitting(Socket)&&FVector::Distance(Trial.HeadPose(Socket).GetLocation(),Accepted)<1.e-6;
            Trial.Live=false;
            Test(Empty&&Aligned&&!Trial.UsesFitting(Socket),
                TEXT("The rendered hook follows its contact pose through zero line length until docking"),
                FString::Printf(TEXT("frame %d empty %d retained %d"),Id+1,int(Empty),int(Aligned)));
        }
        // A returned head may be seated while the fairlead is already
        // brushing armour. The hook's travel and the guide's travel are
        // different. Measure the fairlead before and after the hand-off.
        P.Line.Reset(P.Machine.Socket);
        P.Line.Hook+=P.Machine.Bore*.13;
        S.Linked=false;
        const double Out=FCarriage(S).FairleadTravel();
        P.Grapnel(S,Tick,P.Animal);
        const double Dock=FCarriage(S).FairleadTravel();
        const bool Seated=!P.Line.Live&&FMath::Abs(Out-Dock)<1.e-5;
        P.Seated=true;P.LastSlide.Tool=0;
        P.LastSlide.Dart=Id==0?10.2f:Id==1?10.7f:8.4f;
        const double Stroke=P.LastSlide.Dart;
        P.DartLimit=-1.f;S.Linked=true;S.Brace=1.f;
        double Jump=0.;
        for(int32 I=0;I<30;++I){
            const double Old=P.LastSlide.Dart;
            P.AdvanceDart(S,Tick);
            P.LastSlide.Dart=float(FCarriage(S).SafetyTravel);
            Jump=FMath::Max(Jump,FMath::Abs(double(P.LastSlide.Dart)-Old));
        }
        Test(Seated&&Jump>.5&&Jump<.527&&P.LastSlide.Dart<.01f,
            TEXT("The guide holds at docking and the dart feeds out under a new line request"),
            FString::Printf(TEXT("frame %d fairlead %.5f to %.5f stroke %.2f largest step %.4f"),
                Id+1,Out,Dock,Stroke,Jump));
        P.RememberArms();
        const float Bearing=P.Motion.HipYaw;
        P.Motion.HipYaw+=82.f;P.Motion.HipRate=93.f;
        P.StallHips();
        S.Linked=false;S.Brace=0.f;
        S.Heading=89.f;
        P.Motion.SideCut=1.f;
        P.Machine.Solve(S,Tick);
        const double Offset=FVector::Dist2D(P.StartMachine.Spine.GetLocation(),P.Machine.Spine.GetLocation());
        const double Arc=P.StartMachine.Spine.GetRotation().AngularDistance(P.Machine.Spine.GetRotation());
        Test(P.Motion.HipYaw==Bearing&&P.Motion.HipRate<50.f&&Offset>.006&&Offset<.59&&Arc<.036,
            TEXT("A stalled base releases into bounded hip travel without accumulated yaw"),
            FString::Printf(TEXT("frame %d offset %.4f arc %.4f yaw %.2f"),Id+1,Offset,Arc,P.Motion.HipYaw));
    }

    template<class Check>
    static void OtherHammerTarget(Check Test)
    {
        if(!Carapace::Skeleton(2)||Carapace::Skeleton(2)->Morphology()<1.01)return;
        // Resolve all three bodies throughout the stroke. A near flanker
        // can stop the swing before it ever reaches the lock. A later
        // crossing can instead meet the handle on the follow-through.
        // The same frontal flank meets the haft 4 m closer to port.
        // Keep both blocks so a face strike cannot use lever damage.
        for(int32 Route=0;Route<3;++Route){
            const bool Crossing=Route==2,FrontFace=Route==0;
            FSounding A;
            Setup(A,1,Crossing?1:0,58.,1);
            A.Formation=1;
            if(Crossing)A.Boat=FVector(49.,92.,0.);
            A.Physics.Initialize(A);
            FTactical Fleet;Fleet.Begin(A);
            auto& E=Fleet.Contact(A,Crossing?0:2);
            auto& Third=Fleet.Contact(A,Crossing?2:1);
            Third.Attack(ELeviathan::Recover,12.f);
            E.Foe=Crossing?FVector(30.,-135.,0.):FVector(FrontFace?48.:44.,-65.,0.);
            E.FoeYaw=Crossing?86.f:float((A.Pilot-E.Foe).Rotation().Yaw);
            E.Boat=A.Boat;
            E.Attack(Crossing?ELeviathan::Rush:ELeviathan::Recover,Crossing?5.9f:12.f);
            E.Physics.Initialize(E);
            int32 First=-1,Second=-1,Hits=0;
            for(int32 I=0;I<260;++I){
                FOrder O;O.Line=I<117;
                A.Cues.Reset();Fleet.Update(A,Tick,O);
                if(First<0&&A.Boss<A.BossMax)First=I;
                if(Second<0&&E.Boss<E.BossMax)Second=I;
                for(const auto& C:A.Cues)if(C.Kind==EBeat::Crash&&C.Weapon==1&&C.Surface>=0)++Hits;
            }
            const double Lever=E.Physics.LastDamage.Lever;
            const double Other=E.BossMax-E.Boss;
            const double Full=A.BossMax-A.Boss;
            const int32 Expected=FMath::RoundToInt(89.f*FTideMelee::ImpactScale(A,E.Physics.LastDamage,1));
            const bool Primary=Crossing?First>=0&&Full==110.&&A.Physics.LastDamage.Lever>=36.72:
                First<0&&Full==0.;
            const bool Contact=FrontFace?Lever>=36.72&&Other==110.:
                Lever>12.&&Lever<36.72&&Other>=60.&&Other<110.;
            const bool Secondary=Second>First&&Contact&&Other==Expected;
            const int32 Count=Crossing?2:1;
            Test(Primary&&Secondary&&Third.Boss==Third.BossMax&&
                 Hits==Count&&A.Slashes==1&&A.Hits==Count&&A.Physics.SwordHits==Count&&Fleet.SideHits==1,
                 Crossing?TEXT("One swing strikes the lock with the face and a crossing unselected opponent with the haft"):
                 FrontFace?TEXT("The unselected front claw stops the hammer face before it reaches the lock"):
                           TEXT("The unselected front claw stops the haft before it reaches the lock"),
                 FString::Printf(TEXT("primary %.0f at %d secondary %.0f at %d reach %.2f cues %d hits %d side %d"),
                    Full,First,Other,Second,Lever,Hits,A.Hits,Fleet.SideHits));
        }
    }

    template<class Check>
    static void ChamberInterruption(Check Test)
    {
        FSounding S;
        Setup(S,1,0,168.,2);
        int32 Release=0,Click=0;
        bool Interrupted=false;
        for(int32 K=0;K<360;++K){
            if(Release==1&&!Interrupted){
                S.Receive(18.f);Interrupted=true;
            }
            FOrder O;O.Line=K<103;
            Step(S,O);
            for(const auto& Cue:S.Cues){
                if(Cue.Kind==EBeat::Discharge)++Release;
                if(Cue.Kind==EBeat::Click&&Cue.Weapon==2&&Cue.Tube==1)++Click;
            }
        }
        Test(Interrupted&&Release==1&&Click==1&&S.Salvos==1&&!S.Physics.InFlight()&&
            S.Physics.Round(1).Delay==0.f&&!S.Physics.Round(1).Flying,
            TEXT("A real stagger cancels the chambered depth round without re-launch on recovery"),
            FString::Printf(TEXT("fired %d interrupted %d delayed aborts %d salvos %d"),Release,Interrupted?1:0,Click,S.Salvos));
    }

    template<class Check>
    static void WaterContact(int32 Id,Check Test)
    {
        FSounding S;
        Setup(S,Id,Id,164.,1);
        auto& P=S.Physics;
        const auto& H=P.MechWater;
        const auto& B=P.BeastWater;
        const auto& M=P.Machine;
        const bool Bound=H.Count==12&&B.Count>=15&&B.Count<=FWaterLoad::Capacity;
        Test(Bound&&H.Sample[6].Part==6&&H.Sample[11].Part==11&&
            H.WetPart(0)<.01&&H.WetPart(10)>.72&&H.LiftKN>0.&&H.LiftKN<S.Frame().Mass*9.80665,
            TEXT("Flooded foot and dry upper chassis have distinct buoyancy"),
            FString::Printf(TEXT("M%02d sections %d/%d dry %.3f sole %.3f displacement %.1fm3 lift %.1fkN"),
                Id+1,H.Count,B.Count,H.WetPart(0),H.WetPart(10),H.Displaced,H.LiftKN));
        if(!Bound)return;

        // Translate one real foot across a stationary surface. The moved
        // material is also checked against a second imposed local current.
        FWaterLoad Tray=H;
        FMachine Shoe=M;
        auto& Foot=Shoe.Ankle[0];
        Foot.AddToTranslation(FVector::UpVector*(Tray.Sample[10].Surface-Tray.Sample[10].At.Z));
        Tray.Rig(S,Shoe,0.);
        const double Middle=Tray.WetPart(10);
        const double Start=Tray.Displaced;
        Foot.AddToTranslation(FVector::DownVector*.18);
        Tray.Rig(S,Shoe,Tick);
        const double In=Tray.Sample[10].Flux;
        const double Relative=Tray.Sample[10].Relative.Z;
        Foot.AddToTranslation(FVector::UpVector*.18);
        Tray.Rig(S,Shoe,Tick);
        const double Out=Tray.Sample[10].Flux;
        const double Error=FMath::Abs(Tray.Displaced-Start);
        Test(FMath::Abs(Middle-.5)<.00001&&Relative< -10.&&In>5.&&Out< -5.&&
            FMath::Abs(In+Out)<.012&&Error<.0001&&Tray.Sample[10].Relative.Z>10.,
            TEXT("An actual ankle crosses the surface twice with conserved displacement"),
            FString::Printf(TEXT("M%02d half %.6f flux %.2f/%.2f m3/s vertical %.2f return %.7f"),
                Id+1,Middle,In,Out,Relative,Error));

        const FSurfaceView Save=S.Water;
        S.Water=FSurfaceView{};
        Tray.Rig(S,Shoe,Tick);
        const FVector Still=Tray.Sample[10].Relative;
        S.Water.Velocity=[](const void*,FVector){return FVector(6.,0.,0.);};
        Tray.Rig(S,Shoe,Tick);
        const double Current=Still.X-Tray.Sample[10].Relative.X;
        const double Flux=Tray.Sample[10].Flux;
        S.Water=Save;
        Foot.AddToTranslation(FVector(64.,0.,0.));
        Tray.Rig(S,Shoe,Tick);
        Test(Current>.42&&Current<=6.0001&&FMath::Abs(Flux)<.003&&
            Tray.Sample[10].Relative.IsNearlyZero()&&Tray.Sample[10].Flux==0.f,
            TEXT("An ambient current changes relative speed without a false influx or a teleport wake"),
            FString::Printf(TEXT("M%02d current %.3fm/s flux %.5f discontinuity %.4f"),Id+1,Current,Flux,Tray.Sample[10].Flux));

        double MaxLoad=0.,PeakArm=0.,Tilt=0.,Balance=0.,MaxFoot=0.,Work=0.,PeakMotion=0.;
        bool Safe=true;int32 Count=0;
        for(int32 I=0;I<680;++I){
            const double Prior=H.Displaced;
            FOrder Order;
            if(I==5){Order.Dash=true;Order.Forward=1.f;}
            if(I==208||I==251||I==294)S.Receive(26.f);
            Step(S,Order);
            double Delta=0.;
            for(int32 J=0;J<H.Count;++J){
                const auto& U=H.Sample[J];
                Safe=Safe&&U.Wet>=0.f&&U.Wet<=1.f&&U.Displaced>=0.f;
                Delta+=U.Flux;
                if(J>=10)MaxFoot=FMath::Max(MaxFoot,U.Relative.Size());
            }
            for(int32 J=0;J<B.Count;++J){
                const auto& V=B.Sample[J];
                Safe=Safe&&V.Part>=0&&V.Part<P.Animal.Num&&P.Animal.Centre(V.Part).Equals(V.At,.001);
            }
            Balance=FMath::Max(Balance,FMath::Abs(H.Displaced-Prior-Delta*Tick));
            MaxLoad=FMath::Max(MaxLoad,double(FMath::Max(H.FootLoad[0],H.FootLoad[1])));
            PeakArm=FMath::Max(PeakArm,double(FMath::Max(H.ArmLoad[0],H.ArmLoad[1])));
            Tilt=FMath::Max(Tilt,H.Attitude.Size());
            Work+=H.DissipatedKW*Tick;
            PeakMotion=FMath::Max(PeakMotion,B.Displaced);
            Safe=Safe&&H.DissipatedKW>=0.&&B.DissipatedKW>=0.&&H.Displaced<=H.CapacityM3+.001;
            ++Count;
        }
        Test(Safe&&Count==680&&Balance<.005&&MaxFoot>10.&&MaxFoot<180.&&MaxLoad>.3&&
            PeakArm>.17&&PeakMotion>50.&&Tilt>.05&&Tilt<2.1&&Work>20.,
            TEXT("Water pressure opposes travel, loads the supporting arm and conserves volume through a fall"),
            FString::Printf(TEXT("M%02d k%d foot %.2fm/s load %.3f hand %.3f tilt %.3fdeg balance %.6fm3"),
                Id+1,Count,MaxFoot,MaxLoad,PeakArm,Tilt,Balance));
    }

    template<class Check>
    static void FluidSeparation(Check Test)
    {
        FWaterLoad H;
        H.DragKN=FVector(-300000.,-900.,0.);
        FVector Slow(.006,0.,3.);
        const double Lost=H.Resist(Slow,3500.,Tick,true);
        FVector Reverse(-10.,0.,0.);
        const double Gain=H.Resist(Reverse,3500.,Tick,true);
        Test(Slow.X>=0.&&Slow.X<.006&&Slow.Y==0.&&Slow.Z==3.&&Lost>0.&&Gain==0.&&Reverse.X==-10.,
            TEXT("Dissipative resistance cannot reverse the actor or add planar speed"),
            FString::Printf(TEXT("drop %.5f m/s co-flow %.5f m/s"),Lost,Gain));

        FSounding A,B;
        Setup(A,0,0,92.,0);Setup(B,1,1,121.,2);
        B.Attack(ELeviathan::Plunge,1.95f);
        for(int I=0;I<100;++I){Step(A);Step(B);}
        const double Pilot=A.Physics.MechWater.Displaced;
        const double Weight=B.Physics.BeastWater.Displaced;
        const auto Head=B.Physics.BeastWater.Sample[0];
        const double Dry=A.Physics.BeastWater.Displaced;
        A.SwapOpponent(B);
        const bool Swapped=A.Physics.BeastWater.Displaced==Weight&&B.Physics.BeastWater.Displaced==Dry&&
            A.Physics.MechWater.Displaced==Pilot&&A.Physics.BeastWater.Sample[0].At.Equals(Head.At);
        B.CopyOpponentFrom(A);
        const bool Copied=B.Physics.BeastWater.Sample[0].Relative.Equals(Head.Relative)&&B.Physics.BeastWater.Displaced==Weight;
        A.IntegrateFollower(Tick,FOrder{});
        const bool Isolated=A.Physics.BeastWater.Displaced==Weight;
        const double Other=B.Physics.MechWater.Displaced;
        B.IntegrateEnemy(Tick);
        Test(Swapped&&Copied&&Isolated&&B.Physics.MechWater.Displaced==Other&&B.Physics.BeastWater.Displaced!=Weight,
            TEXT("Basin memory follows the physical target when swapping, copying or stepping a wingman"),
            FString::Printf(TEXT("swap %d copy %d isolated %d displacement %.2f/%.2f"),
                int32(Swapped),int32(Copied),int32(Isolated),Dry,Weight));
    }

    template<class Check>
    static void Rearing(int32 Id,Check Test)
    {
        const auto* Bind=Carapace::Skeleton(Id);
        if(!Bind||Bind->Morphology()<=1.01)return;
        for(ELeviathan Mode:{ELeviathan::Bite,ELeviathan::Ring,ELeviathan::Rake}){
            const auto& B=FAbyssProfile::For(Id);
            const float Span=Mode==ELeviathan::Bite?B.Windup:Mode==ELeviathan::Rake?B.Swipe:B.Howl;
            FSounding S;Setup(S,0,Id,62.,0,Mode,Span);
            const auto& A=S.Physics.Animal;
            double Peak=0.,Depth=0.,Offset=0.,RootSpeed=0.;
            int32 Samples=0;
            while(S.Move==Mode&&Samples<480){
                double Foot=100.;
                for(int32 I=0;I<A.Num;++I){
                    const auto R=Bind->Role[I];
                    const bool Contact=Id==0?(R==EAbyssPart::Heel||R==EAbyssPart::Paw):Id==1?
                        (R==EAbyssPart::Body||R==EAbyssPart::Tail):R==EAbyssPart::Toe;
                    if(!Contact)continue;
                    FVector V;
                    if(Carapace::Below(A,I,FTideFrame::Floor+18.,V))Foot=FMath::Min(Foot,V.Z-FTideFrame::Floor);
                }
                Peak=FMath::Max(Peak,Foot);
                Depth=FMath::Min(Depth,Foot);
                Offset=FMath::Max(Offset,A.SpinalRise);
                const double Before=A.Link[0].GetLocation().Z;
                Step(S);
                RootSpeed=FMath::Max(RootSpeed,FMath::Abs(A.Link[0].GetLocation().Z-Before)/Tick);
                ++Samples;
            }
            Test(Samples>120&&Samples<480&&(Mode==ELeviathan::Rake||Offset>6.)&&
                Peak<(Mode==ELeviathan::Rake?.135:.08)&&Depth>-.04&&RootSpeed<10.,
                TEXT("Toes or belly carry a non-airborne display through the recovery edge"),
                FString::Printf(TEXT("K%02d %s tick %d lift %.3fm gap %.4f low %.4f vertical %.2fm/s"),
                    Id+1,Mode==ELeviathan::Bite?TEXT("bite"):Mode==ELeviathan::Ring?TEXT("ring"):TEXT("rake"),
                    Samples,Offset,Peak,Depth,RootSpeed));
        }
    }

    template<class Check>
    static void All(Check Test)
    {
        for(int32 I=0;I<3;I++){
            const bool Valid=Carapace::Prepare(I)&&Carapace::TriangleCount(I)>400000;
            Test(Valid,TEXT("Production attack surfaces loaded"),FString::Printf(TEXT("K%02d faces %d"),I+1,Carapace::TriangleCount(I)));
            if(!Valid)return;
        }
        for(int32 I=0;I<3;I++){
            ReleasingDrive(I,Test);
            if(!I){HammerReach(Test);OtherHammerTarget(Test);CrabSupports(Test);}
            if(!I)Channel(Test);
            SwimRoom(I,Test);DiveRightOfWay(I,Test);WreckDepth(I,Test);
            Strides(I,Test);RunAndStrike(I,Test);SlipAfterContact(I,Test);
            CrestTest(I,Test);FallingTrough(I,Test);TwinHull(I,Test);
            WaterContact(I,Test);WaterRecovery(I,Test);HydraulicCut(I,Test);
            Rearing(I,Test);
            Unreachable(I,Test);FireLanes(I,Test);DriveResponse(I,Test);Locomotion(I,Test);WristRail(I,Test);GroundSupport(I,Test);Falls(I,Test,0);Falls(I,Test,1);Gait(I,Test);GroundPlane(I,Test);Harbour(I,Test);BlockedBlade(I,Test);
            for(int32 J=0;J<3;J++){
                Weapons(I,J,Test);CuttingPaths(I,J,Test);CableLoad(I,J,Test);
                Tow(I,J,Test);
            }
        }
        FluidSeparation(Test);
        ChamberInterruption(Test);
        ImpactTransfer(Test);
        Defense(Test);
        Exchange(Test);
        BerthOrigins(Test);
        GripPhases(Test);
        IsolatedHoist(Test);
        IsolatedActors(Test);
    }
}

bool RunSeaTrials(const FString& Path)
{
    int32 Checks=0,Failed=0;
    FString Report=TEXT("Undertow / 120 Hz simulation\n");
    auto Test=[&](bool OK,const TCHAR* Label,const FString& Detail=FString()){
        Report+=FString::Printf(TEXT("%s   %s   %s\n"),OK?TEXT("PASS"):TEXT("FAIL"),Label,*Detail);
        Checks++;if(!OK)Failed++;
    };
    Test(Carapace::TriangleCount()>400000,TEXT("Articulated source surface"),FString::FromInt(Carapace::TriangleCount()));
    FSounding Blank;Blank.Reset(EWatch::Battle);
    auto Creature=Blank.Physics.Animal;
    auto Cut=[&](FVector A,FVector B,double Size){
        const double Scale=Creature.Bind->Morphology();
        const FVector X=Creature.Point(0,A*Scale),Y=Creature.Point(0,B*Scale);
        FBlow Hit;
        Carapace::Sweep(Creature,Creature,X,Y,Size,Hit);
        return Hit;
    };
    auto Head=Cut({139,0,13.99},{-70,0,13.99},0);
    auto Fin=Cut({22,-18.18,-44},{22,-18.18,76},.07);
    auto Void=Cut({11,72,21},{11,72,-12},.32);
    auto Gap=Cut({103,0,49},{-99,0,49},.32);
    auto Tip=Cut({22,18.18,-34},{22,18.18,70},.7);
    Test(Head.Hit()&&Head.Surface==Creature.Find("Head")&&Head.When>.43&&Head.When<.73,TEXT("Fast slug intersects the first visible head plate"),FString::Printf(TEXT("link %d t %.5f"),Head.Surface,Head.When));
    Test(Fin.Hit()&&Fin.Surface==Creature.Find("PawP"),TEXT("Port forepaw contact"),FString::FromInt(Fin.Surface));
    Test(Tip.Hit()&&Tip.Surface==Creature.Find("PawS"),TEXT("Starboard forepaw contact"),FString::FromInt(Tip.Surface));
    Test(!Void.Hit()&&!Gap.Hit(),TEXT("Air above and outside limbs remains clear"));
    FSwimmer Across=Creature;
    for(auto& Bone:Across.Link)Bone.AddToTranslation(FVector(41,0,0));
    FBlow Moving;
    const FVector Start=Creature.Point(0,{-48,0,6});
    Carapace::Sweep(Creature,Across,Start,Start,.54,Moving);
    Test(Moving.Hit(),TEXT("Moving animal reaches a stationary sensor"),FString::Printf(TEXT("link %d t %.5f"),Moving.Surface,Moving.When));
    // An exact input tape, independent of when any AI decided to press buttons.
    FVector Reference=FVector::ZeroVector;
    float RefHP=0,RefTime=0;
    int32 RefCount=0;
    for(int Fps:{120,24,30,60,119,240}){
        FSounding Run;Run.Reset(EWatch::Battle);
        for(int F=0;F<Fps*10;F++){
            FOrder O;
            int Second=F/Fps;
            O.Forward=Second<4?.68f:0.f;
            O.Right=Second==2||Second==7?.71f:0.f;
            O.Dash=F==Fps*2;
            O.Anchor=Second==5||Second==6;
            O.Charge=Second==4||Second==6;
            O.Line=Second==1||Second==4||Second==5||Second==8;
            O.Want=F==0?2:F==3*Fps?0:F==7*Fps?1:-1;
            Run.Cues.Reset();
            Run.Update(1.f/Fps,O);
        }
        if(Fps==120){Reference=Run.Pilot;RefHP=Run.Boss;RefTime=Run.Elapsed;RefCount=Run.Hits;}
        const double Error=(Run.Pilot-Reference).Size();
        Test(Error<.001&&FMath::Abs(RefTime-Run.Elapsed)<.0001&&Run.Boss==RefHP&&Run.Hits==RefCount,
            TEXT("10 s recorded inputs"),FString::Printf(TEXT("%3d FPS   pos error %.6f m   elapsed %.5f   impacts %d   boss %.1f"),Fps,Error,Run.Elapsed,Run.Hits,Run.Boss));
    }
    for(int Weapon:{0,1,2})for(int Scenario:{0,1,2}){
        FSounding Run;
        if(Weapon==2)Run.FrameId=2; // Retain the original single-shot hit and miss cases on the railgun.
        Run.Reset(EWatch::Battle);
        Run.Pilot=FVector::ZeroVector;
        Run.Foe=FVector(Scenario==0?(Weapon==2?168.:57.):Scenario==1?187.:57.,0,0);
        Run.Left=Run.Requested=Weapon;
        Run.Heading=Scenario==2?169.f:0;
        Run.Locked=Scenario!=2;
        Run.Attack(ELeviathan::Recover,6);
        Run.Physics.Initialize(Run);
        float First=0,Flight=0;
        for(int I=0;I<241;I++){
            FOrder O;O.Charge=Weapon==0&&I<107;
            O.Line=Weapon!=0&&I<101;
            Run.Cues.Reset();
            Run.Update(1.f/120,O);
            if(Run.Physics.Shot.Flying)Flight+=1.f/120.f;
            if(Run.Hits&&!First)First=Run.Elapsed;
        }
        const int Expected=Scenario==0||(Scenario==1&&Weapon==2)?1:0;
        const bool Once=Run.Hits==Expected;
        const int Count=Weapon==0?Run.Physics.HammerHits:Weapon==1?Run.Physics.SwordHits:Run.Physics.RailHits;
        Test(Once && Count==Expected && (Weapon!=2||Flight>.05f),Weapon==0?TEXT("Hammer"):Weapon==1?TEXT("Blade"):TEXT("Single rail"),
             FString::Printf(TEXT("case %d   applied %d/%d   first %.3f   projectile flight %.4f"),Scenario,Count,Expected,First,Flight));
    }
    float Movement[2]={0,0};
    for(int Hold:{0,1}){
        FSounding Run;Run.Reset(EWatch::Battle);
        Run.Left=Run.Requested=0;
        Run.Foe=Run.Pilot+FVector(144.,0.,0.);
        Run.Attack(ELeviathan::Recover,6);
        Run.Physics.Initialize(Run);
        const auto StartPos=Run.Pilot;
        float Peak=0;int32 LockCount=0;
        double RopeError=0;
        for(int I=0;I<372;I++){
            FOrder O;O.Line=I<234;O.Anchor=Hold==1;
            Run.Cues.Reset();Run.Update(1.f/120.f,O);
            auto& L=Run.Physics.Line;
            Peak=FMath::Max(Peak,L.Load);
            if(Run.Linked&&L.Link>=0){
                RopeError=FMath::Max(RopeError,(L.Node[0]-Run.Physics.Machine.Socket).Size());
                RopeError=FMath::Max(RopeError,(L.Node[FSteelLine::Links]-Run.Physics.Animal.Point(L.Link,L.Grip)).Size());
                ++LockCount;
            }
            if(I==234)Movement[Hold]=FVector::Dist2D(StartPos,Run.Pilot);
        }
        Test(LockCount>55&&Peak>.07f&&RopeError<.001&&!Run.Physics.Line.Live,TEXT("Launch, tension, release and recovery"),
            FString::Printf(TEXT("anchor %d   contact %d steps   peak %.4f   drift %.3f m   endpoint error %.6f"),Hold,LockCount,Peak,Movement[Hold],RopeError));
    }
    Test(Movement[0]>Movement[1]+.5,TEXT("Ground anchors resist reciprocal cable load"));
    FSounding Walk;Walk.Reset(EWatch::Battle);
    Walk.Foe=FVector(320,0,0);
    Walk.Attack(ELeviathan::Recover,10);
    Walk.Locked=false;
    float Roll=0,Bob=0;double Slip=0,Drop=0;int Planted=0;
    for(int I=0;I<480;I++){
        FOrder O;O.Forward=1.;
        auto Old=Walk.Physics;
        Walk.Cues.Reset();Walk.Update(1.f/120.f,O);
        auto& P=Walk.Physics;
        for(int J=0;J<2;J++)if(P.Feet[J].Down()&&Old.Feet[J].Down()){
            double Travel=(P.Machine.Ankle[J].GetLocation()-Old.Machine.Ankle[J].GetLocation()).Size2D();
            Slip=FMath::Max(Slip,Travel);
            Drop=FMath::Max(Drop,FMath::Abs(P.Machine.Ankle[J].GetLocation().Z-Walk.Frame().FootZ()));
            Planted++;
        }
        Roll=FMath::Max(Roll,FMath::Abs(P.Roll));
        Bob=FMath::Max(Bob,FMath::Abs(P.Heave));
    }
    Test(Walk.StepIndex>4&&Planted>=450&&Slip<.03&&Drop<.12,TEXT("Walking sole holds at contact"),FString::Printf(TEXT("steps %d   locked %d   peak slip %.5f m   height error %.4f m"),Walk.StepIndex,Planted,Slip,Drop));
    Test(Bob>.15&&Roll>.3&&Roll<24,TEXT("Ferry buoyancy responds to sea"),FString::Printf(TEXT("peak heave %.3f m   roll %.3f degrees"),Bob,Roll));
    {
        FHookWeight Hook;
        Hook.Swing(1./120,FVector::ZeroVector);
        Test(FMath::IsNearlyEqual(Hook.Tension/Hook.Mass,9.80665,.0001),TEXT("Resting crane falls carry the block weight"));
        Hook.Swing(1./120,FVector::ZeroVector,FVector(3,0,0));
        double Height=0,Energy=1.e10,Error=0;
        for(int32 I=1;I<120*36;++I){
            Hook.Swing(1./120,FVector::ZeroVector);
            Height=FMath::Max(Height,(Hook.Axis.Z+1.)*Hook.Span);
            const double E=Hook.V.SizeSquared()*.5+9.80665*Hook.Span*(Hook.Axis.Z+1.);
            Error=FMath::Max(Error,E-Energy);Energy=E;
        }
        Test(FMath::Abs(Hook.Axis.Size()-1)<1.e-6&&Height>.22&&Energy<.48&&Error<.0003,
            TEXT("Crane mass rises, damps and retains its fall length"),
            FString::Printf(TEXT("rise %.3f m, residual %.4f J/kg, largest numerical gain %.6f"),Height,Energy,Error));
        FHookWeight Wind;
        for(int I=0;I<120*42;++I)Wind.Swing(1./120,FVector(0,28,0));
        Test(Wind.Axis.Y>.043&&Wind.Axis.Y<.083&&FMath::Abs(Wind.Axis.X)<.0001,TEXT("Broadside wind moves only across the dock"),
            FString::Printf(TEXT("sway %.2f m"),Wind.Axis.Y*Wind.Span));
    }
    for(auto Move:{ELeviathan::Bite,ELeviathan::Rake,ELeviathan::Plunge,ELeviathan::Rush}){
        FSounding Run;Run.Reset(EWatch::Battle);
        Run.Pilot=FVector(0,0,0);Run.Foe=FVector(Move==ELeviathan::Plunge?182:63,21,0);
        Run.Attack(Move,1.67f);Run.Physics.Initialize(Run);
        double PeakSpeed=0,PeakAngular=0,JawError=0,GravityError=0,MinHeight=0;
        int32 Ballistic=0,Contacts=0;
        for(int I=0;I<120*10&&Run.Playing();I++){
            const auto& P=Run.Physics;
            const auto First=P.Animal;
            const bool Air=P.InAir;
            const double OldV=P.VerticalSpeed;
            Run.Cues.Reset(); Run.Update(1.f/120,FOrder{});
            const double H=Run.Delta;
            if(H<=1.e-7)continue;
            PeakSpeed=FMath::Max(PeakSpeed,(P.Animal.Link[0].GetLocation()-First.Link[0].GetLocation()).Size()/H);
            PeakAngular=FMath::Max(PeakAngular,P.Animal.Link[0].GetRotation().AngularDistance(First.Link[0].GetRotation())/H);
            const auto& Animal=P.Animal;
            if(Animal.Bind&&Animal.Bind->Mouth>0){
                const int32 Mouth=Animal.Bind->Mouth;
                const int32 Skull=Animal.Bind->Parent[Mouth];
                const FVector Jaw=Animal.Link[Skull].InverseTransformPosition(Animal.Link[Mouth].GetLocation());
                JawError=FMath::Max(JawError,(Jaw-Animal.Bind->Local[Mouth]).Size());
            }else JawError=1000.;
            MinHeight=FMath::Min(MinHeight,double(P.Depth));
            if(P.InAir&&Air){
                ++Ballistic;
                GravityError=FMath::Max(GravityError,FMath::Abs((P.VerticalSpeed-OldV)/H+9.80665));
            }
            if(Run.Health<100)Contacts++;
        }
        Test(PeakSpeed<106.&&PeakAngular<1.83&&JawError<.0001,TEXT("Continuous swim, angular limit, intact hinge"),
            FString::Printf(TEXT("move %d   %.2f m/s   %.3f rad/s   drift %.7f   hurt frames %d"),int(Move),PeakSpeed,PeakAngular,JawError,Contacts));
        if(Move==ELeviathan::Plunge){
            Test(Ballistic>70&&GravityError<.003&&MinHeight<-33.,TEXT("Dive, breach, ballistic apex and re-entry"),
                FString::Printf(TEXT("depth %.2f m   airborne %d   acceleration error %.6f"),MinHeight,Ballistic,GravityError));
        }
    }
    auto At=Walk.Pilot;
    Walk.Change(EWatch::Paused);
    Walk.Update(.08f,FOrder());
    Test(Walk.Pilot.Equals(At)&&Walk.Delta==0,TEXT("Pause holds simulation"));
    for(int32 I=0;I<5;++I){
        double PhaseOfHit=0.,Error=0.;
        const bool Good=Carapace::Transit::Passage::CheckStroke(I,PhaseOfHit,Error);
        Test(Good,I==0?TEXT("Narrow plate crosses between 32 time slices"):
             I==1?TEXT("Tip of a rotating link clears both endpoint boxes and strikes inside"):
             I==2?TEXT("A candidate root slide is included throughout the sweep"):
             I==3?TEXT("A rotating link with vertical clearance remains free"):
                  TEXT("Reversing the two rigid meshes preserves the crossing"),
             FString::Printf(TEXT("fraction %.9f timing deviation %.9f"),PhaseOfHit,Error));
    }
    ActionTrials::All(Test);
    Report+=FString::Printf(TEXT("\n%d checks, %d failures\n"),Checks,Failed);
    IFileManager::Get().MakeDirectory(*Path,true);
    FFileHelper::SaveStringToFile(Report,*(Path/TEXT("Contacts.txt")));
    UE_LOG(LogTemp,Display,TEXT("TIDE trials %d checks %d failures"),Checks,Failed);
    return !Failed;
}

// The focussed runs share the production controller and the same fixed
// simulation step as the complete sea trials. Never silently fall through
// to an unrelated screenshot for a named headless check.
bool RunPilotTrials(const FString& Path,bool Reading)
{
    int32 Checks=0,Failed=0;
    FString Report;
    auto Test=[&](bool OK,const TCHAR* Label,const FString& Detail=FString()){
        Report+=FString::Printf(TEXT("%s  %s  %s\n"),OK?TEXT("PASS"):TEXT("FAIL"),Label,*Detail);
        ++Checks;
        if(!OK){++Failed;UE_LOG(LogTemp,Error,TEXT("TIDE test %s %s"),Label,*Detail);}
    };
    for(int32 Id=0;Id<3;++Id){
        const bool Loaded=Carapace::Prepare(Id)&&Carapace::PrepareMachine(Id)&&Carapace::PrepareHarbour(Id);
        Test(Loaded,TEXT("Physical assets"),FString::FromInt(Id+1));
        if(!Loaded)return false;
        if(!Reading){
            ActionTrials::Strides(Id,Test);
            ActionTrials::RunAndStrike(Id,Test);
            ActionTrials::SlipAfterContact(Id,Test);
            ActionTrials::Falls(Id,Test,0);
            ActionTrials::Falls(Id,Test,1);
            continue;
        }
        using ERead=FWakeMemory::ERead;
        for(int32 Side:{-1,1}){
            FSounding S;
            S.Region=Id;
            ActionTrials::Setup(S,Id,Id,115.,1,ELeviathan::Hunt,4.68f);
            S.Pilot={0.,-17.,0.};S.Foe={115.,-17.,0.};S.FoeYaw=180.f;
            S.Boat={-139.,92.,0.};
            S.Pattern=4;
            S.Physics.Initialize(S);
            auto& Brain=S.WakeMemory;
            auto& Eyes=Brain.Eyes;
            const FVector Forward=-FVector::ForwardVector;
            const FVector Right=FVector::UpVector^Forward;
            const auto Pace=Forward*24.;
            auto Read=[&](){return Brain.Hunt(S,Pace,Forward,Right,64.,1./120.);};
            double Stamp=0.,Travel=0.;
            auto Feed=[&](int32 Count,double Speed,int32 Strike,bool Held=false,bool Hit=false){
                for(int32 Tick=0;Tick<Count;++Tick){
                    Eyes.See({S.Pilot+Right*Travel,Right,Stamp,Strike,Held,Hit});
                    Stamp+=1./120.;Travel+=Speed/120.;
                }
            };
            const auto Who=FString::Printf(TEXT("K%02d bank %d"),Id+1,Side);
            Feed(16,18.*Side,0);
            Test(!Eyes.Seen,TEXT("No instantaneous read"),Who);
            Feed(100,18.*Side,0);
            Test(Eyes.MinDelay>=1./6.-1.e-6&&Eyes.Classify()==ERead::Crossing&&Eyes.Chain==1,
                 TEXT("Perception delayed, one dash scored only once"),Who);
            Feed(84,0.,-1);
            Feed(112,17.*Side,1);
            Feed(84,0.,-1);
            S.Attacks=2;
            Test(Eyes.Classify(2)==ERead::Habit&&Eyes.Classify(3)==ERead::Plain&&Eyes.Evaded==Side,
                 TEXT("Predict just the strike following two same-side dodges"),Who);
            for(int32 Veto=0;Veto<8;++Veto){
                FSounding Block=S;
                if(Veto==0)Block.Linked=true;
                if(Veto==1)Block.TacticalSlice=true;
                if(Veto==2)Block.Formation=1;
                if(Veto==3)Block.Pattern=1;
                if(Veto==4)Block.Boat=Block.Foe+FVector(4.,80.,0.);
                if(Veto==5)Block.Physics.Motion.HeldPart=1;
                if(Veto==6)Block.Physics.InAir=true;
                if(Veto==7){Block.Phase=2;Block.Pattern=3;}
                const auto Choice=Block.WakeMemory.Hunt(Block,Pace,Forward,Right,64.,1./120.);
                Test(Choice.Equals(Pace)&&!Block.WakeMemory.Pending&&!Block.WakeMemory.OpenLane,
                     TEXT("Do not plan a cut-off in a committed or blocked lane"),
                     FString::Printf(TEXT("%s gate %d"),*Who,Veto));
            }
            for(int32 Sample=0;Sample<45;++Sample)Read();
            S.Move=ELeviathan::Rake;
            Brain.Start(S,ELeviathan::Hunt);
            const auto Mark=S.Mark;
            Test(Brain.Locked&&Brain.Mode==ERead::Habit&&Brain.Bank==Side&&Brain.Offset*Side>10.,
                 TEXT("Commit once to the predicted exit"),Who);
            Feed(130,-20.*Side,2);
            Feed(84,0.,-1);
            Test(Eyes.Evaded==-Side&&Eyes.Chain==1&&S.Mark.Equals(Mark),
                 TEXT("Reversing breaks repetition and leaves the windup dodgeable"),Who);
            Feed(145,-20.*Side,3,false,true);
            Feed(84,0.,-1);
            Test(Eyes.Chain==1&&Eyes.ScoredTurn==2,TEXT("Do not learn involuntary knockback"),Who);
            Feed(26,0.,-1,true);
            Test(Eyes.Classify()==ERead::Plain,TEXT("Ignore a brief guard"),Who);
            Feed(90,0.,-1,true);
            Test(Eyes.Classify()==ERead::Brace,TEXT("Recognise a sustained guard"),Who);
            Feed(2200,0.,-1);
            Test(Eyes.Chain==0&&Eyes.Classify()==ERead::Plain,TEXT("Forget after disengagement"),Who);
            S.Reset(EWatch::Battle);
            Test(!Brain.Locked&&!Brain.Pending&&!Eyes.InputCount,TEXT("New round clears the opponent memory"),Who);
        }
    }
    IFileManager::Get().MakeDirectory(*Path,true);
    FFileHelper::SaveStringToFile(Report,*(Path/(Reading?TEXT("Instinct.txt"):TEXT("Sprint.txt"))));
    UE_LOG(LogTemp,Display,TEXT("TIDE %s %d checks %d failures"),Reading?TEXT("instinct"):TEXT("sprint"),Checks,Failed);
    return !Failed;
}
