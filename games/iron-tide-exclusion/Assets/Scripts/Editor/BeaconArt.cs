using System;
using System.IO;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Blender's evaluated snapshot supplies the extents and element counts.
// Check actual Unity data, including the meter ID on every triangle corner.
public static class BeaconArt
{
    private const string Root="Assets/Art/Armory/";
    private const string Shaders=Root+"Beacons/";
    [Serializable] private sealed class Receipt
    {
        public int grid=0,triangles=0;
        public float pitch_m=0;
        public Cell[] cells=null;
    }
    [Serializable] private sealed class Cell
    {
        public string key=null;
        public int triangles=0;
        public float[] unity_min=null,unity_max=null;
        public Vector3 Point(float[] p)=>new Vector3(p[0],p[1],p[2]);
    }

    [MenuItem("Iron Tide Exclusion/Art/Sync A4 and L5")]
    public static void Generate()
    {
        Sync("A4");
        Sync("L5");
        AssetDatabase.SaveAssets();
    }

    private static void Sync(string id)
    {
        var root=new GameObject(id);
        try
        {
            var near=Level(root,false);
            var field=Level(root,true);
            var lod=root.AddComponent<LODGroup>();
            lod.fadeMode=LODFadeMode.None;
            lod.SetLODs(new[]{new LOD(.088f,near),new LOD(0f,field)});
            lod.localReferencePoint=Vector3.zero;
            // Include the full sweep even though the saved pose is closed.
            lod.size=id=="L5"?.164f:.14f;
            if(!PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/Station/"+id+".prefab"))
                throw new InvalidOperationException("Beacon prefab "+id);
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static MeshRenderer[] Level(GameObject root,bool field)
    {
        string id=root.name;
        bool arc=id=="A4";
        string key=id+(field?"/Field/":"/");
        string folder=Root+key;
        string receipt="Evidence/Armory/"+key+"fabrication.json";
        var info=JsonUtility.FromJson<Receipt>(File.ReadAllText(receipt));
        var asset=BakedEquipment.Import(folder+id+".fbx");
        var model=(GameObject)PrefabUtility.InstantiatePrefab(asset);
        model.name=field?"Field":"Near";
        model.transform.SetParent(root.transform,false);
        var parts=model.GetComponentsInChildren<MeshRenderer>(true);
        if(parts.Length!=(arc?3:4) || parts.Length!=info.cells.Length ||
            info.grid!=1254 || Mathf.Abs(info.pitch_m-.000092f)>1e-8f ||
            model.GetComponentInChildren<Collider>(true)||model.GetComponentInChildren<MonoBehaviour>(true))
            throw new InvalidOperationException("Unexpected hierarchy or scale "+key);

        Material shell=BakedEquipment.Finish(folder,id,Shaders+"Beacon.shader");
        int side=field?1024:4096;
        shell.SetTexture("_MainTex",BakedEquipment.Stock(folder+id+"_Coat",true,side));
        shell.SetTexture("_Response",BakedEquipment.Stock(folder+id+"_Response",false,side));
        shell.SetFloat("_Inductor",arc?1:0);
        shell.SetFloat("_FieldMesh",field?1:0);
        shell.SetFloat("_Ticker",0);
        shell.SetVector("_Reading",new Vector4(0,arc?4:5,0,1));
        EditorUtility.SetDirty(shell);
        var glass=arc?BakedEquipment.Finish(Root+id+"/","Capsule",Shaders+"Capsule.shader"):null;
        var names=new HashSet<string>();
        int total=0;
        foreach(var part in parts)
        {
            var sub=Array.Find(info.cells,q=>q.key==part.name);
            var mesh=part.GetComponent<MeshFilter>().sharedMesh;
            if(sub==null || !names.Add(part.name) || !mesh || mesh.subMeshCount!=1 ||
               mesh.GetIndexCount(0)!=3*sub.triangles || !mesh.HasVertexAttribute(VertexAttribute.Normal) ||
               !mesh.HasVertexAttribute(VertexAttribute.Tangent) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
               !mesh.HasVertexAttribute(VertexAttribute.TexCoord1) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord2))
                throw new InvalidOperationException("Unexpected beacon mesh "+key+part.name);
            total+=sub.triangles;
            if(Vector3.Distance(part.bounds.min,sub.Point(sub.unity_min))>.00002f ||
               Vector3.Distance(part.bounds.max,sub.Point(sub.unity_max))>.00002f)
                throw new InvalidOperationException("Registered bounds "+key+part.name+" "+part.bounds.ToString("F6"));
            CheckChannels(part.transform,mesh,field);
            bool pane=part.name=="A4_Glaze";
            part.shadowCastingMode=pane?ShadowCastingMode.Off:ShadowCastingMode.On;
            part.receiveShadows=!pane;
            part.sharedMaterial=pane?glass:shell;
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
        }
        if(total!=info.triangles || total>(field?6000:87000))throw new InvalidOperationException("Triangle budget "+key);
        PrefabUtility.RecordPrefabInstancePropertyModifications(model);
        PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
        Debug.Log($"BEACON_READY {key} meshes={parts.Length} triangles={total} maps={side}");
        return parts;
    }

    public static void CheckChannels(Transform part,Mesh mesh,bool field)
    {
        bool arc=part.name.StartsWith("A4_",StringComparison.Ordinal);
        bool glass=part.name=="A4_Glaze";
        int bars=arc?4:5;
        using var snap=MeshUtility.AcquireReadOnlyMeshData(mesh);
        var data=snap[0];
        using var v=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
        using var uv=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var address=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var sheet=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        data.GetVertices(v);data.GetUVs(0,uv);data.GetUVs(1,address);data.GetUVs(2,sheet);
        int both=0,seen=0,materials=0;
        for(int i=0;i<v.Length;i++)
        {
            Vector3 p=part.TransformPoint(v[i]);
            Vector2 pixel=sheet[i];
            var expected=new Vector2(.5f-p.x/.115368f,.5f+p.y/.115368f);
            int type=Mathf.RoundToInt(address[i].x),lamp=Mathf.RoundToInt(address[i].y);
            if((pixel-expected).sqrMagnitude>1e-7f || type<0 || type>10 ||
                Mathf.Abs(type-address[i].x)>.001f || Mathf.Abs(lamp-address[i].y)>.001f ||
                uv[i].x<0 || uv[i].x>1 || uv[i].y<0 || uv[i].y>1 ||
                glass!=(type==4) || (type==4?Math.Abs(lamp)!=1:type==2?lamp<1||lamp>bars:lamp!=0))
                throw new InvalidOperationException($"Invalid beacon stock {part.name} at {p:F5} expected {expected:F5} got {pixel:F5} tag {address[i]}");
            materials|=1<<type;
            if(glass)both|=lamp>0?1:2;
            if(type!=2)continue;
            float x=(lamp-.5f*(bars+1))*(arc?58.3f:56f)-(arc?1.4f:2.25f);
            Vector3 center=new Vector3(-x,arc?456:-340,arc?430:218)*.000092f;
            if(Vector3.Distance(p,center)>.00278f)
                throw new InvalidOperationException($"Lamp order {part.name} {lamp} at {p:F6}");
            seen|=1<<lamp;
        }
        int expectedTypes=part.name switch
        {
            "L5_Case"=>1|2|4|128|256|512,
            "A4_Case"=>1|2|4|8|1024|(field?0:32),
            "A4_Glaze"=>16, "A4_Electrode"=>3,
            "L5_Reed"=>65, "L5_Port"=>1, "L5_Starboard"=>1,
            _=>0
        };
        bool housing=part.name.EndsWith("_Case",StringComparison.Ordinal);
        if(expectedTypes!=materials || both!=(glass?3:0) || seen!=(housing?(2<<bars)-2:0))
            throw new InvalidOperationException($"Incomplete beacon address set on {part.name}: {materials}, {seen}, {both}");
    }
}
