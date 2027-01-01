#include "Tactical.h"
#include "Misc/FileHelper.h"

bool RunFlotillaTrials(const FString& Path)
{
    FString Rows(TEXT("scenario,formation,machine,first,sea,fps,policy,result,time,health,hull,defeated,manual,auto,incidental,assists,steps\n"));
    FString Suite;
    FParse::Value(FCommandLine::Get(),TEXT("TideQA="),Suite);
    const bool Focus=Suite==TEXT("fleetscope");
    int32 Selection=0;
    if(Focus&&!FParse::Value(FCommandLine::Get(),TEXT("FleetRoute="),Selection))return false;
    int32 Played=0;
    int32 Checks=0,Errors=0;
    auto Verify=[&](bool OK,const TCHAR* Message){
        ++Checks;
        if(!OK){++Errors;UE_LOG(LogTemp,Error,TEXT("FLEET failure %s"),Message);}
    };
    auto Launch=[&](FSounding& S,FTactical& T,int32 M,int32 K,int32 Size,int32 Level){
        S.Formation=Size;S.Opt.Level=Level;S.FrameId=M;S.BeastId=K;
        S.Reset(EWatch::Battle);T.Begin(S);S.Cues.Reset();
    };
    {
        FTactical T;FSounding S;
        Launch(S,T,0,0,2,1);
        S.Engine.RPM[0]=54.f;S.Engine.RPM[1]=47.f;
        S.Left=S.Requested=0;
        S.Linked=true;S.Physics.Line.Link=5;S.Physics.Line.Load=.38f;
        S.Physics.Shot.Flying=true;S.Physics.Shot.Velocity=FVector(773,0,0);
        S.Boss=900.f;S.Health=65;S.Shell=82;
        const auto First=S.Foe;
        auto& E=T.Contact(S,1);
        E.Boss=415;E.Strain=29;E.FoeYaw=171;
        Verify(T.Cycle(S)&&!S.Linked&&S.Physics.Line.Link==-1,TEXT("switch releases attachment"));
        Verify(S.BeastId==1&&S.Boss==415&&S.Strain==29.f&&S.FoeYaw==171.f,TEXT("identity and physical guard survive switch"));
        Verify(T.Contact(S,0).Boss==900&&T.Contact(S,0).Foe.Equals(First,.001),TEXT("original contact transferred intact"));
        Verify(S.Shell==82&&S.Health==65&&S.Engine.RPM[0]==54.f&&S.Engine.RPM[1]==47.f&&S.Left==0,TEXT("pilot, turbines and hull do not swap"));
        Verify(S.Physics.Shot.Flying&&S.Physics.Shot.Velocity.X==773,TEXT("ballistic continuity"));
        S.Physics.Shot.Flying=false;
        S.Change(EWatch::Paused);
        auto Wing=T.Escorts[0].Pilot,Target=T.Tracks[1].Foe;
        for(int I=0;I<100;I++)T.Update(S,1.f/41.f,FOrder());
        Verify(T.Escorts[0].Pilot.Equals(Wing,.0001)&&T.Tracks[1].Foe.Equals(Target,.0001)&&S.Elapsed==0,TEXT("pause whole world"));
        S.Change(EWatch::Battle);
        auto K=S.BeastId;
        S.Boss=0;
        T.Update(S,.01f,FOrder());
        Verify(T.Sunk==1&&S.BeastId!=K&&S.Page==EWatch::Battle&&S.Opt.Survived==0,TEXT("no premature victory"));
        S.Boss=0;
        T.Update(S,.01f,FOrder());
        Verify(T.Sunk==2&&S.Page==EWatch::Battle,TEXT("third target required"));
        S.Boss=0;
        T.Update(S,.01f,FOrder());
        Verify(T.Sunk==3&&S.Page==EWatch::Victory&&S.Opt.Survived==1&&S.Goal&&S.Score>0,TEXT("last hit awards one score"));
        T.Update(S,.05f,FOrder());
        Verify(S.Opt.Survived==1,TEXT("single settlement"));
        T.Leave(S);Verify(!T.Engaged&&S.BeastId==0,TEXT("retry preserves opening target"));
    }
    {
        FTactical T;FSounding S;
        Launch(S,T,1,2,1,0);
        S.Shock=1.f;
        S.Foe=S.Pilot+FVector(62,0,0);
        T.Tracks[0].Foe=S.Pilot+FVector(0,61,0);
        T.Tracks[1].Foe=S.Pilot+FVector(0,-61,0);
        const float Max=S.Boss;
        T.Update(S,.05f,FOrder());
        Verify(T.SideHits==2&&S.Hits==3&&S.Boss<Max&&T.Tracks[1].Boss<Max,TEXT("radial discharge hits all three"));
        T.Cycle(S);
        for(int I=0;I<18;I++)T.Update(S,1.f/60.f,FOrder());
        Verify(S.Hits==3,TEXT("lock change cannot duplicate discharge"));
    }
    {
        FSounding S,Base;FTactical T;
        Launch(S,T,2,1,2,0);
        Base.Opt.Level=0;Base.Reset(EWatch::Battle);
        for(int I=0;I<119;I++){
            T.Update(S,1.f/119.f,FOrder());Base.Update(1.f/119.f,FOrder());
        }
        Verify(FVector::Distance(S.Boat,Base.Boat)<.002,TEXT("one convoy tick per substep"));
        Verify(S.Engine.RPM[0]>0.f&&T.Escorts[0].Engine.RPM[0]>0.f&&T.Escorts[1].Engine.RPM[1]>0.f,TEXT("three independent engines"));
        S.Shell=0;T.Update(S,.02f,FOrder());
        Verify(S.Page==EWatch::Loss&&!S.Goal,TEXT("loss on convoy destruction"));
    }
    int32 Wins[3]{},Lost[3]{},IdleLosses[3]{};
    int32 Side=0,Support=0;
    for(int32 Size=1;Size<=2;Size++)for(int32 Id=0;Id<3;Id++)for(int Type=0;Type<4;Type++){
        FTactical T;FSounding S;
        const int32 Route=Size*100+Id*10+Type;
        if(Focus&&Route!=Selection)continue;
        const int K=(Id+Type)%3;
        ++Played;
        int Level=Type==0?1:Type-1;
        const int Fps=Id==0?30:Id==1?60:97;
        S.Region=(Id+Size)%3;
        Launch(S,T,Id,K,Size,Level);
        int Frames=0,ErrorsAtStart=Errors;
        int32 Slow=0,PeakFrame=0;
        double PeakMs=0.;
        FString Timings=TEXT("frame,ms,elapsed,health,hull,sunk,active,stops,lost,grips,span,mode,x,y,z\n");
        const auto BenchFile=Path/FString::Printf(TEXT("speed-%d.csv"),Route);
        const auto Flush=[&](){
            if(!Timings.IsEmpty()){
                FFileHelper::SaveStringToFile(Timings,*BenchFile,FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM,
                    &IFileManager::Get(),FILEWRITE_Append);
                Timings.Reset();
            }
        };
        if(Focus)FFileHelper::SaveStringToFile(FString(),*BenchFile);
        bool Stable=true;
        while(Frames++<Fps*275&&S.Page==EWatch::Battle){
            auto O=S.Autopilot(Type!=0);
            if(Type&&Size==1){
                for(const auto& Other:T.Tracks)if(Other.Boss>0&&(Other.Cargo||Other.Windup()>.65f)){
                    if(Other.Windup()>.65f&&FVector::Dist2D(S.Pilot,Other.Foe)<105.f)O.Anchor=true;
                }
            }
            const double Start=FPlatformTime::Seconds();
            T.Update(S,1.f/Fps,O);S.Cues.Reset();
            const double Ms=(FPlatformTime::Seconds()-Start)*1000.;
            if(Ms>PeakMs){PeakFrame=Frames;PeakMs=Ms;}
            int32 Live=0,Stops=0,LostLines=0,BrokenGrips=0;
            for(int I=0;I<=T.Friends;++I){
                const auto& P=T.Pilot(S,I).Physics;
                if(P.Line.Live)Live|=1<<I;
                Stops+=P.GuideArrests;LostLines+=P.GuideFails;
                BrokenGrips+=P.Motion.LostPins;
            }
            if(Focus){
                const auto& Cable=S.Physics.Line;
                Timings+=FString::Printf(TEXT("%d,%.5f,%.6f,%.3f,%.3f,%d,%d,%d,%d,%d,%.5f,%d,%.5f,%.5f,%.5f\n"),
                    Frames,Ms,S.Elapsed,S.Health,S.Shell,T.Sunk,Live,Stops,LostLines,BrokenGrips,Cable.Shoe.Span,
                    int32(S.Move),Cable.Hook.X,Cable.Hook.Y,Cable.Hook.Z);
                if(Frames%Fps==0||Ms>=50.)Flush();
            }
            if(LostLines||BrokenGrips){
                UE_LOG(LogTemp,Error,TEXT("FLEET unresolved route %d frame %d step %.6f lost %d pins %d"),
                    Route,Frames,S.Elapsed,LostLines,BrokenGrips);
                Stable=false;
                break;
            }
            if(Ms>=60.){
                ++Slow;
                if(Slow<=4||Slow%120==0)UE_LOG(LogTemp,Display,
                    TEXT("TIDE timing %d frame %d %.3fms t %.3f live %d stops %d lost %d pins %d"),
                    Route,Frames,Ms,S.Elapsed,Live,Stops,LostLines,BrokenGrips);
            }
            if(Frames%Fps==0){
                Stable&=S.Physics.Ready&&!S.Pilot.ContainsNaN()&&!S.Boat.ContainsNaN();
                int32 Seen=0;
                for(int J=0;J<3;J++){
                    const auto& E=T.Contact(S,J);
                    Seen|=1<<E.BeastId;
                    Stable&=J==E.BeastId&&!E.Foe.ContainsNaN()&&E.Physics.Animal.Variant==J;
                }
                for(int I=0;I<T.Friends;I++)Stable&=!T.Escorts[I].Pilot.ContainsNaN();
                Stable&=Seen==7;
                if(!Stable)break;
            }
        }
        if(Focus)Flush();
        UE_LOG(LogTemp,Display,TEXT("TIDE meter %d peak %.3f frame %d slow %d"),Route,PeakMs,PeakFrame,Slow);
        Verify(Stable,TEXT("finite poses, valid IDs and seated contacts"));
        Verify(!S.Playing(),TEXT("encounter finished"));
        Verify(S.Goal==(T.Sunk==3&&S.Health>0&&S.Shell>0),TEXT("victory only with pilot and ferry"));
        if(Type){
            if(S.Goal)Wins[Size]++;else if(!S.Playing())Lost[Size]++;
            Side+=T.SideHits;Support+=T.AssistHits;
        }else if(!S.Playing()&&!S.Goal)IdleLosses[Size]++;
        Rows+=FString::Printf(TEXT("%s,%d,%d,%d,%d,%d,%d,%s,%.3f,%.2f,%.2f,%d,%d,%d,%d,%d,%d\n"),
            ErrorsAtStart==Errors?TEXT("ok"):TEXT("fail"),Size,Id,K,Level,Fps,Type,S.Goal?TEXT("win"):S.Playing()?TEXT("timeout"):TEXT("loss"),S.Elapsed,S.Health,S.Shell,T.Sunk,T.Manual,T.Automatic,T.SideHits,T.AssistHits,Frames);
        UE_LOG(LogTemp,Display,TEXT("TIDE squad %d M%d K%d policy %d %s t%.1f hp%.1f ship%.1f sunk%d support%d sides%d"),Size,Id,K,Type,
            S.Goal?TEXT("won"):S.Playing()?TEXT("timeout"):TEXT("lost"),S.Elapsed,S.Health,S.Shell,T.Sunk,T.AssistHits,T.SideHits);
    }
    if(Focus){
        if(Played!=1)return false;
        FFileHelper::SaveStringToFile(Rows,*(Path/TEXT("formation.csv")),FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
        UE_LOG(LogTemp,Display,TEXT("TIDE fleetscope %d checks %d failures %d"),Selection,Checks,Errors);
        return Errors==0;
    }
    Verify(Side>0&&Support>0,TEXT("side attacks and wingmen participate"));
    Verify(Wins[1]&&Wins[2],TEXT("both formations winnable"));
    Verify(IdleLosses[1]&&IdleLosses[2],TEXT("idle cannot win both formations by default"));
    FFileHelper::SaveStringToFile(Rows,*(Path/TEXT("formation.csv")),FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
    UE_LOG(LogTemp,Display,TEXT("TIDE squad checks %d failures %d active 1v3=%d/%d 3v3=%d/%d idle losses %d/%d"),Checks,Errors,
        Wins[1],Wins[1]+Lost[1],Wins[2],Wins[2]+Lost[2],IdleLosses[1],IdleLosses[2]);
    return Errors==0;
}
