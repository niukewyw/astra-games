using System;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static class PointArt
{
    private const string Art="Assets/Art/Station/Point/";
    private const string Prefab="Assets/Resources/Station/ControlPlate.prefab";

    [MenuItem("Iron Tide Exclusion/Art/Sync capture plate")]
    public static void Generate()
    {
        var asset=Import();
        var root=new GameObject("Control plate");
        try
        {
            var model=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.transform.SetParent(root.transform,false);
            var surfaces=model.GetComponentsInChildren<MeshRenderer>(true);
            if(surfaces.Length!=1 || model.GetComponentsInChildren<Collider>(true).Length!=0)
                throw new InvalidOperationException("Capture plate must be a single noncolliding surface");
            var part=surfaces[0];
            var mesh=part.GetComponent<MeshFilter>().sharedMesh;
            if(!mesh||mesh.subMeshCount!=1||mesh.GetIndexCount(0)!=24464*3||
               !mesh.HasVertexAttribute(VertexAttribute.Normal)||!mesh.HasVertexAttribute(VertexAttribute.Tangent)||
               !mesh.HasVertexAttribute(VertexAttribute.TexCoord0)||!mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                throw new InvalidOperationException("Capture plate vertex format or triangle count changed");
            CheckRegistration(model.transform,part.transform,mesh);
            var box=part.bounds;
            if(Vector3.Distance(box.size,new Vector3(1.2f,.047f,1.2f))>.0005f || Mathf.Abs(box.min.y+.01f)>.0005f)
                throw new InvalidOperationException("Plate metric datum changed "+box);
            var mat=Finish();
            mat.SetTexture("_MainTex",Stock("Patina",true,2048));
            mat.SetTexture("_Milling",Stock("Milling",false,2048));
            mat.SetTexture("_Ink",Stock("Ink",false,1024));
            EditorUtility.SetDirty(mat);
            part.shadowCastingMode=ShadowCastingMode.Off;
            part.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
            part.receiveShadows=true;
            part.sharedMaterial=mat;
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
            if(!PrefabUtility.SaveAsPrefabAsset(root,Prefab))throw new InvalidOperationException("Capture plate prefab");
            AssetDatabase.SaveAssets();
            Debug.Log($"PLATE_READY triangles={mesh.GetIndexCount(0)/3} cells=24 shell={box} draws=1");
        }
        finally {Object.DestroyImmediate(root);}
    }

    private static void CheckRegistration(Transform model,Transform part,Mesh mesh)
    {
        // The Blender UV sheet and the two engine axes must both read upright.
        // Check the imported data on disk even though the player uses a GPU-only mesh.
        using var snapshot=MeshUtility.AcquireReadOnlyMeshData(mesh);
        var data=snapshot[0];
        using var vertices=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
        using var sheet=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        using var tags=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp);
        data.GetVertices(vertices);
        data.GetUVs(0,sheet);
        data.GetUVs(1,tags);
        float north=0;
        for(int i=0;i<data.vertexCount;i++)
            north+=part.TransformPoint(vertices[i]).z*(sheet[i].y-.5f);
        if(north<0)model.rotation=Quaternion.AngleAxis(180,Vector3.up)*model.rotation;
        int present=0;
        for(int i=0;i<data.vertexCount;i++)
        {
            var p=part.TransformPoint(vertices[i]);
            Vector2 q=(sheet[i]-Vector2.one*.5f)*1.204f;
            if((q-new Vector2(p.x,p.z)).sqrMagnitude>1e-6f)
                throw new InvalidOperationException($"Plate UV registration {p:F4} / {q:F4}");
            int kind=Mathf.RoundToInt(tags[i].x);
            if(kind<0 || kind>6 || Mathf.Abs(tags[i].x-kind)>.001f)
                throw new InvalidOperationException("Plate role "+tags[i]);
            if(kind!=3)continue;
            int sector=Mathf.RoundToInt(tags[i].y);
            int expected=(Mathf.RoundToInt(Mathf.Atan2(p.x,p.z)*Mathf.Rad2Deg/15)+24)%24;
            if(sector!=expected || Mathf.Abs(tags[i].y-sector)>.001f)
                throw new InvalidOperationException($"Plate index {expected} / {tags[i]}");
            present|=1<<sector;
        }
        if(present!=0xffffff)throw new InvalidOperationException("Missing plate cells");
    }

    private static GameObject Import()
    {
        const string path=Art+"ControlPlate.fbx";
        if(!(AssetImporter.GetAtPath(path) is ModelImporter fb))throw new InvalidOperationException("Control plate FBX missing");
        if(fb.importAnimation||fb.addCollider||fb.importLights||fb.importCameras||fb.generateSecondaryUV||
           fb.materialImportMode!=ModelImporterMaterialImportMode.None||fb.importNormals!=ModelImporterNormals.Import||
           fb.importTangents!=ModelImporterTangents.CalculateMikk||fb.animationType!=ModelImporterAnimationType.None||
           fb.meshCompression!=ModelImporterMeshCompression.Off||fb.isReadable||!fb.preserveHierarchy)
        {
            fb.importAnimation=fb.addCollider=fb.importLights=fb.importCameras=fb.generateSecondaryUV=fb.isReadable=false;
            fb.preserveHierarchy=true;
            fb.materialImportMode=ModelImporterMaterialImportMode.None;
            fb.importNormals=ModelImporterNormals.Import;
            fb.importTangents=ModelImporterTangents.CalculateMikk;
            fb.animationType=ModelImporterAnimationType.None;
            fb.meshCompression=ModelImporterMeshCompression.Off;
            fb.SaveAndReimport();
        }
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(!model)throw new InvalidOperationException("Unreadable Control plate export");
        return model;
    }

    private static Material Finish()
    {
        const string path=Art+"ControlPlate.mat";
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(Art+"ControlPlate.shader");
        if(!shader||ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Capture plate shader");
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat)
        {
            mat=new Material(shader){name="ControlPlate"};
            AssetDatabase.CreateAsset(mat,path);
        }
        mat.shader=shader;
        return mat;
    }

    private static Texture2D Stock(string label,bool sRGB,int size)
    {
        string path=Art+label+".png";
        if(!(AssetImporter.GetAtPath(path) is TextureImporter input))throw new InvalidOperationException("Missing plate texture "+label);
        var target=input.GetPlatformTextureSettings("Standalone");
        if(!target.overridden||target.format!=TextureImporterFormat.BC7||target.maxTextureSize!=size||
           input.sRGBTexture!=sRGB||input.alphaIsTransparency||!input.mipmapEnabled||input.maxTextureSize!=size||
           input.wrapMode!=TextureWrapMode.Clamp||input.isReadable||input.filterMode!=FilterMode.Trilinear)
        {
            target.overridden=true;target.maxTextureSize=size;
            target.format=TextureImporterFormat.BC7;
            target.compressionQuality=70;
            input.textureType=TextureImporterType.Default;
            input.sRGBTexture=sRGB;
            input.mipmapEnabled=true;
            input.maxTextureSize=size;
            input.alphaIsTransparency=input.isReadable=false;
            input.alphaSource=TextureImporterAlphaSource.FromInput;
            input.anisoLevel=6;
            input.filterMode=FilterMode.Trilinear;
            input.wrapMode=TextureWrapMode.Clamp;
            input.SetPlatformTextureSettings(target);
            input.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
