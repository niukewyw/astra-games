using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

// Isolated boxes far outside the game geometry. Remove only our own navmesh registration.
public abstract class NavigationFixture
{
    protected static readonly Vector3 Origin = new Vector3(480, 0, 480);
    private readonly List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
    private GameObject root;
    private NavMeshData mesh;
    private NavMeshDataInstance registration;

    [SetUp]
    public void Create()
    {
        root = new GameObject("Pulse projection fixture") { hideFlags = HideFlags.DontSave };
        sources.Clear();
    }

    [TearDown]
    public void Dispose()
    {
        if (registration.valid) registration.Remove();
        if (mesh) Object.DestroyImmediate(mesh);
        if (root) Object.DestroyImmediate(root);
        Physics.SyncTransforms();
    }

    protected void Box(Vector3 top, Vector3 size, float pitch = 0)
    {
        var obj = new GameObject("Projection solid") { layer = RuntimeNavMeshBuilder.GeometryLayer };
        obj.transform.SetParent(root.transform, false);
        var rotation = Quaternion.Euler(pitch, 0, 0);
        obj.transform.SetPositionAndRotation(Origin + top - rotation * Vector3.up * (size.y * .5f), rotation);
        obj.AddComponent<BoxCollider>().size = size;
        sources.Add(new NavMeshBuildSource {
            shape = NavMeshBuildSourceShape.Box, size = size, transform = obj.transform.localToWorldMatrix, area = 0
        });
    }

    protected void Bake()
    {
        Physics.SyncTransforms();
        var options = NavMesh.GetSettingsByID(0);
        options.agentRadius = RuntimeNavMeshBuilder.Radius;
        options.agentHeight = RuntimeNavMeshBuilder.Height;
        options.agentClimb = .35f;
        options.agentSlope = 50;
        options.minRegionArea = 0;
        mesh = NavMeshBuilder.BuildNavMeshData(options, sources, new Bounds(Origin, new Vector3(32, 15, 32)),
            Vector3.zero, Quaternion.identity);
        Assert.That(mesh, Is.Not.Null);
        registration = NavMesh.AddNavMeshData(mesh);
        Assert.That(registration.valid, Is.True);
    }

    protected static void Reachable(Vector3 from, Vector3 target)
    {
        Assert.That(NavMesh.SamplePosition(from, out var start, .3f, NavMesh.AllAreas), Is.True);
        Assert.That(NavMesh.SamplePosition(target, out var end, .15f, NavMesh.AllAreas), Is.True);
        var route = new NavMeshPath();
        Assert.That(NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, route), Is.True);
        Assert.That(route.status, Is.EqualTo(NavMeshPathStatus.PathComplete));
    }
}
