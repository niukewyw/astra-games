using System;
using UnityEngine;

/// <summary>Reversible service hoist. Move the rider with the character controller, keeping
/// look and gun control active. The opposing landing gate stays locked over the shaft.</summary>
[DefaultExecutionOrder(-95)]
[DisallowMultipleComponent]
public sealed class TideLift : MonoBehaviour,IInteractable
{
    public Transform Platform=>transform;
    public Vector3 Button=>button.position;
    public float Height=>transform.localPosition.y-basePosition.y;
    public bool Moving=>state!=Motion.Docked;
    public bool Up {get;private set;}
    private enum Motion {Docked,Securing,Rising,Releasing}
    private Motion state;
    private TideOperation host;
    private HoistDrive transmission;
    private Transform button,left,right;
    private MeshRenderer lights;
    private MaterialPropertyBlock bulb;
    private Vector3 basePosition,leftOrigin,rightOrigin,buttonOrigin;
    private BoxCollider front,lower,upper;
    private float elapsed;
    private CharacterController controller;
    private TideProfile Profile=>host.Deck.Profile;
    public InteractionHint Prompt=>Moving?"货梯转运中":InteractionHint.Use(Up?"降至泵房":"升至检修廊");
    public void Bind(TideOperation owner,BoxCollider lowerGate,BoxCollider upperGate)
    {
        host=owner;
        transmission=new HoistDrive(transform.parent);
        WorkshopAnchor.Pin(transform);
        basePosition=transform.localPosition;
        lower=lowerGate; upper=upperGate;
        var joints=GetComponentsInChildren<Transform>(true);
        Transform FindPart(string key)=>Array.Find(joints,x=>x.name==key) ?? throw new InvalidOperationException("Missing lift joint "+key);
        left=FindPart("LiftGateLeft"); right=FindPart("LiftGateRight");
        button=FindPart("LiftPress");
        lights=FindPart("Signal_TideLift").GetComponent<MeshRenderer>();
        bulb=new MaterialPropertyBlock();
        leftOrigin=left.localPosition;rightOrigin=right.localPosition;buttonOrigin=button.localPosition;
        void Hull(string id,Vector3 p,Vector3 size,bool interactive=false)
        {
            var mount=new GameObject(id).transform;
            mount.SetParent(transform,false);
            mount.localPosition=p;
            var c=mount.gameObject.AddComponent<BoxCollider>();
            c.size=size;
            if(interactive) front=c;
        }
        Hull("Car floor",new Vector3(0,-.22f,0),new Vector3(5.91f,.44f,4.4f));
        Hull("Fold gate",new Vector3(0,1.3f,-2.08f),new Vector3(2.68f,2.6f,.13f),true);
        for(int i=-1;i<=1;i+=2)
        {
            Hull("Entry guard",new Vector3(i*2.12f,1.22f,-2.1f),new Vector3(1.61f,2.44f,.17f));
            Hull("Side rail",new Vector3(i*2.86f,1.22f,0),new Vector3(.18f,2.44f,4.32f));
        }
        Hull("Rear guard",new Vector3(0,1.22f,2.1f),new Vector3(5.91f,2.44f,.17f));
        var call=gameObject.AddComponent<BoxCollider>();
        call.center=transform.InverseTransformPoint(button.position);
        call.size=new Vector3(.65f,.75f,.4f);
        Restore(false);
    }
    public void Restore(bool arrived)
    {
        Up=arrived;
        state=Motion.Docked;
        elapsed=0;
        transform.localPosition=basePosition+Vector3.up*(Up?TideDeck.Gallery:0);
        transmission.Set(Height);
        lower.enabled=Up; upper.enabled=!Up;
        Gate(1f,0f);
    }
    public void Power(bool powered)
    {
        lights.GetPropertyBlock(bulb);
        bulb.SetColor("_EmissionColor",powered?new Color(.3f,2.9f,2f):new Color(1.8f,.38f,.11f));
        lights.SetPropertyBlock(bulb);
    }
    private void Gate(float gap,float depressed)
    {
        static void Slide(Transform part,Vector3 origin,Vector3 change)
            => part.localPosition=origin+part.parent.InverseTransformVector(change);
        Slide(left,leftOrigin,-transform.right*(gap*1.345f));
        Slide(right,rightOrigin,transform.right*(gap*1.345f));
        Slide(button,buttonOrigin,transform.forward*(depressed*.028f));
        front.enabled=gap<.98f;
    }
    public bool Aboard(Vector3 feet)
    {
        var local=transform.InverseTransformPoint(feet);
        return Mathf.Abs(local.x)<=2.71f && local.z>=-1.68f && local.z<=1.89f && local.y>=-.14f && local.y<1.7f;
    }
    public void Interact(PlayerController player)
    {
        if(!player || Moving || MissionDirector.IsGameOver || ProductMenuController.IsPaused) return;
        if(!Aboard(player.transform.position))
        {
            HUDController.Instance?.ShowMessage("请先站进货梯",1.7f);
            return;
        }
        controller=player.GetComponent<CharacterController>();
        State(Motion.Securing);
        lower.enabled=upper.enabled=true;
        Gate(1f,1);
        front.enabled=true;
        AudioFeedback.Instance?.PlayLiftAt(Button);
        HUDController.Instance?.ShowMessage(Up?"正在下降  ·  注意下层蒸汽":"正在上升  ·  上层守卫可能听见升降机",3f);
    }
    private void State(Motion next) {state=next;elapsed=0;}
    private void Update()
    {
        if(!Moving || MissionDirector.IsGameOver || Time.deltaTime<=0 || ProductMenuController.IsPaused) return;
        if(!controller || !controller.enabled || !Aboard(controller.transform.position))
        {
            // Roll back to whichever landing was safe when this ride began.
            Restore(Up);
            if(controller && controller.enabled)
                controller.GetComponent<PlayerController>().ReturnToFloor(Up?TideOperation.Landing:new Vector3(0,.11f,16.1f),Up?180:0,0);
            HUDController.Instance?.ShowMessage("乘员离开轿厢  ·  货梯已安全复位",2.4f);
            return;
        }
        elapsed+=Time.deltaTime;
        float open=TideProfile.TravelEase(elapsed/Profile.gateSeconds);
        switch(state)
        {
            case Motion.Securing:
                Gate(1-open,1-open);
                front.enabled=true;
                if(elapsed>=Profile.gateSeconds)
                {
                    State(Motion.Rising);
                    NoiseSystem.Emit(transform.position,22,.75f,gameObject);
                }
                break;
            case Motion.Rising:
                float u=TideProfile.TravelEase(elapsed/Profile.riseSeconds);
                float step=TideDeck.Gallery*(Up?1f-u:u)-Height;
                if(Mathf.Abs(step)>0f)
                {
                    // Raise the rider first on ascent, lower the slab first on descent.
                    if(step>0)controller.Move(Vector3.up*step);
                    transform.localPosition+=Vector3.up*step;
                    transmission.Set(Height);
                    Physics.SyncTransforms();
                    if(step<0)controller.Move(Vector3.up*step);
                }
                if(elapsed>=Profile.riseSeconds)
                {
                    transform.localPosition=basePosition+Vector3.up*(Up?0:TideDeck.Gallery);
                    transmission.Set(Height);
                    State(Motion.Releasing);
                    AudioFeedback.Instance?.PlayDoorAt(Button);
                }
                break;
            case Motion.Releasing:
                Gate(open,0);
                if(elapsed>=Profile.gateSeconds)
                {
                    Restore(!Up);
                    host.Docked();
                }
                break;
        }
    }
}
