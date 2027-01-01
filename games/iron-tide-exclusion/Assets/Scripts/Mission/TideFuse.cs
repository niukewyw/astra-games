using UnityEngine;

/// <summary>Only a ray on an exposed vial, from the operator, vents this side of the manifold.</summary>
public sealed class TideFuse : MonoBehaviour,IDamageable
{
    private TideLatch owner;
    private int index;
    private BoxCollider target;
    public void Install(TideLatch latch,int tube)
    {
        owner=latch;
        index=tube;
        target=gameObject.AddComponent<BoxCollider>();
        target.size=new Vector3(.318f,.64f,.304f);
        target.enabled=false;
    }
    internal void Expose(bool shown) {target.enabled=shown;}
    public bool ApplyDamage(DamageInfo hit)
    {
        var player=PlayerController.Instance;
        if(!target || !target.enabled || !player || hit.Source!=player.gameObject || !float.IsFinite(hit.Amount) ||
           hit.Amount<=0 || MissionDirector.IsGameOver || ProductMenuController.IsPaused ||
           (target.ClosestPoint(hit.Point)-hit.Point).sqrMagnitude>.0004f) return false;
        return owner.Burst(index);
    }
}
