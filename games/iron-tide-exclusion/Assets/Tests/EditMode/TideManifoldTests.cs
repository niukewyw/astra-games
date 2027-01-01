using System;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TideManifoldTests
{
    private GameObject fixture;

    [TearDown]
    public void Clear() => Object.DestroyImmediate(fixture);

    [Test]
    public void EachPurgeCartridgeHasOneOpposedGaugeAtItsOwnLane()
    {
        var deck = Resources.Load<TideDeck>("Station/TideDeck");
        Assert.That(deck, Is.Not.Null);
        Assert.That(deck.GetComponentsInChildren<TideManifold>(true), Has.Length.EqualTo(4));
        for (int i = 0; i < 4; i++)
        {
            var dials = deck.Vents[i].GetComponentsInChildren<TideManifold>(true);
            Assert.That(dials, Has.Length.EqualTo(1));
            var dial = dials[0].transform;
            var centre = deck.transform.InverseTransformPoint(dial.position);
            float sign = i < 2 ? -1f : 1f;
            var target = new Vector3(15.4595f * sign, 3.26f, -7.16f + (i % 2) * 6f);
            Assert.That(Vector3.Distance(centre, target), Is.LessThan(.0003f));
            Assert.That(Vector3.Angle(dial.forward, deck.transform.forward * sign), Is.LessThan(.1f));
            Assert.That(dial.GetComponentsInChildren<Collider>(true), Is.Empty);
        }
    }

    [Test]
    public void BackNeedleMirrorsFrontAndDrumsTurnBeforeTheJetStarts()
    {
        fixture = Object.Instantiate(Resources.Load<GameObject>("Station/FoundryTideManifold"));
        var mount = fixture.transform;
        mount.SetPositionAndRotation(new Vector3(8,3,-7), Quaternion.Euler(17,139,-5));
        var model = fixture.AddComponent<TideManifold>();
        var parts = mount.GetComponentsInChildren<Transform>(true);
        Transform Find(string name) => Array.Find(parts, t => t.name == name);
        var front = Find("NeedleFront");
        var back = Find("NeedleBack");
        var roller = Find("ManifoldRoll");
        var frontRef = front.InverseTransformDirection(mount.up);
        var backRef = back.InverseTransformDirection(mount.up);
        var rollerRef = roller.InverseTransformDirection(mount.up);
        float Angle(Transform t, Vector3 direction, Vector3 axis) =>
            Vector3.SignedAngle(mount.up, t.TransformDirection(direction), axis);
        void Read(float needle, float drum)
        {
            Assert.That(Angle(front, frontRef, mount.forward), Is.EqualTo(needle).Within(.05f));
            Assert.That(Angle(back, backRef, mount.forward), Is.EqualTo(-needle).Within(.05f));
            Assert.That(Angle(roller, rollerRef, mount.right), Is.EqualTo(drum).Within(.05f));
        }
        model.Bind();
        model.Sample(0, 0, false, 0);
        Read(-120, 0);
        model.Sample(.5f, 0, false, .02f);
        Read(0, 90);
        model.Bind();
        model.Sample(1, 1, false, .02f);
        Read(120, 90);
        model.Sample(0, 0, false, .125f);
        Read(-24, 90 * Mathf.SmoothStep(0, 1, (.4f - .04f) / .38f));
        model.Sample(0, 0, false, .125f);
        Read(-120, 0);
    }

    [Test]
    public void LiveVentAndPulseResetDriveTheSameLampWithoutMaterialCopies()
    {
        var deck = Resources.Load<TideDeck>("Station/TideDeck");
        fixture = Object.Instantiate(deck.Vents[2].gameObject);
        var dial = fixture.GetComponentInChildren<TideManifold>();
        var window = Array.Find(dial.GetComponentsInChildren<MeshRenderer>(), r => r.name == "Signal_Manifold");
        var material = window.sharedMaterial;
        var block = new MaterialPropertyBlock();
        Color Emission()
        {
            window.GetPropertyBlock(block);
            return block.GetColor("_EmissionColor");
        }
        // Pick a start phase using the same public profile as the deck, but
        // keep the real level asset untouched, including on assertion failure.
        var settings = Object.Instantiate(deck.Profile);
        try
        {
            settings.cycleSpread = (settings.restSeconds + settings.warningSeconds + .36f) / 2f;
            var vent = fixture.AddComponent<TideVent>();
            vent.Bind(settings, 2);
            Assert.That(vent.Jet01, Is.GreaterThan(.9f));
            var hot = Emission();
            Assert.That(hot.r, Is.GreaterThan(hot.g * 3f));
            var valve = fixture.transform;
            Assert.That(vent.Inhibit(valve.position - valve.forward * 2f), Is.False);
            Assert.That(Emission(), Is.EqualTo(hot));
            Assert.That(vent.Inhibit(valve.position + valve.forward * 2f), Is.True);
            Assert.That(vent.Pressure, Is.Zero);
            Assert.That(vent.Jet01, Is.Zero);
            Assert.That(vent.PausedSeconds, Is.EqualTo(settings.inhibitSeconds));
            var safe = Emission();
            Assert.That(safe.g, Is.GreaterThan(safe.r * 3f));
            Assert.That(window.sharedMaterial, Is.SameAs(material));
        }
        finally { Object.DestroyImmediate(settings); }
    }
}
