using System;
using UnityEngine;

/// <summary>Authoring limits for the service level. Pressure time is measured in game seconds.</summary>
[CreateAssetMenu(menuName="Iron Tide Exclusion/Tidal Well profile")]
public sealed class TideProfile : ScriptableObject
{
    [Header("Safety valves")]
    [Min(1)] public float restSeconds=3.25f;
    [Min(.5f)] public float warningSeconds=1.68f;
    [Min(.5f)] public float releaseSeconds=2.12f;
    [Min(0)] public float jetDamage=12f;
    [Min(.18f)] public float jetDamageInterval=.53f;
    public float inhibitSeconds=6f;
    public float inhibitRange=10.6f;
    public float cycleSpread=2.45f;
    [Header("Release cabinets")]
    public float openSeconds=.68f;
    public float holdSeconds=8.5f;
    public float closeSeconds=.61f;
    [Header("Hoist and induction rings")]
    public float riseSeconds=4.1f;
    public float gateSeconds=.81f;
    public float ringRange=10.8f;
    [Range(10,75)] public float tolerance=30f;
    public float lowSpeed=13f,highSpeed=-19f;
    public float Cycle => restSeconds+warningSeconds+releaseSeconds;
    public bool Valid => restSeconds>=1 && warningSeconds>=.5f && releaseSeconds>=.5f && Cycle<40 &&
        jetDamage>=1 && jetDamage<=60 && jetDamageInterval>=.18f && jetDamageInterval<=2f &&
        inhibitSeconds>1 && inhibitSeconds<8 && inhibitRange>3 && inhibitRange<20 &&
        cycleSpread>=0 && cycleSpread<Cycle && openSeconds>=.25f && closeSeconds>=.25f && holdSeconds>=2 &&
        openSeconds+holdSeconds+closeSeconds<40 && riseSeconds>=2 && riseSeconds<20 &&
        gateSeconds>=.25f && gateSeconds<3 && ringRange>7 && ringRange<15 && tolerance>=10 && tolerance<=75 &&
        lowSpeed*highSpeed<0 && Mathf.Abs(lowSpeed)+Mathf.Abs(highSpeed)<150;

    public void SampleCycle(float clock,out float pressure,out float steam)
    {
        float active=Mathf.Repeat(clock,Cycle)-restSeconds;
        float jetTime=active-warningSeconds;
        pressure=Mathf.Clamp01(active/warningSeconds);
        steam=jetTime<0?0:Mathf.Clamp01(Mathf.Min(jetTime/.12f,(releaseSeconds-jetTime)/.22f));
    }
    public float DoorOpening(float elapsed)
    {
        if(elapsed<0) return 0;
        float t=Mathf.Min(elapsed/openSeconds,1f-(elapsed-openSeconds-holdSeconds)/closeSeconds);
        return Mathf.SmoothStep(0,1,t);
    }
    public static float TravelEase(float t)
    {
        // Bounded initial and final acceleration, no step when the hoist starts.
        t=Mathf.Clamp01(t);
        return t*t*t*(10f+t*(-15f+6f*t));
    }
    public bool CanSynchronize(Vector3 origin,Vector3 view,Vector3 point)
    {
        Vector3 delta=point-origin;
        return delta.sqrMagnitude<=ringRange*ringRange && Vector3.Dot(delta.normalized,view.normalized)>=Mathf.Cos(tolerance*Mathf.Deg2Rad);
    }
}
