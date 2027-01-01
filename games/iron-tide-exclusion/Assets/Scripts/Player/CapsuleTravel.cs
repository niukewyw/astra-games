using System;
using UnityEngine;

// CharacterController.velocity describes only the most recent Move. On a
// busy frame keep each horizontal sweep inside the usable capsule radius,
// but report the complete frame to the gait, footsteps and sight carrier.
internal static class CapsuleTravel
{
    internal static int Count(Vector3 motion,float radius,float skin)
    {
        float stride=Mathf.Max(.04f,(radius-skin)*.85f);
        float flat2=motion.x*motion.x+motion.z*motion.z;
        if(flat2<=stride*stride && Mathf.Abs(motion.y)<=radius*1.5f)return 1;
        return Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Mathf.Sqrt(flat2)/stride,Mathf.Abs(motion.y)/Mathf.Max(.04f,radius*1.5f))));
    }

    // Drop only the distance the support plane loses in this stride.
    // An open step edge has no qualifying support. Never carry this
    // correction into free fall or add it to the player's jump velocity.
    internal static float GradeDrop(Vector3 step,Vector3 normal,float minY)
    {
        if(step.y>=0f || normal.y<minY || normal.y>=.9999f)return step.y;
        float fall=(step.x*normal.x+step.z*normal.z)/normal.y;
        return fall>0f?Mathf.Min(step.y,-fall-.004f):step.y;
    }
    private static Vector3 FollowGrade(CharacterController body,Vector3 step)
    {
        if(step.y>=0 || !body.isGrounded || step.x*step.x+step.z*step.z<step.y*step.y*.52f)return step;
        // Probe the foot of the true controller, including a crouching one.
        var heel=body.transform.TransformPoint(body.center)-Vector3.up*(body.height*.5f);
        const float lift=.14f;
        float r=body.radius, skin=body.skinWidth;
        if(!Physics.Raycast(heel+Vector3.up*lift,Vector3.down,out var floor,lift+r+skin,
            RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore))return step;
        float up=floor.normal.y;
        if(up>=.9999f || up<=.1f)return step;
        float touching=(r+skin)/up-r;
        if(floor.distance-lift>touching+.043f)return step;
        step.y=GradeDrop(step,floor.normal,Mathf.Cos(body.slopeLimit*Mathf.Deg2Rad));
        return step;
    }

    internal static CollisionFlags Move(CharacterController body,Vector3 motion,float elapsed,out Vector3 velocity
#if UNITY_EDITOR || TIDE_QA
        ,Action<Vector3> observe=null
#endif
    )
    {
        int count=Count(motion,body.radius,body.skinWidth);
        Vector3 origin=body.transform.position;
        var stride=motion/count;
        CollisionFlags contacts=CollisionFlags.None;
        for(int index=0;index<count;index++)
        {
            var hit=body.Move(FollowGrade(body,stride));
            contacts|=hit;
            if(stride.y>0f && (hit&CollisionFlags.Above)!=0)stride.y=0;
#if UNITY_EDITOR || TIDE_QA
            observe?.Invoke(body.transform.position);
#endif
        }
        velocity=elapsed>0f?(body.transform.position-origin)/elapsed:Vector3.zero;
        return contacts;
    }
}
