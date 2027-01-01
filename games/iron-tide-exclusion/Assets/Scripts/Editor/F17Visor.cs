using System;
using UnityEditor;
using UnityEngine;

/// <summary>Preserve the helmet's existing material asset and the field lighting defaults.</summary>
public static class F17Visor
{
    public static void Install()
    {
        const string path = "Assets/Art/Station/Shaders/F17Visor.shader";
        var finish = AssetDatabase.LoadAssetAtPath<Shader>(path);
        if (!finish || ShaderUtil.ShaderHasError(finish))
            throw new InvalidOperationException("F17 visor shader failed to compile.");

        var visor = StationArtImporter.Standard("FND_F17Visor", new Color(.058f, .056f, .069f), .368f, .916f);
        visor.shader = finish;
        visor.SetFloat("_F17Studio", 0f);
        EditorUtility.SetDirty(visor);
        AssetDatabase.SaveAssetIfDirty(visor);
        Debug.Log($"F17_VISOR shader={finish.name} asset={AssetDatabase.GetAssetPath(visor)}");
    }
}
