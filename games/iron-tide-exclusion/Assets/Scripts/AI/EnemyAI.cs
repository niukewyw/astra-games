using UnityEngine;
using static SentinelTactics;

[DisallowMultipleComponent]
public sealed partial class EnemyAI : MonoBehaviour, IDamageable
{
    internal const float EyeOffset = 0.46f;
    private const float PerceptionInterval = 0.12f;
    private const float AimLockSeconds = 0.20f;
    private enum Maneuver { None, Flank, TakeCover, HoldCover, Peek, ClearMuzzle, Deploy, GiveGround }

    public EnemyState State { get; private set; } = EnemyState.Patrol;
    public EnemyType Type { get; private set; }
    public float CurrentHealth { get; private set; }
    private float arcUntil;
    public float ArcRemaining => Mathf.Max(0f,arcUntil-Time.time);
    public bool ArcSuppressed => State!=EnemyState.Dead && Time.time<arcUntil;

    // A visible field pulse interrupts locomotion as well as gunfire. No
    // pause, muzzle countdown or stored sighting survives as a free shot.
    internal bool SuppressByArc()
    {
        if(!initialized || !isActiveAndEnabled || State==EnemyState.Dead)return false;
#if TIDE_QA
        if(IsWindingUp) TraceAbort("arc");
#endif
        arcUntil=Mathf.Max(arcUntil,Time.time+.54f);
        if(IsCinder)CancelBite();
        if(IsMantle)CancelMantle(true);
        InterruptSkill(Time.time);
        windupAt=-1f;
        heldProgress=0f;
        readyAt=Mathf.Max(readyAt,arcUntil);
        scanAt=arcUntil;
        contact.LoseSight();
        movement?.Stop();
        return true;
    }
    public float MaxHealth => tuning.Health;
    public bool IsPulseRevealed => PulseRevealRemaining > 0f;
    public float PulseRevealRemaining => Mathf.Max(0f, pulseUntil - Time.time);
    public float HitFlashRemaining => Mathf.Max(0f, hitUntil - Time.time);
    public Vector3 LastShotOrigin { get; private set; }
    public Vector3 LastShotEnd { get; private set; }
    // World-space collision point and incoming travel direction. Read on a fresh hit.
    public Vector3 LastImpactPoint { get; private set; }
    public Vector3 LastImpactDirection { get; private set; }
    public event System.Action Killed;
    public float FireFlashRemaining => Mathf.Max(0f, fireUntil - Time.time);
    public float DeathElapsed => State == EnemyState.Dead ? Time.time - enteredAt : 0f;
    public bool IsWindingUp => windupAt >= 0f;
    public float AttackWindup01 => IsWindingUp ? Mathf.Clamp01(WindupElapsed(Time.time) / tuning.WindupSeconds) : 0f;
    public bool HasLineOfSight => contact.Visible;
    public float Alert01 => State == EnemyState.Dead ? 0f : contact.Visible ? contact.Recognition(Time.time, confirmationSeconds) :
        State == EnemyState.Combat ? 0.85f : State == EnemyState.Investigate ? 0.6f : State == EnemyState.Search ? 0.35f : 0f;
    public Vector3 AimPoint => IsWindingUp ? lockedAim : contact.Remembered(Time.time) ? contact.Position : Eye + transform.forward * 4f;
    public int RecoveryCount => movement?.RecoveryCount ?? 0;
    public SentinelRole Role => squad == null ? SentinelRole.Independent : squad.Role(slot);
    public bool IsElite { get; private set; }
    public bool IsRadioing => State != EnemyState.Dead && Time.time < radioUntil;
    public bool InvestigatingReport => contact.FromRadio && contact.Remembered(Time.time);
    internal bool IsRepositioning => maneuver == Maneuver.Flank || maneuver == Maneuver.TakeCover ||
        maneuver == Maneuver.Peek || maneuver == Maneuver.ClearMuzzle || maneuver == Maneuver.GiveGround ||
        (maneuver == Maneuver.Deploy && Time.time < maneuverUntil) ||
        (State == EnemyState.Investigate && contact.FromRadio && orderedWing);

    private Vector3 Eye => IsCinder && cinder ? cinder.Head.position :
        IsMantle && mantle ? mantle.Orb.position : Bracer!=null?Bracer.Eye:transform.position + Vector3.up * EyeOffset;
    private PlayerController player;
    private Vector3[] patrol;
    private IEnemyMovementAgent movement;
    private SentinelTactics tactics;
    private ISentinelBore mount;
    private float nextGapAt, nextDeckScreen;
    private float allyScreenSince = -1f;
    private float withdrawBy, withdrawalStarted;
    private int withdrawalSide;
    private bool deferredPostShot;
    private WithdrawalRoute withdrawal;
    internal float BraceAge => withdrawal == WithdrawalRoute.None || maneuver == Maneuver.Peek ||
        IsWindingUp || State != EnemyState.Combat ? -1f : Time.time - withdrawalStarted;
    private bool behindParapet;
    private SentinelTuning tuning;
    private SentinelAwareness contact;
    private SentinelResponse response;
    private float confirmationSeconds, heldProgress;
    private Vector3 observedAim;
    private SentinelAttention attention;
    private Vector3 plannedClue, investigationGoal;
    private float nextCluePlan;
    private bool hasCluePlan;
    private float WindupElapsed(float now) => heldProgress + Mathf.Max(0f, now - windupAt);
    private Maneuver maneuver;
    private Vector3 lockedAim, goal, peek, searchForward, searchFocus;
    private float enteredAt, scanAt, pulseUntil, hitUntil, fireUntil, readyAt, staggerAt;
    private float windupAt = -1f, maneuverUntil, nextPointAt, patrolDeadline;
    private int patrolIndex, searchPhase, side;
    private int warningSequence;
    private bool initialized, subscribed;
    private SentinelSquad squad;
    private int slot;
    private float radioUntil, nextWingMove, checkLaneAt, deploymentEndsAt;
    private Vector3 progressOrigin;
    private bool orderedWing, changedLane;

    internal void JoinSquad(SentinelSquad team, int member, bool elite)
    {
        if(IsWildlife)return;
        squad = team;
        slot = member;
        IsElite = elite;
        readyAt = deploymentEndsAt = Time.time + 1.05f;
        // Avoid synchronising all newly deployed perception checks on the same frame.
        scanAt = Time.time + PerceptionInterval * (member + .5f) / CombatEncounter.SquadSize;
    }

    internal void LeaveEncounter(CombatEncounter owner)
    {
        if (squad != null && squad.Owner == owner) squad = null;
    }

    public void Initialize(EnemyType type, PlayerController target, Vector3[] points)
        => Initialize(type, target, points, SentinelTuning.For(type));

    public void Initialize(EnemyType type, PlayerController target, Vector3[] points, SentinelTuning settings)
    {
        if (initialized || !settings.IsValid || target == null)
        {
            Debug.LogError($"Invalid or repeated sentinel initialization on {name}.", this);
            return;
        }
        Type = type;
        player = target;
        patrol = points;
        tuning = settings;
        response = new SentinelResponse(MissionSession.Difficulty, !MissionSession.AtDock);
        confirmationSeconds = tuning.ReactionSeconds;
        CurrentHealth = tuning.Health;
        // Both the main adapter and its internal fallback implement the movement contract.
        movement = GetComponent<NavMeshMovementAgent>();
        movement ??= GetComponent<IEnemyMovementAgent>();
        if (movement == null)
        {
            Debug.LogError($"Missing movement adapter on {name}.", this);
            enabled = false;
            return;
        }
        tactics = new SentinelTactics();
        enteredAt = Time.time;
        patrolDeadline = enteredAt + 8f;
        side = transform.position.x < 0f ? -1 : 1;
        scanAt = enteredAt + Mathf.Repeat(transform.position.z * 0.037f, PerceptionInterval);
        initialized = true;
        Subscribe();
#if TIDE_QA
        if(!IsWildlife)boreAudit=SentinelBoreAudit.Register(this,target);
#endif
    }

    private void OnEnable() => Subscribe();
    private void Subscribe()
    {
        if (!initialized || !isActiveAndEnabled || subscribed || State == EnemyState.Dead) return;
        NoiseSystem.Emitted += OnNoise;
        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (subscribed) NoiseSystem.Emitted -= OnNoise;
        subscribed = false;
    }

    private void OnDestroy() => Unsubscribe();

    private void OnDisable()
    {
        DisarmSkill();
        if(IsCinder)CancelBite();
        if(IsMantle)CancelMantle(false);
        Unsubscribe();
        squad?.Withdraw(slot);
        radioUntil = 0f;
        attention = default;
        allyScreenSince = -1f;
        withdrawBy = 0f;
        deferredPostShot = false;
        withdrawal = WithdrawalRoute.None;
        windupAt = -1f;
        contact.LoseSight();
        movement?.Stop();
    }

    private void Update()
    {
        if (!initialized || State == EnemyState.Dead || Time.deltaTime <= 0f || MissionDirector.IsGameOver) return;
        if (player == null || ArcSuppressed)
        {
            movement.Stop();
            if(IsMantle && mantle)UpdateMantleRoom();
            return;
        }
#if UNITY_EDITOR || TIDE_QA
        squad?.ObserveAdvance(slot);
#endif
        float now = Time.time;
        if(IsCinder){Hunt(now);return;}
        if(IsMantle){HuntMantle(now);return;}
        if (Archetype!=DroneRole.Patrol && UpdateSkill(now))return;
        if (now >= scanAt)
        {
            // Spend the extra sight checks on active shooters only.
            scanAt = now + (response.Adaptive && IsWindingUp ? .055f : PerceptionInterval);
            if (CanSeePlayer(out var sight))
            {
                Observe(sight, now);
                if (squad != null && contact.Recognition(now, confirmationSeconds) >= 1f &&
                    squad.Publish(slot, sight, now)) radioUntil = now + .32f;
            }
            else
            {
#if TIDE_QA
                if (IsWindingUp) TraceAbort("scan");
#endif
                if (squad != null && IsWindingUp) squad.Owner.BlockedShots++;
                CheckAllyScreen(now);
                contact.LoseSight();
                windupAt = -1f;
                if (squad != null && squad.TryReceive(slot, ref contact, now))
                {
                    ChangeState(EnemyState.Investigate);
                    squad.JoinCover(slot, now);
                }
            }
        }
        if (contact.Visible)
        {
            bool holdBearing=IsWindingUp && tuning.WindupSeconds-WindupElapsed(now)<=AimLockSeconds;
            Face((holdBearing ? lockedAim : contact.Position) - transform.position);
            if (contact.Recognition(now, confirmationSeconds) < 1f)
            {
                // Reacquisition can happen halfway out of a teammate's shadow.
                // Complete the committed step while the sensor confirms sight.
                // Nothing below this return may charge or fire during recognition.
                if (maneuver != Maneuver.ClearMuzzle || !AdvanceManeuver(now)) movement.Stop();
                return;
            }
            if (State != EnemyState.Combat)
            {
                ChangeState(EnemyState.Combat);
                if (squad != null && !squad.JoinCover(slot, now) && now >= nextWingMove &&
                    !OpenFiringLane(now) && squad.OpensAsFlanker(slot, now))
                    MoveWing(now);
            }
        }
        else
        {
            if (State != EnemyState.Patrol && !contact.Remembered(now)) ChangeState(EnemyState.Patrol);
            if (attention.Active(now))
            {
#if UNITY_EDITOR || TIDE_QA
                var prior=transform.rotation;
#endif
                Face(attention.Direction);
#if UNITY_EDITOR || TIDE_QA
                BearingTurnForProbe+=Quaternion.Angle(prior,transform.rotation);
#endif
            }
            else if (HoldingBearing && contact.Pursuing(now)) Face(contact.Position-Eye);
        }

        switch (State)
        {
            case EnemyState.Patrol: Patrol(now); break;
            case EnemyState.Investigate: Investigate(now); break;
            case EnemyState.Search: Search(now); break;
            case EnemyState.Combat: Engage(now); break;
        }
    }

    private void Observe(Vector3 sight, float now)
    {
        allyScreenSince = -1f;
        if (!contact.Visible)
        {
            // A near, brief interruption of a confirmed visual costs less to
            // recognise. Even then, a fresh, full warning is mandatory.
            bool returning = response.Adaptive && State == EnemyState.Combat && contact.SameLane(sight, now);
            confirmationSeconds = returning ? response.Reconfirm(tuning.ReactionSeconds) : tuning.ReactionSeconds;
#if UNITY_EDITOR || TIDE_QA
            if (returning) QuickReacquisitionsForProbe++;
#endif
        }
#if UNITY_EDITOR || TIDE_QA
        if (SentinelTactics.AcrossDecks(transform.position, sight)) DeckSightSamplesForProbe++;
#endif
        attention = default;
        contact.Observe(sight, now);
        observedAim = sight + response.Lead(contact.ObservedVelocity);
    }

    private bool CanSeePlayer(out Vector3 observed)
    {
        observed = default;
        if (player == null || player.PlayerCamera == null) return false;
        Vector3 target = player.PlayerCamera.transform.position;
        if (!SentinelVision.TryObserve(Eye, transform.forward, target, tuning.SightRange, player, out observed))
            return false;
#if TIDE_QA
        if (observed.y < target.y - .2f && ++UpperBodySamplesForProbe == 1 && TraceLock)
            Debug.Log($"SENTINEL_SAMPLE actor={name} visible=upperBody camera={target:F3} observed={observed:F3} first=Player");
#endif
        return true;
    }

    // The sight cache can be several frames old. Recheck the physical first hit for
    // the HUD without teaching the AI anything or modifying its perception cadence.
    public bool TryGetFireWarning(Camera camera, out SentinelFireWarning warning)
    {
        warning = default;
        if (!initialized || !isActiveAndEnabled || State != EnemyState.Combat || !IsWindingUp ||
            !contact.Visible || !player || !camera || (camera!=player.PlayerCamera && camera!=OperatorCamera.Display(player)) ||
            player.CurrentHealth <= 0 ||
            MissionDirector.IsGameOver || ProductMenuController.IsPaused) return false;
        float now = Time.time;
        if (!CanSignal(now))return false;
        warning = new SentinelFireWarning(this, warningSequence, Type, camera, Eye, tuning.WindupSeconds,
            WindupElapsed(now), windupAt - now, AimLockSeconds);
        return true;
    }

    // End the sequence if the final mount pose cannot display a physical
    // warning. This is independent of HUD visibility and of camera framing.
    internal void ConfirmWindup(float now)
    {
        if(!IsWindingUp || !isActiveAndEnabled || !initialized || IsWildlife ||
            !player || player.CurrentHealth<=0f)return;
        if(State==EnemyState.Combat && contact.Visible && CanSignal(now))return;
#if TIDE_QA
        TraceAbort("final_lane");
#endif
        CancelShot();
    }

    private bool CanSignal(float now)
    {
        if (contact.Recognition(now, confirmationSeconds) < 1f) return false;
        Vector3 source = Eye;
        if (!HasFireSight() || !TryGetBore(out var bore) || !bore.WithinTravel(transform.forward,lockedAim) ||
            !bore.Clear(source,lockedAim,player)) return false;
        float elapsed = WindupElapsed(now);
        // A teammate can enter the fixed ray while the player sidesteps out of it.
        if (tuning.WindupSeconds - elapsed <= AimLockSeconds &&
            Physics.Raycast(bore.Origin, (lockedAim - bore.Origin).normalized, out var first, tuning.WeaponRange,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            first.collider.GetComponentInParent<EnemyAI>()) return false;
        return true;
    }

    private void OnNoise(NoiseEvent noise)
    {
        // A multicast snapshot may contain a listener removed or destroyed
        // by an earlier callback. Check the Unity object before native access.
        if (!this || !isActiveAndEnabled) { Unsubscribe(); return; }
        if (State == EnemyState.Dead || noise.Source == gameObject ||
            player == null || MissionDirector.IsGameOver || contact.Visible) return;
        if (squad != null && squad.Contains(noise.Source)) return;
        Vector3 offset = noise.Position - Eye;
        float maxRange = tuning.AudibleRange(noise.Radius, noise.Intensity, false);
        if (maxRange <= 0f || offset.sqrMagnitude > maxRange * maxRange) return;
        // Player sounds use the operator origin. Test a footfall near the
        // floor and a muzzle report near the height of the weapon.
        bool fromOperator = noise.Source == player.gameObject;
        bool rifle = fromOperator && noise.Intensity >= .99f && noise.Radius >= 16f;
        // PlayerController emits walking/low steps at .12, landings at .30
        // and sprints at .35. Mechanisms and projected pulses keep their own positions.
        bool movementSound = fromOperator && noise.Intensity <= .35f;
        bool quietStep = movementSound && noise.Intensity < .30f;
        bool muffled = Physics.Linecast(Eye, noise.Position + Vector3.up * (rifle ? 1.12f : .16f),
            out var surface, RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore);
        float range = tuning.AudibleRange(noise.Radius, noise.Intensity, muffled);
        if (offset.sqrMagnitude > range * range) return;
        // A nearby independent sentry makes noise where it fires, not where
        // the operator is. A short glance must not overwrite a genuine clue
        // or send another patrol into the friendly barrel.
        if (noise.Source && noise.Source!=player.gameObject && noise.Source.TryGetComponent<EnemyAI>(out _))
        {
            if (!muffled && !contact.Remembered(Time.time)) TurnToBearing(offset,SentinelCue.Friendly);
            return;
        }
#if UNITY_EDITOR || TIDE_QA
        int before = cluesForProbe;
        if (quietStep && contact.HoldsPulse(Time.time)) DeferredStepsForProbe++;
#endif
        bool lure=noise.Source && !fromOperator && noise.Source.TryGetComponent<TacticalPod>(out var source)
            && source.EmittingDecoy;
        TakeClue(noise.Position, muffled, lure ? SentinelSound.Pulse :
                quietStep ? SentinelSound.QuietStep : SentinelSound.Ordinary,
            muffled && (rifle || movementSound || lure) ? surface.point : null);
#if UNITY_EDITOR || TIDE_QA
        if (cluesForProbe != before)
        {
            NoiseAcceptedForProbe++;
            if (muffled) MuffledAcceptedForProbe++;
            if (rifle) RifleAcceptedForProbe++;
        }
#endif
        // A clear muzzle report can be localised even if the chosen route
        // initially takes the machine around the other side of a barrier.
        if (!muffled && rifle)
            TurnToBearing(offset,SentinelCue.Rifle);
    }

    private void TurnToBearing(Vector3 direction,SentinelCue cue)
    {
        if (contact.Visible || !attention.Listen(direction,Time.time,cue)) return;
        // Existing adaptive deployments retain their quicker look. All other
        // sentries face an audible shot at their ordinary yaw and scan rates.
        if (response.Adaptive && attention.Urgent(Time.time)) scanAt=Mathf.Min(scanAt,Time.time+.05f);
#if UNITY_EDITOR || TIDE_QA
        if(cue==SentinelCue.Rifle) RifleHeadingsForProbe++;
        else if(cue==SentinelCue.Impact) ImpactHeadingsForProbe++;
        else FriendHeadingsForProbe++;
#endif
    }

    private void TakeClue(Vector3 origin, bool muffled = false, SentinelSound sound = SentinelSound.Ordinary,
        Vector3? nearSurface = null)
    {
        var clue = nearSurface.HasValue
            ? SentinelTactics.MuffledOperatorPoint(transform.position, origin, nearSurface.Value)
            : SentinelTactics.HeardPoint(transform.position, origin, muffled);
        if (!contact.Hear(clue, Time.time, sound)) return;
#if UNITY_EDITOR || TIDE_QA
        cluesForProbe++;
        if (muffled && SentinelTactics.AcrossDecks(transform.position, origin)) DeckBearingsForProbe++;
#endif
        if (State != EnemyState.Investigate) ChangeState(EnemyState.Investigate);
        else if (sound == SentinelSound.Pulse)
        {
            // Drop the old walk order straight away, even if an earlier clue
            // was about to time out. Footsteps cannot extend this deadline.
            hasCluePlan = orderedWing = false;
            enteredAt = Time.time;
        }
    }

    public void ReceivePulse(Vector3 origin)
    {
        if (State == EnemyState.Dead) return;
        pulseUntil = Time.time + 3.2f;
        if(IsMantle)ExposeMantle();
        // Keep the reveal and alert. A pulse through a solid deck must not
        // overwrite the previous muffled bearing with the hidden endpoint.
        bool muffled = SentinelTactics.AcrossDecks(transform.position, origin) &&
            Physics.Linecast(Eye, origin + Vector3.up * .16f,
                RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore);
        TakeClue(origin, muffled, SentinelSound.Pulse);
    }

    private void Patrol(float now)
    {
        if (squad != null && squad.TryEscort(slot, now, out var station))
        {
            if (Near(station, .85f)) movement.Stop();
            else Travel(station, .8f);
            return;
        }
        if (patrol == null || patrol.Length == 0) { movement.Stop(); return; }
        if (Near(patrol[patrolIndex], 0.72f) || now >= patrolDeadline)
        {
            patrolIndex = (patrolIndex + 1) % patrol.Length;
            patrolDeadline = now + 8f;
        }
        Travel(patrol[patrolIndex], 0.55f);
    }

    private void Investigate(float now)
    {
        if (now - enteredAt >= 4.5f) { ChangeState(EnemyState.Search); return; }
        var destination = contact.Position;
        if (movement is NavMeshMovementAgent adapter && adapter.IsUsingNavMesh)
        {
            // Resume the investigation after this short bound, or immediately on a
            // different clue. The order cannot refresh or extend the radio sighting.
            if (orderedWing && (!contact.FromRadio || now >= maneuverUntil || Near(investigationGoal, .85f)))
                orderedWing = hasCluePlan = false;
            // Reuse a reachable approach for repeated footfalls. An unreachable sound
            // can trigger a search, never repeated invalid destination submissions.
            if (!hasCluePlan || (now >= nextCluePlan && (destination - plannedClue).sqrMagnitude >= .16f))
            {
                orderedWing = false;
                if (!tactics.FindInvestigationPoint(transform.position, destination, out investigationGoal))
                {
                    ChangeState(EnemyState.Search);
                    return;
                }
                plannedClue = destination;
                hasCluePlan = true;
                nextCluePlan = now + .2f;
            }
            destination = investigationGoal;
        }
        bool sameFloor = !hasCluePlan ||
            Mathf.Abs(transform.position.y - NavMeshMovementAgent.PivotHeight - destination.y) < .85f;
        if (sameFloor && Near(destination, .85f)) { ChangeState(EnemyState.Search); return; }
        Travel(destination, .9f);
    }

    private void Search(float now)
    {
        if (now - enteredAt >= 5.8f) { ChangeState(EnemyState.Patrol); return; }
        if (now >= nextPointAt)
        {
            nextPointAt = now + 1.15f;
            if (!tactics.FindSearchPoint(transform.position, searchFocus, searchForward, searchPhase++, side, out goal))
                goal = transform.position;
        }
        if (!Near(goal, 0.55f)) Travel(goal, 0.72f);
        else
        {
            movement.Stop();
            if (!attention.Active(now))
                Face(Quaternion.Euler(0f, Mathf.Sin((now - enteredAt) * 2.1f) * 64f, 0f) * searchForward);
        }
    }

    private void FollowContact(float now, float speed)
    {
        var target = contact.Position;
        if (movement is not NavMeshMovementAgent adapter || !adapter.IsUsingNavMesh)
        {
            hasCluePlan = false;
            if (!SentinelTactics.AcrossDecks(transform.position, target)) Travel(target, speed);
            else movement.Stop();
            return;
        }

        // A visible head may be over a lift, a ledge, or a jump even on this level.
        // Only execute this branch outside firing range or after losing sight.
        // The observed point remains unchanged for recognition, aiming and squad reports.
        if (!hasCluePlan || (now >= nextCluePlan &&
            ((target - plannedClue).sqrMagnitude >= .16f || Near(investigationGoal, .85f))))
        {
#if UNITY_EDITOR || TIDE_QA
            if (SentinelTactics.AcrossDecks(transform.position, target)) DeckApproachesForProbe++;
#endif
            plannedClue = target;
            hasCluePlan = true;
            nextCluePlan = now + .2f;
            if (!tactics.FindApproach(transform.position, target, contact.Visible, side, out investigationGoal))
                investigationGoal = transform.position;
        }
        if (!Near(investigationGoal,.65f) || SentinelTactics.AcrossDecks(transform.position,investigationGoal))
            Travel(investigationGoal,speed);
        else
        {
            movement.Stop();
            if (!contact.Visible) ChangeState(EnemyState.Search);
            else if (squad==null && now>=nextDeckScreen && SentinelTactics.AcrossDecks(transform.position,target))
                ScreenAtEdge(now,target);
        }
    }

    private void ScreenAtEdge(float now,Vector3 observed)
    {
        nextDeckScreen=now+.65f;
        if (!tactics.FindDeckScreen(transform.position,observed,side,out goal,out peek))return;
        nextDeckScreen=now+4.5f;
        behindParapet=true;
        side=-side;
        maneuver=Maneuver.TakeCover;
        maneuverUntil=now+1.45f;
#if TIDE_QA
        boreAudit?.Screen(goal,peek,observed);
#endif
        Travel(goal,.95f);
    }

    private void Engage(float now)
    {
        if (!contact.Visible && !contact.Pursuing(now)) { ChangeState(EnemyState.Search); return; }
        if (Archetype!=DroneRole.Patrol && BeginAttackSkill(now))return;
        if (maneuver != Maneuver.None && AdvanceManeuver(now)) return;
        if (now < withdrawBy && !IsWindingUp && contact.Visible)
        {
            TryWithdraw(now);
            if (maneuver != Maneuver.None && AdvanceManeuver(now)) return;
        }
        if (!contact.Visible)
        {
            if (allyScreenSince >= 0f)
            {
                // Let a crossing guard pass. If it stops in the lane, solve a
                // short sidestep against the old mark instead of walking into it.
                movement.Stop();
                if (now - allyScreenSince >= SentinelAwareness.ReacquisitionSeconds &&
                    now >= nextGapAt && TryGetBore(out var screenedBore))
                {
                    SeekFiringGap(now, screenedBore);
                    if (maneuver == Maneuver.ClearMuzzle) allyScreenSince = -1f;
                }
                return;
            }
            if (!Near(contact.Position, 0.72f)) FollowContact(now, 0.75f);
            else { movement.Stop(); ChangeState(EnemyState.Search); }
            return;
        }
        float rangeSq = (contact.Position - Eye).sqrMagnitude;
        if (rangeSq > tuning.WeaponRange * tuning.WeaponRange)
        {
#if TIDE_QA
            if (IsWindingUp) TraceAbort("range");
#endif
            windupAt = -1f;
            FollowContact(now, 0.8f);
            return;
        }
        movement.Stop();
        if (now < readyAt) return;
        if (!IsWindingUp && Vector3.Dot(transform.forward, Flat(contact.Position - Eye).normalized) < 0.96f)
            return;

        float remaining = IsWindingUp ? tuning.WindupSeconds - WindupElapsed(now) : tuning.WindupSeconds;
        if (!IsWindingUp || remaining > AimLockSeconds) lockedAim = observedAim;

        // An old sight sample cannot start or finish an invisible warning.
        // Losing sight cancels this sequence; recovery always warns afresh.
        if (!HasFireSight())
        {
#if TIDE_QA
            if (IsWindingUp) TraceAbort("sight");
#endif
            CancelShot();
            return;
        }
        if (!TryGetBore(out var bore))
        {
            CancelShot();
            return;
        }
        if (!bore.WithinTravel(transform.forward,lockedAim) || !bore.Clear(Eye,lockedAim,player))
        {
#if TIDE_QA
            if (IsWindingUp) TraceAbort("barrel");
#endif
            CancelShot();
            SeekFiringGap(now,bore);
            return;
        }
        if (!IsWindingUp)
        {
            if (squad != null && !squad.Owner.ReserveFire(now, tuning.WindupSeconds)) return;
            heldProgress = 0f;
            windupAt = now;
            ++warningSequence;
            // Publish the reserved firing lane before any teammate tries to cross it.
            squad?.BeginCover(slot, now);
            if (response.Adaptive) scanAt = Mathf.Min(scanAt, now + .055f);
            return;
        }
        if (remaining > 0f || now < windupAt) return;
        // Actual muzzle, fixed mark and physical firing axis are checked on
        // the same frame. A sidestep after lock can still cause a clean miss.
        if (!FireAt(bore,lockedAim))
        {
#if TIDE_QA
            TraceAbort("alignment_or_friendly");
#endif
            CancelShot();
            return;
        }
        windupAt=-1f;
        if (squad != null)
        {
            squad.Owner.ReinforcementShots++;
            if (squad.CoveredAdvance(slot)) squad.Owner.SupportShots++;
        }
        readyAt = now + tuning.ShotInterval - tuning.WindupSeconds;
        // The post-shot pose changes over to the other barrel in LateUpdate.
        // Let a pending withdrawal sample that barrel on the following frame.
        deferredPostShot = now < withdrawBy;
        if (!deferredPostShot) PlanManeuver(now);
    }

    private void TryWithdraw(float now)
    {
        // Never open a gap for the opponent by abandoning a live cover order.
        if (squad != null && squad.CoversMover(slot)) return;
        withdrawBy = 0f;
        bool postShot = deferredPostShot;
        deferredPostShot = false;
        if (movement is NavMeshMovementAgent adapter && adapter.IsUsingNavMesh && TryGetBore(out var bore))
            withdrawal = tactics.FindWithdrawal(transform, contact.Position, bore, withdrawalSide,
                squad, slot, out goal, out peek);
        if (withdrawal == WithdrawalRoute.None)
        {
            if (postShot) PlanManeuver(now);
            return;
        }
        orderedWing = hasCluePlan = false;
        maneuver = withdrawal == WithdrawalRoute.Cover ? Maneuver.TakeCover : Maneuver.GiveGround;
        maneuverUntil = now + 1.85f;
        BeginBrace(now);
    }

    private void BeginBrace(float now)
    {
        withdrawalStarted = now;
#if TIDE_QA
        boreAudit?.Withdraw(withdrawal, goal, peek, contact.Position);
#endif
    }

#if TIDE_QA
    private SentinelBoreAudit.Trace boreAudit;
    private static readonly bool TraceLock = System.Array.Exists(System.Environment.GetCommandLineArgs(),
        arg => arg == "-sentinelprobe" || arg == "-holdroute" || arg == "-evasiveroute");

    // Diagnostics run only after the decision. Capture the two independent
    // rays so a physical obstruction cannot be confused with a missed shot.
    private void TraceAbort(string phase)
    {
        if (!TraceLock || !player || !player.PlayerCamera) return;
        Vector3 current = player.PlayerCamera.transform.position;
        string First(Vector3 point, float range)
        {
            if (!Physics.Raycast(Eye, (point - Eye).normalized, out var hit, range,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return "none";
            return $"{hit.collider.name}@{hit.distance:F3}/self={hit.collider.GetComponentInParent<EnemyAI>() == this}";
        }
        Debug.Log($"SENTINEL_ABORT actor={name} phase={phase} time={Time.time:F3} eye={Eye:F3} heading={transform.forward:F3} " +
            $"current={current:F3} center={player.GetComponent<CharacterController>().bounds.center:F3} " +
            $"sight={First(current, Vector3.Distance(Eye, current) + .08f)} locked={lockedAim:F3} ray={First(lockedAim, tuning.WeaponRange)}");
    }
#endif

    private bool HasFireSight() => player && player.PlayerCamera &&
        SentinelVision.CanSee(Eye,transform.forward,player.PlayerCamera.transform.position,
            Mathf.Min(tuning.WeaponRange,tuning.SightRange),player);

    internal void BindBore(ISentinelBore source)=>mount=source;

    private bool TryGetBore(out SentinelBore bore)
    {
        bore=default;
        return mount!=null && mount.TryGetChargingBore(out bore);
    }

    private void CancelShot()
    {
        if(!IsWindingUp)return;
        windupAt=-1f;
        if(squad!=null)squad.Owner.BlockedShots++;
    }

    // Only confirmed visual contact can start a clearance. Recheck the first
    // solid along the frozen line at scan cadence and give up with pursuit.
    private void CheckAllyScreen(float now)
    {
        if (State != EnemyState.Combat || maneuver != Maneuver.None ||
            (!contact.Visible && allyScreenSince < 0f) || !contact.Pursuing(now) ||
            (contact.Position - Eye).sqrMagnitude > tuning.WeaponRange * tuning.WeaponRange ||
            !SentinelVision.FriendAtLastSight(Eye, contact.Position, this))
        {
            allyScreenSince = -1f;
            return;
        }
        if (allyScreenSince < 0f) allyScreenSince = now;
    }

    private void SeekFiringGap(float now,SentinelBore bore)
    {
        if(now<nextGapAt)return;
        nextGapAt=now+.47f;
        if(!tactics.FindFiringGap(transform,contact.Position,bore,side,squad,slot,out goal))return;
        side=-side;
        orderedWing=false;
        maneuver=Maneuver.ClearMuzzle;
        maneuverUntil=now+Mathf.Clamp((Flat(goal-transform.position).magnitude+.27f)/tuning.Speed,.52f,1.5f);
#if TIDE_QA
        boreAudit?.Step(goal);
#endif
    }

    private bool FireAt(SentinelBore bore,Vector3 aim)
    {
        if (!bore.TryRelease(aim,tuning.WeaponRange,player,out var end,out var onTarget)) return false;
        LastShotOrigin = bore.Origin;
        LastShotEnd = end;
        fireUntil = Time.time + 0.1f;
        NoiseSystem.Emit(bore.Origin, 10f, 0.4f, gameObject);
#if TIDE_QA
        boreAudit?.Fired(aim,LastShotEnd,onTarget);
#endif
#if UNITY_EDITOR || TIDE_QA
        if (onTarget) PlayerImpactsForProbe++;
        else MissedShotsForProbe++;
#endif
        if (onTarget)
        {
#if UNITY_EDITOR || TIDE_QA
            float health = player.CurrentHealth;
#endif
            bool damaged = player.ApplyDamage(new DamageInfo(tuning.Damage, end, bore.Axis, gameObject));
#if UNITY_EDITOR || TIDE_QA
            if (damaged)
            {
                DamageEventsForProbe++;
                DamageForProbe += health - player.CurrentHealth;
            }
#endif
            if (damaged && squad != null) squad.Owner.ReinforcementHits++;
        }
        return true;
    }

#if UNITY_EDITOR || TIDE_QA
    private int cluesForProbe;
    internal int WarningSequenceForProbe => warningSequence;
    internal SentinelTuning TuningForProbe => tuning;
    internal bool AdaptiveForProbe => response.Adaptive;
    internal int NoiseAcceptedForProbe { get; private set; }
    internal int MuffledAcceptedForProbe { get; private set; }
    internal int DeferredStepsForProbe { get; private set; }
    internal int RifleAcceptedForProbe { get; private set; }
    internal int RifleHeadingsForProbe { get; private set; }
    internal int ImpactHeadingsForProbe { get; private set; }
    internal int FriendHeadingsForProbe { get; private set; }
    internal float BearingTurnForProbe { get; private set; }
    internal int DamageEventsForProbe { get; private set; }
    internal float DamageForProbe { get; private set; }
    internal int DeckSightSamplesForProbe { get; private set; }
    internal int DeckBearingsForProbe { get; private set; }
    internal int DeckApproachesForProbe { get; private set; }
    internal int UpperBodySamplesForProbe { get; private set; }
    internal int RetainedWindupsForProbe { get; private set; }
    internal int QuickReacquisitionsForProbe { get; private set; }
    internal int PlayerImpactsForProbe { get; private set; }
    internal int MissedShotsForProbe { get; private set; }
    internal bool FlankingForProbe => maneuver == Maneuver.Flank;
    internal bool DeployingForProbe => maneuver == Maneuver.Deploy;
    internal bool ShelteredForProbe => maneuver == Maneuver.HoldCover;
    internal bool PeekingForProbe => maneuver == Maneuver.Peek;
    internal WithdrawalRoute WithdrawalForProbe => withdrawal;

#endif

    private void PlanManeuver(float now)
    {
        if (squad != null && CurrentHealth >= MaxHealth * .45f)
        {
            // Hold the firing lane while another member advances. Wings stay on their assigned side.
            if (Role == SentinelRole.Support || squad.CoversMover(slot)) return;
            if (Role == SentinelRole.LeftWing || Role == SentinelRole.RightWing)
            {
                if (now >= nextWingMove) MoveWing(now);
                return;
            }
        }
        side = -side;
        bool defensive = Type == EnemyType.Guardian || CurrentHealth < MaxHealth * 0.45f;
        if (defensive && tactics.FindCover(transform.position, contact.Position, side, out goal, out peek))
        {
            maneuver = Maneuver.TakeCover;
            maneuverUntil = now + 1.85f;
        }
        else if (tactics.FindFlank(transform.position, contact.Position, side, out goal))
        {
            maneuver = Maneuver.Flank;
            maneuverUntil = now + 0.95f;
            if (squad != null) squad.Owner.FlankMoves++;
        }
    }

    // Holding an open lane is the anchor's job. If another member is firing and the
    // anchor has only a radio report, it can bound to the next sheltered approach.
    internal bool CanCoverSoon(float now) =>
        Archetype!=DroneRole.Ram && !SkillActive && contact.Visible && !IsWindingUp && maneuver == Maneuver.None && readyAt <= now + .95f &&
        (contact.Position - Eye).sqrMagnitude <= tuning.WeaponRange * tuning.WeaponRange;

    internal AdvanceDecision AdvanceUnderCover(float now, out Vector3 destination)
    {
        destination = default;
        // The support actor can run before its wing on the frame this ends.
        // Judge work by the same deadline regardless of Update order.
        if (maneuver==Maneuver.Deploy && now>=maneuverUntil) FinishOpening();
        if (squad == null || IsWindingUp || maneuver != Maneuver.None || orderedWing) return AdvanceDecision.Busy;
        if (now < nextWingMove) return AdvanceDecision.Recovering;
        bool anchor = Role == SentinelRole.Support || Role == SentinelRole.Leader;
        if (contact.Visible)
        {
            if (anchor) return AdvanceDecision.HoldLane;
            if (State != EnemyState.Combat || contact.Recognition(now, confirmationSeconds) < 1f)
                return AdvanceDecision.Recognizing;
            if (!MoveWing(now)) return AdvanceDecision.NoLane;
            destination = goal;
            return AdvanceDecision.Visual;
        }
        if (State != EnemyState.Investigate || !contact.FromRadio || !contact.Remembered(now) ||
            now - enteredAt >= 3.5f) return AdvanceDecision.NoReport;
        if (movement is not NavMeshMovementAgent adapter || !adapter.IsUsingNavMesh)
            return AdvanceDecision.Unbound;

        int flank = Role == SentinelRole.LeftWing || Role == SentinelRole.LeftEscort ? -1 : 1;
        // A wing prefers a clear angle. If the report is behind a wall, a short
        // protected bound is still useful. The anchor may use either shoulder.
        bool angle = !anchor && FindWingPosition(now, false, out destination);
        if (!angle)
        {
            if (!tactics.FindCoveredApproach(transform.position, contact.Position, flank, squad, slot, out destination) &&
                !(anchor && tactics.FindCoveredApproach(transform.position, contact.Position, -flank, squad, slot, out destination)))
            {
                nextWingMove = now + .65f;
                return AdvanceDecision.NoLane;
            }
            nextWingMove = now + 2.6f;
        }
        orderedWing = true;
        maneuverUntil = now + .95f;
        investigationGoal = destination;
        plannedClue = contact.Position;
        hasCluePlan = true;
        nextCluePlan = now + .2f;
        squad.Owner.RadioFlanks++;
        squad.Owner.FlankMoves++;
        return angle ? AdvanceDecision.RadioAngle : AdvanceDecision.RadioApproach;
    }

    private bool FindWingPosition(float now, bool reselect, out Vector3 point)
    {
        int flank = Role == SentinelRole.LeftWing || Role == SentinelRole.LeftEscort ? -1 : 1;
        bool found = tactics.FindTeamFlank(transform.position, contact.Position, flank, squad, slot, reselect,
            goal, out point, out int option);
        nextWingMove = now + (found ? 2.6f : .65f);
        if (!found) squad.Owner.NoWingLane++;
        else if (option != 0) squad.Owner.AlternateLanes++;
        return found;
    }

    // Only a personally recognised contact can prompt this short step. It
    // expires with the original no-fire interval and never reserves a shot.
    private bool OpenFiringLane(float now)
    {
        float left=deploymentEndsAt-now;
        if(left<=0f || !contact.Visible || !HasFireSight() || !TryGetBore(out var bore) ||
            !tactics.FindOpening(transform,contact.Position,bore,Role,tuning.Speed,left,squad,slot,out var point))
            return false;
        maneuver=Maneuver.Deploy;
        maneuverUntil=deploymentEndsAt-SentinelTactics.EntrySettle;
#if TIDE_QA
        boreAudit?.Deployment(point,maneuverUntil,deploymentEndsAt);
#endif
        deploymentEndsAt=0f;
        goal=point;
        return true;
    }

    private void FinishOpening()
    {
        maneuver=Maneuver.None;
        movement.Stop();
    }

    private bool MoveWing(float now, bool reselect = false)
    {
        if (!FindWingPosition(now, reselect, out var target)) return false;
        goal = target;
        maneuver = Maneuver.Flank;
        maneuverUntil = now + .95f;
        checkLaneAt = now + .39f;
        progressOrigin = transform.position;
        orderedWing = true;
        changedLane = reselect;
        if (reselect) squad.Owner.WingReplans++;
        else squad.Owner.FlankMoves++;
        return true;
    }

    private bool CheckWingLane(float now)
    {
        if (!orderedWing || squad == null || now < checkLaneAt) return true;
        checkLaneAt = now + .39f;
        bool advanced = Flat(transform.position - progressOrigin).sqrMagnitude >= .21f * .21f;
        progressOrigin = transform.position;
        if (advanced && squad.LaneOpen(slot, goal, contact.Position)) return true;
        if (!changedLane && contact.Visible && MoveWing(now, true)) return true;
        // Do not chase an obstructed point forever, cross over to the other wing
        // or refresh an old clue. Resume the normal sight and fire decision.
        maneuver = Maneuver.None;
        orderedWing = false;
        nextWingMove = now + .65f;
        squad.Owner.WingStops++;
        movement.Stop();
        return false;
    }

    private bool AdvanceManeuver(float now)
    {
        if (maneuver==Maneuver.Deploy)
        {
            if (contact.Visible && now<maneuverUntil && !Near(goal,SentinelTactics.GapStop))
            {
                Travel(goal,SentinelTactics.EntrySpeed);
                return true;
            }
            FinishOpening();
            return false;
        }
        if (maneuver == Maneuver.HoldCover)
        {
            if (now < maneuverUntil) return true;
            maneuver = Maneuver.Peek;
            goal = peek;
            maneuverUntil = now + 1.15f;
        }
        if (!Near(goal, maneuver==Maneuver.ClearMuzzle ? SentinelTactics.GapStop : .48f) && now < maneuverUntil)
        {
            if (maneuver == Maneuver.Flank && !CheckWingLane(now)) return false;
            Travel(goal, 0.95f);
            return true;
        }
        if (maneuver == Maneuver.TakeCover && Near(goal, 0.55f) &&
            ((!behindParapet && withdrawal != WithdrawalRoute.Cover) ||
             Physics.Linecast(Eye,contact.Position,RuntimeNavMeshBuilder.GeometryMask,
                QueryTriggerInteraction.Ignore)))
        {
            movement.Stop();
            maneuver = Maneuver.HoldCover;
            maneuverUntil = now + (withdrawal == WithdrawalRoute.Cover ? .64f : .32f);
            return true;
        }
        maneuver = Maneuver.None;
        withdrawal = WithdrawalRoute.None;
        orderedWing = behindParapet = false;
        return false;
    }

    private bool HoldingBearing => behindParapet || withdrawal != WithdrawalRoute.None ||
        allyScreenSince >= 0f || maneuver == Maneuver.ClearMuzzle;

    private void Travel(Vector3 destination, float speedScale)
    {
        movement.Move(transform, destination, tuning.Speed * speedScale, Time.deltaTime);
        if (!contact.Visible && !attention.Active(Time.time) && !HoldingBearing)
        {
            Vector3 travel = movement.TravelDirection;
            Face(travel.sqrMagnitude > 0.01f ? travel : destination - transform.position);
        }
    }

    private void Face(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return;
        float rate = IsCinder ? 325f : IsMantle ? 190f : Type == EnemyType.Scout ? 250f : 170f;
        if (!contact.Visible && response.Adaptive && attention.Urgent(Time.time)) rate *= 1.35f;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), rate * Time.deltaTime);
    }

    private bool Near(Vector3 point, float radius) => Flat(point - transform.position).sqrMagnitude <= radius * radius;

    private void ChangeState(EnemyState next)
    {
        if (State == next) return;
        State = next;
        allyScreenSince = -1f;
        withdrawal = WithdrawalRoute.None;
        deferredPostShot = false;
        if (next != EnemyState.Combat) withdrawBy = 0f;
        orderedWing = behindParapet = false;
        hasCluePlan = false;
        enteredAt = Time.time;
        windupAt = -1f;
        maneuver = Maneuver.None;
        movement?.Stop();
        if (next == EnemyState.Patrol)
        {
            contact = default;
            patrolDeadline = enteredAt + 8f;
        }
        else if (next == EnemyState.Search)
        {
            searchPhase = 0;
            nextPointAt = enteredAt;
            // Freeze one local bearing for the fan. Reprojecting the hidden target's
            // XZ on every search would make a guard shadow someone under the floor.
            searchFocus = SentinelTactics.AcrossDecks(transform.position, contact.Position)
                ? SentinelTactics.BearingFocus(transform.position, contact.Position) : contact.Position;
            searchForward = Flat(searchFocus - transform.position).normalized;
            if (searchForward.sqrMagnitude < 0.01f) searchForward = transform.forward;
        }
    }

    public bool ApplyDamage(DamageInfo damageInfo)
    {
        if (!initialized || State == EnemyState.Dead || !(damageInfo.Amount > 0f) || float.IsInfinity(damageInfo.Amount))
            return false;
        if(IsMantle && !AcceptMantleContact(damageInfo))return false;
        if(Bracer!=null && !Bracer.Accept(damageInfo))return false;
        LastImpactPoint = damageInfo.Point;
        LastImpactDirection = damageInfo.Direction;
        float priorHealth = CurrentHealth;
        float received=IsMantle?MantleDamage(damageInfo):CarapaceDamage(damageInfo.Amount,damageInfo.Volume);
        CurrentHealth = Mathf.Max(0f, CurrentHealth - received);
        if(IsCinder)BeetleHurt();
        if(IsMantle && CurrentHealth<=0f)RetireMantle();
        if(CurrentHealth>0f && Archetype==DroneRole.Mender)InterruptSkill(Time.time);
        hitUntil = Time.time + 0.12f;
        if (CurrentHealth <= 0f)
        {
            ChangeState(EnemyState.Dead);
            contact = default;
            radioUntil = pulseUntil = fireUntil = 0f;
            var body = GetComponent<Collider>();
            if (body != null) body.enabled = false;
            if (movement is NavMeshMovementAgent adapter) adapter.enabled = false;
            enabled = false;
            // Commit the stable identity before any presentation listener can read or save the mission.
            MissionDirector.Instance?.NotifyEnemyDefeated(this);
            Killed?.Invoke();
            HUDController.Instance?.ReportDefeat(Type,IsElite);
            return true;
        }
        if (!IsWildlife && player && damageInfo.Source == player.gameObject &&
            SentinelTactics.Wounded(Type, priorHealth, CurrentHealth, MaxHealth, contact.Visible))
        {
            // The shot can prompt a defensive move, never a new sighting.
            // The next confirmed combat update decides if there is room.
            var impact = transform.InverseTransformPoint(damageInfo.Point);
            withdrawalSide = Mathf.Abs(impact.x) > .1f && impact.sqrMagnitude < 2f
                ? (impact.x > 0f ? -1 : 1) : side;
            if (maneuver == Maneuver.TakeCover && !behindParapet)
            {
                // Use the shelter already in progress, instead of peeking out
                // and immediately ordering a second trip to the same place.
                withdrawal = WithdrawalRoute.Cover;
                BeginBrace(Time.time);
            }
            else if (maneuver != Maneuver.HoldCover)
                withdrawBy = Time.time + SentinelAwareness.PursuitSeconds;
        }
        if (!IsWildlife && Time.time >= staggerAt)
        {
            float hold = response.Stagger(Type, IsElite);
            if (response.Adaptive && IsWindingUp)
            {
                // Pause the warning in place, including the final fixed-aim
                // segment. No rewinding, retargeting or chained hit stuns.
                heldProgress = WindupElapsed(Time.time);
                windupAt = Time.time + hold;
#if UNITY_EDITOR || TIDE_QA
                RetainedWindupsForProbe++;
#endif
            }
            else
            {
                windupAt = -1f;
                readyAt = Mathf.Max(readyAt, Time.time + hold);
            }
            staggerAt = Time.time + 1.25f;
        }
        // An unseen hit conveys a bearing, never the attacker's current transform.
        Vector3 bearing = -Flat(damageInfo.Direction).normalized;
        TurnToBearing(bearing,SentinelCue.Impact);
        if (bearing.sqrMagnitude > 0.01f && !contact.Remembered(Time.time))
            TakeClue(transform.position + bearing * 4f);
        return true;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!initialized || State == EnemyState.Dead) return;
        Gizmos.color = contact.Visible ? Color.red : Color.cyan;
        for (int sign = -1; sign <= 1; sign += 2)
            Gizmos.DrawRay(Eye, Quaternion.Euler(0f, sign * SentinelVision.HalfAngle, 0f) * transform.forward * tuning.SightRange);
        if (contact.Remembered(Time.time)) Gizmos.DrawLine(Eye, AimPoint);
        if (maneuver != Maneuver.None || State == EnemyState.Search) Gizmos.DrawWireSphere(goal, 0.45f);
    }
#endif
}
