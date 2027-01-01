#if UNITY_EDITOR || TIDE_QA
using System;
using UnityEngine;

// Only controlled acoustic/weapon fixtures use this view of the roster.
// Never depend on native find order or treat a ram as a rifle shooter.
internal static class PatrolFixtures
{
    internal static EnemyAI[] All()
    {
        var actors=UnityEngine.Object.FindObjectsByType<EnemyAI>();
        static int Order(EnemyAI e)=>e.Archetype switch
        {
            DroneRole.Patrol=>0,
            DroneRole.Mender=>1,
            _=>2
        };
        Array.Sort(actors,(a,b)=>
        {
            int role=Order(a).CompareTo(Order(b));
            return role!=0?role:string.CompareOrdinal(a.name,b.name);
        });
        return actors;
    }

    internal static bool Rifle(EnemyAI unit,EnemyType type)=>unit.Type==type &&
        (unit.Archetype==DroneRole.Patrol || type==EnemyType.Scout && unit.Archetype==DroneRole.Mender);

    internal static EnemyAI[] Rifles(EnemyAI[] roster,EnemyType type)=>Array.FindAll(roster,a=>Rifle(a,type));

    internal static bool Station(EnemyAI[] roster)=>MissionSession.MissionId==MissionSession.StationId &&
        MissionSession.Mode==ArenaMode.Sweep && roster.Length==ArenaLayout.StationPatrols().Length;
}
#endif
