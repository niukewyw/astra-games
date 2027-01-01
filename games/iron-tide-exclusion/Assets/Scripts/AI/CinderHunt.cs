using UnityEngine;
using UnityEngine.AI;
using static SentinelTactics;

/// <summary>Ground hunter. Shares the sentry's sight memory, navigation, noise,
/// damage and encounter identity, without acquiring a gun or a radio.</summary>
public sealed partial class EnemyAI
{
    private enum CinderAction:byte { Prowl, Lift, Bite, Recover }
    private const float LungeSeconds=.09f, LungeDistance=.76f;
    private CinderAction cinderAction;
    private CinderRig cinder;
    private CapsuleCollider shell;
    private BoxCollider eyes;
    private RaycastHit[] bitePath;
    private float actionTime,stepTime,recoveryEnds,clawTravel;
    private Vector3 strikeDirection;
    private int stepIndex;
    private bool alternate;
    public bool IsCinder=>Type==EnemyType.Cinder;
    public bool CinderThreat=>IsCinder && (cinderAction==CinderAction.Lift || cinderAction==CinderAction.Bite);
    public CapsuleCollider MainHitVolume=>IsCinder?shell:IsMantle?mantleHull:
        Bracer!=null?Bracer.Hull:GetComponent<CapsuleCollider>();
    public Vector3 BodyPoint=>IsCinder && cinder && cinder.Bound?cinder.Thorax.position:
        IsMantle && mantle && mantle.Bound?mantle.Center.position:Bracer!=null?Bracer.Center:transform.position;
    public Vector3 EyeCluster=>IsCinder && eyes?eyes.bounds.center:Eye;
    internal float CinderProgress=>cinderAction==CinderAction.Bite?1f:cinderAction==CinderAction.Lift?
        Mathf.Clamp01((Time.time-actionTime)/Mathf.Max(.01f,tuning.WindupSeconds)):0f;
    internal static Vector3 CinderFloor(Vector3 pivot)=>pivot-Vector3.up*NavMeshMovementAgent.PivotHeight;
    internal static bool WithinJaws(Vector3 origin,Vector3 heading,Vector3 feet,float reach)
    {
        var difference=feet-origin;
        if(Mathf.Abs(difference.y)>.69f)return false;
        var flat=Flat(difference);
        return flat.sqrMagnitude<=reach*reach && Vector3.Dot(heading,flat.normalized)>=.789f;
    }

    // World colliders move with the joints. The mouth never projects damage
    // through a bulkhead, regardless of how far its animated tip extends.
    internal void AttachCinder(CinderRig rig)
    {
        if(!IsCinder || !initialized || cinder || !rig || !rig.Bound || !rig.transform.IsChildOf(transform))
            throw new System.InvalidOperationException("Unbound Cinder");
        cinder=rig;
        rig.transform.localPosition=-Vector3.up*NavMeshMovementAgent.PivotHeight;
        shell=rig.Thorax.gameObject.AddComponent<CapsuleCollider>();
        shell.direction=2;
        shell.radius=.266f;
        shell.height=1.116f;
        shell.center=new Vector3(0,.043f,-.073f);
        eyes=rig.Head.gameObject.AddComponent<BoxCollider>();
        eyes.center=new Vector3(0,-.007f,.047f);
        eyes.size=new Vector3(.39f,.22f,.219f);
        navigator=GetComponent<NavMeshAgent>();
        bitePath=new RaycastHit[16];
        readyAt=Time.time+.89f;
        stepTime=Time.time+.17f;
    }
    internal float CarapaceDamage(float damage,Collider volume)
    {
        if(!IsCinder)return damage;
        if(volume && volume==eyes)return damage*2f;
        // Only direct hits exploit the raised shell. A stationary arc still
        // inflicts the same damage per jump before and during a tell.
        return volume && volume==shell && CinderThreat ? damage*1.35f:damage;
    }
    private bool BeetleHurt()
    {
        if(!cinder)return false;
        if(CurrentHealth<=0)
        {
            cinderAction=CinderAction.Prowl;
            shell.enabled=eyes.enabled=false;
            cinder.Die();
            AudioFeedback.Instance?.CinderBreak(BodyPoint);
            if(Application.isPlaying)Destroy(cinder.gameObject,5.6f);
        }
        else
        {
            cinder.Flinch();
            // ApplyDamage owns the bearing clue for all actor types.
        }
        return true;
    }
    private void CancelBite()
    {
        cinderAction=CinderAction.Prowl;
        if(!cinder || cinder.IsDead)return;
        cinder.Relax();
        readyAt=Mathf.Max(Time.time+.67f,readyAt);
    }

    private bool ClearToOperator(Vector3 origin,Vector3 goal,float radius)
    {
        var delta=goal-origin;
        float limit=delta.magnitude;
        if(limit<.005f)return false;
        int count=radius>0f?
            Physics.SphereCastNonAlloc(origin,radius,delta/limit,bitePath,limit+.08f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore):
            Physics.RaycastNonAlloc(origin,delta/limit,bitePath,limit+.08f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==bitePath.Length)return false;
        float nearestPlayer=float.MaxValue, nearestSolid=float.MaxValue;
        for(int i=0;i<count;i++)
        {
            var sample=bitePath[i];
            if(!sample.collider || sample.transform.IsChildOf(transform))continue;
            if(sample.collider.GetComponentInParent<PlayerController>()==player)nearestPlayer=Mathf.Min(nearestPlayer,sample.distance);
            else nearestSolid=Mathf.Min(nearestSolid,sample.distance);
        }
        return nearestPlayer<nearestSolid;
    }
    private bool CanSense(Vector3 aim)
    {
        var delta=aim-Eye;
        if(delta.sqrMagnitude>tuning.SightRange*tuning.SightRange)return false;
        if(delta.sqrMagnitude>3f*3f && Vector3.Dot(transform.forward,Flat(delta).normalized)<.17f)return false;
        return ClearToOperator(Eye,aim,0f);
    }

    private void Hunt(float now)
    {
        if(!cinder || !player.PlayerCamera || player.CurrentHealth<=0){movement.Stop();return;}
        // A committed lunge uses a frozen direction. Neither tracking nor a
        // new noise can steer the animal after the amber plates open.
        if(cinderAction!=CinderAction.Prowl)
        {
            CommitBite(now);
            return;
        }
        Vector3 feet=player.transform.position;
        if(now>=scanAt)
        {
            scanAt=now+.086f;
            Vector3 mark=feet+Vector3.up*.71f;
            if(CanSense(mark)) Observe(mark,now);
            else contact.LoseSight();
        }
        if(now>=stepTime && movement.TravelDirection.sqrMagnitude>.3f &&
           (transform.position-feet).sqrMagnitude<13f*13f)
        {
            alternate=!alternate;
            AudioFeedback.Instance?.CinderStep(BodyPoint,stepIndex++%4,alternate);
            stepTime=now+Mathf.Clamp(.624f/Mathf.Max(1f,movement.TravelDirection.magnitude),.147f,.38f);
        }
        if(!contact.Visible)
        {
            if(State==EnemyState.Combat)ChangeState(EnemyState.Investigate);
            if(attention.Active(now))Face(attention.Direction);
            switch(State)
            {
                case EnemyState.Patrol:Patrol(now);break;
                case EnemyState.Investigate:Investigate(now);break;
                case EnemyState.Search:Search(now);break;
            }
            return;
        }
        var offset=Flat(contact.Position-transform.position);
        Face(offset);
        if(contact.Recognition(now,confirmationSeconds)<1)
        {
            movement.Stop();return;
        }
        if(State!=EnemyState.Combat)ChangeState(EnemyState.Combat);
        if(now>=readyAt && WithinJaws(CinderFloor(transform.position),transform.forward,contact.Position-Vector3.up*.71f,tuning.WeaponRange)
            && ClearToOperator(BodyPoint,feet+Vector3.up*.49f,.058f))
        {
            movement.Stop();
            // A path reset still permits over half a metre of braking at a
            // sprint. Plant the claws before the tell and keep the eye line.
            if(navigator && navigator.isActiveAndEnabled && navigator.isOnNavMesh)
                navigator.velocity=Vector3.zero;
            cinderAction=CinderAction.Lift;
            actionTime=now;
            strikeDirection=transform.forward;
            cinder.Windup(.01f);
            AudioFeedback.Instance?.CinderRise(BodyPoint);
#if UNITY_EDITOR || TIDE_QA
            ++CinderTells;
#endif
            return;
        }
        if(offset.sqrMagnitude<1.12f*1.12f && Mathf.Abs(contact.Position.y-transform.position.y)<1.04f)movement.Stop();
        else FollowContact(now,1f);
    }

    private void CommitBite(float now)
    {
        float age=now-actionTime;
        if(cinderAction==CinderAction.Recover)
        {
            if(now>=recoveryEnds)
            {
                cinderAction=CinderAction.Prowl;
                scanAt=now;
            }
            return;
        }
        if(cinderAction==CinderAction.Lift)
        {
            cinder.Windup(CinderProgress);
            if(age<tuning.WindupSeconds)return;
            actionTime=now;
            cinderAction=CinderAction.Bite;
            clawTravel=0;
            cinder.Bite();
            AudioFeedback.Instance?.CinderSnap(BodyPoint);
            return;
        }
        if(navigator && navigator.isActiveAndEnabled && navigator.isOnNavMesh)
        {
            // Cap by BOTH the walked distance and the first blocking volume.
            // The actor's nav cylinder stays on the same side of a ledge.
            float delta=LungeDistance*Mathf.Clamp01(age/LungeSeconds)-clawTravel;
            if(delta>.0001f)
            {
                float permitted=SafeStep(delta);
                if(permitted>0)navigator.Move(strikeDirection*permitted);
                clawTravel+=delta;
            }
        }
        if(age<LungeSeconds)return;
        var point=player.transform.position+Vector3.up*.5f;
        bool nearest=WithinJaws(CinderFloor(transform.position),strikeDirection,player.transform.position,1.49f)
                  && ClearToOperator(BodyPoint,point,.053f);
        cinderAction=CinderAction.Recover;
        recoveryEnds=now+.53f;
        readyAt=now+tuning.ShotInterval;
        contact.LoseSight();
        movement.Stop();
        bool paid=nearest && player.ApplyDamage(new DamageInfo(tuning.Damage,point,strikeDirection,gameObject));
#if UNITY_EDITOR || TIDE_QA
        CinderLastLand=Time.time;
        ++CinderSwings;
        if(paid)++CinderHits;
#endif
    }
    private float SafeStep(float requested)
    {
        var pos=BodyPoint;
        float distance=requested;
        var goal=transform.position+strikeDirection*requested;
        if(navigator.Raycast(goal,out var edge))
            distance=Mathf.Min(distance,Mathf.Max(0,Flat(edge.position-transform.position).magnitude-.06f));
        int count=Physics.SphereCastNonAlloc(pos,.257f,strikeDirection,bitePath,.536f+requested,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==bitePath.Length)return 0;
        for(int i=0;i<count;i++)
        {
            var hit=bitePath[i];
            if(!hit.collider || hit.transform.IsChildOf(transform))continue;
            distance=Mathf.Min(distance,hit.distance-.531f);
        }
        return Mathf.Max(0,distance);
    }
#if UNITY_EDITOR || TIDE_QA
    internal int CinderTells {get;private set;}
    internal int CinderSwings {get;private set;}
    internal int CinderHits {get;private set;}
    internal float CinderLastLand {get;private set;}
    internal CinderRig CarapaceForProbe=>cinder;
    internal BoxCollider WeakPointForProbe=>eyes;
#endif
}
