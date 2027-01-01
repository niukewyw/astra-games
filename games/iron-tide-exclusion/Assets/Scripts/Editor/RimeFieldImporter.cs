using UnityEditor;
using UnityEngine;

// Four independent non-colour channels. Reimporting must not premultiply, gamma
// correct or dilate the mineral channel as it would a transparent colour map.
internal sealed class RimeFieldImporter : AssetPostprocessor
{
    internal const string Path = "Assets/Resources/Presentation/RimeRelief.png";

    private void OnPreprocessTexture()
    {
        if(assetPath!=Path)return;
        var source=(TextureImporter)assetImporter;
        source.textureType=TextureImporterType.Default;
        source.sRGBTexture=false;
        source.alphaIsTransparency=false;
        source.alphaSource=TextureImporterAlphaSource.FromInput;
        source.mipmapEnabled=true;
        source.wrapMode=TextureWrapMode.Clamp;
        source.filterMode=FilterMode.Trilinear;
        source.maxTextureSize=1024;
        source.isReadable=false;
        source.textureCompression=TextureImporterCompression.CompressedHQ;
        var pc=source.GetPlatformTextureSettings("Standalone");
        pc.name="Standalone";
        pc.overridden=true;
        pc.maxTextureSize=1024;
        pc.format=TextureImporterFormat.BC7;
        source.SetPlatformTextureSettings(pc);
    }
}
