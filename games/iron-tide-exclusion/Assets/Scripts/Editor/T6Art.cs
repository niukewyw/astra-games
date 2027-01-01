using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class T6Art
{
    private const string Art="Assets/Art/Armory/T6/";
    private const string Prefab="Assets/Resources/Station/T6.prefab";

    [MenuItem("Iron Tide Exclusion/Art/Sync T6")]
    public static void Generate()
    {
        GameObject asset=BakedEquipment.Import(Art+"T6.fbx");
        var shell=new GameObject("T6");
        try
        {
            var model=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.transform.SetParent(shell.transform,false);
            var parts=model.GetComponentsInChildren<MeshRenderer>(true);
            if(parts.Length!=7 || model.GetComponentInChildren<Collider>(true) || model.GetComponentInChildren<MonoBehaviour>(true))
                throw new InvalidOperationException("T6 must be seven separate renderers without gameplay components");
            var lookup=new Dictionary<string,int>{
                {"T6_Core",53252},{"T6_Port",12548},{"T6_Starboard",12548},
                {"T6_Intake",9704},{"T6_Exhaust",14176},{"T6_Optic",5436},{"T6_Gauge",2472}};
            Bounds box=parts[0].bounds;
            Transform glass=null;
            foreach(var part in parts)
            {
                Mesh mesh=part.GetComponent<MeshFilter>().sharedMesh;
                if(!lookup.TryGetValue(part.name,out int count) || !mesh || mesh.subMeshCount!=1 ||
                   mesh.GetIndexCount(0)!=3*count || !mesh.HasVertexAttribute(VertexAttribute.Normal) ||
                   !mesh.HasVertexAttribute(VertexAttribute.Tangent) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
                   !mesh.HasVertexAttribute(VertexAttribute.TexCoord1) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord2))
                    throw new InvalidOperationException("T6 mesh format or triangle count changed in "+part.name);
                lookup.Remove(part.name);
                CheckChannels(part.transform,mesh);
                if(part.name=="T6_Optic")glass=part.transform;
                box.Encapsulate(part.bounds);
            }
            if(!glass || lookup.Count>0 || Vector3.Distance(box.size,new Vector3(.42951f,.50589f,.18395f))>.0006f ||
                Vector3.Distance(box.center,new Vector3(0,.00522f,-.02814f))>.0006f)
                throw new InvalidOperationException("T6 physical scale or registration changed "+box);
            var mat=BakedEquipment.Finish(Art,"T6");
            mat.SetTexture("_MainTex",BakedEquipment.Stock(Art+"T6_Coat",true,4096));
            mat.SetTexture("_Response",BakedEquipment.Stock(Art+"T6_Response",false,4096));
            mat.SetTexture("_Caustic",BakedEquipment.Stock(Art+"T6_Caustic",true,1024));
            mat.SetVector("_FaceRight",glass.InverseTransformVector(Vector3.left).normalized);
            mat.SetVector("_FaceUp",glass.InverseTransformVector(Vector3.up).normalized);
            mat.SetVector("_Guard",new Vector4(0,6,0,0));
            mat.SetFloat("_FlowTime",0);
            EditorUtility.SetDirty(mat);
            foreach(var part in parts)
            {
                part.shadowCastingMode=ShadowCastingMode.On;
                part.motionVectorGenerationMode=MotionVectorGenerationMode.Object;
                part.receiveShadows=true;
                part.sharedMaterial=mat;
                PrefabUtility.RecordPrefabInstancePropertyModifications(part);
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            if(!PrefabUtility.SaveAsPrefabAsset(shell,Prefab))throw new InvalidOperationException("T6 prefab");
            AssetDatabase.SaveAssets();
            Debug.Log($"T6_READY shell={box} parts={parts.Length} triangles=110136 segments=6 axis={mat.GetVector("_FaceRight")}");
        }
        finally { Object.DestroyImmediate(shell); }
    }

    // Inspect the cooked geometry without making the player retain a CPU copy.
    public static void CheckChannels(Transform part,Mesh mesh)
    {
        using var snapshot=MeshUtility.AcquireReadOnlyMeshData(mesh);
        var data=snapshot[0];
        using var vertices=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
        using var atlas=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var bands=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var flow=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        data.GetVertices(vertices);
        data.GetUVs(0,atlas);
        data.GetUVs(1,bands);
        data.GetUVs(2,flow);
        int seen=0;
        int kinds=0;
        for(int i=0;i<vertices.Length;i++)
        {
            Vector3 p=part.TransformPoint(vertices[i]);
            Vector2 uv=atlas[i],flags=bands[i],lens=flow[i];
            int id=Mathf.RoundToInt(flags.x);
            int address=Mathf.RoundToInt(flags.y);
            if(id<0 || id>4 || address<0 || address>6 || (id==3)!=(address>0) ||
               Mathf.Abs(flags.x-id)>.001f || Mathf.Abs(flags.y-address)>.001f ||
               uv.x<0 || uv.x>1 || uv.y<0 || uv.y>1)
                throw new InvalidOperationException("T6 invalid atlas or region "+part.name+" "+uv+" "+flags);
            kinds|=1<<id;
            switch(id)
            {
                case 1:
                    int sx=part.name=="T6_Port" || part.name=="T6_Intake" ? 1 : -1;
                    int sy=part.name=="T6_Port" || part.name=="T6_Starboard" ? 1 : -1;
                    if(p.x*sx<=.01f || (p.y-.00294f)*sy<=.01f)
                        throw new InvalidOperationException("T6 displaced emitter "+part.name+" "+p);
                    break;
                case 2:
                    var expected=new Vector2(.5f-p.x/.16296f,.5f+(p.y-.00294f)/.16296f);
                    if(p.z<.036f || (lens-expected).sqrMagnitude>2.5e-6f)
                        throw new InvalidOperationException($"T6 cap changed {p:F6} uv {lens:F6} expected {expected:F6}");
                    break;
                case 3:
                    float angle=(address-3.5f)*11.95f*Mathf.Deg2Rad;
                    Vector3 center=new Vector3(.12264f*Mathf.Sin(angle),.00588f+.12264f*Mathf.Cos(angle),-.04284f);
                    if(Vector3.Distance(center,p)>.0145f)throw new InvalidOperationException($"T6 lamp {address} at {p:F6}, expected {center:F6}");
                    seen|=1<<address;
                    break;
            }
        }
        int mask=part.name switch { "T6_Gauge"=>8, "T6_Optic"=>20, "T6_Core"=>1, _=>3 };
        if(kinds!=mask || seen!=(part.name=="T6_Gauge"?126:0))
            throw new InvalidOperationException("T6 incomplete surface addresses "+part.name);
    }
}
