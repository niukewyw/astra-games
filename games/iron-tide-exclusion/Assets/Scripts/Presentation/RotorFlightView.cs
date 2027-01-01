using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Presentation only. The flight path and the damage sweep are independent
// of the frame rate, mesh detail, trail simulation and this bank angle.
internal sealed class RotorFlightView : IDisposable
{
    private readonly GameObject rotor;
    private readonly Quaternion seat;
    private readonly TrailRenderer wake;
    private readonly bool quiet;
    private float travelled,back;
    private bool turning;
    internal static RotorFlightView Open(PlayerController actor,Vector3 position)
    {
        if(!Application.isPlaying || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return null;
        return new RotorFlightView(Resources.Load<GameObject>("Station/R8Flight"),position,TacticalKit.RotorPose(actor));
    }

    internal RotorFlightView(GameObject prefab,Vector3 position,Quaternion basis)
    {
        seat=basis;
        rotor=Object.Instantiate(prefab,position,basis);
        quiet=GameSettings.Current.reducedMotion;
        wake=rotor.AddComponent<TrailRenderer>();
        wake.sharedMaterial=Resources.Load<Material>("RuntimeSprites");
        wake.shadowCastingMode=ShadowCastingMode.Off;
        wake.receiveShadows=false;
        wake.time=quiet?.038f:.074f;
        wake.minVertexDistance=.035f;
        wake.startWidth=quiet?.026f:.046f;
        wake.endWidth=.005f;
        wake.startColor=new Color(.77f,.41f,1f,quiet?.31f:.73f);
        wake.endColor=new Color(.41f,.17f,.94f,0f);
        wake.Clear();
    }

    internal static Quaternion Orientation(Quaternion basis,float travel,float returning,float reach,bool quiet)
    {
        float lift=Mathf.SmoothStep(0f,1f,travel/1.42f);
        float land=Mathf.SmoothStep(0f,1f,reach/1.12f);
        float turn=Mathf.SmoothStep(0f,1f,returning/1.37f);
        // Tilt the upper surface into view, then bank toward the receiver.
        // Angle around the rotor axis is a function of arc length. The
        // normal is stable at speed even at a low simulation frequency.
        float weight=lift*land*(quiet?.43f:1f);
        var tilt=Quaternion.Euler((-18f-6f*turn)*weight,0f,(10f-26f*turn)*weight);
        return basis*tilt*Quaternion.AngleAxis(travel*(quiet?12f:44f),Vector3.up);
    }

    internal void Travel(Vector3 position,float metres,bool incoming,float remaining)
    {
        if(!rotor)return;
        if(incoming)
        {
            back+=metres;
            if(!turning)
            {
                turning=true;
                // Discard the old ribbon so its gradient cannot reverse
                // into a bright doubled streak across the operator's view.
                wake.Clear();
                wake.startColor=new Color(.46f,.917f,1,quiet?.32f:.73f);
                wake.endColor=new Color(.59f,.32f,1,0f);
            }
        }
        travelled+=metres;
        rotor.transform.SetPositionAndRotation(position,Orientation(seat,travelled,back,incoming?remaining:2f,quiet));
    }
    public void Dispose()
    {
        if(!rotor)return;
        rotor.SetActive(false);
        Object.Destroy(rotor);
    }
}
