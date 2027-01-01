using System;
using UnityEditor;
using UnityEngine;

/// <summary>Portable equipment uses the same workshop finishes at hand scale.</summary>
public static class KitArt
{
    public static void Import(Action<string, string, int, bool, float, float> convert)
    {
        if (convert == null) throw new ArgumentNullException(nameof(convert));
        const string art = "Assets/Art/Foundry/";
        convert(art + "FoundryMineKnife.fbx", "FoundryMineKnife", 9000, false, .067f, .069f);
        convert(art + "FoundryPulsePod.fbx", "FoundryPulsePod", 9900, false, .133f, .135f);

        var pod = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Resources/Station/FoundryPulsePod.prefab");
        if (!pod) throw new InvalidOperationException("Missing pulse pod");
        var transforms = pod.GetComponentsInChildren<Transform>(true);
        void Require(string name, Vector3 position)
        {
            var part = Array.Find(transforms, t => t.name == name);
            if (!part || Vector3.Distance(pod.transform.InverseTransformPoint(part.position),
                    position) > .0003f || !part.TryGetComponent<MeshRenderer>(out var renderer))
                throw new InvalidOperationException("Missing or shifted pulse component " + name);
            if (name == "Signal_PulsePod" && (renderer.sharedMaterials.Length != 1 ||
                renderer.sharedMaterial.name != "FND_Cyan"))
                throw new InvalidOperationException("Pulse feedback needs a separate cyan renderer");
        }
        Require("PulseCarry", new Vector3(0, .048f, 0));
        Require("Signal_PulsePod", new Vector3(0, 0, .042f));
    }
}
