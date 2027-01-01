using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using Object=UnityEngine.Object;

public static class BracerArt
{
    const string Folder="Assets/Art/Sentinels/Bracer/";
    [Serializable] sealed class Receipt
    {
        public int triangles=0;
        public Cell[] cells=null;
    }
    [Serializable] sealed class Cell
    {
        public string key=null,parent=null;
        public int triangles=0;
        public float[] unity_min=null,unity_max=null,unity_pivot=null;
    }
    static Vector3 V(float[] p)=>new Vector3(p[0],p[1],p[2]);
    static Receipt Plan(string f)=>JsonUtility.FromJson<Receipt>(File.ReadAllText(f+"Bracer.json"));
    [MenuItem("Iron Tide Exclusion/Art/Sync K-12")]
    public static void Generate()
    {
        var root=new GameObject("Bracer");
        try
        {
            var plan=Plan(Folder);
            if(plan.cells.Length!=17)throw new InvalidOperationException("Expected 17 rigid groups");
            var map=new Dictionary<string,Transform>();
            var bones=new Transform[17];
            for(int i=0;i<17;i++)
            {
                string name=plan.cells[i].key.Substring("Bracer_".Length);
                var bone=bones[i]=new GameObject(name).transform;
                bone.SetParent(root.transform,false);
                bone.position=V(plan.cells[i].unity_pivot);
                map.Add(name,bone);
            }
            for(int i=0;i<17;i++)
            {
                string parent=plan.cells[i].parent;
                if(!string.IsNullOrEmpty(parent))bones[i].SetParent(map[parent],true);
            }
            var near=Level(root,bones,false);
            var field=Level(root,bones,true);
            var lod=root.AddComponent<LODGroup>();
            lod.fadeMode=LODFadeMode.None;
            lod.SetLODs(new[]{new LOD(.39f,new Renderer[]{near}),new LOD(0,new Renderer[]{field})});
            lod.localReferencePoint=Vector3.up*.52f;
            lod.size=1.98f;
            var rig=root.AddComponent<BracerRig>();
            rig.Author(near,field);
            if(!rig.Ready || !PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/Station/Bracer.prefab"))
                throw new InvalidOperationException("Bracer rig incomplete");
            AssetDatabase.SaveAssets();
            Debug.Log("BRACER_READY 17 pivots, two skins");
        }
        finally{Object.DestroyImmediate(root);}
    }
    static SkinnedMeshRenderer Level(GameObject root,Transform[] bones,bool field)
    {
        string dir=Folder+(field?"Field/":"");
        var manifest=Plan(dir);
        var fbx=BakedEquipment.Import(dir+"Bracer.fbx");
        var source=(GameObject)PrefabUtility.InstantiatePrefab(fbx);
        try
        {
            source.transform.rotation=Quaternion.Euler(0,-90,0);
            var parts=source.GetComponentsInChildren<MeshFilter>(true);
            if(parts.Length!=17)throw new InvalidOperationException("Bracer part count "+parts.Length);
            var entries=new CombineInstance[17];
            var poses=new Matrix4x4[17];
            int n=0;
            for(int i=0;i<bones.Length;i++)
            {
                var c=Array.Find(manifest.cells,e=>e.key=="Bracer_"+bones[i].name);
                var part=Array.Find(parts,e=>e.name==c.key);
                if(!part || !part.sharedMesh)throw new InvalidOperationException("Missing "+c.key);
                var m=part.sharedMesh;
                if(m.GetIndexCount(0)!=3*c.triangles || !m.HasVertexAttribute(VertexAttribute.TexCoord1) ||
                   !m.HasVertexAttribute(VertexAttribute.Tangent))
                    throw new InvalidOperationException("Bad import "+part.name);
                var b=part.GetComponent<MeshRenderer>().bounds;
                if(Vector3.Distance(b.min,V(c.unity_min))>.00015f ||Vector3.Distance(b.max,V(c.unity_max))>.00015f ||
                   Vector3.Distance(bones[i].position,V(c.unity_pivot))>.00001f)
                    throw new InvalidOperationException("Bracer registration "+c.key+" "+b.ToString("F6"));
                entries[i]=new CombineInstance{mesh=m,transform=part.transform.localToWorldMatrix,subMeshIndex=0};
                poses[i]=bones[i].worldToLocalMatrix;
                n+=m.vertexCount;
            }
            string name=field?"BracerField":"BracerNear";
            string path=dir+name+".asset";
            var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};
            mesh.CombineMeshes(entries,true,true,false);
            if(mesh.vertexCount!=n || mesh.GetIndexCount(0)!=3*manifest.triangles)
                throw new InvalidOperationException($"Bad Bracer skin {mesh.vertexCount}/{n}");
            int offset=0;
            var weights=new BoneWeight[n];
            for(int i=0;i<entries.Length;i++)
            {
                var w=new BoneWeight{boneIndex0=i,weight0=1};
                for(int j=0;j<entries[i].mesh.vertexCount;j++)weights[offset++]=w;
            }
            mesh.bindposes=poses;
            mesh.boneWeights=weights;
            mesh.RecalculateBounds();
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing)
            {
                EditorUtility.CopySerialized(mesh,existing);
                Object.DestroyImmediate(mesh);
                mesh=existing;
                EditorUtility.SetDirty(mesh);
            }
            else AssetDatabase.CreateAsset(mesh,path);
            int size=field?1024:4096;
            var mat=BakedEquipment.Finish(dir,name,Folder+"Bracer.shader");
            mat.SetTexture("_MainTex",BakedEquipment.Stock(dir+"Bracer_Coat",true,size));
            mat.SetTexture("_Response",BakedEquipment.Stock(dir+"Bracer_Response",false,size));
            EditorUtility.SetDirty(mat);
            var skin=new GameObject(name).AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(root.transform,false);
            skin.bones=bones;
            skin.rootBone=bones[0];
            skin.sharedMesh=mesh;
            skin.sharedMaterial=mat;
            skin.quality=SkinQuality.Bone1;
            skin.localBounds=new Bounds(new Vector3(0,-.1f,0),new Vector3(1.45f,1.8f,2.75f));
            skin.updateWhenOffscreen=false;
            skin.shadowCastingMode=ShadowCastingMode.On;
            skin.receiveShadows=true;
            return skin;
        }
        finally{Object.DestroyImmediate(source);}
    }
}
