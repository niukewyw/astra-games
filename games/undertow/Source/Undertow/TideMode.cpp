#include "TideMode.h"
#include "TideManifest.h"
#include "TideDeck.h"
#include "TideStage.h"
#include "TideAudio.h"
#include "TideHUD.h"
#include "Engine/Engine.h"
#include "Engine/World.h"
#include "Engine/GameViewportClient.h"
#include "GameFramework/PlayerController.h"
#include "Misc/CommandLine.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/Paths.h"
#include "UnrealClient.h"
#include "HAL/FileManager.h"
#include "HAL/PlatformMisc.h"
#include "HAL/IConsoleManager.h"
#include "Kismet/GameplayStatics.h"
#include "Reservoir.h"
bool RunSeaTrials(const FString& Path);
bool RunPilotTrials(const FString& Path,bool Reading);

// Tests can submit one frame of input through the real device selection,
// pointer and page dispatch without moving the system cursor.
struct FTideCommands
{
    APlayerController* Player=nullptr;
    FKey Pressed,Held;
    float X=-1,Y=-1,LX=0,LY=0,RX=0,RY=0;
    int32 W=1600,H=900;
    bool Tap(const FKey& K)const{return Player?Player->WasInputKeyJustPressed(K):K==Pressed;}
    bool Down(const FKey& K)const{return Player?Player->IsInputKeyDown(K):K==Held||K==Pressed;}
    float Axis(const FKey& K)const
    {
        if(Player)return Player->GetInputAnalogKeyState(K);
        if(K==EKeys::Gamepad_LeftX)return LX;
        if(K==EKeys::Gamepad_LeftY)return LY;
        if(K==EKeys::Gamepad_RightX)return RX;
        if(K==EKeys::Gamepad_RightY)return RY;
        return 0.f;
    }
    bool Pointer(float& AtX,float& AtY,int32& Width,int32& Height)const
    {
        if(Player){
            Player->GetViewportSize(Width,Height);
            return Player->GetMousePosition(AtX,AtY);
        }
        Width=W;Height=H;AtX=X;AtY=Y;
        return AtX>=0&&AtY>=0;
    }
};

ATideMode::ATideMode()
{
    DefaultPawnClass=nullptr;
    HUDClass=ATideHUD::StaticClass();
    PrimaryActorTick.bCanEverTick=true;
    PrimaryActorTick.bStartWithTickEnabled=true;
    PrimaryActorTick.TickGroup=TG_PrePhysics;
}
void ATideMode::BeginPlay()
{
    Super::BeginPlay();
    FParse::Value(FCommandLine::Get(),TEXT("TideQA="),QA);
    FParse::Value(FCommandLine::Get(),TEXT("TideOut="),QAPath);
    if(QAPath.IsEmpty())QAPath=FPaths::ScreenShotDir();
    Carapace::Prepare();
    if(QA.IsEmpty())Preferences(false);
    FParse::Value(FCommandLine::Get(),TEXT("TideFrame="),S.FrameId);
    FParse::Value(FCommandLine::Get(),TEXT("TideBeast="),S.BeastId);
    FParse::Value(FCommandLine::Get(),TEXT("TideArena="),S.Region);
    FParse::Value(FCommandLine::Get(),TEXT("TideFleet="),S.Formation);
    S.Region=FMath::Clamp(S.Region,0,2);
    S.Reset(EWatch::Title);
    PC=GetWorld()->GetFirstPlayerController();
    if(!PC){UE_LOG(LogTemp,Error,TEXT("TIDE local helm missing"));return;}
    if(!PC->GetHUD())PC->ClientSetHUD(ATideHUD::StaticClass());
    PC->bShowMouseCursor=false;
    PC->SetInputMode(FInputModeGameOnly().SetConsumeCaptureMouseDown(false));
    if(QA==TEXT("controls")){
        TestControls();
        FPlatformMisc::RequestExit(false);
        return;
    }
    if(QA==TEXT("basin")){
        if(!FReservoir::Verify())UE_LOG(LogTemp,Error,TEXT("TIDE water assertions failed"));
        FPlatformMisc::RequestExit(false);
        return;
    }
    if(QA==TEXT("squad")||QA==TEXT("fleetscope")){
        if(!RunFlotillaTrials(QAPath))UE_LOG(LogTemp,Error,TEXT("TIDE formation assertions failed"));
        FPlatformMisc::RequestExit(false);
        return;
    }
    if(QA==TEXT("instinct")||QA==TEXT("sprint")){
        if(!RunPilotTrials(QAPath,QA==TEXT("instinct")))UE_LOG(LogTemp,Error,TEXT("TIDE pilot assertions failed"));
        FPlatformMisc::RequestExit(false);
        return;
    }
    if(QA==TEXT("trials")){
        if(!RunSeaTrials(QAPath))UE_LOG(LogTemp,Error,TEXT("TIDE contact assertions failed"));
        FPlatformMisc::RequestExit(false);
        return;
    }
    if(QA!=TEXT("balance")){
        Stage=new FTideStage();
        Stage->Fleet=&Fleet;
        Stage->ReviewEye=FParse::Param(FCommandLine::Get(),TEXT("CheckLens"));
        Stage->InspectHulls=Stage->ReviewEye||FParse::Param(FCommandLine::Get(),TEXT("CheckHulls"));
        Stage->HighContactView=FParse::Param(FCommandLine::Get(),TEXT("HighContactView"));
        Stage->Setup(GetWorld(),PC);
        Stage->Refresh(S,0);
        const bool Record=!QA.IsEmpty()&&FParse::Param(FCommandLine::Get(),TEXT("TideStem"));
        if(Record||!FParse::Param(FCommandLine::Get(),TEXT("NoSound"))){
            Sound=new FTideAudio();
            if(!Sound->Start(GetWorld(),Record?(QAPath/TEXT("Mix.wav")):FString())){
                Sound->End();delete Sound;Sound=nullptr;
            }
        }
    }
    UE_LOG(LogTemp,Display,TEXT("TIDE ready / %s / %s"),*QA,*QAPath);
    if(QA==TEXT("balance")){
        for(int32 Level=0;Level<3;++Level)for(int32 Fps:{24,60,119})for(int32 Type:{0,1}){
            FSounding Test;
            Test.Opt.Level=Level;Test.Reset(EWatch::Battle);
            for(int32 I=0;I<Fps*300 && Test.Playing();++I){
                Test.Cues.Reset();
                Test.Update(1.f/Fps,Test.Autopilot(Type>0));
            }
            UE_LOG(LogTemp,Display,TEXT("TIDE balance level %d fps %d policy %d / %s time %.2f HP %.2f ship %.1f boss %.1f hits %d parries %d"),
                Level,Fps,Type,Test.Goal?TEXT("WON"):Test.Playing()?TEXT("TIMEOUT"):TEXT("LOST"),Test.Elapsed,Test.Health,Test.Shell,Test.Boss,Test.Hits,Test.Parries);
        }
        FPlatformMisc::RequestExit(false);
    }
}
void ATideMode::EndPlay(const EEndPlayReason::Type Reason)
{
    if(Dirty&&QA.IsEmpty())Preferences(true);
    if(Sound){Sound->End();delete Sound;Sound=nullptr;}
    delete Stage;Stage=nullptr;
    Super::EndPlay(Reason);
}
void ATideMode::Preferences(bool Write)
{
    const FString Settings=FPaths::ConvertRelativePathToFull(FPaths::ProjectSavedDir()/TEXT("Captain.ini"));
    const TCHAR* Sec=TEXT("Logbook");
    FConfigFile Data;
    Data.Read(Settings);
    auto Setting=[&](const TCHAR* Field,int32& V,int32 Min,int32 Max){
        if(!Write)Data.GetInt(Sec,Field,V);
        V=FMath::Clamp(V,Min,Max);
        if(Write)Data.SetString(Sec,Field,*FString::FromInt(V));
    };
    Setting(TEXT("Mix"),S.Opt.Mix,0,10);
    Setting(TEXT("Music"),S.Opt.Music,0,10);
    Setting(TEXT("Tremor"),S.Opt.Shake,0,10);
    Setting(TEXT("Sensitivity"),S.Opt.Sensitivity,1,10);
    Setting(TEXT("Detail"),S.Opt.Quality,0,2);
    Setting(TEXT("Sea"),S.Opt.Level,0,2);
    Setting(TEXT("Machine"),S.FrameId,0,2);
    Setting(TEXT("Creature"),Fleet.Engaged?Fleet.Opening:S.BeastId,0,2);
    Setting(TEXT("Water"),S.Region,0,2);
    Setting(TEXT("Formation"),S.Formation,0,2);
    Setting(TEXT("Best"),S.Opt.Best,0,1000000);
    Setting(TEXT("Rescues"),S.Opt.Survived,0,1000000);
    int32 Lock=S.Opt.Assist,Invert=S.Opt.Invert,Dynamic=S.Opt.DynamicHUD;
    Setting(TEXT("DynamicHUD"),Dynamic,0,1);S.Opt.DynamicHUD=Dynamic!=0;
    Setting(TEXT("Track"),Lock,0,1);Setting(TEXT("Invert"),Invert,0,1);
    S.Opt.Assist=Lock!=0;S.Opt.Invert=Invert!=0;
    if(Write){Data.Dirty=true;Data.Write(Settings);}
    Dirty=false;
    auto Tune=[](const TCHAR* Key,int32 Value){
        if(auto* Var=IConsoleManager::Get().FindConsoleVariable(Key))Var->Set(Value,ECVF_SetByCode);
    };
    Tune(TEXT("r.ScreenPercentage"),S.Opt.Quality==2?100:S.Opt.Quality==1?86:72);
    Tune(TEXT("r.ShadowQuality"),S.Opt.Quality==2?5:S.Opt.Quality==1?3:2);
    Tune(TEXT("r.SSR.Quality"),S.Opt.Quality==2?3:0);
}
int32 ATideMode::MenuCount() const
{
    switch(S.Page){
        case EWatch::Title:return Fitting?6:4;
        case EWatch::Paused:return 4;
        case EWatch::Options:return TideDeck::Settings.Size;
        default:return 2;
    }
}
void ATideMode::Enter(EWatch Page)
{
    Hover=Captured=-1;
    Dragging=Adjusting=false;
    ExitArmed=false;Fitting=false;
    if(Page==EWatch::Paused&&S.Page==EWatch::Battle)HideBeforePause=S.Hidden;
    if(Page==EWatch::Title||Page==EWatch::Sortie){Fleet.Leave(S);S.Reset(Page);}else S.Change(Page);
    if(Page==EWatch::Battle&&S.LastPage==EWatch::Paused)S.Hidden=HideBeforePause;
    if(Page==EWatch::Hangar)OceanLog::Inspect(S);
    if(Page==EWatch::Paused&&S.LastPage!=EWatch::Options)ManualPage=0;
    S.Emit(EBeat::Click,S.Pilot,.68f);
}
void ATideMode::SyncPointer(const FTideCommands& Device)
{
    const bool Want=!S.Playing()&&!S.Hidden;
    if(Pointer!=Want||!InControl){
        InControl=true;Pointer=Want;
        MX=MY=-1;Dragging=false;Captured=-1;
        if(Device.Player){
            PC->bShowMouseCursor=Want&&!UsingPad;
            if(Want)PC->SetInputMode(FInputModeGameAndUI().SetHideCursorDuringCapture(false).SetLockMouseToViewportBehavior(EMouseLockMode::DoNotLock));
            else PC->SetInputMode(FInputModeGameOnly().SetConsumeCaptureMouseDown(false));
        }
    }
    MovePointer=false;Hover=-1;
    if(!Want)return;
    const bool Press=Device.Tap(EKeys::LeftMouseButton);
    if(!Device.Down(EKeys::LeftMouseButton)){Dragging=false;Captured=-1;}
    int32 W=0,H=0;
    float X=0,Y=0;
    if(!Device.Pointer(X,Y,W,H)){MX=MY=-1;return;}
    const float Scale=FMath::Min(W/1600.f,H/900.f);
    if(Scale<.001f)return;
    X=(X-.5f*W)/Scale+800;Y=(Y-.5f*H)/Scale+450;
    const bool Previous=MX!=-1||MY!=-1;
    MovePointer=Previous&&(FMath::Abs(X-MX)>.46f||FMath::Abs(Y-MY)>.46f);
    if(S.GalleryOpen()){
        Hover=TideDeck::Gallery(S.Gallery!=0,S.EngineView,X,Y);
        if(Press){
            Captured=Hover;
            Dragging=Hover<0;
        }
        if(Dragging){
            // Do not feed a key press or cursor warp into the orbit camera.
            if(!Press&&Previous){
                Input.LookX=FMath::Clamp(X-MX,-95.f,95.f);
                Input.LookY=FMath::Clamp(MY-Y,-95.f,95.f);
            }
            Hover=-1;
        }
    }else{
        Hover=TideDeck::Button(S.Page,Fitting,ExitArmed,X,Y,S.Cursor);
        if(Press)Captured=Hover;
        if(S.Page==EWatch::Options&&Captured>=0&&Captured<4&&
                (Press||Adjusting)&&(!Press||(X>=TideDeck::AdjustStart-6&&X<=TideDeck::AdjustStart+210))){
            Adjusting=true;
            Hover=Captured;
        }else Adjusting=false;
        if(Hover>=0&&Hover<MenuCount()&&(MovePointer||Press)&&S.Cursor!=Hover){
            S.Cursor=Hover;S.Emit(EBeat::Click,S.Pilot,.38f);
        }
    }
    MX=X;MY=Y;
}
void ATideMode::ReadInput(const FTideCommands& Device)
{
    Input=FOrder();
    SyncPointer(Device);
    auto Down=[&](const FKey& Key){return Device.Down(Key);};
    auto Tapped=[&](const FKey& Key){return Device.Tap(Key);};
    if(!Pointer&&Device.Player)PC->GetInputMouseDelta(Input.LookX,Input.LookY);
    Input.Scroll=Tapped(EKeys::MouseScrollUp)-Tapped(EKeys::MouseScrollDown);
    // Keep the last deliberate device. A drifting stick or a stationary
    // system cursor must never switch the displayed prompts back and forth.
    const float LX=Device.Axis(EKeys::Gamepad_LeftX);
    const float LY=Device.Axis(EKeys::Gamepad_LeftY);
    const float RX=Device.Axis(EKeys::Gamepad_RightX);
    const float RY=Device.Axis(EKeys::Gamepad_RightY);
    static const FKey PadButtons[]={
        EKeys::Gamepad_FaceButton_Bottom,EKeys::Gamepad_FaceButton_Right,
        EKeys::Gamepad_FaceButton_Left,EKeys::Gamepad_FaceButton_Top,
        EKeys::Gamepad_Special_Right,EKeys::Gamepad_Special_Left,
        EKeys::Gamepad_LeftShoulder,EKeys::Gamepad_RightShoulder,
        EKeys::Gamepad_RightTrigger,EKeys::Gamepad_LeftTrigger,
        EKeys::Gamepad_LeftThumbstick,EKeys::Gamepad_RightThumbstick,
        EKeys::Gamepad_DPad_Up,EKeys::Gamepad_DPad_Down,EKeys::Gamepad_DPad_Left,EKeys::Gamepad_DPad_Right
    };
    static const FKey DeckKeys[]={
        EKeys::Enter,EKeys::Escape,EKeys::SpaceBar,EKeys::Tab,EKeys::LeftShift,EKeys::LeftControl,
        EKeys::W,EKeys::A,EKeys::S,EKeys::D,EKeys::Left,EKeys::Right,EKeys::Up,EKeys::Down,
        EKeys::E,EKeys::Q,EKeys::C,EKeys::V,EKeys::F,EKeys::H,EKeys::G,EKeys::R,EKeys::T,
        EKeys::Z,EKeys::B,EKeys::M,EKeys::One,EKeys::Two,EKeys::Three,
        EKeys::NumPadOne,EKeys::NumPadTwo,EKeys::NumPadThree,EKeys::LeftMouseButton,EKeys::RightMouseButton
    };
    bool PressedPad=false;
    for(const FKey& K:PadButtons)if(Tapped(K)){PressedPad=true;break;}
    const bool AxisActive=LX*LX+LY*LY>.075f||RX*RX+RY*RY>.075f;
    if(PressedPad)UsingPad=true;
    else{
        if(AxisActive&&!StickActive)UsingPad=true;
        if(UsingPad){
            if(Input.Scroll!=0||(Pointer?MovePointer:FMath::Abs(Input.LookX)+FMath::Abs(Input.LookY)>.8f))UsingPad=false;
            else for(const FKey& K:DeckKeys)if(Tapped(K)){UsingPad=false;break;}
        }
    }
    StickActive=AxisActive;
    if(Pointer&&Device.Player)PC->bShowMouseCursor=!UsingPad;
    if(Tapped(EKeys::One)||Tapped(EKeys::NumPadOne))Input.Want=0;
    if(Tapped(EKeys::Two)||Tapped(EKeys::NumPadTwo))Input.Want=1;
    if(Tapped(EKeys::Three)||Tapped(EKeys::NumPadThree))Input.Want=2;
    if(Tapped(EKeys::Gamepad_FaceButton_Left)||(Input.Scroll<0&&S.Page==EWatch::Battle))Input.Want=(S.Requested+1)%3;
    if(Input.Scroll>0&&S.Page==EWatch::Battle)Input.Want=(S.Requested+2)%3;
    Input.Forward=float(Down(EKeys::W)-Down(EKeys::S))+LY;
    Input.Right=float(Down(EKeys::D)-Down(EKeys::A))+LX;
    // Stick deflection is a rate. Mouse motion is already an integrated delta.
    const float Rate=60.f*FMath::Clamp(GetWorld()->GetDeltaSeconds(),.001f,.05f);
    Input.LookX+=RX*9.1f*Rate;
    Input.LookY+=RY*7.7f*Rate;
    if(S.GalleryOpen()&&UsingPad){
        const bool In=Down(EKeys::Gamepad_RightTrigger)&&!S.EngineView;
        const bool Out=Down(EKeys::Gamepad_LeftTrigger)&&!S.EngineView;
        Input.Scroll+=.18f*Rate*float(In-Out);
        if(Tapped(EKeys::Gamepad_Special_Left))S.Hidden=!S.Hidden;
        if(Tapped(EKeys::Gamepad_RightThumbstick))OceanLog::Inspect(S);
    }
    if(S.Page!=EWatch::Battle){PageInput(Device);return;}
    if(Tapped(EKeys::Escape)||Tapped(EKeys::Gamepad_Special_Right)){Enter(EWatch::Paused);return;}
    if(Tapped(EKeys::R)||Tapped(EKeys::Gamepad_DPad_Down))Fleet.Cycle(S);
    Input.Dash=Tapped(EKeys::LeftShift)||Tapped(EKeys::Gamepad_FaceButton_Bottom);
    Input.Sprint=Down(EKeys::LeftShift)||Down(EKeys::Gamepad_FaceButton_Bottom);
    Input.Shock=Tapped(EKeys::E)||Tapped(EKeys::Gamepad_FaceButton_Top);
    Input.Line=Down(EKeys::RightMouseButton)||Down(EKeys::Gamepad_LeftTrigger);
    Input.Harpoon=Tapped(EKeys::RightMouseButton)||Tapped(EKeys::Gamepad_LeftTrigger);
    Input.Charge=Down(EKeys::LeftMouseButton)||Down(EKeys::Gamepad_RightTrigger);
    Input.Crouch=Down(EKeys::LeftControl)||Down(EKeys::Gamepad_LeftThumbstick);
    Input.Grab=Tapped(EKeys::F)||Tapped(EKeys::Gamepad_DPad_Up);
    Input.Punch=Tapped(EKeys::LeftMouseButton)||Tapped(EKeys::Gamepad_RightTrigger);
    Input.Anchor=Down(EKeys::SpaceBar)||Down(EKeys::Gamepad_LeftShoulder);
    if(Tapped(EKeys::C)||Tapped(EKeys::V)||Tapped(EKeys::Gamepad_FaceButton_Right)){
        S.CameraMode=S.CameraMode==1?S.Selected:1;
        S.Emit(EBeat::Click,S.Pilot,.75f);
    }
    if(Tapped(EKeys::Tab)||Tapped(EKeys::Gamepad_RightShoulder)){S.Selected=S.Selected==0?2:0;
        if(S.CameraMode==4){if(Stage)Stage->OnLaunch=false;}else S.CameraMode=S.Selected;}
    if(Tapped(EKeys::B)||Tapped(EKeys::Gamepad_DPad_Right)){
        S.CameraMode=S.CameraMode==4?S.Selected:4;
        S.Emit(EBeat::Click,S.Pilot,.69f);
    }
    if(Tapped(EKeys::Z)||Tapped(EKeys::Gamepad_DPad_Left)){
        S.CameraMode=S.CameraMode==3?S.Selected:3;
        S.Emit(EBeat::Click,S.Pilot,.69f);
    }
    if(Tapped(EKeys::Q)||Tapped(EKeys::Gamepad_RightThumbstick)){S.Locked=!S.Locked;S.Aim=0;}
    if(Tapped(EKeys::H)||Tapped(EKeys::Gamepad_Special_Left))S.Hidden=!S.Hidden;
}
void ATideMode::PageInput(const FTideCommands& Device)
{
    auto Key=[&](const FKey& K){return Device.Tap(K);};
    const bool Click=Key(EKeys::LeftMouseButton);
    bool Entered=Key(EKeys::Enter)||Key(EKeys::SpaceBar)||Key(EKeys::Gamepad_FaceButton_Bottom)||
        (Click&&((Hover>=0&&Hover<MenuCount())||S.Page==EWatch::Sortie));
    bool Cancel=Key(EKeys::Escape)||Key(EKeys::Gamepad_FaceButton_Right);
    bool Up=Key(EKeys::W)||Key(EKeys::Up)||Key(EKeys::Gamepad_DPad_Up);
    bool Down=Key(EKeys::S)||Key(EKeys::Down)||Key(EKeys::Gamepad_DPad_Down);
    int32 X=Key(EKeys::Right)||Key(EKeys::D)||Key(EKeys::Gamepad_DPad_Right)?1:Key(EKeys::Left)||Key(EKeys::A)||Key(EKeys::Gamepad_DPad_Left)?-1:0;
    if(ExitArmed && S.Page==EWatch::Title){
        if(Cancel || (Click&&Hover==TideDeck::Stay))ExitArmed=false;
        else if((Entered||(Click&&Hover==TideDeck::Exit))&&QA.IsEmpty())FPlatformMisc::RequestExit(false);
        return;
    }
    if(!S.GalleryOpen()){
        const auto Tilt=[](float Angle,int32 Prev){
            return Angle>.61f?1:Angle<-.61f?-1:FMath::Abs(Angle)<.32f?0:Prev;
        };
        int32 U=Tilt(Device.Axis(EKeys::Gamepad_LeftX),StickX);
        int32 V=Tilt(Device.Axis(EKeys::Gamepad_LeftY),StickY);
        if(U&&V){
            if(FMath::Abs(Device.Axis(EKeys::Gamepad_LeftX))>
               FMath::Abs(Device.Axis(EKeys::Gamepad_LeftY)))V=0;
            else U=0;
        }
        if(UsingPad&&!Up&&!Down&&!X){
            if(U&&StickX!=U)X=U;
            if(V&&StickY!=V){Up=V>0;Down=V<0;}
        }
        StickX=U;StickY=V;
        if(Input.Scroll!=0&&S.Page!=EWatch::Sortie){
            Up=Input.Scroll>0;Down=!Up;
        }
    }
    if(Click){
        if(Hover==TideDeck::Confirm)Entered=true;
        if(Hover==TideDeck::RowsUp)Up=true;
        if(Hover==TideDeck::RowsDown)Down=true;
        if(Hover==TideDeck::Back)Cancel=true;
        if(Hover==TideDeck::Lower||Hover==TideDeck::Previous)X=-1;
        if(Hover==TideDeck::Higher||Hover==TideDeck::Following)X=1;
        if(S.Page==EWatch::Options&&Hover>=0&&Hover<TideDeck::Settings.Size-1){
            // Clicking a label should expose the help panel. Only the
            // value, arrows and scale change the setting.
            if(MX<329.f)return;
            X=MX<TideDeck::SettingValue?-1:1;
        }
        if(S.Page==EWatch::Options&&Hover>=TideDeck::Quality&&Hover<TideDeck::Quality+3){
            X=Hover-TideDeck::Quality-S.Opt.Quality;
            if(!X)return;
        }
    }
    if(S.Page==EWatch::Options&&Adjusting&&Hover>=0&&Hover<4&&MX!=-1){
        const int32 Level=FMath::Clamp(1+FMath::FloorToInt((MX-TideDeck::AdjustStart)/TideDeck::AdjustStep),int(Hover==3),10);
        const auto& Opt=S.Opt;
        const int32 Before[]={Opt.Mix,Opt.Music,Opt.Shake,Opt.Sensitivity};
        X=Level-Before[Hover];
        if(!X)return;
    }
    if(S.Page==EWatch::Paused){
        int32 NewTab=ManualPage;
        if(Click&&Hover>=TideDeck::Tabs&&Hover<TideDeck::Tabs+3)NewTab=Hover-TideDeck::Tabs;
        if(X||Key(EKeys::Tab)||Key(EKeys::Gamepad_RightShoulder)||Key(EKeys::Gamepad_LeftShoulder)||
                (Click&&Hover==TideDeck::Handbook)){
            const bool Left=X<0||Key(EKeys::Gamepad_LeftShoulder);
            NewTab=(ManualPage+(Left?2:1))%3;
        }
        if(NewTab!=ManualPage){ManualPage=NewTab;S.Emit(EBeat::Click,S.Pilot,.57f);}
    }
    if(S.GalleryOpen()){
        auto Hit=[&](int32 Id){return Click&&Hover==Id;};
        if(Cancel){Enter(EWatch::Title);S.Cursor=1;return;}
        if(S.Hidden&&Key(EKeys::RightMouseButton)){S.Hidden=false;return;}
        if(Click&&Hover>=TideDeck::SelectTool&&Hover<TideDeck::SelectTool+3)
            Input.Want=Hover-TideDeck::SelectTool;
        if(Key(EKeys::Tab)||Key(EKeys::Gamepad_RightShoulder)||Hit(TideDeck::SwapBay)){
            S.Gallery=1-S.Gallery;OceanLog::Inspect(S);
            S.Emit(EBeat::Click,S.Pilot,.48f);
        }
        const int Step=int(Key(EKeys::Right)||Key(EKeys::Gamepad_DPad_Right)||Hit(TideDeck::Following))-
            int(Key(EKeys::Left)||Key(EKeys::Gamepad_DPad_Left)||Hit(TideDeck::Previous));
        if(Step){
            int32& Choice=S.Gallery==0?S.FrameId:S.BeastId;
            Choice=(Choice+Step+3)%3;
            if(S.Gallery==0)OceanLog::Mount(S);
            OceanLog::Inspect(S);S.Emit(EBeat::Click,S.Pilot,.5f);Dirty=true;
        }
        if((Key(EKeys::T)||Key(EKeys::Gamepad_LeftShoulder)||Hit(TideDeck::Motor))&&S.Gallery==0){
            S.Emit(EBeat::Click,S.Pilot,.5f);
            if(S.EngineView)OceanLog::Inspect(S);else OceanLog::ShowEngine(S);
        }
        if(S.EngineView){
            const int Bank=int(Key(EKeys::E)||Key(EKeys::Gamepad_DPad_Up)||Hit(TideDeck::StarboardBank))-
                int(Key(EKeys::Q)||Key(EKeys::Gamepad_DPad_Down)||Hit(TideDeck::PortBank));
            if(Bank){OceanLog::Bank(S,Bank);S.Emit(EBeat::Click,S.Pilot,.5f);}
            S.Engine.Prime=Device.Down(EKeys::LeftShift)||Device.Down(EKeys::Gamepad_RightTrigger)||
                (Captured==TideDeck::Prime&&Device.Down(EKeys::LeftMouseButton));
            if(S.Engine.Prime)S.Anim=true;
            Input.Want=-1;
        }
        if(Key(EKeys::G)||Key(EKeys::Gamepad_FaceButton_Top)||Hit(TideDeck::Clay))S.Clay=!S.Clay;
        if(Key(EKeys::SpaceBar)||Key(EKeys::Gamepad_FaceButton_Bottom)||Hit(TideDeck::Animate))S.Anim=!S.Anim;
        if(Key(EKeys::H)||Hit(TideDeck::Hide))S.Hidden=!S.Hidden;
        if(Key(EKeys::R)||Hit(TideDeck::Reset))OceanLog::Inspect(S);
        return;
    }
    if(S.Page==EWatch::Sortie){
        if((Entered||Cancel)&&S.PageTime>.25f)Enter(EWatch::Battle);
        return;
    }
    if((S.Page==EWatch::Loss||S.Page==EWatch::Victory) && S.PageTime<1.f)return;
    if(Up||Down){
        S.Cursor=(S.Cursor+MenuCount()+(Up?-1:1))%MenuCount();
        S.Emit(EBeat::Click,S.Pilot,.39f);
    }
    if(S.Page==EWatch::Title){
        if(Fitting){
            if(Cancel){Fitting=false;S.Cursor=0;Hover=-1;return;}
            if(S.Cursor<5&&Click&&Hover>=0&&Hover<5){
                if(MX<282.f)return;
                X=MX>TideDeck::OrderValue?1:-1;
            }
            if((S.Cursor==5&&Entered)||Key(EKeys::Gamepad_Special_Right)||Key(EKeys::F)){
                if(QA.IsEmpty()&&Dirty)Preferences(true);
                Enter(EWatch::Sortie);return;
            }
            if(S.Cursor<5&&X){
                int32* Values[]={&S.FrameId,&S.BeastId,&S.Region,&S.Formation,&S.Opt.Level};
                int32& V=*Values[S.Cursor]; V=(V+X+3)%3;
                if(S.Cursor==0)OceanLog::Mount(S);
                S.Emit(EBeat::Click,S.Pilot,.63f);Dirty=true;
            }else if(Entered&&S.Cursor<5){S.Cursor++;S.Emit(EBeat::Click,S.Pilot,.49f);}
            return;
        }
        if(Cancel){S.Cursor=3;return;}
        if(Key(EKeys::M)){Enter(EWatch::Hangar);return;}
        if(X){S.Opt.Level=(3+S.Opt.Level+X)%3;Dirty=true;S.Emit(EBeat::Click,S.Pilot);}
        if(!Entered)return;
        switch(S.Cursor){
        case 0: Fitting=true;Hover=-1;S.Emit(EBeat::Click,S.Pilot,.6f);break;
        case 1: Enter(EWatch::Hangar);break;
        case 2: Enter(EWatch::Options);break;
        default:ExitArmed=true;break;
        }
    }else if(S.Page==EWatch::Options){
        if(Cancel||(Entered && S.Cursor==TideDeck::Settings.Size-1)){
            if(QA.IsEmpty())Preferences(true);
            EWatch Back=S.Back;
            Enter(Back);S.Cursor=Back==EWatch::Paused?1:2;
            return;
        }
        if(Entered&&!X)X=1;
        if(X){
            FHelmSettings& P=S.Opt;
            switch(S.Cursor){
                case 0:P.Mix=FMath::Clamp(P.Mix+X,0,10);break;
                case 1:P.Music=FMath::Clamp(P.Music+X,0,10);break;
                case 2:P.Shake=FMath::Clamp(P.Shake+X,0,10);break;
                case 3:P.Sensitivity=FMath::Clamp(P.Sensitivity+X,1,10);break;
                case 4:P.Quality=(P.Quality+X+3)%3;break;
                case 5:P.Assist=!P.Assist;S.Locked=P.Assist;break;
                case 6:P.Invert=!P.Invert;break;
                case 7:P.DynamicHUD=!P.DynamicHUD;break;
                default:break;
            }
            Dirty=true;S.Emit(EBeat::Click,S.Pilot,.51f);
        }
    }else if(S.Page==EWatch::Paused){
        if(Cancel||Key(EKeys::Gamepad_Special_Right)){Enter(EWatch::Battle);return;}
        if(Entered){
            switch(S.Cursor){
            case 0:Enter(EWatch::Battle);break;
            case 1:Enter(EWatch::Options);break;
            case 2:Enter(EWatch::Sortie);break;
            default:Enter(EWatch::Title);break;
            }
        }
    }else if(S.Page==EWatch::Victory||S.Page==EWatch::Loss){
        if(Cancel)Enter(EWatch::Title);
        else if(Entered)Enter(S.Cursor==0?EWatch::Sortie:EWatch::Title);
    }
}
#include "DeckTrials.inl"

void ATideMode::Snapshot(const FString& Label)
{
    const FString Path=QAPath/(Label+TEXT(".png"));
    FScreenshotRequest::RequestScreenshot(Path,false,false,false);
    UE_LOG(LogTemp,Display,TEXT("TIDE shot %s f=%d e=%.2f page=%d"),*Label,Frame,S.Elapsed,int32(S.Page));
}
void ATideMode::Assess(float Step)
{
    if(QA==TEXT("stride")||QA==TEXT("stridefilm"))RunTrials();
    else if(LineTape())LineTrials();
    else if(LensTape())LensTrials();
    else if(TrimTape())TrimTrials();
    else if(PileTape())PileStart();
    else if(ContactTape())ContactTrials();
    else if(WetTrial())BreakerTests();
    else if(Tank())TankTests();
    else if(QA==TEXT("bench"))PlantTests();
    else if(QA==TEXT("drivefilm")||QA==TEXT("driveproof"))SeaRoom();
    else if(Screening()){Rehearse();}
    else if(QA==TEXT("framing")){
        if(Frame<20)return;
        const int32 Cycle=(Frame-20)/3;
        const int32 Target=Cycle/36,Case=Cycle%36;
        if(Target>=12){FPlatformMisc::RequestExit(false);return;}
        if(!Cycle&&Frame==20)Enter(EWatch::Hangar);
        S.Gallery=Target>=9?1:0;
        if(S.Gallery==0){
            S.FrameId=Target/3;S.Left=S.Requested=Target%3;S.Extension=1.f;
            S.SwapDelay=S.ChangeTime=0;
        }else S.BeastId=Target-9;
        S.Clay=Case>=24;
        S.Anim=Case>=12&&Case<24;
        OceanLog::Inspect(S);
        S.Orbit=FRotator::NormalizeAxis(float(Case%12)*30.f+180.f);
        S.Elevation=Case<12?3.f:Case<24?24.f:56.f;
        if((Frame-20)%3==2&&(Case==2||Case==20||Case==32))
            Snapshot(FString::Printf(TEXT("Rig%02d-%02d"),Target,Case));
    }
    else if(QA==TEXT("chart")){
        // Show real menu states at the target display size without driving the OS cursor.
        // The same sequence also checks the controller labels on mouse-only workstations.
        if(Frame==1)UsingPad=FParse::Param(FCommandLine::Get(),TEXT("PadLegends"));
        if(Frame==68)Snapshot(TEXT("01-Port"));
        if(Frame==74)S.Cursor=3;
        if(Frame==88)ExitArmed=true;
        if(Frame==97)Snapshot(TEXT("02-Exit"));
        if(Frame==100){ExitArmed=false;Fitting=true;S.Cursor=0;}
        if(Frame==129)Snapshot(TEXT("03-Orders"));
        if(Frame==135)S.Cursor=1;
        if(Frame==160)Snapshot(TEXT("04-Target"));
        if(Frame==166)S.Cursor=5;
        if(Frame==190)Snapshot(TEXT("05-Launch"));
        if(Frame==196)Enter(EWatch::Hangar);
        if(Frame==221)Snapshot(TEXT("06-Hangar"));
        if(Frame==227){S.Anim=true;OceanLog::ShowEngine(S);}
        if(Frame==253)Snapshot(TEXT("07-Duct"));
        if(Frame==258){S.Engine.Prime=true;OceanLog::Bank(S,1);}
        if(Frame==304)Snapshot(TEXT("08-Thrust"));
        if(Frame==308){S.Gallery=1;S.Anim=false;OceanLog::Inspect(S);}
        if(Frame==333)Snapshot(TEXT("09-Creature"));
        if(Frame==337){Enter(EWatch::Title);Enter(EWatch::Options);S.Cursor=2;}
        if(Frame==361)Snapshot(TEXT("10-Motion"));
        if(Frame==366)S.Cursor=4;
        if(Frame==378)Snapshot(TEXT("11-Options"));
        if(Frame==384)Enter(EWatch::Sortie);
        if(Frame==478)Snapshot(TEXT("12-Intro"));
        if(Frame==484)Enter(EWatch::Battle);
        if(Frame==528)Snapshot(TEXT("13-Guard"));
        if(Frame==535)S.CameraMode=1;
        if(Frame==558)Snapshot(TEXT("14-Helm"));
        if(Frame==563)Enter(EWatch::Paused);
        if(Frame==581)Snapshot(TEXT("15-Defend"));
        if(Frame==585){S.Cursor=1;ManualPage=1;}
        if(Frame==593)Snapshot(TEXT("16-Offence"));
        if(Frame==598){S.Cursor=3;ManualPage=2;}
        if(Frame==606)Snapshot(TEXT("17-Views"));
        if(Frame==610){Enter(EWatch::Options);S.Cursor=7;}
        if(Frame==615)Snapshot(TEXT("17-Display"));
        if(Frame==618)S.Cursor=TideDeck::Settings.Size-1;
        if(Frame==624)Snapshot(TEXT("18-Save"));
        if(Frame==629){
            Enter(EWatch::Paused);Enter(EWatch::Battle);S.CameraMode=0;
            S.Health=48;S.Score=7540;S.Parries=4;S.Hits=23;S.Shell=71;S.FreshRecord=true;S.Elapsed=134;
            Enter(EWatch::Victory);
        }
        if(Frame==735)Snapshot(TEXT("19-Escape"));
        if(Frame==742){S.Shell=0;Enter(EWatch::Loss);S.Cursor=1;}
        if(Frame==840)Snapshot(TEXT("20-Loss"));
        if(Frame>850)FPlatformMisc::RequestExit(false);
    }
    else if(QA==TEXT("drydock")){
        if(Frame==6){Fitting=true;S.Cursor=0;}
        if(Frame==33)Snapshot(TEXT("01-Orders"));
        if(Frame==40)S.Cursor=1;
        if(Frame==62)Snapshot(TEXT("02-Threat"));
        if(Frame==68)Enter(EWatch::Hangar);
        if(Frame>=68){
            int32 Choice=(Frame-68)/54,Within=(Frame-68)%54;
            if(Choice>=6){FPlatformMisc::RequestExit(false);return;}
            if(Within==0){
                S.Gallery=Choice/3;
                if(Choice<3){S.FrameId=Choice;OceanLog::Mount(S);}
                else S.BeastId=Choice-3;
                S.Clay=false;S.Anim=false;S.Hidden=false;
                OceanLog::Inspect(S);
            }
            if(Within==22)Snapshot(FString::Printf(TEXT("%c0%d-front"),Choice<3?'M':'K',1+Choice%3));
            if(Within==25){S.Hidden=true;S.Orbit=Choice>=3?35:16;S.Elevation=6;}
            if(Within==36)Snapshot(FString::Printf(TEXT("%c0%d-aft"),Choice<3?'M':'K',1+Choice%3));
            if(Within==39){
                if(Choice<3){
                    OceanLog::ShowEngine(S);
                }else{S.Orbit=-122;S.Zoom*=.66f;S.Clay=true;}
            }
            if(Within==51)Snapshot(FString::Printf(TEXT("%c0%d-detail"),Choice<3?'M':'K',1+Choice%3));
        }
    }
    else if(QA==TEXT("instruments")){
        // Use the real presentation clock and weapon carriage. Leave a
        // quiet interval for folding. Do not save this test configuration.
        if(Frame==12){
            S.Reset(EWatch::Battle);
            S.Attack(ELeviathan::Recover,32.f);
            UsingPad=FParse::Param(FCommandLine::Get(),TEXT("PadLegends"));
        }
        if(Frame==44)Snapshot(TEXT("01-CastOff"));
        if(Frame==334)Snapshot(TEXT("02-Fold"));
        if(Frame==440)Snapshot(TEXT("03-Watch"));
        if(Frame==450)Input.Want=(S.Left+1)%3;
        if(Frame==466)Snapshot(TEXT("04-Slide"));
        if(Frame==507)Snapshot(TEXT("05-Deployed"));
        if(Frame==675)Snapshot(TEXT("06-Settled"));
        if(Frame==680)S.CameraMode=1;
        if(Frame==702)Snapshot(TEXT("07-Helm"));
        if(Frame==875)Snapshot(TEXT("08-Bridge"));
        if(Frame==884)S.Opt.DynamicHUD=false;
        if(Frame==906)Snapshot(TEXT("09-Full"));
        if(Frame>=917)FPlatformMisc::RequestExit(false);
    }
    else if(QA==TEXT("screen")){
        if(Frame==15){
            S.Reset(EWatch::Battle);
            S.CameraMode=3;
        }
        if(S.Page==EWatch::Battle){
            if(Frame==42)Snapshot(TEXT("01-Escorts"));
            if(Frame==46)S.Hidden=true;
            if(Frame==95)Snapshot(TEXT("02-Contact"));
            if(Frame==110){S.CameraMode=0;S.Hidden=false;}
            if(Frame==161)Snapshot(TEXT("03-Shoulder"));
            if(Frame==184)Fleet.Cycle(S);
            if(Frame==248)Snapshot(TEXT("04-Transfer"));
            if(Frame==262){S.CameraMode=1;}
            if(Frame==299)Snapshot(TEXT("05-Bridge"));
            if(Frame==332){S.CameraMode=3;Fleet.Cycle(S);S.Hidden=true;}
            if(Frame==395)Snapshot(TEXT("06-Squad"));
            if(Frame==408){S.Hidden=false;}
            if(Frame==486)Snapshot(TEXT("07-Cover"));
            if(Frame==514){S.CameraMode=0;S.Hidden=true;}
            if(Frame==560)Snapshot(TEXT("08-Fight"));
            if(Frame==568){S.CameraMode=3;S.Hidden=false;}
            if(Frame==720)Snapshot(TEXT("09-Rejoin"));
            Input=S.Autopilot(true);
        }
        if(Frame>=735)FPlatformMisc::RequestExit(false);
    }else if(QA==TEXT("survey")){
        if(Frame==5){S.Reset(EWatch::Battle);S.Hidden=true;S.Attack(ELeviathan::Recover,23);}
        Stage->Survey=FMath::Clamp(1+Frame/32,1,10);
        if(Frame%32==27)Snapshot(FString::Printf(TEXT("Port%02d"),Stage->Survey));
        if(Frame>=319)FPlatformMisc::RequestExit(false);
    }else if(QA==TEXT("pages")){
        switch(Frame){
        case 25:Enter(EWatch::Options);S.Cursor=4;break;
        case 41:Snapshot(TEXT("A-Settings"));break;
        case 51:Enter(EWatch::Sortie);break;
        case 133:Snapshot(TEXT("B-Intro"));break;
        case 147:S.Reset(EWatch::Battle);S.Health=48;S.Score=7540;S.Parries=4;S.Hits=23;S.Shell=71;S.FreshRecord=true;S.Elapsed=134;Enter(EWatch::Victory);break;
        case 251:Snapshot(TEXT("C-Report"));break;
        case 258:S.Shell=0;Enter(EWatch::Loss);break;
        case 354:Snapshot(TEXT("D-Ship"));break;
        default:break;
        }
        if(Frame>365)FPlatformMisc::RequestExit(false);
    }else if(QA==TEXT("front")){
        switch(Frame){
        case 88:Snapshot(TEXT("01-Bow"));break;
        case 96:Enter(EWatch::Hangar);break;
        case 130:Snapshot(TEXT("02-Model"));break;
        case 138:S.Orbit=31;S.Clay=true;break;
        case 169:Snapshot(TEXT("03-Back"));break;
        case 178:S.Reset(EWatch::Battle);break;
        case 221:Snapshot(TEXT("04-Canal"));break;
        case 227:S.CameraMode=1;break;
        case 252:Snapshot(TEXT("05-Helm"));break;
        case 261:Enter(EWatch::Paused);break;
        case 285:Snapshot(TEXT("06-Menu"));break;
        default:break;
        }
        if(Frame>296)FPlatformMisc::RequestExit(false);
    }else if(QA==TEXT("weapons")){
        if(Frame==24)Enter(EWatch::Hangar);
        if(Frame==41){Input.Want=1;S.Orbit=142;S.Zoom=123;}
        if(Frame==103)Snapshot(TEXT("A-Sword"));
        if(Frame==114){Input.Want=2;S.Orbit=123;}
        if(Frame==196)Snapshot(TEXT("B-Cannon"));
        if(Frame==207){S.Reset(EWatch::Battle);Input.Want=2;}
        if(Frame>251 && Frame<311)Input.Line=true;
        if(Frame==295)Snapshot(TEXT("C-Energize"));
        if(Frame==313)Snapshot(TEXT("D-Discharge"));
        if(Frame==324)Input.Want=1;
        if(Frame>381 && Frame<420)Input.Line=true;
        if(Frame==412)Snapshot(TEXT("E-Ready"));
        if(Frame==436)Snapshot(TEXT("F-Cut"));
        if(Frame==453)Snapshot(TEXT("G-Recover"));
        if(Frame==469)Input.Want=0;
        if(Frame>505)Input.Line=true;
        if(Frame==556)Snapshot(TEXT("H-Reel"));
        if(Frame==567){
            UE_LOG(LogTemp,Display,TEXT("TIDE weapons strikes %d %d shots %d latch %d HP %.1f boss %.1f"),S.Slashes,S.Salvos,S.Shots,S.Linked,S.Health,S.Boss);
            FPlatformMisc::RequestExit(false);
        }
    }else if(QA==TEXT("battle")||QA==TEXT("drift")){
        if(Frame==25)S.Reset(EWatch::Battle);
        if(S.Page==EWatch::Battle){
            Input=S.Autopilot(QA==TEXT("battle"));
            static const float At[]={.47f,3.45f,5.72f,7.8f,10.1f,13.4f,18.8f,23.f,31.f,39.f,53.f,71.f};
            if(NextShot<UE_ARRAY_COUNT(At)&&S.Elapsed>=At[NextShot]){
                ++NextShot;Snapshot(FString::Printf(TEXT("Shot%02d"),NextShot));
            }
        }
        if(S.Page==EWatch::Victory||S.Page==EWatch::Loss){
            if(!ExitArmed && S.PageTime>3.65f){
                Snapshot(TEXT("Results"));ExitArmed=true;
                UE_LOG(LogTemp,Display,TEXT("TIDE result %d time %.2f HP %.1f hull %.1f kills %d parries %d"),S.Goal,S.Elapsed,S.Health,S.Shell,S.Hits,S.Parries);
            }
            if(S.PageTime>4.42f)FPlatformMisc::RequestExit(false);
        }
        if(RealClock>211.f)FPlatformMisc::RequestExit(false);
    }else if(Frame>120){
        if(!ExitArmed){Snapshot(TEXT("Look"));ExitArmed=true;}
        if(Frame>138)FPlatformMisc::RequestExit(false);
    }
}
namespace HarbourQA {void Step(ATideMode& Game);}
void ATideMode::Tick(float DeltaSeconds)
{
    Super::Tick(DeltaSeconds);
    if(!PC||!Stage)return;
    Frame++;RealClock+=DeltaSeconds;
    DeltaAverage=FMath::Lerp(DeltaAverage,DeltaSeconds,.072f);
    const bool Proof=QA==TEXT("harbourproof");
    if(QA.IsEmpty()){FTideCommands Device;Device.Player=PC;ReadInput(Device);}
    else if(Proof){Input=FOrder();HarbourQA::Step(*this);}
    else {Input=FOrder();Assess(DeltaSeconds);}
    Stage->PreparePool(S);
    bool Active=S.Playing();
    Fleet.Update(S,QA.IsEmpty()?DeltaSeconds:(LineTape()||TrimTape()||PileTape())?1.f/120.f:(Proof||FullSpeed())?1.f/60.f:Screening()?1.f/30.f:1.f/48.f,Input);
    if(PileTape())PileLog();
    if(LineTape())LogLineTrial();
    if(Active && S.Page==EWatch::Victory && QA.IsEmpty())Preferences(true);
    Stage->Preparation=Fitting;Stage->ThreatView=Fitting&&S.Cursor==1;
    Stage->Refresh(S,S.Delta);
    Fleet.Draw(*Stage,S);
    if(Stage->InspectHulls&&((Proof&&(S.Page==EWatch::Paused||S.Page==EWatch::Options))||S.Page==EWatch::Battle||S.Page==EWatch::Loss||S.Page==EWatch::Victory))
        Stage->AuditHulls(S,Fleet,Frame);
    Stage->Refract(S);
    if(Sound)Sound->Update(S,Stage->Lens.At,Stage->Lens.Angles.RotateVector(FVector::RightVector),Stage->InCab,(LineTape()||TrimTape()||PileTape())?400:(Proof||FullSpeed())?800:Screening()?1600:1000);
    S.Cues.Reset();
}

void ATideMode::Rehearse()
{
    // One uninterrupted, deterministic controller tape. The player and target use the normal
    // combat simulation, camera and HUD throughout. No editing of health, positions or timers.
    if(Frame==62){S.Cursor=1;S.Emit(EBeat::Click,S.Pilot);}
    if(Frame==78)Enter(EWatch::Hangar);
    if(S.GalleryOpen()){
        Input.Right=Frame<175?-.69f:.88f;
        Input.Forward=0;
        if(Frame>102&&Frame<107)Input.Scroll=1;
        if(Frame==119)Input.Want=1;
        if(Frame==166)Input.Want=2;
        if(Frame>191&&Frame<196)Input.Scroll=-1;
        if(Frame==211)Enter(EWatch::Title);
    }
    if(Frame==229)Enter(EWatch::Sortie);
    if(S.Page==EWatch::Battle){
        const float T=S.Elapsed;
        Input=S.Autopilot(true);
        // Cycle the actual fitted tools. Make a short range run after the first rail shot.
        if(T<2.61f){
            Input=FOrder();Input.Want=2;
            Input.Line=T>.84f&&T<2.17f;
            Input.Forward=T>1.9f?.74f:.09f;
        }else if(T<6.64f){
            Input.Want=1;
            Input.Line=(T>=3.93f&&T<4.68f)||(T>=5.91f&&T<6.56f);
            Input.Charge=false;
            Input.Right=-.14f;
            Input.Forward=S.Range()>64?1.f:.02f;
        }else if(T<16.3f){
            Input.Want=0;
            if(T<9.18f){
                Input.Line=T>7.39f;
                Input.Anchor=T>7.84f;
            }
        }else if(T>=16.3f&&T<20.36f){
            Input.Want=2;
            Input.Line=(T>=17.17f&&T<18.34f)||(T>19.78f);
        }else if(T>=20.36f&&T<24.17f){
            Input.Want=1;
            Input.Line=(T>21.23f&&T<22.01f)||(T>23.41f&&T<24.07f);
            Input.Charge=false;
        }else Input.Want=0;
        const int Cam=(T>5.3f&&T<12.2f)||(T>17.32f&&T<20.3f)||(T>27.f&&T<32.7f)?1:(T>12.2f&&T<=17.32f)?2:0;
        if(Cam!=S.CameraMode){
            S.CameraMode=Cam;
            S.Emit(EBeat::Click,S.Pilot,.62f);
        }
    }
    if(S.Page==EWatch::Victory||S.Page==EWatch::Loss){
        if(S.PageTime>=5.71f&&DemoEnd==0)DemoEnd=Frame+3;
    }
    if(Frame%30==0 || (DemoEnd!=0&&DemoEnd==Frame+3)){
        UE_LOG(LogTemp,Display,TEXT("TIDE tape %d page %d c %d t %.2f d %.1f phase %d hp %.1f hull %.1f boss %.1f blade %d rail %d hammer %d linked %d parries %d"),
            Frame,int(S.Page),S.CameraMode,S.Elapsed,S.Range(),S.Phase,S.Health,S.Shell,S.Boss,S.Physics.SwordHits,S.Physics.RailHits,S.Physics.HammerHits,S.Physics.Line.Live,S.Parries);
    }
    if(DemoEnd==Frame||Frame>4350){FPlatformMisc::RequestExit(false);return;}
    if(QA==TEXT("demotape")||Frame%30==15)
        Snapshot(FString::Printf(TEXT("Frame%05d"),Frame));
}
