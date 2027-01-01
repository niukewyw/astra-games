using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Local Helios press sync. Keep the nested Pulse_Core file ID and the station collider.</summary>
public static class HeliosPressArt
{
    private const string Body = "FoundryHeliosCore";
    private const string Feed = "FoundryHeliosFeed";
    private const string Output = "Assets/Resources/Station/" + Body + ".prefab";

    [MenuItem("Iron Tide Exclusion/Art/Sync Helios press only")]
    public static void Bake()
    {
        Import();
        var deck = HeliosLayoutBaker.Material("DeckSteel");
        Floor(deck);
        AssetDatabase.SaveAssetIfDirty(deck);

        // Existing layouts keep a serialized pointer to this nested renderer.
        var layout = AssetDatabase.LoadAssetAtPath<GameObject>(HeliosLayoutBaker.Path);
        if (!layout) return;
        var station = layout.GetComponent<HeliosStation>();
        var pulse = new SerializedObject(station).FindProperty("corePulse").objectReferenceValue as MeshRenderer;
        if (!pulse || pulse.name != "Pulse_Core" ||
            !pulse.transform.IsChildOf(layout.transform) || pulse.sharedMaterial.name != "FND_Cyan")
            throw new InvalidOperationException("Missing nested press signal in HeliosDeck");
        Debug.Log("HELIOS_PRESS_READY station signal bound, no layout bake");
    }

    internal static void Floor(Material deck)
    {
        // Keep the registered wear sheet, UV scale and lane path. Only this room
        // receives the burnished zinc finish and refreshed safety paint.
        deck.color = new Color(.416f, .415f, .411f);
        deck.SetColor("_Trim", new Color(.916f, .559f, .178f));
        deck.SetFloat("_BaseSmoothness", .661f);
        deck.EnableKeyword("HELIOS_PRESS_REFLECTION");
        EditorUtility.SetDirty(deck);
    }

    internal static void Import()
    {
        var materials = new Dictionary<string, Material>();
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(Output);
        var root = exists ? PrefabUtility.LoadPrefabContents(Output) : new GameObject(Body);
        try
        {
            Fit(root, Body, materials);
            Fit(root, Feed, materials);
            if (root.transform.childCount != 2 || root.GetComponentInChildren<Collider>(true))
                throw new InvalidOperationException("The Helios visual assembly must stay independent of the collider");
            if (!PrefabUtility.SaveAsPrefabAsset(root, Output))
                throw new InvalidOperationException("Cannot save " + Output);
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
    }

    private static void Fit(GameObject root, string id, Dictionary<string,Material> materials)
    {
        string path = "Assets/Art/Foundry/" + id + ".fbx";
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!source) throw new InvalidOperationException("Missing press part " + path);
        var model = root.transform.Find(id + "_Model");
        if (!model)
        {
            model = ((GameObject)PrefabUtility.InstantiatePrefab(source, root.transform)).transform;
            model.name = id + "_Model";
        }
        if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(model.gameObject) != source)
            throw new InvalidOperationException("Unexpected source for " + id);

        int triangles = 0, signals = 0;
        bool feed = id == Feed;
        var surfaces = model.GetComponentsInChildren<MeshRenderer>(true);
        var bounds = new Bounds();
        foreach (var renderer in surfaces)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer);
            if (!mesh || mesh.subMeshCount != 1 || !original || !original.sharedMaterial)
                throw new InvalidOperationException("Incomplete press mesh " + renderer.name);
            string key = original.sharedMaterial.name;
            if (!materials.TryGetValue(key, out var material))
                materials.Add(key, material = Finish(key));
            FoundryFinish.CheckMesh(mesh, material);
            bool signal = renderer.name == "Pulse_Core";
            if (signal != (key == "FND_Cyan")) throw new InvalidOperationException("Press signal mismatch " + key);
            if (signal) signals++;
            renderer.sharedMaterial = material;
            if (feed && key == "FND_Quartz") renderer.shadowCastingMode = ShadowCastingMode.Off;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            if (triangles == 0) bounds = renderer.bounds;
            else bounds.Encapsulate(renderer.bounds);
            triangles += (int)mesh.GetIndexCount(0) / 3;
        }
        bool correct = feed
            ? signals == 0 && triangles >= 4600 && bounds.min.y > 3.84f && bounds.max.y < 6.9f && materials.ContainsKey("FND_Quartz")
            : signals == 1 && triangles >= 40000 && materials.ContainsKey("FND_Copper") &&
              (bounds.size - new Vector3(1.35f, 4.25f, 8.5f)).sqrMagnitude < .00001f &&
              (bounds.center - new Vector3(0, 2.125f, 0)).sqrMagnitude < .00001f;
        if (!correct) throw new InvalidOperationException($"Invalid {id} triangles={triangles} bounds={bounds}");
        Debug.Log($"ART_IMPORT {id} triangles={triangles} meshes={surfaces.Length} {bounds}");
    }

    private static Material Finish(string key)
    {
        var original = HeliosLayoutBaker.Material(key);
        Color tint;
        float relief, gloss, reveal;
        switch (key)
        {
            case "FND_Forge":  tint = new Color(1.126f,1.11f,1.085f); relief = .99f; gloss = 1.086f; reveal = .66f; break;
            case "FND_Ember":  tint = new Color(1.605f,.638f,.539f); relief = .89f; gloss = 1.32f; reveal = .89f; break;
            case "FND_Ochre":  tint = new Color(1.435f,.928f,.449f); relief = .73f; gloss = 1.29f; reveal = .67f; break;
            case "FND_Copper": tint = new Color(1.48f,.962f,.679f); relief = .58f; gloss = 1.08f; reveal = .08f; break;
            case "FND_Ash":    tint = new Color(1.51f,1.45f,1.34f); relief = .62f; gloss = 1.21f; reveal = .13f; break;
            case "FND_Nickel": tint = new Color(1.39f,1.363f,1.325f); relief = .78f; gloss = 1.033f; reveal = .24f; break;
            case "FND_Quartz": tint = new Color(1f,.89f,.68f); relief = gloss = reveal = 0f; break;
            default: return original;
        }
        string name = "HeliosPress_" + key.Substring(4);
        string path = "Assets/Art/Integrated/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(original) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = original.shader;
            mat.CopyPropertiesFromMaterial(original);
        }
        mat.color = tint;
        if (key == "FND_Quartz")
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(2.86f, 1.87f, .87f));
        }
        else
        {
            mat.SetFloat("_BumpScale", relief);
            mat.SetFloat("_GlossMapScale", gloss);
            mat.SetFloat("_Reveal", reveal);
        }
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);
        return mat;
    }
}
