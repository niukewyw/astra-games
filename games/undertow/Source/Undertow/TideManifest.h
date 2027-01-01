#pragma once
#include "Sounding.h"

namespace OceanLog
{
    inline const TCHAR* Frame(int32 Id)
    {
        return Id==0?TEXT("破潮"):Id==1?TEXT("沉岳"):TEXT("掠星");
    }
    inline const TCHAR* Monster(int32 Id)
    {
        return Id==0?TEXT("葬礁"):Id==1?TEXT("鸣渊"):TEXT("螺冕");
    }
    inline const TCHAR* Water(int32 Id)
    {
        return Id==0?TEXT("风暴港"):Id==1?TEXT("白昼冰峡"):TEXT("熔冠列岛");
    }
    inline const TCHAR* Chapter(int32 Id)
    {
        return Id==0?TEXT("最后一班渡轮"):Id==1?TEXT("冰海回声"):TEXT("灰烬航道");
    }
    inline const TCHAR* Formation(int32 Id)
    {
        return Id==0?TEXT("单机迎击    1 × 1"):Id==1?TEXT("孤舰突围    1 × 3"):TEXT("联合防卫    3 × 3");
    }
    inline const TCHAR* Class(int32 Id)
    {
        return Id==0?TEXT("拦截型    /    四转子背部动力舱"):Id==1?TEXT("重装型    /    双肩涵道推进器"):TEXT("高速型    /    双矢量喷口");
    }
    inline const TCHAR* Family(int32 Id)
    {
        return Id==0?TEXT("近岸种    /    骨冠与巨牙"):Id==1?TEXT("深水种    /    鳃帆与长尾"):TEXT("礁栖种    /    螺壳与攻城钳");
    }
    inline const TCHAR* Tool(int32 FrameId,int32 Slot)
    {
        static const TCHAR* const Arsenal[3][3]={
            {TEXT("突进钉索"),TEXT("破舰重剑"),TEXT("三管霰炮")},
            {TEXT("抓钩绞盘"),TEXT("液压重锤"),TEXT("双联深弹炮")},
            {TEXT("脉冲锁链"),TEXT("双弧刃"),TEXT("潮汐电磁炮")}
        };
        return Arsenal[FMath::Clamp(FrameId,0,2)][FMath::Clamp(Slot,0,2)];
    }
    inline int32 Badge(int32 FrameId,int32 Slot){return 21+3*FrameId+Slot;}
    inline const TCHAR* Handling(int32 FrameId,int32 Slot)
    {
        static const TCHAR* const Detail[3][3]={
            {TEXT("咬住目标，收索突进"),TEXT("横向挥斩，击破护甲"),TEXT("三管齐射，近距扩散")},
            {TEXT("锚定机身，拖住目标"),TEXT("举锤重砸，截断冲撞"),TEXT("错时双发，水下引爆")},
            {TEXT("持续通电，干扰蓄力"),TEXT("外切后反向回斩"),TEXT("高速单发，远距精确打击")}
        };
        return Detail[FMath::Clamp(FrameId,0,2)][FMath::Clamp(Slot,0,2)];
    }
    inline FString Equipment(int32 Id)
    {
        return FString::Printf(TEXT("%s  /  %s  /  %s"),Tool(Id,0),Tool(Id,1),Tool(Id,2));
    }
    inline FString Unit(int32 Id)
    {
        return FString::Printf(TEXT("M – 0%d    %s"),Id+1,Frame(Id));
    }
    inline void Mount(FSounding& S)
    {
        S.Left=S.Requested=S.Frame().DefaultTool;
        S.Extension=1.f;S.SwapDelay=S.ChangeTime=0.f;
        S.Engine=FDuctDrive{};
    }
    inline float Stand(const FSounding& S)
    {
        return S.Gallery==0?(S.FrameId==2?41.f:S.FrameId==1?34.f:36.f):(S.BeastId==1?11.f:5.f);
    }
    inline float Distance(const FSounding& S)
    {
        return S.Gallery==0?(S.FrameId==2?161.f:149.f):(S.BeastId==1?159.f:S.BeastId==2?129.f:157.f);
    }
    inline void Inspect(FSounding& S)
    {
        S.EngineView=false;S.Engine.Prime=false;S.Engine.Bank=0;
        S.Orbit=S.Gallery==0?(S.FrameId==1?-152.f:-160.f):(S.BeastId==1?129.f:S.BeastId==2?-141.f:132.f);
        S.Elevation=S.Gallery==0?-2.35f:S.BeastId==2?3.f:S.BeastId==1?4.f:1.f;
        S.Height=Stand(S);
        S.Zoom=Distance(S);
    }
    inline void ShowEngine(FSounding& S)
    {
        S.EngineView=true;S.Anim=true;S.Engine.Prime=false;S.Engine.Bank=0;
        S.Elevation=S.FrameId==1?4.f:2.f;
        S.Height=S.FrameId==1?56.7f:60.f;
        S.Zoom=S.FrameId==1?76.f:S.FrameId==0?34.4f:31.f;
        S.Orbit=S.FrameId==1?-162.f:13.f;
    }
    inline void Bank(FSounding& S,int32 Side)
    {
        if(Side==0||Side==S.Engine.Bank){ ShowEngine(S);return; }
        S.Engine.Bank=Side;
        S.Zoom=S.FrameId==1?50.f:26.f;
        S.Orbit=S.FrameId==1?FRotator::NormalizeAxis(180.f+float(Side)*14.f):-9.f*Side;
        S.Height=S.FrameId==1?56.7f:60.f;
        S.Elevation=S.FrameId==1?5.f:S.FrameId==2?-6.f:1.f;
    }
}
