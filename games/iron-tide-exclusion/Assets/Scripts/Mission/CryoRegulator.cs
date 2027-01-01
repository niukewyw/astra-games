using UnityEngine;

[DisallowMultipleComponent]
public sealed class CryoRegulator : MonoBehaviour,IInteractable
{
    [SerializeField] private Renderer indication;
    [SerializeField] private Transform wheel,needle;
    [SerializeField] private int branch;
    private Quaternion home,dial;
    private MaterialPropertyBlock block;
    private CryoRecovery room;
    private float opening=-10;
    private bool turning;
    private int lamp=-1;
    public int Branch=>branch;
    public bool Terminal=>branch==0;
    public bool Open=>room && (Terminal?room.Online:(room.State&branch)!=0);
    public bool Turning=>turning;
    public InteractionHint Prompt
    {
        get
        {
            if(!room || Open)return "";
            if(turning)return "阀门换向中";
            if(Terminal)
            {
                return room.Ready?InteractionHint.Use("切断巡检机电源"):"先接通供液和回流";
            }
            return branch==CryoRecovery.FeedBranch?InteractionHint.Use("接通供液"):InteractionHint.Use("接通回流");
        }
    }

#if UNITY_EDITOR
    public void Author(int bit,Transform handwheel,Transform pointer,Renderer light)
    { branch=bit;wheel=handwheel;needle=pointer;indication=light; }
#endif
    public void Bind(CryoRecovery owner)
    {
        room=owner;
        home=wheel.rotation;
        dial=needle.rotation;
        block=new MaterialPropertyBlock();
        Rotate(Open?1:0);
        Refresh();
    }
    public void Interact(PlayerController player)
    {
        if(!room || !room.Inside || Open || turning || !player || MissionDirector.IsGameOver)return;
        if(Terminal){room.TripBreaker();return;}
        opening=Time.time;
        turning=true;
        AudioFeedback.Instance?.TurnWheel(transform.TransformPoint(0,.92f,.56f),branch==CryoRecovery.FeedBranch);
        NoiseSystem.Emit(transform.position,11,.49f,gameObject);
    }
    private void Rotate(float amount)
    {
        float angle=Terminal?-95:branch==CryoRecovery.FeedBranch?229:-229;
        wheel.rotation=Quaternion.AngleAxis(angle*amount,transform.forward)*home;
        float reading=Mathf.Lerp(-116,49,Mathf.SmoothStep(0,1,amount));
        needle.rotation=Quaternion.AngleAxis(reading,transform.forward)*dial;
    }
    private void Refresh()
    {
        int level=Open?4:turning?3:Terminal && !room.Ready?0:1;
        if(level==lamp)return;
        lamp=level;
        Color tint=level switch
        {
            4=>new Color(.09f,1,.47f),
            3=>new Color(1,.31f,.058f),
            2=>new Color(.31f,.83f,1),
            1=>new Color(1,.576f,.084f),
            _=>new Color(.16f,.17f,.25f)
        };
        CryoRecovery.Illuminate(indication,block,tint,1.68f);
    }
    private void Update()
    {
        if(!room || Time.deltaTime<=0)return;
        if(turning)
        {
            var t=Mathf.Clamp01((Time.time-opening)/.86f);
            Rotate(Mathf.SmoothStep(0,1,t)+Mathf.Sin(t*Mathf.PI)*Mathf.Sin(t*16)*.023f);
            if(t>=1)
            {
                turning=false;
                room.Operate(this);
            }
        }
        else if(Terminal) Rotate(Open?1:0);
        Refresh();
    }
}
