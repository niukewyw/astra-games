using UnityEngine;

// Triggers use the weapon's existing appendage pass. They cannot push a player,
// enter the navigation bake or report a hit through nearer solid geometry.
[DisallowMultipleComponent]
public sealed class CryoSentryTarget : MonoBehaviour, IDamageable
{
    private CryoSentry owner;
    private Collider volume;
    public bool Weak { get; private set; }

    internal static CryoSentryTarget Attach(CryoSentry sentry, Transform joint, bool weak)
    {
        var item = new GameObject(weak ? "R04 capacitor" : "R04 casing") { layer = ShotTrace.AppendageLayer };
        item.transform.SetParent(joint, false);
        var target = item.AddComponent<CryoSentryTarget>();
        target.owner = sentry;
        target.Weak = weak;
        if (weak)
        {
            var sphere = item.AddComponent<SphereCollider>();
            sphere.radius = .155f;
            target.volume = sphere;
        }
        else
        {
            var box = item.AddComponent<BoxCollider>();
            box.size = new Vector3(.83f, .73f, .82f);
            target.volume = box;
        }
        target.volume.isTrigger = true;
        return target;
    }

    internal void SetLive(bool live)
    {
        if (volume) volume.enabled = live;
    }

    public bool ApplyDamage(DamageInfo damage) =>
        owner && volume && volume.enabled && owner.ReceiveHit(damage, Weak);
}
