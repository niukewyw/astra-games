using System;
using UnityEngine;

// The caller owns the trigger, cooldown and ammunition. An automatic release
// at full charge latches until the trigger is let go, even across a pause.
public struct M6Charge
{
    public const float Seconds=1.1f;
    private bool waitForRelease;
    private float elapsed,waitingPower;
    // Release fixes the impulse. Raising the muzzle must never inflate a tap
    // to a charged shot, even if the player presses again while it is rising.
    internal bool Pending=>waitingPower>0;
    internal float StoredPower=>Pending?waitingPower:Progress;
    public float Progress => Math.Min(1f,elapsed/Seconds);
    public bool Charging { get; private set; }

    public bool Advance(bool held,float deltaTime,out float release)=>
        Advance(held,deltaTime,true,out release);

    internal bool Advance(bool held,float deltaTime,bool aligned,out float release)
    {
        release=0f;
        if(!(deltaTime>0f) || !float.IsFinite(deltaTime))return false;
        if(!held)ReleaseTrigger();
        if(Pending)
        {
            if(held)waitForRelease=true;
            if(!aligned)return false;
            release=waitingPower;
            waitingPower=0;
            return true;
        }
        if(waitForRelease || (!held && !Charging))return false;
        if(held)
        {
            Charging=true;
            elapsed+=deltaTime;
            if(elapsed<Seconds-.00001f)return false;
            waitForRelease=true;
        }
        float power=held?1f:Progress;
        Charging=false;
        elapsed=0f;
        if(!aligned)
        {
            waitingPower=power;
            return false;
        }
        release=power;
        return true;
    }

    // Observe releases during cooldown and reload, when the coil cannot advance.
    internal void ReleaseTrigger()=>waitForRelease=false;

    internal void Interrupt(bool held)
    {
        bool latch=held && (waitForRelease || Charging || Pending);
        Cancel();
        waitForRelease=latch;
    }

    public void Cancel() => this=default;
}

public static class M6Discharge
{
    internal static float Recoil(float baseImpulse,float power)=>baseImpulse*Mathf.Lerp(.34f,1f,power);
    public static int TargetLimit(float power) => power>=.95f ? 3 : power>=.5f ? 2 : 1;
    public static float Damage(float power,int previous) =>
        Mathf.Lerp(46f,162f,power)*Mathf.Pow(.78f,Mathf.Max(0,previous));

    public static void Charge(PlayerController owner,bool active)
    {
        if(AudioFeedback.Instance)AudioFeedback.Instance.M6Coil(active && owner);
    }

    public static int Fire(PlayerController owner,Ray sight,Transform muzzle,float reach,float charge01,out bool eliminated)
    {
        eliminated=false;
        Charge(owner,false);
        if(!owner || owner.CurrentHealth<=0f || MissionDirector.IsGameOver || ProductMenuController.IsPaused ||
            !float.IsFinite(charge01) || !float.IsFinite(reach) || reach<=0f)return 0;
        float power=Mathf.Clamp01(charge01);
        NoiseSystem.Emit(owner.transform.position,Mathf.Lerp(16f,31f,power),1f,owner.gameObject);
        AudioFeedback.Instance?.M6Release(owner.transform.position,power);
        if(TacticalImpact.Embedded(sight.origin))return 0;
        if(owner.PlayerCamera)
        {
            Vector3 eye=owner.PlayerCamera.transform.position;
            if(TacticalImpact.Embedded(eye) || !TacticalImpact.Clear(eye,sight.origin))return 0;
        }
        int count=0,limit=TargetLimit(power);
        var end=sight.GetPoint(reach);
        EnemyAI first=null,second=null;
        // Include optional armor hit volumes, never arbitrary gameplay triggers.
        var hits=Physics.RaycastAll(sight,reach,PlayerController.QueryMask|(1<<ShotTrace.AppendageLayer),
            QueryTriggerInteraction.Collide);
        Array.Sort(hits,CompareHits);
        foreach(var hit in hits)
        {
            var volume=hit.collider;
            if(!volume || (volume.isTrigger && volume.gameObject.layer!=ShotTrace.AppendageLayer))continue;
            var actor=volume.GetComponentInParent<EnemyAI>();
            if(!actor)
            {
                // Fixed mounts and the cargo guard absorb a discharge at
                // the first physical part. Even a closed core, a rejected
                // plate hit or a destroyed tank stops the rest of this ray.
                var hardware=volume.GetComponentInParent<IDamageable>();
                if(hardware is CryoSentryTarget or CryoSentry or LiftTank or LiftWarden or StratusCatalyst)
                {
                    bool paid=hardware.ApplyDamage(new DamageInfo(Damage(power,count),hit.point,
                        sight.direction,owner.gameObject,volume));
                    if(paid)
                    {
                        ++count;
                        eliminated|=WeaponSystem.FinishedTarget(hardware);
                    }
                    TacticalSignals.Contact(hit.point,hit.normal,paid,paid?9:8);
                    end=hit.point;
                    break;
                }
                if(volume.isTrigger)continue;
                TacticalSignals.Contact(hit.point,hit.normal,false,8);
                TacticalSignals.Mark(hit,sight.direction,true,Time.frameCount);
                end=hit.point;
                break;
            }
            if(actor==first || actor==second || actor.State==EnemyState.Dead)continue;
            if(!actor.ApplyDamage(new DamageInfo(Damage(power,count),hit.point,sight.direction,owner.gameObject,volume)))continue;
            if(count==0)first=actor;
            else second=actor;
            eliminated|=actor.State==EnemyState.Dead;
            TacticalSignals.Contact(hit.point,hit.normal,true,9);
            if(++count>=limit)
            {
                end=hit.point;
                break;
            }
        }
        if(muzzle && CombatEffects.Instance)
            CombatEffects.Instance.Trace(muzzle,end,new Color(.24f,.86f,1f),false);
        return count;
    }

    private static int CompareHits(RaycastHit a,RaycastHit b)
    {
        int order=a.distance.CompareTo(b.distance);
        if(order!=0)return order;
        // Coplanar solid cover wins over a trigger or a mobile body.
        // On R04 the outer plate must also win a tie with a capacitor.
        return SurfaceOrder(a.collider).CompareTo(SurfaceOrder(b.collider));
    }

    private static int SurfaceOrder(Collider item)
    {
        if(item.GetComponentInParent<EnemyAI>())return 4;
        if(!item.isTrigger)return 0;
        if(item.GetComponentInParent<CryoSentryTarget>() is { Weak:false })return 1;
        return 2;
    }
}

public sealed partial class AudioFeedback
{
    private AudioSource coilRise;

    internal void M6Coil(bool active)
    {
        if(!active)
        {
            if(coilRise)coilRise.Stop();
            return;
        }
        if(!isActiveAndEnabled || options.effectsVolume<=0f || (coilRise && coilRise.isPlaying))return;
        if(!coilRise)
        {
            coilRise=Source("M6 coil");
            coilRise.clip=scan;
            coilRise.pitch=Mathf.Clamp(scan.length/M6Charge.Seconds,.54f,1.8f);
        }
        coilRise.volume=.26f*options.effectsVolume;
        coilRise.Play();
    }

    internal void M6Release(Vector3 at,float power)
    {
        One(heavy,at,Mathf.Lerp(.49f,.87f,power),Mathf.Lerp(1.36f,.88f,power),0f,30);
        One(tone,at,Mathf.Lerp(.27f,.57f,power),Mathf.Lerp(1.44f,.85f,power),.14f,70);
        duckUntil=Time.time+.19f;
        alertUntil=Time.time+3.5f;
    }
}
