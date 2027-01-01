using UnityEngine;

/// <summary>Cooling valves and a local breaker. Both passages are open throughout combat.</summary>
[DisallowMultipleComponent]
public sealed class CryoRecovery : MonoBehaviour
{
    [SerializeField] private GameObject hall;
    [SerializeField] private CryoAirlock inlet,outlet;
    [SerializeField] private CryoRegulator feed,drain,exchange;
    [SerializeField] private Renderer[] reservoirs;
    [SerializeField] private Transform[] sentryStations;
    private MissionDirector owner;
    private MaterialPropertyBlock[] blocks;
    private static readonly int Base=Shader.PropertyToID("_Color");
    private static readonly int Glow=Shader.PropertyToID("_EmissionColor");
    private readonly CryoSentry[] guards=new CryoSentry[2];
    private float nextColour;
    private bool visited;
    // Keep a ten-centimetre buffer inside the vestibule before permitting sentry fire.
    public const float GatePlane=13.5f;
    public const float Threshold=GatePlane+.1f;
    public const int FeedBranch=1,DrainBranch=2;
    public bool Inside=>owner && PlayerController.Instance && PlayerController.Instance.transform.position.z>Threshold;
    public bool Online=>owner && owner.SentriesOffline;
    public bool Ready=>State==(FeedBranch|DrainBranch);
    public int State {get;private set;}
    public CryoAirlock Inlet=>inlet;
    public CryoAirlock Outlet=>outlet;
    public CryoRegulator Feed=>feed;
    public CryoRegulator Drain=>drain;
    public CryoRegulator Exchange=>exchange;
    public CryoSentry Sentry(int index)=>guards[index];

#if UNITY_EDITOR
    public void Author(GameObject chamber,CryoAirlock entry,CryoAirlock exit,CryoRegulator a,
        CryoRegulator b,CryoRegulator sync,Renderer[] tanks,Transform[] hooks)
    {
        hall=chamber;inlet=entry;outlet=exit;feed=a;drain=b;exchange=sync;reservoirs=tanks;sentryStations=hooks;
    }
#endif
    public void Bind(MissionDirector mission)
    {
        owner=mission;
        State=0;
        blocks=new[]{new MaterialPropertyBlock(),new MaterialPropertyBlock()};
        inlet.Open();
        outlet.Open();
        feed.Bind(this);
        drain.Bind(this);
        exchange.Bind(this);
        Commission();
    }

    private void Commission()
    {
        hall.SetActive(true);
        UpdatePressure();
        for(int i=0;i<sentryStations.Length;i++)
        {
            var mount=sentryStations[i];
            var unit=mount.GetComponent<CryoSentry>();
            if(!unit)throw new System.InvalidOperationException("Missing R-04 inspection unit");
            guards[i]=unit;
            unit.EntryReady=CanInspect;
            unit.Bind(owner,"R04_"+(i+1),mount.forward,mount.position.y+.10f);
            unit.Charging+=OnCharge;
            unit.Fired+=OnDischarge;
            unit.DestroyedByPlayer+=OnBreak;
        }
    }
    private bool CanInspect()=>inlet.Opened && !Online;
    private static void OnCharge(CryoSentry unit)
    {
        AudioFeedback.Instance?.LockOptic(unit);
        HUDController.Instance?.Caption("巡检机开始锁定",unit.Source,1.15f,3);
    }
    private static void OnDischarge(CryoSentry unit)
    {
        AudioFeedback.Instance?.FlashOptic(unit.LastShotOrigin);
        CombatEffects.Instance?.EnemyFire(unit.LastShotOrigin,unit.LastShotEnd);
    }
    private static void OnBreak(CryoSentry unit)
    {
        var origin=unit.LastImpactPoint;
        AudioFeedback.Instance?.ShatterOptic(origin);
        CombatEffects.Instance?.Rupture(origin,false);
    }

    public static void Illuminate(Renderer lamp,MaterialPropertyBlock block,Color tint,float energy)
    {
        block.SetColor(Base,tint*.76f);
        block.SetColor(Glow,tint*energy);
        lamp.SetPropertyBlock(block);
    }

    public void Operate(CryoRegulator cabinet)
    {
        if(!owner || !cabinet || (cabinet!=feed && cabinet!=drain) || (State&cabinet.Branch)!=0)return;
        State|=cabinet.Branch;
        AudioFeedback.Instance?.ValveStop(cabinet.transform.TransformPoint(0,.92f,.56f),cabinet==feed);
        var player=PlayerController.Instance;
        if(player)player.Recover(18);
        HUDController.Instance?.ShowMessage(Ready ? "双阀已开  ·  中央断路器可关闭巡检机" : "冷却恢复  ·  已补充生命值",2.4f);
    }
    public void TripBreaker()
    {
        if(!Ready || !Inside || Online || !owner)return;
        owner.IsolateTurrets();
        foreach(var unit in guards)if(unit)unit.Advance(0);
        AudioFeedback.Instance?.BreakerClasp(exchange.transform.TransformPoint(0,.92f,.56f));
        var actor=PlayerController.Instance;
        if(actor && actor.Kit)actor.Kit.Refill();
        HUDController.Instance?.ShowMessage("巡检机断电  ·  已补充战术装置",2.5f);
    }

    public bool Divert(Vector3 origin,Vector3 decoy)
    {
        if(!Inside || Online)return false;
        bool disrupted=false;
        foreach(var unit in guards)if(unit && unit.Pulse(origin,decoy))disrupted=true;
        return disrupted;
    }

    private void UpdatePressure()
    {
        for(int i=0;i<reservoirs.Length;i++)
        {
            bool flowing=(State&(i==0?FeedBranch:DrainBranch))!=0;
            var hue=flowing?new Color(.109f,.95f,.716f):new Color(.253f,.616f,.918f);
            float strength=GameSettings.Current.reducedMotion?1f:1f+.165f*Mathf.Sin(Time.time*2.89f+i*1.49f);
            Illuminate(reservoirs[i],blocks[i],hue,(flowing?1.83f:.62f)*strength);
        }
    }
    private void Update()
    {
        if(!owner || Time.deltaTime<=0 || !hall.activeSelf || MissionDirector.IsGameOver)return;
        AudioFeedback.Instance?.CoolantBed(this);
        if(Inside && !visited)
        {
            visited=true;
            if(!Online)
                HUDController.Instance?.ShowMessage("巡检机  ·  瞄准两侧光学镜头，战术脉冲可打断锁定",4.4f);
        }
        if(Time.time>=nextColour)
        {
            nextColour=Time.time+.05f;
            UpdatePressure();
        }
    }
}
