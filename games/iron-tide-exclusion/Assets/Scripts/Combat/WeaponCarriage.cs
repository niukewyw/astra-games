using UnityEngine;

// Evaluate clearance against the *rest* transform. Sweeping the already retracted
// weapon would cause it to extend into a wall on every second frame.
internal struct WeaponCarriage
{
    public float Compression {get;private set;}
    public float Lift {get;private set;}
    public float Skid {get;private set;}
    private float compressionVelocity, liftVelocity, skidVelocity;
    private bool airborne;
    private float fall, sink, elapsed, airLift;

    public static float Clearance(Vector3 eye,Quaternion orientation,Vector3 restingTip)
    {
        float depth=restingTip.z;
        if(depth<.12f)return 0;
        const float radius=.084f;
        float distance=depth+.155f;
        var forward=orientation*Vector3.forward;
        var axis=orientation*restingTip.normalized;
        const int mask=RuntimeNavMeshBuilder.GeometryMask;
        if(Physics.SphereCast(eye,radius,forward,out var central,distance,mask,QueryTriggerInteraction.Ignore))
            distance=Mathf.Min(distance,central.distance+radius);
        float incidence=Vector3.Dot(axis,forward);
        if(Physics.SphereCast(eye,radius,axis,out var lateral,(depth+.17f)/incidence,mask,QueryTriggerInteraction.Ignore))
            distance=Mathf.Min(distance,(lateral.distance+radius)*incidence);
        return Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(depth+.135f,.328f,distance));
    }

    public void Advance(float clearance,float upSpeed,float sideSpeed,bool planted,float dt)
    {
        if(dt<=0)return;
        Compression=Mathf.SmoothDamp(Compression,clearance,ref compressionVelocity,
            clearance>Compression?.056f:.119f,20f,dt);
        if(planted && airborne && fall< -3.25f)
        {
            // The hands keep going down after the boots touch; one recovery, no camera bounce.
            sink=Mathf.Min(1.54f,-fall*.204f);
            elapsed=0f;
        }
        airborne=!planted;
        fall=planted?0:Mathf.Min(fall,upSpeed);
        float lift=planted?0:Mathf.Clamp(-upSpeed*.00255f,-.021f,.0138f);
        airLift=Mathf.SmoothDamp(airLift,lift,ref liftVelocity,.094f,2.4f,dt);
        elapsed=Mathf.Min(1,elapsed+dt);
        Lift=airLift-sink*elapsed*Mathf.Exp(-18f*elapsed);
        Skid=Mathf.SmoothDamp(Skid,Mathf.Clamp(sideSpeed/5.2f,-1,1),ref skidVelocity,.102f,20f,dt);
    }

    public void Offset(float stance,float motion,float lean,out Vector3 position,out Vector3 angle)
    {
        float close=stance*Compression;
        float weight=stance*motion;
        position=new Vector3(.017f,.076f,-.190f)*close
            +new Vector3(-Skid*.0078f+lean*.015f,Lift,-Mathf.Abs(lean)*.014f)*weight;
        angle=new Vector3(8.5f,-70.3f,21f)*close
            +new Vector3(-Lift*77,-1.84f*Skid+lean*1.19f,Skid*2.22f-lean*3.17f)*weight;
    }
}
