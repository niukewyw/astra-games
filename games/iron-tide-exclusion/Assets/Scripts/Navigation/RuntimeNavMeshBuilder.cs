using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// The station owns one runtime surface. Actor, pickup and visual colliders never enter its bake.
public sealed class RuntimeNavMeshBuilder : MonoBehaviour
{
    public const int GeometryLayer = 8;
    public const int GeometryMask = 1 << GeometryLayer;
    // Shared station paths must fit the Guardian capsule as well as the smaller Scout.
    public const float Radius = 0.48f;
    public const float Height = 2.02f;
    public static RuntimeNavMeshBuilder Instance { get; private set; }
    public bool IsBuilt => registration.valid && TriangleCount > 0;
    public bool LastBuildSucceeded { get; private set; }
    public int SourceCount { get; private set; }
    public int TriangleCount { get; private set; }
    public int BuildCount { get; private set; }
    public int LastRebindCount { get; private set; }
    public double LastBuildMs { get; private set; }
    public Bounds SurfaceBounds { get; private set; }

    private readonly List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>(64);
    private readonly List<NavMeshBuildMarkup> markups = new List<NavMeshBuildMarkup>();
    private NavMeshData data;
    private NavMeshDataInstance registration;

    private void Awake() => Instance = this;
    public void Rebuild() => Build();

    public void Build()
    {
        double start = Time.realtimeSinceStartupAsDouble;
        LastBuildSucceeded = false;
        LastRebindCount = 0;
        SourceCount = 0;
        NavMeshData candidate = null;
        NavMeshMovementAgent[] agents = null;
        try
        {
            Physics.SyncTransforms();
            Bounds bounds = CollectGeometry();
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = Radius;
            settings.agentHeight = Height;
            settings.agentSlope = 50f;
            settings.agentClimb = 0.35f;
            candidate = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (candidate == null) throw new InvalidOperationException("Cannot build station surface.");

            // Build first, then detach agents only for the short registration swap.
            agents = FindObjectsByType<NavMeshMovementAgent>();
            foreach (var agent in agents) agent.DetachForRebuild();
            if (registration.valid) registration.Remove();
            registration = NavMesh.AddNavMeshData(candidate);
            if (!registration.valid) throw new InvalidOperationException("Cannot register station surface.");
            var mesh = NavMesh.CalculateTriangulation();
            if (mesh.indices == null || mesh.indices.Length < 3)
                throw new InvalidOperationException("Station surface has zero triangles.");

            if (data != null) Destroy(data);
            data = candidate;
            candidate = null;
            SurfaceBounds = bounds;
            TriangleCount = mesh.indices.Length / 3;
            BuildCount++;
            LastBuildSucceeded = true;
        }
        catch (Exception error)
        {
            if (agents != null)
            {
                if (registration.valid) registration.Remove();
                if (data != null) registration = NavMesh.AddNavMeshData(data);
            }
            Debug.LogError($"NAVMESH_BUILD_FAIL sources={SourceCount} restored={IsBuilt} reason={error.Message}", this);
        }
        finally
        {
            if (candidate != null) Destroy(candidate);
            if (agents != null)
                foreach (var agent in agents)
                    if (agent.RebindAfterRebuild()) LastRebindCount++;
            LastBuildMs = (Time.realtimeSinceStartupAsDouble - start) * 1000.0;
        }
        if (LastBuildSucceeded)
            Debug.Log($"NAVMESH_BUILD_PASS sources={SourceCount} triangles={TriangleCount} rebound={LastRebindCount} elapsedMs={LastBuildMs:F2}");
    }

    private Bounds CollectGeometry()
    {
        bool found = false;
        Bounds bounds = default;
        foreach (var obstacle in FindObjectsByType<Collider>())
        {
            if (!obstacle.enabled || obstacle.isTrigger || obstacle.gameObject.layer != GeometryLayer ||
                obstacle.gameObject.scene != gameObject.scene) continue;
            if (found) bounds.Encapsulate(obstacle.bounds);
            else { bounds = obstacle.bounds; found = true; }
        }
        if (!found) throw new InvalidOperationException("No active layer 8 station colliders.");
        bounds.Expand(new Vector3(2f, 2f * Height, 2f));
        sources.Clear();
        NavMeshBuilder.CollectSources(bounds, GeometryMask, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
        for (int i = sources.Count - 1; i >= 0; --i)
        {
            var collider = sources[i].component as Collider;
            if (collider == null || collider.isTrigger || collider.gameObject.scene != gameObject.scene ||
                collider.GetComponentInParent<BathyalWinch>())
                sources.RemoveAt(i);
        }
        SourceCount = sources.Count;
        if (SourceCount == 0) throw new InvalidOperationException("No valid physics sources.");
        return bounds;
    }

    private void OnDestroy()
    {
        if (registration.valid) registration.Remove();
        if (data != null) Destroy(data);
        if (Instance == this) Instance = null;
    }
}
