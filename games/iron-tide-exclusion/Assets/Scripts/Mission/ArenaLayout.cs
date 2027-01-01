using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Authored lanes and capture anchors, resolved onto the actual baked surface of this match.</summary>
internal sealed class ArenaLayout
{
    private readonly Vector3[] zones=new Vector3[3];
    private readonly Vector3[] arrival;
    private readonly Vector3[] candidates;
    public Vector3 Zone(int index)=>zones[index];

    public ArenaLayout(MareDeck.Patrol[] guards,Vector3[] reserves,Vector3[] anchors=null)
    {
        if(anchors!=null)
        {
            if(anchors.Length!=zones.Length)throw new ArgumentException("Invalid command areas",nameof(anchors));
            for(int i=0;i<anchors.Length;i++)
                zones[i]=Floor(anchors[i].x,anchors[i].z,anchors[i].y);
        }
        else if(MissionSession.AtTide)
        {
            zones[0]=Floor(-8.25f,3.1f);
            zones[1]=Floor(14.15f,11.95f);
            zones[2]=Floor(0,-11.8f,TideDeck.Gallery);
        }
        else if(MissionSession.AtDock)
        {
            zones[0]=Floor(-17.1f,-8.55f);
            zones[1]=Floor(17.9f,-7.65f);
            zones[2]=Floor(-4.1f,10.25f);
        }
        else
        {
            zones[0]=Floor(-9.2f,-3.25f);
            zones[1]=Floor(10.95f,6.5f);
            zones[2]=Floor(0,22.75f);
        }

        var points=new List<Vector3>(210);
        void Add(Vector3 floor)
        {
            if(!NavMesh.SamplePosition(floor,out var hit,1.3f,NavMesh.AllAreas) ||
                Mathf.Abs(hit.position.y-floor.y)>.7f)return;
            var pivot=hit.position+Vector3.up*NavMeshMovementAgent.PivotHeight;
            // Never introduce a reinforcement inside the winch envelope,
            // even on frames before the navigation cut is registered.
            if(BathyalWinch.Instance && BathyalWinch.Instance.InLandingArea(pivot,.55f))return;
            foreach(var present in points)if((present-pivot).sqrMagnitude<1.7f*1.7f)return;
            points.Add(pivot);
        }
        foreach(var guard in guards)
            foreach(var point in guard.points)Add(point-Vector3.up*NavMeshMovementAgent.PivotHeight);
        if(reserves!=null)foreach(var point in reserves)Add(point-Vector3.up*NavMeshMovementAgent.PivotHeight);
        int east=MissionSession.AtStratus||MissionSession.AtBathyal?20:MissionSession.AtForge?25:MissionSession.AtDock?23:16;
        int end=MissionSession.AtBathyal?21:MissionSession.AtStratus?18:MissionSession.AtForge?25:MissionSession.AtDock?22:MissionSession.AtTide?16:33;
        int south=MissionSession.AtStratus||MissionSession.AtBathyal?-24:MissionSession.AtForge?-25:MissionSession.AtDock?-21:MissionSession.AtTide?-16:-11;
        for(int h=0;h<=(MissionSession.AtTide?1:0);++h)
        for(float x=-east;x<=east;x+=3.65f)
        for(float z=south;z<=end;z+=3.65f)
            Add(new Vector3(x,h*TideDeck.Gallery,z));
        if(MissionSession.AtStratus)
            for(float z=-6f;z<=10f;z+=3.65f)Add(new Vector3(-18f,1.56f,z));
        if(MissionSession.AtBathyal)
        {
            for(float x=-19f;x<=-13f;x+=3f)
            for(float z=-2f;z<=13f;z+=3.65f)Add(new Vector3(x,4.32f,z));
            for(float x=12f;x<=19f;x+=3f)
            for(float z=4f;z<=15f;z+=3.65f)Add(new Vector3(x,3.5f,z));
        }
        if(points.Count<CombatEncounter.SquadSize)throw new InvalidOperationException("Arena has insufficient navigation space");
        arrival=points.ToArray();
        candidates=new Vector3[arrival.Length];
    }
    internal static Vector3 Floor(float x,float z,float y=0f)
    {
        var point=new Vector3(x,y,z);
        if(!NavMesh.SamplePosition(point,out var ground,2.5f,NavMesh.AllAreas) || Mathf.Abs(y-ground.position.y)>1f)
            throw new InvalidOperationException($"Unreachable command area {point}");
        return ground.position;
    }
    internal static MareDeck.Patrol[] StationPatrols()
    {
        var guards=HeliosPatrols.Create();
        Array.Resize(ref guards,6);
        Vector3 At(float x,float z)=>Floor(x,z)+Vector3.up*NavMeshMovementAgent.PivotHeight;
        guards[4]=new MareDeck.Patrol {id="Cold_West",type=EnemyType.Scout,
            points=new[]{At(-6.7f,29.15f),At(-11.4f,28.5f),At(-3,31.8f)}};
        guards[5]=new MareDeck.Patrol {id="Cold_East",type=EnemyType.Guardian,
            points=new[]{At(7.35f,18.95f),At(11.65f,22.2f),At(4.85f,16.2f)}};
        return guards;
    }

    // Rank visible-free candidates near the action before trying the more distant reserves.
    // CombatEncounter independently checks cover, separation, live cap and a complete path.
    public Vector3[] Entries(Vector3 focus,int seed)
    {
        int head=(int)((uint)seed%arrival.Length);
        int n=0;
        for(int round=0;round<3;round++)
        for(int i=0;i<arrival.Length;i++)
        {
            var p=arrival[(head+i)%arrival.Length];
            var d=p-focus;
            float sq=d.sqrMagnitude;
            int band=Mathf.Abs(d.y-NavMeshMovementAgent.PivotHeight)<1.5f && sq>8*8 && sq<19*19?0:
                Mathf.Abs(d.y-NavMeshMovementAgent.PivotHeight)<2.5f?1:2;
            if(round==band)candidates[n++]=p;
        }
        return candidates;
    }
}
