using UnityEngine;

// The hand is measured from the FBX wrist in the closed pistol grip.
// Grip and Cant are in that calibrated frame and do not scale with FOV.
internal static class T6Motion
{
    internal static readonly Vector3 Palm=new Vector3(-.05112f,.01036f,.06408f);
    internal static readonly Quaternion Cant=Quaternion.Euler(-2.1f,0,0);
    // Finger order matches OperatorGesture.Hand.Fingers.
    internal static readonly float[] Curl={-27.68f,-21,-12,.2f,2,4.66f,1,7.81f,2,-6.04f,-.52f,2,3,-1.97f,-1};
    internal const float ThumbRoll=2;
    private const int World=RuntimeNavMeshBuilder.GeometryMask | 1 | (1<<12);

    internal static float Grasp(float lift)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(lift/.32f));

    internal static OperatorGesture.Motion Raise(T6Guard guard,Transform eye,bool reduced,bool outside,float eyeHeight)
    {
        float now=Time.time;
        float lift=guard.Lift(now);
        float strength=reduced?.21f:1f;
        float kick=guard.Impact(now)*strength;
        float pulse=guard.Pulse(now)*strength;
        // Free the wrist first. The far corner comes up from beside the
        // hip only once the hand has left the trigger and curled round the
        // grip. Reverse that path when putting the shield away.
        float grasp=Grasp(lift);
        float rise=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,1,lift));
        float pitch=Mathf.Asin(Mathf.Clamp(-eye.forward.y,-1,1))*Mathf.Rad2Deg;
        float overhead=Mathf.SmoothStep(0,1,Mathf.InverseLerp(35,63,-pitch));
        float crouch=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.48f,1.06f,eyeHeight));
        float close=0;
        var level=eye.rotation*Quaternion.Euler(-pitch,0,0);
        if(outside && Physics.SphereCast(eye.position,.08f,level*Vector3.forward,out var front,
            .65f,World,QueryTriggerInteraction.Ignore))
            close=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.59f,.352f,front.distance));
        // A bent knee occupies the low draw path. Bring the hand up and
        // forward before pulling the rim across, and straighten it at a wall.
        var low=outside?new Vector3(.308f,-.59f+.194f*crouch,.263f+.134f*crouch):new Vector3(.441f,-.582f,.188f);
        var high=outside?new Vector3(.153f-.067f*overhead,-.144f,.454f):new Vector3(.282f,-.177f,.402f);
        var hand=Vector3.Lerp(low,high,rise);
        if(!outside)hand.x+=.058f*rise*(1-rise)*4;
        hand+=new Vector3(.009f*kick-.027f*pulse,.018f*kick-.014f*pulse,.066f*pulse-.047f*kick);
        var mount=Quaternion.Euler(Mathf.Lerp(6,-6,rise)-6*kick+8*pulse,
            Mathf.Lerp(outside?4:49,outside?3:11,rise)+3*kick,Mathf.Lerp(outside?-3:-15,-8,rise)-5*kick+4*pulse);
        // The neck can pitch further than a braced shoulder. At steep
        // angles keep the lower plates in front of the operator's waist.
        float tilt=outside ? Mathf.Clamp(pitch,-54,35)*rise*(1-close) : pitch;
        var carrier=eye.rotation*Quaternion.Euler(tilt-pitch,0,0);
        var rotation=carrier*mount;
        var point=eye.position+carrier*hand;
        if(outside && lift>.025f)
        {
            // Fit the face of the actual slab to nearby walls independently
            // of game collision. The optical view has its own depth target.
            var center=point+rotation*(Vector3.forward*.013f-T6Rig.Grip);
            var path=center-eye.position;
            float distance=path.magnitude;
            var half=new Vector3(.216f,.254f,.055f)+new Vector3(.012f,.011f,0)*guard.Extension(now);
            if(distance>.001f && Physics.BoxCast(eye.position,half,path/distance,out var hit,rotation,
                distance,World,QueryTriggerInteraction.Ignore))
            {
                // Retain lateral travel at a flat wall. Moving back along
                // the whole diagonal would fold the grip into the torso.
                float tuck=Mathf.Max(0,distance-hit.distance+.009f);
                point+=hit.normal*Mathf.Max(0,-Vector3.Dot(path/distance,hit.normal))*tuck;
            }
        }
        return new OperatorGesture.Motion(point,rotation,grasp,0,grasp>=.999f);
    }

    internal static void Fit(Transform wrist,Transform fore,Vector3 shoulder,Quaternion seat,OperatorGesture.Motion frame)
    {
        var turn=frame.Rotation*Cant;
        Vector3 target=frame.Grip-turn*Palm;
        var desired=Quaternion.Slerp(wrist.rotation,turn*Quaternion.Inverse(seat),frame.Weight);
        var point=Vector3.Lerp(wrist.position,target,frame.Weight);
        float reach=OperatorPose.UpperArm+Vector3.Distance(wrist.position,fore.position)-.011f;
        point=Vector3.MoveTowards(shoulder,point,reach);
        var q=desired*Quaternion.Inverse(wrist.rotation);
        fore.SetPositionAndRotation(point+q*(fore.position-wrist.position),q*fore.rotation);
        wrist.SetPositionAndRotation(point,desired);
    }
}
