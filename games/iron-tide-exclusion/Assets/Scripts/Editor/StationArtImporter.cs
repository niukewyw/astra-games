using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Convert external source art into shared, independently editable Unity prefab variants.</summary>
public static class StationArtImporter
{
    private const string Materials = "Assets/Art/Integrated";
    private const string Foundry = "Assets/Art/Foundry/";
    private const string Kit = "Assets/Resources/Station";
    private static readonly Dictionary<string, Material> palette = new Dictionary<string, Material>();

    [MenuItem("Iron Tide Exclusion/Art/Sync station kit")]
    public static void Generate()
    {
        palette.Clear();
        Folder(Materials);
        Folder(Kit);
        foreach (var key in new[] { "Enamel", "Navy", "Amber", "Gunmetal", "Steel", "Lens" })
        {
            var tint = Standard("FND_" + key, Color.white, 0f, 0.5f);
            var path = Foundry + "Surfaces/FND_";
            AssignMaps(tint, path + key + "_BaseColor.png", path + key + "_MetallicGloss.png",
                path + (key == "Steel" || key == "Gunmetal" ? "Milled" : "Coating") + "_Normal.png");
        }
        Standard("FND_Cyan", new Color(.24f,.76f,.96f), .25f, .8f, new Color(.3f,1.34f,1.75f));
        Standard("FND_SoftStrip",new Color(.16f,.31f,.375f),.15f,.73f,new Color(.09f,.44f,.68f));
        var strata = AssetDatabase.LoadAssetAtPath<Shader>(Foundry+"LunarStrata.shader");
        if (!strata || ShaderUtil.ShaderHasError(strata))
            throw new InvalidOperationException("Lunar strata shader did not compile.");
        var impactFines=Texture(Foundry+"Surfaces/FND_ImpactFines.png",true);
        foreach (var key in new[] { "Regolith","Basalt" })
        {
            var rock=Standard("FND_"+key,Color.white,.02f,.16f);
            if (rock.shader!=strata) rock.shader=strata;
            rock.SetTexture("_ImpactFines",impactFines);
            rock.SetFloat("_Basalt",key=="Basalt"?1f:0f);
            string start=Foundry+"Surfaces/FND_"+key;
            AssignMaps(rock,start+"_BaseColor.png",start+"_MetallicGloss.png",start+"_Normal.png");
            rock.SetFloat("_GlossMapScale",.82f);
            rock.SetFloat("_BumpScale",key=="Basalt" ? .85f : .73f);
            EditorUtility.SetDirty(rock);
        }
        FoundryFinish.Register();
        ShoreWorks.Register(Convert);
        foreach (var name in new[] { "FoundryWallCooling", "FoundryCover", "FoundryWallSpine", "FoundryTruss" })
            Convert(Foundry + name + ".fbx", name, 10000, false);
        Convert(Foundry + "FoundryCeiling.fbx","FoundryCeiling",1000,false,.15f);
        HeliosPressArt.Import();
        Convert(Foundry + "FoundryEgress.fbx","FoundryEgress",8000,false,.85f);
        Convert(Foundry + "FoundryGateFrame.fbx","FoundryGateFrame",18000,false,4.5f);
        Convert(Foundry + "FoundryGateLeaf.fbx","FoundryGateLeaf",6000,false,3.08f);
        Convert(Foundry + "FoundryGateCowl.fbx","FoundryGateCowl",3500,false,1.85f,1.87f);
        Convert(Foundry+"FoundryCryoFrame.fbx","FoundryCryoFrame",24000,false,5.79f,5.81f);
        Convert(Foundry+"FoundryCryoLeaf.fbx","FoundryCryoLeaf",7000,false,2.78f,2.80f);
        Convert(Foundry+"FoundryCryoTank.fbx","FoundryCryoTank",36000,false,4.84f,4.86f);
        Convert(Foundry+"FoundryCryoCoupler.fbx","FoundryCryoCoupler",9000,false,1.67f,1.69f);
        Convert(Foundry+"FoundryCryoTail.fbx","FoundryCryoTail",3600,false,.53f,.55f);
        Convert(Foundry+"FoundryCryoTrolley.fbx","FoundryCryoTrolley",14000,false,1.16f,1.18f);
        Convert(Foundry+"FoundryCryoBreakbox.fbx","FoundryCryoBreakbox",15000,false,1.27f,1.29f);
        Convert(Foundry+"FoundryCryoHarness.fbx","FoundryCryoHarness",10500,false,5.32f,5.33f);
        foreach (var role in new[] { "Feed", "Drain", "Sync" })
        {
            Convert(Foundry+"FoundryCryo"+role+".fbx","FoundryCryo"+role,900,false,.37f,.39f);
            Convert(Foundry+"FoundryCryoSign"+role+".fbx","FoundryCryoSign"+role,450,false,.43f,.45f);
        }
        Convert(Foundry+"FoundryCryoGuard.fbx","FoundryCryoGuard",7000,false,1.23f,1.25f);
        Convert(Foundry+"FoundryCryoHeader.fbx","FoundryCryoHeader",7000,false,1.40f,1.42f);
        Convert(Foundry+"FoundryCryoDrop.fbx","FoundryCryoDrop",900,false,.35f,.37f);
        foreach (var name in new[] { "FoundryBench", "FoundryRescueCart", "FoundryArchive" })
            Convert(Foundry + name + ".fbx",name,12000,false);
        Convert(Foundry+"FoundryMare.fbx","FoundryMare",35000,false,15f,26f);
        Convert(Foundry+"FoundryScarp.fbx","FoundryScarp",5000,false,5.9f,7.1f);
        MareGantryArt.Import();
        FlightFinish.Register();
        Convert(Foundry+"FoundryDockSkiff.fbx","FoundryDockSkiff",24000,false,4.5f);
        Convert(Foundry+"FoundryDockRail.fbx","FoundryDockRail",5400,false,2.3f);
        Convert(Foundry+"FoundryDockAirlock.fbx","FoundryDockAirlock",25000,false,4.72f);
        Convert(Foundry+"FoundryCell.fbx","FoundryCell",16000,false,1.6f);
        Convert(Foundry+"FoundryConsole.fbx","FoundryConsole",8500,false,2f);
        Convert(Foundry+"FoundryDockCraneID12.fbx","FoundryDockCraneID12",1400,false,.1f,11.5f);
        Convert(Foundry+"FoundryDockSkiffID72.fbx","FoundryDockSkiffID72",1350,false,.1f,4.7f);
        Convert(Foundry+"FoundrySupply.fbx","FoundrySupply",19000,false,2f);
        Convert(Foundry+"FoundryDockPort.fbx","FoundryDockPort",10000,false,1.9f);
        Convert(Foundry+"FoundryDockCradle.fbx","FoundryDockCradle",9100,false,.16f);
        Convert(Foundry+"FoundryDockBaffle.fbx","FoundryDockBaffle",10000,false,.98f);
        Convert(Foundry+"FoundryWaveReceiver.fbx","FoundryWaveReceiver",7000,false,.88f,.91f);
        HabArt.Import(Convert);
        CryoArt.Import(Convert);
        TideArt.Import(Convert);
        KitArt.Import(Convert);
        AssetDatabase.SaveAssets();
    }

    private static void Folder(string path)
    {
        int cut = path.LastIndexOf('/');
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(path.Substring(0, cut), path.Substring(cut + 1));
    }

    public static Texture2D Texture(string path, bool linear, bool normal = false)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("Missing source texture " + path);
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != type || (!normal && importer.sRGBTexture == linear)
            || importer.anisoLevel < 4 || importer.mipmapEnabled == false || importer.alphaIsTransparency
            || importer.textureCompression != TextureImporterCompression.CompressedHQ)
        {
            importer.textureType = type;
            if (!normal) importer.sRGBTexture = !linear;
            importer.anisoLevel = 8;
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = false;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    public static Material Standard(string key, Color color, float metal, float smooth, Color emission = default)
    {
        string path = Materials + "/" + key + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(Shader.Find("Standard")) { name = key };
            AssetDatabase.CreateAsset(material, path);
        }
        material.color = color;
        material.enableInstancing = true;
        material.SetFloat("_Metallic", metal);
        material.SetFloat("_Glossiness", smooth);
        if (emission.maxColorComponent > 0)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        palette[key] = material;
        EditorUtility.SetDirty(material);
        return material;
    }

    public static void AssignMaps(Material target, string color, string metal, string normals, string emission = null)
    {
        target.mainTexture = Texture(color, false);
        target.SetTexture("_MetallicGlossMap", Texture(metal, true));
        target.SetFloat("_GlossMapScale", 1f);
        target.EnableKeyword("_METALLICGLOSSMAP");
        target.SetTexture("_BumpMap", Texture(normals, true, true));
        target.SetFloat("_BumpScale", 1f);
        target.EnableKeyword("_NORMALMAP");
        if (emission != null)
        {
            target.SetTexture("_EmissionMap", Texture(emission, false));
            target.EnableKeyword("_EMISSION");
        }
        EditorUtility.SetDirty(target);
    }

    private static void Convert(string file, string name, int triangleFloor, bool yUpMesh, float minHeight = 1f, float maxHeight = 6f)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(file);
        if (source == null) throw new InvalidOperationException("Missing FBX " + file);
        var root = new GameObject(name);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
            model.transform.SetParent(root.transform, false);
            model.name = name + "_Model";
            if (yUpMesh) model.transform.localRotation = Quaternion.identity;
            var renderers = model.GetComponentsInChildren<Renderer>();
            var bounds = new Bounds();
            int tris = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                var slots = renderer.sharedMaterials;
                for (int slot = 0; slot < slots.Length; slot++)
                {
                    string key = slots[slot] == null ? "missing" : slots[slot].name;
                    if (!palette.TryGetValue(key, out var mat))
                        throw new InvalidOperationException($"{name}/{renderer.name} has unbound surface {key}");
                    if (key=="FND_Cyan")
                    {
                        if (name=="FoundryCeiling" || name=="FoundryTruss" ||
                            name=="FoundryHabCaps" || name=="FoundryHabJoistW" || name=="FoundryHabJoistE")
                            mat=palette["FND_SoftStrip"];
                    }
                    if(name=="FoundryShoreValve" && renderer.name=="Signal_Valve")mat=palette["FND_SurgePanel"];
                    if (name == "FoundryDockSkiff" || name == "FoundryDockPort" || name == "FoundryDockSkiffID72")
                        mat = FlightFinish.Resolve(renderer, key);
                    slots[slot] = mat;
                }
                renderer.sharedMaterials = slots;
                if (name=="FoundryCryoTank" && slots.Length==1 && slots[0].name=="FND_CryoGlass")
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                if (name.StartsWith("FoundryCryo",StringComparison.Ordinal) &&
                    !renderer.name.StartsWith("Foundry",StringComparison.Ordinal))
                {
                    var pivot=root.transform.InverseTransformPoint(renderer.transform.position);
                    Debug.Log($"CRYO_HOOK {name} {renderer.name} {pivot.ToString("F4")}");
                }
                // Enclosed room uses a broad key through the diffusing roof. The lower trusses cast shadows.
                if (name=="FoundryCeiling") renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                if (i == 0) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) throw new InvalidOperationException("Mesh missing " + renderer.name);
                foreach (var material in slots) FoundryFinish.CheckMesh(mesh, material);
                if ((name=="FoundryMare" || name=="FoundryScarp") &&
                    !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1))
                    throw new InvalidOperationException("Missing Dust_Cavity UV on "+mesh.name);
                for (int j = 0; j < mesh.subMeshCount; j++) tris += (int)mesh.GetIndexCount(j) / 3;
            }
            Debug.Log($"ART_IMPORT {name} triangles={tris} meshes={renderers.Length} {bounds} rot={model.transform.localEulerAngles}");
            if (tris < triangleFloor || bounds.size.y < minHeight || bounds.size.y > maxHeight)
                throw new InvalidOperationException("Invalid mesh detail/units " + file);
            if (PrefabUtility.SaveAsPrefabAsset(root, Kit + "/" + name + ".prefab") == null)
                throw new InvalidOperationException("Cannot write prefab " + name);
        }
        finally { Object.DestroyImmediate(root); }
    }
}
