using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Single-asset sync of both rotors, the fixed return sight and the sump optics.</summary>
public static class TideSpindleArt
{
    const string Id = "FoundryTideSpindle";
    const string Prefab = "Assets/Resources/Station/" + Id + ".prefab";
    const string Materials = "Assets/Art/Integrated/";
    const string Flow = "Assets/Art/Foundry/Surfaces/TideOptics.png";

    [MenuItem("Iron Tide Exclusion/Art/Sync tidal spindle only")]
    public static void Bake()
    {
        Import();
        var layout = AssetDatabase.LoadAssetAtPath<GameObject>(TideLayoutBaker.AssetPath);
        if (!layout) return;
        var deck = layout.GetComponent<TideDeck>();
        deck.ValidateDeck();
        if (!deck.Ring || deck.Ring.name != "TideRingHigh" ||
            (deck.Ring.position - new Vector3(0,6.54f,0)).sqrMagnitude > .000004f)
            throw new InvalidOperationException("High rotor anchor changed");
        Debug.Log("TIDE_SPINDLE_READY two rotor pivots, coolant and control links intact");
    }

    internal static void Import()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Foundry/" + Id + ".fbx");
        var field = AssetDatabase.LoadAssetAtPath<Texture2D>(Flow);
        var importer = AssetImporter.GetAtPath(Flow) as TextureImporter;
        if (!source || !field || !importer || importer.sRGBTexture || field.mipmapCount != 10 ||
            field.width != 512 || field.height != 512 || field.wrapMode != TextureWrapMode.Repeat)
            throw new InvalidOperationException("Invalid tidal optical data or FBX");
        var glass = Optics("TideSight", "Iron Tide/Return sight glass", field);
        Optics("Coolant", "Iron Tide Exclusion/Circulation", field);
        var palette = new Dictionary<string,Material> { {"FND_CryoGlass", glass} };
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        var root = exists ? PrefabUtility.LoadPrefabContents(Prefab) : new GameObject(Id);
        try
        {
            var model = root.transform.Find(Id + "_Model");
            if (!model)
            {
                model = ((GameObject)PrefabUtility.InstantiatePrefab(source, root.transform)).transform;
                model.name = Id + "_Model";
            }
            if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(model.gameObject) != source)
                throw new InvalidOperationException("Unexpected source for " + Id);

            int triangles = 0, glassParts = 0;
            var renderers = model.GetComponentsInChildren<MeshRenderer>(true);
            var bounds = new Bounds();
            foreach (var renderer in renderers)
            {
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer);
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var slots = original.sharedMaterials;
                if (!mesh || mesh.subMeshCount != slots.Length)
                    throw new InvalidOperationException("Incomplete rotary mesh " + renderer.name);
                if (triangles == 0) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                for (int i = 0; i < slots.Length; i++)
                {
                    string key = slots[i].name;
                    if (!palette.TryGetValue(key, out var material))
                        palette.Add(key, material = Surface(key));
                    if (material == glass) glassParts++;
                    slots[i] = material;
                    FoundryFinish.CheckMesh(mesh, material);
                    triangles += (int)mesh.GetIndexCount(i) / 3;
                }
                renderer.sharedMaterials = slots;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            if (glassParts != 1 || triangles < 105000 || triangles > 108428 ||
                bounds.size.y < 11.95f || bounds.size.y > 11.97f || root.GetComponentInChildren<Collider>(true))
                throw new InvalidOperationException($"Unexpected rotary assembly {bounds} triangles={triangles}");
            if (!PrefabUtility.SaveAsPrefabAsset(root, Prefab))
                throw new InvalidOperationException("Cannot save " + Prefab);
            Debug.Log($"ART_IMPORT {Id} triangles={triangles} meshes={renderers.Length} {bounds}");
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
        TideArt.VerifyControls("Spindle", ("TideRingLow", Vector3.up * 3.30f),
            ("TideRingHigh", Vector3.up * 8.07f), ("Signal_TideSpindle", Vector3.zero));
    }

    static Material Optics(string id, string shaderName, Texture2D field)
    {
        var shader = Shader.Find(shaderName);
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Invalid " + shaderName);
        string path = Materials + id + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(shader) { name = id };
            AssetDatabase.CreateAsset(mat,path);
        }
        if (mat.shader != shader) mat.shader = shader;
        mat.SetTexture("_Flow",field);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);
        return mat;
    }

    static Material Surface(string key)
    {
        var source = HeliosLayoutBaker.Material(key);
        Color tint;
        float gloss, relief, reveal;
        switch (key)
        {
            case "FND_Copper": tint = new Color(1.51f,.986f,.802f); gloss = 1.21f; relief = .32f; reveal = .085f; break;
            case "FND_Nickel": tint = new Color(1.41f,1.419f,1.398f); gloss = 1.013f; relief = .801f; reveal = .33f; break;
            case "FND_Ash": tint = new Color(.173f,.818f,.851f); gloss = 1.296f; relief = .72f; reveal = .84f; break;
            case "FND_Forge": tint = new Color(1.125f,1.159f,1.173f); gloss = 1.123f; relief = .908f; reveal = .65f; break;
            case "FND_Brine": tint = new Color(.932f,1.08f,1.127f); gloss = 1.18f; relief = .79f; reveal = .74f; break;
            default: return source;
        }
        string id = "TideSpindle_" + key.Substring(4);
        string path = Materials + id + ".mat";
        var finish = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!finish)
        {
            finish = new Material(source) { name = id };
            AssetDatabase.CreateAsset(finish,path);
        }
        else
        {
            finish.shader = source.shader;
            finish.CopyPropertiesFromMaterial(source);
        }
        finish.color = tint;
        finish.SetFloat("_GlossMapScale",gloss);
        finish.SetFloat("_BumpScale",relief);
        finish.SetFloat("_Reveal",reveal);
        EditorUtility.SetDirty(finish);
        AssetDatabase.SaveAssetIfDirty(finish);
        return finish;
    }
}
