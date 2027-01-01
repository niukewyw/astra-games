using System;
using UnityEditor;
using UnityEngine;

/// <summary>Material and import contract for the Tidal Well. Call TideArt.Import(Convert) inside StationArtImporter.Generate.</summary>
public static class TideArt
{
    private const string Art = "Assets/Art/Foundry/";

    public static void Import(Action<string, string, int, bool, float, float> convert)
    {
        if (convert == null) throw new ArgumentNullException(nameof(convert));
        foreach (string name in new[] { "FND_Oxide", "FND_Patina", "FND_Chalk" })
        {
            Material material = StationArtImporter.Standard(name, Color.white, 0f, .5f);
            string path = Art + "Surfaces/" + name;
            StationArtImporter.AssignMaps(material, path + "_BaseColor.png",
                path + "_MetallicGloss.png", path + "_Normal.png");
        }
        StationArtImporter.Standard("FND_Wick", new Color(1f, .75f, .36f),
            .08f, .62f, new Color(1.85f, .98f, .26f));

        StationArtImporter.Standard("FND_Frost", new Color(.73f, .91f, .94f),
            .02f, .54f, new Color(1.19f, 1.61f, 1.70f));

        void Model(string key, int triangles, float minimum, float maximum)
        {
            string name = "FoundryTide" + key;
            convert(Art + name + ".fbx", name, triangles, false, minimum, maximum);
        }
        TideSpindleArt.Import();
        Model("Umbilical", 13000, 1.570f, 1.572f);
        Model("Wall", 8900, 5.99f, 6.01f);
        // Twelve metre shells. Their original front plane still seats the
        // pressure locks and the four separate animated vent cartridges.
        Model("Blank", 9000, 11.99f, 12.01f);
        Model("GaugeWall", 12000, 11.99f, 12.01f);
        Model("Buttress", 13000, 11.99f, 12.01f);
        Model("Exchange", 14000, 11.99f, 12.01f);
        Model("Well", 27000, 11.99f, 12.01f);
        Model("Drum", 33500, 11.99f, 12.01f);
        Model("MainsA", 41000, 11.99f, 12.01f);
        Model("MainsB", 42000, 11.99f, 12.01f);
        Model("Survey", 44000, 11.99f, 12.01f);
        Model("Condense", 62000, 11.99f, 12.01f);
        VerifyControls("Condense", ("TideImpeller", new Vector3(-.308f, 8.377f, -.609f)));
        foreach (string key in new[] { "BankA", "BankB" })
        {
            Model(key, 6400, 1.408f, 1.410f);
            VerifyControls(key, ("LockFlag", new Vector3(key=="BankA"?-.606f:.606f,.391f,.174f)),
                ("Signal_Bank", Vector3.zero));
        }
        // Dedicated gallery assemblies. Width variants keep post spacing, tube
        // diameter and wear scale independent of the length of a gangway.
        Model("Rail15", 2700, 1.076f, 1.078f);
        Model("Rail45", 4600, 1.083f, 1.085f);
        Model("Rail60", 6000, 1.076f, 1.078f);
        Model("Rail90", 8600, 1.083f, 1.085f);
        Model("Bearing", 5800, 4.145f, 4.147f);
        Model("Chase", 3650, .721f, .724f);
        Model("Header", 4750, .646f, .648f);
        Model("Tie", 2100, 7.353f, 7.355f);
        // The 6–7 mm oversize is confined to the support tongues below floor level.
        Model("Stop", 4800, 1.006f, 1.008f);
        Model("Dike", 5800, 1.006f, 1.008f);
        Model("Trap", 5500, 1.006f, 1.008f);
        Model("Crib", 5900, 1.005f, 1.007f);
        Model("Anchor", 6300, 1.005f, 1.007f);
        // Individual anti-vibration feet descend 6 or 7 mm into the surveyed
        // bridge channels. The cabinet tops share the 2.46 m cover datum.
        Model("Reserve", 14500, 2.465f, 2.467f);
        Model("Regulator", 15000, 2.465f, 2.467f);
        Model("Sampler", 12700, 2.466f, 2.468f);
        Model("Refiner", 13700, 2.466f, 2.468f);
        Model("Repair", 17000, 2.466f, 2.468f);
        Model("IntakeA", 11800, 4.97f, 4.98f);
        Model("IntakeB", 12200, 4.97f, 4.98f);
        Model("Condenser", 10900, 4.97f, 4.98f);
        Model("Return", 10600, 4.97f, 4.98f);
        // Four outer service faces. The 6.4 mm packing strips seat in the
        // surveyed floor grooves while both inlet housings cap at 4.9775 m.
        Model("Volute", 16500, 4.983f, 4.985f);
        Model("Heater", 18500, 4.983f, 4.985f);
        Model("Dryer", 12700, 4.983f, 4.985f);
        Model("Deoiler", 15400, 4.983f, 4.985f);
        Model("Manifold", 13300, 1.783f, 1.784f);
        VerifyControls("Manifold", ("NeedleFront", new Vector3(0f, .682f, .18f)),
            ("NeedleBack", new Vector3(0f, .682f, -.18f)),
            ("ManifoldRoll", new Vector3(0f, .682f, 0f)), ("Signal_Manifold", Vector3.zero));
        Model("Inlet", 23300, 4.425f, 4.427f);
        Model("Transfer", 29000, 4.657f, 4.659f);
        // The exterior H-1 rail mates use the same four worn-steel finishes.
        void RailMate(string suffix, int floor, float height)
        {
            string name = "FoundryDock" + suffix;
            convert(Art + name + ".fbx", name, floor, false, height - .002f, height + .002f);
        }
        RailMate("RailFlush", 4800, 1.18f);
        RailMate("Knee", 880, 1.833f);
        RailMate("WardRail", 6300, 2.4f);
        TideBridgeBaker.Bake();
        Model("Lift", 45000, 1.659f, 1.661f);
        Model("Guide", 57500, 10.129f, 10.131f);
        Model("Yoke", 2150, .788f, .790f);
        Model("Roof", 2500, .675f, .685f);
        Model("RoofLit", 3150, .675f, .685f);
        Model("Oculus", 21500, 5.99f, 6.01f);
        VerifyControls("Lift", ("LiftGateLeft", new Vector3(-.662f, .62f, -2.11f)),
            ("LiftGateRight", new Vector3(.662f, .62f, -2.11f)),
            ("LiftPress", new Vector3(1.95f, .97f, 1.85f)), ("Signal_TideLift", Vector3.zero));
        VerifyControls("Guide", ("LiftSheaveLeft", new Vector3(-1.62f, 8.44f, 2.408f)),
            ("LiftSheaveRight", new Vector3(1.62f, 8.44f, 2.408f)),
            ("LiftFall", new Vector3(0f, 8.44f, 2.408f)),
            ("LiftReturn", new Vector3(0f, 8.44f, 2.408f)),
            ("LiftBallast", new Vector3(0f, 6.68f, 2.408f)));
    }

    internal static void VerifyControls(string key, params (string name, Vector3 pivot)[] controls)
    {
        string path = "Assets/Resources/Station/FoundryTide" + key + ".prefab";
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!root) throw new InvalidOperationException("Missing " + path);
        int mask = 0;
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            int index = Array.FindIndex(controls, item => item.name == renderer.name);
            if (index < 0) continue;
            int flag = 1 << index;
            if (renderer.name.StartsWith("Signal_", StringComparison.Ordinal) &&
                (renderer.sharedMaterials.Length != 1 || !renderer.sharedMaterial ||
                 renderer.sharedMaterial.name != "FND_Cyan"))
                throw new InvalidOperationException("Expected isolated indicator on " + key);
            Vector3 pivot = root.transform.InverseTransformPoint(renderer.transform.position);
            if ((mask & flag) != 0 || (pivot - controls[index].pivot).sqrMagnitude > .000004f)
                throw new InvalidOperationException("Invalid tidal pivot " + renderer.name + " at " + pivot);
            mask |= flag;
        }
        if (mask != (1 << controls.Length) - 1)
            throw new InvalidOperationException("Missing tidal moving part or indicator on " + key);
    }
}
