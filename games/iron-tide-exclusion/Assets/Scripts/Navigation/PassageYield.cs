using UnityEngine;
using UnityEngine.AI;

// A short, local sidestep after two moving bodies have stopped making progress.
// The agent's own path following, avoidance radius and collision settings remain active.
internal sealed class PassageYield
{
    private const float Body = 2f * RuntimeNavMeshBuilder.Radius;
    private readonly Collider[] contacts = new Collider[16];
    private readonly Vector3[] neighbours = new Vector3[16];

    // K-12 carries its only solid on its suspended thorax. Resolve the
    // owning actor, never a shared wave container or the moving joint.
    internal static Transform PassageRoot(Collider body)
    {
        if(body is CapsuleCollider && body.GetComponentInParent<EnemyAI>() is {Archetype:DroneRole.Ram} ram &&
           ram.MainHitVolume==body)return ram.transform;
        return body.transform;
    }

    public bool TryPlan(NavMeshAgent agent, Vector3 goal, out Vector3 point)
    {
        point = default;
        Vector3 pivot = agent.transform.position;
        Vector3 forward = Flat(agent.steeringTarget - pivot);
        if (forward.sqrMagnitude < .04f) forward = Flat(goal - pivot);
        if (forward.sqrMagnitude < .04f) return false;
        forward.Normalize();
        int hits = Physics.OverlapSphereNonAlloc(pivot, 3.1f, contacts, ~RuntimeNavMeshBuilder.GeometryMask,
            QueryTriggerInteraction.Ignore);
        int occupied = 0;
        bool giveWay = false;
        for (int i = 0; i < hits; i++)
        {
            var body = contacts[i];
            contacts[i] = null;
            var root=PassageRoot(body);
            if (root == agent.transform) continue;
            var delta = root.position - pivot;
            if (Mathf.Abs(delta.y) > 1.2f) continue;
            if (!root.TryGetComponent<NavMeshAgent>(out var other))
            {
                if (body is CharacterController) neighbours[occupied++] = Flat(delta);
                continue;
            }
            if (!other.isActiveAndEnabled || !other.isOnNavMesh) continue;
            delta = Flat(delta);
            neighbours[occupied++] = delta;
            if (giveWay || delta.sqrMagnitude > 2.89f ||
                Physics.Linecast(pivot, other.transform.position, RuntimeNavMeshBuilder.GeometryMask,
                    QueryTriggerInteraction.Ignore)) continue;
            Vector3 approaching = other.isStopped || !other.hasPath ? Vector3.zero :
                Flat(other.steeringTarget - other.transform.position).normalized;
            // All sentinels are spawned as siblings. This tie-break is local to a
            // crossing, and never makes Unity ignore a lower-priority collider.
            bool priority = agent.transform.GetSiblingIndex() < other.transform.GetSiblingIndex();
            giveWay = ShouldYield(forward, delta, approaching, priority);
        }
        return giveWay && hits < contacts.Length && TryShoulder(pivot - Vector3.up * agent.baseOffset,
            forward, neighbours, occupied, out point);
    }

    internal static bool ShouldYield(Vector3 forward, Vector3 separation, Vector3 theirForward, bool priority)
    {
        float ahead = Vector3.Dot(forward, separation);
        if (ahead < .08f || separation.sqrMagnitude - ahead * ahead > 1.21f) return false;
        // Give a stationary guard or the front of a queue room. In a head-on
        // meeting only one actor steps out, avoiding simultaneous reversals.
        bool opposed = Vector3.Dot(theirForward, separation) < -.08f;
        return !opposed || !priority;
    }

    internal static bool TryShoulder(Vector3 from, Vector3 forward, Vector3[] occupied, int count,
        out Vector3 point)
    {
        point = default;
        var side = Vector3.Cross(Vector3.up, forward);
        // Prefer stepping off the current line. Back up into a wider bay if
        // neither side is open. Never jump across the wall beside a corridor.
        for (int i = 0; i < 7; i++)
        {
            var lateral = (i & 1) == 0 ? side : -side;
            var offset = i < 2 ? lateral * 1.55f - forward * .36f :
                i < 4 ? lateral * 1.22f - forward * 1.14f :
                i < 6 ? lateral * .62f - forward * 1.58f : -forward * 1.7f;
            if (!NavMesh.SamplePosition(from + offset, out var hit, .46f, NavMesh.AllAreas) ||
                Mathf.Abs(hit.position.y - from.y) > .45f ||
                !ClearLeg(Flat(hit.position - from), occupied, count) ||
                NavMesh.Raycast(from, hit.position, out _, NavMesh.AllAreas) ||
                Physics.Linecast(from + Vector3.up, hit.position + Vector3.up,
                    RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore)) continue;
            point = hit.position;
            return true;
        }
        return false;
    }

    private static bool ClearLeg(Vector3 travel, Vector3[] occupied, int count)
    {
        float length = travel.sqrMagnitude;
        if (length < 1f) return false;
        for (int i = 0; i < count; i++)
        {
            var neighbour = occupied[i];
            float t = Mathf.Clamp01(Vector3.Dot(travel, neighbour) / length);
            // A contact already closer than two radii may move apart, never closer.
            float limit = Mathf.Min(Body * Body, neighbour.sqrMagnitude);
            if ((neighbour - travel * t).sqrMagnitude < limit - .001f ||
                (neighbour - travel).sqrMagnitude < 1.21f) return false;
        }
        return true;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
}
