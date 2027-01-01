using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class R04PresentationTests
{
    const float Step = 1f / 60f;
    GameObject root;
    Transform model;
    R04Pose pose;
    float savedScale;
    static readonly Vector3 Origin = new Vector3(249f, 18f, -79f);
    static readonly Quaternion Rotation = Quaternion.Euler(0f, -38f, 0f);

    [SetUp]
    public void Setup()
    {
        savedScale = Time.timeScale;
        Time.timeScale = 1f;
        root = new GameObject("R04 isolated mount");
        root.transform.SetPositionAndRotation(Origin, Rotation);
        var prefab = Resources.Load<GameObject>("Station/SentryR04");
        Assert.That(prefab != null, "R04Importer.Generate must install the carriage before the test pass");
        model = Object.Instantiate(prefab, root.transform, false).transform;
        pose = root.AddComponent<R04Pose>();
    }

    [TearDown]
    public void Clear()
    {
        Time.timeScale = savedScale;
        if (root) Object.DestroyImmediate(root);
        Physics.SyncTransforms();
    }

    Transform Pin(string name) => System.Array.Find(model.GetComponentsInChildren<Transform>(true), t => t.name == name);
    Vector3 Target(float yaw = 0, float pitch = 0) =>
        model.TransformPoint(new Vector3(0, -1.15f, 0) + Quaternion.Euler(pitch, yaw, 0) * Vector3.forward * 9f);
    void Tick(Vector3 target, float alert = 0f, float hot = 0f, float hit = 0f, float collapse = 0f) =>
        pose.DriveForProbe(target, alert, hot, hit, collapse, Step);

    void CheckFrames()
    {
        foreach (var pair in new[] { (pose.Head, "Head"), (pose.Muzzle, "Muzzle"), (pose.WeakL, "WeakL"),
            (pose.WeakR, "WeakR"), (pose.EyeFocus, "EyeFocus") })
        {
            Vector3 reference = Pin(pair.Item2).position;
            Assert.That(Vector3.Distance(reference, pair.Item1.position), Is.LessThan(.00015f), pair.Item2);
            Assert.That(Vector3.Distance(pair.Item1.lossyScale, Vector3.one), Is.LessThan(.0001f), pair.Item2);
        }
        Assert.That(Vector3.Distance(pose.EyeFocus.forward,
            (Pin("Look").position - pose.EyeFocus.position).normalized), Is.LessThan(.0002f));
    }

    [Test]
    public void SharedPatrolFinishHasTwelvePartsPerLevelAndNoEmbeddedDamageVolumes()
    {
        var levels = model.GetComponent<LODGroup>().GetLODs();
        Assert.That(levels.Length, Is.EqualTo(3));
        var material = levels[0].renderers[0].sharedMaterial;
        Assert.That(material.name, Is.EqualTo("SentinelPatrolSurface"));
        int previous = int.MaxValue;
        foreach (var level in levels)
        {
            int triangles = 0;
            Assert.That(level.renderers.Length, Is.EqualTo(12));
            foreach (var part in level.renderers)
            {
                Assert.That(part.sharedMaterial, Is.SameAs(material));
                triangles += (int)part.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3;
            }
            Assert.That(triangles, Is.InRange(4500, previous - 1));
            previous = triangles;
        }
        pose.Bind(model, 4.85f);
        pose.Bind(model, 4.85f);
        Assert.That(root.GetComponentsInChildren<Collider>(true).Length, Is.Zero);
        Assert.That(root.GetComponentsInChildren<MeshRenderer>(true).Length, Is.EqualTo(37));
        CheckFrames();
        Assert.That(Vector3.Distance(model.InverseTransformPoint(pose.WeakL.position),
            new Vector3(-.49f, -1.19f, .05f)), Is.LessThan(.0001f));
    }

    [TestCase(-92f, -16f)]
    [TestCase(72f, 56f)]
    public void PhysicalEyeControlsPatrolAndFireWithoutChangingTheParent(float yaw, float pitch)
    {
        pose.Bind(model, 4.85f);
        Tick(Target());
        Vector3 p = Target(yaw, pitch);
        Assert.That(pose.OnTarget(p, 5f), Is.False);
        Tick(p);
        Assert.That(Mathf.Abs(pose.Yaw), Is.InRange(1.5f, 1.8f));
        for (int i = 0; i < 72; i++) Tick(p);
        Assert.That(pose.OnTarget(p, .05f), Is.True, "Patrol also reports its true physical direction");
        CheckFrames();
        Assert.That(pose.OnTarget(pose.EyeFocus.position, 5f), Is.False);
        Assert.That(pose.OnTarget(Target(-yaw, pitch), 6f), Is.False);
        for (int i = 0; i < 100; ++i) Tick(Target(146, 76), 1f);
        Assert.That(pose.Yaw, Is.EqualTo(105f).Within(.001f));
        Assert.That(pose.Pitch, Is.EqualTo(62f).Within(.001f));
        Assert.That(pose.OnTarget(Target(146, 76), 6f), Is.False);
        Assert.That(root.transform.position, Is.EqualTo(Origin));
        CheckFrames();
    }

    [Test]
    public void RecoilHeatAndImpactAreDecoupledFromTheStationAndRecover()
    {
        pose.Bind(model, 4.85f);
        var p = Target(-48f, 27f);
        Tick(p);
        Quaternion fin = Pin("RadiatorL").localRotation;
        for (int i = 0; i < 21; ++i) Tick(p, 1f, 1f);
        Assert.That(pose.VentOpen, Is.GreaterThan(.99f));
        Assert.That(Quaternion.Angle(fin, Pin("RadiatorL").localRotation), Is.InRange(33f, 35f));
        Vector3 before = pose.Muzzle.position;
        Vector3 eye = pose.EyeFocus.position;
        pose.Discharge();
        Assert.That(Vector3.Distance(pose.Muzzle.position, before), Is.EqualTo(.048f).Within(.00015f));
        Assert.That(pose.EyeFocus.position, Is.EqualTo(eye));
        CheckFrames();
        Tick(p, 1f, 0f, .85f);
        Assert.That(pose.OnTarget(p, .1f), Is.False);
        Assert.That(pose.Recoil, Is.GreaterThan(.8f));
        for (int i = 0; i < 66; ++i) Tick(p);
        Assert.That(pose.Recoil, Is.Zero);
        Assert.That(pose.VentOpen, Is.EqualTo(0f).Within(.001f));
        Assert.That(Vector3.Distance(pose.Muzzle.position, before), Is.LessThan(.0001f));
        CheckFrames();
    }

    [Test]
    public void EllipticalBoundaryAndSweepStopAtARealWallAndRemainFrozenDuringPause()
    {
        pose.Bind(model, 4.85f);
        var p = Target();
        Tick(p);
        var renderer = pose.EyeFocus.GetComponentInChildren<MeshRenderer>();
        var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(renderer.sharedMaterial, Is.SameAs(Resources.Load<Material>("RuntimeSprites")));
        Assert.That(pose.ConeRange, Is.EqualTo(18f).Within(.0001f));
        float x = 0f, y = 0f;
        foreach (var v in mesh.vertices)
        {
            if (v.z < 1f) continue;
            x = Mathf.Max(x, Mathf.Atan2(Mathf.Abs(v.x), v.z) * Mathf.Rad2Deg);
            y = Mathf.Max(y, Mathf.Atan2(Mathf.Abs(v.y), v.z) * Mathf.Rad2Deg);
        }
        Assert.That(x, Is.EqualTo(15f).Within(.001f));
        Assert.That(y, Is.EqualTo(27f).Within(.001f));
        var wall = new GameObject("Scan wall") { layer = RuntimeNavMeshBuilder.GeometryLayer };
        wall.transform.SetParent(root.transform, false);
        wall.transform.SetPositionAndRotation(pose.EyeFocus.position + pose.EyeFocus.forward * 2.1f, pose.EyeFocus.rotation);
        var box = wall.AddComponent<BoxCollider>();
        box.size = new Vector3(7f, 7f, .2f);
        Physics.SyncTransforms();
        Tick(p, 1f, .8f);
        Assert.That(pose.ConeActive, Is.True);
        Assert.That(pose.ConeRange, Is.InRange(1.973f, 1.979f));
        var points = mesh.vertices;
        foreach (int i in mesh.triangles)
            Assert.That(points[i].z, Is.LessThan(2f), "A ray passed the wall");
        Vector3 at = pose.Muzzle.position;
        Time.timeScale = 0f;
        pose.Drive(Target(-48f, 34f), .9f, .9f, 1f, .85f);
        pose.Discharge();
        Assert.That(pose.Muzzle.position, Is.EqualTo(at));
        CollectionAssert.AreEqual(points, mesh.vertices);
        Time.timeScale = 1f;
        box.isTrigger = true;
        Physics.SyncTransforms();
        Tick(p);
        Assert.That(pose.ConeRange, Is.EqualTo(18f).Within(.0001f), "A trigger is not solid geometry");
        Object.DestroyImmediate(root);
        Assert.That(mesh == null, Is.True, "The generated scan mesh should be released");
    }

    [TestCase(2.8f)]
    [TestCase(4.85f)]
    [TestCase(6.85f)]
    public void CarriageStaysAttachedWhileTheDetachedHeadLandsOnThreeContacts(float floor)
    {
        pose.Bind(model, floor);
        Vector3 p = Target(64f, 21f);
        Tick(p, 1f, 1f);
        Vector3 rail = Pin("Seat").position, initial = pose.Head.position;
        for (int f = 1; f <= 99; ++f)
        {
            Tick(p, 0, 0, 0, f / 99f);
            Assert.That(pose.ConeActive, Is.False);
            Assert.That(pose.OnTarget(p, 90f), Is.False);
            Assert.That(pose.GroundClearance, Is.GreaterThanOrEqualTo(0f));
            if (f == 23) Assert.That(pose.Head.position.y, Is.LessThan(initial.y - .32f));
        }
        Assert.That(pose.Settled, Is.True);
        Assert.That(Pin("Seat").position, Is.EqualTo(rail));
        var end = pose.Head.position;
        foreach (var contact in new[] { new Vector3(-.109060f, .520296f, -.106079f),
            new Vector3(-.514600f, .218141f, -.006613f), new Vector3(-.405100f, .233803f, -.340073f) })
            Assert.That(pose.Head.TransformPoint(contact).y, Is.EqualTo(Origin.y - floor).Within(.0002f));
        var block = new MaterialPropertyBlock();
        foreach (var part in Pin("Head").GetComponentsInChildren<MeshRenderer>())
        {
            part.GetPropertyBlock(block);
            Assert.That(block.isEmpty, Is.False);
            Assert.That(block.GetColor("_EmissionColor").maxColorComponent, Is.LessThan(.0001f));
            Assert.That(part.sharedMaterial.name, Is.EqualTo("SentinelPatrolSurface"));
        }
        Tick(Target(), 1f, 1f, 1f);
        pose.Discharge();
        Assert.That(pose.Head.position, Is.EqualTo(end));
        CheckFrames();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void OnlineCalibrationParksAnIntactHeadEvenOnAPausedRestore(bool restored)
    {
        pose.Bind(model, 4.85f);
        if (!restored)
        {
            for (int i = 0; i < 25; ++i) Tick(Target(22f, 37f), 1f, 1f);
            pose.Discharge();
            Assert.That(pose.ConeActive && pose.VentOpen > .9f && pose.Recoil > .9f);
        }
        var rest = pose.Head.position;
        var look = pose.EyeFocus.forward;
        Time.timeScale = 0f;
        pose.PowerDown();
        Assert.That(pose.PoweredDown, Is.True);
        Assert.That(pose.Settled || pose.ConeActive || pose.OnTarget(pose.EyeFocus.position + look, 2f), Is.False);
        Assert.That(pose.Recoil + pose.VentOpen + pose.ConeRange, Is.Zero);
        Time.timeScale = 1f;
        Tick(Target(-35, 9), 1f, 1f, 1f, .63f);
        pose.Discharge();
        pose.PowerDown();
        Assert.That(pose.Head.position, Is.EqualTo(rest));
        Assert.That(Vector3.Distance(pose.EyeFocus.forward, look), Is.LessThan(.0001f));
        Assert.That(pose.ConeActive, Is.False);
        var block = new MaterialPropertyBlock();
        int checkedParts = 0;
        foreach (var part in Pin("Head").GetComponentsInChildren<MeshRenderer>())
        {
            part.GetPropertyBlock(block);
            Assert.That(block.isEmpty, Is.False);
            Assert.That(block.GetColor("_EmissionColor").maxColorComponent, Is.Zero, part.name);
            if (part.name.StartsWith("Head_Mesh")) Assert.That(block.GetColor("_Color"), Is.EqualTo(Color.white));
            checkedParts++;
        }
        Assert.That(checkedParts, Is.EqualTo(27));
        CheckFrames();
    }

    [Test]
    public void RestoredWreckCanInitializeOnceUnderPausedCheckpoint()
    {
        pose.Bind(model, 4.85f);
        Time.timeScale = 0f;
        pose.Drive(Target(), 0, 0, 0, 1f);
        Assert.That(pose.Settled, Is.True);
        Assert.That(pose.ConeActive, Is.False);
        Assert.That(pose.Head.position.y, Is.EqualTo(Origin.y - 4.85f + .48575f).Within(.0002f));
        Assert.That(pose.OnTarget(Target(), 45f), Is.False);
    }
}
