using UnityEngine;
using UnityEngine.AI;

internal enum WithdrawalRoute { None, Cover, Backstep }

// Query walkable surfaces, occluders and occupied lanes. Threat positions are observations.
internal sealed class SentinelTactics
{
    private const int Mask = RuntimeNavMeshBuilder.GeometryMask;
    private const float EyeHeight = NavMeshMovementAgent.PivotHeight + EnemyAI.EyeOffset;
    private readonly Collider[] obstacles = new Collider[16];
    private readonly Vector3[] corners = new Vector3[12];
    private readonly NavMeshPath route = new NavMeshPath();

    public bool FindInvestigationPoint(Vector3 actor, Vector3 clue, out Vector3 goal) =>
        PulseProjection.Investigation(actor, clue, route, out goal);

    // More than a ramp, crouch or the ordinary difference between a pivot and a footstep.
    // This is a hint to verify connectivity, never a vision or weapon restriction.
    internal static bool AcrossDecks(Vector3 actor, Vector3 point) =>
        Mathf.Abs(point.y - actor.y) > 3.2f;

    internal static Vector3 BearingFocus(Vector3 actor, Vector3 cue)
    {
        var direction = Flat(cue - actor);
        var feet = actor - Vector3.up * NavMeshMovementAgent.PivotHeight;
        return direction.sqrMagnitude < .04f ? feet : feet + direction.normalized * 3.2f;
    }

    internal static Vector3 HeardPoint(Vector3 actor, Vector3 cue, bool muffled) =>
        muffled && AcrossDecks(actor, cue) ? BearingFocus(actor, cue) : cue;

    // A human sound behind a bulkhead gives us a side of the obstruction,
    // never the operator's hidden range. Stop short by one agent radius and
    // a small walkable margin. The usual reachable-floor check still applies.
    internal static Vector3 MuffledOperatorPoint(Vector3 actor, Vector3 cue, Vector3 surface)
    {
        if (AcrossDecks(actor, cue)) return BearingFocus(actor, cue);
        var feet = actor - Vector3.up * NavMeshMovementAgent.PivotHeight;
        var offset = Flat(surface - actor);
        float depth = Mathf.Max(0f, offset.magnitude - (RuntimeNavMeshBuilder.Radius + .2f));
        return feet + offset.normalized * depth;
    }

    // Prefer a genuine stair or ramp route. Across unlinked decks, move along
    // a short, unobstructed approach on our floor instead of following a partial path.
    // A visible contact must still be visible from the proposed firing position.
    internal bool FindApproach(Vector3 actor, Vector3 observed, bool visible, int side, out Vector3 goal)
    {
        if (FindInvestigationPoint(actor, observed, out goal)) return true;
        var feet = actor - Vector3.up * NavMeshMovementAgent.PivotHeight;
        if (!NavMesh.SamplePosition(feet, out var start, .6f, NavMesh.AllAreas)) return false;
        var forward = Flat(observed - actor);
        float step = Mathf.Min(5f, forward.magnitude - .8f);
        forward.Normalize();
        var right = Vector3.Cross(Vector3.up, forward) * side;
        for (; step > 1f; step *= .5f)
        {
            for (int turn = 0; turn <= 2; ++turn)
            {
                float offset = turn == 0 ? 0f : turn == 1 ? .55f : -.55f;
                var point = start.position + (forward + right * offset) * step;
                if (!TryGround(point, out var local) ||
                    NavMesh.Raycast(start.position, local, out _, NavMesh.AllAreas) ||
                    (visible && Blocked(local, observed))) continue;
                goal = local;
                return true;
            }
        }
        return false;
    }

    // When the observed gallery has no route and is beyond range, a local
    // parapet may hide our sensor. Require an actual return lane to the old
    // observation. The target is only the last visible sample, never updated
    // from a hidden player transform.
    internal bool FindDeckScreen(Vector3 actor,Vector3 observed,int side,out Vector3 shelter,out Vector3 peek)
    {
        shelter=peek=default;
        var feet=actor-Vector3.up*NavMeshMovementAgent.PivotHeight;
        var front=Flat(observed-feet).normalized;
        if(!AcrossDecks(actor,observed) || front.sqrMagnitude<.5f ||
            !NavMesh.SamplePosition(feet,out var from,.6f,NavMesh.AllAreas) ||
            Blocked(from.position,observed) || FindInvestigationPoint(actor,observed,out _))return false;
        Vector3 edge=from.position;
        if(TryGround(edge+front*.43f,out var advanced) && Mathf.Abs(advanced.y-edge.y)<.2f &&
            Vector3.Dot(advanced-edge,front)>0 && !NavMesh.Raycast(edge,advanced,out _,NavMesh.AllAreas) &&
            !Blocked(advanced,observed))edge=advanced;
        var tangent=Vector3.Cross(Vector3.up,front)*side;
        for(int pass=0;pass<3;++pass)
        for(int sign=1;sign>=-1;sign-=2)
        {
            float depth=pass==0 ? 1.75f : pass==1 ? 2.35f : 2.85f;
            float width=pass==2 ? .70f : 1.15f;
            var candidate=from.position-front*depth+tangent*(sign*width);
            if(!TryGround(candidate,out var hide) || Mathf.Abs(hide.y-from.position.y)>.36f ||
                Vector3.Dot(from.position-hide,front)<1.1f ||
                NavMesh.Raycast(from.position,hide,out _,NavMesh.AllAreas) ||
                NavMesh.Raycast(hide,edge,out _,NavMesh.AllAreas))continue;
            var stop=Vector3.MoveTowards(hide,from.position,.51f);
            // Check both braking positions. An obstruction at the far end
            // of the player's gallery is not shelter at this position.
            if(!Screened(hide,observed) || !Screened(stop,observed) ||
                Blocked(Vector3.MoveTowards(edge,hide,.49f),observed))continue;
            shelter=hide;
            peek=edge;
            return true;
        }
        return false;
    }

    private static bool Screened(Vector3 ground,Vector3 target)=>
        Physics.Linecast(ground+Vector3.up*EyeHeight,target,out var hit,Mask,QueryTriggerInteraction.Ignore) &&
        hit.distance<=4.5f;

    public bool FindCover(Vector3 actor, Vector3 threat, int side, out Vector3 shelter, out Vector3 peek) =>
        FindCover(actor, threat, side, false, null, -1, out shelter, out peek);

    private bool FindCover(Vector3 actor, Vector3 threat, int side, bool withdrawing, SentinelSquad team,
        int slot, out Vector3 shelter, out Vector3 peek)
    {
        shelter = peek = actor;
        if (!NavMesh.SamplePosition(actor, out var from, 1.5f, NavMesh.AllAreas)) return false;
        float best = withdrawing ? 3.5f : 5f;
        bool found = false;
        int count = Physics.OverlapSphereNonAlloc(actor, 5f, obstacles, Mask, QueryTriggerInteraction.Ignore);
        for (int index = 0; index < count; index++)
        {
            Bounds box = obstacles[index].bounds;
            // Ignore floors, ceilings, boundary walls and narrow decorative colliders.
            if (box.max.y < actor.y + EnemyAI.EyeOffset || box.min.y > actor.y ||
                Mathf.Max(box.size.x, box.size.z) > 9f || Mathf.Min(box.size.x, box.size.z) < 0.4f) continue;
            Vector3 away = box.center - threat;
            var back = Mathf.Abs(away.x) > Mathf.Abs(away.z) ? Vector3.right * Mathf.Sign(away.x)
                                                             : Vector3.forward * Mathf.Sign(away.z);
            var tangent = Vector3.Cross(Vector3.up, back) * side;
            float depth = Mathf.Abs(Vector3.Dot(box.extents, back));
            float width = Mathf.Abs(Vector3.Dot(box.extents, tangent));
            Vector3 center = box.center + back * (depth + 0.72f);
            center.y = from.position.y;
            for (int sign = 1; sign >= -1; sign -= 2)
            {
                // Allow for the stopping radius so the sensor is actually behind the edge at rest.
                Vector3 hide = center + sign * Mathf.Max(0f, width - 0.85f) * tangent;
                Vector3 edge = center + sign * (width + 0.85f) * tangent;
                if ((hide - from.position).sqrMagnitude > best * best ||
                    !TryGround(hide, out var hidden) || !TryGround(edge, out var exposed) ||
                    !Blocked(hidden, threat) || Blocked(exposed, threat) ||
                    NavMesh.Raycast(hidden, exposed, out _, NavMesh.AllAreas) ||
                    !Reachable(from.position, hidden, best, out float length)) continue;
                // A wounded guard needs a short direct escape, not a detour round
                // the very object meant to protect it. Verify both braking points.
                if (withdrawing && (length < 1f || Mathf.Abs(hidden.y - from.position.y) > .4f ||
                    NavMesh.Raycast(from.position, hidden, out _, NavMesh.AllAreas) ||
                    !Screened(Vector3.MoveTowards(hidden, from.position, .52f), threat) ||
                    Blocked(Vector3.MoveTowards(exposed, hidden, .49f), threat) ||
                    (team != null && (!team.LaneOpen(slot, hidden, threat) || !team.LaneOpen(slot, exposed, threat)))))
                    continue;
                best = length;
                found = true;
                shelter = hidden;
                peek = exposed;
            }
        }
        return found;
    }

    // One threshold crossing per life. Neither a blind hit nor an observation
    // sent by another guard supplies a firing position for this maneuver.
    internal static bool Wounded(EnemyType type, float before, float after, float maximum, bool seen) =>
        seen && type == EnemyType.Guardian && before > maximum * .5f && after > 0f && after <= maximum * .5f;

    internal WithdrawalRoute FindWithdrawal(Transform actor, Vector3 observed, SentinelBore bore, int side,
        SentinelSquad team, int slot, out Vector3 shelter, out Vector3 peek)
    {
        shelter = peek = actor.position;
        if (AcrossDecks(actor.position, observed)) return WithdrawalRoute.None;
        if (FindCover(actor.position, observed, side, true, team, slot, out shelter, out peek))
            return WithdrawalRoute.Cover;

        // In an open aisle give ground on the uninjured side. Both ends must
        // be on this deck, and the rail, sensor and gun must clear the route
        // back to the observed point. Failing this, keep the original behavior.
        var feet = actor.position - Vector3.up * NavMeshMovementAgent.PivotHeight;
        var forward = Flat(observed - actor.position).normalized;
        if (forward.sqrMagnitude < .5f || !NavMesh.SamplePosition(feet, out var from, .65f, NavMesh.AllAreas))
            return WithdrawalRoute.None;
        var across = Vector3.Cross(Vector3.up, forward) * side;
        var mount = actor.InverseTransformDirection(bore.Origin - actor.position);
        for (int sign = 1; sign >= -1; sign -= 2)
        {
            var preferred = from.position - forward * 1.8f + across * (sign * 1.35f);
            if (!TryGround(preferred, out var floor) || Mathf.Abs(floor.y - from.position.y) > .35f ||
                NavMesh.Raycast(from.position, floor, out _, NavMesh.AllAreas)) continue;
            var stop = Vector3.MoveTowards(floor, from.position, .49f);
            if (Vector3.Dot(from.position - stop, forward) < 1f ||
                Vector3.Dot(stop - from.position, across) * sign < .7f ||
                !CandidateClear(actor, floor, observed, mount) || !CandidateClear(actor, stop, observed, mount) ||
                (team != null && (!team.LaneOpen(slot, floor, observed) || !team.LaneOpen(slot, stop, observed))))
                continue;
            shelter = floor;
            return WithdrawalRoute.Backstep;
        }
        return WithdrawalRoute.None;
    }

    internal const float GapStop=.4f;

    // Overlapping a short-radius corridor also catches a friendly capsule
    // containing the predicted muzzle. Ignore the shooter's old body; it
    // leaves that position during the step. Actual launch still uses rays.
    private bool OpenCorridor(Transform actor,Vector3 origin,Vector3 end,bool allowPlayer=true)
    {
        int count=Physics.OverlapCapsuleNonAlloc(origin,end,.025f,obstacles,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==obstacles.Length)return false;
        for(int i=0;i<count;++i)
        {
            var part=obstacles[i];
            if(!part.transform.IsChildOf(actor) && (!allowPlayer || !part.GetComponentInParent<PlayerController>()))return false;
        }
        return true;
    }

    internal bool CandidateClear(Transform actor,Vector3 ground,Vector3 observed,Vector3 localMuzzle)
    {
        var forward=Flat(observed-ground).normalized;
        if(forward.sqrMagnitude<.5f)return false;
        var eye=ground+Vector3.up*EyeHeight;
        var muzzle=ground+Vector3.up*NavMeshMovementAgent.PivotHeight+Quaternion.LookRotation(forward)*localMuzzle;
        var candidate=new SentinelBore(muzzle,forward);
        // Reachable feet and an open eye can still leave the heavy's mounting
        // arm buried in a moving body. Include the entire arm in the preview.
        return candidate.WithinTravel(forward,observed) && OpenCorridor(actor,eye,muzzle,false) &&
            OpenCorridor(actor,eye,observed) && OpenCorridor(actor,muzzle,observed);
    }

    // A small, same-floor correction for a barrel behind a post or handrail.
    // Check the actual lateral mount offset at each proposed station; a clear
    // sensor alone is not enough. Work is rate limited by the caller.
    public bool FindFiringGap(Transform actor,Vector3 observed,SentinelBore bore,int side,
        SentinelSquad team,int slot,out Vector3 goal) =>
        FindOffset(actor,observed,bore,side,team,slot,0f,out goal);

    internal const float EntrySpeed=.76f;
    // Stop the initial spread before a partner becomes eligible to charge.
    // This also gives the physical mount a chance to settle after the stride.
    internal const float EntrySettle=.12f;

    // Crossfire wings can spread into a legal lane during the existing
    // deployment delay. The anchor and escorts retain their assigned jobs.
    internal bool FindOpening(Transform actor,Vector3 observed,SentinelBore bore,SentinelRole role,
        float speed,float remaining,SentinelSquad team,int slot,out Vector3 goal)
    {
        goal=actor.position;
        int hand=role==SentinelRole.LeftWing ? -1 : role==SentinelRole.RightWing ? 1 : 0;
        if(hand==0 || remaining<.32f || AcrossDecks(actor.position,observed) ||
            Flat(observed-actor.position).sqrMagnitude<9f)return false;
        float stride=Mathf.Min(2.25f,speed*EntrySpeed*(remaining-EntrySettle-.065f)+GapStop);
        return stride>=.95f && FindOffset(actor,observed,bore,hand,team,slot,stride,out goal);
    }

    private bool FindOffset(Transform actor,Vector3 observed,SentinelBore bore,int side,
        SentinelSquad team,int slot,float opening,out Vector3 goal)
    {
        goal=actor.position;
        bool assigned=opening>0f;
        var feet=actor.position-Vector3.up*NavMeshMovementAgent.PivotHeight;
        var front=Flat(observed-actor.position).normalized;
        if(front.sqrMagnitude<.5f || !NavMesh.SamplePosition(feet,out var start,.65f,NavMesh.AllAreas))return false;
        var local=actor.InverseTransformDirection(bore.Origin-actor.position);
        var across=Vector3.Cross(Vector3.up,front)*side;
        for(int pass=0;pass<(assigned ? 2 : 3);++pass)
        for(int sign=1;sign>=(assigned ? 1 : -1);sign-=2)
        {
            float width=pass==0 ? 1.18f : pass==1 ? 1.92f : .75f;
            float back=pass==0 ? .18f : pass==1 ? .5f : 1.86f;
            if(assigned)
            {
                width=pass==0 ? opening : Mathf.Min(1.18f,opening*.72f);
                back=pass==0 ? .06f : .26f;
            }
            var point=start.position+across*(width*sign)-front*back;
            if(!TryGround(point,out var ground) || Flat(ground-start.position).sqrMagnitude<.70f ||
                Mathf.Abs(ground.y-start.position.y)>.54f ||
                (assigned && (Vector3.Dot(ground-start.position,across)<.8f ||
                    Flat(ground-start.position).sqrMagnitude>(opening+.1f)*(opening+.1f))) ||
                NavMesh.Raycast(start.position,ground,out _,NavMesh.AllAreas) ||
                Blocked(ground,observed) || (team!=null && !team.LaneOpen(slot,ground,observed)))continue;
            // The navigation motor brakes before its requested goal. Both the
            // destination and the place we can actually stop need a firing lane.
            var stop=Vector3.MoveTowards(ground,start.position,GapStop);
            if(!CandidateClear(actor,stop,observed,local) ||
                !CandidateClear(actor,ground,observed,local) ||
                (team!=null && !team.LaneOpen(slot,stop,observed)))continue;
            goal=ground;
            return true;
        }
        return false;
    }

    public bool FindFlank(Vector3 actor, Vector3 threat, int side, out Vector3 goal)
    {
        goal = actor;
        Vector3 forward = Flat(threat - actor);
        if (forward.sqrMagnitude < 0.1f || !NavMesh.SamplePosition(actor, out var from, 1.5f, NavMesh.AllAreas))
            return false;
        float step = forward.sqrMagnitude < 30f ? -1.65f : 0.8f;
        forward.Normalize();
        Vector3 lateral = Vector3.Cross(Vector3.up, forward) * side;
        for (int sign = 1; sign >= -1; sign -= 2)
        {
            Vector3 point = from.position + forward * step + lateral * (sign * 2.4f);
            if (TryGround(point, out goal) && !Blocked(goal, threat) && Reachable(from.position, goal, 4f, out _))
                return true;
        }
        return false;
    }

    // Look only on the assigned side. Keep a clear lane to the observed position,
    // a reachable floor and sufficient separation from another moving guardian.
    public bool FindTeamFlank(Vector3 actor, Vector3 threat, int side, SentinelSquad team, int slot,
        bool reselect, Vector3 previous, out Vector3 goal, out int choice)
    {
        goal = actor;
        choice = -1;
        Vector3 forward = Flat(threat - actor);
        var feet = actor - Vector3.up * NavMeshMovementAgent.PivotHeight;
        if (forward.sqrMagnitude < .1f || !NavMesh.SamplePosition(feet, out var from, .6f, NavMesh.AllAreas))
            return false;
        bool close = forward.sqrMagnitude < 30f;
        forward.Normalize();
        var lateral = Vector3.Cross(Vector3.up, forward) * side;
        for (int option = 0; option < 4; option++)
        {
            // Try the original stride first, then a shorter sidestep, a withdrawal and a wide angle.
            float width = option switch { 0 => 2.4f, 1 => 1.45f, 2 => 2.05f, _ => 3.15f };
            float stride = option switch { 0 => close ? -1.65f : .8f, 1 => -.15f, 2 => -1.85f, _ => .10f };
            var point = from.position + forward * stride + lateral * width;
            if (!TryGround(point, out var grounded) ||
                Vector3.Dot(grounded - from.position, lateral) < 1.1f ||
                (reselect && Flat(grounded - previous).sqrMagnitude < 1.1f * 1.1f) ||
                Blocked(grounded, threat) || !team.LaneOpen(slot, grounded, threat) ||
                !Reachable(from.position, grounded, 4f, out _)) continue;
            choice = option;
            goal = grounded;
            return true;
        }
        return false;
    }

    // An investigator does not need a firing angle. Offset its next leg towards the
    // first reachable corner rather than chasing the unseen endpoint down the middle.
    // A solid wall, an unlinked deck or a teammate's firing corridor still veto the move.
    public bool FindCoveredApproach(Vector3 actor, Vector3 report, int side, SentinelSquad team, int slot,
        out Vector3 point)
    {
        point = default;
        var feet = actor - Vector3.up * NavMeshMovementAgent.PivotHeight;
        if (AcrossDecks(actor, report) || !NavMesh.SamplePosition(feet, out var from, .6f, NavMesh.AllAreas) ||
            !FindInvestigationPoint(actor, report, out var destination) ||
            !NavMesh.CalculatePath(from.position, destination, NavMesh.AllAreas, route) ||
            route.status != NavMeshPathStatus.PathComplete || route.GetCornersNonAlloc(corners) < 2) return false;
        Vector3 leg = Flat(corners[1] - from.position);
        if (leg.sqrMagnitude < 1.35f * 1.35f) return false;
        var along = leg.normalized;
        var across = Vector3.Cross(Vector3.up, along) * side;
        float stride = Mathf.Min(2.3f, leg.magnitude - .45f);
        for (int attempt = 0; attempt < 3; ++attempt)
        {
            float width = attempt == 0 ? 1.3f : .95f;
            var candidate = from.position + along * (attempt == 2 ? .9f : stride) + across * width;
            if (!TryGround(candidate, out var ground) || Mathf.Abs(ground.y - from.position.y) > .8f ||
                Vector3.Dot(ground - from.position, across) < .72f ||
                Vector3.Dot(ground - from.position, along) < .7f ||
                NavMesh.Raycast(from.position, ground, out _, NavMesh.AllAreas) ||
                !team.LaneOpen(slot, ground, report)) continue;
            point = ground;
            return true;
        }
        return false;
    }

    public bool FindSearchPoint(Vector3 actor, Vector3 focus, Vector3 direction, int phase, int side, out Vector3 destination)
    {
        destination = actor;
        if (!NavMesh.SamplePosition(actor, out var from, 1.5f, NavMesh.AllAreas)) return false;
        float angle = phase == 0 ? 0f : ((phase + 1) / 2) * (phase % 2 == 0 ? -38f : 38f) * side;
        Vector3 point = focus + Quaternion.Euler(0f, angle, 0f) * direction * (phase == 0 ? 0f : 2.4f);
        point.y = from.position.y;
        if (!NavMesh.SamplePosition(point, out var target, 1.4f, NavMesh.AllAreas)) return false;
        destination = target.position;
        return Reachable(from.position, destination, 12f, out _);
    }

    private static bool TryGround(Vector3 desired, out Vector3 result)
    {
        bool found = NavMesh.SamplePosition(desired, out var floor, 0.55f, NavMesh.AllAreas);
        result = floor.position;
        return found;
    }

    private static bool Blocked(Vector3 ground, Vector3 threat) =>
        Physics.Linecast(ground + Vector3.up * EyeHeight, threat, Mask, QueryTriggerInteraction.Ignore);

    private bool Reachable(Vector3 start, Vector3 end, float maxDistance, out float length)
    {
        length = 0f;
        if (!NavMesh.CalculatePath(start, end, NavMesh.AllAreas, route) || route.status != NavMeshPathStatus.PathComplete)
            return false;
        int count = route.GetCornersNonAlloc(corners);
        if (count < 1 || count == corners.Length) return false;
        for (int i = 1; i < count; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
        return length <= maxDistance;
    }

    public static Vector3 Flat(Vector3 value) => new Vector3(value.x, 0f, value.z);
}
