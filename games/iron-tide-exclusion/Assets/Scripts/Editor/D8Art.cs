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
public static class D8Art
{
    private const float Pitch=.000264f;
    private static readonly Vector3 Hub=new Vector3(-74.75f,801.75f,0)*Pitch;
    private const string Root="Assets/Art/Armory/";
    private const string Shaders=Root+"D8/";
    [Serializable] private sealed class Receipt
    {
        public int[] grid=null;
        public int triangles=0;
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

    [MenuItem("Iron Tide Exclusion/Art/Sync D8")]
    public static void Generate()
    {
        Sync("D8");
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
            lod.SetLODs(new[]{new LOD(.127f,near),new LOD(0f,field)});
            lod.localReferencePoint=Vector3.up*.068f;
            lod.size=.414f;
            if(!PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/Station/"+id+".prefab"))
                throw new InvalidOperationException("D8 prefab "+id);
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static MeshRenderer[] Level(GameObject root,bool field)
    {
        string id=root.name;
        string key=id+(field?"/Field/":"/");
        string folder=Root+key;
        string receipt="Evidence/Armory/"+key+"fabrication.json";
        var info=JsonUtility.FromJson<Receipt>(File.ReadAllText(receipt));
        var asset=BakedEquipment.Import(folder+id+".fbx");
        var model=(GameObject)PrefabUtility.InstantiatePrefab(asset);
        model.name=field?"Field":"Near";
        model.transform.SetParent(root.transform,false);
        var parts=model.GetComponentsInChildren<MeshRenderer>(true);
        if(parts.Length!=4 || parts.Length!=info.cells.Length ||
            info.grid.Length!=2 || info.grid[0]!=1024 || info.grid[1]!=1536 || Mathf.Abs(info.pitch_m-Pitch)>1e-8f ||
            model.GetComponentInChildren<Collider>(true)||model.GetComponentInChildren<MonoBehaviour>(true))
            throw new InvalidOperationException("Unexpected hierarchy or scale "+key);

        Material shell=BakedEquipment.Finish(folder,id,Shaders+"D8.shader");
        int side=field?1024:4096;
        shell.SetTexture("_MainTex",BakedEquipment.Stock(folder+id+"_Coat",true,side));
        shell.SetTexture("_Response",BakedEquipment.Stock(folder+id+"_Response",false,side));
        shell.SetVector("_Impact",Vector4.zero);
        EditorUtility.SetDirty(shell);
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
                throw new InvalidOperationException("Unexpected hammer mesh "+key+part.name);
            total+=sub.triangles;
            if(Vector3.Distance(part.bounds.min,sub.Point(sub.unity_min))>.00002f ||
               Vector3.Distance(part.bounds.max,sub.Point(sub.unity_max))>.00002f)
                throw new InvalidOperationException("Registered bounds "+key+part.name+" "+part.bounds.ToString("F6"));
            CheckChannels(part.transform,mesh);
            part.shadowCastingMode=ShadowCastingMode.On;
            part.receiveShadows=true;
            part.sharedMaterial=shell;
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
        }
        if(total!=info.triangles || total>(field?20000:102000))throw new InvalidOperationException("Triangle budget "+key);
        PrefabUtility.RecordPrefabInstancePropertyModifications(model);
        PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
        Debug.Log($"D8_READY {key} meshes={parts.Length} triangles={total} maps={side}");
        return parts;
    }

    public static void CheckChannels(Transform part,Mesh mesh)
    {
        using var snap=MeshUtility.AcquireReadOnlyMeshData(mesh);
        var data=snap[0];
        using var v=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
        using var uv=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var address=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var sheet=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        data.GetVertices(v);data.GetUVs(0,uv);data.GetUVs(1,address);data.GetUVs(2,sheet);
        int front=0,back=0,materials=0;
        for(int i=0;i<v.Length;i++)
        {
            Vector3 p=part.TransformPoint(v[i]);
            Vector2 pixel=sheet[i];
            var expected=new Vector2((521-p.x/Pitch)/1024f,(510+p.y/Pitch)/1536f);
            int type=Mathf.RoundToInt(address[i].x),lamp=Mathf.RoundToInt(address[i].y);
            if((pixel-expected).sqrMagnitude>1e-7f || type<0 || type>5 ||
                Mathf.Abs(type-address[i].x)>.001f || Mathf.Abs(lamp-address[i].y)>.001f ||
                uv[i].x<0 || uv[i].x>1 || uv[i].y<0 || uv[i].y>1 ||
                (type==1||type==2?lamp<1||lamp>3:lamp!=0))
                throw new InvalidOperationException($"Invalid D8 stock {part.name} at {p:F5} expected {expected:F5} got {pixel:F5} tag {address[i]}");
            materials|=1<<type;
            if(type==1)
            {
                Vector3 q=(p-Hub)/Pitch;
                float r=new Vector2(q.x,q.y).magnitude;
                float a=Mathf.Atan2(q.y,-q.x)*Mathf.Rad2Deg;
                if(r<106 || r>126 || Mathf.Abs(Mathf.DeltaAngle(a,30+120*(lamp-1)))>30 || Mathf.Abs(q.z)<120)
                    throw new InvalidOperationException($"Bad D8 light guide {lamp} {p:F6}");
                if(q.z>0)front|=1<<lamp;
                else back|=1<<lamp;
            }
            if(type==2)
            {
                float row=1026-237.8f+(2-lamp)*39;
                if(Mathf.Abs(p.y/Pitch-row)>7.1f || p.x>-.117f)
                    throw new InvalidOperationException($"Bad D8 charge gauge {lamp} {p:F6}");
                front|=1<<lamp;
            }
        }
        int expectedTypes=part.name switch
        {
            "D8_Stock"=>1|4|8|32,
            "D8_Anvil"=>1|16,
            "D8_Spool"=>1|2,
            "D8_Boot"=>1,
            _=>0
        };
        bool spool=part.name=="D8_Spool";
        if(expectedTypes!=materials || back!=(spool?14:0) || front!=(part.name=="D8_Stock"||spool?14:0))
            throw new InvalidOperationException($"Incomplete D8 address set on {part.name}: {materials}, {front}, {back}");
    }
}
