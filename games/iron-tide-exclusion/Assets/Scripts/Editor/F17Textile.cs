using System;
using UnityEditor;
using UnityEngine;

/// <summary>Update the two existing suit materials in place, without a rig or scene bake.</summary>
public static class F17Textile
{
    private const string Tile = "Assets/Art/Foundry/Surfaces/FND_F17Textile.png";
    private const string Finish = "Assets/Art/Station/Shaders/F17Textile.shader";

    public static void Install()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Finish);
        if (!shader || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("F17 textile shader failed to compile.");

        var tile = ThreadMap();
        void Bind(string key, Color dye, float smoothness, float webbing)
        {
            var fabric = StationArtImporter.Standard(key, dye, 0f, smoothness);
            // Drop the old factory paint maps before changing shader. The prefab
            // continues to refer to the same material assets and submeshes.
            if (fabric.HasProperty("_BumpMap")) fabric.SetTexture("_BumpMap", null);
            if (fabric.HasProperty("_MetallicGlossMap")) fabric.SetTexture("_MetallicGlossMap", null);
            fabric.shader = shader;
            fabric.mainTexture = tile;
            fabric.SetFloat("_Warp", webbing);
            EditorUtility.SetDirty(fabric);
            AssetDatabase.SaveAssetIfDirty(fabric);
        }

        Bind("FND_FlightWeave", new Color(.241f, .231f, .245f), .185f, 0f);
        Bind("FND_Gaiter", new Color(.177f, .168f, .179f), .235f, 1f);
        Debug.Log($"F17_TEXTILE shader={shader.name} materials=2 size={tile.width} mips={tile.mipmapCount} format={tile.format}");
    }

    private static Texture2D ThreadMap()
    {
        if (!(AssetImporter.GetAtPath(Tile) is TextureImporter input))
            throw new InvalidOperationException("Missing F17 textile data tile.");
        if (input.textureType != TextureImporterType.Default || input.sRGBTexture ||
            input.alphaSource != TextureImporterAlphaSource.FromInput || input.alphaIsTransparency ||
            input.isReadable || input.maxTextureSize != 256 || !input.mipmapEnabled ||
            input.textureCompression != TextureImporterCompression.Uncompressed ||
            input.filterMode != FilterMode.Trilinear || input.anisoLevel != 4 ||
            input.wrapMode != TextureWrapMode.Repeat)
        {
            input.textureType = TextureImporterType.Default;
            input.sRGBTexture = input.alphaIsTransparency = input.isReadable = false;
            input.alphaSource = TextureImporterAlphaSource.FromInput;
            input.maxTextureSize = 256;
            input.mipmapEnabled = true;
            input.textureCompression = TextureImporterCompression.Uncompressed;
            input.filterMode = FilterMode.Trilinear;
            input.anisoLevel = 4;
            input.wrapMode = TextureWrapMode.Repeat;
            input.SaveAndReimport();
        }
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Tile);
        if (!texture || texture.width != 256 || texture.height != 256 || texture.mipmapCount != 9)
            throw new InvalidOperationException("Expected a 256x256 F17 tile with all nine mip levels.");
        return texture;
    }
}
