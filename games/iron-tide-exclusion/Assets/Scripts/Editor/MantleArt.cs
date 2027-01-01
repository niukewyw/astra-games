using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

/// <summary>Resolve the artist skeleton once and author neutral hit sites.
/// Combat supplies colliders and sounds only when spawning an actual enemy.</summary>
public static class MantleArt
{
    const string Art="Assets/Art/Mantle/";
    const string Path="Assets/Resources/Station/Mantle.prefab";

    [MenuItem("Iron Tide Exclusion/Art/Sync Mantle")]
    public static void Generate()
    {
        var source=Model();
        var material=Coating();
        var root=new GameObject("Mantle");
        try
        {
            var child=(GameObject)PrefabUtility.InstantiatePrefab(source);
            child.transform.SetParent(root.transform,false);
            var skins=child.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if(skins.Length!=1 || child.GetComponentsInChildren<Collider>(true).Length!=0)
                throw new InvalidOperationException("One articulated Mantle needed");
            var skin=skins[0];
            var bones=skin.bones;
            var mesh=skin.sharedMesh;
            if(!mesh || mesh.subMeshCount!=1 || bones.Length!=23 || Array.Exists(bones,b=>!b) ||
                mesh.GetIndexCount(0)!=67020*3 || !mesh.HasVertexAttribute(VertexAttribute.TexCoord1) ||
                !mesh.HasVertexAttribute(VertexAttribute.Tangent))
                throw new InvalidOperationException($"Incomplete Mantle skin, {bones.Length} joints and {mesh.GetIndexCount(0)/3} tris");
            Vector3 Pivot(string name)
            {
                var bone=Array.Find(bones,t=>t.name==name);
                if(!bone)throw new InvalidOperationException("Missing joint "+name);
                return bone.position;
            }
            Vector3 x=Pivot("Wing1.R")-Pivot("Wing1.L");
            Vector3 z=Pivot("Vision")-Pivot("Float");
            child.transform.rotation=Quaternion.Inverse(Quaternion.LookRotation(z,Vector3.Cross(z,x)))*child.transform.rotation;
            child.transform.position-=Pivot("Float");
            PrefabUtility.RecordPrefabInstancePropertyModifications(child.transform);
            foreach(var animator in child.GetComponentsInChildren<Animator>(true))Object.DestroyImmediate(animator);
            skin.sharedMaterial=material;
            skin.quality=SkinQuality.Bone2;
            skin.shadowCastingMode=ShadowCastingMode.On;
            skin.receiveShadows=true;
            skin.updateWhenOffscreen=false;
            Transform frame=skin.rootBone?skin.rootBone:skin.transform;
            var bounds=skin.localBounds;
            for(int i=0;i<8;i++)
            {
                // Covers folded tips and the low settling pose on death.
                var p=new Vector3((i&1)==0?-.82f:.82f,(i&2)==0?-1.31f:.43f,(i&4)==0?-.78f:.53f);
                bounds.Encapsulate(frame.InverseTransformPoint(p));
            }
            skin.localBounds=bounds;
            PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
            var rig=root.AddComponent<MantleRig>();
            rig.Author(skin);
            if(!rig.Bound || !PrefabUtility.SaveAsPrefabAsset(root,Path))
                throw new InvalidOperationException("Cannot save Mantle contract");
            AssetDatabase.SaveAssets();
            Debug.Log($"MANTLE_BAKED joints={bones.Length} tris={mesh.GetIndexCount(0)/3} vertices={mesh.vertexCount} iris={rig.Orb.position:F4} fan={rig.Fan.position:F4}");
        }
        finally { Object.DestroyImmediate(root); }
    }

    static GameObject Model()
    {
        const string path = Art + "Mantle.fbx";
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (!importer) throw new InvalidOperationException("Missing source " + path);
        if (importer.animationType != ModelImporterAnimationType.Generic || importer.optimizeGameObjects ||
            importer.addCollider || importer.importAnimation || importer.importCameras || importer.importLights ||
            importer.generateSecondaryUV || !importer.preserveHierarchy ||
            importer.meshCompression != ModelImporterMeshCompression.Off || importer.isReadable ||
            importer.materialImportMode != ModelImporterMaterialImportMode.None ||
            importer.importTangents != ModelImporterTangents.CalculateMikk ||
            importer.importNormals != ModelImporterNormals.Import)
        {
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.optimizeGameObjects = false;
            importer.preserveHierarchy = true;
            importer.importAnimation = false;
            importer.addCollider = false;
            importer.importLights = importer.importCameras = false;
            importer.generateSecondaryUV = false;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!model) throw new InvalidOperationException("Invalid source " + path);
        return model;
    }


    private static Texture2D Stock(string label,bool sRGB,int size)
    {
        string path=Art+label+".png";
        if(!(AssetImporter.GetAtPath(path) is TextureImporter input))throw new InvalidOperationException("Missing Mantle texture "+label);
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

    static Material Coating()
    {
        const string path=Art+"Mantle.mat";
        var program=AssetDatabase.LoadAssetAtPath<Shader>(Art+"Mantle.shader");
        if(!program || ShaderUtil.ShaderHasError(program))throw new InvalidOperationException("Mantle shader failed");
        var coat=Stock("Mantle_Coat",true,4096);
        var response=Stock("Mantle_Response",false,4096);
        if(!coat || !response || coat.width!=4096 || response.width!=4096)
            throw new InvalidOperationException("Two packed 4K Mantle maps required");
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat)
        {
            mat=new Material(program){name="Mantle"};
            AssetDatabase.CreateAsset(mat,path);
        }
        mat.shader=program;
        mat.SetTexture("_MainTex",coat);
        mat.SetTexture("_Response",response);
        mat.SetVector("_MantleStatus",new Vector4(0,0,1,0));
        mat.SetVector("_MantleDamage",Vector4.zero);
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
