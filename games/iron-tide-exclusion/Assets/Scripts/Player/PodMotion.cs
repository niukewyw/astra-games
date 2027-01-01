using UnityEngine;

// A device sits in the reference wrist frame of the exported glove. Each
// seat is measured against both the hero mesh and the distant model.
// The 15 joint angles use OperatorGesture.Hand's order, in degrees.
internal static class PodMotion
{
    internal sealed class Seat
    {
        internal readonly Vector3 Palm;
        internal readonly Quaternion Cant;
        internal readonly float ThumbRoll;
        internal readonly float[] Curl;
        internal Seat(Vector3 palm,Quaternion cant,float roll,params float[] angles)
        {
            Palm=palm;
            Cant=cant;
            ThumbRoll=roll;
            Curl=angles;
        }
    }
    internal static readonly Seat[] Seats={
        // Pulse
        new Seat(new Vector3(-0.072710f,0.004701f,0.088615f),Quaternion.Euler(7.004f,-143.506f,4.688f),-8.836f,
            -12.938f,-6.84f,-4.656f,30.778f,21.472f,31.616f,20.838f,30.355f,20.629f,
            -13.698f,13.984f,17.801f,19.224f,-3.031f,-6.237f),
        // A4
        new Seat(new Vector3(-0.066593f,-0.007383f,0.085921f),Quaternion.Euler(8.213f,-148.542f,-9.268f),-17.69f,
            -6.859f,1.622f,3.878f,22.485f,16.521f,28.742f,20.073f,33.665f,21.944f,
            -14.926f,3.11f,6.857f,23.596f,-8.131f,-10.253f),
        // L5
        new Seat(new Vector3(-0.064333f,0.006284f,0.083404f),Quaternion.Euler(2.898f,-138.441f,3.951f),-7.56f,
            -18.481f,-16.007f,-9.886f,20.744f,11.462f,21.318f,11.832f,23.407f,12.93f,
            -13.042f,14.21f,15.012f,15.156f,-0.276f,1.078f)
    };

    internal const float Hold=.184f;
    private const float Ready=TacticalKit.PodRelease-.018f;
    private static readonly Quaternion Toss=Quaternion.Euler(4f,-154f,6f);
    private const int World=RuntimeNavMeshBuilder.GeometryMask | 1 | (1<<12);
    private static float Ease(float a,float b,float now)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,now));
    internal static Quaternion Release(Quaternion eye)=>eye*Toss;

    // Carry the slung weapon from the supporting shoulder. A very steep
    // downward sight would otherwise put its receiver on the launch axis.
    internal static float Sling(TacticalKit kit)
    {
        if(!kit || kit.Action!=TacticalAction.Throw || kit.Selected==PodMode.Rotor)return 0;
        float age=kit.Age;
        return Ease(0,.138f,age)*(1-Ease(.483f,TacticalKit.PodDuration,age));
    }

    internal static OperatorGesture.Motion Lift(float age,bool committed,bool reduced,bool outside,Pose eye,Vector3 launch)
    {
        float grip=Ease(0,.083f,age)*(1-Ease(.543f,TacticalKit.PodDuration,age));
        float rise=Ease(.063f,Hold,age);
        float cast=Ease(Hold,Ready,age);
        float reach=Ease(TacticalKit.PodRelease,.45f,age);
        float back=Ease(.457f,.671f,age);
        // Fingers stay on the case until the physical object separates.
        float spread=Ease(TacticalKit.PodRelease,.39f,age)*(1-Ease(.468f,.675f,age));
        float gain=reduced?.52f:1;
        float pitch=-Mathf.Asin(Mathf.Clamp((eye.rotation*Vector3.forward).y,-1,1))*Mathf.Rad2Deg;
        var level=eye.rotation*Quaternion.Euler(-pitch,0,0);
        var basis=outside ? level*Quaternion.Euler(Mathf.Clamp(pitch,-41,28),0,0) : eye.rotation;
        var low=outside?new Vector3(.364f,-.349f,.243f):new Vector3(.248f,-.338f,.292f);
        var high=outside?new Vector3(.374f,-.074f,.248f):new Vector3(.143f,-.095f,.312f);
        var hand=Vector3.Lerp(low,high,rise);
        hand+=new Vector3(.029f*gain,.021f,-.009f)*Mathf.Sin(cast*Mathf.PI);
        var mount=Quaternion.Euler(-13+8*rise,-134-15*rise,(-5+12*rise)*gain);
        var point=Vector3.Lerp(eye.position+basis*hand,launch,cast);
        var facing=Quaternion.Slerp(basis*mount,Release(eye.rotation),cast);
        var along=Vector3.Lerp(new Vector3(.091f,-.144f,.428f),low,back);
        point=Vector3.Lerp(point,eye.position+basis*along,reach);
        var sweep=Quaternion.Euler(15-23*back,-167+25*back,(-17+24*back)*gain);
        facing=Quaternion.Slerp(facing,basis*sweep,reach);

        // A corner can be closer to the right elbow than the reticle.
        // Tuck along the surface normal, keeping tangential travel.
        if(outside && (age<Ready || age>TacticalKit.PodRelease))
        {
            Vector3 delta=point-eye.position;
            float length=delta.magnitude;
            if(length>.001f && Physics.SphereCast(eye.position,TacticalImpact.PodRadius,
                delta/length,out var hit,length,World,QueryTriggerInteraction.Ignore))
                point+=hit.normal*(.004f+Mathf.Max(0,-Vector3.Dot(hit.normal,delta/length))*(length-hit.distance));
        }
        return new OperatorGesture.Motion(point,facing,grip,spread,
            !committed && age>=.082f && age<TacticalKit.PodRelease);
    }

    internal static void Fit(Transform wrist,Transform fore,Vector3 shoulder,Quaternion seat,
        OperatorGesture.Motion frame,Seat mount)
    {
        // Align after shoulder-camera compensation. Clamp only to the
        // two arm links. A bent elbow must survive a lens or shoulder cut.
        var turn=frame.Rotation*Quaternion.Inverse(mount.Cant);
        var target=frame.Grip-turn*mount.Palm;
        var desired=Quaternion.Slerp(wrist.rotation,turn*Quaternion.Inverse(seat),frame.Weight);
        var point=Vector3.Lerp(wrist.position,target,frame.Weight);
        float reach=OperatorPose.UpperArm+Vector3.Distance(wrist.position,fore.position)-.009f;
        point=Vector3.MoveTowards(shoulder,point,reach);
        var rotation=desired*Quaternion.Inverse(wrist.rotation);
        fore.SetPositionAndRotation(point+rotation*(fore.position-wrist.position),rotation*fore.rotation);
        wrist.SetPositionAndRotation(point,desired);
    }
}
