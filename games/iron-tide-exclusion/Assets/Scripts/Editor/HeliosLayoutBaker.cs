using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Object = UnityEngine.Object;

/// <summary>Authors an editable station prefab. Player builds only create a missing layout.</summary>
public sealed class HeliosLayoutBaker
{
    public const string Path = "Assets/Resources/Station/HeliosDeck.prefab";
    private readonly List<Transform> fans = new List<Transform>();
    private GameObject deck;
    private Transform shell, structure, fixtures, gameplay;
    private Material floor, navy, frame, white, amber, glow;

    [MenuItem("Iron Tide Exclusion/Level/Rebuild generated Helios deck")]
    public static void Bake()
    {
        var layout = new HeliosLayoutBaker();
        try { layout.Compose(); }
        finally { if (layout.deck != null) Object.DestroyImmediate(layout.deck); }
    }

    private void Compose()
    {
        deck = new GameObject("HeliosDeck");
        shell = Mark("01  Pressure shell", deck.transform, Vector3.zero);
        structure = Mark("02  Transit and cover", deck.transform, Vector3.zero);
        fixtures = Mark("03  Mechanical systems", deck.transform, Vector3.zero);
        gameplay = Mark("04  Deployment and objectives", deck.transform, Vector3.zero);
        navy = Material("FND_Navy");
        frame = Material("FND_Gunmetal");
        white = Material("FND_Enamel");
        amber = Material("FND_Amber");
        glow = Material("FND_Cyan");
        floor = DeckSurface("DeckSteel", new Color(.38f,.45f,.52f),2f,true);

        Box(shell,"Floor",0,-.6f,0,38,1,28,floor);
        CryoLayout.Bake(deck.transform,navy,frame);
        Box(shell,"SouthWall",0,2.8f,-13.5f,38,6,1,navy);
        Box(shell,"WestWall",-18.5f,2.8f,0,1,6,28,navy);
        Box(shell,"EastWall",18.5f,2.8f,0,1,6,28,navy);
        for (int i = 0; i < 6; i++)
        {
            float x = i * 6 - 15;
            for (int section = 0; section < 4; section++)
            {
                bool outer = section == 0 || section == 3;
                float z = section == 0 ? -10.7f : section == 3 ? 10.7f : section == 1 ? -4.25f : 4.25f;
                // Alternate the maintenance hatches and light wells without changing their footprint.
                var plate = Place("FoundryCeiling",fixtures,x,z,((i + 2 * section + i * section) % 5) < 2 ? 180f : 0f);
                plate.localPosition += Vector3.up * 6.52f;
                if (outer) plate.localScale = new Vector3(1f,1f,.53f);
            }
            for (int row = -1; row <= 1; row++)
            {
                // The upper shutter passes through z=8.2..9.0. Keep the entire northern service run clear.
                var beam = Place("FoundryTruss",fixtures,x,row == 1 ? 7.29f : row*8.5f,0);
                beam.localPosition += Vector3.up * 5.43f;
            }
        }
        // Exact stations surveyed in Tools/Foundry/hab_plan.py. Keep the magnetic mount at x=-9.
        Place("FoundryHabWorkshop",shell,-9,12.97f,180);
        Place("FoundryHabPressure",shell,0,12.97f,180);
        Place("FoundryWallCooling",shell,9,12.97f,180);
        Place("FoundryHabBottles",shell,-15,-12.97f,0);
        Place("FoundryWallSpine",shell,-9,-12.97f,0);
        Place("FoundryWallCooling",shell,-2.999f,-12.97f,0);
        Place("FoundryHabIntake",shell,6.001f,-12.97f,0);
        Place("FoundryHabLifter",shell,15.001f,-12.97f,0);
        Place("FoundryHabAir",shell,-17.97f,-9.59f,90);
        Place("FoundryHabRescue",shell,-17.97f,-3.25f,90);
        Place("FoundryHabTrauma",shell,-17.97f,3.25f,90);
        Place("FoundryHabWest",shell,-17.97f,9.75f,90);
        Place("FoundryHabSouth",shell,17.97f,-9.59f,-90);
        Place("FoundryHabPower",shell,17.97f,-3.25f,-90);
        Place("FoundryHabServer",shell,17.97f,3.25f,-90);
        Place("FoundryHabEast",shell,17.97f,9.75f,-90);
        for (int s = -1; s <= 1; s += 2)
        {
            // Each lamp terminates on a bolted splice either side of the truss.
            var sideTop=Place(s<0 ? "FoundryHabJoistW" : "FoundryHabJoistE",shell,17.97f*s,0,-90*s);
            sideTop.localPosition += Vector3.up*5.4246f;
            var endTop=Place("FoundryHabCaps",shell,0,12.97f*s,s>0?180:0);
            endTop.localPosition += Vector3.up*5.5006f;
            Block(structure,"NorthGateReturn",s*2.15f,1.46f,8.6f,2.7f,3.12f,.8f);
        }
        var gate = Block(structure,"NorthRouteGate",0,1.46f,8.6f,1.6f,3.12f,.8f);
        Block(structure,"NorthGateHeader",0,3.77f,8.6f,7,1.5f,1.04f);
        var surround = Place("FoundryGateFrame",fixtures,0,8.6f,0);
        var leaf = Place("FoundryGateLeaf",fixtures,0,8.6f,0);
        // Fixed hollow pocket for the 3.23 m shutter lift. Keep the gate collider and signal unchanged.
        var receiver = Place("FoundryGateCowl",fixtures,0,8.6f,0);
        receiver.localPosition += Vector3.up * 4.62f;
        var door = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("PressureBulkheadVisual"));
        door.name = "PressureBulkheadLandmark";
        door.transform.SetParent(fixtures, false);
        door.transform.localPosition = new Vector3(0,.05f,12.28f);
        door.transform.localRotation = Quaternion.Euler(0,180,0) * door.transform.localRotation;
        door.transform.localScale = Vector3.one * .92f;
        foreach (var r in door.GetComponentsInChildren<MeshRenderer>())
        {
            r.sharedMaterial = r.name.Contains("Strip") ? glow : r.name.Contains("Pillar") || r.name.Contains("Warning") ? amber : frame;
            PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }

        Block(structure,"CentralDividerSouth",0,2.025f,-1.5f,1.35f,4.25f,8.5f);
        var reactor = Place("FoundryHeliosCore",fixtures,0,-1.5f,0);

        // Distinct workshop silhouettes identify each firing lane.
        Place("FoundryBench",fixtures,-8.45f,11.85f,180);
        Block(structure,"Workshop", -8.45f,1.025f,11.85f,2.9f,2.25f,1.18f);
        Place("FoundryRescueCart",fixtures,-16.76f,-5.72f,90);
        Block(structure,"Rescue trolley", -16.76f,.725f,-5.72f,1.24f,1.65f,2.4f);
        Place("FoundryArchive",fixtures,16.80f,8.2f,-90);
        Block(structure,"Data archive",16.8f,1.15f,8.2f,1.18f,2.5f,1.90f);

        // Workshop, departure, rescue and archive crews share the same
        // replaceable ash panels. Only the narrow handling belt changes.
        Cover("NorthCover",-7,8.5f,180,"FND_Ochre");
        Cover("SouthCover",7,-6.5f,0,"FND_Carbon");
        Cover("WestCover",-11.5f,-1.5f,90,"FND_Ember");
        Cover("EastCover",11.5f,5,-90,"FND_Verdigris");
        Block(structure,"RaisedPlatform",12.5f,.35f,-10,8,.9f,5);
        var platformModel = Place("FoundryEgress",fixtures,12.5f,-10,0);
        // The incline rises from the interior approach. Centre is shifted down by half its normal thickness.
        var ramp = Block(structure,"Service ramp",7,.235f,-10,3.2f,.23f,3.6f);
        ramp.transform.localRotation = Quaternion.Euler(0,0,16.7f);
        Place("FoundryShoreStep",fixtures,7,-10,0);
        var entry = Mark("Entry",gameplay,new Vector3(-1.25f,.05f,-10.5f));
        entry.localRotation = Quaternion.Euler(0,-17,0);
        var station = deck.AddComponent<HeliosStation>();
        var supplyA=Mark("Trauma locker",gameplay,new Vector3(-16.94f,-.1f,3.38f));
        supplyA.localRotation=Quaternion.Euler(0,90f,0);
        var supplyB=Mark("Service locker",gameplay,new Vector3(16.94f,-.1f,-3.25f));
        supplyB.localRotation=Quaternion.Euler(0,-90f,0);
        station.Configure(gate,fans.ToArray(),entry,new[]{supplyA,supplyB});
        station.BindSystems(leaf,Part(surround,"Signal_Gate"),Part(reactor,"Pulse_Core"),Part(platformModel,"Signal_Egress"));
        if (PrefabUtility.SaveAsPrefabAsset(deck, Path) == null) throw new InvalidOperationException("Layout save failed");
        Debug.Log($"STATION_BAKED fans={fans.Count} colliders={deck.GetComponentsInChildren<Collider>().Length}");
    }

    internal static Material Material(string key)
    {
        var result = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Integrated/" + key + ".mat");
        if (!result) throw new InvalidOperationException("Unbound station surface " + key);
        return result;
    }

    internal static Material DeckSurface(string key, Color color, float pitch, bool lanes)
    {
        string path = "Assets/Art/Integrated/" + key + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Iron Tide/Deck plating");
        if (!shader) throw new InvalidOperationException("Missing plating shader");
        if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat,path); }
        mat.shader = shader;
        // The light zinc coating and the oxide walkway have independent reflectance.
        float value = Vector3.Dot(new Vector3(color.r,color.g,color.b),new Vector3(.299f,.587f,.114f));
        mat.color = lanes ? new Color(.422f,.424f,.427f) :
            Color.Lerp(color, new Color(value,value*.994f,value*.971f),.78f);
        mat.SetColor("_Trim",new Color(.77f,.448f,.165f));
        mat.SetFloat("_BaseSmoothness", .515f);
        if (key == "DeckSteel") HeliosPressArt.Floor(mat);
        mat.SetFloat("_Pitch", pitch);
        ServiceSheet.Apply(mat,key);
        mat.SetFloat("_Lane", lanes ? 1f : 0f);
        const string plate = "Assets/Art/Foundry/Surfaces/FND_DeckPlate_";
        mat.mainTexture = StationArtImporter.Texture(plate+"BaseColor.png",false);
        mat.SetTexture("_MetallicGlossMap",StationArtImporter.Texture(plate+"MetallicGloss.png",true));
        mat.SetTexture("_BumpMap",StationArtImporter.Texture(plate+"Normal.png",true,true));
        EditorUtility.SetDirty(mat);
        return mat;
    }

    internal static Transform Mark(string name, Transform parent, Vector3 at)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent,false);
        t.localPosition = at;
        return t;
    }

    internal static MeshRenderer Part(Transform root, string key)
    {
        foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>())
            if(renderer.name.StartsWith(key,StringComparison.Ordinal)) return renderer;
        throw new InvalidOperationException("Missing " + key + " on " + root.name);
    }

    internal static GameObject Block(Transform parent, string name, float x,float y,float z,float w,float h,float d)
    {
        var marker = Mark(name,parent,new Vector3(x,y,z));
        marker.gameObject.layer = RuntimeNavMeshBuilder.GeometryLayer;
        marker.gameObject.AddComponent<BoxCollider>().size = new Vector3(w,h,d);
        return marker.gameObject;
    }

    internal static GameObject Box(Transform parent, string name, float x,float y,float z,float w,float h,float d,Material material,bool solid=true)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name;
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition = new Vector3(x,y,z);
        obj.transform.localScale = new Vector3(w,h,d);
        obj.GetComponent<MeshRenderer>().sharedMaterial = material;
        if (solid) obj.layer = RuntimeNavMeshBuilder.GeometryLayer;
        else Object.DestroyImmediate(obj.GetComponent<Collider>());
        return obj;
    }

    private Transform Place(string name, Transform parent, float x, float z, float yaw)
    {
        var obj = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Station/" + name));
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition = new Vector3(x,-.1f,z);
        obj.transform.localRotation = Quaternion.Euler(0,yaw,0);
        foreach(var child in obj.GetComponentsInChildren<MeshFilter>())
            if (child.name.StartsWith("Rotor", StringComparison.Ordinal)) fans.Add(child.transform);
        return obj.transform;
    }

    private void Cover(string name,float x,float z,float yaw,string belt)
    {
        var anchor = Mark(name,structure,new Vector3(x,0,z));
        anchor.localRotation = Quaternion.Euler(0,yaw,0);
        anchor.gameObject.layer = RuntimeNavMeshBuilder.GeometryLayer;
        var collision = anchor.gameObject.AddComponent<BoxCollider>();
        collision.size = new Vector3(5.5f,2,1f);
        collision.center = new Vector3(0,.9f,0);
        var body=Place("FoundryCover",anchor,0,0,0);
        var band=Part(body,"FoundryCover_Ember");
        band.sharedMaterial=Material(belt);
        PrefabUtility.RecordPrefabInstancePropertyModifications(band);
    }
}
