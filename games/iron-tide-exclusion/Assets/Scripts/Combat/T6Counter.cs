using System.Collections.Generic;
using UnityEngine;

// Only a projectile or strike authored by a hostile can charge the cap.
// Delayed shells retain their arrival vector even when the shooter moves.
internal static class T6Counter
{
    internal static bool Hostile(GameObject source)
    {
        return source && (source.GetComponentInParent<EnemyAI>() ||
            source.GetComponentInParent<LiftWarden>() || source.GetComponentInParent<CryoSentry>() ||
            source.GetComponentInParent<DroneShell>());
    }

    internal static void Release(TacticalKit kit,Vector3 anchor,Ray sight,int power)
    {
        var actor=kit.Owner;
        if(!actor || power<1 || actor.CurrentHealth<=0 || MissionDirector.IsGameOver ||
            ProductMenuController.IsPaused || sight.direction.sqrMagnitude<.99f)return;
        var eye=actor.PlayerCamera.transform.position;
        // On a leaning or offset shoulder view, require both short segments.
        // The visible prop is not a muzzle and cannot reach around a blocker.
        if(TacticalImpact.Embedded(anchor) || TacticalImpact.Embedded(eye) ||
            TacticalImpact.Embedded(sight.origin) || !TacticalImpact.Clear(anchor,eye) ||
            !TacticalImpact.Clear(eye,sight.origin))return;
        NoiseSystem.Emit(eye,12+2*power,.82f,actor.gameObject);
        int hits=Strike(kit,sight,power);
        if(hits>0 && !MissionDirector.IsGameOver)AudioFeedback.Instance?.PlayImpact(eye,true);
        GuardRipple.Show(sight,power,actor.transform.up);
    }

    internal static int Strike(TacticalKit kit,Ray sight,int power)
    {
        if(!kit || !kit.Owner || power<1 || TacticalImpact.Embedded(sight.origin))return 0;
        int hits=0;
        Vector3 origin=sight.origin;
        // An aimed strike can touch one weak volume on the two stationary
        // machines. No free splash against a hidden tank, lock or switch.
        if(ShotTrace.Cast(sight,T6Guard.Reach,out var first))
        {
            var part=first.collider.GetComponentInParent<IDamageable>();
            if(part is CryoSentry or CryoSentryTarget or LiftTank or LiftWarden)
            {
                float damage=T6Guard.Damage(power,first.distance);
                if(part.ApplyDamage(new DamageInfo(damage,first.point,sight.direction,kit.Owner.gameObject,first.collider)))
                {
                    kit.RegisterStrike(WeaponSystem.FinishedTarget(part));
                    kit.Guard.Hit();
                    hits++;
                    CombatEffects.Instance?.Impact(first.point,first.normal,true,6);
                }
            }
        }
        // One impact per physical opponent, irrespective of appendage count.
        // Aim at the directly hit plate or the closest point on the main body
        // to the axis. A wall must clear all the way to the chosen volume.
        var seen=new HashSet<EnemyAI>();
        var centreActor=first.collider?first.collider.GetComponentInParent<EnemyAI>():null;
        var candidates=Physics.OverlapSphere(origin,T6Guard.Reach,PlayerController.QueryMask,QueryTriggerInteraction.Ignore);
        foreach(var c in candidates)
        {
            var enemy=c.GetComponentInParent<EnemyAI>();
            if(!enemy || enemy.State==EnemyState.Dead || !seen.Add(enemy))continue;
            bool aimed=enemy==centreActor;
            var part=aimed?first.collider:enemy.MainHitVolume;
            if(!part)continue;
            var center=part.bounds.center;
            var axial=Vector3.Dot(center-origin,sight.direction);
            if(!aimed && axial<=0)continue;
            var point=aimed?first.point:part.ClosestPoint(sight.GetPoint(Mathf.Max(.01f,axial)));
            var delta=point-origin;
            if(!T6Guard.Inside(power,sight.direction,delta) || !TacticalImpact.Clear(origin,point) ||
               (!aimed && !TacticalImpact.Clear(point,center)))continue;
            float distance=delta.magnitude;
            var direction=delta/distance;
            if(!kit.Hurt(enemy,T6Guard.Damage(power,distance),point,direction,part))continue;
            hits++;
            kit.Guard.Hit();
            if(enemy.State!=EnemyState.Dead)enemy.SuppressByArc();
            CombatEffects.Instance?.Impact(point,-direction,true,4+power);
        }
        return hits;
    }
}
