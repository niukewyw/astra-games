using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Single import policy for the Bathyal meshes. UV1 and UV2 are
/// fabrication data. The coating fields use linear sampling, including alpha.</summary>
public sealed class BathyalImport : AssetPostprocessor
{
    internal const string Art = "Assets/Art/Bathyal/";
    internal const string Model = Art + "Bathyal.fbx";
    private void OnPreprocessModel()
    {
        if (assetPath != Model && assetPath != Art+"Pelagic.fbx") return;
        var importer=(ModelImporter)assetImporter;
        Configure(importer);
        if(assetPath.EndsWith("Pelagic.fbx",StringComparison.Ordinal))
            importer.importTangents=ModelImporterTangents.None;
    }
    private static void Configure(ModelImporter model)
    {
        model.importAnimation = false;
        model.animationType = ModelImporterAnimationType.None;
        model.importBlendShapes = false;
        model.importCameras = false;
        model.importLights = false;
        model.importNormals = ModelImporterNormals.Import;
        model.importTangents = ModelImporterTangents.CalculateMikk;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.generateSecondaryUV = false;
        model.preserveHierarchy = true;
        model.weldVertices = false;
        model.isReadable = false;
        model.addCollider = false;
        model.indexFormat = ModelImporterIndexFormat.Auto;
    }

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Art,StringComparison.Ordinal) || !assetPath.EndsWith(".png",StringComparison.Ordinal))return;
        var map = (TextureImporter)assetImporter;
        string key = Path.GetFileNameWithoutExtension(assetPath);
        bool colour = key=="BathyalWater";
        bool height = key=="Bearing";
        map.textureType = TextureImporterType.Default;
        if (height)
        {
            var channel = map.GetPlatformTextureSettings("Standalone");
            channel.name = "Standalone";
            channel.overridden = true;
            channel.format = TextureImporterFormat.R8;
            channel.maxTextureSize = 2048;
            map.SetPlatformTextureSettings(channel);
        }
        map.sRGBTexture = colour;
        map.mipmapEnabled = true;
        map.maxTextureSize = colour ? 4096 : 2048;
        map.npotScale = TextureImporterNPOTScale.None;
        map.alphaSource = colour || height ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
        map.alphaIsTransparency = false;
        map.wrapMode = height || colour ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        map.filterMode = FilterMode.Trilinear;
        map.anisoLevel = colour ? 1 : 8;
        if(!height && !colour)
        {
            var channel=map.GetPlatformTextureSettings("Standalone");
            channel.name="Standalone";
            channel.overridden=true;
            channel.format=TextureImporterFormat.BC7;
            channel.compressionQuality=70;
            channel.maxTextureSize=2048;
            map.SetPlatformTextureSettings(channel);
        }
        map.textureCompression = height || colour ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
        map.isReadable = false;
    }

    [Serializable] internal sealed class Cell
    {
        public string name, surface, rig;
        public int vertices, triangles;
        public float[] pivot, game_min, game_max;
    }
    [Serializable] internal sealed class Survey
    {
        public string signature;
        public int triangles;
        public Cell[] cells;
    }

    internal static T Read<T>(string key) => JsonUtility.FromJson<T>(File.ReadAllText(Art+key+".json"));
    [MenuItem("Iron Tide Exclusion/Level/Validate Bathyal import")]
    public static void Check()
    {
        var survey=Read<Survey>("fabrication");
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        if (!asset) throw new InvalidOperationException("Missing Bathyal model");
        var list=asset.GetComponentsInChildren<MeshFilter>();
        if (list.Length!=survey.cells.Length) throw new InvalidOperationException("Import lost a cell");
        int vertices=0,triangles=0,max=0;
        float error=0;
        foreach (var r in list)
        {
            var mesh=r.sharedMesh;
            var cell=Array.Find(survey.cells, x=>x.name==r.name);
            if (cell==null || !mesh || mesh.subMeshCount!=1 || !mesh.HasVertexAttribute(VertexAttribute.Tangent) ||
                !mesh.HasVertexAttribute(VertexAttribute.TexCoord2) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                throw new InvalidOperationException("Incomplete Bathyal channels "+r.name);
            var box=r.GetComponent<MeshRenderer>().bounds;
            Vector3 At(float[] v) => new Vector3(v[0],v[1],v[2]);
            float delta=Mathf.Max(Vector3.Distance(box.min,At(cell.game_min)),Vector3.Distance(box.max,At(cell.game_max)),
                Vector3.Distance(r.transform.position,At(cell.pivot)));
            if (delta>.003f) throw new InvalidOperationException($"Transform mismatch {r.name} {delta:F5} actual {box} pivot {r.transform.position} expected {At(cell.pivot)}");
            error=Mathf.Max(error,delta);
            vertices+=mesh.vertexCount;
            max=Mathf.Max(max,mesh.vertexCount);
            int count=(int)mesh.GetIndexCount(0)/3;
            if (count!=cell.triangles) throw new InvalidOperationException($"Recheck faces on {r.name} {count} vs {cell.triangles}");
            triangles+=count;
        }
        if(triangles!=survey.triangles)throw new InvalidOperationException("Bathyal extent mismatch");
        var marine=AssetDatabase.LoadAssetAtPath<GameObject>(Art+"Pelagic.fbx");
        if(!marine)throw new InvalidOperationException("Missing pelagic life");
        var organisms=marine.GetComponentsInChildren<MeshFilter>();
        if(organisms.Length!=2)throw new InvalidOperationException("Missing pelagic anatomy");
        foreach(var part in organisms)
        {
            var mesh=part.sharedMesh;
            int exact=part.name switch {"Corolla"=>20308,"Dace"=>5184,_=>0};
            if(!mesh || mesh.subMeshCount!=1 || mesh.GetIndexCount(0)!=exact*3 ||
                !mesh.HasVertexAttribute(VertexAttribute.TexCoord2) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                throw new InvalidOperationException("Lost the motion attributes of "+part.name);
        }
        Debug.Log($"BATHYAL_IMPORT cells={list.Length} vertices={vertices} largest={max} triangles={triangles} error_mm={1000*error:F5}");
    }
}
