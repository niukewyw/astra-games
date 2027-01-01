using UnityEngine;

// Kept on the kit for the whole deployment. A sighting reads the present
// scene, including dynamic blockers, without leaving any world objects.
internal sealed class PodPrediction
{
    internal enum Advice { Off, Ready, Close, Blocked }
    internal readonly Vector3[] Path=new Vector3[PodFlight.Steps+1];
    internal readonly Vector3[] Turns=new Vector3[PodFlight.MaxBounces];
    internal readonly Vector3[] Normals=new Vector3[PodFlight.MaxBounces];
    private readonly RaycastHit[] obstacles=new RaycastHit[8];
    internal int Count { get; private set; }
    internal PodFlight End { get; private set; }
    internal Advice State { get; private set; }
    internal float Distance=>Count>0?Vector3.Distance(Path[0],End.Position):0;
    internal void Hide()
    {
        State=Advice.Off;
        Count=0;
        End=default;
    }

    internal void Block()
    {
        Hide();
        State=Advice.Blocked;
    }

    internal void Trace(PodFlight flight,Vector3 owner)
    {
        Path[0]=flight.Launch;
        Count=1;
        while(!flight.Deployed)
        {
            int turns=flight.Bounces;
            var position=flight.Position;
            flight.Step();
            if(turns!=flight.Bounces)
            {
                Turns[turns]=flight.Position;
                Normals[turns]=flight.Normal;
            }
            // Do not feed repeated points through line join tangents.
            if(position!=flight.Position)Path[Count++]=flight.Position;
        }
        End=flight;
        State=flight.Mode==PodMode.Pulse && AtRisk(owner)?Advice.Close:Advice.Ready;
    }

    private bool AtRisk(Vector3 owner)
    {
        var delta=owner-End.Position;
        float distance=delta.magnitude;
        if(distance>TacticalKit.PulseRadius)return false;
        if(distance<.001f)return true;
        int count=Physics.RaycastNonAlloc(End.Position,delta/distance,obstacles,distance,
            PlayerController.QueryMask,QueryTriggerInteraction.Ignore);
        if(count==obstacles.Length)return TacticalImpact.Clear(End.Position,owner);
        for(int i=0;i<count;i++)
            if(!obstacles[i].collider.GetComponentInParent<EnemyAI>())return false;
        return true;
    }
}
