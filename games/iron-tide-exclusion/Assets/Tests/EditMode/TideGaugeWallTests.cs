using System.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class TideGaugeWallTests
{
    [Test]
    public void OnlyTheNorthReturnUsesTheFullSizeTravellingScale()
    {
        var deck = Resources.Load<TideDeck>("Station/TideDeck");
        Assert.That(deck, Is.Not.Null);
        var pieces = deck.GetComponentsInChildren<Transform>(true);
        var panel = pieces.Single(t => t.name == "FoundryTideGaugeWall");
        Assert.That(panel.localScale, Is.EqualTo(Vector3.one));
        var centre = deck.transform.InverseTransformPoint(panel.position);
        Assert.That(Vector3.Distance(centre, new Vector3(0, 0, 23.42f)), Is.LessThan(.0004f));
        Assert.That(Vector3.Angle(panel.forward, -deck.transform.forward), Is.LessThan(.1f));
        Assert.That(TideDeck.Gallery, Is.EqualTo(5.25f).Within(.0001f));
        Assert.That(panel.GetComponentsInChildren<Collider>(true), Is.Empty);
        Assert.That(panel.GetComponentsInChildren<Light>(true), Is.Empty);
        var materials = panel.GetComponentsInChildren<MeshRenderer>(true)
            .SelectMany(r => r.sharedMaterials).Select(m => m.name);
        CollectionAssert.AreEquivalent(new[] { "FND_Ash", "FND_Brine", "FND_Carbon",
            "FND_Cinder", "FND_Forge", "FND_Nickel", "FND_Shotcrete" }, materials);
        foreach (var side in new[] { -1, 1 })
        {
            var cheek = new Vector3(3.7f * side, 0, 20.72f);
            Assert.That(pieces.Any(t => t.name == "FoundryTideBlank" &&
                Vector3.Distance(deck.transform.InverseTransformPoint(t.position), cheek) < .0004f), Is.True);
        }
    }

    [Test]
    public void WallStaysBehindTheExistingNavigationBlock()
    {
        var deck = Resources.Load<TideDeck>("Station/TideDeck");
        var stop = deck.GetComponentsInChildren<BoxCollider>(true).Single(c => c.name == "Hoist enclosure");
        var centre = deck.transform.InverseTransformPoint(stop.transform.TransformPoint(stop.center));
        Assert.That(Vector3.Distance(centre, new Vector3(0, 6, 23.32f)), Is.LessThan(.0004f));
        Assert.That(Vector3.Distance(stop.size, new Vector3(7.1f, 12, .46f)), Is.LessThan(.0004f));
        var wall = deck.GetComponentsInChildren<Transform>(true).Single(t => t.name == "FoundryTideGaugeWall");
        foreach (var filter in wall.GetComponentsInChildren<MeshFilter>(true))
        {
            var bounds = filter.sharedMesh.bounds;
            var axis = filter.transform.InverseTransformDirection(deck.transform.forward);
            var reach = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(axis.x),
                Mathf.Abs(axis.y), Mathf.Abs(axis.z)));
            var near = deck.transform.InverseTransformPoint(
                filter.transform.TransformPoint(bounds.center - axis * reach)).z;
            Assert.That(near, Is.GreaterThan(centre.z - stop.size.z * .5f + .11f));
        }
    }
}
