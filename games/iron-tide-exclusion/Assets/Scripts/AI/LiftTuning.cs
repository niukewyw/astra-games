using UnityEngine;

[CreateAssetMenu(menuName="Iron Tide Exclusion/Airborne cargo guard")]
public sealed class LiftTuning : ScriptableObject
{
    [Min(1)] public float tankHealth=153f,coreHealth=222f;
    [Min(.25f)] public float approachSeconds=3.1f,warningSeconds=1.24f,cannonLock=.38f;
    [Min(.3f)] public float recovery=1.6f,coreRecovery=.97f;
    [Min(1)] public float damage=13f,finalDamage=19f;
    [Min(.25f)] public float fallTime=2.2f,jamSeconds=2.7f;
    public Vector3 hover=new Vector3(-5.85f,3.72f,9.76f);
    public Vector3 arrival=new Vector3(-9.53f,16.7f,3.6f);
    [Min(.2f)] public float travel=5.05f;
    public float SensorRadius=43f;
    public bool Valid => tankHealth>0 && coreHealth>0 && damage>0 && finalDamage>=damage &&
        cannonLock>=.25f && warningSeconds>cannonLock && recovery>0 && fallTime>1f && arrival.y>hover.y;
}
