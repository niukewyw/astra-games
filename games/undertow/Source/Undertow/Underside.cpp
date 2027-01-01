#include "TideStage.h"
#include "Components/SceneCaptureComponent2D.h"
#include "Engine/TextureRenderTarget2D.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "GameFramework/PlayerController.h"
#include "Misc/CommandLine.h"

void FTideStage::BuildMirror(APlayerController* PC)
{
    Controller=PC;
    NoMirror=FParse::Param(FCommandLine::Get(),TEXT("NoSeaMirror"));
    if(NoMirror)return;
    // One low resolution, linear scene-colour view. It contains real moving
    // hulls, cranes and sky, never the water, camera glass, spray or cabin.
    Reflection=NewObject<USceneCaptureComponent2D>(Host);
    Reflection->SetupAttachment(Host->GetRootComponent());
    Reflection->SetMobility(EComponentMobility::Movable);
    Reflection->bCaptureEveryFrame=false;
    Reflection->bCaptureOnMovement=false;
    Reflection->bAlwaysPersistRenderingState=false;
    Reflection->CaptureSource=ESceneCaptureSource::SCS_SceneColorSceneDepth;
    Reflection->MaxViewDistanceOverride=248000.f;
    Reflection->FOVAngle=77.f;
    Reflection->LODDistanceFactor=2.7f;
    Reflection->ShowFlags.SetDynamicShadows(false);
    Reflection->ShowFlags.SetTranslucency(false);
    Reflection->ShowFlags.SetPostProcessing(false);
    Reflection->ShowFlags.SetTemporalAA(false);
    Reflection->ShowFlags.SetAmbientOcclusion(false);
    Reflection->ShowFlags.SetMotionBlur(false);
    Reflection->ShowFlags.SetScreenSpaceReflections(false);
    Reflection->ShowFlags.SetAntiAliasing(false);
    Reflection->ShowFlags.SetLensFlares(false);
    for(auto* Surface:{Ocean,FrontGlass,Sparks,Spray,Wake})Reflection->HideComponent(Surface);
    Host->AddInstanceComponent(Reflection);
    Reflection->RegisterComponent();
}

void FTideStage::Refract(const FSounding& S)
{
    if(!Reflection||S.GalleryOpen()||S.Opt.Quality==0){
        Sea->SetVectorParameterValue("Refraction",FLinearColor(0,0,0,0));
        return;
    }
    int32 W=0,H=0;
    Controller->GetViewportSize(W,H);
    if(H<=0||W<=0)return;
    const double Ratio=double(W)/H;
    const int32 DX=S.Opt.Quality==2?768:448;
    const int32 DY=FMath::Clamp(FMath::RoundToInt(DX/Ratio),150,960);
    auto* Target=Reflection->TextureTarget.Get();
    if(!Target||Target->SizeX!=DX||Target->SizeY!=DY){
        Target=NewObject<UTextureRenderTarget2D>(Host);
        Target->AddressX=Target->AddressY=TA_Clamp;
        Target->Filter=TF_Bilinear;
        Target->ClearColor=FLinearColor::Black;
        Target->InitCustomFormat(DX,DY,PF_FloatRGBA,true);
        Target->UpdateResourceImmediate(true);
        Reflection->TextureTarget=Target;
        Sea->SetTextureParameterValue("SeaMirror",Target);
        UE_LOG(LogTemp,Display,TEXT("TIDE real-time sea reflection %d x %d"),DX,DY);
        LastQuality=-1;
    }
    // SceneDepth in the alpha channel rejects objects between the virtual
    // camera and the water plane, including the submerged section of each leg.
    const FVector Pos(Lens.At.X,Lens.At.Y,-Lens.At.Z);
    const FRotator Mirrored(-Lens.Angles.Pitch,Lens.Angles.Yaw,-Lens.Angles.Roll);
    const bool Paused=S.Page==EWatch::Paused||(S.Page==EWatch::Options&&S.Back==EWatch::Paused);
    if(LastQuality!=S.Opt.Quality||!Paused){
        Reflection->FOVAngle=Lens.FOV;
        Reflection->SetWorldLocationAndRotation(Pos*100.,Mirrored);
        Reflection->CaptureSceneDeferred();
    }
    LastQuality=S.Opt.Quality;
    Sea->SetVectorParameterValue("Refraction",FLinearColor(1.f,float(1./DX),float(1./DY),0.f));
}
