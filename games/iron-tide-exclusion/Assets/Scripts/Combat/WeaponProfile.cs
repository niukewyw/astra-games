using UnityEngine;

[CreateAssetMenu(menuName="Iron Tide Exclusion/Weapon profile")]
public sealed class WeaponProfile : ScriptableObject
{
    public string displayName;
    public string designation;
    public GameObject viewModel;
    public Vector3 hipPosition;
    public Vector3 aimPosition;
    public Vector3 reloadOffset;
    public Vector3 reloadEuler;
    public int capacity, startingReserve;
    [Min(.05f)] public float interval;
    [Min(.3f)] public float reloadSeconds;
    public float damage, falloffStart, reach, spread;
    [Range(1,16)] public int projectiles;
    public float noiseRadius, recoil;
    public Color trail;
    public bool Heavy => projectiles > 1;
    public float DamageAt(float distance) => distance >= reach ? 0f :
        damage * Mathf.Lerp(1f,.27f,Mathf.InverseLerp(falloffStart,reach,distance));

    public bool IsValid => viewModel && capacity > 0 && startingReserve >= 0 && damage > 0 &&
        interval > 0 && reloadSeconds > 0 && projectiles >= 1 && projectiles <= 16 && reach > falloffStart;
}
