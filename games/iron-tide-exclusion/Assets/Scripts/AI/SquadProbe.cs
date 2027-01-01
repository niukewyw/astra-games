#if UNITY_EDITOR || TIDE_QA
using System.Collections;
using UnityEngine;

// Independent of the mission's wave trigger. Uses its real factory, live agents and unmodified player health.
internal sealed class SquadProbe
{
    private readonly Vector3[] west =
    {
        new Vector3(-15.3f, 1, -10.9f), new Vector3(-11f, 1, -9.4f), new Vector3(-9.4f, 1, -11.5f),
        new Vector3(-16f, 1, -8.6f), new Vector3(-12.7f, 1, -11.6f), new Vector3(-10.2f, 1, -7.9f)
    };
    private readonly Vector3[] east =
    {
        new Vector3(8, 1, -4.8f), new Vector3(12.2f, 1, -4.3f), new Vector3(15.5f, 1, -5.2f),
        new Vector3(6, 1, -5.1f), new Vector3(10, 1, -2.7f), new Vector3(15, 1, -1.9f)
    };
    private readonly Vector3 rally = new Vector3(-3.3f, 1, -8.3f);

    private sealed class Observer
    {
        public EnemyAI actor;
        public NavMeshMovementAgent motion;
        public Vector3 last;
        public float travel, warningAt = -1;
        public bool firing;
    }

    private CombatEncounter encounter;
    private PlayerController player;
    private Observer[] observers;
    private bool rejectedUnsafe, rejectedRepeat, rejectedCap, exclusive = true, safe = true, rebound;
    private int elite, roles, grouped, independent, mobile, fires;
    private float minWarning = float.PositiveInfinity;
    private readonly bool requireOrder = System.Array.Exists(System.Environment.GetCommandLineArgs(),
        option => option == "-supportcheck");

    private static bool RosterMatches(CombatEncounter group,EnemyAI[] actors)
    {
        int alive=0;
        foreach(var actor in actors)
        {
            if(!actor || actor.State==EnemyState.Dead)continue;
            ++alive;
            int matches=0;
            for(int i=0;i<group.ActorCount;++i)if(actor==group.ActorAt(i))++matches;
            if(matches!=1)return false;
        }
        return alive==group.AliveCount;
    }

    public IEnumerator Run(PlayerController target)
    {
        player = target;
        encounter = Object.FindAnyObjectByType<CombatEncounter>();
        if (!encounter || encounter.AliveCount != 6 || encounter.WavesDeployed != 0 || !player ||
            player.ProbeInput != null || !player.enabled || player.CurrentHealth != 100)
        { End("setup"); yield break; }
        player.ProbeInput = Idle;
        yield return null;
        var invalid = new[] { new Vector3(-1, 1, -11), new Vector3(-3, 1, -10), new Vector3(-2, 1, -8) };
        rejectedUnsafe = !encounter.TryDeploy("unsafe", SquadFormation.Escort, invalid, rally) &&
            encounter.LastDeployFailure == "insufficient_safe_positions" && encounter.AliveCount == 6;
        if (!rejectedUnsafe || !encounter.TryDeploy("west", SquadFormation.Crossfire, west, rally, true))
        { End("west"); yield break; }
        rejectedRepeat = !encounter.TryDeploy("west", SquadFormation.Crossfire, west, rally) &&
            encounter.LastDeployFailure == "duplicate" && encounter.AliveCount == 9;
        if (!rejectedRepeat || !encounter.TryDeploy("east", SquadFormation.Escort, east, rally))
        { End("east"); yield break; }
        rejectedCap = !encounter.TryDeploy("overflow", SquadFormation.Escort, east, rally) &&
            encounter.LastDeployFailure == "capacity" && encounter.AliveCount == 12;

        var actors = Object.FindObjectsByType<EnemyAI>();
        if (!RosterMatches(encounter,actors) || encounter.ActorCount!=12)
        { End("actor_index"); yield break; }
        observers = new Observer[actors.Length];
        for (int i = 0; i < actors.Length; ++i)
        {
            var actor = actors[i];
            var motion = actor.GetComponent<NavMeshMovementAgent>();
            if (!motion || !motion.IsUsingNavMesh || !actor.isActiveAndEnabled) { End("navigation"); yield break; }
            observers[i] = new Observer { actor = actor, motion = motion, last = actor.transform.position };
            if (actor.Role == SentinelRole.Independent) independent++;
            else { grouped++; roles |= 1 << (int)actor.Role; }
            if (actor.IsElite && actor.Role == SentinelRole.Support && actor.MaxHealth > SentinelTuning.For(actor.Type).Health) elite++;
        }
        if (!rejectedCap || independent != 6 || grouped != 6 || roles != 126 || elite != 1)
        { End("roster"); yield break; }

        var surface = RuntimeNavMeshBuilder.Instance;
        if (!surface) { End("surface"); yield break; }
        int before = surface.BuildCount;
        surface.Rebuild();
        rebound = surface.LastBuildSucceeded && surface.BuildCount == before + 1 && surface.LastRebindCount == actors.Length;
        if (!rebound) { End("rebind"); yield break; }

        double start = Time.realtimeSinceStartupAsDouble;
        while (Time.realtimeSinceStartupAsDouble - start < 12 && !MissionDirector.IsGameOver)
        {
            if (!Sample()) { End("binding"); yield break; }
            if (encounter.ReinforcementHits > 0 && fires >= 3 && mobile >= 3 && encounter.ReportsReceived > 0 &&
                encounter.FlankMoves > 0 && encounter.SupportShots > 0 && encounter.EscortMoves > 0 &&
                (!requireOrder || encounter.VerifiedSupport > 0)) break;
            yield return null;
        }
        bool valid = safe && exclusive && player.CurrentHealth > 0 && player.CurrentHealth < 100 && !player.IsDeadForTest &&
            player.ProtectionSeconds <= 0 && mobile >= 3 && fires >= 3 && fires == encounter.ReinforcementShots &&
            encounter.ReinforcementHits > 0 && encounter.RadioReports > 0 && encounter.ReportsReceived > 0 &&
            encounter.SupportShots > 0 && encounter.FlankMoves > 0 && encounter.EscortMoves > 0;
        if (valid && requireOrder && encounter.VerifiedSupport == 0) { End("directed_support"); yield break; }
        End(valid ? null : "challenge");
    }

    private bool Sample()
    {
        int winding = 0;
        mobile = 0;
        foreach (var item in observers)
        {
            var actor = item.actor;
            if (!actor || !actor.isActiveAndEnabled || !item.motion.IsUsingNavMesh || item.motion.FailedPaths != 0)
                return false;
            if (actor.Role == SentinelRole.Independent) continue;
            item.travel += Vector3.Distance(item.last, actor.transform.position);
            item.last = actor.transform.position;
            if (item.travel >= .5f) mobile++;
            if (actor.InvestigatingReport && (actor.IsWindingUp || actor.HasLineOfSight)) safe = false;
            if (actor.IsWindingUp)
            {
                winding++;
                if (item.warningAt < 0) item.warningAt = Time.time;
                if (!actor.HasLineOfSight) safe = false;
            }
            if (!item.firing && actor.FireFlashRemaining > 0)
            {
                fires++;
                float duration = Time.time - item.warningAt;
                minWarning = Mathf.Min(minWarning, duration);
                if (!actor.HasLineOfSight || item.warningAt < 0 ||
                    duration < SentinelTuning.For(actor.Type).WindupSeconds - .035f) safe = false;
            }
            item.firing = actor.FireFlashRemaining > 0;
            if (!actor.IsWindingUp) item.warningAt = -1;
        }
        if (winding > 1) exclusive = false;
        return true;
    }

    private static OperatorInput Idle() => default;

    private void End(string reason)
    {
        if (player && player.ProbeInput == Idle) player.ProbeInput = null;
        if (encounter) encounter.ReportCover();
        string marker = reason == null ? "SQUADPROBE_PASS" : "SQUADPROBE_FAIL";
        if (reason != null) Debug.Log($"SQUAD_STOP stage={reason} deployment={encounter?.LastDeployFailure}");
        float warningMs = float.IsInfinity(minWarning) ? 0 : minWarning * 1000;
        Debug.Log($"{marker} unsafeRejected={rejectedUnsafe} duplicateRejected={rejectedRepeat} capRejected={rejectedCap} " +
            $"exclusive={exclusive} safe={safe} rebound={rebound} actors={encounter?.AliveCount} waves={encounter?.WavesDeployed} " +
            $"orderRequired={requireOrder} independent={independent} grouped={grouped} elite={elite} mobile={mobile} reports={encounter?.RadioReports} " +
            $"received={encounter?.ReportsReceived} escort={encounter?.EscortMoves} flanks={encounter?.FlankMoves} " +
            $"support={encounter?.SupportShots} blocked={encounter?.BlockedShots} shots={fires} hits={encounter?.ReinforcementHits} " +
            System.FormattableString.Invariant($"hp={player?.CurrentHealth ?? 0:F0} minWarningMs={warningMs:F2}"));
        Application.Quit(reason == null ? 0 : 14);
    }
}
#endif
