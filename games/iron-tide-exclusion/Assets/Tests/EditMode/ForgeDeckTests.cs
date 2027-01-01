using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

public sealed class ForgeDeckTests
{
    private static ForgeDeck Deck()
    {
        var prefab = Resources.Load<GameObject>("Station/ForgeDeck");
        Assert.That(prefab, Is.Not.Null, "Rebuild the smelting yard before running its tests.");
        var deck = prefab.GetComponent<ForgeDeck>();
        Assert.That(deck, Is.Not.Null);
        deck.ValidateDeck();
        return deck;
    }

    [Test]
    public void GateCameraUsesReferenceProjectionAndAcceptsLocalOverrides()
    {
        var holder = new GameObject("Gate sightline test");
        try
        {
            var camera = holder.AddComponent<Camera>();
            camera.enabled = false;
            camera.aspect = 1672f / 941f;
            ForgeDeck.ConfigureReference(camera);
            Vector2 Pixel(Vector3 p)
            {
                var v = camera.WorldToViewportPoint(p);
                Assert.That(v.z, Is.GreaterThan(0));
                return new Vector2(v.x * 1672f, (1f - v.y) * 941f);
            }
            Assert.That(Vector2.Distance(Pixel(new Vector3(0f, 2.23f, -1.85f)), new Vector2(836f, 440f)), Is.LessThan(2f));
            Assert.That(Vector2.Distance(Pixel(new Vector3(-1.455f, 3.433f, -19.68f)), new Vector2(475f, 29f)), Is.LessThan(3f));
            ForgeDeck.ConfigureReference(camera, Vector3.forward, Quaternion.Euler(0, 90f, 0), 54f);
            Assert.That(camera.transform.position, Is.EqualTo(Vector3.forward));
            Assert.That(Vector3.Angle(camera.transform.forward, Vector3.right), Is.LessThan(.02f));
            Assert.That(Camera.VerticalToHorizontalFieldOfView(camera.fieldOfView, camera.aspect), Is.EqualTo(54f).Within(.002f));
        }
        finally
        {
            Object.DestroyImmediate(holder);
        }
    }

    [Test]
    public void HeatStaysInsideTheSignalledGratingAndLeavesBothBanksSafe()
    {
        var heat = Deck().GetComponent<ForgeHeat>();
        Assert.That(heat, Is.Not.Null);
        Assert.That(heat.Traveler, Is.Not.Null);
        Assert.That(heat.Bridge.position.z, Is.EqualTo(-13.04f).Within(.01f));
        Assert.That(ForgeHeat.Phase(0), Is.EqualTo(ForgeHeat.Stage.Cold));
        Assert.That(ForgeHeat.WarningSeconds, Is.GreaterThanOrEqualTo(2f));
        Assert.That(ForgeHeat.Phase(ForgeHeat.IdleSeconds + .01f), Is.EqualTo(ForgeHeat.Stage.Warning));
        Assert.That(ForgeHeat.Phase(ForgeHeat.IdleSeconds + ForgeHeat.WarningSeconds + .01f), Is.EqualTo(ForgeHeat.Stage.Venting));
        Assert.That(ForgeHeat.Phase(ForgeHeat.CycleSeconds + .003f), Is.EqualTo(ForgeHeat.Stage.Cold));
        Assert.That(ForgeHeat.Exposed(new Vector3(0, .3f, 0)), Is.True);
        Assert.That(ForgeHeat.Exposed(new Vector3(0, 2.85f, 0)), Is.False);
        for (int s = -1; s <= 1; s += 2)
        {
            Assert.That(ForgeHeat.Exposed(new Vector3(s * 1.18f, .29f, 0)), Is.False);
            Assert.That(ForgeHeat.Exposed(new Vector3(0, .29f, s * 1.36f)), Is.False);
        }
    }

    [Test]
    public void CompleteYardUsesTheAuthoredSurfacesAndOnlyPhysicalBoxSources()
    {
        var deck = Deck();
        var sky = Resources.Load<Material>("Station/ForgeSky");
        Assert.That(sky, Is.Not.Null);
        Assert.That(sky.shader.name, Is.EqualTo("Iron Tide/Caldera orbital night"));
        var meshes = deck.GetComponentsInChildren<MeshRenderer>();
        int count = 0;
        var palette = new HashSet<string>();
        foreach (var renderer in meshes)
        {
            foreach (var mat in renderer.sharedMaterials)
            {
                Assert.That(mat, Is.Not.Null);
                Assert.That(mat.name, Does.StartWith("FG_"));
                Assert.That(mat.shader.name, Does.Not.Contain("InternalError"));
                palette.Add(mat.name);
            }
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            for (int i = 0; i < mesh.subMeshCount; ++i) count += (int)mesh.GetIndexCount(i) / 3;
        }
        Assert.That(palette, Does.Contain("FG_Runner"));
        Assert.That(palette, Does.Contain("FG_Pour"));
        Assert.That(palette, Does.Contain("FG_Warning"));
        Assert.That(count, Is.InRange(300000, 680000));
        Assert.That(meshes.Length, Is.LessThanOrEqualTo(420));
        foreach (var item in deck.GetComponentsInChildren<Collider>())
        {
            Assert.That(item, Is.TypeOf<BoxCollider>());
            Assert.That(item.isTrigger, Is.False);
            Assert.That(item.gameObject.layer, Is.EqualTo(RuntimeNavMeshBuilder.GeometryLayer));
        }
    }

    [Test]
    public void GroundWearAndBothContactLevelsSurviveThePrefabReload()
    {
        Material plate = null;
        foreach (var renderer in Deck().GetComponentsInChildren<MeshRenderer>())
            foreach (var material in renderer.sharedMaterials)
            {
                if (material.shader.name != "Iron Tide/Smelter steel") continue;
                Assert.That(material.GetTexture("_ScaleField"), Is.Not.Null, material.name);
                Assert.That(material.GetTexture("_BumpMap"), Is.Not.Null, material.name);
                if (material.name == "FG_Pavers") plate = material;
            }
        Assert.That(plate, Is.Not.Null);
        Assert.That(plate.IsKeywordEnabled("_DECK_GLAZE"), Is.True);
        var field = plate.GetTexture("_Contacts") as Texture2D;
        Assert.That(field, Is.Not.Null);
        Assert.That(field.width, Is.EqualTo(1024));
        Color FieldAt(float x, float z) => field.GetPixelBilinear(x / 52f + .5f, z / 52f + .5f);
        Assert.That(FieldAt(-3.765f, -14.52f).r, Is.GreaterThan(FieldAt(-3.765f, -15.66f).r + .2f));
        Assert.That(FieldAt(14.64f, -2.69f).g, Is.GreaterThan(.58f));
    }

    [Test]
    public void GateSeesTheFirstPatrolButBothFlanksAndTheRearBridgeHaveShelter()
    {
        var deck = Deck();
        // Use the saved collision geometry directly. This checks inactive
        // prefabs without registering colliders in the current physics scene.
        var boxes = new List<(Matrix4x4 inverse, Bounds local)>();
        foreach (var box in deck.GetComponentsInChildren<BoxCollider>())
            boxes.Add((box.transform.worldToLocalMatrix, new Bounds(box.center, box.size)));

        bool Screened(Vector3 p, Vector3 q)
        {
            foreach (var box in boxes)
            {
                var a = box.inverse.MultiplyPoint3x4(p);
                var d = box.inverse.MultiplyPoint3x4(q) - a;
                if (box.local.IntersectRay(new Ray(a, d), out var t) && t * t < d.sqrMagnitude) return true;
            }
            return false;
        }

        var posts = new Dictionary<string, Vector3[]>();
        foreach (var post in deck.Guards) posts.Add(post.id, post.points);
        Assert.That(Screened(ForgeDeck.ReferenceEye, posts["Crucible"][0]), Is.False);
        var eyes = new[] { ForgeDeck.ReferenceEye, new Vector3(-.77f, 1.73f, -19.53f),
            new Vector3(-1.4f, 1.73f, -15.46f), new Vector3(.05f, 1.73f, -16.76f),
            new Vector3(1.4f, 1.73f, -15.46f) };
        var samples = new[] { Vector3.up * .623f, Vector3.up * 1.23f, Vector3.up * 1.972f,
            new Vector3(-.431f, 1.05f, 0f), new Vector3(.431f, 1.05f, 0f),
            new Vector3(-.225f, 1.72f, 0f), new Vector3(.225f, 1.72f, 0f) };
        foreach (string id in new[] { "Foundry", "North return", "Trestle", "Bridge watch" })
        {
            var nodes = posts[id];
            for (int i = 0; i < nodes.Length; ++i)
            {
                var a = nodes[i] - Vector3.up * NavMeshMovementAgent.PivotHeight;
                var b = nodes[(i + 1) % nodes.Length] - Vector3.up * NavMeshMovementAgent.PivotHeight;
                // The more detailed offline checks sample every ninth of each edge.
                for (int k = 0; k < 3; ++k)
                    foreach (var eye in eyes)
                        foreach (var offset in samples)
                        {
                            var sample = Vector3.Lerp(a, b, k / 3f) + offset;
                            if (!Screened(eye, sample)) Assert.Fail($"{id} exposed from {eye} to {sample}");
                        }
            }
        }
        foreach (var a in posts["Foundry"])
            foreach (var b in posts["North return"])
            {
                Assert.That(Vector3.Distance(a, b), Is.LessThan(8f));
                Assert.That(Screened(a + Vector3.up * .14f, b + Vector3.up * .18f), Is.False);
            }
    }

    [Test]
    public void ReceivingBayAllowsAFullShoulderViewAndAStepFreeReturn()
    {
        var deck = Deck();
        // Register just the entry's solid boxes away from the active scene.
        var root = new GameObject("Forge shoulder space");
        var offset = new Vector3(521, 172, 414);
        root.transform.position = offset;
        const int mask = RuntimeNavMeshBuilder.GeometryMask;
        try
        {
            foreach (var source in deck.GetComponentsInChildren<BoxCollider>())
            {
                if (source.transform.position.z - source.size.z * .5f > -23.8f) continue;
                var go = new GameObject(source.name) { layer = RuntimeNavMeshBuilder.GeometryLayer };
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(offset + source.transform.position, source.transform.rotation);
                var shape = go.AddComponent<BoxCollider>();
                shape.size = source.size;
                shape.center = source.center;
            }
            Physics.SyncTransforms();
            var entry = offset + deck.Entry.position;
            var boot = entry - Vector3.up * deck.Entry.position.y;
            foreach (float height in new[] { .97f, 1.62f })
            foreach (float fov in new[] { 56f, 66.3f, 79f })
            foreach (float yaw in new[] { -10f, 0f, 10f })
            {
                var eye = boot + Vector3.up * (height + .08f);
                var rotation = Quaternion.Euler(0, yaw, 0);
                var delta = OperatorCamera.Boom(rotation, fov, 0, height);
                float radius = OperatorCamera.NearRadius(.045f, fov, 21f / 9f);
                Assert.That(OperatorCamera.ClearDistance(eye, delta, radius),
                    Is.EqualTo(delta.magnitude).Within(.002f));
                Assert.That(OperatorCamera.ClearCentre(eye, delta.normalized, rotation * Vector3.forward,
                    delta.magnitude, radius), Is.EqualTo(delta.magnitude).Within(.002f));
                var foot = boot + rotation * new Vector3(.14f, .035f, -.173f);
                Assert.That(Physics.Linecast(eye + delta, foot, mask, QueryTriggerInteraction.Ignore), Is.False);
            }
            foreach (float x in new[] { -2.68f, 0, 2.68f })
            {
                var p = boot + Vector3.right * x;
                Assert.That(Physics.CapsuleCast(p + Vector3.up * .40f, p + Vector3.up * 1.52f, .34f,
                    Vector3.back, 2.42f, mask, QueryTriggerInteraction.Ignore), Is.False);
                Assert.That(Physics.Raycast(p + Vector3.up + Vector3.back * 2.42f, Vector3.down,
                    out var hit, 1.25f, mask, QueryTriggerInteraction.Ignore), Is.True);
                Assert.That(hit.distance, Is.EqualTo(1f).Within(.002f));
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void AllPatrolReserveSupplyAndCapturePointsShareOneGuardSizedNavMesh()
    {
        // Construct a separate registration without modifying the active
        // scene or disturbing existing NavMesh agents or data.
        var deck = Deck();
        var origin = new Vector3(844, 0, 884);
        var sources = new List<NavMeshBuildSource>();
        foreach (var item in deck.GetComponentsInChildren<BoxCollider>())
        {
            var world = Matrix4x4.Translate(origin) * item.transform.localToWorldMatrix * Matrix4x4.Translate(item.center);
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                size = item.size, transform = world, area = 0 });
        }
        foreach (var supply in deck.Supplies)
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                size = new Vector3(1.68f, 2.05f, .81f), area = 0,
                transform = Matrix4x4.TRS(origin + supply.position + Vector3.up * 1.025f, supply.rotation, Vector3.one) });

        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = RuntimeNavMeshBuilder.Radius;
        settings.agentHeight = RuntimeNavMeshBuilder.Height;
        settings.agentSlope = 50f;
        settings.agentClimb = .35f;
        var mesh = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(origin + Vector3.up * 6, new Vector3(56, 21, 56)), Vector3.zero, Quaternion.identity);
        Assert.That(mesh, Is.Not.Null);
        NavMeshDataInstance registration = default;
        try
        {
            registration = NavMesh.AddNavMeshData(mesh);
            Assert.That(registration.valid, Is.True);
            Assert.That(NavMesh.SamplePosition(origin + deck.Entry.position, out var start, .45f, NavMesh.AllAreas), Is.True);
            var route = new NavMeshPath();
            void Reach(Vector3 p, string id)
            {
                string label = id + " " + p.ToString("F2");
                Assert.That(NavMesh.SamplePosition(origin + p, out var hit, .38f, NavMesh.AllAreas), Is.True, label);
                Assert.That(NavMesh.CalculatePath(start.position, hit.position, NavMesh.AllAreas, route), Is.True, label);
                Assert.That(route.status, Is.EqualTo(NavMeshPathStatus.PathComplete), label);
            }

            var feet = Vector3.up * NavMeshMovementAgent.PivotHeight;
            foreach (var post in deck.Guards)
                foreach (var point in post.points) Reach(point - feet, post.id);
            foreach (var point in deck.Reserves) Reach(point - feet, "reserve");
            foreach (var point in deck.Zones) Reach(point, "capture");
            foreach (var supply in deck.Supplies) Reach(supply.position + supply.forward * 1.28f, "supply");
            foreach (int side in new[] { -1, 1 })
            {
                Reach(new Vector3(side * 11.04f, 1.425f, 4.2f), "front slope");
                Reach(new Vector3(side * 16.2f, 1.425f, 18.25f), "back slope");
                Reach(new Vector3(side * 22.1f, 0, 2.5f), "outer return");
            }
            Reach(new Vector3(0f, .3f, -13.04f), "crossing");
            Reach(new Vector3(.60f, 0f, -26.82f), "receiving platform");
        }
        finally
        {
            if (registration.valid) registration.Remove();
            Object.DestroyImmediate(mesh);
        }
    }
}
