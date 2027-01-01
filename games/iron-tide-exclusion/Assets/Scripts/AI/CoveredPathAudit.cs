#if UNITY_EDITOR || TIDE_QA
using UnityEngine;
using UnityEngine.AI;

// Count travel only after Unity resolved this specific destination. A previous
// pursuit can keep moving during the adapter's repath cooldown or a pending path.
internal struct CoveredPathAudit
{
    private NavMeshAgent native;
    private Vector3 destination, origin, direction;
    private int frame;
    private bool ended;
    internal int Samples { get; private set; }
    internal float Progress { get; private set; }
    internal float Began { get; private set; }
    internal bool Verified => Samples >= 2 && Progress >= .25f;

    internal void Begin(NavMeshAgent agent, Vector3 target, Vector3 axis)
    {
        this = default;
        native = agent;
        destination = target;
        direction = axis;
        frame = -1;
    }

    internal void Observe(Vector3 position, int tick, float now)
    {
        if (ended || tick == frame) return;
        bool complete = native && native.isActiveAndEnabled && native.isOnNavMesh && !native.isStopped &&
            !native.pathPending && native.hasPath && native.pathStatus == NavMeshPathStatus.PathComplete;
        Sample(position, complete ? native.destination : default, complete, tick, now);
    }

    internal void Sample(Vector3 position, Vector3 target, bool complete, int tick, float now)
    {
        if (ended || tick == frame) return;
        frame = tick;
        if (!complete || !((target - destination).sqrMagnitude <= .24f * .24f))
        {
            if (Samples != 0) ended = true;
            return;
        }
        if (++Samples == 1)
        {
            origin = position;
            Began = now;
        }
        Progress = Mathf.Max(0f, Vector3.Dot(position - origin, direction));
    }
}
#endif
