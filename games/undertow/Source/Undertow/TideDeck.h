#pragma once
#include "Sounding.h"

// All menu coordinates are in the same 1600 by 900 safe rectangle as the HUD.
// Do not create a second system of invisible button rectangles in the controller.
namespace TideDeck
{
    // Only the control legends and spare weapon silhouettes withdraw. Heat,
    // weapon travel, armour, the selected slot, telegraphs and convoy status
    // remain in place. The simulation clock stops while pausing and seeking.
    struct FCombatGuides
    {
        int32 Slot=-1,Camera=-1,Quarry=-1;
        bool Pad=false,Locked=false;
        float Prior=-1.f,ShowTools=0.f,ShowCamera=0.f;
        float Tools=1.f,CameraHelp=1.f;
        void Read(float Time,int32 Want,int32 View,int32 Target,bool Hold,bool UsingPad,bool Changing,bool Dynamic)
        {
            if(Prior<0.f||Time<Prior){
                ShowTools=Time+6.4f;
                ShowCamera=Time+7.8f;
            }
            const bool Input=Pad!=UsingPad;
            if(!Dynamic||Want!=Slot||Changing||Input)ShowTools=FMath::Max(ShowTools,Time+2.7f);
            if(!Dynamic||View!=Camera||Target!=Quarry||Hold!=Locked||Input)
                ShowCamera=FMath::Max(ShowCamera,Time+3.2f);
            Tools=1.f-FMath::SmoothStep(ShowTools,ShowTools+.29f,Time);
            CameraHelp=1.f-FMath::SmoothStep(ShowCamera,ShowCamera+.36f,Time);
            Slot=Want;Camera=View;Quarry=Target;Locked=Hold;Pad=UsingPad;Prior=Time;
        }
    };

    struct FList
    {
        float Left,Right,First,Pitch,Half;
        int32 Size;
        float Y(int32 I)const{return First+I*Pitch;}
        int32 Hit(float X,float V)const
        {
            if(X<Left||X>Right)return -1;
            const int32 I=FMath::RoundToInt((V-First)/Pitch);
            return I>=0&&I<Size&&FMath::Abs(Y(I)-V)<=Half?I:-1;
        }
    };
    inline constexpr FList Port{83,532,370,71,31,4};
    inline constexpr FList Orders{84,659,246,67,31,5};
    inline constexpr FList Standby{85,540,313,77,32,4};
    inline constexpr FList Settings{84,698,224,69,32,9};
    inline constexpr FList Report{86,541,630,72,31,2};
    inline constexpr float Sail=656,OrderValue=469,SettingValue=518,SeaCentre=642;
    inline constexpr float AdjustStart=405,AdjustStep=20;
    inline constexpr float TabStart=798,TabWidth=234;
    inline constexpr FList Rack{1188,1540,138,71,34,3};
    inline constexpr int32 Exit=10,Stay=11,Lower=12,Higher=13,Back=20,
        Tabs=30,Confirm=40,Previous=41,Following=42,Handbook=43,RowsUp=44,RowsDown=45,
        SwapBay=50,Motor=51,Clay=52,Animate=53,Reset=54,Hide=55,
        PortBank=56,StarboardBank=57,Prime=58,SelectTool=60,Quality=70;
    inline constexpr bool In(float P,float A,float B){return P>=A&&P<=B;}
    inline int32 Gallery(bool Beast,bool Engine,float X,float Y)
    {
        if(In(X,58,302)){
            if(In(Y,103,149))return SwapBay;
            if(!Beast&&In(Y,152,199))return Motor;
            if(In(Y,740,803))return X<119?Previous:Following;
        }
        if(Engine){
            if(In(Y,109,238)){
                if(In(X,1175,1346))return PortBank;
                if(In(X,1361,1538))return StarboardBank;
            }
            if(In(X,1275,1543)){
                if(In(Y,644,718))return Prime;
                if(In(Y,722,798))return Animate;
            }
        }else if(!Beast){
            const int32 I=Rack.Hit(X,Y);
            if(I>=0)return SelectTool+I;
        }
        if(In(Y,820,897)){
            if(In(X,54,209))return Back;
            if(In(X,742,882))return Clay;
            if(!Engine&&In(X,885,1060))return Animate;
            if(In(X,1072,1250))return Reset;
            if(In(X,1267,1507))return Hide;
        }
        return -1;
    }
    inline int32 Button(EWatch Page,bool Fitting,bool Exiting,float X,float Y,int32 Cursor=0)
    {
        if(Page==EWatch::Title&&Exiting){
            if(In(Y,483,544)){
                if(In(X,553,787))return Exit;
                if(In(X,813,1047))return Stay;
            }
            return -1;
        }
        if(In(Y,819,897)){
            if(Page==EWatch::Title&&!Fitting){
                if(In(X,74,241))return Confirm;
                if(In(X,252,429))return X<300?RowsUp:RowsDown;
                if(In(X,447,717))return X<SeaCentre?Lower:Higher;
            }else if(Page==EWatch::Title||Page==EWatch::Options){
                if(In(X,72,280))return Back;
                if(In(X,286,472))return X<329?RowsUp:RowsDown;
                if(In(X,488,696))return X<544?Previous:Following;
                if(Fitting&&Page==EWatch::Title&&In(X,1300,1530))return Confirm;
            }else if(Page==EWatch::Paused){
                if(In(X,68,277))return Back;
                if(In(X,302,476))return X<352?RowsUp:RowsDown;
                if(In(X,494,717))return Confirm;
                if(In(X,1212,1534))return Handbook;
            }else if(Page==EWatch::Victory||Page==EWatch::Loss){
                if(In(X,69,261))return Confirm;
                if(In(X,267,459))return X<315?RowsUp:RowsDown;
                if(In(X,463,715))return Back;
            }
            return -1;
        }
        if(Page==EWatch::Title){
            if(!Fitting)return Port.Hit(X,Y);
            if(In(X,Orders.Left,Orders.Right)&&In(Y,Sail-35,Sail+35))return 5;
            return Orders.Hit(X,Y);
        }
        if(Page==EWatch::Options){
            if(Cursor==4&&In(Y,557,642))for(int32 I=0;I<3;++I)
                if(In(X,914+178*I,1085+178*I))return Quality+I;
            return Settings.Hit(X,Y);
        }
        if(Page==EWatch::Paused){
            if(In(Y,176,235)&&X>=TabStart&&X<TabStart+3*TabWidth)
                return Tabs+int32((X-TabStart)/TabWidth);
            return Standby.Hit(X,Y);
        }
        if(Page==EWatch::Loss||Page==EWatch::Victory)return Report.Hit(X,Y);
        return -1;
    }
}
