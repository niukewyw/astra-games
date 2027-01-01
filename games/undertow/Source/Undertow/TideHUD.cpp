#include "TideHUD.h"
#include "TideManifest.h"
#include "TideDeck.h"
#include "TideMode.h"
#include "TideStage.h"
#include "Engine/Canvas.h"
#include "SceneView.h"
#include "Engine/Texture2D.h"
#include "Engine/World.h"
#include "Kismet/GameplayStatics.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"

namespace TideInk
{
    const FLinearColor White(.92f,.97f,1.f,1), Pearl(.62f,.734f,.81f,1.f), Grey(.37f,.5f,.61f,1.f);
    const FLinearColor Signal(1,.171f,.093f,1), Bone(1,.883f,.656f,1), Blue(.26f,.783f,1.f,1);
    const FLinearColor Lead(.009f,.015f,.026f,.88f), Shade(.001f,.003f,.008f,.83f);
    FLinearColor Dim(FLinearColor Color,float Amount){Color.A*=FMath::Clamp(Amount,0.f,1.f);return Color;}
    FString Level(int32 D){return D==0?TEXT("近海"):D==1?TEXT("深海"):TEXT("风暴");}
}
void ATideHUD::LoadType()
{
    TArray<uint8> Bytes;
    if(!FFileHelper::LoadFileToArray(Bytes,*(FPaths::ProjectContentDir()/TEXT("Payload/hud.utg")))||Bytes.Num()<16)return;
    uint32 Hdr[4];FMemory::Memcpy(Hdr,Bytes.GetData(),16);
    int32 W=Hdr[0],H=Hdr[1],N=Hdr[2];
    if(W<=0||H<=0||W>4096||H>4096||N<1||N>16000||Bytes.Num()!=16+28*N+W*H)return;
    int32 Off=16;
    for(int32 I=0;I<N;++I){
        uint32 C=0;float V[6];
        FMemory::Memcpy(&C,Bytes.GetData()+Off,4);FMemory::Memcpy(V,Bytes.GetData()+Off+4,24);Off+=28;
        Glyphs.Add(C,FVector4f(V[0],V[1],V[2],V[3]));
        Offsets.Add(C,FVector2f(V[4],V[5]));
    }
    TArray64<uint8> RGBA;
    RGBA.SetNumUninitialized(W*H*4);
    for(int32 I=0;I<W*H;++I){
        RGBA[I*4]=RGBA[I*4+1]=RGBA[I*4+2]=255;
        RGBA[I*4+3]=Bytes[Off+I];
    }
    Sheet=UTexture2D::CreateTransient(W,H,PF_B8G8R8A8,NAME_None,RGBA);
    Sheet->SRGB=false;
    Sheet->Filter=TF_Bilinear;
    Sheet->NeverStream=true;
    Sheet->UpdateResource();
    UE_LOG(LogTemp,Display,TEXT("TIDE glyphs %d ready"),N);
}
float ATideHUD::Caption(float X,float Y,float H,const FString& Text,FLinearColor Color,float Align,float Space)
{
    if(!Sheet||Color.A<.005f)return 0;
    uint32 Offset=(Style>0?Style:H*Scale<=19?1:H*Scale<=26?2:H*Scale<=39?3:0)*65536;
    float Z=H/(Offset==65536?17.f:Offset==131072?23.f:Offset==196608?30.f:Offset==262144?32.f:Offset==327680?58.f:76.f);
    float Width=0;
    for(const TCHAR Ch:Text)Width+=Offsets.FindRef(uint32(Ch)+Offset).X*Z+Space;
    X-=Width*Align;
    const float W=Sheet->GetSizeX(),A=Sheet->GetSizeY();
    for(const TCHAR Ch:Text){
        auto* G=Glyphs.Find(uint32(Ch)+Offset);
        if(!G)continue;
        const auto Delta=Offsets.FindRef(uint32(Ch)+Offset);
        if(Ch!=' '){
            float PX=X*Scale+OriginX,PY=(Y+.865f*H+Delta.Y*Z)*Scale+OriginY;
            DrawTexture(Sheet,FMath::RoundToFloat(PX),FMath::RoundToFloat(PY),G->Z*Z*Scale,G->W*Z*Scale,G->X/W,G->Y/A,G->Z/W,G->W/A,Color,BLEND_Translucent);
        }
        X+=Delta.X*Z+Space;
    }
    return Width;
}
void ATideHUD::Rect(float X,float Y,float W,float H,FLinearColor C)
{
    if(W>0&&H>0&&C.A>.002f)DrawRect(C,OriginX+Scale*X,OriginY+Scale*Y,Scale*W,Scale*H);
}
void ATideHUD::Fade(float X,float Y,float W,float H,FLinearColor C)
{
    if(!Sheet)return;
    DrawTexture(Sheet,OriginX+X*Scale,OriginY+Y*Scale,W*Scale,H*Scale,.5f/Sheet->GetSizeX(),1-14.f/Sheet->GetSizeY(),511.f/Sheet->GetSizeX(),.0003f,C,BLEND_Translucent);
}
void ATideHUD::Line(float X,float Y,float U,float V,FLinearColor C,float Thick)
{
    DrawLine(OriginX+Scale*X,OriginY+Scale*Y,OriginX+Scale*U,OriginY+Scale*V,C,Thick*Scale);
}
void ATideHUD::Circle(float X,float Y,float R,float Start,float End,FLinearColor C,float Thick)
{
    int32 Count=FMath::Clamp(FMath::CeilToInt(FMath::Abs(End-Start)*R/2.4f),5,128);
    float U=X+R*FMath::Cos(Start),V=Y+R*FMath::Sin(Start);
    for(int32 I=1;I<=Count;I++){
        float A=FMath::Lerp(Start,End,float(I)/Count);
        float P=X+R*FMath::Cos(A),Q=Y+R*FMath::Sin(A);
        Line(U,V,P,Q,C,Thick);U=P;V=Q;
    }
}
void ATideHUD::Icon(float X,float Y,float Height,FLinearColor C,int32 Mode)
{
    float L=Height*.5f;
    if(Mode==0){
        for(int32 I=-1;I<=1;++I){
            float A=X+I*L*.58f;
            Line(A-L*.24f,Y-L*.46f,A+L*.16f,Y-L*.86f,C,L*.175f);
            Line(A+L*.16f,Y-L*.86f,A+L*.16f,Y+L*.42f,C,L*.175f);
            Line(A+L*.16f,Y+L*.42f,A-L*.24f,Y+L*.82f,C,L*.175f);
        }
    }else if(Mode==1){
        Line(X-L,Y-L*.36f,X-L*.59f,Y+L*.4f,C,2);
        Line(X+L,Y-L*.36f,X+L*.59f,Y+L*.4f,C,2);
        Line(X-L,Y-L*.36f,X+L,Y-L*.36f,C,2);
        Line(X-L*.59f,Y+L*.4f,X+L*.59f,Y+L*.4f,C,2);
        Rect(X-.51f*L,Y-.82f*L,L,.44f*L,C);
    }else{
        Line(X-L,Y,X,Y+L*.55f,C,2);Line(X+L,Y,X,Y+L*.55f,C,2);
    }
}
namespace HarbourQA {void Read(const ATideMode& Game,const FSceneView* View);}
void ATideHUD::DrawHUD()
{
    Super::DrawHUD();
    if(!Canvas||!GetWorld())return;
    if(!Run)Run=Cast<ATideMode>(UGameplayStatics::GetGameMode(GetWorld()));
    if(Run&&Run->QA==TEXT("harbourproof"))HarbourQA::Read(*Run,Canvas->SceneView);
    if(!Run||Run->S.Hidden)return;
    if(!Sheet)LoadType();
    if(!Prints)LoadPrints();
    Scale=FMath::Min(Canvas->SizeX/1600.f,Canvas->SizeY/900.f);
    OriginX=(Canvas->SizeX-1600*Scale)*.5f;OriginY=(Canvas->SizeY-900*Scale)*.5f;
    if(Run->QA==TEXT("framing")&&Run->S.GalleryOpen()&&Run->Frame>=20&&Run->Frame<1316&&
            (Run->Frame-20)%3==2&&Run->Stage&&Canvas->SceneView){
        // Validate the final scene projection vertex by vertex. Do not
        // reuse the cells or the camera fit calculation as the oracle.
        const auto& Set=Run->S.Gallery==0?Run->Stage->Rig:Run->Stage->Ray;
        const auto& Mat=Canvas->SceneView->ViewMatrices.GetWorldToClip();
        double X0=1.e9,X1=-1.e9,Y0=1.e9,Y1=-1.e9;
        int32 Count=0,Behind=0;
        double Lowest=1.e12,Soles[2]={1.e12,1.e12};
        FName LowPart;
        for(auto& Link:Set.Links){
            auto* Part=Link.Value;
            if(!Part||!Part->IsVisible()||Part->bHiddenInGame)continue;
            const auto* Source=Part->GetProcMeshSection(0);
            if(!Source)continue;
            const int32 Sole=Link.Key=="FootP"?0:Link.Key=="FootS"?1:-1;
            const auto Product=Part->GetComponentTransform().ToMatrixWithScale()*Mat;
            for(const auto& M:Source->ProcVertexBuffer){
                const double Height=Part->GetComponentTransform().TransformPosition(M.Position).Z;
                if(Height<Lowest){Lowest=Height;LowPart=Link.Key;}
                if(Sole>=0)Soles[Sole]=FMath::Min(Soles[Sole],Height);
                const auto P=Product.TransformFVector4(FVector4(M.Position,1.));
                if(P.W<=.0001){++Behind;continue;}
                const auto X=(.5*Canvas->SizeX*(1.+P.X/P.W)-OriginX)/Scale;
                const auto Y=(.5*Canvas->SizeY*(1.-P.Y/P.W)-OriginY)/Scale;
                X0=FMath::Min(X0,X);X1=FMath::Max(X1,X);
                Y0=FMath::Min(Y0,Y);Y1=FMath::Max(Y1,Y);
                ++Count;
            }
        }
        UE_LOG(LogTemp,Display,TEXT("TIDE fit view=%d points=%d clipped=%d bounds=%.4f,%.4f,%.4f,%.4f"),
            (Run->Frame-20)/3,Count,Behind,X0,Y0,X1,Y1);
        UE_LOG(LogTemp,Display,TEXT("TIDE feet view=%d low=%s gap=%.4f cm"),
            (Run->Frame-20)/3,*LowPart.ToString(),Lowest-Run->Stage->Plinth->GetComponentLocation().Z);
        if(Run->S.Gallery==0){
            const double Plane=Run->Stage->Plinth->GetComponentLocation().Z;
            UE_LOG(LogTemp,Display,TEXT("TIDE support view=%d port=%.4f starboard=%.4f cm"),
                (Run->Frame-20)/3,Soles[0]-Plane,Soles[1]-Plane);
        }
    }
    switch(Run->S.Page){
    case EWatch::Title: if(Run->Fitting)Roster();else Title();break;
    case EWatch::Options:case EWatch::Paused:Options();break;
    case EWatch::Hangar:Hangar();break;
    case EWatch::Sortie:Intro();break;
    case EWatch::Battle:Readout();break;
    default:Results();break;
    }
}

void ATideHUD::LoadPrints()
{
    TArray<uint8> Bytes;
    if(!FFileHelper::LoadFileToArray(Bytes,*(FPaths::ProjectContentDir()/TEXT("Payload/prints.utg")))||Bytes.Num()<16)return;
    uint32 Head[4];FMemory::Memcpy(Head,Bytes.GetData(),16);
    int32 W=Head[0],H=Head[1],N=Head[2];
    if(W<=0||H<=0||W>4096||H>4096||N<1||N>200||Bytes.Num()!=16+20*N+W*H)return;
    int32 Off=16;
    for(int32 I=0;I<N;++I){
        uint32 V[5];FMemory::Memcpy(V,Bytes.GetData()+Off,20);
        Badges.Add(V[0],FVector4f(V[1],V[2],V[3],V[4]));Off+=20;
    }
    TArray64<uint8> RGBA;
    RGBA.SetNumUninitialized(W*H*4);
    for(int32 I=0;I<W*H;++I){
        RGBA[I*4]=RGBA[I*4+1]=RGBA[I*4+2]=255;
        RGBA[I*4+3]=Bytes[Off+I];
    }
    Prints=UTexture2D::CreateTransient(W,H,PF_B8G8R8A8,NAME_None,RGBA);
    Prints->SRGB=false;Prints->Filter=TF_Bilinear;Prints->NeverStream=true;Prints->UpdateResource();
    UE_LOG(LogTemp,Display,TEXT("TIDE engravings %d ready"),N);
}
void ATideHUD::Stamp(int32 Id,float X,float Y,float W,float H,FLinearColor C,float Angle)
{
    auto* B=Badges.Find(Id);
    if(!B||!Prints||C.A<.003f||W<.01f||H<.01f)return;
    float U=1.f/Prints->GetSizeX(),V=1.f/Prints->GetSizeY();
    DrawTexture(Prints,OriginX+X*Scale,OriginY+Y*Scale,W*Scale,H*Scale,B->X*U,B->Y*V,B->Z*U,B->W*V,C,BLEND_Translucent,1,false,Angle,FVector2D(.5,.5));
}
float ATideHUD::Serif(float X,float Y,float H,const FString& Text,FLinearColor C,float Align,float Space)
{
    Style=H>=43&&Text.IsNumeric()?5:4;
    const float W=Caption(X,Y,H,Text,C,Align,Space);
    Style=0;return W;
}
void ATideHUD::Pool(float X,float Y,float W,float H,float Alpha)
{
    Stamp(11,X-W*.5f,Y-H*.5f,W,H,FLinearColor(.0008f,.0041f,.012f,Alpha));
}
void ATideHUD::Mark(float X,float Y,float Size,FLinearColor C)
{
    Stamp(9,X-Size*.5f,Y-Size*.5f,Size,Size,C);
}
void ATideHUD::Keytag(float X,float Y,const FString& Text,FLinearColor C,float Width,float H)
{
    Stamp(Width>59?20:12,X-Width/2,Y-H/2,Width,H,C);
    Caption(X,Y-H*.352f,H*.65f,Text,C,.5f);
}
namespace TideCards
{
    using namespace TideInk;
    const FLinearColor Milk(.962f,.93f,.846f), Steel(.555f,.701f,.785f), Ice(.426f,.816f,.973f);
    const FLinearColor Navy(.0031f,.0097f,.017f), Type(.005f,.016f,.026f);
    const FLinearColor Amber(1.f,.565f,.184f), Rust(1.f,.197f,.103f);
    float Left(const ATideHUD& H){return -H.OriginX/H.Scale;}
    float Top(const ATideHUD& H){return -H.OriginY/H.Scale;}
    float Width(const ATideHUD& H){return 1600-Left(H)*2.f;}
    float Height(const ATideHUD& H){return 900-Top(H)*2.f;}
    // A feathered light falloff continues beyond the safe area on wide displays.
    void Scrim(ATideHUD& H,float Cover=910,float Alpha=.94f)
    {
        H.Rect(Left(H),Top(H),190-Left(H),Height(H),Dim(Navy,Alpha));
        H.Fade(190,Top(H),Cover-190,Height(H),Dim(Navy,Alpha));
    }
    void Rail(ATideHUD& H,float X,float Y,float W,FLinearColor C,float Opacity=1.f)
    {
        H.Line(X,Y,X+W-14,Y,Dim(C,Opacity*.5f),1.15f);
        H.Line(X+W-14,Y,X+W,Y-14,Dim(C,Opacity*.79f),1.24f);
    }
    void Arrow(ATideHUD& H,float X,float Y,int Dir,FLinearColor Ink,float Size=7.f)
    {
        H.Line(X-Dir*Size*.44f,Y-Size,X+Dir*Size*.44f,Y,Ink,2.15f);
        H.Line(X+Dir*Size*.44f,Y,X-Dir*Size*.44f,Y+Size,Ink,2.15f);
    }
    void Focus(ATideHUD& H,float X,float Y,float W,float Half,FLinearColor Paint,float A=1.f)
    {
        // The repeated chamfer follows the three vanes in the fleet crest.
        const auto C=Dim(Paint,A);
        H.Rect(X,Y-Half,W-14,Half*2,C);
        H.Rect(X+W-14,Y-Half+14,14,2*Half-14,C);
        for(int32 J=0;J<14;++J)H.Rect(X+W-14,Y-Half+J,J+1,1,C);
        H.Rect(X-8,Y-Half,4,Half*2,Dim(Ice,A));
    }
    void Button(ATideHUD& H,const TideDeck::FList& List,int32 I,const FString& Name,float Size=27.f,float Alpha=1.f)
    {
        const auto& M=*H.Run;
        const bool Chosen=I==M.S.Cursor;
        const float X=List.Left,Y=List.Y(I),W=List.Right-X;
        if(Chosen){
            Focus(H,X,Y,W,List.Half-1,Milk,Alpha);
            Arrow(H,List.Right-35,Y,+1,Dim(Type,Alpha),8);
        }else H.Line(X,Y+List.Half,List.Right,Y+List.Half,Dim(Steel,.27f*Alpha));
        H.Caption(X+30,Y-.57f*Size,Size,Name,Dim(Chosen?Type:White,Alpha),0,3.2f);
    }
    void Legend(ATideHUD& H,float X,float Y,const FString& Key,const FString& Name,
                float W=56,FLinearColor C=White,float Size=19)
    {
        H.Keytag(X+W*.5f,Y,Key,C,W,29);
        H.Caption(X+W+13,Y-Size*.566f,Size,Name,C,0,.62f);
    }
    void Keel(ATideHUD& H,float A=1.f)
    {
        H.Rect(Left(H),818,Width(H),82-Top(H),Dim(Navy,.89f*A));
        H.Line(Left(H),818,1600-Left(H),818,Dim(Steel,.28f*A));
    }
    void Guide(ATideHUD& H,const FString& Main,const FString& Detail)
    {
        H.Mark(104,91,43,Milk);
        H.Line(152,117,169,66,Dim(Steel,.9f),1.8f);
        H.Caption(196,62,41,Main,White,0,4.2f);
        H.Caption(198,124,17,Detail,Steel,0,1.f);
    }
    void Confirm(ATideHUD& H,float X,const TCHAR* Label=TEXT("确认"),FLinearColor C=White)
    {
        const bool Pad=H.Run->UsingPad;
        Legend(H,X,857,Pad?TEXT("A"):TEXT("ENTER"),Label,Pad?34.f:81.f,C);
    }
    void Return(ATideHUD& H,float X,const TCHAR* Label=TEXT("返回"),FLinearColor C=White)
    {
        const bool Pad=H.Run->UsingPad;
        Legend(H,X,857,Pad?TEXT("B"):TEXT("ESC"),Label,Pad?34.f:62.f,C);
    }
    void Choice(ATideHUD& H,float X,float Y,float W,const FString& Label,bool Picked)
    {
        const auto C=Picked?Type:White;
        const auto GuideInk=Picked?Type:Steel;
        Arrow(H,X-W*.5f,Y,-1,GuideInk);
        Arrow(H,X+W*.5f,Y,+1,GuideInk);
        H.Caption(X,Y-13,23,Label,C,.5f,.9f);
    }
    FString Number(bool Monster,int32 ID)
    {
        return FString::Printf(TEXT("%s-0%d"),Monster?TEXT("K"):TEXT("M"),ID+1);
    }
    void Readiness(ATideHUD& H,bool Beast=false)
    {
        const auto& S=H.Run->S;
        const int32 Id=Beast?S.BeastId:S.FrameId;
        H.Pool(1390,752,840,282,.94f);
        H.Caption(1520,689,19,Number(Beast,Id),Ice,1,1.7f);
        H.Caption(1522,718,40,Beast?OceanLog::Monster(Id):OceanLog::Frame(Id),White,1,4.f);
        H.Caption(1520,775,18,Beast?OceanLog::Family(Id):OceanLog::Class(Id),White,1,.88f);
    }
    void Bars(ATideHUD& H,float X,float Y,float W,int N,int Max,FLinearColor C)
    {
        const float Step=W/float(Max);
        for(int32 J=0;J<Max;++J)
            H.Rect(X+J*Step,Y-4,Step-3,8,J<N?C:Dim(C,.22f));
    }
}


void ATideHUD::Title()
{
    using namespace TideCards;
    const auto& S=Run->S;
    const float T=S.PageTime,Fly=FMath::SmoothStep(.01f,.68f,T);
    const bool Pad=Run->UsingPad;
    Scrim(*this,890,.84f);
    const float X=42.f-22.f*(1-Fly);
    Stamp(1,X+3,86,637,155,Dim(Navy,Fly*.58f));
    Stamp(1,X,83,637,155,Dim(White,Fly));
    Stamp(2,89,233,513,40,Dim(White,Fly));
    const TCHAR* Names[]={TEXT("出动"),TEXT("机库"),TEXT("设置"),TEXT("退出")};
    const auto& Menu=TideDeck::Port;
    for(int32 I=0;I<4;++I)
        Button(*this,Menu,I,Names[I],29,FMath::SmoothStep(.08f+I*.045f,.45f+I*.045f,T));
    const float Y=683.f;
    Caption(85,Y,19,OceanLog::Water(S.Region),Ice,0,2);
    const FString Brief=OceanLog::Chapter(S.Region);
    Caption(84,Y+31,28,Brief,Milk,0,2.15f);
    if(S.Opt.Best>0)
        Caption(85,Y+82,17,FString::Printf(TEXT("最高评分   %05d      护送成功   %d"),S.Opt.Best,S.Opt.Survived),Steel,0,1.2f);
    Readiness(*this);
    Pool(1388,62,835,184,.78f);
    const float Wind=OceanState::SeaWind(S.Clock);
    const float Sea=OceanState::SignificantHeight(S);
    for(int32 I=0;I<2;++I){
        const float A=I?1355.f:1139.f;
        if(!I){
            Line(A+1,52,A+21,52,Milk,1.55f);
            Line(A+4,58,A+24,58,Milk,1.55f);
            Line(A-4,64,A+16,64,Milk,1.55f);
            Circle(A+21,48,4,-.92f*PI,.5f*PI,Milk,1.55f);
        }else{
            for(int32 J=0;J<2;++J)for(int32 K=0;K<16;++K)
                Line(A+K*1.6f,54+J*7+2*FMath::Sin(.68f*K),
                     A+(K+1)*1.6f,54+J*7+2*FMath::Sin(.68f*(K+1)),Milk,1.55f);
        }
        Caption(A+39,47,18,I?FString::Printf(TEXT("浪高  %.1f m"),Sea):FString::Printf(TEXT("风速  %.1f m/s"),Wind),White,0,.56f);
    }
    Line(1330,47,1330,70,Dim(Steel,.8f));
    Keel(*this);
    Confirm(*this,84);
    Legend(*this,269,857,Pad?TEXT("↑ ↓"):TEXT("W S"),TEXT("选择"),60,Steel);
    Legend(*this,462,857,Pad?TEXT("← →"):TEXT("A D"),TEXT("海况"),60,Steel);
    Choice(*this,TideDeck::SeaCentre,856,112,Level(S.Opt.Level),false);
    if(Run->ExitArmed){
        Rect(Left(*this),Top(*this),Width(*this),Height(*this),Dim(Navy,.9f));
        Mark(800,329,48,Amber);
        Caption(800,388,36,TEXT("退出游戏？"),White,.5f,3);
        for(int32 I=0;I<2;++I){
            const float U=I?813:553;
            const bool Hover=Run->Hover==10+I;
            Rect(U,483,234,61,Hover?Milk:Dim(Steel,.14f));
            const auto C=Hover?Type:White;
            Legend(*this,U+36,514,I?(Pad?TEXT("B"):TEXT("ESC")):(Pad?TEXT("A"):TEXT("ENTER")),I?TEXT("返回"):TEXT("退出"),81,C,21);
        }
    }
    if(T<.47f)Rect(Left(*this),Top(*this),Width(*this),Height(*this),FLinearColor(0,0,0,1-FMath::SmoothStep(0.f,.47f,T)));
}

void ATideHUD::Hangar()
{
    using namespace TideCards;
    const auto& S=Run->S;
    const bool Beast=S.Gallery!=0,Pad=Run->UsingPad,Engine=S.EngineView;
    const int32 Id=Beast?S.BeastId:S.FrameId;
    const auto Over=[&](int32 Button){return !Pad&&Run->Hover==Button;};
    auto Track=[&](int32 Button,float X,float Y,float Width,float Height){
        if(!Over(Button))return;
        Rect(X,Y-Height*.5f,Width,Height,Dim(Ice,.143f));
        Rect(X,Y-Height*.5f,3,Height,Ice);
    };
    const float X=74.f;
    Pool(176,84,930,506,.79f);
    Pool(204,713,883,515,.86f);
    Mark(90,68,34,Milk);
    Caption(128,51,27,Engine?TEXT("动力舱"):Beast?TEXT("巨兽档案"):TEXT("机库"),White,0,3.4f);
    Track(TideDeck::SwapBay,60,126,225,44);
    if(!Beast)Track(TideDeck::Motor,60,175,225,44);
    Legend(*this,X,126,Pad?TEXT("RB"):TEXT("TAB"),Beast?TEXT("查看机甲"):TEXT("查看巨兽"),62,Steel,18);
    if(!Beast)Legend(*this,X,175,Pad?TEXT("LB"):TEXT("T"),Engine?TEXT("返回机库"):TEXT("查看动力舱"),62,Steel,18);
    const float TopLine=591.f;
    Caption(X,TopLine,20,Number(Beast,Id),Ice,0,2);
    for(int32 I=0;I<3;++I)Rect(X+96+I*31,TopLine+10,25,3,I==Id?Milk:Dim(Steel,.36f));
    Caption(X-1,TopLine+37,51,Beast?OceanLog::Monster(Id):OceanLog::Frame(Id),White,0,6);
    Caption(X+1,TopLine+110,18,Beast?OceanLog::Family(Id):OceanLog::Class(Id),White,0,.55f);
    // Keep previous and next on separate keys with independent hit areas.
    for(int I=0;I<2;++I){
        const int Code=I?TideDeck::Following:TideDeck::Previous;
        const float At=X+17.f+I*52.f;
        if(Over(Code))Rect(At-22,751,44,40,Dim(Ice,.2f));
        Keytag(At,771,I?TEXT("→"):TEXT("←"),Over(Code)?Ice:White,39,29);
    }
    Caption(X+112,760,19,Beast?TEXT("切换巨兽"):TEXT("切换机体"),White,0,.62f);
    if(Engine){
        const float Limit=FDuctDrive::Redline(Id);
        const float U=1188.f;
        Pool(1447,126,994,529,.91f);
        Caption(U,49,21,TEXT("转子监测"),White,0,2);
        Caption(1527,50,18,S.Anim?(S.Engine.Prime?TEXT("满载试车"):TEXT("空载运转")):TEXT("已停止"),S.Engine.Prime?Amber:Ice,1);
        Rail(*this,U,97,339,Steel);
        for(int32 I=0;I<2;++I){
            const int32 Sign=I?1:-1;
            const bool On=S.Engine.Bank==0||S.Engine.Bank==Sign;
            const auto C=On?White:Steel;
            const float A=U+185*I;
            Track(I?TideDeck::StarboardBank:TideDeck::PortBank,A-11,173,169,127);
            const float RPM=S.Engine.RPM[I];
            const float Pct=FMath::Clamp(RPM/Limit,0.f,1.f);
            Legend(*this,A,137,Pad?(I?TEXT("↑"):TEXT("↓")):(I?TEXT("E"):TEXT("Q")),I?TEXT("右舷"):TEXT("左舷"),35,C);
            Serif(A,167,32,FString::Printf(TEXT("%02.0f"),RPM),C);
            Caption(A+148,179,17,TEXT("RPM"),C,1,1.f);
            Rect(A,221,148,4,Dim(C,.26f));
            Rect(A,221,148*Pct,4,Pct>.96f?Amber:Ice);
            for(int N=0;N<=8;N++)Rect(A+148*N/8.f,228,1,N%4?3:8,Steel);
        }
        Pool(1380,687,840,435,.87f);
        Caption(1528,610,19,S.Engine.Bank?TEXT("再按同侧键返回双舷"):TEXT("选择左舷或右舷查看特写"),White,1,.6f);
        Track(TideDeck::Prime,1276,681,257,58);
        Track(TideDeck::Animate,1276,760,257,58);
        Legend(*this,1294,681,Pad?TEXT("RT"):TEXT("SHIFT"),TEXT("长按加力"),90,S.Engine.Prime?Amber:White,22);
        Legend(*this,1294,760,Pad?TEXT("A"):TEXT("空格"),S.Anim?TEXT("停止转动"):TEXT("启动转子"),90,White,22);
    }else if(Beast){
        Pool(1430,147,882,704,.85f);
        const auto& Animal=S.Beast();
        const float U=1230;
        Caption(U,57,22,TEXT("攻击范围"),White,0,2);
        Rail(*this,U,106,298,Steel);
        const TCHAR* Signs[]={TEXT("咬合"),TEXT("爪击"),TEXT("冲击波")};
        const float Range[]={Animal.BiteRange,Animal.ClawRange,Animal.SongRange};
        for(int32 I=0;I<3;++I){
            const float Y=137+I*63;
            Caption(U,Y,19,Signs[I],White,0,1);
            Caption(1528,Y,20,FString::Printf(TEXT("%.0f m"),Range[I]),White,1);
            Rect(U,Y+33,297,3,Dim(Steel,.31f));
            Rect(U,Y+33,297*FMath::Clamp(Range[I]/160.f,0.f,1.f),3,Ice);
        }
        Pool(1358,736,762,298,.85f);
        Caption(1526,681,19,TEXT("追击速度"),Steel,1,1);
        Caption(1526,723,29,FString::Printf(TEXT("%.0f m/s"),Animal.Hunt),White,1,.8f);
    }else{
        const float U=1204.f;
        Pool(1430,183,897,699,.85f);
        Caption(U,51,21,TEXT("左臂武装"),White,0,2);
        if(Pad)Legend(*this,1402,64,TEXT("X"),TEXT("切换"),32,Ice);
        Rail(*this,U,96,324,Steel);
        for(int32 I=0;I<3;++I){
            const bool On=I==S.Requested;
            const float Y=TideDeck::Rack.Y(I);
            const bool Active=Over(TideDeck::SelectTool+I);
            if(Active||On)Rect(U-9,Y-32,346,64,Dim(Ice,Active?.135f:.058f));
            const auto Color=Active?Ice:On?Milk:Steel;
            if(On)Rect(U-12,Y-22,3,45,Ice);
            if(!Pad)Keytag(U+19,Y,FString::FromInt(I+1),Color,32,27);
            else Caption(U+7,Y-11,18,FString::Printf(TEXT("0%d"),I+1),Color);
            Stamp(OceanLog::Badge(Id,I),U+58,Y-17,109,34,Color,I==1&&Id!=1?-10.f:0.f);
            Caption(1529,Y-12,21,OceanLog::Tool(Id,I),Color,1,.64f);
            Line(U,Y+35,1528,Y+35,Dim(Steel,.29f));
        }
        Caption(1529,350,18,OceanLog::Handling(Id,S.Requested),Ice,1,.77f);
        Pool(1391,725,821,332,.87f);
        Caption(1528,684,18,TEXT("额定奔跑速度"),Steel,1,1.4f);
        Caption(1529,723,29,FString::Printf(TEXT("%.1f m/s"),FRunningGear::For(Id).Cruise),White,1,.8f);
    }
    Keel(*this);
    Track(TideDeck::Back,57,857,144,47);
    Track(TideDeck::Clay,742,857,132,47);
    if(!Engine)Track(TideDeck::Animate,888,857,166,47);
    Track(TideDeck::Reset,1072,857,169,47);
    Track(TideDeck::Hide,1267,857,210,47);
    Return(*this,73);
    Legend(*this,225,857,Pad?TEXT("RS"):TEXT("左键"),Pad?TEXT("旋转"):TEXT("拖动旋转"),58);
    if(!Engine||!Pad)Legend(*this,410,857,Pad?TEXT("LT RT"):TEXT("滚轮"),TEXT("缩放"),78);
    Legend(*this,601,857,Pad?TEXT("LS"):TEXT("W S"),TEXT("升降"),56);
    Legend(*this,761,857,Pad?TEXT("Y"):TEXT("G"),S.Clay?TEXT("原色"):TEXT("灰模"),38);
    if(!Engine)Legend(*this,902,857,Pad?TEXT("A"):TEXT("空格"),S.Anim?TEXT("定格"):TEXT("动作"),66);
    Legend(*this,1088,857,Pad?TEXT("按下 RS"):TEXT("R"),TEXT("复位"),Pad?91:55);
    Legend(*this,1280,857,Pad?TEXT("VIEW"):TEXT("H"),TEXT("隐藏界面"),70);
}

void ATideHUD::Options()
{
    using namespace TideCards;
    const auto& S=Run->S;
    const auto& P=S.Opt;
    const bool Pad=Run->UsingPad,Edit=S.Page==EWatch::Options;
    Rect(Left(*this),Top(*this),Width(*this),Height(*this),Dim(Navy,Edit?.65f:.69f));
    Scrim(*this,1250,.88f);
    Pool(1205,442,1410,1480,.82f);
    Guide(*this,Edit?TEXT("驾驶设置"):TEXT("暂停"),Edit?FString(OceanLog::Unit(S.FrameId)):
        FString(OceanLog::Water(S.Region))+TEXT("    /    ")+OceanLog::Chapter(S.Region));
    Keel(*this);
    if(Edit){
        const auto& Table=TideDeck::Settings;
        const TCHAR* Names[]={TEXT("音效"),TEXT("音乐"),TEXT("镜头震动"),TEXT("视角灵敏度"),TEXT("画面品质"),TEXT("辅助锁定"),TEXT("反转纵轴"),TEXT("战斗界面"),TEXT("保存并返回")};
        const TCHAR* Tiers[]={TEXT("流畅"),TEXT("均衡"),TEXT("精细")};
        const int32 Values[]={P.Mix,P.Music,P.Shake,P.Sensitivity};
        for(int32 I=0;I<Table.Size-1;++I){
            const float Y=Table.Y(I);
            const bool Pick=I==S.Cursor;
            const auto C=Pick?Type:White;
            if(Pick)Focus(*this,Table.Left,Y,Table.Right-Table.Left,30,Milk);
            else Line(Table.Left,Y+33,Table.Right,Y+33,Dim(Steel,.23f));
            Caption(Table.Left+25,Y-14,24,Names[I],C,0,1.55f);
            if(I<4){
                Arrow(*this,363,Y,-1,Pick?Type:Steel);
                Bars(*this,TideDeck::AdjustStart,Y,200,Values[I],10,Pick?Type:Ice);
                Caption(644,Y-13,22,FString::FromInt(Values[I]),C,1);
                Arrow(*this,673,Y,1,Pick?Type:Steel);
            }else Choice(*this,TideDeck::SettingValue,Y,310,I==4?Tiers[P.Quality]:I==7?
                    (P.DynamicHUD?TEXT("动态"):TEXT("常显")):(I==5?P.Assist:P.Invert)?TEXT("开启"):TEXT("关闭"),Pick);
        }
        Button(*this,Table,Table.Size-1,Names[Table.Size-1],25);
        const float X=920.f;
        const int32 J=FMath::Clamp(S.Cursor,0,Table.Size-1);
        const TCHAR* Category[]={TEXT("声音"),TEXT("声音"),TEXT("镜头"),TEXT("镜头"),TEXT("显示"),TEXT("作战"),TEXT("镜头"),TEXT("显示"),TEXT("系统")};
        const TCHAR* First[]={TEXT("调节海浪、机械和警报的音量。"),TEXT("调节港口与作战时的配乐音量。"),
            TEXT("调整机体落脚和受击时的镜头震动。"),TEXT("调整战斗中转动视角的速度。"),
            TEXT("改变渲染分辨率、阴影和水面反射。"),TEXT("自动转向目标，便于追踪移动的巨兽。"),
            TEXT("交换向上看和向下看的操作方向。"),TEXT("动态模式会收起备用武器和按键提示。"),
            TEXT("保存设置并返回上一页。")};
        const TCHAR* Second[]={TEXT(""),TEXT(""),TEXT("设为 0 可关闭镜头震动。"),TEXT(""),
            TEXT("保存后应用新的画面品质。"),Pad?TEXT("战斗中按下右摇杆切换锁定。"):TEXT("战斗中按 Q 切换锁定。"),
            TEXT(""),TEXT("切换武器或视角时自动展开，警报始终可见。"),TEXT("设置保存在本机。")};
        Caption(X,265,19,Category[J],Ice,0,2);
        Caption(X-2,310,38,Names[J],White,0,3);
        Rail(*this,X,393,528,Steel);
        Caption(X,435,22,First[J],White,0,1.14f);
        Caption(X,487,19,Second[J],Steel,0,1.06f);
        if(J==4){
            for(int K=0;K<3;++K){
                const float U=X+K*178;
                if(!Pad&&Run->Hover==TideDeck::Quality+K)Rect(U-6,559,170,75,Dim(Ice,.11f));
                Caption(U,578,18,Tiers[K],K==P.Quality?Ice:Steel,0,1);
                Rect(U,612,160,3,K==P.Quality?Ice:Dim(Steel,.28f));
            }
        }
        Return(*this,84,TEXT("保存并返回"));
        Legend(*this,301,857,Pad?TEXT("↑ ↓"):TEXT("W S"),TEXT("选择"),60,Steel);
        Legend(*this,501,857,Pad?TEXT("← →"):TEXT("A D"),TEXT("调节"),60,Steel);
        return;
    }
    const TCHAR* Entries[]={TEXT("继续作战"),TEXT("设置"),TEXT("重新出动"),TEXT("返回港口")};
    for(int I=0;I<4;I++)Button(*this,TideDeck::Standby,I,Entries[I]);
    const auto& Q=Run->Fleet;
    const float X=86;
    Caption(X,655,18,TEXT("渡轮完整度"),Steel,0,1.1f);
    Caption(530,648,24,FString::Printf(TEXT("%.0f%%"),S.Shell),White,1);
    Bars(*this,X,701,449,FMath::CeilToInt(S.Shell*.2f),20,S.Shell<=35?Rust:Ice);
    Caption(X,738,19,Q.Engaged?FString::Printf(TEXT("已击退   %d / 3"),Q.Sunk):FString(TEXT("护送渡轮，击退巨兽")),White,0,.48f);
    Caption(530,738,19,FString::Printf(TEXT("%02d:%02d"),int(S.Elapsed)/60,int(S.Elapsed)%60),White,1,1.1f);
    const int32 Tab=Run->ManualPage;
    const float Start=TideDeck::TabStart,W=TideDeck::TabWidth,End=Start+3*W;
    Caption(Start,77,29,TEXT("操控手册"),White,0,3);
    Caption(End,88,18,OceanLog::Unit(S.FrameId),Steel,1,1);
    const TCHAR* Titles[]={TEXT("机动与防御"),TEXT("武装与攻击"),TEXT("视角与锁定")};
    for(int I=0;I<3;++I){
        const float U=Start+W*I;
        if(Tab==I||(!Pad&&Run->Hover==TideDeck::Tabs+I))Rect(U,176,W,57,Dim(Ice,Tab==I?.115f:.065f));
        Rect(U,231,W,Tab==I?3:1,Tab==I?Ice:Dim(Steel,.56f));
        Caption(U+W*.5f,193,20,Titles[I],Tab==I?White:Steel,.5f,1.f);
    }
    int32 Index=0;
    auto Row=[&](const TCHAR* Key,const TCHAR* PadKey,const FString& Job){
        const float Y=295+Index*64;
        Keytag(Start+73,Y,Pad?PadKey:Key,White,135,35);
        Caption(Start+177,Y-12,21,Job,White,0,.79f);
        Line(Start,Y+32,End,Y+32,Dim(Steel,.16f));
        ++Index;
    };
    if(Tab==0){
        Row(TEXT("W A S D"),TEXT("左摇杆"),TEXT("移动机体"));
        Row(TEXT("SHIFT"),TEXT("A"),TEXT("点按推进，按住奔跑"));
        Row(TEXT("CTRL"),TEXT("按下 LS"),TEXT("压低重心，静止时单膝支撑"));
        Row(TEXT("空格"),TEXT("LB"),TEXT("锚定防御，受击前按下可反制"));
        Row(TEXT("F"),TEXT("↑"),TEXT("抓握，抓牢后再按一次摔投"));
        Row(TEXT("E"),TEXT("Y"),TEXT("蓄满后释放震荡脉冲"));
    }else if(Tab==1){
        Row(TEXT("左键"),TEXT("RT"),TEXT("右臂冲锤，按住蓄力"));
        Row(TEXT("右键"),TEXT("LT"),TEXT("按住牵引，或蓄力后松开攻击"));
        Row(TEXT("滚轮"),TEXT("X"),TEXT("切换左臂武装"));
        for(int32 I=0;I<3;++I){
            const float Y=295+(Index++)*64;
            const bool On=I==S.Requested;
            const auto C=On?Milk:Steel;
            if(On){
                Rect(Start,Y-29,W*3,58,Dim(Ice,.083f));
                Rect(Start,Y-29,3,58,Ice);
            }
            if(!Pad)Keytag(Start+73,Y,FString::FromInt(I+1),C,42,32);
            else Caption(Start+73,Y-10,18,FString::Printf(TEXT("0%d"),I+1),C,.5f,1.4f);
            Stamp(OceanLog::Badge(S.FrameId,I),Start+177,Y-18,116,36,C,I==1&&S.FrameId!=1?-9.f:0.f);
            Caption(Start+335,Y-12,21,OceanLog::Tool(S.FrameId,I),C,0,1.f);
            if(On)Caption(End-16,Y-10,18,TEXT("已选"),Ice,1,.6f);
            Line(Start,Y+32,End,Y+32,Dim(Steel,.16f));
        }
    }else{
        Row(TEXT("鼠标"),TEXT("右摇杆"),TEXT("转动视角"));
        Row(TEXT("Q"),TEXT("按下 RS"),TEXT("开启或关闭辅助锁定"));
        Row(TEXT("R"),TEXT("↓"),TEXT("切换目标"));
        Row(TEXT("C"),TEXT("B"),TEXT("切换驾驶舱与外部视角"));
        Row(TEXT("TAB"),TEXT("RB"),TEXT("切换肩位"));
        Row(TEXT("Z  /  B"),TEXT("←  /  →"),TEXT("俯瞰战场  /  贴海跟拍"));
        Row(TEXT("H"),TEXT("VIEW"),TEXT("隐藏或显示作战界面"));
    }
    if(Tab==1)Caption(Start,719,19,OceanLog::Handling(S.FrameId,S.Requested),Ice,0,1);
    if(Tab==0)Caption(Start,719,19,Pad?TEXT("倒地后按 A 辅助起身。"):TEXT("倒地后按 SHIFT 辅助起身。"),Ice,0,1);
    Return(*this,84,TEXT("继续作战"));
    Legend(*this,322,857,Pad?TEXT("↑ ↓"):TEXT("W S"),TEXT("选择"),60,Steel);
    Confirm(*this,524);
    Legend(*this,1265,857,Pad?TEXT("LB  RB"):TEXT("A  D"),TEXT("翻阅手册"),83,White);
}

void ATideHUD::Intro()
{
    using namespace TideCards;
    const auto& S=Run->S;
    const float T=S.PageTime;
    const float In=FMath::SmoothStep(.25f,.82f,T),Out=1.f-FMath::SmoothStep(3.81f,4.58f,T);
    const float A=In*Out;
    const float X=86.f-(1-In)*21.f;
    const float Bar=72*(1-FMath::SmoothStep(3.4f,4.6f,T));
    Rect(Left(*this),Top(*this),Width(*this),Bar-Top(*this),FLinearColor::Black);
    Rect(Left(*this),900-Bar,Width(*this),Bar-Top(*this),FLinearColor::Black);
    Pool(274,678,1396,614,.97f*A);
    Mark(X+18,581,38,Dim(Milk,A));
    Caption(X+64,569,21,FString(OceanLog::Water(S.Region))+TEXT("    /    ")+OceanLog::Formation(S.Formation),Dim(Milk,A),0,1.66f);
    Caption(X-1,629,51,OceanLog::Chapter(S.Region),Dim(White,A),0,5);
    Rail(*this,X,715,365*In,Milk,A);
    const auto Task=S.Formation==0?FString::Printf(TEXT("拦截%s，掩护渡轮撤离。"),OceanLog::Monster(S.BeastId)):
        FString(TEXT("击退三头巨兽，掩护渡轮撤离。"));
    Caption(X+1,747,23,Task,Dim(White,A),0,1.2f);
    Legend(*this,1379,859,Run->UsingPad?TEXT("A"):TEXT("ENTER"),TEXT("跳过"),86,Dim(White,A));
}
void ATideHUD::Results()
{
    using namespace TideCards;
    const auto& S=Run->S;
    const bool Win=S.Page==EWatch::Victory;
    const float T=S.PageTime,A=FMath::SmoothStep(.24f,1.17f,T);
    const auto Paint=Win?Ice:Amber;
    const auto& Buttons=TideDeck::Report;
    const bool Pad=Run->UsingPad;
    Rect(Left(*this),Top(*this),Width(*this),Height(*this),Dim(Navy,.27f*A));
    Scrim(*this,1270,.95f*A);
    Pool(264,413,1360,1352,A*.43f);
    Mark(105,101,40,Dim(Milk,A));
    Caption(157,89,21,FString(OceanLog::Water(S.Region))+TEXT("    /    ")+OceanLog::Chapter(S.Region)+
        TEXT("    /    ")+Level(S.Opt.Level),Dim(Milk,A),0,1.f);
    Caption(83,159,62,Win?TEXT("护送成功"):TEXT("救援中止"),Dim(White,A),0,6);
    const auto Notice=Win?TEXT("航道已清空，渡轮脱离危险。"):S.Shell<=0?
        TEXT("渡轮沉没。用牵引和重击截断巨兽的冲撞。"):
        Pad?TEXT("机体失去动力。受击前按 LB 反制。"):TEXT("机体失去动力。受击前按空格反制。");
    Caption(87,263,21,Notice,Dim(Paint,A),0,1.12f);
    Rail(*this,87,329,671,Steel,A);
    const TCHAR* Stats[]={TEXT("作战时间"),TEXT("渡轮完整度"),TEXT("命中次数"),TEXT("精准反制")};
    const FString Data[]={FString::Printf(TEXT("%02d:%02d"),int(S.Elapsed)/60,int(S.Elapsed)%60),
        FString::Printf(TEXT("%.0f%%"),S.Shell),FString::FromInt(S.Hits),FString::FromInt(S.Parries)};
    for(int32 I=0;I<4;++I){
        const float Q=FMath::SmoothStep(.5f+I*.075f,.95f+I*.075f,T);
        const float U=87+I*172;
        Caption(U,364,18,Stats[I],Dim(Steel,Q),0,.67f);
        Serif(U,403,32,Data[I],Dim(White,Q),0,.54f);
    }
    if(Run->Fleet.Engaged){
        Caption(87,466,18,FString::Printf(TEXT("已击退   %d / 3        友军命中   %d"),Run->Fleet.Sunk,Run->Fleet.AssistHits),Dim(White,A));
    }
    if(Win){
        Caption(87,524,20,TEXT("救援评分"),Dim(White,A),0,1.75f);
        const int32 Score=FMath::RoundToInt(S.Score*FMath::SmoothStep(.81f,1.75f,T));
        Serif(222,499,51,FString::Printf(TEXT("%05d"),Score),Dim(Milk,A),0,1.f);
        if(S.FreshRecord)Caption(492,522,20,TEXT("新纪录"),Dim(Amber,FMath::SmoothStep(1.65f,1.84f,T)),0,3);
    }
    const float Ready=FMath::SmoothStep(.83f,1.11f,T);
    Button(*this,Buttons,0,TEXT("重新出动"),26,Ready);
    Button(*this,Buttons,1,TEXT("返回港口"),26,Ready);
    Keel(*this,Ready);
    Confirm(*this,85,TEXT("确认"),Dim(White,Ready));
    Legend(*this,278,857,Pad?TEXT("↑ ↓"):TEXT("W S"),TEXT("选择"),60,Dim(Steel,Ready));
    Return(*this,486,TEXT("返回港口"),Dim(Steel,Ready));
}

// Battle instruments share one chart in design pixels. Keep the camera
// projection centred and spend only part of the extra width on wide screens.
namespace TideSurvey
{
    using TideInk::Dim;
    const FLinearColor Chalk(.99f,.958f,.87f,1), Ice(.50f,.73f,.86f,1), Wake(.23f,.64f,.86f,1);
    const FLinearColor Steel(.393f,.562f,.674f,1), Ink(.0023f,.009f,.020f,.92f);
    const FLinearColor Heat(1.f,.524f,.135f,1), Alarm(1.f,.132f,.060f,1);

    struct FChart
    {
        bool Cabin;
        float Port,Starboard,Top,Bottom;
        explicit FChart(const ATideHUD& H)
        {
            Cabin=H.Run->S.CameraMode==1;
            const float DX=FMath::Clamp(H.OriginX/H.Scale,0.f,310.f);
            const float DY=FMath::Clamp(H.OriginY/H.Scale,0.f,128.f);
            Port=Cabin?218.f-DX*.62f:48.f-DX;
            Starboard=1600.f-Port;
            Top=Cabin?126.f-DY*.42f:34.f-DY;
            Bottom=Cabin?646.f+DY*.48f:856.f+DY;
        }
    };
    float Unit(float X){return FMath::Clamp(X,0.f,1.f);}
    float Fraction(const FSounding& S){return Unit(S.Boss/FMath::Max(1.f,S.BossMax));}
    bool Endangered(const ATideMode& G)
    {
        return !G.S.Saved&&(G.S.VesselHit>0.f||G.S.Cargo||(G.Fleet.Engaged&&
            (G.Fleet.Tracks[0].Cargo||G.Fleet.Tracks[1].Cargo)));
    }
    // A feather sampled from the existing instrument artwork. The dense
    // middle spans only the type, with a long soft falloff into the sea.
    void Feather(ATideHUD& H,float X,float Y,float W,float V,float Opacity,float Side,float Cap)
    {
        const auto* B=H.Badges.Find(11);
        if(!B||!H.Prints)return;
        const float U[]={0.f,.45f,.55f,1.f};
        const float Across[]={X-Side,X,X+W,X+W+Side};
        const float Down[]={Y-Cap,Y,Y+V,Y+V+Cap};
        const float DU=1.f/H.Prints->GetSizeX(),DV=1.f/H.Prints->GetSizeY();
        const FLinearColor Dark(.0018f,.009f,.022f,Opacity);
        for(int32 J=0;J<3;++J)for(int32 I=0;I<3;++I){
            H.DrawTexture(H.Prints,H.OriginX+Across[I]*H.Scale,H.OriginY+Down[J]*H.Scale,
                H.Scale*(Across[I+1]-Across[I]),H.Scale*(Down[J+1]-Down[J]),
                (B->X+B->Z*U[I])*DU,(B->Y+B->W*U[J])*DV,
                B->Z*(U[I+1]-U[I])*DU,B->W*(U[J+1]-U[J])*DV,Dark,BLEND_Translucent);
        }
    }
    void Under(ATideHUD& H,float X,float Y,float W,float V,float Opacity=.86f)
    {
        Feather(H,X-5,Y-2,W+10,V+4,Opacity*.91f,70.f,48.f);
    }
    void ScaleBar(ATideHUD& H,float X,float Y,float Width,float Value,FLinearColor Paint,
                  int32 Count=5,float Height=5.f,float Lost=0.f)
    {
        const float Actual=Unit(Value)*Width;
        H.Rect(X-1,Y-1,Width+2,Height+2,Dim(Ink,.91f));
        H.Rect(X,Y,Width,Height,Dim(Steel,.36f));
        if(Lost>Value)H.Rect(X+Actual,Y,Unit(Lost)*Width-Actual,Height,Alarm);
        H.Rect(X,Y,Actual,Height,Paint);
        for(int32 J=1;J<Count;++J)H.Rect(X+Width*J/Count-1.f,Y,1.7f,Height,Dim(Ink,.86f));
    }
    void BearingTick(ATideHUD& H,float X,float Y,float Width,FLinearColor Paint)
    {
        H.Line(X,Y,X+Width-7,Y,Paint,1.4f);
        H.Line(X+Width-7,Y,X+Width,Y-7,Paint,1.4f);
    }
    void Label(ATideHUD& H,float X,float Y,float V,const FString& Name,FLinearColor Paint,float Align=0)
    {
        H.Caption(X+1,Y+1.5f,V,Name,Dim(Ink,Paint.A),Align);
        H.Caption(X,Y,V,Name,Paint,Align);
    }
}

void ATideHUD::Gauge(float X,float Y)
{
    using namespace TideSurvey;
    const auto& S=Run->S;
    const bool Cab=S.CameraMode==1;
    const bool Flare=S.Capacitor>=99.99f;
    const float Power=Unit(S.Capacitor*.01f);
    const auto Skin=S.Health<30?Alarm:S.Health<48?Heat:Chalk;
    const auto Energy=S.Drive<18?Heat:Wake;
    const float Radius=Cab?43.f:65.f;
    const float U=X+Radius;
    const float V=Y-Radius-7;
    const float LeftTick=U+Radius+14;
    const float Edge=X+(Cab?295.f:371.f);
    const float Limit=Edge-LeftTick;
    Under(*this,X,V-Radius,Edge-X,2*Radius,.88f);
    Pool(U,V,5.0f*Radius,5.0f*Radius,.75f);

    // A sweep of ten deep marks and ten shallow ones is the armor scale.
    const float Begin=FMath::DegreesToRadians(138.f);
    const float Extent=FMath::DegreesToRadians(264.f);
    const float HP=Unit(.01f*S.Health);
    const float Drain=Unit(.01f*DisplayedHealth);
    for(int32 I=0;I<21;++I){
        const float A=Begin+Extent*(I*.05f);
        const float C=FMath::Cos(A),D=FMath::Sin(A);
        const float Length=I%2?3.f:I%10?6.f:10.f;
        const auto Paint=I<=20*HP&&HP>0?Skin:Dim(Steel,.64f);
        Line(U+C*(Radius-4),V+D*(Radius-4),U+C*(Radius-4+Length),V+D*(Radius-4+Length),Paint,I%2?1.3f:2.f);
    }
    // Approximate just the changing annulus. Split the exact fill boundary
    // instead of drawing a wide inactive ring over the active one.
    const float Rim=Radius-10;
    for(int32 J=0;J<40;++J){
        const float F0=J*.025f,F1=(J+1)*.025f;
        const auto Arc=[&](float A,float B,FLinearColor Paint){
            if(B<=A+.00001f)return;
            const float A1=Begin+A*Extent,A2=Begin+B*Extent;
            Line(U+Rim*FMath::Cos(A1),V+Rim*FMath::Sin(A1),U+Rim*FMath::Cos(A2),V+Rim*FMath::Sin(A2),Paint,Cab?3.1f:4.2f);
        };
        Arc(F0,FMath::Min(F1,HP),S.Health<48?Skin:Wake);
        Arc(FMath::Max(F0,HP),FMath::Min(F1,Drain),Alarm);
        Arc(FMath::Max(F0,Drain),F1,Dim(Steel,.39f));
    }
    Serif(U,V-(Cab?22.f:31.f),Cab?32.f:46.f,FString::FromInt(FMath::CeilToInt(S.Health)),Chalk,.5f);
    Caption(U,V+(Cab?12.f:16.f),Cab?16.f:18.f,TEXT("装甲"),Skin,.5f,1.2f);
    const float Row=V-(Cab?45.f:58.f);
    const float Pitch=Cab?30.f:36.f;
    Caption(LeftTick,Row,19,OceanLog::Frame(S.FrameId),Chalk,0,2);
    Caption(Edge,Row+1,17,FString::Printf(TEXT("M0%d    %.0f RPM"),S.FrameId+1,
             .5f*(S.Engine.RPM[0]+S.Engine.RPM[1])),Ice,1);
    BearingTick(*this,LeftTick,Row+24,Limit,Dim(Steel,.77f));
    const float Rail=LeftTick+48;
    const float MarkY=Row+Pitch;
    Caption(LeftTick,MarkY,17,S.Fastened?TEXT("锚定"):TEXT("驱动"),S.Drive<18?Heat:Chalk);
    ScaleBar(*this,Rail,MarkY+7,Edge-Rail-39,S.Drive*.01f,Energy,5,6);
    Caption(Edge,MarkY-1,18,FString::FromInt(FMath::RoundToInt(S.Drive)),Chalk,1);
    const float PulseY=MarkY+Pitch-4;
    if(Flare){
        Keytag(LeftTick+12,PulseY+9,Run->UsingPad?TEXT("Y"):TEXT("E"),Chalk,25,21);
        Caption(LeftTick+35,PulseY,17,TEXT("震荡脉冲"),Chalk);
        ScaleBar(*this,LeftTick+116,PulseY+7,Limit-116,1.f,Ice,4,5);
    }else{
        Caption(LeftTick,PulseY,17,TEXT("脉冲"),Ice);
        ScaleBar(*this,Rail,PulseY+7,Edge-Rail-39,Power,Ice,4,4);
        Caption(Edge,PulseY-1,17,FString::FromInt(FMath::FloorToInt(100*Power)),Ice,1);
    }
    if(!Cab){
        const float GroundSpeed=float(S.PilotV.Size2D());
        Caption(LeftTick,PulseY+28,17,FString::Printf(TEXT("%.0f m/s"),GroundSpeed),Chalk);
        const float Speed=Unit(GroundSpeed/60.f);
        for(int32 I=0;I<=12;++I){
            const float K=LeftTick+76+(Limit-76)*I/12.f;
            Line(K,PulseY+43,K,PulseY+(I%3?38:33),I<=12*Speed?Ice:Dim(Steel,.62f),1.7f);
        }
    }
}

void ATideHUD::Armament()
{
    using namespace TideSurvey;
    const auto& S=Run->S;
    const FChart Map(*this);
    const int32 Slot=S.Requested;
    const bool Cab=Map.Cabin;
    const bool Jam=S.Physics.RackBlocked||(Slot==2&&S.Physics.Obstructed&&(S.Drawn||S.Physics.Fire))
                   ||(Slot==1&&S.Physics.BladeBlocked&&S.Sweep>0.f);
    const bool Cool=S.Cool>0;
    const bool Hot=S.Heat>=80.f;
    const bool Transfer=S.Switching();
    const bool Brawl=S.Charge>.01f||S.Recoil>.05f;
    const FLinearColor Active=Jam?Alarm:Transfer?Ice:Chalk;
    const FLinearColor Temp=Cool?Alarm:Hot?Heat:Ice;
    const float Running=Slot==0?(S.Linked?(S.FrameId==2?S.Physics.PulsePhase:1.f):Unit(1.f-S.Reload*.94f)):
        S.Drawn?S.Secondary:Slot==1?Unit(1.f-S.Sweep):Unit(1.f-S.Coils/(S.FrameId==0?.991f:S.FrameId==1?1.541f:1.32f));
    // Retraction and extension travel in opposite directions. Keep one
    // forward readout across stowing, detent and deployment.
    const float Travel=S.Left!=Slot?.5f*(1.f-S.Extension):.5f+.5f*S.Extension;
    const auto State=Jam?TEXT("受阻"):Transfer?TEXT("切换"):Slot==0?
        S.Linked?(S.FrameId==2?TEXT("导电"):S.Fastened?TEXT("收缆"):S.FrameId==0?TEXT("突进"):TEXT("牵引")):
        S.FrameId==0?TEXT("钉索"):S.FrameId==1?TEXT("绞盘"):TEXT("锁链"):
        Slot==1?(S.Sweep>0&&S.FrameId==2&&S.Sweep<=.54f?TEXT("回切"):S.Drawn?TEXT("蓄力"):S.Sweep>0?TEXT("回收"):TEXT("待命")):
        S.Drawn?TEXT("蓄力"):S.FrameId==0?TEXT("弹仓"):S.FrameId==1?TEXT("装填"):TEXT("电容");
    const float W=Cab?335.f:451.f;
    const float X=Map.Starboard-W;
    const float Expanded=Guides.Tools;
    const float Y=Map.Bottom-FMath::Lerp(Cab?59.f:66.f,Cab?102.f:135.f,Expanded);
    const float Row=Y+(Cab?34.f:43.f),End=Map.Bottom-22.f;
    const float Step=W/3.f;
    Under(*this,X,Y,W,Map.Bottom-Y,.94f);
    if(Run->UsingPad)Caption(X,Y+2,16,TEXT("LT"),Active);
    else Stamp(15,X,Y+1,14,20,Active);
    Caption(X+23,Y-1,Cab?19.f:22.f,OceanLog::Tool(S.FrameId,Slot),Active,0,.8f);
    // Independent barrels. A delayed second charge and a projectile that
    // is already in water are different from an uncharged barrel.
    if(Slot==2){
        const int32 Tubes=FMachine::Ports(S.FrameId);
        for(int32 I=0;I<Tubes;++I){
            const FFlight& Shot=S.Physics.Round(I);
            const auto Paint=Jam?Alarm:Shot.Delay>0?Heat:Shot.Wet?Wake:Shot.Flying?Chalk:S.Coils>0?Steel:Ice;
            const float U=X+(Cab?135:165)+I*(Cab?8.f:11.f);
            Line(U,Y+18,U+3,Y+5,Paint,Shot.Flying?4.5f:3.5f);
            if(Shot.Wet||Shot.Delay>0)Rect(U-2,Y+20,5,2,Paint);
        }
    }
    const float Rack=Map.Starboard-(Cab?150.f:195.f);
    const auto Right=Brawl?Chalk:Ice;
    if(Run->UsingPad)Caption(Rack-4,Y+2,16,TEXT("RT"),Right);
    else Stamp(14,Rack,Y+2,13,19,Right);
    Stamp(17,Rack+20,Y+1,30,21,Right);
    Caption(Rack+55,Y+2,17,TEXT("冲锤"),Right);
    ScaleBar(*this,Rack+99,Y+10,Map.Starboard-Rack-99,S.Charge>0?S.Charge:1.f-S.Recoil,Brawl?Wake:Steel,4,5);
    if(Expanded<1.f){
        // Keep the selected slot and weapon silhouette on the same eye
        // line as the name after the reserve tools slide out of view.
        const auto Inked=Dim(Active,1.f-FMath::SmoothStep(.03f,.42f,Expanded));
        if(!Cab){
            const float Port=X+127.f;
            if(!Run->UsingPad)Keytag(Port+12,Y+11,FString::FromInt(Slot+1),Inked,23,21);
            // X cycles to a different weapon. Reserve it for the next
            // slot in the full rack, never the one currently equipped.
            if(Slot!=2)Stamp(OceanLog::Badge(S.FrameId,Slot),Port+(Run->UsingPad?10:32),Y-1,76,23,Inked);
        }
        Line(X,End-8,Map.Starboard,End-8,Dim(Steel,.47f*(1.f-Expanded)),1.f);
    }
    if(Expanded>.5f)for(int32 I=0;I<3;++I){
        const float Opacity=FMath::SmoothStep(.5f,.95f,Expanded);
        const bool Sel=Slot==I;
        const float U=X+I*Step;
        const float Length=Step-10;
        const float V=End-10.f;
        const auto Pale=Sel?Active:Dim(Ice,.81f);
        const auto Colour=Dim((I==S.Left&&Transfer&&I!=Slot)?Dim(Ice,Unit(.27f+.73f*S.Extension)):Pale,Opacity);
        const float A=Cab?22.f:26.f;
        const float M=Cab?20.f:23.f;
        if(!Run->UsingPad)Keytag(U+A*.5f,Row+(Cab?12.f:19.f),FString::FromInt(I+1),Colour,A,M);
        else if(I==(Slot+1)%3){
            Keytag(U+A*.5f,Row+(Cab?12.f:19.f),TEXT("X"),Dim(Ice,Opacity),A,M);
        }else{
            const float Z=Row+(Cab?11.f:18.f);
            if(Sel){
                Line(U+4,Z-5,U+11,Z,Dim(Chalk,Opacity),2.f);
                Line(U+4,Z+5,U+11,Z,Dim(Chalk,Opacity),2.f);
            }else Rect(U+6,Z-1,8,2,Dim(Ice,.67f*Opacity));
        }
        const float Fig=Length-A-5;
        const float Height=Cab?22.f:34.f;
        Stamp(OceanLog::Badge(S.FrameId,I),U+A+6,Row+1,Fig,Height,Colour);
        Line(U,V,U+Length-4,V,Dim(Sel?(Jam?Alarm:Wake):Dim(Steel,.63f),Opacity),Sel?3.f:1.3f);
        if(Sel){
            Line(U+Length-4,V,U+Length+1,V-6,Dim(Jam?Alarm:Wake,Opacity),3.f);
            Line(U,V-4,U,V+2,Dim(Active,Opacity),2.1f);
        }
    }
    const float Half=W*.5f;
    const float Amount=Unit(Transfer?Travel:Running);
    Caption(X,End,17,State,Active);
    ScaleBar(*this,X+44,End+7,Half-91,Amount,Jam?Alarm:Wake,4,6);
    Caption(X+Half-10,End-1,18,FString::FromInt(FMath::RoundToInt(100*Amount)),Active,1);
    Caption(X+Half+6,End,17,Cool?TEXT("冷却"):TEXT("热量"),Temp);
    ScaleBar(*this,X+Half+49,End+7,Half-87,S.Heat*.01f,Temp,5,6);
    Caption(Map.Starboard,End-1,18,FString::FromInt(FMath::RoundToInt(S.Heat)),Temp,1);
}

void ATideHUD::OrderStrip()
{
    using namespace TideSurvey;
    const auto& S=Run->S;
    const FChart Map(*this);
    const bool Cab=Map.Cabin;
    const bool Trouble=Endangered(*Run);
    const auto C=Trouble?Alarm:S.Saved?Ice:Chalk;
    const float X=Map.Port;
    const float Y=Map.Top;
    const float ShipW=Cab?259.f:307.f;
    const float ShipY=Y+(Cab?10.f:0.f);
    const float ShipReach=ShipY+35;
    Under(*this,X,ShipY,ShipW,62,.94f);
    Stamp(4,X,ShipY+2,52,21,C);
    Caption(X+66,ShipY,21,S.Saved?TEXT("撤离成功"):Trouble?TEXT("拦截冲撞"):TEXT("护送渡轮"),C,0,1.3f);
    Caption(X+ShipW,ShipY-1,22,FString::Printf(TEXT("%.0f%%"),S.Shell),C,1);
    ScaleBar(*this,X,ShipReach,ShipW,S.Shell*.01f,C,5,5);
    const float Path=Unit(S.Saved?1.f:S.Progress());
    if(!S.Saved){
        const float U=X+ShipW*Path,V=ShipReach+11;
        Line(X,V,X+ShipW,V,Dim(Steel,.66f),1.5f);
        if(Path>.001f)Line(X,V,U,V,Wake,2.f);
        Line(U-3,V-3,U,V,Ice,2.f);Line(U,V,U-3,V+3,Ice,2.f);
    }
    // The phase is discrete. The narrow strain scale grows toward the
    // wide armor scale during a break, without colouring every hit red.
    const float R=Cab?187.f:226.f;
    const float Start=800.f-R;
    const float Bar=Y+32;
    const float Vital=Fraction(S);
    const bool Open=S.Move==ELeviathan::Exposed;
    const auto State=Open?Heat:S.Underwater()?Ice:Chalk;
    Under(*this,Start,Y,2*R,61,.94f);
    for(int32 I=0;I<S.Phase;++I){
        const float U=Start+5+I*10;
        Line(U,Y+21,U+4,Y+7,Ice,3.8f);
    }
    if(S.Underwater()||Open)Caption(Start+45,Y+3,17,Open?TEXT("失衡"):TEXT("水下"),State);
    Serif(800,Y-4,Cab?24.f:26.f,OceanLog::Monster(S.BeastId),Chalk,.5f,3.f);
    Caption(800+R,Y+1,21,FString::Printf(TEXT("%.0f%%"),Vital*100.f),Chalk,1);
    ScaleBar(*this,Start,Bar,R*2,Vital,State,8,6,DisplayedBoss);
    ScaleBar(*this,Start,Bar+10,R*2,S.Strain*.01f,S.Strain>82||Open?Heat:Wake,4,3);
    for(int32 Side:{-1,1}){
        const float U=800+(R+5)*Side;
        Line(U,Bar-3,U+6*Side,Bar+4,Ice,1.6f);
        Line(U+6*Side,Bar+4,U,Bar+15,Ice,1.6f);
    }
}

void ATideHUD::Compass()
{
    using namespace TideSurvey;
    const auto& S=Run->S;
    const auto& Team=Run->Fleet;
    const FChart Map(*this);
    const float P=Map.Port+54.f;
    const float Q=Map.Starboard-54.f;
    const float North=Map.Top+104;
    const float South=Map.Bottom-(Map.Cabin?144.f:177.f);

    auto Project=[&](const FVector& World,FVector2D& UV){
        if(!Run->PC||!Run->PC->ProjectWorldLocationToScreen(World*100.,UV))return false;
        UV=(UV-FVector2D(OriginX,OriginY))/Scale;
        return true;
    };
    auto Inside=[&](const FVector2D& At){
        return At.X>P&&At.X<Q&&At.Y>North&&At.Y<South;
    };
    auto Bearing=[&](const FVector& World){
        const FVector Camera=Run->Stage?Run->Stage->Lens.At:S.Pilot;
        const double Azimuth=Run->Stage?Run->Stage->Lens.Angles.Yaw:double(S.Heading);
        return FMath::FindDeltaAngleDegrees(Azimuth,(World-Camera).Rotation().Yaw)>0?1.f:-1.f;
    };
    // Reserve only text and aiming data. Do not move the actual contact,
    // hit flash, or any world-space anchor to solve a label collision.
    struct FSlot{float U,V,A,B;};
    FSlot Taken[16];
    int32 Count=0;
    auto Save=[&](float U,float V,float A,float B){
        if(Count<16)Taken[Count++]={U,V,A,B};
    };
    auto Place=[&](float X,float Y,float A,float B,float Lo,float Hi){
        const float U=FMath::Clamp(X,Lo+A,Hi-A);
        const float V=FMath::Clamp(Y,North+B-18,South-B+18);
        FSlot Best{U,V,A,B};
        float Lowest=1.e9f;
        for(int32 I=0;I<45;++I){
            const int32 Band=I/5,Side=I%5;
            const float T=FMath::Clamp(U+(Side%2?1.f:-1.f)*((Side+1)/2)*(A*2+12),Lo+A,Hi-A);
            const float Z=FMath::Clamp(V+(Band%2?-1.f:1.f)*((Band+1)/2)*(B*2+8),North+B-18,South-B+18);
            float Cost=FMath::Abs(T-U)+FMath::Abs(Z-V);
            for(int32 J=0;J<Count;++J){
                const float W=A+Taken[J].A+6-FMath::Abs(T-Taken[J].U);
                const float H=B+Taken[J].B+5-FMath::Abs(Z-Taken[J].V);
                if(W>0&&H>0)Cost+=5000+H*W;
            }
            if(Cost<Lowest){Best={T,Z,A,B};Lowest=Cost;}
            if(Cost<.01f)break;
        }
        Save(Best.U,Best.V,A,B);
        return Best;
    };
    const float Inner=P+14.f,Outer=Q-14.f;
    auto Tag=[&](float U,float V,float A,float B){return Place(U,V,A,B,Inner,Outer);};
    auto Leader=[&](FVector2D At,const FSlot& Cell,FLinearColor C){
        const float X=float(At.X),Y=float(At.Y);
        const float D=FMath::Clamp(X,Cell.U-Cell.A,Cell.U+Cell.A);
        const float T=FMath::Clamp(Y,Cell.V-Cell.B,Cell.V+Cell.B);
        if(FMath::Abs(X-D)+FMath::Abs(Y-T)>9){
            Line(X,Y,D,T,Dim(Ink,.71f),2.8f);Line(X,Y,D,T,Dim(C,.88f),1.3f);
            Rect(X-2,Y-2,4,4,C);
        }
    };
    const auto RailTag=[&](const FVector& Aim,float Side,int32 Lane,const FString& Name,const FString& Detail,float Vital,
                              FLinearColor Paint,bool Ship,bool Focus){
        // Side rails have independent fixed lanes for the tracked quarry,
        // two other hostiles and the ferry. No alarm can evict another.
        FVector2D AimUV;
        const bool Visible=Project(Aim,AimUV);
        float U=(Side>0?Q:P)-Side*7;
        float V=North+(South-North)*(.085f+Lane*.275f);
        float Angle=Side>0?0.f:180.f;
        bool Vertical=false;
        if(Visible){
            const float DX=float(AimUV.X)-800,DY=float(AimUV.Y)-450;
            Angle=float(FMath::RadiansToDegrees(FMath::Atan2(DY,DX)));
            if(AimUV.X>Inner+80&&AimUV.X<Outer-80&&(AimUV.Y<North||AimUV.Y>South)){
                const FSlot Cell=Place(float(AimUV.X),DY>0?South-18:North+18,42,31,Inner+78,Outer-78);
                U=Cell.U;V=Cell.V;
                Vertical=true;
                Angle=DY>0?90.f:-90.f;
            }
        }
        Pool(U,V,208,118,.89f);
        Stamp(16,U+(Vertical?0:Side*50)-8,V+(Vertical?(Angle>0?31.f:-31.f):0.f)-8,16,16,Paint,Angle);
        if(Ship)Stamp(4,U-19,V-22,38,16,Paint);
        else Label(*this,U,V-21,17,Name,Paint,.5f);
        Label(*this,U,V-1,16,Detail,Focus?Chalk:Paint,.5f);
        ScaleBar(*this,U-26,V+19,52,Vital,Paint,1,Focus?3.f:2.f);
        if(Focus)Line(U-18,V-24,U+18,V-24,Ice,2.f);
        if(!Vertical)Save(U,V,57,27);
    };

    if(!S.Locked){
        Pool(800,450,75,75,.45f);
        Circle(800,450,4.2f,0,2.f*float(PI),Chalk,1.6f);
        Line(783,450,791,450,Chalk,1.6f);Line(809,450,817,450,Chalk,1.6f);
        Save(800,450,21,14);
    }

    const bool Wet=S.Underwater();
    FVector AimPoint=S.Foe+FVector(0,0,Wet?1:S.Physics.Depth+13);
    if(!Wet&&Run->Stage&&Run->Stage->Ray.Get("Body"))AimPoint=Run->Stage->Ray.Point("Body",{13.,0.,3.});
    const float Wind=Unit(S.Windup());
    const bool Warning=Wind>.53f;
    const bool ShipAlert=Endangered(*Run);
    const auto Paint=Warning?Alarm:S.Cargo?Heat:Wet?Ice:Chalk;
    const auto Distance=FString::Printf(TEXT("%.0f m"),S.Range());
    FVector2D Centre(0,0),Beacon(0,0),Other[2]={{0,0},{0,0}};
    const bool OnScreen=Project(AimPoint,Centre)&&Inside(Centre);
    if(!OnScreen)RailTag(AimPoint,Bearing(AimPoint),1,OceanLog::Monster(S.BeastId),Distance,Fraction(S),Paint,false,true);
    bool ShowShip=false;
    if(ShipAlert){
        const auto ShipRange=FString::Printf(TEXT("%.0f m"),FVector::Distance(S.Pilot,S.Boat));
        ShowShip=Project(S.Boat+FVector(0,0,26),Beacon)&&Inside(Beacon);
        if(!ShowShip)RailTag(S.Boat+FVector(0,0,26),Bearing(S.Boat),3,TEXT("渡轮"),ShipRange,Unit(S.Shell*.01f),Alarm,true,false);
    }
    bool Sighted[2]={false,false};
    if(Team.Engaged)for(int32 J=0;J<2;++J){
        const auto& E=Team.Tracks[J];
        if(E.Boss<=0)continue;
        const bool Alert=E.Cargo||E.Windup()>.54f;
        const auto Shade=Alert?Alarm:E.Underwater()?Ice:Chalk;
        const FVector At=E.Foe+FVector(0,0,E.Underwater()?1:E.Physics.Depth+39);
        Sighted[J]=Project(At,Other[J])&&Inside(Other[J]);
        if(!Sighted[J])RailTag(At,Bearing(At),J==0?0:2,OceanLog::Monster(E.BeastId),
            E.Cargo?FString(TEXT("冲撞")):FString::Printf(TEXT("%.0f m"),FVector::Dist2D(S.Pilot,E.Foe)),Fraction(E),Shade,false,false);
    }
    if(OnScreen){
        const float X=float(Centre.X),Y=float(Centre.Y);
        const float Pull=Unit(FMath::Max(S.Secondary,S.Charge));
        float Radius=FMath::Clamp(65.f+2450.f/FMath::Max(39.f,S.Range()),68.f,118.f);
        if(Wet)Radius*=.69f;
        if(!S.Locked)Radius*=.53f;
        Radius*=1-.1f*Pull;
        const float SpanX=FMath::Min(Radius,FMath::Min(X-Map.Port+15,Map.Starboard-X+15));
        const float SpanY=FMath::Min(.79f*Radius,FMath::Min(Y-North+18,South+18-Y));
        if(S.Locked){
            const auto Trace=[&](float A,float B,float C,float D){
                Line(A,B,C,D,Dim(Ink,.93f),3.9f);
                Line(A,B,C,D,Paint,1.9f);
            };
            for(int32 I:{-1,1})for(int32 J:{-1,1}){
                const float U=X+I*SpanX,V=Y+J*SpanY;
                Trace(U,V,U-I*9,V+J*8);
                Trace(U-I*9,V+J*8,U-I*23,V+J*8);
                if(!Wet)Trace(U,V,U,V-11*J);
            }
            for(int32 I:{-1,1})Trace(X+I*(SpanX-4),Y,X+I*(SpanX+5),Y);
        }
        const bool Below=Y-SpanY-33<North;
        const float Desired=S.Locked?(Below?Y+SpanY+31:Y-SpanY-31):Y+34;
        const FSlot Slot=Tag(X,Desired,57,20);
        if(FMath::Abs(Slot.U-X)>15||FMath::Abs(Slot.V-Desired)>17)Leader(Centre,Slot,Paint);
        Pool(Slot.U,Slot.V,221,76,.89f);
        Label(*this,Slot.U,Slot.V-12,19,Distance,Chalk,.5f);
        if(S.Locked){
            for(int32 I:{-1,1})Line(Slot.U+I*37,Slot.V-3,Slot.U+I*51,Slot.V-3,Paint,1.8f);
        }
        if(Wind>0)ScaleBar(*this,Slot.U-48,Slot.V-19,96,Wind,Warning?Alarm:Heat,1,3.3f);
        if(S.Drawn||S.Charge>.01f)ScaleBar(*this,Slot.U-48,Slot.V+13,96,Pull,Pull>.83f?Chalk:Wake,4,3.6f);
        Save(X,Y,FMath::Min(56.f,SpanX*.67f),FMath::Min(38.f,SpanY*.68f));
    }
    if(ShowShip){
        const FSlot Slot=Tag(float(Beacon.X),float(Beacon.Y),39,22);
        Leader(Beacon,Slot,Alarm);
        Pool(Slot.U,Slot.V,154,113,.82f);
        Stamp(4,Slot.U-21,Slot.V-20,42,17,Alarm);
        Label(*this,Slot.U,Slot.V+1,17,FString::Printf(TEXT("%.0f m"),FVector::Distance(S.Pilot,S.Boat)),Chalk,.5f);
    }
    if(S.LastHit>=.03f&&S.Damage>0){
        FVector2D Strike;
        if(Project(S.LastStrike,Strike)&&Inside(Strike)){
            const float X=float(Strike.X),Y=float(Strike.Y);
            const auto C=Dim(S.Damage>=100?Heat:Chalk,S.LastHit*1.6f);
            const FSlot Cell=Tag(X+45,Y-34-54*(1-S.LastHit),41,17);
            Pool(Cell.U,Cell.V,158,67,.69f*C.A);
            Label(*this,Cell.U,Cell.V-(S.Damage>=100?16.f:14.f),S.Damage>=100?30.f:25.f,FString::FromInt(S.Damage),C,.5f);
            for(int32 I:{-1,1})for(int32 J:{-1,1})Line(X+I*8,Y+J*8,X+I*16,Y+J*16,C,2);
        }else{
            const float Dir=Bearing(S.LastStrike);
            const FSlot Slot=Tag(Dir>0?Outer:Inner,South-20,43,16);
            Label(*this,Slot.U,Slot.V-14,24,FString::FromInt(S.Damage),Dim(Chalk,S.LastHit*1.6f),.5f);
        }
    }

    const auto Marker=[&](FVector2D At,const TCHAR* Name,float Value,FLinearColor C,bool Ally,float Threat){
        const FSlot Cell=Tag(float(At.X),float(At.Y),40,19);
        const float U=Cell.U,V=Cell.V;
        Leader(At,Cell,C);
        Pool(U,V,164,84,.79f);
        if(Ally){
            Line(U-31,V+4,U-24,V-6,C,2.1f);Line(U-36,V+4,U-29,V-6,C,2.1f);
        }else Stamp(16,U-38,V-7,13,12,C,90);
        Label(*this,U+4,V-11,17,Name,C,.5f);
        ScaleBar(*this,U-26,V+11,52,Value,C,1,2.6f);
        if(Threat>0)ScaleBar(*this,U-26,V+16,52,Threat,Alarm,1,2.f);
    };
    FVector2D Spot;
    if(Team.Engaged)for(int32 J=0;J<2;++J){
        if(!Sighted[J])continue;
        const auto& E=Team.Tracks[J];
        const bool Alert=E.Cargo||E.Windup()>.54f;
        Marker(Other[J],OceanLog::Monster(E.BeastId),Fraction(E),Alert?Alarm:E.Underwater()?Ice:Chalk,false,Alert?E.Windup():0.f);
    }
    if(S.CameraMode==3&&Project(S.Pilot+FVector(0,0,68),Spot)&&Inside(Spot))Marker(Spot,TEXT("本机"),S.Health*.01f,Chalk,true,0);
    if(Team.Engaged)for(int32 J=0;J<Team.Friends;++J){
        const auto& Mate=Team.Escorts[J];
        if(Mate.Health>0&&Project(Mate.Pilot+FVector(0,0,Mate.FrameId==1?65:74),Spot)&&Inside(Spot))
            Marker(Spot,OceanLog::Frame(Mate.FrameId),Mate.Health*.01f,Wake,true,0);
    }
}

void ATideHUD::DamageReport()
{
    using namespace TideSurvey;
    const auto& S=Run->S;
    if(S.Hurt<=.01f)return;
    // Keep the glass clear. This is the loaded side of the pilot's hull,
    // independent of target lock and of the reflected launch camera.
    const float Edge=800.f+OriginX/Scale;
    const float V=450.f+OriginY/Scale;
    for(int32 I:{-1,1})Stamp(11,800+I*Edge-264,450-V,528,V*2,Dim(Alarm,.35f*S.Hurt));
    const float Side=S.Physics.Motion.ImpactSide;
    if(FMath::Abs(Side)>.5f){
        const FChart Map(*this);
        const float X=Map.Port+(Map.Cabin?43.f:65.f);
        const float Y=Map.Bottom-(Map.Cabin?50.f:72.f);
        const float R=Map.Cabin?52.f:74.f;
        const float Angle=Side>0?0.f:float(PI);
        Circle(X,Y,R,Angle-.43f,Angle+.43f,Dim(Alarm,S.Hurt*1.8f),4.f);
    }
}

void ATideHUD::Hint()
{
    using namespace TideSurvey;
    const auto& S=Run->S;
    FString Text;
    FLinearColor C=Chalk;
    if(S.SignalTime>0){
        switch(S.Message){
        case ESignal::Backlash:Text=TEXT("精准反制    趁势追击");break;
        case ESignal::Guard:Text=TEXT("稳住机体");break;
        case ESignal::Pulse:Text=TEXT("震荡脉冲");break;
        case ESignal::Reel:Text=TEXT("空格    锚定收缆");break;
        case ESignal::Break:Text=TEXT("甲壳破裂");break;
        case ESignal::Exposed:Text=TEXT("目标失衡    攻击弱点");break;
        case ESignal::Overheat:Text=TEXT("左臂过热    等待冷却");C=Alarm;break;
        case ESignal::Miss:Text=TEXT("未命中");C=Ice;break;
        case ESignal::Far:Text=TEXT("超出牵引射程");C=Heat;break;
        case ESignal::Wake:Text=TEXT("水面隆起    SHIFT 推进躲避");C=Heat;break;
        case ESignal::Surge:Text=TEXT("冲击波    空格 锚定");C=Alarm;break;
        case ESignal::Combo:Text=FString::Printf(TEXT("连续命中    ×%d"),S.Chain);break;
        case ESignal::Alarm:Text=TEXT("渡轮受损");C=Alarm;break;
        case ESignal::Gripped:Text=S.FrameId==2?TEXT("锁链已接通    按住右键持续放电"):S.FrameId==0?TEXT("钉索咬合    松开空格突进"):TEXT("抓钩已咬合    空格 锚定收缆");break;
        case ESignal::Pursuit:Text=TEXT("渡轮遇险    牵制目标");C=Alarm;break;
        case ESignal::Safe:Text=TEXT("渡轮已撤离    清除威胁");C=Ice;break;
        default:break;
        }
    }
    if(S.Windup()>.53f&&!S.Cargo){
        C=Alarm;
        Text=S.Move==ELeviathan::Breach?TEXT("SHIFT    避开突袭"):S.Move==ELeviathan::Rake?TEXT("空格    抵挡横扫"):
             S.Move==ELeviathan::Ring?TEXT("空格    抵挡冲击波"):TEXT("空格    迎击");
    }
    if(S.Physics.Motion.HeldPart>=0){Text=TEXT("F 或左键    摔投");C=Chalk;}
    if(S.Physics.Motion.DownTime>0.f){Text=TEXT("SHIFT 或空格    借力起身");C=Heat;}
    if(Text.IsEmpty()&&(S.Elapsed<5.5f||S.ChangeTime>0)){
        Text=S.Requested==0?(S.FrameId==0?TEXT("按住右键发射钉索并突进"):S.FrameId==1?TEXT("按住右键发射抓钩    空格锚定收缆"):TEXT("按住右键连接目标并持续放电")):
             S.Requested==1?(S.FrameId==0?TEXT("右键蓄力    松开挥斩"):S.FrameId==1?TEXT("右键蓄力    松开砸击"):TEXT("右键蓄力    松开连续挥切")):
             (S.FrameId==0?TEXT("右键蓄力    松开齐射"):S.FrameId==1?TEXT("右键蓄力    松开连射两发深弹"):TEXT("右键蓄力    松开发射"));
    }
    if(Text.IsEmpty()&&S.Elapsed<11.f&&!S.Hits&&S.Range()<78.f)Text=TEXT("左键蓄力    松开冲锤");
    if(Text.IsEmpty())return;
    if(Run->UsingPad){
        if(S.Physics.Motion.DownTime>0.f)Text=TEXT("A 或 LB    借力起身");
        else if(S.Physics.Motion.HeldPart>=0)Text=TEXT("↑ 或 RT    摔投");
        else{
            Text.ReplaceInline(TEXT("SHIFT"),TEXT("A"));
            Text.ReplaceInline(TEXT("空格"),TEXT(" LB "));
            Text.ReplaceInline(TEXT("右键"),TEXT(" LT "));
            Text.ReplaceInline(TEXT("左键"),TEXT("RT "));
        }
    }
    const FChart Map(*this);
    const float Y=Map.Bottom-(Map.Cabin?43.f:91.f);
    Feather(*this,672,Y-13,256,26,.79f,68.f,22.f);
    Label(*this,800,Y-12,20,Text,C,.5f);
}
void ATideHUD::Readout()
{
    using namespace TideSurvey;
    const auto& S=Run->S;
    const float Ratio=Fraction(S);
    if(S.Elapsed<.2f)DisplayedHealth=S.Health;
    if(S.Elapsed<.2f||LastQuarry!=S.BeastId){DisplayedBoss=Ratio;LastQuarry=S.BeastId;}
    DisplayedBoss=FMath::Max(Ratio,FMath::FInterpTo(DisplayedBoss,Ratio,S.Delta,3.f));
    DisplayedHealth=FMath::Max(S.Health,FMath::FInterpTo(DisplayedHealth,S.Health,S.Delta,4.f));
    const FChart Map(*this);
    Guides.Read(S.Elapsed,S.Requested,S.CameraMode,S.BeastId,S.Locked,Run->UsingPad,S.Switching(),S.Opt.DynamicHUD);
    DamageReport();
    OrderStrip();
    Squadron();
    Gauge(Map.Port,Map.Bottom);
    Armament();
    Compass();
    Hint();
}

void ATideHUD::Roster()
{
    using namespace TideCards;
    const auto& S=Run->S;
    const bool Pad=Run->UsingPad;
    const auto& Table=TideDeck::Orders;
    Scrim(*this,1064,.94f);
    Pool(318,460,1074,1359,.38f);
    Guide(*this,TEXT("出击整备"),FString(OceanLog::Water(S.Region))+TEXT("    /    ")+OceanLog::Chapter(S.Region));
    const TCHAR* Labels[]={TEXT("机甲"),S.Formation?TEXT("首要目标"):TEXT("敌方巨兽"),TEXT("作战海域"),TEXT("编队"),TEXT("海况")};
    const FString Values[]={Number(false,S.FrameId)+TEXT("    ")+OceanLog::Frame(S.FrameId),
        Number(true,S.BeastId)+TEXT("    ")+OceanLog::Monster(S.BeastId),
        OceanLog::Water(S.Region),OceanLog::Formation(S.Formation),Level(S.Opt.Level)};
    Rail(*this,Table.Left,191,Table.Right-Table.Left,Steel);
    for(int32 I=0;I<5;++I){
        const float Y=Table.Y(I);
        const bool Pick=S.Cursor==I;
        if(Pick)Focus(*this,Table.Left,Y,Table.Right-Table.Left,29,Milk);
        else Line(Table.Left,Y+33,Table.Right,Y+33,Dim(Steel,.27f));
        Caption(Table.Left+27,Y-13,23,Labels[I],Pick?Type:Steel,0,2);
        Choice(*this,TideDeck::OrderValue,Y,304,Values[I],Pick);
    }
    const bool Chosen=S.Cursor==5;
    const float Start=TideDeck::Sail;
    const FLinearColor C=Chosen?Type:White;
    if(Chosen)Focus(*this,Table.Left,Start,Table.Right-Table.Left,34,Milk);
    else{
        Rect(Table.Left,Start-34,Table.Right-Table.Left,68,Dim(Navy,.81f));
        Rect(Table.Left,Start-34,4,68,Ice);
        Line(Table.Left+4,Start+34,Table.Right,Start+34,Dim(Steel,.68f));
    }
    Caption(Table.Left+28,Start-17,29,TEXT("驶离船坞"),C,0,3.4f);
    Keytag(Table.Right-82,Start,Pad?TEXT("START"):TEXT("F"),C,Pad?84:39,31);
    Arrow(*this,Table.Right-29,Start,1,C);
    const FString Advice[]={OceanLog::Equipment(S.FrameId),OceanLog::Family(S.BeastId),
        TEXT("掩护渡轮通过航道，拦截来袭的巨兽。"),
        S.Formation==2?TEXT("两台友军协同防守，集中火力逐个击破。"):
            S.Formation?TEXT("独自迎战三头巨兽，优先拦住冲向渡轮的敌人。"):TEXT("单机迎战，留意渡轮和巨兽之间的距离。"),
        S.Opt.Level==2?TEXT("风暴海况下，巨兽能承受更多伤害。"):
            S.Opt.Level?TEXT("标准难度，注意站稳后再蓄力反击。"):TEXT("近海难度较低，适合熟悉操作。"),
        TEXT("摧毁来袭目标，保护渡轮。")};
    Caption(Table.Left+1,743,19,Advice[S.Cursor],White,0,.84f);
    Readiness(*this,S.Cursor==1);
    Keel(*this);
    Return(*this,85);
    Legend(*this,297,857,Pad?TEXT("↑ ↓"):TEXT("W S"),TEXT("选择"),62,Steel);
    Legend(*this,495,857,Pad?TEXT("← →"):TEXT("A D"),TEXT("切换"),62,Steel);
    Confirm(*this,1327,Chosen?TEXT("出击"):TEXT("下一项"));
}

void ATideHUD::Squadron()
{
    using namespace TideSurvey;
    const FChart Map(*this);
    const auto& S=Run->S;
    const auto& F=Run->Fleet;
    const float X=Map.Starboard-(Map.Cabin?256.f:289.f);
    const float Y=Map.Top+(Map.Cabin?15.f:7.f);
    const float Space=Map.Cabin?100.f:119.f;
    const bool Top=S.CameraMode==3;
    const bool More=F.Engaged||Top||(!Map.Cabin&&(S.Elapsed<9.f||S.CameraMode==4));
    const float Amount=Guides.CameraHelp;
    const float Alpha=F.Engaged?FMath::SmoothStep(.42f,.97f,Amount):Amount;
    if(Alpha>.001f)Under(*this,X,Y-8,Map.Starboard-X,More?65.f:34.f,.94f*Alpha);
    // The same counter follows the edge of the retracting legend.
    // Keep the number readable and never cross-fade unrelated labels.
    if(F.Engaged){
        const float U=Map.Starboard-132;
        const float Tag=1.f-FMath::SmoothStep(.02f,.39f,Amount);
        const float V=Y+32.f*FMath::SmoothStep(.05f,.42f,Amount);
        Under(*this,U,V-7,132,34,.94f*Tag);
        if(Tag>0.f)Caption(U,V-2,18,TEXT("已击退"),Dim(Ice,Tag));
        Label(*this,Map.Starboard,V-3,19,FString::Printf(TEXT("%d/3"),F.Sunk),Chalk,1.f);
    }
    if(Alpha<=.001f)return;
    const auto Action=[&](float U,float V,const TCHAR* Key,const TCHAR* Meaning,FLinearColor C){
        C=Dim(C,Alpha);
        Keytag(U+14,V+8,Key,C,Run->UsingPad?33.f:26.f,22);
        Caption(U+36,V-1,17,Meaning,C);
    };
    Action(X,Y,Run->UsingPad?TEXT("RS"):TEXT("Q"),S.Locked?TEXT("解锁"):TEXT("锁定"),S.Locked?Ice:Chalk);
    Action(X+Space,Y,Run->UsingPad?TEXT("B"):TEXT("C"),Map.Cabin?TEXT("外部视角"):TEXT("驾驶舱"),Chalk);
    if(!More)return;
    Action(X,Y+32,Run->UsingPad?TEXT("←"):TEXT("Z"),Top?TEXT("返回"):TEXT("俯瞰"),Ice);
    if(F.Engaged){
        Action(X+Space,Y+32,Run->UsingPad?TEXT("↓"):TEXT("R"),TEXT("切换目标"),Chalk);

    }else{
        Action(X+Space,Y+32,Run->UsingPad?TEXT("→"):TEXT("B"),S.CameraMode==4?TEXT("返回"):TEXT("贴海"),Ice);
    }
}
