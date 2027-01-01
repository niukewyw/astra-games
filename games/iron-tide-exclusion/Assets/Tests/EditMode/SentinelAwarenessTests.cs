using NUnit.Framework;
using UnityEngine;

// State tests use an explicit clock. They do not require a built player or a baked scene.
public sealed class SentinelAwarenessTests
{
    [Test]
    public void SightRayRespectsFacingRangeFriendsAndCrouchCover()
    {
        // Keep the probe clear of any station geometry in the current editor scene.
        var target = new GameObject("Visibility target");
        var obstruction = new GameObject("Visibility obstruction");
        try
        {
            Vector3 origin = new Vector3(0f, 100f, 0f);
            target.transform.position = origin + Vector3.forward * 6f;
            var player = target.AddComponent<PlayerController>();
            var body = target.AddComponent<CapsuleCollider>();
            body.center = Vector3.up * 0.9f;
            body.height = 1.8f;
            body.radius = 0.34f;
            Vector3 eye = origin + Vector3.up * 1.5f;
            Vector3 standing = target.transform.position + Vector3.up * 1.62f;
            Vector3 crouching = target.transform.position + Vector3.up * 0.97f;
            Physics.SyncTransforms();
            Assert.That(SentinelVision.CanSee(eye, Vector3.forward, standing, 8f, player), Is.True);
            Assert.That(SentinelVision.CanSee(eye, Vector3.back, standing, 8f, player), Is.False);
            Assert.That(SentinelVision.CanSee(eye, Vector3.forward, standing, 4f, player), Is.False);

            var block = obstruction.AddComponent<BoxCollider>();
            obstruction.transform.position = origin + Vector3.forward * 3f;
            block.size = new Vector3(2f, 2f, 0.25f);
            block.center = Vector3.up;
            Physics.SyncTransforms();
            Assert.That(SentinelVision.CanSee(eye, Vector3.forward, standing, 8f, player), Is.False);
            obstruction.layer = RuntimeNavMeshBuilder.GeometryLayer;
            block.size = new Vector3(2f, 1.36f, 0.25f);
            block.center = Vector3.up * 0.68f;
            Physics.SyncTransforms();
            Assert.That(SentinelVision.CanSee(eye, Vector3.forward, standing, 8f, player), Is.True);
            Assert.That(SentinelVision.CanSee(eye, Vector3.forward, crouching, 8f, player), Is.False);
            block.isTrigger = true;
            Physics.SyncTransforms();
            Assert.That(SentinelVision.CanSee(eye, Vector3.forward, crouching, 8f, player), Is.True);
        }
        finally
        {
            Object.DestroyImmediate(obstruction);
            Object.DestroyImmediate(target);
        }
    }

    [Test]
    public void ContactMustBeConfirmedAgainAfterLosingSight()
    {
        var contact = new SentinelAwareness();
        float delay = SentinelTuning.For(EnemyType.Guardian).ReactionSeconds;
        contact.Observe(Vector3.forward, 1f);
        Assert.That(contact.Recognition(1f, delay), Is.Zero);
        contact.Observe(Vector3.forward * 2f, 1.1f);
        Assert.That(contact.Recognition(1.4f, delay), Is.EqualTo(1f));
        contact.LoseSight();
        Assert.That(contact.Recognition(1.5f, delay), Is.Zero);
        contact.Observe(Vector3.right, 1.8f);
        Assert.That(contact.Recognition(1.8f, delay), Is.Zero);
    }

    [Test]
    public void PursuitStopsBeforeLastKnownPositionIsForgotten()
    {
        var contact = new SentinelAwareness();
        Assert.That(contact.Remembered(0f), Is.False);
        contact.Observe(Vector3.back, 2f);
        contact.LoseSight();
        Assert.That(contact.Pursuing(2.5f), Is.True);
        Assert.That(contact.Pursuing(2f + SentinelAwareness.PursuitSeconds + 0.01f), Is.False);
        Assert.That(contact.Remembered(5f), Is.True);
        Assert.That(contact.Remembered(2f + SentinelAwareness.MemorySeconds), Is.False);
    }

    [Test]
    public void ADecoyOnlyReplacesAStaleSighting()
    {
        var contact = new SentinelAwareness();
        contact.Observe(Vector3.forward, 2f);
        Assert.That(contact.Hear(Vector3.back, 2.1f), Is.False);
        contact.LoseSight();
        Assert.That(contact.Hear(Vector3.back, 2.2f), Is.False);
        Assert.That(contact.Position, Is.EqualTo(Vector3.forward));
        Assert.That(contact.Hear(Vector3.back, 3f), Is.True);
        Assert.That(contact.Position, Is.EqualTo(Vector3.back));
        Assert.That(contact.Visible || contact.Pursuing(3f), Is.False);
    }

    [Test]
    public void RepeatedFootstepDoesNotResetMemoryButSeparateDecoyDoes()
    {
        var contact = new SentinelAwareness();
        Assert.That(contact.Hear(Vector3.zero, 1f), Is.True);
        Assert.That(contact.Hear(Vector3.right * 0.1f, 1.1f), Is.False);
        Assert.That(contact.Remembered(1f + SentinelAwareness.MemorySeconds), Is.False);
        Assert.That(contact.Hear(Vector3.zero, 10f), Is.True);
        Assert.That(contact.Hear(Vector3.right * 10f, 10f), Is.True);
        Assert.That(contact.Position.x, Is.EqualTo(10f));
    }

    [Test]
    public void PulseAtAnAlreadyHeardPointProtectsAQuietExitButDoesNotExtendIt()
    {
        var contact = new SentinelAwareness();
        var decoy = Vector3.forward * 8f;
        Assert.That(contact.Hear(decoy, 10f), Is.True);
        Assert.That(contact.Hear(decoy, 10f, SentinelSound.Pulse), Is.True);
        Assert.That(contact.Hear(Vector3.left, 10.1f, SentinelSound.QuietStep), Is.False);
        Assert.That(contact.Hear(Vector3.right, 10.72f, SentinelSound.QuietStep), Is.False);
        Assert.That(contact.Position, Is.EqualTo(decoy));
        Assert.That(contact.Remembered(10f + SentinelAwareness.MemorySeconds), Is.False);
        Assert.That(contact.Hear(Vector3.right, 10.76f, SentinelSound.QuietStep), Is.True);
        Assert.That(contact.Position, Is.EqualTo(Vector3.right));
        Assert.That(contact.HoldsPulse(10.76f), Is.False);
    }

    [Test]
    public void ADecoyCannotSuppressARealShotSquadReportOrSight()
    {
        var contact = new SentinelAwareness();
        Assert.That(contact.Hear(Vector3.left, 2f, SentinelSound.Pulse), Is.True);
        Assert.That(contact.Hear(Vector3.left * .9f, 2.1f), Is.True,
            "A loud shot beside the decoy must cancel the quiet-step window too.");
        Assert.That(contact.HoldsPulse(2.1f), Is.False);
        Assert.That(contact.Hear(Vector3.back, 3f, SentinelSound.Pulse), Is.True);
        Assert.That(contact.Receive(new SentinelSighting(Vector3.up, 3.05f), 3.4f), Is.True);
        Assert.That(contact.FromRadio && !contact.HoldsPulse(3.4f), Is.True);
        Assert.That(contact.Hear(Vector3.left, 4f, SentinelSound.Pulse), Is.True);
        contact.Observe(Vector3.forward, 4.1f);
        Assert.That(contact.HoldsPulse(4.1f), Is.False);
        Assert.That(contact.Hear(Vector3.back, 4.2f, SentinelSound.Pulse), Is.False);
        contact.LoseSight();
        Assert.That(contact.Hear(Vector3.left, 4.5f, SentinelSound.Pulse), Is.False);
        Assert.That(contact.Position, Is.EqualTo(Vector3.forward));
        Assert.That(contact.HoldsPulse(4.5f), Is.False);
    }

    [Test]
    public void AWallKeepsTheHiddenOperatorsDistanceOutOfTheSearchOrder()
    {
        var pivot = new Vector3(3f, NavMeshMovementAgent.PivotHeight, 5f);
        var near = new Vector3(3f, 0, 12f);
        var far = new Vector3(3f, 0, 18f);
        var wall = new Vector3(3f, 1.4f, 8f);
        var focus = SentinelTactics.MuffledOperatorPoint(pivot, near, wall);
        Assert.That(focus, Is.EqualTo(SentinelTactics.MuffledOperatorPoint(pivot, far, wall)));
        Assert.That(focus.y, Is.EqualTo(0f).Within(.001f));
        Assert.That(focus.z, Is.InRange(pivot.z + 1f, wall.z - RuntimeNavMeshBuilder.Radius));
        var touching = SentinelTactics.MuffledOperatorPoint(pivot, near, pivot + Vector3.forward * .2f);
        Assert.That(touching, Is.EqualTo(new Vector3(3f, 0, 5f)));
        Assert.That(SentinelTactics.MuffledOperatorPoint(pivot, far + Vector3.up * 5.25f, wall),
            Is.EqualTo(SentinelTactics.BearingFocus(pivot, far)));
    }

    [Test]
    public void OcclusionAndIntensityReduceAudibilityAndSilentSourcesAreIgnored()
    {
        var scout = SentinelTuning.For(EnemyType.Scout);
        var guardian = SentinelTuning.For(EnemyType.Guardian);
        float loud = scout.AudibleRange(10f, 1f, false);
        Assert.That(scout.AudibleRange(10f, 1f, true), Is.LessThan(loud));
        Assert.That(scout.AudibleRange(10f, 0.2f, false), Is.LessThan(loud));
        Assert.That(guardian.AudibleRange(10f, 1f, false), Is.LessThan(loud));
        Assert.That(scout.AudibleRange(0f, 1f, false), Is.Zero);
        Assert.That(scout.AudibleRange(10f, 0f, false), Is.Zero);
    }

    [Test]
    public void InvalidFireCadenceCannotBypassTheWarning()
    {
        var scout = SentinelTuning.For(EnemyType.Scout);
        var guardian = SentinelTuning.For(EnemyType.Guardian);
        Assert.That(scout.IsValid && guardian.IsValid, Is.True);
        Assert.That(guardian.WindupSeconds, Is.GreaterThan(scout.WindupSeconds));
        scout.ShotInterval = scout.WindupSeconds * 0.5f;
        Assert.That(scout.IsValid, Is.False);
        guardian.ReactionSeconds = float.NaN;
        Assert.That(guardian.IsValid, Is.False);
    }

    [Test]
    public void AHiddenAttackerGivesABearingAndDeathDisablesTheHitboxWithoutARenderer()
    {
        var actor = new GameObject("Sentinel test");
        var attacker = new GameObject("No visual contact");
        try
        {
            attacker.transform.position = Vector3.back * 30f;
            var player = attacker.AddComponent<PlayerController>();
            var hitbox = actor.AddComponent<CapsuleCollider>();
            actor.AddComponent<SteeringMovementAgent>();
            var enemy = actor.AddComponent<EnemyAI>();
            enemy.enabled = false; // Exercise damage without live perception or global subscriptions.
            enemy.Initialize(EnemyType.Scout, player, null);
            Assert.That(enemy.ApplyDamage(new DamageInfo(5f, Vector3.zero, Vector3.forward, attacker)), Is.True);
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Investigate));
            Assert.That(enemy.HasLineOfSight, Is.False);
            Assert.That(enemy.AimPoint.z, Is.LessThan(0f));
            Assert.That(enemy.AimPoint, Is.Not.EqualTo(attacker.transform.position));
            Assert.That(enemy.ApplyDamage(new DamageInfo(enemy.MaxHealth, Vector3.zero, Vector3.forward, attacker)), Is.True);
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Dead));
            Assert.That(hitbox.enabled, Is.False);
            Assert.That(enemy.ApplyDamage(new DamageInfo(1f, Vector3.zero, Vector3.forward, attacker)), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(actor);
            Object.DestroyImmediate(attacker);
        }
    }
}
