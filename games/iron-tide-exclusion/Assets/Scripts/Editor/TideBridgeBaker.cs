using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>One shared draw per visible bridge section and pass. Collision remains in TideLayoutBaker.</summary>
public static class TideBridgeBaker
{
    const string Base = "Assets/Art/Foundry/";
    const string Kit = "Assets/Resources/Station/FoundryTideBridge.prefab";
    const string Id = "FoundryTideBridge";
    static readonly string[] Slots = { "Gunmetal", "Patina", "Lens", "Steel", "Chalk", "Oxide", "Wick" };
    static readonly string[] Variants = { "", "Mid", "Far" };
    static readonly int[] Counts = { 11468, 2604, 676 };
    static readonly float[] Levels = { .66f, .31f, .0001f };

    static T Require<T>(string path) where T : Object
    {
        T item = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!item) throw new InvalidOperationException("Missing bridge dependency " + path);
        return item;
    }

    static Material Palette()
    {
        var shader = Require<Shader>(Base + "TideBridge.shader");
        if (ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("Bridge shader failed. Inspect the compiler messages for " + shader.name);
        const string path = Base + "TideBridgeShared.mat";
        var combined = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!combined)
        {
            combined = new Material(shader) { name = "TideBridgeShared" };
            AssetDatabase.CreateAsset(combined, path);
        }
        if (combined.shader != shader) combined.shader = shader;
        combined.enableInstancing = true;
        for (int i = 0; i < Slots.Length; i++)
        {
            var source = Require<Material>("Assets/Art/Integrated/FND_" + Slots[i] + ".mat");
            if (Slots[i] == "Wick")
            {
                combined.SetColor("_LampColor", source.color);
                combined.SetColor("_LampEmission", source.GetColor("_EmissionColor"));
                combined.SetVector("_LampPBR", new Vector4(source.GetFloat("_Metallic"),
                    source.GetFloat("_Glossiness"), 0f, 0f));
                continue;
            }
            void Assign(string property, string output)
            {
                Texture tex = source.GetTexture(property);
                if (!tex || tex.wrapMode != TextureWrapMode.Repeat)
                    throw new InvalidOperationException("Bad bridge map " + source.name + "/" + property);
                combined.SetTexture(output + i, tex);
            }
            Assign("_MainTex", "_Layer");
            Assign("_MetallicGlossMap", "_Metal");
            Assign("_BumpMap", "_Normal");
            combined.SetColor("_Tint" + i, source.color);
            combined.SetVector("_Scales" + i, new Vector4(source.GetFloat("_BumpScale"),
                source.GetFloat("_GlossMapScale"), 0f, 0f));
        }
        EditorUtility.SetDirty(combined);
        return combined;
    }

    static Mesh Merge(int lod)
    {
        var src = Require<GameObject>(Base + Id + Variants[lod] + ".fbx");
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var surface = new List<Vector2>();
        var slots = new List<Vector2>();
        var triangles = new List<int>();
        int used = 0;
        foreach (var filter in src.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh part = filter.sharedMesh;
            int slot = Array.FindIndex(Slots, key => filter.name.EndsWith("_" + key, StringComparison.Ordinal));
            if (slot < 0 || (used & (1 << slot)) != 0 || !part || part.subMeshCount != 1)
                throw new InvalidOperationException("Unexpected bridge source " + filter.name);
            used |= 1 << slot;
            int offset = points.Count;
            var matrix = filter.transform.localToWorldMatrix;
            var inverseTranspose = matrix.inverse.transpose;
            bool negative = matrix.determinant < 0;
            // Read the editor's source buffers without toggling model readability or changing its import settings.
            using var snapshot = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(part);
            var mesh = snapshot[0];
            var count = mesh.vertexCount;
            using var p = new NativeArray<Vector3>(count, Allocator.Temp);
            using var n = new NativeArray<Vector3>(count, Allocator.Temp);
            using var t = new NativeArray<Vector4>(count, Allocator.Temp);
            using var uv = new NativeArray<Vector2>(count, Allocator.Temp);
            using var idx = new NativeArray<int>(mesh.GetSubMesh(0).indexCount, Allocator.Temp);
            mesh.GetVertices(p);
            mesh.GetNormals(n);
            mesh.GetTangents(t);
            mesh.GetUVs(0, uv);
            mesh.GetIndices(idx, 0);
            for (int j = 0; j < count; j++)
            {
                points.Add(matrix.MultiplyPoint3x4(p[j]));
                normals.Add(inverseTranspose.MultiplyVector(n[j]).normalized);
                Vector3 v = matrix.MultiplyVector(t[j]).normalized;
                tangents.Add(new Vector4(v.x, v.y, v.z, negative ? -t[j].w : t[j].w));
                surface.Add(uv[j]);
                slots.Add(new Vector2(slot, 0f));
            }
            for (int j = 0; j < idx.Length; j += 3)
            {
                triangles.Add(offset + idx[j]);
                triangles.Add(offset + idx[j + (negative ? 2 : 1)]);
                triangles.Add(offset + idx[j + (negative ? 1 : 2)]);
            }
        }
        if (used != (1 << Slots.Length) - 1 || triangles.Count != Counts[lod] * 3)
            throw new InvalidOperationException("Wrong bridge surface count or triangles in LOD " + lod);
        string name = Id + "LOD" + lod;
        string path = Base + name + ".asset";
        var result = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool fresh = !result;
        if (fresh) result = new Mesh { name = name };
        else result.Clear(false);
        result.indexFormat = points.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        result.SetVertices(points);
        result.SetNormals(normals);
        result.SetTangents(tangents);
        result.SetUVs(0, surface);
        result.SetUVs(3, slots);
        result.SetTriangles(triangles, 0, true);
        var bounds = result.bounds;
        if ((bounds.size - new Vector3(6, .46f, 4.5f)).sqrMagnitude > .000004f ||
            (bounds.center - new Vector3(0, -.23f, 0)).sqrMagnitude > .000004f ||
            !result.HasVertexAttribute(VertexAttribute.TexCoord3))
            throw new InvalidOperationException("Bad bridge local bounds or layer stream " + name + " " + bounds);
        if (fresh) AssetDatabase.CreateAsset(result, path);
        EditorUtility.SetDirty(result);
        return result;
    }

    public static void Bake()
    {
        var palette = Palette();
        var root = new GameObject(Id);
        try
        {
            var group = root.AddComponent<LODGroup>();
            var levels = new LOD[Levels.Length];
            for (int i = 0; i < Levels.Length; i++)
            {
                var mesh = Merge(i);
                var child = new GameObject(mesh.name);
                child.transform.SetParent(root.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = palette;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                levels[i] = new LOD(Levels[i], new Renderer[] { renderer });
            }
            group.SetLODs(levels);
            group.fadeMode = LODFadeMode.None;
            group.localReferencePoint = new Vector3(0f, -.23f, 0f);
            group.size = 4.5f;
            if (!PrefabUtility.SaveAsPrefabAsset(root, Kit))
                throw new InvalidOperationException("Could not save " + Kit);
            Debug.Log("BRIDGE_LOD meshes=3 visible=1 triangles=11468/2604/676 shared=1 slots=7 " +
                "levels=.66/.31/.0001 size=4.5m instanced=true sourceMaps=true");
        }
        finally { Object.DestroyImmediate(root); }
    }
}
