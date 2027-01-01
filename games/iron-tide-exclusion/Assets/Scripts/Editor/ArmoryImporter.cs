using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class ArmoryImporter
{
    private const string Art = "Assets/Art/Armory/";


    [MenuItem("Iron Tide Exclusion/Art/Sync Prism and hands")]
    public static void Generate()
    {
        Convert(false);
        Convert(true);
        GenerateMagnet();
    }

    [MenuItem("Iron Tide Exclusion/Art/Sync Magnet and hands")]
    public static void GenerateMagnet() => Convert(false, true);

    private static void Convert(bool heavy, bool magnet = false)
    {
        string keyName = magnet ? "Magnet" : heavy ? "Caldera" : "PrismV2";
        string source = Art + (magnet ? "Magnet/" : heavy ? "Caldera/" : "") + keyName + ".fbx";
        string Output = "Assets/Resources/Station/" + keyName + ".prefab";
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(source);
        if (src == null) throw new InvalidOperationException("Armory FBX not imported");
        var importer = (ModelImporter)AssetImporter.GetAtPath(source);
        if (importer.animationType != ModelImporterAnimationType.Generic || importer.optimizeGameObjects)
            throw new InvalidOperationException("Rig requires generic, unoptimized bone hierarchy");
        Material coating = StationArtImporter.Standard("PrismSurface",Color.white,.4f,.62f,Color.white * 1.8f);
        StationArtImporter.AssignMaps(coating, Art+"Prism_Base.png", Art+"Prism_Metal.png", Art+"Prism_N.png",Art+"Prism_E.png");
        var casing = coating;
        if (heavy || magnet)
        {
            casing = StationArtImporter.Standard(keyName+"Surface",Color.white,.52f,.62f,
                Color.white * (magnet ? 1.4f : 1.6f));
            string root = Art+keyName+"/"+keyName+"_";
            StationArtImporter.AssignMaps(casing,root+"Base.png",root+"Metal.png",root+"N.png",root+"E.png");
        }
        var lens = StationArtImporter.Standard("PrismLens",new Color(.12f,.7f,.85f,.085f),0f,.35f);
        lens.SetFloat("_Mode",2);
        lens.SetOverrideTag("RenderType","Transparent");
        lens.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
        lens.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
        lens.SetInt("_ZWrite",0);
        lens.DisableKeyword("_ALPHATEST_ON");
        lens.EnableKeyword("_ALPHABLEND_ON");
        lens.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        lens.renderQueue = (int)RenderQueue.Transparent;
        var rig = new GameObject(keyName);
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(src);
            instance.transform.SetParent(rig.transform,false);
            var nodes = new Dictionary<string,Transform>();
            foreach(var t in instance.GetComponentsInChildren<Transform>(true)) nodes[t.name] = t;
            foreach (var name in new []{"Muzzle","Sight","Reticle","Breech","Display","DisplayRight","DisplayTop","Magazine","Bolt","SupportHand","TriggerHand","Trigger"})
                if(!nodes.ContainsKey(name)) throw new InvalidOperationException("Rig marker absent " + name);

            var direction = nodes["Muzzle"].position - nodes["Breech"].position;
            var upper = nodes["Sight"].position - nodes["Breech"].position;
            instance.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(direction, upper)) * instance.transform.rotation;
            var origin = nodes["Breech"].position - Vector3.up * (heavy ? .046f : .04f);
            instance.transform.position -= origin;
            if (Mathf.Abs(direction.magnitude - (heavy ? .453f : .521f)) > .008f || nodes["SupportHand"].position.x >= 0f ||
                nodes["TriggerHand"].position.x <= 0f || Mathf.Abs(nodes["Sight"].position.y - (heavy ? .134f : .125f)) > .002f)
                throw new InvalidOperationException($"Incorrect rig units or parity. Forward={direction}, sight={nodes["Sight"].position:F5}, support={nodes["SupportHand"].position:F4}");
            int count = 0, hands = 0, triangles = 0;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var key = renderer.sharedMaterial.name;
                if (key != "PrismLens" && key != "PrismSurface" && key != keyName+"Surface")
                    throw new InvalidOperationException("Unbound weapon surface " + key);
                renderer.sharedMaterial = key == "PrismLens" ? lens : key == "PrismSurface" ? coating : casing;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                Mesh mesh;
                if (renderer is SkinnedMeshRenderer skin)
                {
                    hands++;
                    skin.updateWhenOffscreen = true;
                    mesh = skin.sharedMesh;
                    Debug.Log($"ARMORY_SKIN {renderer.name} bones={skin.bones.Length} bounds={renderer.bounds}");
                    if(skin.bones.Length < 17 || Array.Exists(skin.bones,b => b == null))
                        throw new InvalidOperationException("Incomplete hand skeleton " + renderer.name);
                }
                else mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                for (int j = 0; j < mesh.subMeshCount; j++) triangles += (int)mesh.GetIndexCount(j) / 3;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                count++;
            }
            if (heavy && (!nodes.ContainsKey("Pump") || !nodes.ContainsKey("MuzzleLeft") || !nodes.ContainsKey("MuzzleRight")))
                throw new InvalidOperationException("Missing double rail assembly");
            if (magnet && (!nodes.ContainsKey("CapacitorL") || !nodes.ContainsKey("CapacitorR") ||
                !nodes.TryGetValue("ChargeHalo_Mesh", out var halo) ||
                !halo.TryGetComponent<Renderer>(out var indicator) || indicator.sharedMaterial != casing ||
                casing.renderQueue >= 3000 || !casing.HasProperty("_EmissionColor")))
                throw new InvalidOperationException("Missing M6 charge parts or opaque indicator");
            if (count < (heavy ? 10 : 8) || hands != 2 || triangles < (heavy ? 98000 : 65000)) throw new InvalidOperationException("Incomplete weapon rig");
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            var nestedAnimator = instance.GetComponent<Animator>();
            if (nestedAnimator) Object.DestroyImmediate(nestedAnimator);
            rig.AddComponent<PrismActuator>().SetClip(PrismClipBaker.Bake(rig.transform,nodes,heavy,
                magnet ? "MagnetReload" : null));
            Debug.Log($"ARMORY_IMPORT {keyName} meshes={count} tris={triangles} hands={hands} muzzle={nodes["Muzzle"].position:F4} sight={nodes["Sight"].position:F4} left={nodes["SupportHand"].position:F4} bolt={nodes["Bolt"].position:F4}");
            if(!PrefabUtility.SaveAsPrefabAsset(rig,Output)) throw new InvalidOperationException("Unable to save Prism rig");
            if (magnet) MagnetProfile.Install();
            else SaveProfile(keyName,Output,heavy);
            AssetDatabase.SaveAssets();
        }
        finally { Object.DestroyImmediate(rig); }
    }
    private static void SaveProfile(string id,string modelPath,bool heavy)
    {
        string path = "Assets/Resources/Station/" + id + "Spec.asset";
        var spec = AssetDatabase.LoadAssetAtPath<WeaponProfile>(path);
        if (spec == null)
        {
            spec = ScriptableObject.CreateInstance<WeaponProfile>();
            spec.displayName = heavy ? "熔炉" : "棱镜";
            spec.designation = heavy ? "CALDERA  /  B9" : "PRISM  /  P7";
            spec.hipPosition = heavy ? new Vector3(.174f,-.190f,.355f) : new Vector3(.188f,-.208f,.318f);
            spec.aimPosition = heavy ? new Vector3(0,-.134f,.335f) : new Vector3(0,-.125f,.294f);
            spec.reloadOffset = heavy ? new Vector3(-.004f,.08f,.065f) : new Vector3(-.008f,.056f,.057f);
            spec.reloadEuler = heavy ? new Vector3(-11,-14,-30) : new Vector3(-9,-13,-26);
            spec.capacity = heavy ? 8 : 30;
            spec.startingReserve = heavy ? 32 : 120;
            spec.interval = heavy ? .76f : .125f;
            spec.reloadSeconds = heavy ? 1.86f : 1.15f;
            spec.projectiles = heavy ? 9 : 1;
            spec.damage = heavy ? 19f : 34f;
            spec.falloffStart = heavy ? 5.5f : 38f;
            spec.reach = heavy ? 24f : 90f;
            spec.spread = heavy ? 4.85f : 0f;
            spec.noiseRadius = heavy ? 38f : 26f;
            spec.recoil = heavy ? 1.95f : 1f;
            spec.trail = heavy ? new Color(1f,.54f,.14f) : new Color(.3f,.95f,1f);
            AssetDatabase.CreateAsset(spec,path);
        }
        spec.viewModel = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (!spec.IsValid) throw new InvalidOperationException("Invalid weapon data " + id);
        EditorUtility.SetDirty(spec);
    }
}
