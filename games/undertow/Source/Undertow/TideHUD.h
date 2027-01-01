#pragma once
#include "CoreMinimal.h"
#include "GameFramework/HUD.h"
#include "TideDeck.h"
#include "TideHUD.generated.h"
class ATideMode;
UCLASS()
class UNDERTOW_API ATideHUD : public AHUD
{
    GENERATED_BODY()
public:
    virtual void DrawHUD() override;
    ATideMode* Run=nullptr;
    UPROPERTY(Transient) TObjectPtr<UTexture2D> Sheet;
    UPROPERTY(Transient) TObjectPtr<UTexture2D> Prints;
    TMap<uint32,FVector4f> Badges;
    TMap<uint32,FVector4f> Glyphs;
    TMap<uint32,FVector2f> Offsets;
    float Scale=1,OriginX=0,OriginY=0;
    float CursorY=0,DisplayedHealth=100,DisplayedBoss=1,DisplayedDrive=100,Snap=0;
    int32 Style=0;
    void LoadType();
    void LoadPrints();
    void Stamp(int32 Id,float X,float Y,float W,float H,FLinearColor C,float Angle=0);
    void Pool(float X,float Y,float W,float H,float Alpha);
    void Mark(float X,float Y,float Size,FLinearColor C);
    void Keytag(float X,float Y,const FString& Text,FLinearColor C,float Width=30,float H=24);
    float Serif(float X,float Y,float H,const FString& Text,FLinearColor C,float Align=0,float Space=0);
    void Gauge(float X,float Y);
    void Roster();
    void Squadron();
    TideDeck::FCombatGuides Guides;
    int32 LastQuarry=-1;
    void Armament();
    void OrderStrip();
    void DamageReport();
    void Hint();
    float Caption(float X,float Y,float H,const FString& Text,FLinearColor Color,float Align=0,float Space=0);
    void Rect(float X,float Y,float W,float H,FLinearColor C);
    void Fade(float X,float Y,float W,float H,FLinearColor C);
    void Line(float X,float Y,float U,float V,FLinearColor C,float Thick=1);
    void Circle(float X,float Y,float R,float Start,float End,FLinearColor C,float Thick=1);
    void Icon(float X,float Y,float Height,FLinearColor C,int32 Mode=0);
    void Title();
    void Options();
    void Hangar();
    void Readout();
    void Compass();
    void Results();
    void Intro();
};
