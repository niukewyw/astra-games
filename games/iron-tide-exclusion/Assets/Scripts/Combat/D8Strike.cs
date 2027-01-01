using System.Collections.Generic;
using UnityEngine;

// Resolve from the eye at the moment of contact. Hands and hammer are
// presentation only. The broad phase never treats a camera as the attacker.
internal sealed class D8Strike
{
    private readonly HashSet<EnemyAI> seen=new HashSet<EnemyAI>();
    private readonly Collider[] bodies=new Collider[52];
    private const int Mask=PlayerController.QueryMask;
    private const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;

    internal static bool Inside(Ray ray,Vector3 point)
    {
        Vector3 delta=point-ray.origin;
        float reach=delta.magnitude;
        if(reach>D8Action.LightReach+.0001f || reach<.001f)return false;
        float along=Vector3.Dot(delta,ray.direction);
        if(along<.68f*reach)return false;
        Vector3 up=Vector3.ProjectOnPlane(Vector3.up,ray.direction).normalized;
        return Mathf.Abs(Vector3.Dot(delta,up))<=.299f+.279f*along;
    }

    internal static float WaveDamage(float charge,float distance)
    {
        float power=Mathf.Clamp01(charge);
        float radius=Mathf.Lerp(.83f,D8Action.MaxRadius,power*power);
        if(!(distance>=0 && distance<radius))return 0;
        float span=Mathf.Clamp01(distance/radius);
        return Mathf.Lerp(39,154,power)*Mathf.Lerp(1,.27f,Mathf.SmoothStep(0,1,span));
    }

    internal bool Release(TacticalKit kit,Vector3 anchor,Ray target)
    {
        var actor=kit?kit.Owner:null;
        if(!actor || !actor.PlayerCamera || actor.CurrentHealth<=0 || ProductMenuController.IsPaused ||
           MissionDirector.IsGameOver || target.direction.sqrMagnitude<.96f)return false;
        var eye=actor.PlayerCamera.transform.position;
        if(TacticalImpact.Embedded(anchor) || TacticalImpact.Embedded(eye) ||
           !TacticalImpact.Clear(anchor,eye) || !TacticalImpact.Clear(eye,target.origin))return false;
        var ray=new Ray(eye,target.direction);
        D8Action action=kit.Maul;
        bool heavy=action.Heavy;
        seen.Clear();

        bool touched=ShotTrace.Cast(ray,action.Reach,out var touch);
        // When the centre line misses, the outer corner of the shoe may hit
        // an enemy. Contact still needs a clear path from the actual eye.
        if(!touched && Physics.SphereCast(ray,.134f,out var verge,action.Reach-.134f,Mask,Solid)
            && verge.collider.GetComponentInParent<EnemyAI>() && TacticalImpact.Clear(eye,verge.point))
        {
            touched=true;
            touch=verge;
        }
        if(!touched && heavy)return false;
        int hits=0;
        Vector3 point=touch.point;
        Vector3 normal=touch.normal;
        if(touched)
        {
            var enemy=touch.collider.GetComponentInParent<EnemyAI>();
            bool accepted=false;
            if(enemy)
            {
                seen.Add(enemy);
                accepted=Hurt(kit,enemy,touch.point,ray.direction,touch.collider,action.Damage);
            }
            else
            {
                // Shielded machines require a precise hit on a live plate.
                var receiver=touch.collider.GetComponentInParent<IDamageable>();
                if(receiver is CryoSentry or CryoSentryTarget or LiftTank or LiftWarden)
                {
                    accepted=receiver.ApplyDamage(new DamageInfo(action.Damage,point,ray.direction,actor.gameObject,touch.collider));
                    if(accepted)kit.RegisterStrike(WeaponSystem.FinishedTarget(receiver));
                }
                else if(receiver==null)TacticalSignals.Mark(touch,ray.direction,heavy,action.Drops+action.Sweeps);
            }
            if(accepted)++hits;
            CombatEffects.Instance?.Impact(point,normal,accepted,heavy?10:5);
        }

        // Light strokes cleave through the forward arc. A heavy stroke
        // launches a pressure wave only from a physical point of contact.
        var origin=heavy?point+normal*.032f:eye;
        float range=heavy?action.Radius:D8Action.LightReach;
        if(!TacticalImpact.Embedded(origin))
        {
            var nearby=bodies;
            int count=Physics.OverlapSphereNonAlloc(origin,range,bodies,Mask,Solid);
            if(count==bodies.Length)
            {
                nearby=Physics.OverlapSphere(origin,range,Mask,Solid);
                count=nearby.Length;
            }
            for(int i=0;i<count;i++)
            {
                var enemy=nearby[i].GetComponentInParent<EnemyAI>();
                if(!enemy || enemy.State==EnemyState.Dead || !seen.Add(enemy))continue;
                var body=enemy.MainHitVolume;
                if(!body)continue;
                Vector3 center=body.bounds.center;
                float axial=Vector3.Dot(center-eye,ray.direction);
                if(!heavy && axial<=0)continue;
                var end=body.ClosestPoint(heavy?origin:ray.GetPoint(Mathf.Min(action.Reach,axial)));
                if(!heavy && !Inside(ray,end))continue;
                var delta=end-origin;
                float distance=delta.magnitude;
                float damage=heavy?WaveDamage(action.Charge,distance):action.Damage*.815f;
                if(!(damage>0) || !TacticalImpact.Clear(origin,end) ||
                    !TacticalImpact.Clear(end,center) || TacticalImpact.Embedded(end))continue;
                Vector3 direction=distance>.001f?delta/distance:ray.direction;
                if(!Hurt(kit,enemy,end,direction,body,damage))continue;
                if(!touched)
                {
                    touched=true;point=end;normal=-direction;
                }
                ++hits;
                CombatEffects.Instance?.Impact(end,-direction,true,heavy?6:4);
            }
        }
        seen.Clear();
        if(!touched)return false;
        action.Impact(hits);
        if(heavy)D8Wave.Show(origin,normal,range,action.Charge);
        AudioFeedback.Instance?.D8Contact(point,action);
        NoiseSystem.Emit(point,heavy?11f+7*action.Charge:7.3f,heavy?.97f:.56f,actor.gameObject);
        return true;
    }

    private static bool Hurt(TacticalKit kit,EnemyAI enemy,Vector3 point,Vector3 direction,Collider part,float damage)
    {
        if(!kit.Hurt(enemy,damage,point,direction,part))return false;
        if(kit.Maul.Heavy && kit.Maul.Charge>=.96f && enemy.State!=EnemyState.Dead)
            enemy.SuppressByArc();
        return true;
    }
}
