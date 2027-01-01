using UnityEngine;

/// <summary>Lateral peek with a swept helmet. The centre ray, audible listener, gun rig and
/// visible target share the same head. Releasing either key never teleports the body.</summary>
internal sealed class ShoulderLean
{
    private const float Reach=.435f;
    private const float Drop=.087f;
    private const float Helmet=.151f;
    private const float Margin=.018f;
    private readonly CharacterController body;
    private readonly SphereCollider head;
    private float speed;
    public float Amount { get; private set; }

    internal ShoulderLean(CharacterController controller)
    {
        body=controller;
        var shell=new GameObject("Exposed helmet"){layer=body.gameObject.layer};
        shell.transform.SetParent(body.transform,false);
        head=shell.AddComponent<SphereCollider>();
        head.enabled=false;
        head.radius=Helmet;
    }

    public void Reset()
    {
        Amount=speed=0;
        head.enabled=false;
    }

    private static Vector3 Offset(float value)=>new Vector3(value*Reach,-Drop*value*value,0);

    private float Sweep(float value,Vector3 neck)
    {
        if(Mathf.Abs(value)<.0001f)return 0;
        var origin=body.transform.TransformPoint(neck);
        var delta=body.transform.TransformDirection(Offset(value));
        // Check the eye first, including the case where a moving hatch entered the swept sphere.
        if(Physics.CheckSphere(origin,Helmet,PlayerController.QueryMask,QueryTriggerInteraction.Ignore))return 0;
        float width=delta.magnitude;
        if(!Physics.SphereCast(origin,Helmet,delta/width,out var contact,width+Margin,
            PlayerController.QueryMask,QueryTriggerInteraction.Ignore))return value;
        // Keep the reprojected quadratic path outside the wall after shortening the stroke.
        float amount=value*Mathf.Clamp01((contact.distance-Margin)/width);
        for(int i=0;i<5 && Mathf.Abs(amount)>.0001f;i++)
        {
            var stand=body.transform.TransformPoint(neck+Offset(amount));
            if(!Physics.CheckSphere(stand,Helmet+Margin*.26f,PlayerController.QueryMask,QueryTriggerInteraction.Ignore))return amount;
            amount*=.72f;
        }
        return 0;
    }

    public void Place(Transform camera,OperatorInput frame,float eyeHeight,float pitch,bool allow,bool steady,float dt)
    {
        int requested=allow ? (frame.Has(OperatorAction.LeanRight)?1:0)-(frame.Has(OperatorAction.LeanLeft)?1:0):0;
        var neck=new Vector3(0,eyeHeight,0);
        if(requested==0 && Amount==0)
        {
            camera.localPosition=neck;
            camera.localRotation=Quaternion.Euler(pitch,0,0);
            return;
        }

        float candidate=Mathf.SmoothDamp(Amount,requested,ref speed,requested==0?.074f:.114f,11f,dt);
        if(Mathf.Abs(candidate-requested)<.002f) {candidate=requested;speed=0;}
        Amount=Sweep(candidate,neck);
        if(!Mathf.Approximately(candidate,Amount))speed=0;
        Vector3 local=neck+Offset(Amount);
        camera.localPosition=local;
        camera.localRotation=Quaternion.Euler(pitch,0,steady?0:-Amount*7.7f);
        // The sweep limits the helmet, not just the viewpoint. A clean ray to the eye
        // must hit the player even when the main capsule is completely behind cover.
        bool exposed=Mathf.Abs(Amount)>.03f;
        if(exposed)
        {
            head.transform.localPosition=local;
            if(!head.enabled)
            {
                head.enabled=true;
                Physics.IgnoreCollision(head,body);
            }
            Physics.SyncTransforms();
        }
        else if(head.enabled)head.enabled=false;
    }
}
