using System;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static class R8Art
{
    private const string Art="Assets/Art/Armory/R8/";
    private const string Prefab="Assets/Resources/Station/R8.prefab";

    [MenuItem("Iron Tide Exclusion/Art/Sync R8")]
    public static void Generate()
    {
        var asset=BakedEquipment.Import(Art+"R8.fbx");
        var root=new GameObject("R8");
        try
        {
            var model=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.transform.SetParent(root.transform,false);
            var surfaces=model.GetComponentsInChildren<MeshRenderer>(true);
            if(surfaces.Length!=1 || model.GetComponentsInChildren<Collider>(true).Length!=0)
                throw new InvalidOperationException("R8 must be a single noncolliding surface");
            var part=surfaces[0];
            var mesh=part.GetComponent<MeshFilter>().sharedMesh;
            if(!mesh||mesh.subMeshCount!=1||mesh.GetIndexCount(0)!=47174*3||
               !mesh.HasVertexAttribute(VertexAttribute.Normal)||!mesh.HasVertexAttribute(VertexAttribute.Tangent)||
               !mesh.HasVertexAttribute(VertexAttribute.TexCoord0)||!mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                throw new InvalidOperationException("R8 vertex format or triangle count changed");
            CheckRegistration(model.transform,part.transform,mesh);
            var box=part.bounds;
            if(Vector3.Distance(box.size,new Vector3(.18486f,.031314f,.176948f))>.0005f || Mathf.Abs(box.min.y+.01533f)>.0005f)
                throw new InvalidOperationException("R8 pivot changed "+box);
            var mat=BakedEquipment.Finish(Art,"R8");
            mat.SetTexture("_MainTex",BakedEquipment.Stock(Art+"R8_Coat",true,2048));
            mat.SetTexture("_Response",BakedEquipment.Stock(Art+"R8_Response",false,2048));
            mat.SetFloat("_Glow",1);
            Vector3 axis=part.transform.InverseTransformVector(Vector3.up);
            float scale=1/axis.magnitude;
            axis.Normalize();
            mat.SetVector("_Bearing",new Vector4(axis.x,axis.y,axis.z,scale));
            EditorUtility.SetDirty(mat);
            part.shadowCastingMode=ShadowCastingMode.On;
            part.motionVectorGenerationMode=MotionVectorGenerationMode.Object;
            part.receiveShadows=true;
            part.sharedMaterial=mat;
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
            var ready=PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            if(!ready)throw new InvalidOperationException("R8 prefab");
            Flight(ready,mat);
            AssetDatabase.SaveAssets();
            Debug.Log($"R8_READY triangles={mesh.GetIndexCount(0)/3} sectors=3 shell={box} draws=1");
        }
        finally {Object.DestroyImmediate(root);}
    }

    internal static void CheckRegistration(Transform model,Transform part,Mesh mesh)
    {
        using var snapshot=MeshUtility.AcquireReadOnlyMeshData(mesh);
        var data=snapshot[0];
        using var vertices=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
        using var sheet=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var tags=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        data.GetVertices(vertices);
        data.GetUVs(0,sheet);
        data.GetUVs(1,tags);
        // The northern tip sits farther from the origin than the lower
        // shell. Rotate the imported child while keeping the hand pivot fixed.
        float top=0,bottom=0;
        for(int i=0;i<data.vertexCount;i++)
        {
            var p=part.TransformPoint(vertices[i]);
            top=Mathf.Max(top,p.z);
            bottom=Mathf.Min(bottom,p.z);
        }
        if(top<-bottom)model.rotation=Quaternion.AngleAxis(180,Vector3.up)*model.rotation;
        int present=0,zones=0,bolts=0;
        Vector2[] sockets={new Vector2(.030012f,.082492f),new Vector2(.064780f,-.064616f),
            new Vector2(-.08364f,-.021484f)};
        for(int i=0;i<data.vertexCount;i++)
        {
            Vector3 p=part.TransformPoint(vertices[i]);
            var planar=new Vector2(p.x,p.z);
            if(!(p.sqrMagnitude<=.106f*.106f && planar.sqrMagnitude>=.0236f*.0236f))
                throw new InvalidOperationException($"R8 grip opening or collision radius {p:F5}");
            if(!(sheet[i].x>0&&sheet[i].y>0&&sheet[i].x<1&&sheet[i].y<1))
                throw new InvalidOperationException($"R8 chart overflow {sheet[i]}");
            int kind=Mathf.RoundToInt(tags[i].x),zone=Mathf.RoundToInt(tags[i].y);
            if(kind<0 || kind>8 || zone<0 || zone>2 ||
               (tags[i]-new Vector2(kind,zone)).sqrMagnitude>1e-8f ||
               (zone==1 && kind!=1)||(zone==2 && kind!=3))
                throw new InvalidOperationException("R8 coating tag "+tags[i]);
            present|=1<<kind;
            zones|=1<<zone;
            if(kind!=7 || p.y<.0106f)continue;
            for(int j=0;j<sockets.Length;j++)
                if((planar-sockets[j]).sqrMagnitude<.005f*.005f)bolts|=1<<j;
        }
        if(present!=0x1ff || zones!=7 || bolts!=7)
            throw new InvalidOperationException($"R8 missing finish or incorrect orientation {present}/{zones}/{bolts}");
    }

    // Only the airborne copy needs a distance switch. Keep the exhibit
    // and the hand attachment free of LOD groups or invisible renderers.
    private static void Flight(GameObject near,Material coat)
    {
        const string target="Assets/Resources/Station/R8Flight.prefab";
        var source=BakedEquipment.Import(Art+"R8Flight.fbx");
        var root=new GameObject("R8 flight");
        try
        {
            var close=(GameObject)PrefabUtility.InstantiatePrefab(near);
            close.transform.SetParent(root.transform,false);
            var high=close.GetComponentInChildren<MeshRenderer>(true);
            var model=(GameObject)PrefabUtility.InstantiatePrefab(source);
            model.transform.SetParent(root.transform,false);
            var low=model.GetComponentInChildren<MeshRenderer>(true);
            var mesh=low.GetComponent<MeshFilter>().sharedMesh;
            if(!mesh||mesh.subMeshCount!=1||mesh.GetIndexCount(0)!=6152*3||!mesh.HasVertexAttribute(VertexAttribute.Tangent))
                throw new InvalidOperationException("R8 transit mesh or tangent field changed");
            CheckRegistration(model.transform,low.transform,mesh);
            if((high.bounds.size-low.bounds.size).magnitude>.0018f ||
                (high.bounds.center-low.bounds.center).magnitude>.001f ||
                Quaternion.Angle(high.transform.rotation,low.transform.rotation)>.1f)
                throw new InvalidOperationException("R8 in-flight model does not register");
            low.sharedMaterial=coat;
            low.shadowCastingMode=ShadowCastingMode.Off;
            low.receiveShadows=false;
            low.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(low);
            var group=root.AddComponent<LODGroup>();
            var levels=new[]{new LOD(.066f,new Renderer[]{high}),new LOD(0,new Renderer[]{low})};
            group.SetLODs(levels);
            group.localReferencePoint=Vector3.zero;
            group.size=.212f;
            group.fadeMode=LODFadeMode.None;
            if(!PrefabUtility.SaveAsPrefabAsset(root,target))throw new InvalidOperationException("R8 flight prefab");
            Debug.Log($"R8_FLIGHT near=47174 far={mesh.GetIndexCount(0)/3} draws=1 switch=0.066");
        }
        finally{Object.DestroyImmediate(root);}
    }
}
