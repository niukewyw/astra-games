using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Explicitly owned by the mission. No global singleton, autonomous wave timer or asset dependencies.
[DisallowMultipleComponent, DefaultExecutionOrder(82)]
public sealed class CombatEncounter : MonoBehaviour
{
    public delegate EnemyAI SpawnSentinel(string name, EnemyType type, Vector3 position, Vector3[] patrol, SentinelTuning tuning);
    public const int SquadSize = 3;
    public const float MinSpawnDistance = 7.5f;
    public const float MinSpacing = 1.65f;

    private readonly List<EnemyAI> roster = new List<EnemyAI>(12);
    private readonly HashSet<string> waves = new HashSet<string>(StringComparer.Ordinal);
    private readonly SquadRoster pending = new SquadRoster();
    private readonly Vector3[] selected = new Vector3[SquadSize];
    private readonly Plane[] frustum = new Plane[6];
    private PlayerController player;
    private SpawnSentinel create;
    private Predicate<string> casualty;
    private NavMeshPath path;
    private int capacity;
    private bool deploying;
    private SquadFireWindow fireWindow;

    public int WavesDeployed => waves.Count;

    // Slots can include casualties until the next deployment. Do not retain indices
    // between frames. Filter destroyed, disabled or dead actors at the point of use.
    public int ActorCount => roster.Count;
    public EnemyAI ActorAt(int i) => roster[i];

    /// <summary>Refresh a caller-owned list after Update. Earliest predicted shots sort first.</summary>
    public int CollectFireWarnings(Camera camera, List<SentinelFireWarning> destination)
    {
        if (destination == null) throw new ArgumentNullException(nameof(destination));
        destination.Clear();
        if (!camera || !isActiveAndEnabled || !player || (player.PlayerCamera != camera && OperatorCamera.Display(player) != camera)) return 0;
        foreach (var actor in roster)
            if (actor && actor.TryGetFireWarning(camera, out var warning)) warning.AppendSorted(destination);
        return destination.Count;
    }

    // The muzzle settles at order 30. An ally may also have walked through
    // the locked ray since the shooter's Update. Recheck before the next
    // frame can release the shot, even with a disabled or hidden HUD.
    private void LateUpdate()
    {
        if(!player || Time.deltaTime<=0f || MissionDirector.IsGameOver || ProductMenuController.IsPaused)return;
        float now=Time.time;
        foreach(var actor in roster)
            if(actor && actor.IsWindingUp)actor.ConfirmWindup(now);
    }

    public int AliveCount
    {
        get
        {
            int count = 0;
            foreach (var actor in roster)
                if (actor && actor.State != EnemyState.Dead) count++;
            return count;
        }
    }
    public int RadioReports { get; internal set; }
    public int ReportsReceived { get; internal set; }
    internal int NoRadioPartner, BeyondRadioRange, AlreadyWatching, RadioInterrupted, SupersededReports;
    internal int AdvanceOrders, RelayOrders, AlternateLanes, NoWingLane, WingReplans, WingStops, RadioFlanks;
#if UNITY_EDITOR || TIDE_QA
    internal int DirectedSupport { get; private set; }
    internal int RelaySupport { get; private set; }
    internal int VerifiedSupport { get; private set; }
    internal int VerifiedRelays { get; private set; }
    private readonly List<(EnemyAI shooter, EnemyAI mover, int seq, float time, bool relay,
        bool visible, bool radio, EnemyState state, AdvanceDecision reason, float distance)> offers = new(32);
    private readonly List<(EnemyAI shooter, EnemyAI mover, int seq, float seconds, float meters, bool relay,
        bool radio, bool ordered, float progress, CoveredPathAudit native)> coverProof = new(16);

    internal void RecordOffer(EnemyAI shooter, EnemyAI mover, bool relay, AdvanceDecision reason, Vector3 destination)
    {
        if (offers.Count >= 256) return;
        float distance = reason is AdvanceDecision.Visual or AdvanceDecision.RadioAngle or AdvanceDecision.RadioApproach
            ? SentinelTactics.Flat(destination - mover.transform.position).magnitude : 0f;
        offers.Add((shooter, mover, shooter.WarningSequenceForProbe, Time.time, relay, mover.HasLineOfSight,
            mover.InvestigatingReport, mover.State, reason, distance));
    }

    internal void RecordCover(EnemyAI shooter, EnemyAI mover, float seconds, float meters, bool relay,
        bool radio, bool ordered, float progress, CoveredPathAudit native)
    {
        if (ordered) ++DirectedSupport;
        if (relay) ++RelaySupport;
        if (ordered && native.Verified)
        {
            ++VerifiedSupport;
            if (relay && radio) ++VerifiedRelays;
        }
        if (coverProof.Count < 128) coverProof.Add((shooter, mover, shooter.WarningSequenceForProbe, seconds,
            meters, relay, radio, ordered, progress, native));
    }

    internal void ReportCover()
    {
        static string NameOf(EnemyAI actor) => actor ? actor.name : "gone";
        foreach (var item in offers)
            Debug.Log(FormattableString.Invariant($"SQUAD_OFFER shooter={NameOf(item.shooter)} mover={NameOf(item.mover)} seq={item.seq} at={item.time:F3} relay={item.relay} visible={item.visible} radio={item.radio} state={item.state} reason={item.reason} goalM={item.distance:F3}"));
        foreach (var proof in coverProof)
            Debug.Log(FormattableString.Invariant($"SQUAD_COVER shooter={NameOf(proof.shooter)} mover={NameOf(proof.mover)} elapsedMs={proof.seconds*1000:F1} travelM={proof.meters:F3} relay={proof.relay} radio={proof.radio} seq={proof.seq} ordered={proof.ordered} progressM={proof.progress:F3} nativeSamples={proof.native.Samples} nativeAt={proof.native.Began:F3} nativeM={proof.native.Progress:F3} checkedPath={proof.native.Verified}"));
        Debug.Log($"SQUAD_TEAM offers={offers.Count} orders={AdvanceOrders} relay={RelayOrders} radioFlanks={RadioFlanks} support={SupportShots} directed={DirectedSupport} handedOff={RelaySupport} verified={VerifiedSupport} radioRelays={VerifiedRelays} shots={ReinforcementShots}");
    }
#endif

    public int SupportShots { get; internal set; }
    public int FlankMoves { get; internal set; }
    public int EscortMoves { get; internal set; }
    public int BlockedShots { get; internal set; }
    public int ReinforcementShots { get; internal set; }
    public int ReinforcementHits { get; internal set; }
    public string LastDeployFailure { get; private set; } = "";
    public SentinelTuning EliteLeaderTuning { get; set; } = SentinelTuning.EliteGuardian();

    public void Initialize(PlayerController player, SpawnSentinel spawn, int maxAlive = 10, Predicate<string> defeated = null)
    {
        if (create != null) throw new InvalidOperationException("Encounter already initialized.");
        if (!player || !player.PlayerCamera) throw new ArgumentException("Missing player camera.", nameof(player));
        if (spawn == null) throw new ArgumentNullException(nameof(spawn));
        if (maxAlive < SquadSize) throw new ArgumentOutOfRangeException(nameof(maxAlive));
        this.player = player;
        create = spawn;
        casualty = defeated;
        capacity = maxAlive;
        path = new NavMeshPath();
        // Initial guards are tracked for the live cap only. Do not retrofit squad tactics to existing encounters.
        roster.AddRange(FindObjectsByType<EnemyAI>());
    }

    public bool HasDeployed(string waveId) => waveId != null && waves.Contains(waveId);
    public void CollectDeployments(HashSet<string> destination) => destination.UnionWith(waves);

    public bool TryDeploy(string waveId, SquadFormation formation, Vector3[] candidatePivots,
        Vector3 rally, bool eliteLeader = false, bool cinder = false, int mantleSlot = 0)
    {
        if (create == null || !player || !player.PlayerCamera || !isActiveAndEnabled) return Reject("not_ready");
        if (MissionDirector.IsGameOver || deploying) return Reject("inactive");
        if (formation != SquadFormation.Escort && formation != SquadFormation.Crossfire) return Reject("invalid_wave");
        if (mantleSlot<0 || mantleSlot>=SquadSize || (cinder && mantleSlot!=0))return Reject("invalid_wave");
        if (HasDeployed(waveId)) return Reject("duplicate");
        // The defeat predicate and actor factory are external callbacks. Neither may re-enter
        // deployment while its identities or candidate positions are being prepared.
        deploying = true;
        try { return StageWave(waveId, formation, candidatePivots, rally, eliteLeader,cinder,mantleSlot); }
        finally { deploying = false; }
    }

    private bool StageWave(string waveId, SquadFormation formation, Vector3[] candidatePivots,
        Vector3 rally, bool eliteLeader, bool cinder, int mantleSlot)
    {
        if (!pending.Read(waveId, casualty)) return Reject("invalid_wave");
        int needed = pending.Count;
        if (needed == 0)
        {
            waves.Add(waveId);
            LastDeployFailure = "";
            return true;
        }
        var error = pending.DeploymentError(candidatePivots?.Length ?? 0, capacity - AliveCount, eliteLeader, EliteLeaderTuning);
        if (error != null) return Reject(error);
        if (!Finite(rally) || !NavMesh.SamplePosition(rally, out var focus, 1.6f, NavMesh.AllAreas)) return Reject("no_rally");
        Physics.SyncTransforms();
        GeometryUtility.CalculateFrustumPlanes(OperatorCamera.Display(player), frustum);
        int count = 0;
        foreach (var candidate in candidatePivots)
        {
            if (!TryStage(candidate, focus.position, count, out var pivot)) continue;
            selected[count++] = pivot;
            if (count == needed) break;
        }
        if (count != needed) return Reject("insufficient_safe_positions");

        // Plan the entire wave before invoking the factory. A bad factory must never leave a half-active squad.
        var group = new EnemyAI[SquadSize];
        try
        {
            int placement = 0;
            for (int slot = 0; slot < group.Length; ++slot)
            {
                if (!pending.Contains(slot)) continue;
                var spawnPoint = selected[placement++];
                EnemyType type = slot == 0 ? EnemyType.Guardian :
                    slot==mantleSlot ? EnemyType.Mantle :
                    cinder && slot==SquadSize-1 ? EnemyType.Cinder : EnemyType.Scout;
                bool elite = slot == 0 && eliteLeader;
                var spec = elite ? EliteLeaderTuning : SentinelTuning.For(type);
                var tuning = ReinforcementTuning(type, spec, MissionSession.Enemy(type), elite);
                if (!tuning.IsValid || (elite && !ValidElite(tuning)))
                    throw new InvalidOperationException($"Invalid adjusted tuning for {waveId} slot {slot}.");
                var patrol = new[] { focus.position + Vector3.up * NavMeshMovementAgent.PivotHeight, spawnPoint };
                var memberId = pending.MemberId(slot);
                var actor = create(memberId, type, spawnPoint, patrol, tuning);
                if (!actor || roster.Contains(actor) || Array.IndexOf(group, actor) >= 0)
                    throw new InvalidOperationException($"Expected a new actor for {waveId} slot {slot}.");
                group[slot] = actor;
                if (!actor.isActiveAndEnabled || actor.State == EnemyState.Dead || actor.name != memberId ||
                    actor.Type != type || !Mathf.Approximately(actor.MaxHealth, tuning.Health) ||
                    !actor.TryGetComponent<NavMeshMovementAgent>(out var adapter) || !adapter.IsUsingNavMesh)
                    throw new InvalidOperationException($"Invalid actor, tuning or navigation for {waveId} slot {slot}.");
            }
            // Both parties arrive through the same entrance. Only machines share
            // radio reports, fields of fire, medical links and escort orders.
            var radio=cinder || mantleSlot!=0 ? (EnemyAI[])group.Clone():group;
            if(cinder)radio[SquadSize-1]=null;
            if(mantleSlot!=0)radio[mantleSlot]=null;
            var squad = new SentinelSquad(this,radio,formation);
            for (int slot = 0; slot < radio.Length; ++slot)
                if (radio[slot]) radio[slot].JoinSquad(squad, slot, slot == 0 && eliteLeader);
            roster.RemoveAll(actor => !actor || actor.State == EnemyState.Dead);
            foreach (var actor in group) if (actor) roster.Add(actor);
            waves.Add(waveId);
            LastDeployFailure = "";
            return true;
        }
        catch (Exception ex)
        {
            foreach (var actor in group)
            {
                if (!actor) continue;
                actor.gameObject.SetActive(false);
                Destroy(actor.gameObject);
            }
            Debug.LogException(ex, this);
            return Reject("factory_error");
        }
    }

    // Match mission pacing without changing survivability, damage, detection or a custom
    // leader's warning floor. Keep the authored safety limits after applying difficulty.
    internal static SentinelTuning ReinforcementTuning(EnemyType type, SentinelTuning authored,
        SentinelTuning mission, bool elite)
    {
        var baseline = SentinelTuning.For(type);
        authored.Speed *= mission.Speed / baseline.Speed;
        authored.ReactionSeconds *= mission.ReactionSeconds / baseline.ReactionSeconds;
        authored.WindupSeconds *= Mathf.Max(1f, mission.WindupSeconds / baseline.WindupSeconds);
        authored.ShotInterval *= mission.ShotInterval / baseline.ShotInterval;
        authored.ShotInterval = Mathf.Max(authored.ShotInterval, authored.WindupSeconds);
        if (elite)
        {
            authored.ReactionSeconds = Mathf.Max(MinEliteReaction, authored.ReactionSeconds);
            authored.ShotInterval = Mathf.Max(MinEliteInterval, authored.ShotInterval);
        }
        return authored;
    }

    private const float MinEliteReaction = .28f, MinEliteInterval = 1.7f;
    public static bool ValidElite(SentinelTuning value) => value.IsValid && value.ReactionSeconds >= MinEliteReaction &&
        value.WindupSeconds >= .6f && value.ShotInterval >= MinEliteInterval && value.Damage <= 12f;

    private bool TryStage(Vector3 candidate, Vector3 rally, int count, out Vector3 pivot)
    {
        pivot = default;
        if (!Finite(candidate)) return false;
        var feet = candidate - Vector3.up * NavMeshMovementAgent.PivotHeight;
        if (!NavMesh.SamplePosition(feet, out var ground, .75f, NavMesh.AllAreas)) return false;
        pivot = ground.position + Vector3.up * NavMeshMovementAgent.PivotHeight;
        var camera = OperatorCamera.Display(player).transform;
        if ((pivot - camera.position).sqrMagnitude < MinSpawnDistance * MinSpawnDistance) return false;
        for (int i = 0; i < count; ++i)
            if ((selected[i] - pivot).sqrMagnitude < MinSpacing * MinSpacing) return false;
        if (Physics.CheckCapsule(ground.position + Vector3.up * .56f, ground.position + Vector3.up * 1.54f,
            RuntimeNavMeshBuilder.Radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;

        var bounds = new Bounds(pivot, new Vector3(1.25f, 2.35f, 1.25f));
        if (GeometryUtility.TestPlanesAABB(frustum, bounds))
        {
            // Other actors are temporary cover. Only solid station geometry may conceal a new arrival.
            var edge = camera.right * .48f;
            for (int y = -1; y <= 1; ++y)
            for (int x = -1; x <= 1; ++x)
                if (!Physics.Linecast(camera.position, pivot + edge * x + Vector3.up * (.9f * y),
                    RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore)) return false;
        }
        return NavMesh.CalculatePath(ground.position, rally, NavMesh.AllAreas, path) &&
            path.status == NavMeshPathStatus.PathComplete;
    }

    internal bool ReserveFire(float now, float windup) => fireWindow.TryReserve(now, windup);
    private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    private bool Reject(string reason) { LastDeployFailure = reason; return false; }

    private void OnDestroy()
    {
        foreach (var actor in roster) if (actor) actor.LeaveEncounter(this);
        roster.Clear();
        casualty=null;
        create = null;
    }
}
