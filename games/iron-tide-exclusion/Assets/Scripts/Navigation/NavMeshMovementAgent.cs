using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public sealed class NavMeshMovementAgent : MonoBehaviour, IEnemyMovementAgent
{
    // Actor pivots are one metre above ground, independent of the visual child.
    public const float PivotHeight = 1.05f;
    private const float RetryInterval = 0.5f;
    private const float RepathInterval = 0.2f;
    private const float StopRadius = 0.36f;
    private NavMeshAgent agent;
    private SteeringMovementAgent fallback;
    private float retryAt, repathAt, progressAt;
    private int recoveries;
    private Vector3 progressOrigin, goal, lastPathTarget;
    private float requestedSpeed;
    private bool moving, hasPathTarget;
    private readonly PassageYield passage = new PassageYield();
    private bool yielding;
    private float yieldUntil, nextPassageCheck;
    private Vector3 shoulder, savedGoal;
    private enum YieldEnd { Stop, Retarget, Expired, Near, LostPath, Reset, Rebuild }

#if UNITY_EDITOR || TIDE_QA
    internal struct YieldCounters
    {
        public int plans, displaced, stopped, retargeted, expired, near, lostPath, reset, rebuilt;
    }

    private YieldCounters yields;
    private bool displaced;
    private Vector3 yieldFrom;
    internal YieldCounters PassageCounters => yields;
    internal bool AwaitingDisplacement => yielding && !displaced;
    internal bool TakingDetour => yielding;
    internal Vector3 RequestedGoal => goal;
    internal bool HasMoveOrderForProbe => moving && requestedSpeed > 0f;

    private void ObserveDisplacement()
    {
        if (displaced) return;
        Vector3 direction = shoulder + Vector3.up * PivotHeight - yieldFrom;
        if (Vector3.Dot(transform.position - yieldFrom, direction.normalized) < .6f) return;
        displaced = true;
        yields.displaced++;
    }
#endif

    public int RecoveryCount => recoveries + (fallback == null ? 0 : fallback.RecoveryCount);
    public int RebindCount { get; private set; }
    public int FailedPaths { get; private set; }
    public bool IsUsingNavMesh => agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh;
    public Vector3 TravelDirection => IsUsingNavMesh ? agent.desiredVelocity : fallback.TravelDirection;

    private void Awake()
    {
        fallback = GetComponent<SteeringMovementAgent>();
        if (fallback == null) fallback = gameObject.AddComponent<SteeringMovementAgent>();
        agent = GetComponent<NavMeshAgent>();
    }

    private void OnEnable() => TryBind();

    private void OnDisable()
    {
        Stop();
        DetachForRebuild();
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || IsUsingNavMesh || Time.time < retryAt) return;
        if (TryBind()) ResumeDestination();
    }

    internal void DetachForRebuild()
    {
        EndPassage(YieldEnd.Rebuild);
        if (agent != null && agent.enabled) agent.enabled = false;
        hasPathTarget = false;
    }

    internal bool RebindAfterRebuild()
    {
        if (!isActiveAndEnabled || !TryBind()) return false;
        RebindCount++;
        ResumeDestination();
        return true;
    }

    private bool TryBind()
    {
        retryAt = Time.time + RetryInterval;
        if (IsUsingNavMesh) return true;
        DetachForRebuild();
        var feet = transform.position - Vector3.up * PivotHeight;
        if (!NavMesh.SamplePosition(feet, out var hit, 1.25f, NavMesh.AllAreas)) return false;
        var pivot = hit.position + Vector3.up * PivotHeight;
        if (Physics.Linecast(transform.position, pivot, RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore))
            return false;

        // Do not create an enabled NavMeshAgent in a scene without walkable geometry.
        transform.position = pivot;
        if (agent == null)
        {
            agent = gameObject.AddComponent<NavMeshAgent>();
            agent.angularSpeed = 480f;
            agent.acceleration = 22f;
            agent.radius = RuntimeNavMeshBuilder.Radius;
            agent.height = RuntimeNavMeshBuilder.Height;
            agent.baseOffset = PivotHeight;
            agent.stoppingDistance = StopRadius;
            agent.autoBraking = true;
            agent.updateRotation = false;
        }
        agent.enabled = true;
        if (!agent.isOnNavMesh && !agent.Warp(hit.position))
        {
            agent.enabled = false;
            return false;
        }
        ResetProgress();
        return IsUsingNavMesh;
    }

    public void Stop()
    {
        if (moving && IsUsingNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        EndPassage(YieldEnd.Stop);
        moving = hasPathTarget = false;
        repathAt = 0f;
        fallback?.Stop();
    }

    public void Move(Transform actor, Vector3 destination, float speed, float deltaTime)
    {
        if (!isActiveAndEnabled || actor == null || deltaTime <= 0f) return;
        Vector3 toGoal = destination - actor.position;
        toGoal.y = 0f;
        if (speed <= 0f || toGoal.sqrMagnitude <= StopRadius * StopRadius) { Stop(); return; }
        if (!moving) ResetProgress();
        moving = true;
        goal = destination;
        requestedSpeed = speed;
        if (!IsUsingNavMesh)
        {
            if (agent != null && agent.enabled) DetachForRebuild();
            fallback.Move(actor, destination, speed, deltaTime);
            return;
        }

        agent.speed = speed;
        if (yielding) UpdatePassage();
        if (!yielding && Time.time >= repathAt && (!hasPathTarget || (lastPathTarget - goal).sqrMagnitude >= 0.16f ||
            (!agent.pathPending && (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete))))
            ResumeDestination();

        if ((actor.position - progressOrigin).sqrMagnitude > 0.04f) ResetProgress();
        else if (Time.time - progressAt > 1.2f && !agent.pathPending && agent.remainingDistance > StopRadius + 0.15f)
        {
            recoveries++;
            EndPassage(YieldEnd.Reset);
            hasPathTarget = false;
            ResetProgress();
            agent.ResetPath();
        }
        else if (!yielding && hasPathTarget && Time.time - progressAt >= .42f &&
            Time.time >= nextPassageCheck && !agent.pathPending && agent.hasPath && agent.remainingDistance > .76f)
        {
            nextPassageCheck = Time.time + .3f;
            if (!passage.TryPlan(agent, goal, out shoulder) || !agent.SetDestination(shoulder)) return;
            savedGoal = goal;
            yielding = true;
            yieldUntil = Time.time + 1.12f;
            nextPassageCheck = Time.time + 1.72f;
#if UNITY_EDITOR || TIDE_QA
            yieldFrom = actor.position;
            displaced = false;
            yields.plans++;
#endif
        }
    }

    private void UpdatePassage()
    {
#if UNITY_EDITOR || TIDE_QA
        ObserveDisplacement();
#endif
        var feet = transform.position - Vector3.up * PivotHeight;
        if (Time.time >= yieldUntil) EndPassage(YieldEnd.Expired);
        else if ((savedGoal - goal).sqrMagnitude >= 4f) EndPassage(YieldEnd.Retarget);
        else if ((shoulder - feet).sqrMagnitude <= .25f) EndPassage(YieldEnd.Near);
        else if (!agent.pathPending && (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete))
            EndPassage(YieldEnd.LostPath);
        else return;
        // Restore the latest caller intent. Stop, death and rebuild cancel the detour immediately.
        hasPathTarget = false;
        repathAt = 0f;
    }

    private void EndPassage(YieldEnd reason)
    {
        if (!yielding) return;
#if UNITY_EDITOR || TIDE_QA
        // Stop() can run instead of Move() on the frame a new sighting arrives.
        ObserveDisplacement();
        if (!displaced)
        {
            switch (reason)
            {
                case YieldEnd.Stop: yields.stopped++; break;
                case YieldEnd.Retarget: yields.retargeted++; break;
                case YieldEnd.Expired: yields.expired++; break;
                case YieldEnd.Near: yields.near++; break;
                case YieldEnd.LostPath: yields.lostPath++; break;
                case YieldEnd.Reset: yields.reset++; break;
                case YieldEnd.Rebuild: yields.rebuilt++; break;
            }
        }
#endif
        yielding = false;
    }

    private void ResumeDestination()
    {
        if (!moving || !IsUsingNavMesh) return;
        repathAt = Time.time + RepathInterval;
        if (!NavMesh.SamplePosition(goal, out var sample, 2f, NavMesh.AllAreas) || !agent.SetDestination(sample.position))
        {
            FailedPaths++;
            hasPathTarget = false;
            agent.ResetPath();
            repathAt = Time.time + RetryInterval;
            return;
        }
        agent.speed = requestedSpeed;
        agent.isStopped = false;
        lastPathTarget = goal;
        hasPathTarget = true;
    }

    private void ResetProgress()
    {
        progressAt = Time.time;
        progressOrigin = transform.position;
    }
}
