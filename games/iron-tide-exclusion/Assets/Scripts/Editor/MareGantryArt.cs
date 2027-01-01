using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Resurface just the two linked gantries. No ship, launch path or collision edits.</summary>
public static class MareGantryArt
{
    const string Id = "FoundryDockCrane";
    const string Output = "Assets/Resources/Station/" + Id + ".prefab";

    [MenuItem("Iron Tide Exclusion/Art/Sync Mare gantries only")]
    public static void Bake()
    {
        Import();
        var deck = AssetDatabase.LoadAssetAtPath<GameObject>(DockLayoutBaker.AssetPath);
        if (!deck) return;
        var anchors = new SerializedObject(deck.GetComponent<MareDeck>()).FindProperty("trolleys");
        if (anchors.arraySize != 2) throw new InvalidOperationException("Both hoists required");
        for (int i=0; i<2; i++)
            if (!(anchors.GetArrayElementAtIndex(i).objectReferenceValue is Transform t) || t.name != "DockTrolley")
                throw new InvalidOperationException("Missing linked hoist " + i);
        var yard = deck.transform.Find("02   Cargo apron");
        var fixtures = deck.transform.Find("03   Gantries and flight systems");
        ApronDressing.Refresh(yard, fixtures);
        Debug.Log("MARE_GANTRY_READY two trolleys and registered route paint");
    }

    internal static void Import()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Foundry/" + Id + ".fbx");
        if (!source) throw new InvalidOperationException("Missing " + Id);
        var palette = new Dictionary<string, Material>();
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(Output);
        var root = exists ? PrefabUtility.LoadPrefabContents(Output) : new GameObject(Id);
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
            int triangles = 0, carriages = 0, lenses = 0;
            var renderers = model.GetComponentsInChildren<MeshRenderer>(true);
            var bounds = new Bounds();
            foreach (var renderer in renderers)
            {
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer);
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var slots = original.sharedMaterials;
                bool moving = renderer.name == "DockTrolley";
                if (!mesh || mesh.subMeshCount != slots.Length)
                    throw new InvalidOperationException("Missing gantry submeshes");
                if (moving)
                {
                    var point = root.transform.InverseTransformPoint(renderer.transform.position);
                    if ((point-new Vector3(-1.014f,8.429f,0)).sqrMagnitude > .000004f)
                        throw new InvalidOperationException("Mare trolley pivot moved " + point);
                    carriages++;
                }
                if (triangles == 0) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                for (int i=0; i<slots.Length; i++)
                {
                    string key = slots[i].name;
                    if (!moving && key == "FND_Seal")
                    {
                        if (!mesh.HasVertexAttribute(VertexAttribute.Color) ||
                            !mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                            throw new InvalidOperationException("Missing CabinLens or Joint_Wear");
                        key = "FND_Fittings";
                        lenses++;
                    }
                    if (!palette.TryGetValue(key,out var mat)) palette.Add(key,mat=Finish(key));
                    FoundryFinish.CheckMesh(mesh,mat);
                    slots[i]=mat;
                    triangles+=(int)mesh.GetIndexCount(i)/3;
                }
                renderer.sharedMaterials=slots;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            if (carriages!=1 || lenses!=1 || triangles<24000 || triangles>132054 ||
                bounds.size.y<11f || bounds.size.y>12f || root.GetComponentInChildren<Collider>(true))
                throw new InvalidOperationException($"Gantry assembly triangles={triangles} bounds={bounds}");
            if (!PrefabUtility.SaveAsPrefabAsset(root,Output)) throw new InvalidOperationException("Cannot save "+Output);
            Debug.Log($"ART_IMPORT {Id} triangles={triangles} meshes={renderers.Length} {bounds}");
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
    }

    private static Material Finish(string key)
    {
        bool optical = key == "FND_Fittings";
        var source=HeliosLayoutBaker.Material(optical ? "FND_Seal" : key);
        Color tint;
        float gloss;
        switch (key)
        {
            case "FND_Ember": tint=new Color(1.978f,1.497f,.571f); gloss=1.163f; break;
            case "FND_Ochre": tint=new Color(1.528f,1.32f,.654f); gloss=1.34f; break;
            case "FND_Ash": tint=new Color(1.51f,1.493f,1.39f); gloss=1.174f; break;
            case "FND_Nickel": tint=new Color(1.326f,1.287f,1.235f); gloss=1.003f; break;
            case "FND_Forge": tint=new Color(1.164f,1.128f,1.117f); gloss=1.135f; break;
            case "FND_Fittings": tint=Color.white; gloss=1; break;
            default: return source;
        }
        string id="MareGantry_"+key.Substring(4);
        string path="Assets/Art/Integrated/"+id+".mat";
        var shader=optical ? Shader.Find("Iron Tide/Mare crane fittings") : source.shader;
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Missing crane finish "+id);
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat=new Material(shader) { name=id };
            AssetDatabase.CreateAsset(mat,path);
        }
        if (mat.shader!=shader) mat.shader=shader;
        if (optical)
        {
            foreach (string channel in new[]{"_MainTex","_MetallicGlossMap","_BumpMap"})
                mat.SetTexture(channel,source.GetTexture(channel));
            mat.enableInstancing=true;
        }
        else
        {
            mat.CopyPropertiesFromMaterial(source);
            mat.color=tint;
            mat.SetFloat("_GlossMapScale",gloss);
            if (key=="FND_Ember")
            {
                mat.SetFloat("_Reveal",.628f);
                mat.SetFloat("_Cavity",.565f);
            }
        }
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);
        return mat;
    }
}
