// Included after ATideMode's actual input dispatch. This fixture never
// sends system input, writes Captain.ini, or invokes the exit command.
void ATideMode::TestControls()
{
    int32 Checks=0,Errors=0;
    auto Expect=[&](bool Value,const TCHAR* Cause){
        ++Checks;
        if(!Value){++Errors;UE_LOG(LogTemp,Error,TEXT("TIDE controls %d failed %s"),Checks,Cause);}
    };
    for(const FIntPoint Size:{FIntPoint(1280,720),FIntPoint(1920,810),FIntPoint(1024,768),FIntPoint(2560,1440)}){
        const float Scale=FMath::Min(Size.X/1600.f,Size.Y/900.f);
        auto Mouse=[&](float U,float V,FKey Press=EKeys::LeftMouseButton,bool Held=false){
            FTideCommands D;
            D.W=Size.X;D.H=Size.Y;
            D.X=(U-800)*Scale+D.W*.5f;D.Y=(V-450)*Scale+D.H*.5f;
            D.Pressed=Press;
            if(Held)D.Held=EKeys::LeftMouseButton;
            ReadInput(D);
        };
        auto Tap=[&](FKey Key){
            FTideCommands D;D.Pressed=Key;ReadInput(D);
        };
        auto Release=[&](){Tap(FKey());};
        auto HangarStep=[&](){S.Update(1.f/60.f,Input);};
        S.FrameId=0;S.BeastId=0;S.Region=0;S.Formation=0;
        S.Opt.Level=0;UsingPad=false;
        Enter(EWatch::Title);
        Mouse(592,857);Expect(S.Opt.Level==2,TEXT("lower sea"));
        Mouse(696,857);Expect(S.Opt.Level==0,TEXT("higher sea"));
        Mouse(284,857);Expect(S.Cursor==3,TEXT("previous row"));
        Mouse(386,857);Expect(S.Cursor==0,TEXT("next row"));
        Mouse(281,583);Expect(ExitArmed,TEXT("exit prompt"));
        Mouse(832,735);Expect(ExitArmed,TEXT("click outside modal"));
        Mouse(907,512);Expect(!ExitArmed,TEXT("stay"));
        Mouse(240,369);Expect(Fitting&&S.Cursor==0,TEXT("open orders"));
        for(int32 I=0;I<5;++I){
            const float Y=246+67*I;
            Mouse(621,Y);
            const int32 V[]={S.FrameId,S.BeastId,S.Region,S.Formation,S.Opt.Level};
            Expect(V[I]==1,TEXT("select actual order"));
            Mouse(318,Y);
            const int32 R[]={S.FrameId,S.BeastId,S.Region,S.Formation,S.Opt.Level};
            Expect(R[I]==0,TEXT("reverse order"));
            Mouse(1392,854);Expect(S.Cursor==I+1,TEXT("advance footer"));
        }
        Mouse(111,851);Expect(!Fitting&&S.Page==EWatch::Title,TEXT("leave orders"));
        Mouse(253,441);Expect(S.GalleryOpen()&&!S.EngineView,TEXT("enter hangar"));
        const float Save=S.Orbit;
        Mouse(822,476,FKey());HangarStep();
        Mouse(853,532,FKey());HangarStep();
        Expect(FMath::Abs(Save-S.Orbit)<.001,TEXT("free pointer does not orbit"));
        Mouse(804,439);HangarStep();
        Mouse(924,401,FKey(),true);HangarStep();
        Expect(S.Orbit>Save+20.f&&S.Elevation>0,TEXT("drag orbit"));
        const float Camera=S.Orbit;
        Mouse(892,404,FKey());HangarStep();
        Expect(S.Orbit==Camera,TEXT("release stops orbit"));
        Mouse(1128,853);HangarStep();
        Expect(S.Orbit==Save,TEXT("reset view"));
        for(int32 I=0;I<3;++I){
            for(int32 Id=0;Id<3;++Id){
                Mouse(1378,138+71*Id);HangarStep();
                Expect(S.Requested==Id&&S.FrameId==I,TEXT("select hardpoint"));
            }
            Mouse(148,177);
            Expect(S.EngineView&&S.Anim,TEXT("engines"));
            Mouse(1208,173);Expect(S.Engine.Bank==-1,TEXT("port closeup"));
            Mouse(1469,132);Expect(S.Engine.Bank==1,TEXT("starboard closeup"));
            Mouse(1469,132);Expect(!S.Engine.Bank,TEXT("both engines"));
            Mouse(1374,677);Expect(S.Engine.Prime,TEXT("accelerate"));
            Mouse(859,471,FKey(),true);Expect(S.Engine.Prime&&!Dragging,TEXT("capture"));
            Release();Expect(!S.Engine.Prime,TEXT("release throttle"));
            Mouse(1468,752);Expect(!S.Anim,TEXT("stop turbine"));
            Mouse(146,177);Expect(!S.EngineView,TEXT("to machine"));
            Mouse(157,775);Expect(S.FrameId==(I+1)%3,TEXT("next machine"));
        }
        Mouse(92,774);Expect(S.FrameId==2,TEXT("previous machine"));
        Mouse(159,123);Expect(S.Gallery==1&&!S.EngineView,TEXT("creature bay"));
        Mouse(148,768);Expect(S.BeastId==1,TEXT("choose creature"));
        Mouse(1298,139);
        Expect(Input.Want<0&&Dragging,TEXT("no hidden hardpoint"));
        Release();
        Mouse(790,858);Expect(S.Clay,TEXT("clay"));
        Mouse(929,858);Expect(S.Anim,TEXT("animate"));
        Mouse(1363,851);Expect(S.Hidden,TEXT("hide"));
        Tap(EKeys::RightMouseButton);Expect(!S.Hidden,TEXT("restore pointer"));
        Tap(EKeys::Gamepad_RightShoulder);Expect(UsingPad&&!S.Gallery,TEXT("pad prompts"));
        Tap(EKeys::Gamepad_DPad_Right);Expect(S.FrameId==0,TEXT("pad model"));
        Tap(EKeys::Gamepad_FaceButton_Left);const int32 Next=(S.Requested+1)%3;HangarStep();
        Expect(S.Requested==Next,TEXT("pad hardpoint"));
        Tap(EKeys::Gamepad_LeftShoulder);Expect(S.EngineView,TEXT("pad engine view"));
        Tap(EKeys::Gamepad_RightTrigger);Expect(S.Engine.Prime,TEXT("pad throttle"));
        Tap(EKeys::Gamepad_RightThumbstick);Expect(!S.EngineView,TEXT("pad reset"));
        Mouse(96,856);Expect(!UsingPad&&S.Page==EWatch::Title&&S.Cursor==1,TEXT("pointer return"));
        Mouse(226,512);Expect(S.Page==EWatch::Options,TEXT("settings"));
        Mouse(493,224);Expect(S.Opt.Mix==5,TEXT("bar pick"));
        Mouse(740,405,FKey(),true);Expect(S.Opt.Mix==10&&S.Cursor==0,TEXT("drag sticks to first bar"));
        Mouse(316,405,FKey(),true);Expect(!S.Opt.Mix,TEXT("mute by dragging"));
        Release();
        Mouse(445,431);Mouse(319,377,FKey(),true);
        Expect(S.Opt.Sensitivity==1,TEXT("sensitivity minimum"));
        Release();
        const int32 Quality=S.Opt.Quality;
        Mouse(184,500);
        Expect(S.Cursor==4&&S.Opt.Quality==Quality,TEXT("inspect without changing quality"));
        for(int32 I=0;I<3;++I){
            Mouse(955+178*I,604);Expect(S.Opt.Quality==I,TEXT("quality shortcut"));
        }
        const bool Dynamic=S.Opt.DynamicHUD;
        Mouse(148,705);Expect(S.Cursor==7&&S.Opt.DynamicHUD==Dynamic,TEXT("display label"));
        Mouse(651,708);Expect(S.Opt.DynamicHUD!=Dynamic,TEXT("display pointer"));
        Tap(EKeys::Gamepad_DPad_Left);Expect(S.Opt.DynamicHUD==Dynamic,TEXT("display pad"));
        Tap(EKeys::Enter);Expect(S.Opt.DynamicHUD!=Dynamic,TEXT("display keyboard"));
        Tap(EKeys::Right);Expect(S.Opt.DynamicHUD==Dynamic,TEXT("display restore"));
        {
            TideDeck::FCombatGuides Guide;
            auto At=[&](float Time,int32 Tool=0,int32 Lens=0,bool Pad=false,bool Changing=false,bool Auto=true){
                Guide.Read(Time,Tool,Lens,0,true,Pad,Changing,Auto);
            };
            At(0);Expect(Guide.Tools==1.f&&Guide.CameraHelp==1.f,TEXT("boarding guidance"));
            At(6.55f);Expect(Guide.Tools>0.f&&Guide.Tools<1.f,TEXT("fold transition"));
            At(10);Expect(!Guide.Tools&&!Guide.CameraHelp,TEXT("unobstructed combat"));
            At(11,1);Expect(Guide.Tools==1.f&&!Guide.CameraHelp,TEXT("weapon only"));
            At(14,1,0,false,true);Expect(Guide.Tools==1.f,TEXT("retain through exchange"));
            At(18,1,1);Expect(!Guide.Tools&&Guide.CameraHelp==1.f,TEXT("camera only"));
            At(23,1,1,true);Expect(Guide.Tools==1.f&&Guide.CameraHelp==1.f,TEXT("pad reconnect"));
            At(30,1,1,true,false,false);Expect(Guide.Tools==1.f&&Guide.CameraHelp==1.f,TEXT("always visible"));
            At(60,1,1,true,false,false);Expect(Guide.Tools==1.f&&Guide.CameraHelp==1.f,TEXT("long sortie"));
            At(0,1,1,true);Expect(Guide.Tools==1.f&&Guide.CameraHelp==1.f,TEXT("restart after setting"));
        }
        Mouse(90,862);Expect(S.Page==EWatch::Title&&S.Cursor==2,TEXT("return from settings"));
        Tap(EKeys::Gamepad_DPad_Up);Expect(S.Cursor==1&&UsingPad,TEXT("pad up"));
        FTideCommands D;
        D.LY=.12f;Release();ReadInput(D);Expect(S.Cursor==1,TEXT("stick drift"));
        D.LY=.91f;ReadInput(D);ReadInput(D);
        Expect(S.Cursor==0,TEXT("held stick once"));
        Tap(EKeys::Enter);Expect(Fitting&&!UsingPad,TEXT("keyboard orders"));
        Tap(EKeys::F);Expect(S.Page==EWatch::Sortie,TEXT("launch"));
        S.PageTime=1;Tap(EKeys::SpaceBar);
        Expect(S.Page==EWatch::Battle,TEXT("skip intro"));
        Tap(EKeys::C);Expect(S.CameraMode==1,TEXT("cockpit"));
        Tap(EKeys::Gamepad_FaceButton_Right);Expect(S.CameraMode==0,TEXT("exterior"));
        Tap(EKeys::LeftShift);Expect(Input.Dash&&Input.Sprint,TEXT("dash and run"));
        Tap(EKeys::Two);Expect(Input.Want==1,TEXT("battle weapon"));
        Tap(EKeys::H);Expect(S.Hidden,TEXT("hide battle HUD"));
        Tap(EKeys::Escape);Expect(!S.Hidden&&S.Page==EWatch::Paused,TEXT("pause from hidden HUD"));
        Mouse(1110,208);Expect(ManualPage==1,TEXT("armaments tab"));
        Mouse(1408,199);Expect(ManualPage==2,TEXT("view tab"));
        Tap(EKeys::Gamepad_LeftShoulder);Expect(ManualPage==1,TEXT("previous tab"));
        Mouse(220,391);Expect(S.Page==EWatch::Options,TEXT("pause settings"));
        Mouse(159,776);Expect(S.Page==EWatch::Paused&&S.Cursor==1&&ManualPage==1&&S.Opt.DynamicHUD==Dynamic,TEXT("remember manual and display mode"));
        Mouse(124,852);Expect(S.Page==EWatch::Battle&&S.Hidden,TEXT("resume HUD preference"));
        Tap(EKeys::Escape);Mouse(111,549);Expect(S.Page==EWatch::Title,TEXT("leave mission"));
        Enter(EWatch::Loss);
        Mouse(310,704);Expect(S.Page==EWatch::Loss,TEXT("dismiss guard"));
        S.PageTime=1.2f;Mouse(310,704);Expect(S.Page==EWatch::Title,TEXT("return port"));
        Enter(EWatch::Victory);S.PageTime=2.f;
        Mouse(176,628);Expect(S.Page==EWatch::Sortie,TEXT("retry from result"));
    }
    UE_LOG(LogTemp,Display,TEXT("TIDE controls %d checks %d failures"),Checks,Errors);
}
