#pragma once
// Standalone-only instrumentation. Run the same 30 Hz input and four 120 Hz
// substeps as the engine's TankTests; never scale a measured velocity for FX.
namespace StrokeProof {
static FVector End(const FSounding& S,const FMachine& M){
    return S.FrameId==1?M.HammerFace:M.CutTip;
}
struct Sample {
    double time=0.,phase=0.,speed=0.,normal=0.,centre=0.,rotation=0.,shoulder=0.,forearm=0.,travel=0.;
    double elbowRate=0.,chestRate=0.,shoulderRate=0.,armLinear=0.,accel=0.;
};
struct Capture {
    double seconds=0.,start=-1.,hit=-1.,settle=-1.,frameSpeed=0.,frameAt=0.,peakLeg=0.,peakHead=0.;
    double bodyRate=0.,bodyAccel=0.,peakFist=0.,peakElbow=0.,peakArm=0.;
    Sample max[4];
    FVector velocity{};
    int strokes=0;
    bool verbose=false;
    static void Substep(void* Data,FSounding& S,float Dt,const FOrder& O){
        auto& A=*static_cast<Capture*>(Data);
        const auto Old=S.Physics.Machine;
        const auto Was=S.Boss;
        S.Integrate(Dt,O);
        double Step=S.Delta;
        if(Step<=0.)return;
        auto& M=S.Physics.Machine;
        A.seconds+=Step;
        if(S.Boss<Was){if(A.hit<0.)A.hit=A.seconds;++A.strokes;}
        if(M.SlicePhase>0.&&A.start<0.)A.start=A.seconds;
        if(!M.SlicePhase&&A.start>=0.&&A.settle<0.)A.settle=A.seconds;
        auto Speed=[Step](FVector P,FVector Q){return (P-Q).Size()/Step;};
        auto Rate=[Step](const FTransform& P,const FTransform& Q){return P.GetRotation().AngularDistance(Q.GetRotation())/Step;};
        const FVector Prev=End(S,Old),Now=End(S,M);
        const FVector Vel=(Now-Prev)/Step;
        const double Acc=(Vel-A.velocity).Size()/Step;
        A.velocity=Vel;
        if(S.Extension<=.02&&A.start<0.)return;
        A.peakFist=std::max(A.peakFist,Speed(M.Knuckles,Old.Knuckles));
        A.peakElbow=std::max(A.peakElbow,Speed(M.Elbow[0].GetLocation(),Old.Elbow[0].GetLocation()));
        A.peakHead=std::max(A.peakHead,Speed(M.Head.GetLocation(),Old.Head.GetLocation()));
        A.peakArm=std::max(A.peakArm,Rate(M.Elbow[0],Old.Elbow[0]));
        A.bodyRate=std::max(A.bodyRate,Rate(M.Chest,Old.Chest));
        A.bodyAccel=std::max(A.bodyAccel,Acc);
        for(int I=0;I<2;++I)A.peakLeg=std::max(A.peakLeg,Speed(M.Ankle[I].GetLocation(),Old.Ankle[I].GetLocation()));
        Sample V;
        V.speed=Vel.Size();V.time=A.seconds;V.phase=M.SlicePhase;V.accel=Acc;
        V.elbowRate=Rate(M.Elbow[0],Old.Elbow[0]);V.chestRate=Rate(M.Chest,Old.Chest);
        V.shoulderRate=Rate(M.Shoulder[0],Old.Shoulder[0]);V.armLinear=Speed(M.Elbow[0].GetLocation(),Old.Elbow[0].GetLocation());
        // Express the same material point through successive links of the
        // new frame. The five signed projections must sum to tip speed.
        const FVector Shift=Prev+(M.Chest.GetLocation()-Old.Chest.GetLocation());
        const FVector Rib=M.Chest.TransformPosition(Old.Chest.InverseTransformPosition(Prev));
        const FVector Upper=M.Shoulder[0].TransformPosition(Old.Shoulder[0].InverseTransformPosition(Prev));
        const FVector Lower=M.Elbow[0].TransformPosition(Old.Elbow[0].InverseTransformPosition(Prev));
        const auto Axis=Vel.GetSafeNormal();
        auto Part=[&](const FVector& P,const FVector& Q){return ((P-Q)|Axis)/Step;};
        V.centre=Part(Shift,Prev);V.rotation=Part(Rib,Shift);V.shoulder=Part(Upper,Rib);
        V.forearm=Part(Lower,Upper);V.travel=Part(Now,Lower);
        const int Phase=A.start<0.?0:M.SlicePhase>0.&&M.SlicePhase<.74?M.SlicePass==2?2:1:3;
        if(V.speed>A.max[Phase].speed)A.max[Phase]=V;
        if(A.verbose&&V.phase>0.)std::printf("curve %d %.5f %.5f %.3f %.2f %.2f %.2f %.2f %.2f %.2f %.2f %.2f %.1f %.2f %.2f %.2f\n",
            S.FrameId+1,V.time,V.phase,V.speed,V.centre,V.rotation,V.shoulder,V.forearm,V.travel,
            V.chestRate,V.shoulderRate,V.elbowRate,V.accel,Now.X,Now.Y,Now.Z);
    }
};
int SecondaryContact(){
    for(int R=48;R<=79;R+=5)for(int B=0;B<3;++B){
        if(B==0)continue;
        for(int Y=-65;Y<=65;Y+=13){
            if(std::hypot(double(Y),R-58.)<46.)continue;
            FSounding A,Victim;
            TrialLab::Set(A,1,0,58.,1);
            TrialLab::Set(Victim,1,B,R,1);
            Victim.Foe.Y=Y;Victim.FoeYaw=(Victim.Pilot-Victim.Foe).Rotation().Yaw;
            Victim.Physics.Initialize(Victim);
            for(int K=0;K<260;++K){
                const auto Hand=A.Physics.Machine;
                const auto Prev=Victim.Physics.Animal;
                FOrder O;O.Line=K<117;
                TrialLab::Beat(A,O);Victim.IntegrateEnemy(TrialLab::Tick);
                if(!A.Physics.Machine.SlicePass||A.Physics.BladeBlocked)continue;
                FSounding Replica=A;
                Replica.CopyOpponentFrom(Victim);Replica.TacticalSlice=true;Replica.Cues.Reset();
                Replica.Physics.PulseHit=true;Replica.Cut=false;Replica.Slammed=true;
                Replica.Physics.Splashed=Replica.Physics.HammerWet=true;
                Replica.Physics.Strike(Replica,A.Delta,Hand,Prev);
                if(Replica.Boss>=Victim.Boss)continue;
                std::printf("B%d x%d y%d tick%d mainFirst%.0f lever%.2f damage%.0f\n",
                    B+1,R,Y,K,A.BossMax-A.Boss,Replica.Physics.LastDamage.Lever,Victim.Boss-Replica.Boss);
                break;
            }
        }
    }
    return 0;
}
int WaterStance(){
    for(int Frame=0;Frame<3;Frame++)for(int Mode=0;Mode<6;Mode++){
        FSounding A;A.Region=Frame;
        TrialLab::Set(A,Frame,Frame,161.,1);
        A.Locked=false;A.Pitch=Mode%3==0?0.f:Mode%3==1?-26.f:-41.f;
        double Lowest=1000.,LowestZ=1000.,Peak=0.,HitSpeed=0.,WetLoad=0.,Wet=0.,Work=0.,First=-1.;
        int Events=0,Glide=0;double Clock=0.;
        for(int K=0;K<420;++K){
            FOrder Input;Input.Crouch=Mode>=3;Input.Line=K>=94&&K<211;
            const auto Before=A.Physics.Machine;
            TrialLab::Beat(A,Input);
            const auto& M=A.Physics.Machine;
            if(M.SlicePhase<=0.)continue;
            Clock+=A.Delta;
            const FVector Point=End(A,M);
            const double Speed=(Point-End(A,Before)).Size()/A.Delta;
            const double Depth=Point.Z-OceanState::Height(A,Point,false);
            if(Frame){
                const FVector Bottom=FTideMelee::Lowest(Frame,M.Elbow[0].GetRotation(),FCarriage(A));
                LowestZ=std::min(LowestZ,M.Elbow[0].TransformPosition(Bottom).Z-FTideFrame::Floor);
            }else LowestZ=std::min(LowestZ,Point.Z-FTideFrame::Floor);
            Lowest=std::min(Lowest,Depth);
            if(Depth<0.){HitSpeed=std::max(HitSpeed,Speed);Glide++;if(First<0.)First=Clock;}
            Peak=std::max(Peak,Speed);
            for(const auto& E:A.Cues)if(E.Kind==EBeat::Splash&&E.Weapon==1)Events++;
            const auto& H=A.Physics.MechWater;
            WetLoad=std::max(WetLoad,double(H.EdgeLoad));Wet=std::max(Wet,H.EdgeWet);Work+=A.Delta*H.EdgeKW;
        }
        std::printf("M%d %s pitch%.0f wind%.3f peak%.1f wet%.1f first%.3f glide%d sea%.2f bed%.2f count%d load%.3f depth%.3f work%.1f\n",
            Frame+1,Mode>=3?"low":"stand",A.Pitch,Clock,Peak,HitSpeed,First,Glide,Lowest,LowestZ,Events,WetLoad,Wet,Work);
    }
    return 0;
}
int Inspect(bool Full){
    for(int Mode=0;Mode<6;Mode++)for(int Frame=0;Frame<3;Frame++){
        if(Full&&Mode)continue;
        int Beast=Mode==0?Frame:Mode>=3?Mode-3:0;
        FSounding S;
        S.FrameId=Frame;S.BeastId=Beast;S.Region=Frame;S.Reset(EWatch::Battle);
        S.Clock=4.81f;S.Pilot={0.,0.,0.};S.Foe={Mode==1?155.:Mode==2?93.:58.,0.,0.};
        S.Boat={111.,99.,0.};S.Left=S.Requested=1;S.Attack(ELeviathan::Recover,14.f);
        S.CameraMode=4;S.Physics.Initialize(S);
        Capture A;A.verbose=Full;
        for(int J=0;J<120;++J){
            FOrder Input;Input.Line=J>=12&&J<42;
            if(Mode==2){Input.Dash=J==14;Input.Forward=J>=10&&J<43?1.:0.;}
            auto Prev=End(S,S.Physics.Machine);
            S.Cues.Reset();
            S.Update(1.f/30.f,Input,&A,Capture::Substep);
            auto& M=S.Physics.Machine;
            if(M.SlicePhase>.025&&M.SlicePhase<.976&&S.Delta>0.){
                double Speed=(End(S,M)-Prev).Size()/S.Delta;
                if(A.frameSpeed<Speed){A.frameSpeed=Speed;A.frameAt=A.seconds;}
            }
        }
        auto V=A.max[1];
        std::printf("M%dK%d m%d display %.2f@%.4f peak %.2f@%.4f phase %.3f parts %.1f %.1f %.1f %.1f %.1f omega %.2f %.2f %.2f draw %.2f return %.2f rest %.2f elbow %.1f head %.1f foot %.1f fist %.1f accel %.0f hit %d %.4f\n",
            Frame+1,Beast+1,Mode,A.frameSpeed,A.frameAt,V.speed,V.time,V.phase,V.centre,V.rotation,V.shoulder,
            V.forearm,V.travel,V.chestRate,V.shoulderRate,V.elbowRate,A.max[0].speed,A.max[2].speed,A.max[3].speed,A.peakElbow,
            A.peakHead,A.peakLeg,A.peakFist,A.bodyAccel,A.strokes,A.hit-A.start);
    }
    return 0;
}
}
