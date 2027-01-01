using UnityEngine;
using UnityEngine.AI;

internal enum AdvanceDecision
{
    Visual, RadioAngle, RadioApproach, Busy, Recovering, HoldLane, Recognizing, NoReport, NoLane, Unbound, TooLate
}

// Per-wave radio and orders. The coordinator is not given the player object.
internal sealed class SentinelSquad
{
    private const float ReportInterval = .95f;
    private const float RadioRange = 24f;
    private readonly EnemyAI[] team;
    private readonly SquadFormation formation;
    private readonly float[] retryAt = new float[CombatEncounter.SquadSize];
    private readonly float[] escortAt = new float[CombatEncounter.SquadSize];
    private readonly Vector3[] escortPoint = new Vector3[CombatEncounter.SquadSize];
    private readonly bool[] escortReady = new bool[CombatEncounter.SquadSize];
    private readonly Vector3[] coveredFrom = new Vector3[CombatEncounter.SquadSize];
    private int covering = -1, advanceMask, nextMover = 1, directed = -1;
    private Vector3 direction;
    private bool openOrder;
#if UNITY_EDITOR || TIDE_QA
    private CoveredPathAudit path;
    private readonly float[] movedAt = new float[CombatEncounter.SquadSize];
    private readonly bool[] late = new bool[CombatEncounter.SquadSize];
    private readonly bool[] radio = new bool[CombatEncounter.SquadSize];
#endif
    private SentinelSighting last;
    private Vector3 origin;
    private int sender, pending;
    private float publishAt;
    public CombatEncounter Owner { get; }

    public SentinelSquad(CombatEncounter owner, EnemyAI[] members, SquadFormation formation)
    {
        Owner = owner;
        team = members;
        this.formation = formation;
    }

    public SentinelRole Role(int slot)
    {
        if (formation == SquadFormation.Escort)
            return slot == 0 ? SentinelRole.Leader : slot == 1 ? SentinelRole.LeftEscort : SentinelRole.RightEscort;
        return slot == 0 ? SentinelRole.Support : slot == 1 ? SentinelRole.LeftWing : SentinelRole.RightWing;
    }

    public bool Contains(GameObject source)
    {
        if (!source) return false;
        foreach (var member in team) if (member && member.gameObject == source) return true;
        return false;
    }

    private bool Active(int slot)
    {
        var member = team[slot];
        return member && member.isActiveAndEnabled && member.State != EnemyState.Dead;
    }

    private bool InRange(int slot, Vector3 source) =>
        (team[slot].transform.position - source).sqrMagnitude <= RadioRange * RadioRange;

    public bool Publish(int slot, Vector3 observed, float now)
    {
        if (now < publishAt || now < retryAt[slot] || !Active(slot)) return false;
        var source = team[slot].transform.position;
        int alive = 0, nearby = 0, recipients = 0;
        for (int other = 0; other < team.Length; other++)
        {
            if (slot == other || !Active(other)) continue;
            alive++;
            if (!InRange(other, source)) continue;
            nearby++;
            if (!team[other].HasLineOfSight) recipients |= 1 << other;
        }
        if (recipients == 0)
        {
            if (alive == 0) Owner.NoRadioPartner++;
            else if (nearby == 0) Owner.BeyondRadioRange++;
            else Owner.AlreadyWatching++;
            // A failed attempt must not consume another member's transmission window.
            retryAt[slot] = now + ReportInterval;
            return false;
        }
        sender = slot;
        origin = source;
        last = new SentinelSighting(observed, now);
        pending = recipients;
        publishAt = now + ReportInterval;
        Owner.RadioReports++;
        return true;
    }

    public bool TryReceive(int slot, ref SentinelAwareness contact, float now)
    {
        int bit = 1 << slot;
        if ((pending & bit) == 0 || !last.Available(now)) return false;
        if (!Active(sender) || !Active(slot) || !InRange(slot, origin))
        {
            pending &= ~bit;
            Owner.RadioInterrupted++;
            return false;
        }
        if (!contact.Receive(last, now))
        {
            // A newer observation wins forever. The brief preference for one's own
            // earlier sighting can expire while this frozen report is still useful.
            if (contact.Supersedes(last))
            {
                pending &= ~bit;
                Owner.SupersededReports++;
            }
            return false;
        }
        pending &= ~bit;
        Owner.ReportsReceived++;
        return true;
    }

    public void Withdraw(int slot)
    {
        int before = pending;
        pending = slot == sender ? 0 : pending & ~(1 << slot);
        if (pending != before && Owner) Owner.RadioInterrupted++;
        advanceMask &= ~(1 << slot);
        if (covering == slot) covering = -1;
    }

    public bool TryEscort(int slot, float now, out Vector3 destination)
    {
        destination = default;
        var leader = team[0];
        if (formation != SquadFormation.Escort || slot == 0 || !leader || !leader.isActiveAndEnabled ||
            leader.State == EnemyState.Dead) return false;
        if (now >= escortAt[slot])
        {
            escortAt[slot] = now + .35f;
            var origin = leader.transform.position - Vector3.up * NavMeshMovementAgent.PivotHeight;
            var target = origin - leader.transform.forward * 1.4f + leader.transform.right * (slot == 1 ? -1.9f : 1.9f);
            escortReady[slot] = NavMesh.SamplePosition(target, out var floor, 1.1f, NavMesh.AllAreas) &&
                !NavMesh.Raycast(origin, floor.position, out _, NavMesh.AllAreas);
            if (escortReady[slot])
            {
                escortPoint[slot] = floor.position;
                if (SentinelTactics.Flat(team[slot].transform.position - floor.position).sqrMagnitude > .85f * .85f)
                    Owner.EscortMoves++;
            }
        }
        destination = escortPoint[slot];
        return escortReady[slot];
    }

    // The side-step is planned against a last observation. A teammate's true aim
    // is used only to avoid walking into their active shot, never to discover a target.
    public bool LaneOpen(int slot, Vector3 ground, Vector3 observed)
    {
        var pivot = ground + Vector3.up * NavMeshMovementAgent.PivotHeight;
        for (int other = 0; other < team.Length; other++)
        {
            if (other == slot || !Active(other)) continue;
            var ally = team[other];
            var at = ally.transform.position;
            if (SentinelTactics.AcrossDecks(pivot, at)) continue;
            if (SentinelTactics.Flat(pivot - at).sqrMagnitude < 1.35f * 1.35f ||
                InCorridor(at, pivot, observed, .72f)) return false;
            if (!ally.IsWindingUp) continue;
            if (InCorridor(pivot, at, ally.AimPoint, .85f) ||
                (team[slot] && CrossesLane(team[slot].transform.position, pivot, at, ally.AimPoint))) return false;
        }
        return true;
    }

    internal static bool InCorridor(Vector3 test, Vector3 start, Vector3 end, float radius)
    {
        var segment = SentinelTactics.Flat(end - start);
        var relative = SentinelTactics.Flat(test - start);
        float lengthSq = segment.sqrMagnitude;
        if (lengthSq < .001f) return false;
        float t = Vector3.Dot(relative, segment) / lengthSq;
        return t > 0f && t < 1f && (relative - segment * t).sqrMagnitude < radius * radius;
    }

    // The destination alone can be clear on the opposite side of a live shot.
    internal static bool CrossesLane(Vector3 from, Vector3 to, Vector3 origin, Vector3 aim)
    {
        Vector3 ray = SentinelTactics.Flat(aim - origin);
        Vector3 lateral = Vector3.Cross(Vector3.up, ray);
        float a = Vector3.Dot(from - origin, lateral), b = Vector3.Dot(to - origin, lateral);
        if (a * b >= 0f) return false;
        var crossing = Vector3.Lerp(from, to, a / (a - b));
        float along = Vector3.Dot(crossing - origin, ray);
        return along > 0f && along < ray.sqrMagnitude;
    }

    // One wing changes angle while a partner has direct sight. An unsupported
    // wing can still reposition after shooting. Nobody fires from a radio report.
    public bool OpensAsFlanker(int slot, float now)
    {
        if (formation != SquadFormation.Crossfire || slot == 0 || (slot == 2 && Active(1))) return false;
        bool watched = false;
        for (int other = 0; other < team.Length; other++)
        {
            if (other == slot || !Active(other)) continue;
            var partner = team[other];
            // Don't take a blind early step if cover will be available during the
            // stride. Keep aiming and compete for the shot normally in Engage.
            if (partner.IsWindingUp || partner.CanCoverSoon(now)) return false;
            if (partner.HasLineOfSight && !partner.IsRepositioning) watched = true;
        }
        return watched;
    }

    public bool CoversMover(int slot)
    {
        for (int other = 0; other < team.Length; ++other)
            if (other != slot && Active(other) && team[other].IsRepositioning)
                return true;
        return false;
    }

    // Distinguish autonomous movement from an order issued during a live attack.
    private bool Offer(int slot, bool relay, float now)
    {
        var member = team[slot];
        var outcome = member.AdvanceUnderCover(now, out var point);
#if UNITY_EDITOR || TIDE_QA
        Owner.RecordOffer(team[covering], member, relay, outcome, point);
#endif
        if (outcome != AdvanceDecision.Visual && outcome != AdvanceDecision.RadioAngle &&
            outcome != AdvanceDecision.RadioApproach) return false;
        directed = slot;
        direction = SentinelTactics.Flat(point - member.transform.position).normalized;
#if UNITY_EDITOR || TIDE_QA
        path.Begin(member.GetComponent<NavMeshAgent>(), point, direction);
#endif
        nextMover = (slot + 1) % team.Length;
        Owner.AdvanceOrders++;
        if (relay) Owner.RelayOrders++;
        return true;
    }

    // A fire reservation is also a movement order. It contains no target information.
    public void BeginCover(int shooter, float now)
    {
        covering = shooter;
        advanceMask = 0;
        directed = -1;
        bool ordered = CoversMover(shooter);
        int first = nextMover;
        for (int index = 0; index < team.Length; ++index)
        {
            int slot = (first + index) % team.Length;
            var member = team[slot];
            if (slot == shooter || !Active(slot)) continue;
            coveredFrom[slot] = member.transform.position;
            if (!ordered) ordered = Offer(slot, false, now);
            if (member.IsRepositioning)
            {
                advanceMask |= 1 << slot;
                RecordOrder(slot, false, now);
            }
        }
        openOrder = !ordered && advanceMask == 0;
    }

    // A new sighting can arrive after the shooter has begun charging. Permit a single
    // late order during that same warning, never after a cancellation or another order.
    public bool JoinCover(int slot, float now)
    {
        if (!openOrder || covering < 0 || slot == covering || !Active(covering) || !Active(slot)) return false;
        var shooter = team[covering];
        if (!shooter.IsWindingUp || !shooter.HasLineOfSight) return false;
        if (shooter.AttackWindup01 >= .84f)
        {
#if UNITY_EDITOR || TIDE_QA
            Owner.RecordOffer(shooter, team[slot], true, AdvanceDecision.TooLate, default);
#endif
            return false;
        }
        if (!Offer(slot, true, now)) return false;
        openOrder = false;
        coveredFrom[slot] = team[slot].transform.position;
        advanceMask = 1 << slot;
        RecordOrder(slot, true, now);
        return true;
    }

    [System.Diagnostics.Conditional("TIDE_QA"), System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void RecordOrder(int slot, bool relay, float now)
    {
#if UNITY_EDITOR || TIDE_QA
        movedAt[slot] = now;
        late[slot] = relay;
        radio[slot] = team[slot].InvestigatingReport;
#endif
    }

#if UNITY_EDITOR || TIDE_QA
    internal void ObserveAdvance(int slot)
    {
        if (slot != directed || covering < 0 || !Active(covering) || !team[covering].IsWindingUp) return;
        path.Observe(team[slot].transform.position, Time.frameCount, Time.time);
    }
#endif

    public bool CoveredAdvance(int shooter)
    {
        if (covering != shooter) return false;
        for (int slot = 0; slot < team.Length; ++slot)
        {
            var member = team[slot];
            if ((advanceMask & (1 << slot)) == 0 || !member || !member.isActiveAndEnabled) continue;
            var displacement = SentinelTactics.Flat(member.transform.position - coveredFrom[slot]);
            if (displacement.sqrMagnitude < .25f * .25f) continue;
            bool ordered = slot == directed;
            float progress = ordered ? Vector3.Dot(displacement, direction) : 0f;
            if (ordered && progress < .25f) continue;
#if UNITY_EDITOR || TIDE_QA
            if (ordered) path.Observe(member.transform.position, Time.frameCount, Time.time);
            Owner.RecordCover(team[shooter], member, Time.time - movedAt[slot], displacement.magnitude,
                late[slot], radio[slot], ordered, progress, ordered ? path : default);
#endif
            return true;
        }
        return false;
    }
}
