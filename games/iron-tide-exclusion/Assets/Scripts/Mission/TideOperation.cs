using UnityEngine;

/// <summary>Optional local controls. The hoist always connects both combat floors.</summary>
[DisallowMultipleComponent]
public sealed class TideOperation : MonoBehaviour
{
    public TideDeck Deck {get;private set;}
    public TideLatch[] Locks {get;}=new TideLatch[2];
    public TideVent[] Vents {get;}=new TideVent[4];
    public TideLift Lift {get;private set;}
    public Vector3 Coil=>Deck.Ring.position;
    public float SynchronizationAge=>Time.time-syncedAt;
    public static Vector3 Landing=>new Vector3(0,TideDeck.Gallery+.1f,16.1f);
    private float nextFall,syncedAt=-100;
    private int isolated;
    private bool warned;
    private SignalReceiver[] receivers;
    private MissionDirector mission;
    public void Bind(TideDeck well,MissionDirector owner)
    {
        mission=owner; Deck=well;
        Deck.ValidateDeck();
        for(int i=0;i<Vents.Length;i++)
        {
            Vents[i]=Deck.Vents[i].gameObject.AddComponent<TideVent>();
            Vents[i].Bind(Deck.Profile,i);
        }
        for(int i=0;i<Locks.Length;i++)
        {
            Locks[i]=Deck.Latches[i].gameObject.AddComponent<TideLatch>();
            Locks[i].Bind(this,i);
        }
        var gateA=Deck.transform.Find("Lower landing").GetComponent<BoxCollider>();
        var gateB=Deck.transform.Find("Upper landing").GetComponent<BoxCollider>();
        Lift=Deck.Car.gameObject.AddComponent<TideLift>();
        Lift.Bind(this,gateA,gateB);
        Lift.Power(true);
        receivers=Deck.GetComponentsInChildren<SignalReceiver>();
        foreach(var receiver in receivers)receiver.Bind(0,true);
    }

    public void Unlock(int index)
    {
        if(!Locks[index].Cleared || MissionDirector.IsGameOver)return;
        isolated|=1<<index;
        Vents[index*2].Isolate();
        Vents[index*2+1].Isolate();
        Deck.SetStage(isolated==3?7:isolated);
        AudioFeedback.Instance?.PlayRelayAt(Locks[index].Handle);
        HUDController.Instance?.ShowMessage(index==0?"西侧喷口已关闭":"东侧喷口已关闭",2.5f);
    }
    public void Docked()
    {
        HUDController.Instance?.ShowMessage(Lift.Up ? "上层检修廊  ·  再次按下升降钮可返回" : "下层泵房",2.4f);
    }

    public void Pulse(Transform view)
    {
        if(!Deck || MissionDirector.IsGameOver)return;
        var actor=PlayerController.Instance;
        if(!actor)return;
        foreach(var receiver in receivers)
        {
            if(!receiver.Matches(view))continue;
            receiver.Bind(receiver.Side,false);
            actor.Recover(30);
            if(actor.Kit)actor.Kit.Refill();
            AudioFeedback.Instance?.PlayRelayAt(receiver.Face);
            HUDController.Instance?.ShowMessage(receiver.Location+"感应补给  ·  生命与装置已补充",2.5f);
            return;
        }
        if(view.position.y>=TideDeck.Gallery+.25f && Deck.Profile.CanSynchronize(view.position,view.forward,Coil) &&
           !Physics.Linecast(view.position,Coil,RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore))
        {
            syncedAt=Time.time;
            var group=mission.Encounter;
            int hits=0;
            for(int i=0;group && i<group.ActorCount;++i)
            {
                var target=group.ActorAt(i);
                if(target && (target.transform.position-Coil).sqrMagnitude<18*18 && target.SuppressByArc())++hits;
            }
            AudioFeedback.Instance?.PlayRelayAt(Coil);
            HUDController.Instance?.ShowMessage($"主轴放电  ·  干扰 {hits} 台敌机",2.2f);
            return;
        }
        int disabled=0;
        foreach(var vent in Vents)if(vent.Inhibit(actor.transform.position))disabled++;
        if(disabled>0)
            HUDController.Instance?.ShowMessage($"喷口暂停  ·  安全窗口 {Deck.Profile.inhibitSeconds:0.#} 秒",2f);
    }

    private void Update()
    {
        if(!Deck || Time.deltaTime<=0 || MissionDirector.IsGameOver || ProductMenuController.IsPaused)return;
        var actor=PlayerController.Instance;
        if(!actor || Lift.Moving)return;
        var feet=actor.transform.position;
        if(!warned && !Lift.Up && Mathf.Abs(feet.x)>12.8f && feet.z>-13f && feet.z<1.5f)
        {
            warned=true;
            HUDController.Instance?.ShowMessage("高压蒸汽  ·  按 "+HeliosUI.KeyName(BindingAction.Pulse)+" 暂停喷口",2.7f);
        }
        if(Time.time<nextFall || feet.y>=(Lift.Up?TideDeck.Gallery-2.2f:-2f))return;
        nextFall=Time.time+2f;
        if(actor.ApplyDamage(new DamageInfo(15f,feet,Vector3.up,gameObject)) && actor.CurrentHealth<=0)return;
        actor.ReturnToFloor(Lift.Up?Landing:Deck.Entry.position,Lift.Up?180:0,0);
        HUDController.Instance?.ShowMessage("防坠索已将你拉回平台",2.5f);
    }
}
