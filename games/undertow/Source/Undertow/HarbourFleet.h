#pragma once

#include "HarbourFX.h"
#include "Tactical.h"

namespace UndertowFX
{
    // Contact history is indexed by physical identity, never by the current
    // lock slot. Tactical switches exchange the occupants of the latter.
    constexpr int32 BodiesPerSide=3;
    constexpr int32 ToolStride=40;
    constexpr int32 BodyStride=2*FAbyssBind::Capacity+2;
    constexpr int32 FirstTool=8;
    constexpr int32 FirstBody=FirstTool+BodiesPerSide*ToolStride;
    constexpr int32 FootprintCount=FirstBody+BodiesPerSide*BodyStride;
    constexpr int32 YardStride=8;
    constexpr int32 YardAnimal=BodiesPerSide*YardStride;
    constexpr int32 YardCount=YardAnimal+BodiesPerSide*FAbyssBind::Capacity;

    struct FHarbourActors
    {
        const FSounding* Operators[BodiesPerSide]={};
        const FSounding* Creatures[BodiesPerSide]={};
        explicit FHarbourActors(const FTideStage& Stage,const FSounding& Leader)
        {
            auto Controller=[&](const FSounding& A){
                if(A.FrameId>=0 && A.FrameId<BodiesPerSide)Operators[A.FrameId]=&A;
            };
            auto Animal=[&](const FSounding& A){
                if(A.BeastId>=0 && A.BeastId<BodiesPerSide)Creatures[A.BeastId]=&A;
            };
            if(Stage.Fleet && Stage.Fleet->Engaged && Leader.Formation && Leader.Physics.Ready){
                for(const auto& Contact:Stage.Fleet->Tracks)Animal(Contact);
                for(int32 J=0;J<Stage.Fleet->Friends;++J)Controller(Stage.Fleet->Escorts[J]);
            }
            Controller(Leader);Animal(Leader);
        }
        const FSounding& OperatorFor(const FCue& Cue,const FSounding& Fallback)const
        {
            return Cue.Emitter>=0 && Cue.Emitter<BodiesPerSide && Operators[Cue.Emitter]?*Operators[Cue.Emitter]:Fallback;
        }
        const FSounding& CreatureFor(const FCue& Cue,const FSounding& Fallback)const
        {
            return Cue.Creature>=0 && Cue.Creature<BodiesPerSide && Creatures[Cue.Creature]?*Creatures[Cue.Creature]:Fallback;
        }
        static bool Submerged(const FSounding& Contact)
        {
            return !Contact.Physics.Ready || (Contact.Boss<=0.f && Contact.MoveTime>4.7f);
        }
    };
}
