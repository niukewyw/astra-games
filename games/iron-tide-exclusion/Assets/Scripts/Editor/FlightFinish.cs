using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Independent vehicle materials for flight. No deck or station palette is modified.</summary>
public static class FlightFinish
{
    const string Art = "Assets/Art/Foundry/";
    static readonly Dictionary<string, Material> Hull = new Dictionary<string, Material>();

    public static void Register()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Art + "FlightFinish.shader");
        if (!shader || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("Flight coating shader did not compile");
        Hull.Clear();
        void Skin(string id, string file, float highlight, float occlusion, float bump)
        {
            string prefix = Art + "Surfaces/FND_" + file;
            var mat = StationArtImporter.Standard("Flight_" + file, Color.white, 0f, .5f);
            if (mat.shader != shader) mat.shader = shader;
            StationArtImporter.AssignMaps(mat, prefix + "_BaseColor.png", prefix + "_MetallicGloss.png",
                prefix + "_Normal.png");
            mat.SetFloat("_Reveal", highlight);
            mat.SetFloat("_Cavity", occlusion);
            mat.SetFloat("_BumpScale", bump);
            mat.SetFloat("_GlossMapScale", .96f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            Hull.Add("FND_" + id, mat);
        }
        Skin("Enamel", "Ash", .91f, .76f, 1.04f);
        Skin("Navy", "Carbon", .77f, .71f, 1.10f);
        Skin("Gunmetal", "Forge", .61f, .76f, 1.19f);
        Skin("Steel", "Nickel", .42f, .65f, .91f);
        Skin("Amber", "Ochre", .85f, .75f, 1.03f);
        Skin("Lens", "Seal", 0f, .43f, .87f);
        Hull.Add("FND_Cyan", StationArtImporter.Standard("Flight_Instrument", new Color(.18f,.36f,.44f),
            .15f, .72f, new Color(.18f,.65f,.78f)));
    }

    public static Material Resolve(Renderer part, string key)
    {
        var mesh = part.GetComponent<MeshFilter>()?.sharedMesh;
        if (!mesh || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0)
            || !mesh.HasVertexAttribute(VertexAttribute.TexCoord1)
            || !mesh.HasVertexAttribute(VertexAttribute.Tangent)
            || !mesh.HasVertexAttribute(VertexAttribute.Color))
            throw new InvalidOperationException($"Missing flight coating bake on {part.name}");
        if (!Hull.TryGetValue(key, out var material))
            throw new InvalidOperationException($"Unknown flight coating {key}");
        return material;
    }
}
