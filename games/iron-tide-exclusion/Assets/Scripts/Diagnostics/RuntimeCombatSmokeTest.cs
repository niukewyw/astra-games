#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// An isolated, repeatable exchange through the real player input and AI update paths.
[DefaultExecutionOrder(185)]
public sealed class RuntimeCombatSmokeTest : MonoBehaviour
{
    private string stage = "boot";
    private int errors, previousTarget;
    private float previousStep;
    private PlayerController player;
    private EnemyAI scout;
    private bool fire, setup, shot, damage, warning, locked, enemyAttack;

    private void OnEnable() => Application.logMessageReceived += OnLog;
    private void OnDisable() => Application.logMessageReceived -= OnLog;
    private void OnLog(string text, string trace, LogType type)
    {
        if (type is LogType.Error or LogType.Exception or LogType.Assert) ++errors;
    }

    private IEnumerator Start()
    {
        previousStep = Time.captureDeltaTime;
        previousTarget = Application.targetFrameRate;
        Time.captureDeltaTime = 1f / 60f;
        Application.targetFrameRate = -1;
        var trial = Exchange();
        bool ok = false;
        string reason = "runtime error";
        for (int frame = 0; frame < 900 && errors == 0; ++frame)
        {
            bool more;
            try { more = trial.MoveNext(); }
            catch (Exception ex) { reason = ex.ToString(); break; }
            if (!more) { ok = enemyAttack && errors == 0; break; }
            yield return null;
        }
        if (player) player.ProbeInput = null;
        Time.captureDeltaTime = previousStep;
        Application.targetFrameRate = previousTarget;
        string summary = $"setup={setup} shot={shot} damage={damage} enemyAttack={enemyAttack} " +
            $"warning={warning} locked={locked} stage={stage} errors={errors}";
        if (ok) Debug.Log("COMBATSMOKE_PASS " + summary);
        else Debug.LogError("COMBATSMOKE_FAIL " + summary + " reason=" + reason);
        Application.Quit(ok ? 0 : 4);
    }

    private IEnumerator Exchange()
    {
        stage = "isolate";
        var roster = PatrolFixtures.All();
        player = PlayerController.Instance;
        Require(PatrolFixtures.Station(roster) && player && player.PlayerCamera && player.Weapon &&
            player.ProbeInput == null, "requires station sweep");
        scout = Array.Find(roster, a => a.Archetype == DroneRole.Patrol && a.Type == EnemyType.Scout);
        Require(scout && scout.GetComponent<SentinelPose>().Bound, "no armed patrol");
        for (int i = 0; i < roster.Length; ++i)
        {
            var actor = roster[i];
            actor.enabled = false;
            actor.GetComponent<NavMeshMovementAgent>().enabled = false;
            actor.transform.position = new Vector3(15f, 1f, -4f + 2.5f * i);
        }

        // This lane is also used by the obstruction tests. Let protection expire in
        // simulation time. No direct Fire, forced hit or manual HP edits are used.
        player.ProbeInput = () => new OperatorInput(Vector2.zero, Vector2.zero,
            fire ? OperatorAction.Fire : OperatorAction.None);
        player.ReturnToFloor(new Vector3(-6f, .02f, -10.5f), 0, 3.4f);
        Physics.SyncTransforms();
        stage = "deploy";
        do { yield return null; } while (player.ProtectionSeconds > 0);
        scout.transform.SetPositionAndRotation(new Vector3(-6f, 1f, -3f), Quaternion.LookRotation(Vector3.back));
        scout.GetComponent<NavMeshMovementAgent>().enabled = true;
        scout.enabled = true;
        Physics.SyncTransforms();
        var gun = player.Weapon;
        var eye = player.PlayerCamera.transform;
        Require(Physics.Raycast(eye.position, eye.forward, out var hit, 10, PlayerController.QueryMask,
            QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<EnemyAI>() == scout,
            "target is outside the firing lane");
        setup = true;
        float before = scout.CurrentHealth, hp = player.CurrentHealth;
        int shots = gun.Shots, hits = gun.Hits, rounds = gun.MagazineAmmo;
        stage = "trigger";
        fire = true;
        float until = Time.time + .5f;
        while (gun.Shots == shots && Time.time < until) yield return null;
        fire = false;
        shot = gun.MagazineAmmo == rounds - 1 && gun.Shots == shots + 1;
        damage = gun.Hits == hits + 1 && scout.CurrentHealth < before && scout.CurrentHealth > 0;
        Require(shot && damage, "expected one hit to a surviving patrol");
        stage = "retaliate";
        until = Time.time + 6;
        while (player.CurrentHealth >= hp && Time.time < until)
        {
            if (scout.TryGetFireWarning(player.PlayerCamera, out var cue))
            {
                warning = true;
                locked |= cue.AimLocked;
            }
            yield return null;
        }
        Debug.Log($"COMBAT_EXCHANGE unit={scout.name} level={MissionSession.Difficulty} " +
            $"outgoing={before - scout.CurrentHealth:F2} incoming={hp - player.CurrentHealth:F2} " +
            $"impacts={scout.PlayerImpactsForProbe} misses={scout.MissedShotsForProbe}");
        enemyAttack = warning && locked && scout.PlayerImpactsForProbe == 1 &&
            scout.DamageEventsForProbe == 1 && scout.MissedShotsForProbe == 0 &&
            Mathf.Abs(hp - player.CurrentHealth - scout.TuningForProbe.Damage) < .01f &&
            gun.Shots == shots + 1;
        Require(enemyAttack, "no confirmed return shot from the selected patrol");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
