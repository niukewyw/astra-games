using System;
using UnityEditor;
using UnityEngine;

public static class ArenaStills
{
    [MenuItem("Iron Tide Exclusion/Art/Sync selection stills")]
    public static void Generate()
    {
        for(int i=0;i<MissionSession.MapCount;i++)
        {
            string path="Assets/Resources/Maps/"+MissionSession.MapAt(i)+".png";
            if(!(AssetImporter.GetAtPath(path) is TextureImporter art))
                throw new InvalidOperationException("Missing in-game selection artwork "+path);
            if(art.alphaSource==TextureImporterAlphaSource.None&&art.wrapMode==TextureWrapMode.Clamp&&
               art.npotScale==TextureImporterNPOTScale.None&&art.mipmapEnabled&&art.sRGBTexture&&
               art.filterMode==FilterMode.Trilinear&&!art.isReadable)continue;
            art.textureType=TextureImporterType.Default;
            art.alphaSource=TextureImporterAlphaSource.None;
            art.alphaIsTransparency=art.isReadable=false;
            art.wrapMode=TextureWrapMode.Clamp;
            art.npotScale=TextureImporterNPOTScale.None;
            art.filterMode=FilterMode.Trilinear;
            art.mipmapEnabled=true;
            art.sRGBTexture=true;
            art.maxTextureSize=2048;
            art.SaveAndReimport();
        }
    }
}
