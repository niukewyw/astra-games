#if TIDE_QA
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public sealed partial class RuntimePlaythrough
{
    // Map knowledge is fixed at deployment. These are public patrol routes
    // in the level, not live actor positions. A contact can only override
    // this walk after a visible hit test, a real pulse or a warning.
    private readonly List<(string name,Vector3 pos)> circuit=new();
    private NavMeshPath path;
    private Vector3 waypoint, goal, checkpoint, escape;
    private string routeName="-";
    private int index, recoveries, stuck;
    private float nextPath, watchAt, escapeUntil, pressAfter;
    private bool inLift, rodeLift, boarding, leaving;
    private const int All=NavMesh.AllAreas;

    private void PlanWalk()
    {
        path=new NavMeshPath();
        var marks=MissionSession.AtDock?FindAnyObjectByType<MareDeck>().Guards:
                  MissionSession.AtBathyal?FindAnyObjectByType<BathyalDeck>().Guards:
                  MissionSession.AtStratus?FindAnyObjectByType<StratusDeck>().Guards:
                  MissionSession.AtForge?FindAnyObjectByType<ForgeDeck>().Guards:
                  MissionSession.AtTide?mission.Tide.Deck.Guards:ArenaLayout.StationPatrols();
        var options=new List<(string name,Vector3 pos)>();
        foreach(var patrol in marks)
        {
            var feet=patrol.points[0]-Vector3.up*NavMeshMovementAgent.PivotHeight;
            options.Add((patrol.id,feet));
        }
        Vector3 origin=Feet;
        while(options.Count>0)
        {
            int nearest=0;
            float best=float.MaxValue;
            for(int i=0;i<options.Count;i++)
            {
                float cost=Vector3.Distance(origin,options[i].pos);
                if(mission.Tide && Mathf.Abs(options[i].pos.y-origin.y)>3f)cost+=100f;
                if(cost<best){best=cost;nearest=i;}
            }
            circuit.Add(options[nearest]);
            origin=options[nearest].pos;
            options.RemoveAt(nearest);
        }
        checkpoint=Feet;
        watchAt=Now+.85f;
        Debug.Log("BATTLE_ROUTE "+string.Join(" ",circuit));
    }
    private Vector3 Sidestep(Vector3 threat)
    {
        if(!NavMesh.SamplePosition(Feet,out var start,1.2f,All))return Vector3.zero;
        Vector3 side=Vector3.Cross(Vector3.up,Flat(threat)).normalized;
        if(side.sqrMagnitude<.1f)side=player.transform.right;
        float Room(Vector3 dir)
        {
            float span=NavMesh.Raycast(start.position,start.position+dir*3.4f,out var boundary,All)?boundary.distance:3.4f;
            if(Physics.SphereCast(Feet+Vector3.up,.33f,dir,out var wall,span,PlayerController.QueryMask,QueryTriggerInteraction.Ignore))
                span=wall.distance;
            return span;
        }
        float a=Room(side),b=Room(-side);
        if(Mathf.Max(a,b)<.8f)return Vector3.zero;
        return (a>=b?side:-side)*Mathf.Clamp01((Mathf.Max(a,b)-.24f)/2.65f);
    }
    private void Advance()
    {
        index=(index+1)%circuit.Count;
        nextPath=0;stuck=0;
    }
    private void Destination()
    {
        if(MissionSession.Mode==ArenaMode.Control && (!mission.Contested || mission.Tide))
        {
            routeName="capture";goal=mission.CaptureCenter;
            return;
        }
        if(!handling && seen && !contact && Flat(memory-Feet).sqrMagnitude>3f &&
           (!mission.Tide || Mathf.Abs(Feet.y-memory.y)<3f) &&
           NavMesh.SamplePosition(memory-Vector3.up,out var chase,1.5f,All))
        {
            routeName="signal";goal=chase.position;
            return;
        }
        var target=circuit[index];
        if(Flat(Feet-target.pos).sqrMagnitude<1.45f && Mathf.Abs(Feet.y-target.pos.y)<2f)
        {
            Advance();
            target=circuit[index];
        }
        routeName=target.name;goal=target.pos;
    }
    private bool Hoist(out Vector3 wish,out Vector3 look,out OperatorAction action)
    {
        action=OperatorAction.None;wish=default;look=default;
        inLift=false;
        if(!mission.Tide)return false;
        var car=mission.Tide.Lift;
        var center=car.Platform.position;
        var gate=new Vector3(center.x,center.y,16.1f);
        bool other=(goal.y>TideDeck.Gallery*.5f)!=car.Up;
        if(car.Moving)
        {
            inLift=leaving=true;
            boarding=false;
            task="ride";routeName="lift";
            look=gate+Vector3.up*1.6f;
            return true;
        }
        if(leaving)
        {
            rodeLift=true;
            if(Feet.z<=gate.z+.26f){leaving=false;nextPath=0;return false;}
            inLift=true;
            task="exit";routeName="lift";
            waypoint=gate;look=gate+Vector3.up*1.6f;
            wish=Flat(gate-Feet).normalized;
            return true;
        }
        if(!other && !boarding)return false;
        routeName="lift";goal=gate;
        if(Flat(Feet-gate).magnitude<.53f)boarding=true;
        if(!boarding)return false;
        inLift=true;waypoint=center;look=car.Button;
        if(Flat(center-Feet).magnitude>.18f)
        {
            task="board";wish=Vector3.ClampMagnitude(Flat(center-Feet)*2f,1f);
        }
        else
        {
            task="button";
            if(car.Aboard(Feet) && Now>=pressAfter && ViewError(car.Button)<3f)
            {
                action=OperatorAction.Interact;
                pressAfter=Now+.45f;
            }
        }
        return true;
    }
    private bool PathTo(Vector3 wanted,out Vector3 corner)
    {
        corner=wanted;
        if(!NavMesh.SamplePosition(Feet,out var from,1.4f,All) ||
           !NavMesh.SamplePosition(wanted,out var to,2.3f,All) ||
           !NavMesh.CalculatePath(from.position,to.position,All,path) ||
           path.status!=NavMeshPathStatus.PathComplete)return false;
        corner=to.position;
        foreach(var vertex in path.corners)
            if(Flat(vertex-Feet).sqrMagnitude>.19f){corner=vertex;break;}
        return true;
    }
    private Vector3 Navigate(out Vector3 look,out OperatorAction action)
    {
        Destination();
        if(Hoist(out var ride,out look,out action))
        {
            watchAt=Now+.8f;checkpoint=Feet;
            return ride;
        }
        task="walk";
        if(Now>=nextPath || Flat(Feet-waypoint).sqrMagnitude<.2f)
        {
            bool found=PathTo(goal,out waypoint);
            if(!found && routeName=="signal")
            {
                routeName=circuit[index].name;goal=circuit[index].pos;
                found=PathTo(goal,out waypoint);
            }
            if(!found)task="direct";
            nextPath=Now+.22f;
        }
        Vector3 dir=Flat(waypoint-Feet).normalized;
        if(dir.sqrMagnitude<.1f)dir=Flat(goal-Feet).normalized;
        // Look down a steep flight instead of holding the horizon above
        // the next landing. Only the already planned corner is used. This
        // supplies no contacts to the normal view or line-of-sight tests.
        float run=Flat(waypoint-Feet).magnitude;
        float grade=(waypoint.y-Feet.y)/Mathf.Max(.82f,run);
        float down=grade<-.38f?Mathf.Clamp(grade*.82f,-.858f,0):0f;
        look=Eye.transform.position+(dir+Vector3.up*down)*5f;
        bool waiting=(contact && (!human || Now>=noticeAt)) ||
                     (MissionSession.Mode==ArenaMode.Control && mission.InZone && !mission.Contested);
        if(waiting)
        {
            watchAt=Now+.8f;checkpoint=Feet;
            return Vector3.zero;
        }
        if(Now>=watchAt)
        {
            if(Flat(Feet-checkpoint).magnitude<.48f)
            {
                ++stuck;++recoveries;
                escape=Sidestep(dir);
                if(escape.sqrMagnitude<.1f)escape=-dir;
                escapeUntil=Now+.34f;
                nextPath=0f;
                Debug.Log($"BATTLE_STUCK t={Now:F2} pos={Feet:F2} goal={routeName}:{goal:F2} corner={waypoint:F2} attempt={stuck}");
                if(stuck>=3)Advance();
            }
            else stuck=0;
            checkpoint=Feet;watchAt=Now+.85f;
        }
        if(Now<escapeUntil)
        {
            task="repath";
            if(player.Grounded && stuck==2)action|=OperatorAction.Jump;
            return escape;
        }
        return dir;
    }
}
#endif
