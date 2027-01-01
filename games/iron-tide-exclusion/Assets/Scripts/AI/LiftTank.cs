using UnityEngine;

/// <summary>A shootable physical part on the animated model. No screen-space weak point tests.</summary>
[DisallowMultipleComponent]
public sealed class LiftTank : MonoBehaviour,IDamageable
{
    public int Index {get;private set;}
    public float Health {get;private set;}
    public float Capacity {get;private set;}
    public bool Broken=>Health<=0;
    public bool Vulnerable=>owner && owner.Active && !Broken && (Index!=2 || owner.CoreExposed);
    public SphereCollider Zone {get;private set;}
    private LiftWarden owner;
    public void Install(LiftWarden warden,int index,float durability,float radius)
    {
        Index=index;
        owner=warden;
        Health=Capacity=durability;
        gameObject.layer=ShotTrace.AppendageLayer;
        Zone=gameObject.AddComponent<SphereCollider>();
        Zone.isTrigger=true;
        Zone.radius=radius/Mathf.Abs(transform.lossyScale.x);
    }
    public bool ApplyDamage(DamageInfo hit)
    {
        if (!owner || MissionDirector.IsGameOver || Broken || !float.IsFinite(hit.Amount) || hit.Amount<=0) return false;
        if (!Vulnerable) return owner.ApplyDamage(hit);
        Health=Mathf.Max(0,Health-hit.Amount);
        if (Broken) Zone.enabled=false;
        owner.Struck(this,hit);
        return true;
    }
}
