// Actual 120 Hz solve. No position overrides, velocity or animation commands after setup.
namespace RunAudit
{
    using namespace TrialLab;
    void Lane(FSounding& S,int Frame){
        Set(S,Frame,0,228.,1,ELeviathan::Recover,50.f);
        S.Pilot={-100.,-44.,0.};S.Heading=0;S.Locked=false;
        S.Foe={250.,-116.,0.};S.FoeYaw=180.f;
        S.Physics=FDynamics{};S.Physics.Initialize(S);
    }
    void Profile(int Frame,int Mode,bool Detail){
        FSounding S;Lane(S,Frame);
        auto& P=S.Physics;
        double V=0.,Burst=0.,Stopped=0.,Foot=0.,Slip=0.,Sole=0.,Vertical=0.,Pin=0.,Speed=0.,Lift=0.;
        int N=0,Clock=0,Pair=0,Repeated=0,Last=-1,Air=0,Limit=0;
        FVector Released;
        for(int I=0;I<796;I++){
            FOrder O;
            O.Forward=I<648?1.f:0.f;
            O.Sprint=I<648;
            O.Dash=!I&&Mode!=3;
            if(Mode==1&&I>=258&&I<366)O.LookX=95.f/(108*(.05f+.044f*S.Opt.Sensitivity));
            if(Mode==1&&I>=378&&I<648)O.Forward=-1.f;
            if(Mode==2&&I>=252&&I<648){O.Forward=0;O.Right=I<468?1.f:-1.f;}
            const auto Before=P.Machine;
            FStrider Previous[]={P.Feet[0],P.Feet[1]};
            if(I==648)Released=S.Pilot;
            Beat(S,O);
            const auto& M=P.Machine;
            const double Z=std::abs(Before.Spine.GetLocation().Z-M.Spine.GetLocation().Z)/Tick;
            Vertical=std::max(Vertical,Z);
            const double U=S.PilotV.Size2D();
            if(I>=160&&I<=244){V+=U;N++;}
            Burst=std::max(Burst,U);
            if(I>=648&&U>1.)Clock=I-647;
            if(I>=648)Stopped=std::max(Stopped,FVector::Dist2D(Released,S.Pilot));
            Air+=!P.Feet[0].Down()&&!P.Feet[1].Down();
            bool Touch=false;
            double Here=0.,Gap=0.,Spin=0.;
            for(int R=0;R<2;R++){
                const auto& A=P.Feet[R];const auto& B=Previous[R];
                const auto L=M.Ankle[R].GetLocation(),K=Before.Ankle[R].GetLocation();
                const double Shift=(K-L).Size();
                Speed=std::max(Speed,Shift/Tick);
                if(A.Down()&&B.Down())Here=std::max(Here,Shift);
                Slip=std::max(Slip,Here);
                Gap=std::max(Gap,(A.At-L).Size());Pin=std::max(Pin,Gap);
                if(I>=165&&I<245)Lift=std::max(Lift,L.Z-S.Frame().FootZ());
                if(!B.Down()&&A.Down()&&I<648){Pair++;Repeated+=Last==R;Last=R;Touch=true;}
                Spin=std::max({Spin,M.Femur[R].GetRotation().AngularDistance(Before.Femur[R].GetRotation())/Tick,
                                      M.Tibia[R].GetRotation().AngularDistance(Before.Tibia[R].GetRotation())/Tick});
            }
            if(Spin>Foot){Limit=I;Foot=Spin;}
            Sole=std::max(Sole,FVector::Dist2D(P.Feet[0].At,P.Feet[1].At));
            if(Detail&&(I%15==0||Here>.001||Z>42.||Gap>.04||Spin>6.0||Touch)){
                std::printf("M%d R%d t%03d v%5.2f xy %6.1f %6.1f step%d%d x%.2f/%.2f y%.2f/%.2f speed%.2f Z%.2f pin%.3f slide%.3f\n",Frame+1,Mode,I,U,S.Pilot.X,S.Pilot.Y,
                    P.Feet[0].Down(),P.Feet[1].Down(),P.Feet[0].At.X-S.Pilot.X,P.Feet[1].At.X-S.Pilot.X,
                    P.Feet[0].At.Y-S.Pilot.Y,P.Feet[1].At.Y-S.Pilot.Y,Spin,Z,Gap,Here);
            }
        }
        std::printf("M%d R%d sustained %.2f burst %.2f release %.2fm %.3fs steps %d repeat %d air %d slide %.5f pin %.4f lift %.1f spread %.1f ankle %.1f hip %.2f omega %.2f@%d energy %.2f\n",
            Frame+1,Mode,V/N,Burst,Stopped,Clock*Tick,Pair,Repeated,Air,Slip,Pin,Lift,Sole,Speed,Vertical,Foot,Limit,S.Drive);
    }
    int Battle(bool Sweep){
        for(int Frame=0;Frame<3;Frame++)for(int Weapon=0;Weapon<4;Weapon++)
        for(int Adjust=Sweep?-18:0;Adjust<=(Sweep?18:0);Adjust+=6){
            int Confirmed=0;
            for(int Beast=0;Beast<3;Beast++){
                const auto& Gear=FRunningGear::For(Frame);
                const double At=Weapon==0?92.:Weapon==1?104.:Weapon==2?166.:144.;
                const double Distance=At+Gear.Cruise*1.5+Adjust;
                FSounding S;Set(S,Frame,Beast,Distance,Weapon==3?0:Weapon,ELeviathan::Recover,12.f);
                auto& P=S.Physics;
                double Pin=0.,Tool=200.,Tip=0.,V=0.,IStart=0.,Hp=S.Boss,Gap=0.,Slide=0.,Omega=0.,Square=0.;
                int Touch=0,Shots=0,Grip=0,Wake=0,Speed=0,When=0;
                for(int K=0;K<456;++K){
                    FOrder O;O.Sprint=true;O.Dash=!K;
                    if(K<270)O.Forward=1.f;
                    if(Weapon==0)O.Punch=K==154;
                    else O.Line=K>=134&&K<(Weapon==1?201:Weapon==2?214:308);
                    const FMachine Previous=P.Machine;
                    const bool Down[]={P.Feet[0].Down(),P.Feet[1].Down()};
                    Beat(S,O);
                    auto& M=P.Machine;
                    const double Dt=S.Delta>0?S.Delta:Tick;
                    if(K==134)IStart=S.Range();
                    if(K>110)Tip=std::max(Tip,(M.CutTip-Previous.CutTip).Size()/Dt);
                    if(K>110)Square=std::max(Square,P.LastVelocity.Size());
                    if(S.Left==1&&S.Extension>.03f)Tool=std::min(Tool,std::min(M.CutTip.Z,M.CutMate.Z)-FTideFrame::Floor);
                    if(S.Left==2&&S.Extension>.03f)Tool=std::min(Tool,M.Muzzle.Z-FTideFrame::Floor);
                    Pin=std::max(Pin,ActionTrials::PinDrift(S));
                    for(int R=0;R<2;++R){
                        const auto& A=P.Feet[R];
                        const auto Here=M.Ankle[R].GetLocation();
                        if(Down[R]&&A.Down())Slide=std::max(Slide,(Here-Previous.Ankle[R].GetLocation()).Size());
                        Gap=std::max(Gap,(Here-A.At).Size());
                        Omega=std::max({Omega,M.Femur[R].GetRotation().AngularDistance(Previous.Femur[R].GetRotation())/Dt,
                            M.Tibia[R].GetRotation().AngularDistance(Previous.Tibia[R].GetRotation())/Dt});
                    }
                    if(S.Linked&&P.Line.Link>=0)Grip++;
                    for(auto& C:S.Cues){
                        if(C.Kind==EBeat::Discharge){
                            Shots++;Pin=std::max(Pin,(C.At-M.Port(Frame,C.Tube)).Size());
                        }
                        if(C.Kind==EBeat::Splash&&C.Surface==ContactSurface::Water)Wake++;
                    }
                    if(!Touch&&(Weapon==3?Grip:S.Hits)){Touch=K;V=S.PilotV.Size2D();Speed=int(P.Motion.Run*100.);}
                    if(!When&&(S.Recoil>0||S.Sweep>0||P.Fire||S.Linked))When=K;
                }
                const bool Success=Weapon==3?Grip>8:S.Hits>0&&S.Boss<Hp;
                Confirmed+=Success;
                if(!Sweep||!Success&&Adjust==0)std::printf("M%d K%d w%d r%.1f at%.2f release%d hit%d v%.2f run%d fired%d hits%d links%d hp%.2f splash%d tool%.2f pin%.4f ankle%.3f slide%.4f omega%.1f speed%.1f edge%.1f\n",
                   Frame+1,Beast+1,Weapon,Distance,IStart,When,Touch,V,Speed,Shots,S.Hits,Grip,Hp-S.Boss,Wake,Tool,Pin,Gap,Slide,Omega,Square,Tip);
            }
            if(Sweep)std::printf("M%d w%d delta%+d ok%d/3\n",Frame+1,Weapon,Adjust,Confirmed);
        }
        return 0;
    }
    int Suite(bool Detail){
        for(int Frame=0;Frame<3;++Frame)for(int Mode=0;Mode<4;++Mode)Profile(Frame,Mode,Detail);
        return 0;
    }
}
