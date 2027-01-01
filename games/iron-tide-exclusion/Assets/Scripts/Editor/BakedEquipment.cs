using System;
using UnityEditor;
using UnityEngine;

// The equipment bench uses metric triangulated FBXs with an addressed light
// channel, authored corner normals and packed BC7 response maps.
internal static class BakedEquipment
{
    internal static GameObject Import(string path)
    {
        if(!(AssetImporter.GetAtPath(path) is ModelImporter fb))throw new InvalidOperationException("FBX missing "+path);
        if(fb.importAnimation||fb.addCollider||fb.importLights||fb.importCameras||fb.generateSecondaryUV||
           fb.materialImportMode!=ModelImporterMaterialImportMode.None||fb.importNormals!=ModelImporterNormals.Import||
           fb.importTangents!=ModelImporterTangents.CalculateMikk||fb.animationType!=ModelImporterAnimationType.None||
           fb.meshCompression!=ModelImporterMeshCompression.Off||fb.isReadable||!fb.preserveHierarchy)
        {
            fb.importAnimation=fb.addCollider=fb.importLights=fb.importCameras=fb.generateSecondaryUV=fb.isReadable=false;
            fb.preserveHierarchy=true;
            fb.materialImportMode=ModelImporterMaterialImportMode.None;
            fb.importNormals=ModelImporterNormals.Import;
            fb.importTangents=ModelImporterTangents.CalculateMikk;
            fb.animationType=ModelImporterAnimationType.None;
            fb.meshCompression=ModelImporterMeshCompression.Off;
            fb.SaveAndReimport();
        }
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(!model)throw new InvalidOperationException("Unreadable FBX "+path);
        return model;
    }

    internal static Material Finish(string folder,string name,string shaderPath=null)
    {
        string path=folder+name+".mat";
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(shaderPath??folder+name+".shader");
        if(!shader||ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException(name+" shader");
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat)
        {
            mat=new Material(shader){name=name};
            AssetDatabase.CreateAsset(mat,path);
        }
        mat.shader=shader;
        return mat;
    }

    internal static Texture2D Stock(string label,bool sRGB,int size)
    {
        string path=label+".png";
        if(!(AssetImporter.GetAtPath(path) is TextureImporter input))throw new InvalidOperationException("Missing equipment texture "+label);
        var target=input.GetPlatformTextureSettings("Standalone");
        if(input.alphaSource!=TextureImporterAlphaSource.FromInput||input.textureType!=TextureImporterType.Default||
           !target.overridden||target.format!=TextureImporterFormat.BC7||target.maxTextureSize!=size||
           input.sRGBTexture!=sRGB||input.alphaIsTransparency||!input.mipmapEnabled||input.maxTextureSize!=size||
           input.wrapMode!=TextureWrapMode.Clamp||input.isReadable||input.filterMode!=FilterMode.Trilinear)
        {
            target.overridden=true;target.maxTextureSize=size;
            target.format=TextureImporterFormat.BC7;
            target.compressionQuality=70;
            input.textureType=TextureImporterType.Default;
            input.sRGBTexture=sRGB;
            input.mipmapEnabled=true;
            input.maxTextureSize=size;
            input.alphaIsTransparency=input.isReadable=false;
            input.alphaSource=TextureImporterAlphaSource.FromInput;
            input.anisoLevel=6;
            input.filterMode=FilterMode.Trilinear;
            input.wrapMode=TextureWrapMode.Clamp;
            input.SetPlatformTextureSettings(target);
            input.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
