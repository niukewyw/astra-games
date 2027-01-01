using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

/// <summary>Keep all workbench surface parameters in the Blender source palette.</summary>
public static class InspectionBaker
{
    public const string PrefabPath="Assets/Resources/Station/Inspection.prefab";
    private const string Folder="Assets/Art/Atelier/";
    [Serializable] private sealed class Coating
    {
        public string name=null,color=null,map=null;
        public float metal=0,gloss=0,wear=0,depth=0,lit=0;
    }
    [Serializable] private sealed class Palette { public Coating[] coatings=null; }

    private static Texture2D Map(string name)
    {
        string path=Folder+name+".png";
        var importer=AssetImporter.GetAtPath(path) as TextureImporter;
        if(!importer) throw new InvalidOperationException("Missing patina data "+path);
        var limits=importer.GetPlatformTextureSettings("Standalone");
        if(importer.sRGBTexture || !importer.mipmapEnabled || importer.anisoLevel!=8 ||
            !limits.overridden || limits.format!=TextureImporterFormat.BC7)
        {
            importer.textureType=TextureImporterType.Default;
            importer.alphaSource=TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency=false;
            importer.sRGBTexture=false;
            importer.wrapMode=TextureWrapMode.Repeat;
            importer.mipmapEnabled=true;
            importer.filterMode=FilterMode.Trilinear;
            importer.anisoLevel=8;
            limits.overridden=true;
            limits.format=TextureImporterFormat.BC7;
            limits.maxTextureSize=2048;
            limits.compressionQuality=76;
            importer.SetPlatformTextureSettings(limits);
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Dictionary<string,Material> Coatings()
    {
        var shader=Shader.Find("Helios/Enamel and alloy");
        if(!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Case surface failed to compile");
        var spec=AssetDatabase.LoadAssetAtPath<TextAsset>(Folder+"Finishes.json");
        var palette=JsonUtility.FromJson<Palette>(spec.text);
        var table=new Dictionary<string,Material>();
        foreach(var c in palette.coatings)
        {
            var path=Folder+c.name+".mat";
            var surface=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!surface)
            {
                surface=new Material(shader) {name=c.name};
                AssetDatabase.CreateAsset(surface,path);
            }
            surface.shader=shader;
            if(!ColorUtility.TryParseHtmlString(c.color,out var color)) throw new FormatException(c.name+" finish "+c.color);
            surface.color=color;
            surface.mainTexture=Map(c.map);
            surface.SetFloat("_Metallic",c.metal);
            surface.SetFloat("_Smoothness",c.gloss);
            surface.SetFloat("_Wear",c.wear);
            surface.SetFloat("_Grain",c.depth);
            surface.SetFloat("_Light",c.lit);
            surface.enableInstancing=true;
            EditorUtility.SetDirty(surface);
            table.Add(c.name,surface);
        }
        return table;
    }

    [MenuItem("Iron Tide Exclusion/Art/Assemble inspection bench")]
    public static void Bake()
    {
        var finishes=Coatings();
        var root=new GameObject("Inspection");
        try
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"Inspection.fbx");
            if(!source) throw new InvalidOperationException("Missing inspection case");
            var model=(GameObject)PrefabUtility.InstantiatePrefab(source);
            model.transform.SetParent(root.transform,false);
            var nodes=model.GetComponentsInChildren<MeshRenderer>();
            var fore=new List<Transform>();
            var aft=new List<Transform>();
            MeshRenderer lid=null,brass=null,bed=null;
            long triangles=0;
            foreach(var node in nodes)
            {
                var mesh=node.GetComponent<MeshFilter>().sharedMesh;
                if(!mesh || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
                    !mesh.HasVertexAttribute(VertexAttribute.Color) || !mesh.HasVertexAttribute(VertexAttribute.Tangent))
                    throw new InvalidOperationException("Inspection channels incomplete "+node.name);
                for(int i=0;i<mesh.subMeshCount;i++) triangles+=mesh.GetIndexCount(i)/3;
                var slots=node.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                {
                    var key=slots[i].name;
                    if(!finishes.TryGetValue(key,out var mat)) throw new InvalidOperationException("Missing finish "+key);
                    slots[i]=mat;
                }
                node.sharedMaterials=slots;
                if(node.name.StartsWith("ShoeA_",StringComparison.Ordinal))aft.Add(node.transform);
                if(node.name.StartsWith("ShoeB_",StringComparison.Ordinal))fore.Add(node.transform);
                if(node.name=="Cover_Task")lid=node;
                if(node.name=="Hull_Brass")brass=node;
                if(node.name=="Hull_Foam")bed=node;
                node.reflectionProbeUsage=ReflectionProbeUsage.Simple;
                node.lightProbeUsage=LightProbeUsage.Off;
                PrefabUtility.RecordPrefabInstancePropertyModifications(node);
            }
            if(!lid || !brass || !bed) throw new InvalidOperationException("Bench datums missing");
            if(lid.bounds.center.z<0)model.transform.rotation=Quaternion.AngleAxis(180,Vector3.up)*model.transform.rotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            Debug.Log($"ATELIER meshes={nodes.Length} triangles={triangles} surfaces={finishes.Count} "+
                $"cells={brass.bounds.center:F4} light={lid.bounds.center:F4} pad={bed.bounds.size:F3}");
            if(Mathf.Abs(brass.bounds.center.x-.256f)>.003f || Mathf.Abs(brass.bounds.center.z+.103f)>.003f ||
                lid.bounds.center.y<.22f || lid.bounds.center.z<.21f || Mathf.Abs(bed.bounds.size.x-.989f)>.008f)
                throw new InvalidOperationException("Workstation axes or scale incorrect");
            if(aft.Count==0 || fore.Count==0)throw new InvalidOperationException("Static shoe in active bay");
            var rack=root.AddComponent<InspectionCradle>();
            var seats=new List<InspectionCradle.Fit>{CradleGauge.Calibrate("PrismV2Spec"),CradleGauge.Calibrate("CalderaSpec")};
            if(Resources.Load<WeaponProfile>("Station/MagnetSpec"))seats.Add(CradleGauge.Calibrate("MagnetSpec"));
            rack.Calibrate(seats.ToArray(),aft.ToArray(),fore.ToArray());
            if(!PrefabUtility.SaveAsPrefabAsset(root,PrefabPath)) throw new InvalidOperationException("Failed to assemble maintenance case");
            AssetDatabase.SaveAssets();
        }
        finally { Object.DestroyImmediate(root); }
    }
}
