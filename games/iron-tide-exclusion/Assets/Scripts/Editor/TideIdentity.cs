using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

internal sealed class TideEmblemImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if(assetPath!=TideIdentity.Mark)return;
        var map=(TextureImporter)assetImporter;
        map.textureType=TextureImporterType.Default;
        map.sRGBTexture=true;
        map.alphaIsTransparency=true;
        map.mipmapEnabled=false;
        map.wrapMode=TextureWrapMode.Clamp;
        map.maxTextureSize=1024;
        map.textureCompression=TextureImporterCompression.Uncompressed;
    }
}

public static class TideIdentity
{
    internal const string Mark="Assets/Art/IronTideExclusion.png";

    [MenuItem("Iron Tide Exclusion/Build/Install Windows identity")]
    public static void Apply()
    {
        var badge=AssetDatabase.LoadAssetAtPath<Texture2D>(Mark);
        if(!badge || badge.width!=1024 || badge.height!=1024)throw new InvalidOperationException("Invalid Iron Tide Exclusion mark");
        PlayerSettings.companyName=ProfileFolders.Project;
        PlayerSettings.productName=ProfileFolders.Product;
        int count=Set(NamedBuildTarget.Unknown,badge)+Set(NamedBuildTarget.Standalone,badge);
        if(count<1)throw new InvalidOperationException("No Windows icon slot");
        AssetDatabase.SaveAssets();
        Debug.Log($"BRAND_READY windows={PlayerSettings.productName} mark={badge.width} slots={count}");
    }

    private static int Set(NamedBuildTarget target,Texture2D badge)
    {
        var sizes=PlayerSettings.GetIconSizes(target,IconKind.Application);
        if(sizes==null || sizes.Length==0)return 0;
        var icons=new Texture2D[sizes.Length];
        for(int i=0;i<sizes.Length;i++)icons[i]=badge;
        PlayerSettings.SetIcons(target,icons,IconKind.Application);
        return sizes.Length;
    }
}
