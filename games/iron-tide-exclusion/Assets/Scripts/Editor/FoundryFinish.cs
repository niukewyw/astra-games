using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Opt-in workshop coatings. Gameplay indicators retain their own live material.</summary>
public static class FoundryFinish
{
    const string Art = "Assets/Art/Foundry/";

    public static void Register()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Art + "FoundryFinish.shader");
        if (!shader || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("Workshop finish shader did not compile.");

        void Coat(string key, float expose, float joint, float bump)
        {
            string name = "FND_" + key;
            string path = Art + "Surfaces/" + name;
            var mat = StationArtImporter.Standard(name, Color.white, 0f, .5f);
            if (mat.shader != shader) mat.shader = shader;
            StationArtImporter.AssignMaps(mat, path + "_BaseColor.png",
                path + "_MetallicGloss.png", path + "_Normal.png");
            mat.SetFloat("_Reveal", expose);
            mat.SetFloat("_Cavity", joint);
            mat.SetFloat("_BumpScale", bump);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }
        Coat("Ash",    .91f, .76f, 1.04f);
        Coat("Carbon", .77f, .68f, 1.09f);
        Coat("Forge",  .61f, .70f, 1.19f);
        Coat("Nickel", .42f, .65f,  .91f);
        Coat("Ochre",  .85f, .74f, 1.03f);
        Coat("Seal",   .00f, .42f,  .87f);
        Coat("Ember",  .88f, .73f, 1.09f);
        Coat("Rime", .337f, .62f, 1.04f);
        Coat("Verdigris", .798f, .74f, 1.12f);
        Coat("Copper", .182f, .58f, .94f);
        // Cable galleries, sump castings and oxidised well trusses.
        Coat("Shotcrete", 0f, .66f, 1.12f);
        Coat("Cinder", .912f, .72f, 1.17f);
        Coat("Brine", .714f, .69f, 1.08f);
        // Separate observation pane. Preserve the coil and dry pressure tube behind it.
        var glass = StationArtImporter.Standard("FND_CryoGlass", new Color(1f,1f,1f,.36f), .02f, .87f);
        const string pane = Art + "Surfaces/FND_CryoGlass";
        StationArtImporter.AssignMaps(glass, pane + "_BaseColor.png",
            pane + "_MetallicGloss.png", pane + "_Normal.png");
        glass.SetFloat("_Mode", 3f);
        glass.SetOverrideTag("RenderType", "Transparent");
        glass.SetInt("_SrcBlend", (int)BlendMode.One);
        glass.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        glass.SetInt("_ZWrite", 0);
        glass.DisableKeyword("_ALPHATEST_ON");
        glass.DisableKeyword("_ALPHABLEND_ON");
        glass.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        glass.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(glass);
        StationArtImporter.Standard("FND_Quartz", new Color(.79f,.78f,.73f), .04f, .48f,
            new Color(.97f,.939f,.811f));
    }

    public static void CheckMesh(Mesh mesh, Material material)
    {
        if (!material || !material.shader || material.shader.name != "Iron Tide/Workshop metal") return;
        if (!mesh || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
            !mesh.HasVertexAttribute(VertexAttribute.TexCoord1) ||
            mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1) < 2 ||
            !mesh.HasVertexAttribute(VertexAttribute.Tangent))
            throw new InvalidOperationException("Workshop mesh requires UV0, Joint_Wear and tangents: " + mesh);
    }
}
