using System;
using UnityEditor;
using UnityEngine;

/// <summary>World registration of service marks and residues. The sheets store linear data, not colour.</summary>
internal static class ServiceSheet
{
    internal static void Apply(Material material,string site)
    {
        float span = site switch { "DeckSteel"=>40f, "CondensateSteel"=>40f, "Apron"=>56f, _=>0f };
        if(span==0f)
        {
            material.SetTexture("_Operations",null);
            material.SetFloat("_SiteScale",0f);
            return;
        }
        bool cold=site=="CondensateSteel";
        material.SetVector("_SheetOrigin",new Vector4(0,cold?24.5f:0,0,0));
        string name=site=="DeckSteel"?"HeliosOperations":cold?"RecoveryOperations":"MareOperations";
        string path="Assets/Art/Atelier/"+name+".png";
        var settings=AssetImporter.GetAtPath(path) as TextureImporter;
        if(!settings)throw new InvalidOperationException("Missing floor sheet "+path);
        var win=settings.GetPlatformTextureSettings("Standalone");
        if(settings.maxTextureSize!=4096 || settings.sRGBTexture || settings.wrapMode!=TextureWrapMode.Clamp ||
           settings.alphaIsTransparency || settings.anisoLevel<8 || !settings.mipmapEnabled ||
           !win.overridden || win.format!=TextureImporterFormat.BC7 || win.maxTextureSize!=4096)
        {
            settings.sRGBTexture=false;
            settings.alphaIsTransparency=false;
            settings.maxTextureSize=4096;
            settings.anisoLevel=8;
            settings.mipmapEnabled=true;
            settings.wrapMode=TextureWrapMode.Clamp;
            win.overridden=true;
            win.format=TextureImporterFormat.BC7;
            win.maxTextureSize=4096;
            settings.SetPlatformTextureSettings(win);
            settings.SaveAndReimport();
        }
        var sheet=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(!sheet || sheet.width!=4096 || sheet.height!=4096 || sheet.mipmapCount<12)
            throw new InvalidOperationException("Invalid service sheet "+site);
        material.SetTexture("_Operations",sheet);
        material.SetFloat("_SiteScale",1f/span);
        Debug.Log($"SERVICE_MAP site={site} size={sheet.width} mips={sheet.mipmapCount} format={sheet.format} span={span}");
    }
}
