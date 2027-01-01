using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shots store charge in the floating collector. A pulse is only spent
/// once at least one visible hostile accepts it, irrespective of the weapon.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(SphereCollider))]
public sealed class StratusCatalyst : MonoBehaviour, IDamageable
{
    public const float Capacity=100f, Cooldown=10f, Reach=18f, Damage=74f;
    public const int Links=3;
    private const float Poll=.174f;
    private const int Mask=PlayerController.QueryMask;
    private const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;
    private readonly Collider[] contacts=new Collider[128];
    private readonly RaycastHit[] sight=new RaycastHit[48];
    private readonly EnemyAI[] targets=new EnemyAI[Links];
    private readonly float[] lengths=new float[Links];
    private readonly Vector3[] impacts=new Vector3[Links];
    private float charge, readyAt, nextScan, lastShot=-10, lastFired=-10;
    private bool cycling;
    private StratusDeck deck;
    public static StratusCatalyst Instance {get;private set;}
    public float Fraction => charge/Capacity;
    public bool Armed => charge>=Capacity;
    public float ReadyIn => Mathf.Max(0,readyAt-Time.time);
    public int Pulses {get;private set;}
    public int LastLinks {get;private set;}
    public int Kills {get;private set;}
    public float LastShotAge => Time.time-lastShot;
    public float LastPulseAge => Time.time-lastFired;
    private Vector3 Centre => transform.position;
    // A mixer ray to the centre would muffle the collector with its own field.
    private Vector3 Outlet => Centre+(PlayerController.Instance.PlayerCamera.transform.position-Centre).normalized*
        (deck.Field.radius+.035f);
    private static bool Live => MissionSession.Playing && !ProductMenuController.IsPaused &&
        !MissionDirector.IsGameOver && PlayerController.Instance && PlayerController.Instance.CurrentHealth>0f;

    public void Bind(StratusDeck arena)
    {
        if(!arena || arena.Field.gameObject!=gameObject || deck)
            throw new InvalidOperationException("Collector field and model must share a deck");
        deck=arena;
        gimbalRest=deck.Gimbal.rotation;
        rotorRest=deck.Rotor.rotation;
        if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)lightData=new MaterialPropertyBlock();
        Instance=this;
    }
    private void OnDestroy() { if(Instance==this)Instance=null; }

    public bool ApplyDamage(DamageInfo hit)
    {
        if(!deck || !isActiveAndEnabled || !Live || ReadyIn>0 || Armed || !deck.Field.enabled ||
           hit.Volume!=deck.Field || hit.Source!=PlayerController.Instance.gameObject ||
           !(hit.Amount>0f) || !float.IsFinite(hit.Amount))return false;
        // Require an inwards hit on this exact shell. Area damage from an
        // adjacent detonation cannot inject energy into the collector.
        var radial=hit.Point-Centre;
        if(!float.IsFinite(radial.sqrMagnitude) || Mathf.Abs(radial.magnitude-deck.Field.radius)>.018f ||
           !float.IsFinite(hit.Direction.sqrMagnitude) || !(Vector3.Dot(radial,hit.Direction)<0))return false;
        bool firstPellet=Time.time-lastShot>.038f;
        lastShot=Time.time;
        charge=Mathf.Min(Capacity,charge+hit.Amount);
        if(Armed)
        {
            nextScan=Time.time;
            AudioFeedback.Instance?.PlayRelayAt(Outlet);
            HUDController.Instance?.Caption("球芯已充满",Centre,1.1f,1);
        }
        else if(firstPellet)AudioFeedback.Instance?.KitSwitch(Outlet);
        return true;
    }

    // Line of sight originates at the collector, never at the firing camera.
    // Ignore the field itself and other victims. The ring, walls, railings,
    // supplies and all other physical cover stop a discharge.
    internal bool Clear(Vector3 target)
    {
        Vector3 delta=target-Centre;
        float d=delta.magnitude;
        if(!float.IsFinite(d) || d<=deck.Field.radius || d>Reach)return false;
        int hits=Physics.RaycastNonAlloc(Centre,delta/d,sight,d,Mask,Solid);
        if(hits==sight.Length)return false;
        for(int i=0;i<hits;i++)
        {
            var part=sight[i].collider;
            if(part!=deck.Field && !part.GetComponentInParent<EnemyAI>())return false;
        }
        return true;
    }

    private int Gather()
    {
        int found=0;
        // Narrow by the exact primary body, ignoring appendage overlaps.
        const int actors=Mask & ~RuntimeNavMeshBuilder.GeometryMask;
        int count=Physics.OverlapSphereNonAlloc(Centre,Reach,contacts,actors,Solid);
        var overlaps=count==contacts.Length?Physics.OverlapSphere(Centre,Reach,actors,Solid):contacts;
        if(overlaps!=contacts)count=overlaps.Length;
        for(int i=0;i<count;i++)
        {
            var ai=overlaps[i].GetComponentInParent<EnemyAI>();
            if(!ai || !ai.isActiveAndEnabled || ai.State==EnemyState.Dead ||
               ai.MainHitVolume!=overlaps[i])continue;
            Vector3 to=overlaps[i].bounds.center;
            float dist=(to-Centre).sqrMagnitude;
            int slot=found;
            while(slot>0 && (lengths[slot-1]>dist || (lengths[slot-1]==dist &&
                string.CompareOrdinal(ai.name,targets[slot-1].name)<0)))slot--;
            if(slot>=Links || !Clear(to))continue;
            for(int j=Mathf.Min(found,Links-1);j>slot;j--)
            {
                lengths[j]=lengths[j-1];
                targets[j]=targets[j-1];
                impacts[j]=impacts[j-1];
            }
            targets[slot]=ai;
            impacts[slot]=to;
            lengths[slot]=dist;
            if(found<Links)++found;
        }
        return found;
    }

    private void TryPulse()
    {
        nextScan=Time.time+Poll;
        int count=Gather(),hits=0;
        for(int i=0;i<count;i++)
        {
            var unit=targets[i];
            targets[i]=null;
            if(!unit || unit.State==EnemyState.Dead || !Live)continue;
            var axis=(impacts[i]-Centre).normalized;
            var impact=unit.MainHitVolume.ClosestPoint(Centre);
            if(!unit.ApplyDamage(new DamageInfo(Damage,impact,axis,PlayerController.Instance.gameObject)))continue;
            if(unit.State==EnemyState.Dead)++Kills;
            else unit.SuppressByArc();
            ++hits;
            StratusArc.Strike(deck,Centre+axis*deck.Field.radius,impact,Pulses*Links+hits);
            CombatEffects.Instance?.Impact(impact,-axis,true,4);
        }
        if(hits==0)return;
        LastLinks=hits;
        ++Pulses;
        lastFired=Time.time;
        charge=0;
        readyAt=Time.time+Cooldown;
        cycling=true;
        AudioFeedback.Instance?.ArrayDischarge(Outlet);
        HUDController.Instance?.Caption($"阵列放电  ·  命中 {hits} 个目标",Centre,1.3f,2);
        NoiseSystem.Emit(Centre,24f,1f,gameObject);
    }

    private static readonly int Flux=Shader.PropertyToID("_Flux");
    private static readonly int Sink=Shader.PropertyToID("_Sink");
    private static readonly int Surge=Shader.PropertyToID("_Surge");
    private static readonly int Phase=Shader.PropertyToID("_Phase");
    private Quaternion gimbalRest,rotorRest;
    private float phase;
    private MaterialPropertyBlock lightData;
#if UNITY_EDITOR || TIDE_QA
    internal bool HoldPose {get;set;}
#endif
    private void LateUpdate()
    {
        if(!deck || !Live || Time.deltaTime<=0f || !deck.Field.enabled)return;
        if(Armed && Time.time>=nextScan)TryPulse();
        if(cycling && ReadyIn<=0)
        {
            cycling=false;
            AudioFeedback.Instance?.KitSwitch(Outlet);
        }
#if UNITY_EDITOR || TIDE_QA
        if(HoldPose)phase=0f;
        else
#endif
        if(!GameSettings.Current.reducedMotion)phase+=Time.deltaTime*(1f+Fraction*.86f);
        deck.Gimbal.rotation=Quaternion.AngleAxis(11.25f*phase,deck.Axis)*gimbalRest;
        deck.Rotor.rotation=Quaternion.AngleAxis(135f*phase,Vector3.forward)*rotorRest;
        if(lightData==null)return;
        float flash=GameSettings.Current.reducedMotion?0:Mathf.Clamp01(1f-LastPulseAge*3.8f);
        lightData.SetFloat(Flux,Fraction);
        lightData.SetFloat(Sink,Mathf.SmoothStep(0,1,Mathf.Clamp01(ReadyIn/2f))*(1f-flash));
        lightData.SetFloat(Surge,flash);
        lightData.SetFloat(Phase,phase);
        deck.Heart.SetPropertyBlock(lightData);
        deck.Register.SetPropertyBlock(lightData);
    }
}
