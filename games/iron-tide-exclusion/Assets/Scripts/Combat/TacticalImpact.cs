using UnityEngine;

// Damage is resolved against physical actors, never a mission roster. This
// also excludes switches, breakable mission props and cosmetic appendages.
internal static class TacticalImpact
{
    internal const float PodRadius=.09f;
    private const float BladeWidth=.16f;
    private const int Mask=PlayerController.QueryMask;
    private const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;

    // Sweep from inside the real body, not from the offset shoulder camera.
    // The throw can start short when pressed against cover, but never beyond it.
    internal static bool ReleasePoint(Vector3 anchor,Vector3 hand,out Vector3 result)
    {
        result=anchor;
        if(Physics.CheckSphere(anchor,PodRadius,Mask,Solid))return false;
        var delta=hand-anchor;
        float length=delta.magnitude;
        if(length<.001f)return true;
        var axis=delta/length;
        if(Physics.SphereCast(anchor,PodRadius,axis,out var wall,length,Mask,Solid))
            length=Mathf.Max(0f,wall.distance-.006f);
        result=anchor+axis*length;
        return !Physics.CheckSphere(result,PodRadius,Mask,Solid);
    }

    internal static bool Blade(Vector3 anchor,Ray sight,out RaycastHit hit)
    {
        hit=default;
        if(Embedded(anchor) || Physics.Linecast(anchor,sight.origin,Mask,Solid) ||
            Physics.CheckSphere(sight.origin,.015f,Mask,Solid))return false;
        float reach=TacticalKit.KnifeReach-BladeWidth;
        bool solid=Physics.SphereCast(sight,BladeWidth,out hit,reach,Mask,Solid);
        // A jaw or moving foot can be closer than the solid thorax. Do
        // not turn the wide gunship aim assists into melee targets.
        if(Physics.SphereCast(sight,BladeWidth,out var part,solid?hit.distance:reach,
            1<<ShotTrace.AppendageLayer,QueryTriggerInteraction.Collide) && BracerContact.IsLimb(part.collider) &&
            (!solid || part.distance<hit.distance))hit=part;
        else if(!solid)return false;
        // A swept blade may graze an arm around a corner. Confirm that the
        // impact itself can be reached directly from the operator's eye.
        if(!Physics.Linecast(sight.origin,hit.point,out var first,Mask,Solid) || first.collider==hit.collider)
            return true;
        hit=first;
        return true;
    }

    internal static float PulseDamage(float distance) =>
        Mathf.Lerp(140f,16f,Mathf.InverseLerp(.92f,TacticalKit.PulseRadius,distance));

    internal static bool Embedded(Vector3 source)
    {
        if(!Physics.CheckSphere(source,.003f,Mask,Solid))return false;
        foreach(var item in Physics.OverlapSphere(source,.003f,Mask,Solid))
            if(!item.GetComponentInParent<EnemyAI>())return true;
        return false;
    }

    // Other targets are not cover. Resolve every solid blocker on the segment
    // so a kill earlier in this pulse cannot change which targets are exposed.
    internal static bool Clear(Vector3 source,Vector3 destination)
    {
        Vector3 delta=destination-source;
        float distance=delta.magnitude;
        if(distance<.001f)return true;
        foreach(var hit in Physics.RaycastAll(source,delta/distance,distance,Mask,Solid))
            if(!hit.collider.GetComponentInParent<EnemyAI>())return false;
        return true;
    }

    internal static int Resolve(TacticalKit kit,Vector3 origin,bool arc)
    {
        if(!kit || Embedded(origin))return 0;
        float radius=arc?TacticalKit.ArcRadius:TacticalKit.PulseRadius;
        var seen=new System.Collections.Generic.HashSet<EnemyAI>();
        int affected=0;
        foreach(var candidate in Physics.OverlapSphere(origin,radius,Mask,Solid))
        {
            var enemy=candidate.GetComponentInParent<EnemyAI>();
            if(!enemy || enemy.State==EnemyState.Dead || !seen.Add(enemy))continue;
            var body=enemy.MainHitVolume;
            var target=body ? body.bounds.center : enemy.transform.position;
            var offset=target-origin;
            float range=offset.magnitude;
            if(range>radius || !Clear(origin,target))continue;
            if(arc)
            {
                if(!enemy.SuppressByArc())continue;
                kit.ArcHit();
                TacticalSignals.Arc(origin,target);
            }
            else
            {
                var direction=range>.001f ? offset/range : Vector3.up;
                var point=body ? body.ClosestPoint(origin) : target;
                if(!kit.Hurt(enemy,PulseDamage(range),point,direction))continue;
                CombatEffects.Instance?.Impact(point,-direction,true,4);
            }
            ++affected;
        }
        if(!arc && kit.Owner)
        {
            var owner=kit.Owner;
            Vector3 center=owner.GetComponent<CharacterController>().bounds.center;
            float gap=Vector3.Distance(center,origin);
            if(gap<=radius && Clear(origin,center))
                owner.ApplyDamage(new DamageInfo(PulseDamage(gap)*.25f,center,(center-origin).normalized,owner.gameObject));
        }
        return affected;
    }
}
