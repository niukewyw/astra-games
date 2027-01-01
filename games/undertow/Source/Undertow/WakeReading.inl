// All decisions for lateral interception are confined to an uncommitted surface duel.
// Using a separate POD history keeps copies local to each simulated opponent.
void FWakeMemory::Watch(const FSounding& S,double Dt)
{
    if(!Enabled||S.Formation||S.TacticalSlice)return;
    const double Stamp=double(S.Elapsed)-Dt;
    if(Stamp+1.e-6<Eyes.Next)return;
    const bool Exchanging=S.Move==ELeviathan::Bite||S.Move==ELeviathan::Rake||S.Move==ELeviathan::Breach;
    // The roll of a braced chassis and a displaced chassis are both visible.
    // Ignore involuntary knockback, blocked steps and submerged opponents.
    const bool Impulse=S.Hurt>.06f||S.Physics.PilotCorrection.Size2D()>.125||S.Underwater();
    const FVector Sideways=FVector::UpVector^(S.Pilot-S.Foe).GetSafeNormal2D();
    // Read only the previous transforms of the two hands. Give the
    // longer one a leading shoulder and move the chest to the other side.
    const FVector Facing=FVector::UpVector^Sideways;
    const auto& Hull=S.Physics.Machine;
    const FVector Palm=Hull.Palm-S.Pilot;
    const FVector Fist=Hull.Knuckles-S.Pilot;
    const FVector ForwardHand=(Palm|Facing)>(Fist|Facing)?Palm:Fist;
    Eyes.See({S.Pilot,Sideways,Stamp,Exchanging?S.Attacks:-1,S.Brace>.63f,Impulse,
              ForwardHand|Facing,ForwardHand|Sideways});
}

FVector FWakeMemory::Hunt(const FSounding& S,FVector Pace,FVector Forward,FVector Right,double Limit,double Dt)
{
    if(!Enabled)return Pace;
    FVector Inward;
    const bool Duties=(!S.Saved&&S.Pattern%4==1)||(S.Pattern%5==3&&S.Phase>=2)||
        (S.Phase>=2&&S.Pattern%3==2)||(S.BeastId==1&&S.Pattern%5==0);
    const bool Engaged=S.Formation||S.TacticalSlice||S.Linked||S.Cargo||S.Physics.Motion.HeldPart>=0||
        S.Physics.Motion.Throwing||S.Physics.InAir||S.Physics.Tumble>0.;
    // Margin covers lateral motion before the next choice plus current drift.
    const FVector VesselCourse=S.Boat-FVector(9.,0.,0.);
    const FVector Near=FMath::ClosestPointOnSegment(VesselCourse,S.Foe,S.Pilot);
    const bool Open=!Engaged&&!Duties&&OceanState::SwimClearance(S.BeastId,S.Foe,Inward)>17.&&
        OceanState::SwimClearance(S.BeastId,S.Pilot,Inward)>7.&&
        FVector::Dist2D(Near,VesselCourse)>(S.BeastId==1?109.:98.);
    OpenLane=Open&&Eyes.Seen>=4;
    if(!OpenLane){
        Pending=false;Age=Pause=Nose=Sell=0.;Mode=ERead::Plain;
        return Pace;
    }
    if(!Pending){
        const ERead Read=Eyes.Classify(S.Attacks);
        if(Read==ERead::Plain){
            const double Slow=S.BeastId==1?.49:S.BeastId==2?.16:0.;
            return Pace*(1.-Slow*(1.-FMath::SmoothStep(4.,22.,double(S.Range())-Limit)));
        }
        Mode=Read;Pending=true;
        Bank=Read==ERead::Habit?Eyes.Evaded:Read==ERead::Crossing?(Eyes.SideSpeed>0.?1:-1):((S.Pattern&1)?1:-1);
        Shoulder=Eyes.Last.Edge<0.?-1.:1.;
        LongReach=Read==ERead::Brace&&Eyes.Last.Front>27.5;
        Age=Sell=0.;
        Pause=Read==ERead::Brace?(S.BeastId==0?.53:S.BeastId==1?.66:.42):0.;
        ++Plans;
    }
    Age+=Dt;
    const bool Feint=Mode==ERead::Brace;
    const bool Corner=Mode==ERead::Habit;
    const double Gap=S.Range()-Limit;
    const double Mid=FMath::SmoothStep(-2.,13.,Gap);
    const double Arrival=1.-FMath::SmoothStep(3.,20.,Gap);
    const double Ramp=FMath::SmoothStep(.0,.24,Age);
    if(Feint&&(Sell>0.||Gap<28.)&&S.MoveSpan-S.MoveTime>.7f)Sell+=Dt;
    else if(Feint&&S.MoveSpan-S.MoveTime<=.7f)Sell=Pause+.4;
    const double Pivot=FMath::SmoothStep(.19,.61,Sell);
    const double CheckStep=Feint?FMath::SmoothStep(.0,.12,Sell)*(1.-FMath::SmoothStep(Pause*.48,Pause+.15,Sell)):0.;
    const double Speed=FMath::Max(0.,Pace|Forward);
    double Run=Speed,Drift=0.;
    if(S.BeastId==0){
        // Low shoulders. Brake hard against a planted target, then close
        // almost straight. Cut off a repeated exit rather than orbiting.
        Run=Speed*(1.-.91*CheckStep);
        Drift=Corner?14.:9.;
        Nose=Bank*4.*Mid*Ramp;
    }else if(S.BeastId==1){
        // The swimming coil keeps moving. Sell an outside passing line,
        // hook in late and show the neck bend before the bite.
        Run=Speed*(1.-.38*CheckStep-.16*Mid);
        Drift=Feint?-16.+29.*Pivot:(Corner?19.:15.)*(1.-1.47*Arrival);
        Nose=Bank*(Feint?-11.*CheckStep:8.*Mid-3.*Arrival)*Ramp;
    }else{
        // Keep the loaded tripod under the chest. Slide a shorter distance
        // and let the appropriate pincer cover the rest of that opening.
        Run=Speed*(1.-.48*CheckStep-.06*Mid);
        Drift=Corner?8.7:6.5;
        Nose=Bank*4.6*Mid*Ramp;
    }
    if(Feint&&S.BeastId!=1){
        // The pressure stance itself sells the lunge, braking near the
        // hand. The animal turns its shoulder, exposing a side exit.
        // A hand braced far in front of the chest can pin the open
        // claw. Turn the long snout off that arm and let the heavy
        // shoulder slide past it. A crab leads with its free pincer.
        // Take this reading once, even if the pilot later relaxes.
        const double Angle=LongReach?(S.BeastId==0?38.:-27.):11.;
        Nose=Angle*Shoulder*Ramp;
        Drift=S.BeastId==0&&LongReach?-13.*Shoulder*Bank:0.;
    }
    const double Load=1.-FMath::SmoothStep(3.,20.,Gap);
    const double Arrest=S.BeastId==2?.18:S.BeastId==1?.12:.08;
    const FVector Far=(Forward*Run+Right*(Drift*Bank))*(1.-Load*Arrest);
    return FMath::Lerp(Pace,Far,Ramp);
}

void FWakeMemory::Start(FSounding& S,ELeviathan From)
{
    const bool Melee=S.Move==ELeviathan::Bite||S.Move==ELeviathan::Rake;
    Locked=Enabled&&OpenLane&&From==ELeviathan::Hunt&&Melee&&!S.Formation&&!S.TacticalSlice;
    Pending=OpenLane=false;Nose=Pause=Age=Sell=0.;Claw=0;Offset=0.;
    if(!Locked){Mode=ERead::Plain;return;}
    // One prediction from delayed, completed observations. The player may
    // reverse direction as soon as the roar is heard. No second estimate.
    const bool Repeat=Mode==ERead::Habit,Guard=Mode==ERead::Brace||Mode==ERead::Plain;
    const FVector Normal=(Eyes.Last.At-S.Foe).GetSafeNormal2D();
    const FVector Lane=FVector::UpVector^Normal;
    const double Sweep=S.BeastId==0?.97:S.BeastId==1?.91:1.11;
    const double Lead=FMath::Clamp(Eyes.SideSpeed*Sweep,-14.,14.);
    const double Weight=S.BeastId==0?18.:S.BeastId==1?15.:14.;
    Offset=Guard?0.:Repeat?FMath::Clamp(.43*Lead+Weight*Bank,-19.,19.):Lead;
    S.Mark=Eyes.Last.At+Lane*Offset;
    S.AttackVec=(S.Mark-S.Foe).GetSafeNormal2D();
    if(S.Move==ELeviathan::Rake&&S.BeastId!=1&&!Guard)Claw=Bank;
}
