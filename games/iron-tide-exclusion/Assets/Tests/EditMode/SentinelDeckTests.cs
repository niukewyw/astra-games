using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

// A stacked floor and an open gallery are different situations. A path, a
// shot and the direction of a sound each need their own evidence.
public sealed class SentinelDeckTests : NavigationFixture
{
    private const float Deck = 5.25f;
    private static Vector3 Pivot(Vector3 feet) => feet + Vector3.up * NavMeshMovementAgent.PivotHeight;
    private static Vector3 Eye(Vector3 feet) => Pivot(feet) + Vector3.up * EnemyAI.EyeOffset;

    private void Galleries(bool open)
    {
        Box(Vector3.zero, new Vector3(22, .32f, 22));
        if (open) Box(new Vector3(0, Deck, 7), new Vector3(18, .32f, 4));
        else Box(new Vector3(0, Deck, 0), new Vector3(22, .32f, 22));
        Bake();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MatchingHorizontalCoordinatesCannotJoinSeparateDecks(bool upstairs)
    {
        Galleries(false);
        var source = Origin + Vector3.up * (upstairs ? Deck : 0);
        var target = Origin + Vector3.up * (upstairs ? 0 : Deck);
        Assert.That(NavMesh.SamplePosition(source, out var a, .3f, NavMesh.AllAreas), Is.True);
        Assert.That(NavMesh.SamplePosition(target, out var b, .3f, NavMesh.AllAreas), Is.True);
        Assert.That(Mathf.Abs(a.position.y - b.position.y), Is.GreaterThan(5f));
        Assert.That(PulseProjection.Investigation(Pivot(source), target, new NavMeshPath(), out _), Is.False);
        Assert.That(SentinelTactics.HeardPoint(Pivot(source), target, true), Is.EqualTo(source));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AReportThroughADeckKeepsTheBearingButNotTheRange(bool upstairs)
    {
        var feet = Origin + Vector3.up * (upstairs ? Deck : 0);
        var actor = Pivot(feet);
        var remote = Origin + Vector3.up * (upstairs ? 0 : Deck);
        Vector3 near = remote + Vector3.forward * 6f;
        Vector3 far = remote + Vector3.forward * 13f;
        Vector3 heard = SentinelTactics.HeardPoint(actor, near, true);
        Assert.That(heard, Is.EqualTo(SentinelTactics.HeardPoint(actor, far, true)));
        Assert.That(heard.y, Is.EqualTo(feet.y).Within(.001f));
        Assert.That(heard.z - feet.z, Is.InRange(2f, 4f));
        Assert.That(SentinelTactics.HeardPoint(actor, near, false), Is.EqualTo(near));
        Vector3 local = feet + Vector3.forward * 6f;
        Assert.That(SentinelTactics.HeardPoint(actor, local, true), Is.EqualTo(local));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SightAndAReachableFiringLaneRequireAGapInTheFloor(bool open)
    {
        Galleries(open);
        var feet = Origin + Vector3.back * 6f;
        var target = Origin + new Vector3(0, Deck, 6f);
        var reported = target + Vector3.up * 1.62f;
        var tactics = new SentinelTactics();
        Assert.That(tactics.FindInvestigationPoint(Pivot(feet), reported, out _), Is.False);
        Assert.That(tactics.FindApproach(Pivot(feet), reported, true, 1, out var next), Is.EqualTo(open));
        if (open)
        {
            Reachable(feet, next);
            Assert.That(next.y, Is.InRange(-.15f,.2f));
            Assert.That(next.z, Is.GreaterThan(feet.z + 1));
            Assert.That(Physics.Linecast(Eye(next), reported, RuntimeNavMeshBuilder.GeometryMask,
                QueryTriggerInteraction.Ignore), Is.False);
        }
        Assert.That(tactics.FindApproach(Pivot(feet), reported, false, 1, out var search), Is.True);
        Reachable(feet, search);
        Assert.That(search.y, Is.InRange(-.15f,.2f));
        Assert.That(search.z, Is.LessThan(Origin.z));

        var pilot = new GameObject("Visible across the shaft") { layer = 9, hideFlags = HideFlags.DontSave };
        try
        {
            pilot.transform.position = target;
            var player = pilot.AddComponent<PlayerController>();
            // EditMode checks static visibility. Use a queryable capsule matching
            // the live controller, whose movement and hits are covered by the player probes.
            pilot.GetComponent<CharacterController>().enabled = false;
            var body = pilot.AddComponent<CapsuleCollider>();
            body.height = 1.8f;
            body.radius = .34f;
            body.center = Vector3.up * .9f;
            Physics.SyncTransforms();
            Assert.That(Physics.Linecast(Eye(feet), reported, out var hit, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.True, "Expected a physical hit on the deck or the pilot.");
            Assert.That(hit.collider == body, Is.EqualTo(open), "First hit was " + hit.collider.name);
            bool seen = SentinelVision.TryObserve(Eye(feet), Vector3.forward, reported, 24, player, out var aim);
            Assert.That(seen, Is.EqualTo(open));
            if (seen) Assert.That(aim.y, Is.GreaterThan(Deck + 1.2f));
        }
        finally { Object.DestroyImmediate(pilot); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void UnbakedLiftTargetKeepsPursuitOnTheWalkableLanding(bool visible)
    {
        Box(new Vector3(0, 0, -2f), new Vector3(12f, .36f, 10f));
        Bake();
        var feet = Origin + Vector3.back * 2f;
        var target = Origin + new Vector3(0, 1.7f, 5.2f);
        Assert.That(SentinelTactics.AcrossDecks(Pivot(feet), target), Is.False);
        Assert.That(NavMesh.SamplePosition(target, out _, 2f, NavMesh.AllAreas), Is.False);
        var tactics = new SentinelTactics();
        Assert.That(tactics.FindApproach(Pivot(feet), target, visible, 1, out var goal), Is.True);
        Assert.That(goal.z, Is.GreaterThan(feet.z + 1f));
        Assert.That(goal.z, Is.LessThan(Origin.z + 3f));
        Assert.That(goal.y, Is.InRange(-.15f, .2f));
        Reachable(feet, goal);
    }

    [Test]
    public void ConnectedRampStillCarriesPursuitToTheRealDestination()
    {
        Box(new Vector3(0, 4, -7.15f), new Vector3(16, .3f, 5.5f));
        Box(new Vector3(0, 2, 0), new Vector3(16, .3f, 10.2f), Mathf.Atan2(4f, 9f) * Mathf.Rad2Deg);
        Box(new Vector3(0, 0, 7.15f), new Vector3(16, .3f, 5.5f));
        Bake();
        var feet = Origin + Vector3.forward * 6.7f;
        var sighting = Origin + new Vector3(0, 5.62f, -6.7f);
        Assert.That(SentinelTactics.AcrossDecks(Pivot(feet), sighting), Is.True);
        Assert.That(new SentinelTactics().FindApproach(Pivot(feet), sighting, false, -1, out var goal), Is.True);
        Assert.That(goal.y, Is.InRange(3.86f,4.2f));
        Assert.That(goal.z, Is.EqualTo(sighting.z).Within(.1f));
        Reachable(feet, goal);
    }
}
