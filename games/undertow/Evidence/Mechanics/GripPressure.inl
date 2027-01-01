// Replay the fighter's actual t=2 and t=83 commands over a fixed phase grid.
// Mesh witnesses are taken independently of GripOwner, Transit and CapturePalm.
// Every rigid node comes from the visible rig and the same UTH triangle tree.
#include <cstdio>
#include <fstream>
#include <iomanip>
#include "GripWitness.inl"
namespace ClampStudy
{
    struct Audit {
        int Held=0,Over=0,Above=0,Steps=0,At=-1,First=-1,Finish=-1,Spawn=0,Bad=0,Change=0;
        int Ends=0,Between=0,HandEnds=0,HandBetween=0,Load=0,Frozen=0,Still=0,Middle=0,Startup=0,Launch=-1,StartRig=-1,StartBeast=-1;
        double Error=0.,Skin=0.,Drift=0.,Total=0.,Root=0.,HandStep=0.,Speed=0.,Mid=0.,MidSkin=0.;
        double Normal=0.,Tangent=0.,Release=-1.,Opening=-1.,Detach=-1.,Separation=0.,FirstRoot=0.,MotionPeak=0.,ArmSpeed=0.;
        int Clear=-1,PeakTick=-1;
        double PivotSpeed=0.,CuffSpeed=0.,EntryRate=0.,UnlockedStep=0.,BearingGap=0.,Debond=-1.,PeakUnwind=0.;
        Pin Palm,Scale;
        FVector Cached,Handle;
        bool Scored()const{return Steps&&Held>10&&!Change&&Error<.04;}
    };
    struct Screen{
        int Attempts=0,NonEmpty=0,Thrown=0,Scored=0,Through=0,Contacts=0,Open=0,Armed=0,Stopped=0,Startup=0,Play=0;
        int BadPin=0,OnHand=0,Total=0,Flick=0,Air=0,Active=0,Seen=0;
        double Gap=0.,Distance=0.,Travel=0.,Creep=0.,Defect=0.,Worst=0.;
        void Print(int F,int K){
            printf("M%d K%d cases%d grabs%d throws%d held%d strikes%d exact%d live%d denied%d end%d mid%d palm%d joint%.5f skin%.5f fixed%.5f step%.5f badpin%d/%d worst%.5f drift%.5f mean%.5f over04%d samples%d spawn%d initialMid%d fieldMid%d playable%d\n",
                F+1,K+1,Attempts,NonEmpty,Thrown,Total,Armed,Scored,Active,Stopped,Contacts,Through,OnHand,Gap,Distance,Creep,Travel,BadPin,Seen,Defect,Worst,Total?AirSum/Total:0.,Flick,Middle,Open,Startup,Through-Startup,Play);
            fflush(stdout);
        }
        double AirSum=0.,OpeningPeak=0.,PeakRate=0.,PinError=0.,Locked=0.;
        int Middle=0,SelfTests=0,Internal=0,GapFrames=0,Delayed=0,Stall=0,Least=200;
    };
    // Pick both ranges before replaying an action. The only information used
    // is the intersecting display surfaces at rest across the 24 clock phases.
    static double Approach(int Frame,int Type){
        for(double X=50.;X<=88.;X+=.25){
            bool Clear=true;
            for(int I=0;I<24&&Clear;++I){
                FSounding S;S.Clock=float(I)*.49f;
                ActionTrials::Setup(S,Frame,Type,X,0);
                FBody R,K;R.Driver(S);K.Creature(S);
                FTouch Test;
                if(Intersects(R,K,FVector::ZeroVector,Test))Clear=false;
            }
            if(Clear)return X;
        }
        return -1.;
    }
    static int Work(int Frame,int Type,int Id,Screen& Count,std::ofstream& Rows,std::ofstream& Trace,bool Detail,bool Dense,double Near,bool CheckSelf){
        Clearance Cuff;if(CheckSelf)Cuff.Setup(Frame);
        FSounding S;S.Clock=float(Id%24)*.49f;
        const auto Start=S.Clock;
        const double Range=Near+(Id<24?0.:4.);
        ActionTrials::Setup(S,Frame,Type,Range,0);
        auto& P=S.Physics;
        auto& M=P.Motion;
        FBody Drivers[2],Creatures[2],Half,Flow;
        Drivers[0].Driver(S);Creatures[0].Creature(S);
        FTouch Hit;
        Audit A;
        A.Spawn=Intersects(Drivers[0],Creatures[0],FVector::ZeroVector,Hit);
        if(A.Spawn){A.StartRig=Hit.First;A.StartBeast=Hit.Second;}
        bool Linked=false;
        for(int J=0;J<200;++J){
            if(J==82&&!M.Grabs)break;
            auto& Before=Drivers[J&1];auto& Old=Creatures[J&1];
            auto& Current=Drivers[1-(J&1)];auto& Live=Creatures[1-(J&1)];
            const auto Pilot=S.Pilot,Other=S.Foe;
            const FTransform Hand=P.Machine.LeftHand;
            const FQuat Hinge=P.Machine.Elbow[0].GetRotation(),Shoulder=P.Machine.Shoulder[0].GetRotation();
            const auto Brakes=P.Arrests;
            const bool Prior=M.HeldPart>=0;
            FOrder Input;Input.Grab=J==2||J==83;
            ActionTrials::Step(S,Input);
            ++A.Steps;
            Current.Count=0;Current.Driver(S);
            Live.Count=0;Live.Creature(S);
            const bool Held=M.HeldPart>=0&&M.HeldPart<P.Animal.Num;
            const double Step=FVector::Dist2D(Pilot,S.Pilot),Foot=FVector::Dist2D(Other,S.Foe);
            const double WristStep=FVector::Distance(Hand.GetLocation(),P.Machine.LeftHand.GetLocation());
            if(J==0)A.FirstRoot=std::max(Step,Foot);else A.MotionPeak=std::max(A.MotionPeak,std::max(Step,Foot));
            A.HandStep=std::max(A.HandStep,WristStep);
            A.Root=std::max(A.Root,std::max(Step,Foot));
            FTouch Contact;
            const bool Clipped=Intersects(Current,Live,FVector::ZeroVector,Contact);
            Cuff.Test(Current,J,0);
            if(Clipped){++A.Ends;A.HandEnds+=IsPad(Frame,Contact.First);}
            const auto& W=P.Machine.LeftHand;
            const auto PinPos=Held?P.Animal.Point(M.HeldPart,M.Grip):FVector::ZeroVector;
            const auto PadPos=Held?W.TransformPosition(M.HandContact):FVector::ZeroVector;
            double Joint=0.,TrueGap=0.,Fixed=0.;
            if(Held){
                if(!Linked){
                    A.First=J;
                    A.Palm=NearestHand(Current,PadPos);
                    Search(A.Scale,Hulls(Type)->Link[M.HeldPart],M.HeldPart,M.Grip);
                    A.Cached=M.Grip;A.Handle=M.HandContact;
                    if(A.Palm.Link<0||A.Scale.Link<0)return 2;
                    Linked=true;
                }
                ++A.Held;A.Finish=J;A.Load+=M.ImpactArmed;
                if(A.Scale.Link!=M.HeldPart||(A.Cached-M.Grip).Size()>1.e-6||(A.Handle-M.HandContact).Size()>1.e-6)++A.Change;
                Joint=(PadPos-PinPos).Size();
                const auto Witness=NearestHand(Current,PinPos);
                TrueGap=Witness.Error();
                Fixed=(Locate(Current,A.Palm)-Locate(Live,A.Scale)).Size();
                A.Drift=std::max(A.Drift,Fixed);A.Skin=std::max(A.Skin,TrueGap);
                A.Total+=Joint;
                if(Joint>A.Error){
                    A.At=J;A.Error=Joint;
                    const auto N=P.Animal.Link[M.HeldPart].TransformVectorNoScale(A.Scale.Normal);
                    A.Normal=(PadPos-PinPos)|N;
                    A.Tangent=(PadPos-PinPos-N*A.Normal).Size();
                }
                if(Joint>=.04)++A.Over;
                if(Joint>=.5)++A.Above;
                if(P.Arrests>Brakes&&WristStep<1.e-6)++A.Still;else A.Still=0;
                A.Frozen=std::max(A.Frozen,A.Still);
            }
            if(Linked&&Prior&&!Held){
                A.Launch=J;
                A.Release=(Locate(Current,A.Palm)-Locate(Live,A.Scale)).Size();
                A.Detach=NearestHand(Current,Locate(Live,A.Scale)).Error();
                A.Opening=A.Release-(Locate(Before,A.Palm)-Locate(Old,A.Scale)).Size();
                A.Separation=(Locate(Current,A.Palm)-Locate(Before,A.Palm)).Size();
            }
            if(Held||Prior){
                const auto& E=P.Machine.Elbow[0];
                const auto Omega=E.GetRotation().AngularDistance(Hinge)*Hz;
                A.ArmSpeed=std::max(A.ArmSpeed,Hand.GetRotation().AngularDistance(W.GetRotation())*Hz);
                if(!Prior)A.EntryRate=Omega;
                else if(Held&&Omega>A.CuffSpeed){A.CuffSpeed=Omega;A.PeakTick=J;}
                if(Held)A.PivotSpeed=std::max(A.PivotSpeed,P.Machine.Shoulder[0].GetRotation().AngularDistance(Shoulder)*Hz);
                A.BearingGap=std::max(A.BearingGap,ActionTrials::PinDrift(S));
            }
            if(Linked&&!Held&&J<=A.Launch+18){
                const double Distance=(Locate(Current,A.Palm)-Locate(Live,A.Scale)).Size();
                const double PriorGap=(Locate(Before,A.Palm)-Locate(Old,A.Scale)).Size();
                A.PeakUnwind=std::max(A.PeakUnwind,P.Machine.Elbow[0].GetRotation().AngularDistance(Hinge)*Hz);
                if(A.Clear<0&&Distance>.04){
                    A.Clear=J;A.Debond=Distance;A.UnlockedStep=Distance-PriorGap;
                }
            }
            int Walls=0;
            for(int I=1;I<4;I++){
                if(!Dense&&!(Held||Prior))continue;
                Mix(Half,Before,Current,I*.25);
                Mix(Flow,Old,Live,I*.25);
                if(Half.Count&&Flow.Count&&Intersects(Half,Flow,FVector::ZeroVector,Contact)){
                    ++A.Between;A.HandBetween+=IsPad(Frame,Contact.First);++Walls;
                    if(J==0&&A.Spawn)++A.Startup;
                }
                Cuff.Test(Half,J,I);
                ++A.Middle;
                if(Held&&Prior){
                    const auto Mark=Locate(Flow,A.Scale);
                    A.Mid=std::max(A.Mid,(Locate(Half,A.Palm)-Mark).Size());
                    A.MidSkin=std::max(A.MidSkin,NearestHand(Half,Mark).Error());
                }
            }
            if(Detail)Trace<<Frame<<','<<Type<<','<<Id<<','<<J<<','<<M.HeldPart<<','<<M.ThrowTime<<','<<Joint<<','<<TrueGap<<','<<Fixed<<','<<Step<<','<<Foot<<','<<WristStep<<','<<P.ContactSteps<<','<<P.Arrests-Brakes<<','<<Clipped<<','<<Walls<<','<<M.GripTrim<<','<<M.GripRoll<<','<<P.PilotCorrection.Size()<<','<<P.AnimalCorrection.Size()<<','<<M.GrabReach<<','<<W.GetLocation().X<<','<<W.GetLocation().Y<<','<<W.GetLocation().Z<<','<<PinPos.X<<','<<PinPos.Y<<','<<PinPos.Z<<','<<P.Machine.Fingers[0]<<'\n';
        }
        const bool Released=M.Grabs==1&&M.Throws==1&&M.HeldPart<0;
        // A nearby second triangle cannot hide the loss of the one actually
        // caught. Follow the two original material points until the throw,
        // then require separation during the measured 18-tick release window.
        const bool Field=Released&&A.Scored()&&!A.Ends&&A.Between==A.Startup&&A.Palm.Error()<.04&&
            A.Scale.Error()<.00001&&A.Skin<.04&&A.MidSkin<.04&&A.Drift<.04&&A.Mid<.04&&
            A.BearingGap<.0001&&A.Load>0&&A.Launch>0&&A.Clear>=A.Launch;
        const bool Pass=Field&&!A.Spawn&&!A.Between&&!Cuff.Counts[0]&&!Cuff.Counts[1];
        const auto& Rig=Armour[Frame]->Bones;
        Rows<<Frame<<','<<Type<<','<<Id<<','<<Start<<','<<Range<<','<<A.Steps<<','<<A.First<<','<<A.Finish<<','<<M.Grabs<<','<<M.Throws<<','<<A.Held<<','<<A.Load<<','<<P.Arrests<<','<<A.Error<<','<<A.Skin<<','<<A.Drift<<','<<A.Mid<<','<<A.MidSkin<<','<<A.At<<','<<A.Normal<<','<<A.Tangent<<','<<A.Over<<','<<A.Above<<','<<A.Frozen<<','<<A.Change<<','<<A.Spawn<<','<<A.Ends<<','<<A.Between<<','<<A.HandEnds<<','<<A.HandBetween<<','<<A.Root<<','<<A.HandStep<<','<<(Linked?Rig.Id[A.Palm.Link]:"-")<<','<<A.Palm.Face<<','<<(Linked?P.Animal.Id[A.Scale.Link]:"-")<<','<<A.Scale.Face<<','<<(Linked?A.Palm.Error():-1.)<<','<<(Linked?A.Scale.Error():-1.)<<','<<(A.Spawn?Rig.Id[A.StartRig]:"-")<<','<<(A.Spawn?P.Animal.Id[A.StartBeast]:"-")<<','<<A.Startup<<','<<A.FirstRoot<<','<<A.MotionPeak<<','<<A.Launch<<','<<A.Release<<','<<A.Detach<<','<<A.Opening<<','<<A.Separation<<','<<A.ArmSpeed<<','<<A.PivotSpeed<<','<<A.EntryRate<<','<<A.CuffSpeed<<','<<A.PeakTick<<','<<A.PeakUnwind<<','<<A.BearingGap<<','<<A.Clear<<','<<A.Debond<<','<<A.UnlockedStep<<','<<Cuff.Checks<<','<<Cuff.Counts[0]<<','<<Cuff.Counts[1]<<','<<Cuff.When<<','<<(Cuff.First<0?"-":Rig.Id[Cuff.First])<<','<<(Cuff.Which<0?"-":Rig.Id[Cuff.Which])<<','<<Field<<','<<Pass<<'\n';
        ++Count.Attempts;Count.NonEmpty+=M.Grabs>0;Count.Thrown+=Released;
        Count.Scored+=Released&&A.Scored();Count.Stopped+=P.Arrests;
        Count.Startup+=A.Startup;Count.Play+=Field;Count.Total+=A.Held;Count.Armed+=A.Load;Count.Active+=Pass;Count.Open+=A.Spawn;
        Count.Contacts+=A.Ends;Count.Through+=A.Between;Count.OnHand+=A.HandEnds+A.HandBetween;
        Count.Gap=std::max(Count.Gap,A.Error);Count.Distance=std::max(Count.Distance,A.Skin);
        Count.Creep=std::max(Count.Creep,A.Drift);Count.Travel=std::max(Count.Travel,A.Root);
        Count.AirSum+=A.Total;Count.Flick+=A.Over;Count.Middle+=A.Middle;
        Count.SelfTests+=Cuff.Checks;Count.Internal+=Cuff.Counts[0]+Cuff.Counts[1];
        Count.OpeningPeak=std::max(Count.OpeningPeak,A.UnlockedStep);
        Count.PeakRate=std::max(Count.PeakRate,A.CuffSpeed);Count.PinError=std::max(Count.PinError,A.BearingGap);
        Count.Locked=std::max(Count.Locked,std::max(A.Mid,A.Drift));
        Count.Stall=std::max(Count.Stall,A.Frozen);Count.Least=std::min(Count.Least,A.Held);
        Count.GapFrames=std::max(Count.GapFrames,A.Clear-A.Launch);Count.Delayed+=A.Launch>=0&&A.Clear<0;
        if(Linked){
            ++Count.Seen;
            Count.BadPin+=A.Palm.Error()>=.04||A.Scale.Error()>=.00001;
            Count.Defect=std::max(Count.Defect,std::max(A.Palm.Error(),A.Scale.Error()));
            Count.Worst=std::max(Count.Worst,A.MidSkin);
        }
        Rows.flush();return !Pass;
    }
}
int main(int argc,char** argv){
    std::string Mode=argc>1?argv[1]:"pressure31";
    if(Mode.rfind("pressure",0)!=0)return SharedDiagnosticsMain(argc,argv);
    for(int I=0;I<3;I++)if(!Carapace::Prepare(I)||!Carapace::PrepareMachine(I)||!Carapace::PrepareHarbour(I))return 2;
    const std::string Base=std::string(argv[2])+"/"+Mode;
    std::ofstream Rows(Base+".csv"),Trace(Base+"_steps.csv");
    if(!Rows||!Trace)return 2;
    Rows<<std::setprecision(10)<<"frame,beast,id,clock,range,steps,first,last,grabs,throws,held,lift,arrests,anchor,pad,fixed,midfixed,midpad,at,normal,tangent,over04,over50,still,change,spawn,end,between,endhand,midhand,root,wrist,hand,handFace,bone,boneFace,handErr,boneErr,startRig,startK,initialMid,firstRoot,movePeak,releaseTick,releaseFixed,releaseNearest,opening,handStep,turn,shoulder,entryRate,cuff,cuffTick,unwind,pinDrift,clearTick,opened,openStep,selfChecks,selfEnd,selfMid,selfQuarter,cuffPart,chassisPart,playing,pass\n";
    Trace<<std::setprecision(10)<<"frame,beast,id,tick,held,throw,anchor,pad,fixed,pilot,animal,wrist,press,arrests,clipped,between,trim,roll,pc,kc,reach,hx,hy,hz,px,py,pz,fingers\n";
    int Fail=0,Count=0;
    const bool CheckSelf=Mode.rfind("pressurebody",0)==0;
    if(CheckSelf)Mode.erase(8,4);
    const bool Open=Mode.rfind("pressureopen",0)==0;
    const bool Scan=Mode=="pressurescan";
    if(Open)Mode.erase(8,4);
    const bool All=Mode=="pressure"||Mode=="pressureall"||Scan;
    const bool Short=Mode=="pressurequick";
    for(int F:{2,1,0})for(int K=0;K<3;K++){
        if(!All&&!Short&&Mode.substr(8,2)!=std::to_string(F+1)+std::to_string(K+1))continue;
        const double Near=Open||Scan?ClampStudy::Approach(F,K):50.;
        if(Near<0.)return 3;
        if(Open||Scan)printf("Launch M%d K%d %.2f %.2f\n",F+1,K+1,Near,Near+4.);
        if(Scan){++Count;continue;}
        ClampStudy::Screen Score;
        for(int I=0;I<48;I++){
            if(!All&&!Short&&Mode.size()>10&&I!=std::stoi(Mode.substr(10)))continue;
            if(Short&&I%4!=0)continue;
            Fail+=ClampStudy::Work(F,K,I,Score,Rows,Trace,!All&&!Short,!Short,Near,CheckSelf);
            ++Count;
        }
        Score.Print(F,K);
        printf("Grip M%d K%d minHeld%d peakFixed%.6f still%d cuffRad%.3f pin%.7f openBy%d missing%d openStep%.4f selfTests%d selfFault%d\n",
            F+1,K+1,Score.Least,Score.Locked,Score.Stall,Score.PeakRate,Score.PinError,Score.GapFrames,
            Score.Delayed,Score.OpeningPeak,Score.SelfTests,Score.Internal);
    }
    printf("Pressure grid sampled%d failed%d\n",Count,Fail);
    return !Count?2:Fail?1:0;
}
