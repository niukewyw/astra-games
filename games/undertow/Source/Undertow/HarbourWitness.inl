// Optional, game-thread-only observer. Included by ContactVision.inl so the
// shipping build can persist the same triangle tests without UE_LOG.
#include "TideMode.h"
#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Camera/PlayerCameraManager.h"
#include "GameFramework/PlayerController.h"
#include "HAL/IConsoleManager.h"
#include "HAL/PlatformMisc.h"
#include "Misc/CommandLine.h"
#include "Misc/FileHelper.h"
#include "SceneView.h"

struct FHarbourRunWitness
{
    FString Csv;
    FString Shot;
    int32 Quality=2;
    int32 LastFrame=-1,Seen=0,Errors=0;
    bool Written=false;
};

namespace HarbourQA
{
    constexpr int32 Lead=61;
    constexpr int32 Rescued=240, Menu=483, Lost=388, Won=410;
    constexpr int32 Length=Rescued+Menu+Lost+Won;

    struct FShot
    {
        int32 Reel=0,J=0;
        explicit FShot(int32 F)
        {
            J=F-Lead+1;
            if(J>Rescued){J-=Rescued;++Reel;
                if(J>Menu){J-=Menu;++Reel;
                    if(J>Lost){J-=Lost;++Reel;}
                }
            }
        }
        const TCHAR* Still()const
        {
            switch(Reel){
            case 0:
                switch(J){
                case 12:return TEXT("01-approach");
                case 47:return TEXT("02-delivered");
                case 80:return TEXT("03-broadside");
                case 161:return TEXT("04-after");
                }
                break;
            case 1:
                switch(J){
                case 456:return TEXT("05-sailing");
                case 459:return TEXT("06-paused");
                case 464:return TEXT("07-settings");
                case 471:return TEXT("08-return");
                case 482:return TEXT("09-resume");
                }
                break;
            case 2:
                switch(J){
                case 76:return TEXT("10-lock");
                case 97:return TEXT("11-loss");
                case 147:return TEXT("12-exterior");
                case 312:return TEXT("13-railings");
                case 378:return TEXT("14-finale");
                }
                break;
            case 3:
                switch(J){
                case 146:return TEXT("15-bridge");
                case 198:return TEXT("16-victory");
                case 247:return TEXT("17-reveal");
                case 360:return TEXT("18-orbit");
                case 405:return TEXT("19-home");
                }
                break;
            }
            return TEXT("");
        }
    };
    static void Quality(int32 Detail)
    {
        // The settings panel normally applies these only when storing the
        // user's preferences. Do not open or write a profile in this run.
        auto Apply=[](const TCHAR* Name,int32 Value){
            if(auto* CVar=IConsoleManager::Get().FindConsoleVariable(Name))CVar->Set(Value,ECVF_SetByCode);
        };
        Apply(TEXT("r.ScreenPercentage"),Detail==2?100:Detail?86:72);
        Apply(TEXT("r.ShadowQuality"),Detail==2?5:Detail?3:2);
        Apply(TEXT("r.SSR.Quality"),Detail==2?3:0);
    }

    static void Start(ATideMode& Game,int32 Reel,int32 Detail)
    {
        auto& S=Game.S;
        auto& Fleet=Game.Fleet;
        Fleet.Leave(S);
        S=MoveTemp(*MakeUnique<FSounding>());
        Fleet=MoveTemp(*MakeUnique<FTactical>());
        S.Opt.Quality=Detail;
        S.Region=S.FrameId=S.BeastId=Reel==0?0:Reel==1?2:1;
        S.Formation=Reel==1?2:0;
        S.Reset(EWatch::Battle);
        if(Reel==1){
            Fleet.Begin(S);
        }else{
            S.Locked=false;
            if(!Reel){
                // A short lead-in to transport safety. Saved is reached by
                // the hull integrator and never set by this input tape.
                S.Elapsed=86.f;S.Clock=S.Elapsed;S.Heading=40.f;
                S.Attack(ELeviathan::Recover,24.f);
                S.Left=S.Requested=0;
                S.Boat=FVector(-246.,22.+FMath::Sin(S.Elapsed*.06f)*8.,0.);
                const auto Bend=FMath::DegreesToRadians(5.7);
                const auto Track=(S.Broadside()*FMath::Cos(Bend)-S.Forward()*FMath::Sin(Bend))*156.4;
                S.Pilot=S.Boat-Track+FVector(-18.,-10.,0.);
                S.Foe=S.Pilot+S.Forward()*250.;S.FoeYaw=-140.f;
                S.Physics=FDynamics{};
                S.Physics.Initialize(S);
                S.Physics.HullYaw=180.f;
            }else{
                S.Pilot=FVector(-356.,86.,0.);
                S.Foe=FVector(60.,0.,0.);
                S.Heading=0.f;S.FoeYaw=180.f;
                S.Attack(ELeviathan::Recover,22.f);
                S.Physics.Initialize(S);
            }
        }
        S.CameraMode=Reel==3?1:4;
        S.Selected=0;
        S.Hidden=false;
        auto& Stage=*Game.Stage;
        Stage.SeaView=Stage.Survey=0;Stage.OnLaunch=false;
        // Scene resets are cuts. Do not reset history on a pause or an
        // options transition, including when the actual physics delta is 0.
        Stage.CameraRoute.Reset();
        Stage.TestedEye->Last=-10;
    }

    void Step(ATideMode& Game)
    {
        auto& Stage=*Game.Stage;
        if(!Stage.TestedEye)Stage.TestedEye=MakeShared<FTideEyeSample>();
        auto& Observer=Stage.TestedEye->HarbourRun;
        if(!Observer){
            Observer=MakeShared<FHarbourRunWitness>();
            FParse::Value(FCommandLine::Get(),TEXT("HarbourQuality="),Observer->Quality);
            Observer->Quality=FMath::Clamp(Observer->Quality,0,2);
            Quality(Observer->Quality);
            Stage.ReviewEye=true;Stage.InspectHulls=true;
            Observer->Csv.Reserve(570000);
            Observer->Csv=TEXT("frame,reel,j,level,region,mech,mode,state,pageTime,elapsed,dt,saved,shipX,shipY,shell,visible,cabin,cinema,reset,cut,near,glass,sweep,step,turn,poses,missing,pairs,crosses,shipFaces,bodies,triangles,shape,position,angle,actor,cache,view,rotation,fov,nearCm,width,height,screen,shadow,ssr,x,y,z,px,py,pz,yaw,pitch,roll,shot\n");
        }
        auto& Track=*Observer;
        if(Game.Frame<Lead)return;
        if(Game.Frame>=Lead+Length){
            if(!Track.Written){
                Track.Written=true;
                const bool Stored=FFileHelper::SaveStringToFile(Track.Csv,*(Game.QAPath/TEXT("Harbour.csv")),
                        FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
                const bool Valid=Stored&&Track.Seen==Length&&!Track.Errors;
                const FString Summary=FString::Printf(TEXT("HARBOUR_%s rows=%d expected=%d faults=%d quality=%d\n"),
                       Valid?TEXT("PASS"):TEXT("FAIL"),Track.Seen,Length,Track.Errors,Track.Quality);
                FFileHelper::SaveStringToFile(Summary,*(Game.QAPath/TEXT("Harbour.txt")),
                        FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
                UE_LOG(LogTemp,Display,TEXT("%s"),*Summary);
            }
            if(Game.Frame>=Lead+Length+5)FPlatformMisc::RequestExit(false);
            return;
        }
        const FShot Key(Game.Frame);
        if(Key.J==1)Start(Game,Key.Reel,Track.Quality);
        auto& S=Game.S;
        if(Key.Reel==1){
            if(S.Page==EWatch::Battle)Game.Input=S.Autopilot(true);
            if(Key.J==266)Game.Fleet.Cycle(S);
            switch(Key.J%69){
            case 43:Game.Enter(EWatch::Paused);break;
            case 48:Game.Enter(EWatch::Options);break;
            case 54:Game.Enter(EWatch::Paused);S.Cursor=1;break;
            case 62:Game.Enter(EWatch::Battle);break;
            }
        }else if(Key.Reel>=2){
            // Controlled state changes exercise the standard settling and
            // film branches. They are not evidence of an earned result.
            if(Key.Reel==2&&Key.J==79){
                S.Health=0.f;S.Change(EWatch::Loss);
            }
            if(Key.Reel==3&&Key.J==178){
                S.Boss=0.f;S.Attack(ELeviathan::Sunk,10.f);S.Change(EWatch::Victory);
            }
            Game.Input.Forward=1.f;Game.Input.Sprint=true;Game.Input.Dash=Key.J==1;
        }
        if(S.Page!=EWatch::Battle)Game.Input=FOrder();
        Track.Shot=Key.Still();
        if(!Track.Shot.IsEmpty())Game.Snapshot(Track.Shot);
    }

    struct FAssembly
    {
        int32 Parts=0,Triangles=0,Absent=0;
        uint32 Layout=2166136261u;
        double Error=0.,Angle=0.;
        void Mark(uint32 Number){Layout=(Layout^Number)*16777619u;}
        void Piece(const FBoneSet& Skin,FName Id,int32 Key,const FTransform* Target=nullptr)
        {
            auto* Node=Skin.Get(Id);
            auto* Section=Node?Node->GetProcMeshSection(0):nullptr;
            if(!Section||!Section->bSectionVisible||Section->ProcIndexBuffer.Num()<3||!Node->IsVisible()||Node->bHiddenInGame){
                ++Absent;return;
            }
            ++Parts;
            Triangles+=Section->ProcIndexBuffer.Num()/3;
            Mark(Key);Mark(Section->ProcVertexBuffer.Num());Mark(Section->ProcIndexBuffer.Num());
            if(Target){
                const auto& W=Node->GetComponentTransform();
                Error=FMath::Max(Error,FVector::Distance(W.GetLocation()*.01,Target->GetLocation()));
                Angle=FMath::Max(Angle,W.GetRotation().AngularDistance(Target->GetRotation()));
            }
        }
        void Read(const FTideStage& Stage,const FSounding& S)
        {
            if(!Carapace::Armour[S.FrameId]){++Absent;return;}
            const auto& P=S.Physics;
            const auto& Names=Carapace::Armour[S.FrameId]->Bones;
            if(!P.VisiblePrevious)++Absent;
            for(int32 I=0;I<Names.Num;++I)if(P.VisiblePrevious&(uint64(1)<<I))
                Piece(Stage.Rig,Names.Id[I],I,&P.LastDisplay[I]);
            Piece(Stage.Boat,TEXT("Ferry"),128);
            Piece(Stage.Boat,TEXT("Saloon"),129);
            Piece(Stage.Passenger,TEXT("Passenger"),130);
        }
    };
    static int32 Setting(const TCHAR* Key)
    {
        auto* Variable=IConsoleManager::Get().FindConsoleVariable(Key);
        return Variable?Variable->GetInt():-1;
    }
    static const TCHAR* Page(EWatch Which)
    {
        switch(Which){
        case EWatch::Battle:return TEXT("active");
        case EWatch::Paused:return TEXT("pause");
        case EWatch::Options:return TEXT("menu");
        case EWatch::Victory:return TEXT("victory");
        case EWatch::Loss:return TEXT("loss");
        default:return TEXT("other");
        }
    }

    // Called from the local HUD's PostRender path. The canvas holds the
    // final game-thread scene view for this player, not the offscreen sea.
    void Read(const ATideMode& Game,const FSceneView* View)
    {
        if(Game.Frame<Lead||Game.Frame>=Lead+Length||!Game.Stage||!Game.Stage->TestedEye)return;
        const auto& Stage=*Game.Stage;
        const auto& Tested=*Stage.TestedEye;
        if(!Tested.HarbourRun)return;
        auto& Log=*Tested.HarbourRun;
        if(Log.LastFrame==Game.Frame)return;
        Log.LastFrame=Game.Frame;
        if(!View||!Stage.Eye||!Game.PC||!Game.PC->PlayerCameraManager){++Log.Errors;return;}
        const auto& S=Game.S;
        const auto& V=Stage.Lens;
        const auto& POV=Game.PC->PlayerCameraManager->GetCameraCacheView();
        const auto Rotation=V.Angles.Quaternion();
        const auto Miss=[&](FVector Location){return FVector::Distance(Location*.01,V.At);};
        const double Actor=Miss(Stage.Eye->GetActorLocation());
        const double Cache=Miss(POV.Location);
        const double Actual=FMath::Max(Miss(View->ViewLocation),Miss(View->ViewMatrices.GetViewOrigin()));
        const double Angle=FMath::Max(Rotation.AngularDistance(View->ViewRotation.Quaternion()),
                       Rotation.AngularDistance(POV.Rotation.Quaternion()));
        const double FOV=FMath::Max(FMath::Abs(double(POV.FOV)-V.FOV),FMath::Abs(double(View->FOV)-V.FOV));
        const auto& P=Tested.Proof;
        FAssembly A;A.Read(Stage,S);
        const bool Visible=Stage.Boat.Frame&&Stage.Boat.Frame->IsVisible()&&!Stage.Boat.Frame->bHiddenInGame;
        const FShot Key(Game.Frame);
        const bool Closing=(S.Page==EWatch::Loss||S.Page==EWatch::Victory)&&S.PageTime>1.12f;
        const int32 Width=View->UnscaledViewRect.Width(),Height=View->UnscaledViewRect.Height();
        if(P.Frame!=Game.Frame||Tested.Last!=Game.Frame||P.Missing||P.Near||P.Glass||P.Transit||
           P.Crossed||!Visible||!P.Pairs||A.Absent||A.Error>.001||A.Angle>.0001||P.BadPose||
           Actor>.001||Cache>.001||Actual>.001||Angle>.0001||FOV>.01||Width<1||Height<1)++Log.Errors;
        auto& Csv=Log.Csv;
        Csv.Appendf(TEXT("%d,%d,%d,%d,%d,%d,%d,%s,%.7f,%.7f,%.8f,%d,%.7f,%.7f,%.3f,"),
            Game.Frame,Key.Reel,Key.J,Log.Quality,S.Region,S.FrameId,S.CameraMode,Page(S.Page),
            S.PageTime,S.Elapsed,S.Delta,int32(S.Saved),S.Boat.X,S.Boat.Y,S.Shell);
        Csv.Appendf(TEXT("%d,%d,%d,%d,%d,%d,%d,%d,%.7f,%.7f,%d,%d,%d,%d,%d,%d,%d,%u,"),
            int32(Visible),int32(Stage.InCab),int32(Closing),P.Fresh,int32(View->bCameraCut),P.Near,
            P.Glass,P.Transit,P.Step,P.Turn,P.Poses,P.Missing+A.Absent,P.Pairs,P.Crossed,P.Boat,A.Parts,A.Triangles,A.Layout);
        Csv.Appendf(TEXT("%.8f,%.8f,%.8f,%.8f,%.8f,%.9f,%.7f,%.6f,%d,%d,%d,%d,%d,"),
            A.Error,A.Angle,Actor,Cache,Actual,Angle,FOV,View->NearClippingDistance,Width,Height,
            Setting(TEXT("r.ScreenPercentage")),Setting(TEXT("r.ShadowQuality")),Setting(TEXT("r.SSR.Quality")));
        Csv.Appendf(TEXT("%.8f,%.8f,%.8f,%.8f,%.8f,%.8f,%.8f,%.8f,%.8f,%s\n"),
            V.At.X,V.At.Y,V.At.Z,S.Pilot.X,S.Pilot.Y,S.Pilot.Z,V.Angles.Yaw,V.Angles.Pitch,V.Angles.Roll,*Log.Shot);
        ++Log.Seen;
    }
}
