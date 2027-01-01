/// <summary>Deterministic population and arrival cadence for arena rounds.</summary>
internal static class ArenaWildlife
{
    internal static EnemyType Patrol(string map,string post,EnemyType planned)
    {
        if(planned!=EnemyType.Scout)return planned;
        if(map==MissionSession.TideId && post=="Tide_Drain")return EnemyType.Mantle;
        bool brood=map==MissionSession.ForgeId && (post=="Crucible" || post=="Furnace aisle") ||
                   map==MissionSession.DockId && post=="Watch_Pier";
        return brood?EnemyType.Cinder:planned;
    }

    // Slot zero is always the machine leader. These three mixed squads
    // replace ordinary scouts, not a ram, healer or the existing Cinder.
    internal static int MantleSlot(string map,ArenaMode mode,int wave,int zone,int pending)
    {
        if(map!=MissionSession.TideId && map!=MissionSession.StratusId && map!=MissionSession.BathyalId)return 0;
        if(mode==ArenaMode.Survival)
        {
            if(wave==3 && pending==1)return 2;
            if(wave==5 && pending==2)return 1;
        }
        return mode==ArenaMode.Control && zone==2 && pending==2 ? 2 : 0;
    }

    internal static bool Accompanies(string map,ArenaMode mode,int wave,int zone,int pending)
    {
        if(pending<=0)return false;
        if(mode==ArenaMode.Survival)
        {
            if(wave==2 || wave==4 || wave==5)return pending==1;
            return wave==3 && pending==2 && (map==MissionSession.ForgeId||map==MissionSession.DockId);
        }
        if(mode!=ArenaMode.Control)return false;
        return map==MissionSession.ForgeId ? zone>0 && pending==2 :
            map==MissionSession.DockId ? zone>0 && pending==1 : zone==1 && pending==2;
    }

    // The first group on A moves as the approach comes into view. It still arrives if
    // the player takes a detour. On B and C, wait for the player to establish a foothold
    // so that an initial contest cannot call another squad on top of itself.
    internal static bool DispatchAllowed(int area,int pending,float elapsed,float distanceSq,float capture)
    {
        if(area==0)return elapsed>=6f || distanceSq<=5.8f*5.8f;
        if(area<ArenaRules.Areas && pending==1)return capture>=.12f;
        return true;
    }

    internal static float NextArrival(string map,bool control,int zone)
    {
        if(!control)return 2.8f;
        // Allow room for a first contact before a second independent lane
        // opens on the exposed deck exits. Preserve other ramp timings.
        if((map==MissionSession.StationId && zone==2)||(map==MissionSession.ForgeId && zone>=1))
            return 5.78f;
        return 4.25f;
    }
}
