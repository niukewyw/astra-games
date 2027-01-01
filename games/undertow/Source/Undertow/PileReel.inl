// QA-only staging for a three-sided ferry encounter. Origin and distances in metres.
// Give this helper fresh FSounding, FTactical and FReservoir instances per take.
// The caller drives the same order at 120 Hz. Camera changes must be external.
namespace FerryPinch
{
    static int32 RunId(int32 Map,int32 Column)
    {
        constexpr int32 Id[4]={229,242,253,265};
        return Map==0&&Column==1?1110:Id[Column];
    }

    static double LeadRange(int32 Id)
    {
        // Preserve the arithmetic order of the original four control starts.
        return Id==1110?88.40:88.15+(Id-227)/11*.17;
    }

    static double SideRange(int32 Id)
    {
        return Id==1110?118.59:117.15+((Id-227)%11)*.36;
    }

    static void Begin(FSounding& State,FTactical& Team,FReservoir& Ocean,int32 Map,int32 Id)
    {
        State.Formation=1;
        State.Region=Map;
        State.FrameId=State.BeastId=1;
        State.Clock=0.f;
        State.Opt.Level=1;
        State.Opt.Sensitivity=5;
        State.Opt.Assist=true;
        State.Reset(EWatch::Battle);
        State.Clock=3.9f;
        State.Hidden=true;
        State.CameraMode=4;
        State.Locked=false;
        State.Left=State.Requested=0;
        const FVector Centre=State.Boat;
        State.Pilot=FVector(-125.,-85.,0.);
        State.Foe=FVector(322.,-137.,0.);
        State.Heading=0.f;
        State.Attack(ELeviathan::Recover,24.f);
        State.Pilot=Centre+FVector(-5.,-52.,0.);
        State.Heading=90.f;
        const auto Charge=[&](FSounding& Enemy,double Bearing,double Radius)
        {
            Enemy.Boat=Centre;
            Enemy.Foe=Centre+FRotator(0.,Bearing,0.).Vector()*Radius;
            Enemy.FoeYaw=FRotator::NormalizeAxis(float(Bearing+180.));
            Enemy.Attack(ELeviathan::Rush,5.9f);
        };
        Charge(State,37.,LeadRange(Id));
        Team.Begin(State);
        FSounding& Side=Team.Tracks[0];
        Charge(Side,143.,SideRange(Id));
        Side.Physics.Initialize(Side);
        FSounding& Far=Team.Tracks[1];
        Far.Foe=FVector(-292.,-123.,0.);
        Far.Attack(ELeviathan::Recover,24.f);
        Far.Physics.Initialize(Far);
        State.Physics.Initialize(State);
        Ocean.Bind(State,&Team);
    }

    static FOrder Order(const FSounding& State,int32 Tick)
    {
        FOrder Command;
        if(Tick>0&&Tick<=720){
            Command.Forward=1.f;
            Command.Sprint=Tick<520;
            const FVector Ahead=FRotator(0.,State.Physics.HullYaw,0.).Vector();
            const double Desired=(State.Boat+Ahead*7.-State.Pilot).Rotation().Yaw;
            const double Difference=FRotator::NormalizeAxis(float(Desired-State.Heading));
            Command.LookX=float(FMath::Clamp(Difference,-.67,.67)/(.05+.044*State.Opt.Sensitivity));
        }
        return Command;
    }
}
