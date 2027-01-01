using System;
using UnityEngine;

/// <summary>Serialized receiver contacts calculated from each assembled display mesh by CradleGauge.</summary>
public sealed class InspectionCradle : MonoBehaviour
{
    [Serializable] public struct Fit
    {
        public WeaponProfile profile;
        public Vector3 center;
        public float height;
        public float aftTravel;
        public float foreTravel;
    }
    [SerializeField] private Fit[] positions;
    [SerializeField] private Transform[] rear,front;
#if UNITY_EDITOR
    public void Calibrate(Fit[] seats,Transform[] aft,Transform[] fore)
    {
        positions=seats;
        rear=aft;
        front=fore;
    }
#endif
    public Fit Place(WeaponProfile profile)
    {
        foreach(var seat in positions)
        {
            if(seat.profile!=profile)continue;
            SetPads(rear,seat.aftTravel);
            SetPads(front,seat.foreTravel);
            return seat;
        }
        throw new InvalidOperationException("Uncalibrated display receiver "+profile.name);
    }

    private void SetPads(Transform[] pads,float height)
    {
        // The batch origins coincide with the case datum. Set absolute travel, never accumulate.
        var target=transform.TransformPoint(0,height,0);
        foreach(var pad in pads) pad.position=target;
    }
}
