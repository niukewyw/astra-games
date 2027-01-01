#include "TideAudio.h"
#include "Engine/World.h"
#include "Audio.h"
#include "Kismet/GameplayStatics.h"
#include "Misc/Paths.h"
#include "Misc/FileHelper.h"
#include "HAL/FileManager.h"

namespace Hydrophone
{
    void Header(FArchive& F,int32 Frames){
        auto Word=[&](uint32 W){F.Serialize(&W,4);};
        auto Short=[&](uint16 W){F.Serialize(&W,2);};
        Word(0x46464952); Word(Frames*4+36); Word(0x45564157);
        Word(0x20746D66);Word(16);Short(1);Short(2);Word(48000);Word(192000);Short(4);Short(16);
        Word(0x61746164);Word(Frames*4);
    }
    float Stop(float Y)
    {
        const float X=FMath::Abs(Y);
        if(X<.68f)return Y;
        const float D=X-.68f;
        return FMath::Sign(Y)*(.68f+D/(1.f+3.26f*D));
    }
}
bool FTideAudio::Start(UWorld* World,const FString& Capture)
{
    if(!World||(!World->AllowAudioPlayback()&&Capture.IsEmpty()))return false;
    FString Bank=FPaths::ProjectContentDir()/TEXT("Payload/hydrophone.uta");
    if(!FFileHelper::LoadFileToArray(Data,*Bank)||Data.Num()<12||FMemory::Memcmp(Data.GetData(),"UTA2",4)!=0){
        UE_LOG(LogTemp,Warning,TEXT("TIDE audio bank unavailable"));return false;
    }
    int32 Count=0,Frequency=0;
    FMemory::Memcpy(&Frequency,&Data[4],4);FMemory::Memcpy(&Count,&Data[8],4);
    if(Count<4||Count>80||Frequency!=Rate)return false;
    int32 Pos=12;
    for(int32 I=0;I<Count;I++){
        if(Data.Num()-Pos<28||Data[Pos+23]!=0)return false;
        const ANSICHAR* Name=reinterpret_cast<const ANSICHAR*>(&Data[Pos]);
        FName Key(ANSI_TO_TCHAR(Name));
        int32 Size=0;FMemory::Memcpy(&Size,&Data[Pos+24],4);
        Pos+=28;
        if(Size<2||Size>(Data.Num()-Pos)/4)return false;
        Clips.Add(Key,FClip{Pos,Size});
        Pos+=Size*4;
    }
    Gale.Clip=Clips.FindRef("Gale");Cab.Clip=Clips.FindRef("Cab");Cover.Clip=Clips.FindRef("Cover");
    Battle.Clip=Clips.FindRef("Sortie");Loss.Clip=Clips.FindRef("Loss");Relief.Clip=Clips.FindRef("Relief");
    if(!Capture.IsEmpty()){
        Writer.Reset(IFileManager::Get().CreateFileWriter(*Capture));
        if(!Writer)return false;
        Hydrophone::Header(*Writer,0);
    }
    if(World->AllowAudioPlayback()){
        Stream.Reset(NewObject<USoundWaveProcedural>(GetTransientPackage()));
        Stream->SetSampleRate(Rate); Stream->NumChannels=2;
        Stream->Duration=INDEFINITELY_LOOPING_DURATION;
        Stream->bLooping=false;
        Stream->bProcedural=true;
        Device.Reset(UGameplayStatics::CreateSound2D(World,Stream.Get(),1.f,1.f,0.f,nullptr,false,false));
    }
    UE_LOG(LogTemp,Display,TEXT("TIDE audio bank %d cues, device %d, capture %d"),Clips.Num(),Device.IsValid(),Writer.IsValid());
    return Writer.IsValid()||Device.IsValid();
}
void FTideAudio::End()
{
    if(Device.IsValid()){Device->Stop();Device->DestroyComponent();Device.Reset();}
    Stream.Reset();
    if(Writer){
        Writer->Seek(0);Hydrophone::Header(*Writer,int32(Written));
        Writer->Close();Writer.Reset();
    }
    if(Clips.Num())UE_LOG(LogTemp,Display,TEXT("TIDE audio %.2f s, %d events, peak %.3f, refills %d"),Cursor/48000.,Spawned,Peak,Missed);
}
void FTideAudio::Update(const FSounding& S,FVector Eye,FVector Side,bool Cockpit,int32 Samples)
{
    if(!Device.IsValid()&&!Writer)return;
    using B=EBeat;
    const bool Alert=S.Playing();
    const bool Paused=S.Page==EWatch::Paused||(S.Page==EWatch::Options&&S.Back==EWatch::Paused);
    const FName Next=(Alert||Paused)?FName("Sortie"):S.Page==EWatch::Victory?FName("Relief"):S.Page==EWatch::Loss?FName("Loss"):FName("Cover");
    if(Playback!=Next){
        if(Next=="Sortie"){ Battle.Position=0;WarnTime=0; }
        if(Next=="Relief")Relief.Position=0;
        if(Next=="Loss")Loss.Position=0;
        if(Next=="Cover")for(auto& V:Voices)if(!V.UI)V.Stolen=true;
        Playback=Next;
    }
    auto Play=[&](FName Id,FVector At,float Power,float Speed,bool DirectSound,float Lag=0.f,bool UI=false){
        const auto* Entry=Clips.Find(Id);
        if(!Entry||Power<.001f||Voices.Num()>=48)return;
        auto& V=Voices.AddDefaulted_GetRef();
        V.Name=Id;V.Clip=*Entry;
        // Cockpit-borne vibration arrives through the frame. Remote sources travel through air.
        const FVector To=At-Eye;
        const double D=DirectSound?0.:To.Size();
        V.Pan=DirectSound?0.f:float((To.GetSafeNormal()|Side)*.83);
        V.Gain=Power/float(1.+FMath::Max(0.,D-35.)*.0033);
        V.Speed=Speed*Dice.FRandRange(.969f,1.032f);
        V.LP=DirectSound?1.f:float(1./(1.+.0025*D));
        V.Delay=FMath::RoundToInt((Lag+D/343.)*Rate);
        V.UI=UI;
        Spawned++;
    };
    for(auto& C:S.Cues){
        const FVector P=C.At;
        const bool Local=C.Emitter<0||C.Emitter==S.FrameId;
        const int M=C.Emitter<0?S.FrameId:C.Emitter;
        const int K=C.Creature<0?S.BeastId:C.Creature;
        const float RigRate=M==0?1.f:M==1?.838f:1.21f;
        const float VoiceRate=K==0?.879f:K==1?1.232f:.696f;
        float A=FMath::Clamp(C.Size,.03f,1.6f);
        switch(C.Kind){
        case B::Boot:Play("Touch",P,.68f,.89f,true,0,true);Play("Motor",P,.5f,.76f,true);break;
        case B::Step:
            Play("Tread",P,(M==1?.63f:.49f)*A,.78f*RigRate,Local,.015f);
            Play("Foam",P,.23f*A,1.31f,false);break;
        case B::Launch:
            Play(M==0?"LanceDrop":M==1?"Claw":"Spider",P,.86f*A,.97f*RigRate,Local);
            Play("Throw",P,.38f*A,1.14f*RigRate,Local);break;
        case B::Catch:Play("Hammer",P,.84f,.83f,false);Play("LatchA",P,.37f,1.07f,true,.017f);break;
        case B::Snapped:Play("LatchA",P,.65f*A,1.15f,true);break;
        case B::Servo:Play("Motor",P,.42f*A,RigRate*(A>.81f?1.17f:1.76f),Local);break;
        case B::Strike:Play("Hammer",P,.53f*A,1.07f*RigRate,Local);Play("Throw",P,.31f*A,.86f*RigRate,Local);break;
        case B::Crash:
            if(C.Weapon==1){
                if(M==0)Play("Sever",P,.87f*A,.914f,false);
                if(M==1)Play("Anchor",P,.59f*A,.618f,false,.052f);
                if(M==2)Play("Sever",P,.58f*A,1.451f,false);
            }
            Play("Hammer",P,(C.Weapon==2?.42f:.72f)*A,.76f,false);
            if(C.Weapon!=2||C.Tube==0)Play("Tread",P,.56f*A,1.14f,false,.04f);
            if(!S.Saved && FVector::DistSquared2D(P,S.Boat)<360.)Play("Alarm",P,.72f,1.f,true,.19f,true);
            Impact=.37f;break;
        case B::Flesh: Play("Wound",P,.81f,1.02f,false);break;
        case B::Roar:
            Play("Bellow",P,A*.91f,VoiceRate,false);
            if(K==2)Play("Wound",P,A*.45f,.63f,false,.096f);
            if(K==1)Play("Wave",P,A*.18f,1.71f,false,.13f);
            break;
        case B::Dive: Play("Foam",P,.68f,.72f,false);break;
        case B::Splash:Play("Foam",P,.47f*A,FMath::Clamp(1.34f-A*.34f,.7f,1.33f),false);break;
        case B::Strain: Play("Reel",P,.42f*A,.76f,true);break;
        case B::Hurt: Play("Anchor",P,.87f,.81f,true);Play("Tread",P,.46f,.62f,true,.124f);Impact=.57f;break;
        case B::Ring:Play("Wave",P,.92f*A,.89f*VoiceRate,false);break;
        case B::Brace:Play("Anchor",P,.55f*A,.88f,true);break;
        case B::Pulse:Play("Wave",P,.86f,1.24f,true);Impact=.5f;break;
        case B::Dying:
            if(S.Page==EWatch::Loss)Play("Thunder",P,.83f,.93f,true);
            else Play("Abyss",P,.91f,.93f*VoiceRate,false);
            break;
        case B::Save:Play("Release",P,.92f,.7f,true,0,true);break;
        case B::Advance:Play("Bellow",P,.56f,1.26f*VoiceRate,false);break;
        case B::Click:Play(A>.52f?"Click":"Touch",P,.92f*A,A>.52f?.94f:1.29f,true,0,true);break;
        case B::Shift:Play("LatchA",P,.35f,1.18f,true);Play("Motor",P,.24f,1.92f,true);break;
        case B::Lock:Play("LatchA",P,.31f,.78f,true);Play("Touch",P,.35f,.86f,true);break;
        case B::Swipe:
            if(M==0)Play("Breaker",P,.82f*A,.946f,Local,.075f);
            else if(M==1){
                Play("Stave",P,.732f*A,1.384f,Local);
                Play("Throw",P,.34f*A,.73f,Local,.189f);
            }else{
                Play("Crescent",P,.668f*A,1.55f,Local);
                Play("Sabre",P,.32f*A,1.422f,Local,.356f);
            }
            break;
        case B::Precharge:Play(M==0?"Latch":M==1?"Stave":"Capacitor",P,.46f*A,1.58f*RigRate,Local);break;
        case B::Discharge:
            if(M==2)for(auto& V:Voices)if(V.Name=="Capacitor")V.Stolen=true;
            if(M==0){
                if(C.Tube==0){
                    Play("Trident",P,.748f,1.177f,Local);
                    Play("Hammer",P,.54f,.814f,Local,.011f);
                }
            }else if(M==1){
                Play("Mortar",P,.823f*A,C.Tube?.891f:.948f,Local);
                Play("LatchA",P,.261f*A,.86f,Local,.043f);
            }else{
                Play("Inductor",P,.807f*A,.972f,Local);
                Play("Arc",P,.323f*A,1.05f,Local);
                Play("Hammer",P,.398f*A,.72f,Local,.042f);
            }
            Impact=Local?.42f:.19f;break;
        case B::Implode:
            Play("Compression",P,.734f*A,C.Tube?.939f:.812f,false);
            if(C.Surface==ContactSurface::Water)Play("Foam",P,.58f*A,.813f,false,.072f);
            Impact=.362f;break;
        case B::Conduction:
            Play("Spark",P,.631f*A,1.691f,false);
            Play("Touch",P,.242f*A,1.217f,Local);break;
        }
    }
    if(S.Lightning>.78f&&Lightning<.47f)Play("Thunder",Eye,.47f,.8f,true,.81f);
    Lightning=S.Lightning;
    const bool Reel=S.Linked&&S.Physics.Line.Live;
    if(Reel&&(!HadLine||Cursor/48000.>=Repeat)){
        Play("Reel",Eye,.27f+.21f*FMath::Min(S.Physics.Line.Load,1.f),1.11f,true);
        Repeat=Cursor/48000.f+2.32f;
    }
    if(!Reel&&HadLine)for(auto& V:Voices)if(V.Name=="Reel")V.Stolen=true;
    HadLine=Reel;
    if(Alert&&S.Elapsed>WarnTime&&(S.Health<22 || (!S.Saved&&S.Shell<29) || S.Heat>97)){
        Play("Alarm",Eye,.55f,.97f,true,.02f,true);WarnTime=S.Elapsed+6.7f;
    }
    int32 Frames=Samples;
    if(!Writer&&Stream.IsValid()){
        int32 Queued=Stream->GetAvailableAudioByteCount()/4;
        if(Queued==0&&Triggered)++Missed;
        Frames=FMath::Max(0,5088-Queued);
    }
    if(Frames>0){
        Mix(Frames,S,Cockpit);
        if(Writer){Writer->Serialize(Output.GetData(),Frames*4);Written+=Frames;}
        if(Stream.IsValid()&&Device.IsValid()){
            Stream->QueueAudio((const uint8*)Output.GetData(),Frames*4);
            if(!Triggered){Device->Play();Triggered=true;}
        }
        Cursor+=Frames;
    }
}

void FTideAudio::Mix(int32 Frames,const FSounding& S,bool Cockpit)
{
    const bool Pause=S.Page==EWatch::Paused||(S.Page==EWatch::Options&&S.Back==EWatch::Paused);
    const float World=S.GalleryOpen()?.16f:Pause?.27f:S.Playing()?1.f:.81f;
    const float Song=S.Opt.Music*.10f*(Pause?.21f:1.f);
    const float Effects=S.Opt.Mix*.10f;
    Accum.SetNumUninitialized(Frames*2); FMemory::Memzero(Accum.GetData(),Frames*8);
    Direct.SetNumUninitialized(Frames*2);FMemory::Memzero(Direct.GetData(),Frames*8);
    Output.SetNumUninitialized(2*Frames);
    auto Bed=[&](FBed& B,float Target,bool Loop,bool Dry){
        if(B.Clip.Frames<2||(Target==0.f&&B.Gain<.00001f))return;
        const auto* In=reinterpret_cast<const int16*>(Data.GetData()+B.Clip.Offset);
        float* Bus=Dry?Direct.GetData():Accum.GetData();
        const float Alpha=Dry?.000081f:.00018f;
        for(int J=0;J<Frames;++J){
            if(B.Position>=B.Clip.Frames){
                if(!Loop)break;
                B.Position=0;
            }
            B.Gain+=(Target-B.Gain)*Alpha;
            const float A=B.Gain*(1.f/32768.f);
            Bus[2*J]+=A*In[2*B.Position];Bus[2*J+1]+=A*In[2*B.Position+1];
            B.Position++;
        }
    };
    Bed(Gale,(S.Region==0?.58f:S.Region==1?.46f:.51f)*World,true,false);
    Fans(Frames,S,Cockpit,Pause);
    for(int I=Voices.Num()-1;I>=0;I--){
        auto& V=Voices[I];
        if(V.Delay>=Frames){V.Delay-=Frames;continue;}
        float* Bus=V.UI?Direct.GetData():Accum.GetData();
        const auto* In=reinterpret_cast<const int16*>(Data.GetData()+V.Clip.Offset);
        float G=V.Gain*(1.f/32768.f);
        const float Gain[2]={G*FMath::Sqrt(1.f-V.Pan),G*FMath::Sqrt(1.f+V.Pan)};
        for(int J=V.Delay;J<Frames;++J){
            const int P=int(V.Position);
            if(P+1>=V.Clip.Frames)break;
            float U=float(V.Position-P);
            for(int K=0;K<2;++K){
                float X=FMath::Lerp(float(In[P*2+K]),float(In[P*2+K+2]),U);
                V.Low[K]+=(X-V.Low[K])*V.LP;
                Bus[J*2+K]+=V.Low[K]*Gain[K]*V.Fade;
            }
            V.Position+=V.Speed;
            if(V.Stolen)V.Fade*=.9973f;
        }
        V.Delay=0;
        if(V.Fade<.001f||V.Position>=V.Clip.Frames-1)Voices.RemoveAtSwap(I,1,EAllowShrinking::No);
    }
    // The cockpit is a separate path. Exterior transients pass the steel shell in parallel with
    // full-band local switches, turbine and score. The high-pass removes infrasonic offsets.
    for(int I=0;I<Frames;++I){
        Muffle+=((Cockpit?1.f:0.f)-Muffle)*.00049f;
        Fx+=(Effects-Fx)*.00081f;
        for(int K=0;K<2;++K){
            float X=Accum[2*I+K];
            SeaLow[K]+=.143f*(X-SeaLow[K]);
            X+=Muffle*(.84f*SeaLow[K]-.93f*X);
            Accum[2*I+K]=Fx*(X*(Pause?.35f:1.f)+Direct[2*I+K]);
            Direct[2*I+K]=0;
        }
    }
    Bed(Cab,(Cockpit?.39f+.056f*S.Physics.GroundSpeed/9.f:.079f)*World*Effects,true,false);
    Bed(Cover,Playback=="Cover"?.86f:0,true,true);
    Bed(Battle,Playback=="Sortie"?.79f:0,true,true);
    Bed(Loss,Playback=="Loss"?.98f:0,false,true);
    Bed(Relief,Playback=="Relief"?.91f:0,false,true);
    for(int I=0;I<Frames;++I){
        Impact=FMath::Max(0.f,Impact-1.f/Rate);
        Music+=(Song*(1.f-.61f*Impact)-Music)*.00058f;
        for(int K=0;K<2;++K){
            const int32 J=I*2+K;
            float X=Accum[J]+Music*Direct[J];
            HP[K]+=(X-HP[K])*.0013f;
            const float Y=Hydrophone::Stop((X-HP[K])*1.24f);
            Peak=FMath::Max(Peak,FMath::Abs(Y));
            Output[J]=int16(Y*32767);
        }
    }
}

// Physical effects bus. Separate inlet pressure, gearbox, and exhaust paths.
// Only the vane count, side RPM and captured regulator pressure drive the
// excitation. No fixed-duration engine loop resets every time the player turns.
void FTideAudio::Fans(int32 Frames,const FSounding& S,bool Cockpit,bool Paused)
{
    const bool Tug=S.FrameId==1,Jet=S.FrameId==2;
    const double Count=Tug?8.:Jet?14.:16.;
    const double Ratio=Tug?3.7:Jet?6.41:4.18;
    const double Limit=FDuctDrive::Redline(S.FrameId);
    const bool Service=S.GalleryOpen();
    const bool Live=Service?S.Anim:S.Page!=EWatch::Options;
    const float StageVolume=Paused?.048f:!Live?0.f:Service?(S.EngineView?1.24f:.62f):
        S.Playing()?(Cockpit?.86f:S.CameraMode==3?.31f:1.f):.47f;
    if(MotorId!=S.FrameId){
        MotorId=S.FrameId;
        for(int I=0;I<2;I++){
            Spools[I].Random=67463u+I*627851u+S.FrameId*409u;
            Spools[I].RPM=0.f;
        }
    }
    for(int I=0;I<2;I++){
        auto& A=Spools[I];
        const float Target=Live?S.Engine.RPM[I]:0.f;
        const float Push=S.Engine.Pressure;
        const float Diff=FMath::Max(0.f,A.RPM-Target);
        const float Mix=StageVolume*(.061f+.098f*Push)*(Tug?1.12f:Jet?.94f:1.f);
        const int32 L=S.EngineView&&Tug?1-I:I;
        const float Cross=Service?.36f:Cockpit?.64f:.58f;
        // Independent filtered pressure noise per side, low mechanical bed,
        // and short, phase-locked vane wakes in the high frequency component.
        for(int J=0;J<Frames;J++){
            A.RPM+=(Target-A.RPM)*.00106f;
            A.Volume+=(Mix-A.Volume)*.00107f;
            const double RateHz=double(A.RPM)*Count/60.;
            const float Demand=float(A.RPM/Limit);
            A.Vanes+=RateHz/Rate;
            A.Gear+=(RateHz*Ratio+(Tug?29.4:Jet?61.:42.7))/Rate;
            A.Stator+=(RateHz*(Jet?17.63:Tug?11.75:12.13)+(Jet?231.:112.))/Rate;
            if(A.Vanes>1.)A.Vanes-=1.;
            if(A.Gear>1.)A.Gear-=1.;
            if(A.Stator>1.)A.Stator-=1.;
            A.Random=196314165u*A.Random+907633515u;
            const float Noise=2.f*float(A.Random>>8)*(1.f/16777216.f)-1.f;
            A.Air+=.137f*(Noise-A.Air);
            A.Low+=.0067f*(Noise-A.Low);
            A.High+=.036f*(Noise-A.High);
            A.Oil+=.0213f*(A.Low-A.Oil);
            const float Rotor=FMath::Sin(float(A.Vanes*2.*PI));
            const float Envelope=.84f+.13f*Rotor+.27f*FMath::Pow(FMath::Max(0.f,Rotor),6.f);
            const float Bearings=FMath::Sin(float(A.Gear*2.*PI)+.34f*Rotor+.13f*A.Air);
            const float Gear=FMath::Sin(float(A.Stator*2.*PI)+.61f*Bearings+.35f*A.High);
            A.Release+=.00043f*(FMath::Min(1.f,Diff*.064f)-A.Release);
            const float Turbulent=(A.Air-A.High)*((Jet?1.17f:.81f)*Push+.072f+2.37f*A.Release);
            const float Driven=(A.Low-A.Oil)*(Tug?6.11f:4.96f)+.76f*A.High+Turbulent+
                Bearings*(Tug?.25f:.156f)+Gear*(Jet?.095f:.041f)*Push;
            const float Level=Envelope*Driven*A.Volume*FMath::Min(1.f,2.74f*Demand);
            A.Shell+=.092f*(Level-A.Shell);
            const float Pan=Level*(Cockpit?.26f:.68f)+A.Shell*(Cockpit?.83f:.32f);
            // The effects volume remains authoritative in both external and
            // cabin mixes. This feeds the pre-filter path only once.
            Accum[2*J+L]+=Pan;
            Accum[2*J+1-L]+=Pan*Cross;
        }
    }
}
