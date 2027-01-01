using NUnit.Framework;
using UnityEngine;

public sealed class HeliosPatrolTests
{
    [Test]
    public void PostNamesAndTypesPreserveSaveIdentities()
    {
        var posts = HeliosPatrols.Create();
        Assert.That(posts.Length, Is.EqualTo(4));
        for (int i = 0; i < posts.Length; i++)
        {
            Assert.That(posts[i].id, Is.EqualTo("Sentinel_" + "ABCD"[i]));
            Assert.That(posts[i].type, Is.EqualTo(i % 2 == 0 ? EnemyType.Scout : EnemyType.Guardian));
            Assert.That(posts[i].points.Length, Is.EqualTo(3));
        }
    }

    [TestCase(1, "EastCover")]
    [TestCase(3, "SouthCover")]
    public void GuardianStartIsBehindRealCoverFromBothSidesOfTheSpawnLane(int index, string blocker)
    {
        var level = Resources.Load<HeliosStation>("Station/HeliosDeck");
        Assert.That(level, Is.Not.Null);
        var cover = System.Array.Find(level.GetComponentsInChildren<BoxCollider>(true), b => b.name == blocker);
        Assert.That(cover, Is.Not.Null);
        Assert.That(cover.gameObject.layer, Is.EqualTo(RuntimeNavMeshBuilder.GeometryLayer));
        Assert.That(cover.isTrigger || !cover.enabled, Is.False);
        var box = new Bounds(cover.center, cover.size);
        var patrol = HeliosPatrols.Create()[index];
        var start = patrol.points[0];
        var eye = level.Spawn.position + Vector3.up * 1.62f;
        foreach (float sway in new[] { -.35f, .35f })
        foreach (float edge in new[] { -.48f, .48f })
        foreach (float y in new[] { -.55f, .7f })
        {
            var origin = cover.transform.InverseTransformPoint(eye + Vector3.right * sway);
            var target = cover.transform.InverseTransformPoint(start + new Vector3(edge, y, 0f));
            Assert.That(box.IntersectRay(new Ray(origin, target - origin), out var distance), Is.True);
            Assert.That(distance, Is.InRange(.01f, (target - origin).magnitude - .48f));
        }
        box.Expand(2f * .48f);
        var a = cover.transform.InverseTransformPoint(start);
        var b = cover.transform.InverseTransformPoint(patrol.points[1]);
        Assert.That(box.IntersectRay(new Ray(a, b - a), out var along) && along <= (b - a).magnitude, Is.False);
        // Use the two supply cabinet footprints that actually obstruct the lane.
        Assert.That(level.Supplies, Has.Length.EqualTo(2));
        foreach (var locker in level.Supplies)
        {
            var bounds = new Bounds(Vector3.up * 1.025f, new Vector3(1.68f, 2.05f, .81f));
            Assert.That(bounds.SqrDistance(locker.InverseTransformPoint(start)), Is.GreaterThan(.48f * .48f));
        }
    }

    [Test]
    public void BothScoutPatrolsRemainInTheOpenAtDeployment()
    {
        var level = Resources.Load<HeliosStation>("Station/HeliosDeck");
        var eye = level.Spawn.position + Vector3.up * 1.62f;
        var posts = HeliosPatrols.Create();
        foreach (var index in new[] { 0, 2 })
        {
            var target = posts[index].points[0] + Vector3.up * .28f;
            Assert.That(Vector3.Angle(level.Spawn.forward, target - eye), Is.LessThan(39f));
            foreach (var solid in level.GetComponentsInChildren<BoxCollider>())
            {
                if (solid.isTrigger || solid.gameObject.layer != RuntimeNavMeshBuilder.GeometryLayer || !solid.enabled)
                    continue;
                var origin = solid.transform.InverseTransformPoint(eye);
                var delta = solid.transform.InverseTransformPoint(target) - origin;
                var box = new Bounds(solid.center, solid.size);
                Assert.That(box.IntersectRay(new Ray(origin, delta), out var at) && at < delta.magnitude,
                    Is.False, posts[index].id + " behind " + solid.name);
            }
        }
    }

    [Test]
    public void OccupiedPostRotatesOnlyAtRestoreWithoutChangingFutureDeployments()
    {
        var baseline = HeliosPatrols.Create();
        for (int occupied = 0; occupied < baseline.Length; ++occupied)
        {
            var player = baseline[occupied].points[0] - Vector3.up;
            var reload = HeliosPatrols.Create(player);
            for (int i = 0; i < reload.Length; ++i)
            {
                var path = reload[i].points;
                Assert.That(path, Is.Not.SameAs(baseline[i].points));
                for (int p = 0; p < path.Length; ++p)
                    Assert.That(path[p], Is.EqualTo(baseline[i].points[(p + (i == occupied ? 1 : 0)) % path.Length]));
                var distance = path[0] - player;
                distance.y = 0;
                Assert.That(distance.magnitude, Is.GreaterThanOrEqualTo(1.5f));
            }
        }
        var fresh = HeliosPatrols.Create();
        for (int i = 0; i < fresh.Length; ++i)
            CollectionAssert.AreEqual(baseline[i].points, fresh[i].points);
    }
}
