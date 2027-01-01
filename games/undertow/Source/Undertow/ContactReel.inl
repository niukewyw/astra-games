// Shared input tape for the renderer and the independent mesh audit.
// Start once at the beginning of each shot. Every later pose, damage event,
// wake, fall and recovery is the result of normal game input and physics.
namespace TideWitness
{
    constexpr int32 Duration[]={78,44,47,51}; // tenths, integral at 30/60/120 Hz
    constexpr int32 Total=Duration[0]+Duration[1]+Duration[2]+Duration[3];
    static void Start(FSounding& S,int32 Region,int32 Cut)
    {
        S.Formation=0;
        S.Region=S.FrameId=S.BeastId=Region;
        S.Clock=3.9f;
        S.Reset(EWatch::Battle);
        S.CameraMode=0;
        S.Hidden=true;
        S.Left=S.Requested=1;
        if(Cut==0){
            S.Pilot=S.Boat-FVector(80.,0.,0.);
            S.Foe=S.Boat-FVector(238.,0.,0.);
            S.Heading=180.f;S.FoeYaw=0.f;S.Locked=false;
            S.Drive=24.f;
            S.Attack(ELeviathan::Rush,5.9f);
        }else if(Cut==1){
            S.Pilot={-92.,-51.,0.};
            S.Foe=S.Pilot+FVector(Region==2?95.:Region==1?96.:116.,0.,0.);
            S.Heading=0.f;S.FoeYaw=180.f;S.Locked=true;
            S.Attack(ELeviathan::Recover,7.2f);
        }else if(Cut==2){
            S.Heading=90.f;S.Locked=false;S.Pitch=-27.f;
            S.Pilot=S.Boat-FVector(16.,Region==0?70.:Region==1?94.:84.,0.);
            S.Foe=FVector(-164.,-65.,0.);
            S.Attack(ELeviathan::Recover,11.f);
        }else{
            S.Pilot=FVector(-115.,-76.,0.);
            // Keep the 102 m broadside run clear of the ice at launch.
            if(Region==1)S.Boat=FVector(-168.,22.,0.);
            const double Angle=Region==0?180.:Region==1?90.:315.;
            S.Foe=S.Boat+FRotator(0,Angle,0).Vector()*102.;
            S.FoeYaw=FRotator::NormalizeAxis(Angle+180.);
            S.Attack(ELeviathan::Rush,5.9f);
        }
        S.Physics.Initialize(S);
    }
    static FOrder Drive(int32 Cut,int32 J,int32 Rate,int32 Region,FSounding* Pilot=nullptr)
    {
        auto In=[=](int32 A,int32 B){return J>=A*Rate/10&&J<B*Rate/10;};
        FOrder O;
        if(Cut==0){
            O.Forward=In(0,51)?1.f:0.f;
            O.Sprint=In(0,51);
            // Re-acquire the attacker on the rise. Step beside the horn
            // before cutting or planting the heavy piston.
            const int32 Reacquire=Region==1?33:29;
            if(Pilot&&J==Reacquire*Rate/10){Pilot->Locked=true;Pilot->Aim=0.f;}
            if(Region==0)O.Line=In(38,47);
            // The heavy rig must clear the passing shoulder first. Give it
            // one more tenth to plant, preserving its normal charge length.
            else O.Charge=Region==2?In(36,45):In(45,54);
            // The plated flank must be cleared before the right fist can
            // follow through. Step to the attacker's side throughout the wind-up.
            if(In(Reacquire,Region==1?50:Region==2?45:47))O.Right=-.61f;
            O.Anchor=In(58,69);
        }else if(Cut==1){
            O.Forward=In(0,Region==1?20:16)?1.f:0.f;
            O.Sprint=In(1,Region==1?19:15);O.Line=Region==1?In(2,12):In(4,14);
            O.Right=In(30,38)?-1.f:0.f;
        }else if(Cut==2){
            O.Forward=In(0,28)?1.f:In(30,42)?-1.f:0.f;
            O.Sprint=In(2,23);O.Right=In(23,38)?.68f:0.f;
        }
        return O;
    }
}
