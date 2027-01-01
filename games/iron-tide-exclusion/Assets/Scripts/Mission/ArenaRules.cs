using UnityEngine;

internal static class ArenaRules
{
    internal const int Waves=5, Areas=3;
    internal const float Radius=3.45f, RestSeconds=6f;
    internal static int Squads(int wave)=>wave<=2?1:2;
    internal static float HoldSeconds(string difficulty)=>difficulty=="casual"?7f:difficulty=="veteran"?12f:9f;
    internal static bool Inside(Vector3 ground,Vector3 point)
    {
        var delta=point-ground;
        float distanceSq=delta.x*delta.x+delta.z*delta.z;
        // Include a player exactly on the rim, including when translated to a distant anchor.
        return delta.y>=-.8f && delta.y<2.15f && (distanceSq<=Radius*Radius || Mathf.Approximately(distanceSq,Radius*Radius));
    }
    internal static float Occupy(float previous,float dt,bool present,bool opposed,float seconds)
    {
        if(!present || opposed || !(dt>0) || !float.IsFinite(dt))return previous;
        return Mathf.Min(1f,previous+dt/seconds);
    }
    // One calculation feeds the HUD, saved records and the end-of-round receipt.
    internal readonly struct Points
    {
        internal readonly int Combat,Special,Progress,Clear,Health,Speed;
        internal Points(int kills,int specials,int areas,int waves,float health,float duration,bool victory)
        {
            Combat=kills*100;
            Special=specials*125;
            Progress=areas*500+waves*275;
            Clear=victory?800:0;
            Health=victory?Mathf.RoundToInt(Mathf.Clamp(health,0,100)*3):0;
            Speed=victory?Mathf.Max(0,1500-Mathf.FloorToInt(duration*4f)):0;
        }
        internal int Total=>Combat+Special+Progress+Clear+Health+Speed;
    }

    internal static int Score(int kills,int specials,int areas,int waves,float health,float duration,bool victory)
        =>new Points(kills,specials,areas,waves,health,duration,victory).Total;
}
