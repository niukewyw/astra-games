#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public static class HeliosPanelAuthoring
{
    private const string Path = "Assets/UI/Menu/Resources/HeliosPanel.asset";

    [MenuItem("Helios/UI/Create panel template")]
    public static void Create()
    {
        var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(Path);
        if (!panel)
        {
            if (File.Exists(Path)) throw new InvalidOperationException("Unexpected existing asset at " + Path);
            panel = HeliosUI.CreatePanel(0);
            panel.name = "HeliosPanel";
            panel.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(panel, Path);
        }
        AssetDatabase.SaveAssetIfDirty(panel);
        AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
        panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(Path);
        if (!panel || !panel.themeStyleSheet) throw new InvalidOperationException("Panel template or theme unavailable.");
        using var data = new SerializedObject(panel);
        var reference = data.FindProperty("m_ICUDataAsset");
        bool hasIcu = reference != null && reference.propertyType == SerializedPropertyType.ObjectReference &&
            reference.objectReferenceValue;
        Debug.Log($"HELIOS_PANEL_READY path={Path} icu={hasIcu}");
    }
}
#endif
