using UnityEngine;

// The predictor, warning and flight all consume this immutable trajectory.
// Only the first sighting supplies target data. Newly closed cover is checked
// again at each step, never by moving the original warning onto the player.
internal readonly struct DroneArc
{
    internal const float Radius=2.45f, Pellet=.105f;
    internal readonly Vector3 Start,End;
    internal readonly float Seconds,Height;
    internal DroneArc(Vector3 start,Vector3 end,float height)
    {
        Start=start;
        End=end;
        Height=height;
        Seconds=1.05f+.019f*Vector3.Distance(start,end);
    }
    internal Vector3 At(float time)
    {
        float t=Mathf.Clamp01(time/Seconds);
        return Vector3.Lerp(Start,End,t)+Vector3.up*(4f*Height*t*(1f-t));
    }
    internal bool Threatens(PlayerController player) => Exposed(End,player,out _);
    internal static bool Exposed(Vector3 source,PlayerController player,out float distance)
    {
        distance=float.MaxValue;
        if(!player || player.CurrentHealth<=0f || TacticalImpact.Embedded(source))return false;
        var center=player.GetComponent<CharacterController>().bounds.center;
        distance=Vector3.Distance(center,source);
        return distance<=Radius && TacticalImpact.Clear(source,center);
    }
    internal static bool Plan(Vector3 start,Vector3 mark,EnemyAI owner,out DroneArc plan)
    {
        plan=default;
        if(!Physics.Raycast(mark,Vector3.down,out var hit,2.85f,RuntimeNavMeshBuilder.GeometryMask,
            QueryTriggerInteraction.Ignore) || hit.normal.y<.68f)return false;
        var end=hit.point+hit.normal*(Pellet+.035f);
        if(TacticalImpact.Embedded(start) || TacticalImpact.Embedded(end))return false;
        // A low roof or an intervening catwalk forces an ordinary gun attack.
        var candidate=new DroneArc(start,end,Mathf.Clamp(Vector3.Distance(start,end)*.18f,1.38f,3.85f));
        Vector3 prior=start;
        for(int i=1;i<=26;i++)
        {
            Vector3 p=candidate.At(candidate.Seconds*i/26f);
            if(Obstruction(prior,p,owner,out _))return false;
            prior=p;
        }
        plan=candidate;
        return true;
    }
    internal static bool Obstruction(Vector3 a,Vector3 b,EnemyAI owner,out Vector3 impact)
    {
        impact=a;
        if(TacticalImpact.Embedded(a))return true;
        var d=b-a;
        float span=d.magnitude;
        if(span<.00001f)return false;
        d/=span;
        if(!Physics.SphereCast(a,Pellet,d,out var hit,span,PlayerController.QueryMask,QueryTriggerInteraction.Ignore))
            return false;
        if(owner && hit.collider.GetComponentInParent<EnemyAI>()==owner)
        {
            // This can only happen if the launcher has moved back across
            // its own shot. A second obstacle still blocks the flight.
            float closest=float.PositiveInfinity;
            foreach(var other in Physics.SphereCastAll(a,Pellet,d,span,PlayerController.QueryMask,QueryTriggerInteraction.Ignore))
            {
                if(other.collider.GetComponentInParent<EnemyAI>()==owner || other.distance>=closest)continue;
                hit=other;
                closest=other.distance;
            }
            if(float.IsPositiveInfinity(closest))return false;
        }
        impact=a+d*Mathf.Max(0f,hit.distance-.008f);
        return true;
    }
}

// A shell already in flight survives loss of the shooter. The static
// danger query keeps the HUD honest if a turret dies during that flight.
internal sealed class DroneShell : MonoBehaviour
{
    private static readonly System.Collections.Generic.List<DroneShell> Active=new();
    private EnemyAI source;
    private PlayerController player;
    private DroneArc plan;
    private float time;
    private LineRenderer streak,zone;
    internal bool Threatens(PlayerController actor) => player==actor && plan.Threatens(actor);
    internal static bool DangerAt(PlayerController actor)
    {
        foreach(var shell in Active)if(shell && shell.Threatens(actor))return true;
        return false;
    }
    private void OnDisable() => Active.Remove(this);
    internal static DroneShell Launch(DroneArc path,PlayerController target,EnemyAI owner)
    {
        var go=new GameObject("Mortar pulse");
        go.transform.position=path.Start;
        var shell=go.AddComponent<DroneShell>();
        shell.plan=path;
        shell.player=target;
        shell.source=owner;
        Active.Add(shell);
        if(DroneRig.Draw)
        {
            shell.zone=DroneRig.GroundMarker(go.transform,path.End);
            shell.streak=TacticalSignals.Strand(go.transform,"Plasma trail",7);
            shell.streak.startWidth=.19f;
            shell.streak.endWidth=.018f;
            shell.streak.startColor=new Color(1f,.92f,.57f);
            shell.streak.endColor=new Color(1f,.32f,.06f,.22f);
            for(int i=0;i<7;i++)shell.streak.SetPosition(i,path.Start);
        }
        return shell;
    }

    private void Update()
    {
        if(!player || MissionDirector.IsGameOver) { Destroy(gameObject); return; }
        if(Time.deltaTime<=0f || ProductMenuController.IsPaused)return;
        float stop=Mathf.Min(plan.Seconds,time+Time.deltaTime);
        while(time<stop)
        {
            time=Mathf.Min(stop,time+1f/90f);
            var next=plan.At(time);
            if(DroneArc.Obstruction(transform.position,next,source,out var impact))
            {
                Burst(impact);
                return;
            }
            transform.position=next;
        }
        if(time>=plan.Seconds) { Burst(plan.End); return; }
        if(!streak)return;
        for(int i=0;i<7;i++)streak.SetPosition(i,plan.At(time-i*.012f));
        DroneRig.TintMarker(zone,.35f+.65f*time/plan.Seconds);
    }

    private void Burst(Vector3 point)
    {
        Active.Remove(this);
        if(!TacticalImpact.Embedded(point))
        {
            if(DroneArc.Exposed(point,player,out float distance))
            {
                var at=player.GetComponent<CharacterController>().bounds.center;
                float damage=Mathf.Lerp(18f,7f,Mathf.InverseLerp(.95f,DroneArc.Radius,distance));
                bool hurt=player.ApplyDamage(new DamageInfo(damage,at,(at-point).normalized,source?source.gameObject:gameObject));
#if TIDE_QA || UNITY_EDITOR
                if(hurt && source)source.CountShellImpact();
#endif
            }
            AudioFeedback.Instance?.KitEmit(point,PodMode.Pulse);
            CombatEffects.Instance?.Rupture(point,false);
        }
        Destroy(gameObject);
    }
}
