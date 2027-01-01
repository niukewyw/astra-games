#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections;
using UnityEngine;

// Controlled encounters on the shipped station. No direct state changes, injected AI attacks or damage calls.
// Only the player pose, bystander placement and test stimuli are scripted; the subject runs its regular Update.
public sealed class RuntimeTacticsProbe : MonoBehaviour
{
    private PlayerController player;
    private WeaponSystem weapon;
    private EnemyAI listener, scout, guardian, subject;
    private readonly Vector3 hidden = new Vector3(3f, -0.08f, -1.5f);
    private readonly Vector3 firingLane = new Vector3(-6f, -0.08f, -10.5f);
    private bool hearing, tracked, search, forgotten, blocked, friendly, lost, warning;
    private bool fired, cadence, flank, cover, peek, death;
    private float warningSeconds, cadenceSeconds, reactionSeconds;
    private int hits, verifiedImpacts;

    private IEnumerator Start()
    {
        var actors = PatrolFixtures.All();
        player = FindAnyObjectByType<PlayerController>();
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-squadprobe") >= 0)
        {
            yield return new SquadProbe().Run(player);
            yield break;
        }
        weapon = FindAnyObjectByType<WeaponSystem>();
        scout = Array.Find(actors, a => a.Type == EnemyType.Scout && a.Archetype == DroneRole.Patrol);
        listener = Array.Find(actors, a => PatrolFixtures.Rifle(a,EnemyType.Scout) && a != scout);
        guardian = Array.Find(actors, a => a.Type == EnemyType.Guardian);
        if (!PatrolFixtures.Station(actors) || player == null || player.PlayerCamera == null || weapon == null ||
            listener == null || scout == null || guardian == null || RuntimeNavMeshBuilder.Instance == null ||
            !RuntimeNavMeshBuilder.Instance.IsBuilt || Array.Exists(actors, a => !a.GetComponent<NavMeshMovementAgent>()))
        {
            Fail("setup");
            yield break;
        }
        // Bystanders retain their physical hitboxes but cannot interfere with independent encounters.
        for (int i = 0; i < actors.Length; i++)
            PositionActor(actors[i], new Vector3(15f, 1f, -4f + i * 2.5f), Vector3.left, false);
        player.enabled = false;
        weapon.enabled = false;
        player.ClearDeploymentProtectionForTest();
        PositionPlayer(hidden, Vector3.left);
        yield return new WaitForSeconds(0.85f);

        yield return HearingAndSearch();
        if (!hearing || !tracked || !search || !forgotten) { Fail("hearing"); yield break; }
        yield return InterruptedAttack();
        if (!blocked || !friendly || !lost) { Fail("interruption"); yield break; }
        yield return LiveFire();
        if (!warning || !fired || !cadence || !flank || !death) { Fail("firefight"); yield break; }
        yield return CoverAndPeek();
        if (!cover || !peek) { Fail("cover"); yield break; }

        Debug.Log("TACTICSPROBE_PASS setup=True " + Results());
        Application.Quit(0);
    }

    private IEnumerator HearingAndSearch()
    {
        subject = listener;
        var origin = new Vector3(-6f, 1f, -4.8f);
        var clue = new Vector3(-6f, 0.1f, -1.2f);
        PositionActor(listener, origin, Vector3.forward, true);
        float health = player.CurrentHealth;
        NoiseSystem.Emit(clue, 9f, 0.85f, player.gameObject);
        hearing = listener.State == EnemyState.Investigate && !listener.HasLineOfSight &&
                  (listener.AimPoint - clue).sqrMagnitude < 0.001f;
        float end = Time.time + SentinelAwareness.MemorySeconds + 0.6f;
        bool swept = false;
        while (Time.time < end)
        {
            if (listener.HasLineOfSight || listener.IsWindingUp || player.CurrentHealth != health) yield break;
            if (listener.State == EnemyState.Investigate && listener.transform.position.z > origin.z + 1.2f) tracked = true;
            if (listener.State == EnemyState.Search)
            {
                search = true;
                if (Mathf.Abs(listener.transform.position.x - clue.x) > 0.55f) swept = true;
            }
            if (search && swept && listener.State == EnemyState.Patrol) { forgotten = true; break; }
            yield return null;
        }
        Debug.Log($"TACTICS_SOUND heard={hearing} tracked={tracked} search={search} fan={swept} forgotten={forgotten}");
        PositionActor(listener, new Vector3(15f, 1f, 5f), Vector3.left, false);
    }

    private IEnumerator InterruptedAttack()
    {
        subject = scout;
        PositionPlayer(firingLane, Vector3.forward);
        PositionActor(scout, new Vector3(-6f, 1f, -3f), Vector3.back, true);
        float start = Time.time, hp = player.CurrentHealth, allyHealth = listener.CurrentHealth;
        while (!scout.IsWindingUp && Time.time - start < 2f) yield return null;
        reactionSeconds = Time.time - start;
        if (!scout.IsWindingUp || scout.State != EnemyState.Combat || !scout.HasLineOfSight ||
            reactionSeconds < 0.18f || hp != player.CurrentHealth) yield break;

        // Move an actual friendly capsule between the two parties during the warning.
        Vector3 seen = scout.AimPoint;
        Vector3 middle = Vector3.Lerp(scout.transform.position, seen, 0.5f);
        middle.y = 1f;
        PositionActor(listener, middle, Vector3.right, false);
        float until = Time.time + 0.72f;
        while (Time.time < until)
        {
            if (scout.FireFlashRemaining > 0f) yield break;
            yield return null;
        }
        blocked = !scout.HasLineOfSight && !scout.IsWindingUp;
        friendly = hp == player.CurrentHealth && listener.CurrentHealth == allyHealth;
        PositionPlayer(hidden, Vector3.left);
        PositionActor(listener, new Vector3(15f, 1f, 5f), Vector3.left, false);
        until = Time.time + SentinelAwareness.PursuitSeconds + 0.6f;
        while (Time.time < until)
        {
            if (scout.HasLineOfSight || scout.IsWindingUp || player.CurrentHealth != hp ||
                (scout.AimPoint - seen).sqrMagnitude > 0.1f) yield break;
            if (scout.State == EnemyState.Search) { lost = true; break; }
            yield return null;
        }
        Debug.Log($"TACTICS_BLOCK blocked={blocked} friendly={friendly} lost={lost} reactionMs={reactionSeconds * 1000f:F1}");
    }

    private IEnumerator LiveFire()
    {
        PositionPlayer(firingLane, Vector3.forward);
        PositionActor(scout, new Vector3(-6f, 1f, -3f), Vector3.back, true);
        var profile = SentinelTuning.For(EnemyType.Scout);
        float hp = player.CurrentHealth, warningAt = -1f, first = -1f, peak = 0f, firstX = 0f;
        float end = Time.time + 6f;
        bool plannedFlank = false;
        while (Time.time < end && hits < 2)
        {
            if (scout.IsWindingUp)
            {
                if (warningAt < 0f) warningAt = Time.time;
                if (scout.AttackWindup01 < peak || !scout.HasLineOfSight || scout.State != EnemyState.Combat) yield break;
                peak = scout.AttackWindup01;
            }
            if (hp != player.CurrentHealth)
            {
                if (warningAt < 0f || scout.FireFlashRemaining <= 0f ||
                    !Mathf.Approximately(hp - player.CurrentHealth, profile.Damage)) yield break;
                float elapsed = Time.time - warningAt;
                if (elapsed < profile.WindupSeconds - 0.035f || peak < 0.7f) yield break;
                hits++;
                if (hits == 1)
                {
                    warningSeconds = elapsed;
                    first = Time.time;
                    firstX = scout.transform.position.x;
                    warning = true;
                }
                else
                {
                    fired = true;
                    cadenceSeconds = Time.time - first;
                    cadence = cadenceSeconds >= profile.ShotInterval - 0.035f;
                }
                hp = player.CurrentHealth;
                warningAt = -1f;
                peak = 0f;
            }
            if (hits == 1 && scout.FlankingForProbe) plannedFlank = true;
            if (plannedFlank && Mathf.Abs(scout.transform.position.x - firstX) > 0.85f) flank = true;
            yield return null;
        }
        Debug.Log($"TACTICS_FIRE hits={hits} flank={flank} warningMs={warningSeconds * 1000f:F1} cadenceMs={cadenceSeconds * 1000f:F1}");
        if (!fired) yield break;

        // Return fire through the weapon's live camera ray and hitbox. The agent must not revive after noise.
        int ammo = weapon.MagazineAmmo;
        if (!FirePlayerWeapon(1) || scout.CurrentHealth >= scout.MaxHealth || scout.HitFlashRemaining <= 0f ||
            scout.State == EnemyState.Dead) yield break;
        yield return new WaitForSeconds(0.17f);
        if (!FirePlayerWeapon(2) || verifiedImpacts != 2 || weapon.MagazineAmmo != ammo - 2) yield break;
        Vector3 fallen = scout.transform.position;
        NoiseSystem.Emit(fallen, 12f, 1f, player.gameObject);
        yield return new WaitForSeconds(0.28f);
        death = scout.State == EnemyState.Dead && scout.CurrentHealth == 0f && scout.DeathElapsed >= 0.25f &&
            !scout.IsWindingUp && !scout.HasLineOfSight && !scout.GetComponent<Collider>().enabled &&
            !scout.GetComponent<NavMeshMovementAgent>().IsUsingNavMesh &&
            (scout.transform.position - fallen).sqrMagnitude < 0.01f;
    }

    private IEnumerator CoverAndPeek()
    {
        subject = guardian;
        // Stand at the northern lip of the actual west barricade and shoot across its open edge.
        var barrier = GameObject.Find("WestCover")?.GetComponent<BoxCollider>();
        if (barrier == null) yield break;
        var bounds = barrier.bounds;
        Vector3 start = new Vector3(bounds.min.x - 0.72f, 1f, bounds.max.z + 0.85f);
        PositionPlayer(new Vector3(bounds.max.x + 6f, -0.08f, start.z), Vector3.left);
        PositionActor(guardian, start, Vector3.right, true);
        float hp = player.CurrentHealth, end = Time.time + 6f;
        bool advanced = false;
        while (Time.time < end)
        {
            bool actualHit = hp - player.CurrentHealth >= SentinelTuning.For(EnemyType.Guardian).Damage;
            Vector3 eye = guardian.transform.position + Vector3.up * EnemyAI.EyeOffset;
            bool occluded = Physics.Linecast(eye, player.PlayerCamera.transform.position,
                RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore);
            if (actualHit && guardian.ShelteredForProbe && occluded && !guardian.HasLineOfSight) cover = true;
            if (cover && guardian.PeekingForProbe) advanced = true;
            if (advanced && !occluded && guardian.HasLineOfSight && guardian.IsWindingUp) { peek = true; break; }
            yield return null;
        }
        Debug.Log($"TACTICS_COVER hidden={cover} movedOut={advanced} reacquired={peek} position={guardian.transform.position}");
    }

    private bool FirePlayerWeapon(int number)
    {
        // Use opposite sides of the real capsule so a cached first hit cannot pass
        // the lethal comparison. Collect the expected first physical hit before fire.
        var lens = player.PlayerCamera;
        var center = scout.transform.position + Vector3.up * .12f;
        var right = Vector3.Cross(Vector3.up, center - lens.transform.position).normalized;
        lens.transform.LookAt(center + right * (number == 1 ? -.12f : .12f));
        Physics.SyncTransforms();
        var ray = lens.ViewportPointToRay(new Vector3(.5f,.5f,0));
        if (!ShotTrace.Cast(ray, weapon.Profile.reach, out var expected) ||
            expected.collider.GetComponentInParent<EnemyAI>() != scout) return false;
        int kills = 0, previousHits = weapon.Hits;
        bool readyAtDeath = false;
        void CheckDeath()
        {
            ++kills;
            readyAtDeath = scout.LastImpactPoint == expected.point && scout.LastImpactDirection == ray.direction;
        }
        scout.Killed += CheckDeath;
        try
        {
            if (weapon.FireForTest() != 1 || weapon.Hits != previousHits + 1) return false;
        }
        finally { scout.Killed -= CheckDeath; }
        float pointError = Vector3.Distance(scout.LastImpactPoint, expected.point);
        float directionError = Vector3.Distance(scout.LastImpactDirection, ray.direction);
        float side = Vector3.Dot(scout.LastImpactPoint - center, right);
        bool valid = pointError <= .001f && directionError <= .0001f &&
            (number == 1 ? side < -.055f && kills == 0 : side > .055f && kills == 1 && readyAtDeath);
        Debug.Log(FormattableString.Invariant($"TACTICS_IMPACT shot={number} actor={scout.name} sideM={side:F4} pointErrorMm={pointError * 1000f:F4} directionError={directionError:F6} killed={kills} readyAtDeath={readyAtDeath} valid={valid}"));
        if (valid) ++verifiedImpacts;
        return valid;
    }

    private void PositionPlayer(Vector3 position, Vector3 forward)
    {
        player.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
        player.PlayerCamera.transform.localRotation = Quaternion.identity;
        Physics.SyncTransforms();
    }

    private static void PositionActor(EnemyAI actor, Vector3 position, Vector3 forward, bool active)
    {
        var movement = actor.GetComponent<NavMeshMovementAgent>();
        actor.enabled = false;
        movement.enabled = false;
        actor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
        movement.enabled = active;
        actor.enabled = active;
        Physics.SyncTransforms();
    }

    private string Results() =>
        $"hearing={hearing} tracked={tracked} search={search} forgotten={forgotten} blocked={blocked} " +
        $"friendly={friendly} lost={lost} warning={warning} fired={fired} cadence={cadence} flank={flank} " +
        $"cover={cover} peek={peek} death={death} hits={hits} verifiedImpacts={verifiedImpacts} reactionMs={reactionSeconds * 1000f:F1} " +
        $"warningMs={warningSeconds * 1000f:F1} cadenceMs={cadenceSeconds * 1000f:F1}";

    private void Fail(string phase)
    {
        Debug.Log($"TACTICSPROBE_FAIL stage={phase} {Results()} subject={subject?.name} state={subject?.State} " +
            $"position={subject?.transform.position} visible={subject?.HasLineOfSight} playerHP={player?.CurrentHealth}");
        Application.Quit(11);
    }
}
#endif
