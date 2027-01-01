using UnityEngine;
using UnityEngine.AI;

// A decoy travels along a visible bearing. A heard clue may be around a corner,
// but must still yield reachable ground before it is sent to a movement agent.
internal static class PulseProjection
{
    private const int Geometry = RuntimeNavMeshBuilder.GeometryMask;
    private const float CueHeight = 1.2f;
    private const float Range = 10f;
    private const float MaxDrop = 3.5f;
    private const float MaxStep = .35f;

    public static Vector3 Project(Vector3 origin, Vector3 facing, float eyeHeight = 1.62f)
    {
        if (!Finite(origin) || !Finite(facing) || !float.IsFinite(eyeHeight) || eyeHeight <= 0) return origin;
        if (!Floor(origin + Vector3.up * MaxStep, MaxDrop + MaxStep, out var start)) return origin;
        var delta = new Vector3(facing.x, 0, facing.z);
        float distance = Mathf.Min(1, delta.magnitude) * Range;
        if (distance < .1f) return start;
        var heading = delta.normalized;
        // A standing operator may see over a parapet which blocks the crouched eye.
        var emitter = origin + Vector3.up * eyeHeight;
        if (Physics.SphereCast(emitter, .08f, heading, out var wall, distance, Geometry, QueryTriggerInteraction.Ignore))
            distance = Mathf.Max(0, wall.distance - .08f);

        NavMeshPath route = null;
        // Work backwards from the intended landing. Never accept the far side of
        // a thin wall, an isolated container roof or a point suspended over a drop.
        for (float along = distance; along > .2f; along -= .4f)
        {
            if (!Floor(emitter + heading * along, eyeHeight + MaxDrop, out var foot) ||
                foot.y > start.y + MaxStep || Vector3.Dot(foot - origin, heading) > distance + .05f ||
                Physics.Linecast(emitter, foot + Vector3.up * CueHeight, Geometry, QueryTriggerInteraction.Ignore))
                continue;
            if (!NavMesh.Raycast(start, foot, out _, NavMesh.AllAreas)) return foot;
            route ??= new NavMeshPath();
            if (Connected(start, foot, route)) return foot;
        }
        return start;
    }

    public static bool Investigation(Vector3 pivot, Vector3 clue, NavMeshPath route, out Vector3 goal)
    {
        goal = default;
        if (!Finite(clue) || !Finite(pivot) || route == null ||
            !NavMesh.SamplePosition(pivot - Vector3.up * NavMeshMovementAgent.PivotHeight,
                out var actor, .6f, NavMesh.AllAreas) ||
            !Floor(clue + Vector3.up * MaxStep, MaxDrop + MaxStep, out var target)) return false;
        // A horizontal ray can have zero length for stacked polygons. Never infer that
        // matching XZ coordinates on separate decks are connected.
        if ((Mathf.Abs(actor.position.y - target.y) > .85f ||
            NavMesh.Raycast(actor.position, target, out _, NavMesh.AllAreas)) &&
            !Connected(actor.position, target, route)) return false;
        goal = target;
        return true;
    }

    private static bool Floor(Vector3 top, float depth, out Vector3 foot)
    {
        foot = default;
        if (!Physics.Raycast(top, Vector3.down, out var solid, depth, Geometry, QueryTriggerInteraction.Ignore) ||
            solid.normal.y < .64f || !NavMesh.SamplePosition(solid.point, out var hit, .65f, NavMesh.AllAreas) ||
            Mathf.Abs(hit.position.y - solid.point.y) > .32f) return false;
        // A nearest-polygon query can move sideways. Check that the adjustment itself
        // does not jump through a wall or acquire a neighbour on the opposite side.
        var rise = Vector3.up * .32f;
        if (Physics.Linecast(solid.point + rise, hit.position + rise, Geometry, QueryTriggerInteraction.Ignore))
            return false;
        foot = hit.position;
        return true;
    }

    private static bool Connected(Vector3 from, Vector3 to, NavMeshPath path) =>
        NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;

    private static bool Finite(Vector3 point) =>
        float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);
}
