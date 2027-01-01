using UnityEngine;
using UnityEngine.AI;
using static SentinelTactics;

// A low swimmer shares movement and hearing with the other inhabitants, but
// never acquires a weapon, publishes a sighting or receives machine repairs.
public sealed partial class EnemyAI
{
    internal const float MantleLift=.18f, MantleExposure=2.6f;
    private const float SettleAfterWave=.52f;
    private MantleRig mantle;
    private CapsuleCollider mantleHull;
    private SphereCollider mantleOrb;
    private BoxCollider mantleFan,mantleLeft,mantleRight;
    private float mantleOpenUntil, mantleRestUntil, mantleStruckAt=-1f;
    private bool buildingWave;
    public bool IsMantle=>Type==EnemyType.Mantle;
    public bool IsWildlife=>IsCinder || IsMantle;
    public bool MantleOpen=>IsMantle && Time.time<mantleOpenUntil;
    public bool MantleWeakHit { get; private set; }
    public float MantleWingRoom {get;private set;}=1f;
    public float MantleTailLimit {get;private set;}=.73f;
    public float MantleTailRoom=>Mathf.InverseLerp(.41f,.73f,MantleTailLimit);
    public bool MantleThreat=>buildingWave && isActiveAndEnabled && State!=EnemyState.Dead &&
        !ArcSuppressed && !MissionDirector.IsGameOver;
    public float MantleStart {get;private set;}=-1f;
    public float MantleDuration=>Mathf.Max(.95f,tuning.WindupSeconds);
    public float MantleProgress=>MantleThreat ? Mathf.Clamp01((Time.time-MantleStart)/MantleDuration):0f;
    public float MantleStrikeAge=>mantleStruckAt<0f?-1f:Mathf.Max(0f,Time.time-mantleStruckAt);
    public int MantleSequence {get;private set;}
    public Vector3 MantleOrigin {get;private set;}
    public Vector3 MantleDirection {get;private set;}

    internal void AttachMantle(MantleRig rig)
    {
        if(!IsMantle || !initialized || mantle || !rig || !rig.transform.IsChildOf(transform) ||
            !rig.Center || !rig.Orb || !rig.Fan || !rig.Left || !rig.Right)
            throw new System.InvalidOperationException("Unbound Mantle");
        mantle=rig;
        rig.transform.localPosition=Vector3.up*MantleLift;
        mantleHull=rig.Center.gameObject.AddComponent<CapsuleCollider>();
        mantleHull.direction=2;
        mantleHull.center=new Vector3(0,.03f,-.0675f);
        mantleHull.radius=.195f;
        mantleHull.height=.845f;
        mantleOrb=rig.Orb.gameObject.AddComponent<SphereCollider>();
        mantleOrb.radius=.058f;
        mantleFan=rig.Fan.gameObject.AddComponent<BoxCollider>();
        mantleFan.size=new Vector3(.31f,.19f,.14f);
        mantleLeft=rig.Left.gameObject.AddComponent<BoxCollider>();
        mantleRight=rig.Right.gameObject.AddComponent<BoxCollider>();
        mantleLeft.size=mantleRight.size=new Vector3(.61f,.26f,.42f);
        navigator=GetComponent<NavMeshAgent>();
        // The sight query ignores this animal's own moving hit volumes.
        bitePath=new RaycastHit[16];
        mantleTerrain=new MantlePressure();
        readyAt=Time.time+1.05f;
        UpdateMantleRoom();
        rig.Bind(this);
        MantleWarning.Attach(this,rig.Orb);
    }

    // The authored skin bends inwards with its collision mounts. Leave room
    // for the moving tips and fold immediately, but spread gradually.
    internal static float WingClearance(Vector3 pivot,Quaternion facing)
    {
        var centre=pivot+Vector3.up*(MantleLift+.03f);
        var half=new Vector3(.02f,.23f,.26f);
        const int mask=RuntimeNavMeshBuilder.GeometryMask;
        const QueryTriggerInteraction solid=QueryTriggerInteraction.Ignore;
        if(Physics.CheckBox(centre,half,facing,mask,solid))return 0f;
        float width=.77f;
        for(int side=-1;side<=1;side+=2)
            if(Physics.BoxCast(centre,half,facing*Vector3.right*side,out var hit,facing,.82f,mask,solid))
                width=Mathf.Min(width,hit.distance+half.x-.035f);
        return Mathf.InverseLerp(.41f,.77f,width);
    }

    // Check the full fan envelope. A narrow post near just one trailing
    // corner must still curl the tail before the next joint update.
    internal static float TailClearance(Vector3 pivot,Quaternion facing)
    {
        var centre=pivot+Vector3.up*(MantleLift-.096f);
        var half=new Vector3(.178f,.245f,.02f);
        const int mask=RuntimeNavMeshBuilder.GeometryMask;
        const QueryTriggerInteraction solid=QueryTriggerInteraction.Ignore;
        if(Physics.CheckBox(centre,half,facing,mask,solid))return .41f;
        return Physics.BoxCast(centre,half,facing*Vector3.back,out var hit,facing,.79f,mask,solid)
            ?Mathf.Clamp(hit.distance+half.z-.035f,.41f,.73f):.73f;
    }

    private void UpdateMantleRoom()
    {
        var pivot=transform.position;
        var facing=transform.rotation;
        float spread=Time.deltaTime*2.6f;
        MantleWingRoom=Mathf.Min(WingClearance(pivot,facing),MantleWingRoom+spread);
        MantleTailLimit=Mathf.Min(TailClearance(pivot,facing),MantleTailLimit+spread*.32f);
    }

    // The physical contact can precede a joint's next LateUpdate. A fan
    // protruding through a closing door must not expose the hidden animal.
    // Test the segment inside the animal, not the line back to the operator:
    // the latter would invalidate legitimate hits from a returning ring.
    private bool AcceptMantleContact(DamageInfo hit)
    {
        if(hit.Source && hit.Source.GetComponentInParent<EnemyAI>())return false;
        if(!mantle || !hit.Volume)return true;
        return float.IsFinite(hit.Point.sqrMagnitude) && TacticalImpact.Clear(hit.Point,BodyPoint);
    }

    private void ExposeMantle()
    {
        // The normal pulse projects an acoustic clue ahead of the operator.
        // Opening the plates requires the operator's actual line of effect.
        if(!mantle || !player)return;
        var source=player.PlayerCamera?player.PlayerCamera.transform.position:
            player.transform.position+Vector3.up*1.28f;
        if(!TacticalImpact.Embedded(source) && TacticalImpact.Clear(source,BodyPoint))
            mantleOpenUntil=Time.time+MantleExposure;
    }

    private float MantleDamage(DamageInfo hit)
    {
        var part=hit.Volume;
        MantleWeakHit=part && (part==mantleOrb || part==mantleFan);
        if(MantleWeakHit)return hit.Amount*1.8f;
        // Splash and chain discharges have no direct surface receipt.
        if(!part || MantleOpen || (part!=mantleHull && part!=mantleLeft && part!=mantleRight))
            return hit.Amount;
        // Use incoming travel, never the owner position. A returning R8 can
        // strike an unprotected back even with its operator directly ahead.
        return Vector3.Dot(transform.forward,hit.Direction)<0f ? hit.Amount*.55f : hit.Amount;
    }

    private void RetireMantle()
    {
        CancelMantle(false);
        mantleOpenUntil=0f;
        if(!mantle)return;
        mantleHull.enabled=mantleOrb.enabled=mantleFan.enabled=mantleLeft.enabled=mantleRight.enabled=false;
        if(Application.isPlaying)Destroy(mantle.gameObject,5.6f);
    }

    private void CancelMantle(bool interrupted)
    {
#if TIDE_QA || UNITY_EDITOR
        if(interrupted && buildingWave)++SkillInterrupts;
#endif
        buildingWave=false;
        mantleStruckAt=-1f;
        if(interrupted)readyAt=Mathf.Max(readyAt,Time.time+.78f);
    }

    private void HoldMantle()
    {
        movement.Stop();
        if(navigator && navigator.isActiveAndEnabled && navigator.isOnNavMesh)
            navigator.velocity=Vector3.zero;
    }

    private void HuntMantle(float now)
    {
        if(!mantle || !player.PlayerCamera || player.CurrentHealth<=0f)
        {
            CancelMantle(false);
            movement.Stop();
            return;
        }
        if(buildingWave)ReleaseWave(now);
        else if(now<mantleRestUntil)HoldMantle();
        else SeekWave(now);
        UpdateMantleRoom();
    }

    private void SeekWave(float now)
    {
        var feet=player.transform.position;
        var chest=feet+Vector3.up*.81f;
        if(now>=scanAt)
        {
            scanAt=now+.09f;
            if(CanSense(chest))Observe(chest,now);
            else contact.LoseSight();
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
        if(contact.Recognition(now,confirmationSeconds)<1f){movement.Stop();return;}
        if(State!=EnemyState.Combat)ChangeState(EnemyState.Combat);
        var deck=transform.position-Vector3.up*NavMeshMovementAgent.PivotHeight;
        if(offset.sqrMagnitude<=MantleRange*MantleRange && MantleFloor(deck,out var floor) &&
            Mathf.Abs(contact.Position.y-.81f-floor.y)<.52f)
        {
            if(Vector3.Dot(transform.forward,offset.normalized)<.996f || now<readyAt)
            {
                movement.Stop();
                return;
            }
            // Re-observe before committing. An old sighting, a clear view
            // across an open shaft, or an audible lure cannot start a wave.
            if(CanSense(chest) && mantleTerrain.Contains(floor,transform.forward,feet))
            {
                HoldMantle();
                MantleOrigin=floor;
                MantleDirection=transform.forward;
                MantleStart=now;
                mantleStruckAt=-1f;
                buildingWave=true;
                ++MantleSequence;
#if TIDE_QA || UNITY_EDITOR
                ++SkillWarnings;
#endif
                return;
            }
        }
        FollowContact(now,1f);
    }

    // Commit exactly one pressure event to the published sector. Neither
    // damage nor noises during the tell can aim it at the operator again.
    private void ReleaseWave(float now)
    {
        HoldMantle();
        var basePoint=transform.position-Vector3.up*NavMeshMovementAgent.PivotHeight;
        if(Flat(basePoint-MantleOrigin).sqrMagnitude>.16f*.16f ||
           !MantleFloor(basePoint,out var floor) || Mathf.Abs(floor.y-MantleOrigin.y)>.10f)
        {
            CancelMantle(true);
            contact.LoseSight();
            return;
        }
        if(now-MantleStart<MantleDuration)return;
        bool inside=MantleDanger;
        buildingWave=false;
        mantleStruckAt=now;
        mantleRestUntil=now+SettleAfterWave;
        readyAt=now+tuning.ShotInterval;
        contact.LoseSight();
        scanAt=mantleRestUntil;
        var point=player.transform.position+Vector3.up*.3f;
        if(inside && player.ApplyDamage(new DamageInfo(tuning.Damage,point,MantleDirection,gameObject)))
        {
#if TIDE_QA || UNITY_EDITOR
            ++SkillImpacts;
#endif
        }
    }
}
