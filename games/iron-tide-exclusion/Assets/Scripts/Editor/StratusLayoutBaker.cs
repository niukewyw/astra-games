using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static StratusImport;

/// <summary>Rebuild the matching materials and playfield from the Blender metrology export.
/// FBX remains linked. Collision volumes and navigation use their own metric survey.</summary>
public static class StratusLayoutBaker
{
    public const string Prefab = "Assets/Resources/Station/StratusDeck.prefab";
    private const string Sky = "Assets/Resources/Station/StratusSky.mat";

#pragma warning disable CS0649
    [Serializable] private sealed class Coating
    {
        public string name;
        public float[] tint;
        public float metallic, smooth, abrasion, relief, emission;
    }
    [Serializable] private sealed class Table { public int width; public Coating[] items; }
    [Serializable] private sealed class Solid
    {
        public string id, kind;
        public Vector3 place, size, up, forward;
    }
    [Serializable] private sealed class Mount { public Vector3 place; public float yaw; }
    [Serializable] private sealed class Post { public string id,type; public Vector3[] points; }
    [Serializable] private sealed class Layout
    {
        public int version;
        public string source;
        public Vector3 entry, eye, core, fan, axis;
        public Solid[] solids;
        public Post[] guards;
        public Mount[] lockers;
        public Vector3[] reserves, zones;
    }
#pragma warning restore CS0649

    private static Texture2D Stocks()
    {
        var table=Read<Table>("finishes");
        if(table.width!=64 || table.items.Length>table.width)throw new InvalidOperationException("Invalid coating table");
        const string path=Art+"Stocks.asset";
        var outmap=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(!outmap)
        {
            outmap=new Texture2D(table.width,4,TextureFormat.RGBAHalf,false,true);
            AssetDatabase.CreateAsset(outmap,path);
        }
        outmap.filterMode=FilterMode.Point;
        outmap.wrapMode=TextureWrapMode.Clamp;
        var pixels=new Color[table.width*4];
        for(int i=0;i<table.items.Length;i++)
        {
            var coat=table.items[i];
            var rgb=coat.tint;
            pixels[i]=new Color(rgb[0],rgb[1],rgb[2],coat.metallic);
            pixels[i+table.width]=new Color(coat.smooth,coat.abrasion,coat.relief,coat.emission);
            pixels[i+2*table.width]=new Color(coat.name=="Walk"?1:0,coat.name is "Copper" or "Bronze"?1:0,
                1f,coat.name is "Optic" or "Blue"?1:0);
        }
        outmap.SetPixels(pixels);
        outmap.Apply(false,false);
        EditorUtility.SetDirty(outmap);
        return outmap;
    }

    private static Material Coated(string label,string file=null)
    {
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(Art+label+".shader");
        if(!shader || ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Invalid Stratus shader "+label);
        var path=file??Art+label+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat) { mat=new Material(shader); AssetDatabase.CreateAsset(mat,path); }
        else mat.shader=shader;
        EditorUtility.SetDirty(mat);
        return mat;
    }
    private static Texture2D Tile(string label)
    {
        var tile=AssetDatabase.LoadAssetAtPath<Texture2D>(Art+label+".png");
        if(!tile)throw new InvalidOperationException("Missing "+label);
        return tile;
    }
    private static Dictionary<string,Material> Materials()
    {
        var alloy=Coated("VentSkin");
        alloy.SetTexture("_Stock",Stocks());
        alloy.SetTexture("_Wear",Tile("Granules"));
        alloy.SetTexture("_Enamel",Tile("Bristle"));
        alloy.SetTexture("_Traction",Tile("Grip"));
        alloy.SetTexture("_Footprint",Tile("Bearing"));
        var pressure=Coated("Pressure");
        pressure.SetTexture("_Veil",Tile("Granules"));
        var cabin=Coated("Cabin");
        cabin.SetTexture("_Wear",Tile("Granules"));
        var atmosphere=Coated("StratusSky",Sky);
        atmosphere.SetTexture("_Band",Tile("StratusCloud"));
        return new Dictionary<string,Material> { ["Surface"]=alloy,["Cabin"]=cabin,["Pressure"]=pressure };
    }
    private static Vector3[] AtPivot(Vector3[] feet) =>
        Array.ConvertAll(feet,p=>p+Vector3.up*NavMeshMovementAgent.PivotHeight);

    [MenuItem("Iron Tide Exclusion/Level/Rebuild Stratus")]
    public static void Bake()
    {
        StratusImport.Check();
        var survey=Read<Survey>("fabrication");
        var layout=Read<Layout>("survey");
        if(layout.version!=1 || layout.source!=survey.signature || layout.solids.Length<100 ||
           Vector3.Distance(layout.eye,StratusDeck.ReferenceEye)>.0001f)
            throw new InvalidOperationException("Stratus sources are out of sync");
        var coats=Materials();
        var root=new GameObject("StratusDeck");
        try
        {
            Transform New(string id,Vector3 where,Transform owner=null)
            {
                var item=new GameObject(id).transform;
                item.SetParent(owner?owner:root.transform,false);
                item.localPosition=where;
                return item;
            }
            var deck=root.AddComponent<StratusDeck>();
            var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            model.transform.SetParent(root.transform,false);
            var parts=new Dictionary<string,Renderer>();
            foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                var cell=Array.Find(survey.cells,c=>c.name==renderer.name);
                renderer.sharedMaterial=coats[cell.surface];
                bool casts=cell.surface=="Surface" && !cell.name.StartsWith("Remote",StringComparison.Ordinal);
                renderer.shadowCastingMode=casts?ShadowCastingMode.On:ShadowCastingMode.Off;
                renderer.receiveShadows=cell.surface=="Surface";
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                parts.Add(renderer.name,renderer);
            }
            if(Vector3.Distance(parts["Rotor"].transform.position,layout.fan)>.001f)
                throw new InvalidOperationException("Extractor axis mismatch");
            var fixtures=New("Frame",Vector3.zero);
            int rails=0;
            foreach(var solid in layout.solids)
            {
                var body=New(solid.id,solid.place,fixtures);
                if(solid.kind=="guard")++rails;
                body.gameObject.layer=solid.kind=="guard"?LayerMask.NameToLayer("Ignore Raycast"):RuntimeNavMeshBuilder.GeometryLayer;
                body.rotation=Quaternion.LookRotation(solid.forward,solid.up);
                body.gameObject.AddComponent<BoxCollider>().size=solid.size;
            }
            var field=New("Charge field",layout.core).gameObject.AddComponent<SphereCollider>();
            field.gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
            field.radius=.952f;
            var supplies=Array.ConvertAll(layout.lockers,x=>
            {
                var anchor=New(x.place.x<0?"West stock":"East stock",x.place);
                anchor.localRotation=Quaternion.Euler(0,x.yaw,0);
                return anchor;
            });
            var guards=Array.ConvertAll(layout.guards,x=>new MareDeck.Patrol
            {
                id=x.id,type=Enum.Parse<EnemyType>(x.type),points=AtPivot(x.points)
            });
            deck.Author(New("Entry",layout.entry),supplies,guards,AtPivot(layout.reserves),layout.zones,
                parts["Gimbal"].transform,layout.axis,parts["Rotor"].transform,parts["Heart"],parts["Register"],field,Coated("Conduction"));
            var saved=PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            if(!saved)throw new InvalidOperationException("Could not save Stratus");
            AssetDatabase.SaveAssets();
            Debug.Log($"STRATUS_BAKE cells={parts.Count} solids={layout.solids.Length} rails={rails} patrols={guards.Length} reserves={layout.reserves.Length}");
        }
        finally {Object.DestroyImmediate(root);}
    }
}
