using UnityEngine;

// Used only while an actor cannot bind to the navigation surface. Never step through walls or voids.
public sealed class SteeringMovementAgent : MonoBehaviour, IEnemyMovementAgent
{
    private float blockedSince = -1f;
    private float side = 1f;
    public int RecoveryCount { get; private set; }
    public Vector3 TravelDirection { get; private set; }

    public void Stop()
    {
        blockedSince = -1f;
        TravelDirection = Vector3.zero;
    }

    public void Move(Transform actor, Vector3 destination, float speed, float deltaTime)
    {
        Vector3 forward = destination - actor.position;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.04f || speed <= 0f || deltaTime <= 0f) { Stop(); return; }
        float step = Mathf.Min(0.22f, Mathf.Min(speed * deltaTime, forward.magnitude));
        forward.Normalize();
        if (TryStep(actor, forward, step) || TryStep(actor, Quaternion.Euler(0f, side * 58f, 0f) * forward, step))
        {
            blockedSince = -1f;
            return;
        }

        TravelDirection = Vector3.zero;
        if (blockedSince < 0f) blockedSince = Time.time;
        if (Time.time - blockedSince < 0.65f) return;
        side *= -1f;
        blockedSince = Time.time;
        RecoveryCount++;
    }

    private bool TryStep(Transform actor, Vector3 direction, float distance)
    {
        const int mask = RuntimeNavMeshBuilder.GeometryMask;
        const float radius = RuntimeNavMeshBuilder.Radius;
        Vector3 feet = actor.position - Vector3.up * NavMeshMovementAgent.PivotHeight;
        if (Physics.CapsuleCast(feet + Vector3.up * (radius + 0.1f),
            feet + Vector3.up * (RuntimeNavMeshBuilder.Height - radius),
            radius, direction, distance + 0.05f, mask, QueryTriggerInteraction.Ignore)) return false;
        Vector3 point = feet + direction * distance;
        if (!Physics.Raycast(point + Vector3.up * 0.36f, Vector3.down, out var floor, 0.75f, mask,
            QueryTriggerInteraction.Ignore) || floor.normal.y < 0.65f) return false;
        actor.position = floor.point + Vector3.up * NavMeshMovementAgent.PivotHeight;
        TravelDirection = direction;
        return true;
    }
}
