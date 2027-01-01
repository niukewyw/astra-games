using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Installs the carriage independently from the airborne and ground patrols.</summary>
public static class R04Importer
{
    const string Source = "Assets/Art/Sentinels/R04/";
    const string Destination = "Assets/Resources/Station/SentryR04.prefab";
    const string Surface = "Assets/Art/Integrated/SentinelPatrolSurface.mat";
    const int PartCount = 12;

    [MenuItem("Iron Tide Exclusion/Art/Sync R-04 carriage")]
    public static void Generate()
    {
        // The sentinel pass owns this atlas. This importer only references it.
        var material = AssetDatabase.LoadAssetAtPath<Material>(Surface);
        if (!material || !material.mainTexture)
            throw new InvalidOperationException("Run SentinelImporter.Generate before R04Importer.Generate");
        var root = new GameObject("SentryR04");
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Read(0));
            model.transform.SetParent(root.transform, false);
            var nodes = model.GetComponentsInChildren<Transform>(true);
            Check(nodes, "Seat", Vector3.zero);
            Check(nodes, "AxisRight", Vector3.right);
            Check(nodes, "AxisUp", Vector3.up);
            Check(nodes, "AxisForward", Vector3.forward);
            Check(nodes, "Traverse", Vector3.down * .262f);
            Check(nodes, "Head", Vector3.down * 1.15f);
            Check(nodes, "WeakL", new Vector3(-.49f, -1.19f, .05f));
            Check(nodes, "WeakR", new Vector3( .49f, -1.19f, .05f));
            Check(nodes, "EyeFocus", new Vector3(0, -1.15f, .46f));
            Check(nodes, "Muzzle", new Vector3(.18f, -1.36f, .47f));
            if (model.GetComponentInChildren<Collider>(true))
                throw new InvalidOperationException("R04 source contains a gameplay collider");

            var primary = Collect(model);
            var levels = new LOD[3];
            float[] threshold = { .21f, .074f, .008f };
            int previous = int.MaxValue;
            for (int level = 0; level < levels.Length; ++level)
            {
                var parts = level == 0 ? primary : Collect(Read(level));
                Renderer[] renderers = new Renderer[PartCount];
                int count = 0, triangles = 0;
                foreach (var pair in primary)
                {
                    var mesh = parts[pair.Key].sharedMesh;
                    var renderer = level == 0
                        ? pair.Value.GetComponent<MeshRenderer>()
                        : AddDetail(pair.Value, mesh, level);
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = level < 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (level == 0) PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    renderers[count++] = renderer;
                    triangles += (int)mesh.GetIndexCount(0) / 3;
                }
                if (triangles >= previous || triangles < 4500 || (level == 0 && triangles < 35000))
                    throw new InvalidOperationException($"R04 level {level} invalid detail {triangles}");
                levels[level] = new LOD(threshold[level], renderers);
                previous = triangles;
                Debug.Log($"R04_LOD level={level} parts={count} triangles={triangles} threshold={threshold[level]}");
            }
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.RecalculateBounds();
            if (group.size < 1.55f || group.size > 2.2f)
                throw new InvalidOperationException($"R04 incorrect object size {group.size}");
            if (!PrefabUtility.SaveAsPrefabAsset(root, Destination))
                throw new InvalidOperationException("Failed to save " + Destination);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static GameObject Read(int level)
    {
        string path = Source + "R04" + (level > 0 ? "_LOD" + level : "") + ".fbx";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!asset) throw new InvalidOperationException("Missing " + path);
        return asset;
    }

    static void Check(Transform[] nodes, string name, Vector3 expected)
    {
        var point = Array.Find(nodes, x => x.name == name);
        if (!point || Vector3.Distance(point.position, expected) > .0005f)
            throw new InvalidOperationException($"R04 invalid mount {name}: {point?.position} expected {expected}");
    }

    static Dictionary<string, MeshFilter> Collect(GameObject model)
    {
        var parts = new Dictionary<string, MeshFilter>(StringComparer.Ordinal);
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (!mesh || mesh.subMeshCount != 1 || !mesh.HasVertexAttribute(VertexAttribute.Normal)
                || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) || !filter.GetComponent<MeshRenderer>())
                throw new InvalidOperationException("R04 missing surface attributes on " + filter.name);
            parts.Add(filter.name, filter);
        }
        if (parts.Count != PartCount)
            throw new InvalidOperationException($"R04 expected {PartCount} parts, found {parts.Count}");
        return parts;
    }

    static MeshRenderer AddDetail(MeshFilter primary, Mesh mesh, int level)
    {
        Transform src = primary.transform;
        var detail = new GameObject(primary.name + "_LOD" + level);
        detail.transform.SetParent(src.parent, false);
        detail.transform.SetLocalPositionAndRotation(src.localPosition, src.localRotation);
        detail.transform.localScale = src.localScale;
        detail.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = detail.AddComponent<MeshRenderer>();
        if (Vector3.Distance(renderer.bounds.center, primary.GetComponent<MeshRenderer>().bounds.center) > .075f)
            throw new InvalidOperationException("R04 LOD anchor moved for " + detail.name);
        return renderer;
    }
}
