// Independent read-only witness for an autonomous M02 wingman. The 40 s
// horizon is fixed up front. The 2,340-step historical check is unchanged.
// Material points belong to the original live creature, never its escort copy.
#pragma once
namespace WingGrip {
    struct Voyage {
        using Body=Carapace::Pressure::FBody;
        ClampStudy::Pin Finger,Shell;
        ClampStudy::Clearance Cuff;
        FVector Seat=FVector::ZeroVector,Socket=FVector::ZeroVector;
        Body Pilot[2],Animal[2][3],Sub,Flow;
        int Track=-1,Part=-1,ThrowCount=0,LetGo=-1,Clear=-1,First=-1,Last=-1;
        int Checks=0,EndHits=0,MidHits=0,Errors=0,Starts=0,Drops=0,Separated=0;
        double Skin=0.,Inside=0.,Mark=0.,Pad=0.,Pin=0.,Release=0.,Exit=0.;
        void Record(FSounding& S,FTactical& T,int Index){
            auto& A=T.Pilot(S,1);
            Pilot[Index]={};Pilot[Index].Driver(A);
            for(int K=0;K<3;++K){
                Animal[Index][K]={};
                Animal[Index][K].Creature(T.Contact(S,K));
            }
        }
        void Begin(FSounding& S,FTactical& T){
            Cuff.Setup(1);
            Record(S,T,0);
        }
        void Step(FSounding& S,FTactical& T,int J){
            auto& A=T.Pilot(S,1);
            auto& M=A.Physics.Motion;
            const int Previous=J&1,Current=1-Previous;
            Record(S,T,Current);
            const bool Was=Part>=0,Now=M.HeldPart>=0;
            if(!Was&&!Now&&Track<0)return;
            if(!Was&&Now){
                if(Track>=0)++Errors;
                First=J;
                Track=T.Engage[1];Part=M.HeldPart;
                if(Track<0||Track>=3||Part>=T.Contact(S,Track).Physics.Animal.Num){++Errors;Track=Part=-1;return;}
                Seat=M.Grip;Socket=M.HandContact;ThrowCount=M.Throws;
                Finger=ClampStudy::NearestHand(Pilot[Current],A.Physics.Machine.LeftHand.TransformPosition(Socket));
                Shell={};
                ClampStudy::Search(Shell,Carapace::Hulls(Track)->Link[Part],Part,Seat);
                if(Finger.Link<0||Shell.Link<0||Finger.Error()>=.04||Shell.Error()>=.00001){++Errors;Track=Part=-1;return;}
                ++Starts;Clear=LetGo=-1;
            }
            const auto& Carrier=Pilot[Current];
            const auto& Target=Animal[Current][Track];
            const auto& Live=T.Contact(S,Track);
            if(Now){
                Last=J;
                if(T.Engage[1]!=Track||M.HeldPart!=Part||A.BeastId!=Track||
                   (Seat-M.Grip).Size()>1.e-7||(Socket-M.HandContact).Size()>1.e-7)++Errors;
                Pin=std::max(Pin,ActionTrials::PinDrift(A));
                Pad=std::max(Pad,(A.Physics.Machine.LeftHand.TransformPosition(Socket)-Live.Physics.Animal.Point(Part,Seat)).Size());
            }
            for(int Q=1;Q<=4;++Q){
                if(Q<4){
                    ClampStudy::Mix(Sub,Pilot[Previous],Carrier,.25*Q);
                    ClampStudy::Mix(Flow,Animal[Previous][Track],Target,.25*Q);
                }
                const Body& Hand=Q<4?Sub:Carrier;
                const Body& Beast=Q<4?Flow:Target;
                Carapace::Pressure::FTouch Contact;
                if(Intersects(Hand,Beast,FVector::ZeroVector,Contact))++(Q==4?EndHits:MidHits);
                Cuff.Test(Hand,J,Q%4);++Checks;
                if(Now&&(Was||Q==4)){
                    const double Gap=(ClampStudy::Locate(Hand,Finger)-ClampStudy::Locate(Beast,Shell)).Size();
                    auto& Worst=Q==4?Skin:Inside;
                    Worst=std::max(Worst,Gap);
                }
            }
            if(Was&&!Now){
                const auto& Hit=A.Physics.LastDamage;
                if(M.Throws!=ThrowCount+1||Hit.Surface!=Part||(Hit.Local-Seat).Size()>1.e-7)++Errors;
                Mark=std::max(Mark,std::max((M.ReleasePoint-Hit.At).Size(),(A.LastStrike-Hit.At).Size()));
                Release=std::max(Release,(Live.Physics.Animal.Point(Part,Seat)-Hit.At).Size());
                LetGo=J;++Drops;Part=-1;
            }
            if(!Now){
                const double Gap=(ClampStudy::Locate(Carrier,Finger)-ClampStudy::Locate(Target,Shell)).Size();
                if(Clear<0&&Gap>.04){
                    Clear=J;Exit=std::max(Exit,Gap);++Separated;
                    printf("VOYAGE release M2/K%d material %d/%d caught%d end%d release%d firstClear%d distance%.6f\n",
                        Track+1,Finger.Face,Shell.Face,First,Last,LetGo,Clear,Gap);
                }
                if(J>=LetGo+18){if(Clear<0)++Errors;Track=-1;}
            }
        }
        int Result()const{
            const int Internal=Cuff.Counts[0]+Cuff.Counts[1];
            const bool OK=Starts>0&&Starts==Drops&&Separated==Drops&&Part<0&&Track<0&&!Errors&&
                !EndHits&&!MidHits&&!Internal&&Skin<.04&&Inside<.04&&Pad<.04&&Pin<.0001&&Mark<1.e-6&&Release<.04;
            printf("%s voyage grips%d releases%d separated%d samples%d end%d mid%d self%d pad%.6f skin%.6f inside%.6f pin%.8f event%.6f world%.6f firstGap%.6f errors%d\n",
                OK?"OK":"FAIL",Starts,Drops,Separated,Checks,EndHits,MidHits,Internal,Pad,Skin,Inside,Pin,Mark,Release,Exit,Errors);
            return !OK;
        }
    };
}
